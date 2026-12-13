using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace GoF2Remake.Tests
{
    public class WorldFxExposureTests
    {
        [TestCase("GoF2/EmissiveCube", 0.25f, false, true)]
        [TestCase("GoF2/EmissiveCube", 1f, false, true)]
        [TestCase("GoF2/EmissiveCube", 4f, false, true)]
        [TestCase("GoF2/EmissiveCube", 1f, false, false)]
        [TestCase("GoF2/EmissiveCube", 0.25f, true, true)]
        [TestCase("GoF2/EmissiveCube", 1f, true, true)]
        [TestCase("GoF2/EmissiveCube", 4f, true, true)]
        [TestCase("GoF2/EmissiveCube", 1f, true, false)]
        [TestCase("GoF2/FxFog", 0.25f, false, true)]
        [TestCase("GoF2/FxFog", 1f, false, true)]
        [TestCase("GoF2/FxFog", 4f, false, true)]
        [TestCase("GoF2/FxFog", 1f, false, false)]
        [TestCase("GoF2/AdditiveOnTop", 0.25f, false, true)]
        [TestCase("GoF2/AdditiveOnTop", 1f, false, true)]
        [TestCase("GoF2/AdditiveOnTop", 4f, false, true)]
        [TestCase("GoF2/AdditiveOnTop", 1f, false, false)]
        [TestCase("GoF2/KhadorFx", 0.25f, false, true)]
        [TestCase("GoF2/KhadorFx", 1f, false, true)]
        [TestCase("GoF2/KhadorFx", 4f, false, true)]
        [TestCase("GoF2/KhadorFx", 1f, false, false)]
        public void AuthoredUnlitEffectsKeepTheirLegacyColors(string shaderName, float exposure, bool reflection, bool exposureEnabled)
        {
            var shader = Shader.Find(shaderName);
            Assert.IsNotNull(shader);
            Assert.IsTrue(shader.isSupported);
            var material = new Material(shader);
            var mesh = new Mesh();
            var multiplier = new Texture2D(1, 1, TextureFormat.RGFloat, false, true);
            var scene = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
            var dissolve = new Texture2D(1, 1, TextureFormat.RGBA32, false, true);
            var cube = new Cubemap(1, TextureFormat.RGBAFloat, false);
            var pixels = new Texture2D(8, 8, TextureFormat.RGBAFloat, false, true);
            var target = RenderTexture.GetTemporary(8, 8, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var commands = new CommandBuffer();
            var previousTarget = RenderTexture.active;
            bool previousKeyword = Shader.IsKeywordEnabled("_EXPOSURE");
            string[] textures = { "_ExposureMultiplierTexture", "_GoF2CloakScene", "_GoF2ReflectionCube" };
            var previousTextures = new Texture[textures.Length];
            for (int i = 0; i < textures.Length; i++) previousTextures[i] = Shader.GetGlobalTexture(textures[i]);
            string[] vectors = { "_GoF2SunGamma", "_GoF2HullRimColor", "_WorldSpaceCameraPos", "_MainLightColor" };
            var previousVectors = new Vector4[vectors.Length];
            for (int i = 0; i < vectors.Length; i++) previousVectors[i] = Shader.GetGlobalVector(vectors[i]);
            float previousReflection = Shader.GetGlobalFloat("_GoF2HullReflection");
            try
            {
                multiplier.SetPixel(0, 0, new Color(exposure, 1f / exposure, 0f, 0f)); multiplier.Apply();
                scene.SetPixel(0, 0, new Color(0.2f, 0.2f, 0.2f, 1f)); scene.Apply();
                dissolve.SetPixel(0, 0, new Color(0.12f, 0.12f, 0.12f, 1f)); dissolve.Apply();
                for (int face = 0; face < 6; face++) cube.SetPixel((CubemapFace)face, 0, 0, new Color(0.2f, 0.2f, 0.2f, 1f));
                cube.Apply();
                material.SetTexture("_MainTex", reflection ? Texture2D.blackTexture : scene);
                material.SetColor("_Color", Color.white);
                material.SetFloat("_UseVertexColor", 0f);
                material.SetFloat("_Glow", 1f);
                if (reflection) material.SetTexture("_MetallicGlossMap", Texture2D.whiteTexture);
                if (shaderName == "GoF2/KhadorFx")
                {
                    material.EnableKeyword("_SPRITE");
                    material.SetTexture("_Sheet", scene);
                    material.SetFloat("_Size", 0f);
                    material.SetColor("_Tint", Color.white);
                }
                if (exposureEnabled) Shader.EnableKeyword("_EXPOSURE"); else Shader.DisableKeyword("_EXPOSURE");
                Shader.SetGlobalTexture(textures[0], multiplier); Shader.SetGlobalTexture(textures[2], cube);
                Shader.SetGlobalVector(vectors[0], Vector4.zero); Shader.SetGlobalVector(vectors[1], Vector4.zero);
                Shader.SetGlobalVector(vectors[2], new Vector4(0f, 0f, -10f, 1f)); Shader.SetGlobalVector(vectors[3], Vector4.zero);
                Shader.SetGlobalFloat("_GoF2HullReflection", reflection ? 1f : 0f);
                mesh.vertices = new[] { new Vector3(-1,-1,0), new Vector3(-1,1,0), new Vector3(1,1,0), new Vector3(1,-1,0) };
                mesh.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
                mesh.tangents = new[] { new Vector4(1,0,0,-1), new Vector4(1,0,0,-1), new Vector4(1,0,0,-1), new Vector4(1,0,0,-1) };
                mesh.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
                mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                commands.SetRenderTarget(target);
                commands.ClearRenderTarget(true, true, Color.black);
                commands.SetViewProjectionMatrices(Matrix4x4.identity, Matrix4x4.identity);
                commands.DrawMesh(mesh, Matrix4x4.identity, material, 0, 0);
                Graphics.ExecuteCommandBuffer(commands);
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 8, 8), 0, 0); pixels.Apply();
                var actual = pixels.GetPixel(4, 4);
                var expected = new Color(0.2f, 0.2f, 0.2f, 1f);
                for (int channel = 0; channel < 3; channel++)
                    Assert.That(actual[channel], Is.EqualTo(expected[channel]).Within(0.015f),
                        "authored unlit colors follow URP Unlit, independent of the BRDF exposure compensation");
            }
            finally
            {
                for (int i = 0; i < textures.Length; i++) Shader.SetGlobalTexture(textures[i], previousTextures[i]);
                for (int i = 0; i < vectors.Length; i++) Shader.SetGlobalVector(vectors[i], previousVectors[i]);
                Shader.SetGlobalFloat("_GoF2HullReflection", previousReflection);
                if (previousKeyword) Shader.EnableKeyword("_EXPOSURE"); else Shader.DisableKeyword("_EXPOSURE");
                RenderTexture.active = previousTarget;
                commands.Release(); RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(material); Object.DestroyImmediate(mesh); Object.DestroyImmediate(multiplier);
                Object.DestroyImmediate(scene); Object.DestroyImmediate(dissolve); Object.DestroyImmediate(cube); Object.DestroyImmediate(pixels);
            }
        }
    }
}
