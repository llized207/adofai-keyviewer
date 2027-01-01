// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using DMNoteKeyViewer.Core;
using UnityEngine;

namespace DMNoteKeyViewer
{
    /// <summary>
    /// 캠 색 필터를 그래픽카드로 입혀요. 모드에서 셰이더를 새로 만들 수 없어서, 게임 안에 이미 있는 색 행렬 셰이더를 이름으로 찾아 써요.
    /// 캠이 새 장면을 보냈을 때만 다시 그려요 (게임이 300프레임이어도 캠이 30프레임이면 초당 30번).
    /// </summary>
    static class CamFilter
    {
        sealed class Tint { public object Cam; public Texture Src; public RenderTexture Rt; public CamColor Want, Done; public int Used; }

        static readonly Dictionary<string, Tint> all = new Dictionary<string, Tint>();
        static readonly List<string> old = new List<string>();
        const HideFlags Hide = HideFlags.DontUnloadUnusedAsset | HideFlags.DontSave;

        /// <summary>그릴 때: 색을 입힌 사본. 아직 없으면 (막 켠 첫 프레임) 원본 그대로.</summary>
        public static Texture Get(string key, object cam, Texture raw, CamColor color)
        {
            if (Failed) return raw;
            Tint t;
            if (!all.TryGetValue(key, out t)) all[key] = t = new Tint();
            t.Cam = cam; t.Want = color; t.Used = Time.frameCount;
            return t.Rt != null && t.Done != null && t.Rt.IsCreated() ? t.Rt : raw;
        }

        /// <summary>매 프레임 (Update): 새 장면이 왔거나 값이 바뀐 것만 다시.</summary>
        public static void Tick()
        {
            if (all.Count == 0) return;
            old.Clear();
            foreach (var kv in all)
            {
                var t = kv.Value;
                if (Time.frameCount - t.Used > 30) { old.Add(kv.Key); continue; } // 안 보이거나 필터를 끈 것
                bool fresh; var src = CamManager.Source(t.Cam, out fresh);
                if (src == null) continue;
                if (!fresh && ReferenceEquals(src, t.Src) && t.Want.Same(t.Done) && t.Rt != null && t.Rt.IsCreated()) continue;
                if (!Ready()) { old.Add(kv.Key); continue; }
                try { Paint(t, src); }
                catch (Exception e) { Fail(e.Message); old.Add(kv.Key); }
            }
            foreach (var k in old) { Free(all[k]); all.Remove(k); }
        }

        public static void Clear() { foreach (var t in all.Values) Free(t); all.Clear(); }

        static void Free(Tint t) { if (t.Rt != null) { t.Rt.Release(); UnityEngine.Object.Destroy(t.Rt); } t.Rt = null; t.Done = null; }

        static void Paint(Tint t, Texture src)
        {
            if (t.Rt != null && (t.Rt.width != src.width || t.Rt.height != src.height)) Free(t);
            if (t.Rt == null) t.Rt = new RenderTexture(src.width, src.height, 0, RenderTextureFormat.ARGB32) { hideFlags = Hide, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            Blit(src, t.Rt, t.Want.M);
            t.Src = src; t.Done = t.Want;
        }

        // ── 셰이더 ──
        static Material mat; static bool tried, flip;
        static readonly string[] Names = { "_Red_R", "_Red_G", "_Red_B", "_Red_C", "_Green_R", "_Green_G", "_Green_B", "_Green_C", "_Blue_R", "_Blue_G", "_Blue_B", "_Blue_C" };
        static int[] ids;

        /// <summary>셰이더가 없거나 생각과 다르게 움직여서 필터를 못 쓰는지.</summary>
        public static bool Failed { get; private set; }

        static void Fail(string why) { if (!Failed) Main.Log("캠 필터를 쓸 수 없어요: " + why); Failed = true; }

        static bool Ready()
        {
            if (tried) return !Failed;
            tried = true;
            try
            {
                var sh = Shader.Find("CameraFilterPack/Colors_Adjust_FullColors");
                if (sh == null || !sh.isSupported) { Fail("색 셰이더가 없어요"); return false; }
                mat = new Material(sh) { hideFlags = Hide };
                ids = Array.ConvertAll(Names, Shader.PropertyToID);
                string bad = Check();
                if (bad != null) { Fail(bad); return false; }
                Main.Log("캠 필터 준비됨" + (flip ? " (위아래 뒤집어서)" : ""));
            }
            catch (Exception e) { Fail(e.Message); }
            return !Failed;
        }

        static void Blit(Texture src, RenderTexture to, float[] m)
        {
            for (int i = 0; i < 12; i++) mat.SetFloat(ids[i], m[i]);
            var prev = RenderTexture.active;
            try
            {
                if (!flip) { Graphics.Blit(src, to, mat); return; }
                var tmp = RenderTexture.GetTemporary(to.width, to.height, 0, RenderTextureFormat.ARGB32);
                Graphics.Blit(src, tmp, mat);
                Graphics.Blit(tmp, to, new Vector2(1, -1), new Vector2(0, 1));
                RenderTexture.ReleaseTemporary(tmp);
            }
            finally { RenderTexture.active = prev; }
        }

        /// <summary>작은 그림으로 한 번 시험해 봐요: 색이 행렬대로 바뀌는지, 위아래가 뒤집히는지. 괜찮으면 null.</summary>
        static string Check()
        {
            var px = new Color32[16]; // 아래 두 줄: 빨강 초록 파랑 흰색, 위 두 줄: 검정
            for (int i = 0; i < 16; i++) { int x = i % 4; bool on = i < 8; px[i] = new Color32((byte)(on && (x == 0 || x == 3) ? 255 : 0), (byte)(on && (x == 1 || x == 3) ? 255 : 0), (byte)(on && x >= 2 ? 255 : 0), 255); }
            var src = new Texture2D(4, 4, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var read = new Texture2D(4, 4, TextureFormat.RGBA32, false); RenderTexture rt = null;
            try
            {
                src.SetPixels32(px); src.Apply(false);
                rt = new RenderTexture(4, 4, 0, RenderTextureFormat.ARGB32);
                // R ← G, G ← B, B ← R
                var o = Run(src, rt, read, new float[] { 0, 1, 0, 0, 0, 0, 1, 0, 1, 0, 0, 0 });
                flip = o[0].b < 128 && o[12].b >= 128;
                for (int y = 0; y < 4; y++)
                    for (int x = 0; x < 4; x++)
                    {
                        var a = px[y * 4 + x]; var b = o[(flip ? 3 - y : y) * 4 + x];
                        if (Far(b.r, a.g) || Far(b.g, a.b) || Far(b.b, a.r) || b.a < 250) return "색이 다르게 나와요 (" + x + "," + y + " " + b + ")";
                    }
                // 더하는 값: 검정 + 1 = 흰색
                o = Run(src, rt, read, new float[] { 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 1 });
                foreach (var b in o) if (Far(b.r, 255) || Far(b.g, 0) || Far(b.b, 255)) return "더하는 값이 안 먹어요 (" + b + ")";
                return null;
            }
            finally
            {
                UnityEngine.Object.Destroy(src); UnityEngine.Object.Destroy(read);
                if (rt != null) { rt.Release(); UnityEngine.Object.Destroy(rt); }
            }
        }

        static bool Far(byte a, byte b) { return Math.Abs(a - b) > 8; }

        static Color32[] Run(Texture src, RenderTexture rt, Texture2D read, float[] m)
        {
            bool f = flip; flip = false;
            try { Blit(src, rt, m); } finally { flip = f; }
            var prev = RenderTexture.active;
            try { RenderTexture.active = rt; read.ReadPixels(new Rect(0, 0, 4, 4), 0, 0, false); }
            finally { RenderTexture.active = prev; }
            return read.GetPixels32();
        }
    }
}
