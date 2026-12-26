using System;
using System.Collections.Generic;

namespace DownloadMonitor.Core
{
    public static class DownloadDeduplicator
    {
        public static IReadOnlyList<DownloadStatus> Merge(
            IReadOnlyList<DownloadStatus> dedicated,
            IReadOnlyList<DownloadStatus> fallback)
        {
            var merged = new List<DownloadStatus>();
            if (dedicated != null)
            {
                foreach (var item in dedicated)
                {
                    merged.Add(item.Clone());
                }
            }

            if (fallback == null)
            {
                return merged;
            }

            foreach (var estimate in fallback)
            {
                var existing = FindMatch(merged, estimate);
                if (existing == null)
                {
                    merged.Add(estimate.Clone());
                    continue;
                }

                if (!existing.Progress.HasValue && estimate.Progress.HasValue)
                {
                    existing.Progress = estimate.Progress;
                    existing.IsEstimate = true;
                }

                if (!existing.BytesDone.HasValue && estimate.BytesDone.HasValue)
                {
                    existing.BytesDone = estimate.BytesDone;
                }

                if (!existing.BytesTotal.HasValue && estimate.BytesTotal.HasValue)
                {
                    existing.BytesTotal = estimate.BytesTotal;
                }

                if (!existing.BytesPerSecond.HasValue && estimate.BytesPerSecond.HasValue)
                {
                    existing.BytesPerSecond = estimate.BytesPerSecond;
                }

                if (!existing.PlayniteGameId.HasValue && estimate.PlayniteGameId.HasValue)
                {
                    existing.PlayniteGameId = estimate.PlayniteGameId;
                }

                if (!existing.EtaSeconds.HasValue)
                {
                    existing.EtaSeconds = SpeedEstimator.ComputeEtaSeconds(existing.BytesDone, existing.BytesTotal, existing.BytesPerSecond);
                }
            }

            return merged;
        }

        private static DownloadStatus? FindMatch(List<DownloadStatus> items, DownloadStatus candidate)
        {
            foreach (var item in items)
            {
                if (item.PlayniteGameId.HasValue && candidate.PlayniteGameId.HasValue &&
                    item.PlayniteGameId.Value == candidate.PlayniteGameId.Value)
                {
                    return item;
                }

                if (item.Store == candidate.Store &&
                    !string.IsNullOrWhiteSpace(item.StoreGameId) &&
                    string.Equals(item.StoreGameId, candidate.StoreGameId, StringComparison.OrdinalIgnoreCase))
                {
                    return item;
                }

                if (PathNormalizer.EqualsNormalized(item.InstallDirectory, candidate.InstallDirectory))
                {
                    return item;
                }
            }

            return null;
        }
    }
}
