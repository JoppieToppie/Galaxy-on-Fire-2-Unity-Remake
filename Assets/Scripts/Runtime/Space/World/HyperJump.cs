// HyperJump.cs
// Remake, experimental (the user's request, 2026-12-12; Options > Cosmetics "Seamless planet travel", Settings.SeamlessPlanetJump):
// the planet jump flown as one unbroken flight into the next orbit, no loading screen and no arrival camera, at most 8 s from the
// start to the stop (Data.HyperJumpTimeline holds the clock). One component, two halves:
//   Depart (the orbit left; Navigation.StartHyperJump adds it): the ship computer's "Activating hyperdrive." (RADIO_0_12, unless
//     Settings.SeamlessJumpVoice is off) as the ship turns onto the planet; the next orbit's tables, layout, sky and planets read
//     meanwhile (SpaceLevel.PrepareArrival). Then the speed climbs as the cube of the time, the warp (Visuals.HyperWarpPass)
//     building. The next orbit's planets and sun stand in the sky turned to the ship's heading (a Backdrop of their own, as
//     SystemApproach), the planet flown at growing as a real one closes in (HyperJumpTimeline.PlanetSize, from the size it has
//     in this orbit); this orbit's shrink behind and fade; its lights and sky turn to the next one's (_SkyBlend /
//     _BlendRotation, as PlanetApproach). Past 30 km on the HUD (480 000 units) this orbit's ships are gone; at the peak the
//     next orbit takes over (SpaceLevel.SwapScene, the additive swap of the warp arrivals), its music carried on
//     (Traffic.CarryMusic) and nothing on the screen changing.
//   Arrive (the new orbit; SpaceLevel adds it at the end of Awake, after its traffic was planned at the arrival point): the ship
//     starts as far out as the deceleration carries it (HyperJumpTimeline.Remaining) on the line to the planet it flew at, and
//     slows to a stop before the station, facing that planet (OrbitLayout.PlanetArrivalPose; SpaceLevel places the arrival
//     there); the planet grows on to its own size; the orbit's ships stay off the radar until within 30 km
//     (NpcShip.RadarHidden, HiddenOnArrival); the HUD comes back as the warp clears; the controls and the chase camera at the stop.
// The camera rides with the ship the whole way (its pose to the ship taken at the start, carried over the swap), pushed back
// as the ship accelerates and thrown forward as it brakes, the field of view flung wide; the chase camera takes over at the end.

using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.Visuals;
using UnityEngine;

namespace GoF2Remake.World
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class HyperJump : MonoBehaviour
    {
        const float M = 0.05f;
        /// <summary>How fast the ship turns onto the planet while the drive spools (degrees per ms at most).</summary>
        const float TurnDegreesPerMs = 0.09f;
        /// <summary>When in the spool the next orbit's parts are read, one a frame and while the ship is still slow (ms).</summary>
        const float PrepareTablesMs = 60f, PrepareOrbitMs = 160f, PrepareSkyMs = 260f, PreparePlanetsMs = 360f, PrepareLightsMs = 460f,
            PrepareModelsMs = 560f;
        /// <summary>The ring sky of a planet ring orbit takes over from the ring billboard of the planet flown at, under the warp.</summary>
        const float RingSkyFromMs = HyperJumpTimeline.SwapMs - 1400f, RingSkyToMs = HyperJumpTimeline.SwapMs - 300f;
        /// <summary>A frame's step at most, against the frame's own average: a long frame (the swap's scene build) freezes the
        /// picture but doesn't throw the ship and the clock on (ms).</summary>
        const float StepFloorMs = 34f;
        /// <summary>The rush of the drive (the planet jump's sound 5) starts with the acceleration, a little before it.</summary>
        const float RushMs = HyperJumpTimeline.SpoolMs - 250f;

        // ---- carried over the swap -----------------------------------------------------------------------------------
        /// <summary>A jump is on its way into the next orbit: SpaceLevel's Awake reads it (the prepared tables, the arrival).</summary>
        public static bool Carrying { get; private set; }
        static float carriedMs, carriedFlow, carriedGrowth, carriedArrival, carriedStep = 16.7f;
        static Vector3 carriedCamLocal;
        static Quaternion carriedCamTurn = Quaternion.identity;
        static Vector3 carriedCamPushed;
        /// <summary>The arrival's heading, turned about the planet so the next orbit stands as it stood ahead (null: the layout's).</summary>
        static Quaternion? carriedFacing;
        // ---- the radar on the way (NpcShip.RadarHidden; a session's ships and players, Target.NetShips) ----------------
        static bool arriving, leftBehind;
        static Vector3 radarCentre;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Carrying = arriving = leftBehind = false;
            carriedMs = carriedFlow = carriedGrowth = carriedArrival = 0f;
            carriedStep = 16.7f;
            carriedCamLocal = radarCentre = Vector3.zero;
            carriedCamTurn = Quaternion.identity;
            carriedCamPushed = Vector3.zero;
            carriedFacing = null;
        }

        /// <summary>The music carried over the swap plays on unswitched (Traffic.UpdateMusic) until the ship stops.</summary>
        public static bool HoldsMusic => arriving;

        /// <summary>The heading the arrival takes in place of the layout's (SpaceLevel.SpawnPlayer), null for the layout's.</summary>
        public static Quaternion? ArrivalFacing => Carrying ? carriedFacing : null;

        /// <summary>A jump carried into a level that isn't its arrival (an arena, a load): nothing of it goes on.</summary>
        public static void Drop()
        {
            if (!Carrying) return;
            Carrying = false;
            carriedFacing = null;
            HyperWarpPass.Strength = 0f;
            Traffic.DropCarriedMusic();
            Traffic.CarryPlan(null);
        }

        /// <summary>A ship at 'position' (an NPC, a session's proxy or player) stays off the radar: every one of the orbit left
        /// once the ship is 30 km out of it (ClearOrbit), and in the next one while the ship arrives, those farther than 30 km.</summary>
        public static bool HiddenOnArrival(Vector3 position)
        {
            if (leftBehind) return true;
            if (!arriving) return false;
            float r = HyperJumpTimeline.RevealUnits * M;
            return (position - radarCentre).sqrMagnitude > r * r;
        }

        /// <summary>The lights of a scene, to turn them from one orbit's to another's (SystemApproach's).</summary>
        struct Lights
        {
            public Quaternion sun, planet;
            public Color sunColor, planetColor;
            public float sunIntensity, planetIntensity;
            public Vector4 ambient, gamma, planetGamma, planetLinear, planetWay;
        }

        SpaceLevel level;
        Navigation nav;
        ShipController ship;
        ChaseCamera chase;
        Camera cam;
        bool departing, swapped, cleared, done, sceneryGathered;
        float ms, flow, departed, cruise, arrivalSpeed;
        int targetStation;
        Transform planetBody;
        Vector3 way, arrivalAt;
        Quaternion facing;
        Vector3 camLocal;
        Quaternion camTurn = Quaternion.identity;
        Vector3 camPushed;
        // the next orbit read ahead
        Database prepared;
        OrbitLayout orbit;
        Vector3 nextArrivalAt;
        Quaternion nextFacing = Quaternion.identity;
        Material blendSky;
        Matrix4x4 blendSkyRotation = Matrix4x4.identity;
        Backdrop nextBackdrop;
        /// <summary>The planet flown at drawn over the next orbit's (Backdrop.AddOrbitPlanetStandIn) until it fades under the warp.</summary>
        bool standIn;
        /// <summary>The stand-in fades out between these (the warp near its peak, the lights turned; done before the swap).</summary>
        const float StandInFadeFromMs = HyperJumpTimeline.SwapMs - 700f, StandInFadeToMs = HyperJumpTimeline.SwapMs - 150f;
        Vector3 sunFrom;
        Lights leftLights, reachedLights;
        bool lightsRead;
        /// <summary>HyperJumpTimeline.GrowthUnits: how the planet flown at grows on the whole way.</summary>
        float growth;
        int prepareStage;
        // the planet flown at, as this orbit draws it: the next orbit's own planet takes its place exactly (Hand)
        bool targetSeen, matched;
        Vector3 targetDir;
        Quaternion targetRot = Quaternion.identity;
        float targetDrawn;
        bool targetMirror;
        Color targetTint;
        /// <summary>The next orbit's directions onto this one's (its planet onto the planet flown at), when matched.</summary>
        Quaternion back = Quaternion.identity;
        /// <summary>The next orbit's zoom of its planet (Backdrop.orbitZ) as at the stop, held the whole way.</summary>
        float arrivalZ;
        SkyLayers ringAhead;
        float meanStepMs = 16.7f;

        /// <summary>How much of the HUD shows (SpaceLevel.HudShown): none while the ship leaves, back as the warp clears.</summary>
        public float HudShown => departing ? 0f : Mathf.InverseLerp(HyperJumpTimeline.SwapMs + 700f, HyperJumpTimeline.SwapMs + 1700f, ms);

        // ---- leaving ---------------------------------------------------------------------------------------------------

        /// <summary>The jump begins (Navigation.StartHyperJump): toward 'planetWay' (world, from the camera), into 'station';
        /// 'planet' the planet's body in this orbit's sky (its size here is where the growth starts).</summary>
        public void Depart(SpaceLevel spaceLevel, Navigation navigation, int station, Vector3 planetWay, Transform planet)
        {
            level = spaceLevel;
            nav = navigation;
            ship = level.Player;
            cam = level.MainCamera;
            chase = cam != null ? cam.GetComponent<ChaseCamera>() : null;
            targetStation = station;
            planetBody = planet;
            way = planetWay.sqrMagnitude > 1e-6f ? planetWay.normalized : ship.transform.forward;
            // The planet's quad as this orbit draws it: the ship lines up on it, and the next orbit's own planet takes its place.
            targetSeen = level.Backdrop != null && planet != null
                         && level.Backdrop.PlanetLook(planet, out targetDir, out targetRot, out targetDrawn, out targetMirror, out targetTint);
            if (targetSeen) way = targetDir;
            // The speed it really flies at (free flight's too, a cruise's run-down; Navigation settles it first), not the model's
            // own: the drive takes over without a jolt.
            cruise = ship.Model != null ? Mathf.Max(0f, ship.SpeedMetersPerSecond / 1000f / M) : FlightModel.BaseSpeed;
            departing = true;
            ms = departed = 0f;
            flow = 0f;
            if (cam != null)
            {
                camLocal = ship.transform.InverseTransformPoint(cam.transform.position);
                camTurn = Quaternion.Inverse(ship.transform.rotation) * cam.transform.rotation;
            }
            if (chase != null) chase.enabled = false;
            // The cruise drive's run ahead (PlanetApproach) would set the sky's blend back every frame.
            var approach = level.GetComponent<PlanetApproach>();
            if (approach != null) approach.enabled = false;
            if (Settings.SeamlessJumpVoice)
            {
                var story = StoryAssets.Load();
                var voice = story != null ? story.Voice("RADIO_0_12") : null;   // "Activating hyperdrive." (text 1686)
                if (voice != null) PlayCarried(voice, Settings.VoiceVolume);
            }
        }

        void UpdateDeparture(float dtMs)
        {
            float before = ms;
            ms += dtMs;
            Prepare();
            // Onto the planet: quickly while the drive spools, held there after.
            var want = Quaternion.LookRotation(way, ship.transform.up);
            ship.transform.rotation = Quaternion.RotateTowards(ship.transform.rotation, want, TurnDegreesPerMs * dtMs * Mathf.Lerp(0.4f, 1f, Mathf.Clamp01(ms / 500f)));
            Fly(HyperJumpTimeline.Speed(ms, cruise, cruise), dtMs);
            if (before < RushMs && ms >= RushMs)
            {
                var sounds = CombatAudio.Load();
                if (sounds != null && sounds.jumpToPlanet != null) PlayCarried(Modding.ModSounds.Get(sounds.jumpToPlanet), Settings.SfxVolume);
            }
            if (before < HyperJumpTimeline.SwapMs - 700f && ms >= HyperJumpTimeline.SwapMs - 700f) Haptics.Play(Haptics.Jump);
            Approach();
            if (!cleared && departed >= HyperJumpTimeline.ClearUnits) ClearOrbit();
            if (ms >= HyperJumpTimeline.SpoolMs)
            {
                if (!sceneryGathered) { sceneryGathered = true; GatherScenery(); }
                RetireScenery();
            }
            Retire();
            if (!swapped && ms >= HyperJumpTimeline.SwapMs) Swap();
        }

        /// <summary>The next orbit read a piece a frame while the drive spools, so the swap only builds it.</summary>
        void Prepare()
        {
            if (prepareStage == 0 && ms >= PrepareTablesMs)
            {
                prepareStage = 1;
                SpaceLevel.PrepareArrival(0);
                prepared = SpaceLevel.Prepared;
            }
            else if (prepareStage == 1 && ms >= PrepareOrbitMs)
            {
                prepareStage = 2;
                if (prepared == null) return;
                orbit = OrbitLayout.Build(prepared, targetStation);
                orbit.PlanetArrivalPose(Session.StationIndex, out nextArrivalAt, out nextFacing);   // where SpaceLevel will put it
                // the orbit planet's zoom (getPlanetScaleFactor) as the stop will have it, held the whole way in
                var g = orbit.Unplace(new Vector3(nextArrivalAt.x, nextArrivalAt.y, -nextArrivalAt.z) / M);   // OrbitScale: the original's z
                arrivalZ = -g.z * M;
                PlanShips(g);
            }
            else if (prepareStage == 2 && ms >= PrepareSkyMs)
            {
                prepareStage = 3;
                if (orbit == null) return;
                blendSky = OrbitBuilder.MakeSky(orbit);
                if (blendSky != null)
                {
                    blendSkyRotation = blendSky.GetMatrix("_SkyRotation");
                    InterstellarField.LoadBlendSky(blendSky);
                }
            }
            else if (prepareStage == 3 && ms >= PreparePlanetsMs)
            {
                prepareStage = 4;
                if (orbit == null) return;
                PreparePlanets();
            }
            else if (prepareStage == 4 && ms >= PrepareLightsMs)
            {
                prepareStage = 5;
                if (orbit == null) return;
                sunFrom = level.Backdrop != null ? level.Backdrop.SunDirection : way;
                leftLights = ReadLights();
                level.LightFor(orbit);
                reachedLights = ReadLights();
                level.LightFor(level.Layout);
                lightsRead = true;
                ringAhead = SkyLayers.SpawnRing(orbit, cam, level.transform);
                ringAhead?.ShowRing(0f, back);
            }
            else if (prepareStage == 5 && ms >= PrepareModelsMs)
            {
                prepareStage = 6;
                if (orbit != null && prepared != null) OrbitBuilder.WarmOrbitModels(prepared, orbit);
            }
            else if (prepareStage == 6) WarmShip();
        }

        /// <summary>The next orbit's ships planned now, as SystemApproach plans an arrival's (TrafficPlan, at the arrival point in
        /// the original's coordinates, as an arrival by travel), for its traffic to take (Traffic.CarryPlan) and their models to
        /// be loaded on the way (WarmShip): at the arrival the scene's build only places them, one a frame.</summary>
        void PlanShips(Vector3 arrivalGame)
        {
            var system = prepared.Systems.Find(x => x.index == orbit.systemIndex);
            bool byTravel = Session.ArrivedByTravel;
            Session.ArrivedByTravel = true;   // (what the arrival will be: LeaveForHyperArrival)
            try { plan = TrafficPlan.Build(prepared, targetStation, system, arrivalGame); }
            finally { Session.ArrivedByTravel = byTravel; }
        }

        System.Collections.Generic.List<SpawnSpec> plan;
        int warmedShips;
        readonly System.Collections.Generic.HashSet<AssemblyData> warmed = new System.Collections.Generic.HashSet<AssemblyData>();

        /// <summary>One planned ship's model loaded a frame (AssembledObject.LoadPrefab keeps it).</summary>
        void WarmShip()
        {
            if (plan == null || prepared == null) return;
            while (warmedShips < plan.Count)
            {
                var entry = Traffic.AssemblyOf(prepared, plan[warmedShips++]);
                if (entry == null || !warmed.Add(entry)) continue;
                AssembledObject.LoadPrefab(entry);
                return;
            }
        }

        /// <summary>The turn laying the next orbit onto this one ('back': its directions onto this one's) so its own planet ('ownDir',
        /// its quad's turn 'ownRot', its png mirrored 'ownMirror') stands where this orbit draws the planet flown at ('targetRot',
        /// 'targetMirror'), its lit side on the same side (its look until the warp peaks: Backdrop.AddOrbitPlanetStandIn). The pngs
        /// have their lit rim on the right, and the two orbits' layouts
        /// mirror some planets the other way (their suns on the other side): then the next orbit turns half round the way to
        /// the planet as well, which brings its rim round to this one's (the user, 2026-12-13: keep the lit side, let the ship
        /// arrive rolled to suit, its sun where it is, the planet its own). The png shows upside down against this one's then
        /// (its features and a ring's tilt; the lit side as it was): the next orbit's own look, all of it consistent with its
        /// sun, as is the ship rolled half round in it. It turned over at once at the hand-over (the user, 2026-12-13), so this
        /// orbit's look of it is drawn over it from there and fades under the warp's peak (StandInFadeFromMs..ToMs).</summary>
        public static Quaternion HandOverTurn(Quaternion targetRot, bool targetMirror, Vector3 ownDir, Quaternion ownRot, bool ownMirror)
        {
            var turn = targetRot * Quaternion.Inverse(ownRot);
            return targetMirror == ownMirror ? turn : turn * Quaternion.AngleAxis(180f, ownDir);
        }

        /// <summary>The next orbit's planets and sun (a Backdrop of their own). Its own planet takes the place of the planet flown
        /// at the moment it shows: the next orbit turned so that planet stands where this orbit draws the other, its lit side
        /// where this orbit has it (HandOverTurn; the arrival's heading turned with it, carried over the swap), its size the
        /// same (grown from there as a real one closes in, to its own at the stop), tinted as here (its own tint by the swap);
        /// its ring (a planet ring orbit) as a billboard like the one here. The planet flown at goes the same frame.</summary>
        void PreparePlanets()
        {
            nextBackdrop = OrbitBuilder.SpawnBackdrop(orbit, cam, level.transform);
            if (nextBackdrop == null) return;
            nextBackdrop.Fade(0f, 0f);
            nextBackdrop.flareShown = 0f;
            nextBackdrop.orbitZ = arrivalZ;
            nextBackdrop.AddOrbitPlanetRing();
            // (the layout's own arrival in a mod's orbit doesn't face the planet: then the orbit only turns with the ship)
            bool hasOwn = nextBackdrop.OrbitPlanetPose(out var ownDir, out var ownRot);
            matched = targetSeen && hasOwn && Vector3.Angle(nextFacing * Vector3.forward, ownDir) < 0.5f;
            float total = HyperJumpTimeline.WayLeft(ms, departed, cruise, cruise);
            if (matched)
            {
                nextBackdrop.OrbitPlanetOwnLook(out bool ownMirror, out _);
                back = HandOverTurn(targetRot, targetMirror, ownDir, ownRot, ownMirror);
                // its size as drawn the frame before (this orbit's planetSize, LeaveSize, in), the next one's at its zoom at the stop
                level.Backdrop.PlanetLook(planetBody, out _, out _, out float drawnNow, out _, out _);
                float full = nextBackdrop.OrbitPlanetBase();
                growth = HyperJumpTimeline.GrowthUnits(full > 0f ? drawnNow / full : InterstellarSpace.PlanetFarSize, total);
                nextBackdrop.OrbitPlanetLook(null, targetTint);
                // (mirrored the other way there: its look here drawn over it, so nothing turns over at the hand-over; it fades
                //  under the warp, the lit side the same on both)
                standIn = ownMirror != targetMirror && nextBackdrop.AddOrbitPlanetStandIn(targetMirror, targetTint);
                Hand();
            }
            else growth = HyperJumpTimeline.GrowthUnits(InterstellarSpace.PlanetFarSize, total);
        }

        /// <summary>A frame of the way out: the next orbit's sky, planets, sun and lights turned onto this one's ('back': its
        /// planet where the planet flown at stands, or its arrival heading on the ship's), the planet flown at as big as the
        /// way left makes it; this orbit's other planets shrinking behind and handing over; a ring orbit's ring sky taking over
        /// from its planet's ring under the warp.</summary>
        void Approach()
        {
            float hand = HyperJumpTimeline.HandOver(ms);
            float leaving = 1f - hand;
            if (level.Backdrop != null)
            {
                level.Backdrop.planetSize = HyperJumpTimeline.LeaveSize(departed);
                level.Backdrop.Fade(leaving, leaving);
                level.Backdrop.flareShown = leaving;
                if (matched) level.Backdrop.FadePlanet(planetBody, 0f, 0f);   // (the next orbit's own planet stands in its place)
            }
            level.SkyExtras?.ShowRing(leaving, Quaternion.identity);   // (leaving a ring orbit: its ring sky goes with it)
            float sky = blendSky != null ? HyperJumpTimeline.SkyBlend(ms) : 0f;
            Shader.SetGlobalFloat("_SkyBlend", sky);
            level.Fog?.Fade(1f - Mathf.Max(sky, hand));
            if (orbit == null) return;
            if (!matched) back = ship.transform.rotation * Quaternion.Inverse(nextFacing);
            if (blendSky != null) Shader.SetGlobalMatrix("_BlendRotation", blendSkyRotation * Matrix4x4.Rotate(Quaternion.Inverse(back)));
            float turn = HyperJumpTimeline.LightTurn(ms);
            float ringSky = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(RingSkyFromMs, RingSkyToMs, ms));
            ringAhead?.ShowRing(ringSky, back);
            if (nextBackdrop != null)
            {
                nextBackdrop.Turn(back, sunFrom, turn);
                nextBackdrop.Fade(hand, hand);
                nextBackdrop.flareShown = hand;
                if (matched)
                {
                    Hand(1f - ringSky);
                    nextBackdrop.OrbitPlanetLook(null, targetTint, turn);   // (a fogged orbit's tint to the next one's: no direction in it)
                    if (standIn)
                    {
                        // (a cross-fade: the planet under it hidden while it shows, its ring and companions too, which reach past the
                        //  stand-in's disc: the two rings crossed there, the user's screenshot 2026-12-13; 1 - a^2 under a keeps the
                        //  disc at least ~85 % covered on the way)
                        float shown = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(StandInFadeFromMs, StandInFadeToMs, ms));
                        float under = 1f - shown * shown;
                        nextBackdrop.FadeOrbitPlanet(under, under * (1f - ringSky));
                        nextBackdrop.FadeOrbitPlanetStandIn(shown, shown * (1f - ringSky));
                        if (shown <= 0f) { nextBackdrop.DropOrbitPlanetStandIn(); standIn = false; }
                    }
                }
                else nextBackdrop.planetSize = HyperJumpTimeline.PlanetSize(HyperJumpTimeline.WayLeft(ms, departed, cruise, cruise), growth);
            }
            if (lightsRead) TurnLights(back, turn);
        }

        /// <summary>The next orbit's own planet in the place of the planet flown at: fully shown, its ring billboard 'ring' of
        /// it, as big as the way left makes it.</summary>
        void Hand(float ring = 1f)
        {
            float left = HyperJumpTimeline.WayLeft(ms, departed, cruise, cruise);
            nextBackdrop.planetSize = HyperJumpTimeline.PlanetSize(left, growth);
            nextBackdrop.FadeOrbitPlanet(1f, ring);
            if (level.Backdrop != null) level.Backdrop.FadePlanet(planetBody, 0f, 0f);
        }

        Lights ReadLights() => new Lights
        {
            sun = level.sunLight.transform.rotation, planet = level.planetLight.transform.rotation,
            sunColor = level.sunLight.color, planetColor = level.planetLight.color,
            sunIntensity = level.sunLight.intensity, planetIntensity = level.planetLight.intensity,
            ambient = Shader.GetGlobalVector("_GoF2SunAmbient"), gamma = Shader.GetGlobalVector("_GoF2SunGamma"),
            planetGamma = Shader.GetGlobalVector("_GoF2PlanetColor"), planetLinear = Shader.GetGlobalVector("_GoF2PlanetLinear"),
            planetWay = Shader.GetGlobalVector("_GoF2PlanetLight"),
        };

        /// <summary>The scene's lights from this orbit's toward the next one's (turned by 'back'), as SystemApproach.Update.</summary>
        void TurnLights(Quaternion back, float t)
        {
            var a = leftLights;
            var b = reachedLights;
            level.sunLight.transform.rotation = Quaternion.Slerp(a.sun, back * b.sun, t);
            level.planetLight.transform.rotation = Quaternion.Slerp(a.planet, back * b.planet, t);
            level.sunLight.color = Color.Lerp(a.sunColor, b.sunColor, t);
            level.planetLight.color = Color.Lerp(a.planetColor, b.planetColor, t);
            level.sunLight.intensity = Mathf.Lerp(a.sunIntensity, b.sunIntensity, t);
            level.planetLight.intensity = Mathf.Lerp(a.planetIntensity, b.planetIntensity, t);
            Shader.SetGlobalVector("_GoF2SunAmbient", Vector4.Lerp(a.ambient, b.ambient, t));
            Shader.SetGlobalVector("_GoF2SunGamma", Vector4.Lerp(a.gamma, b.gamma, t));
            Shader.SetGlobalVector("_GoF2PlanetColor", Vector4.Lerp(a.planetGamma, b.planetGamma, t));
            Shader.SetGlobalVector("_GoF2PlanetLinear", Vector4.Lerp(a.planetLinear, b.planetLinear, t));
            Shader.SetGlobalVector("_GoF2PlanetLight", Vector3.Slerp(a.planetWay, back * b.planetWay, t));
        }

        /// <summary>30 km out: this orbit's ships leave the radar, and stop and go, and the rest of it far behind (the station,
        /// the gate, the asteroids, the mobile stations, the wormhole) is switched off a few a frame, so the swap's tear-down of
        /// the orbit is short. In a session the ships fly on (the user, 2026-12-13: the jump in multiplayer too): the orbit's
        /// runner shows them to the others there (NetProxy) until it leaves at the swap, as a plain jump's load, and the server
        /// hands them on then (NetState.HandOver); only this game's radar drops them.</summary>
        void ClearOrbit()
        {
            cleared = true;
            leftBehind = true;
            if (NetSession.Active) return;
            if (level.Traffic != null) level.Traffic.enabled = false;
            foreach (var npc in FindObjectsByType<NpcShip>(FindObjectsInactive.Exclude)) retire.Enqueue(npc.gameObject);
        }

        /// <summary>The orbit's scenery (the station, the gate, the asteroids, the mobile stations, the wormhole) with the sphere
        /// around each, switched off one by one as it can't be seen any more (RetireScenery).</summary>
        readonly System.Collections.Generic.List<(GameObject go, Vector3 centre, float radius)> scenery = new System.Collections.Generic.List<(GameObject, Vector3, float)>();

        void GatherScenery()
        {
            void Add(GameObject go)
            {
                if (go == null || !go.activeInHierarchy) return;
                var rs = go.GetComponentsInChildren<Renderer>();
                if (rs.Length == 0) { scenery.Add((go, go.transform.position, 0f)); return; }
                var b = rs[0].bounds;
                for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
                scenery.Add((go, b.center, b.extents.magnitude));
            }
            if (level.Asteroids != null) foreach (Transform a in level.Asteroids) Add(a.gameObject);
            Add(level.Station);
            Add(level.Jumpgate);
            foreach (var m in level.Mobiles) if (m != null) Add(m.gameObject);
            if (level.Wormhole != null) Add(level.Wormhole.gameObject);
        }

        /// <summary>Scenery the camera can't see any more (behind it, or under ~1.5 mrad across: below a pixel) goes into the
        /// retire queue; the rest goes at the swap with the orbit.</summary>
        void RetireScenery()
        {
            if (scenery.Count == 0 || cam == null) return;
            var at = cam.transform.position;
            var ahead = cam.transform.forward;
            for (int i = scenery.Count - 1; i >= 0; i--)
            {
                var (go, centre, radius) = scenery[i];
                var to = centre - at;
                float dist = to.magnitude;
                bool behind = Vector3.Dot(to, ahead) < -radius;
                bool tiny = dist > 1f && radius / dist < 0.0015f;
                if (!behind && !tiny) continue;
                retire.Enqueue(go);
                scenery.RemoveAt(i);
            }
        }

        readonly System.Collections.Generic.Queue<GameObject> retire = new System.Collections.Generic.Queue<GameObject>();
        readonly System.Diagnostics.Stopwatch retireWatch = new System.Diagnostics.Stopwatch();

        /// <summary>The orbit left switched off a little a frame (ClearOrbit): 2 ms of it at most, one object at least.</summary>
        void Retire()
        {
            if (retire.Count == 0) return;
            retireWatch.Restart();
            do
            {
                var go = retire.Dequeue();
                if (go != null && go.activeSelf) go.SetActive(false);
            } while (retire.Count > 0 && retireWatch.Elapsed.TotalMilliseconds < 2.0);
        }

        void Swap()
        {
            swapped = true;
            leftBehind = false;
            Carrying = true;
            carriedMs = ms;
            carriedFlow = flow;
            carriedGrowth = growth;
            carriedArrival = cruise;
            carriedStep = meanStepMs;
            carriedCamLocal = camLocal;
            carriedCamTurn = camTurn;
            carriedCamPushed = camPushed;   // (the camera's eased push goes on from where it is)
            // the arrival heading the next orbit stood on: its planet ahead as the ship sees it now
            carriedFacing = matched ? Quaternion.Inverse(back) * ship.transform.rotation : (Quaternion?)null;
            Traffic.CarryMusic(level.Traffic);
            Traffic.CarryPlan(plan);
            nav.LeaveForHyperArrival(targetStation);
        }

        // ---- arriving --------------------------------------------------------------------------------------------------

        /// <summary>The new orbit's end of the jump (SpaceLevel, Awake's end): the ship put back along its arrival heading as far
        /// as the rest of the deceleration carries it.</summary>
        public void Arrive(SpaceLevel spaceLevel)
        {
            level = spaceLevel;
            nav = level.Navigation;
            ship = level.Player;
            cam = level.MainCamera;
            chase = cam != null ? cam.GetComponent<ChaseCamera>() : null;
            departing = false;
            swapped = true;
            Carrying = false;
            ms = Mathf.Max(carriedMs, HyperJumpTimeline.SwapMs);
            flow = carriedFlow;
            growth = carriedGrowth;
            meanStepMs = carriedStep;
            camLocal = carriedCamLocal;
            camTurn = carriedCamTurn;
            camPushed = carriedCamPushed;
            carriedFacing = null;
            arrivalAt = ship.transform.position;
            facing = ship.transform.rotation;
            // the way left as the orbit left planned it, so the planet's size and the ship's place go on from there
            arrivalSpeed = carriedArrival > 0f ? carriedArrival : ship.Model != null ? Mathf.Max(0f, ship.Model.MoveSpeed) : FlightModel.BaseSpeed;
            nav?.HoldForHyperArrival(true);
            if (chase != null) chase.enabled = false;
            var approach = level.GetComponent<PlanetApproach>();
            if (approach != null) approach.enabled = false;
            Shader.SetGlobalFloat("_SkyBlend", 0f);
            if (level.Backdrop != null)
            {
                level.Backdrop.Fade(1f, 1f);
                level.Backdrop.flareShown = 1f;
                // its planet's zoom as at the stop the whole way in (its size the growth's alone, as on the way out)
                var g = level.Layout.Unplace(new Vector3(arrivalAt.x, arrivalAt.y, -arrivalAt.z) / M);
                level.Backdrop.orbitZ = -g.z * M;
            }
            level.Fog?.Fade(0f);
            arriving = true;
            Place();
            PlaceCamera(meanStepMs);
            UpdateWarp(0f);
        }

        void UpdateArrival(float dtMs)
        {
            ms += dtMs;
            var before = ship.transform.position;
            Place();
            ship.ExternalSpeedMetersPerSecond = (ship.transform.position - before).magnitude / (dtMs / 1000f);
            level.Fog?.Fade(Mathf.InverseLerp(HyperJumpTimeline.SwapMs, HyperJumpTimeline.TotalMs, ms));
            if (ms >= HyperJumpTimeline.TotalMs) Finish();
        }

        /// <summary>Where the deceleration has the ship now: short of the arrival point by what is left of the way; the planet
        /// ahead as big as that leaves it.</summary>
        void Place()
        {
            float left = HyperJumpTimeline.Remaining(ms, arrivalSpeed);
            ship.transform.SetPositionAndRotation(arrivalAt - facing * Vector3.forward * (left * M), facing);
            radarCentre = ship.transform.position;
            if (level.Backdrop != null) level.Backdrop.planetSize = HyperJumpTimeline.PlanetSize(left, growth);
        }

        void Finish()
        {
            if (done) return;
            done = true;
            arriving = false;
            ship.transform.SetPositionAndRotation(arrivalAt, facing);
            HyperWarpPass.Strength = 0f;
            if (level.Backdrop != null)
            {
                level.Backdrop.planetSize = 1f;
                level.Backdrop.orbitZ = null;
                level.Backdrop.Fade(1f, 1f);
                level.Backdrop.flareShown = 1f;
            }
            level.Fog?.Fade(1f);
            Traffic.DropCarriedMusic();   // (taken over by this orbit's traffic long before, unless it had none)
            Traffic.CarryPlan(null);
            nav?.HoldForHyperArrival(false);
            if (chase != null)
            {
                chase.enabled = true;
                chase.Snap();
                chase.CarryView(camLocal, camTurn);
            }
            var approach = level.GetComponent<PlanetApproach>();
            if (approach != null) approach.enabled = true;
            Destroy(this);
        }

        // ---- both halves -----------------------------------------------------------------------------------------------

        void Fly(float speed, float dtMs)
        {
            float step = speed * dtMs;
            departed += step;
            ship.transform.position += ship.transform.forward * (step * M);
            ship.ExternalSpeedMetersPerSecond = dtMs > 0f ? step * M / (dtMs / 1000f) : 0f;
        }

        void Update()
        {
            if (ship == null || done) return;
            float dtMs = Step();
            if (dtMs <= 0f) return;   // paused: the jump holds with the game
            if (departing) UpdateDeparture(dtMs);
            else UpdateArrival(dtMs);
            if (done) return;
            UpdateWarp(dtMs);
        }

        void LateUpdate()
        {
            if (ship == null || done || Time.deltaTime <= 0f) return;
            PlaceCamera(lastStepMs);
        }

        float lastStepMs;

        /// <summary>This frame's step (ms): the frame's time, but no more than twice the recent frames' (StepFloorMs at least), so
        /// the swap's long frame (the next orbit built in one, SpaceLevel.SwapScene) doesn't throw the ship ahead after it.</summary>
        float Step()
        {
            float raw = Time.deltaTime * 1000f;
            if (raw <= 0f) return lastStepMs = 0f;
            float step = Mathf.Min(raw, Mathf.Max(StepFloorMs, 2f * meanStepMs));
            meanStepMs = Mathf.Lerp(meanStepMs, step, 0.1f);
            return lastStepMs = step;
        }

        void UpdateWarp(float dtMs)
        {
            float strength = HyperJumpTimeline.Warp(ms);
            flow += dtMs / 1000f * (0.4f + 2.2f * strength);
            HyperWarpPass.Strength = strength;
            HyperWarpPass.Course = ship.transform.forward;
            HyperWarpPass.Flow = flow;
        }

        /// <summary>The camera at its pose to the ship, pushed along it (eased, so the push and the pull have weight), a shake
        /// with the warp's strength, the field of view widened.</summary>
        void PlaceCamera(float dtMs)
        {
            if (cam == null) return;
            if (chase != null && chase.enabled) chase.enabled = false;   // (something switched it back on: the jump holds it)
            var push = new Vector3(0f, 0f, HyperJumpTimeline.CameraPush(ms));
            camPushed = dtMs <= 0f ? push : Vector3.Lerp(camPushed, push, 1f - Mathf.Exp(-dtMs / 140f));
            float strength = HyperJumpTimeline.Warp(ms);
            float t = Time.time * 23f;
            var shake = new Vector3(Mathf.PerlinNoise(t, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, t) - 0.5f, 0f) * (0.35f * strength * strength);
            var st = ship.transform;
            cam.transform.SetPositionAndRotation(st.TransformPoint(camLocal + camPushed + shake), st.rotation * camTurn);
            float baseFov = chase != null ? chase.baseFov : Settings.FieldOfView;
            cam.fieldOfView = Aspect.VerticalFov(baseFov + HyperJumpTimeline.FovAdd(ms), cam.aspect);
        }

        /// <summary>A sound that outlives the orbit left (the swap destroys its objects).</summary>
        static void PlayCarried(AudioClip clip, float volume)
        {
            if (clip == null) return;
            var go = new GameObject("HyperJump sound");
            DontDestroyOnLoad(go);
            var source = go.AddComponent<AudioSource>();
            source.spatialBlend = 0f;
            source.playOnAwake = false;
            source.PlayOneShot(clip, volume);
            Destroy(go, clip.length + 0.2f);
        }

        void OnDestroy()
        {
            if (blendSky != null) Destroy(blendSky);
            if (!swapped) leftBehind = false;   // (a jump that never got there: the orbit's ships back on the radar)
            // (the orbit left goes with its jump half-way: the warp carries on in the arrival's hands)
            if (departing && swapped) return;
            if (!done) { arriving = false; HyperWarpPass.Strength = 0f; }
        }
    }
}
