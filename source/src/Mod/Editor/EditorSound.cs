// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using DMNoteKeyViewer.Core;
using UnityEngine;

namespace DMNoteKeyViewer
{
    /// <summary>사운드 설정 창의 파형: 양쪽 손잡이를 끌어 앞뒤를 잘라요. 놓으면 저장하고 한 번 들려줘요.</summary>
    public sealed partial class EditorWindow
    {
        const float WaveH = 72, WaveCard = 8 + WaveH + 26 + RowNum + 8;

        Texture2D waveTex; SoundPlayer.Wave waveOf; float waveGain; int waveW, waveHPx;
        int cutDrag;            // 1 앞, 2 뒤 손잡이
        float cutA, cutB, cutMouse, cutPerPx; // 끄는 동안의 자리 (ms)
        object cutEl;
        float cutMax = float.MaxValue; // 고른 길이의 한도

        // ── 영상에서 소리 꺼내기 ──
        const int PartMax = 40;                 // 프리셋에 넣는 길이 (초)
        float PendCard { get { return 8 + WaveH + 26 + 22 + 30 + 6 + (pend.Tracks.Count > 1 ? RowPlain : 0); } }
        SoundRip.Job rip, pend;                 // 꺼내는 중 / 다 꺼냈는데 길어서 쓸 부분을 고르는 중
        object ripEl; float pendA, pendB;

        void StartRip(string path)
        {
            if (rip != null) rip.Cancelled = true;
            pend = null; ripEl = El(); rip = SoundRip.Start(path);
        }

        void DropRip()
        {
            if (rip != null) rip.Cancelled = true;
            if (pend != null && SoundPlayer.Instance != null && SoundPlayer.Instance.PlayingAt("*") >= 0) SoundPlayer.Instance.StopShown();
            rip = pend = null; ripEl = null; cutDrag = 0;
        }

        void RipTick()
        {
            if (rip == null && pend == null) return;
            if (!ReferenceEquals(ripEl, El())) { if (rip != null) Toast("다른 요소를 골라서 소리 꺼내기를 취소했어요"); DropRip(); return; }
            if (rip == null || !rip.Done) return;
            var job = rip; rip = null;
            if (job.Error != null) { Toast(job.Error); DropRip(); return; }
            bool fits = job.Frames <= (long)job.Rate * PartMax; pend = job; pendA = 0; pendB = fits ? job.Wave.Ms : 10000;
            if (fits && job.Tracks.Count < 2) { UsePart(); return; }
            Toast(job.Cut > 0 ? Loc.F("앞 {0}분만 가져왔어요. 사운드 설정에서 쓸 부분을 골라 주세요", job.Cut)
                : job.Tracks.Count > 1 ? Loc.F("소리 트랙이 {0}개예요. 사운드 설정에서 쓸 트랙을 골라 주세요", job.Tracks.Count - 1) : Loc.T("소리가 길어요. 사운드 설정에서 쓸 부분을 골라 주세요"));
        }

        void PendRange(out int at, out int n)
        {
            SoundCut.Range(pend.Frames, pend.Rate, pendA, pendB, out at, out n);
            n = Math.Min(n, pend.Rate * PartMax);
        }

        void PlayPend()
        {
            int at, n; PendRange(out at, out n);
            if (SoundPlayer.Instance != null) SoundPlayer.Instance.PlayPart(pend.Data, pend.Channels, pend.Rate, at, n, pendA, "*");
        }

        /// <summary>고른 부분만 프리셋에 넣어요.</summary>
        void UsePart()
        {
            int at, n; PendRange(out at, out n); var job = pend; DropRip();
            var el = El(); string reference = ov.AddSound(WavFile.Write(job.Data, job.Channels, job.Rate, at, n), "wav", job.Name);
            if (reference == null || el == null) return;
            SetSound(el, reference); el["soundEnabled"] = true;
            Changed(); PlaySound(el);
        }

        void PickTrack(SoundRip.Job job, int i)
        {
            if (pend != job || i < 0 || i >= job.Tracks.Count) return;
            job.Use(i); float ms = job.Wave.Ms;
            if (pendB > ms) { float len = pendB - pendA; pendB = ms; pendA = Mathf.Max(0, ms - len); } // 이 트랙이 더 짧으면
            PlayPend();
        }

        bool SmallBtn(Rect r, string text, bool main = false)
        {
            bool h = Ui.Hover(r);
            Ui.Box(r, main ? (h ? Ui.Hex("#9d74f8") : Ui.Accent) : h ? Ui.Hex("#38383b") : Ui.Hex("#303032"), 6);
            Ui.TextShrink(r, text, 11.5f, 8.5f, Ui.Value, TextAnchor.MiddleCenter, true);
            return Ui.Click(r);
        }

        void DrawPend(Event e, Dictionary<string, object> el, float x, float y, float cw)
        {
            Ui.Box(Ui.R(x, y, cw, PendCard), Ui.Card, 9);
            if (pend.Tracks.Count > 1)
            {
                var job = pend; var opts = new List<KeyValuePair<string, string>>();
                for (int i = 0; i < job.Tracks.Count; i++)
                    opts.Add(new KeyValuePair<string, string>(i == 0 ? Loc.T("전부 합치기") : Loc.F(job.Tracks[i].Silent ? "트랙 {0} (소리 없음)" : "트랙 {0}", i), i.ToString()));
                DrawRow(new Row { Kind = RK.Dropdown, Label = "소리 트랙", Options = opts, GetS = () => job.Picked.ToString(), SetS = v => PickTrack(job, int.Parse(v)) }, x, y + 4, cw, el);
                y += RowPlain;
            }
            float wy = y + 8, iy = wy + WaveH;
            WaveArea(e, el, pend.Wave, 1, pendA, pendB, PartMax * 1000, "*", x, wy, cw);
            float a = cutDrag != 0 ? cutA : pendA, b = cutDrag != 0 ? cutB : pendB;
            Ui.TextShrink(Ui.R(x + 10, iy + 1, cw - 20, 25), Loc.F("{0} ~ {1}초 (길이 {2}초)", Sec(a), Sec(b), Sec(b - a)), 11.5f, 8.5f, Ui.Dim, TextAnchor.MiddleLeft);
            Ui.TextShrink(Ui.R(x + 10, iy + 24, cw - 20, 20), Loc.F("쓸 부분을 고르고 [넣기]를 눌러 주세요 ({0}초까지)", PartMax), 11.5f, 8.5f, Ui.Label, TextAnchor.MiddleLeft);
            float bw = (cw - 20 - 8) / 3, by = iy + 26 + 22 + 2; var sp = SoundPlayer.Instance; bool on = sp != null && sp.PlayingAt("*") >= 0;
            if (SmallBtn(Ui.R(x + 10, by, bw, 24), on ? "정지" : "듣기")) { if (on) sp.StopShown(); else PlayPend(); }
            if (SmallBtn(Ui.R(x + 14 + bw, by, bw, 24), "넣기", true)) { UsePart(); return; }
            if (SmallBtn(Ui.R(x + 18 + 2 * bw, by, bw, 24), "취소")) DropRip();
        }

        void PlaySound(Dictionary<string, object> el)
        {
            if (SoundPlayer.Instance != null) SoundPlayer.Instance.Play(ov.CurrentPreset, J.Str(el, "soundPath"), SoundCut.Volume(el), SoundCut.Start(el), SoundCut.End(el));
        }

        /// <summary>다른 소리로 바꾸면 자른 자리는 처음부터.</summary>
        static void SetSound(Dictionary<string, object> el, string reference)
        {
            if (J.Str(el, "soundPath") != reference) { el.Remove(SoundCut.StartKey); el.Remove(SoundCut.EndKey); }
            if (reference == null) el.Remove("soundPath"); else el["soundPath"] = reference;
        }

        /// <summary>끌기는 창 밖으로 나가도 이어져야 해서 여기서 받아요.</summary>
        void CutInput(Event e)
        {
            if (e.type == EventType.Repaint) RipTick();
            if (cutDrag == 0) return;
            var el = El();
            if (!ReferenceEquals(cutEl, el) || sub != SubPop.Sound || waveOf == null) { cutDrag = 0; return; }
            float total = waveOf.Ms, least = Mathf.Min(total, SoundCut.MinMs);
            if (e.rawType == EventType.MouseDrag)
            {
                float mx = GUIUtility.GUIToScreenPoint(e.mousePosition).x, d = (mx - cutMouse) * cutPerPx * (e.shift ? 0.1f : 1f); // Shift: 천천히
                cutMouse = mx;
                if (cutDrag == 1) { cutA = Mathf.Clamp(cutA + d, 0, cutB - least); cutB = Mathf.Min(cutB, cutA + cutMax); }
                else if (cutDrag == 2) { cutB = Mathf.Clamp(cutB + d, cutA + least, total); cutA = Mathf.Max(cutA, cutB - cutMax); }
                else { d = Mathf.Clamp(d, -cutA, total - cutB); cutA += d; cutB += d; }
                e.Use();
            }
            else if (e.rawType == EventType.MouseUp)
            {
                cutDrag = 0;
                if (pend != null) { pendA = cutA; pendB = cutB; PlayPend(); e.Use(); return; }
                float a = SoundCut.Start(el), b = SoundCut.End(el);
                SoundCut.Write(el, cutA, cutB, total);
                if (a != SoundCut.Start(el) || b != SoundCut.End(el)) { Changed(); PlaySound(el); }
                e.Use();
            }
        }

        static string Sec(float ms) { return (ms / 1000).ToString("0.000", CultureInfo.InvariantCulture); }

        void DrawWave(Event e, Dictionary<string, object> el, string cur, float x, float y, float cw)
        {
            Ui.Box(Ui.R(x, y, cw, WaveCard), Ui.Card, 9);
            float gain = SoundCut.Volume(el), wy = y + 8;
            var sp = SoundPlayer.Instance; var wave = sp != null ? sp.WaveOf(ov.CurrentPreset, cur) : null;
            if (wave == null) { Ui.Box(Ui.R(x + 4, wy, cw - 8, WaveH), Ui.Hex("#19191a"), 6); Ui.Text(Ui.R(x + 12, wy, cw - 24, WaveH), sp != null && sp.Failed(cur) ? "읽을 수 없는 소리예요" : "소리 불러오는 중…", 11.5f, Ui.Dim, TextAnchor.MiddleCenter); }
            else
            {
                float total = wave.Ms, a = SoundCut.Start(el), end = SoundCut.End(el), least = Mathf.Min(total, SoundCut.MinMs);
                SoundCut.Stale(total, ref a, ref end); float b = end <= 0 ? total : Mathf.Clamp(end, a + least, total);
                WaveArea(e, el, wave, gain, a, b, float.MaxValue, cur, x, wy, cw);
                if (cutDrag != 0) { a = cutA; b = cutB; }
                bool cut = a > 0 || b < total; float iy = wy + WaveH;
                var reset = Ui.R(x + cw - 10 - 58, iy + 4, 58, 20);
                Ui.TextShrink(Ui.R(x + 10, iy + 1, cw - 20 - (cut ? 64 : 0), 25), Loc.F("{0} ~ {1}초 (길이 {2}초)", Sec(a), Sec(b), Sec(b - a)), 11.5f, 8.5f, Ui.Dim, TextAnchor.MiddleLeft);
                if (cut && cutDrag == 0)
                {
                    Ui.Box(reset, Ui.Hover(reset) ? Ui.Hex("#38383b") : Ui.Hex("#303032"), 6);
                    Ui.TextShrink(reset, "초기화", 11, 8, Ui.Value);
                    if (Ui.Click(reset)) { el.Remove(SoundCut.StartKey); el.Remove(SoundCut.EndKey); Changed(); }
                }
            }
            DrawRow(Num("vol2", "사운드 볼륨", "soundVolume", 100, "%", el, 0, SoundCut.MaxVolume), x, wy + WaveH + 26, cw, el);
        }

        /// <summary>파형과 손잡이. max: 고를 수 있는 길이 (한도가 있으면 가운데를 끌어 통째로 옮길 수도 있어요).</summary>
        void WaveArea(Event e, Dictionary<string, object> el, SoundPlayer.Wave wave, float gain, float a, float b, float max, string tag, float x, float wy, float cw)
        {
            const float m = 12; float wx = x + m, ww = cw - 2 * m, total = wave.Ms; var area = Ui.R(wx, wy, ww, WaveH);
            Ui.Box(Ui.R(x + 4, wy, cw - 8, WaveH), Ui.Hex("#19191a"), 6);
            if (cutDrag != 0) { a = cutA; b = cutB; }
            float ta = a / total, tb = b / total; var sel = new Rect(area.x + area.width * ta, area.y, area.width * (tb - ta), area.height);
            if (e.type == EventType.Repaint)
            {
                MakeWave(wave, gain, Mathf.Max(8, Mathf.RoundToInt(area.width)), Mathf.Max(8, Mathf.RoundToInt(area.height)));
                Ui.Fill(sel, new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.13f));
                WavePart(area, 0, ta, new Color(1, 1, 1, 0.18f)); WavePart(area, ta, tb, Ui.Hex("#b79bff")); WavePart(area, tb, 1, new Color(1, 1, 1, 0.18f));
                float at = SoundPlayer.Instance != null ? SoundPlayer.Instance.PlayingAt(tag) : -1;
                if (at >= 0) Ui.Fill(new Rect(area.x + area.width * Mathf.Clamp01(at / total) - 0.75f * K, area.y, 1.5f * K, area.height), Color.white);
            }
            cutMax = cutDrag != 0 ? cutMax : max;
            Handle(e, el, 1, wx + ww * ta, wy, a, b, total); Handle(e, el, 2, wx + ww * tb, wy, a, b, total);
            if (max < total && !Ui.Blocked && cutDrag == 0 && e.type == EventType.MouseDown && e.button == 0 && sel.Contains(e.mousePosition)) StartCut(e, el, 3, a, b, total);
        }

        void Handle(Event e, Dictionary<string, object> el, int which, float hx, float hy, float a, float b, float total)
        {
            // 얇은 선이 정확히 자르는 자리. 잡는 손잡이는 잘리는 쪽 아래에 작게 둬서 파형을 안 가려요
            var hit = Ui.R(which == 1 ? hx - 11 : hx - 3, hy, 14, WaveH);
            bool hot = cutDrag == which || cutDrag == 0 && !Ui.Blocked && Ui.Hover(hit); var c = hot ? Color.white : Ui.Hex("#c4b5fd");
            Ui.Box(Ui.R(which == 1 ? hx - 8 : hx, hy + WaveH - 20, 8, 20), hot ? Ui.Hex("#a78bfa") : Ui.Accent, 3);
            float px = Mathf.Max(1, Mathf.Round(K));
            Ui.Fill(new Rect(Mathf.Round(Ui.R(hx, 0, 0, 0).x - px / 2), Ui.R(0, hy, 0, 0).y, px, WaveH * K), c);
            if (Ui.Blocked || cutDrag != 0 || e.type != EventType.MouseDown || e.button != 0 || !hit.Contains(e.mousePosition)) return;
            StartCut(e, el, which, a, b, total);
        }

        void StartCut(Event e, Dictionary<string, object> el, int which, float a, float b, float total)
        {
            CommitEditIfAny();
            cutDrag = which; cutEl = el; cutA = a; cutB = b; cutPerPx = total / ((SubWidth() - 20 - 24) * K);
            cutMouse = GUIUtility.GUIToScreenPoint(e.mousePosition).x;
            e.Use();
        }

        void WavePart(Rect area, float a, float b, Color c)
        {
            if (b <= a) return;
            var old = GUI.color; GUI.color = c;
            GUI.DrawTextureWithTexCoords(new Rect(area.x + area.width * a, area.y, area.width * (b - a), area.height), waveTex, new Rect(a, 0, b - a, 1));
            GUI.color = old;
        }

        /// <summary>파형 그림은 소리·볼륨·창 크기가 바뀔 때만 다시 만들어요.</summary>
        void MakeWave(SoundPlayer.Wave wave, float gain, int w, int h)
        {
            if (waveTex != null && ReferenceEquals(waveOf, wave) && waveGain == gain && waveW == w && waveHPx == h) return;
            if (waveTex == null || waveW != w || waveHPx != h)
            {
                if (waveTex != null) Destroy(waveTex);
                waveTex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            }
            waveOf = wave; waveGain = gain; waveW = w; waveHPx = h;
            var al = SoundCut.Picture(wave.Lo, wave.Hi, w, h, gain); var px = new Color32[w * h];
            for (int i = 0; i < h; i++) for (int j = 0; j < w; j++) px[(h - 1 - i) * w + j] = new Color32(255, 255, 255, al[i * w + j]);
            waveTex.SetPixels32(px); waveTex.Apply(false);
        }
    }
}
