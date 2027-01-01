// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026-2027 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Text;

namespace DMNoteKeyViewer.Core
{
    /// <summary>CSS 배경 한 벌: 바탕색 위에 그라데이션·그림 여러 겹 (크기·자리·되풀이까지).</summary>
    public sealed class CssPaint
    {
        sealed class Layer
        {
            public int Kind; // 0 선형, 1 원형, 2 부채꼴, 3 그림
            public Gradient G; public float Cx, Cy, Rx, Ry, From; public bool Loop;
            public CssSvg Svg; public Img Pic; public Canvas Cv; public float Made; public RGBA Cur;
            public float X, Y, W, H; public bool Rx0, Ry0; // 타일 자리·크기, 되풀이
            public PRGBA At(float x, float y)
            {
                float u = x - X, v = y - Y;
                if (Rx0) u -= (float)Math.Floor(u / W) * W; else if (u < 0 || u >= W) return default(PRGBA);
                if (Ry0) v -= (float)Math.Floor(v / H) * H; else if (v < 0 || v >= H) return default(PRGBA);
                float t;
                switch (Kind)
                {
                    case 0: t = Loop ? Raw(u, v) : G.T(u, v, W, H); break;
                    case 1: { float a = (u - Cx) / Rx, b = (v - Cy) / Ry; t = (float)Math.Sqrt(a * a + b * b); break; }
                    case 2: t = (float)(Math.Atan2(u - Cx, Cy - v) / (2 * Math.PI)) - From; t -= (float)Math.Floor(t); break;
                    default: return Cv != null ? Pick(Cv, u * Cv.W / W, v * Cv.H / H) : default(PRGBA);
                }
                if (Loop) { float e = Math.Max(1e-4f, G.Stops[G.Stops.Count - 1].Pos), s = G.Stops[0].Pos, n = Math.Max(1e-4f, e - s); t = s + (t - s) - (float)Math.Floor((t - s) / n) * n; }
                return G.Sample(t);
            }
            float Raw(float x, float y) { double r = G.Angle * Math.PI / 180, s = Math.Sin(r), c = Math.Cos(r), l = Math.Max(1e-4, Math.Abs(W * s) + Math.Abs(H * c)); return (float)(0.5 + ((x - W / 2) * s - (y - H / 2) * c) / l); }
        }

        static PRGBA Pick(Canvas c, float x, float y)
        {
            x -= 0.5f; y -= 0.5f; int i = (int)Math.Floor(x), j = (int)Math.Floor(y); float u = x - i, v = y - j;
            int i0 = Math.Max(0, Math.Min(c.W - 1, i)), i1 = Math.Max(0, Math.Min(c.W - 1, i + 1)), j0 = Math.Max(0, Math.Min(c.H - 1, j)), j1 = Math.Max(0, Math.Min(c.H - 1, j + 1));
            return PRGBA.Lerp(PRGBA.Lerp(c.At(i0, j0), c.At(i1, j0), u), PRGBA.Lerp(c.At(i0, j1), c.At(i1, j1), u), v);
        }

        /// <summary>png 등 풀기 (장면이 넣어 줘요).</summary>
        public static Func<byte[], string, Img> Decode;

        public RGBA Color; readonly List<Layer> layers = new List<Layer>(); float bx, by, bw, bh;
        /// <summary>끝없이 도는 배경 자리가 한 바퀴에 타일 몇 개만큼 가는지 셀 때: 첫 겹의 타일 크기·자리.</summary>
        public float TileW { get { return layers.Count > 0 ? layers[0].W : 0; } } public float TileX { get { return layers.Count > 0 ? layers[0].X : 0; } }
        public float TileH { get { return layers.Count > 0 ? layers[0].H : 0; } } public float TileY { get { return layers.Count > 0 ? layers[0].Y : 0; } }
        public bool Plain { get { return layers.Count == 0; } }
        public bool Empty { get { return layers.Count == 0 && Color.A <= 0; } }

        /// <summary>상자 (x,y,w,h)에 까는 배경. 그림은 layer마다 쉼표로.</summary>
        public static CssPaint Make(RGBA color, string images, string size, string pos, string repeat, float x, float y, float w, float h, float em, RGBA cur)
        {
            var p = new CssPaint { Color = color, bx = x, by = y, bw = w, bh = h };
            List<string> im = CssVal.Split(images ?? "none", ','), sz = CssVal.Split(size ?? "auto", ','), ps = CssVal.Split(pos ?? "0% 0%", ','), rp = CssVal.Split(repeat ?? "repeat", ',');
            for (int i = 0; i < im.Count; i++)
            {
                Layer l; try { l = Read(im[i].Trim(), sz.Count > 0 ? sz[i % sz.Count] : "auto", w, h, em, cur); } catch (Exception) { l = null; }
                if (l == null || l.W <= 0.01f || l.H <= 0.01f) continue;
                Place(ps.Count > 0 ? ps[i % ps.Count] : "0% 0%", w - l.W, h - l.H, em, out l.X, out l.Y);
                string r = rp.Count > 0 ? rp[i % rp.Count].Trim().ToLowerInvariant() : "repeat"; var two = CssVal.Split(r, ' ');
                l.Rx0 = r == "repeat-x" || two.Count > 0 && two[0] != "no-repeat" && two[0] != "repeat-y"; l.Ry0 = r == "repeat-y" || two.Count > 0 && two[two.Count - 1] != "no-repeat" && two[0] != "repeat-x";
                p.layers.Add(l);
            }
            return p;
        }

        /// <summary>자리: 키워드·%·px. 남는 길이(rx, ry)의 %.</summary>
        internal static void Place(string s, float rx, float ry, float em, out float x, out float y)
        {
            var t = CssVal.Split(s.Trim(), ' '); x = rx / 2; y = ry / 2; string h = null, v = null; if (t.Count == 0) { x = y = 0; return; }
            if (t.Count >= 3)
            {
                // 가장자리에서 얼마 (right 10px bottom 5px)
                for (int i = 0; i < t.Count; i++)
                {
                    string e = t[i].ToLowerInvariant(); float o = 0; bool n = i + 1 < t.Count && CssVal.Len(t[i + 1], em, e == "left" || e == "right" ? rx : ry, out o);
                    if (e == "left") x = o; else if (e == "right") x = rx - o; else if (e == "top") y = o; else if (e == "bottom") y = ry - o; if (n) i++;
                }
                return;
            }
            foreach (var w in t) { string l = w.ToLowerInvariant(); if (l == "top" || l == "bottom") v = l; else if (l == "left" || l == "right") h = l; }
            if (v != null && t[0].ToLowerInvariant() == v) { h = h ?? (t.Count > 1 ? t[1] : "center"); } else { h = h ?? t[0]; v = v ?? (t.Count > 1 ? t[1] : "center"); }
            x = Spot(h, rx, em); y = Spot(v, ry, em);
        }
        static float Spot(string s, float room, float em) { s = s.ToLowerInvariant(); return s == "left" || s == "top" ? 0 : s == "right" || s == "bottom" ? room : s == "center" ? room / 2 : CssVal.LenOr(s, em, room, 0); }

        static Layer Read(string s, string size, float bw, float bh, float em, RGBA cur)
        {
            if (s.Length == 0 || s == "none") return null;
            var l = new Layer { Cur = cur }; float iw = 0, ih = 0;
            if (s.StartsWith("url(", StringComparison.OrdinalIgnoreCase))
            {
                l.Kind = 3; if (!Data(s, l)) return null;
                if (l.Svg != null) { iw = l.Svg.W > 0 ? l.Svg.W : l.Svg.Vw; ih = l.Svg.H > 0 ? l.Svg.H : l.Svg.Vh; } else { iw = l.Pic.W; ih = l.Pic.H; }
            }
            var z = CssVal.Split(size.Trim().ToLowerInvariant(), ' '); string a = z.Count > 0 ? z[0] : "auto", b = z.Count > 1 ? z[1] : "auto"; float w, h;
            if (a == "cover" || a == "contain")
            {
                if (iw <= 0) { l.W = bw; l.H = bh; }
                else { float k = a == "cover" ? Math.Max(bw / iw, bh / ih) : Math.Min(bw / iw, bh / ih); l.W = iw * k; l.H = ih * k; }
            }
            else
            {
                bool hw = CssVal.Len(a, em, bw, out w), hh = CssVal.Len(b, em, bh, out h);
                l.W = hw ? w : iw <= 0 ? bw : hh ? h * iw / ih : iw; l.H = hh ? h : ih <= 0 ? bh : hw ? w * ih / iw : ih;
            }
            if (l.Kind == 3) return l;
            int o = s.IndexOf('('); string f = s.Substring(0, o).Trim().ToLowerInvariant().Replace("-webkit-", ""); var args = CssVal.Split(s.Substring(o + 1, s.LastIndexOf(')') - o - 1), ','); if (args.Count < 1) return null;
            if (f.StartsWith("repeating-", StringComparison.Ordinal)) { l.Loop = true; f = f.Substring(10); }
            string head = args[0].Trim(); RGBA c; bool hasHead = !CssVal.Color(CssVal.Split(head, ' ')[0], cur, out c); if (hasHead) args.RemoveAt(0);
            l.G = new Gradient { Angle = 180 }; float span;
            if (f == "linear-gradient")
            {
                float deg; if (hasHead) { string hl = head.ToLowerInvariant(); if (CssVal.Angle(hl, out deg)) l.G.Angle = deg; else l.G.Angle = Side(hl, l.W, l.H); }
                double r = l.G.Angle * Math.PI / 180; span = (float)(Math.Abs(l.W * Math.Sin(r)) + Math.Abs(l.H * Math.Cos(r)));
            }
            else if (f == "radial-gradient")
            {
                l.Kind = 1; string shape = head.ToLowerInvariant(), at = null; if (!hasHead) shape = ""; int q = (" " + shape).IndexOf(" at ", StringComparison.Ordinal); if (q >= 0) { at = (" " + shape).Substring(q + 4); shape = (" " + shape).Substring(0, q).Trim(); }
                float px, py; Place(at ?? "center", l.W, l.H, em, out px, out py); l.Cx = px; l.Cy = py;
                float dx0 = Math.Abs(px), dx1 = Math.Abs(l.W - px), dy0 = Math.Abs(py), dy1 = Math.Abs(l.H - py), nx = Math.Min(dx0, dx1), ny = Math.Min(dy0, dy1), fx = Math.Max(dx0, dx1), fy = Math.Max(dy0, dy1); bool circle = shape.IndexOf("circle", StringComparison.Ordinal) >= 0;
                var lens = new List<float>(); foreach (var t in CssVal.Split(shape, ' ')) { float v; if (CssVal.Len(t, em, lens.Count == 0 ? l.W : l.H, out v)) lens.Add(v); }
                if (lens.Count == 1) { l.Rx = l.Ry = lens[0]; } else if (lens.Count > 1) { l.Rx = lens[0]; l.Ry = lens[1]; }
                else if (shape.IndexOf("closest-side", StringComparison.Ordinal) >= 0) { l.Rx = nx; l.Ry = ny; if (circle) l.Rx = l.Ry = Math.Min(nx, ny); }
                else if (shape.IndexOf("farthest-side", StringComparison.Ordinal) >= 0) { l.Rx = fx; l.Ry = fy; if (circle) l.Rx = l.Ry = Math.Max(fx, fy); }
                else { bool near = shape.IndexOf("closest-corner", StringComparison.Ordinal) >= 0; float gx = near ? nx : fx, gy = near ? ny : fy; if (circle) l.Rx = l.Ry = (float)Math.Sqrt(gx * gx + gy * gy); else { l.Rx = gx * 1.41421356f; l.Ry = gy * 1.41421356f; } }
                l.Rx = Math.Max(0.01f, l.Rx); l.Ry = Math.Max(0.01f, l.Ry); span = l.Rx;
            }
            else if (f == "conic-gradient")
            {
                l.Kind = 2; string hl = hasHead ? " " + head.ToLowerInvariant() : ""; int q = hl.IndexOf(" at ", StringComparison.Ordinal); float px, py, deg; Place(q >= 0 ? hl.Substring(q + 4) : "center", l.W, l.H, em, out px, out py); l.Cx = px; l.Cy = py;
                if (q >= 0) hl = hl.Substring(0, q); int fr = hl.IndexOf("from ", StringComparison.Ordinal); if (fr >= 0 && CssVal.Angle(hl.Substring(fr + 5), out deg)) l.From = deg / 360; span = 360;
            }
            else return null;
            Stops(l.G, args, span, em, cur, l.Kind == 2);
            return l.G.Stops.Count > 0 ? l : null;
        }

        static float Side(string s, float w, float h)
        {
            bool t = s.IndexOf("top", StringComparison.Ordinal) >= 0, b = s.IndexOf("bottom", StringComparison.Ordinal) >= 0, l = s.IndexOf("left", StringComparison.Ordinal) >= 0, r = s.IndexOf("right", StringComparison.Ordinal) >= 0;
            if (!l && !r) return t ? 0 : 180; if (!t && !b) return r ? 90 : 270;
            float a = (float)(Math.Atan2(h, w) * 180 / Math.PI); // 모서리로: 반대쪽 두 모서리가 가운데 색이 되게
            return t ? (r ? a : 360 - a) : r ? 180 - a : 180 + a;
        }

        static void Stops(Gradient g, List<string> args, float span, float em, RGBA cur, bool angle)
        {
            var at = new List<float>(); span = Math.Max(0.01f, span);
            foreach (var s in args)
            {
                var t = CssVal.Split(s.Trim(), ' '); RGBA c; if (t.Count == 0 || !CssVal.Color(t[0], cur, out c)) continue;
                bool any = false;
                for (int i = 1; i < t.Count; i++) { float v; if (angle && CssVal.Angle(t[i], out v) || CssVal.Len(t[i], em, span, out v)) { g.Stops.Add(new GradientStop { Color = c }); at.Add(v / span); any = true; } }
                if (!any) { g.Stops.Add(new GradientStop { Color = c }); at.Add(float.NaN); }
            }
            int n = at.Count; if (n == 0) return;
            if (float.IsNaN(at[0])) at[0] = 0; if (float.IsNaN(at[n - 1])) at[n - 1] = n == 1 ? 0 : 1;
            for (int i = 1; i < n; i++)
            {
                if (float.IsNaN(at[i])) { int j = i; while (float.IsNaN(at[j])) j++; for (int k = i; k < j; k++) at[k] = at[i - 1] + (Math.Max(at[j], at[i - 1]) - at[i - 1]) * (k - i + 1) / (j - i + 1); }
                at[i] = Math.Max(at[i], at[i - 1]);
            }
            for (int i = 0; i < n; i++) { var x = g.Stops[i]; x.Pos = at[i]; g.Stops[i] = x; }
        }

        static bool Data(string s, Layer l)
        {
            string u = s.Substring(4, s.LastIndexOf(')') - 4).Trim(); if (u.Length > 1 && (u[0] == '"' || u[0] == '\'')) u = u.Substring(1, u.Length - 2);
            if (!u.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) return false; // 인터넷·내 컴퓨터 주소는 안 가져와요
            int c = u.IndexOf(','); if (c < 0) return false; string head = u.Substring(5, c - 5).ToLowerInvariant(), body = u.Substring(c + 1);
            bool b64 = head.IndexOf("base64", StringComparison.Ordinal) >= 0, svg = head.IndexOf("svg", StringComparison.Ordinal) >= 0;
            if (b64) { var sb = new StringBuilder(); foreach (char ch in Uri.UnescapeDataString(body)) if (!char.IsWhiteSpace(ch) && ch != '\\') sb.Append(ch); while (sb.Length % 4 != 0) sb.Append('='); body = sb.ToString(); }
            if (svg) { l.Svg = CssSvg.Parse(b64 ? Encoding.UTF8.GetString(Convert.FromBase64String(body)) : Uri.UnescapeDataString(body.Replace("\\\n", "").Replace("\\\"", "\"").Replace("\\'", "'"))); return true; }
            if (!b64 || Decode == null) return false;
            int sl = head.IndexOf('/'), sc = head.IndexOf(';'); l.Pic = Decode(Convert.FromBase64String(body), sl >= 0 ? head.Substring(sl + 1, (sc > sl ? sc : head.Length) - sl - 1) : "png");
            return l.Pic != null && l.Pic.W > 0;
        }

        /// <summary>그림을 보이는 크기로 준비해요 (굽기 직전에 한 번).</summary>
        public void Ready(float scale)
        {
            foreach (var l in layers)
                lock (l)
                {
                    if (l.Kind != 3 || l.Cv != null && l.Made >= scale) continue;
                    int w = Math.Max(1, Math.Min(2048, (int)Math.Ceiling(l.W * scale))), h = Math.Max(1, Math.Min(2048, (int)Math.Ceiling(l.H * scale)));
                    l.Cv = l.Svg != null ? l.Svg.Draw(w, h, l.Cur) : l.Pic.Resample(w, h); l.Made = scale;
                }
        }

        public PRGBA At(float x, float y)
        {
            var c = PRGBA.From(Color); x -= bx; y -= by;
            for (int i = layers.Count - 1; i >= 0; i--) { var t = layers[i].At(x, y); if (t.A <= 0) continue; float k = 1 - t.A; c = new PRGBA(t.R + c.R * k, t.G + c.G * k, t.B + c.B * k, t.A + c.A * k); }
            return c;
        }

        /// <summary>글자에 칠할 그라데이션 (글자 그리는 쪽은 한 방향 그라데이션만 알아요): 가운데 가로줄에서 뽑아요.</summary>
        public Gradient ForText()
        {
            if (layers.Count == 0) return null; var l = layers[0];
            if (l.Kind == 0 && !l.Loop && Math.Abs(l.W - bw) < 0.01f && Math.Abs(l.H - bh) < 0.01f && Math.Abs(l.X) < 0.01f && Math.Abs(l.Y) < 0.01f) return l.G;
            Ready(1); var g = new Gradient { Angle = 90 }; const int N = 16;
            for (int i = 0; i <= N; i++) g.Stops.Add(new GradientStop { Pos = i / (float)N, Color = At(bx + bw * Math.Min(0.999f, i / (float)N), by + bh / 2).ToStraight() });
            return g;
        }

        public RGBA Average()
        {
            float r = 0, g = 0, b = 0, a = 0; for (int i = 0; i < 16; i++) { var p = At(bx + bw * (i % 4 + 0.5f) / 4, by + bh * (i / 4 + 0.5f) / 4); r += p.R; g += p.G; b += p.B; a += p.A; }
            return new PRGBA(r / 16, g / 16, b / 16, a / 16).ToStraight();
        }
    }
}
