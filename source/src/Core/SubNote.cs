// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;

namespace DMNoteKeyViewer.Core
{
    /// <summary>
    /// 보조키 (이 모드 전용): 누르면 키는 그대로 있고 그 키 자리에서 노트만 올라와요.
    /// 키 요소의 subNote = { key: "SPACE" (여러 개면 keys: [..], match: "all" = 모두 눌러야), note…: 보조키 노트 설정 }. 노트 설정 이름은 키의 것과 같아요.
    /// </summary>
    public static class SubNote
    {
        public const string Name = "subNote";

        static bool IsNote(string key) { return key.StartsWith("note", StringComparison.Ordinal); }

        public static Dictionary<string, object> Get(object raw) { return J.Obj(raw, Name); }

        /// <summary>보조키 이름들 (대문자). 여러 개면 keys, 하나면 key에 있어요. 안 정했으면 빈 목록.</summary>
        public static List<string> KeysOf(object raw)
        {
            var o = new List<string>(); var s = Get(raw); if (s == null) return o;
            var many = J.Arr(s, "keys");
            if (many != null) foreach (var m in many) Add(o, m as string);
            if (o.Count == 0) Add(o, J.Str(s, "key"));
            return o;
        }

        static void Add(List<string> o, string s)
        {
            s = s == null ? "" : s.Trim().ToUpperInvariant();
            if (s.Length > 0 && !o.Contains(s)) o.Add(s);
        }

        /// <summary>첫 보조키 이름. 안 정했으면 null.</summary>
        public static string KeyOf(object raw) { var l = KeysOf(raw); return l.Count > 0 ? l[0] : null; }

        /// <summary>묶은 보조키를 모두 눌러야 노트가 올라오는지 (아니면 하나만 눌러도).</summary>
        public static bool MatchAll(object raw) { return J.Str(Get(raw), "match") == "all"; }

        /// <summary>보조키들을 정해요. 처음이면 지금 키의 노트 모양을 그대로 베껴서 시작해요. 비우면 색 같은 설정은 남겨서, 다시 정하면 그대로 돌아와요.</summary>
        public static void SetKeys(Dictionary<string, object> raw, List<string> keys, bool all)
        {
            if (Get(raw) == null) { raw[Name] = new Dictionary<string, object>(); CopyFromKey(raw); }
            var s = Get(raw);
            s.Remove("key"); s.Remove("keys"); s.Remove("match");
            if (keys.Count > 0) s["key"] = keys[0];
            if (keys.Count > 1) { var l = new List<object>(); foreach (var k in keys) l.Add(k); s["keys"] = l; }
            if (all) s["match"] = "all";
        }

        public static void Set(Dictionary<string, object> raw, string label) { SetKeys(raw, new List<string> { label }, MatchAll(raw)); }

        public static void Clear(Dictionary<string, object> raw) { if (Get(raw) != null) SetKeys(raw, new List<string>(), false); }

        /// <summary>노트 모양을 기본 키와 같게.</summary>
        public static void CopyFromKey(Dictionary<string, object> raw)
        {
            var s = Get(raw); if (s == null) return;
            foreach (var k in new List<string>(s.Keys)) if (IsNote(k)) s.Remove(k);
            foreach (var kv in raw) if (IsNote(kv.Key)) s[kv.Key] = Json.Parse(Json.Write(kv.Value));
            s["noteEffectEnabled"] = true;
        }

        /// <summary>보조키의 노트를 그릴 때 쓸 값: 자리·크기는 키의 것, 노트 설정은 보조키의 것.</summary>
        static Dictionary<string, object> Merge(Dictionary<string, object> raw)
        {
            var o = new Dictionary<string, object>();
            foreach (var kv in raw) if (!IsNote(kv.Key) && kv.Key != Name) o[kv.Key] = kv.Value;
            foreach (var kv in Get(raw)) if (IsNote(kv.Key)) o[kv.Key] = kv.Value;
            return o;
        }

        /// <summary>노트 계산에 쓸 가짜 키. 보조키가 없거나 노트를 껐으면 null.</summary>
        public static KeyElement Element(KeyElement k)
        {
            var names = KeysOf(k.Raw); if (names.Count == 0) return null;
            var s = new KeyElement { Index = k.Index, Id = k.Id, X = k.X, Y = k.Y, W = k.W, H = k.H, Rotation = k.Rotation, Z = k.Z, Raw = Merge(k.Raw), MatchAll = MatchAll(k.Raw) };
            s.Names.AddRange(names);
            return s.HasNotes ? s : null;
        }

        /// <summary>보조키 노트의 길. 옆 키와 맞추는 규칙이 똑같게, 그 키만 보조키로 바꿔 놓고 계산해요.</summary>
        public static TrackGeom Track(TabLayout layout, KeyElement key, KeyElement sub, NoteSettings ns)
        {
            var l = new TabLayout { TabId = layout.TabId, Width = layout.Width, Height = layout.Height, OffsetX = layout.OffsetX, OffsetY = layout.OffsetY };
            foreach (var k in layout.Keys) l.Keys.Add(ReferenceEquals(k, key) ? sub : k);
            foreach (var t in TrackLayout.Compute(l, ns)) if (ReferenceEquals(t.Key, sub)) return t;
            return null;
        }
    }
}
