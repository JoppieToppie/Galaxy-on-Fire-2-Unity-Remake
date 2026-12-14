// MovieCueWords.cs
// Movie mode's pick lists (asked for 2026-12-02: names and orders "selectable from list instead of typing ... only when
// manual input is actually necessary"): a cue's command line read and changed one part at a time, so a list can set a
// cue's ship, its order, its target or a spawn's ship type and side while the rest of the line stays as it was typed.
// Plain text work on the commands' own words (EventShipOrders' "npc" orders, NetAdmin's "spawn"). A line with a quoted
// name isn't taken apart (the lists then aren't shown: the line itself is edited).

using System;
using System.Collections.Generic;

namespace GoF2Remake.Events
{
    public static class MovieCueWords
    {
        /// <summary>A spawn's sides, as the list shows them (the command's own words; without one a ship is an enemy).</summary>
        public static readonly string[] Sides = { "enemy", "friendly", "neutral", "standing" };

        static readonly string[] SideWords = { "enemy", "friendly", "neutral", "standing", "hostile", "friend" };

        static List<string> Split(string text) =>
            new List<string>(MovieTimeline.Clean(text).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));

        static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        // ---- npc [players] <ship> <order> ... --------------------------------------------------------------------

        /// <summary>The words of an "npc" cue, where its ship's name starts and where its order is. False: not such a line
        /// (another command, no order yet, a quoted name).</summary>
        public static bool Npc(string command, out List<string> w, out int ship, out int order)
        {
            w = Split(command);
            ship = order = -1;
            if (w.Count < 3 || !Is(w[0], "npc") || command.IndexOf('"') >= 0) return false;
            ship = w[1].StartsWith("@") ? 2 : 1;
            if (ship == 2 && w[1].Contains("["))
            {
                int close = w.FindIndex(1, word => word.Contains("]"));
                if (close < 0) return false;
                ship = close + 1;
            }
            for (int i = ship + 1; i < w.Count && order < 0; i++) if (EventShipOrders.IsOrder(w[i])) order = i;
            return order > 0;
        }

        public static string NpcShip(string command) =>
            Npc(command, out var w, out int ship, out int order) ? string.Join(" ", w.GetRange(ship, order - ship)) : "";

        public static string NpcOrder(string command) => Npc(command, out var w, out _, out int order) ? w[order].ToLowerInvariant() : "";

        public static string WithNpcShip(string command, string name)
        {
            if (!Npc(command, out var w, out int ship, out int order) || string.IsNullOrWhiteSpace(name)) return command;
            w.RemoveRange(ship, order - ship);
            w.Insert(ship, EventCutscene.ShipToken(name.Trim()));
            return string.Join(" ", w);
        }

        /// <summary>Another order for the same ship: 'rest' is what follows the order's word (its place, its target...).</summary>
        public static string WithNpcOrder(string command, string order, string rest)
        {
            if (!Npc(command, out var w, out _, out int at)) return command;
            w.RemoveRange(at, w.Count - at);
            w.Add(order);
            if (!string.IsNullOrWhiteSpace(rest)) w.Add(rest.Trim());
            return string.Join(" ", w);
        }

        /// <summary>The order names a ship: follow, escort and attack right after their word (always), fire and missile
        /// after "at" ('optional': without one the guns fire ahead, the missile takes the ship's own target).</summary>
        public static bool TakesTarget(string order, out bool optional)
        {
            optional = Is(order, "fire") || Is(order, "missile");
            return optional || Is(order, "follow") || Is(order, "escort") || Is(order, "attack");
        }

        /// <summary>Where the target's words start (after the order's word, or after "at") and how many they are ("player":
        /// one, "ship X": two); 'start' below 0: an "at" order without one.</summary>
        static bool TargetWords(List<string> w, int order, out int start, out int count)
        {
            start = -1; count = 0;
            if (!TakesTarget(w[order], out bool optional)) return false;
            start = optional ? w.FindIndex(order, x => Is(x, "at")) : order;
            if (start < 0) return true;
            start++;
            count = start >= w.Count ? 0 : Is(w[start], "player") ? 1 : Is(w[start], "ship") ? Math.Min(2, w.Count - start) : 0;
            return true;
        }

        /// <summary>The ship the order names: "player", a ship's name, "" for none.</summary>
        public static string NpcTarget(string command)
        {
            if (!Npc(command, out var w, out _, out int order) || !TargetWords(w, order, out int start, out int count) || count == 0) return "";
            return count == 1 ? "player" : w[start + 1];
        }

        public static string WithNpcTarget(string command, string target)
        {
            if (!Npc(command, out var w, out _, out int order) || !TargetWords(w, order, out int start, out int count)) return command;
            TakesTarget(w[order], out bool optional);
            target = (target ?? "").Trim();
            if (start >= 0)
            {
                w.RemoveRange(start, count);
                if (optional) w.RemoveAt(--start);   // (its "at" too)
            }
            else start = w.Count;   // (a new "at" goes last: after a missile's item, a fire's "for 3")
            if (target.Length == 0) return optional ? string.Join(" ", w) : command;
            var words = new List<string>();
            if (optional) words.Add("at");
            if (Is(target, "player")) words.Add("player"); else { words.Add("ship"); words.Add(EventCutscene.ShipToken(target)); }
            w.InsertRange(start, words);
            return string.Join(" ", w);
        }

        static bool TakesItem(string order) => Is(order, "fire") || Is(order, "missile");

        /// <summary>A fire / missile order's item (the number right after its word); below 0: the ship's own.</summary>
        public static int NpcItem(string command) =>
            Npc(command, out var w, out _, out int order) && TakesItem(w[order]) && order + 1 < w.Count && int.TryParse(w[order + 1], out int item) ? item : -1;

        public static string WithNpcItem(string command, int item)
        {
            if (!Npc(command, out var w, out _, out int order) || !TakesItem(w[order])) return command;
            if (order + 1 < w.Count && int.TryParse(w[order + 1], out _)) w.RemoveAt(order + 1);
            if (item >= 0) w.Insert(order + 1, item.ToString());
            return string.Join(" ", w);
        }

        /// <summary>A "cloak" order's on / off (on without the word).</summary>
        public static bool CloakOn(string command) =>
            !(Npc(command, out var w, out _, out int order) && order + 1 < w.Count && Is(w[order + 1], "off"));

        public static string WithCloak(string command, bool on)
        {
            if (!Npc(command, out var w, out _, out int order) || !Is(w[order], "cloak")) return command;
            if (order + 1 < w.Count && (Is(w[order + 1], "on") || Is(w[order + 1], "off"))) w.RemoveAt(order + 1);
            w.Insert(order + 1, on ? "on" : "off");
            return string.Join(" ", w);
        }

        // ---- spawn [players] <ship number> [side] ... (a "spawn" cue, or an object track's spawn words) ------------

        /// <summary>The ship number's and the side's place in a spawn's words; below 0: none (a ship by name, a wreck...).</summary>
        static void SpawnParts(List<string> w, out int ship, out int side)
        {
            ship = side = -1;
            int i = 0;
            if (i < w.Count && Is(w[i], "spawn")) i++;
            if (i < w.Count && w[i].StartsWith("@")) i++;
            if (i < w.Count && int.TryParse(w[i], out _)) ship = i;
            for (int j = i; j < w.Count && !Is(w[j], "named") && !Is(w[j], "at"); j++)
                if (Array.Exists(SideWords, s => Is(s, w[j]))) side = j;
        }

        /// <summary>The ship type a spawn makes (its number); below 0: not a number.</summary>
        public static int SpawnShip(string words)
        {
            var w = Split(words);
            SpawnParts(w, out int ship, out _);
            return ship >= 0 ? int.Parse(w[ship]) : -1;
        }

        public static string WithSpawnShip(string words, int number)
        {
            var w = Split(words);
            SpawnParts(w, out int ship, out _);
            if (ship < 0) return words;
            w[ship] = number.ToString();
            return string.Join(" ", w);
        }

        /// <summary>The side's place in Sides (0, an enemy, without the word).</summary>
        public static int SpawnSide(string words)
        {
            var w = Split(words);
            SpawnParts(w, out _, out int side);
            if (side < 0) return 0;
            int i = Array.FindIndex(Sides, s => Is(s, w[side]));
            return i >= 0 ? i : Is(w[side], "friend") ? 1 : 0;
        }

        public static string WithSpawnSide(string words, int index)
        {
            var w = Split(words);
            SpawnParts(w, out int ship, out int side);
            if (index < 0 || index >= Sides.Length || (ship < 0 && side < 0)) return words;
            if (side >= 0) w[side] = Sides[index]; else w.Insert(ship + 1, Sides[index]);
            return string.Join(" ", w);
        }
    }
}
