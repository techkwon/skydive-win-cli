using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SkydiveWinCli
{
    /// <summary>--check: 작업을 보내지 않고 이 PC에서 Skydive를 다룰 수 있는지 알려 준다.</summary>
    internal static class Checker
    {
        public static Program.Outcome Run(Options o, bool elevated)
        {
            string home = string.IsNullOrEmpty(o.Home) ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) : o.Home;
            bool installed = Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages", "OpenAI.Codex_2p2nqsd0c76g0"));
            int[] pids = Ui.SkydivePids();
            bool running = pids.Length > 0;
            string db = TaskStore.FindDatabase(home);
            long lastTask = TaskStore.MaxTaskId(db);
            string[] ocr = Overlay.EngineLanguages();

            // 입력창 상태는 관리자 권한에서만 보인다.
            string composer = "unknown";
            bool? busy = null;
            if (elevated && running)
            {
                busy = Ui.Find(pids, Ui.IdStop) != null;
                // 설정 창이 떠 있으면 입력창이 함께 보이더라도 보낼 수 없는 상태다.
                Ui.SetupState setup = Ui.Setup(pids);
                if (setup == Ui.SetupState.Showing) composer = "setup";
                else if (setup == Ui.SetupState.Unreadable) composer = "unknown";
                else if (Ui.Find(pids, Ui.IdEditor) != null) composer = "open";
                else if (Ui.Find(pids, Ui.IdRest) != null) composer = "collapsed";
                else composer = "hidden";
            }

            var problems = new List<string>();
            if (!installed) problems.Add("The ChatGPT app package (OpenAI.Codex) was not found for this user.");
            if (!running) problems.Add("Skydive is not running. It will be started from its Start menu entry when a task is sent; a freshly started Skydive first shows its setup window; finish it yourself or send with --finish-setup.");
            if (composer == "setup") problems.Add("Skydive is showing its setup window (\"Set Up Skydive\"). Finish it in Skydive before sending a task, or send with --finish-setup.");
            if (db == null || lastTask < 0) problems.Add("The Skydive task store was not found, so title replies are unavailable. With --panel a finished task is then reported as unconfirmed.");
            if (ocr.Length == 0) problems.Add("No Windows OCR language is installed; --panel cannot read answers (title replies do not need OCR).");
            bool uacFree = Broker.Ready;
            if (Broker.Installed && !uacFree) problems.Add("A UAC-free helper is installed, but it is a different build from this program. Run --setup again to use it.");
            if (!elevated && !uacFree) problems.Add("Not elevated: sending a task will ask for administrator rights (UAC). Run --setup once to avoid the prompt.");

            bool ok = installed && ((db != null && lastTask >= 0) || ocr.Length > 0);
            var outcome = new Program.Outcome { ExitCode = ok ? ExitCodes.Ok : ExitCodes.Unavailable };
            if (o.Envelope)
            {
                var sb = new StringBuilder("{");
                sb.Append("\"ok\":").Append(ok ? "true" : "false");
                sb.Append(",\"version\":").Append(Json.Quote(Program.VersionString()));
                sb.Append(",\"elevated\":").Append(elevated ? "true" : "false");
                sb.Append(",\"uac_free\":").Append(uacFree ? "true" : "false");
                sb.Append(",\"app_installed\":").Append(installed ? "true" : "false");
                sb.Append(",\"skydive_running\":").Append(running ? "true" : "false");
                sb.Append(",\"composer\":").Append(Json.Quote(composer));
                sb.Append(",\"busy\":").Append(busy == null ? "null" : (busy.Value ? "true" : "false"));
                sb.Append(",\"task_store\":").Append(db != null && lastTask >= 0 ? "true" : "false");
                sb.Append(",\"last_task_id\":").Append(lastTask < 0 ? "null" : lastTask.ToString());
                sb.Append(",\"preferred_mode\":").Append(Json.Quote(db != null && lastTask >= 0 ? "title" : "panel"));
                sb.Append(",\"ocr_languages\":").Append(Json.Array(ocr));
                sb.Append(",\"notes\":").Append(Json.Array(problems));
                sb.Append("}\n");
                outcome.Out = sb.ToString();
            }
            else
            {
                var sb = new StringBuilder();
                sb.AppendLine(Program.VersionString());
                sb.AppendLine("ok:              " + (ok ? "yes" : "no"));
                sb.AppendLine("elevated:        " + (elevated ? "yes" : "no"));
                sb.AppendLine("uac-free setup:  " + (uacFree ? "yes" : "no"));
                sb.AppendLine("app installed:   " + (installed ? "yes" : "no"));
                sb.AppendLine("skydive running: " + (running ? "yes" : "no"));
                sb.AppendLine("composer:        " + composer + (busy == true ? " (busy)" : ""));
                sb.AppendLine("task store:      " + (db != null && lastTask >= 0 ? "found, last task id " + lastTask : "not found"));
                sb.AppendLine("ocr languages:   " + (ocr.Length == 0 ? "none" : string.Join(", ", ocr)));
                foreach (string p in problems) sb.AppendLine("note: " + p);
                outcome.Out = sb.ToString().Replace("\r\n", "\n");
            }
            return outcome;
        }
    }
}
