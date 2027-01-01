// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026-2027 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using DMNoteKeyViewer.Core;
using UnityEngine;

namespace DMNoteKeyViewer
{
    /// <summary>그림판에서 고른 그림 돌리기: 위쪽 둥근 손잡이를 끌거나 패널 버튼. 처음 조각에서 다시 돌려서 여러 번 돌려도 안 뭉개져요.</summary>
    public sealed partial class EditorWindow
    {
        const int SelSpin = -6; // pDrag: 고른 곳을 돌리는 중
        PaintPiece spinBase, spinRaster, spinOut, spinTmp; int[] spinBox, spinOutBox; // 돌리기 전 조각과 네모 / 마지막으로 돌린 결과
        float spinRot, spinNow, spinAng0; bool spinDirty;

        /// <summary>둥근 손잡이 자리: 네모 위쪽, 안 보이면 아래쪽.</summary>
        Vector2 SpinAt(Rect view)
        {
            var a = SelGripAt(1); var b = SelGripAt(6); float o = 24 * K; var p = new Vector2(a.x, a.y - o);
            if (p.y < view.y + 10 * K) p = new Vector2(b.x, b.y + o);
            return new Vector2(Mathf.Clamp(p.x, view.x + 12 * K, view.xMax - 12 * K), Mathf.Clamp(p.y, view.y + 12 * K, view.yMax - 12 * K));
        }

        /// <summary>지금 고른 조각을 돌릴 준비. 방금 돌린 것이면 처음 조각에서 이어서.</summary>
        bool SpinStart()
        {
            if (!TakePiece()) return false;
            var b = selPieceBox;
            if (selPiece == spinOut && spinOutBox != null && b[2] - b[0] == spinOutBox[2] - spinOutBox[0] && b[3] - b[1] == spinOutBox[3] - spinOutBox[1])
            {
                int dx = b[0] - spinOutBox[0], dy = b[1] - spinOutBox[1]; // 그사이 옮긴 만큼
                spinBox = new[] { spinBox[0] + dx, spinBox[1] + dy, spinBox[2] + dx, spinBox[3] + dy };
            }
            else { spinBase = selPiece; spinBox = (int[])b.Clone(); spinRot = 0; }
            spinOutBox = (int[])b.Clone();
            if ((long)(spinBox[2] - spinBox[0]) * (spinBox[3] - spinBox[1]) > 24000000) { Toast("그림이 너무 커서 돌릴 수 없어요. 크기를 줄이고 해 주세요"); return false; }
            spinRaster = spinBase.Sized(spinBox[2] - spinBox[0], spinBox[3] - spinBox[1], selCrisp); spinNow = spinRot; spinTmp = null; spinDirty = false;
            return true;
        }

        Vector2 SpinCenter { get { return PToScr((spinBox[0] + spinBox[2]) / 2f, (spinBox[1] + spinBox[3]) / 2f); } }

        bool SpinDown(Vector2 m, Rect view)
        {
            if ((SpinAt(view) - m).magnitude > 12 * K) return false;
            if (!LayerOn() || !SpinStart()) return true;
            var d = m - SpinCenter; spinAng0 = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg; pDrag = SelSpin;
            return true;
        }

        void SpinDrag(Event e, Vector2 m)
        {
            var d = m - SpinCenter; if (d.sqrMagnitude < 4) return;
            float r = spinRot + Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg - spinAng0, q = Mathf.Round(r / 90f) * 90f;
            r = e.shift ? Mathf.Round(r / 15f) * 15f : Mathf.Abs(r - q) < 2.5f ? q : Mathf.Round(r * 2f) / 2f; // 똑바른 곳엔 살짝 붙어요
            r = NormDeg(r); if (r == spinNow) return;
            spinNow = r; spinDirty = true;
        }

        /// <summary>아주 큰 그림은 끄는 동안만 거칠게 (놓으면 곱게).</summary>
        bool Huge { get { return spinRaster != null && (long)spinRaster.W * spinRaster.H > 1000000; } }

        /// <summary>한 화면에 한 번만 다시 돌려 그려요.</summary>
        void SpinDraw(bool last = false)
        {
            if (!spinDirty || spinRaster == null) return;
            spinDirty = false; int[] to; spinTmp = spinRaster.Turn(spinNow, (spinBox[0] + spinBox[2]) / 2f, (spinBox[1] + spinBox[3]) / 2f, selCrisp || !last && Huge, out to);
            selTo = to; paint.ScaleTo(selMask, selBox, spinTmp, to, true);
        }

        void SpinEnd(bool keep)
        {
            if (keep) { spinDirty |= Huge && selTo != null; SpinDraw(true); } spinDirty = false;
            var to = selTo; var p = spinTmp; selTo = null; spinTmp = null; spinRaster = null;
            if (!paint.Cur.Doc.Moving) return;
            keep &= to != null && p != null && spinNow != spinRot;
            var was = paint.Cur.Shape; paint.EndMove(keep);
            if (!keep) return;
            if (was != null && paint.Cur.Shape == null) TurnedNote(was);
            var back = selMask; SetSel(p.Mask(to, paint.W, paint.H, true)); KeepPiece(p, to);
            spinOut = p; spinOutBox = (int[])to.Clone(); spinRot = spinNow;
            selBack = back; selBackAt = paint.UndoCount;
        }

        /// <summary>패널 버튼: 지금에서 deg만큼 더.</summary>
        void SpinBy(float deg)
        {
            if (selMask == null || paint.Busy || !LayerOn() || !SpinStart()) return;
            spinNow = NormDeg(spinRot + deg); spinDirty = true; SpinEnd(true);
        }

        void SpinRow(float x, ref float y, float w, bool has)
        {
            Ui.Text(Ui.R(x, y, w, 18), "회전", 12, Ui.Label, TextAnchor.MiddleLeft, true);
            if (pDrag == SelSpin) Ui.Text(Ui.R(x, y, w, 18), SpinText, 12, Ui.Value, TextAnchor.MiddleRight);
            y += 22;
            var t = new[] { "-90°", "-15°", "+15°", "+90°" }; var v = new[] { -90f, -15f, 15f, 90f };
            for (int i = 0; i < 4; i++) if (PBtn(x + i * 48, y, 44, 26, t[i], false, has)) { SpinBy(v[i]); break; }
            y += 32;
        }

        string SpinText { get { return spinNow.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "°"; } }

        /// <summary>돌리는 중인 기울어진 네모.</summary>
        void SpinLines(Rect view)
        {
            var c = SpinCenter; float hw = (spinBox[2] - spinBox[0]) * pz / 2, hh = (spinBox[3] - spinBox[1]) * pz / 2; var q = new Vector2[4];
            for (int i = 0; i < 4; i++) q[i] = c + Rot(new Vector2(i == 0 || i == 3 ? -hw : hw, i < 2 ? -hh : hh), spinNow);
            for (int pass = 0; pass < 2; pass++)
            {
                GL.Color(pass == 0 ? new Color(0, 0, 0, 0.75f) : Color.white); var o = pass == 0 ? Vector2.one : Vector2.zero;
                for (int i = 0; i < 4; i++) PLine(view, q[i] + o, q[(i + 1) % 4] + o);
            }
        }

        /// <summary>손잡이, 돌리는 중엔 각도.</summary>
        void SpinView(Rect view)
        {
            if (pDrag == SelSpin)
            {
                var m = Event.current.mousePosition; float bw = Ui.TextWidth(SpinText, 11, true) * K + 14 * K;
                var r = new Rect(Mathf.Clamp(m.x + 14 * K, view.x, view.xMax - bw), Mathf.Clamp(m.y + 10 * K, view.y, view.yMax - 20 * K), bw, 20 * K);
                Ui.Box(r, Ui.Accent, 6); Ui.Text(r, SpinText, 11, Color.white, TextAnchor.MiddleCenter, true);
                return;
            }
            if (!SelGrips() || pDrag != 0) return;
            var p = SpinAt(view); var ic = new Rect(p.x - 10 * K, p.y - 10 * K, 20 * K, 20 * K);
            Ui.Box(ic, (Event.current.mousePosition - p).magnitude <= 12 * K ? Ui.Accent : Ui.Hex("#1d1d1f"), 10, Ui.Accent, 1.5f);
            Ui.IconAt(new Rect(ic.x + 4 * K, ic.y + 4 * K, 12 * K, 12 * K), "rotate", Color.white);
        }
    }
}
