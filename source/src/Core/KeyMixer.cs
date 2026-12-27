// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace DMNoteKeyViewer.Core
{
    /// <summary>키 소리 섞기. 소리는 미리 출력 주파수의 스테레오로 바꿔 둬요 (누르는 순간엔 더하기만).</summary>
    public sealed class KeyMixer
    {
        struct One { public float[] D; public int At; public float Vol; public int Id; public float Fade; }
        readonly One[] v = new One[24]; int serial; readonly object gate = new object();

        /// <summary>소리 시작. 번호를 돌려줘요 (0은 안 씀). 자리가 없으면 가장 오래된 것을 끊어요.</summary>
        public int Play(float[] stereo, float volume)
        {
            lock (gate)
            {
                int k = 0;
                for (int i = 0; i < v.Length; i++) { if (v[i].D == null) { k = i; break; } if (v[i].Id < v[k].Id) k = i; }
                v[k] = new One { D = stereo, Vol = volume, Id = ++serial, Fade = 1 };
                return serial;
            }
        }

        /// <summary>부드럽게 끊어요 ('틱' 소리가 안 나게).</summary>
        public void Stop(int id) { lock (gate) for (int i = 0; i < v.Length; i++) if (v[i].D != null && v[i].Id == id && v[i].Fade == 1) v[i].Fade = 0.999f; }
        public void Clear() { lock (gate) Array.Clear(v, 0, v.Length); }

        /// <summary>지금 몇 번째 프레임인지, 끝났으면 -1.</summary>
        public int Position(int id) { lock (gate) { for (int i = 0; i < v.Length; i++) if (v[i].D != null && v[i].Id == id) return v[i].At; return -1; } }

        /// <summary>frames만큼 섞어서 mix (스테레오)에. 낼 소리가 없으면 false.</summary>
        public bool Fill(float[] mix, int frames)
        {
            bool any = false;
            lock (gate)
            {
                for (int k = 0; k < v.Length; k++)
                {
                    if (v[k].D == null) continue;
                    if (!any) { Array.Clear(mix, 0, frames * 2); any = true; }
                    var d = v[k].D; int at = v[k].At, n = Math.Min(frames, d.Length / 2 - at); float vol = v[k].Vol, f = v[k].Fade;
                    if (f == 1) for (int i = 0, s = at * 2; i < n * 2; i++, s++) mix[i] += d[s] * vol;
                    else for (int i = 0, s = at * 2; i < n; i++, s += 2) { mix[i * 2] += d[s] * vol * f; mix[i * 2 + 1] += d[s + 1] * vol * f; f = Math.Max(0, f - 0.005f); }
                    v[k].At = at + n; v[k].Fade = f;
                    if (v[k].At * 2 >= d.Length || f <= 0) v[k].D = null;
                }
            }
            if (any) for (int i = 0; i < frames * 2; i++) if (mix[i] > 0.8f || mix[i] < -0.8f) mix[i] = SoundCut.Limit(mix[i]);
            return any;
        }

        /// <summary>출력 주파수의 스테레오로 (주파수가 다르면 4점 보간).</summary>
        public static float[] Convert(float[] src, int channels, int rate, int outRate, int skip = 0)
        {
            if (skip > 0) { var cut = new float[src.Length - skip * channels]; Array.Copy(src, skip * channels, cut, 0, cut.Length); src = cut; }
            int n = src.Length / channels, r = channels > 1 ? 1 : 0;
            if (n == 0) return new float[2];
            if (rate == outRate)
            {
                if (channels == 2) return src;
                var a = new float[n * 2];
                for (int i = 0; i < n; i++) { a[i * 2] = src[i * channels]; a[i * 2 + 1] = src[i * channels + r]; }
                return a;
            }
            int m = (int)Math.Max(1, (long)n * outRate / rate); var o = new float[m * 2]; double step = rate / (double)outRate;
            for (int i = 0; i < m; i++)
            {
                double p = i * step; int k = Math.Min(n - 1, (int)p); float t = (float)(p - k);
                int k0 = Math.Max(0, k - 1) * channels, k1 = k * channels, k2 = Math.Min(n - 1, k + 1) * channels, k3 = Math.Min(n - 1, k + 2) * channels;
                for (int c = 0; c < 2; c++)
                {
                    int e = c * r; float a = src[k0 + e], b = src[k1 + e], g = src[k2 + e], h = src[k3 + e];
                    float c1 = 0.5f * (g - a), c2 = a - 2.5f * b + 2 * g - 0.5f * h, c3 = 0.5f * (h - a) + 1.5f * (b - g);
                    o[i * 2 + c] = ((c3 * t + c2) * t + c1) * t + b;
                }
            }
            return o;
        }
    }
}
