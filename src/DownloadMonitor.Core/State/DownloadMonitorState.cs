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
        private List<DownloadStatus> _activeSnapshot = new List<DownloadStatus>();
        private List<DownloadStatus> _queuedSnapshot = new List<DownloadStatus>();
        private bool _hasActive;
        private bool _hasAny;
        private DownloadStatus? _primary;
        private bool _queueOpen;
        private int _activeCount;

        public static DownloadMonitorState Instance => LazyInstance.Value;

        public event PropertyChangedEventHandler? PropertyChanged;

        public ObservableCollection<DownloadItemViewModel> Active { get; } = new ObservableCollection<DownloadItemViewModel>();

        public ObservableCollection<DownloadItemViewModel> Queued { get; } = new ObservableCollection<DownloadItemViewModel>();

        public ObservableCollection<DownloadItemViewModel> All { get; } = new ObservableCollection<DownloadItemViewModel>();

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

        public bool HasAny
        {
            get
            {
                lock (_gate)
                {
                    return _hasAny;
                }
            }
        }

        public int ActiveCount
        {
            get
            {
                lock (_gate)
                {
                    return _activeCount;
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

        public IReadOnlyList<DownloadStatus> GetActiveSnapshot()
        {
            lock (_gate)
            {
                return _activeSnapshot.Select(item => item.Clone()).ToList();
            }
        }

        public IReadOnlyList<DownloadStatus> GetQueuedSnapshot()
        {
            lock (_gate)
            {
                return _queuedSnapshot.Select(item => item.Clone()).ToList();
            }
        }

        public DownloadStatus? ForGame(Guid gameId)
        {
            return GetActiveForGame(gameId, null, null, null);
        }

        public DownloadStatus? GetActiveForGame(Guid gameId)
        {
            return GetActiveForGame(gameId, null, null, null);
        }

        public DownloadStatus? GetActiveForGame(Guid gameId, string? storeGameId, string? installDirectory, string? name)
        {
            lock (_gate)
            {
                foreach (var item in _activeSnapshot)
                {
                    if (MatchesGame(item, gameId, storeGameId, installDirectory, name))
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
                .Where(item => item != null && item.IsActivePhase && !item.IsComplete)
                .Select(item => item.Clone())
                .OrderByDescending(item => item.IsActivelyTransferring)
                .ThenByDescending(item => item.Phase == DownloadPhase.Downloading)
                .ThenByDescending(item => item.UpdatedAt)
                .ToList();

            var active = next.Where(item => item.IsActivelyTransferring).ToList();
            var queued = next.Where(item => item.IsQueuedOrPaused || !item.IsActivelyTransferring).ToList();

            lock (_gate)
            {
                _snapshot = next;
                _activeSnapshot = active;
                _queuedSnapshot = queued;
                _hasActive = active.Count > 0;
                _hasAny = next.Count > 0;
                _activeCount = active.Count;
                _primary = active.Count > 0 ? active[0] : null;
            }

            SyncCollection(Active, active);
            SyncCollection(Queued, queued);
            SyncCollection(All, next);

            OnPropertyChanged(nameof(Active));
            OnPropertyChanged(nameof(Queued));
            OnPropertyChanged(nameof(All));
            OnPropertyChanged(nameof(HasActive));
            OnPropertyChanged(nameof(HasAny));
            OnPropertyChanged(nameof(ActiveCount));
            OnPropertyChanged(nameof(TotalCount));
            OnPropertyChanged(nameof(Primary));
            Tick++;
            OnPropertyChanged(nameof(Tick));
        }

        public int Tick { get; private set; }

        public int TotalCount
        {
            get
            {
                lock (_gate)
                {
                    return _snapshot.Count;
                }
            }
        }

        public void ToggleQueue()
        {
            QueueOpen = !QueueOpen;
        }

        private static void SyncCollection(ObservableCollection<DownloadItemViewModel> target, List<DownloadStatus> source)
        {
            var remaining = new List<DownloadItemViewModel>(target);
            for (var i = 0; i < source.Count; i++)
            {
                var status = source[i];
                var matchIndex = FindMatch(remaining, status);
                if (matchIndex >= 0)
                {
                    var existing = remaining[matchIndex];
                    remaining.RemoveAt(matchIndex);
                    existing.Apply(status);
                    var currentIndex = target.IndexOf(existing);
                    if (currentIndex != i && currentIndex >= 0)
                    {
                        target.Move(currentIndex, i);
                    }
                }
                else
                {
                    target.Insert(i, DownloadItemViewModel.FromStatus(status));
                }
            }

            foreach (var leftover in remaining)
            {
                target.Remove(leftover);
            }
        }

        private static bool MatchesGame(DownloadStatus item, Guid gameId, string? storeGameId, string? installDirectory, string? name)
        {
            if (item.PlayniteGameId.HasValue && item.PlayniteGameId.Value == gameId)
            {
                return true;
            }

            if (!string.IsNullOrWhiteSpace(storeGameId) &&
                string.Equals(item.StoreGameId, storeGameId, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (PathNormalizer.EqualsNormalized(item.InstallDirectory, installDirectory))
            {
                return true;
            }

            return !string.IsNullOrWhiteSpace(name) &&
                   string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase);
        }

        private static int FindMatch(List<DownloadItemViewModel> items, DownloadStatus status)
        {
            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (item.Store == status.Store &&
                    string.Equals(item.StoreGameId, status.StoreGameId, StringComparison.OrdinalIgnoreCase) &&
                    item.PlayniteGameId == status.PlayniteGameId)
                {
                    return i;
                }
            }

            return -1;
        }

        private void OnPropertyChanged([CallerMemberName] string? name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
