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

        /// <summary>The living targets 'group' names: the name itself or its numbered members ("Blue Wing 1", as
        /// EventCutscene.Numbered matches them).</summary>
        public int MatchingAlive(string group)
        {
            int count = 0;
            foreach (var name in seen)
                if ((name.Equals(group ?? "", StringComparison.OrdinalIgnoreCase) || EventCutscene.Numbered(name, group ?? "")) && IsAlive(name))
                    count++;
            return count;
        }
        /// <summary>The targets 'group' names that the player or their side destroyed.</summary>
        public int MatchingPlayerDestroyed(string group)
        {
            int count = 0;
            foreach (var name in seen)
                if ((name.Equals(group ?? "", StringComparison.OrdinalIgnoreCase) || EventCutscene.Numbered(name, group ?? "")) && PlayerDestroyed(name))
                    count++;
            return count;
        }
        /// <summary>Whether 'group' or a numbered member of it was seen.</summary>
        public bool SeenMatching(string group)
        {
            foreach (var name in seen)
                if (name.Equals(group ?? "", StringComparison.OrdinalIgnoreCase) || EventCutscene.Numbered(name, group ?? "")) return true;
            return false;
        }

        public bool AllDestroyed(IEnumerable<string> names)
        {
            foreach (string name in names)
                if (IsAlive(name)) return false;
            return true;
        }
    }
}
