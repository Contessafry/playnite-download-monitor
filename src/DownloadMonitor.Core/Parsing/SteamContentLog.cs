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
        public DateTime? CurrentDownloadRateAt { get; set; }
    }

    public sealed class SteamAppLogState
    {
        public string AppId { get; set; } = string.Empty;
        public DownloadPhase? Phase { get; set; }
        public bool Completed { get; set; }
        public bool Committing { get; set; }
        public long? BytesDone { get; set; }
        public long? BytesTotal { get; set; }
        public long DownloadDone { get; set; }
        public long DownloadTotal { get; set; }
        public long StageDone { get; set; }
        public long StageTotal { get; set; }
        public DateTime UpdatedAt { get; set; }
    }

    public static class SteamContentLog
    {
        private static readonly Regex AppIdRegex = new Regex(@"AppID\s+(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RateRegex = new Regex(@"Current download rate:\s*([0-9]+(?:\.[0-9]+)?)\s*Mbps", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex DownloadProgressRegex = new Regex(@"download\s+(\d+)\s*/\s*(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex StageProgressRegex = new Regex(@"stage\s+(\d+)\s*/\s*(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex StateChangedRegex = new Regex(@"(?:App update changed|state changed)\s*:\s*(.+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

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
                state.CurrentDownloadRateAt = now;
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

            var stateMatch = StateChangedRegex.Match(text);
            if (stateMatch.Success)
            {
                ApplyFlags(app, stateMatch.Groups[1].Value);
            }
            else if (ContainsAny(lower, "scheduler finished") ||
                     (ContainsAny(lower, "fully installed") && !ContainsAny(lower, "update required", "downloading", "staging", "update running")))
            {
                MarkCompleted(app);
            }
            else if (ContainsAny(lower, "update paused", "suspended"))
            {
                app.Completed = false;
                app.Committing = false;
                app.Phase = DownloadPhase.Paused;
            }
            else if (ContainsAny(lower, "committing"))
            {
                app.Completed = false;
                app.Committing = true;
                app.Phase = DownloadPhase.Staging;
            }
            else if (ContainsAny(lower, "staging", "preallocating"))
            {
                app.Completed = false;
                app.Committing = false;
                app.Phase = DownloadPhase.Staging;
            }
            else if (ContainsAny(lower, "validating"))
            {
                app.Completed = false;
                app.Committing = false;
                app.Phase = DownloadPhase.Verifying;
            }
            else if (ContainsAny(lower, "downloading", "update running", "update started"))
            {
                app.Completed = false;
                app.Committing = false;
                app.Phase = DownloadPhase.Downloading;
            }
            else if (ContainsAny(lower, "update required") && !ContainsAny(lower, "update running", "downloading"))
            {
                app.Completed = false;
                app.Committing = false;
                app.Phase = DownloadPhase.Queued;
            }

            var download = DownloadProgressRegex.Match(text);
            if (download.Success &&
                long.TryParse(download.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var downloadDone) &&
                long.TryParse(download.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var downloadTotal))
            {
                app.DownloadDone = downloadDone;
                if (downloadTotal > 0)
                {
                    app.DownloadTotal = downloadTotal;
                }

                app.BytesDone = downloadDone;
                app.BytesTotal = downloadTotal > 0 ? downloadTotal : app.BytesTotal;
            }

            var stage = StageProgressRegex.Match(text);
            if (stage.Success &&
                long.TryParse(stage.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var stageDone) &&
                long.TryParse(stage.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var stageTotal))
            {
                app.StageDone = stageDone;
                if (stageTotal > 0)
                {
                    app.StageTotal = stageTotal;
                }
            }
        }

        private static void ApplyFlags(SteamAppLogState app, string flagsText)
        {
            var flags = (flagsText ?? string.Empty).Trim().TrimEnd(',');
            var lower = flags.ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(lower) ||
                string.Equals(lower, "none", StringComparison.Ordinal) ||
                ContainsAny(lower, "fully installed"))
            {
                MarkCompleted(app);
                return;
            }

            if (ContainsAny(lower, "paused", "suspended"))
            {
                app.Completed = false;
                app.Committing = false;
                app.Phase = DownloadPhase.Paused;
                return;
            }

            if (ContainsAny(lower, "committing"))
            {
                app.Completed = false;
                app.Committing = true;
                app.Phase = DownloadPhase.Staging;
                return;
            }

            if (ContainsAny(lower, "validating"))
            {
                app.Completed = false;
                app.Committing = false;
                app.Phase = DownloadPhase.Verifying;
                return;
            }

            if (ContainsAny(lower, "downloading"))
            {
                app.Completed = false;
                app.Committing = false;
                app.Phase = DownloadPhase.Downloading;
                return;
            }

            if (ContainsAny(lower, "staging", "preallocating"))
            {
                app.Completed = false;
                app.Committing = false;
                app.Phase = DownloadPhase.Staging;
                return;
            }

            if (ContainsAny(lower, "running update", "update running"))
            {
                app.Completed = false;
                app.Committing = false;
                app.Phase = DownloadPhase.Downloading;
            }
        }

        private static void MarkCompleted(SteamAppLogState app)
        {
            app.Completed = true;
            app.Committing = false;
            app.Phase = DownloadPhase.Completed;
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
