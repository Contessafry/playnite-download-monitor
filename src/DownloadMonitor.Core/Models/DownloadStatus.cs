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
    }
}
