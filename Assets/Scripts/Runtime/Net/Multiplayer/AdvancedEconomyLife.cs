// Persistent civilian assignments. Authority and storage are shared with the economy ledger.
using System;
using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.Modding;
using GoF2Remake.World;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    public static partial class AdvancedEconomyLedger
    {
        internal const int LifeTagStart = 300000000, LifeTagEnd = 400000000, MaxLifeActors = 8192;
        internal const int PatrolRole = 1, MinerRole = 2;
        sealed class LifeActor
        {
            public string Station, Race, Ship;
            public int Role, Slot, Tag, Hull;
            public long ReplaceAt;
        }

        sealed class LifeRoster
        {
            public int NextTag = LifeTagStart;
            public readonly List<LifeActor> Actors = new List<LifeActor>();
            public readonly List<PirateCrew> Crews = new List<PirateCrew>();
        }

        static LifeRoster life = new LifeRoster();
        static bool LifeActive => Physical && ModAdvancedEconomy.PersistentNpcLife;
        internal static bool IsLifeTag(int tag) => tag >= LifeTagStart && tag < LifeTagEnd;
        internal static int LifePatrolCount(float population, int configured) =>
            Math.Clamp(Mathf.RoundToInt(Mathf.Clamp(population, 0f, 4f) * configured), 0, 16);

        static bool LifeOrbit(Database db, int orbit)
        {
            var st = db.Stations.Find(x => x.index == orbit);
            if (st == null || orbit < 0 || orbit == KaamoClub.Station || orbit == Session.VoidOrbit ||
                Shop.UsesPlayerMarketplace(orbit) ||
                OrbitLayout.IsEmptyOrbit(orbit, Session.CompletedWorld ? 20 : Session.CampaignMission) ||
                TrafficPlan.InformerOrbit(orbit)) return false;
            var sys = db.Systems.Find(x => x.index == st.system);
            return sys != null && sys.ambientPopulation > 0f && sys.raceId >= 0;
        }

        static bool OccupiedLifeOrbit(int orbit) => LocalActive ?
            NetOrbit.LocalFreightOrbit != null && NetOrbit.LocalFreightOrbit.Station == orbit :
            NetState.RunnerOf(orbit) != null;

        static bool CommissionLifeActor(Database db, LifeActor actor, int race)
        {
            if (life.NextTag >= LifeTagEnd) return false;
            int ship = actor.Role == MinerRole ? ModAdvancedEconomy.NativeFreighter(race) : NpcTables.RandomFighter(race);
            if (db.Ship(ship) == null) return false;
            actor.Tag = life.NextTag++;
            actor.Hull = 65535;
            actor.ReplaceAt = 0;
            actor.Race = ModRaces.Get(race)?.key ?? race.ToString(System.Globalization.CultureInfo.InvariantCulture);
            actor.Ship = ModContent.FreightShipKey(ship) ?? ship.ToString(System.Globalization.CultureInfo.InvariantCulture);
            dirty = true;
            return true;
        }

        static void EnsureLifeSlot(Database db, int station, int role, int slot, int race, long now)
        {
            string key = PilotStation(station);
            var actor = life.Actors.Find(a => a.Station == key && a.Role == role && a.Slot == slot);
            if (actor == null)
            {
                if (life.Actors.Count >= MaxLifeActors) return;
                actor = new LifeActor { Station = key, Role = role, Slot = slot };
                if (CommissionLifeActor(db, actor, race)) life.Actors.Add(actor);
            }
            else if (actor.Hull == 0 && actor.ReplaceAt <= now && !OccupiedLifeOrbit(station))
                CommissionLifeActor(db, actor, race);
        }

        static bool HasMiningRule(Database db, int station)
        {
            var rules = ModAdvancedEconomy.At(station);
            if (rules == null || !rules.Values.Any(r => r.Produced > 0)) return false;
            var layout = OrbitLayout.Build(db, station);
            return layout.asteroidCount > 0 && OrbitLayout.OreProbabilities(db, layout).Any(o => o.p > 0 &&
                rules.TryGetValue(o.item, out var rule) && rule.Produced > 0);
        }

        static void EnsureLifeOrbit(Database db, int station, long now)
        {
            if (!LifeOrbit(db, station)) return;
            var st = db.Stations.Find(x => x.index == station);
            var sys = db.Systems.Find(x => x.index == st.system);
            int race = NpcFactionWar.OrbitOwner(sys, station);
            if (race < 0 || (race > 10 && ModRaces.Get(race) == null) || race == Standing.Pirate) return;
            int count = LifePatrolCount(sys.ambientPopulation, ModAdvancedEconomy.LifePatrolsPerOrbit);
            for (int i = 0; i < count; i++) EnsureLifeSlot(db, station, PatrolRole, i, race, now);
            if (ModAdvancedEconomy.LifeMining && ModAdvancedEconomy.Production && HasMiningRule(db, station))
                EnsureLifeSlot(db, station, MinerRole, 0, race, now);
        }

        internal static void TickLife(Database db)
        {
            if (!LifeActive || WritesBlocked || db == null) return;
            Load();
            long now = DateTime.UtcNow.Ticks;
            foreach (var st in db.Stations) EnsureLifeOrbit(db, st.index, now);
            TickPirateCrews(db, now);
        }

        // Managed ore output is the mining assignment's delivery, not a second source of stock.
        internal static bool LifeAllowsProduction(Database db, int station, int item)
        {
            if (!LifeActive || !ModAdvancedEconomy.LifeMining || !LifeOrbit(db, station)) return true;
            var actor = life.Actors.Find(a => a.Station == PilotStation(station) && a.Role == MinerRole);
            if (actor == null || actor.Hull > 0) return true;
            var layout = OrbitLayout.Build(db, station);
            return !OrbitLayout.OreProbabilities(db, layout).Any(o => o.item == item && o.p > 0);
        }

        internal static string LifeManifest(int orbit)
        {
            if (!LifeActive || WritesBlocked) return null;
            var db = LocalActive ? Database.Shared : NetGame.Db;
            if (db == null || !LifeOrbit(db, orbit)) return "";
            Load();
            EnsureLifeOrbit(db, orbit, DateTime.UtcNow.Ticks);
            var sys = db.Systems.Find(x => x.index == db.Stations.Find(x => x.index == orbit).system);
            string key = PilotStation(orbit);
            int count = LifePatrolCount(sys.ambientPopulation, ModAdvancedEconomy.LifePatrolsPerOrbit);
            var actors = life.Actors.Where(a => a.Station == key &&
                (a.Role == PatrolRole ? a.Slot < count : ModAdvancedEconomy.LifeMining)).ToList();
            var rows = new List<string>();
            rows.Add(actors.Count(a => a.Role == PatrolRole).ToString(System.Globalization.CultureInfo.InvariantCulture));
            foreach (var actor in actors.Where(a => a.Hull > 0).OrderBy(a => a.Tag))
            {
                if (!ModRaces.TryResolve(actor.Race, null, out int race) ||
                    !ModContent.TryResolveShip(actor.Ship, out int ship) || db.Ship(ship) == null) continue;
                rows.Add($"{actor.Tag},{actor.Role},{actor.Slot},{race},{ship},{actor.Hull}");
            }
            Flush(true);
            return dirty ? null : string.Join(";", rows);
        }

        internal static void RecordLifeHull(int orbit, int tag, int race, int hull)
        {
            if (!LifeActive || !IsLifeTag(tag) || hull < 0 || hull > 65535) return;
            Load();
            var actor = life.Actors.Find(a => a.Tag == tag && a.Station == PilotStation(orbit));
            if (actor == null || actor.Hull == 0 || actor.Hull == hull ||
                !ModRaces.TryResolve(actor.Race, null, out int expectedRace) || expectedRace != race) return;
            actor.Hull = hull;
            if (hull == 0) actor.ReplaceAt = DateTime.UtcNow.AddSeconds(ModAdvancedEconomy.LifeReplacementSeconds).Ticks;
            dirty = true;
            if (hull == 0)
            {
                Flush(true);
                ModScripts.Raise("aLifeActorDestroyed", tag, orbit, actor.Role, race);
            }
        }

        static LifeRoster ReadLifeRoster(JObject root, Dictionary<string, Shipment> cargo)
        {
            var roster = new LifeRoster { NextTag = (int?)root["nextLifeTag"] ?? LifeTagStart };
            if (roster.NextTag < LifeTagStart || roster.NextTag > LifeTagEnd) throw new JsonException("Invalid A-Life sequence.");
            var tags = new HashSet<int>();
            var slots = new HashSet<(string, int, int)>();
            if (root["lifeActors"] != null && !(root["lifeActors"] is JArray)) throw new JsonException("Invalid A-Life roster.");
            var rows = root["lifeActors"] as JArray ?? new JArray();
            if (rows.Count > MaxLifeActors) throw new JsonException("Invalid A-Life roster.");
            foreach (var token in rows)
            {
                if (!(token is JObject row) || row["station"]?.Type != JTokenType.String ||
                    row["race"]?.Type != JTokenType.String || row["ship"]?.Type != JTokenType.String ||
                    row["tag"]?.Type != JTokenType.Integer || row["role"]?.Type != JTokenType.Integer ||
                    row["slot"]?.Type != JTokenType.Integer || row["hull"]?.Type != JTokenType.Integer ||
                    row["replaceAt"]?.Type != JTokenType.Integer) throw new JsonException("Invalid A-Life actor.");
                string station = (string)row["station"], race = (string)row["race"], ship = (string)row["ship"];
                int tag = (int)row["tag"], role = (int)row["role"], slot = (int)row["slot"], hull = (int)row["hull"];
                long replaceAt = (long)row["replaceAt"];
                if (string.IsNullOrEmpty(station) || station.Length > 256 || string.IsNullOrEmpty(race) || race.Length > 256 ||
                    string.IsNullOrEmpty(ship) || ship.Length > 256 || !IsLifeTag(tag) || tag >= roster.NextTag || !tags.Add(tag) ||
                    (role != PatrolRole && role != MinerRole) || slot < 0 || slot >= 16 || (role == MinerRole && slot != 0) ||
                    !slots.Add((station, role, slot)) || hull < 0 || hull > 65535 || replaceAt < 0 ||
                    replaceAt > DateTime.MaxValue.Ticks || (hull == 0) != (replaceAt > 0))
                    throw new JsonException("Invalid or duplicate A-Life actor.");
                roster.Actors.Add(new LifeActor { Station = station, Race = race, Ship = ship, Tag = tag, Role = role,
                    Slot = slot, Hull = hull, ReplaceAt = replaceAt });
            }
            ReadPirateCrews(root, roster, cargo);
            return roster;
        }

        static void WriteLifeRoster(JObject root)
        {
            root["nextLifeTag"] = life.NextTag;
            root["lifeActors"] = new JArray(life.Actors.Select(a => new JObject { ["station"] = a.Station, ["race"] = a.Race,
                ["ship"] = a.Ship, ["tag"] = a.Tag, ["role"] = a.Role, ["slot"] = a.Slot, ["hull"] = a.Hull, ["replaceAt"] = a.ReplaceAt }));
            WritePirateCrews(root);
        }
    }
}
