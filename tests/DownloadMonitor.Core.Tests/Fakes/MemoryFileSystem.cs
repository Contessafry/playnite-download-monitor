using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DownloadMonitor.Core;

namespace DownloadMonitor.Core.Tests
{
    internal sealed class MemoryFileSystem : IFileSystem
    {
        private readonly Dictionary<string, FileEntry> _files = new Dictionary<string, FileEntry>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public void AddDirectory(string path)
        {
            var current = Normalize(path);
            while (!string.IsNullOrEmpty(current))
            {
                _directories.Add(current);
                var parent = DirectoryName(current);
                if (string.IsNullOrEmpty(parent) || parent == current)
                {
                    break;
                }

                current = Normalize(parent);
            }
        }

        public void AddFile(string path, string content, DateTime? lastWriteUtc = null)
        {
            var normalized = Normalize(path);
            AddDirectory(DirectoryName(normalized));
            var bytes = System.Text.Encoding.UTF8.GetBytes(content ?? string.Empty);
            _files[normalized] = new FileEntry(bytes, lastWriteUtc ?? DateTime.UtcNow);
        }

        public void AddBinaryFile(string path, long length, DateTime lastWriteUtc)
        {
            var normalized = Normalize(path);
            AddDirectory(DirectoryName(normalized));
            _files[normalized] = new FileEntry(new byte[length], lastWriteUtc);
        }

        public bool FileExists(string path) => _files.ContainsKey(Normalize(path));

        public bool DirectoryExists(string path) => _directories.Contains(Normalize(path));

        public string ReadAllText(string path)
        {
            if (!_files.TryGetValue(Normalize(path), out var entry))
            {
                throw new FileNotFoundException(path);
            }

            return System.Text.Encoding.UTF8.GetString(entry.Bytes);
        }

        public string ReadTail(string path, int maxBytes)
        {
            var text = ReadAllText(path);
            return text.Length <= maxBytes ? text : text.Substring(text.Length - maxBytes);
        }

        public string ReadFromOffset(string path, long offset, out long newOffset)
        {
            if (!_files.TryGetValue(Normalize(path), out var entry))
            {
                throw new FileNotFoundException(path);
            }

            var bytes = entry.Bytes;
            if (offset < 0 || offset > bytes.LongLength)
            {
                offset = 0;
            }

            newOffset = bytes.LongLength;
            if (offset >= bytes.LongLength)
            {
                return string.Empty;
            }

            return System.Text.Encoding.UTF8.GetString(bytes, (int)offset, bytes.Length - (int)offset);
        }

        public IReadOnlyList<string> EnumerateFiles(string directory, string searchPattern, bool recursive)
        {
            var root = Normalize(directory);
            var prefix = root.EndsWith("\\") ? root : root + "\\";
            var pattern = searchPattern.Replace(".", "\\.").Replace("*", ".*").Replace("?", ".");
            var regex = new System.Text.RegularExpressions.Regex("^" + pattern + "$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return _files.Keys
                .Where(path => recursive ? path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) : string.Equals(DirectoryName(path), root, StringComparison.OrdinalIgnoreCase))
                .Where(path => regex.IsMatch(FileName(path)))
                .ToList();
        }

        public IReadOnlyList<string> EnumerateDirectories(string directory)
        {
            var root = Normalize(directory);
            var prefix = root.EndsWith("\\") ? root : root + "\\";
            return _directories
                .Where(path => path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .Where(path =>
                {
                    var rest = path.Substring(prefix.Length);
                    return rest.Length > 0 && rest.IndexOf('\\') < 0;
                })
                .ToList();
        }

        public bool TryGetFileMetrics(string path, out long length, out DateTime lastWriteUtc)
        {
            if (_files.TryGetValue(Normalize(path), out var entry))
            {
                length = entry.Bytes.LongLength;
                lastWriteUtc = entry.LastWriteUtc;
                return true;
            }

            length = 0;
            lastWriteUtc = DateTime.MinValue;
            return false;
        }

        public DirectoryMetrics GetDirectoryMetrics(string directory)
        {
            var root = Normalize(directory);
            if (!DirectoryExists(root))
            {
                return new DirectoryMetrics(false, 0, DateTime.MinValue);
            }

            var prefix = root.EndsWith("\\") ? root : root + "\\";
            long total = 0;
            var latest = DateTime.MinValue;
            foreach (var pair in _files)
            {
                if (pair.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || string.Equals(DirectoryName(pair.Key), root, StringComparison.OrdinalIgnoreCase))
                {
                    total += pair.Value.Bytes.LongLength;
                    if (pair.Value.LastWriteUtc > latest)
                    {
                        latest = pair.Value.LastWriteUtc;
                    }
                }
            }

            return new DirectoryMetrics(true, total, latest);
        }

        private static string Normalize(string path)
        {
            return (path ?? string.Empty).Replace('/', '\\').TrimEnd('\\');
        }

        private static string FileName(string path)
        {
            var value = Normalize(path);
            var index = value.LastIndexOf('\\');
            return index >= 0 ? value.Substring(index + 1) : value;
        }

        private static string DirectoryName(string path)
        {
            var value = Normalize(path);
            var index = value.LastIndexOf('\\');
            return index >= 0 ? value.Substring(0, index) : string.Empty;
        }

        private sealed class FileEntry
        {
            public FileEntry(byte[] bytes, DateTime lastWriteUtc)
            {
                Bytes = bytes;
                LastWriteUtc = lastWriteUtc;
            }

            public byte[] Bytes { get; }
            public DateTime LastWriteUtc { get; }
        }
    }

    internal sealed class FakeClock : IClock
    {
        public DateTime UtcNow { get; set; } = new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);
    }

    internal sealed class FakeHttp : IHttpGetClient
    {
        private readonly Dictionary<string, HttpGetResult> _map = new Dictionary<string, HttpGetResult>(StringComparer.OrdinalIgnoreCase);

        public void Set(string url, int status, string body = "")
        {
            _map[url] = new HttpGetResult(status, body, status == 0 ? "ConnectionRefused" : null);
        }

        public HttpGetResult Get(string url, IReadOnlyDictionary<string, string>? headers = null)
        {
            return _map.TryGetValue(url, out var result)
                ? result
                : new HttpGetResult(0, string.Empty, "ConnectionRefused");
        }
    }

    internal sealed class StaticCatalog : IGameCatalog
    {
        public List<GameMatchInput> Games { get; } = new List<GameMatchInput>();
        public IReadOnlyList<GameMatchInput> GetGames() => Games;
    }

    internal sealed class StaticDo : IDeliveryOptimizationSource
    {
        public string? Json { get; set; }
        public string? TryGetStatusJson() => Json;
    }
}
