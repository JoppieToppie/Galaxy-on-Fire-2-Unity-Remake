// FacilitiesModTests.cs
// Feature: a mod's stations.json "facility" decides a station's facility (Data.Facilities, Modding.ModWorld.FacilityOf).
// Expected: "none" takes it away, "credits" or an item with a price gives one making that (on any station), an item
// without a price or an unknown one leaves the game's own pick; without the mod every station is the game's again.

using GoF2Remake.Data;
using GoF2Remake.Modding;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    public class FacilitiesModTests : SavesModsTest
    {
        [Test]
        public void AModDecidesAStationsFacility()
        {
            Session.GameRules |= SavedGameRules.Facilities;   // the game's rule
            var db = Database.Load();
            int hosted = db.Stations.Find(s => Facilities.Offered(db, s.index)).index;
            int notHosted = db.Stations.Find(s => !Facilities.Offered(db, s.index)).index;   // tech level 0: none of its own
            int byItem = db.Stations.Find(s => s.index != hosted && s.index != notHosted).index;
            int unknown = db.Stations.Find(s => s.index != hosted && s.index != notHosted && s.index != byItem && s.techLevel >= 1).index;
            bool unknownOffered = Facilities.Offered(db, unknown);
            int unknownProduct = Facilities.Product(db, unknown);
            WriteMod("f", "t_fac", "1.0", "", ("stations.json",
                $"[ {{ 'override': {hosted}, 'facility': 'none' }}, {{ 'override': {notHosted}, 'facility': 'credits' }}, " +
                $"{{ 'override': {byItem}, 'facility': '155' }}, {{ 'override': {unknown}, 'facility': 'nosuchmod:thing' }} ]"));
            ScanAndEnable("t_fac");
            db = Database.Load();
            Assert.IsEmpty(Installed("t_fac").Errors, AllMessages(Installed("t_fac")));
            Assert.False(Facilities.Offered(db, hosted), "none");
            Assert.True(Facilities.Offered(db, notHosted));
            Assert.AreEqual(Facilities.CreditsItem, Facilities.Product(db, notHosted));
            Assert.True(Facilities.Offered(db, byItem));
            Assert.AreEqual(155, Facilities.Product(db, byItem), "a game item by its number");
            Assert.AreEqual((unknownOffered, unknownProduct), (Facilities.Offered(db, unknown), Facilities.Product(db, unknown)),
                "an unknown item: the game's own pick");
        }
    }
}
