// TractorFullHoldTests.cs
// Feature: CLAUDE.md "NPCs and combat" > the tractor beam (CombatRadar.Capture, #176). Expected behaviour (the remake
// defines it; the original lost the crate and its loot): a crate tractored in while the hold is full stays in space with
// its loot, let go of ("Cargo hold is full.", 322), is not locked again while it stays in the box, and costs no standing;
// with room for only part of it (5 t free, 10 t in the crate) the 5 t go in the hold and the other 5 t stay in the crate.
// #329: a blueprint stolen from a living ship is learnt and leaves that ship, so the beam doesn't steal it again for ever.

using System.Collections.Generic;
using System.Reflection;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine.TestTools;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class TractorFullHoldTests : SandboxTest
    {
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        readonly List<GameObject> made = new List<GameObject>();

        [TearDown]
        public void CleanUp()
        {
            foreach (var go in made)
            {
                if (go == null) continue;
                if (go.TryGetComponent<Crate>(out var crate)) Crate.All.Remove(crate);
                Object.DestroyImmediate(go);
            }
            made.Clear();
        }

        static int CargoItem(Database db) => db.Items.Find(i => i.TypeId != 1 && !i.modded).index;   // not a launcher's missiles

        /// <summary>A radar as the flight level's (its database and beam sound), its HUD messages into 'messages'.</summary>
        CombatRadar Radar(Database db, List<string> messages)
        {
            var go = new GameObject("radar");
            made.Add(go);
            var radar = go.AddComponent<CombatRadar>();
            typeof(CombatRadar).GetField("db", Private).SetValue(radar, db);
            typeof(CombatRadar).GetField("beamLoop", Private).SetValue(radar, go.AddComponent<AudioSource>());
            radar.Message += (text, colour, kind) => messages.Add(text);
            return radar;
        }

        Crate PulledCrate(int item, int amount)
        {
            var go = new GameObject("crate");
            made.Add(go);
            var crate = go.AddComponent<Crate>();
            crate.loot.Add(new ItemStack(item, amount));
            crate.pulled = true;
            return crate;
        }

        static void Capture(CombatRadar radar, Crate crate) =>
            typeof(CombatRadar).GetMethod("Capture", Private).Invoke(radar, new object[] { crate });

        CombatRadar RangeRadar(Database db, List<string> messages, int mode, int count = 1)
        {
            var radar = Radar(db, messages);
            var go = radar.gameObject;
            typeof(CombatRadar).GetProperty(nameof(CombatRadar.HasScanner)).SetValue(radar, true);
            typeof(CombatRadar).GetField("nav", Private).SetValue(radar, go.AddComponent<Navigation>());
            typeof(CombatRadar).GetField("health", Private).SetValue(radar, go.AddComponent<PlayerHealth>());
            typeof(CombatRadar).GetField("tractorItem", Private).SetValue(radar, 68);
            typeof(CombatRadar).GetField("tractorMode", Private).SetValue(radar, mode);
            typeof(CombatRadar).GetField("tractorLockMs", Private).SetValue(radar, 1000);
            typeof(CombatRadar).GetField("tractorTargets", Private).SetValue(radar, count);
            typeof(CombatRadar).GetField("tractorRangeSquared", Private).SetValue(radar, 100f * 100f);

            var view = new GameObject("tractor test camera");
            made.Add(view);
            view.tag = "MainCamera";
            view.transform.position = Vector3.back * 10f;
            view.AddComponent<Camera>();
            return radar;
        }

        Crate WaitingCrate(Database db, float distance)
        {
            var crate = PulledCrate(CargoItem(db), 1);
            crate.pulled = false;
            crate.transform.position = Vector3.forward * distance;
            // EditMode does not run Crate.OnEnable.
            if (!Crate.All.Contains(crate)) Crate.All.Add(crate);
            return crate;
        }

        static void Scan(CombatRadar radar, float elapsedMs) =>
            typeof(CombatRadar).GetMethod("UpdateRadar", Private).Invoke(radar, new object[] { elapsedMs });

        [Test]
        public void ManualScanDropsItsLockAndWarnsOnceWhenCargoLeavesRange()
        {
            var db = Database.Shared;
            var messages = new List<string>();
            var radar = RangeRadar(db, messages, 0);
            var crate = WaitingCrate(db, 90f);

            Scan(radar, 600f);
            Assert.AreSame(crate, radar.CrateCandidate);
            Assert.GreaterOrEqual(radar.LockFrame, 0);

            crate.transform.position = Vector3.forward * 110f;
            Scan(radar, 500f);
            Scan(radar, 500f);
            Assert.IsNull(radar.CrateCandidate);
            Assert.AreEqual(-1, radar.LockFrame);
            Assert.IsFalse(crate.pulled);
            Assert.That(messages, Is.EqualTo(new[] { Localization.Extra("tractorCargoTooFar", "Cargo is too far.") }));

            crate.transform.position = Vector3.forward * 90f;
            Scan(radar, 600f);
            Assert.IsFalse(crate.pulled, "the old lock progress was dropped");
            Scan(radar, 401f);
            Assert.AreSame(crate, radar.Salvaging);
        }

        [TestCase(1)]
        [TestCase(2)]
        public void AutomaticBeamSilentlySkipsDistantCargo(int mode)
        {
            var db = Database.Shared;
            var messages = new List<string>();
            var radar = RangeRadar(db, messages, mode);
            var crate = WaitingCrate(db, 110f);

            Scan(radar, 1200f);
            Assert.IsNull(radar.Salvaging);
            Assert.IsFalse(crate.pulled);
            Assert.IsEmpty(messages);

            crate.transform.position = Vector3.forward * 90f;
            Scan(radar, 0f);
            Assert.AreSame(crate, radar.Salvaging);
            Assert.IsEmpty(messages);
        }

        [Test]
        public void ExtraBeamUsesTheSameRangeAsTheMainBeam()
        {
            var db = Database.Shared;
            var messages = new List<string>();
            var radar = RangeRadar(db, messages, 2, count: 2);
            var near = WaitingCrate(db, 90f);
            var far = WaitingCrate(db, 110f);

            Scan(radar, 0f);
            Assert.IsTrue(near.pulled);
            Assert.IsFalse(far.pulled);

            far.transform.position = Vector3.forward * 95f;
            Scan(radar, 0f);
            Assert.IsTrue(far.pulled);
            Assert.IsEmpty(messages);
        }

        [Test]
        public void ACrateStaysInSpaceWhenTheHoldIsFull()
        {
            var db = Database.Shared;
            int item = CargoItem(db);
            Session.Cargo.Add(new ItemStack(item, Shop.FreeCargo(db)));
            Assert.AreEqual(0, Shop.FreeCargo(db), "the hold is full");
            int cargo = Shop.CargoLoad();
            var messages = new List<string>();
            var radar = Radar(db, messages);
            var crate = PulledCrate(item, 5);
            var standing = (int[])Session.Standing.Clone();

            Capture(radar, crate);
            Assert.IsTrue(crate != null, "the crate stays");
            Assert.AreEqual(5, crate.loot[0].amount, "with all its loot");
            Assert.IsFalse(crate.pulled, "let go of");
            Assert.AreEqual(cargo, Shop.CargoLoad(), "nothing went in the hold");
            Assert.AreEqual(new[] { Localization.Get(322) }, messages.ToArray());
            CollectionAssert.Contains((HashSet<Crate>)typeof(CombatRadar).GetField("refusedCrates", Private).GetValue(radar), crate, "not locked again at once");
            Assert.AreEqual(standing, Session.Standing, "no standing lost for it");
        }

        [Test]
        public void AStolenBlueprintLeavesTheShip()
        {
            var db = Database.Shared;
            int product = GoF2Remake.Modding.ModContent.ItemIndexOf("gof2:khador_slipstream");   // a base blueprint
            Assert.IsNotNull(GoF2Remake.Modding.ModBlueprints.Of(product));
            var radar = Radar(db, new List<string>());
            var crate = PulledCrate(product, 1);
            var ship = crate.gameObject.AddComponent<Target>();
            int stolen = 0;
            ship.RemoteSteal = (item, amount) => { if (item == product) stolen += amount; };
            crate.stolenFromRemote = ship;

            LogAssert.Expect(LogType.Error, new Regex("Destroy may not be called from edit mode"));   // the captured crate goes
            Capture(radar, crate);
            Assert.IsTrue(Blueprints.IsUnlocked(product), "learnt");
            Assert.AreEqual(1, stolen, "and taken off the ship");
        }

        [Test]
        public void WhatDoesntFitStaysInTheCrate()
        {
            var db = Database.Shared;
            int item = CargoItem(db);
            Session.Cargo.Add(new ItemStack(item, Shop.FreeCargo(db) - 5));
            Assert.AreEqual(5, Shop.FreeCargo(db), "5 t free");
            var messages = new List<string>();
            var radar = Radar(db, messages);
            var crate = PulledCrate(item, 10);

            Capture(radar, crate);
            Assert.AreEqual(0, Shop.FreeCargo(db), "5 t went in the hold");
            Assert.IsTrue(crate != null, "the crate stays");
            Assert.AreEqual(5, crate.loot[0].amount, "with the other 5 t");
            Assert.IsFalse(crate.pulled);
            Assert.AreEqual(Localization.Get(322), messages[messages.Count - 1], "the hold is full");
        }
    }
}
