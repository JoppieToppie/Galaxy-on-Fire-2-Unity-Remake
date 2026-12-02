// RandomEvents.cs
// Remake (Joppie 2026-12-01, players' feedback "they really liked the large scale capital ship battle, can we add more rare
// large scale unscripted events?"; CLAUDE.md "Random events", docs/notes/random-events.md): the rare large events of the
// Random events rule (Settings.RandomEvents, which also keeps the pirate outposts and bosses). This class is the catalogue,
// where an event may happen and the ones seen (the star map's ⚔); TrafficPlan builds their ships
// (TrafficPlanRandomEvents), Traffic runs them (TrafficRandomEvents: joining, waves, the end, the pay), multiplayer's server
// pays the pilots who joined (NetState.RandomEventDoneRpc) and runs them as world events too (kind "random").
// One orbit entry in Chance rolls one, out beyond the station (like a fleet battle); nothing in it targets the player until
// the player joins it (flies within JoinM of it or shoots one of its ships).

using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace GoF2Remake.Data
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class RandomEvents
    {
        /// <summary>One orbit entry in this many holds a random event (the user's pick, 2026-12-01).</summary>
        public const int Chance = 50;
        /// <summary>SpawnSpec.eventSide: the ships to destroy, the one whose fall wins it, the ships fighting beside the
        /// player, the ships to keep alive (all lost = the event lost, the pay by how many live), ships of neither side (a
        /// fleet battle's in the brawl) and the object that starts it (the ghost freighter's wreck, hacked).</summary>
        public const int Hostile = 0, Boss = 1, Helper = 2, Protect = 3, Third = 4, Trigger = 5;
        /// <summary>The player joins within this of the event's middle (Unity metres; game units / 20).</summary>
        public const float JoinM = 2500f;
        /// <summary>A pilot this close while it runs shares the pay (multiplayer: the server pays each).</summary>
        public const float ShareM = 8000f;
        /// <summary>An event seen stays on the star map this long and comes back on the next visit (real minutes).</summary>
        public const float KnownMinutes = 25f;

        public sealed class Kind
        {
            [JsonIgnore] public int id;
            public string key, title, call, joined, won, lost;
            public bool enabled = true;
            public bool orbit = true;
            internal string template;
            internal ShipGroup[] ships;
            internal Kind Copy() => (Kind)MemberwiseClone();
            /// <summary>Needs the Capital ship enhancements rule.</summary>
            public bool capital;
            /// <summary>The systems' races it happens in (null = any).</summary>
            public int[] races;
            /// <summary>The campaign step it may happen from (the lore: what the player's story has met), and whether a
            /// Secure system may have it.</summary>
            public int fromStep;
            public bool secure;
            /// <summary>Seconds to hold out once joined (> 0: the protected ship gets away then; the hunt's thief escapes then).</summary>
            public float holdSeconds;
            /// <summary>Waves after the first (the Void rift); the Deep Science team's every WaveSeconds while it holds.</summary>
            public int waves;
            /// <summary>The pay: BasePay x this.</summary>
            public float pay = 1f;
            /// <summary>The radio's race for its call (8 pirates: the boss face).</summary>
            public int callRace;
            /// <summary>Also a multiplayer world event (kind "random": a kill-to-win event; builtin.json).</summary>
            public bool worldEvent;
            /// <summary>Its bosses run: at holdSeconds after joining the ones still flying jump away (all of them: lost).</summary>
            public bool escape;
        }

        internal sealed class ShipGroup
        {
            public int race, ship, count, side;
            public string name;
            public float spread, hull, guns;
            public bool freighter;
        }

        public const float WaveSeconds = 30f;

        static Kind K(string key, string title, string call, string joined, string won, string lost) =>
            new Kind { key = key, title = title, call = call, joined = joined, won = won, lost = lost };

        /// <summary>Stock scenarios keep their original position-based IDs for network compatibility.</summary>
        internal static readonly Kind[] BuiltIn =
        {
            Set(K("armada", "Pirate armada", "Mayday! A pirate-crewed carrier is hammering our battleship out past the station!",
                  "You joined the battle against the pirate armada.", "The pirate carrier is down. The armada is broken!",
                  "Our battleship is lost. The armada holds the orbit's edge."),
                k => { k.capital = true; k.races = new[] { 0 }; k.fromStep = 0x10; k.pay = 3f; k.callRace = 0; k.worldEvent = true; }),
            Set(K("brawl", "Three-way brawl", "Pirates are raiding the fleet battle out there: everyone is shooting everyone!",
                  "You joined the brawl. The pirates are fair game.", "The pirate raid on the fleet battle is broken.",
                  "The pirates got away with it."),
                k => { k.capital = true; k.races = new[] { 0, 1 }; k.fromStep = 0x68; k.pay = 2f; k.callRace = 0; k.worldEvent = true; }),
            Set(K("crippled", "Crippled capital ship", "This is a crippled capital ship, jump drive charging. Raiders all over us, we need cover!",
                  "You are covering the crippled capital ship. Hold until its drive is charged.", "The capital ship jumped clear. Thanks, pilot!",
                  "The capital ship is lost."),
                k => { k.capital = true; k.races = new[] { 0, 1 }; k.fromStep = 0x10; k.secure = true; k.holdSeconds = 120f; k.pay = 2.5f; k.callRace = 0; }),
            Set(K("salvage", "Battlefield salvage", "Wrecks from a convoy massacre, out beyond the station. Scavengers are already there.",
                  "The scavengers saw you coming.", "The scavengers are gone. The salvage is yours.", ""),
                k => { k.fromStep = 0x10; k.pay = 1f; k.callRace = -1; }),
            Set(K("convoy", "Convoy under siege", "Convoy to anyone: pirates have us pinned out here, we can't hold for long!",
                  "You joined the convoy's defence.", "The raiders are gone. The convoy pays for every freighter that made it.",
                  "The convoy is lost."),
                k => { k.fromStep = 0x10; k.pay = 2f; k.callRace = -1; k.worldEvent = true; }),
            Set(K("rift", "Void rift", "A Void rift is open out beyond the station and they keep coming through!",
                  "You are in the Void rift's fight. Close it.", "The rift collapsed with the last of them.", ""),
                k => { k.fromStep = 0x18; k.waves = 2; k.pay = 2.5f; k.callRace = -1; k.worldEvent = true; }),
            Set(K("specters", "Specter ambush", "Specters! They came out of nowhere, they're on our freighters!",
                  "You joined the fight against the Specters.", "The Specters are gone. The freighters are safe.",
                  "The freighters are lost to the Specters."),
                k => { k.fromStep = 0x65; k.pay = 2.5f; k.callRace = 2; k.worldEvent = true; }),
            Set(K("ghost", "Ghost freighter", "A freighter drifts out there with nobody answering. Its hold still reads full.",
                  "Something woke up when you broke in!", "The ambush is over. Whatever haunted it is dead.", ""),
                k => { k.fromStep = 0x18; k.pay = 1.5f; k.callRace = -1; }),
            Set(K("refugees", "Refugee exodus", "Refugees from Ginoya here, pirates are picking off our transports!",
                  "You are guarding the refugee transports.", "The pirates are gone. The refugees thank you.",
                  "The refugee transports are lost."),
                k => { k.races = new[] { 3 }; k.fromStep = 0x59; k.secure = true; k.pay = 2f; k.callRace = 3; k.worldEvent = true; }),
            Set(K("science", "Deep Science field team", "Deep Science survey ship here. The Void showed up while we sample, hold them off!",
                  "You are guarding the Deep Science team. Hold until the samples are in.", "Samples secured. Deep Science pays in crystals!",
                  "The survey ship is lost."),
                k => { k.races = new[] { 0 }; k.fromStep = 0x18; k.secure = true; k.holdSeconds = 150f; k.pay = 2f; k.callRace = 0; }),
            Set(K("hunt", "Vossk manhunt", "Vossk patrol: a thief has a stolen K'Suukk. Stop it before it jumps!",
                  "You joined the hunt for the stolen K'Suukk.", "The thief is down. The Vossk are grateful.",
                  "The thief jumped out with the K'Suukk."),
                k => { k.races = new[] { 1 }; k.fromStep = 0x30; k.secure = true; k.holdSeconds = 150f; k.escape = true; k.pay = 2f; k.callRace = 1; }),
            Set(K("warband", "Skavac warband", "This orbit belongs to the Skavac now. Come and take it back if you dare.",
                  "The Skavac warband is coming for you.", "The Skavac warlord is dead. The warband scatters.", ""),
                k => { k.fromStep = 0x43; k.pay = 2.5f; k.callRace = 8; k.worldEvent = true; }),
            Set(K("claim", "Claim jumpers", "Mining claim under attack! Claim jumpers are shooting up our ore haulers!",
                  "You are defending the mining claim.", "The claim jumpers are gone. The miners share their ore.",
                  "The ore haulers are lost."),
                k => { k.fromStep = 0x86; k.pay = 1.5f; k.callRace = -1; }),
            Set(K("breakout", "Prison break", "Prison transport down! Convicts got their hands on ships and they're running for it!",
                  "You joined the hunt for the escaped convicts.", "The convicts are stopped.",
                  "The convicts all got away."),
                k => { k.races = new[] { 0, 2, 3 }; k.fromStep = 0x10; k.secure = true; k.holdSeconds = 150f; k.escape = true; k.pay = 2f; k.callRace = -1; }),
        };

        static Kind Set(Kind k, System.Action<Kind> more) { more(k); return k; }

        static RandomEvents()
        {
            for (int i = 0; i < BuiltIn.Length; i++)
            {
                BuiltIn[i].id = i + 1;
                BuiltIn[i].template = BuiltIn[i].key;
            }
            All = BuiltIn;
        }

        public static Kind[] All { get; private set; }
        static Kind[] catalog = BuiltIn;

        internal static void ReplaceCatalog(IEnumerable<Kind> kinds)
        {
            catalog = kinds.OrderBy(k => k.id).ToArray();
            All = catalog.Where(k => k.enabled).ToArray();
            Clear();
        }

        public static Kind Get(int id) => System.Array.Find(All, k => k.id == id);
        internal static Kind Definition(string key) => System.Array.Find(catalog, k => k.key == key);
        public static Kind Get(string key) => System.Array.Find(All, k => k.key == key);
        public static int DebugId(int index) => index >= 0 && index < All.Length ? All[index].id : 0;

        public static string Title(Kind k) => k == null ? "" : Localization.Extra("re_" + k.key, k.title);
        public static string Text(Kind k, string part, string english) => k == null || string.IsNullOrEmpty(english) ? "" : Localization.Extra("re_" + k.key + part, english);

        /// <summary>The pay at the player's rank (a pirate boss's bounty scale, PirateReports.Bounty) x the kind's factor.</summary>
        public static int Pay(Kind k, int rank) => k == null ? 0 : (int)((4000 + 1500 * Mathf.Clamp(rank, 0, 20)) * k.pay) / 50 * 50;

        /// <summary>A random event may happen at 'station' (the rule on, rank 2+, not before campaign 0x10; the pirate events'
        /// places: not the special orbits, the storylines' stations, a pirate base's system, the Kaamo siege, Loma, the
        /// loot orbits, mods' own systems or with volatile goods aboard).</summary>
        public static bool Allowed(int station, SystemData system)
        {
            bool story = !Session.FreePlay;
            if (system == null || !Settings.RandomEvents || (story && Session.CampaignMission < 0x10) || Session.Rank < 2) return false;
            if (PirateBases.SystemHasBase(Database.Shared, system.index) || KaamoClub.SiegeAt(station)) return false;
            if (station == 100 || station == 101 || station == 108 || station == 10 || (station >= 102 && station <= 104)) return false;
            if (system.index == 15 || system.index == 25 || system.index == 27 || system.index == 32 || system.index == 33) return false;
            if (Modding.ModWorld.PirateHideout(system.index) || Modding.ModWorld.ModTrafficOnly(system.index)) return false;
            if (GalaxyMap.HasVolatileGoods) return false;
            return !PirateEventRules.InStoryline(station);
        }

        /// <summary>The kind fits the system (race, security, the story so far, the capital ship rule).</summary>
        public static bool Fits(Kind k, SystemData system, int sysRace)
        {
            if (k == null || !k.orbit || system == null) return false;
            if (k.capital && !Settings.CapitalShips) return false;
            if (k.races != null && System.Array.IndexOf(k.races, sysRace) < 0) return false;
            if (!k.secure && system.securityLevel >= 3) return false;
            int step = Session.CompletedWorld ? int.MaxValue : Session.CampaignMission;
            return step >= k.fromStep;
        }

        /// <summary>The orbit entry's roll: a known event here again, else one in Chance a random fitting kind; null = none.
        /// Its own random numbers (rng), so the traffic's draws stay the same whether it rolls or not.</summary>
        public static Kind Roll(int station, SystemData system, int sysRace)
        {
            if (!Rolls || !Allowed(station, system)) return null;
            var known = KnownAt(station);
            if (known != null && Get(known.kind) is Kind seen && Fits(seen, system, sysRace)) return seen;
            if (rng.Next(Chance) != 0) return null;
            var fit = new List<Kind>();
            foreach (var k in All) if (Fits(k, system, sysRace)) fit.Add(k);
            return fit.Count > 0 ? fit[rng.Next(fit.Count)] : null;
        }

        static readonly System.Random rng = new System.Random();
        /// <summary>Off: no orbit rolls one (the traffic tests, NpcTestBase).</summary>
        public static bool Rolls = true;

        // ---- the events seen (single player's star map) ---------------------------------------------------------------
        // shortcut: kept in memory only (not in the save), so a reload forgets them; save them if players miss that.

        public sealed class Known { public int station, system, kind; public float until; }
        static readonly List<Known> known = new List<Known>();

        static void Prune() => known.RemoveAll(k => Time.realtimeSinceStartup > k.until);

        public static void Seen(int station, int system, int kind)
        {
            Prune();
            known.RemoveAll(k => k.station == station);
            known.Add(new Known { station = station, system = system, kind = kind, until = Time.realtimeSinceStartup + KnownMinutes * 60f });
        }

        public static void Done(int station) => known.RemoveAll(k => k.station == station);

        public static Known KnownAt(int station) { Prune(); return known.Find(k => k.station == station); }

        public static Known InSystem(int system) { Prune(); return known.Find(k => k.system == system); }

        public static void Clear() => known.Clear();

        /// <summary>The star map's line for a system with a known event ("" = none).</summary>
        public static string InfoLine(int system)
        {
            var k = InSystem(system);
            return k == null ? "" : "\n<color=#ffc766>⚔ " + Title(Get(k.kind)) + "</color>";
        }
    }
}
