using NUnit.Framework;

namespace GoF2Remake.Tests
{
    /// <summary>#427: the restart drops SteamVirtualGamepadInfo when its file names the Deck's own controller.</summary>
    public class SteamDeckRelaunchTests
    {
        [Test]
        public void TheDecksControllerIsFoundInTheSlotList()
        {
            Assert.IsTrue(SteamDeckRelaunch.DeckControllerIn("0 VID=0x28de PID=0x1205 type=steam\n1 VID=0x045e PID=0x028e"));
            Assert.IsTrue(SteamDeckRelaunch.DeckControllerIn("slot 0: pid=0x1205 vid=0x28DE"));
        }

        [Test]
        public void OtherPadsOrNothingAreNotTheDeck()
        {
            Assert.IsFalse(SteamDeckRelaunch.DeckControllerIn("0 VID=0x045e PID=0x028e type=xbox360"));
            Assert.IsFalse(SteamDeckRelaunch.DeckControllerIn("0 VID=0x28de PID=0x11ff\n1 VID=0x045e PID=0x1205"));
            Assert.IsFalse(SteamDeckRelaunch.DeckControllerIn(""));
            Assert.IsFalse(SteamDeckRelaunch.ListsDeckController("/nonexistent/virtualgamepadinfo.txt"));
        }
    }
}
