using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace DownloadMonitor.Core
{
    /// <summary>
    /// Detects Riot installs from RiotClientInstalls.json and Metadata YAML.
    /// v1 does not read the lockfile password; live progress is left to the system fallback.
    /// </summary>
    public sealed class RiotDownloadProvider : IDownloadProvider
    {
        private readonly IFileSystem _fileSystem;
        private readonly IClock _clock;
        private readonly SpeedEstimator _speed;
        private readonly IProcessIoSampler _ioSampler;
        private readonly IoProgressTracker _ioProgress = new IoProgressTracker();
        private readonly string? _installsJson;
        private readonly string? _metadataDirectory;
        private readonly Dictionary<string, long> _previousBytes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, DownloadStatus> _lastLive = new Dictionary<string, DownloadStatus>(StringComparer.OrdinalIgnoreCase);
        private long _lastWriteBytes;
        private bool _hasWriteSample;

        public RiotDownloadProvider(IFileSystem fileSystem, string? installsJson, string? metadataDirectory)
            : this(fileSystem, new SystemClock(), installsJson, metadataDirectory)
        {
        }

        public RiotDownloadProvider(IFileSystem fileSystem, IClock clock, string? installsJson, string? metadataDirectory, SpeedEstimator? speed = null, IProcessIoSampler? ioSampler = null)
        {
            _fileSystem = fileSystem;
            _clock = clock;
            _installsJson = installsJson;
            _metadataDirectory = metadataDirectory;
            _speed = speed ?? new SpeedEstimator();
            _ioSampler = ioSampler ?? NullProcessIoSampler.Instance;
        }

        public StoreKind Store => StoreKind.Riot;

        public bool IsAvailable
        {
            get
            {
                try
                {
                    return (!string.IsNullOrWhiteSpace(_installsJson) && _fileSystem.FileExists(_installsJson!))
                        || (!string.IsNullOrWhiteSpace(_metadataDirectory) && _fileSystem.DirectoryExists(_metadataDirectory!));
                }
                catch
                {
                    return false;
                }
            }
        }

        public IReadOnlyList<RiotInstall> DetectedInstalls { get; private set; } = Array.Empty<RiotInstall>();

        public IReadOnlyList<DownloadStatus> Poll()
        {
            try
            {
                DetectedInstalls = DetectInstalls();
            }
            catch
            {
                DetectedInstalls = Array.Empty<RiotInstall>();
            }

            var results = new List<DownloadStatus>();
            var now = _clock.UtcNow;
            var writeBytes = IoProgressFallback.SampleWrite(_ioSampler, StoreProcessNames.Riot);
            var ioDelta = _hasWriteSample && writeBytes > _lastWriteBytes ? writeBytes - _lastWriteBytes : 0;
            _lastWriteBytes = writeBytes;
            _hasWriteSample = true;
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var install in DetectedInstalls)
            {
                if (string.IsNullOrWhiteSpace(install.InstallDirectory))
                {
                    continue;
                }

                DirectoryMetrics metrics;
                try
                {
                    metrics = _fileSystem.GetDirectoryMetrics(install.InstallDirectory);
                }
                catch
                {
                    continue;
                }

                if (!metrics.Exists)
                {
                    continue;
                }

                var key = string.IsNullOrWhiteSpace(install.StoreGameId) ? install.InstallDirectory : install.StoreGameId;
                var grew = _previousBytes.TryGetValue(key, out var previous) && metrics.TotalBytes > previous + 64 * 1024;
                _previousBytes[key] = metrics.TotalBytes;
                keys.Add(key);
                var ioMoved = ioDelta > 0 && _lastLive.ContainsKey(key);
                if (!grew && !ioMoved)
                {
                    continue;
                }

                var status = new DownloadStatus
                {
                    Store = StoreKind.Riot,
                    StoreGameId = install.StoreGameId,
                    Name = string.IsNullOrWhiteSpace(install.Product) ? install.StoreGameId : install.Product,
                    InstallDirectory = install.InstallDirectory,
                    Kind = DownloadKind.Update,
                    Phase = DownloadPhase.Downloading,
                    BytesDone = metrics.TotalBytes,
                    IsEstimate = true,
                    UpdatedAt = now
                };
                IoProgressFallback.Apply(status, _ioProgress, key, writeBytes);
                ProgressMath.ApplySpeedAndEta(status, _speed, key, now, null);
                _lastLive[key] = status.Clone();
                results.Add(status);
            }

            _speed.ForgetMissing(keys);
            _ioProgress.ForgetMissing(keys);
            return results;
        }

        public IReadOnlyList<RiotInstall> DetectInstalls()
        {
            var installs = new List<RiotInstall>();
            ReadInstallsJson(installs);
            ReadMetadata(installs);
            return installs;
        }

        public static string? MapProductToGameId(string product)
        {
            if (string.IsNullOrWhiteSpace(product))
            {
                return null;
            }

            var key = product.Trim().ToLowerInvariant();
            if (key.StartsWith("league_of_legends", StringComparison.Ordinal))
            {
                return "rg-leagueoflegends";
            }

            if (key.StartsWith("valorant", StringComparison.Ordinal))
            {
                return "rg-valorant";
            }

            if (key.StartsWith("bacon", StringComparison.Ordinal) || key.StartsWith("lor", StringComparison.Ordinal))
            {
                return "rg-legendsofruneterra";
            }

            if (key.StartsWith("lion", StringComparison.Ordinal) || key.StartsWith("2xko", StringComparison.Ordinal))
            {
                return "rg-2xko";
            }

            return null;
        }

        private void ReadInstallsJson(List<RiotInstall> installs)
        {
            if (string.IsNullOrWhiteSpace(_installsJson) || !_fileSystem.FileExists(_installsJson!))
            {
                return;
            }

            using (var document = JsonHelp.TryParse(_fileSystem.ReadAllText(_installsJson!)))
            {
                if (document == null || document.RootElement.ValueKind != JsonValueKind.Object)
                {
                    return;
                }

                if (document.RootElement.TryGetProperty("associated_client", out var associated) &&
                    associated.ValueKind == JsonValueKind.Object)
                {
                    foreach (var property in associated.EnumerateObject())
                    {
                        AddInstall(installs, property.Name, null);
                    }
                }
            }
        }

        private void ReadMetadata(List<RiotInstall> installs)
        {
            if (string.IsNullOrWhiteSpace(_metadataDirectory) || !_fileSystem.DirectoryExists(_metadataDirectory!))
            {
                return;
            }

            foreach (var directory in _fileSystem.EnumerateDirectories(_metadataDirectory!))
            {
                var folder = IoPath.GetFileName(directory);
                foreach (var yaml in _fileSystem.EnumerateFiles(directory, "*product_settings.yaml", false))
                {
                    var path = ReadYamlValue(SafeRead(yaml), "product_install_full_path");
                    if (!string.IsNullOrWhiteSpace(path))
                    {
                        AddInstall(installs, path!, folder);
                    }
                }
            }
        }

        private void AddInstall(List<RiotInstall> installs, string path, string? productFolder)
        {
            var normalized = PathNormalizer.Normalize(path);
            if (normalized.Length == 0)
            {
                return;
            }

            foreach (var existing in installs)
            {
                if (PathNormalizer.EqualsNormalized(existing.InstallDirectory, path))
                {
                    if (string.IsNullOrWhiteSpace(existing.Product) && !string.IsNullOrWhiteSpace(productFolder))
                    {
                        existing.Product = productFolder!;
                        existing.StoreGameId = MapProductToGameId(productFolder!) ?? existing.StoreGameId;
                    }

                    return;
                }
            }

            installs.Add(new RiotInstall
            {
                InstallDirectory = path.Trim().TrimEnd('\\', '/'),
                Product = productFolder ?? string.Empty,
                StoreGameId = MapProductToGameId(productFolder ?? string.Empty) ?? string.Empty
            });
        }

        public static string? ReadYamlValue(string yaml, string key)
        {
            if (string.IsNullOrWhiteSpace(yaml) || string.IsNullOrWhiteSpace(key))
            {
                return null;
            }

            using (var reader = new StringReader(yaml))
            {
                string? line;
                while ((line = reader.ReadLine()) != null)
                {
                    var trimmed = line.Trim();
                    if (!trimmed.StartsWith(key, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var colon = trimmed.IndexOf(':');
                    if (colon < 0)
                    {
                        continue;
                    }

                    return trimmed.Substring(colon + 1).Trim().Trim('"');
                }
            }

            return null;
        }

        private string SafeRead(string path)
        {
            try
            {
                return _fileSystem.ReadAllText(path);
            }
            catch
            {
                return string.Empty;
            }
        }

        public sealed class RiotInstall
        {
            public string InstallDirectory { get; set; } = string.Empty;
            public string Product { get; set; } = string.Empty;
            public string StoreGameId { get; set; } = string.Empty;
        }
    }
}
