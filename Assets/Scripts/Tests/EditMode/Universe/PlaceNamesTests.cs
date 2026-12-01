// PlaceNamesTests.cs
// Feature: docs/notes/event-graphs.md "Renaming places" (2026-12-01): /rename gives a station or a system another name in
// every loaded database and in those loaded later, puts its own back without a name, and is saved with the game.

using GoF2Remake.Data;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    public class PlaceNamesTests : SandboxTest
    {
        [Test]
        public void ARenameReachesEveryDatabaseAndComesBack()
        {
            var db = Database.Load();
            string own = db.Stations.Find(s => s.index == 78).name, ownSystem = db.Systems[0].name;
            try
            {
                PlaceNames.Rename(false, 78, "  Test Harbour ");
                PlaceNames.Rename(true, db.Systems[0].index, "Test Reach");
                Assert.AreEqual("Test Harbour", db.Stations.Find(s => s.index == 78).name, "a database already loaded");
                Assert.AreEqual("Test Reach", db.Systems[0].name);
                var later = Database.Load();
                Assert.AreEqual("Test Harbour", later.Stations.Find(s => s.index == 78).name, "a database loaded after");

                var saved = PlaceNames.Save();
                PlaceNames.Rename(false, 78, null);
                Assert.AreEqual(own, db.Stations.Find(s => s.index == 78).name, "no name: its own again");
                PlaceNames.Load(saved);
                Assert.AreEqual("Test Harbour", later.Stations.Find(s => s.index == 78).name, "a save's renames");
            }
            finally { PlaceNames.Clear(); }
            Assert.AreEqual(own, db.Stations.Find(s => s.index == 78).name);
            Assert.AreEqual(ownSystem, db.Systems[0].name);
        }
    }
}
