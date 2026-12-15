using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using GoF2Remake.Visuals;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace GoF2Remake.Tests
{
    public class SkyCubemapCacheTests : SandboxTest
    {
        const int Size = 32;
        static Texture2D Strip()
        {
            var strip = new Texture2D(Size * 6, Size, TextureFormat.RGBA32, false);
            for (int face = 0; face < 6; face++)
                for (int y = 0; y < Size; y++)
                    for (int x = 0; x < Size; x++)
                        strip.SetPixel(face * Size + x, y, new Color((face + 1) / 8f, (x + 1f) / Size, (y + 1f) / Size, 1f));
            strip.Apply(false, false);
            return strip;
        }
        static Cubemap Make(Texture2D strip, string name, string file) =>
            (Cubemap)typeof(OriginalSkies).GetMethod("CompressedCube", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { strip, name, file });
        static Cubemap Read(string file, string name) =>
            (Cubemap)typeof(OriginalSkies).GetMethod("ReadCube", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { file, name, Size });
        static void RequireGpu()
        {
            Assume.That(SystemInfo.SupportsTextureFormat(TextureFormat.DXT1) || SystemInfo.SupportsTextureFormat(TextureFormat.ETC2_RGB));
            Assume.That(SystemInfo.copyTextureSupport, Is.Not.EqualTo(CopyTextureSupport.None));
        }
        static List<byte[]> Pixels(Cubemap cube)
        {
            // A compressed cubemap cannot be directly converted by AsyncGPUReadback on every backend.
            // Sample each actual GPU face/mip into a small uncompressed target instead.
            var shader = Shader.Find("Hidden/GoF2/Tests/CubemapReadback");
            Assert.IsNotNull(shader);
            var material = new Material(shader);
            var previous = RenderTexture.active;
            var result = new List<byte[]>();
            try
            {
                material.SetTexture("_Cube", cube);
                for (int mip = 0; mip < cube.mipmapCount; mip++)
                {
                    int size = Mathf.Max(1, cube.width >> mip);
                    var target = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                    var pixels = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
                    try
                    {
                        material.SetFloat("_Mip", mip);
                        for (int face = 0; face < 6; face++)
                        {
                            material.SetFloat("_Face", face);
                            Graphics.Blit(Texture2D.blackTexture, target, material);
                            RenderTexture.active = target;
                            pixels.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                            pixels.Apply(false, false);
                            var data = pixels.GetRawTextureData<byte>();
                            var bytes = new byte[data.Length];
                            data.CopyTo(bytes);
                            result.Add(bytes);
                        }
                    }
                    finally
                    {
                        UnityEngine.Object.DestroyImmediate(pixels);
                        RenderTexture.active = previous;
                        RenderTexture.ReleaseTemporary(target);
                    }
                }
            }
            finally
            {
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(material);
            }
            Assert.IsTrue(result[0].Length > 0 && Array.Exists(result[0], value => value > 0), "the GPU sample contains pixels");
            return result;
        }
        [TestCase(0), TestCase(1), TestCase(2), TestCase(3)]
        public void EveryCachedFaceAndMipSurvivesTextureQualityLimits(int limit)
        {
            RequireGpu();
            int previous = QualitySettings.globalTextureMipmapLimit;
            Texture2D strip = null;
            Cubemap baseline = null, generated = null, cached = null;
            try
            {
                QualitySettings.globalTextureMipmapLimit = 0;
                strip = Strip();
                baseline = Make(strip, "baseline cube", Path.Combine(Sandbox, "baseline.sky"));
                var expected = Pixels(baseline);
                var patterns = new HashSet<string>();
                for (int face = 0; face < 6; face++) patterns.Add(Convert.ToBase64String(expected[face]));
                Assert.AreEqual(6, patterns.Count, "the GPU samples all six distinct face patterns, not a black fallback");
                QualitySettings.globalTextureMipmapLimit = limit;
                string file = Path.Combine(Sandbox, "limited.sky");
                generated = Make(strip, "limited cube", file);
                Assert.IsTrue(File.Exists(file), "the compressed cache was written");
                cached = Read(file, "cached cube");
                Assert.IsNotNull(cached);
                var live = Pixels(generated);
                var stored = Pixels(cached);
                Assert.AreEqual(expected.Count, live.Count);
                Assert.AreEqual(expected.Count, stored.Count);
                for (int layer = 0; layer < expected.Count; layer++)
                {
                    CollectionAssert.AreEqual(expected[layer], live[layer], "generated face/mip " + layer + ", texture limit " + limit);
                    CollectionAssert.AreEqual(live[layer], stored[layer], "cached face/mip " + layer + ", texture limit " + limit);
                }
            }
            finally
            {
                if (strip != null) UnityEngine.Object.DestroyImmediate(strip);
                if (baseline != null) UnityEngine.Object.DestroyImmediate(baseline);
                if (generated != null) UnityEngine.Object.DestroyImmediate(generated);
                if (cached != null) UnityEngine.Object.DestroyImmediate(cached);
                QualitySettings.globalTextureMipmapLimit = previous;
            }
        }
        [Test]
        public void LastFaceAloneNeedsAlphaAndTheWholeCubeReloads()
        {
            RequireGpu();
            Assume.That(SystemInfo.SupportsTextureFormat(TextureFormat.DXT5) || SystemInfo.SupportsTextureFormat(TextureFormat.ETC2_RGBA8));
            var strip = Strip();
            Cubemap made = null, cached = null;
            try
            {
                strip.SetPixel(5 * Size, 0, new Color32(100, 100, 100, 254));
                strip.Apply(false, false);
                string file = Path.Combine(Sandbox, "mixed.sky");
                made = Make(strip, "mixed cube", file);
                Assert.That(made.format, Is.EqualTo(TextureFormat.DXT5).Or.EqualTo(TextureFormat.ETC2_RGBA8));
                cached = Read(file, "mixed cached");
                Assert.IsNotNull(cached);
                Assert.AreEqual(made.format, cached.format);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(strip);
                if (made != null) UnityEngine.Object.DestroyImmediate(made);
                if (cached != null) UnityEngine.Object.DestroyImmediate(cached);
            }
        }

        static void CacheFile(string file, int size, TextureFormat format, int mips, int faceLength)
        {
            using var writer = new BinaryWriter(File.Create(file));
            writer.Write(0x31594B53); // SKY1, the versioned serialized-cache contract
            writer.Write(GoF2Remake.Data.OriginalConverter.FormatVersion);
            writer.Write(size); writer.Write((int)format); writer.Write(mips);
            var face = new byte[faceLength];
            for (int i = 0; i < 6; i++) { writer.Write(face.Length); writer.Write(face); }
        }

        [TestCase(TextureFormat.RGBA32)]
        [TestCase(TextureFormat.RGBAFloat)]
        public void ForeignCacheFormatsAreRejected(TextureFormat format)
        {
            RequireGpu();
            Assume.That(SystemInfo.SupportsTextureFormat(format));
            string file = Path.Combine(Sandbox, "foreign.sky");
            CacheFile(file, Size, format, 1, Size * Size * (format == TextureFormat.RGBAFloat ? 16 : 4));
            int previousLimit = QualitySettings.globalTextureMipmapLimit;
            Cubemap cube = null;
            try
            {
                QualitySettings.globalTextureMipmapLimit = 0;
                cube = Read(file, "foreign cache");
                Assert.IsNull(cube, "the sky writer only caches block-compressed faces; foreign layouts must be rebuilt");
            }
            finally
            {
                QualitySettings.globalTextureMipmapLimit = previousLimit;
                if (cube != null) UnityEngine.Object.DestroyImmediate(cube);
            }
        }

        [TestCase(0)]
        [TestCase(32)]
        public void InvalidCacheMipCountsAreRejectedWithoutNativeTextureErrors(int mips)
        {
            RequireGpu();
            string file = Path.Combine(Sandbox, "invalid-mips.sky");
            CacheFile(file, Size, TextureFormat.DXT1, mips, 8);
            Assert.IsNull(Read(file, "invalid mip cache"));
        }

        [Test]
        public void OversizedHeaderCannotAllocateFromATinyPayload()
        {
            RequireGpu();
            string file = Path.Combine(Sandbox, "oversized-header.sky");
            // This fixture is installed only after preflight validation: never exercise the old large allocation path.
            CacheFile(file, SystemInfo.maxCubemapSize, TextureFormat.DXT1, 1, 8);
            LogAssert.Expect(LogType.Warning, new Regex("^OriginalSkies: "));
            var read = (Cubemap)typeof(OriginalSkies).GetMethod("ReadCube", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { file, "oversized header", -1 });
            try { Assert.IsNull(read, "all face lengths are validated before allocating any GPU cube"); }
            finally { if (read != null) UnityEngine.Object.DestroyImmediate(read); }
        }

        [Test]
        public void TruncatedCacheDoesNotRetainPartialGpuObjects()
        {
            RequireGpu();
            string file = Path.Combine(Sandbox, "truncated.sky"), name = "truncated cube " + Guid.NewGuid().ToString("N");
            var strip = Strip();
            Cubemap cube = null;
            try
            {
                cube = Make(strip, name, file);
                UnityEngine.Object.DestroyImmediate(cube);
                Assume.That(File.Exists(file), "this backend wrote a compressed cache");
                using (var stream = new FileStream(file, FileMode.Open, FileAccess.Write)) stream.SetLength(stream.Length - 16);
                int Before() => Array.FindAll(Resources.FindObjectsOfTypeAll<Cubemap>(), c => c.name == name).Length;
                int before = Before();
                LogAssert.Expect(LogType.Warning, new Regex("^OriginalSkies: "));
                var failed = Read(file, name);
                Assert.IsNull(failed, "an incomplete cache is refused so the sky can be rebuilt");
                Assert.AreEqual(before, Before(), "failed cache reads must release their partial cubemap");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(strip);
                foreach (var leaked in Resources.FindObjectsOfTypeAll<Cubemap>()) if (leaked.name == name) UnityEngine.Object.DestroyImmediate(leaked);
            }
        }
    }
}
