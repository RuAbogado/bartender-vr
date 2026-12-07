using UnityEngine;

/// <summary>Cheap party lighting over the dance floor: two coloured lights that slowly cycle hue, plus a spinning mirror ball.</summary>
[DisallowMultipleComponent]
public sealed class BartenderDiscoLights : MonoBehaviour
{
    [SerializeField] Light[] lights;
    [SerializeField] Transform ball;
    [SerializeField] float hueSpeed = 0.12f;
    [SerializeField] float spinDegreesPerSecond = 40f;

    public void Configure(Light[] partyLights, Transform mirrorBall)
    {
        lights = partyLights;
        ball = mirrorBall;
    }

    void Update()
    {
        float t = Time.time * hueSpeed;
        if (lights != null)
            for (int i = 0; i < lights.Length; i++)
                if (lights[i] != null) lights[i].color = Color.HSVToRGB(Mathf.Repeat(t + i * 0.45f, 1f), 0.4f, 1f);
        if (ball != null) ball.Rotate(Vector3.up, spinDegreesPerSecond * Time.deltaTime, Space.World);
    }
}
