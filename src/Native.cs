using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MouseDoubleClickFix
{
    // A low-level mouse hook. It only exists while Install() is in effect.
    class MouseHook
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Info { public int x, y; public uint mouseData, flags, time; public IntPtr extra; }
        delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, HookProc p, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n);

        readonly Engine engine;
        readonly HookProc proc;
        readonly Stopwatch clock = Stopwatch.StartNew();
        IntPtr handle = IntPtr.Zero;

        public MouseHook(Engine e) { engine = e; proc = OnMouse; }
        public bool Installed { get { return handle != IntPtr.Zero; } }
        public bool Install()
        {
            if (!Installed) handle = SetWindowsHookEx(14, proc, GetModuleHandle(null), 0);
            return Installed;
        }
        public void Remove()
        {
            if (Installed) UnhookWindowsHookEx(handle);
            handle = IntPtr.Zero;
        }

        IntPtr OnMouse(int code, IntPtr w, IntPtr l)
        {
            int b = -1; bool down = false;
            if (code >= 0)
                switch ((int)w)
                {
                    case 0x201: b = 0; down = true; break;
                    case 0x202: b = 0; break;
                    case 0x204: b = 1; down = true; break;
                    case 0x205: b = 1; break;
                    case 0x207: b = 2; down = true; break;
                    case 0x208: b = 2; break;
                    case 0x20B:
                    case 0x20C:
                        Info i = (Info)Marshal.PtrToStructure(l, typeof(Info));
                        b = (i.mouseData >> 16) == 1 ? 3 : 4; down = (int)w == 0x20B; break;
                }
            if (b >= 0 && engine.Handle(b, down, clock.Elapsed.TotalMilliseconds)) return (IntPtr)1;
            return CallNextHookEx(IntPtr.Zero, code, w, l);
        }
    }

    // Finds out whether the active window belongs to a game. It asks Windows for the
    // program's path by id and never opens a handle to another process.
    class GameWatcher
    {
        [StructLayout(LayoutKind.Sequential)]
        struct IdInfo { public IntPtr pid; public ushort len, max; public IntPtr buf; }
        [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int cls, ref IdInfo i, int size, IntPtr ret);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int pid);

        readonly GameList list;
        readonly IntPtr buf = Marshal.AllocHGlobal(65534);
        IntPtr lastWindow; int lastPid; string lastGame;
        public GameWatcher(GameList l) { list = l; }

        string PathOf(int pid)
        {
            IdInfo i = new IdInfo(); i.pid = (IntPtr)pid; i.max = 65534; i.buf = buf;
            if (NtQuerySystemInformation(88, ref i, Marshal.SizeOf(typeof(IdInfo)), IntPtr.Zero) != 0) return "";
            return Marshal.PtrToStringUni(buf, i.len / 2);
        }

        // Path of the game in the active window, or null.
        public string ActiveGame()
        {
            IntPtr window = GetForegroundWindow(); int pid = 0;
            if (window != IntPtr.Zero) GetWindowThreadProcessId(window, out pid);
            if (pid == 0 || (window == lastWindow && pid == lastPid)) return lastGame;   // no change, or focus is changing hands
            string path = PathOf(pid);
            lastWindow = window; lastPid = pid; lastGame = list.IsGame(path) ? path : null;
            return lastGame;
        }
    }
}
