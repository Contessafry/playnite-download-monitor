using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace DownloadMonitor.Core
{
    /// <summary>
    /// UI-facing wrapper that updates in place so bindings receive PropertyChanged
    /// on every poll tick without replacing collection items.
    /// </summary>
    public sealed class DownloadItemViewModel : INotifyPropertyChanged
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
        private bool _isActivelyTransferring;

        public event PropertyChangedEventHandler? PropertyChanged;

        public StoreKind Store
        {
            get => _store;
            private set => SetField(ref _store, value);
        }

        public string StoreGameId
        {
            get => _storeGameId;
            private set => SetField(ref _storeGameId, value ?? string.Empty);
        }

        public Guid? PlayniteGameId
        {
            get => _playniteGameId;
            private set => SetField(ref _playniteGameId, value);
        }

        public string Name
        {
            get => _name;
            private set => SetField(ref _name, value ?? string.Empty);
        }

        public string InstallDirectory
        {
            get => _installDirectory;
            private set => SetField(ref _installDirectory, value ?? string.Empty);
        }

        public DownloadKind Kind
        {
            get => _kind;
            private set => SetField(ref _kind, value);
        }

        public DownloadPhase Phase
        {
            get => _phase;
            private set => SetField(ref _phase, value);
        }

        public double? Progress
        {
            get => _progress;
            private set => SetField(ref _progress, value);
        }

        public long? BytesDone
        {
            get => _bytesDone;
            private set => SetField(ref _bytesDone, value);
        }

        public long? BytesTotal
        {
            get => _bytesTotal;
            private set => SetField(ref _bytesTotal, value);
        }

        public double? BytesPerSecond
        {
            get => _bytesPerSecond;
            private set => SetField(ref _bytesPerSecond, value);
        }

        public double? EtaSeconds
        {
            get => _etaSeconds;
            private set => SetField(ref _etaSeconds, value);
        }

        public bool IsEstimate
        {
            get => _isEstimate;
            private set => SetField(ref _isEstimate, value);
        }

        public DateTime UpdatedAt
        {
            get => _updatedAt;
            private set => SetField(ref _updatedAt, value);
        }

        public bool IsActivelyTransferring
        {
            get => _isActivelyTransferring;
            private set => SetField(ref _isActivelyTransferring, value);
        }

        public string Key => Store + ":" + StoreGameId + ":" + (PlayniteGameId.HasValue ? PlayniteGameId.Value.ToString("N") : string.Empty);

        public void Apply(DownloadStatus status)
        {
            if (status == null)
            {
                return;
            }

            Store = status.Store;
            StoreGameId = status.StoreGameId;
            PlayniteGameId = status.PlayniteGameId;
            Name = status.Name;
            InstallDirectory = status.InstallDirectory;
            Kind = status.Kind;
            Phase = status.Phase;
            Progress = status.Progress;
            BytesDone = status.BytesDone;
            BytesTotal = status.BytesTotal;
            BytesPerSecond = status.BytesPerSecond;
            EtaSeconds = status.EtaSeconds;
            IsEstimate = status.IsEstimate;
            UpdatedAt = status.UpdatedAt;
            IsActivelyTransferring = status.IsActivelyTransferring;
        }

        public static DownloadItemViewModel FromStatus(DownloadStatus status)
        {
            var vm = new DownloadItemViewModel();
            vm.Apply(status);
            return vm;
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
