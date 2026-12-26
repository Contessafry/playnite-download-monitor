using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DownloadMonitor.Core;

namespace DownloadMonitor.Plugin.UI
{
    public sealed class GameDetailsProgressControl : DownloadMonitorControl
    {
        private readonly TextBlock _store;
        private readonly TextBlock _title;
        private readonly TextBlock _percent;
        private readonly TextBlock _bytes;
        private readonly TextBlock _speed;
        private readonly TextBlock _eta;
        private readonly ProgressTrack _bar;
        private readonly Border _card;
        private readonly Border _storePill;

        public GameDetailsProgressControl()
        {
            Margin = new Thickness(0);
            HorizontalAlignment = HorizontalAlignment.Left;
            VerticalAlignment = VerticalAlignment.Bottom;
            MinWidth = 460;
            MaxWidth = 620;
            Height = double.NaN;
            Visibility = Visibility.Collapsed;
            _store = new TextBlock
            {
                FontFamily = SolarisTheme.Font,
                FontSize = 18,
                VerticalAlignment = VerticalAlignment.Center
            };
            _storePill = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 4, 10, 4),
                Margin = new Thickness(0, 0, 12, 0),
                Child = _store,
                VerticalAlignment = VerticalAlignment.Center
            };
            _title = new TextBlock
            {
                FontFamily = SolarisTheme.Font,
                FontSize = 20,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _percent = new TextBlock
            {
                FontFamily = SolarisTheme.Font,
                FontSize = 20,
                VerticalAlignment = VerticalAlignment.Center
            };
            _bytes = new TextBlock
            {
                FontFamily = SolarisTheme.FontLight,
                FontSize = 18,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0)
            };
            _speed = new TextBlock
            {
                FontFamily = SolarisTheme.Font,
                FontSize = 18,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0)
            };
            _eta = new TextBlock
            {
                FontFamily = SolarisTheme.FontLight,
                FontSize = 18,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0)
            };
            _bar = new ProgressTrack(10)
            {
                Margin = new Thickness(0, 10, 0, 0)
            };

            var header = new DockPanel();
            DockPanel.SetDock(_storePill, Dock.Left);
            DockPanel.SetDock(_percent, Dock.Right);
            header.Children.Add(_storePill);
            header.Children.Add(_percent);
            header.Children.Add(_title);

            var meta = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 8, 0, 0)
            };
            meta.Children.Add(_bytes);
            meta.Children.Add(_speed);
            meta.Children.Add(_eta);

            var panel = new StackPanel();
            panel.Children.Add(header);
            panel.Children.Add(meta);
            panel.Children.Add(_bar);

            _card = new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(16, 12, 16, 12),
                BorderThickness = new Thickness(1),
                Child = panel,
                MinWidth = 460,
                MaxWidth = 620,
                HorizontalAlignment = HorizontalAlignment.Left,
                Effect = SolarisTheme.SoftShadow()
            };
            // Bind visuals on the inner card. Playnite owns PluginUserControl.DataContext/GameContext.
            Content = _card;
        }

        protected override void Refresh()
        {
            var status = CurrentGameStatus();
            if (status == null || !status.IsActivelyTransferring || status.IsComplete)
            {
                Visibility = Visibility.Collapsed;
                return;
            }

            Visibility = Visibility.Visible;
            MinHeight = 72;
            _card.Background = SolarisTheme.PanelBrush(this);
            _card.BorderBrush = SolarisTheme.WarmBorderBrush();
            _storePill.Background = SolarisTheme.PanelAltBrush(this);
            _store.Foreground = SolarisTheme.GlyphBrush(this);
            _title.Foreground = SolarisTheme.TextBrush(this);
            _percent.Foreground = SolarisTheme.TextBrush(this);
            _bytes.Foreground = SolarisTheme.GlyphLightBrush(this);
            _speed.Foreground = SolarisTheme.GlyphBrush(this);
            _eta.Foreground = SolarisTheme.GlyphLightBrush(this);
            _store.Text = SolarisTheme.StoreLabel(status.Store);
            _title.Text = SolarisTheme.PhaseLabel(status.Phase);
            _percent.Text = SolarisTheme.FormatPercent(status.Progress);

            var bytes = string.Empty;
            if (status.BytesDone.HasValue)
            {
                bytes = SolarisTheme.FormatBytes(status.BytesDone);
                if (status.BytesTotal.HasValue)
                {
                    bytes += " / " + SolarisTheme.FormatBytes(status.BytesTotal);
                }
            }

            _bytes.Text = bytes;
            _bytes.Visibility = string.IsNullOrEmpty(bytes) ? Visibility.Collapsed : Visibility.Visible;
            var speed = SolarisTheme.FormatSpeed(status.BytesPerSecond);
            _speed.Text = speed;
            _speed.Visibility = string.IsNullOrEmpty(speed) ? Visibility.Collapsed : Visibility.Visible;
            var eta = SolarisTheme.FormatEta(status.EtaSeconds);
            _eta.Text = eta;
            _eta.Visibility = string.IsNullOrEmpty(eta) ? Visibility.Collapsed : Visibility.Visible;
            _bar.ApplyTheme(this);
            _bar.SetProgress(status.Progress);
        }
    }
}
