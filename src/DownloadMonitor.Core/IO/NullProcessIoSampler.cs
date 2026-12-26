using System.Collections.Generic;

namespace DownloadMonitor.Core
{
    public sealed class NullProcessIoSampler : IProcessIoSampler
    {
        public static readonly NullProcessIoSampler Instance = new NullProcessIoSampler();

        public ProcessIoSnapshot Sample(IReadOnlyList<string> processNames)
        {
            return ProcessIoSnapshot.Zero;
        }
    }
}
