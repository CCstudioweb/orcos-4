using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orcos4.EditorTools
{
    /// <summary>
    /// Builds native Unity 6 URP Particle Materials in Assets/Resources/VFX/ from CC0 Kenney Particle Pack
    /// alpha sprites so Fire, Smoke, and Ember ParticleSystems render crisply in BOTH Editor and WebGL builds
    /// without shader stripping or magenta fallback materials.
    /// </summary>
    public static class SalouVfxMaterialBuilder
    {
        private const string ResourcesVfxDir = "Assets/Resources/VFX";
        private const string ParticlesUnlitShaderName = "Universal Render Pipeline/Particles/Unlit";

        private const string FireTexPath = ResourcesVfxDir + "/T_VFX_FireFlame.png";
        private const string SmokeTexPath = ResourcesVfxDir + "/T_VFX_SmokePlume.png";
        private const string EmberTexPath = ResourcesVfxDir + "/T_VFX_EmberSpark.png";

        private const string FireAddMatPath = ResourcesVfxDir + "/M_VFX_FireFlame_Additive.mat";
        private const string FireAlphaMatPath = ResourcesVfxDir + "/M_VFX_FireFlame_Alpha.mat";
        private const string SmokeAlphaMatPath = ResourcesVfxDir + "/M_VFX_SmokePlume_Alpha.mat";
        private const string EmberAddMatPath = ResourcesVfxDir + "/M_VFX_EmberSpark_Additive.mat";

        [MenuItem("Orcos 4/Build Salou Fire & Smoke VFX Materials")]
        public static void BuildAllVfxMaterials()
        {
            EnsureFolderHierarchy(ResourcesVfxDir);
            AssetDatabase.Refresh();

            ConfigureVfxTextureImporter(FireTexPath);
            ConfigureVfxTextureImporter(SmokeTexPath);
            ConfigureVfxTextureImporter(EmberTexPath);

            Shader particleShader = Shader.Find(ParticlesUnlitShaderName);
            if (particleShader == null)
            {
                Debug.LogError($"[SalouVfxMaterialBuilder] Shader not found: '{ParticlesUnlitShaderName}'. Falling back to Universal Render Pipeline/Unlit.");
                particleShader = Shader.Find("Universal Render Pipeline/Unlit");
            }

            if (particleShader == null)
            {
                Debug.LogError("[SalouVfxMaterialBuilder] No URP shader available; aborting VFX material build.");
                return;
            }

            Texture2D fireTex = AssetDatabase.LoadAssetAtPath<Texture2D>(FireTexPath);
            Texture2D smokeTex = AssetDatabase.LoadAssetAtPath<Texture2D>(SmokeTexPath);
            Texture2D emberTex = AssetDatabase.LoadAssetAtPath<Texture2D>(EmberTexPath);

            CreateOrUpdateParticleMaterial(FireAddMatPath, particleShader, fireTex, additive: true);
            CreateOrUpdateParticleMaterial(FireAlphaMatPath, particleShader, fireTex, additive: false);
            CreateOrUpdateParticleMaterial(SmokeAlphaMatPath, particleShader, smokeTex, additive: false);
            CreateOrUpdateParticleMaterial(EmberAddMatPath, particleShader, emberTex, additive: true);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log(
                $"[SalouVfxMaterialBuilder] Built 4 URP Particle materials in {ResourcesVfxDir} " +
                $"(Shader='{particleShader.name}', FireTex={fireTex != null}, SmokeTex={smokeTex != null}, EmberTex={emberTex != null}).");
        }

        private static void EnsureFolderHierarchy(string assetFolder)
        {
            if (AssetDatabase.IsValidFolder(assetFolder)) return;

            string[] parts = assetFolder.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }

        private static void ConfigureVfxTextureImporter(string assetPath)
        {
            if (!File.Exists(assetPath))
            {
                Debug.LogWarning($"[SalouVfxMaterialBuilder] Missing VFX texture at '{assetPath}'.");
                return;
            }

            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return;

            bool dirty = false;
            if (importer.textureType != TextureImporterType.Default)
            {
                importer.textureType = TextureImporterType.Default;
                dirty = true;
            }
            if (!importer.alphaIsTransparency)
            {
                importer.alphaIsTransparency = true;
                dirty = true;
            }
            if (!importer.sRGBTexture)
            {
                importer.sRGBTexture = true;
                dirty = true;
            }
            if (importer.wrapMode != TextureWrapMode.Clamp)
            {
                importer.wrapMode = TextureWrapMode.Clamp;
                dirty = true;
            }
            if (!importer.mipmapEnabled)
            {
                importer.mipmapEnabled = true;
                dirty = true;
            }
            if (importer.maxTextureSize > 512)
            {
                importer.maxTextureSize = 512;
                dirty = true;
            }

            if (dirty)
            {
                importer.SaveAndReimport();
            }
        }

        private static Material CreateOrUpdateParticleMaterial(
            string matPath,
            Shader particleShader,
            Texture2D mainTex,
            bool additive)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(particleShader)
                {
                    name = Path.GetFileNameWithoutExtension(matPath)
                };
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else if (mat.shader != particleShader)
            {
                mat.shader = particleShader;
            }

            if (mainTex != null)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", mainTex);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", mainTex);
            }

            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);

            // Configure URP Particles/Unlit transparent + additive or alpha blend cleanly (WebGL-safe, zero depth dependency)
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1.0f); // Transparent
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", additive ? 2.0f : 0.0f); // 2=Additive, 0=Alpha
            if (mat.HasProperty("_ColorMode")) mat.SetFloat("_ColorMode", 0.0f); // Multiply with vertex color
            if (mat.HasProperty("_AlphaClip")) mat.SetFloat("_AlphaClip", 0.0f);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0.0f);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", (float)CullMode.Off);
            if (mat.HasProperty("_SoftParticlesEnabled")) mat.SetFloat("_SoftParticlesEnabled", 0.0f);
            if (mat.HasProperty("_CameraFadingEnabled")) mat.SetFloat("_CameraFadingEnabled", 0.0f);

            BlendMode srcBlend = BlendMode.SrcAlpha;
            BlendMode dstBlend = additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha;
            BlendMode srcAlpha = BlendMode.One;
            BlendMode dstAlpha = additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha;

            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)srcBlend);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)dstBlend);
            if (mat.HasProperty("_SrcBlendAlpha")) mat.SetFloat("_SrcBlendAlpha", (float)srcAlpha);
            if (mat.HasProperty("_DstBlendAlpha")) mat.SetFloat("_DstBlendAlpha", (float)dstAlpha);

            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;

            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.DisableKeyword("_ALPHAMODULATE_ON");
            mat.DisableKeyword("_SOFTPARTICLES_ON");
            mat.DisableKeyword("_FADING_ON");
            mat.DisableKeyword("_COLOROVERLAY_ON");
            mat.DisableKeyword("_COLORCOLOR_ON");
            mat.DisableKeyword("_COLORADDSUBDIFF_ON");

            if (additive)
            {
                mat.EnableKeyword("_BLENDMODE_ADD");
            }
            else
            {
                mat.DisableKeyword("_BLENDMODE_ADD");
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
