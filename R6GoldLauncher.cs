// Lanceur Rainbow Six 3 Gold : resolution, qualite, dgVoodoo2 (4K interne, antialiasing, filtrage), manette Xbox
// Ce fichier : reglages du jeu (lecture, application, restauration, lancement). L'interface est dans LauncherUi.cs.
// Compile : csc /target:winexe /codepage:65001 /win32icon:..\RavenShield.ico /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll
//           /out:R6GoldLauncher.exe R6GoldLauncher.cs LauncherUi.cs Features.cs Discord.cs PadMapper.cs Audio.cs Updates.cs
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class Ini
{
    public static List<string> Load(string path, Encoding enc) { return File.ReadAllLines(path, enc).ToList(); }
    public static void Save(string path, List<string> lines, Encoding enc) { File.WriteAllLines(path, lines, enc); }

    static int[] Section(List<string> l, string section)
    {
        int start = l.FindIndex(x => x.Trim().Equals("[" + section + "]", StringComparison.OrdinalIgnoreCase));
        if (start < 0) return null;
        int end = l.Count;
        for (int i = start + 1; i < l.Count; i++) if (l[i].TrimStart().StartsWith("[")) { end = i; break; }
        return new[] { start, end };
    }

    public static string Get(List<string> l, string section, string key)
    {
        var s = Section(l, section); if (s == null) return null;
        var re = new Regex("^\\s*" + Regex.Escape(key) + "\\s*=\\s*(.*)$", RegexOptions.IgnoreCase);
        for (int i = s[0] + 1; i < s[1]; i++) { var m = re.Match(l[i]); if (m.Success) return m.Groups[1].Value.Trim(); }
        return null;
    }

    public static void Set(List<string> l, string section, string key, string value)
    {
        var s = Section(l, section);
        if (s == null) { l.Add(""); l.Add("[" + section + "]"); l.Add(key + "=" + value); return; }
        var re = new Regex("^\\s*" + Regex.Escape(key) + "\\s*=", RegexOptions.IgnoreCase);
        for (int i = s[0] + 1; i < s[1]; i++) if (re.IsMatch(l[i])) { l[i] = key + "=" + value; return; }
        int ins = s[1];
        while (ins > s[0] + 1 && l[ins - 1].Trim() == "") ins--;
        l.Insert(ins, key + "=" + value);
    }
}

static class Display
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra; public int dmFields;
        public int dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels; public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }
    [DllImport("user32.dll", CharSet = CharSet.Ansi)] static extern bool EnumDisplaySettings(string dev, int mode, ref DEVMODE dm);

    public static List<Size> Modes()
    {
        var res = new List<Size>(); var dm = new DEVMODE(); dm.dmSize = (short)Marshal.SizeOf(dm);
        for (int i = 0; EnumDisplaySettings(null, i, ref dm); i++)
        {
            var s = new Size(dm.dmPelsWidth, dm.dmPelsHeight);
            if (s.Width >= 1024 && !res.Contains(s)) res.Add(s);
        }
        return res.OrderByDescending(x => x.Width * x.Height).ToList();
    }
    public static Size Current()
    {
        var dm = new DEVMODE(); dm.dmSize = (short)Marshal.SizeOf(dm);
        EnumDisplaySettings(null, -1, ref dm); return new Size(dm.dmPelsWidth, dm.dmPelsHeight);
    }
}

class Opt
{
    public string Label, Value;
    public Opt(string l, string v) { Label = l; Value = v; }
    public override string ToString() { return Label; }
}

// ---------- Modele des reglages (l'interface les dessine et les fait varier) ----------
abstract class Item
{
    public string Label, Hint, DisabledHint;
    public Func<bool> IsEnabled;
    public bool Enabled { get { return IsEnabled == null || IsEnabled(); } }
    public RectangleF Bounds, ZoneA, ZoneB;   // zones calculees au dessin (fleches, piste du curseur)
    public float Anim;                        // animation de l'interrupteur
}

class ChoiceItem : Item
{
    public List<Opt> Options = new List<Opt>();
    public int Index = -1;
    public Action Changed;
    public string Value { get { return Index >= 0 && Index < Options.Count ? Options[Index].Value : ""; } }
    public string Text { get { return Index >= 0 && Index < Options.Count ? Options[Index].Label : "-"; } }
    public void Select(string value)
    {
        for (int i = 0; i < Options.Count; i++)
            if (Options[i].Value.Equals(value ?? "", StringComparison.OrdinalIgnoreCase)) { Index = i; return; }
        if (Index < 0 && Options.Count > 0) Index = 0;
    }
    public void Step(int d)
    {
        if (Options.Count == 0) return;
        Index = ((Index < 0 ? 0 : Index) + d + Options.Count) % Options.Count;
        if (Changed != null) Changed();
    }
}

class ToggleItem : Item
{
    public bool Value;
    public Action Changed;
    public void Set(bool v) { if (v == Value) return; Value = v; if (Changed != null) Changed(); }
}

class SliderItem : Item
{
    public int Min, Max, Step = 1, Value;
    public string Suffix = "";
    public Action Changed;
    public void Set(int v)
    {
        v = Math.Max(Min, Math.Min(Max, v));
        if (v == Value) return;
        Value = v; if (Changed != null) Changed();
    }
}

class ActionItem : Item
{
    public Action Run;
    public Func<string> Detail;
    public bool Danger;
    public string Glyph;
}

partial class LauncherForm : Form
{
    const string DefaultGameDir = @"C:\Program Files (x86)\Steam\steamapps\common\Rainbow Six 3 Gold";
    static readonly Encoding Ansi = Encoding.Default;
    static readonly CultureInfo Fr = new CultureInfo("fr-FR");

    string gameDir;
    string Sys { get { return Path.Combine(gameDir, "system"); } }

    // Le moteur sonore cherche les banques de voix dans sounds\<Language> (sounds\frt en francais) ; le jeu Steam n'a que
    // sounds\int : sans ce dossier, aucune voix ne se charge (Clark, equipe, terroristes). On le cree comme jonction vers int.
    void EnsureVoiceFolder(string language)
    {
        try
        {
            string snd = Path.Combine(gameDir, "sounds"), target = Path.Combine(snd, "int"), link = Path.Combine(snd, language);
            if (Directory.Exists(link) || !Directory.Exists(target)) return;
            var psi = new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + target + "\"") { CreateNoWindow = true, UseShellExecute = false };
            using (var p = System.Diagnostics.Process.Start(psi)) p.WaitForExit(5000);
        }
        catch { }
    }
    string BackupDir { get { return Path.Combine(Sys, "_backup_mod4k"); } }
    string DgvSource { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "dgVoodoo"); } }
    string VfSource { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "vf"); } }
    string ProfilePath { get { return Path.Combine(gameDir, @"Save\Profiles\user.ini"); } }
    string SettingsPath { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "R6GoldLauncher.ini"); } }
    static readonly string[] IntroVideos = { "Logos.bik", "R6logo3a.bik", @"int\RS_Intro.bik" };

    // Reglages du jeu
    ChoiceItem preset, res, lang, scale, aa, filter, resample, fps, background;
    ToggleItem maxDetail, vsync, skipIntro, dgv, padOn, invert;
    SliderItem bright, sens;
    bool loading, dirty, dgvAvailable, langAvailable;

    // Statistiques et etat
    double playSeconds; int launches; DateTime lastPlayed = DateTime.MinValue;
    string status = ""; int statusKind;      // 0 info, 1 ok, 2 erreur
    PadMapper pad;

    void BuildModel()
    {
        Action custom = () => { if (!loading) { preset.Index = 3; dirty = true; } Invalidate(); };

        preset = new ChoiceItem { Label = "Préréglage",
            Hint = "Applique d'un coup un ensemble de réglages. Toute modification passe ensuite en « Personnalisé »." };
        preset.Options.AddRange(new[] { new Opt("Qualité maximale", "max"), new Opt("Équilibré", "eq"), new Opt("Jeu d'origine", "orig"), new Opt("Personnalisé", "perso") });
        preset.Changed = () => { if (!loading) { ApplyPreset(preset.Index); dirty = true; } Invalidate(); };

        res = new ChoiceItem { Label = "Taille de l'interface", Changed = custom,
            Hint = "Le jeu dessine ses menus en pixels : plus sa résolution est basse, plus l'interface est grande. dgVoodoo2 recalcule ensuite la 3D en 4K, l'image reste nette." };
        lang = new ChoiceItem { Label = "Langue des textes", Changed = custom, IsEnabled = () => langAvailable,
            Hint = "Les textes français (.frt) sont copiés dans le jeu ; ce qui manque reste en anglais.",
            DisabledHint = "Dossier « vf » introuvable à côté du lanceur : seuls les textes anglais sont disponibles." };
        lang.Options.AddRange(new[] { new Opt("Français", "frt"), new Opt("Anglais (d'origine)", "int") });
        maxDetail = new ToggleItem { Label = "Détails au maximum", Value = true, Changed = custom,
            Hint = "Textures, éclairage, ombres et détails des personnages au niveau le plus haut." };
        vsync = new ToggleItem { Label = "Synchronisation verticale", Value = true, Changed = custom,
            Hint = "Recommandé : le moteur de 2003 supporte mal les images par seconde très élevées." };
        skipIntro = new ToggleItem { Label = "Passer les vidéos d'intro", Value = true, Changed = custom,
            Hint = "Les vidéos d'intro font planter le jeu au démarrage avec les pilotes récents." };

        dgv = new ToggleItem { Label = "Activer dgVoodoo2", Value = true, Changed = custom, IsEnabled = () => dgvAvailable,
            Hint = "Fait passer le Direct3D 8 du jeu par Direct3D 11 : 3D en 4K, anticrénelage et filtrage modernes.",
            DisabledHint = "Dossier « dgVoodoo » introuvable à côté du lanceur : le jeu tourne avec son rendu d'origine." };
        Func<bool> dgvOn = () => dgvAvailable && dgv.Value;
        const string dgvOff = "Active dgVoodoo2 pour régler cette option.";
        scale = new ChoiceItem { Label = "Résolution de rendu 3D", Changed = custom, IsEnabled = dgvOn, DisabledHint = dgvOff,
            Hint = "La 3D est calculée à cette taille puis réduite vers ton écran : c'est ce qui rend l'image nette." };
        scale.Options.AddRange(new[] { new Opt("Identique au jeu", "unforced"), new Opt("4K (recommandé)", "4k"), new Opt("8K (très lourd)", "8k") });
        aa = new ChoiceItem { Label = "Anticrénelage (MSAA)", Changed = custom, IsEnabled = dgvOn, DisabledHint = dgvOff,
            Hint = "Lisse les bords des objets. 8x est le plus joli, 4x le plus léger." };
        aa.Options.AddRange(new[] { new Opt("Désactivé", "off"), new Opt("2x", "2x"), new Opt("4x", "4x"), new Opt("8x", "8x") });
        filter = new ChoiceItem { Label = "Filtrage des textures", Changed = custom, IsEnabled = dgvOn, DisabledHint = dgvOff,
            Hint = "Netteté des textures vues de biais (sols, murs). Anisotrope 16x est le plus net." };
        filter.Options.AddRange(new[] { new Opt("Choix du jeu", "appdriven"), new Opt("Trilinéaire", "trilinear"), new Opt("Anisotrope 4x", "4"), new Opt("Anisotrope 8x", "8"), new Opt("Anisotrope 16x", "16") });
        resample = new ChoiceItem { Label = "Réduction vers l'écran", Changed = custom, IsEnabled = dgvOn, DisabledHint = dgvOff,
            Hint = "Méthode pour ramener l'image 4K à la taille de ton écran. Lanczos-3 est la plus nette." };
        resample.Options.AddRange(new[] { new Opt("Bilinéaire", "bilinear"), new Opt("Bicubique", "bicubic"), new Opt("Lanczos-3", "lanczos-3") });
        fps = new ChoiceItem { Label = "Limite d'images/s", Changed = custom, IsEnabled = dgvOn, DisabledHint = dgvOff,
            Hint = "Plafonne les images par seconde. Avec la synchronisation verticale, « Aucune » suffit en général." };
        fps.Options.AddRange(new[] { new Opt("Aucune", "0"), new Opt("60", "60"), new Opt("120", "120"), new Opt("144", "144"), new Opt("165", "165"), new Opt("240", "240") });
        bright = new SliderItem { Label = "Luminosité", Min = 80, Max = 160, Step = 5, Value = 100, Suffix = " %", Changed = custom, IsEnabled = dgvOn, DisabledHint = dgvOff,
            Hint = "Luminosité appliquée par dgVoodoo2 (100 % = image d'origine)." };

        padOn = new ToggleItem { Label = "Jouer à la manette", Value = true, Changed = () => { SaveSettings(); Invalidate(); },
            Hint = "Le lanceur traduit la manette Xbox en clavier et souris pendant la partie. Garde-le ouvert (il se réduit tout seul)." };
        invert = new ToggleItem { Label = "Inverser haut/bas", Changed = () => { SaveSettings(); Invalidate(); }, IsEnabled = () => padOn.Value,
            Hint = "Inverse l'axe vertical du stick droit.", DisabledHint = "Active la manette pour régler cette option." };
        sens = new SliderItem { Label = "Sensibilité de visée", Min = 1, Max = 20, Value = 9, Changed = () => { SaveSettings(); Invalidate(); }, IsEnabled = () => padOn.Value,
            Hint = "Vitesse de rotation au stick droit.", DisabledHint = "Active la manette pour régler cette option." };

        background = new ChoiceItem { Label = "Image d'accueil",
            Hint = "Image de fond tirée des écrans de chargement du jeu. « Aléatoire » en change à chaque ouverture.",
            Changed = () => { SaveSettings(); LoadArtAsync(); } };
        background.Options.Add(new Opt("Aléatoire", "auto"));
        foreach (var a in Arts) background.Options.Add(new Opt(a.Name, a.File));
        background.Index = 0;
        BuildFeatures();
    }

    static int Even(double v) { return ((int)Math.Round(v / 2)) * 2; }
    static List<Opt> UiSizes()
    {
        var n = Display.Current();
        return new List<Opt> {
            new Opt("Normale (" + n.Width + " x " + n.Height + ")", n.Width + "x" + n.Height),
            new Opt("Grande x1,5 (" + Even(n.Width / 1.5) + " x " + Even(n.Height / 1.5) + ")", Even(n.Width / 1.5) + "x" + Even(n.Height / 1.5)),
            new Opt("Très grande x2 (" + Even(n.Width / 2.0) + " x " + Even(n.Height / 2.0) + ")", Even(n.Width / 2.0) + "x" + Even(n.Height / 2.0)),
        };
    }
    Size GameSize()
    {
        var r = res.Value.Split('x'); int w, h;
        return r.Length == 2 && int.TryParse(r[0], out w) && int.TryParse(r[1], out h) ? new Size(w, h) : new Size(1920, 1080);
    }
    bool DgvActive { get { return dgvAvailable && dgv.Value; } }
    // multiplicateur dgVoodoo pour atteindre la cible (4K = 3840 de large)
    int Mult()
    {
        var sc = scale.Value; if (!DgvActive || sc == "unforced") return 1;
        int target = sc == "8k" ? 7680 : 3840;
        return Math.Max(1, (int)Math.Ceiling(target / (double)GameSize().Width - 0.01));
    }

    void ApplyPreset(int p)
    {
        if (p == 3) return; // Personnalise : on garde les reglages tels quels
        loading = true;
        var sizes = UiSizes();
        res.Select(sizes[1].Value); // interface agrandie x1,5 par defaut
        maxDetail.Value = true; vsync.Value = true;
        if (p == 0) { dgv.Value = true; scale.Select("4k"); aa.Select("8x"); filter.Select("16"); resample.Select("lanczos-3"); fps.Select("0"); }
        if (p == 1) { dgv.Value = true; scale.Select("4k"); aa.Select("4x"); filter.Select("16"); resample.Select("bicubic"); fps.Select("0"); }
        if (p == 2) { dgv.Value = false; res.Select(sizes[0].Value); lang.Select("int"); }
        if (!dgvAvailable) dgv.Value = false;
        loading = false;
    }

    void SetStatus(string msg, int kind = 0) { status = msg; statusKind = kind; Invalidate(); }

    // ---------- Etat ----------
    string FindGameDir()
    {
        var parent = Directory.GetParent(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'));
        if (parent != null && File.Exists(Path.Combine(parent.FullName, @"system\RavenShield.exe"))) return parent.FullName;
        if (File.Exists(Path.Combine(DefaultGameDir, @"system\RavenShield.exe"))) return DefaultGameDir;
        foreach (var root in new[] { @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall" })
        {
            using (var k = Registry.LocalMachine.OpenSubKey(root))
            {
                if (k == null) continue;
                foreach (var n in k.GetSubKeyNames())
                    using (var sk = k.OpenSubKey(n))
                    {
                        var name = sk.GetValue("DisplayName") as string; var loc = sk.GetValue("InstallLocation") as string;
                        if (name != null && loc != null && name.IndexOf("Rainbow Six 3", StringComparison.OrdinalIgnoreCase) >= 0 && File.Exists(Path.Combine(loc, @"system\RavenShield.exe"))) return loc;
                    }
            }
        }
        return DefaultGameDir;
    }

    void ChooseDir()
    {
        using (var d = new FolderBrowserDialog { Description = "Dossier de Rainbow Six 3 Gold (celui qui contient « system »)", SelectedPath = gameDir })
            if (d.ShowDialog(this) == DialogResult.OK)
            {
                if (!File.Exists(Path.Combine(d.SelectedPath, @"system\RavenShield.exe"))) { Alert("Dossier incorrect", "RavenShield.exe est introuvable dans ce dossier."); return; }
                gameDir = d.SelectedPath; LoadState(); LoadArtAsync();
            }
    }

    void LoadState()
    {
        loading = true;
        var iniPath = Path.Combine(Sys, "RavenShield.ini");
        var native = Display.Current();
        string r = native.Width + "x" + native.Height;
        langAvailable = Directory.Exists(VfSource);
        dgvAvailable = Directory.Exists(DgvSource);
        res.Options = UiSizes(); res.Index = -1;
        if (File.Exists(iniPath))
        {
            var ini = Ini.Load(iniPath, Ansi);
            var x = Ini.Get(ini, "WinDrv.WindowsClient", "FullscreenViewportX"); var y = Ini.Get(ini, "WinDrv.WindowsClient", "FullscreenViewportY");
            if (x != null && y != null) r = x + "x" + y;
            vsync.Value = !"False".Equals(Ini.Get(ini, "D3DDrv.D3DRenderDevice", "UseVSync"), StringComparison.OrdinalIgnoreCase);
            var l = Ini.Get(ini, "Engine.Engine", "Language");
            lang.Select(langAvailable && l != "int" ? "frt" : (l ?? "int"));
        }
        if (!langAvailable) lang.Select("int");
        if (File.Exists(ProfilePath))
        {   // la resolution reellement utilisee par le jeu
            var u = Ini.Load(ProfilePath, Ansi);
            var x = Ini.Get(u, "Engine.R6GameOptions", "R6ScreenSizeX"); var y = Ini.Get(u, "Engine.R6GameOptions", "R6ScreenSizeY");
            if (x != null && y != null) r = x + "x" + y;
        }
        skipIntro.Value = true; // recommande : les intros font planter le jeu au demarrage
        if (!res.Options.Any(o => o.Value == r)) { var p = r.Split('x'); if (p.Length == 2) res.Options.Insert(0, new Opt(p[0] + " x " + p[1] + " (actuelle)", r)); }
        res.Select(r);

        var confPath = Path.Combine(Sys, "dgVoodoo.conf");
        bool dgvOn = File.Exists(Path.Combine(Sys, "D3D8.dll")) && File.Exists(confPath);
        bool firstRun = !dgvOn;
        if (dgvOn)
        {
            var c = Ini.Load(confPath, Encoding.ASCII);
            var rs = (Ini.Get(c, "DirectX", "Resolution") ?? "unforced").Trim().ToLowerInvariant();
            int m;
            if (rs.EndsWith("x") && int.TryParse(rs.TrimEnd('x'), out m) && m > 1) scale.Select(m * GameSize().Width >= 7000 ? "8k" : "4k");
            else scale.Select("unforced");
            aa.Select(Ini.Get(c, "DirectX", "Antialiasing"));
            filter.Select(Ini.Get(c, "DirectX", "Filtering"));
            resample.Select(Ini.Get(c, "GeneralExt", "Resampling"));
            fps.Select(Ini.Get(c, "GeneralExt", "FPSLimit"));
            int b; if (int.TryParse(Ini.Get(c, "General", "Brightness"), out b)) bright.Value = Math.Max(bright.Min, Math.Min(bright.Max, b));
        }
        foreach (var ci in new[] { scale, aa, filter, resample, fps }) if (ci.Index < 0) ci.Index = 0;
        loading = false;
        if (firstRun) { preset.Index = 0; ApplyPreset(0); dirty = true; }
        else { preset.Index = 3; dgv.Value = true; dirty = false; }
        if (!dgvAvailable) dgv.Value = false;
        loading = true; LoadFeatureState(); loading = false;
        if (File.Exists(iniPath)) SetStatus(firstRun ? "Premier lancement : le préréglage « Qualité maximale » sera appliqué." : "Prêt.", firstRun ? 0 : 1);
        else SetStatus("Jeu introuvable : choisis son dossier dans l'onglet Système.", 2);
    }

    bool GameRunning() { return Process.GetProcessesByName("RavenShield").Length > 0; }

    void Backup()
    {
        Directory.CreateDirectory(BackupDir);
        foreach (var f in new[] { "RavenShield.ini", "User.ini", "D3D8.dll", "dgVoodoo.conf" })
        {
            var src = Path.Combine(Sys, f); var dst = Path.Combine(BackupDir, f);
            if (f == "D3D8.dll" || f == "dgVoodoo.conf")
            {   // ne sauvegarder ces deux-la que s'ils existaient avant nous
                if (File.Exists(src) && !File.Exists(Path.Combine(BackupDir, ".dgv_installed")) && !File.Exists(dst)) File.Copy(src, dst);
                continue;
            }
            if (File.Exists(src) && !File.Exists(dst)) File.Copy(src, dst);
        }
        var profBk = Path.Combine(BackupDir, "Profiles_user.ini");
        if (File.Exists(ProfilePath) && !File.Exists(profBk)) File.Copy(ProfilePath, profBk);
    }

    bool Apply()
    {
        try
        {
            if (GameRunning()) { Alert("Jeu en cours", "Ferme le jeu avant d'appliquer les réglages."); return false; }
            var iniPath = Path.Combine(Sys, "RavenShield.ini");
            if (!File.Exists(iniPath)) { Alert("Jeu introuvable", "RavenShield.ini est introuvable. Choisis le dossier du jeu dans l'onglet Système."); return false; }
            Backup();

            var gs = GameSize(); int w = gs.Width, h = gs.Height;
            var ini = Ini.Load(iniPath, Ansi);
            Ini.Set(ini, "WinDrv.WindowsClient", "FullscreenViewportX", w.ToString());
            Ini.Set(ini, "WinDrv.WindowsClient", "FullscreenViewportY", h.ToString());
            Ini.Set(ini, "WinDrv.WindowsClient", "WindowedViewportX", (w / 2).ToString());
            Ini.Set(ini, "WinDrv.WindowsClient", "WindowedViewportY", (h / 2).ToString());
            Ini.Set(ini, "WinDrv.WindowsClient", "StartupFullscreen", "True");
            Ini.Set(ini, "WinDrv.WindowsClient", "UseJoystick", "False"); // la manette passe par le traducteur du lanceur, pas en double
            // Langue : le jeu lit les fichiers .frt (francais) et retombe sur l'anglais pour ce qui manque
            bool fr = lang.Value == "frt" && langAvailable;
            if (fr) foreach (var f in Directory.GetFiles(VfSource, "*.frt")) File.Copy(f, Path.Combine(Sys, Path.GetFileName(f)), true);
            Ini.Set(ini, "Engine.Engine", "Language", fr ? "frt" : "int");
            if (fr) EnsureVoiceFolder("frt");
            Ini.Set(ini, "D3DDrv.D3DRenderDevice", "UseVSync", vsync.Value ? "True" : "False");
            if (maxDetail.Value)
            {
                Ini.Set(ini, "WinDrv.WindowsClient", "TextureMinLOD", "0");
                Ini.Set(ini, "WinDrv.WindowsClient", "TextureMaxLOD", "12");
                Ini.Set(ini, "WinDrv.WindowsClient", "MinDesiredFrameRate", "0");
                Ini.Set(ini, "Engine.GameEngine", "CacheSizeMegs", "256");
                // UseTripleBuffering=True fait planter le demarrage (Assertion RenDev) : toujours False
                foreach (var kv in new[] { "HighDetailActors=True", "UsePrecaching=True", "UseTrilinear=True", "UseCubemaps=True", "UseHardwareTL=True",
                                           "UseHardwareVS=True", "UseCompressedLightmaps=False", "DetailTextures=True", "LevelOfAnisotropy=16", "UseTripleBuffering=False" })
                { var p = kv.Split('='); Ini.Set(ini, "D3DDrv.D3DRenderDevice", p[0], p[1]); }
            }
            else Ini.Set(ini, "D3DDrv.D3DRenderDevice", "UseTripleBuffering", "False");
            ApplyFeatures(ini, null);
            Ini.Save(iniPath, ini, Ansi);

            // Profil du joueur : c'est la que le jeu lit vraiment la resolution et les details
            var prof = ProfilePath;
            bool profOk = File.Exists(prof);
            if (profOk)
            {
                var u = Ini.Load(prof, Ansi);
                const string sec = "Engine.R6GameOptions";
                Ini.Set(u, sec, "R6ScreenSizeX", w.ToString());
                Ini.Set(u, sec, "R6ScreenSizeY", h.ToString());
                if (maxDetail.Value)
                {
                    foreach (var k in new[] { "TextureDetail", "LightmapDetail", "RainbowsDetail", "HostagesDetail", "TerrosDetail" }) Ini.Set(u, sec, k, "eGL_High");
                    foreach (var k in new[] { "RainbowsShadowLevel", "HostagesShadowLevel", "TerrosShadowLevel", "DecalsDetail" }) Ini.Set(u, sec, k, "eEL_High");
                    Ini.Set(u, sec, "AnimatedGeometry", "True");
                }
                ApplyFeatures(null, u);
                Ini.Save(prof, u, Ansi);
            }

            // Videos d'intro : elles font planter le jeu au demarrage avec les pilotes recents
            var vb = Path.Combine(BackupDir, "videos");
            foreach (var v in IntroVideos)
            {
                var live = Path.Combine(gameDir, "Videos", v); var saved = Path.Combine(vb, Path.GetFileName(v));
                if (skipIntro.Value) { if (File.Exists(live)) { Directory.CreateDirectory(vb); if (File.Exists(saved)) File.Delete(live); else File.Move(live, saved); } }
                else if (File.Exists(saved) && !File.Exists(live)) File.Move(saved, live);
            }

            var d3d8 = Path.Combine(Sys, "D3D8.dll"); var conf = Path.Combine(Sys, "dgVoodoo.conf");
            var marker = Path.Combine(BackupDir, ".dgv_installed");
            if (DgvActive)
            {
                File.Copy(Path.Combine(DgvSource, "D3D8.dll"), d3d8, true);
                var c = Ini.Load(Path.Combine(DgvSource, "dgVoodoo.conf"), Encoding.ASCII);
                Ini.Set(c, "General", "OutputAPI", "bestavailable");
                Ini.Set(c, "General", "ScalingMode", "stretched_ar");
                // Fenetre sans bordure a la taille de l'ecran (dgVoodoo force le mode fenetre, l'image est mise a l'echelle dedans) :
                // en plein ecran exclusif, la touche Windows ou Alt+Tab fait planter D3D8.dll ; en plein ecran simule ("fake"),
                // Windows redimensionne la fenetre au retour et le jeu enchaine les changements de resolution jusqu'au plantage.
                Ini.Set(c, "General", "FullScreenMode", "false");
                Ini.Set(c, "GeneralExt", "WindowedAttributes", "borderless,fullscreensize");
                Ini.Set(c, "GeneralExt", "FullscreenAttributes", "");
                Ini.Set(c, "General", "Brightness", bright.Value.ToString());
                Ini.Set(c, "GeneralExt", "Resampling", resample.Value);
                Ini.Set(c, "GeneralExt", "FPSLimit", fps.Value);
                Ini.Set(c, "GeneralExt", "WatermarkDisplayDuration", "0");
                Ini.Set(c, "DirectX", "VideoCard", "internal3D");
                Ini.Set(c, "DirectX", "VRAM", "1024");
                int mult = Mult();
                Ini.Set(c, "DirectX", "Resolution", mult > 1 ? mult + "x" : "unforced");
                Ini.Set(c, "DirectXExt", "ExtraEnumeratedResolutions", string.Join(",", UiSizes().Select(o => o.Value)));
                Ini.Set(c, "DirectX", "Antialiasing", aa.Value);
                Ini.Set(c, "DirectX", "Filtering", filter.Value);
                Ini.Set(c, "DirectX", "ForceVerticalSync", vsync.Value ? "true" : "false");
                Ini.Set(c, "DirectX", "dgVoodooWatermark", "false");
                Ini.Save(conf, c, Encoding.ASCII);
                File.WriteAllText(marker, "dgVoodoo2 installe par le lanceur");
            }
            else RemoveDgv();

            dirty = false;
            if (profOk) SetStatus("Réglages appliqués à " + DateTime.Now.ToString("HH:mm") + ". Sauvegarde d'origine dans system\\_backup_mod4k.", 1);
            else SetStatus("Appliqué. Lance le jeu une fois puis réapplique : le profil joueur n'existe pas encore.", 0);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            Alert("Accès refusé", "Impossible d'écrire dans le dossier du jeu. Relance le lanceur en tant qu'administrateur."); return false;
        }
        catch (Exception ex) { Alert("Erreur", ex.Message); return false; }
    }

    void RemoveDgv()
    {
        var marker = Path.Combine(BackupDir, ".dgv_installed");
        if (!File.Exists(marker)) return;
        foreach (var f in new[] { "D3D8.dll", "dgVoodoo.conf" })
        {
            var p = Path.Combine(Sys, f); var b = Path.Combine(BackupDir, f);
            if (File.Exists(b)) File.Copy(b, p, true); else if (File.Exists(p)) File.Delete(p);
        }
        File.Delete(marker);
    }

    void Restore()
    {
        if (GameRunning()) { Alert("Jeu en cours", "Ferme le jeu d'abord."); return; }
        if (!Directory.Exists(BackupDir)) { Alert("Rien à restaurer", "Aucune sauvegarde trouvée : le jeu est déjà d'origine."); return; }
        Confirm("Restaurer le jeu d'origine ?", "Tous les réglages d'origine du jeu sont remis en place et dgVoodoo2 est retiré.", "Restaurer", true, DoRestore);
    }

    void DoRestore()
    {
        try
        {
            RemoveDgv();
            foreach (var f in new[] { "RavenShield.ini", "User.ini" })
            { var b = Path.Combine(BackupDir, f); if (File.Exists(b)) File.Copy(b, Path.Combine(Sys, f), true); }
            var profBk = Path.Combine(BackupDir, "Profiles_user.ini");
            if (File.Exists(profBk)) File.Copy(profBk, ProfilePath, true);
            var vb = Path.Combine(BackupDir, "videos");
            foreach (var v in IntroVideos)
            {
                var live = Path.Combine(gameDir, "Videos", v); var saved = Path.Combine(vb, Path.GetFileName(v));
                if (File.Exists(saved) && !File.Exists(live)) File.Move(saved, live);
            }
            LoadState();
            loading = true; preset.Index = 2; dgv.Value = false; loading = false; dirty = false;
            SetStatus("Jeu remis à l'origine.", 1);
        }
        catch (Exception ex) { Alert("Erreur", ex.Message); }
    }

    // Journal de lancement (diagnostic du "double clic sur Jouer") : R6GoldLauncher\launch.log
    static void LaunchLog(string s)
    {
        try { File.AppendAllText(Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "launch.log"), DateTime.Now.ToString("HH:mm:ss.fff") + "  " + s + "\r\n"); } catch { }
    }

    void Play()
    {
        var running = Process.GetProcessesByName("RavenShield");
        LaunchLog("Jouer : RavenShield deja ouverts = " + string.Join(",", running.Select(p => p.Id.ToString()).ToArray()) + " ; SteamAppId=" + Environment.GetEnvironmentVariable("SteamAppId"));
        if (running.Length > 0)
        {
            // un jeu qui a plante reste parfois ouvert sans fenetre : on le signale au lieu de ne rien faire
            bool ghost = running.All(p => { try { return p.MainWindowHandle == IntPtr.Zero || !p.Responding; } catch { return false; } });
            if (ghost) { foreach (var p in running) { try { p.Kill(); p.WaitForExit(3000); } catch { } } LaunchLog("  ancien jeu sans fenetre ferme"); }
            else { SetStatus("Le jeu est déjà lancé.", 0); LaunchLog("  refuse : jeu deja lance"); return; }
        }
        bool ok = Apply(); LaunchLog("  Apply = " + ok);
        if (ok) Launch();
    }

    void Launch()
    {
        SaveSettings();
        var exe = Path.Combine(Sys, "RavenShield.exe");
        Process proc;
        // RavenShield.exe a une DRM Steam : sans SteamAppId il se ferme et redemande a Steam de le lancer,
        // et Steam rouvre ce lanceur (il fallait cliquer deux fois sur Jouer).
        try
        {
            var psi = new ProcessStartInfo(exe) { WorkingDirectory = Sys, UseShellExecute = false };
            psi.EnvironmentVariables["SteamAppId"] = "19830";
            psi.EnvironmentVariables["SteamGameId"] = "19830";
            proc = Process.Start(psi);
            LaunchLog("  lance pid=" + (proc != null ? proc.Id.ToString() : "?"));
            var watch = proc;
            new Thread(() => { Thread.Sleep(6000); LaunchLog("  apres 6 s : pid " + (watch != null ? watch.Id.ToString() : "?") + " termine=" + (watch != null && watch.HasExited) + " ; RavenShield ouverts = " + string.Join(",", Process.GetProcessesByName("RavenShield").Select(p => p.Id.ToString()).ToArray()) + " ; lanceurs = " + Process.GetProcessesByName("R6GoldLauncher").Length); }) { IsBackground = true }.Start();
        }
        catch (Exception ex) { Alert("Lancement impossible", ex.Message); return; }
        if (padOn.Value)
        {
            if (pad != null) pad.Stop();
            pad = new PadMapper(ProfilePath) { Sensitivity = sens.Value, InvertY = invert.Value };
            pad.Start(msg => { try { BeginInvoke((Action)(() => SetStatus(msg))); } catch { } });
        }
        lastPlayed = DateTime.Now; launches++;
        sessionStart = DateTime.Now; sessionXbox = false; nextPresence = 0;
        SaveSettings();
        SetStatus("Partie en cours…", 0);
        WatchGame(proc);
        restoreState = WindowState == FormWindowState.Minimized ? FormWindowState.Normal : WindowState;
        WindowState = FormWindowState.Minimized;
    }

    // Temps de jeu : on attend la fin du jeu, puis le lanceur revient au premier plan
    FormWindowState restoreState = FormWindowState.Normal;
    void WatchGame(Process p)
    {
        var start = DateTime.Now;
        new Thread(() =>
        {
            try { if (p != null) p.WaitForExit(); } catch { }
            Thread.Sleep(1500);
            while (Process.GetProcessesByName("RavenShield").Length > 0) Thread.Sleep(2000);
            var secs = (DateTime.Now - start).TotalSeconds;
            try { BeginInvoke((Action)(() => GameEnded(secs))); } catch { }
        }) { IsBackground = true, Name = "WatchGame" }.Start();
    }

    void GameEnded(double secs)
    {
        playSeconds += secs; sessionStart = DateTime.MinValue; PresenceClear(); SaveSettings();
        if (WindowState == FormWindowState.Minimized) WindowState = restoreState;
        Activate();
        SetStatus("Partie terminée : " + Duration(secs) + ".", 1);
        ReadCampaign(); LoadShots();
        if (shotAuto.Value && shots.Count > 0) ExportShots(false);
    }

    static string Duration(double secs)
    {
        if (secs < 60) return (int)secs + " s";
        if (secs < 3600) return (int)(secs / 60) + " min";
        return (secs / 3600).ToString("0.0", Fr) + " h";
    }

    // ---------- Reglages du lanceur ----------
    void LoadSettings()
    {
        if (!File.Exists(SettingsPath)) { xemuPath = FindXemu(); return; }
        try
        {
            var s = Ini.Load(SettingsPath, Encoding.UTF8);
            padOn.Value = Ini.Get(s, "Manette", "Active") != "0";
            invert.Value = Ini.Get(s, "Manette", "InverserY") == "1";
            int v; if (int.TryParse(Ini.Get(s, "Manette", "Sensibilite"), out v)) sens.Value = Math.Max(1, Math.Min(20, v));
            background.Select(Ini.Get(s, "Interface", "Fond") ?? "auto");
            startFull = Ini.Get(s, "Interface", "PleinEcran") != "0";
            var fb = (Ini.Get(s, "Interface", "Fenetre") ?? "").Split(',');
            int fx, fy, fw, fh;
            if (fb.Length == 4 && int.TryParse(fb[0], out fx) && int.TryParse(fb[1], out fy) && int.TryParse(fb[2], out fw) && int.TryParse(fb[3], out fh))
                savedBounds = new Rectangle(fx, fy, fw, fh);
            double d; if (double.TryParse(Ini.Get(s, "Stats", "TempsJeu"), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) playSeconds = d;
            if (int.TryParse(Ini.Get(s, "Stats", "Lancements"), out v)) launches = v;
            DateTime t; if (DateTime.TryParseExact(Ini.Get(s, "Stats", "DernierePartie") ?? "", "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) lastPlayed = t;
            xemuPath = Ini.Get(s, "Xbox", "Emulateur") ?? "";
            xisoPath = Ini.Get(s, "Xbox", "Image") ?? "";
            xemuFull.Value = Ini.Get(s, "Xbox", "PleinEcran") != "0";
            if (int.TryParse(Ini.Get(s, "Xbox", "Lancements"), out v)) xboxLaunches = v;
            if (double.TryParse(Ini.Get(s, "Xbox", "TempsJeu"), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) xboxSeconds = d;
            discordOn = Ini.Get(s, "Discord", "Actif") != "0";
            discordId = Ini.Get(s, "Discord", "ApplicationId") ?? "";
            shotAuto.Value = Ini.Get(s, "Captures", "ExportAuto") != "0";
            uiSounds.Value = Ini.Get(s, "Audio", "Sons") != "0";
            musicLevel.Select(Ini.Get(s, "Audio", "Musique") ?? "250");
            musicTrack.Select(Ini.Get(s, "Audio", "Morceau") ?? "menu.wav");
            dsoalBuild = Ini.Get(s, "Complements", "DSOAL") ?? "";
            openrvsVersion = Ini.Get(s, "Complements", "OpenRVS") ?? "";
        }
        catch { }
        finally { if (!File.Exists(xemuPath)) xemuPath = FindXemu(); }
    }

    void SaveSettings()
    {
        if (captureMode) return;
        try
        {
            var wb = windowBounds;
            File.WriteAllLines(SettingsPath, new[] {
                "[Manette]", "Active=" + (padOn.Value ? "1" : "0"), "InverserY=" + (invert.Value ? "1" : "0"), "Sensibilite=" + sens.Value, "",
                "[Interface]", "Fond=" + background.Value, "PleinEcran=" + (fullscreen ? "1" : "0"),
                "Fenetre=" + (wb.Width > 0 ? wb.X + "," + wb.Y + "," + wb.Width + "," + wb.Height : ""), "",
                "[Stats]", "TempsJeu=" + ((int)playSeconds).ToString(CultureInfo.InvariantCulture), "Lancements=" + launches,
                "DernierePartie=" + (lastPlayed == DateTime.MinValue ? "" : lastPlayed.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)), "",
                "[Xbox]", "Emulateur=" + xemuPath, "Image=" + xisoPath, "PleinEcran=" + (xemuFull.Value ? "1" : "0"),
                "Lancements=" + xboxLaunches, "TempsJeu=" + ((int)xboxSeconds).ToString(CultureInfo.InvariantCulture), "",
                "[Discord]", "Actif=" + (discordOn ? "1" : "0"), "ApplicationId=" + discordId, "",
                "[Captures]", "ExportAuto=" + (shotAuto.Value ? "1" : "0"), "",
                "[Audio]", "Sons=" + (uiSounds.Value ? "1" : "0"), "Musique=" + musicLevel.Value, "Morceau=" + musicTrack.Value, "",
                "[Complements]", "DSOAL=" + dsoalBuild, "OpenRVS=" + openrvsVersion }, Encoding.UTF8);
        }
        catch { }
    }

    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    [STAThread]
    static void Main(string[] args)
    {
        try { SetProcessDPIAware(); } catch { }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if (args.Length >= 2 && args[0] == "--capture") { RunCapture(args[1]); return; }
        if (args.Length >= 3 && args[0] == "--analyse-xiso")
        {   // test : detection et analyse d'une image Xbox sans interface
            using (var f = new LauncherForm(true))
                File.WriteAllText(args[2], "base=" + XisoBase(args[1]) + "\r\n" + f.BuildXisoReport(args[1]), Encoding.UTF8);
            return;
        }
        LaunchLog("demarrage du lanceur, arguments : " + string.Join(" ", args) + " ; SteamAppId=" + Environment.GetEnvironmentVariable("SteamAppId"));
        // Jouer depuis le lanceur : la DRM Steam de RavenShield.exe demande a Steam de relancer le jeu, et Steam
        // rouvre ce lanceur avec le chemin du jeu en argument. Si un lanceur est deja ouvert, on lance directement
        // le jeu (avec l'environnement Steam recu) et on s'arrete, sans seconde interface.
        if (args.Length >= 1 && args[0].EndsWith("ravenshield.exe", StringComparison.OrdinalIgnoreCase) && File.Exists(args[0]))
        {
            int me = Process.GetCurrentProcess().Id;
            if (Process.GetProcessesByName("R6GoldLauncher").Any(p => p.Id != me))
            {
                try
                {
                    var psi = new ProcessStartInfo(args[0], string.Join(" ", args.Skip(1).Select(a => a.Contains(" ") ? "\"" + a + "\"" : a).ToArray()))
                    { WorkingDirectory = Path.GetDirectoryName(args[0]), UseShellExecute = false };
                    var g = Process.Start(psi);
                    LaunchLog("  relance Steam : jeu lance directement, pid=" + (g != null ? g.Id.ToString() : "?"));
                }
                catch (Exception ex) { LaunchLog("  relance Steam : echec " + ex.Message); }
                return;
            }
        }
        Application.Run(new LauncherForm(false));
    }
}
