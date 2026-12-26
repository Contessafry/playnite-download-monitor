using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DownloadMonitor.Core;

namespace DownloadMonitor.Plugin.UI
{
    public sealed class QueueControl : DownloadMonitorControl
    {
        private readonly StackPanel _list;
        private readonly Border _host;

        protected override bool UsesGameContext => false;

        public QueueControl()
        {
            _list = new StackPanel();
            _host = new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12),
                BorderThickness = new Thickness(1),
                Child = _list,
                MinWidth = 320
            };
            Content = _host;
        }

        protected override void Refresh()
        {
            _host.Background = SolarisTheme.SurfaceBrush(this);
            _host.BorderBrush = SolarisTheme.WarmBorderBrush();
            _list.Children.Clear();

            var active = State.GetActiveSnapshot();
            var queued = State.GetQueuedSnapshot();
            if (active.Count == 0 && queued.Count == 0)
            {
                Visibility = Visibility.Collapsed;
                return;
            }

            Visibility = Visibility.Visible;
            if (active.Count > 0)
            {
                _list.Children.Add(Header("Active"));
                foreach (var item in active)
                {
                    _list.Children.Add(BuildRow(item, true));
                }
            }

            if (queued.Count > 0)
            {
                _list.Children.Add(Header("Queued / Paused"));
                foreach (var item in queued)
                {
                    _list.Children.Add(BuildRow(item, false));
                }
            }
        }

        private TextBlock Header(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontFamily = SolarisTheme.Font,
                FontSize = 14,
                Foreground = SolarisTheme.GlyphBrush(this),
                Margin = new Thickness(0, 4, 0, 8)
            };
        }

        private FrameworkElement BuildRow(DownloadStatus item, bool active)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            var title = new TextBlock
            {
                FontFamily = SolarisTheme.Font,
                FontSize = SolarisTheme.FontSize(this, "FontSizeSmall", 16),
                Foreground = SolarisTheme.TextBrush(this),
                Text = SolarisTheme.StoreLabel(item.Store) + "  " + item.Name,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            var eta = SolarisTheme.FormatEta(item.EtaSeconds);
            var meta = new TextBlock
            {
                FontFamily = SolarisTheme.FontLight,
                FontSize = SolarisTheme.FontSize(this, "FontSizeXSmall", 14),
                Foreground = SolarisTheme.GlyphLightBrush(this),
                Text = SolarisTheme.PhaseLabel(item.Phase) + "  " +
                       SolarisTheme.FormatPercent(item.Progress) + "  " +
                       SolarisTheme.FormatSpeed(item.BytesPerSecond) +
                       (string.IsNullOrEmpty(eta) || !active ? string.Empty : "  " + eta)
            };
            panel.Children.Add(title);
            panel.Children.Add(meta);
            if (active)
            {
                var bar = new ProgressTrack(6) { Margin = new Thickness(0, 4, 0, 0) };
                bar.ApplyTheme(this);
                bar.SetProgress(item.Progress);
                panel.Children.Add(bar);
            }

            return panel;
        }
    }
}
