// WantedHuntFlightTests.cs
// The remake option "Reworked Most Wanted" in a real orbit (docs/notes/supernova.md "Reworked Most Wanted"): a made-up
// criminal (a Brute, tier 3) who got away from the player once waits at a quiet station. The lock's uncover brings Keith's
// line, the criminal's rematch greeting and Keith's word after it; no hit takes more than its tier's share of the hull; in
// the fight it talks now and then (never two of its lines within FightRadio.GapMin); badly hurt it says its escape line,
// Keith warns, and when the drive is charged it jumps away into the khador flash: gone, its escape counted, moved on.
// The radio lines are logged; screenshots go to the project's Temp folder (wanted_*.png).

using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.World;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    [Category("Smoke")]
    public class WantedHuntFlightTests : PlayModeTest
    {
        bool godBefore, reworkBefore;

        [SetUp]
        public void Keep() { godBefore = Cheats.GodMode; reworkBefore = Settings.WantedRework; }

        [TearDown]
        public void Restore() { Cheats.GodMode = godBefore; Settings.WantedRework = reworkBefore; Time.timeScale = 1f; }

        /// <summary>A station of a secure Terran system (Augmenta, security 3): no raiders while the test fights.</summary>
        static int QuietStation => Db.Stations.First(s => s.system == 19).index;

        static void Shot(string name)
        {
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Temp"));
            Directory.CreateDirectory(dir);
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, "wanted_" + name + ".png"));
        }

        /// <summary>Every radio line seen (showing or queued), once each, with the game time it was first seen.</summary>
        sealed class RadioLog
        {
            readonly HashSet<Traffic.Chatter> seen = new HashSet<Traffic.Chatter>();
            public readonly List<(float at, string speaker, string text)> Lines = new List<(float, string, string)>();

            public void Read(Traffic traffic)
            {
                var now = Get<Traffic.Chatter>(traffic, "chatter");
                var queued = Get<Queue<Traffic.Chatter>>(traffic, "chatterQueue").ToList();
                foreach (var c in queued.Prepend(now))
                    if (c != null && seen.Add(c))
                    {
                        Lines.Add((Time.time, c.speaker, c.text));
                        Debug.Log($"[radio {Time.time:F1}] {c.speaker}: {c.text}");
                    }
            }
        }

        IEnumerator Play(Traffic traffic, RadioLog log, float gameSeconds, System.Action each = null)
        {
            float end = Time.time + gameSeconds;
            while (Time.time < end) { each?.Invoke(); log.Read(traffic); yield return null; }
        }

        [UnityEngine.TestTools.UnityTest]
        public IEnumerator PlayerProjectilesDamageATerranWantedShip()
        {
            FreePlayAt(QuietStation);
            Settings.WantedRework = true;
            var h = WantedHunt.Make(Database.Load(), 0);
            h.race = 0; h.ship = 28; h.tier = 1; h.numWingmen = 0;
            Session.HuntedCriminals.Add(h);
            Session.ModWanted[h.key] = new WantedState { active = true, current = QuietStation,
                lastSeen = QuietStation, travelsTo = QuietStation };
            Session.LaunchedFromStation = true;
            yield return Load("Space");
            yield return WaitFor(() => Find<SpaceLevel>() != null && Find<SpaceLevel>().LaunchCameraOver
                && Find<SpaceLevel>().Traffic != null, 60f, "the wanted orbit");
            var space = Find<SpaceLevel>();
            Cheats.GodMode = true;
            var ship = space.Traffic.Ships.Find(s => s.Spec.wantedIndex >= 0);
            Assert.IsNotNull(ship);
            Assert.AreEqual(h.key, space.Database.Wanted[ship.Spec.wantedIndex].key);
            Assert.AreEqual(0, ship.Race);
            // Keep the real target and projectile/hit rules; stop AI movement and other ships' damage.
            foreach (var other in space.Traffic.Ships)
                if (other != ship) other.gameObject.SetActive(false);
            ship.enabled = false;
            space.Player.enabled = false;
            ship.transform.SetPositionAndRotation(space.Player.transform.position + space.Player.transform.forward * 300f,
                space.Player.transform.rotation);
            Physics.SyncTransforms();
            Assert.IsTrue(space.Weapons.Guns.Any(g => !g.isSecondary && g.damage > 0f), "a damaging primary is mounted");
            int playerDamage = 0;
            ship.Target.Damaged += (_, damage, byNpc) => { if (!byNpc) playerDamage += damage; };
            float before = ship.Hp.hull + ship.Hp.shield;
            try
            {
                space.Weapons.SetPrimaryHeld(true);
                yield return WaitFor(() => playerDamage > 0, 12f, "an actual player projectile hitting the wanted ship");
                Assert.GreaterOrEqual(ship.Target.lastPlayerWeapon, 0, "WeaponSystem identified the hitting weapon");
                Assert.Less(ship.Hp.hull + ship.Hp.shield, before, "the real hit reduces shield or hull");
            }
            finally { space.Weapons.SetPrimaryHeld(false); }
        }

        [UnityEngine.TestTools.UnityTest]
        public IEnumerator AReturningCriminalTalksFightsAndJumpsAway()
        {
            FreePlayAt(QuietStation);
            Settings.WantedRework = true;
            var h = WantedHunt.Make(Database.Load(), 0);
            h.crime = 0;          // a Brute (WantedHunt.CrimePersonality)
            h.tier = 3;
            h.numWingmen = 1;
            Session.HuntedCriminals.Add(h);
            Session.ModWanted[h.key] = new WantedState { active = true, current = QuietStation, lastSeen = QuietStation, travelsTo = QuietStation, escapes = 1 };
            Session.LaunchedFromStation = true;
            yield return Load("Space");
            yield return WaitFor(() => Find<SpaceLevel>() != null && Find<SpaceLevel>().LaunchCameraOver && Find<SpaceLevel>().Traffic != null, 60f, "the orbit");
            var space = Find<SpaceLevel>();
            var traffic = space.Traffic;
            Cheats.GodMode = true;
            var ship = traffic.Ships.Find(s => s.Spec.wantedIndex >= 0);
            Assert.IsNotNull(ship, "the criminal in its orbit");
            var w = space.Database.Wanted[ship.Spec.wantedIndex];
            Assert.AreEqual(h.key, w.key);
            Assert.AreEqual(WantedHunt.Personality.Brute, WantedHunt.PersonalityOf(w));
            int tier = WantedHunt.Tier(space.Database, w);
            Assert.AreEqual(4, tier, "tier 3, +1 for its escape");
            Assert.Greater(ship.Hp.maxShield, 0, "a shield");
            Assert.AreEqual(1 + WantedHunt.ExtraEscorts(tier), traffic.Ships.Count(s => s.Spec.wantedEscortOf == w.index), "its escorts");
            var log = new RadioLog();

            // the lock's uncover: Keith, the Brute's rematch greeting, Keith's word after it
            Invoke(traffic, "UncoverWanted");
            yield return Play(traffic, log, 1f);
            var brute = new[] { WantedHunt.Line.Rematch0, WantedHunt.Line.Rematch1 }.Select(l => WantedHunt.Say(w, l)).ToList();
            Assert.IsTrue(log.Lines.Any(l => l.speaker == w.name && brute.Contains(l.text)), "its rematch greeting");
            Assert.IsTrue(log.Lines.Any(l => WantedHunt.KeithRematchLines.Select((_, i) => Localization.Extra("wantedKeithRematch" + i, WantedHunt.KeithRematchLines[i])).Contains(l.text)),
                          "Keith's word after it");
            ship.transform.SetPositionAndRotation(space.Player.transform.position + space.Player.transform.forward * 120f, space.Player.transform.rotation);
            yield return Run(0.3f);
            Shot("uncovered");

            // no hit takes more than its tier's share of the hull (the shield first)
            float before = ship.Hp.hull + ship.Hp.shield;
            ship.Target.Damage(1e7f);
            float lost = before - (ship.Hp.hull + ship.Hp.shield);
            Assert.LessOrEqual(lost, ship.Hp.maxHull * WantedHunt.HitCap(tier) + 1f, "the hit cap");
            Assert.IsTrue(ship.Target.Alive, "one shot doesn't end it");

            // the fight, 4x: a hit every 2 s down to 40 % of its hull, it talks now and then
            Time.timeScale = 4f;
            float nextHit = Time.time;
            yield return Play(traffic, log, 70f, () =>
            {
                if (Time.time < nextHit || ship.Hp.hull <= ship.Hp.maxHull * 0.4f) return;
                nextHit = Time.time + 2f;
                ship.Target.Damage(ship.Hp.maxHull * 0.1f);
            });
            var fight = log.Lines.Where(l => l.speaker == w.name && !brute.Contains(l.text)).ToList();
            Assert.That(fight.Count, Is.InRange(1, WantedHunt.FightRadio.MaxLines), "it talks in the fight, a little");
            for (int i = 1; i < fight.Count; i++)
                Assert.GreaterOrEqual(fight[i].at - fight[i - 1].at, WantedHunt.FightRadio.GapMin - 0.5f, "long pauses");

            // badly hurt: its escape line and Keith's warning, then the jump into the flash
            while (ship.Hp.hull > ship.Hp.maxHull * 0.1f) ship.Target.Damage(ship.Hp.maxHull * 0.05f);
            Time.timeScale = 1f;
            yield return Play(traffic, log, 1f);
            Assert.IsTrue(log.Lines.Any(l => l.speaker == w.name && l.text == WantedHunt.Say(w, WantedHunt.Line.Escape)), "its escape line");
            Assert.IsTrue(log.Lines.Any(l => l.text == WantedHunt.EscapeWarning), "Keith's warning");
            float escapeAt = Get<float>(traffic, "wantedEscapeAt");
            Assert.Greater(escapeAt, Time.time, "the drive charging");
            Time.timeScale = 4f;
            yield return Play(traffic, log, escapeAt - Time.time - 1f);
            Time.timeScale = 1f;
            var p = space.Player.transform;
            ship.transform.SetPositionAndRotation(p.position + p.forward * 160f + p.right * 30f, Quaternion.LookRotation(p.right, p.up));
            yield return Play(traffic, log, 1.25f, () => { if (ship.Current == NpcShip.State.Fly) ship.transform.position = p.position + p.forward * 160f + p.right * 30f; });
            Shot("jump");
            yield return Play(traffic, log, 3f);
            Assert.IsTrue(ship.Gone, "jumped away");
            var st = WantedBoard.State(space.Database, w.index);
            Assert.AreEqual(2, st.escapes, "its escape counted");
            Assert.IsFalse(st.terminated, "no kill");
            Assert.AreNotEqual(QuietStation, st.current, "moved on");
            Debug.Log("[radio] " + string.Join(" | ", log.Lines.Select(l => $"{l.at:F0}s {l.speaker}: {l.text}")));
        }
    }
}
