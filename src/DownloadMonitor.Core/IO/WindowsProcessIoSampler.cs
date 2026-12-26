using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;


namespace DownloadMonitor.Core
{
    /// <summary>
    /// Samples Write/Read/OtherTransferCount via GetProcessIoCounters.
    /// Returns zeros on non-Windows hosts or when a process cannot be queried.
    /// </summary>
    public sealed class WindowsProcessIoSampler : IProcessIoSampler
    {
        public static readonly WindowsProcessIoSampler Instance = new WindowsProcessIoSampler();

        private const uint ProcessQueryLimitedInformation = 0x1000;

        public ProcessIoSnapshot Sample(IReadOnlyList<string> processNames)
        {
            if (!IsWindows() || processNames == null || processNames.Count == 0)
            {
                return ProcessIoSnapshot.Zero;
            }

            long read = 0;
            long write = 0;
            long other = 0;
            var seen = new HashSet<int>();

            foreach (var rawName in processNames)
            {
                var name = NormalizeProcessName(rawName);
                if (string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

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
                        if (!seen.Add(process.Id))
                        {
                            continue;
                        }

                        if (TryReadCounters(process, out var counters))
                        {
                            read += ToInt64(counters.ReadTransferCount);
                            write += ToInt64(counters.WriteTransferCount);
                            other += ToInt64(counters.OtherTransferCount);
                        }
                    }
                    catch (Win32Exception)
                    {
                    }
                    catch (InvalidOperationException)
                    {
                    }
                    catch (UnauthorizedAccessException)
                    {
                    }
                    catch
                    {
                    }
                    finally
                    {
                        try
                        {
                            process.Dispose();
                        }
                        catch
                        {
                        }
                    }
                }
            }

            return new ProcessIoSnapshot(read, write, other);
        }

        private static bool TryReadCounters(Process process, out IoCounters counters)
        {
            counters = default;
            var handle = IntPtr.Zero;
            var opened = false;
            try
            {
                handle = OpenProcess(ProcessQueryLimitedInformation, false, process.Id);
                opened = handle != IntPtr.Zero;
                if (!opened)
                {
                    try
                    {
                        handle = process.Handle;
                    }
                    catch (Win32Exception)
                    {
                        return false;
                    }
                    catch (InvalidOperationException)
                    {
                        return false;
                    }
                    catch (UnauthorizedAccessException)
                    {
                        return false;
                    }
                }

                if (handle == IntPtr.Zero)
                {
                    return false;
                }

                if (!GetProcessIoCounters(handle, out counters))
                {
                    return false;
                }

                return true;
            }
            catch (Win32Exception)
            {
                return false;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
            finally
            {
                if (opened && handle != IntPtr.Zero)
                {
                    try
                    {
                        CloseHandle(handle);
                    }
                    catch
                    {
                    }
                }
            }
        }

        private static string NormalizeProcessName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return string.Empty;
            }

            var trimmed = name!.Trim();
            if (trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                trimmed = trimmed.Substring(0, trimmed.Length - 4);
            }

            return trimmed;
        }

        private static long ToInt64(ulong value)
        {
            return value > long.MaxValue ? long.MaxValue : (long)value;
        }

        private static bool IsWindows()
        {
            var platform = Environment.OSVersion.Platform;
            return platform == PlatformID.Win32NT ||
                   platform == PlatformID.Win32Windows ||
                   platform == PlatformID.Win32S;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint processAccess, bool inheritHandle, int processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetProcessIoCounters(IntPtr processHandle, out IoCounters ioCounters);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        [StructLayout(LayoutKind.Sequential)]
        private struct IoCounters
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
