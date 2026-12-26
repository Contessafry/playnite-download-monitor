using System;
using System.Collections.Generic;

namespace DownloadMonitor.Core
{
    public sealed class DownloadMonitorEngine : IDisposable
    {
        private readonly HttpGetClient? _ownedHttp;

        public DownloadMonitorEngine(
            IFileSystem fileSystem,
            IClock clock,
            IHttpGetClient http,
            IGameCatalog catalog,
            IDeliveryOptimizationSource deliveryOptimization,
            IActivitySignal activity,
            StorePaths paths,
            DownloadMonitorState state,
            Action<Action>? marshal = null,
            HttpGetClient? ownedHttp = null)
        {
            _ownedHttp = ownedHttp;
            State = state;
            var ioSampler = WindowsProcessIoSampler.Instance;
            var steam = new SteamDownloadProvider(fileSystem, clock, paths.SteamRoot, ioSampler: ioSampler);
            var epic = new EpicDownloadProvider(fileSystem, clock, paths.EpicManifestsDirectory, paths.EpicPendingDirectory, paths.EpicLogPath, ioSampler: ioSampler);
            var xbox = new XboxDownloadProvider(fileSystem, clock, deliveryOptimization, catalog, paths.XboxGamesDirectory, ioSampler: ioSampler);
            var battleNet = new BattleNetDownloadProvider(fileSystem, http, clock, paths.BattleNetAgentDirectory, paths.BattleNetAgentBaseUrl, catalog, ioSampler: ioSampler);
            var riot = new RiotDownloadProvider(fileSystem, clock, paths.RiotInstallsJson, paths.RiotMetadataDirectory, ioSampler: ioSampler);
            Riot = riot;
            Fallback = new SystemFallbackProvider(fileSystem, clock, catalog, activity);
            Orchestrator = new DownloadMonitorOrchestrator(
                new IDownloadProvider[] { steam, epic, xbox, battleNet, riot },
                Fallback,
                catalog,
                state,
                marshal);
        }

        public static DownloadMonitorEngine CreateDefault(
            IGameCatalog catalog,
            IDeliveryOptimizationSource? deliveryOptimization = null,
            IActivitySignal? activity = null,
            Action<Action>? marshal = null)
        {
            var fileSystem = new PhysicalFileSystem();
            var http = new HttpGetClient(TimeSpan.FromMilliseconds(700));
            var engine = new DownloadMonitorEngine(
                fileSystem,
                new SystemClock(),
                http,
                catalog,
                deliveryOptimization ?? NullDeliveryOptimizationSource.Instance,
                activity ?? NullActivitySignal.Instance,
                StorePaths.FromEnvironment(fileSystem),
                DownloadMonitorState.Instance,
                marshal,
                http);
            return engine;
        }

        public DownloadMonitorState State { get; }
        public DownloadMonitorOrchestrator Orchestrator { get; }
        public SystemFallbackProvider Fallback { get; }
        public RiotDownloadProvider Riot { get; }

        public void Start() => Orchestrator.Start();

        public void Stop() => Orchestrator.Stop();

        public void Dispose()
        {
            Orchestrator.Dispose();
            _ownedHttp?.Dispose();
        }
    }
}
