using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// 네이티브 DLL(user32, kernel32, gdi32, winsqlite3 등)은 System32에서만 찾는다(실행 파일 옆이나 현재 폴더에 심은 DLL 방지).
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace SkydiveWinCli
{
    /// <summary>
    /// --setup으로 한 번 승인해 두면 그 뒤로는 UAC 없이 쓰게 해 주는 중개 도우미.
    ///
    /// 구조: 실행 파일을 Program Files(관리자만 고칠 수 있는 곳)에 복사하고, 그 파일을 "가장 높은 권한"으로
    /// 돌리는 예약 작업을 등록한다. 평소 실행(보통 권한)은 그 예약 작업을 깨우고 이름 붙은 파이프로 요청을 넘긴다.
    ///
    /// 지키는 것:
    /// - 관리자 권한으로 도는 것은 보호된 폴더의 파일뿐이다(사용자 폴더의 실행 파일을 바꿔치기해도 권한을 못 얻는다).
    /// - 중개 도우미는 이 도구의 정해진 일(보내기·멈추기·점검)만 한다. 파일 쓰기 같은 조사용 옵션과 설치·제거는 받지 않는다.
    /// - 파이프는 설치한 사용자만 열 수 있고, 보통 권한 쪽은 붙은 상대가 보호된 폴더의 그 파일인지 확인한 뒤에만 지시문을 보낸다.
    /// - 예약 작업은 작은 네이티브 런처(launcher\main.rs)를 돌리고, 런처가 물려받은 환경 변수를 모두 버린 새 환경으로
    ///   도우미를 띄운다(사용자 환경 변수는 보통 권한으로 바꿀 수 있고, .NET은 COR_PROFILER 같은 변수를 보고 DLL을 싣는다).
    /// 열리는 것: 이 사용자로 도는 어떤 프로그램이든 승인 창 없이 Skydive에 일을 시킬 수 있게 된다.
    /// 한계: UAC 창과 같은 수준의 경계는 아니다. 서명이 없어서 --setup을 승인하기 전에 바뀐 실행 파일은 알아채지 못한다. 같은 사용자의 프로그램은 도우미를 막거나(파이프 이름 선점) 결과를 속일 수 있다.
    /// </summary>
    internal static class Broker
    {
        public const string TaskName = "skydive-win-cli broker";
        const int MaxArgs = 32, MaxArgBytes = 64 * 1024, MaxReplyBytes = 4 * 1024 * 1024;
        const int Protocol = 1;

        public static string InstallDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "skydive-win-cli"); } }
        public static string InstalledExe { get { return Path.Combine(InstallDir, "skydive-win-cli.exe"); } }
        const string LauncherName = "skydive-broker-launch.exe";
        static string InstalledLauncher { get { return Path.Combine(InstallDir, LauncherName); } }
        static string Schtasks { get { return Path.Combine(Environment.SystemDirectory, "schtasks.exe"); } }

        static string PipeName()
        {
            using (var me = WindowsIdentity.GetCurrent()) return "skydive-win-cli-broker-" + me.User.Value;
        }

        public static bool TaskExists() { return TaskState() == 1; }

        /// <summary>
        /// schtasks에 /hresult를 주면 종료 코드가 오류 번호가 된다. "그런 작업 없음"은 이 값이고,
        /// 접근 거부 같은 다른 실패는 다른 값이라 "없음"과 "모름"을 가를 수 있다.
        /// </summary>
        const int NotFound = unchecked((int)0x80070002);

        /// <summary>예약 작업 상태: 1 있음, 0 없음, -1 알 수 없음(조회가 시간 초과·실행 오류로 실패).</summary>
        static int TaskState()
        {
            string ignored;
            int rc = RunSchtasks(new[] { "/query", "/tn", TaskName, "/hresult" }, out ignored);
            return rc == 0 ? 1 : rc == NotFound ? 0 : -1;
        }

        public static bool Installed { get { return File.Exists(InstalledExe) && File.Exists(InstalledLauncher) && TaskExists(); } }

        /// <summary>지금 이 실행 파일로 실제로 UAC 없이 보낼 수 있는지(설치돼 있고, 설치본이 이 파일과 같은 빌드인지).</summary>
        public static bool Ready
        {
            get { return Installed && SameFile(System.Reflection.Assembly.GetExecutingAssembly().Location, InstalledExe); }
        }

        /// <summary>
        /// 예약 작업이 누구 것인지: 0 작업 없음, 1 내 것, 2 다른 계정 것, -1 알 수 없음.
        /// 설치 폴더와 작업 이름은 PC에 하나뿐이라 한 계정만 쓸 수 있다. 알 수 없으면 설치·제거를 하지 않는다.
        /// </summary>
        static int TaskOwner()
        {
            string xml, err;
            int rc = RunSchtasks(new[] { "/query", "/tn", TaskName, "/xml", "/hresult" }, out err, out xml);
            if (rc == NotFound) return 0;
            if (rc != 0 || xml.IndexOf("<UserId>", StringComparison.OrdinalIgnoreCase) < 0) return -1;
            string sid; using (var me = WindowsIdentity.GetCurrent()) sid = me.User.Value;
            return xml.IndexOf("<UserId>" + sid + "</UserId>", StringComparison.OrdinalIgnoreCase) >= 0 ? 1 : 2;
        }

        const string OwnerUnknown = "Could not read the scheduled task's state (schtasks did not answer). Nothing was changed. Try again.";

        // ---------- 보통 권한 쪽 ----------

        /// <summary>
        /// 중개 도우미로 요청을 처리해 본다. false면 아무것도 보내지 않은 채로 쓸 수 없었다는 뜻이라
        /// 부르는 쪽이 UAC 방식으로 넘어가도 된다(whyNot에 까닭, 설치돼 있지 않으면 null).
        /// </summary>
        public static bool TryRun(List<string> args, int waitSec, bool envelope, string format, out Program.Outcome outcome, out string whyNot)
        {
            outcome = null; whyNot = null;
            string self = System.Reflection.Assembly.GetExecutingAssembly().Location;
            if (!File.Exists(InstalledExe)) return false;
            if (!SameFile(self, InstalledExe)) { whyNot = "The installed UAC-free helper is a different build. Run --setup again to update it."; return false; }

            var client = new NamedPipeClientStream(".", PipeName(), PipeDirection.InOut, PipeOptions.None, TokenImpersonationLevel.Anonymous);
            try
            {
                if (!Connect(client, 250))
                {
                    string err;
                    if (RunSchtasks(new[] { "/run", "/tn", TaskName }, out err) != 0) { whyNot = "The UAC-free helper task could not be started. Run --setup again."; return false; }
                    if (!Connect(client, 15000))
                    {
                        outcome = Program.Render(Result.Fail(ExitCodes.Busy, "busy", "The UAC-free helper did not answer. Another request may be using it; if not, run --setup again.", true), envelope, format);
                        return true;
                    }
                }
                // 지시문을 넘기기 전에, 붙은 상대가 보호된 폴더의 그 실행 파일인지 확인한다(같은 이름의 가짜 파이프 방지).
                uint serverPid;
                if (!GetNamedPipeServerProcessId(client.SafePipeHandle.DangerousGetHandle(), out serverPid)
                    || !IsInstalledElevatedHelper(serverPid))
                {
                    outcome = Program.Render(Result.Fail(ExitCodes.Error, "error", "The process answering on the helper pipe is not the installed helper. Nothing was sent.", true), envelope, format);
                    return true;
                }
                string lost = "The UAC-free helper stopped before reporting a result. Check Skydive before sending again.";
                try
                {
                    // 요청 쓰기와 답 읽기를 한 기한 안에 둔다(상대가 읽지 않거나 멈춰도 끝없이 기다리지 않게).
                    // 쓰기를 시작한 뒤에는 보냈는지 알 수 없으므로 다시 보내라고 하지 않는다.
                    var read = Task.Run(() =>
                    {
                        var writer = new BinaryWriter(client, Encoding.UTF8);
                        writer.Write(Protocol);
                        writer.Write(args.Count);
                        foreach (string a in args) { byte[] b = Encoding.UTF8.GetBytes(a); writer.Write(b.Length); writer.Write(b); }
                        writer.Flush();
                        var reader = new BinaryReader(client, Encoding.UTF8);
                        var o = new Program.Outcome { ExitCode = reader.ReadInt32() };
                        o.Out = ReadBlock(reader, MaxReplyBytes);
                        o.Err = ReadBlock(reader, MaxReplyBytes);
                        return o;
                    });
                    if (read.Wait(TimeSpan.FromSeconds(waitSec))) outcome = read.Result;
                    else outcome = Program.Render(Result.Fail(ExitCodes.Timeout, "timeout", "The UAC-free helper did not report a result in time. The task may still be running; check Skydive before sending again.", false), envelope, format);
                }
                catch (AggregateException) { outcome = Program.Render(Result.Fail(ExitCodes.Error, "error", lost, false), envelope, format); }
                catch (Exception ex) when (ex is IOException || ex is InvalidDataException)
                {
                    outcome = Program.Render(Result.Fail(ExitCodes.Error, "error", lost, false), envelope, format);
                }
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                whyNot = "The UAC-free helper pipe refused this user. Run --setup again from this account.";
                return false;
            }
            finally { client.Dispose(); }
        }

        static bool Connect(NamedPipeClientStream client, int ms)
        {
            try { client.Connect(ms); return true; }
            catch (TimeoutException) { return false; }
            catch (IOException) { return false; }
        }

        // ---------- 관리자 권한 쪽(예약 작업이 띄운다) ----------

        public static int Serve()
        {
            // 자리(이름 붙은 뮤텍스)는 끝날 때 돌려준다. 강제로 죽어도 윈도우가 "버려진 뮤텍스"로 표시해 다음 도우미가 다시 쓸 수 있다.
            try { return ServeCore(); }
            finally { foreach (Mutex m in heldSlots) { try { m.ReleaseMutex(); } catch (ApplicationException) { } m.Dispose(); } }
        }

        static readonly List<Mutex> heldSlots = new List<Mutex>();

        /// <summary>
        /// 자리 하나를 잡는다. 자리는 번호가 붙은 뮤텍스 count개이고, 프로세스가 죽으면 저절로 풀린다(세마포어와 달리 새지 않는다).
        /// 돌려주는 값: true 잡음 / false 자리가 다 참. 뮤텍스를 만들 수 없으면(이름을 누가 먼저 잡았으면) 제한 없이 일한다.
        /// </summary>
        static bool TakeSlot(string kind, int count)
        {
            string prefix = "Local\\skydive-win-cli-broker-" + kind + "-" + PipeName().GetHashCode().ToString("x8") + "-";
            for (int i = 0; i < count; i++)
            {
                Mutex m;
                try { m = new Mutex(false, prefix + i); }
                catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException || ex is WaitHandleCannotBeOpenedException) { return true; }
                bool mine;
                try { mine = m.WaitOne(0); } catch (AbandonedMutexException) { mine = true; }
                if (mine) { heldSlots.Add(m); return true; }
                m.Dispose();
            }
            return false;
        }

        static int ServeCore()
        {
            HideConsole();
            if (!Program.IsElevated()) return ExitCodes.Elevation;
            // 보호된 폴더에 설치된 파일로 돌 때만 일한다.
            if (!string.Equals(System.Reflection.Assembly.GetExecutingAssembly().Location, InstalledExe, StringComparison.OrdinalIgnoreCase)) return ExitCodes.Usage;

            // 응답을 안 읽는 상대나 반복 실행으로 도우미가 끝없이 쌓이지 않게 한다(전체 12개, 그중 작업 보내기는 4개까지라
            // 멈추기·점검 자리는 늘 남는다).
            if (!TakeSlot("all", 12)) return ExitCodes.Busy;

            var security = new PipeSecurity();
            using (var me = WindowsIdentity.GetCurrent())
                security.AddAccessRule(new PipeAccessRule(me.User, PipeAccessRights.ReadWrite, AccessControlType.Allow));
            security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
            security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));

            // 도우미는 요청 하나만 받고 끝난다. 긴 작업이 도는 중에도 --stop이나 점검을 받을 수 있게,
            // 요청마다 예약 작업이 도우미를 하나씩 더 띄우고(작업 설정: 동시에 여러 개) 같은 이름의 파이프를 하나씩 연다.
            NamedPipeServerStream server;
            try { server = new NamedPipeServerStream(PipeName(), PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, security); }
            catch (IOException) { return ExitCodes.Busy; }
            catch (UnauthorizedAccessException) { return ExitCodes.Busy; } // 같은 이름을 누가 먼저 잡았다

            using (server)
            {
                IAsyncResult pending = server.BeginWaitForConnection(null, null);
                if (!pending.AsyncWaitHandle.WaitOne(20000)) return ExitCodes.Ok; // 아무도 안 왔다
                try { server.EndWaitForConnection(pending); } catch (IOException) { return ExitCodes.Error; }

                // 요청 읽기는 시간제한을 둔다(붙기만 하고 아무것도 안 보내는 상대 때문에 멈추지 않게).
                string[] args = null;
                var read = Task.Run(() => ReadRequest(server));
                try { if (read.Wait(10000)) args = read.Result; }
                catch (AggregateException) { args = null; }
                if (args == null) return ExitCodes.Error;

                Program.Outcome outcome;
                bool envelope = args.Contains("--json");
                try
                {
                    Options o = Program.Parse(args);
                    // 중개 도우미가 해 주는 일은 보내기·멈추기·점검뿐이다.
                    if (o.Help || o.Version || o.Setup || o.RemoveSetup || o.Broker || o.RelayPipe != null || o.OcrImage != null)
                        outcome = Program.Render(Result.Fail(ExitCodes.Usage, "usage", "That option is not available through the UAC-free helper.", false), o.Envelope, o.Format);
                    else if (!o.Check && !o.Stop && !TakeSlot("send", 4))
                        outcome = Program.Render(Result.Fail(ExitCodes.Busy, "busy", "Too many requests are waiting in the UAC-free helper. Nothing was sent.", true), o.Envelope, o.Format);
                    else
                    {
                        o.DumpDir = null;
                        o.Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); // 요청이 준 경로는 쓰지 않는다
                        outcome = Program.Execute(o);
                    }
                }
                catch (ArgumentException ex)
                {
                    outcome = Program.Render(Result.Fail(ExitCodes.Usage, "usage", ex.Message, false), envelope, "text");
                }
                catch (Exception ex)
                {
                    outcome = Program.Render(Result.Fail(ExitCodes.Error, "error", ex.GetType().Name + ": " + ex.Message, false), envelope, "text");
                }

                // 답 쓰기에도 기한을 둔다. 상대가 읽지 않으면 버리고 끝낸다(끝나면 남은 쓰기 스레드도 같이 끝난다).
                var send = Task.Run(() =>
                {
                    byte[] stdout = Encoding.UTF8.GetBytes(outcome.Out), stderr = Encoding.UTF8.GetBytes(outcome.Err);
                    var writer = new BinaryWriter(server, Encoding.UTF8);
                    writer.Write(outcome.ExitCode);
                    writer.Write(stdout.Length); writer.Write(stdout);
                    writer.Write(stderr.Length); writer.Write(stderr);
                    writer.Flush();
                    server.WaitForPipeDrain();
                });
                try { send.Wait(10000); }
                catch (AggregateException) { /* 부른 쪽이 먼저 끝났다 */ }
                return outcome.ExitCode;
            }
        }

        static string[] ReadRequest(Stream pipe)
        {
            try
            {
                var reader = new BinaryReader(pipe, Encoding.UTF8);
                if (reader.ReadInt32() != Protocol) return null;
                int count = reader.ReadInt32();
                if (count < 0 || count > MaxArgs) return null;
                var args = new string[count];
                for (int i = 0; i < count; i++) args[i] = ReadBlock(reader, MaxArgBytes);
                // 표준 입력을 읽게 하는 "-"는 받지 않는다(지시문은 부른 쪽이 글로 넘긴다).
                int literal = Array.IndexOf(args, "--");
                for (int i = 0; i < (literal < 0 ? args.Length : literal); i++) if (args[i] == "-") return null;
                return args;
            }
            catch (IOException) { return null; }
            catch (InvalidDataException) { return null; }
        }

        static string ReadBlock(BinaryReader reader, int limit)
        {
            int length = reader.ReadInt32();
            if (length < 0 || length > limit) throw new InvalidDataException();
            byte[] bytes = reader.ReadBytes(length);
            if (bytes.Length != length) throw new EndOfStreamException();
            return Encoding.UTF8.GetString(bytes);
        }

        // ---------- 설치·제거(관리자 권한에서) ----------

        public static Result Install(Options o)
        {
            string self = System.Reflection.Assembly.GetExecutingAssembly().Location;
            string myHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(o.Home) && !string.Equals(Path.GetFullPath(o.Home).TrimEnd('\\'), Path.GetFullPath(myHome).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                return Result.Fail(ExitCodes.Elevation, "setup_failed", "The administrator prompt was approved with a different account. --setup works only when your own account can approve it.", false);
            int owner = TaskOwner();
            if (owner < 0) return Result.Fail(ExitCodes.Error, "setup_failed", OwnerUnknown, false);
            if (owner == 2)
                return Result.Fail(ExitCodes.Error, "setup_failed", "The UAC-free helper on this PC is set up for another account, and only one account can use it. Nothing was changed. Run --remove-setup from that account first.", false);
            using (Stream probe = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(LauncherName))
                if (probe == null) return Result.Fail(ExitCodes.Error, "setup_failed", "This build does not contain the launcher, so it cannot do --setup. Nothing was changed. Rebuild with build.ps1.", false);
            bool hadTask = owner == 1;
            string warning = "";
            bool madeDir = false;
            try
            {
                madeDir = !Directory.Exists(InstallDir);
                Directory.CreateDirectory(InstallDir);
                if ((new DirectoryInfo(InstallDir).Attributes & FileAttributes.ReparsePoint) != 0)
                    return Result.Fail(ExitCodes.Error, "setup_failed", "The install folder is a link to another place. Remove it and run --setup again.", false);
                // 새 파일은 먼저 임시 이름으로 다 준비한 뒤에 한꺼번에 바꾼다(중간에 실패해도 기존 설치가 반쯤 바뀌지 않게).
                string newExe = InstalledExe + ".new", newLauncher = InstalledLauncher + ".new";
                try
                {
                    // 런처는 이 실행 파일 안에 들어 있는 것을 풀어 쓴다(이미 메모리에 실린 내용이라 바꿔치기할 수 없다).
                    using (Stream packed = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(LauncherName))
                    {
                        if (packed == null) return Result.Fail(ExitCodes.Error, "setup_failed", "This build does not contain the launcher, so it cannot do --setup. Rebuild with build.ps1.", false);
                        using (var target = new FileStream(newLauncher, FileMode.Create, FileAccess.Write, FileShare.None)) packed.CopyTo(target);
                    }
                    bool copyExe = !string.Equals(self, InstalledExe, StringComparison.OrdinalIgnoreCase);
                    if (copyExe)
                    {
                        // 승인된(= 지금 돌고 있는) 프로그램과 복사할 파일이 같은 파일인지 확인하고, 같은 핸들에서 복사한다.
                        // 1) 원본을 쓰기·삭제·이름 바꾸기가 막히게 연다. 열려 있는 동안에는 이 파일도, 이 파일이 든 폴더도 옮길 수 없다.
                        // 2) 그 상태에서 "지금 메모리에 실려 있는 이 프로그램 파일의 현재 이름"과 "연 핸들의 이름"을 견준다.
                        //    둘 다 그 순간의 실제 이름이라, 승인 뒤에 폴더를 옮기고 그 자리에 다른 파일을 놓았다면 서로 달라진다.
                        using (var source = new FileStream(self, FileMode.Open, FileAccess.Read, FileShare.Read))
                        {
                            string running = RunningImageNtPath(), opened = NtPathOf(source);
                            if (running == null || opened == null || !string.Equals(running, opened, StringComparison.OrdinalIgnoreCase))
                                return Result.Fail(ExitCodes.Error, "setup_failed", "This program file was moved or replaced while --setup was starting. Nothing was installed.", false);
                            using (var target = new FileStream(newExe, FileMode.Create, FileAccess.Write, FileShare.None)) source.CopyTo(target);
                        }
                    }
                    // 바꾸기: 기존 파일을 .old로 비켜 두고 새 파일을 들인다. 그 뒤 예약 작업 등록까지 하나라도 실패하면 기존 것을 되돌린다.
                    // "되돌려야 하는 백업이 있다"는 사실은 표식 파일(rollback.pending)로 적어 둔다:
                    //   표식이 있으면 *.old는 되돌릴 백업이고, 표식이 없으면 *.old는 성공한 설치가 미처 못 지운 찌꺼기다.
                    string oldExe = InstalledExe + ".old", oldLauncher = InstalledLauncher + ".old";
                    string marker = Path.Combine(InstallDir, "rollback.pending");
                    if (File.Exists(marker))
                    {
                        var stuck = new List<string>();
                        if (!Restore(oldExe, InstalledExe, false)) stuck.Add(Path.GetFileName(oldExe));
                        if (!Restore(oldLauncher, InstalledLauncher, false)) stuck.Add(Path.GetFileName(oldLauncher));
                        if (stuck.Count == 0) { TryDelete(marker); if (File.Exists(marker)) stuck.Add(Path.GetFileName(marker)); }
                        if (stuck.Count > 0)
                            return Result.Fail(ExitCodes.Error, "setup_failed", "An earlier failed setup left backups in " + InstallDir + " that could not be put back (" + string.Join(", ", stuck) + "). No new files were installed. Close any running skydive-win-cli and try again.", false);
                    }
                    else
                    {
                        // 표식이 없으면 *.old는 성공한 설치의 찌꺼기다. 지우고, 못 지우면 다른 이름(*.stale…)으로 비켜 둔다.
                        Discard(oldExe); Discard(oldLauncher);
                        string junk = Leftover(oldExe, oldLauncher);
                        if (junk.Length > 0)
                            return Result.Fail(ExitCodes.Error, "setup_failed", "Old files from an earlier setup are still in use (" + junk + " in " + InstallDir + "). No new files were installed. Close any running skydive-win-cli and try again.", false);
                    }
                    foreach (string stale in Directory.GetFiles(InstallDir, "*.stale*")) TryDelete(stale);
                    bool placedExe = false, placedLauncher = false;
                    string failure = null;
                    try
                    {
                        File.WriteAllText(marker, "");
                        if (copyExe && File.Exists(InstalledExe)) File.Move(InstalledExe, oldExe);
                        if (File.Exists(InstalledLauncher)) File.Move(InstalledLauncher, oldLauncher);
                        if (copyExe) { File.Move(newExe, InstalledExe); placedExe = true; }
                        File.Move(newLauncher, InstalledLauncher); placedLauncher = true;

                        // 작업 정의 파일도 보호된 폴더에 쓴다(사용자 임시 폴더에 쓰면 등록 전에 바꿔치기될 수 있다).
                        string xml = Path.Combine(InstallDir, "task.xml");
                        string sid; using (var me = WindowsIdentity.GetCurrent()) sid = me.User.Value;
                        File.WriteAllText(xml, TaskXml(sid, InstalledLauncher), Encoding.Unicode);
                        string err;
                        int rc = RunSchtasks(new[] { "/create", "/tn", TaskName, "/xml", xml, "/f" }, out err);
                        TryDelete(xml);
                        if (rc != 0) failure = "Could not register the scheduled task: " + err.Trim();
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    {
                        failure = "Could not install the helper: " + ex.Message;
                    }
                    if (failure != null)
                    {
                        // 되돌리기: 비켜 둔 기존 파일은 제자리로, 기존 파일이 없었으면 들여놓은 새 파일을 치운다.
                        // 못 한 것은 하나하나 모아서 사실대로 알린다.
                        var problems = new List<string>();
                        if (!Restore(oldExe, InstalledExe, placedExe))
                            problems.Add(File.Exists(oldExe) ? "the previous program was not restored (kept as " + Path.GetFileName(oldExe) + ")" : "the new program file could not be removed");
                        if (!Restore(oldLauncher, InstalledLauncher, placedLauncher))
                            problems.Add(File.Exists(oldLauncher) ? "the previous launcher was not restored (kept as " + Path.GetFileName(oldLauncher) + ")" : "the new launcher file could not be removed");
                        // 등록이 "실패"로 보였어도(예: 시간 초과) 실제로는 작업이 만들어졌을 수 있다. 전에 없던 작업이면 지운다.
                        // (전에 있던 작업이면 같은 경로·같은 계정을 가리키는 같은 정의라 그대로 둬도 된다.)
                        if (!hadTask)
                        {
                            int state = TaskState();
                            if (state == 1) { string ignored; RunSchtasks(new[] { "/delete", "/tn", TaskName, "/f" }, out ignored); state = TaskState(); }
                            if (state == 1) problems.Add("the scheduled task was created and could not be removed");
                            else if (state < 0) problems.Add("could not check whether a scheduled task was left behind");
                        }
                        if (Leftover(oldExe, oldLauncher).Length == 0)
                        {
                            TryDelete(marker);
                            if (File.Exists(marker)) problems.Add(Path.GetFileName(marker) + " could not be deleted (delete it before the next --setup)");
                        }
                        if (madeDir && problems.Count == 0)
                        {
                            // 처음 설치였으면 새로 만든 폴더도 치운다(임시 파일을 먼저 지워야 비어 있다).
                            TryDelete(newExe); TryDelete(newLauncher);
                            try { Directory.Delete(InstallDir); }
                            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { problems.Add("the new folder could not be removed"); }
                        }
                        return Result.Fail(ExitCodes.Error, "setup_failed", failure + (problems.Count == 0
                            ? " Everything was put back as it was."
                            : " Not everything could be put back in " + InstallDir + ": " + string.Join("; ", problems) + ". Run --setup again (it restores kept backups first) or --remove-setup to clean up."), false);
                    }
                    // 성공: 먼저 표식을 지워 "되돌릴 것 없음"으로 만든 다음 옛 파일을 지운다(못 지운 옛 파일은 다음 설치가 찌꺼기로 보고 지운다).
                    TryDelete(marker);
                    if (File.Exists(marker))
                        warning = " Warning: " + Path.GetFileName(marker) + " in " + InstallDir + " could not be deleted; delete it before running --setup again, or the old version will be restored.";
                    else
                    {
                        Discard(oldExe); Discard(oldLauncher);
                        string kept = Leftover(oldExe, oldLauncher);
                        if (kept.Length > 0)
                            warning = " Warning: old files are still in use and could not be cleaned up (" + kept + " in " + InstallDir + "); the next --setup will ask you to close whatever holds them.";
                    }
                }
                finally
                {
                    TryDelete(newExe); TryDelete(newLauncher);
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return Result.Fail(ExitCodes.Error, "setup_failed", "Could not install the helper: " + ex.Message, false);
            }
            string text = "Installed. From now on skydive-win-cli runs without the administrator prompt for this user. Undo with --remove-setup." + warning;
            return new Result { Ok = true, Kind = "setup", ExitCode = ExitCodes.Ok, Answer = text, Lines = new List<string> { text } };
        }

        static void TryDelete(string path)
        {
            try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        /// <summary>남아 있는 백업 파일 이름들(없으면 빈 글).</summary>
        static string Leftover(params string[] backups)
        {
            return string.Join(", ", backups.Where(File.Exists).Select(Path.GetFileName));
        }

        /// <summary>더는 필요 없는 옛 파일을 치운다. 지울 수 없으면(실행 중·읽기 전용) 되돌릴 백업으로 오인되지 않게 *.stale… 이름으로 옮긴다.</summary>
        static void Discard(string path)
        {
            if (!File.Exists(path)) return;
            TryDelete(path);
            if (!File.Exists(path)) return;
            try { File.Move(path, path + ".stale" + DateTime.UtcNow.Ticks.ToString("x")); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        /// <summary>
        /// 비켜 둔 파일(.old)이 있으면 제자리로 되돌린다. 없고 placedNew면(기존 파일 없이 새 파일만 들여놓았으면) 그 새 파일을 치운다.
        /// 돌려주는 값: 되돌릴 것이 없었거나 되돌렸으면 true, 되돌리지 못했으면 false(백업은 그대로 둔다).
        /// </summary>
        static bool Restore(string backup, string target, bool placedNew)
        {
            try
            {
                if (File.Exists(backup)) { File.Delete(target); File.Move(backup, target); }
                else if (placedNew) File.Delete(target);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        public static Result Remove()
        {
            string err = "";
            int owner = TaskOwner();
            if (owner < 0) return Result.Fail(ExitCodes.Error, "setup_failed", OwnerUnknown, false);
            if (owner == 2)
                return Result.Fail(ExitCodes.Error, "setup_failed", "The UAC-free helper on this PC belongs to another account. Nothing was changed. Run --remove-setup from that account.", false);
            if (owner == 1 && (RunSchtasks(new[] { "/delete", "/tn", TaskName, "/f" }, out err) != 0 || TaskState() != 0))
                return Result.Fail(ExitCodes.Error, "setup_failed", "Could not delete the scheduled task (or could not confirm it is gone): " + err.Trim(), false);
            try { if (Directory.Exists(InstallDir)) Directory.Delete(InstallDir, true); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return Result.Fail(ExitCodes.Error, "setup_failed", "The task was removed, but the installed copy could not be deleted: " + ex.Message, false);
            }
            string text = "Removed. skydive-win-cli will ask for administrator rights (UAC) again.";
            return new Result { Ok = true, Kind = "setup_removed", ExitCode = ExitCodes.Ok, Answer = text, Lines = new List<string> { text } };
        }

        static string TaskXml(string userSid, string exe)
        {
            Func<string, string> esc = s => System.Security.SecurityElement.Escape(s);
            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n"
                + "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n"
                + "  <RegistrationInfo><Description>Lets skydive-win-cli drive ChatGPT Skydive without an administrator prompt. Remove with: skydive-win-cli --remove-setup</Description></RegistrationInfo>\r\n"
                + "  <Principals><Principal id=\"Author\"><UserId>" + esc(userSid) + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\r\n"
                + "  <Settings><MultipleInstancesPolicy>Parallel</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>"
                + "<AllowHardTerminate>true</AllowHardTerminate><StartWhenAvailable>false</StartWhenAvailable><AllowStartOnDemand>true</AllowStartOnDemand><Enabled>true</Enabled><Hidden>false</Hidden>"
                + "<ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>4</Priority></Settings>\r\n"
                + "  <Actions Context=\"Author\"><Exec><Command>" + esc(exe) + "</Command></Exec></Actions>\r\n"
                + "</Task>\r\n";
        }

        /// <summary>지금 돌고 있는 이 프로그램 파일의 현재 이름(\Device\HarddiskVolumeN\… 꼴). 파일이 옮겨졌으면 옮겨진 이름이 나온다.</summary>
        static string RunningImageNtPath()
        {
            var sb = new StringBuilder(1024);
            uint n = K32GetMappedFileName(GetCurrentProcess(), GetModuleHandle(null), sb, (uint)sb.Capacity);
            return n == 0 ? null : sb.ToString(0, (int)n);
        }

        static string NtPathOf(FileStream file)
        {
            var sb = new StringBuilder(1024);
            uint n = GetFinalPathNameByHandle(file.SafeFileHandle.DangerousGetHandle(), sb, (uint)sb.Capacity, 0x2 /* VOLUME_NAME_NT */);
            return n == 0 || n >= sb.Capacity ? null : sb.ToString(0, (int)n);
        }

        /// <summary>파이프에 붙은 상대가 보호된 폴더의 그 실행 파일이고, 높은 권한으로 돌고 있는지.</summary>
        static bool IsInstalledElevatedHelper(uint pid)
        {
            if (!string.Equals(ImagePath(pid), InstalledExe, StringComparison.OrdinalIgnoreCase)) return false;
            // 보통 권한인 우리가 메모리 쓰기 권한으로 열 수 있는 프로세스는 높은 권한 도우미가 아니다.
            // (설치된 파일을 보통 권한으로 띄우고 코드를 끼워 넣어 가짜 파이프 서버로 쓰는 것을 걸러 낸다.)
            IntPtr writable = OpenProcess(0x0008 | 0x0020 /* PROCESS_VM_OPERATION | PROCESS_VM_WRITE */, false, pid);
            if (writable != IntPtr.Zero) { CloseHandle(writable); return false; }
            return true;
        }

        // ---------- 도구 ----------

        static int RunSchtasks(string[] args, out string error)
        {
            string ignored;
            return RunSchtasks(args, out error, out ignored);
        }

        static int RunSchtasks(string[] args, out string error, out string output)
        {
            error = ""; output = "";
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = Schtasks,
                    Arguments = string.Join(" ", args.Select(Program.QuoteArg)),
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true,
                };
                using (var p = Process.Start(psi))
                {
                    var stderr = p.StandardError.ReadToEndAsync();
                    var stdout = p.StandardOutput.ReadToEndAsync();
                    if (!p.WaitForExit(20000)) { try { p.Kill(); } catch (InvalidOperationException) { } return -1; }
                    if (stdout.Wait(2000)) output = stdout.Result;
                    if (!stderr.Wait(2000)) return p.ExitCode;
                    error = stderr.Result;
                    return p.ExitCode;
                }
            }
            catch (System.ComponentModel.Win32Exception ex) { error = ex.Message; return -1; }
        }

        static bool SameFile(string a, string b)
        {
            try
            {
                if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return true;
                byte[] x = File.ReadAllBytes(a), y = File.ReadAllBytes(b);
                return x.Length == y.Length && x.SequenceEqual(y);
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        static string ImagePath(uint pid)
        {
            IntPtr h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024);
                int size = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString(0, size) : null;
            }
            finally { CloseHandle(h); }
        }

        static void HideConsole()
        {
            IntPtr w = GetConsoleWindow();
            if (w != IntPtr.Zero) ShowWindow(w, 0 /* SW_HIDE */);
        }

        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetNamedPipeServerProcessId(IntPtr pipe, out uint serverProcessId);
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder name, ref int size);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern uint K32GetMappedFileName(IntPtr process, IntPtr address, StringBuilder name, uint size);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern uint GetFinalPathNameByHandle(IntPtr file, StringBuilder path, uint size, uint flags);
        [DllImport("kernel32.dll")] static extern IntPtr GetConsoleWindow();
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd, int cmd);
    }
}
