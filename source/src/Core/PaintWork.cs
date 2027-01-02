// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026-2027 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace DMNoteKeyViewer.Core
{
    /// <summary>
    /// 키 면을 그림판에서 고친 것을 "바탕은 그대로 두고 고친 것만" 나눠 둔 것.
    /// 보이는 색 = 지금 바탕 × (1 − Cut) + Over. 그래서 그린 뒤에도 배경색·테두리·글자색을 바꿀 수 있고, 지운 곳은 계속 지워져 있어요.
    /// </summary>
    public sealed class PaintWork
    {
        public int W, H;
        public byte[] Cut;   // 픽셀마다 바탕을 얼마나 가렸는지 (0 그대로 ~ 255 다 지움·덮음)
        public byte[] Over;  // 그 위에 얹은 그림 (RGBA)
        public bool Text;    // 글자를 안 건드려서 키가 계속 써요
        public float Base = 1; // 바탕에만 곱하는 투명도 (CSS opacity)
        public bool Follow = true; // 외곽선·그림자가 지운 모양을 따라가는지 (끄면 원래 키 상자대로)
        public const string FollowKey = "paintFollow";
        EmbeddedResource cutRes, overRes;

        public static string Name(bool active) { return active ? "activePaintLook" : "idlePaintLook"; }

        public PaintWork() { }
        public PaintWork(int w, int h) { W = w; H = h; Cut = new byte[w * h]; Over = new byte[w * h * 4]; }

        /// <summary>이 상태의 그림이 바탕과 나뉘어 저장돼 있으면 그것 (그 뒤에 이미지를 다른 걸로 바꿨으면 null).</summary>
        public static PaintWork Of(Dictionary<string, object> raw, bool active, Preset preset)
        {
            object d; if (raw == null || !raw.TryGetValue(Name(active), out d)) return null;
            string rf = J.Str(raw, active ? "activeImage" : "inactiveImage");
            if (string.IsNullOrEmpty(rf) || J.Str(d, "source") != rf || J.Str(raw, KeyPaint.Mark(active)) != rf || J.Str(raw, active && J.Raw(raw, "activeImageMode") != null ? "activeImageMode" : "imageMode") == "overlay") return null;
            var c = preset.ResolveImage(J.Str(d, "cut")); var o = preset.ResolveImage(J.Str(d, "over"));
            return c == null || o == null ? null : new PaintWork { cutRes = c, overRes = o, Text = J.Bool(d, "text", false), Follow = J.Bool(raw, FollowKey, true) };
        }

        /// <summary>그런 그림이 지금 쓰이는지 (이미지는 안 열어요).</summary>
        public static bool Has(object raw, bool active)
        {
            string rf = J.Str(raw, active ? "activeImage" : "inactiveImage"); var d = J.Obj(raw, Name(active));
            return d != null && !string.IsNullOrEmpty(rf) && J.Str(d, "source") == rf && J.Str(raw, KeyPaint.Mark(active)) == rf;
        }

        static readonly ConditionalWeakTable<EmbeddedResource, Img> opened = new ConditionalWeakTable<EmbeddedResource, Img>();
        static Img Open(EmbeddedResource r)
        {
            lock (opened) { Img im; if (opened.TryGetValue(r, out im)) return im; im = Png.Decode(r.Data); if (im != null) opened.Add(r, im); return im; }
        }

        /// <summary>픽셀을 준비해요 (구울 때). 못 읽으면 false.</summary>
        public bool Ready()
        {
            if (Cut != null) return true; if (cutRes == null) return false;
            Img c = Open(cutRes), o = Open(overRes); if (c == null || o == null || c.W != o.W || c.H != o.H) return false;
            var a = new byte[c.W * c.H]; for (int i = 0; i < a.Length; i++) a[i] = c.Rgba[i * 4];
            W = c.W; H = c.H; Over = o.Rgba; Cut = a; return true;
        }

        /// <summary>가린 정도를 PNG로 (흑백, 안 투명).</summary>
        public byte[] CutPng() { var p = new byte[W * H * 4]; for (int i = 0; i < Cut.Length; i++) { p[i * 4] = p[i * 4 + 1] = p[i * 4 + 2] = Cut[i]; p[i * 4 + 3] = 255; } return new PaintDoc(W, H, p).Encode(0, 0, W, H); }
        public byte[] OverPng() { return new PaintDoc(W, H, (byte[])Over.Clone()).Encode(0, 0, W, H); }

        /// <summary>절반쯤만 가려진 데가 얼마나 되는지 (0~1). 바탕을 잘못 짐작해서 나눈 그림을 알아볼 때 써요.</summary>
        public float Hazy() { int n = 0; foreach (byte c in Cut) if (c > 6 && c < 249) n++; return n / (float)Math.Max(1, Cut.Length); }

        /// <summary>완전히 지운 곳이 있는지 (조금이라도 있으면 외곽선·그림자가 그 모양을 따라가요).</summary>
        public bool Holes()
        {
            int n = 0; for (int i = 0; i < Cut.Length; i++) if (255 - Cut[i] + Over[i * 4 + 3] < 128 && ++n > 3) return true;
            return false;
        }

        // ── 나누기·합치기 ── (색은 투명도를 곱한 0~1로 계산해요)
        static void Pre(byte[] p, int i, float[] o) { float a = p[i + 3] / 255f; o[3] = a; a /= 255f; o[0] = p[i] * a; o[1] = p[i + 1] * a; o[2] = p[i + 2] * a; }
        static byte B(float v) { return (byte)Math.Max(0, Math.Min(255, v * 255 + 0.5f)); }
        static void Put(byte[] p, int i, float r, float g, float b, float a) { if (a < 0.002f) { p[i] = p[i + 1] = p[i + 2] = p[i + 3] = 0; return; } p[i] = B(r / a); p[i + 1] = B(g / a); p[i + 2] = B(b / a); p[i + 3] = B(a); }

        /// <summary>
        /// 그리기 전(was)과 뒤(now)를 견줘서 나눠요. 지운 건 바탕만 옅어진 것, 그린 건 가까운 데서 제일 많이 바뀐 색이 섞인 것으로 봐요
        /// (붓·지우개 가장자리에 예전 바탕색이 안 남게). 어떻게 나누든 지금 바탕에서는 now와 똑같이 보여요.
        /// prev: was가 이미 나뉘어 있던 것이면 그것.
        /// </summary>
        public static PaintWork Split(byte[] was, byte[] now, int w, int h, PaintWork prev)
        {
            var r = new PaintWork(w, h); const int R = 2; var keep = new float[w * h]; var add = new float[w * h * 4]; var known = new bool[w * h];
            Work.Rows(h, w * 20, (y0, y1) =>
            {
                float[] a = new float[4], b = new float[4], e = new float[4], d = new float[4], best = new float[4], o = new float[4];
                for (int y = y0; y < y1; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int q = y * w + x, i = q * 4; float m = 1; o[0] = o[1] = o[2] = o[3] = 0;
                        if (was[i + 3] != now[i + 3] || now[i + 3] != 0 && (was[i] != now[i] || was[i + 1] != now[i + 1] || was[i + 2] != now[i + 2]))
                        {
                            Pre(was, i, a); Pre(now, i, b); float k = a[3] > 0 ? b[3] / a[3] : 2; bool erased = k <= 1;
                            for (int j = 0; j < 3 && erased; j++) erased = Math.Abs(b[j] - a[j] * k) <= 0.007f;
                            if (erased) m = k;
                            else if (a[3] <= 0) m = 1 - b[3];
                            else
                            {
                                float top = 0; for (int j = 0; j < 4; j++) d[j] = b[j] - a[j];
                                for (int yy = Math.Max(0, y - R); yy <= Math.Min(h - 1, y + R); yy++)
                                    for (int xx = Math.Max(0, x - R); xx <= Math.Min(w - 1, x + R); xx++)
                                    {
                                        int z = (yy * w + xx) * 4; if (now[z + 3] == 0) continue; // 지운 곳은 색이 아니에요
                                        Pre(now, z, e); float s = 0; for (int j = 0; j < 4; j++) { float v = e[j] - a[j]; s += v * v; }
                                        if (s > top) { top = s; for (int j = 0; j < 4; j++) best[j] = e[j] - a[j]; }
                                    }
                                float t = 1;
                                if (top > 0)
                                {
                                    float dot = 0, off = 0; for (int j = 0; j < 4; j++) dot += d[j] * best[j]; t = Math.Max(0, Math.Min(1, dot / top));
                                    for (int j = 0; j < 4; j++) { float v = d[j] - best[j] * t; off += v * v; }
                                    if (t > 0.93f || off > top * 0.02f) t = 1;
                                }
                                m = 1 - t;
                            }
                            float bad = 0; o[3] = Math.Max(0, b[3] - a[3] * m);
                            for (int j = 0; j < 3; j++) { float v = b[j] - a[j] * m; o[j] = Math.Max(0, Math.Min(o[3], v)); bad = Math.Max(bad, Math.Abs(v - o[j])); }
                            if (bad > 0.012f) { m = 0; for (int j = 0; j < 4; j++) o[j] = b[j]; }
                        }
                        keep[q] = m; add[i] = o[0]; add[i + 1] = o[1]; add[i + 2] = o[2]; add[i + 3] = o[3]; known[q] = was[i + 3] > 2 || now[i + 3] > 2;
                    }
            });
            Spread(keep, add, known, w, h);
            var t4 = new float[4];
            for (int q = 0, i = 0; q < keep.Length; q++, i += 4)
            {
                float m = keep[q]; if (prev != null) { Pre(prev.Over, i, t4); for (int j = 0; j < 4; j++) add[i + j] += t4[j] * m; m *= 1 - prev.Cut[q] / 255f; }
                r.Cut[q] = B(1 - m); Put(r.Over, i, add[i], add[i + 1], add[i + 2], add[i + 3]);
            }
            return r;
        }

        /// <summary>바탕이 원래 투명한 데(그라데이션 끝 등)는 지웠는지 픽셀로는 알 수 없어서, 가까운 데를 따라가요.</summary>
        static void Spread(float[] keep, float[] add, bool[] known, int w, int h)
        {
            var todo = new Queue<int>(); int n = 0; for (int q = 0; q < known.Length; q++) if (known[q]) n++; if (n == 0 || n == known.Length) return;
            for (int q = 0; q < known.Length; q++)
                if (known[q]) { int x = q % w; if (x > 0 && !known[q - 1] || x < w - 1 && !known[q + 1] || q >= w && !known[q - w] || q + w < known.Length && !known[q + w]) todo.Enqueue(q); }
            while (todo.Count > 0)
            {
                int q = todo.Dequeue(), x = q % w; float m = Math.Min(1, keep[q] + add[q * 4 + 3]);
                for (int s = 0; s < 4; s++)
                {
                    if (s == 0 && x == 0 || s == 1 && x == w - 1) continue; int z = s == 0 ? q - 1 : s == 1 ? q + 1 : s == 2 ? q - w : q + w;
                    if (z < 0 || z >= known.Length || known[z]) continue; known[z] = true; keep[z] = m; for (int j = 0; j < 4; j++) add[z * 4 + j] = 0; todo.Enqueue(z);
                }
            }
        }

        /// <summary>그 위에 그림 한 장을 더 얹어요 (위쪽 레이어).</summary>
        public void Lay(byte[] top, float opacity)
        {
            float[] c = new float[4], u = new float[4];
            for (int q = 0, i = 0; q < Cut.Length; q++, i += 4)
            {
                if (top[i + 3] == 0) continue; Pre(top, i, c); Pre(Over, i, u); for (int j = 0; j < 4; j++) c[j] *= opacity; float k = 1 - c[3];
                Cut[q] = B(1 - (1 - Cut[q] / 255f) * k); Put(Over, i, c[0] + u[0] * k, c[1] + u[1] * k, c[2] + u[2] * k, c[3] + u[3] * k);
            }
        }

        /// <summary>바탕 레이어째 옅게 (0이면 바탕이 없는 것).</summary>
        public void Dim(float k) { for (int q = 0, i = 3; q < Cut.Length; q++, i += 4) { Cut[q] = B(1 - (1 - Cut[q] / 255f) * k); Over[i] = B(Over[i] / 255f * k); } }

        public PaintWork Clone() { return new PaintWork { W = W, H = H, Cut = (byte[])Cut.Clone(), Over = (byte[])Over.Clone(), Text = Text }; }

        /// <summary>바탕(face, 같은 크기)에 얹은 그림.</summary>
        public byte[] Join(byte[] face)
        {
            var p = new byte[face.Length]; float[] a = new float[4], o = new float[4];
            for (int q = 0, i = 0; q < Cut.Length; q++, i += 4)
            {
                if (Cut[q] == 0 && Over[i + 3] == 0) { p[i] = face[i]; p[i + 1] = face[i + 1]; p[i + 2] = face[i + 2]; p[i + 3] = face[i + 3]; continue; }
                Pre(face, i, a); Pre(Over, i, o); float m = 1 - Cut[q] / 255f; Put(p, i, a[0] * m + o[0], a[1] * m + o[1], a[2] * m + o[2], Math.Min(1, a[3] * m + o[3]));
            }
            return p;
        }

        // ── 굽기 ──
        /// <summary>캔버스 칸마다 그림의 어느 픽셀들을 얼마나 섞는지 (그림 밖은 끝 픽셀). cov = 칸이 그림에 걸친 비율.</summary>
        sealed class Taps
        {
            public int N; public int[] At; public float[] K, Cov;
            public Taps(int n, float size, int cells, float scale, float pad)
            {
                float f = n / size; N = (int)Math.Ceiling(Math.Max(1, f / scale)) + 1; At = new int[cells * N]; K = new float[cells * N]; Cov = new float[cells];
                for (int i = 0; i < cells; i++)
                {
                    float a = (i / scale - pad) * f, b = ((i + 1) / scale - pad) * f, ca = Math.Max(a, 0), cb = Math.Min(b, n), sum = 0; Cov[i] = Math.Max(0, Math.Min(1, (cb - ca) / (b - a))); if (Cov[i] < 0.002f) { Cov[i] = 0; continue; } if (Cov[i] > 0.998f) Cov[i] = 1;
                    if (b - a >= 1) { int s = (int)Math.Floor(a); for (int j = 0; j < N; j++) { int p = s + j; float k = Math.Max(0, Math.Min(cb, p + 1) - Math.Max(ca, p)); At[i * N + j] = Math.Max(0, Math.Min(n - 1, p)); K[i * N + j] = k; sum += k; } }
                    else { float c = (a + b) / 2 - 0.5f; int s = (int)Math.Floor(c); float t = c - s; At[i * N] = Math.Max(0, Math.Min(n - 1, s)); At[i * N + 1] = Math.Max(0, Math.Min(n - 1, s + 1)); K[i * N] = 1 - t; K[i * N + 1] = t; sum = 1; }
                    for (int j = 0; j < N; j++) K[i * N + j] /= sum;
                }
            }
        }

        /// <summary>바탕을 평소처럼 굽고, 지운 곳을 뚫고, 그린 것을 얹고, 그림자와 추가 외곽선은 남은 모양을 따라 그려요.</summary>
        internal static Baked Bake(FaceStyle f, float w, float h, float scale, Img image, int part)
        {
            var work = f.Work; var g = (FaceStyle)f.Copy(); g.Work = null; if (!work.Ready()) return KeyBaker.Bake(g, w, h, scale, image, part);
            bool holes = work.Follow && work.Holes(), pix = f.Pixel > 0; var sh = part == 2 ? null : f.Shadow; var lines = f.Lines; if (holes) { foreach (var l in lines) if (l.Paint.Grad != null) l.Paint.Grad.T(0, 0, w, h); }
            // 그림자와 외곽선은 지운 곳이 없으면 평소 것 그대로
            Baked under = null, over = null, body = null;
            if (part != 2) { var s = (FaceStyle)g.Copy(); if (holes) s.Shadow = null; under = KeyBaker.Bake(s, w, h, scale, null, 1); }
            if (part != 1)
            {
                var b = (FaceStyle)g.Copy(); b.Lines = new ExtraLine[0]; b.Shadow = null; body = KeyBaker.Bake(b, w, h, scale, image, 2);
                if (pix && !holes && lines.Length > 0) { var t = (FaceStyle)g.Copy(); t.Background = null; t.Border = null; t.Shadow = null; t.Css = null; over = KeyBaker.Bake(t, w, h, scale, null, 2); }
            }
            float pad = 2f / scale; foreach (var b in new[] { under, over, body }) if (b != null) pad = Math.Max(pad, b.PadX);
            if (f.Shadow != null) pad = Math.Max(pad, 2f / scale + Math.Max(Math.Abs(f.Shadow.OffsetX), Math.Abs(f.Shadow.OffsetY)) + f.Shadow.Blur * 1.5f);
            pad = Math.Max(pad, ExtraLine.Reach(lines) + 2f / scale); pad = (float)Math.Ceiling(pad * scale - 0.001f) / scale;
            int cw = (int)Math.Ceiling((w + pad * 2) * scale), ch = (int)Math.Ceiling((h + pad * 2) * scale); var cv = new Canvas(cw, ch); cv.Fine = true;
            var tx = new Taps(work.W, w, cw, scale, pad); var ty = new Taps(work.H, h, ch, scale, pad); var px = work.Over; var cut = work.Cut; int iw = work.W;
            float r = Math.Min(f.Radius, Math.Min(w, h) / 2f); var shape = new float[cw * ch]; bool stroke = part != 1 && lines.Length > 0 && over == null;
            if (under != null) Copy(under, cv, pad);
            var faceCv = part != 1 ? new Canvas(cw, ch) : null; if (body != null) Copy(body, faceCv, pad);
            Work.Rows(ch, cw * 12, (y0, y1) =>
            {
                for (int y = y0; y < y1; y++)
                    for (int x = 0; x < cw; x++)
                    {
                        int q = y * cw + x; float c = 0, a = 0, cr = 0, cg = 0, cb = 0, cov = tx.Cov[x] * ty.Cov[y];
                        if (cov > 0)
                            for (int j = 0; j < ty.N; j++)
                            {
                                float kj = ty.K[y * ty.N + j]; if (kj <= 0) continue; int row = ty.At[y * ty.N + j] * iw;
                                for (int i = 0; i < tx.N; i++)
                                {
                                    float k = kj * tx.K[x * tx.N + i]; if (k <= 0) continue; int s = row + tx.At[x * tx.N + i]; c += cut[s] * k; s *= 4; if (px[s + 3] == 0) continue;
                                    k *= px[s + 3] / 255f; a += k; cr += px[s] * k; cg += px[s + 1] * k; cb += px[s + 2] * k;
                                }
                            }
                        float m = 1 - c / 255f; a *= cov; float e = cov / 255f;
                        float box = Sdf.Cov(Sdf.RoundRect((x + 0.5f) / scale - pad, (y + 0.5f) / scale - pad, 0, 0, w, h, r) * scale); shape[q] = Math.Min(1, box * m + a);
                        if (faceCv == null) continue;
                        m *= work.Base; var p = faceCv.Px; q *= 4; p[q] = p[q] * m + cr * e; p[q + 1] = p[q + 1] * m + cg * e; p[q + 2] = p[q + 2] * m + cb * e; p[q + 3] = Math.Min(1, p[q + 3] * m + a);
                    }
            });
            if (holes && sh != null) Shade(cv, shape, sh, w, h, scale, pad);
            if (faceCv != null)
            {
                float[] dOut = null, dIn = null;
                if (stroke && holes)
                {
                    var inv = new float[shape.Length]; for (int i = 0; i < inv.Length; i++) inv[i] = 1 - shape[i];
                    dOut = DistanceField.Outside(shape, cw, ch, 1, ExtraLine.Reach(lines) * scale + 2); dIn = DistanceField.Outside(inv, cw, ch, 1, ExtraLine.Deep(lines) * scale + 2);
                }
                Work.Rows(ch, cw * 6, (y0, y1) =>
                {
                    for (int y = y0; y < y1; y++)
                        for (int x = 0; x < cw; x++)
                        {
                            var v = faceCv.At(x, y); int i = y * cw + x;
                            if (stroke)
                            {
                                float bx = (x + 0.5f) / scale - pad, by = (y + 0.5f) / scale - pad, k = shape[i], s = holes ? shape[i] >= 1 || dIn[i] > 1.2f && shape[i] > 0 ? -dIn[i] : dOut[i] : 0;
                                foreach (var l in lines)
                                {
                                    float o = holes ? Clamp(l.Out * scale + 0.5f - s) : KeyBaker.LineCov(bx, by, w, h, r, l.Out, scale); if (o <= 0) continue;
                                    float n = holes ? Clamp(-l.Depth * scale + 0.5f - s) : KeyBaker.LineCov(bx, by, w, h, r, -l.Depth, scale);
                                    if (o > n) v = ExtraLine.Lay(v, l.Paint.At(bx, by, w, h), o, n, k);
                                    k = Math.Max(k, o);
                                }
                            }
                            cv.Over(x, y, v, 1);
                        }
                });
                faceCv.Release();
            }
            if (over != null) Copy(over, cv, pad);
            return new Baked { Canvas = cv, Scale = scale, PadX = pad, PadY = pad };
        }

        static float Clamp(float v) { return v < 0 ? 0 : v > 1 ? 1 : v; }

        static void Copy(Baked b, Canvas to, float pad)
        {
            int off = (int)Math.Round((pad - b.PadX) * b.Scale); var c = b.Canvas;
            for (int y = Math.Max(0, -off); y < c.H && y + off < to.H; y++) for (int x = Math.Max(0, -off); x < c.W && x + off < to.W; x++) to.Over(x + off, y + off, c.At(x, y), 1);
            c.Release();
        }

        /// <summary>남은 모양의 그림자. 둘러싸인 구멍 속에는 안 그려요 (지운 곳이 뿌옇게 안 보이게).</summary>
        static void Shade(Canvas cv, float[] shape, ShadowSpec sh, float w, float h, float scale, float pad)
        {
            int cw = cv.W, ch = cv.H, dx = (int)Math.Round(sh.OffsetX * scale), dy = (int)Math.Round(sh.OffsetY * scale); var t = new Canvas(cw, ch);
            for (int y = 0; y < ch; y++) for (int x = 0; x < cw; x++) { int a = x - dx, b = y - dy; if (a >= 0 && b >= 0 && a < cw && b < ch) t.Px[(y * cw + x) * 4 + 3] = shape[b * cw + a]; }
            if (sh.Blur * 0.5f * scale > 0.01f) CssBaker.Blur(t, sh.Blur * 0.5f * scale);
            var open = new bool[cw * ch]; var todo = new Stack<int>();
            Action<int, int> go = (x, y) => { if (x < 0 || y < 0 || x >= cw || y >= ch) return; int i = y * cw + x; if (open[i]) return; open[i] = true; if (shape[i] < 0.5f) todo.Push(i); }; // 모양 가장자리 한 칸까지
            for (int x = 0; x < cw; x++) { go(x, 0); go(x, ch - 1); } for (int y = 0; y < ch; y++) { go(0, y); go(cw - 1, y); }
            while (todo.Count > 0) { int i = todo.Pop(), x = i % cw, y = i / cw; go(x - 1, y); go(x + 1, y); go(x, y - 1); go(x, y + 1); }
            for (int y = 0; y < ch; y++)
                for (int x = 0; x < cw; x++)
                {
                    int i = y * cw + x; float a = t.Px[i * 4 + 3] * (1 - shape[i]); if (!open[i] || a <= 0.001f) continue;
                    cv.Over(x, y, sh.At((x + 0.5f) / scale - pad - sh.OffsetX, (y + 0.5f) / scale - pad - sh.OffsetY, w, h), a);
                }
            t.Release();
        }
    }
}
