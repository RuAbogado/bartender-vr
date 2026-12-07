using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

public enum BartenderTool { Fists, Mop, Bat }

[Serializable]
public struct BartenderToolInfo
{
    public string name;
    public int damage;        // health removed from a customer per hit
    public float reach;       // desktop: how far from the eyes the tool can hit (metres)
    public float radius;      // size of the strike area
    public float cooldown;    // seconds between swings
    public float minSpeed;    // VR: how fast the hand has to move for a swing to count (m/s)

    public BartenderToolInfo(string name, int damage, float reach, float radius, float cooldown, float minSpeed)
    {
        this.name = name; this.damage = damage; this.reach = reach; this.radius = radius; this.cooldown = cooldown; this.minSpeed = minSpeed;
    }
}

/// <summary>
/// Mini inventory: boxing gloves, mop and bat. Keys 1-2-3 / mouse wheel on desktop, B on the right VR controller.
/// The equipped tool is shown in the player's hands (in front of the camera on desktop, on the right controller in VR)
/// and animates when you swing it.
/// </summary>
[DisallowMultipleComponent]
public sealed class BartenderInventory : MonoBehaviour
{
    public static BartenderInventory Instance { get; private set; }

    // Fists reach across the counter only if you step up to it; the bat and mop reach customers from where you stand.
    public static readonly BartenderToolInfo[] Tools =
    {
        new BartenderToolInfo("Puños",     1, 1.5f, 0.18f, 0.35f, 1.8f),
        new BartenderToolInfo("Trapeador", 1, 2.1f, 0.22f, 0.50f, 1.4f),
        new BartenderToolInfo("Bate",      2, 2.4f, 0.20f, 0.65f, 2.2f),
    };

    public BartenderTool Current { get; private set; } = BartenderTool.Fists;
    public BartenderToolInfo Info => Tools[(int)Current];
    public event Action<BartenderTool> Changed;

    readonly GameObject[] models = new GameObject[3];
    readonly Transform[] tips = new Transform[3];
    Transform root;
    // Hands and forearms (bare skin): one pair per tool, the forearms are stretched to an off-screen elbow each frame.
    readonly Transform[] handRight = new Transform[3];
    readonly Transform[] handLeft = new Transform[3];
    Transform fistLeft, fistRight, forearmRight, forearmLeft;
    static readonly Vector3 ElbowRight = new Vector3(0.34f, -0.60f, -0.18f);   // camera space
    static readonly Vector3 ElbowLeft = new Vector3(-0.34f, -0.60f, -0.18f);
    static readonly Color Skin = new Color(0.60f, 0.40f, 0.30f);
    static Material skinMaterial;
    Transform anchor;
    bool anchorIsCamera;
    bool secondaryWasDown;
    float nextAnchorCheck, nextScroll;
    float swingT = -1f, swingDuration = 0.3f;
    Vector3 scrubPoint;
    float scrubUntil;
    static Material sleeveMaterial;
    bool jabRight;

    // Resting poses (camera space, desktop): tool pivot position and rotation.
    static readonly Vector3 BatPos = new Vector3(0.30f, -0.30f, 0.45f);
    static readonly Quaternion BatRot = Quaternion.Euler(25f, 0f, 12f);
    static readonly Vector3 MopPos = new Vector3(0.26f, -0.28f, 0.62f);
    static readonly Quaternion MopRot = Quaternion.Euler(-62f, -6f, 4f);
    const float MopHeadDistance = 1.10f;   // from the tool pivot down the handle to the head

    void Awake()
    {
        Instance = this;
        BuildModels();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Start() => Select(BartenderTool.Fists);

    public void Select(BartenderTool tool)
    {
        Current = tool;
        for (int i = 0; i < models.Length; i++)
            if (models[i] != null) models[i].SetActive(i == (int)tool);
        swingT = -1f;
        Changed?.Invoke(tool);
    }

    public void Next() => Select((BartenderTool)(((int)Current + 1) % Tools.Length));
    public void Previous() => Select((BartenderTool)(((int)Current + Tools.Length - 1) % Tools.Length));

    void Update()
    {
        var game = BartenderGameManager.Instance;
        if (game != null && game.State != BartenderGameState.Playing) return;

        var keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.digit1Key.wasPressedThisFrame) Select(BartenderTool.Fists);
            if (keyboard.digit2Key.wasPressedThisFrame) Select(BartenderTool.Mop);
            if (keyboard.digit3Key.wasPressedThisFrame) Select(BartenderTool.Bat);
        }
        var mouse = Mouse.current;
        if (mouse != null && Time.unscaledTime >= nextScroll)
        {
            // Trackpads fire a stream of tiny scroll events: take one tool step at most every 0.3 s.
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.5f)
            {
                nextScroll = Time.unscaledTime + 0.3f;
                if (scroll > 0f) Next(); else Previous();
            }
        }

        var device = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        bool down = device.isValid && device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.secondaryButton, out bool b) && b;
        if (down && !secondaryWasDown) Next();
        secondaryWasDown = down;

        // VR: squeeze the grip to close the hand, let go to open it.
        if (!anchorIsCamera && anchor != null)
        {
            SetHandCurl(fistRight, GripValue(device));
            SetHandCurl(fistLeft, GripValue(InputDevices.GetDeviceAtXRNode(XRNode.LeftHand)));
        }
    }

    void LateUpdate()
    {
        if (Time.unscaledTime >= nextAnchorCheck)
        {
            nextAnchorCheck = Time.unscaledTime + 0.5f;
            RefreshAnchor();
        }
        if (root != null && anchorIsCamera) ApplyDesktopPose();
    }

    /// <summary>Desktop preview: play the swing animation of the equipped tool.</summary>
    public void PlaySwing()
    {
        swingT = 0f;
        jabRight = !jabRight;
        swingDuration = Current == BartenderTool.Fists ? 0.26f : Current == BartenderTool.Mop ? 0.42f : 0.46f;
    }

    static float GripValue(UnityEngine.XR.InputDevice device) =>
        device.isValid && device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.grip, out float g) ? g : 0f;

    static void SetHandCurl(Transform hand, float curl)
    {
        var pose = hand != null ? hand.GetComponent<BartenderHandPose>() : null;
        if (pose != null) pose.SetCurl(Mathf.Lerp(0.08f, 1f, curl));   // a relaxed, slightly bent open hand
    }

    /// <summary>Desktop: scrub the floor at `floorPoint` this frame (the mop head is put on it and rubs side to side).</summary>
    public void ScrubAt(Vector3 floorPoint)
    {
        scrubPoint = floorPoint;
        scrubUntil = Time.time + 0.12f;
    }

    /// <summary>World position that does the hitting (the tip of the bat / mop, or just in front of the fist).</summary>
    public Vector3 StrikePoint(Transform hand)
    {
        var tip = tips[(int)Current];
        if (tip != null && tip.gameObject.activeInHierarchy) return tip.position;
        return hand.position + hand.forward * 0.1f;
    }

    // ---- Poses and animation --------------------------------------------------------------

    void ApplyDesktopPose()
    {
        float t = 0f;
        bool swinging = swingT >= 0f;
        if (swinging)
        {
            swingT += Time.unscaledDeltaTime / swingDuration;
            if (swingT >= 1f) { swingT = -1f; swinging = false; }
            else t = swingT;
        }
        float arc = Mathf.Sin(t * Mathf.PI);
        ApplyToolPose(t, swinging, arc);
        StretchForearms();
    }

    void ApplyToolPose(float t, bool swinging, float arc)
    {
        switch (Current)
        {
            case BartenderTool.Fists:
            {
                root.localPosition = Vector3.zero;
                root.localRotation = Quaternion.identity;
                Vector3 left = new Vector3(-0.24f, -0.26f, 0.50f);
                Vector3 right = new Vector3(0.24f, -0.26f, 0.50f);
                // The glove that throws the punch goes forward and in towards the middle, then comes back.
                if (swinging && !jabRight) left += new Vector3(0.14f, 0.09f, 0.60f) * arc;
                if (swinging && jabRight) right += new Vector3(-0.14f, 0.09f, 0.60f) * arc;
                fistLeft.localPosition = left;
                fistRight.localPosition = right;
                fistLeft.localRotation = Quaternion.Euler(-6f, 12f, -10f);
                fistRight.localRotation = Quaternion.Euler(-6f, -12f, 10f);
                break;
            }
            case BartenderTool.Mop when Time.time < scrubUntil && anchor != null:
            {
                // Scrubbing: the head lies on the floor at the puddle and rubs from side to side; the handle runs up to
                // the hands in front of the camera.
                Vector3 side = Vector3.ProjectOnPlane(anchor.right, Vector3.up).normalized;
                Vector3 head = scrubPoint + side * (Mathf.Sin(Time.time * 9f) * 0.22f) + Vector3.up * 0.06f;
                Vector3 grip = anchor.TransformPoint(new Vector3(0.14f, -0.30f, 0.40f));
                Vector3 along = (head - grip).normalized;               // the handle's local -Y
                Vector3 facing = Vector3.ProjectOnPlane(anchor.forward, along);
                if (facing.sqrMagnitude < 0.001f) facing = Vector3.ProjectOnPlane(Vector3.forward, along);
                root.rotation = Quaternion.LookRotation(facing.normalized, -along);
                root.position = head - along * MopHeadDistance;
                break;
            }
            case BartenderTool.Mop:
            {
                // A sweep from side to side with a little push forward.
                float yaw = Mathf.Sin(t * Mathf.PI * 2f) * 34f;
                root.localRotation = Quaternion.AngleAxis(yaw, Vector3.up) * MopRot;
                root.localPosition = MopPos + new Vector3(0f, 0f, 0.14f * arc);
                break;
            }
            default:   // Bat: wind up, chop down, recover
            {
                float angle;
                if (t < 0.25f) angle = Mathf.Lerp(0f, -35f, t / 0.25f);
                else if (t < 0.55f) angle = Mathf.Lerp(-35f, 80f, Mathf.SmoothStep(0f, 1f, (t - 0.25f) / 0.30f));
                else angle = Mathf.Lerp(80f, 0f, Mathf.SmoothStep(0f, 1f, (t - 0.55f) / 0.45f));
                root.localRotation = Quaternion.AngleAxis(angle, Vector3.right) * BatRot;
                root.localPosition = BatPos + new Vector3(0f, 0f, 0.16f * arc);
                break;
            }
        }
    }

    void RefreshAnchor()
    {
        Transform target = null;
        foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (t.name == "XR Controller Right" && t.gameObject.activeInHierarchy) { target = t; break; }
        bool useCamera = false;
        if (target == null && Camera.main != null) { target = Camera.main.transform; useCamera = true; }
        if (target == null) return;
        if (target == anchor)
        {
            if (!anchorIsCamera)
            {
                AlignDirectGrab(anchor);
                var left = FindControllerAnchor("XR Controller Left");
                if (left != null) AlignDirectGrab(left);
            }
            return;
        }

        anchor = target;
        anchorIsCamera = useCamera;
        root.SetParent(anchor, false);
        root.localPosition = Vector3.zero;
        root.localRotation = Quaternion.identity;
        // VR: each controller is a hand (no forearms); the left hand lives on the left controller, the tools on the right.
        forearmRight.gameObject.SetActive(useCamera);
        forearmLeft.gameObject.SetActive(useCamera);
        for (int i = 1; i < handLeft.Length; i++) if (handLeft[i] != null) handLeft[i].gameObject.SetActive(useCamera);
        if (!useCamera)
        {
            // XRI's default attach point is at the controller origin (the wrist in our hand mesh).
            // Move the direct interactor's attach to the visible palm on BOTH controllers.
            AlignDirectGrab(anchor);
            fistRight.localPosition = new Vector3(0f, 0f, 0.1f);
            fistRight.localRotation = Quaternion.identity;
            Transform leftAnchor = FindControllerAnchor("XR Controller Left");
            if (leftAnchor != null)
            {
                AlignDirectGrab(leftAnchor);
                fistLeft.SetParent(leftAnchor, false);
                fistLeft.localPosition = new Vector3(0f, 0f, 0.1f);
                fistLeft.localRotation = Quaternion.identity;
                fistLeft.gameObject.SetActive(true);
            }
            // Held like in real life: the bat leans forward from the fist, the mop hangs from it.
            models[2].transform.localRotation = Quaternion.Euler(60f, 0f, 0f);
            models[1].transform.localRotation = Quaternion.identity;
        }
        else
        {
            models[2].transform.localRotation = Quaternion.identity;
            models[1].transform.localRotation = Quaternion.identity;
        }
    }

    static void AlignDirectGrab(Transform controller)
    {
        // The visible hand anchor is an EMPTY child of the tracked controller. XRI's NearFarInteractor
        // lives on a sibling below its parent, so searching children of this anchor never found it.
        var trackedController = controller.parent;
        if (trackedController == null) return;
        var nearFar = trackedController.GetComponentInChildren<UnityEngine.XR.Interaction.Toolkit.Interactors.NearFarInteractor>(true);
        var direct = trackedController.GetComponentInChildren<UnityEngine.XR.Interaction.Toolkit.Interactors.XRDirectInteractor>(true);
        var palm = controller.Find("Bartender Palm Attach");
        if (palm == null)
        {
            palm = new GameObject("Bartender Palm Attach").transform;
            palm.SetParent(controller, false);
        }
        palm.localPosition = new Vector3(0f, 0f, 0.10f);
        palm.localRotation = Quaternion.identity;
        if (nearFar != null)
        {
            nearFar.attachTransform = palm;
            nearFar.enableNearCasting = true;
            nearFar.enableFarCasting = false;
            if (nearFar.nearInteractionCaster != null)
                nearFar.nearInteractionCaster.castOrigin = palm;
        }
        if (direct != null) direct.attachTransform = palm;
    }

    static Transform FindControllerAnchor(string name)
    {
        foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (t.name == name && t.gameObject.activeInHierarchy) return t;
        return null;
    }

    // ---- Models ---------------------------------------------------------------------------

    void BuildModels()
    {
        root = new GameObject("Herramienta en mano").transform;
        root.SetParent(transform, false);

        forearmRight = MakeForearm("Antebrazo derecho");
        forearmLeft = MakeForearm("Antebrazo izquierdo");

        // Bare fists.
        var fists = new GameObject("Puños");
        fists.transform.SetParent(root, false);
        fistLeft = MakeFist(fists.transform, "Puño izquierdo", -1f);
        fistRight = MakeFist(fists.transform, "Puño derecho", 1f);
        models[0] = fists;
        handLeft[0] = fistLeft;
        handRight[0] = fistRight;

        // Mop: handle along local Y; both hands grip the shaft, the head hangs at the lower end.
        var mop = new GameObject("Trapeador");
        mop.transform.SetParent(root, false);
        Piece(mop.transform, PrimitiveType.Cylinder, new Vector3(0f, -0.35f, 0f), new Vector3(0.04f, 0.72f, 0.04f), new Color(0.62f, 0.42f, 0.22f));
        Piece(mop.transform, PrimitiveType.Cube, new Vector3(0f, -1.02f, 0f), new Vector3(0.24f, 0.05f, 0.14f), new Color(0.2f, 0.45f, 0.75f));   // blue holder
        var head = Piece(mop.transform, PrimitiveType.Cube, new Vector3(0f, -1.10f, 0f), new Vector3(0.30f, 0.10f, 0.20f), new Color(0.88f, 0.88f, 0.82f));
        var mopLogic = mop.AddComponent<BartenderMop>();
        mopLogic.Configure(head);
        handRight[1] = Grip(mop.transform, "Mano derecha", 1f, new Vector3(0f, -0.04f, 0f));
        handLeft[1] = Grip(mop.transform, "Mano izquierda", -1f, new Vector3(0f, -0.42f, 0f));
        models[1] = mop;
        tips[1] = head;

        // Bat: handle and barrel along local Y, two hands stacked on the handle.
        var bat = new GameObject("Bate");
        bat.transform.SetParent(root, false);
        Piece(bat.transform, PrimitiveType.Cylinder, new Vector3(0f, 0.15f, 0f), new Vector3(0.045f, 0.16f, 0.045f), new Color(0.35f, 0.22f, 0.1f));
        Piece(bat.transform, PrimitiveType.Sphere, new Vector3(0f, -0.01f, 0f), new Vector3(0.07f, 0.05f, 0.07f), new Color(0.35f, 0.22f, 0.1f));
        Piece(bat.transform, PrimitiveType.Cylinder, new Vector3(0f, 0.55f, 0f), new Vector3(0.10f, 0.26f, 0.10f), new Color(0.78f, 0.55f, 0.28f));
        Piece(bat.transform, PrimitiveType.Sphere, new Vector3(0f, 0.81f, 0f), new Vector3(0.10f, 0.07f, 0.10f), new Color(0.78f, 0.55f, 0.28f));
        var batTip = new GameObject("Punta").transform;
        batTip.SetParent(bat.transform, false);
        batTip.localPosition = new Vector3(0f, 0.8f, 0f);
        handRight[2] = Grip(bat.transform, "Mano derecha", 1f, new Vector3(0f, 0.19f, 0f));
        handLeft[2] = Grip(bat.transform, "Mano izquierda", -1f, new Vector3(0f, 0.07f, 0f));
        models[2] = bat;
        tips[2] = batTip;

        foreach (var m in models) if (m != null) m.SetActive(false);
    }

    // A fist wrapped around a handle that runs along the parent's Y axis.
    static Transform Grip(Transform tool, string name, float side, Vector3 position)
    {
        var fist = MakeFist(tool, name, side);
        fist.localPosition = position;
        fist.localRotation = Quaternion.Euler(0f, 0f, 90f);   // the knuckle row (fist X axis) lies along the handle
        return fist;
    }

    static readonly string[] FingerNames = { "Index", "Middle", "Ring", "Little" };

    /// <summary>A closed hand: the Meta XR hand mesh with its finger bones curled into a fist (falls back to simple shapes if the asset is missing).</summary>
    static Transform MakeFist(Transform parent, string name, float side)
    {
        var prefab = Resources.Load<GameObject>(side > 0f ? "Hands/OpenXRRightHand" : "Hands/OpenXRLeftHand");
        if (prefab == null) return MakeFistPrimitive(parent, name, side);

        var fist = new GameObject(name).transform;
        fist.SetParent(parent, false);
        var hand = Instantiate(prefab, fist, false).transform;
        hand.localRotation = Quaternion.Euler(0f, 180f, 0f);   // rest pose points the fingers along -Z; the fist frame wants +Z

        foreach (var r in hand.GetComponentsInChildren<Renderer>())
        {
            r.sharedMaterial = SkinMaterial();
            if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;
        }
        foreach (var c in hand.GetComponentsInChildren<Collider>()) Destroy(c);

        // Fingers bend by curl (0 open … 1 fist): closed on desktop, driven by the grip in VR.
        var pose = fist.gameObject.AddComponent<BartenderHandPose>();
        pose.Init(hand);
        pose.SetCurl(1f);

        // Put the wrist where the forearm ends (a little behind the fist's centre).
        var wrist = FindDeep(hand, "XRHand_Wrist");
        if (wrist != null) hand.position += fist.TransformPoint(new Vector3(0f, 0f, -0.09f)) - wrist.position;
        return fist;
    }

    static void Curl(Transform hand, string bone, float degrees)
    {
        var t = FindDeep(hand, bone);
        if (t != null) t.localRotation *= Quaternion.AngleAxis(-degrees, Vector3.right);
    }

    static Transform FindDeep(Transform t, string name)
    {
        if (t.name == name) return t;
        foreach (Transform c in t)
        {
            var found = FindDeep(c, name);
            if (found != null) return found;
        }
        return null;
    }

    static Material SkinMaterial()
    {
        if (skinMaterial == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            skinMaterial = new Material(shader) { color = Skin };
            if (skinMaterial.HasProperty("_BaseColor")) skinMaterial.SetColor("_BaseColor", Skin);
            if (skinMaterial.HasProperty("_Smoothness")) skinMaterial.SetFloat("_Smoothness", 0.1f);
        }
        return skinMaterial;
    }

    /// <summary>Fallback closed hand made of simple shapes: back of the hand, four curled fingers with knuckles, a thumb and a wrist.</summary>
    static Transform MakeFistPrimitive(Transform parent, string name, float side)
    {
        var fist = new GameObject(name).transform;
        fist.SetParent(parent, false);
        // Knuckles point along +Z, the back of the hand faces +Y, the thumb sits on the inner side.
        Skinned(fist, PrimitiveType.Sphere, new Vector3(0f, 0.00f, -0.01f), new Vector3(0.095f, 0.055f, 0.105f));          // back of the hand
        for (int f = 0; f < 4; f++)
        {
            float x = (f - 1.5f) * 0.024f;
            Skinned(fist, PrimitiveType.Sphere, new Vector3(x, 0.012f, 0.050f), new Vector3(0.027f, 0.027f, 0.030f));       // knuckle
            Skinned(fist, PrimitiveType.Sphere, new Vector3(x, -0.018f, 0.058f), new Vector3(0.025f, 0.034f, 0.026f));      // curled finger
        }
        var thumb = Skinned(fist, PrimitiveType.Sphere, new Vector3(-0.028f * side, -0.030f, 0.048f), new Vector3(0.036f, 0.026f, 0.062f));
        thumb.localRotation = Quaternion.Euler(0f, 18f * side, 0f);                                                        // thumb over the fingers
        var wrist = Skinned(fist, PrimitiveType.Cylinder, new Vector3(0f, -0.002f, -0.075f), new Vector3(0.062f, 0.04f, 0.062f));
        wrist.localRotation = Quaternion.Euler(90f, 0f, 0f);
        return fist;
    }

    static Transform Skinned(Transform parent, PrimitiveType type, Vector3 localPos, Vector3 scale)
    {
        var go = GameObject.CreatePrimitive(type);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = scale;
        var collider = go.GetComponent<Collider>();
        if (collider != null) Destroy(collider);
        go.GetComponent<Renderer>().sharedMaterial = SkinMaterial();
        return go.transform;
    }

    Transform MakeForearm(string name)
    {
        // A shirt sleeve over the forearm (looks better than a bare tube of skin).
        var bone = Skinned(root, PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.085f, 0.25f, 0.085f));
        bone.name = name;
        if (sleeveMaterial == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var color = new Color(0.13f, 0.15f, 0.22f);
            sleeveMaterial = new Material(shader) { color = color };
            if (sleeveMaterial.HasProperty("_BaseColor")) sleeveMaterial.SetColor("_BaseColor", color);
            if (sleeveMaterial.HasProperty("_Smoothness")) sleeveMaterial.SetFloat("_Smoothness", 0.05f);
        }
        bone.GetComponent<Renderer>().sharedMaterial = sleeveMaterial;
        return bone;
    }

    // Stretches each forearm from the wrist to an elbow that stays off-screen at the bottom of the view.
    void StretchForearms()
    {
        if (anchor == null) return;
        Stretch(forearmRight, handRight[(int)Current], ElbowRight);
        Stretch(forearmLeft, handLeft[(int)Current], ElbowLeft);
    }

    void Stretch(Transform bone, Transform hand, Vector3 elbowCameraSpace)
    {
        if (bone == null || hand == null || !hand.gameObject.activeInHierarchy) { if (bone != null) bone.gameObject.SetActive(false); return; }
        bone.gameObject.SetActive(true);
        // The wrist sits a little behind the fist's centre (fist -Z); the forearm runs from there to the elbow.
        Vector3 wrist = hand.TransformPoint(new Vector3(0f, 0f, -0.09f));
        Vector3 elbow = anchor.TransformPoint(elbowCameraSpace);
        Vector3 along = elbow - wrist;
        float length = along.magnitude;
        if (length < 0.01f) return;
        bone.position = wrist + along * 0.5f;
        bone.rotation = Quaternion.FromToRotation(Vector3.up, along / length);
        bone.localScale = new Vector3(0.085f, length * 0.5f, 0.085f);
    }

    static Transform Piece(Transform parent, PrimitiveType type, Vector3 localPos, Vector3 scale, Color color)
    {
        var go = GameObject.CreatePrimitive(type);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = scale;
        var collider = go.GetComponent<Collider>();
        if (collider != null) Destroy(collider);
        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var mat = new Material(shader) { color = color };
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.45f);
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go.transform;
    }
}
