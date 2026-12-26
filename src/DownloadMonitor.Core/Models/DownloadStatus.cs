using System;

namespace DownloadMonitor.Core
{
    public sealed class DownloadStatus
    {
        public StoreKind Store { get; set; }
        public string StoreGameId { get; set; } = string.Empty;
        public Guid? PlayniteGameId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string InstallDirectory { get; set; } = string.Empty;
        public DownloadKind Kind { get; set; }
        public DownloadPhase Phase { get; set; }
        public double? Progress { get; set; }
        public long? BytesDone { get; set; }
        public long? BytesTotal { get; set; }
        public double? BytesPerSecond { get; set; }
        public double? EtaSeconds { get; set; }
        public bool IsEstimate { get; set; }
        public DateTime UpdatedAt { get; set; }

        public DownloadStatus Clone()
        {
            return new DownloadStatus
            {
                Store = Store,
                StoreGameId = StoreGameId,
                PlayniteGameId = PlayniteGameId,
                Name = Name,
                InstallDirectory = InstallDirectory,
                Kind = Kind,
                Phase = Phase,
                Progress = Progress,
                BytesDone = BytesDone,
                BytesTotal = BytesTotal,
                BytesPerSecond = BytesPerSecond,
                EtaSeconds = EtaSeconds,
                IsEstimate = IsEstimate,
                UpdatedAt = UpdatedAt
            };
        }

        public bool IsActivePhase
        {
            get
            {
                return Phase != DownloadPhase.Completed && Phase != DownloadPhase.Failed;
            }
        }

        /// <summary>
        /// True when bytes are moving or the store reports an in-flight download/stage/verify.
        /// Queued items sitting at 0% with 0 B/s are excluded.
        /// </summary>
        public bool IsActivelyTransferring
        {
            get
            {
                if (Phase == DownloadPhase.Completed || Phase == DownloadPhase.Failed ||
                    Phase == DownloadPhase.Queued || Phase == DownloadPhase.Paused)
                {
                    return false;
                }

                if (Phase == DownloadPhase.Downloading || Phase == DownloadPhase.Staging || Phase == DownloadPhase.Verifying)
                {
                    return true;
                }

                var hasProgress = Progress.HasValue && Progress.Value > 0;
                var hasSpeed = BytesPerSecond.HasValue && BytesPerSecond.Value > 0;
                var hasBytes = BytesDone.HasValue && BytesDone.Value > 0;
                return hasProgress || hasSpeed || hasBytes;
            }
        }

        public bool IsQueuedOrPaused
        {
            get
            {
                return Phase == DownloadPhase.Queued || Phase == DownloadPhase.Paused;
            }
        }
    }
}
