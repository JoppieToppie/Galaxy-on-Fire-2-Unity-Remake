// docs/notes/debug-tools.md "Save editor": the station Debug page's sixth tab, its warning, its rows and the next save.
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using GoF2Remake.Data;
using GoF2Remake.UI;
using NUnit.Framework;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace GoF2Remake.Tests
{
    public class SaveEditorPlayTests : PlayModeTest
    {
        [UnityTest]
        public IEnumerator WarningThenRowsEditTheGameAndTheNextSaveKeepsThem()
        {
            using var unlocked = new SettingsScope<bool>(() => Cheats.Unlocked, v => Cheats.Unlocked = v);
            using var accepted = new SettingsScope<bool>(() => CheatsCatalog.SaveEditorAccepted, v => CheatsCatalog.SaveEditorAccepted = v);
            Cheats.Unlocked = true;
            CheatsCatalog.SaveEditorAccepted = false;
            FreePlayAt(78);
            yield return Load("Station");
            var menu = Find<StationMenu>();
            yield return WaitFor(() => !Get<bool>(menu, "UiBlocked") && !Get<bool>(menu, "ArrivalPending"), 15f, "station controls");
            Session.SystemVisible = null; // also cover opening Debug before the first star-map visit
            Invoke(menu, "OpenSystemMenu");
            var pageType = typeof(StationMenu).GetNestedType("SysPage", BindingFlags.NonPublic);
            Invoke(menu, "ShowSystemPage", Enum.Parse(pageType, "Debug"));
            Invoke(menu, "SwitchDebugTab", 5 - Get<int>(menu, "stationDebugTab"));
            Assert.AreEqual(5, Get<int>(menu, "stationDebugTab"));

            // The warning: one button, no rows yet.
            var controls = Get<System.Collections.Generic.List<OptionControl>>(menu, "stationOptions");
            Assert.AreEqual(1, controls.Count, "only the warning's button before it is accepted");
            Assert.AreEqual("saveEdAccept", controls[0].def.id);
            controls[0].Activate();
            Assert.IsTrue(CheatsCatalog.SaveEditorAccepted);
            controls = Get<System.Collections.Generic.List<OptionControl>>(menu, "stationOptions");
            Assert.Greater(controls.Count, 45 + 12, "the pilot, statistics, standing and the 45 medals at least");
            OptionControl Row(string id) => controls.First(c => c.def.id == id);

            ((Slider)Row("saveEdCredits").Field).value = 1234567;
            ((Slider)Row("saveEdKills").Field).value = 42;
            ((Slider)Row("saveEdStanding0").Field).value = -60;
            ((Slider)Row("saveEdMod1").Field).value = 2;
            Row("saveEdMedal3").Step(1);
            int kaamoBefore = Session.KaamoState;
            Row("saveEdKaamoState").Step(1);
            Assert.AreNotEqual(kaamoBefore, Session.KaamoState);
            ((Toggle)Row("saveEdKaamoVip").Field).value = true;
            var system = controls.First(c => c.def.id.StartsWith("saveEdSystem") && !((Toggle)c.Field).value);
            int systemIndex = int.Parse(system.def.id.Substring("saveEdSystem".Length));
            ((Toggle)system.Field).value = true;
            Assert.IsNotNull(Session.SystemVisible, "the map state exists before saving edits");
            Assert.IsTrue(Session.SystemVisible[systemIndex], "the system edit applies immediately");
            var blueprint = controls.First(c => c.def.id.StartsWith("saveEdBlueprint") && !((Toggle)c.Field).value);
            int product = int.Parse(blueprint.def.id.Substring("saveEdBlueprint".Length));
            ((Toggle)blueprint.Field).value = true;
            int medalGrade = Session.Medals[3], kaamo = Session.KaamoState;
            yield return null;

            Assert.AreEqual(1234567, Session.Credits);
            Assert.AreEqual(42, Session.Kills);
            Assert.AreEqual(-60, Session.Standing[0]);
            Assert.AreEqual(2, Session.ShipMods.Count(m => m == 1));
            Assert.AreNotEqual(0, medalGrade);
            Assert.IsTrue(Session.KaamoVip);

            Assert.IsTrue(SaveGame.Save(1), "the edited game saves");
            Session.ResetNewGame();
            Assert.IsTrue(SaveGame.Load(1), "and loads again");
            Assert.AreEqual(1234567, Session.Credits);
            Assert.AreEqual(42, Session.Kills);
            Assert.AreEqual(-60, Session.Standing[0]);
            Assert.AreEqual(2, Session.ShipMods.Count(m => m == 1));
            Assert.AreEqual(medalGrade, Session.Medals[3]);
            Assert.AreEqual(kaamo, Session.KaamoState);
            Assert.IsTrue(Session.KaamoVip);
            Assert.IsTrue(Session.SystemVisible[systemIndex]);
            Assert.IsTrue(Blueprints.IsUnlocked(product));
        }
    }
}
