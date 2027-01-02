// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using DMNoteKeyViewer.Core;
using UnityEngine;

namespace DMNoteKeyViewer
{
    /// <summary>외곽선 추가: 원래 외곽선 위에 겹쳐 그리는 외곽선들 (ExtraLine). 키·칸·이미지·캠이 같이 써요.</summary>
    public sealed partial class EditorWindow
    {
        /// <summary>stateful: 눌림(돌리는 중) 상태를 따로 정할 수 있는 요소. widthKey·colorKey·gradKey: 원래 외곽선 설정 이름.</summary>
        void LineCards(List<CardDef> cards, Dictionary<string, object> el, bool stateful, string widthKey, float baseWidth, string colorKey, string gradKey)
        {
            bool act = stateful && activeState;
            string key = act ? KeyStyle.ActiveName(ExtraLine.Name) : ExtraLine.Name;
            var list = J.Arr(el, key); var idle = act ? J.Arr(el, ExtraLine.Name) : null;
            var top = new CardDef();
            if (PaintWork.Has(el, act)) top.Rows.Add(new Row { Kind = RK.Toggle, Label = "지운 모양 따라가기", GetB = () => J.Bool(el, PaintWork.FollowKey, true), SetB = v => { if (v) el.Remove(PaintWork.FollowKey); else el[PaintWork.FollowKey] = false; Changed(); } });
            if (act && list == null && idle != null && idle.Count > 0)
            {
                // 따로 정하기 전에는 누르기 전 외곽선이 그대로 보여요
                top.Rows.Add(new Row { Kind = RK.Button, Label = "눌렀을 때 외곽선 따로", Suffix = "정하기", Click = () => { el[key] = Json.Parse(Json.Write(idle)); Changed(); } });
                cards.Add(top); return;
            }
            top.Rows.Add(new Row
            {
                Kind = RK.Button, Label = "외곽선 추가", Suffix = "추가",
                Click = () =>
                {
                    var l = J.Arr(el, key); if (l == null) { l = new List<object>(); el[key] = l; }
                    if (l.Count >= ExtraLine.Max) { Toast(Loc.F("외곽선은 {0}개까지 추가할 수 있어요", ExtraLine.Max)); return; }
                    // 처음 모양: 원래 외곽선의 바깥쪽 절반을 덮어서 두 줄로 보이게, 색은 원래 색과 잘 구분되게
                    float w = J.Num(el, widthKey, baseWidth); var last = l.Count > 0 ? l[l.Count - 1] : null;
                    if (last != null) w = J.Num(last, "width", 2);
                    var under = last != null ? Paint.FromFields(last, "color", "gradient") : Paint.FromFields(el, colorKey, gradKey);
                    if (under == null && baseWidth == 0 && w > 0) under = Paint.Of(RGBA.White); // 이미지·캠 외곽선은 처음 색이 하양
                    var c = under != null ? under.Representative() : RGBA.Transparent;
                    bool bright = c.A > 0.5f && c.R * 0.3f + c.G * 0.59f + c.B * 0.11f > 0.55f;
                    l.Add(new Dictionary<string, object> { { "width", (double)Mathf.Max(1, w <= 0 ? 3 : Mathf.Round(w / 2)) }, { "out", last != null ? (double)J.Num(last, "out", 0) : 0.0 }, { "color", bright ? "#000000" : "#FFFFFF" } });
                    Changed();
                    Toast("외곽선을 추가했어요. 원래 외곽선 위에 그려져요");
                },
            });
            if (act && list != null) top.Rows.Add(new Row { Kind = RK.Button, Label = "외곽선 누르기 전과 같게", Suffix = "되돌리기", Click = () => { el.Remove(key); Changed(); } });
            cards.Add(top);
            if (list == null) return;
            for (int n = list.Count - 1; n >= 0; n--) // 위에 있는 것부터
            {
                var x = list[n] as Dictionary<string, object>; if (x == null) continue;
                int i = n; string id = (act ? "a" : "") + "xl"; var c = new CardDef();
                c.Rows.Add(new Row { Kind = RK.ColorRow, Label = Loc.F("추가 외곽선 {0}", i + 1), Overlay = true, Acc = _ => new CAcc(x, "color", "gradient", RGBA.White, null, null, null) });
                c.Rows.Add(Num(id + "w" + i, "두께", "width", 2, "px", x, 0, 100));
                c.Rows.Add(Num(id + "o" + i, "바깥으로", "out", 0, "px", x, -200, 100));
                c.Rows.Add(new Row { Kind = RK.Button, Label = "이 외곽선", Suffix = "지우기", Click = () => { var l = J.Arr(el, key); if (l != null && l.Remove(x)) { if (l.Count == 0 && !act) el.Remove(key); Changed(); } } });
                cards.Add(c);
            }
        }
    }
}
