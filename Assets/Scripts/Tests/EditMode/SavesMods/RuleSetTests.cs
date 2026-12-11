// RuleSetTests.cs
// Feature: the game's and a session's rules by name (Data.RuleSet, 2026-12-01: "dont use a number, use tags"): a set keeps
// its names through its text, and a save from before (the rules one number) still loads them.

using GoF2Remake.Data;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    public class RuleSetTests
    {
        [Test]
        public void ASetIsItsNames()
        {
            var r = RuleSet.Of("crew", "capitalShips") | "crew";
            Assert.AreEqual(2, r.Count);
            Assert.AreEqual("capitalShips,crew", r.ToString(), "sorted, so the same set is the same text");
            Assert.AreEqual(r, RuleSet.Parse(" crew , capitalShips ,"));
            Assert.IsTrue(r.Has("crew"));
            Assert.IsFalse(r.Without("crew").Has("crew"));
            Assert.AreEqual(RuleSet.Of("capitalShips"), r - RuleSet.Of("crew"));
            Assert.AreEqual(RuleSet.Of("crew"), r & RuleSet.Of("crew", "tutorials"));
            Assert.AreEqual(RuleSet.Of("capitalShips", "tutorials"), r ^ RuleSet.Of("crew", "tutorials"));
            Assert.IsTrue(RuleSet.Parse(null).IsEmpty);
            Assert.AreEqual(RuleSet.Empty, RuleSet.Parse(""));
        }

        [Test]
        public void AnOlderSavesNumberBecomesTheNames()
        {
            // savedGameRules was one plus the mask: Capital ships 2, Crew 512, Cargo spoofer 16384
            var old = new SaveData { savedGameRules = 1 + 2 + 512 + 16384 };
            Assert.AreEqual(SavedGameRules.CapitalShips | SavedGameRules.Crew | SavedGameRules.CargoSpoofer, SaveGame.ReadCampaignRules(old).Rules);
            var named = new SaveData { savedGameRules = 1, gameRules = "facilities,gateTraffic" };
            Assert.AreEqual(SavedGameRules.Facilities | SavedGameRules.GateTraffic, SaveGame.ReadCampaignRules(named).Rules);
            Assert.AreEqual(RuleSet.Empty, SaveGame.ReadCampaignRules(new SaveData { savedGameRules = 1, gameRules = "" }).Rules, "none on");
            Assert.AreEqual(SavedGameRules.All - SavedGameRules.MountedAmmoCargo - SavedGameRules.HullEmpResistance,
                SavedGameRules.FromLegacyMask(-1) & SavedGameRules.All, "legacy bits retain their original names");
        }
    }
}
