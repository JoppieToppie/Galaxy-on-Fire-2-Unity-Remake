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
            Session.CampaignMission = 140;
            Assert.IsTrue(WantedHunt.Open(db, 0), "the Terran board, open from 128, never stands empty");
            ClearBoard(db, 1);
            Assert.IsFalse(WantedHunt.Open(db, 1), "the others before 162");
            Session.CampaignMission = 162;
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
        public void EveryCriminalHasAPersonality()
        {
            for (int i = 0; i < 25; i++) Assert.AreNotEqual(WantedHunt.Personality.None, WantedHunt.PersonalityOf(Db.Wanted[i]), "criminal " + i);
            Assert.AreEqual(WantedHunt.Personality.None, WantedHunt.PersonalityOf(new WantedData { index = 3, key = "m:x" }), "a mod's has none");
            var made = new WantedData { index = 30, key = WantedHunt.KeyPrefix + "1", huntCrime = 7 };
            Assert.AreEqual(WantedHunt.Personality.Tinkerer, WantedHunt.PersonalityOf(made), "a made-up one's by its crime");
            // how they run: 13 Borsul (Fanatic) never, 10 Oluchi (Coward) early, 12 Urr (Brute) late
            Assert.IsFalse(WantedHunt.CanEscape(Db.Wanted[13], 5));
            Assert.AreEqual(0.4f, WantedHunt.EscapeShare(Db.Wanted[10]));
            Assert.AreEqual(0.15f, WantedHunt.EscapeShare(Db.Wanted[12]));
            Assert.AreEqual(WantedHunt.EscapeHullShare, WantedHunt.EscapeShare(Db.Wanted[11]));
        }

        [Test]
        public void TheyGreetYouByTheirPersonality()
        {
            var showman = Db.Wanted[5];
            var firstTime = new[] { WantedHunt.Line.Rematch0, WantedHunt.Line.Rematch1 }
                .Select(l => WantedHunt.English(WantedHunt.Personality.Showman, l)).ToList();
            for (int i = 0; i < 20; i++) CollectionAssert.Contains(firstTime, WantedHunt.Rematch(showman, 1));
            Assert.AreEqual(WantedHunt.English(WantedHunt.Personality.Showman, WantedHunt.Line.Again), WantedHunt.Rematch(showman, 3));
            var mod = new WantedData { index = 30, key = "m:x" };
            Assert.AreEqual(WantedHunt.RematchLine, WantedHunt.Rematch(mod, 2), "a mod's: the generic line");
            Assert.AreEqual(WantedHunt.EscapeLine, WantedHunt.Say(mod, WantedHunt.Line.Escape));
            Assert.IsNull(WantedHunt.Say(mod, WantedHunt.Line.Last), "no last words of a mod's");
            Assert.IsNotNull(WantedHunt.Say(Db.Wanted[13], WantedHunt.Line.Last), "a Fanatic's last words");
            CollectionAssert.Contains(WantedHunt.KeithRematchLines, WantedHunt.KeithRematch());
        }

        [Test]
        public void TheyTalkInTheFight()
        {
            foreach (WantedHunt.Personality p in Enum.GetValues(typeof(WantedHunt.Personality)))
                if (p != WantedHunt.Personality.None)
                    for (var l = WantedHunt.Line.Taunt0; l <= WantedHunt.Line.Gloat1; l++) Assert.IsNotNull(WantedHunt.English(p, l), $"{p} {l}");
            Assert.AreEqual(WantedHunt.English(WantedHunt.Personality.Brute, WantedHunt.Line.Hurt), WantedHunt.Say(Db.Wanted[12], WantedHunt.Line.Hurt));
            Assert.IsNull(WantedHunt.Say(new WantedData { index = 30, key = "m:x" }, WantedHunt.Line.Taunt0), "a mod's criminal stays quiet");
        }

        /// <summary>A fight of 'seconds' in 0.1 s steps, the radio busy for 4 s after each line, 'events' each step.</summary>
        static System.Collections.Generic.List<(float at, WantedHunt.Line line)> RadioFight(float seconds, Action<WantedHunt.FightRadio, float> events = null,
                                                                                            bool halfHullFrom60 = false, bool playerHurtFrom90 = false)
        {
            var radio = new WantedHunt.FightRadio();
            var said = new System.Collections.Generic.List<(float, WantedHunt.Line)>();
            float busyUntil = -1f;
            for (int step = 0; step < seconds * 10; step++)
            {
                float t = step / 10f;
                events?.Invoke(radio, t);
                var l = radio.Next(t, t < busyUntil, halfHullFrom60 && t >= 60f, playerHurtFrom90 && t >= 90f);
                if (l == null) continue;
                said.Add((t, l.Value));
                busyUntil = t + 4f;
            }
            return said;
        }

        [Test]
        public void TheFightRadioIsNoSpam()
        {
            UnityEngine.Random.InitState(7);
            // a long fight with a big hit every second and an escort lost every 40 s
            var said = RadioFight(600f, (r, t) => { if (Math.Abs(t % 1f) < 0.05f) r.BigHit(t); if (Math.Abs(t % 40f) < 0.05f) r.EscortLost(t); }, true, true);
            Assert.That(said.Count, Is.InRange(3, WantedHunt.FightRadio.MaxLines), "a handful of lines, however long the fight");
            Assert.GreaterOrEqual(said[0].at, WantedHunt.FightRadio.FirstDelay, "not straight after the greeting");
            for (int i = 1; i < said.Count; i++)
                Assert.GreaterOrEqual(said[i].at - said[i - 1].at, WantedHunt.FightRadio.GapMin - 0.01f, "long pauses between lines");
            Assert.AreEqual(said.Count, said.Select(s => s.line).Distinct().Count(), "never the same line twice");
            Assert.LessOrEqual(said.Count(s => s.line == WantedHunt.Line.BigHit0 || s.line == WantedHunt.Line.BigHit1), WantedHunt.FightRadio.MaxBigHits);
            // a quiet fight: only taunts, the first after 20 s at the earliest
            var quiet = RadioFight(300f);
            Assert.That(quiet.Count, Is.InRange(1, WantedHunt.FightRadio.MaxTaunts));
            Assert.IsTrue(quiet.All(s => s.line >= WantedHunt.Line.Taunt0 && s.line <= WantedHunt.Line.Taunt2));
            Assert.GreaterOrEqual(quiet[0].at, WantedHunt.FightRadio.FirstTauntMin - 0.01f);
            // it never talks over other radio
            var radio = new WantedHunt.FightRadio();
            for (int step = 0; step < 3000; step++) Assert.IsNull(radio.Next(step / 10f, true, true, true));
        }

        [Test]
        public void TheNewTextsInEveryLanguage()
        {
            var keys = new[] { "wantedRework", "wantedReworkHelp", "wantedEscapes", "wantedRematch", "wantedEscapeTaunt", "wantedEscapeCharge", "wantedEscaped" }
                .Concat(Enumerable.Range(0, WantedHunt.Crimes.Length).Select(i => "huntCrime" + i))
                .Concat(Enumerable.Range(0, WantedHunt.Taunts.Length).Select(i => "huntTaunt" + i))
                .Concat(Enumerable.Range(0, WantedHunt.KeithRematchLines.Length).Select(i => "wantedKeithRematch" + i))
                .Concat(from WantedHunt.Personality p in Enum.GetValues(typeof(WantedHunt.Personality))
                        from WantedHunt.Line l in Enum.GetValues(typeof(WantedHunt.Line))
                        where p != WantedHunt.Personality.None && WantedHunt.English(p, l) != null
                        select WantedHunt.Key(p, l)).ToList();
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
