using System;
using System.Collections.Generic;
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

    // Asks Windows for process paths by id. It never opens a handle to another process.
    class GameScanner
    {
        [StructLayout(LayoutKind.Sequential)]
        struct IdInfo { public IntPtr pid; public ushort len, max; public IntPtr buf; }
        [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int cls, ref IdInfo i, int size, IntPtr ret);
        [DllImport("kernel32.dll")] static extern bool K32EnumProcesses([Out] int[] ids, int bytes, out int needed);

        readonly GameList list;
        readonly int[] ids = new int[4096];
        readonly IntPtr buf = Marshal.AllocHGlobal(65534);
        Dictionary<int, string> known = new Dictionary<int, string>();
        public GameScanner(GameList l) { list = l; }

        string PathOf(int pid)
        {
            IdInfo i = new IdInfo(); i.pid = (IntPtr)pid; i.max = 65534; i.buf = buf;
            if (NtQuerySystemInformation(88, ref i, Marshal.SizeOf(typeof(IdInfo)), IntPtr.Zero) != 0) return "";
            return Marshal.PtrToStringUni(buf, i.len / 2);
        }

        // Path of a running game, or null.
        public string Find()
        {
            int bytes;
            if (!K32EnumProcesses(ids, ids.Length * 4, out bytes)) return null;
            Dictionary<int, string> now = new Dictionary<int, string>();
            string found = null;
            for (int n = 0; n < bytes / 4; n++)
            {
                string game;
                if (!known.TryGetValue(ids[n], out game)) { string p = PathOf(ids[n]); game = list.IsGame(p) ? p : null; }
                now[ids[n]] = game;
                if (game != null) found = game;
            }
            known = now;
            return found;
        }
    }
}
