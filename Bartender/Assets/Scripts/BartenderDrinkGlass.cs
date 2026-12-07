using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>Receives liquid from tilted bottles and displays the current fill.</summary>
[DisallowMultipleComponent]
public sealed class BartenderDrinkGlass : MonoBehaviour
{
    static readonly List<BartenderDrinkGlass> ActiveGlasses = new List<BartenderDrinkGlass>();

    [SerializeField, Range(0.1f, 2f)] float capacity = 1f;
    [SerializeField] Transform liquidVisual;
    [SerializeField] float localInsideRadius = 0.76f;   // liquid diameter in the glass' local space
    [SerializeField] float liquidBottom = -0.94f;      // local Y where the liquid starts
    [SerializeField] float liquidHeight = 1.88f;       // liquid height when the glass is full
    [SerializeField] float liquidBottomDiameter = -1f; // diameter at the bottom of the liquid; below zero = straight sides
    [SerializeField] Vector2 liquidCenter;             // local x/z of the liquid's axis (a mug's handle shifts the body off-centre)

    Renderer liquidRenderer;
    Material liquidMaterial;
    Mesh liquidMesh;
    float amount;
    float stirringDistance;
    public bool IsMixed => stirringDistance >= 0.35f;
    public void Stir(float distance) => stirringDistance = Mathf.Min(0.35f, stirringDistance + Mathf.Max(0f, distance));
    Color drinkColor = new Color(0.95f, 0.22f, 0.06f);

    public Color DrinkColor => drinkColor;

    /// <summary>True once a customer has taken the glass with the drink: it no longer takes part in the bartender's work.</summary>
    public bool IsTaken { get; private set; }

    /// <summary>
    /// The glass leaves with the customer. It stops being a physical object, and a replacement appears on the
    /// counter a few seconds later (see BartenderStationItem).
    /// </summary>
    public void HandOver()
    {
        if (IsTaken) return;
        IsTaken = true;
        ActiveGlasses.Remove(this);

        var item = GetComponent<BartenderStationItem>();
        if (item != null) { item.OnBroken(); Destroy(item); }
        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;

        // The grab component requires the Rigidbody, so it is destroyed first (both at the end of the frame: this can run
        // inside a trigger callback, where immediate destruction is not allowed).
        var grab = GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
        if (grab != null) { grab.selectExited.RemoveListener(OnReleased); grab.enabled = false; Destroy(grab); }
        var body = GetComponent<Rigidbody>();
        if (body != null) { body.isKinematic = true; Destroy(body); }
    }
    public float Capacity => capacity;

    public float Fill01 => capacity <= 0f ? 0f : Mathf.Clamp01(amount / capacity);
    public bool IsEmpty => amount <= 0.001f;

    /// <summary>
    /// After being put down: if a dispenser spout is close above, slide the glass exactly under it
    /// (so nobody has to aim a glass within centimetres).
    /// </summary>
    public bool TrySnapUnderSpout(BartenderDispenser preferred = null, float horizontalRange = 0.35f)
    {
        // The dispenser the player is pointing at wins; otherwise the closest one sideways.
        // (The glass is usually still at hand height when released, so height does not matter here.)
        BartenderDispenser best = preferred;
        if (best == null)
        {
            float bestDistance = horizontalRange;
            foreach (var dispenser in FindObjectsByType<BartenderDispenser>(FindObjectsSortMode.None))
            {
                if (dispenser.Spout == null) continue;
                Vector3 d = dispenser.Spout.position - transform.position;
                float horizontal = new Vector2(d.x, d.z).magnitude;
                if (horizontal < bestDistance) { best = dispenser; bestDistance = horizontal; }
            }
        }
        if (best == null || best.Spout == null) return false;

        // Find the counter surface below the spout and stand the glass on it.
        Vector3 spout = best.Spout.position;
        float surfaceY = transform.position.y;
        var hits = Physics.RaycastAll(spout, Vector3.down, 1.5f, ~0, QueryTriggerInteraction.Ignore);
        float bestY = float.MinValue;
        foreach (var hit in hits)
            if (!hit.collider.transform.IsChildOf(transform) && hit.collider.GetComponentInParent<BartenderDrinkGlass>() == null && hit.point.y > bestY) bestY = hit.point.y;
        if (bestY > float.MinValue) surfaceY = bestY + 0.005f;

        var body = GetComponent<Rigidbody>();
        if (body != null) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
        transform.SetPositionAndRotation(new Vector3(spout.x, surfaceY, spout.z), Quaternion.identity);
        return true;
    }

    void OnEnable()
    {
        if (!ActiveGlasses.Contains(this)) ActiveGlasses.Add(this);
        lastPosition = transform.position;
        lastVelocity = Vector3.zero;
        EnsureLiquidVisual();
        RefreshVisual();
        // VR: letting go of the glass near a spout snaps it into place.
        var grab = GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
        if (grab != null) grab.selectExited.AddListener(OnReleased);
    }

    // VR: let go next to a waiting customer and they take it; otherwise slide under the nearest spout.
    void OnReleased(UnityEngine.XR.Interaction.Toolkit.SelectExitEventArgs args)
    {
        var orders = FindFirstObjectByType<BartenderOrderManager>();
        if (orders != null && orders.TryHandTo(this)) return;
        if (GetComponent<BartenderBeerBottle>() != null) return;
        TrySnapUnderSpout();
    }

    void OnDisable()
    {
        ActiveGlasses.Remove(this);
        var grab = GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
        if (grab != null) grab.selectExited.RemoveListener(OnReleased);
    }

    const float SipPerSecond = 0.6f;   // fraction of the glass

    /// <summary>The bartender drinks up to `fraction` of the glass. Returns the fraction actually drunk.</summary>
    public float Sip(float fraction)
    {
        float taken = Mathf.Min(amount, Mathf.Max(0f, fraction) * capacity);
        if (taken <= 0f) return 0f;
        amount -= taken;
        RefreshVisual();
        return capacity <= 0f ? 0f : taken / capacity;
    }

    // ---- Liquid motion -------------------------------------------------------------------
    // The surface is a damped spring: moving the glass pushes it (inertia), then it settles back level.
    const float SloshStiffness = 90f, SloshDamping = 3.5f, SloshPush = 0.018f, SloshMax = 0.55f;
    Vector3 lastPosition, lastVelocity;
    Vector2 slosh, sloshVelocity;
    bool surfaceTilted;

    Vector3 SurfaceNormal()
    {
        Vector3 up = transform.InverseTransformDirection(Vector3.up);
        return (up + new Vector3(slosh.x, 0f, slosh.y)).normalized;
    }

    void UpdateSlosh()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        Vector3 velocity = (transform.position - lastPosition) / dt;
        Vector3 acceleration = Vector3.ClampMagnitude((velocity - lastVelocity) / dt, 40f);
        lastPosition = transform.position;
        lastVelocity = velocity;
        if (liquidBottomDiameter < 0f || amount <= 0.001f) { slosh = sloshVelocity = Vector2.zero; return; }

        Vector3 local = transform.InverseTransformDirection(acceleration);
        sloshVelocity += (-SloshStiffness * slosh - new Vector2(local.x, local.z) * SloshPush * SloshStiffness * 0.05f) * dt;
        sloshVelocity *= Mathf.Exp(-SloshDamping * dt);
        slosh = Vector2.ClampMagnitude(slosh + sloshVelocity * dt, SloshMax);

        bool tilted = Vector3.Angle(transform.up, Vector3.up) > 0.5f || slosh.sqrMagnitude > 0.00001f;
        if (tilted || surfaceTilted) RefreshVisual();   // one more rebuild when it settles, to flatten it again
        surfaceTilted = tilted;
    }

    void Update()
    {
        UpdateSlosh();

        // VR: lift a held glass to your mouth and tilt it to drink.
        if (amount > 0.001f && Camera.main != null && Vector3.Angle(transform.up, Vector3.up) > 25f)
        {
            var grab = GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
            Vector3 mouth = Camera.main.transform.position + Vector3.down * 0.08f;
            if (grab != null && grab.isSelected && Vector3.Distance(LiquidSurface, mouth) < 0.2f)
                BartenderGameManager.Instance?.RegisterPlayerDrink(Sip(SipPerSecond * Time.deltaTime));
        }

        // Turn the glass upside down to tip the drink out (a way to get rid of a wrong mix).
        if (amount > 0.001f && Vector3.Angle(transform.up, Vector3.up) > 110f)
        {
            amount = Mathf.Max(0f, amount - 0.8f * Time.deltaTime);
            RefreshVisual();
        }
    }

    void OnDestroy()
    {
        ActiveGlasses.Remove(this);
        if (liquidMaterial != null) Destroy(liquidMaterial);
        if (liquidMesh != null) Destroy(liquidMesh);
    }

    void EnsureLiquidVisual()
    {
        if (liquidVisual == null)
        {
            var found = transform.Find("Liquid Inside");
            if (found != null) liquidVisual = found;
        }
        if (liquidVisual == null)
        {
            var liquid = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            liquid.name = "Liquid Inside";
            liquid.transform.SetParent(transform, false);
            liquidVisual = liquid.transform;
            var collider = liquid.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
        }
        liquidRenderer = liquidVisual.GetComponent<Renderer>();
        if (liquidRenderer != null)
        {
            liquidMaterial = new Material(liquidRenderer.sharedMaterial);
            if (liquidMaterial.HasProperty("_Cull")) liquidMaterial.SetFloat("_Cull", 0f);   // procedural mesh: show both faces
            liquidRenderer.material = liquidMaterial;
        }
    }

    /// <summary>The glass standing under a spout: close horizontally, below it, and not too far down.</summary>
    public static BartenderDrinkGlass FindUnder(Vector3 spout, float horizontalRadius = 0.12f, float maxDrop = 0.6f)
    {
        BartenderDrinkGlass best = null;
        float bestDistance = float.MaxValue;
        for (int i = ActiveGlasses.Count - 1; i >= 0; i--)
        {
            var glass = ActiveGlasses[i];
            if (glass == null || !glass.isActiveAndEnabled) { ActiveGlasses.RemoveAt(i); continue; }
            if (glass.IsTaken) continue;
            Vector3 d = glass.transform.position - spout;
            float horizontal = new Vector2(d.x, d.z).magnitude;
            float drop = -d.y;
            if (horizontal > horizontalRadius || drop < 0.02f || drop > maxDrop || horizontal >= bestDistance) continue;
            bestDistance = horizontal;
            best = glass;
        }
        return best;
    }

    /// <summary>World position of the liquid surface (where a pouring stream lands).</summary>
    /// <summary>A copy-ready visual (the "Modelo" child) of a random bar glass, for patrons to carry. Null when there are none.</summary>
    public static GameObject RandomGlassModel()
    {
        if (ActiveGlasses.Count == 0) return null;
        var glass = ActiveGlasses[Random.Range(0, ActiveGlasses.Count)];
        var model = glass != null ? glass.transform.Find("Modelo") : null;
        return model != null ? model.gameObject : null;
    }

    public Vector3 LiquidSurface => transform.TransformPoint(new Vector3(0f, liquidBottom + liquidHeight * Fill01, 0f));

    public static BartenderDrinkGlass FindNearest(Vector3 point, float maxDistance)
    {
        BartenderDrinkGlass nearest = null;
        float nearestSqr = maxDistance * maxDistance;
        for (int i = ActiveGlasses.Count - 1; i >= 0; i--)
        {
            var glass = ActiveGlasses[i];
            if (glass == null || !glass.isActiveAndEnabled) { ActiveGlasses.RemoveAt(i); continue; }
            float distance = (glass.transform.position - point).sqrMagnitude;
            if (distance < nearestSqr) { nearestSqr = distance; nearest = glass; }
        }
        return nearest;
    }

    public float AddLiquid(float requested, Color color)
    {
        float accepted = Mathf.Clamp(requested, 0f, capacity - amount);
        if (accepted <= 0f) return 0f;
        drinkColor = amount <= 0.001f ? color : Color.Lerp(drinkColor, color, accepted / (amount + accepted));
        amount += accepted;
        RefreshVisual();
        return accepted;
    }

    public void ResetDrink()
    {
        amount = 0f;
        stirringDistance = 0f;
        drinkColor = new Color(0.95f, 0.22f, 0.06f);
        RefreshVisual();
    }

    void RefreshVisual()
    {
        if (liquidVisual == null) return;
        float fill = Fill01;
        if (liquidBottomDiameter >= 0f) BuildTaperedLiquid(fill, SurfaceNormal());
        else
        {
            // Straight sides: a Unity cylinder, whose local height runs from -1 to +1.
            float half = liquidHeight * fill * 0.5f;
            liquidVisual.localScale = new Vector3(localInsideRadius, half, localInsideRadius);
            liquidVisual.localPosition = new Vector3(liquidCenter.x, liquidBottom + half, liquidCenter.y);
        }
        liquidVisual.gameObject.SetActive(fill > 0.005f);
        if (liquidRenderer != null && liquidMaterial != null)
        {
            liquidMaterial.color = drinkColor;
            if (liquidMaterial.HasProperty("_BaseColor")) liquidMaterial.SetColor("_BaseColor", drinkColor);
        }
    }

    /// <summary>Liquid that follows the glass walls: a frustum whose top radius grows with the fill level (cone for cocktail glasses, bowl for wine).</summary>
    void BuildTaperedLiquid(float fill) => BuildTaperedLiquid(fill, Vector3.up);

    void BuildTaperedLiquid(float fill, Vector3 surfaceNormal)
    {
        const int Segments = 24;
        var filter = liquidVisual.GetComponent<MeshFilter>();
        if (filter == null) return;
        if (liquidMesh == null) { liquidMesh = new Mesh { name = "Liquido" }; filter.sharedMesh = liquidMesh; }

        float h = liquidHeight * fill;
        float rBottom = liquidBottomDiameter * 0.5f;
        float rTop = Mathf.Lerp(liquidBottomDiameter, localInsideRadius, fill) * 0.5f;

        // Rings: side bottom, side top, then separate copies for the two caps (so the caps shade flat, not domed),
        // plus a centre vertex per cap.
        var verts = new Vector3[Segments * 4 + 2];
        var tris = new int[Segments * 12];
        int sideBottom = 0, sideTop = Segments, capTop = Segments * 2, capBottom = Segments * 3;
        int topCenter = Segments * 4, bottomCenter = Segments * 4 + 1;
        for (int i = 0; i < Segments; i++)
        {
            float a = i * Mathf.PI * 2f / Segments;
            float c = Mathf.Cos(a), sn = Mathf.Sin(a);
            var bottom = new Vector3(c * rBottom, 0f, sn * rBottom);
            // The surface stays level with the world (and sloshes): tilt the top ring by the local surface normal.
            float x = c * rTop, z = sn * rTop;
            float y = h - (surfaceNormal.x * x + surfaceNormal.z * z) / Mathf.Max(0.2f, surfaceNormal.y);
            var top = new Vector3(x, Mathf.Clamp(y, 0.002f, liquidHeight * 1.05f), z);
            verts[sideBottom + i] = bottom;
            verts[sideTop + i] = top;
            verts[capTop + i] = top;
            verts[capBottom + i] = bottom;
        }
        verts[topCenter] = new Vector3(0f, h, 0f);
        verts[bottomCenter] = Vector3.zero;
        int t = 0;
        for (int i = 0; i < Segments; i++)
        {
            int n = (i + 1) % Segments;
            tris[t++] = sideBottom + i; tris[t++] = sideTop + i; tris[t++] = sideTop + n;          // side
            tris[t++] = sideBottom + i; tris[t++] = sideTop + n; tris[t++] = sideBottom + n;
            tris[t++] = topCenter; tris[t++] = capTop + n; tris[t++] = capTop + i;                 // top cap
            tris[t++] = bottomCenter; tris[t++] = capBottom + i; tris[t++] = capBottom + n;        // bottom cap
        }
        liquidMesh.Clear();
        liquidMesh.vertices = verts;
        liquidMesh.triangles = tris;
        liquidMesh.RecalculateNormals();
        liquidMesh.RecalculateBounds();

        liquidVisual.localScale = Vector3.one;
        liquidVisual.localPosition = new Vector3(liquidCenter.x, liquidBottom, liquidCenter.y);
    }
}
