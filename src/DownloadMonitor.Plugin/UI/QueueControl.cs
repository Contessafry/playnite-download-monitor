using System.Windows;
using System.Windows.Controls;
using DownloadMonitor.Core;

namespace DownloadMonitor.Plugin.UI
{
    public sealed class QueueControl : DownloadMonitorControl
    {
        private readonly StackPanel _list;

        protected override bool UsesGameContext => false;

        public QueueControl()
        {
            _list = new StackPanel();
            Content = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10),
                Child = _list,
                MinWidth = 320
            };
        }

        protected override void Refresh()
        {
            var border = (Border)Content;
            border.Background = SolarisTheme.PanelBrush(this);
            _list.Children.Clear();

            if (!State.HasActive)
            {
                Visibility = Visibility.Collapsed;
                return;
            }

            Visibility = Visibility.Visible;
            foreach (var item in State.GetSnapshot())
            {
                _list.Children.Add(BuildRow(item));
            }
        }

        private FrameworkElement BuildRow(DownloadStatus item)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            var title = new TextBlock
            {
                FontFamily = SolarisTheme.Font,
                FontSize = SolarisTheme.FontSize(this, "FontSizeSmall", 16),
                Foreground = SolarisTheme.TextBrush(this),
                Text = SolarisTheme.KindLabel(item.Kind) + "  " + item.Name
            };
            var meta = new TextBlock
            {
                FontFamily = SolarisTheme.FontLight,
                FontSize = SolarisTheme.FontSize(this, "FontSizeXSmall", 14),
                Foreground = SolarisTheme.GlyphBrush(this),
                Text = SolarisTheme.PhaseLabel(item.Phase) + "  " +
                       SolarisTheme.FormatPercent(item.Progress) + "  " +
                       SolarisTheme.FormatSpeed(item.BytesPerSecond)
            };
            var bar = new ProgressTrack(6) { Margin = new Thickness(0, 4, 0, 0) };
            bar.ApplyTheme(this, item.Kind == DownloadKind.Update ? SolarisTheme.PlayBrush(this) : SolarisTheme.InstallBrush(this));
            bar.SetProgress(item.Progress);
            panel.Children.Add(title);
            panel.Children.Add(meta);
            panel.Children.Add(bar);
            return panel;
        }
    }
}
