using UnityEditor;
using UnityEngine;

// Cartoon FX Pack 自愈：让每人第一次打开工程时强制重导一次特效包。
//
// 背景：这个包里的 .vfx 依赖 VFX Graph 在导入时编译，编译结果只存在 Library 里、不进 git。
// 全新克隆首次导入时，图的编译产物可能是空的（组件、材质都在，但 GetFloat("Delay") 取不到，
// 特效完全不显示，且 Console 没有任何报错）。强制重导一次即可恢复。
//
// 每台机器只跑一次（EditorPrefs 记录），之后不再干扰。
[InitializeOnLoad]
public static class CFXSelfHeal
{
    const string PrefKey = "ShiftGoods.CFXSelfHeal.v1";
    const string PackPath = "Assets/VFX/Cartoon FX Pack";

    static CFXSelfHeal()
    {
        EditorApplication.delayCall += Run;
    }

    static void Run()
    {
        if (EditorPrefs.GetBool(PrefKey, false))
            return;

        // 工程里没有这个包就直接退出（例如别人用了裁剪版的仓库）。
        var graphs = AssetDatabase.FindAssets("t:VisualEffectAsset", new[] { PackPath });

        bool filesOnDisk = System.IO.Directory.Exists(PackPath + "/Source/Core/Graphs/Modules");
        if (graphs.Length == 0)
        {
            if (filesOnDisk)
            {
                Debug.LogError(
                    "[CFXSelfHeal] 特效包的文件在，但没有任何 VisualEffectAsset 被识别。" +
                    "说明工程没有装 Visual Effect Graph 包（或 Unity 版本与 6000.3.19f1 不一致）。\n" +
                    "请检查 Package Manager 里 com.unity.visualeffectgraph 是否为 17.3.0，" +
                    "并确认用 Unity 6000.3.19f1 打开本工程。");
                EditorPrefs.SetBool(PrefKey, true);
            }
            return;
        }

        Debug.Log($"[CFXSelfHeal] 首次打开：强制重导 Cartoon FX Pack（{graphs.Length} 个图）…");
        AssetDatabase.ImportAsset(
            PackPath,
            ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate);

        EditorPrefs.SetBool(PrefKey, true);

        // 立刻验证图是否真的编译出来了，避免"看起来修好了其实没修"。
        var probe = AssetDatabase.LoadAssetAtPath<UnityEngine.VFX.VisualEffectAsset>(
            PackPath + "/Source/Core/Graphs/Modules/Effect.vfx");
        if (probe == null)
        {
            Debug.LogWarning("[CFXSelfHeal] 找不到 Effect.vfx，跳过校验。");
            return;
        }

        var go = new GameObject("CFXSelfHealProbe");
        try
        {
            var ve = go.AddComponent<UnityEngine.VFX.VisualEffect>();
            ve.visualEffectAsset = probe;
            if (ve.HasFloat("Delay"))
            {
                Debug.Log("[CFXSelfHeal] 特效图编译正常（Delay 属性存在）。");
            }
            else
            {
                Debug.LogError(
                    "[CFXSelfHeal] 特效图仍然是空的：请确认 Unity 版本为 6000.3.19f1，" +
                    "并在 Package Manager 里确认已安装 Visual Effect Graph 17.3.0，" +
                    "然后右键 Assets/VFX/Cartoon FX Pack → Reimport。");
            }
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
    }
}
