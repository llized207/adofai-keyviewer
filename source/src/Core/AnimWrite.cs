// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;

namespace DMNoteKeyViewer.Core
{
    /// <summary>장면들 → 움직이는 이미지 파일. 가장자리까지 또렷한 그림은 GIF, 반투명이 섞인 그림은 (GIF로는 깨져서) 움직이는 PNG.</summary>
    public static class AnimWrite
    {
        /// <summary>비슷한 정도가 아니라 정말 반투명한 곳이 있는지 (GIF는 투명 아니면 불투명뿐이에요).</summary>
        public static bool Soft(byte[] px)
        {
            int n = 0;
            for (int i = 3; i < px.Length; i += 4) if (px[i] > 8 && px[i] < 247 && ++n > 8) return true;
            return false;
        }

        /// <summary>get(i): i번째 장면 (w×h RGBA, 첫 줄이 위. 여러 스레드에서 불러요). 멈추면 null.</summary>
        public static byte[] Encode(int n, Func<int, byte[]> get, int[] delays, int w, int h, Action<float> progress, Func<bool> stop, out string ext)
        {
            int soft = 0; var jobs = new List<Action>();
            for (int i = 0; i < n; i++) { int k = i; jobs.Add(() => { if (soft == 0 && (stop == null || !stop()) && Soft(get(k))) soft = 1; }); }
            Work.Run(jobs);
            ext = soft == 1 ? "png" : "gif";
            return soft == 1 ? Apng.Encode(n, get, delays, w, h, progress, stop) : Gif(n, get, delays, w, h, progress, stop);
        }

        static bool Solid(byte[] p, int i) { return p[i + 3] >= 128; }

        /// <summary>두 장면이 다른 네모 (없으면 null). gif: 반투명은 투명·불투명으로 봐요.</summary>
        internal static int[] Changed(byte[] a, byte[] b, int w, int h, bool gif)
        {
            int x0 = w, y0 = h, x1 = 0, y1 = 0;
            for (int y = 0, i = 0; y < h; y++)
                for (int x = 0; x < w; x++, i += 4)
                {
                    if (Same(a, b, i, gif)) continue;
                    if (x < x0) x0 = x; if (x >= x1) x1 = x + 1; if (y < y0) y0 = y; y1 = y + 1;
                }
            return x1 > x0 ? new[] { x0, y0, x1, y1 } : null;
        }

        static bool Same(byte[] a, byte[] b, int i, bool gif)
        {
            if (gif) { bool sa = a != null && Solid(a, i), sb = Solid(b, i); if (sa != sb) return false; if (!sb) return true; }
            else if (a[i + 3] != b[i + 3]) return false; else if (b[i + 3] == 0) return true;
            return a[i] == b[i] && a[i + 1] == b[i + 1] && a[i + 2] == b[i + 2];
        }

        // ───────────── GIF ─────────────
        public static byte[] Gif(int n, Func<int, byte[]> get, int[] delays, int w, int h, Action<float> progress, Func<bool> stop)
        {
            if (w > 65535 || h > 65535) return null;
            // GIF의 시간은 10ms 단위: 남는 건 다음 장면으로 넘겨서 전체 길이가 안 틀어지게
            var cs = new int[n]; double left = 0;
            for (int i = 0; i < n; i++) { double want = delays[i] / 10.0 + left; cs[i] = Math.Max(2, Math.Min(65535, (int)Math.Round(want))); left = Math.Max(-5, Math.Min(5, want - cs[i])); }
            var body = new byte[n][]; int done = 0; var jobs = new List<Action>();
            for (int i0 = 0; i0 < n; i0++)
            {
                int i = i0;
                jobs.Add(() =>
                {
                    if (stop != null && stop()) return;
                    body[i] = Frame(i > 0 ? get(i - 1) : null, get(i), i + 1 < n ? get(i + 1) : null, w, h, cs[i]);
                    if (progress != null) progress(System.Threading.Interlocked.Increment(ref done) / (float)n);
                });
            }
            Work.Run(jobs);
            if (stop != null && stop()) return null;
            var o = new MemoryStream();
            foreach (char c in "GIF89a") o.WriteByte((byte)c);
            U16(o, w); U16(o, h); o.WriteByte(0x70); o.WriteByte(0); o.WriteByte(0); // 색표는 장면마다 따로
            o.WriteByte(0x21); o.WriteByte(0xFF); o.WriteByte(11); foreach (char c in "NETSCAPE2.0") o.WriteByte((byte)c); // 끝없이 반복
            o.WriteByte(3); o.WriteByte(1); U16(o, 0); o.WriteByte(0);
            foreach (var b in body) o.Write(b, 0, b.Length);
            o.WriteByte(0x3B);
            return o.ToArray();
        }

        static void U16(Stream s, int v) { s.WriteByte((byte)v); s.WriteByte((byte)(v >> 8)); }

        /// <summary>보이던 곳이 다음 장면에서 투명해지는지: GIF는 지우고 새로 그려야 해요.</summary>
        static bool Clears(byte[] a, byte[] b) { for (int i = 0; i < a.Length; i += 4) if (Solid(a, i) && !Solid(b, i)) return true; return false; }

        static byte[] Frame(byte[] prev, byte[] cur, byte[] next, int w, int h, int cs)
        {
            bool wipe = next != null && Clears(cur, next);
            var under = prev == null || Clears(prev, cur) ? null : prev; // 밑에 남아 있는 그림
            var box = wipe ? new[] { 0, 0, w, h } : Changed(under, cur, w, h, true) ?? new[] { 0, 0, 1, 1 }; // 다 지울 때는 지울 자리 = 캔버스 전체
            int bw = box[2] - box[0], bh = box[3] - box[1];
            var idx = new byte[bw * bh]; byte[] pal; int colors, trans;
            Quant.Map(cur, under, w, box, idx, out pal, out colors, out trans);
            int bits = 1; while (1 << bits < colors) bits++;
            var o = new MemoryStream();
            o.WriteByte(0x21); o.WriteByte(0xF9); o.WriteByte(4);
            o.WriteByte((byte)((wipe ? 2 : 1) << 2 | (trans >= 0 ? 1 : 0))); U16(o, cs); o.WriteByte((byte)Math.Max(0, trans)); o.WriteByte(0);
            o.WriteByte(0x2C); U16(o, box[0]); U16(o, box[1]); U16(o, bw); U16(o, bh); o.WriteByte((byte)(0x80 | (bits - 1)));
            o.Write(pal, 0, 3 << bits);
            Lzw(o, idx, Math.Max(2, bits));
            return o.ToArray();
        }

        /// <summary>LZW로 줄여서 255바이트씩 담아요.</summary>
        static void Lzw(Stream o, byte[] px, int min)
        {
            o.WriteByte((byte)min);
            const int Size = 1 << 14; var key = new int[Size]; var val = new short[Size]; // 열린 해시: (앞 코드 << 8 | 다음 색) + 1 → 코드
            int clear = 1 << min, eoi = clear + 1, next = eoi + 1, bits = min + 1; uint buf = 0; int have = 0;
            var blk = new byte[255]; int bn = 0;
            Action<int> put = c =>
            {
                buf |= (uint)c << have; have += bits;
                while (have >= 8) { blk[bn++] = (byte)buf; buf >>= 8; have -= 8; if (bn == 255) { o.WriteByte(255); o.Write(blk, 0, 255); bn = 0; } }
            };
            put(clear);
            int pre = px[0];
            for (int i = 1; i < px.Length; i++)
            {
                int c = px[i], k = (pre << 8 | c) + 1, s = (int)((uint)k * 2654435761u >> 18);
                while (key[s] != 0 && key[s] != k) s = s + 1 & Size - 1;
                if (key[s] == k) { pre = val[s]; continue; }
                put(pre);
                if (next < 4096)
                {
                    key[s] = k; val[s] = (short)next;
                    if (next == 1 << bits && bits < 12) bits++;
                    next++;
                }
                else { put(clear); Array.Clear(key, 0, Size); next = eoi + 1; bits = min + 1; }
                pre = c;
            }
            put(pre);
            if (next == 1 << bits && bits < 12) bits++;
            put(eoi);
            if (have > 0) blk[bn++] = (byte)buf;
            if (bn > 0) { o.WriteByte((byte)bn); o.Write(blk, 0, bn); }
            o.WriteByte(0);
        }
    }

    /// <summary>한 장면의 색을 256개 안으로. 원래 GIF에서 온 색은 거의 다 그대로 들어가요 (색이 넘칠 때만 비슷한 색끼리 묶어요).</summary>
    static class Quant
    {
        sealed class Box { public int A, B; public double Err; public int Axis; public double Cut; }

        /// <summary>cur의 box 안을 색 번호로. under와 같은 곳과 투명한 곳은 투명 번호 (trans, 없으면 -1).</summary>
        public static void Map(byte[] cur, byte[] under, int w, int[] box, byte[] idx, out byte[] pal, out int colors, out int trans)
        {
            int bw = box[2] - box[0], bh = box[3] - box[1]; bool see = false;
            var hit = new bool[bw * bh];
            // 1) 색이 적으면 그대로
            var exact = new Dictionary<int, int>(); int last = -1, lastAt = 0;
            for (int y = 0, k = 0; y < bh; y++)
                for (int x = 0, i = ((box[1] + y) * w + box[0]) * 4; x < bw; x++, k++, i += 4)
                {
                    if (cur[i + 3] < 128 || under != null && under[i + 3] >= 128 && under[i] == cur[i] && under[i + 1] == cur[i + 1] && under[i + 2] == cur[i + 2]) { see = true; continue; }
                    hit[k] = true;
                    if (exact == null) continue;
                    int c = cur[i] << 16 | cur[i + 1] << 8 | cur[i + 2];
                    if (c == last) { idx[k] = (byte)lastAt; continue; }
                    int at;
                    if (!exact.TryGetValue(c, out at)) { if (exact.Count == 256) { exact = null; continue; } exact[c] = at = exact.Count; }
                    last = c; lastAt = at; idx[k] = (byte)at;
                }
            pal = new byte[768];
            if (exact != null && exact.Count + (see ? 1 : 0) <= 256)
            {
                foreach (var e in exact) { pal[e.Value * 3] = (byte)(e.Key >> 16); pal[e.Value * 3 + 1] = (byte)(e.Key >> 8); pal[e.Value * 3 + 2] = (byte)e.Key; }
                trans = see ? exact.Count : -1; colors = Math.Max(2, exact.Count + (see ? 1 : 0));
                if (see) for (int k = 0; k < idx.Length; k++) if (!hit[k]) idx[k] = (byte)trans;
                return;
            }
            // 2) 색마다 6비트씩으로 모아서, 가장 많이 벌어진 묶음부터 둘로 나눠요
            var slot = new int[1 << 18]; var cnt = new List<double>(); var sum = new List<double[]>();
            for (int y = 0, k = 0; y < bh; y++)
                for (int x = 0, i = ((box[1] + y) * w + box[0]) * 4; x < bw; x++, k++, i += 4)
                {
                    if (!hit[k]) continue;
                    int q = cur[i] >> 2 << 12 | cur[i + 1] >> 2 << 6 | cur[i + 2] >> 2, s = slot[q];
                    if (s == 0) { cnt.Add(0); sum.Add(new double[3]); slot[q] = s = cnt.Count; }
                    cnt[s - 1]++; var u = sum[s - 1]; u[0] += cur[i]; u[1] += cur[i + 1]; u[2] += cur[i + 2];
                }
            int n = cnt.Count, want = see ? 255 : 256;
            var p = new float[n * 3]; var wt = new double[n]; var ord = new int[n];
            for (int j = 0; j < n; j++) { ord[j] = j; wt[j] = cnt[j]; for (int a = 0; a < 3; a++) p[j * 3 + a] = (float)(sum[j][a] / cnt[j]); }
            var boxes = new List<Box> { Measure(p, wt, ord, 0, n) };
            while (boxes.Count < want)
            {
                int bi = -1; for (int j = 0; j < boxes.Count; j++) if (boxes[j].B - boxes[j].A > 1 && (bi < 0 || boxes[j].Err > boxes[bi].Err)) bi = j;
                if (bi < 0 || boxes[bi].Err <= 0) break;
                var b = boxes[bi]; int l = b.A, r = b.B - 1;
                while (l <= r) { if (p[ord[l] * 3 + b.Axis] <= b.Cut) l++; else { int t = ord[l]; ord[l] = ord[r]; ord[r--] = t; } }
                if (l == b.A || l == b.B) { b.Err = 0; continue; }
                boxes[bi] = Measure(p, wt, ord, b.A, l); boxes.Add(Measure(p, wt, ord, l, b.B));
            }
            int m = boxes.Count; var cen = new float[m * 3]; var of = new int[n];
            for (int j = 0; j < m; j++) for (int t = boxes[j].A; t < boxes[j].B; t++) of[ord[t]] = j;
            Center(p, wt, of, cen, m);
            // 3) 가장 가까운 색으로 다시 묶어 다듬기
            for (int it = 0, its = n > 12000 ? 1 : 3; it < its; it++) { Nearest(p, n, cen, m, of); Center(p, wt, of, cen, m); }
            Nearest(p, n, cen, m, of);
            for (int j = 0; j < m * 3; j++) pal[j] = (byte)Math.Max(0, Math.Min(255, (int)(cen[j] + 0.5f)));
            trans = see ? m : -1; colors = Math.Max(2, m + (see ? 1 : 0));
            for (int y = 0, k = 0; y < bh; y++)
                for (int x = 0, i = ((box[1] + y) * w + box[0]) * 4; x < bw; x++, k++, i += 4)
                    idx[k] = !hit[k] ? (byte)trans : (byte)of[slot[cur[i] >> 2 << 12 | cur[i + 1] >> 2 << 6 | cur[i + 2] >> 2] - 1];
        }

        static Box Measure(float[] p, double[] wt, int[] ord, int a, int b)
        {
            var r = new Box { A = a, B = b }; double n = 0; var s = new double[3]; var q = new double[3];
            for (int t = a; t < b; t++) { int j = ord[t]; double c = wt[j]; n += c; for (int k = 0; k < 3; k++) { double v = p[j * 3 + k]; s[k] += v * c; q[k] += v * v * c; } }
            double best = -1;
            for (int k = 0; k < 3; k++) { double e = q[k] - s[k] * s[k] / n; r.Err += Math.Max(0, e); if (e > best) { best = e; r.Axis = k; r.Cut = s[k] / n; } }
            if (r.Err < 1e-6 * n) r.Err = 0;
            return r;
        }

        static void Center(float[] p, double[] wt, int[] of, float[] cen, int m)
        {
            var s = new double[m * 3]; var n = new double[m];
            for (int j = 0; j < of.Length; j++) { int c = of[j]; n[c] += wt[j]; for (int k = 0; k < 3; k++) s[c * 3 + k] += p[j * 3 + k] * wt[j]; }
            for (int c = 0; c < m; c++) if (n[c] > 0) for (int k = 0; k < 3; k++) cen[c * 3 + k] = (float)(s[c * 3 + k] / n[c]);
        }

        static unsafe void Nearest(float[] p, int n, float[] cen, int m, int[] of)
        {
            fixed (float* pp = p, cp = cen)
                for (int j = 0; j < n; j++)
                {
                    float r = pp[j * 3], g = pp[j * 3 + 1], b = pp[j * 3 + 2], best = float.MaxValue; int at = 0;
                    // 지금 묶음부터 재면 나머지는 대부분 앞의 두 색에서 걸러져요
                    for (int q = -1; q < m; q++)
                    {
                        int c = q < 0 ? of[j] : q; float* e = cp + c * 3; float d = (e[1] - g) * (e[1] - g);
                        if (d >= best) continue; d += (e[0] - r) * (e[0] - r); if (d >= best) continue; d += (e[2] - b) * (e[2] - b);
                        if (d < best) { best = d; at = c; }
                    }
                    of[j] = at;
                }
        }
    }
}
