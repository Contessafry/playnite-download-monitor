using System;

namespace DownloadMonitor.Core
{
    /// <summary>
    /// Path helpers that keep Windows separators so Linux unit tests match Playnite paths.
    /// </summary>
    internal static class IoPath
    {
        public static string Combine(params string[] parts)
        {
            if (parts == null || parts.Length == 0)
            {
                return string.Empty;
            }

            var result = (parts[0] ?? string.Empty).Replace('/', '\\').TrimEnd('\\');
            for (var i = 1; i < parts.Length; i++)
            {
                var next = (parts[i] ?? string.Empty).Replace('/', '\\').Trim('\\');
                if (next.Length == 0)
                {
                    continue;
                }

                result = result.Length == 0 ? next : result + "\\" + next;
            }

            return result;
        }

        public static string GetFileName(string path)
        {
            var value = (path ?? string.Empty).Replace('/', '\\').TrimEnd('\\');
            var index = value.LastIndexOf('\\');
            return index >= 0 ? value.Substring(index + 1) : value;
        }

        public static string GetFileNameWithoutExtension(string path)
        {
            var name = GetFileName(path);
            var index = name.LastIndexOf('.');
            return index > 0 ? name.Substring(0, index) : name;
        }
    }
}
