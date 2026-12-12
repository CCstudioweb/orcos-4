using System.IO;
using Orcos4.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class NavajillaWeaponBuilder
{
    private const string WeaponsMatDir = "Assets/Materials/Weapons";
    private const string WeaponsModelDir = "Assets/Models/Weapons";
    private const string WeaponsPrefabDir = "Assets/Prefabs/Weapons";
    private const string HeroPrefabDir = "Assets/Prefabs/Characters";
    private const string NavajillaPrefabPath = "Assets/Prefabs/Weapons/PF_Weapon_Navajilla.prefab";
    private const string BladeMeshPath = "Assets/Models/Weapons/Msh_Navajilla_StilettoBlade.asset";
    private const string HandleMeshPath = "Assets/Models/Weapons/Msh_Navajilla_HandleScales.asset";

    [MenuItem("Orcos 4/Build & Wire Navajilla Weapon")]
    public static void BuildAndWireNavajillaWeapon()
    {
        EnsureDirectories();

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            Debug.LogError("[NavajillaWeaponBuilder] Universal Render Pipeline/Lit shader not found!");
            return;
        }

        // Inspect existing weapons to match right-hand WeaponSocket_R forward blade axis (never backwards!)
        float bladeDirSign = DetectExistingWeaponForwardZSign();

        Material matHandle = CreateOrUpdateUrpMat("M_Weapon_Navajilla_Handle", new Color(0.38f, 0.08f, 0.10f, 1f), 0.44f, 0.06f, urpLit);
        Material matBrass = CreateOrUpdateUrpMat("M_Weapon_Navajilla_Brass", new Color(0.95f, 0.74f, 0.22f, 1f), 0.80f, 0.92f, urpLit);
        Material matSteel = CreateOrUpdateUrpMat("M_Weapon_Navajilla_Steel", new Color(0.88f, 0.93f, 0.98f, 1f), 0.93f, 0.96f, urpLit);
        Material matSpine = CreateOrUpdateUrpMat("M_Weapon_Navajilla_Spine", new Color(0.30f, 0.34f, 0.40f, 1f), 0.68f, 0.86f, urpLit);

        Mesh bladeMesh = CreateOrUpdateMeshAsset(BladeMeshPath, BuildStilettoBladeMesh(bladeDirSign));
        Mesh handleMesh = CreateOrUpdateMeshAsset(HandleMeshPath, BuildContouredHandleMesh(bladeDirSign));

        var root = new GameObject("PF_Weapon_Navajilla");
        root.transform.localPosition = Vector3.zero;
        root.transform.localRotation = Quaternion.identity;

        // 1. Sleek contoured crimson-darkwood pocket-knife handle scales (centered at hand grip Z = 0)
        AddMeshChild(root.transform, "Navajilla_HandleScales", handleMesh, matHandle);

        // 2. Dark brushed steel folding spine / lockback spring along the back of the handle
        AddPrimitiveChild(
            root.transform,
            "Navajilla_LockbackSpine",
            PrimitiveType.Cube,
            new Vector3(0f, 0.024f, -0.015f * bladeDirSign),
            new Vector3(0.022f, 0.014f, 0.24f),
            Vector3.zero,
            matSpine);

        // 3. Gold brass front pivot bolster + rear pommel bolster + decorative folding rivets
        AddPrimitiveChild(
            root.transform,
            "Navajilla_FrontBolster",
            PrimitiveType.Cylinder,
            new Vector3(0f, 0f, 0.105f * bladeDirSign),
            new Vector3(0.056f, 0.040f, 0.064f),
            new Vector3(90f, 0f, 0f),
            matBrass);

        AddPrimitiveChild(
            root.transform,
            "Navajilla_FrontGuardFlange",
            PrimitiveType.Cube,
            new Vector3(0f, -0.008f, 0.125f * bladeDirSign),
            new Vector3(0.058f, 0.072f, 0.026f),
            Vector3.zero,
            matBrass);

        AddPrimitiveChild(
            root.transform,
            "Navajilla_RearBolster",
            PrimitiveType.Cylinder,
            new Vector3(0f, 0.002f, -0.145f * bladeDirSign),
            new Vector3(0.052f, 0.036f, 0.058f),
            new Vector3(90f, 0f, 0f),
            matBrass);

        // Brass pivot pin + 2 handle scale rivets on both sides
        AddPrimitiveChild(
            root.transform,
            "Navajilla_PivotPin",
            PrimitiveType.Cylinder,
            new Vector3(0f, 0.004f, 0.105f * bladeDirSign),
            new Vector3(0.018f, 0.032f, 0.018f),
            new Vector3(0f, 0f, 90f),
            matSteel);

        AddPrimitiveChild(
            root.transform,
            "Navajilla_Rivet_Front",
            PrimitiveType.Cylinder,
            new Vector3(0f, 0.002f, 0.025f * bladeDirSign),
            new Vector3(0.012f, 0.027f, 0.012f),
            new Vector3(0f, 0f, 90f),
            matBrass);

        AddPrimitiveChild(
            root.transform,
            "Navajilla_Rivet_Rear",
            PrimitiveType.Cylinder,
            new Vector3(0f, 0.002f, -0.068f * bladeDirSign),
            new Vector3(0.012f, 0.027f, 0.012f),
            new Vector3(0f, 0f, 90f),
            matBrass);

        // 4. Gleaming tapered metallic steel stiletto blade pointing forward along bladeDirSign * Z!
        AddMeshChild(root.transform, "Navajilla_StilettoBlade", bladeMesh, matSteel);

        // Brass thumb stud near ricasso for authentic folding switchblade silhouette
        AddPrimitiveChild(
            root.transform,
            "Navajilla_ThumbStud",
            PrimitiveType.Cylinder,
            new Vector3(0f, 0.020f, 0.195f * bladeDirSign),
            new Vector3(0.013f, 0.020f, 0.013f),
            new Vector3(0f, 0f, 90f),
            matBrass);

        // 5. TipSocket right at the razor stiletto point
        var tipGo = new GameObject("TipSocket");
        tipGo.transform.SetParent(root.transform, false);
        tipGo.transform.localPosition = new Vector3(0f, 0.006f, 0.60f * bladeDirSign);
        tipGo.transform.localRotation = Quaternion.identity;

        // Attach NavajillaWeapon component with exact specs
        var weapon = root.AddComponent<NavajillaWeapon>();
        weapon.weaponDisplayName = "Navajilla Gitana";
        weapon.category = WeaponCategory.Melee;
        weapon.primaryAbilityName = "Estocada Rápida";
        weapon.secondaryAbilityName = "¡Dame el móvil!";
        weapon.primaryCooldown = 0.24f;
        weapon.secondaryCooldown = 4.5f;
        weapon.secondaryManaCost = 28f;
        weapon.gripPositionOffset = Vector3.zero;
        weapon.gripEulerOffset = Vector3.zero;
        weapon.tipSocket = tipGo.transform;

        GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, NavajillaPrefabPath);
        Object.DestroyImmediate(root);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        if (savedPrefab == null)
        {
            Debug.LogError($"[NavajillaWeaponBuilder] Failed to save prefab at {NavajillaPrefabPath}!");
            return;
        }

        // Wire onto HeroSquadSwitcher and any HeroCombatAndLoadout in currently open PortDeSalou.unity scene
        int wiredSwitchers = 0;
        int wiredSceneCombats = 0;
        int wiredHeroPrefabs = 0;

        HeroSquadSwitcher[] switchers = Object.FindObjectsByType<HeroSquadSwitcher>();
        for (int i = 0; i < switchers.Length; i++)
        {
            if (switchers[i] == null) continue;
            switchers[i].navajillaWeaponPrefab = savedPrefab;
            EditorUtility.SetDirty(switchers[i]);
            wiredSwitchers++;
        }

        HeroCombatAndLoadout[] sceneCombats = Object.FindObjectsByType<HeroCombatAndLoadout>();
        for (int i = 0; i < sceneCombats.Length; i++)
        {
            if (sceneCombats[i] == null) continue;
            sceneCombats[i].navajillaWeaponPrefab = savedPrefab;
            EditorUtility.SetDirty(sceneCombats[i]);
            wiredSceneCombats++;
        }

        // Also wire onto any hero prefabs in Assets/Prefabs/Characters that have HeroCombatAndLoadout
        if (AssetDatabase.IsValidFolder(HeroPrefabDir))
        {
            string[] heroGuids = AssetDatabase.FindAssets("PF_Hero_", new[] { HeroPrefabDir });
            for (int i = 0; i < heroGuids.Length; i++)
            {
                string hp = AssetDatabase.GUIDToAssetPath(heroGuids[i]);
                var heroAsset = AssetDatabase.LoadAssetAtPath<GameObject>(hp);
                if (heroAsset == null) continue;
                var hc = heroAsset.GetComponent<HeroCombatAndLoadout>();
                if (hc != null)
                {
                    using (var scope = new PrefabUtility.EditPrefabContentsScope(hp))
                    {
                        var editCombat = scope.prefabContentsRoot.GetComponent<HeroCombatAndLoadout>();
                        if (editCombat != null)
                        {
                            editCombat.navajillaWeaponPrefab = savedPrefab;
                            wiredHeroPrefabs++;
                        }
                    }
                }
            }
        }

        EditorSceneManager.MarkAllScenesDirty();
        EditorSceneManager.SaveOpenScenes();
        AssetDatabase.SaveAssets();

        Debug.Log(
            $"[NavajillaWeaponBuilder] Built {NavajillaPrefabPath} (bladeAxisZ={(bladeDirSign < 0f ? "-Z" : "+Z")}, TipSocketZ={0.60f * bladeDirSign:F2}). " +
            $"Wired HeroSquadSwitcher={wiredSwitchers}, Scene HeroCombatAndLoadout={wiredSceneCombats}, HeroPrefabs={wiredHeroPrefabs}. Scene saved!");
    }

    private static float DetectExistingWeaponForwardZSign()
    {
        string[] refPaths =
        {
            $"{WeaponsPrefabDir}/PF_Weapon_Melee.prefab",
            $"{WeaponsPrefabDir}/PF_Weapon_GiantCigarette.prefab"
        };

        for (int i = 0; i < refPaths.Length; i++)
        {
            var pf = AssetDatabase.LoadAssetAtPath<GameObject>(refPaths[i]);
            if (pf == null) continue;

            Transform tip = FindChildByName(pf.transform, "TipSocket");
            if (tip != null && Mathf.Abs(tip.localPosition.z) > 0.1f)
            {
                return Mathf.Sign(tip.localPosition.z);
            }
        }

        // Default matching Blender bakeAxisConversion -> WeaponSocket_R (-Z is forward/tip!)
        return -1f;
    }

    /// <summary>
    /// Builds a sleek stylized diamond-section stiletto blade with a crisp spine, bevel edge,
    /// clip-point taper, and sharp needle tip extending along zSign * Z from 0.13m to 0.60m.
    /// </summary>
    private static Mesh BuildStilettoBladeMesh(float zSign)
    {
        var mesh = new Mesh { name = "Msh_Navajilla_StilettoBlade" };

        // Cross-section stations along blade length (z, halfWidthX, topSpineY, bottomEdgeY, midRidgeY)
        Vector3[] v =
        {
            // Station 0: Ricasso base (z = 0.13)
            new Vector3( 0.000f,  0.025f, 0.130f * zSign), // 0 top spine
            new Vector3( 0.011f,  0.004f, 0.130f * zSign), // 1 right ridge
            new Vector3( 0.000f, -0.022f, 0.130f * zSign), // 2 bottom edge
            new Vector3(-0.011f,  0.004f, 0.130f * zSign), // 3 left ridge

            // Station 1: Mid-belly (z = 0.34, slight stiletto flare)
            new Vector3( 0.000f,  0.027f, 0.340f * zSign), // 4 top spine
            new Vector3( 0.010f,  0.005f, 0.340f * zSign), // 5 right ridge
            new Vector3( 0.000f, -0.021f, 0.340f * zSign), // 6 bottom edge
            new Vector3(-0.010f,  0.005f, 0.340f * zSign), // 7 left ridge

            // Station 2: Clip-point taper (z = 0.49)
            new Vector3( 0.000f,  0.016f, 0.490f * zSign), // 8 top clip
            new Vector3( 0.006f,  0.005f, 0.490f * zSign), // 9 right ridge
            new Vector3( 0.000f, -0.009f, 0.490f * zSign), // 10 bottom belly
            new Vector3(-0.006f,  0.005f, 0.490f * zSign), // 11 left ridge

            // Station 3: Razor stiletto point (z = 0.60)
            new Vector3( 0.000f,  0.006f, 0.600f * zSign), // 12 sharp tip
        };

        var tris = new System.Collections.Generic.List<int>(96);
        bool flip = zSign < 0f;

        // Ring 0 -> Ring 1
        AddQuad(tris, 0, 1, 5, 4, flip);
        AddQuad(tris, 1, 2, 6, 5, flip);
        AddQuad(tris, 2, 3, 7, 6, flip);
        AddQuad(tris, 3, 0, 4, 7, flip);

        // Ring 1 -> Ring 2
        AddQuad(tris, 4, 5, 9, 8, flip);
        AddQuad(tris, 5, 6, 10, 9, flip);
        AddQuad(tris, 6, 7, 11, 10, flip);
        AddQuad(tris, 7, 4, 8, 11, flip);

        // Ring 2 -> Razor Tip (12)
        AddTri(tris, 8, 9, 12, flip);
        AddTri(tris, 9, 10, 12, flip);
        AddTri(tris, 10, 11, 12, flip);
        AddTri(tris, 11, 8, 12, flip);

        // Base cap at ricasso
        AddTri(tris, 0, 3, 2, flip);
        AddTri(tris, 0, 2, 1, flip);

        // Split vertices per triangle so every bevel facet catches razor-sharp metallic URP specular highlights!
        var flatVerts = new Vector3[tris.Count];
        var flatTris = new int[tris.Count];
        var flatUvs = new Vector2[tris.Count];
        for (int i = 0; i < tris.Count; i++)
        {
            flatVerts[i] = v[tris[i]];
            flatTris[i] = i;
            flatUvs[i] = new Vector2(Mathf.Abs(flatVerts[i].z), flatVerts[i].y * 10f + 0.5f);
        }

        mesh.vertices = flatVerts;
        mesh.triangles = flatTris;
        mesh.uv = flatUvs;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>
    /// Builds a sleek ergonomic curved Spanish-navaja grip handle spanning Z = [-0.145, +0.105] * zSign.
    /// </summary>
    private static Mesh BuildContouredHandleMesh(float zSign)
    {
        var mesh = new Mesh { name = "Msh_Navajilla_HandleScales" };

        // 4 ergonomic stations from rear butt to front bolster (subtle palm swell in the middle)
        float[] zStops = { -0.140f, -0.055f, 0.030f, 0.100f };
        float[] halfX = { 0.021f, 0.026f, 0.025f, 0.023f };
        float[] topY = { 0.025f, 0.030f, 0.029f, 0.026f };
        float[] botY = { -0.022f, -0.028f, -0.026f, -0.025f };

        var verts = new Vector3[zStops.Length * 4];
        for (int s = 0; s < zStops.Length; s++)
        {
            float z = zStops[s] * zSign;
            int b = s * 4;
            verts[b + 0] = new Vector3( 0.000f, topY[s], z);
            verts[b + 1] = new Vector3( halfX[s], 0.001f, z);
            verts[b + 2] = new Vector3( 0.000f, botY[s], z);
            verts[b + 3] = new Vector3(-halfX[s], 0.001f, z);
        }

        var tris = new System.Collections.Generic.List<int>(96);
        bool flip = zSign < 0f;
        for (int s = 0; s < zStops.Length - 1; s++)
        {
            int a = s * 4;
            int b = (s + 1) * 4;
            AddQuad(tris, a + 0, a + 1, b + 1, b + 0, flip);
            AddQuad(tris, a + 1, a + 2, b + 2, b + 1, flip);
            AddQuad(tris, a + 2, a + 3, b + 3, b + 2, flip);
            AddQuad(tris, a + 3, a + 0, b + 0, b + 3, flip);
        }

        // Caps
        AddTri(tris, 0, 3, 2, flip);
        AddTri(tris, 0, 2, 1, flip);
        int last = (zStops.Length - 1) * 4;
        AddTri(tris, last + 0, last + 1, last + 2, flip);
        AddTri(tris, last + 0, last + 2, last + 3, flip);

        var uvs = new Vector2[verts.Length];
        for (int i = 0; i < verts.Length; i++)
        {
            uvs[i] = new Vector2(verts[i].z * 4f + 0.5f, verts[i].y * 12f + 0.5f);
        }

        mesh.vertices = verts;
        mesh.triangles = tris.ToArray();
        mesh.uv = uvs;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static void AddQuad(System.Collections.Generic.List<int> tris, int a, int b, int c, int d, bool flip)
    {
        AddTri(tris, a, b, c, flip);
        AddTri(tris, a, c, d, flip);
    }

    private static void AddTri(System.Collections.Generic.List<int> tris, int a, int b, int c, bool flip)
    {
        if (flip)
        {
            tris.Add(a);
            tris.Add(c);
            tris.Add(b);
        }
        else
        {
            tris.Add(a);
            tris.Add(b);
            tris.Add(c);
        }
    }

    private static Mesh CreateOrUpdateMeshAsset(string assetPath, Mesh builtMesh)
    {
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
        if (existing != null)
        {
            existing.Clear();
            existing.vertices = builtMesh.vertices;
            existing.normals = builtMesh.normals;
            existing.uv = builtMesh.uv;
            existing.triangles = builtMesh.triangles;
            existing.RecalculateBounds();
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(builtMesh);
            return existing;
        }

        AssetDatabase.CreateAsset(builtMesh, assetPath);
        EditorUtility.SetDirty(builtMesh);
        return builtMesh;
    }

    private static void AddMeshChild(Transform parent, string name, Mesh mesh, Material mat)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
    }

    private static void AddPrimitiveChild(
        Transform parent,
        string name,
        PrimitiveType primitiveType,
        Vector3 localPos,
        Vector3 localScale,
        Vector3 localEuler,
        Material mat)
    {
        var go = GameObject.CreatePrimitive(primitiveType);
        go.name = name;
        var col = go.GetComponent<Collider>();
        if (col != null) Object.DestroyImmediate(col);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.Euler(localEuler);
        go.transform.localScale = localScale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
    }

    private static Material CreateOrUpdateUrpMat(string matName, Color baseColor, float smoothness, float metallic, Shader urpLit)
    {
        string path = $"{WeaponsMatDir}/{matName}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(urpLit) { name = matName };
            AssetDatabase.CreateAsset(mat, path);
        }
        else
        {
            mat.shader = urpLit;
        }

        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Transform FindChildByName(Transform root, string targetName)
    {
        if (root == null) return null;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform child = root.GetChild(i);
            if (child.name == targetName) return child;
            Transform nested = FindChildByName(child, targetName);
            if (nested != null) return nested;
        }
        return null;
    }

    private static void EnsureDirectories()
    {
        string[] dirs = { WeaponsMatDir, WeaponsModelDir, WeaponsPrefabDir };
        for (int i = 0; i < dirs.Length; i++)
        {
            if (!AssetDatabase.IsValidFolder(dirs[i]))
            {
                string parent = Path.GetDirectoryName(dirs[i]).Replace("\\", "/");
                string leaf = Path.GetFileName(dirs[i]);
                AssetDatabase.CreateFolder(parent, leaf);
            }
        }
    }
}
