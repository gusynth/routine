using System.IO;
using System.Media;

namespace RoutineDesktop.Services;

/// <summary>
/// Sintetizador nativo PCM 16-bit (WAV em memória) para os apitos do treino:
/// 3-2-1 (1100 Hz, 140 ms) e conclusão (1500 Hz, 650 ms), sem Web Audio ou dependências externas.
/// </summary>
public static class TonePlayer
{
    public static void PlayCountdownBeep(double volume = 0.7) => PlayTone(1100, 140, volume);
    public static void PlayCompleteBeep(double volume = 0.7) => PlayTone(1500, 620, volume);

    /// <summary>
    /// Fanfarra 16-bit ascendente (C5 -> E5 -> G5 -> C6) ao atingir marcos de constância (5d, 10d, 21d, 30d).
    /// </summary>
    public static void PlayMilestoneFanfare(double volume = 0.7)
    {
        var clampedVol = Math.Clamp(volume, 0.0, 1.0);
        if (clampedVol <= 0.01) return;

        Task.Run(() =>
        {
            try
            {
                const int sampleRate = 22050;
                var notes = new (int Freq, int Ms)[]
                {
                    (523, 95),  // C5
                    (659, 95),  // E5
                    (784, 110), // G5
                    (1046, 260) // C6
                };
                var totalSamples = notes.Sum(n => (int)(sampleRate * (n.Ms / 1000.0)));
                var dataBytes = totalSamples * 2;

                using var ms = new MemoryStream(44 + dataBytes);
                using var bw = new BinaryWriter(ms);

                bw.Write("RIFF"u8);
                bw.Write(36 + dataBytes);
                bw.Write("WAVE"u8);
                bw.Write("fmt "u8);
                bw.Write(16);
                bw.Write((short)1);
                bw.Write((short)1);
                bw.Write(sampleRate);
                bw.Write(sampleRate * 2);
                bw.Write((short)2);
                bw.Write((short)16);
                bw.Write("data"u8);
                bw.Write(dataBytes);

                foreach (var (freq, durMs) in notes)
                {
                    var samples = (int)(sampleRate * (durMs / 1000.0));
                    var fade = Math.Min(samples / 5, 220);
                    for (var i = 0; i < samples; i++)
                    {
                        var env = 1.0;
                        if (i < fade) env = i / (double)fade;
                        else if (i > samples - fade) env = (samples - i) / (double)fade;
                        var t = i / (double)sampleRate;
                        var wave = 0.72 * Math.Sin(2 * Math.PI * freq * t)
                                 + 0.28 * Math.Sin(2 * Math.PI * freq * 2 * t);
                        bw.Write((short)(wave * env * clampedVol * 21000));
                    }
                }

                ms.Position = 0;
                using var player = new SoundPlayer(ms);
                player.PlaySync();
            }
            catch { }
        });
    }

    public static void PlayTone(int frequencyHz, int durationMs, double volume)
    {
        var clampedVol = Math.Clamp(volume, 0.0, 1.0);
        if (clampedVol <= 0.01) return;

        Task.Run(() =>
        {
            try
            {
                const int sampleRate = 22050;
                var samples = (int)(sampleRate * (durationMs / 1000.0));
                var dataBytes = samples * 2;
                using var ms = new MemoryStream(44 + dataBytes);
                using var bw = new BinaryWriter(ms);

                bw.Write("RIFF"u8);
                bw.Write(36 + dataBytes);
                bw.Write("WAVE"u8);
                bw.Write("fmt "u8);
                bw.Write(16);
                bw.Write((short)1); // PCM
                bw.Write((short)1); // Mono
                bw.Write(sampleRate);
                bw.Write(sampleRate * 2);
                bw.Write((short)2);
                bw.Write((short)16);
                bw.Write("data"u8);
                bw.Write(dataBytes);

                var fadeSamples = Math.Min(samples / 6, 300);
                for (var i = 0; i < samples; i++)
                {
                    var env = 1.0;
                    if (i < fadeSamples) env = i / (double)fadeSamples;
                    else if (i > samples - fadeSamples) env = (samples - i) / (double)fadeSamples;

                    var t = i / (double)sampleRate;
                    // Onda levemente quadrada/senoidal (toque 16-bit limpo e audível)
                    var wave = 0.75 * Math.Sin(2 * Math.PI * frequencyHz * t)
                             + 0.25 * Math.Sin(2 * Math.PI * frequencyHz * 2 * t);
                    var sample = (short)(wave * env * clampedVol * 22000);
                    bw.Write(sample);
                }

                ms.Position = 0;
                using var player = new SoundPlayer(ms);
                player.PlaySync();
            }
            catch { }
        });
    }
}
