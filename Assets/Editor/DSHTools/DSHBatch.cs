using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// 批处理入口：Unity.exe -batchmode -projectPath ... -executeMethod DSHBatch.Run -quit
// 读取 Temp/dsh_step.txt 第一行作为步骤、第二行作为标签，步骤结果写入 Logs/URP-Port/batch.log。
public static class DSHBatch
{
    static string Root => Path.GetDirectoryName(Application.dataPath);
    static string StepFile => Path.Combine(Root, "Logs/URP-Port/dsh_step.txt");
    static string CommandFile => Path.Combine(Root, "Logs/URP-Port/dsh_cmd.txt");
    static string ResultFile => Path.Combine(Root, "Logs/URP-Port/dsh_result.txt");
    const string SettingsFolder = "Assets/Settings";
    const string PipelinePath = "Assets/Settings/ShopURP.asset";
    const string RendererPath = "Assets/Settings/ShopURP_Renderer.asset";

    public static void Run()
    {
        var lines = File.Exists(StepFile) ? File.ReadAllLines(StepFile) : Array.Empty<string>();
        var step = lines.Length > 0 ? lines[0].Trim() : "status";
        var tag = lines.Length > 1 ? lines[1].Trim() : "run";
        RunStep(step, tag);
    }

    // 活体编辑器指令通道：编辑器开着时轮询 Logs/URP-Port/dsh_cmd.txt，
    // 读取“步骤 + 标签”后执行，结果写进 dsh_result.txt。无需域重载或窗口焦点。
    [InitializeOnLoadMethod]
    static void HookPolling()
    {
        EditorApplication.update -= PollCommand;
        EditorApplication.update += PollCommand;
    }

    static double lastPoll;

    static void PollCommand()
    {
        if (EditorApplication.timeSinceStartup - lastPoll < 0.5) return;
        lastPoll = EditorApplication.timeSinceStartup;
        if (!File.Exists(CommandFile)) return;

        string[] lines = Array.Empty<string>();
        try
        {
            lines = File.ReadAllLines(CommandFile);
            File.Delete(CommandFile);
        }
        catch { return; }

        var step = lines.Length > 0 ? lines[0].Trim() : "status";
        var tag = lines.Length > 1 ? lines[1].Trim() : "run";
        RunStep(step, tag);
    }

    static void RunStep(string step, string tag)
    {
        var started = DateTime.Now;
        Debug.Log($"[DSHBatch] START step={step} tag={tag}");
        try
        {
            switch (step)
            {
                case "setup": Setup(); break;
                case "capture": Capture(tag); break;
                case "status": Status(); break;
                case "baseline": Baseline(tag); break;
                case "fx": CaptureFx(tag); break;
                case "vfxdebug": VfxDebug(); break;
                case "auditl1": AuditL1(); break;
                case "diagl1": DiagnoseL1(tag); break;
                case "outline": SetOutline(tag == "on"); break;
                case "dumpoutline": DumpOutline(tag); break;
                case "convert": ConvertMaterials(); break;
                case "bh": CosmicPortalBlackHole.Run(tag); break;
                case "all": Setup(); Status(); Capture(tag); break;
                default: Debug.LogError($"[DSHBatch] unknown step '{step}'"); break;
            }
            AssetDatabase.SaveAssets();
            File.WriteAllText(ResultFile, $"OK {step} {tag} {DateTime.Now:HH:mm:ss} ({(DateTime.Now - started).TotalSeconds:F1}s)\n");
        }
        catch (Exception e)
        {
            Debug.LogError($"[DSHBatch] FAILED: {e}");
            File.WriteAllText(ResultFile, $"FAIL {step} {tag}\n{e}\n");
        }
        Debug.Log("[DSHBatch] DONE");
    }

    // 用 Built-in 着色器渲染一套基线图，再恢复 URP 移植版。
    static void Baseline(string tag)
    {
        var shader = Path.Combine(Root, "Assets/ShopLab/Shaders/ShopSurface.shader");
        var builtin = Path.Combine(Root, "Logs/URP-Port/ShopSurface.builtin.bak");
        var ported = Path.Combine(Root, "Logs/URP-Port/ShopSurface.urp.shader");
        try
        {
            File.Copy(builtin, shader, true);
            AssetDatabase.ImportAsset("Assets/ShopLab/Shaders/ShopSurface.shader", ImportAssetOptions.ForceUpdate);
            Capture(string.IsNullOrEmpty(tag) ? "baseline" : tag);
        }
        finally
        {
            File.Copy(ported, shader, true);
            AssetDatabase.ImportAsset("Assets/ShopLab/Shaders/ShopSurface.shader", ImportAssetOptions.ForceUpdate);
        }
    }

    // ------------------------------------------------------------------ setup
    static void Setup()
    {
        if (!AssetDatabase.IsValidFolder(SettingsFolder))
            AssetDatabase.CreateFolder("Assets", "Settings");

        var rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
        if (rendererData == null)
        {
            rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
            // 与 URP 菜单创建流程一致：先把内置资源（postProcessData 等）补齐。
            UnityEngine.Rendering.ResourceReloader.ReloadAllNullIn(
                rendererData, "Packages/com.unity.render-pipelines.universal/");
            AssetDatabase.CreateAsset(rendererData, RendererPath);
            Debug.Log($"[DSHBatch] created renderer data: {RendererPath}");
        }

        // 注册商店描边合成 Feature（幂等）。
        var existing = rendererData.rendererFeatures.FirstOrDefault(f => f is ShiftGame.ShopOutlineFeature);
        if (existing == null)
        {
            var feature = ScriptableObject.CreateInstance<ShiftGame.ShopOutlineFeature>();
            feature.name = "Shop Outline";
            AssetDatabase.AddObjectToAsset(feature, rendererData);
            rendererData.rendererFeatures.Add(feature);
            EditorUtility.SetDirty(rendererData);
            Debug.Log("[DSHBatch] added ShopOutlineFeature to renderer");
        }
        else
        {
            Debug.Log($"[DSHBatch] ShopOutlineFeature already present: {existing.name}");
        }

        var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
        if (pipeline == null)
        {
            pipeline = UniversalRenderPipelineAsset.Create(rendererData);
            AssetDatabase.CreateAsset(pipeline, PipelinePath);
            Debug.Log($"[DSHBatch] created pipeline asset: {PipelinePath}");
        }

        pipeline.supportsCameraDepthTexture = true;
        pipeline.supportsCameraOpaqueTexture = false;
        pipeline.supportsHDR = true;
        EditorUtility.SetDirty(pipeline);

        GraphicsSettings.defaultRenderPipeline = pipeline;
        for (int i = 0; i < QualitySettings.names.Length; i++)
        {
            QualitySettings.SetQualityLevel(i, false);
            QualitySettings.renderPipeline = pipeline;
        }

        EnableRenderGraphCompatibilityMode();

        Debug.Log($"[DSHBatch] pipeline assigned: {GraphicsSettings.defaultRenderPipeline}");
        Debug.Log($"[DSHBatch] depthTexture={pipeline.supportsCameraDepthTexture} hdr={pipeline.supportsHDR} msaa={pipeline.msaaSampleCount}");
    }

    static void EnableRenderGraphCompatibilityMode()
    {
        // Unity 6.3 起 Render Graph 兼容模式是隐藏设置，只能通过脚本宏开启。
        // 这是让 ScriptableRenderPass.Execute(context, ref RenderingData) 与
        // CommandBuffer 路径继续可用的前提（商店的自定义 Pass 依赖它）。
        var target = NamedBuildTarget.FromBuildTargetGroup(BuildPipeline.GetBuildTargetGroup(EditorUserBuildSettings.activeBuildTarget));
        PlayerSettings.GetScriptingDefineSymbols(target, out string[] symbols);
        var list = new List<string>(symbols ?? Array.Empty<string>());
        if (list.Contains("URP_COMPATIBILITY_MODE"))
        {
            Debug.Log("[DSHBatch] URP_COMPATIBILITY_MODE already defined");
        }
        else
        {
            list.Add("URP_COMPATIBILITY_MODE");
            PlayerSettings.SetScriptingDefineSymbols(target, list.ToArray());
            Debug.Log($"[DSHBatch] URP_COMPATIBILITY_MODE defined for {target}");
        }

        // 同时给所有平台组加上，避免切平台后丢失。
        foreach (var t in new[] { NamedBuildTarget.Standalone, NamedBuildTarget.Android, NamedBuildTarget.iOS, NamedBuildTarget.WebGL })
        {
            PlayerSettings.GetScriptingDefineSymbols(t, out string[] other);
            var otherList = new List<string>(other ?? Array.Empty<string>());
            if (!otherList.Contains("URP_COMPATIBILITY_MODE"))
            {
                otherList.Add("URP_COMPATIBILITY_MODE");
                PlayerSettings.SetScriptingDefineSymbols(t, otherList.ToArray());
            }
        }
    }

    // ------------------------------------------------------------------ convert
    // 用 URP 官方的 MaterialUpgrader 把 Built-in 材质（Standard / Legacy 粒子等）转成 URP 等价物。
    // 商店的两支自定义着色器与已属于 URP 的材质跳过。
    static void ConvertMaterials()
    {
        var upgraders = UnityEditor.Rendering.MaterialUpgrader
            .FetchAllUpgradersForPipeline(typeof(UniversalRenderPipelineAsset));
        Debug.Log($"[DSHBatch] material upgraders = {upgraders.Count}");

        var skipShaders = new HashSet<Shader>
        {
            Shader.Find("Shift/商店二分"),
            Shader.Find("CartoonShader/Transparent")
        };

        int converted = 0, skipped = 0;
        var failed = new Dictionary<string, int>();

        foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets" }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null || mat.shader == null) continue;
            if (skipShaders.Contains(mat.shader) || mat.shader.name.StartsWith("Universal Render Pipeline")) { skipped++; continue; }

            string message = null;
            if (UnityEditor.Rendering.MaterialUpgrader.Upgrade(
                    mat, upgraders, UnityEditor.Rendering.MaterialUpgrader.UpgradeFlags.None, ref message))
            {
                converted++;
                EditorUtility.SetDirty(mat);
            }
            else
            {
                skipped++;
                var key = mat.shader.name;
                failed[key] = failed.TryGetValue(key, out int c) ? c + 1 : 1;
            }
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"[DSHBatch] materials converted={converted} skipped={skipped}");
        foreach (var kv in failed.OrderByDescending(k => k.Value).Take(15))
            Debug.Log($"[DSHBatch]   not upgradable: {kv.Key} x{kv.Value}");
    }

    // ------------------------------------------------------------------ status
    static void Status()
    {
        Debug.Log($"[DSHBatch] SRP = {GraphicsSettings.defaultRenderPipeline}");
        Debug.Log($"[DSHBatch] colorSpace = {PlayerSettings.colorSpace}, quality = {QualitySettings.names[QualitySettings.GetQualityLevel()]}");

        var shop = Shader.Find("Shift/商店二分");
        Debug.Log($"[DSHBatch] ShopSurface shader = {(shop == null ? "<NOT FOUND>" : shop.name)}, supported={shop?.isSupported}");
        if (shop != null)
        {
            var messages = ShaderUtil.GetShaderMessages(shop);
            var errors = messages.Where(m => m.severity.ToString() == "Error").ToArray();
            Debug.Log($"[DSHBatch] ShopSurface messages = {messages.Length}, errors = {errors.Length}");
            foreach (var e in messages.Take(12))
                Debug.LogWarning($"[SHADER-{e.severity}] {e.platform} {e.message} (line {e.line})");
        }

        // 列出所有材质里引用了商店着色的数量
        var guids = AssetDatabase.FindAssets("t:Material", new[] { "Assets" });
        int shopMats = 0;
        foreach (var g in guids)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g));
            if (mat != null && mat.shader == shop) shopMats++;
        }
        Debug.Log($"[DSHBatch] materials using ShopSurface = {shopMats}");

        // Cartoon FX Pack：检查 .vfx 是否真的导入了、是否带出暴露属性（之前 Delay 找不到就是没编译）。
        var vfxGuids = AssetDatabase.FindAssets("t:VisualEffectAsset", new[] { "Assets/VFX/Cartoon FX Pack" });
        Debug.Log($"[DSHBatch] VFX assets = {vfxGuids.Length}");
        foreach (var g in vfxGuids.Take(4))
        {
            var path = AssetDatabase.GUIDToAssetPath(g);
            var asset = AssetDatabase.LoadAssetAtPath<UnityEngine.VFX.VisualEffectAsset>(path);
            string props = "?";
            if (asset != null)
            {
                try
                {
                    var mi = typeof(UnityEngine.VFX.VisualEffectAsset).GetMethod(
                        "GetExposedProperties",
                        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    if (mi != null)
                    {
                        var r = mi.Invoke(asset, null);
                        var names = new List<string>();
                        if (r is System.Collections.IEnumerable en)
                            foreach (var o in en) names.Add(o?.ToString());
                        props = string.Join(",", names);
                    }
                }
                catch (Exception e) { props = "reflection failed: " + e.Message; }
            }
            Debug.Log($"[DSHBatch] VFX {Path.GetFileName(path)}: {(asset == null ? "NULL" : "OK")} props=[{props}]");
        }

        var fxPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/VFX/Cartoon FX Pack/Prefabs/Explosions/Gray/Explosion02 BOOM Gray.prefab");
        if (fxPrefab != null)
        {
            var effects = fxPrefab.GetComponentsInChildren<UnityEngine.VFX.VisualEffect>(true);
            Debug.Log($"[DSHBatch] FX prefab VisualEffect components = {effects.Length}");
            foreach (var ve in effects)
                Debug.Log($"[DSHBatch]   {ve.name}: asset={(ve.visualEffectAsset == null ? "NULL" : ve.visualEffectAsset.name)}");
        }
        else
        {
            Debug.LogWarning("[DSHBatch] FX prefab not found");
        }
    }

    // URP 下不能调用 Camera.Render()，用 RenderPipeline.SubmitRenderRequest。
    // 这里用反射，避免编辑器脚本因 API 版本差异编译失败（编译失败会让指令通道一起死掉）。
    static bool SubmitRenderRequestReflected(Camera cam, RenderTexture rt)
    {
        try
        {
            var urpType = Type.GetType("UnityEngine.Rendering.Universal.UniversalRenderPipeline, Unity.RenderPipelines.Universal.Runtime");
            var requestType = urpType?.GetNestedType("SingleCameraRequest");
            if (requestType == null) return false;

            var request = Activator.CreateInstance(requestType);
            requestType.GetField("destination")?.SetValue(request, rt);

            foreach (var m in typeof(RenderPipeline).GetMethods().Where(m => m.Name == "SubmitRenderRequest" && m.IsGenericMethodDefinition))
            {
                var args = m.GetParameters();
                if (args.Length != 2) continue;
                m.MakeGenericMethod(requestType).Invoke(null, new object[] { cam, request });
                return true;
            }
            return false;
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[DSHBatch] SubmitRenderRequest failed: {e.Message}");
            return false;
        }
    }

    // ------------------------------------------------------------------ outline
    // URP 下描边合成会在部分区域画出一大块黑色（PEN 通道画错），先在所有场景里关掉，
    // 保住"视觉不回归"；描边代码保留，等定位后再打开。
    static void SetOutline(bool enabled)
    {
        var scenes = AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Levels", "Assets/Scenes" })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => p.EndsWith(".unity"))
            .ToArray();
        foreach (var path in scenes)
        {
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var shops = UnityEngine.Object.FindObjectsByType<ShiftGame.ShopLights>(FindObjectsSortMode.None);
            if (shops.Length == 0) continue;
            foreach (var s in shops)
            {
                s.Outline.Enabled = enabled;
                EditorUtility.SetDirty(s);
            }
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            Debug.Log($"[DSHBatch] outline={(enabled ? "on" : "off")} in {path} ({shops.Length} rigs)");
        }
    }

    // 打开描边渲染一帧，然后把 ink/surface/eyeDepth/seeds 四张中间纹理导出成 PNG。
    static void DumpOutline(string tag)
    {
        var dir = Path.Combine(Root, "Logs/URP-Port/dump-" + (string.IsNullOrEmpty(tag) ? "x" : tag));
        Directory.CreateDirectory(dir);
        EditorSceneManager.OpenScene("Assets/Levels/L1.unity", OpenSceneMode.Single);
        var shop = UnityEngine.Object.FindObjectsByType<ShiftGame.ShopLights>(FindObjectsSortMode.None).FirstOrDefault();
        if (shop == null) { Debug.LogWarning("[DUMP] no ShopLights in L1"); return; }

        bool prev = shop.Outline.Enabled;
        shop.Outline.Enabled = true;
        Shoot(dir, "with-outline");
        shop.DumpOutline(dir);
        shop.Outline.Enabled = prev;
        Debug.Log($"[DUMP] wrote outline debug textures to {dir}");
    }

    // ------------------------------------------------------------------ diagl1
    // A/B：正常 / 关描边 / 整个 ShopLights 关掉，各截一张，定位 L1 顶部黑带是谁画的。
    static void DiagnoseL1(string tag)
    {
        var outDir = Path.Combine(Root, "Logs/URP-Port/renders-" + (string.IsNullOrEmpty(tag) ? "diagl1" : tag));
        Directory.CreateDirectory(outDir);
        EditorSceneManager.OpenScene("Assets/Levels/L1.unity", OpenSceneMode.Single);

        var shop = UnityEngine.Object.FindObjectsByType<ShiftGame.ShopLights>(FindObjectsSortMode.None).FirstOrDefault();
        Debug.Log($"[DIAG] ShopLights found: {(shop != null)}");

        Shoot(outDir, "a-normal");

        if (shop != null)
        {
            bool prevOutline = shop.Outline.Enabled;
            shop.Outline.Enabled = false;
            Shoot(outDir, "b-no-outline");
            shop.Outline.Enabled = prevOutline;
            Debug.Log($"[DIAG] outline was {prevOutline}");

            bool prevEnabled = shop.enabled;
            shop.enabled = false;
            Shoot(outDir, "c-no-shopl");
            shop.enabled = prevEnabled;
            Debug.Log($"[DIAG] shoplights enabled was {prevEnabled}");
        }

        Shoot(outDir, "d-final");
    }

    static void Shoot(string outDir, string name)
    {
        var cam = Camera.main;
        if (cam == null) { Debug.LogWarning("[DIAG] no camera"); return; }
        const int w = 1280, h = 720;
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        // 让相机自身的像素尺寸等于 RT，否则 ShopLights 的描边 RT 会按 Game 视图尺寸创建，
        // 与截图分辨率不一致，描边会画错（可能出现大块黑带）。
        var prevTarget = cam.targetTexture;
        cam.targetTexture = rt;
        if (!SubmitRenderRequestReflected(cam, rt))
        {
            cam.Render();
        }
        cam.targetTexture = prevTarget;
        var prevActive = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        File.WriteAllBytes(Path.Combine(outDir, name + ".png"), tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
        RenderTexture.active = prevActive;
        rt.Release();
        UnityEngine.Object.DestroyImmediate(rt);
        Debug.Log($"[DIAG] shot {name}");
    }

    // ------------------------------------------------------------------ vfxdebug
    // 直接看 .vfx 的导入产物里到底有没有编译出来的资源，以及组件能否拿到 Delay。
    static void VfxDebug()
    {
        const string path = "Assets/VFX/Cartoon FX Pack/Source/Core/Graphs/Modules/Effect.vfx";
        var all = AssetDatabase.LoadAllAssetsAtPath(path);
        Debug.Log($"[VFXDBG] sub-assets of Effect.vfx = {all.Length}");
        foreach (var o in all)
        {
            var type = o == null ? "<null>" : o.GetType().FullName;
            long bytes = 0;
            if (o is UnityEngine.Object uo)
            {
                try { bytes = UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(uo); } catch { }
            }
            Debug.Log($"[VFXDBG]   {type} name='{o?.name}' size={bytes}");
        }

        var asset = AssetDatabase.LoadAssetAtPath<UnityEngine.VFX.VisualEffectAsset>(path);
        Debug.Log($"[VFXDBG] asset = {(asset == null ? "NULL" : asset.GetType().FullName)}");

        var go = new GameObject("vfxdbg_probe");
        try
        {
            var ve = go.AddComponent<UnityEngine.VFX.VisualEffect>();
            ve.visualEffectAsset = asset;
            Debug.Log($"[VFXDBG] HasFloat(Delay) = {ve.HasFloat("Delay")}");
            Debug.Log($"[VFXDBG] HasFloat(Spawn Rate) = {ve.HasFloat("Spawn Rate")}");
            try { Debug.Log($"[VFXDBG] GetFloat(Delay) = {ve.GetFloat("Delay")}"); }
            catch (Exception e) { Debug.LogWarning($"[VFXDBG] GetFloat threw: {e.Message}"); }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(go);
        }
    }

    // ------------------------------------------------------------------ auditl1
    // 找出 L1 里可疑的 URP Lit 材质：没贴图或金属度拉满，在 URP 下会发黑。
    static void AuditL1()
    {
        EditorSceneManager.OpenScene("Assets/Levels/L1.unity", OpenSceneMode.Single);
        var rends = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
        int total = 0, suspects = 0;
        foreach (var r in rends)
        {
            foreach (var m in r.sharedMaterials)
            {
                if (m == null || m.shader == null) continue;
                total++;
                var shaderName = m.shader.name;
                if (!shaderName.Contains("Universal Render Pipeline")) continue;
                var tex = m.GetTexture("_BaseMap");
                var col = m.GetColor("_BaseColor");
                float metallic = m.HasProperty("_Metallic") ? m.GetFloat("_Metallic") : 0f;
                bool dark = (tex == null && col.maxColorComponent < 0.02f) || metallic > 0.8f;
                if (dark)
                {
                    suspects++;
                    Debug.Log($"[L1] {r.name} | mat={m.name} | {shaderName} | baseMap={(tex == null ? "NULL" : tex.name)} | metallic={metallic:F2} | color={col}");
                }
            }
        }
        Debug.Log($"[L1] materials total={total} suspects={suspects}");
        AssetDatabase.SaveAssets();
    }

    // ------------------------------------------------------------------ fx
    // 进 Play 模式跑一发卡通爆炸，截 Game 视图，确认真实运行时能出效果。
    static string fxOutDir;
    const string FxPendingKey = "DSH_FX_PENDING";
    const string FxShotKey = "DSH_FX_SHOT";
    const string FxDirKey = "DSH_FX_DIR";
    const string FxStartKey = "DSH_FX_START";

    static void CaptureFx(string tag)
    {
        fxOutDir = Path.Combine(Root, "Logs/URP-Port/renders-" + tag);
        Directory.CreateDirectory(fxOutDir);

        // 这些 .vfx 是在 VFX Graph 包安装之前导入的，导入产物为空（GetFloat("Delay") 找不到）。
        // 强制递归重导一次，让 VFX Graph 重新编译图。
        AssetDatabase.ImportAsset(
            "Assets/VFX/Cartoon FX Pack",
            ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate);
        Debug.Log("[DSHBatch] fx: reimported Cartoon FX Pack");

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camGo = new GameObject("FXCam");
        var cam = camGo.AddComponent<Camera>();
        camGo.transform.position = new Vector3(0f, 0.2f, -7f);
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.03f, 0.03f, 0.05f);

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/VFX/Cartoon FX Pack/Prefabs/Explosions/Gray/Explosion02 BOOM Gray.prefab");
        if (prefab != null)
            PrefabUtility.InstantiatePrefab(prefab);
        else
            Debug.LogError("[DSHBatch] explosion prefab missing");

        EditorSceneManager.SaveScene(scene, "Assets/Settings/_fx_test.unity");

        // 进入 Play 模式会触发域重载，静态字段和 update 订阅都会丢，所以状态放 SessionState。
        SessionState.SetBool(FxPendingKey, true);
        SessionState.SetBool(FxShotKey, false);
        SessionState.SetString(FxDirKey, fxOutDir);
        SessionState.SetFloat(FxStartKey, 0f);
        EditorApplication.update -= FxTick;
        EditorApplication.update += FxTick;
        EditorApplication.EnterPlaymode();
        Debug.Log("[DSHBatch] fx: entered play mode");
    }

    // 域重载后重新挂上回调。
    [InitializeOnLoadMethod]
    static void HookFxTick()
    {
        if (SessionState.GetBool(FxPendingKey, false))
        {
            EditorApplication.update -= FxTick;
            EditorApplication.update += FxTick;
        }
    }

    static void FxTick()
    {
        if (!SessionState.GetBool(FxPendingKey, false)) { EditorApplication.update -= FxTick; return; }
        if (!EditorApplication.isPlaying) return;

        float now = (float)EditorApplication.timeSinceStartup;
        float start = SessionState.GetFloat(FxStartKey, 0f);
        if (start <= 0f) { SessionState.SetFloat(FxStartKey, now); return; }

        float elapsed = now - start;
        if (elapsed > 0.55f && !SessionState.GetBool(FxShotKey, false))
        {
            SessionState.SetBool(FxShotKey, true);
            var file = Path.Combine(SessionState.GetString(FxDirKey, Root), "explosion.png");
            ScreenCapture.CaptureScreenshot(file);
            Debug.Log($"[DSHBatch] fx: captured {file}");
        }
        else if (elapsed > 1.8f)
        {
            SessionState.SetBool(FxPendingKey, false);
            EditorApplication.update -= FxTick;
            EditorApplication.ExitPlaymode();
            Debug.Log("[DSHBatch] fx: done");
        }
    }

    // ------------------------------------------------------------------ capture
    static void Capture(string tag)
    {
        var outDir = Path.Combine(Root, "Logs/URP-Port/renders-" + tag);
        Directory.CreateDirectory(outDir);

        var scenes = new[]
        {
            "Assets/Levels/MainMenu.unity",
            "Assets/Levels/L1.unity",
            "Assets/Levels/L2.unity",
            "Assets/Levels/Ending.unity",
        };

        var original = EditorSceneManager.GetActiveScene().path;

        foreach (var scenePath in scenes)
        {
            if (!File.Exists(Path.Combine(Root, scenePath))) { Debug.Log($"[DSHBatch] missing {scenePath}"); continue; }
            try
            {
                EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                var cam = Camera.main;
                if (cam == null)
                    cam = UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsSortMode.None)
                        .OrderByDescending(c => c.depth).FirstOrDefault();
                if (cam == null) { Debug.Log($"[DSHBatch] no camera in {scenePath}"); continue; }

                const int w = 1280, h = 720;
                var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                var previous = cam.targetTexture;

                if (GraphicsSettings.currentRenderPipeline != null)
                {
                    if (!SubmitRenderRequestReflected(cam, rt))
                    {
                        cam.targetTexture = rt;
                        cam.Render();
                    }
                }
                else
                {
                    cam.targetTexture = rt;
                    cam.Render();
                }

                var previousActive = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                var file = Path.Combine(outDir, Path.GetFileNameWithoutExtension(scenePath) + ".png");
                File.WriteAllBytes(file, tex.EncodeToPNG());
                Debug.Log($"[DSHBatch] captured {file} via {cam.name}");

                UnityEngine.Object.DestroyImmediate(tex);
                cam.targetTexture = previous;
                RenderTexture.active = previousActive;
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
            catch (Exception e)
            {
                Debug.LogError($"[DSHBatch] capture failed {scenePath}: {e}");
            }
        }

        if (!string.IsNullOrEmpty(original))
        {
            try { EditorSceneManager.OpenScene(original, OpenSceneMode.Single); } catch { }
        }
    }
}
