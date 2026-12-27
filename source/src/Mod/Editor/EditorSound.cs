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
            if (cutDrag == 0) return;
            var el = El();
            if (!ReferenceEquals(cutEl, el) || sub != SubPop.Sound || waveOf == null) { cutDrag = 0; return; }
            float total = waveOf.Ms, least = Mathf.Min(total, SoundCut.MinMs);
            if (e.rawType == EventType.MouseDrag)
            {
                float mx = GUIUtility.GUIToScreenPoint(e.mousePosition).x, d = (mx - cutMouse) * cutPerPx * (e.shift ? 0.1f : 1f); // Shift: 천천히
                cutMouse = mx;
                if (cutDrag == 1) cutA = Mathf.Clamp(cutA + d, 0, cutB - least); else cutB = Mathf.Clamp(cutB + d, cutA + least, total);
                e.Use();
            }
            else if (e.rawType == EventType.MouseUp)
            {
                cutDrag = 0;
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
            float gain = SoundCut.Volume(el), m = 12, wx = x + m, ww = cw - 2 * m, wy = y + 8;
            var area = Ui.R(wx, wy, ww, WaveH);
            Ui.Box(Ui.R(x + 4, wy, cw - 8, WaveH), Ui.Hex("#19191a"), 6);
            var sp = SoundPlayer.Instance; var wave = sp != null ? sp.WaveOf(ov.CurrentPreset, cur) : null;
            if (wave == null) Ui.Text(area, sp != null && sp.Failed(cur) ? "읽을 수 없는 소리예요" : "소리 불러오는 중…", 11.5f, Ui.Dim, TextAnchor.MiddleCenter);
            else
            {
                float total = wave.Ms, end = SoundCut.End(el), least = Mathf.Min(total, SoundCut.MinMs);
                float a = Mathf.Min(SoundCut.Start(el), total - least), b = end <= 0 ? total : Mathf.Clamp(end, a + least, total);
                if (cutDrag != 0) { a = cutA; b = cutB; }
                float ta = a / total, tb = b / total;
                if (e.type == EventType.Repaint)
                {
                    MakeWave(wave, gain, Mathf.Max(8, Mathf.RoundToInt(area.width)), Mathf.Max(8, Mathf.RoundToInt(area.height)));
                    var sel = new Rect(area.x + area.width * ta, area.y, area.width * (tb - ta), area.height);
                    Ui.Fill(sel, new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.13f));
                    WavePart(area, 0, ta, new Color(1, 1, 1, 0.18f)); WavePart(area, ta, tb, Ui.Hex("#b79bff")); WavePart(area, tb, 1, new Color(1, 1, 1, 0.18f));
                    float at = sp.PlayingAt(cur);
                    if (at >= 0) Ui.Fill(new Rect(area.x + area.width * Mathf.Clamp01(at / total) - 0.75f * K, area.y, 1.5f * K, area.height), Color.white);
                }
                float ax = wx + ww * ta, bx = wx + ww * tb;
                Handle(e, el, 1, ax, wy, a, b, total); Handle(e, el, 2, bx, wy, a, b, total);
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

        void Handle(Event e, Dictionary<string, object> el, int which, float hx, float hy, float a, float b, float total)
        {
            // 얇은 선이 정확히 자르는 자리. 잡는 손잡이는 잘리는 쪽 아래에 작게 둬서 파형을 안 가려요
            var hit = Ui.R(which == 1 ? hx - 11 : hx - 3, hy, 14, WaveH);
            bool hot = cutDrag == which || cutDrag == 0 && !Ui.Blocked && Ui.Hover(hit); var c = hot ? Color.white : Ui.Hex("#c4b5fd");
            Ui.Box(Ui.R(which == 1 ? hx - 8 : hx, hy + WaveH - 20, 8, 20), hot ? Ui.Hex("#a78bfa") : Ui.Accent, 3);
            float px = Mathf.Max(1, Mathf.Round(K));
            Ui.Fill(new Rect(Mathf.Round(Ui.R(hx, 0, 0, 0).x - px / 2), Ui.R(0, hy, 0, 0).y, px, WaveH * K), c);
            if (Ui.Blocked || cutDrag != 0 || e.type != EventType.MouseDown || e.button != 0 || !hit.Contains(e.mousePosition)) return;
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
