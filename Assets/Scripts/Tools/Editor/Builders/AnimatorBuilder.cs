using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace SubGame.EditorTools
{
    /// <summary>
    /// Builds AC_Diver: a full-body base layer (2D stride-matched locomotion blend tree, jump/fall/land, swim blend,
    /// seated, death/downed) and an upper-body override layer for interact / pick-up / flinch one-shots.
    /// </summary>
    public static class AnimatorBuilder
    {
        public const string ControllerPath = "Assets/Art/Characters/Diver/AC_Diver.controller";
        public const string MaskPath = "Assets/Art/Characters/Diver/AM_Diver_UpperBody.mask";

        public static AnimatorController Build()
        {
            Dictionary<string, AnimationClip> clips = AssetDatabase.LoadAllAssetsAtPath(DiverImportSetup.ModelPath)
                .OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__"))
                .GroupBy(c => c.name)
                .ToDictionary(g => g.Key, g => g.First());
            string[] needed = { "Idle", "Walk_F", "Walk_B", "Walk_L", "Walk_R", "Run_F", "Jump_Start", "Fall", "Land", "Interact", "PickUp", "Flinch", "Death", "Downed", "Swim_Idle", "Swim_Forward", "Sit_Pilot" };
            foreach (string n in needed)
            {
                if (!clips.ContainsKey(n)) Debug.LogError("[AGENT] diver clip missing: " + n);
            }

            AvatarMask mask = BuildMask();
            if (AssetDatabase.LoadAssetAtPath<Object>(ControllerPath) != null) AssetDatabase.DeleteAsset(ControllerPath);
            AnimatorController ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);

            ctrl.AddParameter("MoveX", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("MoveY", AnimatorControllerParameterType.Float);
            ctrl.AddParameter(new AnimatorControllerParameter { name = "MotionSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
            ctrl.AddParameter("SwimSpeed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter(new AnimatorControllerParameter { name = "Grounded", type = AnimatorControllerParameterType.Bool, defaultBool = true });
            ctrl.AddParameter("Swimming", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Seated", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Dead", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Jump", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Interact", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("PickUp", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Flinch", AnimatorControllerParameterType.Trigger);

            // ---------------------------------------------------------------- base layer
            AnimatorStateMachine sm = ctrl.layers[0].stateMachine;
            sm.entryPosition = new Vector3(0, 0, 0);
            sm.anyStatePosition = new Vector3(0, 220, 0);

            AnimatorState locomotion = ctrl.CreateBlendTreeInController("Locomotion", out BlendTree loco, 0);
            loco.blendType = BlendTreeType.FreeformDirectional2D;
            loco.blendParameter = "MoveX";
            loco.blendParameterY = "MoveY";
            loco.useAutomaticThresholds = false;
            loco.AddChild(clips.GetValueOrDefault("Idle"), new Vector2(0f, 0f));
            loco.AddChild(clips.GetValueOrDefault("Walk_F"), new Vector2(0f, 1f));
            loco.AddChild(clips.GetValueOrDefault("Run_F"), new Vector2(0f, 2f));
            loco.AddChild(clips.GetValueOrDefault("Walk_B"), new Vector2(0f, -1f));
            loco.AddChild(clips.GetValueOrDefault("Walk_L"), new Vector2(-1f, 0f));
            loco.AddChild(clips.GetValueOrDefault("Walk_R"), new Vector2(1f, 0f));
            locomotion.speedParameter = "MotionSpeed";
            locomotion.speedParameterActive = true;
            sm.defaultState = locomotion;
            Place(sm, locomotion, 300, 0);

            AnimatorState jump = State(sm, "JumpStart", clips.GetValueOrDefault("Jump_Start"), 600, -120);
            AnimatorState fall = State(sm, "Fall", clips.GetValueOrDefault("Fall"), 900, -60);
            AnimatorState land = State(sm, "Land", clips.GetValueOrDefault("Land"), 600, 60);

            AnimatorState swim = ctrl.CreateBlendTreeInController("Swim", out BlendTree swimTree, 0);
            swimTree.blendType = BlendTreeType.Simple1D;
            swimTree.blendParameter = "SwimSpeed";
            swimTree.useAutomaticThresholds = false;
            swimTree.AddChild(clips.GetValueOrDefault("Swim_Idle"), 0f);
            swimTree.AddChild(clips.GetValueOrDefault("Swim_Forward"), 1f);
            Place(sm, swim, 300, 220);

            AnimatorState seated = State(sm, "Seated", clips.GetValueOrDefault("Sit_Pilot"), 300, 360);
            AnimatorState death = State(sm, "Death", clips.GetValueOrDefault("Death"), 600, 360);
            AnimatorState downed = State(sm, "Downed", clips.GetValueOrDefault("Downed"), 900, 360);

            // locomotion <-> air
            AnimatorStateTransition t = locomotion.AddTransition(jump);
            Setup(t, 0.08f);
            t.AddCondition(AnimatorConditionMode.If, 0, "Jump");
            t = jump.AddTransition(fall);
            Setup(t, 0.12f, 0.85f);
            t = locomotion.AddTransition(fall);
            Setup(t, 0.2f);
            t.AddCondition(AnimatorConditionMode.IfNot, 0, "Grounded");
            t = fall.AddTransition(land);
            Setup(t, 0.06f);
            t.AddCondition(AnimatorConditionMode.If, 0, "Grounded");
            t = land.AddTransition(locomotion);
            Setup(t, 0.18f, 0.55f);

            // swimming
            t = sm.AddAnyStateTransition(swim);
            Setup(t, 0.4f);
            t.canTransitionToSelf = false;
            t.AddCondition(AnimatorConditionMode.If, 0, "Swimming");
            t.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead");
            t.AddCondition(AnimatorConditionMode.IfNot, 0, "Seated");
            t = swim.AddTransition(locomotion);
            Setup(t, 0.35f);
            t.AddCondition(AnimatorConditionMode.IfNot, 0, "Swimming");
            t.AddCondition(AnimatorConditionMode.If, 0, "Grounded");
            t = swim.AddTransition(fall);
            Setup(t, 0.3f);
            t.AddCondition(AnimatorConditionMode.IfNot, 0, "Swimming");
            t.AddCondition(AnimatorConditionMode.IfNot, 0, "Grounded");

            // seated
            t = sm.AddAnyStateTransition(seated);
            Setup(t, 0.35f);
            t.canTransitionToSelf = false;
            t.AddCondition(AnimatorConditionMode.If, 0, "Seated");
            t.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead");
            t = seated.AddTransition(locomotion);
            Setup(t, 0.3f);
            t.AddCondition(AnimatorConditionMode.IfNot, 0, "Seated");

            // death
            t = sm.AddAnyStateTransition(death);
            Setup(t, 0.15f);
            t.canTransitionToSelf = false;
            t.AddCondition(AnimatorConditionMode.If, 0, "Dead");
            t = death.AddTransition(downed);
            Setup(t, 0.25f, 0.95f);
            t = downed.AddTransition(locomotion);
            Setup(t, 0.5f);
            t.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead");
            t = death.AddTransition(locomotion);
            Setup(t, 0.5f);
            t.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead");

            // ---------------------------------------------------------------- upper body actions
            var actions = new AnimatorControllerLayer
            {
                name = "Actions",
                defaultWeight = 1f,
                blendingMode = AnimatorLayerBlendingMode.Override,
                avatarMask = mask,
                stateMachine = new AnimatorStateMachine { name = "Actions", hideFlags = HideFlags.HideInHierarchy },
            };
            AssetDatabase.AddObjectToAsset(actions.stateMachine, ctrl);
            ctrl.AddLayer(actions);
            AnimatorStateMachine asm = ctrl.layers[1].stateMachine;
            AnimatorState empty = asm.AddState("Empty", new Vector3(300, 0, 0));
            empty.writeDefaultValues = true;
            asm.defaultState = empty;
            AddAction(asm, empty, "Interact", clips.GetValueOrDefault("Interact"), 1f, new Vector3(600, -100, 0));
            AddAction(asm, empty, "PickUp", clips.GetValueOrDefault("PickUp"), 1.15f, new Vector3(600, 0, 0));
            AddAction(asm, empty, "Flinch", clips.GetValueOrDefault("Flinch"), 1f, new Vector3(600, 100, 0));

            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            BuildUtil.Log($"animator: {ctrl.layers.Length} layers, {ctrl.parameters.Length} params, base states {sm.states.Length}");
            return ctrl;
        }

        private static void AddAction(AnimatorStateMachine sm, AnimatorState empty, string name, AnimationClip clip, float speed, Vector3 pos)
        {
            AnimatorState s = sm.AddState(name, pos);
            s.motion = clip;
            s.speed = speed;
            AnimatorStateTransition enter = sm.AddAnyStateTransition(s);
            Setup(enter, 0.1f);
            enter.canTransitionToSelf = false;
            enter.AddCondition(AnimatorConditionMode.If, 0, name);
            AnimatorStateTransition exit = s.AddTransition(empty);
            Setup(exit, 0.25f, 0.85f);
        }

        private static AnimatorState State(AnimatorStateMachine sm, string name, Motion motion, float x, float y)
        {
            AnimatorState s = sm.AddState(name, new Vector3(x, y, 0));
            s.motion = motion;
            return s;
        }

        private static void Place(AnimatorStateMachine sm, AnimatorState state, float x, float y)
        {
            ChildAnimatorState[] states = sm.states;
            for (int i = 0; i < states.Length; i++)
            {
                if (states[i].state == state) states[i].position = new Vector3(x, y, 0);
            }

            sm.states = states;
        }

        private static void Setup(AnimatorStateTransition t, float duration, float exitTime = -1f)
        {
            t.duration = duration;
            t.hasFixedDuration = true;
            t.interruptionSource = TransitionInterruptionSource.None;
            if (exitTime >= 0f)
            {
                t.hasExitTime = true;
                t.exitTime = exitTime;
            }
            else
            {
                t.hasExitTime = false;
            }
        }

        private static AvatarMask BuildMask()
        {
            var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(MaskPath);
            if (mask == null)
            {
                mask = new AvatarMask();
                AssetDatabase.CreateAsset(mask, MaskPath);
            }

            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
            {
                var part = (AvatarMaskBodyPart)i;
                bool on = part == AvatarMaskBodyPart.Body || part == AvatarMaskBodyPart.Head
                          || part == AvatarMaskBodyPart.LeftArm || part == AvatarMaskBodyPart.RightArm
                          || part == AvatarMaskBodyPart.LeftFingers || part == AvatarMaskBodyPart.RightFingers
                          || part == AvatarMaskBodyPart.LeftHandIK || part == AvatarMaskBodyPart.RightHandIK;
                mask.SetHumanoidBodyPartActive(part, on);
            }

            EditorUtility.SetDirty(mask);
            return mask;
        }
    }
}
