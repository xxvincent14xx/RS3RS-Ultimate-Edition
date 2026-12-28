using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

// Banques de sons Ubisoft (moteur DARE) de Rainbow Six 3.
//   SbTool dump <banque>                               : affiche les entrees (PC .SB0 version 0x0B, Xbox .SB2 version 0x000A0007)
//   SbTool build <xbox.SB2> <sortie.SB0> <vgmstream-cli.exe> : refait une banque PC (sons PCM internes) a partir d'une banque Xbox
//
// Format (d'apres vgmstream, src/meta/ubi_sb.c, et des banques PC du jeu) :
//   en-tete, section 1 (evenements, ceux que les objets Sound des .uax designent par leur identifiant),
//   section 2 (ressources : son 0x01, tirage au hasard 0x0A, silence 0x0F...), section X (tables des tirages),
//   section 3 (sous-blocs de donnees : id + taille), puis les donnees des sons internes.
//   Identifiant = groupe (16 bits hauts, propre a la banque) + numero.
class SbTool
{
    const int PcE1 = 0x5c, PcE2 = 0x7c, XbE1 = 0x64, XbE2 = 0x8c;

    static int Main(string[] a)
    {
        if (a.Length >= 2 && a[0] == "dump") { Dump(a[1]); return 0; }
        if (a.Length >= 4 && a[0] == "build") { Build(a[1], a[2], a[3]); return 0; }
        if (a.Length >= 5 && a[0] == "merge") { Merge(a[1], a[2], a[3], a[4]); return 0; }
        if (a.Length >= 5 && a[0] == "sp0add") { var n = new List<string>(); for (int i = 4; i < a.Length; i++) n.Add(a[i]); Sp0Add(a[1], a[2], a[3], n); return 0; }
        Console.WriteLine("SbTool dump <banque> | SbTool build <xbox.SB2> <sortie.SB0> <vgmstream-cli.exe>");
        Console.WriteLine("SbTool sp0add <MacArthur.SP0 d'origine> <sortie.SP0> <SNDDSound3DDLL_ret.dll> <banque>...  (banques localisees : sounds\\int)");
        return 1;
    }

    class Bank { public uint Ver; public int N1, N2, N3, XSize, O1, O2, OX, O3, E1, E2; public byte[] B; }

    static Bank Open(string path)
    {
        var k = new Bank(); k.B = File.ReadAllBytes(path); k.Ver = BitConverter.ToUInt32(k.B, 0);
        if (k.Ver == 0x0B) { k.N1 = I(k.B, 4); k.N2 = I(k.B, 0x0c); k.N3 = I(k.B, 0x14); k.XSize = I(k.B, 0x1c); k.O1 = 0x20; k.E1 = PcE1; k.E2 = PcE2; }
        else if (k.Ver == 0x000A0007) { k.N1 = I(k.B, 4); k.N2 = I(k.B, 8); k.N3 = I(k.B, 0x0c); k.XSize = I(k.B, 0x10); k.O1 = 0x1c; k.E1 = XbE1; k.E2 = XbE2; }
        else throw new Exception("version de banque inconnue " + k.Ver.ToString("X8"));
        k.O2 = k.O1 + k.E1 * k.N1; k.OX = k.O2 + k.E2 * k.N2; k.O3 = k.OX + k.XSize;
        return k;
    }

    static void Dump(string path)
    {
        var k = Open(path); var b = k.B;
        Console.WriteLine("version {0:X8} evenements={1} ressources={2} sous-blocs={3} X={4:X} donnees@{5:X} taille={6:X}", k.Ver, k.N1, k.N2, k.N3, k.XSize, k.O3 + 8 * k.N3, b.Length);
        for (int i = 0; i < k.N1; i++) { int o = k.O1 + k.E1 * i; Console.WriteLine("E{0,-3} id={1:X8} type={2:X} -> R{3}", i, I(b, o), I(b, o + 4), I(b, o + 8)); }
        for (int i = 0; i < k.N2; i++)
        {
            int o = k.O2 + k.E2 * i, t = I(b, o + 4);
            string s = "";
            if (t == 0x0A) { int xo = I(b, o + 0x0c), n = I(b, o + 0x18); for (int j = 0; j < n; j++) s += " R" + I(b, k.OX + xo + 12 * j) + "(" + I(b, k.OX + xo + 12 * j + 4).ToString("X") + ")"; }
            if (t == 0x01) s = " taille=" + I(b, o + 8).ToString("X") + " pos=" + I(b, o + 0x10).ToString("X");
            Console.WriteLine("R{0,-3} id={1:X8} type={2:X}{3}", i, I(b, o), t, s);
        }
    }

    static void Build(string sb2, string outPath, string vgm)
    {
        var x = Open(sb2); if (x.Ver != 0x000A0007) throw new Exception("il faut une banque Xbox (.SB2)");
        var xb = x.B;
        string tmp = Path.Combine(Path.GetTempPath(), "sbtool_" + Process.GetCurrentProcess().Id); Directory.CreateDirectory(tmp);

        // modeles d'entrees PC : champs recopies d'une vraie banque de voix PC (sens inconnu pour la plupart)
        byte[] evt = new byte[PcE1]; evt[4] = 7; W(evt, 0x10, 0x170000);
        for (int j = 0x18; j < 0x28; j += 4) W(evt, j, -2);
        W(evt, 0x34, 1); W(evt, 0x38, 1); W(evt, 0x40, 1); W(evt, 0x44, 1); W(evt, 0x48, 0x19);
        byte[] aud = new byte[PcE2]; W(aud, 0x18, 1); W(aud, 0x74, 1); W(aud, 0x78, -1);
        byte[] rnd = new byte[PcE2];

        var s1 = new List<byte>(); var s2 = new List<byte>(); var data = new List<byte>();
        for (int i = 0; i < x.N1; i++)
        {
            int o = x.O1 + XbE1 * i; var e = (byte[])evt.Clone();
            Array.Copy(xb, o, e, 0, 4);          // identifiant
            Array.Copy(xb, o + 8, e, 8, 4);      // ressource (index en section 2)
            s1.AddRange(e);
        }
        int sub = 0;
        for (int i = 0; i < x.N2; i++)
        {
            int o = x.O2 + XbE2 * i, t = I(xb, o + 4);
            if (t == 0x0A)
            {
                var r = (byte[])rnd.Clone();
                Array.Copy(xb, o, r, 0, 8); Array.Copy(xb, o + 0x0c, r, 0x0c, 4); Array.Copy(xb, o + 0x18, r, 0x18, 4); // id, type, position dans X, nombre : meme disposition
                s2.AddRange(r); continue;
            }
            short[] pcm; int rate, ch;
            if (t == 0x01)
            {
                sub++;
                string wav = Path.Combine(tmp, sub + ".wav");
                var p = Process.Start(new ProcessStartInfo(vgm, "-s " + sub + " -o \"" + wav + "\" \"" + sb2 + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true });
                p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd(); p.WaitForExit();
                if (!File.Exists(wav)) throw new Exception("vgmstream n'a pas decode le son " + sub);
                ReadWav(wav, out pcm, out rate, out ch);
            }
            else { Console.WriteLine("  R" + i + " type " + t.ToString("X") + " -> silence"); rate = 22050; ch = 1; pcm = new short[rate / 10]; }
            int size = pcm.Length * 2;
            var en = (byte[])aud.Clone();
            Array.Copy(xb, o, en, 0, 4); en[4] = 1;
            W(en, 0x08, size); W(en, 0x0c, 0); W(en, 0x10, data.Count);
            W(en, 0x14, t == 0x01 ? I(xb, o + 0x14) : unchecked((int)0xfff60000)); // volume (meme champ sur Xbox)
            W(en, 0x2c, pcm.Length / ch); W(en, 0x30, size); W(en, 0x3c, rate * 2 * ch); W(en, 0x40, rate);
            en[0x44] = 16; en[0x45] = 0; en[0x46] = (byte)ch; en[0x47] = 0; W(en, 0x48, 1);
            var nm = Encoding.ASCII.GetBytes(string.Format("X{0:X8}.wav", I(xb, o))); Array.Copy(nm, 0, en, 0x4c, nm.Length);
            s2.AddRange(en);
            foreach (var v in pcm) { data.Add((byte)v); data.Add((byte)(v >> 8)); }
        }
        var outb = new List<byte>();
        foreach (int v in new[] { 0x0B, x.N1, -1, x.N2, -1, 1, -1, x.XSize }) outb.AddRange(BitConverter.GetBytes(v));
        outb.AddRange(s1); outb.AddRange(s2);
        for (int j = 0; j < x.XSize; j++) outb.Add(xb[x.OX + j]);           // tables des tirages : meme format
        outb.AddRange(BitConverter.GetBytes(0)); outb.AddRange(BitConverter.GetBytes(data.Count));
        outb.AddRange(data);
        File.WriteAllBytes(outPath, outb.ToArray());
        Directory.Delete(tmp, true);
        Console.WriteLine("{0} : {1} evenements, {2} ressources dont {3} sons, {4} octets", Path.GetFileName(outPath), x.N1, x.N2, sub, outb.Count);
    }

    // merge : garde une banque PC entiere et redirige certains de ses evenements vers des sons Xbox.
    // Fichier de correspondance, une ligne par evenement PC :  <id PC hex>|<banque.SB2>:<id Xbox hex>[|<banque.SB2>:<id Xbox hex>...]
    // Chaque evenement redirige pointe vers un tirage au hasard (ressource 0x0A) entre tous les sons Xbox cites
    // (un evenement Xbox qui est lui-meme un tirage apporte tous ses sons). Les sons Xbox sont decodes (vgmstream) en PCM
    // et ajoutes a la fin des donnees de la banque PC ; les evenements non cites gardent leurs sons PC.
    static void Merge(string pcPath, string outPath, string vgm, string mapPath)
    {
        var p = Open(pcPath); if (p.Ver != 0x0B || p.N3 != 1) throw new Exception("il faut une banque PC (.SB0) a un seul bloc de donnees");
        var pb = p.B; int dataStart = p.O3 + 8, oldData = I(pb, p.O3 + 4);
        string tmp = Path.Combine(Path.GetTempPath(), "sbtool_" + Process.GetCurrentProcess().Id); Directory.CreateDirectory(tmp);
        byte[] aud = new byte[PcE2]; W(aud, 0x18, 1); W(aud, 0x74, 1); W(aud, 0x78, -1);

        var s2 = new List<byte>(); var xt = new List<byte>(); var data = new List<byte>();
        int nRes = p.N2, group = I(pb, p.O1) & unchecked((int)0xFFFF0000), nextId = 0x7000;
        var evRes = new Dictionary<int, int>();                 // index d'evenement PC -> nouvelle ressource
        var decoded = new Dictionary<string, int>();            // "banque|sous-son" -> index de ressource ajoutee
        var xbCache = new Dictionary<string, Bank>(StringComparer.OrdinalIgnoreCase);
        int mapped = 0, skipped = 0;
        foreach (var raw in File.ReadAllLines(mapPath))
        {
            var f = raw.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries); for (int q = 0; q < f.Length; q++) f[q] = f[q].Trim(); if (f.Length < 2 || f[0].StartsWith("#")) continue;
            int pcId = Convert.ToInt32(f[0], 16), ev = -1;
            for (int i = 0; i < p.N1; i++) if (I(pb, p.O1 + PcE1 * i) == pcId) ev = i;
            if (ev < 0) { Console.WriteLine("  evenement PC absent : " + f[0]); skipped++; continue; }
            var members = new List<int>();
            for (int k = 1; k < f.Length; k++)
            {
                int c = f[k].LastIndexOf(':'); string sb2 = f[k].Substring(0, c); int xid = Convert.ToInt32(f[k].Substring(c + 1), 16);
                Bank x; if (!xbCache.TryGetValue(sb2, out x)) xbCache[sb2] = x = Open(sb2);
                int xr = -1; for (int i = 0; i < x.N1; i++) if (I(x.B, x.O1 + XbE1 * i) == xid) xr = I(x.B, x.O1 + XbE1 * i + 8);
                if (xr < 0) { Console.WriteLine("  evenement Xbox absent : " + f[k]); continue; }
                var srcs = new List<int>(); int t = I(x.B, x.O2 + XbE2 * xr + 4);
                if (t == 0x01) srcs.Add(xr);
                else if (t == 0x0A) { int xo = I(x.B, x.O2 + XbE2 * xr + 0x0c), n = I(x.B, x.O2 + XbE2 * xr + 0x18); for (int j = 0; j < n; j++) srcs.Add(I(x.B, x.OX + xo + 12 * j)); }
                foreach (int r in srcs)
                {
                    if (I(x.B, x.O2 + XbE2 * r + 4) != 0x01) continue;
                    int sub = 0; for (int i = 0; i <= r; i++) if (I(x.B, x.O2 + XbE2 * i + 4) == 0x01) sub++;   // numero du son pour vgmstream
                    string key = sb2 + "|" + sub; int idx;
                    if (!decoded.TryGetValue(key, out idx))
                    {
                        string wav = Path.Combine(tmp, decoded.Count + ".wav");
                        var pr = Process.Start(new ProcessStartInfo(vgm, "-s " + sub + " -o \"" + wav + "\" \"" + sb2 + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true });
                        pr.StandardOutput.ReadToEnd(); pr.StandardError.ReadToEnd(); pr.WaitForExit();
                        if (!File.Exists(wav)) throw new Exception("vgmstream n'a pas decode " + key);
                        short[] pcm; int rate, ch; ReadWav(wav, out pcm, out rate, out ch);
                        int size = pcm.Length * 2; var en = (byte[])aud.Clone();
                        W(en, 0, group | nextId++); en[4] = 1;
                        W(en, 0x08, size); W(en, 0x0c, 0); W(en, 0x10, oldData + data.Count);
                        W(en, 0x14, I(x.B, x.O2 + XbE2 * r + 0x14));
                        W(en, 0x2c, pcm.Length / ch); W(en, 0x30, size); W(en, 0x3c, rate * 2 * ch); W(en, 0x40, rate);
                        en[0x44] = 16; en[0x46] = (byte)ch; W(en, 0x48, 1);
                        var nm = Encoding.ASCII.GetBytes(string.Format("X{0:X8}.wav", I(x.B, x.O2 + XbE2 * r))); Array.Copy(nm, 0, en, 0x4c, nm.Length);
                        s2.AddRange(en); idx = nRes++; decoded[key] = idx;
                        foreach (var v in pcm) { data.Add((byte)v); data.Add((byte)(v >> 8)); }
                    }
                    if (!members.Contains(idx)) members.Add(idx);
                }
            }
            if (members.Count == 0) { skipped++; continue; }
            var rnd = new byte[PcE2]; W(rnd, 0, group | nextId++); rnd[4] = 0x0A;
            W(rnd, 0x0c, p.XSize + xt.Count); W(rnd, 0x18, members.Count);
            for (int j = 0; j < members.Count; j++)
            {
                int prob = 65536 / members.Count + (j < 65536 % members.Count ? 1 : 0);
                xt.AddRange(BitConverter.GetBytes(members[j])); xt.AddRange(BitConverter.GetBytes(prob)); xt.AddRange(BitConverter.GetBytes(0));
            }
            s2.AddRange(rnd); evRes[ev] = nRes++; mapped++;
        }
        var outb = new List<byte>();
        var head = new byte[0x20]; Array.Copy(pb, head, 0x20); W(head, 0x0c, nRes); W(head, 0x1c, p.XSize + xt.Count); outb.AddRange(head);
        var s1 = new byte[PcE1 * p.N1]; Array.Copy(pb, p.O1, s1, 0, s1.Length);
        foreach (var kv in evRes) W(s1, PcE1 * kv.Key + 8, kv.Value);
        outb.AddRange(s1);
        for (int j = p.O2; j < p.OX; j++) outb.Add(pb[j]); outb.AddRange(s2);
        for (int j = p.OX; j < p.O3; j++) outb.Add(pb[j]); outb.AddRange(xt);
        outb.AddRange(BitConverter.GetBytes(I(pb, p.O3))); outb.AddRange(BitConverter.GetBytes(oldData + data.Count));
        for (int j = dataStart; j < dataStart + oldData; j++) outb.Add(pb[j]); outb.AddRange(data);
        File.WriteAllBytes(outPath, outb.ToArray());
        Directory.Delete(tmp, true);
        Console.WriteLine("{0} : {1} evenements rediriges ({2} ignores), {3} sons ajoutes, {4} octets", Path.GetFileName(outPath), mapped, skipped, decoded.Count, outb.Count);
    }

    // Projet DARE (MacArthur.SP0) : le moteur ne charge que les banques qu'il y trouve.
    // En fin de fichier (0x78 + [0x3c] = 0x2854, taille [0x38]), table de hachage de 256 seaux { int n ; n x (char nom[0x28] ; int localise) } ;
    // localise = 1 : banque dans sounds\int. Seau = hachage de Pearson du nom en minuscules, extension comprise
    // (SNDDSound3DDLL_ret.dll+0x3750, table de 256 int a +0x48138 lue dans la DLL du jeu ; verifie sur les 368 noms d'origine).
    // L'en-tete (0x14 : debut du bloc, 0x18 : sa taille ; 0x38 : taille de la table) est mis a jour.
    static int[] Pearson;
    static int Sp0Hash(string name)
    {
        var s = Encoding.ASCII.GetBytes(name.ToLowerInvariant()); if (s.Length == 0 || s.Length > 0x24) return -1;
        int h1 = (sbyte)s[0], h2 = h1 + 1;
        for (int i = 1; i < s.Length; i++) { int c = (sbyte)s[i]; h2 = Pearson[(c ^ h2) & 0xff]; h1 = Pearson[(c ^ h1) & 0xff]; }
        return h2 & 0xff;
    }
    static void Sp0Add(string inPath, string outPath, string dllPath, List<string> banks)
    {
        var dll = File.ReadAllBytes(dllPath); Pearson = new int[256];
        for (int i = 0; i < 256; i++) Pearson[i] = BitConverter.ToInt32(dll, 0x48138 + 4 * i);
        var b = File.ReadAllBytes(inPath);
        if (Encoding.ASCII.GetString(b, 0, 4) != "BANK" || I(b, 0x14) + I(b, 0x18) != b.Length || 0x78 + I(b, 0x3c) != 0x2854 || I(b, 0x38) != b.Length - 0x2854) throw new Exception("SP0 inattendu");
        const int start = 0x2854, buckets = 256;
        var outb = new List<byte>(); for (int i = 0; i < start; i++) outb.Add(b[i]);
        int p = start, nb = 0, added = 0;
        while (p < b.Length)
        {
            int n = I(b, p); p += 4;
            var entries = new List<byte[]>(); var have = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int k = 0; k < n; k++)
            {
                var e = new byte[0x2c]; Array.Copy(b, p, e, 0, 0x2c); p += 0x2c; entries.Add(e);
                int z = 0; while (z < 0x28 && e[z] != 0) z++; string en = Encoding.ASCII.GetString(e, 0, z); have.Add(en);
                if (Sp0Hash(en) != nb) throw new Exception("hachage incoherent pour " + en + " (DLL ou SP0 d'une autre version ?)");
            }
            foreach (var name0 in banks)
            {
                // « nom@0 » : banque non localisee (sounds\ au lieu de sounds\<langue>\)
                int loc = name0.EndsWith("@0") ? 0 : 1; string name = loc == 0 ? name0.Substring(0, name0.Length - 2) : name0;
                string nm = name.EndsWith(".SB0", StringComparison.OrdinalIgnoreCase) ? name : name + ".SB0";
                if (Sp0Hash(nm) != nb) continue;
                if (have.Contains(nm)) continue;
                var e = new byte[0x2c]; var s = Encoding.ASCII.GetBytes(nm); if (s.Length >= 0x28) throw new Exception("nom trop long : " + nm);
                Array.Copy(s, e, s.Length); W(e, 0x28, loc); entries.Add(e); added++;
            }
            outb.AddRange(BitConverter.GetBytes(entries.Count)); foreach (var e in entries) outb.AddRange(e);
            nb++;
        }
        if (nb != buckets) throw new Exception("seaux : " + nb);
        var r = outb.ToArray(); W(r, 0x18, r.Length - I(r, 0x14)); W(r, 0x38, r.Length - start); // 0x38 : taille de la table des banques (debut = 0x78 + [0x3c])
        File.WriteAllBytes(outPath, r);
        Console.WriteLine("{0} : {1} entrees ajoutees ({2} seaux), {3} octets", Path.GetFileName(outPath), added, nb, r.Length);
    }

    static void ReadWav(string path, out short[] pcm, out int rate, out int ch)
    {
        var b = File.ReadAllBytes(path); int p = 12; rate = 0; ch = 0; pcm = null;
        while (p + 8 <= b.Length)
        {
            string id = Encoding.ASCII.GetString(b, p, 4); int n = I(b, p + 4);
            if (id == "fmt ") { ch = BitConverter.ToInt16(b, p + 10); rate = I(b, p + 12); if (BitConverter.ToInt16(b, p + 22) != 16) throw new Exception("WAV non 16 bits"); }
            if (id == "data") { pcm = new short[n / 2]; Buffer.BlockCopy(b, p + 8, pcm, 0, n / 2 * 2); }
            p += 8 + n + (n & 1);
        }
        if (pcm == null) throw new Exception("WAV sans donnees : " + path);
    }

    static int I(byte[] b, int o) { return BitConverter.ToInt32(b, o); }
    static void W(byte[] b, int o, int v) { Array.Copy(BitConverter.GetBytes(v), 0, b, o, 4); }
    static byte[] Hex(string s) { var r = new byte[s.Length / 2]; for (int i = 0; i < r.Length; i++) r[i] = Convert.ToByte(s.Substring(2 * i, 2), 16); return r; }
}
