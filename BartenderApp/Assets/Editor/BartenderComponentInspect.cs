using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class BartenderComponentInspect
{
    [MenuItem("Bartender/Debug/Listar componentes y scripts perdidos")]
    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/BartenderKoreanBar.unity", OpenSceneMode.Single);
        var sb = new StringBuilder("=== COMPONENTS ===\n");
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            int missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
            bool interesting = missing > 0 || t.name.Contains("Order") || t.name.Contains("Vaso") || t.name.Contains("Botella") || t.name.Contains("Detector") || t.name.Contains("Bartender");
            if (!interesting) continue;
            sb.Append($"OBJ {t.name} missing={missing} comps=");
            foreach (var c in t.GetComponents<Component>()) sb.Append(c == null ? "<NULL> " : c.GetType().Name + " ");
            sb.AppendLine();
        }
        Debug.Log(sb.ToString());
    }
}
