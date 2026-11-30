// ContactsTests.cs
// Feature: docs/notes/multiplayer-progression.md "Contacts" and "Money sinks": reputation with the bar missions' contacts
// (six levels at 0 / 100 / 260 / 500 / 850 / 1400 points, saved, a mission's default gain 40 + 20 x its level, the reward
// bonus 5 % a level); the difficulty estimate against the pilot's level and squad; a named speaker's face the same every
// time; and the credit sinks of the career: simulator training (five a day, mastery) and investing in a contact (once a
// day each, reputation).

using System;
using GoF2Remake.Data;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class ContactsTests : SandboxTest
    {
        Func<bool> active;

        [SetUp]
        public void InSession() { active = NetSession.ActiveProvider; NetSession.ActiveProvider = () => true; Career.Reset(); }

        [TearDown]
        public void OutOfSession() { NetSession.ActiveProvider = active; Career.Reset(); }

        [Test]
        public void ReputationLevels()
        {
            Assert.AreEqual(0, Contacts.Level("vance"));
            Contacts.Add("Vance", 99);
            Assert.AreEqual(0, Contacts.Level("vance"));
            Contacts.Add("vance", 1);
            Assert.AreEqual(1, Contacts.Level("VANCE"), "ids ignore case");
            Contacts.Add("vance", 5000);
            Assert.AreEqual(Contacts.MaxLevel, Contacts.Level("vance"));
            Assert.AreEqual(-1, Contacts.NextAt("vance"));
            Assert.AreEqual(40, Contacts.DefaultGain(0));
            Assert.AreEqual(140, Contacts.DefaultGain(5));
            Assert.AreEqual(0.25, Contacts.BonusFactor("vance"), 1e-9);
        }

        [Test]
        public void ReputationIsSaved()
        {
            Contacts.Add("kroll", 300);
            var json = JsonUtility.ToJson(new SaveData { contactRep = Contacts.Save() });
            Session.ContactRep.Clear();
            Contacts.Load(JsonUtility.FromJson<SaveData>(json).contactRep);
            Assert.AreEqual(300, Contacts.Points("kroll"));
            Assert.AreEqual(2, Contacts.Level("kroll"));
        }

        [Test]
        public void TheDifficultyEstimate()
        {
            Assert.IsTrue(Contacts.DifficultyText(5, 1).StartsWith("★★★★★"));
            Assert.IsTrue(Contacts.DifficultyText(1, 1).StartsWith("★☆☆☆☆"));
            string alone = Contacts.DifficultyText(2, 1), squad = Contacts.DifficultyText(2, 4);
            Assert.AreNotEqual(alone, squad, "a squad makes it easier");
        }

        [Test]
        public void ANamedSpeakerKeepsOneFace()
        {
            Assert.AreEqual(Contacts.StableHash("terran female Commander Rhea Vance"), Contacts.StableHash("Terran Female Commander Rhea Vance"));
            Assert.AreNotEqual(Contacts.StableHash("a"), Contacts.StableHash("b"));
            var a = Career.MakeFace(new System.Random(Contacts.StableHash("pirate male Vargo Ruz")), 8, true);
            var b = Career.MakeFace(new System.Random(Contacts.StableHash("pirate male Vargo Ruz")), 8, true);
            CollectionAssert.AreEqual(a, b);
        }

        [Test]
        public void SimulatorTrainingIsACreditSink()
        {
            Session.ShipIndex = 3;
            Session.Credits = 10000000;
            long cost = Career.TrainingCost(3);
            Assert.IsTrue(Career.Train(3));
            Assert.AreEqual(10000000 - cost, Session.Credits);
            Assert.AreEqual(Career.TrainingMastery, Career.MasteryXp(3));
            for (int i = 1; i < Career.TrainingPerDay; i++) Assert.IsTrue(Career.Train(3));
            Assert.IsFalse(Career.Train(3), "five a day");
            Assert.AreEqual(0, Career.TrainingLeft);
        }

        [Test]
        public void OrdinaryJobsSpreadTheWordAndShortenTheBreather()
        {
            Contacts.WordGetsAround();
            Assert.AreEqual(0, Contacts.Points("vance"), "contacts not met yet hear nothing");
            Contacts.Add("vance", 10);
            Contacts.StartBreather("vance");
            double busy = Contacts.BusyFor("vance");
            Assert.That(busy, Is.InRange(Contacts.BusyMinutes * 60 - 5, Contacts.BusyMinutes * 60 + 1));
            Contacts.WordGetsAround();
            Assert.AreEqual(10 + Contacts.WordGain, Contacts.Points("vance"));
            Assert.That(Contacts.BusyFor("vance"), Is.InRange(busy - Contacts.ShortenMinutes * 60 - 2, busy - Contacts.ShortenMinutes * 60 + 2));
            Contacts.WordGetsAround(); Contacts.WordGetsAround();
            Assert.AreEqual(0, Contacts.BusyFor("vance"), "three ordinary jobs end a breather");
            var saved = Contacts.Save();
            Contacts.StartBreather("kroll");
            Contacts.Load(Contacts.Save());
            Assert.Greater(Contacts.BusyFor("kroll"), 0, "the breather is saved");
        }

        [Test]
        public void TheJobBoardChanges()
        {
            var pool = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, int>>();
            for (int i = 0; i < 6; i++) pool.Add(new System.Collections.Generic.KeyValuePair<string, int>("job" + i, i % 3));
            var board = Contacts.Board("oyuun", pool, new System.Random(1));
            Assert.AreEqual(3, board.Count, "three jobs at a time");
            CollectionAssert.AllItemsAreUnique(board);
            Assert.AreEqual(board, Contacts.Board("oyuun", pool, new System.Random(2)), "the same until a job is taken or expires");
            string taken = board[0];
            Contacts.Take("oyuun", taken);
            var after = Contacts.Board("oyuun", pool, new System.Random(3));
            Assert.AreEqual(3, after.Count, "a new job fills the place");
            CollectionAssert.DoesNotContain(after, taken, "the job just taken doesn't come straight back");
            // Expired jobs go.
            var b = Session.ContactBoards["oyuun"];
            b[0] = new System.Collections.Generic.KeyValuePair<string, double>(b[0].Key, 1);
            string expired = b[0].Key;
            CollectionAssert.DoesNotContain(Contacts.Board("oyuun", pool, new System.Random(4)), expired);
            // A job no longer in the pool (not unlocked, not offered) goes too.
            pool.RemoveAll(p => p.Key == after[1]);
            CollectionAssert.DoesNotContain(Contacts.Board("oyuun", pool, new System.Random(5)), after[1]);
            Contacts.Add("oyuun", 600);
            Assert.AreEqual(4, Contacts.BoardSize("oyuun"), "a valued contact has more work");
        }

        [Test]
        public void ContactsSpeakTheGamesLanguage()
        {
            var english = Contacts.InfoOf("vance");
            Assert.IsNotNull(english);
            Assert.AreEqual("", english.lang);
            CollectionAssert.Contains(Contacts.Names.Keys, "oyuun", "every contact listed before any was asked for");
            using (new DataUiTestKit.TextLanguage("de"))
            {
                var german = Contacts.InfoOf("vance");
                Assert.AreEqual("de", german.lang, "the German copy");
                Assert.AreNotEqual(english.bio, german.bio);
                Assert.AreEqual(6, german.greetings.Count);
            }
            Assert.AreEqual("", Contacts.InfoOf("vance").lang, "English again");
        }

        [Test]
        public void InvestingInAContactIsACreditSink()
        {
            Session.Credits = 1000000;
            Assert.AreEqual(250000, Career.InvestCost("hask"));
            Assert.IsTrue(Career.Invest("hask"));
            Assert.AreEqual(750000, Session.Credits);
            Assert.AreEqual(Career.InvestRep, Contacts.Points("hask"));
            Assert.IsFalse(Career.Invest("hask"), "once a day each");
            Assert.IsTrue(Career.Invest("petrak"));
        }
    }
}
