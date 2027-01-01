// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace DMNoteKeyViewer.Core
{
    /// <summary>
    /// 캠이 멈췄는지 보고, 언제 다시 켤지 정해요. 다시 켤 때마다 게임이 잠깐 멈칫해서, 계속 끊기는 캠은 점점 드물게 켜요.
    /// </summary>
    public sealed class CamWatch
    {
        static readonly float[] Waits = { 3, 10, 30, 60, 60, 60 };
        const float Warm = 10, Healthy = 60;

        float stale, good; bool poked;
        /// <summary>영상이 안 온 시간 (초). 게임이 통째로 멈춘 시간은 빼고.</summary>
        public float Stale { get { return stale; } }
        /// <summary>요즘 다시 켠 횟수. 1분 동안 잘 나오면 0으로.</summary>
        public int Tries { get; private set; }
        /// <summary>켠 뒤로 영상이 한 번이라도 왔는지.</summary>
        public bool Fed { get; private set; }

        /// <summary>캠을 막 켰을 때.</summary>
        public void Started() { stale = good = 0; Fed = poked = false; }

        /// <summary>잘 나오던 영상이 막 끊겼을 때 한 번만 true: 통째로 다시 켜기 전에 재생만 이어 봐요 (게임 화면이 바뀔 때).</summary>
        public bool Poke()
        {
            if (!Fed || poked || stale < 0.7f) return false;
            return poked = true;
        }

        /// <summary>매 프레임. 지금 다시 켜야 하면 true.</summary>
        public bool Step(float dt, bool updated)
        {
            dt = Math.Max(0, Math.Min(dt, 0.1f)); // 곡을 불러오며 게임이 멈춘 시간은 캠이 멈춘 걸로 안 쳐요
            if (updated)
            {
                stale = 0; Fed = true; poked = false; good += dt;
                if (good > Healthy) Tries = 0;
                return false;
            }
            stale += dt; if (stale < 1) good += dt; // (게임이 캠보다 프레임이 많으니 사이사이는 정상)
            if (!Fed && Tries == 0) return false;   // 처음부터 안 온 캠은 다른 프로그램이 쓰는 중이라 다시 켜도 소용없어요
            if (Tries >= Waits.Length || stale < (Fed ? Waits[Tries] : Math.Max(Warm, Waits[Tries]))) return false;
            Tries++; stale = good = 0;
            return true;
        }
    }
}

namespace DMNoteKeyViewer.Core
{
    /// <summary>
    /// 캠이 진짜 영상 대신 빈 화면을 보내는지: 군데군데 뽑은 색으로 봐요.
    /// 형식이 안 맞는 캠(DroidCam 같은 가상 캠)은 검은색뿐 아니라 초록·주황 한 가지 색으로 채워 보내요. 진짜 캠은 잡티가 있어서 색이 다 똑같지 않아요.
    /// </summary>
    public static class CamBlank
    {
        public const int Real = 0, Black = 1, Flat = 2;

        /// <summary>rgb: 뽑은 점들의 r, g, b (0~255) 차례로.</summary>
        public static int Of(int[] rgb)
        {
            bool dark = true, flat = true;
            for (int i = 0; i + 2 < rgb.Length; i += 3)
            {
                if ((rgb[i] + rgb[i + 1] + rgb[i + 2]) / 3 > 6) dark = false;
                for (int k = 0; k < 3; k++) if (Math.Abs(rgb[i + k] - rgb[k]) > 2) flat = false;
            }
            return rgb.Length < 6 ? Real : dark ? Black : flat ? Flat : Real;
        }
    }
}
