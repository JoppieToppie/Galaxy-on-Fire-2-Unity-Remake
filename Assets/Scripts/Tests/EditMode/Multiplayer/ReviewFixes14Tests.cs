using GoF2Remake.Multiplayer;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    public class ReviewFixes14Tests : SandboxTest
    {
        [Test]
        public void LegacyDeliveryFollowsTheSameOreAfterModRenumbering()
        {
            var activity = new NpcActivity();
            var group = new NpcActivity.Group { Home = "a", Mine = "b", Faction = "c", Delivered = 7 };
            activity.Groups.Add(group);
            var routes = new System.Collections.Generic.List<NpcActivity.Route>
            {
                new NpcActivity.Route { Home = "a", Mine = "b", Faction = "c", OreItem = 241, OreKey = "mod:ore" }
            };
            Assert.IsTrue(activity.ResolveOre(routes));
            Assert.AreEqual(241, group.OreItem);
            Assert.AreEqual("[\"a\",\"b\",\"c\",null]", group.LegacyReceipt);
            string key = group.DeliveryKey;
            routes[0].OreItem++;
            activity.ResolveOre(routes);
            Assert.AreEqual(242, group.OreItem);
            Assert.AreEqual(key, group.DeliveryKey);
            Assert.AreEqual(7, group.Delivered);
        }

        [Test]
        public void PlayerShotMustBeRegisteredAndCanBeConsumedOnlyOnce()
        {
            const ulong source = 0x1401;
            const uint shot = 0x1402;
            const int item = 1;
            const ulong target = 0x1403;

            Assert.IsFalse(NetShotRegistry.TryConsumePlayerHit(source, shot, item, target));
            NetShotRegistry.Register(source, shot, item, NetShots.NoTarget, 10000f);
            Assert.IsTrue(NetShotRegistry.TryConsumePlayerHit(source, shot, item, target));
            Assert.IsFalse(NetShotRegistry.TryConsumePlayerHit(source, shot, item, target));
        }
    }
}
