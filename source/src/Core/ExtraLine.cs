// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;

namespace DMNoteKeyViewer.Core
{
    /// <summary>
    /// 추가 외곽선 (이 모드 전용): 원래 외곽선 위에 겹쳐 그리는 띠. 여러 개면 뒤에 있는 게 위예요.
    /// 요소의 extraBorders (눌림은 activeExtraBorders) = [{ width, out, color, gradient }].
    /// out: 원래 외곽선의 바깥 끝에서 바깥으로 나간 만큼 (px, 음수면 안쪽). 0이면 바깥 끝을 맞춰요.
    /// </summary>
    public sealed class ExtraLine
    {
        public const string Name = "extraBorders"; public const int Max = 8;
        public float Width, Out;
        public Paint Paint;
        /// <summary>바깥 끝에서 이 띠의 안쪽 끝까지 (px, 음수면 안쪽 끝도 바깥에 있어요).</summary>
        public float Depth { get { return Width - Out; } }

        static readonly ExtraLine[] None = new ExtraLine[0];

        public static ExtraLine[] Parse(object list)
        {
            var l = list as List<object>; if (l == null || l.Count == 0) return None;
            var o = new List<ExtraLine>();
            foreach (var e in l)
            {
                var x = new ExtraLine
                {
                    Width = Math.Max(0, Math.Min(100, J.Num(e, "width", 2))), Out = Math.Max(-200, Math.Min(100, J.Num(e, "out", 0))),
                    Paint = Paint.FromFields(e, "color", "gradient") ?? Paint.Of(RGBA.White),
                };
                if (x.Width > 0 && o.Count < Max) o.Add(x);
            }
            return o.Count > 0 ? o.ToArray() : None;
        }

        /// <summary>상자보다 바깥으로 가장 많이 나가는 만큼 (0 이상).</summary>
        public static float Reach(ExtraLine[] l) { float m = 0; foreach (var x in l) m = Math.Max(m, x.Out); return m; }
        /// <summary>안쪽으로 가장 깊이 들어가는 만큼 (0 이상).</summary>
        public static float Deep(ExtraLine[] l) { float m = 0; foreach (var x in l) m = Math.Max(m, x.Depth); return m; }

        /// <summary>
        /// 한 픽셀에 띠를 얹어요. outer·inner: 띠의 바깥 모양과 안쪽 모양이 픽셀을 덮는 비율, k: 이미 그려진 모양이 덮는 비율.
        /// 가장자리 픽셀에서 겹치는 만큼만 가려서, 밑에 있는 외곽선 색이 끝에 비치거나 맞닿은 곳에 틈이 생기지 않아요.
        /// </summary>
        public static PRGBA Lay(PRGBA below, PRGBA c, float outer, float inner, float k)
        {
            float b = outer - inner; if (b <= 0) return below;
            float hide = k > 0 ? Math.Max(0, Math.Min(outer, k) - inner) / k * c.A : 0;
            below = below.Scale(1 - hide); c = c.Scale(b);
            return new PRGBA(below.R + c.R, below.G + c.G, below.B + c.B, below.A + c.A);
        }
    }
}
