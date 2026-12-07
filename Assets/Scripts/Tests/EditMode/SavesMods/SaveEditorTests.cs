// SaveEditorTests.cs
// Feature: docs/notes/debug-tools.md "Save editor" (CheatsCatalog.SaveEditor, the station Debug page's Save editor tab):
// its rows edit the running game (Session) and the next save writes the edits like any other save (SaveGame.Save /
// Preview / TryParse). The values are arbitrary test data.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.UI;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    public class SaveEditorTests : SavesModsTest
    {
        static Dictionary<string, OptionDef> Rows(Database db) =>
            CheatsCatalog.SaveEditor(db).SelectMany(c => c.rows).ToDictionary(r => r.id);

        [Test]
        public void EveryRowHasAUniqueIdAndReadsWithoutThrowing()
        {
            var db = Database.Load();
            var rows = CheatsCatalog.SaveEditor(db).SelectMany(c => c.rows).ToList();
            Assert.AreEqual(rows.Count, rows.Select(r => r.id).Distinct().Count());
            foreach (var r in rows)
            {
                Assert.IsFalse(string.IsNullOrEmpty(r.label()), r.id);
                if (r.kind == OptionKind.Slider) { r.get(); Assert.Less(r.min, r.max, r.id); }
                else if (r.kind == OptionKind.Toggle) r.getBool();
                else if (r.kind == OptionKind.Choice) Assert.That(r.getIndex(), Is.InRange(0, r.choices().Length - 1), r.id);
            }
        }

        [Test]
        public void EditsAreWrittenByTheNextSave()
        {
            var db = Database.Load();
            Session.SystemVisible = null; // a new game before its first star-map visit
            var rows = Rows(db);
            Assert.IsNotNull(Session.SystemVisible, "opening the editor initializes the map state");
            int product = Blueprints.Products(db)[0].index;
            int system = db.Systems.First(s => !Session.SystemVisible[s.index]).index;

            rows["saveEdCredits"].set(123456);
            rows["saveEdKills"].set(77);
            rows["saveEdStanding0"].set(-150);   // clamped to -100
            rows["saveEdMedal5"].setIndex(2);    // silver
            rows["saveEdKaamoState"].setIndex(3);
            rows["saveEdMod1"].set(2);
            rows["saveEdBlueprint" + product].setBool(true);
            rows["saveEdSystem" + system].setBool(true);
            rows["saveEdLevel"].set(10);
            Assert.AreEqual(10, Session.Rank);

            Assert.IsTrue(SaveGame.Save(3));
            Assert.IsTrue(SaveGame.TryParse(File.ReadAllText(SaveGame.SlotPath(3)), db, out var s, out string problem), problem);
            Assert.AreEqual(123456, s.credits);
            Assert.AreEqual(77, s.kills);
            Assert.AreEqual(-100, s.standing[0]);
            Assert.AreEqual(2, s.medals[5]);
            Assert.AreEqual(3, s.kaamoState);
            Assert.AreEqual(2, s.shipMods.Count(m => m == 1));
            CollectionAssert.Contains(s.unlockedBlueprints, product);
            Assert.IsTrue(s.systemVisible[system]);

            rows["saveEdBlueprint" + product].setBool(false);
            rows["saveEdMod1"].set(0);
            Assert.IsFalse(Blueprints.IsUnlocked(product));
            Assert.IsFalse(Session.ShipMods.Contains(1));
            rows["saveEdSystem" + system].setBool(false);
            Assert.IsTrue(SaveGame.Save(3));
            Assert.IsTrue(SaveGame.TryParse(File.ReadAllText(SaveGame.SlotPath(3)), db, out var hidden, out problem), problem);
            Assert.IsFalse(hidden.systemVisible[system], "hiding the system is saved too");
        }

        [Test]
        public void TheWarningComesFirstAndItsButtonAcceptsIt()
        {
            CheatsCatalog.SaveEditorAccepted = false;
            bool rebuilt = false;
            CheatsCatalog.SaveEditorAccept(() => rebuilt = true).action();
            Assert.IsTrue(CheatsCatalog.SaveEditorAccepted);
            Assert.IsTrue(rebuilt);
            StringAssert.Contains("no undo", CheatsCatalog.SaveEditorWarning);
            CheatsCatalog.SaveEditorAccepted = false;
        }
    }
}
