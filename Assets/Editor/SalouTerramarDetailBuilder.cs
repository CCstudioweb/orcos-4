using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Orcos4.EditorTools
{
    public static class SalouTerramarDetailBuilder
    {
        private const string RootName = "Terramar_Architectural_Polish";
        private const string ParentName = "03_Hotel_Planas_And_Salou_Skyline";
        private const string MatFolder = "Assets/Materials/Terramar";
        private const string SignTexPath = "Assets/Textures/Tex_Terramar_Sign.png";

        [MenuItem("Orcos 4/Polish Restaurante Terramar 3D Architecture")]
        public static void BuildTerramarPolish()
        {
            var parentObj = GameObject.Find(ParentName);
            Transform parent = parentObj != null ? parentObj.transform : null;

            var existing = GameObject.Find(RootName);
            if (existing != null)
            {
                Object.DestroyImmediate(existing);
            }

            EnsureFolder("Assets/Materials", "Terramar");
            ConfigureSignTexture();

            var mats = CreateMaterials();
            var parasolMesh = CreateOrLoadParasolMesh();
            var bushMesh = CreateOrLoadBushMesh();

            var root = new GameObject(RootName);
            if (parent != null) root.transform.SetParent(parent, false);

            // Exact centroid & alignment of Restaurante_Terramar_120294715 + Restaurante_Terramar_350542510
            // Corners: NW(48.07,-78.13) NE(55.10,-77.02) SW(50.89,-95.93) SE(57.92,-94.82), base Y=1.40, roof Y=5.20
            root.transform.position = new Vector3(52.995f, 1.40f, -86.475f);
            Vector3 localZ = new Vector3(-0.1560f, 0f, 0.9877f).normalized;
            root.transform.rotation = Quaternion.LookRotation(localZ, Vector3.up);

            const float hw = 3.56f;   // Half-width (E-W = 7.12m)
            const float hl = 9.01f;   // Half-length (N-S = 18.02m)
            const float h  = 3.80f;   // Building wall height (1.40 -> 5.20)

            // 1. Stone kickboard plinth + crisp overhanging cantilevered roof eaves / cornice
            MakeBox("Base_Plinth", root.transform, new Vector3(0f, 0.19f, 0f),
                new Vector3(hw * 2f + 0.16f, 0.38f, hl * 2f + 0.16f), mats["plinth"]);

            MakeBox("Roof_Cornice_Lower", root.transform, new Vector3(0f, h - 0.18f, 0f),
                new Vector3(hw * 2f + 0.56f, 0.14f, hl * 2f + 0.56f), mats["stuccoBright"]);

            MakeBox("Roof_Cornice_Main", root.transform, new Vector3(0f, h + 0.02f, 0f),
                new Vector3(hw * 2f + 0.86f, 0.28f, hl * 2f + 0.86f), mats["stuccoBright"]);

            MakeBox("Roof_Gravel_Deck", root.transform, new Vector3(0f, h + 0.18f, 0f),
                new Vector3(hw * 2f - 0.15f, 0.08f, hl * 2f - 0.15f), mats["roofGravel"]);

            // 2. Iconic 4-sided Navy "TERRAMAR BAR RESTAURANT" rooftop fascia signboard
            BuildSignboards(root.transform, hw, hl, h + 0.16f, mats);

            // 3. Dark-wood horizontal slatted timber privacy screen (celosía) wrapping West (port) & half of North wall
            BuildSlattedScreen(root.transform, hw, hl, h, mats);

            // 4. Recessed dark-framed windows, glazed door & sconces on North-East and East beachfront facades
            BuildFacadeOpenings(root.transform, hw, hl, h, mats);

            // 5. Sandstone planter boxes + lush trimmed Mediterranean hedges along North, West & East terrace
            BuildPlantersAndHedges(root.transform, hw, hl, mats, bushMesh);

            // 6. Stainless-steel rooftop kitchen exhaust chimney flue + HVAC units
            BuildRooftopEquipment(root.transform, hw, hl, h + 0.20f, mats);

            // 7. Beachfront dining terrace on East side (+X) with 4 cream square parasols, bistro tables & menu board
            BuildBeachfrontTerrace(root.transform, hw, hl, mats, parasolMesh);

            // Mark static for clean lighting / batching
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.isStatic = true;
            }

            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[SalouTerramarDetailBuilder] Upgraded Restaurante Terramar 3D architecture cleanly.");
        }

        private static void BuildSignboards(Transform root, float hw, float hl, float baseY, Dictionary<string, Material> mats)
        {
            var signs = new GameObject("Rooftop_Signboards").transform;
            signs.SetParent(root, false);

            const float signH = 0.92f;
            float cy = baseY + signH * 0.5f;
            const float boxThick = 0.18f;

            // North sign (facing Nacho spawn / Club Nautic, +Z)
            MakeBox("SignBox_North", signs, new Vector3(0f, cy, hl + 0.18f),
                new Vector3(hw * 2f + 0.44f, signH, boxThick), mats["navyMetal"]);
            MakeQuad("SignFace_North", signs, new Vector3(0f, cy, hl + 0.18f + boxThick * 0.5f + 0.01f),
                Quaternion.Euler(0f, 180f, 0f), new Vector3(hw * 2f + 0.36f, signH - 0.04f, 1f), mats["sign"]);

            // South sign (facing sea / south quay, -Z)
            MakeBox("SignBox_South", signs, new Vector3(0f, cy, -hl - 0.18f),
                new Vector3(hw * 2f + 0.44f, signH, boxThick), mats["navyMetal"]);
            MakeQuad("SignFace_South", signs, new Vector3(0f, cy, -hl - 0.18f - boxThick * 0.5f - 0.01f),
                Quaternion.Euler(0f, 0f, 0f), new Vector3(hw * 2f + 0.36f, signH - 0.04f, 1f), mats["sign"]);

            // West sign (facing East Quay road where player & orcs pass, -X) - two balanced fascia panels along 18m length
            MakeBox("SignBox_West", signs, new Vector3(-hw - 0.18f, cy, 0f),
                new Vector3(boxThick, signH, hl * 2f + 0.44f), mats["navyMetal"]);
            MakeQuad("SignFace_West_N", signs, new Vector3(-hw - 0.18f - boxThick * 0.5f - 0.01f, cy, hl * 0.49f),
                Quaternion.Euler(0f, 90f, 0f), new Vector3(hl * 0.94f, signH - 0.04f, 1f), mats["sign"]);
            MakeQuad("SignFace_West_S", signs, new Vector3(-hw - 0.18f - boxThick * 0.5f - 0.01f, cy, -hl * 0.49f),
                Quaternion.Euler(0f, 90f, 0f), new Vector3(hl * 0.94f, signH - 0.04f, 1f), mats["sign"]);

            // East sign (facing beach promenade, +X)
            MakeBox("SignBox_East", signs, new Vector3(hw + 0.18f, cy, 0f),
                new Vector3(boxThick, signH, hl * 2f + 0.44f), mats["navyMetal"]);
            MakeQuad("SignFace_East_N", signs, new Vector3(hw + 0.18f + boxThick * 0.5f + 0.01f, cy, hl * 0.49f),
                Quaternion.Euler(0f, -90f, 0f), new Vector3(hl * 0.94f, signH - 0.04f, 1f), mats["sign"]);
            MakeQuad("SignFace_East_S", signs, new Vector3(hw + 0.18f + boxThick * 0.5f + 0.01f, cy, -hl * 0.49f),
                Quaternion.Euler(0f, -90f, 0f), new Vector3(hl * 0.94f, signH - 0.04f, 1f), mats["sign"]);

            // Top aluminum weather flashing along sign crest
            MakeBox("SignCap_N", signs, new Vector3(0f, baseY + signH + 0.025f, hl + 0.18f),
                new Vector3(hw * 2f + 0.52f, 0.05f, boxThick + 0.06f), mats["steel"]);
            MakeBox("SignCap_S", signs, new Vector3(0f, baseY + signH + 0.025f, -hl - 0.18f),
                new Vector3(hw * 2f + 0.52f, 0.05f, boxThick + 0.06f), mats["steel"]);
            MakeBox("SignCap_W", signs, new Vector3(-hw - 0.18f, baseY + signH + 0.025f, 0f),
                new Vector3(boxThick + 0.06f, 0.05f, hl * 2f + 0.52f), mats["steel"]);
            MakeBox("SignCap_E", signs, new Vector3(hw + 0.18f, baseY + signH + 0.025f, 0f),
                new Vector3(boxThick + 0.06f, 0.05f, hl * 2f + 0.52f), mats["steel"]);
        }

        private static void BuildSlattedScreen(Transform root, float hw, float hl, float h, Dictionary<string, Material> mats)
        {
            var screen = new GameObject("Timber_Slatted_Screen").transform;
            screen.SetParent(root, false);

            // West facade (full 18m port-facing wall) — dark recessed backing + horizontal teak/walnut timber slats
            float wx = -hw - 0.09f;
            MakeBox("West_ShadowBacking", screen, new Vector3(-hw - 0.03f, h * 0.49f, 0f),
                new Vector3(0.04f, h - 0.44f, hl * 2f - 0.24f), mats["darkShadow"]);

            // Structural vertical dark bronze posts along West wall
            int westPosts = 8;
            for (int i = 0; i < westPosts; i++)
            {
                float t = i / (float)(westPosts - 1);
                float pz = Mathf.Lerp(-hl + 0.16f, hl - 0.16f, t);
                MakeBox($"West_Post_{i}", screen, new Vector3(wx - 0.03f, h * 0.48f, pz),
                    new Vector3(0.11f, h - 0.30f, 0.11f), mats["darkMetal"]);
            }

            // 15 crisp horizontal timber slats along West wall
            int slatCount = 15;
            for (int s = 0; s < slatCount; s++)
            {
                float sy = Mathf.Lerp(0.76f, h - 0.34f, s / (float)(slatCount - 1));
                Material slatMat = (s % 3 == 0) ? mats["timberWarm"] : mats["timberDark"];
                MakeBox($"West_Slat_{s}", screen, new Vector3(wx - 0.06f, sy, 0f),
                    new Vector3(0.055f, 0.095f, hl * 2f - 0.18f), slatMat);
            }

            // North facade (western 60% covered by matching timber screen, eastern 40% crisp white stucco + windows, like RefTerramar1.jpg)
            float nStartX = -hw - 0.08f;
            float nEndX = 0.72f;
            float nLen = nEndX - nStartX;
            float nMidX = (nStartX + nEndX) * 0.5f;
            float nz = hl + 0.09f;

            MakeBox("North_ShadowBacking", screen, new Vector3(nMidX, h * 0.49f, hl + 0.03f),
                new Vector3(nLen - 0.12f, h - 0.44f, 0.04f), mats["darkShadow"]);

            for (int i = 0; i < 4; i++)
            {
                float px = Mathf.Lerp(nStartX + 0.06f, nEndX - 0.06f, i / 3f);
                MakeBox($"North_Post_{i}", screen, new Vector3(px, h * 0.48f, nz + 0.03f),
                    new Vector3(0.11f, h - 0.30f, 0.11f), mats["darkMetal"]);
            }

            for (int s = 0; s < slatCount; s++)
            {
                float sy = Mathf.Lerp(0.76f, h - 0.34f, s / (float)(slatCount - 1));
                Material slatMat = (s % 3 == 0) ? mats["timberWarm"] : mats["timberDark"];
                MakeBox($"North_Slat_{s}", screen, new Vector3(nMidX, sy, nz + 0.06f),
                    new Vector3(nLen, 0.095f, 0.055f), slatMat);
            }

            // South facade (western 55% slatted continuation for visual continuity from the marina)
            float sz = -hl - 0.09f;
            MakeBox("South_ShadowBacking", screen, new Vector3(nMidX, h * 0.49f, -hl - 0.03f),
                new Vector3(nLen - 0.12f, h - 0.44f, 0.04f), mats["darkShadow"]);
            for (int s = 0; s < slatCount; s++)
            {
                float sy = Mathf.Lerp(0.76f, h - 0.34f, s / (float)(slatCount - 1));
                Material slatMat = (s % 3 == 0) ? mats["timberWarm"] : mats["timberDark"];
                MakeBox($"South_Slat_{s}", screen, new Vector3(nMidX, sy, sz - 0.06f),
                    new Vector3(nLen, 0.095f, 0.055f), slatMat);
            }
        }

        private static void BuildFacadeOpenings(Transform root, float hw, float hl, float h, Dictionary<string, Material> mats)
        {
            var openings = new GameObject("Facade_Windows_And_Doors").transform;
            openings.SetParent(root, false);

            // North-East white stucco section: framed bar window + service door
            BuildWindow(openings, "North_Window", new Vector3(1.58f, 1.95f, hl + 0.04f),
                Quaternion.identity, 1.05f, 1.35f, mats);
            BuildWindow(openings, "North_Door", new Vector3(2.84f, 1.32f, hl + 0.04f),
                Quaternion.identity, 0.96f, 2.25f, mats);

            // South-East white stucco section: twin coastal windows
            BuildWindow(openings, "South_Window_1", new Vector3(1.95f, 1.95f, -hl - 0.04f),
                Quaternion.Euler(0f, 180f, 0f), 1.45f, 1.35f, mats);

            // East beachfront facade (+X): wide panoramic restaurant sliding glass bays
            float[] bayZ = { -6.1f, -2.0f, 2.1f, 6.2f };
            for (int i = 0; i < bayZ.Length; i++)
            {
                BuildWindow(openings, $"East_GlassBay_{i}", new Vector3(hw + 0.04f, 1.55f, bayZ[i]),
                    Quaternion.Euler(0f, 90f, 0f), 2.95f, 2.55f, mats);
            }
        }

        private static void BuildWindow(Transform parent, string name, Vector3 pos, Quaternion rot, float width, float height, Dictionary<string, Material> mats)
        {
            var holder = new GameObject(name).transform;
            holder.SetParent(parent, false);
            holder.localPosition = pos;
            holder.localRotation = rot;

            // Dark aluminum outer frame
            MakeBox("Frame", holder, Vector3.zero, new Vector3(width + 0.14f, height + 0.14f, 0.09f), mats["darkMetal"]);
            // Reflective tinted dark glass pane
            MakeBox("Glass", holder, new Vector3(0f, 0f, 0.025f), new Vector3(width, height, 0.055f), mats["glass"]);
            // Center vertical mullion
            MakeBox("Mullion", holder, new Vector3(0f, 0f, 0.04f), new Vector3(0.055f, height, 0.05f), mats["darkMetal"]);
            // Crisp stone sill
            MakeBox("Sill", holder, new Vector3(0f, -height * 0.5f - 0.07f, 0.06f), new Vector3(width + 0.22f, 0.08f, 0.18f), mats["plinth"]);
        }

        private static void BuildPlantersAndHedges(Transform root, float hw, float hl, Dictionary<string, Material> mats, Mesh bushMesh)
        {
            var greenery = new GameObject("Planters_And_Hedges").transform;
            greenery.SetParent(root, false);

            // North side planter row (facing Nacho spawn — directly visible in opening camera!)
            int northPlanters = 5;
            for (int i = 0; i < northPlanters; i++)
            {
                float px = Mathf.Lerp(-hw + 0.55f, hw - 1.35f, i / (float)(northPlanters - 1));
                BuildPlanterUnit(greenery, $"North_Planter_{i}", new Vector3(px, 0f, hl + 0.44f),
                    Quaternion.identity, 1.08f, 0.42f, 0.56f, mats, bushMesh, i);
            }

            // West side slim planter row tucked right along the slatted wall (total protrusion <= 0.48m, never blocks road)
            int westPlanters = 10;
            for (int i = 0; i < westPlanters; i++)
            {
                float pz = Mathf.Lerp(-hl + 0.95f, hl - 0.95f, i / (float)(westPlanters - 1));
                BuildPlanterUnit(greenery, $"West_Planter_{i}", new Vector3(-hw - 0.34f, 0f, pz),
                    Quaternion.Euler(0f, 90f, 0f), 1.52f, 0.36f, 0.54f, mats, bushMesh, i + 3);
            }

            // East terrace outer edge low planters framing the dining zone
            for (int i = 0; i < 6; i++)
            {
                float pz = Mathf.Lerp(-hl + 1.4f, hl - 1.4f, i / 5f);
                BuildPlanterUnit(greenery, $"Terrace_Planter_{i}", new Vector3(hw + 4.28f, 0f, pz),
                    Quaternion.Euler(0f, 90f, 0f), 1.85f, 0.36f, 0.48f, mats, bushMesh, i + 7);
            }
        }

        private static void BuildPlanterUnit(Transform parent, string name, Vector3 pos, Quaternion rot,
            float len, float depth, float boxH, Dictionary<string, Material> mats, Mesh bushMesh, int seed)
        {
            var g = new GameObject(name).transform;
            g.SetParent(parent, false);
            g.localPosition = pos;
            g.localRotation = rot;

            // Sandstone planter trough + lip
            MakeBox("Pot", g, new Vector3(0f, boxH * 0.5f, 0f), new Vector3(len, boxH, depth), mats["planter"]);
            MakeBox("Lip", g, new Vector3(0f, boxH + 0.025f, 0f), new Vector3(len + 0.06f, 0.05f, depth + 0.06f), mats["plinth"]);

            // Lush multi-cluster sculpted organic Mediterranean hedge foliage
            int clusters = Mathf.Max(3, Mathf.RoundToInt(len / 0.42f));
            for (int c = 0; c < clusters; c++)
            {
                float cx = clusters == 1 ? 0f : Mathf.Lerp(-len * 0.36f, len * 0.36f, c / (float)(clusters - 1));
                float r = 0.26f + ((seed + c * 3) % 3) * 0.045f;
                float cy = boxH + r * 0.58f + ((seed + c) % 2) * 0.05f;
                float yaw = ((seed * 37 + c * 59) % 360);
                Material leafMat = ((seed + c) % 2 == 0) ? mats["hedgeDark"] : mats["hedgeBright"];
                MakeCustomMesh($"Bush_{c}", g, bushMesh, new Vector3(cx, cy, ((c % 2) - 0.5f) * 0.04f),
                    Quaternion.Euler(0f, yaw, 0f), new Vector3(r * 1.95f, r * 1.85f, depth * 1.25f), leafMat);
            }
        }

        private static void BuildRooftopEquipment(Transform root, float hw, float hl, float roofY, Dictionary<string, Material> mats)
        {
            var equip = new GameObject("Rooftop_Equipment").transform;
            equip.SetParent(root, false);

            // Stainless-steel kitchen exhaust chimney flue (visible on roof in RefTerramar1.jpg)
            Vector3 fluePos = new Vector3(-0.35f, roofY, hl - 2.35f);
            MakeCylinder("Chimney_Base", equip, fluePos + new Vector3(0f, 0.65f, 0f), new Vector3(0.46f, 0.65f, 0.46f), mats["steel"]);
            MakeCylinder("Chimney_Cowl", equip, fluePos + new Vector3(0f, 1.48f, 0f), new Vector3(0.68f, 0.28f, 0.68f), mats["steelBright"]);
            MakeCylinder("Chimney_Cap",  equip, fluePos + new Vector3(0f, 1.88f, 0f), new Vector3(0.54f, 0.10f, 0.54f), mats["steel"]);

            // Subtle HVAC compressor units tucked behind sign fascia
            MakeBox("HVAC_1", equip, new Vector3(0.6f, roofY + 0.34f, -3.2f), new Vector3(1.15f, 0.68f, 0.85f), mats["plinth"]);
            MakeBox("HVAC_2", equip, new Vector3(0.6f, roofY + 0.34f, -5.0f), new Vector3(1.15f, 0.68f, 0.85f), mats["plinth"]);
        }

        private static void BuildBeachfrontTerrace(Transform root, float hw, float hl, Dictionary<string, Material> mats, Mesh parasolMesh)
        {
            var terrace = new GameObject("East_Beachfront_Terrace").transform;
            terrace.SetParent(root, false);

            // Low teak-tone terrace floor deck on East side (+X)
            MakeBox("Terrace_Deck", terrace, new Vector3(hw + 2.22f, 0.08f, 0f),
                new Vector3(4.30f, 0.14f, hl * 2f - 0.60f), mats["deck"]);

            // 4 iconic large cream-white square Mediterranean terrace parasols + bistro tables (RefTerramar5.jpg)
            float[] umbZ = { -6.1f, -2.0f, 2.1f, 6.2f };
            for (int i = 0; i < umbZ.Length; i++)
            {
                var u = new GameObject($"Terrace_Parasol_{i}").transform;
                u.SetParent(terrace, false);
                u.localPosition = new Vector3(hw + 2.25f, 0.15f, umbZ[i]);

                // Pole & weighted stone base
                MakeBox("Base", u, new Vector3(0f, 0.06f, 0f), new Vector3(0.55f, 0.12f, 0.55f), mats["darkMetal"]);
                MakeCylinder("Pole", u, new Vector3(0f, 1.36f, 0f), new Vector3(0.08f, 1.30f, 0.08f), mats["timberDark"]);

                // Smooth pitched 4-sided canvas parasol canopy with valance skirt
                MakeCustomMesh("Canopy", u, parasolMesh, new Vector3(0f, 2.48f, 0f), Quaternion.identity, Vector3.one, mats["creamCanvas"]);
                MakeSphere("Finial", u, new Vector3(0f, 3.07f, 0f), new Vector3(0.11f, 0.11f, 0.11f), mats["timberWarm"]);

                // Two café bistro tables + chairs under each parasol
                for (int side = -1; side <= 1; side += 2)
                {
                    float tz = side * 0.88f;
                    MakeCylinder($"TableLeg_{side}", u, new Vector3(0.20f, 0.36f, tz), new Vector3(0.07f, 0.36f, 0.07f), mats["darkMetal"]);
                    MakeBox($"TableTop_{side}", u, new Vector3(0.20f, 0.74f, tz), new Vector3(0.92f, 0.06f, 0.82f), mats["stuccoBright"]);
                    MakeBox($"ChairA_{side}", u, new Vector3(-0.48f, 0.42f, tz), new Vector3(0.42f, 0.44f, 0.42f), mats["timberDark"]);
                    MakeBox($"ChairB_{side}", u, new Vector3(0.88f, 0.42f, tz), new Vector3(0.42f, 0.44f, 0.42f), mats["timberDark"]);
                }
            }

            // Classic coastal wooden A-frame menu chalkboard near North-East entrance
            var board = new GameObject("Menu_AFrame").transform;
            board.SetParent(terrace, false);
            board.localPosition = new Vector3(hw + 1.45f, 0.56f, hl + 0.38f);
            board.localRotation = Quaternion.Euler(0f, -22f, 0f);
            MakeBox("Frame", board, Vector3.zero, new Vector3(0.68f, 1.02f, 0.08f), mats["timberWarm"]);
            MakeBox("Chalkboard", board, new Vector3(0f, 0.05f, 0.045f), new Vector3(0.56f, 0.76f, 0.02f), mats["darkShadow"]);
        }

        private static Mesh CreateOrLoadParasolMesh()
        {
            string path = $"{MatFolder}/Mesh_Terramar_Parasol.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) AssetDatabase.DeleteAsset(path);

            // Double-sided pitched 4-sided square canopy (3.40m wide, 0.56m rise) + 0.16m vertical valance skirt
            float s = 1.72f;
            float rise = 0.56f;
            float skirt = -0.16f;
            Vector3 apex = new Vector3(0f, rise, 0f);
            Vector3[] c =
            {
                new Vector3(-s, 0f, -s),
                new Vector3( s, 0f, -s),
                new Vector3( s, 0f,  s),
                new Vector3(-s, 0f,  s),
            };
            Vector3[] d =
            {
                new Vector3(-s, skirt, -s),
                new Vector3( s, skirt, -s),
                new Vector3( s, skirt,  s),
                new Vector3(-s, skirt,  s),
            };

            var verts = new List<Vector3>();
            var tris = new List<int>();
            void AddTri(Vector3 a, Vector3 b, Vector3 p)
            {
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(p);
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
            }
            void AddQuadDouble(Vector3 a, Vector3 b, Vector3 p, Vector3 q)
            {
                AddTri(a, b, p); AddTri(a, p, q);
                AddTri(a, p, b); AddTri(a, q, p);
            }

            for (int i = 0; i < 4; i++)
            {
                int n = (i + 1) % 4;
                // Sloped roof outer & underside
                AddTri(c[n], c[i], apex);
                AddTri(c[i], c[n], apex + new Vector3(0f, -0.02f, 0f));
                // Vertical valance skirt
                AddQuadDouble(d[i], d[n], c[n], c[i]);
            }

            var mesh = new Mesh { name = "Mesh_Terramar_Parasol" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        private static Mesh CreateOrLoadBushMesh()
        {
            string path = $"{MatFolder}/Mesh_Terramar_Bush.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) AssetDatabase.DeleteAsset(path);

            // Stylized faceted organic bush (icosphere-like displaced foliage cluster)
            const int rings = 6;
            const int segs = 10;
            var pts = new List<Vector3>();
            for (int r = 0; r <= rings; r++)
            {
                float v = r / (float)rings;
                float phi = v * Mathf.PI;
                for (int s = 0; s < segs; s++)
                {
                    float u = s / (float)segs;
                    float theta = u * Mathf.PI * 2f;
                    Vector3 dir = new Vector3(
                        Mathf.Sin(phi) * Mathf.Cos(theta),
                        Mathf.Cos(phi),
                        Mathf.Sin(phi) * Mathf.Sin(theta));
                    float wobble = 1f
                        + 0.14f * Mathf.Sin(theta * 3f + phi * 2f)
                        + 0.10f * Mathf.Cos(theta * 5f - phi * 3f);
                    float yFlat = dir.y < 0f ? 0.72f : 1.04f;
                    pts.Add(new Vector3(dir.x * 0.5f * wobble, dir.y * 0.5f * wobble * yFlat, dir.z * 0.5f * wobble));
                }
            }

            var verts = new List<Vector3>();
            var tris = new List<int>();
            void FlatTri(Vector3 a, Vector3 b, Vector3 c)
            {
                int idx = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c);
                tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
            }

            for (int r = 0; r < rings; r++)
            {
                for (int s = 0; s < segs; s++)
                {
                    int sn = (s + 1) % segs;
                    Vector3 p00 = pts[r * segs + s];
                    Vector3 p01 = pts[r * segs + sn];
                    Vector3 p10 = pts[(r + 1) * segs + s];
                    Vector3 p11 = pts[(r + 1) * segs + sn];
                    if (r > 0) FlatTri(p00, p01, p11);
                    if (r < rings - 1) FlatTri(p00, p11, p10);
                }
            }

            var mesh = new Mesh { name = "Mesh_Terramar_Bush" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        private static GameObject MakeCustomMesh(string name, Transform parent, Mesh mesh, Vector3 pos, Quaternion rot, Vector3 scale, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            if (mat != null) mr.sharedMaterial = mat;
            return go;
        }

        private static void ConfigureSignTexture()
        {
            AssetDatabase.ImportAsset(SignTexPath, ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(SignTexPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true;
                importer.mipmapEnabled = true;
                importer.filterMode = FilterMode.Trilinear;
                importer.anisoLevel = 8;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.maxTextureSize = 1024;
                importer.SaveAndReimport();
            }
        }

        private static Dictionary<string, Material> CreateMaterials()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var signTex = AssetDatabase.LoadAssetAtPath<Texture2D>(SignTexPath);

            var dict = new Dictionary<string, Material>
            {
                ["stuccoBright"] = SaveLitMat("M_Terramar_StuccoBright", shader, new Color(0.95f, 0.94f, 0.90f), 0.0f, 0.18f),
                ["plinth"]       = SaveLitMat("M_Terramar_PlinthStone",  shader, new Color(0.76f, 0.72f, 0.64f), 0.0f, 0.22f),
                ["roofGravel"]   = SaveLitMat("M_Terramar_RoofGravel",   shader, new Color(0.58f, 0.56f, 0.52f), 0.0f, 0.14f),
                ["navyMetal"]    = SaveLitMat("M_Terramar_NavyMetal",    shader, new Color(0.09f, 0.19f, 0.42f), 0.2f, 0.48f),
                ["timberDark"]   = SaveLitMat("M_Terramar_TimberDark",   shader, new Color(0.24f, 0.16f, 0.10f), 0.0f, 0.28f),
                ["timberWarm"]   = SaveLitMat("M_Terramar_TimberWarm",   shader, new Color(0.35f, 0.23f, 0.13f), 0.0f, 0.30f),
                ["darkShadow"]   = SaveLitMat("M_Terramar_DarkShadow",   shader, new Color(0.11f, 0.10f, 0.09f), 0.0f, 0.12f),
                ["darkMetal"]    = SaveLitMat("M_Terramar_DarkMetal",    shader, new Color(0.18f, 0.19f, 0.21f), 0.65f, 0.52f),
                ["glass"]        = SaveLitMat("M_Terramar_Glass",        shader, new Color(0.10f, 0.18f, 0.24f), 0.25f, 0.88f),
                ["planter"]      = SaveLitMat("M_Terramar_Planter",      shader, new Color(0.80f, 0.74f, 0.62f), 0.0f, 0.20f),
                ["hedgeDark"]    = SaveLitMat("M_Terramar_HedgeDark",    shader, new Color(0.14f, 0.31f, 0.13f), 0.0f, 0.18f),
                ["hedgeBright"]  = SaveLitMat("M_Terramar_HedgeBright",  shader, new Color(0.20f, 0.42f, 0.16f), 0.0f, 0.22f),
                ["steel"]        = SaveLitMat("M_Terramar_Steel",        shader, new Color(0.72f, 0.75f, 0.78f), 0.82f, 0.68f),
                ["steelBright"]  = SaveLitMat("M_Terramar_SteelBright",  shader, new Color(0.84f, 0.87f, 0.90f), 0.88f, 0.78f),
                ["deck"]         = SaveLitMat("M_Terramar_Deck",         shader, new Color(0.52f, 0.43f, 0.33f), 0.0f, 0.24f),
                ["creamCanvas"]  = SaveLitMat("M_Terramar_CreamCanvas",  shader, new Color(0.95f, 0.91f, 0.82f), 0.0f, 0.16f),
            };

            var signMat = SaveLitMat("M_Terramar_Sign", shader, Color.white, 0.05f, 0.35f);
            if (signTex != null)
            {
                signMat.SetTexture("_BaseMap", signTex);
                signMat.EnableKeyword("_EMISSION");
                signMat.SetTexture("_EmissionMap", signTex);
                signMat.SetColor("_EmissionColor", new Color(0.18f, 0.20f, 0.24f));
                EditorUtility.SetDirty(signMat);
            }
            dict["sign"] = signMat;
            return dict;
        }

        private static Material SaveLitMat(string name, Shader shader, Color color, float metallic, float smoothness)
        {
            string path = $"{MatFolder}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
            }
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void EnsureFolder(string parent, string child)
        {
            if (!AssetDatabase.IsValidFolder($"{parent}/{child}"))
            {
                AssetDatabase.CreateFolder(parent, child);
            }
        }

        private static GameObject MakeBox(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            return ConfigurePrim(go, name, parent, pos, Quaternion.identity, scale, mat);
        }

        private static GameObject MakeCylinder(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            return ConfigurePrim(go, name, parent, pos, Quaternion.identity, scale, mat);
        }

        private static GameObject MakeSphere(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            return ConfigurePrim(go, name, parent, pos, Quaternion.identity, scale, mat);
        }

        private static GameObject MakeQuad(string name, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            return ConfigurePrim(go, name, parent, pos, rot, scale, mat);
        }

        private static GameObject ConfigurePrim(GameObject go, string name, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale, Material mat)
        {
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            var col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null && mat != null) mr.sharedMaterial = mat;
            return go;
        }
    }
}
