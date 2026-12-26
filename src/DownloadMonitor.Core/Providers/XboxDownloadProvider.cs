using System;
using System.Collections.Generic;
using System.Text.Json;

namespace DownloadMonitor.Core
{
    /// <summary>
    /// Xbox / Microsoft Store provider. Delivery Optimization jobs have no documented
    /// package identifier, so mapped progress is best-effort. Unmapped activity is left
    /// to the system fallback.
    /// </summary>
    public sealed class XboxDownloadProvider : IDownloadProvider
    {
        private readonly IFileSystem _fileSystem;
        private readonly IClock _clock;
        private readonly IDeliveryOptimizationSource _deliveryOptimization;
        private readonly IGameCatalog _catalog;
        private readonly string? _xboxGamesDirectory;

        public XboxDownloadProvider(
            IFileSystem fileSystem,
            IClock clock,
            IDeliveryOptimizationSource deliveryOptimization,
            IGameCatalog catalog,
            string? xboxGamesDirectory)
        {
            _fileSystem = fileSystem;
            _clock = clock;
            _deliveryOptimization = deliveryOptimization;
            _catalog = catalog;
            _xboxGamesDirectory = xboxGamesDirectory;
        }

        public StoreKind Store => StoreKind.Xbox;

        public bool IsAvailable
        {
            get
            {
                try
                {
                    if (!string.IsNullOrWhiteSpace(_xboxGamesDirectory) && _fileSystem.DirectoryExists(_xboxGamesDirectory!))
                    {
                        return true;
                    }

                    foreach (var game in SafeGames())
                    {
                        if (game.Store == StoreKind.Xbox)
                        {
                            return true;
                        }
                    }
                }
                catch
                {
                    return false;
                }

                return false;
            }
        }

        public IReadOnlyList<DownloadStatus> Poll()
        {
            var results = new List<DownloadStatus>();
            try
            {
                var json = _deliveryOptimization.TryGetStatusJson();
                if (string.IsNullOrWhiteSpace(json))
                {
                    return results;
                }

                var jobs = ParseJobs(json!);
                var xboxGames = new List<GameMatchInput>();
                foreach (var game in SafeGames())
                {
                    if (game.Store == StoreKind.Xbox)
                    {
                        xboxGames.Add(game);
                    }
                }

                var now = _clock.UtcNow;
                foreach (var job in jobs)
                {
                    if (!IsActiveStatus(job.Status))
                    {
                        continue;
                    }

                    var match = MatchJob(job, xboxGames);
                    if (match == null)
                    {
                        continue;
                    }

                    double? progress = null;
                    if (job.FileSize > 0)
                    {
                        progress = Math.Min(1d, (double)job.TotalBytesDownloaded / job.FileSize);
                    }

                    results.Add(new DownloadStatus
                    {
                        Store = StoreKind.Xbox,
                        StoreGameId = match.StoreGameId,
                        PlayniteGameId = match.PlayniteGameId,
                        Name = match.Name,
                        InstallDirectory = match.InstallDirectory,
                        Kind = match.IsInstalled ? DownloadKind.Update : DownloadKind.Install,
                        Phase = string.Equals(job.Status, "Paused", StringComparison.OrdinalIgnoreCase)
                            ? DownloadPhase.Paused
                            : DownloadPhase.Downloading,
                        Progress = progress,
                        BytesDone = job.TotalBytesDownloaded,
                        BytesTotal = job.FileSize > 0 ? job.FileSize : (long?)null,
                        IsEstimate = false,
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

        public static IReadOnlyList<DeliveryOptimizationJob> ParseJobs(string json)
        {
            var jobs = new List<DeliveryOptimizationJob>();
            using (var document = JsonHelp.TryParse(json))
            {
                if (document == null)
                {
                    return jobs;
                }

                if (document.RootElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in document.RootElement.EnumerateArray())
                    {
                        var job = ReadJob(item);
                        if (job != null)
                        {
                            jobs.Add(job);
                        }
                    }
                }
                else if (document.RootElement.ValueKind == JsonValueKind.Object)
                {
                    var job = ReadJob(document.RootElement);
                    if (job != null)
                    {
                        jobs.Add(job);
                    }
                }
            }

            return jobs;
        }

        private static DeliveryOptimizationJob? ReadJob(JsonElement item)
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            return new DeliveryOptimizationJob
            {
                FileId = JsonHelp.GetString(item, "FileId") ?? JsonHelp.GetString(item, "fileId") ?? string.Empty,
                SourceUrl = JsonHelp.GetString(item, "SourceURL") ?? JsonHelp.GetString(item, "sourceURL") ?? string.Empty,
                Status = JsonHelp.GetString(item, "Status") ?? JsonHelp.GetString(item, "status") ?? string.Empty,
                FileSize = JsonHelp.GetInt64(item, "FileSize") ?? JsonHelp.GetInt64(item, "fileSize") ?? 0,
                TotalBytesDownloaded = JsonHelp.GetInt64(item, "TotalBytesDownloaded") ?? JsonHelp.GetInt64(item, "totalBytesDownloaded") ?? 0
            };
        }

        private static bool IsActiveStatus(string status)
        {
            return string.Equals(status, "Downloading", StringComparison.OrdinalIgnoreCase)
                || string.Equals(status, "Paused", StringComparison.OrdinalIgnoreCase);
        }

        private static GameMatchInput? MatchJob(DeliveryOptimizationJob job, List<GameMatchInput> games)
        {
            foreach (var game in games)
            {
                if (string.IsNullOrWhiteSpace(game.StoreGameId))
                {
                    continue;
                }

                if ((!string.IsNullOrWhiteSpace(job.FileId) && job.FileId.IndexOf(game.StoreGameId, StringComparison.OrdinalIgnoreCase) >= 0) ||
                    (!string.IsNullOrWhiteSpace(job.SourceUrl) && job.SourceUrl.IndexOf(game.StoreGameId, StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    return game;
                }
            }

            return null;
        }

        private IReadOnlyList<GameMatchInput> SafeGames()
        {
            try
            {
                return _catalog.GetGames() ?? Array.Empty<GameMatchInput>();
            }
            catch
            {
                return Array.Empty<GameMatchInput>();
            }
        }

        public sealed class DeliveryOptimizationJob
        {
            public string FileId { get; set; } = string.Empty;
            public string SourceUrl { get; set; } = string.Empty;
            public string Status { get; set; } = string.Empty;
            public long FileSize { get; set; }
            public long TotalBytesDownloaded { get; set; }
        }
    }
}
