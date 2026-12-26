using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace DownloadMonitor.Core
{
    public sealed class SteamContentLogState
    {
        public Dictionary<string, SteamAppLogState> Apps { get; } = new Dictionary<string, SteamAppLogState>(StringComparer.OrdinalIgnoreCase);
        public double? CurrentDownloadRateBytesPerSecond { get; set; }
    }

    public sealed class SteamAppLogState
    {
        public string AppId { get; set; } = string.Empty;
        public DownloadPhase? Phase { get; set; }
        public bool Completed { get; set; }
        public long? BytesDone { get; set; }
        public long? BytesTotal { get; set; }
        public DateTime UpdatedAt { get; set; }
    }

    public static class SteamContentLog
    {
        private static readonly Regex AppIdRegex = new Regex(@"AppID\s+(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RateRegex = new Regex(@"Current download rate:\s*([0-9]+(?:\.[0-9]+)?)\s*Mbps", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex ProgressRegex = new Regex(@"download\s+(\d+)\s*/\s*(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static void ApplyLines(SteamContentLogState state, IEnumerable<string> lines, DateTime now)
        {
            if (state == null || lines == null)
            {
                return;
            }

            foreach (var line in lines)
            {
                ApplyLine(state, line, now);
            }
        }

        public static void ApplyLine(SteamContentLogState state, string? line, DateTime now)
        {
            if (state == null || string.IsNullOrWhiteSpace(line))
            {
                return;
            }

            var text = line!;

            var rateMatch = RateRegex.Match(text);
            if (rateMatch.Success &&
                double.TryParse(rateMatch.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var mbps))
            {
                // Steam reports megabits per second.
                state.CurrentDownloadRateBytesPerSecond = mbps * 1_000_000d / 8d;
            }

            var appMatch = AppIdRegex.Match(text);
            if (!appMatch.Success)
            {
                return;
            }

            var appId = appMatch.Groups[1].Value;
            if (!state.Apps.TryGetValue(appId, out var app))
            {
                app = new SteamAppLogState { AppId = appId };
                state.Apps[appId] = app;
            }

            app.UpdatedAt = now;
            var lower = text.ToLowerInvariant();

            if (ContainsAny(lower, "fully installed") && !ContainsAny(lower, "update required", "downloading", "staging", "update running"))
            {
                app.Completed = true;
                app.Phase = DownloadPhase.Completed;
            }
            else if (ContainsAny(lower, "update paused", "suspended"))
            {
                app.Completed = false;
                app.Phase = DownloadPhase.Paused;
            }
            else if (ContainsAny(lower, "staging", "committing", "preallocating"))
            {
                app.Completed = false;
                app.Phase = DownloadPhase.Staging;
            }
            else if (ContainsAny(lower, "validating"))
            {
                app.Completed = false;
                app.Phase = DownloadPhase.Verifying;
            }
            else if (ContainsAny(lower, "downloading", "update running"))
            {
                app.Completed = false;
                app.Phase = DownloadPhase.Downloading;
            }
            else if (ContainsAny(lower, "update required") && !ContainsAny(lower, "update running", "downloading"))
            {
                app.Completed = false;
                app.Phase = DownloadPhase.Queued;
            }

            var progress = ProgressRegex.Match(text);
            if (progress.Success &&
                long.TryParse(progress.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var done) &&
                long.TryParse(progress.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var total))
            {
                app.BytesDone = done;
                app.BytesTotal = total > 0 ? total : app.BytesTotal;
            }
        }

        private static bool ContainsAny(string line, params string[] tokens)
        {
            foreach (var token in tokens)
            {
                if (line.IndexOf(token, StringComparison.Ordinal) >= 0)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
