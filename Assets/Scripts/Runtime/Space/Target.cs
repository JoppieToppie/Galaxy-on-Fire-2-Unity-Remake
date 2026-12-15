// Target.cs
// Something guns can hit: the original's Player objects (KIPlayers: ships, asteroids, gas clouds; never stations; and the
// player's own ship for NPC guns). Registered in Target.All while enabled. The hit test uses 'radius' as the
// half-size of an axis-aligned cube (Gun::calcCharacterCollision), or the local 'boxes' for big ships (KIPlayer+0x3c
// custom collide: freighters, battleship).
//   Asteroids: radius = meshRadius * scale * 0.7, HP = scale * 100 + 30 (PlayerAsteroid ctor); at 0 HP the asteroid
//     explosion plays (about 10 s) with sound 21. They also carry what mining needs (PlayerAsteroid +0x124 ore item,
//     +0x14c quality 4..7 = D..A, +0x134 scale).
//   Ships and the player: a Hitpoints (shield -> armor -> hull, Player::damage 0xafa70), a race, the hostile /
//     friend flags (Player+0x5c / +0x5d, marker colours) and 'customDeath' (the owner plays its own death sequence).

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using GoF2Remake.Visuals;
using UnityEngine;

namespace GoF2Remake.Flight
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class Target : MonoBehaviour
    {
        public static readonly List<Target> All = new List<Target>();

        [Tooltip("Half-size of the hit cube in metres.")]
        public float radius = 10f;
        float radiusBeforeMining;

        public void HoldMiningRadius(bool held)
        {
            float previous = radius;
            if (held)
            {
                if (radius > 0f) radiusBeforeMining = radius;
                radius = 0f;
            }
            else if (radiusBeforeMining > 0f)
            {
                if (radius == 0f) radius = radiusBeforeMining;
                radiusBeforeMining = 0f;
            }
            if (radius != previous)
            {
                broadFrame = -1;
                TargetGrid.Invalidate();
                Gun.InvalidateRocks();
            }
        }
        public float maxHp = 100f;
        public float hp = 100f;
        public bool isAsteroid;
        public GameObject explosionPrefab;
        public float explosionScale = 1f;
        /// <summary>Remake: replaces the explosion billboard's (the first part's) texture: the ordinary asteroids' rock-coloured
        /// copy of asteroid_explosion.png, whose purple fragments the original shares with the Void asteroid.</summary>
        public Texture explosionTexture;
        public AudioClip destroyedSound;

        [Header("Asteroid (mining)")]
        [Tooltip("Ore item index (154-164, 217), -1 = not an asteroid.")]
        public int oreItem = -1;
        [Tooltip("4 D, 5 C, 6 B, 7 A: the minigame's layer count; class A also yields a core (ore + 11).")]
        public int quality = 4;
        public float scale = 1f;

        [Header("Ships")]
        [Tooltip("KIPlayer+0x24: 0 Terran, 1 Vossk, 2 Nivelian, 3 Midorian, 8 Pirate, 9 Void, 10 Specter; -1 not a ship.")]
        public int race = -1;
        public bool isPlayer;
        public bool isShip;
        /// <summary>Multiplayer (NetPlayer): the database ship another player flies, -1 = not a player's ship (an NPC's comes from
        /// its spawn spec). A class scanner reads the ship's class from it (Modding.ShipClassRules).</summary>
        public sealed class MountHealth
        {
            public Data.WeaponMount mount;
            public int slot, health;
            public Vector3 localPosition;
            public SphereCollider collider;
            public string Name => string.Format(mount.slotType == 3 ? Data.Localization.Extra("hudEngineNumber", "Engine {0}") : Data.Localization.Extra("hudTurretNumber", "Turret {0}"), slot + 1);
        }

        public System.Collections.Generic.List<MountHealth> Mounts { get; private set; }
        public Transform MountFrame { get; private set; }
        public float ForwardThrustFraction { get; private set; } = 1f;
        public Vector3? LocalImpact { get; set; }

        public void ConfigureMounts(GameObject model, int ship, IReadOnlyList<int> turretItems, GoF2Remake.Modding.ModShipKits.Build kit)
        {
            if (MountFrame == model.transform && Mounts != null) return;
            MountFrame = model.transform;
            Mounts = null;
            ForwardThrustFraction = 1f;
            if (ship < 0 || Data.Database.Shared == null) return;
            for (int type = 2; type <= 3; type++)
            {
                var mounts = kit == null ? Data.Database.Shared.MountsOf(ship, type) : GoF2Remake.Modding.ModShipKits.MountsShown(Data.Database.Shared, ship, type, kit);
                for (int i = 0; i < mounts.Count && (type == 3 || i < (turretItems?.Count ?? 0)); i++)
                {
                    var m = mounts[i];
                    if (m.subsystemHp <= 0 || (type == 2 && turretItems[i] < 0)) continue;
                    Mounts ??= new System.Collections.Generic.List<MountHealth>();
                    Mounts.Add(new MountHealth { mount = m, slot = i, health = m.subsystemHp, localPosition = WeaponSystem.MountToLocal(m) });
                }
            }
        }

        public MountHealth TurretMount(int slot) => Mounts?.Find(m => m.mount.slotType == 2 && m.slot == slot);

        public void DamageAt(Vector3? localPoint, float amount, bool byNpc, Vector3 direction, float shieldFactor, DamageType type)
        {
            var previous = LocalImpact;
            LocalImpact = localPoint;
            try { Damage(amount, byNpc, direction, shieldFactor, type); }
            finally { LocalImpact = previous; }
        }

        public void RepairMounts()
        {
            if (Mounts == null) return;
            foreach (var m in Mounts) m.health = m.mount.subsystemHp;
            ForwardThrustFraction = 1f;
        }

        void DamageMount(int damage)
        {
            if (damage <= 0 || !LocalImpact.HasValue || Mounts == null) return;
            var point = LocalImpact.Value;
            MountHealth nearest = null;
            float best = float.PositiveInfinity;
            foreach (var m in Mounts)
            {
                float radius = m.mount.HitRadiusUnits * 0.05f;
                float distance = (point - m.localPosition).sqrMagnitude;
                if (distance > radius * radius * 1.001f || distance >= best) continue;
                nearest = m;
                best = distance;
            }
            if (nearest == null || nearest.health <= 0) return;
            nearest.health = Mathf.Max(0, nearest.health - damage);
            if (nearest.health > 0 || nearest.mount.slotType != 3) return;
            float live = 0f, total = 0f;
            foreach (var m in Mounts)
            {
                if (m.mount.slotType != 3) continue;
                total += m.mount.ForwardWeight;
                if (m.health > 0) live += m.mount.ForwardWeight;
            }
            ForwardThrustFraction = total > 0f ? live / total : 1f;
        }

        [NonSerialized] public int netShipIndex = -1;
        /// <summary>Fitted cloak generator signature, independent of active cloaking (NetPlayer).</summary>
        [NonSerialized] public bool passiveStealthGenerator;
        /// <summary>Multiplayer (NetPlayer): another player's hold as a cargo scanner reads it (Data.CargoSpoof.Shown: the first
        /// entry, or a spoofer's cover load), null = empty.</summary>
        [NonSerialized] public System.Collections.Generic.IReadOnlyList<GoF2Remake.Data.ItemStack> netCargo;
        [Tooltip("Player+0x5c / +0x5d: hostile to / friend of the player (recomputed every frame by the ship).")]
        public bool hostileToPlayer, friendToPlayer;
        [Tooltip("Player+0x5e: NPCs don't attack it.")]
        public bool untargetable;
        /// <summary>Modified: never an NPC's target (NpcShip.Valid): a story station one docks at, which the original's fighters
        /// leave alone like a station (a player's report: the Specters went for Luur's platform once it was a radar ship).</summary>
        [NonSerialized] public bool npcIgnored;
        /// <summary>KIPlayer+0x3d (the pirate outposts): mines neither trigger on nor pull toward it.</summary>
        public bool mineProof;
        /// <summary>Radar::drawCurrentLock: the Hijacker (1611) and the Informer (1663) show their name alone; they and a Most
        /// Wanted criminal ("<name> NN%", Player+0x3e) are drawn in red (the plate's other colour, SetColor around them).</summary>
        public bool plateNameOnly, plateRed;
        /// <summary>No race icon on the lock plate (the space junk).</summary>
        public bool plateNoIcon;
        /// <summary>Remake mods: its hull (ships.json index) for a scanner with "scanShip" (the lock plate, CombatView);
        /// -1 = none to name (a fixed object, a turret, another player).</summary>
        [NonSerialized] public int shipType = -1;
        /// <summary>The space junk's lock plate. PlayerJunk is a KIPlayer of race -1, which Radar::drawCurrentLock turns into
        /// text 406 - 1 = 405 "Secure" (and no icon); remake: "Space junk".</summary>
        public static string JunkName => GoF2Remake.Data.Localization.Extra("spaceJunk", "Space junk");
        /// <summary>Targets outside the traffic's ship list that the radar still shows and locks (the Junk removal's space junk,
        /// PlayerJunk: a far dot always).</summary>
        public static readonly System.Collections.Generic.List<Target> RadarObjects = new System.Collections.Generic.List<Target>();
        /// <summary>Multiplayer: the other players' ships (NetPlayer) and, on a client, the host's NPC ships (NetProxy): the
        /// radar locks them and the HUD marks them like the traffic's ships.</summary>
        public static readonly System.Collections.Generic.List<Target> NetShips = new System.Collections.Generic.List<Target>();
        /// <summary>Multiplayer: a hit (amount, hit vector, by an NPC, the weapon's shield factor) is passed on to the game
        /// that owns the ship (NetProxy, NetPlayer) instead of applied here.</summary>
        [NonSerialized] public Action<float, Vector3, bool, float> RemoteDamage;
        /// <summary>Multiplayer: a typed hit or a tracked shot (amount, hit vector, by an NPC, shield factor, the weapon item
        /// or -1, the shot's source object and id or 0): the server resolves the damage type from the checked weapon (#352)
        /// and drops a shot point defense already shot down (NetShotRegistry, #354). Plain hits go through RemoteDamage.</summary>
        [NonSerialized] public Action<float, Vector3, bool, float, int, ulong, uint> RemoteHit;
        /// <summary>Multiplayer: EMP (points) passed on to the game that owns the ship (NetProxy, NetPlayer).</summary>
        [NonSerialized] public Action<int> RemoteEmp;
        /// <summary>Multiplayer: a repair beam's hull points passed on to the game that owns the ship (NetProxy, NetPlayer);
        /// null = it can't be repaired from here.</summary>
        [NonSerialized] public Action<int> RemoteHeal;
        /// <summary>Remake (Flight.Device's EMP devices, a weapon's slowMs): slows the ship (ms, the speed left 0..1, no turning
        /// meanwhile): its NpcShip, or in multiplayer the game that owns it (NetProxy); null = it can't be slowed.</summary>
        [NonSerialized] public Action<float, float, bool> SlowBy;
        /// <summary>Remake (2026-11-02, a weapon's vulnerablePercent, Flight.TargetDebuffs): every hit this ship takes x (1 + this).</summary>
        [NonSerialized] public float vulnerability;
        /// <summary>Remake (the Carom Deflector, PlayerDevices): a shot of this gun (gun, bullet index) about to hit this ship is
        /// turned back instead: true = it was (Gun.Strike skips the hit).</summary>
        [NonSerialized] public Func<Gun, int, bool> Deflects;
        /// <summary>Multiplayer: another game's ship's real maximum hull (its 'hp' / 'maxHp' is the hull fraction x 100), for
        /// the repair / transfusion beams' pick of the most damaged ship; -1 = unknown.</summary>
        [NonSerialized] public float netMaxHull = -1f;
        /// <summary>Multiplayer (NetProxy): another game's EMP-disabled NPC with cargo: its first cargo entry (item -1 = none),
        /// which this player's tractor beam may steal (CombatRadar); RemoteSteal(item, amount) takes it off the owner's ship.</summary>
        [NonSerialized] public int netStealItem = -1, netStealAmount;
        [NonSerialized] public Action<int, int> RemoteSteal;
        [NonSerialized] public Action<int> CollectFreight;
        /// <summary>Multiplayer: a cargo steal candidate on another game's ship (KIPlayer+0x20 on the owner's side).</summary>
        public bool NetStealable => RemoteSteal != null && netStealItem >= 0 && netStealAmount > 0;
        /// <summary>Multiplayer: the killing hit came from another player (NetProxy): counts as the player's for a freelance
        /// mission (FreelanceOrbit), though the game takes it as an NPC's hit (killedByNpc: no standing change here).</summary>
        [NonSerialized] public bool killedByRemote;
        /// <summary>Multiplayer: the client id of the player whose hit killed it (with killedByRemote; NetOrbit's raid news).</summary>
        [NonSerialized] public ulong remoteKiller = ulong.MaxValue;
        /// <summary>Multiplayer: a squadmate's ship: the players' weapons don't affect it (NPCs still do).</summary>
        [NonSerialized] public bool playerProof;
        /// <summary>Multiplayer: another player's shield / armor fractions (NetPlayer), drawn on their marker (CombatView);
        /// -1 = no such pool (and every NPC).</summary>
        [NonSerialized] public float netShield = -1f, netArmor = -1f;
        /// <summary>Multiplayer: another player's ship (NetPlayer, not a proxied NPC or sentry): its marker carries the pilot's
        /// name (CombatView), so players stand apart from the NPCs of the same colour.</summary>
        [NonSerialized] public bool netPilot;
        /// <summary>Multiplayer (NetPlayer): whether the owner uses the mobile AI policy (mobile device or active gamepad),
        /// and separately whether a mobile device uses touch. The legacy mobilePlatform flag carries the AI policy.
        /// Defaults are conservative until the owner's first state update.</summary>
        [NonSerialized] public bool mobilePlatform = true, mobileTouchControls = true;
        /// <summary>Remake (#216, players' request): one of the player's own wingmen (NpcShip.MakeWingman). The original draws
        /// them in the plain friend green; the HUD markers (CombatView) and the VR scope (VrRadar) draw them blue so they stand
        /// apart from the other allies (a battleship's escorts, a fleet battle).</summary>
        [NonSerialized] public bool wingman;
        /// <summary>The player's cloak (Player+0x5e set by PlayerEgo::toggleCloaking): NPCs keep it as their target but don't
        /// fire, turrets don't aim at it, sleepers don't wake for it.</summary>
        [NonSerialized] public bool cloaked;
        /// <summary>Remake: phased out by a phase cloak (PlayerCloak.Phasing, NetPlayer for the other players): shots fly
        /// through it (Gun), blasts pass it and it takes no damage.</summary>
        [NonSerialized] public bool phased;
        /// <summary>Remake (Chorus's Rite of the Storm, BP_Buff_Pulse's JamTarget): until this Time.time the ship holds its
        /// fire (NpcShip.HoldFire); its slow comes through SlowBy.</summary>
        [NonSerialized] public float jammedUntil = -1f;
        /// <summary>Remake (Chorus's Rite of Control letting a ship go): its slow lifted at once (NpcShip's; null = none).</summary>
        [NonSerialized] public Action ClearSlow;
        [NonSerialized] public float controlUntil = -1f;
        public bool Controlled => Time.time < controlUntil;
        public bool Jammed => Controlled || Time.time < jammedUntil;
        /// <summary>Remake: a player's ship boosting (ShipController for the local one, NetPlayer for the others): homing
        /// missiles locked on it lose their lock (Gun). NPC ships never set it.</summary>
        [NonSerialized] public bool boosting;
        /// <summary>Remake: homing missiles locked on this ship lose their lock for good (Gun): a player boosting or cloaked
        /// (only players set these two).</summary>
        public bool ShakesMissiles => boosting || cloaked;
        [Tooltip("The owner handles the death (ships): no automatic explosion, renderers stay on.")]
        public bool customDeath;
        /// <summary>Asked when the hull runs out: true = saved (PlayerEgo::tryToStartEmergencySystem).</summary>
        [NonSerialized] public Func<bool> SaveFromDeath;
        /// <summary>Remake (Data.Crew): a line after the lock plate's name (a crew pilot's doing, NpcShip.CrewStatus).</summary>
        [NonSerialized] public Func<string> PlateStatus;
        /// <summary>Takes no damage (a sentry gun's first 3 s, Player+0xc2 cleared).</summary>
        [NonSerialized] public bool invulnerable;
        /// <summary>Remake mods (World.CapitalSubsystems): every hit x this (a capital ship behind its shield generators: 0 = it
        /// shrugs the hits off, the Damaged event still sees them).</summary>
        [NonSerialized] public float damageFactor = 1f;
        /// <summary>Remake mods (World.CapitalSubsystems): a weak spot's hits also go to this target (its capital ship) x
        /// 'forwardFactor'.</summary>
        [NonSerialized] public Target forwardTo;
        [NonSerialized] public float forwardFactor;
        /// <summary>Remake mods (World.CapitalSubsystems, ships.json "hullDamage"): a direct hit's share, before damageFactor; a
        /// hit passed on by a weak spot (PassOn) isn't scaled by it (Chorus's warships: 0, hurt only through their weak points).</summary>
        [NonSerialized] public float directFactor = 1f;
        /// <summary>True while a hit passed on (a weak spot's, its bonus) is being dealt: the Damaged handlers can tell.</summary>
        public static bool PassingOn { get; private set; }

        /// <summary>Deals a hit passed on from a weak spot (or its bonus): through damageFactor, not directFactor.</summary>
        public void PassOn(float amount, bool byNpc = false, Vector3 hitVector = default, float shieldFactor = 1f, DamageType damageType = DamageType.None,
                           ulong sourceObjectId = 0, uint shotId = 0, bool playerAlly = false)
        {
            bool was = PassingOn;
            PassingOn = true;
            try { Damage(amount, byNpc, hitVector, shieldFactor, damageType, sourceObjectId, shotId, playerAlly); }
            finally { PassingOn = was; }
        }
        [Tooltip("Local-space hit boxes (metres) instead of the cube (big ships).")]
        public Bounds[] boxes;
        /// <summary>Remake: the hull of MeshColliders shots hit instead of the cube / boxes (HullCollision), null = none.</summary>
        [NonSerialized] public HullBody hull;
        /// <summary>Shots test the hull (HullCollision.Cast), not the cube / boxes.</summary>
        public bool HasHull { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => hull != null && hull.Collides; }   // not taken by the ship collision mode (Mixed: a flyable ship's; Original: any): the cube / boxes
        /// <summary>Remake: a target with a hull is also hit by a shot passing within this many metres of its centre (0 = only
        /// the hull): the player's ship, its collision probe (PlayerCollision), as its real shape alone was too thin a target.</summary>
        [NonSerialized] public float hitSphereRadius;

        /// <summary>Shield / armor / hull pools; null = plain 'hp' (asteroids).</summary>
        [NonSerialized] public Hitpoints hitpoints;
        /// <summary>Player+0x44: the killing hit came from an NPC gun (no kill credit, no standing change).</summary>
        [NonSerialized] public bool killedByNpc;
        [NonSerialized] public bool killedByPlayerAlly;
        /// <summary>Player+0xc4: the last hit's vector (the bullet velocity).</summary>
        [NonSerialized] public Vector3 lastHitVector;
        /// <summary>Player::damage's weapon argument: the item of the player weapon that hit last (-1 = none / an NPC).</summary>
        [NonSerialized] public int lastPlayerWeapon = -1;
        /// <summary>The NPC gun item that dealt the last NPC hit (-1 when the hit has no weapon source).</summary>
        [NonSerialized] public int lastNpcWeapon = -1;
        /// <summary>Remake mods (Data.DamageTaken: a Most Wanted criminal's "damageTaken"): the player's hits x this of the item
        /// that dealt them (lastPlayerWeapon, which every player hit sets first); null = all of it.</summary>
        [NonSerialized] public Func<int, float> PlayerWeaponFactor;
        /// <summary>Remake mods (World.NpcDevices: a boss's front / back shield, its energy absorber): every hit's damage through
        /// this, with the hit's direction (the bullet's velocity; zero when it has none), before the pools.</summary>
        [NonSerialized] public Func<float, Vector3, float> HitFilter;
        /// <summary>KIPlayer+0x18: a named ship's name (the lock plate shows it instead of race and hull), null = none.</summary>
        [NonSerialized] public string displayName;
        /// <summary>A crate is waiting to be salvaged from this (dead) ship: the radar may lock it.</summary>
        [NonSerialized] public Crate crate;

        /// <summary>PlayerAsteroid::getQualityString: A (7) .. D (4).</summary>
        public string QualityLetter => ((char)('A' + Mathf.Clamp(7 - quality, 0, 4))).ToString();
        /// <summary>The core a class-A asteroid of this ore gives (ore + 11, Novanium's 218); -1 for an ore without one: a
        /// mod's ore (remake mods' orbit "ores") is no game ore, and ore + 11 was whatever item came 11 numbers after it.</summary>
        public int CoreItem => oreItem == 217 ? 218 : oreItem >= 154 && oreItem <= 164 ? oreItem + 11 : -1;

        public bool Alive { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => hitpoints != null ? hitpoints.Alive : hp > 0f; }
        public float HullFraction { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => hitpoints != null ? hitpoints.HullFraction : maxHp > 0f ? hp / maxHp : 0f; }
        /// <summary>Active and alive (a valid target for NPCs).</summary>
        public bool Targetable { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Alive && isActiveAndEnabled && !untargetable; }

        /// <summary>(target, damage, byNpc) after every hit, before the death check.</summary>
        public event Action<Target, int, bool> Damaged;
        // Actual fraction of maximum hull removed by one applied hit, before death callbacks.
        // Unlike Damaged's raw damage, this excludes shields, armor, resisted damage and overkill.
        public event Action<Target, double, bool> HullDamageApplied;

        double DamageHullFraction()
        {
            double fraction = hitpoints != null
                ? (hitpoints.maxHull > 0 ? hitpoints.hull / (double)hitpoints.maxHull : 0d)
                : (maxHp > 0f ? hp / (double)maxHp : 0d);
            return Math.Max(0d, Math.Min(1d, fraction));
        }
        public event Action<Target> Died;

        void OnEnable()
        {
            if (!All.Contains(this)) All.Add(this);
            if (isAsteroid) AsteroidTargetGrid.Register(this);
        }

        void OnDisable()
        {
            All.Remove(this);
            if (isAsteroid) AsteroidTargetGrid.Unregister(this);
        }

        /// <summary>Player::damage: 'byNpc' = an NPC gun fired it (friendGun); 'hitVector' = the bullet velocity;
        /// 'shieldFactor' = the weapon's x on the shield (remake, Flight.Gun.ShieldFactor; Hitpoints.Damage).</summary>
        public void Damage(float amount, bool byNpc = false, Vector3 hitVector = default, float shieldFactor = 1f,
                           DamageType damageType = DamageType.None, ulong sourceObjectId = 0, uint shotId = 0, bool playerAlly = false)
        {
            if (!Alive || invulnerable || phased) return;
            if (isPlayer && Data.Cheats.GodMode) return;   // remake: the Debug panel's god mode
            if (playerProof && !byNpc) return;
            if (vulnerability > 0f) amount *= 1f + vulnerability;   // remake: a weapon's vulnerability (TargetDebuffs)
            if (!byNpc && PlayerWeaponFactor != null && lastPlayerWeapon >= 0) amount *= PlayerWeaponFactor(lastPlayerWeapon);
            if (HitFilter != null) amount = HitFilter(amount, hitVector);
            if ((damageType != DamageType.None || shotId != 0) && RemoteHit != null)
            {
                int weapon = byNpc ? lastNpcWeapon : lastPlayerWeapon;
                RemoteHit(amount, hitVector, byNpc, shieldFactor, weapon, sourceObjectId, shotId);
                return;
            }
            if (RemoteDamage != null) { RemoteDamage(amount, hitVector, byNpc, shieldFactor); return; }
            // (a weak spot passes on what it takes, not the overkill of the hit that destroys it)
            if (forwardTo != null && forwardTo != this && forwardFactor > 0f && forwardTo.Alive)
            {
                int previousWeapon = byNpc ? forwardTo.lastNpcWeapon : forwardTo.lastPlayerWeapon;
                if (byNpc) forwardTo.lastNpcWeapon = lastNpcWeapon;
                else forwardTo.lastPlayerWeapon = lastPlayerWeapon;
                forwardTo.PassOn(Mathf.Min(amount * damageFactor, hitpoints != null ? hitpoints.Combined : hp) * forwardFactor, byNpc, hitVector, shieldFactor, damageType, sourceObjectId, shotId, playerAlly);   // a shot down shot's part hit counts for nothing too
                if (byNpc) forwardTo.lastNpcWeapon = previousWeapon;
                else forwardTo.lastPlayerWeapon = previousWeapon;
            }
            if (!PassingOn) amount *= directFactor;
            amount *= damageFactor;
            int dmg = Mathf.Max(0, (int)amount);
            lastHitVector = hitVector;
            double hullBefore = HullDamageApplied != null ? DamageHullFraction() : 0d;
            bool dead;
            if (hitpoints != null)
            {
                dead = hitpoints.Damage(dmg, shieldFactor, damageType);
                hp = hitpoints.hull;
                maxHp = hitpoints.maxHull;
            }
            else
            {
                hp -= amount;
                dead = hp <= 0f;
            }
            if (HullDamageApplied != null)
            {
                double lost = hullBefore - DamageHullFraction();
                if (lost > 0d) HullDamageApplied(this, lost, byNpc);
            }
            DamageMount(dmg);
            Damaged?.Invoke(this, dmg, byNpc);
            if (dead && SaveFromDeath != null && SaveFromDeath()) dead = false;   // the player's emergency system
            if (dead) { killedByNpc = byNpc; killedByPlayerAlly = playerAlly; Die(true); }
        }

        /// <summary>Destroys it with its explosion and sound (a mined asteroid: PlayerEgo::stopMining sets HP to -1 and clears
        /// the loot flag, so no crate; multiplayer: another game destroyed it and dropped the crate there).</summary>
        public void Explode()
        {
            if (!Alive) return;
            if (hitpoints != null) hitpoints.hull = 0;
            Die(false);
        }

        // Gun's broad phase (MayContain): a sphere around the hit volume, measured once a frame.
        int broadFrame = -1;
        Vector3 broadCentre;
        float broadReach, boxesLocalReach;
        Bounds[] broadBoxes;

        /// <summary>False when 'point' (metres) can't be inside the hit volume, so Contains would be false too: a sphere
        /// around the cube or the boxes, its centre and size taken on the first call each 'frame' (Time.frameCount), with a
        /// margin for the target still moving later in the frame. Every bullet was tested against every target with several
        /// engine calls per pair (the destroyed check, the transform, its position); this is plain arithmetic. A destroyed
        /// target: false.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool MayContain(Vector3 point, int frame)
        {
            float reach = BroadSphere(frame, out var centre);
            return reach >= 0f && (point - centre).sqrMagnitude <= reach * reach;
        }

        /// <summary>MayContain's sphere this 'frame': its centre and its radius (metres), -1 for a destroyed target. TargetGrid
        /// files the targets by it.</summary>
        public float BroadSphere(int frame, out Vector3 centre)
        {
            if (broadFrame != frame)
            {
                broadFrame = frame;
                if (this == null) { broadReach = -1f; centre = broadCentre; return -1f; }
                var t = transform;
                broadCentre = t.position;
                if (boxes != null && boxes.Length > 0)
                {
                    if (!ReferenceEquals(boxes, broadBoxes))
                    {
                        broadBoxes = boxes;
                        boxesLocalReach = 0f;
                        foreach (var b in boxes) boxesLocalReach = Mathf.Max(boxesLocalReach, b.center.magnitude + b.extents.magnitude);
                    }
                    var s = t.lossyScale;
                    broadReach = boxesLocalReach * Mathf.Max(Mathf.Abs(s.x), Mathf.Max(Mathf.Abs(s.y), Mathf.Abs(s.z)));
                }
                else broadReach = radius * 1.7321f;   // the cube's corner
                // How far a ship can still move this frame after being measured (at most ~1 m/ms), plus 10 m.
                broadReach += 10f + Time.deltaTime * 1000f;
            }
            centre = broadCentre;
            return broadReach;
        }

        /// <summary>Gun::calcCharacterCollision: 'point' (metres) inside the cube, or inside a local box.</summary>
        public bool Contains(Vector3 point)
        {
            if (boxes != null && boxes.Length > 0)
            {
                var local = transform.InverseTransformPoint(point);
                foreach (var b in boxes) if (b.Contains(local)) return true;
                return false;
            }
            var d = transform.position - point;
            return Mathf.Abs(d.x) < radius && Mathf.Abs(d.y) < radius && Mathf.Abs(d.z) < radius;
        }

        // ---- aim spots (remake, the user's request 2026-10-22: NPCs shot every ship in its middle) ---------------------

        /// <summary>Points on the model NPC fighters and turrets aim at (NpcShip.AimAt), each on a part (so it moves with it):
        /// up to SpotsPerMesh vertices of each readable mesh (not the additive / light / glow layers or a lower LOD), else
        /// the hit boxes' inner corners; none = the centre.</summary>
        [NonSerialized] List<(Transform part, Vector3 local)> aimSpots;
        static readonly Dictionary<Mesh, Vector3[]> meshSpots = new Dictionary<Mesh, Vector3[]>();
        const int SpotsPerMesh = 24;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSpots() => meshSpots.Clear();

        /// <summary>Aim spot 'i' (any number, wrapped) in world space; the centre when the model has none.</summary>
        public Vector3 AimSpot(int i)
        {
            BuildAimSpots();
            if (aimSpots.Count == 0) return transform.position;
            var s = aimSpots[(int)((uint)i % (uint)aimSpots.Count)];
            if (s.part == null) { aimSpots = null; return transform.position; }   // the model was swapped: made again next time
            return s.part.TransformPoint(s.local);
        }

        void BuildAimSpots()
        {
            if (aimSpots != null) return;
            aimSpots = new List<(Transform, Vector3)>();
            foreach (var mf in GetComponentsInChildren<MeshFilter>(true))
            {
                var m = mf.sharedMesh;
                if (m == null || !m.isReadable || m.vertexCount == 0 || mf.GetComponent<Renderer>() == null) continue;
                string n = m.name.ToLowerInvariant();
                if (n.Contains("_add") || n.Contains("_lights") || HullCollision.LowerLodName(n) || n.Contains("glow")) continue;
                if (n.Contains("_anim") && n.Contains("_alpha")) continue;   // Modified: an effect layer, not hull (HullCollision.IsHullMesh)
                if (!meshSpots.TryGetValue(m, out var pts))
                {
                    var v = m.vertices;
                    int count = Mathf.Min(SpotsPerMesh, v.Length);
                    pts = new Vector3[count];
                    for (int k = 0; k < count; k++) pts[k] = v[(int)((long)k * v.Length / count)];
                    meshSpots[m] = pts;
                }
                foreach (var p in pts) aimSpots.Add((mf.transform, p));
            }
            if (aimSpots.Count > 0 || boxes == null) return;
            foreach (var b in boxes)
                for (int c = 0; c < 8; c++)
                    aimSpots.Add((transform, b.center + Vector3.Scale(b.extents * 0.7f,
                        new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1))));
        }

        /// <summary>Remake (World.CapitalShips' turrets): the point of its hit boxes nearest 'from' (world), a little inside the
        /// box so a shot at it lands; its position when it has no boxes.</summary>
        public Vector3 NearestPoint(Vector3 from)
        {
            if (boxes == null || boxes.Length == 0) return transform.position;
            var local = transform.InverseTransformPoint(from);
            Vector3 best = transform.InverseTransformPoint(transform.position);
            float bestD = float.MaxValue;
            foreach (var b in boxes)
            {
                var p = Vector3.MoveTowards(b.ClosestPoint(local), b.center, 3f);
                float d = (p - local).sqrMagnitude;
                if (d < bestD) { bestD = d; best = p; }
            }
            return transform.TransformPoint(best);
        }

        // Cache the collision-hull centre once per frame; every attacker shares it.
        int combatCenterFrame = -1;
        Vector3 combatCenter;

        /// <summary>Geometric centre of the collision volumes, not a sampled mesh vertex or a model pivot.
        /// Prefer local hit boxes, then enabled collider bounds; fall back to the target's position.</summary>
        public Vector3 CombatCenter()
        {
            if (combatCenterFrame == Time.frameCount) return combatCenter;
            combatCenterFrame = Time.frameCount;
            if (boxes != null && boxes.Length > 0)
            {
                var bounds = boxes[0];
                for (int i = 1; i < boxes.Length; i++) bounds.Encapsulate(boxes[i]);
                return combatCenter = transform.TransformPoint(bounds.center);
            }
            bool found = false;
            Bounds world = default;
            if (hull != null && hull.colliders != null)
                foreach (var collider in hull.colliders)
                {
                    if (collider == null || !collider.enabled || !collider.gameObject.activeInHierarchy) continue;
                    if (!found) { world = collider.bounds; found = true; }
                    else world.Encapsulate(collider.bounds);
                }
            return combatCenter = found ? world.center : transform.position;
        }

        /// <summary>The point on the target's exact collision meshes nearest 'from'; position when there is no mesh hull.</summary>
        public Vector3 NearestHullPoint(Vector3 from)
        {
            if (hull == null || hull.colliders == null || hull.colliders.Count == 0) return transform.position;
            Vector3 best = transform.position;
            float bestD = float.MaxValue;
            foreach (var collider in hull.colliders)
            {
                if (collider == null || !collider.enabled || !collider.gameObject.activeInHierarchy) continue;
                Vector3 point;
                // Physics.ClosestPoint does not support non-convex MeshColliders. Turret lead
                // can query these on ordinary ship hulls, so use their world AABB as a safe,
                // inexpensive fallback instead of issuing an unsupported physics query.
                var mesh = collider as MeshCollider;
                if (mesh != null && !mesh.convex)
                {
                    var bounds = mesh.bounds;
                    point = bounds.Contains(from) ? transform.position : bounds.ClosestPoint(from);
                }
                else point = collider.ClosestPoint(from);
                float d = (point - from).sqrMagnitude;
                if (d < bestD) { bestD = d; best = point; }
            }
            return bestD < float.MaxValue ? best : transform.position;
        }

        void Die(bool loot)
        {
            hp = 0f;
            if (isAsteroid) AsteroidTargetGrid.Unregister(this);
            if (loot && isAsteroid && oreItem >= 0) DropAsteroidCrate();
            if (!customDeath)
            {
                foreach (var r in GetComponentsInChildren<Renderer>()) r.enabled = false;
                var spin = GetComponent<Spin>();
                if (spin != null) spin.enabled = false;
                if (explosionPrefab != null)
                {
                    // Explosion types 2-5 (the asteroids; PlayerAsteroid -> Explosion::start(Matrix) 0xb5620 / render
                    // 0xb5a60): both meshes take the asteroid's matrix, then the alpha billboard (the first part) is turned
                    // to the camera's direction every frame; its `extra` channel fades it out as it grows. setScaling(s)
                    // 0xb4ee0: below scale 1 the animations run (1 - s) * 3 + 1 times as fast (a small asteroid's is quick).
                    var fx = Instantiate(explosionPrefab, transform.position, transform.rotation);
                    fx.transform.localScale = explosionPrefab.transform.localScale * explosionScale;
                    float speed = isAsteroid && explosionScale < 1f ? (1f - explosionScale) * 3f + 1f : 1f;
                    foreach (var a in fx.GetComponentsInChildren<PartAnimation>(true)) { a.applyMaterialChannels = true; a.speed = speed; }
                    if (explosionTexture != null && fx.transform.childCount > 0)
                    {
                        var block = new MaterialPropertyBlock();
                        foreach (var r in fx.transform.GetChild(0).GetComponentsInChildren<Renderer>(true))
                        {
                            r.GetPropertyBlock(block);   // PartAnimation reads the block back before its fades, so this stays
                            block.SetTexture("_MainTex", explosionTexture);
                            r.SetPropertyBlock(block);
                        }
                    }
                    if (isAsteroid && fx.transform.childCount > 0) CameraFacing.Wrap(fx.transform.GetChild(0));
                    float length = PartAnimation.PlayOnce(fx) / speed;
                    Destroy(fx, Mathf.Max(1f, length / 1000f + 0.2f));
                }
                Sfx.PlayAt(destroyedSound, transform.position);
            }
            Died?.Invoke(this);
            if (!customDeath) All.Remove(this);
        }

        /// <summary>PlayerAsteroid::update 0xf7060: an asteroid destroyed by a hit (shot, rammed, a blast; its loot flag +0x48
        /// is set by the constructor and only mining clears it) leaves a crate: class A (quality 7) 4 % with 1 core (ore + 11,
        /// Novanium's 218), the others 20 % with 1-3 t of its ore; KIPlayer::createCrate(1) the rock container 0x421e
        /// asteroid_01_junk, (2) 0x421f asteroid_void_junk for Void Crystals (164). The asteroid's KIPlayer race is -1: no
        /// race rules on the capture.</summary>
        void DropAsteroidCrate()
        {
            bool classA = quality == 7 && CoreItem >= 0;   // (a class-A rock of an ore without a core drops its ore)
            if (UnityEngine.Random.Range(0, 100) > (classA ? 3 : 19)) return;
            var stack = new GoF2Remake.Data.ItemStack(classA ? CoreItem : oreItem, classA ? 1 : UnityEngine.Random.Range(0, 3) + 1);
            Crate.Spawn(transform.position, new[] { stack }, -1, oreItem == 164 ? Crate.LookVoidRock : Crate.LookRock);
        }

        /// <summary>A dead ship relaunched (KIPlayer::revive): full pools.</summary>
        public void Revive()
        {
            if (hitpoints != null)
            {
                hitpoints.hull = hitpoints.maxHull;
                hitpoints.shield = hitpoints.maxShield;
                hitpoints.RestoreShieldRechargeDelay(0f);
                hitpoints.armor = hitpoints.maxArmor;
                hitpoints.emp = hitpoints.maxEmp;
                hitpoints.empDisabled = false;
                hp = maxHp = hitpoints.maxHull;
            }
            else hp = maxHp;
            killedByNpc = killedByPlayerAlly = false;
            killedByRemote = false;
            remoteKiller = ulong.MaxValue;
            crate = null;
            if (isActiveAndEnabled && !All.Contains(this)) All.Add(this);
            if (isActiveAndEnabled && isAsteroid) AsteroidTargetGrid.Register(this);
        }
    }
}
