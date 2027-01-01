// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026-2027 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace DMNoteKeyViewer.Core
{
    /// <summary>CSS 안에 들어 있는 작은 SVG 그림 (아이콘 정도: path·rect·circle·ellipse·polygon·line, 단색 채움과 선).</summary>
    public sealed class CssSvg
    {
        struct P { public float X, Y; public P(float x, float y) { X = x; Y = y; } }
        sealed class Shape { public List<List<P>> Polys = new List<List<P>>(); public bool EvenOdd, Cur; public RGBA Color; public float Alpha = 1; }
        sealed class State { public float[] M; public string Fill = "black", Stroke = "none", Rule = "nonzero", Color; public float Sw = 1, Alpha = 1; }

        readonly List<Shape> shapes = new List<Shape>();
        /// <summary>그림 크기 (0 = 안 적힘)와 보이는 범위.</summary>
        public float W, H, Vx, Vy, Vw, Vh; public bool Stretch;

        static readonly Regex TagRx = new Regex(@"<(/?)([A-Za-z][\w:]*)((?:[^>""']|""[^""]*""|'[^']*')*?)(/?)>", RegexOptions.Compiled);
        static readonly Regex AttrRx = new Regex(@"([\w:-]+)\s*=\s*(?:""([^""]*)""|'([^']*)')", RegexOptions.Compiled);

        public static CssSvg Parse(string s)
        {
            var g = new CssSvg(); var stack = new Stack<State>(); var st = new State { M = new float[] { 1, 0, 0, 1, 0, 0 } }; int skip = 0;
            foreach (Match m in TagRx.Matches(s))
            {
                string tag = m.Groups[2].Value; int c = tag.IndexOf(':'); if (c >= 0) tag = tag.Substring(c + 1); bool close = m.Groups[1].Length > 0, self = m.Groups[4].Length > 0;
                bool hidden = tag == "defs" || tag == "clipPath" || tag == "mask" || tag == "symbol" || tag == "pattern" || tag == "linearGradient" || tag == "radialGradient" || tag == "metadata" || tag == "title" || tag == "style";
                if (hidden) { if (!self) skip += close ? -1 : 1; continue; }
                if (skip > 0) continue;
                if (close) { if (stack.Count > 0) st = stack.Pop(); continue; }
                var a = new Dictionary<string, string>(); foreach (Match q in AttrRx.Matches(m.Groups[3].Value)) a[q.Groups[1].Value] = q.Groups[2].Success ? q.Groups[2].Value : q.Groups[3].Value;
                string style; if (a.TryGetValue("style", out style)) foreach (var d in style.Split(';')) { int k = d.IndexOf(':'); if (k > 0) a[d.Substring(0, k).Trim()] = d.Substring(k + 1).Trim(); }
                var old = st; st = Next(st, a);
                if (tag == "svg")
                {
                    string v; float f;
                    if (a.TryGetValue("width", out v) && !v.EndsWith("%", StringComparison.Ordinal) && CssVal.Len(v, 16, 0, out f)) g.W = f;
                    if (a.TryGetValue("height", out v) && !v.EndsWith("%", StringComparison.Ordinal) && CssVal.Len(v, 16, 0, out f)) g.H = f;
                    if (a.TryGetValue("viewBox", out v)) { var n = Nums(v); if (n.Count == 4) { g.Vx = n[0]; g.Vy = n[1]; g.Vw = n[2]; g.Vh = n[3]; } }
                    if (a.TryGetValue("preserveAspectRatio", out v)) g.Stretch = v.Trim() == "none";
                }
                else g.Draw(tag, a, st);
                if (self) st = old; else stack.Push(old);
            }
            if (g.Vw <= 0 || g.Vh <= 0) { g.Vw = g.W > 0 ? g.W : 300; g.Vh = g.H > 0 ? g.H : 150; }
            return g;
        }

        static State Next(State p, Dictionary<string, string> a)
        {
            var s = new State { M = p.M, Fill = p.Fill, Stroke = p.Stroke, Rule = p.Rule, Sw = p.Sw, Alpha = p.Alpha, Color = p.Color }; string v; float f;
            if (a.TryGetValue("fill", out v)) s.Fill = v.Trim(); if (a.TryGetValue("stroke", out v)) s.Stroke = v.Trim(); if (a.TryGetValue("fill-rule", out v)) s.Rule = v.Trim();
            if (a.TryGetValue("stroke-width", out v) && CssVal.Len(v, 16, 0, out f)) s.Sw = f;
            if (a.TryGetValue("opacity", out v) && CssVal.Num(v, out f)) s.Alpha *= Css.Clamp01(f);
            if (a.TryGetValue("transform", out v)) foreach (Match m in Regex.Matches(v, @"(\w+)\s*\(([^)]*)\)")) s.M = Mul(s.M, Mat(m.Groups[1].Value, Nums(m.Groups[2].Value)));
            return s;
        }

        static float[] Mat(string f, List<float> n)
        {
            Func<int, float, float> g = (i, d) => i < n.Count ? n[i] : d;
            switch (f)
            {
                case "translate": return new[] { 1, 0, 0, 1, g(0, 0), g(1, 0) };
                case "scale": return new[] { g(0, 1), 0, 0, g(1, g(0, 1)), 0, 0 };
                case "matrix": return n.Count == 6 ? n.ToArray() : new float[] { 1, 0, 0, 1, 0, 0 };
                case "rotate": { double r = g(0, 0) * Math.PI / 180; float c = (float)Math.Cos(r), s = (float)Math.Sin(r), x = g(1, 0), y = g(2, 0); return new[] { c, s, -s, c, x - c * x + s * y, y - s * x - c * y }; }
            }
            return new float[] { 1, 0, 0, 1, 0, 0 };
        }

        internal static float[] Mul(float[] a, float[] b) { return new[] { a[0] * b[0] + a[2] * b[1], a[1] * b[0] + a[3] * b[1], a[0] * b[2] + a[2] * b[3], a[1] * b[2] + a[3] * b[3], a[0] * b[4] + a[2] * b[5] + a[4], a[1] * b[4] + a[3] * b[5] + a[5] }; }

        static List<float> Nums(string s) { var l = new List<float>(); foreach (Match m in Regex.Matches(s, @"[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?")) { float f; if (CssVal.Num(m.Value, out f)) l.Add(f); } return l; }

        void Draw(string tag, Dictionary<string, string> a, State st)
        {
            Func<string, float, float> n = (k, d) => { string v; return a.TryGetValue(k, out v) ? CssVal.LenOr(v, 16, 100, d) : d; }; string t;
            var subs = new List<List<P>>(); var open = new List<bool>();
            switch (tag)
            {
                case "path": if (a.TryGetValue("d", out t)) Path(t, subs, open); break;
                case "rect":
                    {
                        float x = n("x", 0), y = n("y", 0), w = n("width", 0), h = n("height", 0), rx = n("rx", n("ry", 0)), ry = n("ry", rx); rx = Math.Min(rx, w / 2); ry = Math.Min(ry, h / 2); if (w <= 0 || h <= 0) break;
                        var l = new List<P>();
                        if (rx <= 0) l.AddRange(new[] { new P(x, y), new P(x + w, y), new P(x + w, y + h), new P(x, y + h) });
                        else for (int q = 0; q < 4; q++) for (int i = 0; i <= 10; i++) { double r = (q * 90 - 180 + i * 9) * Math.PI / 180; l.Add(new P((q == 0 || q == 3 ? x + rx : x + w - rx) + rx * (float)Math.Cos(r), (q < 2 ? y + ry : y + h - ry) + ry * (float)Math.Sin(r))); }
                        subs.Add(l); open.Add(false); break;
                    }
                case "circle": case "ellipse":
                    {
                        float cx = n("cx", 0), cy = n("cy", 0), rx = tag == "circle" ? n("r", 0) : n("rx", 0), ry = tag == "circle" ? rx : n("ry", 0); if (rx <= 0 || ry <= 0) break;
                        var l = new List<P>(); for (int i = 0; i < 72; i++) { double r = i * Math.PI / 36; l.Add(new P(cx + rx * (float)Math.Cos(r), cy + ry * (float)Math.Sin(r))); }
                        subs.Add(l); open.Add(false); break;
                    }
                case "polygon": case "polyline": if (a.TryGetValue("points", out t)) { var v = Nums(t); var l = new List<P>(); for (int i = 0; i + 1 < v.Count; i += 2) l.Add(new P(v[i], v[i + 1])); subs.Add(l); open.Add(tag == "polyline"); } break;
                case "line": subs.Add(new List<P> { new P(n("x1", 0), n("y1", 0)), new P(n("x2", 0), n("y2", 0)) }); open.Add(true); break;
                default: return;
            }
            if (subs.Count == 0) return;
            float fo = a.ContainsKey("fill-opacity") ? n("fill-opacity", 1) : 1, so = a.ContainsKey("stroke-opacity") ? n("stroke-opacity", 1) : 1;
            if (tag != "line") Put(subs, st, st.Fill, fo, st.Rule == "evenodd");
            if (st.Stroke != "none" && st.Sw > 0) Put(Outline(subs, open, st.Sw / 2), st, st.Stroke, so, false);
        }

        void Put(List<List<P>> subs, State st, string color, float alpha, bool evenodd)
        {
            RGBA c; if (color == "none") return; bool cur = color.Equals("currentColor", StringComparison.OrdinalIgnoreCase);
            if (!CssVal.Color(color, RGBA.White, out c)) c = new RGBA(0, 0, 0, 1);
            var s = new Shape { Color = c, Cur = cur, Alpha = st.Alpha * alpha, EvenOdd = evenodd }; var m = st.M;
            foreach (var l in subs) { var o = new List<P>(l.Count); foreach (var p in l) o.Add(new P(m[0] * p.X + m[2] * p.Y + m[4], m[1] * p.X + m[3] * p.Y + m[5])); s.Polys.Add(o); }
            shapes.Add(s);
        }

        /// <summ>선: 마디마다 네모, 꺾이는 곳마다 동그라미 (둥근 끝).</summary>
        static List<List<P>> Outline(List<List<P>> subs, List<bool> open, float r)
        {
            var o = new List<List<P>>();
            for (int k = 0; k < subs.Count; k++)
            {
                var l = subs[k];
                for (int i = 0; i < l.Count; i++)
                {
                    var dot = new List<P>(); for (int q = 0; q < 16; q++) { double a = q * Math.PI / 8; dot.Add(new P(l[i].X + r * (float)Math.Cos(a), l[i].Y + r * (float)Math.Sin(a))); } o.Add(dot);
                    if (i + 1 >= l.Count && open[k]) continue;
                    P p = l[i], e = l[(i + 1) % l.Count]; float dx = e.X - p.X, dy = e.Y - p.Y, len = (float)Math.Sqrt(dx * dx + dy * dy); if (len < 1e-5f) continue;
                    float nx = -dy / len * r, ny = dx / len * r; o.Add(new List<P> { new P(p.X - nx, p.Y - ny), new P(e.X - nx, e.Y - ny), new P(e.X + nx, e.Y + ny), new P(p.X + nx, p.Y + ny) });
                }
            }
            return o;
        }

        static void Path(string d, List<List<P>> subs, List<bool> open)
        {
            List<P> cur = null; P at = new P(0, 0), start = at, ctl = at; char last = ' ';
            foreach (Match m in Regex.Matches(d, @"([MmLlHhVvCcSsQqTtAaZz])([^MmLlHhVvCcSsQqTtAaZz]*)"))
            {
                char c = m.Groups[1].Value[0], u = char.ToUpperInvariant(c); bool rel = char.IsLower(c);
                var n = u == 'A' ? ArcNums(m.Groups[2].Value) : Nums(m.Groups[2].Value); int i = 0;
                if (u == 'Z') { if (open.Count > 0) open[open.Count - 1] = false; at = start; cur = null; last = 'Z'; continue; }
                int need = u == 'H' || u == 'V' ? 1 : u == 'C' ? 6 : u == 'S' || u == 'Q' ? 4 : u == 'A' ? 7 : 2;
                while (i + need <= n.Count)
                {
                    float ox = rel ? at.X : 0, oy = rel ? at.Y : 0;
                    if (u == 'M' && i == 0) { at = start = new P(ox + n[0], oy + n[1]); cur = new List<P> { at }; subs.Add(cur); open.Add(true); i += 2; last = 'M'; continue; }
                    if (cur == null) { start = at; cur = new List<P> { at }; subs.Add(cur); open.Add(true); }
                    P e = at, a = at, b = at;
                    switch (u)
                    {
                        case 'H': e = new P(ox + n[i], at.Y); cur.Add(e); break;
                        case 'V': e = new P(at.X, oy + n[i]); cur.Add(e); break;
                        case 'C': a = new P(ox + n[i], oy + n[i + 1]); b = new P(ox + n[i + 2], oy + n[i + 3]); e = new P(ox + n[i + 4], oy + n[i + 5]); Cubic(cur, at, a, b, e); ctl = b; break;
                        case 'S': a = last == 'C' || last == 'S' ? new P(2 * at.X - ctl.X, 2 * at.Y - ctl.Y) : at; b = new P(ox + n[i], oy + n[i + 1]); e = new P(ox + n[i + 2], oy + n[i + 3]); Cubic(cur, at, a, b, e); ctl = b; break;
                        case 'Q': case 'T':
                            if (u == 'Q') { a = new P(ox + n[i], oy + n[i + 1]); e = new P(ox + n[i + 2], oy + n[i + 3]); } else { a = last == 'Q' || last == 'T' ? new P(2 * at.X - ctl.X, 2 * at.Y - ctl.Y) : at; e = new P(ox + n[i], oy + n[i + 1]); }
                            Cubic(cur, at, new P(at.X + (a.X - at.X) * 2 / 3, at.Y + (a.Y - at.Y) * 2 / 3), new P(e.X + (a.X - e.X) * 2 / 3, e.Y + (a.Y - e.Y) * 2 / 3), e); ctl = a; break;
                        case 'A': e = new P(ox + n[i + 5], oy + n[i + 6]); Arc(cur, at, e, n[i], n[i + 1], n[i + 2], n[i + 3] != 0, n[i + 4] != 0); break;
                        default: e = new P(ox + n[i], oy + n[i + 1]); cur.Add(e); break;
                    }
                    at = e; last = u; i += need;
                }
            }
        }

        /// <summary>호(A)는 깃발 0·1을 붙여 쓰기도 해요 ("a1 1 0 01.5.5").</summary>
        static List<float> ArcNums(string s)
        {
            var l = new List<float>(); int i = 0; var rx = new Regex(@"\G[\s,]*([-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?)"); var flag = new Regex(@"\G[\s,]*([01])");
            while (i < s.Length) { int k = l.Count % 7; var m = (k == 3 || k == 4 ? flag : rx).Match(s, i); if (!m.Success) break; float f; CssVal.Num(m.Groups[1].Value, out f); l.Add(f); i = m.Index + m.Length; }
            return l;
        }

        static void Cubic(List<P> l, P p, P a, P b, P e) { const int N = 14; for (int i = 1; i <= N; i++) { float t = i / (float)N, u = 1 - t, x = u * u * u, y = 3 * u * u * t, z = 3 * u * t * t, w = t * t * t; l.Add(new P(x * p.X + y * a.X + z * b.X + w * e.X, x * p.Y + y * a.Y + z * b.Y + w * e.Y)); } }

        static void Arc(List<P> l, P p, P e, float rx, float ry, float rot, bool large, bool sweep)
        {
            rx = Math.Abs(rx); ry = Math.Abs(ry); if (rx < 1e-6f || ry < 1e-6f) { l.Add(e); return; }
            double f = rot * Math.PI / 180, c = Math.Cos(f), s = Math.Sin(f), dx = (p.X - e.X) / 2, dy = (p.Y - e.Y) / 2, x = c * dx + s * dy, y = -s * dx + c * dy, k = x * x / (rx * rx) + y * y / (ry * ry), Rx = rx, Ry = ry;
            if (k > 1) { Rx *= Math.Sqrt(k); Ry *= Math.Sqrt(k); }
            double q = Math.Max(0, (Rx * Rx * Ry * Ry - Rx * Rx * y * y - Ry * Ry * x * x) / Math.Max(1e-12, Rx * Rx * y * y + Ry * Ry * x * x)), g = (large == sweep ? -1 : 1) * Math.Sqrt(q), cx = g * Rx * y / Ry, cy = -g * Ry * x / Rx;
            double mx = c * cx - s * cy + (p.X + e.X) / 2, my = s * cx + c * cy + (p.Y + e.Y) / 2, t0 = Math.Atan2((y - cy) / Ry, (x - cx) / Rx), t1 = Math.Atan2((-y - cy) / Ry, (-x - cx) / Rx), dt = t1 - t0;
            if (sweep && dt < 0) dt += 2 * Math.PI; else if (!sweep && dt > 0) dt -= 2 * Math.PI;
            int N = Math.Max(4, (int)(Math.Abs(dt) * 10)); for (int i = 1; i <= N; i++) { double t = t0 + dt * i / N, a = Rx * Math.Cos(t), b = Ry * Math.Sin(t); l.Add(i == N ? e : new P((float)(c * a - s * b + mx), (float)(s * a + c * b + my))); }
        }

        /// <summary>w×h 픽셀로 그려요.</summary>
        public Canvas Draw(int w, int h, RGBA cur)
        {
            var cv = new Canvas(w, h); float sx = w / Vw, sy = h / Vh, ox, oy; if (!Stretch) sx = sy = Math.Min(sx, sy);
            ox = (w - Vw * sx) / 2 - Vx * sx; oy = (h - Vh * sy) / 2 - Vy * sy; const int Sub = 5; var cov = new float[w + 1]; var hits = new List<KeyValuePair<float, int>>();
            foreach (var s in shapes)
            {
                var col = PRGBA.From(s.Cur ? cur : s.Color).Scale(s.Alpha);
                for (int y = 0; y < h; y++)
                {
                    Array.Clear(cov, 0, cov.Length); bool any = false;
                    for (int k = 0; k < Sub; k++)
                    {
                        float yy = y + (k + 0.5f) / Sub; hits.Clear();
                        foreach (var l in s.Polys)
                            for (int i = 0; i < l.Count; i++)
                            {
                                P a = l[i], b = l[(i + 1) % l.Count]; float y0 = a.Y * sy + oy, y1 = b.Y * sy + oy; if (y0 <= yy == y1 <= yy) continue;
                                float x0 = a.X * sx + ox, x1 = b.X * sx + ox; hits.Add(new KeyValuePair<float, int>(x0 + (yy - y0) * (x1 - x0) / (y1 - y0), y1 > y0 ? 1 : -1));
                            }
                        if (hits.Count < 2) continue;
                        hits.Sort((p, q) => p.Key.CompareTo(q.Key)); int wind = 0;
                        for (int i = 0; i + 1 < hits.Count; i++) { wind += s.EvenOdd ? 1 : hits[i].Value; if (s.EvenOdd ? (wind & 1) == 1 : wind != 0) { Span(cov, hits[i].Key, hits[i + 1].Key, w); any = true; } }
                    }
                    if (any) for (int x = 0; x < w; x++) if (cov[x] > 0) cv.Over(x, y, col, Math.Min(1, cov[x] / Sub));
                }
            }
            return cv;
        }

        static void Span(float[] cov, float a, float b, int w)
        {
            a = Math.Max(0, a); b = Math.Min(w, b); if (b <= a) return; int i = (int)a, j = (int)b;
            if (i == j) { cov[i] += b - a; return; }
            cov[i] += i + 1 - a; for (int x = i + 1; x < j; x++) cov[x] += 1; if (j < w) cov[j] += b - j;
        }
    }
}
