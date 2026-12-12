using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Orcos4.Characters;
using Orcos4.Gameplay;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class GameplayTestSetup
{
    private const string WeaponsModelDir = "Assets/Models/Weapons";
    private const string WeaponsTexDir = "Assets/Textures/Weapons";
    private const string WeaponsMatDir = "Assets/Materials/Weapons";
    private const string WeaponsPrefabDir = "Assets/Prefabs/Weapons";

    private const string EnemyImportDir = "Assets/Imports/Enemies/Quaternius";
    private const string EnemyMatDir = "Assets/Materials/Enemies";
    private const string EnemyPrefabDir = "Assets/Prefabs/Enemies";
    private const string QuatUalPath = "Assets/Imports/Characters/Quaternius/UAL1_Standard.fbx";
    private const string AnimDir = "Assets/Animations";

    private const string TrapMatDir = "Assets/Materials/Traps";
    private const string TrapPrefabDir = "Assets/Prefabs/Traps";

    private const string HeroPrefabDir = "Assets/Prefabs/Characters";
    private const string PortScenePath = "Assets/Scenes/PortDeSalou.unity";
    private const float PierY = 1.45f;

    private struct EnemyPrefabSpec
    {
        public string PrefabName;
        public string DisplayName;
        public string FbxFile;
        public string MatFolder;
        public string BaseColorTex;
        public string NormalTex;
        public string EmissiveTex;
        public string EyeTex;
        public Color BaseTint;
        public float Scale;
        public float MoveSpeed;
        public float MaxHealth;
        public int GoldReward;
        public int RiftDamage;
        public float KnockbackMult;
    }

    [MenuItem("Orcos 4/Setup Playable Gameplay Sandbox in PortDeSalou")]
    public static void SetupGameplaySandbox()
    {
        Debug.Log("[GameplayTestSetup] Building Orcos 4 Port de Salou Vertical-Slice Demo (Quaternius Enemies + Traps + 5-Wave Loop + Weapons)...");
        EnsureDirs();
        AssetDatabase.Refresh();

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

        // 1. Modular 3-Weapon Arsenal (Runic Broadsword, Arcane Staff, & Mihail's Giant Cigarette!)
        ConfigureWeaponNormalMaps();
        var weaponMats = CreateWeaponMaterials(urpLit);
        var meleePrefab = BuildWeaponPrefab(
            $"{WeaponsModelDir}/Weapon_Melee_RunicSword.fbx",
            $"{WeaponsPrefabDir}/PF_Weapon_Melee.prefab",
            "PF_Weapon_Melee",
            true,
            weaponMats);

        var magicPrefab = BuildWeaponPrefab(
            $"{WeaponsModelDir}/Weapon_Magic_ArcaneStaff.fbx",
            $"{WeaponsPrefabDir}/PF_Weapon_Magic.prefab",
            "PF_Weapon_Magic",
            false,
            weaponMats);

        var cigarettePrefab = BuildGiantCigarettePrefab(urpLit);

        // 2. Real Animated Quaternius 3D Enemies (Zero-Pink URP Pipeline!)
        ConfigureEnemyNormalMaps();
        var enemyCtrl = BuildEnemyAnimatorController();

        var impPrefab = BuildQuaterniusEnemyPrefab(new EnemyPrefabSpec
        {
            PrefabName = "PF_Enemy_ImpRunner",
            DisplayName = "Imp Corredor",
            FbxFile = "Imp.fbx",
            MatFolder = "Imp",
            BaseColorTex = "T_Imp_BaseColor_1.png",
            NormalTex = "T_Imp_Normal.png",
            EmissiveTex = "T_Imp_Emissive.png",
            EyeTex = null,
            BaseTint = Color.white,
            Scale = 1.0f,
            MoveSpeed = 5.8f,
            MaxHealth = 50f,
            GoldReward = 25,
            RiftDamage = 1,
            KnockbackMult = 1.45f
        }, enemyCtrl, urpLit);

        var puglinPrefab = BuildQuaterniusEnemyPrefab(new EnemyPrefabSpec
        {
            PrefabName = "PF_Enemy_PuglinGoblin",
            DisplayName = "Goblin Puglin",
            FbxFile = "Puglin.fbx",
            MatFolder = "Puglin",
            BaseColorTex = "T_Puglin_BaseColor_1.png",
            NormalTex = "T_Puglin_Normal.png",
            EmissiveTex = "T_Puglin_Emissive.png",
            EyeTex = null,
            BaseTint = Color.white,
            Scale = 1.05f,
            MoveSpeed = 4.5f,
            MaxHealth = 90f,
            GoldReward = 35,
            RiftDamage = 1,
            KnockbackMult = 1.2f
        }, enemyCtrl, urpLit);

        var orcWarriorPrefab = BuildQuaterniusEnemyPrefab(new EnemyPrefabSpec
        {
            PrefabName = "PF_Enemy_OrcWarrior",
            DisplayName = "Orco Guerrero",
            FbxFile = "Orc_Male.fbx",
            MatFolder = "OrcWarrior",
            BaseColorTex = "T_Orc_Male_BaseColor_1.png",
            NormalTex = "T_Orc_Male_Normal.png",
            EmissiveTex = null,
            EyeTex = "T_Eye_Orc.png",
            BaseTint = Color.white,
            Scale = 1.12f,
            MoveSpeed = 3.5f,
            MaxHealth = 155f,
            GoldReward = 55,
            RiftDamage = 1,
            KnockbackMult = 1.0f
        }, enemyCtrl, urpLit);

        var orcBrutePrefab = BuildQuaterniusEnemyPrefab(new EnemyPrefabSpec
        {
            PrefabName = "PF_Enemy_OrcBrute",
            DisplayName = "Bruto Orco",
            FbxFile = "Orc_Male.fbx",
            MatFolder = "OrcBrute",
            BaseColorTex = "T_Orc_Male_BaseColor_3.png",
            NormalTex = "T_Orc_Male_Normal.png",
            EmissiveTex = null,
            EyeTex = "T_Eye_Orc.png",
            BaseTint = new Color(0.56f, 0.24f, 0.24f, 1f),
            Scale = 1.48f,
            MoveSpeed = 2.4f,
            MaxHealth = 380f,
            GoldReward = 125,
            RiftDamage = 3,
            KnockbackMult = 0.35f
        }, enemyCtrl, urpLit);

        // 3. 4 Stylized Procedural URP Trap Prefabs
        var trapMats = CreateTrapMaterials(urpLit);
        var barricadePrefab = BuildBarricadeTrapPrefab(trapMats);
        var spikePrefab = BuildFloorSpikesTrapPrefab(trapMats);
        var springPrefab = BuildSpringFlipTrapPrefab(trapMats);
        var tarPrefab = BuildTarTrapPrefab(trapMats);

        var dummyMats = CreatePracticeDummyMaterials(urpLit);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        if (!File.Exists(PortScenePath))
        {
            Debug.LogError($"[GameplayTestSetup] Scene not found at {PortScenePath}. Run SalouPortBuilder first.");
            return;
        }

        // 4. Assemble Playable Sandbox in PortDeSalou.unity
        var scene = EditorSceneManager.OpenScene(PortScenePath, OpenSceneMode.Single);

        GameObject oldRoot = GameObject.Find("08_Gameplay_Playtest_Sandbox");
        if (oldRoot != null)
        {
            UnityEngine.Object.DestroyImmediate(oldRoot);
        }

        var sandboxRoot = new GameObject("08_Gameplay_Playtest_Sandbox");

        // Configure Main Camera with ThirdPersonOrbitCamera
        ThirdPersonOrbitCamera orbitCam = SetupMainCamera();

        // Player Spawn by the Port de Salou sign & real East Lateral Entrance, facing the incoming Dorimar/Espigon wave!
        var spawnGo = new GameObject("Player_Spawn_PortDeSalou_Plaza");
        spawnGo.transform.SetParent(sandboxRoot.transform, false);
        spawnGo.transform.position = new Vector3(24.5f, PierY + 0.06f, -55.0f);
        spawnGo.transform.rotation = Quaternion.Euler(0f, 158f, 0f);

        // HeroSquadSwitcher wired to all 5 playable heroes (defaults to Mihail [4] with WINSTON SELECTION Giant Cigarette!)
        var switcherGo = new GameObject("HeroSquadSwitcher");
        switcherGo.transform.SetParent(sandboxRoot.transform, false);
        switcherGo.transform.position = spawnGo.transform.position;
        switcherGo.transform.rotation = spawnGo.transform.rotation;

        var switcher = switcherGo.AddComponent<HeroSquadSwitcher>();
        switcher.meleeWeaponPrefab = meleePrefab;
        switcher.magicWeaponPrefab = magicPrefab;
        switcher.giantCigaretteWeaponPrefab = cigarettePrefab;
        switcher.navajillaWeaponPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{WeaponsPrefabDir}/PF_Weapon_Navajilla.prefab");
        switcher.orbitCamera = orbitCam;
        switcher.spawnPoint = spawnGo.transform;
        switcher.startingHeroIndex = 3;
        switcher.roster = new[]
        {
            MakeHeroEntry("Javier Callejo", 1.80f, "JavierCallejo", 0),
            MakeHeroEntry("David Flores",   1.90f, "DavidFlores",   0),
            MakeHeroEntry("Nacho del Paso", 1.70f, "NachoDelPaso",  0),
            MakeHeroEntry("Mihail Yavorov", 1.85f, "MihailYavorov", 2),
            MakeHeroEntry("Vadillo",        1.80f, "Vadillo",       0),
        };

        // Ensure showcase T-Pose lineup stays purely visual (no hijacked WASD input!)
        var showcaseGroup = GameObject.Find("07_Playable_Heroes_TPose_Lineup");
        if (showcaseGroup != null)
        {
            var showcaseLocos = showcaseGroup.GetComponentsInChildren<HeroLocomotionController>(true);
            foreach (var loco in showcaseLocos)
            {
                loco.isLocallyControlled = false;
                EditorUtility.SetDirty(loco);
            }
        }

        // Complete 5-Wave Manager (Single Spawn: Gasolinera / Barco DORIMAR -> Rift_Terraza_Nautic!)
        var waveGo = new GameObject("SalouWaveManager");
        waveGo.transform.SetParent(sandboxRoot.transform, false);
        var waveMgr = waveGo.AddComponent<SalouWaveManager>();
        waveMgr.impRunnerPrefab = impPrefab;
        waveMgr.puglinGoblinPrefab = puglinPrefab;
        waveMgr.orcWarriorPrefab = orcWarriorPrefab;
        waveMgr.orcBrutePrefab = orcBrutePrefab;
        waveMgr.managerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SalouManagerOutfit.PrefabPath);
        waveMgr.startingGold = 700;
        waveMgr.maxRiftHealth = 20;
        waveMgr.allReadyCountdownSeconds = 3f;
        waveMgr.partialReadyCountdownSeconds = 20f;
        waveMgr.waveClearBonusGold = 150;
        waveMgr.totalWaves = 5;
        waveMgr.waypointsRootName = "06_Waypoints_And_Spawns";
        waveMgr.primaryLaneName = "Lane_Dorimar";
        waveMgr.fallbackLaneName = "Lane_Espigon";
        waveMgr.riftMarkerName = "Rift_Terraza_Nautic";
        waveMgr.fallbackRouteWaypoints = new[]
        {
            new Vector3(-111.0f, PierY, -183.5f),
            new Vector3(-99.5f,  PierY, -191.5f),
            new Vector3(-74.0f,  PierY, -206.5f),
            new Vector3(-32.0f,  PierY, -215.0f),
            new Vector3(12.0f,   PierY, -216.0f),
            new Vector3(47.0f,   PierY, -204.0f),
            new Vector3(53.0f,   PierY, -172.0f),
            new Vector3(47.0f,   PierY, -138.0f),
            new Vector3(40.5f,   PierY, -108.0f),
            new Vector3(36.0f,   PierY, -74.0f),
            new Vector3(22.0f,   PierY, -60.5f),
            new Vector3(11.0f,   PierY, -54.0f),
            new Vector3(-10.5f,  PierY + 0.35f, -43.2f)
        };

        // Trap Placer Controller (Keys 6-9 / B, V rotate, LMB place, X sell 75%)
        var placerGo = new GameObject("TrapPlacerController");
        placerGo.transform.SetParent(sandboxRoot.transform, false);
        var placer = placerGo.AddComponent<TrapPlacerController>();
        placer.barricadePrefab = barricadePrefab;
        placer.floorSpikesPrefab = spikePrefab;
        placer.springFlipPrefab = springPrefab;
        placer.tarPrefab = tarPrefab;
        placer.waveManager = waveMgr;
        placer.orbitCamera = orbitCam;
        placer.squadSwitcher = switcher;

        // Pre-place 2 Sample Traps on the Port de Salou pier so players immediately see traps in action!
        var sampleTrapsRoot = new GameObject("Sample_PrePlaced_Traps");
        sampleTrapsRoot.transform.SetParent(sandboxRoot.transform, false);

        if (springPrefab != null)
        {
            var sampleSpring = (GameObject)PrefabUtility.InstantiatePrefab(springPrefab);
            sampleSpring.name = "Sample_SpringTrap_PierToSea";
            sampleSpring.transform.SetParent(sampleTrapsRoot.transform, false);
            sampleSpring.transform.position = new Vector3(30.5f, PierY + 0.06f, -63.0f);
            sampleSpring.transform.rotation = Quaternion.Euler(0f, 240f, 0f); // Aimed WSW straight into the harbor marina sea!
            var t = sampleSpring.GetComponent<TrapBase>();
            if (t != null) t.isSampleTrap = true;
        }

        if (spikePrefab != null)
        {
            var sampleSpikes = (GameObject)PrefabUtility.InstantiatePrefab(spikePrefab);
            sampleSpikes.name = "Sample_FloorSpikes_NauticApproach";
            sampleSpikes.transform.SetParent(sampleTrapsRoot.transform, false);
            sampleSpikes.transform.position = new Vector3(28.5f, PierY + 0.06f, -45.5f);
            sampleSpikes.transform.rotation = Quaternion.identity;
            var t = sampleSpikes.GetComponent<TrapBase>();
            if (t != null) t.isSampleTrap = true;
        }

        // Keep 2 Static Practice Dummies near the pier edge for instant combat & knock-into-water testing during Wave 1 Prep!
        var dummiesRoot = new GameObject("Practice_Dummies_PierEdge");
        dummiesRoot.transform.SetParent(sandboxRoot.transform, false);

        CreatePracticeDummy(dummiesRoot.transform, "PracticeDummy_PierEdge_1", "Muñeco de Práctica",
            new Vector3(-5.5f, PierY, -62.2f), 0f, dummyMats);
        CreatePracticeDummy(dummiesRoot.transform, "PracticeDummy_PierEdge_2", "Muñeco de Práctica",
            new Vector3(1.5f, PierY, -62.6f), 0f, dummyMats);

        // Polished Spanish Playtest HUD
        var hudGo = new GameObject("PlaytestHUD");
        hudGo.transform.SetParent(sandboxRoot.transform, false);
        var hud = hudGo.AddComponent<PlaytestHUD>();
        hud.squadSwitcher = switcher;
        hud.orbitCamera = orbitCam;
        hud.waveManager = waveMgr;
        hud.trapPlacer = placer;

        SalouFinish.Apply();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, PortScenePath);

        Debug.Log("[GameplayTestSetup] Port de Salou Single-Player Orcs Must Die! Vertical Slice ready! (4 Quaternius Enemies + 4 Traps + 5 Waves + 5 Heroes + Spanish HUD, ZERO pink materials!)");
    }

    // =========================================================================
    //  1. QUATERNIUS HUMANOID ENEMIES & ZERO-PINK URP MATERIAL PIPELINE
    // =========================================================================

    private static void ConfigureEnemyNormalMaps()
    {
        if (!AssetDatabase.IsValidFolder(EnemyImportDir)) return;
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { EnemyImportDir }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!path.EndsWith("_Normal.png", StringComparison.OrdinalIgnoreCase)) continue;

            var texImporter = AssetImporter.GetAtPath(path) as TextureImporter;
            if (texImporter != null && texImporter.textureType != TextureImporterType.NormalMap)
            {
                texImporter.textureType = TextureImporterType.NormalMap;
                texImporter.SaveAndReimport();
            }
        }
    }

    private static AnimatorController BuildEnemyAnimatorController()
    {
        List<AnimationClip> ualClips = LoadUalClips();

        AnimationClip idleClip = FindClipByKeywords(ualClips, "Idle_Loop", "Idle");
        AnimationClip jogClip = FindClipByKeywords(ualClips, "Jog_Fwd_Loop", "Walk_Loop", "Jog", "Walk");
        AnimationClip sprintClip = FindClipByKeywords(ualClips, "Sprint_Loop", "Run_Loop", "Sprint", "Run") ?? jogClip;
        AnimationClip hitClip = FindClipByKeywords(ualClips, "Hit_Chest", "Hit_Head", "Hit_React", "Hit");
        AnimationClip deathClip = FindClipByKeywords(ualClips, "Death01", "Death", "Die");

        string ctrlPath = $"{AnimDir}/AC_Enemy_Humanoid.controller";
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ctrlPath);
        ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ctrl.AddParameter("TriggerHit", AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("TriggerDeath", AnimatorControllerParameterType.Trigger);

        var sm = ctrl.layers[0].stateMachine;

        var sIdle = sm.AddState("Idle", new Vector3(240f, 80f, 0f));
        if (idleClip != null) sIdle.motion = idleClip;

        var sJog = sm.AddState("Jog", new Vector3(480f, 80f, 0f));
        if (jogClip != null) sJog.motion = jogClip;

        var sSprint = sm.AddState("Sprint", new Vector3(720f, 80f, 0f));
        if (sprintClip != null) sSprint.motion = sprintClip;

        var sHit = sm.AddState("Hit_React", new Vector3(480f, 220f, 0f));
        if (hitClip != null) sHit.motion = hitClip;

        var sDeath = sm.AddState("Death", new Vector3(720f, 220f, 0f));
        if (deathClip != null) sDeath.motion = deathClip;

        sm.defaultState = sIdle;

        var idleToJog = sIdle.AddTransition(sJog);
        idleToJog.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
        idleToJog.hasExitTime = false;
        idleToJog.duration = 0.12f;

        var jogToIdle = sJog.AddTransition(sIdle);
        jogToIdle.AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");
        jogToIdle.hasExitTime = false;
        jogToIdle.duration = 0.14f;

        var jogToSprint = sJog.AddTransition(sSprint);
        jogToSprint.AddCondition(AnimatorConditionMode.Greater, 1.35f, "Speed");
        jogToSprint.hasExitTime = false;
        jogToSprint.duration = 0.12f;

        var sprintToJog = sSprint.AddTransition(sJog);
        sprintToJog.AddCondition(AnimatorConditionMode.Less, 1.25f, "Speed");
        sprintToJog.hasExitTime = false;
        sprintToJog.duration = 0.14f;

        var anyToHit = sm.AddAnyStateTransition(sHit);
        anyToHit.AddCondition(AnimatorConditionMode.If, 0f, "TriggerHit");
        anyToHit.canTransitionToSelf = false;
        anyToHit.hasExitTime = false;
        anyToHit.duration = 0.05f;

        var hitToJog = sHit.AddTransition(sJog);
        hitToJog.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
        hitToJog.hasExitTime = true;
        hitToJog.exitTime = 0.78f;
        hitToJog.duration = 0.10f;

        var hitToIdle = sHit.AddTransition(sIdle);
        hitToIdle.hasExitTime = true;
        hitToIdle.exitTime = 0.82f;
        hitToIdle.duration = 0.10f;

        var anyToDeath = sm.AddAnyStateTransition(sDeath);
        anyToDeath.AddCondition(AnimatorConditionMode.If, 0f, "TriggerDeath");
        anyToDeath.canTransitionToSelf = false;
        anyToDeath.hasExitTime = false;
        anyToDeath.duration = 0.08f;

        EditorUtility.SetDirty(ctrl);
        Debug.Log($"[GameplayTestSetup] Built {ctrlPath} (Idle={idleClip != null}, Jog={jogClip != null}, Sprint={sprintClip != null}, Hit={hitClip != null}, Death={deathClip != null})");
        return ctrl;
    }

    private static List<AnimationClip> LoadUalClips()
    {
        var result = new List<AnimationClip>();
        if (!File.Exists(QuatUalPath)) return result;

        var importer = AssetImporter.GetAtPath(QuatUalPath) as ModelImporter;
        if (importer != null)
        {
            bool changed = false;
            if (importer.animationType != ModelImporterAnimationType.Human)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                changed = true;
            }
            if (!importer.importAnimation)
            {
                importer.importAnimation = true;
                changed = true;
            }
            if (changed) importer.SaveAndReimport();
        }

        result.AddRange(AssetDatabase.LoadAllAssetsAtPath(QuatUalPath)
            .OfType<AnimationClip>()
            .Where(c => c != null && !c.name.StartsWith("__preview__", StringComparison.Ordinal)));
        return result;
    }

    private static AnimationClip FindClipByKeywords(List<AnimationClip> clips, params string[] keywords)
    {
        for (int k = 0; k < keywords.Length; k++)
        {
            string kw = keywords[k];
            string suffix = "|" + kw;
            var exact = clips.FirstOrDefault(c => c.name.Equals(kw, StringComparison.OrdinalIgnoreCase)
                                               || c.name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
            if (exact != null) return exact;
            var partial = clips.FirstOrDefault(c => c.name.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0
                                                 && c.name.IndexOf("Swim", StringComparison.OrdinalIgnoreCase) < 0
                                                 && c.name.IndexOf("Crouch", StringComparison.OrdinalIgnoreCase) < 0
                                                 && c.name.IndexOf("Sitting", StringComparison.OrdinalIgnoreCase) < 0);
            if (partial != null) return partial;
        }
        return null;
    }

    private static GameObject BuildQuaterniusEnemyPrefab(EnemyPrefabSpec spec, AnimatorController ctrl, Shader urpLit)
    {
        string fbxPath = $"{EnemyImportDir}/{spec.FbxFile}";
        var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
        if (importer == null)
        {
            Debug.LogError($"[GameplayTestSetup] Missing Quaternius enemy FBX at {fbxPath}!");
            return null;
        }

        // Only configure & remap the shared FBX once cleanly (OrcBrute reuses Orc_Male.fbx with its own override materials!)
        string matDir = $"{EnemyMatDir}/{spec.MatFolder}";
        if (!AssetDatabase.IsValidFolder(matDir))
        {
            AssetDatabase.CreateFolder(EnemyMatDir, spec.MatFolder);
        }

        bool isPrimaryOwnerOfFbx = spec.MatFolder != "OrcBrute";
        if (isPrimaryOwnerOfFbx)
        {
            var oldMap = importer.GetExternalObjectMap();
            foreach (var kvp in oldMap)
            {
                if (kvp.Key.type == typeof(Material))
                {
                    importer.RemoveRemap(kvp.Key);
                }
            }

            importer.bakeAxisConversion = true;
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = false;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.SaveAndReimport();
        }

        Texture2D baseTex = LoadEnemyTex(spec.BaseColorTex);
        Texture2D normTex = LoadEnemyTex(spec.NormalTex);
        Texture2D emissiveTex = LoadEnemyTex(spec.EmissiveTex);
        Texture2D eyeTex = LoadEnemyTex(spec.EyeTex);

        var bodyMat = CreateOrUpdateEnemyUrpMaterial(
            matDir, $"M_{spec.MatFolder}_Body", baseTex, normTex, emissiveTex, spec.BaseTint, 0.34f, 0.08f, urpLit);

        Material eyeMat = null;
        if (eyeTex != null)
        {
            Color eyeTint = spec.MatFolder == "OrcBrute" ? new Color(1.0f, 0.32f, 0.16f, 1f) : Color.white;
            eyeMat = CreateOrUpdateEnemyUrpMaterial(
                matDir, $"M_{spec.MatFolder}_Eyes", eyeTex, null, null, eyeTint, 0.85f, 0.0f, urpLit);
            if (spec.MatFolder == "OrcBrute" && eyeMat.HasProperty("_EmissionColor"))
            {
                eyeMat.EnableKeyword("_EMISSION");
                eyeMat.SetColor("_EmissionColor", new Color(1.4f, 0.25f, 0.08f));
                EditorUtility.SetDirty(eyeMat);
            }
        }

        if (isPrimaryOwnerOfFbx)
        {
            var embeddedMats = AssetDatabase.LoadAllAssetsAtPath(fbxPath).OfType<Material>().ToList();
            foreach (var subMat in embeddedMats)
            {
                if (subMat == null) continue;
                bool isEyeSlot = subMat.name.IndexOf("Eye", StringComparison.OrdinalIgnoreCase) >= 0 && eyeMat != null;
                Material chosen = isEyeSlot ? eyeMat : bodyMat;
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), subMat.name), chosen);
            }
            importer.SaveAndReimport();
        }

        var fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset);
        instance.name = spec.PrefabName;
        instance.transform.localScale = Vector3.one * spec.Scale;

        // Enforce ZERO pink materials across every renderer slot on the prefab hierarchy!
        EnsureZeroPinkEnemyMaterials(instance, bodyMat, eyeMat, urpLit);

        // Physics & Animator setup
        var col = instance.GetComponent<CapsuleCollider>();
        if (col == null) col = instance.AddComponent<CapsuleCollider>();
        col.height = 1.75f;
        col.radius = 0.42f;
        col.center = new Vector3(0f, 0.88f, 0f);

        var rb = instance.GetComponent<Rigidbody>();
        if (rb == null) rb = instance.AddComponent<Rigidbody>();
        rb.mass = spec.MatFolder == "OrcBrute" ? 2.4f : 1.0f;
        rb.isKinematic = true;
        rb.useGravity = false;

        var animator = instance.GetComponentInChildren<Animator>();
        if (animator == null) animator = instance.AddComponent<Animator>();
        animator.runtimeAnimatorController = ctrl;
        animator.applyRootMotion = false;

        var agent = instance.AddComponent<EnemyAgent>();
        agent.displayName = spec.DisplayName;
        agent.maxHealth = spec.MaxHealth;
        agent.moveSpeed = spec.MoveSpeed;
        agent.goldReward = spec.GoldReward;
        agent.riftDamage = spec.RiftDamage;
        agent.knockbackMultiplier = spec.KnockbackMult;
        agent.waterSplashBonusGold = 15;
        agent.waterSurfaceY = 0.0f;

        string prefabPath = $"{EnemyPrefabDir}/{spec.PrefabName}.prefab";
        var saved = PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
        UnityEngine.Object.DestroyImmediate(instance);
        Debug.Log($"[GameplayTestSetup] Built Quaternius enemy prefab: {prefabPath} (HP={spec.MaxHealth}, Speed={spec.MoveSpeed}, Gold={spec.GoldReward}, Scale={spec.Scale})");
        return saved;
    }

    private static Texture2D LoadEnemyTex(string fileName)
    {
        if (string.IsNullOrEmpty(fileName)) return null;
        return AssetDatabase.LoadAssetAtPath<Texture2D>($"{EnemyImportDir}/{fileName}");
    }

    private static Material CreateOrUpdateEnemyUrpMaterial(
        string matDir,
        string matName,
        Texture2D baseTex,
        Texture2D normTex,
        Texture2D emissiveTex,
        Color baseTint,
        float smoothness,
        float metallic,
        Shader urpLit)
    {
        string path = $"{matDir}/{matName}.mat";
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

        if (baseTex != null && mat.HasProperty("_BaseMap"))
        {
            mat.SetTexture("_BaseMap", baseTex);
        }
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseTint);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseTint);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);

        if (normTex != null && mat.HasProperty("_BumpMap"))
        {
            mat.SetTexture("_BumpMap", normTex);
            mat.SetFloat("_BumpScale", 0.9f);
            mat.EnableKeyword("_NORMALMAP");
        }

        if (emissiveTex != null && mat.HasProperty("_EmissionMap"))
        {
            mat.SetTexture("_EmissionMap", emissiveTex);
            mat.SetColor("_EmissionColor", Color.white * 2.0f);
            mat.EnableKeyword("_EMISSION");
        }

        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void EnsureZeroPinkEnemyMaterials(GameObject root, Material bodyMat, Material eyeMat, Shader urpLit)
    {
        var renderers = root.GetComponentsInChildren<Renderer>(true);
        foreach (var r in renderers)
        {
            var mats = r.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                var cur = mats[i];
                bool isEye = (cur != null && cur.name.IndexOf("Eye", StringComparison.OrdinalIgnoreCase) >= 0)
                             || r.gameObject.name.IndexOf("Eye", StringComparison.OrdinalIgnoreCase) >= 0;

                Material target = (isEye && eyeMat != null) ? eyeMat : bodyMat;
                if (cur != target || cur == null || cur.shader != urpLit)
                {
                    mats[i] = target;
                    changed = true;
                }
            }
            if (changed)
            {
                r.sharedMaterials = mats;
            }
        }
    }

    // =========================================================================
    //  2. STYLIZED PROCEDURAL URP TRAP PREFABS (4 OMD3 TRAPS)
    // =========================================================================

    private static Dictionary<string, Material> CreateTrapMaterials(Shader urpLit)
    {
        return new Dictionary<string, Material>
        {
            ["wood"] = MakeUrpMat(TrapMatDir, "M_Trap_Wood", new Color(0.46f, 0.28f, 0.14f), 0.24f, 0.0f, urpLit),
            ["iron"] = MakeUrpMat(TrapMatDir, "M_Trap_DarkIron", new Color(0.24f, 0.27f, 0.32f), 0.56f, 0.78f, urpLit),
            ["steel"] = MakeUrpMat(TrapMatDir, "M_Trap_BrightSteel", new Color(0.76f, 0.80f, 0.86f), 0.74f, 0.88f, urpLit),
            ["brass"] = MakeUrpMat(TrapMatDir, "M_Trap_Brass", new Color(0.92f, 0.70f, 0.20f), 0.70f, 0.85f, urpLit),
            ["cyanGlow"] = MakeUrpMat(TrapMatDir, "M_Trap_SpringCyan", new Color(0.18f, 0.92f, 1.0f), 0.86f, 0.10f, urpLit, new Color(0.16f, 0.90f, 1.0f) * 3.0f),
            ["tarPool"] = MakeUrpMat(TrapMatDir, "M_Trap_TarPool", new Color(0.10f, 0.07f, 0.14f), 0.90f, 0.05f, urpLit, new Color(0.18f, 0.06f, 0.28f) * 0.8f),
            ["tarBubble"] = MakeUrpMat(TrapMatDir, "M_Trap_TarBubble", new Color(0.20f, 0.12f, 0.28f), 0.92f, 0.05f, urpLit, new Color(0.32f, 0.14f, 0.48f) * 1.1f),
        };
    }

    private static GameObject BuildBarricadeTrapPrefab(Dictionary<string, Material> mats)
    {
        var root = new GameObject("PF_Trap_Barricade");

        // Solid collider so enemies detect & funnel around it!
        var col = root.AddComponent<BoxCollider>();
        col.size = new Vector3(2.4f, 1.5f, 0.78f);
        col.center = new Vector3(0f, 0.75f, 0f);

        // Heavy timber posts & cross-planks
        AddPart(root.transform, "Post_L", PrimitiveType.Cube, new Vector3(-1.0f, 0.72f, 0f), new Vector3(0.28f, 1.44f, 0.34f), Vector3.zero, mats["wood"]);
        AddPart(root.transform, "Post_C", PrimitiveType.Cube, new Vector3(0.0f, 0.74f, 0f), new Vector3(0.30f, 1.48f, 0.36f), Vector3.zero, mats["wood"]);
        AddPart(root.transform, "Post_R", PrimitiveType.Cube, new Vector3(1.0f, 0.72f, 0f), new Vector3(0.28f, 1.44f, 0.34f), Vector3.zero, mats["wood"]);

        AddPart(root.transform, "Plank_Low", PrimitiveType.Cube, new Vector3(0f, 0.42f, 0f), new Vector3(2.40f, 0.34f, 0.24f), Vector3.zero, mats["wood"]);
        AddPart(root.transform, "Plank_Mid", PrimitiveType.Cube, new Vector3(0f, 0.86f, 0f), new Vector3(2.40f, 0.34f, 0.24f), Vector3.zero, mats["wood"]);
        AddPart(root.transform, "Plank_Top", PrimitiveType.Cube, new Vector3(0f, 1.26f, 0f), new Vector3(2.42f, 0.26f, 0.28f), Vector3.zero, mats["iron"]);

        // Iron reinforcements & angled front spikes
        AddPart(root.transform, "IronBand_L", PrimitiveType.Cube, new Vector3(-0.65f, 0.72f, 0f), new Vector3(0.14f, 1.35f, 0.38f), Vector3.zero, mats["iron"]);
        AddPart(root.transform, "IronBand_R", PrimitiveType.Cube, new Vector3(0.65f, 0.72f, 0f), new Vector3(0.14f, 1.35f, 0.38f), Vector3.zero, mats["iron"]);

        for (int i = -2; i <= 2; i++)
        {
            AddPart(root.transform, $"Spike_{i + 3}", PrimitiveType.Cube, new Vector3(i * 0.46f, 1.46f, 0.12f), new Vector3(0.09f, 0.38f, 0.09f), new Vector3(26f, 0f, 0f), mats["steel"]);
        }

        var bar = root.AddComponent<BarricadeTrap>();
        bar.trapName = "Barricada";
        bar.goldCost = 100;

        string path = $"{TrapPrefabDir}/PF_Trap_Barricade.prefab";
        var saved = PrefabUtility.SaveAsPrefabAsset(root, path);
        UnityEngine.Object.DestroyImmediate(root);
        return saved;
    }

    private static GameObject BuildFloorSpikesTrapPrefab(Dictionary<string, Material> mats)
    {
        var root = new GameObject("PF_Trap_FloorSpikes");

        // Flush thin floor collider for [X] Sell raycast without snagging movement
        var col = root.AddComponent<BoxCollider>();
        col.size = new Vector3(2.4f, 0.08f, 2.4f);
        col.center = new Vector3(0f, 0.04f, 0f);

        // Dark iron base plate + raised grate border
        AddPart(root.transform, "BasePlate", PrimitiveType.Cube, new Vector3(0f, 0.03f, 0f), new Vector3(2.4f, 0.06f, 2.4f), Vector3.zero, mats["iron"]);
        AddPart(root.transform, "Rim_N", PrimitiveType.Cube, new Vector3(0f, 0.07f, 1.14f), new Vector3(2.4f, 0.08f, 0.14f), Vector3.zero, mats["brass"]);
        AddPart(root.transform, "Rim_S", PrimitiveType.Cube, new Vector3(0f, 0.07f, -1.14f), new Vector3(2.4f, 0.08f, 0.14f), Vector3.zero, mats["brass"]);
        AddPart(root.transform, "Rim_E", PrimitiveType.Cube, new Vector3(1.14f, 0.07f, 0f), new Vector3(0.14f, 0.08f, 2.16f), Vector3.zero, mats["brass"]);
        AddPart(root.transform, "Rim_W", PrimitiveType.Cube, new Vector3(-1.14f, 0.07f, 0f), new Vector3(0.14f, 0.08f, 2.16f), Vector3.zero, mats["brass"]);

        // 16 animated metallic spikes in 4x4 grid!
        var spikesGroup = new GameObject("SpikesGroup");
        spikesGroup.transform.SetParent(root.transform, false);
        spikesGroup.transform.localPosition = new Vector3(0f, -0.32f, 0f);

        for (int gx = 0; gx < 4; gx++)
        {
            for (int gz = 0; gz < 4; gz++)
            {
                float sx = -0.78f + gx * 0.52f;
                float sz = -0.78f + gz * 0.52f;
                AddPart(spikesGroup.transform, $"Spike_{gx}_{gz}", PrimitiveType.Cylinder,
                    new Vector3(sx, 0.28f, sz), new Vector3(0.11f, 0.30f, 0.11f), Vector3.zero, mats["steel"]);
            }
        }

        var spikeTrap = root.AddComponent<SpikeTrap>();
        spikeTrap.trapName = "Pinchos de Suelo";
        spikeTrap.goldCost = 150;
        spikeTrap.spikesGroup = spikesGroup.transform;

        string path = $"{TrapPrefabDir}/PF_Trap_FloorSpikes.prefab";
        var saved = PrefabUtility.SaveAsPrefabAsset(root, path);
        UnityEngine.Object.DestroyImmediate(root);
        return saved;
    }

    private static GameObject BuildSpringFlipTrapPrefab(Dictionary<string, Material> mats)
    {
        var root = new GameObject("PF_Trap_SpringFlip");

        var col = root.AddComponent<BoxCollider>();
        col.size = new Vector3(2.4f, 0.09f, 2.4f);
        col.center = new Vector3(0f, 0.045f, 0f);

        // Heavy steel base + spring coils
        AddPart(root.transform, "BaseFrame", PrimitiveType.Cube, new Vector3(0f, 0.04f, 0f), new Vector3(2.4f, 0.08f, 2.4f), Vector3.zero, mats["iron"]);
        AddPart(root.transform, "Coil_L", PrimitiveType.Cylinder, new Vector3(-0.65f, 0.08f, -0.45f), new Vector3(0.32f, 0.08f, 0.32f), Vector3.zero, mats["brass"]);
        AddPart(root.transform, "Coil_R", PrimitiveType.Cylinder, new Vector3(0.65f, 0.08f, -0.45f), new Vector3(0.32f, 0.08f, 0.32f), Vector3.zero, mats["brass"]);

        // Hinged flip plate pivoted at front edge (+Z) so pitching -68deg flings enemies straight along +Z!
        var pivot = new GameObject("FlipPlatePivot");
        pivot.transform.SetParent(root.transform, false);
        pivot.transform.localPosition = new Vector3(0f, 0.09f, 1.05f);

        AddPart(pivot.transform, "FlipPlate", PrimitiveType.Cube, new Vector3(0f, 0.02f, -1.05f), new Vector3(2.14f, 0.07f, 2.14f), Vector3.zero, mats["steel"]);
        // Glowing cyan directional arrow pointing along +Z (launch direction!)
        AddPart(pivot.transform, "ArrowShaft", PrimitiveType.Cube, new Vector3(0f, 0.065f, -1.18f), new Vector3(0.36f, 0.04f, 1.05f), Vector3.zero, mats["cyanGlow"]);
        AddPart(pivot.transform, "ArrowHead_L", PrimitiveType.Cube, new Vector3(-0.28f, 0.065f, -0.58f), new Vector3(0.64f, 0.04f, 0.24f), new Vector3(0f, -42f, 0f), mats["cyanGlow"]);
        AddPart(pivot.transform, "ArrowHead_R", PrimitiveType.Cube, new Vector3(0.28f, 0.065f, -0.58f), new Vector3(0.64f, 0.04f, 0.24f), new Vector3(0f, 42f, 0f), mats["cyanGlow"]);

        var spring = root.AddComponent<SpringFlipTrap>();
        spring.trapName = "Muelle Lanzador";
        spring.goldCost = 200;
        spring.flipPlatePivot = pivot.transform;

        string path = $"{TrapPrefabDir}/PF_Trap_SpringFlip.prefab";
        var saved = PrefabUtility.SaveAsPrefabAsset(root, path);
        UnityEngine.Object.DestroyImmediate(root);
        return saved;
    }

    private static GameObject BuildTarTrapPrefab(Dictionary<string, Material> mats)
    {
        var root = new GameObject("PF_Trap_Tar");

        var col = root.AddComponent<BoxCollider>();
        col.size = new Vector3(2.6f, 0.07f, 2.6f);
        col.center = new Vector3(0f, 0.035f, 0f);

        // Rim + glossy bubbling tar tile
        AddPart(root.transform, "TarBorder", PrimitiveType.Cube, new Vector3(0f, 0.025f, 0f), new Vector3(2.64f, 0.05f, 2.64f), Vector3.zero, mats["iron"]);
        AddPart(root.transform, "TarSurface", PrimitiveType.Cube, new Vector3(0f, 0.045f, 0f), new Vector3(2.46f, 0.04f, 2.46f), Vector3.zero, mats["tarPool"]);

        var bubbles = new GameObject("BubblesGroup");
        bubbles.transform.SetParent(root.transform, false);
        AddPart(bubbles.transform, "Bubble_1", PrimitiveType.Sphere, new Vector3(-0.62f, 0.07f, 0.45f), new Vector3(0.32f, 0.16f, 0.32f), Vector3.zero, mats["tarBubble"]);
        AddPart(bubbles.transform, "Bubble_2", PrimitiveType.Sphere, new Vector3(0.55f, 0.07f, -0.52f), new Vector3(0.38f, 0.18f, 0.38f), Vector3.zero, mats["tarBubble"]);
        AddPart(bubbles.transform, "Bubble_3", PrimitiveType.Sphere, new Vector3(0.15f, 0.07f, 0.68f), new Vector3(0.24f, 0.14f, 0.24f), Vector3.zero, mats["tarBubble"]);
        AddPart(bubbles.transform, "Bubble_4", PrimitiveType.Sphere, new Vector3(-0.48f, 0.07f, -0.40f), new Vector3(0.28f, 0.15f, 0.28f), Vector3.zero, mats["tarBubble"]);

        var tar = root.AddComponent<TarTrap>();
        tar.trapName = "Trampa de Alquitrán";
        tar.goldCost = 125;
        tar.bubblesGroup = bubbles.transform;

        string path = $"{TrapPrefabDir}/PF_Trap_Tar.prefab";
        var saved = PrefabUtility.SaveAsPrefabAsset(root, path);
        UnityEngine.Object.DestroyImmediate(root);
        return saved;
    }

    // =========================================================================
    //  3. WEAPONS, CAMERA, HERO ROSTER & PRACTICE DUMMIES
    // =========================================================================

    private static HeroSquadSwitcher.HeroRosterEntry MakeHeroEntry(string displayName, float height, string id, int defaultWeaponIndex = 0)
    {
        string path = $"{HeroPrefabDir}/PF_Hero_{id}.prefab";
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null)
        {
            Debug.LogWarning($"[GameplayTestSetup] Hero prefab not found yet at {path}. Run HeroSetupBuilder before Playtest if missing.");
        }
        return new HeroSquadSwitcher.HeroRosterEntry
        {
            displayName = displayName,
            heightMeters = height,
            prefab = prefab,
            defaultWeaponIndex = defaultWeaponIndex
        };
    }

    private static ThirdPersonOrbitCamera SetupMainCamera()
    {
        Camera mainCam = Camera.main;
        if (mainCam == null)
        {
            GameObject existing = GameObject.Find("Main Camera");
            if (existing != null) mainCam = existing.GetComponent<Camera>();
        }

        if (mainCam == null)
        {
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            mainCam = camGo.AddComponent<Camera>();
            camGo.AddComponent<AudioListener>();
        }

        mainCam.enabled = true;
        mainCam.fieldOfView = 62f;
        mainCam.nearClipPlane = 0.15f;
        mainCam.farClipPlane = 1000f;

        var orbit = mainCam.GetComponent<ThirdPersonOrbitCamera>();
        if (orbit == null) orbit = mainCam.gameObject.AddComponent<ThirdPersonOrbitCamera>();
        orbit.distance = 4.35f;
        orbit.shoulderOffset = new Vector3(0.62f, 0.14f, 0f);
        orbit.lockCursorOnStart = true;
        EditorUtility.SetDirty(orbit);

        return orbit;
    }

    private static void ConfigureWeaponNormalMaps()
    {
        if (!AssetDatabase.IsValidFolder(WeaponsTexDir)) return;
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { WeaponsTexDir }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!path.EndsWith("_Normal.png", StringComparison.OrdinalIgnoreCase)) continue;

            var texImporter = AssetImporter.GetAtPath(path) as TextureImporter;
            if (texImporter != null && texImporter.textureType != TextureImporterType.NormalMap)
            {
                texImporter.textureType = TextureImporterType.NormalMap;
                texImporter.SaveAndReimport();
            }
        }
    }

    private static GameObject BuildGiantCigarettePrefab(Shader urpLit)
    {
        string fbxPath = $"{WeaponsModelDir}/Weapon_Signature_GiantCigarette.fbx";
        var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
        if (importer != null)
        {
            // Bake Blender +Z -> Unity +Y so the burning tip points cleanly forward & upward out of WeaponSocket_R!
            importer.bakeAxisConversion = true;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.SaveAndReimport();
        }

        var fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        if (fbxAsset == null)
        {
            Debug.LogError($"[GameplayTestSetup] Missing Giant Cigarette FBX at {fbxPath}!");
            return null;
        }

        Texture2D albedoTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{WeaponsTexDir}/T_GiantCigarette_Albedo.png");
        Texture2D normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{WeaponsTexDir}/T_GiantCigarette_Normal.png");
        Texture2D emissionTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{WeaponsTexDir}/T_GiantCigarette_Emission.png");

        var matFilter = MakeTexturedWeaponUrpMat("M_Weapon_Cig_Filter", albedoTex, normalTex, null, 0.22f, 0.0f, 0f, urpLit);
        var matLeather = MakeTexturedWeaponUrpMat("M_Weapon_Cig_LeatherGrip", albedoTex, normalTex, null, 0.38f, 0.05f, 0f, urpLit);
        var matGold = MakeTexturedWeaponUrpMat("M_Weapon_Cig_GoldBands", albedoTex, normalTex, null, 0.78f, 0.90f, 0f, urpLit);
        var matPaper = MakeTexturedWeaponUrpMat("M_Weapon_Cig_PaperShaft", albedoTex, normalTex, emissionTex, 0.18f, 0.0f, 1.5f, urpLit);
        var matAsh = MakeTexturedWeaponUrpMat("M_Weapon_Cig_AshCollar", albedoTex, normalTex, emissionTex, 0.08f, 0.0f, 1.9f, urpLit);
        var matEmber = MakeTexturedWeaponUrpMat("M_Weapon_Cig_EmberCore", albedoTex, normalTex, emissionTex, 0.52f, 0.05f, 4.2f, urpLit);

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset);
        instance.name = "PF_Weapon_GiantCigarette";
        instance.transform.localPosition = Vector3.zero;
        instance.transform.localRotation = Quaternion.identity;

        var renderers = instance.GetComponentsInChildren<MeshRenderer>(true);
        foreach (var r in renderers)
        {
            string n = r.gameObject.name;
            Material chosen = matPaper;
            if (n.Contains("Filter")) chosen = matFilter;
            else if (n.Contains("Leather")) chosen = matLeather;
            else if (n.Contains("Gold")) chosen = matGold;
            else if (n.Contains("Ash")) chosen = matAsh;
            else if (n.Contains("Ember")) chosen = matEmber;

            r.sharedMaterial = chosen;
        }

        var cig = instance.AddComponent<GiantCigaretteWeapon>();
        cig.gripPositionOffset = new Vector3(0f, 0.04f, 0f);
        cig.gripEulerOffset = Vector3.zero;
        cig.tipSocket = FindChildByName(instance.transform, "TipSocket");

        string prefabPath = $"{WeaponsPrefabDir}/PF_Weapon_GiantCigarette.prefab";
        var saved = PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
        UnityEngine.Object.DestroyImmediate(instance);
        Debug.Log($"[GameplayTestSetup] Built Signature Giant Cigarette prefab: {prefabPath} (TipSocket={cig.tipSocket != null})");
        return saved;
    }

    private static Material MakeTexturedWeaponUrpMat(
        string matName,
        Texture2D albedoTex,
        Texture2D normalTex,
        Texture2D emissionTex,
        float smoothness,
        float metallic,
        float emissionIntensity,
        Shader urpLit)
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

        if (albedoTex != null && mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", albedoTex);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);

        if (normalTex != null && mat.HasProperty("_BumpMap"))
        {
            mat.SetTexture("_BumpMap", normalTex);
            mat.SetFloat("_BumpScale", 0.9f);
            mat.EnableKeyword("_NORMALMAP");
        }

        if (emissionTex != null && emissionIntensity > 0f && mat.HasProperty("_EmissionMap"))
        {
            mat.SetTexture("_EmissionMap", emissionTex);
            mat.SetColor("_EmissionColor", new Color(1.0f, 0.56f, 0.20f) * emissionIntensity);
            mat.EnableKeyword("_EMISSION");
        }
        else if (mat.HasProperty("_EmissionColor"))
        {
            mat.DisableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", Color.black);
        }

        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static GameObject BuildWeaponPrefab(
        string fbxPath,
        string prefabPath,
        string prefabName,
        bool isMelee,
        Dictionary<string, Material> mats)
    {
        var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
        if (importer != null)
        {
            // Bake Blender +Z -> Unity +Y so ALL weapons align their blade/orb cleanly along WeaponSocket_R +Y (Forward & Up!)
            importer.bakeAxisConversion = true;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.SaveAndReimport();
        }

        var fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        if (fbxAsset == null)
        {
            Debug.LogError($"[GameplayTestSetup] Missing weapon FBX at {fbxPath}!");
            return null;
        }

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset);
        instance.name = prefabName;
        instance.transform.localPosition = Vector3.zero;
        instance.transform.localRotation = Quaternion.identity;

        var renderers = instance.GetComponentsInChildren<MeshRenderer>(true);
        foreach (var r in renderers)
        {
            string n = r.gameObject.name;
            Material chosen = mats["steel"];
            if (n.Contains("Rune") || n.Contains("Crystal") || n.Contains("Gem") || n.Contains("Orb"))
                chosen = n.Contains("Shard") ? mats["goldGlow"] : mats["cyanGlow"];
            else if (n.Contains("Gold") || n.Contains("Guard") || n.Contains("Pommel") || n.Contains("Crown") || n.Contains("Ring"))
                chosen = mats["gold"];
            else if (n.Contains("Grip"))
                chosen = mats["leather"];
            else if (n.Contains("Shaft"))
                chosen = mats["wood"];
            else if (n.Contains("Ricasso"))
                chosen = mats["steelDark"];

            r.sharedMaterial = chosen;
        }

        if (isMelee)
        {
            var melee = instance.AddComponent<MeleeWeapon>();
            melee.gripPositionOffset = Vector3.zero;
            melee.gripEulerOffset = Vector3.zero;
            melee.tipSocket = FindChildByName(instance.transform, "TipSocket");
        }
        else
        {
            var magic = instance.AddComponent<MagicWeapon>();
            magic.gripPositionOffset = Vector3.zero;
            magic.gripEulerOffset = Vector3.zero;
            magic.muzzleSocket = FindChildByName(instance.transform, "MuzzleSocket");
        }

        var saved = PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
        UnityEngine.Object.DestroyImmediate(instance);
        return saved;
    }

    private static void CreatePracticeDummy(
        Transform parent,
        string name,
        string displayName,
        Vector3 position,
        float yaw,
        Dictionary<string, Material> mats)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        var col = go.AddComponent<CapsuleCollider>();
        col.height = 1.75f;
        col.radius = 0.42f;
        col.center = new Vector3(0f, 0.88f, 0f);

        var rb = go.AddComponent<Rigidbody>();
        rb.mass = 1.0f;
        rb.isKinematic = true;
        rb.useGravity = false;

        var visual = new GameObject("Visual");
        visual.transform.SetParent(go.transform, false);

        // Stylized straw-and-wood training dummy with orc target paint!
        AddPart(visual.transform, "Post", PrimitiveType.Cylinder, new Vector3(0f, 0.55f, 0f), new Vector3(0.18f, 0.55f, 0.18f), Vector3.zero, mats["armor"]);
        AddPart(visual.transform, "Torso", PrimitiveType.Cube, new Vector3(0f, 1.05f, 0f), new Vector3(0.68f, 0.72f, 0.42f), Vector3.zero, mats["orcSkin"]);
        AddPart(visual.transform, "CrossArm", PrimitiveType.Cube, new Vector3(0f, 1.18f, 0f), new Vector3(1.30f, 0.16f, 0.16f), Vector3.zero, mats["armor"]);
        AddPart(visual.transform, "Head", PrimitiveType.Sphere, new Vector3(0f, 1.58f, 0f), new Vector3(0.42f, 0.42f, 0.42f), Vector3.zero, mats["orcSkin"]);
        AddPart(visual.transform, "Bandanna", PrimitiveType.Cube, new Vector3(0f, 1.70f, 0f), new Vector3(0.45f, 0.10f, 0.45f), Vector3.zero, mats["bandanna"]);
        AddPart(visual.transform, "Eye_L", PrimitiveType.Sphere, new Vector3(-0.10f, 1.60f, 0.18f), new Vector3(0.08f, 0.08f, 0.06f), Vector3.zero, mats["eyeGlow"]);
        AddPart(visual.transform, "Eye_R", PrimitiveType.Sphere, new Vector3(0.10f, 1.60f, 0.18f), new Vector3(0.08f, 0.08f, 0.06f), Vector3.zero, mats["eyeGlow"]);

        var dummy = go.AddComponent<PracticeEnemyDummy>();
        dummy.enemyName = displayName;
        dummy.maxHealth = 100f;
        dummy.waterSurfaceY = 0.0f;
        dummy.respawnDelay = 3.0f;
        dummy.enablePatrol = false;
        dummy.visualRoot = visual.transform;
    }

    private static void AddPart(Transform parent, string name, PrimitiveType type, Vector3 localPos, Vector3 scale, Vector3 euler, Material mat)
    {
        var part = GameObject.CreatePrimitive(type);
        part.name = name;
        var col = part.GetComponent<Collider>();
        if (col != null) UnityEngine.Object.DestroyImmediate(col);
        part.transform.SetParent(parent, false);
        part.transform.localPosition = localPos;
        part.transform.localRotation = Quaternion.Euler(euler);
        part.transform.localScale = scale;
        part.GetComponent<Renderer>().sharedMaterial = mat;
    }

    private static Dictionary<string, Material> CreateWeaponMaterials(Shader urpLit)
    {
        return new Dictionary<string, Material>
        {
            ["steel"] = MakeUrpMat(WeaponsMatDir, "M_Weapon_Steel", new Color(0.78f, 0.84f, 0.92f), 0.72f, 0.85f, urpLit),
            ["steelDark"] = MakeUrpMat(WeaponsMatDir, "M_Weapon_SteelDark", new Color(0.32f, 0.38f, 0.46f), 0.58f, 0.75f, urpLit),
            ["gold"] = MakeUrpMat(WeaponsMatDir, "M_Weapon_Gold", new Color(0.95f, 0.74f, 0.20f), 0.76f, 0.88f, urpLit),
            ["leather"] = MakeUrpMat(WeaponsMatDir, "M_Weapon_Leather", new Color(0.28f, 0.15f, 0.09f), 0.22f, 0.0f, urpLit),
            ["wood"] = MakeUrpMat(WeaponsMatDir, "M_Weapon_Wood", new Color(0.38f, 0.22f, 0.12f), 0.28f, 0.0f, urpLit),
            ["cyanGlow"] = MakeUrpMat(WeaponsMatDir, "M_Weapon_ArcaneCyan", new Color(0.18f, 0.92f, 1.0f), 0.88f, 0.10f, urpLit, new Color(0.18f, 0.92f, 1.0f) * 3.2f),
            ["goldGlow"] = MakeUrpMat(WeaponsMatDir, "M_Weapon_ArcaneGold", new Color(1.0f, 0.84f, 0.28f), 0.85f, 0.20f, urpLit, new Color(1.0f, 0.80f, 0.24f) * 2.8f),
        };
    }

    private static Dictionary<string, Material> CreatePracticeDummyMaterials(Shader urpLit)
    {
        return new Dictionary<string, Material>
        {
            ["orcSkin"] = MakeUrpMat(EnemyMatDir, "M_PracticeDummy_Body", new Color(0.76f, 0.62f, 0.38f), 0.18f, 0.0f, urpLit),
            ["armor"] = MakeUrpMat(EnemyMatDir, "M_PracticeDummy_Wood", new Color(0.38f, 0.25f, 0.15f), 0.22f, 0.10f, urpLit),
            ["bandanna"] = MakeUrpMat(EnemyMatDir, "M_PracticeDummy_Band", new Color(0.86f, 0.18f, 0.18f), 0.22f, 0.0f, urpLit),
            ["eyeGlow"] = MakeUrpMat(EnemyMatDir, "M_PracticeDummy_Eye", new Color(1.0f, 0.86f, 0.14f), 0.85f, 0.0f, urpLit, new Color(1.0f, 0.82f, 0.10f) * 2.2f),
        };
    }

    private static Material MakeUrpMat(string dir, string name, Color baseColor, float smoothness, float metallic, Shader shader, Color? emission = null)
    {
        string path = $"{dir}/{name}.mat";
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

        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);

        if (emission.HasValue && mat.HasProperty("_EmissionColor"))
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emission.Value);
        }

        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Transform FindChildByName(Transform root, string name)
    {
        if (root == null) return null;
        foreach (Transform child in root)
        {
            if (child.name == name) return child;
            Transform found = FindChildByName(child, name);
            if (found != null) return found;
        }
        return null;
    }

    private static void EnsureDirs()
    {
        foreach (var d in new[]
        {
            "Assets/Scripts",
            "Assets/Scripts/Gameplay",
            "Assets/Scripts/Gameplay/Traps",
            "Assets/Imports",
            "Assets/Imports/Enemies",
            EnemyImportDir,
            "Assets/Models",
            WeaponsModelDir,
            "Assets/Textures",
            WeaponsTexDir,
            "Assets/Materials",
            WeaponsMatDir,
            EnemyMatDir,
            TrapMatDir,
            "Assets/Prefabs",
            WeaponsPrefabDir,
            EnemyPrefabDir,
            TrapPrefabDir,
            AnimDir
        })
        {
            if (!AssetDatabase.IsValidFolder(d))
            {
                string parent = Path.GetDirectoryName(d).Replace("\\", "/");
                string leaf = Path.GetFileName(d);
                AssetDatabase.CreateFolder(parent, leaf);
            }
        }
    }
}
