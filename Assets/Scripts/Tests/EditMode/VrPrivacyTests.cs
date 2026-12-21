using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public sealed class VrPrivacyTests
    {
        [Test]
        public void NetworkingDoesNotReferenceTheGazeSource()
        {
            string root = Path.Combine(Application.dataPath, "Scripts/Runtime/Net");
            foreach (var file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
                StringAssert.DoesNotContain("VrEyeGaze", File.ReadAllText(file), file);
        }
    }
}
