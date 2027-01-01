// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026-2027 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace DMNoteKeyViewer.Core
{
    /// <summary>일자로 그리기: 시작점에서 끝점까지 곧은 선 하나.</summary>
    public static class StraightLine
    {
        /// <summary>끝점을 가로·세로·대각선(45°) 가운데 가장 가까운 쪽으로 맞춰요.</summary>
        public static void Snap(float x0, float y0, ref float x1, ref float y1)
        {
            float dx = x1 - x0, dy = y1 - y0, ax = Math.Abs(dx), ay = Math.Abs(dy);
            const float T = 0.41421356f; // tan 22.5°
            if (ay <= ax * T) y1 = y0;
            else if (ax <= ay * T) x1 = x0;
            else { float k = (ax + ay) / 2; x1 = x0 + (dx < 0 ? -k : k); y1 = y0 + (dy < 0 ? -k : k); }
        }

        /// <summary>시작점을 실제로 칠해질 칸 가운데로 (대각선이 한 칸씩 똑바로 이어지게). cell 0 = 둥근 붓.</summary>
        public static float Start(float v, int cell, bool crisp, float size)
        {
            if (cell > 0) return ((float)Math.Floor(v / cell) + 0.5f) * cell;
            return crisp ? PaintDoc.Snap(v, PaintDoc.Wide(size)) : v;
        }
    }
}
