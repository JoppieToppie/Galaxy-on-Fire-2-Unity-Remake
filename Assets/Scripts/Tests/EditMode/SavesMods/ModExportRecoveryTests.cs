using System.IO;
using System.Linq;
using System.Text;
using GoF2Remake.Modding;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class ModExportRecoveryTests : SavesModsTest
    {
        [SetUp]
        public void ExportDestinationIsInTheSandbox()
        {
            Assert.AreEqual(ModsFolder, ModManager.MainFolder, "an explicit test data root owns every export");
        }

        [TestCase(false), TestCase(true)]
        public void UnreadableProjectFileKeepsTheInstalledModAndEnabledList(bool archive)
        {
            var project = ModProject.Create("Safe export", "tests");
            string oldPath;
            if (archive)
            {
                oldPath = project.Export(out string error);
                Assert.IsNotNull(oldPath, error);
            }
            else oldPath = WriteMod("installed", project.Id, "1.0", "", ("marker.txt", "installed original"));
            ModManager.Scan();
            ModManager.SetEnabled(project.Id, true);
            byte[] previous = File.ReadAllBytes(archive ? oldPath : Path.Combine(oldPath, "marker.txt"));
            string enabled = PlayerPrefs.GetString("mods_enabled");
            string asset = Path.Combine(project.Folder, "unreadable.bin");
            File.WriteAllText(asset, "new project content");
            using (new FileStream(asset, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Assert.IsNull(project.Export(out string error), "the exclusive source lock refuses the export");
                Assert.IsNotEmpty(error);
            }
            string installed = archive ? oldPath : Path.Combine(oldPath, "marker.txt");
            Assert.IsTrue(File.Exists(installed), "failed compression must retain the installed mod");
            CollectionAssert.AreEqual(previous, File.ReadAllBytes(installed));
            Assert.AreEqual(enabled, PlayerPrefs.GetString("mods_enabled"), "failure keeps enabled state and load order");
            Assert.IsFalse(Directory.GetFiles(ModsFolder, "*.tmp").Any(), "failed exports clean up their staged archive");
            ModManager.Scan();
            Assert.IsNotNull(Installed(project.Id));
        }

        [Test]
        public void AnOccupiedFallbackFileNameDoesNotOverwriteAnotherMod()
        {
            var project = ModProject.Create("Safe export", "tests");
            project.Name = "Shared";
            WriteMod("Shared", "folder_blocker");
            string other = Path.Combine(ModsFolder, "Shared (" + project.Id + ").zip");
            WriteZip(other, false, ("mod.json", Encoding.UTF8.GetBytes(Manifest("other_mod"))),
                ("marker.txt", Encoding.UTF8.GetBytes("another installed mod")));
            byte[] original = File.ReadAllBytes(other);
            ModManager.Scan();
            string exported = project.Export(out string error);
            Assert.IsNotNull(exported, error);
            CollectionAssert.AreEqual(original, File.ReadAllBytes(other), "another mod's archive must not be overwritten by a filename collision");
            Assert.AreNotEqual(other, exported);
            Assert.IsNotNull(Installed("other_mod"));
            Assert.IsNotNull(Installed(project.Id));
        }

        [Test]
        public void SuccessfulExportStillReplacesTheInstalledArchiveAndKeepsItEnabled()
        {
            var project = ModProject.Create("Safe export", "tests");
            string path = project.Export(out string error);
            Assert.IsNotNull(path, error);
            ModManager.SetEnabled(project.Id, true);
            File.WriteAllText(Path.Combine(project.Folder, "marker.txt"), "new exported content");
            string replacement = project.Export(out error);
            Assert.AreEqual(path, replacement, error);
            Assert.IsTrue(ModManager.IsEnabled(project.Id));
            var installed = Installed(project.Id);
            Assert.IsNotNull(installed);
            Assert.AreEqual("new exported content", Encoding.UTF8.GetString(installed.Source.ReadBytes("marker.txt")));
            Assert.IsFalse(Directory.GetFiles(ModsFolder, "*.tmp").Any());
        }
    }
}
