using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Dumps the bar scene layout to the log (used to place customers / NavMesh from the command line).</summary>
public static class BartenderSceneDump
{
    [MenuItem("Bartender/Debug/Volcar layout de la escena")]
    public static void Dump()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/BartenderKoreanBar.unity", OpenSceneMode.Single);
        var sb = new StringBuilder("=== BARTENDER LAYOUT ===\n");
        foreach (var root in scene.GetRootGameObjects())
        {
            var b = Bounds(root);
            sb.AppendLine($"ROOT {root.name} children={root.transform.childCount} pos={root.transform.position} bounds c={b.center} s={b.size}");
        }

        foreach (var pad in Object.FindObjectsByType<BartenderServePad>(FindObjectsSortMode.None))
            sb.AppendLine($"SERVEPAD {pad.name} pos={pad.transform.position} scale={pad.transform.lossyScale}");
        foreach (var g in Object.FindObjectsByType<BartenderDrinkGlass>(FindObjectsSortMode.None))
            sb.AppendLine($"GLASS {g.name} pos={g.transform.position}");
        foreach (var bt in Object.FindObjectsByType<BartenderDrinkBottle>(FindObjectsSortMode.None))
            sb.AppendLine($"BOTTLE {bt.name} pos={bt.transform.position}");
        foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
            sb.AppendLine($"CAMERA {cam.name} pos={cam.transform.position} parent={(cam.transform.parent ? cam.transform.parent.name : "-")}");

        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
        {
            string n = t.name.ToLowerInvariant();
            if (n.Contains("counter") || n.Contains("origin") || n.Contains("spawn") || n.Contains("floor") || n.Contains("door") || n.Contains("stool") || n.Contains("chair") && t.parent != null && t.parent.parent == null)
                sb.AppendLine($"KEY {t.name} pos={t.position} bounds={Bounds(t.gameObject).size}");
        }
        foreach (var xr in scene.GetRootGameObjects())
            if (xr.name.StartsWith("XR Origin") || xr.name.StartsWith("Estaci") || xr.name.StartsWith("Decoraci")) AppendTree(sb, xr.transform, 0);
        Debug.Log(sb.ToString());
    }

    static void AppendTree(StringBuilder sb, Transform t, int depth)
    {
        sb.AppendLine($"TREE {new string(' ', depth * 2)}{t.name}");
        foreach (Transform c in t) AppendTree(sb, c, depth + 1);
    }

    static Bounds Bounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }
}
