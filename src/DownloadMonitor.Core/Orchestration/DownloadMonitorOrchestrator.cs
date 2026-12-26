using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace DownloadMonitor.Core
{
    public sealed class DownloadMonitorOrchestrator : IDisposable
    {
        private readonly IReadOnlyList<IDownloadProvider> _providers;
        private readonly SystemFallbackProvider _fallback;
        private readonly IGameCatalog _catalog;
        private readonly GameMatcher _matcher;
        private readonly DownloadMonitorState _state;
        private readonly Action<Action>? _marshal;
        private readonly TimeSpan _activeInterval;
        private readonly TimeSpan _idleInterval;
        private readonly object _gate = new object();
        private CancellationTokenSource? _cts;
        private Task? _loop;

        public DownloadMonitorOrchestrator(
            IReadOnlyList<IDownloadProvider> providers,
            SystemFallbackProvider fallback,
            IGameCatalog catalog,
            DownloadMonitorState state,
            Action<Action>? marshal = null,
            TimeSpan? activeInterval = null,
            TimeSpan? idleInterval = null)
        {
            _providers = providers;
            _fallback = fallback;
            _catalog = catalog;
            _matcher = new GameMatcher();
            _state = state;
            _marshal = marshal;
            _activeInterval = activeInterval ?? TimeSpan.FromSeconds(2);
            _idleInterval = idleInterval ?? TimeSpan.FromSeconds(5);
        }

        public IReadOnlyList<DownloadStatus> PollOnce()
        {
            var dedicated = new List<DownloadStatus>();
            foreach (var provider in _providers)
            {
                IReadOnlyList<DownloadStatus> polled;
                try
                {
                    polled = provider.Poll() ?? Array.Empty<DownloadStatus>();
                }
                catch
                {
                    continue;
                }

                foreach (var status in polled)
                {
                    dedicated.Add(status);
                }
            }

            IReadOnlyList<GameMatchInput> games;
            try
            {
                games = _catalog.GetGames() ?? Array.Empty<GameMatchInput>();
            }
            catch
            {
                games = Array.Empty<GameMatchInput>();
            }

            foreach (var status in dedicated)
            {
                _matcher.Apply(status, games);
            }

            IReadOnlyList<DownloadStatus> fallback;
            try
            {
                fallback = _fallback.Poll(dedicated);
            }
            catch
            {
                fallback = Array.Empty<DownloadStatus>();
            }

            foreach (var status in fallback)
            {
                _matcher.Apply(status, games);
            }

            return DownloadDeduplicator.Merge(dedicated, fallback);
        }

        public void Publish(IReadOnlyList<DownloadStatus> snapshot)
        {
            void Apply() => _state.Replace(snapshot);
            if (_marshal != null)
            {
                _marshal(Apply);
            }
            else
            {
                Apply();
            }
        }

        public void Start()
        {
            lock (_gate)
            {
                if (_loop != null)
                {
                    return;
                }

                _cts = new CancellationTokenSource();
                var token = _cts.Token;
                _loop = Task.Run(() => RunAsync(token), token);
            }
        }

        public void Stop()
        {
            CancellationTokenSource? cts;
            Task? loop;
            lock (_gate)
            {
                cts = _cts;
                loop = _loop;
                _cts = null;
                _loop = null;
            }

            try
            {
                cts?.Cancel();
                loop?.Wait(TimeSpan.FromSeconds(2));
            }
            catch
            {
                // Ignore shutdown races.
            }
            finally
            {
                cts?.Dispose();
            }
        }

        public void Dispose()
        {
            Stop();
        }

        private async Task RunAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                IReadOnlyList<DownloadStatus> snapshot;
                try
                {
                    snapshot = PollOnce();
                    Publish(snapshot);
                }
                catch
                {
                    snapshot = Array.Empty<DownloadStatus>();
                }

                var delay = snapshot.Count > 0 ? _activeInterval : _idleInterval;
                try
                {
                    await Task.Delay(delay, token).ConfigureAwait(false);
                }
                catch (TaskCanceledException)
                {
                    break;
                }
            }
        }
    }
}
