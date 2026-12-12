using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class SalouWebGLBuilder
{
    private const string OutputDir = @"C:\Users\javie\Desktop\Orcos 4\WebGLBuild\Orcos4";
    private const string MainScene = "Assets/Scenes/PortDeSalou.unity";
    private const string WarmupPrefabPath = "Assets/Resources/WebGLShaderWarmup.prefab";

    [MenuItem("Orcos 4/Prepare WebGL Shaders & Texture Overrides")]
    public static void PrepareWebGLAssetsOnly()
    {
        EnsureWebGLShaderWarmupPrefab();
        ApplyWebGLTextureOverrides();
        ConfigureWebGLPlayerSettings();
        AssetDatabase.SaveAssets();
        Debug.Log("[SalouWebGLBuilder] Prepared WebGL shader warmup prefab, compressed texture overrides & player settings.");
    }

    [MenuItem("Orcos 4/Build WebGL Prototype for CC Studio")]
    public static void BuildWebGLForCCStudio()
    {
        Debug.Log("[SalouWebGLBuilder] Starting WebGL prototype build for https://www.ccstudioweb.es/orcos4/ ...");

        EnsureWebGLShaderWarmupPrefab();
        ApplyWebGLTextureOverrides();
        ConfigureWebGLPlayerSettings();
        AssetDatabase.SaveAssets();

        if (!Directory.Exists(OutputDir))
        {
            Directory.CreateDirectory(OutputDir);
        }

        // Only include PortDeSalou.unity so the WebGL bundle stays lean and focused
        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene(MainScene, true)
        };

        var buildOptions = new BuildPlayerOptions
        {
            scenes = new[] { MainScene },
            locationPathName = OutputDir,
            target = BuildTarget.WebGL,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(buildOptions);
        BuildSummary summary = report.summary;

        if (summary.result == BuildResult.Succeeded)
        {
            PatchWebGLFrameworkForMobileJspi();
            double totalMb = summary.totalSize / (1024.0 * 1024.0);
            Debug.Log($"[SalouWebGLBuilder] WebGL build SUCCEEDED in {summary.totalTime.TotalSeconds:F1}s! Output: {OutputDir} ({totalMb:F1} MB)");
        }
        else
        {
            Debug.LogError($"[SalouWebGLBuilder] WebGL build FAILED: {summary.result} (errors={summary.totalErrors}, warnings={summary.totalWarnings})");
        }
    }

    private static void ConfigureWebGLPlayerSettings()
    {
        PlayerSettings.companyName = "CC Studio";
        PlayerSettings.productName = "Orcs Must Die in Salou";
        PlayerSettings.runInBackground = true;

        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
        PlayerSettings.WebGL.decompressionFallback = true;
        PlayerSettings.WebGL.dataCaching = true;
        PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
        PlayerSettings.WebGL.linkerTarget = WebGLLinkerTarget.Wasm;
        PlayerSettings.WebGL.powerPreference = WebGLPowerPreference.HighPerformance;
        PlayerSettings.WebGL.nameFilesAsHashes = false;
        PlayerSettings.WebGL.debugSymbolMode = WebGLDebugSymbolMode.Off;
        PlayerSettings.WebGL.showDiagnostics = false;

        // Guarantee rock-solid WebGL 2 URP rendering (never null defaultRP, no HDR/MSAA offscreen blit failure)
        var pcRp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
        var mobRp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
        if (GraphicsSettings.defaultRenderPipeline == null && pcRp != null)
        {
            GraphicsSettings.defaultRenderPipeline = pcRp;
        }
        if (mobRp != null)
        {
            mobRp.supportsHDR = false;
            mobRp.msaaSampleCount = 1;
            mobRp.renderScale = 1.0f;
            mobRp.supportsCameraDepthTexture = true;
            mobRp.supportsCameraOpaqueTexture = true;
            EditorUtility.SetDirty(mobRp);
        }
        var urpGlobal = GraphicsSettings.GetSettingsForRenderPipeline<UniversalRenderPipeline>();
        if (urpGlobal != null)
        {
            var so = new SerializedObject(urpGlobal);
            var p = so.FindProperty("m_StripUnusedPostProcessingVariants");
            if (p != null) p.boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(urpGlobal);
        }
    }

    private static void EnsureWebGLShaderWarmupPrefab()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Resources"))
        {
            AssetDatabase.CreateFolder("Assets", "Resources");
        }
        if (!AssetDatabase.IsValidFolder("Assets/Resources/WebGLWarmupMats"))
        {
            AssetDatabase.CreateFolder("Assets/Resources", "WebGLWarmupMats");
        }

        string[] requiredShaders =
        {
            "Universal Render Pipeline/Lit",
            "Universal Render Pipeline/Unlit",
            "Universal Render Pipeline/Particles/Unlit",
            "Sprites/Default",
            "Skybox/Procedural",
            "Orcos4/SalouCartoonWater",
            "Orcos4/Harbour portraits",
            "Orcos4/Harbour weave",
            "Orcos4/Harbour finish",
            "Hidden/Orcos4/Harbour mirror",
            "Orcos4/Harbour Rift",
            "Orcos4/SalouSigns",
            "Orcos4/Boot Contact",
            "Orcos4/PortCombat",
            "Orcos4/Port Route",
            "Orcos4/Rift Navigation",
            "Orcos4/Trap Preview",
            "Salou/TerrassaContact",
            "Salou/TerrassaPool"
        };

        var root = new GameObject("WebGLShaderWarmup");
        var mats = new List<Material>();

        for (int i = 0; i < requiredShaders.Length; i++)
        {
            var sh = Shader.Find(requiredShaders[i]);
            if (sh == null) continue;
            string safeName = requiredShaders[i].Replace("/", "_").Replace(" ", "");
            string matPath = $"Assets/Resources/WebGLWarmupMats/M_Warmup_{safeName}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(sh);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else
            {
                mat.shader = sh;
                EditorUtility.SetDirty(mat);
            }
            mats.Add(mat);
        }

        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = "ShaderHolder";
        quad.transform.SetParent(root.transform, false);
        quad.transform.localScale = Vector3.one * 0.01f;
        quad.GetComponent<Renderer>().sharedMaterials = mats.ToArray();

        if (AssetDatabase.LoadAssetAtPath<GameObject>(WarmupPrefabPath) != null)
        {
            AssetDatabase.DeleteAsset(WarmupPrefabPath);
        }
        PrefabUtility.SaveAsPrefabAsset(root, WarmupPrefabPath);
        UnityEngine.Object.DestroyImmediate(root);
    }

    private static void ApplyWebGLTextureOverrides()
    {
        string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets" });
        int updated = 0;

        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            if (string.IsNullOrEmpty(path) || path.StartsWith("Assets/Editor/")) continue;

            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) continue;

            int targetMaxSize = 1024;
            int quality = 65;

            if (path.Contains("RealOrtho_4K"))
            {
                targetMaxSize = 2048;
                quality = 72;
            }
            else if (path.Contains("Tex_Skin_") || path.Contains("HotelPlanas_RealFacade") ||
                     path.Contains("JetSkiToursSign") || path.Contains("PortCapitania") ||
                     path.Contains("GasolineraNautica") || path.Contains("GiantCigarette") ||
                     path.Contains("Tex_Terramar_Sign"))
            {
                targetMaxSize = 1024;
                quality = 75;
            }
            else if (path.Contains("SalouSurroundings") || path.Contains("SalouPortraits") ||
                     path.Contains("_Normal") || path.Contains("_Occlusion"))
            {
                targetMaxSize = 512;
                quality = 60;
            }
            else if (path.Contains("Resources/VFX") || path.Contains("Textures/VFX"))
            {
                targetMaxSize = 512;
                quality = 80;
            }

            TextureImporterPlatformSettings web = ti.GetPlatformTextureSettings("WebGL");
            bool isNormal = ti.textureType == TextureImporterType.NormalMap;
            bool desiredCrunch = !isNormal; // Keep Normal Maps crisp DXT5nm without crunch blockiness

            if (!web.overridden ||
                web.maxTextureSize != targetMaxSize ||
                web.textureCompression != TextureImporterCompression.Compressed ||
                web.crunchedCompression != desiredCrunch ||
                web.compressionQuality != quality)
            {
                web.name = "WebGL";
                web.overridden = true;
                web.maxTextureSize = targetMaxSize;
                web.textureCompression = TextureImporterCompression.Compressed;
                web.crunchedCompression = desiredCrunch;
                web.compressionQuality = quality;
                ti.SetPlatformTextureSettings(web);
                ti.SaveAndReimport();
                updated++;
            }
        }

        Debug.Log($"[SalouWebGLBuilder] Configured WebGL compressed texture overrides on {updated} textures (total scanned: {guids.Length}).");
    }

    /// <summary>
    /// Fixes Unity 6.7 WebGL JSPI SuspendError on Android Chrome/Brave touch &amp; mouse events by wrapping
    /// synchronous Emscripten JSEvents callbacks in WebAssembly.promising() when JSPI is active.
    /// </summary>
    private static void PatchWebGLFrameworkForMobileJspi()
    {
        string fwPath = Path.Combine(OutputDir, "Build", "Orcos4.framework.js.unityweb");
        if (!File.Exists(fwPath)) return;

        string js;
        using (var fs = File.OpenRead(fwPath))
        using (var gz = new GZipStream(fs, CompressionMode.Decompress))
        using (var sr = new StreamReader(gz, Encoding.UTF8))
        {
            js = sr.ReadToEnd();
        }

        const string oldTouch = "if(getWasmTableEntry(callbackfunc)(eventTypeId,touchEvent,userData))e.preventDefault()";
        const string newTouch = "try{var _tfn=getWasmTableEntry(callbackfunc);if(typeof WebAssembly!==\"undefined\"&&typeof WebAssembly.promising===\"function\"){WebAssembly.promising(_tfn)(eventTypeId,touchEvent,userData).catch(function(){})}else{if(_tfn(eventTypeId,touchEvent,userData))e.preventDefault()}}catch(_te){}";
        const string oldMouse = "if(getWasmTableEntry(callbackfunc)(eventTypeId,mouseEvent,userData))e.preventDefault()";
        const string newMouse = "try{var _mfn=getWasmTableEntry(callbackfunc);if(typeof WebAssembly!==\"undefined\"&&typeof WebAssembly.promising===\"function\"){WebAssembly.promising(_mfn)(eventTypeId,mouseEvent,userData).catch(function(){})}else{if(_mfn(eventTypeId,mouseEvent,userData))e.preventDefault()}}catch(_me){}";

        bool changed = false;
        if (js.Contains(oldTouch)) { js = js.Replace(oldTouch, newTouch); changed = true; }
        if (js.Contains(oldMouse)) { js = js.Replace(oldMouse, newMouse); changed = true; }
        if (!changed) return;

        byte[] rawBytes = new UTF8Encoding(false).GetBytes(js);
        byte[] deflated;
        using (var ms = new MemoryStream())
        {
            using (var ds = new DeflateStream(ms, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
            {
                ds.Write(rawBytes, 0, rawBytes.Length);
            }
            deflated = ms.ToArray();
        }

        // Write exact UnityWeb gzip header with FNAME + FCOMMENT ('UnityWeb Compressed Content (gzip)')
        uint crc = ComputeCrc32(rawBytes);
        uint isize = (uint)rawBytes.Length;
        using (var outFs = File.Create(fwPath))
        using (var bw = new BinaryWriter(outFs))
        {
            bw.Write(new byte[] { 0x1f, 0x8b, 0x08, 0x18, 0x00, 0x00, 0x00, 0x00, 0x02, 0x00 });
            bw.Write(Encoding.ASCII.GetBytes("build.framework.js\0"));
            bw.Write(Encoding.ASCII.GetBytes("UnityWeb Compressed Content (gzip)\0"));
            bw.Write(deflated);
            bw.Write(crc);
            bw.Write(isize);
        }
        Debug.Log("[SalouWebGLBuilder] Patched Orcos4.framework.js.unityweb (UnityWeb gzip + Android JSPI touch/mouse safety).");
    }

    private static uint ComputeCrc32(byte[] data)
    {
        uint crc = 0xffffffffu;
        for (int i = 0; i < data.Length; i++)
        {
            crc ^= data[i];
            for (int b = 0; b < 8; b++)
            {
                crc = (crc & 1u) != 0u ? (crc >> 1) ^ 0xedb88320u : (crc >> 1);
            }
        }
        return ~crc;
    }
}
