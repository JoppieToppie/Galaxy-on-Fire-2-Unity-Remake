using System;
using System.Collections.Generic;

namespace GoF2Remake.Events
{
    /// <summary>Persistent state for a named event target. Missing proxies are not deaths: the target may be unloading or
    /// handing over, or hidden for a cutscene. A real destruction is, whoever made it (an NPC's kill too, or the mission
    /// could never finish); the player's own kills are also kept (PlayerDestroyed).</summary>
    internal sealed class EventNamedTargetTracker
    {
        readonly HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> destroyed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> playerDestroyed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public void Observe(string name, bool flying, ulong killer, bool wasDestroyed)
        {
            if (string.IsNullOrWhiteSpace(name)) return;
            seen.Add(name);
            if (flying) return;
            if (killer != ulong.MaxValue) { playerDestroyed.Add(name); destroyed.Add(name); }
            else if (wasDestroyed) destroyed.Add(name);
        }

        /// <summary>Unknown is alive, and so is one that is only absent or hidden. Dead after a real destruction.</summary>
        public bool IsAlive(string name) => !destroyed.Contains(name ?? "");

        /// <summary>Destroyed by the player or their side.</summary>
        public bool PlayerDestroyed(string name) => playerDestroyed.Contains(name ?? "");

        public bool WasSeen(string name) => seen.Contains(name ?? "");

        public bool AllDestroyed(IEnumerable<string> names)
        {
            foreach (string name in names)
                if (IsAlive(name)) return false;
            return true;
        }
    }
}
