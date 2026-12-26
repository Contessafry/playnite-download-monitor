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
        private readonly SpeedEstimator _speed;
        private readonly IProcessIoSampler _ioSampler;
        private readonly IoProgressTracker _ioProgress = new IoProgressTracker();
        private readonly Dictionary<string, long> _previousBytes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        public XboxDownloadProvider(
            IFileSystem fileSystem,
            IClock clock,
            IDeliveryOptimizationSource deliveryOptimization,
            IGameCatalog catalog,
            string? xboxGamesDirectory,
            SpeedEstimator? speed = null,
            IProcessIoSampler? ioSampler = null)
        {
            _fileSystem = fileSystem;
            _clock = clock;
            _deliveryOptimization = deliveryOptimization;
            _catalog = catalog;
            _xboxGamesDirectory = xboxGamesDirectory;
            _speed = speed ?? new SpeedEstimator();
            _ioSampler = ioSampler ?? NullProcessIoSampler.Instance;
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
                var jobs = string.IsNullOrWhiteSpace(json) ? Array.Empty<DeliveryOptimizationJob>() : ParseJobs(json!);
                var xboxGames = new List<GameMatchInput>();
                foreach (var game in SafeGames())
                {
                    if (game.Store == StoreKind.Xbox)
                    {
                        xboxGames.Add(game);
                    }
                }

                var now = _clock.UtcNow;
                var writeBytes = IoProgressFallback.SampleWrite(_ioSampler, StoreProcessNames.Xbox);
                var activeKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var job in jobs)
                {
                    var match = MatchJob(job, xboxGames);
                    if (match == null)
                    {
                        continue;
                    }

                    var paused = string.Equals(job.Status, "Paused", StringComparison.OrdinalIgnoreCase);
                    var queued = string.Equals(job.Status, "Queued", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(job.Status, "Transferred", StringComparison.OrdinalIgnoreCase);
                    if (!IsActiveStatus(job.Status) && !queued)
                    {
                        continue;
                    }

                    double? progress = null;
                    if (job.FileSize > 0)
                    {
                        progress = Math.Min(1d, (double)job.TotalBytesDownloaded / job.FileSize);
                    }

                    var folderBytes = Measure(match.InstallDirectory);
                    var grew = false;
                    var key = match.StoreGameId ?? match.PlayniteGameId.ToString("N");
                    if (_previousBytes.TryGetValue(key, out var previous))
                    {
                        grew = folderBytes > previous;
                    }

                    _previousBytes[key] = folderBytes;
                    var done = Math.Max(job.TotalBytesDownloaded, folderBytes);
                    if (job.FileSize > 0)
                    {
                        progress = Math.Min(1d, (double)done / job.FileSize);
                    }

                    var idleQueued = !paused &&
                                     (queued || job.TotalBytesDownloaded <= 0) &&
                                     !grew &&
                                     (!progress.HasValue || progress.Value <= 0);

                    var status = new DownloadStatus
                    {
                        Store = StoreKind.Xbox,
                        StoreGameId = match.StoreGameId ?? string.Empty,
                        PlayniteGameId = match.PlayniteGameId,
                        Name = match.Name,
                        InstallDirectory = match.InstallDirectory,
                        Kind = match.IsInstalled ? DownloadKind.Update : DownloadKind.Install,
                        Phase = paused ? DownloadPhase.Paused : idleQueued ? DownloadPhase.Queued : DownloadPhase.Downloading,
                        Progress = progress,
                        BytesDone = done,
                        BytesTotal = job.FileSize > 0 ? job.FileSize : (long?)null,
                        IsEstimate = folderBytes > job.TotalBytesDownloaded,
                        UpdatedAt = now
                    };
                    IoProgressFallback.Apply(status, _ioProgress, key, writeBytes);
                    ProgressMath.ApplySpeedAndEta(status, _speed, key, now, null);
                    activeKeys.Add(key);
                    results.Add(status);
                }

                foreach (var game in xboxGames)
                {
                    if (results.Exists(item => item.PlayniteGameId == game.PlayniteGameId))
                    {
                        continue;
                    }

                    var folderBytes = Measure(game.InstallDirectory);
                    var key = string.IsNullOrWhiteSpace(game.StoreGameId) ? game.PlayniteGameId.ToString("N") : game.StoreGameId;
                    var grew = _previousBytes.TryGetValue(key, out var previous) && folderBytes > previous + 64 * 1024;
                    _previousBytes[key] = folderBytes;
                    if (!grew)
                    {
                        continue;
                    }

                    double? progress = null;
                    long? total = null;
                    if (game.InstallSize.HasValue && game.InstallSize.Value > 0)
                    {
                        total = (long)Math.Min(game.InstallSize.Value, (ulong)long.MaxValue);
                        progress = Math.Min(1d, (double)folderBytes / game.InstallSize.Value);
                    }

                    var status = new DownloadStatus
                    {
                        Store = StoreKind.Xbox,
                        StoreGameId = game.StoreGameId,
                        PlayniteGameId = game.PlayniteGameId,
                        Name = game.Name,
                        InstallDirectory = game.InstallDirectory,
                        Kind = game.IsInstalled ? DownloadKind.Update : DownloadKind.Install,
                        Phase = DownloadPhase.Downloading,
                        Progress = progress,
                        BytesDone = folderBytes,
                        BytesTotal = total,
                        IsEstimate = true,
                        UpdatedAt = now
                    };
                    IoProgressFallback.Apply(status, _ioProgress, key, writeBytes);
                    ProgressMath.ApplySpeedAndEta(status, _speed, key, now, null);
                    activeKeys.Add(key);
                    results.Add(status);
                }

                _ioProgress.ForgetMissing(activeKeys);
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
