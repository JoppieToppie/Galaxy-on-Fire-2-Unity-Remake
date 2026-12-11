using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using GoF2Remake.Events;
using GoF2Remake.Multiplayer;
using GoF2Remake.UI;
using GoF2Remake.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace GoF2Remake.Tests
{
    [Category("Smoke")]
    public class IssueFollowupSessionTests : PlayModeTest
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        [TearDown]
        public void StopHost()
        {
            NetCommands.Scope = null;
            if (NetGame.Active) NetGame.ShutdownNow();
        }

        [UnityTest]
        public IEnumerator NestedRoleSelectorsKeepTheHostRosterStable()
        {
            yield return Load("MainMenu");
            Assert.IsTrue(NetGame.StartHost(), NetGame.Status);
            yield return WaitFor(() => Find<StationLevel>() != null, 60f, "host docked");
            var snapshot = EventHost.Pilots;
            CollectionAssert.AreEqual(new[] { NetPlayer.Local }, NetCommands.FindTargets("@a[role=1]", null, out _, out _));
            NetCommands.Scope = _ => { Assert.AreSame(snapshot, EventHost.Pilots); return true; };
            CollectionAssert.AreEqual(new[] { NetPlayer.Local }, NetCommands.FindTargets("@a", null, out _, out _));
            Assert.AreSame(snapshot, EventHost.Pilots, "unchanged membership reuses the snapshot");
            long before = GC.GetAllocatedBytesForCurrentThread();
            int count = 0;
            for (int i = 0; i < 1000; i++) count += EventHost.Pilots.Count;
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(1000, count);
            Assert.AreEqual(0, allocated, "unchanged roster reads do not allocate");
        }

        [UnityTest]
        public IEnumerator DialogueFinishesBeforeItsQuestionTakesInput()
        {
            yield return Load("MainMenu");
            Assert.IsTrue(NetGame.StartHost(), NetGame.Status);
            yield return WaitFor(() => Find<StationLevel>() != null, 60f, "host docked");
            var dialogue = DialogueView.Latest;
            Assert.IsNotNull(dialogue);
            dialogue.ShowMessage("Read this conversation before choosing a response.", 0, () => { });
            EventScreen.ShowQuestion("9001\u001f0\u001f\u001fChoose a response after reading.\u001fContinue\u001fDecline");
            yield return null;
            yield return null;
            var events = Find<EventScreen>();
            Assert.IsNotNull(events);
            var box = (VisualElement)typeof(EventScreen).GetField("questionBox", Private).GetValue(events);
            Assert.IsTrue(dialogue.IsOpen);
            Assert.AreEqual(DisplayStyle.None, box.resolvedStyle.display);
            Assert.IsFalse(EventScreen.QuestionOpen, "the dialogue retains keyboard/controller input");
            typeof(DialogueView).GetMethod("Close", Private).Invoke(dialogue, new object[] { false });
            yield return Run(0.4f);
            Assert.IsTrue(EventScreen.QuestionOpen);
            Assert.AreEqual(DisplayStyle.Flex, box.resolvedStyle.display);
            foreach (var size in new[] { new Vector2Int(960, 540), new Vector2Int(640, 360) })
            {
                Screen.SetResolution(size.x, size.y, FullScreenMode.Windowed);
                yield return Run(0.3f);
                foreach (var button in box.Query<Button>().ToList())
                {
                    Assert.Greater(button.worldBound.width, 0f);
                    Assert.Greater(button.worldBound.height, 0f);
                }
                string folder = Environment.GetEnvironmentVariable("GOF2_FOLLOWUP_CAPTURES");
                if (!string.IsNullOrEmpty(folder))
                {
                    Directory.CreateDirectory(folder);
                    var settings = (PanelSettings)typeof(EventScreen).GetField("runtimePanel", Private).GetValue(events);
                    var previousTarget = settings.targetTexture;
                    var target = RenderTexture.GetTemporary(size.x, size.y, 0, RenderTextureFormat.ARGB32);
                    var previousActive = RenderTexture.active;
                    var image = new Texture2D(size.x, size.y, TextureFormat.RGBA32, false);
                    try
                    {
                        settings.targetTexture = target;
                        yield return Run(0.3f);
                        RenderTexture.active = target;
                        image.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0);
                        image.Apply();
                        File.WriteAllBytes(Path.Combine(folder, "question-" + size.x + "x" + size.y + ".png"), image.EncodeToPNG());
                    }
                    finally
                    {
                        settings.targetTexture = previousTarget;
                        RenderTexture.active = previousActive;
                        UnityEngine.Object.Destroy(image);
                        RenderTexture.ReleaseTemporary(target);
                    }
                }
            }
            EventScreen.CloseQuestion(9001);
            yield return null;
            Assert.IsFalse(EventScreen.QuestionOpen);
        }
    }
}
