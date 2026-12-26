using System;
using System.Collections.Generic;

namespace DownloadMonitor.Core
{
    /// <summary>
    /// Anchors to authoritative store bytes and integrates 1-second WriteTransferCount
    /// deltas between sparse manifest/log flushes. Integrated progress is capped at 99%
    /// until the store confirms completion.
    /// </summary>
    internal sealed class IoProgressTracker
    {
        public const double IncompleteCap = 0.99d;

        private readonly Dictionary<string, Session> _sessions = new Dictionary<string, Session>(StringComparer.OrdinalIgnoreCase);

        public long Integrate(string key, long authoritativeDone, long total, long writeTransferCount, bool complete)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return CapIncomplete(Math.Max(0, authoritativeDone), total, complete);
            }

            if (!_sessions.TryGetValue(key, out var session))
            {
                session = new Session();
                _sessions[key] = session;
            }

            var auth = Math.Max(0, authoritativeDone);
            if (!session.HasBaseline)
            {
                session.HasBaseline = true;
                session.Anchor = auth;
                session.IoOffset = 0;
                session.LastWrite = Math.Max(0, writeTransferCount);
            }
            else
            {
                var write = Math.Max(0, writeTransferCount);
                var delta = write >= session.LastWrite ? write - session.LastWrite : 0;
                session.LastWrite = write;

                if (auth > session.Anchor)
                {
                    session.Anchor = auth;
                    session.IoOffset = 0;
                }
                else
                {
                    session.IoOffset += delta;
                }
            }

            var integrated = session.Anchor + session.IoOffset;
            if (auth > integrated)
            {
                integrated = auth;
                session.Anchor = auth;
                session.IoOffset = 0;
            }

            return CapIncomplete(integrated, total, complete);
        }

        public void ForgetMissing(ICollection<string> activeKeys)
        {
            var stale = new List<string>();
            foreach (var key in _sessions.Keys)
            {
                if (activeKeys == null || !activeKeys.Contains(key))
                {
                    stale.Add(key);
                }
            }

            foreach (var key in stale)
            {
                _sessions.Remove(key);
            }
        }

        public static long CapIncomplete(long done, long total, bool complete)
        {
            if (done < 0)
            {
                done = 0;
            }

            if (complete || total <= 0)
            {
                return total > 0 && done > total ? total : done;
            }

            var cap = (long)Math.Floor(total * IncompleteCap);
            if (cap < 0)
            {
                cap = 0;
            }

            if (total > 1 && cap >= total)
            {
                cap = total - 1;
            }

            return done > cap ? cap : done;
        }

        private sealed class Session
        {
            public bool HasBaseline;
            public long Anchor;
            public long IoOffset;
            public long LastWrite;
        }
    }
}
