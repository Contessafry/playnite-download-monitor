namespace DownloadMonitor.Core
{
    /// <summary>
    /// Optional Windows process I/O or network activity hint used by the system fallback.
    /// </summary>
    public interface IActivitySignal
    {
        double? TryGetBytesPerSecond();
    }
}
