// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026-2027 라이즈 llized
// 이 파일은 DM Note (Copyright (C) 2024 DM NOTE, GPL-3.0-only, https://github.com/DmNote-App/DmNote, 커밋 98d4568)의
// global.css · useKeyElementStyles.ts · KeyElementContent · CountDisplay에 있는 값의 순서(사용자 CSS → --key-* 변수 → 속성 패널 값)를
// C#으로 옮긴 거예요. 수정: 2027-01-02, 라이즈 llized. 자세한 건 NOTICE.md
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;

namespace DMNoteKeyViewer.Core
{
    /// <summary>CSS box-shadow 하나.</summary>
    public sealed class CssShadow
    {
        public float X, Y, Blur, Spread; public bool Inset; public RGBA Color;

        public static List<CssShadow> Parse(string s, float em, RGBA cur)
        {
            var l = new List<CssShadow>(); if (s == null || s.Trim() == "none") return l;
            foreach (var one in CssVal.Split(s, ','))
            {
                var n = new List<float>(); var sh = new CssShadow { Color = cur }; float v; RGBA c;
                foreach (var t in CssVal.Split(one, ' ')) if (t.Equals("inset", StringComparison.OrdinalIgnoreCase)) sh.Inset = true; else if (CssVal.Len(t, em, 0, out v)) n.Add(v); else if (CssVal.Color(t, cur, out c)) sh.Color = c;
                if (n.Count < 2) continue;
                sh.X = n[0]; sh.Y = n[1]; if (n.Count > 2) sh.Blur = Math.Max(0, n[2]); if (n.Count > 3) sh.Spread = n[3];
                l.Add(sh);
            }
            return l;
        }
    }

    /// <summary>::before / ::after로 키 위에 얹는 상자.</summary>
    public sealed class CssBox
    {
        public float X, Y, W, H, Radius, Border, Opacity = 1, Blur; public RGBA BorderColor; public CssPaint Fill, Mask; public List<CssShadow> Shadows = new List<CssShadow>();
        /// <summary>가운데 기준 변환 (a b c d e f), 없으면 null.</summary>
        public float[] Mat; public int Z; public bool Clip;
    }

    /// <summary>CSS 덕분에 키 면에 더 붙는 것.</summary>
    public sealed class CssLook
    {
        public List<CssShadow> Shadows = new List<CssShadow>(); public List<CssBox> Boxes = new List<CssBox>(); public float ImageZ;
        /// <summary>끝없이 도는 애니메이션: 한 바퀴(초)와 그 순간의 면. 0이면 안 움직여요.</summary>
        public double Loop; public Func<double, FaceStyle> At;
        public bool Draws { get { return Shadows.Count > 0 || Boxes.Count > 0; } }
    }

    /// <summary>요소 하나의 가상 구조 (DM Note와 같은 모양).</summary>
    sealed class CssTree
    {
        public CssNode Root, Key, Before, After, Label, Counter;

        static CssNode Body() { var h = CssNode.Make("html", "", "id", ""); h.Add(CssNode.Make("body", "")); return h; }

        static readonly string[] InlineKey = { "background-color", "border-radius", "border-width", "border-style", "border-color", "color", "font-size", "font-weight", "font-style", "text-decoration-line", "box-shadow" };

        public static CssTree Make(CssSheet css, KeyElement k, bool active)
        {
            var r = k.Raw; string cls = J.Str(r, "className", ""); bool inline = J.Bool(r, "useInlineStyles", false); string st = active ? "active" : "inactive";
            var t = new CssTree(); t.Root = Body(); var body = t.Root.Kids[0]; var app = body.Add(CssNode.Make("div", "", "id", "root"));
            string img = J.Str(r, active && !string.IsNullOrEmpty(J.Str(r, "activeImage")) ? "activeImage" : "inactiveImage"); bool has = !string.IsNullOrEmpty(img);
            if (k.CssKind == "knob") { var wrap = app.Add(CssNode.Make("div", "absolute " + cls)); t.Key = wrap.Add(CssNode.Make("div", "", "data-knob-element", "true", "data-knob-state", st)); }
            else if (k.CssKind == "graph") t.Key = app.Add(CssNode.Make("div", "absolute " + cls, "data-state", "inactive", "data-graph-element", "true"));
            else t.Key = app.Add(CssNode.Make("div", "absolute " + cls, "data-state", st, "data-key-element", "true", "data-key-image", has ? "true" : null, "data-key-image-mode", has ? J.Str(r, "imageMode", "replace") : null));
            if (inline)
            {
                t.Key.Inline = new HashSet<string>(InlineKey);
                if (J.Raw(r, active ? "activeBackgroundGradient" : "backgroundGradient") != null) t.Key.Inline.Add("background-image");
                if (!string.IsNullOrEmpty(J.Str(r, "fontFamily"))) t.Key.Inline.Add("font-family");
            }
            if (k.CssKind == null)
            {
                if (has) t.Key.Add(CssNode.Make("img", "", "data-key-image-layer", "true"));
                var c = J.Obj(r, "counter"); bool on = J.Bool(c, "enabled", true), outside = J.Str(c, "placement", "inside") == "outside";
                if (on && !outside)
                {
                    string al = J.Str(c, "align", "bottom"); bool first = al == "left" || al == "top"; var box = t.Key.Add(CssNode.Make("div", "flex w-full h-full items-center pointer-events-none select-none" + (al == "left" || al == "right" ? "" : " flex-col")));
                    var cn = CssNode.Make("span", "counter", "data-counter-state", st); if (first) box.Add(cn);
                    t.Label = box.Add(CssNode.Make("span", "text-safe-inline font-bold pointer-events-none select-none leading-normal", "data-key-label", "true")); if (!first) box.Add(cn); t.Counter = cn;
                }
                else
                {
                    t.Label = t.Key.Add(CssNode.Make("div", "flex items-center justify-center h-full font-bold")).Add(CssNode.Make("span", "text-safe-inline", "data-key-label", "true"));
                    if (on) t.Counter = app.Add(CssNode.Make("div", "pointer-events-none " + cls)).Add(CssNode.Make("span", "counter", "data-counter-state", st));
                }
            }
            t.Before = t.Key.Add(new CssNode { Pseudo = "before" }); t.After = t.Key.Add(new CssNode { Pseudo = "after" });
            foreach (var n in new[] { t.Root, body, app }) css.Style(n);
            foreach (var n in app.Kids) Deep(css, n);
            css.Style(t.Before); css.Style(t.After);
            return t;
        }

        static void Deep(CssSheet css, CssNode n) { css.Style(n); foreach (var c in n.Kids) Deep(css, c); }
    }

    /// <summary>CSS를 키 모양·글자·카운터 값에 얹어요.</summary>
    public static class CssFace
    {
        static bool Inl(KeyElement k) { return J.Bool(k.Raw, "useInlineStyles", false); }
        static string V(CssNode n, string p, double t) { return CssSheet.Get(n, p, t, true); }

        static float FontSize(CssTree t, CssNode n, float own, double at)
        {
            // em은 부모 글자 크기 기준: 키까지만 거슬러 가요 (그 위는 16px)
            if (n == null) return 16; float up = n == t.Key ? 16 : n == t.Label || n == t.Counter || n.Parent == t.Key ? FontSize(t, t.Key, own, at) : 16;
            string s = V(n, "font-size", at); if (s == null || s == "inherit") return n == t.Key ? (own > 0 ? own : 16) : up;
            return Size(s, up);
        }
        static float Size(string s, float up)
        {
            switch (s.ToLowerInvariant()) { case "xx-small": return 9; case "x-small": return 10; case "small": return 13; case "medium": return 16; case "large": return 18; case "x-large": return 24; case "xx-large": return 32; case "smaller": return up / 1.2f; case "larger": return up * 1.2f; }
            return Math.Max(0, CssVal.LenOr(s, up, up, up));
        }

        static float Opac(CssNode n, double t) { string s = V(n, "opacity", t); float v; if (s == null) return 1; return CssVal.Len(s, 1, 1, out v) ? Css.Clamp01(v) : 1; }

        static int Radial(string s, float w, float h, float em, out float r)
        {
            r = 0; if (s == null) return 0; var p = CssVal.Split(s.Replace("/", " / "), ' '); if (p.Count == 0) return 0;
            return CssVal.Len(p[0], em, Math.Min(w, h), out r) ? 1 : 0;
        }

        static bool Edge(CssNode n, string shorthand, float em, RGBA cur, double t, out float w, out RGBA c)
        {
            w = 0; c = cur; string bw = V(n, "border-width", t), bs = V(n, "border-style", t), bc = V(n, "border-color", t);
            if (bw == null && bs == null && shorthand == null) return false;
            if (shorthand != null) { bw = bw ?? CssVal.Long("border", "border-width", shorthand); bs = bs ?? CssVal.Long("border", "border-style", shorthand); bc = bc ?? CssVal.Long("border", "border-color", shorthand); }
            if (bs == null || bs == "none" || bs == "hidden") return true;
            string first = bw == null ? "3px" : CssVal.Split(bw, ' ')[0]; w = first == "thin" ? 1 : first == "medium" ? 3 : first == "thick" ? 5 : CssVal.LenOr(first, em, 0, 0);
            if (bc != null && CssVal.Split(bc, ' ').Count > 0) { RGBA x; if (CssVal.Color(bc, cur, out x) || CssVal.Color(CssVal.Split(bc, ' ')[0], cur, out x)) c = x; }
            return true;
        }

        static RGBA TextColor(CssTree t, bool inline, RGBA panel, double at)
        {
            RGBA c; string s = V(t.Key, "color", at); if (s != null && s != "inherit" && CssVal.Color(s, panel, out c)) return c;
            if (!inline && (s = CssSheet.Var(t.Key, "--key-text-color")) != null && CssVal.Color(s, panel, out c)) return c;
            return panel;
        }

        public static void Apply(FaceStyle f, KeyElement k, bool active)
        {
            var bare = (FaceStyle)f.Copy(); var tree = CssTree.Make(k.Css, k, active);
            Put(f, k, tree, active, 0);
            if (k.CssKind == null && f.TextGradient != null && tree.Label != null)
            {
                // 글자에 흐르는 그라데이션: 한 바퀴를 나눠 두고 시간에 맞춰 골라 써요
                double tl = LoopOf(k, tree.Label);
                if (tl > 0) { int n = (int)Math.Max(2, Math.Min(60, Math.Ceiling(tl / 0.05))); f.TextLoop = tl; f.TextFrames = new Gradient[n]; f.TextAt = t => { var g = (FaceStyle)bare.Copy(); Put(g, k, tree, active, t); return g.TextGradient; }; }
            }
            double loop = LoopOf(k, tree.Key, tree.Before, tree.After); if (loop <= 0) return;
            if (f.Css == null) f.Css = new CssLook();
            f.Css.Loop = loop; f.Css.At = t => { var g = (FaceStyle)bare.Copy(); Put(g, k, tree, active, t); return g; };
        }

        /// <summary>면이 끝없이 움직이면 한 바퀴의 길이 (초), 아니면 0.</summary>
        static double LoopOf(KeyElement k, params CssNode[] nodes)
        {
            double top = 0;
            foreach (var n in nodes)
            {
                var l = CssSheet.Anims(n); if (l == null || n.Pseudo != null && !Shown(n)) continue;
                foreach (var a in l)
                {
                    if (!a.Infinite || a.Period <= 0) continue;
                    // 정말 그림이 바뀌는 것만 (!important에 막힌 애니메이션은 안 움직여요)
                    bool moves = false, onlyPos = true; double p = a.Period;
                    foreach (var fr in a.Frames) foreach (var d in fr.Decls) { string v0 = V(n, d.Name, a.Delay + p * 0.13), v1 = V(n, d.Name, a.Delay + p * 0.41); if (v0 == v1) continue; moves = true; if (d.Name != "background-position") onlyPos = false; }
                    if (!moves) continue;
                    if (onlyPos && !a.Alternate)
                    {
                        // 배경만 흐르는 무지개: 타일 n장만큼 가면 n번 같은 그림이라 한 번만 만들어요
                        float em = 16, w = k.W, h = k.H; CssPaint p0 = Fill(n, em, RGBA.White, 0, 0, w, h, a.Delay), p1 = Fill(n, em, RGBA.White, 0, 0, w, h, a.Delay + p * 0.999999);
                        double nx = p0.TileW > 0 ? Math.Abs(p1.TileX - p0.TileX) / p0.TileW : 0, ny = p0.TileH > 0 ? Math.Abs(p1.TileY - p0.TileY) / p0.TileH : 0; double m = ny < 0.01 ? nx : nx < 0.01 ? ny : 0;
                        if (a.Ease != null && a.Ease.Eval(0.25f) == 0.25f && m > 1.5 && Math.Abs(m - Math.Round(m)) < 0.02) p /= Math.Round(m);
                    }
                    top = Math.Max(top, p);
                }
            }
            return top;
        }

        static bool Shown(CssNode n) { string c = CssSheet.Get(n, "content"), pos = CssSheet.Get(n, "position"); return c != null && c != "none" && c != "normal" && (pos == "absolute" || pos == "fixed") && CssSheet.Get(n, "display") != "none"; }

        static CssPaint Fill(CssNode n, float em, RGBA cur, float x, float y, float w, float h, double t)
        {
            RGBA c; string bc = V(n, "background-color", t); if (bc == null || !CssVal.Color(bc, cur, out c)) c = RGBA.Transparent;
            return CssPaint.Make(c, V(n, "background-image", t), V(n, "background-size", t), V(n, "background-position", t), V(n, "background-repeat", t), x, y, w, h, em, cur);
        }

        static void Put(FaceStyle f, KeyElement k, CssTree tr, bool active, double t)
        {
            var n = tr.Key; bool inline = Inl(k); string kind = k.CssKind == "knob" ? "--knob-" : k.CssKind == "graph" ? "--graph-" : "--key-"; Func<string, string> var = s => inline ? null : CssSheet.Var(n, kind + s);
            float w = k.W, h = k.H, em = FontSize(tr, n, J.Num(k.Raw, active && J.Raw(k.Raw, "activeFontSize") != null ? "activeFontSize" : "fontSize", 16), t); bool key = k.CssKind == null; RGBA cur = TextColor(tr, inline, f.TextColor, t);
            string vis = V(n, "visibility", t); if (V(n, "display", t) == "none" || vis == "hidden" || vis == "collapse") f.Invisible = true;
            f.Opacity = Opac(n, t); f.Fade = Transition(n);

            // 테두리
            float bw; RGBA bc; if (Edge(n, var("border"), em, cur, t, out bw, out bc)) { f.BorderWidth = bw; f.Border = bw > 0 ? Paint.Of(bc) : null; }
            float r; string rs = V(n, "border-radius", t) ?? var("radius"); if (Radial(rs, w, h, em, out r) == 1) f.Radius = Math.Max(0, r);
            bw = f.Border != null ? Math.Min(f.BorderWidth, Math.Min(w, h) / 2) : 0; float iw = w - bw * 2, ih = h - bw * 2;

            // 배경
            string col = V(n, "background-color", t), im = V(n, "background-image", t), vb = var("bg"), vi = key ? var("bg-image") : null; bool clipText = V(n, "background-clip", t) == "text";
            if (col != null || im != null || vb != null || vi != null)
            {
                var old = f.Background; RGBA c = old != null && old.Grad == null ? old.Solid : RGBA.Transparent;
                if (col != null) { if (!CssVal.Color(col, cur, out c)) c = RGBA.Transparent; } else if (vb != null && !CssVal.Color(key ? vb : CssVal.Long("background", "background-color", vb), cur, out c)) c = RGBA.Transparent;
                string img = im ?? vi ?? (vb != null ? CssVal.Long("background", "background-image", vb) : null);
                var p = CssPaint.Make(c, img, V(n, "background-size", t), V(n, "background-position", t), V(n, "background-repeat", t), bw, bw, iw, ih, em, cur);
                if (img == null && old != null && old.Grad != null && p.Color.A <= 0) { } // 배경색만 비운 것: 패널 그라데이션은 그대로
                else f.Background = clipText || p.Empty ? null : p.Plain ? Paint.Of(p.Color) : new Paint { Solid = p.Average(), Layered = p };
            }

            // 그림자
            string sh = V(n, "box-shadow", t) ?? (active ? var("active-shadow") ?? var("shadow") : var("shadow"));
            CssLook look = null;
            if (sh != null)
            {
                var l = CssShadow.Parse(sh, em, cur); f.Shadow = null;
                if (l.Count == 1 && !l[0].Inset && l[0].Spread == 0) f.Shadow = new ShadowSpec { OffsetX = l[0].X, OffsetY = l[0].Y, Blur = l[0].Blur, Color = l[0].Color };
                else if (l.Count > 0) { look = new CssLook(); look.Shadows = l; }
            }
            // ::before / ::after
            string contain = V(n, "contain", t), over = V(n, "overflow", t); var decl = n.Won.ContainsKey("contain") && n.Won["contain"].Important; bool clip = !(decl && contain == "none" && over == "visible");
            foreach (var q in new[] { tr.Before, tr.After }) { var b = Box(q, em, cur, bw, iw, ih, t); if (b != null) { b.Clip = clip; (look ?? (look = new CssLook())).Boxes.Add(b); } }
            if (look != null) { look.Boxes.Sort((a, b) => a.Z != b.Z ? a.Z.CompareTo(b.Z) : 0); f.Css = look; }

            if (!key) { RGBA g; string gc = CssSheet.Var(n, kind + (k.CssKind == "knob" ? "indicator" : "color")); if (!inline && gc != null && CssVal.Color(gc, cur, out g)) f.Accent = g; return; }
            string fit = var("image-fit"); if (fit != null && f.Image != null) f.ImageFit = fit;
            f.OffX = CssVal.LenOr(CssSheet.Var(n, "--key-offset-x"), em, w, 0); f.OffY = CssVal.LenOr(CssSheet.Var(n, "--key-offset-y"), em, h, 0);

            // 글자색: 라벨에 적은 것 → --key-text-color → 키에 적은 color → 패널 값
            var lb = tr.Label; RGBA lc; string vc = CssSheet.Var(lb, "--key-text-color"), own = V(lb, "color", t); bool set = false;
            Gradient grad = f.TextGradient; RGBA tc = f.TextColor;
            if (own != null && own != "inherit" && CssVal.Color(own, cur, out lc)) { tc = lc; set = true; grad = lc.A < 0.01f ? grad : null; }
            else if (vc != null && CssVal.Color(vc, cur, out lc)) { tc = lc; grad = null; set = true; }
            else if (V(n, "color", t) != null && f.TextGradient == null) { tc = cur; set = true; }
            string tf = CssSheet.Inherit(lb, "text-fill-color", n, t); if (tf != null && tf != "inherit" && CssVal.Color(tf, tc, out lc)) { tc = lc; set = true; if (lc.A > 0.01f) grad = null; }
            if (tc.A < 0.01f || clipText)
            {
                // 투명한 글자 뒤로 비치는 그라데이션 글자
                string li = V(lb, "background-image", t) ?? CssSheet.Var(lb, "--key-text-image"); var at = li != null ? lb : clipText ? n : null; if (at == n) li = im;
                if (li != null && li != "none")
                {
                    float len = Math.Max(1, (KeyStyle.ResolveText(k).Text ?? "").Length) * em * 0.62f; Func<string, string, string> q = (a, b) => V(at, a, t) ?? CssSheet.Var(at, b);
                    var p = CssPaint.Make(RGBA.Transparent, li, q("background-size", "--key-text-size"), q("background-position", "--key-text-position"), q("background-repeat", "--key-text-repeat"), 0, 0, Math.Min(w, len), em * 1.2f, em, cur);
                    var g = p.ForText(); if (g != null) { grad = g; tc = g.Average(); set = true; }
                }
                else if (set) grad = null;
            }
            f.TextGradient = grad; f.TextColor = tc;
        }

        /// <summary>transition에서 키 색이 바뀌는 시간 (초).</summary>
        static float Transition(CssNode n)
        {
            double top = 0; string p = CssSheet.Get(n, "transition-property"), d = CssSheet.Get(n, "transition-duration"), s = CssSheet.Get(n, "transition");
            Func<string, bool> mine = x => x == "all" || x.StartsWith("background", StringComparison.Ordinal) || x == "box-shadow" || x == "color" || x == "border-color" || x == "opacity";
            if (s != null)
                foreach (var one in CssVal.Split(s, ','))
                {
                    string prop = "all"; double sec = -1;
                    foreach (var w in CssVal.Split(one, ' ')) { string l = w.ToLowerInvariant(); float q; if (l.EndsWith("s", StringComparison.Ordinal) && CssVal.Num(l.TrimEnd('s', 'm'), out q)) { if (sec < 0) sec = CssVal.Time(l); } else if (l == "none" || mine(l) || l == "transform" || l == "filter" || l.IndexOf('-') > 0 && l.IndexOf('(') < 0 && !l.StartsWith("ease", StringComparison.Ordinal) && !l.StartsWith("step", StringComparison.Ordinal)) prop = l; }
                    if (mine(prop)) top = Math.Max(top, sec);
                }
            else if (d != null)
            {
                var ps = CssVal.Split(p ?? "all", ','); var ds = CssVal.Split(d, ',');
                for (int i = 0; i < ps.Count && ds.Count > 0; i++) if (mine(ps[i].Trim().ToLowerInvariant())) top = Math.Max(top, CssVal.Time(ds[i % ds.Count]));
            }
            return (float)Math.Min(5, top);
        }

        static CssBox Box(CssNode q, float em, RGBA up, float bw, float cw, float ch, double t)
        {
            if (!Shown(q) || cw <= 0 || ch <= 0) return null;
            RGBA cur; string cs = V(q, "color", t); if (cs == null || !CssVal.Color(cs, up, out cur)) cur = up; string fs = V(q, "font-size", t); if (fs != null) em = Size(fs, em);
            string vis = V(q, "visibility", t); if (vis == "hidden") return null;
            float l, r, tp, bt, w, h; bool hl = CssVal.Len(V(q, "left", t), em, cw, out l), hr = CssVal.Len(V(q, "right", t), em, cw, out r), ht = CssVal.Len(V(q, "top", t), em, ch, out tp), hb = CssVal.Len(V(q, "bottom", t), em, ch, out bt);
            bool hw = CssVal.Len(V(q, "width", t), em, cw, out w), hh = CssVal.Len(V(q, "height", t), em, ch, out h);
            float eb; RGBA ec; Edge(q, null, em, cur, t, out eb, out ec);
            // 안쪽 여백은 빈 상자에서는 크기를 키우기만 해요. box-sizing은 DM Note처럼 border-box
            if (!hw) w = hl && hr ? cw - l - r : eb * 2; if (!hh) h = ht && hb ? ch - tp - bt : eb * 2;
            if (w <= 0.05f || h <= 0.05f) return null;
            var b = new CssBox { W = w, H = h, X = bw + (hl ? l : hr ? cw - r - w : 0), Y = bw + (ht ? tp : hb ? ch - bt - h : 0), Border = Math.Min(eb, Math.Min(w, h) / 2), BorderColor = ec, Opacity = Opac(q, t) };
            float rad; if (Radial(V(q, "border-radius", t), w, h, em, out rad) == 1) b.Radius = Math.Max(0, rad);
            b.Fill = Fill(q, em, cur, b.X + b.Border, b.Y + b.Border, w - b.Border * 2, h - b.Border * 2, t); b.Shadows = CssShadow.Parse(V(q, "box-shadow", t), em, cur);
            string mi = V(q, "mask-image", t); if (mi != null && mi != "none") { b.Mask = CssPaint.Make(RGBA.Transparent, mi, V(q, "mask-size", t), V(q, "mask-position", t), V(q, "mask-repeat", t), b.X, b.Y, w, h, em, cur); if (b.Mask.Empty) b.Mask = null; }
            string fl = V(q, "filter", t); if (fl != null) foreach (var x in CssVal.Split(fl, ' ')) { if (x.StartsWith("blur(", StringComparison.Ordinal)) b.Blur = CssVal.LenOr(x.Substring(5).TrimEnd(')'), em, 0, 0); else if (x.StartsWith("opacity(", StringComparison.Ordinal)) b.Opacity *= Css.Clamp01(CssVal.LenOr(x.Substring(8).TrimEnd(')'), 1, 1, 1)); }
            string z = V(q, "z-index", t); float zi; b.Z = z != null && CssVal.Num(z, out zi) ? (int)zi : 0; b.Mat = Transform(V(q, "transform", t), w, h, em);
            return b;
        }

        /// <summary>transform → 행렬 (없으면 null). %는 자기 크기 기준.</summary>
        internal static float[] Transform(string s, float w, float h, float em)
        {
            if (s == null || s == "none") return null; var m = new float[] { 1, 0, 0, 1, 0, 0 };
            foreach (var f in CssVal.Split(s, ' '))
            {
                int o = f.IndexOf('('); if (o < 0) continue; string n = f.Substring(0, o).ToLowerInvariant(); var a = CssVal.Split(f.Substring(o + 1).TrimEnd(')', ' ') + (f.EndsWith("))", StringComparison.Ordinal) ? ")" : ""), ',');
                Func<int, float, float, float> g = (i, pct, d) => i < a.Count ? CssVal.LenOr(a[i], em, pct, d) : d; float deg = 0; float[] x = null;
                if (n == "translate" || n == "translate3d") x = new[] { 1, 0, 0, 1, g(0, w, 0), g(1, h, 0) }; else if (n == "translatex") x = new[] { 1, 0, 0, 1, g(0, w, 0), 0 }; else if (n == "translatey") x = new[] { 1, 0, 0, 1, 0, g(0, h, 0) };
                else if (n == "scale" || n == "scale3d") x = new[] { g(0, 1, 1), 0, 0, g(1, 1, g(0, 1, 1)), 0, 0 }; else if (n == "scalex") x = new[] { g(0, 1, 1), 0, 0, 1, 0, 0 }; else if (n == "scaley") x = new[] { 1, 0, 0, g(0, 1, 1), 0, 0 };
                else if ((n == "rotate" || n == "rotatez") && a.Count > 0 && CssVal.Angle(a[0], out deg)) { float c = (float)Math.Cos(deg * Math.PI / 180), q = (float)Math.Sin(deg * Math.PI / 180); x = new[] { c, q, -q, c, 0, 0 }; }
                else if (n.StartsWith("skew", StringComparison.Ordinal) && a.Count > 0 && CssVal.Angle(a[0], out deg)) { float v = (float)Math.Tan(deg * Math.PI / 180); x = n == "skewy" ? new[] { 1, v, 0, 1, 0, 0 } : new[] { 1, 0, v, 1, 0, 0 }; }
                else if (n == "matrix" && a.Count == 6) x = new[] { g(0, 1, 1), g(1, 1, 0), g(2, 1, 0), g(3, 1, 1), g(4, 1, 0), g(5, 1, 0) };
                if (x != null) m = CssSvg.Mul(m, x);
            }
            return m;
        }

        static int Weight(string s, int def)
        {
            if (s == null) return def; float v; s = s.ToLowerInvariant();
            return s == "normal" ? 400 : s == "bold" ? 700 : s == "bolder" ? 700 : s == "lighter" ? 300 : CssVal.Num(s, out v) ? (int)Math.Max(1, Math.Min(1000, v)) : def;
        }

        /// <summary>글자 그림자 여러 개를 이어요 (먼저 적은 것이 맨 위 = 맨 나중에 그리게).</summary>
        static ShadowSpec TextShadow(string s, float em, RGBA cur)
        {
            ShadowSpec first = null; foreach (var x in CssShadow.Parse(s, em, cur)) if (x.Color.A > 0) first = new ShadowSpec { OffsetX = x.X, OffsetY = x.Y, Blur = x.Blur, Color = x.Color, Next = first };
            return first;
        }

        static LineSpec Stroke(CssNode n, CssNode stop, float em, RGBA cur, double t, out bool set)
        {
            string w = CssSheet.Inherit(n, "text-stroke-width", stop, t), c = CssSheet.Inherit(n, "text-stroke-color", stop, t); set = w != null; float v = CssVal.LenOr(w, em, 0, 0) / 2; RGBA col; if (c == null || !CssVal.Color(c, cur, out col)) col = cur; // 선의 절반은 글자 안쪽이에요
            return v > 0 && col.A > 0 ? new LineSpec { Width = Math.Min(LineSpec.MaxWidth, v), Color = col } : null;
        }

        static string Case(string s, string how) { return s == null || how == null ? s : how == "uppercase" ? s.ToUpperInvariant() : how == "lowercase" ? s.ToLowerInvariant() : s; }

        public static void Apply(TextStyle s, KeyElement k, bool active)
        {
            var t = CssTree.Make(k.Css, k, active); var n = t.Label; if (n == null) return; bool sp; string v;
            float em = s.FontSize = FontSize(t, n, s.FontSize, 0); s.Weight = Weight(CssSheet.Inherit(n, "font-weight", t.Key, 0), s.Weight);
            if ((v = CssSheet.Inherit(n, "font-style", t.Key, 0)) != null) s.Italic = v != "normal"; if ((v = CssSheet.Inherit(n, "font-family", t.Key, 0)) != null) s.FontFamily = v;
            var cur = TextColor(t, Inl(k), RGBA.White, 0); if ((v = CssSheet.Inherit(n, "text-shadow", null, 0)) != null) s.Shadow = TextShadow(v, em, cur);
            var l = Stroke(n, null, em, cur, 0, out sp); if (sp) s.Line = l;
            s.Text = Case(s.Text, CssSheet.Inherit(n, "text-transform", null, 0)); s.Opacity = Opac(n, 0) * (n.Parent != t.Key ? Opac(n.Parent, 0) : 1);
            string vis = CssSheet.Inherit(n, "visibility", null, 0); if (V(n, "display", 0) == "none" || n.Parent != t.Key && V(n.Parent, "display", 0) == "none" || vis == "hidden" || em < 0.5f) s.Opacity = 0;
        }

        /// <summary>카운터 숫자. 안 쓰면 그대로.</summary>
        public static CounterSettings Apply(CounterSettings c, KeyElement k, bool active)
        {
            if (c == null || !c.Enabled) return c; var t = CssTree.Make(k.Css, k, active); var n = t.Counter; if (n == null) return c; c = c.Copy(); string v; bool sp;
            bool inline = Inl(k); if (inline) { n.Inline = new HashSet<string> { "font-size", "font-weight", "font-style", "text-decoration-line" }; if (c.FontFamily != null) n.Inline.Add("font-family"); k.Css.Style(n); }
            var stop = J.Str(J.Raw(k.Raw, "counter"), "placement", "inside") == "outside" ? n.Parent : t.Key;
            float up = stop == t.Key ? FontSize(t, t.Key, J.Num(k.Raw, "fontSize", 16), 0) : 16; if ((v = V(n, "font-size", 0)) != null && v != "inherit") c.FontSize = Size(v, up); float em = c.FontSize;
            if ((v = V(n, "font-weight", 0)) != null && v != "inherit") { c.Weight = Weight(v, 500); c.Bold = c.Weight >= 600; }
            if ((v = V(n, "font-style", 0)) != null) c.Italic = v != "normal"; if ((v = V(n, "font-family", 0) ?? (c.FontFamily == null && stop == t.Key ? CssSheet.Inherit(n, "font-family", stop, 0) : null)) != null && v != "inherit") c.FontFamily = v;
            RGBA fill = active ? c.FillActive : c.FillIdle, x; string own = V(n, "color", 0), vc = CssSheet.Var(n, "--counter-color");
            if (own != null && CssVal.Color(own, fill, out x)) fill = x; else if (vc != null && CssVal.Color(vc, fill, out x)) fill = x; RGBA cur = fill;
            string tf = V(n, "text-fill-color", 0) ?? CssSheet.Var(n, "--counter-text-fill-color") ?? vc; if (tf != null && CssVal.Color(tf, fill, out x)) fill = x;
            string bi = V(n, "background-image", 0) ?? CssSheet.Var(n, "--counter-fill-image"), bc = V(n, "background-clip", 0) ?? CssSheet.Var(n, "--counter-fill-clip");
            if (fill.A < 0.01f && bi != null && bi != "none" && bc == "text")
            {
                var p = CssPaint.Make(RGBA.Transparent, bi, V(n, "background-size", 0) ?? CssSheet.Var(n, "--counter-fill-size"), V(n, "background-position", 0) ?? CssSheet.Var(n, "--counter-fill-position"), V(n, "background-repeat", 0) ?? CssSheet.Var(n, "--counter-fill-repeat"), 0, 0, em * 1.3f, em * 1.2f, em, cur);
                c.Grad = p.ForText(); if (c.Grad != null) fill = c.Grad.Average();
            }
            c.FillIdle = c.FillActive = fill;
            if ((v = CssSheet.Inherit(n, "text-shadow", null, 0)) != null) c.Shadow = TextShadow(v, em, cur);
            var l = Stroke(n, null, em, cur, 0, out sp); if (sp) c.Line = l;
            c.Opacity = Opac(n, 0); string vis = CssSheet.Inherit(n, "visibility", null, 0); if (V(n, "display", 0) == "none" || vis == "hidden") c.Opacity = 0;
            if (n.Anims != null) { var at = n; c.Live = s => new CssLive { M = Transform(CssSheet.Get(at, "transform", s, false), em, em, em), Opacity = CssSheet.Get(at, "opacity", s, false) != null ? CssVal.LenOr(CssSheet.Get(at, "opacity", s, false), 1, 1, 1) : 1 }; }
            return c;
        }
    }

    /// <summary>카운터 숫자에 걸린 애니메이션의 이 순간 값 (옮기기·키우기·투명도).</summary>
    public struct CssLive { public float[] M; public float Opacity; }

    /// <summary>CSS로 생긴 그림자·상자까지 넣어서 키 면을 구워요.</summary>
    static class CssBaker
    {
        public static Baked Bake(FaceStyle f, float w, float h, float scale, Img image, int part)
        {
            var css = f.Css; var g = (FaceStyle)f.Copy(); g.Css = null; var body = KeyBaker.Bake(g, w, h, scale, image, part); if (body == null) return null;
            float pad = body.PadX;
            foreach (var s in css.Shadows) if (!s.Inset) pad = Math.Max(pad, Math.Max(Math.Abs(s.X), Math.Abs(s.Y)) + s.Blur * 1.5f + Math.Max(0, s.Spread) + 2 / scale);
            float bw = f.Border != null ? Math.Min(f.BorderWidth, Math.Min(w, h) / 2) : 0;
            foreach (var b in css.Boxes)
            {
                if (b.Clip) continue; float x0, y0, x1, y1; Bounds(b, out x0, out y0, out x1, out y1); pad = Math.Max(pad, Math.Min(400, Math.Max(Math.Max(-x0, -y0), Math.Max(x1 - w, y1 - h)) + 2 / scale));
            }
            pad = (float)Math.Ceiling(pad * scale - 0.001f) / scale; int cw = (int)Math.Ceiling((w + pad * 2) * scale), ch = (int)Math.Ceiling((h + pad * 2) * scale), off = (int)Math.Round((pad - body.PadX) * scale);
            var cv = new Canvas(cw, ch); cv.Fine = body.Canvas.Fine; float r = Math.Min(f.Radius, Math.Min(w, h) / 2);
            if (part != 2) Outer(cv, css.Shadows, 0, 0, w, h, r, scale, pad);
            var bc = body.Canvas; for (int y = 0; y < bc.H; y++) { int yy = y + off; if (yy < 0 || yy >= ch) continue; for (int x = 0; x < bc.W; x++) { int xx = x + off; if (xx >= 0 && xx < cw) cv.Over(xx, yy, bc.At(x, y), 1); } } bc.Release();
            if (part != 1)
            {
                Inner(cv, css.Shadows, bw, bw, w - bw * 2, h - bw * 2, Math.Max(0, r - bw), scale, pad);
                foreach (var b in css.Boxes) Draw(cv, b, scale, pad, bw, w - bw * 2, h - bw * 2, Math.Max(0, r - bw));
            }
            return new Baked { Canvas = cv, Scale = scale, PadX = pad, PadY = pad };
        }

        static void Bounds(CssBox b, out float x0, out float y0, out float x1, out float y1)
        {
            float g = b.Blur * 3; foreach (var s in b.Shadows) if (!s.Inset) g = Math.Max(g, b.Blur * 3 + Math.Max(Math.Abs(s.X), Math.Abs(s.Y)) + s.Blur * 1.5f + Math.Max(0, s.Spread));
            x0 = -b.W / 2 - g; y0 = -b.H / 2 - g; x1 = -x0; y1 = -y0; float cx = b.X + b.W / 2, cy = b.Y + b.H / 2; var m = b.Mat;
            if (m != null) { float ex = Math.Abs(m[0]) * x1 + Math.Abs(m[2]) * y1, ey = Math.Abs(m[1]) * x1 + Math.Abs(m[3]) * y1; x0 = -ex + m[4]; x1 = ex + m[4]; y0 = -ey + m[5]; y1 = ey + m[5]; }
            x0 += cx; x1 += cx; y0 += cy; y1 += cy;
        }

        static void Outer(Canvas cv, List<CssShadow> l, float x0, float y0, float w, float h, float r, float scale, float pad)
        {
            for (int i = l.Count - 1; i >= 0; i--)
            {
                var s = l[i]; if (s.Inset || s.Color.A <= 0) continue; var c = PRGBA.From(s.Color); float g = s.Spread, sr = r > 0 ? Math.Max(0, r + g) : 0; if (w + g * 2 <= 0 || h + g * 2 <= 0) continue;
                for (int py = 0; py < cv.H; py++) for (int px = 0; px < cv.W; px++)
                    {
                        float x = (px + 0.5f) / scale - pad, y = (py + 0.5f) / scale - pad, hole = Sdf.Cov(Sdf.RoundRect(x, y, x0, y0, w, h, r) * scale); if (hole >= 1) continue;
                        cv.Over(px, py, c, Sdf.Blurred(Sdf.RoundRect(x - s.X, y - s.Y, x0 - g, y0 - g, w + g * 2, h + g * 2, sr) * scale, s.Blur * 0.5f * scale) * (1 - hole));
                    }
            }
        }

        static void Inner(Canvas cv, List<CssShadow> l, float x0, float y0, float w, float h, float r, float scale, float pad)
        {
            if (w <= 0 || h <= 0) return;
            for (int i = l.Count - 1; i >= 0; i--)
            {
                var s = l[i]; if (!s.Inset || s.Color.A <= 0) continue; var c = PRGBA.From(s.Color); float g = s.Spread; bool gone = w - g * 2 <= 0 || h - g * 2 <= 0;
                for (int py = 0; py < cv.H; py++) for (int px = 0; px < cv.W; px++)
                    {
                        float x = (px + 0.5f) / scale - pad, y = (py + 0.5f) / scale - pad, cov = Sdf.Cov(Sdf.RoundRect(x, y, x0, y0, w, h, r) * scale); if (cov <= 0) continue;
                        cv.Over(px, py, c, cov * (gone ? 1 : 1 - Sdf.Blurred(Sdf.RoundRect(x - s.X, y - s.Y, x0 + g, y0 + g, w - g * 2, h - g * 2, r > 0 ? Math.Max(0, r - g) : 0) * scale, s.Blur * 0.5f * scale)));
                    }
            }
        }

        static void Draw(Canvas cv, CssBox b, float scale, float pad, float bw, float iw, float ih, float ir)
        {
            if (b.Opacity <= 0) return; b.Fill.Ready(scale); if (b.Mask != null) b.Mask.Ready(scale);
            float x0, y0, x1, y1; Bounds(b, out x0, out y0, out x1, out y1);
            // 흐린 것은 상자보다 넓게 그린 다음 흐려요 (캔버스 밖까지)
            int ix0 = (int)Math.Floor((x0 + pad) * scale) - 1, iy0 = (int)Math.Floor((y0 + pad) * scale) - 1, ix1 = (int)Math.Ceiling((x1 + pad) * scale) + 1, iy1 = (int)Math.Ceiling((y1 + pad) * scale) + 1, over = (int)Math.Ceiling(b.Blur * 3 * scale) + 1;
            ix0 = Math.Max(-over, ix0); iy0 = Math.Max(-over, iy0); ix1 = Math.Min(cv.W + over, ix1); iy1 = Math.Min(cv.H + over, iy1); int tw = ix1 - ix0, th = iy1 - iy0; if (tw <= 0 || th <= 0) return;
            var t = new Canvas(tw, th); float cx = b.X + b.W / 2, cy = b.Y + b.H / 2, r = Math.Min(b.Radius, Math.Min(b.W, b.H) / 2), e = b.Border, ew = b.W - e * 2, eh = b.H - e * 2, k = scale; var m = b.Mat; float det = 1;
            if (m != null) { det = m[0] * m[3] - m[1] * m[2]; if (Math.Abs(det) < 1e-6f) return; k = scale * (float)Math.Sqrt(Math.Abs(det)); }
            Work.Rows(th, tw * 12, (a0, a1) =>
            {
                for (int py = a0; py < a1; py++)
                    for (int px = 0; px < tw; px++)
                    {
                        float x = (px + ix0 + 0.5f) / scale - pad, y = (py + iy0 + 0.5f) / scale - pad;
                        if (m != null) { float u = x - cx - m[4], v = y - cy - m[5]; x = (m[3] * u - m[2] * v) / det + cx; y = (-m[1] * u + m[0] * v) / det + cy; }
                        float cov = Sdf.Cov(Sdf.RoundRect(x, y, b.X, b.Y, b.W, b.H, r) * k), inn = e > 0 ? Sdf.Cov(Sdf.RoundRect(x, y, b.X + e, b.Y + e, ew, eh, Math.Max(0, r - e)) * k) : cov; var c = default(PRGBA);
                        for (int i = b.Shadows.Count - 1; i >= 0; i--)
                        {
                            var s = b.Shadows[i]; if (s.Inset || cov >= 1) continue; float g = s.Spread;
                            c = Lay(c, PRGBA.From(s.Color).Scale(Sdf.Blurred(Sdf.RoundRect(x - s.X, y - s.Y, b.X - g, b.Y - g, b.W + g * 2, b.H + g * 2, r > 0 ? Math.Max(0, r + g) : 0) * k, s.Blur * 0.5f * k) * (1 - cov)));
                        }
                        if (cov > 0)
                        {
                            c = Lay(c, b.Fill.At(x, y).Scale(cov));
                            for (int i = b.Shadows.Count - 1; i >= 0; i--) { var s = b.Shadows[i]; if (!s.Inset) continue; float g = s.Spread; c = Lay(c, PRGBA.From(s.Color).Scale(inn * (1 - Sdf.Blurred(Sdf.RoundRect(x - s.X, y - s.Y, b.X + e + g, b.Y + e + g, Math.Max(0, ew - g * 2), Math.Max(0, eh - g * 2), Math.Max(0, r - e - g)) * k, s.Blur * 0.5f * k)))); }
                            if (e > 0 && cov > inn) c = Lay(c, PRGBA.From(b.BorderColor).Scale(cov - inn));
                        }
                        if (b.Mask != null) c = x < b.X || y < b.Y || x > b.X + b.W || y > b.Y + b.H ? default(PRGBA) : c.Scale(b.Mask.At(x, y).A);
                        if (c.A > 0) t.Over(px, py, c, 1);
                    }
            });
            if (b.Blur > 0) Blur(t, b.Blur * scale);
            for (int py = Math.Max(0, -iy0); py < th && py + iy0 < cv.H; py++)
                for (int px = Math.Max(0, -ix0); px < tw && px + ix0 < cv.W; px++)
                {
                    var c = t.At(px, py); if (c.A <= 0) continue; float a = b.Opacity;
                    if (b.Clip) a *= Sdf.Cov(Sdf.RoundRect((px + ix0 + 0.5f) / scale - pad, (py + iy0 + 0.5f) / scale - pad, bw, bw, iw, ih, ir) * scale);
                    cv.Over(px + ix0, py + iy0, c, a);
                }
            t.Release();
        }

        static PRGBA Lay(PRGBA u, PRGBA o) { if (o.A <= 0) return u; float k = 1 - o.A; return new PRGBA(o.R + u.R * k, o.G + u.G * k, o.B + u.B * k, o.A + u.A * k); }

        internal static void Blur(Canvas c, float sigma)
        {
            int n = Math.Max(1, (int)Math.Ceiling(sigma * 3)); var k = new float[n + 1]; float sum = 0; for (int i = 0; i <= n; i++) { k[i] = (float)Math.Exp(-i * i / (2 * sigma * sigma)); sum += i == 0 ? k[i] : 2 * k[i]; } for (int i = 0; i <= n; i++) k[i] /= sum;
            var tmp = new float[c.W * c.H * 4]; var p = c.Px; int w = c.W, h = c.H;
            Work.Rows(h, w * n, (a, b) => { for (int y = a; y < b; y++) for (int x = 0; x < w; x++) for (int i = -n; i <= n; i++) { int q = x + i; if (q < 0 || q >= w) continue; int s = (y * w + q) * 4, d = (y * w + x) * 4; float f = k[Math.Abs(i)]; tmp[d] += p[s] * f; tmp[d + 1] += p[s + 1] * f; tmp[d + 2] += p[s + 2] * f; tmp[d + 3] += p[s + 3] * f; } });
            Array.Clear(p, 0, w * h * 4);
            Work.Rows(h, w * n, (a, b) => { for (int y = a; y < b; y++) for (int i = -n; i <= n; i++) { int q = y + i; if (q < 0 || q >= h) continue; float f = k[Math.Abs(i)]; int s = q * w * 4, d = y * w * 4; for (int x = 0; x < w * 4; x++) p[d + x] += tmp[s + x] * f; } });
        }
    }
}
