using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Batch tool to inspect the first-person hand model: dumps its bone hierarchy and renders previews.
/// -executeMethod BartenderHandProbe.Run   (writes to Logs/HandProbe)
/// </summary>
public static class BartenderHandProbe
{
    const string Out = "Logs/HandProbe";

    public static void Run()
    {
        Directory.CreateDirectory(Out);
        var prefab = Resources.Load<GameObject>("Hands/FP/MaleHand");
        if (prefab == null) { Debug.LogError("HandProbe: no prefab"); EditorApplication.Exit(1); return; }

        var sb = new StringBuilder();
        var hand = Object.Instantiate(prefab);
        Dump(hand.transform, 0, sb);
        foreach (var r in hand.GetComponentsInChildren<Renderer>())
            sb.AppendLine($"renderer {r.name} {r.GetType().Name} bounds c={r.bounds.center} s={r.bounds.size} mats={r.sharedMaterials.Length}");
        File.WriteAllText(Path.Combine(Out, "hierarchy.txt"), sb.ToString());

        ApplyMaterial(hand);
        RenderView(hand, "rest");

        string[] fingers = { "Index", "Middle", "Ring", "Pinky" };
        foreach (var axis in new[] { Vector3.right, Vector3.up, Vector3.forward })
            foreach (var sign in new[] { 1f, -1f })
            {
                var copy = Object.Instantiate(prefab);
                ApplyMaterial(copy);
                foreach (var f in fingers)
                    foreach (var j in new[] { "Base", f == "Ring" ? "Middle" : "Mid" })
                    {
                        var bone = Find(copy.transform, "Bone" + f + j);
                        if (bone != null) bone.localRotation *= Quaternion.AngleAxis(sign * 60f, axis);
                    }
                hand.SetActive(false);
                RenderView(copy, $"curl_{(axis == Vector3.right ? "x" : axis == Vector3.up ? "y" : "z")}{(sign > 0 ? "+" : "-")}");
                Object.DestroyImmediate(copy);
                hand.SetActive(true);
            }
        Debug.Log("HandProbe: done");
        EditorApplication.Exit(0);
    }

    // -executeMethod BartenderHandProbe.FistView : player's-eye fists at several wrist rolls (fist_roll_<deg>.png).
    public static void FistView()
    {
        Directory.CreateDirectory(Out);
        var light = new GameObject("L").AddComponent<Light>();
        light.type = LightType.Directional; light.intensity = 1.2f;
        light.transform.rotation = Quaternion.Euler(35f, 20f, 0f);
        foreach (float roll in new[] { -30f, -55f, -75f, -95f })
        {
            var root = new GameObject("root").transform;
            var l = BartenderInventory.MakeFistForPreview(root, -1f, true);
            var r = BartenderInventory.MakeFistForPreview(root, 1f, true);
            l.localPosition = new Vector3(-0.24f, -0.26f, 0.50f);
            r.localPosition = new Vector3(0.24f, -0.26f, 0.50f);
            l.localRotation = Quaternion.Euler(-6f, 12f, -10f + roll);
            r.localRotation = Quaternion.Euler(-6f, -12f, 10f - roll);
            var cam = new GameObject("C").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.25f, 0.27f, 0.3f);
            cam.nearClipPlane = 0.03f; cam.fieldOfView = 75f;
            var rt = new RenderTexture(960, 450, 24);
            cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(960, 450, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 960, 450), 0, 0); tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(Out, $"fist_roll_{roll}.png"), tex.EncodeToPNG());
            Object.DestroyImmediate(cam.gameObject); rt.Release();
            Object.DestroyImmediate(root.gameObject);
        }
        EditorApplication.Exit(0);
    }

    // -executeMethod BartenderHandProbe.Beer : 4 views of Resources/Props/Cerveza.
    public static void Beer()
    {
        Directory.CreateDirectory(Out);
        var go = Object.Instantiate(Resources.Load<GameObject>("Props/Cerveza"));
        RenderView(go, "beer4");
        EditorApplication.Exit(0);
    }

    // -executeMethod BartenderHandProbe.Thumb: closed fist + thumb bent around each axis.
    public static void Thumb()
    {
        Directory.CreateDirectory(Out);
        var prefab = Resources.Load<GameObject>("Hands/FP/MaleHand");
        foreach (var axis in new[] { Vector3.right, Vector3.up, Vector3.forward })
            foreach (var sign in new[] { 1f, -1f })
            {
                var copy = Object.Instantiate(prefab);
                ApplyMaterial(copy);
                var pose = copy.AddComponent<BartenderHandPose>();
                pose.Init(copy.transform); pose.SetCurl(1f);
                foreach (var b in new[] { "Bone004", "Bone005" })
                {
                    var bone = Find(copy.transform, b);
                    bone.localRotation *= Quaternion.AngleAxis(sign * 45f, axis);
                }
                RenderView(copy, $"thumb_{(axis == Vector3.right ? "x" : axis == Vector3.up ? "y" : "z")}{(sign > 0 ? "+" : "-")}");
                Object.DestroyImmediate(copy);
            }
        EditorApplication.Exit(0);
    }

    // -executeMethod BartenderHandProbe.Compare: old (OpenXR) fists on top row, new textured fists below,
    // seen from the player's eye (camera behind, looking +Z), plus a side view.
    public static void Compare()
    {
        Directory.CreateDirectory(Out);
        var root = new GameObject("Preview root").transform;
        for (int row = 0; row < 2; row++)
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                var holder = new GameObject("holder").transform;
                holder.SetParent(root, false);
                holder.localPosition = new Vector3(side * 0.16f, row == 0 ? 0.16f : -0.16f, 0f);
                BartenderInventory.MakeFistForPreview(holder, side, row == 1);
            }

        var light = new GameObject("L").AddComponent<Light>();
        light.type = LightType.Directional; light.intensity = 1.2f;
        light.transform.rotation = Quaternion.Euler(35f, 20f, 0f);
        RenderFrom(new Vector3(0f, 0.12f, -0.75f), Vector3.zero, "compare_front.png");
        RenderFrom(new Vector3(0.9f, 0.1f, 0f), Vector3.zero, "compare_side.png");
        RenderFrom(new Vector3(0f, 0.25f, 0.7f), Vector3.zero, "compare_back.png");
        Debug.Log("HandProbe: compare done");
        EditorApplication.Exit(0);
    }

    static void RenderFrom(Vector3 pos, Vector3 target, string file)
    {
        var cam = new GameObject("C").AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.25f, 0.27f, 0.3f);
        cam.nearClipPlane = 0.01f; cam.fieldOfView = 50f;
        cam.transform.position = pos; cam.transform.LookAt(target);
        var rt = new RenderTexture(900, 900, 24);
        cam.targetTexture = rt; cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(900, 900, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 900, 900), 0, 0); tex.Apply();
        RenderTexture.active = null;
        File.WriteAllBytes(Path.Combine(Out, file), tex.EncodeToPNG());
        Object.DestroyImmediate(cam.gameObject); rt.Release();
    }

    static void Dump(Transform t, int depth, StringBuilder sb)
    {
        sb.AppendLine($"{new string(' ', depth * 2)}{t.name}  lp={t.localPosition:F3} le={t.localEulerAngles:F0} wp={t.position:F3} right={t.right:F2} up={t.up:F2} fwd={t.forward:F2}");
        foreach (Transform c in t) Dump(c, depth + 1, sb);
    }

    static Transform Find(Transform t, string name)
    {
        if (t.name == name) return t;
        foreach (Transform c in t) { var f = Find(c, name); if (f != null) return f; }
        return null;
    }

    static void ApplyMaterial(GameObject go)
    {
        var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        mat.SetTexture("_BaseMap", Resources.Load<Texture2D>("Hands/FP/HandArmDiff"));
        foreach (var r in go.GetComponentsInChildren<Renderer>()) r.sharedMaterial = mat;
    }

    static void RenderView(GameObject go, string name)
    {
        var bounds = new Bounds(go.transform.position, Vector3.zero);
        foreach (var r in go.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(r.bounds);
        var camGo = new GameObject("ProbeCam");
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.25f, 0.27f, 0.3f);
        float size = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
        cam.nearClipPlane = size * 0.01f; cam.farClipPlane = size * 20f;
        var lightGo = new GameObject("ProbeLight");
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional; light.intensity = 1.3f;
        lightGo.transform.rotation = Quaternion.Euler(40f, -30f, 0f);

        var rt = new RenderTexture(512, 512, 24);
        var tex = new Texture2D(1024, 1024, TextureFormat.RGB24, false);
        // Four views: front, side, top, iso — tiled 2x2.
        Vector3[] dirs = { Vector3.back, Vector3.right, Vector3.up + Vector3.back * 0.01f, new Vector3(1f, 1f, -1f) };
        for (int i = 0; i < 4; i++)
        {
            cam.transform.position = bounds.center + dirs[i].normalized * size * 1.8f;
            cam.transform.LookAt(bounds.center);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, 512, 512), (i % 2) * 512, (1 - i / 2) * 512);
        }
        tex.Apply();
        RenderTexture.active = null;
        File.WriteAllBytes(Path.Combine(Out, name + ".png"), tex.EncodeToPNG());
        Object.DestroyImmediate(camGo); Object.DestroyImmediate(lightGo);
        rt.Release();
    }

    // -executeMethod BartenderHandProbe.AimView : in-game fists with sleeves, old pose vs forearm-aimed pose (aim_old/aim_new.png).
    public static void AimView()
    {
        Directory.CreateDirectory(Out);
        var light = new GameObject("L").AddComponent<Light>();
        light.type = LightType.Directional; light.intensity = 1.2f;
        light.transform.rotation = Quaternion.Euler(35f, 20f, 0f);
        Vector3 posL = new Vector3(-0.23f, -0.23f, 0.50f), posR = new Vector3(0.23f, -0.23f, 0.50f);
        Vector3 elL = new Vector3(-0.34f, -0.60f, -0.18f), elR = new Vector3(0.34f, -0.60f, -0.18f);
        foreach (var mode in new[] { "old", "new" })
        {
            var root = new GameObject("root").transform;
            var l = BartenderInventory.MakeFistForPreview(root, -1f, true);
            var r = BartenderInventory.MakeFistForPreview(root, 1f, true);
            l.localPosition = posL; r.localPosition = posR;
            if (mode == "old")
            {
                l.localRotation = Quaternion.Euler(-10f, 12f, -60f);
                r.localRotation = Quaternion.Euler(-10f, -12f, 60f);
            }
            else
            {
                l.localRotation = Quaternion.LookRotation(posL - elL, Vector3.up) * Quaternion.Euler(0f, 0f, -35f);
                r.localRotation = Quaternion.LookRotation(posR - elR, Vector3.up) * Quaternion.Euler(0f, 0f, 35f);
            }
            Sleeve(root, l, elL); Sleeve(root, r, elR);
            var cam = new GameObject("C").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.55f, 0.55f, 0.6f);
            cam.nearClipPlane = 0.03f; cam.fieldOfView = 75f;
            var rt = new RenderTexture(960, 600, 24);
            cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(960, 600, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 960, 600), 0, 0); tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(Out, $"aim_{mode}.png"), tex.EncodeToPNG());
            Object.DestroyImmediate(cam.gameObject); rt.Release();
            Object.DestroyImmediate(root.gameObject);
        }
        EditorApplication.Exit(0);
    }

    static void Sleeve(Transform root, Transform hand, Vector3 elbow)
    {
        var bone = GameObject.CreatePrimitive(PrimitiveType.Cylinder).transform;
        bone.SetParent(root, false);
        bone.GetComponent<Renderer>().sharedMaterial.color = new Color(0.08f, 0.08f, 0.1f);
        Vector3 wrist = hand.TransformPoint(new Vector3(0f, 0f, -0.09f));
        Vector3 along = elbow - wrist; float len = along.magnitude;
        bone.position = wrist + along * 0.5f;
        bone.rotation = Quaternion.FromToRotation(Vector3.up, along / len);
        bone.localScale = new Vector3(0.085f, len * 0.5f, 0.085f);
    }
}
