// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using DMNoteKeyViewer.Core;
using UnityEngine;

namespace DMNoteKeyViewer
{
    /// <summary>
    /// 그림판에서 움직이는 이미지(GIF·WebP·움직이는 PNG)를 장면마다 고치기. 아래에 장면 줄이 생기고,
    /// 적용하면 다시 움직이는 이미지로 들어가요. 그림판 도구는 늘 지금 장면(paint = anim.Cur.Stack)에 그려요.
    /// </summary>
    public sealed partial class EditorWindow
    {
        AnimDoc anim;               // null = 보통 이미지
        static bool animAll;        // 그리기·지우기·자르기를 모든 장면에 같이
        bool animPlay; float animClock; int animPlayAt;
        bool animFull;              // 다른 장면으로 넘어와서 캔버스를 통째로 다시 올려야 해요
        int[] animRest;             // 지금 장면 말고 나머지가 차지하는 자리 (+ 원래 상자)
        int animL, animT;           // 원래 그림이 캔버스에서 놓인 자리
        float animScroll; const float StripH = 88, CellW = 54;
        const int FrDrag = -5; int frPress = -1, frDrop = -1; bool frMoved;

        sealed class Thumb { public object Key; public Texture2D Tex; }
        readonly Dictionary<AnimFrame, Thumb> thumbs = new Dictionary<AnimFrame, Thumb>();
        Texture2D playTex; AnimPiece playOf;

        float AnimH { get { return anim != null ? StripH : 0; } }
        bool AnimAll { get { return anim != null && animAll && anim.Frames.Count > 1 && StripW > 312; } } // 창이 좁아 스위치가 안 보이면 안 해요
        bool PaintDirty { get { return paint != null && (paint.Dirty || anim != null && anim.Dirty); } }

        // ── 열기 ──
        /// <summary>saved: 전에 레이어째 저장한 장면들. room: 둘레에 그릴 여유를 둘지 (키 그림은 상자가 곧 캔버스라 안 둬요).</summary>
        bool OpenAnim(byte[] data, string rf, Dictionary<string, object> el, int pose, Dictionary<string, object> saved, bool room)
        {
            Img im = null;
            try { im = AnimCodec.DecodeForEdit(data, PaintMax); } catch (Exception ex) { Main.Log("그림판: 장면을 못 열었어요: " + ex.Message); }
            if (im == null || !im.Animated) return false;
            var keep = J.Obj(saved, "frames");
            if (keep != null && (J.Str(saved, "source") != rf || (int)J.Num(saved, "count", 0) != im.Frames.Length)) keep = null;
            int l = 0, t = 0, r = 0, b = 0;
            if (room)
            {
                int cell = PixelGrid.Top(pixCell), m = Mathf.Clamp(Mathf.RoundToInt(Mathf.Max(im.W, im.H) * 0.15f), 30, 120); m = (m + cell - 1) / cell * cell;
                l = t = r = b = m;
            }
            var by = new Dictionary<string, object>[im.Frames.Length];
            if (keep != null)
                foreach (var kv in keep)
                {
                    int i; var d = kv.Value as Dictionary<string, object>;
                    if (d == null || !int.TryParse(kv.Key, out i) || i < 0 || i >= by.Length) continue;
                    int x = (int)J.Num(d, "x", 0), y = (int)J.Num(d, "y", 0), w = (int)J.Num(d, "width", 0), h = (int)J.Num(d, "height", 0);
                    if (x < 0 || y < 0 || w < x + im.W || h < y + im.H || !room && (w != im.W || h != im.H)) continue;
                    by[i] = d; l = Math.Max(l, x); t = Math.Max(t, y); r = Math.Max(r, w - x - im.W); b = Math.Max(b, h - y - im.H);
                }
            if (l + im.W + r > 4096 || t + im.H + b > 4096) { l = t = r = b = 0; by = new Dictionary<string, object>[im.Frames.Length]; }
            var a = new AnimDoc(l + im.W + r, t + im.H + b) { LayerName = Loc.F("레이어 {0}", 1), Loader = LoadFrame };
            for (int i = 0; i < im.Frames.Length; i++) a.Add(new AnimPiece(im.Frames[i].Rgba, l, t, im.W, im.H), im.Delays[i], by[i]);
            animL = l; animT = t; animW = a.W; animHh = a.H;
            StartPaint(a.Go(0), el, pose, im.FullW > 0 ? im.FullW / (float)im.W : 1);
            anim = a; animScroll = 0; animPlay = false;
            paintRegion = new[] { l, t, l + im.W, t + im.H };
            AnimMeasure();
            if (im.FullW > im.W) Toast(Loc.F("이미지가 커서 {0}×{1}로 줄여서 열었어요", im.W, im.H));
            return true;
        }

        /// <summary>저장해 둔 레이어로 장면 열기: 캔버스 크기가 그때와 달라도 그림은 제자리에.</summary>
        PaintStack LoadFrame(AnimFrame f)
        {
            var d = f.Saved; int w = (int)J.Num(d, "width", 0), h = (int)J.Num(d, "height", 0), l = animL - (int)J.Num(d, "x", 0), t = animT - (int)J.Num(d, "y", 0);
            var list = J.Arr(d, "layers");
            if (list == null || w < 1 || h < 1) return null;
            var st = ReadLayers(list, w, h);
            if (st == null) return null;
            st.Active = (int)J.Num(d, "active", st.Layers.Count - 1);
            int r = animW - w - l, b = animHh - h - t;
            if (l < 0 || t < 0 || r < 0 || b < 0) return null;
            return l + t + r + b == 0 ? st : st.Padded(l, t, r, b);
        }
        int animW, animHh; // 캔버스 크기 (첫 장면을 열 때는 anim이 아직 없어요)

        void CloseAnim()
        {
            StopAnimJob();
            anim = null; animPlay = false; animRest = null; animFull = false; frPress = frDrop = -1; frMoved = false;
            foreach (var t in thumbs.Values) if (t.Tex != null) Destroy(t.Tex);
            thumbs.Clear(); playOf = null;
            if (playTex != null) { Destroy(playTex); playTex = null; }
        }

        /// <summary>장면이 하나만 남았으면 보통 이미지로 바꿔요.</summary>
        bool OneFrame()
        {
            if (anim.Frames.Count > 1) return false;
            CloseAnim();
            return true;
        }

        // ── 장면 넘기기 ──
        void AnimGo(int i)
        {
            i = Mathf.Clamp(i, 0, anim.Frames.Count - 1);
            if (pDrag != 0 || paint.Busy || animJob != null || nukJob != null) return;
            animPlay = false; anim.Poll();
            if (i == anim.Index) return;
            ClearSel(); anim.Go(i); AnimShown();
        }

        /// <summary>지금 장면이 바뀐 뒤: 그림판을 그 장면으로.</summary>
        void AnimShown()
        {
            if (paint != anim.Cur.Stack)
            {
                ClearSel(); StopNukki(); nukLast = null; nukAi = null; nukAiOf = null;
                paint = anim.Cur.Stack; animFull = true;
                layScroll = 0; layMenu = null; laySel.Clear(); layFrom = null;
                corners.Clear(); cornerOf = null; textSel.Clear(); charSel.Clear(); charOf = null;
                if (ptool == PT.Restore && !paint.Cur.Doc.HasOriginal) ptool = PT.Pen;
            }
            AnimMeasure();
            // 지금 장면이 줄 안에 보이게
            float see = StripW - 16, x = anim.Index * CellW;
            if (x < animScroll) animScroll = x; else if (x + CellW > animScroll + see) animScroll = x + CellW - see;
        }

        void AnimMeasure()
        {
            var g = (int[])paintRegion.Clone(); var b = anim.Bounds(anim.Cur);
            if (b != null) { g[0] = Math.Min(g[0], b[0]); g[1] = Math.Min(g[1], b[1]); g[2] = Math.Max(g[2], b[2]); g[3] = Math.Max(g[3], b[3]); }
            animRest = g; areaNow = null;
        }

        /// <summary>적용하면 상자가 될 자리: 원래 상자 + 모든 장면에 그린 데.</summary>
        int[] AnimArea()
        {
            if (areaNow == null || areaOf != paint || areaVer != paint.Looks && !paint.Busy)
            {
                var a = (int[])(animRest ?? paintRegion).Clone(); int x0, y0, x1, y1;
                foreach (var l in paint.Layers) if (l.Visible && l.Doc.Bounds(out x0, out y0, out x1, out y1)) { a[0] = Math.Min(a[0], x0); a[1] = Math.Min(a[1], y0); a[2] = Math.Max(a[2], x1); a[3] = Math.Max(a[3], y1); }
                areaNow = a; areaOf = paint; areaVer = paint.Looks;
            }
            return (int[])areaNow.Clone();
        }

        void PaintUndo()
        {
            SelBeforeUndo();
            if (anim == null) { paint.Undo(); return; }
            animPlay = false; anim.Undo(); AnimShown();
        }

        void PaintRedo()
        {
            if (anim == null) { paint.Redo(); return; }
            animPlay = false; anim.Redo(); AnimShown();
        }

        // ── 모든 장면에 같이 ──
        /// <summary>[모든 장면에 같이]가 켜져 있으면 방금 한 일을 나머지 장면에도. 바뀐 장면 수.</summary>
        int AllFrames(Action<PaintStack> act)
        {
            if (!AnimAll || act == null) return 0;
            int n = anim.Others(act);
            if (n > 0) AnimMeasure();
            return n;
        }

        /// <summary>고른 레이어를 나머지 장면의 맨 위에 똑같이.</summary>
        void LayerToAll()
        {
            var l = paint.Cur; l.Doc.Settle(l.Shape);
            if (!l.Visible) { Toast("꺼진 레이어예요. 눈을 눌러 켜 주세요"); return; }
            int n = anim.Others(s => s.AddCopy(l, l.Name));
            AnimMeasure();
            Toast(n > 0 ? Loc.F("나머지 {0}장면에도 넣었어요 (Ctrl+Z로 되돌리기)", n) : Loc.T("레이어가 가득 찼어요. 하나를 지우거나 합쳐 주세요"));
        }

        // ── 입력 ──
        bool AnimKey(Event e)
        {
            if (Shortcuts.Is(e, Act.FramePrev)) AnimGo(anim.Index == 0 ? anim.Frames.Count - 1 : anim.Index - 1);
            else if (Shortcuts.Is(e, Act.FrameNext)) AnimGo((anim.Index + 1) % anim.Frames.Count);
            else if (Shortcuts.Is(e, Act.FramePlay)) AnimTogglePlay();
            else return false;
            return true;
        }

        void AnimTogglePlay()
        {
            if (animPlay) { AnimGo(animPlayAt); animPlay = false; return; } // 멈춘 그 장면으로
            if (pDrag != 0 || paint.Busy || anim.Frames.Count < 2) return;
            anim.Poll(); animPlay = true; animPlayAt = anim.Index; animClock = Time.unscaledTime;
        }

        /// <summary>PaintInput보다 먼저: 재생 중 클릭, 장면 순서 끌기.</summary>
        void AnimInput(Event e, Rect view)
        {
            if (anim == null) return;
            if (animPlay && e.type == EventType.MouseDown && e.button == 0 && view.Contains(e.mousePosition)) { AnimTogglePlay(); e.Use(); return; } // 눌러서 멈추기 (그림은 안 그려지게)
            if (pDrag != FrDrag) return;
            if (e.rawType == EventType.MouseUp)
            {
                pDrag = 0;
                if (frMoved && frDrop >= 0 && anim.Move(frPress, frDrop)) AnimShown();
                frPress = frDrop = -1; frMoved = false;
            }
            else if (e.type == EventType.MouseDrag)
            {
                if (Mathf.Abs(e.mousePosition.x - pStart.x) > 5 * K) frMoved = true;
                var s = StripCells; float x = (e.mousePosition.x - s.x) / K;
                if (x < 12) animScroll -= 8; else if (x > s.width / K - 12) animScroll += 8;
                ClampStrip();
                frDrop = Mathf.Clamp(Mathf.RoundToInt((x + animScroll) / CellW), 0, anim.Frames.Count);
                e.Use();
            }
        }

        // ── 장면 줄 ──
        float StripW { get { return WW - 290 - LayW; } }
        Rect StripCells { get { return Ui.R(86, WH - 30 - StripH + 34, StripW - 16, 46); } }
        void ClampStrip() { animScroll = Mathf.Clamp(animScroll, 0, Mathf.Max(0, anim.Frames.Count * CellW - (StripW - 16))); }

        void AnimStrip(Event e)
        {
            float x0 = 78, y0 = WH - 30 - StripH, w = StripW; int n = anim.Frames.Count;
            Ui.Fill(Ui.R(x0, y0, w, 1), Ui.Line);
            // 윗줄: 재생 · 번호 · 시간 · 모든 장면에 같이 · 복제 · 삭제
            if (PIcon(x0 + 6, y0 + 3, animPlay ? "pause" : "play", animPlay ? "멈춤" : "재생", animPlay)) AnimTogglePlay();
            TipKey("재생", Act.FramePlay); TipKey("멈춤", Act.FramePlay);
            Ui.Text(Ui.R(x0 + 40, y0 + 3, 54, 29), (animPlay ? animPlayAt : anim.Index) + 1 + " / " + n, 12, Ui.Value);
            bool free = pDrag == 0 && !paint.Busy;
            float right = x0 + w - 6 - 29;
            if (PIcon(right, y0 + 3, "trash", "장면 삭제", false) && free) { if (n < 2) Toast("마지막 장면은 지울 수 없어요"); else if (anim.Remove(anim.Index)) { animPlay = false; AnimShown(); } }
            right -= 31;
            if (PIcon(right, y0 + 3, "copy", "장면 복제", false) && free && anim.Duplicate()) { animPlay = false; AnimShown(); }
            float left = x0 + 96;
            if (right - left > 150)
            {
                var tg = Ui.R(right - 42, y0 + 9, 34, 18); float lw = Mathf.Min(Ui.TextWidth(Loc.T("모든 장면에 같이"), 12, false) + 4, right - 48 - left - 10);
                Ui.TextShrink(Ui.R(right - 48 - lw, y0 + 3, lw, 29), "모든 장면에 같이", 12, 9, animAll ? Ui.Value : Ui.Label, TextAnchor.MiddleRight);
                Ui.Toggle(tg, animAll);
                if (Ui.Click(tg)) { animAll = !animAll; if (animAll) Toast("이제 그리기·지우기·채우기·자르기가 모든 장면에 같이 돼요"); }
                right -= 48 + lw + 12;
            }
            if (right - left > 120)
            {
                int ms = anim.Cur.Delay; float v = Mathf.Clamp(ms, AnimDoc.MinDelay, 500), was = v;
                Ui.Text(Ui.R(left, y0 + 3, 46, 29), ms + "ms", 11.5f, Ui.Value);
                float bw = Mathf.Min(120, right - left - 46 - 56);
                PBar(e, "frms", left + 50, y0 + 15.5f, bw, ref v, AnimDoc.MinDelay, 500, true, true);
                if (v != was) anim.SetDelay(Mathf.RoundToInt(v / 10) * 10, false);
                var ab = Ui.R(left + 50 + bw + 12, y0 + 6, 40, 23);
                if (PBtn(left + 50 + bw + 12, y0 + 6, 40, 23, "모두", false, free)) { anim.SetDelay(anim.Cur.Delay, true); anim.Seal(); Toast(Loc.F("모든 장면을 {0}ms로 맞췄어요", anim.Cur.Delay)); }
                if (!Ui.Blocked && Ui.Hover(ab)) { ptTip = "모든 장면을 이 시간으로"; ptTipAt = ab; }
            }
            // 아랫줄: 장면들
            var s = StripCells; n = anim.Frames.Count;
            if (!Ui.Blocked && e.type == EventType.ScrollWheel && s.Contains(e.mousePosition)) { animScroll += (e.delta.y + e.delta.x > 0 ? 1 : -1) * CellW * 2; e.Use(); }
            ClampStrip();
            int first = Mathf.Max(0, Mathf.FloorToInt(animScroll / CellW)), last = Mathf.Min(n - 1, Mathf.FloorToInt((animScroll + s.width / K) / CellW)), made = 0;
            GUI.BeginClip(s);
            float ox = Ui.Ox, oy = Ui.Oy; Ui.Ox = 0; Ui.Oy = 0;
            int hit = -1;
            for (int i = first; i <= last; i++)
            {
                var f = anim.Frames[i]; float x = i * CellW - animScroll; var r = Ui.R(x + 1, 0, CellW - 4, 46);
                bool on = i == (animPlay ? animPlayAt : anim.Index);
                Ui.Box(r, on ? Ui.Hex("#3a2f5c") : !Ui.Blocked && Ui.Hover(r) ? Ui.Hex("#28282b") : Ui.Card, 5, on ? (Color?)Ui.Accent : null, on ? 1.5f : 0);
                if (e.type == EventType.Repaint)
                {
                    var t = ThumbOf(f, ref made);
                    if (t != null)
                    {
                        float k = Mathf.Min((CellW - 10) * K / t.width, 40 * K / t.height); var c = r.center;
                        GUI.DrawTextureWithTexCoords(new Rect(c.x - t.width * k / 2, c.y - t.height * k / 2, t.width * k, t.height * k), t, new Rect(0, 1, 1, -1));
                    }
                    string no = (i + 1).ToString(); float nw = Ui.TextWidth(no, 9, true) + 6;
                    Ui.Box(Ui.R(x + 2, 33, nw, 12), new Color(0, 0, 0, 0.6f), 3);
                    Ui.Text(Ui.R(x + 2, 33, nw, 12), no, 9, on ? Color.white : Ui.Value, TextAnchor.MiddleCenter, true);
                }
                if (pDrag == 0 && Ui.Click(r)) hit = i;
            }
            if (pDrag == FrDrag && frMoved && frDrop >= 0) Ui.Fill(Ui.R(frDrop * CellW - animScroll - 1.5f, 0, 2, 46), Ui.Accent);
            Ui.Ox = ox; Ui.Oy = oy;
            GUI.EndClip();
            if (hit >= 0 && !paint.Busy)
            {
                AnimGo(hit);
                pDrag = FrDrag; frPress = hit; frDrop = -1; frMoved = false; pStart = e.mousePosition;
            }
            float all = n * CellW, see = StripW - 16;
            if (all > see)
            {
                var bar = Ui.R(86, y0 + 82, see, 4); float bw = Mathf.Max(24, see * see / all), room = see - bw;
                Ui.Box(bar, Ui.Pill, 2);
                Ui.Box(Ui.R(86 + room * animScroll / (all - see), y0 + 82, bw, 4), Ui.Hex("#5a5a60"), 2);
                PDrag(e, "frsc", new Rect(bar.x, bar.y - 2 * K, bar.width, 9 * K), m => animScroll = Mathf.Clamp01(((m.x - bar.x) / K - bw / 2) / room) * (all - see));
            }
        }

        void TipKey(string name, Act a)
        {
            if (!ReferenceEquals(ptTip, name)) return;
            string s = Shortcuts.Show(a); if (s.Length > 0) ptTip = Loc.T(name) + "  " + s;
        }

        /// <summary>장면의 작은 그림. 한 번에 몇 장씩만 만들어요 (장면이 많아도 안 버벅이게).</summary>
        Texture2D ThumbOf(AnimFrame f, ref int made)
        {
            Thumb t; var key = AnimDoc.LookKey(f);
            if (thumbs.TryGetValue(f, out t) && (t.Key.Equals(key) || pDrag != 0 || made >= 8)) return t.Tex;
            if (made >= 8) return null;
            made++;
            var p = anim.Look(f); var g = PaintArea(); key = AnimDoc.LookKey(f);
            int w = g[2] - g[0], h = g[3] - g[1]; float k = Mathf.Min(1, 96f / Mathf.Max(w, h)); int tw = Mathf.Max(1, Mathf.RoundToInt(w * k)), th = Mathf.Max(1, Mathf.RoundToInt(h * k));
            var px = new byte[tw * th * 4]; const int N = 3;
            for (int y = 0; y < th; y++)
                for (int x = 0; x < tw; x++)
                {
                    int a = 0, r = 0, gg = 0, b = 0;
                    for (int q = 0; q < N * N; q++)
                    {
                        int sx = g[0] + (int)((x + (q % N + 0.5f) / N) * w / tw) - p.X, sy = g[1] + (int)((y + (q / N + 0.5f) / N) * h / th) - p.Y;
                        if (sx < 0 || sy < 0 || sx >= p.W || sy >= p.H) continue;
                        int i = (sy * p.W + sx) * 4, al = p.Px[i + 3]; a += al; r += p.Px[i] * al; gg += p.Px[i + 1] * al; b += p.Px[i + 2] * al;
                    }
                    int o = (y * tw + x) * 4; if (a == 0) continue;
                    px[o] = (byte)(r / a); px[o + 1] = (byte)(gg / a); px[o + 2] = (byte)(b / a); px[o + 3] = (byte)(a / (N * N));
                }
            if (t == null) thumbs[f] = t = new Thumb();
            if (t.Tex != null && (t.Tex.width != tw || t.Tex.height != th)) { Destroy(t.Tex); t.Tex = null; }
            if (t.Tex == null) t.Tex = new Texture2D(tw, th, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            t.Tex.LoadRawTextureData(px); t.Tex.Apply(false); t.Key = key;
            return t.Tex;
        }

        // ── 재생 ──
        void AnimPlayDraw(Rect view)
        {
            float now = Time.unscaledTime; int n = anim.Frames.Count;
            if (animPlayAt >= n) animPlayAt = 0;
            if (now - animClock > 3) animClock = now; // 게임이 멈췄다 온 만큼 몰아서 넘기지 않게
            while (now - animClock >= anim.Frames[animPlayAt].Delay / 1000f) { animClock += anim.Frames[animPlayAt].Delay / 1000f; animPlayAt = (animPlayAt + 1) % n; }
            float at = animPlayAt * CellW, see = StripW - 16; if (at < animScroll || at + CellW > animScroll + see) animScroll = at;
            var f = anim.Frames[animPlayAt]; var p = f.Stack == null ? f.Flat : anim.Look(f);
            if (playTex == null || playOf == null || playOf.Px != p.Px)
            {
                if (playTex != null && (playTex.width != p.W || playTex.height != p.H)) { Destroy(playTex); playTex = null; }
                if (playTex == null) playTex = new Texture2D(p.W, p.H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                playTex.LoadRawTextureData(p.Px); playTex.Apply(false); playOf = p;
            }
            playTex.filterMode = pz >= 3 ? FilterMode.Point : FilterMode.Bilinear;
            var a = PToScr(p.X, p.Y); var b = PToScr(p.X + p.W, p.Y + p.H);
            GUI.BeginClip(view);
            GUI.DrawTextureWithTexCoords(new Rect(a.x - view.x, a.y - view.y, b.x - a.x, b.y - a.y), playTex, new Rect(0, 1, 1, -1)); // 위쪽 줄부터 담겨 있어요
            GUI.EndClip();
        }

        // ── 적용·저장 ──
        sealed class AnimJob
        {
            public volatile bool Stop, Done; public volatile float Progress; public float Began;
            public byte[] Data; public string Ext, Path; public Exception Err; public int[] To; public int Count;
        }
        AnimJob animJob;

        void StopAnimJob() { if (animJob != null) { animJob.Stop = true; animJob = null; } }

        /// <summary>게임을 끌 때처럼 기다릴 수 없을 때: 그 자리에서 끝까지.</summary>
        void SavePaintNow()
        {
            if (anim == null || anim.Frames.Count < 2) { SavePaint(); return; }
            StopAnimJob(); paint.End(); SaveAnim(null, true);
        }

        void PickGifPath()
        {
            if (paint.Busy || animJob != null || anim == null) return;
            var a = anim;
            FilePicker.SaveFor(Main.PresetDir, "GIF (*.gif)\0*.gif\0\0", Loc.T("GIF로 저장"), "image.gif", "gif", path => { if (anim == a && animJob == null && nukJob == null) SaveAnim(path, false); });
        }

        /// <summary>장면들을 하나로 묶어요 (뒤에서). path가 있으면 GIF 파일로, 없으면 이미지·키에 적용.</summary>
        void SaveAnim(string path, bool now)
        {
            if (animJob != null) return;
            animPlay = false; anim.Poll(); paint.Settle();
            var to = paintKey >= 0 && path == null ? new[] { 0, 0, paint.W, paint.H } : anim.Bounds();
            if (to == null) { Toast("빈 그림이에요. 먼저 그려 주세요"); return; }
            if (path == null && paintKey < 0)
            {
                Dictionary<string, object> target;
                if (!AnimTarget(out target)) return;
                SpriteFit.Region(paintEl, target, paintRegion, to);
            }
            var looks = anim.Frames.ConvertAll(anim.Look); var delays = anim.Delays(); int w = to[2] - to[0], h = to[3] - to[1];
            var j = animJob = new AnimJob { Began = Time.unscaledTime, To = to, Path = path, Count = looks.Count };
            Action run = () =>
            {
                try
                {
                    Func<int, byte[]> get = i => AnimDoc.Crop(looks[i], to); Action<float> prog = v => j.Progress = v; Func<bool> stop = () => j.Stop;
                    if (path == null) j.Data = AnimWrite.Encode(looks.Count, get, delays, w, h, prog, stop, out j.Ext);
                    else { var d = AnimWrite.Gif(looks.Count, get, delays, w, h, prog, stop); if (d != null && !j.Stop) { File.WriteAllBytes(path, d); j.Data = d; } }
                }
                catch (Exception ex) { j.Err = ex; }
                j.Done = true;
            };
            if (now) { run(); PollAnim(); }
            else new Thread(() => run()) { IsBackground = true, Name = "KeyViewer frames" }.Start();
        }

        bool AnimTarget(out Dictionary<string, object> target)
        {
            target = null; var arr = ElemList(2);
            if (arr == null || !arr.Contains(paintEl)) { ClosePaint(); Toast("고치던 이미지가 없어졌어요"); return false; }
            var poses = Poses(paintEl, false);
            target = paintPose >= 0 && poses != null && paintPose < poses.Count ? poses[paintPose] as Dictionary<string, object> : null;
            return true;
        }

        void PollAnim()
        {
            if (animJob == null || !animJob.Done) { if (pDrag == 0 && !paint.Busy) anim.Poll(); return; }
            var j = animJob; animJob = null;
            if (j.Err != null || j.Data == null) { if (j.Err != null) Main.Log("그림판: 장면을 묶지 못했어요: " + j.Err); Toast(Loc.F("저장하지 못했어요: {0}", j.Err != null ? j.Err.Message : "?")); return; }
            string size = j.Data.Length >= 1000000 ? (j.Data.Length / 1000000f).ToString("0.0") + "MB" : Math.Max(1, j.Data.Length / 1000) + "KB";
            if (j.Path != null) { Toast(Loc.F("GIF로 저장했어요: {0} ({1})", Path.GetFileName(j.Path), size)); return; }
            ApplyAnim(j, size);
        }

        void ApplyAnim(AnimJob j, string size)
        {
            var el = paintEl; var to = j.To; Dictionary<string, object> target = null; int key = paintKey;
            if (key >= 0)
            {
                bool alive = false;
                foreach (int k in new[] { 0, 1 }) { var l = ElemList(k); if (l != null && l.Contains(el)) alive = true; }
                if (!alive) { ClosePaint(); Toast("고치던 키가 없어졌어요"); return; }
            }
            else if (!AnimTarget(out target)) return;
            string rf = ov.AddImage(j.Data, j.Ext, true);
            var layers = SaveFrames(rf, to);
            if (key >= 0)
            {
                el[ImgRefKey(key == 1)] = rf;
                if (layers != null) el[KeyLayers(key == 1)] = layers; else el.Remove(KeyLayers(key == 1));
            }
            else
            {
                var owner = target ?? el;
                if (layers != null) owner["paintLayers"] = layers; else owner.Remove("paintLayers");
                if (target != null) SpriteFit.Pose(el, target, paintRegion, to, paintNat, rf);
                else { SpriteFit.Base(el, paintRegion, to, paintNat, rf); el.Remove("textStyle"); }
            }
            ClosePaint();
            Changed(false);
            if (key >= 0) activeState = key == 1;
            Toast(Loc.F("움직이는 이미지로 넣었어요 ({0}장면 · {1})", j.Count, size));
        }

        /// <summary>레이어를 남길 장면들만 레이어째 저장해요 (나중에 이어서 고칠 수 있게). 없으면 null.</summary>
        Dictionary<string, object> SaveFrames(string source, int[] to)
        {
            var list = new Dictionary<string, object>();
            for (int i = 0; i < anim.Frames.Count; i++)
            {
                var f = anim.Frames[i]; Dictionary<string, object> d = null;
                if (f.Stack != null && f.Stack.Dirty)
                {
                    var ls = WriteLayers(f.Stack);
                    if (ls != null) d = new Dictionary<string, object> { { "layers", ls }, { "active", (double)f.Stack.Active }, { "width", (double)f.Stack.W }, { "height", (double)f.Stack.H }, { "x", (double)to[0] }, { "y", (double)to[1] } };
                }
                else if (f.Saved != null)
                {
                    // 이번에 안 고친 장면: 상자가 옮겨진 만큼만 자리를 바꿔요
                    double x = J.Num(f.Saved, "x", 0) + to[0] - animL, y = J.Num(f.Saved, "y", 0) + to[1] - animT;
                    if (x >= 0 && y >= 0 && x + to[2] - to[0] <= J.Num(f.Saved, "width", 0) && y + to[3] - to[1] <= J.Num(f.Saved, "height", 0)) d = new Dictionary<string, object>(f.Saved) { ["x"] = x, ["y"] = y };
                }
                if (d != null) list[i.ToString()] = d;
            }
            if (list.Count == 0) return null;
            return new Dictionary<string, object> { { "source", source }, { "count", (double)anim.Frames.Count }, { "frames", list } };
        }
    }
}
