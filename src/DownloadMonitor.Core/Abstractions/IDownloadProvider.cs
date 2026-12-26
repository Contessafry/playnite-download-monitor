using System.Collections.Generic;

namespace DownloadMonitor.Core
{
    public interface IDownloadProvider
    {
        StoreKind Store { get; }
        bool IsAvailable { get; }
        IReadOnlyList<DownloadStatus> Poll();
    }
}
