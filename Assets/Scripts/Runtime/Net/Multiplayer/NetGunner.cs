// NetGunner.cs
// Remake-only (multiplayer): gunner seats. Squadmates man another pilot's turrets, one gunner a turret (a ship can carry
// several): the pilot flies, the gunners aim and fire. A seat is taken in the hangar (the user's wish 2026-11-30:
// switching to another ship's turret mid space makes no sense): "/gunner <pilot> [n]" (turret n, else the first free one)
// or a Gunner / Turret N button on the squad window's row while both are docked at the same station; Leave turret, or
// "/gunner" alone, leaves it, only in a hangar (the user's wish: the gunner travels with the pilot). From then on the
// gunner launches when the pilot does (no launch of their own, HoldsLaunch) and docks when the pilot docks in that orbit;
// the pilot's ship destroyed destroys the gunner's too. The server holds the seat (NetPlayer.GunnerOf + GunnerTurret, the pilot's slot-2 mount, server-written) and checks
// it (Check) at the request and every frame after: squadmates, both at that station (docked or in its orbit), no arena
// match, the pilot alive, that mount a gun turret, nobody else on it; failing (the pilot jumping elsewhere, destroyed,
// leaving the squad or the game), the seat ends.
// The gunner's game, in space with the pilot: the own ship is parked inside the pilot's (hidden for everyone through
// NetPlayer's 'visible', invulnerable, untargetable and without collisions through SpaceHooks.Gunner; its guns, turrets
// and free look off), and it gets the turret view on the pilot's ship (a copy of that turret on their model, turned by
// the stick at the turret's own rates, the camera on it as PlayerTurret's view). The barrel's direction and the fire
// button go up ~15 times a second (GunnerAimUpRpc, unreliable, NetRateLimit.Kind.Gunner) for the server to pass to the
// pilot's game, where the real turret on that mount turns to it and fires while the gunner holds fire
// (PlayerTurret.Gunner): no auto aim and no turret view on it meanwhile; the pilot's other turrets work as before. The
// shots and hits are the pilot's own (their guns, their mirrors, their kills).

using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.World;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class NetGunner
    {
        public const ulong None = ulong.MaxValue;
        const float SendSeconds = 1f / 15f, StaleFireSeconds = 0.5f, TurnDegreesPerSecond = 90f, PitchLimit = 80f;

        public enum Seat { Ok, NotSquad, NotHere, NotDocked, NoTurret, Taken, Busy }

        // The gunner's side
        static ulong announced = None;   // the seat this game last told the player about (pilot, mount)
        static int announcedMount = -1;
        static string announcedName = "";
        static ulong seatedIn = None;    // the pilot this game sits with in space (set up) ...
        static int seatedMount = -1;     // ... at this turret mount
        static SpaceLevel seatLevel;
        static Transform anchor;         // the camera's anchor: on the turret copy's gun, else on the pilot's ship
        static TurretCore view;          // the turret copy the stick turns (null: an orbit camera around the ship)
        static GameObject hiddenTurret;  // the pilot model's own still turret, hidden while the copy shows
        static bool hangs;
        static ChaseCamera chase;
        static float yaw, pitch, radius, nextSend;
        static bool sentFire, launched, docked, autoTravel;
        static float launchNoticeAt = -10f;
        // The pilot's side: the gunners here, each mount's last aim
        static readonly HashSet<ulong> gunnersHere = new HashSet<ulong>();
        static readonly HashSet<ulong> gunnersNow = new HashSet<ulong>();
        static readonly Dictionary<int, (ulong gunner, Vector3 aim, bool fire, float at)> aims = new Dictionary<int, (ulong, Vector3, bool, float)>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Clear();

        /// <summary>NetGame.Leave: no seat into the next session.</summary>
        public static void Clear()
        {
            announced = None; announcedMount = -1; announcedName = ""; seatedIn = None; seatedMount = -1; seatLevel = null;
            anchor = null; view = null; hiddenTurret = null; chase = null; launched = docked = false;
            gunnersHere.Clear(); aims.Clear();
        }

        /// <summary>The rule (server and the asking game alike). A new seat: both docked at the same station; held: both at
        /// that station, docked or in its orbit (one launching or docking before the other). Squadmates, no arena match, the
        /// pilot alive, the chosen mount a gun turret (not a plasma collector), nobody else on it ('taken'), neither of them
        /// manning another pilot or manned by someone ('busy').</summary>
        public static Seat Refusal(bool mates, bool sameStation, bool newSeat, bool bothDocked, bool arena, bool pilotAlive,
                                   bool gunTurret, bool taken, bool busy)
        {
            if (!mates) return Seat.NotSquad;
            if (!sameStation || arena) return newSeat ? Seat.NotDocked : Seat.NotHere;
            if (newSeat && !bothDocked) return Seat.NotDocked;
            if (!pilotAlive) return Seat.NotHere;
            if (!gunTurret) return Seat.NoTurret;
            if (taken) return Seat.Taken;
            return busy ? Seat.Busy : Seat.Ok;
        }

        /// <summary>An aim from a gunner's game: a finite direction of about unit length.</summary>
        public static bool ValidAim(Vector3 v) => NetGuard.Finite(v) && v.sqrMagnitude > 0.25f && v.sqrMagnitude < 4f;

        /// <summary>'gunner' may take (newSeat) or keep the seat at 'pilot''s turret on 'mount'.</summary>
        public static Seat Check(NetPlayer gunner, NetPlayer pilot, int mount, bool newSeat) => Check(gunner, pilot, mount, newSeat, out _);

        static Seat Check(NetPlayer gunner, NetPlayer pilot, int mount, bool newSeat, out NetPlayer sitting)
        {
            sitting = null;
            if (gunner == null || pilot == null || gunner == pilot) return Seat.NotSquad;
            bool busy = pilot.GunnerOf != None;   // the pilot mans a turret itself
            foreach (var q in NetPlayer.All)
            {
                if (q == null || q == gunner || !q.IsSpawned) continue;
                if (q.GunnerOf == pilot.OwnerClientId && q.GunnerTurret == mount) sitting = q;
                if (q.GunnerOf == gunner.OwnerClientId) busy = true;   // the gunner has gunners of their own
            }
            bool placed = (gunner.InSpace || gunner.InHangar) && (pilot.InSpace || pilot.InHangar);
            return Refusal(NetSquad.Same(gunner, pilot), placed && gunner.Station == pilot.Station, newSeat, gunner.InHangar && pilot.InHangar,
                           NetArena.IsArenaOrbit(pilot.Station), pilot.InHangar || pilot.Hull > 0f, GunTurretMounts(pilot).Contains(mount),
                           sitting != null, busy);
        }

        /// <summary>The slot-2 mounts of the pilot's gun turrets (category 8), in mount order: turret 1, 2 ...</summary>
        public static List<int> GunTurretMounts(NetPlayer p)
        {
            var list = new List<int>();
            var items = p.TurretItems;
            for (int m = 0; m < items.Length; m++)
                if (items[m] >= 0 && Database.Shared.Item(items[m]) is ItemData it && it.categoryId == 8) list.Add(m);
            return list;
        }

        /// <summary>Someone mans 'pilot''s turret on 'mount' (the squad window leaves its button out).</summary>
        public static bool Manned(NetPlayer pilot, int mount)
        {
            foreach (var q in NetPlayer.All)
                if (q != null && q.IsSpawned && q.GunnerOf == pilot.OwnerClientId && q.GunnerTurret == mount) return true;
            return false;
        }

        /// <summary>"/gunner [pilot [n]]" and the squad window's buttons: take the seat at 'pilot''s turret 'number' (1 = the
        /// first gun turret; 0 = the first free one), or leave the seat (no pilot, or the seat at that one). A message, null
        /// when the server's answer (the seat changing) brings it.</summary>
        public static string Toggle(NetPlayer pilot, int number = 0)
        {
            var me = NetPlayer.Local;
            if (me == null) return null;
            var mounts = pilot != null ? GunTurretMounts(pilot) : new List<int>();
            int mount = number > 0 && number <= mounts.Count ? mounts[number - 1] : -1;
            if (me.GunnerOf != None && (pilot == null || (pilot.OwnerClientId == me.GunnerOf && (number <= 0 || mount == me.GunnerTurret))))
            {
                if (!me.InHangar) return X("mpGunnerLeaveHangar", "You can leave the gunner seat only in a hangar.");
                me.RequestGunnerSeat(None, -1);
                return null;
            }
            if (pilot == null) return X("mpGunnerNone", "You aren't in a gunner seat. /gunner <squadmate> mans their turret.");
            if (mounts.Count == 0) return Text(Seat.NoTurret, pilot.DisplayName);
            if (number > mounts.Count) return string.Format(X("mpGunnerNoSuchTurret", "{0} has {1} turrets: /gunner {0} 1 to {1}."), pilot.DisplayName, mounts.Count);
            if (mount < 0) { int free = mounts.FindIndex(m => !Manned(pilot, m)); mount = mounts[free >= 0 ? free : 0]; }
            var why = Check(me, pilot, mount, true, out var sitting);
            if (why != Seat.Ok) return Text(why, pilot.DisplayName, sitting != null ? sitting.DisplayName : "?");
            me.RequestGunnerSeat(pilot.OwnerClientId, mount);
            return null;
        }

        public static string Text(Seat why, string pilot, string sitting = "?") => why switch
        {
            Seat.NotSquad => X("mpGunnerNotSquad", "You can only man a squadmate's turret."),
            Seat.NotHere => X("mpGunnerNotHere", "You both must be at the same station or in its orbit (not in an arena match)."),
            Seat.NotDocked => X("mpGunnerNotDocked", "Take a gunner seat in the hangar: both of you docked at the same station."),
            Seat.NoTurret => string.Format(X("mpGunnerNoTurret", "{0} has no turret to man."), pilot),
            Seat.Taken => string.Format(X("mpGunnerTaken", "{0} is already controlling {1}'s turret."), sitting, pilot),
            Seat.Busy => X("mpGunnerBusy", "One of you already mans a turret or has a gunner."),
            _ => "",
        };

        /// <summary>This pilot is aboard the pilot's ship (seated, out of the hangar): their own squad, distress, follow /
        /// lead and travel wait until they dock with them (the user's wish 2026-11-30).</summary>
        public static bool Aboard => !autoTravel && NetPlayer.Local is NetPlayer me && me.GunnerOf != None && !me.InHangar;

        /// <summary>Why this can't be done aboard (null = not aboard).</summary>
        public static string AboardRefusal() => !Aboard ? null
            : string.Format(X("mpGunnerAboard", "You're aboard {0}'s ship: that waits until you dock with them."), NetSquad.Find(NetPlayer.Local.GunnerOf)?.DisplayName ?? "?");

        /// <summary>SpaceHooks.GunnerHoldsLaunch (StationLevel.Launch): a seated gunner launches only with the pilot (FollowPilot).</summary>
        public static bool HoldsLaunch()
        {
            var me = NetPlayer.Local;
            if (autoTravel || me == null || me.GunnerOf == None) return false;
            if (Time.unscaledTime - launchNoticeAt > 2f)
            {
                launchNoticeAt = Time.unscaledTime;
                NetChat.Notice(string.Format(X("mpGunnerNoLaunch", "You travel in {0}'s gunner seat: you launch when they do."), NetSquad.Find(me.GunnerOf)?.DisplayName ?? "?"));
            }
            return true;
        }

        /// <summary>The pilot's game: a gunner's aim at the turret on 'mount', from the server.</summary>
        internal static void OnAim(ulong gunner, int mount, Vector3 direction, bool firing)
        {
            var q = NetSquad.Find(gunner);
            if (q == null || NetPlayer.Local == null || q.GunnerOf != NetPlayer.Local.OwnerClientId || q.GunnerTurret != mount) return;
            aims[mount] = (gunner, direction, firing, Time.unscaledTime);
        }

        /// <summary>NetPlayer (the owner, every frame): the seat on this game's side, as gunner and as pilot.</summary>
        public static void Tick(NetPlayer me, SpaceLevel level)
        {
            if (me == null) return;
            // As the gunner: the notices, launching and docking with the pilot, the seat in space.
            var pilot = me.GunnerOf != None ? NetSquad.Find(me.GunnerOf) : null;
            if (me.GunnerOf != announced || me.GunnerTurret != announcedMount)
            {
                if (announced != None) NetChat.Notice(string.Format(X("mpGunnerLeft", "You left {0}'s turret."), announcedName));
                announced = me.GunnerOf;
                announcedMount = me.GunnerTurret;
                announcedName = pilot != null ? pilot.DisplayName : "?";
                if (announced != None)
                    NetChat.Notice(string.Format(X("mpGunnerSeated", "You take {0}'s gunner seat: you launch and dock with them, the stick turns their turret and fire shoots. /gunner again leaves the seat."), announcedName));
                launched = docked = false;
            }
            if (pilot != null) FollowPilot(me, pilot, level);
            bool seated = pilot != null && me.InSpace && pilot.InSpace && pilot.Hull > 0f && level != null && level.Player != null && level.LaunchCameraOver
                          && (level.Health == null || !level.Health.Dead);
            // The pilot's ship destroyed (also when the server ended the seat for it first): the gunner goes down with it.
            var with = seatedIn != None ? NetSquad.Find(seatedIn) : null;
            bool sunk = with != null && with.InSpace && with.Hull <= 0f;
            if (seatedIn != None && (sunk || !seated || pilot.OwnerClientId != seatedIn || me.GunnerTurret != seatedMount || level != seatLevel))
            {
                Stand(sunk);
                if (sunk && level != null && level.Health != null) level.Health.Kill(true);
                return;
            }
            if (seated && seatedIn == None) Sit(pilot, me.GunnerTurret, level);
            if (seated) Drive(me, pilot, level);
            // As the pilot: the notices, and each manned turret fed its gunner's aim.
            gunnersNow.Clear();
            foreach (var q in NetPlayer.All) if (q != null && q.IsSpawned && q.GunnerOf == me.OwnerClientId) gunnersNow.Add(q.OwnerClientId);
            foreach (ulong id in gunnersHere)
                if (!gunnersNow.Contains(id)) NetChat.Notice(string.Format(X("mpGunnerGone", "{0} left your turret."), NetSquad.Find(id)?.DisplayName ?? "?"));
            foreach (ulong id in gunnersNow)
                if (!gunnersHere.Contains(id)) NetChat.Notice(string.Format(X("mpGunnerJoined", "{0} mans your turret."), NetSquad.Find(id)?.DisplayName ?? "?"));
            gunnersHere.Clear(); gunnersHere.UnionWith(gunnersNow);
            if (gunnersHere.Count == 0) { aims.Clear(); return; }
            if (level == null || !me.InSpace) return;
            foreach (var t in level.Turrets)
            {
                if (t == null) continue;
                int mount = t.MountIndex;
                if (!MannedBy(me, mount, out ulong gunner)) { aims.Remove(mount); continue; }
                if (aims.TryGetValue(mount, out var a) && a.gunner != gunner) { aims.Remove(mount); a = default; }
                t.Gunner(a.aim, a.fire && Time.unscaledTime - a.at < StaleFireSeconds);   // lost packets don't hold the trigger down
            }
        }

        static bool MannedBy(NetPlayer pilot, int mount, out ulong gunner)
        {
            foreach (ulong id in gunnersHere)
                if (NetSquad.Find(id) is NetPlayer q && q.GunnerOf == pilot.OwnerClientId && q.GunnerTurret == mount)
                { gunner = id; return true; }
            gunner = None;
            return false;
        }

        /// <summary>The gunner rides with the pilot: launches when they launched from this station, docks when they docked
        /// in this orbit (once each; a launch of one's own while they stay docked is left alone).</summary>
        static void FollowPilot(NetPlayer me, NetPlayer pilot, SpaceLevel level)
        {
            if (pilot.Station != me.Station) return;
            if (me.InHangar && pilot.InSpace && !launched)
            {
                launched = true;
                docked = false;
                autoTravel = true;
                try { Object.FindAnyObjectByType<StationLevel>()?.Launch(); } finally { autoTravel = false; }
            }
            if (me.InSpace && pilot.InHangar && !docked && level != null)
            {
                docked = true;
                launched = false;
                if (seatedIn != None) Stand();
                autoTravel = true;   // past Aboard's no-docking rule
                try { level.Dock(true); } finally { autoTravel = false; }   // the ship is inside the pilot's: into the hangar with them
            }
        }

        static void Sit(NetPlayer pilot, int mount, SpaceLevel level)
        {
            seatedIn = pilot.OwnerClientId;
            seatedMount = mount;
            seatLevel = level;
            var ship = level.Player;
            foreach (var t in level.Turrets) if (t != null) { t.SetTurretView(false); t.enabled = false; }
            if (ship.GetComponent<FreeLookCamera>() is FreeLookCamera look) look.enabled = false;
            if (ship.visualModel != null) ship.visualModel.gameObject.SetActive(false);   // NetPlayer's 'visible': gone for the others
            ship.steeringLocked = true;   // the stick turns the turret (SteerInput)
            if (level.Weapons != null) level.Weapons.TurretView = true;   // the own guns silent, the fire button read (FireHeld)
            chase = Object.FindAnyObjectByType<ChaseCamera>();
            radius = 10f;
            var renderers = pilot.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                var b = renderers[0].bounds;
                foreach (var r in renderers) b.Encapsulate(r.bounds);
                radius = Mathf.Max(5f, b.extents.magnitude);
            }
            // The turret view: a copy of that turret on the pilot's model, the camera on its gun (PlayerTurret.SetTurretView).
            view = null;
            hangs = false;
            var model = pilot.SeatModel;
            var mounts = Modding.ModShipKits.MountsShown(Database.Shared, pilot.ShipIndex, 2, pilot.ShownBuild);
            var items = pilot.TurretItems;
            if (mount >= 0 && mount < mounts.Count && mount < items.Length && model != null && Database.Shared.Item(items[mount]) is ItemData item
                && WeaponFx.Load(item.index) is WeaponFx fx && fx.turretMounted != null && !mounts[mount].builtIn)
            {
                view = TurretCore.ForItem(item, fx, model, mounts[mount], model, "Gunner turret", model.forward);
                if (view != null && !view.Valid) { view.Destroy(); view = null; }
            }
            if (view != null)
            {
                hangs = mounts[mount].TurretHangs;
                hiddenTurret = pilot.StillTurretAt(mounts[mount]);
                if (hiddenTurret != null) hiddenTurret.SetActive(false);
                anchor = new GameObject("Gunner seat").transform;
                anchor.SetParent(view.Pivot, false);
                anchor.localPosition = view.GunNode.localPosition;
            }
            else anchor = new GameObject("Gunner seat").transform;   // shortcut: a built-in (kit) turret gets the orbit camera
            yaw = pitch = 0f;
            nextSend = 0f;
        }

        static void Stand(bool sunk = false)
        {
            var level = seatLevel;
            if (chase != null && anchor != null && chase.follow == anchor) { chase.follow = null; chase.Snap(); }
            if (anchor != null) Object.Destroy(anchor.gameObject);
            view?.Destroy();
            if (view?.Root != null) Object.Destroy(view.Root.gameObject);
            if (hiddenTurret != null) hiddenTurret.SetActive(true);
            if (level != null && level.Player != null)
            {
                var ship = level.Player;
                foreach (var t in level.Turrets) if (t != null) t.enabled = true;
                if (ship.GetComponent<FreeLookCamera>() is FreeLookCamera look) look.enabled = true;
                if (ship.visualModel != null) ship.visualModel.gameObject.SetActive(true);
                ship.steeringLocked = false;
                if (level.Weapons != null) level.Weapons.TurretView = false;
                // Out behind the pilot's ship, not inside it.
                var from = NetSquad.Find(seatedIn);
                if (from != null && from.InSpace && !sunk) ship.transform.position = from.transform.position - from.transform.forward * radius * 3f;
            }
            seatedIn = None; seatedMount = -1; seatLevel = null; anchor = null; view = null; hiddenTurret = null; chase = null;
        }

        static void Drive(NetPlayer me, NetPlayer pilot, SpaceLevel level)
        {
            var ship = level.Player;
            var p = pilot.transform;
            ship.transform.SetPositionAndRotation(p.position, p.rotation);   // parked inside the pilot's ship
            if (anchor == null) return;
            var stick = Navigation.InputHalted ? Vector2.zero : ship.SteerInput;
            if (Settings.InvertTurretX) stick.x = -stick.x;
            if (Settings.InvertTurretY) stick.y = -stick.y;
            Vector3 aimNow;
            if (view != null)
            {
                // As the turret view: the stick turns the turret at its own rates; the camera turns with it, at half its pitch.
                view.Aim.Drive(hangs ? -stick : stick, Time.deltaTime * 1000f);
                var yawAxis = view.Root.up;
                var barrel = view.BarrelForward;
                anchor.rotation = Quaternion.LookRotation(Vector3.Slerp(Vector3.ProjectOnPlane(barrel, yawAxis), barrel, 0.5f), hangs ? -yawAxis : yawAxis);
                aimNow = barrel;
            }
            else
            {
                float turn = TurnDegreesPerSecond * Time.deltaTime;
                yaw = Mathf.Repeat(yaw + stick.x * turn + 180f, 360f) - 180f;
                pitch = Mathf.Clamp(pitch + stick.y * turn, -PitchLimit, PitchLimit);
                anchor.SetPositionAndRotation(p.position, p.rotation * Quaternion.Euler(-pitch, yaw, 0f));
                aimNow = anchor.forward;
            }
            if (chase != null)
            {
                // Every frame: a free look or turret view of the own ship would take the camera back.
                float side = hangs ? -1f : 1f;
                chase.follow = anchor;
                chase.followOffset = view != null ? new Vector3(0f, 6f * side, -14f) : new Vector3(0f, radius * 0.35f, -radius * 2.5f);
                chase.followLookOffset = view != null ? new Vector3(0f, 2f * side, 40f) : new Vector3(0f, radius * 0.35f, radius * 4f);
                chase.followRigid = true;
                chase.followUsesUp = true;
                chase.followClamp = null;
            }
            bool firing = level.Weapons != null && level.Weapons.FireHeld;
            if (Time.unscaledTime < nextSend && firing == sentFire) return;
            nextSend = Time.unscaledTime + SendSeconds;
            sentFire = firing;
            me.SendGunnerAim(aimNow, firing);
        }

        static string X(string key, string english) => Localization.Extra(key, english);
    }
}
