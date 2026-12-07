using System.Collections.Generic;
using UnityEngine;

public enum BartenderSfx { Serve, Pour, Hit, Hurt, Alert, Lost, Win, Lose, Break, Combo, Vomit }

/// <summary>
/// One-stop audio. Looks for real clips in Resources/Audio/&lt;SfxName&gt; (e.g. Assets/Resources/Audio/Serve.wav)
/// and /Music; if a file is missing it synthesises a simple placeholder tone so the game is never silent.
/// </summary>
public static class BartenderAudio
{
    const int SampleRate = 22050;
    static readonly Dictionary<BartenderSfx, AudioClip> clips = new Dictionary<BartenderSfx, AudioClip>();
    static AudioSource musicSource;

    public static void Play(BartenderSfx sfx, Vector3 position, float volume = 1f)
    {
        var clip = GetClip(sfx);
        if (clip != null) AudioSource.PlayClipAtPoint(clip, position, volume);
    }

    /// <summary>Plays the bar background music (looping). Safe to call more than once.</summary>
    public static void StartMusic()
    {
        if (musicSource != null) return;
        var go = new GameObject("Bartender Music");
        Object.DontDestroyOnLoad(go);
        musicSource = go.AddComponent<AudioSource>();
        musicSource.loop = true;
        musicSource.volume = 0.5f;
        musicSource.spatialBlend = 0f;
        musicSource.clip = Resources.Load<AudioClip>("Audio/Music") ?? SynthBarSwing();
        musicSource.Play();
    }

    static AudioClip GetClip(BartenderSfx sfx)
    {
        if (clips.TryGetValue(sfx, out var cached) && cached != null) return cached;
        var clip = Resources.Load<AudioClip>("Audio/" + sfx) ?? Synth(sfx);
        clips[sfx] = clip;
        return clip;
    }

    // ---- Placeholder synthesis ------------------------------------------------------------

    static AudioClip Synth(BartenderSfx sfx)
    {
        switch (sfx)
        {
            case BartenderSfx.Serve:  return Tones("Serve", 0.25f, 660f, 880f);
            case BartenderSfx.Combo:  return Tones("Combo", 0.3f, 784f, 1175f);
            case BartenderSfx.Win:    return Tones("Win", 0.6f, 523f, 659f, 784f, 1046f);
            case BartenderSfx.Lose:   return Tones("Lose", 0.6f, 392f, 330f, 262f, 196f);
            case BartenderSfx.Lost:   return Tones("Lost", 0.3f, 300f, 200f);
            case BartenderSfx.Alert:  return Tones("Alert", 0.3f, 880f, 740f);
            case BartenderSfx.Hit:    return Noise("Hit", 0.15f);
            case BartenderSfx.Hurt:   return Tones("Hurt", 0.25f, 180f, 120f);
            case BartenderSfx.Break:  return Noise("Break", 0.4f);
            case BartenderSfx.Pour:   return Noise("Pour", 0.2f, 0.25f);
            case BartenderSfx.Vomit:  return Noise("Vomit", 0.55f, 0.35f);
            default:                  return Tones("Blip", 0.1f, 600f);
        }
    }

    // Sequence of sine notes with a quick decay envelope.
    static AudioClip Tones(string name, float seconds, params float[] freqs)
    {
        int total = (int)(SampleRate * seconds);
        var data = new float[total];
        int per = total / freqs.Length;
        for (int i = 0; i < total; i++)
        {
            float f = freqs[Mathf.Min(i / per, freqs.Length - 1)];
            float local = (i % per) / (float)per;
            float env = Mathf.Clamp01(1f - local) * Mathf.Clamp01(i / 200f);
            data[i] = Mathf.Sin(2f * Mathf.PI * f * i / SampleRate) * 0.4f * env;
        }
        return Make(name, data);
    }

    static AudioClip Noise(string name, float seconds, float gain = 0.5f)
    {
        int total = (int)(SampleRate * seconds);
        var data = new float[total];
        var rng = new System.Random(name.GetHashCode());
        for (int i = 0; i < total; i++)
            data[i] = ((float)rng.NextDouble() * 2f - 1f) * gain * (1f - i / (float)total);
        return Make(name, data);
    }

    // Original smoky-bar swing loop (8 bars, ~14 s): walking bass, off-beat chord stabs and a bluesy lead.
    // Replace it with your own track by adding Assets/Resources/Audio/Music.(mp3|ogg|wav).
    static AudioClip SynthBarSwing()
    {
        const float bpm = 132f;
        float beat = 60f / bpm;
        int bars = 8;
        int total = (int)(SampleRate * beat * 4f * bars);
        var data = new float[total];

        // Dm7 | Dm7 | Gm7 | Gm7 | Dm7 | Bb7 | A7 | Dm7   (MIDI notes)
        int[][] bass =
        {
            new[] { 38, 41, 45, 44 }, new[] { 38, 41, 45, 48 },
            new[] { 43, 46, 50, 49 }, new[] { 43, 46, 50, 52 },
            new[] { 38, 41, 45, 44 }, new[] { 34, 38, 41, 40 },
            new[] { 33, 37, 40, 39 }, new[] { 38, 45, 41, 38 },
        };
        int[][] chords =
        {
            new[] { 53, 57, 60, 64 }, new[] { 53, 57, 60, 64 },
            new[] { 58, 62, 65, 69 }, new[] { 58, 62, 65, 69 },
            new[] { 53, 57, 60, 64 }, new[] { 52, 56, 60, 62 },
            new[] { 55, 58, 61, 64 }, new[] { 53, 57, 60, 64 },
        };
        // Lead riff per bar: (start beat, length in beats, midi); 0 = rest handled by omission.
        float[][] lead =
        {
            new[] { 0f, 0.5f, 74, 0.5f, 0.5f, 77, 1f, 1f, 76, 2.5f, 0.5f, 74, 3f, 1f, 72 },
            new[] { 0f, 0.5f, 74, 0.5f, 0.5f, 72, 1f, 0.5f, 69, 1.5f, 0.5f, 72, 2f, 2f, 74 },
            new[] { 0f, 0.5f, 77, 0.5f, 0.5f, 79, 1f, 1f, 77, 2.5f, 0.5f, 74, 3f, 1f, 70 },
            new[] { 0f, 1.5f, 74, 1.5f, 0.5f, 72, 2f, 0.5f, 70, 2.5f, 0.5f, 69, 3f, 1f, 70 },
            new[] { 0f, 0.5f, 74, 0.5f, 0.5f, 77, 1f, 1f, 81, 2.5f, 0.5f, 79, 3f, 1f, 77 },
            new[] { 0f, 1f, 77, 1f, 0.5f, 74, 1.5f, 0.5f, 70, 2f, 1f, 72, 3f, 1f, 74 },
            new[] { 0f, 0.5f, 73, 0.5f, 0.5f, 76, 1f, 1f, 79, 2f, 1f, 76, 3f, 1f, 73 },
            new[] { 0f, 1f, 74, 1f, 1f, 69, 2f, 1.5f, 65, 3.5f, 0.4f, 62 },
        };

        for (int bar = 0; bar < bars; bar++)
        {
            float barStart = bar * 4f * beat;
            // Walking bass: one note per beat.
            for (int b = 0; b < 4; b++)
                AddNote(data, barStart + b * beat, beat * 0.9f, MidiToHz(bass[bar][b]), 0.34f, 0);
            // Swung chord stabs on beats 2 and 4 (the "and" is pushed late for swing).
            foreach (float stab in new[] { 1f, 3f })
                foreach (int note in chords[bar])
                    AddNote(data, barStart + (stab + 0.04f) * beat, beat * 0.32f, MidiToHz(note), 0.075f, 1);
            // Lead.
            var riff = lead[bar];
            for (int n = 0; n + 2 < riff.Length; n += 3)
            {
                float start = riff[n];
                // Swing: push off-beat eighths late.
                if (Mathf.Abs(start - Mathf.Floor(start) - 0.5f) < 0.01f) start += 0.14f;
                AddNote(data, barStart + start * beat, riff[n + 1] * beat * 0.92f, MidiToHz((int)riff[n + 2]), 0.13f, 2);
            }
        }

        float peak = 0.0001f;
        for (int i = 0; i < total; i++) peak = Mathf.Max(peak, Mathf.Abs(data[i]));
        float gain = 0.8f / peak;
        for (int i = 0; i < total; i++) data[i] *= gain;
        return Make("BarSwing", data);
    }

    static float MidiToHz(int midi) => 440f * Mathf.Pow(2f, (midi - 69) / 12f);

    // voice 0 = round bass, 1 = bright chord stab, 2 = vibrato lead
    static void AddNote(float[] data, float startSec, float lengthSec, float freq, float volume, int voice)
    {
        int start = (int)(startSec * SampleRate);
        int length = (int)(lengthSec * SampleRate);
        for (int i = 0; i < length; i++)
        {
            int index = start + i;
            if (index >= data.Length) return;
            float t = i / (float)SampleRate;
            float attack = Mathf.Clamp01(t / 0.01f);
            float release = Mathf.Clamp01((length - i) / (SampleRate * 0.03f));
            float env = attack * release * (voice == 1 ? Mathf.Exp(-t * 7f) : voice == 0 ? Mathf.Exp(-t * 2.2f) : 1f);
            float phase = 2f * Mathf.PI * freq * t;
            float s;
            switch (voice)
            {
                case 0: s = Mathf.Sin(phase) + 0.35f * Mathf.Sin(phase * 2f); break;
                case 1: s = Mathf.Sin(phase) + 0.5f * Mathf.Sin(phase * 2f) + 0.25f * Mathf.Sin(phase * 3f); break;
                default:
                    float vibrato = Mathf.Sin(2f * Mathf.PI * 5.2f * t) * 0.012f * Mathf.Clamp01(t / 0.15f);
                    float p = 2f * Mathf.PI * freq * t * (1f + vibrato);
                    s = Mathf.Sin(p) + 0.45f * Mathf.Sin(p * 2f) + 0.2f * Mathf.Sin(p * 3f);
                    break;
            }
            data[index] += s * volume * env;
        }
    }

    static AudioClip Make(string name, float[] data)
    {
        var clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
