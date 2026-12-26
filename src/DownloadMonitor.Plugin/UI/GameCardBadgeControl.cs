using System.Windows;
using System.Windows.Controls;
using DownloadMonitor.Core;

namespace DownloadMonitor.Plugin.UI
{
    public sealed class GameCardBadgeControl : DownloadMonitorControl
    {
        private readonly TextBlock _label;
        private readonly ProgressTrack _bar;

        public GameCardBadgeControl()
        {
            HorizontalAlignment = HorizontalAlignment.Stretch;
            VerticalAlignment = VerticalAlignment.Bottom;
            IsHitTestVisible = false;

            _label = new TextBlock
            {
                FontFamily = SolarisTheme.Font,
                FontSize = 12,
                Margin = new Thickness(6, 0, 6, 2)
            };
            _bar = new ProgressTrack(6) { Margin = new Thickness(6, 0, 6, 6) };

            var panel = new StackPanel();
            panel.Children.Add(_label);
            panel.Children.Add(_bar);

            Content = new Border
            {
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(160, 11, 12, 13)),
                CornerRadius = new CornerRadius(0, 0, 8, 8),
                Child = panel
            };
        }

        protected override void Refresh()
        {
            var status = CurrentGameStatus();
            if (status == null)
            {
                Visibility = Visibility.Collapsed;
                return;
            }

            Visibility = Visibility.Visible;
            _label.Foreground = SolarisTheme.TextBrush(this);
            _label.Text = SolarisTheme.KindLabel(status.Kind) + "  " + SolarisTheme.FormatPercent(status.Progress);
            _bar.ApplyTheme(this, status.Kind == DownloadKind.Update ? SolarisTheme.PlayBrush(this) : SolarisTheme.InstallBrush(this));
            _bar.SetProgress(status.Progress);
        }
    }
}
