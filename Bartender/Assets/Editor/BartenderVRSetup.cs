using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using System;
using System.IO;
using TMPro;

public static class BartenderVRSetup
{
    [MenuItem("Bartender/Configurar VR para Quest 3")]
    public static void Configure()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        var manager = UnityEngine.Object.FindFirstObjectByType<XRInteractionManager>();
        if (manager == null)
        {
            var go = new GameObject("XR Interaction Manager");
            manager = go.AddComponent<XRInteractionManager>();
        }

        foreach (var interactor in UnityEngine.Object.FindObjectsByType<UnityEngine.XR.Interaction.Toolkit.Interactors.XRDirectInteractor>(FindObjectsSortMode.None))
            interactor.interactionManager = manager;

        var cameraOffset = GameObject.Find("Camera Offset");
        if (cameraOffset != null)
        {
            AddPrefabIfMissing(cameraOffset.transform, "XR Controller Left", "Assets/Samples/XR Interaction Toolkit/3.6.1/Starter Assets/Prefabs/Controllers/XR Controller Left.prefab");
            AddPrefabIfMissing(cameraOffset.transform, "XR Controller Right", "Assets/Samples/XR Interaction Toolkit/3.6.1/Starter Assets/Prefabs/Controllers/XR Controller Right.prefab");
        }

        var actionManagerType = Type.GetType("UnityEngine.XR.Interaction.Toolkit.Inputs.InputActionManager, Unity.XR.Interaction.Toolkit");
        if (actionManagerType != null && UnityEngine.Object.FindFirstObjectByType(actionManagerType) == null)
        {
            var actionManager = new GameObject("Input Action Manager");
            var component = actionManager.AddComponent(actionManagerType);
            var guids = AssetDatabase.FindAssets("XRI Default Input Actions t:InputActionAsset");
            if (guids.Length > 0)
            {
                var so = new SerializedObject(component);
                var list = so.FindProperty("m_ActionAssets");
                list.arraySize = 1;
                list.GetArrayElementAtIndex(0).objectReferenceValue = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(AssetDatabase.GUIDToAssetPath(guids[0]));
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        if (UnityEngine.Object.FindFirstObjectByType<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>() == null)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "Objeto de Prueba - Agarrable";
            cube.transform.position = new Vector3(0f, 1.2f, 1.2f);
            cube.transform.localScale = Vector3.one * 0.25f;
            var body = cube.AddComponent<Rigidbody>();
            body.mass = 0.2f;
            cube.AddComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Bartender VR: configuración completada. Controladores, entrada, interacción y objeto de prueba listos.");
    }

    [MenuItem("Bartender/Crear estación de bartender")]
    public static void CreateBartenderStation()
    {
        var root = GameObject.Find("Bartender Station") ?? new GameObject("Bartender Station");

        CreateStaticCube(root.transform, "Barra", new Vector3(0f, 0.75f, 1.5f), new Vector3(2.8f, 1.5f, 1.2f), new Color(0.25f, 0.10f, 0.04f));
        CreateStaticCube(root.transform, "Piso", new Vector3(0f, -0.08f, 1.5f), new Vector3(5f, 0.1f, 5f), new Color(0.12f, 0.12f, 0.14f));

        CreateGrabObject(root.transform, "Vaso", PrimitiveType.Cylinder, new Vector3(-0.65f, 1.65f, 1.25f), new Vector3(0.28f, 0.35f, 0.28f), new Color(0.25f, 0.75f, 0.95f), 0.25f);
        CreateGrabObject(root.transform, "Botella", PrimitiveType.Capsule, new Vector3(0f, 1.85f, 1.25f), new Vector3(0.28f, 0.55f, 0.28f), new Color(0.05f, 0.35f, 0.12f), 0.5f);
        CreateGrabObject(root.transform, "Coctelera", PrimitiveType.Cylinder, new Vector3(0.7f, 1.72f, 1.25f), new Vector3(0.35f, 0.45f, 0.35f), new Color(0.7f, 0.72f, 0.75f), 0.6f);

        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        Debug.Log("Bartender VR: estación creada con barra, vaso, botella y coctelera.");
    }

    [MenuItem("Bartender/Acomodar vista de prueba")]
    public static void AdjustPreview()
    {
        // Hide the oversized imported sample bar; the compact room is the playable scene.
        var oversizedBar = GameObject.Find("Kenney Bar");
        if (oversizedBar != null) oversizedBar.SetActive(false);

        var bar = GameObject.Find("Barra");
        if (bar != null)
        {
            bar.transform.position = new Vector3(0f, 0.4f, 1.5f);
            bar.transform.localScale = new Vector3(2.8f, 0.8f, 1.2f);
        }

        var cameraOffset = GameObject.Find("Camera Offset");
        if (cameraOffset != null)
            cameraOffset.transform.localPosition = Vector3.zero;

        // GameObject.Find no encuentra objetos XR inactivos; buscarlo también
        // cuando está apagado para poder reactivarlo desde el editor.
        GameObject mainCamera = null;
        foreach (var candidate in Resources.FindObjectsOfTypeAll<GameObject>())
        {
            if (candidate.name == "Main Camera" && candidate.scene.IsValid())
            {
                mainCamera = candidate;
                break;
            }
        }
        if (mainCamera != null)
        {
            // Keep a useful editor view while preserving head tracking on Quest.
            mainCamera.SetActive(true);
            var xrCamera = mainCamera.GetComponent<Camera>();
            if (xrCamera != null)
            {
                xrCamera.enabled = true;
                xrCamera.clearFlags = CameraClearFlags.Skybox;
                xrCamera.cullingMask = ~0;
                xrCamera.targetDisplay = 0;
                xrCamera.fieldOfView = 60f;
            }
            foreach (var behaviour in mainCamera.GetComponents<Behaviour>())
                if (behaviour.GetType().Name.Contains("TrackedPoseDriver")) behaviour.enabled = true;
            mainCamera.transform.localPosition = new Vector3(0f, 1.7f, -3.5f);
            mainCamera.transform.localRotation = Quaternion.LookRotation(new Vector3(0f, 1.55f, 1.8f) - mainCamera.transform.position);
            EditorUtility.SetDirty(mainCamera);
        }

        var preview = GameObject.Find("Bartender Preview Camera");
        if (preview == null) preview = new GameObject("Bartender Preview Camera");
        preview.transform.position = new Vector3(0f, 1.7f, -3.5f);
        preview.transform.LookAt(new Vector3(0f, 1.55f, 1.8f));
        // No usar ?? aquí: Unity puede devolver un componente nulo destruido
        // que todavía parece existir para C#.
        var previewCamera = preview.GetComponent<Camera>();
        if (previewCamera == null) previewCamera = preview.AddComponent<Camera>();
        previewCamera.fieldOfView = 60f;
        previewCamera.clearFlags = CameraClearFlags.Skybox;
        previewCamera.cullingMask = ~0;
        previewCamera.targetDisplay = 0;
        previewCamera.tag = "MainCamera";
        preview.SetActive(true);
        previewCamera.enabled = false;
        EditorUtility.SetDirty(previewCamera);

        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        Debug.Log("Bartender VR: vista de prueba acomodada.");
    }

    [MenuItem("Bartender/Mejorar objetos de bartender")]
    public static void ImproveBartenderObjects()
    {
        var station = GameObject.Find("Bartender Station");
        if (station == null) return;

        DestroyChild(station.transform, "Vaso");
        DestroyChild(station.transform, "Botella");
        DestroyChild(station.transform, "Coctelera");
        var bar = station.transform.Find("Barra");
        float top = bar != null ? bar.position.y + bar.lossyScale.y * 0.5f : 0.8f;
        if (bar != null) AddBarVisualDetails(bar);

        // Tumbler with a broad glass body, rim and weighted foot. The root is
        // the grab/collision body; visual pieces have no competing colliders.
        var glass = MakeGrabbable(station.transform, "Vaso", new Vector3(-0.20f, top + 0.35f, 1.15f), 0.25f);
        glass.transform.localScale = new Vector3(0.28f, 0.35f, 0.28f);
        var glassCollider = glass.AddComponent<BoxCollider>();
        glassCollider.size = new Vector3(1f, 1.65f, 1f);
        var glassBody = CreatePart(glass.transform, "Cristal", PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.94f, 0.88f, 0.94f), new Color(0.30f, 0.73f, 0.81f, 0.45f));
        SetTransparent(glassBody, new Color(0.30f, 0.73f, 0.81f, 0.36f));
        CreatePart(glass.transform, "Borde del vaso", PrimitiveType.Cylinder, new Vector3(0f, 0.84f, 0f), new Vector3(1.02f, 0.08f, 1.02f), new Color(0.67f, 0.88f, 0.88f));
        CreatePart(glass.transform, "Base del vaso", PrimitiveType.Cylinder, new Vector3(0f, -0.85f, 0f), new Vector3(1.08f, 0.12f, 1.08f), new Color(0.45f, 0.78f, 0.82f));
        var liquid = CreatePart(glass.transform, "Liquid Inside", PrimitiveType.Cylinder, new Vector3(0f, -0.94f, 0f), new Vector3(0.70f, 0.001f, 0.70f), new Color(0.95f, 0.18f, 0.04f));
        liquid.SetActive(false);
        var glassLogic = glass.AddComponent<BartenderDrinkGlass>();
        var glassData = new SerializedObject(glassLogic);
        glassData.FindProperty("liquidVisual").objectReferenceValue = liquid.transform;
        glassData.ApplyModifiedPropertiesWithoutUndo();

        // Green bottle with shoulder, neck, lip, cap and a visible product label.
        var bottle = MakeGrabbable(station.transform, "Botella", new Vector3(-0.85f, top, 1.15f), 0.5f);
        var capsule = bottle.AddComponent<CapsuleCollider>();
        capsule.center = new Vector3(0f, 0.40f, 0f);
        capsule.height = 0.82f;
        capsule.radius = 0.18f;
        CreatePart(bottle.transform, "Cuerpo verde", PrimitiveType.Cylinder, new Vector3(0f, 0.28f, 0f), new Vector3(0.34f, 0.52f, 0.34f), new Color(0.04f, 0.27f, 0.12f));
        CreatePart(bottle.transform, "Hombro", PrimitiveType.Sphere, new Vector3(0f, 0.52f, 0f), new Vector3(0.34f, 0.20f, 0.34f), new Color(0.05f, 0.31f, 0.14f));
        CreatePart(bottle.transform, "Cuello", PrimitiveType.Cylinder, new Vector3(0f, 0.66f, 0f), new Vector3(0.15f, 0.22f, 0.15f), new Color(0.04f, 0.25f, 0.11f));
        CreatePart(bottle.transform, "Boca de botella", PrimitiveType.Cylinder, new Vector3(0f, 0.78f, 0f), new Vector3(0.19f, 0.045f, 0.19f), new Color(0.84f, 0.75f, 0.48f));
        CreatePart(bottle.transform, "Etiqueta", PrimitiveType.Cylinder, new Vector3(0f, 0.28f, 0f), new Vector3(0.35f, 0.15f, 0.35f), new Color(0.87f, 0.67f, 0.25f));
        var labelObject = new GameObject("Marca LIMÓN");
        labelObject.transform.SetParent(bottle.transform, false);
        labelObject.transform.localPosition = new Vector3(0f, 0.30f, -0.177f);
        labelObject.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        labelObject.transform.localScale = Vector3.one * 0.055f;
        var label = labelObject.AddComponent<TextMeshPro>();
        label.text = "LIMÓN";
        label.fontSize = 3.2f;
        label.alignment = TextAlignmentOptions.Center;
        label.color = new Color(0.17f, 0.09f, 0.025f);
        bottle.AddComponent<BartenderDrinkBottle>();

        // Stainless shaker with a separate tapered-looking lid and collar.
        var shaker = MakeGrabbable(station.transform, "Coctelera", new Vector3(0.75f, top, 1.15f), 0.6f);
        var shakerCollider = shaker.AddComponent<CapsuleCollider>();
        shakerCollider.center = new Vector3(0f, 0.34f, 0f);
        shakerCollider.height = 0.70f;
        shakerCollider.radius = 0.18f;
        CreatePart(shaker.transform, "Acero", PrimitiveType.Cylinder, new Vector3(0f, 0.32f, 0f), new Vector3(0.36f, 0.62f, 0.36f), new Color(0.54f, 0.61f, 0.66f));
        CreatePart(shaker.transform, "Cuello de coctelera", PrimitiveType.Cylinder, new Vector3(0f, 0.66f, 0f), new Vector3(0.25f, 0.12f, 0.25f), new Color(0.72f, 0.77f, 0.79f));
        CreatePart(shaker.transform, "Tapa", PrimitiveType.Cylinder, new Vector3(0f, 0.78f, 0f), new Vector3(0.21f, 0.12f, 0.21f), new Color(0.77f, 0.81f, 0.83f));

        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        Debug.Log("Bartender VR: objetos mejorados con formas y piezas reconocibles.");
    }

    [MenuItem("Bartender/Construir bar con kit gratuito")]
    public static void BuildKenneyBar()
    {
        var oldStation = GameObject.Find("Bartender Station");
        if (oldStation != null) oldStation.SetActive(false);
        var old = GameObject.Find("Kenney Bar");
        if (old != null) UnityEngine.Object.DestroyImmediate(old);
        var root = new GameObject("Kenney Bar");
        root.transform.localScale = Vector3.one * 0.6f;

        AddKenney(root.transform, "Piso", "floorFull.fbx", new Vector3(0f, -0.1f, 3f), new Vector3(7f, 1f, 7f));
        AddKenney(root.transform, "Pared Fondo", "wall.fbx", new Vector3(0f, 1.5f, 6.2f), new Vector3(7f, 3f, 1f));
        AddKenney(root.transform, "Barra Principal", "kitchenBar.fbx", new Vector3(0f, 0.8f, 3.8f), Vector3.one * 2f);
        AddKenney(root.transform, "Barra Lateral", "kitchenBarEnd.fbx", new Vector3(-2.1f, 0.8f, 3.8f), Vector3.one * 2f);
        AddKenney(root.transform, "Banco Izquierdo", "stoolBar.fbx", new Vector3(-1.2f, 0f, 2.65f), Vector3.one * 1.5f);
        AddKenney(root.transform, "Banco Derecho", "stoolBar.fbx", new Vector3(1.2f, 0f, 2.65f), Vector3.one * 1.5f);
        AddKenney(root.transform, "Mesa Lateral", "tableRound.fbx", new Vector3(3.2f, 0f, 2.8f), Vector3.one * 1.5f);
        AddKenney(root.transform, "Silla Lateral", "chairRounded.fbx", new Vector3(3.2f, 0f, 1.8f), Vector3.one * 1.4f);
        AddKenney(root.transform, "Lámpara", "lampRoundFloor.fbx", new Vector3(-3.2f, 0f, 4.2f), Vector3.one * 1.5f);
        AddKenney(root.transform, "Mueble Trasero", "kitchenCabinetUpperDouble.fbx", new Vector3(0f, 2.4f, 5.7f), Vector3.one * 1.5f);
        AddKenney(root.transform, "Máquina de Café", "kitchenCoffeeMachine.fbx", new Vector3(1.2f, 1.7f, 4.7f), Vector3.one * 1.2f);

        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Bartender VR: escenario construido con el kit gratuito Kenney.");
    }

    [MenuItem("Bartender/Construir mundo pequeño acogedor")]
    public static void BuildCozySmallWorld()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        var old = GameObject.Find("Mundo Bartender - Decoración");
        if (old != null) UnityEngine.Object.DestroyImmediate(old);

        // The existing Kenney bar is scaled to 0.6. Build this shell at full
        // scale around the player's standing position, with an open front.
        var root = new GameObject("Mundo Bartender - Decoración");
        var wood = new Color(0.16f, 0.055f, 0.028f);
        var dark = new Color(0.055f, 0.035f, 0.045f);
        var brass = new Color(0.72f, 0.42f, 0.12f);
        var teal = new Color(0.035f, 0.20f, 0.22f);

        CreateWorldCube(root.transform, "Piso de madera", new Vector3(0, -0.12f, 2.8f), new Vector3(8, 0.18f, 8), wood);
        CreateWorldCube(root.transform, "Pared trasera", new Vector3(0, 2.0f, 6.6f), new Vector3(8, 4.2f, 0.22f), dark);
        CreateWorldCube(root.transform, "Pared lateral izquierda", new Vector3(-4.0f, 2.0f, 2.8f), new Vector3(0.22f, 4.2f, 7.8f), dark);
        CreateWorldCube(root.transform, "Pared lateral derecha", new Vector3(4.0f, 2.0f, 2.8f), new Vector3(0.22f, 4.2f, 7.8f), dark);
        CreateWorldCube(root.transform, "Franja superior", new Vector3(0, 4.05f, 2.8f), new Vector3(8, 0.2f, 7.8f), wood);

        // Back-bar shelving, bottles and a simple illuminated sign.
        for (int row = 0; row < 2; row++)
        {
            float y = 2.05f + row * 0.78f;
            CreateWorldCube(root.transform, "Estante " + (row + 1), new Vector3(0, y, 5.95f), new Vector3(4.8f, 0.10f, 0.48f), wood);
            for (int i = 0; i < 7; i++)
            {
                float x = -2.0f + i * (4.0f / 6f);
                var bottle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                bottle.name = "Botella decorativa";
                bottle.transform.SetParent(root.transform);
                bottle.transform.SetPositionAndRotation(new Vector3(x, y + 0.32f, 5.86f), Quaternion.identity);
                bottle.transform.localScale = new Vector3(0.16f, 0.30f, 0.16f);
                ApplyColor(bottle, new Color(0.08f + (i % 3) * 0.07f, 0.22f + (i % 2) * 0.1f, 0.12f));
                var neck = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                neck.name = "Cuello de botella";
                neck.transform.SetParent(bottle.transform);
                neck.transform.localPosition = new Vector3(0, 0.72f, 0);
                neck.transform.localScale = new Vector3(0.55f, 0.45f, 0.55f);
                ApplyColor(neck, new Color(0.08f, 0.24f, 0.12f));
            }
        }
        CreateWorldCube(root.transform, "Letrero", new Vector3(0, 3.25f, 6.38f), new Vector3(2.8f, 0.62f, 0.12f), teal);
        CreateWorldCube(root.transform, "Borde dorado del letrero", new Vector3(0, 3.25f, 6.29f), new Vector3(2.55f, 0.05f, 0.035f), brass);

        // Seating area and warm ceiling pendants keep the playable footprint small.
        AddKenney(root.transform, "Mesa de cliente", "tableRound.fbx", new Vector3(2.65f, 0f, 2.2f), Vector3.one * 1.05f);
        AddKenney(root.transform, "Banco cliente", "stoolBar.fbx", new Vector3(2.65f, 0f, 1.25f), Vector3.one * 1.0f);
        AddKenney(root.transform, "Planta decorativa", "plantSmall1.fbx", new Vector3(-3.25f, 0f, 5.3f), Vector3.one * 1.2f);
        for (int i = 0; i < 3; i++)
        {
            float x = -2.4f + i * 2.4f;
            CreateWorldCube(root.transform, "Cable lámpara", new Vector3(x, 3.78f, 2.7f), new Vector3(0.025f, 0.55f, 0.025f), dark);
            var shade = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            shade.name = "Lámpara colgante";
            shade.transform.SetParent(root.transform);
            shade.transform.position = new Vector3(x, 3.42f, 2.7f);
            shade.transform.localScale = new Vector3(0.36f, 0.22f, 0.36f);
            ApplyColor(shade, brass);
            var lightObject = new GameObject("Luz cálida");
            lightObject.transform.SetParent(root.transform);
            lightObject.transform.position = new Vector3(x, 3.25f, 2.7f);
            var point = lightObject.AddComponent<Light>();
            point.type = LightType.Point;
            point.color = new Color(1f, 0.66f, 0.34f);
            point.intensity = 2.2f;
            point.range = 5.5f;
        }

        // Mark only the new room shell as static; movable drinkware remains dynamic.
        foreach (var renderer in root.GetComponentsInChildren<Renderer>())
            GameObjectUtility.SetStaticEditorFlags(renderer.gameObject, StaticEditorFlags.ContributeGI);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Bartender VR: mundo pequeño acogedor creado alrededor de la barra.");
    }

    [MenuItem("Bartender/Preparar y servir bebidas")]
    public static void ConfigureDrinkGameplay()
    {
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        ImproveBartenderObjects();
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        GameObject station = null;
        foreach (var candidate in UnityEngine.Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None))
        {
            if (candidate.name == "Bartender Station" && candidate.activeInHierarchy &&
                candidate.transform.Find("Botella") != null && candidate.transform.Find("Vaso") != null)
            {
                station = candidate;
                break;
            }
        }
        if (station == null)
        {
            Debug.LogError("Bartender VR: no encontré una estación activa con botella y vaso. Ejecuta primero 'Crear estación de bartender'.");
            return;
        }

        var bottle = station.transform.Find("Botella").gameObject;
        var glass = station.transform.Find("Vaso").gameObject;
        var bar = station.transform.Find("Barra");
        float counterTop = bar != null ? bar.position.y + bar.lossyScale.y * 0.5f : 0.8f;

        EnsureRigidBody(bottle, 0.5f);
        EnsureRigidBody(glass, 0.25f);
        if (bottle.GetComponent<BartenderDrinkBottle>() == null) bottle.AddComponent<BartenderDrinkBottle>();
        var glassGameplay = glass.GetComponent<BartenderDrinkGlass>();
        if (glassGameplay == null) glassGameplay = glass.AddComponent<BartenderDrinkGlass>();

        var liquid = glass.transform.Find("Liquid Inside");
        if (liquid == null)
        {
            var liquidObject = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            liquidObject.name = "Liquid Inside";
            liquidObject.transform.SetParent(glass.transform, false);
            liquidObject.transform.localPosition = new Vector3(0f, -0.94f, 0f);
            liquidObject.transform.localScale = new Vector3(0.76f, 0.001f, 0.76f);
            var collider = liquidObject.GetComponent<Collider>();
            if (collider != null) UnityEngine.Object.DestroyImmediate(collider);
            liquid = liquidObject.transform;
            liquidObject.SetActive(false);
        }
        var glassObject = new SerializedObject(glassGameplay);
        glassObject.FindProperty("liquidVisual").objectReferenceValue = liquid;
        glassObject.ApplyModifiedPropertiesWithoutUndo();

        // One distinct, well-marked spot on the bartender-facing end of the counter.
        var serveRoot = GameObject.Find("Bartender Serve Point");
        if (serveRoot != null) UnityEngine.Object.DestroyImmediate(serveRoot);
        serveRoot = new GameObject("Bartender Serve Point");
        serveRoot.transform.position = new Vector3(0.92f, 0f, 1.15f);

        var marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
        marker.name = "Zona verde - coloca aquí la bebida";
        marker.transform.SetParent(serveRoot.transform, false);
        marker.transform.localPosition = new Vector3(0f, counterTop + 0.015f, 0f);
        marker.transform.localScale = new Vector3(0.48f, 0.025f, 0.48f);
        ApplyColor(marker, new Color(0.08f, 0.62f, 0.28f));

        var triggerObject = new GameObject("Detector de vaso servido");
        triggerObject.transform.SetParent(serveRoot.transform, false);
        triggerObject.transform.localPosition = new Vector3(0f, counterTop + 0.24f, 0f);
        var trigger = triggerObject.AddComponent<BoxCollider>();
        trigger.isTrigger = true;
        trigger.size = new Vector3(0.7f, 0.55f, 0.7f);
        triggerObject.AddComponent<BartenderServePad>();

        var signObject = new GameObject("Instrucción de servicio");
        signObject.transform.SetParent(serveRoot.transform, false);
        signObject.transform.localPosition = new Vector3(0f, counterTop + 0.72f, -0.28f);
        signObject.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        signObject.transform.localScale = Vector3.one * 0.12f;
        var sign = signObject.AddComponent<TextMeshPro>();
        sign.text = "SERVIR";
        sign.fontSize = 2.5f;
        sign.alignment = TextAlignmentOptions.Center;
        sign.color = Color.white;

        // Order board on the rear wall, facing the player at the counter.
        var oldBoard = GameObject.Find("Pizarra de pedidos");
        if (oldBoard != null) UnityEngine.Object.DestroyImmediate(oldBoard);
        var board = CreateWorldCube(null, "Pizarra de pedidos", new Vector3(-2.8f, 3.45f, 6.42f), new Vector3(1.5f, 0.82f, 0.12f), new Color(0.025f, 0.10f, 0.095f));
        board.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
        ApplyWoodMaterial(board, Vector2.one);
        var orderTextObject = new GameObject("Texto del pedido");
        orderTextObject.transform.position = new Vector3(-2.8f, 3.45f, 6.35f);
        orderTextObject.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
        orderTextObject.transform.localScale = Vector3.one * 0.12f;
        var orderText = orderTextObject.AddComponent<TextMeshPro>();
        orderText.fontSize = 3.5f;
        orderText.alignment = TextAlignmentOptions.Center;
        orderText.color = new Color(1f, 0.85f, 0.58f);
        orderText.text = "PEDIDO 1\nLimonada\nLlena al 35% y entrega";
        orderText.textWrappingMode = TextWrappingModes.Normal;

        var orderManagerObject = GameObject.Find("Bartender Order Manager");
        if (orderManagerObject == null) orderManagerObject = new GameObject("Bartender Order Manager");
        var orderManager = orderManagerObject.GetComponent<BartenderOrderManager>();
        if (orderManager == null) orderManager = orderManagerObject.AddComponent<BartenderOrderManager>();
        var orderData = new SerializedObject(orderManager);
        orderData.FindProperty("orderLabel").objectReferenceValue = orderText;
        orderData.FindProperty("feedbackLabel").objectReferenceValue = sign;
        orderData.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Bartender VR: listo. Inclina la botella sobre el vaso y colócalo en la zona verde para servir.");
    }

    static void EnsureRigidBody(GameObject go, float mass)
    {
        var body = go.GetComponent<Rigidbody>();
        if (body == null) body = go.AddComponent<Rigidbody>();
        body.mass = mass;
        body.collisionDetectionMode = CollisionDetectionMode.Continuous;
        body.interpolation = RigidbodyInterpolation.Interpolate;
    }

    static GameObject CreateWorldCube(Transform parent, string name, Vector3 position, Vector3 scale, Color color)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent);
        go.transform.SetPositionAndRotation(position, Quaternion.identity);
        go.transform.localScale = scale;
        ApplyColor(go, color);
        return go;
    }

    static void AddKenney(Transform parent, string name, string fileName, Vector3 position, Vector3 scale)
    {
        var path = "Assets/ThirdParty/KenneyFurnitureKit/Models/FBX format/" + fileName;
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (asset == null) return;
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        instance.name = name;
        instance.transform.SetParent(parent);
        instance.transform.SetPositionAndRotation(position, Quaternion.identity);
        instance.transform.localScale = scale;
    }

    static void DestroyChild(Transform parent, string name)
    {
        var child = parent.Find(name);
        if (child != null) UnityEngine.Object.DestroyImmediate(child.gameObject);
    }

    static GameObject CreatePart(Transform parent, string name, PrimitiveType type, Vector3 localPosition, Vector3 scale, Color color)
    {
        var part = GameObject.CreatePrimitive(type);
        part.name = name;
        part.transform.SetParent(parent);
        part.transform.localPosition = localPosition;
        part.transform.localScale = scale;
        ApplyColor(part, color);
        var collider = part.GetComponent<Collider>();
        if (collider != null) UnityEngine.Object.DestroyImmediate(collider);
        return part;
    }

    static void AddGrabPhysics(GameObject go, float mass)
    {
        var body = go.AddComponent<Rigidbody>();
        body.mass = mass;
        go.AddComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
    }

    static void AddBarVisualDetails(Transform bar)
    {
        ApplyWoodMaterial(bar.gameObject, new Vector2(2f, 1f));
        var rearWall = GameObject.Find("Pared trasera");
        if (rearWall != null) ApplyWoodMaterial(rearWall, new Vector2(4f, 1.5f));
        foreach (var shelf in UnityEngine.Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None))
            if (shelf.name.StartsWith("Estante ")) ApplyWoodMaterial(shelf, Vector2.one);
        ImproveShelfBottles();
        DestroyChild(bar, "Paneles de madera");
        DestroyChild(bar, "Cubierta superior de madera");
        DestroyChild(bar, "Moldura de latón");
        var panels = new GameObject("Paneles de madera").transform;
        panels.SetParent(bar, false);
        for (int i = 0; i < 3; i++)
        {
            var panel = CreatePart(panels, "Panel frontal " + (i + 1), PrimitiveType.Cube, new Vector3(-0.67f + i * 0.67f, 0.40f, -0.515f), new Vector3(0.59f, 0.54f, 0.035f), new Color(0.26f, 0.09f, 0.045f));
            ApplyWoodMaterial(panel, new Vector2(0.6f, 0.8f));
        }
        var top = CreatePart(bar, "Cubierta superior de madera", PrimitiveType.Cube, new Vector3(0f, 0.51f, 0f), new Vector3(1.05f, 0.09f, 1.03f), new Color(0.34f, 0.16f, 0.075f));
        ApplyWoodMaterial(top, new Vector2(1.2f, 0.8f));
        CreatePart(bar, "Moldura de latón", PrimitiveType.Cube, new Vector3(0f, 0.27f, -0.525f), new Vector3(1.01f, 0.035f, 0.025f), new Color(0.74f, 0.47f, 0.17f));
    }

    static void ApplyWoodMaterial(GameObject go, Vector2 tiling)
    {
        var renderer = go.GetComponent<Renderer>();
        if (renderer == null) return;
        const string folder = "Assets/Art/Materials";
        const string materialPath = folder + "/WalnutPlanks.mat";
        if (!AssetDatabase.IsValidFolder(folder))
        {
            Directory.CreateDirectory(folder);
            AssetDatabase.Refresh();
        }
        var wood = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (wood == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (shader == null) return;
            wood = new Material(shader);
            AssetDatabase.CreateAsset(wood, materialPath);
        }
        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Textures/WalnutPlanks.png");
        if (texture != null)
        {
            texture.wrapMode = TextureWrapMode.Repeat;
            if (wood.HasProperty("_BaseMap")) wood.SetTexture("_BaseMap", texture);
            if (wood.HasProperty("_BaseColor")) wood.SetColor("_BaseColor", Color.white);
            if (wood.HasProperty("_MainTex")) wood.SetTexture("_MainTex", texture);
            wood.mainTextureScale = tiling;
        }
        if (wood.HasProperty("_Smoothness")) wood.SetFloat("_Smoothness", 0.28f);
        EditorUtility.SetDirty(wood);
        renderer.sharedMaterial = wood;
        EditorUtility.SetDirty(renderer);
    }

    static void ImproveShelfBottles()
    {
        var bottles = UnityEngine.Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None);
        var palette = new[]
        {
            new Color(0.16f, 0.48f, 0.25f), new Color(0.55f, 0.16f, 0.12f),
            new Color(0.12f, 0.35f, 0.58f), new Color(0.64f, 0.38f, 0.10f)
        };
        int index = 0;
        foreach (var bottle in bottles)
        {
            if (bottle.name != "Botella decorativa") continue;
            bottle.transform.localScale = new Vector3(0.25f, 0.30f, 0.25f);
            ApplyColor(bottle, palette[index++ % palette.Length]);
            if (bottle.transform.Find("Hombro") != null) continue;
            CreatePart(bottle.transform, "Hombro", PrimitiveType.Sphere, new Vector3(0f, 0.68f, 0f), new Vector3(1.02f, 0.45f, 1.02f), palette[(index - 1) % palette.Length]);
            CreatePart(bottle.transform, "Etiqueta de color", PrimitiveType.Cylinder, new Vector3(0f, 0.02f, 0f), new Vector3(1.04f, 0.13f, 1.04f), new Color(0.91f, 0.73f, 0.34f));
        }
    }

    static GameObject MakeGrabbable(Transform parent, string name, Vector3 position, float mass)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent);
        go.transform.SetPositionAndRotation(position, Quaternion.identity);
        AddGrabPhysics(go, mass);
        return go;
    }

    static void SetTransparent(GameObject go, Color color)
    {
        var renderer = go.GetComponent<Renderer>();
        if (renderer == null) return;
        var material = new Material(renderer.sharedMaterial);
        renderer.material = material;
        if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);
        if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f);
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color")) material.SetColor("_Color", color);
        material.SetOverrideTag("RenderType", "Transparent");
        material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        material.SetInt("_ZWrite", 0);
        material.DisableKeyword("_SURFACE_TYPE_OPAQUE");
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
    }

    static void CreateStaticCube(Transform parent, string name, Vector3 position, Vector3 scale, Color color)
    {
        if (parent.Find(name) != null) return;
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent);
        go.transform.SetPositionAndRotation(position, Quaternion.identity);
        go.transform.localScale = scale;
        ApplyColor(go, color);
    }

    static void CreateGrabObject(Transform parent, string name, PrimitiveType type, Vector3 position, Vector3 scale, Color color, float mass)
    {
        if (parent.Find(name) != null) return;
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent);
        go.transform.SetPositionAndRotation(position, Quaternion.identity);
        go.transform.localScale = scale;
        ApplyColor(go, color);
        var body = go.AddComponent<Rigidbody>();
        body.mass = mass;
        go.AddComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
    }

    static void ApplyColor(GameObject go, Color color)
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var material = new Material(shader);
        material.color = color;
        var renderer = go.GetComponent<Renderer>();
        if (renderer != null) renderer.sharedMaterial = material;
    }

    static void AddPrefabIfMissing(Transform parent, string name, string path)
    {
        if (parent.Find(name) != null) return;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab != null) PrefabUtility.InstantiatePrefab(prefab, parent);
    }
}
