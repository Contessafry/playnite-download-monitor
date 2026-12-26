using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using DownloadMonitor.Core;
using Playnite.SDK.Controls;
using Playnite.SDK.Models;

namespace DownloadMonitor.Plugin.UI
{
    public abstract class DownloadMonitorControl : PluginUserControl
    {
        private bool _subscribed;

        protected DownloadMonitorState State => DownloadMonitorState.Instance;

        protected DownloadMonitorControl()
        {
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
            Focusable = false;
        }

        protected abstract void Refresh();

        protected virtual bool UsesGameContext => true;

        public override void GameContextChanged(Game oldContext, Game newContext)
        {
            if (UsesGameContext)
            {
                RefreshSafe();
            }
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!_subscribed)
                {
                    State.PropertyChanged += OnStateChanged;
                    _subscribed = true;
                }

                RefreshSafe();
            }
            catch
            {
                Visibility = Visibility.Collapsed;
            }
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            try
            {
                if (_subscribed)
                {
                    State.PropertyChanged -= OnStateChanged;
                    _subscribed = false;
                }
            }
            catch
            {
            }
        }

        private void OnStateChanged(object? sender, PropertyChangedEventArgs e)
        {
            try
            {
                var dispatcher = Dispatcher;
                if (dispatcher == null || dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
                {
                    return;
                }

                if (!dispatcher.CheckAccess())
                {
                    dispatcher.BeginInvoke(new Action(RefreshSafe), DispatcherPriority.Background);
                    return;
                }

                RefreshSafe();
            }
            catch
            {
            }
        }

        private void RefreshSafe()
        {
            try
            {
                Refresh();
            }
            catch
            {
                Visibility = Visibility.Collapsed;
            }
        }

        protected DownloadStatus? CurrentGameStatus()
        {
            var game = GameContext;
            if (game == null)
            {
                return null;
            }

            return State.ForGame(game.Id);
        }
    }
}
