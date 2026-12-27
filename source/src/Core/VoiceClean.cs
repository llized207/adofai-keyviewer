// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
//
// RNNoise v0.1.1 (https://github.com/xiph/rnnoise)을 C#으로 옮겨 고친 것이에요.
// Copyright (c) 2017, Mozilla / 2007-2017, Jean-Marc Valin / 2005-2017, Xiph.Org Foundation / 2003-2004, Mark Borgerding
// License: BSD-3-Clause (licenses/RNNOISE_LICENSE.txt)
using System;

namespace DMNoteKeyViewer.Core
{
    /// <summary>
    /// 마이크 잡음 제거 (RNNoise): 키보드·선풍기 같은 소리는 줄이고 사람 목소리만 남겨요. 48kHz 소리를 480개(10ms)씩 넣어요.
    /// 고친 점: 신호와 피치 신호를 복소수 FFT 한 번으로 같이 계산하고, 소리 크기만 필요하면 다시 소리로 만들지 않아요.
    /// </summary>
    public sealed unsafe class VoiceClean
    {
        public const int Frame = 480, Rate = 48000;
        const int Window = 960, Freq = 481, Bands = 22, MinPeriod = 60, MaxPeriod = 768, PitchBuf = MaxPeriod + Window, Deltas = 6, Mem = 8, Features = Bands + 3 * Deltas + 2;
        static readonly int[] Edge = { 0, 4, 8, 12, 16, 20, 24, 28, 32, 40, 48, 56, 64, 80, 96, 112, 136, 160, 192, 240, 312, 400 };
        static readonly float[] half = new float[Frame], dct = new float[Bands * Bands], tansig = new float[201];
        static readonly int[] second = { 0, 0, 3, 2, 3, 2, 5, 2, 3, 2, 3, 2, 5, 2, 3, 2 };

        static VoiceClean()
        {
            for (int i = 0; i < Frame; i++) { double s = Math.Sin(.5 * Math.PI * (i + .5) / Frame); half[i] = (float)Math.Sin(.5 * Math.PI * s * s); }
            for (int i = 0; i < Bands; i++)
                for (int j = 0; j < Bands; j++) dct[i * Bands + j] = (float)(Math.Cos((i + .5) * j * Math.PI / Bands) * (j == 0 ? Math.Sqrt(.5) : 1) * Math.Sqrt(2.0 / 22));
            for (int i = 0; i < 201; i++) tansig[i] = (float)Math.Round(Math.Tanh(i * 0.04), 6);
            Fft.Init();
        }

        // ── 모델 (int8 가중치) ──
        readonly float[] wDenseW, wDenseB, wVadW, wVadR, wVadB, wNoiseW, wNoiseR, wNoiseB, wOutGruW, wOutGruR, wOutGruB, wOutW, wOutB, wVadOutW, wVadOutB;

        public VoiceClean(byte[] model)
        {
            if (model.Length != 87503) throw new ArgumentException("rnnoise.bin");
            int at = 0;
            // 곱하기 편하게 [입력][출력] → [출력][입력] 순서로 바꿔 둬요
            Func<int, int, float[]> mat = (ins, outs) => { var o = new float[ins * outs]; for (int j = 0; j < ins; j++) for (int i = 0; i < outs; i++) o[i * ins + j] = (sbyte)model[at++]; return o; };
            Func<int, float[]> vec = n => { var o = new float[n]; for (int i = 0; i < n; i++) o[i] = (sbyte)model[at++]; return o; };
            wDenseW = mat(42, 24); wDenseB = vec(24);
            wVadW = mat(24, 72); wVadR = mat(24, 72); wVadB = vec(72);
            wNoiseW = mat(90, 144); wNoiseR = mat(48, 144); wNoiseB = vec(144);
            wOutGruW = mat(114, 288); wOutGruR = mat(96, 288); wOutGruB = vec(288);
            wOutW = mat(96, 22); wOutB = vec(22);
            wVadOutW = mat(24, 1); wVadOutB = vec(1);
        }

        // ── 상태 ──
        readonly float[] analysis = new float[Frame], synthesis = new float[Frame], pitch = new float[PitchBuf], lastG = new float[Bands];
        readonly float[][] ceps = NewCeps();
        readonly float[] sVad = new float[24], sNoise = new float[48], sOut = new float[96];
        int memId, lastPeriod; float lastGain, hp0, hp1;
        static float[][] NewCeps() { var o = new float[Mem][]; for (int i = 0; i < Mem; i++) o[i] = new float[Bands]; return o; }

        // 계산용 (매번 새로 안 만들게)
        readonly float[] xIn = new float[Frame], re = new float[Window], im = new float[Window], re2 = new float[Window], im2 = new float[Window];
        readonly float[] xr = new float[Freq], xi = new float[Freq], pr = new float[Freq], pi = new float[Freq], gf = new float[Freq];
        readonly float[] ex = new float[Bands], ep = new float[Bands], exp = new float[Bands], g = new float[Bands], ly = new float[Bands], t22 = new float[Bands], r22 = new float[Bands];
        readonly float[] feat = new float[Features], low = new float[PitchBuf / 2], x4 = new float[Window / 4], y4 = new float[(Window + MaxPeriod) / 4], xc = new float[MaxPeriod / 2], yyL = new float[MaxPeriod / 2 + 1];
        readonly float[] dense = new float[24], nIn = new float[90], dIn = new float[114], z = new float[96], rr = new float[96], h = new float[96], vad = new float[1];

        /// <summary>이번 10ms의 잡음을 줄인 소리 크기 (넣은 소리와 같은 단위의 RMS).</summary>
        public float Loud { get; private set; }

        /// <summary>
        /// 480개를 넣어요 (-32768~32767 크기). 돌려주는 값은 사람 목소리일 확률 (0~1).
        /// output을 주면 잡음을 줄인 소리도 만들어요 (한 칸 늦게 나와요).
        /// </summary>
        public float Process(float[] input, int at, float[] output)
        {
            for (int i = 0; i < Frame; i++)
            {
                float x = input[at + i], y = x + hp0;
                hp0 = (float)(hp1 + (-2 * (double)x - -1.99599f * (double)y));
                hp1 = (float)(x - 0.99600f * (double)y);
                xIn[i] = y;
            }
            bool silence = Analyse(); float prob = 0;
            if (!silence)
            {
                prob = Network();
                PitchFilter();
                for (int i = 0; i < Bands; i++) lastG[i] = g[i] = Math.Max(g[i], .6f * lastG[i]);
                Interp(gf, g);
                for (int i = 0; i < Freq; i++) { xr[i] *= gf[i]; xi[i] *= gf[i]; }
            }
            double e = 0; for (int i = 1; i < Freq - 1; i++) e += xr[i] * (double)xr[i] + xi[i] * (double)xi[i];
            Loud = (float)Math.Sqrt(e * 2 * 2); // 창 함수로 줄어든 만큼 (제곱 평균 1/2) 되돌려요
            if (output != null) Synthesis(output);
            return prob;
        }

        bool Analyse()
        {
            Buffer.BlockCopy(pitch, Frame * 4, pitch, 0, (PitchBuf - Frame) * 4);
            Buffer.BlockCopy(xIn, 0, pitch, (PitchBuf - Frame) * 4, Frame * 4);
            int period = MaxPeriod - PitchSearch();
            float gain = RemoveDoubling(ref period);
            lastPeriod = period; lastGain = gain;

            // 신호는 실수부, 피치만큼 늦춘 신호는 허수부에 넣어 FFT 한 번으로
            int p0 = PitchBuf - Window - period;
            for (int i = 0; i < Frame; i++)
            {
                float w = half[i]; int k = Window - 1 - i;
                re[i] = analysis[i] * w; re[k] = xIn[Frame - 1 - i] * w;
                im[i] = pitch[p0 + i] * w; im[k] = pitch[p0 + k] * w;
            }
            Buffer.BlockCopy(xIn, 0, analysis, 0, Frame * 4);
            Fft.Run(re, im, re2, im2);
            const float S = 1f / Window;
            for (int i = 0; i < Freq; i++)
            {
                int k = i == 0 ? 0 : Window - i; float a = re2[i], b = im2[i], c = re2[k], d = im2[k];
                xr[i] = (a + c) * .5f * S; xi[i] = (b - d) * .5f * S; pr[i] = (b + d) * .5f * S; pi[i] = (c - a) * .5f * S;
            }
            Energy(ex, xr, xi, xr, xi); Energy(ep, pr, pi, pr, pi); Energy(exp, xr, xi, pr, pi);
            for (int i = 0; i < Bands; i++) exp[i] = (float)(exp[i] / Math.Sqrt(.001 + ex[i] * ep[i]));
            Dct(t22, exp);
            for (int i = 0; i < Deltas; i++) feat[Bands + 2 * Deltas + i] = t22[i];
            feat[Bands + 2 * Deltas] -= 1.3f; feat[Bands + 2 * Deltas + 1] -= 0.9f;
            feat[Bands + 3 * Deltas] = .01f * (period - 300);
            float logMax = -2, follow = -2, e = 0;
            for (int i = 0; i < Bands; i++)
            {
                float l = (float)Math.Log10(1e-2 + ex[i]);
                l = Math.Max(logMax - 7, Math.Max(follow - 1.5f, l));
                logMax = Math.Max(logMax, l); follow = Math.Max(follow - 1.5f, l);
                ly[i] = l; e += ex[i];
            }
            if (e < 0.04f) { Array.Clear(feat, 0, Features); return true; } // 소리가 없으면 상태를 건드리지 않아요
            Dct(t22, ly);
            t22[0] -= 12; t22[1] -= 4;
            var c0 = ceps[memId]; var c1 = ceps[(memId + Mem - 1) % Mem]; var c2 = ceps[(memId + Mem - 2) % Mem];
            for (int i = 0; i < Bands; i++) { c0[i] = t22[i]; feat[i] = t22[i]; }
            memId = (memId + 1) % Mem;
            for (int i = 0; i < Deltas; i++)
            {
                feat[i] = c0[i] + c1[i] + c2[i];
                feat[Bands + i] = c0[i] - c2[i];
                feat[Bands + Deltas + i] = c0[i] - 2 * c1[i] + c2[i];
            }
            float vary = 0;
            for (int i = 0; i < Mem; i++)
            {
                float best = 1e15f; var a = ceps[i];
                for (int j = 0; j < Mem; j++)
                {
                    if (j == i) continue;
                    var b = ceps[j]; float d = 0;
                    for (int k = 0; k < Bands; k++) { float t = a[k] - b[k]; d += t * t; }
                    if (d < best) best = d;
                }
                vary += best;
            }
            feat[Bands + 3 * Deltas + 1] = vary / Mem - 2.1f;
            return false;
        }

        static void Energy(float[] o, float[] ar, float[] ai, float[] br, float[] bi)
        {
            Array.Clear(o, 0, Bands);
            for (int i = 0; i < Bands - 1; i++)
            {
                int a = Edge[i], n = Edge[i + 1] - a; float s0 = 0, s1 = 0, step = 1f / n;
                for (int j = 0; j < n; j++) { float t = ar[a + j] * br[a + j] + ai[a + j] * bi[a + j], f = j * step; s0 += (1 - f) * t; s1 += f * t; }
                o[i] += s0; o[i + 1] += s1;
            }
            o[0] *= 2; o[Bands - 1] *= 2;
        }

        static void Interp(float[] o, float[] b)
        {
            Array.Clear(o, 0, Freq);
            for (int i = 0; i < Bands - 1; i++)
            {
                int a = Edge[i], n = Edge[i + 1] - a; float step = 1f / n;
                for (int j = 0; j < n; j++) { float f = j * step; o[a + j] = (1 - f) * b[i] + f * b[i + 1]; }
            }
        }

        static void Dct(float[] o, float[] x)
        {
            for (int i = 0; i < Bands; i++) { float s = 0; for (int j = 0; j < Bands; j++) s += x[j] * dct[j * Bands + i]; o[i] = s; }
        }

        void PitchFilter()
        {
            for (int i = 0; i < Bands; i++)
            {
                float a = exp[i] * exp[i], b = g[i] * g[i];
                double r = exp[i] > g[i] ? 1 : a * (1 - b) / (.001 + b * (1 - a));
                r22[i] = (float)(Math.Sqrt(Math.Min(1, Math.Max(0, r))) * Math.Sqrt(ex[i] / (1e-8 + ep[i])));
            }
            Interp(gf, r22);
            for (int i = 0; i < Freq; i++) { xr[i] += gf[i] * pr[i]; xi[i] += gf[i] * pi[i]; }
            Energy(t22, xr, xi, xr, xi);
            for (int i = 0; i < Bands; i++) r22[i] = (float)Math.Sqrt(ex[i] / (1e-8 + t22[i]));
            Interp(gf, r22);
            for (int i = 0; i < Freq; i++) { xr[i] *= gf[i]; xi[i] *= gf[i]; }
        }

        void Synthesis(float[] o)
        {
            for (int i = 0; i < Freq; i++) { re[i] = xr[i]; im[i] = xi[i]; }
            for (int i = Freq; i < Window; i++) { re[i] = xr[Window - i]; im[i] = -xi[Window - i]; }
            Fft.Run(re, im, re2, im2);
            for (int i = 0; i < Frame; i++)
            {
                o[i] = re2[i == 0 ? 0 : Window - i] * half[i] + synthesis[i];
                synthesis[i] = re2[Window - (Frame + i)] * half[Frame - 1 - i];
            }
        }

        // ── 피치 (목소리의 높이) 찾기 ──
        static float Dot(float* a, float* b, int n)
        {
            float s0 = 0, s1 = 0, s2 = 0, s3 = 0; int i = 0;
            for (; i <= n - 4; i += 4) { s0 += a[i] * b[i]; s1 += a[i + 1] * b[i + 1]; s2 += a[i + 2] * b[i + 2]; s3 += a[i + 3] * b[i + 3]; }
            for (; i < n; i++) s0 += a[i] * b[i];
            return s0 + s1 + s2 + s3;
        }

        static void Best(float* cor, float* y, int len, int max, out int b0, out int b1)
        {
            float syy = 1, n0 = -1, n1 = -1, d0 = 0, d1 = 0; b0 = 0; b1 = 1;
            for (int j = 0; j < len; j++) syy += y[j] * y[j];
            for (int i = 0; i < max; i++)
            {
                if (cor[i] > 0)
                {
                    float c = cor[i] * 1e-12f, num = c * c;
                    if (num * d1 > n1 * syy)
                    {
                        if (num * d0 > n0 * syy) { n1 = n0; d1 = d0; b1 = b0; n0 = num; d0 = syy; b0 = i; }
                        else { n1 = num; d1 = syy; b1 = i; }
                    }
                }
                syy = Math.Max(1, syy + y[i + len] * y[i + len] - y[i] * y[i]);
            }
        }

        int PitchSearch()
        {
            const int N = PitchBuf / 2, Len = Window, Max = MaxPeriod - 3 * MinPeriod;
            fixed (float* x = pitch, lp = low, a4 = x4, b4 = y4, cor = xc)
            {
                // 절반으로 줄이고 평평하게 (LPC)
                for (int i = 1; i < N; i++) lp[i] = .5f * (.5f * (x[2 * i - 1] + x[2 * i + 1]) + x[2 * i]);
                lp[0] = .5f * (.5f * x[1] + x[0]);
                float* ac = stackalloc float[5]; float* lpc = stackalloc float[4]; float* f = stackalloc float[5];
                for (int k = 0; k < 5; k++) ac[k] = Dot(lp + k, lp, N - k);
                ac[0] *= 1.0001f;
                for (int i = 1; i <= 4; i++) ac[i] -= ac[i] * (.008f * i) * (.008f * i);
                for (int i = 0; i < 4; i++) lpc[i] = 0;
                if (ac[0] != 0)
                {
                    float err = ac[0];
                    for (int i = 0; i < 4; i++)
                    {
                        float s = 0; for (int j = 0; j < i; j++) s += lpc[j] * ac[i - j];
                        s += ac[i + 1];
                        float r = -s / err; lpc[i] = r;
                        for (int j = 0; j < (i + 1) >> 1; j++) { float t1 = lpc[j], t2 = lpc[i - 1 - j]; lpc[j] = t1 + r * t2; lpc[i - 1 - j] = t2 + r * t1; }
                        err -= r * r * err;
                        if (err < .001f * ac[0]) break;
                    }
                }
                float tmp = 1; for (int i = 0; i < 4; i++) { tmp *= .9f; lpc[i] *= tmp; }
                f[0] = lpc[0] + .8f; f[1] = lpc[1] + .8f * lpc[0]; f[2] = lpc[2] + .8f * lpc[1]; f[3] = lpc[3] + .8f * lpc[2]; f[4] = .8f * lpc[3];
                float m0 = 0, m1 = 0, m2 = 0, m3 = 0, m4 = 0;
                for (int i = 0; i < N; i++)
                {
                    float v = lp[i], s = v + f[0] * m0 + f[1] * m1 + f[2] * m2 + f[3] * m3 + f[4] * m4;
                    m4 = m3; m3 = m2; m2 = m1; m1 = m0; m0 = v; lp[i] = s;
                }
                // 1/4로 대충 찾고 → 1/2로 자세히
                float* xl = lp + MaxPeriod / 2; int b0, b1;
                for (int j = 0; j < Len / 4; j++) a4[j] = xl[2 * j];
                for (int j = 0; j < (Len + Max) / 4; j++) b4[j] = lp[2 * j];
                for (int i = 0; i < Max / 4; i++) cor[i] = Dot(a4, b4 + i, Len / 4);
                Best(cor, b4, Len / 4, Max / 4, out b0, out b1);
                for (int i = 0; i < Max / 2; i++)
                {
                    cor[i] = 0;
                    if (Math.Abs(i - 2 * b0) > 2 && Math.Abs(i - 2 * b1) > 2) continue;
                    cor[i] = Math.Max(-1, Dot(xl, lp + i, Len / 2));
                }
                Best(cor, lp, Len / 2, Max / 2, out b0, out b1);
                int off = 0;
                if (b0 > 0 && b0 < Max / 2 - 1)
                {
                    float a = cor[b0 - 1], b = cor[b0], c = cor[b0 + 1];
                    if (c - a > .7f * (b - a)) off = 1; else if (a - c > .7f * (b - c)) off = -1;
                }
                return 2 * b0 - off;
            }
        }

        static float PitchGain(float xy, float xx, float yy) { return (float)(xy / Math.Sqrt(1 + xx * yy)); }

        float RemoveDoubling(ref int period)
        {
            const int maxP = MaxPeriod / 2, minP = MinPeriod / 2, N = Window / 2; int prev = lastPeriod / 2;
            fixed (float* lp = low)
            {
                float* x = lp + maxP;
                int T0 = Math.Min(period / 2, maxP - 1), T = T0;
                float xx = Dot(x, x, N), xy = Dot(x, x - T0, N), yy = xx;
                yyL[0] = xx;
                for (int i = 1; i <= maxP; i++) { yy = yy + x[-i] * x[-i] - x[N - i] * x[N - i]; yyL[i] = Math.Max(0, yy); }
                yy = yyL[T0];
                float bestXy = xy, bestYy = yy, g0 = PitchGain(xy, xx, yy), gg = g0;
                for (int k = 2; k <= 15; k++)
                {
                    int T1 = (2 * T0 + k) / (2 * k); if (T1 < minP) break;
                    int T1b = k == 2 ? T1 + T0 > maxP ? T0 : T0 + T1 : (2 * second[k] * T0 + k) / (2 * k);
                    xy = .5f * (Dot(x, x - T1, N) + Dot(x, x - T1b, N)); yy = .5f * (yyL[T1] + yyL[T1b]);
                    float g1 = PitchGain(xy, xx, yy);
                    float cont = Math.Abs(T1 - prev) <= 1 ? lastGain : Math.Abs(T1 - prev) <= 2 && 5 * k * k < T0 ? .5f * lastGain : 0;
                    float th = Math.Max(.3f, .7f * g0 - cont);
                    if (T1 < 3 * minP) th = Math.Max(.4f, .85f * g0 - cont);
                    else if (T1 < 2 * minP) th = Math.Max(.5f, .9f * g0 - cont);
                    if (g1 > th) { bestXy = xy; bestYy = yy; T = T1; gg = g1; }
                }
                bestXy = Math.Max(0, bestXy);
                float pg = bestYy <= bestXy ? 1 : bestXy / (bestYy + 1);
                float c0 = Dot(x, x - (T - 1), N), c1 = Dot(x, x - T, N), c2 = Dot(x, x - (T + 1), N); int off = 0;
                if (c2 - c0 > .7f * (c1 - c0)) off = 1; else if (c0 - c2 > .7f * (c1 - c2)) off = -1;
                period = Math.Max(MinPeriod, 2 * T + off);
                return Math.Min(pg, gg);
            }
        }

        // ── 신경망 ──
        static float Tansig(float x)
        {
            if (!(x < 8)) return 1;
            if (!(x > -8)) return -1;
            float sign = 1; if (x < 0) { x = -x; sign = -1; }
            int i = (int)(.5f + 25 * x);
            x -= .04f * i;
            float y = tansig[i], dy = 1 - y * y;
            return sign * (y + x * dy * (1 - y * x));
        }
        static float Sigmoid(float x) { return .5f + .5f * Tansig(.5f * x); }

        static float Row(float[] w, int row, float[] x, int n) { fixed (float* a = w, b = x) return Dot(a + row * n, b, n); }
        const float Scale = 1f / 256;

        void Gru(float[] w, float[] rec, float[] bias, float[] x, int m, float[] s, int n)
        {
            for (int i = 0; i < n; i++)
            {
                z[i] = Sigmoid(Scale * (bias[i] + Row(w, i, x, m) + Row(rec, i, s, n)));
                rr[i] = s[i] * Sigmoid(Scale * (bias[n + i] + Row(w, n + i, x, m) + Row(rec, n + i, s, n)));
            }
            for (int i = 0; i < n; i++)
            {
                float v = Math.Max(0, Scale * (bias[2 * n + i] + Row(w, 2 * n + i, x, m) + Row(rec, 2 * n + i, rr, n)));
                h[i] = z[i] * s[i] + (1 - z[i]) * v;
            }
            Array.Copy(h, s, n);
        }

        float Network()
        {
            for (int i = 0; i < 24; i++) dense[i] = Tansig(Scale * (wDenseB[i] + Row(wDenseW, i, feat, 42)));
            Gru(wVadW, wVadR, wVadB, dense, 24, sVad, 24);
            vad[0] = Sigmoid(Scale * (wVadOutB[0] + Row(wVadOutW, 0, sVad, 24)));
            Array.Copy(dense, 0, nIn, 0, 24); Array.Copy(sVad, 0, nIn, 24, 24); Array.Copy(feat, 0, nIn, 48, 42);
            Gru(wNoiseW, wNoiseR, wNoiseB, nIn, 90, sNoise, 48);
            Array.Copy(sVad, 0, dIn, 0, 24); Array.Copy(sNoise, 0, dIn, 24, 48); Array.Copy(feat, 0, dIn, 72, 42);
            Gru(wOutGruW, wOutGruR, wOutGruB, dIn, 114, sOut, 96);
            for (int i = 0; i < Bands; i++) g[i] = Sigmoid(Scale * (wOutB[i] + Row(wOutW, i, sOut, 96)));
            return vad[0];
        }

        /// <summary>길이 960 복소수 FFT (4·4·4·5·3, 크기 조절 없음). 결과는 outR·outI.</summary>
        static class Fft
        {
            static readonly int[] Radix = { 4, 4, 4, 5, 3 };
            static readonly float[] c = new float[Window], s = new float[Window];
            public static void Init() { for (int i = 0; i < Window; i++) { c[i] = (float)Math.Cos(2 * Math.PI * i / Window); s[i] = (float)-Math.Sin(2 * Math.PI * i / Window); } }

            static void Four(float* xr, float* xi, float* yr, float* yi, int n, int m, float* cs, float* sn)
            {
                int q = n / 4, d = m * q;
                for (int p = 0; p < q; p++)
                {
                    int t = p * m; float c1 = cs[t], s1 = sn[t], c2 = cs[2 * t], s2 = sn[2 * t], c3 = cs[3 * t], s3 = sn[3 * t]; // 회전 인자 e^(-2πi·p·u/n)
                    float* a = xr + m * p, b = xi + m * p, o = yr + 4 * m * p, w = yi + 4 * m * p;
                    for (int k = 0; k < m; k++)
                    {
                        float r0 = a[k], i0 = b[k], r1 = a[k + d], i1 = b[k + d], r2 = a[k + 2 * d], i2 = b[k + 2 * d], r3 = a[k + 3 * d], i3 = b[k + 3 * d];
                        float pr = r0 + r2, pi = i0 + i2, qr = r0 - r2, qi = i0 - i2, ur = r1 + r3, ui = i1 + i3, vr = i1 - i3, vi = r3 - r1;
                        o[k] = pr + ur; w[k] = pi + ui;
                        float x = qr + vr, y = qi + vi; o[k + m] = x * c1 - y * s1; w[k + m] = x * s1 + y * c1;
                        x = pr - ur; y = pi - ui; o[k + 2 * m] = x * c2 - y * s2; w[k + 2 * m] = x * s2 + y * c2;
                        x = qr - vr; y = qi - vi; o[k + 3 * m] = x * c3 - y * s3; w[k + 3 * m] = x * s3 + y * c3;
                    }
                }
            }

            static void Odd(float* xr, float* xi, float* yr, float* yi, int n, int m, int r, float* cs, float* sn)
            {
                int q = n / r, d = m * q, step = Window / r;
                for (int p = 0; p < q; p++)
                    for (int u = 0; u < r; u++)
                    {
                        int tw = p * u * m; float tc = cs[tw], ts = sn[tw]; float* o = yr + m * (r * p + u), w = yi + m * (r * p + u);
                        for (int k = 0; k < m; k++)
                        {
                            int at = k + m * p; float sr = xr[at], si = xi[at];
                            for (int j = 1, e = u * step; j < r; j++) { at += d; sr += xr[at] * cs[e] - xi[at] * sn[e]; si += xr[at] * sn[e] + xi[at] * cs[e]; e += u * step; if (e >= Window) e -= Window; }
                            o[k] = sr * tc - si * ts; w[k] = sr * ts + si * tc;
                        }
                    }
            }

            /// <summary>inR·inI는 계산하면서 덮어써요 (자리 바꾸기 없는 Stockham 방식).</summary>
            public static void Run(float[] inR, float[] inI, float[] outR, float[] outI)
            {
                fixed (float* a0 = inR, b0 = inI, a1 = outR, b1 = outI, cs = c, sn = s)
                {
                    float* xr = a0, xi = b0, yr = a1, yi = b1; int n = Window, m = 1; // n: 남은 길이, m: 묶음 수
                    foreach (int r in Radix)
                    {
                        if (r == 4) Four(xr, xi, yr, yi, n, m, cs, sn); else Odd(xr, xi, yr, yi, n, m, r, cs, sn);
                        n /= r; m *= r;
                        float* t = xr; xr = yr; yr = t; t = xi; xi = yi; yi = t;
                    }
                    // 5단계라 마지막 결과는 out 쪽에 있어요
                }
            }
        }
    }
}
