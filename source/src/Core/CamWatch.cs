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

        float stale, good;
        /// <summary>요즘 다시 켠 횟수. 1분 동안 잘 나오면 0으로.</summary>
        public int Tries { get; private set; }
        /// <summary>켠 뒤로 영상이 한 번이라도 왔는지.</summary>
        public bool Fed { get; private set; }

        /// <summary>캠을 막 켰을 때.</summary>
        public void Started() { stale = good = 0; Fed = false; }

        /// <summary>매 프레임. 지금 다시 켜야 하면 true.</summary>
        public bool Step(float dt, bool updated)
        {
            dt = Math.Max(0, Math.Min(dt, 0.1f)); // 곡을 불러오며 게임이 멈춘 시간은 캠이 멈춘 걸로 안 쳐요
            if (updated)
            {
                stale = 0; Fed = true; good += dt;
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
