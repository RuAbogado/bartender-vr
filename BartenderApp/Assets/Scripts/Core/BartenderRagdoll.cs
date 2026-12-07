using System.Collections.Generic;
using UnityEngine;

/// <summary>Marks a body part of a ragdolled customer so the player can kick it or grab it (arm, leg, ...).</summary>
[DisallowMultipleComponent]
public sealed class BartenderRagdollBone : MonoBehaviour
{
    public static readonly List<BartenderRagdollBone> All = new List<BartenderRagdollBone>();
    public BartenderRagdoll Owner { get; set; }
    public Rigidbody Body { get; set; }

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);
}

/// <summary>
/// Turns a humanoid customer into a limp rag doll when knocked out: capsule colliders, rigidbodies and joints are
/// built on the bones at that moment (no wizard needed), and removed again when the customer gets back up.
/// </summary>
[DisallowMultipleComponent]
public sealed class BartenderRagdoll : MonoBehaviour
{
    struct Part
    {
        public HumanBodyBones bone;
        public HumanBodyBones? child;       // the bone this capsule points towards (null = use a short stub)
        public HumanBodyBones? parent;      // joint partner (null = root body)
        public float radius, mass, twist, swing;
        public Part(HumanBodyBones bone, HumanBodyBones? child, HumanBodyBones? parent, float radius, float mass, float twist, float swing)
        { this.bone = bone; this.child = child; this.parent = parent; this.radius = radius; this.mass = mass; this.twist = twist; this.swing = swing; }
    }

    // A simple but sturdy humanoid layout.
    static readonly Part[] Parts =
    {
        new Part(HumanBodyBones.Hips,          HumanBodyBones.Spine,         null,                         0.14f, 14f,  0f,  0f),
        new Part(HumanBodyBones.Spine,         HumanBodyBones.Chest,         HumanBodyBones.Hips,          0.13f, 8f,  25f, 30f),
        new Part(HumanBodyBones.Chest,         HumanBodyBones.Neck,          HumanBodyBones.Spine,         0.15f, 10f, 25f, 30f),
        new Part(HumanBodyBones.Head,          null,                         HumanBodyBones.Chest,         0.10f, 5f,  30f, 40f),
        new Part(HumanBodyBones.LeftUpperArm,  HumanBodyBones.LeftLowerArm,  HumanBodyBones.Chest,         0.055f, 2.5f, 40f, 70f),
        new Part(HumanBodyBones.LeftLowerArm,  HumanBodyBones.LeftHand,      HumanBodyBones.LeftUpperArm,  0.045f, 1.5f, 10f, 80f),
        new Part(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.Chest,         0.055f, 2.5f, 40f, 70f),
        new Part(HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,     HumanBodyBones.RightUpperArm, 0.045f, 1.5f, 10f, 80f),
        new Part(HumanBodyBones.LeftUpperLeg,  HumanBodyBones.LeftLowerLeg,  HumanBodyBones.Hips,          0.085f, 7f, 30f, 50f),
        new Part(HumanBodyBones.LeftLowerLeg,  HumanBodyBones.LeftFoot,      HumanBodyBones.LeftUpperLeg,  0.065f, 4f, 10f, 80f),
        new Part(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.Hips,          0.085f, 7f, 30f, 50f),
        new Part(HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot,     HumanBodyBones.RightUpperLeg, 0.065f, 4f, 10f, 80f),
    };

    Animator animator;
    readonly List<Rigidbody> bodies = new List<Rigidbody>();
    readonly List<Component> built = new List<Component>();   // colliders, joints, bodies, markers we added
    Transform hips;

    public bool IsActive { get; private set; }
    public int BodyCount => bodies.Count;
    /// <summary>World position of the pelvis while ragdolled.</summary>
    public Vector3 HipsPosition => hips != null ? hips.position : transform.position;

    /// <summary>Goes limp. `impulse` (m/s) is the shove from the blow that knocked the customer out.</summary>
    public void Activate(Vector3 impulse)
    {
        if (IsActive) return;
        animator = GetComponentInChildren<Animator>();
        if (animator == null || !animator.isHuman) return;
        hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        if (hips == null) return;

        var byBone = new Dictionary<HumanBodyBones, Rigidbody>();
        foreach (var part in Parts)
        {
            var tr = animator.GetBoneTransform(part.bone);
            if (tr == null) continue;
            var body = BuildBody(tr, part, byBone);
            if (body != null) byBone[part.bone] = body;
        }

        animator.enabled = false;
        IsActive = true;
        foreach (var body in bodies)
        {
            body.isKinematic = false;
            body.linearVelocity = impulse;
        }
        if (byBone.TryGetValue(HumanBodyBones.Chest, out var chest)) chest.AddForce(impulse * 1.5f, ForceMode.VelocityChange);
        if (byBone.TryGetValue(HumanBodyBones.Head, out var head)) head.AddTorque(Random.onUnitSphere * 2f, ForceMode.VelocityChange);
    }

    /// <summary>Puts the character back under animation control, standing where the body ended up.</summary>
    public void Deactivate()
    {
        if (!IsActive) return;
        IsActive = false;

        // The root follows the pelvis (on the floor), facing the way the body is pointing.
        Vector3 pelvis = HipsPosition;
        Vector3 facing = Vector3.ProjectOnPlane(hips.up, Vector3.up);        // the spine points along the pelvis' local up when lying
        if (facing.sqrMagnitude < 0.01f) facing = Vector3.ProjectOnPlane(hips.forward, Vector3.up);
        if (facing.sqrMagnitude < 0.01f) facing = transform.forward;

        // Joints depend on their Rigidbody, so they have to go first (and immediately).
        foreach (var c in built) if (c is CharacterJoint) DestroyImmediate(c);
        foreach (var c in built) if (c != null && !(c is CharacterJoint)) Destroy(c);
        built.Clear();
        bodies.Clear();

        transform.position = new Vector3(pelvis.x, transform.position.y, pelvis.z);
        transform.rotation = Quaternion.LookRotation(facing.normalized, Vector3.up);
        if (animator != null) animator.enabled = true;
    }

    // ---- Construction ---------------------------------------------------------------------

    Rigidbody BuildBody(Transform bone, Part part, Dictionary<HumanBodyBones, Rigidbody> byBone)
    {
        // Capsule along the bone towards its child (or a short stub for the head).
        Vector3 localEnd;
        if (part.child.HasValue && animator.GetBoneTransform(part.child.Value) != null)
            localEnd = bone.InverseTransformPoint(animator.GetBoneTransform(part.child.Value).position);
        else
            localEnd = bone.InverseTransformDirection(Vector3.up) * 0.20f;

        float scale = Mathf.Max(0.0001f, Mathf.Abs(bone.lossyScale.x));
        float radius = part.radius / scale;
        float length = localEnd.magnitude;
        if (length < 0.001f) return null;

        int axis = 0;
        if (Mathf.Abs(localEnd.y) > Mathf.Abs(localEnd[axis])) axis = 1;
        if (Mathf.Abs(localEnd.z) > Mathf.Abs(localEnd[axis])) axis = 2;

        var capsule = bone.gameObject.AddComponent<CapsuleCollider>();
        capsule.direction = axis;
        capsule.center = localEnd * 0.5f;
        capsule.radius = radius;
        capsule.height = length + radius * 1.4f;
        built.Add(capsule);

        var body = bone.gameObject.AddComponent<Rigidbody>();
        body.mass = part.mass;
        body.linearDamping = 0.4f;
        body.angularDamping = 1.2f;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        body.isKinematic = true;     // switched on by Activate once everything exists
        built.Add(body);
        bodies.Add(body);

        if (part.parent.HasValue && byBone.TryGetValue(part.parent.Value, out var parentBody))
        {
            var joint = bone.gameObject.AddComponent<CharacterJoint>();
            joint.connectedBody = parentBody;
            joint.enablePreprocessing = false;
            joint.lowTwistLimit = new SoftJointLimit { limit = -part.twist };
            joint.highTwistLimit = new SoftJointLimit { limit = part.twist };
            joint.swing1Limit = new SoftJointLimit { limit = part.swing };
            joint.swing2Limit = new SoftJointLimit { limit = part.swing };
            built.Add(joint);
        }

        var marker = bone.gameObject.AddComponent<BartenderRagdollBone>();
        marker.Owner = this;
        marker.Body = body;
        built.Add(marker);
        return body;
    }
}
