// WormholePanorama.cs
// Remake (the user's request, 2026-12-18; Options > Cosmetics "Wormhole"): a region of space drawn all round into a cube map, for
// the spherical wormhole (WormholeView): this region, seen bent round it, and the skies its passage is made of. They are
// rendered ahead, one face a frame, from the place's own layout: its sky, its sun and planets (a Backdrop of its own); and
// its sky alone once more (WormholeView.Sky) and the other end's sky alone: the passage's walls are the two skies, in the
// ball this region's. (The ball showed the other end at first, its sun, planets, station and jumpgate too. The user,
// 2026-12-18, with a still of the film's ball, stars and clouds bent in it: "it can't be that the station over there is
// plain to see with no bending at all"; and later, of the other end's sky alone in it: "this wormhole, before one goes in,
// takes the current region's background directly, not the other side's". The arrival comes into view at the end of the
// ride, when the screen itself shows in the passage, Wormhole.shader.)
// A sky's picture outlives the level (the ride hands it on: the sky flown into is this region's at the mouth come out of).
// A picture's texture (a cube of 2048 a side with its mips and depth, over 200 MB) outlives the picture: one let go is
// kept SpareSeconds for the next picture to draw into (Release, Take). Making one held the frame for 40-55 ms and
// letting one go for some more (the Editor, 2026-12-19), and a ride's swap did both in its one frame; the wormhole that
// opens after an arrival (the Debug page's, the story's reopening one) made three within fifteen frames.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace GoF2Remake.World
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]   // spare: emptied at the start of play and by every plain scene change
    public sealed class WormholePanorama
    {
        const int Layer = 19;   // (20-31 are taken: HullCollision, the previews, VrRig...)
        const float Far = 40000f;
        const float SpareSeconds = 30f;
        const int SpareMost = 4;   // a mouth's three pictures and its arrival's

        // Textures of pictures no longer shown, and when each was let go (real seconds).
        static readonly List<(RenderTexture texture, float since)> spare = new List<(RenderTexture, float)>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Flush();
            SceneManager.sceneLoaded -= OnScene;
            SceneManager.sceneLoaded += OnScene;
        }

        static void OnScene(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single) Flush();   // (a level's swap is an additive load: the ride's pictures stay)
        }

        /// <summary>The textures kept go once nothing has taken them for SpareSeconds (SpaceLevel calls it every frame).</summary>
        public static void Tick()
        {
            if (spare.Count == 0) return;
            float now = Time.realtimeSinceStartup;
            for (int i = spare.Count - 1; i >= 0; i--)
            {
                if (spare[i].texture != null && now - spare[i].since < SpareSeconds) continue;
                Drop(spare[i].texture);
                spare.RemoveAt(i);
            }
        }

        /// <summary>Every texture kept goes now.</summary>
        public static void Flush()
        {
            foreach (var kept in spare) Drop(kept.texture);
            spare.Clear();
        }

        static void Drop(RenderTexture texture)
        {
            if (texture == null) return;
            texture.Release();
            Object.Destroy(texture);
        }

        static RenderTexture Take(int size, RenderTextureFormat format)
        {
            for (int i = spare.Count - 1; i >= 0; i--)
            {
                var texture = spare[i].texture;
                if (texture == null || !texture.IsCreated() || texture.width != size || texture.format != format) continue;
                spare.RemoveAt(i);
                return texture;
            }
            return null;
        }

        readonly bool other;
        GameObject root;
        Camera camera;
        Material sky;
        int face;

        public RenderTexture Texture { get; private set; }
        /// <summary>All six sides are drawn.</summary>
        public bool Ready => face >= 6 && Texture != null;

        /// <summary>'layout' seen from 'at' (Unity): what lies at infinity. 'other': a sky of its own and no more (another
        /// orbit's, or this one's alone); without it this orbit under the sky shown now, with its sun and planets.</summary>
        public WormholePanorama(OrbitLayout layout, Vector3 at, bool other)
        {
            this.other = other;
            root = new GameObject("Wormhole panorama");
            root.SetActive(false);   // (only awake while a side is drawn: nothing of it is in the level)
            var eye = new GameObject("Eye");
            eye.transform.SetParent(root.transform, false);
            eye.transform.position = at;
            camera = eye.AddComponent<Camera>();
            camera.enabled = false;
            camera.cullingMask = 1 << Layer;
            camera.nearClipPlane = 1f;
            camera.farClipPlane = Far;
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.allowHDR = true;
            camera.allowMSAA = false;
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false;
            data.renderShadows = false;
            data.requiresColorOption = CameraOverrideOption.Off;
            data.requiresDepthOption = CameraOverrideOption.Off;
            sky = other ? OrbitBuilder.MakeSky(layout) : RenderSettings.skybox;
            eye.AddComponent<Skybox>().material = sky;
            if (!other)
            {
                var backdrop = OrbitBuilder.SpawnBackdrop(layout, camera, root.transform);
                if (backdrop != null) backdrop.NoSwell = true;
            }
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
            foreach (var l in root.GetComponentsInChildren<Light>(true)) l.enabled = false;   // (they would light the level as well)
            foreach (var a in root.GetComponentsInChildren<AudioSource>(true)) a.enabled = false;

            int size = Application.isMobilePlatform ? 512 : SystemInfo.graphicsMemorySize >= 6000 ? 2048 : 1024;
            var format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB111110Float) ? RenderTextureFormat.RGB111110Float : RenderTextureFormat.ARGBHalf;
            Texture = Take(size, format);   // (one let go a moment ago: nothing shows it before all six sides are drawn anew)
            if (Texture != null) return;
            Texture = new RenderTexture(size, size, 24, format)
            {
                name = "Wormhole panorama", dimension = TextureDimension.Cube, useMipMap = true, autoGenerateMips = false,
                filterMode = FilterMode.Trilinear, anisoLevel = 16, hideFlags = HideFlags.DontSave,
            };
            Texture.Create();
        }

        /// <summary>One more side; the last one makes the mips and takes what was drawn away. Nothing once it is ready.</summary>
        public void Step()
        {
            if (face >= 6 || root == null || camera == null) return;
            bool fog = RenderSettings.fog;
            float blend = Shader.GetGlobalFloat("_SkyBlend"), warp = Shader.GetGlobalFloat("_WarpLevel");
            RenderSettings.fog = false;
            Shader.SetGlobalFloat("_SkyBlend", 0f);
            Shader.SetGlobalFloat("_WarpLevel", 0f);
            root.SetActive(true);
            try { camera.RenderToCubemap(Texture, 1 << face); }
            finally
            {
                root.SetActive(false);
                RenderSettings.fog = fog;
                Shader.SetGlobalFloat("_SkyBlend", blend);
                Shader.SetGlobalFloat("_WarpLevel", warp);
            }
            if (++face < 6) return;
            Texture.GenerateMips();
            Strike();
        }

        /// <summary>All of it at once (the ship is going in already).</summary>
        public void Complete() { while (face < 6 && root != null) Step(); }

        void Strike()
        {
            if (root != null) Object.Destroy(root);
            root = null;
            camera = null;
            if (other && sky != null) Object.Destroy(sky);
            sky = null;
        }

        /// <summary>The picture is over. Its texture is kept a while for the next one (Take).</summary>
        public void Release()
        {
            Strike();
            if (Texture == null) return;
            if (Application.isPlaying && Texture.IsCreated() && spare.Count < SpareMost) spare.Add((Texture, Time.realtimeSinceStartup));
            else Drop(Texture);
            Texture = null;
        }
    }
}
