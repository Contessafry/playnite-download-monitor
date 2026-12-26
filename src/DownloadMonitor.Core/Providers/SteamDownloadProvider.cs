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
        private readonly IProcessIoSampler _ioSampler;
        private readonly IoProgressTracker _ioProgress = new IoProgressTracker();
        private readonly string? _steamRoot;
        private readonly IncrementalLogTail _logTail = new IncrementalLogTail();
        private readonly SteamContentLogState _logState = new SteamContentLogState();

        public SteamDownloadProvider(
            IFileSystem fileSystem,
            IClock clock,
            string? steamRoot,
            SpeedEstimator? speed = null,
            IProcessIoSampler? ioSampler = null)
        {
            _fileSystem = fileSystem;
            _clock = clock;
            _steamRoot = steamRoot;
            _speed = speed ?? new SpeedEstimator();
            _ioSampler = ioSampler ?? NullProcessIoSampler.Instance;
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
                var writeBytes = SampleWriteBytes();
                var activeKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var library in DiscoverLibraries(_steamRoot!))
                {
                    var steamapps = IoPath.Combine(library, "steamapps");
                    foreach (var manifest in SafeEnumerate(steamapps, "appmanifest_*.acf"))
                    {
                        var status = TryReadManifest(library, manifest, now, writeBytes);
                        if (status == null)
                        {
                            continue;
                        }

                        results.Add(status);
                        activeKeys.Add(status.StoreGameId);
                    }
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

        private long SampleWriteBytes()
        {
            try
            {
                return _ioSampler.Sample(StoreProcessNames.Steam).WriteTransferCount;
            }
            catch
            {
                return 0;
            }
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

        private DownloadStatus? TryReadManifest(string library, string manifestPath, DateTime now, long writeBytes)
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
            var fullyInstalled = flags == FullyInstalled || ((flags & FullyInstalled) != 0 && (flags & RunningMask) == 0 && (flags & UpdatePaused) == 0 && (flags & UpdateRequired) == 0 && (flags & UpdateStarted) == 0);
            var paused = (flags & UpdatePaused) != 0;
            var running = (flags & RunningMask) != 0;
            var updateRequired = (flags & UpdateRequired) != 0;
            var updateStarted = (flags & UpdateStarted) != 0;
            var committing = (flags & Committing) != 0;

            _logState.Apps.TryGetValue(appId!, out var logApp);
            var updateRunningCleared = (flags & UpdateRunning) == 0 && !running;
            var downloadBytesComplete = bytesToDownload > 0 && bytesDownloaded >= bytesToDownload;
            var stageBytesComplete = bytesToStage <= 0 || bytesStaged >= bytesToStage;

            // StateFlags == 4, Fully Installed idle, scheduler/log completion, or UpdateRunning
            // cleared with a finished byte count: drop on this poll tick. A stale log phase
            // must not keep a finished app alive.
            if (flags == FullyInstalled ||
                (fullyInstalled && !running && !paused && !updateRequired) ||
                (logApp != null && logApp.Completed) ||
                (updateRunningCleared && !paused && !updateRequired && downloadBytesComplete && stageBytesComplete &&
                 (flags & FullyInstalled) != 0))
            {
                if (logApp != null)
                {
                    logApp.Completed = true;
                    logApp.Committing = false;
                    logApp.Phase = DownloadPhase.Completed;
                }

                return null;
            }

            var logActive = logApp != null && !logApp.Completed &&
                (logApp.Phase == DownloadPhase.Downloading || logApp.Phase == DownloadPhase.Staging || logApp.Phase == DownloadPhase.Verifying);
            var logPaused = logApp != null && logApp.Phase == DownloadPhase.Paused;
            var logQueued = logApp != null && logApp.Phase == DownloadPhase.Queued;
            var rateActive = FreshStoreRate(now).HasValue && (logActive || running);

            var downloadTotal = Math.Max(bytesToDownload, logApp?.DownloadTotal ?? 0);
            var downloadDone = Math.Max(bytesDownloaded, logApp?.DownloadDone ?? 0);
            var stageTotal = Math.Max(Math.Max(bytesToStage, stagingSize), logApp?.StageTotal ?? 0);
            var stageDone = Math.Max(bytesStaged, logApp?.StageDone ?? 0);

            var incompleteDownload = downloadTotal > 0 && downloadDone < downloadTotal;
            var incompleteStage = stageTotal > 0 && stageDone < stageTotal;

            if (!running && !paused && !updateRequired && !updateStarted && !logActive && !logPaused && !logQueued &&
                !(incompleteDownload && (flags & FullyInstalled) == 0) &&
                !(incompleteStage && (flags & FullyInstalled) == 0))
            {
                return null;
            }

            if ((flags & Uninstalled) != 0 && !running && !logActive)
            {
                return null;
            }

            var kind = (flags & FullyInstalled) != 0 ? DownloadKind.Update : DownloadKind.Install;
            var phase = ResolvePhase(flags, paused || logPaused, running || logActive, logApp);
            if (logApp != null && logApp.Committing)
            {
                committing = true;
                phase = DownloadPhase.Staging;
            }

            if (phase == DownloadPhase.Completed)
            {
                return null;
            }

            var useStage = stageTotal > 0;
            long total = useStage ? stageTotal : downloadTotal;
            long authoritative = useStage ? stageDone : downloadDone;
            if (!useStage && downloadTotal <= 0 && logApp?.BytesTotal != null)
            {
                total = logApp.BytesTotal.Value;
                authoritative = Math.Max(authoritative, logApp.BytesDone ?? 0);
            }

            var complete = false;
            var integrated = authoritative;
            if (phase != DownloadPhase.Queued && phase != DownloadPhase.Paused && total > 0)
            {
                integrated = _ioProgress.Integrate(appId!, authoritative, total, writeBytes, complete);
            }
            else if (total > 0)
            {
                integrated = ProgressMath.Cap(authoritative, total);
            }

            if (committing && total > 0)
            {
                var nearDone = (long)Math.Floor(total * IoProgressTracker.IncompleteCap);
                if (integrated < nearDone)
                {
                    integrated = nearDone;
                }
            }

            double? progress = null;
            long? done = null;
            long? totalOut = null;
            if (total > 0)
            {
                done = integrated;
                totalOut = total;
                progress = ProgressMath.Clamp01((double)integrated / total);
                if (progress > IoProgressTracker.IncompleteCap)
                {
                    progress = IoProgressTracker.IncompleteCap;
                }
            }
            else if (integrated > 0)
            {
                done = integrated;
            }

            if (phase != DownloadPhase.Paused &&
                !running && !logActive &&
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
                BytesTotal = totalOut,
                IsEstimate = integrated > authoritative,
                UpdatedAt = now
            };

            var storeRate = status.IsActivelyTransferring ? FreshStoreRate(now) : null;
            ProgressMath.ApplySpeedAndEta(status, _speed, appId!, now, storeRate);
            return status;
        }

        private double? FreshStoreRate(DateTime now)
        {
            if (!_logState.CurrentDownloadRateBytesPerSecond.HasValue ||
                _logState.CurrentDownloadRateBytesPerSecond.Value <= 0 ||
                !_logState.CurrentDownloadRateAt.HasValue)
            {
                return null;
            }

            if ((now - _logState.CurrentDownloadRateAt.Value).TotalSeconds > 8)
            {
                return null;
            }

            return _logState.CurrentDownloadRateBytesPerSecond;
        }

        private static DownloadPhase ResolvePhase(ulong flags, bool paused, bool runningOrLogActive, SteamAppLogState? logApp)
        {
            if (paused)
            {
                return DownloadPhase.Paused;
            }

            if (logApp != null && logApp.Phase.HasValue && logApp.Phase != DownloadPhase.Completed)
            {
                if (logApp.Phase == DownloadPhase.Queued && runningOrLogActive)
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

            if ((flags & Committing) != 0)
            {
                return DownloadPhase.Staging;
            }

            if ((flags & Downloading) != 0)
            {
                return DownloadPhase.Downloading;
            }

            if ((flags & Staging) != 0 || (flags & Preallocating) != 0)
            {
                return DownloadPhase.Staging;
            }

            if ((flags & UpdateRunning) != 0 || runningOrLogActive)
            {
                return DownloadPhase.Downloading;
            }

            if ((flags & UpdateStarted) != 0 || (flags & UpdateRequired) != 0)
            {
                return DownloadPhase.Queued;
            }

            return DownloadPhase.Queued;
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
