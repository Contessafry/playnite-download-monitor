using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DownloadMonitor.Core
{
    public sealed class PhysicalFileSystem : IFileSystem
    {
        public bool FileExists(string path)
        {
            try
            {
                return !string.IsNullOrWhiteSpace(path) && File.Exists(path);
            }
            catch
            {
                return false;
            }
        }

        public bool DirectoryExists(string path)
        {
            try
            {
                return !string.IsNullOrWhiteSpace(path) && Directory.Exists(path);
            }
            catch
            {
                return false;
            }
        }

        public string ReadAllText(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(stream, Encoding.UTF8, true))
            {
                return reader.ReadToEnd();
            }
        }

        public string ReadTail(string path, int maxBytes)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (stream.Length <= maxBytes)
                {
                    using (var reader = new StreamReader(stream, Encoding.UTF8, true))
                    {
                        return reader.ReadToEnd();
                    }
                }

                stream.Seek(-maxBytes, SeekOrigin.End);
                using (var reader = new StreamReader(stream, Encoding.UTF8, true))
                {
                    return reader.ReadToEnd();
                }
            }
        }

        public IReadOnlyList<string> EnumerateFiles(string directory, string searchPattern, bool recursive)
        {
            try
            {
                if (!DirectoryExists(directory))
                {
                    return Array.Empty<string>();
                }

                return Directory.GetFiles(
                    directory,
                    searchPattern,
                    recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly);
            }
            catch
            {
                return Array.Empty<string>();
            }
        }

        public IReadOnlyList<string> EnumerateDirectories(string directory)
        {
            try
            {
                if (!DirectoryExists(directory))
                {
                    return Array.Empty<string>();
                }

                return Directory.GetDirectories(directory);
            }
            catch
            {
                return Array.Empty<string>();
            }
        }

        public bool TryGetFileMetrics(string path, out long length, out DateTime lastWriteUtc)
        {
            length = 0;
            lastWriteUtc = DateTime.MinValue;
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists)
                {
                    return false;
                }

                length = info.Length;
                lastWriteUtc = info.LastWriteTimeUtc;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public DirectoryMetrics GetDirectoryMetrics(string directory)
        {
            if (!DirectoryExists(directory))
            {
                return new DirectoryMetrics(false, 0, DateTime.MinValue);
            }

            long total = 0;
            var latest = DateTime.MinValue;
            try
            {
                var root = new DirectoryInfo(directory);
                latest = root.LastWriteTimeUtc;
                foreach (var file in root.EnumerateFiles("*", SearchOption.AllDirectories))
                {
                    try
                    {
                        total += file.Length;
                        if (file.LastWriteTimeUtc > latest)
                        {
                            latest = file.LastWriteTimeUtc;
                        }
                    }
                    catch
                    {
                        // Skip files that disappear or cannot be read.
                    }
                }
            }
            catch
            {
                return new DirectoryMetrics(true, total, latest);
            }

            return new DirectoryMetrics(true, total, latest);
        }
    }
}
