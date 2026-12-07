using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Builds the humanoid customer from the MoCapCentral mannequin: one shared Animator Controller
/// (idle / walk / drunk / fight / knockdown / drink / talk) and a ready-to-use prefab scaled to a real person.
/// </summary>
public static class BartenderHumanoidSetup
{
    public const string PrefabFolder = "Assets/Prefabs/Humanoids";
    public const string PrefabPath = PrefabFolder + "/Customer_Humanoid.prefab";
    const string ControllerPath = "Assets/Animations/HumanoidCustomer.controller";
    const string ModelPrefab = "Assets/MoCapCentral/MC_Sample/Demo/Characters/MCUnity/Prefabs/rig_MCUnity.prefab";
    const string AnimRoot = "Assets/MoCapCentral/MC_Sample/Animations";
    const float TargetHeight = 1.75f;

    // key -> (file name without extension, loops?)
    static readonly Dictionary<string, (string file, bool loop)> Clips = new Dictionary<string, (string, bool)>
    {
        { "Idle",       ("MCU_am_Stand_Idle_03_LookAround", true) },
        { "Walk",       ("MCU_am_Loco_Walk_Swagger_NoRM", true) },
        { "DrunkIdle",  ("MCU_am_StandDrunk_Idle_01", true) },
        { "DrunkWalk",  ("MCU_am_Drunk_Loco_Walk_01_NoRM", true) },
        { "Talk",       ("MCU_am_Stand_Conv_Talk_05_Generic", true) },
        { "Drink",      ("MCU_am_Moonshine_01_Drink_Loop", true) },
        { "Attack",     ("MCU_am_Ready_Fight_01_Knockdown_A", false) },
        { "Fall",       ("MCU_am_InjuredBelly_DropToFloor", false) },
        { "Down",       ("MCU_am_InjuredBelly_DropToFloor_Loop", true) },
        { "GetUp",      ("MCU_am_InjuredBelly_DropToFloor_GetUp", false) },
        { "Frustrated", ("MCU_am_Stand_Emotion_Frustrated_01_All", false) },
        { "Sit",        ("MCU_am_SitPiano_Play_01", true) },
        // Calm dances only (the free-style / pump-arms / leg-kick clips looked over the top in a small bar).
        { "DanceA",     ("MCU_am_HandsHips_Dance_LookToSide_01_Loop", true) },
        { "DanceB",     ("MCU_af_Stand_DanceGroovy_01_Loop", true) },
        { "DanceC",     ("MCU_am_HandsHips_Dance_LookToSide_01_Loop", true) },
        { "DanceD",     ("MCU_af_Stand_DanceGroovy_01_Loop", true) },
    };

    [MenuItem("Bartender/Preparar personaje humanoide")]
    public static void Run()
    {
        var clips = LoadClips();
        var controller = BuildController(clips);
        BuildPrefab(controller);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("Bartender: humanoide listo en " + PrefabPath);
    }

    // Command line: -executeMethod BartenderHumanoidSetup.RunBatch
    public static void RunBatch() => Run();

    static Dictionary<string, AnimationClip> LoadClips()
    {
        var result = new Dictionary<string, AnimationClip>();
        foreach (var entry in Clips)
        {
            var clip = LoadClip(entry.Value.file, entry.Value.loop);
            if (clip == null) continue;
            Debug.Log($"Bartender: clip {entry.Key} = {clip.name} ({clip.length:F1}s, loop={clip.isLooping}, humanoid={clip.isHumanMotion})");
            result[entry.Key] = clip;
        }
        return result;
    }

    /// <summary>The animation clip inside a MoCapCentral FBX (imported looping or not).</summary>
    public static AnimationClip LoadClip(string file, bool loop)
    {
        string path = Directory.GetFiles(AnimRoot, file + ".FBX", SearchOption.AllDirectories).FirstOrDefault();
        if (path == null) { Debug.LogError($"Bartender: falta el clip {file}.FBX"); return null; }
        path = path.Replace('\\', '/');

        var importer = (ModelImporter)AssetImporter.GetAtPath(path);
        var settings = importer.defaultClipAnimations;
        foreach (var c in settings)
        {
            c.loopTime = loop;
            c.loopPose = loop;
        }
        importer.clipAnimations = settings;
        importer.SaveAndReimport();

        var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
        if (clip == null) Debug.LogError($"Bartender: {path} no contiene ningún AnimationClip");
        return clip;
    }

    /// <summary>Updates the clips of an existing controller in place (keeps its asset, so prefabs stay linked).</summary>
    public static void RefreshClips()
    {
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null) return;
        foreach (var state in controller.layers[0].stateMachine.states)
        {
            if (!Clips.TryGetValue(state.state.name, out var entry)) continue;
            var clip = LoadClip(entry.file, entry.loop);
            if (clip != null && state.state.motion != clip) state.state.motion = clip;
        }
        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
    }

    static AnimatorController BuildController(Dictionary<string, AnimationClip> clips)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ControllerPath));
        if (File.Exists(ControllerPath)) AssetDatabase.DeleteAsset(ControllerPath);
        var controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        controller.AddParameter("Walking", AnimatorControllerParameterType.Bool);
        controller.AddParameter("Drunk", AnimatorControllerParameterType.Bool);
        controller.AddParameter("Ambient", AnimatorControllerParameterType.Int);   // 0 look around, 1 talk, 2 drink, 3-6 dances
        controller.AddParameter("Sitting", AnimatorControllerParameterType.Bool);
        controller.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("Knock", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("GetUp", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("Frustrated", AnimatorControllerParameterType.Trigger);

        // IK Pass: BartenderNpcHands moves the hands (seated lap pose, holding a drink).
        var layers = controller.layers;
        layers[0].iKPass = true;
        controller.layers = layers;

        var sm = controller.layers[0].stateMachine;
        var idle = State(sm, "Idle", clips, "Idle");
        var walk = State(sm, "Walk", clips, "Walk");
        var drunkIdle = State(sm, "DrunkIdle", clips, "DrunkIdle");
        var drunkWalk = State(sm, "DrunkWalk", clips, "DrunkWalk");
        var talk = State(sm, "Talk", clips, "Talk");
        var drink = State(sm, "Drink", clips, "Drink");
        var attack = State(sm, "Attack", clips, "Attack");
        var fall = State(sm, "Fall", clips, "Fall");
        var down = State(sm, "Down", clips, "Down");
        var getUp = State(sm, "GetUp", clips, "GetUp");
        var frustrated = State(sm, "Frustrated", clips, "Frustrated");
        var sit = State(sm, "Sit", clips, "Sit");
        var dances = new[] { State(sm, "DanceA", clips, "DanceA"), State(sm, "DanceB", clips, "DanceB"), State(sm, "DanceC", clips, "DanceC"), State(sm, "DanceD", clips, "DanceD") };
        sm.defaultState = idle;
        // The raw mocap takes are long: speed up the one-shot actions so the game keeps its pace.
        attack.speed = 1.3f;
        fall.speed = 1.6f;
        getUp.speed = 1.6f;
        frustrated.speed = 1.3f;

        // Normal customers
        Cond(idle, walk, ("Walking", true), ("Drunk", false));
        Cond(walk, idle, ("Walking", false));
        Cond(idle, drunkIdle, ("Drunk", true));
        // Drunks
        Cond(drunkIdle, drunkWalk, ("Walking", true), ("Drunk", true));
        Cond(drunkWalk, drunkIdle, ("Walking", false));
        // Ambient patrons (standing around the tables)
        var toTalk = idle.AddTransition(talk); toTalk.hasExitTime = false; toTalk.duration = 0.3f;
        toTalk.AddCondition(AnimatorConditionMode.Equals, 1, "Ambient");
        var toDrink = idle.AddTransition(drink); toDrink.hasExitTime = false; toDrink.duration = 0.3f;
        toDrink.AddCondition(AnimatorConditionMode.Equals, 2, "Ambient");
        var talkBack = talk.AddTransition(idle); talkBack.hasExitTime = false; talkBack.duration = 0.3f;
        talkBack.AddCondition(AnimatorConditionMode.NotEqual, 1, "Ambient");
        var drinkBack = drink.AddTransition(idle); drinkBack.hasExitTime = false; drinkBack.duration = 0.3f;
        drinkBack.AddCondition(AnimatorConditionMode.NotEqual, 2, "Ambient");

        // Seated patrons
        Cond(idle, sit, ("Sitting", true));
        Cond(sit, idle, ("Sitting", false));
        // Dancers (Ambient 3..6 picks the dance)
        for (int d = 0; d < dances.Length; d++)
        {
            var into = idle.AddTransition(dances[d]); into.hasExitTime = false; into.duration = 0.4f;
            into.AddCondition(AnimatorConditionMode.Equals, 3 + d, "Ambient");
            var outOf = dances[d].AddTransition(idle); outOf.hasExitTime = false; outOf.duration = 0.4f;
            outOf.AddCondition(AnimatorConditionMode.NotEqual, 3 + d, "Ambient");
        }

        // Fighting and being knocked out
        AnyTrigger(sm, attack, "Attack");
        ExitTo(attack, idle, 0.06f, ("Drunk", false));
        ExitTo(attack, drunkIdle, 0.06f, ("Drunk", true));
        AnyTrigger(sm, frustrated, "Frustrated");
        ExitTo(frustrated, idle, 0.4f);
        AnyTrigger(sm, fall, "Knock");
        ExitTo(fall, down, 0.95f);
        var rise = down.AddTransition(getUp); rise.hasExitTime = false; rise.duration = 0.1f;
        rise.AddCondition(AnimatorConditionMode.If, 0, "GetUp");
        ExitTo(getUp, idle, 0.95f);
        return controller;
    }

    static AnimatorState State(AnimatorStateMachine sm, string name, Dictionary<string, AnimationClip> clips, string key)
    {
        var state = sm.AddState(name);
        if (clips.TryGetValue(key, out var clip)) state.motion = clip;
        return state;
    }

    static void Cond(AnimatorState from, AnimatorState to, params (string param, bool value)[] conditions)
    {
        var t = from.AddTransition(to);
        t.hasExitTime = false;
        t.duration = 0.2f;
        foreach (var c in conditions)
            t.AddCondition(c.value ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0, c.param);
    }

    static void AnyTrigger(AnimatorStateMachine sm, AnimatorState to, string param)
    {
        var t = sm.AddAnyStateTransition(to);
        t.hasExitTime = false;
        t.duration = 0.1f;
        t.canTransitionToSelf = false;
        t.AddCondition(AnimatorConditionMode.If, 0, param);
    }

    static void ExitTo(AnimatorState from, AnimatorState to, float exitTime, params (string param, bool value)[] conditions)
    {
        var t = from.AddTransition(to);
        t.hasExitTime = true;
        t.exitTime = exitTime;
        t.duration = 0.2f;
        foreach (var c in conditions)
            t.AddCondition(c.value ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0, c.param);
    }

    static void BuildPrefab(AnimatorController controller)
    {
        Directory.CreateDirectory(PrefabFolder);
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPrefab);
        if (source == null) { Debug.LogError("Bartender: falta " + ModelPrefab); return; }

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(source);
        instance.name = "Customer_Humanoid";
        var animator = instance.GetComponentInChildren<Animator>();
        if (animator == null) animator = instance.AddComponent<Animator>();
        animator.runtimeAnimatorController = controller;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        var renderers = instance.GetComponentsInChildren<Renderer>();
        if (renderers.Length > 0)
        {
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            Debug.Log($"Bartender: altura original del maniquí = {b.size.y:F2} m");
            if (b.size.y > 0.05f) instance.transform.localScale = Vector3.one * (TargetHeight / b.size.y);
        }
        PrefabUtility.SaveAsPrefabAsset(instance, PrefabPath);
        Object.DestroyImmediate(instance);
    }
}
