using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class SalouPortTexturizer
{
    private const string TexDir = "Assets/Textures/SalouPort";
    private const string MatDir = "Assets/Materials/SalouPort";
    private const string ImportsDir = "Assets/Imports/Environment";
    private const string ScenePath = "Assets/Scenes/PortDeSalou.unity";
    private const string SkyMatPath = "Assets/Materials/SalouPort/M_Salou_MediterraneanSky.mat";
    private const string VolumeProfilePath = "Assets/Materials/SalouPort/Salou_URP_VolumeProfile.asset";

    [MenuItem("Orcos 4/Apply Stylized Mediterranean Textures & Water")]
    public static void ApplyTextures()
    {
        Debug.Log("[SalouPortTexturizer] Applying 2K CC0 stylized Mediterranean PBR textures, procedural skybox, URP post-processing & cartoon water...");
        AssetDatabase.Refresh();

        ConfigureTextureImporters();

        // Bind 2K CC0 Poly Haven stylized PBR texture sets (Albedo + Normal + Occlusion) with calibrated world-scale tiling!
        // Note: WorldUVBox uses 5m per UV unit (10m for M_HarborConcrete matching SalouPortLandmass top UVs).
        ApplyPbrSet("M_HarborConcrete", "T_SalouHarborConcrete", new Vector2(2.8f, 2.8f), 0.18f, 0.68f, 0.72f, new Color(0.98f, 0.97f, 0.95f));
        ApplyPbrSet("M_PierWalkway", "T_SalouWalkway", new Vector2(1.5f, 1.5f), 0.22f, 0.80f, 0.76f, new Color(1.0f, 0.99f, 0.96f));
        ApplyPbrSet("M_TerraceTiles", "T_SalouTerraceTiles", new Vector2(1.8f, 1.8f), 0.28f, 0.72f, 0.70f, new Color(1.0f, 0.99f, 0.97f));
        ApplyPbrSet("M_AsphaltRoad", "T_SalouPlainAsphalt", new Vector2(1.6f, 1.6f), 0.24f, 0.78f, 0.76f, new Color(0.97f, 0.97f, 0.96f));
        ApplyPbrSet("M_StoneSeawall", "T_SalouSeawall", new Vector2(1.6f, 1.6f), 0.16f, 0.85f, 0.80f, new Color(0.99f, 0.97f, 0.94f));
        ApplyPbrSet("M_PontoonWood", "T_SalouWoodPlanks", new Vector2(1.8f, 1.8f), 0.24f, 0.82f, 0.78f, new Color(0.98f, 0.95f, 0.90f));
        ApplyPbrSet("M_PergolaWood", "T_SalouWoodPlanks", new Vector2(1.5f, 1.5f), 0.20f, 0.75f, 0.75f, new Color(0.76f, 0.56f, 0.38f));
        ApplyPbrSet("M_NauticConcrete", "T_SalouStucco", new Vector2(1.5f, 1.5f), 0.24f, 0.45f, 0.55f, new Color(0.97f, 0.96f, 0.93f));
        ApplyPbrSet("M_StuccoWhite", "T_SalouStucco", new Vector2(1.6f, 1.6f), 0.22f, 0.38f, 0.50f, new Color(0.99f, 0.98f, 0.96f));
        ApplyPbrSet("M_CoastalBoulder", "T_SalouRiprapRock", new Vector2(1.2f, 1.2f), 0.12f, 0.88f, 0.82f, new Color(0.98f, 0.96f, 0.92f));
        ApplyPbrSet("M_Terracotta", "T_SalouTerracotta", new Vector2(1.8f, 1.8f), 0.22f, 0.78f, 0.76f, new Color(1.0f, 0.96f, 0.93f));
        ApplyPbrSet("M_SalouSand", "T_SalouSand", new Vector2(0.7f, 0.7f), 0.12f, 0.65f, 0.58f, new Color(1.0f, 0.98f, 0.94f));

        // Keep window-painted Mediterranean facade textures on outer Salou skyline buildings
        ApplyPbrSet("M_HotelPlanasCream", "T_SalouMedFacade", new Vector2(1.2f, 1.2f), 0.22f, 0.65f, 0.50f, new Color(1.0f, 0.95f, 0.86f));
        ApplyPbrSet("M_MedOchre", "T_SalouMedFacade", new Vector2(1.2f, 1.2f), 0.22f, 0.65f, 0.50f, new Color(0.96f, 0.84f, 0.68f));
        ApplyPbrSet("M_CityStuccoWarm", "T_SalouMedFacade", new Vector2(1.1f, 1.1f), 0.20f, 0.60f, 0.50f, new Color(0.98f, 0.93f, 0.84f));
        ApplyPbrSet("M_CityStuccoPeach", "T_SalouMedFacade", new Vector2(1.1f, 1.1f), 0.20f, 0.60f, 0.50f, new Color(0.96f, 0.82f, 0.70f));

        // REAL PHOTO-RECTIFIED HD HOTEL PLANAS FACADE (2048x1024 Albedo + PBR Normal Map)
        ApplyPbrSet("M_HotelPlanas_RealFacade", "T_HotelPlanas_RealFacade", Vector2.one, 0.26f, 1.15f, 0.0f, Color.white);

        // HD REAL-INSPIRED PORT BUILDINGS: Club Nautic Panoramic Ribbon Glass, Lower Concrete Panels, Port Capitania & Gasolinera Nautica!
        ApplyDirectFacadePbr("M_ClubNautic_PanoramicGlass", "T_ClubNautic_PanoramicGlass", new Vector2(0.35f, 1.58f), 0.72f, 0.85f);
        ApplyDirectFacadePbr("M_ClubNautic_LowerPanel", "T_ClubNautic_LowerPanel", new Vector2(0.45f, 1.16f), 0.24f, 0.75f);
        ApplyDirectFacadePbr("M_PortCapitania_Facade", "T_PortCapitania_Facade", Vector2.one, 0.32f, 0.95f);
        ApplyDirectFacadePbr("M_GasolineraNautica_Facade", "T_GasolineraNautica_Facade", Vector2.one, 0.30f, 0.95f);

        // REAL 4K ICGC CATALUNYA ORTHOPHOTO GROUND + 2K PBR SECONDARY DETAIL NORMAL (5m/tile crisp micro-relief!)
        ApplyRealOrthoGroundMaterial();

        // Ensure Kenney CC0 & Poly Pizza nautical URP materials bind their textures cleanly (zero pink shaders!)
        var litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        MakeSignMat("M_KenneyCars", $"{ImportsDir}/Cars/Textures/colormap.png", litShader, 0.45f);
        MakeSignMat("M_KenneyWatercraft", $"{ImportsDir}/Watercraft/Textures/colormap.png", litShader, 0.42f);
        MakeSignMat("M_Boat_CabinCruiser", $"{ImportsDir}/Boats/Textures/T_Boat_CabinCruiser.png", litShader, 0.34f);
        MakeSignMat("M_Boat_FishingTrawler", $"{ImportsDir}/Boats/Textures/T_Boat_FishingTrawler.png", litShader, 0.28f);
        MakeSignMat("M_Boat_ModernSailboat", $"{ImportsDir}/Boats/Textures/T_Boat_ModernSailboat.png", litShader, 0.36f);

        // Apply & tune custom animated Cartoon Water Shader on M_MediterraneanWater!
        var waterMat = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/M_MediterraneanWater.mat");
        var waterShader = Shader.Find("Orcos4/SalouCartoonWater");
        if (waterMat != null && waterShader != null)
        {
            waterMat.shader = waterShader;
            if (waterMat.HasProperty("_ShallowColor")) waterMat.SetColor("_ShallowColor", new Color(0.09f, 0.72f, 0.79f, 1f));
            if (waterMat.HasProperty("_MidColor")) waterMat.SetColor("_MidColor", new Color(0.04f, 0.50f, 0.72f, 1f));
            if (waterMat.HasProperty("_DeepColor")) waterMat.SetColor("_DeepColor", new Color(0.02f, 0.25f, 0.49f, 1f));
            if (waterMat.HasProperty("_FoamColor")) waterMat.SetColor("_FoamColor", new Color(0.94f, 0.99f, 1.0f, 1f));
            if (waterMat.HasProperty("_SkyTint")) waterMat.SetColor("_SkyTint", new Color(0.56f, 0.84f, 1.0f, 1f));
            if (waterMat.HasProperty("_WaveScale")) waterMat.SetFloat("_WaveScale", 0.15f);
            if (waterMat.HasProperty("_WaveSpeed")) waterMat.SetFloat("_WaveSpeed", 0.62f);
            if (waterMat.HasProperty("_FoamStrength")) waterMat.SetFloat("_FoamStrength", 0.84f);
            if (waterMat.HasProperty("_SparkleStrength")) waterMat.SetFloat("_SparkleStrength", 1.05f);
            EditorUtility.SetDirty(waterMat);
            Debug.Log("[SalouPortTexturizer] Applied & tuned custom Orcos4/SalouCartoonWater shader!");
        }

        // Create/refresh crisp painted sign & waving flag materials!
        var portSignMat = MakeSignMat("M_PortSignPainted", $"{TexDir}/T_PortDeSalouSign.png", litShader, 0.22f);
        var jetSignMat = MakeSignMat("M_JetSkiSignPainted", $"{TexDir}/T_JetSkiToursSign.png", litShader, 0.28f);
        ApplyDirectFacadePbr("M_JetSkiSignPainted", "T_JetSkiToursSign", Vector2.one, 0.28f, 0.85f);
        var dirSignMat = MakeSignMat("M_DirectionalSignsPainted", $"{TexDir}/T_DirectionalSigns.png", litShader, 0.22f);
        var rogerSignMat = MakeSignMat("M_NauticaRogerPainted", $"{TexDir}/T_NauticaRogerSign.png", litShader, 0.22f);
        var rentSignMat = MakeSignMat("M_RentABoatPainted", $"{TexDir}/T_RentABoatSign.png", litShader, 0.22f);
        var rentPosterMat = MakeSignMat("M_RentABoatPoster", $"{TexDir}/T_RentABoatPoster.png", litShader, 0.22f);
        var centralSignMat = MakeSignMat("M_CentralReservasPainted", $"{TexDir}/T_CentralReservasSign.png", litShader, 0.22f);
        var clubNauticEntranceMat = MakeSignMat("M_ClubNauticEntranceSign", $"{TexDir}/T_ClubNauticEntranceSign.png", litShader, 0.22f);
        var dorimarSignMat = MakeSignMat("M_DorimarPainted", $"{TexDir}/T_DorimarSign.png", litShader, 0.24f);
        var terrassaSignMat = MakeSignMat("M_TerrassaSignPainted", $"{TexDir}/T_TerrassaSign.png", litShader, 0.22f);

        MakeSignMat("M_Flag_ClubNautic", $"{TexDir}/T_Flag_ClubNautic.png", litShader, 0.18f);
        MakeSignMat("M_Flag_BlueFlag", $"{TexDir}/T_Flag_BlueFlag.png", litShader, 0.18f);
        MakeSignMat("M_Flag_Spain", $"{TexDir}/T_Flag_Spain.png", litShader, 0.18f);
        MakeSignMat("M_Flag_Catalonia", $"{TexDir}/T_Flag_Catalonia.png", litShader, 0.18f);
        MakeSignMat("M_Flag_SalouBlue", $"{TexDir}/T_Flag_SalouBlue.png", litShader, 0.18f);

        // Build/persist procedural sunlit Mediterranean Skybox & URP Global Post-Processing VolumeProfile
        var skyMat = CreateOrUpdateMediterraneanSkybox();
        var volProfile = CreateOrUpdateUrpVolumeProfile();

        // Open PortDeSalou.unity and bind signs, skybox, lighting, URP global post-processing & cameras!
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        BindSignFace("Port_De_Salou_SignFace", portSignMat);
        BindSignFace("JetSkiTours_SignFace", jetSignMat);
        BindSignFace("Port_Directional_SignFace", dirSignMat);
        BindSignFace("NauticaRoger_SignFace", rogerSignMat);
        BindSignFace("NauticaRoger_RoofSignFace", rogerSignMat);
        BindSignFace("RentABoat_SignFace", rentSignMat);
        BindSignFace("RentABoat_PosterFace", rentPosterMat);
        BindSignFace("CentralReservas_SignFace", centralSignMat);
        BindSignFace("ClubNautic_Entrance_SignFace", clubNauticEntranceMat);
        BindSignFace("Dorimar_Sign_Starboard", dorimarSignMat);
        BindSignFace("Dorimar_Sign_Port", dorimarSignMat);
        BindSignFace("Terrassa_SignFace", terrassaSignMat);

        ApplyMediterraneanAtmosphereAndPostProcessing(skyMat, volProfile);

        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(scene, ScenePath);

        // Render updated live Unity 6 textured + post-processed screenshots!
        string outDir = @"C:\Users\javie\Desktop\Orcos 4\Concept Art";
        if (!Directory.Exists(outDir)) Directory.CreateDirectory(outDir);
        RenderByName("Main Camera", Path.Combine(outDir, "13_unity6_port_textured_streetview.png"), 1280, 720);
        RenderByName("Cam_Gameplay_Overview", Path.Combine(outDir, "14_unity6_port_textured_overview.png"), 1280, 720);
        RenderByName("Cam_Espigon_Overview", Path.Combine(outDir, "15_unity6_port_espigon_overview.png"), 1280, 720);
        RenderByName("Cam_BoatCrane_RentABoat", Path.Combine(outDir, "26_unity6_crane_rentaboat_closeup.png"), 1280, 720);
        RenderByName("Cam_HotelPlanas_RealFacade", Path.Combine(outDir, "31_unity6_hotel_planas_real_texture.png"), 1280, 720);

        Debug.Log("[SalouPortTexturizer] Done! Port de Salou now has 4K ICGC real-ortho ground, photo-rectified Hotel Planas, 2K CC0 PBR textures, Mediterranean skybox & ACES URP post-processing.");
    }

    private static void ApplyDirectFacadePbr(string matName, string texBase, Vector2 tiling, float smoothness, float bumpScale)
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/{matName}.mat");
        if (mat == null) return;

        var alb = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{texBase}.png");
        var nrm = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{texBase}_Normal.png");

        if (alb != null)
        {
            if (mat.HasProperty("_BaseMap")) { mat.SetTexture("_BaseMap", alb); mat.SetTextureScale("_BaseMap", tiling); }
            if (mat.HasProperty("_MainTex")) { mat.SetTexture("_MainTex", alb); mat.SetTextureScale("_MainTex", tiling); }
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
        }
        if (nrm != null && mat.HasProperty("_BumpMap"))
        {
            mat.EnableKeyword("_NORMALMAP");
            mat.SetTexture("_BumpMap", nrm);
            mat.SetTextureScale("_BumpMap", tiling);
            if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", bumpScale);
        }
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(mat);
    }

    private static void ApplyRealOrthoGroundMaterial()
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/M_SalouPort_RealOrthoGround.mat");
        if (mat == null) return;

        var orthoTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/T_SalouPort_RealOrtho_4K.png");
        var detailAlb = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/T_SalouHarborConcrete_Albedo.png");
        var detailNrm = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/T_SalouHarborConcrete_Normal.png");

        if (orthoTex != null)
        {
            if (mat.HasProperty("_BaseMap")) { mat.SetTexture("_BaseMap", orthoTex); mat.SetTextureScale("_BaseMap", Vector2.one); }
            if (mat.HasProperty("_MainTex")) { mat.SetTexture("_MainTex", orthoTex); mat.SetTextureScale("_MainTex", Vector2.one); }
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
        }

        // Enable URP Lit Secondary Detail Albedo + Detail Normal tiled at 72x72 (~5m per tile across 360m ortho!)
        if (detailAlb != null && mat.HasProperty("_DetailAlbedoMap"))
        {
            mat.EnableKeyword("_DETAIL_MULX2");
            mat.SetTexture("_DetailAlbedoMap", detailAlb);
            mat.SetTextureScale("_DetailAlbedoMap", new Vector2(72f, 72f));
            if (mat.HasProperty("_DetailAlbedoMapScale")) mat.SetFloat("_DetailAlbedoMapScale", 0.22f);
        }
        if (detailNrm != null && mat.HasProperty("_DetailNormalMap"))
        {
            mat.EnableKeyword("_DETAIL_MULX2");
            mat.SetTexture("_DetailNormalMap", detailNrm);
            mat.SetTextureScale("_DetailNormalMap", new Vector2(72f, 72f));
            if (mat.HasProperty("_DetailNormalMapScale")) mat.SetFloat("_DetailNormalMapScale", 0.65f);
        }
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.16f);
        EditorUtility.SetDirty(mat);
    }

    private static void ConfigureTextureImporters()
    {
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { TexDir }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) continue;

            bool changed = false;
            bool isNormal = path.EndsWith("_Normal.png");
            bool isOcclusion = path.EndsWith("_Occlusion.png");
            bool is4kOrtho = path.Contains("RealOrtho_4K");
            bool clamp = is4kOrtho || path.Contains("RealFacade") || path.Contains("PortCapitania") || path.Contains("GasolineraNautica") || path.Contains("Sign") || path.Contains("Flag") || path.Contains("Poster");

            if (isNormal)
            {
                if (ti.textureType != TextureImporterType.NormalMap)
                {
                    ti.textureType = TextureImporterType.NormalMap;
                    changed = true;
                }
            }
            else if (isOcclusion)
            {
                if (ti.sRGBTexture)
                {
                    ti.sRGBTexture = false;
                    changed = true;
                }
            }

            int desiredMax = is4kOrtho ? 4096 : 2048;
            if (ti.maxTextureSize < desiredMax)
            {
                ti.maxTextureSize = desiredMax;
                changed = true;
            }
            if (ti.filterMode != FilterMode.Trilinear)
            {
                ti.filterMode = FilterMode.Trilinear;
                changed = true;
            }
            int desiredAniso = (clamp && !is4kOrtho) ? 4 : 8;
            if (ti.anisoLevel != desiredAniso)
            {
                ti.anisoLevel = desiredAniso;
                changed = true;
            }

            TextureWrapMode desiredWrap = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            if (ti.wrapMode != desiredWrap)
            {
                ti.wrapMode = desiredWrap;
                changed = true;
            }

            if (changed) ti.SaveAndReimport();
        }
    }

    private static Material CreateOrUpdateMediterraneanSkybox()
    {
        var skyShader = Shader.Find("Skybox/Procedural");
        if (skyShader == null)
        {
            Debug.LogWarning("[SalouPortTexturizer] Skybox/Procedural shader not found.");
            return null;
        }

        var skyMat = AssetDatabase.LoadAssetAtPath<Material>(SkyMatPath);
        if (skyMat == null)
        {
            skyMat = new Material(skyShader);
            AssetDatabase.CreateAsset(skyMat, SkyMatPath);
        }
        else
        {
            skyMat.shader = skyShader;
        }

        if (skyMat.HasProperty("_SunDisk")) skyMat.SetFloat("_SunDisk", 2f); // High Quality glowing sun disc
        if (skyMat.HasProperty("_SunSize")) skyMat.SetFloat("_SunSize", 0.045f);
        if (skyMat.HasProperty("_SunSizeConvergence")) skyMat.SetFloat("_SunSizeConvergence", 6.0f);
        if (skyMat.HasProperty("_AtmosphereThickness")) skyMat.SetFloat("_AtmosphereThickness", 0.72f);
        if (skyMat.HasProperty("_SkyTint")) skyMat.SetColor("_SkyTint", new Color(0.28f, 0.62f, 0.94f, 1f));
        if (skyMat.HasProperty("_GroundColor")) skyMat.SetColor("_GroundColor", new Color(0.58f, 0.76f, 0.86f, 1f));
        if (skyMat.HasProperty("_Exposure")) skyMat.SetFloat("_Exposure", 1.25f);
        EditorUtility.SetDirty(skyMat);
        return skyMat;
    }

    private static VolumeProfile CreateOrUpdateUrpVolumeProfile()
    {
        if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath) != null)
        {
            AssetDatabase.DeleteAsset(VolumeProfilePath);
        }

        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        profile.name = "Salou_URP_VolumeProfile";
        AssetDatabase.CreateAsset(profile, VolumeProfilePath);

        var tonemapping = ScriptableObject.CreateInstance<Tonemapping>();
        tonemapping.name = "Tonemapping";
        tonemapping.active = true;
        tonemapping.mode.overrideState = true;
        tonemapping.mode.value = TonemappingMode.ACES;
        AssetDatabase.AddObjectToAsset(tonemapping, profile);
        profile.components.Add(tonemapping);

        var bloom = ScriptableObject.CreateInstance<Bloom>();
        bloom.name = "Bloom";
        bloom.active = true;
        bloom.threshold.overrideState = true;
        bloom.threshold.value = 1.05f;
        bloom.intensity.overrideState = true;
        bloom.intensity.value = 0.32f;
        bloom.scatter.overrideState = true;
        bloom.scatter.value = 0.62f;
        bloom.tint.overrideState = true;
        bloom.tint.value = new Color(1.0f, 0.97f, 0.92f, 1f);
        AssetDatabase.AddObjectToAsset(bloom, profile);
        profile.components.Add(bloom);

        var colorAdj = ScriptableObject.CreateInstance<ColorAdjustments>();
        colorAdj.name = "ColorAdjustments";
        colorAdj.active = true;
        colorAdj.postExposure.overrideState = true;
        colorAdj.postExposure.value = 0.12f;
        colorAdj.contrast.overrideState = true;
        colorAdj.contrast.value = 10f;
        colorAdj.saturation.overrideState = true;
        colorAdj.saturation.value = 14f;
        AssetDatabase.AddObjectToAsset(colorAdj, profile);
        profile.components.Add(colorAdj);

        var vignette = ScriptableObject.CreateInstance<Vignette>();
        vignette.name = "Vignette";
        vignette.active = true;
        vignette.color.overrideState = true;
        vignette.color.value = new Color(0.05f, 0.10f, 0.18f, 1f);
        vignette.intensity.overrideState = true;
        vignette.intensity.value = 0.16f;
        vignette.smoothness.overrideState = true;
        vignette.smoothness.value = 0.45f;
        AssetDatabase.AddObjectToAsset(vignette, profile);
        profile.components.Add(vignette);

        EditorUtility.SetDirty(profile);
        return profile;
    }

    private static void ApplyMediterraneanAtmosphereAndPostProcessing(Material skyMat, VolumeProfile volProfile)
    {
        // 1. Procedural Skybox + Trilight Ambient + Warm Coastal Linear Horizon Fog
        if (skyMat != null) RenderSettings.skybox = skyMat;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.54f, 0.76f, 0.98f);
        RenderSettings.ambientEquatorColor = new Color(0.84f, 0.78f, 0.67f);
        RenderSettings.ambientGroundColor = new Color(0.32f, 0.44f, 0.56f);

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.75f, 0.88f, 0.97f);
        RenderSettings.fogStartDistance = 260f;
        RenderSettings.fogEndDistance = 1250f;

        // 2. Refine Mediterranean Sun directional light & bind RenderSettings.sun
        Light sunLight = null;
        foreach (var l in Object.FindObjectsByType<Light>())
        {
            if (l.type == LightType.Directional)
            {
                sunLight = l;
                break;
            }
        }
        if (sunLight != null)
        {
            sunLight.color = new Color(1.0f, 0.95f, 0.85f);
            sunLight.intensity = 1.45f;
            sunLight.shadows = LightShadows.Soft;
            sunLight.shadowStrength = 0.72f;
            sunLight.shadowBias = 0.04f;
            sunLight.shadowNormalBias = 0.35f;
            RenderSettings.sun = sunLight;
        }

        // 3. Create/update URP Global Post-Processing Volume at 05_Lights_And_Cameras/Salou_Global_PostProcess_Volume
        var parentGo = GameObject.Find("05_Lights_And_Cameras");
        if (parentGo == null) parentGo = new GameObject("05_Lights_And_Cameras");

        var volTransform = parentGo.transform.Find("Salou_Global_PostProcess_Volume");
        GameObject volGo = volTransform != null ? volTransform.gameObject : GameObject.Find("Salou_Global_PostProcess_Volume");
        if (volGo == null) volGo = new GameObject("Salou_Global_PostProcess_Volume");
        volGo.transform.SetParent(parentGo.transform, false);

        var volume = volGo.GetComponent<Volume>();
        if (volume == null) volume = volGo.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 1f;
        volume.weight = 1f;
        volume.sharedProfile = volProfile;
        EditorUtility.SetDirty(volume);

        // 4. Switch perspective cameras to Skybox & enable URP Post-Processing on EVERY camera!
        foreach (var cam in Object.FindObjectsByType<Camera>())
        {
            if (cam.name != "Cam_TopDown_GoogleMaps")
            {
                cam.clearFlags = CameraClearFlags.Skybox;
            }
            if (cam.farClipPlane < 1350f)
            {
                cam.farClipPlane = 1350f;
            }
            var camData = cam.GetComponent<UniversalAdditionalCameraData>();
            if (camData == null) camData = cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            EditorUtility.SetDirty(cam);
            EditorUtility.SetDirty(camData);
        }

        DynamicGI.UpdateEnvironment();
    }

    private static void BindSignFace(string objectName, Material mat)
    {
        if (mat == null) return;
        var go = GameObject.Find(objectName);
        if (go == null) return;
        var rend = go.GetComponent<Renderer>();
        if (rend != null) rend.sharedMaterial = mat;
    }

    private static void ApplyPbrSet(
        string matName,
        string texPrefix,
        Vector2 tiling,
        float smoothness,
        float bumpScale,
        float occlusionStrength,
        Color? tint = null)
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/{matName}.mat");
        if (mat == null) return;

        var alb = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{texPrefix}_Albedo.png");
        var nrm = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{texPrefix}_Normal.png");
        var occ = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{texPrefix}_Occlusion.png");

        if (alb != null)
        {
            if (mat.HasProperty("_BaseMap")) { mat.SetTexture("_BaseMap", alb); mat.SetTextureScale("_BaseMap", tiling); }
            if (mat.HasProperty("_MainTex")) { mat.SetTexture("_MainTex", alb); mat.SetTextureScale("_MainTex", tiling); }
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint ?? Color.white);
        }
        if (nrm != null && mat.HasProperty("_BumpMap"))
        {
            mat.EnableKeyword("_NORMALMAP");
            mat.SetTexture("_BumpMap", nrm);
            mat.SetTextureScale("_BumpMap", tiling);
            if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", bumpScale);
        }
        if (occ != null && mat.HasProperty("_OcclusionMap"))
        {
            mat.EnableKeyword("_OCCLUSIONMAP");
            mat.SetTexture("_OcclusionMap", occ);
            mat.SetTextureScale("_OcclusionMap", tiling);
            if (mat.HasProperty("_OcclusionStrength")) mat.SetFloat("_OcclusionStrength", occlusionStrength);
        }
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(mat);
    }

    private static Material MakeSignMat(string matName, string texPath, Shader shader, float smoothness = 0.22f)
    {
        string path = $"{MatDir}/{matName}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        else
        {
            mat.shader = shader;
        }
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        if (tex != null)
        {
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        }
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void RenderByName(string camName, string filePath, int w, int h)
    {
        var go = GameObject.Find(camName);
        if (go == null) return;
        var cam = go.GetComponent<Camera>();
        if (cam == null) return;
        bool prev = cam.enabled;
        cam.enabled = true;
        var rt = new RenderTexture(w, h, 24);
        cam.targetTexture = rt;
        cam.Render();
        cam.Render();
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        RenderTexture.active = rt;
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        cam.targetTexture = null;
        RenderTexture.active = null;
        UnityEngine.Object.DestroyImmediate(rt);
        File.WriteAllBytes(filePath, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
        cam.enabled = prev;
        Debug.Log($"[SalouPortTexturizer] Rendered {filePath}");
    }
}
