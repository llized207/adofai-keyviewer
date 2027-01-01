// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026-2027 라이즈 llized
// DM Note의 사용자 CSS(useCustomCSS / customCSS / tabCssOverrides)와 같은 이름·규칙을 쓰지만, 해석은 여기서 새로 만들었어요.
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DMNoteKeyViewer.Core
{
    /// <summary>CSS로 꾸밀 때 쓰는 가상의 요소 하나 (DM Note 화면 구조와 같은 이름·속성).</summary>
    public sealed class CssNode
    {
        public string Tag = "div";
        public string[] Classes = new string[0];
        public readonly Dictionary<string, string> Attr = new Dictionary<string, string>();
        public CssNode Parent;
        public readonly List<CssNode> Kids = new List<CssNode>();
        /// <summary>"before" / "after" (없으면 null).</summary>
        public string Pseudo;
        /// <summary>속성 패널 값이 인라인으로 들어간 것들 (!important만 이겨요).</summary>
        public HashSet<string> Inline;

        internal Dictionary<string, CssDecl> Won;
        internal List<CssAnim> Anims;

        public CssNode Add(CssNode c) { c.Parent = this; if (c.Pseudo == null) Kids.Add(c); return c; }

        public static CssNode Make(string tag, string classes, params string[] attrs)
        {
            var n = new CssNode { Tag = tag, Classes = (classes ?? "").Split(new[] { ' ', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries) };
            for (int i = 0; i + 1 < attrs.Length; i += 2) if (attrs[i + 1] != null) n.Attr[attrs[i]] = attrs[i + 1];
            return n;
        }
    }

    sealed class CssDecl
    {
        public string Name, Value;
        /// <summary>줄여 쓴 속성에서 온 것: 그 이름 (값은 통째로 들고 있다가 쓸 때 나눠요. 안에 var()가 있을 수 있어서).</summary>
        public string Short;
        public bool Important;
    }

    sealed class CssFrame { public float At; public List<CssDecl> Decls; }

    /// <summary>요소에 걸린 @keyframes 애니메이션 하나.</summary>
    public sealed class CssAnim
    {
        internal List<CssFrame> Frames;
        public double Duration, Delay, Count; // 초, 초, 횟수 (무한 = ∞)
        public bool Alternate, Reverse, Forwards, Backwards;
        public Easing Ease; public int Steps;
        public bool Infinite { get { return double.IsInfinity(Count); } }
        /// <summary>한 바퀴 (갔다가 돌아오면 두 배).</summary>
        public double Period { get { return Duration * (Alternate ? 2 : 1); } }

        /// <summary>시작한 지 t초: 0~1 자리. 안 움직이는 때면 -1.</summary>
        internal float Progress(double t)
        {
            t -= Delay;
            if (Duration <= 0) return Forwards && t >= 0 ? End() : -1;
            if (t < 0) return Backwards ? (Reverse ? 1 : 0) : -1;
            if (t >= Duration * Count) return Forwards ? End() : -1;
            double n = Math.Floor(t / Duration); float p = (float)(t / Duration - n);
            bool back = Reverse; if (Alternate && ((long)n & 1) == 1) back = !back;
            return back ? 1 - p : p;
        }
        float End() { bool back = Reverse; if (Alternate && !Infinite && ((long)Math.Max(0, Math.Ceiling(Count) - 1) & 1) == 1) back = !back; return back ? 0 : 1; }
    }

    /// <summary>CSS 한 장.</summary>
    public sealed class CssSheet
    {
        sealed class Part { public char Comb; public Simple S; } // Comb: 앞 조각과의 사이 (' ', '>', '+', '~')
        sealed class Simple
        {
            public string Tag, Id; public List<string> Classes = new List<string>(); public List<AttrSel> Attrs = new List<AttrSel>();
            public List<KeyValuePair<string, List<Sel>>> Subs = new List<KeyValuePair<string, List<Sel>>>(); // is / where / not
            public bool Never, Root, First, Last;
        }
        sealed class AttrSel { public string Name, Value; public char Op; }
        sealed class Sel { public List<Part> Parts = new List<Part>(); public string Pseudo; public int Spec; }
        sealed class Rule { public Sel Sel; public List<CssDecl> Decls; public int Order; }

        readonly List<Rule> rules = new List<Rule>();
        readonly Dictionary<string, List<CssFrame>> keyframes = new Dictionary<string, List<CssFrame>>();
        /// <summary>@font-face: 글꼴 이름 → 그 블록 전체 (웹 폰트 불러오기와 같은 길로).</summary>
        public readonly Dictionary<string, string> Fonts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public int Id; public int RuleCount { get { return rules.Count; } }

        static readonly Dictionary<string, CssSheet> made = new Dictionary<string, CssSheet>(); static int ids;

        /// <summary>같은 글이면 한 번만 읽어요.</summary>
        public static CssSheet Of(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Trim().Length == 0) return null;
            lock (made)
            {
                CssSheet s;
                if (made.TryGetValue(text, out s)) return s;
                if (made.Count > 12) made.Clear();
                s = new CssSheet { Id = ++ids };
                try { s.Read(Strip(text), 0); } catch (Exception) { } // 읽은 데까지는 써요
                made[text] = s;
                return s;
            }
        }

        static string Strip(string s)
        {
            if (s.IndexOf("/*", StringComparison.Ordinal) < 0) return s;
            var b = new StringBuilder(s.Length); char q = '\0';
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (q != '\0') { b.Append(c); if (c == '\\' && i + 1 < s.Length) b.Append(s[++i]); else if (c == q) q = '\0'; continue; }
                if (c == '"' || c == '\'') { q = c; b.Append(c); continue; }
                if (c == '/' && i + 1 < s.Length && s[i + 1] == '*')
                {
                    int e = s.IndexOf("*/", i + 2, StringComparison.Ordinal); if (e < 0) break;
                    i = e + 1; b.Append(' '); continue;
                }
                b.Append(c);
            }
            return b.ToString();
        }

        /// <summary>from부터 want 중 하나가 나오는 자리 (따옴표·괄호 안은 건너뛰어요). 없으면 -1.</summary>
        static int Seek(string s, int from, string want)
        {
            int deep = 0; char q = '\0';
            for (int i = from; i < s.Length; i++)
            {
                char c = s[i];
                if (q != '\0') { if (c == '\\') i++; else if (c == q) q = '\0'; continue; }
                if (c == '\\') { i++; continue; }
                if (c == '"' || c == '\'') { q = c; continue; }
                if (deep == 0 && want.IndexOf(c) >= 0) return i;
                if (c == '(' || c == '[') deep++; else if ((c == ')' || c == ']') && deep > 0) deep--;
            }
            return -1;
        }

        static int CloseOf(string s, int open)
        {
            int deep = 0; char q = '\0';
            for (int i = open; i < s.Length; i++)
            {
                char c = s[i];
                if (q != '\0') { if (c == '\\') i++; else if (c == q) q = '\0'; continue; }
                if (c == '\\') { i++; continue; }
                if (c == '"' || c == '\'') { q = c; continue; }
                if (c == '{') deep++; else if (c == '}' && --deep == 0) return i;
            }
            return s.Length;
        }

        void Read(string s, int deep)
        {
            int i = 0;
            while (i < s.Length)
            {
                int b = Seek(s, i, "{;}"); if (b < 0) return;
                if (s[b] != '{') { i = b + 1; continue; } // @import·@charset 등, 짝 안 맞는 괄호
                string head = s.Substring(i, b - i).Trim(); int e = CloseOf(s, b); string body = s.Substring(b + 1, Math.Max(0, e - b - 1)); i = e + 1;
                if (head.StartsWith("@", StringComparison.Ordinal))
                {
                    string at = head.ToLowerInvariant();
                    if (at.StartsWith("@media", StringComparison.Ordinal)) { if (Screen(at) && deep < 8) Read(body, deep + 1); }
                    else if (at.StartsWith("@supports not", StringComparison.Ordinal)) { }
                    else if (at.StartsWith("@supports", StringComparison.Ordinal) || at.StartsWith("@layer", StringComparison.Ordinal)) { if (deep < 8) Read(body, deep + 1); }
                    else if (at.IndexOf("keyframes", StringComparison.Ordinal) > 0) ReadFrames(head.Substring(head.IndexOf("keyframes", StringComparison.OrdinalIgnoreCase) + 9).Trim().Trim('"', '\''), body);
                    else if (at.StartsWith("@font-face", StringComparison.Ordinal))
                        foreach (var d in Decls(body)) if (d.Name == "font-family") { string n = d.Value.Trim().Trim('"', '\''), old; Fonts[n] = (Fonts.TryGetValue(n, out old) ? old + "\n" : "") + "@font-face {" + body + "}"; }
                    continue;
                }
                var decls = Decls(body); if (decls.Count == 0) continue;
                foreach (var one in CssVal.Split(head, ','))
                {
                    var sel = ReadSel(one); if (sel == null) continue;
                    rules.Add(new Rule { Sel = sel, Decls = decls, Order = rules.Count });
                }
            }
        }

        static bool Screen(string at) { return at.IndexOf("print", StringComparison.Ordinal) < 0 && at.IndexOf("prefers-reduced", StringComparison.Ordinal) < 0 && at.IndexOf("light)", StringComparison.Ordinal) < 0; }

        void ReadFrames(string name, string s)
        {
            var l = new List<CssFrame>(); int i = 0;
            while (i < s.Length)
            {
                int b = s.IndexOf('{', i); if (b < 0) break;
                int e = CloseOf(s, b); var d = Decls(s.Substring(b + 1, Math.Max(0, e - b - 1)));
                foreach (var h in s.Substring(i, b - i).Split(','))
                {
                    string t = h.Trim().ToLowerInvariant(); float p;
                    if (t == "from") p = 0; else if (t == "to") p = 100; else if (!CssVal.Num(t.TrimEnd('%'), out p)) continue;
                    l.Add(new CssFrame { At = p / 100f, Decls = d });
                }
                i = e + 1;
            }
            l.Sort((x, y) => x.At.CompareTo(y.At));
            keyframes[name] = l;
        }

        static readonly Dictionary<string, string[]> Shorts = new Dictionary<string, string[]>
        {
            { "background", new[] { "background-color", "background-image", "background-position", "background-size", "background-repeat", "background-clip" } },
            { "mask", new[] { "mask-image", "mask-position", "mask-size", "mask-repeat" } },
            { "border", new[] { "border-width", "border-style", "border-color" } },
            { "inset", new[] { "top", "right", "bottom", "left" } },
            { "font", new[] { "font-style", "font-weight", "font-size", "font-family" } },
            { "text-stroke", new[] { "text-stroke-width", "text-stroke-color" } },
            { "animation", new[] { "animation-name", "animation-duration", "animation-timing-function", "animation-delay", "animation-iteration-count", "animation-direction", "animation-fill-mode" } },
            { "text-decoration", new[] { "text-decoration-line" } },
        };

        static List<CssDecl> Decls(string s)
        {
            var l = new List<CssDecl>(); int i = 0;
            while (i < s.Length)
            {
                int e = Seek(s, i, ";{"); if (e < 0) e = s.Length;
                if (e < s.Length && s[e] == '{') { i = CloseOf(s, e) + 1; continue; } // 안에 겹쳐 쓴 규칙은 건너뛰어요
                string one = s.Substring(i, e - i); i = e + 1;
                int c = one.IndexOf(':'); if (c <= 0) continue;
                string n = one.Substring(0, c).Trim(), v = one.Substring(c + 1).Trim(); bool imp = false;
                int x = v.LastIndexOf('!'); if (x >= 0 && v.Substring(x + 1).Trim().Equals("important", StringComparison.OrdinalIgnoreCase)) { imp = true; v = v.Substring(0, x).Trim(); }
                if (!n.StartsWith("--", StringComparison.Ordinal)) { n = n.ToLowerInvariant(); if (n.StartsWith("-webkit-", StringComparison.Ordinal)) n = n.Substring(8); if (v.Length == 0) continue; }
                string[] parts;
                if (Shorts.TryGetValue(n, out parts)) foreach (var p in parts) l.Add(new CssDecl { Name = p, Value = v, Short = n, Important = imp });
                else l.Add(new CssDecl { Name = n, Value = v, Important = imp });
            }
            return l;
        }

        // ── 선택자 ──

        static bool IsName(char c) { return char.IsLetterOrDigit(c) || c == '-' || c == '_' || c > 127; }
        static string Name(string s, ref int i)
        {
            var b = new StringBuilder();
            while (i < s.Length) { if (s[i] == '\\' && i + 1 < s.Length) { b.Append(s[i + 1]); i += 2; } else if (IsName(s[i])) b.Append(s[i++]); else break; }
            return b.ToString();
        }

        static Sel ReadSel(string s)
        {
            s = s.Trim(); if (s.Length == 0) return null;
            var sel = new Sel(); int i = 0; char comb = ' ';
            while (i < s.Length)
            {
                bool gap = false; while (i < s.Length && char.IsWhiteSpace(s[i])) { i++; gap = true; }
                if (i >= s.Length) break;
                if (s[i] == '>' || s[i] == '+' || s[i] == '~') { comb = s[i++]; while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }
                else if (gap) comb = ' ';
                int from = i; var m = new Simple();
                while (i < s.Length && !char.IsWhiteSpace(s[i]) && s[i] != '>' && s[i] != '+' && s[i] != '~')
                {
                    char c = s[i];
                    if (c == '*') i++;
                    else if (c == '.') { i++; m.Classes.Add(Name(s, ref i)); sel.Spec += 1000; }
                    else if (c == '#') { i++; m.Id = Name(s, ref i); sel.Spec += 1000000; }
                    else if (c == '[')
                    {
                        int e = Seek(s, i + 1, "]"); if (e < 0) return null;
                        string a = s.Substring(i + 1, e - i - 1).Trim(); i = e + 1; int q = a.IndexOf('=');
                        var at = new AttrSel(); m.Attrs.Add(at); sel.Spec += 1000;
                        if (q < 0) { at.Name = a; continue; }
                        at.Op = '='; string n = a.Substring(0, q).Trim(), v = a.Substring(q + 1).Trim();
                        if (n.Length > 0 && "~|^$*".IndexOf(n[n.Length - 1]) >= 0) { at.Op = n[n.Length - 1]; n = n.Substring(0, n.Length - 1).Trim(); }
                        if (v.Length > 1 && (v[0] == '"' || v[0] == '\'')) { int z = v.IndexOf(v[0], 1); v = z > 0 ? v.Substring(1, z - 1) : v.Substring(1); }
                        at.Name = n; at.Value = v;
                    }
                    else if (c == ':')
                    {
                        bool el = i + 1 < s.Length && s[i + 1] == ':'; i += el ? 2 : 1; string n = Name(s, ref i).ToLowerInvariant(), arg = null;
                        if (i < s.Length && s[i] == '(') { int e = Seek(s, i + 1, ")"); if (e < 0) return null; arg = s.Substring(i + 1, e - i - 1); i = e + 1; }
                        if (n == "before" || n == "after") { sel.Pseudo = n; sel.Spec += 1; }
                        else if (el) return null; // ::selection 등
                        else if (n == "where" || n == "is" || n == "not" || n == "matches" || n == "any")
                        {
                            var l = new List<Sel>(); int top = 0;
                            foreach (var one in CssVal.Split(arg ?? "", ',')) { var x = ReadSel(one); if (x != null) { l.Add(x); top = Math.Max(top, x.Spec); } }
                            m.Subs.Add(new KeyValuePair<string, List<Sel>>(n == "not" ? "not" : "is", l)); if (n != "where") sel.Spec += top;
                        }
                        else if (n == "root") { m.Root = true; sel.Spec += 1000; }
                        else if (n == "first-child") { m.First = true; sel.Spec += 1000; }
                        else if (n == "last-child") { m.Last = true; sel.Spec += 1000; }
                        else { m.Never = true; sel.Spec += 1000; } // :hover 등은 오버레이에서 안 일어나요
                    }
                    else if (IsName(c) || c == '\\') { m.Tag = Name(s, ref i).ToLowerInvariant(); sel.Spec += 1; }
                    else return null;
                }
                if (i == from) return null;
                sel.Parts.Add(new Part { Comb = sel.Parts.Count == 0 ? '\0' : comb, S = m });
            }
            return sel.Parts.Count > 0 ? sel : null;
        }

        static bool Hit(Simple m, CssNode n)
        {
            if (m.Never || m.Tag != null && m.Tag != n.Tag || m.Root && n.Parent != null) return false;
            string v;
            if (m.Id != null && !(n.Attr.TryGetValue("id", out v) && v == m.Id)) return false;
            foreach (var c in m.Classes) if (Array.IndexOf(n.Classes, c) < 0) return false;
            foreach (var a in m.Attrs)
            {
                if (a.Name == "class") v = n.Classes.Length > 0 ? string.Join(" ", n.Classes) : null; else n.Attr.TryGetValue(a.Name, out v);
                if (v == null) return false;
                if (a.Op == '\0') continue;
                if (a.Op == '=' ? v != a.Value : a.Value.Length == 0 ? true : a.Op == '^' ? !v.StartsWith(a.Value, StringComparison.Ordinal) : a.Op == '$' ? !v.EndsWith(a.Value, StringComparison.Ordinal)
                    : a.Op == '*' ? v.IndexOf(a.Value, StringComparison.Ordinal) < 0 : a.Op == '~' ? Array.IndexOf(v.Split(' '), a.Value) < 0 : v != a.Value && !v.StartsWith(a.Value + "-", StringComparison.Ordinal)) return false;
            }
            if (m.First && (n.Parent == null || n.Parent.Kids.IndexOf(n) != 0) || m.Last && (n.Parent == null || n.Parent.Kids.IndexOf(n) != n.Parent.Kids.Count - 1)) return false;
            foreach (var s in m.Subs)
            {
                bool any = false; foreach (var x in s.Value) if (x.Pseudo == null && Match(x, x.Parts.Count - 1, n)) { any = true; break; }
                if (any == (s.Key == "not")) return false;
            }
            return true;
        }

        static bool Match(Sel s, int i, CssNode n)
        {
            if (!Hit(s.Parts[i].S, n)) return false;
            if (i == 0) return true;
            switch (s.Parts[i].Comb)
            {
                case '>': return n.Parent != null && Match(s, i - 1, n.Parent);
                case '+': case '~':
                    if (n.Parent == null) return false;
                    int at = n.Parent.Kids.IndexOf(n), end = s.Parts[i].Comb == '+' ? at - 1 : 0;
                    for (int k = at - 1; k >= Math.Max(0, end); k--) if (Match(s, i - 1, n.Parent.Kids[k])) return true;
                    return false;
                default: for (var p = n.Parent; p != null; p = p.Parent) if (Match(s, i - 1, p)) return true; return false;
            }
        }

        // ── 값 ──

        /// <summary>이 요소에 걸린 선언들 (이긴 것만)과 애니메이션을 정해요. 위 요소부터 불러 주세요.</summary>
        public void Style(CssNode n)
        {
            var won = new Dictionary<string, CssDecl>(); var rank = new Dictionary<string, long>(); var host = n.Pseudo != null ? n.Parent : n;
            foreach (var r in rules)
            {
                if (r.Sel.Pseudo != n.Pseudo || !Match(r.Sel, r.Sel.Parts.Count - 1, host)) continue;
                long at = ((long)r.Sel.Spec << 20) + r.Order;
                foreach (var d in r.Decls)
                {
                    if (!d.Important && n.Inline != null && n.Inline.Contains(d.Name)) continue;
                    long k = at + (d.Important ? 1L << 60 : 0), old;
                    if (rank.TryGetValue(d.Name, out old) && old > k) continue;
                    rank[d.Name] = k; won[d.Name] = d;
                }
            }
            n.Won = won; n.Anims = null;
            string name = Get(n, "animation-name"); if (name == null || name == "none") return;
            var names = CssVal.Split(name, ',');
            Func<string, int, string, string> part = (p, i, def) => { var l = Get(n, p); if (l == null) return def; var x = CssVal.Split(l, ','); return x.Count > 0 ? x[i % x.Count].Trim() : def; };
            for (int i = 0; i < names.Count; i++)
            {
                List<CssFrame> f; if (!keyframes.TryGetValue(names[i].Trim().Trim('"', '\''), out f) || f.Count == 0) continue;
                string ease = part("animation-timing-function", i, "ease"), cnt = part("animation-iteration-count", i, "1"), dir = part("animation-direction", i, "normal"), fill = part("animation-fill-mode", i, "none"); float c;
                var a = new CssAnim
                {
                    Frames = f, Duration = CssVal.Time(part("animation-duration", i, "0s")), Delay = CssVal.Time(part("animation-delay", i, "0s")),
                    Count = cnt == "infinite" ? double.PositiveInfinity : CssVal.Num(cnt, out c) ? Math.Max(0, c) : 1,
                    Alternate = dir.StartsWith("alternate", StringComparison.Ordinal), Reverse = dir.EndsWith("reverse", StringComparison.Ordinal),
                    Forwards = fill == "forwards" || fill == "both", Backwards = fill == "backwards" || fill == "both",
                };
                if (ease.StartsWith("step", StringComparison.Ordinal)) { float st = 1; int o = ease.IndexOf('('); if (o > 0) CssVal.Num(ease.Substring(o + 1).Split(',', ')')[0].Trim(), out st); a.Steps = Math.Max(1, (int)st); } else a.Ease = Easing.Parse(ease);
                if (a.Duration > 0 || a.Forwards) (n.Anims ?? (n.Anims = new List<CssAnim>())).Add(a);
            }
        }

        public static List<CssAnim> Anims(CssNode n) { return n.Anims; }

        /// <summary>이 속성에 적힌 값 (var()까지 푼 것). 안 적혀 있으면 null. 물려받지는 않아요.</summary>
        public static string Get(CssNode n, string prop) { return Get(n, prop, double.NaN, false); }

        /// <summary>t = 애니메이션이 시작한 지 몇 초 (NaN이면 애니메이션 빼고). loops: 끝없이 도는 것만.</summary>
        public static string Get(CssNode n, string prop, double t, bool loops)
        {
            CssDecl d; if (n.Won == null) return null; n.Won.TryGetValue(prop, out d);
            if ((d == null || !d.Important) && n.Anims != null && !double.IsNaN(t))
                for (int i = n.Anims.Count - 1; i >= 0; i--)
                {
                    var a = n.Anims[i]; if (loops && !a.Infinite) continue;
                    string v = Moved(n, a, prop, a.Progress(t), d); if (v != null) return v;
                }
            return d == null ? null : Value(n, d);
        }

        static string Value(CssNode n, CssDecl d)
        {
            string v = Fill(n, d.Value, 0); if (v == null) return null;
            v = v.Trim(); if (v == "unset" || v == "initial" || v == "revert") return d.Short != null ? CssVal.Long(d.Short, d.Name, "") : null;
            return d.Short != null && v != "inherit" ? CssVal.Long(d.Short, d.Name, v) : v;
        }

        static string Moved(CssNode n, CssAnim a, string prop, float p, CssDecl under)
        {
            if (p < 0) return null;
            CssDecl d0 = null, d1 = null; float p0 = 0, p1 = 1; bool any = false;
            foreach (var f in a.Frames)
                foreach (var d in f.Decls) if (d.Name == prop) { any = true; if (f.At <= p) { d0 = d; p0 = f.At; d1 = null; } else if (d1 == null) { d1 = d; p1 = f.At; } }
            if (!any) return null;
            var z = under != null ? Value(n, under) : null;
            string v0 = d0 != null ? Value(n, d0) : z, v1 = d1 != null ? Value(n, d1) : d0 != null && p0 >= 1 ? v0 : z;
            float k = p1 > p0 ? (p - p0) / (p1 - p0) : 1; k = a.Steps > 0 ? (float)Math.Floor(k * a.Steps) / a.Steps : a.Ease.Eval(k);
            return CssVal.Mix(prop, v0, v1, k);
        }

        /// <summary>사용자 변수 값 (위 요소에서 물려받아요). 없으면 null.</summary>
        public static string Var(CssNode n, string name) { return Var(n, name, 0); }

        static string Var(CssNode n, string name, int deep)
        {
            if (deep > 24) return null;
            for (; n != null; n = n.Parent) { CssDecl d; if (n.Won != null && n.Won.TryGetValue(name, out d)) { string v = Fill(n, d.Value, deep + 1); return v == null || v.Trim() == "initial" ? null : v.Trim(); } }
            return null;
        }

        static string Fill(CssNode n, string v, int deep)
        {
            int i = v.IndexOf("var(", StringComparison.Ordinal); if (i < 0) return v;
            if (deep > 24) return null;
            var b = new StringBuilder(); int from = 0;
            while (i >= 0)
            {
                int e = Seek(v, i + 4, ")"); if (e < 0) return null;
                string body = v.Substring(i + 4, e - i - 4); int c = Seek(body, 0, ",");
                string got = Var(n, (c < 0 ? body : body.Substring(0, c)).Trim(), deep + 1);
                if (got == null && c >= 0) got = Fill(n, body.Substring(c + 1), deep + 1);
                if (got == null) return null; // 없는 변수: 그 선언은 없던 것으로
                b.Append(v, from, i - from).Append(got.Trim()); from = e + 1; i = v.IndexOf("var(", from, StringComparison.Ordinal);
            }
            return b.Append(v, from, v.Length - from).ToString();
        }

        /// <summary>물려받는 속성: 자기 → 위 요소 차례로 처음 적힌 값 (stop까지만 봐요).</summary>
        public static string Inherit(CssNode n, string prop, CssNode stop, double t)
        {
            for (; n != null; n = n.Parent) { string v = Get(n, prop, t, true); if (v != null && v != "inherit") return v; if (n == stop) break; }
            return null;
        }
    }
}
