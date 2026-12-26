// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using DMNoteKeyViewer.Core;
using UnityEngine;

namespace DMNoteKeyViewer
{
    /// <summary>
    /// 보조키: 누르면 키는 안 눌리고 그 자리에서 노트만 올라와요. [키] 탭에서 어느 키인지 정하고,
    /// [노트] 탭 맨 위에서 [보조키]로 바꾸면 색·이미지·속도를 기본 키와 따로 정해요.
    /// </summary>
    public sealed partial class EditorWindow
    {
        bool subView; // 노트 탭에서 보조키 설정을 보는 중

        /// <summary>지금 고치는 노트가 보조키 것인지.</summary>
        bool SubOpen { get { return subView && selKind == 0 && SubNote.KeyOf(El()) != null; } }

        /// <summary>노트 설정이 들어 있는 곳: 기본 키면 키 자신, 보조키면 그 안의 subNote.</summary>
        Dictionary<string, object> NoteEl() { var el = El(); return SubOpen ? SubNote.Get(el) : el; }

        Row SubKeyRow(Dictionary<string, object> el) { return new Row { Kind = RK.KeyMap, Id = "sub", Label = "보조키 (노트만)" }; }

        /// <summary>노트 탭 맨 위: 기본 키 / 보조키 고르기. 보조키를 안 정했으면 false.</summary>
        bool SubCard(List<CardDef> cards, Dictionary<string, object> own)
        {
            var c = new CardDef();
            c.Rows.Add(new Row
            {
                Kind = RK.Segment, Label = "노트 고르기", Options = Opts("기본 키", "main", "보조키", "sub"),
                GetS = () => subView ? "sub" : "main", SetS = v =>
                {
                    CommitEditIfAny(); CloseSub(); if (pop == Pop.Color) pop = Pop.None;
                    if (v == "sub" && Multi && SubNote.KeyOf(own) == null) { Toast("보조키는 키를 하나씩 골라서 정해요"); return; }
                    subView = v == "sub"; cardsStale = true;
                },
            });
            bool has = SubNote.KeyOf(own) != null;
            if (subView)
            {
                if (!Multi) { c.Rows.Add(SubKeyRow(own)); c.Rows.Add(SubBtn("보조키 매핑 상세", SubPop.SubMapping)); }
                if (has) c.Rows.Add(new Row { Kind = RK.Button, Label = "기본 키와 같게", Suffix = "초기화", Click = () => { CloseSub(); SubNote.CopyFromKey(own); Changed(); Toast("기본 키의 노트 설정을 그대로 가져왔어요"); } });
            }
            cards.Add(c);
            return !subView || has;
        }

        void DrawSubKeyMap(float right, float y, Dictionary<string, object> el)
        {
            var keys = SubNote.KeysOf(el); string key = keys.Count > 0 ? keys[0] : null; bool cap = capturing && captureCb != null && !captureAppend;
            string name = cap ? "키 입력…" : key != null ? KeyLabels.Display(key) + (keys.Count > 1 ? " +" + (keys.Count - 1) : "") : "없음";
            if (key != null && !cap)
            {
                var x = Ui.R(right - 18, y + 7, 18, 18);
                Ui.IconAt(Ui.R(right - 14, y + 11, 10, 10), "close", Ui.Hover(x) ? Ui.Value : Ui.Dim);
                if (Ui.Click(x)) { CloseSub(); SubNote.Clear(el); Changed(); Toast("보조키를 지웠어요. 다시 정하면 설정이 그대로 돌아와요"); return; }
                right -= 22;
            }
            float tw = Mathf.Max(22, Ui.TextWidth(name, 12, true) + 14);
            var r = Ui.R(right - tw, y + 5, tw, 22);
            Ui.Box(r, cap ? Ui.Hex("#3a2f5c") : Ui.Pill, 6, cap ? Ui.Accent : (Color?)null, cap ? 1 : 0);
            Ui.Text(r, name, 12, key != null || cap ? Ui.Value : Ui.Dim, TextAnchor.MiddleCenter, true);
            if (!Ui.Click(r)) return;
            if (cap) { CancelCapture(); return; }
            StartCapture();
            captureCb = SubKeyTaker(false);
        }

        /// <summary>누른 키를 보조키로 받아요. add: 묶음에 더하기, 아니면 (첫) 보조키를 바꾸기.</summary>
        Action<string> SubKeyTaker(bool add)
        {
            int index = selIndex;
            return label =>
            {
                var t = El();
                if (t == null || selKind != 0 || selIndex != index) return;
                foreach (var k in MapKeys()) if (string.Equals(k, label, StringComparison.OrdinalIgnoreCase)) { Toast("이 키에 이미 묶인 키예요"); return; }
                var list = SubNote.KeysOf(t); bool first = SubNote.Get(t) == null, many = !add && list.Count > 1;
                if (list.Contains(label.ToUpperInvariant())) { if (add || many) Toast("이미 묶인 키예요"); return; }
                if (add || list.Count == 0) list.Add(label); else list[0] = label;
                SubNote.SetKeys(t, list, SubNote.MatchAll(t));
                Changed(false);
                string name = KeyLabels.Display(label);
                Toast(first && !subView ? "보조키를 정했어요. [노트] 탭의 [보조키]에서 색을 따로 정할 수 있어요"
                    : add && list.Count > 1 ? Loc.F("{0} 키를 추가했어요", name) : many ? Loc.F("첫 키를 {0}(으)로 바꿨어요", name) : Loc.F("보조키를 {0}(으)로 정했어요", name));
            };
        }

        /// <summary>여러 키를 골라 보조키 노트를 고칠 때: 바뀐 값만, 보조키가 있는 키에만.</summary>
        static void CopySubChange(Dictionary<string, object> before, Dictionary<string, object> el, Dictionary<string, object> to)
        {
            var a = SubNote.Get(before); var b = SubNote.Get(el); var t = SubNote.Get(to);
            if (a == null || b == null || t == null || SubNote.KeyOf(to) == null) return;
            var names = new HashSet<string>(a.Keys); names.UnionWith(b.Keys); names.Remove("key"); names.Remove("keys"); names.Remove("match");
            foreach (var n in names)
            {
                object x, y; bool hx = a.TryGetValue(n, out x), hy = b.TryGetValue(n, out y);
                if (hx == hy && Json.Write(x) == Json.Write(y)) continue;
                if (hy) t[n] = Json.Parse(Json.Write(y)); else t.Remove(n);
            }
        }
    }
}
