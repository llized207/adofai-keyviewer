// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026-2027 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using UnityEngine;
using DMNoteKeyViewer.Core;

namespace DMNoteKeyViewer
{
    /// <summary>그리기 창의 [일자로 그리기]: 붓마다 누른 곳에서 뗀 곳까지 곧은 선 하나. Shift는 가로·세로·대각선에 딱 맞게 (꺼져 있어도 누르고 시작하면 돼요).</summary>
    public sealed partial class EditorWindow
    {
        bool lineOn;                 // 패널의 스위치
        bool lineNow, lineDirty, lineSnap; // 지금 획이 일자인지 / 다시 그려야 하는지 / Shift
        Vector2 lineA, lineB;        // 이미지 px (긋는 동안 확대해도 그대로)

        static bool LineTool(PT t) { return IsBrush(t) || t == PT.Pixel; }

        void LineRow(float x, ref float y, float w) { NukToggle(x, ref y, w, "일자로 그리기", ref lineOn); }

        void LineDown(Event e, Vector2 q)
        {
            lineNow = lineOn || e.shift; lineDirty = false; lineSnap = e.shift;
            if (!lineNow) return;
            bool dot = ptool == PT.Pixel, crisp = IsBrush(ptool) && PaintDoc.IsCrisp(BrushHard);
            lineA = lineB = new Vector2(StraightLine.Start(q.x, dot ? pixCell : 0, crisp, BrushSize), StraightLine.Start(q.y, dot ? pixCell : 0, crisp, BrushSize));
        }

        void LineDrag(Event e, Vector2 q) { lineB = q; lineSnap = e.shift; lineDirty = true; }

        Vector2 LineEnd { get { float x = lineB.x, y = lineB.y; if (lineSnap) StraightLine.Snap(lineA.x, lineA.y, ref x, ref y); return new Vector2(x, y); } }

        /// <summary>한 화면에 한 번만 다시 그려요 (마우스가 아주 자주 움직여도).</summary>
        void LineDraw(bool last)
        {
            if (!lineNow || !lineDirty && !last) return;
            lineDirty = false; var b = LineEnd;
            if (pDrag == NukDrag) { if (nukPts != null) { nukPts.Clear(); nukPts.Add(lineA.x); nukPts.Add(lineA.y); nukPts.Add(b.x); nukPts.Add(b.y); } }
            else if (pDrag == 1) paint.Only(lineA.x, lineA.y, b.x, b.y, last);
        }
    }
}
