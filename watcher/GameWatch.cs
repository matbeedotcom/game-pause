// Watches for a full-screen game and prints one JSON line when it starts and one when it ends.
//   GameWatch.exe [--never list] [--always list] [--end-delay seconds]    watch until the parent process exits
//   GameWatch.exe [--never list] [--always list] --probe [pid]            print what it sees for one process
// A list is program paths, folders or bare program names, separated by semicolons.
// Built with the C# compiler that ships with Windows (C# 5), see build.ps1.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;

static class GameWatch
{
    const int PollMs = 2000;
    const int PollsToConfirm = 2;          // full screen for ~4 s, so a flash of a window is not a game
    const long KnownGameVram = 200L << 20; // a game Windows or Steam knows
    const long UnknownAppVram = 1L << 30;  // anything else must really be using the GPU

    // Full-screen programs that use the GPU and are not games.
    static readonly string[] DefaultIgnore = {
        "explorer", "dwm", "claude", "chrome", "msedge", "firefox", "brave", "opera", "vivaldi",
        "nvidia overlay", "vlc", "mpv", "mpc-hc64", "potplayermini64", "obs64", "wallpaper32", "wallpaper64",
        "blender", "unity", "unrealeditor", "devenv", "code", "cursor", "windowsterminal", "powerpnt",
        "photoshop", "resolve", "mstsc", "lockapp", "steam", "steamwebhelper", "epicgameslauncher"
    };

    static readonly List<string> Never = new List<string>();
    static readonly List<string> Always = new List<string>();

    // How long a game must be gone before it counts as closed: a relaunch, or a launcher handing over to the
    // real game, within this time is still the same game.
    static int endDelayMs = 60000;

    static int Main(string[] args)
    {
        SetProcessDPIAware();
        Console.OutputEncoding = new UTF8Encoding(false);
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--never" && i + 1 < args.Length) AddPrograms(Never, args[++i]);
            else if (args[i] == "--always" && i + 1 < args.Length) AddPrograms(Always, args[++i]);
            else if (args[i] == "--end-delay" && i + 1 < args.Length) endDelayMs = int.Parse(args[++i]) * 1000;
            else if (args[i] == "--probe") return Probe(i + 1 < args.Length ? uint.Parse(args[i + 1]) : 0);
        }
        return Watch();
    }

    static void AddPrograms(List<string> list, string text)
    {
        foreach (string raw in text.Split(';'))
        {
            // "Copy as path" in Explorer adds quotes.
            string entry = raw.Trim().Trim('"').Trim().Replace('/', '\\').TrimEnd('\\');
            if (entry.Length > 0) list.Add(entry);
        }
    }

    // An entry with a backslash or a drive is a program's path or a folder holding it; any other is a program's name.
    static bool Matches(List<string> list, string path, string name)
    {
        foreach (string entry in list)
        {
            if (entry.IndexOf('\\') >= 0 || entry.EndsWith(":"))
            {
                if (path != null && (Same(path, entry) || path.StartsWith(entry + "\\", StringComparison.OrdinalIgnoreCase))) return true;
            }
            else if (Same(entry, name) || Same(entry, name + ".exe")) return true;
        }
        return false;
    }

    static bool IsUsuallyNotAGame(string name)
    {
        return Array.Exists(DefaultIgnore, known => Same(known, name));
    }

    static bool Same(string a, string b)
    {
        return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }

    static int Watch()
    {
        Process parent = ParentOfThis();
        uint candidate = 0;
        int seen = 0;
        Process game = null;
        string gameName = null;
        int endedAt = 0;

        while (parent == null || !parent.HasExited)
        {
            if (game == null || HasExited(game))
            {
                uint pid = ForegroundGame();
                seen = pid != 0 && pid == candidate ? seen + 1 : (pid != 0 ? 1 : 0);
                candidate = pid;

                // A relaunched game counts at once, while it is still loading and not yet full screen.
                Process next = gameName != null ? Running(gameName) : null;
                if (next != null || seen >= PollsToConfirm)
                {
                    if (next == null) next = Open(pid);
                    if (next != null)
                    {
                        if (gameName == null) Emit("start", next.ProcessName);
                        gameName = next.ProcessName;
                        game = next;
                        endedAt = 0;
                        seen = 0;
                    }
                }
                else if (gameName != null)
                {
                    if (endedAt == 0) endedAt = Environment.TickCount | 1;
                    else if (pid == 0 && unchecked(Environment.TickCount - endedAt) >= endDelayMs)
                    {
                        Emit("stop", gameName);
                        game = null;
                        gameName = null;
                        endedAt = 0;
                    }
                }
            }
            Thread.Sleep(PollMs);
        }
        return 0;
    }

    static void Emit(string ev, string name)
    {
        Console.WriteLine("{\"event\":\"" + ev + "\",\"name\":\"" + name.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"}");
        Console.Out.Flush();
    }

    // The process id of the game in front, or 0.
    static uint ForegroundGame()
    {
        IntPtr window = GetForegroundWindow();
        if (window == IntPtr.Zero || !IsFullScreen(window)) return 0;
        uint pid;
        GetWindowThreadProcessId(window, out pid);
        return pid != 0 && IsGame(pid) ? pid : 0;
    }

    static bool IsGame(uint pid)
    {
        string path = PathOf(pid);
        string name = NameOf(pid, path);
        if (name == null || Matches(Never, path, name) || StartedByClaude(pid)) return false;
        if (Matches(Always, path, name)) return true;
        if (IsUsuallyNotAGame(name)) return false;
        return DedicatedVram(pid) >= (IsKnownGame(path) ? KnownGameVram : UnknownAppVram);
    }

    static bool IsFullScreen(IntPtr window)
    {
        if (!IsWindowVisible(window) || IsIconic(window)) return false;
        StringBuilder cls = new StringBuilder(64);
        GetClassName(window, cls, cls.Capacity);
        string c = cls.ToString();
        if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd") return false;
        // A maximized normal window also covers the monitor when the taskbar hides itself.
        if (IsZoomed(window) && (GetWindowLong(window, -16) & 0x00C00000) == 0x00C00000) return false;

        RECT r;
        MONITORINFO m = new MONITORINFO();
        m.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
        if (!GetWindowRect(window, out r) || !GetMonitorInfo(MonitorFromWindow(window, 2), ref m)) return false;
        return r.Left <= m.rcMonitor.Left && r.Top <= m.rcMonitor.Top
            && r.Right >= m.rcMonitor.Right && r.Bottom >= m.rcMonitor.Bottom;
    }

    // Windows keeps the games its Game Bar recognised here; Steam games live under steamapps\common.
    static bool IsKnownGame(string path)
    {
        if (path == null) return false;
        if (path.IndexOf("\\steamapps\\common\\", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        using (RegistryKey list = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children"))
        {
            if (list == null) return false;
            foreach (string id in list.GetSubKeyNames())
                using (RegistryKey entry = list.OpenSubKey(id))
                {
                    string exe = entry == null ? null : entry.GetValue("MatchedExeFullPath") as string;
                    if (exe != null && string.Equals(exe, path, StringComparison.OrdinalIgnoreCase)) return true;
                }
        }
        return false;
    }

    static long DedicatedVram(uint pid)
    {
        long total = 0;
        try
        {
            PerformanceCounterCategory category = new PerformanceCounterCategory("GPU Process Memory");
            string prefix = "pid_" + pid + "_";
            foreach (string instance in category.GetInstanceNames())
                if (instance.StartsWith(prefix, StringComparison.Ordinal))
                    using (PerformanceCounter counter = new PerformanceCounter("GPU Process Memory", "Dedicated Usage", instance, true))
                        total += counter.RawValue;
        }
        catch (InvalidOperationException) { } // the process went away, or no GPU counters
        return total;
    }

    // A game or render window Claude itself launched is part of its work, not a reason to pause it.
    static bool StartedByClaude(uint pid)
    {
        Dictionary<uint, uint> parents = new Dictionary<uint, uint>();
        Dictionary<uint, string> names = new Dictionary<uint, string>();
        IntPtr snapshot = CreateToolhelp32Snapshot(2, 0);
        if (snapshot == new IntPtr(-1)) return false;
        try
        {
            PROCESSENTRY32 e = new PROCESSENTRY32();
            e.dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32));
            for (bool ok = Process32First(snapshot, ref e); ok; ok = Process32Next(snapshot, ref e))
            {
                parents[e.th32ProcessID] = e.th32ParentProcessID;
                names[e.th32ProcessID] = e.szExeFile;
            }
        }
        finally { CloseHandle(snapshot); }

        uint at = pid;
        for (int depth = 0; depth < 32 && parents.ContainsKey(at); depth++)
        {
            uint up = parents[at];
            string name;
            if (up == 0 || up == at || !names.TryGetValue(up, out name) || StartTime(up) > StartTime(at)) return false;
            if (string.Equals(name, "claude.exe", StringComparison.OrdinalIgnoreCase)) return true;
            at = up;
        }
        return false;
    }

    static long StartTime(uint pid)
    {
        IntPtr h = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
        if (h == IntPtr.Zero) return 0;
        long created, exited, kernel, user;
        bool ok = GetProcessTimes(h, out created, out exited, out kernel, out user);
        CloseHandle(h);
        return ok ? created : 0;
    }

    static string PathOf(uint pid)
    {
        IntPtr h = OpenProcess(0x1000, false, pid);
        if (h == IntPtr.Zero) return null;
        StringBuilder path = new StringBuilder(1024);
        int size = path.Capacity;
        bool ok = QueryFullProcessImageName(h, 0, path, ref size);
        CloseHandle(h);
        return ok ? path.ToString() : null;
    }

    static string NameOf(uint pid, string path)
    {
        if (path != null) return Path.GetFileNameWithoutExtension(path);
        Process p = Open(pid);
        return p == null ? null : p.ProcessName;
    }

    static Process Open(uint pid)
    {
        try { return Process.GetProcessById((int)pid); }
        catch (ArgumentException) { return null; }
    }

    static Process Running(string name)
    {
        foreach (Process p in Process.GetProcessesByName(name))
            if (!HasExited(p)) return p;
        return null;
    }

    // Anti-cheat can refuse the handle HasExited needs; the process list still answers.
    static bool HasExited(Process p)
    {
        try { return p.HasExited; }
        catch (System.ComponentModel.Win32Exception)
        {
            Process now = Open((uint)p.Id);
            return now == null || now.ProcessName != p.ProcessName;
        }
    }

    static Process ParentOfThis()
    {
        uint me = (uint)Process.GetCurrentProcess().Id;
        IntPtr snapshot = CreateToolhelp32Snapshot(2, 0);
        try
        {
            PROCESSENTRY32 e = new PROCESSENTRY32();
            e.dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32));
            for (bool ok = Process32First(snapshot, ref e); ok; ok = Process32Next(snapshot, ref e))
                if (e.th32ProcessID == me) return Open(e.th32ParentProcessID);
        }
        finally { CloseHandle(snapshot); }
        return null;
    }

    static int Probe(uint pid)
    {
        IntPtr window = GetForegroundWindow();
        bool front = pid == 0;
        if (front) GetWindowThreadProcessId(window, out pid);
        string path = PathOf(pid);
        string name = NameOf(pid, path);
        Console.WriteLine("process        " + name + " (" + pid + ")");
        Console.WriteLine("path           " + path);
        if (front) Console.WriteLine("full screen    " + IsFullScreen(window));
        Console.WriteLine("known game     " + IsKnownGame(path));
        Console.WriteLine("GPU memory MB  " + (DedicatedVram(pid) >> 20));
        Console.WriteLine("never list     " + Matches(Never, path, name));
        Console.WriteLine("always list    " + Matches(Always, path, name));
        Console.WriteLine("not a game     " + IsUsuallyNotAGame(name));
        Console.WriteLine("from Claude    " + StartedByClaude(pid));
        return 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct PROCESSENTRY32
    {
        public uint dwSize, cntUsage, th32ProcessID;
        public IntPtr th32DefaultHeapID;
        public uint th32ModuleID, cntThreads, th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile;
    }

    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr w);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr w);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr w, int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr w, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr w, out RECT r);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr w, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO i);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int f, StringBuilder s, ref int n);
    [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr h, out long c, out long e, out long k, out long u);
    [DllImport("kernel32.dll")] static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32FirstW")] static extern bool Process32First(IntPtr s, ref PROCESSENTRY32 e);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32NextW")] static extern bool Process32Next(IntPtr s, ref PROCESSENTRY32 e);
}
