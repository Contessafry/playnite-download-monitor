using System.Collections.Generic;

namespace DownloadMonitor.Core
{
    /// <summary>
    /// Cumulative process I/O counters. Implementations must be safe to call every second
    /// without administrator privileges and must return zeros when sampling is unavailable.
    /// </summary>
    public interface IProcessIoSampler
    {
        ProcessIoSnapshot Sample(IReadOnlyList<string> processNames);
    }

    public readonly struct ProcessIoSnapshot
    {
        public ProcessIoSnapshot(long readTransferCount, long writeTransferCount, long otherTransferCount)
        {
            ReadTransferCount = readTransferCount < 0 ? 0 : readTransferCount;
            WriteTransferCount = writeTransferCount < 0 ? 0 : writeTransferCount;
            OtherTransferCount = otherTransferCount < 0 ? 0 : otherTransferCount;
        }

        public long ReadTransferCount { get; }
        public long WriteTransferCount { get; }
        public long OtherTransferCount { get; }

        public static ProcessIoSnapshot Zero => new ProcessIoSnapshot(0, 0, 0);
    }
}
