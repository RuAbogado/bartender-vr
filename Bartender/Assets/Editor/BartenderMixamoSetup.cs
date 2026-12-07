using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Turns every Mixamo character FBX dropped in Assets/Characters/Mixamo into a customer prefab that uses the same
/// humanoid Animator Controller as the mannequin (so walking, drunk walking, fighting and knockdowns all work).
/// </summary>
public static class BartenderMixamoSetup
{
    public const string SourceFolder = "Assets/Characters/Mixamo";
    const float BaseHeight = 1.75f;

    [MenuItem("Bartender/Preparar personajes de Mixamo")]
    public static void Run() => BuildIfAny();

    // Command line: -executeMethod BartenderMixamoSetup.RunBatch
    public static void RunBatch() => BuildIfAny();

    /// <summary>Returns how many prefabs were built (0 when the folder has no FBX).</summary>
    public static int BuildIfAny()
    {
        var files = Directory.GetFiles(SourceFolder, "*.fbx", SearchOption.TopDirectoryOnly).Select(f => f.Replace('\\', '/')).OrderBy(f => f).ToArray();
        if (files.Length == 0) return 0;

        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>("Assets/Animations/HumanoidCustomer.controller");
        if (controller == null) { Debug.LogError("Bartender: falta el animator HumanoidCustomer (corre 'Preparar personaje humanoide')."); return 0; }
        Directory.CreateDirectory(BartenderHumanoidSetup.PrefabFolder);

        int built = 0;
        var rng = new System.Random(5);
        foreach (var path in files)
        {
            ConfigureImporter(path);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (model == null) continue;

            string name = Path.GetFileNameWithoutExtension(path).Replace(' ', '_');
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
            instance.name = "Customer_Mixamo_" + name;

            var animator = instance.GetComponentInChildren<Animator>();
            if (animator == null) animator = instance.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            // Real-person height, with a little variety between characters.
            var renderers = instance.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                var b = renderers[0].bounds;
                foreach (var r in renderers) b.Encapsulate(r.bounds);
                float target = BaseHeight * (0.94f + (float)rng.NextDouble() * 0.12f);
                if (b.size.y > 0.05f) instance.transform.localScale = Vector3.one * (target / b.size.y);
            }

            string prefabPath = $"{BartenderHumanoidSetup.PrefabFolder}/{instance.name}.prefab";
            PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
            Object.DestroyImmediate(instance);
            built++;
        }
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"Bartender: {built} personajes de Mixamo listos.");
        return built;
    }

    static void ConfigureImporter(string path)
    {
        var importer = AssetImporter.GetAtPath(path) as ModelImporter;
        if (importer == null) return;
        bool changed = false;
        if (importer.animationType != ModelImporterAnimationType.Human)
        {
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            changed = true;
        }
        // Mixamo embeds its textures in the FBX: pull them out so the materials keep them.
        string textureFolder = Path.Combine(SourceFolder, Path.GetFileNameWithoutExtension(path) + "_Texturas").Replace('\\', '/');
        if (!Directory.Exists(textureFolder))
        {
            Directory.CreateDirectory(textureFolder);
            importer.ExtractTextures(textureFolder);
            changed = true;
        }
        if (changed) importer.SaveAndReimport();
    }

    /// <summary>All customer prefabs to use: the NPC Casual Set ones, else the Mixamo ones when there are any, otherwise the mannequin.</summary>
    public static GameObject[] CustomerPrefabs()
    {
        var all = AssetDatabase.FindAssets("t:Prefab", new[] { BartenderHumanoidSetup.PrefabFolder })
            .Select(g => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g)))
            .Where(p => p != null && p.GetComponentInChildren<Animator>() != null).ToArray();
        var casual = all.Where(p => p.name.StartsWith("Customer_Casual_")).ToArray();
        if (casual.Length > 0) return casual;
        var mixamo = all.Where(p => p.name.StartsWith("Customer_Mixamo_")).ToArray();
        return mixamo.Length > 0 ? mixamo : all.Where(p => p.name == "Customer_Humanoid").ToArray();
    }
}
