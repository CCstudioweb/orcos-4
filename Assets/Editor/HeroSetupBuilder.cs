using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Orcos4.Characters;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class HeroSetupBuilder
{
    private const string ModelsDir = "Assets/Models/Characters";
    private const string TexturesDir = "Assets/Models/Characters/Textures";
    private const string QuatUalPath = "Assets/Imports/Characters/Quaternius/UAL1_Standard.fbx";
    private const string PrefabsDir = "Assets/Prefabs/Characters";
    private const string AnimDir = "Assets/Animations";
    private const string MatDir = "Assets/Materials/Characters";
    private const string PortScenePath = "Assets/Scenes/PortDeSalou.unity";

    private struct HeroSpec
    {
        public string Id;
        public string DisplayName;
        public float Height;
        public float LineupX;
    }

    private static HeroSpec[] GetSpecs() => new[]
    {
        new HeroSpec { Id = "JavierCallejo", DisplayName = "Javier Callejo", Height = 1.80f, LineupX = -3.1f },
        new HeroSpec { Id = "DavidFlores",   DisplayName = "David Flores",   Height = 1.90f, LineupX = -1.55f },
        new HeroSpec { Id = "NachoDelPaso",  DisplayName = "Nacho del Paso", Height = 1.70f, LineupX =  0.0f },
        new HeroSpec { Id = "MihailYavorov", DisplayName = "Mihail Yavorov", Height = 1.85f, LineupX =  1.55f },
        new HeroSpec { Id = "Vadillo",       DisplayName = "Vadillo",        Height = 1.80f, LineupX =  3.1f },
    };

    [MenuItem("Orcos 4/Setup 5 Heroes (Prefabs + Animator + Showcase)")]
    public static void BuildAllHeroes()
    {
        var specs = GetSpecs();
        Debug.Log("[HeroSetupBuilder] Configuring 5 pure-Quaternius Humanoid heroes for Unity 6 URP (Zero-Pink pipeline)...");
        EnsureDirs();
        AssetDatabase.Refresh();

        ConfigureNormalMaps();
        var fallbackUalClips = ConfigureQuaterniusUalLibrary();

        var urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            Debug.LogError("[HeroSetupBuilder] Could not find 'Universal Render Pipeline/Lit' shader!");
            urpLit = Shader.Find("Standard");
        }

        var prefabs = new Dictionary<string, GameObject>();

        foreach (var spec in specs)
        {
            string fbxPath = $"{ModelsDir}/Hero_{spec.Id}.fbx";
            var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null)
            {
                Debug.LogError($"[HeroSetupBuilder] Missing FBX: {fbxPath}");
                continue;
            }

            // STEP 1: Clear ALL stale external material remaps & old V1 .mat files BEFORE reimporting!
            // (This prevents Unity from holding onto deleted GUIDs that cause magenta/pink materials!)
            var oldMap = importer.GetExternalObjectMap();
            foreach (var kvp in oldMap)
            {
                if (kvp.Key.type == typeof(Material))
                {
                    importer.RemoveRemap(kvp.Key);
                }
            }

            string heroMatDir = $"{MatDir}/{spec.Id}";
            if (AssetDatabase.IsValidFolder(heroMatDir))
            {
                foreach (var oldGuid in AssetDatabase.FindAssets("t:Material", new[] { heroMatDir }))
                {
                    AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(oldGuid));
                }
            }
            else
            {
                AssetDatabase.CreateFolder(MatDir, spec.Id);
            }

            // STEP 2: Configure Unity 6 Humanoid rig + InPrefab materials so every FBX material slot is readable
            importer.bakeAxisConversion = true;
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = true;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;

            var clips = importer.defaultClipAnimations;
            if (clips != null && clips.Length > 0)
            {
                foreach (var c in clips)
                {
                    c.loopTime = c.name.Contains("Idle")
                              || c.name.Contains("Run")
                              || c.name.EndsWith("_Loop", StringComparison.OrdinalIgnoreCase);
                    c.lockRootHeightY = true;
                    c.keepOriginalPositionY = false;
                    c.heightFromFeet = true; // Based Upon: FEET (keeps soles flush at Y=0, never Center-of-Mass underground!)
                    c.lockRootPositionXZ = true;
                    c.lockRootRotation = true;
                }
                importer.clipAnimations = clips;
            }
            importer.SaveAndReimport();

            // STEP 3: Create fresh native URP Lit Material assets for EVERY material slot in the FBX & explicitly remap!
            var heroMatLookup = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            var embeddedMats = AssetDatabase.LoadAllAssetsAtPath(fbxPath).OfType<Material>().ToList();
            foreach (var subMat in embeddedMats)
            {
                if (subMat == null) continue;
                var urpMat = CreateOrUpdateHeroUrpMaterial(heroMatDir, subMat.name, subMat, spec.Id, urpLit);
                heroMatLookup[subMat.name] = urpMat;
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), subMat.name), urpMat);
            }
            importer.SaveAndReimport();

            // Gather rich AAA movement & combat clips from UAL1_Standard.fbx (with FBX fallback)
            var animClips = AssetDatabase.LoadAllAssetsAtPath(fbxPath)
                .OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__", StringComparison.Ordinal))
                .ToList();

            AnimationClip idleClip      = FindClip(fallbackUalClips, "Idle_Loop")          ?? FindClip(animClips, "Idle");
            AnimationClip walkClip      = FindClip(fallbackUalClips, "Walk_Loop")          ?? FindClip(animClips, "Run");
            AnimationClip jogClip       = FindClip(fallbackUalClips, "Jog_Fwd_Loop")       ?? FindClip(animClips, "Run");
            AnimationClip sprintClip    = FindClip(fallbackUalClips, "Sprint_Loop")        ?? jogClip;
            AnimationClip jumpStartClip = FindClip(fallbackUalClips, "Jump_Start")         ?? FindClip(animClips, "Jump");
            AnimationClip jumpLoopClip  = FindClip(fallbackUalClips, "Jump_Loop")          ?? jumpStartClip;
            AnimationClip jumpLandClip  = FindClip(fallbackUalClips, "Jump_Land")          ?? idleClip;
            AnimationClip rollClip      = FindClip(fallbackUalClips, "Roll")               ?? sprintClip;
            AnimationClip meleeClip     = FindClip(fallbackUalClips, "Sword_Attack")          ?? FindClip(animClips, "Attack_Melee");
            AnimationClip thrustClip    = FindClip(fallbackUalClips, "Punch_Cross")           ?? meleeClip;
            AnimationClip rangedClip    = FindClip(fallbackUalClips, "Spell_Simple_Shoot")    ?? FindClip(animClips, "Attack_Ranged");
            AnimationClip channelClip   = FindClip(fallbackUalClips, "Spell_Simple_Idle_Loop") ?? rangedClip;
            AnimationClip tposeClip     = FindClip(animClips, "T_Pose")                       ?? FindClip(fallbackUalClips, "A_TPose");

            string ctrlPath = $"{AnimDir}/AC_{spec.Id}.controller";
            var builtCtrl = BuildHeroAnimatorController(
                ctrlPath, idleClip, walkClip, jogClip, sprintClip,
                jumpStartClip, jumpLoopClip, jumpLandClip, rollClip,
                meleeClip, thrustClip, rangedClip, channelClip, tposeClip);
            AssetDatabase.SaveAssets();

            // STEP 4: Build Playable Prefab & verify EVERY Renderer.sharedMaterials slot is URP Lit (0 pink!)
            var fbxRoot = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(fbxRoot);
            instance.name = $"PF_Hero_{spec.Id}";

            EnsureZeroPinkMaterialsOnHierarchy(instance, spec.Id, heroMatDir, heroMatLookup, urpLit);

            var cc = instance.AddComponent<CharacterController>();
            cc.height = spec.Height;
            cc.radius = 0.30f;
            cc.skinWidth = 0.02f;
            cc.stepOffset = 0.35f;
            cc.center = new Vector3(0f, spec.Height * 0.5f + 0.02f, 0f);

            var animator = instance.GetComponent<Animator>();
            if (animator == null) animator = instance.AddComponent<Animator>();
            animator.runtimeAnimatorController = builtCtrl;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            PrefabUtility.RecordPrefabInstancePropertyModifications(animator);
            EditorUtility.SetDirty(animator);

            var sockets = instance.AddComponent<WeaponSocketManager>();
            sockets.AutoBindSockets();

            var loco = instance.AddComponent<HeroLocomotionController>();
            loco.heroName = spec.DisplayName;
            loco.realHeightMeters = spec.Height;
            loco.isLocallyControlled = (spec.Id == "DavidFlores");

            string prefabPath = $"{PrefabsDir}/PF_Hero_{spec.Id}.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null)
            {
                AssetDatabase.DeleteAsset(prefabPath);
            }
            var savedPrefab = PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
            UnityEngine.Object.DestroyImmediate(instance);
            prefabs[spec.Id] = savedPrefab;
            Debug.Log($"[HeroSetupBuilder] Built {prefabPath} (Height={spec.Height:F2}m, URP Mats={heroMatLookup.Count}, Clips={animClips.Count}, Sockets R={sockets.rightHandSocket != null} L={sockets.leftHandSocket != null} Back={sockets.backSocket != null})");
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // Place all 5 T-pose heroes in PortDeSalou.unity right in front of Club Nautic & render close-up!
        if (File.Exists(PortScenePath))
        {
            var scene = EditorSceneManager.OpenScene(PortScenePath, OpenSceneMode.Single);
            var existingGroup = GameObject.Find("07_Playable_Heroes_TPose_Lineup");
            if (existingGroup != null) UnityEngine.Object.DestroyImmediate(existingGroup);

            var group = new GameObject("07_Playable_Heroes_TPose_Lineup");
            group.transform.position = new Vector3(-11.0f, 1.45f, -57.5f);
            group.transform.rotation = Quaternion.Euler(0f, 162f, 0f);

            var spawnedHeroes = new List<(GameObject go, HeroSpec spec)>();
            foreach (var spec in specs)
            {
                if (!prefabs.TryGetValue(spec.Id, out var pf) || pf == null) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(pf);
                go.name = $"Hero_{spec.Id}";
                go.transform.SetParent(group.transform, false);
                go.transform.localPosition = new Vector3(spec.LineupX, 0f, 0f);
                go.transform.localRotation = Quaternion.identity;
                spawnedHeroes.Add((go, spec));
            }

            var oldCam = GameObject.Find("Cam_Heroes_TPose_CloseUp");
            if (oldCam != null) UnityEngine.Object.DestroyImmediate(oldCam);
            var camGo = new GameObject("Cam_Heroes_TPose_CloseUp");
            camGo.transform.SetParent(group.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 1.15f, 6.2f);
            camGo.transform.LookAt(group.transform.TransformPoint(new Vector3(0f, 1.0f, 0f)));
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 40f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.42f, 0.72f, 0.96f);
            cam.enabled = false;

            var oldFaceCam = GameObject.Find("Cam_Heroes_Faces_CloseUp");
            if (oldFaceCam != null) UnityEngine.Object.DestroyImmediate(oldFaceCam);
            var faceCamGo = new GameObject("Cam_Heroes_Faces_CloseUp");
            faceCamGo.transform.SetParent(group.transform, false);
            faceCamGo.transform.localPosition = new Vector3(0f, 1.56f, 2.75f);
            faceCamGo.transform.LookAt(group.transform.TransformPoint(new Vector3(0f, 1.54f, 0f)));
            var faceCam = faceCamGo.AddComponent<Camera>();
            faceCam.fieldOfView = 28f;
            faceCam.clearFlags = CameraClearFlags.SolidColor;
            faceCam.backgroundColor = new Color(0.42f, 0.72f, 0.96f);
            faceCam.enabled = false;

            EditorSceneManager.SaveScene(scene, PortScenePath);

            string pngPath = @"C:\Users\javie\Desktop\Orcos 4\Concept Art\10_unity6_5_heroes_tpose_3d.png";
            RenderCam(cam, pngPath, 1280, 720);

            // Temporarily bring the 5 heroes into a tight portrait lineup for a crystal-clear close-up of all 5 unique faces,
            // then immediately restore their exact wide T-pose spacing!
            float[] tightXs = { -1.16f, -0.58f, 0.0f, 0.58f, 1.16f };
            float[] tightZs = { 0.0f, 0.14f, 0.0f, 0.14f, 0.0f };
            for (int i = 0; i < spawnedHeroes.Count && i < tightXs.Length; i++)
            {
                spawnedHeroes[i].go.transform.localPosition = new Vector3(tightXs[i], 0f, tightZs[i]);
            }

            string facePngPath = @"C:\Users\javie\Desktop\Orcos 4\Concept Art\24_unity6_5_heroes_faces_closeup.png";
            RenderCam(faceCam, facePngPath, 1600, 720);

            foreach (var item in spawnedHeroes)
            {
                item.go.transform.localPosition = new Vector3(item.spec.LineupX, 0f, 0f);
            }
            EditorSceneManager.SaveScene(scene, PortScenePath);
        }

        Debug.Log("[HeroSetupBuilder] All 5 pure-Quaternius URP playable heroes set up with ZERO pink materials!");
    }

    private static Material CreateOrUpdateHeroUrpMaterial(string heroMatDir, string matName, Material srcMat, string heroId, Shader urpLit)
    {
        string assetPath = $"{heroMatDir}/{matName}.mat";
        var m = new Material(urpLit) { name = matName };

        // Read base color / metallic / smoothness from embedded FBX material if available
        Color baseCol = Color.white;
        if (srcMat != null)
        {
            if (srcMat.HasProperty("_BaseColor")) baseCol = srcMat.GetColor("_BaseColor");
            else if (srcMat.HasProperty("_Color")) baseCol = srcMat.GetColor("_Color");
        }

        Texture2D baseTex = ResolveBaseTexture(matName, heroId);
        Texture2D normTex = ResolveNormalTexture(matName, heroId);
        float metallic = 0f;
        float smoothness = 0.36f;

        if (matName.Contains("_Steel"))
        {
            baseCol = new Color(0.76f, 0.79f, 0.84f, 1f);
            metallic = 0.80f;
            smoothness = 0.70f;
        }
        else if (matName.Contains("_Bronze"))
        {
            baseCol = new Color(0.56f, 0.40f, 0.26f, 1f);
            metallic = 0.45f;
            smoothness = 0.56f;
        }
        else if (matName.Contains("_ArcaneSteel"))
        {
            baseCol = new Color(0.28f, 0.84f, 1.0f, 1f);
            metallic = 0.68f;
            smoothness = 0.76f;
            m.SetColor("_EmissionColor", new Color(0.18f, 1.25f, 1.75f, 1f));
            m.EnableKeyword("_EMISSION");
        }
        else if (matName.Contains("_Eyes"))
        {
            smoothness = 0.85f;
        }
        else if (matName.Contains("_Skin"))
        {
            smoothness = 0.34f;
        }
        else if (matName.Contains("_Hair") || matName.Contains("_Beard"))
        {
            smoothness = 0.28f;
        }
        else if (matName.Contains("_GlassesFrame"))
        {
            baseCol = new Color(0.38f, 0.20f, 0.08f, 1f);
            metallic = 0.06f;
            smoothness = 0.78f;
        }
        else if (matName.Contains("_GlassesLens"))
        {
            baseCol = new Color(0.90f, 0.96f, 1.0f, 0.14f);
            metallic = 0.08f;
            smoothness = 0.96f;
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
        else if (matName.Contains("_SunglassesFrame"))
        {
            baseCol = new Color(0.06f, 0.06f, 0.07f, 1f);
            metallic = 0.18f;
            smoothness = 0.76f;
        }
        else if (matName.Contains("_SunglassesLens"))
        {
            baseCol = new Color(0.04f, 0.18f, 0.14f, 1f);
            metallic = 0.58f;
            smoothness = 0.94f;
        }
        else if (matName.Contains("_OutfitAcc"))
        {
            metallic = 0.22f;
            smoothness = 0.52f;
        }

        if (baseTex != null)
        {
            m.SetTexture("_BaseMap", baseTex);
            m.SetColor("_BaseColor", Color.white);
        }
        else
        {
            m.SetColor("_BaseColor", baseCol);
        }

        m.SetFloat("_Metallic", metallic);
        m.SetFloat("_Smoothness", smoothness);

        if (normTex != null)
        {
            m.SetTexture("_BumpMap", normTex);
            m.SetFloat("_BumpScale", 0.85f);
            m.EnableKeyword("_NORMALMAP");
        }

        AssetDatabase.CreateAsset(m, assetPath);
        EditorUtility.SetDirty(m);
        return AssetDatabase.LoadAssetAtPath<Material>(assetPath);
    }

    private static void EnsureZeroPinkMaterialsOnHierarchy(
        GameObject root,
        string heroId,
        string heroMatDir,
        Dictionary<string, Material> heroMatLookup,
        Shader urpLit)
    {
        var renderers = root.GetComponentsInChildren<Renderer>(true);
        foreach (var r in renderers)
        {
            var mats = r.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                var cur = mats[i];
                bool isBroken = cur == null
                             || cur.shader == null
                             || cur.shader != urpLit
                             || cur.shader.name.Contains("Error", StringComparison.OrdinalIgnoreCase);

                if (cur != null && heroMatLookup.TryGetValue(cur.name, out var mapped) && mapped != null)
                {
                    if (cur != mapped)
                    {
                        mats[i] = mapped;
                        changed = true;
                    }
                    continue;
                }

                if (isBroken)
                {
                    string fallbackName = cur != null ? cur.name : $"{heroId}_FallbackMat_{i}";
                    var fixedMat = CreateOrUpdateHeroUrpMaterial(heroMatDir, fallbackName, cur, heroId, urpLit);
                    heroMatLookup[fallbackName] = fixedMat;
                    mats[i] = fixedMat;
                    changed = true;
                }
            }
            if (changed)
            {
                r.sharedMaterials = mats;
            }
        }
    }

    private static Texture2D ResolveBaseTexture(string matName, string heroId)
    {
        if (matName.Contains("_Skin")) return LoadTex($"Tex_Skin_{heroId}.png");
        if (matName.Contains("_Eyes")) return LoadTex($"Tex_Eye_{heroId}.png") ?? LoadTex("T_Eye_Brown.png");
        if (matName.Contains("_Hair") || matName.Contains("_Beard")) return LoadTex($"Tex_Hair_{heroId}.png");
        if (matName.Contains("_GlassesFrame")) return LoadTex("Tex_Tortoiseshell_JavierCallejo.png");

        if (matName.Contains("_OutfitBody"))
        {
            return heroId switch
            {
                "DavidFlores"   => LoadTex("Tex_Ranger_DavidFlores.png"),
                "MihailYavorov" => LoadTex("Tex_Ranger_MihailYavorov.png"),
                "JavierCallejo" => LoadTex("Tex_Peasant_JavierCallejo.png"),
                "Vadillo"       => LoadTex("Tex_Ranger_OrangeBody_Vadillo.png"),
                "NachoDelPaso"  => LoadTex("Tex_Peasant_NachoDelPaso.png"),
                _ => null
            };
        }

        if (matName.Contains("_OutfitMain"))
        {
            return heroId switch
            {
                "DavidFlores"   => LoadTex("Tex_Ranger_DavidFlores.png"),
                "MihailYavorov" => LoadTex("Tex_Ranger_MihailYavorov.png"),
                "JavierCallejo" => LoadTex("Tex_Peasant_JavierCallejo.png"),
                "Vadillo"       => LoadTex("Tex_Ranger_Vadillo.png"),
                "NachoDelPaso"  => LoadTex("Tex_Peasant_NachoDelPaso.png"),
                _ => null
            };
        }

        if (matName.Contains("_OutfitBelt"))
        {
            return heroId switch
            {
                "DavidFlores"   => LoadTex("Tex_Ranger_Belt_DavidFlores.png"),
                "MihailYavorov" => LoadTex("Tex_Ranger_MihailYavorov.png"),
                "JavierCallejo" => LoadTex("Tex_Ranger_DavidFlores.png"),
                "Vadillo"       => LoadTex("Tex_Ranger_Vadillo.png"),
                "NachoDelPaso"  => LoadTex("Tex_Ranger_NachoDelPaso.png"),
                _ => null
            };
        }

        if (matName.Contains("_OutfitAcc"))
        {
            return heroId switch
            {
                "DavidFlores"   => LoadTex("Tex_Ranger_DavidFlores.png"),
                "MihailYavorov" => LoadTex("Tex_Ranger_MihailYavorov.png"),
                "JavierCallejo" => LoadTex("Tex_Ranger_DavidFlores.png"),
                "Vadillo"       => LoadTex("Tex_Ranger_Vadillo.png"),
                "NachoDelPaso"  => LoadTex("Tex_Ranger_NachoDelPaso.png"),
                _ => null
            };
        }

        return null;
    }

    private static Texture2D ResolveNormalTexture(string matName, string heroId)
    {
        if (matName.Contains("_Skin")) return LoadTex("T_Superhero_Male_Normal.png");
        if (matName.Contains("_Hair") || matName.Contains("_Beard"))
        {
            return heroId == "Vadillo"
                ? (LoadTex("T_Hair_2_Normal.png") ?? LoadTex("T_Hair_1_Normal.png"))
                : LoadTex("T_Hair_1_Normal.png");
        }
        if (matName.Contains("_OutfitBody") || matName.Contains("_OutfitMain"))
        {
            return (heroId == "JavierCallejo" || heroId == "NachoDelPaso")
                ? LoadTex("T_Peasant_Normal.png")
                : LoadTex("T_Ranger_Normal.png");
        }
        if (matName.Contains("_OutfitBelt") || matName.Contains("_OutfitAcc") || matName.Contains("_Steel") || matName.Contains("_Bronze") || matName.Contains("_ArcaneSteel"))
        {
            return LoadTex("T_Ranger_Normal.png");
        }
        return null;
    }

    private static AnimatorController BuildHeroAnimatorController(
        string ctrlPath,
        AnimationClip idleClip,
        AnimationClip walkClip,
        AnimationClip jogClip,
        AnimationClip sprintClip,
        AnimationClip jumpStartClip,
        AnimationClip jumpLoopClip,
        AnimationClip jumpLandClip,
        AnimationClip rollClip,
        AnimationClip meleeClip,
        AnimationClip thrustClip,
        AnimationClip rangedClip,
        AnimationClip channelClip,
        AnimationClip tposeClip)
    {
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ctrlPath);
        ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ctrl.AddParameter("VerticalVel", AnimatorControllerParameterType.Float);
        ctrl.AddParameter(new AnimatorControllerParameter
        {
            name = "IsGrounded",
            type = AnimatorControllerParameterType.Bool,
            defaultBool = true
        });
        ctrl.AddParameter("IsChanneling", AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("TriggerJump", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("TriggerDash", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("TriggerMelee", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("TriggerThrust", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("TriggerRanged", AnimatorControllerParameterType.Trigger);

        var sm = ctrl.layers[0].stateMachine;

        // 1. Smooth 1D Locomotion BlendTree: Idle (0.0) -> Walk (0.25) -> Jog (0.64) -> Sprint (1.0)
        var sLocomotion = ctrl.CreateBlendTreeInController("Locomotion", out BlendTree blendTree, 0);
        blendTree.name = "LocomotionBlendTree";
        blendTree.blendType = BlendTreeType.Simple1D;
        blendTree.blendParameter = "Speed";
        blendTree.useAutomaticThresholds = false;
        if (idleClip != null)   blendTree.AddChild(idleClip, 0.00f);
        if (walkClip != null)   blendTree.AddChild(walkClip, 0.25f);
        if (jogClip != null)    blendTree.AddChild(jogClip, 0.64f);
        if (sprintClip != null) blendTree.AddChild(sprintClip, 1.00f);

        // 2. 3-Stage Jump & Airborne State Machine (Jump_Start -> Jump_Loop -> Jump_Land)
        var sJumpStart = sm.AddState("Jump_Start", new Vector3(200f, -90f, 0f));
        if (jumpStartClip != null) sJumpStart.motion = jumpStartClip;
        sJumpStart.speed = 1.25f;

        var sJumpLoop = sm.AddState("Jump_Loop", new Vector3(440f, -90f, 0f));
        if (jumpLoopClip != null) sJumpLoop.motion = jumpLoopClip;

        var sJumpLand = sm.AddState("Jump_Land", new Vector3(640f, -10f, 0f));
        if (jumpLandClip != null) sJumpLand.motion = jumpLandClip;
        sJumpLand.speed = 1.45f;

        // 3. Athletic Dodge Roll
        var sRoll = sm.AddState("Dodge_Roll", new Vector3(540f, 120f, 0f));
        if (rollClip != null) sRoll.motion = rollClip;
        sRoll.speed = 1.55f;

        // 4. Combat & Reference States
        var sMelee = sm.AddState("Attack_Melee", new Vector3(180f, 230f, 0f));
        if (meleeClip != null) sMelee.motion = meleeClip;
        sMelee.speed = 1.25f;

        var sThrust = sm.AddState("Attack_Thrust", new Vector3(360f, 290f, 0f));
        if (thrustClip != null) sThrust.motion = thrustClip;
        sThrust.speed = 1.45f;

        var sRanged = sm.AddState("Attack_Ranged", new Vector3(530f, 230f, 0f));
        if (rangedClip != null) sRanged.motion = rangedClip;

        var sChannel = sm.AddState("Channel_Flamethrower", new Vector3(700f, 200f, 0f));
        if (channelClip != null) sChannel.motion = channelClip;

        var sTPose = sm.AddState("T_Pose", new Vector3(0f, 230f, 0f));
        if (tposeClip != null) sTPose.motion = tposeClip;

        sm.defaultState = sLocomotion;

        // Jump start -> airborne loop -> landing -> locomotion
        var anyToJump = sm.AddAnyStateTransition(sJumpStart);
        anyToJump.AddCondition(AnimatorConditionMode.If, 0f, "TriggerJump");
        anyToJump.canTransitionToSelf = false;
        anyToJump.hasExitTime = false;
        anyToJump.duration = 0.05f;

        var jumpStartToLoop = sJumpStart.AddTransition(sJumpLoop);
        jumpStartToLoop.hasExitTime = true;
        jumpStartToLoop.exitTime = 0.72f;
        jumpStartToLoop.duration = 0.08f;

        var jumpStartToLand = sJumpStart.AddTransition(sJumpLand);
        jumpStartToLand.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
        jumpStartToLand.AddCondition(AnimatorConditionMode.Less, 0.1f, "VerticalVel");
        jumpStartToLand.hasExitTime = false;
        jumpStartToLand.duration = 0.06f;

        var fallFromLocomotion = sLocomotion.AddTransition(sJumpLoop);
        fallFromLocomotion.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");
        fallFromLocomotion.AddCondition(AnimatorConditionMode.Less, -2.5f, "VerticalVel");
        fallFromLocomotion.hasExitTime = false;
        fallFromLocomotion.duration = 0.12f;

        var jumpLoopToLand = sJumpLoop.AddTransition(sJumpLand);
        jumpLoopToLand.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
        jumpLoopToLand.hasExitTime = false;
        jumpLoopToLand.duration = 0.06f;

        var jumpLandToLocoFast = sJumpLand.AddTransition(sLocomotion);
        jumpLandToLocoFast.AddCondition(AnimatorConditionMode.Greater, 0.15f, "Speed");
        jumpLandToLocoFast.hasExitTime = true;
        jumpLandToLocoFast.exitTime = 0.42f;
        jumpLandToLocoFast.duration = 0.10f;

        var jumpLandToLoco = sJumpLand.AddTransition(sLocomotion);
        jumpLandToLoco.hasExitTime = true;
        jumpLandToLoco.exitTime = 0.78f;
        jumpLandToLoco.duration = 0.12f;

        // Dodge Roll
        var anyToRoll = sm.AddAnyStateTransition(sRoll);
        anyToRoll.AddCondition(AnimatorConditionMode.If, 0f, "TriggerDash");
        anyToRoll.canTransitionToSelf = false;
        anyToRoll.hasExitTime = false;
        anyToRoll.duration = 0.05f;

        var rollToLoco = sRoll.AddTransition(sLocomotion);
        rollToLoco.hasExitTime = true;
        rollToLoco.exitTime = 0.80f;
        rollToLoco.duration = 0.12f;

        // Attacks -> Locomotion
        var anyToMelee = sm.AddAnyStateTransition(sMelee);
        anyToMelee.AddCondition(AnimatorConditionMode.If, 0f, "TriggerMelee");
        anyToMelee.canTransitionToSelf = false;
        anyToMelee.hasExitTime = false;
        anyToMelee.duration = 0.05f;

        var meleeToLoco = sMelee.AddTransition(sLocomotion);
        meleeToLoco.hasExitTime = true;
        meleeToLoco.exitTime = 0.84f;
        meleeToLoco.duration = 0.12f;

        var anyToThrust = sm.AddAnyStateTransition(sThrust);
        anyToThrust.AddCondition(AnimatorConditionMode.If, 0f, "TriggerThrust");
        anyToThrust.canTransitionToSelf = false;
        anyToThrust.hasExitTime = false;
        anyToThrust.duration = 0.04f;

        var thrustToLoco = sThrust.AddTransition(sLocomotion);
        thrustToLoco.hasExitTime = true;
        thrustToLoco.exitTime = 0.78f;
        thrustToLoco.duration = 0.10f;

        var anyToRanged = sm.AddAnyStateTransition(sRanged);
        anyToRanged.AddCondition(AnimatorConditionMode.If, 0f, "TriggerRanged");
        anyToRanged.canTransitionToSelf = false;
        anyToRanged.hasExitTime = false;
        anyToRanged.duration = 0.05f;

        var rangedToLoco = sRanged.AddTransition(sLocomotion);
        rangedToLoco.hasExitTime = true;
        rangedToLoco.exitTime = 0.84f;
        rangedToLoco.duration = 0.12f;

        var locoToChannel = sLocomotion.AddTransition(sChannel);
        locoToChannel.AddCondition(AnimatorConditionMode.If, 0f, "IsChanneling");
        locoToChannel.hasExitTime = false;
        locoToChannel.duration = 0.08f;

        var channelToLoco = sChannel.AddTransition(sLocomotion);
        channelToLoco.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsChanneling");
        channelToLoco.hasExitTime = false;
        channelToLoco.duration = 0.10f;

        EditorUtility.SetDirty(ctrl);
        return ctrl;
    }

    private static void ConfigureNormalMaps()
    {
        if (!AssetDatabase.IsValidFolder(TexturesDir)) return;
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { TexturesDir }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!path.EndsWith("_Normal.png", StringComparison.OrdinalIgnoreCase)) continue;
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti != null && ti.textureType != TextureImporterType.NormalMap)
            {
                ti.textureType = TextureImporterType.NormalMap;
                ti.SaveAndReimport();
            }
        }
    }

    private static List<AnimationClip> ConfigureQuaterniusUalLibrary()
    {
        var result = new List<AnimationClip>();
        var imp = AssetImporter.GetAtPath(QuatUalPath) as ModelImporter;
        if (imp == null) return result;

        bool dirty = false;
        if (!imp.bakeAxisConversion) { imp.bakeAxisConversion = true; dirty = true; }
        if (imp.animationType != ModelImporterAnimationType.Human)
        {
            imp.animationType = ModelImporterAnimationType.Human;
            imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            dirty = true;
        }
        var clips = imp.defaultClipAnimations;
        if (clips != null && clips.Length > 0)
        {
            foreach (var c in clips)
            {
                if (c.name.EndsWith("_Loop", StringComparison.OrdinalIgnoreCase)
                    || c.name.Contains("Idle", StringComparison.OrdinalIgnoreCase))
                {
                    c.loopTime = true;
                }
                // CRITICAL: Lock Root Height Y Based Upon FEET (heightFromFeet = true!) so Humanoid retargeting NEVER drops hips to Y=0!
                c.lockRootHeightY = true;
                c.keepOriginalPositionY = false;
                c.heightFromFeet = true;
                c.lockRootPositionXZ = true;
                c.lockRootRotation = true;
            }
            imp.clipAnimations = clips;
            dirty = true;
        }
        if (dirty) imp.SaveAndReimport();

        result.AddRange(AssetDatabase.LoadAllAssetsAtPath(QuatUalPath)
            .OfType<AnimationClip>()
            .Where(c => !c.name.StartsWith("__preview__", StringComparison.Ordinal)));
        return result;
    }

    private static Texture2D LoadTex(string filename)
    {
        return AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesDir}/{filename}");
    }

    private static AnimationClip FindClip(List<AnimationClip> clips, string namePart)
    {
        if (clips == null || clips.Count == 0) return null;
        string suffix = "|" + namePart;
        return clips.FirstOrDefault(c => string.Equals(c.name, namePart, StringComparison.OrdinalIgnoreCase))
            ?? clips.FirstOrDefault(c => c.name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            ?? clips.FirstOrDefault(c => c.name.IndexOf(namePart, StringComparison.OrdinalIgnoreCase) >= 0
                                      && c.name.IndexOf("Swim", StringComparison.OrdinalIgnoreCase) < 0
                                      && c.name.IndexOf("Crouch", StringComparison.OrdinalIgnoreCase) < 0
                                      && c.name.IndexOf("Sitting", StringComparison.OrdinalIgnoreCase) < 0);
    }

    private static void RenderCam(Camera cam, string path, int w, int h)
    {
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
        File.WriteAllBytes(path, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
        cam.enabled = false;
        Debug.Log($"[HeroSetupBuilder] Rendered {path}");
    }

    private static void EnsureDirs()
    {
        foreach (var d in new[] { "Assets/Scripts", "Assets/Scripts/Characters", "Assets/Prefabs", PrefabsDir, AnimDir, "Assets/Materials", MatDir })
        {
            if (!AssetDatabase.IsValidFolder(d))
            {
                AssetDatabase.CreateFolder(Path.GetDirectoryName(d).Replace("\\", "/"), Path.GetFileName(d));
            }
        }
    }
}
