using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// Keyboard + mouse player for playing in the Unity editor without a headset. It replaces the VR rig and is created
/// again every time the bar scene loads (retry, next level, back to menu).
/// WASD walk, Shift run, Space jump, mouse look, E grab / put down, click = use the equipped tool or press a dispenser.
/// </summary>
[DisallowMultipleComponent]
public sealed class BartenderDesktopPlayer : MonoBehaviour
{
    /// <summary>The player on this device (online: the one whose pose is sent to the room).</summary>
    public static BartenderDesktopPlayer Local { get; private set; }

    const string BarScene = "BartenderKoreanBar";
    const float Height = 1.7f;
    const float EyeHeight = 1.62f;
    const float WalkSpeed = 3.0f;
    const float RunSpeed = 5.0f;
    const float JumpHeight = 0.9f;
    const float MouseSensitivity = 0.12f;
    const float GrabRange = 2.6f;
    const float HoldDistance = 0.7f;

    CharacterController controller;
    Transform view;
    float pitch, verticalSpeed, nextSwing, helpUntil, nextKick, nextAssistCheck;
    bool heldIsLimb;          // dragging a limp body: it follows the hand loosely instead of being locked to it
    bool grabbableInSight;
    bool cursorLocked;

    // Sitting down with the patrons.
    BartenderSeat seat;
    bool sitting;
    float seatYaw;
    const float SeatedEyeHeight = 1.12f;
    const float SeatReach = 2.0f;

    public bool IsSitting => sitting;

    Rigidbody held;
    Collider[] heldColliders;
    int[] heldLayers;   // original layers: a held object is moved to "Ignore Raycast" so it never blocks the crosshair
    bool heldWasKinematic;
    float heldDistance;

    // Context actions: what E would do right now, shown under the crosshair ("E: Servir Soju").
    const float CustomerReach = 3.0f;
    const float DispenserReach = 2.3f;
    const float GrabSeconds = 0.22f;
    bool busy;                          // an automatic action (pouring, handing over) is playing
    float busySince;                    // watchdog: a routine that dies half-way must not lock the hands forever
    string prompt;
    string grabPrompt;
    BartenderCustomer focusCustomer;
    BartenderDispenser focusDispenser;
    BartenderDispenser[] dispensers;
    float grabProgress = 1f;
    Vector3 grabFrom;

    public bool IsBusy => busy;
    public string Prompt => prompt;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Register()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    // Pressing Play with the bar already open: make sure the first scene gets a player too.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void CreateForInitialScene() => TryCreate(SceneManager.GetActiveScene());

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => TryCreate(scene);


    static void TryCreate(Scene scene)
    {
        if (scene.name != BarScene) return;
        if (FindFirstObjectByType<BartenderDesktopPlayer>() != null) return;

        var rig = GameObject.Find("XR Origin (VR)");
        Vector3 spawn = rig != null ? rig.transform.position : new Vector3(-1.77f, 0f, -2.72f);
        float yaw = rig != null ? rig.transform.eulerAngles.y : 0f;
        if (rig != null) rig.SetActive(false);

        var player = new GameObject("Jugador (teclado y raton)");
        player.transform.SetPositionAndRotation(spawn + Vector3.up * 0.05f, Quaternion.Euler(0f, yaw, 0f));
        player.AddComponent<BartenderDesktopPlayer>();
    }

    void Awake()
    {
        Local = this;
        controller = gameObject.AddComponent<CharacterController>();
        controller.height = Height;
        controller.radius = 0.25f;
        controller.center = new Vector3(0f, Height * 0.5f, 0f);
        controller.stepOffset = 0.3f;
        controller.slopeLimit = 45f;
        controller.skinWidth = 0.03f;

        // The imported room shell has triangles across the doorway; the scene has its own invisible walls and floor.
        var room = GameObject.Find("Interior Korean Bar");
        if (room != null)
            foreach (var shell in room.GetComponentsInChildren<MeshCollider>(true))
                if (shell.gameObject.name.StartsWith("polySurface", System.StringComparison.OrdinalIgnoreCase))
                    Physics.IgnoreCollision(controller, shell, true);

        var cameraObject = new GameObject("Camara del jugador");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.SetParent(transform, false);
        cameraObject.transform.localPosition = new Vector3(0f, EyeHeight, 0f);
        var cam = cameraObject.AddComponent<Camera>();
        cam.nearClipPlane = 0.03f;
        cam.fieldOfView = 75f;
        cameraObject.AddComponent<AudioListener>();
        view = cameraObject.transform;
        helpUntil = Time.unscaledTime + 7f;
        SetCursor(false);
    }

    void OnDestroy()
    {
        if (Local == this) Local = null;
        if (seat != null) seat.Occupied = false;
        if (held != null) Drop(false);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    void Update()
    {
        if ((Keyboard.current == null || Mouse.current == null) && !BartenderTouch.Active) return;

        var game = BartenderGameManager.Instance;
        bool playing = game == null || game.State == BartenderGameState.Playing || game.State == BartenderGameState.Lobby;
        // Playing: mouse captured for looking around. Menus / pause / end screens: free cursor.
        if (playing != cursorLocked) SetCursor(playing);

        if (Keyboard.current != null && Keyboard.current.hKey.wasPressedThisFrame) helpUntil = helpUntil > Time.unscaledTime ? 0f : Time.unscaledTime + 30f;
        if (!playing) return;

        if (sitting)
        {
            LookSeated();
            // Any movement key, jump or E gets you back on your feet.
            var k = Keyboard.current;
            if (BartenderTouch.Action || BartenderTouch.Jump || BartenderTouch.Move.sqrMagnitude > 0.25f
                || (k != null && (k.eKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame
                || k.aKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame))) Stand();
            return;
        }

        // A pour / hand-over / drink coroutine can be cut short (customer knocked out mid-way, glass destroyed...);
        // before, `busy` then stayed true and you could never grab anything again. No routine lasts this long.
        if (busy && Time.time - busySince > 8f)
        {
            busy = false;
            drinking = false;
            if (held != null && held.GetComponent<BartenderDrinkGlass>() is BartenderDrinkGlass g && g.IsTaken) held = null;
        }

        var gm = BartenderGameManager.Instance;
        if (gm != null && (gm.PassedOut || gm.KnockedOut)) return;   // blacked out: no input until you come round

        Look();
        Move();

        UpdateFocus();
        if (KeyDown(Keyboard.current?.rKey, BartenderTouch.Drink) && !busy && HeldGlassWithDrink() != null) StartCoroutine(DrinkRoutine());
        if (KeyDown(Keyboard.current?.eKey, BartenderTouch.Action) && !busy)
        {
            if (held != null && focusCustomer != null) StartCoroutine(HandOverRoutine(focusCustomer));
            else if (held != null && focusDispenser != null) StartCoroutine(AutoPourRoutine(focusDispenser));
            else if (held != null) Drop(true);
            else if (FridgeInView() is BartenderFridge fridge)
                GrabBody(fridge.TakeBeer(view.position + view.forward * HoldDistance), false);
            else if (!TryGrab()) TrySit();
        }
        else if (held != null && !busy && (KeyDown(Keyboard.current?.qKey, BartenderTouch.Throw) || (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame)))
            Throw();
        if (KeyDown(Keyboard.current?.fKey, BartenderTouch.Kick) && Time.time >= nextKick) Kick();
        if (held == null) HandleTool();
        var inv = BartenderInventory.Instance;
        customerInReach = held == null && inv != null && CustomerInReach(inv.Info) != null;
        if (Time.time >= nextAssistCheck)
        {
            nextAssistCheck = Time.time + 0.15f;
            bool limbTarget = false;
            var target = held == null ? FindGrabTarget(out limbTarget) : null;
            grabbableInSight = target != null;
            grabPrompt = target == null ? null
                : limbTarget ? "E: Arrastrar"
                : target.GetComponent<BartenderDrinkGlass>() != null ? "E: Tomar vaso"
                : "E: Agarrar";
        }
    }

    void FixedUpdate()
    {
        if (held == null || view == null) return;

        if (heldIsLimb)
        {
            // Dragging a limp body: pull the grabbed limb towards the hand at waist height; the rest follows by its joints.
            Vector3 dragPoint = view.position + view.forward * 0.9f + Vector3.down * 0.75f;
            held.linearVelocity = Vector3.ClampMagnitude((dragPoint - held.position) * 10f, 8f);
            return;
        }

        // Keep the held object in front of the hand, but never push it into a wall.
        float distance = HoldDistance;
        var hits = Physics.RaycastAll(view.position, view.forward, HoldDistance + 0.15f, ~0, QueryTriggerInteraction.Ignore);
        foreach (var hit in hits)
        {
            if (hit.collider.transform.IsChildOf(held.transform) || hit.collider.transform.IsChildOf(transform)) continue;
            distance = Mathf.Min(distance, Mathf.Max(0.3f, hit.distance - 0.12f));
        }
        heldDistance = Mathf.Lerp(heldDistance, distance, 0.5f);
        Vector3 target = view.position + view.forward * heldDistance + view.up * -0.18f + view.right * 0.1f;
        if (drinking)
        {
            // At the mouth, tipped towards you.
            held.MovePosition(Vector3.Lerp(held.position, view.position + view.forward * 0.16f + view.up * -0.07f, 0.35f));
            held.MoveRotation(Quaternion.Euler(0f, view.eulerAngles.y, 0f) * Quaternion.Euler(-60f, 0f, 0f));
            return;
        }
        if (grabProgress < 1f)
        {
            // Just picked up: glide into the hand instead of teleporting.
            grabProgress = Mathf.Min(1f, grabProgress + Time.fixedDeltaTime / GrabSeconds);
            target = Vector3.Lerp(grabFrom, target, Mathf.SmoothStep(0f, 1f, grabProgress));
        }
        held.MovePosition(target);
        held.MoveRotation(Quaternion.Euler(0f, view.eulerAngles.y, 0f));
    }

    // ---- Movement -------------------------------------------------------------------------

    void SetCursor(bool locked)
    {
        cursorLocked = locked;
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    static bool KeyDown(UnityEngine.InputSystem.Controls.KeyControl key, bool touch) => touch || (key != null && key.wasPressedThisFrame);

    // Mouse delta (scaled) + touch drag (already in degrees).
    static Vector2 LookInput()
    {
        Vector2 look = Mouse.current != null ? Mouse.current.delta.ReadValue() * MouseSensitivity : Vector2.zero;
        // Finger up = look up, same as the mouse (the old minus sign inverted the vertical axis on phones).
        look += BartenderTouch.Look;
        return look;
    }

    void Look()
    {
        Vector2 look = LookInput();
        float drunk = DrunkEffect;
        // Drunk: the view sways (slow roll and drifting yaw) and the mouse responds a bit less.
        look *= 1f - 0.3f * drunk;
        float t = Time.time;
        float swayYaw = Mathf.Sin(t * 0.9f) * 22f * drunk * Time.deltaTime;
        transform.Rotate(Vector3.up, look.x + swayYaw, Space.World);
        pitch = Mathf.Clamp(pitch - look.y + Mathf.Sin(t * 1.3f) * 9f * drunk * Time.deltaTime, -80f, 80f);
        float roll = Mathf.Sin(t * 0.7f) * 7f * drunk;
        view.localRotation = Quaternion.Euler(pitch, 0f, roll);
    }

    static float DrunkEffect => BartenderGameManager.Instance != null ? BartenderGameManager.Instance.DrunkEffect : 0f;

    void Move()
    {
        var k = Keyboard.current;
        Vector2 input = BartenderTouch.Move;
        if (k != null)
        {
            if (k.wKey.isPressed || k.upArrowKey.isPressed) input.y += 1f;
            if (k.sKey.isPressed || k.downArrowKey.isPressed) input.y -= 1f;
            if (k.dKey.isPressed || k.rightArrowKey.isPressed) input.x += 1f;
            if (k.aKey.isPressed || k.leftArrowKey.isPressed) input.x -= 1f;
        }
        input = Vector2.ClampMagnitude(input, 1f);

        float speed = k != null && k.leftShiftKey.isPressed ? RunSpeed : WalkSpeed;
        Vector3 move = (transform.right * input.x + transform.forward * input.y) * speed;
        // Drunk: you stagger sideways while walking.
        if (input.sqrMagnitude > 0.01f) move += transform.right * (Mathf.Sin(Time.time * 1.7f) * 1.2f * DrunkEffect);

        if (controller.isGrounded && verticalSpeed < 0f) verticalSpeed = -1f;
        if (controller.isGrounded && ((k != null && k.spaceKey.wasPressedThisFrame) || BartenderTouch.Jump)) verticalSpeed = Mathf.Sqrt(2f * -Physics.gravity.y * JumpHeight);
        verticalSpeed += Physics.gravity.y * Time.deltaTime;
        move.y = verticalSpeed;
        controller.Move(move * Time.deltaTime);
    }

    // ---- Grabbing -------------------------------------------------------------------------

    // Aim assist: the grabbable closest to where you look wins, with a generous cone that grows for big things
    // (a body, a sofa cushion) and never lets a wall in between. No need to put the crosshair exactly on it.
    Rigidbody FindGrabTarget(out bool limb)
    {
        limb = false;
        Rigidbody best = null;
        float bestScore = float.MaxValue;

        foreach (var grab in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (!(grab is BartenderDrinkGlass || grab is BartenderBreakableBottle || grab is BartenderStirSpoon || grab is BartenderGrabbable)) continue;
            var body = grab.GetComponent<Rigidbody>();
            if (body == null || body == held) continue;
            Score(body, grab.transform, ref best, ref bestScore, ref limb, false);
        }
        foreach (var bone in BartenderRagdollBone.All)
        {
            if (bone == null || bone.Body == null) continue;
            Score(bone.Body, bone.transform, ref best, ref bestScore, ref limb, true);
        }
        return best;
    }

    void Score(Rigidbody body, Transform owner, ref Rigidbody best, ref float bestScore, ref bool limb, bool isLimb)
    {
        var collider = owner.GetComponentInChildren<Collider>();
        Vector3 center = collider != null ? collider.bounds.center : owner.position;
        float radius = collider != null ? Mathf.Min(0.45f, collider.bounds.extents.magnitude) : 0.1f;
        Vector3 to = center - view.position;
        float distance = to.magnitude;
        if (distance > GrabRange || distance < 0.05f) return;

        float tolerance = Mathf.Max(7f, Mathf.Rad2Deg * Mathf.Atan2(radius + 0.12f, distance));
        float angle = Vector3.Angle(view.forward, to);
        if (angle > tolerance) return;
        // Something solid in between (a wall, the counter's far side)?
        if (Physics.Linecast(view.position, center, out var block, ~0, QueryTriggerInteraction.Ignore)
            && !block.collider.transform.IsChildOf(owner.root) && block.collider.attachedRigidbody != body) return;

        float score = angle / tolerance + distance * 0.04f;
        if (score >= bestScore) return;
        bestScore = score;
        best = body;
        limb = isLimb;
    }

    bool TryGrab()
    {
        var body = FindGrabTarget(out bool limb);
        if (body == null) return false;
        GrabBody(body, limb);
        return true;
    }

    void GrabBody(Rigidbody body, bool limb)
    {
        held = body;
        grabProgress = limb ? 1f : 0f;
        grabFrom = body.position;
        heldIsLimb = limb;
        heldWasKinematic = body.isKinematic;
        heldColliders = body.GetComponentsInChildren<Collider>();
        heldLayers = new int[heldColliders.Length];
        for (int i = 0; i < heldColliders.Length; i++)
        {
            Physics.IgnoreCollision(controller, heldColliders[i], true);   // the object can never shove the player
            heldLayers[i] = heldColliders[i].gameObject.layer;
            heldColliders[i].gameObject.layer = 2;                          // Ignore Raycast
        }
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        if (!limb) body.isKinematic = true;                                 // limbs stay physical: the rest of the body trails behind
        heldDistance = limb ? Vector3.Distance(view.position, body.position) : HoldDistance;
    }

    // ---- Context actions ------------------------------------------------------------------

    // Works out what E does right now and the prompt shown for it.
    void UpdateFocus()
    {
        focusCustomer = null;
        focusDispenser = null;
        if (busy) { prompt = null; return; }
        var glass = held != null && !heldIsLimb ? held.GetComponent<BartenderDrinkGlass>() : null;
        if (glass != null)
        {
            if (!glass.IsEmpty) focusCustomer = CustomerInView();
            if (focusCustomer != null) { prompt = $"E: Entregar a cliente ({focusCustomer.DrinkName})"; return; }
            focusDispenser = DispenserInView();
            if (focusDispenser != null) { prompt = $"E: Servir {DispenserName(focusDispenser)}"; return; }
            prompt = glass.IsEmpty ? "Mira un dispensador para servir · E: Soltar" : "Mira a un cliente para entregar · R: Beber · E: Soltar";
            return;
        }
        if (held != null) { prompt = heldIsLimb ? "E: Soltar" : "E: Soltar · Q: Lanzar"; return; }
        prompt = held == null && FridgeInView() != null ? "E: Sacar una cerveza del refri" : grabPrompt;
    }

    static string DispenserName(BartenderDispenser dispenser) => dispenser.name.Replace("Dispensador ", "");

    // The waiting customer closest to the centre of the view, within reach.
    BartenderCustomer CustomerInView()
    {
        var spawner = BartenderCustomerSpawner.Instance;
        if (spawner == null) return null;
        BartenderCustomer best = null;
        float bestAngle = float.MaxValue;
        foreach (var c in spawner.Customers)
        {
            if (c == null || !c.IsWaiting) continue;
            Vector3 to = c.transform.position + Vector3.up * 1.2f - view.position;
            float distance = to.magnitude;
            if (distance > CustomerReach) continue;
            float angle = Vector3.Angle(view.forward, to);
            if (angle > Mathf.Max(10f, Mathf.Rad2Deg * Mathf.Atan2(0.5f, distance))) continue;
            if (angle < bestAngle) { bestAngle = angle; best = c; }
        }
        return best;
    }

    const float FridgeReach = 2.2f;

    // The fridge you are looking at, close enough to reach in (empty hands only).
    BartenderFridge FridgeInView()
    {
        if (held != null) return null;
        foreach (var f in BartenderFridge.All)
        {
            if (f == null) continue;
            Vector3 to = f.Center - view.position;
            float distance = to.magnitude;
            if (distance > FridgeReach) continue;
            if (Vector3.Angle(view.forward, to) < Mathf.Max(14f, Mathf.Rad2Deg * Mathf.Atan2(0.45f, distance))) return f;
        }
        return null;
    }

    BartenderDispenser DispenserInView()
    {
        if (dispensers == null || dispensers.Length == 0) dispensers = FindObjectsByType<BartenderDispenser>(FindObjectsSortMode.None);
        BartenderDispenser best = null;
        float bestAngle = float.MaxValue;
        foreach (var d in dispensers)
        {
            if (d == null || d.Spout == null) continue;
            Vector3 to = d.Spout.position + Vector3.down * 0.1f - view.position;
            float distance = to.magnitude;
            if (distance > DispenserReach) continue;
            float angle = Vector3.Angle(view.forward, to);
            if (angle > Mathf.Max(8f, Mathf.Rad2Deg * Mathf.Atan2(0.16f, distance))) continue;
            if (angle < bestAngle) { bestAngle = angle; best = d; }
        }
        return best;
    }

    Vector3 HandPoint => view.position + view.forward * HoldDistance + view.up * -0.18f + view.right * 0.1f;

    System.Collections.IEnumerator Glide(Rigidbody body, System.Func<Vector3> target, float seconds)
    {
        Vector3 from = body.position;
        for (float t = 0f; t < 1f; t += Time.deltaTime / seconds)
        {
            if (body == null) yield break;
            body.position = Vector3.Lerp(from, target(), Mathf.SmoothStep(0f, 1f, t));
            yield return null;
        }
        if (body != null) body.position = target();
    }

    // How full to pour: exactly what the most urgent customer who wants this tap asked for (half for a sangría).
    static float PourGoal(BartenderDrinkGlass glass, BartenderDispenser dispenser)
    {
        string tap = DispenserName(dispenser);
        BartenderCustomer best = null;
        var spawner = BartenderCustomerSpawner.Instance;
        if (spawner != null)
            foreach (var c in spawner.Customers)
            {
                if (c == null || !c.IsWaiting) continue;
                bool usable = c.DrinkName == tap || (c.DrinkName == "Sangría" && (tap == "Vino tinto" || tap == "Refresco"));
                if (usable && (best == null || c.Patience01 < best.Patience01)) best = c;
            }
        float wobble = Random.Range(-0.14f, 0.14f) * DrunkEffect;   // drunk hands miss the mark
        if (best == null) return Mathf.Max(glass.Fill01, 0.6f);
        if (best.DrinkName == "Sangría") return Mathf.Min(best.TargetFill, glass.Fill01 + best.TargetFill * 0.5f) + wobble;
        return best.TargetFill + wobble;
    }

    /// <summary>E at a dispenser with a glass: the glass goes under the spout, fills to the order and comes back.</summary>
    System.Collections.IEnumerator AutoPourRoutine(BartenderDispenser dispenser)
    {
        busy = true;
        busySince = Time.time;
        var body = held;
        var glass = body.GetComponent<BartenderDrinkGlass>();
        Release(body, Vector3.zero, Vector3.zero, 0f);
        body.isKinematic = true;
        Vector3 under = dispenser.Spout.position + Vector3.down * 0.25f;
        yield return Glide(body, () => under, 0.3f);
        if (glass == null || body == null) { busy = false; yield break; }
        glass.TrySnapUnderSpout(dispenser);

        float goal = PourGoal(glass, dispenser);
        if (glass.Fill01 < goal - 0.005f)
        {
            dispenser.SimulateHold(true);
            float end = Time.time + 6f;
            while (glass != null && glass.Fill01 < goal && Time.time < end) yield return null;
            dispenser.SimulateHold(false);
        }
        yield return new WaitForSeconds(0.15f);
        if (body != null)
        {
            yield return Glide(body, () => HandPoint, 0.3f);
            GrabBody(body, false);
            grabProgress = 1f;
        }
        busy = false;
    }

    /// <summary>E at a waiting customer with a drink: the glass travels to their hand and they take it.</summary>
    System.Collections.IEnumerator HandOverRoutine(BartenderCustomer customer)
    {
        busy = true;
        busySince = Time.time;
        var body = held;
        var glass = body.GetComponent<BartenderDrinkGlass>();
        Release(body, Vector3.zero, Vector3.zero, 0f);
        body.isKinematic = true;
        var hands = customer.GetComponentInChildren<BartenderNpcHands>();
        Vector3 lastPalm = body.position;
        System.Func<Vector3> palm = () => lastPalm = customer == null || customer.IsDown ? lastPalm
            : hands != null ? hands.PalmCenter
            : customer.transform.position + Vector3.up * 1.1f + customer.transform.forward * 0.3f;
        yield return Glide(body, palm, 0.35f);

        var orders = FindFirstObjectByType<BartenderOrderManager>();
        bool handled = customer != null && orders != null && orders.TryComplete(glass, customer);
        if (!handled && glass != null && customer != null)
            BartenderGameManager.Instance?.RaiseAlert($"Le falta: llena el vaso al {Mathf.RoundToInt(customer.TargetFill * 100f)}%");
        if (body != null && glass != null && !glass.IsTaken)
        {
            // Not taken (too little, or the wrong drink was poured out): it comes back to your hand.
            yield return Glide(body, () => HandPoint, 0.3f);
            GrabBody(body, false);
            grabProgress = 1f;
        }
        busy = false;
    }

    BartenderDrinkGlass HeldGlassWithDrink()
    {
        var glass = held != null && !heldIsLimb ? held.GetComponent<BartenderDrinkGlass>() : null;
        return glass != null && !glass.IsEmpty ? glass : null;
    }

    bool drinking;

    /// <summary>R with a full glass: raise it to your mouth, drink it, lower it (restores resistance, makes you drunk).</summary>
    System.Collections.IEnumerator DrinkRoutine()
    {
        busy = true;
        busySince = Time.time;
        drinking = true;
        var glass = HeldGlassWithDrink();
        float total = 0f;
        for (float t = 0f; t < 1.4f && glass != null; t += Time.deltaTime)
        {
            if (t > 0.35f && t < 1.1f) total += glass.Sip(1.4f * Time.deltaTime);
            yield return null;
        }
        drinking = false;
        BartenderGameManager.Instance?.RegisterPlayerDrink(total);
        busy = false;
    }

    // Test hooks.
    public void DrinkForTest() => StartCoroutine(DrinkRoutine());
    public void HoldForTest(Rigidbody body) => GrabBody(body, false);
    public void ServeAtForTest(BartenderDispenser dispenser) => StartCoroutine(AutoPourRoutine(dispenser));
    public void HandOverForTest(BartenderCustomer customer) => StartCoroutine(HandOverRoutine(customer));

    // ---- Kicking --------------------------------------------------------------------------

    // F: kick whatever lies at your feet in front of you (a knocked-out customer, a glass, ...).
    void Kick()
    {
        nextKick = Time.time + 0.5f;
        Vector3 forward = Vector3.ProjectOnPlane(view.forward, Vector3.up).normalized;
        Vector3 center = transform.position + forward * 0.9f + Vector3.up * 0.35f;
        var hits = Physics.OverlapSphere(center, 0.75f, ~0, QueryTriggerInteraction.Ignore);
        bool kicked = false;

        // A standing customer in front of you takes the kick like a punch (before it only pushed loose
        // rigidbodies, so kicking a person did nothing at all).
        var fists = new BartenderToolInfo("Patada", 2, 1.6f, 0.3f, 0.5f, 0f);
        var target = CustomerInReach(fists);
        if (target != null)
        {
            target.Hit(fists.damage, transform.position);
            kicked = true;
        }

        foreach (var hit in hits)
        {
            var body = hit.attachedRigidbody;
            if (body == null || body.isKinematic || body == held) continue;
            body.AddForce(forward * 6f + Vector3.up * 2.5f, ForceMode.VelocityChange);
            kicked = true;
        }
        if (kicked) BartenderAudio.Play(BartenderSfx.Hit, center, 0.8f);
    }

    // Walking into a limp body or a loose glass shoves it (the CharacterController does not do this by itself).
    void OnControllerColliderHit(ControllerColliderHit hit)
    {
        var body = hit.collider.attachedRigidbody;
        if (body == null || body.isKinematic || body == held) return;
        if (hit.moveDirection.y < -0.3f) return;   // standing on top of it
        body.AddForceAtPosition(hit.moveDirection * 1.2f, hit.point, ForceMode.Impulse);
    }

    // ---- Sitting --------------------------------------------------------------------------

    // E with nothing to grab: sit on the free seat you are facing (chair, stool or sofa cushion).
    void TrySit()
    {
        Vector3 forward = Vector3.ProjectOnPlane(view.forward, Vector3.up).normalized;
        BartenderSeat best = null;
        float bestDistance = float.MaxValue;
        foreach (var candidate in BartenderSeat.All)
        {
            if (candidate == null || candidate.Occupied) continue;
            Vector3 d = candidate.transform.position - transform.position; d.y = 0f;
            float distance = d.magnitude;
            if (distance > SeatReach || distance < 0.01f) continue;
            if (Vector3.Dot(forward, d / distance) < 0.35f) continue;      // it has to be in front of you
            if (distance < bestDistance) { bestDistance = distance; best = candidate; }
        }
        if (best != null) Sit(best);
    }

    public void Sit(BartenderSeat target)
    {
        if (sitting || target == null) return;
        if (held != null) Drop(false);
        seat = target;
        seat.Occupied = true;
        sitting = true;
        controller.enabled = false;
        seatYaw = target.transform.eulerAngles.y;
        transform.SetPositionAndRotation(target.FloorPosition, Quaternion.Euler(0f, seatYaw, 0f));
        view.localPosition = new Vector3(0f, SeatedEyeHeight, 0f);
        pitch = 0f;
        view.localRotation = Quaternion.identity;
        var game = BartenderGameManager.Instance;
        if (game != null) { game.Resting = true; game.RaiseAlert("Te sientas a descansar: recuperas resistencia."); }
    }

    public void Stand()
    {
        if (!sitting) return;
        sitting = false;
        // Step out behind the seat (the front is usually a table).
        Vector3 exit = seat.FloorPosition - seat.transform.forward * 0.75f;
        seat.Occupied = false;
        seat = null;
        transform.position = exit + Vector3.up * 0.05f;
        controller.enabled = true;
        view.localPosition = new Vector3(0f, EyeHeight, 0f);
        var game = BartenderGameManager.Instance;
        if (game != null) game.Resting = false;
    }

    // Seated: you can look around (limited turn) but not walk.
    void LookSeated()
    {
        Vector2 look = LookInput();
        float yaw = seatYaw + Mathf.Clamp(Mathf.DeltaAngle(seatYaw, transform.eulerAngles.y) + look.x, -100f, 100f);
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        pitch = Mathf.Clamp(pitch - look.y, -60f, 60f);
        view.localRotation = Quaternion.Euler(pitch, 0f, 0f);
    }

    /// <summary>Puts the object down gently. A glass near a spout (or the one you point at) snaps under it.</summary>
    void Drop(bool snap)
    {
        if (held == null) return;
        var body = held;
        var glass = body.GetComponent<BartenderDrinkGlass>();
        Release(body, Vector3.zero, Vector3.zero, 0f);
        // A full glass let go in front of a waiting customer is handed to them.
        var orders = glass != null ? FindFirstObjectByType<BartenderOrderManager>() : null;
        if (orders != null && orders.TryHandTo(glass)) return;
        if (snap && glass != null)
        {
            // Pointing at a dispenser button? Put the glass under that spout.
            var pointer = BartenderMenuPointer.Instance;
            var target = pointer != null && pointer.Hovered != null ? pointer.Hovered.GetComponentInParent<BartenderDispenser>() : null;
            glass.TrySnapUnderSpout(target);
        }
    }

    /// <summary>Throws the held object where you look. It can hurt a customer; it never pushes the player.</summary>
    void Throw()
    {
        if (held == null) return;
        var body = held;
        Release(body, view.forward * 7f + Vector3.up * 1.2f, Random.insideUnitSphere * 4f, 0.6f);
        BartenderAudio.Play(BartenderSfx.Hit, body.position, 0.4f);
    }

    // Lets go of the held body. `ignorePlayerFor` keeps it from colliding with the player's own capsule for a moment
    // (a thrown glass starts right at the hand).
    void Release(Rigidbody body, Vector3 velocity, Vector3 spin, float ignorePlayerFor)
    {
        var colliders = heldColliders;
        var layers = heldLayers;
        bool wasKinematic = heldWasKinematic;
        held = null;
        heldColliders = null;
        heldLayers = null;

        // Shelf items are parked (kinematic) at home; once picked up and dropped they fall like any object.
        body.isKinematic = wasKinematic && body.GetComponent<BartenderStationItem>() == null;
        heldIsLimb = false;
        body.linearVelocity = velocity;
        body.angularVelocity = spin;
        for (int i = 0; i < colliders.Length; i++)
            if (colliders[i] != null) colliders[i].gameObject.layer = layers[i];

        if (ignorePlayerFor <= 0f) RestoreCollisions(colliders);
        else StartCoroutine(RestoreCollisionsLater(colliders, ignorePlayerFor));
    }

    void RestoreCollisions(Collider[] colliders)
    {
        if (controller == null) return;
        foreach (var col in colliders) if (col != null) Physics.IgnoreCollision(controller, col, false);
    }

    System.Collections.IEnumerator RestoreCollisionsLater(Collider[] colliders, float delay)
    {
        yield return new WaitForSeconds(delay);
        RestoreCollisions(colliders);
    }

    // ---- Tools ----------------------------------------------------------------------------

    // Left mouse button: with the pointer on a dispenser it presses it (handled by BartenderMenuPointer);
    // otherwise it swings the equipped tool, or scrubs a puddle with the mop.
    void HandleTool()
    {
        var inventory = BartenderInventory.Instance;
        if (inventory == null) return;
        var pointer = BartenderMenuPointer.Instance;
        if (pointer != null && pointer.Hovered != null) return;

        var mouse = Mouse.current;
        var tool = inventory.Info;
        bool attackHeld = (mouse != null && mouse.leftButton.isPressed) || BartenderTouch.AttackHeld;
        bool attackDown = (mouse != null && mouse.leftButton.wasPressedThisFrame) || BartenderTouch.AttackDown;
        if (inventory.Current == BartenderTool.Mop && attackHeld && TryMop(inventory)) return;

        if (attackDown && Time.time >= nextSwing)
        {
            nextSwing = Time.time + tool.cooldown;
            inventory.PlaySwing();
            StartCoroutine(StrikeAfter(inventory.Current == BartenderTool.Fists ? 0.09f : 0.16f, tool));
        }
    }

    // The hit lands partway through the swing animation, not the instant you click.
    System.Collections.IEnumerator StrikeAfter(float delay, BartenderToolInfo tool)
    {
        yield return new WaitForSeconds(delay);
        if (view == null) yield break;
        var customer = CustomerInReach(tool);
        if (customer == null) yield break;
        customer.Hit(tool.damage, transform.position);
    }

    // The customer inside the strike zone in front of you (nearest to the crosshair line), if any.
    BartenderCustomer CustomerInReach(BartenderToolInfo tool)
    {
        Vector3 center = view.position + view.forward * (tool.reach * 0.7f);
        float radius = tool.radius + 0.45f;
        int count = Physics.OverlapSphereNonAlloc(center, radius, reachBuffer, ~0, QueryTriggerInteraction.Ignore);
        BartenderCustomer best = null;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            var customer = reachBuffer[i].GetComponentInParent<BartenderCustomer>();
            if (customer == null || customer.IsDown) continue;
            float d = (customer.transform.position + Vector3.up - center).sqrMagnitude;
            if (d < bestDistance) { bestDistance = d; best = customer; }
        }
        return best;
    }

    readonly Collider[] reachBuffer = new Collider[24];
    bool customerInReach;

    // Scrub the puddle you are looking at (floor point where the view ray lands, within arm's reach).
    bool TryMop(BartenderInventory inventory)
    {
        if (view.forward.y > -0.05f) return false;
        float t = view.position.y / -view.forward.y;
        if (t > 3.2f) return false;
        Vector3 floorPoint = view.position + view.forward * t;

        bool cleaned = false;
        var puddles = BartenderVomit.Active;
        for (int i = puddles.Count - 1; i >= 0; i--)
        {
            var puddle = puddles[i];
            if (puddle == null) continue;
            Vector3 flat = puddle.transform.position - floorPoint; flat.y = 0f;
            if (flat.magnitude > 0.9f) continue;
            puddle.Clean(0.6f * Time.deltaTime);
            cleaned = true;
            floorPoint = new Vector3(puddle.transform.position.x, floorPoint.y, puddle.transform.position.z);
        }
        // The mop head goes down onto the puddle and scrubs it (BartenderInventory animates it in the world).
        if (cleaned) inventory.ScrubAt(floorPoint);
        return cleaned;
    }

    // ---- On-screen help -------------------------------------------------------------------

    GUIStyle helpStyle, promptStyle;

    void OnGUI()
    {
        var game = BartenderGameManager.Instance;
        if (game != null && game.State != BartenderGameState.Playing && game.State != BartenderGameState.Lobby) return;

        if (game != null && game.PassedOut)
        {
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(Screen.width * 0.5f - 160, Screen.height * 0.5f - 20, 320, 40), "…te desmayaste…");
            return;
        }

        // Crosshair: turns gold when you point at something you can press.
        var pointer = BartenderMenuPointer.Instance;
        bool onTarget = pointer != null && pointer.Hovered != null;
        float size = onTarget ? 12f : 6f;
        GUI.color = onTarget ? new Color(1f, 0.82f, 0.28f) : customerInReach ? new Color(1f, 0.3f, 0.25f) : grabbableInSight ? new Color(0.4f, 0.9f, 1f) : new Color(1f, 1f, 1f, 0.85f);
        if (grabbableInSight && !onTarget && !customerInReach) size = 10f;
        if (customerInReach && !onTarget) size = 10f;
        GUI.DrawTexture(new Rect(Screen.width * 0.5f - size * 0.5f, Screen.height * 0.5f - size * 0.5f, size, size), Texture2D.whiteTexture);

        if (!string.IsNullOrEmpty(prompt))
        {
            if (promptStyle == null)
            {
                promptStyle = new GUIStyle(GUI.skin.box) { fontSize = 18, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                promptStyle.normal.textColor = new Color(1f, 0.93f, 0.7f);
            }
            var promptSize = promptStyle.CalcSize(new GUIContent(prompt)) + new Vector2(24f, 10f);
            GUI.color = new Color(1f, 1f, 1f, 0.92f);
            GUI.Box(new Rect(Screen.width * 0.5f - promptSize.x * 0.5f, Screen.height * 0.5f + 28f, promptSize.x, promptSize.y), prompt, promptStyle);
        }

        if (Time.unscaledTime > helpUntil) return;   // H shows the controls again

        if (helpStyle == null)
        {
            helpStyle = new GUIStyle(GUI.skin.box) { fontSize = 13, alignment = TextAnchor.UpperLeft, padding = new RectOffset(10, 10, 8, 8) };
            helpStyle.normal.textColor = Color.white;
        }
        GUI.color = new Color(1f, 1f, 1f, 0.9f);
        GUI.Box(new Rect(14, Screen.height - 174, 360, 158),
            "WASD mover · Shift correr · Espacio saltar\n" +
            "E agarrar/soltar o sentarte · Q lanzar · F patear\n" +
            "E con vaso: servir en el dispensador / entregar al cliente · R beber\n" +
            "Clic: golpear / servir (mantener)\n" +
            "1 2 3: Puños, Trapeador, Bate\n" +
            "Esc: pausa · H: esta ayuda", helpStyle);
    }
}
