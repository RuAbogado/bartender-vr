using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Turns the "NPC Casual Set 00" characters (Assets/npc_casual_set_00) into customer prefabs: URP materials, only the
/// highest level of detail, and the shared humanoid Animator Controller (walk, drunk walk, dances, sit, fight, knock-down).
/// </summary>
public static class BartenderCasualNpcSetup
{
    const string PackFolder = "Assets/npc_casual_set_00";
    const string UrpMaterials = PackFolder + "/MaterialsUPR";
    const float BaseHeight = 1.75f;

    [MenuItem("Bartender/Preparar NPC Casual Set")]
    public static void Run() => BuildIfAny();

    // Command line: -executeMethod BartenderCasualNpcSetup.RunBatch
    public static void RunBatch() => BuildIfAny();

    /// <summary>Returns how many prefabs were built (0 when the pack is not in the project).</summary>
    public static int BuildIfAny()
    {
        if (!AssetDatabase.IsValidFolder(PackFolder + "/Prefabs")) return 0;
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>("Assets/Animations/HumanoidCustomer.controller");
        if (controller == null) { Debug.LogError("Bartender: falta el animator HumanoidCustomer (corre 'Preparar personaje humanoide')."); return 0; }
        Directory.CreateDirectory(BartenderHumanoidSetup.PrefabFolder);

        // Only the finished characters (npc_csl_00_character_01m_01 ...), not the loose clothing pieces.
        var guids = AssetDatabase.FindAssets("npc_csl_00_character_ t:Prefab", new[] { PackFolder + "/Prefabs" });
        int built = 0;
        var rng = new System.Random(9);
        foreach (var guid in guids.OrderBy(g => AssetDatabase.GUIDToAssetPath(g)))
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            if (source == null) continue;

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(source);
            PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            instance.name = "Customer_Casual_" + source.name.Replace("npc_csl_00_character_", "");

            RemoveLowDetail(instance);
            UseUrpMaterials(instance);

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
                float target = BaseHeight * (0.95f + (float)rng.NextDouble() * 0.10f);
                if (b.size.y > 0.05f) instance.transform.localScale = Vector3.one * (target / b.size.y);
            }

            DyeHair(instance, built);

            string path = $"{BartenderHumanoidSetup.PrefabFolder}/{instance.name}.prefab";
            PrefabUtility.SaveAsPrefabAsset(instance, path);
            Object.DestroyImmediate(instance);
            built++;
        }
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"Bartender: {built} NPC casuales listos.");
        return built;
    }

    // The pack ships five levels of detail per piece (…_lod0 … _lod4); one is plenty for a room this size.
    static void RemoveLowDetail(GameObject instance)
    {
        foreach (var group in instance.GetComponentsInChildren<LODGroup>(true)) Object.DestroyImmediate(group);
        foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true).ToArray())
        {
            if (renderer == null) continue;
            string n = renderer.gameObject.name;
            if (n.EndsWith("_lod1") || n.EndsWith("_lod2") || n.EndsWith("_lod3") || n.EndsWith("_lod4"))
                Object.DestroyImmediate(renderer.gameObject);
        }
    }

    // The pack's default materials use the built-in shader (pink under URP); the same names exist in MaterialsUPR.
    static void UseUrpMaterials(GameObject instance)
    {
        foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true))
        {
            var mats = renderer.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                var urp = AssetDatabase.LoadAssetAtPath<Material>($"{UrpMaterials}/{mats[i].name}.mat");
                if (urp != null) mats[i] = urp;
            }
            renderer.sharedMaterials = mats;
        }
    }

    // The pack's hair texture is near-white; the colour comes from the material tint. Natural shades, one per character.
    static readonly Color[] HairColors =
    {
        new Color(0.07f, 0.055f, 0.05f), new Color(0.20f, 0.12f, 0.07f), new Color(0.38f, 0.24f, 0.12f),
        new Color(0.78f, 0.60f, 0.30f), new Color(0.50f, 0.20f, 0.09f), new Color(0.12f, 0.09f, 0.07f),
    };

    static void DyeHair(GameObject instance, int index)
    {
        var color = HairColors[index % HairColors.Length];
        const string folder = "Assets/Materials/Cabello";
        if (!AssetDatabase.IsValidFolder("Assets/Materials")) AssetDatabase.CreateFolder("Assets", "Materials");
        if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets/Materials", "Cabello");
        foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true))
        {
            var mats = renderer.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null || !mats[i].name.StartsWith("mtl_npc_hair")) continue;
                string path = $"{folder}/{mats[i].name}_{index % HairColors.Length}.mat";
                var dyed = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (dyed == null)
                {
                    dyed = new Material(mats[i]);
                    AssetDatabase.CreateAsset(dyed, path);
                }
                dyed.SetColor("_BaseColor", color);
                dyed.color = color;
                EditorUtility.SetDirty(dyed);
                mats[i] = dyed;
            }
            renderer.sharedMaterials = mats;
        }
    }
}
