// FreeLookCamera.cs
// The flight camera modes (MGame::switchCamera 0x1ac34c / nextCamId 0x1ac488, HUD element 0x80): the camera button cycles
// Standard (0) -> Turret (1, only with a manual turret or a plasma collector, sort 8 / 0x23) -> Free look (3) -> Standard;
// the cockpit view (2) can't be reached in this build. The new mode's name shows for 4000 ms (Hud::draw: 217 Standard,
// 218 Turret, 220 Free look). Free look (LevelScript::lookBehind + setRotationAroundTarget / setFreeLookMode): the camera
// orbits the ship (MGame::freeCamTouch*: -0.005 rad per px, the pitch offset clamped to +-200 px, a fling that decays x0.9
// per frame; zoom 1500..MaxOrbitDistance units, wheel / key steps x -50) while the ship flies on under the player's controls; mining,
// object docking, cutscenes, the jump scenes and death go back to the standard view.
// Input (remake): V / controller D-pad up cycles; the orbit follows a touch drag off the controls (FlightHud forwards it
// instead of the dodge swipe), the mouse (moved with the mouse-steering cursor captured, else with the middle button
// held), or the right stick; the wheel or a two-finger
// pinch zooms (as in PhotoMode; the triggers keep firing).
// Remake: with several manual turrets (custom ships) the Turret mode is visited once per turret, in mount order
// (Standard -> Turret 1 -> Turret 2 -> Free look); the turrets are looked up on the player each time, so a hull swap's new
// turrets are found.
// Remake: the cockpit view (2, text 219 "Cockpit", the eye icon 0x4be / 0x4bf) is reachable, but not by the cycle
// (players' feedback, 2026-10-22: the button's first press went to the cockpit, and they wanted the orbit view at once):
// holding the camera button half a second (the key, the controller's D-pad up, the touch button) or the "Cockpit view"
// binding (F2) switches between the chase view and the cockpit, and the cycle runs from whichever of the two is the ship
// view: it -> Turret -> Free look -> it (the button then acts on release). Not in VR, which flies from the seat already.
// A player's wish (2026-11-13): Options > Controls "Camera button: include the cockpit view" (Settings.CockpitInCameraCycle,
// off by default) puts it back into the cycle after Standard (NextMode); holding the button and F2 work as before.
// ChaseCamera places it (firstPerson). It stays the mode through what takes the camera over (launch / arrival,
// cutscenes, jumps, mining, object docking, death, Action Freeze: the chase camera is off meanwhile and comes back in it),
// and the ship view picked last is kept for the next flights (PlayerPrefs flight_camera_cockpit); the turret view or free
// look ending by itself goes back to it (Base).
// Remake, free flight with "EVERSPACE 2 camera in free flight" (ChaseCamera.Es2Mode): the standard view is ES2's far view
// and the button visits its close view next (ICycleCameraView: far -> close; ChaseCamera.es2Close), then the turret views
// and free look as before; free look is ES2's (ISetFreelookEnabled, InputRotateComponent): an orbit rigid with the ship
// starting 15 deg above on ES2's free look arm, pitch within +-89 deg, the yaw free, zoomed in ES2's steps between 2 m
// (plus the hull) and 100 m (at the rig's scale) eased at 12, blended in and out by ChaseCamera (not docked at an object:
// that keeps the original's orbit).

using System;
using GoF2Remake.Data;
using GoF2Remake.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GoF2Remake.Flight
{
    public class FreeLookCamera : MonoBehaviour
    {
        const float M = 0.05f, FrameMs = OriginalFrame.Ms, MinDistance = 1500f;
        /// <summary>Modder hook: maximum free-look orbit distance in game units (the original's 20,000). A mod may set this
        /// before or during gameplay. Options > Gameplay "Remake free look" (Settings.RemakeFreeLook) zooms out to
        /// FarOrbitDistance (#336); a mod ship's own default distance (ships.json camera.orbitDistance) is always reachable.</summary>
        public static float MaxOrbitDistance = 20000f;
        public const float FarOrbitDistance = 70000f;
        float shipDefaultDistance;   // SetDefaultOrbitDistance's (game units), 0 = none
        float shipMinDistance;   // remake mods ("minOrbitDistance", SetMinOrbitDistance): a big ship's nearest orbit, 0 = none
        float MinDist => Mathf.Max(MinDistance, shipMinDistance);
        float OrbitMax => Mathf.Max(MinDist, MaxOrbitDistance, shipDefaultDistance, Settings.RemakeFreeLook ? FarOrbitDistance : 0f);
        public enum Mode { Standard = 0, Turret = 1, FirstPerson = 2, FreeLook = 3 }
        const string CockpitPref = "flight_camera_cockpit";

        static InputAction cycleAction => GameControls.Camera;   // rebindable (T / D-pad up)
        public Mode Current { get; private set; } = Mode.Standard;
        public bool FreeLookActive => Current == Mode.FreeLook;
        /// <summary>The view flying from the bow (Mode.FirstPerson).</summary>
        public bool FirstPersonActive => Current == Mode.FirstPerson;
        /// <summary>Standard or the cockpit view: the one the camera button reached last (kept between flights).</summary>
        public Mode Base => Cockpit ? Mode.FirstPerson : Mode.Standard;
        static bool Cockpit
        {
            get => !VrFlags.Enabled && PlayerPrefs.GetInt(CockpitPref, 0) == 1;
            set { PlayerPrefs.SetInt(CockpitPref, value ? 1 : 0); }
        }
        /// <summary>The ship view the player flies in: Standard or Cockpit (not the turret view or free look).</summary>
        public bool ShipView => Current == Mode.Standard || Current == Mode.FirstPerson;
        /// <summary>The mode's name as a HUD message (4000 ms).</summary>
        public event Action<string> Message;
        /// <summary>A mode change is refused while this holds (a cutscene, a jump, mining, docking at an object).</summary>
        public Func<bool> Blocked;
        /// <summary>While Blocked: the turret views may still be cycled (docked at an object, SpaceLevel), not free look.</summary>
        public Func<bool> TurretAllowed;
        /// <summary>Docked at an object (not hacking): MGame::switchCamera doesn't go back to the standard view there, the
        /// camera button cycles the manual turrets and free look (SpaceLevel).</summary>
        public Func<bool> DockedView;

        ChaseCamera chase;
        int turretIndex;   // which manual turret the Turret mode looks through
        Transform anchor;
        float px, py, distance = 3800f, wheel, pinch;
        Vector2 fling, touchDrag;

        public static Vector2 Coast(ref Vector2 speed, float frames)
        {
            float magnitude = speed.magnitude;
            if (magnitude <= 1f) { speed = Vector2.zero; return Vector2.zero; }
            float untilStop = Mathf.Log(1f / magnitude) / Mathf.Log(0.9f);
            float decay = Mathf.Pow(0.9f, Mathf.Min(frames, untilStop));
            var move = speed * ((1f - decay) / 0.1f);
            speed = frames >= untilStop ? Vector2.zero : speed * decay;
            return move;
        }
        bool touchHeld;
        /// <summary>FlightHud: the cursor is captured for mouse steering, so in free look plain mouse movement orbits the
        /// camera (remake: the PC version has no mouse free look; the middle button held does the same without it).</summary>
        [NonSerialized] public bool mouseLook;
        /// <summary>Modified: FlightHud: the pointer is over a HUD control or the hacking puzzle, where a left press is a click,
        /// not the docked orbit's drag.</summary>
        [NonSerialized] public Func<bool> pointerOverHud;
        bool leftDrag;   // Modified: docked at an object, the left button held from off the HUD orbits the camera

        /// <summary>'turret' is unused since the turrets are looked up on the player (PlayerTurret.On); kept for the callers.</summary>
        public static FreeLookCamera Attach(GameObject player, ChaseCamera chase, PlayerTurret turret = null, float defaultOrbitDistance = 3800f)
        {
            var f = player.AddComponent<FreeLookCamera>();
            f.chase = chase;
            f.SetDefaultOrbitDistance(defaultOrbitDistance);
            return f;
        }

        /// <summary>Remake mods (ships.json "camera": { "minOrbitDistance" }): free look comes no nearer the ship (game units).</summary>
        public void SetMinOrbitDistance(float gameUnits)
        {
            shipMinDistance = Mathf.Max(0f, gameUnits);
            distance = Mathf.Max(distance, MinDist);
        }

        /// <summary>Sets the ship's default free-look orbit radius (game units), clamped to the existing zoom range.</summary>
        public void SetDefaultOrbitDistance(float gameUnits)
        {
            shipDefaultDistance = Mathf.Clamp(gameUnits, MinDist, Mathf.Max(MinDist, FarOrbitDistance));
            distance = Mathf.Clamp(gameUnits, MinDist, OrbitMax);
            if (Current == Mode.FreeLook) Place();
        }

        /// <summary>The ship's manual turrets (and plasma collectors), in mount order: the ones with a turret view. Looked up
        /// at most once a frame (the HUD asks for Next every frame).</summary>
        System.Collections.Generic.List<PlayerTurret> Manual()
        {
            if (manualFrame != Time.frameCount)
            {
                var active = Current == Mode.Turret && turretIndex >= 0 && turretIndex < manualCache.Count ? manualCache[turretIndex] : null;
                PlayerTurret.On(gameObject, manualCache);   // refilled in place: no allocation
                manualCache.RemoveAll(t => t.IsAuto || t.Gunnered || t.Wrecked);
                manualFrame = Time.frameCount;
                if (!ReferenceEquals(active, null))
                {
                    turretIndex = manualCache.IndexOf(active);
                    if (turretIndex < 0 && active != null) active.SetTurretView(false);
                }
            }
            return manualCache;
        }
        readonly System.Collections.Generic.List<PlayerTurret> manualCache = new System.Collections.Generic.List<PlayerTurret>();
        int manualFrame = -1;

        bool HasNextTurret => Manual().Count > turretIndex + 1 && turretIndex >= 0;

        PlayerTurret CurrentTurret
        {
            get
            {
                var manual = Manual();
                return turretIndex >= 0 && turretIndex < manual.Count ? manual[turretIndex] : null;
            }
        }

        void Awake()
        {
            anchor = new GameObject("Free look anchor").transform;
            anchor.SetParent(transform, false);
        }

        void Start()
        {
            if (Base == Mode.FirstPerson) Set(Mode.FirstPerson, false);   // the view the last flight was in
        }

        bool TurretMode => Manual().Count > 0;

        /// <summary>MGame::nextCamId: the mode the camera button leads to (remake: Turret again while another manual turret
        /// follows).</summary>
        public Mode Next => NextMode(Current, Base, Current == Mode.Turret ? HasNextTurret : TurretMode,
                                     Settings.CockpitInCameraCycle && !VrFlags.Enabled);

        /// <summary>The cycle's rule. 'turretNext': a (further) turret view follows. 'cockpit' (Options > Controls, off by
        /// default): the cockpit view is a step of its own, Standard -> Cockpit -> Turret -> Free look -> Standard; without
        /// it the cycle starts and ends at 'shipView', the one of the two picked last.</summary>
        public static Mode NextMode(Mode current, Mode shipView, bool turretNext, bool cockpit)
            => current == Mode.Standard && cockpit ? Mode.FirstPerson
             : current != Mode.FreeLook ? (turretNext ? Mode.Turret : Mode.FreeLook)
             : cockpit ? Mode.Standard : shipView;

        /// <summary>The camera button (touch, V, D-pad up).</summary>
        public void Cycle()
        {
            // Docked at an object: each manual turret -> free look -> the turrets again (#132: the remake had no free look
            // there at all).
            if (DockedView != null && DockedView() && (Blocked == null || !Blocked()))
            {
                if (Current == Mode.Turret && HasNextTurret) { EnterTurret(turretIndex + 1, true); return; }
                bool turrets = TurretMode && TurretAllowed != null && TurretAllowed();
                Set(Current != Mode.Turret && turrets ? Mode.Turret : Mode.FreeLook);
                if (Current == Mode.Standard) Set(Mode.FreeLook);   // a turret view refused
                return;
            }
            if (Blocked != null && Blocked())
            {
                // Docked at an object: standard -> each manual turret -> standard (PlayerEgo::setTurretMode allows it there).
                if (TurretAllowed == null || !TurretAllowed() || !TurretMode) { if (Current != Mode.Standard) Set(Mode.Standard); RememberBase(); return; }
                if (Current == Mode.Turret && HasNextTurret) { EnterTurret(turretIndex + 1, true); return; }
                Set(ShipView ? Mode.Turret : Mode.Standard);
                RememberBase();
                return;
            }
            if (Current == Mode.Turret && HasNextTurret) { EnterTurret(turretIndex + 1, true); return; }
            if (StepEs2Close()) return;
            Set(Next);
            RememberBase();
        }

        bool StepEs2Close()
        {
            if (chase == null || Current != Mode.Standard) return false;
            if (!chase.Es2Mode || chase.es2Close) { chase.es2Close = false; return false; }
            chase.es2Close = true;
            Message?.Invoke(Localization.Extra("es2CloseView", "Close view"));
            return true;
        }

        /// <summary>Holding the camera button this long switches the ship view (ToggleCockpit) instead of cycling.</summary>
        const float CockpitHoldSeconds = 0.5f;
        float cameraDownAt = -1f;
        bool cameraHoldUsed;
        bool cameraIncludesTurrets;

        /// <summary>CLAUDE.md "Key bindings": keyboard/controller camera cycling never enters manual turret control.
        /// Touch keeps its combined cycle because its existing camera button is the only view control.</summary>
        public void CycleCameraView()
        {
            if (Blocked != null && Blocked()) return;
            if (StepEs2Close()) return;
            Set(NextMode(Current, Base, false, Settings.CockpitInCameraCycle && !VrFlags.Enabled));
            RememberBase();
        }

        /// <summary>Contextual turret action: cycle manual mounts, or toggle fire when only automatic turrets are installed.</summary>
        public void CycleTurretView()
        {
            if (Blocked != null && Blocked() && (TurretAllowed == null || !TurretAllowed())) return;
            if (!TurretMode)
            {
                var automatic = PlayerTurret.On(gameObject).Find(t => t.IsAuto);
                if (automatic != null) automatic.SetAuto(!automatic.AutoEnabled);
                return;
            }
            if (Current != Mode.Turret) Set(Mode.Turret);
            else if (HasNextTurret) EnterTurret(turretIndex + 1, true);
            else Set(Base);
        }

        /// <summary>The camera button went down (the key, the controller, the touch button): a tap cycles on release, a hold
        /// switches to or from the cockpit view (Update).</summary>
        public void CameraDown(bool includeTurrets = true)
        {
            cameraDownAt = Time.unscaledTime;
            cameraHoldUsed = false;
            cameraIncludesTurrets = includeTurrets;
        }

        /// <summary>The camera button came up: a tap's cycle ('cycle' false: only let go, e.g. while mining).</summary>
        public void CameraUp(bool cycle = true)
        {
            bool tap = cameraDownAt >= 0f && !cameraHoldUsed;
            cameraDownAt = -1f;
            if (tap && cycle) { if (cameraIncludesTurrets) Cycle(); else CycleCameraView(); }
        }

        /// <summary>The chase view <-> the cockpit view (the "Cockpit view" binding, a held camera button); from a turret view
        /// or free look straight into the other ship view.</summary>
        public void ToggleCockpit()
        {
            if (VrFlags.Enabled || Blocked != null && Blocked()) return;
            var to = Base == Mode.FirstPerson ? Mode.Standard : Mode.FirstPerson;
            if (heldLook) { heldFrom = to; Cockpit = to == Mode.FirstPerson; return; }   // free look by the held key: back into it
            Set(to);
            RememberBase();
        }

        /// <summary>The camera button reached Standard or the cockpit view: the one the next flights start in.</summary>
        void RememberBase()
        {
            if (ShipView && Cockpit != (Current == Mode.FirstPerson)) Cockpit = Current == Mode.FirstPerson;
        }

        bool heldLook;   // free look by the held key (FreeLookHold)
        Mode heldFrom;   // ... and the ship view it came from

        public void Set(Mode m, bool announce = true)
        {
            if (m == Current) return;
            if (Current == Mode.Turret) CurrentTurret?.SetTurretView(false);
            if (Current == Mode.FreeLook) ExitFreeLook();
            if (Current == Mode.FirstPerson && chase != null) chase.firstPerson = false;
            Current = m;
            if (m == Mode.Turret) { EnterTurret(0, announce); return; }
            if (m == Mode.FreeLook) EnterFreeLook();
            if (m == Mode.FirstPerson && chase != null) { chase.firstPerson = true; if (chase.enabled && chase.follow == null) chase.Snap(); }
            if (announce) Message?.Invoke(Localization.Get(m == Mode.Standard ? 217 : m == Mode.FirstPerson ? 219 : 220));
        }

        /// <summary>The turret view of the i-th manual turret (it leaves another turret's view by itself); refused -> Standard.
        /// The mode's name carries the turret's number when there are several.</summary>
        void EnterTurret(int index, bool announce)
        {
            if (GetComponent<WeaponSystem>()?.SteeringMissile == true) { Set(Base, false); return; }
            Manual();
            turretIndex = index;
            Current = Mode.Turret;
            var t = CurrentTurret;
            t?.SetTurretView(true);
            if (t == null || !t.InTurretView) { Current = Mode.Standard; turretIndex = 0; Set(Base, false); return; }
            int count = Manual().Count;
            if (announce) Message?.Invoke(Localization.Get(218) + (count > 1 ? " " + (index + 1) : ""));
        }

        /// <summary>Docked at an object (ObjectDocking.Docked): MGame::OnUpdate's switchCamera(3) with its preset orbit
        /// (MGame+0x110 / +0x114 = -98 / 35 px, +0xb8 = 3800 units).</summary>
        public void EnterDockedLook()
        {
            dockedSaved = false;
            if (Current == Mode.FreeLook) { dockedView = true; return; }
            // Modified: the orbit starts where the docking's camera is and glides from there to the original's preset orbit
            // (-98 / 35 px at 3800 units), as the original's camera moves over to it (a player's comparison: the remake
            // jumped there; then, starting where the docking view was, it never went over). Dragging stops the glide.
            bool fromCamera = OrbitFromCamera(out float cx, out float cy, out float cd);
            Set(Mode.FreeLook);
            dockedView = true;
            px = DockPx; py = DockPy; distance = 3800f;
            if (fromCamera)
            {
                cx = px + Mathf.Repeat(cx - px + FullTurnPx * 0.5f, FullTurnPx) - FullTurnPx * 0.5f;   // the short way round
                px = cx; py = cy; distance = cd;
                dockGlide = true;
            }
            Place();
        }

        // Modified: a level's cutscene ending while docked (92's Specter entrance): LevelScript ev5's end keeps the camera where
        // the cutscene left it (setLookAtCam(false), no resetCamera) and, docked, goes back to free look (lookBehind +
        // setRotationAroundTarget + setFreeLookMode), so TargetFollowCamera eases from there back to the ship: the camera
        // flies back to the orbit it had before the cutscene instead of jumping to it (a player's comparison).
        float dockedPx, dockedPy, dockedDistance;
        bool dockGlide;   // EnterDockedLook: easing over to the preset orbit
        // Modified: the free look the docking started: the undock ends it where the camera is, no snap behind the ship (a
        // player's request); ObjectDocking's look-at keeps the ship in view, then the chase camera eases over.
        bool dockedView, easeOut;
        const float FullTurnPx = 2f * Mathf.PI / 0.005f, DockGlideMs = 450f;
        // Modified: the docked orbit's yaw: the preset -98 px from the bow, not the stern. LevelScript::lookBehind turns the
        // camera round before the free look (92 ev5), and the original's docked view looks at the ship from in front (a
        // player's screenshot); from behind it looked over the ship's tail.
        const float DockPx = -98f + FullTurnPx * 0.5f;
        // Modified: and above the ship: the remake's orbit pitch runs opposite the original's (Place, the free look's inverted
        // up / down), so its +35 px put the camera under the hull (a player's screenshot).
        const float DockPy = -35f;
        bool dockedSaved;

        /// <summary>CutsceneCamera.Release: docked (not hacking, nothing blocking free look), free look again on the orbit it
        /// had when the cutscene took the camera (the preset one without), eased in from where the camera is; false = not
        /// docked (the caller snaps the chase camera behind the ship).</summary>
        public bool ResumeDockedLook()
        {
            if (DockedView == null || !DockedView() || (Blocked != null && Blocked()) || !DockingHoldsCamera) return false;
            if (Current != Mode.FreeLook) Set(Mode.FreeLook, false);
            if (Current != Mode.FreeLook || chase == null || chase.follow != anchor) return false;
            dockedView = true;
            if (dockedSaved) { px = dockedPx; py = dockedPy; distance = dockedDistance; }
            else { px = DockPx; py = DockPy; distance = 3800f; }
            fling = Vector2.zero; wheel = 0f;
            chase.followRigid = false;
            Place();
            return true;
        }

        /// <summary>Modified: the orbit (px, py, distance) that puts the free look's camera where the camera is now, in the ship's
        /// frame (Place's inverse: the camera at anchor * (0, 0, -distance), anchor = Euler(-0.005 py, 0.005 px)); false when
        /// there is no camera or it sits on the ship.</summary>
        bool OrbitFromCamera(out float x, out float y, out float d)
        {
            x = y = d = 0f;
            if (chase == null) return false;
            var v = transform.InverseTransformDirection(chase.transform.position - anchor.position);
            float len = v.magnitude;
            if (len < 0.5f) return false;
            var u = -v / len;   // the anchor's forward
            float pitch = Mathf.Asin(Mathf.Clamp(-u.y, -1f, 1f)), yaw = Mathf.Atan2(u.x, u.z);
            x = yaw / 0.005f;
            y = Mathf.Clamp(-pitch / 0.005f, -200f, 200f);
            d = Mathf.Clamp(len / M, MinDist, OrbitMax);
            return true;
        }

        // EVERSPACE 2's free look (Es2Look): the arm's yaw and pitch (degrees; pitch + = the camera above), its length and the
        // zoom's goal (metres)
        bool es2Look;
        float es2Yaw, es2Pitch, es2Dist, es2DistGoal;

        void EnterFreeLook()
        {
            px = 0f; py = 0f; fling = Vector2.zero; wheel = 0f;
            distance = Mathf.Clamp(distance, MinDist, OrbitMax);
            es2Look = chase != null && chase.Es2Mode && !DockingHoldsCamera && (DockedView == null || !DockedView());
            if (es2Look)
            {
                es2Yaw = 0f;
                es2Pitch = Es2ChaseRig.FreeLookPitch;
                es2Dist = es2DistGoal = Es2ChaseRig.FreeLookArmCm / 100f * chase.Es2Scale;
            }
            Place();
            if (chase == null) return;
            if (es2Look)
            {
                chase.follow = anchor;
                chase.followOffset = new Vector3(0f, 0f, -es2Dist);
                chase.followLookOffset = Vector3.zero;
                chase.followRigid = true;
                chase.followUsesUp = true;
                chase.es2FreeLook = true;   // ChaseCamera blends it in and probes the arm
                return;
            }
            chase.follow = anchor;
            chase.followOffset = new Vector3(0f, 0f, -distance * M);
            chase.followLookOffset = Vector3.zero;
            chase.followRigid = false;
            chase.followUsesUp = true;
            chase.followClamp = ClampCamera;
            // Docked at an object the chase camera is off (ObjectDocking's look-at camera): free look moved only the anchor
            // the disabled camera never followed, so the docked free look (a Supernova freighter, a mining station) showed
            // the fixed look-at view and dragging did nothing (Discord report). On for the orbit, as PlayerTurret's view.
            if (DockingHoldsCamera && !chase.scriptCamera) chase.enabled = true;
        }

        void ExitFreeLook()
        {
            if (chase == null || chase.follow != anchor) return;
            if (es2Look)
            {
                // ES2: the timeline plays back to the chase view (ChaseCamera keeps the anchor and blends out), no snap
                es2Look = false;
                chase.es2FreeLook = false;
                chase.follow = null;
                return;
            }
            if (DockingHoldsCamera) { dockedPx = px; dockedPy = py; dockedDistance = distance; dockedSaved = true; }   // ResumeDockedLook
            dockGlide = false;
            dockedView = false;
            bool ease = easeOut;
            easeOut = false;
            chase.follow = null;
            if (chase.followClamp == (Func<Vector3, Vector3, Vector3>)ClampCamera) chase.followClamp = null;
            // Modified: not when a level's cutscene took the camera (CutsceneCamera sets scriptCamera; its Cutscene ends free
            // look through Blocked): the snap put the camera behind the ship, over the cutscene's look-at position placed
            // the same frame, so the docked free look at 92 / 94 (Tadram's freighter, Luur's station) left the Specters'
            // entrance seen from behind the player, the fighters far off in the background (a player's report).
            if (chase.scriptCamera) return;
            if (!ease) chase.Snap();
            if (DockingHoldsCamera && !chase.scriptCamera) chase.enabled = false;   // back to ObjectDocking's look-at camera
        }

        // Modified: docked at an object (a freighter, a station, a carrier) the orbit could put the camera inside its hull
        // (the original's too). The camera is kept on this side of the first hull between the ship and it: the hull meshes
        // (HullCollision.CameraHit, a sphere of CameraRadius swept out from the ship, the player's own ship and fighters left
        // out), or without them (Options > Gameplay "Ship collision": Original) the objects' collision volumes it doesn't
        // start inside. Applied after the chase camera's easing, so it never shows the inside while catching up.
        const float CameraRadius = 2f, CameraMinMeters = 1f;

        Vector3 ClampCamera(Vector3 pivot, Vector3 position)
        {
            if (chase == null || chase.follow != anchor || !DockingHoldsCamera) return position;   // the free look's orbit only
            return ChaseCamera.Probe(pivot, position, CameraRadius, transform, CameraMinMeters);
        }

        ObjectDocking docking;
        /// <summary>An object docking's ease-in, docked or undocking: ObjectDocking has turned the chase camera off.</summary>
        bool DockingHoldsCamera
        {
            get
            {
                if (docking == null) docking = GetComponent<ObjectDocking>();
                return docking != null && (docking.State == ObjectDocking.Phase.Entering || docking.State == ObjectDocking.Phase.Docked
                                           || docking.State == ObjectDocking.Phase.Leaving);
            }
        }

        /// <summary>FlightHud: a touch drag off the controls (screen pixels, y up) goes to the camera in free look.</summary>
        public void TouchDrag(Vector2 deltaPixels, bool held)
        {
            touchDrag += deltaPixels;
            touchHeld = held;
        }

        /// <summary>FlightHud: two fingers off the controls change their span (screen pixels) to zoom in free look.</summary>
        public void TouchPinch(float spanPixels) => pinch += spanPixels;

        void Update()
        {
            bool halted = Time.timeScale <= 0f;
            // Not under a menu either (Navigation.PressesBlocked): in a multiplayer session the game doesn't pause, and the
            // pause / autopilot / secondary weapon menus' D-pad up cycled the camera (Discord report, 2026-10-17).
            // A tap cycles on release, a hold switches the cockpit view (CameraDown / CameraUp, also the touch button's).
            if (!halted && !Navigation.PressesBlocked && cycleAction.WasPressedThisFrame()) CameraDown(false);
            if (cycleAction.WasReleasedThisFrame() && cameraDownAt >= 0f) CameraUp(!halted && !Navigation.PressesBlocked);
            if (cameraDownAt >= 0f && !cameraHoldUsed && Time.unscaledTime - cameraDownAt >= CockpitHoldSeconds)
            {
                cameraHoldUsed = true;
                if (!halted && !Navigation.PressesBlocked) ToggleCockpit();
            }
            if (!halted && !Navigation.PressesBlocked && GameControls.CockpitView.WasPressedThisFrame()) ToggleCockpit();
            if (!halted && !Navigation.PressesBlocked && GameControls.TurretView.WasPressedThisFrame()) CycleTurretView();
            // Remake: free look while a key is held (GameControls.FreeLookHold, EVERSPACE 2's Alt in the free-flight layout):
            // from the standard view, back to it on release.
            if (!halted && !Navigation.InputHalted)
            {
                bool hold = GameControls.FreeLookHold.IsPressed();
                if (hold && ShipView && !heldLook && (Blocked == null || !Blocked())) { heldLook = true; heldFrom = Current; Set(Mode.FreeLook, false); }
                else if (!hold && heldLook) { heldLook = false; if (Current == Mode.FreeLook) Set(heldFrom, false); }
            }
            // The turret view ended on its own (mining, blocked guns): back to the standard mode.
            if (Current == Mode.Turret && (CurrentTurret == null || !CurrentTurret.InTurretView)) { Current = Mode.Standard; turretIndex = 0; Set(Base, false); }
            if (Current != Mode.FreeLook) return;
            // The undock: the orbit ends, the camera staying where it is (ObjectDocking's look-at turns it after the ship, and
            // its end lets the chase camera ease over).
            if (chase != null && !chase.scriptCamera && (DockingHoldsCamera ? docking.State == ObjectDocking.Phase.Leaving : dockedView)) { easeOut = true; Set(Base, false); return; }
            if (Blocked != null && Blocked()) { Set(Base, false); return; }
            if (chase != null && chase.follow != anchor && chase.follow != null) { Current = Mode.Standard; Set(Base, false); return; }   // taken over (the Liberator)
            if (halted || Navigation.InputHalted) return;   // a menu's sticks and keys aren't the orbit's

            float frames = Time.deltaTime * 1000f / FrameMs;
            float scale = 1080f / Mathf.Max(1, Screen.height);   // the original's pixels
            Vector2 delta = Vector2.zero;
            bool held = false;
            if (touchDrag != Vector2.zero || touchHeld)
            {
                delta = new Vector2(touchDrag.x, -touchDrag.y) * scale;
                held = touchHeld;
                touchDrag = Vector2.zero;
            }
            // The mouse's movement, not the cursor's position (that stops at the screen edge and never moves while captured):
            // with the middle button held, or always with the cursor captured for mouse steering (FlightHud, mouseLook).
            var mouse = Mouse.current;
            // Modified: docked at an object (Supernova 91's freighters, the hacking docks) the guns are off, so the left button
            // drags the orbit like the original's touch drag (the middle button still does); a press on a HUD button or the
            // hacking puzzle stays a click.
            if (mouse == null || !mouse.leftButton.isPressed || !ObjectDocking.PlayerDocked) leftDrag = false;
            else if (mouse.leftButton.wasPressedThisFrame) leftDrag = pointerOverHud == null || !pointerOverHud();
            if (mouse != null && (mouseLook || mouse.middleButton.isPressed || leftDrag))
            {
                var d = Settings.MouseMove(mouse.delta.ReadValue()) * scale;
                delta += new Vector2(d.x, -d.y);
                held = true;
            }
            if (held) fling = frames > 0f ? delta / frames : Vector2.zero;
            else if (fling != Vector2.zero) delta = Coast(ref fling, frames);
            var pad = Gamepad.current;
            if (pad != null)
            {
                var s = pad.rightStick.ReadValue();
                delta += new Vector2(-s.x, -s.y) * 8f * frames;   // right: the camera to the ship's right, up: up (like PhotoMode's arrows)
            }
            float pinchSpan = pinch;   // (ES2's zoom below)
            distance += pinch * scale * -50f;
            pinch = 0f;
            wheel += MouseWheel.Steps(mouse);
            if (Mathf.Abs(wheel) > 0.01f) { distance += wheel * -50f * frames; wheel *= Mathf.Pow(0.9f, frames); } else wheel = 0f;
            // Remake: the throttle binding (LB / RB, ] / /) zooms in free look; ShipController leaves the throttle alone meanwhile
            // (Discord report, 2026-10-17: no zoom on a controller).
            float zoom = GameControls.Throttle.ReadValue<float>();
            if (Mathf.Abs(zoom) > 0.01f) distance -= zoom * 150f * frames;
            // Modified: up and down turned the other way round in free look, for the mouse, a finger and the right stick alike
            // (the Invert orbit Y option still flips it back).
            delta.y = -delta.y;
            delta = GoF2Remake.Data.Settings.OrbitTurn(delta);   // #121: the camera views' own inversion
            if (es2Look)
            {
                // ES2's orbit at the original's rate per pixel (the input options apply as before); the zoom in ES2's steps
                float degPerPx = 0.005f * Mathf.Rad2Deg, rig = chase != null ? chase.Es2Scale : 1f;
                es2Yaw += delta.x * degPerPx;
                es2Pitch = Mathf.Clamp(es2Pitch - delta.y * degPerPx, -Es2ChaseRig.FreeLookPitchMax, Es2ChaseRig.FreeLookPitchMax);
                float step = Es2ChaseRig.ZoomStepCm / 100f * rig;
                // a wheel notch one step (CameraInputZoom x 200 cm), a pinch 1 m per 20 px, the zoom binding 15 steps a second
                es2DistGoal -= MouseWheel.Steps(mouse) * step + pinchSpan * scale * 0.05f * rig + zoom * step * 0.25f * frames;
                wheel = 0f;
                float min = Es2ChaseRig.ZoomMinCm / 100f * rig + (chase != null ? chase.Es2HullReach : 0f);
                es2DistGoal = Mathf.Clamp(es2DistGoal, min, Mathf.Max(min, Es2ChaseRig.ZoomMaxCm / 100f * rig));
                es2Dist = Es2ChaseRig.InterpTo(es2Dist, es2DistGoal, Time.unscaledDeltaTime, Es2ChaseRig.ZoomSpeed);
                Place();
                return;
            }
            if (dockGlide)
            {
                if (held || delta.sqrMagnitude > 0.01f || wheel != 0f || Mathf.Abs(zoom) > 0.01f || !DockingHoldsCamera) dockGlide = false;
                else
                {
                    float k = 1f - Mathf.Exp(-Time.deltaTime * 1000f / DockGlideMs);
                    px = Mathf.Lerp(px, DockPx, k); py = Mathf.Lerp(py, DockPy, k); distance = Mathf.Lerp(distance, 3800f, k);
                    if (Mathf.Abs(px - DockPx) < 0.5f && Mathf.Abs(py - DockPy) < 0.5f && Mathf.Abs(distance - 3800f) < 5f) dockGlide = false;
                }
            }
            px += delta.x;
            py = Mathf.Clamp(py + delta.y, -200f, 200f);
            distance = Mathf.Clamp(distance, MinDist, OrbitMax);
            Place();
        }

        /// <summary>TargetFollowCamera::rotateAroundTarget in the ship's frame (-0.005 py, -0.005 px), mirrored into Unity's
        /// (-x, y, z) ship frame: pitch -0.005 py, yaw +0.005 px (see PhotoMode.Place; unmirrored, every axis was inverted).</summary>
        void Place()
        {
            if (es2Look)
            {
                anchor.localRotation = Quaternion.Euler(es2Pitch, es2Yaw, 0f);
                if (chase != null && chase.follow == anchor) chase.followOffset = new Vector3(0f, 0f, -es2Dist);
                return;
            }
            anchor.localRotation = Quaternion.Euler(-0.005f * py * Mathf.Rad2Deg, 0.005f * px * Mathf.Rad2Deg, 0f);
            if (chase != null && chase.follow == anchor) chase.followOffset = new Vector3(0f, 0f, -distance * M);
        }
    }
}
