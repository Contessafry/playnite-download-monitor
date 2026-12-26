using System;
using System.Collections.Generic;

namespace DownloadMonitor.Core
{
    /// <summary>
    /// Reads only newly appended log bytes. On first sight, seeds from a bounded tail
    /// so a multi-megabyte store log is not parsed in full.
    /// </summary>
    public sealed class IncrementalLogTail
    {
        private readonly int _seedTailBytes;
        private long _offset;
        private string _remainder = string.Empty;
        private bool _seeded;

        public IncrementalLogTail(int seedTailBytes = 256 * 1024)
        {
            _seedTailBytes = seedTailBytes;
        }

        public long Offset => _offset;

        public IReadOnlyList<string> ReadNewLines(IFileSystem fileSystem, string? path)
        {
            var lines = new List<string>();
            if (fileSystem == null || string.IsNullOrWhiteSpace(path))
            {
                return lines;
            }

            try
            {
                if (!fileSystem.FileExists(path!))
                {
                    return lines;
                }

                if (!fileSystem.TryGetFileMetrics(path!, out var length, out _))
                {
                    return lines;
                }

                if (!_seeded)
                {
                    var seed = fileSystem.ReadTail(path!, _seedTailBytes) ?? string.Empty;
                    _offset = length;
                    _seeded = true;
                    AppendLines(seed, lines, true);
                    return lines;
                }

                if (length < _offset)
                {
                    _offset = 0;
                    _remainder = string.Empty;
                }

                if (length == _offset)
                {
                    return lines;
                }

                var chunk = fileSystem.ReadFromOffset(path!, _offset, out _offset) ?? string.Empty;
                AppendLines(chunk, lines, false);
            }
            catch
            {
                return lines;
            }

            return lines;
        }

        private void AppendLines(string text, List<string> lines, bool dropPartialHead)
        {
            var combined = _remainder + (text ?? string.Empty);
            if (dropPartialHead)
            {
                var firstBreak = combined.IndexOfAny(new[] { '\n', '\r' });
                if (firstBreak >= 0 && firstBreak < combined.Length - 1 && combined.Length >= _seedTailBytes / 2)
                {
                    combined = combined.Substring(firstBreak + 1);
                }
            }

            var parts = combined.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None);
            if (parts.Length == 0)
            {
                _remainder = string.Empty;
                return;
            }

            var endsWithBreak = combined.EndsWith("\n", StringComparison.Ordinal) || combined.EndsWith("\r", StringComparison.Ordinal);
            var last = parts.Length - 1;
            for (var i = 0; i < last; i++)
            {
                if (!string.IsNullOrWhiteSpace(parts[i]))
                {
                    lines.Add(parts[i]);
                }
            }

            if (endsWithBreak)
            {
                if (!string.IsNullOrWhiteSpace(parts[last]))
                {
                    lines.Add(parts[last]);
                }

                _remainder = string.Empty;
            }
            else
            {
                _remainder = parts[last] ?? string.Empty;
            }
        }
    }
}
