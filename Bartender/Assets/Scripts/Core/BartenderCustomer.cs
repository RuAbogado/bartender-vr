using UnityEngine;
using UnityEngine.AI;

public enum BartenderCustomerState { Arriving, Waiting, Aggressive, Brawling, Knocked, GettingUp, Leaving, Dead }

/// <summary>
/// Customer AI driven by a small state machine and a NavMeshAgent.
/// Normal customer:  Arriving -> Waiting -> (served) Leaving happy | (patience out) Leaving angry, costs reputation.
/// Drunk customer:   Arriving -> Waiting -> (patience out) Aggressive, walks along the bar and swings at the player.
/// Every customer has health: hits hurt (red flash + health bar) and enough damage knocks them out cold.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(NavMeshAgent))]
public sealed class BartenderCustomer : MonoBehaviour
{
    const float ArriveDistance = 0.35f;
    const float AttackDistance = 1.9f;      // swings across the counter; the player stands behind it
    const float BarMinX = -4.5f, BarMaxX = -0.5f;  // walkable stretch in front of the counter
    const float AttackCooldown = 2f;
    const float AttackDamage = 12f;
    const float HitCooldown = 0.3f;
    const int NormalHealth = 2;
    const int DrunkHealth = 3;
    const float KnockedSeconds = 7f;        // lying limp on the floor (long enough to drag him around)
    const float GettingUpSeconds = 4.0f;    // standing back up before walking out
    const float FlashSeconds = 0.14f;
    const float BrawlReach = 1.15f;          // how close fighters stand
    const float BrawlHitInterval = 1.3f;
    const float ThrowCooldown = 4f;
    const float ThrowMinDistance = 2.2f;
    const float ThrowMaxDistance = 6f;
    const float BrawlSearchRadius = 3.2f;

    // Muted, everyday clothes (navy, charcoal, denim, olive, burgundy, beige...).
    static readonly Color[] SuitColors =
    {
        new Color(0.16f, 0.20f, 0.32f), new Color(0.20f, 0.20f, 0.22f), new Color(0.30f, 0.42f, 0.58f),
        new Color(0.30f, 0.36f, 0.24f), new Color(0.42f, 0.18f, 0.20f), new Color(0.70f, 0.62f, 0.50f),
        new Color(0.78f, 0.78f, 0.76f), new Color(0.36f, 0.26f, 0.20f),
    };

    public static bool DebugLog;   // tests switch this on to trace unexpected exits

    public static Color RandomSuitColor() => SuitColors[Random.Range(0, SuitColors.Length)];

    public bool IsDrunk { get; private set; }
    public string DrinkName { get; private set; }
    public string DrinkHint { get; private set; }
    public float TargetFill { get; private set; }
    public Color TargetColor { get; private set; } = Color.white;
    public BartenderCustomerState State { get; private set; } = BartenderCustomerState.Arriving;
    public float Patience01 => patienceMax <= 0f ? 0f : Mathf.Clamp01(patience / patienceMax);
    public bool IsWaiting => State == BartenderCustomerState.Waiting;
    public int Health { get; private set; }
    public int MaxHealth => IsDrunk ? DrunkHealth : NormalHealth;
    public bool IsDown => State == BartenderCustomerState.Knocked || State == BartenderCustomerState.GettingUp || State == BartenderCustomerState.Dead;

    NavMeshAgent agent;
    Animator animator;
    Renderer[] renderers;
    BartenderCustomerSpawner spawner;
    Vector3 slotPosition, exitPosition, slotFacing;
    int slotIndex;
    float patience, patienceMax;
    float nextAttack, nextHit;
    bool angry, offended;
    BartenderCustomer brawlTarget;
    float nextBrawlHit, nextThrow;
    bool counted;   // registered with the game manager as a fighter
    bool willVomit, hasVomited;
    const float VomitBendSeconds = 2.2f;
    float vomitUntil;
    float vomitAtPatience;
    BartenderVomit puddle;
    BartenderRagdoll ragdoll;
    Collider bodyCollider;
    Vector3 lastPushDirection = Vector3.back;
    BartenderDrinkGlass heldGlass;   // the drink the bartender handed over, carried in the right hand
    Transform rightHand;
    BartenderNpcHands hands;
    bool warnedNoNavMesh;
    float stateUntil, flashUntil, lastHitAt;
    Color tint = Color.white;
    Transform healthBar, healthFill;

    static readonly int WalkingHash = Animator.StringToHash("Walking");
    static readonly int DrunkHash = Animator.StringToHash("Drunk");
    static readonly int AttackHash = Animator.StringToHash("Attack");
    static readonly int KnockHash = Animator.StringToHash("Knock");
    static readonly int GetUpHash = Animator.StringToHash("GetUp");
    static readonly int FrustratedHash = Animator.StringToHash("Frustrated");

    public void Init(BartenderCustomerSpawner owner, int slot, Vector3 slotPos, Vector3 facing, Vector3 exitPos,
        bool drunk, float patienceSeconds, BartenderDrinkMenu.Recipe recipe)
    {
        spawner = owner;
        slotIndex = slot;
        slotPosition = slotPos;
        slotFacing = facing;
        exitPosition = exitPos;
        IsDrunk = drunk;
        patience = patienceMax = patienceSeconds;
        DrinkName = recipe.name;
        DrinkHint = recipe.howTo;
        TargetFill = recipe.fill;
        TargetColor = recipe.color;
        Health = MaxHealth;
        // Drunks are far more likely to be sick; it happens once, when their patience drops to a random point.
        willVomit = Random.value < (drunk ? 0.6f : 0.12f);
        vomitAtPatience = Random.Range(0.25f, 0.6f);
        SetBool(DrunkHash, drunk);
        BuildHealthBar();
        MoveTo(slotPosition);
    }

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        agent.radius = 0.25f;
        agent.height = 1.8f;
        agent.stoppingDistance = 0.1f;
        agent.speed = 1.5f;
        agent.acceleration = 8f;
        animator = GetComponentInChildren<Animator>();
        if (animator != null && animator.isHuman) rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        renderers = GetComponentsInChildren<Renderer>();
        tint = RandomSuitColor();
        ApplyTint(tint);

        // Kinematic body + collider so thrown bottles / punches can register hits.
        var body = GetComponent<Rigidbody>();
        if (body == null) body = gameObject.AddComponent<Rigidbody>();
        body.isKinematic = true;
        if (GetComponent<Collider>() == null)
        {
            var capsule = gameObject.AddComponent<CapsuleCollider>();
            capsule.height = 1.8f; capsule.radius = 0.3f; capsule.center = new Vector3(0f, 0.9f, 0f);
        }
        bodyCollider = GetComponent<Collider>();
    }

    void Update()
    {
        switch (State)
        {
            case BartenderCustomerState.Arriving:
                if (Reached(slotPosition))
                {
                    State = BartenderCustomerState.Waiting;
                    StopMoving();
                    FaceDirection(slotFacing);
                }
                break;

            case BartenderCustomerState.Waiting:
                patience -= Time.deltaTime;
                FaceDirection(slotFacing);
                if (willVomit && !hasVomited && Patience01 <= vomitAtPatience) Vomit();
                if (patience <= 0f) OnPatienceExpired();
                break;

            case BartenderCustomerState.Aggressive:
                ChasePlayer();
                break;

            case BartenderCustomerState.Brawling:
                UpdateBrawl();
                break;

            case BartenderCustomerState.Knocked:
                // Drag the body out of the door and he is gone for good.
                if (ragdoll != null && ragdoll.IsActive && Vector3.Distance(ragdoll.HipsPosition, exitPosition) < 1.8f)
                {
                    var game = BartenderGameManager.Instance;
                    if (game != null)
                    {
                        game.AwardPoints(30, "¡Sacaste a un cliente del bar! +30");
                        game.ChangeReputation(BartenderGameManager.RepBodyThrownOut);
                        game.ReportEvent(BartenderGameEvent.BodyThrownOut);
                    }
                    Remove();
                    return;
                }
                if (Time.time >= stateUntil)
                {
                    StandUp();
                    State = BartenderCustomerState.GettingUp;
                    stateUntil = Time.time + GettingUpSeconds;
                }
                break;

            case BartenderCustomerState.Dead:
                break;

            case BartenderCustomerState.GettingUp:
                if (Time.time >= stateUntil) Leave();
                break;

            case BartenderCustomerState.Leaving:
                if (Reached(exitPosition)) Remove();
                break;
        }

        if (flashUntil > 0f && Time.time >= flashUntil)
        {
            flashUntil = 0f;
            ApplyTint(tint);
        }
        UpdateAnimator();
    }

    // ---- Public events --------------------------------------------------------------------

    /// <summary>The player delivered the drink. Returns false when the customer is not waiting.</summary>
    public bool Serve(BartenderDrinkGlass glass = null)
    {
        if (State != BartenderCustomerState.Waiting) return false;
        if (glass != null) TakeGlass(glass);
        Leave();
        return true;
    }

    /// <summary>The customer takes the glass with the drink and carries it away.</summary>
    void TakeGlass(BartenderDrinkGlass glass)
    {
        glass.HandOver();
        heldGlass = glass;
        PlaceHeldGlass();
    }

    void PlaceHeldGlass()
    {
        if (heldGlass == null) return;
        // The glass stands upright in the palm; BartenderNpcHands keeps it there every frame.
        if (hands == null && animator != null)
        {
            hands = animator.GetComponent<BartenderNpcHands>();
            if (hands == null) hands = animator.gameObject.AddComponent<BartenderNpcHands>();
        }
        if (hands != null) { if (!hands.IsHolding) hands.Hold(heldGlass.transform); return; }
        Vector3 hand = rightHand != null ? rightHand.position : transform.position + Vector3.up * 1.05f + transform.forward * 0.3f;
        heldGlass.transform.SetPositionAndRotation(hand + Vector3.down * 0.05f, Quaternion.identity);
    }

    /// <summary>
    /// A punch, tool swing or thrown object connected. A normal customer is offended and storms out (costs a life);
    /// a drunk gets angry and fights back. Anyone who runs out of health is knocked out cold.
    /// </summary>
    public void Hit(int damage = 1)
    {
        if (State == BartenderCustomerState.Dead || Time.time < nextHit) return;
        if (State == BartenderCustomerState.Knocked)
        {
            nextHit = Time.time + HitCooldown;
            Die();
            return;
        }
        if (IsDown || Health <= 0) return;
        nextHit = Time.time + HitCooldown;
        lastHitAt = Time.time;
        Health = Mathf.Max(0, Health - Mathf.Max(1, damage));
        BartenderAudio.Play(BartenderSfx.Hit, transform.position);
        Flash();
        UpdateHealthBar();
        var game = BartenderGameManager.Instance;

        if (Health <= 0)
        {
            if (IsDrunk)
            {
                game?.RegisterDrunkRepelled();
                game?.RaiseAlert("¡Borracho noqueado! +50");
            }
            else
            {
                game?.RegisterMistake("¡Noqueaste a un cliente!");
            }
            KnockOut();
            return;
        }

        if (!IsDrunk)
        {
            if (!offended)
            {
                offended = true;
                game?.RegisterCustomerLost("¡Golpeaste a un cliente! Se fue enojado.");
                Trigger(FrustratedHash);
                if (State != BartenderCustomerState.Leaving) Leave();
            }
            return;
        }

        if (State == BartenderCustomerState.Brawling) { SetFighting(false); brawlTarget = null; }
        if (State != BartenderCustomerState.Aggressive) BecomeAggressive("¡Hiciste enojar a un borracho!", false);
    }

    /// <summary>A player hit with a position: same as Hit, plus the customer is shoved away from the attacker.</summary>
    public void Hit(int damage, Vector3 attackerPosition)
    {
        Vector3 away = transform.position - attackerPosition; away.y = 0f;
        if (away.sqrMagnitude > 0.01f) lastPushDirection = away.normalized;
        Hit(damage);
        if (Time.time - lastHitAt < 0.05f) Knockback(attackerPosition, IsDown ? 0.7f : 0.3f);
    }

    /// <summary>Shoves the customer away from a point (stays on the NavMesh).</summary>
    public void Knockback(Vector3 fromPosition, float distance)
    {
        if (agent == null || !agent.isOnNavMesh) return;
        Vector3 away = transform.position - fromPosition; away.y = 0f;
        if (away.sqrMagnitude < 0.01f) return;
        agent.Move(away.normalized * distance);
    }

    /// <summary>Falls to the floor, gets back up a few seconds later and walks out.</summary>
    void KnockOut()
    {
        SetFighting(false);
        brawlTarget = null;
        State = BartenderCustomerState.Knocked;
        stateUntil = Time.time + KnockedSeconds;
        if (puddle != null) puddle.Abandon();   // throwing the culprit out settles the mess
        spawner?.ReleaseSlot(slotIndex);
        StopMoving();
        if (healthBar != null) healthBar.gameObject.SetActive(false);
        GoLimp();
    }

    void Die()
    {
        State = BartenderCustomerState.Dead;
        Health = 0;
        BartenderGameManager.Instance?.ChangeReputation(-30f, "¡Cliente muerto! -30 reputación");
        BartenderGameManager.Instance?.RaiseAlert("¡Consecuencia grave: cliente muerto!");
        var spot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        spot.name = "Efecto rojo estilizado";
        spot.transform.position = transform.position + Vector3.up * 0.15f;
        spot.transform.localScale = new Vector3(0.30f, 0.025f, 0.30f);
        var collider = spot.GetComponent<Collider>();
        if (collider != null) Destroy(collider);
        spot.GetComponent<Renderer>().material.color = new Color(0.48f, 0.02f, 0.03f);
        Destroy(spot, 8f);
    }

    // Ragdoll: the body drops like a rag doll, thrown a little in the direction of the blow.
    void GoLimp()
    {
        if (ragdoll == null) ragdoll = GetComponent<BartenderRagdoll>();
        if (ragdoll == null) ragdoll = gameObject.AddComponent<BartenderRagdoll>();
        if (agent != null) agent.enabled = false;
        if (bodyCollider != null) bodyCollider.enabled = false;
        ragdoll.Activate(lastPushDirection * 2.2f + Vector3.up * 0.8f);
        if (!ragdoll.IsActive) Trigger(KnockHash);   // no usable skeleton: fall back to the animation
    }

    // Back on his feet: the animator takes over again where the body lies.
    void StandUp()
    {
        if (ragdoll != null && ragdoll.IsActive) ragdoll.Deactivate();
        if (bodyCollider != null) bodyCollider.enabled = true;
        if (agent != null)
        {
            agent.enabled = true;
            if (UnityEngine.AI.NavMesh.SamplePosition(transform.position, out var hit, 1.5f, UnityEngine.AI.NavMesh.AllAreas)) agent.Warp(hit.position);
        }
        if (animator != null)
        {
            animator.Play("Down", 0, 0f);
            Trigger(GetUpHash);
        }
    }

    /// <summary>Be sick on the floor behind the customer (the hall side, so it can be mopped from outside the bar).</summary>
    public void Vomit()
    {
        if (hasVomited) return;
        hasVomited = true;
        Vector3 behind = slotPosition - slotFacing.normalized * 0.5f;
        // Bend over and throw up: a stream from the mouth onto a puddle that spreads out (BartenderVomit).
        Transform head = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
        Vector3 inFront = slotPosition + slotFacing.normalized * 0.35f;
        puddle = BartenderVomit.Spawn(head != null ? inFront : behind, head);
        vomitUntil = Time.time + VomitBendSeconds;
        BartenderGameManager.Instance?.RaiseAlert("¡Un cliente vomitó! Trapea o sácalo del bar.");
        BartenderAudio.Play(BartenderSfx.Vomit, transform.position);
    }

    void BecomeAggressive(string alert, bool allowBrawl = true)
    {
        State = BartenderCustomerState.Aggressive;
        angry = true;
        nextAttack = Time.time + 1f;
        nextThrow = Time.time + 2f;
        if (agent != null) agent.speed = 2.2f;
        if (!string.IsNullOrEmpty(alert))
        {
            BartenderGameManager.Instance?.RaiseAlert(alert);
            BartenderAudio.Play(BartenderSfx.Alert, transform.position);
        }

        // An angry drunk often picks a fight with whoever is standing next to him instead of the bartender.
        if (allowBrawl && IsDrunk)
        {
            var game = BartenderGameManager.Instance;
            float chance = game != null ? game.Level.brawlChance : 0.3f;
            if (Random.value < chance) StartBrawl(FindBrawlVictim());
        }
    }

    // ---- Bar fights -----------------------------------------------------------------------

    BartenderCustomer FindBrawlVictim()
    {
        if (spawner == null) return null;
        BartenderCustomer best = null;
        float bestDistance = BrawlSearchRadius;
        foreach (var other in spawner.Customers)
        {
            if (other == null || other == this || other.IsDown || other.State == BartenderCustomerState.Leaving
                || other.State == BartenderCustomerState.Brawling) continue;
            float d = Vector3.Distance(other.transform.position, transform.position);
            if (d < bestDistance) { bestDistance = d; best = other; }
        }
        return best;
    }

    /// <summary>Start hitting `victim`. The victim fights back or runs away.</summary>
    public void StartBrawl(BartenderCustomer victim)
    {
        if (victim == null || victim == this || IsDown || State == BartenderCustomerState.Leaving) return;
        brawlTarget = victim;
        State = BartenderCustomerState.Brawling;
        angry = true;
        SetFighting(true);
        nextBrawlHit = Time.time + 0.6f;
        nextThrow = Time.time + 1.5f;
        if (agent != null) agent.speed = 2.0f;
        BartenderGameManager.Instance?.RaiseAlert("¡Pelea en el bar! Sepáralos a golpes.");
        BartenderAudio.Play(BartenderSfx.Alert, transform.position);
        victim.OnAttackedBy(this);
    }

    /// <summary>Someone started hitting this customer: drunks and tough guys hit back, the rest run for the door.</summary>
    public void OnAttackedBy(BartenderCustomer attacker)
    {
        if (attacker == null || IsDown || State == BartenderCustomerState.Leaving || State == BartenderCustomerState.Brawling) return;
        if (IsDrunk || Random.value < 0.5f)
        {
            brawlTarget = attacker;
            State = BartenderCustomerState.Brawling;
            angry = true;
            SetFighting(true);
            nextBrawlHit = Time.time + 0.9f;
            nextThrow = Time.time + 2.5f;
            if (agent != null) agent.speed = 2.0f;
        }
        else
        {
            Trigger(FrustratedHash);
            Leave();
        }
    }

    /// <summary>Damage from another customer (a punch or a thrown glass). Not the player's fault, so no penalty for hitting.</summary>
    public void TakeBrawlDamage(int damage, BartenderCustomer attacker)
    {
        if (IsDown || Health <= 0) return;
        if (attacker != null)
        {
            Vector3 away = transform.position - attacker.transform.position; away.y = 0f;
            if (away.sqrMagnitude > 0.01f) lastPushDirection = away.normalized;
        }
        Health = Mathf.Max(0, Health - Mathf.Max(1, damage));
        Flash();
        UpdateHealthBar();
        if (State != BartenderCustomerState.Brawling && State != BartenderCustomerState.Leaving) OnAttackedBy(attacker);
        if (Health > 0) return;

        if (!IsDrunk) BartenderGameManager.Instance?.RegisterCustomerLost("¡Un cliente salió herido en la pelea!");
        KnockOut();
    }

    void UpdateBrawl()
    {
        // The fight is over when the opponent is down / gone, or (for the calm ones) when he stops fighting.
        if (brawlTarget == null || brawlTarget.IsDown || brawlTarget.State == BartenderCustomerState.Leaving
            || (!IsDrunk && brawlTarget.State != BartenderCustomerState.Brawling))
        {
            EndBrawl();
            return;
        }

        Vector3 toTarget = brawlTarget.transform.position - transform.position; toTarget.y = 0f;
        float distance = toTarget.magnitude;
        FaceDirection(toTarget);

        if (distance > BrawlReach)
        {
            MoveTo(brawlTarget.transform.position - toTarget.normalized * (BrawlReach * 0.8f));
            if (distance > ThrowMinDistance && distance < ThrowMaxDistance && Time.time >= nextThrow)
            {
                nextThrow = Time.time + ThrowCooldown;
                ThrowAt(brawlTarget.transform.position + Vector3.up * 1.1f);
            }
            return;
        }

        StopMoving();
        if (Time.time >= nextBrawlHit)
        {
            nextBrawlHit = Time.time + BrawlHitInterval;
            Trigger(AttackHash);
            BartenderAudio.Play(BartenderSfx.Hit, transform.position);
            brawlTarget.TakeBrawlDamage(1, this);
        }
    }

    void EndBrawl()
    {
        SetFighting(false);
        brawlTarget = null;
        if (IsDown || State == BartenderCustomerState.Leaving) return;
        if (IsDrunk) BecomeAggressive(null, false);     // now he goes after the bartender
        else
        {
            State = BartenderCustomerState.Arriving;     // calm customer walks back to his place at the bar
            if (agent != null) agent.speed = 1.5f;
            MoveTo(slotPosition);
        }
    }

    void SetFighting(bool fighting)
    {
        if (fighting == counted) return;
        counted = fighting;
        BartenderGameManager.Instance?.RegisterFighter(fighting);
    }

    void ThrowAt(Vector3 target)
    {
        Vector3 start = transform.position + Vector3.up * 1.45f + transform.forward * 0.35f;
        BartenderThrownGlass.Launch(start, target, this);
        Trigger(AttackHash);
    }

    void OnCollisionEnter(Collision collision)
    {
        // A glass thrown in a bar fight hurts whoever it hits, and is nobody's offence to the player.
        var thrown = collision.rigidbody != null ? collision.rigidbody.GetComponent<BartenderThrownGlass>() : null;
        if (thrown != null)
        {
            if (thrown.Thrower != this) { TakeBrawlDamage(1, thrown.Thrower); thrown.Shatter(); }
            return;
        }

        // Thrown / swung heavy objects count as a hit.
        if (collision.rigidbody != null && !collision.rigidbody.isKinematic && collision.relativeVelocity.magnitude > 3f
            && !collision.rigidbody.name.StartsWith("Fragmento"))   // glass shards are scenery, not a weapon
        {
            if (DebugLog) Debug.Log($"[CUST] {name} golpeado por {collision.rigidbody.name} a {collision.relativeVelocity.magnitude:F1} m/s en {transform.position} estado {State}");
            Hit();
        }
    }

    // ---- State helpers --------------------------------------------------------------------

    void OnPatienceExpired()
    {
        if (IsDrunk)
        {
            BecomeAggressive("¡Un borracho se enojó!");
        }
        else
        {
            BartenderGameManager.Instance?.RegisterCustomerLost();
            BartenderAudio.Play(BartenderSfx.Lost, transform.position);
            Trigger(FrustratedHash);
            Leave();
        }
    }

    void ChasePlayer()
    {
        var cam = Camera.main;
        if (cam == null) return;

        // The bartender is fenced in by the counter, so the drunk walks along the bar to the spot
        // right in front of the player and swings across it.
        Vector3 player = cam.transform.position;
        Vector3 front = new Vector3(player.x, transform.position.y, slotPosition.z - 0.35f);
        front.x = Mathf.Clamp(front.x, BarMinX, BarMaxX);
        MoveTo(front);

        Vector3 toPlayer = player - transform.position; toPlayer.y = 0f;
        FaceDirection(toPlayer);

        if (toPlayer.magnitude > ThrowMinDistance && toPlayer.magnitude < ThrowMaxDistance && Time.time >= nextThrow)
        {
            nextThrow = Time.time + ThrowCooldown;
            ThrowAt(player + Vector3.down * 0.2f);
        }

        if (toPlayer.magnitude <= AttackDistance && Time.time >= nextAttack)
        {
            nextAttack = Time.time + AttackCooldown;
            Trigger(AttackHash);
            BartenderGameManager.Instance?.DamageResistance(AttackDamage);
            BartenderAudio.Play(BartenderSfx.Hurt, transform.position);
        }
    }

    void Leave()
    {
        if (DebugLog) Debug.Log($"[CUST] {name} Leave() desde {State} paciencia={patience:F1} t={Time.time:F1}\n{System.Environment.StackTrace}");
        SetFighting(false);
        brawlTarget = null;
        State = BartenderCustomerState.Leaving;
        spawner?.ReleaseSlot(slotIndex);
        if (agent != null) agent.speed = 1.8f;
        MoveTo(exitPosition);
    }

    void OnDestroy()
    {
        SetFighting(false);
        if (heldGlass != null) Destroy(heldGlass.gameObject);   // it leaves the bar with him
        if (DebugLog) Debug.Log($"[CUST] {name} destruido en estado {State} t={Time.time:F1} escena={gameObject.scene.name}");
    }

    void Remove()
    {
        spawner?.Unregister(this);
        Destroy(gameObject);
    }

    // ---- Movement (NavMesh, with a straight-line fallback when no NavMesh is baked) -------

    void MoveTo(Vector3 target)
    {
        if (agent != null && agent.isOnNavMesh)
        {
            agent.isStopped = false;
            agent.SetDestination(target);
            return;
        }
        if (!warnedNoNavMesh)
        {
            warnedNoNavMesh = true;
            Debug.LogWarning("BartenderCustomer: no NavMesh under the agent, using straight-line fallback. Bake the NavMesh.", this);
        }
        manualTarget = target;
        useManual = true;
    }

    Vector3 manualTarget;
    bool useManual;

    // Doubles over while throwing up (applied on top of the animation).
    void BendWhileVomiting()
    {
        if (Time.time >= vomitUntil || animator == null || !animator.isHuman || !animator.enabled) return;
        float k = Mathf.Sin(Mathf.Clamp01(1f - (vomitUntil - Time.time) / VomitBendSeconds) * Mathf.PI);   // in and out
        Vector3 axis = transform.right;
        var spine = animator.GetBoneTransform(HumanBodyBones.Spine);
        var chest = animator.GetBoneTransform(HumanBodyBones.Chest);
        var head = animator.GetBoneTransform(HumanBodyBones.Head);
        if (spine != null) spine.rotation = Quaternion.AngleAxis(28f * k, axis) * spine.rotation;
        if (chest != null) chest.rotation = Quaternion.AngleAxis(18f * k, axis) * chest.rotation;
        if (head != null) head.rotation = Quaternion.AngleAxis(20f * k, axis) * head.rotation;
    }

    void LateUpdate()
    {
        PlaceHeldGlass();
        BendWhileVomiting();
        if (useManual && !(agent != null && agent.isOnNavMesh))
        {
            transform.position = Vector3.MoveTowards(transform.position, manualTarget, (agent != null ? agent.speed : 1.5f) * Time.deltaTime);
            Vector3 dir = manualTarget - transform.position; dir.y = 0f;
            if (dir.sqrMagnitude > 0.001f) FaceDirection(dir);
        }

        // Health bar always faces the player.
        if (healthBar != null && healthBar.gameObject.activeSelf && Camera.main != null)
        {
            Vector3 look = healthBar.position - Camera.main.transform.position;
            look.y = 0f;
            if (look.sqrMagnitude > 0.001f) healthBar.rotation = Quaternion.LookRotation(look);
        }
    }

    bool Reached(Vector3 target)
    {
        Vector3 d = target - transform.position; d.y = 0f;
        if (d.magnitude <= ArriveDistance) return true;
        if (agent != null && agent.isOnNavMesh && !agent.pathPending)
        {
            if (agent.remainingDistance <= ArriveDistance) return true;
            // The target sits slightly off the NavMesh: the agent stops at the closest reachable point.
            if (d.magnitude <= ArriveDistance * 2f && agent.velocity.sqrMagnitude < 0.01f) return true;
        }
        return false;
    }

    void StopMoving()
    {
        useManual = false;
        if (agent != null && agent.isOnNavMesh) agent.isStopped = true;
    }

    void FaceDirection(Vector3 dir)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) return;
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 6f * Time.deltaTime);
    }

    // ---- Damage feedback ------------------------------------------------------------------

    void Flash()
    {
        FlashAll(new Color(1f, 0.15f, 0.12f));
        flashUntil = Time.time + FlashSeconds;
    }

    void ApplyTint(Color color) => TintClothes(renderers, color);

    /// <summary>Tints only the mannequin's suit material (M_Body*); other characters (Mixamo) are left untouched.</summary>
    public static void TintClothes(Renderer[] targets, Color color)
    {
        if (targets == null) return;
        var block = new MaterialPropertyBlock();
        foreach (var r in targets)
        {
            if (r == null || r is LineRenderer || r.gameObject.name.StartsWith("Barra de vida")) continue;
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] != null && mats[i].name.StartsWith("M_Body"))   // only the mannequin's suit; real characters keep their own look
                {
                    r.GetPropertyBlock(block, i);
                    block.SetColor("_BaseColor", color);
                    block.SetColor("_Color", color);
                    r.SetPropertyBlock(block, i);
                }
                else r.SetPropertyBlock(null, i);
            }
        }
    }

    void FlashAll(Color color)
    {
        if (renderers == null) return;
        var block = new MaterialPropertyBlock();
        foreach (var r in renderers)
        {
            if (r == null || r is LineRenderer || r.gameObject.name.StartsWith("Barra de vida")) continue;
            for (int i = 0; i < r.sharedMaterials.Length; i++)
            {
                r.GetPropertyBlock(block, i);
                block.SetColor("_BaseColor", color);
                block.SetColor("_Color", color);
                r.SetPropertyBlock(block, i);
            }
        }
    }

    void BuildHealthBar()
    {
        float top = 1.9f;
        if (renderers != null && renderers.Length > 0)
        {
            float max = float.MinValue;
            foreach (var r in renderers) if (r != null) max = Mathf.Max(max, r.bounds.max.y);
            if (max > float.MinValue) top = max - transform.position.y;
        }

        var root = new GameObject("Barra de vida");
        healthBar = root.transform;
        healthBar.SetParent(transform, false);
        healthBar.localPosition = new Vector3(0f, top + 0.22f, 0f);
        healthBar.gameObject.SetActive(false);   // only shown once the customer has been hurt

        MakeBarPart(healthBar, "Fondo", new Color(0.08f, 0.08f, 0.1f), new Vector3(0.5f, 0.07f, 0.01f), 0f);
        healthFill = MakeBarPart(healthBar, "Relleno", new Color(0.3f, 0.85f, 0.35f), new Vector3(0.46f, 0.045f, 0.012f), -0.002f);
    }

    static Transform MakeBarPart(Transform parent, string name, Color color, Vector3 scale, float z)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "Barra de vida " + name;
        var collider = go.GetComponent<Collider>();
        if (collider != null) Destroy(collider);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(0f, 0f, z);
        go.transform.localScale = scale;
        var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
        var mat = new Material(shader) { color = color };
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go.transform;
    }

    void UpdateHealthBar()
    {
        if (healthBar == null || healthFill == null) return;
        healthBar.gameObject.SetActive(Health < MaxHealth && Health > 0);
        float fraction = MaxHealth <= 0 ? 0f : (float)Health / MaxHealth;
        const float fullWidth = 0.46f;
        healthFill.localScale = new Vector3(Mathf.Max(0.001f, fullWidth * fraction), healthFill.localScale.y, healthFill.localScale.z);
        healthFill.localPosition = new Vector3(-(fullWidth - fullWidth * fraction) * 0.5f, 0f, healthFill.localPosition.z);
        var color = Color.Lerp(new Color(0.9f, 0.2f, 0.18f), new Color(0.3f, 0.85f, 0.35f), fraction);
        var r = healthFill.GetComponent<Renderer>();
        r.sharedMaterial.color = color;
        if (r.sharedMaterial.HasProperty("_BaseColor")) r.sharedMaterial.SetColor("_BaseColor", color);
    }

    // ---- Animation ------------------------------------------------------------------------

    void UpdateAnimator()
    {
        if (animator == null) return;
        bool moving = State == BartenderCustomerState.Arriving || State == BartenderCustomerState.Leaving || State == BartenderCustomerState.Aggressive;
        SetBool(WalkingHash, moving);
    }

    void SetBool(int hash, bool value)
    {
        if (animator == null) return;
        foreach (var p in animator.parameters)
            if (p.nameHash == hash) { animator.SetBool(hash, value); return; }
    }

    void Trigger(int hash)
    {
        if (animator == null) return;
        foreach (var p in animator.parameters)
            if (p.nameHash == hash) { animator.SetTrigger(hash); return; }
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = angry ? Color.red : Color.yellow;
        Gizmos.DrawWireSphere(transform.position + Vector3.up * 2.1f, 0.12f);
    }
}
