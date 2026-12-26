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
        private Game? _attachedGame;

        protected DownloadMonitorState State => DownloadMonitorState.Instance;

        protected GameDownloadSession Session { get; } = new GameDownloadSession(DownloadMonitorState.Instance);

        protected DownloadMonitorControl()
        {
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
            Focusable = false;
            // Keep Playnite's GameContext binding intact: never assign this.DataContext.
        }

        protected abstract void Refresh();

        protected virtual bool UsesGameContext => true;

        public override void GameContextChanged(Game oldContext, Game newContext)
        {
            _attachedGame = newContext;
            if (UsesGameContext)
            {
                RefreshForCurrentGame();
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

                if (UsesGameContext)
                {
                    _attachedGame = GameContext ?? _attachedGame;
                    RefreshForCurrentGame();
                    return;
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
                    dispatcher.BeginInvoke(new Action(RefreshSafe), DispatcherPriority.Normal);
                    return;
                }

                RefreshSafe();
            }
            catch
            {
            }
        }

        protected void RefreshForCurrentGame()
        {
            RefreshSafe();
        }

        private void RefreshSafe()
        {
            try
            {
                if (UsesGameContext)
                {
                    AttachSessionFromGame(ResolveGame());
                }

                Refresh();
            }
            catch
            {
                Visibility = Visibility.Collapsed;
            }
        }

        protected DownloadStatus? CurrentGameStatus()
        {
            return Session.HasActiveDownload ? Session.Current : null;
        }

        private Game? ResolveGame()
        {
            if (_attachedGame != null)
            {
                return _attachedGame;
            }

            if (GameContext != null)
            {
                return GameContext;
            }

            return DataContext as Game;
        }

        private void AttachSessionFromGame(Game? game)
        {
            if (game == null)
            {
                Session.Clear();
                return;
            }

            Session.Attach(game.Id, game.GameId, game.InstallDirectory, game.Name);
        }
    }
}
