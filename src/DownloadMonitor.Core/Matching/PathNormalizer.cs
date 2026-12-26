using System;

namespace DownloadMonitor.Core
{
    public static class PathNormalizer
    {
        public static string Normalize(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            var value = path!.Trim().Trim('"').Replace('/', '\\');
            while (value.Contains("\\\\"))
            {
                value = value.Replace("\\\\", "\\");
            }

            value = value.TrimEnd('\\');
            return value.ToUpperInvariant();
        }

        public static bool EqualsNormalized(string? left, string? right)
        {
            var a = Normalize(left);
            var b = Normalize(right);
            return a.Length > 0 && string.Equals(a, b, StringComparison.Ordinal);
        }
    }
}
