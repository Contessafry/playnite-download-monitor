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
        private readonly SemaphoreSlim _pollLock = new SemaphoreSlim(1, 1);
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
            _activeInterval = activeInterval ?? TimeSpan.FromSeconds(1);
            _idleInterval = idleInterval ?? TimeSpan.FromSeconds(1);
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
                    if (status == null || status.IsComplete)
                    {
                        continue;
                    }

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

            var liveFallback = new List<DownloadStatus>();
            foreach (var status in fallback)
            {
                if (status == null || status.IsComplete)
                {
                    continue;
                }

                _matcher.Apply(status, games);
                liveFallback.Add(status);
            }

            return DownloadDeduplicator.Merge(dedicated, liveFallback);
        }

        public void Publish(IReadOnlyList<DownloadStatus> snapshot)
        {
            void Apply()
            {
                try
                {
                    _state.Replace(snapshot);
                }
                catch
                {
                    // Never throw into the UI dispatcher.
                }
            }

            if (_marshal != null)
            {
                try
                {
                    _marshal(Apply);
                }
                catch
                {
                    Apply();
                }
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
            _pollLock.Dispose();
        }

        private async Task RunAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                IReadOnlyList<DownloadStatus> snapshot = Array.Empty<DownloadStatus>();
                var entered = false;
                try
                {
                    entered = await _pollLock.WaitAsync(0, token).ConfigureAwait(false);
                    if (entered)
                    {
                        snapshot = PollOnce();
                        Publish(snapshot);
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                    snapshot = Array.Empty<DownloadStatus>();
                }
                finally
                {
                    if (entered)
                    {
                        try
                        {
                            _pollLock.Release();
                        }
                        catch
                        {
                        }
                    }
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
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }
}
