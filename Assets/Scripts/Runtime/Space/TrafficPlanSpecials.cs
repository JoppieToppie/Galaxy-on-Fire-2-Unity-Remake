// TrafficPlanSpecials.cs
// TrafficPlan: the Most Wanted criminal, step 59's convoy, capital ships, fleet battles, pirate bases (part of the partial TrafficPlan; its fields are in TrafficPlan.cs).

using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.Modding;
using UnityEngine;

namespace GoF2Remake.Flight
{
    public static partial class TrafficPlan
    {
        // ---- the Most Wanted criminal (Level::createMission 0xbda70, wingmen_wanted.md 2.6) ---------------------------
        /// <summary>[0] the criminal at the police's point (its race, pirates for races 4+), hull 15 * min(rank, 20) +
        /// its hitpoints + 4 * 45 (x2 Extreme), speed 4.5, its weapon x4, its loot and name; then its escort of the same race
        /// at half that hull. Remake option "Reworked Most Wanted" (Data.WantedHunt): by its threat tier a tougher hull, a
        /// shield, a cap on any one hit, a stronger gun, more escorts and a richer crate.</summary>
        static void AddWanted(Database db, List<SpawnSpec> list, WantedData w, Vector3 wpLocal)
        {
            int race = w.race < 4 || (w.IsMod && Modding.ModRaces.Is(w.race)) ? w.race : Standing.Pirate;   // (a mod's own race)
            int h = 15 * Mathf.Min(NpcTables.NpcRank, 20) + w.hitpoints + 4 * 45;   // (remake option: the system's level)
            int hull = (int)(h * Session.DifficultyFactor), escortHull = hull / 2;
            bool rework = WantedHunt.On;
            int tier = rework ? WantedHunt.Tier(db, w) : 0;
            var spec = new SpawnSpec
            {
                group = NpcGroup.Local, race = race, ship = w.ship, position = wpLocal + Jitter(), hitpoints = hull, name = w.name,
                lootItem = w.loot, lootAmount = w.lootAmount, wantedIndex = w.index, speed = 4.5f, gunItem = w.weapon, gunFactor = 4f,
                // Level::assignGuns: the wanted's flying ships 45-48 add a rocket gun (item 31 G'liissk, 4 x damage).
                secondaryItem = w.IsMod ? w.secondary : w.ship >= 45 && w.ship <= 48 ? 31 : -1, secondaryFactor = 4f,   // (a mod's: its "secondary")
                turretItems = w.turrets != null ? new List<int>(w.turrets) : null,   // (a mod's "turrets", else its ship type's)
                skin = w.skin,   // (a mod's "skin": its gang's paint)
            };
            int escorts = w.numWingmen;
            if (rework)
            {
                spec.hitpoints = Mathf.Max(1, (int)(hull * WantedHunt.Hull(tier)));
                spec.shield = GoF2Remake.World.NpcShip.NpcShield(spec.hitpoints);
                spec.shieldRechargeMs = GoF2Remake.World.NpcShip.NpcShieldRechargeMs;
                spec.hitCap = WantedHunt.HitCap(tier);
                spec.gunFactor = spec.secondaryFactor = WantedHunt.GunFactor(tier);
                if (tier >= 3 && spec.secondaryItem < 0) spec.secondaryItem = 31;
                escortHull = (int)(escortHull * (1f + 0.25f * (tier - 1)));
                escorts += WantedHunt.ExtraEscorts(tier);
                // the pirate bosses' crate rules: a stash from tier 3, munitions from tier 4
                var extra = new List<ItemStack>();
                if (tier >= 4) extra.Add(Munitions(tier, NpcTables.NpcRank));
                AddStash(db, extra, BossStashRolls[tier - 1], w.loot);
                if (extra.Count > 0) spec.extraLoot = extra;
            }
            list.Add(spec);
            for (int i = 0; i < escorts; i++)   // (a mod's "escorts": its ships in turn)
                list.Add(new SpawnSpec { group = NpcGroup.Escort, race = race, position = wpLocal + Jitter(),
                                         ship = w.escorts != null ? w.escorts[i % w.escorts.Length]
                                              : rework && tier >= 4 ? NpcTables.StrongFighter(db, race) : NpcTables.RandomFighter(race),
                                         hitpoints = escortHull, wantedEscortOf = w.index });
        }
        /// <summary>[0] the freighter "Arms delivery" (1664) parked at C = (+-(80000..109999), -6000..-3001, 120000..169999),
        /// its crate one of items 0 / 1 / 2 / 36 / 22 / 23; [1-5] escorts looping on C; [6-7] battlestation turrets (1000 HP,
        /// scale 0.3); then the local fighters at the usual point in front of the station. The player's route is C
        /// (Traffic.ConvoyRoute).</summary>
        static void AddConvoy(List<SpawnSpec> list, int race, int local)
        {
            var wpLocal = new Vector3(Random.Range(0, 20000) - 10000, Random.Range(0, 20000) - 10000, Random.Range(0, 30000) + 20000);
            float sign = Random.Range(0, 2) == 0 ? 1f : -1f;
            var c = new Vector3(sign * (Random.Range(0, 30000) + 80000), Random.Range(0, 3000) - 6000, Random.Range(0, 50000) + 120000);
            int[] loot = { 0, 1, 2, 0x24, 0x16, 0x17 };
            var freighter = new SpawnSpec
            {
                group = NpcGroup.Special, race = race, ship = race == 1 ? 13 : 15, freighter = true, stationary = true, position = c,
                nameText = 1664, lootItem = loot[Random.Range(0, loot.Length)], lootAmount = 1, convoyRole = SpawnSpec.ConvoyFreighter,
            };
            list.Add(freighter);
            var loop = new Route(true);
            loop.points.Add(c);
            for (int i = 0; i < 5; i++)
                list.Add(new SpawnSpec { group = NpcGroup.Escort, race = race, ship = NpcTables.RandomFighter(race), position = c + Jitter(),
                                         route = loop, convoyRole = SpawnSpec.ConvoyEscort });
            foreach (var t in ConvoyTurrets[race])
                list.Add(new SpawnSpec
                {
                    group = NpcGroup.Turret, race = race, ship = -1, position = c + t.pos, rotation = t.rot, scale = 0.3f, hitpoints = 1000,
                    turretAssembly = "v_station_battlestation_turret", noLoot = true, nameText = 1666, stationary = true,
                    convoyRole = SpawnSpec.ConvoyTurret, placedOn = freighter,   // OrbitScale: on the freighter's hull wherever it lands
                });
            for (int i = 0; i < local; i++)
                list.Add(new SpawnSpec { group = NpcGroup.Local, race = race, ship = NpcTables.RandomFighter(race), position = wpLocal + Jitter() });
        }
        static void AddCapitalShip(Database db, List<SpawnSpec> list, bool terran, bool carrier, int station)
        {
            int kind = !terran ? SpawnSpec.CapitalVossk : carrier ? SpawnSpec.CapitalCarrier : SpawnSpec.CapitalBattleship;
            // Remake option: escorts, stronger turrets, the killable carrier / Vossk battleship (World.CapitalShips).
            AddCapitalShipAt(db, list, kind, CapitalSpot(station, kind), Settings.CapitalShips);
        }
        /// <summary>Where a capital ship of 'kind' parks in front of 'station' (game units), clear of it.</summary>
        static Vector3 CapitalSpot(int station, int kind)
        {
            // The original's boxes in createMission: the battleship's, and the Vossk battleship's. The carrier is first placed
            // around (+-40000, +-20000, 100000..180000) by setPosition(Vector&), then moved by the battleship's setPosition(x, y, z)
            // (vtable 0x48, which setPosition(Vector&) forwards to), so it ends in the battleship's box.
            System.Func<Vector3> roll = kind != SpawnSpec.CapitalVossk
                ? () => new Vector3(Random.Range(0, 80000) - 40000, Random.Range(0, 10000) - 5000, Random.Range(0, 80000) + 40000)
                : () => new Vector3(Random.Range(0, 80000) - 40000, Random.Range(0, 40000) - 20000, Random.Range(0, 80000) + 60000);
            return ClearOfStation(station, SpawnVolumes(kind), roll);
        }
        /// <summary>Remake (Data.Recapture): the freelance Recapture's hijacked capital ship of 'kind' in front of 'station', its
        /// enhancements on (turrets, escorts, killable hull): the hull, its turrets and escorts all pirates (one race, so none
        /// fires at another) and hostile whatever the standing, the escorts pirate fighters. Returns the host's index.</summary>
        public static int AddHijackedCapitalShip(Database db, List<SpawnSpec> list, int kind, int station) =>
            AddPirateCapitalAt(db, list, kind, CapitalSpot(station, kind));   // (TrafficPlanRandomEvents)
        /// <summary>Remake mods: a mod's capital ship (Modding.ModCapitalShips) parked in the Terran battleship's box, clear of
        /// the station.</summary>
        static void AddModCapital(List<SpawnSpec> list, int ship, int race, int station)
        {
            var at = ClearOfStation(station, CollisionVolume.ForFreighter(ship, race),
                () => new Vector3(Random.Range(0, 80000) - 40000, Random.Range(0, 10000) - 5000, Random.Range(0, 80000) + 80000));
            list.Add(Modding.ModCapitalShips.Spawn(ship, race, at));
        }
        static List<CollisionVolume> SpawnVolumes(int kind)
        {
            var type = ModNpcShips.Changed(NpcKeyOf(kind));
            if (type == null) return CapitalVolumes(kind);
            int race = kind == SpawnSpec.CapitalVossk ? 1 : 0;
            int ship = type.ship;
            if (ship >= 0 && ship != 13 && ship != 14 && ship != 15 && !CustomShips.IsCustom(ship)) ship = race == 1 ? 13 : 15;
            var volumes = ship < 0 ? CapitalVolumes(kind) : CollisionVolume.ForFreighter(ship, race);
            return CollisionVolume.Scaled(volumes, type.scale);
        }
        static List<CollisionVolume> CapitalVolumes(int kind) => kind == SpawnSpec.CapitalBattleship ? CollisionVolume.ForFreighter(14, 0)
            : CollisionVolume.ForStaticObject(kind == SpawnSpec.CapitalCarrier ? 2005 : 2006);
        /// <summary>A capital ship of 'kind' (SpawnSpec.Capital*) at 'host' (game units) with its turrets, enhanced (escorts,
        /// killable: World.CapitalShips) or as the original's; returns the host's index in the list. Remake mods: a mod's
        /// change to it (npcships.json "override": "battleship" / "carrier" / "vossk_battleship", ApplyNpcType): its hull
        /// ("ship": a mod hull in its place, its turrets then its own), hardpoints, escorts, loot, dock, launches.</summary>
        public static int AddCapitalShipAt(Database db, List<SpawnSpec> list, int kind, Vector3 host, bool enhanced)
        {
            var type = ModNpcShips.Changed(NpcKeyOf(kind));
            int first = list.Count;
            if (type != null && type.ship >= 0)
            {
                var s = NpcHost(db, type, kind == SpawnSpec.CapitalVossk ? 1 : 0, host);
                s.capital = kind;
                list.Add(s);
            }
            else AddCapitalHull(list, kind, host, type?.hardpoints == null);
            if (enhanced) GoF2Remake.World.CapitalShips.Enhance(db, list, first);
            if (type != null)
            {
                ApplyNpcType(db, list, first, type, false);
                // A hull of the mod's own has none of the game hull's pads: only its own (docking.pads).
                if (type.ship >= 0 && list[first].spacePoints >= 0 && list[first].spacePoints < SpacePoints.NpcPadBase)
                { list[first].dockingType = 0; list[first].spacePoints = -1; }
            }
            return first;
        }
        // A territorial battleship is one roster slot. Its attached turrets are not extra fleet members.
        public static List<SpawnSpec> WarBattleship(Database db, int race, int choice, Vector3 position, int tag)
        {
            var specs = new List<SpawnSpec>();
            if (choice == 1 || choice == 2)
                AddCapitalShipAt(db, specs, choice == 1 ? SpawnSpec.CapitalBattleship : SpawnSpec.CapitalVossk, position, false);
            else
            {
                var spec = ModCapitalShips.Spawn(choice - 3, race, position);
                spec.capital = SpawnSpec.CapitalMod;
                specs.Add(spec);
            }
            var host = specs[0];
            host.race = race; host.eventTag = tag; host.group = NpcGroup.Special;
            host.stationary = true; host.capitalEnhanced = true; host.noLoot = true;
            host.dockingType = 0; host.spacePoints = -1; host.alwaysEnemy = false; host.alwaysFriend = false;
            if (host.hitpoints <= 0 || host.hitpoints >= 9999999) host.hitpoints = NpcTables.Hull(1, 14) * 5;
            for (int i = specs.Count - 1; i > 0; i--)
            {
                var part = specs[i];
                if (part.group != NpcGroup.Turret) { specs.RemoveAt(i); continue; }
                part.race = race; part.capitalEnhanced = true; part.noLoot = true;
                part.eventTag = NpcFactionWar.AuxiliaryTag(tag);
                part.hitpoints = Mathf.Max(1, (int)((500 + 50 * Mathf.Min(Session.Rank, 20)) * Session.DifficultyFactor));
            }
            return specs;
        }

        /// <summary>The game's capital ship hull of 'kind' at 'host' and (with 'turrets') its turrets, as the original builds them.</summary>
        static void AddCapitalHull(List<SpawnSpec> list, int kind, Vector3 host, bool turrets)
        {
            int first = list.Count;
            if (kind == SpawnSpec.CapitalBattleship)
            {
                list.Add(new SpawnSpec { group = NpcGroup.Special, race = 0, ship = 14, freighter = true, stationary = true, position = host,
                                         capital = SpawnSpec.CapitalBattleship });
                if (turrets) foreach (var t in BattleshipTurrets) list.Add(Turret(0, host + t.pos, t.rot));
            }
            else if (kind == SpawnSpec.CapitalCarrier)
            {
                list.Add(new SpawnSpec { group = NpcGroup.Special, race = 0, ship = -1, position = host, fixedObject = "sn_carrier_terran_1",
                                         collisionId = 2005, hitRadius = 0f, hitpoints = 9999999, noLoot = true, stationary = true,
                                         capital = SpawnSpec.CapitalCarrier });
                if (turrets) foreach (var t in CarrierTurrets) list.Add(Turret(0, host + t.pos, t.rot));
            }
            else
            {
                list.Add(new SpawnSpec { group = NpcGroup.Special, race = 1, ship = -1, position = host, fixedObject = "sn_battleship_vossk",
                                         collisionId = 2006, hitRadius = 0f, hitpoints = 9999999, noLoot = true, stationary = true, nameText = 1667,
                                         capital = SpawnSpec.CapitalVossk });
                if (turrets) foreach (var t in VosskTurrets) list.Add(Turret(1, host + t, Vector3.zero));
            }
            for (int i = first + 1; i < list.Count; i++) { list[i].capitalPart = true; list[i].capitalHost = list[first]; }
        }
        static bool FleetBattleHere(Database db, int station, SystemData system, int sysRace, bool baseSystem, bool story)
        {
            if (!Settings.CapitalShips || (sysRace != 0 && sysRace != 1) || Session.CampaignMission <= 0x67) return false;
            if (system.securityLevel >= SecureSystem) return false;
            if (Session.FreePlay && !Session.CompletedWorld) return false;
            if (baseSystem || KaamoClub.SiegeAt(station) || (story && InStoryline(station))) return false;
            if (station == 100 || station == 101 || station == 108 || station == 10 || (station >= 102 && station <= 104)) return false;
            if (system.index == 25 || system.index == 27 || system.index == 32 || system.index == 33 || Modding.ModWorld.PirateHideout(system.index)) return false;
            // Single player with the Conflict zones rule: the known conflict zones (ConflictZones) in place of the roll; without
            // it, and in a session, the 3 %.
            if (ConflictZones.Enabled) { ConflictZones.Tick(db); return ConflictZones.At(system.index) != null; }
            return Random.Range(0, 100) < GoF2Remake.World.CapitalShips.FleetBattleChance;
        }
        /// <summary>A fleet battle (World.CapitalShips): a Terran carrier or battleship and the Vossk battleship side by side,
        /// both facing game +Z, BattleSeparationUnits apart across 'centre' (rolled 110 000-150 000 units in front of the
        /// station, clear of it), each with its turrets and escorts and a wing that loops round the enemy capital ship.</summary>
        public static void AddFleetBattle(Database db, List<SpawnSpec> list, int station, Vector3? centre = null)
        {
            int terranKind = Random.value < 0.5f ? SpawnSpec.CapitalCarrier : SpawnSpec.CapitalBattleship;
            float side = Random.value < 0.5f ? -1f : 1f;
            var half = new Vector3(GoF2Remake.World.CapitalShips.BattleSeparationUnits / 2f, 0f, 0f) * side;
            Vector3 c = centre ?? Vector3.zero;
            if (centre == null)
            {
                var hull = CollisionVolume.ForStation(GoF2Remake.World.OrbitBuilder.StationLook(station), false);
                var first = SpawnVolumes(terranKind);
                var second = SpawnVolumes(SpawnSpec.CapitalVossk);
                float fallback = 200000f;
                for (int tries = 0; ; tries++)
                {
                    if (tries < 40)
                        c = new Vector3(Random.Range(0, 60000) - 30000, Random.Range(0, 16000) - 8000, Random.Range(0, 40000) + 110000);
                    else
                    {
                        if (float.IsInfinity(fallback)) return;
                        c = Vector3.forward * fallback;
                        fallback *= 2f;
                    }
                    if (!Touches(hull, first, c - half) && !Touches(hull, second, c + half)
                        && !AtMenuCamera(first, c - half) && !AtMenuCamera(second, c + half)) break;
                }
            }
            var terran = list[AddCapitalShipAt(db, list, terranKind, c - half, true)];
            var vossk = list[AddCapitalShipAt(db, list, SpawnSpec.CapitalVossk, c + half, true)];
            vossk.placedOn = terran;   // OrbitScale: the two keep their separation wherever the scaled orbit puts them
            terran.fleetBattle = vossk.fleetBattle = true;
            terran.battleFoe = vossk;
            vossk.battleFoe = terran;
            AddBattleWing(list, terran, vossk);
            AddBattleWing(list, vossk, terran);
        }
        /// <summary>4 + rank / 5 fighters of the capital ship's race beside it, looping round the enemy capital ship (they meet
        /// the enemy fleet there).</summary>
        static void AddBattleWing(List<SpawnSpec> list, SpawnSpec own, SpawnSpec foe)
        {
            var loop = new Route(true);
            loop.points.Add(foe.position + new Vector3(0, 8000, -45000));
            loop.points.Add(foe.position + new Vector3(30000, 4000, 0));
            loop.points.Add(foe.position + new Vector3(0, 8000, 45000));
            loop.points.Add(foe.position + new Vector3(-30000, 4000, 0));
            int n = 4 + Mathf.Min(Session.Rank, 20) / 5;
            for (int i = 0; i < n; i++)
                list.Add(new SpawnSpec
                {
                    group = NpcGroup.Escort, race = own.race, ship = NpcTables.RandomFighter(own.race), route = loop,
                    position = own.position + new Vector3(Random.Range(-15000, 15000), Random.Range(-6000, 6000), Random.Range(-20000, 20000)),
                    capitalPart = true, capitalHost = own, capitalEnhanced = true, routeAround = foe,
                });
        }
        /// <summary>Remake (#45): the capital ship's box starts 2 km in front of the station, inside the bigger stations (Valadon's
        /// 3 km hull had the battleship through it; the original rolls it anywhere in the box): the point is rolled again
        /// while the ship's volumes (game units relative to it) would touch the station's, at most 40 times.</summary>
        static Vector3 ClearOfStation(int station, List<CollisionVolume> ship, System.Func<Vector3> roll)
        {
            var hull = CollisionVolume.ForStation(GoF2Remake.World.OrbitBuilder.StationLook(station), false);
            Vector3 p = roll();
            for (int i = 0; i < 40 && (Touches(hull, ship, p) || AtMenuCamera(ship, p)); i++) p = roll();
            // Required encounters still need a ship. Leave the random box if every roll overlapped.
            for (float z = 200000f; Touches(hull, ship, p) || AtMenuCamera(ship, p); z *= 2f)
            {
                if (float.IsInfinity(z)) throw new System.InvalidOperationException("No finite clear spawn position");
                p = Vector3.forward * z;
            }
            return p;
        }
        /// <summary>The ship's volumes at 'gamePos' reach within MenuCameraMargin of the menu camera.</summary>
        static bool AtMenuCamera(List<CollisionVolume> ship, Vector3 gamePos)
        {
            if (MenuCamera == null) return false;
            var cam = MenuCamera.Value;
            // The ship from the camera, Unity metres; both where the scaled orbit has them (OrbitScale: the camera's spot is
            // in the original's coordinates, MenuCamera.Place maps it).
            var offset = GoF2Remake.World.OrbitScale.Active
                ? GoF2Remake.World.OrbitScale.ToUnity(gamePos) - GoF2Remake.World.OrbitScale.ToUnity(cam)
                : new Vector3(gamePos.x - cam.x, gamePos.y - cam.y, -(gamePos.z - cam.z)) * 0.05f;
            foreach (var b in ship)
            {
                var bh = (b.sphere ? Vector3.one * b.radius : b.half) + Vector3.one * MenuCameraMargin;
                var d = b.centre + offset;
                if (Mathf.Abs(d.x) < bh.x && Mathf.Abs(d.y) < bh.y && Mathf.Abs(d.z) < bh.z) return true;
            }
            return false;
        }
        static bool Touches(List<CollisionVolume> station, List<CollisionVolume> ship, Vector3 gamePos)
        {
            var offset = new Vector3(gamePos.x, gamePos.y, -gamePos.z) * 0.05f;   // Unity metres, the station at the origin
            const float Margin = 150f;
            foreach (var a in station)
            {
                var ah = a.sphere ? Vector3.one * a.radius : a.half;
                foreach (var b in ship)
                {
                    var bh = (b.sphere ? Vector3.one * b.radius : b.half) + Vector3.one * Margin;
                    var d = b.centre + offset - a.centre;
                    if (Mathf.Abs(d.x) < ah.x + bh.x && Mathf.Abs(d.y) < ah.y + bh.y && Mathf.Abs(d.z) < ah.z + bh.z) return true;
                }
            }
            return false;
        }
        /// <summary>Level::createStaticObject 0x1a74 / 0x1a76: 1000 HP, scale 6, name 1666 "Turret", no loot.</summary>
        static SpawnSpec Turret(int race, Vector3 pos, Vector3 rot) => new SpawnSpec
        {
            group = NpcGroup.Turret, race = race, ship = -1, position = pos, rotation = rot, scale = 6f, hitpoints = 1000,
            turretAssembly = race == 1 ? "turret_003_static" : "turret_002_static", noLoot = true, nameText = 1666, stationary = true,
        };
        // ---- pirate bases (npc_combat_specials.md 3) --------------------------------------------------------
        static void AddPirateBase(List<SpawnSpec> list, int station, bool hardcore)
        {
            int i = PirateBases.IndexOf(station);
            var table = PirateBases.OutpostPositions[i];
            var assets = CombatAssets.Load();
            var loot = PirateBases.Loot[i];
            var outpost = new SpawnSpec
            {
                group = NpcGroup.Outpost, race = Standing.Pirate, ship = -1, position = table + Jitter() / 2f,   // +-10000
                fixedObject = "station_pirates", collisionId = 1002, hitRadius = 7500f, hitpoints = KaamoClub.OutpostHull(),
                wreckPrefab = assets != null ? assets.outpostWreck : null, explosionScale = 8f, stationary = true, asleep = true,
                nameText = 441, lootItem = loot.item, lootAmount = loot.amount, alwaysEnemy = true,
            };
            list.Add(outpost);
            int guards = (int)((Session.Difficulty - 0.5f) * 5f + 5f);   // 2 / 5 / 7 / 10
            for (int g = 0; g < guards; g++)
            {
                float S() => Random.value < 0.5f ? -1f : 1f;
                list.Add(new SpawnSpec
                {
                    group = NpcGroup.Guard, race = Standing.Pirate, ship = NpcTables.RandomFighter(Standing.Pirate), asleep = true, guard = true,
                    placedOn = outpost,   // OrbitScale: parked round the grown outpost, out of its hull
                    position = GuardPosition(outpost, new Vector3(S() * Random.Range(0, 20000) + 10000, S() * Random.Range(0, 20000) + 10000, S() * Random.Range(0, 20000) + 10000)),
                });
            }
        }
        static Vector3 GuardPosition(SpawnSpec outpost, Vector3 offset)
        {
            float minimum = outpost.hitRadius + 1000f;
            if (offset.sqrMagnitude < minimum * minimum)
                offset = (offset.sqrMagnitude < 1f ? Vector3.forward : offset.normalized) * minimum;
            return outpost.position + offset;
        }
        static Vector3 RaiderSpawn() => new Vector3(Random.Range(0, 100000) - 50000, 0f, Random.Range(0, 50000) + 50000);
        static void AddRaiders(List<SpawnSpec> list, int n, int race, Vector3 spawn)
        {
            int ship = NpcTables.RandomFighter(race);   // one model for the whole group
            for (int i = 0; i < n; i++)
                list.Add(new SpawnSpec { group = NpcGroup.Raider, race = race, ship = ship, position = spawn + Jitter() });
        }
    }
}
