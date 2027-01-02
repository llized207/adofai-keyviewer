// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026-2027 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace DMNoteKeyViewer
{
    /// <summary>
    /// 캠 기기 자체의 화이트 밸런스 (OBS의 [비디오 구성]과 같은 값). 나온 영상에 색을 입히는 게 아니라 캠이 찍을 때부터 바뀌어요.
    /// 윈도우에 물어보는 일은 오래 걸릴 수 있어서 따로 도는 스레드에서만 해요. 고른 값은 캠마다 이 컴퓨터에 저장해요.
    /// </summary>
    public static class CamWhite
    {
        public sealed class Info
        {
            public volatile bool Ready, Ok; // Ready: 물어봤어요, Ok: 이 캠은 바꿀 수 있어요
            public int Min, Max, Step, Def, Value; public bool HasAuto, Auto;
            internal bool Asked;
        }

        sealed class Job { public bool Write, Auto, Fresh; public int Value; }

        static readonly object gate = new object();
        static readonly Dictionary<string, Info> infos = new Dictionary<string, Info>();
        static readonly Dictionary<string, Job> jobs = new Dictionary<string, Job>();
        static readonly HashSet<string> again = new HashSet<string>(); // 캠을 다시 꽂았을 수 있어서 새로 열어야 하는 것
        static bool running;
        internal static Action<string> Log = s => { };

        /// <summary>이 캠의 값 (메인 스레드). 처음이면 물어보기 시작하고, 답이 올 때까지 Ready가 꺼져 있어요.</summary>
        public static Info Get(string dev)
        {
            lock (gate)
            {
                Info i; if (!infos.TryGetValue(dev, out i)) infos[dev] = i = new Info();
                if (!i.Asked) { i.Asked = true; Put(dev, new Job()); }
                return i;
            }
        }

        public static void Set(string dev, bool auto, int value)
        {
            lock (gate)
            {
                Info i; if (!infos.TryGetValue(dev, out i)) infos[dev] = i = new Info();
                i.Asked = true;
                if (i.Ok) { i.Auto = auto; i.Value = value = Snap(i, value); }
                Put(dev, new Job { Write = true, Auto = auto, Value = value });
            }
        }

        /// <summary>캠이 켜졌어요: 저장한 값이 있으면 다시 넣고, 없으면 다음에 볼 때 새로 읽어요 (뽑았다 꽂으면 캠이 잊어버려요).</summary>
        public static void Started(string dev, string saved)
        {
            bool auto; int v;
            bool has = Parse(saved, out auto, out v); if (has) Set(dev, auto, v);
            lock (gate)
            {
                Info i; Job j; if (!has && infos.TryGetValue(dev, out i)) i.Asked = false;
                if (jobs.TryGetValue(dev, out j)) j.Fresh = true; else if (!has) again.Add(dev);
            }
        }

        public static string Text(bool auto, int v) { return auto ? "auto" : v.ToString(System.Globalization.CultureInfo.InvariantCulture); }
        public static bool Parse(string s, out bool auto, out int v)
        {
            v = 0; auto = s == "auto";
            return auto || int.TryParse(s, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out v);
        }

        internal static int Snap(Info i, int v)
        {
            v = Math.Max(i.Min, Math.Min(i.Max, v)); int st = Math.Max(1, i.Step);
            return Math.Min(i.Max, i.Min + (v - i.Min + st / 2) / st * st);
        }

        static void Put(string dev, Job j)
        {
            Job old; if (!j.Write && jobs.TryGetValue(dev, out old) && old.Write) return; // 넣을 값이 있으면 넣으면서 읽어요
            j.Fresh |= again.Remove(dev) || jobs.TryGetValue(dev, out old) && old.Fresh;
            jobs[dev] = j; Monitor.PulseAll(gate);
            if (running) return;
            running = true;
            new Thread(Run) { IsBackground = true, Name = "DMNoteKeyViewer.CamWhite" }.Start();
        }

        static void Run()
        {
            int co = -1; string openDev = null; IntPtr amp = IntPtr.Zero;
            try { co = CoInitializeEx(IntPtr.Zero, 0); } catch (Exception) { }
            try
            {
                while (true)
                {
                    string dev = null; Job j = null;
                    lock (gate)
                    {
                        if (jobs.Count == 0 && !Monitor.Wait(gate, 3000) && lastSet != null) { Log("캠 화이트 밸런스 넣음: " + lastSet); lastSet = null; } // 끄는 동안 계속 쓰게 잠깐 열어 둬요
                        foreach (var k in jobs) { dev = k.Key; j = k.Value; break; }
                        if (dev == null) { running = false; return; }
                        jobs.Remove(dev);
                    }
                    try
                    {
                        if (openDev != dev || j.Fresh) { Free(ref amp); openDev = dev; amp = Open(dev); }
                        Do(dev, j, amp);
                    }
                    catch (Exception e)
                    {
                        Free(ref amp); openDev = null; Log("캠 화이트 밸런스를 못 다뤘어요: " + dev + " " + e.Message);
                        lock (gate) { var i = infos[dev]; i.Ok = false; i.Ready = true; }
                    }
                }
            }
            finally { Free(ref amp); if (co >= 0) CoUninitialize(); }
        }

        static string lastSet;

        static void Do(string dev, Job j, IntPtr amp)
        {
            int min = 0, max = 0, step = 0, def = 0, caps = 0, val = 0, fl = 0;
            bool ok = amp != IntPtr.Zero && Fn<FRange>(amp, 3)(amp, White, out min, out max, out step, out def, out caps) >= 0 && max > min;
            bool first;
            lock (gate)
            {
                var i = infos[dev]; first = !i.Ready;
                if (ok) { i.Min = min; i.Max = max; i.Step = step; i.Def = def; i.HasAuto = (caps & 1) != 0; if (j.Write) { j.Value = Snap(i, j.Value); j.Auto &= i.HasAuto; } }
            }
            if (ok && j.Write)
            {
                int hr = Fn<FSet>(amp, 4)(amp, White, j.Value, j.Auto ? 1 : 2);
                lastSet = dev + " " + Text(j.Auto, j.Value) + " (0x" + hr.ToString("X8") + ")";
                if (hr < 0) Log("캠 화이트 밸런스가 안 들어갔어요: " + dev + " 0x" + hr.ToString("X8"));
            }
            if (ok && Fn<FGet>(amp, 5)(amp, White, out val, out fl) < 0) { val = j.Write ? j.Value : def; fl = j.Write && !j.Auto ? 2 : 1; }
            if (ok && j.Write) lastSet += ", 읽어 보니 " + val + ((fl & 1) != 0 ? " 자동" : " 수동");
            lock (gate)
            {
                var i = infos[dev]; Job next;
                if (ok && !(jobs.TryGetValue(dev, out next) && next.Write)) { i.Value = j.Write && !j.Auto ? j.Value : Snap(i, val); i.Auto = i.HasAuto && (fl & 1) != 0; }
                i.Ok = ok; i.Ready = true;
            }
            if (first) Log("캠 화이트 밸런스: " + dev + (ok ? " " + min + "~" + max + " (기본 " + def + ", 지금 " + ((fl & 1) != 0 ? "자동" : val.ToString()) + ")" : " 지원 안 함") + " / 윈도우 캠: " + why);
        }

        // ── 윈도우 (DirectShow) ──
        const int White = 7;
        static Guid DevEnum = new Guid("62BE5D10-60EB-11d0-BD3B-00A0C911CE86"), ICreateDevEnum = new Guid("29840822-5B84-11D0-BD3B-00A0C911CE86"), VideoIn = new Guid("860BB310-5D01-11d0-BD3B-00A0C911CE86"),
            IPropertyBag = new Guid("55272A00-42CB-11CE-8135-00AA004BB851"), IBaseFilter = new Guid("56a86895-0ad4-11ce-b03a-0020af0ba770"), IVideoProcAmp = new Guid("C6E13360-30AC-11d0-A18C-00A0C9118956");
        [DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr reserved, int kind);
        [DllImport("ole32.dll")] static extern void CoUninitialize();
        [DllImport("ole32.dll")] static extern int CoCreateInstance(ref Guid cls, IntPtr outer, int ctx, ref Guid iid, out IntPtr obj);
        [DllImport("oleaut32.dll")] static extern int VariantClear(IntPtr v);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FClass(IntPtr me, ref Guid cls, out IntPtr en, int flags);         // ICreateDevEnum 3
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FNext(IntPtr me, int n, out IntPtr one, IntPtr got);                // IEnumMoniker 3
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FBind(IntPtr me, IntPtr ctx, IntPtr left, ref Guid iid, out IntPtr o); // IMoniker 8, 9
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FRead(IntPtr me, IntPtr name, IntPtr variant, IntPtr log);           // IPropertyBag 3
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FRange(IntPtr me, int prop, out int min, out int max, out int step, out int def, out int caps); // IAMVideoProcAmp 3
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FSet(IntPtr me, int prop, int value, int flags);                    // 4
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FGet(IntPtr me, int prop, out int value, out int flags);            // 5

        static T Fn<T>(IntPtr obj, int slot) where T : class { return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj), slot * IntPtr.Size), typeof(T)); }
        static void Free(ref IntPtr p) { if (p != IntPtr.Zero) { Marshal.Release(p); p = IntPtr.Zero; } }

        /// <summary>게임이 보는 캠 이름들 (목록 순서 그대로). 똑같은 캠이 두 대면 게임은 이름 뒤에 번호를 붙여서, 몇 번째인지로 짝을 맞춰요.</summary>
        public static volatile string[] Names;

        /// <summary>윈도우 캠 중 이름이 맞는 것들(match: 2 똑같음, 1 번호만 다름)에서 열어 볼 차례. 몇 번째인지 알면 그것 하나만.</summary>
        internal static List<int> Pick(string dev, List<int> match, string[] names)
        {
            var r = new List<int>(); int same = match.FindAll(m => m == 2).Count;
            if (same == 1) { r.Add(match.IndexOf(2)); return r; }
            for (int i = 0; i < match.Count; i++) if (same == 0 || match[i] == 2) r.Add(i);
            if (r.Count < 2 || names == null) return r;
            int at = -1, n = 0;
            foreach (var s in names) if (Match(dev, s) > 0) { if (s == dev) at = n; n++; }
            return n > 1 && at >= 0 ? at < r.Count ? new List<int> { r[at] } : new List<int>() : r;
        }

        /// <summary>4.27.1은 같은 이름의 캠 중 첫째에 값을 넣었어요. 그걸 한 번만 자동으로 되돌려요.</summary>
        public static volatile bool Repair;

        static void BackToAuto(IntPtr mk)
        {
            IntPtr flt = IntPtr.Zero, amp = IntPtr.Zero; int a, b, c, d, caps;
            try
            {
                if (Fn<FBind>(mk, 8)(mk, IntPtr.Zero, IntPtr.Zero, ref IBaseFilter, out flt) < 0 || flt == IntPtr.Zero) return;
                if (Marshal.QueryInterface(flt, ref IVideoProcAmp, out amp) < 0 || amp == IntPtr.Zero) return;
                if (Fn<FRange>(amp, 3)(amp, White, out a, out b, out c, out d, out caps) >= 0 && (caps & 1) != 0) Fn<FSet>(amp, 4)(amp, White, d, 1);
            }
            finally { Free(ref amp); Free(ref flt); }
        }

        static string why = ""; // 마지막으로 찾으면서 있었던 일 (로그)

        /// <summary>게임이 보는 이름(뒤에 번호가 붙기도 해요)과 윈도우 이름이 얼마나 맞는지. 2 똑같음, 1 번호만 다름, 0 다른 캠.</summary>
        internal static int Match(string dev, string name)
        {
            if (string.IsNullOrEmpty(name)) return 0;
            dev = dev.Trim(); name = name.Trim();
            if (string.Equals(dev, name, StringComparison.OrdinalIgnoreCase)) return 2;
            return string.Equals(NoNumber(dev), NoNumber(name), StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        }

        /// <summary>끝에 붙은 " 1", " #2", " (3)"을 떼요. 모델 번호(C920)는 띄어쓰기가 없어서 그대로예요.</summary>
        static string NoNumber(string s)
        {
            int e = s.Length; while (e > 0 && (char.IsDigit(s[e - 1]) || s[e - 1] == '#' || s[e - 1] == '(' || s[e - 1] == ')')) e--;
            return e > 0 && e < s.Length && s[e - 1] == ' ' ? s.Substring(0, e).TrimEnd() : s;
        }

        /// <summary>그 캠의 화질 설정을 열어요. 이름이 똑같은 것, 없으면 번호만 다른 것 중에 되는 것. 없거나 지원 안 하면 0.</summary>
        static IntPtr Open(string dev)
        {
            IntPtr de = IntPtr.Zero, en = IntPtr.Zero; var found = new List<KeyValuePair<int, IntPtr>>(); var log = new System.Text.StringBuilder();
            try
            {
                int hr = CoCreateInstance(ref DevEnum, IntPtr.Zero, 1, ref ICreateDevEnum, out de);
                if (hr < 0) throw new Exception("0x" + hr.ToString("X8"));
                if (Fn<FClass>(de, 3)(de, ref VideoIn, out en, 0) != 0 || en == IntPtr.Zero) { why = "윈도우 캠 목록이 비어 있음"; return IntPtr.Zero; }
                for (int n = 0; n < 64; n++)
                {
                    IntPtr mk;
                    if (Fn<FNext>(en, 3)(en, 1, out mk, IntPtr.Zero) != 0 || mk == IntPtr.Zero) break;
                    string name = NameOf(mk); int m = Match(dev, name);
                    log.Append(log.Length > 0 ? ", " : "").Append('[').Append(name).Append(']');
                    if (m > 0) found.Add(new KeyValuePair<int, IntPtr>(m, mk)); else Free(ref mk);
                }
                var pick = Pick(dev, found.ConvertAll(f => f.Key), Names);
                if (Names != null) log.Append(" / 게임 캠: [").Append(string.Join("], [", Names)).Append(']');
                if (Repair && pick.Count == 1 && pick[0] > 0) { Repair = false; BackToAuto(found[0].Value); log.Append(" / 첫째 캠은 자동으로 되돌림"); }
                if (pick.Count > 0) log.Append(" →");
                foreach (int at in pick)
                {
                    var f = found[at]; log.Append(" 같은 이름 ").Append(found.Count).Append("개 중 ").Append(at + 1).Append("번째");
                    IntPtr flt = IntPtr.Zero, amp = IntPtr.Zero; int a, b, c, d, caps;
                    try
                    {
                        hr = Fn<FBind>(f.Value, 8)(f.Value, IntPtr.Zero, IntPtr.Zero, ref IBaseFilter, out flt);
                        if (hr < 0 || flt == IntPtr.Zero) { log.Append(" 열기 실패 0x").Append(hr.ToString("X8")); continue; }
                        hr = Marshal.QueryInterface(flt, ref IVideoProcAmp, out amp);
                        if (hr < 0 || amp == IntPtr.Zero) { log.Append(" 화질 설정 없음 0x").Append(hr.ToString("X8")); continue; }
                        hr = Fn<FRange>(amp, 3)(amp, White, out a, out b, out c, out d, out caps);
                        log.Append(" 범위 0x").Append(hr.ToString("X8")).Append(' ').Append(a).Append('~').Append(b).Append(" 방식 ").Append(caps);
                        if (hr < 0 || b <= a) { Free(ref amp); continue; }
                        return amp;
                    }
                    finally { Free(ref flt); }
                }
                return IntPtr.Zero;
            }
            finally { why = why.Length > 0 && log.Length == 0 ? why : log.ToString(); foreach (var f in found) Marshal.Release(f.Value); Free(ref en); Free(ref de); }
        }

        static string NameOf(IntPtr mk)
        {
            IntPtr bag = IntPtr.Zero, name = Marshal.StringToHGlobalUni("FriendlyName"), v = Marshal.AllocHGlobal(32);
            for (int i = 0; i < 32; i++) Marshal.WriteByte(v, i, 0);
            try
            {
                if (Fn<FBind>(mk, 9)(mk, IntPtr.Zero, IntPtr.Zero, ref IPropertyBag, out bag) < 0 || bag == IntPtr.Zero) return null;
                if (Fn<FRead>(bag, 3)(bag, name, v, IntPtr.Zero) < 0 || Marshal.ReadInt16(v) != 8) return null; // 8 = BSTR
                var s = Marshal.ReadIntPtr(v, 8); return s == IntPtr.Zero ? null : Marshal.PtrToStringUni(s);
            }
            finally { try { VariantClear(v); } catch (Exception) { } Marshal.FreeHGlobal(v); Marshal.FreeHGlobal(name); Free(ref bag); }
        }
    }
}
