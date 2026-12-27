// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using DMNoteKeyViewer.Core;

namespace DMNoteKeyViewer
{
    /// <summary>
    /// 영상(과 큰 소리 파일)에서 소리만 꺼내기. 윈도우에 들어 있는 미디어 기능(Media Foundation)을 바로 불러서 다른 프로그램을 안 켜요.
    /// 다른 스레드에서 하고, 원본은 읽기만 해요. 인터넷도 안 써요. 맥은 들어 있는 변환기(afconvert)로.
    /// </summary>
    public static class SoundRip
    {
        public const int MaxSeconds = 600;

        public sealed class Job
        {
            public string Input, Name, Error;
            public volatile bool Done, Cancelled;
            public volatile int Seconds;    // 지금까지 꺼낸 길이
            public bool Cut;                // 너무 길어서 앞부분만
            public short[] Data; public int Channels, Rate, Frames;
            public SoundPlayer.Wave Wave;
        }

        public static Job Start(string input)
        {
            var job = new Job { Input = Path.GetFullPath(input), Name = Path.GetFileNameWithoutExtension(input) };
            new Thread(() =>
            {
                try
                {
                    var g = new SoundGather();
                    if (Plat.Mac) MacRead(job, g); else WinRead(job, g);
                    if (!job.Cancelled && job.Error == null)
                    {
                        if (g.Frames == 0) job.Error = Loc.T("이 영상에는 소리가 없어요");
                        else
                        {
                            job.Data = g.Data; job.Channels = g.Channels; job.Rate = g.Rate; job.Frames = g.Frames;
                            var w = new SoundPlayer.Wave { Ms = g.Frames * 1000f / g.Rate };
                            SoundCut.Peaks(g.Data, g.Frames, g.Channels, 4096, out w.Lo, out w.Hi);
                            job.Wave = w;
                        }
                    }
                }
                catch (DllNotFoundException) { job.Error = Loc.T("윈도우에 미디어 기능이 없어요 (윈도우 설정의 선택적 기능에서 미디어 기능 팩을 추가해 주세요)"); }
                catch (Exception e) { job.Error = Loc.T("이 파일에서 소리를 꺼내지 못했어요. mp4로 바꿔 보세요"); Main.Log("소리 꺼내기 오류: " + e); }
                job.Done = true;
            }) { IsBackground = true, Name = "DMNoteKeyViewer.SoundRip" }.Start();
            return job;
        }

        // ── 윈도우 ──
        [DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr reserved, int kind);
        [DllImport("ole32.dll")] static extern void CoUninitialize();
        [DllImport("mfplat.dll")] static extern int MFStartup(int version, int flags);
        [DllImport("mfplat.dll")] static extern int MFShutdown();
        [DllImport("mfplat.dll")] static extern int MFCreateMediaType(out IntPtr type);
        [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)] static extern int MFCreateSourceReaderFromURL(string url, IntPtr attributes, out IntPtr reader);

        // 각 숫자는 윈도우 헤더(mfreadwrite.h, mfobjects.h)에 적힌 함수 자리
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FSelect(IntPtr me, int stream, int on);                  // 4
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FGetType(IntPtr me, int stream, out IntPtr type);        // 6
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FSetType(IntPtr me, int stream, IntPtr reserved, IntPtr type); // 7
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FRead(IntPtr me, int stream, int control, out int actual, out int flags, out long time, out IntPtr sample); // 9
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FGetInt(IntPtr me, ref Guid key, out int value);         // 7
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FGetGuid(IntPtr me, ref Guid key, out Guid value);       // 10
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FSetGuid(IntPtr me, ref Guid key, ref Guid value);       // 24
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FBuffer(IntPtr me, out IntPtr buffer);                   // 41
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FLock(IntPtr me, out IntPtr data, out int max, out int length); // 3
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FUnlock(IntPtr me);                                      // 4

        const int Audio = unchecked((int)0xFFFFFFFD), All = unchecked((int)0xFFFFFFFE);
        const int NoStream = unchecked((int)0xC00D36B3);
        static Guid Major = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), Sub = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"),
            Chs = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a"), Hz = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba"), Bits = new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669"),
            Sound = new Guid("73647561-0000-0010-8000-00aa00389b71"), Pcm = new Guid("00000001-0000-0010-8000-00aa00389b71"), Real = new Guid("00000003-0000-0010-8000-00aa00389b71");

        static T Fn<T>(IntPtr obj, int slot) where T : class
        {
            return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj), slot * IntPtr.Size), typeof(T));
        }

        static void Free(ref IntPtr p) { if (p != IntPtr.Zero) { Marshal.Release(p); p = IntPtr.Zero; } }
        static void Must(int hr, string what) { if (hr < 0) throw new Exception(what + " 0x" + hr.ToString("X8")); }

        static void WinRead(Job job, SoundGather g)
        {
            int co = CoInitializeEx(IntPtr.Zero, 0); IntPtr reader = IntPtr.Zero; bool up = false;
            try
            {
                Must(MFStartup(0x20070, 1), "MFStartup"); up = true;
                Must(MFCreateSourceReaderFromURL(job.Input, IntPtr.Zero, out reader), "open");
                var select = Fn<FSelect>(reader, 4);
                Must(select(reader, All, 0), "deselect");
                int hr = select(reader, Audio, 1);
                if (hr == NoStream) return; // 소리가 없는 영상
                Must(hr, "select");
                if (SetOut(reader, ref Pcm) < 0) Must(SetOut(reader, ref Real), "decode");
                if (!ReadFormat(reader, g)) throw new Exception("format");
                var read = Fn<FRead>(reader, 9); var buf = new byte[1 << 16]; int max = g.Rate * MaxSeconds;
                while (!job.Cancelled)
                {
                    int actual, flags, most, len; long time; IntPtr sample = IntPtr.Zero, mem = IntPtr.Zero, data;
                    try
                    {
                        Must(read(reader, Audio, 0, out actual, out flags, out time, out sample), "read");
                        if ((flags & 1) != 0) throw new Exception("stream error");
                        if ((flags & 0x20) != 0 && !ReadFormat(reader, g)) throw new Exception("format changed");
                        if (sample != IntPtr.Zero)
                        {
                            Must(Fn<FBuffer>(sample, 41)(sample, out mem), "buffer");
                            Must(Fn<FLock>(mem, 3)(mem, out data, out most, out len), "lock");
                            if (len > buf.Length) buf = new byte[len];
                            Marshal.Copy(data, buf, 0, len);
                            Fn<FUnlock>(mem, 4)(mem);
                            g.Add(buf, len, max);
                            job.Seconds = g.Frames / g.Rate;
                        }
                        if ((flags & 2) != 0) break;
                        if (g.Frames >= max) { job.Cut = true; break; }
                    }
                    finally { Free(ref mem); Free(ref sample); }
                }
            }
            finally
            {
                Free(ref reader);
                if (up) MFShutdown();
                if (co >= 0) CoUninitialize();
            }
        }

        static int SetOut(IntPtr reader, ref Guid sub)
        {
            IntPtr t; int hr = MFCreateMediaType(out t);
            if (hr < 0) return hr;
            try
            {
                var set = Fn<FSetGuid>(t, 24); set(t, ref Major, ref Sound); set(t, ref Sub, ref sub);
                return Fn<FSetType>(reader, 7)(reader, Audio, IntPtr.Zero, t);
            }
            finally { Free(ref t); }
        }

        static bool ReadFormat(IntPtr reader, SoundGather g)
        {
            IntPtr t; Must(Fn<FGetType>(reader, 6)(reader, Audio, out t), "type");
            try
            {
                var get = Fn<FGetInt>(t, 7); int ch, hz, bits; Guid sub;
                Must(get(t, ref Chs, out ch), "channels"); Must(get(t, ref Hz, out hz), "rate"); Must(get(t, ref Bits, out bits), "bits"); Must(Fn<FGetGuid>(t, 10)(t, ref Sub, out sub), "subtype");
                return (sub == Pcm || sub == Real) && g.Format(ch, hz, bits, sub == Real);
            }
            finally { Free(ref t); }
        }

        // ── 맥 ──
        static void MacRead(Job job, SoundGather g)
        {
            string dir = Path.Combine(Main.Mod.Path, "SoundCache"), stem = Path.Combine(dir, "rip-" + Guid.NewGuid().ToString("N")), wav = stem + ".wav", m4a = stem + ".m4a";
            Directory.CreateDirectory(dir);
            try
            {
                const string to = "-f WAVE -d LEI16@44100 ";
                // 영상을 바로 못 읽으면 소리만 m4a로 뺀 다음 한 번 더
                if (!Run("/usr/bin/afconvert", to + Q(job.Input) + " " + Q(wav)) && !(Run("/usr/bin/avconvert", "--source " + Q(job.Input) + " --output " + Q(m4a) + " --preset PresetAppleM4A") && Run("/usr/bin/afconvert", to + Q(m4a) + " " + Q(wav)))) throw new Exception("afconvert");
                int ch, hz; var x = WavFile.Read(File.ReadAllBytes(wav), out ch, out hz);
                if (x == null) return;
                int max = hz * MaxSeconds; job.Cut = x.Length / ch > max;
                if (!g.Format(ch, hz, 32, true)) throw new Exception("format");
                var b = new byte[x.Length * 4]; Buffer.BlockCopy(x, 0, b, 0, b.Length); g.Add(b, b.Length, max);
            }
            finally { try { File.Delete(wav); File.Delete(m4a); } catch (Exception) { } }
        }

        static string Q(string s) { return "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""; }

        static bool Run(string exe, string args)
        {
            if (!File.Exists(exe)) return false;
            var si = new ProcessStartInfo(exe, args) { UseShellExecute = false }; MacShell.Clean(si);
            using (var p = Process.Start(si)) { p.WaitForExit(); return p.ExitCode == 0; }
        }
    }
}
