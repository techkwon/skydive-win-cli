using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace SkydiveWinCli
{
    internal static class Program
    {
        const string HelpText = @"skydive-win-cli - send a task to ChatGPT Skydive on Windows and print its answer

Usage:
  skydive-win-cli [options] ""task text""
  skydive-win-cli [options] -            (read the task from standard input)
  skydive-win-cli --check [--json]
  skydive-win-cli --stop [--json]
  skydive-win-cli --setup            (approve once; afterwards no administrator prompt)
  skydive-win-cli --remove-setup

Options:
  --timeout <sec>   Give up waiting after this many seconds (default 180). The task keeps running.
  --format <f>      Shape of the answer: text (default) | lines | json
  --json            Wrap the result in a status envelope (ok, submitted, kind, answer, data, ...)
  --panel           Do not ask for a title reply; read the on-screen answer bubble with OCR instead
  --title           Accepted for compatibility; title replies are the default
  --keep-open       Send with Ctrl+Enter so Skydive reopens its composer when the task completes
  --no-launch       Fail if Skydive is not running or its composer is hidden, instead of launching it
  --finish-setup    If a freshly started Skydive shows its setup window, click through it (no voice, tutorial skipped)
  --no-activate     Accepted for compatibility; focus always returns to the window you were using
  --check           Report whether Skydive can be driven from this PC (no task is sent)
  --stop            Press Skydive's Stop button if a task is running
  --version, --help

Skydive runs at high integrity, so this tool needs administrator rights. Started from a normal
prompt it asks for them (UAC) and relays the result back to this console.
--setup copies this program to Program Files and registers a scheduled task that runs it elevated,
so later runs need no prompt. After that, any program running as you can give Skydive tasks without
a prompt. --remove-setup undoes it.

By default the tool appends a short instruction asking Skydive to finish by writing the answer and a
random marker into the task title, then reads that title from Skydive's local task store (read-only).

Exit codes: 0 ok, 1 error, 2 usage, 3 Skydive unavailable, 4 busy, 5 unsent draft in composer,
            6 timeout, 7 no administrator rights, 8 not submitted, 9 task ended in a non-done state,
            10 Skydive reported it was blocked
";

        [STAThread]
        static int Main(string[] args)
        {
            try { return MainCore(args); }
            catch (Exception ex)
            {
                // 어떤 예외도 봉투 밖으로 새지 않게 한다. 보냈는지 알 수 없으므로 다시 보내라고 하지 않는다.
                return Emit(Render(Result.Fail(ExitCodes.Error, "error", ex.GetType().Name + ": " + ex.Message, false), args.Contains("--json"), "text"), null);
            }
        }

        static int MainCore(string[] args)
        {
            Options o;
            try { o = Parse(args); }
            catch (ArgumentException ex)
            {
                // --json을 줬다면 사용법 오류도 봉투로 돌려준다.
                return Emit(Render(Result.Fail(ExitCodes.Usage, "usage", ex.Message, false), args.Contains("--json"), "text"), null);
            }

            if (o.Broker) return Broker.Serve();
            if (o.RelayPipe != null) { o.DumpDir = null; o.OcrImage = null; return RunAsRelayHelper(o); }

            SetupConsole();
            if (o.Help) { Console.Out.Write(HelpText); return ExitCodes.Ok; }
            if (o.Version) { Console.Out.WriteLine(VersionString()); return ExitCodes.Ok; }

            if (o.OcrImage != null) return Emit(OcrImageFile(o), null);

            if (IsElevated()) return Emit(Execute(o), null);

            // 보통 권한: --setup으로 설치해 둔 중개 도우미가 있으면 UAC 없이 그쪽으로 보낸다.
            if (!o.Setup && !o.RemoveSetup)
            {
                Outcome viaBroker; string whyNot;
                if (Broker.TryRun(ForwardArgs(o), (o.Check || o.Stop) ? 60 : o.TimeoutSec + 90, o.Envelope, o.Format, out viaBroker, out whyNot)) return Emit(viaBroker, null);
                if (whyNot != null) { SetupConsole(); Console.Error.WriteLine("skydive-win-cli: " + whyNot); }
            }
            if (o.Check)
            {
                // 점검은 UAC를 띄우지 않는다. 보통 권한에서 알 수 있는 것만 알려 준다.
                return Emit(Checker.Run(o, elevated: false), null);
            }
            return RelayThroughElevatedHelper(o, args);
        }

        /// <summary>관리자 권한 쪽(UAC 도우미나 중개 도우미)에 넘길 인자. 조사용 옵션은 넘기지 않는다.</summary>
        static List<string> ForwardArgs(Options o)
        {
            var a = new List<string>();
            if (o.Envelope) a.Add("--json");
            if (o.Setup) { a.Add("--setup"); return a; }
            if (o.RemoveSetup) { a.Add("--remove-setup"); return a; }
            if (o.Stop) { a.Add("--stop"); return a; }
            if (o.Check) { a.Add("--check"); return a; }
            a.AddRange(new[] { "--timeout", o.TimeoutSec.ToString(), "--format", o.Format });
            if (o.Panel) a.Add("--panel");
            if (o.NoLaunch) a.Add("--no-launch");
            if (o.KeepOpen) a.Add("--keep-open");
            if (o.FinishSetup) a.Add("--finish-setup");
            a.Add("--"); a.Add(o.Prompt);
            return a;
        }

        internal static Outcome Execute(Options o)
        {
            if (o.Setup) return Render(Broker.Install(o), o.Envelope, o.Format);
            if (o.RemoveSetup) return Render(Broker.Remove(), o.Envelope, o.Format);
            if (string.IsNullOrEmpty(o.Home)) o.Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (o.Check) return Checker.Run(o, elevated: true);
            if (o.Stop) return Render(Worker.Stop(), o.Envelope, o.Format);
            return Render(Worker.Submit(o), o.Envelope, o.Format);
        }

        /// <summary>조사용(--ocr-image): 그림 파일을 덧씌움 창 캡처처럼 다뤄 글자 인식 결과를 보여 준다.</summary>
        static Outcome OcrImageFile(Options o)
        {
            var r = new Result { Kind = "no_answer", Ok = true };
            try
            {
                using (var bmp = new System.Drawing.Bitmap(o.OcrImage))
                {
                    Shot shot = Overlay.FromBitmap(bmp);
                    var engine = Overlay.CreateEngine();
                    if (engine == null) return Render(Result.Fail(ExitCodes.Error, "error", "No Windows OCR language is installed.", false), o.Envelope, o.Format);
                    if (o.DumpDir != null) Directory.CreateDirectory(o.DumpDir);
                    foreach (var b in Overlay.FindBlocks(shot)) r.Lines.AddRange(Overlay.Recognize(shot, b, engine, o.DumpDir));
                }
            }
            catch (Exception ex) when (ex is ArgumentException || ex is IOException)
            {
                return Render(Result.Fail(ExitCodes.Usage, "usage", "Could not read image: " + ex.Message, false), o.Envelope, o.Format);
            }
            r.Answer = string.Join(" ", r.Lines).Trim();
            if (r.Answer.Length > 0) { r.Kind = "answer"; r.AnswerSource = "ocr"; }
            return Render(r, o.Envelope, o.Format);
        }

        // ---------- 인자 ----------

        internal static Options Parse(string[] args)
        {
            var o = new Options();
            var positional = new List<string>();
            bool literal = false, fromStdin = false;
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (literal) { positional.Add(a); continue; }
                switch (a)
                {
                    case "--": literal = true; break;
                    case "-": fromStdin = true; break;
                    case "--help": case "-h": case "/?": o.Help = true; break;
                    case "--version": o.Version = true; break;
                    case "--json": o.Envelope = true; break;
                    case "--panel": o.Panel = true; break;
                    case "--title": break;
                    case "--check": o.Check = true; break;
                    case "--stop": o.Stop = true; break;
                    case "--setup": o.Setup = true; break;
                    case "--remove-setup": o.RemoveSetup = true; break;
                    case "--broker": o.Broker = true; break;
                    case "--no-launch": o.NoLaunch = true; break;
                    case "--keep-open": o.KeepOpen = true; break;
                    case "--finish-setup": o.FinishSetup = true; break;
                    case "--no-activate": break;
                    case "--format":
                        o.Format = Next(args, ref i, a);
                        if (o.Format != "text" && o.Format != "lines" && o.Format != "json") throw new ArgumentException("--format must be text, lines or json.");
                        break;
                    case "--timeout":
                        if (!int.TryParse(Next(args, ref i, a), out o.TimeoutSec) || o.TimeoutSec < 1 || o.TimeoutSec > 86400) throw new ArgumentException("--timeout must be a number of seconds between 1 and 86400.");
                        break;
                    case "--relay-pipe": o.RelayPipe = Next(args, ref i, a); break;
                    case "--home": o.Home = Next(args, ref i, a); break;
                    case "--dump-dir": o.DumpDir = Path.GetFullPath(Next(args, ref i, a)); break;
                    case "--ocr-image": o.OcrImage = Next(args, ref i, a); break;
                    default:
                        if (a.StartsWith("--", StringComparison.Ordinal)) throw new ArgumentException("Unknown option: " + a);
                        positional.Add(a);
                        break;
                }
            }
            if (o.Help || o.Version || o.Check || o.Stop || o.Setup || o.RemoveSetup || o.Broker || o.OcrImage != null) return o;
            if (fromStdin)
            {
                if (positional.Count > 0) throw new ArgumentException("Give the task either as text or with '-', not both.");
                Console.InputEncoding = new UTF8Encoding(false);
                o.Prompt = Console.In.ReadToEnd();
            }
            else o.Prompt = string.Join(" ", positional);
            o.Prompt = (o.Prompt ?? "").Replace("\r\n", "\n").Trim();
            if (o.Prompt.Length == 0) throw new ArgumentException("No task text given. See --help.");
            if (o.Prompt.Length > 20000) throw new ArgumentException("The task text is too long (limit 20000 characters).");
            return o;
        }

        static string Next(string[] args, ref int i, string name)
        {
            if (i + 1 >= args.Length) throw new ArgumentException(name + " needs a value.");
            return args[++i];
        }

        // ---------- 출력 ----------

        internal sealed class Outcome { public int ExitCode; public string Out = ""; public string Err = ""; }

        internal static Outcome Render(Result r, bool envelope, string format)
        {
            var o = new Outcome { ExitCode = r.ExitCode };
            if (envelope) { o.Out = r.ToJson() + "\n"; return o; }
            if (r.Kind == "idle" || r.Kind == "stopped") { o.Out = r.Kind + "\n"; return o; }
            if (r.Lines.Count > 0) o.Out = (format == "lines" ? string.Join("\n", r.Lines) : r.Answer) + "\n";
            if (r.Error != null) o.Err = "skydive-win-cli: " + r.Kind + ": " + r.Error + "\n";
            else if (r.Ok && r.Kind == "no_answer") o.Err = "skydive-win-cli: the task finished, but Skydive showed no answer text.\n";
            return o;
        }

        static int Emit(Outcome o, string unused)
        {
            SetupConsole();
            if (o.Out.Length > 0) Console.Out.Write(o.Out);
            if (o.Err.Length > 0) Console.Error.Write(o.Err);
            Console.Out.Flush(); Console.Error.Flush();
            return o.ExitCode;
        }

        static bool consoleReady;
        static void SetupConsole()
        {
            if (consoleReady) return;
            consoleReady = true;
            try { Console.OutputEncoding = new UTF8Encoding(false); } catch (IOException) { }
        }

        internal static string VersionString()
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return "skydive-win-cli " + v.Major + "." + v.Minor + "." + v.Build;
        }

        internal static bool IsElevated()
        {
            using (var id = WindowsIdentity.GetCurrent())
                return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }

        // ---------- 관리자 권한 중계 ----------
        // 보통 권한 콘솔에서 실행되면: 이름 붙은 파이프를 열고, 자신을 관리자 권한으로 다시 띄운 뒤(UAC),
        // 도우미가 파이프로 돌려준 결과(종료 코드·표준 출력·표준 오류)를 이 콘솔에 그대로 쓴다.
        // 지시문은 명령줄 인자로만 넘긴다(임시 파일을 거치지 않으므로 UAC 승인 뒤 바꿔치기할 틈이 없다).

        static readonly Regex PipeNamePattern = new Regex("^skydive-win-cli-[0-9a-f]{32}$");

        static int RelayThroughElevatedHelper(Options o, string[] originalArgs)
        {
            string pipeName = "skydive-win-cli-" + Guid.NewGuid().ToString("N");
            var childArgs = new List<string> { "--relay-pipe", pipeName, "--home", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) };
            childArgs.AddRange(ForwardArgs(o));
            string commandLine = string.Join(" ", childArgs.Select(QuoteArg));
            if (commandLine.Length > 30000)
                return Emit(Render(Result.Fail(ExitCodes.Usage, "usage", "The task text is too long to pass to the elevated helper.", false), o.Envelope, o.Format), null);

            // 파이프는 나(와 다른 관리자 계정으로 승인했을 때를 위해 Administrators)만 열 수 있게 한다.
            var security = new PipeSecurity();
            using (var me = WindowsIdentity.GetCurrent())
                security.AddAccessRule(new PipeAccessRule(me.User, PipeAccessRights.FullControl, System.Security.AccessControl.AccessControlType.Allow));
            security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), PipeAccessRights.ReadWrite, System.Security.AccessControl.AccessControlType.Allow));
            using (var server = new NamedPipeServerStream(pipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, security))
            {
                Process child;
                try
                {
                    child = Process.Start(new ProcessStartInfo
                    {
                        FileName = Assembly.GetExecutingAssembly().Location,
                        Arguments = commandLine,
                        UseShellExecute = true,
                        Verb = "runas",
                        WindowStyle = ProcessWindowStyle.Hidden,
                    });
                }
                catch (Win32Exception ex)
                {
                    string why = ex.NativeErrorCode == 1223 ? "The administrator prompt (UAC) was declined." : "Could not start the elevated helper: " + ex.Message;
                    return Emit(Render(Result.Fail(ExitCodes.Elevation, "elevation", why, true), o.Envelope, o.Format), null);
                }
                if (child == null)
                    return Emit(Render(Result.Fail(ExitCodes.Elevation, "elevation", "Could not start the elevated helper.", true), o.Envelope, o.Format), null);

                using (child)
                {
                    // 도우미가 멈춰도 끝없이 기다리지 않는다(작업 제한 시간 + 여유).
                    // 도우미는 일을 시작하기 전에 파이프에 붙고, 일을 다 마친 뒤에 결과를 쓴다. 그래서 기한은 붙기와 읽기를 합친 전체에 건다.
                    var waited = Stopwatch.StartNew();
                    long limitMs = ((o.Check || o.Stop || o.Setup || o.RemoveSetup) ? 120L : o.TimeoutSec + 120L) * 1000;
                    Outcome late = Render(Result.Fail(ExitCodes.Timeout, "timeout", "The elevated helper did not report a result in time. The task may have been sent; check Skydive before sending again.", false), o.Envelope, o.Format);
                    IAsyncResult pending = server.BeginWaitForConnection(null, null);
                    while (!pending.AsyncWaitHandle.WaitOne(200))
                    {
                        if (waited.ElapsedMilliseconds > limitMs) return Emit(late, null);
                        if (child.HasExited && !pending.AsyncWaitHandle.WaitOne(500))
                            return Emit(Render(Result.Fail(ExitCodes.Error, "error", "The elevated helper exited without reporting a result.", false), o.Envelope, o.Format), null);
                    }
                    server.EndWaitForConnection(pending);
                    // 파이프에 붙은 것이 내가 띄운 도우미인지 확인한다(다른 프로세스가 끼어들어 결과를 꾸며 내지 못하게).
                    if (!Native.GetNamedPipeClientProcessId(server.SafePipeHandle.DangerousGetHandle(), out uint clientPid) || clientPid != (uint)child.Id)
                        return Emit(Render(Result.Fail(ExitCodes.Error, "error", "An unexpected process connected to the result pipe. Check Skydive before sending again.", false), o.Envelope, o.Format), null);
                    try
                    {
                        var read = System.Threading.Tasks.Task.Run(() =>
                        {
                            var reader = new BinaryReader(server, Encoding.UTF8);
                            var outcome = new Outcome { ExitCode = reader.ReadInt32() };
                            outcome.Out = ReadBlock(reader);
                            outcome.Err = ReadBlock(reader);
                            return outcome;
                        });
                        return Emit(read.Wait(TimeSpan.FromMilliseconds(Math.Max(1000, limitMs - waited.ElapsedMilliseconds))) ? read.Result : late, null);
                    }
                    catch (AggregateException ex) when (ex.InnerException is InvalidDataException)
                    {
                        return Emit(Render(Result.Fail(ExitCodes.Error, "error", "The elevated helper sent a malformed result. Check Skydive before sending again.", false), o.Envelope, o.Format), null);
                    }
                    catch (AggregateException)
                    {
                        return Emit(Render(Result.Fail(ExitCodes.Error, "error", "The elevated helper stopped before reporting a result. Check Skydive before sending again.", false), o.Envelope, o.Format), null);
                    }
                    catch (InvalidDataException)
                    {
                        return Emit(Render(Result.Fail(ExitCodes.Error, "error", "The elevated helper sent a malformed result. Check Skydive before sending again.", false), o.Envelope, o.Format), null);
                    }
                    catch (IOException)
                    {
                        // 도우미가 결과를 다 쓰기 전에 죽었다. 보냈는지 알 수 없다.
                        return Emit(Render(Result.Fail(ExitCodes.Error, "error", "The elevated helper stopped before reporting a result. Check Skydive before sending again.", false), o.Envelope, o.Format), null);
                    }
                }
            }
        }

        static string ReadBlock(BinaryReader reader)
        {
            const int Limit = 4 * 1024 * 1024;
            int length = reader.ReadInt32();
            if (length < 0 || length > Limit) throw new InvalidDataException();
            byte[] bytes = reader.ReadBytes(length);
            if (bytes.Length != length) throw new EndOfStreamException();
            return Encoding.UTF8.GetString(bytes);
        }

        static int RunAsRelayHelper(Options o)
        {
            if (!PipeNamePattern.IsMatch(o.RelayPipe)) return ExitCodes.Usage;
            // 파이프를 먼저 잇는다: 부모가 "도우미가 살아 있다"는 것을 알 수 있고, 못 이으면 아무 일도 하지 않는다.
            using (var client = new NamedPipeClientStream(".", o.RelayPipe, PipeDirection.Out, PipeOptions.None, TokenImpersonationLevel.Anonymous))
            {
                try { client.Connect(10000); }
                catch (TimeoutException) { return ExitCodes.Error; }
                catch (IOException) { return ExitCodes.Error; }

                Outcome outcome;
                if (!IsElevated())
                    outcome = Render(Result.Fail(ExitCodes.Elevation, "elevation", "The helper did not get administrator rights.", true), o.Envelope, o.Format);
                else
                {
                    try { outcome = Execute(o); }
                    catch (Exception ex)
                    {
                        outcome = Render(Result.Fail(ExitCodes.Error, "error", ex.GetType().Name + ": " + ex.Message, false), o.Envelope, o.Format);
                    }
                }
                byte[] stdout = Encoding.UTF8.GetBytes(outcome.Out), stderr = Encoding.UTF8.GetBytes(outcome.Err);
                try
                {
                    var writer = new BinaryWriter(client, Encoding.UTF8);
                    writer.Write(outcome.ExitCode);
                    writer.Write(stdout.Length); writer.Write(stdout);
                    writer.Write(stderr.Length); writer.Write(stderr);
                    writer.Flush();
                    client.WaitForPipeDrain();
                }
                catch (IOException) { /* 부모가 먼저 끝났다 */ }
                return outcome.ExitCode;
            }
        }

        /// <summary>CommandLineToArgvW 규칙에 맞춰 인자 하나를 따옴표로 감싼다.</summary>
        internal static string QuoteArg(string arg)
        {
            if (arg.Length > 0 && arg.IndexOfAny(new[] { ' ', '\t', '\n', '\v', '"' }) < 0) return arg;
            var sb = new StringBuilder("\"");
            int backslashes = 0;
            foreach (char c in arg)
            {
                if (c == '\\') { backslashes++; continue; }
                if (c == '"') { sb.Append('\\', backslashes * 2 + 1); sb.Append('"'); }
                else { sb.Append('\\', backslashes); sb.Append(c); }
                backslashes = 0;
            }
            sb.Append('\\', backslashes * 2);
            sb.Append('"');
            return sb.ToString();
        }
    }
}
