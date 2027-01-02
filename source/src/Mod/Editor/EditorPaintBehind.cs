// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026-2027 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using DMNoteKeyViewer.Core;
using UnityEngine;

namespace DMNoteKeyViewer
{
    /// <summary>키 그림 그리기의 뒷배경: 키 아래에 깔린 이미지·캠·다른 키를 제자리에 보여 줘요. 보기만 되고 그림에는 안 들어가요.</summary>
    public sealed partial class EditorWindow
    {
        /// <summary>캔버스가 키 상자와 똑같은 그림인지 (자리를 맞출 수 있을 때만 보여요).</summary>
        bool HasBehind
        {
            get
            {
                if (paint == null || paintEl == null || paintKey < 0 || anim != null || Sc == null) return false;
                return (lookFor == paint || J.Str(paintEl, paintKey == 1 ? "activeImageFit" : "idleImageFit", J.Str(paintEl, "imageFit")) == "fill") && Sc.AnyBelow(paintEl);
            }
        }

        void BehindDraw(Rect clip)
        {
            if (!settings.PaintBehind || !HasBehind) return;
            var sc = Sc; float s = Mathf.Max(1, J.Num(paintEl, "width", 60)) / paint.W; // 그림 1px = 키 몇 px
            var o = PToScr((sc.Layout.OffsetX - J.Num(paintEl, "dx", 0)) / s, (sc.Layout.OffsetY - J.Num(paintEl, "dy", 0)) / s);
            bool notes = sc.NotesEnabled; sc.NotesEnabled = false; sc.PressVisible = false; sc.Below = paintEl;
            GUI.BeginClip(clip); renderer.ScreenOffset = clip.position; renderer.ScreenClip = clip;
            try { renderer.Draw(sc, InputHook.Now, o.x - clip.x, o.y - clip.y, pz / s, 1f); }
            finally { sc.NotesEnabled = notes; sc.PressVisible = true; sc.Below = null; GUI.EndClip(); }
        }

        /// <summary>레이어 목록 맨 아래 줄. 눈을 누르면 켜고 꺼요.</summary>
        void BehindRow(float x, float y, float w, float rowH)
        {
            var r = Ui.R(x, y, w, rowH - 2); bool on = settings.PaintBehind;
            Ui.Box(r, !Ui.Blocked && Ui.Hover(r) ? Ui.Hex("#28282b") : Ui.Card, 6);
            Ui.IconAt(Ui.R(x + 7, y + 6.5f, 15, 15), "eye", on ? Ui.Icon : Ui.Hex("#5a5a5e")); if (!on) Ui.Fill(Ui.R(x + 6, y + 13.5f, 17, 1.4f), Ui.Hex("#9a9aa0"));
            Ui.TextFit(Ui.R(x + 32, y, w - 58, rowH - 2), "뒷배경", 12, on ? Ui.Value : Ui.Dim);
            Ui.IconAt(Ui.R(x + w - 21, y + 7.5f, 13, 13), "lock", Ui.Dim);
            if (Ui.Click(Ui.R(x + 2, y + 2, 26, rowH - 6))) { settings.PaintBehind = !on; Main.SaveSettings(); return; }
            if (pDrag == 0 && Ui.Click(r)) Toast("뒷배경은 보기만 돼요. 그림에는 안 들어가요");
        }
    }
}
