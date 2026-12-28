// Outil de conversion des paquets Unreal 2 de la version Xbox de Rainbow Six 3 vers le format lu par le jeu PC.
//   PkgTool fixheader <fichier...>   : ajoute le champ "version moteur" absent des paquets Xbox de licence 19/20
//                                      (la table des noms est recopiee en fin de fichier, les donnees ne bougent pas)
//   PkgTool info <fichier>           : resume de l'en-tete
//   PkgTool remap <fichier> <regles> : redirige des imports (Paquet.Objet=NouveauPaquet) ; ajoute noms/imports en fin de fichier
//   PkgTool imports <fichier>        : liste les imports
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

static class PkgTool
{
    const int EngineVerForXbox = 160;

    class Hdr { public int Lic, Flags, NameCount, NameOffset, ExportCount, ExportOffset, ImportCount, ImportOffset, GenCount, SummaryEnd, EngineVer = -1; public bool HasEngineVer; }
    class Imp { public int ClassPackage, ClassName, Outer, ObjectName; }

    static int Main(string[] a)
    {
        try
        {
            if (a[0] == "fixheader") { for (int i = 1; i < a.Length; i++) FixHeader(a[i]); return 0; }
            if (a[0] == "info") { var h = ReadHdr(File.ReadAllBytes(a[1])); Console.WriteLine("lic=" + h.Lic + " names=" + h.NameCount + "@0x" + h.NameOffset.ToString("X") + " exports=" + h.ExportCount + "@0x" + h.ExportOffset.ToString("X") + " imports=" + h.ImportCount + "@0x" + h.ImportOffset.ToString("X") + " gens=" + h.GenCount + " enginever=" + (h.HasEngineVer ? h.EngineVer.ToString() : "absent")); return 0; }
            if (a[0] == "imports") { ListImports(a[1]); return 0; }
            if (a[0] == "remap") { Remap(a[1], a[2]); return 0; }
            if (a[0] == "exports") { ListExports(a[1], a.Length > 2 ? a[2] : null); return 0; }
            if (a[0] == "fixmodels") { for (int i = 1; i < a.Length; i++) FixModels(a[i]); return 0; }
            if (a[0] == "scansurfs") { ScanSurfs(a[1], a[2] == "pc"); return 0; }
            if (a[0] == "inject") { Inject(a[1], a[2], a[3]); return 0; }
            if (a[0] == "pcsounds") { PcSounds(a[1], a[2]); return 0; }
            if (a[0] == "striptext") { StripText(a[1], a[2]); return 0; }
            if (a[0] == "names")
            {   // PkgTool names <fichier> [index...] : table des noms (index = nom), ou seulement les index donnes
                var bb = File.ReadAllBytes(a[1]); var hh = ReadHdr(bb); int ee; var nn = ReadNames(bb, hh, out ee);
                if (a.Length > 2) { for (int k = 2; k < a.Length; k++) { int i = int.Parse(a[k]); Console.WriteLine(i + " = " + (i < nn.Count ? nn[i] : "?")); } }
                else for (int i = 0; i < nn.Count; i++) Console.WriteLine(i + " = " + nn[i]);
                return 0;
            }
            if (a[0] == "modeltail")
            {   // PkgTool modeltail <fichier> <export> pc|xbox [octets] : position apres les surfaces + octets suivants
                var bb = File.ReadAllBytes(a[1]); var hh = ReadHdr(bb); int ee; var nn = ReadNames(bb, hh, out ee); var xs = ReadExports(bb, hh);
                bool pc = a[3] == "pc"; int show = a.Length > 4 ? int.Parse(a[4]) : 256;
                foreach (var x in xs)
                {
                    if (nn[x.Name] != a[2]) continue;
                    int p = x.Off; ReadIndex(bb, ref p); p += 41;
                    int vc = ReadIndex(bb, ref p); p += 12 * vc; int pcn = ReadIndex(bb, ref p); p += 12 * pcn;
                    int nc = ReadIndex(bb, ref p);
                    for (int k = 0; k < nc; k++) { p += 37 + (pc ? 16 : 0); for (int f = 0; f < 7; f++) ReadIndex(bb, ref p); p += 16 + 16 + 23; }
                    int sc = ReadIndex(bb, ref p);
                    for (int k = 0; k < sc; k++) { ReadIndex(bb, ref p); p += 4; for (int f = 0; f < 5; f++) ReadIndex(bb, ref p); ReadIndex(bb, ref p); p += 16 + (pc ? 14 : 4) + 4; }
                    Console.WriteLine("taille=" + x.Size + " vecteurs=" + vc + " points=" + pcn + " noeuds=" + nc + " surfaces=" + sc + " ; apres surfaces @" + (p - x.Off) + " reste " + (x.Off + x.Size - p));
                    int nv = ReadIndex(bb, ref p); for (int k = 0; k < nv; k++) { ReadIndex(bb, ref p); ReadIndex(bb, ref p); }
                    int nss = BitConverter.ToInt32(bb, p), nz = BitConverter.ToInt32(bb, p + 4); p += 8;
                    Console.WriteLine("verts=" + nv + " NumSharedSides=" + nss + " NumZones=" + nz + " @" + (p - x.Off));
                    for (int k = 0; k < nz; k++) { ReadIndex(bb, ref p); int n1 = BitConverter.ToInt32(bb, p); p += 4 + n1; int n2 = BitConverter.ToInt32(bb, p); p += 4 + n2; p += 4; }
                    Console.WriteLine("apres zones @" + (p - x.Off) + " reste " + (x.Off + x.Size - p));
                    int polys = ReadIndex(bb, ref p);
                    int nbx = ReadIndex(bb, ref p); p += 25 * nbx;
                    int nlh = ReadIndex(bb, ref p); p += 4 * nlh;
                    Console.WriteLine("polys=" + polys + " bounds=" + nbx + " leafhulls=" + nlh + " @" + (p - x.Off));
                    int nlf = ReadIndex(bb, ref p); Console.WriteLine("leaves=" + nlf + " ; 1ers octets :");
                    var sb0 = new StringBuilder(); for (int k = p; k < p + 48; k++) sb0.Append(bb[k].ToString("X2") + " "); Console.WriteLine(sb0.ToString());
                    string lay = a.Length > 5 ? a[5] : "iii8";   // disposition d'une feuille : i = index compact, 4/8 = octets
                    for (int k = 0; k < nlf; k++) foreach (char c in lay) { if (c == 'i') ReadIndex(bb, ref p); else p += c - '0'; }
                    Console.WriteLine("apres leaves (" + lay + ") @" + (p - x.Off) + " reste " + (x.Off + x.Size - p));
                    int nli = ReadIndex(bb, ref p); for (int k = 0; k < nli; k++) ReadIndex(bb, ref p);
                    Console.WriteLine("lights=" + nli + " @" + (p - x.Off) + " reste " + (x.Off + x.Size - p) + " ; abs=" + p);
                    p += 8; int nsec = ReadIndex(bb, ref p); Console.WriteLine("sections=" + nsec);
                    int tailInts = 2;
                    for (int k = 0; k < nsec; k++)
                    {
                        int nvx = ReadIndex(bb, ref p); p += 40 * nvx;
                        int i1 = BitConverter.ToInt32(bb, p); p += 4; int mat = ReadIndex(bb, ref p); int i2 = BitConverter.ToInt32(bb, p); p += 4;
                        var ints = new List<string>(); for (int q = 0; q < tailInts; q++) { ints.Add(BitConverter.ToInt32(bb, p).ToString("X")); p += 4; }
                        if (k < 12 || k == nsec - 1) Console.WriteLine(" section " + k + " : " + nvx + " sommets, " + i1 + ", mat " + mat + ", " + i2 + ", " + string.Join(" ", ints));
                    }
                    Console.WriteLine("apres sections @" + (p - x.Off) + " reste " + (x.Off + x.Size - p) + " abs=" + p);
                    var sb = new StringBuilder(); for (int k = p; k < Math.Min(x.Off + x.Size, p + show); k++) { sb.Append(bb[k].ToString("X2")); sb.Append(((k - p) % 32 == 31) ? "\n" : " "); }
                    Console.WriteLine(sb.ToString());
                }
                return 0;
            }
            if (a[0] == "levelfix")
            {   // Level Xbox : un INT de plus apres l'URL (Protocol, Host, Map, Portal, Op[], Port, Valid) ; on le retire
                var bb = File.ReadAllBytes(a[1]); var hh = ReadHdr(bb); int ee; var nn = ReadNames(bb, hh, out ee); var ii = ReadImports(bb, hh); var xs = ReadExports(bb, hh);
                var outb = new List<byte>(bb); bool done = false;
                foreach (var x in xs)
                {
                    if (x.Cls >= 0 || x.Size <= 0 || nn[ii[-x.Cls - 1].ObjectName] != "Level") continue;
                    int pe; PropsTail(bb, nn, x, out pe); int p = pe;
                    int num = BitConverter.ToInt32(bb, p); p += 8; for (int k = 0; k < num; k++) ReadIndex(bb, ref p);
                    for (int k = 0; k < 4; k++) { int l = ReadIndex(bb, ref p); p += l; }
                    int nop = ReadIndex(bb, ref p); for (int k = 0; k < nop; k++) { int l = ReadIndex(bb, ref p); p += l; }
                    p += 8;   // Port, Valid
                    if (BitConverter.ToInt32(bb, p) != 0) { Console.WriteLine("champ inattendu, rien change"); break; }
                    var d = new List<byte>(); for (int k = x.Off; k < p; k++) d.Add(bb[k]); for (int k = p + 4; k < x.Off + x.Size; k++) d.Add(bb[k]);
                    x.Off = outb.Count; x.Size = d.Count; outb.AddRange(d); done = true;
                    Console.WriteLine("Level : 4 octets retires a @" + (p - (x.Off)));
                }
                if (done)
                {
                    int neo = outb.Count;
                    foreach (var x in xs) { WriteIndex(outb, x.Cls); WriteIndex(outb, x.Sup); outb.AddRange(BitConverter.GetBytes(x.Outer)); WriteIndex(outb, x.Name); outb.AddRange(BitConverter.GetBytes(x.Flags)); WriteIndex(outb, x.Size); if (x.Size > 0) WriteIndex(outb, x.Off); }
                    var rr = outb.ToArray(); Array.Copy(BitConverter.GetBytes(neo), 0, rr, 24, 4); File.WriteAllBytes(a[1], rr);
                }
                return 0;
            }
            if (a[0] == "leveldump")
            {   // structure de l'objet Level : proprietes, tableau d'acteurs, puis octets bruts
                var bb = File.ReadAllBytes(a[1]); var hh = ReadHdr(bb); int ee; var nn = ReadNames(bb, hh, out ee); var ii = ReadImports(bb, hh); var xs = ReadExports(bb, hh);
                foreach (var x in xs)
                {
                    if (x.Cls >= 0 || nn[ii[-x.Cls - 1].ObjectName] != "Level") continue;
                    int pe; PropsTail(bb, nn, x, out pe); int p = pe; int end = x.Off + x.Size;
                    Console.WriteLine("taille=" + x.Size + " fin props @" + (pe - x.Off));
                    int na = ReadIndex(bb, ref p); for (int k = 0; k < na; k++) ReadIndex(bb, ref p);
                    Console.WriteLine("acteurs=" + na + " -> @" + (p - x.Off) + " ; reste " + (end - p));
                    int show = a.Length > 2 ? int.Parse(a[2]) : 400;
                    var sb = new StringBuilder();
                    for (int k = p; k < Math.Min(end, p + show); k++) { sb.Append(bb[k].ToString("X2")); sb.Append(((k - p) % 32 == 31) ? "\n" : " "); }
                    Console.WriteLine(sb.ToString());
                    Console.WriteLine("... fin :"); sb.Clear();
                    for (int k = Math.Max(p, end - 160); k < end; k++) sb.Append(bb[k].ToString("X2") + " ");
                    Console.WriteLine(sb.ToString());
                }
                return 0;
            }
            if (a[0] == "addpv") { AddPhysicsVolume(a[1]); return 0; }
            if (a[0] == "setbool") { SetBool(a[1], a[2], a[3].Split(','), a[4] == "1"); return 0; }
            if (a[0] == "tailsof")
            {   // PkgTool tailsof <fichier> <classe> [n] : octets natifs apres None pour quelques objets
                var bb = File.ReadAllBytes(a[1]); var hh = ReadHdr(bb); int ee; var nn = ReadNames(bb, hh, out ee); var ii = ReadImports(bb, hh); var xs = ReadExports(bb, hh);
                int want = a.Length > 3 ? int.Parse(a[3]) : 5, shown = 0;
                foreach (var x in xs)
                {
                    if (x.Size <= 0 || x.Cls >= 0 || nn[ii[-x.Cls - 1].ObjectName] != a[2]) continue;
                    int t = PropsTail(bb, nn, x); if (t <= 1) continue;
                    Console.WriteLine(nn[x.Name] + " : " + t + " octets : " + BitConverter.ToString(bb, x.Off + x.Size - t, Math.Min(t, 80)));
                    if (++shown >= want) break;
                }
                return 0;
            }
            if (a[0] == "fixframes")
            {   // pile d'etat : LatentAction remis a 0 (en place, la taille ne change pas)
                var bb = File.ReadAllBytes(a[1]); var hh = ReadHdr(bb); int ee; var nn = ReadNames(bb, hh, out ee); var xs = ReadExports(bb, hh); int nf = 0;
                foreach (var x in xs)
                {
                    if (x.Size <= 0 || (x.Flags & 0x02000000) == 0) continue;
                    int p = x.Off; ReadIndex(bb, ref p); ReadIndex(bb, ref p); p += 8;
                    if (BitConverter.ToInt32(bb, p) != 0) { bb[p] = bb[p + 1] = bb[p + 2] = bb[p + 3] = 0; nf++; }
                }
                File.WriteAllBytes(a[1], bb); Console.WriteLine("LatentAction remis a zero : " + nf); return 0;
            }
            if (a[0] == "copyname")
            {   // recopie sur place une propriete « nom » dans une autre de meme taille :
                //   PkgTool copyname <fichier> <Classe> <Source> <Cible> [<fichierSource>]
                // Avec <fichierSource>, la valeur est lue dans l'objet de meme nom de cet autre paquet (ex. carte Xbox d'origine,
                // quand l'editeur a perdu la propriete). Zones d'apparition Xbox : m_PawnTag, inconnu du PC, recopie dans Tag
                // pour que le script retrouve le terroriste de la zone.
                var bb = File.ReadAllBytes(a[1]); var hh = ReadHdr(bb); int ee; var nn = ReadNames(bb, hh, out ee); var ii = ReadImports(bb, hh); var xs = ReadExports(bb, hh);
                var sb = a.Length > 5 ? File.ReadAllBytes(a[5]) : bb; var sh = ReadHdr(sb); var sn = a.Length > 5 ? ReadNames(sb, sh, out ee) : nn;
                var si = a.Length > 5 ? ReadImports(sb, sh) : ii; var sx = a.Length > 5 ? ReadExports(sb, sh) : xs;
                Func<byte[], List<string>, Exp, string, int[]> find = (b, names, x, prop) =>
                {   // position et taille des donnees de la propriete, ou null
                    int p = x.Off, end = x.Off + x.Size;
                    if ((x.Flags & 0x02000000) != 0) { int node = ReadIndex(b, ref p); ReadIndex(b, ref p); p += 12; if (node != 0) ReadIndex(b, ref p); }
                    while (p < end)
                    {
                        int ni = ReadIndex(b, ref p); if (ni < 0 || ni >= names.Count || names[ni] == "None") break;
                        var t = ReadTag(b, names, names[ni], ref p, end); if (t == null) break;
                        if (names[ni] == prop) return new[] { t.Data, p - t.Data };
                    }
                    return null;
                };
                var val = new Dictionary<string, string>();
                foreach (var x in sx)
                {
                    if (x.Size <= 0 || x.Cls >= 0 || !sn[si[-x.Cls - 1].ObjectName].Equals(a[2], StringComparison.OrdinalIgnoreCase)) continue;
                    var r = find(sb, sn, x, a[3]); if (r != null) val[sn[x.Name]] = sn[ReadIndexAt(sb, r[0])];
                }
                int nc = 0, nk = 0;
                foreach (var x in xs)
                {
                    string v; if (x.Size <= 0 || x.Cls >= 0 || !val.TryGetValue(nn[x.Name], out v)) continue;
                    var r = find(bb, nn, x, a[4]); int idx = nn.IndexOf(v);
                    var enc = new List<byte>(); if (idx >= 0) WriteIndex(enc, idx);
                    if (r == null || idx < 0 || enc.Count != r[1]) { Console.WriteLine("  " + nn[x.Name] + " : " + v + " non ecrit" + (idx < 0 ? " (nom absent)" : "")); nk++; continue; }
                    enc.CopyTo(bb, r[0]); nc++;
                }
                File.WriteAllBytes(a[1], bb);
                Console.WriteLine(a[3] + " -> " + a[4] + " : " + nc + " objets " + a[2] + (nk > 0 ? ", " + nk + " ignores" : "")); return 0;
            }
            if (a[0] == "dropprop")
            {   // retire des proprietes : PkgTool dropprop <fichier> <Classe|*> <Prop1,Prop2>
                var bb = File.ReadAllBytes(a[1]); var hh = ReadHdr(bb); int ee; var nn = ReadNames(bb, hh, out ee); var ii = ReadImports(bb, hh); var xs = ReadExports(bb, hh);
                var drop = new HashSet<string>(a[3].Split(','), StringComparer.OrdinalIgnoreCase); var outb = new List<byte>(bb); int nd = 0, nx = 0;
                foreach (var x in xs)
                {
                    if (x.Size <= 0 || x.Cls >= 0) continue; string cn = nn[ii[-x.Cls - 1].ObjectName];
                    if (a[2] != "*" && !cn.Equals(a[2], StringComparison.OrdinalIgnoreCase)) continue;
                    int p = x.Off, end = x.Off + x.Size; var d = new List<byte>(); bool changed = false;
                    if ((x.Flags & 0x02000000) != 0) { int node = ReadIndex(bb, ref p); ReadIndex(bb, ref p); p += 12; if (node != 0) ReadIndex(bb, ref p); }
                    for (int i = x.Off; i < p; i++) d.Add(bb[i]);
                    bool ok = false;
                    while (p < end)
                    {
                        int st = p; int ni = ReadIndex(bb, ref p); if (ni < 0 || ni >= nn.Count) break;
                        if (nn[ni] == "None") { for (int i = st; i < end; i++) d.Add(bb[i]); ok = true; break; }
                        if (ReadTag(bb, nn, nn[ni], ref p, end) == null) break;
                        if (drop.Contains(nn[ni])) { changed = true; nd++; continue; }
                        for (int i = st; i < p; i++) d.Add(bb[i]);
                    }
                    if (!ok || !changed) continue;
                    x.Off = outb.Count; x.Size = d.Count; outb.AddRange(d); nx++;
                }
                int neo = outb.Count;
                foreach (var x in xs) { WriteIndex(outb, x.Cls); WriteIndex(outb, x.Sup); outb.AddRange(BitConverter.GetBytes(x.Outer)); WriteIndex(outb, x.Name); outb.AddRange(BitConverter.GetBytes(x.Flags)); WriteIndex(outb, x.Size); if (x.Size > 0) WriteIndex(outb, x.Off); }
                var rr = outb.ToArray(); Array.Copy(BitConverter.GetBytes(neo), 0, rr, 24, 4); File.WriteAllBytes(a[1], rr);
                Console.WriteLine("proprietes retirees : " + nd + " dans " + nx + " objets"); return 0;
            }
            if (a[0] == "actorpad")
            {   // les acteurs PC ont un octet 00 apres leurs proprietes : PkgTool actorpad <fichier> <classesNonActeurs,...>
                var bb = File.ReadAllBytes(a[1]); var hh = ReadHdr(bb); int ee; var nn = ReadNames(bb, hh, out ee); var ii = ReadImports(bb, hh); var xs = ReadExports(bb, hh);
                var skip = new HashSet<string>(a[2].Split(','), StringComparer.OrdinalIgnoreCase); var outb = new List<byte>(bb); int np = 0, nerr = 0;
                foreach (var x in xs)
                {
                    if (x.Size <= 0 || x.Cls >= 0) continue; string cn = nn[ii[-x.Cls - 1].ObjectName]; if (skip.Contains(cn)) continue;
                    int t; try { t = PropsTail(bb, nn, x); } catch { t = -1; }
                    bool force = a.Length > 3 && Array.IndexOf(a[3].Split(','), cn) >= 0;   // classes dont la fin illisible est coupee
                    if (t > 0 && force) { var d2 = new byte[x.Size - t]; Array.Copy(bb, x.Off, d2, 0, d2.Length); x.Off = outb.Count; outb.AddRange(d2); outb.Add(0); x.Size = d2.Length + 1; np++; continue; }
                    if (t != 0) { if (t < 0) nerr++; continue; }
                    var d = new byte[x.Size]; Array.Copy(bb, x.Off, d, 0, x.Size);
                    x.Off = outb.Count; outb.AddRange(d); outb.Add(0); x.Size++; np++;
                }
                int neo = outb.Count;
                foreach (var x in xs) { WriteIndex(outb, x.Cls); WriteIndex(outb, x.Sup); outb.AddRange(BitConverter.GetBytes(x.Outer)); WriteIndex(outb, x.Name); outb.AddRange(BitConverter.GetBytes(x.Flags)); WriteIndex(outb, x.Size); if (x.Size > 0) WriteIndex(outb, x.Off); }
                var rr = outb.ToArray(); Array.Copy(BitConverter.GetBytes(neo), 0, rr, 24, 4); File.WriteAllBytes(a[1], rr);
                Console.WriteLine("acteurs completes : " + np + " (illisibles " + nerr + ")"); return 0;
            }
            if (a[0] == "fixsmcol")
            {   // arbre de collision des StaticMesh : Xbox note "aucun" par 65535 (WORD), le PC par -1 ; PkgTool fixsmcol <fichier>
                var bb = File.ReadAllBytes(a[1]); var hh = ReadHdr(bb); int ee; var nn = ReadNames(bb, hh, out ee); var ii = ReadImports(bb, hh); var xs = ReadExports(bb, hh);
                var outb = new List<byte>(bb); int nfix = 0, nval = 0, nerr = 0, nok = 0;
                foreach (var x in xs)
                {
                    if (x.Size <= 0 || x.Cls >= 0 || nn[ii[-x.Cls - 1].ObjectName] != "StaticMesh") continue;
                    try
                    {
                        int end = x.Off + x.Size;
                        int p = end - PropsTail(bb, nn, x);
                        p += 41; int ns = ReadIndex(bb, ref p); p += 14 * ns + 25;
                        int nv = ReadIndex(bb, ref p); p += 24 * nv + 4;
                        int nc = ReadIndex(bb, ref p); p += 4 * nc + 4;
                        int na = ReadIndex(bb, ref p); p += 4 * na + 4;
                        int nuv = ReadIndex(bb, ref p); for (int i = 0; i < nuv; i++) { int k = ReadIndex(bb, ref p); p += 8 * k + 8; }
                        int ni = ReadIndex(bb, ref p); p += 2 * ni + 4;
                        int nw = ReadIndex(bb, ref p); p += 2 * nw + 4;
                        ReadIndex(bb, ref p);                                              // CollisionModel
                        int nt = ReadIndex(bb, ref p); for (int i = 0; i < nt; i++) { p += 64; for (int f = 0; f < 4; f++) ReadIndex(bb, ref p); }
                        int nodesAt = p; int nnod = ReadIndex(bb, ref p);
                        var nodes = new List<byte>(); WriteIndex(nodes, nnod); bool changed = false;
                        for (int i = 0; i < nnod; i++)
                        {
                            for (int f = 0; f < 4; f++) { int v = ReadIndex(bb, ref p); if (v == 65535) { v = -1; changed = true; nval++; } WriteIndex(nodes, v); }
                            for (int k = 0; k < 25; k++) nodes.Add(bb[p + k]); p += 25;
                        }
                        int skip = BitConverter.ToInt32(bb, p);
                        if (skip <= p || skip > end) throw new Exception("tableau paresseux introuvable");
                        nok++;
                        if (!changed) continue;
                        var o = new List<byte>(); int newOff = outb.Count;
                        for (int i = x.Off; i < nodesAt; i++) o.Add(bb[i]);
                        o.AddRange(nodes);
                        int delta = (nodesAt + nodes.Count) - p;                           // decalage local apres les noeuds
                        int newSkip = newOff + (skip - x.Off) + delta;
                        o.AddRange(BitConverter.GetBytes(newSkip));
                        for (int i = p + 4; i < end; i++) o.Add(bb[i]);
                        x.Off = newOff; x.Size = o.Count; outb.AddRange(o); nfix++;
                    }
                    catch (Exception ex) { nerr++; Console.WriteLine("  " + nn[x.Name] + " : " + ex.Message); }
                }
                int neo = outb.Count;
                foreach (var x in xs) { WriteIndex(outb, x.Cls); WriteIndex(outb, x.Sup); outb.AddRange(BitConverter.GetBytes(x.Outer)); WriteIndex(outb, x.Name); outb.AddRange(BitConverter.GetBytes(x.Flags)); WriteIndex(outb, x.Size); if (x.Size > 0) WriteIndex(outb, x.Off); }
                var rr = outb.ToArray(); Array.Copy(BitConverter.GetBytes(neo), 0, rr, 24, 4); File.WriteAllBytes(a[1], rr);
                Console.WriteLine(Path.GetFileName(a[1]) + " : " + nok + " StaticMesh lus, " + nfix + " corriges (" + nval + " valeurs 65535 -> -1), " + nerr + " illisibles");
                return 0;
            }
            if (a[0] == "smwalk")
            {   // diagnostic : StaticMesh jusqu'a l'arbre kDOP ; PkgTool smwalk <fichier> [max] [nom]
                var bb = File.ReadAllBytes(a[1]); var hh = ReadHdr(bb); int ee; var nn = ReadNames(bb, hh, out ee); var ii = ReadImports(bb, hh); var xs = ReadExports(bb, hh);
                int max = a.Length > 2 ? int.Parse(a[2]) : 10, shown = 0;
                foreach (var x in xs)
                {
                    if (x.Size <= 0 || x.Cls >= 0 || nn[ii[-x.Cls - 1].ObjectName] != "StaticMesh") continue;
                    if (a.Length > 3 && nn[x.Name] != a[3]) continue;
                    if (shown++ >= max) break;
                    try
                    {
                        int p = x.Off + x.Size - PropsTail(bb, nn, x), end = x.Off + x.Size;
                        p += 41; int ns = ReadIndex(bb, ref p); p += 14 * ns + 25;
                        int nv = ReadIndex(bb, ref p); p += 24 * nv + 4;
                        int nc = ReadIndex(bb, ref p); p += 4 * nc + 4;
                        int na = ReadIndex(bb, ref p); p += 4 * na + 4;
                        int nuv = ReadIndex(bb, ref p); for (int i = 0; i < nuv; i++) { int k = ReadIndex(bb, ref p); p += 8 * k + 8; }
                        int ni = ReadIndex(bb, ref p); p += 2 * ni + 4;
                        int nw = ReadIndex(bb, ref p); p += 2 * nw + 4;
                        int cm = ReadIndex(bb, ref p);
                        int kp = p; int nnod = ReadIndex(bb, ref p);
                        int lazy = -1; for (int q = p; q < end - 4; q++) { int v = BitConverter.ToInt32(bb, q); if (v > q && v <= end && v >= end - 64) { lazy = q; break; } }
                        int nraw = lazy > 0 ? ReadIndexAt(bb, lazy + 4) : -1;
                        Console.WriteLine(nn[x.Name] + " size=" + x.Size + " vert=" + nv + " idx=" + ni + " colModel=" + cm + " kdopNodes=" + nnod + " octets(noeuds+tris)=" + (lazy - p) + " rawTris=" + nraw + " fin=" + (lazy > 0 ? BitConverter.ToString(bb, BitConverter.ToInt32(bb, lazy), end - BitConverter.ToInt32(bb, lazy)) : "?"));
                        for (int i = 0; i < nnod; i++) { p += 64; for (int f = 0; f < 4; f++) ReadIndex(bb, ref p); }
                        Console.WriteLine("    apres triangles de collision (" + (lazy - p) + " octets) : " + BitConverter.ToString(bb, p, Math.Min(lazy - p, a.Length > 4 ? int.Parse(a[4]) : 120)));
                    }
                    catch (Exception ex) { Console.WriteLine(nn[x.Name] + " : " + ex.Message); }
                }
                return 0;
            }
            if (a[0] == "tails")
            {   // par classe : octets restant apres la liste de proprietes (natif) ; PkgTool tails <fichier>
                var bb = File.ReadAllBytes(a[1]); var hh = ReadHdr(bb); int ee; var nn = ReadNames(bb, hh, out ee); var ii = ReadImports(bb, hh); var xs = ReadExports(bb, hh);
                var stat = new SortedDictionary<string, Dictionary<string, int>>();
                foreach (var x in xs)
                {
                    if (x.Size <= 0 || x.Cls >= 0) continue; string cn = nn[ii[-x.Cls - 1].ObjectName];
                    if (cn == "Model" || cn == "Polys") continue;
                    string key; try { int t = PropsTail(bb, nn, x); key = t < 0 ? "err" : t > 8 ? ">8" : BitConverter.ToString(bb, x.Off + x.Size - t, t); if (t == 0) key = "0"; } catch { key = "exc"; }
                    if (!stat.ContainsKey(cn)) stat[cn] = new Dictionary<string, int>();
                    stat[cn][key] = stat[cn].ContainsKey(key) ? stat[cn][key] + 1 : 1;
                }
                foreach (var kv in stat) { var parts = new List<string>(); foreach (var k2 in kv.Value) parts.Add(k2.Key + " x" + k2.Value); Console.WriteLine(kv.Key + " : " + string.Join(" ; ", parts)); }
                return 0;
            }
            if (a[0] == "props")
            {   // liste les proprietes balisees d'un export : PkgTool props <fichier> <nomExport>
                var bb = File.ReadAllBytes(a[1]); var hh = ReadHdr(bb); int ee; var nn = ReadNames(bb, hh, out ee); var xs = ReadExports(bb, hh);
                foreach (var x in xs)
                {
                    if (nn[x.Name] != a[2]) continue;
                    int p = x.Off, end = x.Off + x.Size;
                    if ((x.Flags & 0x02000000) != 0)
                    {   // pile d'etat : Node, StateNode, ProbeMask (8), LatentAction (4), [Offset]
                        int node = ReadIndex(bb, ref p); ReadIndex(bb, ref p); p += 12; if (node != 0) ReadIndex(bb, ref p);
                        Console.WriteLine("pile d'etat : " + (p - x.Off) + " octets");
                    }
                    while (p < end)
                    {
                        int start = p; int ni = ReadIndex(bb, ref p); string pn = nn[ni];
                        if (pn == "None") { Console.WriteLine("@" + (start - x.Off) + " None ; reste apres None = " + (end - p) + " octets : " + BitConverter.ToString(bb, p, Math.Min(end - p, 64))); break; }
                        var t = ReadTag(bb, nn, pn, ref p, end);
                        if (t == null) { Console.WriteLine("@" + (start - x.Off) + " " + pn + " : illisible"); break; }
                        int real = p - t.Data;
                        Console.WriteLine("@" + (start - x.Off) + " " + pn + (t.Type != 3 && t.ArrayIndex > 0 ? "[" + t.ArrayIndex + "]" : "") + " type=" + t.Type + (t.StructName != "" ? "(" + t.StructName + ")" : "") + " size=" + t.DeclSize + (real != t.DeclSize ? " (reelle " + real + ")" : "") + (t.Type == 3 ? " val=" + t.ArrayIndex : "") + " data=" + BitConverter.ToString(bb, t.Data, Math.Min(real, 16)));
                    }
                    break;
                }
                return 0;
            }
            if (a[0] == "blank")
            {   // vide les donnees (proprietes = None) des exports des classes donnees : PkgTool blank <fichier> Classe1,Classe2
                var bb = File.ReadAllBytes(a[1]); var hh = ReadHdr(bb); int ee; var nn = ReadNames(bb, hh, out ee); var ii = ReadImports(bb, hh); var xs = ReadExports(bb, hh);
                var want = new HashSet<string>(a[2].Split(','), StringComparer.OrdinalIgnoreCase);
                int none = nn.FindIndex(x => x == "None"); var outb = new List<byte>(bb); int nb = 0;
                foreach (var x in xs)
                {
                    if (x.Cls >= 0 || x.Size <= 0 || !want.Contains(nn[ii[-x.Cls - 1].ObjectName])) continue;
                    x.Off = outb.Count; var tmp = new List<byte>(); WriteIndex(tmp, none); x.Size = tmp.Count; outb.AddRange(tmp); x.Flags &= ~0x02000000u; nb++;
                }
                int neo = outb.Count;
                foreach (var x in xs) { WriteIndex(outb, x.Cls); WriteIndex(outb, x.Sup); outb.AddRange(BitConverter.GetBytes(x.Outer)); WriteIndex(outb, x.Name); outb.AddRange(BitConverter.GetBytes(x.Flags)); WriteIndex(outb, x.Size); if (x.Size > 0) WriteIndex(outb, x.Off); }
                var rr = outb.ToArray(); Array.Copy(BitConverter.GetBytes(neo), 0, rr, 24, 4); File.WriteAllBytes(a[1], rr);
                Console.WriteLine("vides : " + nb); return 0;
            }
            if (a[0] == "exportpaths")
            {   // chemins complets des exports : Paquet.Groupe.Objet
                var bb = File.ReadAllBytes(a[1]); var hh = ReadHdr(bb); int ee; var nn = ReadNames(bb, hh, out ee); var xs = ReadExports(bb, hh);
                var pkgName = Path.GetFileNameWithoutExtension(a[1]);
                for (int i = 0; i < xs.Count; i++)
                {
                    string s = nn[xs[i].Name]; int o = xs[i].Outer;
                    while (o > 0) { s = nn[xs[o - 1].Name] + "." + s; o = xs[o - 1].Outer; }
                    Console.WriteLine(pkgName + "." + s);
                }
                return 0;
            }
            if (a[0] == "extract") { var bb = File.ReadAllBytes(a[1]); var hh = ReadHdr(bb); int ee; var nn = ReadNames(bb, hh, out ee); foreach (var x in ReadExports(bb, hh)) if (nn[x.Name] == a[2]) { var r = new byte[x.Size]; Array.Copy(bb, x.Off, r, 0, x.Size); File.WriteAllBytes(a[3], r); Console.WriteLine("extrait " + x.Size); break; } return 0; }
        }
        catch (Exception ex) { Console.WriteLine("ERREUR " + ex.Message); return 1; }
        Console.WriteLine("commande inconnue"); return 2;
    }

    // Tableaux de structs (R6InteractiveObject et sous-classes) : chaque element est une liste de proprietes balisees
    // terminee par None. La taille annoncee dans la balise est fausse (trop courte des qu'un element reference un objet),
    // sur Xbox comme dans les cartes PC d'origine ; le moteur lit ces tableaux element par element. On fait pareil.
    static readonly HashSet<string> StructArrays = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "m_StateList", "RandomMeshes", "RandomSkins", "ActorList" };

    class Tag { public int Type, DeclSize, Data; public string StructName = "", Name; public int ArrayIndex; }

    // lit une balise (p juste apres l'index du nom) et place p apres sa valeur ; -1 en cas d'echec
    static Tag ReadTag(byte[] bb, List<string> nn, string name, ref int p, int end)
    {
        var t = new Tag { Name = name };
        byte info = bb[p++]; t.Type = info & 0x0F; int sc = (info >> 4) & 7; bool arr = (info & 0x80) != 0;
        if (t.Type == 10) t.StructName = nn[ReadIndex(bb, ref p)];
        int size; switch (sc) { case 0: size = 1; break; case 1: size = 2; break; case 2: size = 4; break; case 3: size = 12; break; case 4: size = 16; break; case 5: size = bb[p++]; break; case 6: size = BitConverter.ToUInt16(bb, p); p += 2; break; default: size = BitConverter.ToInt32(bb, p); p += 4; break; }
        if (arr && t.Type != 3) { byte b0 = bb[p++]; if ((b0 & 0x80) == 0) t.ArrayIndex = b0; else if ((b0 & 0xC0) == 0x80) { t.ArrayIndex = ((b0 & 0x7F) << 8) | bb[p++]; } else { t.ArrayIndex = ((b0 & 0x3F) << 24) | (bb[p] << 16) | (bb[p + 1] << 8) | bb[p + 2]; p += 3; } }
        if (t.Type == 3) { size = 0; t.ArrayIndex = arr ? 1 : 0; }
        t.DeclSize = size; t.Data = p;
        if (t.Type == 9 && StructArrays.Contains(name))
        {
            int n = ReadIndex(bb, ref p);
            for (int k = 0; k < n; k++) { p = SkipTaggedList(bb, nn, p, end); if (p < 0) return null; }
        }
        else p += size;
        return p <= end ? t : null;
    }

    // saute une liste de proprietes balisees jusqu'a None inclus ; renvoie la position suivante ou -1
    static int SkipTaggedList(byte[] bb, List<string> nn, int p, int end)
    {
        while (p < end)
        {
            int ni = ReadIndex(bb, ref p); if (ni < 0 || ni >= nn.Count) return -1;
            if (nn[ni] == "None") return p;
            if (ReadTag(bb, nn, nn[ni], ref p, end) == null) return -1;
        }
        return -1;
    }

    // octets restant apres "None" (-1 si la liste deborde) ; retourne aussi la position de fin des proprietes
    static int PropsTail(byte[] bb, List<string> nn, Exp x) { int pe; return PropsTail(bb, nn, x, out pe); }
    static int PropsTail(byte[] bb, List<string> nn, Exp x, out int propEnd)
    {
        int p = x.Off, end = x.Off + x.Size; propEnd = -1;
        if ((x.Flags & 0x02000000) != 0) { int node = ReadIndex(bb, ref p); ReadIndex(bb, ref p); p += 12; if (node != 0) ReadIndex(bb, ref p); }
        p = SkipTaggedList(bb, nn, p, end); if (p < 0) return -1;
        propEnd = p; return end - p;
    }

    // Les cartes PC ont un DefaultPhysicsVolume reference par LevelInfo.PhysicsVolume ; sans lui le moteur PC en cree un
    // pendant le chargement (niveau pas encore pret) et plante. On l'ajoute : nouvel import de classe, nouvel export, propriete.
    static void AddPhysicsVolume(string path)
    {
        var b = File.ReadAllBytes(path); var h = ReadHdr(b); int nEnd; var names = ReadNames(b, h, out nEnd); var imps = ReadImports(b, h); var exps = ReadExports(b, h);
        var nameFlags = new List<uint>(); { int p = h.NameOffset; for (int i = 0; i < h.NameCount; i++) { int len = ReadIndex(b, ref p); p += Math.Max(len, 0); nameFlags.Add(BitConverter.ToUInt32(b, p)); p += 4; } }
        Func<string, int> nameIdx = s => { int k = names.FindIndex(x => x.Equals(s, StringComparison.OrdinalIgnoreCase)); if (k >= 0) return k; names.Add(s); nameFlags.Add(0x00070010); return names.Count - 1; };
        Func<string, int> pkgImport = s => { for (int i = 0; i < imps.Count; i++) if (imps[i].Outer == 0 && names[imps[i].ObjectName].Equals(s, StringComparison.OrdinalIgnoreCase)) return -(i + 1); imps.Add(new Imp { ClassPackage = nameIdx("Core"), ClassName = nameIdx("Package"), Outer = 0, ObjectName = nameIdx(s) }); return -imps.Count; };
        int eng = pkgImport("Engine");
        int cls = 0; for (int i = 0; i < imps.Count; i++) if (imps[i].Outer == eng && names[imps[i].ObjectName] == "DefaultPhysicsVolume") cls = -(i + 1);
        if (cls == 0) { imps.Add(new Imp { ClassPackage = nameIdx("Core"), ClassName = nameIdx("Class"), Outer = eng, ObjectName = nameIdx("DefaultPhysicsVolume") }); cls = -imps.Count; }
        int nNone = nameIdx("None"), nLevel = nameIdx("Level"), nPV = nameIdx("PhysicsVolume"), nNoDel = nameIdx("bNoDelete"), nObj = nameIdx("DefaultPhysicsVolume0");
        int li = exps.FindIndex(x => x.Cls < 0 && names[imps[-x.Cls - 1].ObjectName] == "LevelInfo");
        var outb = new List<byte>(b);
        // nouvel export
        var d = new List<byte>();
        WriteIndex(d, cls); WriteIndex(d, cls); for (int i = 0; i < 8; i++) d.Add(0xFF); d.AddRange(BitConverter.GetBytes(0)); d.Add(0x81);
        WriteIndex(d, nNoDel); d.Add(0xD3); d.Add(0);
        WriteIndex(d, nLevel); d.Add(0x05); WriteIndex(d, li + 1);
        WriteIndex(d, nNone); d.Add(0);
        var ne = new Exp { Cls = cls, Sup = 0, Outer = 0, Name = nObj, Flags = 0x02070001, Off = outb.Count, Size = d.Count };
        outb.AddRange(d); exps.Add(ne); int pvIndex = exps.Count;
        // LevelInfo.PhysicsVolume = nouvel export (insere avant None)
        { var x = exps[li]; int pe; PropsTail(b, names, x, out pe); int noneAt = pe; int q = noneAt - 1; // pe = apres None ; None est un index d'un octet ici
          var nd = new List<byte>(); for (int i = x.Off; i < q; i++) nd.Add(b[i]);
          var val = new List<byte>(); WriteIndex(val, pvIndex);
          WriteIndex(nd, nPV); nd.Add(0x55); nd.Add((byte)val.Count); nd.AddRange(val);   // objet, taille donnee par un octet
          for (int i = q; i < x.Off + x.Size; i++) nd.Add(b[i]);
          x.Off = outb.Count; x.Size = nd.Count; outb.AddRange(nd); }
        // tous les autres acteurs (objets a pile d'etat) : PhysicsVolume = le meme volume, s'ils n'en ont pas
        int nact = 0, nlev = 0;
        if (Environment.GetEnvironmentVariable("PKG_PV_ALL") != "0")
        for (int k = 0; k < exps.Count - 1; k++)
        {
            var x = exps[k]; if (k == li || x.Size <= 0 || (x.Flags & 0x02000000) == 0) continue;
            int pe; int t = PropsTail(b, names, x, out pe); if (t < 0) continue;
            // deja present ?
            bool has = false, hasLevel = false; { int p = x.Off; int node = ReadIndex(b, ref p); ReadIndex(b, ref p); p += 12; if (node != 0) ReadIndex(b, ref p);
                while (p < pe - 1) { int ni = ReadIndex(b, ref p); if (names[ni] == "Level") hasLevel = true; if (names[ni] == "PhysicsVolume") { has = true; } if (ReadTag(b, names, names[ni], ref p, pe) == null) break; } }
            if (has && hasLevel) continue;
            int q = pe - 1; var nd = new List<byte>(); int src = x.Off; byte[] srcb = b;
            for (int i = x.Off; i < q; i++) nd.Add(b[i]);
            if (!has) { WriteIndex(nd, nPV); nd.Add(0x55); var val = new List<byte>(); WriteIndex(val, pvIndex); nd.Add((byte)val.Count); nd.AddRange(val); }
            if (!hasLevel) { WriteIndex(nd, nLevel); nd.Add(0x55); var lv = new List<byte>(); WriteIndex(lv, li + 1); nd.Add((byte)lv.Count); nd.AddRange(lv); nlev++; }
            for (int i = q; i < x.Off + x.Size; i++) nd.Add(b[i]);
            x.Off = outb.Count; x.Size = nd.Count; outb.AddRange(nd); nact++;
        }
        Console.WriteLine("PhysicsVolume/Level ajoutes a " + nact + " acteurs (dont Level : " + nlev + ")");
        // tables en fin de fichier
        int newNameOff = outb.Count;
        for (int i = 0; i < names.Count; i++) { var bytes = Encoding.Default.GetBytes(names[i]); WriteIndex(outb, bytes.Length + 1); outb.AddRange(bytes); outb.Add(0); outb.AddRange(BitConverter.GetBytes(nameFlags[i])); }
        int newImpOff = outb.Count;
        foreach (var im in imps) { WriteIndex(outb, im.ClassPackage); WriteIndex(outb, im.ClassName); outb.AddRange(BitConverter.GetBytes(im.Outer)); WriteIndex(outb, im.ObjectName); }
        int newExpOff = outb.Count;
        foreach (var x in exps) { WriteIndex(outb, x.Cls); WriteIndex(outb, x.Sup); outb.AddRange(BitConverter.GetBytes(x.Outer)); WriteIndex(outb, x.Name); outb.AddRange(BitConverter.GetBytes(x.Flags)); WriteIndex(outb, x.Size); if (x.Size > 0) WriteIndex(outb, x.Off); }
        var r = outb.ToArray();
        Array.Copy(BitConverter.GetBytes(names.Count), 0, r, 12, 4); Array.Copy(BitConverter.GetBytes(newNameOff), 0, r, 16, 4);
        Array.Copy(BitConverter.GetBytes(exps.Count), 0, r, 20, 4); Array.Copy(BitConverter.GetBytes(newExpOff), 0, r, 24, 4);
        Array.Copy(BitConverter.GetBytes(imps.Count), 0, r, 28, 4); Array.Copy(BitConverter.GetBytes(newImpOff), 0, r, 32, 4);
        int g = 0x38 + 8 * (h.GenCount - 1); Array.Copy(BitConverter.GetBytes(exps.Count), 0, r, g, 4); Array.Copy(BitConverter.GetBytes(names.Count), 0, r, g + 4, 4);
        File.WriteAllBytes(path, r);
        Console.WriteLine("DefaultPhysicsVolume ajoute (export " + pvIndex + "), LevelInfo.PhysicsVolume renseigne");
    }

    // PkgTool setbool <fichier> <Classe> <Prop1,Prop2> 0|1 : ajoute des booleens avant None (lancer dropprop avant s'ils existent)
    static void SetBool(string path, string cls, string[] props, bool val)
    {
        var b = File.ReadAllBytes(path); var h = ReadHdr(b); int nEnd; var names = ReadNames(b, h, out nEnd); var imps = ReadImports(b, h); var exps = ReadExports(b, h);
        var nameFlags = new List<uint>(); { int p = h.NameOffset; for (int i = 0; i < h.NameCount; i++) { int len = ReadIndex(b, ref p); p += Math.Max(len, 0); nameFlags.Add(BitConverter.ToUInt32(b, p)); p += 4; } }
        var idx = new List<int>();
        foreach (var s in props) { int k = names.FindIndex(x => x.Equals(s, StringComparison.OrdinalIgnoreCase)); if (k < 0) { names.Add(s); nameFlags.Add(0x00070010); k = names.Count - 1; } idx.Add(k); }
        var outb = new List<byte>(b); int n = 0;
        foreach (var x in exps)
        {
            if (x.Size <= 0 || x.Cls >= 0 || !names[imps[-x.Cls - 1].ObjectName].Equals(cls, StringComparison.OrdinalIgnoreCase)) continue;
            int pe; int t = PropsTail(b, names, x, out pe); if (t < 0) continue;
            var nd = new List<byte>(); for (int i = x.Off; i < pe - 1; i++) nd.Add(b[i]);
            foreach (int k in idx) { WriteIndex(nd, k); nd.Add((byte)(val ? 0x83 : 0x03)); }
            for (int i = pe - 1; i < x.Off + x.Size; i++) nd.Add(b[i]);
            x.Off = outb.Count; x.Size = nd.Count; outb.AddRange(nd); n++;
        }
        int newNameOff = outb.Count;
        for (int i = 0; i < names.Count; i++) { var bytes = Encoding.Default.GetBytes(names[i]); WriteIndex(outb, bytes.Length + 1); outb.AddRange(bytes); outb.Add(0); outb.AddRange(BitConverter.GetBytes(nameFlags[i])); }
        int newImpOff = outb.Count;
        foreach (var im in imps) { WriteIndex(outb, im.ClassPackage); WriteIndex(outb, im.ClassName); outb.AddRange(BitConverter.GetBytes(im.Outer)); WriteIndex(outb, im.ObjectName); }
        int newExpOff = outb.Count;
        foreach (var x in exps) { WriteIndex(outb, x.Cls); WriteIndex(outb, x.Sup); outb.AddRange(BitConverter.GetBytes(x.Outer)); WriteIndex(outb, x.Name); outb.AddRange(BitConverter.GetBytes(x.Flags)); WriteIndex(outb, x.Size); if (x.Size > 0) WriteIndex(outb, x.Off); }
        var r = outb.ToArray();
        Array.Copy(BitConverter.GetBytes(names.Count), 0, r, 12, 4); Array.Copy(BitConverter.GetBytes(newNameOff), 0, r, 16, 4);
        Array.Copy(BitConverter.GetBytes(newExpOff), 0, r, 24, 4); Array.Copy(BitConverter.GetBytes(newImpOff), 0, r, 32, 4);
        int g = 0x38 + 8 * (h.GenCount - 1); Array.Copy(BitConverter.GetBytes(names.Count), 0, r, g + 4, 4);
        File.WriteAllBytes(path, r);
        Console.WriteLine(cls + " : " + string.Join(",", props) + " = " + val + " sur " + n + " objets");
    }

    // PKG_UNLIT=1 : surfaces BSP en PF_Unlit (pleine lumiere) tant que l'eclairage precalcule n'est pas refait
    static bool Unlit { get { return Environment.GetEnvironmentVariable("PKG_UNLIT") == "1"; } }

    static int ReadIndexAt(byte[] b, int p) { return ReadIndex(b, ref p); }

    static Hdr ReadHdr(byte[] b)
    {
        if (BitConverter.ToUInt32(b, 0) != 0x9E2A83C1) throw new Exception("pas un paquet Unreal");
        var h = new Hdr();
        h.Lic = BitConverter.ToUInt16(b, 6); h.Flags = BitConverter.ToInt32(b, 8);
        h.NameCount = BitConverter.ToInt32(b, 12); h.NameOffset = BitConverter.ToInt32(b, 16);
        h.ExportCount = BitConverter.ToInt32(b, 20); h.ExportOffset = BitConverter.ToInt32(b, 24);
        h.ImportCount = BitConverter.ToInt32(b, 28); h.ImportOffset = BitConverter.ToInt32(b, 32);
        h.GenCount = BitConverter.ToInt32(b, 0x34);
        h.SummaryEnd = 0x38 + 8 * h.GenCount;
        h.HasEngineVer = h.NameOffset != h.SummaryEnd;
        if (h.HasEngineVer) h.EngineVer = BitConverter.ToInt32(b, h.SummaryEnd);
        return h;
    }

    // index compact Unreal
    static int ReadIndex(byte[] b, ref int p)
    {
        byte b0 = b[p++]; bool neg = (b0 & 0x80) != 0; int v = b0 & 0x3F;
        if ((b0 & 0x40) != 0)
        {
            int shift = 6; byte bx;
            do { bx = b[p++]; v |= (bx & 0x7F) << shift; shift += 7; } while ((bx & 0x80) != 0 && shift < 32);
        }
        return neg ? -v : v;
    }
    static void WriteIndex(List<byte> o, int v)
    {
        int av = Math.Abs(v);
        byte b0 = (byte)((v < 0 ? 0x80 : 0) | (av >= 0x40 ? 0x40 : 0) | (av & 0x3F)); o.Add(b0); av >>= 6;
        while (av > 0) { byte bx = (byte)((av >= 0x80 ? 0x80 : 0) | (av & 0x7F)); o.Add(bx); av >>= 7; }
    }

    static List<string> ReadNames(byte[] b, Hdr h, out int end)
    {
        var names = new List<string>(); int p = h.NameOffset;
        for (int i = 0; i < h.NameCount; i++)
        {
            int len = ReadIndex(b, ref p);
            string s = len > 0 ? Encoding.Default.GetString(b, p, len - 1) : ""; p += Math.Max(len, 0);
            p += 4; names.Add(s);
        }
        end = p; return names;
    }

    static List<Imp> ReadImports(byte[] b, Hdr h)
    {
        var l = new List<Imp>(); int p = h.ImportOffset;
        for (int i = 0; i < h.ImportCount; i++)
        {
            var im = new Imp(); im.ClassPackage = ReadIndex(b, ref p); im.ClassName = ReadIndex(b, ref p);
            im.Outer = BitConverter.ToInt32(b, p); p += 4; im.ObjectName = ReadIndex(b, ref p); l.Add(im);
        }
        return l;
    }

    static void FixHeader(string path)
    {
        var b = File.ReadAllBytes(path); var h = ReadHdr(b);
        if (h.HasEngineVer) { Console.WriteLine("ok      " + Path.GetFileName(path) + " (lic " + h.Lic + ", version moteur " + h.EngineVer + ")"); return; }
        int end; ReadNames(b, h, out end);
        var o = new List<byte>(b);
        int newOff = o.Count;
        for (int i = h.NameOffset; i < end; i++) o.Add(b[i]);
        var r = o.ToArray();
        Array.Copy(BitConverter.GetBytes(newOff), 0, r, 16, 4);
        Array.Copy(BitConverter.GetBytes(EngineVerForXbox), 0, r, h.SummaryEnd, 4);
        File.WriteAllBytes(path, r);
        Console.WriteLine("corrige " + Path.GetFileName(path) + " (lic " + h.Lic + ", " + h.NameCount + " noms deplaces)");
    }

    static string ObjPath(List<string> n, List<Imp> imps, int i)
    {
        var im = imps[i]; string s = n[im.ObjectName];
        int outer = im.Outer;
        while (outer < 0) { var o = imps[-outer - 1]; s = n[o.ObjectName] + "." + s; outer = o.Outer; }
        return s;
    }

    class Exp { public int Cls, Sup, Outer, Name, Size, Off; public uint Flags; }

    static List<Exp> ReadExports(byte[] b, Hdr h)
    {
        var l = new List<Exp>(); int p = h.ExportOffset;
        for (int i = 0; i < h.ExportCount; i++)
        {
            var e = new Exp(); e.Cls = ReadIndex(b, ref p); e.Sup = ReadIndex(b, ref p); e.Outer = BitConverter.ToInt32(b, p); p += 4;
            e.Name = ReadIndex(b, ref p); e.Flags = BitConverter.ToUInt32(b, p); p += 4;
            e.Size = ReadIndex(b, ref p); e.Off = e.Size > 0 ? ReadIndex(b, ref p) : 0; l.Add(e);
        }
        return l;
    }

    // noeud BSP Xbox -> PC : 16 octets de plus apres NodeFlags+12, pointeurs Xbox remis a zero
    static int NewBase;   // position absolue future de l'objet converti (pour les tableaux paresseux)
    static byte[] ConvertModel(byte[] b, int off, int size, List<string> names, out string note)
    {
        int p = off; var o = new List<byte>();
        int start = p; int nm = ReadIndex(b, ref p);
        if (names[nm] != "None") { note = "proprietes non vides"; return null; }
        p += 25 + 16;                                   // BoundingBox + BoundingSphere
        int vc = ReadIndex(b, ref p); p += 12 * vc;     // Vectors
        int pc = ReadIndex(b, ref p); p += 12 * pc;     // Points
        int nodesCountPos = p; int nc = ReadIndex(b, ref p); var nodeInts = new List<int>();
        for (int i = start; i < p; i++) o.Add(b[i]);
        for (int k = 0; k < nc; k++)
        {
            int s = p;
            for (int i = 0; i < 16; i++) o.Add(b[p + i]);             // plan
            // ZoneMask = tableau d'octets precede de sa longueur : Xbox 16 octets, PC 32 (zones 128-255 a zero)
            int zl = BitConverter.ToInt32(b, p + 16);
            if (zl != 16) throw new Exception("masque de zones inattendu : " + zl);
            o.AddRange(BitConverter.GetBytes(32));
            for (int i = 0; i < 16; i++) o.Add(b[p + 20 + i]); for (int i = 0; i < 16; i++) o.Add(0);
            o.Add(b[p + 36]);                                          // NodeFlags
            p += 37;
            int q = p; for (int f = 0; f < 7; f++) ReadIndex(b, ref q);  // iVertPool .. iRenderBound
            for (int i = p; i < q; i++) o.Add(b[i]); p = q;
            for (int i = 0; i < 16; i++) o.Add(b[p + i]); p += 16;   // sphere
            for (int i = 0; i < 16; i++) o.Add(0); p += 16;          // pointeurs Xbox
            for (int i = 0; i < 11; i++) o.Add(b[p + i]); p += 11;   // iZone x2, NumVertices, iLeaf x2
            // 3 INT : [iSection][iFirstVertex][iLightMap], meme ordre (verifie par statistiques) ; iLightMap = -1 si l'eclairage est retire
            nodeInts.Add(o.Count);
            for (int i = 0; i < 12; i++) o.Add(b[p + i]);
            p += 12;
        }
        // surfaces : Xbox [A octet][d][b][E octet] -> PC [A int][b][couleur 4][d][E int]
        int sc0 = p; int sc = ReadIndex(b, ref p); for (int i = sc0; i < p; i++) o.Add(b[i]);
        for (int k = 0; k < sc; k++)
        {
            int q = p; ReadIndex(b, ref q); int pfAt = o.Count + (q - p); q += 4; for (int f = 0; f < 5; f++) ReadIndex(b, ref q); ReadIndex(b, ref q); q += 16;
            for (int i = p; i < q; i++) o.Add(b[i]); p = q;                 // Material..Plane
            if (Unlit) { var pf = BitConverter.ToUInt32(o.ToArray(), pfAt) | 0x00400000u; var pb = BitConverter.GetBytes(pf); for (int i = 0; i < 4; i++) o[pfAt + i] = pb[i]; }   // PF_Unlit
            byte A = b[p], d = b[p + 1], bb = b[p + 2], E = b[p + 3]; p += 4;
            o.AddRange(BitConverter.GetBytes(A == 0xFF ? -1 : (int)A)); o.Add(bb);
            o.Add(0x80); o.Add(0x80); o.Add(0x80); o.Add(0xFF); o.Add(d);
            o.AddRange(BitConverter.GetBytes(E == 0xFF ? -1 : (int)E));
            for (int i = 0; i < 4; i++) o.Add(b[p + i]); p += 4;            // LightMapScale
        }
        // Verts, NumSharedSides, NumZones, puis zones : masques Xbox de 16 octets -> 32 octets sur PC
        if (p < off + size)
        {
            int v0 = p; int nv = ReadIndex(b, ref p); for (int k = 0; k < nv; k++) { ReadIndex(b, ref p); ReadIndex(b, ref p); }
            int nz = BitConverter.ToInt32(b, p + 4); p += 8;
            for (int i = v0; i < p; i++) o.Add(b[i]);
            for (int k = 0; k < nz; k++)
            {
                int q = p; ReadIndex(b, ref q); for (int i = p; i < q; i++) o.Add(b[i]); p = q;
                for (int m = 0; m < 2; m++)
                {
                    int n = BitConverter.ToInt32(b, p); p += 4;
                    if (n == 16) { o.AddRange(BitConverter.GetBytes(32)); for (int i = 0; i < 16; i++) o.Add(b[p + i]); for (int i = 0; i < 16; i++) o.Add(0); }
                    else { o.AddRange(BitConverter.GetBytes(n)); for (int i = 0; i < n; i++) o.Add(b[p + i]); }
                    p += n;
                }
                for (int i = 0; i < 4; i++) o.Add(b[p + i]); p += 4;
            }
        }
        // suite : Polys, Bounds, LeafHulls, Leaves, Lights, 2 INT, Sections (memes formats), puis l'eclairage precalcule
        // (tableaux paresseux a positions absolues) : remplace par deux tableaux vides, comme dans les petits modeles
        int t0 = p;
        ReadIndex(b, ref p);
        int nbx = ReadIndex(b, ref p); p += 25 * nbx;
        int nlh = ReadIndex(b, ref p); p += 4 * nlh;
        int nlf = ReadIndex(b, ref p); for (int k = 0; k < nlf; k++) { ReadIndex(b, ref p); ReadIndex(b, ref p); ReadIndex(b, ref p); p += 8; }
        int nli = ReadIndex(b, ref p); for (int k = 0; k < nli; k++) ReadIndex(b, ref p);
        p += 8;
        int nsec = ReadIndex(b, ref p);
        for (int i = t0; i < p; i++) o.Add(b[i]);
        bool strip = false; int tailLen;
        {   // longueur de l'eclairage apres les sections
            int q = p; for (int k = 0; k < nsec; k++) { int nvx = ReadIndex(b, ref q); q += 40 * nvx; q += 4; ReadIndex(b, ref q); q += 12; }
            tailLen = off + size - q; strip = tailLen > 2;
        }
        for (int k = 0; k < nsec; k++)
        {
            int q = p; int nvx = ReadIndex(b, ref q); q += 40 * nvx; q += 4; ReadIndex(b, ref q); q += 8;   // ... NumNodes, Material, NumNodes2, PolyFlags
            for (int i = p; i < q; i++) o.Add(b[i]);
            if (Unlit) { int at = o.Count - 4; var pb = BitConverter.GetBytes(BitConverter.ToUInt32(b, q - 4) | 0x00400000u); for (int i = 0; i < 4; i++) o[at + i] = pb[i]; }
            if (strip) o.AddRange(BitConverter.GetBytes(-1)); else for (int i = 0; i < 4; i++) o.Add(b[q + i]);   // iLightMap
            p = q + 4;
        }
        if (strip) { o.Add(0); o.Add(0); var m1 = BitConverter.GetBytes(-1); foreach (int at in nodeInts) for (int i = 0; i < 4; i++) o[at + 8 + i] = m1[i]; }   // plus de lightmaps : iLightMap = -1
        else for (int i = p; i < off + size; i++) o.Add(b[i]);
        note = nc + " noeuds, " + sc + " surfaces, " + nsec + " sections" + (strip ? ", eclairage retire (" + tailLen + " octets)" : ""); return o.ToArray();
    }

    // 4 octets Xbox [A][d][b][E] -> 14 octets PC [A int][b][couleur][d][E int] (surfaces et polygones)
    static void ConvLightInfo(byte[] b, int p, List<byte> o)
    {
        byte A = b[p], d = b[p + 1], bb = b[p + 2], E = b[p + 3];
        o.AddRange(BitConverter.GetBytes(A == 0xFF ? -1 : (int)A)); o.Add(bb);
        o.Add(0x80); o.Add(0x80); o.Add(0x80); o.Add(0xFF); o.Add(d);
        o.AddRange(BitConverter.GetBytes(E == 0xFF ? -1 : (int)E));
    }

    static byte[] ConvertPolys(byte[] b, int off, int size, List<string> names, out string note)
    {
        int p = off; var o = new List<byte>();
        int nm = ReadIndex(b, ref p); if (names[nm] != "None") { note = "proprietes non vides"; return null; }
        int num = BitConverter.ToInt32(b, p); p += 8;                 // Num, Max
        for (int i = off; i < p; i++) o.Add(b[i]);
        for (int k = 0; k < num; k++)
        {
            int q = p; int nv = ReadIndex(b, ref q); q += 48 + 12 * nv + 4; for (int f = 0; f < 5; f++) ReadIndex(b, ref q);
            for (int i = p; i < q; i++) o.Add(b[i]); p = q;
            ConvLightInfo(b, p, o); p += 4;
            for (int i = 0; i < 4; i++) o.Add(b[p + i]); p += 4;
        }
        for (int i = p; i < off + size; i++) o.Add(b[i]);
        note = num + " polygones"; return o.ToArray();
    }

    static void FixModels(string path)
    {
        var b = File.ReadAllBytes(path); var h = ReadHdr(b); int ne; var names = ReadNames(b, h, out ne); var imps = ReadImports(b, h); var exps = ReadExports(b, h);
        var outb = new List<byte>(b); int n = 0, bad = 0, np = 0, nsm = 0;
        foreach (var e in exps)
        {
            string cn = e.Cls < 0 ? names[imps[-e.Cls - 1].ObjectName] : "";
            if (e.Size <= 0) continue;
            if (cn == "StaticMesh") { e.Size -= 4; nsm++; continue; }   // 4 octets Xbox en fin d'objet
            if (cn != "Model" && cn != "Polys") continue;
            string note; byte[] conv;
            try
            {
                if (Environment.GetEnvironmentVariable("PKG_RELOCATE_ONLY") == "1") { conv = new byte[e.Size]; Array.Copy(b, e.Off, conv, 0, e.Size); note = "deplace"; }
                else if (cn == "Polys") conv = ConvertPolys(b, e.Off, e.Size, names, out note);
                else { NewBase = outb.Count; conv = ConvertModel(b, e.Off, e.Size, names, out note); if (e.Size > 1000000) Console.WriteLine("  " + names[e.Name] + " : " + note); }
            }
            catch (Exception ex) { conv = null; note = ex.Message; }
            if (conv == null) { bad++; Console.WriteLine("  echec " + cn + " " + names[e.Name] + " : " + note); continue; }
            e.Off = outb.Count; e.Size = conv.Length; outb.AddRange(conv); if (cn == "Polys") np++; else n++;
        }
        Console.Write("polys=" + np + " staticmesh=" + nsm + " ; ");
        int newExpOff = outb.Count;
        foreach (var e in exps)
        {
            WriteIndex(outb, e.Cls); WriteIndex(outb, e.Sup); outb.AddRange(BitConverter.GetBytes(e.Outer)); WriteIndex(outb, e.Name);
            outb.AddRange(BitConverter.GetBytes(e.Flags)); WriteIndex(outb, e.Size); if (e.Size > 0) WriteIndex(outb, e.Off);
        }
        var r = outb.ToArray(); Array.Copy(BitConverter.GetBytes(newExpOff), 0, r, 24, 4);
        File.WriteAllBytes(path, r);
        Console.WriteLine("modeles " + Path.GetFileName(path) + " : " + n + " convertis, " + bad + " echecs");
    }

    // copie d'un paquet de script dont les classes n'ont plus de ScriptText ("// Stripped"), pour la compilation seule
    static void StripText(string src, string dst)
    {
        var b = File.ReadAllBytes(src); var h = ReadHdr(b); int ne; var names = ReadNames(b, h, out ne); var exps = ReadExports(b, h);
        var outb = new List<byte>(b); int n = 0;
        foreach (var e in exps)
        {
            if (e.Cls != 0 || e.Size <= 0) continue;          // classe = export de classe 0
            int p = e.Off;                                       // une UClass n'a pas de liste de proprietes
            ReadIndex(b, ref p); ReadIndex(b, ref p);            // SuperField, Next
            int st = p; int text = ReadIndex(b, ref p);          // ScriptText
            if (text == 0) continue;
            var conv = new List<byte>();
            for (int i = e.Off; i < st; i++) conv.Add(b[i]);
            conv.Add(0);
            for (int i = p; i < e.Off + e.Size; i++) conv.Add(b[i]);
            e.Off = outb.Count; e.Size = conv.Count; outb.AddRange(conv); n++;
        }
        int newExpOff = outb.Count;
        foreach (var e in exps) { WriteIndex(outb, e.Cls); WriteIndex(outb, e.Sup); outb.AddRange(BitConverter.GetBytes(e.Outer)); WriteIndex(outb, e.Name); outb.AddRange(BitConverter.GetBytes(e.Flags)); WriteIndex(outb, e.Size); if (e.Size > 0) WriteIndex(outb, e.Off); }
        var r = outb.ToArray(); Array.Copy(BitConverter.GetBytes(newExpOff), 0, r, 24, 4); File.WriteAllBytes(dst, r);
        Console.WriteLine(Path.GetFileName(src) + " : " + n + " classes sans texte");
    }

    static void Inject(string path, string exportName, string dataFile)
    {
        var b = File.ReadAllBytes(path); var h = ReadHdr(b); int ne; var names = ReadNames(b, h, out ne); var exps = ReadExports(b, h);
        var data = File.ReadAllBytes(dataFile); var outb = new List<byte>(b);
        foreach (var e in exps) if (names[e.Name] == exportName) { e.Off = outb.Count; e.Size = data.Length; outb.AddRange(data); break; }
        int newExpOff = outb.Count;
        foreach (var e in exps) { WriteIndex(outb, e.Cls); WriteIndex(outb, e.Sup); outb.AddRange(BitConverter.GetBytes(e.Outer)); WriteIndex(outb, e.Name); outb.AddRange(BitConverter.GetBytes(e.Flags)); WriteIndex(outb, e.Size); if (e.Size > 0) WriteIndex(outb, e.Off); }
        var r = outb.ToArray(); Array.Copy(BitConverter.GetBytes(newExpOff), 0, r, 24, 4); File.WriteAllBytes(path, r);
        Console.WriteLine("injecte " + exportName + " (" + data.Length + " octets)");
    }

    // PkgTool pcsounds <entree.uax Xbox> <sortie.uax> : objets Sound au format PC.
    // Xbox et PC : None (fin des proprietes), FName du type (DareEvent : son de banque DARE), identifiant DARE (int) ;
    // PC (licence 13) : en plus int 0 + octet 0. Avec un autre type que DareEvent, le moteur lit un tableau paresseux (WAV).
    static void PcSounds(string path, string outPath)
    {
        var b = File.ReadAllBytes(path); var h = ReadHdr(b); int ne; var names = ReadNames(b, h, out ne); var imps = ReadImports(b, h); var exps = ReadExports(b, h);
        int none = names.IndexOf("None"), dare = names.IndexOf("DareEvent"); if (dare < 0) throw new Exception("pas de nom DareEvent"); var outb = new List<byte>(b); int n = 0;
        foreach (var e in exps)
        {
            string cn = e.Cls < 0 ? names[imps[-e.Cls - 1].ObjectName] : ""; if (cn != "Sound" || e.Size <= 0) continue;
            int p = e.Off; if (ReadIndex(b, ref p) != none) throw new Exception("Sound avec proprietes : " + names[e.Name]);
            if (ReadIndex(b, ref p) != dare) throw new Exception("Sound sans DareEvent : " + names[e.Name]);
            int id = BitConverter.ToInt32(b, p);
            var d = new List<byte>(); WriteIndex(d, none); WriteIndex(d, dare); d.AddRange(BitConverter.GetBytes(id)); d.AddRange(new byte[5]);
            e.Off = outb.Count; e.Size = d.Count; outb.AddRange(d); n++;
            Console.WriteLine("  " + names[e.Name] + " = " + id.ToString("X8"));
        }
        int newExpOff = outb.Count;
        foreach (var e in exps) { WriteIndex(outb, e.Cls); WriteIndex(outb, e.Sup); outb.AddRange(BitConverter.GetBytes(e.Outer)); WriteIndex(outb, e.Name); outb.AddRange(BitConverter.GetBytes(e.Flags)); WriteIndex(outb, e.Size); if (e.Size > 0) WriteIndex(outb, e.Off); }
        var r = outb.ToArray(); Array.Copy(BitConverter.GetBytes(newExpOff), 0, r, 24, 4);
        r[6] = 13; r[7] = 0;   // licence des .uax PC : avec la licence Xbox (21), USound::Serialize attend l'ancien format (tableau paresseux)
        File.WriteAllBytes(outPath, r);
        Console.WriteLine(n + " sons convertis -> " + outPath);
    }

    // histogramme des octets variables des surfaces (entre le plan et LightMapScale)
    static void ScanSurfs(string path, bool pc)
    {
        var b = File.ReadAllBytes(path); var h = ReadHdr(b); int ne; var names = ReadNames(b, h, out ne); var imps = ReadImports(b, h); var exps = ReadExports(b, h);
        var hist = new Dictionary<string, int>(); int models = 0, surfs = 0, fail = 0;
        foreach (var e in exps)
        {
            string cn = e.Cls < 0 ? names[imps[-e.Cls - 1].ObjectName] : ""; if (cn != "Model" || e.Size <= 0) continue;
            try
            {
                int p = e.Off; int nm = ReadIndex(b, ref p); if (names[nm] != "None") { fail++; continue; }
                p += 41; int vc = ReadIndex(b, ref p); p += 12 * vc; int pcn = ReadIndex(b, ref p); p += 12 * pcn;
                int nc = ReadIndex(b, ref p);
                for (int k = 0; k < nc; k++) { p += 37 + (pc ? 16 : 0); for (int f = 0; f < 7; f++) ReadIndex(b, ref p); p += 16 + 16 + 23; }
                int sc = ReadIndex(b, ref p);
                for (int k = 0; k < sc; k++)
                {
                    ReadIndex(b, ref p); p += 4; for (int f = 0; f < 5; f++) ReadIndex(b, ref p); ReadIndex(b, ref p); p += 16;
                    int n = pc ? 14 : 4; var key = BitConverter.ToString(b, p, n); p += n; p += 4;
                    hist[key] = hist.ContainsKey(key) ? hist[key] + 1 : 1; surfs++;
                }
                if (p > e.Off + e.Size) throw new Exception("depasse");
                models++;
            }
            catch { fail++; }
        }
        Console.WriteLine("modeles lus=" + models + " echecs=" + fail + " surfaces=" + surfs);
        foreach (var kv in hist) Console.WriteLine("  " + kv.Key + "  x" + kv.Value);
    }

    static void ListExports(string path, string classFilter)
    {
        var b = File.ReadAllBytes(path); var h = ReadHdr(b); int e; var n = ReadNames(b, h, out e); var imps = ReadImports(b, h);
        int p = h.ExportOffset;
        for (int i = 0; i < h.ExportCount; i++)
        {
            int cls = ReadIndex(b, ref p), sup = ReadIndex(b, ref p); int outer = BitConverter.ToInt32(b, p); p += 4;
            int name = ReadIndex(b, ref p); uint flags = BitConverter.ToUInt32(b, p); p += 4;
            int size = ReadIndex(b, ref p); int off = size > 0 ? ReadIndex(b, ref p) : 0;
            string cn = cls < 0 ? n[imps[-cls - 1].ObjectName] : cls == 0 ? "Class" : "(export " + cls + ")";
            if (classFilter == null || cn.Equals(classFilter, StringComparison.OrdinalIgnoreCase))
                Console.WriteLine(cn + " " + n[name] + " off=" + off + " size=" + size + " flags=0x" + flags.ToString("X8") + " outer=" + outer + " super=" + sup);
        }
    }

    static void ListImports(string path)
    {
        var b = File.ReadAllBytes(path); var h = ReadHdr(b); int e; var n = ReadNames(b, h, out e); var imps = ReadImports(b, h);
        for (int i = 0; i < imps.Count; i++) Console.WriteLine(n[imps[i].ClassPackage] + "." + n[imps[i].ClassName] + " " + ObjPath(n, imps, i));
    }

    // regles : une par ligne, "Engine.R6LightBeam=R6XboxCompat" (redirige l'objet de premier niveau dans ce paquet)
    //          ou "X_SFX_ALCATRAZ=*" pour renommer un paquet entier vers le paquet cible indique apres '>' : "X_SFX_ALCATRAZ>XboxStubs"
    static void Remap(string path, string rulesFile)
    {
        var b = File.ReadAllBytes(path); var h = ReadHdr(b); int nEnd; var names = ReadNames(b, h, out nEnd); var imps = ReadImports(b, h);
        var nameFlags = new Dictionary<int, uint>();
        { int p = h.NameOffset; for (int i = 0; i < h.NameCount; i++) { int len = ReadIndex(b, ref p); p += Math.Max(len, 0); nameFlags[i] = BitConverter.ToUInt32(b, p); p += 4; } }
        Func<string, int> nameIdx = s =>
        {
            int k = names.FindIndex(x => x.Equals(s, StringComparison.OrdinalIgnoreCase));
            if (k >= 0) return k; names.Add(s); nameFlags[names.Count - 1] = 0x00070010; return names.Count - 1;
        };
        int nCore = nameIdx("Core"), nPackage = nameIdx("Package");
        Func<string, int> pkgImport = s =>
        {
            for (int i = 0; i < imps.Count; i++) if (imps[i].Outer == 0 && names[imps[i].ObjectName].Equals(s, StringComparison.OrdinalIgnoreCase)) return -(i + 1);
            imps.Add(new Imp { ClassPackage = nCore, ClassName = nPackage, Outer = 0, ObjectName = nameIdx(s) }); return -imps.Count;
        };
        int changed = 0;
        foreach (var raw in File.ReadAllLines(rulesFile))
        {
            var line = raw.Trim(); if (line == "" || line.StartsWith("#")) continue;
            if (line.Contains(">"))
            {   // renommage d'un import de paquet de premier niveau
                var pr = line.Split('>'); var from = pr[0].Trim(); var to = pr[1].Trim();
                for (int i = 0; i < imps.Count; i++)
                    if (imps[i].Outer == 0 && names[imps[i].ObjectName].Equals(from, StringComparison.OrdinalIgnoreCase)) { imps[i].ObjectName = nameIdx(to); changed++; }
                continue;
            }
            if (line.Contains("~"))
            {   // remplacement d'un objet : "R6Gameplay.R6ScriptedSequence~Engine.Info" (objet de premier niveau d'un paquet)
                var pr = line.Split('~'); var from = pr[0].Trim(); var to = pr[1].Trim();
                int d1 = from.IndexOf('.'), d2 = to.IndexOf('.');
                string fp = from.Substring(0, d1), fo = from.Substring(d1 + 1), tp = to.Substring(0, d2), to2 = to.Substring(d2 + 1);
                for (int i = 0; i < imps.Count; i++)
                {
                    var im = imps[i]; if (im.Outer >= 0 || !names[im.ObjectName].Equals(fo, StringComparison.OrdinalIgnoreCase)) continue;
                    var o = imps[-im.Outer - 1];
                    if (o.Outer == 0 && names[o.ObjectName].Equals(fp, StringComparison.OrdinalIgnoreCase)) { im.Outer = pkgImport(tp); im.ObjectName = nameIdx(to2); changed++; }
                }
                continue;
            }
            var kv = line.Split('='); var full = kv[0].Trim(); var target = kv[1].Trim();
            int dot = full.IndexOf('.'); var pkg = full.Substring(0, dot); var obj = full.Substring(dot + 1);
            for (int i = 0; i < imps.Count; i++)
            {
                var im = imps[i]; if (im.Outer >= 0 || !names[im.ObjectName].Equals(obj, StringComparison.OrdinalIgnoreCase)) continue;
                var o = imps[-im.Outer - 1];
                if (o.Outer == 0 && names[o.ObjectName].Equals(pkg, StringComparison.OrdinalIgnoreCase)) { im.Outer = pkgImport(target); changed++; }
            }
        }
        // ecriture : noms puis imports en fin de fichier, en-tete mis a jour, donnees des objets inchangees
        var outb = new List<byte>(b);
        int newNameOff = outb.Count;
        for (int i = 0; i < names.Count; i++)
        {
            var bytes = Encoding.Default.GetBytes(names[i]); WriteIndex(outb, bytes.Length + 1); outb.AddRange(bytes); outb.Add(0);
            outb.AddRange(BitConverter.GetBytes(nameFlags[i]));
        }
        int newImpOff = outb.Count;
        foreach (var im in imps) { WriteIndex(outb, im.ClassPackage); WriteIndex(outb, im.ClassName); outb.AddRange(BitConverter.GetBytes(im.Outer)); WriteIndex(outb, im.ObjectName); }
        var r = outb.ToArray();
        Array.Copy(BitConverter.GetBytes(names.Count), 0, r, 12, 4); Array.Copy(BitConverter.GetBytes(newNameOff), 0, r, 16, 4);
        Array.Copy(BitConverter.GetBytes(imps.Count), 0, r, 28, 4); Array.Copy(BitConverter.GetBytes(newImpOff), 0, r, 32, 4);
        // generation courante : nombre de noms
        Array.Copy(BitConverter.GetBytes(names.Count), 0, r, 0x38 + 8 * (h.GenCount - 1) + 4, 4);
        File.WriteAllBytes(path, r);
        Console.WriteLine("remap " + Path.GetFileName(path) + " : " + changed + " imports rediriges, " + names.Count + " noms, " + imps.Count + " imports");
    }
}
