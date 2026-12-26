using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;

namespace DownloadMonitor.Core
{
    public sealed class DownloadMonitorState : INotifyPropertyChanged
    {
        private static readonly Lazy<DownloadMonitorState> LazyInstance =
            new Lazy<DownloadMonitorState>(() => new DownloadMonitorState());

        private readonly object _gate = new object();
        private List<DownloadStatus> _snapshot = new List<DownloadStatus>();
        private bool _hasActive;
        private DownloadStatus? _primary;
        private bool _queueOpen;

        public static DownloadMonitorState Instance => LazyInstance.Value;

        public event PropertyChangedEventHandler? PropertyChanged;

        public ObservableCollection<DownloadStatus> Active { get; } = new ObservableCollection<DownloadStatus>();

        public bool HasActive
        {
            get
            {
                lock (_gate)
                {
                    return _hasActive;
                }
            }
        }

        public DownloadStatus? Primary
        {
            get
            {
                lock (_gate)
                {
                    return _primary;
                }
            }
        }

        public bool QueueOpen
        {
            get
            {
                lock (_gate)
                {
                    return _queueOpen;
                }
            }
            set
            {
                lock (_gate)
                {
                    if (_queueOpen == value)
                    {
                        return;
                    }

                    _queueOpen = value;
                }

                OnPropertyChanged();
            }
        }

        public IReadOnlyList<DownloadStatus> GetSnapshot()
        {
            lock (_gate)
            {
                return _snapshot.Select(item => item.Clone()).ToList();
            }
        }

        public DownloadStatus? ForGame(Guid gameId)
        {
            lock (_gate)
            {
                foreach (var item in _snapshot)
                {
                    if (item.PlayniteGameId.HasValue && item.PlayniteGameId.Value == gameId)
                    {
                        return item.Clone();
                    }
                }
            }

            return null;
        }

        public void Replace(IReadOnlyList<DownloadStatus> items)
        {
            var next = (items ?? Array.Empty<DownloadStatus>())
                .Where(item => item != null && item.IsActivePhase)
                .Select(item => item.Clone())
                .OrderByDescending(item => item.Phase == DownloadPhase.Downloading)
                .ThenByDescending(item => item.UpdatedAt)
                .ToList();

            lock (_gate)
            {
                _snapshot = next;
                _hasActive = next.Count > 0;
                _primary = next.Count > 0 ? next[0] : null;
            }

            Active.Clear();
            foreach (var item in next)
            {
                Active.Add(item);
            }

            OnPropertyChanged(nameof(Active));
            OnPropertyChanged(nameof(HasActive));
            OnPropertyChanged(nameof(Primary));
        }

        public void ToggleQueue()
        {
            QueueOpen = !QueueOpen;
        }

        private void OnPropertyChanged([CallerMemberName] string? name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
