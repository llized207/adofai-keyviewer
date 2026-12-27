// ADOFAI KeyViewer (얼불춤 UMM 모드) - Copyright (C) 2026 라이즈 llized
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using UnityEngine;

namespace DMNoteKeyViewer
{
    /// <summary>
    /// 게임 재시작. 어느 단계가 안 끝나도 게임이 멈춘 채로 남지 않게 한 단계씩, 오래 걸릴 수 있는 건 다른 스레드에서 해요.
    /// 1) 도우미 켜기 (다른 스레드) → 저장 → 2) 도우미가 정말 켜졌는지 확인. 안 켜지면 다른 방식으로 한 번 더, 그래도 안 되면 끄지 않고 알려요
    /// 3) 캠·마이크 끄고 종료. 종료가 안 끝나면 정해 둔 시간 뒤에 스스로 끝내요.
    /// 단계마다 restart-game.log에 시각을 남겨요 (멈추면 어디서 멈췄는지 알 수 있게). 도우미 쪽 기록은 restart.log.
    /// </summary>
    public static class Restarter
    {
        // 꺼지는 동안 UMM이 모든 모드의 설정을 저장해요. 그 도중에 끊으면 설정 파일이 깨지니 너무 짧으면 안 돼요.
        const int QuitWaitMs = 12000;

        public static bool Running { get; private set; }

        /// <summary>
        /// 도우미 (PowerShell). 큰따옴표를 쓰면 안 돼요 (명령줄에 큰따옴표로 감싸 넘겨요).
        /// UMM을 켜 주는 doorstop은 DOORSTOP_INITIALIZED 환경 변수가 이미 있으면 아무것도 안 해요 (UMM과 모든 모드가 안 켜져요).
        /// 이 값은 자식 프로세스로 이어져서 지우고 띄워요. Steam이 이 값을 물려받은 채 떠 있으면 Steam으로 켠 게임도 똑같아지니,
        /// Steam을 거치지 않고 게임 exe를 바로 켜요 (Steam이 준 SteamAppId 등은 그대로 이어져요). 안 켜지면 Steam으로.
        /// ADKV_GO 폴더를 먼저 만든 쪽만 게임을 켜요 (도우미가 둘이 돼도 게임은 하나만).
        /// </summary>
        public const string PowerShell =
            "$ErrorActionPreference = 'SilentlyContinue'; " +
            "$id = [int]$env:ADKV_PID; $exe = $env:ADKV_EXE; $a = $env:ADKV_ARGS; $log = $env:ADKV_LOG; $umm = $env:ADKV_UMM; $go = $env:ADKV_GO; " +
            "function Say($t) { Add-Content -LiteralPath $log -Encoding UTF8 -Value ((Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + ' ' + $t) }; " +
            "Set-Content -LiteralPath $log -Encoding UTF8 -Value ((Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + ' restart'); " +
            "Get-ChildItem Env: | Where-Object { $_.Name -like 'DOORSTOP*' -or $_.Name -like 'ADKV_*' } | ForEach-Object { Remove-Item ('Env:' + $_.Name) }; " +
            "$p = Get-Process -Id $id; " +
            "if ($p) { if (-not $p.WaitForExit(45000)) { if (Test-Path -LiteralPath $go) { Say 'cancelled'; exit }; Say 'force stop'; Stop-Process -Id $id -Force; $p.WaitForExit(5000) | Out-Null } }; " +
            "Start-Sleep -Milliseconds 1000; $from = Get-Date; $ok = $false; " +
            "if (-not (New-Item -ItemType Directory -Path $go) -and (Test-Path -LiteralPath $go)) { Say 'cancelled or another helper'; exit }; " +
            "if ($exe) { " +
                "$name = [IO.Path]::GetFileNameWithoutExtension($exe); $ok = [bool](Get-Process -Name $name); " +
                "if ($ok) { Say 'already running' } else { " +
                "$o = @{ FilePath = $exe; WorkingDirectory = (Split-Path -Parent $exe) }; if ($a) { $o.ArgumentList = $a }; " +
                "Start-Process @o; " +
                "for ($i = 0; $i -lt 8; $i++) { Start-Sleep -Seconds 1; $ok = [bool](Get-Process -Name $name) }; " +
                "Say ('direct start: ' + $ok + ', steam id: ' + [bool]$env:SteamAppId) } }; " +
            "if (-not $ok) { Say 'start with Steam'; Start-Process 'steam://rungameid/977950' }; " +
            "for ($i = 0; $i -lt 60; $i++) { $f = Get-Item -LiteralPath $umm; if ($f -and $f.LastWriteTime -gt $from) { break }; Start-Sleep -Seconds 1 }; " +
            "Remove-Item -LiteralPath $go -Recurse -Force; " +
            "Say ('UMM started: ' + ($i -lt 60))";

        /// <summary>PowerShell이 안 켜질 때 쓰는 도우미 (cmd). 게임이 꺼지길 기다렸다가 exe를 바로 켜요.</summary>
        public const string Cmd =
            "echo restart (cmd)>\"%ADKV_LOG%\"" +
            "& (for /l %i in (1,1,45) do @(tasklist /nh /fi \"PID eq %ADKV_PID%\" 2>nul | find \" %ADKV_PID% \" >nul && ping -n 2 127.0.0.1 >nul))" +
            "& (if not exist \"%ADKV_GO%\" taskkill /f /fi \"PID eq %ADKV_PID%\" /fi \"IMAGENAME eq %ADKV_NAME%\" >nul 2>nul)" +
            "& ping -n 2 127.0.0.1 >nul" +
            "& mkdir \"%ADKV_GO%\" 2>nul && (start \"\" /d \"%ADKV_DIR%\" \"%ADKV_EXE%\" %ADKV_ARGS%" +
            "& echo started>>\"%ADKV_LOG%\"& ping -n 20 127.0.0.1 >nul& rmdir \"%ADKV_GO%\")";

        static string steps; static volatile bool startFailed;
        static void Step(string s)
        {
            try { File.AppendAllText(steps, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + s + Environment.NewLine); } catch (Exception) { }
        }

        static bool Try(string name, Action a)
        {
            try { a(); Step(name); return true; }
            catch (Exception e)
            {
                var w = e as System.ComponentModel.Win32Exception; // (글에 명령줄이 통째로 들어 있어서 번호만)
                string m = w != null ? "error " + w.NativeErrorCode : e.GetType().Name + ": " + e.Message;
                Step(name + " failed: " + m); Main.Log("재시작 (" + name + ") 오류: " + m);
                return false;
            }
        }

        /// <summary>여러 번 눌러도 한 번만. 못 켜면 failed (그때는 게임을 끄지 않아요).</summary>
        public static void Go(Action failed)
        {
            if (Running) return;
            var host = UpdatePrompt.Instance; if (host == null) { failed(); return; }
            Running = true;
            try { host.StartCoroutine(Flow(failed)); }
            catch (Exception e) { Running = false; Main.Log("재시작을 시작하지 못했어요: " + e.Message); failed(); }
        }

        static IEnumerator Flow(Action failed)
        {
            string dir = Main.Mod.Path, log = Path.Combine(dir, "restart.log"), exe = "";
            steps = Path.Combine(dir, "restart-game.log");
            try { File.Delete(steps); } catch (Exception) { }
            Step("click v" + Main.Mod.Info.Version);
            yield return null; yield return null; // "재시작하는 중" 창이 먼저 보이게

            int pid = 0;
            Try("read process", () =>
            {
                var me = Process.GetCurrentProcess(); pid = me.Id;
                if (Plat.Mac) return;
                // UMM이 알려 주는 경로부터 (MainModule은 게임에 붙은 dll을 전부 훑어서 느리거나 막힐 수 있어요)
                try { exe = Environment.GetEnvironmentVariable("DOORSTOP_PROCESS_PATH") ?? ""; } catch (Exception) { }
                if (!File.Exists(exe)) try { exe = me.MainModule.FileName; } catch (Exception) { }
                if (!File.Exists(exe)) exe = "";
            });
            var env = new Dictionary<string, string>
            {
                { "ADKV_PID", pid.ToString() }, { "ADKV_EXE", exe }, { "ADKV_ARGS", LaunchArgs() }, { "ADKV_LOG", log },
                { "ADKV_DIR", exe.Length > 0 ? Path.GetDirectoryName(exe) : "" }, { "ADKV_NAME", exe.Length > 0 ? Path.GetFileName(exe) : "" },
                { "ADKV_GO", Path.Combine(dir, "restart-" + pid + ".go") }, { "ADKV_UMM", Path.Combine(Application.dataPath, "Managed/UnityModManager/Log.txt") },
            };
            Try("clean", () => { File.Delete(log); foreach (var d in Directory.GetDirectories(dir, "restart-*.go")) Directory.Delete(d, true); });

            // 도우미부터 켜 두고 (다른 스레드), 그동안 저장해요
            if (pid > 0) Launch(Plat.Mac ? 2 : 0, env);
            var ov = Overlay.Instance; float until = Time.realtimeSinceStartup + 10;
            // 저장 중인 게 있으면 끝날 때까지 (프레임을 넘기면서 기다려서 디스크가 느려도 게임이 안 멈춰요)
            while (ov != null && ov.Writing && Time.realtimeSinceStartup < until) yield return null;
            if (ov != null && ov.Writing) Step("disk is still writing, skip saving");
            else if (ov != null)
            {
                Try("save edits", () => EditorWindow.SaveNow(true));
                until = Time.realtimeSinceStartup + 15;
                while (ov.Writing && Time.realtimeSinceStartup < until) yield return null;
                if (ov.Writing) Step("saving takes too long");
                else
                {
                    Try("save counts", ov.FlushCounts);
                    until = Time.realtimeSinceStartup + 3;
                    while (ov.Writing && Time.realtimeSinceStartup < until) yield return null;
                }
            }
            Try("save settings", Main.SaveSettings);

            // 도우미가 정말 켜졌는지 (켜지면 restart.log를 바로 써요)
            until = Time.realtimeSinceStartup + 10;
            while (pid > 0 && !startFailed && !File.Exists(log) && Time.realtimeSinceStartup < until) yield return null;
            if (pid > 0 && !File.Exists(log) && !Plat.Mac && exe.Length > 0)
            {
                Step("helper did not answer, try cmd");
                Launch(1, env);
                until = Time.realtimeSinceStartup + 6;
                while (!startFailed && !File.Exists(log) && Time.realtimeSinceStartup < until) yield return null;
            }
            if (!File.Exists(log))
            {
                // 다시 켜 줄 도우미가 없으면 끄지 않아요. 뒤늦게 켜지더라도 게임을 끄거나 둘로 만들지 않게 막아 둬요
                Try("no helper", () => Directory.CreateDirectory(env["ADKV_GO"]));
                Main.Log("재시작 도우미가 켜지지 않았어요 (restart-game.log)");
                Running = false;
                failed();
                yield break;
            }
            Step("helper ready");

            // 여기서부터는 멈춰도 스스로 끝나요
            new Thread(() => { Thread.Sleep(QuitWaitMs); Step("quit took too long, stop now"); Process.GetCurrentProcess().Kill(); }) { IsBackground = true, Name = "DMNoteKeyViewer.Restart" }.Start();
            Try("stop cam and mic", () => { CamManager.StopAll(); Voice.Stop(); });
            bool unsaved = false; Try("check level", () => unsaved = Updater.HasUnsavedLevel());
            if (unsaved)
            {
                // 게임이 "저장 안 한 레벨" 때문에 종료를 막으니 바로 끝내요
                Step("unsaved level, stop now");
                try { Process.GetCurrentProcess().Kill(); } catch (Exception) { }
            }
            Step("quit");
            Application.Quit();
        }

        /// <summary>kind: 0 PowerShell, 1 cmd, 2 맥. 프로세스 켜기가 백신 검사 등으로 오래 걸려도 게임은 안 멈춰요.</summary>
        static void Launch(int kind, Dictionary<string, string> env)
        {
            string name = kind == 0 ? "PowerShell" : kind == 1 ? "cmd" : "sh";
            startFailed = false;
            new Thread(() => startFailed = !Try("start " + name, () =>
            {
                if (kind == 2) { MacShell.Restart(int.Parse(env["ADKV_PID"]), env["ADKV_LOG"]); return; }
                var psi = Info(kind == 0, env);
                using (var p = Process.Start(psi)) Step(name + " pid " + (p != null ? p.Id : 0));
            })) { IsBackground = true, Name = "DMNoteKeyViewer.Restart." + name }.Start();
        }

        public static ProcessStartInfo Info(bool powerShell, Dictionary<string, string> env)
        {
            var psi = powerShell ? new ProcessStartInfo("powershell.exe", "-NoProfile -WindowStyle Hidden -Command \"" + PowerShell + "\"") : new ProcessStartInfo("cmd.exe", "/d /s /c \"" + Cmd + "\"");
            psi.UseShellExecute = false; psi.CreateNoWindow = true;
            var drop = new List<string>();
            foreach (DictionaryEntry kv in psi.EnvironmentVariables)
                if (((string)kv.Key).StartsWith("DOORSTOP", StringComparison.OrdinalIgnoreCase)) drop.Add((string)kv.Key);
            foreach (var k in drop) psi.EnvironmentVariables.Remove(k);
            // 경로에 따옴표·한글이 있어도 되게 명령 글이 아니라 환경 변수로 넘겨요
            foreach (var kv in env) psi.EnvironmentVariables[kv.Key] = kv.Value;
            return psi;
        }

        /// <summary>게임을 켤 때 받은 실행 옵션 (Steam 시작 옵션)을 그대로 다시 넘겨요.</summary>
        static string LaunchArgs()
        {
            var sb = new System.Text.StringBuilder();
            var args = Environment.GetCommandLineArgs();
            for (int i = 1; i < args.Length; i++)
            {
                if (args[i].IndexOf('"') >= 0) continue;
                if (sb.Length > 0) sb.Append(' ');
                bool q = args[i].Length == 0 || args[i].IndexOf(' ') >= 0;
                sb.Append(q ? "\"" + args[i].TrimEnd('\\') + "\"" : args[i]);
            }
            return sb.ToString();
        }
    }
}
