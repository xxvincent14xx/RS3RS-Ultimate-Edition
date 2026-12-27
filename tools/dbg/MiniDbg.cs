// Mini debogueur : lance un programme, attrape la premiere violation d'acces et affiche module+offset, registres et pile.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

static class MiniDbg
{
    [StructLayout(LayoutKind.Sequential)] struct STARTUPINFO { public int cb; public string r, d, t; public int x, y, xs, ys, xc, yc, fa, fl; public short sw, cr2; public IntPtr r2, hi, ho, he; }
    [StructLayout(LayoutKind.Sequential)] struct PI { public IntPtr hP, hT; public int pid, tid; }
    [StructLayout(LayoutKind.Explicit, Size = 96)] struct DEBUG_EVENT { [FieldOffset(0)] public int Code; [FieldOffset(4)] public int Pid; [FieldOffset(8)] public int Tid; [FieldOffset(12)] public int ExcCode; [FieldOffset(16)] public int ExcFlags; [FieldOffset(24)] public uint ExcAddr; [FieldOffset(28)] public int NParams; [FieldOffset(32)] public uint P0; [FieldOffset(36)] public uint P1; [FieldOffset(12)] public IntPtr hFile; [FieldOffset(20)] public uint BaseOfDll; [FieldOffset(16)] public uint BaseOfDllLoad; [FieldOffset(84)] public int FirstChance; }
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Ansi)] static extern bool CreateProcess(string app, string cmd, IntPtr pa, IntPtr ta, bool inh, int flags, IntPtr env, string dir, ref STARTUPINFO si, out PI pi);
    [DllImport("kernel32.dll")] static extern bool DebugActiveProcess(int pid);
    [DllImport("kernel32.dll")] static extern bool DebugSetProcessKillOnExit(bool k);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int acc, bool inh, int pid);
    [DllImport("kernel32.dll")] static extern bool WaitForDebugEvent(IntPtr ev, int ms);
    [DllImport("kernel32.dll")] static extern bool ContinueDebugEvent(int pid, int tid, uint status);
    [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr h, int code);
    [DllImport("kernel32.dll")] static extern IntPtr OpenThread(int acc, bool inh, int tid);
    [DllImport("kernel32.dll")] static extern bool Wow64GetThreadContext(IntPtr h, byte[] ctx);
    [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(IntPtr h, IntPtr a, byte[] buf, int n, out int r);
    [DllImport("psapi.dll", CharSet = CharSet.Ansi)] static extern int GetModuleFileNameEx(IntPtr h, IntPtr mod, StringBuilder sb, int n);
    [DllImport("psapi.dll")] static extern bool EnumProcessModulesEx(IntPtr h, IntPtr[] mods, int cb, out int need, int filter);
    [DllImport("psapi.dll")] static extern bool GetModuleInformation(IntPtr h, IntPtr mod, out MODINFO mi, int cb);
    [StructLayout(LayoutKind.Sequential)] struct MODINFO { public IntPtr Base; public int Size; public IntPtr Entry; }

    static string Where(IntPtr hp, uint addr)
    {
        var mods = new IntPtr[1024]; int need; if (!EnumProcessModulesEx(hp, mods, mods.Length * IntPtr.Size, out need, 1)) return "?";
        for (int i = 0; i < need / IntPtr.Size; i++)
        {
            MODINFO mi; GetModuleInformation(hp, mods[i], out mi, Marshal.SizeOf(typeof(MODINFO)));
            long b = mi.Base.ToInt64(); if (addr >= b && addr < b + mi.Size) { var sb = new StringBuilder(260); GetModuleFileNameEx(hp, mods[i], sb, 260); return System.IO.Path.GetFileName(sb.ToString()) + "+0x" + (addr - b).ToString("X"); }
        }
        return "?";
    }

    static int Main(string[] a)
    {
        var si = new STARTUPINFO(); si.cb = Marshal.SizeOf(si); PI pi = new PI();
        // a[0] = fichier texte : ligne 1 = exe, ligne 2 = ligne de commande complete, ligne 3 = dossier
        if (a[0].StartsWith("attach:")) { int ap = int.Parse(a[0].Substring(7)); if (!DebugActiveProcess(ap)) { Console.WriteLine("attache impossible " + Marshal.GetLastWin32Error()); return 1; } DebugSetProcessKillOnExit(false); pi.hP = OpenProcess(0x1FFFFF, false, ap); pi.pid = ap; Console.WriteLine("attache au pid " + ap); goto boucle; }
        var L = System.IO.File.ReadAllLines(a[0]);
        if (!CreateProcess(L[0], L[1], IntPtr.Zero, IntPtr.Zero, false, 1 | 2, IntPtr.Zero, L[2], ref si, out pi)) { Console.WriteLine("CreateProcess " + Marshal.GetLastWin32Error()); return 1; }
        boucle:
        IntPtr ev = Marshal.AllocHGlobal(256);
        while (true)
        {
            if (!WaitForDebugEvent(ev, 1800000)) { Console.WriteLine("delai"); TerminateProcess(pi.hP, 1); return 2; }
            var d = new DEBUG_EVENT(); d.Code = Marshal.ReadInt32(ev, 0); d.Pid = Marshal.ReadInt32(ev, 4); d.Tid = Marshal.ReadInt32(ev, 8); d.ExcCode = Marshal.ReadInt32(ev, 16); d.ExcAddr = (uint)Marshal.ReadInt64(ev, 32); d.P0 = (uint)Marshal.ReadInt64(ev, 48); d.P1 = (uint)Marshal.ReadInt64(ev, 56);
            uint cont = 0x00010002; // DBG_CONTINUE
            if (d.Code == 1)
            {
                uint code = (uint)d.ExcCode;
                if (code == 0xC0000005 && !System.Text.RegularExpressions.Regex.IsMatch(Where(pi.hP, d.ExcAddr), "^(Core|Engine|R6\\w*|RavenShield|WinDrv|D3DDrv|Window|Fire|IpDrv|DareAudio\\w*|Editor)\\.(dll|exe)", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                { Console.WriteLine("(ignore) violation dans " + Where(pi.hP, d.ExcAddr)); cont = 0x80010001; }
                else if (code == 0xC0000005 || code == 0xC00000FD)
                {
                    Console.WriteLine("VIOLATION D'ACCES a " + Where(pi.hP, d.ExcAddr) + " (eip=0x" + d.ExcAddr.ToString("X") + ") " + (d.P0 == 0 ? "lecture" : "ecriture") + " de 0x" + d.P1.ToString("X"));
                    var ctx = new byte[716]; BitConverter.GetBytes(0x10007).CopyTo(ctx, 0);
                    var ht = OpenThread(0x1FFFFF, false, d.Tid);
                    if (Wow64GetThreadContext(ht, ctx))
                    {
                        string[] rn = { "edi", "esi", "ebx", "edx", "ecx", "eax", "ebp", "eip", "cs", "efl", "esp" };
                        var sbr = new StringBuilder(); for (int i = 0; i < 11; i++) sbr.Append(rn[i] + "=" + BitConverter.ToUInt32(ctx, 156 + 4 * i).ToString("X8") + " "); Console.WriteLine(sbr);
                        uint esp = BitConverter.ToUInt32(ctx, 156 + 40); var st = new byte[512]; int rr; ReadProcessMemory(pi.hP, (IntPtr)esp, st, st.Length, out rr);
                        Console.WriteLine("pile (adresses dans un module) :");
                        for (int i = 0; i + 4 <= rr; i += 4) { uint v = BitConverter.ToUInt32(st, i); string w = Where(pi.hP, v); if (w != "?" && !w.StartsWith("ntdll")) Console.WriteLine("  [esp+" + i.ToString("X") + "] " + w); }
                        var code8 = new byte[32]; ReadProcessMemory(pi.hP, (IntPtr)(d.ExcAddr - 16), code8, 32, out rr); Console.WriteLine("code autour : " + BitConverter.ToString(code8));
                    }
                    TerminateProcess(pi.hP, 1); return 0;
                }
                if (code != 0x80000003 && code != 0x4000001F && code != 0x80000004) cont = 0x80010001; // non gere : laisse au programme
            }
            if (d.Code == 5) { Console.WriteLine("fin du processus sans violation d'acces"); return 0; }
            ContinueDebugEvent(d.Pid, d.Tid, cont);
        }
    }
}
