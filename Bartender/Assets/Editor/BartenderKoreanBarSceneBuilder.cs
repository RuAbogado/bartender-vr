using System;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>Builds a separate playable VR scene around the imported Korean bar kit.</summary>
[InitializeOnLoad]
public static class BartenderKoreanBarSceneBuilder
{
    const string OutputScene = "Assets/Scenes/BartenderKoreanBar.unity";
    const string SourceScene = "Assets/Scenes/SampleScene.unity";
    const string RoomPrefab = "Assets/EasyAssets/Korean_Style_Bar/BG/Prefabs/Bg_Pr_Room_001_001.prefab";
    const string BottlePrefab = "Assets/EasyAssets/Korean_Style_Bar/BG/Prefabs/Bg_Mo_Bottle_001_001.prefab";

    [MenuItem("Bartender/Diagnosticar superficies de bar")]
    static void DiagnoseBarSurfaces()
    {
        var scene = SceneManager.GetActiveScene();
        foreach (var root in scene.GetRootGameObjects())
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                string name = renderer.name;
                if (name.IndexOf("counter", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("bar", StringComparison.OrdinalIgnoreCase) >= 0)
                    Debug.Log($"Bartender SURFACE | {GetPath(renderer.transform)} | center={renderer.bounds.center} size={renderer.bounds.size} min={renderer.bounds.min} max={renderer.bounds.max}", renderer);
            }
        var servicePoint = GameObject.Find("Punto de entrega");
        if (servicePoint != null) Debug.Log($"Bartender SERVICE | {servicePoint.transform.position}", servicePoint);
        var decor = GameObject.Find("Decoración extra Korean Bar");
        if (decor != null)
            foreach (var renderer in decor.GetComponentsInChildren<Renderer>(true))
                if (renderer.name.IndexOf("bottle", StringComparison.OrdinalIgnoreCase) >= 0 || renderer.name.IndexOf("beer", StringComparison.OrdinalIgnoreCase) >= 0 || renderer.name.IndexOf("soju", StringComparison.OrdinalIgnoreCase) >= 0 || renderer.transform.root.name.IndexOf("Decoración extra Korean Bar", StringComparison.OrdinalIgnoreCase) >= 0 && renderer.name.IndexOf("Bottle", StringComparison.OrdinalIgnoreCase) >= 0)
                    Debug.Log($"Bartender PROP | {GetPath(renderer.transform)} | center={renderer.bounds.center} size={renderer.bounds.size} min={renderer.bounds.min} max={renderer.bounds.max}", renderer);
    }

    static string GetPath(Transform transform)
    {
        string path = transform.name;
        while (transform.parent != null) { transform = transform.parent; path = transform.name + "/" + path; }
        return path;
    }

    [MenuItem("Bartender/Acomodar botellas sobre la barra")]
    static void ArrangeBarBottles()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.path != OutputScene)
        {
            EditorUtility.DisplayDialog("Abre la escena del bar", "Abre BartenderKoreanBar y vuelve a elegir esta opción.", "Aceptar");
            return;
        }

        var service = GameObject.Find("Punto de entrega");
        var decor = GameObject.Find("Decoración extra Korean Bar");
        var room = GameObject.Find("Interior Korean Bar");
        if (service == null || decor == null || room == null)
        {
            Debug.LogWarning("Bartender: no encontré el punto de entrega, la decoración y el interior para acomodar las botellas.");
            return;
        }

        // Use the actual assembled counter mesh bounds and align each bottle's
        // rendered bottom to the counter top. Keep the row around the service station.
        var counterBounds = FindCounterBounds(room, CalculateBounds(room));
        float surfaceY = counterBounds.max.y + 0.035f;
        float centerZ = service.transform.position.z;
        var bottles = new System.Collections.Generic.List<GameObject>();
        foreach (Transform child in decor.transform)
        {
            string n = child.name;
            if (n.IndexOf("soju", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("cerveza coreana", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Bg_Mo_Bottle", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Bg_Mo_Beer", StringComparison.OrdinalIgnoreCase) >= 0)
                bottles.Add(child.gameObject);
        }

        if (bottles.Count == 0)
        {
            EditorUtility.DisplayDialog("No encontré botellas extra", "No hay botellas decorativas agregadas para acomodar.", "Aceptar");
            return;
        }

        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Acomodar botellas sobre la barra");
        float spacing = Mathf.Min(0.36f, 2.4f / Mathf.Max(1, bottles.Count - 1));
        float startX = service.transform.position.x - spacing * (bottles.Count - 1) * 0.5f;
        for (int i = 0; i < bottles.Count; i++)
        {
            var bottle = bottles[i];
            Undo.RecordObject(bottle.transform, "Alinear botella con la barra");
            bottle.transform.rotation = Quaternion.Euler(0f, 0f, 0f);
            bottle.transform.position = new Vector3(startX + spacing * i, surfaceY, centerZ);
            var bounds = CalculateBounds(bottle);
            bottle.transform.position += Vector3.up * (surfaceY - bounds.min.y);
            EditorUtility.SetDirty(bottle.transform);
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Undo.CollapseUndoOperations(undoGroup);
        Selection.activeObject = null;
        Debug.Log($"Bartender: acomodé {bottles.Count} botellas en una fila sobre la cubierta, a Y={surfaceY:F2}.");
        EditorUtility.DisplayDialog("Botellas acomodadas", $"Acomodé {bottles.Count} botellas en fila sobre la cubierta de la barra.", "Listo");
    }

    // NOTE: this class used to re-dress and SAVE the scene automatically every time Unity opened it
    // (it moved the player to the customer side of the counter). Everything here is menu-driven now;
    // use "Bartender > Configurar juego completo" for the final layout.

    static void RemoveNPCsAndSetBartenderSpawn()
    {
        var scene = SceneManager.GetActiveScene();
        var decor = GameObject.Find("Decoración extra Korean Bar");
        bool changed = false;
        if (decor != null)
        {
            string[] dislikedNPCs = { "Bartender NPC", "Cliente NPC 1", "Cliente NPC 2" };
            foreach (var npcName in dislikedNPCs)
            {
                var npc = decor.transform.Find(npcName);
                if (npc != null) { Undo.DestroyObjectImmediate(npc.gameObject); changed = true; }
            }
        }

        changed |= PrepareBreakableBottles(scene);

        if (changed)
        {
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("Bartender: retiré los NPCs decorativos y moví el inicio del jugador al lado de trabajo de la barra.");
        }
    }

    [MenuItem("Bartender/Quitar NPCs y colocar bartender en la barra")]
    static void ApplyBartenderFirstLayout()
    {
        SessionState.SetBool("BartenderBarRemoveNPCsAndSetSpawn", true);
        RemoveNPCsAndSetBartenderSpawn();
    }

    [MenuItem("Bartender/Preparar botellas agarrables y rompibles")]
    static void PrepareBottleInteractionsFromMenu()
    {
        var scene = SceneManager.GetActiveScene();
        bool changed = PrepareBreakableBottles(scene);
        if (changed)
        {
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
        Debug.Log("Bartender: preparé las botellas encontradas para agarrarlas, lanzarlas y romperlas al impactar.");
    }

    static bool PrepareBreakableBottles(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded) return false;
        bool changed = false;
        var servingBottle = GameObject.Find("Botella de soju para servir");
        var servingPoint = GameObject.Find("Punto de entrega");
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var candidate in root.GetComponentsInChildren<Transform>(true))
            {
                string n = candidate.name.ToLowerInvariant();
                if (!(n.Contains("bottle") || n.Contains("botella") || n.Contains("beer") || n.Contains("cerveza") || n.Contains("soju"))) continue;
                if (candidate.GetComponent<Renderer>() == null && candidate.GetComponentInChildren<Renderer>(true) == null) continue;
                bool hasBottleAncestor = false;
                for (var parent = candidate.parent; parent != null; parent = parent.parent)
                {
                    string p = parent.name.ToLowerInvariant();
                    if (p.Contains("bottle") || p.Contains("botella") || p.Contains("beer") || p.Contains("cerveza") || p.Contains("soju"))
                    { hasBottleAncestor = true; break; }
                }
                if (hasBottleAncestor) continue;

                // Decorative bottles must remain static on their shelves. Remove
                // runtime interaction components accidentally applied to every
                // bottle in an earlier setup. The intentionally added counter
                // row is the exception: those are reachable, playable bottles.
                if (candidate.gameObject != servingBottle)
                {
                    bool isCounterBottle = false;
                    for (var parent = candidate.parent; parent != null; parent = parent.parent)
                        if (parent.name == "Decoración extra Korean Bar") { isCounterBottle = true; break; }
                    if (!isCounterBottle && servingPoint != null)
                    {
                        var bottleBounds = CalculateBounds(candidate.gameObject);
                        isCounterBottle = Vector3.Distance(bottleBounds.center, servingPoint.transform.position) <= 3.5f;
                    }

                    if (isCounterBottle)
                    {
                        foreach (var meshCollider in candidate.GetComponentsInChildren<MeshCollider>(true))
                        {
                            Undo.DestroyObjectImmediate(meshCollider);
                            changed = true;
                        }
                        if (candidate.GetComponentInChildren<Collider>(true) == null)
                        {
                            AddBoundsCollider(candidate.gameObject);
                            changed = true;
                        }
                        if (candidate.GetComponent<Rigidbody>() == null)
                        {
                            var body = Undo.AddComponent<Rigidbody>(candidate.gameObject);
                            body.mass = 0.45f;
                            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                            body.interpolation = RigidbodyInterpolation.Interpolate;
                            changed = true;
                        }
                        if (candidate.GetComponent<XRGrabInteractable>() == null)
                        {
                            Undo.AddComponent<XRGrabInteractable>(candidate.gameObject);
                            changed = true;
                        }
                        if (candidate.GetComponent<BartenderBreakableBottle>() == null)
                        {
                            Undo.AddComponent<BartenderBreakableBottle>(candidate.gameObject);
                            changed = true;
                        }
                    }
                    else
                    {
                        foreach (var breakable in candidate.GetComponents<BartenderBreakableBottle>()) { Undo.DestroyObjectImmediate(breakable); changed = true; }
                        foreach (var grab in candidate.GetComponents<XRGrabInteractable>()) { Undo.DestroyObjectImmediate(grab); changed = true; }
                        foreach (var body in candidate.GetComponents<Rigidbody>()) { Undo.DestroyObjectImmediate(body); changed = true; }
                    }
                    continue;
                }

                foreach (var meshCollider in candidate.GetComponentsInChildren<MeshCollider>(true))
                {
                    Undo.DestroyObjectImmediate(meshCollider);
                    changed = true;
                }
                if (candidate.GetComponent<CapsuleCollider>() == null)
                {
                    AddBoundsCollider(candidate.gameObject);
                    changed = true;
                }

                if (candidate.GetComponent<Rigidbody>() == null)
                {
                    var body = Undo.AddComponent<Rigidbody>(candidate.gameObject);
                    body.mass = 0.45f;
                    body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                    body.interpolation = RigidbodyInterpolation.Interpolate;
                    changed = true;
                }
                if (candidate.GetComponent<XRGrabInteractable>() == null)
                {
                    Undo.AddComponent<XRGrabInteractable>(candidate.gameObject);
                    changed = true;
                }
                if (candidate.GetComponent<BartenderBreakableBottle>() == null)
                {
                    Undo.AddComponent<BartenderBreakableBottle>(candidate.gameObject);
                    changed = true;
                }
            }
        }
        return changed;
    }

    static bool PlaceServiceTextOnVisibleSide()
    {
        var board = GameObject.Find("Pizarra de pedidos");
        var order = GameObject.Find("Texto del pedido");
        var feedback = GameObject.Find("Indicaciones de servicio");
        var service = GameObject.Find("Punto de entrega");
        if (board == null) return false;

        // +Z faces the bartender/player at the counter; keep the board compact
        // and put both text meshes just in front of that face.
        board.transform.rotation = Quaternion.identity;
        board.transform.localScale = new Vector3(0.92f, 0.48f, 0.045f);
        board.transform.position = new Vector3(board.transform.position.x, 2.12f, board.transform.position.z);
        if (order != null)
        {
            order.transform.SetPositionAndRotation(board.transform.position + Vector3.forward * 0.032f, Quaternion.identity);
            order.transform.localScale = Vector3.one * 0.075f;
        }
        if (feedback != null && service != null)
        {
            feedback.transform.SetPositionAndRotation(service.transform.position + Vector3.forward * 0.52f + Vector3.up * 0.48f, Quaternion.identity);
            feedback.transform.localScale = Vector3.one * 0.065f;
            var label = feedback.GetComponent<TMP_Text>();
            if (label != null) label.text = "Inclina la botella sobre el vaso para servir";
        }
        EditorUtility.SetDirty(board);
        if (order != null) EditorUtility.SetDirty(order);
        if (feedback != null) EditorUtility.SetDirty(feedback);
        return true;
    }

    [MenuItem("Bartender/Crear escena nueva Korean Bar VR")]
    public static void CreateScene()
    {
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        if (File.Exists(OutputScene))
        {
            EditorUtility.DisplayDialog("Escena ya creada", "La escena BartenderKoreanBar ya existe. No la sobrescribí para proteger tus cambios.", "Entendido");
            return;
        }
        if (!AssetDatabase.CopyAsset(SourceScene, OutputScene))
        {
            Debug.LogError("Bartender VR: no se pudo duplicar SampleScene. La escena original no se modificó.");
            return;
        }

        var scene = EditorSceneManager.OpenScene(OutputScene, OpenSceneMode.Single);
        KeepOnlyCoreVRObjects(scene);

        var roomPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RoomPrefab);
        if (roomPrefab == null)
        {
            Debug.LogError("Bartender VR: falta el prefab del interior Korean Style Bar. Revisa que la importación haya terminado.");
            return;
        }

        var room = (GameObject)PrefabUtility.InstantiatePrefab(roomPrefab, scene);
        room.name = "Interior Korean Bar";
        var roomBounds = CalculateBounds(room);
        AddStaticRoomColliders(room);

        var counterBounds = FindCounterBounds(room, roomBounds);
        CreatePlayableStation(room, counterBounds);
        ConfigureVRPlayer(counterBounds, roomBounds);
        AddRoomLighting(roomBounds);
        AddSimpleAtmosphere();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.Refresh();
        Debug.Log("Bartender VR: escena nueva creada en Assets/Scenes/BartenderKoreanBar.unity. SampleScene permanece intacta.");
        EditorUtility.DisplayDialog("Escena creada", "BartenderKoreanBar está lista para revisar. SampleScene se conservó sin cambios.", "Abrir escena");
    }

    [MenuItem("Bartender/Preparar Korean Bar para iniciar en Quest")]
    public static void PrepareAsQuestStartScene()
    {
        if (!File.Exists(OutputScene))
        {
            Debug.LogError("Bartender VR: primero crea la escena Korean Bar VR.");
            return;
        }

        var scene = EditorSceneManager.OpenScene(OutputScene, OpenSceneMode.Single);
        var board = GameObject.Find("Pizarra de pedidos");
        PlaceServiceTextOnVisibleSide();
        PrepareBreakableBottles(scene);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        var existing = EditorBuildSettings.scenes;
        bool alreadyIncluded = Array.Exists(existing, s => s.path == OutputScene);
        var scenes = new EditorBuildSettingsScene[existing.Length + (alreadyIncluded ? 0 : 1)];
        scenes[0] = new EditorBuildSettingsScene(OutputScene, true);
        int index = 1;
        foreach (var buildScene in existing)
        {
            if (buildScene.path == OutputScene) continue;
            scenes[index++] = buildScene;
        }
        EditorBuildSettings.scenes = scenes;
        Debug.Log("Bartender VR: BartenderKoreanBar quedó como escena inicial de la lista de compilación para Quest; SampleScene sigue incluida.");
    }

    [MenuItem("Bartender/Agregar decoración al Korean Bar")]
    public static void PopulateKoreanBar()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.path != OutputScene)
        {
            EditorUtility.DisplayDialog("Abre la escena del bar", "Abre Assets/Scenes/BartenderKoreanBar.unity y vuelve a elegir Bartender > Agregar decoración al Korean Bar.", "Aceptar");
            return;
        }
        if (GameObject.Find("Decoración extra Korean Bar") != null)
        {
            EditorUtility.DisplayDialog("Ya está preparado", "La decoración ya está en la escena; no dupliqué los objetos.", "Aceptar");
            return;
        }

        var room = GameObject.Find("Interior Korean Bar");
        var servicePoint = GameObject.Find("Punto de entrega");
        if (room == null || servicePoint == null)
        {
            Debug.LogError("Bartender: no encontré el interior o el punto de entrega en la escena.");
            return;
        }

        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Agregar decoración al Korean Bar");
        var bounds = CalculateBounds(room);
        float floorY = room.transform.position.y;
        Vector3 service = servicePoint.transform.position;
        float guestZ = Mathf.Clamp(service.z + Mathf.Max(3.8f, bounds.size.z * 0.24f), bounds.min.z + 1.4f, bounds.max.z - 1.4f);
        float guestSpacing = Mathf.Clamp(bounds.size.x * 0.16f, 1.35f, 2.15f);
        float guestCenterX = Mathf.Clamp(service.x + 0.25f, bounds.min.x + guestSpacing + 1f, bounds.max.x - guestSpacing - 1f);

        var decor = new GameObject("Decoración extra Korean Bar");
        Undo.RegisterCreatedObjectUndo(decor, "Crear grupo de decoración");
        decor.transform.position = Vector3.zero;

        const string korean = "Assets/EasyAssets/Korean_Style_Bar/BG/Prefabs/";
        var tablePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(korean + "Bg_Mo_Table_001_001.prefab");
        var chairPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(korean + "Bg_Mo_Chair_001_001.prefab");
        var bottlePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(korean + "Bg_Mo_Bottle_001_001.prefab");
        var beerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(korean + "Bg_Mo_Beer_001_001.prefab");
        var boxPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(korean + "Bg_Mo_Box_001_001.prefab");
        if (tablePrefab == null || chairPrefab == null || bottlePrefab == null || beerPrefab == null || boxPrefab == null)
        {
            Undo.DestroyObjectImmediate(decor);
            Debug.LogError("Bartender: no se encontraron todos los prefabs del paquete Korean Style Bar.");
            return;
        }

        // Two small customer tables and chairs fill the clear seating half of the room.
        float[] tableXs = { guestCenterX - guestSpacing, guestCenterX + guestSpacing };
        for (int i = 0; i < tableXs.Length; i++)
        {
            PlacePrefab(tablePrefab, decor.transform, "Mesa coreana " + (i + 1), new Vector3(tableXs[i], floorY, guestZ), Quaternion.identity, true);
            PlacePrefab(chairPrefab, decor.transform, "Silla mesa " + (i + 1) + " izquierda", new Vector3(tableXs[i] - 0.82f, floorY, guestZ), Quaternion.Euler(0f, 90f, 0f), true);
            PlacePrefab(chairPrefab, decor.transform, "Silla mesa " + (i + 1) + " derecha", new Vector3(tableXs[i] + 0.82f, floorY, guestZ), Quaternion.Euler(0f, -90f, 0f), true);
        }

        // Add recognizable Korean beer and soju bottles in a neat row on the bar top.
        float bottleY = service.y + 0.02f;
        float bottleZ = service.z + 0.34f;
        for (int i = 0; i < 7; i++)
        {
            float x = service.x - 1.25f + i * 0.42f;
            var prefab = (i % 3 == 0) ? beerPrefab : bottlePrefab;
            var bottle = PlacePrefab(prefab, decor.transform, (i % 3 == 0 ? "Cerveza coreana " : "Soju de exhibición ") + (i + 1), new Vector3(x, bottleY, bottleZ), Quaternion.Euler(0f, (i % 2) * 18f, 0f), false);
            AddBoundsCollider(bottle);
        }

        // A pair of compact crates sits against the far wall, clear of the walkway.
        PlacePrefab(boxPrefab, decor.transform, "Caja de cerveza izquierda", new Vector3(bounds.center.x - guestSpacing * 1.55f, floorY, guestZ + 1.6f), Quaternion.identity, true);
        PlacePrefab(boxPrefab, decor.transform, "Caja de cerveza derecha", new Vector3(bounds.center.x + guestSpacing * 1.55f, floorY, guestZ + 1.6f), Quaternion.Euler(0f, 12f, 0f), true);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Undo.CollapseUndoOperations(undoGroup);
        Debug.Log("Bartender: agregué dos mesas, cuatro sillas, siete botellas coreanas y dos cajas.");
        EditorUtility.DisplayDialog("Bar coreano ampliado", "Agregué mesas, sillas, botellas de soju y cerveza y cajas. Pulsa Play para recorrerlo.", "Listo");
    }

    static GameObject PlacePrefab(GameObject prefab, Transform parent, string name, Vector3 position, Quaternion rotation, bool addCollider)
    {
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        Undo.RegisterCreatedObjectUndo(instance, "Colocar " + name);
        instance.name = name;
        instance.transform.SetParent(parent, true);
        instance.transform.SetPositionAndRotation(position, rotation);
        var bounds = CalculateBounds(instance);
        instance.transform.position += Vector3.up * (position.y - bounds.min.y);
        if (addCollider) AddBoundsCollider(instance);
        return instance;
    }

    static void AddBoundsCollider(GameObject go)
    {
        if (go.GetComponentInChildren<Collider>(true) != null) return;
        var renderers = go.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0) return;
        var bounds = CalculateBounds(go);
        var collider = Undo.AddComponent<BoxCollider>(go);
        collider.center = go.transform.InverseTransformPoint(bounds.center);
        var scale = go.transform.lossyScale;
        collider.size = new Vector3(bounds.size.x / Mathf.Max(0.001f, Mathf.Abs(scale.x)), bounds.size.y / Mathf.Max(0.001f, Mathf.Abs(scale.y)), bounds.size.z / Mathf.Max(0.001f, Mathf.Abs(scale.z)));
    }

    static void AddIdleNPC(string prefabPath, Transform parent, string name, Vector3 position, float yaw)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null) { Debug.LogWarning("Bartender: no se encontró " + prefabPath); return; }
        var npc = PlacePrefab(prefab, parent, name, position, Quaternion.Euler(0f, yaw, 0f), false);
        var animator = npc.GetComponent<Animator>();
        if (animator != null)
        {
            animator.applyRootMotion = false;
            animator.speed = 0.85f;
            animator.Play("Idle", 0, (name.GetHashCode() & 0x7fff) / 32767f);
        }
        var bounds = CalculateBounds(npc);
        var capsule = Undo.AddComponent<CapsuleCollider>(npc);
        capsule.center = npc.transform.InverseTransformPoint(bounds.center);
        capsule.height = Mathf.Max(1.55f, bounds.size.y);
        capsule.radius = Mathf.Clamp(Mathf.Max(bounds.size.x, bounds.size.z) * 0.28f, 0.22f, 0.34f);
    }

    static void KeepOnlyCoreVRObjects(Scene scene)
    {
        foreach (var root in scene.GetRootGameObjects())
        {
            bool keep = root.name == "Directional Light" || root.name == "Global Volume" ||
                        root.name == "XR Origin (VR)" || root.name == "XR Interaction Manager" ||
                        root.name == "Input Action Manager";
            if (!keep) UnityEngine.Object.DestroyImmediate(root);
        }

        if (UnityEngine.Object.FindFirstObjectByType<XRInteractionManager>() == null)
            new GameObject("XR Interaction Manager").AddComponent<XRInteractionManager>();

        var manager = UnityEngine.Object.FindFirstObjectByType<XRInteractionManager>();
        foreach (var interactor in UnityEngine.Object.FindObjectsByType<XRDirectInteractor>(FindObjectsSortMode.None))
            interactor.interactionManager = manager;
    }

    static Bounds CalculateBounds(GameObject root)
    {
        var renderers = root.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0) return new Bounds(root.transform.position, new Vector3(8, 4, 8));
        var bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
        return bounds;
    }

    static Bounds FindCounterBounds(GameObject room, Bounds fallback)
    {
        Bounds result = default;
        bool found = false;
        foreach (var renderer in room.GetComponentsInChildren<Renderer>(true))
        {
            string n = renderer.transform.name;
            if (n.IndexOf("Counter", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Bar", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (!found) { result = renderer.bounds; found = true; }
                else result.Encapsulate(renderer.bounds);
            }
        }
        if (!found || result.size.y < 0.35f || result.size.y > 2.5f)
        {
            // The prefab's assembled counter is one of its wider, waist-high meshes.
            foreach (var renderer in room.GetComponentsInChildren<Renderer>(true))
            {
                var b = renderer.bounds;
                if (b.size.x > 1.2f && b.size.y > 0.45f && b.size.y < 1.6f && b.size.z > 0.4f)
                {
                    if (!found) { result = b; found = true; }
                    else result.Encapsulate(b);
                }
            }
        }
        return found ? result : new Bounds(fallback.center + Vector3.forward, new Vector3(3, 1.1f, 1.4f));
    }

    static void AddStaticRoomColliders(GameObject room)
    {
        foreach (var filter in room.GetComponentsInChildren<MeshFilter>(true))
        {
            var mesh = filter.sharedMesh;
            var go = filter.gameObject;
            if (mesh == null || go.GetComponent<Collider>() != null) continue;
            var collider = go.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh;
        }
    }

    static void CreatePlayableStation(GameObject room, Bounds counter)
    {
        var station = new GameObject("Estación de servicio");
        float top = counter.max.y + 0.04f;
        float z = counter.center.z;
        float centerX = counter.center.x;

        // Import the actual bottle mesh as an interactive pouring bottle.
        var bottlePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BottlePrefab);
        GameObject bottle;
        if (bottlePrefab != null)
        {
            bottle = (GameObject)PrefabUtility.InstantiatePrefab(bottlePrefab, station.transform);
            bottle.name = "Botella de soju para servir";
            var b = CalculateBounds(bottle);
            bottle.transform.position = new Vector3(centerX - 0.34f, top - b.min.y, z);
            b = CalculateBounds(bottle);
            var capsule = bottle.AddComponent<CapsuleCollider>();
            capsule.direction = 1;
            capsule.center = bottle.transform.InverseTransformPoint(b.center);
            capsule.height = Mathf.Max(0.2f, b.size.y / Mathf.Max(0.01f, bottle.transform.lossyScale.y));
            capsule.radius = Mathf.Max(0.06f, Mathf.Max(b.size.x, b.size.z) * 0.34f / Mathf.Max(0.01f, Mathf.Max(bottle.transform.lossyScale.x, bottle.transform.lossyScale.z)));
        }
        else
        {
            bottle = MakeBottle(station.transform, new Vector3(centerX - 0.34f, top + 0.38f, z));
        }
        AddGrabPhysics(bottle, 0.55f);
        bottle.AddComponent<BartenderDrinkBottle>();

        var glass = MakeGlass(station.transform, new Vector3(centerX + 0.03f, top + 0.19f, z));
        var shaker = MakeShaker(station.transform, new Vector3(centerX + 0.43f, top + 0.23f, z));
        AddGrabPhysics(shaker, 0.4f);

        var serve = new GameObject("Punto de entrega");
        serve.transform.SetParent(station.transform, false);
        serve.transform.position = new Vector3(centerX + Mathf.Min(0.85f, counter.extents.x * 0.42f), top + 0.01f, z);
        var pad = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pad.name = "Zona verde de entrega";
        pad.transform.SetParent(serve.transform, false);
        pad.transform.localPosition = Vector3.zero;
        pad.transform.localScale = new Vector3(0.42f, 0.015f, 0.42f);
        SetColor(pad, new Color(0.06f, 0.58f, 0.28f), 0.45f);
        var padTrigger = new GameObject("Detector de vaso servido");
        padTrigger.transform.SetParent(serve.transform, false);
        padTrigger.transform.localPosition = new Vector3(0f, 0.22f, 0f);
        var trigger = padTrigger.AddComponent<BoxCollider>();
        trigger.isTrigger = true;
        trigger.size = new Vector3(0.62f, 0.50f, 0.62f);
        padTrigger.AddComponent<BartenderServePad>();

        var board = GameObject.CreatePrimitive(PrimitiveType.Cube);
        board.name = "Pizarra de pedidos";
        board.transform.position = new Vector3(centerX, top + 0.93f, z + Mathf.Min(0.4f, counter.extents.z * 0.25f));
        board.transform.localScale = new Vector3(1.2f, 0.72f, 0.055f);
        board.transform.rotation = Quaternion.identity;
        SetColor(board, new Color(0.035f, 0.07f, 0.065f));

        var orderObject = new GameObject("Texto del pedido");
        orderObject.transform.SetPositionAndRotation(board.transform.position + Vector3.back * 0.032f, Quaternion.identity);
        orderObject.transform.localScale = Vector3.one * 0.12f;
        var order = orderObject.AddComponent<TextMeshPro>();
        order.text = "PEDIDO 1\nLimonada\nLlena al 35% y entrega";
        order.fontSize = 3.1f;
        order.alignment = TextAlignmentOptions.Center;
        order.color = new Color(1f, 0.84f, 0.51f);

        var feedbackObject = new GameObject("Indicaciones de servicio");
        feedbackObject.transform.SetPositionAndRotation(new Vector3(centerX, top + 0.46f, z - 0.54f), Quaternion.identity);
        feedbackObject.transform.localScale = Vector3.one * 0.08f;
        var feedback = feedbackObject.AddComponent<TextMeshPro>();
        feedback.text = "Inclina la botella sobre el vaso";
        feedback.fontSize = 2.4f;
        feedback.alignment = TextAlignmentOptions.Center;
        feedback.color = Color.white;

        var manager = new GameObject("Bartender Order Manager").AddComponent<BartenderOrderManager>();
        var serialized = new SerializedObject(manager);
        serialized.FindProperty("orderLabel").objectReferenceValue = order;
        serialized.FindProperty("feedbackLabel").objectReferenceValue = feedback;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    static GameObject MakeBottle(Transform parent, Vector3 position)
    {
        var bottle = new GameObject("Botella de limón");
        bottle.transform.SetParent(parent);
        bottle.transform.position = position;
        bottle.transform.localScale = Vector3.one * 0.75f;
        var body = Part(bottle.transform, "Cuerpo verde", PrimitiveType.Cylinder, new Vector3(0, 0.27f, 0), new Vector3(0.26f, 0.34f, 0.26f), new Color(0.04f, 0.28f, 0.12f));
        Part(bottle.transform, "Hombro", PrimitiveType.Sphere, new Vector3(0, 0.52f, 0), new Vector3(0.25f, 0.15f, 0.25f), new Color(0.05f, 0.34f, 0.14f));
        Part(bottle.transform, "Cuello", PrimitiveType.Cylinder, new Vector3(0, 0.66f, 0), new Vector3(0.12f, 0.18f, 0.12f), new Color(0.04f, 0.24f, 0.10f));
        Part(bottle.transform, "Etiqueta dorada", PrimitiveType.Cylinder, new Vector3(0, 0.27f, 0), new Vector3(0.268f, 0.12f, 0.268f), new Color(0.84f, 0.65f, 0.27f));
        var collider = bottle.AddComponent<CapsuleCollider>();
        collider.center = new Vector3(0, 0.38f, 0);
        collider.height = 0.82f;
        collider.radius = 0.14f;
        return bottle;
    }

    static GameObject MakeGlass(Transform parent, Vector3 position)
    {
        var glass = new GameObject("Vaso de cristal");
        glass.transform.SetParent(parent);
        glass.transform.SetPositionAndRotation(position, Quaternion.identity);
        glass.transform.localScale = new Vector3(0.17f, 0.19f, 0.17f);
        var collider = glass.AddComponent<CapsuleCollider>();
        collider.center = new Vector3(0f, 0.02f, 0f);
        collider.height = 1.95f;
        collider.radius = 0.95f;
        Part(glass.transform, "Cristal", PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.92f, 0.9f, 0.92f), new Color(0.52f, 0.84f, 0.88f, 0.22f), true);
        Part(glass.transform, "Borde", PrimitiveType.Cylinder, new Vector3(0f, 0.88f, 0f), new Vector3(1.02f, 0.06f, 1.02f), new Color(0.75f, 0.91f, 0.90f));
        Part(glass.transform, "Base", PrimitiveType.Cylinder, new Vector3(0f, -0.88f, 0f), new Vector3(1.06f, 0.10f, 1.06f), new Color(0.55f, 0.82f, 0.84f));
        var liquid = Part(glass.transform, "Liquid Inside", PrimitiveType.Cylinder, new Vector3(0f, -0.94f, 0f), new Vector3(0.74f, 0.001f, 0.74f), new Color(0.95f, 0.20f, 0.04f));
        liquid.SetActive(false);
        var logic = glass.AddComponent<BartenderDrinkGlass>();
        var data = new SerializedObject(logic);
        data.FindProperty("liquidVisual").objectReferenceValue = liquid.transform;
        data.ApplyModifiedPropertiesWithoutUndo();
        AddGrabPhysics(glass, 0.22f);
        return glass;
    }

    static GameObject MakeShaker(Transform parent, Vector3 position)
    {
        var shaker = new GameObject("Coctelera de acero");
        shaker.transform.SetParent(parent);
        shaker.transform.SetPositionAndRotation(position, Quaternion.identity);
        shaker.transform.localScale = Vector3.one * 0.55f;
        Part(shaker.transform, "Acero", PrimitiveType.Cylinder, new Vector3(0, 0.25f, 0), new Vector3(0.34f, 0.42f, 0.34f), new Color(0.58f, 0.65f, 0.68f));
        Part(shaker.transform, "Collar", PrimitiveType.Cylinder, new Vector3(0, 0.64f, 0), new Vector3(0.27f, 0.10f, 0.27f), new Color(0.76f, 0.79f, 0.80f));
        Part(shaker.transform, "Tapa", PrimitiveType.Cylinder, new Vector3(0, 0.76f, 0), new Vector3(0.22f, 0.12f, 0.22f), new Color(0.80f, 0.82f, 0.82f));
        var col = shaker.AddComponent<CapsuleCollider>();
        col.center = new Vector3(0, 0.35f, 0);
        col.height = 0.9f;
        col.radius = 0.18f;
        return shaker;
    }

    static void ConfigureVRPlayer(Bounds counter, Bounds room)
    {
        var origin = GameObject.Find("XR Origin (VR)");
        if (origin == null) return;
        float standOff = Mathf.Clamp(counter.extents.z + 0.75f, 1.05f, 2.0f);
        origin.transform.position = new Vector3(counter.center.x, 0f, counter.center.z - standOff);
        origin.transform.rotation = Quaternion.identity;

        var cameraOffset = origin.transform.Find("Camera Offset");
        if (cameraOffset != null)
        {
            foreach (Transform child in cameraOffset)
                if (child.name.Contains("Controller")) child.gameObject.SetActive(true);
        }
        var preview = GameObject.Find("Bartender Preview Camera");
        if (preview != null) UnityEngine.Object.DestroyImmediate(preview);
    }

    static void AddRoomLighting(Bounds bounds)
    {
        var lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
        if (lights.Length == 0)
        {
            var sun = new GameObject("Luz principal cálida").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.84f, 0.68f);
            sun.intensity = 0.8f;
            sun.transform.rotation = Quaternion.Euler(45f, -28f, 0f);
        }
        var fillObject = new GameObject("Luz cálida de barra");
        fillObject.transform.position = new Vector3(bounds.center.x, bounds.max.y - 0.65f, bounds.center.z);
        var fill = fillObject.AddComponent<Light>();
        fill.type = LightType.Point;
        fill.color = new Color(1f, 0.60f, 0.32f);
        fill.intensity = 2.2f;
        fill.range = Mathf.Max(5f, bounds.size.x * 0.9f);
    }

    static void AddSimpleAtmosphere()
    {
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.30f, 0.27f, 0.31f);
        RenderSettings.reflectionIntensity = 0.65f;
    }

    static GameObject Part(Transform parent, string name, PrimitiveType type, Vector3 position, Vector3 scale, Color color, bool transparent = false)
    {
        var part = GameObject.CreatePrimitive(type);
        part.name = name;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = position;
        part.transform.localScale = scale;
        var collider = part.GetComponent<Collider>();
        if (collider != null) UnityEngine.Object.DestroyImmediate(collider);
        SetColor(part, color, transparent ? 0.32f : 0.05f);
        return part;
    }

    static void AddGrabPhysics(GameObject go, float mass)
    {
        var body = go.GetComponent<Rigidbody>();
        if (body == null) body = go.AddComponent<Rigidbody>();
        body.mass = mass;
        body.collisionDetectionMode = CollisionDetectionMode.Continuous;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        if (go.GetComponent<XRGrabInteractable>() == null) go.AddComponent<XRGrabInteractable>();
    }

    static void SetColor(GameObject go, Color color, float smoothness = 0.15f)
    {
        var renderer = go.GetComponent<Renderer>();
        if (renderer == null) return;
        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var material = new Material(shader);
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color")) material.SetColor("_Color", color);
        if (color.a < 0.99f && material.HasProperty("_Surface"))
        {
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetInt("_ZWrite", 0);
            material.DisableKeyword("_SURFACE_TYPE_OPAQUE");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
        if (material.HasProperty("_Surface") && color.a < 0.99f) material.SetFloat("_Surface", 1f);
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
        material.color = color;
        renderer.sharedMaterial = material;
    }

    // Used by BartenderGameSetup to recreate station pieces that are missing from the scene.
    public static GameObject CreateGlassAt(Transform parent, Vector3 position) => MakeGlass(parent, position);
    public static GameObject CreateShakerAt(Transform parent, Vector3 position)
    {
        var shaker = MakeShaker(parent, position);
        AddGrabPhysics(shaker, 0.4f);
        return shaker;
    }

    public static GameObject CreatePadMarker(Transform parent)
    {
        var pad = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pad.name = "Zona verde de entrega";
        pad.transform.SetParent(parent, false);
        pad.transform.localPosition = Vector3.zero;
        pad.transform.localScale = new Vector3(0.42f, 0.015f, 0.42f);
        SetColor(pad, new Color(0.06f, 0.58f, 0.28f), 0.45f);
        var col = pad.GetComponent<Collider>();
        if (col != null) UnityEngine.Object.DestroyImmediate(col);
        return pad;
    }
}
