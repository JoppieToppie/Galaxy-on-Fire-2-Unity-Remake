using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace GoF2Remake.Tests
{
    public class LegacyLightingCalibrationTests
    {
        [TestCase("Universal Render Pipeline/Unlit", 0.7853982f, 0)]
        [TestCase("Universal Render Pipeline/Unlit", 3.1415927f, 0)]
        [TestCase("Universal Render Pipeline/Unlit", 12.566371f, 0)]
        [TestCase("GoF2/Hull", 3.1415927f, 0)]
        [TestCase("GoF2/Hull", 0.7853982f, 1)]
        [TestCase("GoF2/Hull", 3.1415927f, 1)]
        [TestCase("GoF2/Hull", 12.566371f, 1)]
        [TestCase("GoF2/EmissiveCube", 3.1415927f, 0)]
        [TestCase("GoF2/FxFog", 3.1415927f, 0)]
        [TestCase("GoF2/AdditiveOnTop", 3.1415927f, 0)]
        [TestCase("GoF2/KhadorFx", 3.1415927f, 0)]
        [TestCase("GoF2/Hull", 0.7853982f, 2)]
        [TestCase("GoF2/Hull", 3.1415927f, 2)]
        [TestCase("GoF2/Hull", 12.566371f, 2)]
        [TestCase("GoF2/Hull", 3.1415927f, 3)]
        [TestCase("GoF2/Hull", 0.7853982f, 4)]
        [TestCase("GoF2/Hull", 3.1415927f, 4)]
        [TestCase("GoF2/Hull", 12.566371f, 4)]
        [TestCase("GoF2/Hull", 3.1415927f, 5)]
        [TestCase("GoF2/Hull", 0.7853982f, 6)]
        [TestCase("GoF2/Hull", 3.1415927f, 6)]
        [TestCase("GoF2/Hull", 12.566371f, 6)]
        [TestCase("Universal Render Pipeline/Lit", 0.7853982f, 6)]
        [TestCase("Universal Render Pipeline/Lit", 3.1415927f, 6)]
        [TestCase("Universal Render Pipeline/Lit", 12.566371f, 6)]
        public void TheMigratedDefaultKeepsLegacyColors(string shaderName, float exposure, int term)
        {
            bool reflection = term == 1, emission = term == 2 || term == 3;
            var shader = Shader.Find(shaderName);
            Assert.IsNotNull(shader);
            Assert.IsTrue(shader.isSupported);
            var material = new Material(shader);
            var mesh = new Mesh();
            var multiplier = new Texture2D(1, 1, TextureFormat.RGFloat, false, true);
            var gray = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
            var specMask = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
            var cube = new Cubemap(1, TextureFormat.RGBAFloat, false);
            var pixels = new Texture2D(8, 8, TextureFormat.RGBAFloat, false, true);
            var target = RenderTexture.GetTemporary(8, 8, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var commands = new CommandBuffer();
            var previousTarget = RenderTexture.active;
            bool previousExposure = Shader.IsKeywordEnabled("_EXPOSURE");
            string[] fogKeywords = { "FOG_LINEAR", "FOG_EXP", "FOG_EXP2" };
            var savedFog = new bool[fogKeywords.Length];
            for (int i = 0; i < fogKeywords.Length; i++) savedFog[i] = Shader.IsKeywordEnabled(fogKeywords[i]);
            string[] textures = { "_ExposureMultiplierTexture", "_GoF2ReflectionCube" };
            var savedTextures = new Texture[textures.Length];
            for (int i = 0; i < textures.Length; i++) savedTextures[i] = Shader.GetGlobalTexture(textures[i]);
            string[] vectors = { "_GoF2SunGamma", "_GoF2SunAmbient", "_GoF2HullRimColor", "_WorldSpaceCameraPos",
                "_MainLightColor", "_GoF2PlanetLight", "_GoF2PlanetColor", "_GoF2PlanetLinear", "_GoF2PbrLight", "_GlossyEnvironmentColor", "_MainLightPosition", "unity_LightData",
                "unity_SHAr", "unity_SHAg", "unity_SHAb", "unity_SHBr", "unity_SHBg", "unity_SHBb", "unity_SHC",
                "unity_FogColor", "unity_FogParams", "_ZBufferParams" };
            var savedVectors = new Vector4[vectors.Length];
            for (int i = 0; i < vectors.Length; i++) savedVectors[i] = Shader.GetGlobalVector(vectors[i]);
            float savedReflection = Shader.GetGlobalFloat("_GoF2HullReflection");
            float savedGlow = Shader.GetGlobalFloat("_GoF2SunGlow");
            try
            {
                multiplier.SetPixel(0, 0, new Color(exposure, 1f / exposure, 0f, 0f)); multiplier.Apply();
                gray.SetPixel(0, 0, new Color(0.2f, 0.2f, 0.2f, 1f)); gray.Apply();
                specMask.SetPixel(0, 0, new Color(0f, 0f, 0f, 1f)); specMask.Apply();
                for (int face = 0; face < 6; face++) cube.SetPixel((CubemapFace)face, 0, 0, new Color(0.2f, 0.2f, 0.2f, 1f));
                cube.Apply();
                bool hull = shaderName == "GoF2/Hull", lit = hull || shaderName == "Universal Render Pipeline/Lit";
                material.SetTexture("_MainTex", gray);
                material.SetTexture("_BaseMap", lit && term != 4 && term != 6 ? Texture2D.blackTexture : gray);
                material.SetColor("_BaseColor", Color.white);
                material.SetColor("_Color", Color.white);
                material.SetTexture("_EmissionMap", Texture2D.whiteTexture);
                material.SetColor("_EmissionColor", emission ? new Color(0.2f, 0.2f, 0.2f, 1f) : Color.black);
                material.SetFloat("_UseVertexColor", 0f);
                material.SetFloat("_Glow", 1f);
                material.SetFloat("_Cull", 0f);
                material.SetFloat("_Metallic", 0f);
                material.SetFloat("_Smoothness", 1f);
                material.SetFloat("_EnvironmentReflections", 0f);
                material.SetFloat("_SpecularHighlights", 0f);
                material.SetTexture("_MetallicGlossMap", specMask);
                if (lit)
                {
                    material.EnableKeyword("_METALLICSPECGLOSSMAP");
                    material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
                    material.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                }
                if (emission) material.EnableKeyword("_EMISSION");
                if (term == 3)
                {
                    material.EnableKeyword("_GOF2_PBR");
                    material.EnableKeyword("_SPECULAR_SETUP");
                }
                if (shaderName == "GoF2/KhadorFx")
                {
                    material.EnableKeyword("_SPRITE"); material.SetTexture("_Sheet", gray);
                    material.SetFloat("_Size", 0f); material.SetColor("_Tint", Color.white);
                }
                Shader.EnableKeyword("_EXPOSURE");
                foreach (string keyword in fogKeywords) Shader.DisableKeyword(keyword);
                Shader.SetGlobalTexture(textures[0], multiplier); Shader.SetGlobalTexture(textures[1], cube);
                for (int i = 0; i < vectors.Length; i++) Shader.SetGlobalVector(vectors[i], Vector4.zero);
                Shader.SetGlobalVector("_WorldSpaceCameraPos", new Vector4(0f, 0f, -10f, 1f));
                Shader.SetGlobalFloat("_GoF2HullReflection", reflection ? 1f : 0f);
                Shader.SetGlobalFloat("_GoF2SunGlow", 0f);
                if (term == 4 || term == 6)
                {
                    Shader.SetGlobalVector("_MainLightPosition", new Vector4(0f, 0f, -1f, 0f));
                    Shader.SetGlobalVector("_MainLightColor", Vector4.one);
                    Shader.SetGlobalVector("unity_LightData", new Vector4(0f, 0f, 1f, 0f));
                    if (term == 4) Shader.SetGlobalVector("_GoF2SunGamma", new Vector4(2f, 2f, 2f, 0f));
                }
                if (term == 5)
                {
                    Shader.EnableKeyword("FOG_EXP2");
                    Shader.SetGlobalVector("unity_FogParams", new Vector4(100f, 0f, 0f, 0f));
                    Shader.SetGlobalVector("unity_FogColor", new Vector4(0.2f, 0.2f, 0.2f, 1f));
                    Shader.SetGlobalVector("_ZBufferParams", new Vector4(0f, 0f, 0f, 1f));
                }
                mesh.vertices = new[] { new Vector3(-1,-1,0), new Vector3(-1,1,0), new Vector3(1,1,0), new Vector3(1,-1,0) };
                mesh.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
                mesh.tangents = new[] { new Vector4(1,0,0,-1), new Vector4(1,0,0,-1), new Vector4(1,0,0,-1), new Vector4(1,0,0,-1) };
                mesh.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
                mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
                mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                commands.SetRenderTarget(target); commands.ClearRenderTarget(true, true, Color.black);
                commands.SetViewProjectionMatrices(Matrix4x4.identity, Matrix4x4.identity);
                commands.DrawMesh(mesh, Matrix4x4.identity, material, 0, 0);
                Graphics.ExecuteCommandBuffer(commands);
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 8, 8), 0, 0); pixels.Apply();
                Color actual = pixels.GetPixel(4, 4);
                // The old cube equation returns 0.2 at EV0. URP17.7 migrated EV0 to -log2(PI), compensating BRDF/PI.
                // Legacy custom terms must retain 0.2 at that migrated default, with ordinary EV changes around it.
                float expected = lit ? (term > 0 ? 0.2f * exposure / Mathf.PI : 0f) : 0.2f;
                if (term == 4)
                    expected = Mathf.GammaToLinearSpace(Mathf.Min(1f, Mathf.LinearToGammaSpace(0.2f * 0.96f) * 2f)) * exposure / Mathf.PI;
                if (term == 6) expected = 0.2f * 0.96f * exposure / Mathf.PI;
                for (int channel = 0; channel < 3; channel++)
                    Assert.That(actual[channel], Is.EqualTo(expected).Within(0.02f),
                        "the engine's off-by-PI migration must not multiply the game's legacy cubemap or authored unlit colors");
            }
            finally
            {
                for (int i = 0; i < textures.Length; i++) Shader.SetGlobalTexture(textures[i], savedTextures[i]);
                for (int i = 0; i < vectors.Length; i++) Shader.SetGlobalVector(vectors[i], savedVectors[i]);
                Shader.SetGlobalFloat("_GoF2HullReflection", savedReflection);
                Shader.SetGlobalFloat("_GoF2SunGlow", savedGlow);
                if (previousExposure) Shader.EnableKeyword("_EXPOSURE"); else Shader.DisableKeyword("_EXPOSURE");
                for (int i = 0; i < fogKeywords.Length; i++)
                    if (savedFog[i]) Shader.EnableKeyword(fogKeywords[i]); else Shader.DisableKeyword(fogKeywords[i]);
                RenderTexture.active = previousTarget;
                commands.Release(); RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(material); Object.DestroyImmediate(mesh); Object.DestroyImmediate(multiplier);
                Object.DestroyImmediate(gray); Object.DestroyImmediate(specMask); Object.DestroyImmediate(cube); Object.DestroyImmediate(pixels);
            }
        }
    }
}
