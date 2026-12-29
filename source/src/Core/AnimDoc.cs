// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;

namespace DMNoteKeyViewer.Core
{
    /// <summary>그림 조각: 캔버스의 (X, Y)에 놓인 W×H RGBA. 안 바꿔요 (여러 곳이 같이 들고 있어도 되게).</summary>
    public sealed class AnimPiece
    {
        public readonly byte[] Px; public readonly int X, Y, W, H;
        public AnimPiece(byte[] px, int x, int y, int w, int h) { Px = px; X = x; Y = y; W = w; H = h; }
    }

    /// <summary>장면 하나. 안 고친 장면은 그림만, 열었거나 고친 장면은 레이어 묶음(Stack)을 들고 있어요.</summary>
    public sealed class AnimFrame
    {
        public AnimPiece Flat;
        public PaintStack Stack;
        public int Delay;
        /// <summary>전에 레이어째 저장한 장면이면 그 값 (열 때 Doc.Loader가 읽어요).</summary>
        public Dictionary<string, object> Saved;
        internal int Seen, SeenSerial;
    }

    /// <summary>
    /// 움직이는 이미지의 장면들. 고치는 건 한 번에 한 장면(Cur)이고, 되돌리기는 모든 장면을 합쳐 한 줄이에요.
    /// 장면마다 레이어 묶음을 다 들고 있으면 메모리가 너무 커서, 안 고친 장면은 넘어갈 때 그림만 남겨요.
    /// </summary>
    public sealed class AnimDoc
    {
        public readonly int W, H;
        public readonly List<AnimFrame> Frames = new List<AnimFrame>();
        int at;
        public int Index { get { return at; } }
        public AnimFrame Cur { get { return Frames[at]; } }
        /// <summary>저장해 둔 레이어로 장면 열기 (못 열면 null).</summary>
        public Func<AnimFrame, PaintStack> Loader;
        /// <summary>새로 여는 장면의 첫 레이어 이름.</summary>
        public string LayerName = "1";
        public bool Dirty { get; private set; }

        public AnimDoc(int w, int h) { W = w; H = h; }

        public void Add(AnimPiece p, int delay, Dictionary<string, object> saved = null) { Frames.Add(new AnimFrame { Flat = p, Delay = delay, Saved = saved }); }

        // ── 열기 ──
        PaintStack Make(AnimFrame f)
        {
            if (f.Saved != null && Loader != null) { var s = Loader(f); if (s != null && s.W == W && s.H == H) return s; f.Saved = null; }
            var st = new PaintStack(W, H);
            st.Load(new PaintLayer { Doc = new PaintDoc(W, H, Canvas(f.Flat)), Name = LayerName });
            return st;
        }

        byte[] Canvas(AnimPiece p)
        {
            var px = new byte[W * H * 4];
            for (int y = Math.Max(0, -p.Y); y < p.H && p.Y + y < H; y++) Buffer.BlockCopy(p.Px, y * p.W * 4, px, ((p.Y + y) * W + p.X) * 4, p.W * 4);
            return px;
        }

        PaintStack Open(AnimFrame f)
        {
            if (f.Stack == null) { f.Stack = Make(f); f.Seen = f.Stack.UndoCount; f.SeenSerial = f.Stack.Serial; }
            return f.Stack;
        }

        /// <summary>i번째 장면을 열어요. 떠나는 장면은 고친 게 없으면 그림만 남겨요.</summary>
        public PaintStack Go(int i)
        {
            i = Math.Max(0, Math.Min(Frames.Count - 1, i));
            var f = Frames[i];
            if (at < Frames.Count && Frames[at] != f) Rest(Frames[at]);
            at = i;
            return Open(f);
        }

        void Rest(AnimFrame f)
        {
            if (f.Stack == null) return;
            if (f.Stack.Dirty) f.Stack.Compose(); else f.Stack = null;
        }

        /// <summary>지금 보이는 그림 (고친 장면은 캔버스 전체).</summary>
        public AnimPiece Look(AnimFrame f)
        {
            if (f.Stack == null) return f.Flat;
            f.Stack.Compose();
            return new AnimPiece(f.Stack.Flat, 0, 0, W, H);
        }

        /// <summary>그림이 바뀌면 달라지는 값 (작은 그림을 다시 만들지).</summary>
        public static object LookKey(AnimFrame f) { return f.Stack != null && f.Stack.Dirty ? (object)(((long)f.Stack.GetHashCode() << 32) + f.Stack.Looks) : f.Flat; }

        /// <summary>모든 장면에서 그림이 있는 네모 (다 비었으면 null).</summary>
        public int[] Bounds(AnimFrame skip = null)
        {
            var b = new[] { W, H, 0, 0 };
            foreach (var f in Frames)
            {
                if (f == skip) continue;
                var p = Look(f); int x0, y0, x1, y1;
                if (!new PaintDoc.View(p.Px, p.W, p.H).Bounds(out x0, out y0, out x1, out y1)) continue;
                b[0] = Math.Min(b[0], Math.Max(0, x0 + p.X)); b[1] = Math.Min(b[1], Math.Max(0, y0 + p.Y)); b[2] = Math.Max(b[2], Math.Min(W, x1 + p.X)); b[3] = Math.Max(b[3], Math.Min(H, y1 + p.Y));
            }
            return b[2] > b[0] ? b : null;
        }

        /// <summary>조각에서 캔버스의 box 자리만 (x0,y0,x1,y1).</summary>
        public static byte[] Crop(AnimPiece p, int[] box)
        {
            int w = box[2] - box[0], h = box[3] - box[1]; var o = new byte[w * h * 4];
            int x0 = Math.Max(box[0], p.X), x1 = Math.Min(box[2], p.X + p.W);
            if (x1 > x0) for (int y = Math.Max(box[1], p.Y); y < Math.Min(box[3], p.Y + p.H); y++) Buffer.BlockCopy(p.Px, ((y - p.Y) * p.W + x0 - p.X) * 4, o, ((y - box[1]) * w + x0 - box[0]) * 4, (x1 - x0) * 4);
            return o;
        }

        // ── 되돌리기 ──
        sealed class Part { public AnimFrame F; public bool Step; public AnimPiece A, B; public Dictionary<string, object> SA; public PaintStack Keep; } // Step: 그 장면의 레이어 묶음에서 한 단계 / 아니면 그림을 통째로
        sealed class Entry { public AnimFrame Main; public readonly List<Part> Parts = new List<Part>(); public AnimFrame[] OrderA, OrderB; public int[] DelayA, DelayB; public int AtA, AtB; public string Key; }
        readonly List<Entry> undo = new List<Entry>(), redo = new List<Entry>();
        const long MaxBytes = 400L * 1024 * 1024;

        public bool CanUndo { get { return undo.Count > 0 && !Cur.Stack.Busy; } }
        public bool CanRedo { get { return redo.Count > 0 && !Cur.Stack.Busy; } }

        void Push(Entry e)
        {
            undo.Add(e); redo.Clear(); Dirty = true;
            if (undo.Count > 500) undo.RemoveAt(0);
            long n = 0;
            for (int i = undo.Count - 1; i >= 0; i--)
            {
                foreach (var p in undo[i].Parts) if (p.A != null) n += p.A.Px.Length;
                if (n > MaxBytes && i < undo.Count - 1) { undo.RemoveRange(0, i + 1); break; }
            }
        }

        /// <summary>지금 장면에서 그린 것을 줄에 올려요 (그릴 때마다 부르면 돼요).</summary>
        public void Poll()
        {
            var f = Cur; var s = f.Stack;
            if (s == null || s.Busy) return;
            int n = s.UndoCount;
            // 만들다 만 도형처럼 스스로 되돌린 단계는 줄에서도 빼요
            for (; f.Seen > n; f.Seen--) { int i = undo.FindLastIndex(e => e.Main == f && e.Parts.Count == 1 && e.Parts[0].Step); if (i >= 0) undo.RemoveAt(i); }
            if (s.Serial == f.SeenSerial) return;
            for (; f.Seen < n; f.Seen++) { var e = new Entry { Main = f }; e.Parts.Add(new Part { F = f, Step = true }); Push(e); }
            f.Seen = n; f.SeenSerial = s.Serial; Dirty = true;
        }

        public void Undo() { Poll(); Run(undo, redo, true); }
        public void Redo() { Poll(); Run(redo, undo, false); }

        void Run(List<Entry> from, List<Entry> to, bool un)
        {
            if (Cur.Stack.Busy) return;
            while (from.Count > 0)
            {
                var e = from[from.Count - 1]; from.RemoveAt(from.Count - 1); bool any = false;
                if (e.OrderA != null) { Arrange(un ? e.OrderA : e.OrderB, un ? e.DelayA : e.DelayB, un ? e.AtA : e.AtB); any = true; }
                foreach (var p in e.Parts)
                {
                    if (p.Step)
                    {
                        var s = p.F.Stack; if (s == null) continue;
                        if (un ? !s.CanUndo : !s.CanRedo) continue;
                        if (un) s.Undo(); else s.Redo();
                        p.F.Seen = s.UndoCount; p.F.SeenSerial = s.Serial; any = true;
                    }
                    else
                    {
                        // 그 뒤에 이 장면을 고쳤다가 되돌린 묶음은 (B에서 시작한 것) 다시 실행할 때를 위해 넣어 둬요
                        if (un) { p.Keep = p.F.Stack != null && p.F.Stack.Dirty ? p.F.Stack : null; p.F.Stack = null; p.F.Flat = p.A; p.F.Saved = p.SA; }
                        else { p.F.Stack = p.Keep; p.Keep = null; p.F.Flat = p.B; p.F.Saved = null; }
                        any = true;
                    }
                }
                if (!any) continue; // 메모리 제한으로 버려진 단계
                to.Add(e);
                int m = e.Main != null ? Frames.IndexOf(e.Main) : -1;
                Go(m >= 0 ? m : at);
                return;
            }
        }

        void Arrange(AnimFrame[] order, int[] delay, int now)
        {
            var was = at < Frames.Count ? Frames[at] : null;
            Frames.Clear(); Frames.AddRange(order);
            for (int i = 0; i < order.Length; i++) order[i].Delay = delay[i];
            at = Math.Max(0, Math.Min(Frames.Count - 1, now));
            if (was != null && was != Frames[at]) Rest(was);
            Open(Frames[at]);
        }

        void Order(List<AnimFrame> after, int now, Action change = null, string key = null)
        {
            Poll();
            var e = new Entry { OrderA = Frames.ToArray(), DelayA = Delays(), AtA = at, Key = key };
            if (change != null) change();
            var d = new int[after.Count]; for (int i = 0; i < d.Length; i++) d[i] = after[i].Delay;
            e.OrderB = after.ToArray(); e.DelayB = d; e.AtB = now;
            var last = undo.Count > 0 && redo.Count == 0 ? undo[undo.Count - 1] : null;
            if (key != null && last != null && last.Key == key) { last.OrderB = e.OrderB; last.DelayB = d; last.AtB = now; } else Push(e); // 끄는 동안은 한 단계
            Arrange(e.OrderB, d, now);
        }

        public int[] Delays() { var d = new int[Frames.Count]; for (int i = 0; i < d.Length; i++) d[i] = Frames[i].Delay; return d; }
        public int Total { get { int t = 0; foreach (var f in Frames) t += f.Delay; return t; } }

        // ── 장면 ── (모두 한 단계)
        public const int MaxFrames = 1000, MinDelay = 20, MaxDelay = 2000;

        /// <summary>지금 장면 바로 뒤에 똑같은 장면.</summary>
        public bool Duplicate()
        {
            if (Cur.Stack.Busy || Frames.Count >= MaxFrames) return false;
            Poll();
            var f = Cur; var n = new AnimFrame { Flat = f.Flat, Delay = f.Delay, Saved = f.Saved };
            if (f.Stack.Dirty) { n.Stack = f.Stack.Padded(0, 0, 0, 0); n.Stack.Touch(); n.SeenSerial = n.Stack.Serial; }
            var o = new List<AnimFrame>(Frames); o.Insert(at + 1, n);
            Order(o, at + 1);
            return true;
        }

        public bool Remove(int i)
        {
            if (Cur.Stack.Busy || Frames.Count < 2 || i < 0 || i >= Frames.Count) return false;
            var o = new List<AnimFrame>(Frames); o.RemoveAt(i);
            Order(o, i < at ? at - 1 : Math.Min(at, o.Count - 1));
            return true;
        }

        /// <summary>from번째를 to번째 앞으로 (to = 개수면 맨 뒤).</summary>
        public bool Move(int from, int to)
        {
            if (Cur.Stack.Busy || from < 0 || from >= Frames.Count || to == from || to == from + 1) return false;
            var cur = Cur; var f = Frames[from]; var o = new List<AnimFrame>(Frames);
            o.Insert(Math.Max(0, Math.Min(o.Count, to)), null); o.Remove(f); o[o.IndexOf(null)] = f;
            Order(o, o.IndexOf(cur));
            return true;
        }

        /// <summary>보이는 시간 (ms). every: 모든 장면을 같은 시간으로. 끄는 동안은 (Seal 전까지) 한 단계.</summary>
        public void SetDelay(int ms, bool every)
        {
            if (Cur.Stack.Busy) return;
            ms = Math.Max(MinDelay, Math.Min(MaxDelay, ms));
            if (every ? Frames.TrueForAll(x => x.Delay == ms) : Cur.Delay == ms) return;
            Order(new List<AnimFrame>(Frames), at, () => { if (every) foreach (var f in Frames) f.Delay = ms; else Cur.Delay = ms; }, "delay" + every + Cur.GetHashCode());
        }

        public void Seal() { if (undo.Count > 0) undo[undo.Count - 1].Key = null; }

        // ── 모든 장면에 같이 ──
        /// <summary>
        /// 지금 장면에 방금 한 일을 나머지 장면에도 해요. 되돌리기는 지금 장면 것과 합쳐 한 번. 바뀐 장면 수를 돌려줘요.
        /// </summary>
        public int Others(Action<PaintStack> act)
        {
            int before = Cur.SeenSerial; Poll(); bool step = Cur.SeenSerial != before;
            var parts = new Part[Frames.Count]; var jobs = new List<Action>();
            for (int i0 = 0; i0 < Frames.Count; i0++)
            {
                if (i0 == at) continue;
                int i = i0; var f = Frames[i];
                if (f.Stack == null && f.Saved != null) Open(f); // 저장해 둔 레이어는 레이어째 고쳐요
                if (f.Stack != null)
                {
                    int was = f.Stack.Serial; act(f.Stack);
                    if (f.Stack.Serial != was) { parts[i] = new Part { F = f, Step = true }; f.Seen = f.Stack.UndoCount; f.SeenSerial = f.Stack.Serial; }
                    Rest(f);
                    continue;
                }
                jobs.Add(() =>
                {
                    var s = new PaintStack(W, H); s.Load(new PaintLayer { Doc = new PaintDoc(Canvas(f.Flat), W, H), Name = LayerName }); int was = s.Serial; act(s);
                    if (s.Serial == was) return;
                    s.Settle(); byte[] now; int x0, y0, x1, y1;
                    if (s.Layers.Count == 1 && s.Cur.Visible && s.Cur.Opacity >= 1) now = s.Cur.Doc.Px; else { s.Compose(); now = s.Flat; }
                    if (!new PaintDoc.View(now, W, H).Bounds(out x0, out y0, out x1, out y1)) { x0 = y0 = 0; x1 = y1 = 1; }
                    var b = new[] { Math.Min(x0, f.Flat.X), Math.Min(y0, f.Flat.Y), Math.Max(x1, f.Flat.X + f.Flat.W), Math.Max(y1, f.Flat.Y + f.Flat.H) };
                    parts[i] = new Part { F = f, A = f.Flat, SA = f.Saved, B = new AnimPiece(Crop(new AnimPiece(now, 0, 0, W, H), b), b[0], b[1], b[2] - b[0], b[3] - b[1]) };
                });
            }
            Work.Run(jobs);
            int n = 0; foreach (var p in parts) if (p != null) n++;
            if (n == 0) return 0;
            var e = step && undo.Count > 0 && undo[undo.Count - 1].Main == Cur ? undo[undo.Count - 1] : null;
            bool made = e == null; if (made) e = new Entry { Main = Cur };
            foreach (var p in parts) if (p != null) { e.Parts.Add(p); if (!p.Step) p.F.Flat = p.B; }
            if (made) Push(e); else { undo.RemoveAt(undo.Count - 1); Push(e); }
            return n;
        }
    }
}
