using System.Windows;
using System.Windows.Controls;
using DownloadMonitor.Core;

namespace DownloadMonitor.Plugin.UI
{
    public sealed class GameDetailsProgressControl : DownloadMonitorControl
    {
        private readonly TextBlock _title;
        private readonly TextBlock _meta;
        private readonly ProgressTrack _bar;

        public GameDetailsProgressControl()
        {
            Margin = new Thickness(0, 8, 0, 0);
            MinWidth = 250;
            _title = new TextBlock
            {
                FontFamily = SolarisTheme.Font,
                FontSize = 16
            };
            _meta = new TextBlock
            {
                FontFamily = SolarisTheme.FontLight,
                FontSize = 14,
                Margin = new Thickness(0, 2, 0, 6)
            };
            _bar = new ProgressTrack(6);

            var panel = new StackPanel();
            panel.Children.Add(_title);
            panel.Children.Add(_meta);
            panel.Children.Add(_bar);
            Content = panel;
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
            _title.Foreground = SolarisTheme.TextBrush(this);
            _meta.Foreground = SolarisTheme.GlyphBrush(this);
            _title.Text = SolarisTheme.KindLabel(status.Kind) + "  " + SolarisTheme.PhaseLabel(status.Phase);
            var bytes = string.Empty;
            if (status.BytesDone.HasValue)
            {
                bytes = SolarisTheme.FormatBytes(status.BytesDone);
                if (status.BytesTotal.HasValue)
                {
                    bytes += " / " + SolarisTheme.FormatBytes(status.BytesTotal);
                }
            }

            _meta.Text = SolarisTheme.FormatPercent(status.Progress) +
                         (string.IsNullOrEmpty(bytes) ? string.Empty : "  " + bytes) +
                         (string.IsNullOrEmpty(SolarisTheme.FormatSpeed(status.BytesPerSecond))
                             ? string.Empty
                             : "  " + SolarisTheme.FormatSpeed(status.BytesPerSecond)) +
                         (status.IsEstimate ? "  ~" : string.Empty);
            _bar.ApplyTheme(this, status.Kind == DownloadKind.Update ? SolarisTheme.PlayBrush(this) : SolarisTheme.InstallBrush(this));
            _bar.SetProgress(status.Progress);
        }
    }
}
