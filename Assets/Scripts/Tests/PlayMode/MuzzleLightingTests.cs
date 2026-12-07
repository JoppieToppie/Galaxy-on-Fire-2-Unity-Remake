using System.Collections;
using System.Collections.Generic;
using System.IO;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;

namespace GoF2Remake.Tests
{
    public class MuzzleLightingTests : PlayModeTest
    {
        [UnityTest]
        public IEnumerator PlayerMuzzleLightChangesTheRenderedHull()
        {
            using var setting = new SettingsScope<bool>(() => Settings.MuzzleLights, v => Settings.MuzzleLights = v);
            FreePlayAt(0);
            yield return Load("Space");
            var level = Find<SpaceLevel>();
            level.EndStartSequence();
            yield return null;
            var rigs = Get<IList>(level.Weapons, "rigs");
            var visuals = new List<GunRig>();
            foreach (object rig in rigs)
            {
                var v = Get<GunRig>(rig, "visuals");
                if (!v.gun.isSecondary && Get<List<Light>>(v, "muzzleLights").Count > 0) visuals.Add(v);
            }
            Assert.Greater(visuals.Count, 0, "the actual mounted player guns have muzzle lights");
            var cam = level.MainCamera;
            var data = cam.GetUniversalAdditionalCameraData();
            var (pos, rot, target) = (cam.transform.position, cam.transform.rotation, cam.targetTexture);
            var post = data.renderPostProcessing;
            var aa = data.antialiasing;
            var active = RenderTexture.active;
            var rt = new RenderTexture(480, 270, 24, RenderTextureFormat.ARGBFloat);
            var image = new Texture2D(480, 270, TextureFormat.RGBAFloat, false, true);
            try
            {
                var player = level.Player.transform;
                cam.transform.position = player.position + player.forward * 12f + player.right * 12f + player.up * 7f;
                cam.transform.LookAt(player.position);
                data.renderPostProcessing = false;
                data.antialiasing = AntialiasingMode.None;
                cam.targetTexture = rt;
                Color[] Read()
                {
                    cam.Render();
                    RenderTexture.active = rt;
                    image.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                    image.Apply();
                    return image.GetPixels();
                }
                Settings.MuzzleLights = false;
                foreach (var v in visuals) v.OnShot();
                Read(); // warm the camera and shader variants before the comparison
                var off = Read();
                Settings.MuzzleLights = true;
                foreach (var v in visuals) v.OnShot();
                var on = Read();
                double brighter = 0;
                int changed = 0;
                for (int i = 0; i < off.Length; i++)
                {
                    float delta = on[i].r + on[i].g + on[i].b - off[i].r - off[i].g - off[i].b;
                    if (delta > 0.001f) { brighter += delta; changed++; }
                }
                string folder = System.Environment.GetEnvironmentVariable("GOF2_AUDIT_CAPTURE");
                if (!string.IsNullOrEmpty(folder))
                {
                    Directory.CreateDirectory(folder);
                    var png = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                    try
                    {
                        png.SetPixels(off); png.Apply(); File.WriteAllBytes(Path.Combine(folder, "muzzle_off.png"), png.EncodeToPNG());
                        png.SetPixels(on); png.Apply(); File.WriteAllBytes(Path.Combine(folder, "muzzle_on.png"), png.EncodeToPNG());
                    }
                    finally { Object.DestroyImmediate(png); }
                }
                Debug.Log($"Muzzle lighting rendered difference: {changed} brighter pixels, total RGB delta {brighter:0.000}");
                Assert.Greater(changed, 20, "enabling the option must visibly illuminate actual hull geometry");
                Assert.Greater(brighter, 0.1, "the rendered comparison holds camera, flash geometry and simulation time fixed");
            }
            finally
            {
                data.renderPostProcessing = post;
                data.antialiasing = aa;
                cam.targetTexture = target;
                cam.transform.SetPositionAndRotation(pos, rot);
                RenderTexture.active = active;
                rt.Release();
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(image);
            }
        }
    }
}
