using System;

namespace DownloadMonitor.Core
{
    public interface IClock
    {
        DateTime UtcNow { get; }
    }
}
