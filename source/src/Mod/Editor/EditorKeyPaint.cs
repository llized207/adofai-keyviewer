// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using UnityEngine;
using DMNoteKeyViewer.Core;

namespace DMNoteKeyViewer
{
    /// <summary>
    /// 그린 그림을 키로. 기본 모습은 inactiveImage, 눌린 모습은 activeImage에 들어가고 (DM Note 키 이미지와 같은 자리),
    /// 그림판 레이어는 idle/activePaintLayers에 남겨서 나중에 이어서 고칠 수 있어요.
    /// </summary>
    public sealed partial class EditorWindow
    {
        int paintKey = -1; // 그림판이 고치는 키 이미지: 0 기본, 1 눌림 (-1 = 스프라이트·새 그림)

        static string KeyLayers(bool act) { return act ? "activePaintLayers" : "idlePaintLayers"; }

        /// <summary>그림으로 새 키를 만들고 바로 매핑할 키를 받아요. (cx, cy) = 가운데.</summary>
        void MakeKey(string idle, string active, float cx, float cy, float w, float h, float rotation, Dictionary<string, object> layers, object z)
        {
            var keys = EnsureArr("keys");
            var pos = EnsureArr("keyPositions");
            while (keys.Count < pos.Count) keys.Add("");
            while (pos.Count < keys.Count) pos.Add(NewKeyPos(0, 0));
            float maxZ = 0;
            foreach (var L in Layers()) maxZ = Mathf.Max(maxZ, L.Z);
            var k = NewKeyPos((float)Round(cx - w / 2), (float)Round(cy - h / 2));
            k["width"] = Round(w); k["height"] = Round(h);
            if (rotation != 0) k["rotation"] = (double)rotation;
            k["zIndex"] = z ?? (double)(maxZ + 1);
            k["inactiveImage"] = idle; k["imageFit"] = "fill"; k["imageMode"] = "replace";
            k["borderRadius"] = 0.0; // 그림 모서리가 안 깎이게
            if (!string.IsNullOrEmpty(active)) k["activeImage"] = active;
            if (layers != null) k[KeyLayers(false)] = layers;
            keys.Add(""); pos.Add(k);
            selKind = -1;
            SelectSingle(0, pos.Count - 1);
            propTab = 0; panelOpen = true; panelScroll = 0; layerPage = false; activeState = false;
            Changed(false);
            StartCapture();
            Toast("그림으로 키를 만들었어요. 매핑할 키를 누르세요 (Esc로 건너뛰기)");
        }

        /// <summary>캔버스의 그림·이미지·텍스트를 키로 바꿔요 (자리·크기·회전 그대로).</summary>
        void SpriteToKey(Dictionary<string, object> el)
        {
            var list = ElemList(2);
            if (el == null || list == null || !list.Contains(el)) return;
            if (textDirty.Remove(el)) Rebake(el);
            string idle = J.Str(el, "baseImage"), active = null;
            if (string.IsNullOrEmpty(idle)) { Toast("넣은 이미지가 없어요"); return; }
            // 포즈에 다른 이미지가 있으면 그걸 눌린 모습으로
            var poses = Poses(el, false);
            if (poses != null) foreach (var p in poses) if (active == null && !string.IsNullOrEmpty(J.Str(p, "imageOverride"))) active = J.Str(p, "imageOverride");
            var pl = J.Obj(el, "paintLayers");
            if (pl != null && J.Str(pl, "source") != idle) pl = null;

            float w = J.Num(el, "width", 100), h = J.Num(el, "height", 100);
            float cx = J.Num(el, "dx", 0) + w / 2, cy = J.Num(el, "dy", 0) + h / 2;
            // 라운딩·색 보정·반전·외곽선·그림자는 키에 없는 설정이라 그림에 구워 넣어요
            var adj = ImageAdjust.Parse(el);
            if (adj.Bakes || adj.Around || adj.Alpha < 1)
            {
                float[] pad, pad2;
                string a = BakeAdjusted(idle, adj, w, h, out pad), b = active != null ? BakeAdjusted(active, adj, w, h, out pad2) : null;
                if (a != null)
                {
                    idle = a; pl = null; if (b != null) active = b;
                    // 그림자 쪽으로 더 커진 만큼 가운데를 옮겨서 그림은 제자리에
                    var mv = Rot(new Vector2((pad[2] - pad[0]) / 2, (pad[3] - pad[1]) / 2), J.Num(el, "rotation", 0));
                    cx += mv.x; cy += mv.y; w += pad[0] + pad[2]; h += pad[1] + pad[3];
                }
                else Toast("움직이는 이미지는 색 보정·외곽선·그림자 없이 옮겨져요");
            }
            list.Remove(el);
            MakeKey(idle, active, cx, cy, w, h, J.Num(el, "rotation", 0), pl, J.Raw(el, "zIndex"));
        }

        string BakeAdjusted(string rf, ImageAdjust adj, float w, float h, out float[] pad)
        {
            pad = new float[4];
            try
            {
                var res = ov.CurrentPreset.ResolveImage(rf);
                var im = res != null ? ReadImage(res.Data) : null;
                if (im == null || im.Animated) return null;
                float k = Mathf.Min(Mathf.Max(2f, Mathf.Max(im.W / w, im.H / h)), 2000f / (Mathf.Max(w, h) + (adj.Around ? Mathf.Max(adj.Pads(1, 1)) * 2 : 0)));
                var c = im.Resample(Mathf.Max(1, Mathf.RoundToInt(w * k)), Mathf.Max(1, Mathf.RoundToInt(h * k)));
                float kx = c.W / w, ky = c.H / h;
                if (adj.Bakes) adj.Apply(c, adj.Radius * kx);
                if (adj.Around) { var pd = adj.Pads(kx, ky); pad = new[] { pd[0] / kx, pd[1] / ky, pd[2] / kx, pd[3] / ky }; c = adj.Surround(c, kx, ky); }
                var px = c.ToRgba32(false);
                if (adj.Alpha < 1) for (int i = 3; i < px.Length; i += 4) px[i] = (byte)(px[i] * adj.Alpha + 0.5f);
                return ov.AddImage(new PaintDoc(c.W, c.H, px).Encode(0, 0, c.W, c.H), "png", true);
            }
            catch (Exception e) { Main.Log("이미지를 굽지 못했어요: " + e.Message); return null; }
        }

        /// <summary>키의 기본/눌린 모습 그리기. 눌린 모습이 없으면 기본 모습에서 시작해요.</summary>
        void OpenKeyPaint(Dictionary<string, object> el, bool act)
        {
            if (el == null) return;
            CloseSub();
            string rf = J.Str(el, ImgRefKey(act)); bool from = act;
            if (string.IsNullOrEmpty(rf) && act) { rf = J.Str(el, ImgRefKey(false)); from = false; }
            if (string.IsNullOrEmpty(rf) && OpenKeyLook(el, act)) return;
            if (string.IsNullOrEmpty(rf))
            {
                float bw = Mathf.Clamp(J.Num(el, "width", 60), 8, 1000), bh = Mathf.Clamp(J.Num(el, "height", 60), 8, 1000), k = Mathf.Clamp(400 / Mathf.Max(bw, bh), 1, 4); // 작은 키도 또렷하게
                StartPaint(OneLayer(Mathf.RoundToInt(bw * k), Mathf.RoundToInt(bh * k), null), el, -1, 1);
                ptool = PT.Pen;
            }
            else if (OpenLayers(J.Obj(el, KeyLayers(from)), rf, el, -1))
            {
                // 키 상자 = 캔버스가 되게, 키에 안 보이는 바깥은 잘라요
                var g = paintRegion;
                if (g[0] != 0 || g[1] != 0 || g[2] != paint.W || g[3] != paint.H) { int at = paint.Active; float nat = paintNat; StartPaint(CropStack(paint, g), el, -1, nat); paint.Active = at; }
            }
            else if (!OpenImage(rf, el, -1)) return;
            paintKey = act ? 1 : 0;
            if (act && !from) Toast("기본 모습에서 시작해요. 눌렸을 때 모습으로 고쳐 주세요");
        }

        // ── 이미지가 없는 키 ── 지금 모습(바탕·글자)을 레이어로 열어요
        PaintStack lookFor;                 // 키 면에서 시작한 그림판 (다른 걸 열면 저절로 무효)
        PaintLayer lookBase; byte[] lookPx; float lookK;
        readonly List<KeyValuePair<PaintLayer, PaintShape>> lookText = new List<KeyValuePair<PaintLayer, PaintShape>>();

        /// <summary>키의 지금 모습: 바탕 레이어 + 글자 레이어 (줄마다 하나).</summary>
        PaintStack LookStack(Dictionary<string, object> el, bool act, float k)
        {
            var sc = ov.CurrentScene; var label = new List<DrawCmd>(); var f = sc != null ? sc.LookOf(el, act, label) : null; if (f == null) return null;
            float w = Mathf.Max(1, J.Num(el, "width", 60)), h = Mathf.Max(1, J.Num(el, "height", 60)); int pw = Mathf.Max(1, Mathf.RoundToInt(w * k)), ph = Mathf.Max(1, Mathf.RoundToInt(h * k));
            FontLib.SetupText(); var st = new PaintStack(pw, ph); var px = KeyPaint.Face(f, w, h, pw, ph);
            st.Load(new PaintLayer { Doc = new PaintDoc(pw, ph, px, (byte[])px.Clone()), Name = Loc.T("키 바탕") });
            foreach (var c in label) { var s = KeyPaint.Text(c, k); var d = new PaintDoc(pw, ph, null); d.Render(null, s); st.Load(new PaintLayer { Doc = d, Name = Loc.T("텍스트") + " " + st.Layers.Count, Shape = s }); }
            return st;
        }

        bool OpenKeyLook(Dictionary<string, object> el, bool act)
        {
            float big = Mathf.Max(J.Num(el, "width", 60), J.Num(el, "height", 60)); if (big > 2000) return false;
            float k = Mathf.Clamp(Mathf.Floor(400 / big), 1, 4); // 작은 키도 또렷하게 (정수배라 픽셀이 딱 맞아요)
            PaintStack st; try { st = LookStack(el, act, k); } catch (Exception e) { Main.Log("키 모습을 그림으로 못 만들었어요: " + e); return false; }
            if (st == null) return false;
            StartPaint(st, el, -1, 1); st.Active = 0; paintKey = act ? 1 : 0; ptool = PT.Pen;
            lookFor = st; lookBase = st.Layers[0]; lookPx = (byte[])lookBase.Doc.Px.Clone(); lookK = k; lookText.Clear();
            for (int i = 1; i < st.Layers.Count; i++) lookText.Add(new KeyValuePair<PaintLayer, PaintShape>(st.Layers[i], st.Layers[i].Shape));
            if (IsStatEl(el) && J.Bool(J.Obj(el, "counter") ?? el, "enabled", true)) Toast("숫자는 계속 바뀌어서 여기엔 안 보여요. 저장하면 원래 자리에 그대로 나와요");
            return true;
        }

        /// <summary>KPS·Total 같은 통계 칸인지 (눌린 모습이 없어요).</summary>
        bool IsStatEl(Dictionary<string, object> el) { var l = ElemList(1); return l != null && l.Contains(el); }

        void SaveKeyLook(Dictionary<string, object> el, bool act)
        {
            bool stat = IsStatEl(el), both = !act && !stat && string.IsNullOrEmpty(J.Str(el, "activeImage")); PaintStack press = null;
            if (both) try { press = PressedLook(el); } catch (Exception e) { Main.Log("눌린 모습을 못 만들었어요: " + e); }
            if (WaitFont(paint) || press != null && WaitFont(press)) { Toast("글꼴을 준비하는 중이에요. 잠깐 뒤에 다시 눌러 주세요"); return; } // 지금 저장하면 글자가 빠진 그림이 돼요
            var raw = Json.Parse(Json.Write(el)) as Dictionary<string, object>;
            PutLook(el, act, paint); if (press != null) PutLook(el, true, press);
            // 그림으로 바뀌어도 그림자는 전처럼
            if (J.Obj(raw, "shadow") == null && !act) el["shadow"] = ShadowOf(false);
            if ((act || press != null) && J.Obj(raw, "activeShadow") == null && J.Obj(raw, "shadow") == null) el["activeShadow"] = ShadowOf(true);
            if (J.Raw(el, "imageFit") == null) el["imageFit"] = "fill";
            foreach (bool a in new[] { false, true }) if (a ? act || press != null : !act) { el[a ? "activeImageFit" : "idleImageFit"] = "fill"; el.Remove(a ? "activeImageTransform" : "idleImageTransform"); }
            if (J.Str(el, "imageMode") == "overlay") el["imageMode"] = "replace"; el.Remove("activeImageMode"); if (act || press != null) el.Remove("activeImageHidden");
            ClosePaint(); Changed(false); activeState = act;
            Toast(press != null ? "키 그림을 바꿨어요. 눌렀을 때 모습에도 같이 넣었어요 (Ctrl+Z로 되돌리기)" : act ? "눌린 모습을 바꿨어요 (Ctrl+Z로 되돌리기)" : "키 그림을 바꿨어요 (Ctrl+Z로 되돌리기)");
        }

        float fontWait; PaintStack fontWaitOf;
        /// <summary>글자 레이어의 글꼴을 아직 받는 중인지 (인터넷이 안 되면 8초 뒤엔 그냥 저장).</summary>
        bool WaitFont(PaintStack st)
        {
            st.RefreshText(); bool any = false; foreach (var l in st.Layers) if (l.Visible && l.Shape != null && l.Shape.IsText && l.Shape.FontPending) any = true;
            if (!any) return false; if (fontWaitOf != paint) { fontWaitOf = paint; fontWait = Time.unscaledTime; }
            return Time.unscaledTime - fontWait < 8;
        }

        static Dictionary<string, object> ShadowOf(bool act) { return new Dictionary<string, object> { { "enabled", true }, { "color", act ? "rgba(0, 0, 0, 0.32)" : "rgba(0, 0, 0, 0.28)" }, { "offsetX", 0.0 }, { "offsetY", act ? 3.0 : 4.0 }, { "blur", act ? 8.0 : 10.0 } }; }

        void PutLook(Dictionary<string, object> el, bool act, PaintStack st)
        {
            string rf = ov.AddImage(st.Merged().Encode(0, 0, st.W, st.H), "png", true); var list = WriteLayers(st);
            el[ImgRefKey(act)] = rf; el[KeyPaint.Mark(act)] = rf;
            if (list == null) el.Remove(KeyLayers(act));
            else el[KeyLayers(act)] = new Dictionary<string, object>
            {
                { "source", rf }, { "width", (double)st.W }, { "height", (double)st.H }, { "scale", 1.0 }, { "active", (double)st.Active },
                { "region", new List<object> { 0.0, 0.0, (double)st.W, (double)st.H } }, { "layers", list },
            };
        }

        /// <summary>기본 모습에 한 일을 눌린 모습에도: 안 건드린 바탕·글자는 눌린 색으로, 지우고 그리고 넣은 건 그대로.</summary>
        PaintStack PressedLook(Dictionary<string, object> el)
        {
            var on = LookStack(el, true, lookK); if (on == null || on.W != paint.W || on.H != paint.H) return null;
            var st = new PaintStack(paint.W, paint.H); 
            foreach (var l in paint.Layers)
            {
                var n = new PaintLayer { Doc = l.Doc, Name = l.Name, Visible = l.Visible, Opacity = l.Opacity, Shape = l.Shape };
                int ti = lookText.FindIndex(q => q.Key == l);
                if (l == lookBase) n.Doc = new PaintDoc(st.W, st.H, KeyPaint.Carry(lookPx, l.Doc.Px, on.Layers[0].Doc.Px));
                else if (ti >= 0 && ti + 1 < on.Layers.Count && l.Shape != null && (l.Shape == lookText[ti].Value || l.Shape.SameLook(lookText[ti].Value)))
                {
                    // 글자는 그대로거나 자리만 옮겼으면 눌린 색 글자로
                    var s = on.Layers[ti + 1].Shape; s = s.Box(s.X + l.Shape.X - lookText[ti].Value.X, s.Y + l.Shape.Y - lookText[ti].Value.Y, 0, 0);
                    n.Doc = new PaintDoc(st.W, st.H, null); n.Doc.Render(null, s); n.Shape = s;
                }
                st.Load(n);
            }
            if (st.Layers.Count == 0) return null;
            st.Active = paint.Active; return st;
        }

        static PaintStack CropStack(PaintStack s, int[] g)
        {
            int w = g[2] - g[0], h = g[3] - g[1];
            var o = new PaintStack(w, h);
            foreach (var l in s.Layers)
            {
                var px = new byte[w * h * 4];
                for (int y = 0; y < h; y++) Buffer.BlockCopy(l.Doc.Px, ((g[1] + y) * s.W + g[0]) * 4, px, y * w * 4, w * 4);
                var n = new PaintLayer { Doc = new PaintDoc(w, h, px), Name = l.Name, Visible = l.Visible, Opacity = l.Opacity };
                if (l.Shape != null) n.Shape = l.Shape.Box(l.Shape.X - g[0], l.Shape.Y - g[1], l.Shape.W, l.Shape.H);
                o.Load(n);
            }
            return o;
        }

        void SaveKeyPaint()
        {
            var el = paintEl; bool act = paintKey == 1;
            bool alive = false;
            foreach (int k in new[] { 0, 1 }) { var l = ElemList(k); if (l != null && l.Contains(el)) alive = true; }
            if (!alive) { ClosePaint(); Toast("고치던 키가 없어졌어요"); return; }
            if (lookFor == paint) { SaveKeyLook(el, act); return; }
            bool first = string.IsNullOrEmpty(J.Str(el, "inactiveImage")) && string.IsNullOrEmpty(J.Str(el, "activeImage"));
            string rf = ov.AddImage(paint.Merged().Encode(0, 0, paint.W, paint.H), "png", true);
            var layers = SaveLayers(rf, 0, 0, paint.W, paint.H);
            if (J.Str(el, KeyPaint.Mark(act)) != null && J.Str(el, KeyPaint.Mark(act)) == J.Str(el, ImgRefKey(act))) el[KeyPaint.Mark(act)] = rf; // 키 면에서 만든 그림을 이어서 고친 것
            el[ImgRefKey(act)] = rf;
            if (layers != null) el[KeyLayers(act)] = layers; else el.Remove(KeyLayers(act));
            if (first && J.Raw(el, "imageFit") == null) { el["imageFit"] = "fill"; el["borderRadius"] = 0.0; }
            ClosePaint();
            Changed(false);
            activeState = act;
            Toast(act ? "눌린 모습을 바꿨어요 (Ctrl+Z로 되돌리기)" : "키 그림을 바꿨어요 (Ctrl+Z로 되돌리기)");
        }
    }
}
