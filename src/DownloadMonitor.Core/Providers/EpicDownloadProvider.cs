using System;
using System.Collections.Generic;
using System.Text.Json;

namespace DownloadMonitor.Core
{
    public sealed class EpicDownloadProvider : IDownloadProvider
    {
        private readonly IFileSystem _fileSystem;
        private readonly IClock _clock;
        private readonly string? _manifestsDirectory;
        private readonly string? _pendingDirectory;
        private readonly string? _logPath;

        public EpicDownloadProvider(
            IFileSystem fileSystem,
            IClock clock,
            string? manifestsDirectory,
            string? pendingDirectory,
            string? logPath)
        {
            _fileSystem = fileSystem;
            _clock = clock;
            _manifestsDirectory = manifestsDirectory;
            _pendingDirectory = pendingDirectory;
            _logPath = logPath;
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
                var logState = ParseLog(_logPath);
                var pending = ReadPending();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var item in ReadManifests(_manifestsDirectory))
                {
                    var pendingHit = pending.Contains(item.AppName) || pending.Contains(item.InstallationGuid);
                    var logHit = logState.IsActive &&
                        (string.IsNullOrWhiteSpace(logState.AppName) ||
                         string.Equals(logState.AppName, item.AppName, StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(logState.DisplayName, item.DisplayName, StringComparison.OrdinalIgnoreCase));
                    var incomplete = item.IsIncompleteInstall;
                    if (!pendingHit && !incomplete && !logHit)
                    {
                        continue;
                    }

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

                    results.Add(new DownloadStatus
                    {
                        Store = StoreKind.Epic,
                        StoreGameId = item.AppName,
                        Name = string.IsNullOrWhiteSpace(item.DisplayName) ? item.AppName : item.DisplayName,
                        InstallDirectory = FirstNonEmpty(item.StagingLocation, item.InstallLocation),
                        Kind = kind,
                        Phase = logState.Phase ?? DownloadPhase.Downloading,
                        Progress = null,
                        BytesDone = null,
                        BytesTotal = item.InstallSize > 0 ? item.InstallSize : (long?)null,
                        BytesPerSecond = null,
                        IsEstimate = true,
                        UpdatedAt = now
                    });
                    seen.Add(item.AppName);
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
                        Phase = DownloadPhase.Downloading,
                        Progress = null,
                        IsEstimate = true,
                        UpdatedAt = now
                    });
                }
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
                if (line.IndexOf("LogBuildPatchServices", StringComparison.OrdinalIgnoreCase) < 0 &&
                    line.IndexOf("LogCommunityPortalAppManager", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                if (ContainsAny(line, "Starting Installation", "Starting install", "Install started", "Beginning install"))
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
            }

            return state;
        }

        private EpicLogState ParseLog(string? logPath)
        {
            if (string.IsNullOrWhiteSpace(logPath) || !_fileSystem.FileExists(logPath!))
            {
                return new EpicLogState();
            }

            try
            {
                return ParseLogText(_fileSystem.ReadTail(logPath!, 256 * 1024));
            }
            catch
            {
                return new EpicLogState();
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
