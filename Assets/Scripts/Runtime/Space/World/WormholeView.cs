// WormholeView.cs
// Remake (the user's request, 2026-12-18; Options > Cosmetics "Wormhole", Settings.SeamlessWormhole): a Wormhole drawn as a ball of
// bent space, effects only, in place of the original's model: this region is bent round it, the passage through it shows in
// it, and that passage can be flown through (WormholeRide). The light's way through it is Data.WormholeOptics (the wormhole of
// the film Interstellar, as its makers' paper has it), made into a small table for where the camera is;
// Resources/GoF2PostFx/Wormhole.shader draws it on the inside of a sphere.
// The look (the user, 2026-12-18, of a first one with a ring of swirling arms round a clear window: "a dark ball with light
// round it", "not the other side seen at once"; of a second, with two stills of the film: what is at the other side is bent
// in the ball, "it can't be that the station over there is plain to see with no bending at all", and the passage, walls of
// bright streaks then, "isn't up to standard"; so the ball was the other side's whole sky as a mirrored ball would show
// it, dark with its stars as points (Knee, Exposure, StarLight), nothing painted on it but a faint line at its rim; then,
// with a still of that ball: "this wormhole, before one goes in, takes the current region's background directly, not the
// other side's", and its view "has to be moving as well, then once in the wormhole the player will feel it joins on with
// no seam"): the ball shows the passage itself as it is before a ride, a tube whose walls are this region's own sky (Sky:
// its sky and no more, WormholePanorama), running (WormholeTimeline.RestRate), seen through the ball; dark, its stars as
// points, the faint line at its rim. Nothing of the other end shows in it.
// The passage (the user, 2026-12-18, of one that was the same light in a long throat, the far sky a ball ahead in shells of
// itself: "in the passage the space stops turning for no reason, and the turning isn't right either; handle it with a
// background that changes colour, like Star Citizen's wormhole"; of a tube of cloud: "why is it blurred as if under a sheet
// of frosted acrylic?"; of a tube with a wall like a mirror of water, in colours of its own, a light at its end: "what I
// want is the inside to be the same as that starry sky seen from outside, this is no different from flying inside plastic
// film", "the tunnel doesn't change colour, it slowly becomes the other starry sky's colour", its end "a gentle fading out",
// "a dimension unfolding, not a pipe's way out", and going in the same; then of the two skies folded in and out again with
// doubles of the ship in them: "satisfied only with the hole's outer look and the effect of entering it", and to go by the
// film's paper; of the trip as that paper has it, the sky flown into plain all round: "Interstellar's wormhole does have
// that kind of tube. I simply didn't want a tube to go in by and a tube to come out of, which doesn't mean it isn't to
// look like a tube", coming out "a slow withdrawal from the distortion into normal space", and "the wormhole doesn't
// show the other region's colours directly"; and of a straight tube that opened out into the sky ahead, the arrival
// fading into that: "there shouldn't be ripples on water", "the station comes fading in, of all things", "the tunnel
// needs some feel of folds and waves, for a passage can't be a straight line"; Data.WormholeTimeline has it all): a
// tube of sky, nothing painted. The ball's picture of it, grown until it is all there is to see, opens out round the
// ship and is the tube: walls that are the skies themselves, bent round the way flown and running past
// (WormholeTimeline.Passage, the shader's Tubed), the sky left at first, laid over little by little by the sky ahead; a
// tube that sways, with folds in its wall (the shader's Meet). At the end the sky ahead as it is, drawn out along the
// way as a wall of the tube is, with all of the arrival in it (the screen behind the passage, and Around for what is
// off it: the shader's Ahead), comes up the tube; then it is drawn out less and less, and is the arrival. A sky lies
// as it does in its own region: nothing has to turn into place.
// The place and the rules stay the Wormhole's own: its mouth opens where the original counts a ship as inside
// (Wormhole.InsideUnits from the middle), so the way to the mouth is the way to the point where the ride begins.
//   the camera's place 'l' (mouth radii from the middle of the throat)  outside: half the throat + the way to the mouth

using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.Visuals;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace GoF2Remake.World
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class WormholeView : MonoBehaviour
    {
        const float M = OrbitLayout.MetersPerUnit;
        /// <summary>The mouth's radius (8000 units: the original's bright middle), and how far out space is seen bent, in radii.</summary>
        public const float MouthMeters = 8000f * M, Reach = 4.6f;
        /// <summary>From the middle to where the mouth begins.</summary>
        public const float MouthAt = Wormhole.InsideUnits * M;
        const float ShipBubble = 110f;     // what is nearer than this is never bent: the ship's own (farther for a big ship: Bubble)
        const float LeastSize = 0.004f;
        const float DustFrom = 4.5f, DustGone = 2f;   // the level's fog sprites thin out from here to here (mouth radii from the middle)
        // The look of a sky in it and in its passage (the shader's Deep and Stars): its faint light goes (light Knee times that sky's
        // mean is half gone), a bright sky is no brighter in it than a dim one (Exposure), its stars are put back as points
        // (StarLight) with short trails on a ride (Trails: radians of sky at 45 degrees off the way), no image of it past
        // the first is brighter than FurtherLight; the rim's line and the breath of it on the limb.
        const float Knee = 3f, Exposure = 0.05f, StarLight = 1f, Trails = 0.02f, FurtherLight = 0.2f, RimLight = 0.4f, LimbGlow = 0.03f;
        // The passage: how long a shutter draws its stars out (s: the paper's figure 12 has a film camera's, "approximately
        // 0.02 seconds"), and what a sky's picture shows no finer than in it (texels: drawn out, the picture's own stars
        // are blurs; its stars are put back as points).
        const float Shutter = 0.02f, GrainTexels = 2.5f;
        const float FlowWrap = 600f;       // (how far the walls have run is kept below this: any number of times the tube's band)
        const float Settled = 0.002f;      // the light's table stays while the camera has moved less than this share of its way to the mouth

        static Shader shader;
        static Mesh sphere;

        Wormhole hole;
        SpaceLevel level;
        Camera cam;
        Material material;
        MeshRenderer sphereRenderer;
        Texture2D table;
        readonly ushort[] light = new ushort[WormholeOptics.Width * 2];
        readonly double[] ends = new double[WormholeOptics.Width];
        float filledAt = float.NaN, filledHalf;
        bool asking;
        UniversalAdditionalCameraData depthOf;
        CameraOverrideOption depthBefore;
        int frames;
        bool handed;    // the pictures are the next level's now (still drawn here to the end of the frame)
        bool leaving;   // this is the mouth a ride comes out of
        bool warmed;    // the arrival's models and pictures are being read ahead (OrbitBuilder.WarmArrival)
        float dust = 1f;   // what this mouth leaves of the level's fog sprites
        float flowed;   // how far the passage's walls have run in the ball (tube radii): a ride's go on from there

        /// <summary>The other end's sky (the passage's walls go over to it on a ride) and this region as it is bent round the
        /// ball, as drawn ahead.</summary>
        public WormholePanorama Remote { get; private set; }
        public WormholePanorama Local { get; private set; }
        /// <summary>This region's sky and no more (Local has its sun and planets in it): the walls of the passage, in the ball
        /// and on a ride, which takes it and Remote along. Null at the mouth a ride comes out of: there Local is such a one,
        /// the sky flown into.</summary>
        public WormholePanorama Sky { get; private set; }
        /// <summary>At the mouth a ride comes out of: this region with its sun and planets, as the arriving ship has it (DrawAround).
        /// The sky ahead that comes up the tube at the end of a ride is this (what is solid in it is the screen's own
        /// picture, behind the passage), and it is what is bent round the mouth afterwards.</summary>
        public WormholePanorama Around { get; private set; }
        /// <summary>The other end's layout (its arrival is where the ride comes out), null until it is made.</summary>
        public OrbitLayout RemoteLayout { get; private set; }
        public Vector3 ArrivalAt { get; private set; }
        public Quaternion ArrivalFacing { get; private set; } = Quaternion.identity;
        // The ride's say (Ride)
        public bool Ridden { get; private set; }
        /// <summary>The mouth a ride came out of, until it has closed and let its pictures go (Forget).</summary>
        public bool Leaving => leaving;
        float rideWay, rideHalf;
        WormholeTimeline.Look rideLook;
        Vector3 rideFrom = Vector3.back, rideCourse = Vector3.forward;
        Quaternion rideOther = Quaternion.identity;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { shader = null; sphere = null; }

        /// <summary>The option is on and this device draws it. Not in VR (a flight of the whole view through a tunnel).</summary>
        public static bool Wanted => Settings.SeamlessWormhole && !VrFlags.Enabled && Available;

        static bool Available
        {
            get
            {
                if (shader == null) shader = Resources.Load<Shader>("GoF2PostFx/Wormhole");
                return shader != null && shader.isSupported && SystemInfo.SupportsTextureFormat(TextureFormat.RGHalf);
            }
        }

        public static WormholeView Attach(Wormhole hole)
        {
            var go = new GameObject("Seamless wormhole");
            go.transform.SetParent(hole.transform, false);
            var v = go.AddComponent<WormholeView>();
            v.hole = hole;
            v.material = new Material(shader) { name = "Wormhole", hideFlags = HideFlags.DontSave };
            v.table = new Texture2D(WormholeOptics.Width, 1, TextureFormat.RGHalf, false, true)
            {
                name = "Wormhole light", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave,
            };
            v.material.SetTexture("_Table", v.table);
            go.AddComponent<MeshFilter>().sharedMesh = Sphere;
            var r = v.sphereRenderer = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = v.material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.enabled = false;
            return v;
        }

        void OnEnable() => RenderPipelineManager.beginCameraRendering += OnBeginCamera;

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            Ask(false);
            Dust(float.MaxValue);
        }

        void OnDestroy()
        {
            if (material != null) Destroy(material);
            if (table != null) Destroy(table);
            Forget();
        }

        // ---- the two regions --------------------------------------------------------------------------------------------

        void Update()
        {
            bool on = hole != null && hole.Visible;
            Ask(on);
            if (!on || handed) return;
            if (level == null) level = FindAnyObjectByType<SpaceLevel>();
            if (level == null || level.Layout == null || level.MainCamera == null) return;
            if (++frames < 3) return;   // (the level's first frames have enough to do)
            Prepare(false);
        }

        /// <summary>A step of drawing the two regions ahead, or ('all') the rest of it at once.</summary>
        public void Prepare(bool all)
        {
            if (level == null) level = FindAnyObjectByType<SpaceLevel>();
            if (level == null || level.Layout == null || handed) return;
            if (Local == null) { Local = new WormholePanorama(level.Layout, hole.transform.position, false); if (!all) return; }
            if (!Local.Ready) { if (all) Local.Complete(); else { Local.Step(); return; } }
            // (this region's sky alone next: the ball shows nothing until it has it)
            if (!leaving)
            {
                if (Sky == null) { Sky = new WormholePanorama(level.Layout, hole.transform.position, true); if (!all) return; }
                if (!Sky.Ready) { if (all) Sky.Complete(); else { Sky.Step(); return; } }
            }
            if (RemoteLayout == null)
            {
                if (!level.WormholeDestination(hole, out int to)) return;
                var dice = Random.state;   // (the Void's arrival is drawn at random: not out of the level's own dice)
                RemoteLayout = OrbitLayout.Build(level.Database, to);
                Random.state = dice;
                RemoteLayout.ArrivalPose(level.Layout.stationIndex, out var at, out var facing);
                ArrivalAt = at;
                ArrivalFacing = facing;
                if (!all) return;
            }
            // What a ride will arrive in, read in the background from here on (the user's play test, 2026-12-19: "there is a
            // clear hitch in the crossing ... it must be the preloading"): the swap's frame found the arrival's station, gate
            // and pictures unread and cooked their collision hulls in it.
            if (!warmed)
            {
                warmed = true;
                OrbitBuilder.WarmArrival(level.Database, RemoteLayout);
            }
            ModelWarmup.Pump();
            if (Remote == null)
            {
                // (seen from where its mouth will be: behind the arriving ship, SpaceLevel.PlaceArrivalWormhole)
                Remote = new WormholePanorama(RemoteLayout, ArrivalAt - ArrivalFacing * Vector3.forward * (Wormhole.BehindUnits * M), true);
                if (!all) return;
            }
            if (!Remote.Ready) { if (all) Remote.Complete(); else Remote.Step(); }
        }

        /// <summary>At the mouth a ride comes out of: one more side of this region's picture with its sun and planets (Around);
        /// false once it is all drawn. The ride calls it with the level lit as it will be: a planet lit by the scene's sun was
        /// another one in it while the light of the region left was still on it.</summary>
        public bool DrawAround()
        {
            if (!leaving || level == null || level.Layout == null || level.MainCamera == null) return false;
            if (Around != null && Around.Ready) return false;
            // (under this level's own sky: a level swapped in isn't the active scene, whose sky is the one set, in its first frame)
            if (Around == null)
            {
                if (SceneManager.GetActiveScene() != gameObject.scene) return true;
                Around = new WormholePanorama(level.Layout, level.MainCamera.transform.position, false);
            }
            Around.Step();
            return !Around.Ready;
        }

        /// <summary>The regions are drawn anew when next needed (it leads elsewhere, or has opened again).</summary>
        public void Forget()
        {
            if (!handed) { Remote?.Release(); Sky?.Release(); }
            Local?.Release();   // (the ride takes the two skies along, not this: its texture is the arrival's own picture's next)
            Around?.Release();
            Remote = Local = Sky = Around = null;
            RemoteLayout = null;
            handed = leaving = warmed = false;
        }

        /// <summary>The ride takes the two skies out of the level it leaves (this region's picture with its sun and planets
        /// stays, and goes with the level), and how far the walls had run in the ball ('flow').</summary>
        public void HandOver(out WormholePanorama remote, out WormholePanorama sky, out float flow)
        {
            remote = Remote;
            sky = Sky;
            flow = flowed;
            handed = true;
        }

        /// <summary>... and gives them to the mouth it comes out of, the other way round.</summary>
        public void TakeOver(SpaceLevel spaceLevel, WormholePanorama remote, WormholePanorama local, OrbitLayout remoteLayout, float flow)
        {
            level = spaceLevel;
            Remote = remote;
            Local = local;
            RemoteLayout = remoteLayout;
            warmed = true;   // (the other end is the region left: nothing of it to read)
            leaving = true;
            Ask(true);
            LateUpdate();   // (there from the first frame)
            flowed = flow;   // (after it: no ride has its say yet, and the walls ran on a frame's worth as in a ball at rest)
        }

        // ---- the ride's say ---------------------------------------------------------------------------------------------

        /// <summary>The camera 'way' metres past the mouth (below 0: outside) in a throat of half-length 'half' (radii), seen from
        /// 'from' (the direction from the hole's middle to the camera); the passage as it looks now ('look'), its sky folded
        /// round 'course'; 'other' turns a direction here into the same one in the other region, as the ride joins the two.</summary>
        public void Ride(float way, float half, Vector3 from, Vector3 course, Quaternion other, in WormholeTimeline.Look look)
        {
            rideOther = other;
            Ridden = true;
            rideWay = way;
            rideHalf = half;
            rideFrom = from;
            rideCourse = course;
            rideLook = look;
        }

        /// <summary>The tube as it is drawn now for a camera at 'eye': the way down it, and the direction across the way
        /// that its bends and folds are laid by (the shader's Meet: the middle line sways off the way along 'aside' and
        /// at a right angle to it). Level in the region the ride began in, and that same direction to the eye after the
        /// swap: 'other' turns the way into the region left, and the frame comes back out of it. Each region's own level
        /// made it before, and a ship that had come in rolled, or on its back, comes out upright in the next region: the
        /// tube ahead lay to the other side from one frame to the next (the user's play test, 2026-12-19, with two stills
        /// at the swap: "the transition doesn't join: this second the wormhole still lies this way, the next it has
        /// suddenly become that").</summary>
        public void TubeFrame(Vector3 eye, out Vector3 way, out Vector3 aside)
        {
            var off = eye - transform.position;
            float dist = off.magnitude;
            var n = Ridden ? rideFrom : dist > 1e-3f ? off / dist : Vector3.back;
            // (the ball's own picture of the tube is round the way to its middle; a ride's round the way flown)
            way = Ridden && rideLook.shown > 0.001f ? rideCourse : -n;
            aside = Ridden && leaving ? Quaternion.Inverse(rideOther) * Level(rideOther * way) : Level(way);
        }

        /// <summary>Across 'way' and level (for a way all but straight up or down: across it and the east).</summary>
        static Vector3 Level(Vector3 way) => Vector3.Cross(Mathf.Abs(way.y) < 0.95f ? Vector3.up : Vector3.right, way).normalized;

        public void RideOver()
        {
            flowed = Mathf.Repeat(flowed + rideLook.run, FlowWrap);   // (in the ball the walls run on from where the ride's were)
            Ridden = false;
            rideLook = default;
        }

        // ---- drawing ------------------------------------------------------------------------------------------------------

        /// <summary>The main camera makes the textures the effect reads (the screen behind it, its depth) while the hole shows.</summary>
        void Ask(bool on)
        {
            if (on == asking) return;
            asking = on;
            OpaqueTexture.Request(this, on);
            if (on)
            {
                var main = Camera.main;
                depthOf = main != null ? main.GetUniversalAdditionalCameraData() : null;
                if (depthOf == null) return;
                depthBefore = depthOf.requiresDepthOption;
                depthOf.requiresDepthOption = CameraOverrideOption.On;
            }
            else if (depthOf != null) { depthOf.requiresDepthOption = depthBefore; depthOf = null; }
        }

        void LateUpdate()
        {
            float size = hole != null && hole.Visible ? hole.Size : 0f;
            bool shown = size > LeastSize;
            if (sphereRenderer.enabled != shown) sphereRenderer.enabled = shown;
            if (!shown)
            {
                Dust(float.MaxValue);
                if (leaving && !Ridden) Forget();   // (the mouth a ride came out of has closed: it may open again elsewhere)
                return;
            }
            transform.rotation = Quaternion.identity;
            transform.localScale = Vector3.one * (MouthMeters * size * Reach * 1.03f);   // (a little over: the mesh's faces cut inside the sphere)
            // the passage in the ball: its walls run, as fast as a ride's do when it begins (the ride's own go on from here)
            if (!Ridden) flowed = Mathf.Repeat(flowed + WormholeTimeline.RestRate * Time.deltaTime, FlowWrap);
        }

        void OnBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (sphereRenderer == null || !sphereRenderer.enabled || hole == null) return;
            if (cam == null) cam = Camera.main;
            if (camera == cam) SetUp();
        }

        static readonly int OutId = Shader.PropertyToID("_Out"), SizeId = Shader.PropertyToID("_Size"), TravelId = Shader.PropertyToID("_Travel"),
                            PassageId = Shader.PropertyToID("_Passage"), ShownId = Shader.PropertyToID("_Shown"),
                            RemoteId = Shader.PropertyToID("_Remote"), LocalId = Shader.PropertyToID("_Local"), LookId = Shader.PropertyToID("_Look"),
                            FoldId = Shader.PropertyToID("_Fold"), ClearId = Shader.PropertyToID("_Clear"), FlowId = Shader.PropertyToID("_Flow"),
                            OtherId = Shader.PropertyToID("_Other"), HereId = Shader.PropertyToID("_Here"), AroundId = Shader.PropertyToID("_Around"),
                            TubeId = Shader.PropertyToID("_Tube"), FrameId = Shader.PropertyToID("_Frame");

        /// <summary>The light's table and the shader's numbers for where the camera is.</summary>
        void SetUp()
        {
            float size = hole.Size, mouth = MouthMeters * size;
            var off = cam.transform.position - transform.position;
            float dist = off.magnitude;
            var n = Ridden ? rideFrom : dist > 1e-3f ? off / dist : Vector3.back;
            float half = Ridden ? rideHalf : WormholeTimeline.ThroatSeen;
            float way = Ridden ? rideWay : -Mathf.Max(0f, dist - MouthAt * size);
            float l = Mathf.Max(0f, half - way / mouth);
            // (far off the picture in the ball barely changes from frame to frame: its edge, the mouth's angle, is set each frame)
            if (Ridden || half != filledHalf || !(Mathf.Abs(l - filledAt) < Settled * (l - half + 0.3f)))
            {
                WormholeOptics.Fill(l, half, light, ends);
                table.SetPixelData(light, 0);
                table.Apply(false);
                filledAt = l;
                filledHalf = half;
            }
            Dust(Ridden ? 0f : dist / Mathf.Max(mouth, 1e-3f));

            material.SetVector(OutId, new Vector4(n.x, n.y, n.z, dist));
            material.SetVector(SizeId, new Vector4(mouth, mouth * Reach, WormholeOptics.MouthAngle(l, half), Bubble));
            material.SetVector(TravelId, new Vector4(rideCourse.x, rideCourse.y, rideCourse.z, Ridden ? rideLook.shown : 0f));
            material.SetVector(PassageId, new Vector4(Trails, Exposure, FurtherLight, Mathf.Clamp01(size * 1.5f)));
            material.SetVector(LookId, new Vector4(Knee, RimLight, StarLight, LimbGlow));
            bool remote = Remote != null && Remote.Ready, local = Local != null && Local.Ready;
            var sky = Sky != null && Sky.Ready ? Sky : leaving && local ? Local : null;
            material.SetVector(ShownId, new Vector4(sky != null ? 1f : 0f, local ? 1f : 0f, Application.isMobilePlatform ? 10f : 24f, Ridden ? 1f : 0f));
            if (remote) material.SetTexture(RemoteId, Remote.Texture);
            bool around = leaving && Around != null && Around.Ready;
            if (around) material.SetTexture(AroundId, Around.Texture);
            // (what is bent round the mouth a ride came out of: this region with its planets, once that is drawn)
            if (local) material.SetTexture(LocalId, around && !Ridden ? Around.Texture : Local.Texture);
            if (sky != null) material.SetTexture(HereId, sky.Texture);
            // The passage. In the ball before a ride: a tube of this region's sky, its walls running. On a ride: the two skies
            // (the sky ahead is the other end's, and this region's at the mouth a ride comes out of), the walls running on
            // from where they were in the ball.
            float run = flowed + (Ridden ? rideLook.run : 0f), pace = Ridden ? rideLook.runRate : WormholeTimeline.RestRate;
            material.SetVector(FoldId, new Vector4(rideLook.near, Ridden ? rideLook.stretch : 1f, run, rideLook.mix));
            material.SetVector(ClearId, new Vector4(rideLook.plain, Ridden ? rideLook.bent : 1f, Ridden ? rideLook.lost : 1f, leaving ? 1f : 0f));
            material.SetVector(FlowId, new Vector4(0f, around ? 1f : 0f, Grain(Remote), Grain(sky)));
            // (the sky ahead as it is: only where the level it is the sky of is the one drawn)
            material.SetVector(TubeId, new Vector4(pace * Shutter, rideLook.seen, Ridden && leaving ? rideLook.ahead : 0f, rideLook.nearRate * Shutter));
            material.SetMatrix(OtherId, Matrix4x4.Rotate(rideOther));
            TubeFrame(cam.transform.position, out _, out var aside);
            material.SetVector(FrameId, aside);
        }

        /// <summary>What a sky's picture shows no finer than in the passage (radians).</summary>
        static float Grain(WormholePanorama sky) =>
            sky != null && sky.Ready ? GrainTexels * 0.5f * Mathf.PI / Mathf.Max(1, sky.Texture.width) : 0f;

        /// <summary>The level's fog sprites (the original's SET_FOG: 500 m wide, facing the view plane, wrapped round the
        /// camera) thin out toward the mouth and are gone by it, the camera 'radii' from its middle: they laid a grey veil over
        /// a ball that is to be dark, cut off in a disc where they met its depth, and there is no dust in the passage.</summary>
        void Dust(float radii)
        {
            float keep = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(DustGone, DustFrom, radii));
            if (keep == dust || level == null || level.Fog == null) return;
            level.Fog.Thin(keep);
            dust = keep;
        }

        /// <summary>The player's ship, behind which the camera flies, is inside it whole, whatever its size.</summary>
        float Bubble
        {
            get
            {
                var ship = level != null ? level.Player : null;
                if (ship == null) return ShipBubble;
                float way = (cam.transform.position - ship.transform.position).magnitude;
                return way < 1500f ? Mathf.Max(ShipBubble, way * 1.6f) : ShipBubble;   // (a cutscene's camera far off: not its ship's)
            }
        }

        /// <summary>A unit sphere (what the effect is drawn on).</summary>
        static Mesh Sphere
        {
            get
            {
                if (sphere != null) return sphere;
                const int Lon = 48, Lat = 24;
                var v = new System.Collections.Generic.List<Vector3>();
                var tri = new System.Collections.Generic.List<int>();
                for (int y = 0; y <= Lat; y++)
                    for (int x = 0; x <= Lon; x++)
                    {
                        float th = Mathf.PI * y / Lat, ph = 2f * Mathf.PI * x / Lon;
                        v.Add(new Vector3(Mathf.Sin(th) * Mathf.Sin(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Cos(ph)));
                    }
                for (int y = 0; y < Lat; y++)
                    for (int x = 0; x < Lon; x++)
                    {
                        int a = y * (Lon + 1) + x, b = a + Lon + 1;
                        tri.Add(a); tri.Add(b); tri.Add(a + 1);   // (clockwise seen from outside: Unity's front faces)
                        tri.Add(a + 1); tri.Add(b); tri.Add(b + 1);
                    }
                sphere = new Mesh { name = "WormholeSphere", hideFlags = HideFlags.DontSave };
                sphere.SetVertices(v);
                sphere.SetTriangles(tri, 0);
                sphere.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);
                return sphere;
            }
        }
    }
}
