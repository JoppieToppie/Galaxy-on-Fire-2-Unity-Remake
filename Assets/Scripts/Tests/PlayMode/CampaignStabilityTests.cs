// CampaignStabilityTests.cs
// Native LevelScript::process 0x69 / 0x9a / 0x9d timings, with scene assets and actual campaign ships.
using System.Collections;
using System.Reflection;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GoF2Remake.Tests
{
    public class CampaignStabilityTests : PlayModeTest
    {
        static void Set(object target, string member, object value)
        {
            const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            var property = target.GetType().GetProperty(member, any);
            if (property != null) property.SetValue(target, value);
            else target.GetType().GetField(member, any).SetValue(target, value);
        }

        IEnumerator Mission(int index)
        {
            yield return Load(Story.StartAtMission(Db, index));
            yield return WaitFor(() => CampaignLevel.Current != null && Find<SpaceLevel>().Player != null, 30f, "campaign orbit");
            Find<SpaceLevel>().EndStartSequence();
            CampaignLevel.Current.enabled = false; // advance its script deterministically, without real-time frames
        }

        [UnityTest]
        public IEnumerator BombUsesTheShotClockAndKeepsFlyingThroughTheFade()
        {
            yield return Mission(105);
            var c = CampaignLevel.Current;
            var script = Get<SupernovaLevels>(c, "supernova");
            var level = Find<SpaceLevel>();
            c.Event = 11;
            Set(script, "stepMs", 2499f);
            script.Tick(105, 2f);
            var bomb = Get<GameObject>(script, "bomb");
            Assert.IsNotNull(bomb, "launch at 2.5 s");
            float scale = level.Backdrop.sunScaleFactor;
            Set(script, "stepMs", 8999f);
            script.Tick(105, 2f);
            Assert.Less(level.Backdrop.sunScaleFactor, scale, "implosion at 9 s from the shot, not from launch");
            Set(script, "stepMs", 9999f);
            script.Tick(105, 2f);
            Assert.AreEqual(12, c.Event, "white-out at 10 s");
            var before = bomb.transform.position;
            script.Tick(105, 20f);
            Assert.Greater(Vector3.Distance(before, bomb.transform.position), 0f, "the bomb flies during white-out");
        }

        [UnityTest]
        public IEnumerator SpecterShotHidesAndHoldsThePlayerThenRestoresControl()
        {
            yield return Mission(105);
            var c = CampaignLevel.Current;
            var script = Get<SupernovaLevels>(c, "supernova");
            var player = Find<SpaceLevel>().Player;
            c.Event = 6;
            Set(script, "stepMs", 23999f);
            script.Tick(105, 2f);
            Assert.AreEqual(7, c.Event);
            Assert.IsFalse(player.visualModel.gameObject.activeSelf);
            Assert.AreEqual(0f, Get<float>(script, "playerSpeed"));
            var at = player.transform.position;
            script.Tick(105, 100f);
            Assert.AreEqual(at, player.transform.position);
            Set(script, "stepMs", 9999f);
            script.Tick(105, 2f);
            Assert.AreEqual(8, c.Event);
            Assert.IsTrue(player.visualModel.gameObject.activeSelf);
            Assert.IsFalse(player.externalControl);
        }

        [UnityTest]
        public IEnumerator BetrayalPausesBeginAfterTheRadioEnds([Values(1, 2, 3, 4, 5, 6, 9)] int state)
        {
            yield return Mission(154);
            var c = CampaignLevel.Current;
            var script = Get<SupernovaLevels>(c, "supernova");
            c.Event = state;
            Set(script, "stepMs", 20000f);
            script.Tick(154, 20f);
            Assert.AreEqual(state, c.Event, "still talking");
            c.Radio.MarkShown(state == 9 ? 8 : state + 1);
            float pause = state == 1 ? 1500f : state == 9 ? 2000f : 1000f;
            script.Tick(154, pause - 1f);
            Assert.AreEqual(state, c.Event, "the pause must not include the dialogue time");
            script.Tick(154, 2f);
            Assert.AreEqual(state + 1, c.Event);
        }

        [UnityTest]
        public IEnumerator ContainerHackLeavesThePlayerDockedUntilTheyChooseToLeave([Values(4, 5, 6)] int state)
        {
            yield return Mission(125);
            var c = CampaignLevel.Current;
            var script = Get<SupernovaLevels>(c, "supernova");
            var dock = Find<SpaceLevel>().Docking;
            var box = c.Ships[8];
            box.DockingType = ObjectDocking.Hackable;
            var hacking = new GoF2Remake.Flight.HackingGame(4, box.DockIndex);
            System.Array.Copy(hacking.target, hacking.board, 6);
            System.Array.Copy(hacking.target, hacking.shown, 6);
            hacking.Update(GoF2Remake.Flight.HackingGame.CelebrateMs + 1f);
            Assert.IsTrue(hacking.Won);
            Set(dock, "State", ObjectDocking.Phase.Docked);
            Set(dock, "Target", box);
            Set(dock, "Hacking", hacking);
            c.Event = state;
            script.Tick(125, 1f);
            Assert.AreEqual(state + 1, c.Event);
            Assert.AreEqual(0, box.DockingType);
            Assert.IsTrue(dock.IsDocked, "completing a hack must not force departure");
            dock.Interact();
            Assert.AreEqual(ObjectDocking.Phase.Leaving, dock.State, "the player's undock action still works");
        }

        [UnityTest]
        public IEnumerator ContainerAmbushReturnsFacingThePiratesWithAutopilotOff()
        {
            yield return Mission(125);
            var c = CampaignLevel.Current;
            var script = Get<SupernovaLevels>(c, "supernova");
            var level = Find<SpaceLevel>();
            c.Radio.MarkShown(3);
            c.Event = 2;
            script.Tick(125, 1f);
            Assert.AreEqual(3, c.Event);
            var firstOffset = (c.Ships[2].transform.position - level.Player.transform.position) / 0.05f;
            Assert.AreEqual(2000f, firstOffset.x, 1f, "the native first ambusher is always at +2000 x");
            level.Navigation.SetAutopilot(new GoF2Remake.Flight.Navigation.Target
                { kind = GoF2Remake.Flight.Navigation.Kind.Waypoint, fixedPosition = level.Player.transform.position + Vector3.right * 1000f });
            Set(script, "stepMs", 6999f);
            script.Tick(125, 2f);
            Assert.AreEqual(4, c.Event);
            Assert.IsFalse(level.Navigation.Autopilot);
            Assert.IsTrue(level.Player.visualModel.gameObject.activeSelf);
            // Acos can report 0.019782 degrees for parallel float vectors. Compare their chord instead,
            // preserving the same 0.01-degree angular tolerance without losing precision near zero.
            var expectedFacing = (c.Ships[4].transform.position - level.Player.transform.position).normalized;
            float maxChord = 2f * Mathf.Sin(0.005f * Mathf.Deg2Rad);
            Assert.Less((level.Player.transform.forward.normalized - expectedFacing).sqrMagnitude, maxChord * maxChord);
        }

        [UnityTest]
        public IEnumerator FinaleKeepsTheBlastClockAndWaitsAfterKeithsLine()
        {
            yield return Mission(157);
            var c = CampaignLevel.Current;
            var script = Get<SupernovaLevels>(c, "supernova");
            c.Event = 10;
            Set(script, "timerMs", 0f);
            Set(script, "stepMs", 0f);
            script.Tick(157, 9001f);
            Assert.AreEqual(10, c.Event, "Keith has not finished");
            Assert.Greater(Get<float>(script, "timerMs"), 9000f, "explosion timer still runs");
            c.Radio.MarkShown(16);
            script.Tick(157, 2999f);
            Assert.AreEqual(10, c.Event, "three seconds after the line");
            script.Tick(157, 2f);
            Assert.AreEqual(11, c.Event);
        }
    }
}
