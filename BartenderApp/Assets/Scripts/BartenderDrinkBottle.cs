using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>Pours while the player tilts the bottle above a nearby glass.</summary>
[DisallowMultipleComponent]
public sealed class BartenderDrinkBottle : MonoBehaviour
{
    [SerializeField] Color liquidColor = new Color(0.92f, 0.20f, 0.035f);
    [SerializeField, Range(0.1f, 2f)] float supply = 1f;
    [SerializeField, Range(0.1f, 1f)] float pourPerSecond = 0.32f;
    [SerializeField, Range(20f, 85f)] float tiltToPour = 55f;
    [SerializeField] float glassReach = 0.8f;
    [SerializeField] float mouthOffset = 0.78f;

    LineRenderer stream;
    AudioSource pourSound;
    float remaining;

    void Awake()
    {
        remaining = supply;
        stream = GetComponent<LineRenderer>();
        if (stream == null) stream = gameObject.AddComponent<LineRenderer>();
        stream.useWorldSpace = true;
        stream.positionCount = 2;
        stream.startWidth = 0.018f;
        stream.endWidth = 0.008f;
        stream.enabled = false;
        var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
        if (stream.sharedMaterial == null && shader != null) stream.sharedMaterial = new Material(shader);
        stream.startColor = liquidColor;
        stream.endColor = liquidColor;

        // Looping pouring sound, only audible while liquid is actually flowing.
        pourSound = gameObject.AddComponent<AudioSource>();
        pourSound.clip = Resources.Load<AudioClip>("Audio/Pour");
        pourSound.loop = true;
        pourSound.playOnAwake = false;
        pourSound.spatialBlend = 1f;
        pourSound.volume = 0.6f;
        pourSound.maxDistance = 6f;
    }

    public void Refill() => remaining = supply;

    void SetPourSound(bool pouring)
    {
        if (pourSound == null || pourSound.clip == null) return;
        if (pouring && !pourSound.isPlaying) pourSound.Play();
        else if (!pouring && pourSound.isPlaying) pourSound.Stop();
    }

    void Update()
    {
        if (remaining <= 0f || Vector3.Angle(transform.up, Vector3.up) < tiltToPour)
        {
            stream.enabled = false;
            SetPourSound(false);
            return;
        }

        Vector3 mouth = transform.position + transform.up * (mouthOffset * transform.lossyScale.y);
        var glass = BartenderDrinkGlass.FindNearest(mouth, glassReach);
        if (glass == null || glass.Fill01 >= 0.999f)
        {
            stream.enabled = false;
            SetPourSound(false);
            return;
        }

        float poured = Mathf.Min(pourPerSecond * Time.deltaTime, remaining);
        float accepted = glass.AddLiquid(poured, liquidColor);
        remaining -= accepted;
        stream.enabled = accepted > 0f;
        if (stream.enabled)
        {
            stream.SetPosition(0, mouth);
            stream.SetPosition(1, glass.transform.position);
        }
        SetPourSound(stream.enabled);
    }
}
