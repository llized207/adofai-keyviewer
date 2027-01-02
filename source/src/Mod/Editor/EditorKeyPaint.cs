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
            UpgradeLook(el, from); if (rf != null && PaintWork.Has(el, from) && OpenLiveLook(el, act, from)) { if (act && !from) Toast("기본 모습에서 시작해요. 눌렸을 때 모습으로 고쳐 주세요"); return; }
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

        // ── 키 면에서 시작한 그림 ── 지금 모습(바탕·글자)을 레이어로 열고, 저장할 땐 고친 것만 나눠 둬서 배경색 같은 설정이 계속 돼요
        PaintStack lookFor;                 // 키 면에서 시작한 그림판 (다른 걸 열면 저절로 무효)
        PaintLayer lookBase; byte[] lookPx; PaintWork lookPrev; float lookK; bool lookBlank; // 바탕 레이어, 열었을 때 픽셀, 그때까지 고친 것, 글자가 원래 없는 키
        readonly List<KeyValuePair<PaintLayer, PaintShape>> lookText = new List<KeyValuePair<PaintLayer, PaintShape>>();

        /// <summary>키의 지금 모습: 바탕 레이어 + 글자 레이어 (줄마다 하나). 바탕에 그린 것은 빼고예요.</summary>
        PaintStack LookStack(Dictionary<string, object> el, bool act, float k) { bool show; return LookStack(el, act, k, out show); }
        PaintStack LookStack(Dictionary<string, object> el, bool act, float k, out bool show)
        {
            show = false; var sc = ov.CurrentScene; var label = new List<DrawCmd>(); var f = sc != null ? sc.LookOf(el, act, label) : null; if (f == null) return null; show = f.ShowText;
            float w = Mathf.Max(1, J.Num(el, "width", 60)), h = Mathf.Max(1, J.Num(el, "height", 60)); int pw = Mathf.Max(1, Mathf.RoundToInt(w * k)), ph = Mathf.Max(1, Mathf.RoundToInt(h * k));
            FontLib.SetupText(); var st = new PaintStack(pw, ph); var px = KeyPaint.Face(f, w, h, pw, ph);
            st.Load(new PaintLayer { Doc = new PaintDoc(pw, ph, px, (byte[])px.Clone()), Name = Loc.T("키 바탕") });
            AddLabels(st, label, k);
            return st;
        }

        static void AddLabels(PaintStack st, List<DrawCmd> label, float k)
        {
            int n = 0; foreach (var c in label) { var s = KeyPaint.Text(c, k); var d = new PaintDoc(st.W, st.H, null); d.Render(null, s); st.Load(new PaintLayer { Doc = d, Name = Loc.T("텍스트") + " " + ++n, Shape = s }); }
        }

        /// <summary>그림판에 넣고, 저장할 때 견줄 것을 적어 둬요. texts = 글자 레이어 수 (맨 위에 있어요).</summary>
        void BeginLook(PaintStack st, Dictionary<string, object> el, bool act, PaintLayer bas, PaintWork prev, int texts, bool blank, float k)
        {
            StartPaint(st, el, -1, 1); st.Active = Math.Max(0, st.Layers.IndexOf(bas)); paintKey = act ? 1 : 0; ptool = PT.Pen;
            lookFor = st; lookBase = bas; lookPx = bas != null ? (byte[])bas.Doc.Px.Clone() : null; lookPrev = prev; lookK = k; lookBlank = blank; lookText.Clear();
            for (int i = st.Layers.Count - texts; i < st.Layers.Count; i++) lookText.Add(new KeyValuePair<PaintLayer, PaintShape>(st.Layers[i], st.Layers[i].Shape));
            if (IsStatEl(el) && J.Bool(J.Obj(el, "counter") ?? el, "enabled", true)) Toast("숫자는 계속 바뀌어서 여기엔 안 보여요. 저장하면 원래 자리에 그대로 나와요");
        }

        /// <summary>전에 고친 키를 이어서: 바탕은 지금 설정대로 새로 그리고 그 위에 고친 것을 얹어요. from = 어느 모습에서 시작할지.</summary>
        bool OpenLiveLook(Dictionary<string, object> el, bool act, bool from)
        {
            try
            {
                var d = J.Obj(el, PaintWork.Name(from)); string rf = J.Str(el, ImgRefKey(from)); var pl = J.Obj(el, KeyLayers(from)); var label = new List<DrawCmd>();
                var f = ov.CurrentScene != null ? ov.CurrentScene.LookOf(el, act, label, true) : null; if (f == null) return false;
                int at = (int)J.Num(d, "base", 0); var skip = new HashSet<int>(); var tl = J.Arr(d, "texts"); if (tl != null) foreach (var o in tl) skip.Add(Convert.ToInt32(o));
                var prev = at >= 0 ? ReadWork(J.Str(d, "baseCut"), J.Str(d, "baseOver")) : null; if (at >= 0 && prev == null) return false;
                PaintStack old = pl != null && J.Str(pl, "source") == rf && J.Arr(pl, "layers") != null ? ReadLayers(J.Arr(pl, "layers"), (int)J.Num(pl, "width", 0), (int)J.Num(pl, "height", 0)) : null;
                if (old == null) { if (prev == null) return false; old = new PaintStack(prev.W, prev.H); old.Load(new PaintLayer { Doc = new PaintDoc(prev.W, prev.H, null), Name = Loc.T("키 바탕") }); at = 0; skip.Clear(); }
                if (prev != null && (prev.W != old.W || prev.H != old.H)) return false;
                float w = Mathf.Max(1, J.Num(el, "width", 60)), h = Mathf.Max(1, J.Num(el, "height", 60)), k = old.W / w; var st = new PaintStack(old.W, old.H); PaintLayer bas = null;
                for (int i = 0; i < old.Layers.Count; i++)
                {
                    var l = old.Layers[i]; if (skip.Contains(i)) continue;
                    if (i == at) { var px = prev.Join(FaceAt(f, w, h, st.W, st.H)); bas = l = new PaintLayer { Doc = new PaintDoc(st.W, st.H, px, (byte[])px.Clone()), Name = l.Name, Visible = l.Visible, Opacity = l.Opacity }; }
                    st.Load(l);
                }
                bool live = J.Bool(d, "text", false); int n0 = st.Layers.Count; if (live) { FontLib.SetupText(); AddLabels(st, label, k); }
                if (st.Layers.Count == 0) return false;
                BeginLook(st, el, act, bas, prev, st.Layers.Count - n0, live && label.Count == 0, k); return true;
            }
            catch (Exception e) { Main.Log("고치던 키 그림을 못 열었어요: " + e); return false; }
        }

        PaintWork ReadWork(string cut, string over)
        {
            var c = ov.CurrentPreset.ResolveImage(cut); var o = ov.CurrentPreset.ResolveImage(over); var a = c != null ? Png.Decode(c.Data) : null; var b = o != null ? Png.Decode(o.Data) : null;
            if (a == null || b == null || a.W != b.W || a.H != b.H) return null;
            var w = new PaintWork(a.W, a.H) { Over = b.Rgba }; for (int i = 0; i < w.Cut.Length; i++) w.Cut[i] = a.Rgba[i * 4]; return w;
        }

        /// <summary>키 바탕을 이 크기 그림으로 (키 비율이 그 뒤에 바뀌었으면 늘여서).</summary>
        static byte[] FaceAt(FaceStyle f, float w, float h, int pw, int ph)
        {
            int own = Mathf.Max(1, Mathf.RoundToInt(h * pw / w)); if (own == ph) return KeyPaint.Face(f, w, h, pw, ph);
            return new Img { W = pw, H = own, Rgba = KeyPaint.Face(f, w, h, pw, own) }.Resample(pw, ph).ToRgba32(false);
        }

        bool OpenKeyLook(Dictionary<string, object> el, bool act)
        {
            float big = Mathf.Max(J.Num(el, "width", 60), J.Num(el, "height", 60)); if (big > 2000) return false;
            float k = Mathf.Clamp(Mathf.Floor(400 / big), 1, 4); // 작은 키도 또렷하게 (정수배라 픽셀이 딱 맞아요)
            PaintStack st; bool show; try { st = LookStack(el, act, k, out show); } catch (Exception e) { Main.Log("키 모습을 그림으로 못 만들었어요: " + e); return false; }
            if (st == null) return false;
            BeginLook(st, el, act, st.Layers[0], null, st.Layers.Count - 1, show && st.Layers.Count == 1, k);
            return true;
        }

        /// <summary>KPS·Total 같은 통계 칸인지 (눌린 모습이 없어요).</summary>
        bool IsStatEl(Dictionary<string, object> el) { var l = ElemList(1); return l != null && l.Contains(el); }

        void SaveKeyLook(Dictionary<string, object> el, bool act)
        {
            bool stat = IsStatEl(el), both = !act && !stat && (string.IsNullOrEmpty(J.Str(el, "activeImage")) || PaintWork.Has(el, true) && J.Bool(J.Obj(el, PaintWork.Name(true)), "auto", false)); PaintStack press = null;
            var work = lookBase != null && paint.Layers.Contains(lookBase) ? PaintWork.Split(lookPx, lookBase.Doc.Px, paint.W, paint.H, lookPrev) : null; PaintLayer pressBase = null; var pressText = new List<PaintLayer>();
            if (both) try { press = PressedLook(el, work, out pressBase, pressText); } catch (Exception e) { Main.Log("눌린 모습을 못 만들었어요: " + e); }
            if (WaitFont(paint) || press != null && WaitFont(press)) { Toast("글꼴을 준비하는 중이에요. 잠깐 뒤에 다시 눌러 주세요"); return; } // 지금 저장하면 글자가 빠진 그림이 돼요
            var raw = Json.Parse(Json.Write(el)) as Dictionary<string, object>;
            PutLook(el, act, paint); PutWork(el, act, paint, lookBase, work, lookText.ConvertAll(q => q.Key), TextKept(), lookBlank);
            if (press != null) { PutLook(el, true, press); if (PutWork(el, true, press, pressBase, work, pressText, TextKept(), lookBlank)) J.Obj(el, PaintWork.Name(true))["auto"] = true; }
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

        /// <summary>글자 레이어를 하나도 안 건드렸는지 (그러면 글자는 계속 키가 써서 글자색·글꼴·내용이 바뀌어요).</summary>
        bool TextKept()
        {
            if (lookText.Count == 0) return false; int n = paint.Layers.Count;
            for (int i = lookText.Count - 1; i >= 0; i--)
            {
                while (n > 0 && !paint.Layers[n - 1].Visible && paint.Layers[n - 1] != lookText[i].Key) n--; // 꺼 둔 레이어는 위에 있어도 괜찮아요
                if (n == 0) return false; var l = paint.Layers[--n]; var s = lookText[i].Value;
                if (l != lookText[i].Key || !l.Visible || l.Opacity < 1 || l.Shape == null || l.Shape != s && !(l.Shape.X == s.X && l.Shape.Y == s.Y && l.Shape.SameLook(s))) return false;
            }
            return true;
        }

        /// <summary>바탕과 고친 것을 나눠서 저장해요. 바탕 밑에 다른 레이어가 있으면 나눌 수 없어서 그림 한 장으로만 (false).</summary>
        bool PutWork(Dictionary<string, object> el, bool act, PaintStack st, PaintLayer bas, PaintWork work, List<PaintLayer> texts, bool kept, bool blank)
        {
            el.Remove(PaintWork.Name(act)); int at = bas != null ? st.Layers.IndexOf(bas) : -1; if (at < 0) work = null;
            for (int i = 0; i < at; i++) if (st.Layers[i].Visible && st.Layers[i].Opacity > 0) return false;
            var all = work != null ? work.Clone() : new PaintWork(st.W, st.H); if (work == null) all.Dim(0); else if (!bas.Visible || bas.Opacity < 1) all.Dim(bas.Visible ? bas.Opacity : 0);
            var ti = new List<object>();
            for (int i = at + 1; i < st.Layers.Count; i++)
            {
                var l = st.Layers[i]; if (kept && texts.Contains(l)) { ti.Add((double)i); continue; }
                if (l.Visible && l.Opacity > 0) all.Lay(l.Doc.Px, l.Opacity);
            }
            string cut = ov.AddImage(all.CutPng(), "png", true), over = ov.AddImage(all.OverPng(), "png", true); bool same = work != null && bas.Visible && bas.Opacity >= 1 && st.Layers.Count - 1 - ti.Count == at;
            var d = new Dictionary<string, object> { { "v", 3.0 }, { "source", J.Str(el, ImgRefKey(act)) }, { "cut", cut }, { "over", over }, { "text", kept || blank }, { "base", (double)at }, { "texts", ti } };
            if (work != null) { d["baseCut"] = same ? cut : ov.AddImage(work.CutPng(), "png", true); d["baseOver"] = same ? over : ov.AddImage(work.OverPng(), "png", true); }
            el[PaintWork.Name(act)] = d; return true;
        }

        readonly System.Runtime.CompilerServices.ConditionalWeakTable<Dictionary<string, object>, string> upgraded = new System.Runtime.CompilerServices.ConditionalWeakTable<Dictionary<string, object>, string>();

        /// <summary>맨 위 레이어들이 키 글자 그대로인지 (texts에 담아요). 그러면 글자는 키가 계속 써요.</summary>
        static bool SameText(PaintStack st, List<DrawCmd> label, float k, List<PaintLayer> texts)
        {
            FontLib.SetupText(); int n = label.Count; if (n == 0 || st.Layers.Count <= n) return false;
            for (int i = 0; i < n; i++)
            {
                var l = st.Layers[st.Layers.Count - n + i]; var s = KeyPaint.Text(label[i], k); var t = l.Shape; texts.Add(l);
                // 그림 크기가 딱 안 떨어지면 배율이 조금 달라서, 눈에 안 띄는 차이는 같은 걸로 봐요
                if (!l.Visible || l.Opacity < 1 || t == null || !t.IsText || t.Text != s.Text || Math.Abs(t.Size - s.Size) > s.Size * 0.02f + 0.1f || Math.Abs(t.X - s.X) > s.Size * 0.12f + 2 || Math.Abs(t.Y - s.Y) > s.Size * 0.12f + 2
                    || Math.Abs(t.Fill.R - s.Fill.R) + Math.Abs(t.Fill.G - s.Fill.G) + Math.Abs(t.Fill.B - s.Fill.B) + Math.Abs(t.Fill.T - s.Fill.T) >= 8) return false;
            }
            return true;
        }

        /// <summary>4.29.0~4.29.1에서 나눈 그림: 안 건드린 글자까지 그림으로 굳힌 것을 풀어요.</summary>
        void FreeText(Dictionary<string, object> el, bool act, List<DrawCmd> label)
        {
            var d = J.Obj(el, PaintWork.Name(act)); var pl = J.Obj(el, KeyLayers(act)); if (J.Bool(d, "text", false) || pl == null || J.Str(pl, "source") != J.Str(d, "source") || J.Arr(pl, "layers") == null) return;
            var st = ReadLayers(J.Arr(pl, "layers"), (int)J.Num(pl, "width", 0), (int)J.Num(pl, "height", 0)); int at = (int)J.Num(d, "base", 0); if (st == null || at >= st.Layers.Count) return;
            var work = at >= 0 ? ReadWork(J.Str(d, "baseCut"), J.Str(d, "baseOver")) : null; if (at >= 0 && (work == null || work.W != st.W || work.H != st.H)) return;
            var texts = new List<PaintLayer>(); if (!SameText(st, label, st.W / Mathf.Max(1, J.Num(el, "width", 60)), texts)) return;
            bool auto = J.Bool(d, "auto", false); PutWork(el, act, st, at >= 0 ? st.Layers[at] : null, work, texts, true, false); if (auto) J.Obj(el, PaintWork.Name(act))["auto"] = true;
        }

        /// <summary>4.25~4.28에서 그린 키: 그림 한 장뿐이라 배경색이 안 먹었어요. 지금 설정으로 그린 바탕과 견줘서 나눠 둬요 (보이는 건 그대로).</summary>
        void UpgradeLook(Dictionary<string, object> el, bool act)
        {
            string rf = J.Str(el, ImgRefKey(act)), done; if (string.IsNullOrEmpty(rf) || J.Str(el, KeyPaint.Mark(act)) != rf || J.Str(el, "imageMode") == "overlay" || PaintWork.Has(el, act) && J.Num(J.Obj(el, PaintWork.Name(act)), "v", 1) >= 3) return;
            string id = (act ? "1" : "0") + rf; if (upgraded.TryGetValue(el, out done) && done.Contains(id)) return;
            var sc = ov.CurrentScene; var label = new List<DrawCmd>(); var f = sc != null ? sc.LookOf(el, act, label, true) : null; if (f == null) return; // 장면이 준비되면 다시
            upgraded.Remove(el); upgraded.Add(el, done + id);
            try
            {
                if (PaintWork.Has(el, act))
                {
                    var d0 = J.Obj(el, PaintWork.Name(act)); var bad = J.Num(d0, "v", 1) < 2 ? ReadWork(J.Str(d0, "cut"), J.Str(d0, "over")) : null;
                    if (bad == null || bad.Hazy() < 0.1f) { FreeText(el, act, label); return; } // 4.29.0이 배경을 잘못 짐작한 것만 다시
                }
                var pl = J.Obj(el, KeyLayers(act)); var res = ov.CurrentPreset.ResolveImage(rf); var one = res != null ? Png.Decode(res.Data) : null; if (one == null) return;
                PaintStack st = pl != null && J.Str(pl, "source") == rf && J.Arr(pl, "layers") != null ? ReadLayers(J.Arr(pl, "layers"), one.W, one.H) : null;
                if (st == null) { st = new PaintStack(one.W, one.H); st.Load(new PaintLayer { Doc = new PaintDoc(one.W, one.H, one.Rgba), Name = Loc.T("키 바탕") }); }
                float w = Mathf.Max(1, J.Num(el, "width", 60)), h = Mathf.Max(1, J.Num(el, "height", 60)), k = one.W / w; var now = st.Layers[0].Doc.Px;
                var was = FaceAt(f, w, h, one.W, one.H); float diff = KeyPaint.Changed(was, now);
                if (diff > 0.1f)
                {
                    // 그린 뒤에 배경색을 바꿔 봤던 키: 그림에 남은 색들로 그때의 배경을 찾아요 (단색, 가로·세로 그라데이션, 다른 키의 배경)
                    Action<byte[]> tryOne = alt => { float q = KeyPaint.Changed(alt, now); if (q < diff - 0.02f) { diff = q; was = alt; } };
                    Action<Paint> tryBg = bg => { var g = (FaceStyle)f.Copy(); g.Background = bg; tryOne(FaceAt(g, w, h, one.W, one.H)); };
                    tryBg(Paint.Of(KeyPaint.Common(now)));
                    var full = (FaceStyle)f.Copy(); full.Background = Paint.Of(RGBA.White); full.Border = null; full.Css = null; full.Opacity = 1; var shape = FaceAt(full, w, h, one.W, one.H);
                    tryOne(KeyPaint.Guess(now, shape, one.W, one.H, false)); tryOne(KeyPaint.Guess(now, shape, one.W, one.H, true));
                    var seen = new HashSet<string>();
                    foreach (int kind in new[] { 0, 1 })
                    {
                        var others = ElemList(kind); if (others == null) continue;
                        foreach (var x in others) { if (seen.Count > 20 || diff < 0.1f) break; var d = x as Dictionary<string, object>; if (d == null || d == el || !seen.Add(Json.Write(J.Raw(d, "backgroundGradient")) + J.Str(d, "backgroundColor"))) continue; var bg = Paint.FromFields(d, "backgroundColor", "backgroundGradient"); if (bg != null) tryBg(bg); }
                    }
                    if (diff > 0.6f) { el.Remove(PaintWork.Name(act)); return; } // 못 찾았으면 섞지 말고 그린 그림 그대로
                }
                var texts = new List<PaintLayer>(); bool kept = SameText(st, label, k, texts);
                PutWork(el, act, st, st.Layers[0], PaintWork.Split(was, now, one.W, one.H, null), texts, kept, false);
            }
            catch (Exception e) { Main.Log("예전 키 그림을 못 나눴어요: " + e); }
        }

        /// <summary>기본 모습에 한 일을 눌린 모습에도: 바탕·글자는 눌린 색으로, 지우고 그리고 넣은 건 그대로.</summary>
        PaintStack PressedLook(Dictionary<string, object> el, PaintWork work, out PaintLayer bas, List<PaintLayer> texts)
        {
            bas = null; var on = LookStack(el, true, lookK); if (on == null || on.W != paint.W || on.H != paint.H) return null;
            var st = new PaintStack(paint.W, paint.H);
            foreach (var l in paint.Layers)
            {
                var n = new PaintLayer { Doc = l.Doc, Name = l.Name, Visible = l.Visible, Opacity = l.Opacity, Shape = l.Shape };
                int ti = lookText.FindIndex(q => q.Key == l); if (ti >= 0) texts.Add(n);
                if (l == lookBase && work != null) { bas = n; n.Doc = new PaintDoc(st.W, st.H, work.Join(on.Layers[0].Doc.Px)); }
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
