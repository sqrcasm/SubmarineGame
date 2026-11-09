using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace SubGame.EditorTools
{
    /// <summary>
    /// Builds AC_DiverHD for the HD diver (playtest pass B2):
    ///   Base (IK pass): stride-matched 2D locomotion (blend positions are the clips' measured ground speeds in m/s, so
    ///         the boots stay planted across the whole ring), turn-in-place steps, jump/fall/land, swim, sit
    ///         enter/idle/exit, death/downed/revive.
    ///   Actions (upper-body mask, IK pass, weight driven by DiverAnimator): interact, heavy interact, pick-up, flinch
    ///         and the carry pose.
    ///   GripL / GripR (one hand's fingers each, weight driven by DiverIK): the hand closes round a control it holds.
    /// FootL/FootR are float parameters driven by the clips' stance curves (runtime foot locking and footsteps).
    /// Transitions use fixed durations and can be interrupted by the next state, so jump/flinch/land cut in cleanly.
    /// </summary>
    public static class AnimatorBuilder
    {
        public const string ControllerPath = DiverImportSetup.Folder + "/AC_DiverHD.controller";
        public const string MaskPath = DiverImportSetup.Folder + "/AM_DiverHD_UpperBody.mask";
        public const string GripMaskLPath = DiverImportSetup.Folder + "/AM_DiverHD_FingersL.mask";
        public const string GripMaskRPath = DiverImportSetup.Folder + "/AM_DiverHD_FingersR.mask";
        public const string BreathClipPath = DiverImportSetup.Folder + "/AN_DiverHD_Breath.anim";

        public static AnimatorController Build()
        {
            Dictionary<string, AnimationClip> clips = AssetDatabase.LoadAllAssetsAtPath(DiverImportSetup.ModelPath)
                .OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__"))
                .GroupBy(c => c.name)
                .ToDictionary(g => g.Key, g => g.First());
            Dictionary<string, DiverImportSetup.ClipMeta> meta = DiverImportSetup.LoadMeta().ToDictionary(m => m.name);
            string[] needed = { "Idle", "Walk_F", "Walk_B", "Walk_L", "Walk_R", "Walk_FL", "Walk_FR", "Walk_BL", "Walk_BR", "Trot_F", "Turn_L90", "Turn_R90", "Jump_Start", "Fall", "Land",
                                "Interact", "Interact_Heavy", "PickUp", "Carry", "Flinch", "Death", "Downed", "Revive", "Sit_Enter", "Sit_Idle",
                                "Sit_Exit", "Swim_Idle", "Swim_F", "Climb", "Grip", "Idle_Look", "Idle_Gauge" };
            foreach (string n in needed)
            {
                if (!clips.ContainsKey(n)) Debug.LogError("[AGENT] diver clip missing: " + n);
            }

            Vector2 Speed(string n) => meta.TryGetValue(n, out DiverImportSetup.ClipMeta m) ? m.Speed : Vector2.zero;

            AvatarMask mask = BuildMask();
            if (AssetDatabase.LoadAssetAtPath<Object>(ControllerPath) != null) AssetDatabase.DeleteAsset(ControllerPath);
            AnimatorController ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);

            ctrl.AddParameter("MoveX", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("MoveZ", AnimatorControllerParameterType.Float);
            ctrl.AddParameter(new AnimatorControllerParameter { name = "MotionSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
            ctrl.AddParameter("SwimSpeed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("FootL", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("MotionSpeedGate", AnimatorControllerParameterType.Float);   // |velocity| (m/s): cancels a turn step
            ctrl.AddParameter("FootR", AnimatorControllerParameterType.Float);
            ctrl.AddParameter(new AnimatorControllerParameter { name = "Grounded", type = AnimatorControllerParameterType.Bool, defaultBool = true });
            ctrl.AddParameter("Swimming", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Seated", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Dead", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Carrying", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("BreathPhase", AnimatorControllerParameterType.Float);
            foreach (string trig in new[] { "Jump", "Die", "Climb", "TurnLeft", "TurnRight", "Interact", "InteractHeavy", "PickUp", "Flinch", "IdleLook", "IdleGauge" })
                ctrl.AddParameter(trig, AnimatorControllerParameterType.Trigger);

            // ---------------------------------------------------------------- base layer
            AnimatorControllerLayer[] layers = ctrl.layers;
            layers[0].iKPass = true;
            ctrl.layers = layers;
            AnimatorStateMachine sm = ctrl.layers[0].stateMachine;
            sm.entryPosition = new Vector3(0, 0, 0);
            sm.anyStatePosition = new Vector3(0, 260, 0);

            AnimatorState locomotion = ctrl.CreateBlendTreeInController("Locomotion", out BlendTree loco, 0);
            loco.blendType = BlendTreeType.FreeformDirectional2D;
            loco.blendParameter = "MoveX";
            loco.blendParameterY = "MoveZ";
            loco.useAutomaticThresholds = false;
            loco.AddChild(clips.GetValueOrDefault("Idle"), Vector2.zero);
            // Eight walk directions plus the trot: the diagonals are their own hips-turned walks, so W+A plays one clip
            // instead of a forward/side mix with mismatched contacts.
            foreach (string n in new[] { "Walk_F", "Walk_B", "Walk_L", "Walk_R", "Walk_FL", "Walk_FR", "Walk_BL", "Walk_BR", "Trot_F" })
            {
                if (clips.ContainsKey(n)) loco.AddChild(clips[n], Speed(n));
            }
            locomotion.speedParameter = "MotionSpeed";
            locomotion.speedParameterActive = true;
            // Humanoid Foot IK pins the feet to the clips' own foot goals after the muscle-space round trip.
            locomotion.iKOnFeet = true;
            sm.defaultState = locomotion;
            Place(sm, locomotion, 320, 0);

            AnimatorState turnL = State(sm, "TurnLeft", clips.GetValueOrDefault("Turn_L90"), 320, -160);
            AnimatorState turnR = State(sm, "TurnRight", clips.GetValueOrDefault("Turn_R90"), 560, -160);
            turnL.iKOnFeet = turnR.iKOnFeet = true;
            AnimatorState jump = State(sm, "JumpStart", clips.GetValueOrDefault("Jump_Start"), 640, -60);
            AnimatorState fall = State(sm, "Fall", clips.GetValueOrDefault("Fall"), 900, -60);
            AnimatorState land = State(sm, "Land", clips.GetValueOrDefault("Land"), 640, 60);
            land.iKOnFeet = true;

            AnimatorState swim = ctrl.CreateBlendTreeInController("Swim", out BlendTree swimTree, 0);
            swimTree.blendType = BlendTreeType.Simple1D;
            swimTree.blendParameter = "SwimSpeed";
            swimTree.useAutomaticThresholds = false;
            swimTree.AddChild(clips.GetValueOrDefault("Swim_Idle"), 0f);
            swimTree.AddChild(clips.GetValueOrDefault("Swim_F"), Mathf.Max(0.5f, Speed("Swim_F").magnitude));
            Place(sm, swim, 320, 220);
            AnimatorState climb = State(sm, "Climb", clips.GetValueOrDefault("Climb"), 600, 220);

            AnimatorState sitEnter = State(sm, "SitEnter", clips.GetValueOrDefault("Sit_Enter"), 60, 420);
            AnimatorState sitIdle = State(sm, "SitIdle", clips.GetValueOrDefault("Sit_Idle"), 320, 420);
            AnimatorState sitExit = State(sm, "SitExit", clips.GetValueOrDefault("Sit_Exit"), 580, 420);
            AnimatorState death = State(sm, "Death", clips.GetValueOrDefault("Death"), 60, 560);
            AnimatorState downed = State(sm, "Downed", clips.GetValueOrDefault("Downed"), 320, 560);
            AnimatorState revive = State(sm, "Revive", clips.GetValueOrDefault("Revive"), 580, 560);

            // turn in place (DiverAnimator fires the triggers only while standing still)
            AnimatorStateTransition t;
            foreach ((AnimatorState s, string trig) in new[] { (turnL, "TurnLeft"), (turnR, "TurnRight") })
            {
                t = locomotion.AddTransition(s);
                Setup(t, 0.12f);
                t.AddCondition(AnimatorConditionMode.If, 0, trig);
                t = s.AddTransition(locomotion);
                Setup(t, 0.15f, 0.88f);
                // Moving off cancels the step.
                t = s.AddTransition(locomotion);
                Setup(t, 0.2f);
                t.AddCondition(AnimatorConditionMode.Greater, 0.25f, "MotionSpeedGate");
            }

            // locomotion <-> air
            t = locomotion.AddTransition(jump);
            Setup(t, 0.06f);
            t.AddCondition(AnimatorConditionMode.If, 0, "Jump");
            t = jump.AddTransition(fall);
            Setup(t, 0.12f, 0.9f);
            t = jump.AddTransition(land);
            Setup(t, 0.08f);
            t.AddCondition(AnimatorConditionMode.If, 0, "Grounded");
            t.hasExitTime = true;
            t.exitTime = 0.35f;
            t = locomotion.AddTransition(fall);
            Setup(t, 0.2f);
            t.AddCondition(AnimatorConditionMode.IfNot, 0, "Grounded");
            t = fall.AddTransition(land);
            Setup(t, 0.06f);
            t.AddCondition(AnimatorConditionMode.If, 0, "Grounded");
            t = land.AddTransition(locomotion);
            Setup(t, 0.18f, 0.7f);

            // swimming and the climb out
            t = sm.AddAnyStateTransition(swim);
            Setup(t, 0.4f);
            t.canTransitionToSelf = false;
            t.AddCondition(AnimatorConditionMode.If, 0, "Swimming");
            t.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead");
            t.AddCondition(AnimatorConditionMode.IfNot, 0, "Seated");
            t = swim.AddTransition(climb);
            Setup(t, 0.12f);
            t.AddCondition(AnimatorConditionMode.If, 0, "Climb");
            t = climb.AddTransition(locomotion);
            Setup(t, 0.2f, 0.9f);
            t = swim.AddTransition(locomotion);
            Setup(t, 0.35f);
            t.AddCondition(AnimatorConditionMode.IfNot, 0, "Swimming");
            t.AddCondition(AnimatorConditionMode.If, 0, "Grounded");
            t = swim.AddTransition(fall);
            Setup(t, 0.3f);
            t.AddCondition(AnimatorConditionMode.IfNot, 0, "Swimming");
            t.AddCondition(AnimatorConditionMode.IfNot, 0, "Grounded");

            // seat
            t = locomotion.AddTransition(sitEnter);
            Setup(t, 0.25f);
            t.AddCondition(AnimatorConditionMode.If, 0, "Seated");
            t = sitEnter.AddTransition(sitIdle);
            Setup(t, 0.2f, 0.92f);
            t = sitEnter.AddTransition(sitExit);
            Setup(t, 0.2f);
            t.AddCondition(AnimatorConditionMode.IfNot, 0, "Seated");
            t = sitIdle.AddTransition(sitExit);
            Setup(t, 0.15f);
            t.AddCondition(AnimatorConditionMode.IfNot, 0, "Seated");
            t = sitExit.AddTransition(locomotion);
            Setup(t, 0.2f, 0.85f);
            t = sitExit.AddTransition(sitEnter);
            Setup(t, 0.2f);
            t.AddCondition(AnimatorConditionMode.If, 0, "Seated");

            // death (a trigger enters it once; the bool holds it and releases the revive)
            t = sm.AddAnyStateTransition(death);
            Setup(t, 0.12f);
            t.canTransitionToSelf = false;
            t.AddCondition(AnimatorConditionMode.If, 0, "Die");
            t = death.AddTransition(downed);
            Setup(t, 0.25f, 0.95f);
            t = downed.AddTransition(revive);
            Setup(t, 0.3f);
            t.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead");
            t = death.AddTransition(revive);
            Setup(t, 0.3f);
            t.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead");
            t = revive.AddTransition(locomotion);
            Setup(t, 0.25f, 0.9f);

            // ---------------------------------------------------------------- upper body actions
            var actions = new AnimatorControllerLayer
            {
                name = "Actions",
                defaultWeight = 0f,
                blendingMode = AnimatorLayerBlendingMode.Override,
                avatarMask = mask,
                iKPass = true,
                stateMachine = new AnimatorStateMachine { name = "Actions", hideFlags = HideFlags.HideInHierarchy },
            };
            AssetDatabase.AddObjectToAsset(actions.stateMachine, ctrl);
            ctrl.AddLayer(actions);
            AnimatorStateMachine asm = ctrl.layers[1].stateMachine;
            AnimatorState empty = asm.AddState("Empty", new Vector3(320, 0, 0));
            asm.defaultState = empty;
            AnimatorState carry = asm.AddState("Carry", new Vector3(320, 200, 0));
            carry.motion = clips.GetValueOrDefault("Carry");
            t = empty.AddTransition(carry);
            Setup(t, 0.3f);
            t.AddCondition(AnimatorConditionMode.If, 0, "Carrying");
            t = carry.AddTransition(empty);
            Setup(t, 0.3f);
            t.AddCondition(AnimatorConditionMode.IfNot, 0, "Carrying");
            AddAction(asm, empty, carry, "Interact", clips.GetValueOrDefault("Interact"), 1.3f, new Vector3(640, -140, 0));
            AddAction(asm, empty, carry, "InteractHeavy", clips.GetValueOrDefault("Interact_Heavy"), 1.1f, new Vector3(640, -60, 0));
            AddAction(asm, empty, carry, "PickUp", clips.GetValueOrDefault("PickUp"), 1.1f, new Vector3(640, 40, 0));
            AddAction(asm, empty, carry, "Flinch", clips.GetValueOrDefault("Flinch"), 1f, new Vector3(640, 140, 0));
            // Idle variations (animation review, believability): upper-body one-shots DiverAnimator plays after the diver
            // has stood still for a while; moving off fades them out.
            // They end on the Idle's own upper body, so they run to 96 % before handing back (the settle is in the clip).
            AddAction(asm, empty, carry, "IdleLook", clips.GetValueOrDefault("Idle_Look"), 1f, new Vector3(640, 240, 0), 0.96f);
            AddAction(asm, empty, carry, "IdleGauge", clips.GetValueOrDefault("Idle_Gauge"), 1f, new Vector3(640, 340, 0), 0.96f);
            AddWristHold(ctrl, asm, empty, clips.GetValueOrDefault("Idle_Gauge"));

            // ---------------------------------------------------------------- finger grip, one layer per hand
            foreach ((string layerName, string maskPath, AvatarMaskBodyPart part) in new[]
                     {
                         ("GripL", GripMaskLPath, AvatarMaskBodyPart.LeftFingers),
                         ("GripR", GripMaskRPath, AvatarMaskBodyPart.RightFingers),
                     })
            {
                var grip = new AnimatorControllerLayer
                {
                    name = layerName,
                    defaultWeight = 0f,
                    blendingMode = AnimatorLayerBlendingMode.Override,
                    avatarMask = BuildMask(maskPath, part),
                    iKPass = false,
                    stateMachine = new AnimatorStateMachine { name = layerName, hideFlags = HideFlags.HideInHierarchy },
                };
                AssetDatabase.AddObjectToAsset(grip.stateMachine, ctrl);
                ctrl.AddLayer(grip);
                AnimatorStateMachine gsm = ctrl.layers[ctrl.layers.Length - 1].stateMachine;
                gsm.defaultState = State(gsm, "Grip", clips.GetValueOrDefault("Grip"), 320, 0);
            }

            // ---------------------------------------------------------------- breathing (additive, pass E / AN believability)
            // One breath per clip second; DiverAnimator drives the clip's time from BreathPhase (synced to the helmet's
            // breathing audio for the owner) and the layer weight from the breath depth. Hand and foot IK solve on top.
            var breath = new AnimatorControllerLayer
            {
                name = "Breath",
                defaultWeight = 0.6f,
                blendingMode = AnimatorLayerBlendingMode.Additive,
                iKPass = false,
                stateMachine = new AnimatorStateMachine { name = "Breath", hideFlags = HideFlags.HideInHierarchy },
            };
            AssetDatabase.AddObjectToAsset(breath.stateMachine, ctrl);
            ctrl.AddLayer(breath);
            AnimatorStateMachine bsm = ctrl.layers[ctrl.layers.Length - 1].stateMachine;
            AnimatorState breathe = State(bsm, "Breathe", BuildBreathClip(), 320, 0);
            breathe.timeParameterActive = true;
            breathe.timeParameter = "BreathPhase";
            bsm.defaultState = breathe;

            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            BuildUtil.Log($"animator: {ctrl.layers.Length} layers, {ctrl.parameters.Length} params, base states {sm.states.Length}, loco children {loco.children.Length}");
            return ctrl;
        }

        /// <summary>
        /// A one-second breath as humanoid muscle curves, rest pose at both ends (the additive reference is frame 0):
        /// inhale over 38 % (the chest lifts and opens, the shoulders rise), a short hold, exhale to 90 %, rest. Small
        /// amplitudes: a lead-booted diver in a corselet breathes with the shoulders more than the chest.
        /// </summary>
        private static AnimationClip BuildBreathClip()
        {
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(BreathClipPath);
            if (clip == null)
            {
                clip = new AnimationClip { name = "AN_DiverHD_Breath" };
                AssetDatabase.CreateAsset(clip, BreathClipPath);
            }

            clip.ClearCurves();
            (float t, float v)[] shape = { (0f, 0f), (0.19f, 0.5f), (0.38f, 1f), (0.42f, 1f), (0.66f, 0.45f), (0.9f, 0f), (1f, 0f) };
            (string muscle, float amplitude)[] muscles =
            {
                ("Spine Front-Back", -0.012f),
                ("Chest Front-Back", -0.035f),
                ("UpperChest Front-Back", -0.03f),
                ("Left Shoulder Down-Up", 0.07f),
                ("Right Shoulder Down-Up", 0.07f),
                ("Neck Nod Down-Up", 0.02f),
            };
            foreach ((string muscle, float amplitude) in muscles)
            {
                var keys = new Keyframe[shape.Length];
                for (int i = 0; i < shape.Length; i++) keys[i] = new Keyframe(shape[i].t, shape[i].v * amplitude);
                var curve = new AnimationCurve(keys);
                for (int i = 0; i < keys.Length; i++) AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
                for (int i = 0; i < keys.Length; i++) AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
                AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(string.Empty, typeof(Animator), muscle), curve);
            }

            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            EditorUtility.SetDirty(clip);
            return clip;
        }

        private static void AddAction(AnimatorStateMachine sm, AnimatorState empty, AnimatorState carry, string name, AnimationClip clip, float speed, Vector3 pos, float exitAt = 0.85f)
        {
            AnimatorState s = sm.AddState(name, pos);
            s.motion = clip;
            s.speed = speed;
            AnimatorStateTransition enter = sm.AddAnyStateTransition(s);
            Setup(enter, 0.1f);
            enter.canTransitionToSelf = false;
            enter.AddCondition(AnimatorConditionMode.If, 0, name);
            AnimatorStateTransition exit = s.AddTransition(empty);
            Setup(exit, 0.25f, exitAt);
            AnimatorStateTransition toCarry = s.AddTransition(carry);
            Setup(toCarry, 0.25f, 0.8f);
            toCarry.AddCondition(AnimatorConditionMode.If, 0, "Carrying");
        }

        /// <summary>Milestone 3: the wrist key holds the left forearm up to read the bail-out bottle's gauge. Idle_Gauge's own
        /// pose (no new clip), its time driven by WristTime (DiverAnimator holds it at the reading frame), entered from
        /// the empty layer while the Wrist bool is set and handed back when it clears.</summary>
        private static void AddWristHold(AnimatorController ctrl, AnimatorStateMachine asm, AnimatorState empty, AnimationClip clip)
        {
            if (!ctrl.parameters.Any(p => p.name == "Wrist")) ctrl.AddParameter("Wrist", AnimatorControllerParameterType.Bool);
            if (!ctrl.parameters.Any(p => p.name == "WristTime")) ctrl.AddParameter("WristTime", AnimatorControllerParameterType.Float);
            AnimatorState hold = asm.AddState("WristHold", new Vector3(640, 440, 0));
            hold.motion = clip;
            hold.timeParameterActive = true;
            hold.timeParameter = "WristTime";
            AnimatorStateTransition enter = empty.AddTransition(hold);
            Setup(enter, 0.2f);
            enter.AddCondition(AnimatorConditionMode.If, 0, "Wrist");
            AnimatorStateTransition exit = hold.AddTransition(empty);
            Setup(exit, 0.4f);
            exit.AddCondition(AnimatorConditionMode.IfNot, 0, "Wrist");
            AddWristInterrupts(asm, hold);
        }

        /// <summary>The idle variations a held wrist key cuts short. Entered only from the empty layer, the raise waited
        /// for a fidget to play out to 96 %: over a second on the quay, and the PlayMode suite once timed out on it.</summary>
        private static readonly string[] WristInterrupts = { "IdleLook", "IdleGauge" };

        private static int AddWristInterrupts(AnimatorStateMachine asm, AnimatorState hold)
        {
            int added = 0;
            foreach (ChildAnimatorState child in asm.states)
            {
                AnimatorState s = child.state;
                if (!WristInterrupts.Contains(s.name) || s.transitions.Any(t => t.destinationState == hold)) continue;
                AnimatorStateTransition cut = s.AddTransition(hold);
                Setup(cut, 0.2f);
                cut.AddCondition(AnimatorConditionMode.If, 0, "Wrist");
                added++;
            }

            return added;
        }

        /// <summary>Adds the wrist hold to the built controller in place (no rebuild: Build recreates the asset, and its new
        /// GUID would break the player prefab's reference), or, where it's there already, its cuts from the idle
        /// variations.</summary>
        [MenuItem("SubGame/Build/Upgrade Diver Wrist Hold")]
        public static string UpgradeWrist()
        {
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (ctrl == null) return "no controller at " + ControllerPath;
            AnimatorStateMachine asm = ctrl.layers[1].stateMachine;
            AnimatorState hold = asm.states.FirstOrDefault(s => s.state.name == "WristHold").state;
            string done;
            if (hold != null)
            {
                int cuts = AddWristInterrupts(asm, hold);
                if (cuts == 0) return "WristHold and its cuts already in " + ControllerPath;
                done = $"added {cuts} cut(s) from the idle variations to WristHold in {ControllerPath}";
            }
            else
            {
                AnimatorState empty = asm.states.First(s => s.state.name == "Empty").state;
                AnimationClip clip = AssetDatabase.LoadAllAssetsAtPath(DiverImportSetup.ModelPath).OfType<AnimationClip>().FirstOrDefault(c => c.name == "Idle_Gauge");
                if (clip == null) return "Idle_Gauge clip missing";
                AddWristHold(ctrl, asm, empty, clip);
                done = $"added WristHold to {ControllerPath}: {ctrl.parameters.Length} params";
            }

            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            return done;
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
            // The next state may interrupt (jump out of a land, flinch during a turn) without waiting for the blend.
            t.interruptionSource = TransitionInterruptionSource.Destination;
            t.orderedInterruption = true;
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

        private static AvatarMask BuildMask(string path, AvatarMaskBodyPart only)
        {
            var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(path);
            if (mask == null)
            {
                mask = new AvatarMask();
                AssetDatabase.CreateAsset(mask, path);
            }

            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
                mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, (AvatarMaskBodyPart)i == only);
            EditorUtility.SetDirty(mask);
            return mask;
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
