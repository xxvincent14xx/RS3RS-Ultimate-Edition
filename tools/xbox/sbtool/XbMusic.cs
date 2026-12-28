using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

// Musique Xbox (flux en couches) pour le jeu PC.
//   XbMusic <xbox.SB2> <STREAM.SS2 Xbox> <modele PC .SB0> <nom> <groupe hexa> <type de flux> <dossier de sortie>
// Sortie : <nom>.SB0 (banque PC = modele, identifiants passes au groupe donne, ressource « couches » pointant sur <nom>.SS0)
// et <nom>.SS0 (flux PC). Le flux Xbox (blocs « version 4 ») est recopie sans recompression en blocs « version 3 »
// (seul format de couches du jeu PC). Formats : vgmstream, src/meta/ubi_sb.c et ubi_sb_streamfile.h.
//   v4 : 0x00 4, 0x04 couches, 0x08 taille, 0x0c nb blocs, 0x10 en-tete de bloc, 0x14 taille de bloc (fixe), 0x18 min,
//        0x1c taille des en-tetes, 0x20+4N taille d'en-tete par couche, puis les en-tetes ; blocs : numero, position, 3, tailles, donnees
//   v3 : 0x00 3, 0x04 couches, 0x08 taille, 0x0c en-tete de bloc, 0x10 taille de bloc (fixe), 0x14 min,
//        0x18 taille des en-tetes, 0x1c+4N taille d'en-tete par couche, puis les en-tetes ; blocs : numero, position, tailles, donnees
// Ressource couches (PC 0x7c octets, Xbox 0x8c) : 0x0c position dans la section X, 0x20 nb couches, 0x30 nom du fichier,
// 0x58 position, 0x60 taille ; section X : 0x14 par couche (0x00 frequence, 0x06 voies, 0x08 type de flux, 0x10 echantillons).
// Sequence (0x0c) : duree en 1/65536 s a +0x20 (PC) et a +0x1c de son entree en section X.
class XbMusic
{
    static int I(byte[] b, int o) { return BitConverter.ToInt32(b, o); }
    static void W(byte[] b, int o, int v) { Array.Copy(BitConverter.GetBytes(v), 0, b, o, 4); }
    static void W(List<byte> l, int v) { l.AddRange(BitConverter.GetBytes(v)); }

    static int Main(string[] a)
    {
        if (a.Length < 7) { Console.WriteLine("XbMusic <xbox.SB2> <STREAM.SS2> <modele.SB0> <nom> <groupe hexa> <type de flux> <dossier>"); return 1; }
        // 8e argument « prison » : banque du modele aux identifiants du groupe, flux du modele garde (musique de secours)
        bool keep = a.Length > 7 && a[7] == "prison";
        string name = a[3]; int group = Convert.ToInt32(a[4], 16); int stype = int.Parse(a[5]); string outDir = a[6];

        // banque Xbox : ressource couches
        var x = File.ReadAllBytes(a[0]);
        if (I(x, 0) != 0x000A0007) throw new Exception("banque Xbox attendue");
        int xn1 = I(x, 4), xn2 = I(x, 8), xxs = I(x, 0x10), xo2 = 0x1c + 0x64 * xn1, xox = xo2 + 0x8c * xn2;
        int xr = -1; for (int r = 0; r < xn2; r++) if (I(x, xo2 + 0x8c * r + 4) == 0x0d) xr = xo2 + 0x8c * r;
        if (xr < 0) throw new Exception("pas de flux en couches dans la banque Xbox");
        int layers = I(x, xr + 0x20), soff = I(x, xr + 0x58), ssize = I(x, xr + 0x60), xtab = xox + I(x, xr + 0x0c);
        int rate = I(x, xtab), samples = I(x, xtab + 0x10);
        Console.WriteLine("Xbox : {0} couches, {1} Hz, {2} echantillons ({3:0.0} s), flux {4:X} +{5:X}, type {6}", layers, rate, samples, samples / (double)rate, soff, ssize, I(x, xtab + 8));

        if (keep) { var bk = File.ReadAllBytes(a[2]); int k1 = I(bk, 4), k2 = I(bk, 0x0c), kp = 0x20; for (int e = 0; e < k1 + k2; e++) { int p = e < k1 ? kp + 0x5c * e : kp + 0x5c * k1 + 0x7c * (e - k1); W(bk, p, (I(bk, p) & 0xFFFF) | (group << 16)); } File.WriteAllBytes(Path.Combine(outDir, name + ".SB0"), bk); Console.WriteLine("{0}.SB0 : modele garde (secours), groupe {1:X4}", name, group); return 0; }

        // flux Xbox v4 -> v3
        var s = new byte[ssize];
        using (var f = File.OpenRead(a[1])) { f.Seek(soff, SeekOrigin.Begin); int got = 0; while (got < ssize) { int n = f.Read(s, got, ssize - got); if (n <= 0) throw new Exception("STREAM.SS2 trop court"); got += n; } }
        if (I(s, 0) != 4 || I(s, 4) != layers) throw new Exception("flux Xbox : version " + I(s, 0));
        int nblocks = I(s, 0x0c), bh4 = I(s, 0x10), bs4 = I(s, 0x14), min = I(s, 0x18);
        var hsz = new int[layers]; int hsum = 0; for (int i = 0; i < layers; i++) { hsz[i] = I(s, 0x20 + 4 * i); hsum += hsz[i]; }
        int head4 = 0x20 + 4 * layers + hsum;
        int bh3 = 0x08 + 4 * layers, bs3 = bs4 - (bh4 - bh3), head3 = 0x1c + 4 * layers + hsum;
        var o = new List<byte>();
        W(o, 3); W(o, layers); W(o, 0); W(o, bh3); W(o, bs3); W(o, min); W(o, 4 * layers + hsum);
        for (int i = 0; i < layers; i++) W(o, hsz[i]);
        for (int i = 0; i < hsum; i++) o.Add(s[0x20 + 4 * layers + i]);
        int done = 0;
        for (int p = head4; p + bh4 <= ssize; p += bs4)
        {
            int num = I(s, p); if (num != done + 1) break;
            var sizes = new int[layers]; int sum = 0; for (int i = 0; i < layers; i++) { sizes[i] = I(s, p + bh4 - 4 * layers + 4 * i); sum += sizes[i]; }
            if (sum > bs3 - bh3 || p + bh4 + sum > ssize) throw new Exception("bloc " + num + " incoherent");
            int start = o.Count;
            W(o, num); W(o, head3 + done * bs3); foreach (var z in sizes) W(o, z);
            for (int i = 0; i < sum; i++) o.Add(s[p + bh4 + i]);
            bool last = done + 1 == nblocks;
            if (!last) while (o.Count - start < bs3) o.Add(0);
            done++;
        }
        if (done != nblocks) Console.WriteLine("attention : {0} blocs lus sur {1}", done, nblocks);
        var ss = o.ToArray(); W(ss, 8, ss.Length);
        File.WriteAllBytes(Path.Combine(outDir, name + ".SS0"), ss);
        Console.WriteLine("{0}.SS0 : {1} blocs, {2} octets", name, done, ss.Length);

        // banque PC : modele, identifiants au nouveau groupe, flux remplace
        var b = File.ReadAllBytes(a[2]);
        if (I(b, 0) != 0x0B) throw new Exception("modele PC (.SB0 version 0x0B) attendu");
        int n1 = I(b, 4), n2 = I(b, 0x0c), o1 = 0x20, o2 = o1 + 0x5c * n1, ox = o2 + 0x7c * n2;
        for (int e = 0; e < n1; e++) { int p = o1 + 0x5c * e; W(b, p, (I(b, p) & 0xFFFF) | (group << 16)); }
        int dur = (int)Math.Round(samples * 65536.0 / rate), pr = -1;
        for (int r = 0; r < n2; r++)
        {
            int p = o2 + 0x7c * r; W(b, p, (I(b, p) & 0xFFFF) | (group << 16));
            int t = I(b, p + 4);
            if (t == 0x0c) { W(b, p + 0x20, dur); W(b, ox + I(b, p + 0x0c) + 0x1c, dur); }
            if (t == 0x0d) pr = p;
        }
        if (pr < 0) throw new Exception("pas de flux en couches dans le modele");
        if (I(b, pr + 0x20) != layers) throw new Exception("le modele n'a pas " + layers + " couches");
        W(b, pr + 0x08, ss.Length); W(b, pr + 0x10, 0); W(b, pr + 0x58, 0); W(b, pr + 0x60, ss.Length);
        var nm = Encoding.ASCII.GetBytes(name + ".SS0"); if (nm.Length >= 0x28) throw new Exception("nom trop long");
        for (int i = 0; i < 0x28; i++) b[pr + 0x30 + i] = i < nm.Length ? nm[i] : (byte)0;
        int tab = ox + I(b, pr + 0x0c);
        for (int i = 0; i < layers; i++)
        {
            int p = tab + 0x14 * i, q = xtab + 0x14 * i;
            W(b, p, I(x, q)); b[p + 6] = x[q + 6]; b[p + 7] = x[q + 7]; W(b, p + 8, stype); W(b, p + 0x10, I(x, q + 0x10));
        }
        File.WriteAllBytes(Path.Combine(outDir, name + ".SB0"), b);
        Console.WriteLine("{0}.SB0 : {1} evenements, groupe {2:X4}, duree {3:0.0} s, flux type {4}", name, n1, group, samples / (double)rate, stype);
        return 0;
    }
}
