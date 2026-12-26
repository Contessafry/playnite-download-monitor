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
        private readonly TextBlock _meta;
        private readonly ProgressTrack _bar;
        private readonly Border _card;
        private readonly Border _storePill;

        public GameDetailsProgressControl()
        {
            Margin = new Thickness(0, 8, 0, 0);
            MinWidth = 280;
            _store = new TextBlock
            {
                FontFamily = SolarisTheme.Font,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center
            };
            _storePill = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 3, 8, 3),
                Margin = new Thickness(0, 0, 10, 0),
                Child = _store,
                VerticalAlignment = VerticalAlignment.Center
            };
            _title = new TextBlock
            {
                FontFamily = SolarisTheme.Font,
                FontSize = 16,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _meta = new TextBlock
            {
                FontFamily = SolarisTheme.FontLight,
                FontSize = 14,
                Margin = new Thickness(0, 6, 0, 8)
            };
            _bar = new ProgressTrack(6);

            var header = new DockPanel();
            DockPanel.SetDock(_storePill, Dock.Left);
            header.Children.Add(_storePill);
            header.Children.Add(_title);

            var panel = new StackPanel();
            panel.Children.Add(header);
            panel.Children.Add(_meta);
            panel.Children.Add(_bar);

            _card = new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 12, 14, 12),
                BorderThickness = new Thickness(1),
                Child = panel,
                Effect = SolarisTheme.SoftShadow()
            };
            Content = _card;
        }

        protected override void Refresh()
        {
            var status = CurrentGameStatus();
            if (status == null || !status.IsActivelyTransferring)
            {
                Visibility = Visibility.Collapsed;
                return;
            }

            Visibility = Visibility.Visible;
            _card.Background = SolarisTheme.PanelBrush(this);
            _card.BorderBrush = SolarisTheme.WarmBorderBrush();
            _storePill.Background = SolarisTheme.PanelAltBrush(this);
            _store.Foreground = SolarisTheme.GlyphBrush(this);
            _title.Foreground = SolarisTheme.TextBrush(this);
            _meta.Foreground = SolarisTheme.GlyphLightBrush(this);
            _store.Text = SolarisTheme.StoreLabel(status.Store);
            _title.Text = SolarisTheme.PhaseLabel(status.Phase);

            var bytes = string.Empty;
            if (status.BytesDone.HasValue)
            {
                bytes = SolarisTheme.FormatBytes(status.BytesDone);
                if (status.BytesTotal.HasValue)
                {
                    bytes += " / " + SolarisTheme.FormatBytes(status.BytesTotal);
                }
            }

            var speed = SolarisTheme.FormatSpeed(status.BytesPerSecond);
            var eta = SolarisTheme.FormatEta(status.EtaSeconds);
            _meta.Text = SolarisTheme.FormatPercent(status.Progress) +
                         (string.IsNullOrEmpty(bytes) ? string.Empty : "   " + bytes) +
                         (string.IsNullOrEmpty(speed) ? string.Empty : "   " + speed) +
                         (string.IsNullOrEmpty(eta) ? string.Empty : "   " + eta);
            _bar.ApplyTheme(this);
            _bar.SetProgress(status.Progress);
        }
    }
}
