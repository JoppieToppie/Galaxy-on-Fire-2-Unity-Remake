// WantedHuntTests.cs
// Feature: the remake option "Reworked Most Wanted" (Settings.WantedRework, Data.WantedHunt; docs/notes/supernova.md
// "Reworked Most Wanted"): threat tiers by the board's place and escapes, the bounty raised by escapes, an escape moving the
// criminal on, new made-up criminals once a board is cleared (free play at once), their own tally, the save, the texts.
// Station picks as WantedBoardTests: 55 Kappa (Union, Terran), 15 (V'ikka, Vossk).

using System;
using System.Linq;
using GoF2Remake.Data;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class WantedHuntTests : StoryAreaTestBase
    {
        IDisposable option;

        [SetUp]
        public void OptionOn()
        {
            option = new SettingsScope<bool>(() => Settings.WantedRework, v => Settings.WantedRework = v);
            Settings.WantedRework = true;
        }

        [TearDown]
        public void OptionBack() => option.Dispose();

        static int SystemOf(Database db, int station) => db.Stations.Find(s => s.index == station).system;

        /// <summary>Every original criminal of 'board' but the storyline pair dead.</summary>
        static void ClearBoard(Database db, int board)
        {
            foreach (var w in db.Wanted)
                if (!w.IsMod && w.board == board && !WantedBoard.IsStoryline(w.index)) WantedBoard.State(db, w.index).terminated = true;
        }

        [Test]
        public void TiersFollowTheBoardAndTheEscapes()
        {
            Assert.AreEqual(1, WantedHunt.Tier(Db, Db.Wanted[0]), "the storyline pair");
            Assert.AreEqual(1, WantedHunt.Tier(Db, Db.Wanted[2]), "requiredBounties 0");
            Assert.AreEqual(2, WantedHunt.Tier(Db, Db.Wanted[3]), "requiredBounties 1");
            Assert.AreEqual(4, WantedHunt.Tier(Db, Db.Wanted[6]), "requiredBounties 4");
            Assert.AreEqual(5, WantedHunt.Tier(Db, Db.Wanted[12]), "a board's boss");
            WantedBoard.State(Db, 3).escapes = 2;
            Assert.AreEqual(4, WantedHunt.Tier(Db, Db.Wanted[3]), "+1 per escape");
            WantedBoard.State(Db, 3).escapes = 9;
            Assert.AreEqual(WantedHunt.MaxTier, WantedHunt.Tier(Db, Db.Wanted[3]));
            Assert.IsFalse(WantedHunt.CanEscape(Db.Wanted[1], 3), "the storyline pair give up instead");
            Assert.IsFalse(WantedHunt.CanEscape(Db.Wanted[2], 1), "tier 1 fights to the end");
            Assert.IsTrue(WantedHunt.CanEscape(Db.Wanted[3], 2));
            Assert.Greater(WantedHunt.Hull(5), WantedHunt.Hull(1));
            Assert.Less(WantedHunt.HitCap(5), WantedHunt.HitCap(1));
        }

        [Test]
        public void EscapesRaiseTheBountyOnlyWithTheOption()
        {
            Session.CampaignMission = 131;
            var w = Db.Wanted[3];
            var st = WantedBoard.State(Db, 3);
            st.active = true;
            Assert.AreEqual(85000, WantedHunt.Bounty(w, st));
            st.escapes = 1;
            Assert.AreEqual(106000, WantedHunt.Bounty(w, st), "+25 %, to the thousand");
            Session.Credits = 0;
            Assert.AreEqual(106000, WantedBoard.OnKilled(Db, 3));
            Assert.AreEqual(106000, Session.Credits);
            Settings.WantedRework = false;
            Assert.AreEqual(85000, WantedHunt.Bounty(w, st), "off: the original's bounty");
        }

        [Test]
        public void AnEscapeMovesItOnAndCounts()
        {
            Session.CampaignMission = 131;
            var st = WantedBoard.State(Db, 3);
            st.active = true; st.current = st.lastSeen = 55; st.travelsTo = 55;
            WantedBoard.OnEscaped(Db, 3, 55);
            Assert.AreEqual(1, st.escapes);
            Assert.IsTrue(st.active);
            Assert.AreEqual(55, st.lastSeen, "last seen where it got away");
            Assert.AreNotEqual(SystemOf(Db, 55), SystemOf(Db, st.travelsTo), "a new trip to another system");
            Assert.AreNotEqual(SystemOf(Db, 55), SystemOf(Db, st.current), "already a gate along it");
            Assert.AreNotSame(Db.Wanted[3], WantedBoard.InOrbit(Db, 55));
        }

        [Test]
        public void ClearedBoardsGetNewFaces()
        {
            var db = Database.Load();
            int originals = db.Wanted.Count;
            Session.CampaignMission = 162;
            Assert.AreEqual(0, WantedHunt.Replenish(db, 0), "the board's own criminals first");
            ClearBoard(db, 0);
            Assert.AreEqual(WantedHunt.BoardSize, WantedHunt.Replenish(db, 0));
            Assert.AreEqual(originals + WantedHunt.BoardSize, db.Wanted.Count);
            Assert.AreEqual(WantedHunt.BoardSize, Session.HuntedCriminals.Count);
            foreach (var w in db.Wanted.Skip(originals))
            {
                Assert.IsTrue(w.Hunted && w.IsMod, w.key);
                Assert.AreEqual(0, w.board);
                Assert.That(w.huntTier, Is.InRange(1, WantedHunt.MaxTier));
                Assert.IsFalse(string.IsNullOrWhiteSpace(w.name));
                StringAssert.Contains(w.name, w.description, "its crime names it");
                Assert.IsFalse(string.IsNullOrWhiteSpace(w.taunt));
                Assert.AreEqual(5, w.portraitParts.Length);
                Assert.IsNotNull(db.Ship(w.ship));
                Assert.IsTrue(WantedBoard.ModListed(db, w, 55), "on the Terran board");
                Assert.IsFalse(WantedBoard.ModListed(db, w, 15), "not on the Vossk one");
            }
            Assert.AreEqual(0, WantedHunt.Replenish(db, 0), "the board is full");
            Assert.AreEqual(0, WantedHunt.Replenish(db, 1), "the Vossk board isn't cleared");
            Assert.Greater(WantedBoard.ActivateNew(db, 55), 0, "they go on the move at docking");

            var moving = db.Wanted.Skip(originals).First(x => WantedBoard.State(db, x.index).active);
            int orbit = WantedBoard.State(db, moving.index).current;
            Assert.IsNotNull(WantedBoard.InOrbit(db, orbit));
            Settings.WantedRework = false;
            Assert.IsFalse(WantedBoard.ModListed(db, moving, 55), "off: gone from the board");
            Assert.IsNull(WantedBoard.InOrbit(db, orbit), "and from their orbit");
        }

        [Test]
        public void FreePlayHasNewFacesFromTheStart()
        {
            var db = Database.Load();
            Session.FreePlay = true;
            Assert.IsTrue(WantedHunt.Open(db, 2));
            Assert.AreEqual(WantedHunt.BoardSize, WantedHunt.Replenish(db, 2));
            Settings.WantedRework = false;
            Assert.IsFalse(WantedHunt.Open(db, 2));
        }

        [Test]
        public void KillingANewFaceCountsApartAndToughensTheNext()
        {
            var db = Database.Load();
            Session.FreePlay = true;
            WantedHunt.Replenish(db, 0);
            var w = db.Wanted.Last();
            Session.Credits = 0;
            Assert.AreEqual(w.reward, WantedBoard.OnKilled(db, w.index));
            Assert.AreEqual(w.reward, Session.Credits);
            Assert.AreEqual(1, Session.HuntKills[0]);
            Assert.AreEqual(0, Session.CollectedBounties[0], "the game's board tally untouched");
            Assert.AreEqual(0, Session.ModBounties[0], "and the mods'");
            Assert.AreEqual(1, WantedHunt.Replenish(db, 0), "a new one takes its place");
            Session.HuntKills[0] = 20;
            for (int i = 0; i < 10; i++) Assert.AreEqual(WantedHunt.MaxTier, WantedHunt.Make(db, 0).tier, "a hunted-out board sends its worst");
        }

        [Test]
        public void NewFacesSurviveASaveAndLoad()
        {
            var db = Database.Load();
            Session.FreePlay = true;
            Session.StationIndex = 55;
            WantedHunt.Replenish(db, 0);
            var keys = Session.HuntedCriminals.Select(h => h.key).ToList();
            var names = Session.HuntedCriminals.Select(h => h.name).ToList();
            WantedBoard.State(db, db.Wanted.Count - 1).escapes = 2;
            Session.HuntKills[0] = 3;
            Assert.IsTrue(SaveGame.Save(4));
            Session.ResetNewGame();
            Assert.AreEqual(0, Session.HuntedCriminals.Count);
            Assert.IsTrue(SaveGame.Load(4));
            var again = Database.Load();
            var hunted = again.Wanted.Where(w => w.Hunted).ToList();
            CollectionAssert.AreEqual(keys, hunted.Select(w => w.key));
            CollectionAssert.AreEqual(names, hunted.Select(w => w.name));
            Assert.AreEqual(2, WantedBoard.State(again, hunted.Last().index).escapes);
            Assert.AreEqual(3, Session.HuntKills[0]);
        }

        [Test]
        public void TheNewTextsInEveryLanguage()
        {
            var keys = new[] { "wantedRework", "wantedReworkHelp", "wantedEscapes", "wantedRematch", "wantedEscapeTaunt", "wantedEscapeCharge", "wantedEscaped" }
                .Concat(Enumerable.Range(0, WantedHunt.Crimes.Length).Select(i => "huntCrime" + i))
                .Concat(Enumerable.Range(0, WantedHunt.Taunts.Length).Select(i => "huntTaunt" + i));
            var files = System.IO.Directory.GetFiles(DataUiTestKit.FullPath("Assets/Resources/" + Localization.ExtraFolder), "extra_*.json");
            Assert.AreEqual(13, files.Length);
            foreach (var f in files)
            {
                var table = (System.Collections.Generic.Dictionary<string, object>)DataUiTestKit.ParseJson(System.IO.File.ReadAllText(f));
                foreach (var k in keys) Assert.IsTrue(table.ContainsKey(k), $"{System.IO.Path.GetFileName(f)}: {k}");
                foreach (var i in Enumerable.Range(0, WantedHunt.Crimes.Length))
                    StringAssert.Contains("{0}", (string)table["huntCrime" + i], $"{System.IO.Path.GetFileName(f)}: huntCrime{i} names the criminal");
            }
        }
    }
}
