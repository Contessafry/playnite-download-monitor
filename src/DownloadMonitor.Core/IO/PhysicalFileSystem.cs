using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DownloadMonitor.Core
{
    public sealed class PhysicalFileSystem : IFileSystem
    {
        private const FileShare SharedRead = FileShare.ReadWrite | FileShare.Delete;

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
            using (var stream = OpenShared(path))
            using (var reader = new StreamReader(stream, Encoding.UTF8, true))
            {
                return reader.ReadToEnd();
            }
        }

        public string ReadTail(string path, int maxBytes)
        {
            using (var stream = OpenShared(path))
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

        public string ReadFromOffset(string path, long offset, out long newOffset)
        {
            newOffset = offset < 0 ? 0 : offset;
            using (var stream = OpenShared(path))
            {
                if (offset < 0 || offset > stream.Length)
                {
                    offset = 0;
                }

                stream.Seek(offset, SeekOrigin.Begin);
                using (var reader = new StreamReader(stream, Encoding.UTF8, true, 4096, true))
                {
                    var text = reader.ReadToEnd();
                    newOffset = stream.Length;
                    return text;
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
                    catch (IOException)
                    {
                    }
                    catch (UnauthorizedAccessException)
                    {
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
                return new DirectoryMetrics(true, total, latest);
            }

            return new DirectoryMetrics(true, total, latest);
        }

        private static FileStream OpenShared(string path)
        {
            return new FileStream(path, FileMode.Open, FileAccess.Read, SharedRead);
        }
    }
}
