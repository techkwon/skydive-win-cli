using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows.Automation;

namespace SkydiveWinCli
{
    /// <summary>Skydive 창의 UI 자동화 요소 찾기. 관리자 권한(High)에서만 속이 보인다.</summary>
    internal static class Ui
    {
        public const string AppUserModelId = "OpenAI.Codex_2p2nqsd0c76g0!Skydive";
        public const string IdEditor = "TaskText";   // 펼친 입력창
        public const string IdRest = "Rest";         // 접힌 알약 버튼
        public const string IdStop = "Stop";         // 작업 중에만 있는 멈춤 버튼
        public const string IdSavedDraft = "SavedDraft";

        public static int[] SkydivePids()
        {
            var procs = Process.GetProcessesByName("Skydive");
            try { return procs.Select(p => p.Id).ToArray(); }
            finally { foreach (var p in procs) p.Dispose(); }
        }

        public static AutomationElement Find(ICollection<int> pids, string automationId)
        {
            var cond = new PropertyCondition(AutomationElement.AutomationIdProperty, automationId);
            foreach (var w in Native.WindowsOf(pids))
            {
                if (!w.Visible || w.Class != "WinUIDesktopWin32WindowClass") continue;
                try
                {
                    var root = AutomationElement.FromHandle(w.Handle);
                    var found = root.FindFirst(TreeScope.Descendants, cond);
                    if (found != null) return found;
                }
                catch (ElementNotAvailableException) { }
                catch (System.Runtime.InteropServices.COMException) { }
                catch (UnauthorizedAccessException) { }
                catch (ArgumentException) { }
            }
            return null;
        }

        public static AutomationElement WaitFor(Func<int[]> pids, string automationId, int timeoutMs)
        {
            var sw = Stopwatch.StartNew();
            while (true)
            {
                var e = Find(pids(), automationId);
                if (e != null || sw.ElapsedMilliseconds >= timeoutMs) return e;
                Thread.Sleep(150);
            }
        }

        public static string Name(AutomationElement e)
        {
            try { return e.Current.Name ?? ""; } catch (ElementNotAvailableException) { return ""; }
        }

        public static string Value(AutomationElement e)
        {
            return ((ValuePattern)e.GetCurrentPattern(ValuePattern.Pattern)).Current.Value ?? "";
        }

        public static void SetValue(AutomationElement e, string text)
        {
            ((ValuePattern)e.GetCurrentPattern(ValuePattern.Pattern)).SetValue(text);
        }

        public static void Invoke(AutomationElement e)
        {
            ((InvokePattern)e.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        }

        /// <summary>키보드 포커스가 Skydive 입력창에 있는지.</summary>
        public static bool EditorHasFocus(ICollection<int> pids)
        {
            try
            {
                var f = AutomationElement.FocusedElement;
                return f != null && pids.Contains(f.Current.ProcessId) && f.Current.AutomationId == IdEditor;
            }
            catch (ElementNotAvailableException) { return false; }
            catch (System.Runtime.InteropServices.COMException) { return false; }
        }

        /// <summary>시작 메뉴의 Skydive 항목을 연다(ChatGPT 앱이 꺼져 있으면 앱도 같이 뜬다).</summary>
        public static void Launch()
        {
            using (Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "shell:AppsFolder\\" + AppUserModelId) { UseShellExecute = false })) { }
        }
    }
}
