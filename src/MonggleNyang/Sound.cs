using System;
using System.Collections.Generic;
using System.IO;
using System.Media;

namespace MonggleNyang
{
    /// <summary>
    /// 효과음을 파일 없이 코드로 합성해요 (작은 8비트 느낌의 소리).
    /// 처음 쓸 때 한 번 만들어 두고, 볼륨이 바뀌면 다시 만들어요.
    /// </summary>
    public static class Sound
    {
        const int Rate = 22050;
        static readonly Dictionary<string, SoundPlayer> cache = new Dictionary<string, SoundPlayer>();
        static int cachedVolume = -1;
        public static GameState State;

        public static void Play(string name)
        {
            var g = State;
            if (g == null || !g.SoundOn || g.Volume <= 0) return;
            try
            {
                if (cachedVolume != g.Volume)
                {
                    foreach (var p in cache.Values) p.Dispose();
                    cache.Clear();
                    cachedVolume = g.Volume;
                }
                SoundPlayer sp;
                if (!cache.TryGetValue(name, out sp))
                {
                    var samples = Make(name);
                    if (samples == null) return;
                    sp = new SoundPlayer(ToWav(samples, g.Volume / 100.0));
                    sp.Load();
                    cache[name] = sp;
                }
                sp.Play();
            }
            catch { }
        }

        static float[] Make(string name)
        {
            switch (name)
            {
                case "meow": return Meow(0.42, 620, 950, 520);
                case "meow2": return Meow(0.30, 800, 1150, 760);
                case "sad": return Meow(0.55, 560, 600, 380);
                case "pop": return Sweep(0.09, 700, 1500, Wave.Sine, 0.8);
                case "perk": return Concat(Sweep(0.05, 1300, 1300, Wave.Square, 0.35), Silence(0.03), Sweep(0.08, 1750, 1750, Wave.Square, 0.35));
                case "eat": return Concat(Sweep(0.08, 330, 220, Wave.Triangle, 0.9), Silence(0.06), Sweep(0.08, 300, 200, Wave.Triangle, 0.9));
                case "coin": return Concat(Sweep(0.06, 988, 988, Wave.Square, 0.3), Sweep(0.22, 1319, 1319, Wave.Square, 0.3));
                case "jump": return Sweep(0.13, 380, 900, Wave.Square, 0.3);
                case "thud": return Sweep(0.12, 140, 60, Wave.Sine, 1.0);
                case "purr": return Purr(0.7);
                case "bath": return Bubbles(0.5);
                case "buy": return Concat(Sweep(0.07, 784, 784, Wave.Square, 0.3), Sweep(0.07, 988, 988, Wave.Square, 0.3), Sweep(0.18, 1568, 1568, Wave.Square, 0.3));
                case "click": return Sweep(0.03, 900, 700, Wave.Triangle, 0.6);
                default: return null;
            }
        }

        enum Wave { Sine, Square, Triangle }

        static float Osc(Wave w, double phase)
        {
            double p = phase - Math.Floor(phase);
            switch (w)
            {
                case Wave.Square: return p < 0.5 ? 1f : -1f;
                case Wave.Triangle: return (float)(p < 0.5 ? 4 * p - 1 : 3 - 4 * p);
                default: return (float)Math.Sin(2 * Math.PI * p);
            }
        }

        static float[] Sweep(double sec, double f0, double f1, Wave w, double amp)
        {
            int n = (int)(sec * Rate);
            var s = new float[n];
            double ph = 0;
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / n;
                double f = f0 + (f1 - f0) * t;
                ph += f / Rate;
                double env = Math.Min(1, i / (Rate * 0.005)) * Math.Min(1, (n - i) / (Rate * 0.02));
                s[i] = (float)(Osc(w, ph) * amp * env);
            }
            return s;
        }

        static float[] Meow(double sec, double fStart, double fPeak, double fEnd)
        {
            int n = (int)(sec * Rate);
            var s = new float[n];
            double ph = 0;
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / n;
                double f = t < 0.35 ? fStart + (fPeak - fStart) * (t / 0.35) : fPeak + (fEnd - fPeak) * ((t - 0.35) / 0.65);
                f *= 1 + 0.02 * Math.Sin(2 * Math.PI * 7 * i / Rate);
                ph += f / Rate;
                double env = Math.Min(1, t / 0.08) * Math.Min(1, (1 - t) / 0.25);
                // "먀" 느낌: 처음엔 입을 닫았다가 열리는 음색
                double open = Math.Min(1, t / 0.3);
                double v = Math.Sin(2 * Math.PI * ph) + 0.45 * open * Math.Sin(4 * Math.PI * ph) + 0.25 * open * Math.Sin(6 * Math.PI * ph);
                s[i] = (float)(v * 0.45 * env);
            }
            return s;
        }

        static float[] Purr(double sec)
        {
            int n = (int)(sec * Rate);
            var s = new float[n];
            var rnd = new Random(7);
            double lp = 0;
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / n;
                lp += (rnd.NextDouble() * 2 - 1 - lp) * 0.05;
                double am = 0.5 + 0.5 * Math.Sin(2 * Math.PI * 24 * i / Rate);
                double env = Math.Min(1, t / 0.1) * Math.Min(1, (1 - t) / 0.2);
                s[i] = (float)(lp * 4 * am * env + 0.2 * Math.Sin(2 * Math.PI * 48 * i / Rate) * am * env);
            }
            return s;
        }

        static float[] Bubbles(double sec)
        {
            var parts = new List<float[]>();
            var rnd = new Random(3);
            double total = 0;
            while (total < sec)
            {
                double f = 500 + rnd.Next(900);
                parts.Add(Sweep(0.04, f, f * 1.6, Wave.Sine, 0.6));
                parts.Add(Silence(0.02 + rnd.NextDouble() * 0.04));
                total += 0.09;
            }
            return Concat(parts.ToArray());
        }

        static float[] Silence(double sec) { return new float[(int)(sec * Rate)]; }

        static float[] Concat(params float[][] parts)
        {
            int n = 0;
            foreach (var p in parts) n += p.Length;
            var r = new float[n];
            int o = 0;
            foreach (var p in parts) { Array.Copy(p, 0, r, o, p.Length); o += p.Length; }
            return r;
        }

        static MemoryStream ToWav(float[] s, double vol)
        {
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            int bytes = s.Length * 2;
            w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + bytes);
            w.Write(new[] { 'W', 'A', 'V', 'E' }); w.Write(new[] { 'f', 'm', 't', ' ' });
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(new[] { 'd', 'a', 't', 'a' }); w.Write(bytes);
            double g = 0.6 * vol;
            foreach (var v in s)
            {
                double x = Math.Max(-1, Math.Min(1, v * g));
                w.Write((short)(x * 32000));
            }
            w.Flush();
            ms.Position = 0;
            return ms;
        }
    }
}
