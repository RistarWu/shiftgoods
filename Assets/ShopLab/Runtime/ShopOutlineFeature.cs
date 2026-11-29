using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ShiftGame
{
    // URP 下的描边合成通道：替代 Built-in 的 [ImageEffectOpaque] OnRenderImage。
    // 商店的遮罩、阴影图集、圆角、描边数据由 ShopLights 在 beginCameraRendering 里用
    // CommandBuffer 立即提交；这里只负责把 EDGE / PEN 两个全屏通道写回相机颜色。
    //
    // 注意：ScriptableRenderPass 的旧式 Execute(context, ref RenderingData) 只在
    // URP 的 Render Graph 兼容模式（URP_COMPATIBILITY_MODE 宏）下存在。兼容模式开之前
    // 这里退化为空 Feature，等设置生效、脚本重编译后自动启用。
    public sealed class ShopOutlineFeature : ScriptableRendererFeature
    {
#if URP_COMPATIBILITY_MODE
        sealed class CompositePass : ScriptableRenderPass
        {
            RenderTexture copy;

            public CompositePass()
            {
                renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
            }

            public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
            {
                var camera = renderingData.cameraData.camera;
                var shop = camera.GetComponent<ShopLights>();
                if (shop == null)
                    return;

                var source = renderingData.cameraData.renderer.cameraColorTargetHandle;
                if (source == null)
                    return;

                int width = Mathf.Max(1, renderingData.cameraData.cameraTargetDescriptor.width);
                int height = Mathf.Max(1, renderingData.cameraData.cameraTargetDescriptor.height);
                if (copy == null || copy.width != width || copy.height != height)
                {
                    if (copy != null)
                    {
                        copy.Release();
                        DestroyImmediate(copy);
                    }

                    copy = new RenderTexture(width, height, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
                    {
                        name = "商店描边：相机颜色副本",
                        hideFlags = HideFlags.HideAndDontSave,
                        filterMode = FilterMode.Point,
                        wrapMode = TextureWrapMode.Clamp
                    };
                    copy.Create();
                }

                var cmd = CommandBufferPool.Get("商店描边合成");
                // 先把描边几何数据（ODATA）在同一时机提交，再做 EDGE/PEN 合成。
                shop.ExecuteOutlineData(context);
                // PEN 通道要同时读相机颜色并写回，先复制一份再合成。
                cmd.Blit(source, copy);
                shop.RenderOutline(cmd, copy, source);
                context.ExecuteCommandBuffer(cmd);
                CommandBufferPool.Release(cmd);
            }
        }

        CompositePass pass;

        public override void Create()
        {
            pass = new CompositePass();
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            var camera = renderingData.cameraData.camera;
            if (camera != null && camera.GetComponent<ShopLights>() != null)
                renderer.EnqueuePass(pass);
        }
#else
        public override void Create()
        {
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            // 兼容模式未启用：等待 setup 打开 Render Graph 兼容模式后重新编译。
        }
#endif
    }
}
