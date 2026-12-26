namespace DownloadMonitor.Core
{
    public interface IDeliveryOptimizationSource
    {
        string? TryGetStatusJson();
    }
}
