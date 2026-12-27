// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;

namespace DMNoteKeyViewer.Core
{
    /// <summary>픽셀 찍기의 칸 크기. 절반·두 배로만 바꿔서, 크기를 바꿔도 먼저 찍은 칸과 언제나 줄이 맞아요.</summary>
    public static unsafe class PixelGrid
    {
        public const int Max = 100, Start = 16;
        const int Loose = 40; // 이것보다 큰 칸만 나오면 칸 그림이 아니라 큰 네모 하나일 때가 많아요

        public static bool CanHalf(int c) { return c > 1 && c % 2 == 0; } // 홀수를 반으로 나누면 칸이 안 맞아요
        public static bool CanDouble(int c) { return c * 2 <= Max; }
        public static int Step(int c, int dir) { return dir < 0 ? (CanHalf(c) ? c / 2 : c) : CanDouble(c) ? c * 2 : c; }

        /// <summary>두 배씩 키웠을 때 가장 큰 칸.</summary>
        public static int Top(int c) { while (CanDouble(c)) c *= 2; return c; }

        static int Gcd(int a, int b) { while (b != 0) { int t = a % b; a = b; b = t; } return a; }

        /// <summary>그림이 몇 px 칸으로 찍혀 있는지: 색이 바뀌는 자리들의 최대공약수. 칸 그림이 아니면 1, 한 색뿐이면 0.</summary>
        public static int Of(byte[] rgba, int w, int h)
        {
            int g = 0;
            fixed (byte* p = rgba)
            {
                uint* px = (uint*)p;
                for (int y = 0; y < h; y++)
                {
                    uint* r = px + (long)y * w; bool turned = y == 0;
                    for (int x = 0; x < w; x++)
                    {
                        if (x > 0 && !Same(r[x], r[x - 1]) && (g = Gcd(x, g)) == 1) return 1;
                        if (!turned && !Same(r[x], r[x - w])) { turned = true; if ((g = Gcd(y, g)) == 1) return 1; }
                    }
                }
            }
            return g;
        }

        static bool Same(uint a, uint b) { return a == b || (a >> 24) == 0 && (b >> 24) == 0; } // 투명한 데는 색이 달라도 같아요

        /// <summary>이미 찍힌 그림(레이어들의 칸 크기)에 줄이 맞는 칸 크기. 지금 크기가 맞으면 그대로 둬요.</summary>
        public static int Fit(int now, IEnumerable<int> found)
        {
            int g = 0;
            foreach (var f in found) if (f > 1) g = Gcd(g, f); // 사진처럼 칸이 없는 레이어는 빼요
            if (g <= 1 || g % now == 0) return now;
            for (int c = now; c % g == 0; c /= 2) { if (c == g) return now; if (c % 2 != 0) break; }
            while (g > Max) { if (g % 2 != 0) return now; g /= 2; }
            // 절반·두 배로 갈 수 있는 크기 중에 지금과 가장 비슷한 것
            while (g > now && CanHalf(g) && g - now > now - g / 2) g /= 2;
            while (g < now && CanDouble(g) && now - g > g * 2 - now) g *= 2;
            return g > Loose ? now : g;
        }
    }
}
