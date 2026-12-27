// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// 이 파일에는 DM Note (Copyright (C) 2024 DM NOTE, GPL-3.0-only,
// https://github.com/DmNote-App/DmNote, 커밋 d4c8a32 2026-12-17)의 코드·규칙을
// C#으로 옮기고 고친 부분이 있어요. 수정: 2026-12-19 ~ 2026-12-20, 라이즈 llized. 자세한 건 NOTICE.md
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using DMNoteKeyViewer.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace DMNoteKeyViewer
{
    /// <summary>
    /// 키 소리 (DM Note soundEnabled / soundPath / soundVolume + 이 모드의 soundStart / soundEnd, 볼륨 500%까지).
    /// wav는 바로 읽고, mp3·ogg는 캐시 파일로 써서 UnityWebRequest로 불러와요.
    /// </summary>
    public sealed class SoundPlayer : MonoBehaviour
    {
        public static SoundPlayer Instance;
        AudioSource[] voices;
        int nextVoice;
        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        readonly HashSet<string> loading = new HashSet<string>();
        readonly HashSet<string> failed = new HashSet<string>();

        void Awake()
        {
            Instance = this;
            voices = new AudioSource[8];
            for (int i = 0; i < voices.Length; i++)
            {
                var a = gameObject.AddComponent<AudioSource>();
                a.playOnAwake = false;
                a.spatialBlend = 0;
                a.bypassEffects = true;
                a.bypassListenerEffects = true;
                a.ignoreListenerPause = true;
                a.ignoreListenerVolume = false;
                voices[i] = a;
            }
        }

        void OnDestroy()
        {
            FastAudio.Set(false);
            Clear();
            if (Instance == this) Instance = null;
        }

        /// <summary>프리셋을 바꿨을 때.</summary>
        public void Clear()
        {
            foreach (var c in clips.Values) if (c != null) Destroy(c);
            clips.Clear();
            foreach (var c in shaped.Values) if (c != null) Destroy(c);
            shaped.Clear(); waves.Clear(); wanted.Clear(); shown = null; fast.Clear(); FastAudio.Trigger.Set(null, 0); warmKeys = null; FastAudio.Mixer.Clear(); shownFast = 0;
            failed.Clear();
        }

        // ── 자르고 키운 소리 (볼륨이 100%를 넘거나 앞뒤를 잘랐을 때만 따로 만들어 둬요) ──
        struct Shape : IEquatable<Shape>
        {
            public string Ref; public float A, B, Gain;
            public bool Equals(Shape o) { return A == o.A && B == o.B && Gain == o.Gain && Ref == o.Ref; }
            public override bool Equals(object o) { return o is Shape && Equals((Shape)o); }
            public override int GetHashCode() { return Ref.GetHashCode() ^ A.GetHashCode() * 31 ^ B.GetHashCode() * 17 ^ Gain.GetHashCode(); }
        }
        readonly Dictionary<Shape, AudioClip> shaped = new Dictionary<Shape, AudioClip>();
        readonly HashSet<Shape> wanted = new HashSet<Shape>();
        Coroutine warming;

        static Shape ShapeOf(string reference, float volume, float start, float end) { return new Shape { Ref = reference, A = start, B = end, Gain = Mathf.Max(1, volume) }; }

        AudioClip Shaped(Preset preset, Shape s)
        {
            var c = Clip(preset, s.Ref);
            if (c == null || s.A <= 0 && s.B <= 0 && s.Gain <= 1) return c;
            AudioClip r;
            if (shaped.TryGetValue(s, out r)) return r;
            r = c;
            try
            {
                int at, n, ch = c.channels; float a = s.A, b = s.B; SoundCut.Stale(c.samples * 1000f / c.frequency, ref a, ref b); SoundCut.Range(c.samples, c.frequency, a, b, out at, out n);
                var src = Samples(c);
                if (src != null && n > 0)
                {
                    r = AudioClip.Create(c.name + "~", n, ch, c.frequency, false);
                    r.SetData(SoundCut.Bake(src, ch, c.frequency, at, n, s.Gain), 0);
                }
            }
            catch (Exception e) { r = c; Main.Log("소리를 자르거나 키우지 못했어요: " + e.Message); }
            shaped[s] = r;
            return r;
        }

        static float[] Samples(AudioClip c)
        {
            var d = new float[c.samples * c.channels];
            return d.Length > 0 && c.GetData(d, 0) ? d : null;
        }

        // ── 빠른 출력 (FastAudio)에 넣을 모양 ──
        sealed class Quick { public float[] D; public float Lead; }
        readonly Dictionary<Shape, Quick> fast = new Dictionary<Shape, Quick>(); int fastRate;

        /// <summary>미리 바꿔 둔 소리. 없으면 (만들 수 있으면) 만들어요. 빠른 출력이 안 되면 null.</summary>
        Quick Fast(Preset preset, Shape s, bool make)
        {
            int hz = FastAudio.Rate; if (hz == 0) return null;
            if (fastRate != hz) { fast.Clear(); fastRate = hz; }
            Quick f; if (fast.TryGetValue(s, out f) || !make) return f;
            var c = Shaped(preset, s); if (c == null) return null;
            var d = Samples(c); if (d == null) return null;
            int lead = SoundCut.Lead(d, c.channels, c.frequency);
            return fast[s] = new Quick { D = KeyMixer.Convert(d, c.channels, c.frequency, hz, lead), Lead = lead * 1000f / c.frequency };
        }

        int shownFast;
        Preset warmPreset; IList<KeyElement> warmKeys;

        /// <summary>다 준비됐으면 키 신호가 들어오는 순간 바로 나게 넘겨 줘요.</summary>
        void Arm()
        {
            int hz = FastAudio.Rate; if (hz == 0 || warmKeys == null) return;
            var l = new List<KeyTrigger.Slot>();
            foreach (var k in warmKeys)
            {
                string path = k.Raw != null && J.Bool(k.Raw, "soundEnabled", false) ? J.Str(k.Raw, "soundPath") : null;
                if (string.IsNullOrEmpty(path) || k.Names.Count == 0 || failed.Contains(path)) continue;
                float vol = SoundCut.Volume(k.Raw);
                var q = Fast(warmPreset, ShapeOf(path, vol, SoundCut.Start(k.Raw), SoundCut.End(k.Raw)), false);
                if (q == null) return; // 아직 덜 됐으면 화면 프레임에서 내요
                l.Add(new KeyTrigger.Slot { Names = k.Names, All = k.MatchAll, Path = path, Sound = q.D, Volume = Mathf.Clamp01(vol) });
            }
            FastAudio.Trigger.Set(l.ToArray(), hz);
        }

        void Update()
        {
            FastAudio.Master = AudioListener.volume;
            // 출력 장치가 바뀌어 주파수가 달라졌으면 다시 준비
            int hz = FastAudio.Rate;
            if (hz != 0 && hz != fastRate && warming == null && warmKeys != null && wanted.Count > 0) Warm(warmPreset, warmKeys);
        }

        /// <summary>처음 누를 때 늦거나 안 들리지 않게, 이 화면의 키 소리를 미리 준비해요 (한 프레임에 하나씩).</summary>
        public void Warm(Preset preset, IList<KeyElement> keys)
        {
            wanted.Clear(); warmPreset = preset; warmKeys = keys; FastAudio.Trigger.Set(null, 0);
            foreach (var k in keys)
            {
                string path = k.Raw != null && J.Bool(k.Raw, "soundEnabled", false) ? J.Str(k.Raw, "soundPath") : null;
                if (!string.IsNullOrEmpty(path)) wanted.Add(ShapeOf(path, SoundCut.Volume(k.Raw), SoundCut.Start(k.Raw), SoundCut.End(k.Raw)));
            }
            FastAudio.Device = Main.Settings.SoundDevice ?? "";
            FastAudio.Set(Main.Settings.FastSound && wanted.Count > 0);
            try
            {
                if (warming != null) StopCoroutine(warming);
                warming = wanted.Count > 0 || shaped.Count > 0 ? StartCoroutine(WarmUp(preset, new List<Shape>(wanted))) : null;
            }
            catch (Exception e) { warming = null; Main.Log("소리를 미리 준비하지 못했어요: " + e.Message); } // 누를 때 만들면 돼요
        }

        IEnumerator WarmUp(Preset preset, List<Shape> list)
        {
            foreach (var s in list)
            {
                yield return null;
                Clip(preset, s.Ref);
                for (float until = Time.unscaledTime + 10; loading.Contains(s.Ref) && Time.unscaledTime < until;) yield return null;
                if (!shaped.ContainsKey(s)) Shaped(preset, s);
            }
            // 빠른 출력이 켜지길 잠깐 기다렸다가 거기 맞는 모양으로도
            for (float until = Time.unscaledTime + 3; Main.Settings.FastSound && !Plat.Mac && list.Count > 0 && FastAudio.Rate == 0 && Time.unscaledTime < until;) yield return null;
            foreach (var s in list) { if (FastAudio.Rate == 0) break; Fast(preset, s, true); yield return null; }
            Arm();
            List<Shape> gone = null;
            foreach (var kv in fast) if (!wanted.Contains(kv.Key)) (gone = gone ?? new List<Shape>()).Add(kv.Key);
            if (gone != null) foreach (var s in gone) fast.Remove(s);
            // 안 쓰게 된 것은 지워요 (재생 중인 건 다음에)
            List<Shape> old = null;
            foreach (var kv in shaped) if (!wanted.Contains(kv.Key) && !InUse(kv.Value)) (old = old ?? new List<Shape>()).Add(kv.Key);
            if (old != null) foreach (var s in old) { AudioClip c = shaped[s], b; shaped.Remove(s); if (c != null && !(clips.TryGetValue(s.Ref, out b) && ReferenceEquals(b, c))) Destroy(c); }
            warming = null;
        }

        bool InUse(AudioClip c) { foreach (var v in voices) if (v.isPlaying && ReferenceEquals(v.clip, c)) return true; return false; }

        // ── 편집 창의 파형 ──
        public sealed class Wave { public float[] Lo, Hi; public float Ms; }
        readonly Dictionary<string, Wave> waves = new Dictionary<string, Wave>();

        public bool Failed(string reference) { return failed.Contains(reference); }

        /// <summary>파형 (아직 불러오는 중이거나 못 읽으면 null).</summary>
        public Wave WaveOf(Preset preset, string reference)
        {
            Wave w;
            if (waves.TryGetValue(reference, out w)) return w;
            var c = Clip(preset, reference);
            if (c == null) return null;
            var d = Samples(c);
            if (d == null) { failed.Add(reference); return null; }
            w = new Wave { Ms = c.samples * 1000f / c.frequency };
            SoundCut.Peaks(d, c.channels, 4096, out w.Lo, out w.Hi);
            return waves[reference] = w;
        }

        AudioSource shown; string shownRef; float shownFrom;
        AudioClip tryClip; // 영상에서 꺼낸 소리를 넣기 전에 들어 보는 부분

        /// <summary>아직 프리셋에 안 넣은 소리의 한 부분 들어 보기.</summary>
        public void PlayPart(short[] data, int channels, int rate, int at, int count, float fromMs, string tag)
        {
            StopShown();
            if (tryClip != null) Destroy(tryClip);
            var f = new float[count * channels];
            for (int i = 0, s = at * channels; i < f.Length; i++, s++) f[i] = data[s] / 32768f;
            tryClip = AudioClip.Create("part", count, channels, rate, false);
            tryClip.SetData(f, 0);
            var v = voices[nextVoice]; nextVoice = (nextVoice + 1) % voices.Length;
            v.Stop(); v.clip = tryClip; v.volume = 1; v.Play();
            shown = v; shownFast = 0; shownRef = tag; shownFrom = fromMs;
        }

        public void StopShown() { if (shownFast != 0) { FastAudio.Mixer.Stop(shownFast); shownFast = 0; } if (shown != null && shown.isPlaying) shown.Stop(); }

        /// <summary>마지막으로 튼 소리가 이것이면 지금 원본의 몇 ms를 지나는지, 아니면 -1.</summary>
        public float PlayingAt(string reference)
        {
            if (shownFast != 0 && shownRef == reference) { int p = FastAudio.Mixer.Position(shownFast); return p < 0 || fastRate == 0 ? -1 : shownFrom + p * 1000f / fastRate; }
            return shown != null && shownRef == reference && shown.isPlaying ? shownFrom + shown.time * 1000 : -1;
        }

        /// <summary>키를 눌렀을 때 (메인 스레드).</summary>
        public void OnKey(Preset preset, KeyElement k, int serial)
        {
            if (k == null || k.Raw == null || !J.Bool(k.Raw, "soundEnabled", false)) return;
            string path = J.Str(k.Raw, "soundPath");
            if (serial != lastSerial) { lastSerial = serial; played.Clear(); }
            if (path != null && !played.Add(path)) return; // 한 번 누른 것에 같은 소리가 겹쳐서 커지지 않게
            Play(preset, path, SoundCut.Volume(k.Raw), SoundCut.Start(k.Raw), SoundCut.End(k.Raw));
        }
        int lastSerial = -1; readonly HashSet<string> played = new HashSet<string>();

        public void Play(Preset preset, string reference, float volume, float start = 0, float end = 0)
        {
            if (preset == null || string.IsNullOrEmpty(reference)) return;
            var shape = ShapeOf(reference, volume, start, end);
            var quick = Fast(preset, shape, true);
            if (quick != null)
            {
                shownFast = FastAudio.Mixer.Play(quick.D, Mathf.Clamp01(volume) * AudioListener.volume);
                shown = null; shownRef = reference; shownFrom = start + quick.Lead;
                return;
            }
            var clip = Shaped(preset, shape);
            if (clip == null) return;
            var v = voices[nextVoice];
            nextVoice = (nextVoice + 1) % voices.Length;
            v.Stop();
            v.clip = clip;
            v.volume = Mathf.Clamp01(volume);
            v.Play();
            shown = v; shownFast = 0; shownRef = reference; shownFrom = start;
        }

        /// <summary>미리 불러 두기 (편집 화면에서 고른 직후 등).</summary>
        public AudioClip Clip(Preset preset, string reference)
        {
            AudioClip c;
            if (clips.TryGetValue(reference, out c)) return c;
            if (loading.Contains(reference) || failed.Contains(reference)) return null;
            var res = preset.ResolveSound(reference);
            if (res == null || res.Data == null) { failed.Add(reference); return null; }
            if (res.Extension == "wav" || IsWav(res.Data))
            {
                c = Wav(res.Data, res.Id);
                if (c == null) { failed.Add(reference); Main.Log("소리 파일을 읽지 못했어요: " + res.Id); return null; }
                clips[reference] = c;
                return c;
            }
            loading.Add(reference);
            StartCoroutine(LoadOther(reference, res));
            return null;
        }

        IEnumerator LoadOther(string reference, EmbeddedResource res)
        {
            AudioType type = res.Extension == "mp3" ? AudioType.MPEG : res.Extension == "ogg" ? AudioType.OGGVORBIS : AudioType.UNKNOWN;
            string dir = Path.Combine(Main.Mod.Path, "SoundCache");
            string path = Path.Combine(dir, Safe(res.Id) + "_" + res.Data.Length + "." + res.Extension);
            bool ok = true;
            try { Directory.CreateDirectory(dir); if (!File.Exists(path)) File.WriteAllBytes(path, res.Data); }
            catch (Exception e) { Main.Log("소리 캐시를 못 썼어요: " + e.Message); ok = false; }
            if (ok)
            {
                var req = UnityWebRequestMultimedia.GetAudioClip(Plat.FileUrl(path), type);
                yield return req.SendWebRequest();
                AudioClip clip = null;
                try { if (req.result == UnityWebRequest.Result.Success) clip = DownloadHandlerAudioClip.GetContent(req); }
                catch (Exception e) { Main.Log("소리를 읽지 못했어요: " + e.Message); }
                req.Dispose();
                if (clip != null) clips[reference] = clip; else failed.Add(reference);
            }
            else failed.Add(reference);
            loading.Remove(reference);
        }

        static bool IsWav(byte[] d) { return d.Length > 12 && d[0] == 'R' && d[1] == 'I' && d[2] == 'F' && d[3] == 'F' && d[8] == 'W' && d[9] == 'A'; }

        /// <summary>WAV (PCM 8/16/24/32, float 32) → AudioClip.</summary>
        static AudioClip Wav(byte[] d, string name)
        {
            int ch, rate; var data = WavFile.Read(d, out ch, out rate);
            if (data == null) return null;
            try
            {
                var clip = AudioClip.Create(name, data.Length / ch, ch, rate, false);
                clip.SetData(data, 0);
                return clip;
            }
            catch (Exception) { return null; }
        }

        static string Safe(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in s) sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_');
            return sb.ToString();
        }
    }
}
