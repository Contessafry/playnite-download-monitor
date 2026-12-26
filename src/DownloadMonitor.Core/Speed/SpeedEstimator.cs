using System;
using System.Collections.Generic;

namespace DownloadMonitor.Core
{
    public sealed class SpeedEstimator
    {
        private readonly TimeSpan _window;
        private readonly Dictionary<string, List<Sample>> _samples = new Dictionary<string, List<Sample>>(StringComparer.OrdinalIgnoreCase);

        public SpeedEstimator(TimeSpan? window = null)
        {
            _window = window ?? TimeSpan.FromSeconds(8);
        }

        public double? Update(string key, long bytesDone, DateTime utcNow)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return null;
            }

            if (!_samples.TryGetValue(key, out var list))
            {
                list = new List<Sample>();
                _samples[key] = list;
            }

            list.Add(new Sample(utcNow, bytesDone));
            var cutoff = utcNow - _window;
            list.RemoveAll(sample => sample.At < cutoff);

            if (list.Count < 2)
            {
                return null;
            }

            var first = list[0];
            var last = list[list.Count - 1];
            var seconds = (last.At - first.At).TotalSeconds;
            if (seconds <= 0.2)
            {
                return null;
            }

            var delta = last.Bytes - first.Bytes;
            if (delta < 0)
            {
                return 0;
            }

            return delta / seconds;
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
            }
        }

        private readonly struct Sample
        {
            public Sample(DateTime at, long bytes)
            {
                At = at;
                Bytes = bytes;
            }

            public DateTime At { get; }
            public long Bytes { get; }
        }
    }
}
