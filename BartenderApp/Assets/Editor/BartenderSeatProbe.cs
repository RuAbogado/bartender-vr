using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>-executeMethod BartenderSeatProbe.Run : dumps sofas, seats and seated NPCs (posed) and renders each sitter (Logs/SeatProbe).</summary>
public static class BartenderSeatProbe
{
    const string Out = "Logs/SeatProbe";

    public static void Run()
    {
        Directory.CreateDirectory(Out);
        EditorSceneManager.OpenScene("Assets/Scenes/BartenderKoreanBar.unity");
        var sb = new StringBuilder();
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (t.name.StartsWith("loungeSofa") || t.name.StartsWith("chair") || t.name.StartsWith("stool"))
            {
                var b = Bounds(t.gameObject);
                sb.AppendLine($"MUEBLE {t.name} pos={t.position:F2} yaw={t.eulerAngles.y:F0} bounds min={b.min:F2} max={b.max:F2}");
            }
        }
        foreach (var s in Object.FindObjectsByType<BartenderSeat>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            sb.AppendLine($"ASIENTO pos={s.transform.position:F2} fwd={s.transform.forward:F2}");
        int i = 0;
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (!t.name.StartsWith("Cliente sentado")) continue;
            var anim = t.GetComponentInChildren<Animator>();
            if (anim != null) { anim.Rebind(); anim.SetBool("Sitting", true); anim.Play("Sit", 0, 0.3f); anim.Update(0f); anim.Update(0.1f); }
            var hips = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Hips) : null;
            var knee = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg) : null;
            sb.AppendLine($"SENTADO {t.name} root={t.position:F2} fwd={t.forward:F2} hips={(hips ? hips.position.ToString("F2") : "-")} knee={(knee ? knee.position.ToString("F2") : "-")}");
            // Render from the side and front.
            foreach (var (label, offset) in new[] { ("lado", t.right * 1.8f), ("frente", t.forward * 2.0f) })
            {
                var cam = new GameObject("C").AddComponent<Camera>();
                cam.transform.position = t.position + offset + Vector3.up * 0.9f;
                cam.transform.LookAt(t.position + Vector3.up * 0.6f);
                cam.fieldOfView = 55f;
                var rt = new RenderTexture(640, 480, 24);
                cam.targetTexture = rt; cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(640, 480, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 640, 480), 0, 0); tex.Apply();
                RenderTexture.active = null;
                File.WriteAllBytes(Path.Combine(Out, $"sit{i}_{label}.png"), tex.EncodeToPNG());
                Object.DestroyImmediate(cam.gameObject); rt.Release();
            }
            i++;
        }
        File.WriteAllText(Path.Combine(Out, "dump.txt"), sb.ToString());
        EditorApplication.Exit(0);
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
