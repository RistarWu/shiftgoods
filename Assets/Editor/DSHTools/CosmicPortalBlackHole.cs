using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Cosmic_Portal -> 常驻黑洞展示版（Cosmic_BlackHole.prefab）的生成 / 分层拆解 / 配方预览。
// 通过 DSHBatch 的 "bh" 步骤调用：往 Logs/URP-Port/dsh_cmd.txt 写两行（步骤、标签）。
//   标签 layers  = 逐个粒子系统单独出图（看清每层是什么）
//   标签 recipes = 几套“常驻配方”各出 3 张不同时刻的图
//   其他        = 生成 Cosmic_BlackHole.prefab 并出时间轴图
// 全程使用临时 Additive 场景，不碰用户当前打开的场景。
public static class CosmicPortalBlackHole
{
    const string SrcPrefab = "Assets/VFX/Cosmic_Portal.prefab";
    const string DstPrefab = "Assets/VFX/Cosmic_BlackHole.prefab";

    public static void Run(string tag)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            Debug.LogWarning("[BH] 编辑器正在播放/编译/导入，跳过本次执行，稍后重试");
            return;
        }

        var active = SceneManager.GetActiveScene();
        Debug.Log($"[BH] active scene = '{active.path}' dirty={active.isDirty} (不会修改它)");

        switch ((tag ?? "").Trim().ToLowerInvariant())
        {
            case "layers": RunLayers(); break;
            case "recipes": RunRecipes(); break;
            case "build": BuildFromConfig(); break;
            default: RunAll(); break;
        }

        Debug.Log("[BH] done, active scene still = " + SceneManager.GetActiveScene().path);
    }

    static string OutDir(string name)
    {
        var dir = Path.Combine(Directory.GetCurrentDirectory(), "Logs/URP-Port/bh-" + name);
        Directory.CreateDirectory(dir);
        Debug.Log("[BH] output dir " + dir);
        return dir;
    }

    static string Safe(string s)
    {
        var bad = Path.GetInvalidFileNameChars();
        return new string(s.Select(c => bad.Contains(c) ? '_' : c).ToArray()).Replace(' ', '_');
    }

    // ================================================================ 分层拆解
    static void RunLayers()
    {
        string outDir = OutDir("layers");
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(SrcPrefab);
        if (src == null) throw new Exception("missing " + SrcPrefab);

        var temp = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        try
        {
            var cam = MakeCamera(temp);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(src, temp);
            inst.transform.position = Vector3.zero;
            var systems = inst.GetComponentsInChildren<ParticleSystem>(true);
            var rends = systems.Select(s => s.GetComponent<ParticleSystemRenderer>()).ToArray();

            for (int i = 0; i < systems.Length; i++)
            {
                // 注意：不能 SetActive(false)——根节点就是其中一个粒子系统，关掉它会连带关掉整棵树。
                for (int j = 0; j < systems.Length; j++) if (rends[j] != null) rends[j].enabled = j == i;

                var rnd = systems[i].GetComponent<ParticleSystemRenderer>();
                Debug.Log($"[BH] layer {i:00} = {systems[i].name}  mat={(rnd != null && rnd.sharedMaterial != null ? rnd.sharedMaterial.name : "<null>")} shader={(rnd != null && rnd.sharedMaterial != null && rnd.sharedMaterial.shader != null ? rnd.sharedMaterial.shader.name : "<null>")}");

                string f = $"L{i:00}_{Safe(systems[i].name)}";
                SimulateOne(systems[i], 1.9f);
                Shoot(cam, Path.Combine(outDir, f + "_1.9.png"));
                SimulateOne(systems[i], 3.2f);
                Shoot(cam, Path.Combine(outDir, f + "_3.2.png"));
            }
            UnityEngine.Object.DestroyImmediate(inst);
        }
        finally
        {
            EditorSceneManager.CloseScene(temp, true);
        }
    }

    // ================================================================ 配方预览
    static readonly Dictionary<string, float> RecipeE = new Dictionary<string, float>
    {
        { "Cosmic_Shockwave_Alpha_soft_DESATURATED", 0.5f }, // 黑洞本体：暗盘 + 白色边缘
        { "Desat_Ice_Shockwave_wide_add_Soft", 0.15f },      // 外层雾
        { "Cosmic_DS_Aoe_Crystal_Warp_01 1", 0.3f },         // 柔和背光
        { "Flecks_Shiny_Additive", 0.35f },                  // 星尘
        { "Cosmic_Smoke_Galaxy_Silver_soft 1", 1f },         // 星场
        { "SE_Panner_Alpha_Universe 1", 1f },                // 表面细纹
    };

    static readonly Dictionary<string, float> RecipeK = new Dictionary<string, float>
    {
        { "Cosmic_Shockwave_Alpha_soft_DESATURATED", 1.0f }, // 黑洞本体
        { "Desat_Ice_Shockwave_wide_add_Soft", 0.12f },      // 外层雾
        { "Flecks_Shiny_Additive", 0.5f },                   // 星尘
        { "Cosmic_Smoke_Galaxy_Silver_soft 1", 1f },         // 星场
        { "SE_Panner_Alpha_Universe 1", 1f },                // 表面细纹
    };

    static void RunRecipes()
    {
        string outDir = OutDir("recipes");
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(SrcPrefab);
        if (src == null) throw new Exception("missing " + SrcPrefab);

        var recipes = new List<(string, Dictionary<string, float>, Vector2, float)>();
        recipes.Add(("N_band", RecipeK, new Vector2(0.8f, 1.1f), 0.2f));
        recipes.Add(("O_band_wide", RecipeK, new Vector2(0.9f, 1.45f), 0.2f));
        recipes.Add(("P_band_nopanner", With(RecipeK, ("SE_Panner_Alpha_Universe 1", 0f)), new Vector2(0.8f, 1.1f), 0.2f));

        foreach (var (name, table, coreSize, coreRot) in recipes)
        {
            var temp = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                var cam = MakeCamera(temp);
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(src, temp);
                inst.transform.position = Vector3.zero;
                ApplySteady(inst, table, coreSize, coreRot);
                foreach (float t in new[] { 2f, 3f, 5f, 10f })
                    Capture(cam, inst, t, Path.Combine(outDir, $"{name}_{t:0.0}.png"));
                UnityEngine.Object.DestroyImmediate(inst);
            }
            finally
            {
                EditorSceneManager.CloseScene(temp, true);
            }
        }
    }

    // table == null -> 全部按 1.0
    static Dictionary<string, float> With(Dictionary<string, float> baseTable, params (string, float)[] overrides)
    {
        var d = new Dictionary<string, float>(baseTable);
        foreach (var (k, v) in overrides) d[k] = v;
        return d;
    }
    static void ApplySteady(GameObject root, Dictionary<string, float> table, Vector2 coreSizeRange = default, float coreRotSpeed = 0f)
    {
        foreach (var ps in root.GetComponentsInChildren<ParticleSystem>(true))
        {
            float mul = 1f;
            if (table != null)
            {
                if (!table.TryGetValue(ps.name, out mul)) mul = 0f;
            }
            if (mul <= 0.0001f)
            {
                var r0 = ps.GetComponent<ParticleSystemRenderer>();
                if (r0 != null) r0.enabled = false;
                var e0 = ps.emission;
                e0.enabled = false;
                continue;
            }

            var main = ps.main;
            var em = ps.emission;

            int burstCount = em.burstCount;
            float period = 0.7f;
            float perBurst = 0f;
            if (burstCount > 0)
            {
                var arr = new ParticleSystem.Burst[burstCount];
                em.GetBursts(arr);
                perBurst = Mathf.Max(arr[0].count.constant, arr[0].count.constantMax);
                if (arr[0].repeatInterval > 0.01f) period = arr[0].repeatInterval;
            }
            float rateNow = em.rateOverTime.mode == ParticleSystemCurveMode.Constant
                ? Mathf.Max(em.rateOverTime.constant, em.rateOverTime.constantMax)
                : em.rateOverTime.Evaluate(0.3f);
            float steady = burstCount > 0 ? perBurst / Mathf.Max(0.2f, period) : rateNow;
            steady *= mul;

            em.SetBursts(Array.Empty<ParticleSystem.Burst>());
            em.rateOverTime = new ParticleSystem.MinMaxCurve(steady);
            em.rateOverDistance = 0f;
            em.enabled = true;
            main.startDelay = 0f;
            main.loop = true;
            main.prewarm = true;
            main.duration = Mathf.Max(main.duration, 3f);

            // 黑洞本体：把“尺寸随寿命”压成一条窄带（1→1.1 之类），环不再从中心一路扩到画面外，
            // 连续发射后总有一圈稳定的边缘；再叠一点自转，看起来是缓慢流动而不是静止。
            if (coreSizeRange.y > 0f && ps.name == "Cosmic_Shockwave_Alpha_soft_DESATURATED")
            {
                var sol = ps.sizeOverLifetime;
                sol.enabled = true;
                var curve = new AnimationCurve(new Keyframe(0f, coreSizeRange.x), new Keyframe(1f, coreSizeRange.y));
                sol.size = new ParticleSystem.MinMaxCurve(1f, curve);
                var rot = ps.rotationOverLifetime;
                rot.enabled = true;
                rot.separateAxes = false;
                rot.z = coreRotSpeed;
                Debug.Log($"[BH] core ring size={coreSizeRange.x}->{coreSizeRange.y} rotZ={coreRotSpeed}");
            }

            Debug.Log($"[BH] steady {ps.name,-46} rate={steady:0.###}/s");
        }
    }

    // ================================================================ 生成 + 时间轴
    static void RunAll()
    {
        string outDir = OutDir("all");
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(SrcPrefab);
        if (src == null) throw new Exception("missing " + SrcPrefab);

        var temp = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        try
        {
            var cam = MakeCamera(temp);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(src, temp);
            inst.transform.position = Vector3.zero;
            foreach (float t in new[] { 0.05f, 0.6f, 1.2f, 1.65f, 1.9f, 2.4f, 3.2f, 4.2f, 5.4f, 6.2f })
                Capture(cam, inst, t, Path.Combine(outDir, $"orig_{t:0.00}.png"));
            UnityEngine.Object.DestroyImmediate(inst);
        }
        finally
        {
            EditorSceneManager.CloseScene(temp, true);
        }
    }

    // ================================================================ 工具
    static Camera MakeCamera(Scene scene)
    {
        var go = new GameObject("BhCam");
        SceneManager.MoveGameObjectToScene(go, scene);
        var cam = go.AddComponent<Camera>();
        go.transform.position = new Vector3(0f, 3.2f, -14f);
        go.transform.rotation = Quaternion.LookRotation(new Vector3(0f, 3.2f, 0f) - go.transform.position);
        cam.fieldOfView = 40f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.02f, 0.02f, 0.03f, 1f);
        cam.allowHDR = true;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 400f;
        return cam;
    }

    static void Capture(Camera cam, GameObject root, float time, string file)
    {
        foreach (var ps in root.GetComponentsInChildren<ParticleSystem>(true))
        {
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ps.Simulate(time, false, true);
        }
        Shoot(cam, file);
    }

    static void SimulateOne(ParticleSystem ps, float time)
    {
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ps.Simulate(time, false, true);
    }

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
            Debug.LogWarning("[BH] SubmitRenderRequest failed: " + e.Message);
            return false;
        }
    }

    static void Shoot(Camera cam, string file)
    {
        const int w = 800, h = 800;
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var prev = cam.targetTexture;
        cam.targetTexture = rt;
        if (!SubmitRenderRequestReflected(cam, rt)) cam.Render();
        cam.targetTexture = prev;

        var prevActive = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        File.WriteAllBytes(file, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
        RenderTexture.active = prevActive;
        rt.Release();
        UnityEngine.Object.DestroyImmediate(rt);
    }

    [MenuItem("Tools/VFX/黑洞展示版/1 分层拆解")]
    static void MenuLayers() { Run("layers"); }

    [MenuItem("Tools/VFX/黑洞展示版/2 配方预览")]
    static void MenuRecipes() { Run("recipes"); }

    [MenuItem("Tools/VFX/黑洞展示版/3 按配置生成 Cosmic_BlackHole")]
    static void MenuBuild() { Run("build"); }

    // ================================================================ 按配置文件生成正式 prefab
    // Logs/URP-Port/bh_config.txt 每行：
    //   系统名 = 发射率倍率[, 环起始尺寸, 环结束尺寸, 自转速度]
    // 没写到的系统 = 直接删掉。改配置后重跑 build 即可，不用重新编译脚本。
    static void BuildFromConfig()
    {
        string cfgPath = Path.Combine(Directory.GetCurrentDirectory(), "Logs/URP-Port/bh_config.txt");
        var table = new Dictionary<string, (float mul, float a, float b, float rot)>();
        foreach (var raw in File.ReadAllLines(cfgPath))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            int eq = line.IndexOf('=');
            if (eq < 1) continue;
            string key = line.Substring(0, eq).Trim();
            var parts = line.Substring(eq + 1).Split(',').Select(v => v.Trim()).Where(v => v.Length > 0).ToArray();
            float mul = float.Parse(parts.ElementAtOrDefault(0) ?? "0", System.Globalization.CultureInfo.InvariantCulture);
            float a = parts.Length > 1 ? float.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture) : 0f;
            float b = parts.Length > 2 ? float.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture) : 0f;
            float rot = parts.Length > 3 ? float.Parse(parts[3], System.Globalization.CultureInfo.InvariantCulture) : 0f;
            table[key] = (mul, a, b, rot);
        }
        Debug.Log($"[BH] config entries = {table.Count}");

        var contents = PrefabUtility.LoadPrefabContents(SrcPrefab);
        var toDelete = new List<GameObject>();
        var keepGo = new HashSet<GameObject>();
        try
        {
            var systems = contents.GetComponentsInChildren<ParticleSystem>(true);
            foreach (var ps in systems)
            {
                table.TryGetValue(ps.name, out var cfg);
                float mul = cfg.mul;
                if (mul <= 0.0001f) continue;
                keepGo.Add(ps.gameObject);

                var main = ps.main;
                var em = ps.emission;
                int burstCount = em.burstCount;
                float period = 0.7f, perBurst = 0f;
                if (burstCount > 0)
                {
                    var arr = new ParticleSystem.Burst[burstCount];
                    em.GetBursts(arr);
                    perBurst = Mathf.Max(arr[0].count.constant, arr[0].count.constantMax);
                    if (arr[0].repeatInterval > 0.01f) period = arr[0].repeatInterval;
                }
                float rateNow = em.rateOverTime.mode == ParticleSystemCurveMode.Constant
                    ? Mathf.Max(em.rateOverTime.constant, em.rateOverTime.constantMax)
                    : em.rateOverTime.Evaluate(0.3f);
                float steady = burstCount > 0 ? perBurst / Mathf.Max(0.2f, period) : rateNow;

                em.SetBursts(Array.Empty<ParticleSystem.Burst>());
                em.rateOverTime = new ParticleSystem.MinMaxCurve(steady * mul);
                em.rateOverDistance = 0f;
                em.enabled = true;
                main.startDelay = 0f;
                main.loop = true;
                main.prewarm = true;
                main.duration = Mathf.Max(main.duration, 3f);

                if (cfg.b > 0f)
                {
                    var sol = ps.sizeOverLifetime;
                    sol.enabled = true;
                    sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, cfg.a), new Keyframe(1f, cfg.b)));
                    var rot = ps.rotationOverLifetime;
                    rot.enabled = true;
                    rot.separateAxes = false;
                    rot.z = cfg.rot;
                }
                Debug.Log($"[BH] keep {ps.name,-46} rate={steady * mul:0.###}/s size={cfg.a}->{cfg.b} rot={cfg.rot}");
            }

            // 原始 prefab 是嵌套的（Cosmic_Portal > padrão_7 > Pulse > 一堆系统），
            // 直接删父节点会把保留的子系统一起带走。所以先把保留的节点提到根下，
            // 再删掉所有不保留的 GameObject。
            foreach (var ps in contents.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (!keepGo.Contains(ps.gameObject)) continue;
                if (ps.gameObject == contents) continue;
                ps.transform.SetParent(contents.transform, true);
            }

            foreach (var t in contents.GetComponentsInChildren<Transform>(true))
            {
                var go = t.gameObject;
                if (go == contents || keepGo.Contains(go)) continue;
                toDelete.Add(go);
            }

            foreach (var go in toDelete)
            {
                if (go == null) continue; // 父节点被删时子节点也会一起没
                Debug.Log("[BH] drop " + go.name);
                UnityEngine.Object.DestroyImmediate(go);
            }

            // 根节点自己带一个用不上的粒子系统（材质丢了），保留节点但把它关掉
            var rootPs = contents.GetComponent<ParticleSystem>();
            if (rootPs != null && !keepGo.Contains(contents))
            {
                var r0 = contents.GetComponent<ParticleSystemRenderer>();
                if (r0 != null) r0.enabled = false;
                var e0 = rootPs.emission;
                e0.enabled = false;
                rootPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }

            contents.name = "Cosmic_BlackHole";

            AssetDatabase.DeleteAsset(DstPrefab);
            var saved = PrefabUtility.SaveAsPrefabAsset(contents, DstPrefab);
            Debug.Log("[BH] saved " + DstPrefab + " -> " + (saved != null));
            AssetDatabase.Refresh();
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(contents);
        }

        // 出时间轴图，确认长时间稳定
        string outDir = OutDir("final");
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(DstPrefab);
        var temp = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        try
        {
            var cam = MakeCamera(temp);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, temp);
            inst.transform.position = Vector3.zero;
            foreach (float t in new[] { 2f, 4f, 8f, 16f, 30f })
                Capture(cam, inst, t, Path.Combine(outDir, $"final_{t:0.0}.png"));
            UnityEngine.Object.DestroyImmediate(inst);
        }
        finally
        {
            EditorSceneManager.CloseScene(temp, true);
        }
    }
}
