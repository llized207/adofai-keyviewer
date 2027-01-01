// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace DMNoteKeyViewer.Core
{
    /// <summary>
    /// 캠 색 필터 (화이트 밸런스·밝기·대비·채도·색조·필터)를 색 행렬 하나로 모아요. 그래서 여러 개를 켜도 그리는 일은 한 번이에요.
    /// 값은 0~1 색 기준: 결과 R = M[0]·r + M[1]·g + M[2]·b + M[3], G는 M[4..7], B는 M[8..11].
    /// </summary>
    public sealed class CamColor
    {
        public readonly float[] M;
        const float Lr = 0.2126f, Lg = 0.7152f, Lb = 0.0722f;

        CamColor(float[] m) { M = m; }

        public static readonly string[] Keys = { "camTemp", "camTint", "camBrightness", "camContrast", "camSaturation", "camHue", "camFilter", "camFilterAmount" };

        /// <summary>바꾼 게 없으면 null.</summary>
        public static CamColor From(object el)
        {
            return Make(J.Num(el, "camTemp", 0) / 100f, J.Num(el, "camTint", 0) / 100f, J.Num(el, "camBrightness", 100) / 100f, J.Num(el, "camContrast", 100) / 100f,
                J.Num(el, "camSaturation", 100) / 100f, J.Num(el, "camHue", 0), J.Str(el, "camFilter", "") ?? "", J.Num(el, "camFilterAmount", 100) / 100f);
        }

        public static CamColor Make(float temp, float tint, float bright, float contrast, float sat, float hue, string filter, float amount)
        {
            temp = Lim(temp, -1, 1); tint = Lim(tint, -1, 1); bright = Lim(bright, 0, 2); contrast = Lim(contrast, 0, 2); sat = Lim(sat, 0, 2); amount = Lim(amount, 0, 1);
            var look = amount > 0 ? Look(filter) : null;
            if (temp == 0 && tint == 0 && bright == 1 && contrast == 1 && sat == 1 && hue % 360 == 0 && look == null) return null;
            var m = Diag(1, 0);
            if (temp != 0 || tint != 0)
            {
                // 색마다 곱해요. 흰색의 밝기는 그대로 두고 색만 옮겨요
                float r = P2(0.5f * temp + 0.25f * tint), g = P2(-0.5f * tint), b = P2(-0.5f * temp + 0.25f * tint), y = Lr * r + Lg * g + Lb * b;
                m = new[] { r / y, 0, 0, 0, 0, g / y, 0, 0, 0, 0, b / y, 0 };
            }
            m = Then(m, Diag(bright * contrast, 0.5f * (1 - contrast)));
            if (sat != 1) m = Then(m, Sat(sat));
            if (hue % 360 != 0) m = Then(m, Hue(hue));
            if (look != null) { var id = Diag(1, 0); for (int i = 0; i < 12; i++) look[i] = id[i] + (look[i] - id[i]) * amount; m = Then(m, look); }
            return new CamColor(m);
        }

        static float[] Look(string name)
        {
            switch (name)
            {
                case "mono": return Sat(0);
                case "sepia": return new[] { 0.393f, 0.769f, 0.189f, 0, 0.349f, 0.686f, 0.168f, 0, 0.272f, 0.534f, 0.131f, 0 };
                case "vintage": return new[] { 0.82f, 0.12f, 0.02f, 0.06f, 0.06f, 0.78f, 0.04f, 0.05f, 0.05f, 0.14f, 0.58f, 0.1f };
                case "vivid": return Then(Sat(1.4f), Diag(1.12f, -0.06f));
                case "invert": return Diag(-1, 1);
                default: return null;
            }
        }

        static float[] Diag(float k, float add) { return new[] { k, 0, 0, add, 0, k, 0, add, 0, 0, k, add }; }

        static float[] Sat(float s)
        {
            float r = Lr * (1 - s), g = Lg * (1 - s), b = Lb * (1 - s);
            return new[] { r + s, g, b, 0, r, g + s, b, 0, r, g, b + s, 0 };
        }

        /// <summary>CSS hue-rotate와 같은 식.</summary>
        static float[] Hue(float deg)
        {
            float c = (float)Math.Cos(deg * Math.PI / 180), s = (float)Math.Sin(deg * Math.PI / 180);
            return new[]
            {
                0.213f + c * 0.787f - s * 0.213f, 0.715f - c * 0.715f - s * 0.715f, 0.072f - c * 0.072f + s * 0.928f, 0,
                0.213f - c * 0.213f + s * 0.143f, 0.715f + c * 0.285f + s * 0.140f, 0.072f - c * 0.072f - s * 0.283f, 0,
                0.213f - c * 0.213f - s * 0.787f, 0.715f - c * 0.715f + s * 0.715f, 0.072f + c * 0.928f + s * 0.072f, 0,
            };
        }

        /// <summary>a를 한 다음 b.</summary>
        static float[] Then(float[] a, float[] b)
        {
            var o = new float[12];
            for (int y = 0; y < 3; y++)
                for (int x = 0; x < 4; x++)
                    o[y * 4 + x] = b[y * 4] * a[x] + b[y * 4 + 1] * a[4 + x] + b[y * 4 + 2] * a[8 + x] + (x == 3 ? b[y * 4 + 3] : 0);
            return o;
        }

        public bool Same(CamColor o)
        {
            if (o == null) return false;
            for (int i = 0; i < 12; i++) if (M[i] != o.M[i]) return false;
            return true;
        }

        public float[] Apply(float r, float g, float b)
        {
            return new[] { M[0] * r + M[1] * g + M[2] * b + M[3], M[4] * r + M[5] * g + M[6] * b + M[7], M[8] * r + M[9] * g + M[10] * b + M[11] };
        }

        /// <summary>
        /// 화면 전체의 평균이 회색이 되는 색온도·틴트 (-100~100). rgb: 뽑은 점들의 r, g, b (0~1) 차례로.
        /// 너무 밝거나 어두운 점은 색이 뭉개져서 빼요. 쓸 점이 모자라면 false.
        /// </summary>
        public static bool Auto(float[] rgb, out float temp, out float tint)
        {
            temp = tint = 0; double r = 0, g = 0, b = 0; int n = 0, all = rgb.Length / 3;
            for (int i = 0; i + 2 < rgb.Length; i += 3)
            {
                float hi = Math.Max(rgb[i], Math.Max(rgb[i + 1], rgb[i + 2])), lo = Math.Min(rgb[i], Math.Min(rgb[i + 1], rgb[i + 2]));
                if (hi > 0.97f || hi < 0.08f || lo < 0.01f) continue;
                r += rgb[i]; g += rgb[i + 1]; b += rgb[i + 2]; n++;
            }
            if (n < 8 || n < all / 10) return false;
            temp = (float)Math.Round(Lim((float)Math.Log(b / r, 2), -1, 1) * 100);
            tint = (float)Math.Round(Lim((float)(Math.Log(g / Math.Sqrt(r * b), 2) / 0.75), -1, 1) * 100);
            return true;
        }

        static float P2(float v) { return (float)Math.Pow(2, v); }
        static float Lim(float v, float a, float b) { return v < a ? a : v > b ? b : v; }
    }
}
