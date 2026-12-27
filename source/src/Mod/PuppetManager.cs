// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using DMNoteKeyViewer.Core;
using UnityEngine;

namespace DMNoteKeyViewer
{
    /// <summary>버츄얼 요소: 프리셋 안의 html 모델을 움직여서 텍스처로 그려요 (계산은 Core/Puppet).</summary>
    public static class PuppetManager
    {
        sealed class Live
        {
            public string Path; public CamRef Ref;
            public volatile Puppet P; public volatile string Err; public volatile bool Ready; public bool Built;
            public Texture2D[] Tex; public byte[][][] Small;
            public RenderTexture Rt; public float NeedW, NeedH, LastUse, LastDraw = -1;
        }

        static readonly Dictionary<string, Live> live = new Dictionary<string, Live>();
        static Material mat; static bool matTried;
        const float Step = 1 / 62f; // 1초에 60번까지만 새로 그려요

        /// <summary>그리는 쪽: 지금 그림 (준비 중이면 null). 실제로 그리는 건 Tick에서.</summary>
        public static Texture Get(CamRef r, float zoom)
        {
            Live v;
            if (!live.TryGetValue(r.Key, out v)) { v = new Live { Path = r.Path }; live[r.Key] = v; Load(v); }
            if (r.BoxW <= 0 && v.Ref != null) return v.Rt; // 편집 창이 크기만 물어볼 때
            v.Ref = r; v.LastUse = Time.unscaledTime;
            float z = Mathf.Pow(2, Mathf.Ceil(Mathf.Log(Mathf.Max(0.25f, zoom), 2) * 2 - 0.01f) / 2); // 편집 창 확대는 1.4배 단위로 (볼 때마다 새로 만들지 않게)
            float w = (r.BoxW > 0 ? r.BoxW : 240) * z / Mathf.Max(0.05f, r.CropW), h = (r.BoxH > 0 ? r.BoxH : 434) * z / Mathf.Max(0.05f, r.CropH);
            if (w * h > v.NeedW * v.NeedH) { v.NeedW = w; v.NeedH = h; }
            return v.Rt;
        }

        public static string Status(CamRef r)
        {
            Live v;
            return live.TryGetValue(r.Key, out v) && v.Err != null ? v.Err : "버츄얼 불러오는 중…";
        }

        static void Load(Live v)
        {
            var ov = Overlay.Instance; var res = ov != null && ov.CurrentPreset != null ? ov.CurrentPreset.ResolveVideo(v.Path) : null;
            if (res == null || res.Data == null) { v.Err = "버츄얼 파일을 찾을 수 없어요"; return; }
            var data = res.Data;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var p = Puppet.Load(Encoding.UTF8.GetString(data), d => Png.Is(d) ? Png.Decode(d) : AnimCodec.Decode(d));
                    if (p == null) v.Err = "이 모드가 읽을 수 있는 버츄얼 파일이 아니에요"; else { Prepare(v, p); v.P = p; }
                }
                catch (Exception e) { v.Err = "버츄얼 파일을 읽지 못했어요"; Main.Log("버츄얼 읽기 오류: " + e); }
                v.Ready = true;
            });
        }

        const HideFlags Hide = HideFlags.HideAndDontSave;

        /// <summary>뒤쪽 스레드: 아래 줄부터로 뒤집고(유니티 순서), 줄여 그릴 때 쓸 작은 그림들을 만들어요.</summary>
        static void Prepare(Live v, Puppet p)
        {
            v.Small = new byte[Puppet.Textures][][];
            for (int i = 0; i < p.Tex.Length; i++)
            {
                var im = p.Tex[i]; if (im == null) continue;
                int w = im.W, h = im.H; var up = new byte[w * h * 4];
                for (int y = 0; y < h; y++) Buffer.BlockCopy(im.Rgba, y * w * 4, up, (h - 1 - y) * w * 4, w * 4);
                im.Rgba = up; v.Small[i] = w > 4 ? Img.Halves(up, w, h, 6) : new byte[0][];
            }
        }

        static void BuildGpu(Live v)
        {
            v.Built = true; var p = v.P;
            v.Tex = new Texture2D[Puppet.Textures];
            for (int i = 0; i < v.Tex.Length; i++)
            {
                var im = p.Tex[i]; if (im == null) continue;
                int w = im.W, h = im.H; var small = v.Small[i];
                var t = new Texture2D(w, h, TextureFormat.RGBA32, small.Length + 1, false) { hideFlags = Hide, wrapMode = TextureWrapMode.Clamp, filterMode = small.Length > 0 ? FilterMode.Trilinear : FilterMode.Bilinear };
                t.SetPixelData(im.Rgba, 0);
                for (int m = 0; m < small.Length; m++) t.SetPixelData(small[m], m + 1);
                t.Apply(false, true);
                v.Tex[i] = t; p.Tex[i] = null; v.Small[i] = null; // 픽셀은 그래픽 카드에 있으니 메모리는 비워요
            }
        }

        static Material Mat()
        {
            if (matTried && mat != null) return mat;
            if (matTried) return null;
            matTried = true;
            // 투명한 가장자리가 겹쳐도 어두워지지 않는 쪽(Sprites)을 먼저
            foreach (var n in new[] { "Sprites/Default", "UI/Default" }) { var sh = Shader.Find(n); if (sh == null) continue; mat = new Material(sh) { hideFlags = Hide }; break; }
            if (mat == null) Main.Log("버츄얼을 그릴 셰이더를 못 찾았어요");
            return mat;
        }

        /// <summary>매 프레임 (Update).</summary>
        public static void Tick()
        {
            Sweep(3);
            float now = Time.unscaledTime; bool seen = false;
            foreach (var v in live.Values) if (now - v.LastUse < 1f) seen = true;
            FaceCam.Tick(live.Count > 0, seen);
            Voice.Puppet = live.Count > 0;
            foreach (var v in live.Values)
            {
                if (now - v.LastUse > 0.5f || v.P == null || v.Ref == null) continue;
                float dt = now - v.LastDraw;
                if (v.LastDraw >= 0 && dt < Step) continue;
                v.LastDraw = now;
                if (!v.Built) BuildGpu(v);
                Animate(v, Mathf.Min(dt, 0.1f));
                Render(v);
            }
        }

        /// <summary>지금 보이는 버츄얼 모두에게 시켜요 (blink, nod, shake). 하나도 없으면 false.</summary>
        public static bool Do(string what)
        {
            bool any = false; float now = Time.unscaledTime;
            foreach (var v in live.Values) if (v.P != null && v.Built && now - v.LastUse < 0.5f) { v.P.Do(what); any = true; }
            return any;
        }

        static Vector2 lastMouse; static float mouseAt = -100;

        static void Animate(Live v, float dt)
        {
            var r = v.Ref; var inp = new Puppet.Input { Face = r.Face };
            FaceNet.Face f;
            if (FaceCam.Now(out f)) { inp.Track = true; inp.Yaw = f.Yaw; inp.Pitch = f.Pitch; inp.Roll = f.Roll; inp.Eye = f.Eye; inp.Mouth = f.Mouth; inp.Happy = f.Happy; }
            if (r.Follow)
            {
                var m = (Vector2)Input.mousePosition; float now = Time.unscaledTime;
                if ((m - lastMouse).sqrMagnitude > 1) { lastMouse = m; mouseAt = now; }
                if (now - mouseAt < 4f)
                {
                    // 얼굴이 있는 자리에서 마우스 쪽으로
                    var view = Puppet.ViewOf(r.Look); float hx = r.AtX + r.AtW / 2, hy = r.AtY + r.AtH * Mathf.Clamp01((480 - view.Y0) / view.H);
                    inp.Follow = true; inp.X = (m.x - hx) / (Screen.width * .42f); inp.Y = (Screen.height - m.y - hy) / (Screen.height * .42f);
                }
            }
            inp.Voice = Voice.Level;
            // 프레임이 뚝 끊겨도 스프링이 튀지 않게 잘게 나눠요
            for (float left = dt; left > 0.0005f; left -= 0.04f) v.P.Step(Mathf.Min(left, 0.04f), inp);
            v.P.Build();
        }

        static void Render(Live v)
        {
            var m = Mat(); if (m == null) return;
            var view = Puppet.ViewOf(v.Ref.Look);
            float nw = v.NeedW, nh = v.NeedH; v.NeedW = v.NeedH = 0;
            if (nw > 0 && nh > 0)
            {
                float k = Mathf.Min(1, 2048 / Mathf.Max(nw, nh));
                int w = Mathf.Max(16, Mathf.CeilToInt(nw * k)), h = Mathf.Max(16, Mathf.CeilToInt(nh * k));
                if (v.Rt == null || v.Rt.width != w || v.Rt.height != h)
                {
                    Free(v.Rt);
                    v.Rt = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32) { hideFlags = Hide, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, antiAliasing = 4 };
                }
            }
            if (v.Rt == null) return;
            var draw = v.P.Draw;
            var prev = RenderTexture.active;
            try
            {
                RenderTexture.active = v.Rt;
                GL.Clear(true, true, new Color(18 / 255f, 6 / 255f, 14 / 255f, 0)); // 외곽선 색으로 비워 둬야 가장자리가 깨끗해요
                GL.PushMatrix();
                try
                {
                    // 상자 안에 캐릭터가 다 들어오게 (남는 쪽은 빈 곳)
                    float W = v.Rt.width, H = v.Rt.height, z = Mathf.Min(W / view.W, H / view.H), cx = (view.X0 + view.X1) / 2, cy = (view.Y0 + view.Y1) / 2;
                    GL.LoadPixelMatrix(cx - W / 2 / z, cx + W / 2 / z, cy + H / 2 / z, cy - H / 2 / z);
                    for (int i = 0; i < draw.Count; i++)
                    {
                        if (draw[i].NT == 0) continue;
                        m.mainTexture = v.Tex[draw[i].Tex];
                        if (m.SetPass(0)) Emit(draw[i]);
                    }
                }
                finally { GL.PopMatrix(); }
            }
            finally { RenderTexture.active = prev; }
        }

        /// <summary>
        /// 삼각형을 바로 그려요. Graphics.DrawMeshNow는 게임 카메라의 위치가 섞여 들어가서,
        /// 게임 화면(카메라)이 움직이면 버츄얼도 같이 밀렸어요 (유니티 UUM-87456). GL로 그리면 위에서 정한 좌표만 써요.
        /// </summary>
        static void Emit(Puppet.Mesh s)
        {
            var t = s.T; uint last = 0; bool has = false;
            GL.Begin(GL.QUADS);
            for (int k = 0; k < s.NT; k += 3)
            {
                // 붙은 두 삼각형(a b c, a c d)은 네모 하나로
                bool quad = k + 5 < s.NT && t[k] == t[k + 3] && t[k + 2] == t[k + 4];
                Vert(s, t[k], ref last, ref has); Vert(s, t[k + 1], ref last, ref has); Vert(s, t[k + 2], ref last, ref has); Vert(s, quad ? t[k + 5] : t[k + 2], ref last, ref has);
                if (quad) k += 3;
            }
            GL.End();
        }

        static void Vert(Puppet.Mesh s, int i, ref uint last, ref bool has)
        {
            uint q = s.C[i];
            if (!has || q != last) { has = true; last = q; GL.Color(new Color32((byte)q, (byte)(q >> 8), (byte)(q >> 16), (byte)(q >> 24))); }
            GL.TexCoord2(s.Uv[i * 2], 1 - s.Uv[i * 2 + 1]); GL.Vertex3(s.P[i * 2], s.P[i * 2 + 1], 0);
        }

        static void Free(RenderTexture rt) { if (rt == null) return; rt.Release(); UnityEngine.Object.Destroy(rt); }

        static void Drop(Live v)
        {
            Free(v.Rt); v.Rt = null;
            if (v.Tex != null) foreach (var t in v.Tex) if (t != null) UnityEngine.Object.Destroy(t);
            v.Tex = null; v.P = null;
        }

        /// <summary>장면이 바뀌면: 안 쓰게 된 건 조금 뒤에 지워요.</summary>
        public static void Keep(IList<CamRef> refs)
        {
            wanted.Clear(); if (refs != null) foreach (var r in refs) wanted.Add(r.Key);
            Sweep(3);
        }

        static readonly HashSet<string> wanted = new HashSet<string>(); static readonly List<string> drop = new List<string>();

        /// <summary>장면에 없고 idle초 동안 안 그려진 것 지우기 (같이 보여주는 두 번째 탭 것은 계속 그려지니 남아요).</summary>
        static void Sweep(float idle)
        {
            float now = Time.unscaledTime;
            foreach (var kv in live) if (!wanted.Contains(kv.Key) && now - kv.Value.LastUse >= idle) drop.Add(kv.Key);
            if (drop.Count == 0) return;
            foreach (var k in drop) { Drop(live[k]); live.Remove(k); }
            drop.Clear();
        }

        public static void StopAll() { wanted.Clear(); Sweep(-1); FaceCam.Close(); Voice.Puppet = false; }
    }

    /// <summary>웹캠 얼굴 추적. 켠 사람의 컴퓨터 안에서만 계산하고, 영상은 저장하거나 보내지 않아요.</summary>
    public static class FaceCam
    {
        const float Every = 1 / 15f; // 1초에 15번

        sealed class Worker
        {
            public readonly AutoResetEvent Go = new AutoResetEvent(false);
            public volatile bool Busy, Stop, Seen; public volatile string Err;
            public byte[] Px = new byte[0]; public int W, H; public double Cost; // 한 장 계산에 걸린 시간 (초)
            public FaceNet.Face Raw; public int Serial;
        }

        static Worker w; static bool grabbing; static float next, seenAt = -100, lastNew = -100; static int serial;
        static readonly FaceNet.Tracker track = new FaceNet.Tracker();
        static Color32[] slow;

        static string Dev { get { return Main.Settings.PuppetCamDev ?? ""; } }

        /// <summary>지금 얼굴 (정면 기준). 1.5초 넘게 안 보이면 false.</summary>
        public static bool Now(out FaceNet.Face f) { f = track.Now; return track.Ready && Time.unscaledTime - seenAt < 1.5f; }

        /// <summary>정면을 다시 맞춰요 (이제부터 잠깐 동안의 얼굴이 정면). 꺼져 있으면 false.</summary>
        public static bool Center() { if (w == null || w.Err != null) return false; track.Restart(); return true; }

        /// <summary>설정 창에 보여줄 상태.</summary>
        public static string Status()
        {
            if (!Main.Settings.PuppetCam) return "꺼짐";
            if (!Plat.CameraOk) return "맥에서는 얼불춤이 캠을 쓸 수 없어요";
            if (w != null && w.Err != null) return w.Err;
            if (CamManager.DeviceNames().Length == 0) return "연결된 캠이 없어요";
            if (lastNew < 0) return "웹캠 켜는 중…";
            return Time.unscaledTime - seenAt >= 1.5f ? "얼굴이 안 보여요" : track.Ready ? "얼굴 찾음" : "정면 맞추는 중…";
        }

        public static void Tick(bool any, bool seen)
        {
            if (!any || !Main.Settings.PuppetCam || !Plat.CameraOk) { if (w != null) Close(); return; }
            if (w == null)
            {
                w = new Worker(); track.Restart(); serial = 0; seenAt = lastNew = -100; grabbing = false;
                var me = w; string file = Path.Combine(Main.Mod.Path, "facenet.bin");
                new Thread(() => Work(me, file)) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal, Name = "KeyViewer face" }.Start();
            }
            float now = Time.unscaledTime;
            if (serial != w.Serial && !w.Busy)
            {
                serial = w.Serial; lastNew = now;
                if (w.Seen) { track.Add(w.Raw); seenAt = now; }
            }
            var tex = CamManager.TrackCam(Dev); // 켜 두기
            if (tex == null || !seen || w.Err != null || w.Busy || grabbing || now < next) return;
            next = now + Mathf.Max(Every, (float)w.Cost * 2); // 느린 컴퓨터에서는 덜 자주 (코어 하나의 절반까지만)
            Grab(tex);
        }

        static void Grab(WebCamTexture tex)
        {
            // 세로 360으로 줄여서 가져와요
            int h = Mathf.Min(360, tex.height), wd = Mathf.Max(16, Mathf.RoundToInt((float)tex.width * h / tex.height)); var me = w;
            if (!SystemInfo.supportsAsyncGPUReadback)
            {
                slow = tex.GetPixels32(slow); Fit(me, tex.width, tex.height);
                for (int i = 0, o = 0; i < slow.Length; i++, o += 4) { me.Px[o] = slow[i].r; me.Px[o + 1] = slow[i].g; me.Px[o + 2] = slow[i].b; }
                me.Busy = true; me.Go.Set(); return;
            }
            var rt = RenderTexture.GetTemporary(wd, h, 0, RenderTextureFormat.ARGB32);
            var prev = RenderTexture.active; Graphics.Blit(tex, rt); RenderTexture.active = prev;
            grabbing = true;
            UnityEngine.Rendering.AsyncGPUReadback.Request(rt, 0, TextureFormat.RGBA32, q =>
            {
                RenderTexture.ReleaseTemporary(rt);
                if (me != w) return;
                grabbing = false;
                if (q.hasError || me.Busy) return;
                var d = q.GetData<byte>(); Fit(me, wd, h);
                if (d.Length != me.Px.Length) return;
                d.CopyTo(me.Px); me.Busy = true; me.Go.Set();
            });
        }

        static void Fit(Worker me, int wd, int h) { me.W = wd; me.H = h; if (me.Px.Length != wd * h * 4) me.Px = new byte[wd * h * 4]; }

        static void Work(Worker me, string file)
        {
            FaceNet net;
            try { if (!File.Exists(file)) { me.Err = "얼굴 추적 파일(facenet.bin)이 없어요. 모드를 다시 설치해 주세요"; return; } net = new FaceNet(File.ReadAllBytes(file)); }
            catch (Exception e) { me.Err = "얼굴 추적을 켜지 못했어요"; Main.Log("얼굴 추적 오류: " + e); return; }
            // 그래픽 카드마다 가져온 그림의 위아래가 달라서, 얼굴이 보이는 쪽을 스스로 찾아요
            bool up = false, had = false; int miss = 0; var sw = new System.Diagnostics.Stopwatch();
            while (true)
            {
                me.Go.WaitOne();
                if (me.Stop) return;
                try
                {
                    sw.Restart();
                    bool side = had || (miss & 1) == 0 ? up : !up, ok = net.Track(me.Px, me.W, me.H, side);
                    if (ok) { up = side; me.Raw = net.Measure(); miss = 0; } else { miss++; net.Reset(); }
                    had = ok; me.Seen = ok; me.Cost = me.Cost * .8 + sw.Elapsed.TotalSeconds * .2; me.Serial++;
                }
                catch (Exception e) { me.Err = "얼굴 추적이 멈췄어요. 다시 켜 주세요"; Main.Log("얼굴 추적 오류: " + e); }
                me.Busy = false;
                if (me.Err != null) return;
            }
        }

        public static void Close()
        {
            if (w != null) { w.Stop = true; w.Go.Set(); w = null; }
            track.Restart(); grabbing = false; seenAt = lastNew = -100;
            CamManager.ReleaseTrackCam();
        }
    }

    /// <summary>마이크 소리 크기 (입 움직이기). 소리는 저장하지 않고 크기만 재요.</summary>
    public static class Voice
    {
        public static float Level;      // 버츄얼 입 (0~1)
        public static float Loud;       // 감도까지 곱한 소리 크기 (짚톡)
        public static bool Puppet, Talk; // 누가 마이크를 쓰는지
        static TalkGate gate;
        public static bool Talking { get { return gate.Talking; } }
        public static bool On { get { return !ReferenceEquals(clip, null); } }
        static AudioClip clip; static string dev; static float retry; static readonly float[] buf = new float[1024];
        static MicClean clean; static float[] chunk; static int heard; // 잡음 제거에 넘긴 데까지
        static string[] names; static float namesAt = -100;

        /// <summary>맥은 앱에 마이크 설명이 없으면 켜는 순간 게임이 꺼져서 안 써요.</summary>
        public static bool Ok { get { return !Plat.Mac; } }

        public static string[] Names()
        {
            if (names != null && Time.unscaledTime - namesAt < 5f) return names;
            namesAt = Time.unscaledTime;
            try { names = Ok ? Microphone.devices ?? new string[0] : new string[0]; } catch (Exception) { names = new string[0]; }
            return names;
        }

        /// <summary>매 프레임. 마이크는 쓰는 요소가 있고, 이 컴퓨터에서 켜 뒀을 때만 열어요.</summary>
        public static void Tick()
        {
            try { Read(); }
            catch (Exception e) { if (!failed) { failed = true; Main.Log("마이크 오류: " + e); } Stop(); }
        }
        static bool failed; static float lastRms;

        static void Read()
        {
            var s = Main.Settings; bool mouth = Puppet && s.PuppetMic, talk = Talk && s.TalkMic; string want = string.IsNullOrEmpty(s.PuppetMicDev) ? null : s.PuppetMicDev;
            if (!mouth && !talk || !Ok) { Stop(); return; }
            if (clip != null && dev != want) Stop();
            float now = Time.unscaledTime;
            if (clip == null || !Microphone.IsRecording(dev))
            {
                Level = Loud = 0; gate.Feed(0);
                if (now < retry) return;
                retry = now + 3; Stop();
                if (Names().Length == 0 || want != null && Array.IndexOf(names, want) < 0) return;
                int lo, hi; Microphone.GetDeviceCaps(want, out lo, out hi);
                dev = want; clip = Microphone.Start(want, true, 1, hi == 0 ? VoiceClean.Rate : Mathf.Clamp(VoiceClean.Rate, lo, hi));
                if (clip != null) clip.hideFlags = HideFlags.HideAndDontSave;
                Main.Log(clip != null ? "마이크 켬" : "마이크를 켜지 못했어요");
                return;
            }
            float gain = s.PuppetMicGain / 100f, rms;
            if (s.PuppetMicClean && MicClean.Ok)
            {
                // 새로 들어온 소리만 넘기고, 뒤에서 계산해 둔 "사람 목소리의 크기"를 받아요
                if (clean == null) { clean = new MicClean(); heard = Microphone.GetPosition(dev); }
                int ch = Mathf.Max(1, clip.channels), size = 480, total = clip.samples, pos = Microphone.GetPosition(dev), more = (pos - heard + total) % total;
                if (chunk == null || chunk.Length != size * ch) chunk = new float[size * ch];
                for (; more >= size; more -= size, heard = (heard + size) % total)
                    if (clip.GetData(chunk, heard)) clean.Push(chunk, ch, clip.frequency);
                rms = Mathf.Max(clean.Take(), lastRms * Mathf.Exp(-30 * Time.unscaledDeltaTime)); lastRms = rms;
                Level = mouth ? Mathf.Clamp01((rms - .006f) * 9 * gain) : 0;
                Loud = rms * gain; gate.Feed(Loud);
                return;
            }
            if (clean != null) { clean.Stop(); clean = null; }
            int n = clip.samples, at = Microphone.GetPosition(dev) - buf.Length / Mathf.Max(1, clip.channels);
            if (at < 0) at += n;
            if (at < 0 || !clip.GetData(buf, at)) return;
            float sum = 0; for (int i = 0; i < buf.Length; i++) sum += buf[i] * buf[i];
            rms = Mathf.Sqrt(sum / buf.Length);
            Level = mouth ? Mathf.Clamp01((rms - .012f) * 9 * gain) : 0;
            Loud = rms * gain; gate.Feed(Loud);
        }

        public static void Stop()
        {
            Level = Loud = lastRms = 0; gate.Feed(0);
            if (clean != null) { clean.Stop(); clean = null; }
            if (clip == null) return;
            try { Microphone.End(dev); UnityEngine.Object.Destroy(clip); } catch (Exception) { }
            clip = null;
        }
    }
}
