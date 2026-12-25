// CloakPass.cs
// The cloaked hulls (GoF2/Cloak, LightMode "GoF2Cloak") drawn after URP's transparent pass from a copy of the screen as it is
// then, the way the original does it: PaintCanvas::End3d draws every opaque, alpha and additive material first, then
// Engine::CopyFBO copies the frame into the refraction FBO (DrawFBOShader: a plain full-size copy), and only then the
// cloak's material type 0xe (BumpShaderCloak). So the original's cloaked hull refracts the ship's own lights, engine glow,
// shots and the sun's glare, displaced by up to 100 px by the normal map and moving with the wobble: the red patches that
// crawl over a cloaked ship (#47). The remake refracted URP's opaque texture, taken before the transparents, so the hull
// showed only the background. Only while something is cloaked (Request) and on screen (an NPC's cloak passes its hull
// renderers); enqueued from beginCameraRendering like BackdropPass. Phones copy the frame at half size (HalfCopy).

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace GoF2Remake.Visuals
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class CloakPass : ScriptableRenderPass
    {
        static readonly ShaderTagId Tag = new ShaderTagId("GoF2Cloak");
        static readonly ShaderTagId DepthAllTag = new ShaderTagId("GoF2CloakDepthAll");   // Modified
        static readonly ShaderTagId BlazeDepthTag = new ShaderTagId("GoF2BlazeDepth");
        static readonly ShaderTagId DepthOnlyTag = new ShaderTagId("DepthOnly");
        static readonly int SceneId = Shader.PropertyToID("_GoF2CloakScene");
        // owner -> the renderers it draws through the pass (null: counted as always on screen)
        static readonly Dictionary<object, Renderer[]> owners = new Dictionary<object, Renderer[]>();
        static CloakPass instance;
        static bool installed;

        /// <summary>A cloak in use ('on') or done: the pass runs while any is. 'shownBy' (remake, phones' fill rate): the
        /// pass runs for this one only while one of these renderers is on screen (Renderer.isVisible); null = always.</summary>
        public static void Request(object owner, bool on, Renderer[] shownBy = null)
        {
            if (owner == null) return;
            if (on) owners[owner] = shownBy; else owners.Remove(owner);
        }

        /// <summary>Any requested cloak or bubble on screen: an NPC's cloak out of view skips the copy of the frame.</summary>
        static bool AnyShown()
        {
            foreach (var rs in owners.Values)
            {
                if (rs == null) return true;
                foreach (var r in rs) if (r != null && r.isVisible) return true;
            }
            return false;
        }

        /// <summary>The frame's copy at half size on phones: the refraction bends it by up to 100 px and the shaders read it
        /// by normalized screen UV, so the smaller copy doesn't show; a full-size copy every frame is phones' fill rate.</summary>
        static bool HalfCopy => Application.isMobilePlatform;

        /// <summary>Modified (2026-11-17): the cloaked ships whose lights and glow are drawn against their hull's whole
        /// depth before the copy (CloakGlow.Defer), so the ones on its far side stay hidden and the near ones refract.</summary>
        static readonly Dictionary<object, GoF2Remake.Flight.CloakGlow> afterHull = new Dictionary<object, GoF2Remake.Flight.CloakGlow>();

        /// <summary>Modified: 'glow''s renderers drawn against the cloaked hulls' depth (null: no longer).</summary>
        public static void DrawAfterHull(object owner, GoF2Remake.Flight.CloakGlow glow)
        {
            if (owner == null) return;
            if (glow != null) afterHull[owner] = glow; else afterHull.Remove(owner);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOwners() { owners.Clear(); afterHull.Clear(); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            if (installed) return;
            installed = true;
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        }

        static void OnBeginCamera(ScriptableRenderContext context, Camera cam)
        {
            if (owners.Count == 0 || !AnyShown()) return;
            if (cam.cameraType != CameraType.Game && cam.cameraType != CameraType.SceneView) return;
            var data = cam.GetUniversalAdditionalCameraData();
            if (data == null || data.scriptableRenderer == null) return;
            instance ??= new CloakPass();
            depth ??= new DepthPass();
            data.scriptableRenderer.EnqueuePass(depth);
            data.scriptableRenderer.EnqueuePass(instance);
        }

        static DepthPass depth;

        /// <summary>Modified: the cloaked hulls' depth (LightMode "GoF2CloakDepth") before URP's transparents, so the ship's
        /// own lights and engine glow behind the hull stay hidden as on an uncloaked ship (the wing tips' light strips showed
        /// through the wings); after the skybox and the backdrop, which the hull's depth would otherwise hide. Only where
        /// the hull hasn't dissolved yet (GoF2/Cloak clips by the dissolve map against _AnimValue): a fully cloaked ship
        /// writes none, so the transparents behind it (shots, explosions, smoke, flames) are drawn into the copy it
        /// refracts as in the original, which draws the hull last with no depth before it, instead of a hole.</summary>
        sealed class DepthPass : ScriptableRenderPass
        {
            static readonly ShaderTagId DepthTag = new ShaderTagId("GoF2CloakDepth");

            public DepthPass()
            {
                renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
                requiresIntermediateTexture = true;   // see the CloakPass constructor
            }

            class Data { public RendererListHandle list; }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                var rendering = frameData.Get<UniversalRenderingData>();
                var camera = frameData.Get<UniversalCameraData>();
                var lights = frameData.Get<UniversalLightData>();
                if (resources.isActiveTargetBackBuffer) return;
                var drawing = RenderingUtils.CreateDrawingSettings(DepthTag, rendering, camera, lights, SortingCriteria.CommonOpaque);
                var list = renderGraph.CreateRendererList(new RendererListParams(rendering.cullResults, drawing, new FilteringSettings(RenderQueueRange.all)));
                using (var builder = renderGraph.AddRasterRenderPass<Data>("GoF2 Cloak Depth", out var data))
                {
                    data.list = list;
                    builder.UseRendererList(list);
                    builder.SetRenderAttachment(resources.activeColorTexture, 0);
                    builder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.ReadWrite);
                    builder.SetRenderFunc((Data d, RasterGraphContext ctx) => ctx.cmd.DrawRendererList(d.list));
                }
            }
        }

        /// <summary>Remake (#224): the pass asks for URP's intermediate colour texture (PreTransformGuard's way). Without it URP
        /// draws straight to the back buffer whenever nothing else needs that texture (render scale 100 % without MSAA: the
        /// usual phone settings when the Vulkan pre-transform guard isn't active, e.g. OpenGL ES), both passes return at their
        /// isActiveTargetBackBuffer check, and the cloaked hull and the emergency system's bubble were never drawn. Only while
        /// something is cloaked or shielded, so the extra blit costs nothing otherwise.</summary>
        CloakPass()
        {
            renderPassEvent = RenderPassEvent.AfterRenderingTransparents;
            requiresIntermediateTexture = true;
        }

        class PassData
        {
            public RendererListHandle list;
            public TextureHandle scene;
            public int cullingMask;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var resources = frameData.Get<UniversalResourceData>();
            var rendering = frameData.Get<UniversalRenderingData>();
            var camera = frameData.Get<UniversalCameraData>();
            var lights = frameData.Get<UniversalLightData>();
            if (resources.isActiveTargetBackBuffer) return;

            // Modified (2026-11-17): the cloaked hulls' whole depth, then the cloaked ships' own lights and glow
            // (CloakGlow.Defer) against it: those on the far side of the invisible hull stay hidden, the near ones go into
            // the copy below and are refracted (bent and wobbled) with the rest. The other transparents are drawn already.
            // The gamma blaze is drawn after transparents, so the normal opaque depth buffer is not enough: hulls made
            // from alpha/additive materials (and mod unlit hull parts) may not have written depth at their normal queue.
            // Draw the standard URP depth family here, plus the explicit mod-hull pass, before copying the scene that
            // BlazeHaze samples. The first pass keeps the existing cloaked-hull behaviour; the fallback covers every
            // ordinary ship, station and capital hull without changing their colour pass.
            var depthAll = RenderingUtils.CreateDrawingSettings(BlazeDepthTag, rendering, camera, lights, SortingCriteria.CommonOpaque);
            depthAll.SetShaderPassName(1, DepthOnlyTag);
            depthAll.SetShaderPassName(2, DepthAllTag);
            var depthList = renderGraph.CreateRendererList(new RendererListParams(rendering.cullResults, depthAll, new FilteringSettings(RenderQueueRange.all)));
            // Depth only, with no colour target bound: some shaders' DepthOnly passes write colour (EmissiveCube's and
            // Hull's ColorMask R), which would overwrite the scene's red channel before the copy below.
            using (var depthBuilder = renderGraph.AddRasterRenderPass<PassData>("GoF2 Blaze Depth", out var depthData))
            {
                depthData.list = depthList;
                depthBuilder.UseRendererList(depthList);
                depthBuilder.AllowPassCulling(false);
                depthBuilder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.ReadWrite);
                depthBuilder.SetRenderFunc((PassData d, RasterGraphContext ctx) => ctx.cmd.DrawRendererList(d.list));
            }
            using (var lightsBuilder = renderGraph.AddRasterRenderPass<PassData>("GoF2 Cloak Lights", out var lightsData))
            {
                lightsData.cullingMask = camera.camera.cullingMask;
                lightsBuilder.AllowPassCulling(false);
                lightsBuilder.SetRenderAttachment(resources.activeColorTexture, 0);
                lightsBuilder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.ReadWrite);
                lightsBuilder.SetRenderFunc((PassData d, RasterGraphContext ctx) =>
                {
                    var cmd = ctx.cmd;
                    foreach (var glow in afterHull.Values)
                        glow?.ForEachDeferred(r =>
                        {
                            if ((d.cullingMask & (1 << r.gameObject.layer)) == 0) return;
                            var mats = r.sharedMaterials;
                            for (int i = 0; i < mats.Length; i++)
                            {
                                var m = mats[i];
                                if (m == null) continue;
                                int pass = m.FindPass("Universal Forward");
                                if (pass < 0) pass = m.FindPass("UniversalForward");
                                if (pass < 0) pass = 0;
                                cmd.DrawRenderer(r, m, i, pass);
                            }
                        });
                });
            }

            // Engine::CopyFBO: the frame so far, full size (half on phones, HalfCopy; the blit scales it, bilinear).
            var desc = renderGraph.GetTextureDesc(resources.activeColorTexture);
            desc.name = "GoF2 Cloak Scene";
            desc.msaaSamples = MSAASamples.None;
            desc.depthBufferBits = DepthBits.None;
            desc.clearBuffer = false;
            if (HalfCopy)
            {
                desc.sizeMode = TextureSizeMode.Explicit;
                desc.width = Mathf.Max(1, desc.width / 2);
                desc.height = Mathf.Max(1, desc.height / 2);
                desc.filterMode = FilterMode.Bilinear;
            }
            var scene = renderGraph.CreateTexture(desc);
            renderGraph.AddBlitPass(resources.activeColorTexture, scene, Vector2.one, Vector2.zero, passName: "GoF2 Cloak Copy");

            var drawing = RenderingUtils.CreateDrawingSettings(Tag, rendering, camera, lights, SortingCriteria.CommonTransparent);
            var filtering = new FilteringSettings(RenderQueueRange.all);
            var list = renderGraph.CreateRendererList(new RendererListParams(rendering.cullResults, drawing, filtering));
            using (var builder = renderGraph.AddRasterRenderPass<PassData>("GoF2 Cloak", out var data))
            {
                data.list = list;
                data.scene = scene;
                builder.UseRendererList(list);
                builder.UseTexture(scene);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderAttachment(resources.activeColorTexture, 0);
                builder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.ReadWrite);
                builder.SetRenderFunc((PassData d, RasterGraphContext ctx) =>
                {
                    ctx.cmd.SetGlobalTexture(SceneId, d.scene);
                    ctx.cmd.DrawRendererList(d.list);
                });
            }
        }
    }
}
