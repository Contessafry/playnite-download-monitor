using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DownloadMonitor.Core
{
    public sealed class EpicDownloadProvider : IDownloadProvider
    {
        private static readonly Regex PercentRegex = new Regex(@"([0-9]+(?:\.[0-9]+)?)\s*%", RegexOptions.Compiled);
        private static readonly Regex SpeedRegex = new Regex(@"([0-9]+(?:\.[0-9]+)?)\s*(MB/s|KB/s|Mbps|MiB/s)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex BytesRegex = new Regex(@"(\d+)\s*/\s*(\d+)", RegexOptions.Compiled);

        private readonly IFileSystem _fileSystem;
        private readonly IClock _clock;
        private readonly SpeedEstimator _speed;
        private readonly IProcessIoSampler _ioSampler;
        private readonly IoProgressTracker _ioProgress = new IoProgressTracker();
        private readonly string? _manifestsDirectory;
        private readonly string? _pendingDirectory;
        private readonly string? _logPath;
        private readonly IncrementalLogTail _logTail = new IncrementalLogTail();
        private readonly EpicLogState _logState = new EpicLogState();
        private readonly Dictionary<string, long> _previousStagingBytes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        public EpicDownloadProvider(
            IFileSystem fileSystem,
            IClock clock,
            string? manifestsDirectory,
            string? pendingDirectory,
            string? logPath,
            SpeedEstimator? speed = null,
            IProcessIoSampler? ioSampler = null)
        {
            _fileSystem = fileSystem;
            _clock = clock;
            _manifestsDirectory = manifestsDirectory;
            _pendingDirectory = pendingDirectory;
            _logPath = logPath;
            _speed = speed ?? new SpeedEstimator();
            _ioSampler = ioSampler ?? NullProcessIoSampler.Instance;
        }

        public StoreKind Store => StoreKind.Epic;

        public bool IsAvailable
        {
            get
            {
                try
                {
                    return (!string.IsNullOrWhiteSpace(_manifestsDirectory) && _fileSystem.DirectoryExists(_manifestsDirectory!))
                        || (!string.IsNullOrWhiteSpace(_logPath) && _fileSystem.FileExists(_logPath!));
                }
                catch
                {
                    return false;
                }
            }
        }

        public IReadOnlyList<DownloadStatus> Poll()
        {
            var results = new List<DownloadStatus>();
            try
            {
                var now = _clock.UtcNow;
                RefreshLog(now);
                var writeBytes = IoProgressFallback.SampleWrite(_ioSampler, StoreProcessNames.Epic);
                var pending = ReadPending();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var activeKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var item in ReadManifests(_manifestsDirectory))
                {
                    var pendingHit = pending.Contains(item.AppName) || pending.Contains(item.InstallationGuid);
                    var logHit = _logState.IsActive &&
                        (string.IsNullOrWhiteSpace(_logState.AppName) ||
                         string.Equals(_logState.AppName, item.AppName, StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(_logState.DisplayName, item.DisplayName, StringComparison.OrdinalIgnoreCase));
                    var incomplete = item.IsIncompleteInstall;
                    if (!pendingHit && !incomplete && !logHit)
                    {
                        continue;
                    }

                    var stagingBytes = MeasureStaging(item);
                    var grew = false;
                    if (_previousStagingBytes.TryGetValue(item.AppName, out var previous))
                    {
                        grew = stagingBytes > previous;
                    }

                    _previousStagingBytes[item.AppName] = stagingBytes;

                    var kind = item.IsIncompleteInstall || string.IsNullOrWhiteSpace(item.InstallLocation)
                        ? DownloadKind.Install
                        : DownloadKind.Update;
                    if (!item.IsIncompleteInstall && !string.IsNullOrWhiteSpace(item.InstallLocation) && _fileSystem.DirectoryExists(item.InstallLocation))
                    {
                        kind = DownloadKind.Update;
                    }
                    else if (item.IsIncompleteInstall)
                    {
                        kind = DownloadKind.Install;
                    }

                    var live = logHit || grew || stagingBytes > 0 && _logState.IsActive;
                    var paused = _logState.Phase == DownloadPhase.Paused && logHit;
                    DownloadPhase phase;
                    if (paused)
                    {
                        phase = DownloadPhase.Paused;
                    }
                    else if (live && _logState.Phase != DownloadPhase.Paused)
                    {
                        phase = _logState.Phase ?? DownloadPhase.Downloading;
                    }
                    else
                    {
                        phase = DownloadPhase.Queued;
                    }

                    long? done = stagingBytes > 0 ? stagingBytes : _logState.BytesDone;
                    long? total = item.InstallSize > 0 ? item.InstallSize : _logState.BytesTotal;
                    double? progress = _logState.Progress;
                    if (!progress.HasValue && done.HasValue && total.HasValue && total.Value > 0)
                    {
                        progress = ProgressMath.Clamp01((double)done.Value / total.Value);
                    }

                    if (phase == DownloadPhase.Queued && progress.HasValue && progress.Value <= 0 && !grew)
                    {
                        done = done ?? 0;
                    }

                    var status = new DownloadStatus
                    {
                        Store = StoreKind.Epic,
                        StoreGameId = item.AppName,
                        Name = string.IsNullOrWhiteSpace(item.DisplayName) ? item.AppName : item.DisplayName,
                        InstallDirectory = FirstNonEmpty(item.StagingLocation, item.InstallLocation),
                        Kind = kind,
                        Phase = phase,
                        Progress = progress,
                        BytesDone = done,
                        BytesTotal = total,
                        BytesPerSecond = _logState.BytesPerSecond,
                        IsEstimate = !progress.HasValue || stagingBytes > 0,
                        UpdatedAt = now
                    };
                    IoProgressFallback.Apply(status, _ioProgress, item.AppName, writeBytes);
                    ProgressMath.ApplySpeedAndEta(status, _speed, item.AppName, now, _logState.BytesPerSecond);
                    results.Add(status);
                    seen.Add(item.AppName);
                    activeKeys.Add(item.AppName);
                }

                foreach (var pendingItem in pending.Items)
                {
                    if (seen.Contains(pendingItem.AppName) || string.IsNullOrWhiteSpace(pendingItem.AppName))
                    {
                        continue;
                    }

                    results.Add(new DownloadStatus
                    {
                        Store = StoreKind.Epic,
                        StoreGameId = pendingItem.AppName,
                        Name = string.IsNullOrWhiteSpace(pendingItem.DisplayName) ? pendingItem.AppName : pendingItem.DisplayName,
                        InstallDirectory = FirstNonEmpty(pendingItem.StagingLocation, pendingItem.InstallLocation),
                        Kind = DownloadKind.Unknown,
                        Phase = DownloadPhase.Queued,
                        Progress = 0,
                        IsEstimate = true,
                        UpdatedAt = now
                    });
                }

                _speed.ForgetMissing(activeKeys);
                _ioProgress.ForgetMissing(activeKeys);
            }
            catch
            {
                return results;
            }

            return results;
        }

        public static EpicLogState ParseLogText(string? logText)
        {
            var state = new EpicLogState();
            if (string.IsNullOrWhiteSpace(logText))
            {
                return state;
            }

            var lines = logText!.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var line in lines)
            {
                ApplyLogLine(state, line);
            }

            return state;
        }

        public static void ApplyLogLine(EpicLogState state, string line)
        {
            if (state == null || string.IsNullOrWhiteSpace(line))
            {
                return;
            }

            var relevant = line.IndexOf("LogBuildPatchServices", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           line.IndexOf("LogCommunityPortalAppManager", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           line.IndexOf("LogDownloadManager", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           line.IndexOf("LogChunkDownloader", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           line.IndexOf("LogEpicGamesLauncher", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!relevant && state.IsActive)
            {
                relevant = line.IndexOf("Progress", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           line.IndexOf("Download", StringComparison.OrdinalIgnoreCase) >= 0;
            }

            if (!relevant)
            {
                return;
            }

            if (ContainsAny(line, "Starting Installation", "Starting install", "Install started", "Beginning install", "Download started"))
            {
                state.IsActive = true;
                state.Phase = DownloadPhase.Downloading;
                state.AppName = ExtractToken(line, "AppName") ?? state.AppName;
                state.DisplayName = ExtractQuoted(line) ?? state.DisplayName;
            }
            else if (ContainsAny(line, "Staged install complete", "Verify stage complete", "Install complete", "Installation complete"))
            {
                state.IsActive = false;
                state.Phase = DownloadPhase.Completed;
            }
            else if (ContainsAny(line, "Paused", "pause"))
            {
                state.IsActive = true;
                state.Phase = DownloadPhase.Paused;
            }
            else if (state.IsActive && ContainsAny(line, "Verifying", "Verify"))
            {
                state.Phase = DownloadPhase.Verifying;
            }

            var percent = PercentRegex.Match(line);
            if (percent.Success &&
                double.TryParse(percent.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var pct))
            {
                state.Progress = ProgressMath.Clamp01(pct / 100d);
                state.IsActive = true;
                if (state.Phase == null || state.Phase == DownloadPhase.Queued)
                {
                    state.Phase = DownloadPhase.Downloading;
                }
            }

            var bytes = BytesRegex.Match(line);
            if (bytes.Success &&
                long.TryParse(bytes.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var done) &&
                long.TryParse(bytes.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var total) &&
                total > 0)
            {
                state.BytesDone = done;
                state.BytesTotal = total;
                state.Progress = ProgressMath.Clamp01((double)done / total);
            }

            var speed = SpeedRegex.Match(line);
            if (speed.Success &&
                double.TryParse(speed.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var rate))
            {
                var unit = speed.Groups[2].Value.ToUpperInvariant();
                if (unit == "KB/S")
                {
                    state.BytesPerSecond = rate * 1024d;
                }
                else if (unit == "MBPS")
                {
                    state.BytesPerSecond = rate * 1_000_000d / 8d;
                }
                else
                {
                    state.BytesPerSecond = rate * 1024d * 1024d;
                }
            }
        }

        private void RefreshLog(DateTime now)
        {
            if (string.IsNullOrWhiteSpace(_logPath))
            {
                return;
            }

            var lines = _logTail.ReadNewLines(_fileSystem, _logPath);
            foreach (var line in lines)
            {
                ApplyLogLine(_logState, line);
            }

            if (_logState.Phase == DownloadPhase.Completed)
            {
                _logState.IsActive = false;
            }
        }

        private long MeasureStaging(EpicManifest item)
        {
            long total = 0;
            total += Measure(item.StagingLocation);
            if (!string.IsNullOrWhiteSpace(item.InstallLocation))
            {
                total += Measure(IoPath.Combine(item.InstallLocation, ".egstore"));
                total += Measure(IoPath.Combine(item.InstallLocation, ".egstore", "bps"));
            }

            return total;
        }

        private long Measure(string? directory)
        {
            if (string.IsNullOrWhiteSpace(directory))
            {
                return 0;
            }

            try
            {
                var metrics = _fileSystem.GetDirectoryMetrics(directory!);
                return metrics.Exists ? Math.Max(metrics.TotalBytes, 0) : 0;
            }
            catch
            {
                return 0;
            }
        }

        private List<EpicManifest> ReadManifests(string? directory)
        {
            var list = new List<EpicManifest>();
            if (string.IsNullOrWhiteSpace(directory) || !_fileSystem.DirectoryExists(directory!))
            {
                return list;
            }

            foreach (var file in _fileSystem.EnumerateFiles(directory!, "*.item", false))
            {
                var manifest = TryReadManifest(file);
                if (manifest != null)
                {
                    list.Add(manifest);
                }
            }

            return list;
        }

        private PendingSet ReadPending()
        {
            var set = new PendingSet();
            if (string.IsNullOrWhiteSpace(_pendingDirectory) || !_fileSystem.DirectoryExists(_pendingDirectory!))
            {
                return set;
            }

            foreach (var file in _fileSystem.EnumerateFiles(_pendingDirectory!, "*.item", false))
            {
                var manifest = TryReadManifest(file);
                if (manifest != null)
                {
                    set.Add(manifest);
                    continue;
                }

                var name = IoPath.GetFileNameWithoutExtension(file);
                if (!string.IsNullOrWhiteSpace(name))
                {
                    set.AddName(name);
                }
            }

            return set;
        }

        private EpicManifest? TryReadManifest(string path)
        {
            try
            {
                using (var document = JsonHelp.TryParse(_fileSystem.ReadAllText(path)))
                {
                    if (document == null || document.RootElement.ValueKind != JsonValueKind.Object)
                    {
                        return null;
                    }

                    var root = document.RootElement;
                    var appName = JsonHelp.GetString(root, "AppName");
                    if (string.IsNullOrWhiteSpace(appName))
                    {
                        return null;
                    }

                    return new EpicManifest
                    {
                        AppName = appName!,
                        DisplayName = JsonHelp.GetString(root, "DisplayName") ?? appName!,
                        InstallLocation = JsonHelp.GetString(root, "InstallLocation") ?? string.Empty,
                        StagingLocation = JsonHelp.GetString(root, "StagingLocation") ?? string.Empty,
                        InstallationGuid = JsonHelp.GetString(root, "InstallationGuid") ?? string.Empty,
                        InstallSize = JsonHelp.GetInt64(root, "InstallSize") ?? 0,
                        IsIncompleteInstall = JsonHelp.GetBoolean(root, "bIsIncompleteInstall")
                    };
                }
            }
            catch
            {
                return null;
            }
        }

        private static bool ContainsAny(string line, params string[] tokens)
        {
            foreach (var token in tokens)
            {
                if (line.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static string? ExtractToken(string line, string key)
        {
            var index = line.IndexOf(key, StringComparison.OrdinalIgnoreCase);
            if (index < 0)
            {
                return null;
            }

            var slice = line.Substring(index + key.Length).Trim().TrimStart(':', '=', ' ');
            var end = slice.IndexOfAny(new[] { ' ', ',', ';' });
            return end > 0 ? slice.Substring(0, end) : slice;
        }

        private static string? ExtractQuoted(string line)
        {
            var start = line.IndexOf('"');
            if (start < 0)
            {
                return null;
            }

            var end = line.IndexOf('"', start + 1);
            return end > start ? line.Substring(start + 1, end - start - 1) : null;
        }

        private static string FirstNonEmpty(string first, string second)
        {
            return !string.IsNullOrWhiteSpace(first) ? first : second ?? string.Empty;
        }

        public sealed class EpicLogState
        {
            public bool IsActive { get; set; }
            public DownloadPhase? Phase { get; set; }
            public string? AppName { get; set; }
            public string? DisplayName { get; set; }
            public double? Progress { get; set; }
            public long? BytesDone { get; set; }
            public long? BytesTotal { get; set; }
            public double? BytesPerSecond { get; set; }
        }

        private sealed class EpicManifest
        {
            public string AppName { get; set; } = string.Empty;
            public string DisplayName { get; set; } = string.Empty;
            public string InstallLocation { get; set; } = string.Empty;
            public string StagingLocation { get; set; } = string.Empty;
            public string InstallationGuid { get; set; } = string.Empty;
            public long InstallSize { get; set; }
            public bool IsIncompleteInstall { get; set; }
        }

        private sealed class PendingSet
        {
            private readonly HashSet<string> _names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public List<EpicManifest> Items { get; } = new List<EpicManifest>();

            public void Add(EpicManifest manifest)
            {
                Items.Add(manifest);
                AddName(manifest.AppName);
                AddName(manifest.InstallationGuid);
            }

            public void AddName(string name)
            {
                if (!string.IsNullOrWhiteSpace(name))
                {
                    _names.Add(name);
                }
            }

            public bool Contains(string? name)
            {
                return !string.IsNullOrWhiteSpace(name) && _names.Contains(name!);
            }
        }
    }
}
