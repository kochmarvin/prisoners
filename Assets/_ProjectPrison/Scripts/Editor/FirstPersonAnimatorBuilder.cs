using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace ProjectPrison.EditorTools
{
    /// <summary>
    /// Builds the Animator Controllers used by FirstPersonCharacter from the Kevin Iglesias "Human Basic Motions"
    /// clips: a male controller and a female override controller (same state machine, HumanF clips).
    /// Blend tree positions are the clips' real root-motion speeds in m/s, matching FirstPersonCharacter's speeds.
    /// </summary>
    public static class FirstPersonAnimatorBuilder
    {
        private const string AnimRoot = "Assets/Kevin Iglesias/Human Animations/Animations/";
        public const string OutputFolder = "Assets/_ProjectPrison/Art/Animation";
        public const string MaleControllerPath = OutputFolder + "/FirstPerson_Male.controller";
        public const string FemaleOverridePath = OutputFolder + "/FirstPerson_Female.overrideController";

        private const float WalkSpeed = 1.9f;
        private const float RunSpeed = 3.8f;
        private const float SprintSpeed = 5.7f;
        private const float TurnTimeScale = 2f; // turn clips rotate 90°/s, FirstPersonCharacter turns at 180°/s

        private static readonly (string suffix, Vector2 dir)[] EightDirections =
        {
            ("Forward", new Vector2(0f, 1f)),
            ("ForwardRight", new Vector2(0.7071f, 0.7071f)),
            ("Right", new Vector2(1f, 0f)),
            ("BackwardRight", new Vector2(0.7071f, -0.7071f)),
            ("Backward", new Vector2(0f, -1f)),
            ("BackwardLeft", new Vector2(-0.7071f, -0.7071f)),
            ("Left", new Vector2(-1f, 0f)),
            ("ForwardLeft", new Vector2(-0.7071f, 0.7071f)),
        };

        private static readonly (string suffix, Vector2 dir)[] SprintDirections =
        {
            ("Forward", new Vector2(0f, 1f)),
            ("ForwardRight", new Vector2(0.7071f, 0.7071f)),
            ("ForwardLeft", new Vector2(-0.7071f, 0.7071f)),
        };

        [MenuItem("Project Prison/Animation/Build First-Person Animators")]
        public static void Build()
        {
            Directory.CreateDirectory(OutputFolder);
            var controller = BuildMaleController();
            BuildFemaleOverride(controller);
            AssetDatabase.SaveAssets();
            Debug.Log($"[FirstPersonAnimatorBuilder] Built {MaleControllerPath} and {FemaleOverridePath}");
        }

        private static AnimatorController BuildMaleController()
        {
            AssetDatabase.DeleteAsset(MaleControllerPath);
            var controller = AnimatorController.CreateAnimatorControllerAtPath(MaleControllerPath);
            controller.AddParameter("MoveX", AnimatorControllerParameterType.Float);
            controller.AddParameter("MoveZ", AnimatorControllerParameterType.Float);
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("Turn", AnimatorControllerParameterType.Float);
            controller.AddParameter("Grounded", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Jump", AnimatorControllerParameterType.Trigger);
            var parameters = controller.parameters;
            parameters[4].defaultBool = true;
            controller.parameters = parameters;

            var sm = controller.layers[0].stateMachine;

            // Idle + turn in place, nested in the centre of the locomotion blend tree.
            var idleTurn = new BlendTree { name = "Idle / Turn", blendType = BlendTreeType.Simple1D, blendParameter = "Turn", useAutomaticThresholds = false };
            AssetDatabase.AddObjectToAsset(idleTurn, controller);
            idleTurn.AddChild(Clip("Male/Movement/Turn/HumanM@Turn01_Left [RM].fbx"), -1f);
            idleTurn.AddChild(Clip("Male/Idles/HumanM@Idle01.fbx"), 0f);
            idleTurn.AddChild(Clip("Male/Movement/Turn/HumanM@Turn01_Right [RM].fbx"), 1f);
            var turnChildren = idleTurn.children;
            turnChildren[0].timeScale = TurnTimeScale;
            turnChildren[2].timeScale = TurnTimeScale;
            idleTurn.children = turnChildren;

            var locomotion = new BlendTree
            {
                name = "Locomotion",
                blendType = BlendTreeType.FreeformDirectional2D,
                blendParameter = "MoveX",
                blendParameterY = "MoveZ",
            };
            AssetDatabase.AddObjectToAsset(locomotion, controller);
            locomotion.AddChild(idleTurn, Vector2.zero);
            foreach (var (suffix, dir) in EightDirections)
                locomotion.AddChild(Clip($"Male/Movement/Walk/HumanM@Walk01_{suffix}.fbx"), dir * WalkSpeed);
            foreach (var (suffix, dir) in EightDirections)
                locomotion.AddChild(Clip($"Male/Movement/Run/HumanM@Run01_{suffix}.fbx"), dir * RunSpeed);
            foreach (var (suffix, dir) in SprintDirections)
                locomotion.AddChild(Clip($"Male/Movement/Sprint/HumanM@Sprint01_{suffix}.fbx"), dir * SprintSpeed);

            var locomotionState = sm.AddState("Locomotion", new Vector3(300f, 100f));
            locomotionState.motion = locomotion;
            sm.defaultState = locomotionState;

            var jumpState = sm.AddState("Jump Begin", new Vector3(300f, 250f));
            jumpState.motion = Clip("Male/Movement/Jump/HumanM@Jump01 - Begin.fbx");
            var fallState = sm.AddState("Fall", new Vector3(550f, 250f));
            fallState.motion = Clip("Male/Movement/Jump/HumanM@Fall01.fbx");
            var landState = sm.AddState("Land", new Vector3(550f, 100f));
            landState.motion = Clip("Male/Movement/Jump/HumanM@Jump01 - Land.fbx");

            var toJump = sm.AddAnyStateTransition(jumpState);
            toJump.AddCondition(AnimatorConditionMode.If, 0f, "Jump");
            Configure(toJump, 0.1f);
            toJump.canTransitionToSelf = false;

            var walkOffLedge = locomotionState.AddTransition(fallState);
            walkOffLedge.AddCondition(AnimatorConditionMode.IfNot, 0f, "Grounded");
            Configure(walkOffLedge, 0.2f);

            var jumpToFall = jumpState.AddTransition(fallState);
            Configure(jumpToFall, 0.15f, exitTime: 0.9f);

            var jumpToLand = jumpState.AddTransition(landState);
            jumpToLand.AddCondition(AnimatorConditionMode.If, 0f, "Grounded");
            Configure(jumpToLand, 0.1f, offset: 0.1f);

            var fallToLand = fallState.AddTransition(landState);
            fallToLand.AddCondition(AnimatorConditionMode.If, 0f, "Grounded");
            Configure(fallToLand, 0.05f, offset: 0.1f);

            var landToMove = landState.AddTransition(locomotionState);
            landToMove.AddCondition(AnimatorConditionMode.Greater, 1f, "Speed");
            Configure(landToMove, 0.15f);

            var landDone = landState.AddTransition(locomotionState);
            Configure(landDone, 0.2f, exitTime: 0.75f);

            var landToFall = landState.AddTransition(fallState);
            landToFall.AddCondition(AnimatorConditionMode.IfNot, 0f, "Grounded");
            Configure(landToFall, 0.15f);

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static void BuildFemaleOverride(AnimatorController maleController)
        {
            AssetDatabase.DeleteAsset(FemaleOverridePath);
            var overrides = new AnimatorOverrideController(maleController) { name = "FirstPerson_Female" };
            var pairs = new List<KeyValuePair<AnimationClip, AnimationClip>>();
            overrides.GetOverrides(pairs);
            for (var i = 0; i < pairs.Count; i++)
            {
                var male = pairs[i].Key;
                var femalePath = AssetDatabase.GetAssetPath(male).Replace("/Male/", "/Female/").Replace("HumanM@", "HumanF@");
                var female = LoadClip(femalePath);
                if (female == null) Debug.LogWarning($"[FirstPersonAnimatorBuilder] No female clip for {male.name} ({femalePath}), keeping male clip.");
                pairs[i] = new KeyValuePair<AnimationClip, AnimationClip>(male, female);
            }

            overrides.ApplyOverrides(pairs);
            AssetDatabase.CreateAsset(overrides, FemaleOverridePath);
        }

        private static void Configure(AnimatorStateTransition transition, float duration, float? exitTime = null, float offset = 0f)
        {
            transition.duration = duration;
            transition.hasFixedDuration = true;
            transition.offset = offset;
            transition.hasExitTime = exitTime.HasValue;
            if (exitTime.HasValue) transition.exitTime = exitTime.Value;
            transition.interruptionSource = TransitionInterruptionSource.None;
        }

        private static AnimationClip Clip(string relativePath)
        {
            var clip = LoadClip(AnimRoot + relativePath);
            if (clip == null) throw new FileNotFoundException("Animation clip not found: " + AnimRoot + relativePath);
            return clip;
        }

        private static AnimationClip LoadClip(string assetPath)
        {
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(assetPath))
                if (asset is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                    return clip;
            return null;
        }
    }
}
