// RecaptureFlightTests.cs
// The freelance Recapture mission in a real orbit (docs/notes/bar-and-freelance.md "Recapture missions"): taken through the
// Debug page's rule (Recapture.DebugTake) and launched into, the orbit holds the hijacked capital ship with its turrets
// and pirate escorts, all hostile; the briefing comes; with every turret shot down the hull turns neutral, its crew
// radios and the mission pays; destroying the hull instead fails it, and so does leaving the orbit first. The mission's
// dialogs are answered at once (FreelanceOrbit.MessageRequested swapped for a recorder). Screenshots: Temp/recapture_*.png.

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.World;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    [Category("Smoke")]
    public class RecaptureFlightTests : PlayModeTest
    {
        bool godBefore, capitalBefore;

        [SetUp] public void Keep() { godBefore = Cheats.GodMode; capitalBefore = Settings.CapitalShips; }

        [TearDown]
        public void Restore()
        {
            Cheats.GodMode = godBefore;
            if (Settings.CapitalShips != capitalBefore) Settings.CapitalShips = capitalBefore;
            Time.timeScale = 1f;
        }

        /// <summary>A station of a secure Terran system (Augmenta): no raiders.</summary>
        static int QuietStation => Db.Stations.First(s => s.system == 19).index;

        static void Shot(string name)
        {
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Temp"));
            Directory.CreateDirectory(dir);
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, "recapture_" + name + ".png"));
        }

        readonly List<string> dialogs = new List<string>();
        SpaceLevel space;
        FreelanceOrbit orbit;
        NpcShip host;
        List<NpcShip> turrets;

        IEnumerator Launch(int kind)
        {
            FreePlayAt(QuietStation);
            Settings.CapitalShips = true;
            Recapture.DebugTake(QuietStation, kind);
            Session.LaunchedFromStation = true;
            yield return Load("Space");
            // (the dialogs answered from the start: the briefing comes 5 s into the level, before the launch camera ends)
            yield return WaitFor(() => Find<FreelanceOrbit>() != null, 60f, "the mission orbit");
            orbit = Find<FreelanceOrbit>();
            Assert.AreEqual(MissionType.Recapture, orbit.Type);
            dialogs.Clear();
            typeof(FreelanceOrbit).GetField("MessageRequested", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(orbit, (Action<string, string, int[], string, Action>)((text, name, portrait, voice, closed) => { dialogs.Add(text); Debug.Log("[dialog] " + text); closed(); }));
            yield return WaitFor(() => Find<SpaceLevel>() != null && Find<SpaceLevel>().LaunchCameraOver, 60f, "the launch");
            space = Find<SpaceLevel>();
            Cheats.GodMode = true;
            host = space.Traffic.Ships.Find(s => s.Spec.capital == kind);
            Assert.IsNotNull(host, "the hijacked ship");
            turrets = space.Traffic.Ships.FindAll(s => s.IsTurret && s.Spec.capitalHost == host.Spec);
            yield return Run(0.5f);
        }

        [UnityEngine.TestTools.UnityTest]
        public IEnumerator EveryTurretDownRecapturesTheShip()
        {
            yield return Launch(Recapture.Battleship);
            Assert.AreEqual(7, turrets.Count, "the battleship's turrets");
            Assert.AreEqual(Standing.Pirate, host.Race);
            Assert.IsTrue(host.Target.hostileToPlayer, "held by pirates");
            Assert.IsTrue(turrets.All(t => t.Target.hostileToPlayer));
            var escorts = space.Traffic.Ships.FindAll(s => s.Spec.capitalHost == host.Spec && !s.IsTurret);
            Assert.That(escorts.Count, Is.GreaterThan(0), "pirate escorts");
            Assert.IsTrue(escorts.All(e => e.Race == Standing.Pirate && e.Target.hostileToPlayer));

            var p = space.Player.transform;
            p.LookAt(host.transform.position);
            p.position = host.transform.position - p.forward * 260f;
            yield return Run(0.5f);
            Shot("hijacked");

            yield return WaitFor(() => dialogs.Count >= 1, 20f, "the briefing");
            StringAssert.Contains(Recapture.ShipName(Recapture.Battleship), dialogs[0]);

            long credits = Session.Credits;
            for (int i = 0; i < turrets.Count - 1; i++) turrets[i].Target.Damage(1e7f);
            yield return Run(3f);
            Assert.IsTrue(Freelance.Active, "one turret still up");
            turrets[turrets.Count - 1].Target.Damage(1e7f);
            yield return WaitFor(() => !Freelance.Active, 20f, "the success");
            Assert.AreEqual(2, dialogs.Count, "the briefing and the success");
            Assert.Greater(Session.Credits, credits, "paid");
            Assert.IsTrue(host.Target.Alive, "the hull stands");
            Assert.AreEqual(0, host.Race, "the Terrans' again");
            yield return Run(0.5f);
            Assert.IsFalse(host.Target.hostileToPlayer, "neutral once recaptured");
            var chatter = Get<Traffic.Chatter>(space.Traffic, "chatter");
            var queued = Get<Queue<Traffic.Chatter>>(space.Traffic, "chatterQueue").ToList();
            Assert.IsTrue(queued.Prepend(chatter).Any(c => c != null && c.text == Recapture.RadioLine(Recapture.Battleship)), "the crew's radio line");
            yield return Run(1.5f);
            Shot("recaptured");
        }

        [UnityEngine.TestTools.UnityTest]
        public IEnumerator DestroyingTheHullFailsIt()
        {
            yield return Launch(Recapture.Carrier);
            Assert.AreEqual(8, turrets.Count, "the carrier's turrets");
            yield return WaitFor(() => dialogs.Count >= 1, 20f, "the briefing");
            long credits = Session.Credits;
            host.Target.Damage(1e9f);
            yield return WaitFor(() => !Freelance.Active, 30f, "the failure");
            Assert.AreEqual(2, dialogs.Count, "the briefing and the failure");
            StringAssert.EndsWith("\n\n" + Localization.Get(392), dialogs[1], "the failure dialog");
            Assert.AreEqual(credits, Session.Credits, "nothing paid");
        }

        [UnityEngine.TestTools.UnityTest]
        public IEnumerator LeavingTheOrbitFailsIt()
        {
            yield return Launch(Recapture.Vossk);
            Assert.AreEqual(5, turrets.Count, "the Vossk battleship's turrets");
            Assert.IsFalse(Freelance.BlocksTravel(QuietStation), "free to leave");
            var m = Freelance.Mission;
            long credits = Session.Credits;
            space.Dock();
            yield return WaitFor(() => Find<StationLevel>() != null, 60f, "docked");
            yield return Run(2f);
            Assert.IsTrue(m.failed, "left with turrets up");
            Assert.AreEqual(credits, Session.Credits, "nothing paid");
            Shot("left");
        }
    }
}
