// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Reflection;
using System.Threading;
using DMNoteKeyViewer.Core;

namespace DMNoteKeyViewer
{
    /// <summary>마이크 소리를 다른 스레드에서 잡음 제거 (VoiceClean)에 넣고, 사람 목소리의 크기만 돌려줘요. 소리는 어디에도 남기지 않아요.</summary>
    public sealed class MicClean
    {
        static byte[] model; static bool failed;

        /// <summary>쓸 수 있는지 (모델은 dll 안에 있어요).</summary>
        public static bool Ok
        {
            get
            {
                if (model != null || failed) return model != null;
                try
                {
                    using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("rnnoise.bin"))
                    using (var m = new MemoryStream()) { s.CopyTo(m); new VoiceClean(m.ToArray()); model = m.ToArray(); }
                }
                catch (Exception e) { failed = true; Main.Log("잡음 제거를 쓸 수 없어요: " + e.Message); }
                return model != null;
            }
        }

        // 48kHz로 맞춘 소리를 담는 고리 (0.5초). 넘치면 오래된 것부터 버려요
        const int Size = 24000;
        readonly float[] ring = new float[Size]; int head, count;
        readonly object gate = new object();
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        volatile bool stop; float peak, now;
        double phase; float prev; // 다른 주파수의 마이크를 48kHz로

        public MicClean() { new Thread(Run) { IsBackground = true, Name = "DMNoteKeyViewer.MicClean" }.Start(); }

        public void Stop() { stop = true; wake.Set(); }

        /// <summary>메인 스레드: 새로 들어온 소리 (첫 채널만 써요).</summary>
        public void Push(float[] x, int channels, int rate)
        {
            lock (gate)
            {
                double step = rate / (double)VoiceClean.Rate;
                for (int i = 0; i < x.Length; i += channels)
                {
                    float v = x[i];
                    if (rate == VoiceClean.Rate) Add(v);
                    else { for (; phase < 1; phase += step) Add(prev + (v - prev) * (float)phase); phase -= 1; }
                    prev = v;
                }
            }
            wake.Set();
        }

        void Add(float v)
        {
            ring[(head + count) % Size] = v * 32768f;
            if (count < Size) count++; else head = (head + 1) % Size;
        }

        /// <summary>지난번에 물어본 뒤로 가장 컸던 목소리 크기 (0~1 RMS).</summary>
        public float Take() { lock (gate) { float p = peak; peak = now; return p; } }

        /// <summary>사람 목소리일 확률이 낮은 순간은 소리가 커도 없는 걸로 봐요.</summary>
        public static float Weight(float voice) { float t = Math.Max(0, Math.Min(1, (voice - .25f) / .35f)); return t * t * (3 - 2 * t); }

        void Run()
        {
            try
            {
                var vc = new VoiceClean(model); var x = new float[VoiceClean.Frame];
                while (!stop)
                {
                    wake.WaitOne();
                    while (!stop)
                    {
                        lock (gate)
                        {
                            if (count < x.Length) break;
                            for (int i = 0; i < x.Length; i++) x[i] = ring[(head + i) % Size];
                            head = (head + x.Length) % Size; count -= x.Length;
                        }
                        float loud = Weight(vc.Process(x, 0, null)) * vc.Loud / 32768f;
                        lock (gate) { now = loud; if (loud > peak) peak = loud; }
                    }
                }
            }
            catch (Exception e) { failed = true; model = null; Main.Log("잡음 제거 오류: " + e); } // 다음부터는 원래 방식으로
        }
    }
}
