using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public sealed class GamepadTextFieldNavigationTests
    {
        [Test]
        public void StoreSearchIsNotAControllerNavigationTarget()
        {
            string source = File.ReadAllText(Path.Combine(Application.dataPath, "Scripts/Runtime/App/UI/HangarWindowKaamoVip.cs"));
            StringAssert.Contains("searchField.tabIndex = -1", source);
            StringAssert.Contains("searchField.focusable = false", source);
            StringAssert.Contains("void FocusSearchField()", source);
            StringAssert.Contains("searchField.focusable = true", source);

            string navigation = File.ReadAllText(Path.Combine(Application.dataPath, "Scripts/Runtime/App/UI/MainMenuNavigation.cs"));
            StringAssert.Contains("&& !(v is TextField)", navigation);
            StringAssert.DoesNotContain("element is TextField", navigation);
        }
    }
}
