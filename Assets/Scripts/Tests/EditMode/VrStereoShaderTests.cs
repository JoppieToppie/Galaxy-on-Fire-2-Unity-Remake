using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public sealed class VrStereoShaderTests
    {
        [Test]
        public void VrStereoShaderKeepsTheStereoMacros()
        {
            string path = Path.Combine(Application.dataPath, "Resources/GoF2Vr/VrStereoUnlit.shader");
            string source = File.ReadAllText(path);
            StringAssert.Contains("UNITY_VERTEX_INPUT_INSTANCE_ID", source);
            StringAssert.Contains("UNITY_VERTEX_OUTPUT_STEREO", source);
            StringAssert.Contains("UNITY_SETUP_INSTANCE_ID", source);
            StringAssert.Contains("UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO", source);
            StringAssert.Contains("UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX", source);
            StringAssert.Contains("enableInstancing = true", File.ReadAllText(Path.Combine(Application.dataPath, "Scripts/Runtime/App/Vr/VrPanels.cs")));
        }
    }
}
