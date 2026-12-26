using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace DownloadMonitor.Core
{
    public sealed class SpeedEstimator
    {
        private readonly TimeSpan _window;
        private readonly Dictionary<string, List<Sample>> _samples = new Dictionary<string, List<Sample>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, double> _storeRates = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        public SpeedEstimator(TimeSpan? window = null)
        {
            _window = window ?? TimeSpan.FromSeconds(5);
        }

        public double? Update(string key, long bytesDone, DateTime utcNow)
        {
            return Update(key, bytesDone, utcNow, null);
        }

        public double? Update(string key, long bytesDone, DateTime utcNow, double? storeBytesPerSecond)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return storeBytesPerSecond;
            }

            if (storeBytesPerSecond.HasValue && storeBytesPerSecond.Value > 0)
            {
                _storeRates[key] = storeBytesPerSecond.Value;
            }

            if (!_samples.TryGetValue(key, out var list))
            {
                list = new List<Sample>();
                _samples[key] = list;
            }

            list.Add(new Sample(utcNow, bytesDone, Stopwatch.GetTimestamp()));
            var cutoff = utcNow - _window;
            list.RemoveAll(sample => sample.At < cutoff);

            double? smoothed = null;
            if (list.Count >= 2)
            {
                var first = list[0];
                var last = list[list.Count - 1];
                var seconds = (last.At - first.At).TotalSeconds;
                if (seconds > 0.2)
                {
                    var delta = last.Bytes - first.Bytes;
                    smoothed = delta < 0 ? 0 : delta / seconds;
                }
            }

            if (smoothed.HasValue && smoothed.Value > 0)
            {
                return smoothed;
            }

            if (_storeRates.TryGetValue(key, out var stored) && stored > 0)
            {
                return stored;
            }

            return smoothed;
        }

        public static double? ComputeEtaSeconds(long? bytesDone, long? bytesTotal, double? bytesPerSecond)
        {
            if (!bytesDone.HasValue || !bytesTotal.HasValue || !bytesPerSecond.HasValue)
            {
                return null;
            }

            if (bytesPerSecond.Value <= 1 || bytesTotal.Value <= bytesDone.Value)
            {
                return bytesTotal.Value <= bytesDone.Value ? 0 : (double?)null;
            }

            return (bytesTotal.Value - bytesDone.Value) / bytesPerSecond.Value;
        }

        public void ForgetMissing(ICollection<string> activeKeys)
        {
            var stale = new List<string>();
            foreach (var key in _samples.Keys)
            {
                if (!activeKeys.Contains(key))
                {
                    stale.Add(key);
                }
            }

            foreach (var key in stale)
            {
                _samples.Remove(key);
                _storeRates.Remove(key);
            }

            stale.Clear();
            foreach (var key in _storeRates.Keys)
            {
                if (!activeKeys.Contains(key))
                {
                    stale.Add(key);
                }
            }

            foreach (var key in stale)
            {
                _storeRates.Remove(key);
            }
        }

        private readonly struct Sample
        {
            public Sample(DateTime at, long bytes, long timestamp)
            {
                At = at;
                Bytes = bytes;
                Timestamp = timestamp;
            }

            public DateTime At { get; }
            public long Bytes { get; }
            public long Timestamp { get; }
        }
    }
}
