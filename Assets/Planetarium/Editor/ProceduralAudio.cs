using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Planetarium.EditorTools
{
    /// <summary>
    /// Процедурный синтез звуков в WAV (16 бит PCM). Все звуки — собственная генерация, без внешних лицензий.
    ///  • sfx_hover   — тихий короткий «тик»;
    ///  • sfx_select  — мягкий нарастающий «whoosh» + тон;
    ///  • sfx_return  — обратный «whoosh» + тон ниже;
    ///  • sfx_panel   — лёгкий двухнотный перезвон появления панели;
    ///  • music_ambient_procedural — запасной зацикленный space-ambient (64 с), если нет скачанной музыки.
    /// Стык лупа бесшовный по построению: все периодические составляющие укладываются в длину лупа целым
    /// числом периодов, события «звёздочек» заворачиваются по модулю длины, шум фильтруется циклически.
    /// </summary>
    public static class ProceduralAudio
    {
        const int Rate = 44100;

        public static void GenerateAll(bool overwrite, System.Text.StringBuilder report)
        {
            PlanetariumPaths.EnsureAllFolders();
            Write("sfx_hover", overwrite, Hover);
            Write("sfx_select", overwrite, () => Whoosh(true));
            Write("sfx_return", overwrite, () => Whoosh(false));
            Write("sfx_panel", overwrite, Panel);
            Write("music_ambient_procedural", overwrite, AmbientLoop, 2);
            report?.AppendLine("Звуки: процедурный синтез (sfx_hover, sfx_select, sfx_return, sfx_panel)");
        }

        static void Write(string name, bool overwrite, Func<float[]> synth, int channels = 1)
        {
            string path = $"{PlanetariumPaths.Audio}/{name}.wav";
            string full = PlanetariumPaths.ProjectRelativeToFull(path);
            if (!overwrite && File.Exists(full)) return;
            WriteWav(full, synth(), channels);
            AssetDatabase.ImportAsset(path);
        }

        // ---------------- Синтез ----------------

        static float[] Hover()
        {
            int n = (int)(Rate * 0.07f);
            var s = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = (1f - Mathf.Exp(-t * 900f)) * Mathf.Exp(-t * 70f);
                s[i] = env * (0.6f * Mathf.Sin(2 * Mathf.PI * 1760f * t) + 0.25f * Mathf.Sin(2 * Mathf.PI * 2640f * t) + 0.1f * Mathf.Sin(2 * Mathf.PI * 3520f * t));
            }
            return Normalize(s, 0.5f);
        }

        /// <summary>«Whoosh»: шум через полосовой фильтр (state-variable) с плавающей частотой + мягкий тон.</summary>
        static float[] Whoosh(bool rising)
        {
            float dur = 1.1f;
            int n = (int)(Rate * dur);
            var s = new float[n];
            var rng = new System.Random(rising ? 11 : 22);
            float low = 0f, band = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float u = t / dur;
                float sweep = rising ? u : 1f - u;
                float fc = Mathf.Lerp(250f, 2600f, sweep * sweep * (3 - 2 * sweep));
                float f = 2f * Mathf.Sin(Mathf.PI * fc / Rate);
                float q = 0.55f;
                float noise = (float)(rng.NextDouble() * 2 - 1);
                // SVF: high = in − low − q·band; band += f·high; low += f·band
                float high = noise - low - q * band;
                band += f * high;
                low += f * band;
                float envNoise = Mathf.Sin(Mathf.PI * Mathf.Clamp01(rising ? Mathf.Pow(u, 0.8f) : Mathf.Pow(u, 1.25f)));
                envNoise *= envNoise;

                // Тон: мягкий аккорд (квинта), вступает к середине
                float toneStart = rising ? 0.35f : 0.05f;
                float tt = Mathf.Max(0f, t - toneStart * dur);
                float toneEnv = (1f - Mathf.Exp(-tt * 18f)) * Mathf.Exp(-tt * 3.2f) * (t > toneStart * dur ? 1f : 0f);
                float f1 = rising ? 523.25f : 392.0f, f2 = rising ? 783.99f : 523.25f;
                float tone = 0.5f * Mathf.Sin(2 * Mathf.PI * f1 * tt) + 0.35f * Mathf.Sin(2 * Mathf.PI * f2 * tt) + 0.1f * Mathf.Sin(2 * Mathf.PI * f1 * 2f * tt);

                s[i] = band * envNoise * 0.9f + tone * toneEnv * 0.45f;
            }
            FadeEdges(s, 0.005f, 0.08f);
            return Normalize(s, 0.7f);
        }

        static float[] Panel()
        {
            float dur = 0.6f;
            int n = (int)(Rate * dur);
            var s = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float a = Bell(t, 0f, 880f);
                float b = Bell(t, 0.09f, 1318.5f);
                s[i] = a * 0.55f + b * 0.45f;
            }
            FadeEdges(s, 0.002f, 0.05f);
            return Normalize(s, 0.5f);
        }

        static float Bell(float t, float start, float f)
        {
            if (t < start) return 0f;
            t -= start;
            float env = (1f - Mathf.Exp(-t * 400f)) * Mathf.Exp(-t * 7f);
            return env * (Mathf.Sin(2 * Mathf.PI * f * t) + 0.3f * Mathf.Sin(2 * Mathf.PI * f * 2.76f * t) * Mathf.Exp(-t * 12f));
        }

        /// <summary>Спокойный space-ambient: медленные аккорды-пэды, «звёздочки»-колокольчики и тихий «ветер».</summary>
        static float[] AmbientLoop()
        {
            const float L = 64f;                 // длина лупа, с
            int n = (int)(Rate * L);
            var left = new float[n];
            var right = new float[n];
            float df = 1f / L;                   // частоты кратны 1/L — целое число периодов в лупе
            float Q(float f) => Mathf.Round(f / df) * df;

            // Аккорды (Гц): Am(add9) → Fmaj7 → C(add9) → G6 — по 16 с, с перекрытием
            float[][] chords =
            {
                new[] { 110.00f, 164.81f, 246.94f, 261.63f, 329.63f },
                new[] { 87.31f, 130.81f, 196.00f, 220.00f, 329.63f },
                new[] { 130.81f, 196.00f, 293.66f, 329.63f, 392.00f },
                new[] { 98.00f, 146.83f, 220.00f, 246.94f, 329.63f }
            };
            float chordLen = L / chords.Length;
            for (int c = 0; c < chords.Length; c++)
            {
                float center = c * chordLen + chordLen * 0.5f;
                foreach (float baseF in chords[c])
                {
                    for (int v = -1; v <= 1; v += 2) // две слегка расстроенные копии — хорус, стерео
                    {
                        float f = Q(baseF + v * 0.19f);
                        float f2 = Q(baseF * 2f + v * 0.31f);
                        float pan = 0.5f + v * 0.3f;
                        float amp = 0.08f * (baseF < 120f ? 1.2f : 1f);
                        for (int i = 0; i < n; i++)
                        {
                            float t = i / (float)Rate;
                            // Циклическое расстояние до центра аккорда → окно приподнятого косинуса шириной 1.6·chordLen
                            float d = Mathf.Abs(t - center);
                            d = Mathf.Min(d, L - d);
                            float w = d < chordLen * 0.8f ? 0.5f + 0.5f * Mathf.Cos(Mathf.PI * d / (chordLen * 0.8f)) : 0f;
                            if (w <= 0f) continue;
                            float x = Mathf.Sin(2 * Mathf.PI * f * t) + 0.25f * Mathf.Sin(2 * Mathf.PI * f2 * t);
                            float s = x * w * amp;
                            left[i] += s * (1f - pan);
                            right[i] += s * pan;
                        }
                    }
                }
            }

            // Медленное «дыхание» громкости, период L/4
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float lfo = 0.85f + 0.15f * Mathf.Sin(2 * Mathf.PI * t * 4f / L);
                left[i] *= lfo;
                right[i] *= lfo;
            }

            // «Звёздочки»: колокольчики пентатоники ля-минор в верхнем регистре, по кругу
            var rng = new System.Random(7);
            float[] penta = { 880f, 987.77f, 1046.5f, 1318.5f, 1567.98f, 1760f };
            for (int k = 0; k < 26; k++)
            {
                float start = (float)rng.NextDouble() * L;
                float f = penta[rng.Next(penta.Length)];
                float pan = (float)rng.NextDouble();
                float amp = 0.025f + 0.03f * (float)rng.NextDouble();
                int len = (int)(Rate * 4f);
                int s0 = (int)(start * Rate);
                for (int j = 0; j < len; j++)
                {
                    float t = j / (float)Rate;
                    float env = (1f - Mathf.Exp(-t * 60f)) * Mathf.Exp(-t * 1.3f);
                    float x = env * amp * (Mathf.Sin(2 * Mathf.PI * f * t) + 0.2f * Mathf.Sin(2 * Mathf.PI * f * 2.01f * t));
                    int idx = (s0 + j) % n; // заворот по модулю — бесшовный стык
                    left[idx] += x * (1f - pan);
                    right[idx] += x * pan;
                }
            }

            // «Ветер»: циклически отфильтрованный шум (два прохода — состояние фильтра на стыке совпадает)
            var noise = new float[n];
            for (int i = 0; i < n; i++) noise[i] = (float)(rng.NextDouble() * 2 - 1);
            float lp = 0f, lp2 = 0f;
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < n; i++)
                {
                    lp += 0.004f * (noise[i] - lp);
                    lp2 += 0.004f * (lp - lp2);
                    if (pass == 1) noise[i] = lp2;
                }
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float sw = 0.5f + 0.5f * Mathf.Sin(2 * Mathf.PI * t * 2f / L);
                left[i] += noise[i] * 0.9f * sw;
                right[i] += noise[i] * 0.9f * (1f - sw * 0.6f);
            }

            var stereo = new float[n * 2];
            for (int i = 0; i < n; i++)
            {
                stereo[i * 2] = left[i];
                stereo[i * 2 + 1] = right[i];
            }
            return Normalize(stereo, 0.6f);
        }

        static void FadeEdges(float[] s, float inSec, float outSec)
        {
            int a = Mathf.Min(s.Length, (int)(inSec * Rate)), b = Mathf.Min(s.Length, (int)(outSec * Rate));
            for (int i = 0; i < a; i++) s[i] *= i / (float)a;
            for (int i = 0; i < b; i++) s[s.Length - 1 - i] *= i / (float)b;
        }

        static float[] Normalize(float[] s, float peak)
        {
            float m = 1e-6f;
            foreach (var x in s) m = Mathf.Max(m, Mathf.Abs(x));
            float k = peak / m;
            for (int i = 0; i < s.Length; i++) s[i] *= k;
            return s;
        }

        /// <summary>Бесшовный луп для произвольной (скачанной) записи: хвост равномощным кроссфейдом
        /// накладывается на начало, длина уменьшается на длину кроссфейда.</summary>
        public static float[] MakeSeamless(float[] interleaved, int channels, int sampleRate, float crossfadeSec)
        {
            int frames = interleaved.Length / channels;
            int x = Mathf.Clamp((int)(crossfadeSec * sampleRate), 1, frames / 3);
            int outFrames = frames - x;
            var result = new float[outFrames * channels];
            Array.Copy(interleaved, 0, result, 0, outFrames * channels);
            for (int i = 0; i < x; i++)
            {
                float t = i / (float)x;
                float gIn = Mathf.Sin(t * Mathf.PI * 0.5f), gOut = Mathf.Cos(t * Mathf.PI * 0.5f);
                for (int c = 0; c < channels; c++)
                {
                    int head = i * channels + c;
                    int tail = (outFrames + i) * channels + c;
                    result[head] = interleaved[head] * gIn + interleaved[tail] * gOut;
                }
            }
            return result;
        }

        public static void WriteWav(string fullPath, float[] samples, int channels, int sampleRate = Rate)
        {
            using var fs = new FileStream(fullPath, FileMode.Create);
            using var bw = new BinaryWriter(fs);
            int byteRate = sampleRate * channels * 2;
            bw.Write(new[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F' });
            bw.Write(36 + samples.Length * 2);
            bw.Write(new[] { (byte)'W', (byte)'A', (byte)'V', (byte)'E', (byte)'f', (byte)'m', (byte)'t', (byte)' ' });
            bw.Write(16);
            bw.Write((short)1);
            bw.Write((short)channels);
            bw.Write(sampleRate);
            bw.Write(byteRate);
            bw.Write((short)(channels * 2));
            bw.Write((short)16);
            bw.Write(new[] { (byte)'d', (byte)'a', (byte)'t', (byte)'a' });
            bw.Write(samples.Length * 2);
            foreach (var s in samples)
                bw.Write((short)Mathf.Clamp(Mathf.RoundToInt(s * 32767f), -32768, 32767));
        }
    }
}
