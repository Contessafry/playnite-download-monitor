using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace DownloadMonitor.Plugin.UI
{
    internal sealed class ProgressTrack : Grid
    {
        private readonly Border _track;
        private readonly Border _fill;
        private readonly Ellipse _dot;

        public ProgressTrack(double height)
        {
            Height = height;
            _track = new Border
            {
                CornerRadius = new CornerRadius(height / 2),
                Height = height
            };
            _fill = new Border
            {
                CornerRadius = new CornerRadius(height / 2),
                Height = height,
                HorizontalAlignment = HorizontalAlignment.Left,
                Width = 0
            };
            _dot = new Ellipse
            {
                Width = height + 4,
                Height = height + 4,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            Children.Add(_track);
            Children.Add(_fill);
            Children.Add(_dot);
            SizeChanged += (_, __) => ApplyWidth();
        }

        public double? Progress { get; private set; }

        public void ApplyTheme(FrameworkElement owner)
        {
            _track.Background = SolarisTheme.TrackBrush(owner);
            _fill.Background = SolarisTheme.ProgressFillBrush();
            _dot.Fill = SolarisTheme.GlyphLightBrush(owner);
            _dot.Effect = SolarisTheme.WarmGlow();
        }

        public void SetProgress(double? progress)
        {
            Progress = progress;
            ApplyWidth();
        }

        private void ApplyWidth()
        {
            var width = ActualWidth;
            if (width <= 0)
            {
                return;
            }

            if (!Progress.HasValue)
            {
                _fill.Width = width * 0.35;
                _dot.Visibility = Visibility.Collapsed;
                return;
            }

            var value = Progress.Value;
            if (value < 0)
            {
                value = 0;
            }

            if (value > 1)
            {
                value = 1;
            }

            var fillWidth = width * value;
            _fill.Width = fillWidth;
            if (value > 0.02 && value < 0.995)
            {
                _dot.Visibility = Visibility.Visible;
                _dot.Margin = new Thickness(Math.Max(0, fillWidth - (_dot.Width / 2)), 0, 0, 0);
            }
            else
            {
                _dot.Visibility = Visibility.Collapsed;
            }
        }
    }
}
