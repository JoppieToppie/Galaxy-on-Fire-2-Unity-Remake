using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public sealed class StarMapDialogLayoutTests
    {
        [Test]
        public void StarMapChoiceDialogUsesAFluidButtonColumn()
        {
            string source = File.ReadAllText(Path.Combine(Application.dataPath, "UI/StarMap/StarMap.uss"));
            StringAssert.Contains(".map-dialog--choice .map-dialog-buttons", source);
            StringAssert.Contains("align-items: stretch", source);
            StringAssert.Contains("width: 100%", source);
            StringAssert.Contains("min-width: 0", source);
        }
    }
}
