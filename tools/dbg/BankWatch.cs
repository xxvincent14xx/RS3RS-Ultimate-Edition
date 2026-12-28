// Surveille les banques DARE chargees dans le jeu, sans debogueur (lecture de la memoire du processus) :
// SNDDSound3DDLL_ret.dll garde une liste chainee des banques chargees (tete a +0x5DBBC ; noeud : nom a +4, suivant a +0x3C,
// d'apres SND_fn_bLoadBank). Note chaque changement de la liste jusqu'a la fermeture du jeu.
// Usage : BankWatch <journal.txt>      Compiler : csc /nologo /platform:x64 /out:BankWatch.exe BankWatch.cs
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

static class BankWatch
{
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int acc, bool inh, int pid);
    [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(IntPtr h, IntPtr a, byte[] buf, int n, out int r);
    [DllImport("psapi.dll", CharSet = CharSet.Ansi)] static extern int GetModuleFileNameEx(IntPtr h, IntPtr mod, StringBuilder sb, int n);
    [DllImport("psapi.dll")] static extern bool EnumProcessModulesEx(IntPtr h, IntPtr[] mods, int cb, out int need, int filter);

    static IntPtr hp;
    static uint U(uint a) { var b = new byte[4]; int r; return ReadProcessMemory(hp, (IntPtr)a, b, 4, out r) && r == 4 ? BitConverter.ToUInt32(b, 0) : 0; }
    static string S(uint a) { var b = new byte[64]; int r; if (!ReadProcessMemory(hp, (IntPtr)a, b, 64, out r)) return "?"; int n = 0; while (n < r && b[n] != 0) n++; return Encoding.ASCII.GetString(b, 0, n); }

    [DllImport("kernel32.dll")] static extern int VirtualQueryEx(IntPtr h, IntPtr a, out MBI m, int len);
    [StructLayout(LayoutKind.Sequential)] struct MBI { public IntPtr Base, AllocBase; public int AllocProt; public IntPtr Size; public int State, Protect, Type; }

    // File de DareAudio : objet UDareAudioSubsystem (vptr = DareAudio.dll+0x8340), TMap<FString, Banque*> a +0x40
    // (paires de 20 octets : HashNext, cle FString, valeur) ; Banque : FString nom, +0xC etat (0 a charger, 1 chargee, 2 a decharger), +0x10 type (0 Fix, 1 UC, 2 Map, 3 Gun).
    static uint dareObj;
    static uint FindDare(uint dareBase)
    {
        uint want = dareBase + 0x8340; long addr = 0x10000; var buf = new byte[0x10000];
        while (addr < 0x7FFF0000)
        {
            MBI m; if (VirtualQueryEx(hp, (IntPtr)addr, out m, Marshal.SizeOf(typeof(MBI))) == 0) break;
            long size = m.Size.ToInt64();
            if (m.State == 0x1000 && (m.Protect & 0x04) != 0 && m.Type == 0x20000) // engage, lecture-ecriture, prive
                for (long o = 0; o < size; o += buf.Length)
                {
                    int n = (int)Math.Min(buf.Length, size - o); int r;
                    if (!ReadProcessMemory(hp, (IntPtr)(m.Base.ToInt64() + o), buf, n, out r)) continue;
                    for (int i = 0; i + 4 <= r; i += 4)
                        if (BitConverter.ToUInt32(buf, i) == want)
                        {
                            uint obj = (uint)(m.Base.ToInt64() + o + i); uint num = U(obj + 0x44), max = U(obj + 0x48);
                            if (num <= max && max < 5000 && (num == 0 || U(obj + 0x40) != 0)) return obj;
                        }
                }
            addr = m.Base.ToInt64() + size;
        }
        return 0;
    }
    static string W(uint fstr) { uint data = U(fstr), num = U(fstr + 4); if (data == 0 || num == 0 || num > 200) return ""; var b = new byte[num * 2]; int r; ReadProcessMemory(hp, (IntPtr)data, b, b.Length, out r); return Encoding.Unicode.GetString(b, 0, Math.Max(0, r)).TrimEnd('\0'); }
    static string DareQueue()
    {
        uint data = U(dareObj + 0x40), num = U(dareObj + 0x44); if (num > 2000) return "?";
        var l = new List<string>();
        for (uint i = 0; i < num; i++) { uint v = U(data + 20 * i + 16); if (v == 0) continue; l.Add(W(v) + "(" + U(v + 0xC) + "," + U(v + 0x10) + ")"); }
        l.Sort(StringComparer.OrdinalIgnoreCase);
        return string.Join(", ", l.ToArray());
    }

    static int Main(string[] a)
    {
        var log = new StreamWriter(a[0], false) { AutoFlush = true };
        Process p = null;
        while (p == null) { var ps = Process.GetProcessesByName("RavenShield"); if (ps.Length > 0) p = ps[0]; else Thread.Sleep(1000); }
        hp = OpenProcess(0x0410, false, p.Id); // QUERY_INFORMATION | VM_READ
        log.WriteLine("{0:HH:mm:ss} jeu trouve, pid {1}", DateTime.Now, p.Id);
        uint mod = 0, dareBase = 0; DateTime lastScan = DateTime.MinValue; string lastQ = null;
        string last = null;
        while (!p.HasExited)
        {
            if (mod == 0)
            {
                var mods = new IntPtr[1024]; int need;
                if (EnumProcessModulesEx(hp, mods, mods.Length * IntPtr.Size, out need, 1))
                    for (int i = 0; i < need / IntPtr.Size; i++)
                    {
                        var sb = new StringBuilder(260); GetModuleFileNameEx(hp, mods[i], sb, 260);
                        if (sb.ToString().EndsWith("SNDDSound3DDLL_ret.dll", StringComparison.OrdinalIgnoreCase))
                        {
                            mod = (uint)mods[i].ToInt64(); log.WriteLine("SNDDSound3DDLL_ret.dll @ 0x{0:X}", mod);
                        }
                        if (sb.ToString().EndsWith("DareAudio.dll", StringComparison.OrdinalIgnoreCase)) dareBase = (uint)mods[i].ToInt64();
                    }
            }
            if (dareObj == 0 && dareBase != 0 && (DateTime.Now - lastScan).TotalSeconds > 5)
            {
                lastScan = DateTime.Now; dareObj = FindDare(dareBase);
                if (dareObj != 0)
                {
                    log.WriteLine("UDareAudioSubsystem @ 0x{0:X}", dareObj);
                    // dossier de langue des banques localisees (+0x5DB30), dossier par defaut (+0x5D118), dossiers de recherche (liste a +0x5DA20 : chemin, suivant a +0x100)
                    log.WriteLine("langue = \"{0}\", dossier par defaut = \"{1}\"", S(mod + 0x5DB30), S(mod + 0x5D118));
                    uint dn = U(mod + 0x5DA20); int g2 = 0; while (dn != 0 && g2++ < 20) { log.WriteLine("dossier : \"{0}\"", S(dn)); dn = U(dn + 0x100); }
                }
            }
            if (dareObj != 0)
            {
                string q = DareQueue();
                if (q != lastQ) { log.WriteLine("{0:HH:mm:ss} file DareAudio (etat,type) : {1}", DateTime.Now, q); lastQ = q; }
            }
            if (mod != 0)
            {
                var names = new List<string>(); uint n = U(mod + 0x5DBBC); int guard = 0;
                while (n != 0 && guard++ < 500) { names.Add(S(n + 4)); n = U(n + 0x3C); }
                names.Sort(StringComparer.OrdinalIgnoreCase);
                string cur = string.Join(", ", names.ToArray());
                if (cur != last) { log.WriteLine("{0:HH:mm:ss} {1} banques : {2}", DateTime.Now, names.Count, cur); last = cur; }
            }
            Thread.Sleep(2000);
        }
        log.WriteLine("{0:HH:mm:ss} jeu ferme", DateTime.Now);
        return 0;
    }
}
