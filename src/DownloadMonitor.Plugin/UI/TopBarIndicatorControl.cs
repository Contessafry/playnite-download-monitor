using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DownloadMonitor.Core;

namespace DownloadMonitor.Plugin.UI
{
    public sealed class TopBarIndicatorControl : DownloadMonitorControl
    {
        private readonly TextBlock _kind;
        private readonly TextBlock _name;
        private readonly TextBlock _percent;
        private readonly TextBlock _speed;
        private readonly ProgressTrack _bar;
        private readonly Border _queueHost;
        private readonly StackPanel _queueList;

        protected override bool UsesGameContext => false;

        public TopBarIndicatorControl()
        {
            var root = new StackPanel
            {
                Orientation = Orientation.Vertical,
                Margin = new Thickness(12, 0, 0, 0),
                Cursor = Cursors.Hand
            };

            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            _kind = MakeText(12, true);
            _name = MakeText(14, false);
            _name.Margin = new Thickness(8, 0, 8, 0);
            _name.MaxWidth = 220;
            _name.TextTrimming = TextTrimming.CharacterEllipsis;
            _percent = MakeText(14, true);
            _speed = MakeText(12, false);
            _speed.Margin = new Thickness(8, 0, 0, 0);
            _bar = new ProgressTrack(6) { Width = 90, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };

            row.Children.Add(_kind);
            row.Children.Add(_name);
            row.Children.Add(_percent);
            row.Children.Add(_bar);
            row.Children.Add(_speed);

            _queueList = new StackPanel { Margin = new Thickness(8) };
            _queueHost = new Border
            {
                Margin = new Thickness(0, 6, 0, 0),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(4),
                Child = _queueList,
                Visibility = Visibility.Collapsed,
                MinWidth = 280
            };

            root.Children.Add(row);
            root.Children.Add(_queueHost);
            Content = root;
            MouseLeftButtonUp += (_, __) => State.ToggleQueue();
        }

        protected override void Refresh()
        {
            ApplyTheme();
            if (!State.HasActive || State.Primary == null)
            {
                Visibility = Visibility.Collapsed;
                _queueHost.Visibility = Visibility.Collapsed;
                return;
            }

            Visibility = Visibility.Visible;
            var primary = State.Primary;
            _kind.Text = SolarisTheme.KindLabel(primary.Kind);
            _name.Text = primary.Name;
            _percent.Text = SolarisTheme.FormatPercent(primary.Progress);
            _speed.Text = SolarisTheme.FormatSpeed(primary.BytesPerSecond);
            _bar.SetProgress(primary.Progress);

            _queueHost.Visibility = State.QueueOpen ? Visibility.Visible : Visibility.Collapsed;
            if (State.QueueOpen)
            {
                FillQueue();
            }
        }

        private void FillQueue()
        {
            _queueList.Children.Clear();
            foreach (var item in State.GetSnapshot())
            {
                var line = new TextBlock
                {
                    FontFamily = SolarisTheme.FontLight,
                    FontSize = SolarisTheme.FontSize(this, "FontSizeXSmall", 14),
                    Foreground = SolarisTheme.TextBrush(this),
                    Margin = new Thickness(0, 2, 0, 2),
                    Text = SolarisTheme.KindLabel(item.Kind) + "  " + item.Name + "  " +
                           SolarisTheme.FormatPercent(item.Progress) + "  " +
                           SolarisTheme.FormatSpeed(item.BytesPerSecond)
                };
                _queueList.Children.Add(line);
            }
        }

        private void ApplyTheme()
        {
            _kind.Foreground = SolarisTheme.GlyphBrush(this);
            _name.Foreground = SolarisTheme.TextBrush(this);
            _percent.Foreground = SolarisTheme.TextBrush(this);
            _speed.Foreground = SolarisTheme.GlyphBrush(this);
            _bar.ApplyTheme(this, SolarisTheme.InstallBrush(this));
            _queueHost.Background = SolarisTheme.PanelBrush(this);
        }

        private TextBlock MakeText(double size, bool accent)
        {
            return new TextBlock
            {
                FontFamily = accent ? SolarisTheme.Font : SolarisTheme.FontLight,
                FontSize = size,
                VerticalAlignment = VerticalAlignment.Center
            };
        }
    }
}
