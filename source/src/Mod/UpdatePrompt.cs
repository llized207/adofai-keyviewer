// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace DMNoteKeyViewer
{
    /// <summary>
    /// 새 버전을 다 받으면 화면 가운데에 뜨는 "재시작하시겠습니까?" 창.
    /// 플레이 중이거나 불러오는 중이면 끝날 때까지 기다렸다가 떠요. [나중에]를 누르면 게임을 다시 켤 때까지 안 떠요.
    /// </summary>
    public sealed class UpdatePrompt : MonoBehaviour
    {
        public static UpdatePrompt Instance;
        void Awake() { useGUILayout = false; Instance = this; enabled = false; } // 평소엔 꺼 둬요 (OnGUI가 안 불리게)
        void OnDestroy() { if (enabled) InputBlock.SetDialog(false); if (Instance == this) Instance = null; }

        /// <summary>매 프레임: 떠야 할 때만 켜요.</summary>
        public static void Sync(bool loading)
        {
            if (Instance == null) return;
            bool on = Updater.Restarting || Updater.WantPrompt && !loading && !Main.Settings.RecordMode && (!GameState.IsPlaying() || !GameState.Known); // 플레이 중인지 알 수 없는 버전이면 그냥 띄워요
            if (Instance.enabled == on) return;
            Instance.enabled = on;
            InputBlock.SetDialog(on);
            Instance.held = true; // 창이 뜨기 전부터 누르고 있던 건 안 세요
            if (on) CloseModWindow();
        }

        /// <summary>
        /// UMM 창을 닫아요. 유니티는 GUI.Window로 만든 창이 마우스 밑에 있으면 앞뒤와 상관없이 그 창에 먼저 클릭을 줘서,
        /// UMM 창에서 업데이트하면 그 위에 뜬 이 창의 버튼이 안 눌렸어요.
        /// </summary>
        static void CloseModWindow()
        {
            try { var ui = UnityModManagerNet.UnityModManager.UI.Instance; if (ui != null && ui.Opened) ui.ToggleWindow(false); } catch (Exception) { }
        }

        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
        bool held; Vector2 mouse; Rect left, right; int actFrame = -100; // 지금 그려진 버튼 자리 (안 보이면 크기 0)

        static bool Pressed()
        {
            // 다른 모드가 유니티 입력을 막거나 바꿔 놔도 되게 윈도우에 바로 물어봐요
            if (!Plat.Mac) try { return (GetAsyncKeyState(GetSystemMetrics(23) != 0 ? 2 : 1) & 0x8000) != 0; } catch (Exception) { }
            InputBlock.Own = true;
            try { return Input.GetMouseButton(0); } catch (Exception) { return false; } finally { InputBlock.Own = false; }
        }

        /// <summary>다른 창(UMM이나 다른 모드의 창)이 클릭을 가로채도 버튼이 눌리게 마우스를 직접 봐요.</summary>
        void Update()
        {
            bool now = Application.isFocused && Pressed();
            if (now && !held)
            {
                CloseModWindow();
                if (left.width > 0 && left.Contains(mouse)) Act(false); else if (right.width > 0 && right.Contains(mouse)) Act(true);
            }
            held = now;
        }

        void Act(bool restart)
        {
            if (Time.frameCount - actFrame < 5) return; // 같은 클릭이 OnGUI로도 왔을 때 한 번만
            actFrame = Time.frameCount;
            if (restart) Updater.Restart(); else Updater.Later();
        }

        void OnGUI()
        {
            GUI.depth = -11000; // 편집 창·모드 창·불러오는 화면보다 앞
            bool busy = Updater.Restarting;
            if (!busy && !Updater.WantPrompt) return;
            var e = Event.current;
            if (e.type == EventType.Repaint) mouse = e.mousePosition; // 그리기는 클릭과 달리 늘 와서 마우스 자리를 믿을 수 있어요
            float saveK = Ui.K; bool saveB = Ui.Blocked;
            float K = Ui.K = Mathf.Max(0.75f, Screen.height / 1080f); Ui.Blocked = false;
            try
            {
                Ui.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, 0.6f));
                float w = 420 * K, h = 186 * K;
                var c = new Rect(Mathf.Round((Screen.width - w) / 2), Mathf.Round((Screen.height - h) / 2), w, h);
                Ui.Box(c, Ui.Hex("#1c1c1f"), 14, Ui.Hex("#323236"), 1);
                string err = Updater.RestartError;
                float x = c.x + 26 * K, tw = w - 52 * K;
                if (busy)
                {
                    Ui.TextFit(new Rect(x, c.y + 56 * K, tw, 28 * K), "재시작하는 중이에요", 20, Color.white, TextAnchor.MiddleCenter, true);
                    Ui.TextFit(new Rect(x, c.y + 94 * K, tw, 24 * K), "화면이 멈춰 보여도 기다려 주세요. 곧 저절로 다시 켜져요", 13, Ui.Value, TextAnchor.MiddleCenter);
                }
                else if (err == null)
                {
                    Ui.TextFit(new Rect(x, c.y + 26 * K, tw, 28 * K), "최신 업데이트가 있습니다", 20, Color.white, TextAnchor.MiddleCenter, true);
                    Ui.TextFit(new Rect(x, c.y + 60 * K, tw, 24 * K), "재시작하시겠습니까?", 15, Ui.Value, TextAnchor.MiddleCenter);
                    Ui.Text(new Rect(x, c.y + 86 * K, tw, 20 * K), "v" + Main.Mod.Info.Version + "  →  v" + Updater.ReadyVersion, 12, Ui.Dim, TextAnchor.MiddleCenter);
                }
                else Ui.TextFit(new Rect(x, c.y + 44 * K, tw, 40 * K), err, 14, Ui.Value, TextAnchor.MiddleCenter);
                float by = c.yMax - 60 * K, bh = 38 * K, gap = 10 * K, bw = (tw - gap) / 2;
                left = busy ? new Rect() : err != null ? new Rect(c.center.x - bw / 2, by, bw, bh) : new Rect(x, by, bw, bh);
                right = busy || err != null ? new Rect() : new Rect(x + bw + gap, by, bw, bh);
                if (left.width > 0 && Button(left, err != null ? "확인" : "나중에", err != null)) Act(false);
                if (right.width > 0 && Button(right, "재시작", true)) Act(true);
            }
            finally { Ui.K = saveK; Ui.Blocked = saveB; }
            // 그 밖의 입력은 뒤로 안 넘겨요
            if (e.isMouse || e.isKey || e.type == EventType.ScrollWheel || e.type == EventType.ContextClick) e.Use();
        }

        static bool Button(Rect r, string text, bool main)
        {
            bool hov = Ui.Hover(r);
            Ui.Box(r, main ? hov ? Color.Lerp(Ui.Accent, Color.white, 0.15f) : Ui.Accent : hov ? Ui.Hex("#3a3a3e") : Ui.Hex("#2c2c30"), 8);
            Ui.TextFit(r, text, 14, main ? Color.white : Ui.Value, TextAnchor.MiddleCenter, true);
            return Ui.Click(r);
        }
    }
}
