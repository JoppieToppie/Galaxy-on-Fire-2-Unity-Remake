// GamePatcherRetryTests.cs
// CLAUDE.md "Update patcher" (docs/notes/platforms.md): a manifest host that can't be looked up (a player's "Cannot
// resolve destination host", 2026-11-21) is tried GamePatcher.Tries times with a wait between, then fails as Unreachable,
// which the menu words as a connection problem rather than a broken update; Blocked as well while GitHub's API still
// answers (a network that blocks only the download server).

using System.Collections;
using GoF2Remake.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GoF2Remake.Tests
{
    // Not a PlayModeTest: it loads no scene, and that base's teardown unloads every scene but its own empty one, the test
    // runner's too (the run then never ends).
    public class GamePatcherRetryTests
    {
        [TearDown]
        public void NoTestManifest() { GamePatcher.TestManifestUrl = null; }

        [UnityTest]
        public IEnumerator UnresolvableHostRetriesThenFailsAsUnreachable()
        {
            GamePatcher.TestManifestUrl = "https://gof2-patch-test.invalid/manifest.json";   // .invalid never resolves
            float start = Time.realtimeSinceStartup;
            yield return GamePatcher.Prepare();
            float took = Time.realtimeSinceStartup - start;
            Assert.AreEqual(GamePatcher.Phase.Failed, GamePatcher.State);
            Assert.IsTrue(GamePatcher.Unreachable, GamePatcher.Error);
            Assert.GreaterOrEqual(took, GamePatcher.RetrySeconds(1) + GamePatcher.RetrySeconds(2) - 0.5f, "it gave up without waiting");
            // This machine reaches GitHub's API, so only the download host failed: Blocked (the "network blocks it" text).
            Assume.That(Application.internetReachability != NetworkReachability.NotReachable, "offline: Blocked not checked");
            Assert.IsTrue(GamePatcher.Blocked, "GitHub's API answered, yet not Blocked");
        }
    }
}
