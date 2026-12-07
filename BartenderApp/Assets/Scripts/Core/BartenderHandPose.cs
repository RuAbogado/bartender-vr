using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Opens and closes a Meta XR hand mesh by bending its finger bones. Curl 0 = open hand, 1 = fist.
/// In VR the grip trigger drives it (squeeze to close, let go to open); on desktop the fists stay closed.
/// </summary>
[DisallowMultipleComponent]
public sealed class BartenderHandPose : MonoBehaviour
{
    static readonly string[] Fingers = { "Index", "Middle", "Ring", "Little" };
    // Degrees at full curl for each joint of the fingers, and of the thumb.
    const float Proximal = 75f, Intermediate = 85f, Distal = 60f;
    const float ThumbProximal = 15f, ThumbDistal = 20f;

    readonly List<(Transform bone, Quaternion open, float degrees, Vector3 axis)> joints = new List<(Transform, Quaternion, float, Vector3)>();
    float curl = -1f;

    public float Curl => curl;

    /// <summary>Finds the finger bones under `hand` (its rest pose is the open hand).</summary>
    public void Init(Transform hand)
    {
        joints.Clear();

        // First-person hand pack rig (Bone<Finger>Base/Mid/End): fingers fold towards the palm around -Y.
        if (FindDeep(hand, "BoneIndexBase") != null)
        {
            foreach (var finger in new[] { "Index", "Middle", "Ring", "Pinky" })
            {
                Add(hand, "Bone" + finger + "Base", Proximal, Vector3.down);
                Add(hand, "Bone" + finger + (finger == "Ring" ? "Middle" : "Mid"), Intermediate, Vector3.down);
                Add(hand, "Bone" + finger + (finger == "Middle" ? "BaseEnd" : "End"), Distal, Vector3.down);
            }
            // Thumb (Bone003 → 004 → 005): folds over the fingers around +Y.
            Add(hand, "Bone004", 45f, Vector3.up);
            Add(hand, "Bone005", 45f, Vector3.up);
            return;
        }

        foreach (var finger in Fingers)
        {
            Add(hand, "XRHand_" + finger + "Proximal", Proximal);
            Add(hand, "XRHand_" + finger + "Intermediate", Intermediate);
            Add(hand, "XRHand_" + finger + "Distal", Distal);
        }
        Add(hand, "XRHand_ThumbProximal", ThumbProximal);
        Add(hand, "XRHand_ThumbDistal", ThumbDistal);
    }

    void Add(Transform hand, string name, float degrees) => Add(hand, name, degrees, Vector3.left);

    void Add(Transform hand, string name, float degrees, Vector3 axis)
    {
        var bone = FindDeep(hand, name);
        if (bone != null) joints.Add((bone, bone.localRotation, degrees, axis));
    }

    /// <summary>0 = open, 1 = fist. Fingers bend around the bone's X axis (towards the palm).</summary>
    public void SetCurl(float value)
    {
        value = Mathf.Clamp01(value);
        if (Mathf.Abs(value - curl) < 0.005f) return;
        curl = value;
        foreach (var (bone, open, degrees, axis) in joints)
            bone.localRotation = open * Quaternion.AngleAxis(degrees * value, axis);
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
}
