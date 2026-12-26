using System;
using System.Collections.Generic;

namespace DownloadMonitor.Core
{
    public interface IFileSystem
    {
        bool FileExists(string path);
        bool DirectoryExists(string path);
        string ReadAllText(string path);
        string ReadTail(string path, int maxBytes);
        string ReadFromOffset(string path, long offset, out long newOffset);
        IReadOnlyList<string> EnumerateFiles(string directory, string searchPattern, bool recursive);
        IReadOnlyList<string> EnumerateDirectories(string directory);
        bool TryGetFileMetrics(string path, out long length, out DateTime lastWriteUtc);
        DirectoryMetrics GetDirectoryMetrics(string directory);
    }

    public readonly struct DirectoryMetrics
    {
        public DirectoryMetrics(bool exists, long totalBytes, DateTime lastWriteUtc)
        {
            Exists = exists;
            TotalBytes = totalBytes;
            LastWriteUtc = lastWriteUtc;
        }

        public bool Exists { get; }
        public long TotalBytes { get; }
        public DateTime LastWriteUtc { get; }
    }
}
