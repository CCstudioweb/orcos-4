using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class SalouPortTexturizer
{
    private const string TexDir = "Assets/Textures/SalouPort";
    private const string MatDir = "Assets/Materials/SalouPort";
    private const string ImportsDir = "Assets/Imports/Environment";
    private const string ScenePath = "Assets/Scenes/PortDeSalou.unity";

    [MenuItem("Orcos 4/Apply Stylized Mediterranean Textures & Water")]
    public static void ApplyTextures()
    {
        Debug.Log("[SalouPortTexturizer] Applying stylized Mediterranean textures, smooth Club Nautic concrete, flags, upright signs & cartoon water...");
        AssetDatabase.Refresh();

        // Mark all *_Normal.png as Normal Maps and set Clamp wrap mode on all Sign & Flag textures!
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { TexDir }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) continue;
            bool changed = false;
            bool clamp = path.Contains("Sign") || path.Contains("Flag") || path.Contains("Poster");
            if (path.EndsWith("_Normal.png") && ti.textureType != TextureImporterType.NormalMap)
            {
                ti.textureType = TextureImporterType.NormalMap;
                changed = true;
            }
            if (clamp)
            {
                if (ti.wrapMode != TextureWrapMode.Clamp)
                {
                    ti.wrapMode = TextureWrapMode.Clamp;
                    changed = true;
                }
            }
            else if (ti.wrapMode != TextureWrapMode.Repeat)
            {
                ti.wrapMode = TextureWrapMode.Repeat;
                changed = true;
            }
            if (changed) ti.SaveAndReimport();
        }

        // Bind textures + normal maps + clean world-scale tiling to our SalouPort materials!
        ApplyPair("M_HarborConcrete", "SalouHarborConcrete", new Vector2(1.4f, 1.4f), 0.14f);
        ApplyPair("M_PierWalkway", "SalouPierPaving", new Vector2(1.8f, 1.8f), 0.18f, new Color(0.98f, 0.96f, 0.92f));
        ApplyCustomPair("M_AsphaltRoad", "T_SalouPlainAsphalt_Albedo.png", "T_SalouAsphalt_Normal.png", new Vector2(1.4f, 2.2f), 0.16f, new Color(0.92f, 0.91f, 0.89f));
        ApplyPair("M_StoneSeawall", "SalouSeawallStone", new Vector2(1.8f, 1.8f), 0.12f);
        ApplySmoothConcrete("M_NauticConcrete", new Color(0.95f, 0.94f, 0.91f), 0.22f);
        ApplyPair("M_PontoonWood", "SalouWoodPlanks", new Vector2(1.0f, 5.0f), 0.20f);
        ApplyPair("M_PergolaWood", "SalouWoodPlanks", new Vector2(1.0f, 3.0f), 0.18f, new Color(0.76f, 0.56f, 0.38f));
        ApplyPair("M_HotelPlanasCream", "SalouMedFacade", new Vector2(1.2f, 1.2f), 0.22f, new Color(1.0f, 0.95f, 0.86f));
        ApplyPair("M_MedOchre", "SalouMedFacade", new Vector2(1.2f, 1.2f), 0.22f, new Color(0.96f, 0.84f, 0.68f));
        ApplyPair("M_CityStuccoWarm", "SalouMedFacade", new Vector2(1.1f, 1.1f), 0.20f, new Color(0.98f, 0.93f, 0.84f));
        ApplyPair("M_CityStuccoPeach", "SalouMedFacade", new Vector2(1.1f, 1.1f), 0.20f, new Color(0.96f, 0.82f, 0.70f));
        ApplyPair("M_Terracotta", "SalouTerracotta", new Vector2(2.0f, 2.0f), 0.20f);
        ApplyPair("M_SalouSand", "SalouSand", new Vector2(14.0f, 8.0f), 0.10f);

        // Ensure Kenney CC0 & Poly Pizza nautical URP materials bind their textures cleanly (zero pink shaders!)
        var litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        MakeSignMat("M_KenneyCars", $"{ImportsDir}/Cars/Textures/colormap.png", litShader, 0.45f);
        MakeSignMat("M_KenneyWatercraft", $"{ImportsDir}/Watercraft/Textures/colormap.png", litShader, 0.42f);
        MakeSignMat("M_Boat_CabinCruiser", $"{ImportsDir}/Boats/Textures/T_Boat_CabinCruiser.png", litShader, 0.34f);
        MakeSignMat("M_Boat_FishingTrawler", $"{ImportsDir}/Boats/Textures/T_Boat_FishingTrawler.png", litShader, 0.28f);
        MakeSignMat("M_Boat_ModernSailboat", $"{ImportsDir}/Boats/Textures/T_Boat_ModernSailboat.png", litShader, 0.36f);

        // Apply custom animated Cartoon Water Shader to M_MediterraneanWater!
        var waterMat = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/M_MediterraneanWater.mat");
        var waterShader = Shader.Find("Orcos4/SalouCartoonWater");
        if (waterMat != null && waterShader != null)
        {
            waterMat.shader = waterShader;
            EditorUtility.SetDirty(waterMat);
            Debug.Log("[SalouPortTexturizer] Applied custom Orcos4/SalouCartoonWater shader!");
        }

        // Create/refresh crisp painted sign & waving flag materials!
        var portSignMat = MakeSignMat("M_PortSignPainted", $"{TexDir}/T_PortDeSalouSign.png", litShader, 0.22f);
        var jetSignMat = MakeSignMat("M_JetSkiSignPainted", $"{TexDir}/T_JetSkiToursSign.png", litShader, 0.22f);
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

        // Open PortDeSalou.unity and bind painted sign materials ONLY to dedicated upright Quad faces!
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

        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(scene, ScenePath);

        // Render updated live Unity 6 textured screenshots!
        string outDir = @"C:\Users\javie\Desktop\Orcos 4\Concept Art";
        if (!Directory.Exists(outDir)) Directory.CreateDirectory(outDir);
        RenderByName("Main Camera", Path.Combine(outDir, "13_unity6_port_textured_streetview.png"), 1280, 720);
        RenderByName("Cam_Gameplay_Overview", Path.Combine(outDir, "14_unity6_port_textured_overview.png"), 1280, 720);
        RenderByName("Cam_Espigon_Overview", Path.Combine(outDir, "15_unity6_port_espigon_overview.png"), 1280, 720);
        RenderByName("Cam_BoatCrane_RentABoat", Path.Combine(outDir, "26_unity6_crane_rentaboat_closeup.png"), 1280, 720);

        Debug.Log("[SalouPortTexturizer] Done! Port de Salou is now fully textured in stylized Mediterranean URP.");
    }

    private static void ApplySmoothConcrete(string matName, Color color, float smoothness)
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/{matName}.mat");
        if (mat == null) return;
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", null);
        if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", null);
        if (mat.HasProperty("_BumpMap")) { mat.SetTexture("_BumpMap", null); mat.DisableKeyword("_NORMALMAP"); }
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(mat);
    }

    private static void BindSignFace(string objectName, Material mat)
    {
        if (mat == null) return;
        var go = GameObject.Find(objectName);
        if (go == null) return;
        var rend = go.GetComponent<Renderer>();
        if (rend != null) rend.sharedMaterial = mat;
    }

    private static void ApplyPair(string matName, string texBase, Vector2 tiling, float smoothness, Color? tint = null)
    {
        ApplyCustomPair(matName, $"T_{texBase}_Albedo.png", $"T_{texBase}_Normal.png", tiling, smoothness, tint);
    }

    private static void ApplyCustomPair(string matName, string albFile, string nrmFile, Vector2 tiling, float smoothness, Color? tint = null)
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/{matName}.mat");
        if (mat == null) return;
        var alb = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{albFile}");
        var nrm = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{nrmFile}");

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
            if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", 0.75f);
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
