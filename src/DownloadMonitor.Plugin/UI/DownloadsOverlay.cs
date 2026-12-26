using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DownloadMonitor.Core;

namespace DownloadMonitor.Plugin.UI
{
    internal static class DownloadsOverlay
    {
        private static DownloadsOverlayWindow? _window;

        public static void Show()
        {
            try
            {
                var dispatcher = Application.Current?.Dispatcher;
                if (dispatcher != null && !dispatcher.CheckAccess())
                {
                    dispatcher.BeginInvoke(new Action(Show));
                    return;
                }

                if (_window != null)
                {
                    _window.Activate();
                    _window.Focus();
                    return;
                }

                _window = new DownloadsOverlayWindow();
                _window.Closed += (_, __) => _window = null;
                _window.Show();
                _window.Activate();
                _window.FocusFirst();
            }
            catch
            {
            }
        }

        public static void Close()
        {
            try
            {
                _window?.Close();
            }
            catch
            {
            }
        }
    }

    internal sealed class DownloadsOverlayWindow : Window
    {
        private readonly DownloadMonitorState _state = DownloadMonitorState.Instance;
        private readonly StackPanel _list;
        private readonly ScrollViewer _scroll;
        private readonly TextBlock _empty;

        public DownloadsOverlayWindow()
        {
            Title = "All Downloads";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Width = 760;
            Height = 640;
            Focusable = true;

            _list = new StackPanel { Margin = new Thickness(8, 0, 8, 8) };
            _scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = true,
                Content = _list
            };
            _empty = new TextBlock
            {
                Text = "No active or queued downloads",
                FontFamily = SolarisTheme.FontLight,
                FontSize = 20,
                Foreground = new SolidColorBrush(Color.FromArgb(0xb3, 255, 255, 255)),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 48, 0, 0),
                Visibility = Visibility.Collapsed
            };

            var title = new TextBlock
            {
                Text = "All Downloads",
                FontFamily = SolarisTheme.Font,
                FontSize = 28,
                Foreground = Brushes.White,
                Margin = new Thickness(24, 20, 24, 8)
            };
            var hint = new TextBlock
            {
                Text = "A / Enter select    B / Esc close",
                FontFamily = SolarisTheme.FontLight,
                FontSize = 14,
                Foreground = new SolidColorBrush(SolarisTheme.Glyph),
                Margin = new Thickness(24, 0, 24, 12)
            };

            var body = new DockPanel();
            DockPanel.SetDock(title, Dock.Top);
            DockPanel.SetDock(hint, Dock.Top);
            body.Children.Add(title);
            body.Children.Add(hint);
            var host = new Grid();
            host.Children.Add(_scroll);
            host.Children.Add(_empty);
            body.Children.Add(host);

            Content = new Border
            {
                Background = new SolidColorBrush(SolarisTheme.Background),
                BorderBrush = SolarisTheme.WarmBorderBrush(),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Effect = SolarisTheme.SoftShadow(),
                Child = body
            };

            Loaded += (_, __) =>
            {
                Refresh();
                FocusFirst();
            };
            PreviewKeyDown += OnPreviewKeyDown;
            _state.PropertyChanged += OnStateChanged;
            Closed += (_, __) =>
            {
                try
                {
                    _state.PropertyChanged -= OnStateChanged;
                }
                catch
                {
                }
            };
        }

        public void FocusFirst()
        {
            try
            {
                if (_list.Children.Count > 0 && _list.Children[0] is FrameworkElement first)
                {
                    first.Focus();
                    return;
                }

                _scroll.Focus();
                Focus();
            }
            catch
            {
            }
        }

        private void OnStateChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            try
            {
                if (!Dispatcher.CheckAccess())
                {
                    Dispatcher.BeginInvoke(new Action(Refresh), System.Windows.Threading.DispatcherPriority.Normal);
                    return;
                }

                Refresh();
            }
            catch
            {
            }
        }

        private void Refresh()
        {
            _list.Children.Clear();
            var active = _state.GetActiveSnapshot();
            var queued = _state.GetQueuedSnapshot();
            if (active.Count == 0 && queued.Count == 0)
            {
                _empty.Visibility = Visibility.Visible;
                return;
            }

            _empty.Visibility = Visibility.Collapsed;
            if (active.Count > 0)
            {
                _list.Children.Add(SectionHeader("Active"));
                foreach (var item in active)
                {
                    _list.Children.Add(BuildRow(item, true));
                }
            }

            if (queued.Count > 0)
            {
                _list.Children.Add(SectionHeader("Queued / Paused"));
                foreach (var item in queued)
                {
                    _list.Children.Add(BuildRow(item, false));
                }
            }
        }

        private static TextBlock SectionHeader(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontFamily = SolarisTheme.Font,
                FontSize = 16,
                Foreground = new SolidColorBrush(SolarisTheme.Glyph),
                Margin = new Thickness(16, 12, 16, 8)
            };
        }

        private Border BuildRow(DownloadStatus item, bool active)
        {
            var root = new DockPanel { Margin = new Thickness(8) };
            var pill = new Border
            {
                Background = new SolidColorBrush(SolarisTheme.BackgroundAlt2),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 4, 8, 4),
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = SolarisTheme.StoreLabel(item.Store),
                    FontFamily = SolarisTheme.Font,
                    FontSize = 12,
                    Foreground = new SolidColorBrush(SolarisTheme.Glyph)
                }
            };
            DockPanel.SetDock(pill, Dock.Left);
            root.Children.Add(pill);

            var meta = SolarisTheme.PhaseLabel(item.Phase) + "  " + SolarisTheme.FormatPercent(item.Progress);
            var speed = SolarisTheme.FormatSpeed(item.BytesPerSecond);
            var eta = SolarisTheme.FormatEta(item.EtaSeconds);
            if (!string.IsNullOrEmpty(speed))
            {
                meta += "  " + speed;
            }

            if (!string.IsNullOrEmpty(eta) && active)
            {
                meta += "  " + eta;
            }

            var text = new StackPanel();
            text.Children.Add(new TextBlock
            {
                Text = item.Name,
                FontFamily = SolarisTheme.Font,
                FontSize = 18,
                Foreground = Brushes.White,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            text.Children.Add(new TextBlock
            {
                Text = meta,
                FontFamily = SolarisTheme.FontLight,
                FontSize = 14,
                Foreground = new SolidColorBrush(SolarisTheme.GlyphLight),
                Margin = new Thickness(0, 2, 0, 6)
            });
            if (active)
            {
                var bar = new ProgressTrack(6);
                bar.ApplyTheme(this);
                bar.SetProgress(item.Progress);
                text.Children.Add(bar);
            }

            root.Children.Add(text);

            var row = new Border
            {
                Background = new SolidColorBrush(SolarisTheme.BackgroundAlt),
                BorderBrush = SolarisTheme.SoftBorderBrush(),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Margin = new Thickness(12, 0, 12, 8),
                Padding = new Thickness(8),
                Focusable = true,
                Child = root
            };
            row.GotFocus += (_, __) =>
            {
                row.BorderBrush = new SolidColorBrush(SolarisTheme.Glyph);
                row.BorderThickness = new Thickness(2);
            };
            row.LostFocus += (_, __) =>
            {
                row.BorderBrush = SolarisTheme.SoftBorderBrush();
                row.BorderThickness = new Thickness(1);
            };
            return row;
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape || e.Key == Key.Back || e.Key == Key.BrowserBack)
            {
                e.Handled = true;
                Close();
                return;
            }

            if (e.Key == Key.Down || e.Key == Key.Up)
            {
                MoveFocus(e.Key == Key.Down);
                e.Handled = true;
            }
        }

        private void MoveFocus(bool down)
        {
            var focused = Keyboard.FocusedElement as FrameworkElement;
            var index = -1;
            for (var i = 0; i < _list.Children.Count; i++)
            {
                if (ReferenceEquals(_list.Children[i], focused))
                {
                    index = i;
                    break;
                }
            }

            var next = down ? index + 1 : index - 1;
            while (next >= 0 && next < _list.Children.Count)
            {
                if (_list.Children[next] is Border border && border.Focusable)
                {
                    border.Focus();
                    border.BringIntoView();
                    return;
                }

                next += down ? 1 : -1;
            }
        }
    }
}
