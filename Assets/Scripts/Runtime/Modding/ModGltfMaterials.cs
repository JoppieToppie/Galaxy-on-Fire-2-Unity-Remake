// ModGltfMaterials.cs
// glTFast's material generator for mods' models: every glTF material becomes a copy of the game's URP Lit templates
// (ModMaterials.FromGltf) instead of glTFast's own shader graphs, which builds wouldn't carry. 'images' gives the textures
// the mods' loader made for the GLB's images (ModGltf: the texture index, its role, and for a metallic-roughness map the
// material's metallic / roughness factors; null = glTFast's own).

using GLTFast;
using GLTFast.Logging;
using GLTFast.Materials;
using GLTFast.Schema;

namespace GoF2Remake.Modding
{
    public class ModGltfMaterials : IMaterialGenerator
    {
        readonly System.Func<int, ModGlbImages.Role, float, float, UnityEngine.Texture2D> images;
        readonly System.Collections.Generic.Dictionary<string, UnityEngine.Vector4> gof3;   // by material name (ModGlbImages)
        readonly System.Func<string, UnityEngine.Texture2D> gof3Cube;   // a material's GoF3 environment strip, by its name
        readonly System.Collections.Generic.Dictionary<string, ModGlbImages.Glow> glow;   // glow layers, by material name
        readonly System.Collections.Generic.Dictionary<string, ModGlbImages.Unlit> unlit;   // unlit looks, by material name

        readonly System.Collections.Generic.List<string> materialKeys;
        readonly System.Collections.Generic.Dictionary<MaterialBase, string> keys = new System.Collections.Generic.Dictionary<MaterialBase, string>();

        public ModGltfMaterials(System.Func<int, ModGlbImages.Role, float, float, UnityEngine.Texture2D> images = null,
            System.Collections.Generic.Dictionary<string, UnityEngine.Vector4> gof3 = null,
            System.Func<string, UnityEngine.Texture2D> gof3Cube = null,
            System.Collections.Generic.Dictionary<string, ModGlbImages.Glow> glow = null,
            System.Collections.Generic.Dictionary<string, ModGlbImages.Unlit> unlit = null, System.Collections.Generic.List<string> materialKeys = null)
        { this.images = images; this.gof3 = gof3; this.gof3Cube = gof3Cube; this.glow = glow; this.unlit = unlit; this.materialKeys = materialKeys; }

        public UnityEngine.Material GetDefaultMaterial(bool pointsSupport = false) => ModMaterials.Default();

        public UnityEngine.Material GenerateMaterial(MaterialBase gltfMaterial, IGltfReadable gltf, bool pointsSupport = false)
        {
            string key = gltfMaterial.name;
            if (materialKeys != null)
            {
                if (keys.Count == 0)
                    for (int i = 0; i < gltf.MaterialCount && i < materialKeys.Count; i++)
                        if (gltf.GetSourceMaterial(i) is MaterialBase material) keys[material] = materialKeys[i];
                keys.TryGetValue(gltfMaterial, out key);
            }
            return unlit != null && key != null && unlit.TryGetValue(key, out var u)
                ? ModMaterials.UnlitFromGltf(gltfMaterial, gltf, images, u) ?? ModMaterials.Default()
                : glow != null && key != null && glow.TryGetValue(key, out var g)
                ? ModMaterials.GlowFromGltf(gltfMaterial, gltf, images, g) ?? ModMaterials.Default()
                : ModMaterials.FromGltf(gltfMaterial, gltf, images,
                gof3 != null && key != null && gof3.TryGetValue(key, out var p) ? p : (UnityEngine.Vector4?)null,
                gof3Cube != null && key != null ? gof3Cube(key) : null);
        }

        public void SetLogger(ICodeLogger logger) { }
    }
}
