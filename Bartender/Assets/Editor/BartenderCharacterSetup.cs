using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Turns the Kenney Blocky Characters FBX files into ready-to-use customer prefabs:
/// loops the idle / walk / sit clips, builds one shared Animator Controller and scales every
/// character to a realistic height so it fits the bar.
/// </summary>
public static class BartenderCharacterSetup
{
    public const string ModelFolder = "Assets/ThirdParty/KenneyBlockyCharacters";
    public const string PrefabFolder = "Assets/Prefabs/Customers";
    public const string ControllerPath = "Assets/Animations/BlockyCustomer.controller";
    const string ClipSource = ModelFolder + "/character-a.fbx";
    const float TargetHeight = 1.5f;   // blocky heads are big, so they read as normal-sized at ~1.5 m

    static readonly string[] LoopingClips = { "idle", "walk", "sit", "sprint" };

    [MenuItem("Bartender/Preparar personajes (Kenney Blocky)")]
    public static void Run()
    {
        ConfigureClipLoops();
        var controller = BuildController();
        BuildPrefabs(controller);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("Bartender: personajes listos en " + PrefabFolder);
    }

    // Command line: -executeMethod BartenderCharacterSetup.RunBatch
    public static void RunBatch() => Run();

    static void ConfigureClipLoops()
    {
        var importer = (ModelImporter)AssetImporter.GetAtPath(ClipSource);
        var clips = importer.defaultClipAnimations;
        foreach (var clip in clips)
        {
            bool loop = LoopingClips.Contains(clip.name);
            clip.loopTime = loop;
            clip.loopPose = loop;
        }
        importer.clipAnimations = clips;
        importer.SaveAndReimport();
    }

    static AnimationClip Clip(string name)
    {
        var clip = AssetDatabase.LoadAllAssetsAtPath(ClipSource).OfType<AnimationClip>().FirstOrDefault(c => c.name == name);
        if (clip == null) Debug.LogError($"Bartender: no encontré el clip '{name}' en {ClipSource}");
        return clip;
    }

    static AnimatorController BuildController()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ControllerPath));
        if (File.Exists(ControllerPath)) AssetDatabase.DeleteAsset(ControllerPath);
        var controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        controller.AddParameter("Walking", AnimatorControllerParameterType.Bool);
        controller.AddParameter("Sitting", AnimatorControllerParameterType.Bool);
        controller.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("Knock", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("Drink", AnimatorControllerParameterType.Trigger);

        var sm = controller.layers[0].stateMachine;
        var idle = State(sm, "Idle", "idle");
        var walk = State(sm, "Walk", "walk");
        var sit = State(sm, "Sit", "sit");
        var attack = State(sm, "Attack", "attack-melee-right");
        var knock = State(sm, "Knock", "die");
        var drink = State(sm, "Drink", "interact-right");
        sm.defaultState = idle;

        Bool(idle, walk, "Walking", true);
        Bool(walk, idle, "Walking", false);
        Bool(idle, sit, "Sitting", true);
        Bool(sit, idle, "Sitting", false);
        Trigger(sit, drink, "Drink");
        Exit(drink, sit, 0.95f);
        TriggerAny(sm, attack, "Attack");
        Exit(attack, idle, 0.9f);
        TriggerAny(sm, knock, "Knock");
        Exit(knock, idle, 1f);
        return controller;
    }

    static AnimatorState State(AnimatorStateMachine sm, string name, string clip)
    {
        var state = sm.AddState(name);
        state.motion = Clip(clip);
        return state;
    }

    static void Bool(AnimatorState from, AnimatorState to, string param, bool value)
    {
        var t = from.AddTransition(to);
        t.hasExitTime = false;
        t.duration = 0.15f;
        t.AddCondition(value ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0f, param);
    }

    static void Trigger(AnimatorState from, AnimatorState to, string param)
    {
        var t = from.AddTransition(to);
        t.hasExitTime = false;
        t.duration = 0.1f;
        t.AddCondition(AnimatorConditionMode.If, 0f, param);
    }

    static void TriggerAny(AnimatorStateMachine sm, AnimatorState to, string param)
    {
        var t = sm.AddAnyStateTransition(to);
        t.hasExitTime = false;
        t.duration = 0.1f;
        t.canTransitionToSelf = false;
        t.AddCondition(AnimatorConditionMode.If, 0f, param);
    }

    static void Exit(AnimatorState from, AnimatorState to, float exitTime)
    {
        var t = from.AddTransition(to);
        t.hasExitTime = true;
        t.exitTime = exitTime;
        t.duration = 0.15f;
    }

    static void BuildPrefabs(AnimatorController controller)
    {
        Directory.CreateDirectory(PrefabFolder);
        foreach (var path in Directory.GetFiles(ModelFolder, "character-*.fbx").OrderBy(p => p))
        {
            string assetPath = path.Replace('\\', '/');
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (model == null) continue;

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
            instance.name = "Customer_" + Path.GetFileNameWithoutExtension(assetPath).Replace("character-", "");

            var animator = instance.GetComponent<Animator>();
            if (animator == null) animator = instance.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            // Scale so the character stands TargetHeight tall (Kenney models are tiny / arbitrary units).
            float height = MeasureHeight(instance);
            if (height > 0.001f) instance.transform.localScale = Vector3.one * (TargetHeight / height);

            string prefabPath = $"{PrefabFolder}/{instance.name}.prefab";
            PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
            Object.DestroyImmediate(instance);
        }
    }

    static float MeasureHeight(GameObject go)
    {
        var renderers = go.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return 0f;
        var bounds = renderers[0].bounds;
        foreach (var r in renderers) bounds.Encapsulate(r.bounds);
        return bounds.size.y;
    }
}
