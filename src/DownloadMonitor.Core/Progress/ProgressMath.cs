namespace DownloadMonitor.Core
{
    internal static class ProgressMath
    {
        public static double Clamp01(double value)
        {
            if (value < 0)
            {
                return 0;
            }

            if (value > 1)
            {
                return 1;
            }

            return value;
        }

        public static long Cap(long value, long? total)
        {
            if (value < 0)
            {
                return 0;
            }

            if (total.HasValue && total.Value > 0 && value > total.Value)
            {
                return total.Value;
            }

            return value;
        }

        public static void ApplySpeedAndEta(DownloadStatus status, SpeedEstimator speed, string key, System.DateTime now, double? storeRate)
        {
            if (status.BytesDone.HasValue)
            {
                status.BytesPerSecond = speed.Update(key, status.BytesDone.Value, now, storeRate) ?? status.BytesPerSecond ?? storeRate;
            }
            else if (storeRate.HasValue && storeRate.Value > 0)
            {
                status.BytesPerSecond = storeRate;
            }

            status.EtaSeconds = SpeedEstimator.ComputeEtaSeconds(status.BytesDone, status.BytesTotal, status.BytesPerSecond);
        }
    }
}
