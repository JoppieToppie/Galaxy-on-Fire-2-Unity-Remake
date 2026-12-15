// ModAnimatedTextures.cs
// Remake mods (2026-12-01, the user's wish after the Discord suggestion "A weapon has multiple visual effects": animated
// textures "not just for weapons but also ships and anything else"): a texture of the mod that plays. A GIF (GifDecoder,
// each frame's own delay), a video (.webm VP8 everywhere; .mp4 H.264 not on Linux, never with transparency) or a PNG / JPG
// that mod.json "animatedTextures" names a sprite sheet ([columns, rows], fps, frames). ModMaterials.Texture hands out one
// texture the size of a frame and this copies the frame due into it on the graphics card (Graphics.CopyTexture), so every
// material that takes the file animates without knowing it: ship hulls and skins, texture replacements (ModTextures),
// weapon sprites, particle images, the shield look. Frames are made once (compressed like any mod texture when their
// sides are multiples of 4, with mipmaps), each copy a whole frame with its mipmaps. A video streams through Unity's
// VideoPlayer (no sound, looping, on game time: it stops with the pause) into a render texture whose mipmaps are made, then
// copied the same way. Every use of a file shares it, in step (one clock: Time.time). Not animated: a texture read on the
// CPU (readable), a normal map's Android layout (frames are taken as they are), images inside a GLB (no file to name).

using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Video;

namespace GoF2Remake.Modding
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class ModAnimatedTextures
    {
        public static readonly string[] FileExtensions = { ".gif", ".webm", ".mp4" };
        public const int MaxFrames = 256;

        sealed class Anim
        {
            public ModInfo mod;
            public string path;
            public Texture2D target;
            public Texture2D[] frames;
            public float[] ends;    // each frame's end, seconds from the start of the loop
            public int shown = -1;
            public VideoPlayer video;
            public RenderTexture rt;
            public long lastVideoFrame = -1;
        }

        sealed class Decoded { public int width, height; public List<GifDecoder.Frame> frames; public string error; }

        static readonly Dictionary<string, Anim> anims = new Dictionary<string, Anim>();
        static readonly Dictionary<string, Task<Decoded>> decoding = new Dictionary<string, Task<Decoded>>();
        static GameObject host;
        static bool copyWarned;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { anims.Clear(); decoding.Clear(); host = null; copyWarned = false; }

        public static bool IsVideo(string path)
        {
            string ext = Path.GetExtension(path ?? "").ToLowerInvariant();
            return ext == ".webm" || ext == ".mp4";
        }

        static bool IsGif(string path) => string.Equals(Path.GetExtension(path ?? ""), ".gif", System.StringComparison.OrdinalIgnoreCase);

        /// <summary>Whether the mod's file plays: a GIF, a video, or a sprite sheet mod.json names.</summary>
        public static bool IsAnimated(ModInfo mod, string path) =>
            IsGif(path) || IsVideo(path) || mod?.Manifest?.Sheet(path) != null;

        static string Key(ModInfo mod, string path, bool linear) => mod.Id + "|" + ModSource.Normalise(path).ToLowerInvariant() + (linear ? "|l" : "");

        /// <summary>A GIF read and decoded in the background (Get then only uploads it); nothing for the rest.</summary>
        public static Task Preload(ModInfo mod, string path)
        {
            if (!IsGif(path)) return Task.CompletedTask;
            string key = mod.Id + "|" + ModSource.Normalise(path).ToLowerInvariant();
            if (!decoding.TryGetValue(key, out var task))
                decoding[key] = task = Task.Run(() => DecodeGif(mod, path));
            return task;
        }

        static Decoded DecodeGif(ModInfo mod, string path)
        {
            var d = new Decoded();
            try
            {
                var bytes = mod.Source.ReadBytes(path);
                if (bytes == null) { d.error = "file not found"; return d; }
                d.frames = GifDecoder.Decode(bytes, out d.width, out d.height, out d.error, MaxFrames);
            }
            catch (System.Exception e) { d.error = e.Message; }
            return d;
        }

        /// <summary>The texture showing the file's animation (null: unreadable, warned).</summary>
        public static Texture2D Get(ModInfo mod, string path, bool linear, TextureWrapMode? wrap = null)
        {
            string key = Key(mod, path, linear) + (wrap.HasValue ? "|" + wrap : "");
            if (anims.TryGetValue(key, out var a)) return a?.target;
            try { a = IsVideo(path) ? Video(mod, path, linear) : Frames(mod, path, linear); }
            catch (System.Exception e) { Warn(mod, $"{path}: {e.Message}"); a = null; }
            if (a?.target != null && wrap.HasValue) a.target.wrapMode = wrap.Value;
            anims[key] = a;
            return a?.target;
        }

        static Anim Frames(ModInfo mod, string path, bool linear)
        {
            var list = new List<Texture2D>();
            Texture2D target = null;
            try
            {
                var seconds = new List<float>();
                int w, h;
                if (IsGif(path))
                {
                    Preload(mod, path);
                    string key = mod.Id + "|" + ModSource.Normalise(path).ToLowerInvariant();
                    var d = decoding[key].Result;
                    decoding.Remove(key);
                    if (d.frames == null) { Warn(mod, $"{path}: {d.error}"); return null; }
                    w = d.width; h = d.height;
                    foreach (var f in d.frames) { list.Add(MakeFrame(f.pixels, w, h, linear)); seconds.Add(f.delayMs / 1000f); }
                }
                else
                {
                    var sheet = mod.Manifest.Sheet(path);
                    var bytes = mod.Source.ReadBytes(path);
                    if (bytes == null) { Warn(mod, $"{path}: file not found"); return null; }
                    var image = ImageImport.Decode(bytes, path, linear, false, out string error);
                    if (image == null) { Warn(mod, $"{path}: {error}"); return null; }
                    try
                    {
                        w = image.width / sheet.columns;
                        h = image.height / sheet.rows;
                        if (w < 1 || h < 1) { Warn(mod, $"{path}: {image.width} x {image.height} pixels can't hold {sheet.columns} x {sheet.rows} frames"); return null; }
                        if (w * sheet.columns != image.width || h * sheet.rows != image.height)
                            Warn(mod, $"{path}: {image.width} x {image.height} pixels don't split evenly into {sheet.columns} x {sheet.rows} frames (the edges are left out)");
                        var all = image.GetPixels32();
                        int count = Mathf.Min(sheet.Count, MaxFrames);
                        var px = new Color32[w * h];
                        for (int f = 0; f < count; f++)
                        {
                            int x0 = f % sheet.columns * w, y0 = image.height - (f / sheet.columns + 1) * h;   // rows from the top
                            for (int y = 0; y < h; y++) System.Array.Copy(all, (y0 + y) * image.width + x0, px, y * w, w);
                            list.Add(MakeFrame(px, w, h, linear));
                            seconds.Add(1f / sheet.fps);
                        }
                    }
                    finally { Gone(image); }
                }
                var a = new Anim { mod = mod, path = path, frames = list.ToArray(), ends = Ends(seconds) };
                a.frames[0].name = a.frames.Length > 1 ? mod.Id + ":" + path + " (frame 1)" : mod.Id + ":" + path;
                if (a.frames.Length == 1) { a.target = a.frames[0]; a.frames = new Texture2D[0]; return a; }
                if (SystemInfo.copyTextureSupport == UnityEngine.Rendering.CopyTextureSupport.None)
                {
                    if (!copyWarned) { copyWarned = true; Debug.LogWarning("Mods: this graphics card can't copy textures; animated textures show their first frame"); }
                    a.target = a.frames[0];
                    return a;
                }
                var first = a.frames[0];
                target = new Texture2D(w, h, first.format, first.mipmapCount, linear);
                a.target = target;
                target.name = mod.Id + ":" + path;
                Style(a.target);
                a.target.Apply(false, true);
                Graphics.CopyTexture(first, a.target);
                a.shown = 0;
                EnsureHost();
                return a;
            }
            catch
            {
                foreach (var texture in list) Gone(texture);
                if (target != null) Gone(target);
                throw;
            }
        }

        static float[] Ends(List<float> seconds)
        {
            var ends = new float[seconds.Count];
            float t = 0f;
            for (int i = 0; i < ends.Length; i++) ends[i] = t += Mathf.Max(0.001f, seconds[i]);
            return ends;
        }

        /// <summary>The frame shown at 't' seconds of a loop whose frames end at 'ends'.</summary>
        public static int FrameAt(float[] ends, float t)
        {
            if (ends == null || ends.Length < 2) return 0;
            float total = ends[ends.Length - 1];
            t %= total;
            if (t < 0f) t += total;
            int lo = 0, hi = ends.Length - 1;
            while (lo < hi) { int mid = (lo + hi) / 2; if (t < ends[mid]) hi = mid; else lo = mid + 1; }
            return lo;
        }

        static Texture2D MakeFrame(Color32[] px, int w, int h, bool linear)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true, linear);
            try
            {
                t.SetPixels32(px);
                t.Apply(true, false);
                if (w % 4 == 0 && h % 4 == 0) t.Compress(true);
                Style(t);
                t.Apply(false, true);
                return t;
            }
            catch { Gone(t); throw; }
        }

        static void Style(Texture t)
        {
            t.wrapMode = TextureWrapMode.Repeat;
            t.filterMode = FilterMode.Trilinear;
            t.anisoLevel = 8;
        }

        static Anim Video(ModInfo mod, string path, bool linear)
        {
            if (!mod.Source.Exists(path)) { Warn(mod, $"{path}: file not found"); return null; }
            // Black until the video's first frame: then its size (Tick).
            var a = new Anim { mod = mod, path = path, target = new Texture2D(4, 4, TextureFormat.RGBA32, true, linear) { name = mod.Id + ":" + path } };
            Style(a.target);
            a.target.SetPixels32(new Color32[16]);
            a.target.Apply(true, false);
            if (!Application.isPlaying) return a;
            if ((SystemInfo.copyTextureSupport & UnityEngine.Rendering.CopyTextureSupport.RTToTexture) == 0)
            {
                Warn(mod, $"{path}: this graphics card can't copy video frames into a texture");
                return a;
            }
            string file = mod.LocalFile(path);
            if (file == null) { Warn(mod, $"{path}: could not be read"); return a; }
            EnsureHost();
            var go = new GameObject("Video " + path);
            go.transform.SetParent(host.transform, false);
            var vp = go.AddComponent<VideoPlayer>();
            vp.playOnAwake = false;
            vp.source = VideoSource.Url;
            vp.url = file;
            vp.isLooping = true;
            vp.skipOnDrop = true;
            vp.audioOutputMode = VideoAudioOutputMode.None;
            vp.renderMode = VideoRenderMode.APIOnly;
            vp.timeUpdateMode = VideoTimeUpdateMode.GameTime;
            vp.errorReceived += (p, message) => Warn(mod, $"{path}: {message}");
            vp.prepareCompleted += p => p.Play();
            vp.Prepare();
            a.video = vp;
            return a;
        }

        static void EnsureHost()
        {
            if (host != null || !Application.isPlaying) return;
            host = new GameObject("Mod animated textures");
            Object.DontDestroyOnLoad(host);
            host.AddComponent<ModAnimatedTextureDriver>();
        }

        /// <summary>Each animation's frame due at 't' (seconds; Time.time) into its texture (ModAnimatedTextureDriver, every frame).</summary>
        public static void Tick(float t)
        {
            if (anims.Count == 0) return;
            foreach (var a in anims.Values)
            {
                if (a == null || a.target == null) continue;
                if (a.video != null) { TickVideo(a); continue; }
                if (a.frames == null || a.frames.Length < 2) continue;
                int f = FrameAt(a.ends, t);
                if (f == a.shown || a.frames[f] == null) continue;
                Graphics.CopyTexture(a.frames[f], a.target);
                a.shown = f;
            }
        }

        static void TickVideo(Anim a)
        {
            var vp = a.video;
            var src = vp.isPrepared ? vp.texture : null;
            if (src == null || vp.frame == a.lastVideoFrame) return;
            a.lastVideoFrame = vp.frame;
            if (a.rt == null || a.rt.width != src.width || a.rt.height != src.height)
            {
                // The video's size now known: the texture becomes it (the materials keep the same texture).
                if (a.rt != null) { a.rt.Release(); Gone(a.rt); }
                a.target.Reinitialize(src.width, src.height, TextureFormat.RGBA32, true);
                a.target.Apply(false, false);
                a.rt = new RenderTexture(src.width, src.height, 0, a.target.graphicsFormat, a.target.mipmapCount)
                    { name = a.target.name + " (video)", useMipMap = true, autoGenerateMips = false };
                a.rt.Create();
            }
            Graphics.Blit(src, a.rt);
            a.rt.GenerateMips();
            Graphics.CopyTexture(a.rt, a.target);
        }

        /// <summary>Everything made goes (the mods changed: ModMaterials.Release).</summary>
        public static void Release()
        {
            foreach (var a in anims.Values)
            {
                if (a == null) continue;
                if (a.video != null) Gone(a.video.gameObject);
                if (a.rt != null) { a.rt.Release(); Gone(a.rt); }
                foreach (var f in a.frames ?? new Texture2D[0]) if (f != null && f != a.target) Gone(f);
                if (a.target != null) Gone(a.target);
            }
            anims.Clear();
            decoding.Clear();
        }

        static void Gone(Object o) { if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o); }

        static void Warn(ModInfo mod, string message)
        {
            Debug.LogWarning($"Mod {mod?.Id}: {message}");
            if (mod != null && !mod.Warnings.Contains(message)) mod.Warnings.Add(message);
        }
    }
}
