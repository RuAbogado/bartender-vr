using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>Interactive fridge door with a small replenishing supply of beer bottles.</summary>
public sealed class BartenderFridge : MonoBehaviour
{
    Transform door;
    BartenderPressable button;
    bool open;
    float nextRestock;

    void Start()
    {
        var doorObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        doorObject.name = "Puerta del refrigerador";
        doorObject.transform.SetParent(transform, false);
        doorObject.transform.localPosition = new Vector3(0f, 0.75f, -0.28f);
        doorObject.transform.localScale = new Vector3(0.58f, 1.35f, 0.06f);
        doorObject.GetComponent<Renderer>().material.color = new Color(0.65f, 0.69f, 0.70f);
        door = doorObject.transform;
        button = doorObject.AddComponent<BartenderPressable>();
        button.Setup(new Color(0.65f, 0.69f, 0.70f), Color.white);
        button.Pressed += Toggle;
    }

    void OnDestroy() { if (button != null) button.Pressed -= Toggle; }
    void Toggle()
    {
        open = !open;
        door.localRotation = Quaternion.Euler(0f, open ? 70f : 0f, 0f);
        BartenderGameManager.Instance?.RaiseAlert(open ? "Refrigerador abierto: toma una cerveza." : "Refrigerador cerrado.");
    }

    void Update()
    {
        if (!open || Time.time < nextRestock) return;
        nextRestock = Time.time + 4f;
        int nearby = 0;
        foreach (var beer in FindObjectsByType<BartenderBeerBottle>(FindObjectsSortMode.None))
            if (beer != null && Vector3.Distance(beer.transform.position, transform.position) < 1.5f) nearby++;
        if (nearby < 2) SpawnBeer(nearby);
    }

    void SpawnBeer(int index)
    {
        var bottle = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        bottle.name = "Cerveza del refrigerador";
        bottle.transform.position = transform.TransformPoint(new Vector3(-0.14f + index * 0.28f, 0.72f, -0.45f));
        bottle.transform.localScale = new Vector3(0.10f, 0.16f, 0.10f);
        bottle.GetComponent<Renderer>().material.color = BartenderDrinkMenu.BeerColor;
        var body = bottle.AddComponent<Rigidbody>();
        body.mass = 0.35f;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        var grab = bottle.AddComponent<XRGrabInteractable>();
        grab.useDynamicAttach = true;
        bottle.AddComponent<BartenderBeerBottle>();
        var drink = bottle.AddComponent<BartenderDrinkGlass>();
        drink.AddLiquid(drink.Capacity * 0.70f, BartenderDrinkMenu.BeerColor);
        var liquid = bottle.transform.Find("Liquid Inside");
        if (liquid != null && liquid.TryGetComponent<Renderer>(out var liquidRenderer)) liquidRenderer.enabled = false;
    }
}
