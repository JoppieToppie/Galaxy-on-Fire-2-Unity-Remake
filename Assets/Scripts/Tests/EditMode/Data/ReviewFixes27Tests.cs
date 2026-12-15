using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using GoF2Remake.Data;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    public class ReviewFixes27Tests
    {
        [Test]
        public void CalibrationShaderCompiles()
        {
            var shader = UnityEngine.Resources.Load<UnityEngine.Shader>("GoF2PostFx/HdrCalibration");
            Assert.NotNull(shader);
            Assert.IsTrue(shader.isSupported);
            Assert.IsEmpty(UnityEditor.ShaderUtil.GetShaderMessages(shader));
        }

        [Test]
        public void TwoQuickClicksKeepBothPresses()
        {
            var button = new MouseButtonDebounce.Switch(false);
            Assert.IsTrue(button.Next(1, true));
            Assert.IsTrue(button.Next(1.010, false));
            Assert.IsFalse(button.Next(1.070, true));
            Assert.IsTrue(button.Next(1.080, false));
            Assert.IsTrue(button.Due(1.110));
            Assert.IsFalse(button.Next(1.110, null));
            Assert.IsFalse(button.Waiting);
        }

        static byte[] Image(byte type, ushort width, ushort height, int size)
        {
            var b = new byte[27];
            Encoding.ASCII.GetBytes("AEimage").CopyTo(b, 0);
            b[8] = type;
            BitConverter.GetBytes(width).CopyTo(b, 9);
            BitConverter.GetBytes(height).CopyTo(b, 11);
            BitConverter.GetBytes(size).CopyTo(b, 15);
            return b;
        }

        [Test]
        public void EmptyImageOnlyAllowsHeader()
        {
            var bytes = Image(1, 0, 4, 0);
            Assert.AreEqual(0, AeiImage.ReadHeader(bytes).Width);
            Assert.Throws<FormatException>(() => AeiImage.Read(bytes));
        }

        [Test]
        public void InvalidCompressedSizesFailBeforeDecoding()
        {
            Assert.Throws<FormatException>(() => AeiImage.Read(Image(0x40, 4, 4, 0x7ffffff0)));
            Assert.Throws<FormatException>(() => AeiImage.Read(Image(0x20, 65535, 65535, 8)));
            Assert.Throws<FormatException>(() => Dxt.Decode(new byte[8], 65535, 65535, Dxt.Kind.Dxt1));
            Assert.Throws<FormatException>(() => Etc1.Decode(new byte[8], 65535, 65535));
            Assert.Throws<FormatException>(() => AeiImage.Read(Image(0x24, 4, 4, 8)));
        }

        [Test]
        public void InvalidPvrtcGridIsRejected()
        {
            Assert.Throws<FormatException>(() => Pvrtc.Decode(new byte[72], 12, 12, false));
        }

        [Test]
        public void CropCannotWrapIntoNextRow()
        {
            var image = new AeiImage { Width = 2, Height = 2, Rgba = new byte[16] };
            Assert.Throws<ArgumentOutOfRangeException>(() => image.Crop(new AeiImage.Region { x = 1, width = 2, height = 1 }));
        }

        [Test]
        public void ShortMeshHeadersUseFormatException()
        {
            foreach (int length in new[] { 9, 10, 11 })
                Assert.Throws<FormatException>(() => AemMesh.Read(Encoding.ASCII.GetBytes("V3AEMes".PadRight(length, '\0'))));
        }

        [Test]
        public void MeshDepthIsBounded()
        {
            var b = new byte[12 + 300 * 38];
            Encoding.ASCII.GetBytes("V3AEMes").CopyTo(b, 0);
            b[10] = 1;
            for (int i = 12; i < b.Length; i += 38)
            {
                b[i + 30] = b[i + 32] = b[i + 34] = 2;
                b[i + 36] = 1;
            }
            Assert.Throws<FormatException>(() => AemMesh.Read(b));
        }

        [Test]
        public void CutAnimationMarksSidecar()
        {
            var b = new byte[26];
            Encoding.ASCII.GetBytes("V4AEMes").CopyTo(b, 0);
            b[10] = 1;
            var mesh = AemMesh.Read(b);
            Assert.IsTrue(mesh.Truncated);
            StringAssert.Contains("\"truncated\": true", mesh.Sidecar("mesh", "test"));
        }

        [Test]
        public void SmallAtlasOmitsOutOfBoundsPlate()
        {
            var atlas = new DerivedImages.Atlas { Width = 1024, Height = 2048, Rgba = new byte[1024 * 2048 * 4] };
            Assert.IsFalse(DerivedImages.HudImages(_ => atlas).Any(x => x.path == "Resources/GoF2Hud/plate"));
        }

        static byte[] Bank(byte headers, byte size)
        {
            var b = new byte[60 + headers + size];
            Encoding.ASCII.GetBytes("FSB5").CopyTo(b, 0);
            b[4] = b[8] = 1;
            b[12] = headers;
            b[20] = size;
            return b;
        }

        [Test]
        public void MissingSampleHeaderIsRejected()
        {
            Assert.Throws<FormatException>(() => FsbBank.Read(Bank(0, 0)));
        }

        [Test]
        public void ZeroChannelsAreRejected()
        {
            var b = Bank(13, 0);
            b[60] = 1;
            b[68] = b[71] = 2;
            Assert.Throws<FormatException>(() => FsbBank.Read(b));
            Assert.Throws<FormatException>(() => FsbBank.XboxIma(new byte[36], 0, 0));
        }

        [Test]
        public void MultichannelOffsetUsesWholeBlocks()
        {
            var b = Bank(8, 128);
            BitConverter.GetBytes((2UL << 5) | (3UL << 7)).CopyTo(b, 60);
            var sample = FsbBank.Read(b).Samples.Single();
            Assert.AreEqual(6, sample.Channels);
            Assert.AreEqual(96, sample.DataOffset);
        }

        [Test]
        public void InvalidItemTypeIsReported()
        {
            var b = new byte[20];
            b[11] = 2;
            b[15] = 1;
            b[19] = 5;
            var ex = Assert.Throws<FormatException>(() => GameTables.Build(p => p == "bin/items.bin" ? b : null,
                new[] { "bin/items.bin" }, Array.Empty<string>()));
            StringAssert.Contains("item 0: type 5", ex.Message);
        }

        [Test]
        public void InvalidLanguageEncodingIsReported()
        {
            Assert.Throws<FormatException>(() => LangFile.Read(new byte[] { 0, 1, 255 }));
        }

        [Test]
        public void CacheWritesStayInsideRoot()
        {
            string dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                string path = Path.Combine(dir, "copy.zip");
                using (var stream = File.Create(path))
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
                using (var entry = zip.CreateEntry("x/assets/data/../../outside.aei").Open())
                    entry.Write(Image(1, 1, 1, 0), 0, 19);
                var converter = new OriginalConverter(Path.Combine(dir, "cache"));
                converter.Run(new[] { path });
                Assert.IsFalse(File.Exists(Path.Combine(dir, "outside.png")));
                Assert.IsTrue(converter.Problems.Any(p => p.Contains("outside.aei")));
            }
            finally { Directory.Delete(dir, true); }
        }

        [TestCase(3384)]
        [TestCase(3385)]
        public void AppFolderUsesEditionMap(int count)
        {
            string dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            string app = Path.Combine(dir, "G.app"), cache = Path.Combine(dir, "cache");
            try
            {
                string resources = Path.Combine(app, "Contents", "Resources");
                string bin = Directory.CreateDirectory(Path.Combine(resources, "data", "bin")).FullName;
                File.WriteAllBytes(Path.Combine(resources, "gb.lang"), new byte[2 * count]);
                File.WriteAllBytes(Path.Combine(bin, "ships.bin"), new byte[64 * 9 * 4]);
                var converter = new OriginalConverter(cache);
                converter.Run(new[] { app });
                string text = Path.Combine(cache, "Localization", "text_en.json");
                if (count == 3384)
                {
                    Assert.IsTrue(converter.Problems.Any(p => p.Contains("gb.lang") && p.Contains("3385")));
                    Assert.IsFalse(File.Exists(text));
                    return;
                }
                Assert.AreEqual(LangMaps.AndroidCount, Newtonsoft.Json.Linq.JArray.Parse(File.ReadAllText(text)).Count);
                Assert.IsTrue(converter.Items.Any(it => it.Path == "Resources/GoF2Data/ships.json"));
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }
    }
}
