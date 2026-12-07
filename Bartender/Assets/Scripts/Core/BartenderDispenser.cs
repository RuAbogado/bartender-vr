using UnityEngine;

/// <summary>
/// A drink tap: hold its button (trigger / mouse / crosshair click) and the liquid runs into the glass under the spout.
/// No bottles to tilt, drop or break: this is the whole "pour" mechanic.
/// </summary>
[DisallowMultipleComponent]
public sealed class BartenderDispenser : MonoBehaviour
{
    [SerializeField] Color liquidColor = Color.white;
    [SerializeField] Transform spout;
    [SerializeField] BartenderPressable button;
    [SerializeField] Transform buttonVisual;
    [SerializeField, Range(0.1f, 1f)] float pourPerSecond = 0.35f;   // fraction of a glass per second

    LineRenderer stream;
    AudioSource sound;
    Vector3 buttonRest;
    bool simulatedHold;
    BartenderTapLever lever;

    public Color LiquidColor => liquidColor;
    public Transform Spout => spout;

    public void Configure(Color color, Transform spoutTip, BartenderPressable pressable, Transform visual)
    {
        liquidColor = color;
        spout = spoutTip;
        button = pressable;
        buttonVisual = visual;
    }

    /// <summary>Test hook: behave as if the button were being held.</summary>
    public void SimulateHold(bool held) => simulatedHold = held;

    void Awake()
    {
        var leverRoot = new GameObject("Palanca VR");
        leverRoot.transform.SetParent(transform, false);
        leverRoot.transform.localPosition = new Vector3(0f, 0.42f, -0.08f);
        lever = leverRoot.AddComponent<BartenderTapLever>();
        lever.Initialize(liquidColor);
        stream = gameObject.AddComponent<LineRenderer>();
        stream.useWorldSpace = true;
        stream.positionCount = 2;
        stream.startWidth = 0.014f;
        stream.endWidth = 0.010f;
        stream.enabled = false;
        var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
        if (shader != null) stream.sharedMaterial = new Material(shader);
        var c = liquidColor; c.a = 1f;
        stream.startColor = stream.endColor = c;

        sound = gameObject.AddComponent<AudioSource>();
        sound.clip = Resources.Load<AudioClip>("Audio/Pour");
        sound.loop = true;
        sound.playOnAwake = false;
        sound.spatialBlend = 1f;
        sound.volume = 0.55f;
        sound.maxDistance = 6f;

        if (buttonVisual != null) buttonRest = buttonVisual.localPosition;
    }

    void Update()
    {
        bool hold = simulatedHold || (button != null && button.IsHeld) || (lever != null && lever.IsPulled);
        if (buttonVisual != null)
            buttonVisual.localPosition = buttonRest + (hold ? Vector3.forward * 0.012f : Vector3.zero);

        var game = BartenderGameManager.Instance;
        bool playing = game == null || game.State == BartenderGameState.Playing;
        var glass = hold && playing && spout != null ? BartenderDrinkGlass.FindUnder(spout.position) : null;
        bool pouring = glass != null && glass.Fill01 < 0.999f;

        if (pouring)
        {
            glass.AddLiquid(pourPerSecond * glass.Capacity * Time.deltaTime, liquidColor);
            stream.SetPosition(0, spout.position);
            stream.SetPosition(1, glass.LiquidSurface);
        }
        stream.enabled = pouring;
        SetSound(pouring);
    }

    void SetSound(bool on)
    {
        if (sound == null || sound.clip == null) return;
        if (on && !sound.isPlaying) sound.Play();
        else if (!on && sound.isPlaying) sound.Stop();
    }
}
