using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace DownloadMonitor.Core
{
    /// <summary>
    /// Theme binding root exposed through Playnite AddSettingsSupport.
    /// Path=OpenDownloadsCommand resolves as {PluginSettings Plugin=DownloadMonitor, Path=OpenDownloadsCommand}.
    /// </summary>
    public sealed class DownloadMonitorSettingsRoot : INotifyPropertyChanged
    {
        private readonly DownloadMonitorState _state;
        private readonly Action<Action>? _marshal;

        public DownloadMonitorSettingsRoot(DownloadMonitorState state, Action openDownloads, Action<Action>? marshal = null)
        {
            _state = state ?? throw new ArgumentNullException(nameof(state));
            _marshal = marshal;
            OpenDownloadsCommand = new RelayCommand(() => InvokeOpen(openDownloads));
            _state.PropertyChanged += OnStateChanged;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public ICommand OpenDownloadsCommand { get; }

        public bool HasActive => _state.HasActive;

        public bool HasActiveDownloads => _state.HasActive;

        public bool HasAny => _state.HasAny;

        public int ActiveDownloadCount => _state.ActiveCount;

        public int ActiveCount => _state.ActiveCount;

        public int TotalDownloadCount => _state.TotalCount;

        public int Tick => _state.Tick;

        private void InvokeOpen(Action openDownloads)
        {
            if (openDownloads == null)
            {
                return;
            }

            if (_marshal != null)
            {
                _marshal(openDownloads);
                return;
            }

            openDownloads();
        }

        private void OnStateChanged(object? sender, PropertyChangedEventArgs e)
        {
            var name = e.PropertyName;
            if (name == nameof(DownloadMonitorState.HasActive) ||
                name == nameof(DownloadMonitorState.HasAny) ||
                name == nameof(DownloadMonitorState.ActiveCount) ||
                name == nameof(DownloadMonitorState.TotalCount) ||
                name == nameof(DownloadMonitorState.Tick) ||
                string.IsNullOrEmpty(name))
            {
                OnPropertyChanged(nameof(HasActive));
                OnPropertyChanged(nameof(HasActiveDownloads));
                OnPropertyChanged(nameof(HasAny));
                OnPropertyChanged(nameof(ActiveDownloadCount));
                OnPropertyChanged(nameof(ActiveCount));
                OnPropertyChanged(nameof(TotalDownloadCount));
                OnPropertyChanged(nameof(Tick));
            }
        }

        private void OnPropertyChanged([CallerMemberName] string? name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
