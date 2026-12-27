// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;

namespace DMNoteKeyViewer.Core
{
    /// <summary>
    /// 누른 횟수를 내보낸 파일에 담고 불러오기. 평소 횟수는 프리셋이 아니라 counters.json에 있고,
    /// 내보낸 파일에만 맨 위 keyCounters에 (탭 id → 키 이름 → 횟수)로 들어가요.
    /// </summary>
    public static class CountShare
    {
        public const string Key = "keyCounters";

        static int Num(object v)
        {
            double d = v is double ? (double)v : v is int ? (int)v : v is long ? (long)v : 0;
            return d >= 1 ? (int)Math.Min(StatsTracker.MaxSet, Math.Floor(d)) : 0; // NaN도 0
        }

        /// <summary>내보낼 사본: 프리셋에 있는 탭들의 횟수를 담아요. 담을 게 없으면 그대로 (root는 안 고쳐요).</summary>
        public static Dictionary<string, object> With(Dictionary<string, object> root, Dictionary<string, object> store)
        {
            var keys = J.Obj(root, "keys"); var o = new Dictionary<string, object>();
            if (keys != null && store != null)
                foreach (var tab in keys.Keys)
                {
                    var c = Clean(J.Obj(store, tab));
                    if (c.Count > 0) o[tab] = c;
                }
            var copy = new Dictionary<string, object>(root);
            if (o.Count > 0) copy[Key] = o; else copy.Remove(Key);
            return copy;
        }

        static Dictionary<string, object> Clean(Dictionary<string, object> tab)
        {
            var c = new Dictionary<string, object>();
            if (tab != null) foreach (var kv in tab) { int n = Num(kv.Value); if (n > 0 && kv.Key.Length > 0) c[kv.Key] = (double)n; }
            return c;
        }

        /// <summary>한 탭의 횟수를 합쳐요. 키마다 큰 쪽을 써서 지금 횟수가 줄어들지 않아요. 바뀌었으면 true.</summary>
        public static bool Merge(Dictionary<string, object> into, Dictionary<string, object> from)
        {
            bool changed = false;
            foreach (var kv in Clean(from))
            {
                object old; into.TryGetValue(kv.Key, out old);
                if (Num(kv.Value) > Num(old)) { into[kv.Key] = kv.Value; changed = true; }
            }
            return changed;
        }

        /// <summary>파일에 담긴 횟수를 store로. onlyNew면 이 컴퓨터에 기록이 없는 탭만.</summary>
        public static bool Take(Dictionary<string, object> root, Dictionary<string, object> store, bool onlyNew)
        {
            var all = J.Obj(root, Key); if (all == null) return false;
            bool changed = false;
            foreach (var kv in all)
            {
                var from = kv.Value as Dictionary<string, object>; var into = J.Obj(store, kv.Key);
                if (from == null || onlyNew && into != null) continue;
                if (into == null) into = new Dictionary<string, object>();
                if (Merge(into, from)) { store[kv.Key] = into; changed = true; }
            }
            return changed;
        }

        /// <summary>from에서 to로 바꿔요 (되돌리기·다시 실행). 그사이에 더 누른 만큼은 남겨요.</summary>
        public static Dictionary<string, int> Shift(Dictionary<string, int> from, Dictionary<string, int> to, Dictionary<string, int> now)
        {
            var r = new Dictionary<string, int>(); var names = new HashSet<string>(now.Keys); names.UnionWith(to.Keys);
            foreach (var k in names)
            {
                int a, b, n; from.TryGetValue(k, out a); to.TryGetValue(k, out b); now.TryGetValue(k, out n);
                long v = a == b ? n : (long)b + Math.Max(0, n - a);
                if (v > 0) r[k] = (int)Math.Min(StatsTracker.MaxSet, v);
            }
            return r;
        }
    }
}
