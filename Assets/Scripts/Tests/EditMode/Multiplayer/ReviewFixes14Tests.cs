using GoF2Remake.Multiplayer;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    public class ReviewFixes14Tests
    {
        [Test]
        public void PlayerShotMustBeRegisteredAndCanBeConsumedOnlyOnce()
        {
            const ulong source = 0x1401;
            const uint shot = 0x1402;
            const int item = 1;
            const ulong target = 0x1403;

            Assert.IsFalse(NetShotRegistry.TryConsumePlayerHit(source, shot, item, target));
            NetShotRegistry.Register(source, shot, item, target, 10000f);
            Assert.IsTrue(NetShotRegistry.TryConsumePlayerHit(source, shot, item, target));
            Assert.IsFalse(NetShotRegistry.TryConsumePlayerHit(source, shot, item, target));
        }
    }
}
