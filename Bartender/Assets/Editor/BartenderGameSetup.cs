using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// One-click setup of the game systems in BartenderKoreanBar: GameManager, HUD, customer spawner
/// (entrance / exit / counter slots), NavMesh bake and punch sensors on the VR controllers.
/// Safe to run more than once: existing objects are reused.
/// </summary>
public static class BartenderGameSetup
{
    const string ScenePath = "Assets/Scenes/BartenderKoreanBar.unity";
    const string CharacterFolder = BartenderHumanoidSetup.PrefabFolder;

    [MenuItem("Bartender/Configurar juego completo (clientes, HUD, NavMesh)")]
    public static void SetupFromMenu()
    {
        SetupScene();
        EditorUtility.DisplayDialog("Listo", "Juego configurado en BartenderKoreanBar. Mueve los puntos de 'Clientes' si hace falta y pulsa Play.", "OK");
    }

    // Command line: -executeMethod BartenderGameSetup.SetupBatch
    public static void SetupBatch() => SetupScene();

    static void SetupScene()
    {
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        BartenderCasualNpcSetup.BuildIfAny();   // NPC Casual Set 00 -> customer prefabs
        BartenderMixamoSetup.BuildIfAny();   // picks up any Mixamo characters dropped in Assets/Characters/Mixamo
        ConfigureAudioImport();
        EnsureXrRig();
        FacePlayerToCustomers();
        RepairStation();
        var manager = EnsureComponent<BartenderGameManager>("Bartender Game Manager");
        var managerData = new SerializedObject(manager);
        managerData.FindProperty("autoStart").boolValue = false;   // the scene opens in the main menu
        managerData.ApplyModifiedPropertiesWithoutUndo();
        EnsureComponent<BartenderHud>("Bartender HUD");
        EnsureComponent<BartenderInventory>("Bartender Inventory");
        var menus = EnsureComponent<BartenderMenus>("Bartender Menus");
        if (menus.GetComponent<BartenderMenuPointer>() == null) menus.gameObject.AddComponent<BartenderMenuPointer>();
        if (menus.GetComponent<BartenderPauseInput>() == null) menus.gameObject.AddComponent<BartenderPauseInput>();
        RemoveAmbientNpcs();
        RemoveEntranceDoor();
        ClearCustomerStrip();
        RebuildCounterWithGate();
        BuildWorldLimits();
        SetupCustomers();
        SetupNavMesh();
        SetupPunchSensors();
        RemoveOldMopProp();
        EnableHandIk();
        BartenderHumanoidSetup.RefreshClips();   // calm dances
        HideOldBeerMachine();
        HideStrayProps();
        TuneLighting();
        BartenderDecorSetup.Build(CounterTop);   // scenery goes in after the bake: it never changes where customers can walk
        PlaceAmbientNpcs();   // after the bake and after the seats exist
        BuildEntranceDoor();  // also after the bake: the door panels must not block the entrance

        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();
        Debug.Log("Bartender: setup del juego completado.");
    }

    const string XriRigPrefab = "Assets/Samples/XR Interaction Toolkit/3.6.1/Starter Assets/Prefabs/XR Origin (XR Rig).prefab";

    /// <summary>
    /// The VR rig must be the complete XRI one: tracked head and controllers, near/far interactors to grab, move / turn
    /// with the sticks, floor-level tracking. The old hand-made rig had untracked controllers (no hands, no movement on
    /// the Quest). Our scripts look for "XR Controller Left/Right": those become children of the tracked controllers.
    /// </summary>
    static void EnsureXrRig()
    {
        var old = FindByName("XR Origin (VR)");
        if (old != null && old.transform.Find("Camera Offset/Right Controller") != null) { NameControllerAnchors(old); return; }

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(XriRigPrefab);
        if (prefab == null) { Debug.LogError("Bartender: falta el rig de XRI Starter Assets: " + XriRigPrefab); return; }
        Vector3 position = old != null ? old.transform.position : new Vector3(-1.77f, 0f, -2.72f);
        Quaternion rotation = old != null ? old.transform.rotation : Quaternion.identity;
        if (old != null) Object.DestroyImmediate(old);

        var rig = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        rig.name = "XR Origin (VR)";
        rig.transform.SetPositionAndRotation(position, rotation);
        var origin = rig.GetComponent<Unity.XR.CoreUtils.XROrigin>();
        if (origin != null) origin.RequestedTrackingOriginMode = Unity.XR.CoreUtils.XROrigin.TrackingOriginMode.Floor;

        // The rig's input actions must be enabled by an Input Action Manager.
        var managerType = System.Type.GetType("UnityEngine.XR.Interaction.Toolkit.Inputs.InputActionManager, Unity.XR.Interaction.Toolkit");
        if (managerType != null && Object.FindFirstObjectByType(managerType) == null)
        {
            var component = rig.AddComponent(managerType);
            var guids = AssetDatabase.FindAssets("XRI Default Input Actions t:InputActionAsset");
            if (guids.Length > 0)
            {
                var so = new SerializedObject(component);
                var list = so.FindProperty("m_ActionAssets");
                list.arraySize = 1;
                list.GetArrayElementAtIndex(0).objectReferenceValue = AssetDatabase.LoadAssetAtPath<Object>(AssetDatabase.GUIDToAssetPath(guids[0]));
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }
        NameControllerAnchors(rig);
        Debug.Log("Bartender: rig de VR reemplazado por el XR Origin (XR Rig) de XRI.");
    }

    static void NameControllerAnchors(GameObject rig)
    {
        if (rig.GetComponent<BartenderVrHeight>() == null) rig.AddComponent<BartenderVrHeight>();
        if (rig.GetComponent<BartenderVrActions>() == null) rig.AddComponent<BartenderVrActions>();
        ConfigureRigInteraction(rig);
        foreach (var side in new[] { "Left", "Right" })
        {
            var controller = rig.transform.Find("Camera Offset/" + side + " Controller");
            if (controller == null || controller.Find("XR Controller " + side) != null) continue;
            var anchor = new GameObject("XR Controller " + side).transform;
            anchor.SetParent(controller, false);
        }
    }

    /// <summary>
    /// Real-hand interaction only: no grabbing from a distance, and the thumbsticks never push / spin a held object
    /// (they stay for walking and turning). No teleport either: the left stick walks.
    /// </summary>
    static void ConfigureRigInteraction(GameObject rig)
    {
        foreach (var nearFar in rig.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Interactors.NearFarInteractor>(true))
        {
            nearFar.enableFarCasting = false;
            EditorUtility.SetDirty(nearFar);
        }
        foreach (var attach in rig.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Attachment.InteractionAttachController>(true))
        {
            attach.useManipulationInput = false;
            EditorUtility.SetDirty(attach);
        }
        foreach (var behaviour in rig.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (behaviour == null || behaviour.GetType().Name != "ControllerInputActionManager") continue;
            var so = new SerializedObject(behaviour);
            var smooth = so.FindProperty("m_SmoothMotionEnabled");
            if (smooth != null) smooth.boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        foreach (var t in rig.GetComponentsInChildren<Transform>(true))
        {
            // Teleport rays and the stock controller models: hands replace them (BartenderInventory).
            if (t.name == "Teleport Interactor" || t.name.EndsWith("Controller Visual")) t.gameObject.SetActive(false);
        }
    }

    /// <summary>The player starts behind the counter looking north (+Z) at the customers, back to the shelves.</summary>
    static void FacePlayerToCustomers()
    {
        var origin = FindByName("XR Origin (VR)");
        if (origin == null) return;
        // Behind the counter, in the bartender pocket, looking north at the customers.
        origin.transform.SetPositionAndRotation(new Vector3(-1.77f, 0f, -2.72f), Quaternion.identity);
        // The headset drives the camera (floor-level tracking): leave it at the origin of the camera offset.
        var camera = origin.GetComponentInChildren<Camera>(true);
        if (camera != null) camera.transform.localPosition = Vector3.zero;
        EditorUtility.SetDirty(origin);
    }

    // The bartender works on the horizontal stretch of the L-shaped counter (z ~ -1.78), facing +Z.
    const float CounterZ = -1.78f;
    const float CounterTop = 0.96f;

    static GameObject FindByName(string name)
    {
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (t.name == name) return t.gameObject;
        return null;
    }

    /// <summary>Drop components whose script went missing, re-add the gameplay ones and sit everything on the counter.</summary>
    static void RepairStation()
    {
        int removed = 0;
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            removed += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
        Debug.Log($"Bartender: scripts perdidos eliminados: {removed}");

        var bottle = FindByName("Botella de soju para servir");
        var station = FindByName("Estación de servicio");
        var pad = FindByName("Punto de entrega");
        if (pad != null && FindByName("Zona verde de entrega") == null) BartenderKoreanBarSceneBuilder.CreatePadMarker(pad.transform);
        var detector = FindByName("Detector de vaso servido");
        var board = FindByName("Pizarra de pedidos");
        var orderText = FindByName("Texto del pedido");
        var feedbackText = FindByName("Indicaciones de servicio");
        if (pad == null || detector == null)
        {
            Debug.LogError("Bartender: faltan objetos de la estación (botella/zona de entrega).");
            return;
        }

        FreezeLegacyBottles();
        ClearDecorationFromWorkZone();
        pad.transform.position = new Vector3(-0.70f, CounterTop + 0.01f, CounterZ);

        if (detector.GetComponent<BartenderServePad>() == null) detector.AddComponent<BartenderServePad>();

        BartenderDrinkwareSetup.Build(CounterTop, CounterZ);

        // Order board: hangs above the counter where the bartender looks (text readable from -Z).
        Place(board, new Vector3(-3.4f, 1.9f, -1.6f));
        Place(orderText, new Vector3(-3.4f, 1.9f, -1.64f));
        Place(feedbackText, new Vector3(-1.45f, CounterTop + 0.55f, -2.25f));
        // The HUD shows orders and messages now: hide the old floating board and texts.
        foreach (var legacy in new[] { board, orderText, feedbackText }) if (legacy != null) legacy.SetActive(false);

        var managerObject = FindByName("Bartender Order Manager");
        if (managerObject != null && System.Array.Exists(managerObject.GetComponents<Component>(), c => c == null))
        {
            // A dead component that the cleanup API can't see: recreate the whole object.
            Object.DestroyImmediate(managerObject);
            managerObject = null;
        }
        if (managerObject == null) managerObject = new GameObject("Bartender Order Manager");
        var manager = managerObject.GetComponent<BartenderOrderManager>();
        if (manager == null) manager = managerObject.AddComponent<BartenderOrderManager>();
        var managerData = new SerializedObject(manager);
        managerData.FindProperty("orderLabel").objectReferenceValue = orderText != null ? orderText.GetComponent<TMPro.TextMeshPro>() : null;
        managerData.FindProperty("feedbackLabel").objectReferenceValue = feedbackText != null ? feedbackText.GetComponent<TMPro.TextMeshPro>() : null;
        managerData.ApplyModifiedPropertiesWithoutUndo();
    }

    /// <summary>
    /// The original bar pack has loose, breakable bottles and crates lying around. They fall off removed tables or
    /// topple on the counter, shatter at start-up and fire glass shards at the customers. Make them plain scenery.
    /// </summary>
    static void FreezeLegacyBottles()
    {
        int frozen = 0, hidden = 0;
        var drinkware = FindByName("Cristalería y dispensadores");
        foreach (var bottle in Object.FindObjectsByType<BartenderBreakableBottle>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var go = bottle.gameObject;
            if (drinkware != null && go.transform.IsChildOf(drinkware.transform)) continue;
            // Floating where a table used to be, or standing at the pad: not worth keeping.
            Vector3 p = go.transform.position;
            if (go.name == "Bg_Mo_Bottle_001_001" && p.y < 1.0f && p.y > 0.3f) { go.SetActive(false); hidden++; continue; }

            foreach (var c in go.GetComponents<Component>())
                if (c is BartenderBreakableBottle || c is BartenderDrinkBottle || c is BartenderStationItem
                    || c is UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable) Object.DestroyImmediate(c);
            var body = go.GetComponent<Rigidbody>();
            if (body != null) Object.DestroyImmediate(body);
            frozen++;
        }
        Debug.Log($"Bartender: botellas sueltas convertidas en decoración: {frozen}, retiradas: {hidden}");
    }

    /// <summary>Display bottles sitting where the bartender works would collide with the grabbable ones.</summary>
    static void ClearDecorationFromWorkZone()
    {
        var station = FindByName("Estación de servicio");
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (station != null && t.IsChildOf(station.transform)) continue;
            var drinkware = FindByName("Cristalería y dispensadores");
            if (t.name.StartsWith("Etiqueta") || t.name.StartsWith("Botella decorativa") || (drinkware != null && t.IsChildOf(drinkware.transform))) continue;   // our own station
            string n = t.name.ToLowerInvariant();
            if (!(n.Contains("exhibici") || n.Contains("cerveza") || n.Contains("soju"))) continue;
            Vector3 p = t.position;
            bool inWorkZone = p.x > -5.0f && p.x < -0.3f && p.z > -2.15f && p.z < -1.4f && p.y > 0.9f && p.y < 1.7f;   // the whole bar top where the bartender works
            // Things that used to sit on the removed counter leg would now hang in the gate opening.
            bool inGate = p.x > -0.7f && p.x < 0.6f && p.z > -4.8f && p.z < -3.0f && p.y > 0.8f && p.y < 1.8f;
            if (inWorkZone || inGate)
            {
                t.gameObject.SetActive(false);
                Debug.Log($"Bartender: decoración desactivada en zona de trabajo: {t.name}");
            }
        }
    }

    // TextMeshPro objects carry a RectTransform; assign local values explicitly (they are scene roots).
    static void Place(GameObject go, Vector3 position)
    {
        if (go == null) return;
        go.transform.localPosition = position;
        go.transform.localRotation = Quaternion.identity;
        // A RectTransform re-applies its anchoredPosition when the scene loads, so set that too.
        if (go.transform is RectTransform rect) rect.anchoredPosition3D = position;
        EditorUtility.SetDirty(go.transform);
        EditorUtility.SetDirty(go);
        Debug.Log($"Bartender: colocado {go.name} en {go.transform.position} (escena {go.scene.name})");
    }

    static void PlaceOnCounter(GameObject go, float x)
    {
        go.transform.position = new Vector3(x, go.transform.position.y, CounterZ);
        var renderers = go.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return;
        var b = renderers[0].bounds;
        foreach (var r in renderers) b.Encapsulate(r.bounds);
        go.transform.position += Vector3.up * (CounterTop + 0.01f - b.min.y);
        var body = go.GetComponent<Rigidbody>();
        if (body != null) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
    }

    static T EnsureComponent<T>(string objectName) where T : Component
    {
        var existing = Object.FindFirstObjectByType<T>();
        if (existing != null) return existing;
        return new GameObject(objectName).AddComponent<T>();
    }

    /// <summary>Tables and stools glued to the counter leave no aisle: free a strip where customers can stand.</summary>
    static void ClearCustomerStrip()
    {
        var station = FindByName("Estación de servicio");
        int hidden = 0;
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (station != null && r.transform.IsChildOf(station.transform)) continue;
            if (r.GetComponentInParent<Canvas>() != null) continue;
            Vector3 c = r.bounds.center;
            if (c.z < -1.5f || c.z > 0.25f || c.y > 1.3f || c.x < -5.2f || c.x > 1.2f) continue;
            if (!IsFurnitureName(r.transform)) continue;
            r.gameObject.SetActive(false);
            hidden++;
        }
        Debug.Log($"Bartender: mobiliario retirado de la franja de clientes: {hidden}");
    }

    static bool IsFurnitureName(Transform t)
    {
        for (var cur = t; cur != null; cur = cur.parent)
        {
            string n = cur.name.ToLowerInvariant();
            if (n.Contains("table") || n.Contains("chair") || n.Contains("stool") || n.Contains("mesa") || n.Contains("silla") || n.Contains("taburete"))
                return true;
        }
        return false;
    }

    /// <summary>The bar music is a few minutes long: stream it from disk instead of decompressing it into memory (Quest).</summary>
    static void ConfigureAudioImport()
    {
        const string path = "Assets/Resources/Audio/Music.mp3";
        var importer = AssetImporter.GetAtPath(path) as AudioImporter;
        if (importer == null) return;
        var settings = importer.defaultSampleSettings;
        settings.loadType = AudioClipLoadType.Streaming;
        settings.compressionFormat = AudioCompressionFormat.Vorbis;
        settings.quality = 0.6f;
        importer.defaultSampleSettings = settings;
        importer.SaveAndReimport();
    }

    const string LimitsRoot = "Limites invisibles";

    /// <summary>
    /// Invisible floor, walls and ceiling around the bar, always present: nothing (player, glasses, tools) can
    /// fall through the floor, walk through a wall or end up outside the room.
    /// </summary>
    static void BuildWorldLimits()
    {
        var old = FindByName(LimitsRoot);
        if (old != null) Object.DestroyImmediate(old);
        var room = FindByName("Interior Korean Bar");
        if (room == null) { Debug.LogWarning("Bartender: no encontré el interior para los límites."); return; }

        Bounds shell = default;
        bool has = false;
        foreach (var r in room.GetComponentsInChildren<Renderer>(true))
        {
            if (!r.gameObject.name.StartsWith("polySurface")) continue;
            if (!has) { shell = r.bounds; has = true; } else shell.Encapsulate(r.bounds);
        }
        if (!has) { Debug.LogWarning("Bartender: no encontré la carcasa de la sala."); return; }

        const float t = 1f, inset = 0.12f;
        float minX = shell.min.x + inset, maxX = shell.max.x - inset;
        float minZ = shell.min.z + inset, maxZ = shell.max.z - inset;
        float floorY = room.transform.position.y;
        float top = Mathf.Min(shell.max.y, 3.2f) - 0.05f;
        float cx = (minX + maxX) * 0.5f, cz = (minZ + maxZ) * 0.5f, w = maxX - minX, d = maxZ - minZ;

        var root = new GameObject(LimitsRoot).transform;
        LimitBox(root, "Piso", new Vector3(cx, floorY - t * 0.5f, cz), new Vector3(w + t * 2f, t, d + t * 2f));
        LimitBox(root, "Techo", new Vector3(cx, top + t * 0.5f, cz), new Vector3(w + t * 2f, t, d + t * 2f));
        float h = top - floorY + 2f, mid = floorY + h * 0.5f - 1f;
        LimitBox(root, "Norte", new Vector3(cx, mid, maxZ + t * 0.5f), new Vector3(w + t * 2f, h, t));
        LimitBox(root, "Sur", new Vector3(cx, mid, minZ - t * 0.5f), new Vector3(w + t * 2f, h, t));
        LimitBox(root, "Este", new Vector3(maxX + t * 0.5f, mid, cz), new Vector3(t, h, d + t * 2f));
        LimitBox(root, "Oeste", new Vector3(minX - t * 0.5f, mid, cz), new Vector3(t, h, d + t * 2f));
        Debug.Log($"Bartender: límites invisibles: x {minX:F1}..{maxX:F1}, z {minZ:F1}..{maxZ:F1}, techo {top:F1}");
    }

    static void LimitBox(Transform parent, string name, Vector3 center, Vector3 size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = center;
        go.AddComponent<BoxCollider>().size = size;
    }

    const string AmbientRoot = "NPCs ambiente";
    const string CounterRoot = "Barra con paso";
    const string DoorRoot = "Puerta de entrada";

    /// <summary>
    /// The imported counter is one L-shaped mesh that seals the bartender area. Replace it with simple blocks
    /// (same material) and leave a 1 m gap in the east leg so the player can walk in and out.
    /// </summary>
    static void RebuildCounterWithGate()
    {
        var old = FindByName(CounterRoot);
        if (old != null) Object.DestroyImmediate(old);

        var original = FindByName("Bg_Mo_Counter_001_001");
        Material material = null;
        if (original != null)
        {
            var renderer = original.GetComponent<Renderer>();
            if (renderer != null) material = renderer.sharedMaterial;
            original.SetActive(false);
        }
        else Debug.LogWarning("Bartender: no encontré la barra original (Bg_Mo_Counter_001_001).");

        var root = new GameObject(CounterRoot).transform;
        // Arm facing the customers, then the east leg in two pieces with the gate between them.
        CounterBlock(root, "Barra frontal", -5.0f, 0.3f, -2.1f, -1.45f, material);
        CounterBlock(root, "Barra lateral norte", -0.35f, 0.3f, -3.2f, -2.1f, material);
        CounterBlock(root, "Barra lateral sur", -0.35f, 0.3f, -5.0f, -4.5f, material);
        Debug.Log("Bartender: barra reconstruida con paso en x≈0, z entre -4.5 y -3.2.");
    }

    static void CounterBlock(Transform parent, string name, float xMin, float xMax, float zMin, float zMax, Material material)
    {
        var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
        block.name = name;
        block.transform.SetParent(parent, false);
        block.transform.position = new Vector3((xMin + xMax) * 0.5f, CounterTop * 0.5f - 0.005f, (zMin + zMax) * 0.5f);
        block.transform.localScale = new Vector3(xMax - xMin, CounterTop - 0.01f, zMax - zMin);
        if (material != null) block.GetComponent<Renderer>().sharedMaterial = material;
    }

    /// <summary>The mop now lives in the inventory (key 2); drop the old grabbable prop from earlier setups.</summary>
    static void RemoveOldMopProp()
    {
        var old = FindByName("Trapeador");
        if (old != null) Object.DestroyImmediate(old);
    }

    // BartenderNpcHands needs the animator's IK pass (the controller may predate it).
    static void EnableHandIk()
    {
        var controller = AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>("Assets/Animations/HumanoidCustomer.controller");
        if (controller == null) return;
        var layers = controller.layers;
        if (layers.Length == 0 || layers[0].iKPass) return;
        layers[0].iKPass = true;
        controller.layers = layers;
        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
    }

    // Loose boxes left in the middle of the floor by the original scene: they block the dance floor and look misplaced.
    static void HideStrayProps()
    {
        var spots = new[] { new Vector3(2.39f, 0f, 1.25f), new Vector3(0.47f, 0f, -2.5f) };
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            bool box = t.name == "Caja de cerveza derecha" || t.name.StartsWith("Bg_Mo_Box");
            if (!box) continue;
            Vector3 p = t.position; p.y = 0f;
            foreach (var spot in spots)
                if ((p - spot).sqrMagnitude < 0.6f * 0.6f) t.gameObject.SetActive(false);
        }
    }

    // Indoors at night: the directional "sun" made bright white patches on the floor; keep it as a soft warm fill.
    static void TuneLighting()
    {
        foreach (var light in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (light.type != LightType.Directional) continue;
            light.intensity = 0.55f;
            light.color = new Color(1f, 0.86f, 0.72f);
            EditorUtility.SetDirty(light);
        }
        RenderSettings.ambientLight = new Color(0.34f, 0.30f, 0.34f);
    }

    // The bar pack's own beer machine sits on top of the dispenser unit and gets in the way.
    static void HideOldBeerMachine()
    {
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (t.name.StartsWith("Bg_Mo_Beer")) t.gameObject.SetActive(false);
    }

    static void RemoveEntranceDoor()
    {
        var old = FindByName(DoorRoot);
        if (old != null) Object.DestroyImmediate(old);
    }

    /// <summary>Glass sliding door in the north wall where customers come in and leave.</summary>
    static void BuildEntranceDoor()
    {
        var root = new GameObject(DoorRoot);
        root.transform.position = new Vector3(3.3f, 0f, 4.97f);

        var frameMat = SimpleMaterial(new Color(0.07f, 0.06f, 0.09f));
        var glassMat = SimpleMaterial(new Color(0.35f, 0.55f, 0.65f));
        Part(root.transform, "Marco izquierdo", new Vector3(-0.72f, 1.1f, 0f), new Vector3(0.1f, 2.2f, 0.16f), frameMat, false);
        Part(root.transform, "Marco derecho", new Vector3(0.72f, 1.1f, 0f), new Vector3(0.1f, 2.2f, 0.16f), frameMat, false);
        Part(root.transform, "Dintel", new Vector3(0f, 2.25f, 0f), new Vector3(1.54f, 0.12f, 0.16f), frameMat, false);
        var left = Part(root.transform, "Hoja izquierda", new Vector3(-0.33f, 1.05f, -0.03f), new Vector3(0.64f, 2.1f, 0.04f), glassMat, false);
        var right = Part(root.transform, "Hoja derecha", new Vector3(0.33f, 1.05f, 0.03f), new Vector3(0.64f, 2.1f, 0.04f), glassMat, false);

        var door = root.AddComponent<BartenderAutoDoor>();
        door.Configure(left, right);
        EditorUtility.SetDirty(door);
    }

    static Transform Part(Transform parent, string name, Vector3 localPos, Vector3 scale, Material mat, bool keepCollider)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        if (!keepCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
        return go.transform;
    }

    static Material SimpleMaterial(Color color)
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var mat = new Material(shader) { color = color };
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        return mat;
    }

    static void RemoveAmbientNpcs()
    {
        var old = FindByName(AmbientRoot);
        if (old != null) Object.DestroyImmediate(old);
    }

    /// <summary>
    /// Fills the bar with life: patrons sitting on most seats (some stay free for the player), a group dancing on the
    /// dance floor, and a couple of people chatting standing up. Nobody stands at the bar.
    /// </summary>
    static void PlaceAmbientNpcs()
    {
        var prefabs = BartenderMixamoSetup.CustomerPrefabs();
        if (prefabs.Length == 0) { Debug.LogWarning("Bartender: no hay prefabs de clientes; corre 'Preparar personaje humanoide'."); return; }

        var root = new GameObject(AmbientRoot);
        var rng = new System.Random(11);
        int sitters = 0, dancers = 0, chatters = 0;

        // 1) Sitting: about two thirds of the seats.
        foreach (var seat in Object.FindObjectsByType<BartenderSeat>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (sitters >= 4 || rng.NextDouble() > 0.5) continue;
            SpawnAmbient(prefabs, rng, root.transform, "Cliente sentado " + (++sitters), seat.FloorPosition, seat.transform.rotation, BartenderAmbientRole.Sit);
        }

        // 2) Dancing: spots on the dance floor that are really walkable (on the NavMesh).
        var danceCenter = new Vector3(0.2f, 0f, 2.9f);
        var taken = new List<Vector3>();
        for (int attempt = 0; attempt < 120 && dancers < 3; attempt++)
        {
            float angle = (float)rng.NextDouble() * Mathf.PI * 2f;
            float radius = 0.4f + (float)rng.NextDouble() * 1.5f;
            var candidate = danceCenter + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
            if (candidate.z < 1.2f) continue;                                   // never near the bar
            if (!UnityEngine.AI.NavMesh.SamplePosition(candidate, out var hit, 0.4f, UnityEngine.AI.NavMesh.AllAreas)) continue;
            if (taken.Exists(t => (t - hit.position).sqrMagnitude < 1.2f * 1.2f)) continue;
            taken.Add(hit.position);
            var look = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
            SpawnAmbient(prefabs, rng, root.transform, "Bailarin " + (++dancers), hit.position, look, BartenderAmbientRole.Dance);
        }

        // 3) Two people chatting by the walls.
        foreach (var spot in new[] { new Vector3(3.2f, 0f, 1.7f), new Vector3(-3.2f, 0f, 3.9f), new Vector3(1.6f, 0f, -1.0f) })
        {
            if (!UnityEngine.AI.NavMesh.SamplePosition(spot, out var hit, 0.6f, UnityEngine.AI.NavMesh.AllAreas)) continue;
            Vector3 look = danceCenter - hit.position; look.y = 0f;
            SpawnAmbient(prefabs, rng, root.transform, "Cliente de pie " + (++chatters), hit.position, Quaternion.LookRotation(look.normalized, Vector3.up), BartenderAmbientRole.Chat);
        }
        Debug.Log($"Bartender: ambiente: {sitters} sentados, {dancers} bailando, {chatters} conversando.");
    }

    static void SpawnAmbient(GameObject[] prefabs, System.Random rng, Transform parent, string name, Vector3 position, Quaternion rotation, BartenderAmbientRole role)
    {
        var npc = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[rng.Next(prefabs.Length)]);
        npc.transform.SetParent(parent, false);
        npc.name = name;
        npc.transform.SetPositionAndRotation(position, rotation);
        var ambient = npc.AddComponent<BartenderAmbientNpc>();
        ambient.Configure(role);
        EditorUtility.SetDirty(ambient);
    }

    // Kenney's "sit" pose lowers the hips; root height tuned so the character rests on the seat.
    const float SeatedRootY = 0.0f;

    static void SetupCustomers()
    {
        var root = GameObject.Find("Clientes");
        if (root == null) root = new GameObject("Clientes");

        // Layout measured from the top-down capture: door on the north wall, counter front at z = -1.45.
        var entrance = EnsurePoint(root.transform, "Cliente Entrada", new Vector3(3.3f, 0f, 4.6f), 180f);
        var exit = EnsurePoint(root.transform, "Cliente Salida", new Vector3(3.3f, 0f, 4.75f), 0f);
        var slots = new List<Transform>();
        float[] xs = { -3.7f, -2.95f, -2.2f, -1.45f, -0.7f };
        for (int i = 0; i < xs.Length; i++)
            slots.Add(EnsurePoint(root.transform, $"Puesto {i + 1}", new Vector3(xs[i], 0f, -0.85f), 180f)); // face the bartender (-Z)

        var prefabs = new List<GameObject>(BartenderMixamoSetup.CustomerPrefabs());
        if (prefabs.Count == 0) Debug.LogWarning("Bartender: no se encontraron prefabs de clientes en " + CharacterFolder);

        var spawner = root.GetComponent<BartenderCustomerSpawner>();
        if (spawner == null) spawner = root.AddComponent<BartenderCustomerSpawner>();
        spawner.Configure(prefabs.ToArray(), entrance, exit, slots.ToArray());
        EditorUtility.SetDirty(spawner);
    }

    static Transform EnsurePoint(Transform parent, string name, Vector3 position, float yaw)
    {
        var found = parent.Find(name);
        if (found != null) Object.DestroyImmediate(found.gameObject);   // points follow the layout constants
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        return go.transform;
    }

    static void SetupNavMesh()
    {
        var go = GameObject.Find("NavMesh Bar");
        if (go == null) go = new GameObject("NavMesh Bar");
        var surface = go.GetComponent<NavMeshSurface>();
        if (surface == null) surface = go.AddComponent<NavMeshSurface>();
        surface.collectObjects = CollectObjects.All;
        surface.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.RenderMeshes;
        surface.BuildNavMesh();
        EditorUtility.SetDirty(surface);
    }

    static void SetupPunchSensors()
    {
        int configured = 0;
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            string n = t.name.ToLowerInvariant();
            bool right = n == "xr controller right";
            if (!(right || n == "xr controller left")) continue;
            var sensor = t.GetComponent<BartenderPunchSensor>();
            if (sensor == null) sensor = t.gameObject.AddComponent<BartenderPunchSensor>();
            var data = new SerializedObject(sensor);
            data.FindProperty("isRightHand").boolValue = right;
            data.ApplyModifiedPropertiesWithoutUndo();
            configured++;
        }
        Debug.Log($"Bartender: sensores de golpe configurados: {configured}");
    }
}
