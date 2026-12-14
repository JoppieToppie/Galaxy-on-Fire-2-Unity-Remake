// FactionBountiesTests.cs
// Feature: docs/notes/multiplayer-progression.md "Faction bounties" (Data.FactionBounties): a race posts a bounty on a
// pilot at standing -71 or below with 10 of its ships destroyed, sized by both; paid once to a killer who isn't the
// target, their squadmate, the race's enemy or the same killer within a day; lapses after 2 h or above standing -50.

using System.Collections.Generic;
using GoF2Remake.Data;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    public class FactionBountiesTests
    {
        const int Terran = 0, Vossk = 1, Pirate = 8;

        static FactionBounties Wanted(string target, int race, int kills, Dictionary<string, int> standing)
        {
            var f = new FactionBounties();
            for (int i = 0; i < kills; i++) f.NoteKill(target, "Ace", race);
            f.Update(0, (t, r) => standing.TryGetValue(t, out int s) ? s : (int?)null);
            return f;
        }

        [Test]
        public void PostedOnlyWithBadStandingAndEnoughKills()
        {
            var bad = new Dictionary<string, int> { ["a"] = -80 };
            Assert.IsEmpty(Wanted("a", Terran, FactionBounties.MinKills - 1, bad).Active, "too few kills");
            Assert.IsEmpty(Wanted("a", Terran, FactionBounties.MinKills, new Dictionary<string, int> { ["a"] = -70 }).Active, "standing above the line");
            Assert.IsEmpty(Wanted("a", Terran, FactionBounties.MinKills, new Dictionary<string, int>()).Active, "offline: nothing posted");
            Assert.IsEmpty(Wanted("a", Pirate, 50, bad).Active, "pirates post no bounties");
            var f = Wanted("a", Terran, FactionBounties.MinKills, bad);
            Assert.AreEqual(1, f.Active.Count);
            Assert.AreEqual(Terran, f.Active[0].race);
            Assert.AreEqual("Ace", f.Active[0].name);
            Assert.AreEqual(FactionBounties.Lifetime, f.Active[0].end);
            Assert.AreEqual(0, f.Kills("a", Terran), "the kills start again for the next bounty");
        }

        [Test]
        public void TheSizeGrowsWithKillsAndStanding()
        {
            Assert.AreEqual(FactionBounties.BaseBounty + 10 * FactionBounties.PerKill, FactionBounties.Size(-71, 10));
            Assert.AreEqual(FactionBounties.BaseBounty + 10 * FactionBounties.PerKill + 29 * FactionBounties.PerPoint, FactionBounties.Size(-100, 10));
            Assert.AreEqual(FactionBounties.MaxBounty, FactionBounties.Size(-100, 10000), "capped");
            var f = Wanted("a", Terran, 10, new Dictionary<string, int> { ["a"] = -100 });
            long before = f.Active[0].credits;
            f.NoteKill("a", "Ace", Terran);
            Assert.AreEqual(before + FactionBounties.PerKill, f.Active[0].credits, "a running bounty grows with each kill");
        }

        [Test]
        public void LapsesAfterItsTimeOrWhenStandingRecovers()
        {
            var standing = new Dictionary<string, int> { ["a"] = -90 };
            int? Of(string t, int r) => standing.TryGetValue(t, out int s) ? s : (int?)null;
            var f = Wanted("a", Terran, 10, standing);
            standing["a"] = -60;
            Assert.IsEmpty(f.Update(10, Of), "between the lines: kept");
            standing["a"] = -40;
            var c = f.Update(20, Of);
            Assert.AreEqual(FactionBounties.Change.Recovered, c[0].change);
            Assert.IsEmpty(f.Active);

            standing["a"] = -90;
            f = Wanted("a", Terran, 10, standing);
            standing.Remove("a");   // offline: the clock runs on
            Assert.IsEmpty(f.Update(FactionBounties.Lifetime - 1, Of));
            c = f.Update(FactionBounties.Lifetime, Of);
            Assert.AreEqual(FactionBounties.Change.Expired, c[0].change);
            Assert.IsEmpty(f.Active);
        }

        [Test]
        public void PaidOnceToAFairKiller()
        {
            var f = Wanted("a", Terran, 10, new Dictionary<string, int> { ["a"] = -90 });
            var paid = f.Claim("a", "b", false, r => 0, 100, out var why);
            Assert.AreEqual(FactionBounties.Refusal.None, why);
            Assert.AreEqual(1, paid.Count);
            Assert.IsEmpty(f.Active, "cleared when paid");
            Assert.IsEmpty(f.Claim("a", "c", false, r => 0, 101, out why));
            Assert.AreEqual(FactionBounties.Refusal.NoBounty, why);
        }

        [Test]
        public void NoSelfFarming()
        {
            var standing = new Dictionary<string, int> { ["a"] = -90 };
            var f = Wanted("a", Terran, 10, standing);
            Assert.IsEmpty(f.Claim("a", "a", false, r => 0, 1, out var why));
            Assert.AreEqual(FactionBounties.Refusal.Self, why);
            Assert.IsEmpty(f.Claim("a", "b", true, r => 0, 1, out why));
            Assert.AreEqual(FactionBounties.Refusal.Squadmate, why);
            Assert.IsEmpty(f.Claim("a", "b", false, r => -71, 1, out why));
            Assert.AreEqual(FactionBounties.Refusal.KillerEnemy, why, "the race doesn't pay its enemies");
            Assert.AreEqual(1, f.Active.Count, "still on their head");

            // The same killer can't collect on the same target again within a day (two friends taking turns).
            Assert.AreEqual(1, f.Claim("a", "b", false, r => 0, 1, out _).Count);
            for (int i = 0; i < 10; i++) f.NoteKill("a", "Ace", Terran);
            f.Update(2, (t, r) => standing[t]);
            Assert.IsEmpty(f.Claim("a", "b", false, r => 0, 3, out why));
            Assert.AreEqual(FactionBounties.Refusal.Cooldown, why);
            Assert.AreEqual(1, f.Claim("a", "c", false, r => 0, 3, out _).Count, "anyone else may");
            for (int i = 0; i < 10; i++) f.NoteKill("a", "Ace", Terran);
            f.Update(FactionBounties.PairCooldown, (t, r) => standing[t]);   // still live when the cooldown ends
            Assert.AreEqual(1, f.Claim("a", "b", false, r => 0, 1 + FactionBounties.PairCooldown, out _).Count, "after a day again");
        }

        [Test]
        public void OffIsVanilla()
        {
            // The session rule off: nothing counted, posted or paid; a posted bounty is dropped without a notice.
            var f = new FactionBounties { On = false };
            for (int i = 0; i < 20; i++) f.NoteKill("a", "Ace", Terran);
            Assert.AreEqual(0, f.Kills("a", Terran), "no tracking");
            Assert.IsEmpty(f.Update(0, (t, r) => -100), "no notices");
            Assert.IsEmpty(f.Active, "nothing posted, nothing published");

            f = Wanted("a", Terran, 10, new Dictionary<string, int> { ["a"] = -90 });
            Assert.AreEqual(1, f.Active.Count);
            for (int i = 0; i < 10; i++) f.NoteKill("b", "Bee", Terran);
            Assert.AreEqual(10, f.Kills("b", Terran));
            f.On = false;
            Assert.IsEmpty(f.Claim("a", "b", false, r => 0, 1, out var why), "no payout");
            Assert.AreEqual(FactionBounties.Refusal.NoBounty, why, "no refusal notice either");
            Assert.IsEmpty(f.Update(2, (t, r) => -90), "dropped silently");
            Assert.IsEmpty(f.Active);
            f.On = true;
            Assert.AreEqual(0, f.Kills("b", Terran));
            Assert.IsEmpty(f.Update(3, (t, r) => -90), "the kills counted before were dropped too");
        }

        [Test]
        public void EachRacePaysItsOwn()
        {
            var f = new FactionBounties();
            for (int i = 0; i < 10; i++) { f.NoteKill("a", "Ace", Terran); f.NoteKill("a", "Ace", Vossk); }
            f.Update(0, (t, r) => -90);
            Assert.AreEqual(2, f.Active.Count);
            // A killer the Vossk count as an enemy collects only the Terran one.
            var paid = f.Claim("a", "b", false, r => r == Vossk ? -100 : 0, 1, out _);
            Assert.AreEqual(1, paid.Count);
            Assert.AreEqual(Terran, paid[0].race);
            Assert.AreEqual(Vossk, f.Active[0].race);
        }
    }
}
