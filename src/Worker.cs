using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows.Automation;

namespace SkydiveWinCli
{
    internal sealed class Options
    {
        public string Prompt;
        public int TimeoutSec = 180;
        public string Format = "text";   // 답의 꼴: text | lines | json
        public bool Envelope;            // --json: 상태 봉투로 감싼다
        public bool Panel;               // --panel: 제목 답 대신 화면 말풍선을 글자 인식으로 읽는다
        public bool Check, Stop, NoLaunch, KeepOpen, FinishSetup, Help, Version;
        public bool Setup, RemoveSetup;  // UAC 없이 쓰게 해 주는 중개 도우미 설치·제거
        public bool Broker;              // 내부용: 예약 작업이 띄운 중개 도우미로 돈다
        public string RelayPipe;         // 내부용: 관리자 권한 도우미가 결과를 돌려줄 파이프 이름
        public string Home;              // 내부용: 처음 실행한 사용자의 홈 폴더
        public string DumpDir;           // 조사용: 글자 인식에 넘긴 그림과 낱말 상자를 이 폴더에 남긴다
        public string OcrImage;          // 조사용: 이 그림 파일을 덧씌움 창 캡처처럼 읽어 본다
    }

    /// <summary>관리자 권한에서 도는 실제 작업: 보내기 → 끝날 때까지 기다리기 → 답 읽기.</summary>
    internal static class Worker
    {
        /// <summary>어디까지 진행됐는지. 중간에 예외가 나도 "Enter를 눌렀는지", "받은 것이 확인됐는지"를 잃지 않게 한다.</summary>
        sealed class Progress
        {
            public bool EnterPressed;
            public Result Confirmed;   // Skydive가 받은 것이 확인된 뒤의 결과(작업 번호 등)
            public Mutex Lock;         // 보내는 동안 쥐고 있는 잠금
            public void Unlock()
            {
                if (Lock == null) return;
                try { Lock.ReleaseMutex(); } catch (ApplicationException) { }
                Lock.Dispose(); Lock = null;
            }
        }

        public static Result Submit(Options o)
        {
            var sw = Stopwatch.StartNew();
            var p = new Progress();
            Result r;
            try
            {
                // 입력창은 하나뿐이다. 두 요청이 동시에 글을 넣고 Enter를 누르면 서로의 글을 덮거나 엉뚱한 글이 보내질 수 있으므로,
                // 입력창을 살피기 시작할 때부터 Skydive가 받은 것을 확인할 때까지는 한 번에 한 요청만 들어오게 한다.
                if (!TryLock(p)) r = Result.Fail(ExitCodes.Busy, "busy", "Another skydive-win-cli request is being sent right now (or the send lock is unavailable). Nothing was sent.", true);
                else r = SubmitCore(o, sw, p);
            }
            catch (Exception ex) when (ex is ElementNotAvailableException || ex is InvalidOperationException || ex is System.Runtime.InteropServices.COMException)
            {
                // 진행 중에 Skydive 화면이 바뀌어 요소가 사라진 경우.
                // Enter를 누르기 전이면 보내지 않은 것이 확실하고, 누른 뒤면 보냈는지 알 수 없으므로 다시 보내라고 하지 않는다.
                r = Result.Fail(ExitCodes.Error, "error", "Skydive UI changed unexpectedly: " + ex.Message, !p.EnterPressed);
                Keep(r, p);
            }
            catch (Exception ex)
            {
                // 그 밖의 예외(글자 인식, 작업 기록 읽기 등)도 진행 상황을 잃지 않고 돌려준다.
                r = Result.Fail(ExitCodes.Error, "error", ex.GetType().Name + ": " + ex.Message, !p.EnterPressed);
                Keep(r, p);
            }
            finally { p.Unlock(); }
            r.ElapsedMs = sw.ElapsedMilliseconds;
            return r;
        }

        static void Keep(Result r, Progress p)
        {
            if (p.Confirmed == null) return;
            r.Submitted = true; r.Mode = p.Confirmed.Mode;
            r.TaskId = p.Confirmed.TaskId; r.SubmissionId = p.Confirmed.SubmissionId; r.State = p.Confirmed.State;
        }

        static bool TryLock(Progress p)
        {
            Mutex m;
            try { m = new Mutex(false, "Local\\skydive-win-cli-submit"); }
            catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException || ex is WaitHandleCannotBeOpenedException) { return false; } // 잠금을 확보하지 못하면 보내지 않는다
            try { if (!m.WaitOne(0)) { m.Dispose(); return false; } }
            catch (AbandonedMutexException) { /* 앞선 프로세스가 쥔 채 죽었다: 이제 내 것 */ }
            p.Lock = m;
            return true;
        }

        static Result SubmitCore(Options o, Stopwatch sw, Progress p)
        {
            IntPtr previousForeground = Native.GetForegroundWindow();
            long limitMs = (long)o.TimeoutSec * 1000;   // --timeout은 준비 단계까지 포함한 전체 시간이다
            // 제목 답 방식이면 지시문 끝에 "제목에 답과 표식을 적어 달라"는 부탁을 붙인다.
            TitleRequest title = o.Panel ? null : new TitleRequest(o.Format);
            string sent = title == null ? o.Prompt : title.Instructions(o.Prompt);
            if (title != null && System.Text.Encoding.UTF8.GetByteCount(sent) > TitleRequest.MaxPromptBytes)
                return Result.Fail(ExitCodes.Usage, "usage", "The task text is too long (the final prompt must fit in 8192 UTF-8 bytes).", true);

            int[] pids = Ui.SkydivePids();
            bool launched = false;
            if (pids.Length == 0)
            {
                if (o.NoLaunch) return Result.Fail(ExitCodes.Unavailable, "unavailable", "Skydive is not running (--no-launch).", true);
                Ui.Launch(); launched = true;
                var wait = Stopwatch.StartNew();
                while ((pids = Ui.SkydivePids()).Length == 0 && wait.ElapsedMilliseconds < 25000 && sw.ElapsedMilliseconds < limitMs) Thread.Sleep(300);
                if (pids.Length == 0) return Result.Fail(ExitCodes.Unavailable, "unavailable", "Skydive did not start. Is the ChatGPT app installed and is Skydive enabled?", true);
            }

            AutomationElement editor = null;
            for (int round = 0; ; round++)
            {
                pids = Ui.SkydivePids();
                if (Ui.Find(pids, Ui.IdStop) != null)
                    return Result.Fail(ExitCodes.Busy, "busy", "Skydive is working on another task.", true);

                var saved = Ui.Find(pids, Ui.IdSavedDraft);
                if (saved != null && Ui.Name(saved).Trim().Length > 0)
                    return Result.Fail(ExitCodes.Draft, "draft", "The Skydive composer has an unsent draft. Send or clear it first.", true);

                // 설정 창이 떠 있으면(입력창이 함께 보이더라도) 보내지 않는다. --finish-setup을 준 경우에만 끝까지 넘기고, 처음부터 다시 살핀다.
                Ui.SetupState setup = Ui.Setup(pids);
                if (setup == Ui.SetupState.Unreadable)
                    return Result.Fail(ExitCodes.Unavailable, "unavailable", Ui.UnreadableMessage, true);
                if (setup == Ui.SetupState.Showing)
                {
                    if (!o.FinishSetup) return Result.Fail(ExitCodes.Unavailable, "unavailable", Ui.SetupMessage, true);
                    if (round >= 2) return Result.Fail(ExitCodes.Unavailable, "unavailable", "Skydive's setup window keeps coming back. Finish the setup in Skydive yourself, then send again. Nothing was sent.", true);
                    string why;
                    if (!Ui.FinishSetup(Ui.SkydivePids, Math.Min(90000, limitMs - sw.ElapsedMilliseconds), out why))
                        return Result.Fail(ExitCodes.Unavailable, "unavailable", why, true);
                    continue;
                }

                // 입력창 열기
                bool setupAppeared = false;
                editor = Ui.Find(pids, Ui.IdEditor);
                if (editor == null)
                {
                    var rest = Ui.Find(pids, Ui.IdRest);
                    if (rest == null)
                    {
                        if (o.NoLaunch) return Result.Fail(ExitCodes.Unavailable, "unavailable", "The Skydive composer is hidden (--no-launch).", true);
                        if (!launched) { Ui.Launch(); launched = true; }
                        var wait = Stopwatch.StartNew();
                        while (wait.ElapsedMilliseconds < 20000 && sw.ElapsedMilliseconds < limitMs)
                        {
                            pids = Ui.SkydivePids();
                            // 새로 뜬 Skydive는 입력창 대신 설정 창을 띄운다. 그러면 위로 돌아가 거기서 다룬다.
                            IntPtr setupWindow;
                            if (Ui.Setup(pids, out setupWindow) == Ui.SetupState.Showing) { setupAppeared = true; break; }
                            if ((editor = Ui.Find(pids, Ui.IdEditor)) != null) break;
                            if ((rest = Ui.Find(pids, Ui.IdRest)) != null) break;
                            Thread.Sleep(200);
                        }
                    }
                    if (!setupAppeared && editor == null && rest != null)
                    {
                        Ui.Invoke(rest);
                        editor = Ui.WaitFor(Ui.SkydivePids, Ui.IdEditor, (int)Math.Max(0, Math.Min(6000, limitMs - sw.ElapsedMilliseconds)));
                    }
                }
                // 입력창을 여는 사이에 설정 창이 떴으면 다시 처음부터.
                Ui.SetupState after = setupAppeared ? Ui.SetupState.Showing : Ui.Setup(Ui.SkydivePids());
                if (after == Ui.SetupState.Unreadable)
                    return Result.Fail(ExitCodes.Unavailable, "unavailable", Ui.UnreadableMessage, true);
                if (after == Ui.SetupState.Showing)
                {
                    if (round >= 3) return Result.Fail(ExitCodes.Unavailable, "unavailable", Ui.SetupMessage, true);
                    continue;
                }
                if (editor == null)
                    return Result.Fail(ExitCodes.Unavailable, "unavailable", "Could not open the Skydive composer. It may be showing a notice.", true);
                break;
            }
            pids = Ui.SkydivePids();

            if (Ui.Value(editor).Length > 0)
                return Result.Fail(ExitCodes.Draft, "draft", "The Skydive composer has an unsent draft. Send or clear it first.", true);

            // 보내기 전 상태 기억: 작업 기록의 마지막 번호, 덧씌움 창 그림
            string db = TaskStore.FindDatabase(o.Home);
            long baseId = TaskStore.MaxTaskId(db);
            if (title != null && (db == null || baseId < 0))
                return Result.Fail(ExitCodes.Unavailable, "title_store", "The Skydive task store could not be read, so a title reply is not possible. Use --panel.", true);
            List<Shot> before = title == null ? Overlay.Capture(pids) : new List<Shot>();

            // 위에서 기록을 읽고 화면을 찍는 동안 사용자가 글을 쓰기 시작했을 수 있다. 글을 넣기 바로 직전에 한 번 더 본다.
            // (확인과 넣기를 한 동작으로 묶을 방법은 없다. 이 두 줄 사이 몇 밀리초에 들어온 글자는 덮일 수 있고, 그 한계는 README에 적었다.)
            if (Ui.Value(editor).Length > 0)
                return Result.Fail(ExitCodes.Draft, "draft", "The Skydive composer has an unsent draft. Send or clear it first.", true);
            Ui.SetValue(editor, sent);
            Thread.Sleep(200);
            if (Norm(Ui.Value(editor)) != Norm(sent))
            {
                // 값이 다르면 사용자가 그 사이에 손을 댔을 수 있다. 내 글이 아니므로 지우지 않는다.
                return Result.Fail(ExitCodes.NotSubmitted, "not_submitted", "Could not put the text into the Skydive composer.", true);
            }

            try { editor.SetFocus(); } catch (InvalidOperationException) { }
            var focusWait = Stopwatch.StartNew();
            while (!Ui.EditorHasFocus(pids) && focusWait.ElapsedMilliseconds < 2000 && sw.ElapsedMilliseconds < limitMs) Thread.Sleep(60);
            if (!Ui.EditorHasFocus(pids))
            {
                TryClear(editor, sent);
                return Result.Fail(ExitCodes.NotSubmitted, "not_submitted", "Could not focus the Skydive composer, so nothing was sent.", true);
            }
            // 누르기 직전에 한 번 더 본다: 그 사이 다른 작업이 시작됐거나 글이 바뀌었으면 보내지 않는다.
            if (Ui.Find(pids, Ui.IdStop) != null)
            {
                TryClear(editor, sent);
                return Result.Fail(ExitCodes.Busy, "busy", "Skydive started working on another task.", true);
            }
            if (Norm(Ui.Value(editor)) != Norm(sent))
                return Result.Fail(ExitCodes.NotSubmitted, "not_submitted", "The composer text changed before sending, so nothing was sent.", true);

            // Enter는 그 순간 포커스가 있는 창으로 간다. 누르기 바로 전에 포커스를 다시 본다.
            if (!Ui.EditorHasFocus(pids))
            {
                TryClear(editor, sent);
                return Result.Fail(ExitCodes.NotSubmitted, "not_submitted", "The Skydive composer lost focus before sending, so nothing was sent.", true);
            }
            if (sw.ElapsedMilliseconds >= limitMs)
            {
                // 준비하는 데 제한 시간을 다 썼다. 아직 아무것도 보내지 않았다.
                TryClear(editor, sent);
                return Result.Fail(ExitCodes.Timeout, "timeout", "The time limit ran out before the task could be sent. Nothing was sent.", true);
            }
            p.EnterPressed = true;
            int pressed = Native.PressEnter(o.KeepOpen, out int expectedKeys);
            if (pressed == 0)
            {
                // 키가 하나도 안 들어갔다(윈도우가 막음). 이때만 "보내지 않은 것이 확실"하다.
                p.EnterPressed = false;
                TryClear(editor, sent);
                return Result.Fail(ExitCodes.NotSubmitted, "not_submitted", "Windows blocked the Enter key press, so nothing was sent.", true);
            }
            bool keysPartial = pressed < expectedKeys;

            // 보내졌는지 확인: 작업 기록에 내 요청이 새로 생겼는지(기록을 못 읽으면 멈춤 버튼으로 판단)
            TaskRecord mine = null;
            bool sawStop = false;
            var submitWait = Stopwatch.StartNew();
            while (submitWait.ElapsedMilliseconds < 15000)
            {
                mine = FindMine(db, baseId, sent);
                if (mine != null) break;
                if (Ui.Find(pids, Ui.IdStop) != null) { sawStop = true; if (baseId < 0) break; }
                Thread.Sleep(250);
            }
            RestoreForeground(previousForeground, pids);

            if (mine == null && !sawStop)
            {
                // Enter를 이미 눌렀으므로, 기록에 안 보여도 "보내지지 않았다"고 단정하지 않는다(다시 보내라고 하지 않는다).
                // 내 글이 입력창에 그대로 남아 있으면 그것만 치운다.
                bool cleared = !keysPartial && TryClear(Ui.Find(pids, Ui.IdEditor), sent);
                return Result.Fail(ExitCodes.NotSubmitted, "not_submitted",
                    (cleared ? "Skydive did not seem to accept the request; the text was removed from the composer. " : "") + "Could not confirm that Skydive received the request. Check Skydive before sending again.",
                    false);
            }

            var result = new Result { Submitted = true, Mode = title == null ? "panel" : "title" };
            if (mine != null) { result.TaskId = mine.Id; result.SubmissionId = mine.SubmissionId; result.State = mine.State; }
            p.Confirmed = result;
            p.Unlock();   // 받은 것이 확인됐다. 이제 다른 요청이 들어와도 된다(작업 중이면 busy로 멈춘다).

            // 끝날 때까지 기다리기
            long deadline = limitMs;
            int stopGone = 0;
            bool finished = false;
            while (sw.ElapsedMilliseconds < deadline)
            {
                if (db != null && baseId >= 0)
                {
                    var now = mine != null ? FindById(db, mine.Id) : FindMine(db, baseId, sent);
                    if (now != null)
                    {
                        mine = now; result.TaskId = now.Id; result.SubmissionId = now.SubmissionId; result.State = now.State;
                        if (now.Deactivated || IsTerminal(now.State)) { finished = true; break; }
                    }
                }
                if (mine == null)
                {
                    // 작업 기록을 못 읽는 경우: 멈춤 버튼이 연달아 안 보이면 끝난 것으로 본다.
                    stopGone = Ui.Find(Ui.SkydivePids(), Ui.IdStop) == null ? stopGone + 1 : 0;
                    if (stopGone >= 4) { finished = true; break; }
                }
                Thread.Sleep(300);
            }
            if (!finished)
            {
                result.Ok = false; result.ExitCode = ExitCodes.Timeout; result.Kind = "timeout"; result.Retryable = false;
                result.Error = "Skydive did not finish within " + o.TimeoutSec + " s. The task may still be running.";
                return result;
            }

            if (title != null) return FinishWithTitle(result, title, db, mine, o.Format);

            bool ocrMissing = !ReadAnswer(result, before, o.DumpDir);

            if (mine == null)
            {
                // 작업 기록에서 내 요청을 못 찾았다. 멈춤 버튼이 사라진 것만으로는 "잘 끝났다"고 할 수 없다.
                // 화면에서 읽은 글이 있으면 참고로 돌려주되 성공으로 치지 않는다.
                result.State = "unconfirmed"; result.Retryable = false;
                result.Ok = false; result.ExitCode = ExitCodes.Error; result.Kind = "unconfirmed";
                if (result.Error == null) result.Error = "Skydive stopped working, but the task record was not found, so the outcome is unconfirmed.";
                return result;
            }
            if (result.State != "done")
            {
                result.Ok = false; result.ExitCode = ExitCodes.TaskFailed; result.Kind = "task_" + result.State; result.Retryable = false;
                if (result.Error == null) result.Error = "The task ended in state \"" + result.State + "\".";
                return result;
            }
            if (ocrMissing)
            {
                // 작업은 끝났고 답도 화면에 있지만 읽을 수단이 없다. 다시 보내면 안 된다.
                result.Ok = false; result.ExitCode = ExitCodes.Error; result.Kind = "answer_unreadable"; result.Retryable = false;
                return result;
            }
            result.Ok = true; result.ExitCode = ExitCodes.Ok;
            result.Kind = result.Answer.Length > 0 ? "answer" : "no_answer";
            return result;
        }

        /// <summary>
        /// 제목 답: 끝난 작업의 제목에서 표식이 붙은 답을 읽는다. 끝난 상태가 제목보다 먼저 기록될 수 있어 조금 기다린다.
        /// 제목이 없거나 잘렸어도 다시 보내지 않는다(작업은 이미 돌았다).
        /// </summary>
        static Result FinishWithTitle(Result result, TitleRequest title, string db, TaskRecord mine, string format)
        {
            result.Retryable = false;
            if (mine == null)
            {
                result.Ok = false; result.ExitCode = ExitCodes.Error; result.Kind = "unconfirmed"; result.State = "unconfirmed";
                result.Error = "Skydive stopped working, but the task record was not found, so the outcome is unconfirmed.";
                return result;
            }
            if (result.State != "done")
            {
                result.Ok = false; result.ExitCode = ExitCodes.TaskFailed; result.Kind = "task_" + result.State;
                result.Error = "The task ended in state \"" + result.State + "\".";
                return result;
            }
            string text = null; bool blocked = false, lines = false, parsed = false;
            var wait = Stopwatch.StartNew();
            while (true)
            {
                if (title.TryParse(mine.Title, out text, out blocked, out lines)) { parsed = true; break; }
                if (wait.ElapsedMilliseconds > 2500) break;
                Thread.Sleep(150);
                mine = FindById(db, mine.Id) ?? mine;
            }
            if (!parsed)
            {
                result.Ok = false; result.ExitCode = ExitCodes.Error; result.Kind = "title_unconfirmed";
                result.Error = "The task finished without a complete marked title. Inspect the outcome before retrying.";
                return result;
            }
            result.AnswerSource = "title"; result.AnswerFresh = true;
            if (blocked)
            {
                result.Ok = false; result.ExitCode = ExitCodes.Blocked; result.Kind = "blocked"; result.Error = text;
                return result;
            }
            if (!AnswerFormatter.Apply(result, text, lines, format))
            {
                result.Ok = false; result.ExitCode = ExitCodes.Error; result.Kind = "invalid_response";
                result.Answer = text; result.Lines = new List<string> { text };
                result.Error = "The response was not valid for the requested format. Inspect the result before retrying.";
                return result;
            }
            result.Ok = true; result.ExitCode = ExitCodes.Ok; result.Kind = "answer";
            return result;
        }

        /// <summary>
        /// 보내기 전에는 없던 글 덩어리가 덧씌움 창에 생기면 글자 인식으로 읽는다.
        /// 답이 보이는데 글자 인식기가 없어 못 읽었을 때만 false.
        /// </summary>
        const int AnswerWaitMs = 20000;

        static void Trace(string dumpDir, string line)
        {
            if (dumpDir == null) return;
            try { System.IO.File.AppendAllText(System.IO.Path.Combine(dumpDir, "trace.txt"), DateTime.Now.ToString("HH:mm:ss.fff") + " " + line + "\n"); }
            catch (Exception) { }
        }

        static bool ReadAnswer(Result result, List<Shot> before, string dumpDir)
        {
            var wait = Stopwatch.StartNew();
            List<Shot> prev = null;
            List<KeyValuePair<Shot, Block>> fresh = null;
            bool compared = true; // 모든 글 덩어리를 보내기 전 그림과 견줄 수 있었는지
            while (wait.ElapsedMilliseconds < AnswerWaitMs)
            {
                var shots = Overlay.Capture(Ui.SkydivePids());
                var found = new List<KeyValuePair<Shot, Block>>();
                bool allCompared = true;
                foreach (var s in shots)
                {
                    Shot old = before.FirstOrDefault(b => b.Handle == s.Handle) ?? before.FirstOrDefault(b => b.Width == s.Width && b.Height == s.Height);
                    // 견줄 옛 그림이 없으면 예전 답과 구별할 수 없으므로 그 창의 글은 읽지 않는다.
                    if (old == null) { allCompared = false; continue; }
                    foreach (var b in Overlay.FindBlocks(s))
                    {
                        if (Overlay.ExistedBefore(s, old, b)) continue;
                        found.Add(new KeyValuePair<Shot, Block>(s, b));
                    }
                }
                compared = allCompared;
                // 글이 다 그려질 때까지(연달아 두 번 같은 그림) 기다린다.
                bool stable = prev != null && prev.Count == shots.Count && shots.Select((s, i) => s.SameAs(prev[i])).All(x => x);
                Trace(dumpDir, wait.ElapsedMilliseconds + "ms shots=" + shots.Count + " blocks=" + shots.Sum(s => Overlay.FindBlocks(s).Count) + " new=" + found.Count + " stable=" + stable + " before=" + before.Count);
                if (found.Count > 0 && stable) { fresh = found; break; }
                prev = shots;
                Thread.Sleep(400);
            }
            if (fresh == null) return true;

            var engine = Overlay.CreateEngine();
            if (engine == null)
            {
                result.Error = "Skydive showed an answer, but no Windows OCR language is installed to read it.";
                return false;
            }
            foreach (var pair in fresh) result.Lines.AddRange(Overlay.Recognize(pair.Key, pair.Value, engine, dumpDir));
            result.Answer = string.Join(" ", result.Lines).Trim();
            if (result.Answer.Length > 0) { result.AnswerSource = "ocr"; result.AnswerFresh = compared; }
            return true;
        }

        public static Result Stop()
        {
            var sw = Stopwatch.StartNew();
            int[] pids = Ui.SkydivePids();
            if (pids.Length == 0) return Result.Fail(ExitCodes.Unavailable, "unavailable", "Skydive is not running.", true);
            var stop = Ui.Find(pids, Ui.IdStop);
            Result r;
            if (stop == null) r = new Result { Ok = true, Kind = "idle", ExitCode = ExitCodes.Ok };
            else { Ui.Invoke(stop); r = new Result { Ok = true, Kind = "stopped", ExitCode = ExitCodes.Ok }; }
            r.ElapsedMs = sw.ElapsedMilliseconds;
            return r;
        }

        static TaskRecord FindMine(string db, long baseId, string prompt)
        {
            if (db == null || baseId < 0) return null;
            var list = TaskStore.ReadTasks(db, baseId);
            if (list == null) return null;
            string want = Norm(prompt);
            // 내가 보낸 뒤 처음 생긴 같은 글의 작업이 내 것이다.
            return list.FirstOrDefault(t => Norm(t.Request) == want);
        }

        static TaskRecord FindById(string db, long id)
        {
            var list = TaskStore.ReadTasks(db, id - 1);
            return list == null ? null : list.FirstOrDefault(t => t.Id == id);
        }

        static bool IsTerminal(string state)
        {
            switch (state)
            {
                case "done": case "stopped": case "failed": case "cancelled": case "canceled": case "error": return true;
                default: return false;
            }
        }

        /// <summary>입력창에 내가 넣은 글이 글자 그대로 있을 때만 지운다(사용자가 쓴 글은 건드리지 않는다). 지웠으면 true.</summary>
        static bool TryClear(AutomationElement editor, string prompt)
        {
            try
            {
                if (editor == null) return false;
                string v = Ui.Value(editor);
                if (v.Length == 0) return false;
                // 앞뒤 빈칸까지 글자 그대로 같을 때만 내 글로 본다(줄 바꿈 표기 차이만 봐준다).
                if (v.Replace("\r\n", "\n").Replace('\r', '\n') != (prompt ?? "").Replace("\r\n", "\n").Replace('\r', '\n')) return false;
                Ui.SetValue(editor, "");
                return true;
            }
            catch (Exception ex) when (ex is ElementNotAvailableException || ex is InvalidOperationException || ex is System.Runtime.InteropServices.COMException) { return false; }
        }

        static void RestoreForeground(IntPtr previous, ICollection<int> skydivePids)
        {
            if (previous == IntPtr.Zero || !Native.IsWindow(previous)) return;
            Native.GetWindowThreadProcessId(previous, out uint pid);
            if (skydivePids.Contains((int)pid)) return;
            Native.SetForegroundWindow(previous);
        }

        static string Norm(string s)
        {
            return (s ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Trim();
        }
    }
}
