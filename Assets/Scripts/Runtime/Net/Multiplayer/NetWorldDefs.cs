// NetWorldDefs.cs
// Remake (docs/notes/multiplayer-progression.md "World events", "Operations", "Making your own"): what the server's world
// director (NetWorld) runs, as data. A .gof2world file is JSON with "events" and / or "operations" lists; the game's own are
// Resources/GoF2World/builtin.json, and a server reads more from its Events folders (beside its .gof2event graphs) and from
// the mods that are on (their events/ folder). A file's entry with the key of a built-in one replaces it.

using System;
using System.Collections.Generic;
using System.IO;
using GoF2Remake.Data;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    /// <summary>A world event: a battle at a station everyone may join.</summary>
    [Serializable]
    public class WorldEventDef
    {
        public string key = "", title = "", text = "";
        /// <summary>"waves" (enemies kept coming until the budget is destroyed, then the boss), "fleet" (a Terran and a Vossk
        /// capital ship with their wings: destroy the enemy's), "graph" (the event graph 'graph' with 'settings'), "heist" (hot cargo
        /// to carry to another station, NetWorldHeist) or "nemesis" (the built-in one only: NetWorldNemesis).</summary>
        public string kind = "waves";
        /// <summary>The enemy race (Standing: 0 Terran, 1 Vossk, 2 Nivelian, 3 Midorian, 8 pirates...).</summary>
        public int race = 8;
        /// <summary>The enemy hulls (ships.json indices), empty = the race's fighters.</summary>
        public List<int> ships = new List<int>();
        /// <summary>Enemies to destroy before the boss: budget + budgetPerPlayer x the most pilots there at once.</summary>
        public int budget = 30, budgetPerPlayer = 10;
        /// <summary>Enemies flying at once: alive + alivePerPlayer x pilots there, at most maxAlive.</summary>
        public int alive = 6, alivePerPlayer = 2, maxAlive = 18;
        /// <summary>The boss: an NPC ship type key (npcships.json: pirate_boss, battleship, carrier, vossk_battleship, a mod's),
        /// "" = none (the event is won once the budget is destroyed); 'bossName' its lock plate's name.</summary>
        public string boss = "", bossName = "";
        /// <summary>Friendly ships beside the players: 'allies' of 'allyRace' (-1 = none).</summary>
        public int allyRace = -1, allies = 0;
        /// <summary>The enemies' hull and gun factors.</summary>
        public float hull = 1f, guns = 1f;
        public int minutes = 20;
        /// <summary>How often it is picked for the regular skirmishes (0 = only as an operation's climax or by /world start).</summary>
        public int weight = 10;
        public string graph = "", settings = "";
        /// <summary>Kind "random" (remake, Data.RandomEvents): the random event it plays out (RandomEvents.Kind.key, one
        /// with worldEvent set: armada, brawl, convoy, rift, specters, refugees, warband), its ships tagged like a battle's;
        /// won once 'budget' of its enemies (its own and reinforcements) and its boss are down, lost when every ship to
        /// protect is gone.</summary>
        public string scenario = "";
        /// <summary>Where it always happens (-1: a station picked each time, or the one /world start names).</summary>
        public int station = -1;
        /// <summary>Rewards per pilot: credits + creditsPerPoint x points (a kill 1, the boss 10), renown likewise, tokens;
        /// x1.5 when won. Pilots who were there 2 minutes without a kill get the base.</summary>
        public int credits = 20000, creditsPerPoint = 2000, renown = 100, renownPerPoint = 20, tokens = 5;
        /// <summary>A win's server-wide renown bonus for 'bonusHours' (0.25 = +25 %).</summary>
        public float winBonus = 0.2f;
        public int bonusHours = 6;
    }

    /// <summary>A phase of an operation: a community goal.</summary>
    [Serializable]
    public class WorldPhaseDef
    {
        /// <summary>"deliver" (sell 'item' at the operation's station; -1 = a commodity picked at the start), "kills",
        /// "pirates", "ore" (tons), "missions", "profit" (thousands of credits).</summary>
        public string goal = "kills";
        public int item = -1;
        public int target = 300;
        public string title = "", text = "";
    }

    /// <summary>An operation: a long arc of community goals ending in a battle (its climax, a world event's key) at its station.</summary>
    [Serializable]
    public class WorldOperationDef
    {
        public string key = "", title = "", text = "";
        public List<WorldPhaseDef> phases = new List<WorldPhaseDef>();
        public string climax = "";
        public int weight = 10;
        /// <summary>Days each phase has before it closes anyway.</summary>
        public float phaseDays = 3f;
    }

    [Serializable]
    public class WorldDefsFile
    {
        public List<WorldEventDef> events = new List<WorldEventDef>();
        public List<WorldOperationDef> operations = new List<WorldOperationDef>();
    }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class WorldDefs
    {
        public const string Extension = "gof2world", BuiltIn = "GoF2World/builtin";

        public static readonly List<WorldEventDef> Events = new List<WorldEventDef>();
        public static readonly List<WorldOperationDef> Operations = new List<WorldOperationDef>();
        /// <summary>What the last load had to say ("file: error"), for /world reload.</summary>
        public static readonly List<string> Problems = new List<string>();

        public static WorldEventDef Event(string key) => Events.Find(e => string.Equals(e.key, key, StringComparison.OrdinalIgnoreCase));
        public static WorldOperationDef Operation(string key) => Operations.Find(o => string.Equals(o.key, key, StringComparison.OrdinalIgnoreCase));

        /// <summary>The built-ins, then the Events folders' files, then the mods'.</summary>
        public static void Load()
        {
            Events.Clear(); Operations.Clear(); Problems.Clear();
            var builtin = Resources.Load<TextAsset>(BuiltIn);
            if (builtin != null) Add(builtin.text, "builtin");
            foreach (var dir in GoF2Remake.Events.EventRunner.EventFolders())
            {
                try
                {
                    if (!Directory.Exists(dir)) continue;
                    foreach (var f in Directory.GetFiles(dir, "*." + Extension)) Add(File.ReadAllText(f), Path.GetFileName(f));
                }
                catch (Exception e) { Problems.Add($"{dir}: {e.Message}"); }
            }
            foreach (var mod in Modding.ModManager.Active)
                foreach (string f in mod.Source.FilesIn("events", "." + Extension))
                {
                    string text = mod.Source.ReadText(f);
                    if (text != null) Add(text, mod.Id + "/" + Path.GetFileName(f));
                }
        }

        /// <summary>One file's entries; a key already known is replaced. False with a problem noted when it can't be read.</summary>
        public static bool Add(string json, string from)
        {
            WorldDefsFile file;
            try { file = JsonUtility.FromJson<WorldDefsFile>(json); }
            catch (Exception e) { Problems.Add($"{from}: {e.Message}"); return false; }
            if (file == null) { Problems.Add($"{from}: empty"); return false; }
            foreach (var e in file.events ?? new List<WorldEventDef>())
            {
                string why = Check(e);
                if (why != null) { Problems.Add($"{from}: {e?.key}: {why}"); continue; }
                Events.RemoveAll(x => string.Equals(x.key, e.key, StringComparison.OrdinalIgnoreCase));
                Events.Add(e);
            }
            foreach (var o in file.operations ?? new List<WorldOperationDef>())
            {
                if (o == null || string.IsNullOrEmpty(o.key) || o.phases == null || o.phases.Count == 0) { Problems.Add($"{from}: an operation without a key or phases"); continue; }
                o.phases.RemoveAll(p => p == null);
                Operations.RemoveAll(x => string.Equals(x.key, o.key, StringComparison.OrdinalIgnoreCase));
                Operations.Add(o);
            }
            return true;
        }

        /// <summary>Why an event can't run, null when it can.</summary>
        public static string Check(WorldEventDef e)
        {
            if (e == null || string.IsNullOrEmpty(e.key)) return "no key";
            e.kind = (e.kind ?? "waves").ToLowerInvariant();
            if (e.kind != "waves" && e.kind != "fleet" && e.kind != "graph" && e.kind != "heist" && e.kind != "nemesis" && e.kind != "random")
                return $"kind \"{e.kind}\" (waves, fleet, graph, heist, nemesis or random)";
            if (e.kind == "graph" && string.IsNullOrEmpty(e.graph)) return "a graph event needs \"graph\"";
            e.scenario ??= "";
            var scenario = RandomEvents.Get(e.scenario);
            if (e.kind == "random" && (scenario == null || !scenario.worldEvent))
                return "a random event needs \"scenario\": one of " + string.Join(", ", Array.ConvertAll(Array.FindAll(RandomEvents.All, k => k.worldEvent), k => k.key));
            e.ships ??= new List<int>();
            e.minutes = Mathf.Clamp(e.minutes, 3, 180);
            e.maxAlive = Mathf.Clamp(e.maxAlive, 1, 40);
            e.alive = Mathf.Clamp(e.alive, 1, e.maxAlive);
            e.budget = Mathf.Clamp(e.budget, 0, 2000);
            e.hull = Mathf.Clamp(e.hull, 0.1f, 50f);
            e.guns = Mathf.Clamp(e.guns, 0.1f, 50f);
            e.winBonus = Mathf.Clamp(e.winBonus, 0f, 1f);
            e.title ??= e.key; e.text ??= ""; e.boss ??= ""; e.bossName ??= ""; e.graph ??= ""; e.settings ??= "";
            if (e.title.Length == 0) e.title = e.key;
            return null;
        }

        /// <summary>A pick by weight (null when none has any).</summary>
        public static T Pick<T>(List<T> list, Func<T, int> weight, System.Random rng)
        {
            int total = 0;
            foreach (var x in list) total += Math.Max(0, weight(x));
            if (total <= 0) return default;
            int r = rng.Next(total);
            foreach (var x in list) { r -= Math.Max(0, weight(x)); if (r < 0) return x; }
            return default;
        }
    }
}
