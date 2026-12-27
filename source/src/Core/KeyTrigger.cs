// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;

namespace DMNoteKeyViewer.Core
{
    /// <summary>
    /// 키 신호가 들어온 그 순간 (입력 스레드에서) 어떤 소리를 낼지 골라요. 다음 화면 프레임까지 안 기다려요.
    /// 규칙은 Scene.ApplyKeys와 같아요: 칸이 새로 눌린 상태가 될 때 한 번, 한 입력에 같은 소리는 한 번만.
    /// </summary>
    public sealed class KeyTrigger
    {
        public sealed class Slot
        {
            public IList<string> Names; public bool All;
            public string Path; public float[] Sound; public float Volume;
            internal bool On;
        }

        readonly object gate = new object();
        readonly Dictionary<string, int> held = new Dictionary<string, int>();
        readonly List<string> done = new List<string>();
        Slot[] slots; int rate;

        /// <summary>null이면 여기서 안 내요 (화면 프레임에서 원래대로).</summary>
        public void Set(Slot[] s, int outRate)
        {
            lock (gate) { slots = s; rate = outRate; if (s != null) foreach (var v in s) v.On = IsOn(v); }
        }

        bool IsOn(Slot v)
        {
            if (v.Names.Count == 0) return false;
            for (int i = 0; i < v.Names.Count; i++) if (held.ContainsKey(v.Names[i]) != v.All) return !v.All;
            return v.All;
        }

        /// <summary>입력 하나. 소리를 여기서 맡았으면 true.</summary>
        public bool Input(string[] labels, bool down, int outRate, Action<float[], float> play)
        {
            lock (gate)
            {
                foreach (var raw in labels)
                {
                    string l = raw.ToUpperInvariant(); int n; held.TryGetValue(l, out n); n += down ? 1 : -1;
                    if (n > 0) held[l] = n; else held.Remove(l);
                }
                if (slots == null) return false;
                bool can = outRate != 0 && outRate == rate; done.Clear();
                foreach (var v in slots)
                {
                    bool on = IsOn(v); if (on == v.On) continue;
                    v.On = on;
                    if (!on || !can || done.Contains(v.Path)) continue;
                    done.Add(v.Path); play(v.Sound, v.Volume);
                }
                return can;
            }
        }
    }
}
