// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Runtime.InteropServices;
using System.Threading;
using DMNoteKeyViewer.Core;

namespace DMNoteKeyViewer
{
    /// <summary>
    /// 키 소리를 게임(유니티)의 큰 소리 버퍼를 거치지 않고 윈도우(WASAPI 공유 모드)로 바로 내요.
    /// 게임 소리 설정은 건드리지 않아요 (판정·싱크 그대로). 안 되면 Ready가 false라서 원래 방식으로 내요.
    /// </summary>
    public static class FastAudio
    {
        [DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr reserved, int kind);
        [DllImport("ole32.dll")] static extern void CoUninitialize();
        [DllImport("ole32.dll")] static extern int CoCreateInstance(ref Guid cls, IntPtr outer, int ctx, ref Guid iid, out IntPtr obj);
        [DllImport("ole32.dll")] static extern void CoTaskMemFree(IntPtr p);
        [DllImport("kernel32.dll")] static extern IntPtr CreateEventW(IntPtr sec, int manual, int initial, IntPtr name);
        [DllImport("kernel32.dll")] static extern int WaitForSingleObject(IntPtr h, int ms);
        [DllImport("kernel32.dll")] static extern int CloseHandle(IntPtr h);
        [DllImport("avrt.dll", CharSet = CharSet.Unicode)] static extern IntPtr AvSetMmThreadCharacteristicsW(string task, ref int index);
        [DllImport("avrt.dll")] static extern int AvRevertMmThreadCharacteristics(IntPtr h);

        // 숫자는 윈도우 헤더(mmdeviceapi.h, audioclient.h)에 적힌 함수 자리
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FEndpoint(IntPtr me, int flow, int role, out IntPtr dev);   // 4
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FActivate(IntPtr me, ref Guid iid, int ctx, IntPtr prm, out IntPtr obj); // 3
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FOut(IntPtr me, out IntPtr p);                             // 5 GetId, 8 GetMixFormat
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FInit(IntPtr me, int mode, int flags, long buffer, long period, IntPtr fmt, IntPtr session); // 3
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FInt(IntPtr me, out int v);                                // 4 GetBufferSize, 6 GetCurrentPadding
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FPeriod(IntPtr me, out long def, out long min);            // 9
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FDo(IntPtr me);                                            // 10 Start, 11 Stop
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FEvent(IntPtr me, IntPtr h);                               // 13
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FService(IntPtr me, ref Guid iid, out IntPtr obj);         // 14
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FEngine(IntPtr me, IntPtr fmt, out int def, out int unit, out int min, out int max); // 18
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FInit3(IntPtr me, int flags, int period, IntPtr fmt, IntPtr session); // 20
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FGetBuf(IntPtr me, int frames, out IntPtr data);           // 3
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FRelBuf(IntPtr me, int frames, int flags);                 // 4

        static Guid Enumerator = new Guid("bcde0395-e52f-467c-8e3d-c4579291692e"), IEnumerator = new Guid("a95664d2-9614-4f35-a746-de8db63617e6"),
            Client = new Guid("1cb9ad4c-dbfa-4c32-b178-c2f568a703b2"), Client3 = new Guid("7ed4ee07-8e67-4cd4-8c1a-2b7a5987ad42"), Render = new Guid("f294acfc-3146-4483-a7bf-addca7c260e2");
        const int EventDriven = 0x40000, Silent = 2;

        public static readonly KeyMixer Mixer = new KeyMixer();
        static volatile int rate;
        sealed class Token { public volatile bool Stop; }
        static volatile Token cur; // 지금 돌아야 하는 스레드 (끄자마자 다시 켜도 서로 안 섞이게)

        /// <summary>출력이 돌고 있을 때만 주파수, 아니면 0 (그때는 원래 방식으로).</summary>
        public static int Rate { get { return rate; } }

        /// <summary>쓸 키 소리가 있을 때만 켜 둬요 (메인 스레드).</summary>
        public static void Set(bool on)
        {
            var c = cur;
            if (!on || Plat.Mac) { if (c != null) { c.Stop = true; cur = null; rate = 0; Mixer.Clear(); } return; }
            if (c != null) return;
            var t = new Token(); cur = t;
            new Thread(() => Run(t)) { IsBackground = true, Name = "DMNoteKeyViewer.KeySound", Priority = System.Threading.ThreadPriority.Highest }.Start();
        }

        static T Fn<T>(IntPtr obj, int slot) where T : class
        {
            return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj), slot * IntPtr.Size), typeof(T));
        }
        static void Free(ref IntPtr p) { if (p != IntPtr.Zero) { Marshal.Release(p); p = IntPtr.Zero; } }
        static void Must(int hr, string what) { if (hr < 0) throw new Exception(what + " 0x" + hr.ToString("X8")); }

        static void Run(Token me)
        {
            int co = -1; string last = null; int task = 0; IntPtr mm = IntPtr.Zero;
            try
            {
                co = CoInitializeEx(IntPtr.Zero, 0);
                try { mm = AvSetMmThreadCharacteristicsW("Pro Audio", ref task); } catch (Exception) { }
                while (!me.Stop)
                {
                    try { Session(me, ref last); }
                    catch (DllNotFoundException) { throw; }
                    catch (EntryPointNotFoundException) { throw; }
                    catch (Exception e) { if (last != e.Message) { last = e.Message; Main.Log("키 소리 빠른 출력 안 됨 (원래 방식으로 내요): " + e.Message); } }
                    Off(me);
                    for (int i = 0; i < 20 && !me.Stop && last != null; i++) Thread.Sleep(100); // 잠시 뒤 다시 (장치가 바뀐 거면 바로)
                }
            }
            catch (Exception e) { Main.Log("키 소리 빠른 출력을 쓸 수 없어요: " + e.Message); }
            finally
            {
                Off(me);
                try { if (mm != IntPtr.Zero) AvRevertMmThreadCharacteristics(mm); if (co >= 0) CoUninitialize(); } catch (Exception) { }
            }
        }

        static void Off(Token me) { if (ReferenceEquals(cur, me)) { rate = 0; Mixer.Clear(); } }

        static string DefaultId(IntPtr en, out IntPtr dev)
        {
            Must(Fn<FEndpoint>(en, 4)(en, 0, 0, out dev), "device");
            IntPtr s; Must(Fn<FOut>(dev, 5)(dev, out s), "id");
            try { return Marshal.PtrToStringUni(s); } finally { CoTaskMemFree(s); }
        }

        /// <summary>기본 출력 장치 하나를 열고, 장치가 바뀌거나 끌 때까지 소리를 넣어요.</summary>
        static void Session(Token me, ref string last)
        {
            IntPtr en = IntPtr.Zero, dev = IntPtr.Zero, client = IntPtr.Zero, render = IntPtr.Zero, fmt = IntPtr.Zero, ev = IntPtr.Zero; bool started = false;
            try
            {
                Must(CoCreateInstance(ref Enumerator, IntPtr.Zero, 23, ref IEnumerator, out en), "enumerator");
                string id = DefaultId(en, out dev);
                ev = CreateEventW(IntPtr.Zero, 0, 0, IntPtr.Zero); if (ev == IntPtr.Zero) throw new Exception("event");
                int hz, ch, period = 0;
                // 새 방식: 윈도우 출력의 한 덩어리를 5ms쯤으로 (드라이버가 되는 만큼)
                if (Fn<FActivate>(dev, 3)(dev, ref Client3, 23, IntPtr.Zero, out client) >= 0)
                {
                    Must(Fn<FOut>(client, 8)(client, out fmt), "format"); Format(fmt, out hz, out ch);
                    int def, unit, min, max;
                    if (Fn<FEngine>(client, 18)(client, fmt, out def, out unit, out min, out max) >= 0 && unit > 0)
                    {
                        int p = Math.Max(min, Math.Min(max, (hz / 200 + unit - 1) / unit * unit));
                        if (Fn<FInit3>(client, 20)(client, EventDriven, p, fmt, IntPtr.Zero) >= 0) period = p;
                    }
                    if (period == 0) { Free(ref client); CoTaskMemFree(fmt); fmt = IntPtr.Zero; } // 한 번 실패한 건 다시 못 써요
                }
                if (period == 0)
                {
                    Must(Fn<FActivate>(dev, 3)(dev, ref Client, 23, IntPtr.Zero, out client), "activate");
                    Must(Fn<FOut>(client, 8)(client, out fmt), "format"); Format(fmt, out hz, out ch);
                    long def, min; Must(Fn<FPeriod>(client, 9)(client, out def, out min), "period");
                    Must(Fn<FInit>(client, 3)(client, 0, EventDriven, 0, 0, fmt, IntPtr.Zero), "init");
                    period = (int)(def * hz / 10000000);
                }
                else Format(fmt, out hz, out ch);
                int size; Must(Fn<FInt>(client, 4)(client, out size), "size");
                Must(Fn<FEvent>(client, 13)(client, ev), "set event");
                Must(Fn<FService>(client, 14)(client, ref Render, out render), "service");
                var pad = Fn<FInt>(client, 6); var get = Fn<FGetBuf>(render, 3); var rel = Fn<FRelBuf>(render, 4);
                // 쌓아 두는 양: 덩어리 둘 (너무 적으면 끊기고, 많으면 늦어요)
                int keep = Math.Min(size, Math.Max(period * 2, 1)); var mix = new float[size * 2]; var outp = ch == 2 ? mix : new float[size * ch];
                IntPtr data;
                Must(get(render, keep, out data), "buffer"); Must(rel(render, keep, Silent), "release");
                Must(Fn<FDo>(client, 10)(client), "start"); started = true;
                last = null; if (me.Stop) return; rate = hz; if (me.Stop) { Off(me); return; }
                Main.Log("키 소리 빠른 출력: " + hz + "Hz " + ch + "채널, 한 덩어리 " + (period * 1000f / hz).ToString("0.0") + "ms");
                int idle = 0; long checkAt = Environment.TickCount;
                while (!me.Stop)
                {
                    if (WaitForSingleObject(ev, 500) != 0 && ++idle > 4) throw new Exception("no event"); else if (idle > 0) idle--;
                    int queued; Must(pad(client, out queued), "padding");
                    int n = keep - queued;
                    if (n > 0)
                    {
                        Must(get(render, n, out data), "buffer");
                        bool any = Mixer.Fill(mix, n);
                        if (any)
                        {
                            if (ch != 2) Spread(mix, outp, n, ch);
                            Marshal.Copy(outp, 0, data, n * ch);
                        }
                        Must(rel(render, n, any ? 0 : Silent), "release");
                    }
                    if (Environment.TickCount - checkAt > 2000)
                    {
                        // 이어폰을 꽂는 등 기본 장치가 바뀌면 따라가요
                        checkAt = Environment.TickCount; IntPtr d2 = IntPtr.Zero;
                        try { if (DefaultId(en, out d2) != id) return; } finally { Free(ref d2); }
                    }
                }
            }
            finally
            {
                if (started) try { Fn<FDo>(client, 11)(client); } catch (Exception) { }
                Free(ref render); Free(ref client); Free(ref dev); Free(ref en);
                if (fmt != IntPtr.Zero) CoTaskMemFree(fmt);
                if (ev != IntPtr.Zero) CloseHandle(ev);
            }
        }

        /// <summary>윈도우 공유 출력은 늘 32비트 실수예요. 아니면 안 써요.</summary>
        static void Format(IntPtr f, out int hz, out int ch)
        {
            int tag = (ushort)Marshal.ReadInt16(f, 0), bits = Marshal.ReadInt16(f, 14); ch = Marshal.ReadInt16(f, 2); hz = Marshal.ReadInt32(f, 4);
            if (tag == 0xFFFE) tag = Marshal.ReadInt32(f, 24);
            if (tag != 3 || bits != 32 || ch < 1 || hz < 8000) throw new Exception("format " + tag + "/" + bits + "/" + ch);
        }

        static void Spread(float[] s, float[] o, int n, int ch)
        {
            for (int i = 0; i < n; i++)
            {
                if (ch == 1) { o[i] = (s[i * 2] + s[i * 2 + 1]) * 0.5f; continue; }
                int k = i * ch; o[k] = s[i * 2]; o[k + 1] = s[i * 2 + 1];
                for (int c = 2; c < ch; c++) o[k + c] = 0;
            }
        }
    }
}
