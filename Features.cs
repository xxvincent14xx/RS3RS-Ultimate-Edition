// Fonctions ajoutees au lanceur : version Xbox (xemu), Discord, mods et complements, captures,
// lancement depuis Steam, campagne et succes. Dessin des panneaux correspondants en fin de fichier.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

class Ach
{
    public string Title, Desc; public bool Got; public float Progress; public string Count;
    public Ach(string t, string d, double have, double need, string unit = "")
    {
        Title = t; Desc = d; Got = have >= need; Progress = (float)Math.Max(0, Math.Min(1, have / need));
        Count = need > 1 ? Math.Min(have, need).ToString("0", CultureInfo.InvariantCulture) + " / " + need.ToString("0", CultureInfo.InvariantCulture) + unit : "";
    }
}

class XFile { public string Path; public uint Size, Sector; }

partial class LauncherForm
{
    static string BaseDir { get { return AppDomain.CurrentDomain.BaseDirectory; } }

    // ---------- Etat des fonctions ----------
    string xemuPath = "", xisoPath = "";
    int xboxLaunches; double xboxSeconds; volatile bool converting;
    ToggleItem xemuFull; ActionItem xemuItem, xisoItem, xboxPlay, xboxScan, xemuGet, xemuFiles;

    string discordId = ""; bool discordOn = true;
    DiscordRpc discord; ActionItem discordItem;
    DateTime sessionStart = DateTime.MinValue; bool sessionXbox; double nextPresence;

    ActionItem steamItem; string steamState = "";

    ChoiceItem modChoice, modInstalled, fov, mapPack; ActionItem modAdd, modDel, modFolder, reshadeItem, soundItem, rvsItem, mapPackGo;

    ChoiceItem shotChoice; ToggleItem shotAuto; ActionItem shotOpen, shotExport, shotFolder;
    List<string> shots = new List<string>();

    int campMissions = -1, campDiff = 1; bool campDone; string[] campList = new string[0];
    readonly Dictionary<string, string[]> missionNames = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
    bool achOpen;

    void BuildFeatures()
    {
        BuildAudio();
        BuildUpdates();
        Action custom = () => { if (!loading) { dirty = true; } Invalidate(); };

        // Version Xbox
        xemuItem = new ActionItem { Label = "Émulateur xemu", Glyph = G.Folder, Run = ChooseXemu,
            Detail = () => File.Exists(xemuPath) ? xemuPath : "Introuvable : Entrée pour le choisir",
            Hint = "xemu fait tourner les jeux de la première Xbox sur PC. Entrée pour indiquer où se trouve xemu.exe." };
        xisoItem = new ActionItem { Label = "Image du jeu Xbox", Glyph = G.Disc, Run = ImportXiso,
            Detail = () => converting ? "Conversion en cours…" : File.Exists(xisoPath) ? xisoPath : "Aucune : Entrée pour importer",
            Hint = "L'image de ton disque Rainbow Six 3 Xbox (.iso). Une image Redump complète est convertie en XISO par extract-xiso, sans toucher à l'original." };
        xboxPlay = new ActionItem { Label = "Lancer la version Xbox", Glyph = G.Play, Run = PlayXbox,
            IsEnabled = () => File.Exists(xemuPath) && File.Exists(xisoPath) && !converting,
            Hint = "Démarre la campagne Xbox dans xemu, avec ta manette. Le lanceur revient quand tu fermes xemu.",
            DisabledHint = "Il faut d'abord xemu et l'image du jeu (lignes au-dessus)." };
        xemuFiles = new ActionItem { Label = "Fichiers de la console", Glyph = G.Settings, Run = ConfigureXemuFiles,
            Detail = () => { CheckXemuFiles(); int n = (xMcpx ? 1 : 0) + (xBios ? 1 : 0) + (xHdd ? 1 : 0); return n == 3 ? "Prêts" : n + " sur 3 : Entrée pour les choisir"; },
            Hint = "Choisis ton MCPX, ton BIOS et le disque dur : le lanceur les inscrit dans la configuration de xemu (xemu doit être fermé)." };
        xemuFull = new ToggleItem { Label = "xemu en plein écran", Value = true, Changed = () => { SaveSettings(); Invalidate(); },
            Hint = "Ouvre xemu directement en plein écran (option -full-screen)." };
        xboxScan = new ActionItem { Label = "Analyser le contenu du disque", Glyph = G.Search, Run = AnalyzeXiso,
            IsEnabled = () => File.Exists(xisoPath) && !converting,
            Hint = "Liste les fichiers du disque Xbox et compare ses paquets Unreal à ceux du jeu PC : première étape pour savoir ce qu'un mod pourrait en tirer.",
            DisabledHint = "Importe d'abord l'image du jeu." };
        xemuGet = new ActionItem { Label = "Télécharger xemu", Glyph = G.Open, Run = () => OpenUrl("https://xemu.app/"),
            Hint = "Ouvre le site officiel de xemu. Il faut aussi les fichiers de ta console (MCPX, BIOS, disque dur) : voir le panneau de droite." };

        // Mods et complements
        modChoice = new ChoiceItem { Label = "Mod au lancement", Changed = custom,
            Hint = "Le mod chargé au démarrage (fichiers .mod du dossier Mods). Écrit dans RavenShield.ini au moment de lancer la partie." };
        modAdd = new ActionItem { Label = "Installer un mod (archive)", Glyph = G.Download, Run = InstallMod,
            Hint = "Copie le contenu d'une archive de mod (.zip, .7z ou .rar) dans le jeu. Les fichiers remplacés sont gardés de côté pour pouvoir désinstaller." };
        mapPack = new ChoiceItem { Label = "Pack de cartes",
            Hint = "Packs de cartes de la communauté, à installer en un clic (ligne suivante)." };
        foreach (var mp in MapPacks) mapPack.Options.Add(new Opt(mp.Name + " · " + mp.Mo.ToString("0.#", Fr) + " Mo", mp.File));
        mapPack.Index = 0;
        mapPackGo = new ActionItem { Label = "Installer ce pack de cartes", Glyph = G.Download, Run = InstallMapPack,
            Detail = () =>
            {
                if (installBusy) return "Installation…";
                int i = mapPack.Index; if (i < 0) return "";
                return File.Exists(Path.Combine(ModStore, "Cartes - " + MapPacks[i].Name, "files.txt")) ? "Installé" : "";
            },
            Hint = "Télécharge le pack choisi et l'installe comme un mod : il apparaît ensuite dans « Mods installés »." };
        modInstalled = new ChoiceItem { Label = "Mods installés", IsEnabled = () => modInstalled.Options.Count > 0,
            Hint = "Les mods installés par le lanceur. Choisis-en un, puis la ligne suivante pour le retirer.",
            DisabledHint = "Aucun mod installé par le lanceur pour l'instant." };
        modDel = new ActionItem { Label = "Désinstaller ce mod", Glyph = G.Delete, Danger = true, Run = UninstallMod,
            IsEnabled = () => modInstalled.Options.Count > 0,
            Hint = "Retire les fichiers du mod choisi et remet ceux qu'il avait remplacés.", DisabledHint = "Aucun mod installé par le lanceur pour l'instant." };
        soundItem = new ActionItem { Label = "Son 3D EAX (DSOAL)", Glyph = G.Volume, Run = () => ToggleAddon(Addons[1]),
            Detail = () => AddonText(Addons[1]),
            Hint = "DSOAL redonne l'écho et la réverbération EAX des pièces sur Windows récent. Entrée l'active ou le coupe ; s'il manque, ouvre sa page de téléchargement." };
        rvsItem = new ActionItem { Label = "Multijoueur (OpenRVS)", Glyph = G.Globe, Run = OpenRvs,
            Detail = () => AddonText(Addons[2]),
            Hint = "Les serveurs d'Ubisoft sont fermés : OpenRVS remet en marche la liste des serveurs de la communauté (menu Multijoueur du jeu). Entrée l'active ou le coupe." };
        modFolder = new ActionItem { Label = "Ouvrir le dossier Mods", Glyph = G.Open,
            Run = () => { var d = Path.Combine(gameDir, "Mods"); if (Directory.Exists(d)) Process.Start("explorer.exe", "\"" + d + "\""); },
            Hint = "Ouvre le dossier des mods du jeu dans l'Explorateur." };
        reshadeItem = new ActionItem { Label = "ReShade (filtres d'image)", Glyph = G.Effects, Run = () => ToggleAddon(Addons[0]),
            Detail = () => AddonText(Addons[0]),
            Hint = "ReShade ajoute SMAA et netteté par-dessus dgVoodoo2. Touche Début en jeu pour ses réglages. Entrée l'active ou le coupe." };
        fov = new ChoiceItem { Label = "Champ de vision", Changed = custom,
            Hint = "Le jeu règle son champ de vision pour le 4:3. « Adapté à l'écran » l'élargit pour garder la même hauteur de vue en 16:9." };

        // Captures
        shotChoice = new ChoiceItem { Label = "Capture", IsEnabled = () => shots.Count > 0, Changed = () => Invalidate(),
            Hint = "F12 en jeu prend une capture. ← → pour les parcourir.", DisabledHint = "Aucune capture pour l'instant : appuie sur F12 en jeu." };
        shotOpen = new ActionItem { Label = "Ouvrir en grand", Glyph = G.Picture, IsEnabled = () => shots.Count > 0,
            Run = () => { var p = shotChoice.Value; if (File.Exists(p)) Process.Start(p); },
            Hint = "Ouvre la capture dans la visionneuse de Windows.", DisabledHint = "Aucune capture pour l'instant : appuie sur F12 en jeu." };
        shotExport = new ActionItem { Label = "Exporter en PNG", Glyph = G.Save, IsEnabled = () => shots.Count > 0, Run = () => ExportShots(true),
            Detail = () => ShortPath(ExportDir),
            Hint = "Le jeu enregistre des BMP lourds : ils sont convertis en PNG dans Images\\Raven Shield. Les BMP d'origine restent en place.",
            DisabledHint = "Aucune capture pour l'instant : appuie sur F12 en jeu." };
        shotAuto = new ToggleItem { Label = "Export automatique", Value = true, Changed = () => { SaveSettings(); Invalidate(); },
            Hint = "Après chaque partie, les nouvelles captures sont converties en PNG dans Images\\Raven Shield." };
        shotFolder = new ActionItem { Label = "Ouvrir le dossier des captures", Glyph = G.Open,
            Run = () => { var d = Directory.Exists(ExportDir) ? ExportDir : ShotDir; if (Directory.Exists(d)) Process.Start("explorer.exe", "\"" + d + "\""); else SetStatus("Aucune capture pour l'instant.", 0); },
            Hint = "Ouvre le dossier des PNG exportés (ou celui des BMP du jeu)." };

        // Integrations
        steamItem = new ActionItem { Label = "Lancer depuis Steam", Glyph = G.Link, Run = SetupSteam, Detail = () => steamState,
            Hint = "Le bouton Jouer de Steam ouvrira ce lanceur (options de lancement « … %command% ») : overlay et temps de jeu Steam gardés." };
        discordItem = new ActionItem { Label = "Statut Discord", Glyph = G.Chat, Run = DiscordAction,
            Detail = () => !DiscordRpc.ValidId(discordId) ? "Identifiant à coller" : !discordOn ? "Désactivé" : discord != null && discord.Connected ? "Activé · connecté" : "Activé · Discord fermé",
            Hint = "Affiche « Joue à Raven Shield » et la mission en cours sur ton profil Discord. Copie l'Application ID de ton appli Discord puis Entrée ici pour le coller ; ensuite Entrée active ou coupe le statut." };
    }

    // Appele par LoadState : tout ce qui depend du dossier du jeu
    void LoadFeatureState()
    {
        LoadMissionNames();
        ReadCampaign();
        LoadMods();
        LoadShots();
        RefreshSteamState();
        var a = Display.Current(); double asp = a.Height > 0 ? a.Width / (double)a.Height : 16 / 9.0;
        int auto = (int)Math.Round(2 * Math.Atan(Math.Tan(Math.PI / 4) * asp / (4 / 3.0)) * 180 / Math.PI);
        fov.Options = new List<Opt> { new Opt("D'origine (90°)", "90") };
        if (auto > 91) fov.Options.Add(new Opt("Adapté à l'écran (" + auto + "°)", auto.ToString()));
        foreach (var v in new[] { 100, 110 }) if (v != auto) fov.Options.Add(new Opt(v + "°", v.ToString()));
        string cur = null;
        if (File.Exists(ProfilePath)) { var u = Ini.Load(ProfilePath, Ansi); cur = Ini.Get(u, "Engine.PlayerController", "DefaultFOV"); }
        double cv; int ci = 90;
        if (cur != null && double.TryParse(cur, NumberStyles.Float, CultureInfo.InvariantCulture, out cv)) ci = (int)Math.Round(cv);
        if (!fov.Options.Any(o => o.Value == ci.ToString())) fov.Options.Add(new Opt(ci + "° (actuel)", ci.ToString()));
        fov.Index = -1; fov.Select(ci.ToString());
    }

    // Raven Shield 1.60 ignore CurrentMod et demarre toujours sur RavenShield. La console RS3RSConsole (tools\console,
    // copiee dans system) active le mod de [RS3RSConsole.RS3RSConsole] StartMod a la premiere image du menu, comme le
    // bouton « Activer » de Options > Jeu personnalise. Sans le paquet, on garde la console d'origine.
    void ApplyStartMod(List<string> ini, string keyword)
    {
        if (ini == null) return;
        bool ok = false;
        try
        {
            var src = Path.Combine(BaseDir, "tools", "console", "RS3RSConsole.u");
            var dst = Path.Combine(Sys, "RS3RSConsole.u");
            if (File.Exists(src) && (!File.Exists(dst) || new FileInfo(src).Length != new FileInfo(dst).Length || File.GetLastWriteTimeUtc(src) > File.GetLastWriteTimeUtc(dst)))
                File.Copy(src, dst, true);
            ok = File.Exists(dst);
        }
        catch { }
        Ini.Set(ini, "Engine.Engine", "PlayerConsole", ok ? "RS3RSConsole.RS3RSConsole" : "R6Game.R6Console");
        if (ok) Ini.Set(ini, "RS3RSConsole.RS3RSConsole", "StartMod", keyword);
    }

    // Reglages ajoutes, ecrits par Apply()
    void ApplyFeatures(List<string> ini, List<string> profile)
    {
        if (ini != null && modChoice.Value != "") Ini.Set(ini, "Core.System", "CurrentMod", modChoice.Value);
        if (modChoice.Value != "") ApplyStartMod(ini, modChoice.Value);
        if (profile != null && fov.Value != "")
        {
            var v = fov.Value + ".000000";
            Ini.Set(profile, "Engine.PlayerController", "DefaultFOV", v);
            Ini.Set(profile, "Engine.PlayerController", "DesiredFOV", v);
            // OpenRVS a son propre reglage de champ de vision : on le garde identique
            var rvs = Path.Combine(Sys, "openrvs.ini");
            if (File.Exists(rvs))
                try
                {
                    var l = File.ReadAllLines(rvs, Encoding.Default).ToList();
                    Ini.Set(l, "OpenRVS.OpenFOV", "FieldOfView", fov.Value);
                    File.WriteAllLines(rvs, l, Encoding.Default);
                }
                catch { }
        }
    }

    static void OpenUrl(string url) { try { Process.Start(url); } catch { } }
    static string ShortPath(string p)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return p.StartsWith(home, StringComparison.OrdinalIgnoreCase) ? "~" + p.Substring(home.Length) : p;
    }

    // ---------- Version Xbox ----------
    string ExtractXiso { get { return Path.Combine(BaseDir, @"tools\extract-xiso.exe"); } }
    string XboxDir { get { return Path.Combine(BaseDir, "Xbox"); } }

    static string FindXemu()
    {
        var c = new List<string> {
            Path.Combine(BaseDir, @"xemu\xemu.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"xemu\xemu.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\xemu\xemu.exe"),
            @"C:\xemu\xemu.exe" };
        try
        {
            var dl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            if (Directory.Exists(dl)) foreach (var d in Directory.GetDirectories(dl, "xemu*")) c.Add(Path.Combine(d, "xemu.exe"));
        }
        catch { }
        return c.FirstOrDefault(File.Exists) ?? "";
    }

    void ChooseXemu()
    {
        using (var d = new OpenFileDialog { Title = "Où se trouve xemu.exe ?", Filter = "xemu|xemu.exe|Programmes (*.exe)|*.exe" })
        {
            if (File.Exists(xemuPath)) d.InitialDirectory = Path.GetDirectoryName(xemuPath);
            if (d.ShowDialog(this) != DialogResult.OK) return;
            xemuPath = d.FileName; SaveSettings(); SetStatus("xemu : " + xemuPath, 1);
        }
    }

    static readonly long[] XisoOffsets = { 0, 0x18300000L, 0x0FD90000L, 0x02080000L };
    static readonly byte[] XisoMagic = Encoding.ASCII.GetBytes("MICROSOFT*XBOX*MEDIA");

    // Debut de la partition du jeu : 0 pour une XISO, plus loin pour une image Redump complete ; -1 si ce n'est pas un disque Xbox
    static long XisoBase(Stream fs)
    {
        var buf = new byte[20];
        foreach (var o in XisoOffsets)
        {
            if (o + 0x10000 + 28 > fs.Length) continue;
            fs.Position = o + 0x10000;
            if (fs.Read(buf, 0, 20) == 20 && buf.SequenceEqual(XisoMagic)) return o;
        }
        return -1;
    }

    static long XisoBase(string path)
    {
        try { using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) return XisoBase(fs); }
        catch { return -1; }
    }

    void ImportXiso()
    {
        if (converting) { SetStatus("Conversion déjà en cours…", 0); return; }
        using (var d = new OpenFileDialog { Title = "Image du disque Rainbow Six 3 (Xbox)", Filter = "Image de disque Xbox (*.iso;*.xiso)|*.iso;*.xiso|Tous les fichiers|*.*" })
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            var src = d.FileName;
            long b = XisoBase(src);
            if (b < 0) { Alert("Image non reconnue", "Ce fichier n'est pas une image de disque Xbox (système de fichiers XDVDFS introuvable)."); return; }
            if (b == 0) { xisoPath = src; SaveSettings(); SetStatus("Image Xbox prête : " + Path.GetFileName(src), 1); return; }
            if (!File.Exists(ExtractXiso)) { Alert("extract-xiso introuvable", "Il faut extract-xiso.exe dans le dossier « tools » du lanceur pour convertir une image Redump."); return; }
            var outDir = Path.Combine(Path.GetDirectoryName(src), "xiso");
            double go = (new FileInfo(src).Length - b) / 1073741824.0;
            Confirm("Convertir l'image ?", "C'est une image Redump complète (avec la partition vidéo du lecteur). xemu ne lit que la partition du jeu : extract-xiso va en écrire une copie d'environ " +
                go.ToString("0.0", Fr) + " Go dans « " + outDir + " ». L'original n'est pas modifié.", "Convertir", false, () => ConvertXiso(src, outDir));
        }
    }

    void ConvertXiso(string src, string outDir)
    {
        converting = true; SetStatus("Conversion de l'image Xbox en cours… (plusieurs minutes)", 0);
        new Thread(() =>
        {
            string result = null, err = null;
            try
            {
                Directory.CreateDirectory(outDir);
                var before = DateTime.Now.AddSeconds(-2);
                var psi = new ProcessStartInfo(ExtractXiso, "-r -d \"" + outDir + "\" \"" + src + "\"")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = outDir };
                using (var p = Process.Start(psi))
                {
                    var so = p.StandardOutput.ReadToEndAsync(); var se = p.StandardError.ReadToEnd();
                    p.WaitForExit();
                    var made = new DirectoryInfo(outDir).GetFiles("*.iso").Where(f => f.LastWriteTime >= before).OrderByDescending(f => f.LastWriteTime).FirstOrDefault();
                    if (made != null && XisoBase(made.FullName) == 0) result = made.FullName;
                    else err = (se + " " + so.Result).Trim();
                }
            }
            catch (Exception ex) { err = ex.Message; }
            try
            {
                BeginInvoke((Action)(() =>
                {
                    converting = false;
                    if (result != null) { xisoPath = result; SaveSettings(); SetStatus("Image Xbox convertie : " + Path.GetFileName(result), 1); }
                    else Alert("Conversion impossible", "extract-xiso n'a pas produit d'image valide." + (string.IsNullOrEmpty(err) ? "" : "\n\n" + (err.Length > 400 ? err.Substring(err.Length - 400) : err)));
                }));
            }
            catch { }
        }) { IsBackground = true, Name = "ExtractXiso" }.Start();
    }

    void PlayXbox()
    {
        if (!File.Exists(xemuPath)) { Alert("xemu introuvable", "Indique d'abord où se trouve xemu.exe (première ligne)."); return; }
        if (!File.Exists(xisoPath)) { Alert("Image introuvable", "Importe d'abord l'image du jeu Xbox."); return; }
        if (Process.GetProcessesByName("xemu").Length > 0) { SetStatus("xemu est déjà ouvert.", 0); return; }
        Process p;
        try
        {
            var args = "-dvd_path \"" + xisoPath + "\"" + (xemuFull.Value ? " -full-screen" : "");
            p = Process.Start(new ProcessStartInfo(xemuPath, args) { WorkingDirectory = Path.GetDirectoryName(xemuPath), UseShellExecute = false });
        }
        catch (Exception ex) { Alert("Lancement impossible", ex.Message); return; }
        xboxLaunches++; SaveSettings();
        sessionStart = DateTime.Now; sessionXbox = true; nextPresence = 0;
        SetStatus("Version Xbox en cours…", 0);
        var start = DateTime.Now;
        new Thread(() =>
        {
            try { if (p != null) p.WaitForExit(); } catch { }
            var secs = (DateTime.Now - start).TotalSeconds;
            try { BeginInvoke((Action)(() => XboxEnded(secs))); } catch { }
        }) { IsBackground = true, Name = "WatchXemu" }.Start();
        restoreState = WindowState == FormWindowState.Minimized ? FormWindowState.Normal : WindowState;
        WindowState = FormWindowState.Minimized;
    }

    void XboxEnded(double secs)
    {
        xboxSeconds += secs; sessionStart = DateTime.MinValue; PresenceClear(); SaveSettings();
        if (WindowState == FormWindowState.Minimized) WindowState = restoreState;
        Activate();
        SetStatus("Version Xbox fermée : " + Duration(secs) + ".", 1);
    }

    // Fichiers de console demandes par xemu, lus dans xemu.toml (a cote de xemu.exe, ou dans le profil)
    string XemuToml()
    {
        try
        {
            if (File.Exists(xemuPath)) { var t = Path.Combine(Path.GetDirectoryName(xemuPath), "xemu.toml"); if (File.Exists(t)) return t; }
            var a = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"xemu\xemu\xemu.toml");
            if (File.Exists(a)) return a;
        }
        catch { }
        return null;
    }

    double xemuCheck = -10; bool xMcpx, xBios, xHdd, xToml;
    void CheckXemuFiles()
    {
        if (time - xemuCheck < 2 && !captureMode) return;
        xemuCheck = time;
        xMcpx = xBios = xHdd = false;
        var toml = XemuToml(); xToml = toml != null;
        if (toml == null) return;
        try
        {
            var text = File.ReadAllText(toml);
            Func<string, bool> has = k =>
            {
                var m = Regex.Match(text, "^\\s*" + k + "\\s*=\\s*['\"](.+?)['\"]", RegexOptions.Multiline);
                if (!m.Success) return false;
                var p = m.Groups[1].Value.Replace("\\\\", "\\");
                if (!Path.IsPathRooted(p)) p = Path.Combine(Path.GetDirectoryName(toml), p);
                return File.Exists(p);
            };
            xMcpx = has("bootrom_path"); xBios = has("flashrom_path"); xHdd = has("hdd_path");
        }
        catch { }
    }

    // Choix des fichiers de console, ecrits dans [sys.files] de xemu.toml
    void ConfigureXemuFiles()
    {
        if (Process.GetProcessesByName("xemu").Length > 0) { Alert("xemu est ouvert", "Ferme xemu d'abord : il réécrit sa configuration en se fermant."); return; }
        var toml = XemuToml() ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"xemu\xemu\xemu.toml");
        var xdir = File.Exists(xemuPath) ? Path.GetDirectoryName(xemuPath) : "";
        var steps = new[] {
            new[] { "bootrom_path", "1/3 : ton MCPX (boot ROM, fichier de 512 octets)", "Image MCPX (*.bin)|*.bin|Tous les fichiers|*.*", "" },
            new[] { "flashrom_path", "2/3 : ton BIOS (flash ROM, 256 Ko ou 1 Mo)", "Image BIOS (*.bin;*.rom)|*.bin;*.rom|Tous les fichiers|*.*", "" },
            new[] { "hdd_path", "3/3 : le disque dur (xbox_hdd.qcow2)", "Disque dur xemu (*.qcow2;*.img)|*.qcow2;*.img|Tous les fichiers|*.*", "xbox_hdd.qcow2" } };
        var chosen = new Dictionary<string, string>(); var warn = new List<string>();
        foreach (var st in steps)
        {
            using (var d = new OpenFileDialog { Title = "Fichiers de la console " + st[1], Filter = st[2] })
            {
                if (Directory.Exists(xdir)) d.InitialDirectory = xdir;
                if (st[3] != "" && File.Exists(Path.Combine(xdir, st[3]))) d.FileName = st[3];
                if (d.ShowDialog(this) != DialogResult.OK) continue; // annule : on garde le reglage actuel
                var p = d.FileName; long len = new FileInfo(p).Length;
                if (st[0] == "bootrom_path")
                {
                    string md5;
                    using (var h = System.Security.Cryptography.MD5.Create()) md5 = BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(p))).Replace("-", "").ToLowerInvariant();
                    if (len != 512) warn.Add("Le MCPX devrait faire 512 octets (celui-ci : " + len + ").");
                    else if (md5 == "196a5f59a13382c185636e691d6c323d") warn.Add("Ce MCPX est un dump décalé de quelques octets connu pour ne pas marcher : refais l'extraction.");
                    else if (md5 != "d49c52a4102f6df7bcf8d0617ac475ed") warn.Add("Ce MCPX n'est pas le MCPX 1.0 attendu par xemu : il risque de ne pas démarrer.");
                }
                if (st[0] == "flashrom_path" && len != 262144 && len != 1048576) warn.Add("Un BIOS fait d'habitude 256 Ko ou 1 Mo (celui-ci : " + (len / 1024) + " Ko).");
                chosen[st[0]] = p;
            }
        }
        if (chosen.Count == 0) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(toml));
            var lines = File.Exists(toml) ? File.ReadAllLines(toml).ToList() : new List<string>();
            int sec = lines.FindIndex(l => l.Trim() == "[sys.files]");
            if (sec < 0) { if (lines.Count > 0 && lines[lines.Count - 1].Trim() != "") lines.Add(""); lines.Add("[sys.files]"); sec = lines.Count - 1; }
            foreach (var kv in chosen)
            {
                var val = kv.Key + " = \"" + kv.Value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
                int end = lines.FindIndex(sec + 1, l => l.TrimStart().StartsWith("["));
                if (end < 0) end = lines.Count;
                int at = lines.FindIndex(sec + 1, end - sec - 1, l => Regex.IsMatch(l, "^\\s*" + kv.Key + "\\s*="));
                if (at >= 0) lines[at] = val; else lines.Insert(sec + 1, val);
            }
            File.WriteAllLines(toml, lines, new UTF8Encoding(false));
            xemuCheck = -10; CheckXemuFiles();
            if (warn.Count > 0) Alert("Fichiers enregistrés, à vérifier", string.Join("\n\n", warn));
            else SetStatus("Fichiers de la console enregistrés dans la configuration de xemu.", 1);
        }
        catch (Exception ex) { Alert("Écriture impossible", ex.Message); }
        Invalidate();
    }

    // Analyse du disque : liste XDVDFS et en-tetes des paquets Unreal, compares a ceux du jeu PC
    void AnalyzeXiso()
    {
        var src = xisoPath; SetStatus("Analyse du disque Xbox…", 0);
        new Thread(() =>
        {
            string report = null, err = null;
            try { report = BuildXisoReport(src); } catch (Exception ex) { err = ex.Message; }
            try
            {
                BeginInvoke((Action)(() =>
                {
                    if (report == null) { Alert("Analyse impossible", err ?? "Lecture du disque impossible."); return; }
                    Directory.CreateDirectory(XboxDir);
                    var path = Path.Combine(XboxDir, "analyse-disque.txt");
                    File.WriteAllText(path, report, Encoding.UTF8);
                    SetStatus("Analyse écrite dans Xbox\\analyse-disque.txt", 1);
                    try { Process.Start(path); } catch { }
                }));
            }
            catch { }
        }) { IsBackground = true, Name = "AnalyzeXiso" }.Start();
    }

    static readonly HashSet<string> UnrealExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".u", ".ukx", ".usx", ".utx", ".uax", ".umx", ".rsm", ".ka", ".ush" };

    string BuildXisoReport(string path)
    {
        var files = new List<XFile>();
        var sb = new StringBuilder();
        var pkg = new Dictionary<string, Dictionary<string, int>>(StringComparer.OrdinalIgnoreCase);
        int notUnreal = 0;
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            long bas = XisoBase(fs); if (bas < 0) throw new IOException("Ce n'est pas un disque Xbox.");
            var vd = new byte[28]; fs.Position = bas + 0x10000; ReadFull(fs, vd);
            WalkXdvd(fs, bas, BitConverter.ToUInt32(vd, 20), BitConverter.ToUInt32(vd, 24), "", files, 0);
            var head = new byte[8];
            foreach (var f in files)
            {
                var ext = Path.GetExtension(f.Path);
                if (!UnrealExt.Contains(ext) || f.Size < 8) continue;
                fs.Position = bas + (long)f.Sector * 2048; ReadFull(fs, head);
                string key;
                if (BitConverter.ToUInt32(head, 0) == 0x9E2A83C1) key = "version " + BitConverter.ToUInt16(head, 4) + ", licence " + BitConverter.ToUInt16(head, 6);
                else { key = "en-tête non standard (compressé ou format console)"; notUnreal++; }
                Dictionary<string, int> d; if (!pkg.TryGetValue(ext, out d)) pkg[ext] = d = new Dictionary<string, int>();
                int n; d.TryGetValue(key, out n); d[key] = n + 1;
            }
        }
        string pcVer = PcPackageVersion(Path.Combine(Sys, "R6Game.u")), pcMap = PcPackageVersion(Path.Combine(gameDir, @"maps\Oil_Refinery.rsm"));
        long total = files.Sum(f => (long)f.Size);
        sb.AppendLine("Analyse du disque Rainbow Six 3 (Xbox)");
        sb.AppendLine("Image : " + path);
        sb.AppendLine("Date  : " + DateTime.Now.ToString("d MMMM yyyy HH:mm", Fr));
        sb.AppendLine();
        sb.AppendLine(files.Count + " fichiers, " + (total / 1048576.0).ToString("0", Fr) + " Mo");
        sb.AppendLine();
        sb.AppendLine("PAR DOSSIER");
        foreach (var gq in files.GroupBy(f => f.Path.Contains("/") ? f.Path.Substring(0, f.Path.IndexOf('/')) : "(racine)").OrderByDescending(x => x.Sum(f => (long)f.Size)))
            sb.AppendLine(string.Format(Fr, "  {0,-28} {1,6} fichiers  {2,9:0.0} Mo", gq.Key, gq.Count(), gq.Sum(f => (long)f.Size) / 1048576.0));
        sb.AppendLine();
        sb.AppendLine("PAR TYPE");
        foreach (var gq in files.GroupBy(f => Path.GetExtension(f.Path).ToLowerInvariant()).OrderByDescending(x => x.Sum(f => (long)f.Size)))
            sb.AppendLine(string.Format(Fr, "  {0,-10} {1,6} fichiers  {2,9:0.0} Mo", gq.Key == "" ? "(aucun)" : gq.Key, gq.Count(), gq.Sum(f => (long)f.Size) / 1048576.0));
        sb.AppendLine();
        sb.AppendLine("PAQUETS UNREAL (en-têtes)");
        sb.AppendLine("  Jeu PC, pour comparer : R6Game.u = " + pcVer + " ; cartes .rsm = " + pcMap);
        foreach (var kv in pkg.OrderBy(k => k.Key))
            foreach (var v in kv.Value.OrderByDescending(x => x.Value))
                sb.AppendLine("  " + kv.Key.PadRight(6) + " " + v.Value.ToString().PadLeft(5) + " × " + v.Key);
        sb.AppendLine();
        sb.AppendLine("CE QUE ÇA VEUT DIRE");
        bool same = pkg.Values.SelectMany(d => d.Keys).Any(k => k == pcVer || k == pcMap);
        if (pkg.Count == 0) sb.AppendLine("  Aucun paquet Unreal reconnu par son extension : les données sont sans doute regroupées dans des archives propres à la console.");
        else if (same) sb.AppendLine("  Une partie des paquets a le même format que le jeu PC : des outils comme UE Explorer ou UModel ont une chance de les ouvrir.\n  Récupérer textures, sons et modèles est envisageable ; les cartes, elles, devront être refaites dans l'éditeur du SDK.");
        else if (notUnreal > 0) sb.AppendLine("  Les paquets n'ont pas l'en-tête Unreal standard : ils sont compressés ou dans un format console. Il faudra d'abord un outil pour les décompresser.");
        else sb.AppendLine("  Les paquets sont des paquets Unreal, mais d'une version différente du jeu PC : il faudra des outils qui connaissent cette version avant toute conversion.");
        sb.AppendLine();
        sb.AppendLine("LISTE COMPLÈTE");
        foreach (var f in files.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase))
            sb.AppendLine(string.Format(Fr, "  {0,12:N0}  {1}", f.Size, f.Path));
        return sb.ToString();
    }

    static string PcPackageVersion(string p)
    {
        try
        {
            var h = new byte[8];
            using (var fs = File.OpenRead(p)) ReadFull(fs, h);
            if (BitConverter.ToUInt32(h, 0) != 0x9E2A83C1) return "inconnu";
            return "version " + BitConverter.ToUInt16(h, 4) + ", licence " + BitConverter.ToUInt16(h, 6);
        }
        catch { return "inconnu"; }
    }

    static void ReadFull(Stream s, byte[] b)
    {
        int o = 0;
        while (o < b.Length) { int r = s.Read(b, o, b.Length - o); if (r <= 0) throw new EndOfStreamException(); o += r; }
    }

    // Repertoire XDVDFS : arbre binaire d'entrees (gauche, droite en mots de 4 octets)
    static void WalkXdvd(Stream fs, long bas, uint sector, uint size, string prefix, List<XFile> list, int depth)
    {
        if (size == 0 || size > 64 * 1048576 || depth > 32) return;
        var dir = new byte[size];
        fs.Position = bas + (long)sector * 2048; ReadFull(fs, dir);
        var stack = new Stack<int>(); var seen = new HashSet<int>(); stack.Push(0);
        while (stack.Count > 0)
        {
            int off = stack.Pop();
            if (off < 0 || off + 14 > dir.Length || !seen.Add(off)) continue;
            ushort l = BitConverter.ToUInt16(dir, off), r = BitConverter.ToUInt16(dir, off + 2);
            if (l == 0xFFFF && r == 0xFFFF) continue;
            uint st = BitConverter.ToUInt32(dir, off + 4), sz = BitConverter.ToUInt32(dir, off + 8);
            byte attr = dir[off + 12], nl = dir[off + 13];
            if (nl == 0 || off + 14 + nl > dir.Length) continue;
            string name = Encoding.ASCII.GetString(dir, off + 14, nl);
            if (l != 0) stack.Push(l * 4);
            if (r != 0) stack.Push(r * 4);
            if ((attr & 0x10) != 0) WalkXdvd(fs, bas, st, sz, prefix + name + "/", list, depth + 1);
            else list.Add(new XFile { Path = prefix + name, Size = sz, Sector = st });
        }
    }

    // ---------- Discord ----------
    void DiscordStart()
    {
        if (discord != null) { discord.Stop(); discord = null; }
        if (captureMode || !discordOn || !DiscordRpc.ValidId(discordId)) return;
        discord = new DiscordRpc(discordId);
        if (sessionStart != DateTime.MinValue) nextPresence = 0;
    }

    void DiscordAction()
    {
        string clip = "";
        try { if (Clipboard.ContainsText()) clip = Clipboard.GetText().Trim(); } catch { }
        if (DiscordRpc.ValidId(clip) && clip != discordId)
        {
            discordId = clip; discordOn = true; SaveSettings(); DiscordStart();
            SetStatus("Identifiant Discord enregistré : le statut s'affichera pendant tes parties.", 1); return;
        }
        if (!DiscordRpc.ValidId(discordId))
        {
            Alert("Identifiant Discord", "1. Sur discord.com/developers/applications, crée une application nommée « Rainbow Six 3 Gold ».\n" +
                "2. Dans Rich Presence > Art Assets, ajoute l'image discord-logo.png du dossier du lanceur, sous le nom « logo ».\n" +
                "3. Copie son « Application ID », reviens ici et appuie sur Entrée : le lanceur le lit dans le presse-papiers.");
            return;
        }
        discordOn = !discordOn; SaveSettings(); DiscordStart();
        SetStatus(discordOn ? "Statut Discord activé." : "Statut Discord désactivé.", 1);
    }

    void PresenceClear() { if (discord != null) discord.Clear(); }

    // Toutes les 10 s pendant une partie : mission lue dans le journal du jeu
    void UpdatePresence()
    {
        if (discord == null || sessionStart == DateTime.MinValue || time < nextPresence) return;
        nextPresence = time + 10;
        if (sessionXbox) { discord.SetActivity("Version Xbox", "Campagne Xbox (xemu)", sessionStart, "Rainbow Six 3 Gold"); return; }
        var map = CurrentMap();
        string state;
        if (map == null || map.Equals("Entry", StringComparison.OrdinalIgnoreCase)) state = "Dans les menus";
        else if (map.StartsWith("Training", StringComparison.OrdinalIgnoreCase)) state = "Entraînement";
        else state = "Mission : " + MissionName(map);
        discord.SetActivity("Raven Shield", state, sessionStart, "Rainbow Six 3 Gold");
    }

    string CurrentMap()
    {
        try
        {
            var p = Path.Combine(Sys, "ravenshield.log");
            if (!File.Exists(p)) return null;
            using (var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long n = Math.Min(fs.Length, 262144); fs.Position = fs.Length - n;
                var b = new byte[n]; ReadFull(fs, b);
                var ms = Regex.Matches(Encoding.Default.GetString(b), @"LoadMap: ([^\s?.]+)\.rsm", RegexOptions.IgnoreCase);
                return ms.Count > 0 ? ms[ms.Count - 1].Groups[1].Value : null;
            }
        }
        catch { return null; }
    }

    // ---------- Noms des missions (fichier de textes du jeu) ----------
    void LoadMissionNames()
    {
        missionNames.Clear();
        var p = Path.Combine(Sys, lang.Value == "frt" && File.Exists(Path.Combine(Sys, "R6Mission.frt")) ? "R6Mission.frt" : "R6Mission.int");
        if (!File.Exists(p)) return;
        try
        {
            string sec = null, menu = null, code = null;
            Action flush = () => { if (sec != null) missionNames[sec] = new[] { menu ?? sec.Replace('_', ' '), code ?? "" }; };
            foreach (var raw in File.ReadAllLines(p, Encoding.Unicode))
            {
                var l = raw.Trim();
                if (l.StartsWith("[") && l.EndsWith("]")) { flush(); sec = l.Substring(1, l.Length - 2); menu = code = null; continue; }
                if (l.StartsWith("ID_MENUNAME=")) menu = l.Substring(12);
                else if (l.StartsWith("ID_CODENAME=")) code = l.Substring(12);
            }
            flush();
        }
        catch { }
    }

    string MissionName(string map)
    {
        string[] n; return missionNames.TryGetValue(map, out n) ? n[0] : map.Replace('_', ' ');
    }

    // ---------- Campagne ----------
    // Sauvegarde .cmp : version, difficulte (1 a 3), nom de la campagne, missions terminees, campagne finie
    void ReadCampaign()
    {
        campMissions = -1; campDiff = 1; campDone = false;
        try
        {
            var ci = Path.Combine(gameDir, @"maps\RavenShieldCampaign.ini");
            campList = File.Exists(ci) ? File.ReadAllLines(ci).Where(l => l.TrimStart().StartsWith("missions=", StringComparison.OrdinalIgnoreCase)).Select(l => l.Split('=')[1].Trim()).ToArray() : new string[0];
            var dir = Path.Combine(gameDir, @"Save\campaigns");
            if (!Directory.Exists(dir)) return;
            foreach (var f in new DirectoryInfo(dir).GetFiles("*.cmp").OrderByDescending(x => x.LastWriteTime))
            {
                var b = File.ReadAllBytes(f.FullName);
                if (b.Length < 16) continue;
                int diff = BitConverter.ToInt32(b, 4), o = 8, len = CompactIndex(b, ref o);
                if (len <= 0 || len > 128 || o + len + 5 > b.Length) continue;
                var name = Encoding.ASCII.GetString(b, o, len).TrimEnd('\0'); o += len;
                if (!name.Equals("RavenShieldCampaign", StringComparison.OrdinalIgnoreCase)) continue;
                int m = BitConverter.ToInt32(b, o); bool done = b[o + 4] != 0;
                if (m < 0 || m > 64) continue;
                if (m > campMissions || (done && !campDone)) { campMissions = m; campDiff = Math.Max(1, Math.Min(3, diff)); campDone = done; }
            }
        }
        catch { }
    }

    static int CompactIndex(byte[] b, ref int o)
    {
        int v = 0, sh = 6; byte x = b[o++]; bool neg = (x & 0x80) != 0; v = x & 0x3F;
        if ((x & 0x40) != 0)
            for (int i = 0; i < 4 && o < b.Length; i++) { x = b[o++]; v |= (x & 0x7F) << sh; sh += 7; if ((x & 0x80) == 0) break; }
        return neg ? -v : v;
    }

    int CampTotal { get { return campList.Length > 0 ? campList.Length : 15; } }
    static string DiffName(int d) { return d >= 3 ? "Élite" : d == 2 ? "Vétéran" : "Recrue"; }

    string CampValue()
    {
        if (campDone || campMissions >= CampTotal) return "Campagne terminée";
        if (campMissions < 0) return "Pas encore commencée";
        return "Mission " + (campMissions + 1) + " sur " + CampTotal;
    }

    string NextOperation()
    {
        if (campMissions < 0 || campMissions >= campList.Length || campDone) return null;
        string[] n; if (!missionNames.TryGetValue(campList[campMissions], out n)) return campList[campMissions].Replace('_', ' ');
        return n[1] != "" ? n[1] + " (" + n[0] + ")" : n[0];
    }

    List<Ach> Achievements()
    {
        int m = Math.Max(0, campMissions); bool done = campDone || m >= CampTotal;
        double hours = (playSeconds + xboxSeconds) / 3600;
        int installed = modInstalled != null ? modInstalled.Options.Count : 0;
        return new List<Ach> {
            new Ach("Premier assaut", "Terminer la première mission de la campagne.", m, 1),
            new Ach("Mi-parcours", "Terminer 8 missions de la campagne.", m, 8),
            new Ach("Opération Raven Shield", "Terminer la campagne.", done ? CampTotal : m, CampTotal),
            new Ach("Vétéran", "Terminer une mission en Vétéran ou en Élite.", campDiff >= 2 ? m : 0, 1),
            new Ach("Élite", "Terminer une mission en Élite.", campDiff >= 3 ? m : 0, 1),
            new Ach("Légende", "Terminer toute la campagne en Élite.", campDiff >= 3 && done ? 1 : 0, 1),
            new Ach("En service", "Jouer 1 heure.", Math.Floor(hours * 60), 60, " min"),
            new Ach("Vieux briscard", "Jouer 10 heures.", Math.Floor(hours), 10, " h"),
            new Ach("Fidèle au poste", "Lancer 25 parties depuis le lanceur.", launches, 25),
            new Ach("Reporter de guerre", "Prendre 10 captures d'écran (F12).", shots.Count, 10),
            new Ach("Rétro", "Lancer la version Xbox.", xboxLaunches, 1),
            new Ach("Moddeur", "Installer un mod avec le lanceur.", installed, 1) };
    }

    // ---------- Mods ----------
    string ModStore { get { return Path.Combine(BaseDir, "mods"); } }
    static readonly HashSet<string> GameFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "Mods", "maps", "system", "textures", "StaticMeshes", "Sounds", "Animations", "Videos", "Save", "Help", "Music", "Karma", "Backgrounds" };

    void LoadMods()
    {
        string cur = modChoice.Value;
        modChoice.Options = new List<Opt>();
        try
        {
            var dir = Path.Combine(gameDir, "Mods");
            if (Directory.Exists(dir))
                foreach (var f in Directory.GetFiles(dir, "*.mod").OrderBy(x => x))
                {
                    var kw = Ini.Get(Ini.Load(f, Ansi), "Engine.R6Mod", "m_szKeyword") ?? Path.GetFileNameWithoutExtension(f);
                    if (modChoice.Options.Any(o => o.Value.Equals(kw, StringComparison.OrdinalIgnoreCase))) continue;
                    modChoice.Options.Add(new Opt(kw.Equals("RavenShield", StringComparison.OrdinalIgnoreCase) ? "Raven Shield (jeu de base)" : kw, kw));
                }
            if (modChoice.Options.Count == 0) modChoice.Options.Add(new Opt("Raven Shield (jeu de base)", "RavenShield"));
            if (cur == "")
            {
                var ini = Path.Combine(Sys, "RavenShield.ini");
                cur = File.Exists(ini) ? Ini.Get(Ini.Load(ini, Ansi), "Core.System", "CurrentMod") : null;
            }
        }
        catch { }
        modChoice.Index = -1; modChoice.Select(cur ?? "RavenShield");

        string sel = modInstalled.Value;
        modInstalled.Options = new List<Opt>();
        try
        {
            if (Directory.Exists(ModStore))
                foreach (var d in Directory.GetDirectories(ModStore).OrderBy(x => x))
                {
                    var list = Path.Combine(d, "files.txt"); if (!File.Exists(list)) continue;
                    int n = File.ReadAllLines(list).Count(l => l.Trim() != "");
                    modInstalled.Options.Add(new Opt(Path.GetFileName(d) + " (" + n + " fichiers)", Path.GetFileName(d)));
                }
        }
        catch { }
        modInstalled.Index = -1; modInstalled.Select(sel);
    }

    void InstallMod()
    {
        if (GameRunning()) { Alert("Jeu en cours", "Ferme le jeu avant d'installer un mod."); return; }
        string arc;
        using (var d = new OpenFileDialog { Title = "Archive du mod à installer", Filter = "Archives de mods (*.zip;*.7z;*.rar)|*.zip;*.7z;*.rar" })
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            arc = d.FileName;
        }
        var name = Regex.Replace(Path.GetFileNameWithoutExtension(arc), @"[^\w\-. ]", "_");
        if (File.Exists(Path.Combine(ModStore, name, "files.txt"))) { Alert("Déjà installé", "Un mod nommé « " + name + " » est déjà installé. Désinstalle-le d'abord."); return; }
        RunInstall(name, () => arc, null);
    }

    // Installation en arriere-plan : obtenir l'archive (fichier choisi ou telechargement), l'extraire, la copier dans le jeu
    volatile bool installBusy;
    void RunInstall(string name, Func<string> fetch, string tempToDelete)
    {
        if (installBusy) { SetStatus("Une installation est déjà en cours.", 0); return; }
        installBusy = true; SetStatus("Installation de « " + name + " »…", 0);
        new Thread(() =>
        {
            string err = null, warn = null; int n = 0;
            try { n = InstallArchive(fetch(), name, out warn); }
            catch (UnauthorizedAccessException) { err = "Impossible d'écrire dans le dossier du jeu. Relance le lanceur en tant qu'administrateur."; }
            catch (Exception ex) { err = ex.Message; }
            finally { if (tempToDelete != null) try { File.Delete(tempToDelete); } catch { } }
            try
            {
                BeginInvoke((Action)(() =>
                {
                    installBusy = false;
                    if (err != null) { Alert("Installation impossible", err); return; }
                    LoadMods(); modInstalled.Select(name);
                    SetStatus("« " + name + " » installé : " + n + " fichiers.", 1);
                    if (warn != null) Alert("« " + name + " » installé", warn);
                    Invalidate();
                }));
            }
            catch { installBusy = false; }
        }) { IsBackground = true }.Start();
    }

    // Extrait l'archive (zip, 7z ou rar, avec le tar de Windows) puis copie ses fichiers dans le jeu en gardant les originaux remplaces
    int InstallArchive(string arc, string name, out string warn)
    {
        warn = null;
        var tmp = Path.Combine(Path.GetTempPath(), "r6launcher_mod_" + Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(tmp);
        try
        {
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "tar.exe"), "-xf \"" + arc + "\" -C \"" + tmp + "\"")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
            using (var p = Process.Start(psi))
            {
                var e = p.StandardError.ReadToEnd(); p.WaitForExit();
                if (p.ExitCode != 0) throw new Exception("L'archive n'a pas pu être ouverte. " + e.Trim());
            }
            var files = Directory.GetFiles(tmp, "*", SearchOption.AllDirectories).Select(f => f.Substring(tmp.Length + 1).Replace('\\', '/')).ToList();
            var prefix = ModRoot(files);
            if (prefix == null) throw new Exception("L'archive ne contient pas les dossiers du jeu (Mods, maps, system, textures…). Lis ses instructions et installe-le à la main dans le dossier du jeu.");
            var root = Path.GetFullPath(gameDir).TrimEnd('\\') + "\\";
            var store = Path.Combine(ModStore, name); Directory.CreateDirectory(store);
            var done = new List<string>(); int replaced = 0;
            foreach (var f in files)
            {
                if (!f.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                var rel = f.Substring(prefix.Length).Replace('/', '\\');
                var dest = Path.GetFullPath(Path.Combine(root, rel));
                if (!dest.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue; // chemin hors du jeu : ignore
                if (File.Exists(dest))
                {
                    var bk = Path.Combine(store, "backup", rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(bk));
                    if (!File.Exists(bk)) File.Copy(dest, bk);
                    replaced++;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.Copy(Path.Combine(tmp, f.Replace('/', '\\')), dest, true);
                done.Add(rel);
            }
            File.WriteAllLines(Path.Combine(store, "files.txt"), done);
            if (replaced > 0) warn = replaced + " fichier(s) du jeu ont été remplacés ; les originaux sont gardés et reviennent si tu désinstalles.";
            return done.Count;
        }
        finally { try { Directory.Delete(tmp, true); } catch { } }
    }

    // ---------- Packs de cartes de la communaute (archive rvs.go2.rip) ----------
    class MapPack { public string Name, File, Info; public double Mo; }
    static readonly MapPack[] MapPacks = {
        new MapPack { Name = "OS Happydays", File = "OS_Happydays_MapPack.7z", Mo = 8.3, Info = "7 cartes (OS_Sunday à OS_Saturday), jouées sur les serveurs OpenRVS" },
        new MapPack { Name = "EUTF Cup", File = "EUTF cup pack.7z", Mo = 17.9, Info = "9 cartes coopératives de tournoi (2006), terroristes bien placés" },
        new MapPack { Name = "DrK Ubi", File = "DrK_UbiMapPack.7z", Mo = 20.6, Info = "9 cartes officielles retravaillées, fichiers corrigés" },
        new MapPack { Name = "Totu Coop", File = "totu-Coop-maps.7z", Mo = 30.0, Info = "4 grandes cartes coopératives" },
        new MapPack { Name = "Athena Sword (personnages)", File = "AS Maps with AS Characters.7z", Mo = 18.3, Info = "cartes Athena Sword avec leurs personnages" } };
    const string MapPackBase = "http://rvs.go2.rip/maps/download/1/";

    void InstallMapPack()
    {
        int i = mapPack.Index; if (i < 0) return;
        var mp = MapPacks[i];
        var name = "Cartes - " + mp.Name;
        if (GameRunning()) { Alert("Jeu en cours", "Ferme le jeu avant d'installer des cartes."); return; }
        if (File.Exists(Path.Combine(ModStore, name, "files.txt"))) { Alert("Déjà installé", "Ce pack est déjà installé. Tu peux le retirer avec « Désinstaller ce mod »."); return; }
        Confirm("Installer « " + mp.Name + " » ?",
            mp.Info + ".\n\nTéléchargement de " + mp.Mo.ToString("0.#", Fr) + " Mo depuis rvs.go2.rip, une archive de cartes de la communauté. " +
            "Les fichiers du jeu remplacés sont gardés pour pouvoir désinstaller.\n\nSur les serveurs en ligne, des cartes en double peuvent provoquer une erreur de version : les serveurs envoient eux-mêmes leurs cartes.",
            "Télécharger et installer", false, () =>
            {
                var tmp = Path.Combine(Path.GetTempPath(), "r6launcher_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".7z");
                RunInstall(name, () =>
                {
                    using (var w = new System.Net.WebClient())
                    {
                        w.Headers[System.Net.HttpRequestHeader.UserAgent] = "R6GoldLauncher";
                        w.DownloadFile(MapPackBase + Uri.EscapeDataString(mp.File), tmp);
                    }
                    return tmp;
                }, tmp);
            });
    }

    // Prefixe a retirer dans l'archive : "" si les dossiers du jeu sont a la racine, "X/" s'ils sont dans un dossier unique
    static string ModRoot(List<string> paths)
    {
        Func<string, string> first = p => p.Contains("/") ? p.Substring(0, p.IndexOf('/')) : "";
        if (paths.Any(p => GameFolders.Contains(first(p)))) return "";
        var tops = paths.Select(first).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (tops.Count == 1 && tops[0] != "")
        {
            var pre = tops[0] + "/";
            if (paths.Any(p => p.Length > pre.Length && GameFolders.Contains(first(p.Substring(pre.Length))))) return pre;
        }
        return null;
    }

    void UninstallMod()
    {
        var name = modInstalled.Value; if (name == "") return;
        if (GameRunning()) { Alert("Jeu en cours", "Ferme le jeu avant de désinstaller un mod."); return; }
        Confirm("Désinstaller « " + name + " » ?", "Ses fichiers sont retirés du jeu et ceux qu'il avait remplacés sont remis en place.", "Désinstaller", true, () =>
        {
            try
            {
                var store = Path.Combine(ModStore, name);
                foreach (var rel in File.ReadAllLines(Path.Combine(store, "files.txt")).Where(l => l.Trim() != ""))
                {
                    var dest = Path.Combine(gameDir, rel); var bk = Path.Combine(store, "backup", rel);
                    if (File.Exists(bk)) File.Copy(bk, dest, true);
                    else if (File.Exists(dest)) File.Delete(dest);
                }
                Directory.Delete(store, true);
                LoadMods();
                SetStatus("Mod « " + name + " » désinstallé.", 1);
            }
            catch (Exception ex) { Alert("Désinstallation incomplète", ex.Message); }
        });
    }

    // ---------- Complements (ReShade, DSOAL, OpenRVS) ----------
    class Addon { public string Name, Url; public string[] Files; public string Product; }
    static readonly Addon[] Addons = {
        new Addon { Name = "ReShade", Url = "https://reshade.me/", Files = new[] { "dxgi.dll" }, Product = "ReShade" },
        new Addon { Name = "DSOAL", Url = "https://github.com/kcat/dsoal/releases", Files = new[] { "dsound.dll", "dsoal-aldrv.dll" } },
        new Addon { Name = "OpenRVS", Url = "https://openrvs.org/", Files = new[] { "OpenRVS.u" } } };

    // 2 = actif, 1 = installe mais coupe (fichiers en .off), 0 = absent ; verifie au plus une fois par seconde
    readonly int[] addonVal = new int[3]; readonly double[] addonTime = { -10, -10, -10 };
    int AddonState(Addon a)
    {
        int i = Array.IndexOf(Addons, a);
        if (time - addonTime[i] < 1 && !captureMode) return addonVal[i];
        addonTime[i] = time; return addonVal[i] = AddonStateNow(a);
    }

    // OpenRVS s'active par R6ClassDefines.ini : on bascule entre la version du jeu et celle d'OpenRVS
    string ClassDefs { get { return Path.Combine(Sys, "R6ClassDefines.ini"); } }
    int AddonStateNow(Addon a)
    {
        if (a == Addons[2])
        {
            if (!File.Exists(Path.Combine(Sys, "OpenRVS.u"))) return 0;
            try { return File.ReadAllText(ClassDefs).Contains("OpenRVS.") ? 2 : 1; } catch { return 1; }
        }
        var main = Path.Combine(Sys, a.Files[a.Files.Length - 1]);
        if (File.Exists(main))
        {
            if (a.Product == null) return 2;
            try { var v = FileVersionInfo.GetVersionInfo(main); return (v.ProductName ?? "").IndexOf(a.Product, StringComparison.OrdinalIgnoreCase) >= 0 ? 2 : 0; } catch { return 0; }
        }
        return File.Exists(main + ".off") ? 1 : 0;
    }

    string AddonText(Addon a) { int s = AddonState(a); return s == 2 ? "Activé" : s == 1 ? "Désactivé" : "Non installé"; }

    void ToggleAddon(Addon a)
    {
        int s = AddonState(a);
        if (s == 0)
        {
            OpenUrl(a.Url);
            Alert(a.Name + " n'est pas installé", a == Addons[0]
                ? "Sa page de téléchargement s'ouvre. Pendant l'installation, choisis RavenShield.exe (dossier system) et l'API « DirectX 10/11/12 » : dgVoodoo2 passe le jeu en Direct3D 11. Le lanceur le détectera ensuite."
                : "Sa page de téléchargement s'ouvre. Copie dsound.dll et dsoal-aldrv.dll de l'archive dans le dossier system du jeu, puis coche EAX dans les options audio du jeu. Le lanceur le détectera ensuite.");
            return;
        }
        if (GameRunning()) { Alert("Jeu en cours", "Ferme le jeu d'abord."); return; }
        try
        {
            if (a == Addons[2])
            {
                var src = ClassDefs + (s == 2 ? ".avant-openrvs" : ".openrvs");
                if (!File.Exists(src)) { Alert("Fichier manquant", Path.GetFileName(src) + " est introuvable dans le dossier system."); return; }
                if (s == 2 && File.ReadAllText(ClassDefs).Contains("OpenRVS.")) File.Copy(ClassDefs, ClassDefs + ".openrvs", true);
                File.Copy(src, ClassDefs, true);
            }
            else foreach (var f in a.Files)
            {
                var p = Path.Combine(Sys, f);
                if (s == 2 && File.Exists(p)) { if (File.Exists(p + ".off")) File.Delete(p + ".off"); File.Move(p, p + ".off"); }
                else if (s == 1 && File.Exists(p + ".off") && !File.Exists(p)) File.Move(p + ".off", p);
            }
            addonTime[Array.IndexOf(Addons, a)] = -10;
            SetStatus(a.Name + (s == 2 ? " désactivé." : " activé."), 1);
        }
        catch (Exception ex) { Alert("Impossible", ex.Message); }
    }

    void OpenRvs()
    {
        if (AddonState(Addons[2]) > 0) { ToggleAddon(Addons[2]); return; }
        OpenUrl(Addons[2].Url);
        Alert("OpenRVS n'est pas installé", "Son site s'ouvre. Ferme le jeu et Steam, copie les fichiers du correctif dans le dossier system du jeu en suivant ses instructions, puis relance : le lanceur le détectera.");
    }

    // ---------- Captures ----------
    string ShotDir { get { return Path.Combine(gameDir, "ScreenShot"); } }
    static string ExportDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Raven Shield"); } }

    void LoadShots()
    {
        string cur = shotChoice.Value;
        try { shots = Directory.Exists(ShotDir) ? new DirectoryInfo(ShotDir).GetFiles("*.bmp").OrderByDescending(f => f.LastWriteTime).Select(f => f.FullName).ToList() : new List<string>(); }
        catch { shots = new List<string>(); }
        shotChoice.Options = shots.Select(p => new Opt(File.GetLastWriteTime(p).ToString("d MMM yyyy · HH:mm", Fr), p)).ToList();
        shotChoice.Index = -1; shotChoice.Select(cur);
        if (shotChoice.Index < 0 && shots.Count > 0) shotChoice.Index = 0;
    }

    void ExportShots(bool all)
    {
        var list = shots.ToList(); if (list.Count == 0) return;
        var dir = ExportDir;
        if (all) SetStatus("Export des captures en PNG…", 0);
        new Thread(() =>
        {
            int n = 0; string err = null;
            try
            {
                Directory.CreateDirectory(dir);
                foreach (var p in list)
                {
                    var dst = Path.Combine(dir, Path.GetFileNameWithoutExtension(p) + ".png");
                    if (File.Exists(dst)) continue;
                    using (var ms = new MemoryStream(File.ReadAllBytes(p))) using (var img = Image.FromStream(ms)) img.Save(dst, ImageFormat.Png);
                    n++;
                }
            }
            catch (Exception ex) { err = ex.Message; }
            try
            {
                BeginInvoke((Action)(() =>
                {
                    if (err != null) SetStatus("Export interrompu : " + err, 2);
                    else if (all || n > 0) SetStatus(n == 0 ? "Toutes les captures sont déjà exportées." : n + (n > 1 ? " captures exportées" : " capture exportée") + " dans Images\\Raven Shield.", 1);
                }));
            }
            catch { }
        }) { IsBackground = true, Name = "ExportShots" }.Start();
    }

    Bitmap shotBig; string shotBigPath;
    readonly Dictionary<string, Bitmap> thumbs = new Dictionary<string, Bitmap>();

    static Bitmap LoadScaled(string p, int maxW)
    {
        try
        {
            using (var ms = new MemoryStream(File.ReadAllBytes(p)))
            using (var src = Image.FromStream(ms))
            {
                int w = Math.Min(maxW, src.Width), h = Math.Max(1, src.Height * w / src.Width);
                var b = new Bitmap(w, h, PixelFormat.Format24bppRgb);
                using (var g = Graphics.FromImage(b)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(src, 0, 0, w, h); }
                return b;
            }
        }
        catch { return null; }
    }

    Bitmap ShotBig(string p)
    {
        if (p == shotBigPath) return shotBig;
        if (shotBig != null) shotBig.Dispose();
        shotBigPath = p; shotBig = LoadScaled(p, 1000);
        return shotBig;
    }

    Bitmap Thumb(string p)
    {
        Bitmap b; if (thumbs.TryGetValue(p, out b)) return b;
        if (thumbs.Count > 60) { foreach (var t in thumbs.Values) if (t != null) t.Dispose(); thumbs.Clear(); }
        b = LoadScaled(p, 240); thumbs[p] = b; return b;
    }

    // ---------- Steam ----------
    const string SteamAppId = "19830";
    static string SteamDir()
    {
        try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")) { var p = k == null ? null : k.GetValue("SteamPath") as string; if (p != null) return p.Replace('/', '\\'); } } catch { }
        return @"C:\Program Files (x86)\Steam";
    }
    static string LocalConfig()
    {
        try
        {
            var ud = Path.Combine(SteamDir(), "userdata");
            if (!Directory.Exists(ud)) return null;
            return Directory.GetDirectories(ud).Select(d => new FileInfo(Path.Combine(d, @"config\localconfig.vdf"))).Where(f => f.Exists).OrderByDescending(f => f.LastWriteTime).Select(f => f.FullName).FirstOrDefault();
        }
        catch { return null; }
    }
    static string SteamLaunchLine { get { return "\"" + Application.ExecutablePath + "\" %command%"; } }

    void RefreshSteamState()
    {
        var cfg = LocalConfig();
        if (cfg == null) { steamState = "Steam introuvable"; return; }
        string cur; int a, b, c;
        if (!FindLaunchOptions(File.ReadAllText(cfg), out cur, out a, out b, out c)) { steamState = "Jeu absent de Steam"; return; }
        steamState = cur != null && cur.IndexOf("R6GoldLauncher", StringComparison.OrdinalIgnoreCase) >= 0 ? "Configuré" : "Non configuré";
    }

    // Bloc du jeu dans localconfig.vdf : renvoie ses options de lancement et ou les ecrire
    static bool FindLaunchOptions(string text, out string value, out int insertAt, out int replStart, out int replEnd)
    {
        value = null; insertAt = replStart = replEnd = -1;
        var key = new Regex("\"" + SteamAppId + "\"\\s*\\{");
        foreach (Match m in key.Matches(text))
        {
            int depth = 1, i = m.Index + m.Length, start = i;
            bool inStr = false;
            for (; i < text.Length && depth > 0; i++)
            {
                char ch = text[i];
                if (inStr) { if (ch == '\\') i++; else if (ch == '"') inStr = false; continue; }
                if (ch == '"') inStr = true; else if (ch == '{') depth++; else if (ch == '}') depth--;
            }
            if (depth != 0) continue;
            int end = i - 1; // position de l'accolade fermante
            var block = text.Substring(start, end - start);
            if (!Regex.IsMatch(block, "\"(LastPlayed|Playtime|LaunchOptions)\"")) continue;
            var lo = new Regex("\"LaunchOptions\"\\s*\"((?:[^\"\\\\]|\\\\.)*)\"").Match(block);
            if (lo.Success)
            {
                value = Regex.Replace(lo.Groups[1].Value, "\\\\(.)", "$1");
                replStart = start + lo.Groups[1].Index; replEnd = replStart + lo.Groups[1].Length;
            }
            insertAt = end;
            return true;
        }
        return false;
    }

    void SetupSteam()
    {
        var cfg = LocalConfig();
        if (cfg == null) { Alert("Steam introuvable", "Le fichier de configuration de Steam est introuvable sur ce PC."); return; }
        if (Process.GetProcessesByName("steam").Length > 0)
        {
            try { Clipboard.SetText(SteamLaunchLine); } catch { }
            OpenUrl("steam://nav/games/details/" + SteamAppId);
            Alert("Steam est ouvert", "Steam réécrit sa configuration en se fermant : le lanceur ne peut pas la modifier pendant qu'il tourne.\n\n" +
                "La ligne est copiée : dans Steam, clic droit sur Rainbow Six 3 Gold > Propriétés > Général > Options de lancement, puis Ctrl+V. " +
                "Ou ferme Steam et appuie de nouveau sur Entrée ici.");
            return;
        }
        try
        {
            var text = File.ReadAllText(cfg);
            string cur; int ins, rs, re;
            if (!FindLaunchOptions(text, out cur, out ins, out rs, out re)) { Alert("Jeu absent", "Rainbow Six 3 Gold n'apparaît pas dans la configuration de ce compte Steam."); return; }
            var esc = SteamLaunchLine.Replace("\\", "\\\\").Replace("\"", "\\\"");
            if (rs >= 0) text = text.Substring(0, rs) + esc + text.Substring(re);
            else
            {
                int ls = text.LastIndexOf('\n', ins - 1) + 1;
                var indent = text.Substring(ls, ins - ls);
                var nl = text.Contains("\r\n") ? "\r\n" : "\n";
                text = text.Substring(0, ls) + indent + "\t\"LaunchOptions\"\t\t\"" + esc + "\"" + nl + text.Substring(ls);
            }
            var bk = cfg + ".avant-r6launcher";
            if (!File.Exists(bk)) File.Copy(cfg, bk);
            File.WriteAllText(cfg, text, new UTF8Encoding(false));
            RefreshSteamState();
            SetStatus("Steam configuré : son bouton Jouer ouvrira ce lanceur.", 1);
        }
        catch (Exception ex) { Alert("Configuration impossible", ex.Message); }
    }

    // ========== Dessin ==========
    void DrawCampaignCard(Graphics g)
    {
        var ach = Achievements();
        string sub = (campMissions < 0 ? "Campagne Raven Shield" : DiffName(campDiff)) + " · " + ach.Count(a => a.Got) + "/" + ach.Count + " succès";
        DrawCard(g, 2, G.Star, Pal.Blue, "CAMPAGNE", CampValue(), sub);
    }

    void SideXbox(Graphics g, RectangleF r)
    {
        CheckXemuFiles();
        DrawPanel(g, r, "CONSOLE XBOX");
        float y = r.Y + 58;
        bool xe = File.Exists(xemuPath), xi = File.Exists(xisoPath);
        var rows = new[] {
            new { Ok = xe ? 1 : 2, K = "xemu", V = xe ? "Trouvé" : "Introuvable" },
            new { Ok = xMcpx ? 1 : 0, K = "MCPX (boot ROM)", V = xMcpx ? "Configuré" : xToml ? "Manquant" : "À régler" },
            new { Ok = xBios ? 1 : 0, K = "BIOS (flash ROM)", V = xBios ? "Configuré" : xToml ? "Manquant" : "À régler" },
            new { Ok = xHdd ? 1 : 0, K = "Disque dur", V = xHdd ? "Configuré" : xToml ? "Manquant" : "À régler" },
            new { Ok = converting ? 0 : xi ? 1 : 2, K = "Image du jeu", V = converting ? "Conversion…" : xi ? "Prête" : "Absente" } };
        var fk = F(FUi, 14.5f); var fv = F(FUiSemi, 14.5f);
        foreach (var row in rows)
        {
            FillCircle(g, r.X + 30, y + 10, 4, row.Ok == 1 ? Pal.Success : row.Ok == 2 ? Pal.Error : Pal.Dim);
            DrawT(g, row.K, fk, Pal.Muted, r.X + 44, y);
            DrawT(g, row.V, fv, Pal.Text, r.Right - 26 - Measure(g, row.V, fv).Width, y);
            y += 31;
        }
        y += 6; Divider(g, r, y); y += 14;
        var fn = F(FUi, 13f);
        y += DrawWrap(g, "MCPX et BIOS viennent de ta propre console ; le disque dur est fourni par xemu. « Fichiers de la console » les inscrit dans xemu.", fn, Pal.Muted, new RectangleF(r.X + 26, y, r.Width - 52, 60)) + 14;
        DrawSpaced(g, "TEMPS DE JEU XBOX", F(FMono, 10.5f), Pal.Label, r.X + 26, y, 1.8f);
        DrawT(g, xboxSeconds < 60 ? "0 min" : Duration(xboxSeconds), F(FDisplaySemi, 32), Pal.Text, r.X + 24, y + 16);
    }

    void SideMods(Graphics g, RectangleF r)
    {
        DrawPanel(g, r, "MODS ET COMPLÉMENTS");
        float y = r.Y + 58;
        var fk = F(FUi, 14.5f); var fv = F(FUiSemi, 14.5f); var fl = F(FMono, 10.5f);
        DrawSpaced(g, "MODS DU JEU", fl, Pal.Label, r.X + 26, y, 1.8f); y += 22;
        foreach (var o in modChoice.Options.Take(4))
        {
            bool act = o.Value == modChoice.Value;
            FillCircle(g, r.X + 30, y + 10, 4, act ? Pal.Success : Pal.Dim);
            DrawT(g, Ellipsize(g, o.Label, fk, r.Width - 160), fk, Pal.Muted, r.X + 44, y);
            if (act) DrawT(g, "Au lancement", fv, Pal.Text, r.Right - 26 - Measure(g, "Au lancement", fv).Width, y);
            y += 29;
        }
        y += 4;
        DrawSpaced(g, "INSTALLÉS PAR LE LANCEUR", fl, Pal.Label, r.X + 26, y, 1.8f); y += 22;
        if (modInstalled.Options.Count == 0) { DrawT(g, "Aucun", fk, Pal.Dim, r.X + 44, y); y += 29; }
        foreach (var o in modInstalled.Options.Take(3)) { FillCircle(g, r.X + 30, y + 10, 4, Pal.Accent); DrawT(g, Ellipsize(g, o.Label, fk, r.Width - 70), fk, Pal.Muted, r.X + 44, y); y += 29; }
        y += 4; Divider(g, r, y); y += 16;
        for (int i = 0; i < Addons.Length; i++)
        {
            int s = AddonState(Addons[i]);
            string v = s == 2 ? "Activé" : s == 1 ? "Coupé" : "Absent";
            FillCircle(g, r.X + 30, y + 10, 4, s == 2 ? Pal.Success : s == 1 ? Pal.Accent : Pal.Dim);
            DrawT(g, Addons[i].Name, fk, Pal.Muted, r.X + 44, y);
            DrawT(g, v, fv, Pal.Text, r.Right - 26 - Measure(g, v, fv).Width, y);
            y += 29;
        }
    }

    void SideShots(Graphics g, RectangleF r)
    {
        DrawPanel(g, r, "CAPTURES D'ÉCRAN");
        var inner = new RectangleF(r.X + 26, r.Y + 52, r.Width - 52, 0);
        if (shots.Count == 0)
        {
            var ic = new RectangleF(r.X + (r.Width - 64) / 2, r.Y + 120, 64, 64);
            FillR(g, ic, 18, W(Pal.Accent, 0.12f)); Glyph(g, G.Camera, 26, Pal.Accent, ic);
            var t = "Appuie sur F12 en jeu pour prendre une capture : elle apparaîtra ici.";
            var fz = F(FUi, 14.5f);
            DrawWrap(g, t, fz, Pal.Soft, new RectangleF(r.X + 40, ic.Bottom + 22, r.Width - 80, 60));
            return;
        }
        int idx = Math.Max(0, shotChoice.Index);
        var big = ShotBig(shots[idx]);
        float ph = Math.Min(r.Height - 170, inner.Width * 9 / 16f);
        var pr = new RectangleF(inner.X, inner.Y, inner.Width, ph);
        FillR(g, pr, 12, Hex(0x0A0C0F));
        if (big != null)
        {
            float s = Math.Min(pr.Width / big.Width, pr.Height / big.Height);
            var ir = new RectangleF(pr.X + (pr.Width - big.Width * s) / 2, pr.Y + (pr.Height - big.Height * s) / 2, big.Width * s, big.Height * s);
            using (var clip = Round(pr, 12)) { var st = g.Save(); g.SetClip(clip, CombineMode.Intersect); g.DrawImage(big, ir); g.Restore(st); }
        }
        StrokeR(g, pr, 12, Hair, 1);
        float y = pr.Bottom + 14;
        var fv = F(FUiSemi, 15f); var fm = F(FUi, 13.5f);
        DrawT(g, shotChoice.Text, fv, Pal.Text, inner.X, y);
        var cnt = (idx + 1) + " / " + shots.Count;
        DrawT(g, cnt, fm, Pal.Muted, inner.Right - Measure(g, cnt, fm).Width, y + 1);
        y += 26;
        string info = "";
        try { var fi = new FileInfo(shots[idx]); info = Path.GetFileName(fi.Name) + " · " + (fi.Length / 1048576.0).ToString("0.0", Fr) + " Mo"; } catch { }
        DrawT(g, Ellipsize(g, info, fm, inner.Width), fm, Pal.Muted, inner.X, y);
        // bande de vignettes autour de la capture choisie
        int n = Math.Min(5, shots.Count), first = Math.Max(0, Math.Min(shots.Count - n, idx - 2));
        float gap = 8, tw = (inner.Width - gap * 4) / 5f, th = tw * 9 / 16f, ty = r.Bottom - 22 - th;
        for (int i = 0; i < n; i++)
        {
            var tr = new RectangleF(inner.X + i * (tw + gap), ty, tw, th);
            var tb = Thumb(shots[first + i]);
            FillR(g, tr, 7, Hex(0x0A0C0F));
            if (tb != null) using (var clip = Round(tr, 7)) { var st = g.Save(); g.SetClip(clip, CombineMode.Intersect); g.DrawImage(tb, tr); g.Restore(st); }
            if (first + i == idx) StrokeR(g, Inflate(tr, 2), 9, Pal.Accent, 2);
            else using (var b = new SolidBrush(A(Color.FromArgb(90, 7, 9, 12)))) using (var p = Round(tr, 7)) g.FillPath(b, p);
        }
    }

    // ---------- Fenetre des succes ----------
    RectangleF achRect;
    void DrawAchievements(Graphics g)
    {
        using (var b = new SolidBrush(Color.FromArgb(185, 3, 4, 6))) g.FillRectangle(b, 0, 0, LW, LH);
        var list = Achievements();
        float w = Math.Min(LW - 120, 900), h = 600;
        var r = new RectangleF((LW - w) / 2, (LH - h) / 2 - 10, w, h); achRect = r;
        for (int i = 1; i <= 6; i++) FillR(g, Inflate(r, i * 4), 24 + i * 4, Color.FromArgb(14, 0, 0, 0));
        FillR(g, r, 24, Hex(0x111418));
        StrokeR(g, r, 24, Color.FromArgb(26, 255, 255, 255), 1);
        float x = r.X + 40, y = r.Y + 34;
        DrawSpaced(g, "CAMPAGNE RAVEN SHIELD", F(FDisplaySemi, 14.5f), Pal.Accent, x + 2, y, 5.5f);
        DrawT(g, CampValue(), F(FDisplay, 40, FontStyle.Bold), Pal.Text, x - 2, y + 22);
        var next = NextOperation();
        string sub = campMissions < 0 ? "Lance une campagne dans le jeu : ta progression s'affichera ici." :
            "Difficulté " + DiffName(campDiff) + (next != null ? " · prochaine opération : " + next : "");
        DrawT(g, Ellipsize(g, sub, F(FUi, 15f), w - 80), F(FUi, 15f), Pal.Soft, x, y + 76);
        // barre des missions
        int total = CampTotal, doneN = Math.Max(0, Math.Min(total, campDone ? total : campMissions));
        float bw = w - 80, gap = 5, sw = (bw - gap * (total - 1)) / total, by = y + 110;
        for (int i = 0; i < total; i++)
        {
            var sr = new RectangleF(x + i * (sw + gap), by, sw, 8);
            if (i < doneN) using (var lg = new LinearGradientBrush(Inflate(sr, 1), A(Pal.AccentLight), A(Pal.AccentDeep), 0f)) using (var p = Round(sr, 4)) g.FillPath(lg, p);
            else FillR(g, sr, 4, i == doneN && campMissions >= 0 ? W(Pal.Accent, 0.35f) : Color.FromArgb(34, 255, 255, 255));
        }
        // succes : 2 colonnes
        float gy = by + 34, cw = (bw - 20) / 2, rh = 62;
        int got = list.Count(a => a.Got);
        DrawSpaced(g, "SUCCÈS  " + got + " / " + list.Count, F(FMono, 11f), Pal.Label, x, gy, 2.4f);
        gy += 26;
        for (int i = 0; i < list.Count; i++)
        {
            var a = list[i];
            var cr = new RectangleF(x + (i % 2) * (cw + 20), gy + (i / 2) * rh, cw, rh - 8);
            FillR(g, cr, 12, a.Got ? W(Pal.Accent, 0.09f) : Color.FromArgb(10, 255, 255, 255));
            if (a.Got) StrokeR(g, cr, 12, W(Pal.Accent, 0.28f), 1);
            var ic = new RectangleF(cr.X + 12, cr.Y + (cr.Height - 34) / 2, 34, 34);
            FillCircle(g, ic.X + 17, ic.Y + 17, 17, a.Got ? W(Pal.Accent, 0.2f) : Color.FromArgb(16, 255, 255, 255));
            Glyph(g, a.Got ? G.StarFill : G.Star, 15, a.Got ? Pal.AccentLight : Pal.Dim, ic);
            float tx = ic.Right + 12, maxW = cr.Right - 14 - tx;
            var ft = F(FUiSemi, 15f); var fd = F(FUi, 12.5f);
            string count = a.Got ? "" : a.Count;
            float cwid = count == "" ? 0 : Measure(g, count, fd).Width + 10;
            DrawT(g, Ellipsize(g, a.Title, ft, maxW - cwid), ft, a.Got ? Pal.Text : Pal.Soft, tx, cr.Y + 6);
            if (count != "") DrawT(g, count, fd, Pal.Muted, cr.Right - 14 - Measure(g, count, fd).Width, cr.Y + 8);
            DrawT(g, Ellipsize(g, a.Desc, fd, maxW), fd, Pal.Muted, tx, cr.Y + 27);
            if (!a.Got && a.Progress > 0)
            {
                var pb = new RectangleF(tx, cr.Bottom - 4, maxW, 2);
                FillR(g, pb, 1, Color.FromArgb(30, 255, 255, 255));
                FillR(g, new RectangleF(pb.X, pb.Y, Math.Max(2, pb.Width * a.Progress), 2), 1, W(Pal.Accent, 0.8f));
            }
        }
    }
}
