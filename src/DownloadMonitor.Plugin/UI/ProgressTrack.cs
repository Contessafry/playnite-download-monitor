using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DownloadMonitor.Plugin.UI
{
    internal sealed class ProgressTrack : Grid
    {
        private readonly Border _track;
        private readonly Border _fill;
        private readonly bool _indeterminatePulse;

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
            Children.Add(_track);
            Children.Add(_fill);
            _indeterminatePulse = true;
            SizeChanged += (_, __) => ApplyWidth();
        }

        public double? Progress { get; private set; }

        public void ApplyTheme(FrameworkElement owner, Brush fill)
        {
            _track.Background = SolarisTheme.TrackBrush(owner);
            _fill.Background = fill;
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
                _fill.Width = _indeterminatePulse ? width * 0.35 : 0;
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

            _fill.Width = width * value;
        }
    }
}
