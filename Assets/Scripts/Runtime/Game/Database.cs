// Database.cs
// Loads the JSON exported from the original game data (see README) and turns ship + equipment
// into FlightStats for ShipController.
//
// The JSON lives in Assets/Resources/GoF2Data/ and is parsed with Unity's built-in JsonUtility
// (no extra packages needed).   var db = Database.Load();  var betty = db.ShipByName("Betty");

using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using GoF2Remake.Flight;

namespace GoF2Remake.Data
{
    [System.Serializable] public class ShipSlots { public int primary, secondary, turret, equipment; }

    [System.Serializable] public class ShipData
    {
        public int index;
        public string name, description;
        public int armor, cargo, price;
        public float empResistance; // percentage, 0..95; used when this hull flies as an NPC
        public ShipSlots slots;
        public float handling;            // UI value, e.g. 120
        public float handlingMultiplier;  // handling / 100

        /// <summary>Remake mods (Modding.ModFlight, ships.json "flightStyle" / "flight"): the flight style this ship always
        /// flies with (-1 = the player's), and its bonuses for both styles / the original / free flight (null = none).</summary>
        [System.NonSerialized] public int flightStyle = -1;
        [System.NonSerialized] public FlightBonus flightBoth, flightOriginal, flightFree;
        /// <summary>Remake mods (ships.json "flight": { "rules": { ... } }): this ship's FlightRules by name, over the mods'
        /// flight.json (Modding.ModFlight.RulesFor); null = none.</summary>
        [System.NonSerialized] public System.Collections.Generic.Dictionary<string, float> flightRules;

        /// <summary>Remake mods (Modding.ModShipView, ships.json "camera" / "cockpit" / "smoke" / "explosionScale"; null /
        /// 1 = the original's for every ship): the chase camera in game units (distance behind the pivot, height, the look
        /// point's height and how far ahead of the pivot it is: the original's 1338 / 600 / 600 / -650), the cockpit view's
        /// seat and the damage smoke's points (game units in position_engine's axes, like the mounts) and the explosion's
        /// size when the ship dies (x the fighters' 1).</summary>
        [System.NonSerialized] public float[] chaseCamera;
        /// <summary>Remake mods (ships.json \"camera.orbitDistance\"): the free-look orbit's default radius in game units.</summary>
        [System.NonSerialized] public float orbitCameraDistance = 3800f;

        /// <summary>Per-ship targeting reference offset in metres: positive X right, positive Y up.</summary>
        [System.NonSerialized] public Vector2 crosshairOffset;
        /// <summary>Remake mods (players' request 2026-11-12, big ships; ships.json "camera": { "minOrbitDistance",
        /// "crosshairDistance" }, game units): free look comes no closer than this (0 = the game's 1500), and the crosshair
        /// sits this far ahead (0 = the original's 22000).</summary>
        [System.NonSerialized] public float orbitCameraMin, crosshairDistance;
        /// <summary>Remake mods (ships.json "collisionBoxes"): boxes set by hand (centre and size, game units, the ship's
        /// frame like its mounts) in place of the 8 measured slices (Modding.ModCapitalShips.HullVolumes); null = measured.</summary>
        [System.NonSerialized] public List<(Vector3 centre, Vector3 size)> collisionBoxes;
        [System.NonSerialized] public Vector3? cockpit;
        [System.NonSerialized] public List<Vector3> smokePoints;
        [System.NonSerialized] public float explosionScale = 1f;

        /// <summary>Remake mods (ships.json "dockingRole"): an explicit "internal" or "external" dock role; null preserves size-based legacy eligibility.</summary>
        [System.NonSerialized] public string dockingRole;
        /// <summary>Remake mods (players' request 2026-11-13, carriers that shouldn't mine; ships.json "canMine" /
        /// "canHack" / "canDockObjects" false): this hull can't lock asteroids or run the mining beam (Flight.Mining), hack
        /// (a type-3 object) or dock with the drop-off / pickup objects (Flight.ObjectDocking). False on every original.</summary>
        [System.NonSerialized] public bool noMining, noHacking, noObjectDocking;
        /// <summary>Remake mods (players' request 2026-11-11, ships.json "turretHitpoints"): each of the player's turrets
        /// on this hull has that many hitpoints and stops working at 0 until the next docking (Flight.PlayerTurret);
        /// 0 = indestructible, as on every original.</summary>
        [System.NonSerialized] public int turretHitpoints;
        /// <summary>Remake mods (players' request 2026-10-21, "Enemies have a weapon from mods"): an "override" entry's
        /// "traffic": { "primaries", "secondaries" }, on any hull, the game's own too (World.NpcShip); null = the ship's own
        /// traffic's (a mod ship's), else none.</summary>
        [System.NonSerialized] public CustomPrimary[] npcPrimaries;
        [System.NonSerialized] public CustomSecondary[] npcSecondaries;
        /// <summary>Remake mods (Modding.ShipClassRules, ships.json "shipClass" / "classTags"): the ship's class (a free word a
        /// class scanner shows) and the words it answers to besides; none on every original ship.</summary>
        [System.NonSerialized] public string shipClass;
        [System.NonSerialized] public string shipClassLabel;
        [System.NonSerialized] public string[] classTags;
    }

    [System.Serializable] public class StatEntry { public string key; public int value; }

    [System.Serializable] public class BlueprintPart { public int item; public string name; public int amount; }

    [System.Serializable] public class ItemData
    {
        public int index;
        public string name, description;
        public string type;       // primary | secondary | turret | equipment | commodity
        public string category;   // Laser, Blaster, Shield, Booster, ...
        public int categoryId;
        public int techLevel, occurrence, minPrice, maxPrice, lowestPriceSystem, highestPriceSystem;
        public List<StatEntry> statList = new List<StatEntry>();   // e.g. damage, range, boostSpeed ...
        public List<BlueprintPart> blueprint = new List<BlueprintPart>();

        /// <summary>Original attribute pairs (Item+0x30), from item_attributes.json; see Reference/research/shop.md 2.4.</summary>
        [System.NonSerialized] public int[] attrKeys = new int[0], attrValues = new int[0];

        /// <summary>A mod's item (Modding.ModContent): its "mod:id" key, and the original item it looks and behaves like
        /// (icon, weapon fx, sounds, the special rules the code keys on the item's number). Not modded = its own.</summary>
        [System.NonSerialized] public bool modded;
        [System.NonSerialized] public string modKey;
        [System.NonSerialized] public int lookIndex;
        public int Look => modded ? lookIndex : index;

        /// <summary>The hitscan beam looks shared by display grouping and weapon behavior, including mod-derived items.</summary>
        public static bool IsBeamLook(int look) => look == 9 || look == 10 || look == 11 || look == 228;
        /// <summary>Remake mods (Modding.ShipClassRules, items.json "allowedClasses" / "excludedClasses"): the ship classes / tags
        /// that may / may not mount it; null = no list (every original item: it fits every ship).</summary>
        [System.NonSerialized] public string[] allowedClasses, excludedClasses;

        public bool HasAttr(int id) => System.Array.IndexOf(attrKeys, id) >= 0;
        public int Attr(int id, int fallback = 0)
        {
            int i = System.Array.IndexOf(attrKeys, id);
            return i >= 0 ? attrValues[i] : fallback;
        }

        /// <summary>CLAUDE.md "Mining": cores from a completed class-A asteroid; absent = one, negative = zero.</summary>
        public const int CoreYieldAttr = 189;   // (was 172: Flight.Gun.BeamRadiusAttr's)
        /// <summary>Remake: ItemStats "volatileDamping", the volatile goods' build-up slowed by this % (Flight.VolatileCargo).</summary>
        public const int VolatileDampingAttr = 145;
        /// <summary>Remake (a player's request, 2026-12-01): a repair bot's ms per hull point / per 2 armor points, a shield
        /// injector's refill in shield points a second; unset = the original's (Flight.PlayerHealth.RepairRates / InjectorRefill).</summary>
        public const int RepairHullMsAttr = 146, RepairArmorMsAttr = 147, InjectorRateAttr = 148;

        /// <summary>Remake mods (players' request 2026-11-13, "decimals as values"): a stat a mod gave with a fraction
        /// keeps it here (its attribute holds the rounded number for everything else); null = none.</summary>
        [System.NonSerialized] public Dictionary<int, float> exactAttrs;

        /// <summary>The attribute with its fraction (exactAttrs), else the whole number, else 'fallback'.</summary>
        public float AttrF(int id, float fallback = 0f) =>
            exactAttrs != null && exactAttrs.TryGetValue(id, out var f) ? f : HasAttr(id) ? Attr(id) : fallback;
        public int CoreYield => Mathf.Max(0, Attr(CoreYieldAttr, 1));

        /// <summary>Attribute 1: 0 primary, 1 secondary, 2 turret, 3 equipment, 4 commodity.</summary>
        public int TypeId => Attr(1, type switch { "primary" => 0, "secondary" => 1, "turret" => 2, "equipment" => 3, _ => 4 });

        public int Stat(string key, int fallback = 0)
        {
            if (statList != null) foreach (var s in statList) if (s.key == key) return s.value;
            return fallback;
        }
    }

    [System.Serializable] public class MapPos { public int x, y, z; }

    [System.Serializable] public class SystemData
    {
        public int index;
        public string name;
        public int securityLevel;

        /// <summary>Modding: systems.json population, the ambient NPC traffic multiplier (0 = none, 1 = unchanged).</summary>
        [System.NonSerialized] public float ambientPopulation = 1f;

        [System.NonSerialized] public bool derelictFreighters = true;
        public bool initiallyVisible;
        public string race;
        public int raceId;
        public MapPos mapPosition;
        public int jumpgateStation;
        public int textureIndex;
        public List<int> stations, jumpRoutesTo, unknownTriple, forbiddenGoodsOrUnknown;
    }

    [System.Serializable] public class StationData
    {
        public int index;
        public string name;
        public int system;
        public string systemName;
        public int techLevel;
        public int textureIndex;
    }

    /// <summary>Weapon mounts of one ship (weapons_hd.json). slotType 0 = primary, 1 = secondary, 2 = turret,
    /// 3 = engine exhaust points (not a turret, see weapons.md); remake mods: 4 = a manoeuvring jet, 5 = a booster point
    /// (EVERSPACE 2's). position_engine is game space, ship-relative.</summary>
    /// <remarks>upsideDown (remake, turret mounts only): the turret hangs under the hull, turned 180 deg about the ship's
    /// length (PlayerTurret); none of the original's mounts set it. turretUp (remake, turret mounts): the direction the
    /// turret's base faces, game space like position_engine (x toward the pilot's left, y up, z forward; any length), so a
    /// turret sits on the sides, the nose or at any angle; it wins over upsideDown (= [0, -1, 0]). glowColor / glowSize (remake, a mod ship's exhaust mounts):
    /// the engine flame's colour (RGB 0..1, ModShipBuilder's tinted glow and the nearest-coloured exhaust particle cell) and
    /// shape (half width, half height, flame length in game units; none = the round glow of CustomShipData.engineGlowRadius);
    /// glowShape (remake, exhaust mounts) its outline in that box, Modding.EngineGlowShape: none / "round" an ellipse.</remarks>
    [System.Serializable] public class WeaponMount
    {
        public int slotType; public int[] position_engine; public float[] turretAngles; public bool upsideDown;
        public float[] glowColor, glowSize, turretUp;
        public string glowShape;
        /// <summary>Per-mount turret model scale; multiplies the weapon's own turret scale. 1 = unchanged, up to 1000.</summary>
        // Opt-in destructible turret or exhaust mount. Distances use the mount's game units.
        public int subsystemHp;
        public float subsystemRadius;
        public float thrustWeight;
        public float HitRadiusUnits => subsystemRadius > 0f ? subsystemRadius : 100f;
        public float ForwardWeight => thrustWeight > 0f ? thrustWeight : 1f;
        public float turretScale = 1f;
        public float TurretScale => turretScale <= 0f || float.IsNaN(turretScale) || float.IsInfinity(turretScale) ? 1f : Mathf.Clamp(turretScale, 0.01f, 1000f);

        /// <summary>A secondary mount's launchRotation in the ship model's Unity frame: Euler degrees [x, y, z] or
        /// quaternion [x, y, z, w]; identity when absent. Used only for player secondary launch direction.</summary>
        public Quaternion LaunchTurn
        {
            get
            {
                var r = launchRotation;
                if (r != null && r.Length >= 4) return new Quaternion(r[0], r[1], r[2], r[3]).normalized;
                if (r != null && r.Length >= 3) return Quaternion.Euler(r[0], r[1], r[2]);
                return Quaternion.identity;
            }
        }

        /// <summary>turretUp (else upsideDown) in the Unity ship frame ((-x, y, z), the models are mirrored): a unit vector,
        /// Vector3.up for a plain mount.</summary>
        public Vector3 TurretUpLocal
        {
            get
            {
                var up = turretUp != null && turretUp.Length >= 3 ? new Vector3(-turretUp[0], turretUp[1], turretUp[2])
                    : upsideDown ? Vector3.down : Vector3.up;
                return up.sqrMagnitude < 1e-8f ? Vector3.up : up.normalized;
            }
        }

        /// <summary>The turret's turn on this mount in the ship's frame: its up onto TurretUpLocal by the shortest turn, and
        /// straight down as a half turn about the ship's length (the upsideDown turret's, so its rest heading stays forward);
        /// then turretHeading about its own up.</summary>
        public Quaternion TurretTurn
        {
            get
            {
                var up = TurretUpLocal;
                var face = up.y < -0.9999f ? Quaternion.FromToRotation(Vector3.down, up) * Quaternion.Euler(0f, 0f, 180f) : Quaternion.FromToRotation(Vector3.up, up);
                return face * Quaternion.AngleAxis(TurretHeading, Vector3.up);
            }
        }

        /// <summary>Remake mods (Discord 2026-11-14), a turret mount: its barrels' rest heading, degrees about the turret's own
        /// up from where they point otherwise (the nose for a top turret); positive turns them clockwise seen from above the
        /// turret (Unity's +y turn, the model's right). The turret still turns all the way round to aim.</summary>
        public float turretHeading;
        public float TurretHeading => float.IsNaN(turretHeading) || float.IsInfinity(turretHeading) ? 0f : turretHeading;

        /// <summary>The turret's base faces below the ship's horizon: its turret view hangs the camera under it, upright.</summary>
        public bool TurretHangs => TurretUpLocal.y < -0.01f;

        /// <summary>Sets turretUp (game frame), normalised and rounded; upsideDown dropped (turretUp says it). The Mod Builder:
        /// with 'snap' a direction within 15 deg of one of the ship's axes takes that axis (a hull's surface is seldom exact).</summary>
        public void SetTurretUp(Vector3 game, bool snap = false)
        {
            if (game.sqrMagnitude < 1e-8f) return;
            game.Normalize();
            if (snap)
                foreach (var axis in new[] { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
                    if (Vector3.Dot(game, axis) > 0.9659f) { game = axis; break; }   // cos 15 deg
            turretUp = new[] { Mathf.Round(game.x * 1000f) / 1000f, Mathf.Round(game.y * 1000f) / 1000f, Mathf.Round(game.z * 1000f) / 1000f };
            upsideDown = false;
        }
        /// <summary>Remake mods: an exhaust mount's nozzle outline, [x0, y0, x1, y1, ...] in game units around the mount
        /// (position_engine's axes, the mount's plane): the exhaust styles take its shape (Modding.ModExhausts).</summary>
        public float[] outline;
        /// <summary>Remake mods: a turret mount whose turret is part of the ship's own model (a customizable ship's turret
        /// socket): the turret item's gun aims and fires from here, no turret model of the game is put on it (PlayerTurret).</summary>
        public bool builtIn;
        /// <summary>Remake mods, slotType 4 (a manoeuvring jet, EVERSPACE 2's lateral thrusters, Modding.LateralThrusters):
        /// the way it blows, in position_engine's convention.</summary>
        public float[] direction;
        /// <summary>Remake mods, a primary / secondary mount of a customizable ship: how its weapon model (Modding.ModHardpoints)
        /// is turned on the hull, in the ship model's frame (x right, y up, z forward): Euler degrees [x, y, z] (Unity's order)
        /// or a quaternion [x, y, z, w]; none = upright (upsideDown still turns it over). Only the look and the muzzle: the
        /// shots still fly along the nose. An exhaust mount (slotType 3) of a ship with "engineFx": the way it blows, turned
        /// from straight back (Modding.EngineFx). An external docking hardpoint (slotType 8): its orientation
        /// (ExternalDockingRules).</summary>
        public float[] rotation;
        /// <summary>Remake mods, a secondary (slotType 1) mount: the direction its shots leave in, as a turn from the ship's
        /// nose in the ship model's frame. Euler degrees [x, y, z] or quaternion [x, y, z, w]; absent = straight ahead.
        /// Separate from visual rotation; primaries, turrets and NPC guns ignore it.</summary>
        public float[] launchRotation;
        /// <summary>Remake mods, a secondary (slotType 1) mount: milliseconds after launch before its homing shots begin
        /// steering toward their lock. Zero / absent = immediate homing; only player secondaries use this value.</summary>
        public int lockDelayMs;
        /// <summary>Remake mods (Discord 2026-11-14, missiles fanning out like Halo Reach's), a secondary (slotType 1) mount:
        /// each shot leaves up to this many degrees off launchRotation, at random; homing then pulls it back. 0 = none.</summary>
        public float launchSpread;
        public float LaunchSpread => float.IsNaN(launchSpread) ? 0f : Mathf.Clamp(launchSpread, 0f, 180f);
        /// <summary>Remake mods (players' request 2026-11-13, "Third type of hardpoint"), a primary / secondary / turret mount:
        /// the only items its slot takes ("31" or "mod:id"; ModContent writes numbers as text); null or empty = any of its
        /// type, as on every original ship (Hangar.SlotAccepts). An entry that is no item matches nothing.</summary>
        public string[] accepts;

        public bool Accepts(int item)
        {
            if (accepts == null || accepts.Length == 0) return true;
            foreach (var a in accepts) if (Modding.ModContent.TryResolveItem(a, out int i) && i == item) return true;
            return false;
        }
        /// <summary>Remake mods, a primary / secondary mount: nodes of the ship's model (by name) that show only while this mount
        /// carries a weapon (a hardpoint's pylon; Modding.ModHardpoints.AttachWeapons).</summary>
        public string[] nodes;
        /// <summary>Remake mods, a primary / secondary mount of a kit ship: the node of the ship's model (by name) its weapon
        /// model rides on, so it moves with that part's animation (the Forsaken's gun platforms as its weapons deploy;
        /// Modding.ModHardpoints.AttachWeapons). Null = the ship itself.</summary>
        public string follow;
        /// <summary>Remake mods, an exhaust mount (slotType 3) of a ship with "engineFx": that effect's size here (GoF3's engine
        /// helper scale; 0 = 1).</summary>
        public float fxScale;
        /// <summary>Remake mods, an exhaust mount (slotType 3) or a booster point (slotType 5, EVERSPACE 2's SKT_Booster sockets):
        /// the socket's scale in EVERSPACE 2 (its largest axis; 0 = 1), which sizes the engine light, trail and glow there
        /// (Modding.Es2EngineVfx); a contrail point (slotType 6, EVERSPACE 2's SKT_Contrail sockets, Modding.Es2Contrails): the
        /// ribbon's width and, capped at 1, its opacity. A headlight fixture (slotType 7, EVERSPACE 2's SKT_HeadLight sockets,
        /// Modding.Es2Headlights) has a 'direction' like a jet's: the way it shines.</summary>
        public float socketScale;
    }
    [System.Serializable] public class WeaponMountSet { public int ship; public string shipName; public List<WeaponMount> mounts; }

    /// <summary>A mod's ship (a ships.json entry, Modding.ModContent; the format of PR #34's custom_ships.json): a ships.json
    /// entry plus what the original keeps in its fixed tables (race, hangar height), the weapon mounts and how to build its
    /// model at run time (Modding.ModShipBuilder). Paths are inside the mod.</summary>
    /// <summary>Remake: ships.json "animations": a model's glTF clips by name for what the ship is doing (ModShipAnimator).</summary>
    [System.Serializable] public class ShipAnimations
    {
        public string idle;                 // loops whenever nothing else plays
        public ShipStateAnimation drift;    // Chorus flight's drift
        public ShipStateAnimation travel;   // Chorus flight's travel boost
        public ShipStateAnimation braking;  // while the brake is held (Chorus's player capital ship's flaps)
        public ShipStateAnimation weapons;  // while the player fires: deploy (start), deployed (loop), undeploy (end)
        public string steerLeft, steerRight, thrust, brake, bankLeft, bankRight;   // poses laid over it by the input (each clip's last frame)
        public ShipStateAnimation dodgeLeft, dodgeRight;   // Chorus flight's dash: played once (start, then end)
        public string driftDodgeLeft, driftDodgeRight;      // the same out of a drift (played once)
    }

    [System.Serializable] public class ShipStateAnimation { public string start, loop, end; }

    [System.Serializable] public class AssemblyData
    {
        public string name, pack, category, origin;
        public int root;
    }

    /// <summary>A Most Wanted criminal (wanted.json = FileRead::loadWanted, Wanted 0x14805c; wingmen_wanted.md 2.1).</summary>
    [System.Serializable] public class WantedData
    {
        public int index;
        public string name;
        public int board, race;
        public bool male;
        public int ship, weapon, hitpoints, loot, lootAmount, reward, requiredBounties, requiredMission, numWingmen;
        public int[] portraitParts;
        // Remake mods (Modding.ModWanted, a mod's wanted.json): its key ("mod_id:id"; null = the game's), its own texts and
        // face (a mod character), the systems it roams (null = anywhere), its trips' length in systems, a rocket launcher, and
        // when it is on its board ("available", a condition); its escorts' ships (null = the race's fighters), its own fight
        // music (a mod track) and what it says when uncovered; what it takes of the player's weapons' damage (null = all) and
        // its devices (Flight.NpcDeviceSpec, World.NpcDevices; null = none).
        [System.NonSerialized] public string key, description, character, available, availableWhere, music, taunt;
        [System.NonSerialized] public DamageTaken damageTaken;
        [System.NonSerialized] public List<NpcDeviceSpec> devices;
        [System.NonSerialized] public List<int> turrets;   // its turret items (null = its ship type's, Database.NpcTurrets)
        [System.NonSerialized] public string skin;         // remake mods: a kit skin its ship wears ("skin", ModTraffic.Assembly)
        [System.NonSerialized] public int[] systems, escorts;
        [System.NonSerialized] public int routeMin = 2, routeMax = 4, secondary = -1;
        [System.NonSerialized] public Modding.ModInfo mod;
        // Remake option (Settings.WantedRework): one the boards made up (WantedHunt), with its threat tier; it goes the mods'
        // way (a key, its own texts, its state by key).
        [System.NonSerialized] public int huntTier, huntCrime;
        [System.NonSerialized] public WantedHunt.Personality personality = WantedHunt.Personality.None;
        public bool IsMod => key != null;
        public bool Hunted => mod == null && key != null && key.StartsWith(WantedHunt.KeyPrefix, System.StringComparison.Ordinal);
    }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class Database
    {
        public List<ShipData> Ships = new List<ShipData>();
        public List<ItemData> Items = new List<ItemData>();
        public List<SystemData> Systems = new List<SystemData>();
        public List<StationData> Stations = new List<StationData>();
        public List<AssemblyData> Assemblies = new List<AssemblyData>();

        /// <summary>Globals::getShipGroup: a ship's assembled object, the main pack's "ship_NNN_*" first, else the add-ons'
        /// "v_ship_NNN_*" / "sn_ship_NNN_*" (ships 39-41 and 44+); the variant ending in 'raceName' when there is one.
        /// 'original': the game's own model even when a mod replaces it (the stand-in while the mod's is built).</summary>
        public AssemblyData ShipAssembly(int ship, string raceName = null, bool original = false)
        {
            // A mod's ship on one of the game's own models (Modding.GameModels), else a mod's model for this ship (a new mod
            // ship, or an original's replaced: ModContent.ModelOverrides).
            // With textures of its own (ShipOwnTextures) it shows a copy of that model of its own, "<model>#ship=N", which
            // Modding.ModTextures gives the ship's textures/ships/<id>/ files: the game's ship of that model keeps its look.
            if (!original && ShipModels.TryGetValue(ship, out var gameModel) && AssemblyByName(gameModel) is AssemblyData g)
                return ShipOwnTextures.Contains(ship)
                    ? new AssemblyData { name = g.name + Modding.KitRules.VariantSeparator + Modding.KitRules.ShipToken + ship, pack = g.pack,
                                         category = g.category, root = g.root, origin = "skin" }
                    : g;
            string modName = $"ship_{ship:000}_mod";
            var modded = original ? null : Assemblies.Find(a => a.pack == "mod" && a.name == modName);
            if (modded != null) return modded;
            string p = $"ship_{ship:000}_";
            bool Match(AssemblyData a, bool main) =>
                a.category == "ships" && (main ? a.name.StartsWith(p) : a.name.StartsWith("v_" + p) || a.name.StartsWith("sn_" + p));
            foreach (bool main in new[] { true, false })
            {
                if (raceName != null) { var r = Assemblies.Find(a => Match(a, main) && a.name.EndsWith(raceName)); if (r != null) return r; }
                var any = Assemblies.Find(a => Match(a, main));
                if (any != null) return any;
            }
            // Globals::getShipGroup's special branches: 13 the Vossk freighter, 14 the Terran battleship (Level::createShip
            // builds battleship_terran, NpcShip), 15 the freighter by race (Vossk = 13's).
            return ship switch
            {
                13 => AssemblyByName("cargo_004_vossk"),
                14 => AssemblyByName("battleship_terran"),
                15 => AssemblyByName(raceName switch
                {
                    "nivelian" => "cargo_002_nivelian", "midorian" => "cargo_001_midorian", "vossk" => "cargo_004_vossk", _ => "cargo_003_terran",
                }),
                _ => null,
            };
        }
        public List<WeaponMountSet> WeaponMounts = new List<WeaponMountSet>();
        public List<WantedData> Wanted = new List<WantedData>();
        /// <summary>Remake mods (wingmen.json, Modding.ModWingmen): the crews the bars' wingmen offers may fly, each mod's.</summary>
        public List<WingmanCrew> WingmanCrews = new List<WingmanCrew>();
        /// <summary>Remake, for mods (ships.json "npcTurrets", Modding.ModContent): the turret items the NPC ships of a type carry
        /// on its turret mounts (World.NpcMountedTurrets, the hangar's parked ships), by ship index. The original's NPC ships
        /// carry none.</summary>
        [System.NonSerialized] public Dictionary<int, List<int>> NpcTurrets = new Dictionary<int, List<int>>();
        /// <summary>Remake mods (ships.json "subsystems", Modding.ModContent): a capital ship's subsystems by ship index
        /// (World.CapitalSubsystems builds them on the hull).</summary>
        [System.NonSerialized] public Dictionary<int, List<CapitalSubsystem>> ShipSubsystems = new Dictionary<int, List<CapitalSubsystem>>();

        /// <summary>Remake (Modding.GameModels): ships that fly one of the game's own models, by ship index (a mod's new ship
        /// or an override with "model": "gof2:<model>"); ShipAssembly hands it out before anything else.</summary>
        [System.NonSerialized] public Dictionary<int, string> ShipModels = new Dictionary<int, string>();

        /// <summary>Remake (Modding.ModContent): the ShipModels ships whose mod has textures of their own for them
        /// (textures/ships/&lt;ship id&gt;/): ShipAssembly hands out a copy of the model for each.</summary>
        [System.NonSerialized] public HashSet<int> ShipOwnTextures = new HashSet<int>();

        /// <summary>Ship::hasJumpDriveIntegrated: the ships with a Khador Drive built in (37 Cronus, 38 Typhon, 40 Nemesis);
        /// remake mods add or remove them (ships.json "integrated": "khadorDrive", Modding.ModContent).</summary>
        [System.NonSerialized] public HashSet<int> IntegratedDrives = new HashSet<int>(DefaultIntegratedDrives);
        // One reserved, empty equipment place per configured Shop.KindOf value.
        [System.NonSerialized] public Dictionary<int, HashSet<int>> EquipmentBays = new Dictionary<int, HashSet<int>>();
        // Explicit NPC fighter traffic assignments for original hulls, rebuilt with active mods.
        [System.NonSerialized] public Dictionary<int, (int[] races, float weight)> OriginalFighterTraffic =
            new Dictionary<int, (int[] races, float weight)>();
        /// <summary>Ship::hasCloakIntegrated: the ships with a cloak built in, by ship index the cloak item whose stats it has
        /// (44 Specter and 49 Scimitar: the U'tool, 95); remake mods add or remove them ("integrated": "cloak").</summary>
        [System.NonSerialized] public Dictionary<int, int> IntegratedCloaks = new Dictionary<int, int>(DefaultIntegratedCloaks);
        public static readonly int[] DefaultIntegratedDrives = { 37, 38, 40 };
        public static readonly Dictionary<int, int> DefaultIntegratedCloaks = new Dictionary<int, int> { { 44, 95 }, { 49, 95 } };
        public const int IntegratedCloakItem = 95;
        /// <summary>Remake mods (ships.json "integrated": "items"): the items a ship has built in, by ship index (a secondary
        /// with its starting ammo); Hangar.SyncBuiltIn mounts them on the flown ship as built-in stacks.</summary>
        [System.NonSerialized] public Dictionary<int, List<ItemStack>> IntegratedItems = new Dictionary<int, List<ItemStack>>();

        /// <summary>The items 'ship' has built in (IntegratedItems), empty = none.</summary>
        public List<ItemStack> BuiltInItems(int ship) =>
            IntegratedItems != null && IntegratedItems.TryGetValue(ship, out var list) ? list : NoItems;
        static readonly List<ItemStack> NoItems = new List<ItemStack>();

        public bool HasIntegratedDrive(int ship) => IntegratedDrives != null && IntegratedDrives.Contains(ship);

        /// <summary>The cloak item a ship has built in (IntegratedCloaks), -1 = none.</summary>
        public int IntegratedCloak(int ship) => IntegratedCloaks != null && IntegratedCloaks.TryGetValue(ship, out int item) ? item : -1;

        /// <summary>The turret items NPC ships of 'shipIndex' carry (NpcTurrets), empty = none.</summary>
        public List<int> NpcTurretsOf(int shipIndex) => NpcTurrets != null && NpcTurrets.TryGetValue(shipIndex, out var l) ? l : new List<int>();

        [System.Serializable] class ItemAttributes { public int index; public int[] keys, values; }

        /// <summary>economy_default.json: the Default Economy's complete values of every item / ship that differs.</summary>
        [System.Serializable] class EconomyItem
        {
            public int index, techLevel, occurrence, minPrice, maxPrice, lowestPriceSystem, highestPriceSystem;
            public int[] keys, values;
            public List<StatEntry> statList;
            public List<BlueprintPart> blueprint;
        }
        [System.Serializable] class EconomyShip { public int index, armor, cargo, price, primary, secondary, turret, equipment, handling; }
        [System.Serializable] class EconomyFile { public List<EconomyItem> items; public List<EconomyShip> ships; }

        /// <summary>The item and ship tables this instance holds (Session.Economy when it was loaded).</summary>
        public Economy Economy { get; private set; } = Economy.Android;

        /// <summary>The macOS / Windows / iPhone tables (KiritoJPK's Default Economy items.bin, the iOS 1.1.19 ships.bin) over the
        /// Android ones: prices, tech levels, occurrences, attributes (and so the stats) and blueprint recipes; ship prices and
        /// slots; and the iOS build's weapon mount sets where they differ (weapons_hd_default.json: the exhaust anchors of the
        /// VoidX, H'Soc, Specter and Scimitar, Reference/tools/shop/build_default_mounts.py).</summary>
        void ApplyDefaultEconomy(string folder)
        {
            var file = Read<EconomyFile>(folder, "economy_default");
            if (file == null || file.items == null) return;
            foreach (var e in file.items)
            {
                var it = Item(e.index);
                if (it == null) continue;
                it.techLevel = e.techLevel; it.occurrence = e.occurrence; it.minPrice = e.minPrice; it.maxPrice = e.maxPrice;
                it.lowestPriceSystem = e.lowestPriceSystem; it.highestPriceSystem = e.highestPriceSystem;
                it.attrKeys = e.keys ?? new int[0]; it.attrValues = e.values ?? new int[0];
                it.statList = e.statList ?? new List<StatEntry>();
                it.blueprint = e.blueprint ?? new List<BlueprintPart>();
            }
            if (file.ships != null)
                foreach (var e in file.ships)
                {
                    var sh = Ship(e.index);
                    if (sh == null) continue;
                    sh.armor = e.armor; sh.cargo = e.cargo; sh.price = e.price;
                    sh.slots = new ShipSlots { primary = e.primary, secondary = e.secondary, turret = e.turret, equipment = e.equipment };
                    sh.handling = e.handling; sh.handlingMultiplier = e.handling / 100f;
                }
            var mounts = Read<List<WeaponMountSet>>(folder, "weapons_hd_default");
            if (mounts != null && WeaponMounts != null)
                foreach (var set in mounts)
                {
                    if (set == null || set.mounts == null) continue;
                    int i = WeaponMounts.FindIndex(m => m.ship == set.ship);
                    if (i >= 0) WeaponMounts[i] = set; else WeaponMounts.Add(set);
                }
            Economy = Economy.Default;
        }

        static Database shared;
        static Economy sharedEconomy;
        static int sharedRevision = -1;
        static string sharedCampaign;
        static bool sharedCompleted;
        /// <summary>The database a Load is applying the mods to: what Shared answers meanwhile. Code the mods' entries run
        /// (a kit ship's mounts, read through Shared) would otherwise load Shared, which applies the mods again, and so on: a
        /// stack overflow that took the Editor down (a kit ship with "npcTurrets", 2026-10-24).</summary>
        [System.ThreadStatic] static Database applying;

        /// <summary>One loaded game database for read-only lookups (names, stations, systems), made again only when the
        /// economy or the mods change. Load() parses every table again (several MB of garbage, a hitch): callers that only
        /// read and run during play (Discord's status every 2 s, the mods' music on every music change) use this. Never
        /// change what it returns.</summary>
        public static Database Shared
        {
            get
            {
                if (applying != null) return applying;
                if (shared == null || sharedEconomy != Session.Economy || sharedRevision != Modding.ModManager.Revision
                    || sharedCompleted != Session.CompletedWorld || sharedCampaign != Session.ModCampaign)   // a mod campaign's scripts may change it for that campaign only (#313)
                {
                    sharedEconomy = Session.Economy;
                    sharedCampaign = Session.ModCampaign;
                    sharedCompleted = Session.CompletedWorld;
                    sharedRevision = Modding.ModManager.Revision;
                    try { shared = Load(); }
                    catch { shared = null; sharedRevision = -1; throw; }
                    // (the load may have made the first scan of the Mods folders, which bumps the revision: it is this one's)
                    sharedRevision = Modding.ModManager.Revision;
                }
                return shared;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetShared()
        {
            shared = null; sharedRevision = -1; applying = null; gameMounts = null;
            GameContent.Refreshed -= ResetShared;
            GameContent.Refreshed += ResetShared;   // (the player's copy converted: the tables are read again)
        }

        /// <summary>The Cronus' price in the finished world (multiplayer): see Load.</summary>
        public const int CronusSessionPrice = 1_150_000;

        public static Database Load(string resourceFolder = "GoF2Data")
        {
            using var timing = ContentTimings.Measure("database");
            var db = new Database
            {
                Ships = Read<List<ShipData>>(resourceFolder, "ships"),
                Items = Read<List<ItemData>>(resourceFolder, "items"),
                Systems = Read<List<SystemData>>(resourceFolder, "systems"),
                Stations = Read<List<StationData>>(resourceFolder, "stations"),
                Assemblies = ReadAssemblies(resourceFolder),
                WeaponMounts = Read<List<WeaponMountSet>>(resourceFolder, "weapons_hd"),
                Wanted = Read<List<WantedData>>(resourceFolder, "wanted"),
            };
            // item_attributes.json (Reference/tools/shop/build_item_attributes.py): items.json keeps them in a dictionary.
            foreach (var a in Read<List<ItemAttributes>>(resourceFolder, "item_attributes"))
            {
                var item = db.Items.Find(i => i.index == a.index);
                if (item != null && a.keys != null) { item.attrKeys = a.keys; item.attrValues = a.values; }
            }
            Modding.ModContent.NoteOriginalCounts(db);
            if (Session.Economy == Economy.Default) db.ApplyDefaultEconomy(resourceFolder);
            // Remake multiplayer (the finished world): the Cronus (37) costs 0 in the Android economy, Khador's story ship
            // that step 77 has the player take at Kothar for nothing, but every session's Kothar dealer sells it after the
            // Valkyrie add-on: a free top-tier hull, its Kaamo upgrades free too (LoungeChat.ModPrice). Priced like the
            // ships of its stats (Velasco 456 200, Nuyang II 626 467: ~500 000 for 190 hull / 95 t / 120 handling and only
            // 2 / 2 / 7 slots) plus its built-in Khador Drive (item 85, 624 803..662 923); the Default Economy has 1 200 000.
            if (Session.CompletedWorld)
            {
                var cronus = db.Ship(37);
                if (cronus != null && cronus.price <= 0) cronus.price = CronusSessionPrice;
            }
            // The active mods' new and changed entries (Modding.ModContent), after the economy so their prices stand.
            if (resourceFolder == "GoF2Data")
            {
                var outer = applying;
                applying = db;
                try
                {
                    Modding.ModContent.Apply(db);
                    Modding.ModScripts.Raise("database", db);   // the mod scripts' own changes to the tables, last
                    GameHooks.ApplyPlayerStations?.Invoke(db);   // persistent multiplayer stations follow static and mod stations
                }
                finally { applying = outer; }
                PlaceNames.Apply(db);   // the places renamed during play (/rename)
            }
            return db;
        }

        static List<WeaponMountSet> gameMounts;

        /// <summary>An original ship's hardpoints as the game has them (weapons_hd.json, no mod's changes), never null; the
        /// Mod Builder's game models take copies.</summary>
        public static List<WeaponMount> GameMounts(int ship)
        {
            gameMounts ??= Read<List<WeaponMountSet>>("GoF2Data", "weapons_hd");
            return gameMounts?.Find(m => m.ship == ship)?.mounts ?? new List<WeaponMount>();
        }

        // The search is a loop of its own: a lambda capturing 'index' allocated its closure on every call, the fast path too
        // (the HUD's cargo readout calls these every frame).
        public ItemData Item(int index) => index >= 0 && index < Items.Count && Items[index].index == index ? Items[index] : FindItem(index);
        public ShipData Ship(int index) => index >= 0 && index < Ships.Count && Ships[index].index == index ? Ships[index] : FindShip(index);

        ItemData FindItem(int index)
        {
            foreach (var i in Items) if (i.index == index) return i;
            return null;
        }

        ShipData FindShip(int index)
        {
            foreach (var s in Ships) if (s.index == index) return s;
            return null;
        }

        [System.Serializable] class Wrapper<W> { public W list; }

        static T Read<T>(string folder, string file) where T : new()
        {
            var text = GoF2Remake.Data.GameContent.Text(folder + "/" + file);   // (the player's converted copy, else Resources)
            if (text == null)
            {
                Debug.LogWarning("Database: missing Resources/" + folder + "/" + file + ".json");
                return new T();
            }
            return JsonUtility.FromJson<Wrapper<T>>("{\"list\":" + text + "}").list;
        }

        [System.Serializable] class AssemblyFile { public List<AssemblyData> entries; }

        static List<AssemblyData> ReadAssemblies(string folder)
        {
            var text = GoF2Remake.Data.GameContent.Text(folder + "/assemblies");
            return text != null ? JsonUtility.FromJson<AssemblyFile>(text).entries : new List<AssemblyData>();
        }

        public AssemblyData AssemblyByName(string name)
        {
            // Remake mods: a customizable ship's build ("ship_NNN_mod#<build>", Modding.ModShipKits) or a ship in a mod's skin
            // ("<model>#ship=N;skin=id") isn't in the table: its model's pack and category (a skinned game ship stays the game's).
            int hash = name?.IndexOf(Modding.KitRules.VariantSeparator) ?? -1;
            if (hash > 0)
            {
                string baseName = name.Substring(0, hash);
                var own = Assemblies.FirstOrDefault(a => a.name == baseName);
                return own == null ? null : new AssemblyData { name = name, pack = own.pack, category = own.category, root = own.root,
                                                               origin = own.pack == Modding.ModContent.Pack ? "kit build" : "skin" };
            }
            return Assemblies.FirstOrDefault(a => a.name == name);
        }

        readonly Dictionary<int, (List<WeaponMount> source, int count, List<WeaponMount> result)> dockingMounts =
            new Dictionary<int, (List<WeaponMount> source, int count, List<WeaponMount> result)>();

        /// <summary>Mount positions of a slot type for a ship, in the order of Ship::getSlotPos.</summary>
        public List<WeaponMount> MountsOf(int shipIndex, int slotType)
        {
            // Remake external docking: slotType 8 is a ship-authored docking hardpoint, not a build-part weapon socket.
            // Keep it on the ship definition even when a kit build supplies the weapon / exhaust mounts.
            // The HUD's dock check asks every frame: the list is kept per ship (while the set's list stays the same one with the
            // same count) and shared, so callers only read it (SpaceLevelExternalDocks).
            if (slotType == 8)
            {
                WeaponMountSet dockingSet = null;
                for (int i = 0; i < WeaponMounts.Count; i++) if (WeaponMounts[i].ship == shipIndex) { dockingSet = WeaponMounts[i]; break; }
                if (dockingSet == null) return new List<WeaponMount>();
                if (dockingMounts.TryGetValue(shipIndex, out var kept) && kept.source == dockingSet.mounts && kept.count == dockingSet.mounts.Count)
                    return kept.result;
                var result = dockingSet.mounts.Where(m => m.slotType == 8).ToList();
                dockingMounts[shipIndex] = (dockingSet.mounts, dockingSet.mounts.Count, result);
                return result;
            }
            // Remake mods: a customizable ship's mounts come with its build's parts (Modding.ModShipKits).
            var built = Modding.KitRules.BuildMounts(shipIndex, slotType);
            if (built != null) return built;
            var set = WeaponMounts.FirstOrDefault(m => m.ship == shipIndex);
            return set != null ? set.mounts.Where(m => m.slotType == slotType).ToList() : new List<WeaponMount>();
        }

        public ShipData ShipByName(string name) => Ships.FirstOrDefault(s => s.name == name);
        public ItemData ItemByName(string name) => Items.FirstOrDefault(i => i.name == name);
        public IEnumerable<StationData> StationsIn(int systemIndex) => Stations.Where(s => s.system == systemIndex);

        /// <summary>
        /// Builds flight stats the same way the original combines Ship + installed equipment
        /// (Ship::refreshValue / PlayerEgo ctor): booster = category "Booster", agility = "Steering nozzle".
        /// </summary>
        public static FlightStats BuildFlightStats(ShipData ship, IEnumerable<ItemData> equipment, int handlingUpgrades = 0)
        {
            var fs = new FlightStats { handling = Modding.KitRules.Handling(ship), handlingUpgrades = handlingUpgrades };   // a kit ship's build too
            // Remake, for mods (Modding.ModFlight): each flight style's share; an item's flightScope (attr 110) keeps its
            // booster / nozzle attributes to one style, its bonuses (111-121) go to both, the original or free flight.
            var styles = new[] { new FlightTuning(), new FlightTuning() };   // [0] original, [1] free flight
            // The ship's first, so an item's freeBoostFactor (the booster's) wins over the ship's.
            styles[0].bonus.Add(ship.flightBoth).Add(ship.flightOriginal);
            styles[1].bonus.Add(ship.flightBoth).Add(ship.flightFree);
            if (Modding.KitRules.BuildEffect(ship.index) is Modding.KitEffect build)   // a kit ship's parts: both styles
            {
                styles[0].bonus.Add(build.flight);
                styles[1].bonus.Add(build.flight);
            }
            foreach (var item in equipment ?? Enumerable.Empty<ItemData>())
            {
                int scope = item.Attr(Modding.ModFlight.ScopeAttr);
                for (int k = 0; k < 2; k++)
                {
                    if ((k == 0 && scope == Modding.ModFlight.ScopeFree) || (k == 1 && scope == Modding.ModFlight.ScopeOriginal)) continue;
                    switch (item.categoryId)
                    {
                        case 14: // Booster
                            styles[k].boostSpeed = item.Stat("boostSpeed");
                            styles[k].boostDurationMs = item.Stat("boostDurationMs");
                            styles[k].boostRechargeMs = item.Stat("boostRechargeMs");
                            break;
                        case 16: // Steering nozzle
                            styles[k].agility = item.Stat("agility");
                            break;
                    }
                }
                Modding.ModFlight.AddItemBonuses(item, styles[0].bonus, styles[1].bonus);
            }
            fs.original = styles[0];
            fs.free = styles[1];
            fs.rules = Modding.ModFlight.RulesFor(ship);   // the mods' flight.json, then the ship's own "rules"
            // The single-style fields (the original's share) for whatever reads them directly.
            fs.boostSpeed = styles[0].boostSpeed; fs.boostDurationMs = styles[0].boostDurationMs;
            fs.boostRechargeMs = styles[0].boostRechargeMs; fs.agility = styles[0].agility;
            return fs;
        }
    }
}
