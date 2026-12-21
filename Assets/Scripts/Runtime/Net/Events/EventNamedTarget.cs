using System;
using System.Collections.Generic;

namespace GoF2Remake.Events
{
    /// <summary>Persistent state for a named event target. Missing proxies are not deaths: the target may be unloading or handing over.</summary>
    internal sealed class EventNamedTargetTracker
    {
        readonly HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> playerDestroyed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public void Observe(string name, bool flying, ulong killer)
        {
            if (string.IsNullOrWhiteSpace(name)) return;
            seen.Add(name);
            if (!flying && killer != ulong.MaxValue) playerDestroyed.Add(name);
        }

        /// <summary>Unknown is alive. A target only becomes dead after a destruction state with player/side credit.</summary>
        public bool IsAlive(string name) => !playerDestroyed.Contains(name ?? "");

        public bool WasSeen(string name) => seen.Contains(name ?? "");

        public bool AllDestroyed(IEnumerable<string> names)
        {
            foreach (string name in names)
                if (IsAlive(name)) return false;
            return true;
        }
    }
}
