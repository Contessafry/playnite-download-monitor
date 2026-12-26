using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace DownloadMonitor.Core
{
    /// <summary>
    /// Live per-game lookup used by Game Card and Game Details. Always reads the
    /// current Active snapshot; never keeps a finished DownloadItemViewModel.
    /// </summary>
    public sealed class GameDownloadSession : INotifyPropertyChanged
    {
        private readonly DownloadMonitorState _state;
        private Guid _gameId;
        private string _storeGameId = string.Empty;
        private string _installDirectory = string.Empty;
        private string _name = string.Empty;
        private DownloadStatus? _current;
        private bool _hasActiveDownload;

        public GameDownloadSession(DownloadMonitorState state)
        {
            _state = state ?? throw new ArgumentNullException(nameof(state));
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public DownloadStatus? Current => _current;

        public bool HasActiveDownload => _hasActiveDownload;

        public void Attach(Guid gameId, string? storeGameId, string? installDirectory, string? name)
        {
            _gameId = gameId;
            _storeGameId = storeGameId ?? string.Empty;
            _installDirectory = installDirectory ?? string.Empty;
            _name = name ?? string.Empty;
            Refresh();
        }

        public void Clear()
        {
            _gameId = Guid.Empty;
            _storeGameId = string.Empty;
            _installDirectory = string.Empty;
            _name = string.Empty;
            Apply(null);
        }

        public void Refresh()
        {
            if (_gameId == Guid.Empty &&
                string.IsNullOrWhiteSpace(_storeGameId) &&
                string.IsNullOrWhiteSpace(_installDirectory) &&
                string.IsNullOrWhiteSpace(_name))
            {
                Apply(null);
                return;
            }

            Apply(_state.GetActiveForGame(_gameId, _storeGameId, _installDirectory, _name));
        }

        private void Apply(DownloadStatus? status)
        {
            var active = status != null && status.IsActivelyTransferring && !status.IsComplete;
            _current = active ? status : null;
            _hasActiveDownload = active;
            OnPropertyChanged(nameof(Current));
            OnPropertyChanged(nameof(HasActiveDownload));
        }

        private void OnPropertyChanged([CallerMemberName] string? name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
