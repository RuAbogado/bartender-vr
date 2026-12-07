using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Dresses the bar: food and drinks on the tables, snacks along the counter, plants, lamps, speakers, rugs, a fridge
/// behind the bar, party lights over the dance floor, and seat markers on every chair, stool and sofa.
/// Everything is scenery (no physics) built from the Kenney Food Kit and Furniture Kit.
/// </summary>
public static class BartenderDecorSetup
{
    const string RootName = "Decoracion";
    const string Food = "Assets/ThirdParty/KenneyFoodKit/Models/";
    const string Furniture = "Assets/ThirdParty/KenneyFurnitureKit/Models/FBX format/";
    const string SojuPrefab = "Assets/EasyAssets/Korean_Style_Bar/BG/Prefabs/Bg_Mo_Bottle_001_001.prefab";

    static GameObject Find(string name)
    {
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (t.name == name) return t.gameObject;
        return null;
    }

    public static void Build(float counterTop)
    {
        var old = Find(RootName);
        if (old != null) Object.DestroyImmediate(old);
        var root = new GameObject(RootName).transform;
        var rng = new System.Random(21);

        var tables = new List<Bounds>();
        var seats = new List<Vector3>();
        CollectFurniture(tables, seats);

        DressTables(root, tables, rng);
        DressCounterFront(root, counterTop);
        PlaceRoomProps(root);
        BuildDanceFloor(root);
        BuildBackOfBar(root);
        BuildSeats(root, tables, seats);
        Debug.Log($"Bartender: decoración lista ({root.childCount} grupos, mesas: {tables.Count}, asientos: {seats.Count}).");
    }

    // ---- Collecting what is already in the room ------------------------------------------

    static void CollectFurniture(List<Bounds> tables, List<Vector3> seats)
    {
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (r.GetComponentInParent<Canvas>() != null) continue;
            var b = r.bounds;
            if (b.center.y > 1.3f) continue;
            string n = r.transform.name.ToLowerInvariant() + " " + (r.transform.parent != null ? r.transform.parent.name.ToLowerInvariant() : "");
            if (n.Contains("decoracion")) continue;
            if (n.Contains("table") || n.Contains("mesa"))
            {
                if (!tables.Exists(t => (new Vector2(t.center.x - b.center.x, t.center.z - b.center.z)).sqrMagnitude < 0.5f)) tables.Add(b);
            }
            else if (n.Contains("chair") || n.Contains("stool") || n.Contains("silla"))
            {
                var p = new Vector3(b.center.x, 0f, b.center.z);
                if (!seats.Exists(s => (s - p).sqrMagnitude < 0.09f)) seats.Add(p);
            }
        }
    }

    // ---- Tables ---------------------------------------------------------------------------

    static void DressTables(Transform root, List<Bounds> tables, System.Random rng)
    {
        var group = new GameObject("Mesas").transform;
        group.SetParent(root, false);
        foreach (var table in tables)
        {
            float top = table.max.y;
            var center = new Vector3(table.center.x, top, table.center.z);
            // A shared plate of food in the middle, chopsticks beside it, and a few drinks around.
            Dish(group, center + new Vector3(0f, 0f, 0f), rng);
            Item(group, Food + "chopstick.fbx", center + new Vector3(0.20f, 0.002f, -0.10f), 80f, 0f, 0.20f);
            string[] drinks = { "cocktail", "soda-glass", "mug", "glass", "wine-red", "soda-bottle", "wine-white" };
            float[] heights = { 0.14f, 0.12f, 0.09f, 0.10f, 0.24f, 0.22f, 0.24f };
            for (int i = 0; i < 3; i++)
            {
                float a = ((float)rng.NextDouble() * 360f) * Mathf.Deg2Rad;
                int k = rng.Next(drinks.Length);
                var pos = center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (0.24f + (float)rng.NextDouble() * 0.06f);
                Item(group, Food + drinks[k] + ".fbx", pos, (float)rng.NextDouble() * 360f, heights[k], 0f);
            }
            // The Korean touch: a soju bottle.
            var soju = AssetDatabase.LoadAssetAtPath<GameObject>(SojuPrefab);
            if (soju != null)
            {
                var bottle = (GameObject)PrefabUtility.InstantiatePrefab(soju, group);
                Fit(bottle, 0.27f);
                Place(bottle, center + new Vector3(-0.22f, 0f, 0.14f), 0f);
                StripPhysics(bottle);
                bottle.name = "Soju de mesa";
            }
        }
    }

    static void Dish(Transform parent, Vector3 pos, System.Random rng)
    {
        Item(parent, Food + "plate.fbx", pos, 0f, 0f, 0.26f);
        string[] foods = { "sushi-salmon", "dim-sum", "rice-ball", "maki-salmon", "sushi-egg", "maki-vegetable" };
        Item(parent, Food + foods[rng.Next(foods.Length)] + ".fbx", pos + new Vector3(0f, 0.018f, 0f), (float)rng.NextDouble() * 360f, 0.07f, 0f);
    }

    // ---- Counter (customers' side): a little plate of snacks in front of each place ------

    static void DressCounterFront(Transform root, float counterTop)
    {
        var group = new GameObject("Barra").transform;
        group.SetParent(root, false);
        float[] xs = { -3.7f, -2.95f, -2.2f, -1.45f, -0.7f };
        string[] snacks = { "dim-sum", "sushi-salmon", "rice-ball", "maki-vegetable", "sushi-egg" };
        for (int i = 0; i < xs.Length; i++)
        {
            var pos = new Vector3(xs[i], counterTop, -1.58f);
            Item(group, Food + "plate.fbx", pos, 0f, 0f, 0.2f);
            Item(group, Food + snacks[i] + ".fbx", pos + new Vector3(0f, 0.015f, 0f), i * 70f, 0.06f, 0f);
            Item(group, Food + "chopstick.fbx", pos + new Vector3(0.14f, 0.002f, 0.02f), 100f, 0f, 0.18f);
        }
        // Lemons / oranges in a bowl at the corner of the bar.
        Item(group, Food + "bowl.fbx", new Vector3(0.0f, counterTop, -1.62f), 0f, 0f, 0.22f);
        Item(group, Food + "lemon.fbx", new Vector3(0.0f, counterTop + 0.04f, -1.62f), 20f, 0.06f, 0f);
        Item(group, Food + "orange.fbx", new Vector3(0.04f, counterTop + 0.07f, -1.60f), 60f, 0.07f, 0f);
    }

    // ---- Room props -----------------------------------------------------------------------

    static void PlaceRoomProps(Transform root)
    {
        var group = new GameObject("Ambiente").transform;
        group.SetParent(root, false);
        // Plants and lamps in the corners and along the walls (out of the way of customers).
        Furn(group, "pottedPlant", new Vector3(4.45f, 0f, 4.35f), 0f, 1.25f, true);
        Furn(group, "pottedPlant", new Vector3(-4.45f, 0f, 4.35f), 0f, 1.35f, true);
        Furn(group, "pottedPlant", new Vector3(4.50f, 0f, -0.15f), 0f, 1.10f, true);
        Furn(group, "pottedPlant", new Vector3(-4.50f, 0f, 1.65f), 0f, 1.15f, true);
        Furn(group, "lampRoundFloor", new Vector3(4.50f, 0f, 1.60f), 0f, 1.55f, true);
        Furn(group, "lampRoundFloor", new Vector3(-4.50f, 0f, 3.05f), 0f, 1.55f, true);
        Furn(group, "coatRackStanding", new Vector3(4.50f, 0f, 3.65f), 0f, 1.75f, true);
        Furn(group, "bookcaseClosedWide", new Vector3(-4.62f, 0f, 0.20f), 270f, 1.5f, true);   // Kenney models face -Z: 270 shows the shelves to the room
        Furn(group, "speaker", new Vector3(-4.45f, 0f, 3.95f), 140f, 1.0f, true);
        Furn(group, "speaker", new Vector3(3.40f, 0f, 3.45f), 215f, 1.0f, true);
        // Mats.
        Furn(group, "rugDoormat", new Vector3(3.3f, 0.005f, 4.45f), 0f, 0f, false);
    }

    // ---- Dance floor ---------------------------------------------------------------------

    static void BuildDanceFloor(Transform root)
    {
        var group = new GameObject("Pista de baile").transform;
        group.SetParent(root, false);

        // Party lights: two colour-cycling lights and a mirror ball.
        var lights = new List<Light>();
        for (int i = 0; i < 2; i++)
        {
            var go = new GameObject("Luz de fiesta " + (i + 1));
            go.transform.SetParent(group, false);
            go.transform.position = new Vector3(-1.2f + i * 2.8f, 2.2f, 2.9f);
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 4.5f;
            light.intensity = 0.55f;
            light.shadows = LightShadows.None;
            light.color = i == 0 ? new Color(1f, 0.2f, 0.8f) : new Color(0.2f, 0.8f, 1f);
            lights.Add(light);
        }
        var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        ball.name = "Bola de espejos";
        ball.transform.SetParent(group, false);
        ball.transform.position = new Vector3(0.2f, 2.3f, 2.9f);
        ball.transform.localScale = Vector3.one * 0.34f;
        Object.DestroyImmediate(ball.GetComponent<Collider>());
        var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.85f, 0.85f, 0.9f) };
        mat.SetColor("_BaseColor", new Color(0.85f, 0.85f, 0.9f));
        mat.SetFloat("_Metallic", 1f);
        mat.SetFloat("_Smoothness", 0.95f);
        ball.GetComponent<Renderer>().sharedMaterial = mat;

        var disco = group.gameObject.AddComponent<BartenderDiscoLights>();
        disco.Configure(lights.ToArray(), ball.transform);
        EditorUtility.SetDirty(disco);
    }

    // ---- Behind the bar -------------------------------------------------------------------

    static void BuildBackOfBar(Transform root)
    {
        var group = new GameObject("Detras de la barra").transform;
        group.SetParent(root, false);
        // The fridge the bartender "takes things from", plus a bin.
        Furn(group, "kitchenFridgeSmall", new Vector3(-4.45f, 0f, -4.55f), 180f, 1.5f, true);   // door towards the bartender
        Furn(group, "trashcan", new Vector3(-4.55f, 0f, -3.55f), 0f, 0.55f, false);
    }

    // ---- Seats ----------------------------------------------------------------------------

    static void BuildSeats(Transform root, List<Bounds> tables, List<Vector3> seats)
    {
        var group = new GameObject("Asientos").transform;
        group.SetParent(root, false);

        // Existing chairs and stools: face the nearest table.
        foreach (var seat in seats)
        {
            Vector3 look = Vector3.forward;
            float best = float.MaxValue;
            foreach (var t in tables)
            {
                var d = new Vector3(t.center.x - seat.x, 0f, t.center.z - seat.z);
                if (d.sqrMagnitude < best) { best = d.sqrMagnitude; look = d; }
            }
            AddSeat(group, seat, Quaternion.LookRotation(look.normalized, Vector3.up));
        }

        // New sofas along the east and west walls (two people each).
        SofaWithSeats(group, new Vector3(-4.30f, 0f, 2.0f), 90f);
        SofaWithSeats(group, new Vector3(4.30f, 0f, 0.4f), 270f);

        // Lounge corner in the empty space east of the bar: two sofas facing each other around a coffee table.
        SofaWithSeats(group, new Vector3(2.6f, 0f, -3.95f), 0f);
        SofaWithSeats(group, new Vector3(2.6f, 0f, -2.35f), 180f);
        Furn(group, "tableCoffee", new Vector3(2.6f, 0f, -3.15f), 0f, 0.4f, true);
        Furn(group, "pottedPlant", new Vector3(4.5f, 0f, -4.5f), 0f, 1.2f, true);
        Furn(group, "pottedPlant", new Vector3(0.85f, 0f, -4.5f), 0f, 1.0f, true);
        Furn(group, "lampRoundFloor", new Vector3(4.55f, 0f, -3.15f), 0f, 1.55f, true);
        Furn(group, "plantSmall2", new Vector3(2.45f, 0.40f, -3.15f), 0f, 0.22f, false);
    }

    static void SofaWithSeats(Transform group, Vector3 pos, float yaw)
    {
        var sofa = Furn(group, "loungeSofa", pos, yaw + 180f, 0.8f, true);   // the model faces the opposite way to the seats
        var rotation = Quaternion.Euler(0f, yaw, 0f);
        foreach (float side in new[] { -0.36f, 0.36f })
            AddSeat(group, pos + rotation * new Vector3(side, 0.12f, 0.17f), rotation);
    }

    static void AddSeat(Transform parent, Vector3 floorPos, Quaternion facing)
    {
        var go = new GameObject("Asiento");
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(floorPos, facing);
        go.AddComponent<BartenderSeat>();
    }

    // ---- Helpers --------------------------------------------------------------------------

    /// <summary>Spawns a model standing at `pos`. `targetHeight` scales to that height; `targetWidth` (if no height) to that widest side.</summary>
    static GameObject Item(Transform parent, string path, Vector3 pos, float yaw, float targetHeight, float targetWidth)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (model == null) { Debug.LogWarning("Bartender: falta el modelo " + path); return null; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(model, parent);
        float size = targetHeight > 0f ? targetHeight : 0f;
        if (size > 0f) FitHeight(go, size);
        else if (targetWidth > 0f) FitWidth(go, targetWidth);
        Place(go, pos, yaw);
        StripPhysics(go);
        return go;
    }

    static Transform Furn(Transform parent, string name, Vector3 pos, float yaw, float targetHeight, bool solid)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Furniture + name + ".fbx");
        if (model == null) { Debug.LogWarning("Bartender: falta el mueble " + name); return new GameObject("faltante").transform; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(model, parent);
        if (targetHeight > 0f) FitHeight(go, targetHeight);
        Place(go, pos, yaw);
        StripPhysics(go);
        if (solid)
        {
            var b = Bounds(go);
            var box = go.AddComponent<BoxCollider>();
            box.center = go.transform.InverseTransformPoint(b.center);
            var scale = go.transform.lossyScale;
            box.size = new Vector3(b.size.x / Mathf.Max(0.0001f, scale.x), b.size.y / Mathf.Max(0.0001f, scale.y), b.size.z / Mathf.Max(0.0001f, scale.z));
        }
        return go.transform;
    }

    static void FitHeight(GameObject go, float height) => go.transform.localScale *= height / Mathf.Max(0.0001f, Bounds(go).size.y);

    static void FitWidth(GameObject go, float width)
    {
        var b = Bounds(go);
        go.transform.localScale *= width / Mathf.Max(0.0001f, Mathf.Max(b.size.x, b.size.z));
    }

    static void Fit(GameObject go, float height) => FitHeight(go, height);

    // Stands the model on `pos` (its lowest point at pos.y), centred on x/z, rotated by yaw.
    static void Place(GameObject go, Vector3 pos, float yaw)
    {
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        var b = Bounds(go);
        go.transform.position += new Vector3(pos.x - b.center.x, pos.y - b.min.y, pos.z - b.center.z);
    }

    static Bounds Bounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one * 0.1f);
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    static void StripPhysics(GameObject go)
    {
        foreach (var c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
        foreach (var rb in go.GetComponentsInChildren<Rigidbody>()) Object.DestroyImmediate(rb);
    }
}
