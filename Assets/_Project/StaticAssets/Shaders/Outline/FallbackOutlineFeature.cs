using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public sealed class FallbackOutlineFeature : ScriptableRendererFeature
{
    [SerializeField] private Shader maskShader;
    private OutlinePass pass;

    public override void Create()
    {
        pass?.Dispose();
#if !BITCRAFT_LINEWORK
        if (maskShader)
            pass = new OutlinePass(maskShader);
#endif
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
#if !BITCRAFT_LINEWORK
        var camera = renderingData.cameraData.camera;
        if (pass != null && camera.cameraType == CameraType.Game && camera.CompareTag("MainCamera") &&
            OutlineManager.TryGetFallbackMasks(out _, out _))
            renderer.EnqueuePass(pass);
#endif
    }

    protected override void Dispose(bool disposing) => pass?.Dispose();

    private sealed class OutlinePass : ScriptableRenderPass
    {
        private static readonly List<ShaderTagId> PassTags = new()
        {
            new ShaderTagId("UniversalForward"),
            new ShaderTagId("UniversalForwardOnly"),
            new ShaderTagId("UniversalGBuffer"),
            new ShaderTagId("SRPDefaultUnlit"),
        };
        private static readonly int CheckDepth = Shader.PropertyToID("_BitcraftOutlineCheckDepth");
        private static readonly int CheckCutout = Shader.PropertyToID("_BitcraftOutlineCheckCutout");
        private static readonly int MaskPixelSize = Shader.PropertyToID("_BitcraftOutlineMaskPixelSize");
        private static readonly RenderQueueRange CutoutQueue = new((int)RenderQueue.AlphaTest, (int)RenderQueue.GeometryLast);
        private static readonly RenderQueueRange SolidQueue = new(0, (int)RenderQueue.AlphaTest - 1);

        private readonly Material composite;
        private readonly Shader shader;
        private RTHandle mask;
        private Vector4 pixelSize;

        public OutlinePass(Shader shader)
        {
            this.shader = shader;
            composite = CoreUtils.CreateEngineMaterial(shader);
            renderPassEvent = RenderPassEvent.AfterRenderingTransparents;
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        public override void OnCameraSetup(CommandBuffer cmd, ref RenderingData renderingData)
        {
            var descriptor = renderingData.cameraData.cameraTargetDescriptor;
            descriptor.graphicsFormat = GraphicsFormat.R8_UNorm;
            descriptor.depthBufferBits = 0;
            descriptor.msaaSamples = 1;
            descriptor.bindMS = false;
            RenderingUtils.ReAllocateIfNeeded(ref mask, descriptor, FilterMode.Point, TextureWrapMode.Clamp,
                name: "_BitcraftOutlineMask");
            pixelSize = new Vector4(1f / descriptor.width, 1f / descriptor.height, 0, 0);
            ConfigureTarget(mask);
            ConfigureClear(ClearFlag.Color, Color.clear);
        }

        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
#if !BITCRAFT_LINEWORK
            if (!OutlineManager.TryGetFallbackMasks(out uint depthTested, out uint throughGeometry))
                return;

            var cmd = CommandBufferPool.Get("BitCraft Hover Outline");
            try
            {
                var draw = CreateDrawingSettings(PassTags, ref renderingData, SortingCriteria.None);
                draw.overrideShader = shader;
                DrawMask(context, cmd, ref renderingData, ref draw, depthTested, true);
                DrawMask(context, cmd, ref renderingData, ref draw, throughGeometry, false);

                cmd.SetGlobalVector(MaskPixelSize, pixelSize);
                Blitter.BlitCameraTexture(cmd, mask, renderingData.cameraData.renderer.cameraColorTargetHandle, composite, 1);
                context.ExecuteCommandBuffer(cmd);
            }
            finally
            {
                CommandBufferPool.Release(cmd);
            }
#endif
        }

        private static void DrawMask(ScriptableRenderContext context, CommandBuffer cmd, ref RenderingData data,
            ref DrawingSettings draw, uint renderingLayers, bool checkDepth)
        {
            if (renderingLayers == 0)
                return;

            // Use the source material's albedo and cutoff on alpha-tested foliage instead of outlining its cards.
            cmd.SetGlobalFloat(CheckDepth, checkDepth ? 1 : 0);
            cmd.SetGlobalFloat(CheckCutout, 0);
            context.ExecuteCommandBuffer(cmd);
            cmd.Clear();
            var filter = new FilteringSettings(SolidQueue, renderingLayerMask: renderingLayers);
            context.DrawRenderers(data.cullResults, ref draw, ref filter);
            filter.renderQueueRange = RenderQueueRange.transparent;
            context.DrawRenderers(data.cullResults, ref draw, ref filter);

            cmd.SetGlobalFloat(CheckCutout, 1);
            context.ExecuteCommandBuffer(cmd);
            cmd.Clear();
            filter.renderQueueRange = CutoutQueue;
            context.DrawRenderers(data.cullResults, ref draw, ref filter);
        }

        public void Dispose()
        {
            mask?.Release();
            CoreUtils.Destroy(composite);
        }
    }
}
