using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public sealed class StarMapOpeningVisualTests
    {
        [Test]
        public void StarMapStartsWithAnOpaqueBlackPresentationAndNoPostProcessingHistory()
        {
            string scene = File.ReadAllText(Path.Combine(Application.dataPath, "Scripts/Runtime/App/UI/StarMapScene.cs"));
            string style = File.ReadAllText(Path.Combine(Application.dataPath, "UI/StarMap/StarMap.uss"));
            StringAssert.Contains("cam.clearFlags = CameraClearFlags.SolidColor", scene);
            StringAssert.Contains("cam.backgroundColor = Color.black", scene);
            StringAssert.Contains("data.renderPostProcessing = false", scene);
            StringAssert.Contains("background-color: rgb(0, 0, 0)", style);
        }
    }
}
