// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;

namespace DMNoteKeyViewer.Core
{
    /// <summary>
    /// 짚톡 (이 모드 전용): 마이크에 목소리가 들어오면 다른 이미지로 바뀌는 이미지 요소.
    /// 포즈 하나의 트리거를 키 대신 "@voice"로 둬요. 그래서 포즈로 되는 건 (이미지·크기·회전·그리기) 다 돼요.
    /// </summary>
    public static class TalkImage
    {
        public const string Trigger = "@voice", Stash = "talkPose";
        public const float Hold = 200;

        public static Dictionary<string, object> Pose(object el)
        {
            var poses = J.Arr(el, "poses");
            if (poses != null)
                foreach (var p in poses)
                {
                    var t = J.Arr(p, "triggers");
                    if (t != null && t.Count == 1 && t[0] as string == Trigger) return p as Dictionary<string, object>;
                }
            return null;
        }

        public static bool On(object el) { return Pose(el) != null; }

        /// <summary>켜기·끄기. 꺼도 말할 때 이미지는 남겨 둬서, 다시 켜면 그대로 돌아와요.</summary>
        public static void Set(Dictionary<string, object> el, bool on)
        {
            var now = Pose(el);
            if (on == (now != null)) return;
            if (!on) { J.Arr(el, "poses").Remove(now); el[Stash] = now; return; }
            var list = J.Arr(el, "poses");
            if (list == null) { list = new List<object>(); el["poses"] = list; }
            var old = J.Obj(el, Stash) as Dictionary<string, object>;
            el.Remove(Stash);
            list.Add(old ?? new Dictionary<string, object>
            {
                { "poseId", Guid.NewGuid().ToString() }, { "triggers", new List<object> { Trigger } },
                { "transform", new Dictionary<string, object> { { "x", 0.0 }, { "y", 0.0 }, { "rotation", 0.0 }, { "scale", 1.0 } } },
            });
            Fit(el);
        }

        static Dictionary<string, object> Size(string source, double w, double h) { return new Dictionary<string, object> { { "source", source }, { "width", w }, { "height", h } }; }

        public static void SetTalk(Dictionary<string, object> el, string image, int w, int h)
        {
            Set(el, true);
            var p = Pose(el); p["imageOverride"] = image; p["imageOverrideMetrics"] = Size(image, w, h);
            Fit(el);
        }

        /// <summary>말 안 할 때 이미지. 상자는 너비를 지키고 높이만 그림 비율로.</summary>
        public static void SetIdle(Dictionary<string, object> el, string image, int w, int h)
        {
            el["baseImage"] = image; el["referenceNaturalSize"] = Size(image, w, h);
            float bw = J.Num(el, "width", 0);
            if (bw > 0 && w > 0) el["height"] = Math.Max(1, Math.Round(bw * h / (double)w));
            Fit(el);
        }

        /// <summary>두 이미지의 픽셀 수가 달라도 화면에서는 같은 너비로 (바뀔 때 갑자기 커지지 않게).</summary>
        static void Fit(Dictionary<string, object> el)
        {
            var p = Pose(el); var m = J.Obj(p, "imageOverrideMetrics"); var r = J.Obj(el, "referenceNaturalSize");
            float mw = J.Num(m, "width", 0), mh = J.Num(m, "height", 0), rw = J.Num(r, "width", 0);
            if (mw <= 0 || mh <= 0 || rw <= 0) return;
            p["imageOverrideMetrics"] = Size(J.Str(p, "imageOverride"), rw, rw * (double)mh / mw);
        }

        /// <summary>말할 때 위로 튀어 오르는 높이 (px).</summary>
        public static float Jump(object el) { return Math.Max(0, -J.Num(J.Obj(Pose(el), "transform"), "y", 0)); }

        public static void SetJump(Dictionary<string, object> el, float v)
        {
            var p = Pose(el); if (p == null) return;
            var t = J.Obj(p, "transform") as Dictionary<string, object>;
            if (t == null) { t = new Dictionary<string, object> { { "x", 0.0 }, { "rotation", 0.0 }, { "scale", 1.0 } }; p["transform"] = t; }
            t["y"] = -(double)Math.Max(0, v);
            if (v > 0 && J.Num(el, "transitionMs", 0) <= 0) el["transitionMs"] = 90.0; // 뚝 끊기지 않게
        }
    }

    /// <summary>마이크 소리 크기 → 말하는 중인지. 켜지는 크기보다 조금 작아져야 꺼져서 경계에서 깜빡이지 않아요.</summary>
    public struct TalkGate
    {
        public const float OnAt = 0.02f, OffAt = 0.012f;
        public bool Talking;
        public bool Feed(float loud) { Talking = loud >= (Talking ? OffAt : OnAt); return Talking; }

        /// <summary>눈금 자리 (0~1): 귀에 들리는 것처럼 로그로. -60dB~0dB.</summary>
        public static float Meter(float loud) { return loud <= 0.001f ? 0 : Math.Min(1, (float)(20 * Math.Log10(loud) + 60) / 60f); }
    }
}
