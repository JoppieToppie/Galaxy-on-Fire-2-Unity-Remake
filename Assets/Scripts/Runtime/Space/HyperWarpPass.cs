// HyperWarpPass.cs
// Remake, experimental (the user's request, 2026-12-12: "space distortion", a new look, not the Khador Slipstream's): the warp of
// the seamless planet jump (World.HyperJump, Data.HyperJumpTimeline) over the whole frame, a URP render-graph pass after the
// post-processing on the game's camera, drawn by Resources/GoF2PostFx/HyperWarp: space bent round the course (a lens that
// pinches the middle and stretches the edges, rings of distortion running out from the course, a slight twist), the picture
// smeared outward from the course into streaks, its colours split at the edges, light tearing past in thin lines. No flash:
// the planet ahead must be seen growing through it (the user, 2026-12-12). Nothing of it draws at strength 0, so the pass is
// queued only while a jump runs.

using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace GoF2Remake.Visuals
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class HyperWarpPass : ScriptableRenderPass
    {
        static readonly int CenterId = Shader.PropertyToID("_WarpCenter"), StrengthId = Shader.PropertyToID("_WarpStrength"),
                            FlowId = Shader.PropertyToID("_WarpFlow"), AspectId = Shader.PropertyToID("_WarpAspect");
        static HyperWarpPass instance;
        static bool installed;
        Material material;

        /// <summary>Set every frame by the jump: 0 = off.</summary>
        public static float Strength;
        /// <summary>The course (world direction): the warp's centre is where it meets the screen.</summary>
        public static Vector3 Course = Vector3.forward;
        /// <summary>The warp's own clock (seconds), carried over the swap so its rings don't jump.</summary>
        public static float Flow;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Strength = Flow = 0f; Course = Vector3.forward; }

        /// <summary>The shader runs here (the jump falls back to the original's without it).</summary>
        public static bool Available
        {
            get
            {
                var shader = Resources.Load<Shader>("GoF2PostFx/HyperWarp");
                return shader != null && shader.isSupported;
            }
        }

        /// <summary>Queues the pass for the game's camera while a jump warps it (Bootstrap).</summary>
        public static void Install()
        {
            if (installed) return;
            installed = true;
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        }

        static void OnBeginCamera(ScriptableRenderContext context, Camera cam)
        {
            if (Strength <= 0.001f) return;
            if (cam.cameraType != CameraType.Game || cam.targetTexture != null || cam != Camera.main) return;
            var data = cam.GetUniversalAdditionalCameraData();
            if (data == null || !data.renderPostProcessing || data.renderType != CameraRenderType.Base || data.scriptableRenderer == null) return;
            instance ??= new HyperWarpPass();
            if (instance.material == null)
            {
                var shader = Resources.Load<Shader>("GoF2PostFx/HyperWarp");
                if (shader == null || !shader.isSupported) return;
                instance.material = CoreUtils.CreateEngineMaterial(shader);
            }
            // The course on screen; behind the camera (it never is in a jump) the middle.
            Vector3 vp = cam.WorldToViewportPoint(cam.transform.position + Course * 1000f);
            var centre = vp.z > 0f ? new Vector2(Mathf.Clamp(vp.x, -0.5f, 1.5f), Mathf.Clamp(vp.y, -0.5f, 1.5f)) : new Vector2(0.5f, 0.5f);
            instance.material.SetVector(CenterId, centre);
            instance.material.SetFloat(StrengthId, Mathf.Clamp01(Strength));
            instance.material.SetFloat(FlowId, Flow);
            instance.material.SetFloat(AspectId, cam.aspect);
            data.scriptableRenderer.EnqueuePass(instance);
        }

        HyperWarpPass()
        {
            renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
            requiresIntermediateTexture = true;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var resources = frameData.Get<UniversalResourceData>();
            if (resources.isActiveTargetBackBuffer || material == null) return;
            var source = resources.activeColorTexture;
            var desc = renderGraph.GetTextureDesc(source);
            desc.name = "HyperWarp Scene";
            desc.clearBuffer = false;
            desc.msaaSamples = MSAASamples.None;
            desc.depthBufferBits = DepthBits.None;
            var copy = renderGraph.CreateTexture(desc);
            renderGraph.AddBlitPass(source, copy, Vector2.one, Vector2.zero, passName: "HyperWarp Copy");
            renderGraph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(copy, source, material, 0), "HyperWarp");
        }
    }
}
