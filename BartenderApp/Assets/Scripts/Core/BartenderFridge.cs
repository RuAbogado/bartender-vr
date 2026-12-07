using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Beer fridge. Look at it and press E (or "Tomar" on the phone) with empty hands: the door swings open and a cold
/// beer lands straight in your hand; the door closes by itself. The door can still be clicked/tapped to toggle it.
/// </summary>
public sealed class BartenderFridge : MonoBehaviour
{
    public static readonly List<BartenderFridge> All = new List<BartenderFridge>();

    const float OpenAngle = 75f;
    const float AutoCloseSeconds = 1.4f;

    Transform hinge;
    BartenderPressable button;
    bool open;
    float closeAt = -1f;
    float angle;
    Bounds bounds;

    /// <summary>Middle of the fridge in world space (what the player has to look at).</summary>
    public Vector3 Center => bounds.center;

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    void Start()
    {
        bounds = new Bounds(transform.position + Vector3.up * 0.75f, Vector3.one * 0.6f);
        bool first = true;
        foreach (var r in GetComponentsInChildren<Renderer>())
        {
            if (first) { bounds = r.bounds; first = false; } else bounds.Encapsulate(r.bounds);
        }

        // Hinge on the door's left edge so it swings like a real door instead of spinning around its middle.
        hinge = new GameObject("Bisagra del refrigerador").transform;
        hinge.SetParent(transform, false);
        hinge.localPosition = new Vector3(-0.29f, 0f, -0.28f);

        var doorObject = BartenderPrimitives.Create(PrimitiveType.Cube);
        doorObject.name = "Puerta del refrigerador";
        doorObject.transform.SetParent(hinge, false);
        doorObject.transform.localPosition = new Vector3(0.29f, 0.75f, 0f);
        doorObject.transform.localScale = new Vector3(0.58f, 1.35f, 0.06f);
        doorObject.GetComponent<Renderer>().material.color = new Color(0.65f, 0.69f, 0.70f);
        // The door must not block the view ray to the beer or shove the player.
        var doorCollider = doorObject.GetComponent<Collider>();
        if (doorCollider != null) doorCollider.isTrigger = true;
        button = doorObject.AddComponent<BartenderPressable>();
        button.Setup(new Color(0.65f, 0.69f, 0.70f), Color.white);
        button.Pressed += Toggle;
    }

    void OnDestroy() { if (button != null) button.Pressed -= Toggle; }

    void Toggle()
    {
        open = !open;
        closeAt = -1f;
        BartenderGameManager.Instance?.RaiseAlert(open ? "Refrigerador abierto: E para sacar una cerveza." : "Refrigerador cerrado.");
    }

    void Update()
    {
        if (closeAt > 0f && Time.time >= closeAt) { open = false; closeAt = -1f; }
        angle = Mathf.MoveTowards(angle, open ? OpenAngle : 0f, 260f * Time.deltaTime);
        if (hinge != null) hinge.localRotation = Quaternion.Euler(0f, -angle, 0f);
    }

    /// <summary>
    /// Opens the door and hands out a fresh beer at `handPosition` (the player then holds it). Closes again shortly after.
    /// </summary>
    public Rigidbody TakeBeer(Vector3 handPosition)
    {
        open = true;
        closeAt = Time.time + AutoCloseSeconds;
        BartenderAudio.Play(BartenderSfx.Serve, Center, 0.5f);
        return SpawnBeer(handPosition);
    }

    static GameObject beerPrefab;

    static Rigidbody SpawnBeer(Vector3 position)
    {
        // Real amber beer bottle (Resources/Props/Cerveza, made by BartenderBeerSetup); a capsule if it is missing.
        if (beerPrefab == null) beerPrefab = Resources.Load<GameObject>("Props/Cerveza");
        GameObject bottle;
        if (beerPrefab != null)
        {
            bottle = Instantiate(beerPrefab);
            bottle.transform.position = position + Vector3.down * 0.12f;   // pivot is at the bottom
            var shape = bottle.AddComponent<CapsuleCollider>();
            shape.center = new Vector3(0f, 0.12f, 0f);
            shape.height = 0.24f;
            shape.radius = 0.037f;
        }
        else
        {
            bottle = BartenderPrimitives.Create(PrimitiveType.Capsule);
            bottle.transform.position = position;
            bottle.transform.localScale = new Vector3(0.07f, 0.12f, 0.07f);
            bottle.GetComponent<Renderer>().material.color = BartenderDrinkMenu.BeerColor;
        }
        bottle.name = "Cerveza del refrigerador";
        var body = bottle.AddComponent<Rigidbody>();
        body.mass = 0.35f;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        bottle.AddComponent<BartenderBeerBottle>();
        var drink = bottle.AddComponent<BartenderDrinkGlass>();
        drink.AddLiquid(drink.Capacity * 0.70f, BartenderDrinkMenu.BeerColor);
        var liquid = bottle.transform.Find("Liquid Inside");
        if (liquid != null && liquid.TryGetComponent<Renderer>(out var liquidRenderer)) liquidRenderer.enabled = false;
        return body;
    }
}
