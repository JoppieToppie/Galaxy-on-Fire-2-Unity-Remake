using GoF2Remake.Modding;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class ReviewFixes29Tests
    {
        static void Encode(int width, bool linear, System.Func<int, int, Color32> pixel, System.Action<ModTextureEncoder.Work> check)
        {
            var texture = new Texture2D(width, 4, TextureFormat.RGBA32, false, linear);
            ModTextureEncoder.Work work = null;
            try
            {
                var pixels = new Color32[width * 4];
                for (int i = 0; i < pixels.Length; i++) pixels[i] = pixel(i % width, i / width);
                texture.SetPixels32(pixels);
                work = ModTextureEncoder.Start(texture, linear);
                Assert.IsNotNull(work);
                check(work);
            }
            finally
            {
                work?.Dispose();
                Object.DestroyImmediate(texture);
            }
        }

        // A uniform DXT1 block has the same RGB565 colour at both endpoints.
        static int Red(byte high) => (high >> 3) * 255 / 31;

        [TestCase(false, 188)]
        [TestCase(true, 128)]
        public void CheckerMipAveragesLinearLight(bool linear, int expected)
        {
            Encode(4, linear, (x, y) => (x + y) % 2 == 0 ? Color.black : Color.white,
                work => Assert.AreEqual(expected, Red(work.Data[9]), 5));
        }

        [Test]
        public void AlmostOpaqueNeedsAlphaBlocks()
        {
            Encode(4, false, (x, y) => new Color32(0, 0, 0, 254), work =>
            {
                Assert.AreEqual(3 * 16, work.Data.Length);
                if (!SystemInfo.SupportsTextureFormat(TextureFormat.DXT5)) return;
                var texture = work.Upload("alpha");
                try { Assert.AreEqual(TextureFormat.DXT5, texture.format); }
                finally { Object.DestroyImmediate(texture); }
            });
        }

        [Test]
        public void LastThirdSurvivesOddMipWidth()
        {
            Encode(12, true, (x, y) => x >= 8 ? Color.white : Color.black, work =>
            {
                var data = work.Data;
                Assert.AreEqual(85, Red(data[data.Length - 7]), 6);
            });
        }
    }
}
