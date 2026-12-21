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

        // ---- 설정 창("Set Up Skydive") ----
        // Skydive는 새로 뜰 때마다 입력창 대신 이 창을 띄운다(실측). 입력창·알약과는 다른 최상위 창이고, 모든 쪽에 PageScroll이 있다.
        // 이름이 아니라 요소 id로 보므로 표시 언어와 상관없다.

        public enum SetupPage { Moving, Unknown, Welcome, Sharing, Shortcut, Voice, Practice, Stopping, Ready }

        public enum SetupState { None, Showing, Unreadable }

        /// <summary>
        /// 설정 창을 찾는다. 쪽 영역(PageScroll)과 다음·뒤로 단추(Next/Back) 가운데 하나가 있고 입력창·알약은 없는 창이다.
        /// 창 하나라도 읽지 못했으면 "없음"이라고 하지 않고 Unreadable을 돌려준다(없다고 믿고 보내면 안 되므로).
        /// </summary>
        public static SetupState Setup(ICollection<int> pids, out IntPtr handle)
        {
            handle = IntPtr.Zero;
            bool unreadable = false;
            foreach (var w in Native.WindowsOf(pids))
            {
                if (!w.Visible || w.Class != "WinUIDesktopWin32WindowClass") continue;
                try
                {
                    var root = AutomationElement.FromHandle(w.Handle);
                    if (In(root, "PageScroll") == null) continue;
                    if (In(root, "Next") == null && In(root, "Back") == null) continue;
                    if (In(root, IdEditor) != null || In(root, IdRest) != null) continue;
                    handle = w.Handle;
                    return SetupState.Showing;
                }
                catch (ElementNotAvailableException) { unreadable |= Native.IsWindowVisible(w.Handle); }
                catch (System.Runtime.InteropServices.COMException) { unreadable = true; }
                catch (UnauthorizedAccessException) { unreadable = true; }
                catch (ArgumentException) { unreadable |= Native.IsWindowVisible(w.Handle); }
                catch (InvalidOperationException) { unreadable = true; }
            }
            return unreadable ? SetupState.Unreadable : SetupState.None;
        }

        /// <summary>못 읽은 경우 잠깐 다시 본다. 그래도 못 읽으면 Unreadable.</summary>
        public static SetupState Setup(ICollection<int> pids)
        {
            IntPtr h;
            SetupState st = SetupState.None;
            for (int i = 0; i < 4; i++)
            {
                st = Setup(pids, out h);
                if (st != SetupState.Unreadable) return st;
                Thread.Sleep(250);
            }
            return st;
        }

        public const string UnreadableMessage = "Could not read Skydive's windows to make sure its setup window is not open. Try again. Nothing was sent.";

        static AutomationElement In(AutomationElement root, string automationId)
        {
            return root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, automationId));
        }

        /// <summary>설정 창이 지금 어느 쪽인지. 아는 쪽의 요소 조합과 정확히 맞을 때만 그 쪽으로 본다. 읽는 중 오류는 Moving(넘어가는 중).</summary>
        static SetupPage PageOf(IntPtr h, out AutomationElement root)
        {
            root = null;
            try
            {
                root = AutomationElement.FromHandle(h);
                if (In(root, "PageScroll") == null) return SetupPage.Moving;
                AutomationElement nextEl = In(root, "Next");
                bool next = nextEl != null, back = In(root, "Back") != null, heading = In(root, "Heading") != null, message = In(root, "Message") != null;
                string label = next && nextEl.Current.ControlType == ControlType.Button ? Name(nextEl).Trim() : null;   // 단추가 아니면 null
                bool shortcut = In(root, "ShortcutHeading") != null, voice = In(root, "VoiceInstruction") != null;
                bool practice = In(root, "Suggestion") != null && In(root, "Phrase") != null;
                bool stopping = In(root, "StopInstruction") != null;
                bool sharing = In(root, "CaptureStatus") != null && In(root, "Sharing") != null;
                int marks = (shortcut ? 1 : 0) + (voice ? 1 : 0) + (practice ? 1 : 0) + (stopping ? 1 : 0) + (sharing ? 1 : 0);
                if (marks > 1) return SetupPage.Moving;            // 두 쪽의 요소가 함께 보인다: 넘어가는 중
                if (shortcut) return !next && back ? SetupPage.Shortcut : SetupPage.Unknown;
                // 다음 단추의 글까지 조사한 것과 같아야 그 쪽으로 본다(표시 언어가 다르거나 앱이 바뀌었으면 Unknown → 멈춤).
                if (voice) return back && label == "Continue without voice" ? SetupPage.Voice : SetupPage.Unknown;
                if (practice) return back && label == "Skip" ? SetupPage.Practice : SetupPage.Unknown;
                if (stopping) return back && heading && label == "Continue" ? SetupPage.Stopping : SetupPage.Unknown;
                if (sharing) return back && heading && label == "Continue" ? SetupPage.Sharing : SetupPage.Unknown;
                if (heading && !back && message && label == "Continue") return SetupPage.Welcome;
                if (heading && back && !message && label == "Done") return SetupPage.Ready;
                return SetupPage.Unknown;
            }
            catch (ElementNotAvailableException) { return SetupPage.Moving; }
            catch (System.Runtime.InteropServices.COMException) { return SetupPage.Moving; }
            catch (InvalidOperationException) { return SetupPage.Moving; }
            catch (ArgumentException) { return SetupPage.Moving; }
        }

        /// <summary>같은 쪽이 두 번 이어서 읽힐 때까지 기다린다(쪽 넘김 애니메이션 중에는 요소가 섞여 보인다).</summary>
        static SetupPage SettledPage(IntPtr h, Stopwatch sw, long budgetMs, out AutomationElement root)
        {
            root = null;
            SetupPage prev = SetupPage.Moving;
            int unknown = 0;
            while (sw.ElapsedMilliseconds < budgetMs && Native.IsWindowVisible(h))
            {
                SetupPage p = PageOf(h, out root);
                if (p == SetupPage.Unknown) { if (++unknown >= 6) return p; }      // 2초쯤 계속 모르는 쪽이면 정말 모르는 쪽이다
                else if (p != SetupPage.Moving && p == prev) return p;
                prev = p;
                Nap(sw, budgetMs, 350);
            }
            return SetupPage.Moving;
        }

        /// <summary>그 id를 가진 요소의 글. 요소가 (그 사이 사라져) 없으면 빈 글.</summary>
        static string TextOf(AutomationElement root, string automationId)
        {
            AutomationElement e = root == null ? null : In(root, automationId);
            return e == null ? "" : Name(e).Trim();
        }

        static void Nap(Stopwatch sw, long budgetMs, int ms)
        {
            long left = budgetMs - sw.ElapsedMilliseconds;
            if (left > 0) Thread.Sleep((int)Math.Min(ms, left));
        }

        static bool hotkeyPressed;   // 한 번의 실행(프로세스)에서 단축키는 한 번만 누른다

        public const string SetupMessage = "Skydive is showing its setup window (\"Set Up Skydive\"); it does this every time it is started. Finish the setup in Skydive yourself, or send again with --finish-setup to let this tool click through it. Nothing was sent.";
        const string ShortcutText = "Press Ctrl + Shift + Space to start Skydive";
        const string ByHand = " Finish the setup in Skydive yourself, then send again. Nothing was sent.";

        /// <summary>
        /// 설정 창을 끝까지 넘긴다(--finish-setup을 준 경우에만 부른다). 아는 쪽에서 아는 동작만 한다:
        /// 그 쪽의 다음 단추(Next)를 한 번 누르거나, 단축키 안내 쪽에서 Ctrl+Shift+Space를 한 번 누른다.
        /// 누른 뒤에는 쪽이 실제로 바뀔 때까지 기다리고, 안 바뀌면 다시 누르지 않고 멈춘다. 같은 쪽을 두 번 다루지 않는다.
        /// 마이크·연습 과제 단추는 누르지 않는다. 모르는 쪽, 고르는 것(체크박스·선택 단추·목록)이 있는 쪽에서는 멈춘다.
        /// 창이 실제로 닫힌 것(핸들이 더는 안 보임)만 끝난 것으로 본다.
        /// </summary>
        public static bool FinishSetup(Func<int[]> pids, long budgetMs, out string why)
        {
            why = null;
            var sw = Stopwatch.StartNew();
            IntPtr h;
            SetupState st = Setup(pids(), out h);
            if (st == SetupState.Unreadable) { why = UnreadableMessage; return false; }
            if (st == SetupState.None) return true;
            var done = new HashSet<SetupPage>();
            var choice = new OrCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.RadioButton),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ComboBox));
            while (true)
            {
                if (Closed(h)) return true;
                if (sw.ElapsedMilliseconds >= budgetMs) { why = "Skydive's setup window could not be finished in time." + ByHand; return false; }
                AutomationElement root;
                SetupPage page = SettledPage(h, sw, budgetMs, out root);
                if (page == SetupPage.Moving) continue;                      // 닫혔거나 시간이 다 됐다: 위에서 가린다

                // ---- 누르기 전: 여기서 나는 오류는 아직 아무것도 누르지 않은 것이므로 다시 읽어도 된다 ----
                AutomationElement next = null;
                try
                {
                    if (page == SetupPage.Unknown || root.FindFirst(TreeScope.Descendants, choice) != null)
                    { why = "Skydive's setup window is showing a page this tool does not know, or one that asks for a choice." + ByHand; return false; }
                    if (done.Contains(page))
                    { why = "Skydive's setup window came back to a page that was already handled (" + page + ")." + ByHand; return false; }

                    if (page == SetupPage.Shortcut)
                    {
                        if (hotkeyPressed)
                        { why = "Skydive's setup is waiting for its shortcut again." + ByHand; return false; }
                        string text = TextOf(root, "ShortcutHeading");
                        if (text != ShortcutText)
                        { why = "Skydive's setup is waiting for a shortcut this tool will not press (\"" + text + "\"). Press it yourself to continue." + ByHand; return false; }
                        // 이 쪽에서는 입력창이 아직 열려 있지 않아야 한다(열려 있으면 단축키가 그것을 닫을 수 있다).
                        int[] p = pids();
                        if (Find(p, IdEditor) != null || Find(p, IdRest) != null || Find(p, IdStop) != null)
                        { why = "Skydive's setup is waiting for its shortcut while the composer is already open." + ByHand; return false; }
                        // 단축키는 온 시스템에 들어가는 키 입력이다. 설정 창을 맨 앞에 두고 보내, 혹시 Skydive가 받지 않더라도 다른 프로그램에 들어가지 않게 한다.
                        if (!Native.BringToFront(h))
                        {
                            // 그래도 안 되면 그 창 안의 단추에 포커스를 준다(입력창에 포커스를 줄 때와 같은 방법).
                            AutomationElement back = In(root, "Back");
                            if (back != null) { try { back.SetFocus(); } catch (InvalidOperationException) { } }
                            for (int i = 0; i < 10 && Native.GetForegroundWindow() != h; i++) Thread.Sleep(100);
                        }
                        AutomationElement again;
                        if (Native.GetForegroundWindow() != h || !Native.IsWindowVisible(h) || PageOf(h, out again) != SetupPage.Shortcut)
                        { why = "Skydive's setup is waiting for Ctrl+Shift+Space, and its window could not be brought to the front to press it safely. Press it yourself to continue." + ByHand; return false; }
                        // 맨 앞으로 가져오는 사이에 달라진 것이 없는지, 누르기 바로 전에 전부 다시 본다.
                        p = pids();
                        if (TextOf(again, "ShortcutHeading") != ShortcutText || again.FindFirst(TreeScope.Descendants, choice) != null
                            || Find(p, IdEditor) != null || Find(p, IdRest) != null || Find(p, IdStop) != null)
                        { why = "Skydive's setup changed while this tool was about to press its shortcut." + ByHand; return false; }
                    }
                    else
                    {
                        // 누르기 직전에 같은 쪽인지, 고르는 것이 생기지 않았는지 한 번 더 본다.
                        AutomationElement again;
                        if (PageOf(h, out again) != page) continue;
                        if (again.FindFirst(TreeScope.Descendants, choice) != null) continue;
                        next = In(again, "Next");
                        if (next == null || !next.Current.IsEnabled) { Nap(sw, budgetMs, 300); continue; }
                    }
                }
                catch (ElementNotAvailableException) { continue; }
                catch (System.Runtime.InteropServices.COMException) { continue; }
                catch (InvalidOperationException) { continue; }

                // ---- 누른다. 여기부터는 결과가 불확실해도 같은 쪽에서 다시 누르지 않는다 ----
                done.Add(page);
                if (page == SetupPage.Shortcut)
                {
                    hotkeyPressed = true;
                    if (Native.PressCtrlShiftSpace() != 6)
                    { why = "Could not press Ctrl+Shift+Space for Skydive's setup." + ByHand; return false; }
                }
                else
                {
                    try { Invoke(next); }
                    catch (ElementNotAvailableException) { }          // 눌렸는지 알 수 없다: 아래에서 쪽이 바뀌는지만 본다
                    catch (System.Runtime.InteropServices.COMException) { }
                    catch (InvalidOperationException) { }
                }

                // 쪽이 실제로 바뀔 때까지 기다린다. 안 바뀌면 다시 누르지 않고 멈춘다.
                var turn = Stopwatch.StartNew();
                bool moved = false;
                while (turn.ElapsedMilliseconds < 10000 && sw.ElapsedMilliseconds < budgetMs)
                {
                    Nap(sw, budgetMs, 300);
                    if (!Native.IsWindowVisible(h)) { moved = true; break; }
                    AutomationElement r2;
                    SetupPage now = PageOf(h, out r2);
                    if (now != page && now != SetupPage.Moving) { moved = true; break; }
                }
                if (!moved) { why = "Skydive's setup window did not respond on its " + page + " page." + ByHand; return false; }
            }
        }

        /// <summary>창이 정말 닫혔는지: 1초 가까이 계속 안 보여야 한다.</summary>
        static bool Closed(IntPtr h)
        {
            for (int i = 0; i < 3; i++)
            {
                if (Native.IsWindowVisible(h)) return false;
                Thread.Sleep(300);
            }
            return true;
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
