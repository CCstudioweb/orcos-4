using System;
using System.Collections.Generic;
using System.IO;
using Orcos4.Environment;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class SalouPortBuilder
{
    [Serializable] public class Pt2 { public float x; public float z; }
    [Serializable] public class BuildingData { public string id; public string name; public string kind; public float height; public Pt2 center; public List<Pt2> points; }
    [Serializable] public class PierData { public string id; public string name; public string kind; public List<Pt2> points; }
    [Serializable] public class RoadData { public string id; public string name; public string highway; public float width; public List<Pt2> points; }
    [Serializable] public class SalouMapData
    {
        public float originLat;
        public float originLon;
        public Pt2 hotelPlanasMarker;
        public List<Pt2> landPolygon;
        public List<Pt2> coastlineChain;
        public List<BuildingData> buildings;
        public List<PierData> piers;
        public List<RoadData> roads;
    }

    private const string MatDir = "Assets/Materials/SalouPort";
    private const string MeshDir = "Assets/Meshes/SalouPort";
    private const string TexDir = "Assets/Textures/SalouPort";
    private const string ImportsDir = "Assets/Imports/Environment";
    private const string ScenePath = "Assets/Scenes/PortDeSalou.unity";
    private const float LandY = 1.4f;

    [MenuItem("Orcos 4/Build Port de Salou 3D Scene")]
    public static void BuildScene()
    {
        Debug.Log("[SalouPortBuilder] Building upgraded stylized cartoon low-poly Port Esportiu de Salou...");
        EnsureDirs();
        AssetDatabase.Refresh();
        var mats = CreateMaterials();

        var ta = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Resources/SalouPortMapData.json");
        if (ta == null)
        {
            Debug.LogError("[SalouPortBuilder] Missing Assets/Resources/SalouPortMapData.json");
            return;
        }
        var data = JsonUtility.FromJson<SalouMapData>(ta.text);

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        SetupLighting();

        var rootEnv = new GameObject("00_Environment_Water_And_Land");
        var rootRoads = new GameObject("01_Harbor_Roads_And_Pontoons");
        var rootNautic = new GameObject("02_Club_Nautic_And_Terrace");
        var rootBuildings = new GameObject("03_Hotel_Planas_And_Salou_Skyline");
        var rootHarbor = new GameObject("04_JetSkiTours_And_Harbor_Fleet");
        var rootProps = new GameObject("05_Palms_Props_And_Vehicles");
        var rootWaypoints = new GameObject("06_Waypoints_And_Spawns");
        var rootCams = new GameObject("07_Cameras");

        BuildWaterAndBeaches(rootEnv.transform, mats);
        BuildLandmass(rootEnv.transform, data.landPolygon, mats);
        BuildRoads(rootRoads.transform, data.roads, mats);
        BuildPontoons(rootRoads.transform, data.piers, mats);
        BuildAllBuildings(rootNautic.transform, rootBuildings.transform, data.buildings, mats);
        BuildClubNauticDetails(rootNautic.transform, mats);
        BuildJetSkiToursAndBoats(rootHarbor.transform, data.piers, mats);
        BuildEastQuayAndEspigon(rootHarbor.transform, mats);
        BuildClosedPerimeterFences(rootProps.transform, mats);
        BuildPalmsAndProps(rootProps.transform, mats);
        BuildWaypointsSpawnsAndRift(rootWaypoints.transform, mats);
        BuildCameras(rootCams.transform);

        ApplyWorldScaleGroundUVs(new[]
        {
            rootEnv.transform,
            rootRoads.transform,
            rootNautic.transform,
            rootHarbor.transform,
            rootProps.transform
        });

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

        Debug.Log($"[SalouPortBuilder] Scene saved cleanly to {ScenePath}!");
        TryRenderPreviewScreenshots(rootCams.transform);
    }

    private static void EnsureDirs()
    {
        foreach (var d in new[] { "Assets/Scenes", "Assets/Materials", MatDir, "Assets/Meshes", MeshDir })
        {
            if (!AssetDatabase.IsValidFolder(d))
            {
                var parent = Path.GetDirectoryName(d).Replace("\\", "/");
                var leaf = Path.GetFileName(d);
                AssetDatabase.CreateFolder(parent, leaf);
            }
        }
    }

    private static Material MakeMat(string name, Color color, float smoothness = 0.22f, float metallic = 0f, Shader explicitShader = null)
    {
        string path = $"{MatDir}/{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        var shader = explicitShader ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        else
        {
            mat.shader = shader;
        }
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material MakeTexturedMat(string name, string texAssetPath, Color tint, float smoothness = 0.25f)
    {
        var mat = MakeMat(name, tint, smoothness, 0f);
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texAssetPath);
        if (tex != null)
        {
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            EditorUtility.SetDirty(mat);
        }
        return mat;
    }

    private static Dictionary<string, Material> CreateMaterials()
    {
        var waterShader = Shader.Find("Orcos4/SalouCartoonWater");
        var mats = new Dictionary<string, Material>
        {
            ["water"] = MakeMat("M_MediterraneanWater", new Color(0.06f, 0.50f, 0.64f), 0.78f, 0.05f, waterShader),
            ["land"] = MakeMat("M_HarborConcrete", new Color(0.78f, 0.74f, 0.67f), 0.12f),
            ["orthoGround"] = MakeMat("M_SalouPort_RealOrthoGround", Color.white, 0.16f),
            ["hotelPlanasRealFacade"] = MakeMat("M_HotelPlanas_RealFacade", Color.white, 0.26f),
            ["clubNauticGlassReal"] = MakeMat("M_ClubNautic_PanoramicGlass", Color.white, 0.65f),
            ["clubNauticLowerReal"] = MakeMat("M_ClubNautic_LowerPanel", Color.white, 0.24f),
            ["portCapitaniaFacade"] = MakeMat("M_PortCapitania_Facade", Color.white, 0.30f),
            ["gasolineraFacade"] = MakeMat("M_GasolineraNautica_Facade", Color.white, 0.30f),
            ["seawall"] = MakeMat("M_StoneSeawall", new Color(0.66f, 0.59f, 0.49f), 0.10f),
            ["sand"] = MakeMat("M_SalouSand", new Color(0.90f, 0.79f, 0.56f), 0.08f),
            ["asphalt"] = MakeMat("M_AsphaltRoad", new Color(0.50f, 0.50f, 0.49f), 0.24f),
            ["walkway"] = MakeMat("M_PierWalkway", new Color(0.84f, 0.79f, 0.69f), 0.22f),
            ["terraceTiles"] = MakeMat("M_TerraceTiles", new Color(0.88f, 0.85f, 0.79f), 0.28f),
            ["rope"] = MakeMat("M_MooringRope", new Color(0.76f, 0.63f, 0.40f), 0.08f),
            ["wood"] = MakeMat("M_PontoonWood", new Color(0.57f, 0.39f, 0.23f), 0.24f),
            ["pergolaWood"] = MakeMat("M_PergolaWood", new Color(0.46f, 0.30f, 0.17f), 0.16f),
            ["planterBrown"] = MakeMat("M_PlanterTerracotta", new Color(0.55f, 0.31f, 0.20f), 0.16f),
            ["soil"] = MakeMat("M_PlanterSoil", new Color(0.24f, 0.17f, 0.12f), 0.06f),
            ["white"] = MakeMat("M_StuccoWhite", new Color(0.94f, 0.93f, 0.90f), 0.18f),
            ["cream"] = MakeMat("M_HotelPlanasCream", new Color(0.92f, 0.82f, 0.64f), 0.18f),
            ["ochre"] = MakeMat("M_MedOchre", new Color(0.85f, 0.67f, 0.45f), 0.18f),
            ["cityStuccoWarm"] = MakeMat("M_CityStuccoWarm", new Color(0.94f, 0.88f, 0.77f), 0.18f),
            ["cityStuccoPeach"] = MakeMat("M_CityStuccoPeach", new Color(0.92f, 0.77f, 0.62f), 0.18f),
            ["terracotta"] = MakeMat("M_Terracotta", new Color(0.78f, 0.36f, 0.23f), 0.18f),
            ["nauticWall"] = MakeMat("M_NauticConcrete", new Color(0.93f, 0.92f, 0.89f), 0.22f),
            ["rogerPink"] = MakeMat("M_NauticaRogerPink", new Color(0.95f, 0.48f, 0.70f), 0.30f),
            ["hedgeDark"] = MakeMat("M_PrivacyHedgeDark", new Color(0.11f, 0.35f, 0.14f), 0.14f),
            ["poolWater"] = MakeEmissiveMat("M_PoolWaterTurquoise", new Color(0.10f, 0.78f, 0.88f), new Color(0.06f, 0.34f, 0.42f)),
            ["mahoganyWood"] = MakeMat("M_TerrassaMahogany", new Color(0.32f, 0.16f, 0.09f), 0.24f),
            ["signTerrassa"] = MakeTexturedMat("M_TerrassaSignPainted", $"{TexDir}/T_TerrassaSign.png", Color.white, 0.22f),
            ["glass"] = MakeMat("M_NauticGlass", new Color(0.11f, 0.34f, 0.45f), 0.90f, 0.30f),
            ["blueSign"] = MakeMat("M_PortSignBlue", new Color(0.08f, 0.38f, 0.74f), 0.28f),
            ["redSign"] = MakeMat("M_HotelPlanasRed", new Color(0.86f, 0.14f, 0.14f), 0.30f),
            ["yellow"] = MakeMat("M_YellowAccent", new Color(0.96f, 0.77f, 0.14f), 0.30f),
            ["paintYellow"] = MakeMat("M_ParkingYellow", new Color(0.95f, 0.78f, 0.18f), 0.14f),
            ["paintWhite"] = MakeMat("M_ParkingWhite", new Color(0.94f, 0.94f, 0.92f), 0.14f),
            ["beaconGreen"] = MakeMat("M_BeaconGreen", new Color(0.08f, 0.62f, 0.28f), 0.45f),
            ["metal"] = MakeMat("M_BrushedMetal", new Color(0.76f, 0.79f, 0.83f), 0.62f, 0.72f),
            ["darkMetal"] = MakeMat("M_DarkMetal", new Color(0.20f, 0.22f, 0.26f), 0.45f, 0.55f),
            ["lampGlow"] = MakeMat("M_LampGlow", new Color(1.0f, 0.97f, 0.86f), 0.85f),
            ["trunk"] = MakeMat("M_PalmTrunk", new Color(0.47f, 0.33f, 0.20f), 0.10f),
            ["leaf"] = MakeMat("M_PalmLeaf", new Color(0.20f, 0.54f, 0.19f), 0.22f),
            ["leafBright"] = MakeMat("M_PalmLeafBright", new Color(0.30f, 0.66f, 0.24f), 0.22f),
            ["boatRed"] = MakeMat("M_BoatRed", new Color(0.82f, 0.20f, 0.18f), 0.48f),
            ["boatBlue"] = MakeMat("M_BoatBlue", new Color(0.11f, 0.40f, 0.76f), 0.48f),
            ["boatNavy"] = MakeMat("M_BoatNavy", new Color(0.07f, 0.17f, 0.36f), 0.54f),
            ["boatTeal"] = MakeMat("M_BoatTeal", new Color(0.08f, 0.56f, 0.54f), 0.50f),
            ["boatBurgundy"] = MakeMat("M_BoatBurgundy", new Color(0.48f, 0.10f, 0.16f), 0.50f),
            ["boatGold"] = MakeMat("M_BoatChampagne", new Color(0.76f, 0.64f, 0.42f), 0.52f, 0.18f),
            ["boatPearl"] = MakeMat("M_BoatPearl", new Color(0.86f, 0.89f, 0.92f), 0.55f),
            ["canvasCream"] = MakeMat("M_CanvasShade", new Color(0.96f, 0.92f, 0.82f), 0.12f),
            ["terraceGlass"] = MakeMat("M_TerraceGlass", new Color(0.32f, 0.66f, 0.78f), 0.92f, 0.15f),
            ["platformBlue"] = MakeMat("M_FloatingPlatformBlue", new Color(0.14f, 0.48f, 0.82f), 0.32f),
            ["platformGrey"] = MakeMat("M_FloatingPlatformGrey", new Color(0.68f, 0.72f, 0.76f), 0.28f),
            ["platformCream"] = MakeMat("M_FloatingPlatformCream", new Color(0.91f, 0.89f, 0.84f), 0.26f),
            ["turfGreen"] = MakeMat("M_ArtificialTurfGreen", new Color(0.14f, 0.56f, 0.20f), 0.10f),
            ["boulderRock"] = MakeMat("M_CoastalBoulder", new Color(0.76f, 0.71f, 0.61f), 0.08f),
            ["vestOrange"] = MakeMat("M_LifeVestOrange", new Color(0.98f, 0.36f, 0.06f), 0.26f),
            ["jetLime"] = MakeMat("M_JetSkiLime", new Color(0.54f, 0.86f, 0.14f), 0.55f),
            ["jetOrange"] = MakeMat("M_JetSkiOrange", new Color(0.95f, 0.44f, 0.10f), 0.55f),
            ["jetCyan"] = MakeMat("M_JetSkiCyan", new Color(0.08f, 0.74f, 0.92f), 0.58f),
            ["vanWhite"] = MakeMat("M_VanWhite", new Color(0.93f, 0.94f, 0.96f), 0.52f),
            ["carBlue"] = MakeMat("M_CarBlue", new Color(0.16f, 0.29f, 0.56f), 0.52f),
            ["kenneyCars"] = MakeTexturedMat("M_KenneyCars", $"{ImportsDir}/Cars/Textures/colormap.png", Color.white, 0.45f),
            ["kenneyWatercraft"] = MakeTexturedMat("M_KenneyWatercraft", $"{ImportsDir}/Watercraft/Textures/colormap.png", Color.white, 0.42f),
            ["boatTexCruiser"] = MakeTexturedMat("M_Boat_CabinCruiser", $"{ImportsDir}/Boats/Textures/T_Boat_CabinCruiser.png", Color.white, 0.34f),
            ["boatTexTrawler"] = MakeTexturedMat("M_Boat_FishingTrawler", $"{ImportsDir}/Boats/Textures/T_Boat_FishingTrawler.png", Color.white, 0.28f),
            ["boatTexSailboat"] = MakeTexturedMat("M_Boat_ModernSailboat", $"{ImportsDir}/Boats/Textures/T_Boat_ModernSailboat.png", Color.white, 0.36f),
            ["signPort"] = MakeTexturedMat("M_PortSignPainted", $"{TexDir}/T_PortDeSalouSign.png", Color.white, 0.22f),
            ["signJetSki"] = MakeTexturedMat("M_JetSkiSignPainted", $"{TexDir}/T_JetSkiToursSign.png", Color.white, 0.22f),
            ["signDirections"] = MakeTexturedMat("M_DirectionalSignsPainted", $"{TexDir}/T_DirectionalSigns.png", Color.white, 0.22f),
            ["signNauticaRoger"] = MakeTexturedMat("M_NauticaRogerPainted", $"{TexDir}/T_NauticaRogerSign.png", Color.white, 0.22f),
            ["signRentABoat"] = MakeTexturedMat("M_RentABoatPainted", $"{TexDir}/T_RentABoatSign.png", Color.white, 0.22f),
            ["signRentABoatPoster"] = MakeTexturedMat("M_RentABoatPoster", $"{TexDir}/T_RentABoatPoster.png", Color.white, 0.22f),
            ["signCentralReservas"] = MakeTexturedMat("M_CentralReservasPainted", $"{TexDir}/T_CentralReservasSign.png", Color.white, 0.22f),
            ["signClubNauticEntrance"] = MakeTexturedMat("M_ClubNauticEntranceSign", $"{TexDir}/T_ClubNauticEntranceSign.png", Color.white, 0.22f),
            ["signDorimar"] = MakeTexturedMat("M_DorimarPainted", $"{TexDir}/T_DorimarSign.png", Color.white, 0.24f),
            ["flag0"] = MakeTexturedMat("M_Flag_ClubNautic", $"{TexDir}/T_Flag_ClubNautic.png", Color.white, 0.18f),
            ["flag1"] = MakeTexturedMat("M_Flag_BlueFlag", $"{TexDir}/T_Flag_BlueFlag.png", Color.white, 0.18f),
            ["flag2"] = MakeTexturedMat("M_Flag_Spain", $"{TexDir}/T_Flag_Spain.png", Color.white, 0.18f),
            ["flag3"] = MakeTexturedMat("M_Flag_Catalonia", $"{TexDir}/T_Flag_Catalonia.png", Color.white, 0.18f),
            ["flag4"] = MakeTexturedMat("M_Flag_SalouBlue", $"{TexDir}/T_Flag_SalouBlue.png", Color.white, 0.18f),
            ["spawnGlow"] = MakeEmissiveMat("M_SpawnGlowRedOrange", new Color(0.98f, 0.28f, 0.08f), new Color(1.0f, 0.34f, 0.08f) * 1.6f),
            ["riftCore"] = MakeEmissiveMat("M_RiftArcaneCyan", new Color(0.10f, 0.88f, 0.98f), new Color(0.14f, 0.92f, 1.0f) * 1.85f),
            ["riftFloorGlow"] = MakeEmissiveMat("M_RiftFloorVortex", new Color(0.06f, 0.68f, 0.92f), new Color(0.08f, 0.78f, 0.98f) * 1.35f),
            ["riftGold"] = MakeMat("M_RiftArcaneGold", new Color(0.92f, 0.72f, 0.20f), 0.72f, 0.65f),
        };
        return mats;
    }

    private static Material MakeEmissiveMat(string name, Color baseColor, Color emissionColor)
    {
        var mat = MakeMat(name, baseColor, 0.65f, 0.1f);
        if (mat.HasProperty("_EmissionColor"))
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emissionColor);
            EditorUtility.SetDirty(mat);
        }
        return mat;
    }

    private static void SetupLighting()
    {
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.48f, 0.69f, 0.90f);
        RenderSettings.ambientEquatorColor = new Color(0.66f, 0.62f, 0.54f);
        RenderSettings.ambientGroundColor = new Color(0.34f, 0.31f, 0.27f);
        RenderSettings.fog = true;
        RenderSettings.fogColor = new Color(0.72f, 0.86f, 0.97f);
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogStartDistance = 260f;
        RenderSettings.fogEndDistance = 780f;

        var sunGo = new GameObject("Directional Light (Mediterranean Sun)");
        var light = sunGo.AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = new Color(1.0f, 0.96f, 0.86f);
        light.intensity = 1.3f;
        light.shadows = LightShadows.Soft;
        sunGo.transform.rotation = Quaternion.Euler(46f, -26f, 0f);
    }

    private static void BuildWaterAndBeaches(Transform parent, Dictionary<string, Material> mats)
    {
        var water = GameObject.CreatePrimitive(PrimitiveType.Plane);
        water.name = "Mediterranean_Sea";
        water.transform.SetParent(parent);
        water.transform.position = new Vector3(0f, 0f, -140f);
        water.transform.localScale = new Vector3(150f, 1f, 115f);
        water.GetComponent<Renderer>().sharedMaterial = mats["water"];

        var westBeach = GameObject.CreatePrimitive(PrimitiveType.Cube);
        westBeach.name = "Platja_de_Ponent_Sand";
        westBeach.transform.SetParent(parent);
        westBeach.transform.position = new Vector3(-165f, LandY - 0.35f, -35f);
        westBeach.transform.rotation = Quaternion.Euler(0f, 18f, 0f);
        westBeach.transform.localScale = new Vector3(170f, 0.6f, 75f);
        westBeach.GetComponent<Renderer>().sharedMaterial = mats["sand"];

        var eastBeach = GameObject.CreatePrimitive(PrimitiveType.Cube);
        eastBeach.name = "Platja_de_Llevant_Sand";
        eastBeach.transform.SetParent(parent);
        eastBeach.transform.position = new Vector3(210f, LandY - 0.35f, -130f);
        eastBeach.transform.rotation = Quaternion.Euler(0f, -4f, 0f);
        eastBeach.transform.localScale = new Vector3(210f, 0.6f, 95f);
        eastBeach.GetComponent<Renderer>().sharedMaterial = mats["sand"];
    }

    private static void BuildLandmass(Transform parent, List<Pt2> poly, Dictionary<string, Material> mats)
    {
        if (poly == null || poly.Count < 3) return;
        var mesh = CreateExtrudedPolygonMesh("SalouPortLandmass", poly, -2.0f, LandY);
        var go = new GameObject("Port_De_Salou_Land_And_Quay");
        go.transform.SetParent(parent);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = new[] { mats["land"], mats["seawall"] };
        go.AddComponent<MeshCollider>().sharedMesh = mesh;

        // Exact 1:1 metric ICGC Catalunya 4K Real Orthophoto Ground Overlay (X in [-188, 168], Z in [-228, 128])
        // Sits +1.5cm above SalouPortLandmass and below raised road/walkway/terrace curbs -> zero z-fighting, zero edge streaking!
        var orthoMesh = CreateRealOrthoGroundOverlayMesh("SalouPort_RealOrthoGround", poly, LandY + 0.015f, -190f, 170f, -230f, 130f, 2f);
        if (orthoMesh != null)
        {
            var orthoGo = new GameObject("Port_De_Salou_RealOrtho_Ground");
            orthoGo.transform.SetParent(parent);
            orthoGo.AddComponent<MeshFilter>().sharedMesh = orthoMesh;
            orthoGo.AddComponent<MeshRenderer>().sharedMaterial = mats["orthoGround"];
        }

        // Stone quay coping apron along the curving north harbor promenade + east quay + southern espigon water edges!
        Vector3[] northQuayEdge =
        {
            new Vector3(-41.0f, LandY + 0.03f, -65.0f),
            new Vector3(-13.5f, LandY + 0.03f, -63.4f),
            new Vector3(6.5f, LandY + 0.03f, -65.0f),
            new Vector3(21.2f, LandY + 0.03f, -68.1f),
            new Vector3(31.3f, LandY + 0.03f, -71.0f)
        };
        for (int i = 0; i < northQuayEdge.Length - 1; i++)
        {
            CreateBoxSegment(parent, $"North_Quay_StoneCoping_{i}", northQuayEdge[i], northQuayEdge[i + 1], 2.2f, 0.09f, mats["walkway"]);
        }

        Vector3[] eastAndEspigonCoping =
        {
            new Vector3(32.1f, LandY + 0.04f, -72.0f),
            new Vector3(52.8f, LandY + 0.04f, -192.6f),
            new Vector3(46.2f, LandY + 0.04f, -204.6f),
            new Vector3(32.8f, LandY + 0.04f, -207.2f),
            new Vector3(16.3f, LandY + 0.04f, -209.1f),
            new Vector3(-2.4f, LandY + 0.04f, -210.1f),
            new Vector3(-24.5f, LandY + 0.04f, -209.8f),
            new Vector3(-55.8f, LandY + 0.04f, -206.2f),
            new Vector3(-73.3f, LandY + 0.04f, -202.5f),
            new Vector3(-87.8f, LandY + 0.04f, -198.1f),
        };
        for (int i = 0; i < eastAndEspigonCoping.Length - 1; i++)
        {
            CreateBoxSegment(parent, $"Harbor_Quay_StoneCoping_{i}", eastAndEspigonCoping[i], eastAndEspigonCoping[i + 1], 1.45f, 0.11f, mats["walkway"]);
        }
    }

    private static void BuildRoads(Transform parent, List<RoadData> roads, Dictionary<string, Material> mats)
    {
        if (roads == null) return;
        int idx = 0;
        foreach (var r in roads)
        {
            if (r.points == null || r.points.Count < 2) continue;
            bool isWalk = r.highway == "footway" || r.highway == "pedestrian" || r.highway == "path" || r.highway == "cycleway";

            var rParent = new GameObject($"Road_{idx++}_{(string.IsNullOrEmpty(r.name) ? r.highway : r.name)}");
            rParent.transform.SetParent(parent);

            for (int i = 0; i < r.points.Count - 1; i++)
            {
                var pA = r.points[i];
                var pB = r.points[i + 1];
                // Audit fix: Curved North Quay promenade is light-beige concrete pedestrian promenade (NO dark dashed highway!)
                bool isNorthQuayPromenade = (!isWalk && pA.x < 28f && pB.x < 28f && pA.z < -53f && pB.z < -53f);
                bool isEastAccessApron = (!isWalk && !isNorthQuayPromenade && pA.x >= 14f && pA.x <= 40f && pB.x >= 14f && pB.x <= 40f && pA.z >= -68f && pA.z <= 48f && pB.z >= -68f && pB.z <= 48f);

                bool useWalk = isWalk || isNorthQuayPromenade;
                var mat = useWalk ? mats["walkway"] : mats["asphalt"];
                // Strict non-coplanar elevation + micro-step per segment eliminates 100% of ground z-fighting!
                float y = LandY + (useWalk ? 0.024f : 0.040f) + ((idx % 5) * 0.0011f) + ((i % 4) * 0.0007f);
                float w = isNorthQuayPromenade ? 8.6f : (isEastAccessApron ? 14.5f : Mathf.Clamp(r.width, 2.8f, 7.5f));

                var a = new Vector3(pA.x, y, pA.z);
                var b = new Vector3(pB.x, y, pB.z);
                float len = Vector3.Distance(a, b);
                if (len < 0.2f || len > 500f) continue;

                var seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                seg.name = $"Seg_{i}";
                seg.transform.SetParent(rParent.transform);
                seg.transform.position = (a + b) * 0.5f;
                seg.transform.rotation = Quaternion.LookRotation((b - a).normalized, Vector3.up);
                seg.transform.localScale = new Vector3(w, 0.06f, len + w * 0.35f);
                seg.GetComponent<Renderer>().sharedMaterial = mat;
            }
        }
    }

    private static void BuildPontoons(Transform parent, List<PierData> piers, Dictionary<string, Material> mats)
    {
        if (piers == null) return;
        int idx = 0;
        foreach (var p in piers)
        {
            var pGo = new GameObject($"Pontoon_{idx++}_{p.id}");
            pGo.transform.SetParent(parent);
            for (int i = 0; i < p.points.Count - 1; i++)
            {
                var a = new Vector3(p.points[i].x, 0.55f, p.points[i].z);
                var b = new Vector3(p.points[i + 1].x, 0.55f, p.points[i + 1].z);
                float len = Vector3.Distance(a, b);
                if (len < 0.5f) continue;

                Vector3 dir = (b - a).normalized;
                Vector3 perp = new Vector3(-dir.z, 0f, dir.x);
                Quaternion rot = Quaternion.LookRotation(dir, Vector3.up);

                var deck = GameObject.CreatePrimitive(PrimitiveType.Cube);
                deck.name = $"Deck_{i}";
                deck.transform.SetParent(pGo.transform);
                deck.transform.position = (a + b) * 0.5f;
                deck.transform.rotation = rot;
                deck.transform.localScale = new Vector3(2.5f, 0.34f, len);
                deck.GetComponent<Renderer>().sharedMaterial = mats["wood"];

                // White aluminum rub-rails along both pontoon edges
                for (int side = -1; side <= 1; side += 2)
                {
                    var rail = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    rail.name = $"EdgeRail_{i}_{(side > 0 ? "R" : "L")}";
                    rail.transform.SetParent(pGo.transform);
                    rail.transform.position = (a + b) * 0.5f + perp * (side * 1.28f) + Vector3.up * 0.05f;
                    rail.transform.rotation = rot;
                    rail.transform.localScale = new Vector3(0.14f, 0.38f, len);
                    rail.GetComponent<Renderer>().sharedMaterial = mats["metal"];
                }

                // Short 5.5m finger jetties along Pantalan A (audited real marina detail!)
                if (p.id == "154246459" && len > 40f)
                {
                    for (int f = 1; f <= 6; f++)
                    {
                        Vector3 fp = Vector3.Lerp(a, b, f / 7f);
                        float fSide = (f % 2 == 0) ? 1f : -1f;
                        var finger = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        finger.name = $"FingerJetty_{f}";
                        finger.transform.SetParent(pGo.transform);
                        finger.transform.position = fp + perp * (fSide * 3.8f);
                        finger.transform.rotation = Quaternion.LookRotation(perp * fSide, Vector3.up);
                        finger.transform.localScale = new Vector3(0.95f, 0.24f, 5.5f);
                        finger.GetComponent<Renderer>().sharedMaterial = mats["wood"];
                    }
                }

                int posts = Mathf.Max(2, Mathf.FloorToInt(len / 10f));
                for (int k = 0; k <= posts; k++)
                {
                    var pos = Vector3.Lerp(a, b, k / (float)posts);
                    var post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    post.name = $"Piling_{i}_{k}";
                    post.transform.SetParent(pGo.transform);
                    post.transform.position = new Vector3(pos.x, 0.0f, pos.z);
                    post.transform.localScale = new Vector3(0.40f, 1.15f, 0.40f);
                    post.GetComponent<Renderer>().sharedMaterial = mats["seawall"];

                    if (k > 0 && k < posts && k % 2 == 0)
                    {
                        float pedYaw = rot.eulerAngles.y + 90f;
                        if (TrySpawnHarborProp($"{ImportsDir}/HarborProps/Prop_Salou_MarinaPedestal.fbx", pGo.transform, $"PowerPedestal_{i}_{k}",
                            new Vector3(pos.x, 0.72f, pos.z), pedYaw, 1.05f, 0.72f, mats) == null)
                        {
                            var ped = GameObject.CreatePrimitive(PrimitiveType.Cube);
                            ped.name = $"PowerPedestal_{i}_{k}";
                            ped.transform.SetParent(pGo.transform);
                            ped.transform.position = new Vector3(pos.x, 1.02f, pos.z);
                            ped.transform.rotation = rot;
                            ped.transform.localScale = new Vector3(0.32f, 0.72f, 0.28f);
                            ped.GetComponent<Renderer>().sharedMaterial = mats["white"];
                        }
                    }

                    // Stainless dock cleats + occasional coiled mooring rope along pontoon edges
                    if (k > 0 && k < posts)
                    {
                        float side = (k % 2 == 0) ? 1f : -1f;
                        Vector3 cleatPos = pos + perp * (side * 1.02f);
                        TrySpawnHarborProp($"{ImportsDir}/HarborProps/Prop_Salou_DockCleat.fbx", pGo.transform, $"Pontoon_Cleat_{i}_{k}",
                            new Vector3(cleatPos.x, 0.72f, cleatPos.z), rot.eulerAngles.y + 90f, 0.19f, 0.72f, mats, disableColliders: true);
                        if (k % 3 == 1)
                        {
                            Vector3 ropePos = pos - perp * (side * 0.78f);
                            TrySpawnHarborProp($"{ImportsDir}/HarborProps/Prop_Salou_CoiledRope.fbx", pGo.transform, $"Pontoon_Rope_{i}_{k}",
                                new Vector3(ropePos.x, 0.72f, ropePos.z), k * 47f, 0.18f, 0.72f, mats, disableColliders: true);
                        }
                    }
                }
            }
        }
    }

    private static void BuildAllBuildings(Transform nauticRoot, Transform bldgRoot, List<BuildingData> buildings, Dictionary<string, Material> mats)
    {
        if (buildings == null) return;
        // All outer Salou skyline buildings get warm Mediterranean window-textured stucco palettes (no flat blank boxes!)
        var palette = new[] { mats["cream"], mats["cityStuccoWarm"], mats["ochre"], mats["cityStuccoPeach"] };
        bool builtCircularNautic = false;

        for (int i = 0; i < buildings.Count; i++)
        {
            var b = buildings[i];
            if (b.points == null || b.points.Count < 3) continue;

            if (b.id == "350542512")
            {
                if (!builtCircularNautic)
                {
                    BuildCircularClubNautic(nauticRoot, mats);
                    builtCircularNautic = true;
                }
                continue;
            }
            if (b.kind == "club_nautic" || b.id == "120278520")
            {
                // Replace the old D-blob parcel extrusion with the real low terraced north commercial strip (z = +11..+45, H = 3.8m) so the 46.5m 360-degree circular drum & La Terrassa del Nautic sit cleanly!
                var northStrip = new GameObject("Club_Nautic_North_Solarium_Strip");
                northStrip.transform.SetParent(nauticRoot);
                CreatePart(northStrip.transform, "NorthPodium_Body", PrimitiveType.Cube, new Vector3(-6.5f, LandY + 1.9f, 27.5f), new Vector3(44.0f, 3.8f, 33.0f), mats["nauticWall"]);
                CreatePart(northStrip.transform, "NorthPodium_Trim", PrimitiveType.Cube, new Vector3(-6.5f, LandY + 3.92f, 27.5f), new Vector3(44.6f, 0.26f, 33.6f), mats["white"]);
                if (!builtCircularNautic)
                {
                    BuildCircularClubNautic(nauticRoot, mats);
                    builtCircularNautic = true;
                }
                continue;
            }
            if (b.kind == "hotel_planas" || b.id == "120344492")
            {
                BuildHotelPlanas(bldgRoot, b, mats);
                continue;
            }
            if (b.id == "120294715" || b.id == "350542510")
            {
                // Audited Restaurante Terramar on East Quay in crisp white Mediterranean stucco!
                var tMesh = CreateExtrudedPolygonMesh($"Bldg_Terramar_{b.id}", b.points, LandY, LandY + 3.8f);
                CreateMeshGO($"Restaurante_Terramar_{b.id}", bldgRoot, tMesh, mats["white"], mats["white"]);
                continue;
            }

            float h = Mathf.Clamp(b.height, 3.2f, 24f);
            var wallMat = palette[i % palette.Length];
            var roofMat = (i % 3 == 0) ? mats["terracotta"] : mats["nauticWall"];
            var mesh = CreateExtrudedPolygonMesh($"Bldg_{b.id}", b.points, LandY, LandY + h);
            string label = string.IsNullOrEmpty(b.name) ? $"Salou_Building_{b.id}" : b.name;
            CreateMeshGO(label, bldgRoot, mesh, roofMat, wallMat);
        }
    }

    private static List<Pt2> MakeCirclePoly(float cx, float cz, float radius, int segments)
    {
        var pts = new List<Pt2>(segments);
        for (int i = 0; i < segments; i++)
        {
            float ang = (i / (float)segments) * Mathf.PI * 2f;
            pts.Add(new Pt2 { x = cx + Mathf.Cos(ang) * radius, z = cz + Mathf.Sin(ang) * radius });
        }
        return pts;
    }

    private static void BuildCircularClubNautic(Transform parent, Dictionary<string, Material> mats)
    {
        // Audited exact real Club Nautic Salou 360-degree circular drum: center (-3.7, -11.0), Ø 46.5m (R = 23.25m), H = 10.0m!
        const float cx = -3.7f;
        const float cz = -11.0f;
        const float R = 23.25f;
        const int segs = 48;

        var nauticGo = new GameObject("Club_Nautic_Circular_Pavilion");
        nauticGo.transform.SetParent(parent);

        var basePts = MakeCirclePoly(cx, cz, R, segs);
        var lower = CreateExtrudedPolygonMesh("ClubNautic_Circular_Lower", basePts, LandY, LandY + 4.3f);
        CreateMeshGO("Club_Nautic_Circular_Lower", nauticGo.transform, lower, mats["nauticWall"], mats["clubNauticLowerReal"]);

        // Crisp white window sill cornice below panoramic glass band
        var sillPts = MakeCirclePoly(cx, cz, R + 0.35f, segs);
        var sillMesh = CreateExtrudedPolygonMesh("ClubNautic_WindowSill", sillPts, LandY + 4.2f, LandY + 4.58f);
        CreateMeshGO("Club_Nautic_Window_Sill", nauticGo.transform, sillMesh, mats["white"], mats["white"]);

        // Recessed 360-degree panoramic reflective glass band with HD interior-mapped yacht-club ribbon texture!
        var glassPts = MakeCirclePoly(cx, cz, R - 0.85f, segs);
        var glass = CreateExtrudedPolygonMesh("ClubNautic_Circular_Glass", glassPts, LandY + 4.55f, LandY + 7.70f);
        CreateMeshGO("Club_Nautic_Panoramic_Glass", nauticGo.transform, glass, mats["glass"], mats["clubNauticGlassReal"]);

        // 36 evenly spaced vertical white architectural window mullions + mid-transoms around the full 360-degree drum
        var mullionsRoot = new GameObject("Club_Nautic_Window_Mullions");
        mullionsRoot.transform.SetParent(nauticGo.transform);
        int mullionCount = 36;
        float mR = R - 0.55f;
        for (int i = 0; i < mullionCount; i++)
        {
            float a0 = (i / (float)mullionCount) * Mathf.PI * 2f;
            float a1 = ((i + 1) / (float)mullionCount) * Mathf.PI * 2f;
            Vector3 pA = new Vector3(cx + Mathf.Cos(a0) * mR, LandY + 6.12f, cz + Mathf.Sin(a0) * mR);
            Vector3 pB = new Vector3(cx + Mathf.Cos(a1) * mR, LandY + 6.98f, cz + Mathf.Sin(a1) * mR);
            Vector3 outward = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));

            var mullion = GameObject.CreatePrimitive(PrimitiveType.Cube);
            mullion.name = $"Mullion_{i}";
            mullion.transform.SetParent(mullionsRoot.transform);
            mullion.transform.position = pA;
            mullion.transform.rotation = Quaternion.LookRotation(outward, Vector3.up);
            mullion.transform.localScale = new Vector3(0.20f, 3.2f, 0.28f);
            mullion.GetComponent<Renderer>().sharedMaterial = mats["white"];

            CreateBoxSegment(mullionsRoot.transform, $"Transom_{i}",
                new Vector3(pA.x, LandY + 6.98f, pA.z), pB, 0.14f, 0.14f, mats["metal"]);
        }

        // Crisp overhanging white circular fascia roof & parapet coping (H = 10.0m)
        var rimPts = MakeCirclePoly(cx, cz, R + 0.90f, segs);
        var roof = CreateExtrudedPolygonMesh("ClubNautic_Circular_Roof", rimPts, LandY + 7.70f, LandY + 9.85f);
        CreateMeshGO("Club_Nautic_Circular_RoofRim", nauticGo.transform, roof, mats["white"], mats["white"]);

        var copingPts = MakeCirclePoly(cx, cz, R + 1.15f, segs);
        var copingMesh = CreateExtrudedPolygonMesh("ClubNautic_RoofCoping", copingPts, LandY + 9.75f, LandY + 10.05f);
        CreateMeshGO("Club_Nautic_Roof_Coping", nauticGo.transform, copingMesh, mats["nauticWall"], mats["white"]);

        // Audited central circular red-rimmed skylight (Ø 4.8m) on the circular roof!
        CreatePart(nauticGo.transform, "Central_Skylight_RedRim", PrimitiveType.Cylinder, new Vector3(cx, LandY + 10.22f, cz), new Vector3(5.2f, 0.22f, 5.2f), mats["redSign"]);
        CreatePart(nauticGo.transform, "Central_Skylight_Glass", PrimitiveType.Cylinder, new Vector3(cx, LandY + 10.36f, cz), new Vector3(4.5f, 0.18f, 4.5f), mats["glass"]);

        // Audited NW round stair turret (Ø 4.5m, H = 13.0m at (-7.01, +3.23))!
        CreatePart(nauticGo.transform, "NW_Stair_Turret", PrimitiveType.Cylinder, new Vector3(-7.01f, LandY + 6.5f, 3.23f), new Vector3(4.5f, 6.5f, 4.5f), mats["nauticWall"]);
        CreatePart(nauticGo.transform, "NW_Stair_Turret_Cap", PrimitiveType.Cylinder, new Vector3(-7.01f, LandY + 13.12f, 3.23f), new Vector3(4.8f, 0.20f, 4.8f), mats["white"]);

        // Refined East Lateral Main Entrance Canopy + wide glazed double doors + lateral steps + official Club Nautic Salou crest sign facing East Access Road!
        var entry = new GameObject("Club_Nautic_Entrance_Canopy");
        entry.transform.SetParent(nauticGo.transform);
        entry.transform.position = new Vector3(20.2f, LandY, -18.5f);
        entry.transform.rotation = Quaternion.Euler(0f, -14f, 0f);

        CreatePart(entry.transform, "Canopy_Slab", PrimitiveType.Cube, new Vector3(0.2f, 3.85f, 0f), new Vector3(5.0f, 0.42f, 6.4f), mats["white"]);
        CreatePart(entry.transform, "Canopy_BlueFascia", PrimitiveType.Cube, new Vector3(2.68f, 3.85f, 0f), new Vector3(0.14f, 0.46f, 6.46f), mats["blueSign"]);
        CreatePart(entry.transform, "Canopy_Pillar_L", PrimitiveType.Cylinder, new Vector3(2.1f, 1.9f, -2.6f), new Vector3(0.26f, 1.9f, 0.26f), mats["metal"]);
        CreatePart(entry.transform, "Canopy_Pillar_R", PrimitiveType.Cylinder, new Vector3(2.1f, 1.9f, 2.6f), new Vector3(0.26f, 1.9f, 0.26f), mats["metal"]);
        CreatePart(entry.transform, "Entry_DoorFrame", PrimitiveType.Cube, new Vector3(-1.35f, 1.80f, 0f), new Vector3(0.32f, 3.45f, 4.4f), mats["darkMetal"]);
        CreatePart(entry.transform, "Entry_GlassDoors", PrimitiveType.Cube, new Vector3(-1.30f, 1.72f, 0f), new Vector3(0.24f, 3.20f, 4.0f), mats["glass"]);
        CreatePart(entry.transform, "Entry_DoorMullion", PrimitiveType.Cube, new Vector3(-1.18f, 1.72f, 0f), new Vector3(0.10f, 3.20f, 0.12f), mats["metal"]);
        CreatePart(entry.transform, "Entry_Step_Lower", PrimitiveType.Cube, new Vector3(1.1f, 0.10f, 0f), new Vector3(3.4f, 0.20f, 5.8f), mats["walkway"]);
        CreatePart(entry.transform, "Entry_Step_Upper", PrimitiveType.Cube, new Vector3(-0.2f, 0.22f, 0f), new Vector3(2.0f, 0.20f, 5.2f), mats["white"]);

        // Official Club Nautic Salou entrance sign mounted cleanly on top of the East-facing canopy!
        CreatePart(entry.transform, "ClubNautic_SignBack", PrimitiveType.Cube, new Vector3(2.58f, 4.62f, 0f), new Vector3(0.16f, 1.18f, 4.45f), mats["blueSign"]);
        var cnsSign = GameObject.CreatePrimitive(PrimitiveType.Quad);
        cnsSign.name = "ClubNautic_Entrance_SignFace";
        cnsSign.transform.SetParent(entry.transform, false);
        cnsSign.transform.localPosition = new Vector3(2.69f, 4.62f, 0f);
        cnsSign.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
        cnsSign.transform.localScale = new Vector3(4.30f, 1.08f, 1f);
        cnsSign.GetComponent<Renderer>().sharedMaterial = mats["signClubNauticEntrance"];
    }

    private static void BuildHotelPlanas(Transform parent, BuildingData b, Dictionary<string, Material> mats)
    {
        var hpRoot = new GameObject("Hotel_Planas");
        hpRoot.transform.SetParent(parent);

        float h = Mathf.Max(19.5f, b.height);
        var bodyMesh = CreateExtrudedPolygonMesh("HotelPlanas_Body", b.points, LandY, LandY + h);
        CreateMeshGO("Hotel_Planas_MainBody", hpRoot.transform, bodyMesh, mats["nauticWall"], mats["cream"]);

        // Rooftop parapet trim
        var roofPts = ScalePolygonAboutCenter(b.points, b.center, 1.025f);
        var parapet = CreateExtrudedPolygonMesh("HotelPlanas_Parapet", roofPts, LandY + h - 0.2f, LandY + h + 0.95f);
        CreateMeshGO("Hotel_Planas_Parapet", hpRoot.transform, parapet, mats["white"], mats["white"]);

        // REAL PERSPECTIVE-RECTIFIED PHOTO FACADE along exact South facade edge pt[5]=(-1.48, 88.90) -> pt[6]=(40.65, 95.73)!
        // Matches exact real Hotel Planas proportions (42.68m wide x 19.5m tall), flush +0.18m outward along SSE normal (+0.160, -0.987)
        Vector2 pLeft = new Vector2(-1.48f, 88.90f);
        Vector2 pRight = new Vector2(40.65f, 95.73f);
        Vector2 edge = pRight - pLeft;
        float facadeWidth = edge.magnitude;
        Vector2 mid = 0.5f * (pLeft + pRight);
        Vector2 outNormal = new Vector2(edge.y, -edge.x).normalized; // SSE outward toward Club Nautic & Harbor
        float facadeYaw = -Mathf.Atan2(edge.y, edge.x) * Mathf.Rad2Deg; // -9.21 deg -> Quad +X goes pLeft->pRight, -Z faces outward!

        var realFacade = GameObject.CreatePrimitive(PrimitiveType.Quad);
        realFacade.name = "Hotel_Planas_RealPhoto_Facade";
        realFacade.transform.SetParent(hpRoot.transform);
        realFacade.transform.position = new Vector3(mid.x + outNormal.x * 0.18f, LandY + h * 0.5f, mid.y + outNormal.y * 0.18f);
        realFacade.transform.rotation = Quaternion.Euler(0f, facadeYaw, 0f);
        realFacade.transform.localScale = new Vector3(facadeWidth, h, 1f);
        UnityEngine.Object.DestroyImmediate(realFacade.GetComponent<Collider>());
        realFacade.GetComponent<Renderer>().sharedMaterial = mats["hotelPlanasRealFacade"];

        // Subtle architectural side/roof trim cornice above real photo facade (zero overlap with real balconies!)
        var cornice = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cornice.name = "Hotel_Planas_SouthCornice";
        cornice.transform.SetParent(hpRoot.transform);
        cornice.transform.position = new Vector3(mid.x + outNormal.x * 0.42f, LandY + h + 0.15f, mid.y + outNormal.y * 0.42f);
        cornice.transform.rotation = Quaternion.Euler(0f, facadeYaw, 0f);
        cornice.transform.localScale = new Vector3(facadeWidth + 0.9f, 0.52f, 0.85f);
        cornice.GetComponent<Renderer>().sharedMaterial = mats["white"];

        // Real Hotel Planas rectangular turquoise courtyard pool & sunlit terrace directly in front of the South wing (audited from ICGC ortho & drone photos!)
        var hpPool = new GameObject("Hotel_Planas_Courtyard_Pool");
        hpPool.transform.SetParent(hpRoot.transform);
        hpPool.transform.position = new Vector3(13.0f, LandY, 83.2f);
        hpPool.transform.rotation = Quaternion.Euler(0f, facadeYaw, 0f);
        CreatePart(hpPool.transform, "Pool_SunDeck", PrimitiveType.Cube, new Vector3(0f, 0.12f, 0f), new Vector3(22.0f, 0.24f, 10.6f), mats["walkway"]);
        CreatePart(hpPool.transform, "Pool_CopingRim", PrimitiveType.Cube, new Vector3(0f, 0.24f, 0.2f), new Vector3(13.6f, 0.22f, 6.8f), mats["white"]);
        CreatePart(hpPool.transform, "Pool_Water", PrimitiveType.Cube, new Vector3(0f, 0.30f, 0.2f), new Vector3(12.2f, 0.14f, 5.4f), mats["poolWater"]);

        // Crisp rooftop "HOTEL PLANAS" 3D signage on white support frame facing South-Southwest (-Z)
        var signHolder = new GameObject("Hotel_Planas_Rooftop_Sign");
        signHolder.transform.SetParent(hpRoot.transform);
        signHolder.transform.position = new Vector3(mid.x + 1.5f, LandY + h + 3.0f, mid.y + 1.0f);
        signHolder.transform.rotation = Quaternion.Euler(0f, facadeYaw, 0f);

        CreatePart(signHolder.transform, "Sign_Strut_L", PrimitiveType.Cube, new Vector3(-9.0f, -1.6f, 0.25f), new Vector3(0.28f, 3.2f, 0.28f), mats["metal"]);
        CreatePart(signHolder.transform, "Sign_Strut_C", PrimitiveType.Cube, new Vector3(0.0f, -1.6f, 0.25f), new Vector3(0.28f, 3.2f, 0.28f), mats["metal"]);
        CreatePart(signHolder.transform, "Sign_Strut_R", PrimitiveType.Cube, new Vector3(9.0f, -1.6f, 0.25f), new Vector3(0.28f, 3.2f, 0.28f), mats["metal"]);
        CreatePart(signHolder.transform, "Sign_BackBar", PrimitiveType.Cube, new Vector3(0f, -1.35f, 0.28f), new Vector3(23.5f, 0.36f, 0.24f), mats["white"]);

        var tm = signHolder.AddComponent<TextMesh>();
        tm.text = "HOTEL PLANAS";
        tm.fontSize = 72;
        tm.characterSize = 0.44f;
        tm.anchor = TextAnchor.MiddleCenter;
        tm.fontStyle = FontStyle.Bold;
        tm.color = new Color(0.88f, 0.11f, 0.11f);
    }

    private static void BuildClubNauticDetails(Transform parent, Dictionary<string, Material> mats)
    {
        // 1. EXACT AUDITED LA TERRASSA DEL NAUTIC: x = [-18.5, +19.5] (38m), z = [-53.5, -34.0] (19.5m), light grey-beige stone tiles!
        var terrace = new GameObject("Terraza_Del_Nautic");
        terrace.transform.SetParent(parent);

        var curb = GameObject.CreatePrimitive(PrimitiveType.Cube);
        curb.name = "Terrace_Stone_Curb";
        curb.transform.SetParent(terrace.transform);
        curb.transform.position = new Vector3(0.5f, LandY + 0.14f, -43.75f);
        curb.transform.localScale = new Vector3(39.0f, 0.28f, 20.2f);
        curb.GetComponent<Renderer>().sharedMaterial = mats["white"];

        var deck = GameObject.CreatePrimitive(PrimitiveType.Cube);
        deck.name = "Terrace_StoneTile_Floor";
        deck.transform.SetParent(terrace.transform);
        deck.transform.position = new Vector3(0.5f, LandY + 0.25f, -43.75f);
        deck.transform.localScale = new Vector3(38.0f, 0.18f, 19.4f);
        deck.GetComponent<Renderer>().sharedMaterial = mats["terraceTiles"];

        // REAL-LIFE AUDIT FIX: South border facing the boats is a CONTINUOUS OPAQUE hedge + privacy fence (NO fake central south staircase!).
        // REAL ENTRANCE of La Terrassa del Nautic is on the EAST LATERAL FLANK (x = +19.4, z = [-42.6, -35.6]) facing the East Access Road!
        Vector3[] terraceOpaqueSouthWest =
        {
            new Vector3(-18.6f, LandY + 0.32f, -34.2f),
            new Vector3(-18.6f, LandY + 0.32f, -53.4f),
            new Vector3(19.4f, LandY + 0.32f, -53.4f),
            new Vector3(19.4f, LandY + 0.32f, -42.6f)
        };
        CreateHedgeAndVerticalBarFence(terrace.transform, "Terrace_Hedge_And_SteelFence_SouthWest", terraceOpaqueSouthWest, 1.75f, mats);

        // Short opaque privacy return north of the East Lateral Entrance
        Vector3[] terraceEastNorth =
        {
            new Vector3(19.4f, LandY + 0.32f, -35.4f),
            new Vector3(19.4f, LandY + 0.32f, -33.6f)
        };
        CreateHedgeAndVerticalBarFence(terrace.transform, "Terrace_Hedge_And_SteelFence_EastNorth", terraceEastNorth, 1.75f, mats);

        // Wide architectural stone steps at the REAL EAST LATERAL ENTRANCE descending East (+X) onto the East Access Road!
        var lateralSteps = new GameObject("Terrace_East_Lateral_Steps");
        lateralSteps.transform.SetParent(terrace.transform);
        lateralSteps.transform.position = new Vector3(20.1f, LandY, -38.8f);
        CreatePart(lateralSteps.transform, "LateralStep_Lower", PrimitiveType.Cube, new Vector3(0.65f, 0.08f, 0f), new Vector3(1.25f, 0.16f, 6.2f), mats["walkway"]);
        CreatePart(lateralSteps.transform, "LateralStep_Upper", PrimitiveType.Cube, new Vector3(0.08f, 0.18f, 0f), new Vector3(0.75f, 0.16f, 6.2f), mats["white"]);

        // EXACT AUDITED FIGURE-8 ROUND TURQUOISE SWIMMING POOL (OSM way 350542495):
        // Main circle at (+10.5, -43.5), Ø 12.6m (R = 6.3m) + tangent SE toddler lobe at (+14.0, -49.5), Ø 5.8m (R = 2.9m)!
        CreateRoundSwimmingPool(terrace.transform, "Terrassa_Round_Swimming_Pool", new Vector3(10.5f, LandY + 0.34f, -43.5f), 6.3f, mats);
        CreateToddlerPoolLobe(terrace.transform, "Terrassa_Toddler_Pool_Lobe", new Vector3(14.0f, LandY + 0.34f, -49.5f), 2.9f, mats);

        // EXACT AUDITED RECTANGULAR KIDS' POOL at (-5.2, -48.7), size 5.8m (E-W) x 2.6m (N-S)!
        CreateRectKidsPool(terrace.transform, "Terrassa_Kids_Pool", new Vector3(-5.2f, LandY + 0.34f, -48.7f), 0f, 5.8f, 2.6f, mats);

        // Audited dark wood shade pergola ONLY on the west flank: x = [-19.0, -13.5], z = [-50.5, -37.0]
        CreateWoodenPergola(terrace.transform, "Terrace_West_Shade_Pergola", new Vector3(-16.25f, LandY + 0.34f, -43.75f), 90f, 13.5f, 5.5f, 3.05f, mats);

        // Open-air dining zone in x = [-13.5, +4.0], z = [-50.0, -35.0]: square white-top café tables + silver chairs + 3 large square cream parasols!
        Vector3[] tablePositions =
        {
            new Vector3(-16.2f, LandY + 0.34f, -47.5f),
            new Vector3(-16.2f, LandY + 0.34f, -40.5f),
            new Vector3(-11.2f, LandY + 0.34f, -46.8f),
            new Vector3(-10.8f, LandY + 0.34f, -38.8f),
            new Vector3(-5.6f, LandY + 0.34f, -36.8f),
            new Vector3(-8.8f, LandY + 0.34f, -43.5f),
            new Vector3(-3.2f, LandY + 0.34f, -37.2f),
        };
        for (int i = 0; i < tablePositions.Length; i++)
        {
            bool hasParasol = (i == 2 || i == 3 || i == 6);
            CreateCafeSet(terrace.transform, $"Terrace_CafeTable_{i + 1}", tablePositions[i], hasParasol, mats);
        }

        // Mediterranean leafy shade trees growing cleanly on La Terrassa del Nautic (strictly clear of Club Nautic circular roof!)
        CreateTerrassaShadeTree(terrace.transform, "Terrassa_ShadeTree_1", new Vector3(-12.2f, LandY + 0.34f, -50.2f), 4.8f, mats);
        CreateTerrassaShadeTree(terrace.transform, "Terrassa_ShadeTree_2", new Vector3(-10.5f, LandY + 0.34f, -40.2f), 4.9f, mats);
        CreateTerrassaShadeTree(terrace.transform, "Terrassa_ShadeTree_3", new Vector3(-4.8f, LandY + 0.34f, -39.5f), 4.5f, mats);

        // REAL EAST LATERAL ENTRANCE: Dark mahogany horizontal wood-slat portal wall right beside the East Lateral steps facing PURE EAST (+X) toward the East Access Road!
        var restEntry = new GameObject("La_Terrassa_Restaurant_Entrance");
        restEntry.transform.SetParent(terrace.transform);
        restEntry.transform.position = new Vector3(21.2f, LandY + 0.34f, -34.2f);
        restEntry.transform.rotation = Quaternion.Euler(0f, -90f, 0f);
        CreatePart(restEntry.transform, "WoodSlat_Wall", PrimitiveType.Cube, new Vector3(0f, 1.55f, 0f), new Vector3(4.8f, 3.05f, 0.32f), mats["mahoganyWood"]);
        CreatePart(restEntry.transform, "WoodSlat_TrimTop", PrimitiveType.Cube, new Vector3(0f, 3.14f, 0f), new Vector3(4.96f, 0.14f, 0.38f), mats["white"]);
        var terrSignFace = GameObject.CreatePrimitive(PrimitiveType.Quad);
        terrSignFace.name = "Terrassa_SignFace";
        terrSignFace.transform.SetParent(restEntry.transform, false);
        terrSignFace.transform.localPosition = new Vector3(0f, 1.68f, -0.18f);
        terrSignFace.transform.localScale = new Vector3(4.4f, 2.2f, 1f);
        terrSignFace.GetComponent<Renderer>().sharedMaterial = mats["signTerrassa"];

        // Potted terrace planters framing the East Lateral Entrance & pool deck
        Vector3[] terracePlanters =
        {
            new Vector3(20.6f, LandY + 0.34f, -42.4f),
            new Vector3(20.6f, LandY + 0.34f, -35.8f),
            new Vector3(1.5f, LandY + 0.34f, -52.2f),
        };
        for (int p = 0; p < terracePlanters.Length; p++)
        {
            CreateTerracePlanter(terrace.transform, $"Terrace_Planter_{p + 1}", terracePlanters[p], 0f, mats);
        }

        // 2. EXACT AUDITED PORT DE SALOU CORNER AT SE POOL CORNER:
        // Stone wall (+22.0, -50.0), Blue sign & Bicycle (+19.5, -51.2), 5 Waving Flags (+21.8,-48.2)->(+25.8,-40.2), Brown Planters (+13.0,-56.5) & (+18.5,-55.0)!
        var corner = new GameObject("Port_De_Salou_Corner_And_Flags");
        corner.transform.SetParent(parent);

        var wallRoot = new GameObject("Stone_Divider_Wall");
        wallRoot.transform.SetParent(corner.transform);
        wallRoot.transform.position = new Vector3(22.0f, LandY, -50.0f);
        wallRoot.transform.rotation = Quaternion.Euler(0f, -24f, 0f);

        CreatePart(wallRoot.transform, "Wall_Body", PrimitiveType.Cube, new Vector3(0f, 1.40f, 0f), new Vector3(10.5f, 2.8f, 0.65f), mats["seawall"]);
        CreatePart(wallRoot.transform, "Wall_Coping", PrimitiveType.Cube, new Vector3(0f, 2.88f, 0f), new Vector3(10.8f, 0.20f, 0.80f), mats["white"]);
        CreatePart(wallRoot.transform, "Wall_Pillar_L", PrimitiveType.Cube, new Vector3(-5.25f, 1.48f, 0f), new Vector3(0.72f, 2.96f, 0.82f), mats["seawall"]);
        CreatePart(wallRoot.transform, "Wall_Pillar_R", PrimitiveType.Cube, new Vector3(5.25f, 1.48f, 0f), new Vector3(0.72f, 2.96f, 0.82f), mats["seawall"]);

        // Opaque architectural privacy wall behind the 5 flags with wide open East Lateral reception gateway at z ≈ -38.8!
        var screenFence = new GameObject("Club_Nautic_Gated_Perimeter_Wall");
        screenFence.transform.SetParent(corner.transform);
        screenFence.transform.position = new Vector3(23.5f, LandY, -44.8f);
        screenFence.transform.rotation = Quaternion.Euler(0f, 20f, 0f);
        // Solid opaque concrete wall + dense white privacy slats from Stone Wall up to the South pier of the East Lateral Entrance!
        CreatePart(screenFence.transform, "Screen_LowWall", PrimitiveType.Cube, new Vector3(0f, 0.65f, -1.6f), new Vector3(0.42f, 1.30f, 6.2f), mats["nauticWall"]);
        CreatePart(screenFence.transform, "Screen_PrivacyPanel", PrimitiveType.Cube, new Vector3(0f, 1.78f, -1.6f), new Vector3(0.24f, 1.05f, 6.1f), mats["white"]);
        CreatePart(screenFence.transform, "Screen_HedgeBacking", PrimitiveType.Cube, new Vector3(-0.42f, 0.95f, -1.6f), new Vector3(0.48f, 1.90f, 6.0f), mats["hedgeDark"]);
        CreatePart(screenFence.transform, "Screen_TopRail", PrimitiveType.Cube, new Vector3(0f, 2.38f, -1.6f), new Vector3(0.30f, 0.16f, 6.3f), mats["white"]);
        CreatePart(screenFence.transform, "LateralGate_Pillar_S", PrimitiveType.Cube, new Vector3(0f, 1.35f, 1.65f), new Vector3(0.48f, 2.70f, 0.48f), mats["seawall"]);
        CreatePart(screenFence.transform, "LateralGate_Pillar_S_Cap", PrimitiveType.Cube, new Vector3(0f, 2.76f, 1.65f), new Vector3(0.58f, 0.14f, 0.58f), mats["white"]);

        // UPRIGHT BLUE "PORT DE SALOU" SIGN standing cleanly IN FRONT of the Stone Divider Wall!
        var signBoard = new GameObject("Port_De_Salou_Sign");
        signBoard.transform.SetParent(corner.transform);
        signBoard.transform.position = new Vector3(19.9f, LandY + 1.85f, -52.05f);
        signBoard.transform.rotation = Quaternion.Euler(0f, -24f, 0f);

        CreatePart(signBoard.transform, "Sign_Frame", PrimitiveType.Cube, Vector3.zero, new Vector3(3.15f, 2.35f, 0.18f), mats["white"]);
        CreatePart(signBoard.transform, "Sign_Leg_L", PrimitiveType.Cylinder, new Vector3(-1.35f, -1.25f, 0f), new Vector3(0.11f, 0.95f, 0.11f), mats["metal"]);
        CreatePart(signBoard.transform, "Sign_Leg_R", PrimitiveType.Cylinder, new Vector3(1.35f, -1.25f, 0f), new Vector3(0.11f, 0.95f, 0.11f), mats["metal"]);

        var signFace = GameObject.CreatePrimitive(PrimitiveType.Quad);
        signFace.name = "Port_De_Salou_SignFace";
        signFace.transform.SetParent(signBoard.transform, false);
        signFace.transform.localPosition = new Vector3(0f, 0f, -0.105f);
        signFace.transform.localRotation = Quaternion.identity;
        signFace.transform.localScale = new Vector3(3.0f, 2.22f, 1f);
        signFace.GetComponent<Renderer>().sharedMaterial = mats["signPort"];

        // ICONIC PARKED BICYCLE right in front of the "Port de Salou" blue sign!
        CreateParkedBicycle(corner.transform, "Parked_Bicycle_PortSign", new Vector3(19.5f, LandY, -52.90f), -22f, mats);

        // TWO BLUE DIRECTIONAL ARROW SIGNS mounted cleanly in front of the right edge of the stone wall
        var dirPost = new GameObject("Port_Directional_Arrow_Signs");
        dirPost.transform.SetParent(corner.transform);
        dirPost.transform.position = new Vector3(22.5f, LandY, -51.15f);
        dirPost.transform.rotation = Quaternion.Euler(0f, -24f, 0f);

        CreatePart(dirPost.transform, "Dir_Pole_L", PrimitiveType.Cylinder, new Vector3(-0.34f, 1.35f, 0f), new Vector3(0.08f, 1.35f, 0.08f), mats["metal"]);
        CreatePart(dirPost.transform, "Dir_Pole_R", PrimitiveType.Cylinder, new Vector3(0.34f, 1.35f, 0f), new Vector3(0.08f, 1.35f, 0.08f), mats["metal"]);
        CreatePart(dirPost.transform, "Dir_PanelBack", PrimitiveType.Cube, new Vector3(0f, 2.15f, 0f), new Vector3(1.22f, 1.22f, 0.09f), mats["white"]);

        var dirFace = GameObject.CreatePrimitive(PrimitiveType.Quad);
        dirFace.name = "Port_Directional_SignFace";
        dirFace.transform.SetParent(dirPost.transform, false);
        dirFace.transform.localPosition = new Vector3(0f, 2.15f, -0.055f);
        dirFace.transform.localRotation = Quaternion.identity;
        dirFace.transform.localScale = new Vector3(1.16f, 1.16f, 1f);
        dirFace.GetComponent<Renderer>().sharedMaterial = mats["signDirections"];

        // TWO BROWN RECTANGULAR FLOWER PLANTERS at exact audited (+13.0, -56.5) & (+18.5, -55.0)!
        CreateFlowerPlanter(corner.transform, "Pier_Corner_Planter_Left", new Vector3(13.0f, LandY, -56.5f), -10f, mats);
        CreateFlowerPlanter(corner.transform, "Pier_Corner_Planter_Right", new Vector3(18.5f, LandY, -55.0f), -12f, mats);

        // 5 ANIMATED WAVING FLAGPOLES (H = 10.5m) along exact audited (+21.8, -48.2) -> (+25.8, -40.2)!
        var flagClothMesh = CreateWavingFlagMesh("FlagClothMesh", 1.98f, 1.22f, 12, 6);
        Material[] flagMats = { mats["flag0"], mats["flag1"], mats["flag2"], mats["flag3"], mats["flag4"] };
        for (int i = 0; i < 5; i++)
        {
            float t = i / 4f;
            var fPos = Vector3.Lerp(new Vector3(21.8f, LandY, -48.2f), new Vector3(25.8f, LandY, -40.2f), t);
            CreateAnimatedFlagpole(corner.transform, $"Flagpole_{i + 1}", fPos, flagClothMesh, flagMats[i], i * 1.15f, mats);
        }
    }

    private static void BuildJetSkiToursAndBoats(Transform parent, List<PierData> piers, Dictionary<string, Material> mats)
    {
        // 1. EXACT AUDITED OFICINA DE JET SKI TOURS SALOU: (-35.5, -53.5), facing East-Southeast (yaw = -58°) right toward the pier promenade & Street View camera!
        var jst = new GameObject("Oficina_Jet_Ski_Tours");
        jst.transform.SetParent(parent);
        jst.transform.position = new Vector3(-35.5f, LandY, -53.5f);
        jst.transform.rotation = Quaternion.Euler(0f, -58f, 0f);

        CreatePart(jst.transform, "JetSkiTours_Cabin", PrimitiveType.Cube, new Vector3(0f, 1.56f, 0f), new Vector3(8.5f, 2.95f, 4.0f), mats["white"]);
        CreatePart(jst.transform, "Frame_TopBeam", PrimitiveType.Cube, new Vector3(0f, 3.12f, 0f), new Vector3(8.72f, 0.24f, 4.20f), mats["jetCyan"]);
        CreatePart(jst.transform, "Frame_BotBeam", PrimitiveType.Cube, new Vector3(0f, 0.12f, 0f), new Vector3(8.72f, 0.24f, 4.20f), mats["jetCyan"]);
        CreatePart(jst.transform, "Frame_Corner_FL", PrimitiveType.Cube, new Vector3(-4.26f, 1.62f, -2.02f), new Vector3(0.20f, 3.10f, 0.20f), mats["jetCyan"]);
        CreatePart(jst.transform, "Frame_Corner_FR", PrimitiveType.Cube, new Vector3(4.26f, 1.62f, -2.02f), new Vector3(0.20f, 3.10f, 0.20f), mats["jetCyan"]);
        CreatePart(jst.transform, "Frame_Corner_BL", PrimitiveType.Cube, new Vector3(-4.26f, 1.62f, 2.02f), new Vector3(0.20f, 3.10f, 0.20f), mats["jetCyan"]);
        CreatePart(jst.transform, "Frame_Corner_BR", PrimitiveType.Cube, new Vector3(4.26f, 1.62f, 2.02f), new Vector3(0.20f, 3.10f, 0.20f), mats["jetCyan"]);

        // Full upright front-facing Quad displaying the exact real Jet Ski Tours Salou facade facing the pier & Street View camera!
        var jetSignFace = GameObject.CreatePrimitive(PrimitiveType.Quad);
        jetSignFace.name = "JetSkiTours_SignFace";
        jetSignFace.transform.SetParent(jst.transform, false);
        jetSignFace.transform.localPosition = new Vector3(0f, 1.62f, -2.06f);
        jetSignFace.transform.localRotation = Quaternion.identity;
        jetSignFace.transform.localScale = new Vector3(8.42f, 3.04f, 1f);
        jetSignFace.GetComponent<Renderer>().sharedMaterial = mats["signJetSki"];

        // Swung-open blue-framed entrance door on far right + two white plastic chairs out front
        CreatePart(jst.transform, "Open_EntryDoor", PrimitiveType.Cube, new Vector3(4.42f, 1.48f, -2.45f), new Vector3(0.10f, 2.35f, 1.05f), mats["jetCyan"], new Vector3(0f, -28f, 0f));
        CreateCafeChair(jst.transform, "Front_PlasticChair_1", new Vector3(-1.25f, 0f, -2.62f), 185f, mats["white"]);
        CreateCafeChair(jst.transform, "Front_PlasticChair_2", new Vector3(-0.25f, 0f, -2.65f), 174f, mats["white"]);

        // Outside orange life-vest rack + 2 beach feather flags
        var rack = new GameObject("LifeVest_Rack");
        rack.transform.SetParent(jst.transform, false);
        rack.transform.localPosition = new Vector3(-5.15f, 0f, -1.5f);
        CreatePart(rack.transform, "Rack_Post_L", PrimitiveType.Cylinder, new Vector3(-0.68f, 0.85f, 0f), new Vector3(0.06f, 0.85f, 0.06f), mats["metal"]);
        CreatePart(rack.transform, "Rack_Post_R", PrimitiveType.Cylinder, new Vector3(0.68f, 0.85f, 0f), new Vector3(0.06f, 0.85f, 0.06f), mats["metal"]);
        CreatePart(rack.transform, "Rack_TopBar", PrimitiveType.Cube, new Vector3(0f, 1.65f, 0f), new Vector3(1.48f, 0.06f, 0.06f), mats["metal"]);
        for (int v = 0; v < 5; v++)
        {
            CreatePart(rack.transform, $"LifeVest_{v + 1}", PrimitiveType.Cube, new Vector3(-0.52f + v * 0.26f, 1.28f, 0f), new Vector3(0.18f, 0.54f, 0.28f), (v % 3 == 0) ? mats["yellow"] : mats["vestOrange"]);
        }
        CreateBeachFeatherFlag(jst.transform, "BeachFlag_Left", new Vector3(-6.2f, 0f, -2.1f), mats["jetCyan"], mats["yellow"], mats["metal"]);
        CreateBeachFeatherFlag(jst.transform, "BeachFlag_Right", new Vector3(5.3f, 0f, -2.1f), mats["jetOrange"], mats["white"], mats["metal"]);

        Vector3 acWorld = jst.transform.TransformPoint(new Vector3(2.8f, 3.25f, 0.8f));
        if (TrySpawnKenneyModel($"{ImportsDir}/DowntownCity/Prop_ACUnit.fbx", jst.transform, "Roof_AC_Unit", acWorld, -58f, 0.72f, LandY + 3.25f, mats["nauticWall"], mats) == null)
        {
            CreatePart(jst.transform, "Roof_AC_Unit", PrimitiveType.Cube, new Vector3(2.8f, 3.58f, 0.8f), new Vector3(0.95f, 0.65f, 0.65f), mats["nauticWall"]);
        }

        // 1b. AUDITED NW CONCRETE BOAT LAUNCH RAMP ("Rampa") at (-35.5, -62.5), 6.5m wide x 9.5m long!
        var nwRampa = new GameObject("NW_Concrete_Boat_Ramp_Rampa");
        nwRampa.transform.SetParent(parent);
        nwRampa.transform.position = new Vector3(-35.5f, LandY - 0.58f, -62.5f);
        nwRampa.transform.rotation = Quaternion.Euler(0f, 16f, 0f);
        CreatePart(nwRampa.transform, "Rampa_ConcreteSlab", PrimitiveType.Cube, Vector3.zero, new Vector3(6.5f, 0.36f, 9.5f), mats["land"], new Vector3(9.5f, 0f, 0f));
        CreatePart(nwRampa.transform, "Rampa_Curb_L", PrimitiveType.Cube, new Vector3(-3.35f, 0.24f, 0f), new Vector3(0.32f, 0.45f, 9.5f), mats["seawall"], new Vector3(9.5f, 0f, 0f));
        CreatePart(nwRampa.transform, "Rampa_Curb_R", PrimitiveType.Cube, new Vector3(3.35f, 0.24f, 0f), new Vector3(0.32f, 0.45f, 9.5f), mats["seawall"], new Vector3(9.5f, 0f, 0f));
        CreatePart(nwRampa.transform, "Rampa_Handrail", PrimitiveType.Cube, new Vector3(3.35f, 1.15f, -0.5f), new Vector3(0.08f, 0.08f, 7.2f), mats["metal"], new Vector3(9.5f, 0f, 0f));

        // 2. EXACT AUDITED HARBOR CONTROL BOOTH at (+35.0, -49.5), 4.8 x 3.8m, H = 3.1m, yaw = -12°!
        var ctrl = new GameObject("Harbor_Control_Booth");
        ctrl.transform.SetParent(parent);
        ctrl.transform.position = new Vector3(35.0f, LandY, -49.5f);
        ctrl.transform.rotation = Quaternion.Euler(0f, -12f, 0f);

        CreatePart(ctrl.transform, "Booth_StoneBase", PrimitiveType.Cube, new Vector3(0f, 0.16f, 0f), new Vector3(5.8f, 0.32f, 4.6f), mats["seawall"]);
        CreatePart(ctrl.transform, "Booth_Walls", PrimitiveType.Cube, new Vector3(0f, 1.48f, 0f), new Vector3(4.8f, 2.55f, 3.8f), mats["white"]);
        CreatePart(ctrl.transform, "Booth_RoofOverhang", PrimitiveType.Cube, new Vector3(0f, 2.94f, 0f), new Vector3(6.2f, 0.40f, 4.9f), mats["white"]);
        CreatePart(ctrl.transform, "Booth_RoofTrim", PrimitiveType.Cube, new Vector3(0f, 3.18f, 0f), new Vector3(6.3f, 0.10f, 5.0f), mats["nauticWall"]);
        CreatePart(ctrl.transform, "Booth_RoofRedUnit", PrimitiveType.Cube, new Vector3(-0.6f, 3.40f, -0.4f), new Vector3(1.25f, 0.36f, 0.88f), mats["redSign"]);

        // Flush HD "PORT ESPORTIU DE SALOU · CAPITANIA" real-inspired facade panels on South (-Z) & West (-X) faces!
        var capSouth = GameObject.CreatePrimitive(PrimitiveType.Quad);
        capSouth.name = "Booth_Capitania_FrontFacade";
        capSouth.transform.SetParent(ctrl.transform, false);
        capSouth.transform.localPosition = new Vector3(0f, 1.50f, -1.94f);
        capSouth.transform.localRotation = Quaternion.identity;
        capSouth.transform.localScale = new Vector3(4.84f, 2.58f, 1f);
        UnityEngine.Object.DestroyImmediate(capSouth.GetComponent<Collider>());
        capSouth.GetComponent<Renderer>().sharedMaterial = mats["portCapitaniaFacade"];

        var capWest = GameObject.CreatePrimitive(PrimitiveType.Quad);
        capWest.name = "Booth_Capitania_SideFacade";
        capWest.transform.SetParent(ctrl.transform, false);
        capWest.transform.localPosition = new Vector3(-2.44f, 1.50f, 0f);
        capWest.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
        capWest.transform.localScale = new Vector3(3.84f, 2.58f, 1f);
        UnityEngine.Object.DestroyImmediate(capWest.GetComponent<Collider>());
        capWest.GetComponent<Renderer>().sharedMaterial = mats["portCapitaniaFacade"];

        CreateCafeChair(ctrl.transform, "Booth_Chair", new Vector3(-3.15f, 0.32f, -1.1f), 55f, mats["white"]);

        // 3. NORTH QUAY RENTAL JET SKIS ON MODULAR FLOATING DOCK PADS (100% on harbor water just south of quay wall — ZERO terrain clipping!)
        Material[] jetMats = { mats["boatTeal"], mats["jetLime"], mats["jetOrange"], mats["jetCyan"], mats["boatRed"], mats["yellow"] };
        for (int i = 0; i < 6; i++)
        {
            float t = i / 5f;
            float jx = Mathf.Lerp(-10.0f, 23.5f, t);
            float jz = Mathf.Lerp(-67.6f, -73.4f, t);
            // Floating modular blue-rimmed drive-on dock pad cleanly on the harbor water!
            CreatePart(parent, $"FloatingPad_NorthQuay_{i + 1}", PrimitiveType.Cube, new Vector3(jx, 0.12f, jz), new Vector3(1.85f, 0.16f, 3.65f), mats["walkway"], new Vector3(0f, 18f, 0f));
            CreatePart(parent, $"FloatingPad_Trim_{i + 1}", PrimitiveType.Cube, new Vector3(jx, 0.16f, jz), new Vector3(1.92f, 0.08f, 3.72f), mats["jetCyan"], new Vector3(0f, 18f, 0f));
            CreateJetSki(parent, $"NorthQuay_Floating_JetSki_{i + 1}", new Vector3(jx, 0.24f, jz), 18f, jetMats[i % jetMats.Length], mats, i % 2 == 1, 2f);
        }
        CreateFloatingJetSkiPlatformDock(parent, "NorthQuay_Floating_JetSki_Platforms", new Vector3(-28.0f, 0.16f, -69.5f), 4f, 4, jetMats, mats);

        // 4. VARIED REALISTIC MEDITERRANEAN SAILBOATS & YACHTS along the real OSM pontoons (5 crisp Salou color schemes — NO orange clones!)
        Material[] yachtAccents = { mats["boatNavy"], mats["boatTeal"], mats["boatBurgundy"], mats["boatGold"], mats["boatBlue"] };

        if (piers != null)
        {
            int boatIdx = 0;
            foreach (var p in piers)
            {
                if (p.points.Count < 2) continue;
                var a = new Vector3(p.points[0].x, 0.15f, p.points[0].z);
                var b = new Vector3(p.points[1].x, 0.15f, p.points[1].z);
                float len = Vector3.Distance(a, b);
                if (len < 15f) continue;

                Vector3 dir = (b - a).normalized;
                Vector3 perp = new Vector3(-dir.z, 0f, dir.x);
                int count = Mathf.Min(11, Mathf.FloorToInt(len / 7.8f));
                for (int k = 1; k <= count; k++)
                {
                    float t = k / (float)(count + 1);
                    Vector3 basePt = Vector3.Lerp(a, b, t);
                    float side = (k % 2 == 0) ? 1f : -1f;
                    Vector3 bPos = basePt + perp * (side * 5.2f);
                    float yaw = Mathf.Atan2(perp.x * side, perp.z * side) * Mathf.Rad2Deg;
                    ++boatIdx;

                    var accent = yachtAccents[boatIdx % yachtAccents.Length];
                    float scaleFactor = 0.88f + (boatIdx % 4) * 0.10f;

                    switch (boatIdx % 7)
                    {
                        case 0:
                            CreateMediterraneanSailboat(parent, $"Marina_Sailboat_{boatIdx}", bPos, yaw, scaleFactor, accent, mats, false);
                            break;
                        case 1:
                            CreateMediterraneanYacht(parent, $"Marina_LuxuryYacht_{boatIdx}", bPos, yaw, scaleFactor, accent, mats, 0);
                            break;
                        case 2:
                            CreateMediterraneanYacht(parent, $"Marina_SportYacht_{boatIdx}", bPos, yaw, scaleFactor, accent, mats, 1);
                            break;
                        case 3:
                            CreateMediterraneanSailboat(parent, $"Marina_RacingSail_{boatIdx}", bPos, yaw, scaleFactor, accent, mats, true);
                            break;
                        case 4:
                            CreateMediterraneanYacht(parent, $"Marina_CabinCruiser_{boatIdx}", bPos, yaw, scaleFactor, accent, mats, 2);
                            break;
                        case 5:
                            CreateMediterraneanYacht(parent, $"Marina_MotorCruiser_{boatIdx}", bPos, yaw, scaleFactor, accent, mats, 3);
                            break;
                        default:
                            CreateMediterraneanYacht(parent, $"Marina_FishingBoat_{boatIdx}", bPos, yaw, scaleFactor * 0.95f, accent, mats, 4);
                            break;
                    }
                }
            }
        }

        // Harbor channel marker buoys near the harbor entrance
        TrySpawnKenneyModel($"{ImportsDir}/Watercraft/buoy-flag.fbx", parent, "Harbor_Buoy_1", new Vector3(-56f, 0f, -154f), 12f, 2.2f, -0.15f, mats["kenneyWatercraft"], mats);
        TrySpawnKenneyModel($"{ImportsDir}/Watercraft/buoy.fbx", parent, "Harbor_Buoy_2", new Vector3(-72f, 0f, -166f), 45f, 1.9f, -0.15f, mats["kenneyWatercraft"], mats);

        // 5. ICONIC JET SKI TOURS SALOU WEST ROCKY SPUR FLOATING BASE (real aerial photo from jetskitours.es!)
        BuildJetSkiToursWestSpurBase(parent, mats);
    }

    private static void BuildEastQuayAndEspigon(Transform parent, Dictionary<string, Material> mats)
    {
        var espigonRoot = new GameObject("EastQuay_And_Southern_Espigon_Landmarks");
        espigonRoot.transform.SetParent(parent);

        // 1. EXACT AUDITED NE STONE BOAT-RAMP SLIPWAY at (31.8, -74.5), 4.6 x 7.2m!
        var slipway = new GameObject("EastQuay_Boat_Slipway");
        slipway.transform.SetParent(espigonRoot.transform);
        slipway.transform.position = new Vector3(31.8f, LandY - 0.55f, -74.5f);
        slipway.transform.rotation = Quaternion.Euler(0f, -12f, 0f);

        var ramp = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ramp.name = "Slipway_StoneRamp";
        ramp.transform.SetParent(slipway.transform, false);
        ramp.transform.localPosition = Vector3.zero;
        ramp.transform.localRotation = Quaternion.Euler(0f, 0f, 11f);
        ramp.transform.localScale = new Vector3(7.2f, 0.38f, 4.6f);
        ramp.GetComponent<Renderer>().sharedMaterial = mats["walkway"];

        CreatePart(slipway.transform, "Slipway_Handrail_Top", PrimitiveType.Cube, new Vector3(0f, 1.05f, 2.2f), new Vector3(6.2f, 0.08f, 0.08f), mats["metal"]);
        CreatePart(slipway.transform, "Slipway_Post_1", PrimitiveType.Cylinder, new Vector3(2.8f, 0.65f, 2.2f), new Vector3(0.08f, 0.55f, 0.08f), mats["metal"]);
        CreatePart(slipway.transform, "Slipway_Post_2", PrimitiveType.Cylinder, new Vector3(0f, 0.35f, 2.2f), new Vector3(0.08f, 0.72f, 0.08f), mats["metal"]);
        CreatePart(slipway.transform, "Slipway_Post_3", PrimitiveType.Cylinder, new Vector3(-2.8f, 0.05f, 2.2f), new Vector3(0.08f, 0.92f, 0.08f), mats["metal"]);

        // 2. EAST QUAY PLAIN ASPHALT (11.5m wide, NO dashes) + WHITE PARKING BAYS + STREET LAMPS + MOORED BOATS
        Vector3 eqStart = new Vector3(35.8f, LandY, -80.0f);
        Vector3 eqEnd = new Vector3(54.2f, LandY, -186.0f);
        Vector3 eqDir = (eqEnd - eqStart).normalized;
        float eqYaw = Mathf.Atan2(eqDir.x, eqDir.z) * Mathf.Rad2Deg;

        CreateBoxSegment(espigonRoot.transform, "EastQuay_PlainAsphalt",
            new Vector3(40.5f, LandY + 0.03f, -76.0f), new Vector3(56.8f, LandY + 0.03f, -192.0f), 11.5f, 0.06f, mats["asphalt"]);

        CreateBoxSegment(espigonRoot.transform, "EastQuay_Parking_BackLine",
            new Vector3(38.5f, LandY + 0.065f, -82.0f), new Vector3(56.2f, LandY + 0.065f, -184.0f), 0.16f, 0.02f, mats["paintWhite"]);
        for (int i = 0; i <= 14; i++)
        {
            float t = i / 14f;
            Vector3 p = Vector3.Lerp(eqStart, eqEnd, t);
            var bayLine = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bayLine.name = $"EastQuay_Parking_Bay_{i}";
            bayLine.transform.SetParent(espigonRoot.transform);
            bayLine.transform.position = new Vector3(p.x + 2.6f, LandY + 0.065f, p.z);
            bayLine.transform.rotation = Quaternion.Euler(0f, eqYaw, 0f);
            bayLine.transform.localScale = new Vector3(4.2f, 0.02f, 0.14f);
            bayLine.GetComponent<Renderer>().sharedMaterial = mats["paintWhite"];

            if (i % 3 == 0)
            {
                // Arm extends along +Z: eqYaw + 90° aims WEST straight over the East Quay road!
                CreateHarborStreetLamp(espigonRoot.transform, $"EastQuay_Lamp_{i}", new Vector3(p.x + 7.2f, LandY, p.z), eqYaw + 90f, mats);
                CreateMooringBollard(espigonRoot.transform, $"EastQuay_Bollard_{i}", new Vector3(p.x - 1.6f, LandY, p.z), mats);
            }
            if (i % 2 == 1 && i < 13)
            {
                Material[] eqAccents = { mats["boatNavy"], mats["boatTeal"], mats["boatBurgundy"], mats["boatGold"], mats["boatBlue"] };
                Vector3 boatPos = new Vector3(p.x - 6.8f, 0.14f, p.z);
                var accent = eqAccents[i % eqAccents.Length];
                float sf = 0.92f + (i % 3) * 0.14f;
                if (i % 4 == 1)
                    CreateMediterraneanSailboat(espigonRoot.transform, $"EastQuay_Sailboat_{i}", boatPos, eqYaw - 90f, sf, accent, mats, (i % 8 == 5));
                else
                    CreateMediterraneanYacht(espigonRoot.transform, $"EastQuay_Yacht_{i}", boatPos, eqYaw - 90f, sf, accent, mats, i % 5);
            }
        }

        SpawnVehicle(espigonRoot.transform, "EastQuay_Van_1", $"{ImportsDir}/Cars/van.fbx", new Vector3(38.8f, LandY, -90.5f), eqYaw + 180f, true, mats["vanWhite"], mats);
        SpawnVehicle(espigonRoot.transform, "EastQuay_SUV_1", $"{ImportsDir}/Cars/suv.fbx", new Vector3(41.2f, LandY, -104.0f), eqYaw + 180f, false, mats["boatRed"], mats);
        SpawnVehicle(espigonRoot.transform, "EastQuay_Sedan_1", $"{ImportsDir}/Cars/sedan.fbx", new Vector3(44.2f, LandY, -120.5f), eqYaw + 180f, false, mats["vanWhite"], mats);
        SpawnVehicle(espigonRoot.transform, "EastQuay_Sedan_2", $"{ImportsDir}/Cars/sedan-sports.fbx", new Vector3(48.8f, LandY, -148.0f), eqYaw + 180f, false, mats["carBlue"], mats);

        // 3. EXACT AUDITED SE CORNER: BOAT CRANE (50.5, -195.5) + NAUTICA ROGER (58.8, -204.5, PINK!) + RENT A BOAT (49.8, -212.2) + CENTRAL RESERVAS (42.2, -214.5)
        // ALL THREE CABINS ORIENTED INWARD (NW / NNW) FACING DIRECTLY TOWARD THE BOAT CRANE & HARBOR BASIN!
        CreateMarineBoatCrane(espigonRoot.transform, "Salou_Marine_Boat_Crane", new Vector3(50.5f, LandY, -195.5f), -42f, mats);

        // NÀUTICA ROGER — ROSA Y AZUL: Vibrant rose-pink container walls & door + marine-blue roof cap, steel beams & corner trim + real official logo facing NW toward Boat Crane!
        var roger = new GameObject("Nautica_Roger_Office");
        roger.transform.SetParent(espigonRoot.transform);
        roger.transform.position = new Vector3(58.8f, LandY, -204.5f);
        roger.transform.rotation = Quaternion.Euler(0f, 148f, 0f);
        CreatePart(roger.transform, "Container_Body", PrimitiveType.Cube, new Vector3(0f, 1.32f, 0f), new Vector3(6.2f, 2.55f, 2.5f), mats["rogerPink"]);
        CreatePart(roger.transform, "Container_TopFrame", PrimitiveType.Cube, new Vector3(0f, 2.66f, 0f), new Vector3(6.38f, 0.26f, 2.68f), mats["blueSign"]);
        CreatePart(roger.transform, "Container_BotFrame", PrimitiveType.Cube, new Vector3(0f, 0.12f, 0f), new Vector3(6.38f, 0.24f, 2.68f), mats["blueSign"]);
        CreatePart(roger.transform, "Container_Corner_FL", PrimitiveType.Cube, new Vector3(-3.12f, 1.38f, -1.27f), new Vector3(0.20f, 2.64f, 0.20f), mats["blueSign"]);
        CreatePart(roger.transform, "Container_Corner_FR", PrimitiveType.Cube, new Vector3(3.12f, 1.38f, -1.27f), new Vector3(0.20f, 2.64f, 0.20f), mats["blueSign"]);
        CreatePart(roger.transform, "Container_Corner_BL", PrimitiveType.Cube, new Vector3(-3.12f, 1.38f, 1.27f), new Vector3(0.20f, 2.64f, 0.20f), mats["blueSign"]);
        CreatePart(roger.transform, "Container_Corner_BR", PrimitiveType.Cube, new Vector3(3.12f, 1.38f, 1.27f), new Vector3(0.20f, 2.64f, 0.20f), mats["blueSign"]);
        CreatePart(roger.transform, "Container_Window", PrimitiveType.Cube, new Vector3(-1.85f, 1.48f, -1.27f), new Vector3(1.55f, 1.02f, 0.10f), mats["glass"]);
        CreatePart(roger.transform, "Container_DoorTrim", PrimitiveType.Cube, new Vector3(-0.22f, 1.12f, -1.26f), new Vector3(1.14f, 2.12f, 0.08f), mats["blueSign"]);
        CreatePart(roger.transform, "Container_Door", PrimitiveType.Cube, new Vector3(-0.22f, 1.12f, -1.28f), new Vector3(0.95f, 1.98f, 0.08f), mats["rogerPink"]);
        CreatePart(roger.transform, "Container_AC", PrimitiveType.Cube, new Vector3(2.4f, 2.98f, 0.4f), new Vector3(0.75f, 0.52f, 0.48f), mats["nauticWall"]);
        CreatePart(roger.transform, "Roger_RoofSignBack", PrimitiveType.Cube, new Vector3(0f, 3.18f, -1.16f), new Vector3(4.55f, 1.14f, 0.14f), mats["blueSign"]);
        var rogerRoofSign = GameObject.CreatePrimitive(PrimitiveType.Quad);
        rogerRoofSign.name = "NauticaRoger_RoofSignFace";
        rogerRoofSign.transform.SetParent(roger.transform, false);
        rogerRoofSign.transform.localPosition = new Vector3(0f, 3.18f, -1.25f);
        rogerRoofSign.transform.localScale = new Vector3(4.36f, 1.04f, 1f);
        rogerRoofSign.GetComponent<Renderer>().sharedMaterial = mats["signNauticaRoger"];
        var rogerSign = GameObject.CreatePrimitive(PrimitiveType.Quad);
        rogerSign.name = "NauticaRoger_SignFace";
        rogerSign.transform.SetParent(roger.transform, false);
        rogerSign.transform.localPosition = new Vector3(1.62f, 1.72f, -1.30f);
        rogerSign.transform.localScale = new Vector3(2.58f, 0.88f, 1f);
        rogerSign.GetComponent<Renderer>().sharedMaterial = mats["signNauticaRoger"];

        // RENT A BOAT SALOU: Crisp white container with REAL official SALOU & CAMBRILS RENT A BOAT roof sign + door poster facing NNW toward Boat Crane!
        var rent = new GameObject("Rent_A_Boat_Cabin");
        rent.transform.SetParent(espigonRoot.transform);
        rent.transform.position = new Vector3(49.8f, LandY, -212.2f);
        rent.transform.rotation = Quaternion.Euler(0f, 168f, 0f);
        CreatePart(rent.transform, "Rent_Body", PrimitiveType.Cube, new Vector3(0f, 1.32f, 0f), new Vector3(6.0f, 2.55f, 2.5f), mats["white"]);
        CreatePart(rent.transform, "Rent_TopTrim", PrimitiveType.Cube, new Vector3(0f, 2.64f, 0f), new Vector3(6.14f, 0.18f, 2.62f), mats["blueSign"]);
        CreatePart(rent.transform, "Rent_Door", PrimitiveType.Cube, new Vector3(-2.05f, 1.10f, -1.27f), new Vector3(0.95f, 1.98f, 0.10f), mats["darkMetal"]);
        CreatePart(rent.transform, "Rent_Window_1", PrimitiveType.Cube, new Vector3(0.45f, 1.52f, -1.27f), new Vector3(1.30f, 0.95f, 0.10f), mats["glass"]);
        CreatePart(rent.transform, "Rent_Window_2", PrimitiveType.Cube, new Vector3(2.05f, 1.52f, -1.27f), new Vector3(1.25f, 0.95f, 0.10f), mats["glass"]);
        CreatePart(rent.transform, "Rent_SignBacking", PrimitiveType.Cube, new Vector3(0f, 3.16f, -1.18f), new Vector3(4.65f, 1.12f, 0.14f), mats["blueSign"]);
        var rentSign = GameObject.CreatePrimitive(PrimitiveType.Quad);
        rentSign.name = "RentABoat_SignFace";
        rentSign.transform.SetParent(rent.transform, false);
        rentSign.transform.localPosition = new Vector3(0f, 3.16f, -1.28f);
        rentSign.transform.localScale = new Vector3(4.48f, 1.02f, 1f);
        rentSign.GetComponent<Renderer>().sharedMaterial = mats["signRentABoat"];
        var rentPoster = GameObject.CreatePrimitive(PrimitiveType.Quad);
        rentPoster.name = "RentABoat_PosterFace";
        rentPoster.transform.SetParent(rent.transform, false);
        rentPoster.transform.localPosition = new Vector3(-0.85f, 1.44f, -1.29f);
        rentPoster.transform.localScale = new Vector3(1.05f, 1.32f, 1f);
        rentPoster.GetComponent<Renderer>().sharedMaterial = mats["signRentABoatPoster"];

        // CENTRAL DE RESERVAS: Crisp white container with roof sign facing NNW toward Espigon road!
        var central = new GameObject("Central_Reservas_Cabin");
        central.transform.SetParent(espigonRoot.transform);
        central.transform.position = new Vector3(42.2f, LandY, -214.5f);
        central.transform.rotation = Quaternion.Euler(0f, 170f, 0f);
        CreatePart(central.transform, "Central_Body", PrimitiveType.Cube, new Vector3(0f, 1.32f, 0f), new Vector3(6.0f, 2.55f, 2.5f), mats["white"]);
        CreatePart(central.transform, "Central_Trim", PrimitiveType.Cube, new Vector3(0f, 2.64f, 0f), new Vector3(6.14f, 0.18f, 2.62f), mats["blueSign"]);
        CreatePart(central.transform, "Central_Door", PrimitiveType.Cube, new Vector3(-1.4f, 1.10f, -1.27f), new Vector3(0.95f, 1.98f, 0.10f), mats["darkMetal"]);
        CreatePart(central.transform, "Central_Win", PrimitiveType.Cube, new Vector3(1.0f, 1.52f, -1.27f), new Vector3(2.2f, 0.95f, 0.10f), mats["glass"]);
        CreatePart(central.transform, "Central_SignBack", PrimitiveType.Cube, new Vector3(0f, 3.12f, -1.18f), new Vector3(4.3f, 0.92f, 0.14f), mats["blueSign"]);
        var centralSign = GameObject.CreatePrimitive(PrimitiveType.Quad);
        centralSign.name = "CentralReservas_SignFace";
        centralSign.transform.SetParent(central.transform, false);
        centralSign.transform.localPosition = new Vector3(0f, 3.12f, -1.28f);
        centralSign.transform.localScale = new Vector3(4.14f, 0.84f, 1f);
        centralSign.GetComponent<Renderer>().sharedMaterial = mats["signCentralReservas"];

        // 4. SOUTHERN ESPIGON BREAKWATER: AUDITED STONE WALL + WHITE SLAT FENCE + OUTER RIPRAP ESCULLERA BOULDERS + DRY-DOCK RACKS + PLAIN ASPHALT!
        Vector3[] espigonSeaWall =
        {
            new Vector3(62.0f, LandY, -212.0f),
            new Vector3(30.0f, LandY, -220.5f),
            new Vector3(-15.0f, LandY, -222.0f),
            new Vector3(-65.0f, LandY, -216.0f),
            new Vector3(-108.0f, LandY, -205.5f)
        };
        CreateEspigonStoneAndSlatFence(espigonRoot.transform, "Espigon_Seaward_StoneWall_And_WhiteFence", espigonSeaWall, mats);

        // Outer seaward riprap boulder armor ("escullera") — 10-14m rocky breakwater apron along entire exterior of Southern Espigon!
        BuildSeawardRiprapArmor(espigonRoot.transform, espigonSeaWall, mats);

        for (int r = 0; r < 6; r++)
        {
            float rx = 26.0f - r * 12.2f;
            float rz = -218.2f - (r < 3 ? r * 0.65f : (5 - r) * 0.45f);
            CreateDryDockBoatRack(espigonRoot.transform, $"Espigon_DryDock_Rack_{r + 1}", new Vector3(rx, LandY, rz), 3f, r < 5, r, mats);
        }

        // Audited 5.5m plain light-grey Espigon driving lane (NO white center dashes!)
        Vector3[] espigonRoad =
        {
            new Vector3(46.0f, LandY + 0.04f, -206.5f),
            new Vector3(12.0f, LandY + 0.04f, -213.8f),
            new Vector3(-28.0f, LandY + 0.04f, -214.0f),
            new Vector3(-68.0f, LandY + 0.04f, -208.5f),
            new Vector3(-96.0f, LandY + 0.04f, -198.5f)
        };
        for (int i = 0; i < espigonRoad.Length - 1; i++)
        {
            CreateBoxSegment(espigonRoot.transform, $"Espigon_PlainAsphalt_{i}", espigonRoad[i], espigonRoad[i + 1], 5.5f, 0.06f, mats["asphalt"]);
        }

        Material[] espJetMats = { mats["jetCyan"], mats["jetLime"], mats["jetOrange"], mats["yellow"] };
        CreateFloatingJetSkiPlatformDock(espigonRoot.transform, "Espigon_Floating_JetSki_Dock", new Vector3(26.5f, 0.16f, -201.0f), 178f, 4, espJetMats, mats);

        Material[] espYachtAccents = { mats["boatNavy"], mats["boatTeal"], mats["boatBurgundy"], mats["boatGold"], mats["boatBlue"] };
        for (int k = 0; k < 8; k++)
        {
            float t = k / 7f;
            float ex = Mathf.Lerp(10.0f, -68.0f, t);
            float ez = Mathf.Lerp(-213.8f, -206.0f, t) - Mathf.Sin(t * Mathf.PI) * 3.2f;

            CreatePart(espigonRoot.transform, $"Espigon_YellowT_Stem_{k}", PrimitiveType.Cube, new Vector3(ex, LandY + 0.08f, ez - 1.4f), new Vector3(0.14f, 0.02f, 1.3f), mats["paintYellow"]);
            CreatePart(espigonRoot.transform, $"Espigon_YellowT_Bar_{k}", PrimitiveType.Cube, new Vector3(ex, LandY + 0.08f, ez - 0.75f), new Vector3(0.95f, 0.02f, 0.14f), mats["paintYellow"]);

            if (k % 2 == 0)
            {
                CreateHarborStreetLamp(espigonRoot.transform, $"Espigon_StreetLamp_{k}", new Vector3(ex, LandY, ez - 6.8f), 0f, mats);
                if (TrySpawnHarborProp($"{ImportsDir}/HarborProps/Prop_Salou_MarinaTrashBin.fbx", espigonRoot.transform, $"Espigon_MarinaBin_{k}",
                    new Vector3(ex + 2.0f, LandY, ez + 3.4f), 0f, 0.94f, LandY + 0.04f, mats) == null)
                {
                    CreatePart(espigonRoot.transform, $"Espigon_BlueBin_{k}", PrimitiveType.Cylinder, new Vector3(ex + 2.0f, LandY + 0.48f, ez + 3.4f), new Vector3(0.55f, 0.48f, 0.55f), mats["boatBlue"]);
                }
            }

            Vector3 yachtPos = new Vector3(ex, 0.16f, ez + 10.6f);
            var accent = espYachtAccents[k % espYachtAccents.Length];
            float sf = 1.02f + (k % 3) * 0.16f;
            if (k % 3 == 0)
                CreateMediterraneanSailboat(espigonRoot.transform, $"Espigon_Sailboat_{k + 1}", yachtPos, 175f, sf, accent, mats, k % 2 == 1);
            else
                CreateMediterraneanYacht(espigonRoot.transform, $"Espigon_Yacht_{k + 1}", yachtPos, 175f, sf, accent, mats, k % 4);
        }

        SpawnVehicle(espigonRoot.transform, "Espigon_RedSUV", $"{ImportsDir}/Cars/suv-luxury.fbx", new Vector3(-34.0f, LandY, -210.5f), -84f, false, mats["boatRed"], mats);
        SpawnVehicle(espigonRoot.transform, "Espigon_WhiteSUV", $"{ImportsDir}/Cars/suv.fbx", new Vector3(-43.5f, LandY, -209.5f), -84f, false, mats["vanWhite"], mats);
        SpawnVehicle(espigonRoot.transform, "Espigon_DarkCar", $"{ImportsDir}/Cars/hatchback-sports.fbx", new Vector3(-56.0f, LandY, -207.2f), -78f, false, mats["carBlue"], mats);

        // 5. EXACT AUDITED WEST TIP: GASOLINERA NAUTICA (-91.5, -195.5) + 11.5x2.2m FLOATING FUEL FINGER + WHITE CONTAINER (-105.0, -202.5) + FARO VERDE (-125.9, -194.9) + FARO ROJO (-111.4, -129.2)!
        CreateHarborFuelStation(espigonRoot.transform, "Salou_Harbor_Fuel_Station", new Vector3(-91.5f, LandY, -195.5f), 14f, mats);

        var fuelFinger = new GameObject("Gasolinera_Floating_Fuel_Finger");
        fuelFinger.transform.SetParent(espigonRoot.transform);
        CreateBoxSegment(fuelFinger.transform, "FuelFinger_Deck", new Vector3(-88.5f, 0.55f, -196.5f), new Vector3(-88.5f, 0.55f, -185.0f), 2.2f, 0.34f, mats["wood"]);
        CreatePart(fuelFinger.transform, "FuelFinger_Rail_L", PrimitiveType.Cube, new Vector3(-89.62f, 0.60f, -190.75f), new Vector3(0.12f, 0.36f, 11.5f), mats["metal"]);
        CreatePart(fuelFinger.transform, "FuelFinger_Rail_R", PrimitiveType.Cube, new Vector3(-87.38f, 0.60f, -190.75f), new Vector3(0.12f, 0.36f, 11.5f), mats["metal"]);
        CreatePart(fuelFinger.transform, "FuelFinger_Piling_End", PrimitiveType.Cylinder, new Vector3(-88.5f, 0.1f, -185.0f), new Vector3(0.42f, 1.15f, 0.42f), mats["seawall"]);

        var westContainer = new GameObject("Espigon_West_White_Container");
        westContainer.transform.SetParent(espigonRoot.transform);
        westContainer.transform.position = new Vector3(-105.0f, LandY, -202.5f);
        westContainer.transform.rotation = Quaternion.Euler(0f, 16f, 0f);
        CreatePart(westContainer.transform, "Container_Main", PrimitiveType.Cube, new Vector3(0f, 1.32f, 0f), new Vector3(7.5f, 2.58f, 2.6f), mats["white"]);
        CreatePart(westContainer.transform, "Container_Trim", PrimitiveType.Cube, new Vector3(0f, 2.66f, 0f), new Vector3(7.62f, 0.14f, 2.72f), mats["metal"]);

        var beacon = new GameObject("Harbor_Entrance_Green_Beacon");
        beacon.transform.SetParent(espigonRoot.transform);
        beacon.transform.position = new Vector3(-125.9f, LandY, -194.9f);
        CreatePart(beacon.transform, "Beacon_StoneBase", PrimitiveType.Cylinder, new Vector3(0f, 0.55f, 0f), new Vector3(2.8f, 0.55f, 2.8f), mats["seawall"]);
        CreatePart(beacon.transform, "Beacon_WhiteCollar", PrimitiveType.Cylinder, new Vector3(0f, 1.35f, 0f), new Vector3(0.85f, 0.35f, 0.85f), mats["white"]);
        CreatePart(beacon.transform, "Beacon_GreenPole", PrimitiveType.Cylinder, new Vector3(0f, 3.85f, 0f), new Vector3(0.46f, 2.50f, 0.46f), mats["beaconGreen"]);
        CreatePart(beacon.transform, "Beacon_Lantern", PrimitiveType.Cylinder, new Vector3(0f, 6.62f, 0f), new Vector3(0.56f, 0.34f, 0.56f), mats["lampGlow"]);
        CreatePart(beacon.transform, "Beacon_Cap", PrimitiveType.Cylinder, new Vector3(0f, 7.02f, 0f), new Vector3(0.64f, 0.12f, 0.64f), mats["beaconGreen"]);

        var redBeacon = new GameObject("Harbor_Entrance_Red_Beacon");
        redBeacon.transform.SetParent(espigonRoot.transform);
        redBeacon.transform.position = new Vector3(-111.4f, LandY, -129.2f);
        CreatePart(redBeacon.transform, "RedBeacon_Base", PrimitiveType.Cylinder, new Vector3(0f, 0.45f, 0f), new Vector3(2.2f, 0.45f, 2.2f), mats["seawall"]);
        CreatePart(redBeacon.transform, "RedBeacon_Pole", PrimitiveType.Cylinder, new Vector3(0f, 2.45f, 0f), new Vector3(0.38f, 1.85f, 0.38f), mats["redSign"]);
        CreatePart(redBeacon.transform, "RedBeacon_WhiteBand", PrimitiveType.Cylinder, new Vector3(0f, 2.25f, 0f), new Vector3(0.42f, 0.35f, 0.42f), mats["white"]);
        CreatePart(redBeacon.transform, "RedBeacon_Lantern", PrimitiveType.Cylinder, new Vector3(0f, 4.42f, 0f), new Vector3(0.48f, 0.28f, 0.48f), mats["spawnGlow"]);
        CreatePart(redBeacon.transform, "RedBeacon_Cap", PrimitiveType.Cylinder, new Vector3(0f, 4.74f, 0f), new Vector3(0.54f, 0.10f, 0.54f), mats["redSign"]);

        // 6. EXACT AUDITED BARCO "DORIMAR" (OSM ferry_terminal node 12954726938): hull at (-82.0, -194.5), yaw = 108°, gangway onto (-83.8, -200.7)!
        CreateDorimarExcursionBoat(espigonRoot.transform, new Vector3(-82.0f, 0.22f, -194.5f), 108f, mats);
    }

    private static void BuildClosedPerimeterFences(Transform parent, Dictionary<string, Material> mats)
    {
        var perim = new GameObject("Port_De_Salou_Closed_Perimeter_Fences");
        perim.transform.SetParent(parent);

        // Exact audited 22-vertex closed perimeter boundary from salou_geo_anchors.json!
        Vector3[] eastSeaFence =
        {
            new Vector3(47.0f, LandY, -74.0f),
            new Vector3(54.5f, LandY, -125.0f),
            new Vector3(63.5f, LandY, -188.0f),
            new Vector3(62.0f, LandY, -212.0f)
        };
        CreateEspigonStoneAndSlatFence(perim.transform, "Perimeter_East_Seaward_Fence", eastSeaFence, mats);

        Vector3[] eastAccessFence =
        {
            new Vector3(28.6f, LandY, 7.8f),
            new Vector3(33.5f, LandY, -18.0f),
            new Vector3(38.5f, LandY, -50.0f),
            new Vector3(47.0f, LandY, -74.0f)
        };
        CreateHarborRailingFence(perim.transform, "Perimeter_East_Security_Fence", eastAccessFence, 2.35f, mats["darkMetal"], mats["white"]);
        CreatePerimeterSecurityGate(perim.transform, "Perimeter_East_Pedestrian_Gate", new Vector3(28.6f, LandY, 7.8f), -75f, 4.0f, mats);

        // Historic North Vehicle Lift-Gate at exact audited (14.9, 45.7) + inner combat choke gate at (22.0, 6.2)!
        CreatePerimeterSecurityGate(perim.transform, "Perimeter_North_Historic_LiftGate", new Vector3(14.9f, LandY, 45.7f), 10f, 13.5f, mats);
        CreateHarborRailingFence(perim.transform, "Perimeter_NE_Connector", new[] { new Vector3(14.9f, LandY, 45.7f), new Vector3(28.6f, LandY, 7.8f) }, 2.2f, mats["darkMetal"], mats["white"]);
        CreatePerimeterSecurityGate(perim.transform, "Perimeter_Inner_Arena_AccessGate", new Vector3(22.0f, LandY, 6.2f), 12f, 13.0f, mats);

        // West perimeter wall & beach security fence (vertices 22..17)
        Vector3[] westPerimeter =
        {
            new Vector3(14.9f, LandY, 45.7f),
            new Vector3(-28.0f, LandY, 45.0f),
            new Vector3(-34.0f, LandY, 22.0f),
            new Vector3(-36.1f, LandY, -29.4f),
            new Vector3(-43.0f, LandY, -56.0f),
            new Vector3(-48.5f, LandY, -74.2f),
            new Vector3(-60.6f, LandY, -110.7f)
        };
        CreateHarborRailingFence(perim.transform, "Perimeter_West_Security_Fence", westPerimeter, 2.35f, mats["darkMetal"], mats["white"]);
        CreatePerimeterSecurityGate(perim.transform, "Perimeter_West_Beach_Gate", new Vector3(-43.0f, LandY, -56.0f), -72f, 7.5f, mats);

        // West breakwater tip Mirador de la Bocana guard rail (vertices 12..14)
        Vector3[] westTipFence =
        {
            new Vector3(-108.0f, LandY, -205.5f),
            new Vector3(-132.0f, LandY, -197.0f),
            new Vector3(-125.0f, LandY, -186.0f)
        };
        CreateHarborRailingFence(perim.transform, "Perimeter_WestTip_GuardRail", westTipFence, 1.35f, mats["darkMetal"], mats["white"]);
    }

    private static void BuildWaypointsSpawnsAndRift(Transform parent, Dictionary<string, Material> mats)
    {
        // 1. DEFENSE TARGET (RIFT) = LA TERRASSA DEL NAUTIC (open stone plaza between round swimming pool & café tables!)
        CreateRiftPortal(parent, "Rift_Terraza_Nautic", new Vector3(-2.5f, LandY + 0.35f, -41.5f), mats);

        // 2. SINGLE ACTIVE ENEMY SPAWN FOR NOW (polygon-verified dry concrete berth at (-83.5, -203.2), 4.10m from water!)
        Vector3 mainSpawnPos = new Vector3(-83.5f, LandY + 0.05f, -203.2f);
        CreateSpawnMarker(parent, "Spawn_Gasolinera_Dorimar", mainSpawnPos, 18f, "SPAWN: DORIMAR / GASOLINERA", mats);

        // Zero-visual transform aliases so GameplayTestSetup links cleanly without duplicating visual spawn markers!
        var aliasGas = new GameObject("Spawn_Gasolinera");
        aliasGas.transform.SetParent(parent);
        aliasGas.transform.position = mainSpawnPos;
        var aliasDor = new GameObject("Spawn_Barco_Dorimar");
        aliasDor.transform.SetParent(parent);
        aliasDor.transform.position = mainSpawnPos;

        // 3. POLYGON-VERIFIED WALKABLE ROUTE: DORIMAR / GASOLINERA -> ESPIGON -> BOAT CRANE -> EAST QUAY -> EAST ACCESS ROAD -> REAL EAST LATERAL ENTRANCE OF LA TERRASSA DEL NAUTIC -> RIFT!
        // Audited every 0.5m against SalouPortLandmass & Round Pool: 0 water crossings (global min 4.10m), 0 pool clipping, 0 obstacle hits!
        Vector3[] mainLane =
        {
            new Vector3(-83.5f, LandY, -203.2f), // WP 0: DORIMAR boarding gangway / Gasolinera berth (4.10m clearance)
            new Vector3(-64.0f, LandY, -209.8f), // WP 1: West Espigon quay road
            new Vector3(-30.0f, LandY, -214.0f), // WP 2: West-Central Espigon lane
            new Vector3( 10.0f, LandY, -214.2f), // WP 3: East-Central Espigon lane
            new Vector3( 34.5f, LandY, -211.2f), // WP 4: Approaching Central Reservas
            new Vector3( 47.5f, LandY, -208.2f), // WP 5: In front of Rent a Boat (49.8, -212.2)
            new Vector3( 53.5f, LandY, -203.5f), // WP 6: Turning past pink/blue Nautica Roger (58.8, -204.5)
            new Vector3( 56.4f, LandY, -194.0f), // WP 7: Passing cleanly landward of Boat Crane (50.5, -195.5)
            new Vector3( 55.6f, LandY, -172.0f), // WP 8: South East Quay centerline
            new Vector3( 49.8f, LandY, -138.0f), // WP 9: Mid East Quay centerline
            new Vector3( 43.5f, LandY, -104.0f), // WP 10: North East Quay centerline
            new Vector3( 38.4f, LandY,  -75.5f), // WP 11: Passing cleanly landward of NE Slipway (31.8, -74.5)
            new Vector3( 32.0f, LandY,  -64.5f), // WP 12: Harbor entrance plaza
            new Vector3( 29.6f, LandY,  -54.0f), // WP 13: East Access Road approach (between Stone Wall & Control Booth)
            new Vector3( 29.4f, LandY,  -45.0f), // WP 14: East Access Road past the 5 Waving Flags
            new Vector3( 28.0f, LandY,  -38.2f), // WP 15: Turning West toward Real East Lateral Entrance of La Terrassa!
            new Vector3( 20.0f, LandY + 0.35f, -38.2f), // WP 16: Crossing Real East Lateral Steps of La Terrassa del Nautic
            new Vector3( 16.5f, LandY + 0.35f, -35.8f), // WP 17: North-East terrace walkway
            new Vector3(  9.5f, LandY + 0.35f, -35.2f), // WP 18: Cleanly north of Round Swimming Pool (10.5, -43.5)
            new Vector3(  3.0f, LandY + 0.35f, -36.8f), // WP 19: Entering central dining plaza
            new Vector3( -2.5f, LandY + 0.35f, -41.5f)  // WP 20: Rift: La Terrassa del Nautic!
        };
        CreateLaneWaypoints(parent, "Lane_Espigon", mainLane);
        CreateLaneWaypoints(parent, "Lane_Dorimar", mainLane);
    }

    private static void BuildPalmsAndProps(Transform parent, Dictionary<string, Material> mats)
    {
        // 1. MEDITERRANEAN PALMS (strictly outside the Ø46.5m Club Nautic circular drum R=28.5m & north podium!)
        Vector3[] palmCoords =
        {
            new Vector3(-36f, LandY, -44f), new Vector3(-33f, LandY, -34f),
            new Vector3(-34f, LandY, -16f), new Vector3(-34f, LandY, 12f),
            new Vector3(24.5f, LandY, -28f), new Vector3(26.5f, LandY, -14f),
            new Vector3(27.5f, LandY, -2f),  new Vector3(28.5f, LandY, 12f),
            new Vector3(29.0f, LandY, 26f),  new Vector3(31.0f, LandY, 42f),
            new Vector3(36.5f, LandY, -28f), new Vector3(37.5f, LandY, -12f),
            new Vector3(39.0f, LandY, 6f),   new Vector3(44.0f, LandY, 24f),
            new Vector3(10.0f, LandY, 72f),  new Vector3(22.0f, LandY, 76f),
            new Vector3(-8.0f, LandY, 68f),  new Vector3(-22.0f, LandY, 64f),
            new Vector3(44.0f, LandY, -54f), new Vector3(48.0f, LandY, -38f),
        };
        string[] palmFbxs =
        {
            $"{ImportsDir}/Nature/tree_palmDetailedTall.fbx",
            $"{ImportsDir}/Nature/tree_palmTall.fbx",
            $"{ImportsDir}/Nature/tree_palmBend.fbx",
            $"{ImportsDir}/Nature/tree_palmDetailedShort.fbx"
        };
        Vector2 clubDrumCenter = new Vector2(-3.7f, -11.0f);
        for (int i = 0; i < palmCoords.Length; i++)
        {
            Vector3 pc = palmCoords[i];
            // Mathematical guarantee: NEVER spawn a palm inside Club Nautic circular drum or north podium!
            if (Vector2.Distance(new Vector2(pc.x, pc.z), clubDrumCenter) < 28.0f) continue;
            if (pc.x > -29f && pc.x < 21f && pc.z > 6f && pc.z < 48f) continue;

            float h = 6.8f + (i % 3) * 1.45f;
            float yaw = i * 39f;
            var pGo = TrySpawnKenneyModel(palmFbxs[i % palmFbxs.Length], parent, $"PalmTree_{i + 1}", pc, yaw, h, LandY, null, mats, true);
            if (pGo == null)
            {
                CreateStylizedPalm(parent, $"PalmTree_{i + 1}", pc, h, yaw, mats);
            }
        }

        // 2. HARBOR STREET LAMPS & MOORING BOLLARDS along the curved North Pier Promenade
        Vector3[] pierEdgePts =
        {
            new Vector3(-35f, LandY, -64.4f),
            new Vector3(-25f, LandY, -63.8f),
            new Vector3(-14f, LandY, -63.5f),
            new Vector3(-3f, LandY, -64.1f),
            new Vector3(8f, LandY, -65.4f),
            new Vector3(19f, LandY, -67.8f),
            new Vector3(29f, LandY, -70.4f)
        };
        for (int i = 0; i < pierEdgePts.Length; i++)
        {
            CreateMooringBollard(parent, $"NorthPier_Bollard_{i + 1}", pierEdgePts[i], mats);
            if (i % 2 == 0)
            {
                // Lamp arm extends along +Z: yaw = 0° points NORTH straight over the curved North Pier promenade!
                CreateHarborStreetLamp(parent, $"NorthPier_StreetLamp_{i + 1}", pierEdgePts[i] + new Vector3(0f, 0f, 1.35f), 0f, mats);
            }
        }

        // 3. AUDITED YELLOW VAN BAY (x=24.5..27.5) & EAST ANGLED CAR BAYS (x=31.5..36.5) inside the 14.5m East Access Road!
        var parkingMarks = new GameObject("AccessRoad_Parking_Lines");
        parkingMarks.transform.SetParent(parent);
        CreateBoxSegment(parkingMarks.transform, "YellowLine_VanBay_Outer",
            new Vector3(26.8f, LandY + 0.07f, -40.0f), new Vector3(28.5f, LandY + 0.07f, -12.0f), 0.16f, 0.02f, mats["paintYellow"]);
        for (int s = 0; s < 5; s++)
        {
            float t = s / 4f;
            Vector3 pA = Vector3.Lerp(new Vector3(23.5f, LandY + 0.07f, -39.5f), new Vector3(25.2f, LandY + 0.07f, -12.5f), t);
            Vector3 pB = pA + new Vector3(3.4f, 0f, -0.5f);
            CreateBoxSegment(parkingMarks.transform, $"YellowLine_VanBay_Tick_{s}", pA, pB, 0.15f, 0.02f, mats["paintYellow"]);
        }

        for (int c = 0; c < 6; c++)
        {
            float t = c / 5f;
            Vector3 pA = Vector3.Lerp(new Vector3(31.8f, LandY + 0.07f, -40.0f), new Vector3(30.2f, LandY + 0.07f, -14.0f), t);
            Vector3 pB = pA + new Vector3(4.6f, 0f, -1.4f);
            CreateBoxSegment(parkingMarks.transform, $"WhiteLine_CarBay_{c}", pA, pB, 0.14f, 0.02f, mats["paintWhite"]);
        }

        // 4. HARBOR VEHICLES aligned cleanly inside the audited East Access Road parking bays (clear of Real East Lateral Entrance at z = -38.2)!
        SpawnVehicle(parent, "Harbor_Van_1", $"{ImportsDir}/Cars/van.fbx", new Vector3(25.6f, LandY, -32.8f), 10f, true, mats["vanWhite"], mats);
        SpawnVehicle(parent, "Harbor_Flatbed_Van", $"{ImportsDir}/Cars/delivery-flat.fbx", new Vector3(26.2f, LandY, -26.5f), 10f, true, mats["vanWhite"], mats);
        SpawnVehicle(parent, "Harbor_Van_2", $"{ImportsDir}/Cars/delivery.fbx", new Vector3(26.9f, LandY, -18.5f), 10f, true, mats["vanWhite"], mats);

        SpawnVehicle(parent, "Parked_Car_1", $"{ImportsDir}/Cars/suv.fbx", new Vector3(33.8f, LandY, -36.8f), -74f, false, mats["carBlue"], mats);
        SpawnVehicle(parent, "Parked_Car_2", $"{ImportsDir}/Cars/sedan.fbx", new Vector3(33.5f, LandY, -31.8f), -74f, false, mats["boatRed"], mats);
        SpawnVehicle(parent, "Parked_Car_3", $"{ImportsDir}/Cars/hatchback-sports.fbx", new Vector3(33.2f, LandY, -26.8f), -74f, false, mats["vanWhite"], mats);
        SpawnVehicle(parent, "Parked_Car_4", $"{ImportsDir}/Cars/sedan-sports.fbx", new Vector3(32.8f, LandY, -21.8f), -74f, false, mats["carBlue"], mats);

        // 5. RICH MEDITERRANEAN NAUTICAL & PROMENADE PROPS (Marina Pedestals, Lifebuoy Posts, Benches, Bins, Olive Planters, Cleats, Coiled Ropes & CC0 Drains/Manholes!)
        BuildNauticalAndPromenadeProps(parent, mats);
    }

    private static Camera BuildCameras(Transform parent)
    {
        // 1. Main Camera: Matches Google Street View photo showing Marina + Oficina Jet Ski Tours (left), Port de Salou sign + bicycle + 5 flags + Club Nautic Ø46.5m drum (center), Access Road + Control Booth + Hotel Planas (right)!
        var mainGo = new GameObject("Main Camera");
        mainGo.tag = "MainCamera";
        mainGo.transform.SetParent(parent);
        mainGo.transform.position = new Vector3(26.2f, LandY + 3.2f, -71.5f);
        mainGo.transform.LookAt(new Vector3(11.5f, LandY + 3.8f, -34.0f));
        var mainCam = mainGo.AddComponent<Camera>();
        mainCam.fieldOfView = 66f;
        mainCam.farClipPlane = 1000f;
        mainCam.clearFlags = CameraClearFlags.SolidColor;
        mainCam.backgroundColor = new Color(0.42f, 0.72f, 0.96f);
        mainGo.AddComponent<AudioListener>();

        // 2. Top-Down Google Maps Overview Camera
        var topGo = new GameObject("Cam_TopDown_GoogleMaps");
        topGo.transform.SetParent(parent);
        topGo.transform.position = new Vector3(5f, 260f, -85f);
        topGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        var topCam = topGo.AddComponent<Camera>();
        topCam.fieldOfView = 58f;
        topCam.farClipPlane = 1000f;
        topCam.clearFlags = CameraClearFlags.SolidColor;
        topCam.backgroundColor = new Color(0.06f, 0.50f, 0.64f);
        topCam.enabled = false;

        // 3. Elevated 3/4 Gameplay Killbox Overview Camera
        var playGo = new GameObject("Cam_Gameplay_Overview");
        playGo.transform.SetParent(parent);
        playGo.transform.position = new Vector3(38f, 28f, -94f);
        playGo.transform.LookAt(new Vector3(-2f, LandY + 2f, -15f));
        var playCam = playGo.AddComponent<Camera>();
        playCam.fieldOfView = 52f;
        playCam.farClipPlane = 1000f;
        playCam.clearFlags = CameraClearFlags.SolidColor;
        playCam.backgroundColor = new Color(0.42f, 0.72f, 0.96f);
        playCam.enabled = false;

        // 4. Southern Espigon & Boat Crane Showcase Camera
        var espGo = new GameObject("Cam_Espigon_Overview");
        espGo.transform.SetParent(parent);
        espGo.transform.position = new Vector3(66f, 22f, -162f);
        espGo.transform.LookAt(new Vector3(-18f, LandY + 2f, -206f));
        var espCam = espGo.AddComponent<Camera>();
        espCam.fieldOfView = 56f;
        espCam.farClipPlane = 1000f;
        espCam.clearFlags = CameraClearFlags.SolidColor;
        espCam.backgroundColor = new Color(0.42f, 0.72f, 0.96f);
        espCam.enabled = false;

        // 5. Dedicated Verification Camera: Boat Crane + Pink Nautica Roger + Rent a Boat + Central Reservas + Espigon Yachts!
        var craneGo = new GameObject("Cam_BoatCrane_RentABoat");
        craneGo.transform.SetParent(parent);
        craneGo.transform.position = new Vector3(39.5f, LandY + 4.4f, -187.5f);
        craneGo.transform.LookAt(new Vector3(51.5f, LandY + 2.1f, -207.5f));
        var craneCam = craneGo.AddComponent<Camera>();
        craneCam.fieldOfView = 58f;
        craneCam.farClipPlane = 1000f;
        craneCam.clearFlags = CameraClearFlags.SolidColor;
        craneCam.backgroundColor = new Color(0.42f, 0.72f, 0.96f);
        craneCam.enabled = false;

        // 6. Dedicated Verification Camera: Real Photo-Rectified Hotel Planas Facade + Courtyard Pool + Club Nautic Foreground!
        var hpGo = new GameObject("Cam_HotelPlanas_RealFacade");
        hpGo.transform.SetParent(parent);
        hpGo.transform.position = new Vector3(28.0f, LandY + 13.5f, 36.0f);
        hpGo.transform.LookAt(new Vector3(19.5f, LandY + 10.5f, 92.3f));
        var hpCam = hpGo.AddComponent<Camera>();
        hpCam.fieldOfView = 46f;
        hpCam.farClipPlane = 1000f;
        hpCam.clearFlags = CameraClearFlags.SolidColor;
        hpCam.backgroundColor = new Color(0.42f, 0.72f, 0.96f);
        hpCam.enabled = false;

        return mainCam;
    }

    private static void TryRenderPreviewScreenshots(Transform camRoot)
    {
        try
        {
            string outDir = @"C:\Users\javie\Desktop\Orcos 4\Concept Art";
            if (!Directory.Exists(outDir)) Directory.CreateDirectory(outDir);

            // Always render exclusively into an explicit RenderTexture (avoids Unity 6 URP BlitFinalToBackBuffer error!)
            RenderCamToPng(camRoot.Find("Main Camera")?.GetComponent<Camera>(), Path.Combine(outDir, "07_unity6_port_de_salou_streetview.png"), 1280, 720);
            RenderCamToPng(camRoot.Find("Cam_Gameplay_Overview")?.GetComponent<Camera>(), Path.Combine(outDir, "08_unity6_port_de_salou_3d_overview.png"), 1280, 720);
            RenderCamToPng(camRoot.Find("Cam_TopDown_GoogleMaps")?.GetComponent<Camera>(), Path.Combine(outDir, "09_unity6_port_de_salou_topdown.png"), 1280, 720);
            RenderCamToPng(camRoot.Find("Cam_Espigon_Overview")?.GetComponent<Camera>(), Path.Combine(outDir, "15_unity6_port_espigon_overview.png"), 1280, 720);
            RenderCamToPng(camRoot.Find("Cam_BoatCrane_RentABoat")?.GetComponent<Camera>(), Path.Combine(outDir, "26_unity6_crane_rentaboat_closeup.png"), 1280, 720);
            RenderCamToPng(camRoot.Find("Cam_HotelPlanas_RealFacade")?.GetComponent<Camera>(), Path.Combine(outDir, "31_unity6_hotel_planas_real_texture.png"), 1280, 720);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[SalouPortBuilder] Preview screenshot skipped: {ex.Message}");
        }
    }

    private static void RenderCamToPng(Camera cam, string filePath, int width, int height)
    {
        if (cam == null) return;
        bool prev = cam.enabled;
        cam.enabled = true;
        var rt = new RenderTexture(width, height, 24);
        cam.targetTexture = rt;
        cam.Render();
        cam.Render();
        var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
        RenderTexture.active = rt;
        tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        tex.Apply();
        cam.targetTexture = null;
        RenderTexture.active = null;
        UnityEngine.Object.DestroyImmediate(rt);
        File.WriteAllBytes(filePath, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
        cam.enabled = prev;
        Debug.Log($"[SalouPortBuilder] Rendered {filePath}");
    }

    // ==================== KENNEY CC0 MODEL SPAWNER + URP MATERIAL REMAPPER ====================

    private static GameObject TrySpawnKenneyModel(
        string assetPath,
        Transform parent,
        string name,
        Vector3 pos,
        float yaw,
        float targetHeight,
        float groundY,
        Material overrideMat,
        Dictionary<string, Material> mats,
        bool remapNatureMats = false)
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

        // Remap every material to clean URP Lit materials (zero pink Standard shader materials!)
        foreach (var r in renderers)
        {
            var srcMats = r.sharedMaterials;
            var dstMats = new Material[srcMats.Length];
            for (int m = 0; m < srcMats.Length; m++)
            {
                if (remapNatureMats)
                {
                    string mName = (srcMats[m] != null ? srcMats[m].name : "").ToLowerInvariant();
                    if (mName.Contains("bark") || mName.Contains("wood")) dstMats[m] = mats["trunk"];
                    else if (mName.Contains("red")) dstMats[m] = mats["boatRed"];
                    else if (mName.Contains("yellow")) dstMats[m] = mats["yellow"];
                    else if (mName.Contains("grass")) dstMats[m] = mats["leafBright"];
                    else dstMats[m] = mats["leaf"];
                }
                else if (overrideMat != null)
                {
                    dstMats[m] = overrideMat;
                }
                else
                {
                    dstMats[m] = mats["white"];
                }
            }
            r.sharedMaterials = dstMats;
        }

        // Dynamically measure world bounds and normalize cleanly to targetHeight & groundY
        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);

        if (b.size.y > 0.0001f)
        {
            float scale = targetHeight / b.size.y;
            instance.transform.localScale = Vector3.one * scale;
            // Recompute bounds after scaling and snap bottom cleanly onto groundY
            Bounds b2 = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b2.Encapsulate(renderers[i].bounds);
            Vector3 shift = new Vector3(pos.x - b2.center.x, groundY - b2.min.y, pos.z - b2.center.z);
            instance.transform.position += shift;
        }

        return instance;
    }

    private static void SpawnVehicle(Transform parent, string name, string fbxPath, Vector3 pos, float yaw, bool isVan, Material fallbackBodyMat, Dictionary<string, Material> mats)
    {
        float targetH = isVan ? 2.05f : 1.52f;
        var spawned = TrySpawnKenneyModel(fbxPath, parent, name, pos, yaw, targetH, LandY + 0.06f, mats["kenneyCars"], mats);
        if (spawned == null)
        {
            CreateStylizedVehicle(parent, name, pos, yaw, isVan, fallbackBodyMat, mats);
            return;
        }

        // Add tight local-space solid BoxCollider so player & enemies collide cleanly with every parked vehicle!
        AddTightLocalBoxCollider(spawned);
    }

    private static void AddTightLocalBoxCollider(GameObject root)
    {
        if (root == null) return;
        foreach (var existingCol in root.GetComponentsInChildren<Collider>(true))
        {
            UnityEngine.Object.DestroyImmediate(existingCol);
        }

        var filters = root.GetComponentsInChildren<MeshFilter>(true);
        if (filters.Length == 0) return;

        bool hasBounds = false;
        Vector3 minLocal = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        Vector3 maxLocal = new Vector3(float.MinValue, float.MinValue, float.MinValue);

        foreach (var mf in filters)
        {
            if (mf.sharedMesh == null) continue;
            Bounds mb = mf.sharedMesh.bounds;
            Vector3 c = mb.center;
            Vector3 e = mb.extents;
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sy = -1; sy <= 1; sy += 2)
            for (int sz = -1; sz <= 1; sz += 2)
            {
                Vector3 cornerWorld = mf.transform.TransformPoint(new Vector3(c.x + sx * e.x, c.y + sy * e.y, c.z + sz * e.z));
                Vector3 cornerLocal = root.transform.InverseTransformPoint(cornerWorld);
                minLocal = Vector3.Min(minLocal, cornerLocal);
                maxLocal = Vector3.Max(maxLocal, cornerLocal);
                hasBounds = true;
            }
        }

        if (!hasBounds) return;
        var bc = root.AddComponent<BoxCollider>();
        bc.center = 0.5f * (minLocal + maxLocal);
        bc.size = maxLocal - minLocal;
    }

    private static GameObject TrySpawnNauticalFbx(
        string assetPath,
        Transform parent,
        string name,
        Vector3 pos,
        float yaw,
        float scaleFactor,
        float baseY,
        Material accentMat,
        Dictionary<string, Material> mats,
        float pitchDeg = 0f)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
        if (prefab == null) return null;

        var instance = PrefabUtility.InstantiatePrefab(prefab, parent) as GameObject;
        if (instance == null) instance = UnityEngine.Object.Instantiate(prefab, parent);
        instance.name = name;
        instance.transform.position = new Vector3(pos.x, baseY, pos.z);
        instance.transform.rotation = Quaternion.Euler(pitchDeg, yaw, 0f);
        instance.transform.localScale = Vector3.one * scaleFactor;

        var renderers = instance.GetComponentsInChildren<MeshRenderer>(true);
        if (renderers.Length == 0)
        {
            UnityEngine.Object.DestroyImmediate(instance);
            return null;
        }

        foreach (var r in renderers)
        {
            var srcMats = r.sharedMaterials;
            var dstMats = new Material[srcMats.Length];
            for (int m = 0; m < srcMats.Length; m++)
            {
                string mn = (srcMats[m] != null ? srcMats[m].name : "").ToLowerInvariant();
                if (mn.Contains("cabincruiser")) dstMats[m] = mats["boatTexCruiser"];
                else if (mn.Contains("fishingtrawler")) dstMats[m] = mats["boatTexTrawler"];
                else if (mn.Contains("modernsailboat")) dstMats[m] = mats["boatTexSailboat"];
                else if (mn.Contains("accent")) dstMats[m] = accentMat ?? mats["boatBlue"];
                else if (mn.Contains("glass") || mn.Contains("window")) dstMats[m] = mats["glass"];
                else if (mn.Contains("teak") || mn.Contains("wood")) dstMats[m] = mats["wood"];
                else if (mn.Contains("chrome") || mn.Contains("metal")) dstMats[m] = mats["metal"];
                else if (mn.Contains("dark") || mn.Contains("seat") || mn.Contains("black")) dstMats[m] = mats["darkMetal"];
                else if (mn.Contains("canvas") || mn.Contains("sail")) dstMats[m] = mats["canvasCream"];
                else if (mn.Contains("dorimarblue")) dstMats[m] = mats["boatBlue"];
                else if (mn.Contains("dorimaryellow")) dstMats[m] = mats["yellow"];
                else dstMats[m] = mats["white"];
            }
            r.sharedMaterials = dstMats;
        }

        // Snap bottom of bounding box cleanly onto baseY (waterline or dock/cradle top!)
        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
        Vector3 shift = new Vector3(pos.x - b.center.x, baseY - b.min.y, pos.z - b.center.z);
        instance.transform.position += shift;

        return instance;
    }

    // ==================== ARCHITECTURAL & PROP HELPERS ====================

    private static GameObject CreatePart(Transform parent, string name, PrimitiveType type, Vector3 localPos, Vector3 localScale, Material mat, Vector3? localEuler = null)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = localEuler.HasValue ? Quaternion.Euler(localEuler.Value) : Quaternion.identity;
        go.transform.localScale = localScale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    private static void CreateBoxSegment(Transform parent, string name, Vector3 a, Vector3 b, float width, float height, Material mat)
    {
        float len = Vector3.Distance(a, b);
        if (len < 0.05f) return;
        var seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
        seg.name = name;
        seg.transform.SetParent(parent);
        seg.transform.position = (a + b) * 0.5f;
        seg.transform.rotation = Quaternion.LookRotation((b - a).normalized, Vector3.up);
        seg.transform.localScale = new Vector3(width, height, len);
        seg.GetComponent<Renderer>().sharedMaterial = mat;
    }

    private static void CreateHarborRailingFence(Transform parent, string name, Vector3[] points, float height, Material postMat, Material railMat)
    {
        var root = new GameObject(name);
        root.transform.SetParent(parent);
        bool opaqueEnclosure = height >= 1.8f;

        for (int i = 0; i < points.Length - 1; i++)
        {
            Vector3 a = points[i];
            Vector3 b = points[i + 1];
            float len = Vector3.Distance(a, b);
            if (len < 0.2f) continue;

            Vector3 dir = (b - a).normalized;
            Quaternion rot = Quaternion.LookRotation(dir, Vector3.up);

            if (opaqueEnclosure)
            {
                // OPAQUE Club Nautic & Port de Salou perimeter enclosure: solid 0.95m concrete/stucco lower wall + opaque louvered privacy screening up to full height + crisp architectural piers!
                float wallH = 0.95f;
                CreateBoxSegment(root.transform, $"Fence_SolidBaseWall_{i}", a + Vector3.up * (wallH * 0.5f), b + Vector3.up * (wallH * 0.5f), 0.34f, wallH, railMat);
                CreateBoxSegment(root.transform, $"Fence_BaseWallCoping_{i}", a + Vector3.up * (wallH + 0.04f), b + Vector3.up * (wallH + 0.04f), 0.40f, 0.09f, railMat);

                // Opaque upper privacy screen panel (horizontal slatted infill reading cleanly solid from outside!)
                float screenH = Mathf.Max(0.4f, height - wallH - 0.10f);
                CreateBoxSegment(root.transform, $"Fence_OpaqueScreenCore_{i}", a + Vector3.up * (wallH + 0.08f + screenH * 0.5f), b + Vector3.up * (wallH + 0.08f + screenH * 0.5f), 0.16f, screenH * 0.94f, postMat);

                // Crisp horizontal white architectural louver bands across the opaque screen
                for (int band = 0; band < 4; band++)
                {
                    float by = Mathf.Lerp(wallH + 0.22f, height - 0.16f, band / 3f);
                    CreateBoxSegment(root.transform, $"Fence_LouverBand_{i}_{band}", a + Vector3.up * by, b + Vector3.up * by, 0.20f, 0.11f, railMat);
                }

                // Sturdy white architectural square piers every 3.6m + top cap rail
                int spans = Mathf.Max(2, Mathf.RoundToInt(len / 3.6f));
                for (int k = 0; k <= spans; k++)
                {
                    Vector3 p = Vector3.Lerp(a, b, k / (float)spans);
                    var pier = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    pier.name = $"Pier_{i}_{k}";
                    pier.transform.SetParent(root.transform);
                    pier.transform.position = p + Vector3.up * (height * 0.52f);
                    pier.transform.rotation = rot;
                    pier.transform.localScale = new Vector3(0.38f, height + 0.08f, 0.38f);
                    pier.GetComponent<Renderer>().sharedMaterial = railMat;
                }
                CreateBoxSegment(root.transform, $"TopCap_{i}", a + Vector3.up * (height + 0.04f), b + Vector3.up * (height + 0.04f), 0.26f, 0.10f, railMat);
            }
            else
            {
                // Low sea-view guard rail (WestTip Mirador de la Bocana)
                float curbH = Mathf.Min(0.42f, height * 0.34f);
                CreateBoxSegment(root.transform, $"Fence_ConcreteCurb_{i}", a + Vector3.up * (curbH * 0.5f), b + Vector3.up * (curbH * 0.5f), 0.26f, curbH, railMat);
                int spans = Mathf.Max(2, Mathf.RoundToInt(len / 3.4f));
                for (int k = 0; k <= spans; k++)
                {
                    Vector3 p = Vector3.Lerp(a, b, k / (float)spans);
                    var post = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    post.name = $"Post_{i}_{k}";
                    post.transform.SetParent(root.transform);
                    post.transform.position = p + Vector3.up * (curbH + (height - curbH) * 0.5f);
                    post.transform.rotation = rot;
                    post.transform.localScale = new Vector3(0.11f, height - curbH, 0.11f);
                    post.GetComponent<Renderer>().sharedMaterial = postMat;
                }
                CreateBoxSegment(root.transform, $"TopRail_{i}", a + Vector3.up * height, b + Vector3.up * height, 0.12f, 0.08f, railMat);
                CreateBoxSegment(root.transform, $"MidRail_{i}", a + Vector3.up * Mathf.Lerp(curbH, height, 0.52f), b + Vector3.up * Mathf.Lerp(curbH, height, 0.52f), 0.06f, 0.05f, postMat);
            }
        }
    }

    private static void CreateWoodenPergola(Transform parent, string name, Vector3 pos, float yaw, float lengthX, float depthZ, float height, Dictionary<string, Material> mats)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        int bays = 4;
        for (int i = 0; i <= bays; i++)
        {
            float x = Mathf.Lerp(-lengthX * 0.5f, lengthX * 0.5f, i / (float)bays);
            CreatePart(go.transform, $"Post_F_{i}", PrimitiveType.Cube, new Vector3(x, height * 0.5f, -depthZ * 0.45f), new Vector3(0.22f, height, 0.22f), mats["pergolaWood"]);
            CreatePart(go.transform, $"Post_B_{i}", PrimitiveType.Cube, new Vector3(x, height * 0.5f, depthZ * 0.45f), new Vector3(0.22f, height, 0.22f), mats["pergolaWood"]);
            CreatePart(go.transform, $"CrossBeam_{i}", PrimitiveType.Cube, new Vector3(x, height + 0.14f, 0f), new Vector3(0.20f, 0.24f, depthZ + 0.8f), mats["pergolaWood"]);
        }

        // Longitudinal beams
        CreatePart(go.transform, "MainBeam_F", PrimitiveType.Cube, new Vector3(0f, height - 0.05f, -depthZ * 0.45f), new Vector3(lengthX + 0.8f, 0.24f, 0.22f), mats["pergolaWood"]);
        CreatePart(go.transform, "MainBeam_B", PrimitiveType.Cube, new Vector3(0f, height - 0.05f, depthZ * 0.45f), new Vector3(lengthX + 0.8f, 0.24f, 0.22f), mats["pergolaWood"]);

        // Overhead shade slats
        int slats = 18;
        for (int s = 0; s <= slats; s++)
        {
            float x = Mathf.Lerp(-lengthX * 0.52f, lengthX * 0.52f, s / (float)slats);
            CreatePart(go.transform, $"Slat_{s}", PrimitiveType.Cube, new Vector3(x, height + 0.29f, 0f), new Vector3(0.11f, 0.09f, depthZ + 0.5f), mats["wood"]);
        }
    }

    private static void CreateCafeSet(Transform parent, string name, Vector3 pos, bool withUmbrella, Dictionary<string, Material> mats)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent);
        go.transform.position = pos;

        // Square white-top café table on black pedestal base + 4 silver metallic chairs (matching real La Terrassa del Nautic photos!)
        CreatePart(go.transform, "Table_Base", PrimitiveType.Cube, new Vector3(0f, 0.04f, 0f), new Vector3(0.56f, 0.06f, 0.56f), mats["darkMetal"]);
        CreatePart(go.transform, "Table_Leg", PrimitiveType.Cube, new Vector3(0f, 0.39f, 0f), new Vector3(0.11f, 0.72f, 0.11f), mats["darkMetal"]);
        CreatePart(go.transform, "Table_Top", PrimitiveType.Cube, new Vector3(0f, 0.77f, 0f), new Vector3(1.22f, 0.06f, 1.22f), mats["white"]);

        for (int c = 0; c < 4; c++)
        {
            float angle = c * 90f;
            float rad = angle * Mathf.Deg2Rad;
            Vector3 cPos = new Vector3(Mathf.Sin(rad) * 0.90f, 0f, Mathf.Cos(rad) * 0.90f);
            CreateCafeChair(go.transform, $"Chair_{c + 1}", cPos, angle + 180f, mats["metal"]);
        }

        if (withUmbrella)
        {
            // Large square Mediterranean cream café parasol (matching Photo #2 & #3!)
            CreatePart(go.transform, "Parasol_Pole", PrimitiveType.Cylinder, new Vector3(0f, 1.60f, 0f), new Vector3(0.08f, 1.60f, 0.08f), mats["metal"]);
            CreatePart(go.transform, "Parasol_Canopy", PrimitiveType.Cube, new Vector3(0f, 3.05f, 0f), new Vector3(3.8f, 0.16f, 3.8f), mats["canvasCream"]);
            CreatePart(go.transform, "Parasol_Peak", PrimitiveType.Cube, new Vector3(0f, 3.24f, 0f), new Vector3(2.3f, 0.22f, 2.3f), mats["canvasCream"]);
            CreatePart(go.transform, "Parasol_Finial", PrimitiveType.Sphere, new Vector3(0f, 3.42f, 0f), new Vector3(0.16f, 0.16f, 0.16f), mats["white"]);
        }
    }

    private static void CreateHedgeAndVerticalBarFence(Transform parent, string name, Vector3[] points, float height, Dictionary<string, Material> mats)
    {
        var root = new GameObject(name);
        root.transform.SetParent(parent);

        for (int i = 0; i < points.Length - 1; i++)
        {
            Vector3 a = points[i];
            Vector3 b = points[i + 1];
            float len = Vector3.Distance(a, b);
            if (len < 0.2f) continue;
            Vector3 dir = (b - a).normalized;
            Quaternion rot = Quaternion.LookRotation(dir, Vector3.up);

            // OPAQUE CLUB NAUTIC TERRACE ENCLOSURE:
            // 1. Continuous solid white/stone lower plinth wall (H = 0.78m, thick = 0.34m) + coping cap
            CreateBoxSegment(root.transform, $"Terrace_StonePlinth_{i}", a + Vector3.up * 0.39f, b + Vector3.up * 0.39f, 0.34f, 0.78f, mats["white"]);
            CreateBoxSegment(root.transform, $"Terrace_PlinthCap_{i}", a + Vector3.up * 0.80f, b + Vector3.up * 0.80f, 0.40f, 0.08f, mats["walkway"]);

            // 2. Thick dense opaque dark-green Mediterranean privacy hedge (H = 1.55m, depth = 0.65m) screening the terrace cleanly!
            CreateBoxSegment(root.transform, $"Terrace_DensePrivacyHedge_{i}", a + Vector3.up * 0.78f, b + Vector3.up * 0.78f, 0.65f, 1.55f, mats["hedgeDark"]);
            CreateBoxSegment(root.transform, $"Terrace_HedgeCrown_{i}", a + Vector3.up * 1.48f, b + Vector3.up * 1.48f, 0.56f, 0.24f, mats["leaf"]);

            // 3. Sleek dark-metal top & mid rails + closely-spaced opaque vertical privacy slats (H = 1.75m!)
            CreateBoxSegment(root.transform, $"Fence_TopRail_{i}", a + Vector3.up * height, b + Vector3.up * height, 0.11f, 0.08f, mats["darkMetal"]);
            CreateBoxSegment(root.transform, $"Fence_MidRail_{i}", a + Vector3.up * (height * 0.72f), b + Vector3.up * (height * 0.72f), 0.08f, 0.06f, mats["darkMetal"]);

            int bars = Mathf.Max(6, Mathf.FloorToInt(len / 0.28f));
            for (int k = 0; k <= bars; k++)
            {
                Vector3 p = Vector3.Lerp(a, b, k / (float)bars);
                bool majorPost = (k % 8 == 0);
                var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                bar.name = $"FenceSlat_{i}_{k}";
                bar.transform.SetParent(root.transform);
                bar.transform.position = p + Vector3.up * (height * 0.5f + 0.02f);
                bar.transform.rotation = rot;
                bar.transform.localScale = majorPost ? new Vector3(0.14f, height + 0.04f, 0.14f) : new Vector3(0.10f, height * 0.94f, 0.08f);
                bar.GetComponent<Renderer>().sharedMaterial = majorPost ? mats["white"] : mats["darkMetal"];
            }
        }
    }

    private static void CreateRoundSwimmingPool(Transform parent, string name, Vector3 pos, float radius, Dictionary<string, Material> mats)
    {
        var pool = new GameObject(name);
        pool.transform.SetParent(parent);
        pool.transform.position = pos;

        // Crisp circular white stone coping rim + bright sparkling turquoise pool water (matching Photo #3!)
        CreatePart(pool.transform, "Pool_WhiteCopingRim", PrimitiveType.Cylinder, new Vector3(0f, 0.07f, 0f), new Vector3(radius * 2.18f, 0.08f, radius * 2.18f), mats["white"]);
        CreatePart(pool.transform, "Pool_TurquoiseWater", PrimitiveType.Cylinder, new Vector3(0f, 0.11f, 0f), new Vector3(radius * 1.94f, 0.06f, radius * 1.94f), mats["poolWater"]);
        CreatePart(pool.transform, "Pool_InnerShimmer", PrimitiveType.Cylinder, new Vector3(0f, 0.145f, 0f), new Vector3(radius * 1.45f, 0.015f, radius * 1.45f), mats["terraceGlass"]);

        // Stainless steel curved pool ladder on the north-west edge
        CreatePart(pool.transform, "Ladder_Rail_L", PrimitiveType.Cylinder, new Vector3(-radius * 0.82f, 0.45f, radius * 0.56f), new Vector3(0.06f, 0.48f, 0.06f), mats["metal"]);
        CreatePart(pool.transform, "Ladder_Rail_R", PrimitiveType.Cylinder, new Vector3(-radius * 0.62f, 0.45f, radius * 0.76f), new Vector3(0.06f, 0.48f, 0.06f), mats["metal"]);
        CreatePart(pool.transform, "Ladder_TopArc", PrimitiveType.Cube, new Vector3(-radius * 0.72f, 0.90f, radius * 0.66f), new Vector3(0.36f, 0.06f, 0.36f), mats["metal"]);

        // Chrome stanchion posts + red-and-white safety rope bordering the round pool (matching Photo #2 & #3!)
        Vector3 prevPost = Vector3.zero;
        for (int s = 0; s < 5; s++)
        {
            float ang = Mathf.Lerp(-155f, -35f, s / 4f) * Mathf.Deg2Rad;
            Vector3 pLocal = new Vector3(Mathf.Cos(ang) * (radius + 0.65f), 0f, Mathf.Sin(ang) * (radius + 0.65f));
            CreatePart(pool.transform, $"Stanchion_Base_{s}", PrimitiveType.Cylinder, pLocal + Vector3.up * 0.03f, new Vector3(0.28f, 0.03f, 0.28f), mats["white"]);
            CreatePart(pool.transform, $"Stanchion_Post_{s}", PrimitiveType.Cylinder, pLocal + Vector3.up * 0.48f, new Vector3(0.06f, 0.46f, 0.06f), mats["metal"]);
            if (s > 0)
            {
                Vector3 wA = pool.transform.TransformPoint(prevPost + Vector3.up * 0.76f);
                Vector3 wB = pool.transform.TransformPoint(pLocal + Vector3.up * 0.76f);
                CreateBoxSegment(pool.transform, $"Pool_SafetyRope_{s}", wA, wB, 0.04f, 0.04f, (s % 2 == 0) ? mats["redSign"] : mats["white"]);
            }
            prevPost = pLocal;
        }
    }

    private static void CreateToddlerPoolLobe(Transform parent, string name, Vector3 pos, float radius, Dictionary<string, Material> mats)
    {
        var lobe = new GameObject(name);
        lobe.transform.SetParent(parent);
        lobe.transform.position = pos;
        CreatePart(lobe.transform, "Lobe_WhiteCoping", PrimitiveType.Cylinder, new Vector3(0f, 0.065f, 0f), new Vector3(radius * 2.18f, 0.08f, radius * 2.18f), mats["white"]);
        CreatePart(lobe.transform, "Lobe_TurquoiseWater", PrimitiveType.Cylinder, new Vector3(0f, 0.115f, 0f), new Vector3(radius * 1.94f, 0.06f, radius * 1.94f), mats["poolWater"]);
    }

    private static void CreateRectKidsPool(Transform parent, string name, Vector3 pos, float yaw, float lengthX, float widthZ, Dictionary<string, Material> mats)
    {
        var kp = new GameObject(name);
        kp.transform.SetParent(parent);
        kp.transform.position = pos;
        kp.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        CreatePart(kp.transform, "KidsPool_Rim", PrimitiveType.Cube, new Vector3(0f, 0.06f, 0f), new Vector3(lengthX + 0.55f, 0.12f, widthZ + 0.55f), mats["white"]);
        CreatePart(kp.transform, "KidsPool_Water", PrimitiveType.Cube, new Vector3(0f, 0.10f, 0f), new Vector3(lengthX, 0.08f, widthZ), mats["poolWater"]);
    }

    private static void CreateTerrassaShadeTree(Transform parent, string name, Vector3 pos, float height, Dictionary<string, Material> mats)
    {
        var tree = new GameObject(name);
        tree.transform.SetParent(parent);
        tree.transform.position = pos;

        // Mediterranean terrace broadleaf shade tree (mulberry / ficus style seen in Photo #1 & #2!)
        CreatePart(tree.transform, "Tree_PlanterRing", PrimitiveType.Cylinder, new Vector3(0f, 0.14f, 0f), new Vector3(1.15f, 0.14f, 1.15f), mats["seawall"]);
        CreatePart(tree.transform, "Tree_Trunk", PrimitiveType.Cylinder, new Vector3(0f, height * 0.34f, 0f), new Vector3(0.36f, height * 0.34f, 0.36f), mats["trunk"]);
        CreatePart(tree.transform, "Tree_Branch_L", PrimitiveType.Cylinder, new Vector3(-0.55f, height * 0.62f, 0.15f), new Vector3(0.18f, 0.85f, 0.18f), mats["trunk"], new Vector3(8f, 0f, 34f));
        CreatePart(tree.transform, "Tree_Branch_R", PrimitiveType.Cylinder, new Vector3(0.55f, height * 0.62f, -0.15f), new Vector3(0.18f, 0.85f, 0.18f), mats["trunk"], new Vector3(-8f, 0f, -34f));
        CreatePart(tree.transform, "Canopy_Main", PrimitiveType.Sphere, new Vector3(0f, height * 0.84f, 0f), new Vector3(3.8f, 1.55f, 3.6f), mats["leaf"]);
        CreatePart(tree.transform, "Canopy_Sub_L", PrimitiveType.Sphere, new Vector3(-1.25f, height * 0.78f, 0.45f), new Vector3(2.4f, 1.15f, 2.3f), mats["leafBright"]);
        CreatePart(tree.transform, "Canopy_Sub_R", PrimitiveType.Sphere, new Vector3(1.20f, height * 0.80f, -0.40f), new Vector3(2.3f, 1.15f, 2.2f), mats["leaf"]);
    }

    private static void CreateTerracePlanter(Transform parent, string name, Vector3 pos, float yaw, Dictionary<string, Material> mats)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        var pot = TrySpawnKenneyModel($"{ImportsDir}/DowntownCity/Prop_Planter_Single.fbx", go.transform, "Planter_Pot", pos, yaw, 0.68f, pos.y, mats["planterBrown"], mats);
        if (pot == null)
        {
            CreatePart(go.transform, "Planter_Pot", PrimitiveType.Cube, new Vector3(0f, 0.34f, 0f), new Vector3(0.88f, 0.68f, 0.88f), mats["planterBrown"]);
        }
        var bush = TrySpawnKenneyModel($"{ImportsDir}/Nature/plant_bushDetailed.fbx", go.transform, "Planter_Bush", pos + Vector3.up * 0.62f, yaw + 25f, 0.72f, pos.y + 0.60f, null, mats, true);
        if (bush == null)
        {
            CreatePart(go.transform, "Planter_Bush", PrimitiveType.Sphere, new Vector3(0f, 0.90f, 0f), new Vector3(0.85f, 0.68f, 0.85f), mats["leafBright"]);
        }
    }

    private static void CreateCafeChair(Transform parent, string name, Vector3 localPos, float localYaw, Material mat)
    {
        var ch = new GameObject(name);
        ch.transform.SetParent(parent, false);
        ch.transform.localPosition = localPos;
        ch.transform.localRotation = Quaternion.Euler(0f, localYaw, 0f);
        CreatePart(ch.transform, "Seat", PrimitiveType.Cube, new Vector3(0f, 0.45f, 0f), new Vector3(0.46f, 0.06f, 0.44f), mat);
        CreatePart(ch.transform, "Back", PrimitiveType.Cube, new Vector3(0f, 0.74f, -0.20f), new Vector3(0.46f, 0.54f, 0.06f), mat);
        CreatePart(ch.transform, "Leg_FL", PrimitiveType.Cube, new Vector3(-0.19f, 0.22f, 0.18f), new Vector3(0.05f, 0.44f, 0.05f), mat);
        CreatePart(ch.transform, "Leg_FR", PrimitiveType.Cube, new Vector3(0.19f, 0.22f, 0.18f), new Vector3(0.05f, 0.44f, 0.05f), mat);
        CreatePart(ch.transform, "Leg_BL", PrimitiveType.Cube, new Vector3(-0.19f, 0.22f, -0.18f), new Vector3(0.05f, 0.44f, 0.05f), mat);
        CreatePart(ch.transform, "Leg_BR", PrimitiveType.Cube, new Vector3(0.19f, 0.22f, -0.18f), new Vector3(0.05f, 0.44f, 0.05f), mat);
    }

    private static void CreateParkedBicycle(Transform parent, string name, Vector3 pos, float yaw, Dictionary<string, Material> mats)
    {
        var bike = new GameObject(name);
        bike.transform.SetParent(parent);
        bike.transform.position = pos;
        bike.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        // Front & Rear tires + metallic rims
        for (int side = -1; side <= 1; side += 2)
        {
            float wx = side * 0.58f;
            CreatePart(bike.transform, side < 0 ? "Rear_Tire" : "Front_Tire", PrimitiveType.Cylinder,
                new Vector3(wx, 0.37f, 0f), new Vector3(0.72f, 0.035f, 0.72f), mats["darkMetal"], new Vector3(90f, 0f, 0f));
            CreatePart(bike.transform, side < 0 ? "Rear_Rim" : "Front_Rim", PrimitiveType.Cylinder,
                new Vector3(wx, 0.37f, 0f), new Vector3(0.56f, 0.042f, 0.56f), mats["metal"], new Vector3(90f, 0f, 0f));
            CreatePart(bike.transform, side < 0 ? "Rear_Hub" : "Front_Hub", PrimitiveType.Cylinder,
                new Vector3(wx, 0.37f, 0f), new Vector3(0.12f, 0.08f, 0.12f), mats["darkMetal"], new Vector3(90f, 0f, 0f));
        }

        // Stylized diamond bicycle frame
        CreatePart(bike.transform, "TopTube", PrimitiveType.Cube, new Vector3(0.04f, 0.80f, 0f), new Vector3(0.68f, 0.055f, 0.055f), mats["darkMetal"], new Vector3(0f, 0f, 4f));
        CreatePart(bike.transform, "DownTube", PrimitiveType.Cube, new Vector3(0.14f, 0.58f, 0f), new Vector3(0.72f, 0.055f, 0.055f), mats["darkMetal"], new Vector3(0f, 0f, 40f));
        CreatePart(bike.transform, "SeatTube", PrimitiveType.Cube, new Vector3(-0.18f, 0.68f, 0f), new Vector3(0.055f, 0.64f, 0.055f), mats["darkMetal"], new Vector3(0f, 0f, 16f));
        CreatePart(bike.transform, "ChainStay", PrimitiveType.Cube, new Vector3(-0.34f, 0.38f, 0f), new Vector3(0.50f, 0.045f, 0.09f), mats["darkMetal"]);
        CreatePart(bike.transform, "SeatStay", PrimitiveType.Cube, new Vector3(-0.38f, 0.59f, 0f), new Vector3(0.52f, 0.04f, 0.09f), mats["darkMetal"], new Vector3(0f, 0f, 46f));
        CreatePart(bike.transform, "FrontFork", PrimitiveType.Cube, new Vector3(0.46f, 0.66f, 0f), new Vector3(0.055f, 0.64f, 0.09f), mats["metal"], new Vector3(0f, 0f, 18f));
        // Handlebars & saddle & kickstand
        CreatePart(bike.transform, "Handlebar", PrimitiveType.Cube, new Vector3(0.36f, 1.00f, 0f), new Vector3(0.06f, 0.06f, 0.54f), mats["metal"]);
        CreatePart(bike.transform, "Saddle", PrimitiveType.Cube, new Vector3(-0.26f, 1.01f, 0f), new Vector3(0.28f, 0.07f, 0.14f), mats["darkMetal"]);
        CreatePart(bike.transform, "Kickstand", PrimitiveType.Cube, new Vector3(-0.16f, 0.19f, -0.14f), new Vector3(0.035f, 0.42f, 0.035f), mats["metal"], new Vector3(32f, 0f, 0f));
    }

    private static void CreateFlowerPlanter(Transform parent, string name, Vector3 pos, float yaw, Dictionary<string, Material> mats)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        CreatePart(go.transform, "Box_Body", PrimitiveType.Cube, new Vector3(0f, 0.28f, 0f), new Vector3(1.55f, 0.56f, 0.72f), mats["planterBrown"]);
        CreatePart(go.transform, "Box_Lip", PrimitiveType.Cube, new Vector3(0f, 0.58f, 0f), new Vector3(1.66f, 0.10f, 0.82f), mats["planterBrown"]);
        CreatePart(go.transform, "Box_Soil", PrimitiveType.Cube, new Vector3(0f, 0.56f, 0f), new Vector3(1.46f, 0.10f, 0.64f), mats["soil"]);

        for (int b = -1; b <= 1; b++)
        {
            Vector3 bushPos = go.transform.TransformPoint(new Vector3(b * 0.44f, 0.58f, 0f));
            var bush = TrySpawnKenneyModel($"{ImportsDir}/Nature/plant_bushSmall.fbx", go.transform, $"Shrub_{b + 1}", bushPos, b * 42f, 0.52f, pos.y + 0.56f, null, mats, true);
            if (bush == null)
            {
                CreatePart(go.transform, $"Shrub_{b + 1}", PrimitiveType.Sphere, new Vector3(b * 0.44f, 0.80f, 0f), new Vector3(0.55f, 0.44f, 0.50f), (b == 0) ? mats["leafBright"] : mats["leaf"]);
            }
        }
        // Small Mediterranean red/yellow flower accents
        TrySpawnKenneyModel($"{ImportsDir}/Nature/flower_redA.fbx", go.transform, "Flower_Red", go.transform.TransformPoint(new Vector3(-0.22f, 0.60f, -0.14f)), 15f, 0.32f, pos.y + 0.58f, null, mats, true);
        TrySpawnKenneyModel($"{ImportsDir}/Nature/flower_yellowA.fbx", go.transform, "Flower_Yellow", go.transform.TransformPoint(new Vector3(0.26f, 0.60f, 0.12f)), -20f, 0.32f, pos.y + 0.58f, null, mats, true);
    }

    private static void CreateHarborStreetLamp(Transform parent, string name, Vector3 pos, float yaw, Dictionary<string, Material> mats)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        CreatePart(go.transform, "Lamp_Base", PrimitiveType.Cylinder, new Vector3(0f, 0.25f, 0f), new Vector3(0.32f, 0.25f, 0.32f), mats["darkMetal"]);
        CreatePart(go.transform, "Lamp_Pole", PrimitiveType.Cylinder, new Vector3(0f, 3.1f, 0f), new Vector3(0.14f, 3.0f, 0.14f), mats["darkMetal"]);
        CreatePart(go.transform, "Lamp_Arm", PrimitiveType.Cube, new Vector3(0f, 6.25f, 0.72f), new Vector3(0.11f, 0.11f, 1.55f), mats["darkMetal"], new Vector3(-16f, 0f, 0f));
        CreatePart(go.transform, "Lamp_Head", PrimitiveType.Cube, new Vector3(0f, 6.48f, 1.46f), new Vector3(0.38f, 0.14f, 0.62f), mats["white"]);
        CreatePart(go.transform, "Lamp_Bulb", PrimitiveType.Cube, new Vector3(0f, 6.40f, 1.46f), new Vector3(0.30f, 0.06f, 0.48f), mats["lampGlow"]);
    }

    private static void CreateMooringBollard(Transform parent, string name, Vector3 pos, Dictionary<string, Material> mats)
    {
        if (TrySpawnKenneyModel($"{ImportsDir}/HarborProps/Prop_Bollard.fbx", parent, name, pos, 0f, 0.68f, pos.y, mats["darkMetal"], mats) != null)
            return;
        if (TrySpawnKenneyModel($"{ImportsDir}/DowntownCity/Prop_Bollard.fbx", parent, name, pos, 0f, 0.68f, pos.y, mats["darkMetal"], mats) != null)
            return;
        var go = new GameObject(name);
        go.transform.SetParent(parent);
        go.transform.position = pos;
        CreatePart(go.transform, "Bollard_Plate", PrimitiveType.Cube, new Vector3(0f, 0.04f, 0f), new Vector3(0.46f, 0.08f, 0.46f), mats["darkMetal"]);
        CreatePart(go.transform, "Bollard_Post", PrimitiveType.Cylinder, new Vector3(0f, 0.26f, 0f), new Vector3(0.24f, 0.22f, 0.24f), mats["darkMetal"]);
        CreatePart(go.transform, "Bollard_Cap", PrimitiveType.Cylinder, new Vector3(0f, 0.48f, 0f), new Vector3(0.34f, 0.06f, 0.34f), mats["darkMetal"]);
    }

    private static void CreateMarineBoatCrane(Transform parent, string name, Vector3 pos, float yaw, Dictionary<string, Material> mats)
    {
        var crane = new GameObject(name);
        crane.transform.SetParent(parent);
        crane.transform.position = pos;
        crane.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        // Flared black steel pedestal base + tall white mast column
        CreatePart(crane.transform, "Pedestal_Flange", PrimitiveType.Cylinder, new Vector3(0f, 0.16f, 0f), new Vector3(2.2f, 0.16f, 2.2f), mats["darkMetal"]);
        CreatePart(crane.transform, "Pedestal_Cone", PrimitiveType.Cylinder, new Vector3(0f, 0.85f, 0f), new Vector3(1.55f, 0.65f, 1.55f), mats["darkMetal"]);
        CreatePart(crane.transform, "Mast_Column", PrimitiveType.Cylinder, new Vector3(0f, 5.2f, 0f), new Vector3(0.95f, 4.4f, 0.95f), mats["white"]);
        CreatePart(crane.transform, "Swivel_Platform", PrimitiveType.Cube, new Vector3(0f, 8.6f, 0.35f), new Vector3(2.4f, 0.25f, 2.6f), mats["white"]);
        CreatePart(crane.transform, "Mast_Head", PrimitiveType.Cube, new Vector3(0f, 9.8f, 0f), new Vector3(1.35f, 1.5f, 1.45f), mats["white"]);

        // Angled white steel jib boom reaching out over the harbor water (+Z local)
        CreatePart(crane.transform, "Crane_Boom", PrimitiveType.Cube, new Vector3(0f, 11.4f, 4.4f), new Vector3(0.62f, 0.68f, 9.6f), mats["white"], new Vector3(-18f, 0f, 0f));
        CreatePart(crane.transform, "Crane_TieRod", PrimitiveType.Cube, new Vector3(0f, 11.8f, 3.8f), new Vector3(0.14f, 0.14f, 8.4f), mats["metal"], new Vector3(-6f, 0f, 0f));

        // Twin hoist cables + bright yellow pulley block + white boat-sling spreader frame!
        CreatePart(crane.transform, "Cable_L", PrimitiveType.Cylinder, new Vector3(-0.18f, 8.6f, 7.8f), new Vector3(0.05f, 4.2f, 0.05f), mats["darkMetal"]);
        CreatePart(crane.transform, "Cable_R", PrimitiveType.Cylinder, new Vector3(0.18f, 8.6f, 7.8f), new Vector3(0.05f, 4.2f, 0.05f), mats["darkMetal"]);
        CreatePart(crane.transform, "Yellow_PulleyBlock", PrimitiveType.Cube, new Vector3(0f, 4.35f, 7.8f), new Vector3(0.55f, 0.85f, 0.42f), mats["yellow"]);
        CreatePart(crane.transform, "Spreader_TopBar", PrimitiveType.Cube, new Vector3(0f, 3.45f, 7.8f), new Vector3(4.6f, 0.22f, 2.6f), mats["white"]);
        CreatePart(crane.transform, "Spreader_Strut_L", PrimitiveType.Cube, new Vector3(-1.1f, 3.92f, 7.8f), new Vector3(2.4f, 0.14f, 0.14f), mats["white"], new Vector3(0f, 0f, 22f));
        CreatePart(crane.transform, "Spreader_Strut_R", PrimitiveType.Cube, new Vector3(1.1f, 3.92f, 7.8f), new Vector3(2.4f, 0.14f, 0.14f), mats["white"], new Vector3(0f, 0f, -22f));

        // Yellow safety arc painted around crane pedestal (R = 4.2m, 100% on quay concrete!)
        for (int a = 0; a < 9; a++)
        {
            float ang = Mathf.Lerp(-100f, 100f, a / 8f) * Mathf.Deg2Rad;
            CreatePart(crane.transform, $"SafetyArc_{a}", PrimitiveType.Cube,
                new Vector3(Mathf.Sin(ang) * 4.2f, 0.05f, -Mathf.Cos(ang) * 4.2f),
                new Vector3(1.15f, 0.02f, 0.16f), mats["paintYellow"], new Vector3(0f, -ang * Mathf.Rad2Deg, 0f));
        }
    }

    private static void BuildSeawardRiprapArmor(Transform parent, Vector3[] wallPoints, Dictionary<string, Material> mats)
    {
        var armor = new GameObject("Espigon_Outer_Riprap_Escullera_Boulders");
        armor.transform.SetParent(parent);

        int idx = 0;
        for (int i = 0; i < wallPoints.Length - 1; i++)
        {
            Vector3 a = wallPoints[i];
            Vector3 b = wallPoints[i + 1];
            float len = Vector3.Distance(a, b);
            Vector3 dir = (b - a).normalized;
            // Outward seaward normal (pointing South / South-East away from the basin)
            Vector3 outDir = new Vector3(-dir.z, 0f, dir.x);
            if (outDir.z > 0f) outDir = -outDir;

            int count = Mathf.Max(5, Mathf.FloorToInt(len / 4.2f));
            for (int k = 0; k <= count; k++)
            {
                Vector3 baseP = Vector3.Lerp(a, b, k / (float)count);
                for (int row = 0; row < 3; row++)
                {
                    ++idx;
                    float dist = 2.6f + row * 3.6f + (idx % 3) * 0.65f;
                    float y = LandY - row * 0.45f + ((idx % 2) * 0.25f);
                    float sx = 3.2f + (idx % 4) * 0.7f;
                    float sy = 1.9f + (idx % 3) * 0.55f;
                    float sz = 2.9f + ((idx + 1) % 3) * 0.65f;

                    var rock = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    rock.name = $"Riprap_Boulder_{idx}";
                    rock.transform.SetParent(armor.transform);
                    rock.transform.position = baseP + outDir * dist + new Vector3(0f, y - baseP.y, 0f);
                    rock.transform.rotation = Quaternion.Euler((idx * 17) % 28 - 14, idx * 37f, (idx * 11) % 24 - 12);
                    rock.transform.localScale = new Vector3(sx, sy, sz);
                    rock.GetComponent<Renderer>().sharedMaterial = (idx % 3 == 0) ? mats["seawall"] : mats["boulderRock"];
                }
            }
        }
    }

    private static void CreateEspigonStoneAndSlatFence(Transform parent, string name, Vector3[] points, Dictionary<string, Material> mats)
    {
        var root = new GameObject(name);
        root.transform.SetParent(parent);

        for (int i = 0; i < points.Length - 1; i++)
        {
            Vector3 a = points[i];
            Vector3 b = points[i + 1];
            float len = Vector3.Distance(a, b);
            Vector3 dir = (b - a).normalized;
            Quaternion rot = Quaternion.LookRotation(dir, Vector3.up);

            // Low Mediterranean stone masonry wall (1.35m)
            CreateBoxSegment(root.transform, $"StoneWall_{i}", a + Vector3.up * 0.68f, b + Vector3.up * 0.68f, 0.72f, 1.36f, mats["seawall"]);
            CreateBoxSegment(root.transform, $"StoneWall_Cap_{i}", a + Vector3.up * 1.40f, b + Vector3.up * 1.40f, 0.80f, 0.12f, mats["walkway"]);

            // Tall white vertical metal slat fence rails + evenly spaced slats (matching Reference Photos #3 & #4!)
            CreateBoxSegment(root.transform, $"SlatFence_TopRail_{i}", a + Vector3.up * 2.95f, b + Vector3.up * 2.95f, 0.12f, 0.10f, mats["white"]);
            CreateBoxSegment(root.transform, $"SlatFence_MidRail_{i}", a + Vector3.up * 2.15f, b + Vector3.up * 2.15f, 0.10f, 0.08f, mats["white"]);

            int slats = Mathf.Max(4, Mathf.FloorToInt(len / 0.85f));
            for (int s = 0; s <= slats; s++)
            {
                Vector3 p = Vector3.Lerp(a, b, s / (float)slats);
                var slat = GameObject.CreatePrimitive(PrimitiveType.Cube);
                slat.name = $"WhiteSlat_{i}_{s}";
                slat.transform.SetParent(root.transform);
                slat.transform.position = p + Vector3.up * 2.28f;
                slat.transform.rotation = rot;
                slat.transform.localScale = new Vector3(0.08f, 1.72f, 0.16f);
                slat.GetComponent<Renderer>().sharedMaterial = mats["white"];
            }
        }
    }

    private static void CreateDryDockBoatRack(Transform parent, string name, Vector3 pos, float yaw, bool withBoats, int rackIndex, Dictionary<string, Material> mats)
    {
        var rack = new GameObject(name);
        rack.transform.SetParent(parent);
        rack.transform.position = pos;
        rack.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        float w = 8.4f;
        float d = 3.2f;
        float h = 2.6f;

        // Galvanized dark-metal 2-tier steel dry-dock frame
        for (int c = -1; c <= 1; c++)
        {
            float x = c * (w * 0.48f);
            CreatePart(rack.transform, $"Leg_F_{c + 1}", PrimitiveType.Cube, new Vector3(x, h * 0.5f, d * 0.45f), new Vector3(0.14f, h, 0.14f), mats["darkMetal"]);
            CreatePart(rack.transform, $"Leg_B_{c + 1}", PrimitiveType.Cube, new Vector3(x, h * 0.5f, -d * 0.45f), new Vector3(0.14f, h, 0.14f), mats["darkMetal"]);
            CreatePart(rack.transform, $"Cross_Bot_{c + 1}", PrimitiveType.Cube, new Vector3(x, 0.45f, 0f), new Vector3(0.12f, 0.12f, d), mats["darkMetal"]);
            CreatePart(rack.transform, $"Cross_Top_{c + 1}", PrimitiveType.Cube, new Vector3(x, h, 0f), new Vector3(0.12f, 0.12f, d), mats["darkMetal"]);
        }
        CreatePart(rack.transform, "Rail_Bot_F", PrimitiveType.Cube, new Vector3(0f, 0.45f, d * 0.45f), new Vector3(w, 0.12f, 0.12f), mats["darkMetal"]);
        CreatePart(rack.transform, "Rail_Bot_B", PrimitiveType.Cube, new Vector3(0f, 0.45f, -d * 0.45f), new Vector3(w, 0.12f, 0.12f), mats["darkMetal"]);
        CreatePart(rack.transform, "Rail_Top_F", PrimitiveType.Cube, new Vector3(0f, h, d * 0.45f), new Vector3(w, 0.12f, 0.12f), mats["darkMetal"]);
        CreatePart(rack.transform, "Rail_Top_B", PrimitiveType.Cube, new Vector3(0f, h, -d * 0.45f), new Vector3(w, 0.12f, 0.12f), mats["darkMetal"]);

        if (withBoats)
        {
            Material[] jAcc = { mats["jetLime"], mats["jetCyan"], mats["jetOrange"], mats["yellow"], mats["boatRed"] };
            Material[] bAcc = { mats["boatRed"], mats["boatBlue"], mats["boatNavy"], mats["boatTeal"], mats["boatGold"] };
            CreateJetSki(rack.transform, "Rack_JetSki_L", rack.transform.TransformPoint(new Vector3(-2.1f, 0.52f, 0f)), yaw + 90f, jAcc[rackIndex % jAcc.Length], mats, rackIndex % 2 == 1);
            CreateJetSki(rack.transform, "Rack_JetSki_R", rack.transform.TransformPoint(new Vector3(2.0f, 0.52f, 0f)), yaw + 90f, jAcc[(rackIndex + 2) % jAcc.Length], mats, rackIndex % 2 == 0);
            // Real 3D RIB Speedboat / Sport Boat resting cleanly on top steel rack tier!
            Vector3 topPos = rack.transform.TransformPoint(new Vector3(0f, h + 0.08f, 0f));
            if (TrySpawnNauticalFbx($"{ImportsDir}/Boats/Boat_RIB_Speedboat_Poly.fbx", rack.transform, "Rack_TopRIB", topPos, yaw + 90f, 0.96f, topPos.y, bAcc[rackIndex % bAcc.Length], mats) == null)
            {
                CreateMediterraneanYacht(rack.transform, "Rack_TopBoat", topPos, yaw + 90f, 0.62f, bAcc[rackIndex % bAcc.Length], mats, 1);
            }
        }
    }

    private static void CreateHarborFuelStation(Transform parent, string name, Vector3 pos, float yaw, Dictionary<string, Material> mats)
    {
        var fuel = new GameObject(name);
        fuel.transform.SetParent(parent);
        fuel.transform.position = pos;
        fuel.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        // Raised concrete fuel island + HD "PORT DE SALOU · GASOLINERA NÀUTICA" attendant booth + twin fuel pumps
        CreatePart(fuel.transform, "Fuel_Island", PrimitiveType.Cube, new Vector3(0f, 0.14f, 0f), new Vector3(9.6f, 0.28f, 4.4f), mats["walkway"]);
        CreatePart(fuel.transform, "Fuel_Booth_Body", PrimitiveType.Cube, new Vector3(2.8f, 1.48f, 0f), new Vector3(4.2f, 2.52f, 2.5f), mats["white"]);
        var gasFront = GameObject.CreatePrimitive(PrimitiveType.Quad);
        gasFront.name = "Gasolinera_FrontFacade";
        gasFront.transform.SetParent(fuel.transform, false);
        gasFront.transform.localPosition = new Vector3(2.8f, 1.50f, -1.28f);
        gasFront.transform.localRotation = Quaternion.identity;
        gasFront.transform.localScale = new Vector3(4.22f, 2.48f, 1f);
        UnityEngine.Object.DestroyImmediate(gasFront.GetComponent<Collider>());
        gasFront.GetComponent<Renderer>().sharedMaterial = mats["gasolineraFacade"];

        var gasBack = GameObject.CreatePrimitive(PrimitiveType.Quad);
        gasBack.name = "Gasolinera_HarborFacade";
        gasBack.transform.SetParent(fuel.transform, false);
        gasBack.transform.localPosition = new Vector3(2.8f, 1.50f, 1.28f);
        gasBack.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        gasBack.transform.localScale = new Vector3(4.22f, 2.48f, 1f);
        UnityEngine.Object.DestroyImmediate(gasBack.GetComponent<Collider>());
        gasBack.GetComponent<Renderer>().sharedMaterial = mats["gasolineraFacade"];

        CreatePart(fuel.transform, "Fuel_Pump_1", PrimitiveType.Cube, new Vector3(-1.8f, 1.15f, 0f), new Vector3(0.75f, 1.75f, 0.65f), mats["white"]);
        CreatePart(fuel.transform, "Fuel_Pump_2", PrimitiveType.Cube, new Vector3(-0.3f, 1.15f, 0f), new Vector3(0.75f, 1.75f, 0.65f), mats["white"]);
        CreatePart(fuel.transform, "Fuel_Pump_Screen1", PrimitiveType.Cube, new Vector3(-1.8f, 1.55f, -0.34f), new Vector3(0.52f, 0.42f, 0.06f), mats["darkMetal"]);
        CreatePart(fuel.transform, "Fuel_Pump_Screen2", PrimitiveType.Cube, new Vector3(-0.3f, 1.55f, -0.34f), new Vector3(0.52f, 0.42f, 0.06f), mats["darkMetal"]);

        // White steel canopy support pillars + iconic BLUE & YELLOW flat canopy (matching Reference Photo #5!)
        CreatePart(fuel.transform, "Canopy_Col_1", PrimitiveType.Cube, new Vector3(-2.4f, 2.4f, 0f), new Vector3(0.28f, 4.5f, 0.28f), mats["white"]);
        CreatePart(fuel.transform, "Canopy_Col_2", PrimitiveType.Cube, new Vector3(1.2f, 2.4f, 0f), new Vector3(0.28f, 4.5f, 0.28f), mats["white"]);
        CreatePart(fuel.transform, "Canopy_YellowBand", PrimitiveType.Cube, new Vector3(-0.6f, 3.92f, 0f), new Vector3(8.6f, 0.30f, 4.6f), mats["yellow"]);
        CreatePart(fuel.transform, "Canopy_BlueFascia", PrimitiveType.Cube, new Vector3(-0.6f, 4.24f, 0f), new Vector3(8.7f, 0.36f, 4.7f), mats["blueSign"]);
    }

    private static void CreateDorimarExcursionBoat(Transform parent, Vector3 pos, float yaw, Dictionary<string, Material> mats)
    {
        var boat = new GameObject("Barco_DORIMAR_Catamaran");
        boat.transform.SetParent(parent);
        boat.transform.position = pos;
        boat.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        // Real sculpted 17.5m twin-hull Salou DORIMAR Excursion Catamaran FBX!
        var catFbx = TrySpawnNauticalFbx($"{ImportsDir}/Boats/Boat_DORIMAR_Catamaran.fbx", boat.transform, "Dorimar_Catamaran_Hull3D", pos, yaw, 1.0f, -0.22f, mats["boatBlue"], mats);
        if (catFbx == null)
        {
            // Fallback primitive twin hulls if FBX unavailable
            CreatePart(boat.transform, "Hull_Port", PrimitiveType.Cube, new Vector3(-2.3f, 0.55f, 0f), new Vector3(1.85f, 1.35f, 15.5f), mats["white"]);
            CreatePart(boat.transform, "Hull_Starboard", PrimitiveType.Cube, new Vector3(2.3f, 0.55f, 0f), new Vector3(1.85f, 1.35f, 15.5f), mats["white"]);
            CreatePart(boat.transform, "Main_Deck", PrimitiveType.Cube, new Vector3(0f, 1.35f, 0f), new Vector3(6.6f, 0.32f, 14.8f), mats["white"]);
            CreatePart(boat.transform, "Upper_Canopy_Blue", PrimitiveType.Cube, new Vector3(0f, 5.45f, -1.2f), new Vector3(5.5f, 0.26f, 8.8f), mats["blueSign"]);
        }

        // Readable "DORIMAR" upright Quad signs mounted cleanly on both upper deck flanks!
        var signEast = GameObject.CreatePrimitive(PrimitiveType.Quad);
        signEast.name = "Dorimar_Sign_Starboard";
        signEast.transform.SetParent(boat.transform, false);
        signEast.transform.localPosition = new Vector3(3.08f, 3.88f, -0.8f);
        signEast.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
        signEast.transform.localScale = new Vector3(7.4f, 1.48f, 1f);
        signEast.GetComponent<Renderer>().sharedMaterial = mats["signDorimar"];

        var signWest = GameObject.CreatePrimitive(PrimitiveType.Quad);
        signWest.name = "Dorimar_Sign_Port";
        signWest.transform.SetParent(boat.transform, false);
        signWest.transform.localPosition = new Vector3(-3.08f, 3.88f, -0.8f);
        signWest.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
        signWest.transform.localScale = new Vector3(7.4f, 1.48f, 1f);
        signWest.GetComponent<Renderer>().sharedMaterial = mats["signDorimar"];

        // Wide wooden boarding gangway ramp connecting Dorimar's starboard side directly south onto the Gasolinera dry-concrete spawn!
        CreatePart(boat.transform, "Dorimar_Boarding_Gangway", PrimitiveType.Cube, new Vector3(6.4f, 1.25f, 1.2f), new Vector3(7.8f, 0.20f, 2.8f), mats["wood"], new Vector3(0f, 0f, -2f));
        CreatePart(boat.transform, "Gangway_Rail_L", PrimitiveType.Cube, new Vector3(6.4f, 2.05f, 2.55f), new Vector3(7.8f, 0.08f, 0.08f), mats["metal"], new Vector3(0f, 0f, -2f));
        CreatePart(boat.transform, "Gangway_Rail_R", PrimitiveType.Cube, new Vector3(6.4f, 2.05f, -0.15f), new Vector3(7.8f, 0.08f, 0.08f), mats["metal"], new Vector3(0f, 0f, -2f));
    }

    private static void CreatePerimeterSecurityGate(Transform parent, string name, Vector3 pos, float yaw, float width, Dictionary<string, Material> mats)
    {
        var gate = new GameObject(name);
        gate.transform.SetParent(parent);
        gate.transform.position = pos;
        gate.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        float half = width * 0.5f;
        CreatePart(gate.transform, "Gate_StonePier_L", PrimitiveType.Cube, new Vector3(-half, 1.45f, 0f), new Vector3(0.9f, 2.9f, 0.9f), mats["seawall"]);
        CreatePart(gate.transform, "Gate_StonePier_R", PrimitiveType.Cube, new Vector3(half, 1.45f, 0f), new Vector3(0.9f, 2.9f, 0.9f), mats["seawall"]);
        CreatePart(gate.transform, "Gate_TopBar", PrimitiveType.Cube, new Vector3(0f, 2.35f, 0f), new Vector3(width, 0.14f, 0.14f), mats["darkMetal"]);
        CreatePart(gate.transform, "Gate_MidBar", PrimitiveType.Cube, new Vector3(0f, 1.20f, 0f), new Vector3(width, 0.14f, 0.14f), mats["darkMetal"]);
        CreatePart(gate.transform, "Gate_BarrierRedWhite", PrimitiveType.Cube, new Vector3(0f, 1.05f, -0.35f), new Vector3(width * 0.85f, 0.14f, 0.10f), mats["redSign"]);

        int bars = Mathf.Max(8, Mathf.FloorToInt(width / 0.55f));
        for (int i = 0; i <= bars; i++)
        {
            float x = Mathf.Lerp(-half + 0.5f, half - 0.5f, i / (float)bars);
            CreatePart(gate.transform, $"Gate_Bar_{i}", PrimitiveType.Cube, new Vector3(x, 1.25f, 0f), new Vector3(0.07f, 2.3f, 0.07f), mats["white"]);
        }
    }

    private static void CreateSpawnMarker(Transform parent, string name, Vector3 pos, float yaw, string label, Dictionary<string, Material> mats)
    {
        var sp = new GameObject(name);
        sp.transform.SetParent(parent);
        sp.transform.position = pos;
        sp.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        CreatePart(sp.transform, "Spawn_OuterRing", PrimitiveType.Cylinder, new Vector3(0f, 0.06f, 0f), new Vector3(3.4f, 0.06f, 3.4f), mats["darkMetal"]);
        CreatePart(sp.transform, "Spawn_GlowDisc", PrimitiveType.Cylinder, new Vector3(0f, 0.11f, 0f), new Vector3(2.8f, 0.05f, 2.8f), mats["spawnGlow"]);
        CreatePart(sp.transform, "Spawn_Pylon_L", PrimitiveType.Cube, new Vector3(-1.85f, 1.35f, 0f), new Vector3(0.32f, 2.7f, 0.32f), mats["darkMetal"]);
        CreatePart(sp.transform, "Spawn_Pylon_R", PrimitiveType.Cube, new Vector3(1.85f, 1.35f, 0f), new Vector3(0.32f, 2.7f, 0.32f), mats["darkMetal"]);
        CreatePart(sp.transform, "Spawn_Beacon_L", PrimitiveType.Sphere, new Vector3(-1.85f, 2.85f, 0f), new Vector3(0.55f, 0.55f, 0.55f), mats["spawnGlow"]);
        CreatePart(sp.transform, "Spawn_Beacon_R", PrimitiveType.Sphere, new Vector3(1.85f, 2.85f, 0f), new Vector3(0.55f, 0.55f, 0.55f), mats["spawnGlow"]);

        var lbl = new GameObject("Spawn_Label");
        lbl.transform.SetParent(sp.transform, false);
        lbl.transform.localPosition = new Vector3(0f, 3.65f, 0f);
        var tm = lbl.AddComponent<TextMesh>();
        tm.text = label;
        tm.fontSize = 36;
        tm.characterSize = 0.16f;
        tm.anchor = TextAnchor.MiddleCenter;
        tm.fontStyle = FontStyle.Bold;
        tm.color = new Color(1.0f, 0.42f, 0.16f);
    }

    private static void CreateRiftPortal(Transform parent, string name, Vector3 pos, Dictionary<string, Material> mats)
    {
        var rift = new GameObject(name);
        rift.transform.SetParent(parent);
        rift.transform.position = pos;
        rift.transform.rotation = Quaternion.Euler(0f, -8f, 0f);

        // Sleek Orcs Must Die! 3 style circular glowing floor Rift vortex + sculpted low arcane stone-and-gold archway (~4.2m max height — ZERO tall sky stick!)
        CreatePart(rift.transform, "Rift_StonePedestal", PrimitiveType.Cylinder, new Vector3(0f, 0.08f, 0f), new Vector3(5.0f, 0.08f, 5.0f), mats["seawall"]);
        CreatePart(rift.transform, "Rift_GoldOuterRing", PrimitiveType.Cylinder, new Vector3(0f, 0.14f, 0f), new Vector3(4.35f, 0.06f, 4.35f), mats["riftGold"]);
        CreatePart(rift.transform, "Rift_FloorVortexOuter", PrimitiveType.Cylinder, new Vector3(0f, 0.17f, 0f), new Vector3(3.75f, 0.04f, 3.75f), mats["riftFloorGlow"]);
        CreatePart(rift.transform, "Rift_FloorVortexCore", PrimitiveType.Cylinder, new Vector3(0f, 0.20f, 0f), new Vector3(2.45f, 0.03f, 2.45f), mats["riftCore"]);

        // 8 sculpted gold arcane floor rune stones orbiting the floor vortex
        for (int r = 0; r < 8; r++)
        {
            float ang = r * 45f * Mathf.Deg2Rad;
            CreatePart(rift.transform, $"FloorRune_{r}", PrimitiveType.Cube,
                new Vector3(Mathf.Cos(ang) * 2.02f, 0.22f, Mathf.Sin(ang) * 2.02f),
                new Vector3(0.32f, 0.12f, 0.20f), mats["riftGold"], new Vector3(0f, -r * 45f, 0f));
        }

        // Sculpted curved low stone-and-gold arcane archway (11 curved arch segments rising cleanly to ~4.1m!)
        int archSegs = 11;
        float archRadius = 2.05f;
        float archCenterY = 1.95f;
        for (int a = 0; a < archSegs; a++)
        {
            float deg = Mathf.Lerp(-108f, 108f, a / (float)(archSegs - 1));
            float rad = deg * Mathf.Deg2Rad;
            Vector3 segPos = new Vector3(Mathf.Sin(rad) * archRadius, archCenterY + Mathf.Cos(rad) * archRadius, 0f);
            bool isKeystone = (a == archSegs / 2);
            CreatePart(rift.transform, $"ArchStone_{a}", PrimitiveType.Cube,
                segPos,
                isKeystone ? new Vector3(0.68f, 0.72f, 0.62f) : new Vector3(0.48f, 0.68f, 0.50f),
                (a % 2 == 0) ? mats["seawall"] : mats["riftGold"],
                new Vector3(0f, 0f, -deg));
        }
        // Flared stone pillar bases anchoring the curved arch
        CreatePart(rift.transform, "Arch_Base_L", PrimitiveType.Cube, new Vector3(-2.05f, 0.65f, 0f), new Vector3(0.74f, 1.30f, 0.72f), mats["seawall"]);
        CreatePart(rift.transform, "Arch_Base_R", PrimitiveType.Cube, new Vector3(2.05f, 0.65f, 0f), new Vector3(0.74f, 1.30f, 0.72f), mats["seawall"]);

        // Thin glowing inner arcane portal vortex disc (fits snugly inside the curved arch!)
        CreatePart(rift.transform, "Rift_InnerVortex", PrimitiveType.Cylinder, new Vector3(0f, 2.05f, 0f), new Vector3(3.15f, 0.06f, 3.15f), mats["riftCore"], new Vector3(90f, 0f, 0f));
        CreatePart(rift.transform, "Rift_KeystoneCrystal", PrimitiveType.Sphere, new Vector3(0f, 4.18f, 0f), new Vector3(0.48f, 0.62f, 0.48f), mats["riftCore"]);

        // Subtle cyan arcane point light illuminating the surrounding stone terrace
        var glowGo = new GameObject("Rift_ArcaneLight");
        glowGo.transform.SetParent(rift.transform, false);
        glowGo.transform.localPosition = new Vector3(0f, 2.1f, -0.5f);
        var ptLight = glowGo.AddComponent<Light>();
        ptLight.type = LightType.Point;
        ptLight.color = new Color(0.18f, 0.90f, 1.0f);
        ptLight.intensity = 4.5f;
        ptLight.range = 10f;
    }

    private static void CreateLaneWaypoints(Transform parent, string laneName, Vector3[] points)
    {
        var laneGo = new GameObject(laneName);
        laneGo.transform.SetParent(parent);
        for (int i = 0; i < points.Length; i++)
        {
            var wp = new GameObject($"{laneName}_{i}");
            wp.transform.SetParent(laneGo.transform);
            wp.transform.position = points[i];
        }
    }

    private static Mesh CreateWavingFlagMesh(string assetName, float width, float height, int segsX, int segsY)
    {
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();

        // Front side + Back side vertices for crisp double-sided visibility from every camera angle!
        int cols = segsX + 1;
        int rows = segsY + 1;
        for (int side = 0; side < 2; side++)
        {
            int offset = verts.Count;
            for (int y = 0; y < rows; y++)
            {
                float v = y / (float)segsY;
                for (int x = 0; x < cols; x++)
                {
                    float u = x / (float)segsX;
                    // Pinned at x == 0 (hoist edge), extends along -X with a gentle pre-baked Mediterranean breeze wave!
                    float px = -u * width;
                    float py = (v - 0.5f) * height;
                    float pz = Mathf.Sin(u * 4.4f) * 0.13f * (u * u) + (side == 0 ? -0.008f : 0.008f);
                    verts.Add(new Vector3(px, py, pz));
                    uvs.Add(new Vector2(u, v));
                }
            }
            for (int y = 0; y < segsY; y++)
            {
                for (int x = 0; x < segsX; x++)
                {
                    int i0 = offset + y * cols + x;
                    int i1 = i0 + 1;
                    int i2 = i0 + cols;
                    int i3 = i2 + 1;
                    if (side == 0)
                    {
                        tris.Add(i0); tris.Add(i1); tris.Add(i3);
                        tris.Add(i0); tris.Add(i3); tris.Add(i2);
                    }
                    else
                    {
                        tris.Add(i0); tris.Add(i3); tris.Add(i1);
                        tris.Add(i0); tris.Add(i2); tris.Add(i3);
                    }
                }
            }
        }

        var mesh = new Mesh { name = assetName };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        string meshPath = $"{MeshDir}/{assetName}.asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        if (existing != null) AssetDatabase.DeleteAsset(meshPath);
        AssetDatabase.CreateAsset(mesh, meshPath);
        return mesh;
    }

    private static void CreateAnimatedFlagpole(Transform parent, string name, Vector3 pos, Mesh flagMesh, Material flagMat, float phaseOffset, Dictionary<string, Material> mats)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent);
        go.transform.position = pos;

        CreatePart(go.transform, "Pole", PrimitiveType.Cylinder, new Vector3(0f, 5.2f, 0f), new Vector3(0.11f, 5.2f, 0.11f), mats["metal"]);
        CreatePart(go.transform, "Finial", PrimitiveType.Sphere, new Vector3(0f, 10.48f, 0f), new Vector3(0.22f, 0.22f, 0.22f), mats["yellow"]);

        var flagGo = new GameObject("Flag_Cloth_Animated");
        flagGo.transform.SetParent(go.transform, false);
        flagGo.transform.localPosition = new Vector3(-0.06f, 9.65f, 0f);
        flagGo.transform.localRotation = Quaternion.Euler(0f, 16f, 0f);
        flagGo.AddComponent<MeshFilter>().sharedMesh = flagMesh;
        flagGo.AddComponent<MeshRenderer>().sharedMaterial = flagMat;
        var waver = flagGo.AddComponent<WavingFlag>();
        waver.Configure(phaseOffset, 4.4f, 0.16f);
    }

    private static void CreateBeachFeatherFlag(Transform parent, string name, Vector3 localPos, Material primaryMat, Material accentMat, Material poleMat)
    {
        var ff = new GameObject(name);
        ff.transform.SetParent(parent, false);
        ff.transform.localPosition = localPos;
        CreatePart(ff.transform, "Base", PrimitiveType.Cylinder, new Vector3(0f, 0.05f, 0f), new Vector3(0.52f, 0.05f, 0.52f), poleMat);
        CreatePart(ff.transform, "Pole", PrimitiveType.Cylinder, new Vector3(0f, 1.9f, 0f), new Vector3(0.06f, 1.9f, 0.06f), poleMat);
        CreatePart(ff.transform, "Sail_Main", PrimitiveType.Cube, new Vector3(0.32f, 2.25f, 0f), new Vector3(0.64f, 2.35f, 0.04f), primaryMat, new Vector3(0f, 12f, -4f));
        CreatePart(ff.transform, "Sail_Stripe", PrimitiveType.Cube, new Vector3(0.34f, 2.45f, 0f), new Vector3(0.66f, 0.52f, 0.05f), accentMat, new Vector3(0f, 12f, -4f));
    }

    private static void CreateFloatingJetSkiPlatformDock(Transform parent, string name, Vector3 startPos, float yaw, int count, Material[] jetMats, Dictionary<string, Material> mats, bool creamDeck = false)
    {
        var dock = new GameObject(name);
        dock.transform.SetParent(parent);
        dock.transform.position = startPos;
        dock.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        float spacing = 2.65f;
        float totalLen = count * spacing + 1.0f;

        // Modular interlocking floating walkway strip behind the drive-on ports
        CreatePart(dock.transform, "Floating_Walkway", PrimitiveType.Cube,
            new Vector3((count - 1) * spacing * 0.5f, 0.14f, 1.95f),
            new Vector3(totalLen, 0.28f, 1.45f), creamDeck ? mats["platformCream"] : mats["platformGrey"]);

        for (int i = 0; i < count; i++)
        {
            float px = i * spacing;
            // Drive-on modular plastic floating dock bay (blue/grey or cream/white!)
            CreatePart(dock.transform, $"FloatBay_{i + 1}", PrimitiveType.Cube,
                new Vector3(px, 0.12f, -0.35f),
                new Vector3(2.25f, 0.24f, 3.65f), creamDeck ? mats["platformCream"] : ((i % 2 == 0) ? mats["platformBlue"] : mats["platformGrey"]));
            CreatePart(dock.transform, $"FloatBumper_{i + 1}", PrimitiveType.Cube,
                new Vector3(px, 0.26f, 1.35f),
                new Vector3(2.15f, 0.10f, 0.28f), mats["yellow"]);

            // Sleek 3D Yamaha / Sea-Doo jet ski parked neatly on top of the floating drive-on platform!
            Vector3 jetWorld = dock.transform.TransformPoint(new Vector3(px, 0.24f, -0.25f));
            CreateJetSki(dock.transform, $"Platform_JetSki_{i + 1}", jetWorld, yaw + 180f, jetMats[i % jetMats.Length], mats, i % 2 == 1);
        }
    }

    private static void BuildJetSkiToursWestSpurBase(Transform parent, Dictionary<string, Material> mats)
    {
        // Exact audited alignment on Contradic de Ponent inner SE flank: (-78,-128) -> (-54,-118), centered at (-65.5, -123.5), yaw = -23° (facing SSE into the harbor basin!)
        var spurRoot = new GameObject("JetSkiTours_WestSpur_Floating_Base");
        spurRoot.transform.SetParent(parent);

        // Connecting coastal pier walkway from NW Rampa/Quay (-42, -64) along the west breakwater down to the Jet Ski Tours floating base!
        Vector3[] connectPath =
        {
            new Vector3(-41.5f, LandY + 0.06f, -64.5f),
            new Vector3(-47.0f, LandY + 0.06f, -80.0f),
            new Vector3(-53.5f, LandY + 0.06f, -100.0f),
            new Vector3(-58.5f, LandY + 0.06f, -116.5f)
        };
        for (int i = 0; i < connectPath.Length - 1; i++)
        {
            CreateBoxSegment(spurRoot.transform, $"WestSpur_ConnectingPath_{i}", connectPath[i], connectPath[i + 1], 3.8f, 0.10f, mats["walkway"]);
        }

        // Local calibrated frame centered at (-65.5, LandY, -123.5), yaw = -23°:
        // local +X = ENE along the spur, local -Z = SSE facing into the harbor basin, local +Z = NNW boulder backing!
        var baseFrame = new GameObject("WestSpur_Aligned_Frame");
        baseFrame.transform.SetParent(spurRoot.transform);
        baseFrame.transform.position = new Vector3(-65.5f, LandY, -123.5f);
        baseFrame.transform.rotation = Quaternion.Euler(0f, -23f, 0f);

        // 1. Tan coastal limestone boulder backing along local +Z (outer rocky breakwater arm extending to Faro Rojo!)
        for (int b = 0; b < 30; b++)
        {
            float bx = Mathf.Lerp(-44.0f, 16.0f, b / 29f);
            float bz = 3.2f + (b % 3) * 2.2f;
            float sx = 2.8f + (b % 4) * 0.65f;
            float sy = 1.6f + (b % 3) * 0.45f;
            float sz = 2.5f + ((b + 1) % 3) * 0.6f;
            CreatePart(baseFrame.transform, $"Spur_Boulder_{b + 1}", PrimitiveType.Cube,
                new Vector3(bx, sy * 0.42f, bz),
                new Vector3(sx, sy, sz),
                (b % 3 == 0) ? mats["seawall"] : mats["boulderRock"],
                new Vector3((b * 13) % 24 - 12, b * 29f, (b * 17) % 20 - 10));
        }

        // 2. Bright green artificial turf terrace (26.5m x 4.8m) + timber boardwalk edge facing the harbor basin (-Z)
        CreatePart(baseFrame.transform, "Spur_Artificial_Turf", PrimitiveType.Cube, new Vector3(0f, 0.08f, -0.5f), new Vector3(28.0f, 0.14f, 5.2f), mats["turfGreen"]);
        CreatePart(baseFrame.transform, "Spur_Timber_Edge", PrimitiveType.Cube, new Vector3(0f, 0.12f, -3.5f), new Vector3(28.5f, 0.16f, 1.6f), mats["wood"]);

        // 3. Long brown wooden pergola with red & white chill-out lounge poufs underneath + 2 rustic wooden cabins flanking it!
        CreateWoodenPergola(baseFrame.transform, "Spur_Lounge_Pergola", baseFrame.transform.TransformPoint(new Vector3(0f, 0.14f, -0.4f)), -23f, 17.5f, 4.4f, 2.75f, mats);
        for (int s = 0; s < 7; s++)
        {
            float sx = -7.2f + s * 2.4f;
            CreatePart(baseFrame.transform, $"Lounge_Pouf_{s + 1}", PrimitiveType.Cube,
                new Vector3(sx, 0.48f, -0.4f),
                new Vector3(1.10f, 0.62f, 1.10f),
                (s % 2 == 0) ? mats["boatRed"] : mats["white"]);
        }

        CreatePart(baseFrame.transform, "WestCabin_Body", PrimitiveType.Cube, new Vector3(-11.8f, 1.45f, 0.2f), new Vector3(3.8f, 2.7f, 3.4f), mats["wood"]);
        CreatePart(baseFrame.transform, "WestCabin_Roof", PrimitiveType.Cube, new Vector3(-11.8f, 2.90f, 0.2f), new Vector3(4.2f, 0.22f, 3.8f), mats["mahoganyWood"]);
        CreatePart(baseFrame.transform, "EastCabin_Body", PrimitiveType.Cube, new Vector3(11.8f, 1.50f, 0.2f), new Vector3(4.2f, 2.85f, 3.6f), mats["wood"]);
        CreatePart(baseFrame.transform, "EastCabin_Roof", PrimitiveType.Cube, new Vector3(11.8f, 3.02f, 0.2f), new Vector3(4.6f, 0.22f, 4.0f), mats["mahoganyWood"]);

        // 4. Three curved rows of 18 stylized white/lime-green/blue/yellow Yamaha jet skis on cream floating drive-on platforms facing SE into the harbor basin!
        Material[] yamahaMats = { mats["jetLime"], mats["jetLime"], mats["jetLime"], mats["yellow"], mats["boatBlue"], mats["jetLime"] };
        Vector3 rowWestStart = baseFrame.transform.TransformPoint(new Vector3(-20.5f, -LandY + 0.16f, -7.2f));
        Vector3 rowMidStart = baseFrame.transform.TransformPoint(new Vector3(-7.5f, -LandY + 0.16f, -6.8f));
        Vector3 rowEastStart = baseFrame.transform.TransformPoint(new Vector3(13.8f, -LandY + 0.16f, -7.2f));
        CreateFloatingJetSkiPlatformDock(spurRoot.transform, "Spur_FloatingDock_WestRow", rowWestStart, -12f, 5, yamahaMats, mats, true);
        CreateFloatingJetSkiPlatformDock(spurRoot.transform, "Spur_FloatingDock_CenterRow", rowMidStart, -23f, 8, yamahaMats, mats, true);
        CreateFloatingJetSkiPlatformDock(spurRoot.transform, "Spur_FloatingDock_EastRow", rowEastStart, -36f, 5, yamahaMats, mats, true);
    }

    private static void CreateMediterraneanYacht(Transform parent, string name, Vector3 pos, float yaw, float scaleFactor, Material accentMat, Dictionary<string, Material> mats, int variant = 0)
    {
        string fbxPath;
        float baseY = -0.18f;
        float vScale = scaleFactor;
        switch (Mathf.Abs(variant) % 5)
        {
            case 0:
                fbxPath = $"{ImportsDir}/Boats/Boat_LuxuryYacht_Poly.fbx";
                baseY = -0.18f;
                vScale = scaleFactor * 0.96f;
                break;
            case 1:
                fbxPath = $"{ImportsDir}/Boats/Boat_Salou_SportYacht.fbx";
                baseY = -0.16f;
                break;
            case 2:
                fbxPath = $"{ImportsDir}/Boats/Boat_CabinCruiser_Poly.fbx";
                baseY = -0.14f;
                vScale = scaleFactor * 0.92f;
                break;
            case 3:
                fbxPath = $"{ImportsDir}/Boats/Boat_MotorCruiser_Quat.fbx";
                baseY = -0.16f;
                vScale = scaleFactor * 0.96f;
                break;
            default:
                fbxPath = $"{ImportsDir}/Boats/Boat_FishingTrawler_Poly.fbx";
                baseY = -0.34f;
                vScale = scaleFactor * 0.88f;
                break;
        }

        // If placed elevated on a dry-dock rack (pos.y > 0.5), snap to pos.y instead of waterline!
        float targetY = pos.y > 0.5f ? pos.y : baseY;
        if (TrySpawnNauticalFbx(fbxPath, parent, name, pos, yaw, vScale, targetY, accentMat, mats) != null)
            return;

        // Safe fallback if FBX missing
        var go = new GameObject(name);
        go.transform.SetParent(parent);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        go.transform.localScale = Vector3.one * scaleFactor;
        CreatePart(go.transform, "Hull_Main", PrimitiveType.Cube, new Vector3(0f, 0.48f, -0.4f), new Vector3(2.9f, 1.05f, 6.8f), mats["white"]);
        CreatePart(go.transform, "Waterline_Stripe", PrimitiveType.Cube, new Vector3(0f, 0.34f, -0.2f), new Vector3(2.98f, 0.28f, 7.2f), accentMat);
        CreatePart(go.transform, "Cabin_Lower", PrimitiveType.Cube, new Vector3(0f, 1.48f, 0.35f), new Vector3(2.25f, 0.96f, 3.85f), mats["white"]);
        CreatePart(go.transform, "Cabin_Windshield", PrimitiveType.Cube, new Vector3(0f, 1.56f, 2.18f), new Vector3(2.12f, 0.62f, 0.45f), mats["glass"], new Vector3(-28f, 0f, 0f));
    }

    private static void CreateMediterraneanSailboat(Transform parent, string name, Vector3 pos, float yaw, float scaleFactor, Material accentMat, Dictionary<string, Material> mats, bool racingSailsUp = false)
    {
        string fbxPath = racingSailsUp
            ? $"{ImportsDir}/Boats/Boat_ModernSailboat_Poly.fbx"
            : $"{ImportsDir}/Boats/Boat_Salou_MarinaSloop.fbx";
        // Racing sailboat has a deep underwater keel fin; sink keel naturally below water!
        float baseY = racingSailsUp ? -1.18f : -0.18f;
        float vScale = racingSailsUp ? scaleFactor * 0.92f : scaleFactor;

        if (TrySpawnNauticalFbx(fbxPath, parent, name, pos, yaw, vScale, baseY, accentMat, mats) != null)
            return;

        var go = new GameObject(name);
        go.transform.SetParent(parent);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        go.transform.localScale = Vector3.one * scaleFactor;
        CreatePart(go.transform, "Hull_Main", PrimitiveType.Cube, new Vector3(0f, 0.44f, -0.2f), new Vector3(2.75f, 0.96f, 7.2f), mats["white"]);
        CreatePart(go.transform, "Mast", PrimitiveType.Cylinder, new Vector3(0f, 5.95f, 0.75f), new Vector3(0.13f, 5.1f, 0.13f), mats["metal"]);
    }

    private static void CreateJetSki(Transform parent, string name, Vector3 pos, float yaw, Material accent, Dictionary<string, Material> mats, bool sportVariant = false, float pitchDeg = 0f)
    {
        string fbxPath = sportVariant
            ? $"{ImportsDir}/JetSkis/JetSki_Salou_SportPWC.fbx"
            : $"{ImportsDir}/JetSkis/JetSki_Salou_YamahaPWC.fbx";

        if (TrySpawnNauticalFbx(fbxPath, parent, name, pos, yaw, 1.0f, pos.y, accent, mats, pitchDeg) != null)
            return;

        var go = new GameObject(name);
        go.transform.SetParent(parent);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(pitchDeg, yaw, 0f);
        CreatePart(go.transform, "Hull", PrimitiveType.Cube, new Vector3(0f, 0.24f, 0f), new Vector3(1.25f, 0.48f, 3.1f), mats["white"]);
        CreatePart(go.transform, "Cowling", PrimitiveType.Cube, new Vector3(0f, 0.56f, 0.30f), new Vector3(1.06f, 0.34f, 2.25f), accent);
        CreatePart(go.transform, "Seat", PrimitiveType.Cube, new Vector3(0f, 0.80f, -0.45f), new Vector3(0.52f, 0.28f, 1.35f), mats["darkMetal"]);
    }

    private static void CreateStylizedBoat(Transform parent, string name, Vector3 pos, float yaw, bool sailboat, Material stripeMat, Dictionary<string, Material> mats)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        CreatePart(go.transform, "Hull", PrimitiveType.Cube, new Vector3(0f, 0.45f, 0f), new Vector3(2.8f, 1.0f, 7.2f), mats["white"]);
        CreatePart(go.transform, "Stripe", PrimitiveType.Cube, new Vector3(0f, 0.65f, 0f), new Vector3(2.86f, 0.24f, 7.25f), stripeMat);
        CreatePart(go.transform, "Cabin", PrimitiveType.Cube, new Vector3(0f, 1.25f, -0.5f), new Vector3(1.9f, 0.9f, 3.0f), mats["white"]);
        CreatePart(go.transform, "Windshield", PrimitiveType.Cube, new Vector3(0f, 1.32f, 1.02f), new Vector3(1.72f, 0.55f, 0.18f), mats["glass"], new Vector3(-18f, 0f, 0f));

        if (sailboat)
        {
            CreatePart(go.transform, "Mast", PrimitiveType.Cylinder, new Vector3(0f, 5.4f, 0.4f), new Vector3(0.12f, 4.8f, 0.12f), mats["metal"]);
            CreatePart(go.transform, "Boom", PrimitiveType.Cube, new Vector3(0f, 2.4f, -1.1f), new Vector3(0.10f, 0.12f, 3.2f), mats["metal"]);
        }
    }

    private static void CreateStylizedPalm(Transform parent, string name, Vector3 pos, float height, float rotY, Dictionary<string, Material> mats)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(0f, rotY, 0f);

        int segs = 4;
        float segH = height / segs;
        Vector3 cur = Vector3.zero;
        for (int s = 0; s < segs; s++)
        {
            var trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            trunk.transform.SetParent(go.transform, false);
            float lean = s * 0.16f;
            trunk.transform.localPosition = cur + new Vector3(lean, segH * 0.5f, 0f);
            trunk.transform.localRotation = Quaternion.Euler(0f, 0f, -s * 4.5f);
            float r = Mathf.Lerp(0.45f, 0.26f, s / (float)segs);
            trunk.transform.localScale = new Vector3(r, segH * 0.55f, r);
            trunk.GetComponent<Renderer>().sharedMaterial = mats["trunk"];
            cur += new Vector3(lean * 0.5f, segH, 0f);
        }

        for (int f = 0; f < 8; f++)
        {
            float angle = f * (360f / 8f);
            var frondPivot = new GameObject($"Frond_{f}");
            frondPivot.transform.SetParent(go.transform, false);
            frondPivot.transform.localPosition = cur;
            frondPivot.transform.localRotation = Quaternion.Euler(22f, angle, 0f);

            var leaf = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leaf.transform.SetParent(frondPivot.transform, false);
            leaf.transform.localPosition = new Vector3(0f, 0f, 1.75f);
            leaf.transform.localScale = new Vector3(0.85f, 0.14f, 3.4f);
            leaf.GetComponent<Renderer>().sharedMaterial = (f % 2 == 0) ? mats["leaf"] : mats["leafBright"];
        }
    }

    private static void CreateStylizedVehicle(Transform parent, string name, Vector3 pos, float yaw, bool isVan, Material bodyMat, Dictionary<string, Material> mats)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        // Multi-part stylized vehicle with body, windshield, bumpers, headlights & taillights
        CreatePart(go.transform, "Body", PrimitiveType.Cube, new Vector3(0f, isVan ? 1.05f : 0.72f, 0f),
            isVan ? new Vector3(2.0f, 1.55f, 4.6f) : new Vector3(1.86f, 0.78f, 4.2f), bodyMat);
        CreatePart(go.transform, "Bumper_Front", PrimitiveType.Cube, new Vector3(0f, 0.42f, 2.30f), new Vector3(2.04f, 0.28f, 0.22f), mats["darkMetal"]);
        CreatePart(go.transform, "Bumper_Rear", PrimitiveType.Cube, new Vector3(0f, 0.42f, -2.30f), new Vector3(2.04f, 0.28f, 0.22f), mats["darkMetal"]);
        CreatePart(go.transform, "Headlight_L", PrimitiveType.Cube, new Vector3(-0.68f, 0.76f, 2.31f), new Vector3(0.36f, 0.20f, 0.08f), mats["lampGlow"]);
        CreatePart(go.transform, "Headlight_R", PrimitiveType.Cube, new Vector3(0.68f, 0.76f, 2.31f), new Vector3(0.36f, 0.20f, 0.08f), mats["lampGlow"]);
        CreatePart(go.transform, "Taillight_L", PrimitiveType.Cube, new Vector3(-0.72f, 0.84f, -2.31f), new Vector3(0.28f, 0.34f, 0.08f), mats["redSign"]);
        CreatePart(go.transform, "Taillight_R", PrimitiveType.Cube, new Vector3(0.72f, 0.84f, -2.31f), new Vector3(0.28f, 0.34f, 0.08f), mats["redSign"]);

        if (isVan)
        {
            CreatePart(go.transform, "Van_Windshield", PrimitiveType.Cube, new Vector3(0f, 1.38f, 2.28f), new Vector3(1.76f, 0.68f, 0.14f), mats["glass"]);
            CreatePart(go.transform, "Van_RearGlass", PrimitiveType.Cube, new Vector3(0f, 1.42f, -2.28f), new Vector3(1.62f, 0.56f, 0.14f), mats["glass"]);
        }
        else
        {
            CreatePart(go.transform, "Car_Cabin", PrimitiveType.Cube, new Vector3(0f, 1.34f, -0.2f), new Vector3(1.58f, 0.58f, 2.25f), mats["glass"]);
            CreatePart(go.transform, "Car_Roof", PrimitiveType.Cube, new Vector3(0f, 1.65f, -0.2f), new Vector3(1.54f, 0.09f, 2.10f), bodyMat);
        }

        float[] xs = { -0.95f, 0.95f };
        float[] zs = { -1.35f, 1.35f };
        foreach (var x in xs)
        foreach (var z in zs)
        {
            CreatePart(go.transform, $"Wheel_{x}_{z}", PrimitiveType.Cylinder, new Vector3(x, 0.35f, z), new Vector3(0.65f, 0.16f, 0.65f), mats["darkMetal"], new Vector3(0f, 0f, 90f));
        }
    }

    // ==================== POLYGON MESH EXTRUSION UTILITIES ====================

    private static List<Pt2> ScalePolygonAboutCenter(List<Pt2> pts, Pt2 center, float factor)
    {
        var res = new List<Pt2>(pts.Count);
        foreach (var p in pts)
        {
            res.Add(new Pt2
            {
                x = center.x + (p.x - center.x) * factor,
                z = center.z + (p.z - center.z) * factor
            });
        }
        return res;
    }

    private static GameObject CreateMeshGO(string name, Transform parent, Mesh mesh, Material topMat, Material sideMat)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = new[] { topMat, sideMat };
        go.AddComponent<MeshCollider>().sharedMesh = mesh;
        return go;
    }

    private static Mesh CreateRealOrthoGroundOverlayMesh(
        string assetName,
        List<Pt2> rawPoly,
        float yTop,
        float orthoMinX,
        float orthoMaxX,
        float orthoMinZ,
        float orthoMaxZ,
        float insetMargin)
    {
        var poly = new List<Vector2>();
        foreach (var p in rawPoly)
        {
            var v = new Vector2(p.x, p.z);
            if (poly.Count == 0 || Vector2.Distance(poly[poly.Count - 1], v) > 0.1f)
                poly.Add(v);
        }
        if (poly.Count > 2 && Vector2.Distance(poly[0], poly[poly.Count - 1]) < 0.1f)
            poly.RemoveAt(poly.Count - 1);
        if (poly.Count < 3) return null;

        if (SignedArea(poly) < 0f) poly.Reverse();
        var ears = TriangulateCCW(poly);

        float clipMinX = orthoMinX + insetMargin;
        float clipMaxX = orthoMaxX - insetMargin;
        float clipMinZ = orthoMinZ + insetMargin;
        float clipMaxZ = orthoMaxZ - insetMargin;
        float spanX = orthoMaxX - orthoMinX;
        float spanZ = orthoMaxZ - orthoMinZ;

        var verts = new List<Vector3>();
        var norms = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();

        for (int i = 0; i < ears.Count; i += 3)
        {
            var tri = new List<Vector2>(7) { poly[ears[i]], poly[ears[i + 1]], poly[ears[i + 2]] };
            tri = ClipConvexPolyAxis(tri, true, true, clipMinX);
            tri = ClipConvexPolyAxis(tri, true, false, clipMaxX);
            tri = ClipConvexPolyAxis(tri, false, true, clipMinZ);
            tri = ClipConvexPolyAxis(tri, false, false, clipMaxZ);
            if (tri.Count < 3) continue;

            int baseIdx = verts.Count;
            for (int k = 0; k < tri.Count; k++)
            {
                Vector2 pt = tri[k];
                verts.Add(new Vector3(pt.x, yTop, pt.y));
                norms.Add(Vector3.up);
                uvs.Add(new Vector2((pt.x - orthoMinX) / spanX, (pt.y - orthoMinZ) / spanZ));
            }
            for (int k = 1; k < tri.Count - 1; k++)
            {
                // Keep upward-facing (+Y) winding matching CreateExtrudedPolygonMesh
                tris.Add(baseIdx);
                tris.Add(baseIdx + k + 1);
                tris.Add(baseIdx + k);
            }
        }

        if (tris.Count == 0) return null;

        var mesh = new Mesh { name = assetName };
        if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.SetNormals(norms);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();

        string path = $"{MeshDir}/{assetName}.asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null) AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    private static List<Vector2> ClipConvexPolyAxis(List<Vector2> input, bool isX, bool keepGreater, float edge)
    {
        var output = new List<Vector2>(input.Count + 2);
        if (input.Count == 0) return output;

        Vector2 s = input[input.Count - 1];
        float sVal = isX ? s.x : s.y;
        bool sInside = keepGreater ? (sVal >= edge) : (sVal <= edge);

        for (int i = 0; i < input.Count; i++)
        {
            Vector2 e = input[i];
            float eVal = isX ? e.x : e.y;
            bool eInside = keepGreater ? (eVal >= edge) : (eVal <= edge);

            if (eInside)
            {
                if (!sInside)
                {
                    float denom = (eVal - sVal);
                    float t = Mathf.Abs(denom) > 1e-6f ? (edge - sVal) / denom : 0f;
                    output.Add(Vector2.Lerp(s, e, Mathf.Clamp01(t)));
                }
                output.Add(e);
            }
            else if (sInside)
            {
                float denom = (eVal - sVal);
                float t = Mathf.Abs(denom) > 1e-6f ? (edge - sVal) / denom : 0f;
                output.Add(Vector2.Lerp(s, e, Mathf.Clamp01(t)));
            }

            s = e;
            sVal = eVal;
            sInside = eInside;
        }
        return output;
    }

    private static Mesh CreateExtrudedPolygonMesh(string assetName, List<Pt2> rawPoly, float yBottom, float yTop)
    {
        var poly = new List<Vector2>();
        foreach (var p in rawPoly)
        {
            var v = new Vector2(p.x, p.z);
            if (poly.Count == 0 || Vector2.Distance(poly[poly.Count - 1], v) > 0.1f)
                poly.Add(v);
        }
        if (poly.Count > 2 && Vector2.Distance(poly[0], poly[poly.Count - 1]) < 0.1f)
            poly.RemoveAt(poly.Count - 1);

        if (SignedArea(poly) < 0f) poly.Reverse();

        int n = poly.Count;
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var topTris = new List<int>();
        var sideTris = new List<int>();

        for (int i = 0; i < n; i++)
        {
            verts.Add(new Vector3(poly[i].x, yTop, poly[i].y));
            uvs.Add(new Vector2(poly[i].x * 0.1f, poly[i].y * 0.1f));
        }

        var ears = TriangulateCCW(poly);
        for (int i = 0; i < ears.Count; i += 3)
        {
            topTris.Add(ears[i]);
            topTris.Add(ears[i + 2]);
            topTris.Add(ears[i + 1]);
        }

        for (int i = 0; i < n; i++)
        {
            Vector2 a = poly[i];
            Vector2 b = poly[(i + 1) % n];
            float segLen = Vector2.Distance(a, b);
            int baseIdx = verts.Count;

            verts.Add(new Vector3(a.x, yBottom, a.y));
            verts.Add(new Vector3(b.x, yBottom, b.y));
            verts.Add(new Vector3(b.x, yTop, b.y));
            verts.Add(new Vector3(a.x, yTop, a.y));

            uvs.Add(new Vector2(0, 0));
            uvs.Add(new Vector2(segLen * 0.2f, 0));
            uvs.Add(new Vector2(segLen * 0.2f, (yTop - yBottom) * 0.2f));
            uvs.Add(new Vector2(0, (yTop - yBottom) * 0.2f));

            sideTris.Add(baseIdx + 0);
            sideTris.Add(baseIdx + 2);
            sideTris.Add(baseIdx + 1);
            sideTris.Add(baseIdx + 0);
            sideTris.Add(baseIdx + 3);
            sideTris.Add(baseIdx + 2);
        }

        var mesh = new Mesh { name = assetName };
        if (verts.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.subMeshCount = 2;
        mesh.SetTriangles(topTris, 0);
        mesh.SetTriangles(sideTris, 1);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();

        string meshPath = $"{MeshDir}/{assetName}.asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        if (existing != null) AssetDatabase.DeleteAsset(meshPath);
        AssetDatabase.CreateAsset(mesh, meshPath);
        return mesh;
    }

    private static float SignedArea(List<Vector2> poly)
    {
        float a = 0f;
        for (int i = 0; i < poly.Count; i++)
        {
            var p1 = poly[i];
            var p2 = poly[(i + 1) % poly.Count];
            a += p1.x * p2.y - p2.x * p1.y;
        }
        return 0.5f * a;
    }

    private static List<int> TriangulateCCW(List<Vector2> poly)
    {
        var tris = new List<int>();
        int n = poly.Count;
        if (n < 3) return tris;

        var idx = new List<int>(n);
        for (int i = 0; i < n; i++) idx.Add(i);

        int guard = 0;
        while (idx.Count > 3 && guard++ < n * n + 100)
        {
            bool clipped = false;
            for (int i = 0; i < idx.Count; i++)
            {
                int iPrev = idx[(i - 1 + idx.Count) % idx.Count];
                int iCurr = idx[i];
                int iNext = idx[(i + 1) % idx.Count];

                Vector2 a = poly[iPrev], b = poly[iCurr], c = poly[iNext];
                if (Cross(b - a, c - a) <= 1e-6f) continue;

                bool containsAny = false;
                for (int j = 0; j < idx.Count; j++)
                {
                    int test = idx[j];
                    if (test == iPrev || test == iCurr || test == iNext) continue;
                    if (PointInTri(poly[test], a, b, c))
                    {
                        containsAny = true;
                        break;
                    }
                }
                if (containsAny) continue;

                tris.Add(iPrev);
                tris.Add(iCurr);
                tris.Add(iNext);
                idx.RemoveAt(i);
                clipped = true;
                break;
            }
            if (!clipped)
            {
                tris.Add(idx[0]);
                tris.Add(idx[1]);
                tris.Add(idx[2]);
                idx.RemoveAt(1);
            }
        }
        if (idx.Count == 3)
        {
            tris.Add(idx[0]);
            tris.Add(idx[1]);
            tris.Add(idx[2]);
        }
        return tris;
    }

    private static float Cross(Vector2 u, Vector2 v) => u.x * v.y - u.y * v.x;

    private static bool PointInTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float c1 = Cross(b - a, p - a);
        float c2 = Cross(c - b, p - b);
        float c3 = Cross(a - c, p - c);
        return c1 >= -1e-6f && c2 >= -1e-6f && c3 >= -1e-6f;
    }

    // ==================== NAUTICAL PROPS & WORLD-SCALE METRIC UV PASS ====================

    private static GameObject TrySpawnHarborProp(
        string assetPath,
        Transform parent,
        string name,
        Vector3 pos,
        float yaw,
        float targetHeight,
        float groundY,
        Dictionary<string, Material> mats,
        bool disableColliders = false)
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

        // Map every material slot strictly to native URP Lit materials (zero pink Standard shader materials!)
        foreach (var r in renderers)
        {
            var srcMats = r.sharedMaterials;
            var dstMats = new Material[srcMats.Length];
            for (int m = 0; m < srcMats.Length; m++)
            {
                string mn = (srcMats[m] != null ? srcMats[m].name : "").ToLowerInvariant();
                if (mn.Contains("dark")) dstMats[m] = mats["darkMetal"];
                else if (mn.Contains("metal") || mn.Contains("chrome") || mn.Contains("steel") || mn.Contains("grey") || mn.Contains("gray")) dstMats[m] = mats["metal"];
                else if (mn.Contains("blue")) dstMats[m] = mats["blueSign"];
                else if (mn.Contains("red")) dstMats[m] = mats["redSign"];
                else if (mn.Contains("yellow")) dstMats[m] = mats["yellow"];
                else if (mn.Contains("glow") || mn.Contains("lamp")) dstMats[m] = mats["lampGlow"];
                else if (mn.Contains("wood")) dstMats[m] = mats["wood"];
                else if (mn.Contains("rope")) dstMats[m] = mats["rope"];
                else if (mn.Contains("terracotta") || mn.Contains("pot")) dstMats[m] = mats["planterBrown"];
                else if (mn.Contains("soil") || mn.Contains("dirt")) dstMats[m] = mats["soil"];
                else if (mn.Contains("trunk") || mn.Contains("bark")) dstMats[m] = mats["trunk"];
                else if (mn.Contains("leafbright")) dstMats[m] = mats["leafBright"];
                else if (mn.Contains("leaf") || mn.Contains("bush") || mn.Contains("green")) dstMats[m] = mats["leaf"];
                else if (mn.Contains("white")) dstMats[m] = mats["white"];
                else dstMats[m] = mats["darkMetal"];
            }
            r.sharedMaterials = dstMats;
        }

        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
        if (b.size.y > 0.0001f)
        {
            float scale = targetHeight / b.size.y;
            instance.transform.localScale = Vector3.one * scale;
            Bounds b2 = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b2.Encapsulate(renderers[i].bounds);
            Vector3 shift = new Vector3(pos.x - b2.center.x, groundY - b2.min.y, pos.z - b2.center.z);
            instance.transform.position += shift;
        }

        if (disableColliders)
        {
            foreach (var col in instance.GetComponentsInChildren<Collider>(true))
            {
                UnityEngine.Object.DestroyImmediate(col);
            }
        }
        return instance;
    }

    private static void BuildNauticalAndPromenadeProps(Transform parent, Dictionary<string, Material> mats)
    {
        var propsRoot = new GameObject("Salou_Nautical_And_Promenade_Props");
        propsRoot.transform.SetParent(parent);

        // Mirror of audited Lane_Dorimar waypoints for mathematical clearance verification (min >= 3.2m from combat lane!)
        Vector2[] lanePts =
        {
            new Vector2(-83.5f, -203.2f), new Vector2(-64.0f, -209.8f), new Vector2(-30.0f, -214.0f),
            new Vector2( 10.0f, -214.2f), new Vector2( 34.5f, -211.2f), new Vector2( 47.5f, -208.2f),
            new Vector2( 53.5f, -203.5f), new Vector2( 56.4f, -194.0f), new Vector2( 55.6f, -172.0f),
            new Vector2( 49.8f, -138.0f), new Vector2( 43.5f, -104.0f), new Vector2( 38.4f,  -75.5f),
            new Vector2( 32.0f,  -64.5f), new Vector2( 29.6f,  -54.0f), new Vector2( 29.4f,  -45.0f),
            new Vector2( 28.0f,  -38.2f), new Vector2( 20.0f,  -38.2f), new Vector2( 16.5f,  -35.8f),
            new Vector2(  9.5f,  -35.2f), new Vector2(  3.0f,  -36.8f), new Vector2( -2.5f,  -41.5f)
        };

        string propDir = $"{ImportsDir}/HarborProps";
        float groundWalk = LandY + 0.055f;
        float groundAsphalt = LandY + 0.072f;

        // 1. WOODEN PROMENADE BENCHES along curved North Quay facing South over the yachts & sea + SE plaza
        (Vector3 pos, float yaw)[] benchPlacements =
        {
            (new Vector3(-24.5f, groundWalk, -58.2f), 178f),
            (new Vector3(-11.5f, groundWalk, -57.8f), 182f),
            (new Vector3(  1.5f, groundWalk, -58.4f), 188f),
            (new Vector3( 11.2f, groundWalk, -59.2f), 192f),
            (new Vector3( 45.2f, groundAsphalt, -213.4f), 170f),
            (new Vector3( 54.0f, groundAsphalt, -210.2f), 156f),
        };
        for (int i = 0; i < benchPlacements.Length; i++)
        {
            if (!IsClearOfLanesAndClub(benchPlacements[i].pos, lanePts, 3.0f)) continue;
            TrySpawnHarborProp($"{propDir}/Prop_Salou_HarborBench.fbx", propsRoot.transform, $"Harbor_Bench_{i + 1}",
                benchPlacements[i].pos, benchPlacements[i].yaw, 0.86f, benchPlacements[i].pos.y, mats);
        }

        // 2. MODERN MARINA WOOD-AND-STEEL TRASH BINS beside promenade benches & harbor plazas
        Vector3[] binPlacements =
        {
            new Vector3(-22.8f, groundWalk, -58.2f),
            new Vector3( -9.8f, groundWalk, -57.8f),
            new Vector3(  3.2f, groundWalk, -58.5f),
            new Vector3( 14.8f, groundWalk, -59.5f),
            new Vector3( 36.2f, groundAsphalt, -54.5f),
            new Vector3( 56.2f, groundAsphalt, -206.8f),
        };
        for (int i = 0; i < binPlacements.Length; i++)
        {
            if (!IsClearOfLanesAndClub(binPlacements[i], lanePts, 3.0f)) continue;
            TrySpawnHarborProp($"{propDir}/Prop_Salou_MarinaTrashBin.fbx", propsRoot.transform, $"Harbor_TrashBin_{i + 1}",
                binPlacements[i], i * 45f, 0.94f, binPlacements[i].y, mats);
        }

        // 3. POTTED MEDITERRANEAN OLIVE PLANTERS framing the curved North Quay & SE harbor plaza (strictly outside Club Nautic drum!)
        Vector3[] olivePlacements =
        {
            new Vector3(-28.5f, groundWalk, -57.6f),
            new Vector3(-16.5f, groundWalk, -57.4f),
            new Vector3( -4.2f, groundWalk, -57.8f),
            new Vector3(  7.8f, groundWalk, -58.2f),
            new Vector3( 59.5f, groundAsphalt, -200.5f),
            new Vector3( 38.2f, groundAsphalt, -214.0f),
        };
        for (int i = 0; i < olivePlacements.Length; i++)
        {
            if (!IsClearOfLanesAndClub(olivePlacements[i], lanePts, 3.0f)) continue;
            TrySpawnHarborProp($"{propDir}/Prop_Salou_OlivePlanter.fbx", propsRoot.transform, $"Harbor_OlivePlanter_{i + 1}",
                olivePlacements[i], i * 57f, 1.88f, olivePlacements[i].y, mats);
        }

        // 4. RED-AND-WHITE LIFEBUOY EMERGENCY POSTS ("Salvavidas") at key quay safety stations!
        (Vector3 pos, float yaw)[] lifebuoyPlacements =
        {
            (new Vector3(-29.5f, groundWalk, -63.4f), 0f),     // North Quay West
            (new Vector3(  4.5f, groundWalk, -64.4f), 10f),    // North Quay Center-East
            (new Vector3( 34.4f, groundWalk, -72.8f), -78f),   // NE Boat Slipway edge
            (new Vector3( 43.2f, groundWalk, -135.0f), -82f),  // Mid East Quay water edge
            (new Vector3( 52.6f, groundWalk, -196.2f), -50f),  // Boat Crane safety station (on solid stone quay!)
            (new Vector3(-86.2f, groundWalk, -198.2f), 185f),  // Gasolinera Nautica fuel dock
        };
        for (int i = 0; i < lifebuoyPlacements.Length; i++)
        {
            if (!IsClearOfLanesAndClub(lifebuoyPlacements[i].pos, lanePts, 2.8f)) continue;
            TrySpawnHarborProp($"{propDir}/Prop_Salou_LifebuoyPost.fbx", propsRoot.transform, $"Harbor_LifebuoyPost_{i + 1}",
                lifebuoyPlacements[i].pos, lifebuoyPlacements[i].yaw, 1.65f, lifebuoyPlacements[i].pos.y, mats);
        }

        // 5. MARINA ELECTRIC & WATER SERVICE PEDESTALS along East Quay water edge & Southern Espigon inner quay
        Vector3 eqStart = new Vector3(34.2f, groundWalk, -82.0f);
        Vector3 eqEnd = new Vector3(52.0f, groundWalk, -184.0f);
        for (int i = 0; i < 6; i++)
        {
            float t = (i + 0.5f) / 6f;
            Vector3 p = Vector3.Lerp(eqStart, eqEnd, t);
            if (!IsClearOfLanesAndClub(p, lanePts, 2.8f)) continue;
            TrySpawnHarborProp($"{propDir}/Prop_Salou_MarinaPedestal.fbx", propsRoot.transform, $"EastQuay_MarinaPedestal_{i + 1}",
                p, -80f, 1.05f, p.y, mats);
        }
        for (int k = 0; k < 4; k++)
        {
            float t = (k + 0.5f) / 4f;
            float ex = Mathf.Lerp(6.0f, -62.0f, t);
            float ez = Mathf.Lerp(-209.6f, -203.2f, t) - Mathf.Sin(t * Mathf.PI) * 1.6f;
            Vector3 p = new Vector3(ex, groundWalk, ez);
            if (!IsClearOfLanesAndClub(p, lanePts, 2.8f)) continue;
            TrySpawnHarborProp($"{propDir}/Prop_Salou_MarinaPedestal.fbx", propsRoot.transform, $"Espigon_MarinaPedestal_{k + 1}",
                p, 180f, 1.05f, p.y, mats);
        }

        // 6. STAINLESS DOCK CLEATS & COILED MOORING ROPES along North Quay, East Quay & Espigon water edges
        Vector3[] cleatPts =
        {
            new Vector3(-31f, groundWalk, -64.1f), new Vector3(-19f, groundWalk, -63.6f),
            new Vector3( -8f, groundWalk, -63.8f), new Vector3(  3f, groundWalk, -64.8f),
            new Vector3( 14f, groundWalk, -66.8f), new Vector3( 24f, groundWalk, -69.1f),
            new Vector3( 36.2f, groundWalk, -96.0f), new Vector3( 41.2f, groundWalk, -124.0f),
            new Vector3( 46.5f, groundWalk, -154.0f), new Vector3( 51.2f, groundWalk, -180.0f),
            new Vector3(  2.0f, groundWalk, -209.8f), new Vector3(-22.0f, groundWalk, -209.6f),
            new Vector3(-48.0f, groundWalk, -206.8f), new Vector3(-72.0f, groundWalk, -202.2f),
        };
        for (int i = 0; i < cleatPts.Length; i++)
        {
            if (!IsClearOfLanesAndClub(cleatPts[i], lanePts, 2.2f)) continue;
            TrySpawnHarborProp($"{propDir}/Prop_Salou_DockCleat.fbx", propsRoot.transform, $"Quay_DockCleat_{i + 1}",
                cleatPts[i], (i >= 6 && i <= 9) ? 80f : 0f, 0.20f, cleatPts[i].y, mats, disableColliders: true);
            if (i % 2 == 0)
            {
                Vector3 ropeOffset = (i >= 6 && i <= 9) ? new Vector3(0.55f, 0f, 0.65f) : new Vector3(0.65f, 0f, 0.45f);
                TrySpawnHarborProp($"{propDir}/Prop_Salou_CoiledRope.fbx", propsRoot.transform, $"Quay_CoiledRope_{i + 1}",
                    cleatPts[i] + ropeOffset, i * 41f, 0.20f, cleatPts[i].y, mats, disableColliders: true);
            }
        }

        // 7. QUATERNIUS CC0 HARBOR INFRASTRUCTURE: Flush Storm Drains & Cast-Iron Manhole Covers (colliders disabled so zero snagging!)
        Vector3[] manholePts =
        {
            new Vector3(-18.0f, groundWalk, -60.4f),
            new Vector3(  6.0f, groundWalk, -61.8f),
            new Vector3( 29.2f, groundAsphalt, -48.0f),
            new Vector3( 30.8f, groundAsphalt, -24.0f),
            new Vector3( 44.5f, groundAsphalt, -112.0f),
            new Vector3( 52.0f, groundAsphalt, -162.0f),
            new Vector3( 18.0f, groundAsphalt, -212.5f),
            new Vector3(-38.0f, groundAsphalt, -213.2f),
        };
        for (int i = 0; i < manholePts.Length; i++)
        {
            TrySpawnHarborProp($"{propDir}/Prop_ManholeCover.fbx", propsRoot.transform, $"Harbor_Manhole_{i + 1}",
                manholePts[i], i * 30f, 0.045f, manholePts[i].y - 0.008f, mats, disableColliders: true);
        }

        (Vector3 pos, float yaw)[] drainPts =
        {
            (new Vector3(-26.0f, groundWalk, -62.2f), 0f),
            (new Vector3( -2.0f, groundWalk, -62.8f), 8f),
            (new Vector3( 26.8f, groundAsphalt, -56.5f), 82f),
            (new Vector3( 38.2f, groundAsphalt, -92.0f), 80f),
            (new Vector3( 46.8f, groundAsphalt, -142.0f), 80f),
            (new Vector3( 53.6f, groundAsphalt, -182.0f), 80f),
            (new Vector3( -8.0f, groundAsphalt, -211.2f), 2f),
            (new Vector3(-56.0f, groundAsphalt, -206.8f), -12f),
        };
        for (int i = 0; i < drainPts.Length; i++)
        {
            TrySpawnHarborProp($"{propDir}/Prop_Drain.fbx", propsRoot.transform, $"Harbor_StormDrain_{i + 1}",
                drainPts[i].pos, drainPts[i].yaw, 0.04f, drainPts[i].pos.y - 0.006f, mats, disableColliders: true);
        }
    }

    private static bool IsClearOfLanesAndClub(Vector3 pos, Vector2[] lanePts, float minLaneDist)
    {
        Vector2 p = new Vector2(pos.x, pos.z);
        // Never intrude into Club Nautic Ø46.5m circular drum or North podium!
        if (Vector2.Distance(p, new Vector2(-3.7f, -11.0f)) < 27.5f) return false;
        if (p.x > -29f && p.x < 21f && p.y > 6f && p.y < 48f) return false;
        // Keep Player_Spawn & Rift_Terraza_Nautic open
        if (Vector2.Distance(p, new Vector2(-2.5f, -41.5f)) < 4.0f) return false;
        // Mathematical clearance from every segment of Lane_Dorimar
        for (int i = 0; i < lanePts.Length - 1; i++)
        {
            if (DistPointToSegment2D(p, lanePts[i], lanePts[i + 1]) < minLaneDist)
                return false;
        }
        return true;
    }

    private static float DistPointToSegment2D(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float lenSq = ab.sqrMagnitude;
        if (lenSq < 1e-6f) return Vector2.Distance(p, a);
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
        return Vector2.Distance(p, a + ab * t);
    }

    private static void ApplyWorldScaleGroundUVs(Transform[] roots)
    {
        string assetPath = $"{MeshDir}/SalouPort_WorldUV_Boxes.asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
        if (existing != null) AssetDatabase.DeleteAsset(assetPath);

        var meshCache = new Dictionary<string, Mesh>();
        Mesh rootAssetMesh = null;
        int converted = 0;

        foreach (var root in roots)
        {
            if (root == null) continue;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || mf.sharedMesh.name != "Cube") continue;
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || mr.sharedMaterial == null) continue;

                string mName = mr.sharedMaterial.name;
                float tileMeters;
                if (mName == "M_HarborConcrete")
                {
                    tileMeters = 10.0f; // Matches SalouPortLandmass top UV scale (0.1 UV/m)
                }
                else if (mName == "M_AsphaltRoad" || mName == "M_PierWalkway" || mName == "M_TerraceTiles" ||
                         mName == "M_StoneSeawall" || mName == "M_PontoonWood" || mName == "M_PergolaWood" ||
                         mName == "M_CoastalBoulder" || mName == "M_SalouSand" || mName == "M_NauticConcrete" ||
                         mName == "M_StuccoWhite")
                {
                    tileMeters = 5.0f; // Matches CreateExtrudedPolygonMesh side UV scale (0.2 UV/m)
                }
                else
                {
                    continue;
                }

                Vector3 s = mf.transform.lossyScale;
                float qx = Mathf.Max(0.5f, Mathf.Round(Mathf.Abs(s.x) * 2f) * 0.5f);
                float qy = Mathf.Max(0.25f, Mathf.Round(Mathf.Abs(s.y) * 4f) * 0.25f);
                float qz = Mathf.Max(0.5f, Mathf.Round(Mathf.Abs(s.z) * 2f) * 0.5f);

                string key = $"UVBox_{tileMeters:F0}_{qx:F1}_{qy:F2}_{qz:F1}";
                if (!meshCache.TryGetValue(key, out var uvMesh))
                {
                    uvMesh = CreateWorldUVUnitCubeMesh(key, qx / tileMeters, qy / tileMeters, qz / tileMeters);
                    if (rootAssetMesh == null)
                    {
                        rootAssetMesh = uvMesh;
                        AssetDatabase.CreateAsset(rootAssetMesh, assetPath);
                    }
                    else
                    {
                        AssetDatabase.AddObjectToAsset(uvMesh, rootAssetMesh);
                    }
                    meshCache[key] = uvMesh;
                }

                mf.sharedMesh = uvMesh;
                converted++;
            }
        }

        Debug.Log($"[SalouPortBuilder] Applied world-scale metric UVs + tangents to {converted} harbor ground/wall/pontoon cubes ({meshCache.Count} shared meshes).");
    }

    private static Mesh CreateWorldUVUnitCubeMesh(string name, float ux, float uy, float uz)
    {
        var verts = new Vector3[24]
        {
            // Top (+Y)
            new Vector3(-0.5f,  0.5f, -0.5f), new Vector3(-0.5f,  0.5f,  0.5f),
            new Vector3( 0.5f,  0.5f,  0.5f), new Vector3( 0.5f,  0.5f, -0.5f),
            // Bottom (-Y)
            new Vector3(-0.5f, -0.5f,  0.5f), new Vector3(-0.5f, -0.5f, -0.5f),
            new Vector3( 0.5f, -0.5f, -0.5f), new Vector3( 0.5f, -0.5f,  0.5f),
            // Front (-Z)
            new Vector3(-0.5f, -0.5f, -0.5f), new Vector3(-0.5f,  0.5f, -0.5f),
            new Vector3( 0.5f,  0.5f, -0.5f), new Vector3( 0.5f, -0.5f, -0.5f),
            // Back (+Z)
            new Vector3( 0.5f, -0.5f,  0.5f), new Vector3( 0.5f,  0.5f,  0.5f),
            new Vector3(-0.5f,  0.5f,  0.5f), new Vector3(-0.5f, -0.5f,  0.5f),
            // Left (-X)
            new Vector3(-0.5f, -0.5f,  0.5f), new Vector3(-0.5f,  0.5f,  0.5f),
            new Vector3(-0.5f,  0.5f, -0.5f), new Vector3(-0.5f, -0.5f, -0.5f),
            // Right (+X)
            new Vector3( 0.5f, -0.5f, -0.5f), new Vector3( 0.5f,  0.5f, -0.5f),
            new Vector3( 0.5f,  0.5f,  0.5f), new Vector3( 0.5f, -0.5f,  0.5f),
        };

        var normals = new Vector3[24]
        {
            Vector3.up, Vector3.up, Vector3.up, Vector3.up,
            Vector3.down, Vector3.down, Vector3.down, Vector3.down,
            Vector3.back, Vector3.back, Vector3.back, Vector3.back,
            Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward,
            Vector3.left, Vector3.left, Vector3.left, Vector3.left,
            Vector3.right, Vector3.right, Vector3.right, Vector3.right,
        };

        var uvs = new Vector2[24]
        {
            // Top (+Y): width X, length Z
            new Vector2(0f, 0f), new Vector2(0f, uz), new Vector2(ux, uz), new Vector2(ux, 0f),
            // Bottom (-Y)
            new Vector2(0f, 0f), new Vector2(0f, uz), new Vector2(ux, uz), new Vector2(ux, 0f),
            // Front (-Z): width X, height Y
            new Vector2(0f, 0f), new Vector2(0f, uy), new Vector2(ux, uy), new Vector2(ux, 0f),
            // Back (+Z)
            new Vector2(0f, 0f), new Vector2(0f, uy), new Vector2(ux, uy), new Vector2(ux, 0f),
            // Left (-X): length Z, height Y
            new Vector2(0f, 0f), new Vector2(0f, uy), new Vector2(uz, uy), new Vector2(uz, 0f),
            // Right (+X)
            new Vector2(0f, 0f), new Vector2(0f, uy), new Vector2(uz, uy), new Vector2(uz, 0f),
        };

        var tris = new int[36];
        for (int face = 0; face < 6; face++)
        {
            int vi = face * 4;
            int ti = face * 6;
            tris[ti + 0] = vi + 0;
            tris[ti + 1] = vi + 1;
            tris[ti + 2] = vi + 2;
            tris[ti + 3] = vi + 0;
            tris[ti + 4] = vi + 2;
            tris[ti + 5] = vi + 3;
        }

        var mesh = new Mesh { name = name };
        mesh.vertices = verts;
        mesh.normals = normals;
        mesh.uv = uvs;
        mesh.triangles = tris;
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        return mesh;
    }
}
