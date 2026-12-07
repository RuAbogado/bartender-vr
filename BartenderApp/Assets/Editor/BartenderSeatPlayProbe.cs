using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>-executeMethod BartenderSeatPlayProbe.Run (batchmode, no -quit): plays the bar for a while and logs every
/// ambient patron's activity, root height and hips height (Logs/SeatProbe/play.txt) plus renders of sitters.</summary>
[InitializeOnLoad]
public static class BartenderSeatPlayProbe
{
    const string Out = "Logs/SeatProbe";
    static double start;
    static int samples;
    static StringBuilder sb = new StringBuilder();

    static BartenderSeatPlayProbe()
    {
        if (SessionState.GetBool("SeatPlayProbe", false)) EditorApplication.update += Tick;
    }

    public static void Run()
    {
        Directory.CreateDirectory(Out);
        EditorSettings.enterPlayModeOptionsEnabled = true;
        EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload | EnterPlayModeOptions.DisableSceneReload;
        EditorSceneManager.OpenScene("Assets/Scenes/BartenderKoreanBar.unity");
        SessionState.SetBool("SeatPlayProbe", true);
        start = EditorApplication.timeSinceStartup;
        EditorApplication.update += Tick;
        EditorApplication.isPlaying = true;
    }

    static void Tick()
    {
        if (!EditorApplication.isPlaying) { if (EditorApplication.timeSinceStartup - start > 120) Finish(); return; }
        double t = EditorApplication.timeSinceStartup - start;
        if (t > 8 + samples * 6 && samples < 15)
        {
            samples++;
            sb.AppendLine($"--- t={Time.time:F1}");
            int i = 0;
            foreach (var npc in Object.FindObjectsByType<BartenderAmbientNpc>(FindObjectsSortMode.None))
            {
                var anim = npc.GetComponentInChildren<Animator>();
                var hips = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Hips) : null;
                var st = anim != null ? anim.GetCurrentAnimatorStateInfo(0) : default;
                string state = anim == null ? "-" : st.IsName("Sit") ? "Sit" : st.IsName("Walk") ? "Walk" : st.IsName("Idle") ? "Idle" : st.shortNameHash.ToString();
                sb.AppendLine($"{npc.name} act={npc.Activity} anim={state} trans={(anim != null && anim.IsInTransition(0))} root={npc.transform.position:F2} hipsY={(hips ? hips.position.y.ToString("F2") : "-")}");
                if (npc.Activity == BartenderAmbientActivity.Sit && samples % 3 == 0) Render(npc.transform, $"play_s{samples}_{i++}.png");
            }
        }
        if (samples >= 15) Finish();
    }

    static void Render(Transform t, string file)
    {
        var cam = new GameObject("C").AddComponent<Camera>();
        cam.transform.position = t.position + t.right * 1.6f + t.forward * 0.6f + Vector3.up * 1.0f;
        cam.transform.LookAt(t.position + Vector3.up * 0.55f);
        cam.fieldOfView = 55f;
        var rt = new RenderTexture(480, 360, 24);
        cam.targetTexture = rt; cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(480, 360, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 480, 360), 0, 0); tex.Apply();
        RenderTexture.active = null;
        File.WriteAllBytes(Path.Combine(Out, file), tex.EncodeToPNG());
        Object.Destroy(cam.gameObject); rt.Release();
    }

    static void Finish()
    {
        File.WriteAllText(Path.Combine(Out, "play.txt"), sb.ToString());
        SessionState.SetBool("SeatPlayProbe", false);
        EditorApplication.update -= Tick;
        EditorApplication.Exit(0);
    }
}
