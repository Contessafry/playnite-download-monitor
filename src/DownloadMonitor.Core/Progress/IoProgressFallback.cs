using System;
using System.Collections.Generic;

namespace DownloadMonitor.Core
{
    internal static class IoProgressFallback
    {
        public static long SampleWrite(IProcessIoSampler sampler, IReadOnlyList<string> processNames)
        {
            try
            {
                return sampler.Sample(processNames).WriteTransferCount;
            }
            catch
            {
                return 0;
            }
        }

        public static void Apply(
            DownloadStatus status,
            IoProgressTracker tracker,
            string key,
            long writeTransferCount)
        {
            if (status == null || tracker == null || string.IsNullOrWhiteSpace(key))
            {
                return;
            }

            if (status.Phase == DownloadPhase.Queued || status.Phase == DownloadPhase.Paused ||
                status.Phase == DownloadPhase.Completed || status.Phase == DownloadPhase.Failed)
            {
                return;
            }

            var total = status.BytesTotal ?? 0;
            var authoritative = status.BytesDone ?? 0;
            if (total <= 0 && authoritative <= 0)
            {
                // Still record a baseline so later deltas can start from a known write count.
                tracker.Integrate(key, 0, 0, writeTransferCount, false);
                return;
            }

            var integrated = tracker.Integrate(key, authoritative, total, writeTransferCount, false);
            if (integrated > authoritative)
            {
                status.BytesDone = integrated;
                status.IsEstimate = true;
                if (total > 0)
                {
                    var progress = ProgressMath.Clamp01((double)integrated / total);
                    status.Progress = progress > IoProgressTracker.IncompleteCap
                        ? IoProgressTracker.IncompleteCap
                        : progress;
                }
            }
            else if (total > 0 && status.Progress.HasValue && status.Progress.Value > IoProgressTracker.IncompleteCap)
            {
                status.Progress = IoProgressTracker.IncompleteCap;
                if (status.BytesDone.HasValue)
                {
                    status.BytesDone = IoProgressTracker.CapIncomplete(status.BytesDone.Value, total, false);
                }
            }
        }
    }
}
