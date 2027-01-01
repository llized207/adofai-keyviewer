// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026-2027 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DMNoteKeyViewer.Core
{
    /// <summary>CSS 값 읽기: 길이·색·줄여 쓴 속성 나누기·중간값.</summary>
    public static class CssVal
    {
        /// <summary>괄호·따옴표 밖의 sep로 나눠요. sep가 ' '면 빈칸 여러 개도 하나로.</summary>
        public static List<string> Split(string s, char sep)
        {
            var l = new List<string>(); if (s == null) return l;
            int deep = 0, from = 0; char q = '\0';
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (q != '\0') { if (c == '\\') i++; else if (c == q) q = '\0'; continue; }
                if (c == '"' || c == '\'') q = c;
                else if (c == '(' || c == '[') deep++;
                else if (c == ')' || c == ']') deep--;
                else if (deep <= 0 && (sep == ' ' ? char.IsWhiteSpace(c) : c == sep)) { if (sep != ' ' || i > from) l.Add(s.Substring(from, i - from)); from = i + 1; }
            }
            if (from < s.Length) l.Add(s.Substring(from));
            return l;
        }

        public static bool Num(string s, out float v) { return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v); }

        public static double Time(string s)
        {
            s = (s ?? "").Trim().ToLowerInvariant(); float v;
            if (s.EndsWith("ms", StringComparison.Ordinal)) return Num(s.Substring(0, s.Length - 2), out v) ? v / 1000.0 : 0;
            return s.EndsWith("s", StringComparison.Ordinal) && Num(s.Substring(0, s.Length - 1), out v) ? v : 0;
        }

        /// <summary>길이 (px). pct = 100%일 때의 길이. 못 읽으면 false (auto 등).</summary>
        public static bool Len(string s, float em, float pct, out float v)
        {
            v = 0; if (s == null) return false;
            s = s.Trim(); if (s.Length == 0) return false;
            int o = s.IndexOf('(');
            if (o > 0 && s[s.Length - 1] == ')')
            {
                string f = s.Substring(0, o).Trim().ToLowerInvariant(), body = s.Substring(o + 1, s.Length - o - 2);
                if (f == "calc" || f == "-webkit-calc") return new Calc { S = body, Em = em, Pct = pct }.Run(out v);
                if (f != "min" && f != "max" && f != "clamp") return false;
                var a = new List<float>(); foreach (var x in Split(body, ',')) { float n; if (!new Calc { S = x, Em = em, Pct = pct }.Run(out n)) return false; a.Add(n); }
                if (f == "clamp") { if (a.Count != 3) return false; v = Math.Max(a[0], Math.Min(a[1], a[2])); return true; }
                if (a.Count == 0) return false;
                v = a[0]; foreach (var n in a) v = f == "min" ? Math.Min(v, n) : Math.Max(v, n); return true;
            }
            int i = s.Length; while (i > 0 && (char.IsLetter(s[i - 1]) || s[i - 1] == '%')) i--;
            string u = s.Substring(i).ToLowerInvariant(); if (!Num(s.Substring(0, i), out v)) return false;
            switch (u)
            {
                case "": case "px": return true;
                case "%": v *= pct / 100f; return true;
                case "em": v *= em; return true;
                case "rem": v *= 16; return true;
                case "pt": v *= 96f / 72f; return true;
                case "ex": case "ch": v *= em * 0.5f; return true;
            }
            return false;
        }

        public static float LenOr(string s, float em, float pct, float def) { float v; return Len(s, em, pct, out v) ? v : def; }

        sealed class Calc
        {
            public string S; public float Em, Pct; int i; bool bad;
            public bool Run(out float v) { v = Sum(); Skip(); return !bad && i >= S.Length; }
            void Skip() { while (i < S.Length && char.IsWhiteSpace(S[i])) i++; }
            float Sum() { float a = Mul(); for (; ; ) { Skip(); if (bad || i >= S.Length || S[i] != '+' && S[i] != '-') return a; char c = S[i++]; float b = Mul(); a = c == '+' ? a + b : a - b; } }
            float Mul() { float a = One(); for (; ; ) { Skip(); if (bad || i >= S.Length || S[i] != '*' && S[i] != '/') return a; char c = S[i++]; float b = One(); if (c == '/' && b == 0) { bad = true; return 0; } a = c == '*' ? a * b : a / b; } }
            float One()
            {
                Skip(); if (i >= S.Length) { bad = true; return 0; }
                int from = i, deep = 0; if (S[i] == '-' || S[i] == '+') i++;
                while (i < S.Length) { char c = S[i]; if (c == '(') deep++; else if (c == ')') { if (deep == 0) break; deep--; } else if (deep == 0 && (char.IsWhiteSpace(c) || c == '*' || c == '/' || c == '+' || c == '-' && i > from + 1)) break; i++; }
                string t = S.Substring(from, i - from); if (t.Length > 0 && t[0] == '(') t = "calc" + t;
                float v; if (!Len(t, Em, Pct, out v)) bad = true; return v;
            }
        }

        /// <summary>각도 (도).</summary>
        public static bool Angle(string s, out float deg)
        {
            s = s.Trim().ToLowerInvariant(); deg = 0;
            if (s.EndsWith("deg", StringComparison.Ordinal)) return Num(s.Substring(0, s.Length - 3), out deg);
            if (s.EndsWith("grad", StringComparison.Ordinal)) { if (!Num(s.Substring(0, s.Length - 4), out deg)) return false; deg *= 0.9f; return true; }
            if (s.EndsWith("rad", StringComparison.Ordinal)) { if (!Num(s.Substring(0, s.Length - 3), out deg)) return false; deg *= 57.29578f; return true; }
            if (s.EndsWith("turn", StringComparison.Ordinal)) { if (!Num(s.Substring(0, s.Length - 4), out deg)) return false; deg *= 360; return true; }
            return s == "0";
        }

        const string Names = "aliceblue f0f8ff antiquewhite faebd7 aqua 00ffff aquamarine 7fffd4 azure f0ffff beige f5f5dc bisque ffe4c4 black 000000 blanchedalmond ffebcd blue 0000ff blueviolet 8a2be2 brown a52a2a burlywood deb887 cadetblue 5f9ea0 chartreuse 7fff00 chocolate d2691e coral ff7f50 cornflowerblue 6495ed cornsilk fff8dc crimson dc143c cyan 00ffff darkblue 00008b darkcyan 008b8b darkgoldenrod b8860b darkgray a9a9a9 darkgreen 006400 darkgrey a9a9a9 darkkhaki bdb76b darkmagenta 8b008b darkolivegreen 556b2f darkorange ff8c00 darkorchid 9932cc darkred 8b0000 darksalmon e9967a darkseagreen 8fbc8f darkslateblue 483d8b darkslategray 2f4f4f darkslategrey 2f4f4f darkturquoise 00ced1 darkviolet 9400d3 deeppink ff1493 deepskyblue 00bfff dimgray 696969 dimgrey 696969 dodgerblue 1e90ff firebrick b22222 floralwhite fffaf0 forestgreen 228b22 fuchsia ff00ff gainsboro dcdcdc ghostwhite f8f8ff gold ffd700 goldenrod daa520 gray 808080 green 008000 greenyellow adff2f grey 808080 honeydew f0fff0 hotpink ff69b4 indianred cd5c5c indigo 4b0082 ivory fffff0 khaki f0e68c lavender e6e6fa lavenderblush fff0f5 lawngreen 7cfc00 lemonchiffon fffacd lightblue add8e6 lightcoral f08080 lightcyan e0ffff lightgoldenrodyellow fafad2 lightgray d3d3d3 lightgreen 90ee90 lightgrey d3d3d3 lightpink ffb6c1 lightsalmon ffa07a lightseagreen 20b2aa lightskyblue 87cefa lightslategray 778899 lightslategrey 778899 lightsteelblue b0c4de lightyellow ffffe0 lime 00ff00 limegreen 32cd32 linen faf0e6 magenta ff00ff maroon 800000 mediumaquamarine 66cdaa mediumblue 0000cd mediumorchid ba55d3 mediumpurple 9370db mediumseagreen 3cb371 mediumslateblue 7b68ee mediumspringgreen 00fa9a mediumturquoise 48d1cc mediumvioletred c71585 midnightblue 191970 mintcream f5fffa mistyrose ffe4e1 moccasin ffe4b5 navajowhite ffdead navy 000080 oldlace fdf5e6 olive 808000 olivedrab 6b8e23 orange ffa500 orangered ff4500 orchid da70d6 palegoldenrod eee8aa palegreen 98fb98 paleturquoise afeeee palevioletred db7093 papayawhip ffefd5 peachpuff ffdab9 peru cd853f pink ffc0cb plum dda0dd powderblue b0e0e6 purple 800080 rebeccapurple 663399 red ff0000 rosybrown bc8f8f royalblue 4169e1 saddlebrown 8b4513 salmon fa8072 sandybrown f4a460 seagreen 2e8b57 seashell fff5ee sienna a0522d silver c0c0c0 skyblue 87ceeb slateblue 6a5acd slategray 708090 slategrey 708090 snow fffafa springgreen 00ff7f steelblue 4682b4 tan d2b48c teal 008080 thistle d8bfd8 tomato ff6347 turquoise 40e0d0 violet ee82ee wheat f5deb3 white ffffff whitesmoke f5f5f5 yellow ffff00 yellowgreen 9acd32";
        static readonly Dictionary<string, string> named = MakeNames();
        static Dictionary<string, string> MakeNames() { var d = new Dictionary<string, string>(); var a = Names.Split(' '); for (int i = 0; i < a.Length; i += 2) d[a[i]] = "#" + a[i + 1]; return d; }

        /// <summary>색. cur = currentColor.</summary>
        public static bool Color(string s, RGBA cur, out RGBA c)
        {
            c = RGBA.Transparent; if (s == null) return false;
            s = s.Trim().ToLowerInvariant(); string h;
            if (s == "currentcolor") { c = cur; return true; }
            if (named.TryGetValue(s, out h)) return Css.TryParseColor(h, out c);
            if (s.StartsWith("hsl", StringComparison.Ordinal))
            {
                int o = s.IndexOf('('), e = s.LastIndexOf(')'); if (o < 0 || e < o) return false;
                var p = s.Substring(o + 1, e - o - 1).Split(new[] { ',', ' ', '/' }, StringSplitOptions.RemoveEmptyEntries); if (p.Length < 3) return false;
                float hue, sat, li, a = 1; if (!Num(p[0], out hue) && !Angle(p[0], out hue)) return false;
                if (!Num(p[1].TrimEnd('%'), out sat) || !Num(p[2].TrimEnd('%'), out li)) return false;
                if (p.Length > 3) { if (!Num(p[3].TrimEnd('%'), out a)) return false; if (p[3].EndsWith("%", StringComparison.Ordinal)) a /= 100; }
                sat = Css.Clamp01(sat / 100); li = Css.Clamp01(li / 100); hue = ((hue % 360) + 360) % 360; float q = sat * Math.Min(li, 1 - li);
                Func<int, float> f = n => { float k = (n + hue / 30) % 12; return li - q * Math.Max(-1, Math.Min(Math.Min(k - 3, 9 - k), 1)); };
                c = new RGBA(f(0), f(8), f(4), Css.Clamp01(a)); return true;
            }
            return Css.TryParseColor(s, out c);
        }

        static bool IsColor(string s) { RGBA c; return Color(s, RGBA.White, out c); }
        static bool IsImage(string s) { return s.IndexOf("gradient(", StringComparison.OrdinalIgnoreCase) >= 0 || s.StartsWith("url(", StringComparison.OrdinalIgnoreCase); }
        static bool IsLen(string s) { float v; return Len(s, 16, 100, out v); }

        /// <summary>줄여 쓴 속성 sh의 값 v에서 name 몫만. 안 적힌 것은 처음 값.</summary>
        public static string Long(string sh, string name, string v)
        {
            switch (sh)
            {
                case "background": case "mask":
                    {
                        var layers = Split(v, ','); string color = "transparent"; var got = new List<string>();
                        foreach (var layer in layers)
                        {
                            string img = null, pos = "", size = null, rep = null, clip = null; bool after = false; int boxes = 0;
                            foreach (var t0 in Split(layer.Replace("/", " / "), ' ')) // (url·괄호 안의 /는 아래에서 되돌려요)
                            {
                                string t = t0, l = t.ToLowerInvariant();
                                if (t == "/") { after = true; size = ""; }
                                else if (IsImage(t)) img = t.Replace(" / ", "/");
                                else if (l == "repeat" || l == "no-repeat" || l == "repeat-x" || l == "repeat-y" || l == "space" || l == "round") rep = rep == null ? l : rep + " " + l;
                                else if (l == "text" || l == "border-box" || l == "padding-box" || l == "content-box") { if (l == "text" || ++boxes == 2) clip = l; else if (clip == null) clip = l; }
                                else if (after && (IsLen(t) || l == "auto" || l == "cover" || l == "contain")) size = (size + " " + t).Trim();
                                else if (IsLen(t) || l == "left" || l == "right" || l == "top" || l == "bottom" || l == "center") pos = (pos + " " + t).Trim();
                                else if (l == "none" || l == "scroll" || l == "fixed" || l == "local") { }
                                else if (IsColor(t.Replace(" / ", "/"))) color = t.Replace(" / ", "/");
                            }
                            if (name.EndsWith("-image", StringComparison.Ordinal)) got.Add(img ?? "none");
                            else if (name.EndsWith("-position", StringComparison.Ordinal)) got.Add(pos.Length > 0 ? pos : "0% 0%");
                            else if (name.EndsWith("-size", StringComparison.Ordinal)) got.Add(string.IsNullOrEmpty(size) ? "auto" : size);
                            else if (name.EndsWith("-repeat", StringComparison.Ordinal)) got.Add(rep ?? "repeat");
                            else if (name.EndsWith("-clip", StringComparison.Ordinal)) got.Add(clip ?? "border-box");
                        }
                        return name.EndsWith("-color", StringComparison.Ordinal) ? color : got.Count > 0 ? string.Join(",", got.ToArray()) : name.EndsWith("-image", StringComparison.Ordinal) ? "none" : null;
                    }
                case "border": case "text-stroke":
                    {
                        string w = null, st = null, c = null;
                        foreach (var t in Split(v, ' ')) { string l = t.ToLowerInvariant(); if (IsLen(t) || l == "thin" || l == "medium" || l == "thick") w = t; else if (Array.IndexOf(Styles, l) >= 0) st = l; else if (IsColor(t)) c = t; }
                        if (name.EndsWith("-width", StringComparison.Ordinal)) return w ?? (sh == "border" ? "3px" : "0");
                        if (name.EndsWith("-style", StringComparison.Ordinal)) return st ?? "none";
                        return c ?? "currentcolor";
                    }
                case "inset":
                    {
                        var p = Split(v, ' '); if (p.Count == 0) return "auto";
                        int i = name == "top" ? 0 : name == "right" ? 1 : name == "bottom" ? 2 : 3;
                        return p[i < p.Count ? i : i == 3 && p.Count > 1 ? 1 : i == 2 ? 0 : p.Count > 1 && i == 1 ? 1 : 0];
                    }
                case "font":
                    {
                        string style = "normal", weight = "400", size = null, fam = null; var p = Split(v, ' ');
                        for (int i = 0; i < p.Count; i++)
                        {
                            string l = p[i].ToLowerInvariant(); float n;
                            if (size == null && (l == "italic" || l == "oblique")) style = l;
                            else if (size == null && (l == "bold" || l == "bolder" || l == "lighter" || Num(l, out n) && n >= 100)) weight = l;
                            else if (size == null && IsLen(l.Split('/')[0])) { size = l.Split('/')[0]; fam = string.Join(" ", p.GetRange(i + 1, p.Count - i - 1).ToArray()); }
                        }
                        return name == "font-style" ? style : name == "font-weight" ? weight : name == "font-size" ? size : fam;
                    }
                case "animation":
                    {
                        var got = new List<string>();
                        foreach (var one in Split(v, ','))
                        {
                            string nm = "none", dur = null, del = null, ease = "ease", cnt = "1", dir = "normal", fill = "none"; float n;
                            foreach (var t in Split(one, ' '))
                            {
                                string l = t.ToLowerInvariant();
                                if (l.EndsWith("s", StringComparison.Ordinal) && Num(l.TrimEnd('s', 'm'), out n)) { if (dur == null) dur = l; else del = l; }
                                else if (l == "linear" || l.StartsWith("ease", StringComparison.Ordinal) || l.StartsWith("cubic-bezier", StringComparison.Ordinal) || l.StartsWith("step", StringComparison.Ordinal)) ease = l;
                                else if (l == "infinite" || Num(l, out n)) cnt = l;
                                else if (l == "normal" || l == "reverse" || l.StartsWith("alternate", StringComparison.Ordinal)) dir = l;
                                else if (l == "forwards" || l == "backwards" || l == "both") fill = l;
                                else if (l != "none" && l != "running" && l != "paused") nm = t;
                            }
                            got.Add(name == "animation-name" ? nm : name == "animation-duration" ? dur ?? "0s" : name == "animation-delay" ? del ?? "0s" : name == "animation-timing-function" ? ease : name == "animation-iteration-count" ? cnt : name == "animation-direction" ? dir : fill);
                        }
                        return got.Count > 0 ? string.Join(",", got.ToArray()) : null;
                    }
            }
            return v.Length > 0 ? v : null;
        }

        static readonly string[] Styles = { "none", "hidden", "solid", "dashed", "dotted", "double", "groove", "ridge", "inset", "outset" };

        // ── 두 값 사이 (애니메이션) ──

        /// <summary>a와 b 사이 k(0~1). 모양이 다르면 가까운 쪽.</summary>
        public static string Mix(string prop, string a, string b, float k)
        {
            if (a == null || a == "none" && prop == "transform") a = Blank(prop, b);
            if (b == null || b == "none" && prop == "transform") b = Blank(prop, a);
            if (a == null || b == null) return k < 0.5f ? a : b;
            if (k == 0 || a == b) return a; if (k == 1) return b;
            RGBA c, d;
            if (Color(a, RGBA.White, out c) && Color(b, RGBA.White, out d)) return PRGBA.Lerp(PRGBA.From(c), PRGBA.From(d), k).ToStraight255();
            List<Tok> x = Toks(a), y = Toks(b); if (x.Count != y.Count) return k < 0.5f ? a : b;
            var o = new StringBuilder();
            for (int i = 0; i < x.Count; i++)
            {
                if (x[i].Color && y[i].Color) { o.Append(PRGBA.Lerp(PRGBA.From(x[i].C), PRGBA.From(y[i].C), k).ToStraight255()); continue; }
                if (x[i].IsNum && y[i].IsNum && (x[i].T == y[i].T || x[i].V == 0 && x[i].T == "" || y[i].V == 0 && y[i].T == ""))
                { o.Append((x[i].V + (y[i].V - x[i].V) * k).ToString("0.#####", CultureInfo.InvariantCulture)).Append(x[i].T == "" ? y[i].T : x[i].T); continue; }
                if (x[i].IsNum || y[i].IsNum || x[i].Color || y[i].Color || x[i].T.Trim() != y[i].T.Trim()) return k < 0.5f ? a : b;
                o.Append(x[i].T);
            }
            return o.ToString();
        }

        static string Blank(string prop, string like)
        {
            if (prop == "opacity") return "1"; if (prop != "transform" || like == null) return null;
            var o = new StringBuilder(); foreach (var f in Split(like, ' ')) { int p = f.IndexOf('('); if (p > 0) o.Append(f, 0, p).Append(f.StartsWith("scale", StringComparison.OrdinalIgnoreCase) ? "(1)" : f.IndexOf(',') > 0 ? "(0, 0)" : "(0)").Append(' '); }
            return o.ToString().Trim();
        }

        static string ToStraight255(this PRGBA p) { var c = p.ToStraight(); return string.Format(CultureInfo.InvariantCulture, "rgba({0:0.##},{1:0.##},{2:0.##},{3:0.####})", c.R * 255, c.G * 255, c.B * 255, c.A); }

        struct Tok { public bool IsNum, Color; public float V; public string T; public RGBA C; }

        static List<Tok> Toks(string s)
        {
            var l = new List<Tok>(); int i = 0; var txt = new StringBuilder(); Action flush = () => { if (txt.Length > 0) { l.Add(new Tok { T = txt.ToString() }); txt.Length = 0; } };
            while (i < s.Length)
            {
                char c = s[i]; bool word = i > 0 && (char.IsLetterOrDigit(s[i - 1]) || s[i - 1] == '-');
                if (!word && (c == '#' || char.IsLetter(c)))
                {
                    int e = i + 1; while (e < s.Length && (char.IsLetterOrDigit(s[e]) || s[e] == '-')) e++;
                    string w = s.Substring(i, e - i), wl = w.ToLowerInvariant();
                    if (e < s.Length && s[e] == '(' && (wl == "rgb" || wl == "rgba" || wl == "hsl" || wl == "hsla")) { int z = s.IndexOf(')', e); if (z > 0) { w = s.Substring(i, z + 1 - i); e = z + 1; } }
                    RGBA col; if (Color(w, RGBA.White, out col)) { flush(); l.Add(new Tok { Color = true, C = col }); i = e; continue; }
                    txt.Append(s, i, e - i); i = e; continue;
                }
                if (!word && (char.IsDigit(c) || (c == '.' || c == '-' || c == '+') && i + 1 < s.Length && (char.IsDigit(s[i + 1]) || s[i + 1] == '.')))
                {
                    int e = i + 1; while (e < s.Length && (char.IsDigit(s[e]) || s[e] == '.')) e++;
                    float v; if (Num(s.Substring(i, e - i), out v)) { int u = e; while (u < s.Length && (char.IsLetter(s[u]) || s[u] == '%')) u++; flush(); l.Add(new Tok { IsNum = true, V = v, T = s.Substring(e, u - e) }); i = u; continue; }
                }
                txt.Append(c); i++;
            }
            flush(); return l;
        }
    }
}
