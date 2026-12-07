using UnityEngine;

/// <summary>
/// Hand IK for humanoid patrons (lives on the same GameObject as the Animator, which is where Unity calls OnAnimatorIK).
/// Seated: the only sitting clip we have is a piano player, so the hands are moved onto the thighs instead; with a drink
/// the right hand holds it in front of the chest and now and then lifts it to the mouth.
/// Any carried drink is kept upright in the palm (between the wrist and the knuckles).
/// The animator layer needs "IK Pass" enabled (BartenderHumanoidSetup / BartenderGameSetup do it).
/// </summary>
[DisallowMultipleComponent]
public sealed class BartenderNpcHands : MonoBehaviour
{
    const float SipSeconds = 1.8f;

    /// <summary>Sitting down: hands go to the lap.</summary>
    public bool Seated { get; set; }

    /// <summary>Someone to talk to: the head turns towards it, and while seated the free hand gestures now and then.</summary>
    public Transform LookTarget { get; set; }

    Animator animator;
    Transform drink;
    float drinkDrop;   // the drink's pivot is its base: lower it so the palm is around its middle
    float sipWeight, sipUntil, nextSip;
    float lookWeight, gestureWeight, gestureUntil, nextGesture;

    Transform leftThigh, leftKnee, rightThigh, rightKnee, chest, head, rightHand, rightKnuckles;

    void Awake()
    {
        animator = GetComponent<Animator>();
        if (animator == null || !animator.isHuman) return;
        leftThigh = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
        leftKnee = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
        rightThigh = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
        rightKnee = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
        chest = animator.GetBoneTransform(HumanBodyBones.Chest) ?? animator.GetBoneTransform(HumanBodyBones.Spine);
        head = animator.GetBoneTransform(HumanBodyBones.Head);
        rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        rightKnuckles = animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
        nextSip = Time.time + Random.Range(3f, 8f);
    }

    /// <summary>Starts carrying `item` (a glass) in the right hand; null drops the reference.</summary>
    public void Hold(Transform item)
    {
        drink = item;
        if (item == null) return;
        var renderers = item.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) { drinkDrop = 0.05f; return; }
        var b = renderers[0].bounds;
        foreach (var r in renderers) b.Encapsulate(r.bounds);
        drinkDrop = Mathf.Clamp(b.center.y - item.position.y, 0f, 0.12f);   // put the glass's middle in the palm
    }

    public bool IsHolding => drink != null;

    /// <summary>World position of the middle of the right palm.</summary>
    public Vector3 PalmCenter
    {
        get
        {
            if (rightHand == null) return transform.position + Vector3.up * 1.05f + transform.forward * 0.3f;
            return rightKnuckles != null ? Vector3.Lerp(rightHand.position, rightKnuckles.position, 0.55f) : rightHand.position;
        }
    }

    void Update()
    {
        // While seated with a drink, take a sip every few seconds.
        if (Seated && drink != null && Time.time >= nextSip)
        {
            sipUntil = Time.time + SipSeconds;
            nextSip = Time.time + Random.Range(6f, 12f);
        }
        float target = Seated && drink != null && Time.time < sipUntil ? 1f : 0f;
        sipWeight = Mathf.MoveTowards(sipWeight, target, Time.deltaTime * 1.6f);

        // Talking with the person next to you: a hand gesture every few seconds.
        if (Seated && LookTarget != null && drink == null && Time.time >= nextGesture)
        {
            gestureUntil = Time.time + Random.Range(1.2f, 2.4f);
            nextGesture = Time.time + Random.Range(3f, 7f);
        }
        float gesture = Seated && LookTarget != null && drink == null && Time.time < gestureUntil ? 1f : 0f;
        gestureWeight = Mathf.MoveTowards(gestureWeight, gesture, Time.deltaTime * 2.5f);
        lookWeight = Mathf.MoveTowards(lookWeight, LookTarget != null ? 1f : 0f, Time.deltaTime * 1.5f);
    }

    void OnAnimatorIK(int layerIndex)
    {
        if (animator == null || leftThigh == null) return;
        // Head (and a little of the body) turns to whoever this patron is talking to.
        animator.SetLookAtWeight(0.8f * lookWeight, 0.15f, 0.85f, 0f, 0.6f);
        if (LookTarget != null) animator.SetLookAtPosition(LookTarget.position);
        float w = Seated ? 1f : 0f;
        animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, w);
        animator.SetIKRotationWeight(AvatarIKGoal.LeftHand, w * 0.7f);
        animator.SetIKPositionWeight(AvatarIKGoal.RightHand, w);
        animator.SetIKRotationWeight(AvatarIKGoal.RightHand, w * 0.7f);
        if (!Seated) return;

        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        Quaternion flat = Quaternion.LookRotation(forward, Vector3.up);
        animator.SetIKPosition(AvatarIKGoal.LeftHand, OnThigh(leftThigh, leftKnee));
        animator.SetIKRotation(AvatarIKGoal.LeftHand, flat);

        Vector3 right = OnThigh(rightThigh, rightKnee);
        if (drink != null && chest != null && head != null)
        {
            // Hold the glass in front of the chest; a sip lifts it to the mouth.
            Vector3 rest = head.position + forward * 0.26f + Vector3.down * 0.42f;   // chest height, in front of the body
            Vector3 mouth = head.position + forward * 0.13f + Vector3.down * 0.06f;
            right = Vector3.Lerp(rest, mouth, sipWeight);
        }
        else if (chest != null && gestureWeight > 0.001f)
        {
            // Talking with the hands: the free hand comes up in front of the chest, towards the other person.
            Vector3 toOther = LookTarget != null ? Vector3.ProjectOnPlane(LookTarget.position - chest.position, Vector3.up).normalized : forward;
            Vector3 talk = chest.position + (forward + toOther).normalized * 0.3f + Vector3.down * 0.05f
                + Vector3.up * (Mathf.Sin(Time.time * 5f) * 0.04f);
            right = Vector3.Lerp(right, talk, gestureWeight);
        }
        animator.SetIKPosition(AvatarIKGoal.RightHand, right);
        animator.SetIKRotation(AvatarIKGoal.RightHand, flat);
        // Holding a glass: let the animation keep the wrist (a palm-down hand would bury the glass).
        if (drink != null) animator.SetIKRotationWeight(AvatarIKGoal.RightHand, 0f);
    }

    static Vector3 OnThigh(Transform thigh, Transform knee) =>
        knee != null ? Vector3.Lerp(thigh.position, knee.position, 0.6f) + Vector3.up * 0.08f : thigh.position;

    void LateUpdate()
    {
        if (drink == null) return;
        drink.SetPositionAndRotation(PalmCenter + Vector3.down * drinkDrop, Quaternion.identity);
    }
}
