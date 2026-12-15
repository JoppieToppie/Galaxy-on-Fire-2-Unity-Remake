// AnimatedTexturesTests.cs
// Feature: Modding/README.md "Animated textures" (docs/notes/mods-models.md "Animated textures"): a mod's GIF, video or
// sprite sheet (mod.json "animatedTextures") plays wherever the file is used (ModAnimatedTextures through
// ModMaterials.Texture: one frame's texture). The GIF decoder against a GIF Pillow wrote (two frames, 50 and 120 ms, a
// transparent top row, the second frame a 4 x 4 blue square drawn over the first at (4, 8)).

using System.IO;
using GoF2Remake.Modding;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class AnimatedTexturesTests : SavesModsTest
    {
        const string Gif = "R0lGODlhEAAQAIEAAP8AAAAAAAD/AAAA/yH/C05FVFNDQVBFMi4wAwEAAAAh+QQFBQABACwAAAAAEAAQAAAIJAADCBxIsGAAAAgTKlzIsKHDhxAjAhAgsaLFixgzatzIsWPDgAAh+QQFDAABACwEAAgABAAEAIH/AAAAAAAA/wAAAP8ICQAHCBxIsOCAgAA7";

        static Color32 At(GifDecoder.Frame f, int x, int y) => f.pixels[(16 - 1 - y) * 16 + x];   // (x, y) from the top left

        [Test]
        public void AGifsFramesWithTheirDelaysTransparencyAndPartialFrames()
        {
            var frames = GifDecoder.Decode(System.Convert.FromBase64String(Gif), out int w, out int h, out string error);
            Assert.IsNotNull(frames, error);
            Assert.AreEqual((16, 16), (w, h));
            Assert.AreEqual(2, frames.Count);
            Assert.AreEqual(50, frames[0].delayMs);
            Assert.AreEqual(120, frames[1].delayMs);
            Assert.AreEqual(new Color32(255, 0, 0, 255), At(frames[0], 5, 9));
            Assert.AreEqual(new Color32(0, 255, 0, 255), At(frames[0], 3, 5));
            Assert.AreEqual(0, At(frames[0], 2, 0).a, "the transparent row");
            Assert.AreEqual(new Color32(0, 0, 255, 255), At(frames[1], 5, 9), "the second frame's square");
            Assert.AreEqual(new Color32(0, 255, 0, 255), At(frames[1], 3, 5), "drawn over the first, which stays");
            Assert.AreEqual(0, At(frames[1], 2, 0).a);
            Assert.IsNull(GifDecoder.Decode(new byte[] { 1, 2, 3 }, out _, out _, out error));
            Assert.AreEqual("not a GIF", error);
        }

        [Test]
        public void InterlacedRowsCoverThePictureOnce()
        {
            for (int h = 1; h < 40; h++)
            {
                var seen = new bool[h];
                for (int i = 0; i < h; i++)
                {
                    int r = GifDecoder.InterlacedRow(i, h);
                    Assert.IsFalse(seen[r], $"row {r} of {h} twice");
                    seen[r] = true;
                }
            }
            Assert.AreEqual(8, GifDecoder.InterlacedRow(1, 16), "the first pass: every 8th row");
            Assert.AreEqual(4, GifDecoder.InterlacedRow(2, 16), "the second from row 4");
        }

        [Test]
        public void FramesFollowTheirEndsAndLoop()
        {
            var ends = new[] { 0.05f, 0.17f };
            Assert.AreEqual(0, ModAnimatedTextures.FrameAt(ends, 0f));
            Assert.AreEqual(1, ModAnimatedTextures.FrameAt(ends, 0.06f));
            Assert.AreEqual(0, ModAnimatedTextures.FrameAt(ends, 0.18f), "the loop again");
            Assert.AreEqual(1, ModAnimatedTextures.FrameAt(ends, 0.17f * 10f + 0.1f));
        }

        [Test]
        public void AGifAndASheetAreAFramesTextureWhereverTheyAreUsed()
        {
            var sheet = new Texture2D(8, 4, TextureFormat.RGBA32, false);
            string dir = WriteMod("anim", "t_anim", "1.0", ", 'animatedTextures': { 'textures/sheet.png': { 'sheet': [2, 1], 'fps': 8 } }");
            WriteFile(dir, "textures/sheet.png", sheet.EncodeToPNG());
            Object.DestroyImmediate(sheet);
            WriteFile(dir, "textures/glow.gif", System.Convert.FromBase64String(Gif));
            var still = new Texture2D(8, 4);
            WriteFile(dir, "textures/still.png", still.EncodeToPNG());
            Object.DestroyImmediate(still);
            ScanAndEnable("t_anim");
            var mod = Installed("t_anim");
            Assert.IsFalse(mod.Broken, AllMessages(mod));
            Assert.IsTrue(ModAnimatedTextures.IsAnimated(mod, "textures/sheet.png"));
            Assert.IsTrue(ModAnimatedTextures.IsAnimated(mod, "textures/glow.gif"));
            Assert.IsTrue(ModAnimatedTextures.IsAnimated(mod, "textures/clip.webm"));
            Assert.IsFalse(ModAnimatedTextures.IsAnimated(mod, "textures/still.png"));
            var s = ModMaterials.Texture(mod, "textures/sheet.png", false);
            Assert.IsNotNull(s, AllMessages(mod));
            Assert.AreEqual((4, 4), (s.width, s.height), "one frame of the 2 x 1 sheet");
            var g = ModMaterials.Texture(mod, "textures/glow.gif", false);
            Assert.IsNotNull(g, AllMessages(mod));
            Assert.AreEqual((16, 16), (g.width, g.height));
            Assert.AreSame(g, ModMaterials.Texture(mod, "textures/glow.gif", false), "every use shares it");
            var plain = ModMaterials.Texture(mod, "textures/still.png", false);
            Assert.IsNotNull(plain, AllMessages(mod));
            Assert.AreEqual((8, 4), (plain.width, plain.height), "a plain image stays one");
            ModMaterials.Release();
        }

        [Test]
        public void ASheetEntryWithoutItsLayoutIsLeftOutWithAWarning()
        {
            WriteMod("anim", "t_anim", "1.0", ", 'animatedTextures': { 'textures/sheet.png': { 'fps': 8 }, 'textures/b.png': { 'sheet': [2, 2] } }");
            ScanAndEnable("t_anim");
            var mod = Installed("t_anim");
            Assert.IsFalse(mod.Broken, "the mod loads");
            StringAssert.Contains("\"sheet\": [columns, rows]", AllMessages(mod));
            Assert.IsFalse(ModAnimatedTextures.IsAnimated(mod, "textures/sheet.png"), "shown as a still");
            Assert.IsTrue(ModAnimatedTextures.IsAnimated(mod, "textures/b.png"), "the good entry stays");
        }

        [Test]
        public void TheBuilderKnowsAnAnimationByItsFirstBytes()
        {
            string f = Path.Combine(Path.GetTempPath(), "anim_test_" + System.Guid.NewGuid().ToString("N"));
            try
            {
                File.WriteAllBytes(f, System.Convert.FromBase64String(Gif));
                Assert.AreEqual(".gif", UI.ModBuilderScreen.AnimatedExtension(f));
                File.WriteAllBytes(f, new byte[] { 0x1A, 0x45, 0xDF, 0xA3, 0, 0, 0, 0 });
                Assert.AreEqual(".webm", UI.ModBuilderScreen.AnimatedExtension(f));
                File.WriteAllBytes(f, new byte[] { 0, 0, 0, 24, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'i', (byte)'s', (byte)'o', (byte)'m' });
                Assert.AreEqual(".mp4", UI.ModBuilderScreen.AnimatedExtension(f));
                File.WriteAllBytes(f, new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' });
                Assert.IsNull(UI.ModBuilderScreen.AnimatedExtension(f));
            }
            finally { File.Delete(f); }
        }
    }
}
