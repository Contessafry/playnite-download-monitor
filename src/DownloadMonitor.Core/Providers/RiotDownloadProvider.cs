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
        private readonly string? _installsJson;
        private readonly string? _metadataDirectory;

        public RiotDownloadProvider(IFileSystem fileSystem, string? installsJson, string? metadataDirectory)
        {
            _fileSystem = fileSystem;
            _installsJson = installsJson;
            _metadataDirectory = metadataDirectory;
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

            // Active byte progress is not available without the lockfile API.
            return Array.Empty<DownloadStatus>();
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
