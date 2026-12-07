using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Renders a top-down PNG of the bar (handy to place spawn points without opening the editor UI).</summary>
public static class BartenderSceneCapture
{
    [MenuItem("Bartender/Debug/Captura cenital del bar")]
    public static void CaptureFromMenu() => Capture("/tmp/bartender_top.png");

    // Command line: -executeMethod BartenderSceneCapture.CaptureBatch -captureOut <path>
    public static void CaptureBatch()
    {
        string path = "/tmp/bartender_top.png";
        var args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == "-captureOut") path = args[i + 1];
        Capture(path);
    }

    static void Capture(string path)
    {
        EditorSceneManager.OpenScene("Assets/Scenes/BartenderKoreanBar.unity", OpenSceneMode.Single);

        var camGo = new GameObject("TopCam");
        var cam = camGo.AddComponent<Camera>();
        cam.orthographic = true;
        cam.orthographicSize = 8f;
        cam.transform.position = new Vector3(0f, 20f, -1f);
        cam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 40f;

        // Hide the ceiling so the interior is visible.
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            if (r.bounds.center.y > 2.3f && r.bounds.size.y < 0.6f) r.enabled = false;

        var rt = new RenderTexture(1600, 1600, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(1600, 1600, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1600, 1600), 0, 0);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        RenderTexture.active = null;
        Object.DestroyImmediate(camGo);
        Debug.Log("Captura cenital: " + path + "  (16 m x 16 m, centro 0,-1; +X derecha, +Z arriba)");
    }
}
