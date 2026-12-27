// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;

namespace DMNoteKeyViewer.Core
{
    /// <summary>
    /// 키 소리 자르기·키우기와 파형 그림. 자른 자리는 요소에 ms로 적어요 (원본 소리는 그대로):
    ///   soundStart = 여기부터 (없으면 처음), soundEnd = 여기까지 (없으면 끝).
    /// </summary>
    public static class SoundCut
    {
        public const string StartKey = "soundStart", EndKey = "soundEnd";
        public const float MaxVolume = 500, MinMs = 5;

        public static float Start(Dictionary<string, object> el) { return Math.Max(0, J.Num(el, StartKey, 0)); }
        /// <summary>0이면 끝까지.</summary>
        public static float End(Dictionary<string, object> el) { return Math.Max(0, J.Num(el, EndKey, 0)); }
        public static float Volume(Dictionary<string, object> el) { return Math.Max(0, Math.Min(MaxVolume, J.Num(el, "soundVolume", 100))) / 100f; }

        public static void Write(Dictionary<string, object> el, float start, float end, float total)
        {
            if (start < 0.05f) el.Remove(StartKey); else el[StartKey] = Math.Round((double)start, 1);
            if (end >= total - 0.05f) el.Remove(EndKey); else el[EndKey] = Math.Round((double)end, 1);
        }

        /// <summary>시작이 소리 끝보다 뒤면 다른 소리에서 딸려 온 값이에요. 자르지 않은 걸로 봐요.</summary>
        public static void Stale(float total, ref float start, ref float end) { if (start > total - MinMs || end > 0 && end <= start) { start = 0; end = 0; } }

        /// <summary>ms → 몇 번째 샘플부터 몇 개 (한 채널 기준). 소리가 바뀌어 자리가 밖이면 안으로 맞춰요.</summary>
        public static void Range(int frames, int rate, float startMs, float endMs, out int at, out int count)
        {
            int least = Math.Min(frames, Math.Max(1, (int)(rate * MinMs / 1000)));
            double a = startMs * (double)rate / 1000, b = endMs <= 0 ? frames : endMs * (double)rate / 1000;
            at = (int)Math.Max(0, Math.Min(frames - least, Math.Round(a)));
            count = (int)Math.Max(least, Math.Min(frames, Math.Round(b)) - at);
        }

        /// <summary>소리가 들리기 시작하는 자리 (한 채널 기준). 앞의 조용한 부분을 건너뛰어 바로 나게 해요. 0.1초까지만.</summary>
        public static int Lead(float[] d, int channels, int rate)
        {
            float peak = 0; foreach (float v in d) { float a = v < 0 ? -v : v; if (a > peak) peak = a; }
            if (peak < 0.001f) return 0;
            float at = peak * 0.03f; int n = Math.Min(d.Length / channels, rate / 10);
            for (int i = 0; i < n; i++) for (int c = 0; c < channels; c++) { float v = d[i * channels + c]; if (v > at || v < -at) return Math.Max(0, i - rate / 2000); }
            return 0; // 한참 조용하면 일부러 넣은 걸로 보고 그대로
        }

        /// <summary>키운 소리가 1을 넘으면 딱 잘리지 않고 둥글게 눌리게 (0.8까지는 그대로).</summary>
        public static float Limit(float v)
        {
            const float knee = 0.8f; float a = Math.Abs(v);
            if (!(a > knee)) return a <= knee ? v : 0;
            a = knee + (1 - knee) * (float)Math.Tanh((a - knee) / (1 - knee));
            return v < 0 ? -a : a;
        }

        /// <summary>자르고 키운 소리. 자른 자리에서 '틱' 소리가 안 나게 아주 짧게 이어 줘요 (앞 1ms, 뒤 4ms).</summary>
        public static float[] Bake(float[] src, int channels, int rate, int at, int count, float gain)
        {
            int frames = src.Length / channels, end = at + count;
            var o = new float[count * channels];
            for (int i = 0, s = at * channels; i < o.Length; i++, s++) { float v = src[s] * gain; o[i] = v > 0.8f || v < -0.8f ? Limit(v) : v; }
            int fi = at > 0 ? Math.Min(count / 2, rate / 1000) : 0, fo = end < frames ? Math.Min(count / 2, rate / 250) : 0;
            for (int i = 0; i < fi; i++) for (int c = 0; c < channels; c++) o[i * channels + c] *= (i + 1f) / (fi + 1);
            for (int i = 0; i < fo; i++) for (int c = 0; c < channels; c++) o[(count - 1 - i) * channels + c] *= (i + 1f) / (fo + 1);
            return o;
        }

        /// <summary>파형: 소리를 여러 칸으로 나눠 칸마다 가장 낮은 값과 높은 값.</summary>
        public static void Peaks(float[] src, int channels, int max, out float[] lo, out float[] hi)
        {
            int frames = src.Length / channels, n = Math.Max(1, Math.Min(max, frames));
            lo = new float[n]; hi = new float[n];
            for (int b = 0; b < n; b++)
            {
                int i = (int)((long)b * frames / n) * channels, end = (int)((long)(b + 1) * frames / n) * channels; float l = 0, h = 0;
                for (; i < end; i++) { float v = src[i]; if (v < l) l = v; else if (v > h) h = v; }
                lo[b] = l; hi[b] = h;
            }
        }

        public static void Peaks(short[] src, int frames, int channels, int max, out float[] lo, out float[] hi)
        {
            int n = Math.Max(1, Math.Min(max, frames));
            lo = new float[n]; hi = new float[n];
            for (int b = 0; b < n; b++)
            {
                int i = (int)((long)b * frames / n) * channels, end = (int)((long)(b + 1) * frames / n) * channels, l = 0, h = 0;
                for (; i < end; i++) { int v = src[i]; if (v < l) l = v; else if (v > h) h = v; }
                lo[b] = l / 32768f; hi[b] = h / 32768f;
            }
        }

        /// <summary>파형 그림의 진하기 (w×h, 위에서부터). 볼륨까지 곱한 모양이에요.</summary>
        public static byte[] Picture(float[] lo, float[] hi, int w, int h, float gain)
        {
            var px = new byte[w * h]; float mid = h / 2f; int n = lo.Length;
            for (int x = 0; x < w; x++)
            {
                int a = (int)((long)x * n / w), b = Math.Max(a + 1, (int)((long)(x + 1) * n / w)); float l = 0, t = 0;
                for (int i = a; i < b && i < n; i++) { if (lo[i] < l) l = lo[i]; if (hi[i] > t) t = hi[i]; }
                float top = mid - Math.Max(0.5f, Limit(t * gain) * mid), bot = mid + Math.Max(0.5f, -Limit(l * gain) * mid);
                for (int y = Math.Max(0, (int)top); y < h && y < bot; y++)
                    px[y * w + x] = (byte)(255 * Math.Max(0, Math.Min(1, Math.Min(y + 1, bot) - Math.Max(y, top))) + 0.5f);
            }
            return px;
        }
    }
}
