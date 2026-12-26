using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DownloadMonitor.Core;

namespace DownloadMonitor.Plugin.UI
{
    public sealed class GameCardBadgeControl : DownloadMonitorControl
    {
        private readonly TextBlock _label;
        private readonly ProgressTrack _bar;
        private readonly Border _pill;
        private readonly Border _scrim;

        public GameCardBadgeControl()
        {
            HorizontalAlignment = HorizontalAlignment.Stretch;
            VerticalAlignment = VerticalAlignment.Bottom;
            IsHitTestVisible = false;
            Visibility = Visibility.Collapsed;

            _label = new TextBlock
            {
                FontFamily = SolarisTheme.Font,
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 4),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _bar = new ProgressTrack(6);

            var stack = new StackPanel();
            stack.Children.Add(_label);
            stack.Children.Add(_bar);

            _pill = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(8, 0, 8, 8),
                BorderThickness = new Thickness(1),
                Child = stack
            };

            _scrim = new Border
            {
                VerticalAlignment = VerticalAlignment.Bottom,
                Height = 72,
                Child = _pill
            };
            Content = _scrim;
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
            _scrim.Background = new LinearGradientBrush(
                Color.FromArgb(0, 0x0b, 0x0c, 0x0d),
                Color.FromArgb(0xCC, 0x0b, 0x0c, 0x0d),
                90);
            _pill.Background = SolarisTheme.ScrimStrongBrush();
            _pill.BorderBrush = SolarisTheme.WarmBorderBrush();
            _label.Foreground = SolarisTheme.TextBrush(this);
            var speed = SolarisTheme.FormatSpeed(status.BytesPerSecond);
            _label.Text = SolarisTheme.FormatPercent(status.Progress) +
                          (string.IsNullOrEmpty(speed) ? string.Empty : "   " + speed);
            _bar.ApplyTheme(this);
            _bar.SetProgress(status.Progress);
        }
    }
}
