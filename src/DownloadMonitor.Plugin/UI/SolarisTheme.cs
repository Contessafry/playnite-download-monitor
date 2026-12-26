using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using DownloadMonitor.Core;

namespace DownloadMonitor.Plugin.UI
{
    internal static class SolarisTheme
    {
        public static readonly FontFamily Font = new FontFamily("Bahnschrift, Segoe UI");
        public static readonly FontFamily FontLight = new FontFamily("Bahnschrift SemiLight, Bahnschrift, Segoe UI");
        public static readonly FontFamily IconFont = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");

        public const string GlyphDownload = "\uE896";
        public const string GlyphUpdate = "\uE72C";
        public const string GlyphPaused = "\uE769";
        public const string GlyphQueue = "\uE8FD";

        public static readonly Color Background = Color.FromRgb(0x0b, 0x0c, 0x0d);
        public static readonly Color BackgroundAlt = Color.FromRgb(0x16, 0x18, 0x1a);
        public static readonly Color BackgroundAlt2 = Color.FromRgb(0x21, 0x23, 0x26);
        public static readonly Color Glyph = Color.FromRgb(0xff, 0xc6, 0x8c);
        public static readonly Color GlyphLight = Color.FromRgb(0xff, 0xe5, 0xcc);

        public static Brush TextBrush(FrameworkElement element)
        {
            return FindBrush(element, "TextBrush", Colors.White);
        }

        public static Brush GlyphBrush(FrameworkElement element)
        {
            return FindBrush(element, "GlyphBrush", Glyph);
        }

        public static Brush GlyphLightBrush(FrameworkElement element)
        {
            return FindBrush(element, "GlyphLightBrush", GlyphLight);
        }

        public static Brush TrackBrush(FrameworkElement element)
        {
            return FindBrush(element, "Translucent10Brush", Color.FromArgb(0x1a, 255, 255, 255));
        }

        public static Brush PanelBrush(FrameworkElement element)
        {
            return FindBrush(element, "BackgroundAltBrush", BackgroundAlt);
        }

        public static Brush PanelAltBrush(FrameworkElement element)
        {
            return FindBrush(element, "BackgroundAlt2Brush", BackgroundAlt2);
        }

        public static Brush SurfaceBrush(FrameworkElement element)
        {
            return FindBrush(element, "BackgroundBrush", Background);
        }

        public static Brush GlassBrush()
        {
            return new SolidColorBrush(Color.FromArgb(0x1a, 255, 255, 255));
        }

        public static Brush WarmBorderBrush()
        {
            return new SolidColorBrush(Color.FromArgb(0x33, 0xff, 0xc6, 0x8c));
        }

        public static Brush SoftBorderBrush()
        {
            return new SolidColorBrush(Color.FromArgb(0x26, 255, 255, 255));
        }

        public static Brush ScrimBrush()
        {
            return new SolidColorBrush(Color.FromArgb(0x80, 0, 0, 0));
        }

        public static Brush ScrimStrongBrush()
        {
            return new SolidColorBrush(Color.FromArgb(0xCC, 0x0b, 0x0c, 0x0d));
        }

        public static Brush ProgressFillBrush()
        {
            var brush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0.5),
                EndPoint = new Point(1, 0.5)
            };
            brush.GradientStops.Add(new GradientStop(Glyph, 0));
            brush.GradientStops.Add(new GradientStop(GlyphLight, 1));
            brush.Freeze();
            return brush;
        }

        public static DropShadowEffect SoftShadow()
        {
            return new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 16,
                ShadowDepth = 0,
                Opacity = 0.45
            };
        }

        public static DropShadowEffect WarmGlow()
        {
            return new DropShadowEffect
            {
                Color = Glyph,
                BlurRadius = 10,
                ShadowDepth = 0,
                Opacity = 0.55
            };
        }

        public static double FontSize(FrameworkElement element, string key, double fallback)
        {
            try
            {
                var value = element.TryFindResource(key);
                if (value is double number)
                {
                    return number;
                }
            }
            catch
            {
                // Theme resource missing.
            }

            return fallback;
        }

        public static string FormatPercent(double? progress)
        {
            if (!progress.HasValue)
            {
                return "—";
            }

            return Math.Round(progress.Value * 100d).ToString(CultureInfo.InvariantCulture) + "%";
        }

        public static string FormatSpeed(double? bytesPerSecond)
        {
            if (!bytesPerSecond.HasValue || bytesPerSecond.Value <= 0)
            {
                return string.Empty;
            }

            var mb = bytesPerSecond.Value / (1024d * 1024d);
            if (mb >= 0.1)
            {
                return mb.ToString(mb >= 10 ? "0" : "0.0", CultureInfo.InvariantCulture) + " MB/s";
            }

            return FormatBytes(bytesPerSecond.Value) + "/s";
        }

        public static string FormatEta(double? seconds)
        {
            if (!seconds.HasValue || seconds.Value < 0 || double.IsInfinity(seconds.Value) || double.IsNaN(seconds.Value))
            {
                return string.Empty;
            }

            var total = (int)Math.Round(seconds.Value);
            if (total < 60)
            {
                return total.ToString(CultureInfo.InvariantCulture) + "s";
            }

            var minutes = total / 60;
            var secs = total % 60;
            if (minutes < 60)
            {
                return minutes.ToString(CultureInfo.InvariantCulture) + "m " + secs.ToString("00", CultureInfo.InvariantCulture) + "s";
            }

            var hours = minutes / 60;
            minutes = minutes % 60;
            return hours.ToString(CultureInfo.InvariantCulture) + "h " + minutes.ToString("00", CultureInfo.InvariantCulture) + "m";
        }

        public static string FormatBytes(double? bytes)
        {
            if (!bytes.HasValue)
            {
                return string.Empty;
            }

            double value = bytes.Value;
            string[] units = { "B", "KB", "MB", "GB", "TB" };
            var unit = 0;
            while (value >= 1024 && unit < units.Length - 1)
            {
                value /= 1024;
                unit++;
            }

            return value.ToString(value >= 10 || unit == 0 ? "0" : "0.0", CultureInfo.InvariantCulture) + " " + units[unit];
        }

        public static string KindLabel(DownloadKind kind)
        {
            switch (kind)
            {
                case DownloadKind.Update:
                    return "UPDATE";
                case DownloadKind.Install:
                    return "INSTALL";
                default:
                    return "DOWNLOAD";
            }
        }

        public static string PhaseLabel(DownloadPhase phase)
        {
            switch (phase)
            {
                case DownloadPhase.Queued:
                    return "Queued";
                case DownloadPhase.Downloading:
                    return "Downloading";
                case DownloadPhase.Staging:
                    return "Patching";
                case DownloadPhase.Paused:
                    return "Paused";
                case DownloadPhase.Verifying:
                    return "Verifying";
                case DownloadPhase.Completed:
                    return "Completed";
                case DownloadPhase.Failed:
                    return "Failed";
                default:
                    return phase.ToString();
            }
        }

        public static string StoreLabel(StoreKind store)
        {
            switch (store)
            {
                case StoreKind.Steam:
                    return "Steam";
                case StoreKind.Epic:
                    return "Epic";
                case StoreKind.Xbox:
                    return "Xbox";
                case StoreKind.BattleNet:
                    return "Battle.net";
                case StoreKind.Riot:
                    return "Riot";
                default:
                    return "Store";
            }
        }

        public static string PhaseGlyph(DownloadStatus status)
        {
            if (status.Phase == DownloadPhase.Paused)
            {
                return GlyphPaused;
            }

            if (status.Phase == DownloadPhase.Queued)
            {
                return GlyphQueue;
            }

            return status.Kind == DownloadKind.Update ? GlyphUpdate : GlyphDownload;
        }

        private static Brush FindBrush(FrameworkElement element, string key, Color fallback)
        {
            try
            {
                if (element.TryFindResource(key) is Brush brush)
                {
                    return brush;
                }
            }
            catch
            {
                // Theme resource missing.
            }

            try
            {
                if (element.TryFindResource("DownloadMonitor." + key) is Brush local)
                {
                    return local;
                }
            }
            catch
            {
            }

            return new SolidColorBrush(fallback);
        }
    }
}
