// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// 이 파일에는 DM Note (Copyright (C) 2024 DM NOTE, GPL-3.0-only,
// https://github.com/DmNote-App/DmNote, 커밋 d4c8a32 2026-12-17)의 코드·규칙을
// C#으로 옮기고 고친 부분이 있어요. 수정: 2026-12-19 ~ 2026-12-20, 라이즈 llized. 자세한 건 NOTICE.md
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using DMNoteKeyViewer.Core;
using UnityEngine;

namespace DMNoteKeyViewer
{
    /// <summary>
    /// 캠 영상 (WebCamTexture). 장치마다 하나만 켜고 계속 재생해요.
    /// 게임 화면도 편집 창도 같은 실시간 영상을 그대로 보여줘요.
    /// </summary>
    public static class CamManager
    {
        sealed class Cam
        {
            public WebCamTexture Tex;
            public RenderTexture Hold;     // 다시 켜는 동안 보여줄 마지막 장면
            public readonly CamWatch Watch = new CamWatch();
            public float StartedAt, FirstFrameAt = -1;
            public bool GotFrame, Warned, Verified, Gone; // Gone: 뽑혔어요
            public bool Flat; public float RecheckAt; public int Rounds; // Flat: 한 가지 색만 와요 (잠시 뒤 다시 봐요)
            public int Mode;               // 요청 방식 (검은 화면이면 다음 방식으로)
            public string Dev;
        }

        static readonly Dictionary<string, Cam> live = new Dictionary<string, Cam>();
        static readonly Dictionary<string, int> goodMode = new Dictionary<string, int>(); // 영상이 잘 나온 방식 (다시 켤 때 바로 써요)
        static string[] names;
        static float namesNext, namesAt;
        static string defaultDev; // '기본 캠'으로 고른 캠. 켜 둔 동안은 안 바뀌어요

        /// <summary>
        /// 연결된 캠 이름. 목록을 읽을 때마다 게임이 잠깐 멈칫할 수 있어서, 편집 창이 열려 있거나 캠이 하나도 없을 때만 가끔 새로 읽어요.
        /// </summary>
        public static string[] DeviceNames()
        {
            if (names == null || Time.unscaledTime >= namesNext && (names.Length == 0 || EditorWindow.IsOpen)) ReadNames();
            return names;
        }

        static void ReadNames()
        {
            float t0 = Time.realtimeSinceStartup;
            names = new string[0];
            if (Plat.CameraOk)
                try
                {
                    var d = WebCamTexture.devices;
                    var l = new string[d.Length];
                    for (int i = 0; i < d.Length; i++) l[i] = d[i].name;
                    names = l; CamWhite.Names = l;
                }
                catch (Exception) { }
            float cost = Time.realtimeSinceStartup - t0;
            namesAt = Time.unscaledTime + cost;
            namesNext = namesAt + Mathf.Clamp(cost * 200, 5, 60); // 오래 걸리는 컴퓨터일수록 드물게
        }

        static string Resolve(string device)
        {
            if (!string.IsNullOrEmpty(device)) return device;
            if (defaultDev != null && live.ContainsKey(defaultDev)) return defaultDev;
            if (names != null && names.Length > 0 && Time.unscaledTime - namesAt > 5) ReadNames(); // 캠을 새로 켤 때는 지금 꽂힌 걸로
            var n = DeviceNames();
            return defaultDev = n.Length > 0 ? n[0] : null;
        }

        static Cam Open(string dev)
        {
            Cam c;
            if (live.TryGetValue(dev, out c)) return c;
            c = new Cam { Dev = dev };
            Start(c, FirstMode(c));
            live[dev] = c;
            return c;
        }

        // 캠마다 되는 형식이 달라서, 빈 화면만 오면 다음 방식으로 다시 켜요
        static readonly int[][] Modes = { new[] { 1280, 720, 60 }, new[] { 1280, 720, 30 }, new[] { 640, 480, 30 }, new[] { 0, 0, 0 }, new[] { 1920, 1080, 30 } };

        static void Start(Cam c, int mode, bool hold = true)
        {
            if (hold) KeepLast(c); else DropLast(c);
            if (c.Tex != null) { try { c.Tex.Stop(); UnityEngine.Object.Destroy(c.Tex); } catch (Exception) { } }
            c.Watch.Started();
            c.Mode = mode; c.StartedAt = Time.unscaledTime; c.FirstFrameAt = -1; c.GotFrame = false; c.Warned = false; c.Verified = false;
            if (!Plat.CameraOk) { c.Tex = null; return; }
            try
            {
                var m = Modes[mode];
                c.Tex = m[0] > 0 ? new WebCamTexture(c.Dev, m[0], m[1], m[2]) : new WebCamTexture(c.Dev);
                c.Tex.hideFlags = HideFlags.DontUnloadUnusedAsset | HideFlags.DontSave; // 곡을 불러올 때 지워지지 않게
                float t0 = Time.realtimeSinceStartup;
                c.Tex.Play();
                Main.Log("캠 켬: " + c.Dev + " (방식 " + (mode + 1) + ", 재생 " + c.Tex.isPlaying + ", " + (Time.realtimeSinceStartup - t0).ToString("0.00") + "초)");
            }
            catch (Exception e) { Main.Log("캠을 켜지 못했어요: " + c.Dev + " " + e.Message); c.Tex = null; }
        }

        /// <summary>다시 켜기 전에 마지막 장면을 남겨 둬요 (켜지는 동안 화면이 비어서 깜빡이지 않게).</summary>
        static void KeepLast(Cam c)
        {
            var t = c.Tex;
            if (t == null || !c.Watch.Fed || t.width <= 16) return;
            try
            {
                if (c.Hold == null || c.Hold.width != t.width || c.Hold.height != t.height)
                {
                    DropLast(c);
                    c.Hold = new RenderTexture(t.width, t.height, 0, RenderTextureFormat.ARGB32) { hideFlags = HideFlags.DontUnloadUnusedAsset | HideFlags.DontSave };
                }
                var prev = RenderTexture.active;
                Graphics.Blit(t, c.Hold);
                RenderTexture.active = prev;
            }
            catch (Exception) { DropLast(c); }
        }

        static void DropLast(Cam c)
        {
            if (c.Hold == null) return;
            c.Hold.Release(); UnityEngine.Object.Destroy(c.Hold); c.Hold = null;
        }

        static Texture Last(Cam c) { return c.Hold != null && c.Hold.IsCreated() && !c.Gone ? c.Hold : null; }

        /// <summary>빈 화면만 오는지 (25군데만 읽어요). CamBlank의 값.</summary>
        static int LooksBlank(WebCamTexture t, out string sample)
        {
            sample = "";
            try
            {
                int w = t.width, h = t.height, n = 0; var rgb = new int[75];
                for (int yi = 1; yi <= 5; yi++)
                    for (int xi = 1; xi <= 5; xi++)
                    {
                        var p = t.GetPixel(w * xi / 6, h * yi / 6);
                        rgb[n++] = Mathf.RoundToInt(p.r * 255); rgb[n++] = Mathf.RoundToInt(p.g * 255); rgb[n++] = Mathf.RoundToInt(p.b * 255);
                    }
                foreach (int k in new[] { 0, 12, 24 }) sample += rgb[k * 3] + "," + rgb[k * 3 + 1] + "," + rgb[k * 3 + 2] + " ";
                return CamBlank.Of(rgb);
            }
            catch (Exception e) { sample = e.Message; return CamBlank.Real; }
        }

        // ── 캠 화질 ── 캠마다 이 컴퓨터에만 저장해요 (프리셋에는 안 들어가요). "" = 자동
        public static string Quality(string device)
        {
            string dev = Resolve(device); var l = Main.Settings.CamModes;
            if (dev != null && l != null) foreach (var s in l) if (s != null && s.Length > dev.Length + 1 && s.StartsWith(dev + "|", StringComparison.Ordinal)) return s.Substring(dev.Length + 1);
            return "";
        }

        public static void SetQuality(string device, string mode)
        {
            string dev = Resolve(device);
            if (dev == null) return;
            var l = Main.Settings.CamModes ?? (Main.Settings.CamModes = new List<string>());
            l.RemoveAll(s => s == null || s.StartsWith(dev + "|", StringComparison.Ordinal));
            if (mode.Length > 0) l.Add(dev + "|" + mode);
            goodMode.Remove(dev);
            Cam c;
            if (live.TryGetValue(dev, out c)) { DropLast(c); c.Rounds = 0; c.RecheckAt = 0; Start(c, FirstMode(c), false); }
        }

        // ── 캠 자체 화이트 밸런스 ── 캠마다 이 컴퓨터에만 저장해요
        /// <summary>이 캠의 화이트 밸런스 (아직 모르거나 캠이 없으면 null).</summary>
        public static CamWhite.Info White(string device)
        {
            string dev = Resolve(device); Cam c;
            return Plat.Mac || dev == null || !live.TryGetValue(dev, out c) || !c.GotFrame || c.Gone ? null : CamWhite.Get(dev);
        }

        public static void SetWhite(string device, bool auto, int value)
        {
            string dev = Resolve(device); if (dev == null) return;
            CamWhite.Set(dev, auto, value);
            var l = Main.Settings.CamWhites ?? (Main.Settings.CamWhites = new List<string>());
            l.RemoveAll(s => s == null || s.StartsWith(dev + "|", StringComparison.Ordinal)); l.Add(dev + "|" + CamWhite.Text(auto, value));
            whiteSave = Time.unscaledTime + 1; // 끄는 동안 계속 저장하지 않게
        }

        static float whiteSave;
        static void WhiteStarted(string dev)
        {
            if (Plat.Mac) return;
            string saved = ""; var l = Main.Settings.CamWhites;
            if (l != null) foreach (var s in l) if (s != null && s.StartsWith(dev + "|", StringComparison.Ordinal)) saved = s.Substring(dev.Length + 1);
            if (saved.Length > 0) DeviceNames(); // 똑같은 캠이 두 대면 몇 번째인지 알아야 해요
            if (!Main.Settings.CamWhiteV2) { Main.Settings.CamWhiteV2 = true; CamWhite.Repair = l != null && l.Count > 0; whiteSave = Time.unscaledTime + 1; }
            CamWhite.Log = Main.Log; CamWhite.Started(dev, saved);
        }

        static bool Fixed(Cam c, out int mode)
        {
            return int.TryParse(Quality(c.Dev), out mode) && mode >= 0 && mode < Modes.Length;
        }

        static int FirstMode(Cam c) { int m; return Fixed(c, out m) || goodMode.TryGetValue(c.Dev, out m) ? m : 0; }

        /// <summary>켜졌는데 한 가지 색으로만 오는 캠인지 (편집 창 안내).</summary>
        public static bool Broken(string device) { Cam c; string dev = Resolve(device); return dev != null && live.TryGetValue(dev, out c) && c.Flat; }

        /// <summary>그리는 쪽: CamRef → 텍스처 (없으면 null). 편집 창도 실시간.</summary>
        public static Texture Get(CamRef r, bool editor, float zoom = 1)
        {
            if (r == null) return null;
            if (r.Screen) return Monitor(r, zoom);
            if (r.Video) return Video(r);
            if (r.Puppet) return Puppet(r, zoom);
            string dev = Resolve(r.Device);
            if (dev == null) return null;
            var c = Open(dev);
            var shown = Shown(c);
            return r.Color == null || shown == null ? shown : CamFilter.Get(dev + "|" + r.Id, c, shown, r.Color);
        }

        /// <summary>색 필터가 다시 그려야 하는지 보게: 지금 보여줄 화면과, 이번 프레임에 새 장면이 왔는지.</summary>
        internal static Texture Source(object cam, out bool fresh)
        {
            var c = (Cam)cam; Cam now;
            if (!live.TryGetValue(c.Dev, out now) || now != c) { fresh = false; return null; }
            var t = Shown(c);
            fresh = ReferenceEquals(t, c.Tex) && c.Tex != null && c.Tex.didUpdateThisFrame;
            return t;
        }

        /// <summary>지금 장면의 평균 색으로 화이트 밸런스 값을 구해요 (-100~100). 영상이 아직 없으면 false.</summary>
        public static bool AutoWhite(string device, out float temp, out float tint)
        {
            temp = tint = 0; Cam c; string dev = Resolve(device);
            if (dev == null || !live.TryGetValue(dev, out c) || c.Tex == null || !c.Watch.Fed || c.Tex.width <= 16) return false;
            const int N = 16; var rgb = new float[N * N * 3]; int k = 0;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    var p = c.Tex.GetPixel((int)((x + 0.5f) * c.Tex.width / N), (int)((y + 0.5f) * c.Tex.height / N));
                    rgb[k++] = p.r; rgb[k++] = p.g; rgb[k++] = p.b;
                }
            return CamColor.Auto(rgb, out temp, out tint);
        }

        static Texture Shown(Cam c)
        {
            string dev = c.Dev;
            var t = c.Tex;
            if (c.Gone) return null;
            if (t == null) return Last(c);
            if (t.width <= 16)
            {
                if (!c.Warned && Time.unscaledTime - c.StartedAt > 5f)
                {
                    c.Warned = true;
                    Main.Log("캠 영상이 5초 동안 안 와요: " + dev + " (재생 " + t.isPlaying + ") - 다른 프로그램이 쓰고 있을 수 있어요");
                }
                return Last(c);
            }
            if (!c.GotFrame) { c.GotFrame = true; c.FirstFrameAt = Time.unscaledTime; WhiteStarted(dev); Main.Log("캠 영상 받음: " + dev + " " + t.width + "x" + t.height); }
            if (!c.Watch.Fed && Last(c) != null) return Last(c); // 새로 켠 캠의 첫 장면이 올 때까지
            return t; // 편집 창도 게임 화면과 똑같이 실시간 (프레임 그대로)
        }

        /// <summary>매 프레임 (Update): 영상 확인·멈춤 감시.</summary>
        public static void Tick(bool editorOpen)
        {
            CamFilter.Tick();
            if (whiteSave > 0 && Time.unscaledTime > whiteSave) { whiteSave = 0; Main.SaveSettings(); }
            if (live.Count == 0) return;
            float now = Time.unscaledTime;
            // 첫 장면 1.5초 뒤 한 번: 검은 화면이면 다른 방식으로 다시 켜기
            foreach (var c in live.Values)
            {
                if (c.Verified || c.Tex == null || !c.GotFrame || now - c.FirstFrameAt < 1.5f) continue;
                c.Verified = true;
                if (goodMode.ContainsKey(c.Dev)) continue; // 이 캠은 이미 확인했어요
                string sample; int only;
                int blank = LooksBlank(c.Tex, out sample); bool pinned = Fixed(c, out only);
                Main.Log("캠 영상 확인: " + c.Dev + " 방식 " + (c.Mode + 1) + " 색 [" + sample.Trim() + "]" + (blank == CamBlank.Black ? " → 검은 화면" : blank == CamBlank.Flat ? " → 한 가지 색" : ""));
                c.Flat = blank == CamBlank.Flat;
                if (blank != CamBlank.Real && !pinned && c.Mode + 1 < Modes.Length) { Start(c, c.Mode + 1, blank == CamBlank.Black); return; }
                goodMode[c.Dev] = blank == CamBlank.Real ? c.Mode : pinned ? only : 0; // 다 검으면 캠을 가려 둔 거라, 다음부터는 바로 처음 방식으로
                if (c.Flat && !pinned) { c.RecheckAt = now + 15; c.Rounds++; }
                if (blank != CamBlank.Real && !pinned) { Start(c, 0, blank == CamBlank.Black); c.Verified = true; return; }
            }
            // 휴대폰을 늦게 연결한 캠: 잠시 뒤 다시 보고, 아직도 한 가지 색이면 방식을 처음부터 다시 (플레이 중엔 안 해요, 세 번까지)
            foreach (var c in live.Values)
            {
                if (!c.Flat || c.RecheckAt <= 0 || now < c.RecheckAt || c.Tex == null || c.Tex.width <= 16 || GameState.IsPlaying()) continue;
                string sample;
                c.RecheckAt = 0;
                if (LooksBlank(c.Tex, out sample) != CamBlank.Flat) { c.Flat = false; continue; }
                if (c.Rounds < 3) { goodMode.Remove(c.Dev); Start(c, 0, false); return; }
                c.RecheckAt = now + 15; // 더는 다시 안 켜고, 나아졌는지만 봐요
            }
            // 영상이 멈췄으면 다시 켜요 (곡을 불러오며 게임이 몇 초 멈추면 캠이 끊길 때가 있어요)
            foreach (var c in live.Values)
            {
                bool fresh = c.Tex != null && c.Tex.didUpdateThisFrame; float gap = c.Watch.Stale; bool had = c.Watch.Fed;
                bool again = c.Watch.Step(Time.unscaledDeltaTime, fresh);
                if (fresh && had && gap > 0.7f) Main.Log("캠 영상이 " + gap.ToString("0.0") + "초 끊겼다가 이어졌어요 (" + SceneName() + ")");
                if (!again)
                {
                    if (c.Tex != null && c.Watch.Poke())
                    {
                        // 보정처럼 다른 화면으로 넘어갈 때 재생만 멈췄으면 바로 이어요
                        bool was = c.Tex.isPlaying; float t0 = Time.realtimeSinceStartup;
                        try { if (was) c.Tex.Pause(); c.Tex.Play(); } catch (Exception) { }
                        Main.Log("캠 영상이 끊겨서 재생을 이어요: " + c.Dev + " (" + SceneName() + ", 재생 " + was + ", " + (Time.realtimeSinceStartup - t0).ToString("0.00") + "초)");
                    }
                    continue;
                }
                ReadNames();
                if (Array.IndexOf(names, c.Dev) < 0)
                {
                    if (!c.Gone) Main.Log("캠이 빠졌어요: " + c.Dev);
                    c.Gone = true;
                    if (c.Dev != defaultDev || names.Length == 0) continue;
                    defaultDev = null; Keep(lastKeep); return; // 기본 캠이면 남은 캠으로
                }
                c.Gone = false;
                // 또 끊기면 더 가벼운 방식으로 (USB가 못 따라가서 끊기는 캠이 있어요)
                int only; int mode = c.Watch.Tries > 1 && c.Mode < 2 && !Fixed(c, out only) ? c.Mode + 1 : c.Mode;
                Main.Log("캠 영상이 멈췄어요, 다시 켜요: " + c.Dev + " (" + c.Watch.Tries + "번째, 방식 " + (mode + 1) + ")");
                if (goodMode.ContainsKey(c.Dev)) goodMode[c.Dev] = mode;
                Start(c, mode);
                return;
            }
        }

        static string SceneName() { try { return UnityEngine.SceneManagement.SceneManager.GetActiveScene().name; } catch (Exception) { return "?"; } }

        /// <summary>편집 창 자리 표시용: 이 캠의 상태 글.</summary>
        public static string Status(CamRef r)
        {
            if (r != null && r.Screen) return MonitorManager.Status(r);
            if (r != null && r.Video) return VideoManager.Status(r);
            if (r != null && r.Puppet) return Main.Settings.Experimental ? PuppetManager.Status(r) : "실험적 기능이 꺼져 있어요\nCtrl+F10 → [표시]에서 켜 주세요";
            if (!Plat.CameraOk) return "맥에서는 얼불춤이 캠을 쓸 수 없어요";
            if (DeviceNames().Length == 0) return "연결된 캠이 없어요";
            string dev = Resolve(r != null ? r.Device : null);
            if (dev == null) return "캠 없음";
            if (r != null && !string.IsNullOrEmpty(r.Device) && Array.IndexOf(DeviceNames(), r.Device) < 0) return "이 캠이 연결돼 있지 않아요";
            Cam c;
            if (live.TryGetValue(dev, out c) && c.Gone) return "이 캠이 연결돼 있지 않아요";
            if (c != null && c.Tex != null && c.Tex.width > 16) return "캠 준비 중…";
            if (c != null && Time.unscaledTime - c.StartedAt > 4f)
                return "영상이 안 와요\n다른 프로그램(OBS 등)이 이 캠을 쓰는 중이면\n그 프로그램을 끄거나 다른 캠을 골라 주세요";
            return "캠 켜는 중…";
        }

        /// <summary>장면이 바뀌면: 안 쓰는 캠은 꺼요.</summary>
        public static void Keep(IList<string> devices)
        {
            var want = new HashSet<string>();
            lastKeep = devices;
            if (devices != null) foreach (var d in devices) { var r = Resolve(d); if (r != null) want.Add(r); }
            if (extra != null) want.Add(extra);
            var drop = new List<string>();
            foreach (var kv in live) if (!want.Contains(kv.Key)) drop.Add(kv.Key);
            foreach (var k in drop)
            {
                var c = live[k];
                live.Remove(k);
                try
                {
                    if (c.Tex != null) { c.Tex.Stop(); UnityEngine.Object.Destroy(c.Tex); }
                    DropLast(c);
                }
                catch (Exception) { }
                Main.Log("캠 끔: " + k);
            }
        }

        public static void StopAll() { CamFilter.Clear(); StopPuppets(); Keep(null); KeepVideos(null); StopMonitors(); lastKeep = null; }

        // ── 버츄얼 (PuppetManager) ── 여기서 오류가 나도 키뷰어는 계속 그려지게 감싸요
        static bool pupUsed, pupErr;
        static string extra;            // 얼굴 추적이 쓰는 캠 (장면에 캠 요소가 없어도 켜 둬요)
        static IList<string> lastKeep;  // 장면이 쓰는 캠들

        static Texture Puppet(CamRef r, float zoom)
        {
            if (!Main.Settings.Experimental) return null; // 실험적 기능을 꺼 두면 안 불러와요
            pupUsed = true;
            try { return PuppetManager.Get(r, zoom); }
            catch (Exception e) { PupFail(e); return null; }
        }

        static void PupFail(Exception e) { if (!pupErr) { pupErr = true; Main.Log("버츄얼 오류: " + e); } }

        public static void TickPuppets()
        {
            if (!pupUsed) return;
            if (!Main.Settings.Experimental) { StopPuppets(); pupUsed = false; return; } // 웹캠·마이크도 같이 꺼요
            try { PuppetManager.Tick(); } catch (Exception e) { PupFail(e); }
        }

        public static void PuppetDo(string what) { if (pupUsed) PuppetManager.Do(what); }

        public static void KeepPuppets(IList<CamRef> refs)
        {
            if (!pupUsed) return;
            try { PuppetManager.Keep(refs); } catch (Exception e) { PupFail(e); }
        }

        static void StopPuppets()
        {
            if (!pupUsed) return;
            try { PuppetManager.StopAll(); } catch (Exception e) { PupFail(e); }
        }

        /// <summary>얼굴 추적용 캠 화면. 아직 안 켜졌으면 null.</summary>
        public static WebCamTexture TrackCam(string device)
        {
            string dev = Resolve(device);
            if (dev != extra) { extra = dev; Keep(lastKeep); }
            return dev == null ? null : Get(new CamRef { Device = dev }, false) as WebCamTexture;
        }

        /// <summary>얼굴 추적을 끄면: 캠 요소가 안 쓰는 캠이면 같이 꺼요.</summary>
        public static void ReleaseTrackCam() { if (extra == null) return; extra = null; Keep(lastKeep); }

        // ── 모니터 화면 (MonitorManager) ── 여기서 오류가 나도 키뷰어는 계속 그려지게 감싸요
        static bool monUsed, monErr;

        static Texture Monitor(CamRef r, float zoom)
        {
            monUsed = true;
            try { return MonitorManager.Get(r, zoom); }
            catch (Exception e) { MonFail(e); return null; }
        }

        static void MonFail(Exception e) { if (!monErr) { monErr = true; Main.Log("모니터 화면 오류: " + e); } }

        public static void TickMonitors()
        {
            if (!monUsed) return;
            try { MonitorManager.Tick(); } catch (Exception e) { MonFail(e); }
        }

        static void StopMonitors()
        {
            if (!monUsed) return;
            try { MonitorManager.StopAll(); } catch (Exception e) { MonFail(e); }
        }

        // ── 영상 파일 (VideoManager) ── 영상 쪽에서 오류가 나도 키뷰어는 계속 그려지게 감싸요
        static bool videoUsed, videoErr;

        static Texture Video(CamRef r)
        {
            videoUsed = true;
            try { return VideoManager.Get(r); }
            catch (Exception e) { VideoFail(e); return null; }
        }

        static void VideoFail(Exception e) { if (!videoErr) { videoErr = true; Main.Log("영상 처리 오류: " + e); } }

        public static void TickVideos()
        {
            if (!videoUsed) return;
            try { VideoManager.Tick(); } catch (Exception e) { VideoFail(e); }
        }

        public static void KeepVideos(IList<CamRef> refs)
        {
            if (!videoUsed) return;
            try { VideoManager.Keep(refs); } catch (Exception e) { VideoFail(e); }
        }
    }
}
