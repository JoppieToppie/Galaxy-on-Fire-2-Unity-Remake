// ModInfo.cs
// One installed mod: its manifest, files, what went wrong reading it, its content hash (multiplayer compares it) and the
// preview image for the mod browser.

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace GoF2Remake.Modding
{
    public class ModInfo
    {
        public ModManifest Manifest { get; }
        public ModSource Source { get; }
        /// <summary>The mod can't be used (a broken mod.json, a duplicate id, a broken content file); shown in the browser.</summary>
        public readonly List<string> Errors = new List<string>();
        /// <summary>Usable, but something was skipped (an unknown field, a missing translation).</summary>
        public readonly List<string> Warnings = new List<string>();

        public string Id => Manifest?.id ?? System.IO.Path.GetFileNameWithoutExtension(Source?.Location ?? "?");
        public string Name => Manifest?.Name ?? Id;
        public string Version => Manifest?.version ?? "?";
        public bool Broken => Manifest == null || Errors.Count > 0;
        /// <summary>ModManager.BaseContent: the game's own, no mod to the player.</summary>
        public bool IsBase => Source is BaseContentSource;

        public ModInfo(ModManifest manifest, ModSource source)
        {
            Manifest = manifest; Source = source;
            if (manifest != null) Warnings.AddRange(manifest.warnings);
        }

        byte[] HashBytes(string file)
        {
            try
            {
                var bytes = Source.ReadBytes(file);
                if (bytes != null) return bytes;
                throw new System.IO.IOException($"Missing mod file: {file}");
            }
            catch (Exception e) when (ModFileException.IsFileError(e))
            {
                if (!Warnings.Contains(e.Message)) Warnings.Add(e.Message);
                return Guid.NewGuid().ToByteArray();
            }
        }

        string hash;

        /// <summary>SHA-256 of every file (path and contents, sorted), first 12 hex digits: two games with the same hash have
        /// the same mod, whatever its version says.</summary>
        public string Hash
        {
            get
            {
                if (hash != null || Source == null) return hash ?? "";
                using var sha = SHA256.Create();
                foreach (var f in Source.Files)
                {
                    var p = Encoding.UTF8.GetBytes(f.ToLowerInvariant() + "\n");
                    sha.TransformBlock(p, 0, p.Length, null, 0);
                    byte[] b = HashBytes(f);
                    sha.TransformBlock(b, 0, b.Length, null, 0);
                }
                sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                var sb = new StringBuilder();
                for (int i = 0; i < 6; i++) sb.Append(sha.Hash[i].ToString("x2"));
                return hash = sb.ToString();
            }
        }

        string netHash;

        /// <summary>What multiplayer compares (NetMods): like Hash, but without the files mod.json's "multiplayerIgnore" lists
        /// (models, textures, icons: a phone build with lighter ones plays with the PC build) and with mod.json itself as
        /// its id, version, dependencies and that list (not its name or description: the phone build's says "(phone)").</summary>
        public string NetHash
        {
            get
            {
                if (netHash != null || Source == null || Manifest == null) return netHash ?? "";
                using var sha = SHA256.Create();
                void Add(string s) { var b = Encoding.UTF8.GetBytes(s); sha.TransformBlock(b, 0, b.Length, null, 0); }
                Add($"{Manifest.id}\n{Manifest.version}\n{Manifest.multipleSecondaryMounts}\n{string.Join(",", Manifest.dependencies)}\n");
                if (Manifest.fighterNpcShields) Add("fighterNpcShields:true\n");
                if (Manifest.disableStationFacilities) Add("disableStationFacilities:true\n");
                if (Manifest.disableWorldOperations) Add("disableWorldOperations:true\n");
                if (Manifest.disableBuiltinWorldOperations) Add("disableBuiltinWorldOperations:true\n");
                if (Manifest.squadFriendlyFire) Add("squadFriendlyFire:true\n");
                if (!string.IsNullOrEmpty(Manifest.kaamoInstancePolicy)) Add("kaamoInstancePolicy:" + Manifest.kaamoInstancePolicy + "\n");
                if (Manifest.shieldRechargeDelayMs >= 0) Add($"shieldRechargeDelayMs:{Manifest.shieldRechargeDelayMs}\n");
                if (Manifest.scannerGeneratorDetectionPercent >= 0) Add($"scannerGeneratorDetectionPercent:{Manifest.scannerGeneratorDetectionPercent}\n");
                if (Manifest.npcScannerDetection) Add("npcScannerDetection:true\n");
                var npcClasses = new List<string>(Manifest.npcScannerRangeUnits.Keys);
                npcClasses.Sort(StringComparer.Ordinal);
                foreach (var id in npcClasses) Add($"npcScannerRangeUnits:{id}:{Manifest.npcScannerRangeUnits[id]}\n");
                var detectionClasses = new List<string>(Manifest.scannerClassDetectionPercent.Keys);
                detectionClasses.Sort(StringComparer.Ordinal);
                foreach (var id in detectionClasses) Add($"scannerClassDetectionPercent:{id}:{Manifest.scannerClassDetectionPercent[id]}\n");
                foreach (var d in Manifest.dependencyVersions) Add($"{d.Key}>={d.Value}\n");
                var ignore = new List<string>(Manifest.multiplayerIgnore ?? new List<string>());
                ignore.Sort(StringComparer.Ordinal);
                Add(string.Join(",", ignore) + "\n");
                foreach (var f in Source.Files)
                {
                    if (string.Equals(f, ModManifest.FileName, StringComparison.OrdinalIgnoreCase) || Manifest.MultiplayerIgnores(f)) continue;
                    Add(f.ToLowerInvariant() + "\n");
                    byte[] b = HashBytes(f);
                    sha.TransformBlock(b, 0, b.Length, null, 0);
                }
                sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                var sb = new StringBuilder();
                for (int i = 0; i < 6; i++) sb.Append(sha.Hash[i].ToString("x2"));
                return netHash = sb.ToString();
            }
        }

        /// <summary>"id@version#hash", what the save files record (every file).</summary>
        public string Signature => $"{Id}@{Version}#{Hash}";

        /// <summary>"id@version#nethash", what a multiplayer session lists (NetMods).</summary>
        public string NetSignature => $"{Id}@{Version}#{NetHash}";

        Texture2D preview;
        bool previewTried;

        /// <summary>The manifest's preview image (null = none or unreadable); loaded on first use.</summary>
        public Texture2D Preview
        {
            get
            {
                if (previewTried) return preview;
                previewTried = true;
                byte[] bytes = null;
                try { bytes = Manifest != null && Source != null ? Source.ReadBytes(Manifest.preview) : null; }
                catch (Exception e) when (ModFileException.IsFileError(e)) { Warnings.Add(e.Message); }
                if (bytes == null) return null;
                var t = ImageImport.Decode(bytes, Manifest.preview, false, true, out string error);   // PNG, JPG, TGA, BMP, DDS, .aei
                if (t != null) { t.name = Id + " preview"; t.wrapMode = TextureWrapMode.Clamp; t.Apply(true, true); preview = t; }
                else Warnings.Add($"{Manifest.preview}: {error}");
                return preview;
            }
        }

        /// <summary>A file of the mod on disk, for loaders that read from a path (UnityWebRequest: audio, background image
        /// decoding): the folder mod's own, a zip mod's copied into the cache once (temporaryCachePath/ModFiles/&lt;id&gt;_&lt;zip
        /// date&gt;/...). Thread-safe (the zip reads are locked); null when it can't be had.</summary>
        public string LocalFile(string file)
        {
            try
            {
                if (string.IsNullOrEmpty(file) || System.IO.Path.IsPathRooted(file) || file.StartsWith("\\", StringComparison.Ordinal)) return null;
                file = Source.Resolve(file) ?? (Source is FolderSource ? ModSource.Normalise(file) : null);
                if (file == null || file.Contains(':') || Array.IndexOf(file.Split('/'), "..") >= 0) return null;
                string root = Source.Location;
                if (!(Source is FolderSource))
                {
                    long stamp = System.IO.File.GetLastWriteTimeUtc(Source.Location).Ticks ^ new System.IO.FileInfo(Source.Location).Length;
                    root = System.IO.Path.Combine(cacheRoot, "ModFiles", Id + "_" + stamp.ToString("x"));
                }
                root = System.IO.Path.GetFullPath(root).TrimEnd(System.IO.Path.DirectorySeparatorChar) + System.IO.Path.DirectorySeparatorChar;
                string path = System.IO.Path.GetFullPath(System.IO.Path.Combine(root, file));
                if (!path.StartsWith(root, StringComparison.Ordinal)) return null;
                if (Source is FolderSource) return System.IO.File.Exists(path) ? path : null;
                if (!System.IO.File.Exists(path))
                {
                    var bytes = Source.ReadBytes(file);
                    if (bytes == null) return null;
                    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
                    string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    try
                    {
                        System.IO.File.WriteAllBytes(temp, bytes);
                        try { System.IO.File.Move(temp, path); }
                        catch (System.IO.IOException) when (System.IO.File.Exists(path)) { }
                    }
                    finally { if (System.IO.File.Exists(temp)) System.IO.File.Delete(temp); }
                }
                return path;
            }
            catch (Exception e) { Debug.LogWarning($"Mods: {Id}: {file}: {e.Message}"); return null; }
        }

        /// <summary>A GLB's embedded image written out for the texture decoder (ModMaterials.PreloadImage, which deletes it
        /// afterwards): temporaryCachePath/ModFiles/&lt;id&gt;_images/&lt;name&gt;.&lt;ext&gt;. Any thread; null when it can't be written.</summary>
        public string LocalImage(string name, string ext, byte[] bytes)
        {
            try
            {
                if (bytes == null) return null;
                string path = System.IO.Path.Combine(cacheRoot, "ModFiles", Id + "_images", name + "." + ext);
                if (System.IO.File.Exists(path) && new System.IO.FileInfo(path).Length == bytes.Length) return path;
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
                string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                System.IO.File.WriteAllBytes(tmp, bytes);
                if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
                System.IO.File.Move(tmp, path);
                return path;
            }
            catch (Exception e) { Debug.LogWarning($"Mods: {Id}: image {name}: {e.Message}"); return null; }
        }

        // Application.temporaryCachePath may only be read on the main thread: taken when the mod is made.
        readonly string cacheRoot = Application.temporaryCachePath;

        internal bool Released { get; private set; }

        public void Release()
        {
            Released = true;
            if (preview != null) UnityEngine.Object.Destroy(preview);
            preview = null;
            Source?.Dispose();
        }
    }
}
