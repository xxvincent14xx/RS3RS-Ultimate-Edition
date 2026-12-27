// Outil d'analyse : charge un paquet Unreal 2 avec UELib (build Raven Shield), compte les objets lus sans erreur
// et decompile les classes UnrealScript dans un dossier.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UELib;
using UELib.Core;

static class UeTool
{
    // table des fonctions natives (numero -> nom, operateur) construite depuis les paquets PC
    static int BuildNtl(string outFile, string[] pkgs)
    {
        var map = new Dictionary<ushort, NativeTableItem>();
        foreach (var path in pkgs)
        {
            try
            {
                var pkg = UnrealLoader.LoadPackage(path, UnrealPackage.GameBuild.BuildName.R6RS, FileAccess.Read);
                pkg.InitializePackage(UnrealPackage.InitFlags.All);
                int n = 0;
                foreach (var f in pkg.Objects.OfType<UFunction>())
                {
                    if (f.NativeToken <= 0) continue;
                    var t = f.IsOperator() ? (f.IsPre() ? FunctionType.PreOperator : f.IsPost() ? FunctionType.PostOperator : FunctionType.Operator) : FunctionType.Function;
                    var key = (ushort)f.NativeToken;
                    if (!map.ContainsKey(key)) { map[key] = new NativeTableItem { Name = f.FriendlyName, OperPrecedence = f.OperPrecedence, Type = t, ByteToken = f.NativeToken }; n++; }
                }
                Console.WriteLine(Path.GetFileName(path) + " : " + n + " natives");
            }
            catch (Exception ex) { Console.WriteLine(Path.GetFileName(path) + " : echec " + ex.Message); }
        }
        var ntl = new NativesTablePackage();
        ntl.NativeTableList = map.Values.OrderBy(i => i.ByteToken).ToList();
        ntl.NativeTokenMap = map;
        using (var fs = File.Create(outFile)) ntl.Serialize(fs);
        Console.WriteLine("table : " + map.Count + " natives -> " + outFile);
        return 0;
    }

    static NativesTablePackage LoadNtl()
    {
        var p = Environment.GetEnvironmentVariable("R6_NTL"); if (string.IsNullOrEmpty(p) || !File.Exists(p)) return null;
        var ntl = new NativesTablePackage(); using (var fs = File.OpenRead(p)) ntl.Deserialize(fs);
        if (ntl.NativeTokenMap == null || ntl.NativeTokenMap.Count == 0) ntl.NativeTokenMap = ntl.NativeTableList.ToDictionary(i => (ushort)i.ByteToken);
        return ntl;
    }

    static int Main(string[] args)
    {
        if (args[0] == "--ntl") return BuildNtl(args[1], args.Skip(2).ToArray());
        if (args[0] == "--scripttext")
        {   // classes dont le paquet garde le texte source (ScriptText)
            var pk = UnrealLoader.LoadPackage(args[1], UnrealPackage.GameBuild.BuildName.R6RS, FileAccess.Read);
            pk.InitializePackage(UnrealPackage.InitFlags.All);
            int with = 0, without = 0;
            foreach (var c in pk.Objects.OfType<UClass>())
            {
                var st = c.ScriptText;
                if (st != null) { with++; if (with <= 3) { string txt; try { txt = st.Decompile(); } catch (Exception ex) { txt = "?" + ex.Message; } Console.WriteLine("-- " + c.Name + " : " + (txt.Length > 200 ? txt.Substring(0, 200) : txt).Replace("\r", "").Replace("\n", " | ")); } }
                else without++;
            }
            Console.WriteLine("avec texte=" + with + " sans=" + without);
            return 0;
        }
        string path = args[0], outDir = args.Length > 1 ? args[1] : null;
        var build = args.Length > 2 ? (UnrealPackage.GameBuild.BuildName)Enum.Parse(typeof(UnrealPackage.GameBuild.BuildName), args[2]) : UnrealPackage.GameBuild.BuildName.R6RS;
        Console.WriteLine("paquet : " + Path.GetFileName(path) + "  build force : " + build);
        UnrealPackage pkg;
        try { pkg = UnrealLoader.LoadPackage(path, build, FileAccess.Read); }
        catch (Exception ex) { Console.WriteLine("ECHEC ouverture : " + ex.GetType().Name + " : " + ex.Message); return 1; }
        var ntlp = LoadNtl(); if (ntlp != null) { pkg.NTLPackage = ntlp; Console.WriteLine("table des natives chargee : " + ntlp.NativeTokenMap.Count); }
        try { pkg.InitializePackage(UnrealPackage.InitFlags.All); }
        catch (Exception ex) { Console.WriteLine("ECHEC initialisation : " + ex.GetType().Name + " : " + ex.Message); }
        var objs = pkg.Objects.Where(o => o != null && o.ExportTable != null).ToList();
        Console.WriteLine("exports charges : " + objs.Count);
        int ok = 0, bad = 0; var errTypes = new Dictionary<string, int>(); var firstErr = new Dictionary<string, string>();
        foreach (var o in objs)
        {
            var t = o.Class != null ? o.Class.Name.ToString() : o.GetType().Name;
            if (o.ThrownException != null)
            {
                bad++;
                errTypes[t] = errTypes.ContainsKey(t) ? errTypes[t] + 1 : 1;
                if (!firstErr.ContainsKey(t)) firstErr[t] = o.ThrownException.GetType().Name + " : " + o.ThrownException.Message;
            }
            else ok++;
        }
        Console.WriteLine("objets lus sans erreur : " + ok + " ; en erreur : " + bad);
        foreach (var kv in errTypes.OrderByDescending(k => k.Value).Take(15))
            Console.WriteLine("  erreurs " + kv.Key + " x" + kv.Value + "  (" + firstErr[kv.Key] + ")");
        // statistiques par classe et proprietes des objets dont la classe correspond au filtre (4e argument)
        if (args.Length > 3)
        {
            var groups = objs.GroupBy(o => o.Class != null ? o.Class.Name.ToString() : "?").OrderByDescending(gr => gr.Count()).ToList();
            Console.WriteLine("types d'objets : " + string.Join(", ", groups.Take(45).Select(gr => gr.Key + "(" + gr.Count() + ")")));
            var filt = args[3]; int shown = 0, withProps = 0, total = 0;
            var dump = new System.Text.StringBuilder();
            foreach (var o in objs)
            {
                var cn = o.Class != null ? o.Class.Name.ToString() : "?";
                if (!cn.StartsWith(filt, StringComparison.OrdinalIgnoreCase)) continue;
                total++;
                int np = o.Properties != null ? o.Properties.Count : 0; if (np > 0) withProps++;
                string txt; try { txt = o.Decompile(); } catch (Exception ex) { txt = "// echec : " + ex.Message; }
                dump.AppendLine("// ===== " + cn + " " + o.Name + "  (" + np + " proprietes)").AppendLine(txt);
                if (shown++ < 3) Console.WriteLine("--- " + cn + " " + o.Name + " (" + np + " proprietes)\n" + (txt.Length > 1400 ? txt.Substring(0, 1400) + "\n..." : txt));
            }
            Console.WriteLine("objets " + filt + "* : " + total + " ; avec proprietes lues : " + withProps);
            if (outDir != null) { Directory.CreateDirectory(outDir); File.WriteAllText(Path.Combine(outDir, Path.GetFileNameWithoutExtension(path) + "_" + filt + ".txt"), dump.ToString()); }
        }
        var classes = objs.OfType<UClass>().ToList();
        Console.WriteLine("classes UnrealScript : " + classes.Count);
        if (outDir != null && classes.Count > 0)
        {
            Directory.CreateDirectory(outDir);
            int dok = 0, dbad = 0;
            foreach (var c in classes)
            {
                string txt;
                try { txt = c.Decompile(); dok++; }
                catch (Exception ex) { txt = "// echec decompilation : " + ex.Message; dbad++; }
                var outer = c.Outer != null ? c.Outer.Name + "." : "";
                File.WriteAllText(Path.Combine(outDir, outer + c.Name + ".uc"), txt ?? "");
            }
            Console.WriteLine("decompilees : " + dok + " ; echecs : " + dbad);
            Console.WriteLine("exemples : " + string.Join(", ", classes.Take(40).Select(c => (c.Outer != null ? c.Outer.Name + "." : "") + c.Name)));
        }
        return 0;
    }
}
