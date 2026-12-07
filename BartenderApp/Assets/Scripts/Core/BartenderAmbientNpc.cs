using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public enum BartenderAmbientRole { Chat, Sit, Dance }

public enum BartenderAmbientActivity { Dance, Chat, Sit, Walking, StandingUp, KissWalk, KissWait, Kissing }

/// <summary>
/// Background patron. Starts dancing, chatting or sitting, and every so often changes what it does: dancers go and sit down,
/// seated people stand up and dance or chat, and now and then a pair walks up to each other and kisses.
/// Movement uses a NavMeshAgent that is only switched on while walking.
/// </summary>
[DisallowMultipleComponent]
public sealed class BartenderAmbientNpc : MonoBehaviour
{
    [SerializeField] BartenderAmbientRole role = BartenderAmbientRole.Chat;
    [SerializeField] Vector2 changeEverySeconds = new Vector2(8f, 16f);
    [SerializeField] Vector2 decideEverySeconds = new Vector2(30f, 65f);

    static readonly int AmbientHash = Animator.StringToHash("Ambient");
    static readonly int SittingHash = Animator.StringToHash("Sitting");
    static readonly int WalkingHash = Animator.StringToHash("Walking");
    static readonly List<BartenderAmbientNpc> All = new List<BartenderAmbientNpc>();

    static readonly Vector3 DanceCenter = new Vector3(0.2f, 0f, 2.9f);
    const float NearBarZ = 1.2f;          // nobody dances or chats next to the bar
    const float KissSeconds = 6f;
    const float WalkTimeout = 25f;

    public BartenderAmbientRole Role => role;
    public BartenderAmbientActivity Activity { get; private set; }
    public int ActivityChanges { get; private set; }

    Animator animator;
    NavMeshAgent agent;
    BartenderSeat seat;
    BartenderAmbientNpc partner;
    BartenderAmbientActivity after;       // what to do once the walk ends
    Vector3 walkTarget;
    float nextAnim, nextDecision, standEnd, kissEnd, walkEnd;
    Transform hand, drink;   // the glass this patron carries in the right hand (upright, following the hand)
    BartenderNpcHands hands; // hand IK: lap when seated, holding / sipping the drink
    float nextLookPick;

    public void Configure(BartenderAmbientRole newRole) => role = newRole;

    void OnEnable() => All.Add(this);

    void Start()
    {
        animator = GetComponentInChildren<Animator>();
        if (animator != null)
        {
            animator.applyRootMotion = false;
            hands = animator.GetComponent<BartenderNpcHands>();
            if (hands == null) hands = animator.gameObject.AddComponent<BartenderNpcHands>();
        }
        BartenderCustomer.TintClothes(GetComponentsInChildren<Renderer>(), BartenderCustomer.RandomSuitColor());

        Invoke(nameof(AttachDrink), 0.5f + Random.value);   // after the bar's glasses have registered

        agent = GetComponent<NavMeshAgent>();
        if (agent == null) agent = gameObject.AddComponent<NavMeshAgent>();
        agent.enabled = false;
        agent.radius = 0.25f;
        agent.height = 1.8f;
        agent.speed = 1.1f;
        agent.acceleration = 5f;
        agent.angularSpeed = 240f;
        agent.stoppingDistance = 0.1f;
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.NoObstacleAvoidance;

        if (role == BartenderAmbientRole.Sit)
        {
            seat = BartenderSeat.FindFree(transform.position, 0.6f);   // the seat this patron is sitting on is taken
            if (seat != null)
            {
                seat.Occupied = true;
                // Adding/enabling the NavMeshAgent snaps the root onto the nearest NavMesh, which on a sofa is the
                // cushion (~0.4 m up): put the root back on the floor under the seat, or the patron floats.
                transform.SetPositionAndRotation(seat.FloorPosition, seat.transform.rotation);
            }
            SetActivity(BartenderAmbientActivity.Sit);
        }
        else SetActivity(role == BartenderAmbientRole.Dance ? BartenderAmbientActivity.Dance : BartenderAmbientActivity.Chat);
        nextDecision = Time.time + Random.Range(decideEverySeconds.x, decideEverySeconds.y) * Random.Range(0.4f, 1.4f);
        StartInPose();
    }

    static readonly string[] DanceStates = { "DanceA", "DanceB", "DanceC", "DanceD" };
    static readonly string[] StandStates = { "Idle", "Talk", "Drink" };

    // Jump straight into the pose (already seated / mid-dance) at a random point of the clip and with a slightly
    // different speed, so nobody slides into a chair on the first frame and the dancers are never in sync.
    void StartInPose()
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;
        if (Activity != BartenderAmbientActivity.Dance) animator.speed = Random.Range(0.88f, 1.12f);
        int ambient = animator.GetInteger(AmbientHash);
        string state = Activity == BartenderAmbientActivity.Sit ? "Sit"
            : Activity == BartenderAmbientActivity.Dance && ambient >= 3 && ambient <= 6 ? DanceStates[ambient - 3]
            : ambient >= 0 && ambient <= 2 ? StandStates[ambient] : "Idle";
        animator.Play(state, 0, Random.value);
        animator.Update(0f);
    }

    void OnDisable() => All.Remove(this);

    void OnDestroy()
    {
        if (drink != null) Destroy(drink.gameObject);
        if (seat != null) seat.Occupied = false;
    }

    // ---- State machine --------------------------------------------------------------------

    void Update()
    {
        if (animator == null) return;
        if (hands != null)
        {
            hands.Seated = Activity == BartenderAmbientActivity.Sit;
            if (Time.time >= nextLookPick) { nextLookPick = Time.time + Random.Range(3f, 6f); hands.LookTarget = PickConversationPartner(); }
        }
        switch (Activity)
        {
            case BartenderAmbientActivity.Dance:
            case BartenderAmbientActivity.Chat:
                if (Time.time >= nextAnim) RollAnimation();
                if (Time.time >= nextDecision) Decide();
                break;
            case BartenderAmbientActivity.Sit:
                if (Time.time >= nextDecision) StandUp();
                break;
            case BartenderAmbientActivity.StandingUp:
                if (Time.time >= standEnd) FinishStanding();
                break;
            case BartenderAmbientActivity.Walking:
                if (Arrived() || Time.time > walkEnd) ArriveWalking();
                break;
            case BartenderAmbientActivity.KissWalk:
                UpdateKissWalk();
                break;
            case BartenderAmbientActivity.KissWait:
                if (partner == null || partner.Activity != BartenderAmbientActivity.KissWalk || Time.time > walkEnd) AbortKiss();
                break;
            case BartenderAmbientActivity.Kissing:
                UpdateKissing();
                break;
        }
    }

    void SetActivity(BartenderAmbientActivity next)
    {
        Activity = next;
        ActivityChanges++;
        switch (next)
        {
            case BartenderAmbientActivity.Dance:
            case BartenderAmbientActivity.Chat:
                SetWalking(false);
                if (animator != null) animator.SetBool(SittingHash, false);
                if (next == BartenderAmbientActivity.Dance) FaceTheDanceFloor();
                // Dancing slow and relaxed; everything else at about normal speed.
                if (animator != null) animator.speed = next == BartenderAmbientActivity.Dance ? Random.Range(0.72f, 0.88f) : Random.Range(0.9f, 1.1f);
                RollAnimation();
                break;
            case BartenderAmbientActivity.Sit:
                SetWalking(false);
                if (animator != null) { animator.SetBool(SittingHash, true); animator.SetInteger(AmbientHash, 0); }
                break;
            case BartenderAmbientActivity.KissWait:
            case BartenderAmbientActivity.Kissing:
                SetWalking(false);
                if (animator != null) animator.SetInteger(AmbientHash, 0);
                break;
        }
        nextDecision = Time.time + Random.Range(decideEverySeconds.x, decideEverySeconds.y);
    }

    // Seated or chatting: look at the nearest other patron who is also sitting or chatting (as if talking to them).
    Transform PickConversationPartner()
    {
        if (Activity != BartenderAmbientActivity.Sit && Activity != BartenderAmbientActivity.Chat) return null;
        BartenderAmbientNpc best = null;
        float bestDistance = 2.6f * 2.6f;
        foreach (var other in All)
        {
            if (other == null || other == this) continue;
            if (other.Activity != BartenderAmbientActivity.Sit && other.Activity != BartenderAmbientActivity.Chat) continue;
            float d = (other.transform.position - transform.position).sqrMagnitude;
            if (d < bestDistance) { bestDistance = d; best = other; }
        }
        if (best == null || best.animator == null || !best.animator.isHuman) return null;
        return best.animator.GetBoneTransform(HumanBodyBones.Head);
    }

    // Dancers loosely face the middle of the floor so the group looks like it dances together.
    void FaceTheDanceFloor()
    {
        Vector3 toCenter = DanceCenter - transform.position; toCenter.y = 0f;
        if (toCenter.sqrMagnitude < 0.3f * 0.3f || toCenter.sqrMagnitude > 4f * 4f) return;
        transform.rotation = Quaternion.LookRotation(toCenter.normalized) * Quaternion.Euler(0f, Random.Range(-35f, 35f), 0f);
    }

    void RollAnimation()
    {
        if (animator == null) return;
        if (Activity == BartenderAmbientActivity.Dance)
        {
            animator.SetInteger(AmbientHash, Random.Range(3, 7));                // one of four dances
            nextAnim = Time.time + Random.Range(18f, 40f);
        }
        else
        {
            animator.SetInteger(AmbientHash, Random.Range(0, 3));                // look around / talk / drink
            nextAnim = Time.time + Random.Range(changeEverySeconds.x, changeEverySeconds.y);
        }
    }

    /// <summary>Picks something new to do. Public so tests can trigger it without waiting.</summary>
    public void Decide()
    {
        float roll = Random.value;
        bool dancing = Activity == BartenderAmbientActivity.Dance;

        if (roll < 0.30f && TryGoSit()) return;
        if (roll < 0.50f && TryStartKiss()) return;
        if (roll < 0.80f)
        {
            // Swap between dancing and chatting.
            var next = dancing ? BartenderAmbientActivity.Chat : BartenderAmbientActivity.Dance;
            if (TryWalkToSpot(next)) return;
        }
        nextDecision = Time.time + Random.Range(decideEverySeconds.x, decideEverySeconds.y);   // stay as we are
    }

    // ---- Walking --------------------------------------------------------------------------

    void SetWalking(bool walking)
    {
        if (animator != null) animator.SetBool(WalkingHash, walking);
        if (!walking && agent != null && agent.enabled)
        {
            if (agent.isOnNavMesh) agent.ResetPath();
            agent.enabled = false;
        }
    }

    bool BeginWalk(Vector3 target)
    {
        if (!NavMesh.SamplePosition(transform.position, out var here, 2f, NavMesh.AllAreas)) return false;
        if (!NavMesh.SamplePosition(target, out var there, 1.5f, NavMesh.AllAreas)) return false;
        transform.position = here.position;
        agent.enabled = true;
        if (!agent.isOnNavMesh) { agent.enabled = false; return false; }
        agent.SetDestination(there.position);
        walkTarget = there.position;
        walkEnd = Time.time + WalkTimeout;
        if (animator != null) { animator.SetBool(SittingHash, false); animator.SetBool(WalkingHash, true); animator.SetInteger(AmbientHash, 0); }
        return true;
    }

    bool Arrived() => agent != null && agent.enabled && agent.isOnNavMesh && !agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.15f;

    bool TryWalkToSpot(BartenderAmbientActivity next)
    {
        if (!PickSpot(next == BartenderAmbientActivity.Dance, out var spot)) return false;
        if (!BeginWalk(spot)) return false;
        after = next;
        Activity = BartenderAmbientActivity.Walking;
        ActivityChanges++;
        return true;
    }

    void ArriveWalking()
    {
        if (after == BartenderAmbientActivity.Sit && seat != null)
        {
            SetWalking(false);
            transform.SetPositionAndRotation(seat.FloorPosition, seat.transform.rotation);
            SetActivity(BartenderAmbientActivity.Sit);
            nextDecision = Time.time + Random.Range(decideEverySeconds.x * 1.5f, decideEverySeconds.y * 2f);
            return;
        }
        SetWalking(false);
        transform.rotation = Quaternion.Euler(0f, Random.value * 360f, 0f);
        SetActivity(after == BartenderAmbientActivity.Dance ? BartenderAmbientActivity.Dance : BartenderAmbientActivity.Chat);
    }

    // A free spot away from the bar and from the others (dance floor, or anywhere else in the room for chatting).
    bool PickSpot(bool danceFloor, out Vector3 spot)
    {
        for (int attempt = 0; attempt < 30; attempt++)
        {
            Vector3 candidate;
            if (danceFloor)
            {
                float angle = Random.value * Mathf.PI * 2f;
                candidate = DanceCenter + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * Random.Range(0.4f, 1.9f);
            }
            else candidate = new Vector3(Random.Range(-4.2f, 4.2f), 0f, Random.Range(1.4f, 4.2f));
            if (candidate.z < NearBarZ) continue;
            if (!NavMesh.SamplePosition(candidate, out var hit, 0.4f, NavMesh.AllAreas)) continue;
            if (TooCloseToOthers(hit.position)) continue;
            spot = hit.position;
            return true;
        }
        spot = default;
        return false;
    }

    bool TooCloseToOthers(Vector3 p)
    {
        foreach (var other in All)
        {
            if (other == null || other == this) continue;
            Vector3 d = other.transform.position - p; d.y = 0f;
            if (d.sqrMagnitude < 0.8f * 0.8f) return true;
        }
        return false;
    }

    // ---- Sitting --------------------------------------------------------------------------

    bool TryGoSit()
    {
        BartenderSeat best = null;
        float bestDistance = float.MaxValue;
        foreach (var s in BartenderSeat.All)
        {
            if (s == null || s.Occupied) continue;
            if (s.transform.position.x < 0.4f && s.transform.position.z < -1.3f) continue;   // never behind the bar
            float d = (s.transform.position - transform.position).sqrMagnitude;
            if (d < bestDistance) { bestDistance = d; best = s; }
        }
        if (best == null || !BeginWalk(best.FloorPosition)) return false;
        seat = best;
        seat.Occupied = true;
        after = BartenderAmbientActivity.Sit;
        Activity = BartenderAmbientActivity.Walking;
        ActivityChanges++;
        return true;
    }

    void StandUp()
    {
        if (animator != null) animator.SetBool(SittingHash, false);
        Activity = BartenderAmbientActivity.StandingUp;
        ActivityChanges++;
        standEnd = Time.time + 1.3f;
    }

    void FinishStanding()
    {
        // Step out in front of the seat, then leave for a dance spot or a chat spot.
        if (seat != null)
        {
            Vector3 front = seat.FloorPosition + seat.transform.forward * 0.55f;
            if (NavMesh.SamplePosition(front, out var hit, 1.5f, NavMesh.AllAreas)) transform.position = hit.position;
            seat.Occupied = false;
            seat = null;
        }
        var next = Random.value < 0.6f ? BartenderAmbientActivity.Dance : BartenderAmbientActivity.Chat;
        if (!TryWalkToSpot(next)) SetActivity(BartenderAmbientActivity.Chat);
    }

    // ---- Kissing --------------------------------------------------------------------------

    bool IsFreeToPair => (Activity == BartenderAmbientActivity.Dance || Activity == BartenderAmbientActivity.Chat) && transform.position.z >= NearBarZ;

    bool TryStartKiss()
    {
        if (!IsFreeToPair) return false;
        BartenderAmbientNpc best = null;
        float bestDistance = 7f * 7f;
        foreach (var other in All)
        {
            if (other == null || other == this || !other.IsFreeToPair) continue;
            float d = (other.transform.position - transform.position).sqrMagnitude;
            if (d < bestDistance) { bestDistance = d; best = other; }
        }
        if (best == null) return false;

        // The walker stops half a metre in front of the partner.
        Vector3 toMe = transform.position - best.transform.position; toMe.y = 0f;
        Vector3 meet = best.transform.position + toMe.normalized * 0.5f;
        if (!BeginWalk(meet)) return false;

        partner = best;
        partner.partner = this;
        partner.StartWaitingForKiss();
        Activity = BartenderAmbientActivity.KissWalk;
        ActivityChanges++;
        return true;
    }

    void StartWaitingForKiss()
    {
        SetActivity(BartenderAmbientActivity.KissWait);
        walkEnd = Time.time + WalkTimeout + 5f;
    }

    void UpdateKissWalk()
    {
        if (partner == null || partner.Activity != BartenderAmbientActivity.KissWait) { AbortKiss(); return; }
        if (!Arrived() && Time.time <= walkEnd) return;
        SetWalking(false);
        float until = Time.time + KissSeconds;
        BeginKissing(until);
        partner.BeginKissing(until);
    }

    void BeginKissing(float until)
    {
        SetActivity(BartenderAmbientActivity.Kissing);
        kissEnd = until;
        if (partner != null)
        {
            Vector3 look = partner.transform.position - transform.position; look.y = 0f;
            if (look.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(look);
        }
    }

    void UpdateKissing()
    {
        if (partner == null || Time.time >= kissEnd) EndKiss();
    }

    void EndKiss()
    {
        var other = partner;
        partner = null;
        if (other != null && other.partner == this) { other.partner = null; if (other.Activity == BartenderAmbientActivity.Kissing) other.SetActivity(BartenderAmbientActivity.Dance); }
        if (Activity == BartenderAmbientActivity.Kissing) SetActivity(BartenderAmbientActivity.Chat);
    }

    void AbortKiss()
    {
        var other = partner;
        partner = null;
        SetWalking(false);
        SetActivity(BartenderAmbientActivity.Chat);
        if (other != null && other.partner == this)
        {
            other.partner = null;
            if (other.Activity == BartenderAmbientActivity.KissWait || other.Activity == BartenderAmbientActivity.KissWalk) other.SetActivity(BartenderAmbientActivity.Dance);
        }
    }

    // ---- Drink in hand --------------------------------------------------------------------

    // Most patrons hold a glass: a copy of one of the bar's glass models (visual only).
    void AttachDrink()
    {
        if (animator == null || !animator.isHuman || Random.value > 0.8f) return;
        hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        if (hand == null) return;
        var model = BartenderDrinkGlass.RandomGlassModel();
        if (model == null) return;

        drink = Instantiate(model).transform;
        drink.name = "Bebida en mano";
        drink.gameObject.SetActive(true);
        foreach (var c in drink.GetComponentsInChildren<Collider>()) Destroy(c);

        // A little drink in the glass.
        var renderers = drink.GetComponentsInChildren<Renderer>();
        if (renderers.Length > 0)
        {
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            var liquid = BartenderPrimitives.Create(PrimitiveType.Cylinder);
            Destroy(liquid.GetComponent<Collider>());
            liquid.transform.SetParent(drink, true);
            liquid.transform.position = new Vector3(b.center.x, b.min.y + b.size.y * 0.3f, b.center.z);
            liquid.transform.localScale = new Vector3(b.size.x * 0.5f, b.size.y * 0.2f, b.size.z * 0.5f) / Mathf.Max(0.0001f, drink.lossyScale.x);
            var color = Color.HSVToRGB(Random.value, 0.65f, 0.9f);
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = color };
            mat.SetColor("_BaseColor", color);
            liquid.GetComponent<Renderer>().sharedMaterial = mat;
        }
        if (hands != null) hands.Hold(drink);
    }

    void LateUpdate()
    {
        LeanHeads();   // the drink itself is kept in the palm by BartenderNpcHands
    }

    // Heads lean in while kissing (applied after the animation so it is not overwritten).
    void LeanHeads()
    {
        if (Activity != BartenderAmbientActivity.Kissing || animator == null || !animator.isHuman) return;
        var head = animator.GetBoneTransform(HumanBodyBones.Head);
        if (head != null) head.localRotation *= Quaternion.Euler(0f, 0f, 6f);
        var neck = animator.GetBoneTransform(HumanBodyBones.Neck);
        if (neck != null) neck.localRotation *= Quaternion.Euler(0f, 0f, 3f);
    }
}
