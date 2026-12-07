using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Builds the bartender's station on the counter: four glasses (Kenney Food Kit models, grabbable, with physics) and a
/// drink-dispenser unit with one coloured button per drink. Hold a button with a glass under the spout to pour.
/// </summary>
public static class BartenderDrinkwareSetup
{
    const string ModelFolder = "Assets/ThirdParty/KenneyFoodKit/Models/";
    const string MaterialFolder = "Assets/Materials/Bar";
    const string RootName = "Cristalería y dispensadores";
    const string TitleFont = "Assets/Resources/Fonts/Titulos SDF.asset";

    // Glasses stand on the lower shelf of the back-bar display (the shelf with the soju bottles behind the bartender).
    static readonly Vector3 ShelfCenter = new Vector3(-1.4f, 1.145f, -4.25f);
    const float ShelfLength = 2.0f;

    struct GlassDef
    {
        public string name, model;
        public float height, x, liquidBottom, liquidHeight, liquidDiameter, capacity, bottomDiameter;
        public GlassDef(string name, string model, float height, float x, float liquidBottom, float liquidHeight, float liquidDiameter, float capacity, float bottomDiameter = -1f)
        { this.name = name; this.model = model; this.height = height; this.x = x; this.liquidBottom = liquidBottom; this.liquidHeight = liquidHeight; this.liquidDiameter = liquidDiameter; this.capacity = capacity; this.bottomDiameter = bottomDiameter; }
    }

    struct TapDef
    {
        public string label, bottleModel;
        public float x;
        public Color color;
        public TapDef(string label, string bottleModel, float x, Color color) { this.label = label; this.bottleModel = bottleModel; this.x = x; this.color = color; }
    }

    static readonly GlassDef[] Glasses =
    {
        new GlassDef("Vaso",           "glass",      0.10f, -2.55f, 0.008f, 0.078f, 0.056f, 1.0f, 0.044f),
        new GlassDef("Copa de vino",   "glass-wine", 0.20f, -2.20f, 0.095f, 0.085f, 0.056f, 0.8f, 0.030f),
        new GlassDef("Copa de cóctel", "cocktail",   0.17f, -1.85f, 0.095f, 0.048f, 0.050f, 0.7f, 0.008f),
        new GlassDef("Tarro",          "mug",        0.12f, -1.50f, 0.012f, 0.090f, 0.080f, 1.2f),
    };

    static readonly TapDef[] Taps =
    {
        new TapDef("Soju",        "soju",        -4.25f, BartenderDrinkMenu.SojuColor),
        new TapDef("Vino tinto",  "wine-red",    -3.90f, BartenderDrinkMenu.RedWineColor),
        new TapDef("Vino blanco", "wine-white",  -3.55f, BartenderDrinkMenu.WhiteWineColor),
        new TapDef("Refresco",    "soda-bottle", -3.20f, BartenderDrinkMenu.OrangeSodaColor),
    };

    public static void Build(float counterTop, float counterZ)
    {
        Directory.CreateDirectory(MaterialFolder);
        foreach (var legacy in new[] { RootName, "Cristalería y botellas", "Vaso de cristal", "Coctelera de acero" })
        {
            var old = FindByName(legacy);
            if (old != null) Object.DestroyImmediate(old);
        }

        var root = new GameObject(RootName).transform;
        var glassMaterial = GlassMaterial();
        var liquidMaterial = LiquidMaterial();

        PrepareShelf(root);
        // Two of each glass along the shelf (a replacement also appears whenever one is used up).
        for (int i = 0; i < Glasses.Length * 2; i++)
        {
            var def = Glasses[i % Glasses.Length];
            var position = new Vector3(ShelfCenter.x - ShelfLength * 0.5f + 0.2f + i * 0.23f, ShelfCenter.y + 0.01f, ShelfCenter.z);
            BuildGlass(root, def, position, glassMaterial, liquidMaterial);
        }
        BuildDispenserUnit(root, counterTop);
        Debug.Log($"Bartender: estación lista: {Glasses.Length} vasos y {Taps.Length} dispensadores.");
    }

    // ---- Display shelf --------------------------------------------------------------------

    // The lower row of the display is a single mesh of bottles ("chami_bg_shelf02"): hide it and give the shelf a collider
    // so the glasses stand there instead.
    static void PrepareShelf(Transform parent)
    {
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (t.name != "chami_bg_shelf02") continue;
            var r = t.GetComponent<Renderer>();
            if (r == null) continue;
            var c = r.bounds.center;
            if (Mathf.Abs(c.x - ShelfCenter.x) < 0.5f && Mathf.Abs(c.z - ShelfCenter.z) < 0.4f && c.y < 1.5f) t.gameObject.SetActive(false);
        }
        var floor = new GameObject("Colision del estante");
        floor.transform.SetParent(parent, false);
        floor.transform.position = ShelfCenter + Vector3.down * 0.025f;
        floor.AddComponent<BoxCollider>().size = new Vector3(ShelfLength, 0.05f, 0.30f);
    }

    // ---- Glasses --------------------------------------------------------------------------

    static void BuildGlass(Transform parent, GlassDef def, Vector3 position, Material glassMaterial, Material liquidMaterial)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelFolder + def.model + ".fbx");
        if (model == null) { Debug.LogError("Bartender: falta el modelo " + def.model); return; }

        var root = new GameObject(def.name);
        root.transform.SetParent(parent, false);
        root.transform.position = position;

        var visual = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
        visual.name = "Modelo";
        FitToHeight(visual, def.height);

        // The glass body goes see-through; garnish (lemon, straw) keeps its colours.
        Renderer biggest = null;
        float biggestVolume = 0f;
        foreach (var r in visual.GetComponentsInChildren<Renderer>())
        {
            float volume = r.bounds.size.x * r.bounds.size.y * r.bounds.size.z;
            if (volume > biggestVolume) { biggestVolume = volume; biggest = r; }
        }
        if (def.model != "mug" && biggest != null) biggest.sharedMaterial = glassMaterial;

        var bounds = VisualBounds(visual);
        var box = root.AddComponent<BoxCollider>();
        box.center = root.transform.InverseTransformPoint(bounds.center);
        box.size = bounds.size + new Vector3(0.05f, 0.03f, 0.05f);   // a little fatter than the glass: much easier to grab

        var liquid = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        liquid.name = "Liquid Inside";
        liquid.transform.SetParent(root.transform, false);
        liquid.transform.localPosition = new Vector3(0f, def.liquidBottom, 0f);
        liquid.transform.localScale = new Vector3(def.liquidDiameter, 0.001f, def.liquidDiameter);
        Object.DestroyImmediate(liquid.GetComponent<Collider>());
        liquid.GetComponent<Renderer>().sharedMaterial = liquidMaterial;
        liquid.SetActive(false);

        var body = root.AddComponent<Rigidbody>();
        body.mass = 0.25f;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        var grab = root.AddComponent<XRGrabInteractable>();
        grab.useDynamicAttach = true;
        grab.matchAttachPosition = true;
        grab.matchAttachRotation = true;

        var logic = root.AddComponent<BartenderDrinkGlass>();
        var data = new SerializedObject(logic);
        data.FindProperty("capacity").floatValue = def.capacity;
        data.FindProperty("liquidVisual").objectReferenceValue = liquid.transform;
        data.FindProperty("localInsideRadius").floatValue = def.liquidDiameter;
        data.FindProperty("liquidBottom").floatValue = def.liquidBottom;
        data.FindProperty("liquidHeight").floatValue = def.liquidHeight;
        data.FindProperty("liquidBottomDiameter").floatValue = def.bottomDiameter;
        if (def.model == "mug" && FindMugBody(visual, root.transform, out Vector2 center, out float bodyDiameter))
        {
            // The handle makes the model's bounds wider than the cup: centre the drink on the cup itself and fill its width.
            data.FindProperty("liquidCenter").vector2Value = center;
            data.FindProperty("localInsideRadius").floatValue = bodyDiameter * 0.76f;
            data.FindProperty("liquidBottomDiameter").floatValue = bodyDiameter * 0.76f;   // straight sides, same mesh as the others
        }
        data.ApplyModifiedPropertiesWithoutUndo();
        root.AddComponent<BartenderStationItem>();
    }

    /// <summary>
    /// The round body of a mug in the glass root's local space: the handle sticks out on one side along X, so the body
    /// is the circle whose diameter is the model's depth (Z), pushed against the side without the handle.
    /// </summary>
    static bool FindMugBody(GameObject visual, Transform root, out Vector2 center, out float diameter)
    {
        center = Vector2.zero;
        diameter = 0f;
        var filter = visual.GetComponentInChildren<MeshFilter>();
        if (filter == null || filter.sharedMesh == null) return false;
        var points = new System.Collections.Generic.List<Vector3>();
        foreach (var v in filter.sharedMesh.vertices) points.Add(root.InverseTransformPoint(filter.transform.TransformPoint(v)));
        float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
        foreach (var p in points) { minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x); minZ = Mathf.Min(minZ, p.z); maxZ = Mathf.Max(maxZ, p.z); }
        float radius = (maxZ - minZ) * 0.5f;
        float cz = (minZ + maxZ) * 0.5f;
        if ((maxX - minX) < (maxZ - minZ) * 1.05f) { center = new Vector2((minX + maxX) * 0.5f, cz); diameter = radius * 2f; return true; }
        // The handle is thin and sits around the middle of Z: measured only on vertices away from that middle, the X
        // extent is the cup alone.
        float bodyMin = float.MaxValue, bodyMax = float.MinValue;
        foreach (var p in points)
        {
            if (Mathf.Abs(p.z - cz) < radius * 0.45f) continue;
            bodyMin = Mathf.Min(bodyMin, p.x);
            bodyMax = Mathf.Max(bodyMax, p.x);
        }
        if (bodyMin > bodyMax) return false;
        center = new Vector2((bodyMin + bodyMax) * 0.5f, cz);
        radius = Mathf.Min(radius, (bodyMax - bodyMin) * 0.5f);
        diameter = radius * 2f;
        return true;
    }

    // ---- Dispensers -----------------------------------------------------------------------

    static void BuildDispenserUnit(Transform parent, float counterTop)
    {
        var metal = SimpleMaterial(new Color(0.10f, 0.10f, 0.13f), 0.7f);
        var trim = SimpleMaterial(new Color(0.42f, 0.30f, 0.12f), 0.5f);   // dark brass
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TitleFont);

        float left = Taps[0].x - 0.30f, right = Taps[Taps.Length - 1].x + 0.30f;
        float width = right - left, cx = (left + right) * 0.5f;
        const float bodyHeight = 0.50f, bodyDepth = 0.24f, bodyZ = -1.62f;

        var unit = new GameObject("Unidad de dispensadores");
        unit.transform.SetParent(parent, false);
        unit.transform.position = new Vector3(cx, counterTop, bodyZ);

        Part(unit.transform, "Cuerpo", PrimitiveType.Cube, new Vector3(0f, bodyHeight * 0.5f, 0f), new Vector3(width, bodyHeight, bodyDepth), metal, true);
        Part(unit.transform, "Cornisa", PrimitiveType.Cube, new Vector3(0f, bodyHeight + 0.015f, 0f), new Vector3(width + 0.06f, 0.03f, bodyDepth + 0.04f), trim, false);
        Part(unit.transform, "Zocalo", PrimitiveType.Cube, new Vector3(0f, 0.02f, -0.01f), new Vector3(width + 0.04f, 0.04f, bodyDepth + 0.03f), trim, false);

        foreach (var tap in Taps) BuildTap(unit.transform, tap, counterTop, bodyZ, bodyDepth, bodyHeight, metal, trim, font);
        BuildMenuBoard(parent, new Vector3(cx, counterTop + 1.12f, bodyZ + 0.05f), width + 0.1f, trim, font);
    }

    // Chalkboard over the dispensers: every recipe with its colour, how to make it and how full the glass must be.
    // An in-world tutorial: the HUD order card names the drink, the board says how to pour it.
    static void BuildMenuBoard(Transform parent, Vector3 center, float width, Material frame, TMP_FontAsset font)
    {
        var board = new GameObject("Pizarron del menu").transform;
        board.SetParent(parent, false);
        board.position = center;
        int rows = BartenderDrinkMenu.All.Length;
        float rowHeight = 0.075f, height = 0.16f + rows * rowHeight;
        Part(board, "Marco", PrimitiveType.Cube, new Vector3(0f, 0f, 0.012f), new Vector3(width + 0.05f, height + 0.05f, 0.02f), frame, false);
        Part(board, "Pizarra", PrimitiveType.Cube, new Vector3(0f, 0f, 0f), new Vector3(width, height, 0.02f), SimpleMaterial(new Color(0.08f, 0.12f, 0.10f), 0.15f), false);

        // One text block: a line per recipe, the drink name in its own colour.
        var lines = new System.Text.StringBuilder("<size=150%><color=#FFD147><b>MENÚ</b></color></size>\n");
        foreach (var recipe in BartenderDrinkMenu.All)
        {
            string hex = ColorUtility.ToHtmlStringRGB(Color.Lerp(recipe.color, Color.white, 0.25f));
            string level = recipe.unlockedAtLevel > 0 ? $"  <color=#FFD147>(nivel {recipe.unlockedAtLevel + 1})</color>" : "";
            lines.Append($"<color=#{hex}><b>{recipe.name}</b></color>  ·  {Mathf.RoundToInt(recipe.fill * 100f)}%  ·  {recipe.howTo}{level}\n");
        }
        BoardText(board, "Recetas", lines.ToString(), new Vector3(0f, 0f, -0.012f), 4.3f, new Color(1f, 0.96f, 0.88f), TextAlignmentOptions.Center, width - 0.08f, height - 0.03f, font);
    }

    static void BoardText(Transform parent, string name, string text, Vector3 localPos, float size, Color color, TextAlignmentOptions align, float width, float height, TMP_FontAsset font)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var tmp = go.AddComponent<TextMeshPro>();
        if (font != null) tmp.font = font;
        tmp.text = text;
        tmp.fontSize = size;
        tmp.alignment = align;
        tmp.color = color;
        tmp.lineSpacing = 8f;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        var rect = tmp.rectTransform;
        rect.localScale = Vector3.one * 0.1f;
        rect.sizeDelta = new Vector2(width * 10f, height * 10f);
        rect.localPosition = localPos;
    }

    static void BuildTap(Transform unit, TapDef tap, float counterTop, float bodyZ, float bodyDepth, float bodyHeight, Material metal, Material trim, TMP_FontAsset font)
    {
        float faceZ = bodyZ - bodyDepth * 0.5f;                 // front face (towards the bartender)
        var tapRoot = new GameObject("Dispensador " + tap.label);
        tapRoot.transform.SetParent(unit, false);
        tapRoot.transform.position = new Vector3(tap.x, counterTop, faceZ);

        // Spout: a short pipe sticking out of the front, tip ready over a glass.
        var spout = Part(tapRoot.transform, "Caño", PrimitiveType.Cylinder, new Vector3(0f, 0.36f, -0.07f), new Vector3(0.036f, 0.07f, 0.036f), trim, false);
        spout.localRotation = Quaternion.Euler(90f, 0f, 0f);
        var tip = new GameObject("Pico").transform;
        tip.SetParent(tapRoot.transform, false);
        tip.position = new Vector3(tap.x, counterTop + 0.355f, faceZ - 0.14f);
        Part(tapRoot.transform, "Cabezal", PrimitiveType.Cube, new Vector3(0f, 0.36f, -0.01f), new Vector3(0.11f, 0.09f, 0.03f), metal, false);

        // Button: coloured like the drink; it sinks a little while held.
        var button = GameObject.CreatePrimitive(PrimitiveType.Cube);
        button.name = "Boton " + tap.label;
        button.transform.SetParent(tapRoot.transform, false);
        button.transform.localPosition = new Vector3(0f, 0.20f, -0.022f);
        button.transform.localScale = new Vector3(0.085f, 0.085f, 0.03f);
        var buttonMat = SimpleMaterial(tap.color, 0.4f);
        button.GetComponent<Renderer>().sharedMaterial = buttonMat;
        var collider = button.GetComponent<BoxCollider>();
        collider.size = new Vector3(1.5f, 1.5f, 3f);          // generous hit area for pointing
        var pressable = button.AddComponent<BartenderPressable>();
        pressable.Setup(tap.color, Color.Lerp(tap.color, Color.white, 0.5f));

        // Ring around the button so it reads as a button from afar.
        Part(tapRoot.transform, "Aro", PrimitiveType.Cylinder, new Vector3(0f, 0.20f, -0.012f), new Vector3(0.12f, 0.004f, 0.12f), trim, false).localRotation = Quaternion.Euler(90f, 0f, 0f);

        var dispenser = tapRoot.AddComponent<BartenderDispenser>();
        dispenser.Configure(tap.color, tip, pressable, button.transform);
        EditorUtility.SetDirty(dispenser);

        // Label above the button (3D text readable from the bartender's side).
        var label = new GameObject("Etiqueta " + tap.label);
        label.transform.SetParent(tapRoot.transform, false);
        label.transform.localScale = Vector3.one * 0.1f;
        var tmp = label.AddComponent<TextMeshPro>();
        if (font != null) tmp.font = font;
        tmp.text = tap.label;
        tmp.fontSize = 3.4f;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = new Color(1f, 0.95f, 0.8f);
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.outlineWidth = 0.2f;
        tmp.outlineColor = new Color32(10, 8, 16, 255);
        tmp.rectTransform.sizeDelta = new Vector2(3.4f, 0.8f);
        if (label.transform is RectTransform rect) rect.anchoredPosition3D = new Vector3(0f, 0.115f * 10f / 10f, -0.035f * 10f / 10f);
        label.transform.position = new Vector3(tap.x, counterTop + 0.43f, faceZ - 0.02f);

        // A real bottle of the drink stands on top of the unit as decoration (no physics).
        PlaceDecorBottle(unit, tap, counterTop + bodyHeight + 0.03f, bodyZ);
    }

    static void PlaceDecorBottle(Transform unit, TapDef tap, float y, float z)
    {
        GameObject visual = null;
        if (tap.bottleModel == "soju")
        {
            // The bar pack's own soju bottle (the old physical one, if still around, is thrown away).
            var old = FindByName("Botella de soju para servir");
            if (old != null) Object.DestroyImmediate(old);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/EasyAssets/Korean_Style_Bar/BG/Prefabs/Bg_Mo_Bottle_001_001.prefab");
            if (prefab != null)
            {
                visual = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                var rs = visual.GetComponentsInChildren<Renderer>();
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                visual.transform.localScale *= 0.32f / Mathf.Max(0.001f, b.size.y);
            }
        }
        else
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelFolder + tap.bottleModel + ".fbx");
            if (model != null)
            {
                visual = (GameObject)PrefabUtility.InstantiatePrefab(model);
                float h = tap.bottleModel == "soda-bottle" ? 0.26f : 0.32f;
                var rs = visual.GetComponentsInChildren<Renderer>();
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                visual.transform.localScale = Vector3.one * (h / Mathf.Max(0.001f, b.size.y));
            }
        }
        if (visual == null) return;
        visual.name = "Botella decorativa " + tap.label;
        visual.transform.SetParent(unit, true);
        visual.transform.rotation = Quaternion.identity;
        // Stand it on top of the unit, over its tap.
        var rend = visual.GetComponentsInChildren<Renderer>();
        var bounds = rend[0].bounds; foreach (var r in rend) bounds.Encapsulate(r.bounds);
        visual.transform.position += new Vector3(tap.x - bounds.center.x, y - bounds.min.y, z - bounds.center.z);
        foreach (var col in visual.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(col);
    }

    // ---- Helpers --------------------------------------------------------------------------

    static Transform Part(Transform parent, string name, PrimitiveType type, Vector3 localPos, Vector3 scale, Material mat, bool keepCollider)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        if (!keepCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
        return go.transform;
    }

    static Material SimpleMaterial(Color color, float smoothness)
    {
        var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = color };
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Smoothness", smoothness);
        return mat;
    }

    /// <summary>Scales a model so it is `height` metres tall and stands on the parent's origin.</summary>
    static void FitToHeight(GameObject visual, float height)
    {
        var b = VisualBounds(visual);
        float scale = b.size.y > 0.0001f ? height / b.size.y : 1f;
        visual.transform.localScale = Vector3.one * scale;
        var after = VisualBounds(visual);
        Vector3 parentPos = visual.transform.parent.position;
        visual.transform.position += new Vector3(parentPos.x - after.center.x, parentPos.y - after.min.y, parentPos.z - after.center.z);
    }

    static Bounds VisualBounds(GameObject visual)
    {
        var renderers = visual.GetComponentsInChildren<Renderer>();
        var b = renderers[0].bounds;
        foreach (var r in renderers) b.Encapsulate(r.bounds);
        return b;
    }

    static GameObject FindByName(string name)
    {
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (t.name == name) return t.gameObject;
        return null;
    }

    static Material GlassMaterial()
    {
        string path = MaterialFolder + "/Cristal.mat";
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null) return existing;

        var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        var color = new Color(0.82f, 0.93f, 0.98f, 0.28f);
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 0f);
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Smoothness", 0.92f);
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.DisableKeyword("_SURFACE_TYPE_OPAQUE");
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    static Material LiquidMaterial()
    {
        string path = MaterialFolder + "/Liquido.mat";
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null) return existing;

        var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        mat.SetColor("_BaseColor", new Color(0.9f, 0.3f, 0.1f));
        mat.SetFloat("_Smoothness", 0.85f);
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }
}
