using System;
using System.Collections.Generic;

namespace DownloadMonitor.Core
{
    public sealed class SteamDownloadProvider : IDownloadProvider
    {
        public const ulong Uninstalled = 1;
        public const ulong UpdateRequired = 2;
        public const ulong FullyInstalled = 4;
        public const ulong UpdateRunning = 256;
        public const ulong UpdatePaused = 512;
        public const ulong UpdateStarted = 1024;
        public const ulong Validating = 131072;
        public const ulong Preallocating = 524288;
        public const ulong Downloading = 1048576;
        public const ulong Staging = 2097152;
        public const ulong Committing = 4194304;

        private const ulong RunningMask =
            UpdateRunning | Validating | Preallocating | Downloading | Staging | Committing;

        private readonly IFileSystem _fileSystem;
        private readonly IClock _clock;
        private readonly SpeedEstimator _speed;
        private readonly string? _steamRoot;
        private readonly IncrementalLogTail _logTail = new IncrementalLogTail();
        private readonly SteamContentLogState _logState = new SteamContentLogState();
        private readonly Dictionary<string, long> _previousFolderBytes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        public SteamDownloadProvider(IFileSystem fileSystem, IClock clock, string? steamRoot, SpeedEstimator? speed = null)
        {
            _fileSystem = fileSystem;
            _clock = clock;
            _steamRoot = steamRoot;
            _speed = speed ?? new SpeedEstimator();
        }

        public StoreKind Store => StoreKind.Steam;

        public bool IsAvailable
        {
            get
            {
                try
                {
                    return !string.IsNullOrWhiteSpace(_steamRoot) && _fileSystem.DirectoryExists(_steamRoot!);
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
            if (!IsAvailable || string.IsNullOrWhiteSpace(_steamRoot))
            {
                return results;
            }

            try
            {
                var now = _clock.UtcNow;
                RefreshLog(now);
                var activeKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var library in DiscoverLibraries(_steamRoot!))
                {
                    var steamapps = IoPath.Combine(library, "steamapps");
                    foreach (var manifest in SafeEnumerate(steamapps, "appmanifest_*.acf"))
                    {
                        var status = TryReadManifest(library, manifest, now);
                        if (status == null)
                        {
                            continue;
                        }

                        results.Add(status);
                        activeKeys.Add(status.StoreGameId);
                    }
                }

                _speed.ForgetMissing(activeKeys);
            }
            catch
            {
                return results;
            }

            return results;
        }

        public static IReadOnlyList<string> ParseLibraryFolders(string vdfText, string steamRoot)
        {
            var libraries = new List<string>();
            if (!string.IsNullOrWhiteSpace(steamRoot))
            {
                libraries.Add(steamRoot);
            }

            if (string.IsNullOrWhiteSpace(vdfText))
            {
                return libraries;
            }

            VdfNode root;
            try
            {
                root = VdfParser.Parse(vdfText);
            }
            catch
            {
                return libraries;
            }

            var folders = root.GetChild("libraryfolders") ?? root.GetChild("LibraryFolders") ?? root;
            foreach (var pair in folders.Children)
            {
                if (!int.TryParse(pair.Key, out _))
                {
                    continue;
                }

                string? path = pair.Value.Value;
                if (string.IsNullOrWhiteSpace(path))
                {
                    path = pair.Value.GetString("path");
                }

                if (string.IsNullOrWhiteSpace(path))
                {
                    continue;
                }

                if (!ContainsPath(libraries, path!))
                {
                    libraries.Add(path!);
                }
            }

            return libraries;
        }

        private void RefreshLog(DateTime now)
        {
            if (string.IsNullOrWhiteSpace(_steamRoot))
            {
                return;
            }

            var logPath = IoPath.Combine(_steamRoot!, "logs", "content_log.txt");
            var lines = _logTail.ReadNewLines(_fileSystem, logPath);
            SteamContentLog.ApplyLines(_logState, lines, now);
        }

        private IEnumerable<string> DiscoverLibraries(string steamRoot)
        {
            var vdfPath = IoPath.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
            if (!_fileSystem.FileExists(vdfPath))
            {
                vdfPath = IoPath.Combine(steamRoot, "config", "libraryfolders.vdf");
            }

            string text = string.Empty;
            if (_fileSystem.FileExists(vdfPath))
            {
                try
                {
                    text = _fileSystem.ReadAllText(vdfPath);
                }
                catch
                {
                    text = string.Empty;
                }
            }

            return ParseLibraryFolders(text, steamRoot);
        }

        private DownloadStatus? TryReadManifest(string library, string manifestPath, DateTime now)
        {
            string text;
            try
            {
                text = _fileSystem.ReadAllText(manifestPath);
            }
            catch
            {
                return null;
            }

            VdfNode root;
            try
            {
                root = VdfParser.Parse(text);
            }
            catch
            {
                return null;
            }

            var app = root.GetChild("AppState") ?? root;
            var appId = app.GetString("appid");
            if (string.IsNullOrWhiteSpace(appId))
            {
                return null;
            }

            var flags = (ulong)(app.GetInt64("StateFlags") ?? 0);
            var bytesToDownload = app.GetInt64("BytesToDownload") ?? 0;
            var bytesDownloaded = app.GetInt64("BytesDownloaded") ?? 0;
            var bytesToStage = app.GetInt64("BytesToStage") ?? 0;
            var bytesStaged = app.GetInt64("BytesStaged") ?? 0;
            var stagingSize = app.GetInt64("StagingSize") ?? 0;
            var fullyInstalled = (flags & FullyInstalled) != 0;
            var paused = (flags & UpdatePaused) != 0;
            var running = (flags & RunningMask) != 0;
            var updateRequired = (flags & UpdateRequired) != 0;
            var updateStarted = (flags & UpdateStarted) != 0;

            _logState.Apps.TryGetValue(appId!, out var logApp);
            if (logApp != null && logApp.Completed && fullyInstalled && !running && !paused)
            {
                return null;
            }

            var downloadingBytes = MeasureFolder(IoPath.Combine(library, "steamapps", "downloading", appId!));
            var tempBytes = MeasureFolder(IoPath.Combine(library, "steamapps", "temp", appId!));
            var folderBytes = Math.Max(downloadingBytes, tempBytes);
            var folderGrew = false;
            if (_previousFolderBytes.TryGetValue(appId!, out var previousFolder))
            {
                folderGrew = folderBytes > previousFolder;
            }

            _previousFolderBytes[appId!] = folderBytes;

            var logActive = logApp != null && !logApp.Completed &&
                (logApp.Phase == DownloadPhase.Downloading || logApp.Phase == DownloadPhase.Staging || logApp.Phase == DownloadPhase.Verifying);
            var logPaused = logApp != null && logApp.Phase == DownloadPhase.Paused;
            var logQueued = logApp != null && logApp.Phase == DownloadPhase.Queued;
            var rateActive = _logState.CurrentDownloadRateBytesPerSecond.HasValue &&
                             _logState.CurrentDownloadRateBytesPerSecond.Value > 0 &&
                             (logActive || running);

            var incompleteDownload = bytesToDownload > 0 && bytesDownloaded < bytesToDownload;
            var incompleteStage = bytesToStage > 0 && bytesStaged < bytesToStage;

            if (!running && !paused && !updateRequired && !updateStarted && !logActive && !logPaused && !logQueued &&
                !(incompleteDownload && !fullyInstalled) && folderBytes <= 0)
            {
                return null;
            }

            if ((flags & Uninstalled) != 0 && !running && folderBytes <= 0 && !logActive)
            {
                return null;
            }

            if (fullyInstalled && !running && !paused && !updateRequired && !logActive && !logPaused && folderBytes <= 0)
            {
                return null;
            }

            var kind = fullyInstalled ? DownloadKind.Update : DownloadKind.Install;
            var phase = ResolvePhase(flags, paused || logPaused, running || logActive, folderGrew || folderBytes > 0, logApp);

            if (phase == DownloadPhase.Completed)
            {
                return null;
            }

            double? progress = null;
            long? done = null;
            long? total = null;

            if ((phase == DownloadPhase.Staging || (flags & Committing) != 0 || (flags & Staging) != 0) && (bytesToStage > 0 || stagingSize > 0))
            {
                total = bytesToStage > 0 ? bytesToStage : stagingSize;
                done = Math.Max(bytesStaged, tempBytes);
                done = ProgressMath.Cap(done.Value, total);
                progress = total > 0 ? ProgressMath.Clamp01((double)done.Value / total.Value) : (double?)null;
            }
            else if (bytesToDownload > 0 || folderBytes > 0 || (logApp != null && logApp.BytesTotal.HasValue))
            {
                total = bytesToDownload > 0 ? bytesToDownload : logApp?.BytesTotal;
                var acfDone = bytesDownloaded;
                var logDone = logApp?.BytesDone ?? 0;
                done = Math.Max(acfDone, Math.Max(folderBytes, logDone));
                if (total.HasValue)
                {
                    done = ProgressMath.Cap(done.Value, total);
                    progress = total.Value > 0 ? ProgressMath.Clamp01((double)done.Value / total.Value) : (double?)null;
                }
            }

            // Idle queued items at 0% with no folder growth stay Queued.
            if (phase != DownloadPhase.Paused &&
                !running && !logActive && !folderGrew && folderBytes <= 0 &&
                (!done.HasValue || done.Value <= 0) &&
                (updateRequired || updateStarted || logQueued))
            {
                phase = DownloadPhase.Queued;
            }

            if (phase == DownloadPhase.Queued && rateActive)
            {
                phase = DownloadPhase.Downloading;
            }

            var installDirName = app.GetString("installdir") ?? string.Empty;
            var installDirectory = string.IsNullOrWhiteSpace(installDirName)
                ? string.Empty
                : IoPath.Combine(library, "steamapps", "common", installDirName);

            var status = new DownloadStatus
            {
                Store = StoreKind.Steam,
                StoreGameId = appId!,
                Name = app.GetString("name") ?? appId!,
                InstallDirectory = installDirectory,
                Kind = kind,
                Phase = phase,
                Progress = progress,
                BytesDone = done,
                BytesTotal = total,
                IsEstimate = false,
                UpdatedAt = now
            };

            var storeRate = status.IsActivelyTransferring ? _logState.CurrentDownloadRateBytesPerSecond : null;
            ProgressMath.ApplySpeedAndEta(status, _speed, appId!, now, storeRate);
            return status;
        }

        private static DownloadPhase ResolvePhase(ulong flags, bool paused, bool runningOrLogActive, bool folderLive, SteamAppLogState? logApp)
        {
            if (paused)
            {
                return DownloadPhase.Paused;
            }

            if (logApp != null && logApp.Phase.HasValue && logApp.Phase != DownloadPhase.Completed)
            {
                if (logApp.Phase == DownloadPhase.Queued && (runningOrLogActive || folderLive))
                {
                    return DownloadPhase.Downloading;
                }

                if (logApp.Phase != DownloadPhase.Queued)
                {
                    return logApp.Phase.Value;
                }
            }

            if ((flags & Validating) != 0)
            {
                return DownloadPhase.Verifying;
            }

            if ((flags & Staging) != 0 || (flags & Committing) != 0 || (flags & Preallocating) != 0)
            {
                return DownloadPhase.Staging;
            }

            if ((flags & Downloading) != 0 || (flags & UpdateRunning) != 0 || runningOrLogActive || folderLive)
            {
                return DownloadPhase.Downloading;
            }

            if ((flags & UpdateStarted) != 0 || (flags & UpdateRequired) != 0)
            {
                return DownloadPhase.Queued;
            }

            return DownloadPhase.Queued;
        }

        private long MeasureFolder(string directory)
        {
            try
            {
                var metrics = _fileSystem.GetDirectoryMetrics(directory);
                return metrics.Exists ? Math.Max(metrics.TotalBytes, 0) : 0;
            }
            catch
            {
                return 0;
            }
        }

        private IReadOnlyList<string> SafeEnumerate(string directory, string pattern)
        {
            try
            {
                return _fileSystem.EnumerateFiles(directory, pattern, false) ?? Array.Empty<string>();
            }
            catch
            {
                return Array.Empty<string>();
            }
        }

        private static bool ContainsPath(List<string> libraries, string path)
        {
            foreach (var existing in libraries)
            {
                if (PathNormalizer.EqualsNormalized(existing, path))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
