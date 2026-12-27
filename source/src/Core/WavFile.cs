// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Text;

namespace DMNoteKeyViewer.Core
{
    /// <summary>WAV 읽고 쓰기, 그리고 여러 형식의 소리를 16비트로 모으기.</summary>
    public static class WavFile
    {
        /// <summary>한 샘플 → -1~1 (PCM 8/16/24/32, 실수 32/64).</summary>
        internal static float One(byte[] d, int o, int bits, bool real)
        {
            if (real) return bits == 64 ? (float)BitConverter.ToDouble(d, o) : BitConverter.ToSingle(d, o);
            switch (bits)
            {
                case 8: return (d[o] - 128) / 128f;
                case 16: return BitConverter.ToInt16(d, o) / 32768f;
                case 24: return ((d[o] << 8 | d[o + 1] << 16 | d[o + 2] << 24) >> 8) / 8388608f;
                case 32: return BitConverter.ToInt32(d, o) / 2147483648f;
            }
            return 0;
        }

        /// <summary>WAV → 샘플 (채널이 번갈아). 못 읽으면 null.</summary>
        public static float[] Read(byte[] d, out int channels, out int rate)
        {
            int pos = 12, bits = 0, fmt = 0; channels = 0; rate = 0;
            try
            {
                while (pos + 8 <= d.Length)
                {
                    string id = Encoding.ASCII.GetString(d, pos, 4);
                    int size = BitConverter.ToInt32(d, pos + 4), body = pos + 8;
                    if (id == "fmt ")
                    {
                        fmt = BitConverter.ToUInt16(d, body);
                        channels = BitConverter.ToUInt16(d, body + 2);
                        rate = BitConverter.ToInt32(d, body + 4);
                        bits = BitConverter.ToUInt16(d, body + 14);
                        if (fmt == 0xFFFE && size >= 26) fmt = BitConverter.ToUInt16(d, body + 24);
                    }
                    else if (id == "data" && channels > 0)
                    {
                        if (size < 0 || size > d.Length - body) size = d.Length - body;
                        int bps = bits / 8, n = size / bps / channels * channels;
                        if (n == 0 || rate <= 0) return null;
                        var data = new float[n];
                        for (int i = 0; i < n; i++) data[i] = One(d, body + i * bps, bits, fmt == 3);
                        return data;
                    }
                    if (size < 0) return null;
                    pos = body + size + (size & 1);
                }
            }
            catch (Exception) { }
            return null;
        }

        /// <summary>16비트 WAV로. at과 count는 한 채널 기준.</summary>
        public static byte[] Write(short[] s, int channels, int rate, int at, int count)
        {
            int bytes = count * channels * 2; var d = new byte[44 + bytes];
            Encoding.ASCII.GetBytes("RIFF").CopyTo(d, 0); BitConverter.GetBytes(36 + bytes).CopyTo(d, 4); Encoding.ASCII.GetBytes("WAVEfmt ").CopyTo(d, 8);
            BitConverter.GetBytes(16).CopyTo(d, 16); BitConverter.GetBytes((short)1).CopyTo(d, 20); BitConverter.GetBytes((short)channels).CopyTo(d, 22);
            BitConverter.GetBytes(rate).CopyTo(d, 24); BitConverter.GetBytes(rate * channels * 2).CopyTo(d, 28); BitConverter.GetBytes((short)(channels * 2)).CopyTo(d, 32); BitConverter.GetBytes((short)16).CopyTo(d, 34);
            Encoding.ASCII.GetBytes("data").CopyTo(d, 36); BitConverter.GetBytes(bytes).CopyTo(d, 40);
            Buffer.BlockCopy(s, at * channels * 2, d, 44, bytes);
            return d;
        }
    }

    /// <summary>조각조각 들어오는 소리를 16비트 (모노나 스테레오)로 모아요. 5.1채널 등은 두 채널로 섞어요.</summary>
    public sealed class SoundGather
    {
        public short[] Data = new short[1 << 16];
        public int Channels, Rate, Frames;
        int inCh, bits; bool real;
        byte[] rest = new byte[0]; // 채널 묶음 중간에서 끊긴 조각

        /// <summary>형식이 정해졌을 때. 중간에 바뀌면 false (주파수·채널이 다른 소리는 이어 붙일 수 없어요).</summary>
        public bool Format(int channels, int rate, int bitsPer, bool isReal)
        {
            if (channels < 1 || channels > 64 || rate < 1000 || !(isReal ? bitsPer == 32 || bitsPer == 64 : bitsPer == 8 || bitsPer == 16 || bitsPer == 24 || bitsPer == 32)) return false;
            if (Rate != 0 && (Rate != rate || Channels != Math.Min(2, channels))) return false;
            if (Rate != 0 && inCh == channels && bits == bitsPer && real == isReal) return true; // 그대로면 이어서
            inCh = channels; Channels = Math.Min(2, channels); Rate = rate; bits = bitsPer; real = isReal; rest = new byte[0];
            return true;
        }

        public void Add(byte[] d, int length, int maxFrames)
        {
            int bps = bits / 8, step = bps * inCh;
            if (rest.Length > 0) { var j = new byte[rest.Length + length]; rest.CopyTo(j, 0); Buffer.BlockCopy(d, 0, j, rest.Length, length); d = j; length = j.Length; }
            int n = length / step, left = length - n * step;
            rest = new byte[left]; if (left > 0) Buffer.BlockCopy(d, n * step, rest, 0, left);
            n = Math.Min(n, maxFrames - Frames);
            int need = (Frames + n) * Channels;
            if (need > Data.Length) Array.Resize(ref Data, (int)Math.Min((long)maxFrames * Channels, Math.Max(need, Data.Length * 2L)));
            int o = Frames * Channels;
            if (inCh <= 2 && bits == 16 && !real) { Buffer.BlockCopy(d, 0, Data, o * 2, n * step); Frames += n; return; }
            for (int f = 0, p = 0; f < n; f++, p += step)
            {
                if (inCh <= 2) { for (int c = 0; c < inCh; c++) Data[o++] = To16(At(d, p + c * bps)); continue; }
                // 앞왼 앞오 가운데 (저음) 뒤왼 뒤오
                float l = At(d, p), r = At(d, p + bps), m = inCh == 4 ? 0 : At(d, p + 2 * bps) * 0.707f; int back = inCh >= 6 ? 4 : inCh == 3 ? -1 : inCh == 4 ? 2 : 3;
                if (back > 0) { l += At(d, p + back * bps) * 0.707f; r += At(d, p + (back + 1) * bps) * 0.707f; }
                Data[o++] = To16((l + m) * 0.6f); Data[o++] = To16((r + m) * 0.6f);
            }
            Frames += n;
        }

        /// <summary>늦게 시작하는 트랙 앞을 채워요 (다른 트랙과 시간이 맞게).</summary>
        public void Silence(int frames, int maxFrames)
        {
            frames = Math.Min(frames, maxFrames - Frames); if (frames <= 0) return;
            if ((Frames + frames) * Channels > Data.Length) Array.Resize(ref Data, (Frames + frames) * Channels + (1 << 16));
            Frames += frames; // 새 칸은 0
        }

        /// <summary>가장 큰 소리 (0~32768).</summary>
        public int Peak() { int m = 0; for (int i = 0, n = Frames * Channels; i < n; i++) { int v = Data[i]; if (v < 0) v = -v; if (v > m) m = v; } return m; }

        /// <summary>여러 트랙을 하나로 섞어요. 주파수나 채널이 달라도 돼요 (가장 높은 쪽에 맞춰요).</summary>
        public static SoundGather Mix(IList<SoundGather> all)
        {
            var o = new SoundGather();
            foreach (var g in all) { o.Rate = Math.Max(o.Rate, g.Rate); o.Channels = Math.Max(o.Channels, g.Channels); }
            foreach (var g in all) o.Frames = Math.Max(o.Frames, (int)Math.Min(int.MaxValue / 4, (long)g.Frames * o.Rate / g.Rate));
            o.Data = new short[o.Frames * o.Channels];
            const int Block = 4096; var sum = new float[Block * o.Channels];
            for (int at = 0; at < o.Frames; at += Block)
            {
                int n = Math.Min(Block, o.Frames - at); Array.Clear(sum, 0, sum.Length);
                foreach (var g in all)
                {
                    double step = g.Rate / (double)o.Rate;
                    for (int f = 0; f < n; f++)
                    {
                        double p = (at + f) * step; int i = (int)p; if (i >= g.Frames) break;
                        float t = (float)(p - i); int j = Math.Min(i + 1, g.Frames - 1);
                        for (int c = 0; c < o.Channels; c++) { int k = c < g.Channels ? c : 0; sum[f * o.Channels + c] += g.Data[i * g.Channels + k] * (1 - t) + g.Data[j * g.Channels + k] * t; }
                    }
                }
                for (int i = 0, k = at * o.Channels; i < n * o.Channels; i++, k++) o.Data[k] = To16(SoundCut.Limit(sum[i] / 32768f));
            }
            return o;
        }

        float At(byte[] d, int o) { return WavFile.One(d, o, bits, real); }

        static short To16(float v) { return (short)Math.Max(-32768, Math.Min(32767, Math.Round(v * 32768f))); }
    }
}
