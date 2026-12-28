// Traceur des banques DARE : lance le jeu sous debogueur et note chaque appel aux fonctions de banques
// (DareAudio.dll / SNDDSound3DDLL_ret.dll) avec ses arguments et sa valeur de retour.
// Usage : BankTrace <exe> "<ligne de commande>" <dossier> <journal.txt>   ou   BankTrace attach:<pid> - - <journal.txt>
// (la DRM Steam ferme le jeu lance sous debogueur : utiliser attach: une fois le jeu au menu)
// Compiler : csc /nologo /platform:x64 /out:BankTrace.exe BankTrace.cs
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

static class BankTrace
{
    [StructLayout(LayoutKind.Sequential)] struct STARTUPINFO { public int cb; public string r, d, t; public int x, y, xs, ys, xc, yc, fa, fl; public short sw, cr2; public IntPtr r2, hi, ho, he; }
    [StructLayout(LayoutKind.Sequential)] struct PI { public IntPtr hP, hT; public int pid, tid; }
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Ansi)] static extern bool CreateProcess(string app, string cmd, IntPtr pa, IntPtr ta, bool inh, int flags, IntPtr env, string dir, ref STARTUPINFO si, out PI pi);
    [DllImport("kernel32.dll")] static extern bool DebugActiveProcess(int pid);
    [DllImport("kernel32.dll")] static extern bool DebugActiveProcessStop(int pid);
    [DllImport("kernel32.dll")] static extern bool DebugSetProcessKillOnExit(bool k);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int acc, bool inh, int pid);
    [DllImport("kernel32.dll")] static extern bool WaitForDebugEvent(IntPtr ev, int ms);
    [DllImport("kernel32.dll")] static extern bool ContinueDebugEvent(int pid, int tid, uint status);
    [DllImport("kernel32.dll")] static extern IntPtr OpenThread(int acc, bool inh, int tid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll")] static extern bool Wow64GetThreadContext(IntPtr h, byte[] ctx);
    [DllImport("kernel32.dll")] static extern bool Wow64SetThreadContext(IntPtr h, byte[] ctx);
    [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(IntPtr h, IntPtr a, byte[] buf, int n, out int r);
    [DllImport("kernel32.dll")] static extern bool WriteProcessMemory(IntPtr h, IntPtr a, byte[] buf, int n, out int w);
    [DllImport("kernel32.dll")] static extern bool FlushInstructionCache(IntPtr h, IntPtr a, int n);

    static IntPtr hp; static StreamWriter log;
    class Bp { public string Name; public int NArgs; public byte Orig; public bool Ret; public uint Site; }
    static Dictionary<uint, Bp> bps = new Dictionary<uint, Bp>();
    static Dictionary<int, uint> rearm = new Dictionary<int, uint>(); // thread -> point d'arret a remettre apres le pas a pas

    // Fonctions suivies : nom d'export -> nombre d'arguments a afficher (-1 : methode UDareAudioSubsystem avec FString)
    static Dictionary<string, int> want = new Dictionary<string, int> {
        { "_SND_fn_bLoadBank@4", 1 }, { "_SND_fn_bUnLoadBank@4", 1 }, { "_SND_fn_bFileNameExist@4", 1 },
        { "_SND_fn_vResolveFileName@12", 3 }, { "_SND_fn_bLoadMap@4", 1 }, { "_SND_fn_bLoadSubMap@4", 1 },
        { "_SND_fn_bLoadDataInMem@16", 4 }, { "_SND_fn_bInitDataLoadSnd@4", 1 },
        { "?AddSoundBank@UDareAudioSubsystem@@UAEXVFString@@W4ELoadBankSound@@@Z", -1 },
        { "?LoadBankMap@UDareAudioSubsystem@@UAEXPAVULevel@@VFString@@@Z", -2 },
        { "?AddAndFindBankInSound@UDareAudioSubsystem@@UAEXPAVUSound@@W4ELoadBankSound@@@Z", 2 },
    };

    static byte[] Rd(uint a, int n) { var b = new byte[n]; int r; ReadProcessMemory(hp, (IntPtr)a, b, n, out r); if (r < n) Array.Resize(ref b, Math.Max(r, 0)); return b; }
    static uint U(uint a) { var b = Rd(a, 4); return b.Length == 4 ? BitConverter.ToUInt32(b, 0) : 0; }
    static void Wr(uint a, byte v) { int w; WriteProcessMemory(hp, (IntPtr)a, new[] { v }, 1, out w); FlushInstructionCache(hp, (IntPtr)a, 1); }

    static string Str(uint p)
    {
        if (p < 0x10000) return null;
        var b = Rd(p, 160); if (b.Length < 4) return null;
        int n = 0; while (n < b.Length && b[n] >= 0x20 && b[n] < 0x7f) n++;
        if (n >= 3 && (n == b.Length || b[n] == 0)) return "\"" + Encoding.ASCII.GetString(b, 0, n) + "\"";
        var sb = new StringBuilder(); for (int i = 0; i + 1 < b.Length; i += 2) { char c = (char)(b[i] | b[i + 1] << 8); if (c == 0) break; if (c < 0x20 || c > 0x7e) { sb = null; break; } sb.Append(c); }
        if (sb != null && sb.Length >= 3) return "L\"" + sb + "\"";
        return null;
    }
    static string Arg(uint v) { var s = Str(v); return s != null ? s : "0x" + v.ToString("X"); }

    static void Hook(uint baseAddr)
    {
        var mz = Rd(baseAddr, 0x400); if (mz.Length < 0x40 || mz[0] != 'M') return;
        uint pe = baseAddr + BitConverter.ToUInt32(mz, 0x3c);
        uint expRva = U(pe + 0x78); if (expRva == 0) return;
        uint ed = baseAddr + expRva;
        string dll = (Str(baseAddr + U(ed + 0x0c)) ?? "?").Trim('"');
        if (dll.IndexOf("DareAudio", StringComparison.OrdinalIgnoreCase) < 0 && dll.IndexOf("SNDDSound3D", StringComparison.OrdinalIgnoreCase) < 0) return;
        uint nNames = U(ed + 0x18), funcs = baseAddr + U(ed + 0x1c), names = baseAddr + U(ed + 0x20), ords = baseAddr + U(ed + 0x24);
        for (uint i = 0; i < nNames; i++)
        {
            string nm = (Str(baseAddr + U(names + 4 * i)) ?? "").Trim('"');
            if (!want.ContainsKey(nm)) continue;
            var ob = Rd(ords + 2 * i, 2); uint addr = baseAddr + U(funcs + 4 * (uint)BitConverter.ToUInt16(ob, 0));
            if (bps.ContainsKey(addr)) continue;
            var orig = Rd(addr, 1)[0]; bps[addr] = new Bp { Name = nm, NArgs = want[nm], Orig = orig }; Wr(addr, 0xCC);
            log.WriteLine("point d'arret {0} @ {1}!{2:X}", nm, dll, addr - baseAddr);
        }
        log.Flush();
    }

    static int Main(string[] a)
    {
        log = new StreamWriter(a[3], false) { AutoFlush = false };
        Environment.SetEnvironmentVariable("SteamAppId", "19830"); Environment.SetEnvironmentVariable("SteamGameId", "19830");
        var si = new STARTUPINFO(); si.cb = Marshal.SizeOf(si); PI pi = new PI();
        if (a[0].StartsWith("attach:"))
        {
            // La DRM Steam refuse un lancement sous debogueur : on s'attache au jeu deja lance (les DLL deja chargees arrivent en evenements LOAD_DLL).
            int ap = int.Parse(a[0].Substring(7));
            if (!DebugActiveProcess(ap)) { Console.WriteLine("attache impossible " + Marshal.GetLastWin32Error()); return 1; }
            DebugSetProcessKillOnExit(false); pi.hP = OpenProcess(0x1FFFFF, false, ap);
            log.WriteLine("attache au pid " + ap); log.Flush();
        }
        else if (!CreateProcess(a[0], "\"" + a[0] + "\" " + a[1], IntPtr.Zero, IntPtr.Zero, false, 1 | 2, IntPtr.Zero, a[2], ref si, out pi)) { Console.WriteLine("CreateProcess " + Marshal.GetLastWin32Error()); return 1; }
        hp = pi.hP;
        IntPtr ev = Marshal.AllocHGlobal(256);
        var t0 = DateTime.Now;
        while (true)
        {
            if (!WaitForDebugEvent(ev, 3600000)) { log.WriteLine("delai"); break; }
            int code = Marshal.ReadInt32(ev, 0), pid = Marshal.ReadInt32(ev, 4), tid = Marshal.ReadInt32(ev, 8);
            uint cont = 0x00010002;
            if (code == 6) Hook((uint)Marshal.ReadInt64(ev, 24));
            else if (code == 5) { log.WriteLine("fin du processus"); break; }
            else if (code == 1)
            {
                uint exc = (uint)Marshal.ReadInt32(ev, 16); uint addr = (uint)Marshal.ReadInt64(ev, 32);
                if ((exc == 0x4000001F || exc == 0x80000003) && bps.ContainsKey(addr)) OnBreak(tid, addr);
                else if ((exc == 0x4000001E || exc == 0x80000004) && rearm.ContainsKey(tid)) { uint ra = rearm[tid]; rearm.Remove(tid); if (bps.ContainsKey(ra)) Wr(ra, 0xCC); }
                else if (exc == 0x4000001F || exc == 0x80000003) { /* point d'arret initial du systeme */ }
                else { if (exc == 0xC0000005) log.WriteLine("violation d'acces 0x{0:X}", addr); cont = 0x80010001; }
            }
            ContinueDebugEvent(pid, tid, cont);
        }
        log.Flush(); log.Close();
        return 0;
    }

    static void OnBreak(int tid, uint addr)
    {
        var bp = bps[addr];
        var ht = OpenThread(0x1FFFFF, false, tid);
        var ctx = new byte[716]; BitConverter.GetBytes(0x10007).CopyTo(ctx, 0);
        Wow64GetThreadContext(ht, ctx);
        uint esp = BitConverter.ToUInt32(ctx, 196), eax = BitConverter.ToUInt32(ctx, 176), ecx = BitConverter.ToUInt32(ctx, 172);
        string t = DateTime.Now.ToString("HH:mm:ss.fff");
        if (bp.Ret)
        {
            log.WriteLine("{0} [{1}]   <- {2} = 0x{3:X}", t, tid, bp.Name, eax);
            Wr(addr, bp.Orig); bps.Remove(addr);
        }
        else
        {
            var sb = new StringBuilder(t + " [" + tid + "] " + bp.Name + "(");
            if (bp.NArgs == -1) sb.Append(Arg(U(esp + 4)) + ", type=" + U(esp + 16));            // FString par valeur (Data, Num, Max) puis enum
            else if (bp.NArgs == -2) sb.Append("level=0x" + U(esp + 4).ToString("X") + ", " + Arg(U(esp + 8)));
            else for (int i = 0; i < bp.NArgs; i++) sb.Append((i > 0 ? ", " : "") + Arg(U(esp + 4 + 4 * (uint)i)));
            sb.Append(")");
            if (bp.NArgs < 0 || bp.Name.StartsWith("?")) sb.Append(" this=0x" + ecx.ToString("X"));
            log.WriteLine(sb.ToString());
            uint ret = U(esp);
            if (!bps.ContainsKey(ret)) { bps[ret] = new Bp { Name = ShortName(bp.Name), Orig = Rd(ret, 1)[0], Ret = true }; Wr(ret, 0xCC); }
            // remettre l'octet d'origine, executer une instruction en pas a pas, puis reposer le point d'arret
            Wr(addr, bp.Orig); rearm[tid] = addr;
            BitConverter.GetBytes(BitConverter.ToUInt32(ctx, 192) | 0x100).CopyTo(ctx, 192);
        }
        BitConverter.GetBytes(addr).CopyTo(ctx, 184); // eip = adresse du point d'arret
        Wow64SetThreadContext(ht, ctx); CloseHandle(ht);
        log.Flush();
    }
    static string ShortName(string n) { int i = n.IndexOf('@', 1); return n.Substring(n.StartsWith("?") ? 1 : 0, (i > 0 ? i : n.Length) - (n.StartsWith("?") ? 1 : 0)); }
}
