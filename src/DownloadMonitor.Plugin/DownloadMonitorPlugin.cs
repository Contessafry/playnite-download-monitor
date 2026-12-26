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
        private static readonly ILogger Logger = LogManager.GetLogger();

        public static readonly Guid PluginId = Guid.Parse("a3f8c2e1-7b94-4d6a-9c15-2e8f0b4d7a61");

        private DownloadMonitorEngine? _engine;
        private bool _started;

        public DownloadMonitorPlugin(IPlayniteAPI playniteAPI) : base(playniteAPI)
        {
            Settings = new DownloadMonitorSettingsRoot(
                DownloadMonitorState.Instance,
                OpenDownloads,
                MarshalToUi);

            try
            {
                Properties = new GenericPluginProperties
                {
                    HasSettings = false
                };

                TryLoadResources();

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

                // SettingsRoot is a path relative to the plugin instance.
                // {PluginSettings Plugin=DownloadMonitor, Path=OpenDownloadsCommand} binds Settings.OpenDownloadsCommand.
                AddSettingsSupport(new AddSettingsSupportArgs
                {
                    SourceName = "DownloadMonitor",
                    SettingsRoot = nameof(Settings)
                });
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Download Monitor failed during construction.");
            }
        }

        public override Guid Id => PluginId;

        public DownloadMonitorState MonitorState => DownloadMonitorState.Instance;

        public DownloadMonitorSettingsRoot Settings { get; }

        public override void OnApplicationStarted(OnApplicationStartedEventArgs args)
        {
            try
            {
                if (_started)
                {
                    return;
                }

                _engine?.Start();
                _started = true;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Download Monitor failed to start polling.");
            }
        }

        public override void OnApplicationStopped(OnApplicationStoppedEventArgs args)
        {
            try
            {
                _engine?.Stop();
                _started = false;
                DownloadsOverlay.Close();
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Download Monitor failed to stop.");
            }
        }

        public override void Dispose()
        {
            try
            {
                DownloadsOverlay.Close();
                _engine?.Dispose();
                _engine = null;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Download Monitor dispose failed.");
            }

            try
            {
                base.Dispose();
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Download Monitor base dispose failed.");
            }
        }

        public override Control GetGameViewControl(GetGameViewControlArgs args)
        {
            try
            {
                if (args == null || string.IsNullOrWhiteSpace(args.Name))
                {
                    return null!;
                }

                // Playnite passes args.Name as the suffix after SourceName_ (e.g. GameDetailsProgress).
                var name = args.Name;
                if (name.StartsWith("DownloadMonitor_", StringComparison.OrdinalIgnoreCase))
                {
                    name = name.Substring("DownloadMonitor_".Length);
                }

                switch (name)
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
            catch (Exception ex)
            {
                Logger.Error(ex, "Download Monitor failed to create control.");
                return null!;
            }
        }

        public override IEnumerable<MainMenuItem> GetMainMenuItems(GetMainMenuItemsArgs args)
        {
            var items = new List<MainMenuItem>();
            try
            {
                items.Add(new MainMenuItem
                {
                    Description = "Downloads",
                    MenuSection = "@Download Monitor",
                    Action = _ => OpenDownloads()
                });
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Download Monitor failed to build main menu items.");
            }

            return items;
        }

        private static void OpenDownloads()
        {
            try
            {
                DownloadsOverlay.Show();
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Download Monitor failed to open the downloads overlay.");
            }
        }

        private static void TryLoadResources()
        {
            try
            {
                var app = Application.Current;
                if (app == null)
                {
                    return;
                }

                var uri = new Uri("pack://application:,,,/DownloadMonitor;component/UI/PluginResources.xaml", UriKind.Absolute);
                foreach (var dictionary in app.Resources.MergedDictionaries)
                {
                    if (dictionary.Source != null && dictionary.Source.Equals(uri))
                    {
                        return;
                    }
                }

                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = uri });
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Download Monitor could not load PluginResources.xaml; using local fallbacks.");
            }
        }

        private static void MarshalToUi(Action action)
        {
            try
            {
                var dispatcher = Application.Current?.Dispatcher;
                if (dispatcher == null || dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
                {
                    return;
                }

                if (dispatcher.CheckAccess())
                {
                    action();
                    return;
                }

                dispatcher.BeginInvoke(action, DispatcherPriority.Normal);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Download Monitor UI marshal failed.");
            }
        }
    }
}
