// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026-2027 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;

namespace DMNoteKeyViewer.Core
{
    /// <summary>
    /// 이미지가 없는 키를 그림판에서 고치기: 지금 보이는 면과 글자를 레이어로 만들고,
    /// 기본 모습을 고치면 눌린 모습에도 같은 수정을 옮겨요.
    /// </summary>
    public static class KeyPaint
    {
        /// <summary>그림판에서 만든 면 그림의 이름. 그 그림을 쓰는 동안은 배경·테두리·CSS를 또 그리지 않아요 (그림 안에 이미 있어서).</summary>
        public static string Mark(bool active) { return active ? "activePainted" : "idlePainted"; }

        /// <summary>w×h 그림에 키 상자만 (그림자·추가 외곽선은 키가 계속 그려요).</summary>
        public static byte[] Face(FaceStyle look, float kw, float kh, int w, int h)
        {
            var px = new byte[w * h * 4]; var f = (FaceStyle)look.Copy(); if (f.Work != null) { f.Opacity = f.Work.Base; f.Work = null; } f.Shadow = null; f.Lines = new ExtraLine[0]; f.Invisible = false;
            if (look.Invisible) return px;
            float s = w / kw; var b = KeyBaker.Bake(f, kw, kh, s, null, 2); if (b == null) return px;
            int off = (int)Math.Round(b.PadX * s), cw = b.Canvas.W, ch = b.Canvas.H; var all = b.Canvas.ToRgba32(false);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int sx = x + off, sy = y + off; if (sx >= cw || sy >= ch) continue; int a = (sy * cw + sx) * 4, o = (y * w + x) * 4;
                    px[o] = all[a]; px[o + 1] = all[a + 1]; px[o + 2] = all[a + 2]; px[o + 3] = f.Opacity < 1 ? (byte)(all[a + 3] * f.Opacity + 0.5f) : all[a + 3];
                }
            return px;
        }

        /// <summary>달라진 픽셀 비율 (0~1).</summary>
        public static float Changed(byte[] a, byte[] b)
        {
            int n = 0; for (int i = 0; i < a.Length; i += 4) if (Math.Abs(a[i + 3] - b[i + 3]) > 2 || b[i + 3] > 0 && (Math.Abs(a[i] - b[i]) > 2 || Math.Abs(a[i + 1] - b[i + 1]) > 2 || Math.Abs(a[i + 2] - b[i + 2]) > 2)) n++;
            return n / (float)Math.Max(1, a.Length / 4);
        }

        /// <summary>그린 그림에서 원래 바탕을 짐작해요: 줄(가로 또는 세로)마다 제일 많은 색. shape = 꽉 찬 바탕 (모서리 모양). 그라데이션 배경도 찾아요.</summary>
        public static byte[] Guess(byte[] p, byte[] shape, int w, int h, bool columns)
        {
            var o = new byte[p.Length]; int lines = columns ? w : h, len = columns ? h : w; var c = new Dictionary<int, int>();
            for (int l = 0; l < lines; l++)
            {
                c.Clear(); int top = 0, best = 0;
                for (int k = 0; k < len; k++) { int i = (columns ? k * w + l : l * w + k) * 4; if (p[i + 3] == 0) continue; int v = p[i] | p[i + 1] << 8 | p[i + 2] << 16 | p[i + 3] << 24, n; c.TryGetValue(v, out n); c[v] = ++n; if (n > top) { top = n; best = v; } }
                for (int k = 0; k < len; k++) { int i = (columns ? k * w + l : l * w + k) * 4; o[i] = (byte)best; o[i + 1] = (byte)(best >> 8); o[i + 2] = (byte)(best >> 16); o[i + 3] = (byte)(((best >> 24) & 255) * shape[i + 3] / 255); }
            }
            return o;
        }

        /// <summary>제일 많이 쓰인 색.</summary>
        public static RGBA Common(byte[] p)
        {
            var c = new Dictionary<int, int>(); int top = 0, best = 0;
            for (int i = 0; i < p.Length; i += 4) { if (p[i + 3] == 0) continue; int k = p[i] | p[i + 1] << 8 | p[i + 2] << 16 | p[i + 3] << 24, n; c.TryGetValue(k, out n); c[k] = ++n; if (n > top) { top = n; best = k; } }
            return new RGBA((best & 255) / 255f, (best >> 8 & 255) / 255f, (best >> 16 & 255) / 255f, (best >> 24 & 255) / 255f);
        }

        static byte B(float v) { return (byte)Math.Max(0, Math.Min(255, v * 255 + 0.5f)); }

        /// <summary>키 글자 한 줄 (자리는 키 왼쪽 위 기준) → 그림판 텍스트. s = 그림 px / 키 px.</summary>
        public static PaintShape Text(DrawCmd c, float s)
        {
            PaintStop[] st = null; float ang = 0;
            if (c.TextGrad != null && c.TextGrad.Stops.Count > 1)
            {
                ang = c.TextGrad.Angle; st = new PaintStop[c.TextGrad.Stops.Count];
                for (int i = 0; i < st.Length; i++) { var q = c.TextGrad.Stops[i]; st[i] = new PaintStop { P = q.Pos, R = B(q.Color.R), G = B(q.Color.G), B = B(q.Color.B), T = (byte)(255 - B(q.Color.A)) }; }
            }
            var t = PaintShape.NewText(c.Text, c.Font, c.Weight > 0 ? c.Weight : c.Bold ? 700 : 400, c.FontSize * s, 0, 0, 0, new PaintFill(B(c.Tint.R), B(c.Tint.G), B(c.Tint.B), st, ang, (byte)(255 - B(c.Tint.A))));
            if (c.Line != null && c.Line.Width > 0) t = t.With(1, new PaintFill(B(c.Line.Color.R), B(c.Line.Color.G), B(c.Line.Color.B))).Outline(c.Line.Width * s, false);
            if (c.Shadow != null) { var q = c.Shadow.Color; t = t.With(2, new PaintFill(B(q.R), B(q.G), B(q.B))).Shade(q.A, c.Shadow.Blur * s, (int)Math.Round(c.Shadow.OffsetX * s), (int)Math.Round(c.Shadow.OffsetY * s)); }
            return t.Box((float)Math.Round((c.X + c.W / 2) * s - t.W / 2), (float)Math.Round((c.Y + c.H / 2) * s - t.H / 2), 0, 0);
        }

        /// <summary>고친 바탕(now)을 다른 모습(other)으로: 처음(was)과 달라진 픽셀만 그대로 옮겨요.</summary>
        public static byte[] Carry(byte[] was, byte[] now, byte[] other)
        {
            var o = (byte[])other.Clone();
            for (int i = 0; i + 3 < o.Length; i += 4)
                if (was[i] != now[i] || was[i + 1] != now[i + 1] || was[i + 2] != now[i + 2] || was[i + 3] != now[i + 3]) { o[i] = now[i]; o[i + 1] = now[i + 1]; o[i + 2] = now[i + 2]; o[i + 3] = now[i + 3]; }
            return o;
        }
    }
}
