// CombatRadar.cs
// The ship and salvage part of Radar::draw 0x1554fc (Reference/research/ship_combat.md 5.4, 7.1-7.4), on the player:
//   gate        only with a scanner (sort 17) mounted: without one no ship or crate locks at all
//   ship lock   a living NPC on screen inside the +-w/16 box around the crosshair, when no other lock holds it: the
//               timer runs only without an asteroid lock (+0xc), a landmark lock (+0x24), a crate on the tractor beam
//               (+0x1c), the autopilot, an asteroid approach or a docking (0x1558ae / 0x1566b2). Candidates never block
//               a ship: a landmark or planet candidate and a planet lock fill their own ring beside it, and Radar::draw
//               0x1574c0 skips the asteroid loop while a ship candidate exists, not the other way round. With an
//               asteroid locked a ship in the box freezes both (the original keeps its ship candidate, the remake none:
//               the asteroid stays locked either way). The ring fills over the scanner's attr 29 from
//               t = 0; on lock sound 26 (when the target changes). The lock is sticky: kept after the ship leaves the box
//               until it dies or another lock completes. Homing missiles fly at it (WeaponSystem.LockTarget).
//               Remake, the smarter lock (default; Settings.OriginalTargetLock = the original's): among the ships in the box
//               the hostile ones come first, then the one nearest the crosshair (the original takes the first of the
//               list, any faction), and while a hostile ship is locked and alive no neutral or friendly one becomes a
//               candidate: one crossing the box no longer steals the lock (and the missiles) from the enemy aimed at. A
//               crate in the box beats the ship already locked and the non-hostile ones (#76: the locked enemy kept the
//               tractor off its own container); a new hostile ship still comes first. The hold is its own option
//               (Settings.KeepEnemyLock, on by default; players asked for the two apart): off, the priority alone, so a
//               neutral ship can be scanned while an enemy is locked. Rules in TargetLockRules.
//               Remake, Unlock target (GameControls.UnlockTarget, U; a tap on the lock plate): the lock is dropped (the
//               missiles homing on it fly straight on: WeaponSystem.HomingLock reads the lock) and that ship is no candidate
//               again until it has left the crosshair box, so the next lock can be any other ship. The original has no unlock.
//   salvage     a crate in the box: ring after 500 ms, locked after the tractor beam's attr 24 (TractorBeam::update);
//               without a tractor beam "No tractor beam." (540). The beam (projectile_068..070 / v_194) pulls the crate at
//               10 u/ms, sound 0 loops; within 400 units it is captured (sound 4): the first non-empty cargo entry, capped
//               to the free cargo (at least 1) -> "<n>t <item>" or "Cargo hold is full." (322). Remake (#176): with no
//               room the original's crate was gone, its loot lost; now nothing is taken, the crate stays in space (not
//               locked again while it stays the one in the box), and what doesn't fit of a crate stays in it (single
//               player: in a session the rest is lost as before, the other players' copies keep the spawn's loot) and the auto modes and extra beams leave crates alone
//               while the hold is full (a mod blueprint's data crate needs no room); a living ship's steal takes nothing.
//               Modified (a player's report, 2026-11-09): with the hold full a crate / steal lock isn't pulled at all ("Cargo
//               hold is full." at the lock, the lock dropped), and a crate on a beam is let go when the hold fills.
//   steal       an EMP-disabled ship with cargo (KIPlayer+0x20) in the box is a salvage candidate, not a ship lock: the
//               same ring and tractor lock time; locked, TractorBeam::update makes a container of its cargo at the ship
//               (createCrate(0)) and pulls that; captureCrate takes rnd(amount) of its first entry (at least 1, capped to
//               the free cargo), Standing::applyStealCargo (delict 2), a friend's cargo sets Level::stealFriendCargo; the
//               beam lets go when the ship dies (TractorBeam: !Player::isActive). Multiplayer: another game's NPC (a NetProxy
//               in Target.NetShips) is a steal candidate the same way (Target.NetStealable: disabled with cargo, its first
//               entry published by its owner): the crate is made here and the capture's units leave the owner's ship
//               (Target.RemoteSteal); it was a ship lock candidate, so only the orbit's authority could steal (#Discord
//               2026-10-21)
//   auto modes  Radar::Radar from the beam's attr 23: 1 (AB-3 Kingfisher) the first crate on screen is salvaged at once, 2
//               (AB-4 Octopus) any crate, even off screen and on the autopilot; only dead cargo (crates), never ships
//   remake      (for mods) a tractor beam with attr 122 "tractorTargets" N >= 2 also pulls up to N - 1 more crates by itself,
//               the nearest within the shared attr 123 "tractorRange" (default 30000 units for multi-grab), on screen or not, each on a beam
//               of its own (like the transfusion beams' attr 55 slots): no salvage lock, no scanner needed, and the lock stays
//               free for ships (the manual salvage, a steal or an auto mode still has the first beam; with none running the
//               extra beams take all N). Not in the turret view; a crate only while the hold has room. The
//               beam's look is its item's look (a mod's tractor beam draws its base's beam).
//               Remake (a modder's request, 2026-11-02): attr 137 "tractorNoLock" 1: the scanner never locks a crate (the
//               ship lock is never taken from it), every beam picks crates by itself as the extra ones do (one beam too);
//               an EMP-disabled ship is still locked for a steal at the beam's lock time. Attr 136 (items.json
//               "tractorColor", 0x1000000 | rgb): the beams tinted that colour (ModWeapons.Tint, as a weapon fx's "color").
//   readout     a scanner with attr 31 = 1 (Ecoscan / Proscan / Ultrascan, Radar+0x1a5): a new ship lock within 24000 units
//               per axis shows the ship's first cargo entry like a pickup ("<n>t <item>", Hud::catchCargo), or "Nothing to
//               salvage." (542, HUD event 0x16) when it has no cargo list; nothing when every entry is empty. Remake: the
//               readout is white (a capture is green).
//               Remake mods (a Discord suggestion, 2026-11-14): a scanner's attr 31 = 2 reads the whole hold ("5t Gold, 2t
//               Iron"); attr 141 "scanHitpoints" adds the ship's shield / armor / hull, attr 142 "scanWeapons" its guns, all
//               on one readout line (ScanReadout); attr 140 "scanShip" names its hull on the lock plate (CombatView). Every
//               completed ship lock is a scan: the events' and quests' "on scanned" (SpaceHooks.ShipScanned).

using System;
using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.World;
using UnityEngine;

namespace GoF2Remake.Flight
{
    public class CombatRadar : MonoBehaviour
    {
        static float CrosshairDistanceMeters => Modding.ModShipView.CrosshairMeters;   // 22000 units; a mod ship's own
        const float M = 0.05f, CaptureUnits = 400f, SalvageRingDelay = 500f;
        /// <summary>Remake-only tractor beam attributes (Modding.ItemStats "tractorTargets" / "tractorRange").</summary>
        public const int TractorTargetsAttr = 122, TractorRangeAttr = 123, MaxTractorTargets = 8, TractorColorAttr = 136, TractorNoLockAttr = 137;
        public const float DefaultTractorRangeUnits = 30000f;
        public const int TractorPullSpeedAttr = Modding.ItemStats.TractorPullSpeedAttr, DefaultTractorPullSpeed = 500;

        public bool HasScanner { get; private set; }
        /// <summary>Remake mods: the scanner names a locked ship's hull on the plate (attr 140 "scanShip").</summary>
        public bool ShipScan { get; private set; }
        public const int ScanShipAttr = 140, ScanHitpointsAttr = 141, ScanWeaponsAttr = 142, ScannerRangeAttr = Modding.ItemStats.ScannerRangeAttr, ScanLeadAttr = Modding.ItemStats.ScanLeadAttr;

        /// <summary>Mod opt-in only: stock scanners and absent/zero scanLead attributes do not show PIPs.</summary>
        public bool ScanLead { get; private set; }

        public static bool ScannerHasLead(ItemData scanner) => scanner != null && scanner.HasAttr(ScanLeadAttr) && scanner.Attr(ScanLeadAttr) > 0;

        public WeaponSystem LeadWeapons => ScanLead && weapons != null && !weapons.TurretView && !weapons.PrimaryBlocked &&
            nav != null && !nav.Paused && !nav.MenuOpen && !nav.Conversation && !nav.RadarOff && !nav.Jumping ? weapons : null;

        /// <summary>Maximum detection range in game units. Zero keeps the original unlimited range.</summary>
        public int ScannerRangeUnits { get; private set; }

        static readonly Dictionary<string, int> detectionPercent = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        static readonly Dictionary<string, int> npcRanges = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Opt-in NPC sensor baseline: 240000 game units = 12 km. Vanilla AI and weapons keep their original ranges.</summary>
        public const int DefaultNpcScannerRangeUnits = 240000;

        static int generatorDetectionPercent = 80;

        static Database sensorDatabase;

        static bool npcSensors;

        static CombatRadar localRadar;


        static void ConfigureSensors(Database database, bool refresh = false)
        {
            if (!refresh && object.ReferenceEquals(sensorDatabase, database)) return;
            sensorDatabase = database;
            detectionPercent.Clear();
            npcRanges.Clear();
            detectionPercent[Modding.ShipClassRules.StealthFighter] = 50;
            detectionPercent[Modding.ShipClassRules.StealthBomber] = 60;
            generatorDetectionPercent = 80;
            npcSensors = false;
            foreach (var mod in Modding.ModManager.Active)
                if (mod != null && !mod.IsBase && mod.Manifest != null)
                {
                    var m = mod.Manifest;
                    foreach (var pair in m.scannerClassDetectionPercent) detectionPercent[pair.Key] = pair.Value;
                    foreach (var pair in m.npcScannerRangeUnits) npcRanges[pair.Key] = pair.Value;
                    if (m.scannerGeneratorDetectionPercent >= 0) generatorDetectionPercent = m.scannerGeneratorDetectionPercent;
                    npcSensors |= m.npcScannerDetection || m.npcScannerRangeUnits.Count > 0;
                }
        }


        public static bool NpcSensorsEnabled(Database database)
        {
            ConfigureSensors(database);
            return npcSensors;
        }


        /// <summary>Explicit scripted detection ranges take precedence over class defaults.</summary>
        public static float NpcSensorRange(Database database, int shipIndex, float explicitRange, float fallback)
        {
            ConfigureSensors(database);
            if (explicitRange >= 0f) return explicitRange;
            var cls = shipIndex >= 0 && database != null ? Modding.ShipClassRules.ClassOf(database.Ship(shipIndex)) : null;
            return cls != null && npcRanges.TryGetValue(cls, out int range) ? range : fallback;
        }


        public static bool PlayerDetects(Target target) => localRadar == null || localRadar.Detects(target);


        public static bool DetectsFrom(Database database, Vector3 origin, float rangeUnits, Target target)
        {
            if (target == null) return false;
            if (rangeUnits <= 0f) return false;
            ConfigureSensors(database);
            int index = target.netShipIndex >= 0 ? target.netShipIndex : target.isPlayer ? Session.ShipIndex : target.shipType;
            return DetectsShipAtDistance(database, (target.transform.position - origin).sqrMagnitude, rangeUnits, index, target.passiveStealthGenerator);
        }


        public static bool DetectsShipAtDistance(Database database, float distanceSquared, float rangeUnits, int index, bool generator)
        {
            if (rangeUnits <= 0f) return false;
            ConfigureSensors(database);
            int percent = 100;
            string cls = null;
            if (index >= 0 && database != null)
            {
                cls = Modding.ShipClassRules.ClassOf(database.Ship(index));
                if (cls != null && detectionPercent.TryGetValue(cls, out int configured)) percent = configured;
                if (!generator && !DedicatedStealth(cls)) generator = database.IntegratedCloak(index) >= 0;
            }
            percent = EffectiveDetectionPercent(cls, percent, generator, generatorDetectionPercent);
            float reach = rangeUnits * M * (percent / 100f);
            return distanceSquared <= reach * reach;
        }


        public static bool DedicatedStealth(string cls) =>
            string.Equals(cls, Modding.ShipClassRules.StealthFighter, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(cls, Modding.ShipClassRules.StealthBomber, StringComparison.OrdinalIgnoreCase);


        /// <summary>Stealth hulls use their built-in signature without stacking an equipment reduction.</summary>
        public static int EffectiveDetectionPercent(string cls, int classPercent, bool generator, int generatorPercent)
        {
            if (!generator || DedicatedStealth(cls)) return classPercent;
            return Mathf.Max(1, Mathf.RoundToInt(classPercent * Mathf.Clamp(generatorPercent, 1, 100) / 100f));
        }


        public static bool WithinScannerRange(float distanceSquaredMeters, int rangeUnits, int targetPercent = 100)
        {
            if (rangeUnits <= 0) return true;
            float reach = rangeUnits * M * (targetPercent / 100f);
            return distanceSquaredMeters <= reach * reach;
        }


        /// <summary>Range for unclassified objects and manual crate detection, measured from the observing ship, not the camera.</summary>
        public bool DetectsPosition(Vector3 position) => WithinScannerRange((position - transform.position).sqrMagnitude, ScannerRangeUnits);


        /// <summary>One shared rule for visible markers and acquisition/retention of a ship lock.</summary>
        public bool Detects(Target target)
        {
            return target != null && (ScannerRangeUnits <= 0 || DetectsFrom(db, transform.position, ScannerRangeUnits, target));
        }
        /// <summary>The lock candidate: a Target (ship) or null.</summary>
        public Target Candidate { get; private set; }
        public Crate CrateCandidate { get; private set; }
        /// <summary>An EMP-disabled ship with cargo in the box (the steal): a traffic ship's Target or, in multiplayer, another
        /// game's NPC (NetProxy, Target.NetStealable).</summary>
        public Target StealCandidate { get; private set; }
        /// <summary>The sticky ship lock.</summary>
        public Target Locked { get; private set; }
        public Crate Salvaging { get; private set; }
        /// <summary>Lock ring frame 0..23, -1 = none.</summary>
        public int LockFrame { get; private set; } = -1;
        /// <summary>A ship or crate candidate exists (blocks the asteroid lock, Navigation.ShipLockActive).</summary>
        public bool Busy => Candidate != null || CrateCandidate != null || StealCandidate != null || cloudCandidate >= 0;
        /// <summary>The ship let go by Unlock: no candidate until it leaves the crosshair box (TargetLockRules).</summary>
        public Target Released { get; private set; }

        /// <summary>Remake: Unlock target. Drops the ship lock; that ship isn't locked again until it has left the crosshair
        /// box. False when no ship was locked.</summary>
        public bool Unlock()
        {
            if (Locked == null) return false;
            Released = Locked;
            Locked = null;
            if (Candidate == Released) { Candidate = null; timer = 0f; }
            if (weapons != null) weapons.LockTarget = null;
            return true;
        }

        /// <summary>Yield a sticky station scan to the mining lock. The target plate, candidate and weapon lock all belong
        /// to the asteroid choice from this point until a new ship is deliberately scanned.</summary>
        public void ClearForAsteroid()
        {
            Locked = Candidate = null;
            CrateCandidate = null;
            StealCandidate = null;
            LockFrame = -1;
            timer = 0f;
            if (weapons != null) weapons.LockTarget = null;
            Publish();
        }
        public event Action<string, int, HudMessageKind> Message;   // text, colour (0 white, 1 red, 2 green), kind

        /// <summary>A HUD message of the level's own (SpaceLevel), through the same plate.</summary>
        public void Say(string text, int colour = 0) => Message?.Invoke(text, colour, HudMessageKind.Normal);

        Database db;
        ShipController ship;
        Navigation nav;
        static Target DockingTargetOf(Navigation.Target t) =>
            t != null && t.kind == Navigation.Kind.DockingTarget && t.dockingShip != null ? t.dockingShip.Target : null;
        Mining mining;
        WeaponSystem weapons;
        FreeLookCamera freeLook;
        PlayerHealth health;
        Traffic traffic;
        CombatAssets assets;
        AudioSource sfx, beamLoop;
        int lockTimeMs = 8000, tractorItem = -1, tractorLockMs, tractorMode;
        int cargoSpoofPenetration;
        int cargoScan;   // attr 31: 0 none, 1 the first cargo entry (the original), 2 the whole hold (remake mods)
        bool hitpointScan, weaponScan, classScan;
        float timer;
        bool noTractorShown;
        // Remake (#45, like Mining's "No drill installed."): salvage refused for want of a tractor beam; ignored until it leaves
        // the crosshair box.
        readonly System.Collections.Generic.HashSet<Crate> refusedCrates = new();
        Crate warnedDistantCrate;
        Target refusedSteal;
        Transform beam;
        GameObject beamPrefab;
        float beamLength = M;
        // Remake (tractorTargets): the crates the extra beams pull, each with its own beam.
        sealed class Pull { public Crate crate; public Transform beam; }
        readonly System.Collections.Generic.List<Pull> extra = new System.Collections.Generic.List<Pull>();
        int tractorTargets = 1;
        float tractorRangeSquared = float.PositiveInfinity;
        int tractorPullSpeed = DefaultTractorPullSpeed;
        bool tractorNoLock;
        Color? beamColor;
        /// <summary>The crates the extra beams pull now (tractorTargets).</summary>
        public int ExtraPulls => extra.Count;
        // The lock loop's and AutoSalvage's screen points, projected at once (a Burst job in fleet battles); AutoSalvage's crates.
        readonly RadarProjection projection = new RadarProjection();
        readonly List<Crate> autoCrates = new List<Crate>();

        /// <summary>The orbit's gas clouds (SpaceLevel; null without): the spectral filters' lock and markers.</summary>
        [System.NonSerialized] public GasCloudField Clouds;
        /// <summary>Spectral filter (sort 33) attr 57: live gas clouds are lock targets with markers (ST-X, Omega); attr 58:
        /// also their marker off screen on the radar ellipse (Omega).</summary>
        public bool CloudRadar { get; private set; }
        public bool CloudOffScreen { get; private set; }
        /// <summary>The gas cloud locked (GasCloudField index, -1 = none): Radar+0x38, held only while it is in the box.</summary>
        public int LockedCloud { get; private set; } = -1;
        int cloudCandidate = -1;
        float cloudTimer;

        public void Setup(Database database, ShipController controller, Navigation navigation, Mining miningSystem,
                          WeaponSystem weaponSystem, PlayerHealth playerHealth, Traffic trafficManager)
        {
            db = database;
            ship = controller;
            nav = navigation;
            mining = miningSystem;
            weapons = weaponSystem;
            freeLook = GetComponent<FreeLookCamera>();
            health = playerHealth;
            traffic = trafficManager;
            assets = CombatAssets.Load();
            var scanner = Shop.FirstMounted(db, 17);
            HasScanner = scanner != null;
            ScanLead = ScannerHasLead(scanner);
            ScannerRangeUnits = scanner != null ? Mathf.Max(0, scanner.Attr(ScannerRangeAttr)) : 0;
            ConfigureSensors(db, true);
            localRadar = this;
            lockTimeMs = scanner != null && scanner.HasAttr(29) ? scanner.Attr(29) : 8000;
            lockTimeMs = Mathf.RoundToInt(lockTimeMs * Career.Less(Perk.FastLock));   // remake: the career's Fast Lock
            lockTimeMs = Cheats.LockMs(lockTimeMs);
            cargoSpoofPenetration = CargoSpoof.PenetrationOf(scanner);
            cargoScan = scanner != null ? Mathf.Clamp(scanner.Attr(31), 0, 2) : 0;
            ShipScan = scanner != null && scanner.Attr(ScanShipAttr) == 1;
            hitpointScan = scanner != null && scanner.Attr(ScanHitpointsAttr) == 1;
            weaponScan = scanner != null && scanner.Attr(ScanWeaponsAttr) == 1;
            classScan = scanner != null && scanner.Attr(GoF2Remake.Modding.ShipClassRules.ScanClassAttr) == 1;   // remake mods (ShipClassRules)
            var filter = Shop.FirstMounted(db, 33);
            CloudRadar = filter != null && filter.Attr(57) == 1;
            CloudOffScreen = filter != null && filter.Attr(58) == 1;
            var tractor = Shop.FirstMounted(db, 13);
            if (tractor != null)
            {
                tractorItem = tractor.index;
                tractorLockMs = tractor.Attr(24);
                tractorMode = tractor.Attr(23);
                tractorTargets = TractorTargets(tractor);
                float range = TractorRangeMeters(tractor);
                tractorRangeSquared = range > 0f ? range * range : float.PositiveInfinity;
                tractorPullSpeed = TractorPullSpeed(tractor);
                tractorNoLock = tractor.Attr(TractorNoLockAttr) == 1;
                beamColor = BeamColor(tractor);
            }
            sfx = gameObject.AddComponent<AudioSource>();
            sfx.playOnAwake = false;
            beamLoop = gameObject.AddComponent<AudioSource>();
            beamLoop.playOnAwake = false;
            beamLoop.loop = true;
            beamLoop.clip = GoF2Remake.Modding.ModSounds.Get(assets != null ? assets.tractorLoop : null);
            beamPrefab = assets != null && tractor != null ? assets.Tractor(tractor.Look) : null;   // a mod's beam: its base's look
            beam = MakeBeam();
            if (beam != null)
            {
                // The mesh is +-250 units wide and 1 unit (0.05 m) long.
                beamLength = 0f;
                foreach (var mf in beam.GetComponentsInChildren<MeshFilter>()) if (mf.sharedMesh != null) beamLength = Mathf.Max(beamLength, mf.sharedMesh.bounds.size.z);
                if (beamLength <= 0f) beamLength = M;
            }
        }


        /// <summary>The tractor beam's configured reach in game units, or zero without a beam.</summary>
        public static float TractorReachUnits(ItemData tractor) =>
            tractor == null ? 0 : Mathf.Max(0, tractor.Attr(TractorRangeAttr, (int)DefaultTractorRangeUnits));

        /// <summary>The tractor beam's crate count (attr 122, 1..MaxTractorTargets; 1 = the original's one beam).</summary>
        public static int TractorTargets(ItemData tractor) =>
            tractor == null ? 0 : Mathf.Clamp(tractor.Attr(TractorTargetsAttr, 1), 1, MaxTractorTargets);

        /// <summary>Cargo pull speed in metres per second, shared by the main beam and all automatic beams.</summary>
        public static int TractorPullSpeed(ItemData tractor) =>
            Mathf.Max(1, tractor.Attr(TractorPullSpeedAttr, DefaultTractorPullSpeed));

        public static int TractorRangeUnits(ItemData tractor) => Mathf.Max(0, tractor.Attr(TractorRangeAttr,
            TractorTargets(tractor) > 1 || tractor.Attr(TractorNoLockAttr) == 1 ? (int)DefaultTractorRangeUnits : 0));

        public static float TractorRangeMeters(ItemData tractor) => TractorRangeUnits(tractor) * M;

        /// <summary>The beam's colour (attr 136, items.json "tractorColor"), null = its texture's own.</summary>
        public static Color? BeamColor(ItemData tractor)
        {
            int v = tractor != null ? tractor.Attr(TractorColorAttr) : 0;
            if ((v & 0x1000000) == 0) return null;
            return new Color(((v >> 16) & 255) / 255f, ((v >> 8) & 255) / 255f, (v & 255) / 255f, 1f);
        }

        Transform MakeBeam()
        {
            if (beamPrefab == null) return null;
            var go = Instantiate(beamPrefab);
            go.name = "Tractor beam";
            if (beamColor is Color tint) GoF2Remake.Modding.ModWeapons.Tint(go, tint);
            GunRig.StripForFx(go);
            GunRig.EnableFades(go);   // its keys pulse the width 1..1.5 and the `extra` opacity 25..50 %
            go.SetActive(false);
            return go.transform;
        }

        void OnDestroy()
        {
            if (localRadar == this) localRadar = null;
            if (beam != null) Destroy(beam.gameObject);
            for (int i = extra.Count - 1; i >= 0; i--) ReleaseExtra(i);
            projection.Dispose();
        }

        void Update() => UpdateRadar(Time.deltaTime * 1000f);

        void UpdateRadar(float dtMs)
        {
            // KIPlayer::isDying / isDead clear the ship lock (+4); a jumper flying off (KIPlayer::setDead) counts too: the
            // remake only switches it off, hull intact, and its "<race> 100%" plate stayed with no ship (#28).
            // Remake: a ship gone off the lock (another player cloaking, a hidden proxy) loses a lock already held too; the
            // missiles homing on it lose theirs for good (Gun).
            if (Locked != null && (!Locked.Alive || !Locked.gameObject.activeInHierarchy || Locked.untargetable || Locked.cloaked || !Detects(Locked))) Locked = null;
            if (RadarJam.Active) Locked = null;   // remake: a boss's radar jammer (the scanner holds nothing)
            // Modified: the ship marked as the docking target (a Supernova freighter, NpcShip.ShipMarker) drops its ship lock:
            // the docking target's marker takes over (a player's comparison with the original: its reticle stayed).
            if (Locked != null && nav != null && (DockingTargetOf(nav.Locked) == Locked || DockingTargetOf(nav.AutopilotTarget) == Locked)) Locked = null;
            if (weapons != null) weapons.LockTarget = Locked;
            // PlayerEgo::isInTurretMode: the turret view neither locks ships nor keeps the tractor beam pulling.
            bool turretView = weapons != null && weapons.TurretView;
            if (turretView && Salvaging != null) { Salvaging.CancelPull(); Salvaging = null; }
            UpdateSalvage(dtMs);
            UpdateExtraBeams(dtMs, !turretView && health != null && !health.Dead && nav != null && !nav.Jumping,
                             nav != null && !nav.Paused && !nav.Conversation && !nav.MenuOpen && !nav.RadarOff);
            // MGame::OnRender2D: no Radar::draw in a cutscene or the fly-in, so no ship / crate / cloud lock (nor its sound).
            if (!HasScanner || health == null || health.Dead || nav == null || nav.Paused || nav.Conversation || nav.MenuOpen || turretView || nav.RadarOff) { Candidate = null; CrateCandidate = null; StealCandidate = null; warnedDistantCrate = null; LockFrame = -1; UpdateCloudLock(-1, 0f); Publish(); return; }
            // Radar+0x1ab (AB-4): any crate, wherever it is, even on the autopilot.
            if (tractorMode == 2 && Salvaging == null && !nav.Jumping) AutoSalvage(Camera.main, false);

            // Radar::draw 0x156900: the ship lock runs unless docking to an asteroid (the approach and mining); a locked
            // asteroid (+0xc) doesn't stop it: a ship in the box wins and the asteroid lock waits (Navigation.ShipLockActive).
            // Remake (a player's request, 2026-10-15: an AB-4 beam kept the lasers from ever locking): with the smart lock
            // a pulling tractor beam no longer stops the ship lock; only crate, steal and cloud locks wait for it.
            bool oreOwnsTarget = GoF2Remake.Data.Story.AllowsManualAsteroidTargeting && mining != null
                                 && (mining.Candidate != null || mining.Locked != null);
            bool blocked = nav.Autopilot || nav.Jumping || nav.HyperArriving || nav.LandmarkLocked || oreOwnsTarget || (Salvaging != null && Settings.OriginalTargetLock)
                           || (mining != null && mining.State != Mining.Phase.Idle);
            if (oreOwnsTarget && Locked != null) ClearForAsteroid();
            Target best = null;
            Crate bestCrate = null, distantCrate = null;
            Target bestSteal = null;
            int bestCloud = -1;
            var cam = Camera.main;
            // Radar+0x1aa (AB-3): the first crate on screen, no box and no lock time.
            if (!blocked && cam != null && tractorMode == 1 && Salvaging == null) AutoSalvage(cam, true);
            if (!blocked && cam != null)
            {
                // (Remake free look, #302: the middle of the view in free look; else the ship's crosshair, as the original)
                bool cameraTargeting = GoF2Remake.Modding.ModShipView.FreeLookTargeting(db?.Ship(Session.ShipIndex), Settings.RemakeFreeLook);
                var offset = Modding.ModShipView.CrosshairOffset(db?.Ship(Session.ShipIndex), freeLook != null && freeLook.FirstPersonActive);
                var c = LockCrosshairPoint(cam, transform, cameraTargeting && freeLook != null && freeLook.FreeLookActive, offset);
                // Mouse steering carries the crosshair, and the lock box with it (Radar::draw reads PlayerEgo::crosshairPos);
                // mouse aim's reticle too (EVERSPACE 2's SearchTargetToLock takes the crosshair's direction).
                if (ship != null && (ship.MouseCrosshairActive || ship.MouseAimActive)) c = cam.WorldToScreenPoint(ship.CrosshairWorldPoint(cam, Vector3.zero));
                bool eyeTargeting = GoF2Remake.Data.Settings.VrTargetWithEyes && GoF2Remake.Data.VrFlags.Enabled
                                    && GoF2Remake.Data.VrFlags.GazeTracked;
                if (eyeTargeting)
                    c = cam.WorldToScreenPoint(GoF2Remake.Data.VrFlags.GazeRay.GetPoint(100f));
                var view = new ScreenView(cam);
                float box = eyeTargeting
                    ? Mathf.Tan(GoF2Remake.Data.Settings.EyeAimConeDegrees * Mathf.Deg2Rad) * view.Height
                      / (2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad))
                    : view.Width / 16f;
                float bestD = float.MaxValue, stealD = float.MaxValue;
                if (c.z > 0f)
                {
                    // Remake: the smarter lock (see the header): hostile first, then the nearest to the crosshair; no
                    // non-hostile candidate while a hostile ship is locked.
                    bool smart = !Settings.OriginalTargetLock;
                    bool keepHostile = TargetLockRules.HoldsEnemy(smart, Settings.KeepEnemyLock, Locked != null && Locked.Alive && Locked.hostileToPlayer);
                    // Unlock target: the ship let go stays out until it leaves the box.
                    if (Released != null && !TargetLockRules.StillReleased(Released.Alive && Released.isActiveAndEnabled, InBox(view, c, box, Released.transform.position, out _))) Released = null;
                    // Every candidate's screen point at once, in the loops' order (RadarProjection: a Burst job from 32 on); an
                    // object every loop below passes over anyway gets a slot that is never on the screen.
                    projection.Clear();
                    var radarObjects = Target.RadarObjects;
                    foreach (var o in radarObjects)
                        if (o != null && o.Alive && !o.untargetable) projection.Add(o.transform.position); else projection.Skip();
                    int trafficAt = projection.Count;
                    var ships = traffic != null ? traffic.Ships : null;
                    if (ships != null)
                        foreach (var s in ships)
                            if (!s.Gone && !s.Hidden && !s.RadarHidden) projection.Add(s.transform.position); else projection.Skip();
                    int netAt = projection.Count;
                    var netShips = Target.NetShips;
                    foreach (var o in netShips)
                        if (o != null && o.Alive && !o.untargetable && !World.HyperJump.HiddenOnArrival(o.transform.position)) projection.Add(o.transform.position); else projection.Skip();
                    int crateAt = projection.Count;
                    var crates = Crate.All;
                    if (!tractorNoLock)
                        foreach (var cr in crates)
                            if (cr != null && !cr.pulled && !cr.claimedByOther) projection.Add(cr.transform.position); else projection.Skip();
                    int cloudAt = projection.Count;
                    if (CloudRadar && Clouds != null)
                        for (int i = 0; i < Clouds.Count; i++)
                            if (Clouds.IsLive(i)) projection.Add(Clouds.PositionOf(i)); else projection.Skip();
                    projection.Project(view);
                    bool Box(int slot, out Vector3 p) => projection.OnScreen(slot, out p) && InBox(c, box, p);
                    if (refusedCrates.Count > 0)
                        refusedCrates.RemoveWhere(crate =>
                        {
                            int index = crates.IndexOf(crate);
                            return tractorNoLock || crate == null || index < 0 || !Box(crateAt + index, out _);
                        });
                    float bestScore = float.MaxValue;
                    bool StealingFrom(Target t) => Salvaging != null && (Salvaging.stolenFromRemote == t || (Salvaging.stolenFrom != null && Salvaging.stolenFrom.Target == t));
                    bool Better(Target t, Vector3 p)   // p: t's screen point, from InBox
                    {
                        if (!TargetLockRules.Eligible(keepHostile, t.hostileToPlayer, t == Released)) return false;
                        float score = TargetLockRules.Score(p.x - c.x, p.y - c.y, t.hostileToPlayer);
                        if (score >= bestScore) return false;
                        bestScore = score;
                        return true;
                    }
                    // PlayerJunk objects: Level::createMission (Junk removal) puts them in the ship list before the pirates,
                    // so the first in the box is the junk, not a ship behind it (#28).
                    for (int i = 0; i < radarObjects.Count; i++)
                    {
                        var o = radarObjects[i];
                        if (o != null && o.Alive && !o.untargetable && o != Released && Detects(o) && Box(i, out var pj))
                        {
                            if (!smart) { best = o; break; }
                            if (Better(o, pj)) best = o;
                        }
                    }
                    // The ship loop skips inactive players (Player::isActive): no lock on a sleeper, which has no marker.
                    if (ships != null)
                        for (int i = 0; i < ships.Count; i++)
                        {
                            var s = ships[i];
                            // Radar::draw: a fighter dying with cargo (KIPlayer+0x48) is salvage until it explodes.
                            if (s.DyingWithCargo && !s.Gone && !s.Hidden && !s.RadarHidden)
                            {
                                if (Detects(s.Target) && WithinTractorRange(s.transform.position) && Box(trafficAt + i, out var pd) && pd.z < stealD) { stealD = pd.z; bestSteal = s.Target; }
                                continue;
                            }
                            // KIPlayer untargetable (a Rhino's / Myfft's turret, Level::createFighterTurrets): no lock; it was
                            // locked, dropped and locked again every frame, so the Rhino under it couldn't be scanned.
                            if (s.Gone || !s.Target.Alive || s.Hidden || s.RadarHidden || s.DockingOnly || s.Asleep || s.Target.untargetable) continue;
                            if (!Detects(s.Target) || !Box(trafficAt + i, out var ps)) continue;
                            float d = ps.z;
                            // KIPlayer+0x20: a disabled ship with cargo is salvage (it wins over the ship locks).
                            if (s.Hp.empDisabled && s.HasCargo) { if (d < stealD && WithinTractorRange(s.transform.position) && !StealingFrom(s.Target)) { stealD = d; bestSteal = s.Target; } }
                            else if (smart) { if (Better(s.Target, ps)) best = s.Target; }
                            else if (best == null && s.Target != Released) best = s.Target;   // Radar::draw: the first ship of the list in the box
                        }
                    // Multiplayer: the other players and the host's ships (on a client), after the traffic's. Another game's
                    // EMP-disabled NPC with cargo is a steal like a traffic ship (it was a ship lock candidate here, so only
                    // the player whose game ran the orbit's NPCs could steal: Discord report 2026-10-21).
                    for (int i = 0; i < netShips.Count; i++)
                    {
                        var o = netShips[i];
                        if (o == null || !o.Alive || o.untargetable || !Detects(o) || !Box(netAt + i, out var pn)) continue;
                        float dn = pn.z;
                        if (o.NetStealable) { if (dn < stealD && WithinTractorRange(o.transform.position) && !StealingFrom(o)) { stealD = dn; bestSteal = o; } continue; }
                        if (bestSteal != null || o == Released) continue;
                        if (!smart) { if (best == null) best = o; continue; }   // the first in the list, after the traffic's
                        if (Better(o, pn)) best = o;
                    }
                    if (Salvaging != null) bestSteal = null;   // the beam is busy (the smart lock locks ships meanwhile)
                    if (bestSteal != null) best = null;
                    // Remake, the smarter lock (#76): a crate in the box also beats the ship already locked (that lock stays,
                    // there is nothing to lock) and a non-hostile one; only a new hostile ship still comes first. Before, the
                    // locked enemy, usually in the box beside the container it dropped, kept the tractor beam off it.
                    bool crateFirst = smart && (best == null || best == Locked || !best.hostileToPlayer);
                    // tractorNoLock: crates are the beams' own business, never a lock (the ship lock stays free).
                    if ((best == null || crateFirst) && bestSteal == null && !tractorNoLock && Salvaging == null)
                    {
                        bestD = float.MaxValue;
                        float distantDepth = float.MaxValue;
                        for (int i = 0; i < crates.Count; i++)
                        {
                            var cr = crates[i];
                            if (cr == null || refusedCrates.Contains(cr) || cr == Salvaging || cr.pulled || cr.claimedByOther || !DetectsPosition(cr.transform.position) || !Box(crateAt + i, out var pc)) continue;
                            if (WithinTractorRange(cr.transform.position))
                            {
                                if (pc.z < bestD) { bestD = pc.z; bestCrate = cr; }
                            }
                            else if (tractorMode == 0 && pc.z < distantDepth)
                            {
                                distantDepth = pc.z;
                                distantCrate = cr;
                            }
                        }
                        if (bestCrate != null) best = null;
                    }
                    // Radar::draw 0x1570ec, a spectral filter with attr 57: a live gas cloud in the box is a lock candidate
                    // (Radar+0x3c) when nothing else is.
                    if (CloudRadar && Clouds != null && best == null && bestCrate == null && bestSteal == null && Salvaging == null)
                    {
                        float cd = float.MaxValue;
                        for (int i = 0; i < Clouds.Count; i++)
                            if (Clouds.IsLive(i) && Box(cloudAt + i, out var pg) && pg.z < cd) { cd = pg.z; bestCloud = i; }
                    }
                }
            }
            // An out-of-range manual scan loses its lock immediately, without taking priority over a reachable target.
            if (bestCrate != null || best != null || bestSteal != null || bestCloud >= 0) distantCrate = null;
            if (distantCrate != null && distantCrate != warnedDistantCrate)
                Say(Localization.Extra("tractorCargoTooFar", "Cargo is too far."));
            warnedDistantCrate = distantCrate;

            if (bestSteal != null && bestSteal == refusedSteal) bestSteal = null; else refusedSteal = null;
            if (best != Candidate || bestCrate != CrateCandidate || bestSteal != StealCandidate)
            {
                Candidate = best; CrateCandidate = bestCrate; StealCandidate = bestSteal; timer = 0f; noTractorShown = false;
            }
            LockFrame = -1;
            if (Candidate != null)
            {
                timer += dtMs;
                // Radar::draw: the ring only while the candidate isn't the lock already.
                if (Candidate != Locked) LockFrame = Mathf.Min(23, (int)(23f * timer / Mathf.Max(1, lockTimeMs)));
                if (timer > lockTimeMs && Locked != Candidate)
                {
                    Locked = Candidate;
                    if (weapons != null) weapons.LockTarget = Locked;
                    if (assets != null && assets.targetLock != null) sfx.PlayOneShot(GoF2Remake.Modding.ModSounds.Get(assets.targetLock), Settings.SfxVolume);
                    Haptics.Play(Haptics.TargetLock);   // remake
                    ReadShip(Locked);
                    GoF2Remake.World.SpaceHooks.ShipScanned?.Invoke(Session.StationIndex, Locked);   // remake: "on scanned"
                }
            }
            else if (CrateCandidate != null || StealCandidate != null)
            {
                timer += dtMs;
                int lt = Mathf.Max(tractorLockMs, (int)SalvageRingDelay + 1);
                if (timer > SalvageRingDelay) LockFrame = Mathf.Min(23, (int)(23f * (timer - SalvageRingDelay) / (lt - SalvageRingDelay)));
                if (timer > lt)
                {
                    if (tractorItem < 0)
                    {
                        // Radar::draw: 540 "No tractor beam."; remake: once, and the salvage lock is dropped (the ring goes)
                        // instead of staying full.
                        if (!noTractorShown) { noTractorShown = true; Message?.Invoke(Localization.Get(540), 0, HudMessageKind.Normal); }
                        refusedCrates.Add(CrateCandidate);
                        refusedSteal = StealCandidate;
                        CrateCandidate = null;
                        StealCandidate = null;
                        LockFrame = -1;
                    }
                    else if (Salvaging == null && Shop.FreeCargo(db) <= 0 && (StealCandidate != null || NeedsRoom(CrateCandidate)))
                    {
                        // Modified (a player's report): no room in the hold, no pull: the beam pulled the crate in only for
                        // "Cargo hold is full." at the ship. The message once (322) and the lock dropped, as without a beam.
                        if (!noTractorShown) { noTractorShown = true; Message?.Invoke(Localization.Get(322), 0, HudMessageKind.Normal); }
                        refusedCrates.Add(CrateCandidate);
                        refusedSteal = StealCandidate;
                        CrateCandidate = null;
                        StealCandidate = null;
                        LockFrame = -1;
                    }
                    else if (Salvaging == null)
                    {
                        var crate = CrateCandidate != null ? CrateCandidate : CreateStealCrate(StealCandidate);
                        if (crate != null) StartSalvage(crate);
                        CrateCandidate = null;
                        StealCandidate = null;
                    }
                }
            }
            UpdateCloudLock(bestCloud, dtMs);
            Publish();
        }

        /// <summary>Radar::draw's gas cloud lock: the candidate's timer runs while it stays in the box; past the scanner's lock
        /// time - 200 ms it is locked (sound 0x1a once), the ring filling from 500 ms and full while locked; it lets go as the
        /// cloud leaves the box or bursts. Only a display aid (Radar::getLockedGasCloud has no caller): the plate's "Gas cloud"
        /// (3236) and the distance under its marker (CombatView).</summary>
        void UpdateCloudLock(int cloud, float dtMs)
        {
            if (cloud < 0 || Candidate != null || CrateCandidate != null || StealCandidate != null)
            {
                cloudCandidate = -1; cloudTimer = 0f; LockedCloud = -1;
                return;
            }
            if (cloud != cloudCandidate) { cloudCandidate = cloud; cloudTimer = 0f; LockedCloud = -1; }
            cloudTimer += dtMs;
            int lt = Mathf.Max(501, lockTimeMs - 200);
            if (cloudTimer > lt && LockedCloud != cloud)
            {
                LockedCloud = cloud;
                if (assets != null && assets.targetLock != null) sfx.PlayOneShot(GoF2Remake.Modding.ModSounds.Get(assets.targetLock), Settings.SfxVolume);
                Haptics.Play(Haptics.TargetLock);
            }
            if (cloudTimer > SalvageRingDelay)
                LockFrame = LockedCloud == cloud ? 23 : Mathf.Min(23, (int)(23f * (cloudTimer - SalvageRingDelay) / (lt - SalvageRingDelay)));
        }

        /// <summary>Radar::draw on a new lock with Radar+0x1a5: the ship's first cargo entry. Its 24000-unit test (0x156916)
        /// is dx &lt; 24000 || dx &gt; -24000 || ..., always true, so it reads at any distance (the remake kept the box: a lock
        /// completed farther out, and sticky, never read the ship at all; "intermittently nothing"). Remake mods: the
        /// scanner's hitpoints, weapons and whole-hold readouts on the same line.</summary>
        void ReadShip(Target locked)
        {
            // remake: the Rite of the Senses reads the cargo too (at least the first entry, as the original's cargo scanner)
            int cargo = RiteSenses.Active ? Mathf.Max(cargoScan, 1) : cargoScan;
            if (locked == null || (cargo == 0 && !hitpointScan && !weaponScan && !classScan)) return;
            var ship = traffic != null ? traffic.Ships.Find(s => s != null && s.Target == locked) : null;
            // another player's ship (NetPlayer) and another game's NPC (NetProxy) carry their ship index in netShipIndex
            int index = locked.netShipIndex >= 0 ? locked.netShipIndex : locked.shipType;
            string classLabel = classScan && index >= 0 && db != null
                ? GoF2Remake.Modding.ShipClassRules.ClassLabel(db.Ship(index)) : null;
            // another player's hold as their game shows it to the others (NetPlayer: its first entry, or a spoofer's cover load)
            var hold = ship != null ? ship.CargoList : locked.netCargo;
            int cargoMode = ship != null || locked.netPilot ? cargo : 0;
            Hitpoints hp = hitpointScan ? locked.hitpoints : null;
            IReadOnlyList<int> guns = weaponScan && ship != null ? new[] { ship.GunItem, ship.SecondGunItem } : null;
            string text = ScanReadout(cargoMode, hold, hp, guns);
            if (!string.IsNullOrEmpty(classLabel))
            {
                string cls = Localization.Extra("scanShipClass", "Class: #C").Replace("#C", classLabel);
                text = string.IsNullOrEmpty(text) ? cls : cls + " · " + text;
            }
            if (text != null) Message?.Invoke(text, 0, HudMessageKind.Scan);
            if (ship == null && locked.netPilot && cargoMode > 0 && cargoSpoofPenetration > 0)
                GoF2Remake.World.SpaceHooks.InspectSpoofedCargo?.Invoke(locked, result =>
                {
                    if (Locked == locked && result != null)
                        Message?.Invoke(ScanReadout(1, new[] { result }, null, null), 0, HudMessageKind.Scan);
                });
        }

        /// <summary>The readout line of a new ship lock, its parts joined by " · ": the hitpoints ("Shield 40/80", "Armor ...",
        /// "Hull 300/300", only those the ship has), the weapons ('guns', -1 = an empty slot; null = not scanned) and the cargo
        /// (mode 1: the first entry, the original's; 2: every entry; none left: "Nothing to salvage." (542) without a cargo
        /// list, nothing when every entry is empty). Null = nothing to show.</summary>
        public static string ScanReadout(int cargoMode, IReadOnlyList<ItemStack> cargo, Hitpoints hp, IReadOnlyList<int> guns)
        {
            var parts = new List<string>();
            if (hp != null)
            {
                if (hp.maxShield > 0) parts.Add(string.Format(Localization.Extra("scanShield", "Shield {0}/{1}"), Mathf.CeilToInt(hp.shield), hp.maxShield));
                if (hp.maxArmor > 0) parts.Add(string.Format(Localization.Extra("scanArmor", "Armor {0}/{1}"), hp.armor, hp.maxArmor));
                parts.Add(string.Format(Localization.Extra("scanHull", "Hull {0}/{1}"), hp.hull, hp.maxHull));
            }
            if (guns != null)
            {
                var names = new List<string>();
                foreach (int g in guns)
                    if (g >= 0 && !names.Contains(GameNames.Item(g))) names.Add(GameNames.Item(g));
                parts.Add(names.Count > 0 ? string.Format(Localization.Extra("scanWeapons", "Weapons: {0}"), string.Join(", ", names))
                                          : Localization.Extra("scanUnarmed", "Unarmed"));
            }
            if (cargoMode > 0)
            {
                if (cargo == null || cargo.Count == 0) parts.Add(Localization.Get(542));
                else
                {
                    var held = new List<string>();
                    foreach (var c in cargo)
                    {
                        if (c.amount <= 0) continue;
                        held.Add($"{c.amount}t {GameNames.Item(c.item)}");
                        if (cargoMode == 1) break;
                    }
                    if (held.Count > 0) parts.Add(string.Join(", ", held));
                }
            }
            return parts.Count > 0 ? string.Join(" · ", parts) : null;
        }

        /// <summary>A ship's name as its lock plate gives it: its own, else its race's.</summary>
        public static string PlateName(Target t) =>
            t == null ? "" : !string.IsNullOrEmpty(t.displayName) ? t.displayName : GameNames.Race(t.race);

        /// <summary>TractorBeam::update's steal: KIPlayer::createCrate(0) at the ship, a container of its cargo, pulled at once:
        /// a traffic ship makes its own (NpcShip.CreateStealCrate); another game's NPC (multiplayer) one here holding its first
        /// cargo entry as published (NetProxy), the capture taking the stolen units off the owner's ship (Target.RemoteSteal).</summary>
        Crate CreateStealCrate(Target t)
        {
            if (t == null) return null;
            var npc = t.GetComponent<NpcShip>();
            if (npc != null) return npc.CreateStealCrate();
            if (!t.NetStealable) return null;
            var c = Crate.Spawn(t.transform.position, new[] { new ItemStack(t.netStealItem, t.netStealAmount) }, t.race, Crate.LookContainer);
            c.name = "Stolen cargo";
            c.stolenFromRemote = t;
            if (t.CollectFreight != null)
                c.CollectStationSalvage = room => { t.CollectFreight?.Invoke(room); Destroy(c.gameObject); };
            c.fromFriend = t.friendToPlayer;
            c.pulled = true;
            return c;
        }

        bool WithinTractorRange(Vector3 position) => (position - transform.position).sqrMagnitude < tractorRangeSquared;

        void StartSalvage(Crate crate)
        {
            int existing = extra.FindIndex(p => p.crate == crate);
            if (existing < 0) crate.PullStarted?.Invoke();
            else ReleaseExtra(existing, transfer: true);   // an extra beam had it: the lock's beam takes over
            while (extra.Count > 0 && extra.Count >= tractorTargets)
            {
                int farthest = 0;
                float distance = -1f;
                for (int i = 0; i < extra.Count; i++)
                {
                    var other = extra[i].crate;
                    if (other == null) { farthest = i; break; }
                    float d = (other.transform.position - transform.position).sqrMagnitude;
                    if (d > distance) { farthest = i; distance = d; }
                }
                ReleaseExtra(farthest);
            }
            Salvaging = crate;
            Salvaging.pulled = true;
            if (beamLoop.clip != null && !beamLoop.isPlaying) beamLoop.Play();
        }

        /// <summary>Remake (tractorTargets): the extra beams. Each pulls its crate in like the main beam and captures it; free
        /// beams take the nearest crates within reach ('pick': not paused, in a menu or a cutscene). 'keep' false (the turret
        /// view, death, a jump) lets them all go.</summary>
        void UpdateExtraBeams(float dtMs, bool keep, bool pick)
        {
            for (int i = extra.Count - 1; i >= 0; i--)
            {
                var p = extra[i];
                var c = p.crate;
                if (!keep || c == null || c.claimedByOther || c == Salvaging || !c.pulled) { ReleaseExtra(i); continue; }
                if (Shop.FreeCargo(db) <= 0 && NeedsRoom(c)) { ReleaseExtra(i); continue; }   // Modified: the hold filled, it's let go
                if (!PullIn(c, p.beam, dtMs) || c.captureBlocked) continue;
                extra.RemoveAt(i);
                if (p.beam != null) Destroy(p.beam.gameObject);
                Capture(c);
            }
            if (keep && pick && tractorItem >= 0 && (tractorTargets > 1 || tractorNoLock))
            {
                int free = tractorTargets - (Salvaging != null ? 1 : 0) - extra.Count;
                bool room = Shop.FreeCargo(db) > 0;
                while (free-- > 0)
                {
                    Crate pickCrate = null;
                    float best = tractorRangeSquared;
                    foreach (var cr in Crate.All)
                    {
                        if (cr == null || cr.pulled || cr == Salvaging || cr.Stolen || cr.jettisoned || cr.claimedByOther || !cr.HasLoot) continue;
                        if ((!room && NeedsRoom(cr)) || Skipped(cr)) continue;   // no room: it would only come back
                        float d = (cr.transform.position - transform.position).sqrMagnitude;
                        if (d < best) { best = d; pickCrate = cr; }
                    }
                    if (pickCrate == null) break;
                    pickCrate.PullStarted?.Invoke();   // multiplayer: the claim
                    pickCrate.pulled = true;
                    extra.Add(new Pull { crate = pickCrate, beam = MakeBeam() });
                }
            }
            UpdateBeamLoop();
        }

        void ReleaseExtra(int i, bool transfer = false)
        {
            if (i < 0 || i >= extra.Count) return;
            var p = extra[i];
            extra.RemoveAt(i);
            if (!transfer && p.crate != null && p.crate != Salvaging) p.crate.CancelPull();
            if (p.beam != null) Destroy(p.beam.gameObject);
        }

        void UpdateBeamLoop()
        {
            bool on = Salvaging != null || extra.Count > 0;
            if (on && beamLoop.clip != null && !beamLoop.isPlaying) beamLoop.Play();
            else if (!on && beamLoop.isPlaying) beamLoop.Stop();
        }

        /// <summary>TractorBeam::update's pull: the crate toward the ship at the beam's pull speed; true once it
        /// is within the capture distance (400 units).</summary>
        bool PullIn(Crate crate, Transform beamTransform, float dtMs)
        {
            var to = transform.position - crate.transform.position;
            float dist = to.magnitude;
            if (dist / M < CaptureUnits) return true;
            crate.transform.position += to / dist * Mathf.Min(dist, tractorPullSpeed * (dtMs / 1000f));
            if (beamTransform != null)
            {
                beamTransform.gameObject.SetActive(true);
                beamTransform.position = transform.position;
                beamTransform.rotation = Quaternion.LookRotation(-to, transform.up);
                // TractorBeam::update 0x17c16c: setScaling(beam, 0.5, 0.5, distance): 250 units wide, exactly as long as the distance.
                beamTransform.localScale = new Vector3(0.5f, 0.5f, dist / beamLength);
            }
            return false;
        }

        /// <summary>Radar::draw's auto modes: the nearest crate on screen (mode 1) or anywhere (mode 2) is locked at once.</summary>
        void AutoSalvage(Camera cam, bool onScreenOnly)
        {
            Crate pick = null;
            float best = tractorRangeSquared;
            bool room = Shop.FreeCargo(db) > 0;
            var self = transform.position;
            autoCrates.Clear();
            projection.Clear();
            foreach (var cr in Crate.All)
            {
                if (cr.Stolen || cr.jettisoned || !cr.HasLoot || cr.claimedByOther || (!room && NeedsRoom(cr)) || Skipped(cr)) continue;
                autoCrates.Add(cr);
                projection.Add(cr.transform.position);
            }
            if (autoCrates.Count == 0) return;
            if (onScreenOnly)
            {
                if (cam == null) return;
                projection.Project(new ScreenView(cam));   // a Burst job from RadarProjection.JobThreshold crates on
            }
            for (int i = 0; i < autoCrates.Count; i++)
            {
                if (onScreenOnly && !projection.OnScreen(i, out _)) continue;
                float d = (projection.Point(i) - self).sqrMagnitude;
                if (d < best) { best = d; pick = autoCrates[i]; }
            }
            if (pick != null) StartSalvage(pick);
        }

        void Publish()
        {
            if (nav == null) return;
            nav.ShipLockActive = Busy || Salvaging != null;   // Radar+8 / +0x1c
            nav.ShipLocked = Locked != null ? Locked.transform : null;   // remake: fast-forward to a ship that holds still
        }


        /// <summary>The lock-acquisition point: the ship's forward aim line normally, the active camera's viewport centre while free look is active.</summary>
        public static Vector3 ShipCrosshairWorldPoint(Transform ship, Vector2 offset)
        {
            Vector3 point = ChaseCamera.AimOrigin(ship) + ChaseCamera.AimDirection(ship) * CrosshairDistanceMeters;
            point += ship.right * offset.x + ship.up * offset.y;
            return point;
        }

        /// <summary>The lock-acquisition point: the ship's forward aim line normally, the active camera's viewport centre while free look is active.</summary>
        public static Vector3 LockCrosshairPoint(Camera cam, Transform ship, bool freeLookActive)
            => LockCrosshairPoint(cam, ship, freeLookActive, Vector2.zero);

        /// <param name="p">The screen point (z the eye distance), handed to Better so a ship is projected once.</param>
        static bool InBox(in ScreenView view, Vector3 crosshair, float box, Vector3 world, out Vector3 p) =>
            view.OnScreen(world, out p) && InBox(crosshair, box, p);

        /// <param name="p">A screen point already known to be on the screen.</param>
        static bool InBox(Vector3 crosshair, float box, Vector3 p) =>
            !(Mathf.Abs(p.x - crosshair.x) >= box || Mathf.Abs(p.y - crosshair.y) >= box);

        /// <summary>Camera.WorldToScreenPoint with the camera and Screen's size read once a frame (the per-object native
        /// calls were most of the lock's time in fleet battles); the same math as CombatView.Project. Many points at once:
        /// RadarProjection, whose Burst job repeats OnScreen float for float.</summary>
        internal readonly struct ScreenView
        {
            internal readonly Matrix4x4 viewProj;
            internal readonly float px, py, pw, ph;   // cam.pixelRect
            public readonly float Width, Height;

            public ScreenView(Camera cam) : this(cam.projectionMatrix * cam.worldToCameraMatrix, cam.pixelRect, Screen.width, Screen.height) { }

            internal ScreenView(Matrix4x4 viewProj, Rect pixelRect, float width, float height)
            {
                this.viewProj = viewProj;
                px = pixelRect.x; py = pixelRect.y; pw = pixelRect.width; ph = pixelRect.height;
                Width = width;
                Height = height;
            }

            /// <summary>The screen point (z the eye distance, the clip w) and whether it is in front and on the screen.</summary>
            public bool OnScreen(Vector3 world, out Vector3 p)
            {
                var c = viewProj * new Vector4(world.x, world.y, world.z, 1f);
                float w = c.w;
                float vx = w != 0f ? c.x / w * 0.5f + 0.5f : 0f, vy = w != 0f ? c.y / w * 0.5f + 0.5f : 0f;
                p = new Vector3(px + vx * pw, py + vy * ph, w);
                return w > 0f && p.x >= 0f && p.y >= 0f && p.x <= Width && p.y <= Height;
            }
        }


        public static Vector3 LockCrosshairPoint(Camera cam, Transform ship, bool freeLookActive, Vector2 offset)
        {
            if (cam == null || ship == null) return Vector3.zero;
            if (freeLookActive)
            {
                var centre = cam.pixelRect.center;
                return new Vector3(centre.x, centre.y, 1f);
            }
            return cam.WorldToScreenPoint(ShipCrosshairWorldPoint(ship, offset));
        }

        /// <summary>TractorBeam::update: pull the crate in, capture it within 400 units.</summary>
        void UpdateSalvage(float dtMs)
        {
            if (Salvaging == null)
            {
                if (beam != null && beam.gameObject.activeSelf) beam.gameObject.SetActive(false);
                if (beamLoop.isPlaying && extra.Count == 0) beamLoop.Stop();
                return;
            }
            // TractorBeam::update lets go when the ship is gone (Player::isActive); a dying one keeps its crate coming, which
            // becomes the ship's crate when it explodes (NpcShip.DropCrate).
            var remote = Salvaging.stolenFromRemote;
            if ((Salvaging.stolenFrom != null && ((!Salvaging.stolenFrom.Target.Alive && !Salvaging.stolenFrom.Dying) || Salvaging.stolenFrom.Gone))
                || (remote != null && (!remote.Alive || !remote.isActiveAndEnabled || !remote.NetStealable)))
            {
                Destroy(Salvaging.gameObject);
                Salvaging = null;
                return;
            }
            // Multiplayer: another player got it first (NetCrate's claim).
            if (Salvaging.claimedByOther) { Salvaging.CancelPull(); Salvaging = null; return; }
            // Modified: the hold filled while it came (another beam's crate, a mission's cargo): let go of it, a steal's crate
            // goes (the ship keeps its cargo), and it isn't locked again while it stays in the box.
            if (Shop.FreeCargo(db) <= 0 && NeedsRoom(Salvaging))
            {
                Message?.Invoke(Localization.Get(322), 0, HudMessageKind.Normal);
                if (Salvaging.stolenFrom != null || remote != null) Destroy(Salvaging.gameObject);
                else { Salvaging.CancelPull(); refusedCrates.Add(Salvaging); }
                Salvaging = null;
                return;
            }
            if (PullIn(Salvaging, beam, dtMs) && !Salvaging.captureBlocked) Capture(Salvaging);   // blocked: waits for the claim
        }

        /// <summary>KIPlayer::captureCrate 0xb2a00: the crate is gone once captured (KIPlayer+0x74 = 0) and a dead ship leaves no
        /// other (+0x48 = 0). Its first non-empty entry: all of it from a wreck, rnd(amount) from a living ship, at least 1,
        /// capped to the free cargo. Every ship's crate costs standing (Standing::applyStealCargo, delict 2) and a friend's is a
        /// stolen cargo (Level::stealFriendCargo). No room: the unit is lost ("Cargo hold full"); remake (#176): nothing is
        /// taken, the crate stays in space for another try (a living ship's steal: its crate goes, the ship keeps its
        /// cargo), and no standing is lost for it; what doesn't fit stays in the crate (keepRest). Missiles of a mounted launcher's type reload it (Item::changeAmount), the rest is cargo.</summary>
        /// <summary>Its loot goes in the hold (not a mod blueprint's data crate, which is only learnt).</summary>
        /// <summary>Remake: the crate's cargo is on the player's skip list (Settings.TractorSkips): the auto beams leave it.</summary>
        static bool Skipped(Crate crate)
        {
            var entry = crate.loot.Find(s => s.amount > 0);
            return entry != null && Settings.TractorSkips(entry.item);
        }

        static bool NeedsRoom(Crate crate)
        {
            var entry = crate.loot.Find(s => s.amount > 0);
            return entry == null || GoF2Remake.Modding.ModBlueprints.Of(entry.item) == null;
        }

        void Capture(Crate crate)
        {
            if (crate == Salvaging) Salvaging = null;
            UpdateBeamLoop();
            if (assets != null && assets.tractorClose != null) sfx.PlayOneShot(GoF2Remake.Modding.ModSounds.Get(assets.tractorClose), Settings.SfxVolume);
            if (crate.CollectStationSalvage != null)
            {
                int room = Shop.FreeCargo(db);
                crate.CancelPull();
                if (room > 0) crate.CollectStationSalvage(room);
                else Message?.Invoke(Localization.Get(322), 1, HudMessageKind.Normal);
                refusedCrates.Add(crate);
                return;
            }
            var entry = crate.loot.Find(s => s.amount > 0);
            if (entry == null) { Destroy(crate.gameObject); return; }
            if (GoF2Remake.Modding.ModBlueprints.Of(entry.item) != null)
            {
                if (Blueprints.IsRestricted(entry.item))
                {
                    Message?.Invoke(Localization.Extra("bpRestricted", "This blueprint is unavailable in this multiplayer session."), 1, HudMessageKind.Normal);
                    crate.CapturedHere?.Invoke();
                    Destroy(crate.gameObject);
                    return;
                }
                // Remake mods: a data crate (a mod blueprint's drop or derelict): the blueprint is learnt, nothing goes in
                // the hold.
                bool known = Blueprints.IsUnlocked(entry.item);
                Blueprints.Unlock(entry.item);
                // #329: a living ship's steal takes it off the ship too, or the beam stole the same blueprint again and again.
                crate.stolenFrom?.StealFrom(entry.item, entry.amount);
                crate.stolenFromRemote?.RemoteSteal?.Invoke(entry.item, entry.amount);
                if (crate.stolenFrom != null && !crate.stolenFrom.Target.Alive) crate.stolenFrom.LootTaken();
                Message?.Invoke(string.Format(known ? Localization.Extra("bpKnown", "Blueprint already known: {0}")
                                                    : Localization.Extra("bpFound", "Blueprint found: {0}"), GameNames.Item(entry.item)), 2, HudMessageKind.Normal);
                crate.CapturedHere?.Invoke();
                Destroy(crate.gameObject);
                return;
            }
            int free = Shop.FreeCargo(db);
            var ship = crate.stolenFrom;
            // KIPlayer::captureCrate: rnd(amount) only from a living ship; a dying one gives it all and leaves no crate.
            var remoteShip = crate.stolenFromRemote;
            if (free <= 0)
            {
                Message?.Invoke(Localization.Get(322), 1, HudMessageKind.Normal);
                if ((ship != null && ship.Target.Alive) || remoteShip != null)
                {
                    refusedSteal = ship != null ? ship.Target : remoteShip;
                    Destroy(crate.gameObject);   // made for the steal (CreateStealCrate): the cargo stays on the ship
                }
                else
                {
                    crate.CancelPull();   // multiplayer: the claim goes back (NetCrate.TrackPull)
                    refusedCrates.Add(crate);
                }
                return;
            }
            // Remake (#176): what doesn't fit stays in a crate in space (the original's crate was gone with it). Not a steal's
            // (the rest stays on the ship) and not in a session: the other players' copies hold the loot the crate spawned
            // with (NetCrate), so a part left here could be taken there in full.
            bool keepRest = !crate.Stolen && !NetSession.Active;
            int want = (ship != null && ship.Target.Alive) || remoteShip != null ? UnityEngine.Random.Range(0, entry.amount) : entry.amount;
            if (ship != null && !ship.Target.Alive) ship.LootTaken();
            int n = Mathf.Max(1, Mathf.Min(want, free));
            n = Mathf.Min(n, entry.amount);
            bool friend = ship != null ? ship.Target.friendToPlayer : crate.fromFriend;
            if (friend && traffic != null) traffic.FriendCargoStolen = true;   // Level::stealFriendCargo
            if (!crate.jettisoned) Standing.ApplyDelict(crate.race, 2);        // Standing::applyStealCargo (#176: not the player's own)
            entry.amount -= n;
            ship?.StealFrom(entry.item, n);
            remoteShip?.RemoteSteal?.Invoke(entry.item, n);   // multiplayer: off the owner's ship (NetProxy)
            var mounted = db.Item(entry.item)?.TypeId == 1 ? Session.Equipment.Find(e => e.item == entry.item) : null;
            if (mounted != null) mounted.amount += n; else Shop.AddToCargo(entry.item, n);
            if (crate.jettisoned) Career.RecoverCost(entry, n);
            else Session.CratesSalvaged += n;   // Status::crateCaptured (#176: not the player's own cargo back)
            if (crate.missionCrate && Freelance.Active)
            {
                Session.Unsaleable.Add(entry.item);   // the client's container (also a squadmate's capture, multiplayer)
                GoF2Remake.World.SpaceHooks.MissionStatus(Freelance.Mission, 1);   // multiplayer: the squad has it
            }
            // A Void crate counts for Alien Hunter (Status+0xcc), another race's booze for Barkeeper.
            if (crate.race == Standing.Void) Session.AlienRemainsCollected += n;
            else if (Session.IsBooze(entry.item)) Session.BoozeTypes.Add(entry.item);
            Message?.Invoke($"{n}t {GameNames.Item(entry.item)}", 2, HudMessageKind.Gain);
            // Remake: a crate of several stacks (the remake's own: a capital ship's, a pirate outpost's by tier; the
            // original's crates hold one) gives every one of them, as far as the hold has room (it used to give the first).
            if (!crate.Stolen && !crate.missionCrate)
                foreach (var more in crate.loot)
                {
                    if (more == entry || more.amount <= 0) continue;
                    int room = Shop.FreeCargo(db);
                    if (room <= 0) { if (!keepRest) Message?.Invoke(Localization.Get(322), 1, HudMessageKind.Normal); break; }
                    int k = Mathf.Min(more.amount, room);
                    more.amount -= k;
                    var mountedMore = db.Item(more.item)?.TypeId == 1 ? Session.Equipment.Find(e => e.item == more.item) : null;
                    if (mountedMore != null) mountedMore.amount += k; else Shop.AddToCargo(more.item, k);
                    if (!crate.jettisoned) Session.CratesSalvaged += k;
                    if (crate.race == Standing.Void) Session.AlienRemainsCollected += k;
                    else if (Session.IsBooze(more.item)) Session.BoozeTypes.Add(more.item);
                    Message?.Invoke($"{k}t {GameNames.Item(more.item)}", 2, HudMessageKind.Gain);
                }
            if (keepRest && crate.HasLoot)
            {
                Message?.Invoke(Localization.Get(322), 1, HudMessageKind.Normal);
                crate.CancelPull();
                refusedCrates.Add(crate);
                return;
            }
            crate.CapturedHere?.Invoke();   // multiplayer: the capture reaches the crate's owner (NetCrate)
            Destroy(crate.gameObject);
        }
    }
}
