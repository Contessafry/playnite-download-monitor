using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DownloadMonitor.Core;
using DownloadMonitor.Plugin.Host;
using DownloadMonitor.Plugin.UI;
using Playnite.SDK;
using Playnite.SDK.Events;
using Playnite.SDK.Plugins;

namespace DownloadMonitor.Plugin
{
    public class DownloadMonitorPlugin : GenericPlugin
    {
        public static readonly Guid PluginId = Guid.Parse("a3f8c2e1-7b94-4d6a-9c15-2e8f0b4d7a61");

        private readonly DownloadMonitorEngine _engine;

        public DownloadMonitorPlugin(IPlayniteAPI playniteAPI) : base(playniteAPI)
        {
            Properties = new GenericPluginProperties
            {
                HasSettings = false
            };

            var catalog = new PlayniteGameCatalog(playniteAPI);
            _engine = DownloadMonitorEngine.CreateDefault(
                catalog,
                new WindowsDeliveryOptimizationSource(),
                new WindowsActivitySignal(),
                MarshalToUi);

            AddCustomElementSupport(new AddCustomElementSupportArgs
            {
                SourceName = "DownloadMonitor",
                ElementList = new List<string>
                {
                    "TopBarIndicator",
                    "Queue",
                    "GameCardBadge",
                    "GameDetailsProgress"
                }
            });

            AddSettingsSupport(new AddSettingsSupportArgs
            {
                SourceName = "DownloadMonitor",
                SettingsRoot = nameof(MonitorState)
            });
        }

        public override Guid Id => PluginId;

        public DownloadMonitorState MonitorState => DownloadMonitorState.Instance;

        public override void OnApplicationStarted(OnApplicationStartedEventArgs args)
        {
            _engine.Start();
        }

        public override void OnApplicationStopped(OnApplicationStoppedEventArgs args)
        {
            _engine.Stop();
        }

        public override void Dispose()
        {
            _engine.Dispose();
            base.Dispose();
        }

        public override Control GetGameViewControl(GetGameViewControlArgs args)
        {
            if (args == null || string.IsNullOrWhiteSpace(args.Name))
            {
                return null!;
            }

            switch (args.Name)
            {
                case "TopBarIndicator":
                    return new TopBarIndicatorControl();
                case "Queue":
                    return new QueueControl();
                case "GameCardBadge":
                    return new GameCardBadgeControl();
                case "GameDetailsProgress":
                    return new GameDetailsProgressControl();
                default:
                    return null!;
            }
        }

        private static void MarshalToUi(Action action)
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null || dispatcher.CheckAccess())
            {
                action();
                return;
            }

            dispatcher.BeginInvoke(action, DispatcherPriority.Background);
        }
    }
}
