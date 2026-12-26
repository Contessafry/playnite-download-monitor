using System;
using System.Collections.Generic;

namespace DownloadMonitor.Core
{
    public sealed class SystemFallbackProvider : IDownloadProvider
    {
        private readonly IFileSystem _fileSystem;
        private readonly IClock _clock;
        private readonly IGameCatalog _catalog;
        private readonly IActivitySignal _activity;
        private readonly SpeedEstimator _speed;
        private readonly Dictionary<GuidKey, Sample> _samples = new Dictionary<GuidKey, Sample>();
        private readonly TimeSpan _recentWriteWindow;
        private readonly long _minimumGrowthBytes;

        public SystemFallbackProvider(
            IFileSystem fileSystem,
            IClock clock,
            IGameCatalog catalog,
            IActivitySignal? activity = null,
            SpeedEstimator? speed = null)
        {
            _fileSystem = fileSystem;
            _clock = clock;
            _catalog = catalog;
            _activity = activity ?? NullActivitySignal.Instance;
            _speed = speed ?? new SpeedEstimator();
            _recentWriteWindow = TimeSpan.FromSeconds(20);
            _minimumGrowthBytes = 256 * 1024;
        }

        public StoreKind Store => StoreKind.Other;

        public bool IsAvailable => true;

        public IReadOnlyList<DownloadStatus> Poll()
        {
            return Poll(Array.Empty<DownloadStatus>());
        }

        public IReadOnlyList<DownloadStatus> Poll(IReadOnlyList<DownloadStatus> dedicated)
        {
            var results = new List<DownloadStatus>();
            IReadOnlyList<GameMatchInput> games;
            try
            {
                games = _catalog.GetGames() ?? Array.Empty<GameMatchInput>();
            }
            catch
            {
                return results;
            }

            var now = _clock.UtcNow;
            var ioHint = SafeActivity();
            var activeKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var game in games)
            {
                if (string.IsNullOrWhiteSpace(game.InstallDirectory) || IsCovered(game, dedicated))
                {
                    continue;
                }

                DirectoryMetrics metrics;
                try
                {
                    metrics = _fileSystem.GetDirectoryMetrics(game.InstallDirectory);
                }
                catch
                {
                    continue;
                }

                if (!metrics.Exists)
                {
                    continue;
                }

                var key = new GuidKey(game.PlayniteGameId);
                _samples.TryGetValue(key, out var previous);
                var grew = previous.HasValue && metrics.TotalBytes >= previous.Bytes + _minimumGrowthBytes;
                var recentWrite = metrics.LastWriteUtc != DateTime.MinValue && now - metrics.LastWriteUtc <= _recentWriteWindow;
                var incomplete = game.InstallSize.HasValue && game.InstallSize.Value > 0 && (ulong)Math.Max(metrics.TotalBytes, 0) < game.InstallSize.Value;
                var firstSeenRecent = !previous.HasValue && recentWrite && (!game.IsInstalled || incomplete);

                double? progress = null;
                long? total = null;
                if (game.InstallSize.HasValue && game.InstallSize.Value > 0)
                {
                    total = (long)Math.Min(game.InstallSize.Value, (ulong)long.MaxValue);
                    progress = Math.Min(1d, (double)metrics.TotalBytes / game.InstallSize.Value);
                }

                // No hold timer: a finished folder (100% or installed and idle) drops immediately.
                var finished = (progress.HasValue && progress.Value >= 1d) ||
                               (game.IsInstalled && !grew && !incomplete);
                var active = !finished && (grew || firstSeenRecent);
                _samples[key] = new Sample(metrics.TotalBytes, metrics.LastWriteUtc, DateTime.MinValue, true);
                var speed = _speed.Update(game.PlayniteGameId.ToString("N"), metrics.TotalBytes, now) ?? ioHint;
                activeKeys.Add(game.PlayniteGameId.ToString("N"));

                if (!active)
                {
                    continue;
                }

                var status = new DownloadStatus
                {
                    Store = game.Store,
                    StoreGameId = game.StoreGameId,
                    PlayniteGameId = game.PlayniteGameId,
                    Name = game.Name,
                    InstallDirectory = game.InstallDirectory,
                    Kind = game.IsInstalled ? DownloadKind.Update : DownloadKind.Install,
                    Phase = DownloadPhase.Downloading,
                    Progress = progress,
                    BytesDone = metrics.TotalBytes,
                    BytesTotal = total,
                    BytesPerSecond = speed,
                    EtaSeconds = SpeedEstimator.ComputeEtaSeconds(metrics.TotalBytes, total, speed),
                    IsEstimate = true,
                    UpdatedAt = now
                };
                results.Add(status);
            }

            _speed.ForgetMissing(activeKeys);
            return results;
        }

        private static bool IsCovered(GameMatchInput game, IReadOnlyList<DownloadStatus> dedicated)
        {
            if (dedicated == null)
            {
                return false;
            }

            foreach (var status in dedicated)
            {
                if (status.PlayniteGameId.HasValue && status.PlayniteGameId.Value == game.PlayniteGameId)
                {
                    return true;
                }

                if (game.Store != StoreKind.Other &&
                    status.Store == game.Store &&
                    !string.IsNullOrWhiteSpace(game.StoreGameId) &&
                    string.Equals(status.StoreGameId, game.StoreGameId, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                if (PathNormalizer.EqualsNormalized(status.InstallDirectory, game.InstallDirectory))
                {
                    return true;
                }
            }

            return false;
        }

        private double? SafeActivity()
        {
            try
            {
                return _activity.TryGetBytesPerSecond();
            }
            catch
            {
                return null;
            }
        }

        private readonly struct GuidKey : IEquatable<GuidKey>
        {
            public GuidKey(Guid id)
            {
                Id = id;
            }

            public Guid Id { get; }

            public bool Equals(GuidKey other) => Id.Equals(other.Id);
            public override bool Equals(object? obj) => obj is GuidKey other && Equals(other);
            public override int GetHashCode() => Id.GetHashCode();
        }

        private readonly struct Sample
        {
            public Sample(long bytes, DateTime lastWriteUtc, DateTime activeUntil, bool hasValue)
            {
                Bytes = bytes;
                LastWriteUtc = lastWriteUtc;
                ActiveUntil = activeUntil;
                HasValue = hasValue;
            }

            public long Bytes { get; }
            public DateTime LastWriteUtc { get; }
            public DateTime ActiveUntil { get; }
            public bool HasValue { get; }
        }
    }
}
