using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Standalone Editor builder for the real-scale Salou coastal surroundings around Port Esportiu de Salou:
/// - Platja de Llevant (East sculpted golden sand beach, wet shore, surf foam, chiringuitos, umbrellas, boardwalks, lifeguard towers, volleyball)
/// - Passeig de Jaume I (Iconic mosaic promenade, triple palm rows, Font dels Cargols, Fuente Cibernetica, roadway, textured beachfront hotels)
/// - Platja de Ponent (West curving sculpted beach strictly clear of West Jet Ski Spur, boardwalks, umbrellas, chiringuito, coastal rock groyne)
/// - Passeig de Miramar (Sunlit stone promenade, double palm rows, roadway, textured coastal apartments & villas)
/// - Upgrades existing plain building facades in 03_Hotel_Planas_And_Salou_Skyline / 02_Salou_Buildings (skipping Club Nautic, Hotel Planas & Terramar)
/// - Distant PortAventura World skyline silhouette (Red Force, Shambhala, Dragon Khan) & coastal hills
/// - Renders wide elevated coastal vista to Concept Art/27_unity6_salou_beaches_promenades.png
/// </summary>
public static class SalouSurroundingsBuilder
{
    private const string ScenePath = "Assets/Scenes/PortDeSalou.unity";
    private const string TexDir = "Assets/Textures/SalouSurroundings";
    private const string MatDir = "Assets/Materials/SalouSurroundings";
    private const string MeshDir = "Assets/Materials/SalouSurroundings/Meshes";
    private const string ImportsDir = "Assets/Imports/Environment";
    private const string RootName = "09_Salou_Surroundings_Beaches_And_Promenades";
    private const string RenderOutPath = @"C:\Users\javie\Desktop\Orcos 4\Concept Art\27_unity6_salou_beaches_promenades.png";

    private const float LandY = 1.40f;
    private const float WaterY = 0.00f;

    private sealed class BuildContext
    {
        public readonly Dictionary<string, Material> Mats = new Dictionary<string, Material>();
        public readonly System.Random Rng = new System.Random(41075);
        public readonly string[] PalmFbxs =
        {
            $"{ImportsDir}/Nature/tree_palmDetailedTall.fbx",
            $"{ImportsDir}/Nature/tree_palmTall.fbx",
            $"{ImportsDir}/Nature/tree_palmBend.fbx",
            $"{ImportsDir}/Nature/tree_palmDetailedShort.fbx"
        };
        public readonly string[] BushFbxs =
        {
            $"{ImportsDir}/Nature/plant_bushDetailed.fbx",
            $"{ImportsDir}/Nature/plant_bush.fbx",
            $"{ImportsDir}/Nature/plant_bushSmall.fbx"
        };
        public readonly string[] FlowerFbxs =
        {
            $"{ImportsDir}/Nature/flower_redA.fbx",
            $"{ImportsDir}/Nature/flower_yellowA.fbx"
        };
        public int MeshCounter;
    }

    [MenuItem("Orcos 4/Build Salou Surroundings (Beaches, Passeig Jaume I & Miramar)")]
    public static void BuildSurroundings()
    {
        Debug.Log("[SalouSurroundingsBuilder] Building real-scale Salou beaches, Passeig de Jaume I, Passeig de Miramar & Mediterranean building textures...");
        EnsureDirs();
        AssetDatabase.Refresh();
        ConfigureSurroundingsTextures();

        var ctx = new BuildContext();
        CreateMaterials(ctx);

        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        // Destroy ONLY our own root so we never touch Port de Salou core roots!
        var existingRoot = GameObject.Find(RootName);
        if (existingRoot != null)
        {
            UnityEngine.Object.DestroyImmediate(existingRoot);
        }

        // Ensure Mediterranean Sea plane spans comfortably past our extended east & west beaches
        EnsureSeaPlaneCoverage();

        var root = new GameObject(RootName);

        var llevantRoot = CreateChild(root.transform, "01_Platja_de_Llevant");
        var jaumeRoot = CreateChild(root.transform, "02_Passeig_de_Jaume_I");
        var ponentRoot = CreateChild(root.transform, "03_Platja_de_Ponent");
        var miramarRoot = CreateChild(root.transform, "04_Passeig_de_Miramar");
        var skylineRoot = CreateChild(root.transform, "05_PortAventura_And_Coastal_Skyline");
        var camRoot = CreateChild(root.transform, "06_Surroundings_Cameras");

        BuildPlatjaDeLlevant(ctx, llevantRoot.transform);
        BuildPasseigDeJaumeI(ctx, jaumeRoot.transform);
        BuildPlatjaDePonent(ctx, ponentRoot.transform);
        BuildPasseigDeMiramar(ctx, miramarRoot.transform);
        UpgradeExistingSalouBuildings(ctx);
        BuildPortAventuraAndCoastalSkyline(ctx, skylineRoot.transform);
        var vistaCam = BuildVerificationCamera(camRoot.transform);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.SaveScene(scene, ScenePath);

        RenderCameraToPng(vistaCam, RenderOutPath, 1920, 1080);

        Debug.Log($"[SalouSurroundingsBuilder] Done! Saved {ScenePath} and rendered coastal vista to {RenderOutPath}");
    }

    // =========================================================================
    // DIRECTORY, TEXTURE IMPORT & URP MATERIAL SETUP (ZERO PINK MATERIALS!)
    // =========================================================================

    private static void EnsureDirs()
    {
        foreach (var dir in new[] { "Assets/Materials", MatDir, MeshDir })
        {
            if (!AssetDatabase.IsValidFolder(dir))
            {
                string parent = Path.GetDirectoryName(dir).Replace("\\", "/");
                string leaf = Path.GetFileName(dir);
                AssetDatabase.CreateFolder(parent, leaf);
            }
        }
    }

    private static void ConfigureSurroundingsTextures()
    {
        if (!AssetDatabase.IsValidFolder(TexDir)) return;

        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { TexDir }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) continue;

            bool changed = false;
            bool isNormal = path.EndsWith("_Normal.png", StringComparison.OrdinalIgnoreCase);

            if (isNormal && ti.textureType != TextureImporterType.NormalMap)
            {
                ti.textureType = TextureImporterType.NormalMap;
                changed = true;
            }
            if (ti.wrapMode != TextureWrapMode.Repeat)
            {
                ti.wrapMode = TextureWrapMode.Repeat;
                changed = true;
            }
            if (ti.anisoLevel < 8)
            {
                ti.anisoLevel = 8;
                changed = true;
            }
            if (ti.maxTextureSize < 1024)
            {
                ti.maxTextureSize = 1024;
                changed = true;
            }
            if (changed) ti.SaveAndReimport();
        }
    }

    private static void CreateMaterials(BuildContext ctx)
    {
        var lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

        // Core textured beach & promenade materials
        ctx.Mats["goldenSand"] = MakePbrMat("M_Salou_GoldenSand", lit,
            "T_Salou_GoldenSand_Albedo.png", "T_Salou_GoldenSand_Normal.png",
            new Vector2(1f, 1f), Color.white, 0.10f, 0.0f, 0.85f);

        ctx.Mats["wetSand"] = MakePbrMat("M_Salou_WetShoreSand", lit,
            "T_Salou_WetShoreSand_Albedo.png", "T_Salou_WetShoreSand_Normal.png",
            new Vector2(1f, 1f), Color.white, 0.56f, 0.05f, 0.65f);

        ctx.Mats["jaumeTiles"] = MakePbrMat("M_Passeig_JaumeI_Tiles", lit,
            "T_Passeig_JaumeI_Tiles_Albedo.png", "T_Passeig_JaumeI_Tiles_Normal.png",
            new Vector2(1f, 1f), Color.white, 0.22f, 0.0f, 0.85f);

        ctx.Mats["miramarStone"] = MakePbrMat("M_Passeig_Miramar_Stone", lit,
            "T_Passeig_Miramar_Stone_Albedo.png", "T_Passeig_Miramar_Stone_Normal.png",
            new Vector2(1f, 1f), Color.white, 0.18f, 0.0f, 0.80f);

        // 4 Rich Mediterranean Building Facade materials for NEW buildings (UVs authored at 0.1 per meter -> tiling 1,1 = 10m per 3-floor tile)
        ctx.Mats["facadeHotelCream"] = MakePbrMat("M_Facade_SalouHotel_Cream", lit,
            "T_Facade_SalouHotel_Cream.png", "T_Facade_SalouHotel_Cream_Normal.png",
            new Vector2(1f, 1f), Color.white, 0.28f, 0.05f, 0.90f);

        ctx.Mats["facadeAptTerracotta"] = MakePbrMat("M_Facade_SalouApt_Terracotta", lit,
            "T_Facade_SalouApt_Terracotta.png", "T_Facade_SalouApt_Terracotta_Normal.png",
            new Vector2(1f, 1f), Color.white, 0.22f, 0.03f, 0.90f);

        ctx.Mats["facadeAptSandstone"] = MakePbrMat("M_Facade_SalouApt_Sandstone", lit,
            "T_Facade_SalouApt_Sandstone.png", "T_Facade_SalouApt_Sandstone_Normal.png",
            new Vector2(1f, 1f), Color.white, 0.24f, 0.04f, 0.90f);

        ctx.Mats["facadeShopfront"] = MakePbrMat("M_Facade_SalouShopfront_Ground", lit,
            "T_Facade_SalouShopfront_Ground.png", "T_Facade_SalouShopfront_Ground_Normal.png",
            new Vector2(1f, 1f), Color.white, 0.30f, 0.05f, 0.85f);

        // Same 4 facades at tiling (0.5, 0.5) for EXISTING OSM buildings (whose extruded UVs are 0.2 per meter -> 0.2 * 0.5 = 0.1 per meter = exact 3.33m per floor!)
        ctx.Mats["osmHotelCream"] = MakePbrMat("M_OSM_Facade_SalouHotel_Cream", lit,
            "T_Facade_SalouHotel_Cream.png", "T_Facade_SalouHotel_Cream_Normal.png",
            new Vector2(0.5f, 0.5f), Color.white, 0.28f, 0.05f, 0.90f);

        ctx.Mats["osmAptTerracotta"] = MakePbrMat("M_OSM_Facade_SalouApt_Terracotta", lit,
            "T_Facade_SalouApt_Terracotta.png", "T_Facade_SalouApt_Terracotta_Normal.png",
            new Vector2(0.5f, 0.5f), Color.white, 0.22f, 0.03f, 0.90f);

        ctx.Mats["osmAptSandstone"] = MakePbrMat("M_OSM_Facade_SalouApt_Sandstone", lit,
            "T_Facade_SalouApt_Sandstone.png", "T_Facade_SalouApt_Sandstone_Normal.png",
            new Vector2(0.5f, 0.5f), Color.white, 0.24f, 0.04f, 0.90f);

        ctx.Mats["osmShopfront"] = MakePbrMat("M_OSM_Facade_SalouShopfront_Ground", lit,
            "T_Facade_SalouShopfront_Ground.png", "T_Facade_SalouShopfront_Ground_Normal.png",
            new Vector2(0.5f, 0.5f), Color.white, 0.30f, 0.05f, 0.85f);

        // Translucent stylized sea-foam surf strips (URP Transparent)
        ctx.Mats["seaFoamOuter"] = MakeTransparentMat("M_Salou_SeaFoam_Outer", lit, new Color(0.95f, 0.99f, 1.0f, 0.78f), 0.35f);
        ctx.Mats["seaFoamInner"] = MakeTransparentMat("M_Salou_SeaFoam_Inner", lit, new Color(0.84f, 0.97f, 1.0f, 0.52f), 0.45f);

        // Architectural, beach prop, foliage & fountain materials
        ctx.Mats["whiteStucco"] = MakeSolidMat("M_Surr_WhiteStucco", lit, new Color(0.95f, 0.94f, 0.90f), 0.18f);
        ctx.Mats["creamStone"] = MakeSolidMat("M_Surr_CreamStone", lit, new Color(0.89f, 0.84f, 0.74f), 0.16f);
        ctx.Mats["terracottaRoof"] = MakeSolidMat("M_Surr_TerracottaRoof", lit, new Color(0.79f, 0.38f, 0.24f), 0.18f);
        ctx.Mats["roofConcrete"] = MakeSolidMat("M_Surr_RoofConcrete", lit, new Color(0.84f, 0.81f, 0.76f), 0.14f);
        ctx.Mats["roadAsphalt"] = MakeSolidMat("M_Surr_CoastalRoadAsphalt", lit, new Color(0.34f, 0.36f, 0.39f), 0.16f);
        ctx.Mats["sidewalkStone"] = MakeSolidMat("M_Surr_SidewalkStone", lit, new Color(0.82f, 0.78f, 0.70f), 0.15f);
        ctx.Mats["roadPaintWhite"] = MakeSolidMat("M_Surr_RoadPaintWhite", lit, new Color(0.95f, 0.95f, 0.92f), 0.12f);
        ctx.Mats["boardwalkWood"] = MakeSolidMat("M_Surr_BoardwalkWood", lit, new Color(0.66f, 0.49f, 0.31f), 0.16f);
        ctx.Mats["darkWood"] = MakeSolidMat("M_Surr_DarkTimber", lit, new Color(0.42f, 0.28f, 0.16f), 0.18f);
        ctx.Mats["thatchRoof"] = MakeSolidMat("M_Surr_ChiringuitoThatch", lit, new Color(0.82f, 0.69f, 0.42f), 0.08f);
        ctx.Mats["coastalBoulder"] = MakeSolidMat("M_Surr_CoastalBoulder", lit, new Color(0.72f, 0.66f, 0.56f), 0.10f);
        ctx.Mats["darkRock"] = MakeSolidMat("M_Surr_CoastalBoulderDark", lit, new Color(0.56f, 0.52f, 0.45f), 0.10f);

        // Vibrant beach & promenade accent colors
        ctx.Mats["turquoise"] = MakeSolidMat("M_Surr_Turquoise", lit, new Color(0.09f, 0.68f, 0.76f), 0.30f);
        ctx.Mats["coral"] = MakeSolidMat("M_Surr_Coral", lit, new Color(0.90f, 0.34f, 0.24f), 0.26f);
        ctx.Mats["sunYellow"] = MakeSolidMat("M_Surr_SunYellow", lit, new Color(0.96f, 0.79f, 0.18f), 0.28f);
        ctx.Mats["navyBlue"] = MakeSolidMat("M_Surr_NavyBlue", lit, new Color(0.10f, 0.32f, 0.64f), 0.32f);
        ctx.Mats["lifeguardRed"] = MakeSolidMat("M_Surr_LifeguardRed", lit, new Color(0.88f, 0.15f, 0.14f), 0.30f);
        ctx.Mats["safetyGreen"] = MakeSolidMat("M_Surr_SafetyGreen", lit, new Color(0.14f, 0.72f, 0.30f), 0.24f);
        ctx.Mats["metalPole"] = MakeSolidMat("M_Surr_BrushedMetal", lit, new Color(0.76f, 0.79f, 0.83f), 0.62f, 0.72f);
        ctx.Mats["darkMetal"] = MakeSolidMat("M_Surr_DarkMetal", lit, new Color(0.22f, 0.25f, 0.29f), 0.45f, 0.60f);
        ctx.Mats["glass"] = MakeSolidMat("M_Surr_ArchitecturalGlass", lit, new Color(0.14f, 0.40f, 0.56f), 0.88f, 0.25f);
        ctx.Mats["terracottaPot"] = MakeSolidMat("M_Surr_TerracottaPot", lit, new Color(0.68f, 0.34f, 0.22f), 0.18f);
        ctx.Mats["soil"] = MakeSolidMat("M_Surr_GardenSoil", lit, new Color(0.28f, 0.20f, 0.14f), 0.06f);

        // Foliage remapping materials (for Kenney Nature FBXs -> zero pink!)
        ctx.Mats["palmTrunk"] = MakeSolidMat("M_Surr_PalmTrunk", lit, new Color(0.49f, 0.35f, 0.22f), 0.10f);
        ctx.Mats["palmLeaf"] = MakeSolidMat("M_Surr_PalmLeaf", lit, new Color(0.19f, 0.54f, 0.20f), 0.20f);
        ctx.Mats["palmLeafBright"] = MakeSolidMat("M_Surr_PalmLeafBright", lit, new Color(0.30f, 0.66f, 0.24f), 0.22f);
        ctx.Mats["flowerRed"] = MakeSolidMat("M_Surr_FlowerRed", lit, new Color(0.88f, 0.20f, 0.36f), 0.22f);
        ctx.Mats["flowerYellow"] = MakeSolidMat("M_Surr_FlowerYellow", lit, new Color(0.98f, 0.82f, 0.16f), 0.22f);

        // Emissive fountain water, jets & streetlight globes
        ctx.Mats["fountainWater"] = MakeEmissiveMat("M_Surr_FountainWaterGlow", lit,
            new Color(0.08f, 0.76f, 0.88f), new Color(0.06f, 0.42f, 0.54f));
        ctx.Mats["fountainJet"] = MakeEmissiveMat("M_Surr_FountainJetGlow", lit,
            new Color(0.74f, 0.96f, 1.0f), new Color(0.32f, 0.84f, 0.98f) * 1.35f);
        ctx.Mats["lampGlow"] = MakeEmissiveMat("M_Surr_StreetlampGlow", lit,
            new Color(1.0f, 0.96f, 0.84f), new Color(1.0f, 0.92f, 0.68f) * 1.25f);
        ctx.Mats["bronzeStatue"] = MakeSolidMat("M_Surr_BronzeStatue", lit, new Color(0.36f, 0.30f, 0.22f), 0.55f, 0.68f);

        // Distant PortAventura skyline atmospheric silhouettes (subtle coastal haze tint)
        ctx.Mats["coasterRedForce"] = MakeSolidMat("M_Skyline_RedForce", lit, new Color(0.80f, 0.24f, 0.24f), 0.30f);
        ctx.Mats["coasterShambhala"] = MakeSolidMat("M_Skyline_ShambhalaWhite", lit, new Color(0.88f, 0.92f, 0.96f), 0.35f);
        ctx.Mats["coasterDragonBlue"] = MakeSolidMat("M_Skyline_DragonKhanBlue", lit, new Color(0.26f, 0.50f, 0.76f), 0.28f);
        ctx.Mats["distantHill"] = MakeSolidMat("M_Skyline_CostaDauradaHills", lit, new Color(0.56f, 0.68f, 0.72f), 0.06f);
    }

    private static Material MakeSolidMat(string name, Shader shader, Color color, float smoothness, float metallic = 0f)
    {
        string path = $"{MatDir}/{name}.mat";
        var mat = LoadOrCreateMat(path, shader);
        SetBaseProps(mat, color, smoothness, metallic);
        ClearTextures(mat);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material MakeEmissiveMat(string name, Shader shader, Color color, Color emission)
    {
        string path = $"{MatDir}/{name}.mat";
        var mat = LoadOrCreateMat(path, shader);
        SetBaseProps(mat, color, 0.68f, 0.05f);
        ClearTextures(mat);
        if (mat.HasProperty("_EmissionColor"))
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emission);
        }
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material MakeTransparentMat(string name, Shader shader, Color color, float smoothness)
    {
        string path = $"{MatDir}/{name}.mat";
        var mat = LoadOrCreateMat(path, shader);
        SetBaseProps(mat, color, smoothness, 0f);
        ClearTextures(mat);
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
        if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material MakePbrMat(string name, Shader shader, string albFile, string nrmFile, Vector2 tiling, Color tint, float smoothness, float metallic, float bumpScale)
    {
        string path = $"{MatDir}/{name}.mat";
        var mat = LoadOrCreateMat(path, shader);
        SetBaseProps(mat, tint, smoothness, metallic);

        var alb = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{albFile}");
        var nrm = string.IsNullOrEmpty(nrmFile) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{nrmFile}");

        if (alb != null)
        {
            if (mat.HasProperty("_BaseMap")) { mat.SetTexture("_BaseMap", alb); mat.SetTextureScale("_BaseMap", tiling); }
            if (mat.HasProperty("_MainTex")) { mat.SetTexture("_MainTex", alb); mat.SetTextureScale("_MainTex", tiling); }
        }
        if (nrm != null && mat.HasProperty("_BumpMap"))
        {
            mat.EnableKeyword("_NORMALMAP");
            mat.SetTexture("_BumpMap", nrm);
            mat.SetTextureScale("_BumpMap", tiling);
            if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", bumpScale);
        }
        else if (mat.HasProperty("_BumpMap"))
        {
            mat.SetTexture("_BumpMap", null);
            mat.DisableKeyword("_NORMALMAP");
        }
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material LoadOrCreateMat(string path, Shader shader)
    {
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
        return mat;
    }

    private static void SetBaseProps(Material mat, Color color, float smoothness, float metallic)
    {
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
    }

    private static void ClearTextures(Material mat)
    {
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", null);
        if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", null);
        if (mat.HasProperty("_BumpMap")) { mat.SetTexture("_BumpMap", null); mat.DisableKeyword("_NORMALMAP"); }
    }

    private static void EnsureSeaPlaneCoverage()
    {
        var sea = GameObject.Find("Mediterranean_Sea");
        if (sea != null && sea.transform.localScale.x < 220f)
        {
            sea.transform.localScale = new Vector3(240f, 1f, 150f);
        }
    }

    // =========================================================================
    // REAL GOOGLE EARTH / OSM COORDINATE CURVES FOR SALOU COASTLINE & PROMENADES
    // =========================================================================

    // Passeig de Jaume I southern beach-wall edge (strictly south of OSM 120273089, 428445449 & Fuente Cibernetica)
    private static float JaumeSouthWallZ(float x) => -38.0f - (x - 106f) * 0.105f;

    // Passeig de Jaume I center spine (matches real OSM pedestrian way (66.7,24) -> (158.2,12.9) -> (315.9,-5.1) -> (441.7,-19.6))
    private static float JaumeSpineZ(float x) => 22.0f - (x - 66f) * 0.112f;

    // Platja de Llevant real OSM shoreline (coastlineChain vertices 66..72 extended gently east to x=450)
    private static float LlevantShoreZ(float x)
    {
        if (x <= 122f) return Mathf.Lerp(-184.5f, -178.0f, Mathf.InverseLerp(106f, 122f, x));
        if (x <= 164f) return Mathf.Lerp(-178.0f, -174.5f, Mathf.InverseLerp(122f, 164f, x));
        if (x <= 205f) return Mathf.Lerp(-174.5f, -172.0f, Mathf.InverseLerp(164f, 205f, x));
        if (x <= 290f) return Mathf.Lerp(-172.0f, -174.0f, Mathf.InverseLerp(205f, 290f, x));
        return Mathf.Lerp(-174.0f, -176.5f, Mathf.InverseLerp(290f, 450f, x));
    }

    // Platja de Ponent real OSM shoreline (strictly north of West Jet Ski Spur at z=-115..-135!)
    private static float PonentShoreZ(float x)
    {
        // x goes from -385 (west) to -56 (beside west port fence)
        if (x >= -77f) return Mathf.Lerp(-77.8f, -84.0f, Mathf.InverseLerp(-77f, -56f, x));
        if (x >= -115f) return Mathf.Lerp(-49.4f, -77.8f, Mathf.InverseLerp(-115f, -77f, x));
        if (x >= -231f) return Mathf.Lerp(-15.0f, -49.4f, Mathf.InverseLerp(-231f, -115f, x));
        if (x >= -325f) return Mathf.Lerp(-12.9f, -15.0f, Mathf.InverseLerp(-325f, -231f, x));
        return Mathf.Lerp(-14.5f, -12.9f, Mathf.InverseLerp(-385f, -325f, x));
    }

    private const float MiramarSeawallZ = 25.0f;

    // =========================================================================
    // ZONE 1: PLATJA DE LLEVANT (EAST GRAND GOLDEN BEACH)
    // =========================================================================

    private static void BuildPlatjaDeLlevant(BuildContext ctx, Transform parent)
    {
        const float xMin = 106f;
        const float xMax = 450f;

        // 1. Sculpted golden sand beach mesh (always >= LandY + 0.06 inside landPolygon, then smoothly sloping into sea!)
        var sandMesh = CreateSculptedBeachMesh(ctx, "Mesh_PlatjaDeLlevant_Sand",
            xMin, xMax, 46, 18,
            JaumeSouthWallZ, LlevantShoreZ,
            dryTopY: LandY + 0.20f,
            landEdgeY: LandY + 0.06f,
            shoreExtendMeters: 38f,
            uvScaleMeters: 16f);
        CreateMeshGO("Platja_Llevant_Sculpted_GoldenSand", parent, sandMesh, ctx.Mats["goldenSand"], true);

        // 2. Damp golden-tan wet shoreline band hugging the surf edge
        var wetMesh = CreateShoreRibbonMesh(ctx, "Mesh_PlatjaDeLlevant_WetShore",
            xMin, xMax, 46, LlevantShoreZ,
            offsetStart: 13.5f, offsetEnd: 29.5f,
            yStart: 0.62f, yEnd: -0.10f,
            wavyAmp: 1.6f, uvMeters: 12f);
        CreateMeshGO("Platja_Llevant_WetShoreSand", parent, wetMesh, ctx.Mats["wetSand"], false);

        // 3. Dual organic scalloped translucent white sea-foam surf ribbons!
        var foamOuter = CreateShoreRibbonMesh(ctx, "Mesh_PlatjaDeLlevant_FoamOuter",
            xMin, xMax, 64, LlevantShoreZ,
            offsetStart: 22.0f, offsetEnd: 27.2f,
            yStart: 0.08f, yEnd: 0.06f,
            wavyAmp: 2.2f, uvMeters: 10f);
        CreateMeshGO("Platja_Llevant_SeaFoam_Primary", parent, foamOuter, ctx.Mats["seaFoamOuter"], false);

        var foamInner = CreateShoreRibbonMesh(ctx, "Mesh_PlatjaDeLlevant_FoamInner",
            xMin, xMax, 64, LlevantShoreZ,
            offsetStart: 29.0f, offsetEnd: 33.0f,
            yStart: 0.06f, yEnd: 0.05f,
            wavyAmp: 2.8f, uvMeters: 10f);
        CreateMeshGO("Platja_Llevant_SeaFoam_Secondary", parent, foamInner, ctx.Mats["seaFoamInner"], false);

        // 4. Antiguo Muelle Public Mirador Plaza & Monument al Pescador at (96.3, -202.1) (strictly east of port fence x >= 66!)
        BuildAntiguoMuelleAndFishermanMonument(ctx, parent);

        // 5. Coastal boulder rock transition between Antiguo Muelle bastion & Platja de Llevant sand
        var rocksRoot = CreateChild(parent, "Llevant_West_Coastal_Rocks");
        for (int i = 0; i < 16; i++)
        {
            float t = i / 15f;
            float rx = Mathf.Lerp(104.5f, 110.5f, t) + (i % 3 - 1) * 1.4f;
            float rz = Mathf.Lerp(-205f, -175f, t);
            float s = 2.4f + (i % 4) * 0.7f;
            CreatePrimitive(rocksRoot.transform, $"CoastalRock_{i + 1}", PrimitiveType.Cube,
                new Vector3(rx, 0.75f + (i % 2) * 0.35f, rz),
                new Vector3(s * 1.1f, s * 0.72f, s),
                (i % 2 == 0) ? ctx.Mats["coastalBoulder"] : ctx.Mats["darkRock"],
                new Vector3((i * 19) % 24 - 12f, i * 37f, (i * 13) % 20 - 10f));
        }

        // 6. Wooden Beach Boardwalks + Beach Showers leading from Passeig de Jaume I across the sand
        var walksRoot = CreateChild(parent, "Llevant_Wooden_Boardwalks");
        float[] walkXs = { 136f, 212f, 288f, 366f };
        for (int i = 0; i < walkXs.Length; i++)
        {
            float wx = walkXs[i];
            float zStart = JaumeSouthWallZ(wx) - 1.0f;
            float zEnd = LlevantShoreZ(wx) + 26f;
            BuildBeachBoardwalk(ctx, walksRoot.transform, $"Llevant_Boardwalk_{i + 1}", wx, zStart, zEnd, LandY + 0.21f, LandY + 0.12f);
        }

        // 7. 6 Colorful Beach Umbrella & Sun Lounger Clusters (~48 umbrellas + loungers)
        var umbrellasRoot = CreateChild(parent, "Llevant_Umbrellas_And_Loungers");
        float[] clusterXs = { 156f, 232f, 268f, 310f, 350f, 398f };
        for (int c = 0; c < clusterXs.Length; c++)
        {
            float cx = clusterXs[c];
            float cz = Mathf.Lerp(JaumeSouthWallZ(cx), LlevantShoreZ(cx), 0.64f);
            BuildUmbrellaCluster(ctx, umbrellasRoot.transform, $"Llevant_UmbrellaCluster_{c + 1}", cx, cz, LandY + 0.14f, 4, 2, c);
        }

        // 8. Iconic Salou Beach Chiringuito (Wooden Deck, Shaded Bar Pavilion, Stools, Surfboards!)
        BuildChiringuito(ctx, parent, "Chiringuito_Platja_de_Llevant", new Vector3(184f, LandY + 0.18f, -104f), -6f, true);
        BuildChiringuito(ctx, parent, "Chiringuito_Llevant_Este_Velomars", new Vector3(328f, LandY + 0.18f, -118f), -6f, false);

        // Colorful pedal boats (velomars) parked near the eastern shore!
        var boatsRoot = CreateChild(parent, "Llevant_Beach_PedalBoats");
        Material[] velMats = { ctx.Mats["sunYellow"], ctx.Mats["coral"], ctx.Mats["turquoise"], ctx.Mats["navyBlue"] };
        for (int v = 0; v < 4; v++)
        {
            float vx = 320f + v * 5.2f;
            float vz = LlevantShoreZ(vx) + 7f;
            BuildPedalBoat(ctx, boatsRoot.transform, $"Velomar_{v + 1}", new Vector3(vx, LandY + 0.08f, vz), -168f + v * 5f, velMats[v]);
        }

        // 9. Two Red/White Coastal Lifeguard Watchtowers (Socorrista)
        BuildLifeguardTower(ctx, parent, "Socorrista_Tower_Llevant_W", new Vector3(166f, LandY + 0.12f, -152f), -5f);
        BuildLifeguardTower(ctx, parent, "Socorrista_Tower_Llevant_E", new Vector3(346f, LandY + 0.12f, -155f), -5f);

        // 10. Two Beach Volleyball Courts
        BuildBeachVolleyballCourt(ctx, parent, "BeachVolleyball_Llevant_1", new Vector3(132f, LandY + 0.16f, -124f), -5f);
        BuildBeachVolleyballCourt(ctx, parent, "BeachVolleyball_Llevant_2", new Vector3(252f, LandY + 0.16f, -102f), -6f);
    }

    private static void BuildAntiguoMuelleAndFishermanMonument(BuildContext ctx, Transform parent)
    {
        var mirador = CreateChild(parent, "Mirador_Antiguo_Muelle_And_Pescador");

        // Public stone promenade deck east of East Quay perimeter wall (x = 67..102, z = -42..-206)
        CreatePrimitive(mirador.transform, "Mirador_Stone_Apron", PrimitiveType.Cube,
            new Vector3(84.5f, LandY + 0.06f, -124f), new Vector3(35f, 0.14f, 162f), ctx.Mats["miramarStone"]);

        // Circular stone bastion terrace at SE tip around Monument al Pescador (96.3, -202.1)
        CreatePrimitive(mirador.transform, "Mirador_SE_Circular_Plaza", PrimitiveType.Cylinder,
            new Vector3(92.0f, LandY + 0.09f, -200.0f), new Vector3(26.0f, 0.18f, 26.0f), ctx.Mats["creamStone"]);

        // Monument al Pescador (exact Google Earth anchor: (96.31, -202.12))
        var mon = CreateChild(mirador.transform, "Monument_al_Pescador");
        mon.transform.position = new Vector3(96.31f, LandY + 0.18f, -202.12f);
        CreatePrimitive(mon.transform, "Pedestal_Base", PrimitiveType.Cylinder, new Vector3(0f, 0.25f, 0f), new Vector3(4.2f, 0.5f, 4.2f), ctx.Mats["creamStone"]);
        CreatePrimitive(mon.transform, "Pedestal_Column", PrimitiveType.Cube, new Vector3(0f, 1.55f, 0f), new Vector3(1.5f, 2.1f, 1.5f), ctx.Mats["whiteStucco"]);
        CreatePrimitive(mon.transform, "Fisherman_Torso", PrimitiveType.Capsule, new Vector3(0f, 3.35f, 0f), new Vector3(0.72f, 0.95f, 0.62f), ctx.Mats["bronzeStatue"]);
        CreatePrimitive(mon.transform, "Fisherman_Head", PrimitiveType.Sphere, new Vector3(0f, 4.42f, 0f), new Vector3(0.46f, 0.50f, 0.46f), ctx.Mats["bronzeStatue"]);
        CreatePrimitive(mon.transform, "Fisherman_NetArm", PrimitiveType.Cube, new Vector3(0.55f, 3.65f, -0.35f), new Vector3(0.24f, 0.24f, 1.35f), ctx.Mats["bronzeStatue"], new Vector3(-28f, 22f, 0f));

        // Coastal palms along the public Antiguo Muelle walk
        for (int i = 0; i < 6; i++)
        {
            float pz = -62f - i * 24f;
            SpawnPalm(ctx, mirador.transform, $"Mirador_Palm_{i + 1}", new Vector3(72f + i * 2.1f, LandY + 0.14f, pz), 8.2f + (i % 3) * 1.1f, i * 47f);
        }
    }

    // =========================================================================
    // ZONE 2: PASSEIG DE JAUME I (EAST GRAND BOULEVARD, FUENTE CIBERNETICA & HOTELS)
    // =========================================================================

    private static void BuildPasseigDeJaumeI(BuildContext ctx, Transform parent)
    {
        const float xMin = 54f;
        const float xMax = 450f;
        const float promY = LandY + 0.22f;

        // 1. Grand patterned mosaic pedestrian promenade (split cleanly at x=124 so mosaic UVs have zero shear!)
        // West entry apron (x=54..125) connecting Font dels Cargols & Port access road to Passeig de Jaume I
        var westEntryMesh = CreateStripSurfaceMesh(ctx, "Mesh_PasseigJaumeI_WestEntry",
            xMin, 125f, 12,
            x => 8.0f,
            x => JaumeSpineZ(x) + 18.0f,
            promY, uvTileMeters: 8.5f);
        CreateMeshGO("Passeig_JaumeI_WestEntry_Mosaic", parent, westEntryMesh, ctx.Mats["jaumeTiles"], true);

        // South beach-edge connector apron (x=106..126) transitioning smoothly into the grand plaza
        var connMesh = CreateStripSurfaceMesh(ctx, "Mesh_PasseigJaumeI_SouthConnector",
            106f, 126f, 6,
            JaumeSouthWallZ,
            x => -26.0f,
            promY, uvTileMeters: 8.5f);
        CreateMeshGO("Passeig_JaumeI_SouthConnector_Mosaic", parent, connMesh, ctx.Mats["jaumeTiles"], true);

        // Main grand 48m-wide Passeig de Jaume I boulevard (x=124..450) framing Fuente Cibernetica & Platja de Llevant!
        var promMesh = CreateStripSurfaceMesh(ctx, "Mesh_PasseigJaumeI_Promenade",
            124f, xMax, 38,
            JaumeSouthWallZ,
            x => JaumeSpineZ(x) + 18.0f,
            promY, uvTileMeters: 8.5f);
        CreateMeshGO("Passeig_JaumeI_Mosaic_Promenade", parent, promMesh, ctx.Mats["jaumeTiles"], true);

        // 2. Low white Mediterranean coastal balustrade wall (H=0.85m) bordering Platja de Llevant
        var wallRoot = CreateChild(parent, "JaumeI_Seawall_Balustrade");
        BuildPromenadeBalustrade(ctx, wallRoot.transform, "JaumeI_Wall",
            106f, xMax, 38, JaumeSouthWallZ, promY, new[] { 136f, 212f, 288f, 366f });

        // 3. Parallel coastal roadway (Passeig de Jaume I carriageway) extending from x=150..450
        var roadRoot = CreateChild(parent, "JaumeI_Coastal_Roadway");
        var roadMesh = CreateStripSurfaceMesh(ctx, "Mesh_PasseigJaumeI_Road",
            152f, xMax, 28,
            x => JaumeSpineZ(x) + 18.0f,
            x => JaumeSpineZ(x) + 32.0f,
            promY - 0.04f, uvTileMeters: 10f);
        CreateMeshGO("Passeig_JaumeI_Carriageway", roadRoot.transform, roadMesh, ctx.Mats["roadAsphalt"], true);

        // North hotel sidewalk along the carriageway
        var northWalkMesh = CreateStripSurfaceMesh(ctx, "Mesh_PasseigJaumeI_NorthSidewalk",
            152f, xMax, 24,
            x => JaumeSpineZ(x) + 32.0f,
            x => JaumeSpineZ(x) + 39.5f,
            promY + 0.02f, uvTileMeters: 8f);
        CreateMeshGO("Passeig_JaumeI_North_Sidewalk", roadRoot.transform, northWalkMesh, ctx.Mats["sidewalkStone"], true);

        // Crisp white dashed road center markings along Passeig de Jaume I
        for (float rx = 160f; rx < xMax - 8f; rx += 11f)
        {
            float rz = JaumeSpineZ(rx) + 25.0f;
            CreatePrimitive(roadRoot.transform, $"RoadDash_{Mathf.RoundToInt(rx)}", PrimitiveType.Cube,
                new Vector3(rx, promY - 0.01f, rz), new Vector3(4.6f, 0.03f, 0.22f),
                ctx.Mats["roadPaintWhite"], new Vector3(0f, 6.4f, 0f));
        }

        // 4. Font dels Cargols at its EXACT Google Earth coordinate (+59.08, +16.66)!
        BuildFontDelsCargols(ctx, parent, new Vector3(59.08f, promY, 16.66f));

        // 5. Fuente Cibernetica (Cybernetic Fountain) at its EXACT Google Earth coordinate (+144.88, -17.55)!
        BuildFuenteCibernetica(ctx, parent, new Vector3(144.88f, promY, -17.55f));

        // 6. Triple Rows of Towering Mediterranean Palms, Streetlights, Benches & Flowerbeds!
        var palmsRoot = CreateChild(parent, "JaumeI_Palms_And_Streetscape");
        int pIdx = 0;
        for (float px = 78f; px <= xMax - 12f; px += 14.5f)
        {
            float spineZ = JaumeSpineZ(px);
            float southZ = (px < 106f) ? spineZ - 14f : JaumeSouthWallZ(px) + 4.2f;
            float midZ = spineZ + 1.5f;
            float northZ = spineZ + 14.2f;

            // Skip palms right inside Fuente Cibernetica basin (144.9, -17.6, R=13m) or existing building 120273089 (x=[70,114], z=[-36,9])
            if (!IsNearPoint(px, southZ, 144.9f, -17.6f, 15.5f) && !(px >= 68f && px <= 118f && southZ >= -38f && southZ <= 12f))
                SpawnPalm(ctx, palmsRoot.transform, $"JaumeI_Palm_S_{++pIdx}", new Vector3(px, promY, southZ), 8.6f + (pIdx % 3) * 1.4f, pIdx * 53f);

            if (!IsNearPoint(px, midZ, 144.9f, -17.6f, 15.5f) && !(px >= 68f && px <= 118f && midZ >= -38f && midZ <= 12f))
                SpawnPalm(ctx, palmsRoot.transform, $"JaumeI_Palm_M_{++pIdx}", new Vector3(px + 5.5f, promY, midZ), 9.4f + (pIdx % 4) * 1.1f, pIdx * 41f);

            SpawnPalm(ctx, palmsRoot.transform, $"JaumeI_Palm_N_{++pIdx}", new Vector3(px, promY, northZ), 8.2f + (pIdx % 3) * 1.2f, pIdx * 67f);

            // Sleek curved coastal promenade streetlights + wooden benches + flowerbeds every 29m
            if (Mathf.RoundToInt(px) % 2 == 0)
            {
                if (!IsNearPoint(px + 3f, southZ + 2.5f, 144.9f, -17.6f, 15f) && !(px >= 68f && px <= 118f && southZ <= 12f))
                {
                    BuildPromenadeStreetlight(ctx, palmsRoot.transform, $"JaumeI_Lamp_S_{pIdx}", new Vector3(px + 3f, promY, southZ + 2.5f), 6.4f);
                    BuildPromenadeBench(ctx, palmsRoot.transform, $"JaumeI_Bench_{pIdx}", new Vector3(px + 7.2f, promY, southZ + 1.8f), 6.4f);
                }
                BuildPromenadeStreetlight(ctx, palmsRoot.transform, $"JaumeI_Lamp_N_{pIdx}", new Vector3(px + 7.2f, promY, northZ + 2.2f), 186.4f);
            }
            if (pIdx % 3 == 0 && px > 170f)
            {
                BuildMediterraneanFlowerbed(ctx, palmsRoot.transform, $"JaumeI_Flowerbed_{pIdx}", new Vector3(px + 7f, promY, midZ - 6.5f), 6.4f);
            }
        }

        // 7. Lineup of 10 Multi-Story Textured Salou Beachfront Hotels & Apartments along Passeig de Jaume I!
        // Placed strictly clear of existing OSM buildings (which cover x=[155..271], z=[41..82])
        var hotelsRoot = CreateChild(parent, "JaumeI_Beachfront_Hotels_And_Apartments");

        // Iconic Xalet Bonet Modernista villa accent near its real anchor (+109.2, +85.8)
        BuildMediterraneanBuilding(ctx, hotelsRoot.transform, "Xalet_Bonet_Heritage_Villa",
            new Vector3(114f, LandY, 82f), 19f, 15f, 14.5f, 6.4f,
            ctx.Mats["facadeAptSandstone"], ctx.Mats["facadeShopfront"], ctx.Mats["terracottaRoof"],
            withBalconySlabs: true, withShopAwnings: true, withRooftopPergola: true);

        // Front-row grand beachfront hotels & apartments along Passeig de Jaume I (x = 282..442)
        // Plus one boutique hotel filling the open lot at x=128..150, z=56..78
        var jaumeHotels = new[]
        {
            (name: "Hotel_Salou_Mar_West",        x: 137f, zOff: 52f, w: 22f, d: 18f, h: 21.5f, fac: "facadeHotelCream",    roof: "roofConcrete"),
            (name: "Hotel_Passeig_JaumeI_1",      x: 289f, zOff: 51f, w: 26f, d: 20f, h: 27.5f, fac: "facadeHotelCream",    roof: "roofConcrete"),
            (name: "Apartaments_CostaDaurada_2",  x: 320f, zOff: 51f, w: 28f, d: 19f, h: 22.0f, fac: "facadeAptTerracotta", roof: "terracottaRoof"),
            (name: "Hotel_Llevant_Grand_3",       x: 354f, zOff: 52f, w: 32f, d: 22f, h: 33.0f, fac: "facadeHotelCream",    roof: "roofConcrete"),
            (name: "Residencial_Sol_Salou_4",     x: 390f, zOff: 51f, w: 28f, d: 20f, h: 24.5f, fac: "facadeAptSandstone",  roof: "terracottaRoof"),
            (name: "Hotel_Mediterrani_Plaza_5",   x: 425f, zOff: 52f, w: 32f, d: 22f, h: 30.0f, fac: "facadeAptTerracotta", roof: "roofConcrete"),
            // Second-row city skyline towers behind Passeig de Jaume I (x = 278..435)
            (name: "Torre_JaumeI_Back_1",         x: 286f, zOff: 84f, w: 28f, d: 20f, h: 25.0f, fac: "facadeAptSandstone",  roof: "roofConcrete"),
            (name: "Torre_JaumeI_Back_2",         x: 326f, zOff: 86f, w: 30f, d: 22f, h: 31.0f, fac: "facadeHotelCream",    roof: "roofConcrete"),
            (name: "Torre_JaumeI_Back_3",         x: 368f, zOff: 85f, w: 26f, d: 20f, h: 23.0f, fac: "facadeAptTerracotta", roof: "terracottaRoof"),
            (name: "Torre_JaumeI_Back_4",         x: 412f, zOff: 88f, w: 32f, d: 22f, h: 28.5f, fac: "facadeAptSandstone",  roof: "roofConcrete"),
        };

        foreach (var b in jaumeHotels)
        {
            float bz = JaumeSpineZ(b.x) + b.zOff;
            BuildMediterraneanBuilding(ctx, hotelsRoot.transform, b.name,
                new Vector3(b.x, LandY, bz), b.w, b.d, b.h, 6.4f,
                ctx.Mats[b.fac], ctx.Mats["facadeShopfront"], ctx.Mats[b.roof],
                withBalconySlabs: true, withShopAwnings: b.zOff < 60f, withRooftopPergola: b.h >= 24f);
        }
    }

    private static void BuildFontDelsCargols(BuildContext ctx, Transform parent, Vector3 pos)
    {
        var f = CreateChild(parent, "Font_dels_Cargols");
        f.transform.position = pos;

        CreatePrimitive(f.transform, "Basin_OuterRim", PrimitiveType.Cylinder, new Vector3(0f, 0.30f, 0f), new Vector3(7.4f, 0.30f, 7.4f), ctx.Mats["creamStone"]);
        CreatePrimitive(f.transform, "Basin_Water", PrimitiveType.Cylinder, new Vector3(0f, 0.44f, 0f), new Vector3(6.4f, 0.24f, 6.4f), ctx.Mats["fountainWater"]);
        CreatePrimitive(f.transform, "Center_Pedestal", PrimitiveType.Cylinder, new Vector3(0f, 0.85f, 0f), new Vector3(2.2f, 0.65f, 2.2f), ctx.Mats["whiteStucco"]);
        CreatePrimitive(f.transform, "Snail_Sculpture_Top", PrimitiveType.Sphere, new Vector3(0f, 1.85f, 0f), new Vector3(1.5f, 1.2f, 1.5f), ctx.Mats["terracottaPot"]);
        CreatePrimitive(f.transform, "Water_Spout_Jet", PrimitiveType.Cylinder, new Vector3(0f, 2.65f, 0f), new Vector3(0.28f, 0.85f, 0.28f), ctx.Mats["fountainJet"]);
    }

    private static void BuildFuenteCibernetica(BuildContext ctx, Transform parent, Vector3 pos)
    {
        var fc = CreateChild(parent, "Fuente_Cibernetica_Salou");
        fc.transform.position = pos;

        // Grand circular stepped plaza surround (Ø 26m) + recessed luminous fountain basin (Ø 20m)
        CreatePrimitive(fc.transform, "Plaza_Step_Outer", PrimitiveType.Cylinder, new Vector3(0f, 0.14f, 0f), new Vector3(26.5f, 0.14f, 26.5f), ctx.Mats["creamStone"]);
        CreatePrimitive(fc.transform, "Plaza_Rim_Wall", PrimitiveType.Cylinder, new Vector3(0f, 0.38f, 0f), new Vector3(22.4f, 0.26f, 22.4f), ctx.Mats["whiteStucco"]);
        CreatePrimitive(fc.transform, "Pool_Turquoise_Basin", PrimitiveType.Cylinder, new Vector3(0f, 0.48f, 0f), new Vector3(20.2f, 0.18f, 20.2f), ctx.Mats["fountainWater"]);
        CreatePrimitive(fc.transform, "Inner_Ring_Stone", PrimitiveType.Cylinder, new Vector3(0f, 0.56f, 0f), new Vector3(8.4f, 0.20f, 8.4f), ctx.Mats["whiteStucco"]);
        CreatePrimitive(fc.transform, "Inner_Pool_Glow", PrimitiveType.Cylinder, new Vector3(0f, 0.64f, 0f), new Vector3(7.2f, 0.14f, 7.2f), ctx.Mats["fountainJet"]);

        // Central soaring cybernetic water plume + 12 arching luminous radial water jets + perimeter bollards!
        CreatePrimitive(fc.transform, "Central_Water_Plume", PrimitiveType.Cylinder, new Vector3(0f, 3.65f, 0f), new Vector3(0.95f, 3.1f, 0.95f), ctx.Mats["fountainJet"]);
        CreatePrimitive(fc.transform, "Central_Plume_Crown", PrimitiveType.Sphere, new Vector3(0f, 6.75f, 0f), new Vector3(1.85f, 1.15f, 1.85f), ctx.Mats["fountainJet"]);

        int jets = 12;
        for (int i = 0; i < jets; i++)
        {
            float ang = i * (360f / jets);
            float rad = ang * Mathf.Deg2Rad;
            Vector3 dir = new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad));

            // Glowing inward-arching water jet
            Vector3 jetPos = dir * 6.8f + Vector3.up * 2.15f;
            Quaternion jetRot = Quaternion.LookRotation(-dir, Vector3.up) * Quaternion.Euler(26f, 0f, 0f);
            var jet = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            jet.name = $"CyberJet_{i + 1}";
            jet.transform.SetParent(fc.transform, false);
            jet.transform.localPosition = jetPos;
            jet.transform.localRotation = jetRot;
            jet.transform.localScale = new Vector3(0.32f, 2.25f, 0.32f);
            jet.GetComponent<Renderer>().sharedMaterial = ctx.Mats["fountainJet"];

            // Illuminated plaza perimeter bollard
            Vector3 bolPos = dir * 12.6f;
            CreatePrimitive(fc.transform, $"Bollard_Post_{i + 1}", PrimitiveType.Cylinder, bolPos + Vector3.up * 0.55f, new Vector3(0.24f, 0.55f, 0.24f), ctx.Mats["darkMetal"]);
            CreatePrimitive(fc.transform, $"Bollard_Glow_{i + 1}", PrimitiveType.Sphere, bolPos + Vector3.up * 1.15f, new Vector3(0.28f, 0.28f, 0.28f), ctx.Mats["lampGlow"]);
        }
    }

    // =========================================================================
    // ZONE 3: PLATJA DE PONENT (WEST CURVING GOLDEN BEACH — STRICTLY CLEAR OF WEST SPUR!)
    // =========================================================================

    private static void BuildPlatjaDePonent(BuildContext ctx, Transform parent)
    {
        const float xMin = -385f;
        const float xMax = -52f;

        // 1. Sculpted golden sand beach mesh (hugging north of real coastline & staying strictly clear of West Jet Ski Spur!)
        var sandMesh = CreateSculptedBeachMesh(ctx, "Mesh_PlatjaDePonent_Sand",
            xMin, xMax, 42, 16,
            x => MiramarSeawallZ,
            PonentShoreZ,
            dryTopY: LandY + 0.18f,
            landEdgeY: LandY + 0.06f,
            shoreExtendMeters: 32f,
            uvScaleMeters: 15f);
        CreateMeshGO("Platja_Ponent_Sculpted_GoldenSand", parent, sandMesh, ctx.Mats["goldenSand"], true);

        // 2. Damp wet-sand shoreline ribbon along Platja de Ponent
        var wetMesh = CreateShoreRibbonMesh(ctx, "Mesh_PlatjaDePonent_WetShore",
            xMin, xMax, 42, PonentShoreZ,
            offsetStart: 10.5f, offsetEnd: 24.5f,
            yStart: 0.58f, yEnd: -0.10f,
            wavyAmp: 1.4f, uvMeters: 12f);
        CreateMeshGO("Platja_Ponent_WetShoreSand", parent, wetMesh, ctx.Mats["wetSand"], false);

        // 3. Dual organic sea-foam surf strips
        var foamOuter = CreateShoreRibbonMesh(ctx, "Mesh_PlatjaDePonent_FoamOuter",
            xMin, xMax, 56, PonentShoreZ,
            offsetStart: 18.0f, offsetEnd: 22.8f,
            yStart: 0.08f, yEnd: 0.06f,
            wavyAmp: 1.9f, uvMeters: 10f);
        CreateMeshGO("Platja_Ponent_SeaFoam_Primary", parent, foamOuter, ctx.Mats["seaFoamOuter"], false);

        var foamInner = CreateShoreRibbonMesh(ctx, "Mesh_PlatjaDePonent_FoamInner",
            xMin, xMax, 56, PonentShoreZ,
            offsetStart: 24.5f, offsetEnd: 28.0f,
            yStart: 0.06f, yEnd: 0.05f,
            wavyAmp: 2.3f, uvMeters: 10f);
        CreateMeshGO("Platja_Ponent_SeaFoam_Secondary", parent, foamInner, ctx.Mats["seaFoamInner"], false);

        // 4. Coastal limestone boulder groyne transition separating Platja de Ponent from the Port west wall & fence
        // Stops cleanly at z = -88 (27m+ clear of West Jet Ski Spur at z = -115..-135!)
        var groyneRoot = CreateChild(parent, "Ponent_Port_Coastal_Rock_Groyne");
        for (int i = 0; i < 14; i++)
        {
            float t = i / 13f;
            float rx = Mathf.Lerp(-50.5f, -66.0f, t) + (i % 3 - 1) * 1.3f;
            float rz = Mathf.Lerp(-56.0f, -88.0f, t);
            float s = 2.2f + (i % 4) * 0.65f;
            CreatePrimitive(groyneRoot.transform, $"PonentRock_{i + 1}", PrimitiveType.Cube,
                new Vector3(rx, 0.85f + (i % 2) * 0.32f, rz),
                new Vector3(s * 1.15f, s * 0.72f, s),
                (i % 2 == 0) ? ctx.Mats["coastalBoulder"] : ctx.Mats["darkRock"],
                new Vector3((i * 17) % 24 - 12f, i * 43f, (i * 11) % 20 - 10f));
        }

        // 5. Four Wooden Beach Boardwalks + Showers
        var walksRoot = CreateChild(parent, "Ponent_Wooden_Boardwalks");
        float[] walkXs = { -78f, -148f, -238f, -328f };
        for (int i = 0; i < walkXs.Length; i++)
        {
            float wx = walkXs[i];
            float zEnd = PonentShoreZ(wx) + 14f;
            if (zEnd > MiramarSeawallZ - 12f) zEnd = MiramarSeawallZ - 12f;
            BuildBeachBoardwalk(ctx, walksRoot.transform, $"Ponent_Boardwalk_{i + 1}", wx, MiramarSeawallZ - 1.0f, zEnd, LandY + 0.19f, LandY + 0.11f);
        }

        // 6. Five Colorful Beach Umbrella & Sun Lounger Clusters
        var umbrellasRoot = CreateChild(parent, "Ponent_Umbrellas_And_Loungers");
        float[] clusterXs = { -96f, -172f, -214f, -278f, -352f };
        for (int c = 0; c < clusterXs.Length; c++)
        {
            float cx = clusterXs[c];
            float shoreZ = PonentShoreZ(cx);
            float cz = Mathf.Lerp(MiramarSeawallZ - 6f, shoreZ + 12f, 0.55f);
            int rows = (Mathf.Abs(MiramarSeawallZ - shoreZ) > 50f) ? 2 : 1;
            BuildUmbrellaCluster(ctx, umbrellasRoot.transform, $"Ponent_UmbrellaCluster_{c + 1}", cx, cz, LandY + 0.13f, 4, rows, c + 2);
        }

        // 7. Ponent Beach Chiringuito, Lifeguard Tower & Beach Volleyball Court
        BuildChiringuito(ctx, parent, "Chiringuito_Platja_de_Ponent", new Vector3(-130f, LandY + 0.17f, -4f), 14f, true);
        BuildLifeguardTower(ctx, parent, "Socorrista_Tower_Ponent", new Vector3(-106f, LandY + 0.12f, -32f), 18f);
        BuildBeachVolleyballCourt(ctx, parent, "BeachVolleyball_Ponent_1", new Vector3(-76f, LandY + 0.15f, -24f), 8f);
    }

    // =========================================================================
    // ZONE 4: PASSEIG DE MIRAMAR (WEST WATERFRONT PROMENADE & BEACHFRONT APARTMENTS)
    // =========================================================================

    private static void BuildPasseigDeMiramar(BuildContext ctx, Transform parent)
    {
        const float xMin = -385f;
        const float xMax = -42f;
        const float promY = LandY + 0.20f;

        // 1. 22m-wide sunlit stone coastal promenade (z = +25..+47)
        var promMesh = CreateStripSurfaceMesh(ctx, "Mesh_PasseigMiramar_Promenade",
            xMin, xMax, 38,
            x => MiramarSeawallZ,
            x => 47.0f,
            promY, uvTileMeters: 7.5f);
        CreateMeshGO("Passeig_Miramar_Stone_Promenade", parent, promMesh, ctx.Mats["miramarStone"], true);

        // 2. Low white Mediterranean coastal balustrade wall overlooking Platja de Ponent
        var wallRoot = CreateChild(parent, "Miramar_Seawall_Balustrade");
        BuildPromenadeBalustrade(ctx, wallRoot.transform, "Miramar_Wall",
            xMin, xMax, 34, x => MiramarSeawallZ, promY, new[] { -78f, -148f, -238f, -328f });

        // 3. Parallel coastal road (Passeig de Miramar carriageway, z = +47..+58) + north sidewalk (+58..+62)
        var roadRoot = CreateChild(parent, "Miramar_Coastal_Roadway");
        var roadMesh = CreateStripSurfaceMesh(ctx, "Mesh_PasseigMiramar_Road",
            xMin, xMax, 30, x => 47.0f, x => 58.0f, promY - 0.04f, uvTileMeters: 10f);
        CreateMeshGO("Passeig_Miramar_Carriageway", roadRoot.transform, roadMesh, ctx.Mats["roadAsphalt"], true);

        var nWalkMesh = CreateStripSurfaceMesh(ctx, "Mesh_PasseigMiramar_NorthSidewalk",
            xMin, xMax, 24, x => 58.0f, x => 62.5f, promY + 0.02f, uvTileMeters: 8f);
        CreateMeshGO("Passeig_Miramar_North_Sidewalk", roadRoot.transform, nWalkMesh, ctx.Mats["sidewalkStone"], true);

        for (float rx = xMin + 8f; rx < xMax - 8f; rx += 11f)
        {
            CreatePrimitive(roadRoot.transform, $"MiramarDash_{Mathf.RoundToInt(Mathf.Abs(rx))}", PrimitiveType.Cube,
                new Vector3(rx, promY - 0.01f, 52.5f), new Vector3(4.6f, 0.03f, 0.22f), ctx.Mats["roadPaintWhite"]);
        }

        // 4. Double Rows of Mediterranean Palms, Streetlights, Benches & Coastal Flowerbeds!
        var streetRoot = CreateChild(parent, "Miramar_Palms_And_Streetscape");
        int idx = 0;
        for (float px = xMin + 10f; px <= xMax - 8f; px += 15.0f)
        {
            SpawnPalm(ctx, streetRoot.transform, $"Miramar_Palm_S_{++idx}", new Vector3(px, promY, 28.8f), 7.8f + (idx % 3) * 1.2f, idx * 43f);
            SpawnPalm(ctx, streetRoot.transform, $"Miramar_Palm_N_{++idx}", new Vector3(px + 6.5f, promY, 43.2f), 8.4f + (idx % 3) * 1.1f, idx * 61f);

            if (idx % 4 == 0)
            {
                BuildPromenadeStreetlight(ctx, streetRoot.transform, $"Miramar_Lamp_S_{idx}", new Vector3(px + 4f, promY, 31.2f), 0f);
                BuildPromenadeBench(ctx, streetRoot.transform, $"Miramar_Bench_{idx}", new Vector3(px + 7.5f, promY, 27.6f), 0f);
                BuildMediterraneanFlowerbed(ctx, streetRoot.transform, $"Miramar_Flowerbed_{idx}", new Vector3(px + 2f, promY, 37.5f), 0f);
            }
        }

        // 5. Nine Multi-Story Textured Salou Beachfront Apartments & Summer Villas along Passeig de Miramar!
        // Placed strictly clear of existing OSM buildings:
        //   OSM occupied front-row Miramar: [-264..-232, z=60..86], [-188..-167, z=63..89], [-163..-107, z=62..99], [-107..-89, z=67..84], [-85..-46, z=66..108]
        var aptsRoot = CreateChild(parent, "Miramar_Beachfront_Apartments_And_Villas");
        var miramarBuildings = new[]
        {
            // Open front-row gap between -230 and -190
            (name: "Apartaments_Miramar_Playa_1",  x: -211f, z: 75f,  w: 28f, d: 20f, h: 22.0f, fac: "facadeAptTerracotta", roof: "terracottaRoof"),
            // West extension beyond OSM (-270 .. -380)
            (name: "Hotel_Ponent_Miramar_2",       x: -284f, z: 76f,  w: 28f, d: 20f, h: 25.5f, fac: "facadeHotelCream",    roof: "roofConcrete"),
            (name: "Residencial_Cambrils_3",       x: -316f, z: 75f,  w: 26f, d: 19f, h: 19.5f, fac: "facadeAptSandstone",  roof: "terracottaRoof"),
            (name: "Apartaments_Costa_Ponent_4",   x: -346f, z: 76f,  w: 24f, d: 19f, h: 23.0f, fac: "facadeAptTerracotta", roof: "roofConcrete"),
            (name: "Villa_Miramar_Oeste_5",        x: -374f, z: 74f,  w: 20f, d: 17f, h: 15.0f, fac: "facadeHotelCream",    roof: "terracottaRoof"),
            // Second-row coastal apartments behind west Miramar (z = 112..132)
            (name: "Apartaments_Ponent_Back_6",    x: -254f, z: 116f, w: 28f, d: 20f, h: 24.0f, fac: "facadeAptSandstone",  roof: "roofConcrete"),
            (name: "Residencial_Ponent_Back_7",    x: -292f, z: 118f, w: 30f, d: 22f, h: 27.0f, fac: "facadeHotelCream",    roof: "roofConcrete"),
            (name: "Edifici_Miramar_Back_8",       x: -332f, z: 116f, w: 28f, d: 20f, h: 21.5f, fac: "facadeAptTerracotta", roof: "terracottaRoof"),
            (name: "Villa_Salou_Sunset_Back_9",    x: -368f, z: 115f, w: 24f, d: 19f, h: 18.0f, fac: "facadeAptSandstone",  roof: "terracottaRoof"),
        };

        foreach (var b in miramarBuildings)
        {
            BuildMediterraneanBuilding(ctx, aptsRoot.transform, b.name,
                new Vector3(b.x, LandY, b.z), b.w, b.d, b.h, 0f,
                ctx.Mats[b.fac], ctx.Mats["facadeShopfront"], ctx.Mats[b.roof],
                withBalconySlabs: true, withShopAwnings: b.z < 90f, withRooftopPergola: b.h >= 22f);
        }
    }

    // =========================================================================
    // ZONE 5: UPGRADE EXISTING SALOU BUILDINGS WITH RICH MEDITERRANEAN FACADES!
    // =========================================================================

    private static void UpgradeExistingSalouBuildings(BuildContext ctx)
    {
        int upgradedCount = 0;
        var candidateRoots = new[]
        {
            GameObject.Find("02_Salou_Buildings"),
            GameObject.Find("03_Hotel_Planas_And_Salou_Skyline")
        };

        Material[] upperFacades =
        {
            ctx.Mats["osmHotelCream"],
            ctx.Mats["osmAptTerracotta"],
            ctx.Mats["osmAptSandstone"]
        };

        foreach (var bRoot in candidateRoots)
        {
            if (bRoot == null) continue;

            var renderers = bRoot.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null) continue;
                if (IsProtectedLandmark(r.transform)) continue;

                var mats = r.sharedMaterials;
                if (mats == null || mats.Length == 0) continue;

                float height = r.bounds.size.y;
                if (height < 2.2f) continue;

                // Extruded OSM buildings use subMesh 0 = Roof, subMesh 1 = Exterior Walls (with UVs at 0.2 per meter!)
                if (mats.Length >= 2)
                {
                    Material chosenWall;
                    if (height < 8.0f)
                        chosenWall = ctx.Mats["osmShopfront"];
                    else if (height >= 17.0f)
                        chosenWall = (i % 2 == 0) ? ctx.Mats["osmHotelCream"] : ctx.Mats["osmAptSandstone"];
                    else
                        chosenWall = upperFacades[i % upperFacades.Length];

                    Material chosenRoof = (i % 3 == 0) ? ctx.Mats["terracottaRoof"] : ctx.Mats["roofConcrete"];

                    var nextMats = new Material[mats.Length];
                    nextMats[0] = chosenRoof;
                    nextMats[1] = chosenWall;
                    for (int m = 2; m < mats.Length; m++) nextMats[m] = mats[m];
                    r.sharedMaterials = nextMats;
                    upgradedCount++;
                }
                else
                {
                    // Single-submesh plain building wall -> upgrade if flat cream/white/nauticWall
                    string mName = (mats[0] != null ? mats[0].name : "").ToLowerInvariant();
                    if (mName.Contains("stucco") || mName.Contains("cream") || mName.Contains("ochre") || mName.Contains("nautic"))
                    {
                        r.sharedMaterial = upperFacades[i % upperFacades.Length];
                        upgradedCount++;
                    }
                }
            }
        }

        Debug.Log($"[SalouSurroundingsBuilder] Upgraded {upgradedCount} existing Salou city buildings with 1024x1024 world-scale Mediterranean facade textures!");
    }

    private static bool IsProtectedLandmark(Transform t)
    {
        Transform cur = t;
        while (cur != null)
        {
            string n = cur.name;
            if (n.IndexOf("Club_Nautic", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Hotel_Planas", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Restaurante_Terramar", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Terraza_Del_Nautic", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
            cur = cur.parent;
        }
        return false;
    }

    // =========================================================================
    // ZONE 6: DISTANT PORTAVENTURA WORLD SKYLINE SILHOUETTE (EASTER EGG!)
    // =========================================================================

    private static void BuildPortAventuraAndCoastalSkyline(BuildContext ctx, Transform parent)
    {
        // Catalan mainland coastal plain north of Salou (z = +80..+920m) so ocean only appears to the south!
        CreatePrimitive(parent, "Salou_Inland_Mainland_Ground", PrimitiveType.Cube,
            new Vector3(40f, 0.95f, 520f), new Vector3(1700f, 0.40f, 880f), ctx.Mats["miramarStone"]);

        // Soft Costa Daurada / Serra de Llaberia distant coastal hills framing the far northern horizon
        var hills = CreateChild(parent, "Costa_Daurada_Distant_Hills");
        var hillSpecs = new[]
        {
            (x: -440f, z: 620f, w: 380f, h: 52f, d: 140f),
            (x: -140f, z: 650f, w: 420f, h: 64f, d: 160f),
            (x:  190f, z: 660f, w: 460f, h: 58f, d: 160f),
            (x:  520f, z: 620f, w: 420f, h: 48f, d: 140f),
        };
        for (int i = 0; i < hillSpecs.Length; i++)
        {
            var hs = hillSpecs[i];
            CreatePrimitive(hills.transform, $"DistantHill_{i + 1}", PrimitiveType.Sphere,
                new Vector3(hs.x, -8f, hs.z), new Vector3(hs.w, hs.h * 2f, hs.d), ctx.Mats["distantHill"]);
        }

        // PortAventura World distant coaster skyline silhouette to the NNE/ENE behind Hotel Planas & Passeig de Jaume I!
        var pa = CreateChild(parent, "PortAventura_Skyline_Silhouettes");
        pa.transform.position = new Vector3(365f, LandY, 510f);
        pa.transform.rotation = Quaternion.Euler(0f, -24f, 0f);

        // 1. RED FORCE (Ferrari Land) — iconic crimson vertical launch accelerator spire (tallest silhouette!)
        var rf = CreateChild(pa.transform, "Red_Force_Silhouette");
        rf.transform.localPosition = new Vector3(-75f, 0f, 0f);
        CreatePrimitive(rf.transform, "Left_LaunchTower", PrimitiveType.Cube, new Vector3(-11f, 36f, 0f), new Vector3(4.2f, 72f, 4.2f), ctx.Mats["coasterRedForce"], new Vector3(0f, 0f, -7f));
        CreatePrimitive(rf.transform, "Right_DropTower", PrimitiveType.Cube, new Vector3(11f, 36f, 0f), new Vector3(4.2f, 72f, 4.2f), ctx.Mats["coasterRedForce"], new Vector3(0f, 0f, 7f));
        CreatePrimitive(rf.transform, "TopHat_Arch", PrimitiveType.Cylinder, new Vector3(0f, 72.5f, 0f), new Vector3(16.5f, 2.8f, 16.5f), ctx.Mats["coasterRedForce"], new Vector3(90f, 0f, 0f));
        for (int b = 0; b < 5; b++)
        {
            float by = 14f + b * 12f;
            float bw = Mathf.Lerp(26f, 14f, b / 4f);
            CreatePrimitive(rf.transform, $"TrussBrace_{b + 1}", PrimitiveType.Cube, new Vector3(0f, by, 0f), new Vector3(bw, 1.8f, 3.2f), ctx.Mats["coasterRedForce"]);
        }

        // 2. SHAMBHALA — sweeping white hypercoaster camelback hills!
        var sh = CreateChild(pa.transform, "Shambhala_Silhouette");
        sh.transform.localPosition = new Vector3(18f, 0f, 18f);
        float[] hillHeights = { 54f, 42f, 34f, 26f };
        for (int h = 0; h < hillHeights.Length; h++)
        {
            float hx = -45f + h * 34f;
            float hh = hillHeights[h];
            // Camelback arch peak + white tubular supports
            CreatePrimitive(sh.transform, $"Camelback_Peak_{h + 1}", PrimitiveType.Sphere, new Vector3(hx, hh, 0f), new Vector3(28f, 16f, 6f), ctx.Mats["coasterShambhala"]);
            CreatePrimitive(sh.transform, $"Support_L_{h + 1}", PrimitiveType.Cylinder, new Vector3(hx - 7f, hh * 0.5f, 0f), new Vector3(2.2f, hh * 0.5f, 2.2f), ctx.Mats["coasterShambhala"], new Vector3(0f, 0f, -8f));
            CreatePrimitive(sh.transform, $"Support_R_{h + 1}", PrimitiveType.Cylinder, new Vector3(hx + 7f, hh * 0.5f, 0f), new Vector3(2.2f, hh * 0.5f, 2.2f), ctx.Mats["coasterShambhala"], new Vector3(0f, 0f, 8f));
        }

        // 3. DRAGON KHAN — iconic red-track / blue-support multi-looping coaster (3 unmistakable circular loops!)
        var dk = CreateChild(pa.transform, "Dragon_Khan_Silhouette");
        dk.transform.localPosition = new Vector3(115f, 0f, 8f);
        float[] loopX = { -28f, 0f, 24f };
        float[] loopR = { 16f, 12.5f, 10.5f };
        for (int l = 0; l < 3; l++)
        {
            float lx = loopX[l];
            float r = loopR[l];
            float cy = r + 7f;
            // Ring of 12 red track segments forming a sharp iconic vertical loop silhouette
            for (int s = 0; s < 12; s++)
            {
                float a = s * (360f / 12f) * Mathf.Deg2Rad;
                Vector3 segPos = new Vector3(lx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r, 0f);
                CreatePrimitive(dk.transform, $"Loop_{l + 1}_Seg_{s}", PrimitiveType.Cube,
                    segPos, new Vector3(r * 0.56f, 2.3f, 2.8f), ctx.Mats["coasterRedForce"],
                    new Vector3(0f, 0f, s * (360f / 12f) + 90f));
            }
            // Blue vertical support columns
            CreatePrimitive(dk.transform, $"BlueSupport_L_{l + 1}", PrimitiveType.Cylinder, new Vector3(lx - r * 0.7f, cy * 0.55f, 0f), new Vector3(1.8f, cy * 0.55f, 1.8f), ctx.Mats["coasterDragonBlue"]);
            CreatePrimitive(dk.transform, $"BlueSupport_R_{l + 1}", PrimitiveType.Cylinder, new Vector3(lx + r * 0.7f, cy * 0.55f, 0f), new Vector3(1.8f, cy * 0.55f, 1.8f), ctx.Mats["coasterDragonBlue"]);
        }
    }

    // =========================================================================
    // PROCEDURAL ARCHITECTURAL & COASTAL PROP BUILDERS
    // =========================================================================

    private static void BuildMediterraneanBuilding(
        BuildContext ctx, Transform parent, string name, Vector3 groundCenter,
        float widthX, float depthZ, float heightY, float yawDeg,
        Material upperFacadeMat, Material shopfrontMat, Material roofMat,
        bool withBalconySlabs, bool withShopAwnings, bool withRooftopPergola)
    {
        var bGo = CreateChild(parent, name);
        bGo.transform.position = groundCenter;
        bGo.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);

        const float shopH = 4.2f;
        float upperH = Mathf.Max(4.0f, heightY - shopH);

        // Ground-floor promenade shopfront arcade (world-scale UVs: 1 tile = 10m wide x shopH tall)
        var groundMesh = CreateTexturedBoxMesh(ctx, $"{name}_GroundMesh", widthX, shopH, depthZ, 10.0f, shopH);
        var groundGo = CreateMeshGO("Ground_Shopfront_Level", bGo.transform, groundMesh, ctx.Mats["roofConcrete"], shopfrontMat, true);
        groundGo.transform.localPosition = Vector3.zero;

        // Upper multi-story Mediterranean facade (world-scale UVs: 10m per 3-floor tile = 3.33m per floor!)
        var upperMesh = CreateTexturedBoxMesh(ctx, $"{name}_UpperMesh", widthX * 0.985f, upperH, depthZ * 0.985f, 10.0f, 10.0f);
        var upperGo = CreateMeshGO("Upper_Facade_Levels", bGo.transform, upperMesh, roofMat, upperFacadeMat, true);
        upperGo.transform.localPosition = new Vector3(0f, shopH, 0f);

        // Crisp rooftop parapet coping wall
        CreatePrimitive(bGo.transform, "Rooftop_Parapet_N", PrimitiveType.Cube, new Vector3(0f, heightY + 0.52f, depthZ * 0.48f), new Vector3(widthX + 0.4f, 1.05f, 0.55f), ctx.Mats["whiteStucco"]);
        CreatePrimitive(bGo.transform, "Rooftop_Parapet_S", PrimitiveType.Cube, new Vector3(0f, heightY + 0.52f, -depthZ * 0.48f), new Vector3(widthX + 0.4f, 1.05f, 0.55f), ctx.Mats["whiteStucco"]);
        CreatePrimitive(bGo.transform, "Rooftop_Parapet_W", PrimitiveType.Cube, new Vector3(-widthX * 0.48f, heightY + 0.52f, 0f), new Vector3(0.55f, 1.05f, depthZ), ctx.Mats["whiteStucco"]);
        CreatePrimitive(bGo.transform, "Rooftop_Parapet_E", PrimitiveType.Cube, new Vector3(widthX * 0.48f, heightY + 0.52f, 0f), new Vector3(0.55f, 1.05f, depthZ), ctx.Mats["whiteStucco"]);

        // 3D cantilevered balcony overhang cornices on south sea-facing facade for crisp architectural depth!
        if (withBalconySlabs)
        {
            int floors = Mathf.FloorToInt(upperH / 3.35f);
            for (int f = 1; f <= floors; f++)
            {
                float fy = shopH + f * 3.35f;
                if (fy >= heightY - 0.5f) break;
                CreatePrimitive(bGo.transform, $"BalconyCornice_{f}", PrimitiveType.Cube,
                    new Vector3(0f, fy, -depthZ * 0.50f - 0.42f),
                    new Vector3(widthX + 0.4f, 0.30f, 0.95f), ctx.Mats["whiteStucco"]);
            }
        }

        // Colorful 3D cantilevered promenade shopfront awnings on the south face
        if (withShopAwnings)
        {
            Material[] awMats = { ctx.Mats["turquoise"], ctx.Mats["coral"], ctx.Mats["navyBlue"], ctx.Mats["sunYellow"] };
            int bays = Mathf.Max(2, Mathf.FloorToInt(widthX / 7.5f));
            float bayW = (widthX - 1.6f) / bays;
            for (int b = 0; b < bays; b++)
            {
                float ax = -widthX * 0.5f + 0.8f + (b + 0.5f) * bayW;
                CreatePrimitive(bGo.transform, $"ShopAwning_{b + 1}", PrimitiveType.Cube,
                    new Vector3(ax, 3.25f, -depthZ * 0.50f - 0.95f),
                    new Vector3(bayW - 0.6f, 0.14f, 2.0f),
                    awMats[(b + Mathf.RoundToInt(Mathf.Abs(groundCenter.x))) % awMats.Length],
                    new Vector3(16f, 0f, 0f));
            }
        }

        // Rooftop penthouse terrace box / shade pergola on taller hotels
        if (withRooftopPergola)
        {
            CreatePrimitive(bGo.transform, "Rooftop_Penthouse", PrimitiveType.Cube,
                new Vector3(-widthX * 0.14f, heightY + 1.55f, depthZ * 0.12f),
                new Vector3(widthX * 0.42f, 3.1f, depthZ * 0.38f), ctx.Mats["whiteStucco"]);
            CreatePrimitive(bGo.transform, "Rooftop_PergolaTop", PrimitiveType.Cube,
                new Vector3(widthX * 0.18f, heightY + 2.75f, -depthZ * 0.14f),
                new Vector3(widthX * 0.32f, 0.18f, depthZ * 0.28f), ctx.Mats["boardwalkWood"]);
        }
    }

    private static void BuildPromenadeBalustrade(
        BuildContext ctx, Transform parent, string prefix,
        float xMin, float xMax, int segments, Func<float, float> wallZFn, float promY, float[] gapCentersX)
    {
        float dx = (xMax - xMin) / segments;
        for (int i = 0; i < segments; i++)
        {
            float x0 = xMin + i * dx;
            float x1 = x0 + dx;
            float xm = (x0 + x1) * 0.5f;

            // Leave clean beach-access stair openings at boardwalk X positions!
            bool inGap = false;
            foreach (float gx in gapCentersX)
            {
                if (Mathf.Abs(xm - gx) < 4.5f) { inGap = true; break; }
            }

            float z0 = wallZFn(x0);
            float z1 = wallZFn(x1);
            Vector3 pA = new Vector3(x0, promY, z0);
            Vector3 pB = new Vector3(x1, promY, z1);

            if (inGap)
            {
                // Concrete beach access steps descending from promenade onto boardwalk
                CreatePrimitive(parent, $"{prefix}_Stairs_{i}", PrimitiveType.Cube,
                    new Vector3(xm, promY - 0.08f, (z0 + z1) * 0.5f - 0.8f),
                    new Vector3(5.2f, 0.22f, 2.2f), ctx.Mats["creamStone"]);
                continue;
            }

            CreateBoxSegment(parent, $"{prefix}_Wall_{i}", pA + Vector3.up * 0.40f, pB + Vector3.up * 0.40f, 0.44f, 0.80f, ctx.Mats["whiteStucco"]);
            CreateBoxSegment(parent, $"{prefix}_Coping_{i}", pA + Vector3.up * 0.84f, pB + Vector3.up * 0.84f, 0.56f, 0.10f, ctx.Mats["creamStone"]);

            // Architectural masonry pillar post at segment start
            CreatePrimitive(parent, $"{prefix}_Pillar_{i}", PrimitiveType.Cube,
                pA + Vector3.up * 0.52f, new Vector3(0.68f, 1.04f, 0.68f), ctx.Mats["whiteStucco"]);
        }
    }

    private static void BuildBeachBoardwalk(BuildContext ctx, Transform parent, string name, float x, float zStart, float zEnd, float yStart, float yEnd)
    {
        var bw = CreateChild(parent, name);
        Vector3 a = new Vector3(x, yStart, zStart);
        Vector3 b = new Vector3(x, yEnd, zEnd);
        CreateBoxSegment(bw.transform, "Timber_Deck", a, b, 2.4f, 0.12f, ctx.Mats["boardwalkWood"]);
        CreateBoxSegment(bw.transform, "Curb_L", a + new Vector3(-1.18f, 0.05f, 0f), b + new Vector3(-1.18f, 0.05f, 0f), 0.14f, 0.16f, ctx.Mats["darkWood"]);
        CreateBoxSegment(bw.transform, "Curb_R", a + new Vector3(1.18f, 0.05f, 0f), b + new Vector3(1.18f, 0.05f, 0f), 0.14f, 0.16f, ctx.Mats["darkWood"]);

        // Wooden slatted beach foot-shower platform & stainless shower post near promenade entry
        Vector3 shPos = Vector3.Lerp(a, b, 0.16f) + new Vector3(2.4f, 0f, 0f);
        CreatePrimitive(bw.transform, "Shower_Deck", PrimitiveType.Cube, shPos, new Vector3(2.2f, 0.12f, 2.2f), ctx.Mats["boardwalkWood"]);
        CreatePrimitive(bw.transform, "Shower_Post", PrimitiveType.Cylinder, shPos + Vector3.up * 1.3f, new Vector3(0.14f, 1.3f, 0.14f), ctx.Mats["metalPole"]);
        CreatePrimitive(bw.transform, "Shower_Head", PrimitiveType.Cube, shPos + new Vector3(-0.35f, 2.45f, 0f), new Vector3(0.65f, 0.12f, 0.16f), ctx.Mats["metalPole"]);
    }

    private static void BuildUmbrellaCluster(BuildContext ctx, Transform parent, string name, float centerX, float centerZ, float sandY, int cols, int rows, int colorSeed)
    {
        var cl = CreateChild(parent, name);
        Material[] canopyMats = { ctx.Mats["turquoise"], ctx.Mats["coral"], ctx.Mats["sunYellow"], ctx.Mats["navyBlue"] };

        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                float ux = centerX + (c - (cols - 1) * 0.5f) * 5.6f + (r % 2) * 1.2f;
                float uz = centerZ + (r - (rows - 1) * 0.5f) * 6.2f;
                Material primary = canopyMats[(c + r + colorSeed) % canopyMats.Length];
                BuildBeachUmbrellaAndLoungers(ctx, cl.transform, $"Set_{r}_{c}", new Vector3(ux, sandY, uz), primary, ((c + r) % 2 == 0) ? 4f : -5f);
            }
        }
    }

    private static void BuildBeachUmbrellaAndLoungers(BuildContext ctx, Transform parent, string name, Vector3 pos, Material canopyMat, float tiltDeg)
    {
        var set = CreateChild(parent, name);
        set.transform.position = pos;

        // Pole + 2-tone stylized octagonal/layered sun umbrella canopy
        CreatePrimitive(set.transform, "Pole", PrimitiveType.Cylinder, new Vector3(0f, 1.35f, 0f), new Vector3(0.08f, 1.35f, 0.08f), ctx.Mats["whiteStucco"], new Vector3(0f, 0f, tiltDeg));
        CreatePrimitive(set.transform, "Canopy_Main", PrimitiveType.Cylinder, new Vector3(0f, 2.52f, 0f), new Vector3(3.15f, 0.14f, 3.15f), canopyMat, new Vector3(0f, 0f, tiltDeg));
        CreatePrimitive(set.transform, "Canopy_Stripe", PrimitiveType.Cylinder, new Vector3(0f, 2.66f, 0f), new Vector3(2.20f, 0.14f, 2.20f), ctx.Mats["whiteStucco"], new Vector3(0f, 0f, tiltDeg));
        CreatePrimitive(set.transform, "Canopy_Peak", PrimitiveType.Sphere, new Vector3(0f, 2.78f, 0f), new Vector3(0.95f, 0.35f, 0.95f), canopyMat, new Vector3(0f, 0f, tiltDeg));

        // Paired sun loungers with reclined backrests & colorful beach towels
        for (int side = -1; side <= 1; side += 2)
        {
            float lx = side * 1.15f;
            CreatePrimitive(set.transform, $"Lounger_Bed_{(side > 0 ? "R" : "L")}", PrimitiveType.Cube, new Vector3(lx, 0.32f, -0.35f), new Vector3(0.76f, 0.12f, 2.05f), ctx.Mats["whiteStucco"]);
            CreatePrimitive(set.transform, $"Lounger_Back_{(side > 0 ? "R" : "L")}", PrimitiveType.Cube, new Vector3(lx, 0.60f, 0.45f), new Vector3(0.74f, 0.10f, 0.72f), ctx.Mats["whiteStucco"], new Vector3(34f, 0f, 0f));
            CreatePrimitive(set.transform, $"Beach_Towel_{(side > 0 ? "R" : "L")}", PrimitiveType.Cube, new Vector3(lx, 0.40f, -0.42f), new Vector3(0.68f, 0.04f, 1.50f), canopyMat);
        }
    }

    private static void BuildChiringuito(BuildContext ctx, Transform parent, string name, Vector3 pos, float yaw, bool fullBar)
    {
        var ch = CreateChild(parent, name);
        ch.transform.position = pos;
        ch.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        float w = fullBar ? 14.5f : 10.5f;
        float d = fullBar ? 8.5f : 6.5f;

        // Raised warm timber beach deck
        CreatePrimitive(ch.transform, "Wooden_Deck", PrimitiveType.Cube, new Vector3(0f, 0.16f, 0f), new Vector3(w, 0.32f, d), ctx.Mats["boardwalkWood"]);

        // Timber corner posts + hipped Mediterranean beach thatch/timber pavilion roof
        float px = w * 0.42f;
        float pz = d * 0.40f;
        foreach (float sx in new[] { -px, 0f, px })
        foreach (float sz in new[] { -pz, pz })
        {
            CreatePrimitive(ch.transform, $"Post_{sx}_{sz}", PrimitiveType.Cylinder, new Vector3(sx, 1.75f, sz), new Vector3(0.22f, 1.65f, 0.22f), ctx.Mats["darkWood"]);
        }

        CreatePrimitive(ch.transform, "Roof_LowerEave", PrimitiveType.Cube, new Vector3(0f, 3.45f, 0f), new Vector3(w + 1.2f, 0.36f, d + 1.2f), ctx.Mats["thatchRoof"]);
        CreatePrimitive(ch.transform, "Roof_UpperRidge", PrimitiveType.Cube, new Vector3(0f, 3.92f, 0f), new Vector3(w * 0.76f, 0.56f, d * 0.72f), ctx.Mats["thatchRoof"]);

        // Turquoise & white coastal bar counter + kiosk kitchen back-wall + stools
        CreatePrimitive(ch.transform, "Bar_BackWall", PrimitiveType.Cube, new Vector3(0f, 1.65f, d * 0.20f), new Vector3(w * 0.64f, 2.75f, 2.2f), ctx.Mats["whiteStucco"]);
        CreatePrimitive(ch.transform, "Bar_TurquoiseFascia", PrimitiveType.Cube, new Vector3(0f, 2.85f, -d * 0.16f), new Vector3(w * 0.72f, 0.46f, 0.22f), ctx.Mats["turquoise"]);
        CreatePrimitive(ch.transform, "Bar_Counter", PrimitiveType.Cube, new Vector3(0f, 0.82f, -d * 0.16f), new Vector3(w * 0.68f, 1.05f, 0.85f), ctx.Mats["turquoise"]);
        CreatePrimitive(ch.transform, "Bar_CounterTop", PrimitiveType.Cube, new Vector3(0f, 1.38f, -d * 0.16f), new Vector3(w * 0.70f, 0.12f, 1.05f), ctx.Mats["whiteStucco"]);

        int stools = fullBar ? 6 : 4;
        for (int s = 0; s < stools; s++)
        {
            float sx = Mathf.Lerp(-w * 0.28f, w * 0.28f, s / (float)(stools - 1));
            CreatePrimitive(ch.transform, $"Stool_Leg_{s}", PrimitiveType.Cylinder, new Vector3(sx, 0.56f, -d * 0.30f), new Vector3(0.08f, 0.42f, 0.08f), ctx.Mats["darkWood"]);
            CreatePrimitive(ch.transform, $"Stool_Seat_{s}", PrimitiveType.Cylinder, new Vector3(sx, 0.96f, -d * 0.30f), new Vector3(0.42f, 0.08f, 0.42f), (s % 2 == 0) ? ctx.Mats["coral"] : ctx.Mats["sunYellow"]);
        }

        // Colorful surfboards leaning against the side of the chiringuito!
        Material[] boardMats = { ctx.Mats["coral"], ctx.Mats["sunYellow"], ctx.Mats["turquoise"] };
        for (int b = 0; b < 3; b++)
        {
            CreatePrimitive(ch.transform, $"Surfboard_{b + 1}", PrimitiveType.Capsule,
                new Vector3(w * 0.46f, 1.25f, -1.0f + b * 0.9f),
                new Vector3(0.14f, 1.15f, 0.54f), boardMats[b], new Vector3(0f, 0f, 14f));
        }
    }

    private static void BuildPedalBoat(BuildContext ctx, Transform parent, string name, Vector3 pos, float yaw, Material bodyMat)
    {
        var pb = CreateChild(parent, name);
        pb.transform.position = pos;
        pb.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        CreatePrimitive(pb.transform, "Hull_L", PrimitiveType.Cube, new Vector3(-0.72f, 0.32f, 0f), new Vector3(0.58f, 0.56f, 3.4f), bodyMat);
        CreatePrimitive(pb.transform, "Hull_R", PrimitiveType.Cube, new Vector3(0.72f, 0.32f, 0f), new Vector3(0.58f, 0.56f, 3.4f), bodyMat);
        CreatePrimitive(pb.transform, "Deck", PrimitiveType.Cube, new Vector3(0f, 0.58f, -0.1f), new Vector3(1.95f, 0.18f, 2.7f), ctx.Mats["whiteStucco"]);
        CreatePrimitive(pb.transform, "Slide_Chute", PrimitiveType.Cube, new Vector3(0f, 1.18f, 0.25f), new Vector3(0.68f, 0.16f, 2.1f), ctx.Mats["sunYellow"], new Vector3(26f, 0f, 0f));
    }

    private static void BuildLifeguardTower(BuildContext ctx, Transform parent, string name, Vector3 pos, float yaw)
    {
        var lt = CreateChild(parent, name);
        lt.transform.position = pos;
        lt.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        // Elevated wooden stilt legs + cross-bracing
        foreach (float lx in new[] { -1.1f, 1.1f })
        foreach (float lz in new[] { -1.1f, 1.1f })
        {
            CreatePrimitive(lt.transform, $"Stilt_{lx}_{lz}", PrimitiveType.Cube,
                new Vector3(lx, 1.55f, lz), new Vector3(0.20f, 3.1f, 0.20f), ctx.Mats["whiteStucco"]);
        }

        // Deck + iconic Red/White Socorrista booth + angled sun roof + green flag!
        CreatePrimitive(lt.transform, "Platform", PrimitiveType.Cube, new Vector3(0f, 3.12f, 0f), new Vector3(2.9f, 0.20f, 2.9f), ctx.Mats["boardwalkWood"]);
        CreatePrimitive(lt.transform, "Cabin_LowerRed", PrimitiveType.Cube, new Vector3(0f, 3.72f, 0f), new Vector3(2.35f, 1.05f, 2.35f), ctx.Mats["lifeguardRed"]);
        CreatePrimitive(lt.transform, "Cabin_GlassBand", PrimitiveType.Cube, new Vector3(0f, 4.60f, 0f), new Vector3(2.15f, 0.78f, 2.15f), ctx.Mats["glass"]);
        CreatePrimitive(lt.transform, "Cabin_Roof", PrimitiveType.Cube, new Vector3(0f, 5.22f, 0f), new Vector3(3.15f, 0.24f, 3.15f), ctx.Mats["whiteStucco"], new Vector3(-6f, 0f, 0f));
        CreatePrimitive(lt.transform, "Ladder_Ramp", PrimitiveType.Cube, new Vector3(0f, 1.55f, 1.75f), new Vector3(0.75f, 3.25f, 0.16f), ctx.Mats["boardwalkWood"], new Vector3(-22f, 0f, 0f));

        // Green beach safety flag pole!
        CreatePrimitive(lt.transform, "Flag_Pole", PrimitiveType.Cylinder, new Vector3(1.55f, 4.4f, -1.25f), new Vector3(0.08f, 2.2f, 0.08f), ctx.Mats["metalPole"]);
        CreatePrimitive(lt.transform, "Flag_Green", PrimitiveType.Cube, new Vector3(2.15f, 6.15f, -1.25f), new Vector3(1.15f, 0.72f, 0.05f), ctx.Mats["safetyGreen"]);
    }

    private static void BuildBeachVolleyballCourt(BuildContext ctx, Transform parent, string name, Vector3 pos, float yaw)
    {
        var vc = CreateChild(parent, name);
        vc.transform.position = pos;
        vc.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        // Court boundary lines (16m x 8m)
        CreatePrimitive(vc.transform, "Line_N", PrimitiveType.Cube, new Vector3(0f, 0.03f, 4f), new Vector3(16f, 0.04f, 0.14f), ctx.Mats["navyBlue"]);
        CreatePrimitive(vc.transform, "Line_S", PrimitiveType.Cube, new Vector3(0f, 0.03f, -4f), new Vector3(16f, 0.04f, 0.14f), ctx.Mats["navyBlue"]);
        CreatePrimitive(vc.transform, "Line_W", PrimitiveType.Cube, new Vector3(-8f, 0.03f, 0f), new Vector3(0.14f, 0.04f, 8f), ctx.Mats["navyBlue"]);
        CreatePrimitive(vc.transform, "Line_E", PrimitiveType.Cube, new Vector3(8f, 0.03f, 0f), new Vector3(0.14f, 0.04f, 8f), ctx.Mats["navyBlue"]);

        // Net posts & horizontal net tapes
        CreatePrimitive(vc.transform, "NetPost_N", PrimitiveType.Cylinder, new Vector3(0f, 1.35f, 4.45f), new Vector3(0.14f, 1.35f, 0.14f), ctx.Mats["boardwalkWood"]);
        CreatePrimitive(vc.transform, "NetPost_S", PrimitiveType.Cylinder, new Vector3(0f, 1.35f, -4.45f), new Vector3(0.14f, 1.35f, 0.14f), ctx.Mats["boardwalkWood"]);
        CreatePrimitive(vc.transform, "Net_TopTape", PrimitiveType.Cube, new Vector3(0f, 2.42f, 0f), new Vector3(0.08f, 0.14f, 8.9f), ctx.Mats["sunYellow"]);
        CreatePrimitive(vc.transform, "Net_BotTape", PrimitiveType.Cube, new Vector3(0f, 1.48f, 0f), new Vector3(0.06f, 0.10f, 8.9f), ctx.Mats["whiteStucco"]);
        CreatePrimitive(vc.transform, "Net_MeshBand", PrimitiveType.Cube, new Vector3(0f, 1.95f, 0f), new Vector3(0.03f, 0.84f, 8.8f), ctx.Mats["seaFoamInner"]);
        CreatePrimitive(vc.transform, "Volleyball", PrimitiveType.Sphere, new Vector3(2.4f, 0.18f, 0.8f), new Vector3(0.36f, 0.36f, 0.36f), ctx.Mats["sunYellow"]);
    }

    private static void BuildPromenadeStreetlight(BuildContext ctx, Transform parent, string name, Vector3 pos, float yaw)
    {
        var sl = CreateChild(parent, name);
        sl.transform.position = pos;
        sl.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        CreatePrimitive(sl.transform, "Base", PrimitiveType.Cylinder, new Vector3(0f, 0.35f, 0f), new Vector3(0.40f, 0.35f, 0.40f), ctx.Mats["darkMetal"]);
        CreatePrimitive(sl.transform, "Pole", PrimitiveType.Cylinder, new Vector3(0f, 2.95f, 0f), new Vector3(0.14f, 2.75f, 0.14f), ctx.Mats["darkMetal"]);
        CreatePrimitive(sl.transform, "TwinArm", PrimitiveType.Cube, new Vector3(0f, 5.55f, 0f), new Vector3(1.85f, 0.10f, 0.12f), ctx.Mats["metalPole"]);
        CreatePrimitive(sl.transform, "Globe_L", PrimitiveType.Sphere, new Vector3(-0.88f, 5.75f, 0f), new Vector3(0.44f, 0.44f, 0.44f), ctx.Mats["lampGlow"]);
        CreatePrimitive(sl.transform, "Globe_R", PrimitiveType.Sphere, new Vector3(0.88f, 5.75f, 0f), new Vector3(0.44f, 0.44f, 0.44f), ctx.Mats["lampGlow"]);
    }

    private static void BuildPromenadeBench(BuildContext ctx, Transform parent, string name, Vector3 pos, float yaw)
    {
        var b = CreateChild(parent, name);
        b.transform.position = pos;
        b.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        CreatePrimitive(b.transform, "Seat", PrimitiveType.Cube, new Vector3(0f, 0.48f, 0f), new Vector3(2.4f, 0.10f, 0.62f), ctx.Mats["boardwalkWood"]);
        CreatePrimitive(b.transform, "Back", PrimitiveType.Cube, new Vector3(0f, 0.86f, 0.26f), new Vector3(2.4f, 0.44f, 0.08f), ctx.Mats["boardwalkWood"], new Vector3(-12f, 0f, 0f));
        CreatePrimitive(b.transform, "Leg_L", PrimitiveType.Cube, new Vector3(-0.92f, 0.24f, 0f), new Vector3(0.12f, 0.48f, 0.56f), ctx.Mats["darkMetal"]);
        CreatePrimitive(b.transform, "Leg_R", PrimitiveType.Cube, new Vector3(0.92f, 0.24f, 0f), new Vector3(0.12f, 0.48f, 0.56f), ctx.Mats["darkMetal"]);
    }

    private static void BuildMediterraneanFlowerbed(BuildContext ctx, Transform parent, string name, Vector3 pos, float yaw)
    {
        var fb = CreateChild(parent, name);
        fb.transform.position = pos;
        fb.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        CreatePrimitive(fb.transform, "Stone_Curb", PrimitiveType.Cube, new Vector3(0f, 0.24f, 0f), new Vector3(5.4f, 0.48f, 2.2f), ctx.Mats["whiteStucco"]);
        CreatePrimitive(fb.transform, "Soil", PrimitiveType.Cube, new Vector3(0f, 0.44f, 0f), new Vector3(4.9f, 0.12f, 1.7f), ctx.Mats["soil"]);

        for (int i = -1; i <= 1; i++)
        {
            Vector3 bp = fb.transform.TransformPoint(new Vector3(i * 1.55f, 0.48f, 0f));
            var bush = TrySpawnNatureFbx(ctx, ctx.BushFbxs[(i + 1) % ctx.BushFbxs.Length], fb.transform, $"Shrub_{i + 2}", bp, i * 55f, 1.05f, bp.y);
            if (bush == null)
            {
                CreatePrimitive(fb.transform, $"ShrubFallback_{i + 2}", PrimitiveType.Sphere, new Vector3(i * 1.55f, 0.88f, 0f), new Vector3(1.15f, 0.85f, 1.05f), ctx.Mats["palmLeafBright"]);
            }
        }
        Vector3 fp = fb.transform.TransformPoint(new Vector3(0.75f, 0.48f, -0.45f));
        TrySpawnNatureFbx(ctx, ctx.FlowerFbxs[ctx.Rng.Next(ctx.FlowerFbxs.Length)], fb.transform, "Flowers", fp, 30f, 0.65f, fp.y);
    }

    private static void SpawnPalm(BuildContext ctx, Transform parent, string name, Vector3 pos, float targetHeight, float yaw)
    {
        string fbx = ctx.PalmFbxs[Math.Abs(name.GetHashCode()) % ctx.PalmFbxs.Length];
        var go = TrySpawnNatureFbx(ctx, fbx, parent, name, pos, yaw, targetHeight, pos.y);
        if (go != null) return;

        // Clean procedural fallback if FBX missing
        var palm = CreateChild(parent, name);
        palm.transform.position = pos;
        palm.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        CreatePrimitive(palm.transform, "Trunk", PrimitiveType.Cylinder, new Vector3(0f, targetHeight * 0.45f, 0f), new Vector3(0.45f, targetHeight * 0.45f, 0.45f), ctx.Mats["palmTrunk"]);
        for (int f = 0; f < 7; f++)
        {
            var frond = CreateChild(palm.transform, $"Frond_{f}");
            frond.transform.localPosition = new Vector3(0f, targetHeight * 0.88f, 0f);
            frond.transform.localRotation = Quaternion.Euler(24f, f * (360f / 7f), 0f);
            CreatePrimitive(frond.transform, "Leaf", PrimitiveType.Cube, new Vector3(0f, 0f, 1.8f), new Vector3(0.85f, 0.14f, 3.4f), (f % 2 == 0) ? ctx.Mats["palmLeaf"] : ctx.Mats["palmLeafBright"]);
        }
    }

    private static GameObject TrySpawnNatureFbx(BuildContext ctx, string assetPath, Transform parent, string name, Vector3 pos, float yaw, float targetHeight, float groundY)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
        if (prefab == null) return null;

        var instance = PrefabUtility.InstantiatePrefab(prefab, parent) as GameObject;
        if (instance == null) instance = UnityEngine.Object.Instantiate(prefab, parent);
        instance.name = name;
        instance.transform.position = pos;
        instance.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        instance.transform.localScale = Vector3.one;

        var renderers = instance.GetComponentsInChildren<MeshRenderer>(true);
        if (renderers.Length == 0)
        {
            UnityEngine.Object.DestroyImmediate(instance);
            return null;
        }

        // Remap every Kenney FBX material to crisp URP Lit materials (ZERO pink Standard materials!)
        foreach (var r in renderers)
        {
            var src = r.sharedMaterials;
            var dst = new Material[src.Length];
            for (int m = 0; m < src.Length; m++)
            {
                string mName = (src[m] != null ? src[m].name : "").ToLowerInvariant();
                if (mName.Contains("bark") || mName.Contains("wood")) dst[m] = ctx.Mats["palmTrunk"];
                else if (mName.Contains("red")) dst[m] = ctx.Mats["flowerRed"];
                else if (mName.Contains("yellow")) dst[m] = ctx.Mats["flowerYellow"];
                else if (mName.Contains("grass")) dst[m] = ctx.Mats["palmLeafBright"];
                else dst[m] = ctx.Mats["palmLeaf"];
            }
            r.sharedMaterials = dst;
        }

        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
        if (b.size.y > 0.0001f)
        {
            float scale = targetHeight / b.size.y;
            instance.transform.localScale = Vector3.one * scale;
            Bounds b2 = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b2.Encapsulate(renderers[i].bounds);
            instance.transform.position += new Vector3(pos.x - b2.center.x, groundY - b2.min.y, pos.z - b2.center.z);
        }

        return instance;
    }

    // =========================================================================
    // PROCEDURAL MESH GENERATORS (BEACHES, RIBBONS, PROMENADES, TEXTURED BOXES)
    // =========================================================================

    private static Mesh CreateSculptedBeachMesh(
        BuildContext ctx, string meshName,
        float xMin, float xMax, int cols, int rows,
        Func<float, float> northZFn, Func<float, float> shoreZFn,
        float dryTopY, float landEdgeY, float shoreExtendMeters, float uvScaleMeters)
    {
        var verts = new Vector3[(cols + 1) * (rows + 1)];
        var uvs = new Vector2[verts.Length];
        var tris = new int[cols * rows * 6];

        for (int j = 0; j <= rows; j++)
        {
            float vT = j / (float)rows; // 0 = promenade seawall, 0.74 = OSM coastline edge, 1.0 = underwater sandbank
            for (int i = 0; i <= cols; i++)
            {
                float uT = i / (float)cols;
                float x = Mathf.Lerp(xMin, xMax, uT);
                float zNorth = northZFn(x);
                float zShore = shoreZFn(x);
                float zSeaEnd = zShore - shoreExtendMeters;

                float z;
                float y;
                if (vT <= 0.74f)
                {
                    float dT = vT / 0.74f;
                    z = Mathf.Lerp(zNorth, zShore + 0.5f, dT);
                    // Gentle natural beach undulation strictly above LandY (1.40f) so ZERO z-fighting with Port landmass!
                    float duneRipple = Mathf.Sin(x * 0.055f + dT * 4.5f) * 0.035f * Mathf.Sin(dT * Mathf.PI);
                    y = Mathf.Lerp(dryTopY, landEdgeY, dT) + duneRipple;
                }
                else
                {
                    float sT = (vT - 0.74f) / 0.26f;
                    z = Mathf.Lerp(zShore + 0.5f, zSeaEnd, sT);
                    // Smooth coastal foreshore slope dropping cleanly through WaterY=0.0 into turquoise sea!
                    float smoothS = sT * sT * (3f - 2f * sT);
                    y = Mathf.Lerp(landEdgeY, WaterY - 0.55f, smoothS);
                }

                int idx = j * (cols + 1) + i;
                verts[idx] = new Vector3(x, y, z);
                uvs[idx] = new Vector2((x - xMin) / uvScaleMeters, (zNorth - z) / uvScaleMeters);
            }
        }

        int t = 0;
        for (int j = 0; j < rows; j++)
        {
            for (int i = 0; i < cols; i++)
            {
                int a = j * (cols + 1) + i;
                int b = a + 1;
                int c = a + (cols + 1);
                int d = c + 1;

                // Upward-facing winding (z decreases as j increases -> a->b->c is +Y normal!)
                tris[t++] = a;
                tris[t++] = b;
                tris[t++] = c;
                tris[t++] = b;
                tris[t++] = d;
                tris[t++] = c;
            }
        }

        var mesh = new Mesh { name = meshName };
        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return PersistMeshAsset(ctx, meshName, mesh);
    }

    private static Mesh CreateShoreRibbonMesh(
        BuildContext ctx, string meshName,
        float xMin, float xMax, int cols,
        Func<float, float> shoreZFn,
        float offsetStart, float offsetEnd,
        float yStart, float yEnd, float wavyAmp, float uvMeters)
    {
        var verts = new Vector3[(cols + 1) * 2];
        var uvs = new Vector2[verts.Length];
        var tris = new int[cols * 6];

        for (int i = 0; i <= cols; i++)
        {
            float uT = i / (float)cols;
            float x = Mathf.Lerp(xMin, xMax, uT);
            float baseZ = shoreZFn(x);
            float wave = Mathf.Sin(x * 0.085f) * wavyAmp + Mathf.Cos(x * 0.19f) * (wavyAmp * 0.45f);

            float z0 = baseZ - offsetStart + wave;
            float z1 = baseZ - offsetEnd + wave * 1.15f;

            verts[i] = new Vector3(x, yStart, z0);
            verts[cols + 1 + i] = new Vector3(x, yEnd, z1);

            uvs[i] = new Vector2((x - xMin) / uvMeters, 0f);
            uvs[cols + 1 + i] = new Vector2((x - xMin) / uvMeters, 1f);
        }

        int t = 0;
        for (int i = 0; i < cols; i++)
        {
            int a = i;
            int b = i + 1;
            int c = cols + 1 + i;
            int d = c + 1;

            tris[t++] = a;
            tris[t++] = b;
            tris[t++] = c;
            tris[t++] = b;
            tris[t++] = d;
            tris[t++] = c;
        }

        var mesh = new Mesh { name = meshName };
        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return PersistMeshAsset(ctx, meshName, mesh);
    }

    private static Mesh CreateStripSurfaceMesh(
        BuildContext ctx, string meshName,
        float xMin, float xMax, int cols,
        Func<float, float> southZFn, Func<float, float> northZFn,
        float yHeight, float uvTileMeters)
    {
        var verts = new Vector3[(cols + 1) * 2];
        var uvs = new Vector2[verts.Length];
        var tris = new int[cols * 6];

        for (int i = 0; i <= cols; i++)
        {
            float uT = i / (float)cols;
            float x = Mathf.Lerp(xMin, xMax, uT);
            float zN = northZFn(x);
            float zS = southZFn(x);

            verts[i] = new Vector3(x, yHeight, zN);
            verts[cols + 1 + i] = new Vector3(x, yHeight, zS);

            uvs[i] = new Vector2((x - xMin) / uvTileMeters, (zN - zS) / uvTileMeters);
            uvs[cols + 1 + i] = new Vector2((x - xMin) / uvTileMeters, 0f);
        }

        int t = 0;
        for (int i = 0; i < cols; i++)
        {
            int a = i;
            int b = i + 1;
            int c = cols + 1 + i;
            int d = c + 1;

            tris[t++] = a;
            tris[t++] = b;
            tris[t++] = c;
            tris[t++] = b;
            tris[t++] = d;
            tris[t++] = c;
        }

        var mesh = new Mesh { name = meshName };
        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return PersistMeshAsset(ctx, meshName, mesh);
    }

    /// <summary>
    /// Creates a clean 2-submesh box (subMesh 0 = Top Roof, subMesh 1 = 4 Exterior Walls)
    /// with world-scale UVs so multi-story Mediterranean facade textures never stretch!
    /// Pivot sits at bottom center (y = 0..heightY).
    /// </summary>
    private static Mesh CreateTexturedBoxMesh(BuildContext ctx, string meshName, float w, float h, float d, float tileW, float tileH)
    {
        float hw = w * 0.5f;
        float hd = d * 0.5f;

        var verts = new List<Vector3>(20);
        var uvs = new List<Vector2>(20);
        var roofTris = new List<int>(6);
        var wallTris = new List<int>(24);

        // Top roof quad (subMesh 0)
        int r0 = verts.Count;
        verts.Add(new Vector3(-hw, h, -hd));
        verts.Add(new Vector3(-hw, h, hd));
        verts.Add(new Vector3(hw, h, hd));
        verts.Add(new Vector3(hw, h, -hd));
        uvs.Add(new Vector2(0f, 0f));
        uvs.Add(new Vector2(0f, d / tileW));
        uvs.Add(new Vector2(w / tileW, d / tileW));
        uvs.Add(new Vector2(w / tileW, 0f));
        roofTris.AddRange(new[] { r0, r0 + 1, r0 + 2, r0, r0 + 2, r0 + 3 });

        float uX = w / tileW;
        float uZ = d / tileW;
        float vY = h / tileH;

        // South (-Z) wall facing the beach & sea
        AddWallQuad(verts, uvs, wallTris,
            new Vector3(-hw, 0f, -hd), new Vector3(hw, 0f, -hd),
            new Vector3(hw, h, -hd), new Vector3(-hw, h, -hd), uX, vY);
        // North (+Z) wall
        AddWallQuad(verts, uvs, wallTris,
            new Vector3(hw, 0f, hd), new Vector3(-hw, 0f, hd),
            new Vector3(-hw, h, hd), new Vector3(hw, h, hd), uX, vY);
        // East (+X) wall
        AddWallQuad(verts, uvs, wallTris,
            new Vector3(hw, 0f, -hd), new Vector3(hw, 0f, hd),
            new Vector3(hw, h, hd), new Vector3(hw, h, -hd), uZ, vY);
        // West (-X) wall
        AddWallQuad(verts, uvs, wallTris,
            new Vector3(-hw, 0f, hd), new Vector3(-hw, 0f, -hd),
            new Vector3(-hw, h, -hd), new Vector3(-hw, h, hd), uZ, vY);

        var mesh = new Mesh { name = meshName };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.subMeshCount = 2;
        mesh.SetTriangles(roofTris, 0);
        mesh.SetTriangles(wallTris, 1);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return PersistMeshAsset(ctx, meshName, mesh);
    }

    private static void AddWallQuad(List<Vector3> verts, List<Vector2> uvs, List<int> tris, Vector3 bl, Vector3 br, Vector3 tr, Vector3 tl, float uMax, float vMax)
    {
        int i0 = verts.Count;
        verts.Add(bl);
        verts.Add(br);
        verts.Add(tr);
        verts.Add(tl);
        uvs.Add(new Vector2(0f, 0f));
        uvs.Add(new Vector2(uMax, 0f));
        uvs.Add(new Vector2(uMax, vMax));
        uvs.Add(new Vector2(0f, vMax));
        // Outward-facing counter-clockwise -> Unity clockwise front face
        tris.Add(i0 + 0);
        tris.Add(i0 + 3);
        tris.Add(i0 + 2);
        tris.Add(i0 + 0);
        tris.Add(i0 + 2);
        tris.Add(i0 + 1);
    }

    private static Mesh PersistMeshAsset(BuildContext ctx, string meshName, Mesh mesh)
    {
        ctx.MeshCounter++;
        string safe = meshName.Replace(" ", "_");
        string path = $"{MeshDir}/{safe}.asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null) AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    // =========================================================================
    // VERIFICATION CAMERA & EXPLICIT RENDERTEXTURE CAPTURE
    // =========================================================================

    private static Camera BuildVerificationCamera(Transform parent)
    {
        var go = CreateChild(parent, "Cam_Salou_Coastal_Vista");
        // Elevated offshore vantage framing Platja de Ponent + Passeig Miramar (left),
        // Port de Salou + Club Nautic + Hotel Planas (center), Platja de Llevant + Passeig Jaume I + Fuente Cibernetica + Hotels (right),
        // and PortAventura coasters on the distant NE horizon!
        go.transform.position = new Vector3(36f, 128f, -385f);
        go.transform.LookAt(new Vector3(48f, 4f, 18f));

        var cam = go.AddComponent<Camera>();
        cam.fieldOfView = 48f;
        cam.nearClipPlane = 0.5f;
        cam.farClipPlane = 1800f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.45f, 0.74f, 0.96f);
        cam.enabled = false;
        return cam;
    }

    private static void RenderCameraToPng(Camera cam, string filePath, int width, int height)
    {
        if (cam == null) return;
        string dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

        bool prevEnabled = cam.enabled;
        cam.enabled = true;

        var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
        var prevActive = RenderTexture.active;
        cam.targetTexture = rt;
        cam.Render();
        cam.Render();

        var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
        RenderTexture.active = rt;
        tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        tex.Apply();

        cam.targetTexture = null;
        RenderTexture.active = prevActive;
        UnityEngine.Object.DestroyImmediate(rt);

        File.WriteAllBytes(filePath, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
        cam.enabled = prevEnabled;
    }

    // =========================================================================
    // SMALL SCENE HELPERS
    // =========================================================================

    private static GameObject CreateChild(Transform parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go;
    }

    private static GameObject CreateMeshGO(string name, Transform parent, Mesh mesh, Material mat, bool addCollider)
    {
        var go = CreateChild(parent, name);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        if (addCollider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
        return go;
    }

    private static GameObject CreateMeshGO(string name, Transform parent, Mesh mesh, Material mat0, Material mat1, bool addCollider)
    {
        var go = CreateChild(parent, name);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = new[] { mat0, mat1 };
        if (addCollider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
        return go;
    }

    private static GameObject CreatePrimitive(Transform parent, string name, PrimitiveType type, Vector3 localPos, Vector3 scale, Material mat, Vector3? euler = null)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        if (euler.HasValue) go.transform.localRotation = Quaternion.Euler(euler.Value);
        go.transform.localScale = scale;
        var rend = go.GetComponent<Renderer>();
        if (rend != null && mat != null) rend.sharedMaterial = mat;
        return go;
    }

    private static void CreateBoxSegment(Transform parent, string name, Vector3 a, Vector3 b, float width, float height, Material mat)
    {
        float len = Vector3.Distance(a, b);
        if (len < 0.05f) return;
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.position = (a + b) * 0.5f;
        go.transform.rotation = Quaternion.LookRotation((b - a).normalized, Vector3.up);
        go.transform.localScale = new Vector3(width, height, len + width * 0.12f);
        go.GetComponent<Renderer>().sharedMaterial = mat;
    }

    private static bool IsNearPoint(float x, float z, float cx, float cz, float radius)
    {
        float dx = x - cx;
        float dz = z - cz;
        return (dx * dx + dz * dz) <= (radius * radius);
    }
}
