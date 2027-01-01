// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026-2027 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using DMNoteKeyViewer.Core;

namespace DMNoteKeyViewer
{
    /// <summary>커스텀 CSS: 켜기·불러오기·내보내기·탭마다 따로, 그리고 요소의 클래스 이름 (DM Note와 같은 이름으로 저장해요).</summary>
    public sealed partial class EditorWindow
    {
        const int CssMax = 8 * 1024 * 1024;
        Dictionary<string, object> CssTab { get { return J.Obj(J.Obj(ov.CurrentPreset.Root, "tabCssOverrides"), Tab); } }
        /// <summary>all 모든 탭에 같은 CSS / tab 이 탭만 / off 이 탭은 안 씀.</summary>
        string CssScope { get { var t = CssTab; return t == null ? "all" : J.Bool(t, "enabled", true) ? "tab" : "off"; } }

        void CssCard(List<CardDef> cards, Dictionary<string, object> el)
        {
            var root = ov.CurrentPreset.Root; var c = new CardDef();
            c.Rows.Add(new Row { Kind = RK.Toggle, Label = "커스텀 CSS", GetB = () => J.Bool(root, "useCustomCSS", false), SetB = v => { root["useCustomCSS"] = v; CssChanged(); } });
            string name = CssName(); c.Rows.Add(new Row { Kind = RK.Button, Label = "CSS 불러오기", Suffix = name != null ? "바꾸기" : "고르기", Click = LoadCss });
            if (name != null) c.Rows.Add(new Row { Kind = RK.Info, Label = Loc.F("지금 CSS: {0}", name) });
            if (J.Bool(root, "useCustomCSS", false))
            {
                c.Rows.Add(new Row { Kind = RK.Segment, Label = "CSS 범위", Options = Opts("모든 탭", "all", "이 탭만", "tab", "이 탭 끄기", "off"), GetS = () => CssScope, SetS = SetCssScope });
                if (name != null) c.Rows.Add(new Row { Kind = RK.Button, Label = "CSS 내보내기", Suffix = "저장", Click = SaveCss });
            }
            c.Rows.Add(new Row { Kind = RK.TextIn, Id = "cssclass", Label = "클래스 이름", GetS = () => J.Str(el, "className", ""), SetS = v => { v = (v ?? "").Trim(); if (v.Length > 0) el["className"] = v; else el.Remove("className"); Changed(); } });
            c.Rows.Add(Tog("CSS보다 이 창 값 먼저", "useInlineStyles", false, el));
            cards.Add(c);
        }

        Dictionary<string, object> CssNow() { var t = CssTab; if (t != null && !string.IsNullOrEmpty(J.Str(t, "content"))) return t; var g = J.Obj(ov.CurrentPreset.Root, "customCSS"); return g != null && !string.IsNullOrEmpty(J.Str(g, "content")) ? g : null; }

        string CssName()
        {
            var d = CssNow(); if (d == null) return null; string p = J.Str(d, "path", "") ?? ""; int i = p.LastIndexOfAny(new[] { '/', '\\' }); p = p.Substring(i + 1);
            return p.Length == 0 ? "CSS" : p.Length > 30 ? p.Substring(0, 29) + "…" : p;
        }

        void CssChanged() { FontLib.Invalidate(); Changed(); }

        void SetCssScope(string v)
        {
            var root = ov.CurrentPreset.Root; var map = J.Obj(root, "tabCssOverrides"); if (v == CssScope) return;
            if (map == null) root["tabCssOverrides"] = map = new Dictionary<string, object>(); var t = J.Obj(map, Tab);
            if (v == "all") map.Remove(Tab);
            else
            {
                if (t == null) { var g = J.Obj(root, "customCSS"); map[Tab] = t = new Dictionary<string, object> { { "path", J.Str(g, "path") }, { "content", J.Str(g, "content", "") } }; } // 지금 보이는 것에서 시작
                t["enabled"] = v == "tab";
            }
            CssChanged();
        }

        static string CssFilter { get { return "CSS (*.css)\0*.css\0" + Loc.T("모든 파일") + " (*.*)\0*.*\0\0"; } }

        void LoadCss()
        {
            if (FilePicker.IsOpen) { Toast("파일 창이 이미 열려 있어요"); return; }
            FilePicker.OpenFor(Main.PresetDir, CssFilter, Loc.T("CSS 불러오기"), path =>
            {
                try
                {
                    if (new FileInfo(path).Length > CssMax) { Toast("CSS 파일이 너무 커요"); return; }
                    string s = File.ReadAllText(path); var sheet = CssSheet.Of(s);
                    if (sheet == null || sheet.RuleCount == 0) { Toast("CSS 규칙을 찾지 못했어요"); return; }
                    var root = ov.CurrentPreset.Root; var d = new Dictionary<string, object> { { "path", path }, { "content", s } };
                    if (CssScope == "all") root["customCSS"] = d; else { d["enabled"] = true; J.Obj(root, "tabCssOverrides")[Tab] = d; }
                    root["useCustomCSS"] = true; CssChanged();
                    Toast(Loc.F("CSS를 적용했어요: {0} (규칙 {1}개)", Path.GetFileName(path), sheet.RuleCount));
                }
                catch (Exception e) { Toast(Loc.F("불러오지 못했어요: {0}", e.Message)); }
            });
        }

        void SaveCss()
        {
            var d = CssNow(); if (d == null) { Toast("불러온 CSS가 없어요"); return; }
            if (FilePicker.IsOpen) { Toast("파일 창이 이미 열려 있어요"); return; }
            string s = J.Str(d, "content", ""), n = J.Str(d, "path", "") ?? ""; n = n.Substring(n.LastIndexOfAny(new[] { '/', '\\' }) + 1); if (n.Length == 0) n = "custom.css";
            FilePicker.SaveFor(Main.PresetDir, CssFilter, Loc.T("CSS 내보내기"), n, "css", path =>
            {
                try { File.WriteAllText(path, s, new UTF8Encoding(false)); Toast(Loc.F("내보냈어요: {0}", Path.GetFileName(path))); }
                catch (Exception e) { Toast(Loc.F("내보내지 못했어요: {0}", e.Message)); }
            });
        }
    }
}
