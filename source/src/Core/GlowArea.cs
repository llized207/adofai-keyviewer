// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;

namespace DMNoteKeyViewer.Core
{
    /// <summary>
    /// 글로우를 어디에 넣을지 (이 모드 전용 설정 noteGlowArea): "edge" 배경 (노트 뒤에만), "full" 키 전체 (노트 색에도 더해요, DM Note 방식).
    /// 적혀 있지 않으면 배경: 전에 이 모드로 만든 프리셋의 색이 바뀌지 않게. DM Note 파일(.json)을 읽을 때는 원본과 같게 키 전체로 적어 둬요.
    /// </summary>
    public static class GlowArea
    {
        public const string Name = "noteGlowArea";

        public static bool Full(object raw) { return J.Str(raw, Name) == "full"; }

        /// <summary>안 적힌 키에만 적어요. 읽을 땐 "full", 우리 프리셋을 .json으로 내보낼 땐 "edge" (다시 읽어도 그대로이게).</summary>
        public static void Mark(Dictionary<string, object> root, string value)
        {
            var tabs = J.Obj(root, "keyPositions");
            if (tabs == null) return;
            foreach (var t in tabs.Values)
            {
                var l = t as List<object>;
                if (l != null) foreach (var o in l) { Put(o as Dictionary<string, object>, value); Put(SubNote.Get(o), value); }
            }
        }

        static void Put(Dictionary<string, object> d, string value) { if (d != null && !d.ContainsKey(Name)) d[Name] = value; }
    }
}
