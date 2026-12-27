using System.IO;
using System.Media;

namespace CatCursor.Audio;

public enum CatVoiceKind
{
    Meow,
    MeowHigh,
    Purr,
    Trill,
    Slap,
    Startled,
    Bonk,
    Squeak
}

/// <summary>
/// Lightweight, offline, zero-dependency procedural cat voice & cartoon sound synthesizer.
/// Generates soft, warm PCM WAV buffers in memory and plays them asynchronously with mute/volume control.
/// </summary>
public static class CatVoiceEngine
{
    private const int SampleRate = 22050;
    private static readonly object Sync = new();
    private static readonly Dictionary<CatVoiceKind, float[]> BaseWaveforms = new();
    private static readonly Dictionary<CatVoiceKind, DateTime> LastPlayedUtc = new();
    private static DateTime _globalLastPlayedUtc = DateTime.MinValue;
    private static SoundPlayer? _activePlayer;

    public static bool IsMuted { get; set; }
    public static double Volume { get; set; } = 0.65;

    public static void Configure(bool isMuted, double volume)
    {
        IsMuted = isMuted;
        Volume = Math.Clamp(volume, 0.0, 1.0);
        if (IsMuted)
        {
            Stop();
        }
    }

    public static void Stop()
    {
        lock (Sync)
        {
            try
            {
                _activePlayer?.Stop();
                _activePlayer?.Dispose();
                _activePlayer = null;
            }
            catch { }
        }
    }

    public static void Play(CatVoiceKind kind, bool ignoreCooldown = false)
    {
        if (IsMuted || Volume <= 0.01) return;

        var now = DateTime.UtcNow;
        lock (Sync)
        {
            if (!ignoreCooldown)
            {
                double minGlobalGap = kind == CatVoiceKind.Slap ? 0.14 : 0.35;
                if ((now - _globalLastPlayedUtc).TotalSeconds < minGlobalGap) return;

                double minKindGap = kind switch
                {
                    CatVoiceKind.Slap => 0.16,
                    CatVoiceKind.Squeak => 1.6,
                    CatVoiceKind.Purr => 1.8,
                    CatVoiceKind.Startled => 1.1,
                    _ => 0.75
                };
                if (LastPlayedUtc.TryGetValue(kind, out var prev) && (now - prev).TotalSeconds < minKindGap)
                    return;
            }

            LastPlayedUtc[kind] = now;
            _globalLastPlayedUtc = now;
        }

        float vol = (float)Math.Clamp(Volume, 0.0, 1.0);
        _ = Task.Run(() => PlayBufferInternal(kind, vol));
    }

    private static void PlayBufferInternal(CatVoiceKind kind, float volume)
    {
        try
        {
            float[] samples = GetOrSynthesize(kind);
            byte[] wavBytes = EncodeWavPcm16(samples, volume);

            lock (Sync)
            {
                if (IsMuted) return;
                _activePlayer?.Stop();
                _activePlayer?.Dispose();

                var ms = new MemoryStream(wavBytes, writable: false);
                var player = new SoundPlayer(ms);
                _activePlayer = player;
                player.Play();
            }
        }
        catch
        {
            // Ignore audio device errors gracefully (e.g. headless or muted audio service).
        }
    }

    private static float[] GetOrSynthesize(CatVoiceKind kind)
    {
        lock (Sync)
        {
            if (BaseWaveforms.TryGetValue(kind, out var existing)) return existing;
            var generated = kind switch
            {
                CatVoiceKind.Meow => SynthesizeMeow(basePitch: 560.0, durationSec: 0.44),
                CatVoiceKind.MeowHigh => SynthesizeMeow(basePitch: 690.0, durationSec: 0.36),
                CatVoiceKind.Purr => SynthesizePurr(durationSec: 0.85),
                CatVoiceKind.Trill => SynthesizeTrill(durationSec: 0.25),
                CatVoiceKind.Slap => SynthesizeSlap(durationSec: 0.11),
                CatVoiceKind.Startled => SynthesizeStartled(durationSec: 0.22),
                CatVoiceKind.Bonk => SynthesizeBonk(durationSec: 0.28),
                CatVoiceKind.Squeak => SynthesizeSqueak(durationSec: 0.22),
                _ => SynthesizeMeow(560.0, 0.40)
            };
            BaseWaveforms[kind] = generated;
            return generated;
        }
    }

    // Sweet formant-shaped kitten meow ("m-e-a-o-w" pitch arc & harmonic warmth)
    private static float[] SynthesizeMeow(double basePitch, double durationSec)
    {
        int count = (int)(SampleRate * durationSec);
        var buf = new float[count];
        var rng = new Random(42);
        double phase = 0;

        for (int i = 0; i < count; i++)
        {
            double t = (double)i / count;
            // Natural rising-then-falling cat meow pitch contour
            double pitchMul = t < 0.32
                ? 0.86 + (t / 0.32) * 0.44               // Rise "m-ee..."
                : 1.30 - Math.Pow((t - 0.32) / 0.68, 1.25) * 0.56; // Soft fall "...aa-ow"

            double vibrato = Math.Sin(t * Math.PI * 10.0) * 0.015;
            double freq = basePitch * (pitchMul + vibrato);
            phase += 2.0 * Math.PI * freq / SampleRate;

            // Smooth vowel opening envelope (nasal -> open -> rounded)
            double openVowel = Math.Sin(Math.Clamp((t - 0.08) / 0.72, 0, 1) * Math.PI);
            double h1 = Math.Sin(phase) * 0.60;
            double h2 = Math.Sin(phase * 2.0) * (0.24 + 0.18 * openVowel);
            double h3 = Math.Sin(phase * 3.0) * (0.06 + 0.14 * openVowel);
            double h4 = Math.Sin(phase * 4.0) * (0.04 * openVowel);
            double breath = (rng.NextDouble() * 2.0 - 1.0) * 0.025 * openVowel;

            double env = SmoothEnvelope(t, attack: 0.10, release: 0.24);
            buf[i] = (float)Math.Clamp((h1 + h2 + h3 + h4 + breath) * env * 0.46, -0.95, 0.95);
        }

        ApplySoftLowPass(buf, 0.32f);
        return buf;
    }

    // Cozy warm rhythmic 26Hz cat purr rumble
    private static float[] SynthesizePurr(double durationSec)
    {
        int count = (int)(SampleRate * durationSec);
        var buf = new float[count];
        var rng = new Random(108);
        double lp = 0;

        for (int i = 0; i < count; i++)
        {
            double sec = (double)i / SampleRate;
            double t = (double)i / count;
            double pulse = 0.5 + 0.5 * Math.Sin(2.0 * Math.PI * 25.5 * sec);
            double rawNoise = rng.NextDouble() * 2.0 - 1.0;
            lp = lp * 0.88 + rawNoise * 0.12;

            double chestHum = Math.Sin(2.0 * Math.PI * 52.0 * sec) * 0.26 + Math.Sin(2.0 * Math.PI * 104.0 * sec) * 0.12;
            double env = SmoothEnvelope(t, attack: 0.16, release: 0.26);
            buf[i] = (float)Math.Clamp((lp * 0.68 + chestHum) * (0.35 + 0.65 * pulse) * env * 0.45, -0.9, 0.9);
        }

        return buf;
    }

    // Adorable upward cat greeting trill ("Mrrp?!")
    private static float[] SynthesizeTrill(double durationSec)
    {
        int count = (int)(SampleRate * durationSec);
        var buf = new float[count];
        double phase = 0;

        for (int i = 0; i < count; i++)
        {
            double sec = (double)i / SampleRate;
            double t = (double)i / count;
            double freq = 470.0 + Math.Pow(t, 0.85) * 390.0;
            double trillMod = 0.65 + 0.35 * Math.Sin(2.0 * Math.PI * 30.0 * sec);
            phase += 2.0 * Math.PI * freq / SampleRate;

            double sample = (Math.Sin(phase) * 0.68 + Math.Sin(phase * 2.0) * 0.26 + Math.Sin(phase * 3.0) * 0.08) * trillMod;
            double env = SmoothEnvelope(t, attack: 0.08, release: 0.22);
            buf[i] = (float)Math.Clamp(sample * env * 0.40, -0.9, 0.9);
        }

        ApplySoftLowPass(buf, 0.25f);
        return buf;
    }

    // Crisp playful paw-slap pop ("bap!")
    private static float[] SynthesizeSlap(double durationSec)
    {
        int count = (int)(SampleRate * durationSec);
        var buf = new float[count];
        var rng = new Random(77);
        double phase = 0;

        for (int i = 0; i < count; i++)
        {
            double t = (double)i / count;
            double freq = 420.0 * Math.Exp(-t * 4.5) + 110.0;
            phase += 2.0 * Math.PI * freq / SampleRate;
            double pop = Math.Sin(phase) * Math.Exp(-t * 9.0);
            double whoosh = (rng.NextDouble() * 2.0 - 1.0) * Math.Exp(-t * 14.0) * 0.28;
            double env = SmoothEnvelope(t, attack: 0.04, release: 0.30);
            buf[i] = (float)Math.Clamp((pop * 0.65 + whoosh) * env * 0.50, -0.9, 0.9);
        }

        return buf;
    }

    // Cute surprised upward "Mrew!" when startled or shy fleeing
    private static float[] SynthesizeStartled(double durationSec)
    {
        int count = (int)(SampleRate * durationSec);
        var buf = new float[count];
        double phase = 0;

        for (int i = 0; i < count; i++)
        {
            double t = (double)i / count;
            double freq = t < 0.45
                ? 540.0 + (t / 0.45) * 480.0
                : 1020.0 - ((t - 0.45) / 0.55) * 260.0;
            phase += 2.0 * Math.PI * freq / SampleRate;
            double s = Math.Sin(phase) * 0.68 + Math.Sin(phase * 2.0) * 0.22;
            double env = SmoothEnvelope(t, attack: 0.06, release: 0.28);
            buf[i] = (float)Math.Clamp(s * env * 0.36, -0.9, 0.9);
        }

        return buf;
    }

    // Classic Tom & Jerry cartoon hollow wooden "BONK!" + tiny dizzy chime
    private static float[] SynthesizeBonk(double durationSec)
    {
        int count = (int)(SampleRate * durationSec);
        var buf = new float[count];
        double p1 = 0, p2 = 0;

        for (int i = 0; i < count; i++)
        {
            double t = (double)i / count;
            double woodFreq = 290.0 * Math.Exp(-t * 3.8) + 125.0;
            p1 += 2.0 * Math.PI * woodFreq / SampleRate;
            double bonk = (Math.Sin(p1) + Math.Sin(p1 * 2.4) * 0.35) * Math.Exp(-t * 8.5);

            // Cute tiny sparkle ding right after bonk
            double chime = 0;
            if (t > 0.28)
            {
                double ct = (t - 0.28) / 0.72;
                p2 += 2.0 * Math.PI * 1320.0 / SampleRate;
                chime = Math.Sin(p2) * Math.Exp(-ct * 5.0) * 0.22;
            }

            buf[i] = (float)Math.Clamp((bonk * 0.62 + chime) * 0.55, -0.9, 0.9);
        }

        return buf;
    }

    // Cute Jerry double-chirp "squeak-squeak!"
    private static float[] SynthesizeSqueak(double durationSec)
    {
        int count = (int)(SampleRate * durationSec);
        var buf = new float[count];
        double phase = 0;

        for (int i = 0; i < count; i++)
        {
            double t = (double)i / count;
            // Two short cheeky chirps with a tiny gap in between
            double localT = t < 0.45 ? t / 0.45 : (t > 0.55 ? (t - 0.55) / 0.45 : -1);
            if (localT < 0) continue;

            double freq = 1650.0 + Math.Sin(localT * Math.PI) * 680.0;
            phase += 2.0 * Math.PI * freq / SampleRate;
            double env = SmoothEnvelope(localT, attack: 0.12, release: 0.28);
            buf[i] = (float)Math.Clamp(Math.Sin(phase) * env * 0.22, -0.8, 0.8);
        }

        return buf;
    }

    private static double SmoothEnvelope(double t, double attack, double release)
    {
        if (t < attack) return Math.Sin((t / attack) * Math.PI * 0.5);
        if (t > 1.0 - release) return Math.Sin(((1.0 - t) / release) * Math.PI * 0.5);
        return 1.0;
    }

    private static void ApplySoftLowPass(float[] buf, float alpha)
    {
        float prev = 0;
        for (int i = 0; i < buf.Length; i++)
        {
            prev = prev * (1f - alpha) + buf[i] * alpha;
            buf[i] = prev;
        }
    }

    private static byte[] EncodeWavPcm16(float[] samples, float volume)
    {
        int dataBytes = samples.Length * 2;
        using var ms = new MemoryStream(44 + dataBytes);
        using var bw = new BinaryWriter(ms);

        bw.Write("RIFF"u8.ToArray());
        bw.Write(36 + dataBytes);
        bw.Write("WAVE"u8.ToArray());
        bw.Write("fmt "u8.ToArray());
        bw.Write(16);
        bw.Write((short)1); // PCM
        bw.Write((short)1); // Mono
        bw.Write(SampleRate);
        bw.Write(SampleRate * 2);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write("data"u8.ToArray());
        bw.Write(dataBytes);

        for (int i = 0; i < samples.Length; i++)
        {
            short pcm = (short)Math.Clamp(samples[i] * volume * 32767f, short.MinValue, short.MaxValue);
            bw.Write(pcm);
        }

        return ms.ToArray();
    }
}
