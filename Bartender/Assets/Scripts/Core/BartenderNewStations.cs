using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.XR.CoreUtils;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>Adds the new stations to the existing scene without rebuilding the bar.</summary>
public static class BartenderNewStations
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Register()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Initial() => Install(SceneManager.GetActiveScene());

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Install(scene);

    static void Install(Scene scene)
    {
        if (scene.name != "BartenderKoreanBar") return;
        var rig = Object.FindFirstObjectByType<XROrigin>();
        if (rig != null && rig.GetComponent<BartenderVrTurn>() == null) rig.gameObject.AddComponent<BartenderVrTurn>();
        // Bring the taps into the player's immediate work area; previously they were over two metres left.
        var taps = GameObject.Find("Unidad de dispensadores");
        if (taps != null && taps.GetComponent<BartenderStationPlacement>() == null)
        {
            taps.transform.position += Vector3.right * 1.15f;
            taps.AddComponent<BartenderStationPlacement>();
        }
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (t.name == "kitchenFridgeSmall" && t.GetComponent<BartenderFridge>() == null)
            { t.gameObject.AddComponent<BartenderFridge>(); break; }

        if (GameObject.Find("Cucharilla para sangría") != null) return;
        var spoon = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        spoon.name = "Cucharilla para sangría";
        spoon.transform.position = new Vector3(-2.8f, 1.10f, -3.15f);
        spoon.transform.localScale = new Vector3(0.012f, 0.13f, 0.012f);
        spoon.GetComponent<Renderer>().material.color = new Color(0.68f, 0.69f, 0.72f);
        var body = spoon.AddComponent<Rigidbody>();
        body.mass = 0.05f;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        var grab = spoon.AddComponent<XRGrabInteractable>();
        grab.useDynamicAttach = true;
        var tip = new GameObject("Punta para mezclar");
        tip.transform.SetParent(spoon.transform, false);
        tip.transform.localPosition = new Vector3(0f, -0.9f, 0f);
        var sphere = tip.AddComponent<SphereCollider>();
        sphere.radius = 0.5f;
        sphere.isTrigger = true;
        tip.AddComponent<BartenderStirSpoon>();
    }
}

/// <summary>Prevents the station position from being shifted twice on a scene reload.</summary>
public sealed class BartenderStationPlacement : MonoBehaviour { }
