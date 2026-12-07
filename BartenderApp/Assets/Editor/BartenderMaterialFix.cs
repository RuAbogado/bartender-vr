using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// -executeMethod BartenderMaterialFix.Run : repairs the scene materials that render magenta in player builds.
/// - "Zona verde de entrega" and "Pizarra de pedidos" had in-memory materials that were never saved (null after reload).
/// - The neon sign used Mobile/Particles/Alpha Blended (Built-in pipeline only).
/// New materials are saved as assets in Assets/Materials so they survive reloads and builds.
/// </summary>
public static class BartenderMaterialFix
{
    const string Folder = "Assets/Materials";

    [MenuItem("Bartender/Debug/Reparar materiales rosas")]
    public static void FixFromMenu() => Fix();

    public static void Run()
    {
        Fix();
        EditorApplication.Exit(0);
    }

    static void Fix()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/BartenderKoreanBar.unity", OpenSceneMode.Single);
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "Materials");

        var pad = Lit("ZonaEntrega", new Color(0.06f, 0.58f, 0.28f), 0.3f, new Color(0.02f, 0.25f, 0.1f));
        var board = Lit("PizarraPedidos", new Color(0.09f, 0.12f, 0.1f), 0.15f, Color.black);

        int fixedCount = 0;
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (r is ParticleSystemRenderer || r is LineRenderer) continue;
            var mats = r.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] != null) continue;
                mats[i] = r.name == "Zona verde de entrega" ? pad : r.name == "Pizarra de pedidos" ? board : Lit("SinMaterial", new Color(0.6f, 0.6f, 0.6f), 0.2f, Color.black);
                changed = true;
            }
            if (mats.Length == 0) { mats = new[] { Lit("SinMaterial", new Color(0.6f, 0.6f, 0.6f), 0.2f, Color.black) }; changed = true; }
            if (changed) { r.sharedMaterials = mats; EditorUtility.SetDirty(r); fixedCount++; Debug.Log("MaterialFix: " + r.name); }
        }

        // Neon: same texture, URP particle shader, additive-looking alpha blend.
        var neon = AssetDatabase.LoadAssetAtPath<Material>("Assets/EasyAssets/Korean_Style_Bar/BG/Materials/Bg_Ma_Neon_001_001_Alp.mat");
        var particles = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (neon != null && particles != null && !neon.shader.name.StartsWith("Universal"))
        {
            var tex = neon.GetTexture("_MainTex");
            neon.shader = particles;
            neon.SetTexture("_BaseMap", tex);
            neon.SetColor("_BaseColor", Color.white);
            neon.SetFloat("_Surface", 1f);
            neon.SetFloat("_Blend", 0f);
            neon.SetOverrideTag("RenderType", "Transparent");
            neon.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            neon.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            neon.SetInt("_ZWrite", 0);
            neon.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            neon.renderQueue = 3000;
            EditorUtility.SetDirty(neon);
            fixedCount++;
            Debug.Log("MaterialFix: neon -> URP Particles/Unlit");
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"MaterialFix: {fixedCount} arreglados");
    }

    static Material Lit(string name, Color color, float smoothness, Color emission)
    {
        string path = $"{Folder}/{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat != null) return mat;
        mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Smoothness", smoothness);
        if (emission != Color.black)
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emission);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }
}
