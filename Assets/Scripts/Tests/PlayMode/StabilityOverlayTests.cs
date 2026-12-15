using System.Collections;
using GoF2Remake.Data;
using GoF2Remake.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
namespace GoF2Remake.Tests
{
    public class StabilityOverlayTests : PlayModeTest
    {
        [UnityTest]
        public IEnumerator FpsCounterKeepsUpdatingWhilePausedAndAfterChangingScenes()
        {
            using var shown = new SettingsScope<bool>(() => Settings.ShowFps, v => Settings.ShowFps = v);
            using var position = new SettingsScope<int>(() => Settings.FpsPosition, v => Settings.FpsPosition = v);
            bool suppressed = FpsCounter.Suppressed;
            PanelRenderer reloadPanel = null;
            VisualTreeAsset previousTree = null, reloadTree = null;
            try
            {
                Settings.ShowFps = true;
                FpsCounter.Suppressed = false;
                foreach (string scene in new[] { "MainMenu", "Station" })
                {
                    if (scene == "Station") FreePlayAt(78);
                    yield return Load(scene);
                    FpsCounter.Install();
                    var counter = Find<FpsCounter>();
                    Assert.IsNotNull(counter);
                    yield return WaitFor(() => Get<Label>(counter, "label") != null, 10f, "FPS label");
                    Time.timeScale = 0f;
                    var label = Get<Label>(counter, "label");
                    label.text = "";
                    yield return WaitFor(() => !string.IsNullOrEmpty(label.text), 5f, "FPS refresh while paused");
                    StringAssert.Contains("FPS", label.text);
                    Assert.AreEqual(DisplayStyle.Flex, label.resolvedStyle.display);
                    if (scene == "MainMenu")
                    {
                        reloadPanel = Get<PanelRenderer>(counter, "panelRenderer");
                        previousTree = reloadPanel.visualTreeAsset;
                        reloadTree = ScriptableObject.CreateInstance<VisualTreeAsset>();
                        reloadPanel.visualTreeAsset = reloadTree;
                        yield return WaitFor(() => !object.ReferenceEquals(label, Get<Label>(counter, "label")), 5f, "FPS document reload");
                        Debug.Log("FPS reload: oldAttached=" + (label.panel != null) + ", liveAttached=" + (Get<Label>(counter, "label").panel != null));
                    }

                    for (int at = Settings.FpsTopLeft; at <= Settings.FpsBottomRight; at++)
                    {
                        Settings.FpsPosition = at;
                        yield return null;
                        yield return null;
                        // Panel rescaling can schedule a layout after the next two frames. Check the settled geometry.
                        yield return WaitFor(() =>
                        {
                            // PanelRenderer replaces the document and label on reload; the detached old label has zero bounds.
                            label = Get<Label>(counter, "label");
                            return label != null && label.panel != null && label.worldBound.width > 0f
                                && label.parent.parent.layout.height > 0f && label.panel.visualTree.worldBound.Overlaps(label.worldBound);
                        }, 2f, scene + " FPS position " + at + " layout");
                        Assert.Greater(label.worldBound.width, 0f, scene + " position " + at);
                        Assert.IsTrue(label.panel.visualTree.worldBound.Overlaps(label.worldBound), scene + " position " + at +
                            " label=" + label.worldBound + " panel=" + label.panel.visualTree.worldBound +
                            " bar=" + label.parent.worldBound + " screen=" + Screen.width + "x" + Screen.height);
                    }
                    Time.timeScale = 1f;
                }
            }
            finally
            {
                if (reloadPanel != null) reloadPanel.visualTreeAsset = previousTree;
                if (reloadTree != null) Object.Destroy(reloadTree);
                FpsCounter.Suppressed = suppressed; Time.timeScale = 1f;
            }
        }

        [UnityTest]
        public IEnumerator ValkyrieTurretFiresWithEitherAimMode([Values(false, true)] bool lead,
            [Values(0, 1, 2)] int collision)
        {
            using var aiming = new SettingsScope<bool>(() => Settings.TurretLeadAim, v => Settings.TurretLeadAim = v);
            using var shape = new SettingsScope<int>(() => Settings.ShipCollision, v => Settings.ShipCollision = v);
            string scene = Story.StartAtMission(Db, 56);
            Settings.TurretLeadAim = lead;
            Settings.ShipCollision = collision;
            yield return Load(scene);
            yield return WaitFor(() => Find<GoF2Remake.World.SpaceLevel>() != null && Find<GoF2Remake.World.SpaceLevel>().Player != null,
                30f, "turret-test orbit");
            var level = Find<GoF2Remake.World.SpaceLevel>();
            level.EndStartSequence();
            var turret = level.Turret;
            Assert.IsNotNull(turret, "the S'Kanarr's mounted turret");
            Assert.IsTrue(turret.IsAuto);
            var campaign = GoF2Remake.World.CampaignLevel.Current;
            var enemy = campaign.Ships[3];
            enemy.frozen = true;
            enemy.Wake();
            enemy.Place(turret.GunPosition + turret.AimForward * 300f + Vector3.up * 80f, -turret.AimForward);
            yield return null;
            // The real contextual action must still turn the turret off and back on.
            var camera = level.Player.GetComponent<GoF2Remake.Flight.FreeLookCamera>();
            turret.SetAuto(true, false);
            camera.CycleTurretView();
            Assert.IsFalse(turret.AutoEnabled);
            camera.CycleTurretView();
            Assert.IsTrue(turret.AutoEnabled);
            turret.Core.SinceShotMs = 1e9f;
            yield return WaitFor(() => turret.Core.SinceShotMs < 1e8f, 12f,
                "a real shot with lead=" + lead + " collision=" + collision);
        }

    }
}
