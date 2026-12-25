using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using GoF2Remake.Data;
using GoF2Remake.Events;
using GoF2Remake.Multiplayer;
using GoF2Remake.Modding;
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
            int width = Screen.width, height = Screen.height;
            var mode = Screen.fullScreenMode;
            try
            {
                foreach (var size in new[] { new Vector2Int(960, 540), new Vector2Int(640, 360) })
                {
                    Screen.SetResolution(size.x, size.y, FullScreenMode.Windowed);
                    yield return Run(0.3f);
                    foreach (var button in box.Query<Button>().ToList())
                    {
                        Assert.Greater(button.worldBound.width, 0f);
                        Assert.Greater(button.worldBound.height, 0f);
                        Assert.IsTrue(((ScrollView)box).contentViewport.worldBound.Contains(button.worldBound.center),
                            "answer buttons must be inside the visible viewport");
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
                            RenderTexture.active = target;
                            GL.Clear(true, true, Color.clear);
                            settings.targetTexture = target;
                            yield return Run(0.3f);
                            RenderTexture.active = target;
                            GL.Clear(true, true, Color.clear);
                            yield return null;
                            foreach (var button in box.Query<Button>().ToList())
                                Assert.IsTrue(((ScrollView)box).contentViewport.worldBound.Contains(button.worldBound.center),
                                    "answer buttons must remain visible at the capture resolution");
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
                EventScreen.ShowQuestion("9002\u001f0\u001f0\u001eKeith\u001e\u001f" +
                    string.Join("\n", Enumerable.Repeat("A long conversation must remain readable before choosing.", 30)) + "\u001fContinue\u001fDecline");
                yield return Run(0.4f);
                var scroll = (ScrollView)box;
                Assert.Greater(scroll.contentContainer.worldBound.height, scroll.contentViewport.worldBound.height,
                    "long questions must scroll rather than expand beyond the screen");
                var last = box.Query<Button>().ToList().Last();
                scroll.ScrollTo(last);
                yield return Run(0.3f);
                Assert.IsTrue(scroll.contentViewport.worldBound.Contains(last.worldBound.center), "long-question answers remain reachable");
                EventScreen.CloseQuestion(9002);
            }
            finally { Screen.SetResolution(width, height, mode); }
        }

        [UnityTest]
        public IEnumerator PackMembersHaveAVisibleScrollableViewport()
        {
            using var welcome = new SettingsScope<bool>(() => Settings.WelcomeShown, v => Settings.WelcomeShown = v);
            Settings.WelcomeShown = true;
            yield return Load("MainMenu");
            yield return WaitFor(() => Find<MainMenu>() != null &&
                typeof(MainMenu).GetField("modBrowser", Private).GetValue(Find<MainMenu>()) != null, 30f, "mod browser ready");
            var mods = ModCatalog.Mods; var packs = ModCatalog.Packs; var status = ModCatalog.Status;
            void Set(string property, object value) => typeof(ModCatalog).GetProperty(property).SetValue(null, value);
            try
            {
                var entries = Enumerable.Range(0, 12).Select(i => new ModCatalog.Entry
                {
                    id = "viewport-test-" + i, owner = "TestAuthor", version = "1.0",
                    name = new Dictionary<string, string> { ["en"] = "Member " + i }
                }).ToArray();
                var pack = new ModCatalog.Pack
                {
                    id = "viewport-test", owner = "TestAuthor", gameVersions = "All",
                    loadOrder = "Members in the listed order", tested = "Joint test evidence",
                    name = new Dictionary<string, string> { ["en"] = "Viewport test" },
                    members = entries.Select(entry => new ModCatalog.PackMember { id = entry.id, minVersion = "1.0" }).ToList()
                };
                Set("Mods", entries); Set("Packs", new[] { pack }); Set("Status", ModCatalog.State.Ready);
                var menu = Find<MainMenu>();
                Invoke(menu, "EnterMenu");
                yield return Run(0.3f);
                typeof(MainMenu).GetMethod("OpenPanel", Private).Invoke(menu, new object[] { "modsPanel" });
                var browser = (ModBrowser)typeof(MainMenu).GetField("modBrowser", Private).GetValue(menu);
                typeof(ModBrowser).GetMethod("ShowOnline", Private).Invoke(browser, new object[] { true });
                typeof(ModBrowser).GetField("showPacks", Private).SetValue(browser, true);
                browser.Rebuild();
                yield return Run(0.5f);
                var members = (ScrollView)typeof(ModBrowser).GetField("packMembers", Private).GetValue(browser);
                var buttons = members.Query<Button>(className: "mods-action").ToList();
                Assert.AreEqual(12, buttons.Count);
                Assert.Greater(members.contentViewport.worldBound.height, 40f);
                Assert.IsTrue(members.contentViewport.worldBound.Contains(buttons[0].worldBound.center), "first member is visible");
                members.ScrollTo(buttons[11]);
                yield return Run(0.3f);
                Assert.IsTrue(members.contentViewport.worldBound.Contains(buttons[11].worldBound.center), "last member is reachable by scrolling");
                typeof(MainMenu).GetMethod("Back", Private).Invoke(menu, null);
            }
            finally
            {
                Set("Mods", mods); Set("Packs", packs); Set("Status", status);
            }
        }
    }
}
