using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Orcos4.Editor
{
    /// <summary>
    /// Upgrades all 5 Hero Animator Controllers to a proper AAA 2-Layer architecture:
    /// - Layer 0 (Base Layer): Full-body Locomotion BlendTree (Idle/Walk/Jog/Sprint), Jump_Start/Loop/Land, Dodge_Roll.
    /// - Layer 1 (UpperBody_Combat, AvatarMask = Arms + Torso + Head, Legs UNMASKED):
    ///   Attack_Melee, Attack_Thrust, Attack_Ranged, Channel_Flamethrower.
    /// Eliminates leg-freezing / "flying through the air" while attacking on the move!
    /// </summary>
    public static class HeroUpperBodyAnimatorUpgrader
    {
        private const string MaskPath = "Assets/Animations/Mask_HeroUpperBody.mask";
        private static readonly string[] ControllerPaths =
        {
            "Assets/Animations/AC_JavierCallejo.controller",
            "Assets/Animations/AC_DavidFlores.controller",
            "Assets/Animations/AC_NachoDelPaso.controller",
            "Assets/Animations/AC_MihailYavorov.controller",
            "Assets/Animations/AC_Vadillo.controller"
        };

        [MenuItem("Orcos 4/Upgrade Hero Animators to UpperBody Layer")]
        public static void UpgradeAllHeroAnimators()
        {
            AvatarMask upperMask = EnsureUpperBodyMask();
            int upgraded = 0;

            for (int i = 0; i < ControllerPaths.Length; i++)
            {
                var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPaths[i]);
                if (ctrl == null)
                {
                    Debug.LogWarning($"[HeroUpperBodyAnimatorUpgrader] Missing controller: {ControllerPaths[i]}");
                    continue;
                }

                UpgradeController(ctrl, upperMask);
                EditorUtility.SetDirty(ctrl);
                upgraded++;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[HeroUpperBodyAnimatorUpgrader] Upgraded {upgraded}/5 hero AnimatorControllers to 2-layer UpperBody combat!");
        }

        private static AvatarMask EnsureUpperBodyMask()
        {
            AvatarMask mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(MaskPath);
            if (mask == null)
            {
                mask = new AvatarMask();
                AssetDatabase.CreateAsset(mask, MaskPath);
            }

            // Legs, Feet IK & Root stay OFF so Layer 0 Locomotion/Jump/Land ALWAYS drives the legs cleanly!
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Root, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftLeg, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightLeg, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFootIK, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFootIK, false);

            // Upper torso, head, arms & hands are ON so swings/thrusts/casts/flamethrower animate freely while running!
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Body, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Head, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFingers, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftHandIK, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightHandIK, true);

            EditorUtility.SetDirty(mask);
            return mask;
        }

        private static void UpgradeController(AnimatorController ctrl, AvatarMask upperMask)
        {
            var baseSm = ctrl.layers[0].stateMachine;

            // Extract existing combat clips from Layer 0 (or existing Layer 1 if re-running idempotently)
            Motion meleeMotion = FindStateMotion(ctrl, "Attack_Melee");
            Motion thrustMotion = FindStateMotion(ctrl, "Attack_Thrust");
            Motion rangedMotion = FindStateMotion(ctrl, "Attack_Ranged");
            Motion channelMotion = FindStateMotion(ctrl, "Channel_Flamethrower");

            // Remove old combat states & AnyState combat transitions from Base Layer (Layer 0)
            RemoveAnyStateTransitionsTo(baseSm, "Attack_Melee");
            RemoveAnyStateTransitionsTo(baseSm, "Attack_Thrust");
            RemoveAnyStateTransitionsTo(baseSm, "Attack_Ranged");
            RemoveAnyStateTransitionsTo(baseSm, "Channel_Flamethrower");
            RemoveStateByName(baseSm, "Attack_Melee");
            RemoveStateByName(baseSm, "Attack_Thrust");
            RemoveStateByName(baseSm, "Attack_Ranged");
            RemoveStateByName(baseSm, "Channel_Flamethrower");

            // Remove existing Layer 1 if present so upgrade is cleanly idempotent
            while (ctrl.layers.Length > 1)
            {
                ctrl.RemoveLayer(ctrl.layers.Length - 1);
            }

            // Create clean Layer 1: UpperBody_Combat (Weight = 1.0, Override, UpperBody AvatarMask)
            var combatSm = new AnimatorStateMachine
            {
                name = "UpperBody_Combat",
                hideFlags = HideFlags.HideInHierarchy
            };
            AssetDatabase.AddObjectToAsset(combatSm, ctrl);

            var upperLayer = new AnimatorControllerLayer
            {
                name = "UpperBody_Combat",
                stateMachine = combatSm,
                avatarMask = upperMask,
                blendingMode = AnimatorLayerBlendingMode.Override,
                defaultWeight = 1.0f,
                iKPass = false,
                syncedLayerIndex = -1
            };
            ctrl.AddLayer(upperLayer);

            var sEmpty = combatSm.AddState("Combat_Empty", new Vector3(240f, 40f, 0f));
            sEmpty.writeDefaultValues = true;
            combatSm.defaultState = sEmpty;

            var sMelee = combatSm.AddState("Attack_Melee", new Vector3(120f, 200f, 0f));
            sMelee.motion = meleeMotion;
            sMelee.speed = 1.32f;

            var sThrust = combatSm.AddState("Attack_Thrust", new Vector3(320f, 250f, 0f));
            sThrust.motion = thrustMotion ?? meleeMotion;
            sThrust.speed = 1.50f;

            var sRanged = combatSm.AddState("Attack_Ranged", new Vector3(520f, 200f, 0f));
            sRanged.motion = rangedMotion ?? meleeMotion;
            sRanged.speed = 1.18f;

            var sChannel = combatSm.AddState("Channel_Flamethrower", new Vector3(560f, 40f, 0f));
            sChannel.motion = channelMotion ?? rangedMotion ?? meleeMotion;
            sChannel.speed = 1.0f;

            // Melee Attack
            var anyToMelee = combatSm.AddAnyStateTransition(sMelee);
            anyToMelee.AddCondition(AnimatorConditionMode.If, 0f, "TriggerMelee");
            anyToMelee.canTransitionToSelf = false;
            anyToMelee.hasExitTime = false;
            anyToMelee.duration = 0.05f;

            var meleeToEmpty = sMelee.AddTransition(sEmpty);
            meleeToEmpty.hasExitTime = true;
            meleeToEmpty.exitTime = 0.85f;
            meleeToEmpty.duration = 0.10f;

            // Thrust Attack
            var anyToThrust = combatSm.AddAnyStateTransition(sThrust);
            anyToThrust.AddCondition(AnimatorConditionMode.If, 0f, "TriggerThrust");
            anyToThrust.canTransitionToSelf = false;
            anyToThrust.hasExitTime = false;
            anyToThrust.duration = 0.04f;

            var thrustToEmpty = sThrust.AddTransition(sEmpty);
            thrustToEmpty.hasExitTime = true;
            thrustToEmpty.exitTime = 0.85f;
            thrustToEmpty.duration = 0.09f;

            // Ranged Cast
            var anyToRanged = combatSm.AddAnyStateTransition(sRanged);
            anyToRanged.AddCondition(AnimatorConditionMode.If, 0f, "TriggerRanged");
            anyToRanged.canTransitionToSelf = false;
            anyToRanged.hasExitTime = false;
            anyToRanged.duration = 0.05f;

            var rangedToEmpty = sRanged.AddTransition(sEmpty);
            rangedToEmpty.hasExitTime = true;
            rangedToEmpty.exitTime = 0.85f;
            rangedToEmpty.duration = 0.10f;

            // Hold-to-Channel Flamethrower pose
            var emptyToChannel = sEmpty.AddTransition(sChannel);
            emptyToChannel.AddCondition(AnimatorConditionMode.If, 0f, "IsChanneling");
            emptyToChannel.hasExitTime = false;
            emptyToChannel.duration = 0.08f;

            var channelToEmpty = sChannel.AddTransition(sEmpty);
            channelToEmpty.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsChanneling");
            channelToEmpty.hasExitTime = false;
            channelToEmpty.duration = 0.10f;
        }

        private static Motion FindStateMotion(AnimatorController ctrl, string stateName)
        {
            for (int l = 0; l < ctrl.layers.Length; l++)
            {
                var sm = ctrl.layers[l].stateMachine;
                if (sm == null) continue;
                foreach (var cs in sm.states)
                {
                    if (cs.state != null && cs.state.name == stateName && cs.state.motion != null)
                    {
                        return cs.state.motion;
                    }
                }
            }
            return null;
        }

        private static void RemoveAnyStateTransitionsTo(AnimatorStateMachine sm, string destName)
        {
            var transitions = sm.anyStateTransitions;
            for (int i = transitions.Length - 1; i >= 0; i--)
            {
                if (transitions[i].destinationState != null && transitions[i].destinationState.name == destName)
                {
                    sm.RemoveAnyStateTransition(transitions[i]);
                }
            }
        }

        private static void RemoveStateByName(AnimatorStateMachine sm, string stateName)
        {
            var states = sm.states;
            for (int i = states.Length - 1; i >= 0; i--)
            {
                if (states[i].state != null && states[i].state.name == stateName)
                {
                    sm.RemoveState(states[i].state);
                }
            }
        }
    }
}
