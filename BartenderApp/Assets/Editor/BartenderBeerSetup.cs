using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// -executeMethod BartenderBeerSetup.Run : turns the Korean bar pack's beer model into Resources/Props/Cerveza.prefab
/// (bottom at the pivot, ~24 cm tall, URP materials) for the fridge to hand out. Also renders Logs/beer_preview.png.
/// </summary>
public static class BartenderBeerSetup
{
    const string DefaultSource = "Assets/EasyAssets/Korean_Style_Bar/BG/Prefabs/Bg_Mo_Bottle_001_001.prefab";

    // -beerSource <asset path> picks another model (prefab or fbx); -beerPreview <png> renders it without saving.
    static string Arg(string name, string fallback)
    {
        var args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++) if (args[i] == name) return args[i + 1];
        return fallback;
    }
    static string Source => Arg("-beerSource", DefaultSource);
    const string Target = "Assets/Resources/Props/Cerveza.prefab";
    const float Height = 0.24f;

    [MenuItem("Bartender/Debug/Crear prefab de cerveza")]
    public static void FromMenu() => Build();

    public static void Run()
    {
        Build();
        EditorApplication.Exit(0);
    }

    static void Build()
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(Source);
        if (source == null) { Debug.LogError("BeerSetup: no source"); return; }

        var root = new GameObject("Cerveza");
        var model = (GameObject)PrefabUtility.InstantiatePrefab(source);
        if (PrefabUtility.IsPartOfPrefabInstance(model))
            PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        model.transform.SetParent(root.transform, false);
        model.transform.localPosition = Vector3.zero;
        model.name = "Modelo";

        foreach (var c in model.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);

        var b = Bounds(model);
        Debug.Log($"BeerSetup: original bounds size={b.size:F3} center={b.center:F3}");
        foreach (var r in model.GetComponentsInChildren<Renderer>())
            foreach (var m in r.sharedMaterials)
                Debug.Log($"BeerSetup: renderer {r.name} material {(m ? m.name : "null")} shader {(m ? m.shader.name : "-")}");

        // Stand it upright on its longest axis if the model lies down.
        if (b.size.x > b.size.y * 1.5f) model.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        else if (b.size.z > b.size.y * 1.5f) model.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
        b = Bounds(model);
        float scale = Height / Mathf.Max(0.001f, b.size.y);
        model.transform.localScale *= scale;
        b = Bounds(model);
        model.transform.position += new Vector3(-b.center.x, -b.min.y, -b.center.z);
        b = Bounds(model);
        Debug.Log($"BeerSetup: final bounds size={b.size:F3}");

        FixMaterials(model);
        Amber(model);

        Directory.CreateDirectory(Path.GetDirectoryName(Target));
        string previewOnly = Arg("-beerPreview", null);
        if (previewOnly == null) PrefabUtility.SaveAsPrefabAsset(root, Target);
        Preview(root, previewOnly ?? "Logs/beer_preview.png");
        Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();
        Debug.Log("BeerSetup: saved " + Target);
    }

    static Bounds Bounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        var b = rs.Length > 0 ? rs[0].bounds : new Bounds(go.transform.position, Vector3.zero);
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    // Beer, not soju: each material gets a copy whose texture is the amber version in Assets/Props/Cerveza (if present).
    static void Amber(GameObject go)
    {
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                var m = mats[i];
                if (m == null || !m.HasProperty("_BaseMap")) continue;
                var tex = m.GetTexture("_BaseMap");
                if (tex == null) continue;
                var amber = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Props/Cerveza/{tex.name}_Ambar.png");
                if (amber == null) continue;
                string path = $"Assets/Props/Cerveza/{m.name}_Cerveza.mat";
                var copy = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (copy == null)
                {
                    copy = new Material(m);
                    copy.SetTexture("_BaseMap", amber);
                    copy.mainTexture = amber;
                    AssetDatabase.CreateAsset(copy, path);
                }
                mats[i] = copy;
                Debug.Log($"BeerSetup: {r.name} -> {path}");
            }
            r.sharedMaterials = mats;
        }
    }

    // Any material on a non-URP shader gets a URP Lit copy with the same main texture and colour.
    static void FixMaterials(GameObject go)
    {
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                var m = mats[i];
                if (m != null && m.shader.name.StartsWith("Universal")) continue;
                string path = $"Assets/Materials/Cerveza_{i}.mat";
                var copy = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (copy == null)
                {
                    copy = new Material(lit);
                    if (m != null)
                    {
                        var tex = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
                        if (tex != null) copy.SetTexture("_BaseMap", tex);
                        if (m.HasProperty("_Color")) copy.SetColor("_BaseColor", m.GetColor("_Color"));
                    }
                    copy.SetFloat("_Smoothness", 0.7f);
                    AssetDatabase.CreateAsset(copy, path);
                }
                mats[i] = copy;
                Debug.Log($"BeerSetup: material {i} -> URP Lit copy");
            }
            r.sharedMaterials = mats;
        }
    }

    static void Preview(GameObject go, string file)
    {
        var b = Bounds(go);
        var light = new GameObject("L").AddComponent<Light>();
        light.type = LightType.Directional; light.intensity = 1.3f;
        light.transform.rotation = Quaternion.Euler(30f, -40f, 0f);
        var cam = new GameObject("C").AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.25f, 0.27f, 0.3f);
        cam.nearClipPlane = 0.01f; cam.fieldOfView = 35f;
        cam.transform.position = b.center + new Vector3(0.25f, 0.12f, -0.45f);
        cam.transform.LookAt(b.center);
        var rt = new RenderTexture(600, 600, 24);
        cam.targetTexture = rt; cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(600, 600, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 600, 600), 0, 0); tex.Apply();
        RenderTexture.active = null;
        File.WriteAllBytes(file, tex.EncodeToPNG());
        Object.DestroyImmediate(cam.gameObject); Object.DestroyImmediate(light.gameObject); rt.Release();
    }
}
