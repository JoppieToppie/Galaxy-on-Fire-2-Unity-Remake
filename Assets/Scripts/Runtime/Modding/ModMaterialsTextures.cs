// ModMaterialsTextures.cs
// ModMaterials: mod textures: loading, background decoding, the disk cache and uploads (part of the partial ModMaterials; its fields are in ModMaterials.cs).

using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GoF2Remake.Data;
using UnityEngine;
using UnityEngine.Rendering;

namespace GoF2Remake.Modding
{
    public static partial class ModMaterials
    {
        static string WrapKey(ModInfo mod, string path, bool linear, bool readable, bool normal, TextureWrapMode? wrap) =>
            Key(mod, path, linear, readable, normal) + (wrap.HasValue ? "|" + wrap : "");

        /// <summary>Whether a texture of the mod is loaded (Texture returns it without reading the file; also true for a file
        /// that failed, which Texture answers with null).</summary>
        public static bool Has(ModInfo mod, string path, bool linear, bool readable = false, bool normal = false, TextureWrapMode? wrap = null)
        {
            Check();
            return mod == null || string.IsNullOrEmpty(path) || textures.ContainsKey(WrapKey(mod, path, linear, readable, normal, wrap));
        }
        /// <summary>A PNG / JPG of the mod (null = none or unreadable); linear for data (normal, metallic, masks); normal for a
        /// normal map (its Android layout).</summary>
        public static Texture2D Texture(ModInfo mod, string path, bool linear, bool readable = false, bool normal = false, TextureWrapMode? wrap = null)
        {
            Check();
            if (mod == null || string.IsNullOrEmpty(path)) return null;
            string key = WrapKey(mod, path, linear, readable, normal, wrap);
            if (textures.TryGetValue(key, out var t)) return t;
            if (!readable && ModAnimatedTextures.IsAnimated(mod, path))
            {
                // A GIF, a video or a sprite sheet: one frame's texture that plays (ModAnimatedTextures).
                t = ModAnimatedTextures.Get(mod, path, linear, wrap);
                textures[key] = t;
                return t;
            }
            byte[] bytes;
            try { bytes = mod.Source.ReadBytes(path); }
            catch (System.Exception e) when (ModFileException.IsFileError(e)) { Warn(mod, e.Message); textures[key] = null; return null; }
            if (bytes == null) { Warn(mod, $"{path}: file not found"); textures[key] = null; return null; }
            // PNG / JPG by Unity's decoder, TGA / BMP / DDS / the game's .aei by ImageImport.
            t = ImageImport.Decode(bytes, path, linear, true, out string decodeError);
            if (t == null) { Warn(mod, $"{path}: {decodeError}"); textures[key] = null; return null; }
            t.name = mod.Id + ":" + path;
            t.wrapMode = wrap ?? TextureWrapMode.Repeat;
            if (normal && NormalsInAlpha) t = NormalToAlpha(t);
            t.anisoLevel = 8;
            t.filterMode = FilterMode.Trilinear;
            if (!readable)
            {
                if (t.width % 4 == 0 && t.height % 4 == 0) t.Compress(true);
                t.Apply(false, true);
            }
            made.Add(t);
            textures[key] = t;
            return t;
        }
        /// <summary>Decodes at once at most: each decoded texture is uncompressed (a 1024 px one 4-5.6 MB) until it is
        /// compressed, and a mod of many models asks for hundreds at the same time.</summary>
        static SemaphoreSlim DecodeSlots => decodeSlots ??= new SemaphoreSlim(Application.isMobilePlatform ? 2 : Mathf.Clamp(SystemInfo.processorCount / 2, 4, 12));
        /// <summary>Cached textures read at once (their compressed data held until uploaded).</summary>
        static SemaphoreSlim CacheSlots => cacheSlots ??= new SemaphoreSlim(Application.isMobilePlatform ? 4 : 16);
        /// <summary>Decodes a texture in the background into the cache Texture reads (nothing when it is there already, or
        /// when the background way fails: Texture then loads it the plain way).</summary>
        public static Task PreloadTexture(ModInfo mod, string path, bool linear, bool readable = false, bool normal = false, TextureWrapMode? wrap = null)
        {
            Check();
            if (mod == null || string.IsNullOrEmpty(path)) return Task.CompletedTask;
            if (!readable && ModAnimatedTextures.IsAnimated(mod, path)) return ModAnimatedTextures.Preload(mod, path);
            string key = WrapKey(mod, path, linear, readable, normal, wrap);
            var remap = normal && NormalsInAlpha ? Remap.NormalToAlpha : Remap.None;
            return Once(key, () => Decode(key, mod.Id + ":" + path, mod.Id, path, null, () => mod.LocalFile(path), linear, readable, remap, wrap: wrap));
        }
        /// <summary>A role's key part: "MetallicRoughness" alone for the factors (1, 1), so textures cached before the factors
        /// counted stay valid for them; else the factors too.</summary>
        internal static string RoleKey(ModGlbImages.Role role, float metal, float rough) =>
            role != ModGlbImages.Role.MetallicRoughness || (metal == 1f && rough == 1f) ? role.ToString()
            : role + "@" + metal.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                   + "," + rough.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        internal static string DecodeName(string hash) => hash + "_" + System.Guid.NewGuid().ToString("N");
        static string ImageKey(ModInfo mod, string hash, ModGlbImages.Role role, float metal, float rough) =>
            mod.Id + "|#image:" + hash + "|" + RoleKey(role, metal, rough) + (role == ModGlbImages.Role.Normal && NormalsInAlpha ? "|n" : "");
        /// <summary>A GLB's embedded image (ModGltf, ModGlbImages) as a texture for one role, made in the background once per
        /// mod and image content: base colour / emission sRGB, normal and metallic-roughness maps linear and converted (a
        /// metallic-roughness map once per pair of its materials' metallic / roughness factors).</summary>
        public static Task PreloadImage(ModInfo mod, string hash, string ext, byte[] bytes, ModGlbImages.Role role,
            float metal = 1f, float rough = 1f)
        {
            Check();
            string key = ImageKey(mod, hash, role, metal, rough);
            string roleKey = RoleKey(role, metal, rough);
            bool linear = role != ModGlbImages.Role.Color;
            var remap = role == ModGlbImages.Role.MetallicRoughness ? Remap.MetallicRoughness
                      : role == ModGlbImages.Role.Normal && NormalsInAlpha ? Remap.NormalToAlpha : Remap.None;
            return Once(key, () => Decode(key, $"{mod.Id}:{hash.Substring(0, 8)} {roleKey}", mod.Id, null, hash + "|" + roleKey,
                () => mod.LocalImage(DecodeName(hash), ext, bytes), linear, false, remap, metal, rough));
        }
        /// <summary>A texture PreloadImage made (null: none, or it couldn't be read).</summary>
        public static Texture2D Image(ModInfo mod, string hash, ModGlbImages.Role role, float metal = 1f, float rough = 1f)
        {
            Check();
            return textures.TryGetValue(ImageKey(mod, hash, role, metal, rough), out var t) ? t : null;
        }
        /// <summary>One load per key: a key already made or being made isn't made again (many models share images).</summary>
        static Task Once(string key, System.Func<Task> make)
        {
            if (textures.ContainsKey(key)) return Task.CompletedTask;
            if (pending.TryGetValue(key, out var running)) return running;
            Task task = null;
            task = Run();
            if (!task.IsCompleted) pending[key] = task;
            return task;

            async Task Run()
            {
                try { await make(); }
                finally { if (pending.TryGetValue(key, out var current) && current == task) pending.Remove(key); }
            }
        }
        /// <summary>Stores a made texture, unless the mods changed meanwhile (then it goes).</summary>
        static void Store(string key, Texture2D t, int rev, TextureWrapMode? wrap)
        {
            if (rev != revision || textures.ContainsKey(key)) { Object.Destroy(t); return; }
            t.wrapMode = wrap ?? TextureWrapMode.Repeat;
            t.anisoLevel = 8;
            t.filterMode = FilterMode.Trilinear;
            made.Add(t);
            textures[key] = t;
        }
        /// <summary>Reads a texture back from the disk cache or decodes, converts and compresses it. The cache file is named
        /// by the mod file's path, size and date ('path'), or by the content ('content', a GLB's image). A cached texture
        /// needs no decode slot (its data is compressed already): many are read at once (CacheSlots), only the decodes wait
        /// for DecodeSlots.</summary>
        static async Task Decode(string key, string name, string modId, string path, string content, System.Func<string> localFile,
            bool linear, bool readable, Remap remap, float metal = 1f, float rough = 1f, TextureWrapMode? wrap = null)
        {
            int rev = revision;
            // Desktop GPUs read DXT, phones ETC2: the worker threads compress it with its own mipmaps (ModTextureEncoder);
            // Texture2D.Compress on the main thread only for a GPU that reads neither.
            bool dxt = !readable && SystemInfo.SupportsTextureFormat(TextureFormat.DXT1) && SystemInfo.SupportsTextureFormat(TextureFormat.DXT5);
            bool etc = !readable && !dxt && SystemInfo.SupportsTextureFormat(TextureFormat.ETC2_RGB) && SystemInfo.SupportsTextureFormat(TextureFormat.ETC2_RGBA8);
            bool encode = dxt || etc;
            var target = etc ? ModTextureEncoder.Target.Etc2 : ModTextureEncoder.Target.Dxt;
            string kind = (dxt ? "dxt" : etc ? "etc2" : "gpu") + (remap == Remap.NormalToAlpha ? "-nrm" : remap == Remap.MetallicRoughness ? "-mr2" : "");
            string cacheRoot = ModTextureCache.Root;   // persistentDataPath: main thread only
            string file = null, cacheFile = null;
            if (!readable)
            {
                // Made before (ModTextureCache): read back off the main thread.
                ModTextureCache.Entry cached = null;
                var cacheSlots = CacheSlots;
                await cacheSlots.WaitAsync();
                try
                {
                    file = await Task.Run(() =>
                    {
                        string f = null;
                        if (content != null) cacheFile = ModTextureCache.FileForContent(cacheRoot, modId, content, linear, kind);
                        else if ((f = localFile()) != null) cacheFile = ModTextureCache.FileFor(cacheRoot, modId, path, f, linear, kind);
                        if (cacheFile != null) cached = ModTextureCache.Read(cacheFile);
                        return f;
                    });
                    if (rev != revision || textures.ContainsKey(key)) return;
                    if (cached != null)
                    {
                        await UploadTurn();
                        if (rev != revision || textures.ContainsKey(key)) return;
                        long upload = System.Diagnostics.Stopwatch.GetTimestamp();
                        var entry = cached;
                        cached = null;   // Make takes ownership, including on failure.
                        var fromCache = ModTextureCache.Make(entry, name);
                        Uploaded(upload);
                        if (fromCache != null) { Store(key, fromCache, rev, wrap); return; }
                    }
                }
                finally { cached?.Dispose(); cacheSlots.Release(); }
            }
            var slots = DecodeSlots;
            await slots.WaitAsync();
            try
            {
                if (file == null) file = await Task.Run(localFile);   // a GLB image's file: only now that it is decoded
                if (rev != revision || textures.ContainsKey(key) || file == null) return;
                Texture2D t;
                // A TGA / BMP / DDS / .aei (ImageImport): decoded on a worker thread, made into a texture here; PNG / JPG by
                // Unity's decoder below. A file that can't be read is left to Texture, which warns with the reason.
                var other = await Task.Run(() =>
                {
                    var head = new byte[4];
                    using (var f = System.IO.File.OpenRead(file)) f.Read(head, 0, head.Length);
                    if (ImageImport.IsNative(head)) return null;
                    bool ok = ImageImport.DecodePixels(System.IO.File.ReadAllBytes(file), path ?? file, out int w, out int h, out var px, out _);
                    return ok ? new System.Tuple<int, int, Color32[]>(w, h, px) : new System.Tuple<int, int, Color32[]>(0, 0, null);
                });
                if (rev != revision || textures.ContainsKey(key)) return;
                if (other != null)
                {
                    if (other.Item3 == null) return;
                    t = ImageImport.MakeTexture(other.Item1, other.Item2, other.Item3, linear, !encode);
                }
                else
                {
                    var p = UnityEngine.Networking.DownloadedTextureParams.Default;
                    p.mipmapChain = !encode;
                    p.linearColorSpace = linear;
                    p.readable = true;   // the pixels for the encoder / Compress; Apply(.., true) drops them afterwards
                    using var req = UnityEngine.Networking.UnityWebRequestTexture.GetTexture(new System.Uri(file).AbsoluteUri, p);
                    var op = req.SendWebRequest();
                    while (!op.isDone) await Awaitable.NextFrameAsync();
                    if (req.result != UnityEngine.Networking.UnityWebRequest.Result.Success || rev != revision || textures.ContainsKey(key)) return;
                    t = UnityEngine.Networking.DownloadHandlerTexture.GetContent(req);
                    if (t == null) return;
                }
                t.name = name;
                // The encoder converts it for its role on the worker threads too; the main thread only when it can't take it.
                var work = encode ? ModTextureEncoder.Start(t, linear, (ModTextureEncoder.Remap)remap, metal, rough, target) : null;
                if (work == null && remap != Remap.None)
                {
                    t = Convert(t, remap, metal, rough);
                    if (encode) work = ModTextureEncoder.Start(t, linear, target: target);
                }
                if (encode && work == null && loggedFormats.Add(t.format + (t.width % 4 == 0 && t.height % 4 == 0 ? "" : " (size)")))
                    Debug.Log($"Mods: {name}: {t.format} {t.width}x{t.height} is compressed on the main thread (the background encoder takes RGBA32 / ARGB32 / RGB24, sizes in multiples of 4)");
                if (work != null)
                {
                    // Burst jobs compress it with its mipmaps (ModTextureEncoder); the decoded copy goes now.
                    Object.Destroy(t);
                    while (!work.Done) await Awaitable.NextFrameAsync();
                    if (rev != revision || textures.ContainsKey(key)) { work.Dispose(); return; }
                    await UploadTurn();
                    if (rev != revision || textures.ContainsKey(key)) { work.Dispose(); return; }
                    long upload = System.Diagnostics.Stopwatch.GetTimestamp();
                    var c = work.Upload(name);
                    Uploaded(upload);
                    // The cache file written straight from the encoder's buffer, which goes once it is written.
                    if (cacheFile != null) _ = WriteCache(cacheFile, c, linear, work);
                    else work.Dispose();
                    Store(key, c, rev, wrap);
                    return;
                }
                if (!readable)
                {
                    // One compression per frame: several finishing together would make one long frame. Phones take the
                    // fast mode (ETC2 in high quality took several times as long, the first start's loading screen).
                    while (compressFrame == Time.frameCount) await Awaitable.NextFrameAsync();
                    compressFrame = Time.frameCount;
                    if (rev != revision || textures.ContainsKey(key)) { Object.Destroy(t); return; }
                    if (t.width % 4 == 0 && t.height % 4 == 0) t.Compress(!Application.isMobilePlatform);
                    if (cacheFile != null) WriteCache(cacheFile, t, linear, t.GetRawTextureData());
                    t.Apply(false, true);
                }
                Store(key, t, rev, wrap);
            }
            finally
            {
                slots.Release();
                // A GLB image's file was only the way into the decoder (ModInfo.LocalImage).
                if (content != null && file != null) _ = Task.Run(() => { try { System.IO.File.Delete(file); } catch (System.Exception) { } });
            }
        }
        /// <summary>Waits for a frame whose texture uploads so far stay under UploadBudgetMs: many finishing at once (cached
        /// textures read many at a time) would make one long frame.</summary>
        static async Task UploadTurn()
        {
            while (Time.frameCount == uploadFrame && uploadTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency >= UploadBudgetMs)
                await Awaitable.NextFrameAsync();
            if (Time.frameCount != uploadFrame) { uploadFrame = Time.frameCount; uploadTicks = 0; }
        }
        /// <summary>An upload since 'start' (Stopwatch.GetTimestamp) counted against this frame's budget.</summary>
        static void Uploaded(long start) => uploadTicks += System.Diagnostics.Stopwatch.GetTimestamp() - start;
        /// <summary>Writes the encoder's output on a worker thread, then frees it (back on the main thread).</summary>
        static async Task WriteCache(string cacheFile, Texture2D t, bool linear, ModTextureEncoder.Work work)
        {
            int w = t.width, h = t.height, mips = t.mipmapCount;
            var format = t.format;
            var data = work.Data;
            try { await Task.Run(() => ModTextureCache.Write(cacheFile, w, h, format, mips, linear, data.AsReadOnlySpan())); }
            finally { work.Dispose(); }
        }
        static void WriteCache(string cacheFile, Texture2D t, bool linear, byte[] raw)
        {
            int w = t.width, h = t.height, mips = t.mipmapCount;
            var format = t.format;
            _ = Task.Run(() => ModTextureCache.Write(cacheFile, w, h, format, mips, linear, raw));
        }
    }
}
