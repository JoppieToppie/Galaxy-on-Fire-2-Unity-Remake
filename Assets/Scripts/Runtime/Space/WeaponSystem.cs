// WeaponSystem.cs
// The player's weapons (weapons.md, weapons_special.md): one Gun per equipped weapon item on its ship mount
// (weapons_hd.json, Gun::setOffset(weaponPos[type][slot])), their projectiles, muzzle flashes, impacts and sounds.
//   Primary (MGame::OnUpdate -> PlayerEgo::shoot -> Player::shoot): while fire is held every primary gun fires on
//     its own reload; all together on the first frame, no alternation between mounts. Weapon mods (sort 28,
//     Ship::refreshValue, the last one wins): reload x (1 - attr39/100), damage x (1 + attr40/100), primaries only.
//   Beams (items 9-11, 228): hitscan on the nearest target inside the crosshair box, on screen and < 60000 units
//     (Radar::draw's KIPlayer+0x6f; other objects inside a +-24000 cube).
//   Secondary (MGame::OnTouchEnd, on release): Player::shoot first ignites every bomb in flight (EMP bombs, nukes,
//     ionizing), whatever is selected; otherwise the selected item's first ready gun fires. The selection
//     (PlayerEgo+0x10c, saved as Status+0xf4) keeps the item while it is mounted; no automatic switch when it runs empty.
//     Remake: a cycle key (G / controller D-pad right / the touch caption) instead of the HUD quick menu.
//     Ammo = the mounted stack's amount: 1 per missile / bomb / mine / blast, 1 per cluster salvo.
//   Hits: primary damage (attr 9) to the target; rockets / missiles / bombs kill asteroids instantly (9999). Area hits
//     (Gun::ignite) go the same way (hull damage + EMP); the shock blast pushes NPC ships away (PlayerFighter::initPush).
//   BombGun::update: in hardcore mode the player takes damage * clamp((mag/2 - d)/(mag/2) * 0.5, 0, 1) (shock blast x0.2).
//   The Liberator (179, attr 15 = 1; weapons_special.md 3.7): while it flies the stick steers the missile instead of the
//     ship (PlayerEgo::setRocketControl; the ship flies straight on its throttle), the camera follows it (camOffset
//     (0, 450, -1400), targetOffset (0, 0, 1700) around a point 350 ahead of it, world up, constant rumble 0.2) and its
//     engine loop (1116) plays; detonation (the next press, contact, 20 s) resets the camera. The turn rate was lost
//     (a: 1.5 rad/s at full stick).
// Input (Input System, editable in the inspector): fire = Left Ctrl / left mouse / gamepad right trigger,
// missile = F / right mouse / gamepad left trigger. Touch: FlightHud calls SetPrimaryHeld / FireSecondary.

using System;
using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.Visuals;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GoF2Remake.Flight
{
    /// <summary>Runtime view of a secondary item's ammunition across mounted hardpoints carrying that item.
    /// The underlying ItemStack amounts remain the save-game source of truth.</summary>
    public sealed class SecondaryAmmoPool
    {
        readonly List<ItemStack> stacks = new List<ItemStack>();

        public int Amount
        {
            get
            {
                long n = 0;
                foreach (var stack in stacks) if (stack != null) n += System.Math.Max(0, stack.amount);
                return n >= int.MaxValue ? int.MaxValue : (int)n;
            }
        }

        public bool HasAmmo => Amount > 0;

        public void AddStack(ItemStack stack)
        {
            if (stack != null && !stacks.Contains(stack)) stacks.Add(stack);
        }

        /// <summary>Consumes one round from the first non-empty saved stack; any mount can spend from the aggregate.</summary>
        public int ConsumeOne()
        {
            foreach (var stack in stacks)
                if (stack != null && stack.amount > 0) { stack.amount--; return 1; }
            return 0;
        }

        /// <summary>
        /// Adds rounds across all mounted stacks, keeping the per-hardpoint amounts balanced. This matters when either
        /// launcher is later demounted: its own saved stack leaves with it, while the remaining launcher keeps ammunition.
        /// Amounts remain in the existing ItemStacks, so no additional save data is needed.
        /// </summary>
        public int Add(int rounds)
        {
            if (rounds <= 0 || stacks.Count == 0) return 0;
            long remaining = rounds;
            int added = 0;
            while (remaining > 0)
            {
                int available = 0;
                foreach (var stack in stacks)
                    if (stack != null && stack.amount < int.MaxValue) available++;
                if (available == 0) break;

                long share = (remaining + available - 1) / available;
                bool changed = false;
                foreach (var stack in stacks)
                {
                    if (stack == null) continue;
                    long current = System.Math.Max(0, stack.amount);
                    long capacity = int.MaxValue - current;
                    if (capacity <= 0) continue;
                    int amount = (int)System.Math.Min(remaining, System.Math.Min(capacity, share));
                    if (amount <= 0) continue;
                    stack.amount = (int)(current + amount);
                    remaining -= amount;
                    added += amount;
                    changed = true;
                    if (remaining == 0) break;
                }
                if (!changed) break;
            }
            return added;
        }
    }

    [RequireComponent(typeof(ShipController))]
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public partial class WeaponSystem : MonoBehaviour
    {
        const float M = Gun.MetersPerUnit;
        const float BeamRangeUnits = 60000f, BeamObjectCubeUnits = 24000f;

        public bool useBuiltInInput = true;
        /// <summary>The flight HUD's PC cursor mode: true while the mouse is over one of its buttons, so a click there (the
        /// fire button's own, the boost, the menus...) isn't also the mouse's fire / missile binding.</summary>
        [System.NonSerialized] public System.Func<bool> mouseOverControls;
        internal System.Func<Target> SubsystemShortcutTarget;
        internal System.Action CycleLockedSubsystem;

        const float SubsystemDoubleTapSeconds = 0.25f;
        Gamepad pendingSecondaryPad;
        Target pendingSubsystemTarget;
        float pendingSecondaryUntil;
        // The controls are GameControls' (rebindable): FirePrimary, FireSecondary, SwitchSecondary.
        static InputAction firePrimaryAction => GameControls.FirePrimary;
        static InputAction fireSecondaryAction => GameControls.FireSecondary;
        static InputAction cycleSecondaryAction => GameControls.SwitchSecondary;
        static InputAction primaryGroupAction => GameControls.PrimaryGroup;
        [Range(0f, 1f)] public float shotVolume = 0.7f;

        class Rig
        {
            public GunRig visuals;
            public Gun gun => visuals.gun;
            public WeaponFx fx => visuals.fx;
            public AudioSource loop;
            /// <summary>The loop is ending after a release (LoopRelease): ms left of its fade-out, or -1 while it plays out.</summary>
            public bool releasing;
            public float fadeLeft, fadeTotal;
            /// <summary>Secondaries: the mounted ammo pool; same-item mounts share it when a mod opts in.</summary>
            public SecondaryAmmoPool ammo;
            /// <summary>Remake mods: the kit hardpoint's sound for this weapon (Modding.ModShipSounds), null = the weapon's own.</summary>
            public GoF2Remake.Modding.ModShipSounds.WeaponSound modSound;
        }

        readonly List<Rig> rigs = new List<Rig>();
        /// <summary>Every mounted gun (primaries and secondaries), for multiplayer's shot mirrors.</summary>
        public IEnumerable<Gun> Guns { get { foreach (var r in rigs) yield return r.gun; } }

        /// <summary>How the looping shot events end on Player::stopShooting (the FEV's LGCY data, fev_lgcy.py): "loop and play
        /// to end" (cannons, thermo guns, Hammerhead turrets: the shot in progress finishes, then the event's fade-out) or
        /// "loop and cutoff" (the DLC turrets, Sunfire, Matador, MD-12: the fade-out at once). By item: (play to end,
        /// fade-out ms). Stopping them dead cut a quick tap's shot short.</summary>
        static readonly Dictionary<int, (bool playToEnd, float fadeMs)> LoopRelease = new Dictionary<int, (bool, float)>
        {
            { 22, (true, 100f) }, { 23, (true, 80f) }, { 24, (true, 70f) }, { 25, (true, 60f) }, { 26, (true, 70f) },
            { 27, (true, 60f) }, { 28, (true, 150f) }, { 29, (true, 100f) }, { 30, (true, 100f) },
            { 47, (true, 80f) }, { 48, (true, 100f) }, { 49, (true, 100f) },
            { 180, (false, 100f) }, { 181, (false, 100f) }, { 182, (false, 100f) }, { 193, (false, 100f) },
            { 224, (false, 50f) }, { 230, (false, 0f) },
        };

        /// <summary>The shot loop after a release: plays its current shot to the end and / or fades out, then stops.</summary>
        void UpdateLoopRelease(Rig r, float dtMs)
        {
            var src = r.loop;
            if (!src.isPlaying) { r.releasing = false; src.loop = true; return; }
            if (!r.releasing)
            {
                r.releasing = true;
                var (playToEnd, fadeMs) = r.modSound != null ? (false, r.modSound.releaseMs)
                                        : LoopRelease.TryGetValue(r.gun.lookIndex, out var rule) ? rule : (true, 100f);
                src.loop = !playToEnd;   // play to end: this pass is the last one
                r.fadeLeft = playToEnd ? -1f : fadeMs;
                r.fadeTotal = Mathf.Max(1f, fadeMs);
                if (!playToEnd && fadeMs <= 0f) { src.Stop(); r.releasing = false; src.loop = true; }
                return;
            }
            if (r.fadeLeft < 0f) return;   // playing out; the fade-out itself is the clip's own tail
            r.fadeLeft -= dtMs;
            src.volume = LoopVolume(r) * Mathf.Clamp01(r.fadeLeft / r.fadeTotal);
            if (r.fadeLeft <= 0f) { src.Stop(); src.loop = true; r.releasing = false; }
        }

        Database db;
        // The mod setting is sampled when rigs are built. Ammo reporting must use the same mode as pool construction,
        // even if the active-mod list changes before this WeaponSystem is rebuilt.
        bool multipleSecondaryMountsEnabled;
        const float LiberatorTurnRadPerMs = 0.0015f;
        Rig liberator;
        Transform liberatorAnchor;
        AudioSource liberatorLoop, liberatorExtra;
        float liberatorBank;
        /// <summary>The Liberator is being steered (PlayerEgo+0x194): the HUD's hints and the ship's steering follow it.</summary>
        public bool SteeringMissile => liberator != null;
        /// <summary>The steered Liberator's position (Unity world), null when none: it wakes sleepers like the player.</summary>
        public static Vector3? GuidedRocket { get; private set; }
        Transform fxRoot;
        AudioSource shotSource;
        bool touchPrimary;
        /// <summary>A fire button pressed while the game was paused or the guns blocked (e.g. the mouse click on a dialogue's
        /// Next): ignored until it is released, so it neither fires when the game resumes nor launches a missile on release.</summary>
        bool primaryLatched, secondaryLatched;
        // Remake (Settings.KeyAutofire): the touch fire button's double-press autofire latch on the fire binding.
        bool keyAutofire;
        float lastKeyFirePress = -10f;

        /// <summary>The selected secondary item (-1 = none); the HUD shows it with its ammo.</summary>
        public int SelectedSecondary { get; private set; } = -1;
        /// <summary>Remaining missiles/rockets of the selected secondary weapon (-1 = none equipped).</summary>
        public int SecondaryAmmo
        {
            get
            {
                if (SelectedSecondary < 0) return -1;
                return AmmoOf(SelectedSecondary);
            }
        }
        public string SecondaryName => SelectedSecondary >= 0 ? UI.ItemInfo.ItemName(SelectedSecondary) : "";
        /// <summary>The mounted secondary items in mount order, each once (Hud::initHudMenu(1)'s list).</summary>
        public List<int> SecondaryItems() => SecondaryItems(new List<int>());
        /// <summary>The same into a list of the caller's (cleared first; the HUD's weapon strip asks every frame).</summary>
        public List<int> SecondaryItems(List<int> items)
        {
            items.Clear();
            foreach (var r in rigs) if (r.gun.isSecondary && !items.Contains(r.gun.itemIndex)) items.Add(r.gun.itemIndex);
            return items;
        }
        /// <summary>The remaining ammo of one mounted secondary item.</summary>
        public int AmmoOf(int item)
        {
            int n = 0;
            foreach (var r in rigs)
            {
                if (!r.gun.isSecondary || r.gun.itemIndex != item || r.ammo == null) continue;
                if (multipleSecondaryMountsEnabled) return r.ammo.Amount;
                n += r.ammo.Amount;   // vanilla: each hardpoint retains its own ammo stack
            }
            return n;
        }
        /// <summary>Remake (2026-11-02, the restock device after EVERSPACE 2's Secondaries Restock): 'rounds' more for the selected
        /// secondary's mounted stack; the rounds added (0: none selected).</summary>
        public int Restock(int rounds)
        {
            if (SelectedSecondary < 0 || rounds <= 0) return 0;
            foreach (var r in rigs)
                if (r.gun.isSecondary && r.gun.itemIndex == SelectedSecondary && r.ammo != null) return r.ammo.Add(rounds);
            return 0;
        }

        /// <summary>Remake mods (an anti-missile drone, NpcRoles): the nearest of this ship's live homing missiles within 'reachM' of
        /// 'from' is shot down (its burst as the point defense's); false = none in reach.</summary>
        public bool ShootDownMissile(Vector3 from, float reachM)
        {
            Gun best = null;
            int bi = -1;
            float bd = reachM * reachM;
            foreach (var r in rigs)
            {
                var g = r.gun;
                if (!g.isSecondary || !g.Homing || g.Mirror) continue;
                for (int i = 0; i < g.bullets.Length; i++)
                {
                    if (!g.IsActive(i)) continue;
                    float d = (g.bullets[i].position - from).sqrMagnitude;
                    if (d < bd) { bd = d; best = g; bi = i; }
                }
            }
            if (best == null) return false;
            PointDefense.Exploded?.Invoke(best.ShootDown(bi));
            return true;
        }

        /// <summary>The flight menu's pick (MGame::OnTouchEnd, keys 0x2000 / 0x4000 / 0x8000 / 0x10000).</summary>
        public void SelectSecondary(int item)
        {
            if (!SecondaryItems().Contains(item)) return;
            SelectedSecondary = item;
            Session.SelectedSecondary = item;
        }
        /// <summary>Remake (a player's wish, 2026-10-18; CooldownView): the selected secondary's reload 0..1, 1 = ready. Each
        /// mount reloads on its own (Gun.reloadAcc) and the next shot takes the first ready one, so the furthest along counts.</summary>
        public float SecondaryReload
        {
            get
            {
                float best = -1f;
                foreach (var r in rigs)
                    if (r.gun.isSecondary && r.gun.itemIndex == SelectedSecondary && r.ammo != null && r.ammo.HasAmmo)
                        best = Mathf.Max(best, r.gun.ReloadRate);
                return best < 0f ? 1f : best;
            }
        }
        /// <summary>More than one secondary item is mounted (the HUD offers the switch).</summary>
        public bool CanCycleSecondary
        {
            get
            {
                int? first = null;
                foreach (var r in rigs)
                {
                    if (!r.gun.isSecondary) continue;
                    if (!first.HasValue) first = r.gun.itemIndex;
                    else if (r.gun.itemIndex != first.Value) return true;
                }
                return false;
            }
        }
        /// <summary>No firing (the mining minigame blocks the guns, MGame::OnTouchBegin / OnTouchEnd).</summary>
        internal bool MenuBlocked { get; set; }
        public bool Blocked { get => blocked || WarpHeld || MenuBlocked; set => blocked = value; }
        bool blocked;
        /// <summary>Blocked as set, without the warp's hold: what a caller that puts the block back as it found it reads.</summary>
        public bool BlockSet => blocked;
        /// <summary>Remake: no firing in the warp (SpaceLevel.WarpHolds), apart from Blocked, which the menus clear.</summary>
        public bool WarpHeld { get; set; }
        /// <summary>The primary guns stay silent, the secondaries fire (the approach to an asteroid and the landing: the fire
        /// button aborts instead, Mining; missiles still go, MGame::OnTouchEnd).</summary>
        public bool PrimaryBlocked { get; set; }
        /// <summary>Raised when a player bullet hits something (the crosshair turns orange for 200 ms).</summary>
        public event Action Hit;
        /// <summary>Remake: a HUD message (a weapon overheated, heatShots).</summary>
        public event Action<string> Message;
        /// <summary>A bomb, mine or blast went off (the explosion's world position).</summary>
        public event Action<Vector3> Detonated;
        /// <summary>Remake (Flight.Device): a primary shot's damage on a ship (the strike charge fills from it).</summary>
        public event Action<float> PrimaryDamageDealt;
        /// <summary>Remake (the strike charge, PlayerDevices): the primary guns' damage x this.</summary>
        [NonSerialized] public float DamageBoost = 1f;
        /// <summary>Remake mods (FlightBonus.fullStopDamage, EVERSPACE 2's full-stop weapon bonus): the primary guns' damage x the
        /// flight model's factor while the ship stands still (FlightModel.WeaponDamageFactor).</summary>
        float FlightDamageFactor
        {
            get
            {
                if (shipController == null) shipController = GetComponent<ShipController>();
                return shipController != null && shipController.Model != null ? shipController.Model.WeaponDamageFactor : 1f;
            }
        }
        /// <summary>Locked target for homing missiles (the radar's ship lock, CombatRadar).</summary>
        public Target LockTarget { get; set; }
        /// <summary>The player's own hittable object: never hit by its own guns.</summary>
        public Target Owner
        {
            get => owner;
            set { owner = value; foreach (var r in rigs) r.gun.owner = value; }
        }
        Target owner;

        public bool HasPrimary => rigs.Exists(r => !r.gun.isSecondary);
        /// <summary>PlayerEgo::setTurretMode: the fire button fires the turret; primaries and secondaries are silent.</summary>
        [NonSerialized] public bool TurretView;
        /// <summary>The fire button is held this frame (not paused, not latched): the turret view fires with it.</summary>
        public bool FireHeld { get; private set; }
        /// <summary>Remake: asked every frame the fire button is held; true = it fires something else and the primary guns
        /// stay silent (Mining's beam mode: a mining beam on a locked asteroid).</summary>
        [NonSerialized] public Func<bool> FireClaimed;

        void Awake()
        {
            shotSource = gameObject.AddComponent<AudioSource>();
            shotSource.playOnAwake = false;
            shotSource.spatialBlend = 0f;
        }

        void OnDisable()
        {
            ClearSecondaryTap();
            StopLoops();
        }

        void OnDestroy()
        {
            if (fxRoot != null) Destroy(fxRoot.gameObject);
            GuidedRocket = null;
        }

        /// <summary>Remake debug (SpaceLevel.SwapPlayerShip): the guns again on another hull's mounts, the old ones' visuals,
        /// loops and pools gone (a swapped hull kept firing from the previous ship's mounts).</summary>
        public void Rebuild(Database db, int shipIndex, IList<ItemStack> equipment)
        {
            KillLiberator();
            StopLoops();
            foreach (var r in rigs) if (r.loop != null) Destroy(r.loop);
            rigs.Clear();
            if (fxRoot != null) Destroy(fxRoot.gameObject);
            Setup(db, shipIndex, equipment);
            Owner = owner;
        }

        /// <summary>Level::createPlayer: one gun per equipped primary/secondary item on the ship's mounts.</summary>
        public void Setup(Database db, int shipIndex, IList<ItemStack> equipment)
        {
            this.db = db;
            multipleSecondaryMountsEnabled = Settings.MultipleSecondaryMounts;
            fxRoot = new GameObject("Player weapon fx").transform;
            var primaryMounts = db.MountsOf(shipIndex, 0);
            var secondaryMounts = db.MountsOf(shipIndex, 1);
            // Ship::refreshValue, sort 28: the last mounted weapon mod sets both factors.
            float fireRate = 1f, damageFactor = 1f;
            foreach (var e in equipment)
            {
                var it = db.Item(e.item);
                if (it != null && it.categoryId == 28) { fireRate = 1f - it.Attr(39) / 100f; damageFactor = 1f + it.Attr(40) / 100f; }
            }
            // MGame::OnInitialize 0x1a6ebc -> PlayerEgo::pitchAllPrimaryGuns(1 - getFireRateFactor()) when it is >= 0: Gun+0xb0,
            // the raw FMOD pitch Player::playShootSound passes to FModSound::play (set only when != 0; raw x 4 = octaves,
            // EventI::getPitch). The Nirai Overdrive (+20 % fire rate) raises the primaries' shots by 0.8 octaves; the
            // Overcharge (-10 %) gives a negative value the original skips: no change (#76).
            primaryPitch = 1f - fireRate > 0f ? Mathf.Pow(2f, 4f * (1f - fireRate)) : 1f;
            // Level::createPlayer: each gun on the mount of its slot (Gun::setOffset(mounts[Ship::getSlotPos])), an empty slot
            // between two weapons leaving its mount empty (Hangar.MountOrder).
            var primaryOrder = Hangar.MountOrder(db, equipment, 0);
            var secondaryOrder = Hangar.MountOrder(db, equipment, 1);
            // Remake mods (ModHardpoints): a mount showing a kit's weapon model fires from that model's muzzle.
            var primaryItems = Modding.ModHardpoints.WeaponItems(db, equipment, false);
            var secondaryItems = Modding.ModHardpoints.WeaponItems(db, equipment, true);
            // One item can occupy several secondary hardpoints. When opted in, those rigs draw from one aggregate pool.
            // Its rounds stay in the saved ItemStack amounts, so docking and save/load need no extra persistence.
            var secondaryAmmo = new Dictionary<int, SecondaryAmmoPool>();
            // In slot order, like the original's walk over Ship+0x6c (the secondaries' selection order too).
            var guns = new List<(int e, int slot)>();
            for (int n = 0; n < primaryOrder.Count; n++) if (primaryOrder[n] >= 0) guns.Add((primaryOrder[n], n));
            for (int n = 0; n < secondaryOrder.Count; n++) if (secondaryOrder[n] >= 0) guns.Add((secondaryOrder[n], n));
            foreach (var (e, slot) in guns)
            {
                var item = db.Item(equipment[e].item);
                if (item == null) continue;
                bool secondary = item.type == "secondary";
                if (item.type != "primary" && !secondary) continue;
                var mounts = secondary ? secondaryMounts : primaryMounts;
                // Remake: more weapons than the model has mounts (a mod's or a Kaamo upgrade's extra slots) reuse the mounts in
                // turn, the ship's centre without any; they were skipped, so an extra secondary could be neither selected nor fired.
                var at = mounts.Count > 0 ? MountToLocal(mounts[slot % mounts.Count]) : Vector3.zero;
                if (mounts.Count > 0)
                {
                    var shown = (secondary ? secondaryItems : primaryItems)[slot % mounts.Count] ?? item;   // the mount's model is its first weapon's
                    at += Modding.ModHardpoints.MuzzleOffset(shipIndex, shown, secondary, mounts[slot % mounts.Count]);
                }
                var gun = new Gun(item, at, secondary);
                // Secondary launch behaviour belongs to the hardpoint, not the item or its cosmetic model rotation.
                // Primaries, turrets and NPC weapons retain their existing launch and homing behaviour.
                if (secondary && mounts.Count > 0)
                {
                    var mount = mounts[slot % mounts.Count];
                    gun.launchTurn = mount.LaunchTurn;
                    gun.homingDelayMs = Mathf.Max(0, mount.lockDelayMs);
                    gun.launchSpreadDeg = mount.LaunchSpread;
                }
                gun.Ignores = t => t.playerProof;   // multiplayer: through squadmates
                if (!secondary)
                {
                    // Level::createPlayer: damage = int(attr9 * damageFactor), reload = int(attr11 * fireRate), type-0 items only.
                    gun.damage = (int)(gun.damage * damageFactor * Career.More(Perk.Gunnery));   // remake: the career's Gunnery
                    gun.reloadMs = Mathf.Max(1f, (int)(gun.reloadMs * fireRate * Career.Less(Perk.RapidLoader)));   // ... and Rapid Loader
                    gun.reloadAcc = gun.reloadMs + 1f;
                }
                if (gun.isBeam && item.Attr(Modding.ItemStats.FixedBeamAttr) == 0)
                {
                    float tolerance = Mathf.Clamp(item.Attr(Gun.BeamAimToleranceAttr, 100), 0, 1000) * 0.01f;
                    if (tolerance > 0f) gun.AutoAim = () => BeamTarget(tolerance, gun);
                }
                if (gun.beamRadius > 0f) gun.BeamSweeps = t => t.isShip ? t.hostileToPlayer || t == LockTarget : !t.friendToPlayer;   // remake mods: a wide beam
                if (gun.heatShots > 0)   // remake mods: a gun that overheats (heatShots)
                    gun.OverheatStarted += g => Message?.Invoke(string.Format(Localization.Extra("weaponOverheated", "{0} overheated"),
                                                                              GameNames.Item(g.itemIndex)));
                gun.Guided = item.Attr(15) == 1;
                var rig = BuildRig(gun);
                if (secondary)
                {
                    SecondaryAmmoPool ammoPool;
                    if (multipleSecondaryMountsEnabled)
                    {
                        if (!secondaryAmmo.TryGetValue(item.index, out ammoPool))
                            secondaryAmmo[item.index] = ammoPool = new SecondaryAmmoPool();
                    }
                    else ammoPool = new SecondaryAmmoPool();   // vanilla: a separate pool for each mount
                    ammoPool.AddStack(equipment[e]);
                    rig.ammo = ammoPool;
                }
                rigs.Add(rig);
            }
            if (!MixedPrimaries()) PrimaryGroup = 0;
            // MGame::OnInitialize: keep the saved selection while that item is mounted, else the first secondary slot.
            int saved = Session.SelectedSecondary;
            SelectedSecondary = rigs.Exists(r => r.gun.isSecondary && r.gun.itemIndex == saved) ? saved
                              : rigs.Find(r => r.gun.isSecondary)?.gun.itemIndex ?? -1;
            Session.SelectedSecondary = SelectedSecondary;
        }

        /// <summary>Writes the remaining ammo back to the mounted stacks (they are the stacks themselves: nothing to copy).</summary>
        public void StoreAmmo() { }

        /// <summary>Mount position (game space, ship-relative) -> Unity ship space: (-x, y, z) * 0.05 (the models are
        /// imported mirrored and turned 180 degrees, so ship-local offsets flip x, not z).</summary>
        public static Vector3 MountToLocal(WeaponMount m) =>
            m.position_engine != null && m.position_engine.Length >= 3
                ? new Vector3(-m.position_engine[0], m.position_engine[1], m.position_engine[2]) * M
                : Vector3.zero;

        Rig BuildRig(Gun gun)
        {
            var rig = new Rig { visuals = new GunRig(gun, WeaponFx.Load(gun.itemIndex), fxRoot, FirePose) };
            rig.visuals.Tint(WeaponTint.For(Database.Shared.Item(gun.itemIndex), WeaponTint.PlayerColor()));   // the build's weapon colour
            rig.visuals.EnableTrails();   // RocketGun::setRadar: the player's rockets / missiles / thermo shots trail smoke
            rig.visuals.EnableMuzzleLights();   // remake (#386): lit only while the option is on
            var fx = rig.fx;
            // Remake mods: a kit ship's weapon model may bring its own sound (its shots, or a loop while held).
            rig.modSound = GoF2Remake.Modding.ModShipSounds.Weapon(Session.ShipIndex, Database.Shared.Item(gun.itemIndex));
            var ownLoop = rig.modSound?.loop?.Clip;
            if (ownLoop != null || (rig.modSound == null && fx != null && fx.shotLoops && fx.shot != null))
            {
                rig.loop = gameObject.AddComponent<AudioSource>();
                rig.loop.clip = ownLoop != null ? ownLoop : GoF2Remake.Modding.ModSounds.Get(fx.Shot);
                rig.loop.loop = true;
                rig.loop.playOnAwake = false;
                rig.loop.spatialBlend = 0f;
                if (!gun.isSecondary) rig.loop.pitch = primaryPitch;   // pitchAllPrimaryGuns
            }
            gun.owner = owner;
            gun.Hit += (i, target, point) => OnHit(rig, i, target, point);
            gun.BlastDetonation += (i, centre) => OnStructureBlast(gun, i, centre);
            // Scenery collision supplies the actual mesh body, not just a position near a gate.
            gun.SceneryImpact += (i, body, point) =>
            {
                if (body == null || !HullCollision.IsForcedExact(body)) return;
                var reportContact = GoF2Remake.World.SpaceHooks.ReportInfrastructureContact;
                uint shotId = gun.bullets[i].networkShotId;
                if (body.orbitalStructureId > 0 || body.orbitalStructureId is -1 or -2)
                    reportContact?.Invoke(GoF2Remake.World.InfrastructureContactKind.OrbitalStructure, body.orbitalStructureId, gun.itemIndex, shotId, point, point, false);
                else if (body.playerStationOrbit >= 0)
                    reportContact?.Invoke(GoF2Remake.World.InfrastructureContactKind.Station, body.playerStationOrbit, gun.itemIndex, shotId, point, point, false);
                else if (body.playerJumpgateOrbit >= 0)
                    reportContact?.Invoke(GoF2Remake.World.InfrastructureContactKind.Jumpgate, body.playerJumpgateOrbit, gun.itemIndex, shotId, point, point, false);
            };
            gun.AreaHit += (target, dmg, emp, center) => OnAreaHit(rig, target, dmg, emp, center);
            gun.Ignited += point => OnIgnited(rig, point);
            gun.Expired += _ => Session.RocketAsteroids = 0;   // Gun::update: a rocket / missile ran out (medal 41)
            return rig;
        }

        // ---- input ------------------------------------------------------------------------------------------

        /// <summary>Touch: hold to fire the primary guns.</summary>
        public void SetPrimaryHeld(bool held)
        {
            if (held && !touchPrimary) touchPressedFrame = Time.frameCount;
            touchPrimary = held;
        }

        int touchPressedFrame = -1;

        /// <summary>The fire button went down this frame (keys, mouse, controller or touch), whether or not the guns may
        /// fire: the original's fire button is also the mining one (MGame::OnTouchBegin, Mining). A touch counts for two
        /// frames (the UI event may come after the reader's Update).</summary>
        public bool PrimaryPressedThisFrame =>
            (useBuiltInInput && firePrimaryAction.WasPressedThisFrame()) || Time.frameCount - touchPressedFrame <= 1;

        /// <summary>The press that stopped something (the asteroid approach) doesn't also fire: ignored until released
        /// (Hud::releaseAllKeys).</summary>
        public void SwallowPrimaryPress()
        {
            primaryLatched = true;
            keyAutofire = false;
            touchPrimary = false;
        }

        /// <summary>A held fire button fires at once (stopping the mining minigame keeps the fire key down: the guns shoot).</summary>
        public void ReleasePrimaryLatch() => primaryLatched = false;

        /// <summary>Touch / release of the missile button (MGame::OnTouchEnd -> Player::shoot(1)): detonate the bombs in
        /// flight, else fire the selected secondary.</summary>
        public bool FireSecondary()
        {
            if (Blocked || TurretView) return false;
            bool detonated = false;
            foreach (var r in rigs) if (r.gun.isSecondary && r.gun.BombInFlight) { r.gun.Detonate(); detonated = true; }
            if (detonated) return true;
            if (SelectedSecondary < 0) return false;
            foreach (var r in rigs)
            {
                if (!r.gun.isSecondary || r.gun.itemIndex != SelectedSecondary || r.ammo == null || !r.ammo.HasAmmo || Banned(r.gun)) continue;
                if (r.gun.kind == Gun.Kind.Sentry && !SentryGun.CanDeploy) return false;   // Level+0x6c > 2: refused, no cost
                if (Cheats.NoSecondaryCooldown) r.gun.reloadAcc = r.gun.WaitMs + 1f;   // remake debug: reloaded at once
                int b = Fire(r.gun);
                if (b < 0) continue;
                if (r.gun.kind == Gun.Kind.Sentry)
                {
                    // SentryGun::update: the deploy "bullet" places the next free sentry object; it isn't drawn.
                    SentryGun.Deploy(db, r.gun.itemIndex, r.gun.bullets[b].position, transform.rotation, FindAnyObjectByType<World.Traffic>());
                    r.gun.bullets[b].timer = -1e9f;
                }
                if (!Cheats.InfiniteAmmo) r.ammo.ConsumeOne();
                PlayShot(r);
                r.visuals.OnShot();
                AfterShot();
                Haptics.Play(Haptics.SecondaryFire);   // remake
                if (r.gun.Guided) StartLiberator(r);
                // Remake (#251): the last one fired, the next mounted secondary that still has ammo is selected (the empty one
                // stays in the strip, dimmed, until docking clears its slot: StationLevel).
                if (SecondaryAmmo == 0)
                    foreach (int other in SecondaryItems())
                        if (AmmoOf(other) > 0) { SelectSecondary(other); break; }
                return true;
            }
            return false;
        }

        /// <summary>Remake: the next mounted secondary item (the original picks it in the HUD quick menu).</summary>
        /// <summary>Remake (players' request 2026-10-16: "2 lasers and 2 EMPs and choose which to use, like your wingmen"):
        /// which primaries the fire button fires: 0 all (the original), 1 the damage guns, 2 the EMP guns. Kept per flight.</summary>
        public int PrimaryGroup { get; private set; }

        bool MixedPrimaries()
        {
            bool emp = false, dmg = false;
            foreach (var r in rigs) if (!r.gun.isSecondary) { if (IsEmpGun(r.gun)) emp = true; else dmg = true; }
            return emp && dmg;
        }

        /// <summary>Remake: a session bans the gun's item (GameHooks.SessionItemBanned, the server's "banitems").</summary>
        static bool Banned(Gun g) => GameHooks.SessionItemBanned != null && GameHooks.SessionItemBanned(g.itemIndex);

        /// <summary>A primary that only disables (EMP damage, no hull damage).</summary>
        public static bool IsEmpGun(Gun g) => g.emp > 0f && g.damage <= 0f;

        /// <summary>The fire button fires this primary (PrimaryGroup).</summary>
        public static bool InGroup(int group, Gun g) => group == 0 || (group == 2) == IsEmpGun(g);

        /// <summary>The "Switch primary weapons" key: all -> the damage guns -> the EMP guns -> all, only with both kinds
        /// mounted; the HUD names the choice.</summary>
        public void CyclePrimaryGroup()
        {
            if (!MixedPrimaries()) { PrimaryGroup = 0; return; }
            PrimaryGroup = (PrimaryGroup + 1) % 3;
            GetComponent<Navigation>()?.Post(PrimaryGroup == 0 ? Localization.Extra("primaryGroupAll", "Primary weapons: all")
                : PrimaryGroup == 1 ? Localization.Extra("primaryGroupDamage", "Primary weapons: damage guns")
                : Localization.Extra("primaryGroupEmp", "Primary weapons: EMP guns"));
        }

        public void CycleSecondary()
        {
            var items = new List<int>();
            foreach (var r in rigs) if (r.gun.isSecondary && !items.Contains(r.gun.itemIndex)) items.Add(r.gun.itemIndex);
            if (items.Count == 0) return;
            int i = items.IndexOf(SelectedSecondary);
            SelectedSecondary = items[(i + 1) % items.Count];
            Session.SelectedSecondary = SelectedSecondary;
        }

        void ClearSecondaryTap()
        {
            pendingSecondaryPad = null;
            pendingSubsystemTarget = null;
        }

        void UpdateSecondarySwitch()
        {
            if (Navigation.PressesBlocked || !useBuiltInInput || !cycleSecondaryAction.enabled)
            {
                ClearSecondaryTap();
                return;
            }

            float now = Time.unscaledTime;
            bool pressed = cycleSecondaryAction.WasPressedThisFrame();
            var pad = cycleSecondaryAction.activeControl?.device as Gamepad;
            bool dpadRight = pressed && pad != null && cycleSecondaryAction.activeControl == pad.dpad.right;
            var target = dpadRight ? SubsystemShortcutTarget?.Invoke() : null;

            if (pendingSecondaryPad != null)
            {
                if (!pendingSecondaryPad.added)
                    ClearSecondaryTap();
                else if (now >= pendingSecondaryUntil || pressed)
                {
                    bool doubleTap = now < pendingSecondaryUntil && dpadRight && pad == pendingSecondaryPad
                        && target != null && target == pendingSubsystemTarget;
                    ClearSecondaryTap();
                    if (doubleTap)
                    {
                        CycleLockedSubsystem?.Invoke();
                        return;
                    }
                    CycleSecondary();
                }
            }

            if (!pressed) return;
            if (target == null)
            {
                CycleSecondary();
                return;
            }
            pendingSecondaryPad = pad;
            pendingSubsystemTarget = target;
            pendingSecondaryUntil = now + SubsystemDoubleTapSeconds;
        }

        // ---- per frame ----------------------------------------------------------------------------------------

        void Update()
        {
            float dtMs = Time.deltaTime * 1000f * TimeExtender.PlayerFactor;
            // The game is paused (Time.timeScale 0: dialogues, the autopilot menu, the star map): no firing at all.
            // Blocked guns don't halt the turret view: it opens only where the turret may fire (PlayerTurret.GunsBlocked: docked at
            // an object), and the fire button is its trigger (FireHeld; the press used to be latched there, a player's report
            // at 135's mining plant).
            bool halted = (Blocked && !TurretView) || Navigation.InputHalted;
            bool primaryPressed = useBuiltInInput && firePrimaryAction.IsPressed();
            bool secondaryPressed = useBuiltInInput && fireSecondaryAction.IsPressed();
            if (halted) { primaryLatched |= primaryPressed; secondaryLatched |= secondaryPressed; }
            var mouse = Mouse.current;
            if (mouse != null && mouseOverControls != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame)
                && mouseOverControls())
            {
                if (mouse.leftButton.wasPressedThisFrame) primaryLatched |= primaryPressed;
                if (mouse.rightButton.wasPressedThisFrame) secondaryLatched |= secondaryPressed;
            }
            if (PrimaryBlocked) primaryLatched |= primaryPressed;
            // Remake option: a double press latches autofire, the next press releases it (and doesn't fire); a pause,
            // a dialogue, mining or a cutscene ends it. A click on a HUD button (latched above) doesn't count.
            if (halted || PrimaryBlocked || !Settings.KeyAutofire) keyAutofire = false;
            else if (useBuiltInInput && firePrimaryAction.WasPressedThisFrame() && !primaryLatched
                     && !AutofireLatch.Press(ref keyAutofire, ref lastKeyFirePress, Time.unscaledTime))
                primaryLatched = true;   // the releasing press is ignored until the button goes up
            if (!primaryPressed) primaryLatched = false;
            bool primaryHeld = !halted && !PrimaryBlocked && (touchPrimary || keyAutofire || (primaryPressed && !primaryLatched));
            FireHeld = primaryHeld;
            if (TurretView) primaryHeld = false;
            if (primaryHeld && FireClaimed != null && FireClaimed()) primaryHeld = false;   // the mining beam
            if (!halted && !TurretView && useBuiltInInput && fireSecondaryAction.WasReleasedThisFrame() && !secondaryLatched) FireSecondary();
            if (!secondaryPressed) secondaryLatched = false;
            UpdateSecondarySwitch();
            if (!Navigation.PressesBlocked && useBuiltInInput && primaryGroupAction.WasPressedThisFrame()) CyclePrimaryGroup();

            if (liberator != null) UpdateLiberator(dtMs);
            var cam = Camera.main;
            var homing = HomingLock();
            // Player::calcWeaponSounds 0xb00b0: only the first primary gun makes the shot sound (Player+0x10c). Remake option
            // (Settings.EachWeaponSound): the first gun of every primary weapon item, so a mixed loadout sounds each weapon.
            Rig soundRig = rigs.Find(x => !x.gun.isSecondary);
            bool each = Settings.EachWeaponSound;
            // A loop, not rigs.Find(y => ... x ...): that lambda captured 'x', a closure on every call (per shot, and every frame
            // while a looping gun is held).
            Rig FirstOfItem(int item)
            {
                foreach (var y in rigs) if (!y.gun.isSecondary && y.gun.itemIndex == item) return y;
                return null;
            }
            bool Sounds(Rig x) => x == soundRig || (each && !x.gun.isSecondary && FirstOfItem(x.gun.itemIndex) == x);
            foreach (var r in rigs)
            {
                var gun = r.gun;
                bool fires = primaryHeld && InGroup(PrimaryGroup, gun) && !Banned(gun);   // remake: the chosen primaries (PrimaryGroup), not a session's banned one
                if (!gun.isSecondary) gun.Charge(dtMs, fires);   // remake mods: a charge-up (chargeMs)
                if (!gun.isSecondary && fires && gun.Charged)
                {
                    // Remake debug: reloaded as fast as the bullet pool sustains (every frame emptied it in a burst).
                    if (Cheats.NoPrimaryCooldown && gun.reloadAcc >= gun.SustainedReloadMs) gun.reloadAcc = gun.WaitMs + 1f;
                    int b = Fire(gun);
                    if (b >= 0) OnShot(r, Sounds(r));
                }
                BulletBatch.Update(gun, dtMs, Target.All, homing, r.visuals, cam, transform.forward);   // (+ the visuals; the rig reads no reload)
                // remake (2026-11-04): overheated guns reload at Overheat.DamagedFactor (a rift's Overheated Systems)
                if (!gun.isSecondary && GoF2Remake.Flight.Overheat.Hot(GoF2Remake.Flight.Overheat.Slot.Primary))
                    gun.reloadAcc -= dtMs * (1f - GoF2Remake.Flight.Overheat.DamagedFactor);
                if (r.loop != null)
                {
                    bool firing = fires && !gun.isSecondary && Sounds(r);
                    if (firing)
                    {
                        // Held again while ending: it just carries on.
                        r.releasing = false;
                        r.loop.loop = true;
                        r.loop.volume = LoopVolume(r);
                        if (!r.loop.isPlaying)
                        {
                            r.loop.Play();
                            if (r.modSound?.shot != null) PlayShot(r);   // a mod loop's start (a beam's ignition)
                        }
                    }
                    else if (r.loop.isPlaying || r.releasing) UpdateLoopRelease(r, Time.unscaledDeltaTime * 1000f);
                }
            }
            UpdateSeekLoop();
        }

        /// <summary>Player::resetGunDelay(0) (PlayerEgo::dockToAsteroid / approachDockingPoint / dockToDockingPoint /
        /// dockToPlanet): the primaries start their reload over.</summary>
        public void ResetGunDelay()
        {
            foreach (var r in rigs) if (!r.gun.isSecondary) r.gun.reloadAcc = 0f;
        }

        /// <summary>RocketGun::seekEnemy 0x18bd70: missiles steer toward the lock while it isn't cloaked (+0x70). The original
        /// also needs it on screen (KIPlayer+0x72, set only by Radar::draw's projection) and the camera out of free look, a
        /// shortcut of its radar pass; remake: the missiles keep homing wherever the camera looks.</summary>
        Target HomingLock()
        {
            var t = LockTarget;
            return t != null && t.Alive && !t.cloaked ? t : null;
        }

        /// <summary>The beta bra launchers (Gun.seekNearest, wiki "Glitches"): the tractor beam's loop repeats while one of
        /// their shots flies.</summary>
        AudioSource seekLoop;
        void UpdateSeekLoop()
        {
            bool flying = false;
            foreach (var r in rigs) if (r.gun.seekNearest && r.gun.AnyActive()) { flying = true; break; }
            if (!flying) { if (seekLoop != null && seekLoop.isPlaying) seekLoop.Stop(); return; }
            if (seekLoop == null)
            {
                seekLoop = gameObject.AddComponent<AudioSource>();
                seekLoop.playOnAwake = false;
                seekLoop.loop = true;
                seekLoop.spatialBlend = 0f;
                seekLoop.clip = GoF2Remake.Modding.ModSounds.Get(CombatAssets.Load()?.tractorLoop);
            }
            seekLoop.volume = Settings.SfxVolume;
            if (seekLoop.clip != null && !seekLoop.isPlaying) seekLoop.Play();
        }
        ShipController shipController;
        /// <summary>Where the shots leave: the banked, tilted model (ShipController.visualModel) when the ship has one, so
        /// bullets and muzzle flashes follow the wings through a turn (the root never rolls); else the ship itself.</summary>
        Transform FirePose
        {
            get
            {
                if (shipController == null) shipController = GetComponent<ShipController>();
                return shipController != null && shipController.visualModel != null ? shipController.visualModel : transform;
            }
        }

        /// <summary>A shot from the mount on the banked model (FirePose: the wings' muzzles through a turn), flying along the
        /// ship's own heading: PlayerEgo::shoot -> Player::shoot passes the unbanked Player matrix to Gun::shootAt, so the
        /// bullets keep to the crosshair (taking the tilted model's heading put them 8-16 deg off the nose while pitching).</summary>
        /// Gun.ShotSpawn adds launch * mountLocal; the origin takes it back off so the shot leaves the model's mount (pose's)
        /// whichever way it flies (an aimed primary's launch rotation isn't the ship's; CodeRabbit, PR 31).
        Vector3 FireOrigin(Gun g, Transform pose, Quaternion launch) => pose == transform
            ? transform.position + transform.rotation * g.mountLocal - launch * g.mountLocal
            : pose.position + pose.rotation * g.mountLocal - launch * g.mountLocal;

        /// <summary>The locked ship's distance (m), 0 without one: how far off the shots cross a crosshair the guns follow.</summary>
        float LockMeters => LockTarget != null && LockTarget.Alive ? Vector3.Distance(transform.position, LockTarget.transform.position) : 0f;

        int Fire(Gun g)
        {
            // Mouse aim and Free flight's mouse steering turn the primary guns onto the crosshair, as EVERSPACE 2 (at the locked ship's distance:
            // its trace under the crosshair). Secondary launchers, lock-on missiles and turrets keep their own direction.
            var ship = shipController != null ? shipController : GetComponent<ShipController>();
            Quaternion rotation = !g.isSecondary ? ship.GunAimRotationAt(LockMeters) : transform.rotation;
            return g.TryFire(FireOrigin(g, FirePose, rotation), rotation);
        }

        /// <summary>One PIP per distinct primary ballistic profile. Matching mounts use their mean muzzle.</summary>
        public struct LeadProfile
        {
            public float speed, lifetime, beamRange;
            public bool beam;
            public Vector3 muzzle;
            public int count, item;
        }

        public void CollectLeadProfiles(List<LeadProfile> profiles)
        {
            profiles.Clear();
            var pose = FirePose;
            var rotation = transform.rotation;
            foreach (var rig in rigs)
            {
                var g = rig.gun;
                if (g.isSecondary || (!g.isBeam && !(g.kind == Gun.Kind.Laser || g.kind == Gun.Kind.Blaster ||
                    g.kind == Gun.Kind.AutoCannon || g.kind == Gun.Kind.Thermo || g.kind == Gun.Kind.ScatterGun))) continue;
                float speed = g.isBeam ? 0f : g.speedUnitsPerMs * Gun.MetersPerUnit * 1000f;
                float lifetime = g.isBeam ? 0f : g.lifetimeMs * 0.001f;
                float beamRange = g.isBeam ? g.beamReach * Gun.MetersPerUnit : 0f;
                if (!g.isBeam && (!(speed > 0f) || !(lifetime > 0f))) continue;
                Vector3 muzzle = g.ShotSpawn(FireOrigin(g, pose, rotation), rotation);
                int match = -1;
                for (int i = 0; i < profiles.Count; i++)
                {
                    var p = profiles[i];
                    if (p.beam == g.isBeam && p.speed == speed && p.lifetime == lifetime && p.beamRange == beamRange)
                    { match = i; break; }
                }
                if (match < 0) profiles.Add(new LeadProfile { speed = speed, lifetime = lifetime, beamRange = beamRange,
                    beam = g.isBeam, muzzle = muzzle, count = 1, item = g.itemIndex });
                else
                {
                    var p = profiles[match];
                    p.muzzle += muzzle;
                    p.count++;
                    profiles[match] = p;
                }
            }
            for (int i = 0; i < profiles.Count; i++)
            {
                var p = profiles[i];
                p.muzzle /= p.count;
                profiles[i] = p;
            }
        }

        void OnShot(Rig r, bool sound = true)
        {
            if (r.loop == null && sound) PlayShot(r);
            r.visuals.OnShot();
            AfterShot();
            Haptics.Play(Haptics.PrimaryShot);   // remake: a light tick on the controller
        }

        VolatileCargo volatileCargo;
        ChaseCamera chaseCam;
        /// <summary>The primaries' shot pitch (Gun+0xb0, pitchAllPrimaryGuns): a weapon mod speeding up the fire rate raises it.</summary>
        float primaryPitch = 1f;

        /// <summary>Player::shoot: every shot + 0.008 on the volatile meter; Gun::shootAt: TargetFollowCamera::hitSmall
        /// (50 ms, +-2 units).</summary>
        void AfterShot()
        {
            if (volatileCargo == null) volatileCargo = GetComponent<VolatileCargo>();
            volatileCargo?.Add(0.008f);
            if (chaseCam == null && Camera.main != null) chaseCam = Camera.main.GetComponent<ChaseCamera>();
            if (chaseCam != null && chaseCam.enabled) chaseCam.Shake(50f, 2f);
        }

        /// <summary>A shot loop's volume: the weapon's, or a mod hardpoint loop's own.</summary>
        float LoopVolume(Rig r) => (r.modSound?.loop != null ? r.modSound.loop.vol0 : shotVolume) * Settings.SfxVolume;

        void PlayShot(Rig r)
        {
            if (r.modSound?.shot is GoF2Remake.Modding.ModShipSounds.Sound own)
            {
                // Remake mods: the kit hardpoint's shot (one of its files, a random pitch in its range).
                if (own.Clip is AudioClip ownClip)
                    ShotVoices.Play(ownClip, own.vol0 * Settings.SfxVolume, own.RandomPitch * (r.gun.isSecondary ? 1f : primaryPitch));
                return;
            }
            var clip = r.fx != null ? r.fx.Shot : null;
            // Two voices per shot sound (FEV max_playbacks); the primaries at the weapon mod's pitch (pitchAllPrimaryGuns).
            if (clip != null) ShotVoices.Play(clip, shotVolume * Settings.SfxVolume, r.gun.isSecondary ? 1f : primaryPitch);
        }

        /// <summary>Radar::draw's auto-aim flag (KIPlayer+0x6f) for the beams: the nearest target (to the player) on screen,
        /// inside the +-w/16 box around the crosshair, within 60000 units (ships) or a +-24000 cube (other objects). Never an
        /// asteroid (a player's report): Radar::draw sets the flag only in its loop over Level::getEnemies, its asteroid loop never does.
        /// Remake (#100), with the Smart target lock (Settings.OriginalTargetLock off, the default): a friendly or neutral ship
        /// only when it is the radar's lock (LockTarget); the beam snapped onto the nearest ship whatever its side, and a
        /// friendly flying between the player and the enemy took the shots and turned its race.</summary>
        // Stock guns retain their original asymmetric acquisition limits; explicit beam reach is spherical.
        public static bool BeamTargetInRange(Vector3 offset, bool isShip, Gun gun)
        {
            if (gun.hasCustomBeamReach)
                return offset.sqrMagnitude <= Mathf.Pow(gun.beamReach * M, 2f);
            return isShip ? offset.sqrMagnitude < Mathf.Pow(BeamRangeUnits * M, 2f)
                          : Mathf.Abs(offset.x) < BeamObjectCubeUnits * M &&
                            Mathf.Abs(offset.y) < BeamObjectCubeUnits * M &&
                            Mathf.Abs(offset.z) < BeamObjectCubeUnits * M;
        }

        Target BeamTarget(float tolerance, Gun gun)
        {
            bool smart = !Settings.OriginalTargetLock;
            var cam = Camera.main;
            if (cam == null) return null;
            var view = GetComponent<FreeLookCamera>();
            var offset = Modding.ModShipView.CrosshairOffset(db?.Ship(Session.ShipIndex), view != null && view.FirstPersonActive);
            // Free-look locks can use the camera centre, but forward weapons retain their ship-local aim reference.
            // Guns that follow the crosshair: where they point (the crosshair, or the edge of their reach).
            var ship = shipController != null ? shipController : GetComponent<ShipController>();
            var aim = cam.WorldToScreenPoint(ship != null && ship.GunsFollowCrosshair
                ? ChaseCamera.AimOrigin(transform) + ship.GunAimRotation * Vector3.forward * Modding.ModShipView.CrosshairMeters
                : CombatRadar.ShipCrosshairWorldPoint(transform, offset));
            float box = Screen.width / 16f * tolerance, best = float.MaxValue;
            Target found = null;
            foreach (var t in Target.All)
            {
                if (t == null || t == owner || !t.Alive || t.untargetable || !t.isActiveAndEnabled || t.playerProof) continue;   // multiplayer: squadmates
                if (t.isAsteroid || !CombatRadar.PlayerDetects(t)) continue;   // beam auto-aim needs sensor contact
                if (smart && t.isShip && !t.hostileToPlayer && t != LockTarget) continue;
                if (t.netPilot && !Settings.BeamAimPlayers) continue;   // remake: the session's rule (lasers in PvP)
                var d = t.transform.position - transform.position;
                if (!BeamTargetInRange(d, t.isShip, gun)) continue;
                var p = cam.WorldToScreenPoint(t.transform.position);
                if (p.z <= 0f || Mathf.Abs(p.x - aim.x) >= box || Mathf.Abs(p.y - aim.y) >= box) continue;
                float dist = d.sqrMagnitude;
                if (dist < best) { best = dist; found = t; }
            }
            return found;
        }

        void OnHit(Rig r, int bullet, Target target, Vector3 point)
        {
            // Rockets, missiles and bombs destroy asteroids outright; everything else deals its damage (attr 9).
            bool missile = r.gun.isSecondary;
            bool wasAlive = target.Alive;
            target.lastPlayerWeapon = r.gun.itemIndex;
            float damage = missile && target.isAsteroid ? 9999f
                : missile ? r.gun.damage * GoF2Remake.Flight.Overheat.Factor(GoF2Remake.Flight.Overheat.Slot.Secondary)   // (remake: overheated, Overheat)
                : r.gun.damage * DamageBoost * FlightDamageFactor;
            if (!missile && wasAlive && target.isShip) PrimaryDamageDealt?.Invoke(damage);
            if (Cheats.OneHitKills && !target.isPlayer) damage = 99999999f;
            var shot = r.gun.bullets[bullet];
            target.Damage(damage, false, shot.velocity, r.gun.shieldFactor, r.gun.damageType, shot.networkSourceObjectId, shot.networkShotId);
            if (r.gun.slowMs > 0f && target.Alive && !target.isPlayer) target.SlowBy?.Invoke(r.gun.slowMs, r.gun.slowFactor, r.gun.slowFreeze);   // remake mods: slowMs (slowFreeze: no turning)
            // remake mods (2026-11-02): EVERSPACE 2's corrosion / infestation and destabilization (TargetDebuffs)
            if (target.Alive && target.isShip && !target.isPlayer)
            {
                if (r.gun.dotDamage > 0f && r.gun.dotMs > 0f) TargetDebuffs.For(target).AddDot(r.gun.dotDamage, r.gun.dotMs, r.gun.itemIndex);
                if (r.gun.vulnerablePercent > 0f && r.gun.vulnerableMs > 0f) TargetDebuffs.For(target).AddVulnerability(r.gun.vulnerablePercent, r.gun.vulnerableMs);
            }
            if (wasAlive && !target.Alive && target.isAsteroid) { Session.AsteroidsDestroyed++; CountAsteroidMedals(r.gun); }   // Status+0xd8
            ApplyEmp(target, (int)r.gun.emp);
            r.visuals.ShowImpact(point);
            Hit?.Invoke();
        }

        /// <summary>Only a blast that actually reaches a shown, precise gate mesh reports its
        /// closest contact point. The server rechecks the recorded projectile and damage formula.</summary>
        static void OnStructureBlast(Gun gun, int bullet, Vector3 centre)
        {
            if (gun == null || gun.magnitude <= 0f || bullet < 0 || bullet >= gun.bullets.Length) return;
            uint shotId = gun.bullets[bullet].networkShotId;
            var reportContact = GoF2Remake.World.SpaceHooks.ReportInfrastructureContact;
            if (reportContact == null || shotId == 0) return;
            float radius = gun.magnitude * M;
            Physics.SyncTransforms();  // bombs can detonate on expiry without a preceding hull cast
            foreach (var body in HullCollision.ForcedExactBodies)
            {
                if (body == null || (body.playerJumpgateOrbit < 0 && body.playerStationOrbit < 0 && body.orbitalStructureId <= 0 && body.orbitalStructureId is not (-1 or -2)) ||
                    !HullCollision.IsForcedExact(body) || !body.Collides) continue;
                float nearest = radius;
                Vector3 surface = default;
                bool found = false;
                foreach (var collider in body.colliders)
                {
                    if (collider == null || !collider.enabled || !HullCollision.Shown(collider)) continue;
                    Vector3 candidate;
                    if (body.playerStationOrbit >= 0 || body.orbitalStructureId > 0 || body.orbitalStructureId is -1 or -2)
                    {
                        if (!HullCollision.SphereContact(collider, centre, radius, out candidate)) continue;
                    }
                    else candidate = collider.ClosestPoint(centre);
                    float distance = Vector3.Distance(centre, candidate);
                    if (distance > nearest) continue;
                    nearest = distance;
                    surface = candidate;
                    found = true;
                }
                if (!found) continue;
                if (body.orbitalStructureId > 0 || body.orbitalStructureId is -1 or -2)
                    reportContact(GoF2Remake.World.InfrastructureContactKind.OrbitalStructure, body.orbitalStructureId, gun.itemIndex, shotId, centre, surface, true);
                else if (body.playerStationOrbit >= 0)
                    reportContact(GoF2Remake.World.InfrastructureContactKind.Station, body.playerStationOrbit, gun.itemIndex, shotId, centre, surface, true);
                else reportContact(GoF2Remake.World.InfrastructureContactKind.Jumpgate, body.playerJumpgateOrbit, gun.itemIndex, shotId, centre, surface, true);
            }
        }

        /// <summary>Gun::calcCharacterCollision on an asteroid: a rocket / missile / cluster missile / ionizing missile
        /// (sorts 4, 5, 40, 34) counts toward 41 Asteroid Hazard (Status+0x12c, reset when a rocket runs out), the Liberator
        /// (0xb3) toward 44 Hot Shot (+0x144, reset when one is fired).</summary>
        static void CountAsteroidMedals(Gun g)
        {
            bool rocket = g.kind == Gun.Kind.Rocket || g.kind == Gun.Kind.Missile || g.kind == Gun.Kind.ClusterMissile || g.kind == Gun.Kind.Ionizing;
            if (rocket && !Achievements.Has(41)) Achievements.Elite(41, ++Session.RocketAsteroids);
            else if (g.itemIndex == 179 && !Achievements.Has(44)) Achievements.Elite(44, ++Session.LiberatorAsteroids);
        }

        /// <summary>Gun::ignite on one target: hull damage and EMP, the shock blast's push.</summary>
        void OnAreaHit(Rig r, Target target, int dmg, int emp, Vector3 center)
        {
            bool wasAlive = target.Alive;
            target.lastPlayerWeapon = r.gun.itemIndex;
            if (Cheats.OneHitKills && !target.isPlayer && dmg > 0) dmg = 99999999;
            if (dmg > 0)
            {
                var shot = r.gun.AreaShot;
                target.Damage(dmg, false, (target.transform.position - center).normalized,
                    r.gun.damageType == DamageType.None ? 1f : r.gun.shieldFactor, r.gun.damageType,
                    shot.networkSourceObjectId, shot.networkShotId);
            }
            if (wasAlive && !target.Alive && target.isAsteroid)
            {
                Session.AsteroidsDestroyed++;
                // Gun::ignite: an asteroid in the Liberator's blast (medal 44 Hot Shot).
                if (r.gun.itemIndex == 179 && !Achievements.Has(44)) Achievements.Elite(44, ++Session.LiberatorAsteroids);
            }
            ApplyEmp(target, emp);
            if (r.gun.kind == Gun.Kind.ShockBlast && target.isShip)
                target.GetComponent<World.NpcShip>()?.InitPush(center, r.gun.magnitude * M);
            if (dmg > 0) Hit?.Invoke();
        }

        public System.Func<int, (ulong source, uint id)> RegisterDeviceHit;

        /// <summary>Remake (Flight.Device, PlayerDevices): a device's damage and EMP on one target, credited to the player
        /// like a shot of 'item' (the kill, standing, the crosshair's hit flash).</summary>
        public void DeviceHit(Target target, float damage, int emp, Vector3 direction, int item, float shieldFactor = 1f)
        {
            if (target == null || !target.Alive) return;
            target.lastPlayerWeapon = item;
            if (Cheats.OneHitKills && !target.isPlayer && damage > 0f) damage = 99999999f;
            if (damage > 0f)
            {
                var type = item >= 0 && GoF2Remake.Data.Database.Shared.Item(item) is GoF2Remake.Data.ItemData it
                    ? (DamageType)Mathf.Clamp(it.Attr(Gun.DamageTypeAttr), 0, 2) : DamageType.None;
                var shot = type != DamageType.None && target.RemoteHit != null && RegisterDeviceHit != null ? RegisterDeviceHit(item) : default;
                target.Damage(damage, false, direction, shieldFactor, type, shot.source, shot.id);
            }
            ApplyEmp(target, emp);
            if (damage > 0f) Hit?.Invoke();
        }

        /// <summary>Player::damageEmp (EMP weapons): disabling a ship of races 0..3 costs standing 2 (applyDelict).</summary>
        /// <summary>Player::damageEmp 0xaf834 from the player's weapons: the friendly-fire rules first (NpcShip.OnPlayerEmp),
        /// then the EMP; a disabled ship costs standing (Standing::applyDisable, not for asteroids / Wanted criminals).</summary>
        static void ApplyEmp(Target target, int emp)
        {
            if (emp <= 0 || target.playerProof || target.phased) return;   // phased: a phase cloak
            if (target.RemoteEmp != null) { if (target.Alive) target.RemoteEmp(emp); return; }   // multiplayer: its owner's game
            if (target.hitpoints == null || !target.isShip || !target.Alive) return;
            var npc = target.GetComponent<World.NpcShip>();
            npc?.BreakCloak();   // remake (Settings.EmpBreaksCloak): a Specter's cloak drops, even on a ship already disabled
            if (target.hitpoints.emp <= 0 || target.hitpoints.hull <= 0) return;   // already disabled
            npc?.OnPlayerEmp(emp);
            if (!target.hitpoints.DamageEmp(emp)) return;
            if (npc != null) npc.OnPlayerDisabled();
            else if (target.race >= 0 && target.race <= 3 || Modding.ModRaces.Is(target.race)) Standing.ApplyDelict(target.race, 2);
        }

        /// <summary>BombGun / MineGun / ObjectGun: the explosion, the counter, hardcore self-damage.</summary>
        void OnIgnited(Rig r, Vector3 point)
        {
            var gun = r.gun;
            r.visuals.ShowBlast(point, transform.forward);
            if (gun.scatter) return;
            if (gun.kind == Gun.Kind.Nuke) Session.BombsDetonated++;   // Status+200
            if (owner != null && (gun.IsBomb || gun.kind == Gun.Kind.ShockBlast))
            {
                // BombGun::update 0x17116c at ignition: f by the player's distance (the shock blast at the ship itself).
                float half = gun.magnitude * 0.5f;
                float d = gun.kind == Gun.Kind.ShockBlast ? 0f : (point - transform.position).magnitude / M;
                float f = Mathf.Clamp01((half - d) / half * 0.5f) * (gun.kind == Gun.Kind.ShockBlast ? 0.2f : 1f);
                if ((Session.IsExtreme || Settings.OwnBlastDamage) && f > 0f && gun.damage > 0f) owner.Damage((int)(f * gun.damage), false, (transform.position - point).normalized);
                // PlayerEgo::addNukeVolatileForce: the volatile goods' meter + 3 f (a nuke at the ship: + 1.5).
                if (f > 0f) GetComponent<VolatileCargo>()?.Add(3f * f);
            }
            Detonated?.Invoke(point);
        }

    }
}
