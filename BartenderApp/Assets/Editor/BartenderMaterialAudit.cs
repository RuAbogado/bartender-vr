using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// -executeMethod BartenderMaterialAudit.Run : lists scene renderers whose materials will not draw in a URP player
/// (non-URP shaders, missing materials) and every transparent material with its render queue. Logs/MaterialAudit.txt
/// </summary>
public static class BartenderMaterialAudit
{
    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/BartenderKoreanBar.unity", OpenSceneMode.Single);
        var sb = new StringBuilder();
        sb.AppendLine("== Broken / non-URP materials");
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
            foreach (var m in r.sharedMaterials)
            {
                string shader = m == null ? "<null material>" : m.shader == null ? "<null shader>" : m.shader.name;
                bool ok = m != null && m.shader != null && m.shader.isSupported &&
                          (shader.StartsWith("Universal Render Pipeline") || shader.StartsWith("Shader Graphs") || shader.StartsWith("TextMeshPro") || shader.StartsWith("UI/") || shader.StartsWith("Sprites/"));
                if (!ok) sb.AppendLine($"{Path(r.transform)}  mat={(m ? m.name : "-")}  shader={shader}  asset={(m ? AssetDatabase.GetAssetPath(m) : "")}");
            }
        }
        sb.AppendLine("== Transparent materials (queue >= 2500)");
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            foreach (var m in r.sharedMaterials.Where(x => x != null && x.renderQueue >= 2500))
                sb.AppendLine($"{Path(r.transform)}  mat={m.name}  queue={m.renderQueue}  shader={m.shader.name}  bounds={r.bounds.center:F2}/{r.bounds.size:F2}");
        File.WriteAllText("Logs/MaterialAudit.txt", sb.ToString());
        EditorApplication.Exit(0);
    }

    static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;
}
