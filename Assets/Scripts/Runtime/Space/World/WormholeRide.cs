// WormholeRide.cs
// Remake (the user's request, 2026-12-18; Options > Cosmetics "Wormhole", Settings.SeamlessWormhole): the flight through the
// spherical wormhole (WormholeView), from one orbit into the next with no load to see, where the original cut to the next level:
//   in    the ship is taken where the original's ride began (SpaceLevel.UpdateWormholeRide, its rules unchanged) and flies on
//         as it flew, the way it was heading and the way up it was (the user, 2026-12-18, of a ship that had come in aslant and
//         was turned toward the middle: "being set straight looks very odd"), by itself: a boost, the cruise and the cloak
//         it came in with end there (Settle); the camera glides from wherever it was (a cutscene's too, step 24) to its
//         usual place behind it; the passage takes over from the ball (a tube of the two skies with no mouth to
//         fly into or out of: the ball shows it already, and its picture opens out round the ship;
//         Data.WormholeTimeline.Passage); the light on the hull goes over to the next region's (WormholeLights); the story
//         holds still
//   swap  on the way, in one frame and the original's order: the story's step, the session's fields, the next orbit
//         (SpaceLevel.SwapScene); the pictures of the two skies change places, and the passage goes on as it was: its
//         clock from the millisecond it had come to, its bends where they lay to the eye (WormholeView.TubeFrame). What that
//         frame builds was read ahead while the hole was in sight (WormholeView.Prepare, Visuals.ModelWarmup), the next
//         orbit's tables early on the way in; the frames' real lengths go into the log at the end (Frames)
//   out   the tube opens out into the sky as it is and the arrival comes into sight in it; the ship is before the mouth that
//         the original puts behind an arriving ship by then, slows to its own speed at the original's arrival point, and the
//         mouth closes behind it. The level's launch camera counts as running meanwhile, so all that waits for it (the radio,
//         the scripts, the HUD, the controls) waits as it did.
// Data.WormholeTimeline is its clock. The original's ride stays for the option off, VR, a follower in co-op (the leader takes
// it along) and the end of step 42, which fades to black first.

using GoF2Remake.Data;
using GoF2Remake.Flight;
using UnityEngine;

namespace GoF2Remake.World
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    [DefaultExecutionOrder(200)]   // after the chase camera and the level's own camera work
    public sealed class WormholeRide : MonoBehaviour
    {
        const float M = OrbitLayout.MetersPerUnit, R = WormholeView.MouthMeters;
        const float GatherMs = 1300f, MaxStepMs = 50f, LeastClosing = 0.3f, AwayMeters = 30000f, HushMs = 700f, AxisMs = 700f;
        const float TablesMs = 400f;   // the next orbit's tables are read here: a frame with nothing else in it
        const int AroundFromFrame = 3;   // the arrival's picture of its own region is begun in this frame out

        // ---- carried over the swap
        static bool carrying;
        static WormholePanorama carriedRemote, carriedSky;
        static double carriedClock;
        static float carriedWorst, carriedWorstAt, carriedOver;
        static OrbitLayout carriedFrom;
        static float carriedFlow;
        static Vector3 carriedCamLocal;
        static Quaternion carriedCamTurn, carriedHeading;
        static OrbitLayout carriedVoid;
        static AudioSource rush;

        /// <summary>The level starting now is the other end of a ride (its Awake).</summary>
        public static bool Carrying => carrying;
        /// <summary>The Void's arrival point and its planet's size and turn are drawn at random: as they were seen through the
        /// hole (null: not a ride into the Void).</summary>
        public static OrbitLayout CarriedVoid => carrying ? carriedVoid : null;

        SpaceLevel level;
        ShipController ship;
        ChaseCamera chase;
        ShipExhaust exhaust;
        Transform cam;
        Camera lens;
        Wormhole hole;
        WormholeView view;
        WormholeLights lights;
        System.Action leave;
        bool swapped;
        float ms;
        Vector3 camLocal;
        Quaternion camTurn = Quaternion.identity;

        // in
        Vector3 startCam, startShip, startCentre, startFrom, course;
        Quaternion startCamRot, startShipRot;
        float from, closing, ownSpeed, cameAt, cameFov;
        bool away, tables;

        // the frames' real lengths (ms; Frames)
        double clock;
        int frames;
        float worstIn, worstInAt, swapFrame, nextFrame, worstOut, worstOutAt, outSum;

        // out
        Vector3 arrivalAt;
        Quaternion facing, cameWith = Quaternion.identity;
        OrbitLayout cameFrom;
        float lag;

        /// <summary>On the way in, to the swap: the level holds still (its script, its clock, its camera).</summary>
        public bool GoingIn { get; private set; }
        /// <summary>On the way out: the level's launch camera is this one.</summary>
        public bool ComingOut { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            carrying = false;
            carriedRemote = carriedSky = null;
            carriedFrom = null;
            carriedVoid = null;
            rush = null;
        }

        /// <summary>Nothing arrives after all (the level starting isn't a ride's other end): the pictures go.</summary>
        public static void Drop()
        {
            carrying = false;
            carriedRemote?.Release();
            carriedSky?.Release();
            carriedRemote = carriedSky = null;
            carriedFrom = null;
            carriedVoid = null;
            EndRush();
        }

        /// <summary>'hole' can be flown through (else the original's ride).</summary>
        public static bool Possible(SpaceLevel level, Wormhole hole) =>
            hole != null && hole.View != null && WormholeView.Wanted && level.Player != null && level.MainCamera != null && level.WormholeDestination(hole, out _);

        // ---- in -----------------------------------------------------------------------------------------------------------

        /// <summary>Into 'hole'; 'leave' is the original's ride, run at the swap.</summary>
        public static WormholeRide Begin(SpaceLevel level, Wormhole hole, System.Action leave)
        {
            var ride = level.gameObject.AddComponent<WormholeRide>();
            ride.Enter(level, hole, leave);
            return ride;
        }

        void Enter(SpaceLevel spaceLevel, Wormhole wormhole, System.Action onLeave)
        {
            Gather(spaceLevel, wormhole);
            leave = onLeave;
            GoingIn = true;
            view.Prepare(true);   // (normally long done)
            startCam = cam.position;
            startCamRot = cam.rotation;
            startShip = ship.transform.position;
            startShipRot = ship.transform.rotation;
            Settle();
            Formation();
            Hold();
            startCentre = view.transform.position;
            float far = (startCam - startCentre).magnitude;
            // (the ship's own heading, wherever in the mouth it is and however it lies: the passage's skies are folded round
            // the way flown, and the way out is the arrival's heading the same way up)
            course = startShipRot * Vector3.forward;
            startFrom = far > 1f ? (startCam - startCentre) / far : -course;
            from = -Mathf.Max(0f, far - WormholeView.MouthAt);
            closing = Mathf.Clamp(-from / 500f, LeastClosing, 1.2f);   // (from a camera far off it has some way to make up)
            if (view.RemoteLayout != null && level.Layout != null)
                lights = new WormholeLights(level, level.Layout, Quaternion.identity, view.RemoteLayout, startShipRot * Quaternion.Inverse(view.ArrivalFacing));
            StartRush(StoryAssets.Load()?.wormholeSound);
            // (how the ship lies in this region: the next one has it upright, and the passage is to join whatever it was)
            var right = startShipRot * Vector3.right;
            Debug.Log($"WormholeRide: in, the camera {far:F0} m from the middle, at {cameAt * 1000f:F0} m/s (its own {ownSpeed * 1000f:F0}), " +
                      $"pitched {Mathf.Asin(Mathf.Clamp(course.y, -1f, 1f)) * Mathf.Rad2Deg:F0} rolled {Mathf.Atan2(right.y, (startShipRot * Vector3.up).y) * Mathf.Rad2Deg:F0} deg");
        }

        void Gather(SpaceLevel spaceLevel, Wormhole wormhole)
        {
            level = spaceLevel;
            hole = wormhole;
            view = hole.View;
            hole.HoldOpen = true;
            ship = level.Player;
            lens = level.MainCamera;
            cam = lens.transform;
            chase = cam.GetComponent<ChaseCamera>();
        }

        /// <summary>The ship as it flies by itself, whatever it came in with (the user's first play test, 2026-12-19: a ship
        /// that flew in boosting sat far ahead in the view all the way through, the boost's look and sound still on; and a
        /// cloaked one "has to drop the cloak itself, as the seamless jump does"). As before the seamless planet jump
        /// (NavigationHyperJump): a boost winds down through its own closing sixth and its sound fades out, the cloak comes
        /// off through its own closing fade (2 s at most: over well before the swap, where the next orbit's ship has none
        /// on); the autopilot ends, the fast-forward and the cruise with Hold. The camera's place behind the ship is the one
        /// for the ship's own top speed at most, and the ship slows to that speed while the camera gathers there (GoIn).</summary>
        void Settle()
        {
            level.Navigation?.SetAutopilot(null);
            cameAt = Mathf.Max(0.02f, ship.SpeedMetersPerSecond / 1000f);
            ownSpeed = ship.Model != null ? Mathf.Clamp(ship.Model.TopSpeed * M, 0.02f, cameAt) : cameAt;
            cameFov = lens.fieldOfView;
            ship.Model?.WindDownBoost();
            ship.GetComponent<PlayerEngine>()?.FadeOutBoostSound();
            level.Cloak?.Disengage();
        }

        /// <summary>The view's own width: the chase camera's with no boost on, and the next orbit's camera's as its level sets it.</summary>
        float RestFov => Visuals.Aspect.VerticalFov(chase != null ? chase.baseFov : Settings.FieldOfView, lens.aspect);

        /// <summary>Nobody flies the ship or shoots, and time runs at its own pace (no fast-forward, cruise or cruise drive).</summary>
        void Hold()
        {
            ship.externalControl = true;
            ship.inputLocked = true;
            level.Navigation?.HoldForRide(true);
            if (level.Weapons != null) level.Weapons.Blocked = true;
            if (chase != null) chase.enabled = false;
        }

        /// <summary>The camera's place to the ship: where the chase camera settles behind it.</summary>
        void Formation()
        {
            if (chase == null) { camLocal = new Vector3(0f, 4f, -20f); return; }
            chase.SteadyPose(ship.transform.forward * ownSpeed, 16.7f, out var at, out var rot);
            camLocal = ship.transform.InverseTransformPoint(at);
            camTurn = Quaternion.Inverse(ship.transform.rotation) * rot;
        }

        void GoIn()
        {
            float s = Mathf.SmoothStep(0f, 1f, ms / GatherMs);
            float way = WormholeTimeline.In(ms, from, closing, WormholeTimeline.ThroatRide * R);
            // The passage hides all of the region: the rest of the way in is flown far off from it, so that what still flies at
            // the ship (missiles, their blasts) doesn't reach into the passage. Only what is drawn moves, not the wormhole.
            bool leap = !away && way >= 0.5f * R && ms >= GatherMs;
            if (!tables && ms >= TablesMs)
            {
                tables = true;
                SpaceLevel.PrepareArrival(0);   // (the next orbit's tables read here: the swap's frame is long enough)
            }
            if (leap)
            {
                away = true;
                view.transform.position += Vector3.up * AwayMeters;
            }
            // Straight on to the mouth, and there it stays: from then on the skies move, not the ship.
            var centre = view.transform.position;
            var shipAt = startShip + course * (Mathf.Min(way, 0f) - from) + (centre - startCentre);
            var eye = shipAt + Vector3.Lerp(startCam - startShip, startShipRot * camLocal, s);
            cam.SetPositionAndRotation(eye, Quaternion.Slerp(startCamRot, startShipRot * camTurn, s));
            ship.transform.SetPositionAndRotation(shipAt, startShipRot);
            // (what a boost or the cruise left: the speed down to the ship's own and the view back to its own width, with the
            // camera's glide; the next orbit's camera has no boost to show, and a wider view would jump at the swap)
            ship.ExternalSpeedMetersPerSecond = Mathf.Lerp(cameAt, ownSpeed, s) * 1000f;
            lens.fieldOfView = Mathf.Lerp(cameFov, RestFov, s);
            if (leap) Carry(Vector3.up * AwayMeters);
            // The passage takes over from the ball. What still shows of the ball meanwhile is what showed from outside, seen
            // from where it was seen and from ever nearer, never from the mouth itself (there the light's way has all of that
            // sky in a line). The passage is seen round the ball's middle at first (it begins as the ball's own picture of
            // it), round the way flown soon after.
            float near = Mathf.Max(from, -0.1f * R), come = 1f - Mathf.InverseLerp(from, 0.2f * R, way);
            var look = WormholeTimeline.Passage(ms);
            var round = Vector3.Slerp(-startFrom, course, Mathf.SmoothStep(0f, 1f, ms / AxisMs));
            view.Ride(Mathf.Lerp(near, from, come * come), WormholeTimeline.ThroatSeen, startFrom, round,
                      view.ArrivalFacing * Quaternion.Inverse(startShipRot), look);
            lights?.Blend(look.light, look.lit);
            Quiet(1f - Mathf.SmoothStep(0f, 1f, ms / HushMs));
            Burn(way > 0f ? 1f : 0f);
            Rush(ms / WormholeTimeline.EnterMs);
        }

        ParticleSystem.Particle[] trail;

        /// <summary>What the ship trails in the world (its engines' plume) goes along when the ship is put elsewhere. Left where
        /// it was, with the particles of that frame flung off by the leap (they take the nozzle's speed along), the engines
        /// were dark for a frame in the middle of the passage.</summary>
        void Carry(Vector3 by)
        {
            foreach (var ps in ship.GetComponentsInChildren<ParticleSystem>())
            {
                if (ps.main.simulationSpace != ParticleSystemSimulationSpace.World || !ps.isPlaying) continue;
                int n = ps.particleCount;
                if (trail == null || trail.Length < n) trail = new ParticleSystem.Particle[Mathf.Max(n, 64)];
                n = ps.GetParticles(trail, n);
                for (int i = 0; i < n; i++) trail[i].position += by;
                ps.Simulate(1e-4f, false, false, false);   // (the system makes the leap now: what it sheds on it goes with the rest)
                ps.Clear(false);
                ps.SetParticles(trail, n);
                ps.Play(false);
            }
        }

        /// <summary>The middle: the original's ride, with the next orbit swapped in instead of loaded.</summary>
        void Swap()
        {
            swapped = true;   // (the level left stands a frame or two more, as it is now)
            if (!tables) SpaceLevel.PrepareArrival(0);
            carriedClock = clock;
            carriedWorst = worstIn;
            carriedWorstAt = worstInAt;
            carriedOver = Mathf.Clamp(ms - WormholeTimeline.EnterMs, 0f, MaxStepMs);   // (the way out goes on from this millisecond)
            view.HandOver(out carriedRemote, out carriedSky, out carriedFlow);
            carriedFrom = level.Layout;
            carriedCamLocal = camLocal;
            carriedCamTurn = camTurn;
            carriedHeading = startShipRot;
            carriedVoid = view.RemoteLayout != null && view.RemoteLayout.alienOrbit ? view.RemoteLayout : null;
            carrying = true;
            leave();
        }

        // ---- out ----------------------------------------------------------------------------------------------------------

        /// <summary>The end of the next level's Awake: the ship in the middle of the passage, its arrival where the level put it.</summary>
        public static WormholeRide Arrive(SpaceLevel level, Wormhole hole)
        {
            if (hole == null || hole.View == null) { Drop(); return null; }
            var ride = level.gameObject.AddComponent<WormholeRide>();
            ride.ComeOut(level, hole);
            return ride;
        }

        void ComeOut(SpaceLevel spaceLevel, Wormhole wormhole)
        {
            Gather(spaceLevel, wormhole);
            ComingOut = true;
            camLocal = carriedCamLocal;
            camTurn = carriedCamTurn;
            cameWith = carriedHeading;
            cameFrom = carriedFrom;
            // what was ahead is here now, and the other end is the region left (its sky)
            view.TakeOver(level, carriedSky, carriedRemote, carriedFrom, carriedFlow);
            clock = carriedClock;   // (the first frame out is the swap's: from the last one in)
            worstIn = carriedWorst;
            worstInAt = carriedWorstAt;
            ms = carriedOver;
            carrying = false;
            carriedRemote = carriedSky = null;
            carriedFrom = null;
            carriedVoid = null;
            Hold();
            Rebase();
        }

        /// <summary>The ship's arrival as the level has it now (again when SpaceLevel.MovePlayer puts it elsewhere): the mouth behind it.</summary>
        public void Rebase()
        {
            arrivalAt = ship.transform.position;
            facing = ship.transform.rotation;
            hole.transform.position = arrivalAt - facing * Vector3.forward * (Wormhole.BehindUnits * M);
            lag = -camLocal.z;
            lights = cameFrom != null && level.Layout != null
                ? new WormholeLights(level, cameFrom, facing * Quaternion.Inverse(cameWith), level.Layout, Quaternion.identity) : null;
            ownSpeed = ship.Model != null ? Mathf.Max(0.02f, ship.Model.MoveSpeed * M) : FlightModel.BaseSpeed * M;
            Place();
        }

        const float OutsideEnd = Wormhole.BehindUnits * M - WormholeView.MouthAt;
        /// <summary>How far out of the mouth the camera is (m, below 0 inside).</summary>
        float Outside => -WormholeTimeline.Out(ms, WormholeTimeline.ThroatRide * R, OutsideEnd - lag, ownSpeed);

        void GoOut()
        {
            // a level script's camera, or a key once the mouth is behind: the ship is at its place at once
            if (chase != null && chase.scriptCamera) { Finish(false); return; }
            if (ms >= WormholeTimeline.ExitMs || (Outside > 0.5f * R && SpaceLevel.PlayerTriedToFly())) { Finish(true); return; }
            Place();
        }

        void Place()
        {
            float outside = Outside;
            var forward = facing * Vector3.forward;
            var at = arrivalAt - forward * (OutsideEnd - lag - Mathf.Max(0f, outside));
            ship.transform.SetPositionAndRotation(at, facing);
            ship.ExternalSpeedMetersPerSecond = ownSpeed * 1000f;
            cam.SetPositionAndRotation(at + facing * camLocal, facing * camTurn);
            float clear = Mathf.Clamp01(outside / (0.5f * R));
            var off = cam.position - hole.transform.position;
            var n = off.sqrMagnitude > 1f ? Vector3.Slerp(forward, off.normalized, clear) : forward;
            var look = WormholeTimeline.Passage(WormholeTimeline.EnterMs + ms);
            view.Ride(-outside, WormholeTimeline.ThroatSeen, n, forward, cameWith * Quaternion.Inverse(facing), look);
            // (the region all round, the sky that comes up the tube at the end, a side a frame: lit as the level lights it;
            // from the third frame out on: the swap's own two have the next orbit's build in them)
            if (frames >= AroundFromFrame)
            {
                lights?.Blend(1f, 1f);
                view.DrawAround();
            }
            lights?.Blend(look.light, look.lit);
            Quiet(look.arrival);
            Burn(outside < 0f ? 1f : 0f);
            Rush(1f - ms / WormholeTimeline.ExitMs);
            // (a closing mouth shrinks what the passage is drawn on: not before the arrival is as it is)
            if (outside > 0.75f * R && look.arrival >= 1f) CloseBehind();
        }

        void CloseBehind()
        {
            if (hole == null || !hole.HoldOpen) return;
            hole.HoldOpen = false;
            hole.CloseNow();
        }

        /// <summary>The flight is the player's again ('camera': the view goes on from here; else a script has it).</summary>
        void Finish(bool camera)
        {
            ComingOut = false;
            view.RideOver();
            lights?.End();
            CloseBehind();
            Quiet(1f);
            Burn(0f);
            EndRush();
            ship.transform.SetPositionAndRotation(arrivalAt, facing);
            ship.externalControl = false;
            level.Navigation?.HoldForRide(false);
            level.EndWormholeArrival();
            Debug.Log($"WormholeRide: out. Frames (real ms): in worst {worstIn:F0} (at {worstInAt:F0}), the swap {swapFrame:F0} then {nextFrame:F0}, " +
                      $"out worst {worstOut:F0} (at {worstOutAt:F0}), mean {(frames > 2 ? outSum / (frames - 2) : 0f):F1} over {Mathf.Max(0, frames - 2)}");
            if (camera && chase != null && !chase.scriptCamera)
            {
                chase.Snap();
                chase.CarryView(camLocal, camTurn);
            }
            Destroy(this);
        }

        // ---- both -----------------------------------------------------------------------------------------------------------

        void LateUpdate()
        {
            if (level == null || ship == null || swapped || (!GoingIn && !ComingOut)) return;
            // (no more than a short step a frame: the frame the next orbit is built in doesn't throw the ship ahead)
            float dt = Mathf.Min(Time.deltaTime * 1000f, MaxStepMs);
            if (dt <= 0f) { if (Time.timeScale <= 0f) clock = 0.0; return; }   // paused (its time is no frame's)
            Frames();
            if (chase != null && chase.enabled && !chase.scriptCamera) chase.enabled = false;   // (switched on again: the ride holds it)
            ms += dt;
            if (ComingOut) { GoOut(); return; }
            GoIn();
            if (ms >= WormholeTimeline.EnterMs) Swap();
        }

        /// <summary>How long the ride's frames really took, for the log's line at its end (Finish): the longest on the way in,
        /// the two the swap takes (the last one in to the first out: the next orbit's build; and the one after, its first
        /// frame's work), the longest after those. By the real clock: Unity's own frame time starts anew after a scene's
        /// load, which hides exactly these. (The user's play test, 2026-12-19, found a hitch in the crossing that the Editor's
        /// numbers can only hint at: a player's log now says what it was on that machine.)</summary>
        void Frames()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            float took = clock > 0.0 ? (float)((now - clock) * 1000.0) : 0f;
            clock = now;
            if (took <= 0f) return;
            if (GoingIn)
            {
                if (took > worstIn) { worstIn = took; worstInAt = ms; }
                return;
            }
            frames++;
            if (frames == 1) swapFrame = took;
            else if (frames == 2) nextFrame = took;
            else
            {
                outSum += took;
                if (took > worstOut) { worstOut = took; worstOutAt = ms; }
            }
        }

        /// <summary>The region's fog sprites, the motes the ship flies through (in the passage it stands still: they hung in
        /// it like pebbles) and the sun's glare ('shown' 0 in the passage, back as the arrival comes into sight).</summary>
        void Quiet(float shown)
        {
            level.Fog?.Fade(shown);
            level.Motes?.Fade(shown);
            if (level.Backdrop != null) level.Backdrop.flareShown = shown;
        }

        /// <summary>The engines' plume in the passage, where the passage moves and not the ship (its particles come per distance
        /// flown: none at a standstill).</summary>
        void Burn(float share)
        {
            if (exhaust == null) exhaust = ship.GetComponentInChildren<ShipExhaust>();
            if (exhaust != null) exhaust.stationary = share;
        }

        /// <summary>The wormhole's own loop as the rush of the passage: it goes on over the swap (no object of either level).</summary>
        static void StartRush(AudioClip clip)
        {
            EndRush();
            clip = Modding.ModSounds.Get(clip);
            if (clip == null) return;
            var go = new GameObject("Wormhole rush");
            DontDestroyOnLoad(go);
            rush = go.AddComponent<AudioSource>();
            rush.playOnAwake = false;
            rush.loop = true;
            rush.spatialBlend = 0f;
            rush.clip = clip;
            rush.volume = 0f;
            rush.Play();
        }

        /// <summary>'depth' 0 outside .. 1 in the middle of the passage.</summary>
        static void Rush(float depth)
        {
            if (rush == null) return;
            float t = Mathf.SmoothStep(0f, 1f, depth);
            rush.volume = Settings.SfxVolume * Mathf.Clamp01(0.15f + t) * Mathf.Clamp01(depth * 6f + 0.1f);
            rush.pitch = Mathf.Lerp(0.9f, 1.75f, t);
        }

        static void EndRush()
        {
            if (rush != null) Destroy(rush.gameObject);
            rush = null;
        }

        void OnDestroy()
        {
            if (!swapped && (GoingIn || ComingOut)) lights?.End();   // (not the level left at the swap: the next one's ride has the light)
            if (!swapped && (GoingIn || ComingOut)) EndRush();   // (the level went another way: the menu)
        }
    }
}
