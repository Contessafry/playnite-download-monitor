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
        public const ulong Downloading = 1048576;
        public const ulong Staging = 2097152;
        public const ulong Committing = 4194304;

        private const ulong ActiveMask =
            UpdateRunning | UpdatePaused | UpdateStarted | Validating | Downloading | Staging | Committing;

        private readonly IFileSystem _fileSystem;
        private readonly IClock _clock;
        private readonly SpeedEstimator _speed;
        private readonly string? _steamRoot;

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
                var activeKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var library in DiscoverLibraries(_steamRoot!))
                {
                    var steamapps = IoPath.Combine(library, "steamapps");
                    foreach (var manifest in _fileSystem.EnumerateFiles(steamapps, "appmanifest_*.acf", false))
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
            var fullyInstalled = (flags & FullyInstalled) != 0;
            var paused = (flags & UpdatePaused) != 0;
            var activeFlags = (flags & ActiveMask) != 0;
            var incompleteDownload = bytesToDownload > 0 && bytesDownloaded < bytesToDownload;
            var incompleteStage = bytesToStage > 0 && bytesStaged < bytesToStage;
            var updateRequired = (flags & UpdateRequired) != 0;

            if (!activeFlags && !paused && !(incompleteDownload && !fullyInstalled) && !(updateRequired && (incompleteDownload || incompleteStage)))
            {
                return null;
            }

            if ((flags & Uninstalled) != 0 && !activeFlags)
            {
                return null;
            }

            var kind = fullyInstalled ? DownloadKind.Update : DownloadKind.Install;
            var phase = ResolvePhase(flags, paused);
            double? progress = null;
            long? done = null;
            long? total = null;

            if ((phase == DownloadPhase.Staging || (flags & Committing) != 0) && bytesToStage > 0)
            {
                done = bytesStaged;
                total = bytesToStage;
                progress = Clamp01((double)bytesStaged / bytesToStage);
            }
            else if (bytesToDownload > 0)
            {
                done = bytesDownloaded;
                total = bytesToDownload;
                progress = Clamp01((double)bytesDownloaded / bytesToDownload);
            }

            var installDirName = app.GetString("installdir") ?? string.Empty;
            var installDirectory = string.IsNullOrWhiteSpace(installDirName)
                ? string.Empty
                : IoPath.Combine(library, "steamapps", "common", installDirName);

            double? speed = null;
            if (done.HasValue)
            {
                speed = _speed.Update(appId!, done.Value, now);
            }

            return new DownloadStatus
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
                BytesPerSecond = speed,
                IsEstimate = false,
                UpdatedAt = now
            };
        }

        private static DownloadPhase ResolvePhase(ulong flags, bool paused)
        {
            if (paused)
            {
                return DownloadPhase.Paused;
            }

            if ((flags & Validating) != 0)
            {
                return DownloadPhase.Verifying;
            }

            if ((flags & Staging) != 0 || (flags & Committing) != 0)
            {
                return DownloadPhase.Staging;
            }

            if ((flags & Downloading) != 0 || (flags & UpdateRunning) != 0)
            {
                return DownloadPhase.Downloading;
            }

            if ((flags & UpdateStarted) != 0 || (flags & UpdateRequired) != 0)
            {
                return DownloadPhase.Queued;
            }

            return DownloadPhase.Downloading;
        }

        private static double Clamp01(double value)
        {
            if (value < 0)
            {
                return 0;
            }

            if (value > 1)
            {
                return 1;
            }

            return value;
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
