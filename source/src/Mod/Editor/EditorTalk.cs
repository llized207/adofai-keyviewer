// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections;
using System.Collections.Generic;
using DMNoteKeyViewer.Core;
using UnityEngine;

namespace DMNoteKeyViewer
{
    /// <summary>짚톡: 말하면 바뀌는 이미지 추가와 설정 줄 (TalkImage).</summary>
    public sealed partial class EditorWindow
    {
        /// <summary>말 안 할 때 → 말할 때 이미지를 차례로 골라요. 두 번째를 취소하면 나중에 오른쪽에서 골라도 돼요.</summary>
        void AddTalk(float cx, float cy)
        {
            if (!Voice.Ok) { Toast("맥에서는 마이크를 쓸 수 없어요"); return; }
            PickImageFile((image, iw, ih) =>
            {
                AddSpriteWith(image, iw, ih, cx, cy, 200, iw > 0 ? Mathf.Max(1, Mathf.Round(200f * ih / iw)) : 200, "이제 말할 때 이미지를 골라 주세요");
                TalkImage.Set(El(), true); TalkMicOn();
                Changed(false);
                PickTalk(true);
            }, "말 안 할 때 이미지 선택");
        }

        /// <summary>직접 짚톡을 켠 거라 마이크도 같이 켜요. 프리셋을 불러온 것만으로는 안 켜져요.</summary>
        void TalkMicOn() { if (!settings.TalkMic && Voice.Ok) { settings.TalkMic = true; Main.SaveSettings(); } }

        void PickTalk(bool talking)
        {
            int index = selIndex; string id = J.Str(El(), "id");
            Action pick = () => PickImageFile((image, iw, ih) =>
            {
                var t = El();
                if (t == null || selKind != 2 || selIndex != index || J.Str(t, "id") != id) return;
                if (talking) TalkImage.SetTalk(t, image, iw, ih); else TalkImage.SetIdle(t, image, iw, ih);
                Changed();
                if (talking) Toast(Voice.Names().Length == 0 ? "연결된 마이크가 없어요" : settings.TalkMic ? "마이크에 말하면 이미지가 바뀌어요" : "마이크를 켜면 말할 때 이미지가 바뀌어요");
            }, talking ? "말할 때 이미지 선택" : "말 안 할 때 이미지 선택");
            if (FilePicker.IsOpen) StartCoroutine(AfterPicker(pick)); else pick(); // 앞의 고르기 창이 다 닫힌 다음에
        }

        static IEnumerator AfterPicker(Action then)
        {
            float until = Time.unscaledTime + 3;
            while (FilePicker.IsOpen && Time.unscaledTime < until) yield return null;
            if (IsOpen) then();
        }

        void BuildTalkCard(List<CardDef> cards, Dictionary<string, object> el)
        {
            if (Multi) return;
            var c = new CardDef(); bool on = TalkImage.On(el);
            c.Rows.Add(new Row
            {
                Kind = RK.Toggle, Label = "짚톡 (말하면 바뀜)", GetB = () => TalkImage.On(el),
                SetB = v =>
                {
                    if (v && !Voice.Ok) { Toast("맥에서는 마이크를 쓸 수 없어요"); return; }
                    CloseSub(); spritePose = -1;
                    TalkImage.Set(el, v); if (v) TalkMicOn();
                    Changed();
                },
            });
            if (on)
            {
                c.Rows.Add(new Row { Kind = RK.Button, Label = "말 안 할 때", Suffix = "고르기", Click = () => PickTalk(false) });
                c.Rows.Add(new Row { Kind = RK.Button, Label = "말할 때", Suffix = string.IsNullOrEmpty(J.Str(TalkImage.Pose(el), "imageOverride")) ? "넣기" : "고르기", Click = () => PickTalk(true) });
                c.Rows.Add(new Row { Kind = RK.Number, Id = "tkj", Label = "말할 때 튀어 오르기", Suffix = "px", GetN = () => TalkImage.Jump(el), SetN = v => { TalkImage.SetJump(el, Mathf.Clamp(v, 0, 500)); Changed(); } });
                c.Rows.Add(Num("tkh", "말 끝나고 유지", "talkHold", TalkImage.Hold, "ms", el, 0, 3000));
            }
            cards.Add(c);
            if (!on) return;

            // 마이크: 이 컴퓨터에만 저장돼요
            var m = new CardDef();
            m.Rows.Add(new Row
            {
                Kind = RK.Toggle, Label = "마이크 켜기", GetB = () => settings.TalkMic,
                SetB = v =>
                {
                    if (v && !Voice.Ok) { Toast("맥에서는 마이크를 쓸 수 없어요"); return; }
                    if (v && Voice.Names().Length == 0) { Toast("연결된 마이크가 없어요"); return; }
                    settings.TalkMic = v; Main.SaveSettings(); cardsStale = true;
                },
            });
            if (settings.TalkMic) { MicRows(m); m.Rows.Add(new Row { Kind = RK.Meter, Label = "지금 소리" }); }
            cards.Add(m);
        }

        /// <summary>마이크 고르기와 감도 (버츄얼과 짚톡이 같은 마이크를 써요).</summary>
        void MicRows(CardDef c)
        {
            c.Rows.Add(new Row
            {
                Kind = RK.Dropdown, Label = "마이크", Options = DeviceOpts("기본 마이크", Voice.Names(), settings.PuppetMicDev),
                GetS = () => settings.PuppetMicDev ?? "", SetS = v => { settings.PuppetMicDev = v; Main.SaveSettings(); cardsStale = true; },
            });
            c.Rows.Add(new Row { Kind = RK.Number, Id = "pmic", Label = "마이크 감도", Suffix = "%", GetN = () => settings.PuppetMicGain, SetN = v => { settings.PuppetMicGain = Mathf.Clamp(v, 10, 1000); Main.SaveSettings(); } });
            c.Rows.Add(new Row { Kind = RK.Toggle, Label = "잡음 제거", GetB = () => settings.PuppetMicClean, SetB = v => { settings.PuppetMicClean = v; Main.SaveSettings(); } });
        }

        float meterNow;

        /// <summary>소리 크기 막대. 하얀 선을 넘으면 말하는 걸로 봐요.</summary>
        void DrawMeter(float right, float y)
        {
            const float w = 112;
            if (!Voice.On) { Ui.TextShrink(Ui.R(right - w - 14, y, w + 14, 32), Voice.Names().Length == 0 ? "연결된 마이크가 없어요" : "마이크를 켜는 중…", 11.5f, 8.5f, Ui.Dim, TextAnchor.MiddleRight); return; }
            if (Event.current.type == EventType.Repaint) meterNow = Mathf.Max(TalkGate.Meter(Voice.Loud), meterNow - Time.unscaledDeltaTime * 1.5f);
            var r = Ui.R(right - w, y + 12, w, 8);
            Ui.Box(r, Ui.Pill, 4);
            if (meterNow > 0.04f) Ui.Box(Ui.R(right - w, y + 12, Mathf.Max(8, w * meterNow), 8), Voice.Talking ? Ui.Accent : Ui.Hex("#5a5a60"), 4);
            Ui.Fill(Ui.R(right - w + w * TalkGate.Meter(TalkGate.OnAt) - 0.75f, y + 9, 1.5f, 14), Color.white);
        }
    }
}
