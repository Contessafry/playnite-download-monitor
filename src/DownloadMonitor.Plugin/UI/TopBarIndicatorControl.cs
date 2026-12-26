using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DownloadMonitor.Core;

namespace DownloadMonitor.Plugin.UI
{
    public sealed class TopBarIndicatorControl : DownloadMonitorControl
    {
        private readonly TextBlock _icon;
        private readonly TextBlock _name;
        private readonly TextBlock _percent;
        private readonly TextBlock _speed;
        private readonly ProgressTrack _bar;
        private readonly Border _pill;

        protected override bool UsesGameContext => false;

        public TopBarIndicatorControl()
        {
            Focusable = true;
            Cursor = Cursors.Hand;
            Margin = new Thickness(12, 0, 0, 0);

            _icon = new TextBlock
            {
                FontFamily = SolarisTheme.IconFont,
                FontSize = 16,
                Text = SolarisTheme.GlyphDownload,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            _name = new TextBlock
            {
                FontFamily = SolarisTheme.Font,
                FontSize = 14,
                MaxWidth = 220,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            _percent = new TextBlock
            {
                FontFamily = SolarisTheme.Font,
                FontSize = 14,
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _speed = new TextBlock
            {
                FontFamily = SolarisTheme.FontLight,
                FontSize = 13,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _bar = new ProgressTrack(6)
            {
                Width = 96,
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };

            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            row.Children.Add(_icon);
            row.Children.Add(_name);
            row.Children.Add(_bar);
            row.Children.Add(_percent);
            row.Children.Add(_speed);

            _pill = new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 6, 12, 6),
                BorderThickness = new Thickness(1),
                Child = row,
                Effect = SolarisTheme.SoftShadow()
            };
            Content = _pill;

            MouseLeftButtonUp += (_, __) => OpenOverlay();
            KeyDown += OnKeyDown;
            GotFocus += (_, __) => ApplyFocus(true);
            LostFocus += (_, __) => ApplyFocus(false);
        }

        protected override void Refresh()
        {
            ApplyTheme();
            if (!State.HasActive || State.Primary == null || State.Primary.IsComplete)
            {
                Visibility = Visibility.Collapsed;
                Focusable = false;
                return;
            }

            Visibility = Visibility.Visible;
            Focusable = true;
            var primary = State.Primary;
            _icon.Text = SolarisTheme.PhaseGlyph(primary);
            _name.Text = State.ActiveCount > 1
                ? primary.Name + "  +" + (State.ActiveCount - 1)
                : primary.Name;
            _percent.Text = SolarisTheme.FormatPercent(primary.Progress);
            _speed.Text = SolarisTheme.FormatSpeed(primary.BytesPerSecond);
            _bar.SetProgress(primary.Progress);
        }

        private void ApplyTheme()
        {
            _pill.Background = SolarisTheme.ScrimStrongBrush();
            _pill.BorderBrush = IsFocused ? new SolidColorBrush(SolarisTheme.Glyph) : SolarisTheme.WarmBorderBrush();
            _icon.Foreground = SolarisTheme.GlyphBrush(this);
            _name.Foreground = SolarisTheme.TextBrush(this);
            _percent.Foreground = SolarisTheme.TextBrush(this);
            _speed.Foreground = SolarisTheme.GlyphLightBrush(this);
            _bar.ApplyTheme(this);
        }

        private void ApplyFocus(bool focused)
        {
            _pill.BorderBrush = focused ? new SolidColorBrush(SolarisTheme.Glyph) : SolarisTheme.WarmBorderBrush();
            _pill.BorderThickness = new Thickness(focused ? 2 : 1);
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter || e.Key == Key.Space)
            {
                e.Handled = true;
                OpenOverlay();
            }
        }

        private static void OpenOverlay()
        {
            DownloadsOverlay.Show();
        }
    }
}
