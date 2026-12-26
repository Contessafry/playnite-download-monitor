namespace DownloadMonitor.Core
{
    public sealed class NullActivitySignal : IActivitySignal
    {
        public static readonly NullActivitySignal Instance = new NullActivitySignal();

        public double? TryGetBytesPerSecond()
        {
            return null;
        }
    }
}
