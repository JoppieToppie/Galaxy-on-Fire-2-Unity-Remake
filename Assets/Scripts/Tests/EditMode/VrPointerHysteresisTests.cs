using NUnit.Framework;
using GoF2Remake.Vr;

namespace GoF2Remake.Tests
{
    public sealed class VrPointerHysteresisTests
    {
        [Test]
        public void PointerSelectionHasHysteresisBeforeItSwitches()
        {
            Assert.That(VrPointerHysteresis.ResolveSelection(4, 7, 75f, 60f, 20f), Is.EqualTo(4));
            Assert.That(VrPointerHysteresis.ResolveSelection(4, 7, 81f, 60f, 20f), Is.EqualTo(7));
            Assert.That(VrPointerHysteresis.ResolveSelection(-1, 7, 0f, 60f, 20f), Is.EqualTo(7));
        }
    }
}
