using System;
using System.Diagnostics;
using DownloadMonitor.Core;

namespace DownloadMonitor.Plugin.Host
{
    internal sealed class WindowsDeliveryOptimizationSource : IDeliveryOptimizationSource
    {
        public string? TryGetStatusJson()
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
            {
                return null;
            }

            try
            {
                var start = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -NonInteractive -Command \"Get-DeliveryOptimizationStatus | ConvertTo-Json -Compress -Depth 3\"",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using (var process = Process.Start(start))
                {
                    if (process == null)
                    {
                        return null;
                    }

                    if (!process.WaitForExit(1500))
                    {
                        try { process.Kill(); } catch { }
                        return null;
                    }

                    var output = process.StandardOutput.ReadToEnd();
                    return string.IsNullOrWhiteSpace(output) ? null : output;
                }
            }
            catch
            {
                return null;
            }
        }
    }
}
