using System;
using System.Collections.Generic;
using System.Reflection;
using GoF2Remake.Modding;
using GoF2Remake.UI;
using NUnit.Framework;
using UnityEngine.UIElements;

namespace GoF2Remake.Tests
{
    public class ModPackBrowserTests : SandboxTest
    {
        public class BrowserWindow : UnityEditor.EditorWindow { }

        [Test]
        public void ExploreModsOpensPackDetailsAndReturnsToIndividualMods()
        {
            var mods = ModCatalog.Mods; var packs = ModCatalog.Packs; var status = ModCatalog.Status;
            var changed = typeof(ModCatalog).GetField("Changed", BindingFlags.Static | BindingFlags.NonPublic);
            var listeners = changed.GetValue(null);
            void Set(string property, object value) => typeof(ModCatalog).GetProperty(property).SetValue(null, value);
            var window = UnityEngine.ScriptableObject.CreateInstance<BrowserWindow>();
            try
            {
                window.Show();
                var member = new ModCatalog.Entry { id = "hulls", owner = "Author", version = "1.0", name = new Dictionary<string, string> { ["en"] = "Patrol hulls" } };
                var pack = new ModCatalog.Pack
                {
                    id = "patrol", owner = "Author", gameVersions = "All", loadOrder = "Hulls first", tested = "Tested together",
                    name = new Dictionary<string, string> { ["en"] = "Reviewed patrol pack" },
                    members = new List<ModCatalog.PackMember> { new ModCatalog.PackMember { id = "hulls", minVersion = "1.0" } }
                };
                Set("Mods", new[] { member }); Set("Packs", new[] { pack }); Set("Status", ModCatalog.State.Ready);
                bool asked = false;
                var browser = new ModBrowser(window.rootVisualElement, () => { }, _ => { }, () => { }, null,
                    (_, summary, __) => { asked = true; StringAssert.Contains("Patrol hulls", summary); }, (_, __) => { });
                var privateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(ModBrowser).GetMethod("ShowOnline", privateInstance).Invoke(browser, new object[] { true });
                void Submit(string field)
                {
                    var button = (Button)typeof(ModBrowser).GetField(field, privateInstance).GetValue(browser);
                    Assert.IsNotNull(button.panel);
                    using var submit = NavigationSubmitEvent.GetPooled();
                    submit.target = button;
                    button.SendEvent(submit);
                }
                Submit("packsView");
                Assert.AreEqual("Reviewed patrol pack", browser.Panel.Q<Label>(className: "mods-name").text);
                typeof(ModBrowser).GetMethod("InstallPack", privateInstance).Invoke(browser, null);
                Assert.IsTrue(asked, "pack installation requires the reviewed member summary");
                asked = false;
                Set("Status", ModCatalog.State.Loading);
                typeof(ModBrowser).GetMethod("InstallPack", privateInstance).Invoke(browser, null);
                Assert.IsFalse(asked, "a catalog refresh cannot start an installation from stale pack metadata");
                Set("Status", ModCatalog.State.Ready);
                Submit("modsView");
                Assert.AreEqual("Patrol hulls", browser.Panel.Q<Label>(className: "mods-name").text);
            }
            finally
            {
                Set("Mods", mods); Set("Packs", packs); Set("Status", status); changed.SetValue(null, listeners);
                window.Close();
            }
        }
    }
}
