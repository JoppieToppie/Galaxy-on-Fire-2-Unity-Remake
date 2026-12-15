// MultiplayerSessionTests.cs
// A local multiplayer session runs: hosting (NetGame.StartHost on the local network) docks at Dis with the hangar's
// network side (NetHangar), launching builds the shared orbit (NetOrbit, the layer hooks SpaceHooks.SharedOrbit / Peers),
// docking back works, and the session shuts down cleanly (CLAUDE.md "Multiplayer").

using System.Collections;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Multiplayer;
using GoF2Remake.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GoF2Remake.Tests
{
    [Category("Smoke")]
    public class MultiplayerSessionTests : PlayModeTest
    {
        string savedName;
        bool hadName;

        [SetUp]
        public void LocalHostSettings()
        {
            hadName = PlayerPrefs.HasKey("mp_name");
            savedName = PlayerPrefs.GetString("mp_name", "");
            PlayerPrefs.SetString("mp_name", "Tester");
        }

        [TearDown]
        public void RestoreSettings()
        {
            if (hadName) PlayerPrefs.SetString("mp_name", savedName);
            else PlayerPrefs.DeleteKey("mp_name");
        }

        [UnityTest]
        public IEnumerator HostLaunchAndDock()
        {
            yield return Load("MainMenu");
            Assert.IsTrue(NetGame.CanHost(), "the port is free");
            Assert.IsTrue(NetGame.StartHost(), NetGame.Status);
            yield return WaitFor(() => Find<StationLevel>() != null, 60f, "docked at the session's station");
            Assert.IsTrue(NetSession.Active, "the session runs");
            Assert.AreEqual(NetSession.StartStation, Session.StationIndex);
            yield return Run(3f);
            Assert.IsNotNull(Find<NetHangar>(), "the hangar's network side (SpaceHooks.StationBuilt)");

            Find<StationLevel>().Launch();
            yield return WaitFor(() => Find<SpaceLevel>() != null && Find<SpaceLevel>().Player != null, 60f, "the shared orbit");
            yield return Run(4f);
            Assert.IsNotNull(SpaceHooks.SharedOrbit, "NetOrbit through SpaceHooks");
            Assert.AreEqual(1, SpaceHooks.Peers.Count(), "this game's player");
            Assert.IsNotNull(SpaceHooks.LocalPeer);

            Find<SpaceLevel>().Dock();
            yield return WaitFor(() => Find<StationLevel>() != null, 30f, "docked again");
            yield return Run(2f);

            NetGame.ShutdownNow();
            yield return Run(1f);
            Assert.IsFalse(NetSession.Active, "the session ended");
        }

        /// <summary>Station facilities in a session (Data.Facilities: each player's own, in their game like their credits):
        /// the button shows, the screen opens, collecting fills the hold, and the profile upload keeps the facility and
        /// passes the server's check (SaveGame.TryParse).</summary>
        [UnityTest]
        public IEnumerator HostedFacilityWorks()
        {
            yield return Load("MainMenu");
            Assert.IsTrue(NetGame.StartHost(), NetGame.Status);
            yield return WaitFor(() => Find<StationLevel>() != null, 60f, "docked at the session's station");
            yield return Run(2f);
            var level = Find<StationLevel>();
            var db = level.Database;
            int station = level.Station.index;
            Session.Cargo.Clear();
            float now = Session.PlaySeconds;
            int item = Facilities.Product(db, station) is int p && p >= 0 ? p : 155;
            Session.Facilities.Add(new Facility { station = station, item = item, tier = 1, readyAt = now - 7200f, since = now - 7200f, breaksAt = float.MaxValue });
            Assert.IsTrue(Facilities.Offered(db, station), "a built facility stays offered, in a session too");

            var menu = Find<GoF2Remake.UI.StationMenu>();
            var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var t = typeof(GoF2Remake.UI.StationMenu);
            t.GetMethod("ApplyStoryLocks", bf).Invoke(menu, null);
            var button = (UnityEngine.UIElements.Button)t.GetField("facilityButton", bf).GetValue(menu);
            Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.Flex, button.style.display.value, "the FACILITY button");
            t.GetMethod("OpenFacility", bf).Invoke(menu, null);
            yield return Run(0.5f);
            var screen = (GoF2Remake.UI.FacilityScreen)t.GetField("facilityScreen", bf).GetValue(menu);
            Assert.IsTrue(screen.IsOpen, "the Facility screen opens in a session");

            int n = Facilities.Collect(db, station);
            Assert.Greater(n, 0, "two hours of output");
            Assert.AreEqual(n, Shop.CargoOf(item));
            Assert.IsTrue(SaveGame.TryParse(SaveGame.ProfileJson(), db, out var profile, out string problem), "the upload: " + problem);
            Assert.IsTrue(profile.facilities.Exists(f => f.station == station && f.tier == 1), "the profile keeps the facility");

            screen.Close();
            NetGame.ShutdownNow();
            yield return Run(1f);
        }
    }
}
