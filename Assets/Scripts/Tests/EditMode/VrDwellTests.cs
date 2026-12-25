using NUnit.Framework;
using GoF2Remake.Vr;

namespace GoF2Remake.Tests
{
    public sealed class VrDwellTests
    {
        [Test]
        public void DwellClicksOnlyAfterConfiguredTime()
        {
            var timer = new VrDwellTimer();
            Assert.IsFalse(timer.Update(true, 0.59f, 0.6f));
            Assert.IsTrue(timer.Update(true, 0.01f, 0.6f));
            Assert.That(timer.Progress, Is.EqualTo(0f).Within(0.001f));
            Assert.IsFalse(timer.Update(false, 1f, 0.6f));
        }
    }
}
