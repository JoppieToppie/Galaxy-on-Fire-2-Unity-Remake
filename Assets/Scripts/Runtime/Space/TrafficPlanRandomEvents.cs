// TrafficPlanRandomEvents.cs
// TrafficPlan: remake: the random events' ships (Data.RandomEvents; docs/notes/random-events.md), part of the partial
// TrafficPlan (its fields are in TrafficPlan.cs). Every ship carries its event's id and side (SpawnSpec.randomEvent /
// eventSide); the ones to fight start neutral to the player (alwaysNeutral: they fight the event's other ships, not the
// player) until Traffic's join (TrafficRandomEvents) turns them. Multiplayer's world events (NetOrbitWorld, kind "random")
// build the same ships and tag them instead.

using System.Collections.Generic;
using GoF2Remake.Data;
using UnityEngine;

namespace GoF2Remake.Flight
{
    public static partial class TrafficPlan
    {
        /// <summary>The orbit entry's random event (RandomEvents.Roll), out beyond the station; 'skip': the orbit already has
        /// something big (a fleet battle, a Most Wanted, an Informer's spy, a special orbit). True when one was added.</summary>
        static bool AddRandomEvent(List<SpawnSpec> list, Database db, int station, SystemData system, int sysRace, bool skip)
        {
            if (skip) return false;
            var kind = Settings.LargeEvents ? RandomEvents.Roll(station, system, sysRace) : null;
            if (kind == null) return false;
            AddRandomEventShips(db, list, kind.id, station, sysRace, RandomEventSpot(station), PilotsHere(station));
            return true;
        }

        /// <summary>Multiplayer: this pilot and the others in the orbit now (more enemies with more pilots), 1 alone.</summary>
        static int PilotsHere(int station)
        {
            int n = 1;
            foreach (var p in GoF2Remake.World.SpaceHooks.Peers)
                if (p != null && p.IsSpawned && !p.IsOwner && p.InSpace && p.Station == station) n++;
            return Mathf.Clamp(n, 1, 6);
        }

        /// <summary>Where an event happens: 110 000-150 000 units in front of the station, like a fleet battle, clear of it.</summary>
        public static Vector3 RandomEventSpot(int station) =>
            ClearOfStation(station, CapitalVolumes(SpawnSpec.CapitalCarrier),
                () => new Vector3(Random.Range(-40000, 40000), Random.Range(-8000, 8000), Random.Range(110000, 150000)));

        /// <summary>The event's ships at 'centre' (game units) into 'list': event 'id' (RandomEvents.All), the hostiles x
        /// (1 + 0.5 per extra pilot). Public for the debug spawner, the world events and the tests.</summary>
        public static void AddRandomEventShips(Database db, List<SpawnSpec> list, int id, int station, int sysRace, Vector3 centre, int pilots = 1)
        {
            var kind = RandomEvents.Get(id);
            if (kind == null) return;
            db ??= Database.Shared;
            int first = list.Count;
            int rank = Mathf.Min(Session.Rank, 20);
            float more = 1f + 0.5f * (Mathf.Clamp(pilots, 1, 6) - 1);
            int N(int n) => Mathf.Max(1, Mathf.RoundToInt(n * more));
            int localRace = sysRace >= 0 && sysRace <= 3 ? sysRace : 0;
            Vector3 J(float units) => new Vector3(Random.Range(-units, units), Random.Range(-units, units) * 0.5f, Random.Range(-units, units));
            var hostiles = new List<SpawnSpec>();
            SpawnSpec Fighter(int race, Vector3 at, bool strong = false) => new SpawnSpec
            {
                group = NpcGroup.Special, race = race, ship = strong ? NpcTables.StrongFighter(db, race) : NpcTables.RandomFighter(race), position = at,
            };
            void Hostiles(int n, int race, Vector3 at, float spread, int strongEvery = 3)
            {
                for (int i = 0; i < n; i++) { var s = Fighter(race, at + J(spread), i % strongEvery == strongEvery - 1); hostiles.Add(s); list.Add(s); }
            }
            SpawnSpec Freighter(int race, Vector3 at)
            {
                var (ship, r) = NpcTables.RandomFreighter(race);
                var s = new SpawnSpec { group = NpcGroup.Special, race = r, ship = ship, freighter = true, stationary = true, position = at };
                s.hitpoints = NpcTables.Hull(1, ship) * 2;   // they hold a while before the player gets there
                s.eventSide = RandomEvents.Protect;
                list.Add(s);
                return s;
            }
            void Helpers(int n, int race, Vector3 at)
            {
                for (int i = 0; i < n; i++) { var s = Fighter(race, at + J(8000f)); s.eventSide = RandomEvents.Helper; list.Add(s); }
            }
            Vector3 ahead = new Vector3(0f, 0f, 30000f);   // where the attackers come from (beyond the event, away from the station)

            if (kind.ships != null)
            {
                foreach (var group in kind.ships)
                {
                    int race = group.race < 0 ? (sysRace >= 0 ? sysRace : localRace) : group.race;
                    bool fights = group.side == RandomEvents.Hostile || group.side == RandomEvents.Boss;
                    int count = group.side == RandomEvents.Hostile ? N(group.count) : group.count;
                    for (int i = 0; i < count; i++)
                    {
                        var at = centre + J(group.spread);
                        var spec = group.freighter ? Freighter(race, at) : Fighter(race, at);
                        if (!group.freighter) list.Add(spec);
                        if (group.ship >= 0) spec.ship = group.ship;
                        spec.race = race;
                        spec.eventSide = group.side;
                        spec.name = group.name;
                        spec.hitpoints = Mathf.Max(1, Mathf.RoundToInt(NpcTables.Hull(group.freighter ? 1 : 0, spec.ship) * group.hull));
                        spec.gunFactor = group.guns;
                        if (kind.escape && group.side == RandomEvents.Boss)
                        {
                            spec.stationary = false;
                            spec.route = new Route(false);
                            spec.route.points.Add(at + new Vector3(Random.Range(-80000f, 80000f), 0f, 160000f));
                        }
                        if (fights) hostiles.Add(spec);
                    }
                }
            }

            switch (kind.template)
            {
                case "armada":
                {
                    // The system's battleship against a pirate-crewed carrier, its pirate escorts and a pirate wing.
                    var half = new Vector3(GoF2Remake.World.CapitalShips.BattleSeparationUnits / 2f, 0f, 0f);
                    int ally = AddCapitalShipAt(db, list, SpawnSpec.CapitalBattleship, centre - half, true);
                    for (int i = ally; i < list.Count; i++) list[i].eventSide = i == ally ? RandomEvents.Protect : RandomEvents.Helper;
                    int pirate = AddPirateCapitalAt(db, list, SpawnSpec.CapitalCarrier, centre + half);
                    for (int i = pirate; i < list.Count; i++) { list[i].eventSide = i == pirate ? RandomEvents.Boss : RandomEvents.Hostile; hostiles.Add(list[i]); }
                    Hostiles(N(4 + rank / 4), Standing.Pirate, centre + half * 0.5f, 15000f);
                    break;
                }
                case "brawl":
                {
                    // A fleet battle (neither side the player's business) and a pirate raid on both, led by a raid leader.
                    int battle = list.Count;
                    AddFleetBattle(db, list, station, centre);
                    for (int i = battle; i < list.Count; i++) list[i].eventSide = RandomEvents.Third;
                    var lead = Fighter(Standing.Pirate, centre + ahead, true);
                    lead.hitpoints = NpcTables.Hull(0, lead.ship) * 4; lead.gunItem = NpcTables.GunItem(Standing.Pirate); lead.gunFactor = 2f; lead.eventSide = RandomEvents.Boss;
                    lead.name = Localization.Extra("re_brawlLeader", "Raid Leader");
                    list.Add(lead); hostiles.Add(lead);
                    Hostiles(N(7 + rank / 3), Standing.Pirate, centre + ahead, 20000f);
                    break;
                }
                case "crippled":
                {
                    // A capital ship of the system's race at 40 % hull, its turrets and escorts, raiders all over it.
                    int k = localRace == 1 ? SpawnSpec.CapitalVossk : SpawnSpec.CapitalBattleship;
                    int host = AddCapitalShipAt(db, list, k, centre, true);
                    for (int i = host; i < list.Count; i++) list[i].eventSide = i == host ? RandomEvents.Protect : RandomEvents.Helper;
                    if (list[host].hitpoints > 0 && list[host].hitpoints < 9999999) list[host].hitpoints = Mathf.Max(1, (int)(list[host].hitpoints * 0.4f));
                    Hostiles(N(5 + rank / 3), Standing.Pirate, centre + ahead, 20000f);
                    break;
                }
                case "salvage":
                {
                    // Two or three hackable wrecks of a massacred convoy (their holds aboard when hacked, Traffic.OnHackWon) and
                    // the scavengers picking them over; crates are added by Traffic (TrafficRandomEvents) when it starts.
                    int wrecks = Random.Range(2, 4);
                    for (int i = 0; i < wrecks; i++)
                    {
                        var w = HackableWreck(-1, centre + J(15000f));
                        w.derelict = true;
                        w.eventSide = RandomEvents.Third;
                        list.Add(w);
                    }
                    Hostiles(N(3 + rank / 4), Standing.Pirate, centre, 15000f);
                    break;
                }
                case "convoy":
                {
                    int n = Random.Range(3, 5);
                    for (int i = 0; i < n; i++) Freighter(localRace, centre + new Vector3((i - n / 2f) * 12000f, Random.Range(-3000, 3000), Random.Range(-4000, 4000)));
                    Helpers(3, localRace, centre);
                    Hostiles(N(5 + rank / 3), Standing.Pirate, centre + ahead, 15000f);
                    break;
                }
                case "rift":
                {
                    // The first wave; Traffic sends kind.waves more from the same point as each falls.
                    Hostiles(N(4 + rank / 5), Standing.Void, centre, 10000f, 4);
                    break;
                }
                case "specters":
                {
                    int n = Random.Range(2, 4);
                    for (int i = 0; i < n; i++) Freighter(2, centre + new Vector3((i - n / 2f) * 12000f, 0f, Random.Range(-4000, 4000)));
                    for (int i = 0; i < N(3 + rank / 6); i++)
                    {
                        var s = new SpawnSpec { group = NpcGroup.Special, race = Standing.Specter, ship = 44, position = centre + J(15000f) };
                        hostiles.Add(s); list.Add(s);
                    }
                    break;
                }
                case "ghost":
                {
                    // The wreck alone: hacking it (Traffic.OnHackWon gives its hold) wakes the ambush (TrafficRandomEvents).
                    var w = HackableWreck(-1, centre);
                    w.derelict = true;
                    w.eventSide = RandomEvents.Trigger;
                    list.Add(w);
                    break;
                }
                case "refugees":
                {
                    int n = Random.Range(3, 5);
                    for (int i = 0; i < n; i++) Freighter(3, centre + new Vector3((i - n / 2f) * 12000f, Random.Range(-3000, 3000), 0f));
                    Helpers(2, 3, centre);
                    Hostiles(N(4 + rank / 3), Standing.Pirate, centre + ahead, 15000f);
                    break;
                }
                case "science":
                {
                    // Deep Science's survey ship (a Terran freighter, named), two Terran escorts; the Void keep coming while it
                    // holds (TrafficRandomEvents, every RandomEvents.WaveSeconds).
                    var ship = Freighter(0, centre);
                    ship.race = 0; ship.ship = 15;
                    ship.name = Localization.Extra("re_scienceShip", "Deep Science Survey");
                    ship.hitpoints = NpcTables.Hull(1, ship.ship) * 3;
                    Helpers(2, 0, centre);
                    Hostiles(N(3 + rank / 6), Standing.Void, centre + ahead, 10000f, 4);
                    break;
                }
                case "hunt":
                {
                    // The thief in a stolen K'Suukk (ship 41) running for a point far out, a Vossk patrol on its tail.
                    var thief = new SpawnSpec
                    {
                        group = NpcGroup.Special, race = Standing.Pirate, ship = 41, position = centre, speed = 3.2f,
                        hitpoints = NpcTables.Hull(0, 41) * 3, eventSide = RandomEvents.Boss,
                        name = Localization.Extra("re_huntThief", "K'Suukk Thief"),
                        route = new Route(false),
                    };
                    thief.route.points.Add(centre + new Vector3(Random.Range(-60000, 60000), Random.Range(-10000, 10000), 160000f));
                    list.Add(thief); hostiles.Add(thief);
                    for (int i = 0; i < 4; i++)
                    {
                        var v = Fighter(1, centre - ahead + J(6000f));
                        v.eventSide = RandomEvents.Helper;
                        list.Add(v);
                    }
                    Hostiles(N(2 + rank / 8), Standing.Pirate, centre + J(4000f), 6000f);
                    break;
                }
                case "claim":
                {
                    // Ore haulers at their claim, two of the system's fighters, the claim jumpers; the ore is Traffic's prize.
                    for (int i = 0; i < 2; i++) Freighter(localRace, centre + new Vector3((i - 0.5f) * 14000f, 0f, Random.Range(-4000, 4000)));
                    Helpers(2, localRace, centre);
                    Hostiles(N(4 + rank / 3), Standing.Pirate, centre + ahead, 15000f);
                    break;
                }
                case "breakout":
                {
                    // Two or three convicts in pirate boss hulls, each running its own way, the police after them.
                    int n = Random.Range(2, 4);
                    for (int i = 0; i < n; i++)
                    {
                        var c = new SpawnSpec
                        {
                            group = NpcGroup.Special, race = Standing.Pirate, ship = Modding.ModTraffic.PickBoss(BossShips[Random.Range(0, BossShips.Length)]),
                            position = centre + J(5000f), speed = 3.2f, eventSide = RandomEvents.Boss, route = new Route(false),
                            name = Localization.Extra("re_breakoutConvict", "Escaped Convict"),
                        };
                        c.hitpoints = NpcTables.Hull(0, c.ship) * 2;
                        float a = (i + Random.value * 0.5f) * Mathf.PI * 2f / n;
                        c.route.points.Add(centre + new Vector3(Mathf.Cos(a) * 150000f, Random.Range(-15000, 15000), Mathf.Sin(a) * 150000f));
                        list.Add(c); hostiles.Add(c);
                    }
                    Helpers(4, localRace, centre - ahead);
                    break;
                }
                case "warband":
                {
                    var boss = Fighter(Standing.Pirate, centre, true);
                    boss.hitpoints = NpcTables.Hull(0, boss.ship) * 5; boss.gunItem = NpcTables.GunItem(Standing.Pirate); boss.gunFactor = 2.5f; boss.speed = 3.5f; boss.eventSide = RandomEvents.Boss;
                    boss.secondaryItem = GoF2Remake.World.NpcShip.NpcMissileItem(db, rank, 0.99f); boss.secondaryFactor = 2f;
                    boss.name = Localization.Extra("re_warbandBoss", "Skavac Warlord");
                    boss.extraLoot = new List<ItemStack>(); boss.lootItem = BossLoot[Random.Range(0, BossLoot.Length)]; boss.lootAmount = Random.Range(3, 7);
                    foreach (var g in OutpostGear(db, 4, rank)) boss.extraLoot.Add(new ItemStack(g, 1));
                    list.Add(boss); hostiles.Add(boss);
                    Hostiles(N(5 + rank / 3), Standing.Pirate, centre, 12000f, 2);
                    break;
                }
            }
            foreach (var s in hostiles)
            {
                if (s.eventSide != RandomEvents.Boss) s.eventSide = RandomEvents.Hostile;
                s.alwaysNeutral = true;   // until the player joins (TrafficRandomEvents)
                s.alwaysEnemy = false;
            }
            for (int i = first; i < list.Count; i++) list[i].randomEvent = id;
        }

        /// <summary>A capital ship of 'kind' at 'host' crewed by pirates (Data.Recapture's hijacked ship, wherever): its turrets,
        /// escorts and hull all pirates, hostile whatever the standing; returns the host's index.</summary>
        public static int AddPirateCapitalAt(Database db, List<SpawnSpec> list, int kind, Vector3 host)
        {
            int first = AddCapitalShipAt(db, list, kind, host, true);
            var h = list[first];
            for (int i = first; i < list.Count; i++)
            {
                var s = list[i];
                s.race = Standing.Pirate;
                s.alwaysEnemy = true;
                if (s.group != NpcGroup.Escort || s.capitalHost != h) continue;
                s.ship = NpcTables.StrongFighter(db, Standing.Pirate);   // CapitalShips.Enhance's escort, of the pirates' fighters
                s.hitpoints = (int)(NpcTables.Hull(0, s.ship) * 1.5f);
                s.gunItem = NpcTables.GunItem(Standing.Pirate);
            }
            return first;
        }
    }
}
