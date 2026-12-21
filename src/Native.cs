using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace SkydiveWinCli
{
    internal static class Native
    {
        public delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);

        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hwnd, StringBuilder sb, int max);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();

        /// <summary>창을 맨 앞으로 가져온다. 윈도우는 뒤에서 도는 프로그램의 요청을 자주 거절하므로, 지금 맨 앞 창의 입력 줄에 잠깐 붙어서 요청한다.</summary>
        public static bool BringToFront(IntPtr hwnd)
        {
            if (GetForegroundWindow() == hwnd) return true;
            IntPtr fg = GetForegroundWindow();
            uint me = GetCurrentThreadId(), other = fg == IntPtr.Zero ? 0 : GetWindowThreadProcessId(fg, out uint _);
            bool attached = other != 0 && other != me && AttachThreadInput(me, other, true);
            try { BringWindowToTop(hwnd); SetForegroundWindow(hwnd); }
            finally { if (attached) AttachThreadInput(me, other, false); }
            for (int i = 0; i < 10 && GetForegroundWindow() != hwnd; i++) System.Threading.Thread.Sleep(50);
            return GetForegroundWindow() == hwnd;
        }
        [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint count, INPUT[] inputs, int size);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT
        {
            public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo;
        }

        // x64에서 INPUT은 40바이트: type(4) + 채움(4) + 가장 큰 멤버(MOUSEINPUT 32바이트)
        [StructLayout(LayoutKind.Explicit, Size = 40)]
        public struct INPUT
        {
            [FieldOffset(0)] public uint type;
            [FieldOffset(8)] public KEYBDINPUT ki;
        }

        public const ushort VK_RETURN = 0x0D;
        public const ushort VK_CONTROL = 0x11;
        const uint INPUT_KEYBOARD = 1;
        const uint KEYEVENTF_KEYUP = 2;

        static INPUT Key(ushort vk, bool up)
        {
            var i = new INPUT { type = INPUT_KEYBOARD };
            i.ki = new KEYBDINPUT { wVk = vk, dwFlags = up ? KEYEVENTF_KEYUP : 0 };
            return i;
        }

        /// <summary>
        /// Enter(또는 Ctrl+Enter)를 누른다. 돌려주는 값은 실제로 들어간 입력 수(0이면 아무것도 안 들어감).
        /// 일부만 들어갔으면 눌린 채 남은 키가 없도록 키 떼기를 한 번 더 보낸다.
        /// </summary>
        /// <summary>Ctrl+Shift+Space(Skydive 기본 단축키)를 누른다. 들어간 키 입력 수를 돌려준다(6이면 모두 들어감).</summary>
        public static int PressCtrlShiftSpace()
        {
            const ushort VK_SHIFT = 0x10, VK_SPACE = 0x20;
            var arr = new[] { Key(VK_CONTROL, false), Key(VK_SHIFT, false), Key(VK_SPACE, false), Key(VK_SPACE, true), Key(VK_SHIFT, true), Key(VK_CONTROL, true) };
            int sent = (int)SendInput((uint)arr.Length, arr, Marshal.SizeOf(typeof(INPUT)));
            if (sent > 0 && sent < arr.Length)
            {
                var ups = new[] { Key(VK_SPACE, true), Key(VK_SHIFT, true), Key(VK_CONTROL, true) };
                SendInput((uint)ups.Length, ups, Marshal.SizeOf(typeof(INPUT)));
            }
            return sent;
        }

        public static int PressEnter(bool withCtrl, out int expected)
        {
            var list = new List<INPUT>();
            if (withCtrl) list.Add(Key(VK_CONTROL, false));
            list.Add(Key(VK_RETURN, false));
            list.Add(Key(VK_RETURN, true));
            if (withCtrl) list.Add(Key(VK_CONTROL, true));
            var arr = list.ToArray();
            expected = arr.Length;
            int sent = (int)SendInput((uint)arr.Length, arr, Marshal.SizeOf(typeof(INPUT)));
            if (sent > 0 && sent < arr.Length)
            {
                var ups = withCtrl ? new[] { Key(VK_RETURN, true), Key(VK_CONTROL, true) } : new[] { Key(VK_RETURN, true) };
                SendInput((uint)ups.Length, ups, Marshal.SizeOf(typeof(INPUT)));
            }
            return sent;
        }

        [DllImport("kernel32.dll", SetLastError = true)] public static extern bool GetNamedPipeClientProcessId(IntPtr pipe, out uint clientProcessId);

        public sealed class Win
        {
            public IntPtr Handle; public string Class; public RECT Rect; public bool Visible;
            public int Width => Rect.Right - Rect.Left;
            public int Height => Rect.Bottom - Rect.Top;
        }

        public static List<Win> WindowsOf(ICollection<int> pids)
        {
            var result = new List<Win>();
            EnumWindows((h, l) =>
            {
                GetWindowThreadProcessId(h, out uint pid);
                if (pids.Contains((int)pid))
                {
                    var sb = new StringBuilder(256);
                    GetClassName(h, sb, sb.Capacity);
                    GetWindowRect(h, out RECT r);
                    result.Add(new Win { Handle = h, Class = sb.ToString(), Rect = r, Visible = IsWindowVisible(h) });
                }
                return true;
            }, IntPtr.Zero);
            return result;
        }

        // ---- winsqlite3 (윈도우 10 이상에 기본으로 들어 있는 SQLite) ----
        const string Sqlite = "winsqlite3.dll";
        public const int SQLITE_OK = 0, SQLITE_ROW = 100, SQLITE_DONE = 101, SQLITE_OPEN_READONLY = 1;
        [DllImport(Sqlite, CallingConvention = CallingConvention.Winapi)] public static extern int sqlite3_open_v2(byte[] filenameUtf8, out IntPtr db, int flags, IntPtr vfs);
        [DllImport(Sqlite, CallingConvention = CallingConvention.Winapi)] public static extern int sqlite3_close(IntPtr db);
        [DllImport(Sqlite, CallingConvention = CallingConvention.Winapi)] public static extern int sqlite3_busy_timeout(IntPtr db, int ms);
        [DllImport(Sqlite, CallingConvention = CallingConvention.Winapi)] public static extern int sqlite3_prepare_v2(IntPtr db, byte[] sqlUtf8, int nBytes, out IntPtr stmt, IntPtr tail);
        [DllImport(Sqlite, CallingConvention = CallingConvention.Winapi)] public static extern int sqlite3_step(IntPtr stmt);
        [DllImport(Sqlite, CallingConvention = CallingConvention.Winapi)] public static extern int sqlite3_finalize(IntPtr stmt);
        [DllImport(Sqlite, CallingConvention = CallingConvention.Winapi)] public static extern long sqlite3_column_int64(IntPtr stmt, int col);
        [DllImport(Sqlite, CallingConvention = CallingConvention.Winapi)] public static extern IntPtr sqlite3_column_blob(IntPtr stmt, int col);
        [DllImport(Sqlite, CallingConvention = CallingConvention.Winapi)] public static extern int sqlite3_column_bytes(IntPtr stmt, int col);
        [DllImport(Sqlite, CallingConvention = CallingConvention.Winapi)] public static extern int sqlite3_bind_int64(IntPtr stmt, int idx, long value);
    }
}
