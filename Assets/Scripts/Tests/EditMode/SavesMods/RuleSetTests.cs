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
        public void CampaignChoicesKeepExplicitOffAndDoNotFollowTheProfileAfterSaving()
        {
            using var setting = new SettingsScope<bool>(() => Settings.WantedRework, v => Settings.WantedRework = v);
            Settings.WantedRework = true;
            var old = new SaveData { savedGameRules = 1, gameRules = "crew" };
            var migrated = SaveGame.ReadCampaignRules(old).Rules;
            Assert.AreEqual(1, Settings.CampaignOption(migrated, "wantedRework"));
            migrated = Settings.WithCampaignOption(migrated, "randomEncounters", 0);
            migrated = Settings.WithCampaignOption(migrated, "crewCargoDrop", Settings.CrewCargoNone);

            Settings.WantedRework = false;
            var loaded = SaveGame.ReadCampaignRules(new SaveData { savedGameRules = 1, gameRules = migrated.ToString() }).Rules;
            Assert.AreEqual(1, Settings.CampaignOption(loaded, "wantedRework"));
            Assert.AreEqual(0, Settings.CampaignOption(loaded, "randomEncounters"));
            Assert.AreEqual(Settings.CrewCargoNone, Settings.CampaignOption(loaded, "crewCargoDrop"));
            Assert.IsTrue(loaded.HasAny(SavedGameRules.Crew));
        }

        [Test]
        public void AnOlderSavesNumberBecomesTheNames()
        {
            // savedGameRules was one plus the mask: Capital ships 2, Crew 512, Cargo spoofer 16384
            var old = new SaveData { savedGameRules = 1 + 2 + 512 + 16384 };
            Assert.AreEqual(SavedGameRules.CapitalShips | SavedGameRules.Crew | SavedGameRules.CargoSpoofer, SaveGame.ReadCampaignRules(old).Rules - Settings.CampaignOptionTags);
            var named = new SaveData { savedGameRules = 1, gameRules = "facilities,gateTraffic" };
            Assert.AreEqual(SavedGameRules.Facilities | SavedGameRules.GateTraffic, SaveGame.ReadCampaignRules(named).Rules - Settings.CampaignOptionTags);
            Assert.AreEqual(RuleSet.Empty, SaveGame.ReadCampaignRules(new SaveData { savedGameRules = 1, gameRules = "" }).Rules - Settings.CampaignOptionTags, "no legacy rules on");
            Assert.AreEqual(SavedGameRules.All - Settings.CampaignOptionTags - SavedGameRules.MountedAmmoCargo - SavedGameRules.HullEmpResistance,
                SavedGameRules.FromLegacyMask(-1) & SavedGameRules.All, "every old bit has its name");
        }

        [Test]
        public void OldRandomEventSavesKeepAllThreePartsOn()
        {
            var rules = SaveGame.ReadCampaignRules(new SaveData { savedGameRules = 2 }).Rules;
            Assert.IsTrue(SavedGameRules.RandomEventPart(rules, SavedGameRules.NoPirateOutposts));
            Assert.IsTrue(SavedGameRules.RandomEventPart(rules, SavedGameRules.NoPirateActivityBoard));
            Assert.IsTrue(SavedGameRules.RandomEventPart(rules, SavedGameRules.NoLargeEvents));
        }

        [Test]
        public void EachRandomEventOptOutDisablesOnlyItsPart()
        {
            var rules = SavedGameRules.RandomEvents;
            Assert.IsFalse(SavedGameRules.RandomEventPart(rules | SavedGameRules.NoPirateOutposts, SavedGameRules.NoPirateOutposts));
            Assert.IsTrue(SavedGameRules.RandomEventPart(rules | SavedGameRules.NoPirateOutposts, SavedGameRules.NoPirateActivityBoard));
            Assert.IsTrue(SavedGameRules.RandomEventPart(rules | SavedGameRules.NoPirateOutposts, SavedGameRules.NoLargeEvents));
            Assert.IsFalse(SavedGameRules.RandomEventPart(rules | SavedGameRules.NoPirateActivityBoard, SavedGameRules.NoPirateActivityBoard));
            Assert.IsFalse(SavedGameRules.RandomEventPart(rules | SavedGameRules.NoLargeEvents, SavedGameRules.NoLargeEvents));
        }

        [Test]
        public void RandomEventMasterOffDisablesEveryPart()
        {
            var rules = SavedGameRules.None;
            Assert.IsFalse(SavedGameRules.RandomEventPart(rules, SavedGameRules.NoPirateOutposts, false));
            Assert.IsFalse(SavedGameRules.RandomEventPart(rules, SavedGameRules.NoPirateActivityBoard, false));
            Assert.IsFalse(SavedGameRules.RandomEventPart(rules, SavedGameRules.NoLargeEvents, false));
        }

        [Test]
        public void RandomEventPartSetterStoresOnlyTheOptOut()
        {
            var rules = SavedGameRules.WithRandomEventPart(SavedGameRules.RandomEvents, SavedGameRules.NoLargeEvents, false);
            Assert.IsTrue(rules.Has("randomEvents"));
            Assert.IsTrue(rules.Has("noLargeEvents"));
            Assert.IsFalse(rules.Has("noPirateOutposts"));
        }
    }
}
