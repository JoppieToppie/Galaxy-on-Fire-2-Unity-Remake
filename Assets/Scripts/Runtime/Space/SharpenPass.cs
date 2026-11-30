// SharpenPass.cs
// Remake (#334, players' request 2026-11-16): Options > Graphics "Sharpening" (Settings.Sharpening, 0 = off): AMD's
// Contrast Adaptive Sharpening on every GPU (Resources/GoF2PostFx/Sharpen), where NVIDIA Image Scaling's sharpening
// (PictureFiltersPass) needs Streamline. A URP render-graph pass after the post-processing (and after the picture filters)
// on every screen camera with post-processing, like ClassicBloomPass: the picture into a new texture through the shader,
// which then is the camera colour. Not with HDR output (CAS takes the SDR picture).

using GoF2Remake.Data;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace GoF2Remake.Visuals
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class SharpenPass : ScriptableRenderPass
    {
        static readonly int Params = Shader.PropertyToID("_SharpenParams");
        static SharpenPass instance;
        static bool installed;
        Material material;

        /// <summary>Queues the pass for every screen camera while the option is on (Bootstrap).</summary>
        public static void Install()
        {
            if (installed) return;
            installed = true;
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        }

        static void OnBeginCamera(ScriptableRenderContext context, Camera cam)
        {
            if (Settings.Sharpening <= 0.005f || cam.cameraType != CameraType.Game || cam.targetTexture != null) return;
            var data = cam.GetUniversalAdditionalCameraData();
            if (data == null || !data.renderPostProcessing || data.renderType != CameraRenderType.Base || data.scriptableRenderer == null) return;
            instance ??= new SharpenPass();
            if (instance.material == null)
            {
                var shader = Resources.Load<Shader>("GoF2PostFx/Sharpen");
                if (shader == null || !shader.isSupported) return;
                instance.material = CoreUtils.CreateEngineMaterial(shader);
            }
            data.scriptableRenderer.EnqueuePass(instance);
        }

        SharpenPass()
        {
            renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing + 2;   // (after the picture filters)
            requiresIntermediateTexture = true;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var resources = frameData.Get<UniversalResourceData>();
            var cameraData = frameData.Get<UniversalCameraData>();
            if (resources.isActiveTargetBackBuffer || material == null || cameraData.isHDROutputActive) return;
            var source = resources.activeColorTexture;
            if (!source.IsValid()) return;
            var desc = renderGraph.GetTextureDesc(source);
            if (desc.width <= 0 || desc.height <= 0) return;
            material.SetVector(Params, new Vector4(1f / desc.width, 1f / desc.height, Mathf.Clamp01(Settings.Sharpening), 0f));
            desc.name = "Sharpen";
            desc.clearBuffer = false;
            desc.msaaSamples = MSAASamples.None;
            desc.depthBufferBits = DepthBits.None;
            var sharpened = renderGraph.CreateTexture(desc);
            renderGraph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(source, sharpened, material, 0), "Sharpen");
            resources.cameraColor = sharpened;
        }
    }
}
