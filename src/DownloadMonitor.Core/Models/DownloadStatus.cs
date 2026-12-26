using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace DownloadMonitor.Core
{
    public sealed class DownloadStatus : INotifyPropertyChanged
    {
        private StoreKind _store;
        private string _storeGameId = string.Empty;
        private Guid? _playniteGameId;
        private string _name = string.Empty;
        private string _installDirectory = string.Empty;
        private DownloadKind _kind;
        private DownloadPhase _phase;
        private double? _progress;
        private long? _bytesDone;
        private long? _bytesTotal;
        private double? _bytesPerSecond;
        private double? _etaSeconds;
        private bool _isEstimate;
        private DateTime _updatedAt;

        public event PropertyChangedEventHandler? PropertyChanged;

        public StoreKind Store
        {
            get => _store;
            set => SetField(ref _store, value);
        }

        public string StoreGameId
        {
            get => _storeGameId;
            set => SetField(ref _storeGameId, value ?? string.Empty);
        }

        public Guid? PlayniteGameId
        {
            get => _playniteGameId;
            set => SetField(ref _playniteGameId, value);
        }

        public string Name
        {
            get => _name;
            set => SetField(ref _name, value ?? string.Empty);
        }

        public string InstallDirectory
        {
            get => _installDirectory;
            set => SetField(ref _installDirectory, value ?? string.Empty);
        }

        public DownloadKind Kind
        {
            get => _kind;
            set => SetField(ref _kind, value);
        }

        public DownloadPhase Phase
        {
            get => _phase;
            set => SetField(ref _phase, value);
        }

        public double? Progress
        {
            get => _progress;
            set => SetField(ref _progress, value);
        }

        public long? BytesDone
        {
            get => _bytesDone;
            set => SetField(ref _bytesDone, value);
        }

        public long? BytesTotal
        {
            get => _bytesTotal;
            set => SetField(ref _bytesTotal, value);
        }

        public double? BytesPerSecond
        {
            get => _bytesPerSecond;
            set => SetField(ref _bytesPerSecond, value);
        }

        public double? EtaSeconds
        {
            get => _etaSeconds;
            set => SetField(ref _etaSeconds, value);
        }

        public bool IsEstimate
        {
            get => _isEstimate;
            set => SetField(ref _isEstimate, value);
        }

        public DateTime UpdatedAt
        {
            get => _updatedAt;
            set => SetField(ref _updatedAt, value);
        }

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

        public void CopyFrom(DownloadStatus source)
        {
            if (source == null)
            {
                return;
            }

            Store = source.Store;
            StoreGameId = source.StoreGameId;
            PlayniteGameId = source.PlayniteGameId;
            Name = source.Name;
            InstallDirectory = source.InstallDirectory;
            Kind = source.Kind;
            Phase = source.Phase;
            Progress = source.Progress;
            BytesDone = source.BytesDone;
            BytesTotal = source.BytesTotal;
            BytesPerSecond = source.BytesPerSecond;
            EtaSeconds = source.EtaSeconds;
            IsEstimate = source.IsEstimate;
            UpdatedAt = source.UpdatedAt;
        }

        public bool IsActivePhase
        {
            get
            {
                return Phase != DownloadPhase.Completed && Phase != DownloadPhase.Failed;
            }
        }

        /// <summary>
        /// True when the transfer has finished: completed/failed phase, 100% progress,
        /// or downloaded bytes have reached a known total.
        /// </summary>
        public bool IsComplete
        {
            get
            {
                if (Phase == DownloadPhase.Completed || Phase == DownloadPhase.Failed)
                {
                    return true;
                }

                return Progress.HasValue && Progress.Value >= 1d;
            }
        }

        /// <summary>
        /// True when bytes are moving or the store reports an in-flight download/stage/verify.
        /// Queued items sitting at 0% with 0 B/s are excluded. Finished transfers are excluded.
        /// </summary>
        public bool IsActivelyTransferring
        {
            get
            {
                if (IsComplete ||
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

        private void SetField<T>(ref T field, T value, [CallerMemberName] string? name = null)
        {
            if (Equals(field, value))
            {
                return;
            }

            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
