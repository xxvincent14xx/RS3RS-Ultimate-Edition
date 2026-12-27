// Verification des mises a jour de dgVoodoo2, ReShade, DSOAL et OpenRVS (sites officiels, au plus deux fois par jour).
// Le lanceur ne telecharge rien tout seul : il signale la nouvelle version et ouvre sa page.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;

partial class LauncherForm
{
    class Upd { public string Name, Installed, Latest, Page; public bool Newer; }
    ActionItem updItem;
    volatile bool updBusy; List<Upd> updList = new List<Upd>(); DateTime updLast = DateTime.MinValue;
    string dsoalBuild = "", openrvsVersion = ""; // versions posees par le lanceur, rangees dans [Complements]

    void BuildUpdates()
    {
        updItem = new ActionItem { Label = "Mises à jour", Glyph = G.Download, Run = ShowUpdates,
            Detail = () =>
            {
                if (updBusy) return "Vérification…";
                if (updLast == DateTime.MinValue) return "Entrée pour vérifier";
                int n = updList.Count(u => u.Newer);
                return n == 0 ? "Tout est à jour" : n == 1 ? "1 disponible" : n + " disponibles";
            },
            Hint = "Compare dgVoodoo2, ReShade, DSOAL et OpenRVS avec leurs dernières versions officielles. Rien n'est téléchargé sans toi." };
    }

    // au demarrage : verification discrete (trois petites requetes)
    void UpdatesAuto() { if (!captureMode) CheckUpdates(false); }

    void CheckUpdates(bool show)
    {
        if (updBusy) return;
        updBusy = true; Invalidate();
        var t = new Thread(() =>
        {
            var list = new List<Upd>();
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
            list.Add(Check("dgVoodoo2", DgVoodooInstalled(), () => ReleaseTag(Get("https://api.github.com/repos/dege-diosg/dgVoodoo2/releases/latest")),
                "https://github.com/dege-diosg/dgVoodoo2/releases/latest"));
            list.Add(Check("ReShade", ReShadeInstalled(), () => { var m = Regex.Match(Get("https://reshade.me/"), @"ReShade_Setup_([0-9.]+)\.exe"); return m.Success ? m.Groups[1].Value : null; },
                "https://reshade.me/"));
            list.Add(Check("DSOAL", AddonStateNow(Addons[1]) > 0 ? dsoalBuild : "", () =>
            {
                var j = Get("https://api.github.com/repos/kcat/dsoal/releases/tags/archive");
                var n = Regex.Matches(j, @"DSOAL_r(\d+)\.zip").Cast<Match>().Select(m => int.Parse(m.Groups[1].Value)).DefaultIfEmpty(0).Max();
                return n > 0 ? "r" + n : null;
            }, "https://github.com/kcat/dsoal/releases/tag/latest-master"));
            list.Add(Check("OpenRVS", AddonStateNow(Addons[2]) > 0 ? openrvsVersion : "", () => ReleaseTag(Get("https://api.github.com/repos/OpenRVS-devs/OpenRVS/releases/latest")),
                "https://github.com/OpenRVS-devs/OpenRVS/releases/latest"));
            try
            {
                BeginInvoke((Action)(() =>
                {
                    updList = list; updLast = DateTime.Now; updBusy = false;
                    int n = list.Count(u => u.Newer);
                    if (show) ShowUpdates();
                    else if (n > 0) SetStatus(n + (n > 1 ? " mises à jour disponibles" : " mise à jour disponible") + " : Système, Mises à jour.", 0);
                    Invalidate();
                }));
            }
            catch { updBusy = false; }
        }) { IsBackground = true };
        t.Start();
    }

    static Upd Check(string name, string installed, Func<string> latest, string page)
    {
        var u = new Upd { Name = name, Installed = installed ?? "", Page = page };
        try { u.Latest = latest() ?? ""; } catch { u.Latest = ""; }
        u.Newer = u.Installed != "" && u.Latest != "" && CompareVersions(u.Latest, u.Installed) > 0;
        return u;
    }

    static string Get(string url)
    {
        using (var w = new WebClient())
        {
            w.Headers[HttpRequestHeader.UserAgent] = "R6GoldLauncher";
            w.Encoding = System.Text.Encoding.UTF8;
            return w.DownloadString(url);
        }
    }

    static string ReleaseTag(string json) { var m = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\""); return m.Success ? m.Groups[1].Value : null; }

    // compare des versions comme « v2.87.8 », « 6.9.1 » ou « r699 »
    static int CompareVersions(string a, string b)
    {
        var x = Regex.Matches(a, @"\d+").Cast<Match>().Select(m => long.Parse(m.Value)).ToArray();
        var y = Regex.Matches(b, @"\d+").Cast<Match>().Select(m => long.Parse(m.Value)).ToArray();
        for (int i = 0; i < Math.Max(x.Length, y.Length); i++)
        {
            long p = i < x.Length ? x[i] : 0, q = i < y.Length ? y[i] : 0;
            if (p != q) return p.CompareTo(q);
        }
        return 0;
    }

    // dgVoodoo note sa version « 2.8.7.6 » dans ses DLL, et « v2.87.6 » sur ses sorties
    string DgVoodooInstalled()
    {
        try
        {
            var p = Path.Combine(Sys, "D3D8.dll"); if (!File.Exists(p)) return "";
            var v = FileVersionInfo.GetVersionInfo(p);
            if ((v.ProductName ?? "").IndexOf("dgVoodoo", StringComparison.OrdinalIgnoreCase) < 0) return "";
            var n = (v.ProductVersion ?? "").Split('.');
            return n.Length >= 4 ? n[0] + "." + n[1] + n[2] + "." + n[3] : v.ProductVersion;
        }
        catch { return ""; }
    }

    string ReShadeInstalled()
    {
        foreach (var f in new[] { "dxgi.dll", "dxgi.dll.off" })
            try
            {
                var p = Path.Combine(Sys, f); if (!File.Exists(p)) continue;
                var v = FileVersionInfo.GetVersionInfo(p);
                if ((v.ProductName ?? "").IndexOf("ReShade", StringComparison.OrdinalIgnoreCase) >= 0) return v.ProductVersion;
            }
            catch { }
        return "";
    }

    void ShowUpdates()
    {
        if (updBusy) return;
        if (updLast == DateTime.MinValue || (DateTime.Now - updLast).TotalMinutes > 5) { CheckUpdates(true); return; }
        var lines = updList.Select(u =>
            u.Name + " : " + (u.Installed == "" ? "non installé" : u.Installed) +
            (u.Latest == "" ? " (dernière version introuvable)" : u.Newer ? "  →  " + u.Latest + " disponible" : " (à jour)"));
        var newer = updList.Where(u => u.Newer).ToList();
        if (newer.Count == 0) { Alert("Tout est à jour", string.Join("\n", lines)); return; }
        Confirm(newer.Count == 1 ? "Une mise à jour disponible" : newer.Count + " mises à jour disponibles",
            string.Join("\n", lines) + "\n\nLe lanceur ouvre les pages officielles : télécharge et installe ce que tu veux garder.",
            "Ouvrir les pages", false, () => { foreach (var u in newer) OpenUrl(u.Page); });
    }
}
