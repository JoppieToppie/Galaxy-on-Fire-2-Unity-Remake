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
        public string raceKey = "", allyRaceKey = "";
        public List<string> shipKeys = new List<string>();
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
        public string stationKey = "";
        /// <summary>Rewards per pilot: credits + creditsPerPoint x points (a kill 1, the boss 10), renown likewise, tokens;
        /// x1.5 when won. Pilots who were there 2 minutes without a kill get the base.</summary>
        public int credits = 20000, creditsPerPoint = 2000, renown = 100, renownPerPoint = 20, tokens = 5;
        /// <summary>A win's server-wide renown bonus for 'bonusHours' (0.25 = +25 %).</summary>
        public float winBonus = 0.2f;
        public int bonusHours = 6;
        public float victoryMultiplier = 1.5f, defeatMultiplier = 1f, allianceBonus = .2f;
        public int presenceSeconds = 120, creditCap = 400000, renownCap = 3000, tokenCap = 40, pointsPerToken = 3;
    }

    /// <summary>A phase of an operation: a community goal.</summary>
    [Serializable]
    public class WorldPhaseDef
    {
        /// <summary>"deliver" (sell 'item' at the operation's station; -1 = a commodity picked at the start), "kills",
        /// "pirates", "ore" (tons), "missions", "profit" (thousands of credits).</summary>
        public string goal = "kills";
        public int item = -1;
        public string itemKey = "";
        public int target = 300;
        // Zero inherits the operation's phaseDays; otherwise real-time hours.
        public float hours, rewardMultiplier = 1f;
        public string title = "", text = "";
    }

    /// <summary>An operation: a long arc of community goals ending in a battle (its climax, a world event's key) at its station.</summary>
    [Serializable]
    public class WorldOperationDef
    {
        [NonSerialized] internal WorldOperationDef previous;
        public string key = "", title = "", text = "";
        public List<WorldPhaseDef> phases = new List<WorldPhaseDef>();
        public string climax = "";
        public int weight = 10;
        /// <summary>Days each phase has before it closes anyway.</summary>
        public float phaseDays = 3f;
        public int station = -1;
        public string stationKey = "";
        public float restHours = 6f, climaxDelayMinutes = 45f;
        public int climaxIntervalMinutes = 60;
        public int rewardTiers = 5, topCount = 3, minimumContribution = 1;
        public float topMultiplier = 1.5f;
        public int creditsPerTier = 12000, creditsPerShare = 60000;
        public int renownPerTier = 80, renownPerShare = 1500, renownShareCap = 600;
        public int tokensPerTier = 2, tokensPerShare = 30, tokensShareCap = 10;
    }

    [Serializable]
    public class WorldDefsFile
    {
        public List<WorldEventDef> events = new List<WorldEventDef>();
        public List<WorldOperationDef> operations = new List<WorldOperationDef>();
        public List<string> removeEvents = new List<string>(), removeOperations = new List<string>();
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
        public static bool CanRun(WorldEventDef e)
        {
            if (e == null) return false;
            if (e.kind != "random") return true;
            var scenario = RandomEvents.Get(e.scenario);
            return NetRules.Host.Has(SessionRules.RandomEvents) && !NetRules.Host.Has(SessionRules.LargeEvents) && scenario != null && scenario.worldEvent
                && (!scenario.capital || NetRules.Host.Has(SessionRules.CapitalShips));
        }

        public static WorldOperationDef Operation(string key) => Operations.Find(o => string.Equals(o.key, key, StringComparison.OrdinalIgnoreCase));

        /// <summary>The built-ins, then the Events folders' files, then the mods'.</summary>
        public static void Load()
        {
            _ = Database.Shared;   // load and resolve the active mods' scenarios before validating world events
            Events.Clear(); Operations.Clear(); Problems.Clear();
            var builtin = Resources.Load<TextAsset>(BuiltIn);
            if (builtin != null) Add(builtin.text, "builtin");
            if (Modding.ModContent.BuiltinWorldOperationsDisabled) Operations.Clear();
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
            {
                if (mod == null || mod.IsBase) continue;
                // JSON alternative for Mod Builders that cannot yet write .gof2world.
                var config = mod.Source.ReadText("text/world_operations.json");
                if (config != null) Add(config, mod.Id + "/text/world_operations.json");
                foreach (string f in mod.Source.FilesIn("events", "." + Extension))
                {
                    string text = mod.Source.ReadText(f);
                    if (text != null) Add(text, mod.Id + "/" + Path.GetFileName(f));
                }
            }
            // Cross-file references are checked after every mod has had a chance to load.
            ResolveOperations();
        }

        internal static void ResolveOperations()
        {
            for (int i = Operations.Count - 1; i >= 0; i--)
            {
                var o = Operations[i];
                while (o != null && !string.IsNullOrEmpty(o.climax) && Event(o.climax) == null)
                {
                    Problems.Add($"{o.key}: unknown climax event {o.climax}");
                    o = o.previous;
                }
                if (o == null) Operations.RemoveAt(i);
                else { o.previous = null; Operations[i] = o; }
            }
        }

        /// <summary>One file's entries; a key already known is replaced. False with a problem noted when it can't be read.</summary>
        public static bool Add(string json, string from)
        {
            WorldDefsFile file;
            try { file = JsonUtility.FromJson<WorldDefsFile>(json); }
            catch (Exception e) { Problems.Add($"{from}: {e.Message}"); return false; }
            if (file == null) { Problems.Add($"{from}: empty"); return false; }
            foreach (string key in file.removeEvents ?? new List<string>())
                Events.RemoveAll(e => string.Equals(e.key, key, StringComparison.OrdinalIgnoreCase));
            foreach (string key in file.removeOperations ?? new List<string>())
                Operations.RemoveAll(o => string.Equals(o.key, key, StringComparison.OrdinalIgnoreCase));
            foreach (var e in file.events ?? new List<WorldEventDef>())
            {
                string why = Check(e);
                if (why != null) { Problems.Add($"{from}: {e?.key}: {why}"); continue; }
                Events.RemoveAll(x => string.Equals(x.key, e.key, StringComparison.OrdinalIgnoreCase));
                Events.Add(e);
            }
            foreach (var o in file.operations ?? new List<WorldOperationDef>())
            {
                string why = CheckOperation(o);
                if (why != null) { Problems.Add($"{from}: {o?.key}: {why}"); continue; }
                o.previous = Operation(o.key);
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
            var scenario = RandomEvents.Definition(e.scenario);
            if (e.kind == "random" && (scenario == null || !scenario.worldEvent))
                return "a random event needs \"scenario\": one of " + string.Join(", ", Array.ConvertAll(Array.FindAll(RandomEvents.All, k => k.worldEvent), k => k.key));
            e.ships ??= new List<int>();
            if (!string.IsNullOrWhiteSpace(e.stationKey) && !Modding.ModWorld.TryResolveStation(e.stationKey, out e.station))
                return "unknown station " + e.stationKey;
            if (!string.IsNullOrWhiteSpace(e.raceKey) && !Modding.ModRaces.TryResolve(e.raceKey, null, out e.race))
                return "unknown race " + e.raceKey;
            if (!string.IsNullOrWhiteSpace(e.allyRaceKey) && !Modding.ModRaces.TryResolve(e.allyRaceKey, null, out e.allyRace))
                return "unknown ally race " + e.allyRaceKey;
            foreach (var reference in e.shipKeys ?? new List<string>())
            {
                if (!Modding.ModContent.TryResolveShip(reference, out int ship)) return "unknown ship " + reference;
                if (!e.ships.Contains(ship)) e.ships.Add(ship);
            }
            e.minutes = Mathf.Clamp(e.minutes, 3, 180);
            e.maxAlive = Mathf.Clamp(e.maxAlive, 1, 40);
            e.alive = Mathf.Clamp(e.alive, 1, e.maxAlive);
            e.budget = Mathf.Clamp(e.budget, 0, 2000);
            e.budgetPerPlayer = Mathf.Clamp(e.budgetPerPlayer, 0, 2000);
            e.hull = Mathf.Clamp(e.hull, 0.1f, 50f);
            e.guns = Mathf.Clamp(e.guns, 0.1f, 50f);
            e.winBonus = Mathf.Clamp(e.winBonus, 0f, 1f);
            e.bonusHours = Mathf.Clamp(e.bonusHours, 0, 168);
            e.weight = Mathf.Clamp(e.weight, 0, 100000);
            if (!Finite(e.victoryMultiplier, 0, 10) || !Finite(e.defeatMultiplier, 0, 10) ||
                !Finite(e.allianceBonus, 0, 10) || e.presenceSeconds < 0 || e.presenceSeconds > 10800 ||
                e.creditCap < 0 || e.creditCap > 100000000 || e.renownCap < 0 || e.renownCap > 1000000 ||
                e.tokenCap < 0 || e.tokenCap > 1000000 || e.pointsPerToken < 0 ||
                !Reward(e.credits) || !Reward(e.creditsPerPoint) || !Reward(e.renown) || !Reward(e.renownPerPoint) || !Reward(e.tokens))
                return "invalid event reward settings";
            e.title ??= e.key; e.text ??= ""; e.boss ??= ""; e.bossName ??= ""; e.graph ??= ""; e.settings ??= "";
            if (e.title.Length == 0) e.title = e.key;
            return null;
        }

        static bool Finite(float x, float min, float max) => !float.IsNaN(x) && !float.IsInfinity(x) && x >= min && x <= max;
        static bool Reward(int x) => x >= 0 && x <= 10000000;

        public static string CheckOperation(WorldOperationDef o)
        {
            if (o == null || string.IsNullOrWhiteSpace(o.key) || o.phases == null || o.phases.Count == 0 || o.phases.Count > 64)
                return "an operation requires a key and 1–64 phases";
            if (!Finite(o.phaseDays, .25f, 365) || !Finite(o.restHours, 0, 8760) ||
                !Finite(o.climaxDelayMinutes, 0, 10080) || o.climaxIntervalMinutes < 0 || o.climaxIntervalMinutes > 1440 ||
                o.station < -1 || o.weight < 0 || o.weight > 100000 || o.rewardTiers < 1 || o.rewardTiers > 100 ||
                o.topCount < 0 || o.topCount > 150 || !Finite(o.topMultiplier, 0, 10) || o.minimumContribution < 1 ||
                !Reward(o.creditsPerTier) || !Reward(o.creditsPerShare) || !Reward(o.renownPerTier) ||
                !Reward(o.renownPerShare) || !Reward(o.renownShareCap) || !Reward(o.tokensPerTier) ||
                !Reward(o.tokensPerShare) || !Reward(o.tokensShareCap))
                return "invalid operation timing, selection or reward settings";
            if (!string.IsNullOrWhiteSpace(o.stationKey) && !Modding.ModWorld.TryResolveStation(o.stationKey, out o.station))
                return "unknown operation station " + o.stationKey;
            foreach (var phase in o.phases)
            {
                if (phase == null) return "null phase";
                phase.goal = (phase.goal ?? "").Trim().ToLowerInvariant();
                if (phase.goal != "deliver" && phase.goal != "kills" && phase.goal != "pirates" &&
                    phase.goal != "ore" && phase.goal != "missions" && phase.goal != "profit" && phase.goal != "fund")
                    return "unknown goal " + phase.goal;
                if (phase.target <= 0 || phase.item < -1 || !Finite(phase.hours, 0, 8760) ||
                    !Finite(phase.rewardMultiplier, 0, 10)) return "invalid phase target, item, duration or reward";
                if (!string.IsNullOrWhiteSpace(phase.itemKey))
                {
                    if (phase.goal != "deliver" || !Modding.ModContent.TryResolveItem(phase.itemKey, out int item))
                        return "unknown delivery item " + phase.itemKey;
                    phase.item = item;
                }
                if (phase.goal == "deliver" && phase.item >= 0 && NetGame.Db?.Item(phase.item) == null)
                    return "unknown delivery item " + phase.item;
            }
            o.title = string.IsNullOrEmpty(o.title) ? o.key : o.title;
            o.text ??= ""; o.climax ??= "";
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
