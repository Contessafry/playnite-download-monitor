using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using DownloadMonitor.Core;

namespace DownloadMonitor.Plugin.UI
{
    internal static class SolarisTheme
    {
        public static readonly FontFamily Font = new FontFamily("Bahnschrift, Segoe UI");
        public static readonly FontFamily FontLight = new FontFamily("Bahnschrift SemiLight, Bahnschrift, Segoe UI");

        public static Brush TextBrush(FrameworkElement element)
        {
            return FindBrush(element, "TextBrush", Color.FromRgb(255, 255, 255));
        }

        public static Brush GlyphBrush(FrameworkElement element)
        {
            return FindBrush(element, "GlyphBrush", Color.FromRgb(255, 198, 140));
        }

        public static Brush InstallBrush(FrameworkElement element)
        {
            return FindBrush(element, "InstallButtonBrush", Color.FromRgb(5, 172, 242));
        }

        public static Brush PlayBrush(FrameworkElement element)
        {
            return FindBrush(element, "PlayButtonBrush", Color.FromRgb(5, 242, 108));
        }

        public static Brush TrackBrush(FrameworkElement element)
        {
            return FindBrush(element, "Translucent10Brush", Color.FromArgb(26, 255, 255, 255));
        }

        public static Brush PanelBrush(FrameworkElement element)
        {
            return FindBrush(element, "BackgroundAltBrush", Color.FromRgb(22, 24, 26));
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

            return FormatBytes(bytesPerSecond.Value) + "/s";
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
                    return "Staging";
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

            return new SolidColorBrush(fallback);
        }
    }
}
