namespace DownloadMonitor.Core
{
    public sealed class NullDeliveryOptimizationSource : IDeliveryOptimizationSource
    {
        public static readonly NullDeliveryOptimizationSource Instance = new NullDeliveryOptimizationSource();

        public string? TryGetStatusJson()
        {
            return null;
        }
    }
}
