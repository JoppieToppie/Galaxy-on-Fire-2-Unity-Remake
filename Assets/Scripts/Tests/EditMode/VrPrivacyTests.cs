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
            {
                string text = File.ReadAllText(file);
                StringAssert.DoesNotContain("VrEyeGaze", text, file);
                StringAssert.DoesNotContain("GazeRay", text, file);      // VrFlags' bridge to the flight code
                StringAssert.DoesNotContain("GazeTracked", text, file);
            }
        }
    }
}
