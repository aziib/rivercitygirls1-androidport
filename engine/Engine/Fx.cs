using System; using System.Collections.Generic;
namespace Rcg
{
    /// <summary>The effects the game's sounds use: limiter, compressor, echo, pan, three band equalizer and channel mix.</summary>
    public sealed class Fx
    {
        readonly BEffect d; readonly Mix.Props props; const int N = Mix.N; const float Rate = Mix.Rate; float env, gain = 1; float[] line; int at; readonly float[] z = new float[96]; static readonly Dictionary<BEffect, (long block, float[] sound)> keys = new();
        readonly bool wide; public int Type => d.type; public Fx(BEffect e, Mix.Inst i, bool stereo) { d = e; wide = stereo && e.type == 27 && e.v.Length > 16 && e.v[16] > 100; if (e.props.Length > 0) props = new Mix.Props(e.props); }
        float V(int k, Mix.Inst i) => props != null ? props.Get(1000 + k, d.v[k], i, i?.pos ?? 0) : d.v[k];
        /// <summary>Forgets what was heard before, as if the effect was made anew.</summary>
        public void Forget() { env = second = 0; gain = 1; }
        /// <summary>What the channel mix does to one channel of a four channel sound.</summary>
        public float Channel(int c, Mix.Inst i) => Mix.Db(V(1 + c, i));
        public void Run(float[] a, Mix.Inst i)
        {
            switch (d.type)
            {
                case -1: { if (BankFile.Effects.TryGetValue(d.target, out var t)) { if (!keys.TryGetValue(t, out var q)) q = (-9, new float[N * 2]); if (q.block != Mix.Block) Array.Copy(a, q.sound, N * 2); else for (int k = 0; k < N * 2; k++) q.sound[k] += a[k]; keys[t] = (Mix.Block, q.sound); } break; }
                case 18: Compress(a, i); break; case 11: Limit(a); break; case 6: Echo(a); break; case 27: Pan(a, i); break; case 28: Bands(a, i); break;
            }
        }
        static float Coef(float ms) => ms <= 0 ? 1 : 1 - MathF.Exp(-1 / (ms * .325f * .001f * Rate)); float second;
        /// <summary>The level is the power of both sides together, smoothed twice; above the threshold the gain follows the ratio.</summary>
        void Compress(float[] a, Mix.Inst i)
        {
            float thr = V(0, i), ratio = Math.Max(1, d.v[1]), up = Coef(d.v[2]), down = Coef(d.v[3]), make = MathF.Pow(10, d.v[4] / 20), slope = (1 - 1 / ratio) * -.5f, lim = MathF.Pow(10, thr / 10), s1 = env, s2 = second, g = gain; bool side = d.v[5] != 0; float[] key = a; if (side) key = keys.TryGetValue(d, out var q) && q.block >= Mix.Block - 1 ? q.sound : silence; if (s1 < 1e-12f) s1 = 0; if (s2 < 1e-12f) s2 = 0;
            for (int k = 0; k < N * 2; k += 2)
            {
                float l = key[k], r = key[k + 1], p = l * l + r * r; s1 += (p - s1) * (p > s1 ? up : down); s2 += (s1 - s2) * (s1 > s2 ? up : down); if ((k & 7) == 0) g = s2 > lim ? MathF.Pow(s2 / lim, slope) * make : make; a[k] *= g; a[k + 1] *= g;
            }
            env = s1; second = s2; gain = g;
        }
        static readonly float[] silence = new float[N * 2];
        void Limit(float[] a) { float top = MathF.Pow(10, d.v[1] / 20), boost = MathF.Pow(10, d.v[2] / 20), back = MathF.Exp(1 / (d.v[0] * .001f * Rate)), g = gain; for (int k = 0; k < N * 2; k += 2) { float l = a[k] * boost, r = a[k + 1] * boost, m = Math.Max(Math.Abs(l), Math.Abs(r)); g = Math.Min(1, g * back); if (m * g > top) g = top / m; a[k] = l * g; a[k + 1] = r * g; } gain = g; }
        void Echo(float[] a)
        {
            int len = Math.Max(1, (int)(d.v[0] * 48)); line ??= new float[len * 2]; float fb = d.v[1] / 100, dry = Mix.Db(d.v[2]), wet = Mix.Db(d.v[3]); for (int k = 0; k < N * 2; k += 2) { float l = line[at], r = line[at + 1]; line[at] = a[k] + l * fb; line[at + 1] = a[k + 1] + r * fb; a[k] = a[k] * dry + l * wet; a[k + 1] = a[k + 1] * dry + r * wet; if ((at += 2) >= line.Length) at = 0; }
        }
        void Pan(float[] a, Mix.Inst i)
        {
            float p = Math.Clamp(V(1, i) / 100, -1, 1), l, r; if (d.v[0] == 2 && i != null)
            {
                float far = i.Near(d.v[12], d.v[13]), s = i.side, w = wide ? 1.263f : 1; p = s * (.92f + .08f * s * s * s * s) * (d.v[16] > 100 ? .06f : 1); l = MathF.Cos((p + 1) * MathF.PI / 4) * 1.41421356f * far * w; r = MathF.Sin((p + 1) * MathF.PI / 4) * 1.41421356f * far * w; if (Math.Abs(p) > .05f) { for (int k = 0; k < N * 2; k += 2) { float m = (a[k] + a[k + 1]) * .5f; a[k] = m * l; a[k + 1] = m * r; } return; }
            }
            else { l = p > 0 ? 1 - p : 1; r = p < 0 ? 1 + p : 1; } if (l == 1 && r == 1) return; for (int k = 0; k < N * 2; k += 2) { a[k] *= l; a[k + 1] *= r; }
        }
        /// <summary>Splits the sound at two frequencies with 24 dB per octave filters and sets the level of each part.</summary>
        void Bands(float[] a, Mix.Inst i)
        {
            float lo = Mix.Db(V(0, i)), mid = Mix.Db(V(1, i)), hi = Mix.Db(V(2, i)); if (lo == 1 && mid == 1 && hi == 1) return; float f0 = d.v[3], f1 = d.v[4];
            for (int c = 0; c < 2; c++) { int o = c * 48; for (int k = c; k < N * 2; k += 2) { float x = a[k], l = Two(x, f0, o, false), rest = Two(x, f0, o + 8, true), m = Two(rest, f1, o + 16, false), h = Two(rest, f1, o + 24, true); l = Two(l, f1, o + 32, false) + Two(l, f1, o + 40, true); a[k] = l * lo + m * mid + h * hi; } }
        }
        float Two(float x, float f, int o, bool high) { for (int s = 0; s < 2; s++, o += 4) { float g = MathF.Tan(MathF.PI * Math.Min(f, 20000) / Rate), k = 1.41421356f, a1 = 1 / (1 + g * (g + k)), v3 = x - z[o + 1], v1 = a1 * z[o] + g * a1 * v3, v2 = z[o + 1] + g * v1; z[o] = 2 * v1 - z[o]; z[o + 1] = 2 * v2 - z[o + 1]; x = high ? x - k * v1 - v2 : v2; } return x; }
    }
}
