using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using DownloadMonitor.Core;

namespace DownloadMonitor.Plugin.Host
{
    internal sealed class WindowsActivitySignal : IActivitySignal
    {
        private static readonly string[] ProcessNames =
        {
            "steam",
            "EpicGamesLauncher",
            "XboxPcApp",
            "GamingServices",
            "Battle.net",
            "Agent",
            "RiotClientServices"
        };

        private long? _lastBytes;
        private DateTime _lastAt;

        public double? TryGetBytesPerSecond()
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
            {
                return null;
            }

            try
            {
                long total = 0;
                var found = false;
                foreach (var name in ProcessNames)
                {
                    Process[] processes;
                    try
                    {
                        processes = Process.GetProcessesByName(name);
                    }
                    catch
                    {
                        continue;
                    }

                    foreach (var process in processes)
                    {
                        try
                        {
                            if (TryGetIoBytes(process, out var bytes))
                            {
                                total += bytes;
                                found = true;
                            }
                        }
                        catch
                        {
                            // Access denied is expected without extra privileges.
                        }
                        finally
                        {
                            process.Dispose();
                        }
                    }
                }

                if (!found)
                {
                    return null;
                }

                var now = DateTime.UtcNow;
                double? rate = null;
                if (_lastBytes.HasValue)
                {
                    var seconds = (now - _lastAt).TotalSeconds;
                    if (seconds > 0.2)
                    {
                        var delta = total - _lastBytes.Value;
                        rate = delta > 0 ? delta / seconds : 0;
                    }
                }

                _lastBytes = total;
                _lastAt = now;
                return rate;
            }
            catch
            {
                return null;
            }
        }

        private static bool TryGetIoBytes(Process process, out long bytes)
        {
            bytes = 0;
            IO_COUNTERS counters;
            if (!GetProcessIoCounters(process.Handle, out counters))
            {
                return false;
            }

            bytes = (long)(counters.ReadTransferCount + counters.WriteTransferCount + counters.OtherTransferCount);
            return true;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetProcessIoCounters(IntPtr hProcess, out IO_COUNTERS counters);

        [StructLayout(LayoutKind.Sequential)]
        private struct IO_COUNTERS
        {
            public ulong ReadOperationCount;
            public ulong WriteOperationCount;
            public ulong OtherOperationCount;
            public ulong ReadTransferCount;
            public ulong WriteTransferCount;
            public ulong OtherTransferCount;
        }
    }
}
