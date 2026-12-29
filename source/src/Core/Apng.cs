// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;

namespace DMNoteKeyViewer.Core
{
    /// <summary>
    /// 움직이는 PNG (APNG) 읽기·쓰기. 색을 그대로 담고 반투명도 돼서, 가장자리가 부드러운 장면은 GIF 대신 이걸로 담아요.
    /// 브라우저에서도 움직이는 표준 형식이라 디엠노트로 내보내도 돼요.
    /// </summary>
    static class Apng
    {
        static int BE(byte[] d, int o) { return d[o] << 24 | d[o + 1] << 16 | d[o + 2] << 8 | d[o + 3]; }
        static bool Tag(byte[] d, int o, string t) { return d[o] == t[0] && d[o + 1] == t[1] && d[o + 2] == t[2] && d[o + 3] == t[3]; }

        /// <summary>두 장 이상인 움직이는 PNG인지 (첫 그림 앞에 acTL이 있어요).</summary>
        public static bool Is(byte[] d)
        {
            if (!Png.Is(d)) return false;
            for (int pos = 8; pos + 12 <= d.Length;)
            {
                int len = BE(d, pos);
                if (len < 0 || pos + 12L + len > d.Length || Tag(d, pos + 4, "IDAT")) return false;
                if (Tag(d, pos + 4, "acTL")) return len >= 8 && BE(d, pos + 8) > 1;
                pos += 12 + len;
            }
            return false;
        }

        sealed class Frame { public int W, H, X, Y, Ms, Dispose, Blend; public readonly List<int[]> Data = new List<int[]>(); }

        public static Img Decode(byte[] d, AnimCodec.Limit lim)
        {
            int w = 0, h = 0; byte[] head = null; var frames = new List<Frame>(); Frame cur = null;
            var extra = new MemoryStream(); // 색표처럼 모든 장면이 같이 쓰는 것
            for (int pos = 8; pos + 12 <= d.Length;)
            {
                int len = BE(d, pos), b = pos + 8;
                if (len < 0 || b + (long)len + 4 > d.Length) break; // 잘린 파일: 거기까지만
                if (Tag(d, pos + 4, "IHDR")) { w = BE(d, b); h = BE(d, b + 4); head = new byte[13]; Buffer.BlockCopy(d, b, head, 0, 13); }
                else if (Tag(d, pos + 4, "PLTE") || Tag(d, pos + 4, "tRNS")) extra.Write(d, pos, len + 12);
                else if (Tag(d, pos + 4, "fcTL") && len >= 26)
                {
                    int num = d[b + 20] << 8 | d[b + 21], den = d[b + 22] << 8 | d[b + 23]; if (den == 0) den = 100;
                    cur = new Frame { W = BE(d, b + 4), H = BE(d, b + 8), X = BE(d, b + 12), Y = BE(d, b + 16), Ms = (int)Math.Round(num * 1000.0 / den), Dispose = d[b + 24], Blend = d[b + 25] };
                    if (cur.W <= 0 || cur.H <= 0 || cur.X < 0 || cur.Y < 0 || (long)cur.X + cur.W > w || (long)cur.Y + cur.H > h) return null;
                    frames.Add(cur);
                }
                else if (Tag(d, pos + 4, "IDAT") && cur != null) cur.Data.Add(new[] { b, len });
                else if (Tag(d, pos + 4, "fdAT") && cur != null && len > 4) cur.Data.Add(new[] { b + 4, len - 4 });
                else if (Tag(d, pos + 4, "IEND")) break;
                pos = b + len + 4;
            }
            frames.RemoveAll(f => f.Data.Count == 0);
            if (head == null || w <= 0 || h <= 0 || (long)w * h > 64L * 1024 * 1024 || frames.Count == 0) return null;
            var shared = extra.ToArray();
            var build = new AnimCodec.Builder(w, h, frames.Count, lim);
            var canvas = new uint[w * h]; uint[] prev = null;
            const int Chunk = 16; var pics = new Img[Chunk];
            for (int i = 0; i < frames.Count; i++)
            {
                if (i % Chunk == 0)
                {
                    var jobs = new List<Action>();
                    for (int k = 0; k < Chunk && i + k < frames.Count; k++) { int kk = k; var g = frames[i + k]; pics[kk] = null; jobs.Add(() => pics[kk] = Png.Decode(Single(d, head, shared, g))); }
                    Work.Run(jobs);
                }
                var f = frames[i]; var im = pics[i % Chunk];
                if (f.Dispose == 2) { if (prev == null) prev = new uint[canvas.Length]; Buffer.BlockCopy(canvas, 0, prev, 0, canvas.Length * 4); }
                if (im != null)
                    for (int y = 0; y < f.H; y++)
                        for (int x = 0, s = y * f.W * 4, o = (f.Y + y) * w + f.X; x < f.W; x++, s += 4, o++)
                        {
                            uint c = (uint)(im.Rgba[s + 3] << 24 | im.Rgba[s] << 16 | im.Rgba[s + 1] << 8 | im.Rgba[s + 2]);
                            if (f.Blend == 0 || c >= 0xff000000u) canvas[o] = c;
                            else if (c > 0x00ffffffu) canvas[o] = Over(c, canvas[o]);
                        }
                build.Add(canvas, f.Ms);
                if (f.Dispose == 1) for (int y = 0; y < f.H; y++) Array.Clear(canvas, (f.Y + y) * w + f.X, f.W);
                else if (f.Dispose == 2) { var t = canvas; canvas = prev; prev = t; }
            }
            return build.Build();
        }

        static uint Over(uint s, uint d)
        {
            uint sa = s >> 24, da = d >> 24; if (da == 0) return s;
            uint bk = da * (255 - sa), a = sa * 255 + bk; // 0..65025
            uint r = 0;
            for (int k = 0; k < 24; k += 8) r |= (((s >> k & 255) * sa * 255 + (d >> k & 255) * bk + a / 2) / a) << k;
            return (a + 127) / 255 << 24 | r;
        }

        /// <summary>장면 하나를 보통 PNG 파일로 꾸며요 (압축 내용은 그대로).</summary>
        static byte[] Single(byte[] d, byte[] head, byte[] shared, Frame f)
        {
            var ms = new MemoryStream();
            ms.Write(d, 0, 8);
            var hd = (byte[])head.Clone(); PaintDoc.Put(hd, 0, f.W); PaintDoc.Put(hd, 4, f.H);
            PaintDoc.Chunk(ms, "IHDR", hd, 13); ms.Write(shared, 0, shared.Length);
            foreach (var r in f.Data) { var b = new byte[r[1]]; Buffer.BlockCopy(d, r[0], b, 0, r[1]); PaintDoc.Chunk(ms, "IDAT", b, b.Length); }
            PaintDoc.Chunk(ms, "IEND", hd, 0);
            return ms.ToArray();
        }

        /// <summary>get(i): i번째 장면 (w×h RGBA, 첫 줄이 위).</summary>
        public static byte[] Encode(int n, Func<int, byte[]> get, int[] delays, int w, int h, Action<float> progress, Func<bool> stop)
        {
            var box = new int[n][]; var body = new byte[n][]; int done = 0;
            var jobs = new List<Action>();
            for (int i0 = 0; i0 < n; i0++)
            {
                int i = i0;
                jobs.Add(() =>
                {
                    if (stop != null && stop()) return;
                    var cur = get(i); var b = new[] { 0, 0, w, h };
                    if (i > 0) b = AnimWrite.Changed(get(i - 1), cur, w, h, false) ?? new[] { 0, 0, 1, 1 };
                    box[i] = b; body[i] = Idat(new PaintDoc(w, h, cur).Encode(b[0], b[1], b[2], b[3]));
                    if (progress != null) progress(System.Threading.Interlocked.Increment(ref done) / (float)n);
                });
            }
            Work.Run(jobs);
            if (stop != null && stop()) return null;
            var ms = new MemoryStream();
            ms.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, 0, 8);
            var hd = new byte[13]; PaintDoc.Put(hd, 0, w); PaintDoc.Put(hd, 4, h); hd[8] = 8; hd[9] = 6;
            PaintDoc.Chunk(ms, "IHDR", hd, 13);
            var ac = new byte[8]; PaintDoc.Put(ac, 0, n); PaintDoc.Chunk(ms, "acTL", ac, 8);
            int seq = 0;
            for (int i = 0; i < n; i++)
            {
                var b = box[i]; var fc = new byte[26]; int ms1 = Math.Max(1, Math.Min(65535, delays[i]));
                PaintDoc.Put(fc, 0, seq++); PaintDoc.Put(fc, 4, b[2] - b[0]); PaintDoc.Put(fc, 8, b[3] - b[1]); PaintDoc.Put(fc, 12, b[0]); PaintDoc.Put(fc, 16, b[1]);
                fc[20] = (byte)(ms1 >> 8); fc[21] = (byte)ms1; fc[22] = 1000 >> 8; fc[23] = 1000 & 255; // dispose 0 (그대로 두기), blend 0 (덮어쓰기)
                PaintDoc.Chunk(ms, "fcTL", fc, 26);
                if (i == 0) { PaintDoc.Chunk(ms, "IDAT", body[i], body[i].Length); continue; }
                var fd = new byte[body[i].Length + 4]; PaintDoc.Put(fd, 0, seq++); Buffer.BlockCopy(body[i], 0, fd, 4, body[i].Length);
                PaintDoc.Chunk(ms, "fdAT", fd, fd.Length);
            }
            PaintDoc.Chunk(ms, "IEND", hd, 0);
            return ms.ToArray();
        }

        static byte[] Idat(byte[] png)
        {
            for (int pos = 8; pos + 12 <= png.Length;)
            {
                int len = BE(png, pos);
                if (Tag(png, pos + 4, "IDAT")) { var r = new byte[len]; Buffer.BlockCopy(png, pos + 8, r, 0, len); return r; }
                pos += 12 + len;
            }
            return new byte[0];
        }
    }
}
