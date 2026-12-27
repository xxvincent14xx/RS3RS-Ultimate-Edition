// Interface du lanceur : dessin personnalise facon console (onglets, navigation clavier/souris/manette,
// fond tire des ecrans de chargement du jeu). Toute la logique des reglages est dans R6GoldLauncher.cs.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

static class Pal
{
    public static readonly Color
        Bg = Hex(0x07090C), Card = Hex(0x0F1216), Raised = Hex(0x1B1F26), Track = Hex(0x2A3038),
        Text = Hex(0xEEF0F3), Soft = Hex(0xC6CBD3), Muted = Hex(0x9AA1AC), Label = Hex(0x858C97), Dim = Hex(0x6B727D),
        Accent = Hex(0xE8A93A), AccentLight = Hex(0xFFCB6B), AccentDeep = Hex(0xC4831C), OnAccent = Hex(0x1C1203), Cream = Hex(0xF1ECE4),
        Success = Hex(0x5BC489), Error = Hex(0xF07B6B), Blue = Hex(0x6AA6F2), Yellow = Hex(0xE8C547), Ink = Hex(0x15171B);
    public static Color Hex(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }
}

// Icones de la police Segoe Fluent Icons (ou Segoe MDL2 Assets)
static class G
{
    public const string Play = "\uE768", Power = "\uE7E8", Monitor = "\uE7F4", Game = "\uE7FC", Settings = "\uE713", Folder = "\uE8B7",
        Open = "\uE8A7", Save = "\uE74E", Undo = "\uE7A7", Clock = "\uE823", Info = "\uE946", Left = "\uE76B", Right = "\uE76C",
        Min = "\uE921", Close = "\uE8BB", Warn = "\uE7BA", Down = "\uE74B", Menu = "\uE700", Full = "\uE740", Window = "\uE73F", Screen = "\uE7F8",
        Disc = "\uE958", Search = "\uE721", Download = "\uE896", Delete = "\uE74D", Volume = "\uE767", Globe = "\uE774", Effects = "\uE790",
        Picture = "\uE8B9", Link = "\uE71B", Chat = "\uE8BD", Star = "\uE734", StarFill = "\uE735", Camera = "\uE722";
}

class Art
{
    public string Name, File; public bool Right;
    public Art(string n, string f, bool r) { Name = n; File = f; Right = r; }
}

class Page
{
    public string Tab, Kicker, Title, Desc;
    public List<Item> Items = new List<Item>();
    public int Focus, Side;
}

class Dlg
{
    public string Title, Text; public string[] Buttons; public int Focus; public bool Danger; public Action OnYes;
    public RectangleF[] Rects = new RectangleF[0];
}

static class Tga
{
    // Charge une zone (en fractions de l'image) d'un .tga non compresse 24 ou 32 bits ; l'alpha est ignore.
    public static Bitmap LoadCrop(string path, RectangleF frac)
    {
        var b = File.ReadAllBytes(path);
        if (b.Length < 18 || b[2] != 2) return null;
        int w = BitConverter.ToUInt16(b, 12), h = BitConverter.ToUInt16(b, 14), bpp = b[16] / 8;
        if (bpp != 3 && bpp != 4) return null;
        bool topDown = (b[17] & 0x20) != 0;
        int off = 18 + b[0], stride = w * bpp;
        if (off + (long)stride * h > b.Length) return null;
        var crop = Rectangle.Intersect(new Rectangle((int)(frac.X * w), (int)(frac.Y * h), (int)(frac.Width * w), (int)(frac.Height * h)), new Rectangle(0, 0, w, h));
        if (crop.Width < 16 || crop.Height < 16) return null;
        var bmp = new Bitmap(crop.Width, crop.Height, PixelFormat.Format24bppRgb);
        var data = bmp.LockBits(new Rectangle(0, 0, crop.Width, crop.Height), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
        var row = new byte[crop.Width * 3];
        long sum = 0, n = 0;
        for (int y = 0; y < crop.Height; y++)
        {
            int sy = crop.Y + y; if (!topDown) sy = h - 1 - sy;
            int src = off + sy * stride + crop.X * bpp;
            for (int x = 0, d = 0; x < crop.Width; x++, d += 3, src += bpp) { row[d] = b[src]; row[d + 1] = b[src + 1]; row[d + 2] = b[src + 2]; }
            if ((y & 15) == 0) for (int d = 0; d + 2 < row.Length; d += 48) { sum += row[d] + row[d + 1] + row[d + 2]; n += 3; }
            Marshal.Copy(row, 0, new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride), row.Length);
        }
        bmp.UnlockBits(data);
        // certaines cartes du jeu sont stockees noires dans ce format : on les ecarte
        if (n == 0 || sum / (double)n < 10) { bmp.Dispose(); return null; }
        return bmp;
    }
}

partial class LauncherForm
{
    const float H = 760f;                     // hauteur logique : tout est dessine dans ce repere puis mis a l'echelle
    const string FDisplay = "Bahnschrift,Segoe UI Black", FDisplaySemi = "Bahnschrift SemiBold,Segoe UI Semibold",
        FUi = "Segoe UI Variable Text,Segoe UI", FUiSemi = "Segoe UI Variable Text Semibold,Segoe UI Semibold",
        FMono = "Cascadia Mono,Consolas", FIcon = "Segoe Fluent Icons,Segoe MDL2 Assets";

    // Ecrans de chargement du jeu utilises en fond (cote de la bande sans la vignette de carte)
    static readonly Art[] Arts = {
        new Art("Aéroport de nuit", "Airport_night", true), new Art("Garage", "Garage", true), new Art("Île à l'aube", "Island_Dawn", false),
        new Art("Raffinerie", "Oil_Refinery", false), new Art("Sommets enneigés", "Peaks", false), new Art("Chantier naval", "Shipyard", false),
        new Art("Entrepôt", "Warehouse", true), new Art("Abattoir", "MeatPacking", true) };
    static readonly RectangleF CropLeft = new RectangleF(30 / 2560f, 330 / 1920f, 1020 / 2560f, 1054 / 1920f);
    static readonly RectangleF CropRight = new RectangleF(1500 / 2560f, 330 / 1920f, 1020 / 2560f, 1054 / 1920f);

    List<Page> pages;
    int page, homeRow, homeCol;
    float S = 1, LW = 1280, LH = 760, yOff, fade = 1;
    // Fenetre : plein ecran (par defaut) ou fenetre redimensionnable dont la taille est retenue
    bool fullscreen, sizing, startFull = true;
    Rectangle windowBounds, savedBounds;
    float dpiScale = 1;
    ChoiceItem winMode;
    RectangleF rFull;
    Bitmap art, bgCache; bool bgValid, firstFrame = true; float artFade = 1; int artGen;
    RectangleF tabPill, focusRect; bool tabPillInit, focusSnap = true;
    float pageT = 1, pageDir = 1, dim;
    double time, lastT;
    bool usingPad, padConnected, wasActive, captureMode;
    int padIdx = -1; double nextProbe; ushort prevBtn;
    readonly double[] repeat = new double[4]; readonly bool[] dirHeld = new bool[4];
    Point lastMouse; string hover; SliderItem drag;
    Dlg dialog;
    System.Windows.Forms.Timer timer; readonly Stopwatch clock = new Stopwatch();
    RectangleF[] tabRects = new RectangleF[0];
    RectangleF rClose, rMin, rPlay, rQuit; readonly RectangleF[] rCards = new RectangleF[3];
    string keyPrev = "Q";
    double stateCheck = -10; bool stExe, stProfile, stDgv, stBackup;

    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);

    public LauncherForm(bool capture)
    {
        captureMode = capture;
        Text = "Rainbow Six 3 Gold - Lanceur";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        BackColor = Pal.Bg;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        // taille de fenetre par defaut : 1280 x 760 a l'echelle de l'ecran, centree
        using (var g = Graphics.FromHwnd(IntPtr.Zero)) dpiScale = g.DpiX / 96f;
        var wa = Screen.PrimaryScreen.WorkingArea;
        float s = Math.Min(dpiScale, Math.Min(wa.Width * 0.94f / 1280f, wa.Height * 0.94f / H));
        int w = (int)(1280 * s), h = (int)(H * s);
        windowBounds = new Rectangle(wa.X + (wa.Width - w) / 2, wa.Y + (wa.Height - h) / 2, w, h);
        MinimumSize = new Size((int)(900 * dpiScale), (int)(540 * dpiScale));

        try { var ln = InputLanguage.CurrentInputLanguage.LayoutName; if (ln.StartsWith("Fran") || ln.StartsWith("Belg")) keyPrev = "A"; } catch { }

        gameDir = FindGameDir();
        BuildModel();
        LoadSettings();
        var sb = savedBounds;
        if (sb.Width >= MinimumSize.Width && sb.Height >= MinimumSize.Height && Screen.AllScreens.Any(sc => sc.WorkingArea.IntersectsWith(sb)))
            windowBounds = sb; // taille et position retenues de la derniere fois
        Bounds = windowBounds;
        LoadState();
        BuildPages();
        if (!capture)
        {
            timer = new System.Windows.Forms.Timer { Interval = 15 };
            timer.Tick += OnTick;
        }
    }

    void BuildPages()
    {
        winMode = new ChoiceItem { Label = "Affichage du lanceur",
            Hint = "Plein écran comme une console, ou fenêtre redimensionnable par ses bords. F11 ou double-clic en haut pour basculer." };
        winMode.Options.AddRange(new[] { new Opt("Plein écran", "full"), new Opt("Fenêtre", "window") });
        winMode.Index = startFull ? 0 : 1;
        winMode.Changed = () => { SetFull(winMode.Index == 0); SaveSettings(); };

        pages = new List<Page> {
            new Page { Tab = "Accueil" },
            new Page { Tab = "Graphismes", Kicker = "RÉGLAGES DU JEU", Title = "Graphismes", Side = 1,
                Desc = "Taille de l'interface, langue et niveau de détail. Tout est écrit dans le jeu au moment de lancer la partie." },
            new Page { Tab = "dgVoodoo2", Kicker = "RENDU MODERNE", Title = "dgVoodoo2", Side = 1,
                Desc = "Le jeu de 2003 passe par Direct3D 11 : la 3D est calculée en 4K puis réduite vers ton écran, avec anticrénelage et filtrage." },
            new Page { Tab = "Manette", Kicker = "MANETTE XBOX", Title = "Manette", Side = 2,
                Desc = "Le moteur du jeu ne connaît pas les manettes modernes : le lanceur traduit chaque bouton en touche de tes raccourcis." },
            new Page { Tab = "Mods", Kicker = "MODS ET COMPLÉMENTS", Title = "Mods", Side = 5,
                Desc = "Le mod chargé au lancement, l'installation d'archives de mods et les compléments de la communauté (son 3D, multijoueur)." },
            new Page { Tab = "Captures", Kicker = "CAPTURES D'ÉCRAN", Title = "Captures", Side = 6,
                Desc = "Les captures prises avec F12 pendant la partie, et leur export en PNG dans tes images." },
            new Page { Tab = "Xbox", Kicker = "VERSION XBOX", Title = "Campagne Xbox", Side = 4,
                Desc = "La version Xbox de Rainbow Six 3 a sa propre campagne. Le lanceur la démarre dans l'émulateur xemu, depuis ton image du disque." },
            new Page { Tab = "Système", Kicker = "LANCEUR", Title = "Système", Side = 3,
                Desc = "Dossier du jeu, affichage du lanceur, Steam et Discord, application des réglages et retour aux fichiers d'origine." },
        };
        pages[1].Items.AddRange(new Item[] { preset, res, lang, fov, maxDetail, vsync, skipIntro });
        pages[2].Items.AddRange(new Item[] { dgv, scale, aa, filter, resample, fps, bright, reshadeItem });
        pages[3].Items.AddRange(new Item[] { padOn, invert, sens });
        pages[4].Items.AddRange(new Item[] { modChoice, modAdd, mapPack, mapPackGo, modInstalled, modDel, soundItem, rvsItem, modFolder });
        pages[5].Items.AddRange(new Item[] { shotChoice, shotOpen, shotExport, shotAuto, shotFolder });
        pages[6].Items.AddRange(new Item[] { xemuItem, xemuFiles, xisoItem, xboxPlay, xemuFull, xboxScan, xemuGet });
        pages[7].Items.AddRange(new Item[] {
            new ActionItem { Label = "Dossier du jeu", Glyph = G.Folder, Detail = () => gameDir, Run = ChooseDir,
                Hint = "Le dossier qui contient « system\\RavenShield.exe ». Entrée pour en choisir un autre." },
            background,
            winMode,
            uiSounds,
            musicLevel,
            musicTrack,
            steamItem,
            discordItem,
            updItem,
            new ActionItem { Label = "Appliquer les réglages", Glyph = G.Save, Run = () => Apply(),
                Hint = "Écrit les réglages dans le jeu sans le lancer. Une sauvegarde d'origine est faite au premier passage." },
            new ActionItem { Label = "Restaurer le jeu d'origine", Glyph = G.Undo, Danger = true, Run = Restore,
                Hint = "Remet les fichiers d'origine du jeu (réglages, profil, vidéos d'intro) et retire dgVoodoo2." },
        });
    }

    const int PageMods = 4, PageShots = 5, PageXbox = 6, PageSystem = 7;

    // ---------- Fenetre ----------
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ClassStyle |= 0x20000; cp.Style |= 0x20000; return cp; } // ombre + reduction depuis la barre des taches
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try { int v = 2; DwmSetWindowAttribute(Handle, 33, ref v, 4); } catch { } // coins arrondis Windows 11
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        if (startFull && !captureMode) SetFull(true); // avant l'affichage : pas de clignotement
    }

    // Plein ecran : la fenetre sans bord couvre tout l'ecran ou elle se trouve (barre des taches comprise)
    void SetFull(bool on)
    {
        if (winMode != null) winMode.Index = on ? 0 : 1;
        if (captureMode) { fullscreen = on; return; }
        if (on == fullscreen) return;
        if (WindowState != FormWindowState.Normal) WindowState = FormWindowState.Normal;
        if (on)
        {
            windowBounds = Bounds; fullscreen = true;
            Bounds = Screen.FromRectangle(windowBounds).Bounds;
        }
        else { fullscreen = false; Bounds = windowBounds; }
        try { int v = on ? 1 : 2; DwmSetWindowAttribute(Handle, 33, ref v, 4); } catch { } // coins droits en plein ecran
        bgValid = false; Invalidate();
    }

    // memorise la taille de la fenetre (hors plein ecran et hors reduction)
    void TrackWindow() { if (!fullscreen && WindowState == FormWindowState.Normal && IsHandleCreated) windowBounds = Bounds; }
    protected override void OnResizeEnd(EventArgs e) { base.OnResizeEnd(e); TrackWindow(); }
    protected override void OnLocationChanged(EventArgs e) { base.OnLocationChanged(e); TrackWindow(); }
    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); TrackWindow(); }

    // Fenetre sans bord mais redimensionnable : les bords et les coins renvoient les zones de redimensionnement
    protected override void WndProc(ref Message m)
    {
        const int WM_NCHITTEST = 0x84, WM_ENTERSIZEMOVE = 0x231, WM_EXITSIZEMOVE = 0x232;
        if (m.Msg == WM_NCHITTEST && !fullscreen && WindowState == FormWindowState.Normal)
        {
            base.WndProc(ref m);
            long lp = m.LParam.ToInt64();
            var p = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
            int b = Math.Max(6, (int)(8 * dpiScale));
            bool l = p.X < b, r = p.X >= ClientSize.Width - b, t = p.Y < b, bo = p.Y >= ClientSize.Height - b;
            int hit = t && l ? 13 : t && r ? 14 : bo && l ? 16 : bo && r ? 17 : l ? 10 : r ? 11 : t ? 12 : bo ? 15 : 0;
            if (hit != 0) m.Result = (IntPtr)hit;
            return;
        }
        if (m.Msg == WM_ENTERSIZEMOVE) sizing = true;
        if (m.Msg == WM_EXITSIZEMOVE) { sizing = false; bgValid = false; Invalidate(); }
        base.WndProc(ref m);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        clock.Start();
        if (timer != null) timer.Start();
        LoadArtAsync();
        DiscordStart();
        UpdatesAuto();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        SaveSettings();
        if (discord != null) discord.Stop();
        MusicClose();
        base.OnFormClosing(e);
    }

    protected override void OnActivated(EventArgs e) { base.OnActivated(e); Invalidate(); }
    protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); Invalidate(); }

    void RequestClose()
    {
        if (pad != null && GameRunning() && padOn.Value)
            Confirm("Fermer le lanceur ?", "La partie est en cours : sans le lanceur, la manette ne répondra plus dans le jeu.", "Fermer", true, Close);
        else Close();
    }

    // ---------- Fond ----------
    void LoadArtAsync()
    {
        int gen = ++artGen;
        string choice = background.Value, dir = Path.Combine(gameDir, "maps");
        ThreadPool.QueueUserWorkItem(_ =>
        {
            var bmp = LoadArt(choice, dir);
            try { BeginInvoke((Action)(() => { if (gen != artGen) { if (bmp != null) bmp.Dispose(); return; } SetArt(bmp); })); }
            catch { if (bmp != null) bmp.Dispose(); }
        });
    }

    static Bitmap LoadArt(string choice, string dir)
    {
        var rnd = new Random();
        var list = Arts.Where(a => a.File == choice).ToList();
        list.AddRange(Arts.Where(a => a.File != choice).OrderBy(a => rnd.Next()));
        foreach (var a in list)
        {
            try
            {
                var p = Path.Combine(dir, a.File + ".tga");
                if (!File.Exists(p)) continue;
                var bmp = Tga.LoadCrop(p, a.Right ? CropRight : CropLeft);
                if (bmp != null) return bmp;
            }
            catch { }
        }
        return null;
    }

    void SetArt(Bitmap b)
    {
        if (art != null) art.Dispose();
        art = b; bgValid = false; artFade = captureMode ? 1 : 0;
        Invalidate();
    }

    void BuildBackground(Size px)
    {
        if (bgCache != null) bgCache.Dispose();
        bgCache = new Bitmap(Math.Max(1, px.Width), Math.Max(1, px.Height), PixelFormat.Format32bppPArgb);
        bgValid = true;
        using (var g = Graphics.FromImage(bgCache))
        {
            float s = ScaleFor(px), lw = px.Width / s, lh = px.Height / s;
            g.ScaleTransform(s, s);
            g.Clear(Pal.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            // pendant un redimensionnement a la souris, un filtrage plus leger garde la fenetre fluide
            g.InterpolationMode = sizing ? InterpolationMode.Bilinear : InterpolationMode.HighQualityBicubic;

            float artH = lh, artW = art != null ? lh * art.Width / art.Height : lh;
            float minW = lw * 0.6f; if (artW < minW) { artH *= minW / artW; artW = minW; }
            var r = new RectangleF(lw - artW, (lh - artH) * 0.4f, artW, artH);
            if (art != null)
            {
                using (var ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(art, new Rectangle((int)r.X, (int)r.Y, (int)Math.Ceiling(r.Width) + 1, (int)Math.Ceiling(r.Height) + 1), 0, 0, art.Width, art.Height, GraphicsUnit.Pixel, ia);
                }
                using (var b = new SolidBrush(Color.FromArgb(46, Pal.Bg))) g.FillRectangle(b, r);
            }
            else DrawReticle(g, new PointF(lw * 0.74f, lh * 0.5f), lh * 0.42f);

            // fondus : bord gauche de l'image, lisibilite du texte, bandeaux haut et bas
            Grad(g, new RectangleF(r.X - 2, 0, artW * 0.62f + 2, lh), Pal.Bg, 0, 0f, true);
            Grad(g, new RectangleF(0, 0, lw * 0.64f, lh), Color.FromArgb(225, Pal.Bg), 0, 0f, true);
            Grad(g, new RectangleF(0, 0, lw, 150), Color.FromArgb(190, Pal.Bg), 0, 90f, true);
            Grad(g, new RectangleF(0, lh - 260, lw, 260), Color.FromArgb(0, Pal.Bg), 245, 90f, false);
            using (var path = new GraphicsPath())
            {   // lueur doree discrete en bas a gauche
                path.AddEllipse(-lw * 0.25f, lh * 0.55f, lw * 0.7f, lh * 0.8f);
                using (var pg = new PathGradientBrush(path) { CenterColor = Color.FromArgb(22, Pal.Accent), SurroundColors = new[] { Color.FromArgb(0, Pal.Accent) } })
                    g.FillPath(pg, path);
            }
        }
    }

    // Degrade d'une couleur vers sa version transparente (fromOpaque) ou l'inverse
    static void Grad(Graphics g, RectangleF r, Color c, int alphaEnd, float angle, bool fromOpaque)
    {
        if (r.Width < 1 || r.Height < 1) return;
        var c2 = Color.FromArgb(fromOpaque ? 0 : alphaEnd, c);
        var c1 = fromOpaque ? c : Color.FromArgb(0, c);
        using (var lg = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2), c1, c2, angle))
        {
            lg.WrapMode = WrapMode.TileFlipXY;
            lg.Blend = new Blend { Positions = new[] { 0f, 0.35f, 0.7f, 1f }, Factors = new[] { 0f, 0.5f, 0.86f, 1f } };
            g.FillRectangle(lg, r);
        }
    }

    static void DrawReticle(Graphics g, PointF c, float rad)
    {
        using (var pen = new Pen(Color.FromArgb(16, 255, 255, 255), 1.5f))
        {
            foreach (var k in new[] { 1f, 0.72f, 0.34f }) g.DrawEllipse(pen, c.X - rad * k, c.Y - rad * k, rad * k * 2, rad * k * 2);
            g.DrawLine(pen, c.X - rad * 1.15f, c.Y, c.X - rad * 0.12f, c.Y); g.DrawLine(pen, c.X + rad * 0.12f, c.Y, c.X + rad * 1.15f, c.Y);
            g.DrawLine(pen, c.X, c.Y - rad * 1.15f, c.X, c.Y - rad * 0.12f); g.DrawLine(pen, c.X, c.Y + rad * 0.12f, c.X, c.Y + rad * 1.15f);
        }
        using (var path = new GraphicsPath())
        {
            path.AddEllipse(c.X - rad, c.Y - rad, rad * 2, rad * 2);
            using (var pg = new PathGradientBrush(path) { CenterColor = Color.FromArgb(28, Pal.Accent), SurroundColors = new[] { Color.FromArgb(0, Pal.Accent) } })
                g.FillPath(pg, path);
        }
    }

    // ---------- Boucle ----------
    void OnTick(object sender, EventArgs e)
    {
        double t = clock.Elapsed.TotalSeconds; float dt = (float)Math.Min(0.05, t - lastT); lastT = t; time = t;
        PollPad(dt);
        UpdatePresence();
        MusicTick();
        if (WindowState == FormWindowState.Minimized) return;
        bool anim = Animate(dt);
        bool pulse = ActiveForm == this && page == 0 && homeRow == 0 && homeCol == 0 && dialog == null && !achOpen;
        if (anim || pulse) Invalidate();
    }

    bool Animate(float dt)
    {
        bool a = false;
        float k = 1f - (float)Math.Exp(-dt * 16), kf = 1f - (float)Math.Exp(-dt * 22);
        if (pageT < 1) { pageT = Math.Min(1, pageT + dt / 0.24f); a = true; }
        float dimT = page == 0 ? 0 : 1;
        if (Math.Abs(dim - dimT) > 0.004f) { dim += (dimT - dim) * k; a = true; } else dim = dimT;
        if (artFade < 1) { artFade = Math.Min(1, artFade + dt / 0.7f); a = true; }
        if (page < tabRects.Length) a |= Lerp(ref tabPill, tabRects[page], k);
        if (page > 0)
        {
            var p = pages[page];
            if (p.Items.Count > 0) { var tg = p.Items[p.Focus].Bounds; if (tg.Width > 0 && !focusSnap) a |= Lerp(ref focusRect, tg, kf); }
            foreach (var it in p.Items)
            {
                var tgl = it as ToggleItem; if (tgl == null) continue;
                float target = tgl.Value ? 1 : 0;
                if (Math.Abs(tgl.Anim - target) > 0.01f) { tgl.Anim += (target - tgl.Anim) * kf; a = true; } else tgl.Anim = target;
            }
        }
        return a;
    }

    static bool Lerp(ref RectangleF r, RectangleF t, float k)
    {
        if (Math.Abs(r.X - t.X) + Math.Abs(r.Y - t.Y) + Math.Abs(r.Width - t.Width) + Math.Abs(r.Height - t.Height) < 0.4f) { bool ch = r != t; r = t; return ch; }
        r = new RectangleF(r.X + (t.X - r.X) * k, r.Y + (t.Y - r.Y) * k, r.Width + (t.Width - r.Width) * k, r.Height + (t.Height - r.Height) * k);
        return true;
    }

    void SnapAnims()
    {
        foreach (var p in pages) foreach (var it in p.Items) { var t = it as ToggleItem; if (t != null) t.Anim = t.Value ? 1 : 0; }
    }

    // ---------- Manette ----------
    void PollPad(float dt)
    {
        ushort btn; short lx, ly;
        if (padIdx < 0)
        {
            if (time < nextProbe) return;
            nextProbe = time + 2; // sonder des manettes absentes coute cher : toutes les 2 s seulement
            for (int i = 0; i < 4; i++) if (PadMapper.ReadPad(i, out btn, out lx, out ly)) { padIdx = i; break; }
            if ((padIdx >= 0) != padConnected) { padConnected = padIdx >= 0; Invalidate(); }
            if (padIdx < 0) return;
        }
        if (!PadMapper.ReadPad(padIdx, out btn, out lx, out ly)) { padIdx = -1; padConnected = false; Invalidate(); return; }
        if (!padConnected) { padConnected = true; Invalidate(); }

        bool active = ActiveForm == this && WindowState != FormWindowState.Minimized;
        if (!active) { wasActive = false; return; }
        if (!wasActive) { wasActive = true; prevBtn = btn; for (int i = 0; i < 4; i++) dirHeld[i] = true; return; } // ignorer ce qui etait deja enfonce

        ushort pressed = (ushort)(btn & ~prevBtn); prevBtn = btn;
        bool[] dirs = { (btn & 1) != 0 || ly > 16000, (btn & 2) != 0 || ly < -16000, (btn & 4) != 0 || lx < -16000, (btn & 8) != 0 || lx > 16000 };
        for (int i = 0; i < 4; i++)
        {
            if (dirs[i] && !dirHeld[i]) { Dir(i); repeat[i] = 0.38; }
            else if (dirs[i]) { repeat[i] -= dt; if (repeat[i] <= 0) { Dir(i); repeat[i] = 0.11; } }
            dirHeld[i] = dirs[i];
        }
        if (pressed != 0 && !usingPad) { usingPad = true; Invalidate(); }
        if ((pressed & 0x1000) != 0) Choose();             // A
        if ((pressed & 0x2000) != 0) Back();               // B
        if ((pressed & 0x0100) != 0) SwitchTab(-1);        // LB
        if ((pressed & 0x0200) != 0) SwitchTab(1);         // RB
        if ((pressed & 0x0010) != 0 && dialog == null && !achOpen) Play(); // Start
    }

    void Dir(int i)
    {
        usingPad = true;
        if (i == 0) Nav(0, -1); else if (i == 1) Nav(0, 1); else if (i == 2) Nav(-1, 0); else Nav(1, 0);
    }

    // ---------- Navigation ----------
    static int Clamp(int v, int a, int b) { return v < a ? a : v > b ? b : v; }

    void Nav(int dx, int dy)
    {
        if (dialog != null) { if (dx != 0) dialog.Focus = Clamp(dialog.Focus - dx, 0, dialog.Buttons.Length - 1); Invalidate(); return; }
        if (achOpen) return;
        if (page == 0)
        {
            int r0 = homeRow, c0 = homeCol;
            if (dy != 0) { int nr = Clamp(homeRow + dy, 0, 1); if (nr == 0) homeCol = Math.Min(homeCol, 1); homeRow = nr; }
            if (dx != 0) homeCol = Clamp(homeCol + dx, 0, homeRow == 0 ? 1 : 2);
            if (r0 != homeRow || c0 != homeCol) Sound(Sfx.Move);
            Invalidate(); return;
        }
        var p = pages[page];
        if (dy != 0)
        {
            int f0 = p.Focus; p.Focus = Clamp(p.Focus + dy, 0, p.Items.Count - 1);
            if (f0 != p.Focus) Sound(Sfx.Move);
            Invalidate(); return;
        }
        var it = p.Items[p.Focus];
        if (it.Enabled && !(it is ActionItem)) { Change(it, dx); Sound(Sfx.Move); }
        Invalidate();
    }

    static void Change(Item it, int d)
    {
        var c = it as ChoiceItem; if (c != null) { c.Step(d); return; }
        var t = it as ToggleItem; if (t != null) { t.Set(d > 0); return; }
        var s = it as SliderItem; if (s != null) s.Set(s.Value + d * s.Step);
    }

    void Choose()
    {
        if (dialog != null) { Sound(Sfx.Select); CloseDialog(dialog.Focus); return; }
        if (achOpen) { Sound(Sfx.Back); achOpen = false; Invalidate(); return; }
        if (page == 0)
        {
            if (homeRow == 0) { if (homeCol == 0) { Sound(Sfx.Play); Play(); } else RequestClose(); }
            else { Sound(Sfx.Select); OpenCard(homeCol); }
            return;
        }
        var p = pages[page]; var it = p.Items[p.Focus];
        if (!it.Enabled) return;
        Sound(Sfx.Select);
        var c = it as ChoiceItem; if (c != null) { c.Step(1); return; }
        var t = it as ToggleItem; if (t != null) { t.Set(!t.Value); return; }
        var a = it as ActionItem; if (a != null && a.Run != null) a.Run();
    }

    // cartes de l'accueil : affichage -> dgVoodoo2, manette -> Manette, campagne -> fenetre des succes
    void OpenCard(int card)
    {
        if (card == 2) { ReadCampaign(); achOpen = true; Invalidate(); }
        else SetPage(card == 0 ? 2 : 3);
    }

    void Back()
    {
        if (dialog != null) { Sound(Sfx.Back); CloseDialog(dialog.Buttons.Length - 1); return; }
        if (achOpen) { Sound(Sfx.Back); achOpen = false; Invalidate(); return; }
        if (page != 0) { Sound(Sfx.Back); SetPage(0); } else RequestClose();
    }

    void SwitchTab(int d) { if (dialog == null && !achOpen) { Sound(Sfx.Tab); SetPage((page + d + pages.Count) % pages.Count); } }

    void SetPage(int i)
    {
        if (i == page) return;
        pageDir = i > page ? 1 : -1; page = i; pageT = captureMode ? 1 : 0; focusSnap = true;
        if (!captureMode)
        {   // pages dont le contenu vit sur le disque : relu en y entrant
            if (i == PageShots) LoadShots();
            else if (i == PageMods) LoadMods();
            else if (i == PageSystem) RefreshSteamState();
        }
        Invalidate();
    }

    // ---------- Fenetres de dialogue integrees ----------
    void Alert(string title, string text)
    {
        dialog = new Dlg { Title = title, Text = text, Buttons = new[] { "OK" } };
        if (WindowState == FormWindowState.Minimized && !captureMode) WindowState = restoreState;
        Invalidate();
    }

    void Confirm(string title, string text, string yes, bool danger, Action onYes)
    {
        dialog = new Dlg { Title = title, Text = text, Buttons = new[] { yes, "Annuler" }, Danger = danger, OnYes = onYes, Focus = danger ? 1 : 0 };
        Invalidate();
    }

    void CloseDialog(int i)
    {
        var d = dialog; dialog = null; Invalidate();
        if (d != null && i == 0 && d.OnYes != null) d.OnYes();
    }

    // ---------- Clavier ----------
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        var key = keyData & Keys.KeyCode; bool shift = (keyData & Keys.Shift) != 0;
        if ((keyData & (Keys.Alt | Keys.Control)) != 0) return base.ProcessCmdKey(ref msg, keyData);
        bool handled = true;
        switch (key)
        {
            case Keys.Up: Nav(0, -1); break;
            case Keys.Down: Nav(0, 1); break;
            case Keys.Left: Nav(-1, 0); break;
            case Keys.Right: Nav(1, 0); break;
            case Keys.Enter: case Keys.Space: Choose(); break;
            case Keys.Escape: case Keys.Back: Back(); break;
            case Keys.Q: case Keys.A: case Keys.PageUp: SwitchTab(-1); break;
            case Keys.E: case Keys.PageDown: SwitchTab(1); break;
            case Keys.Tab: SwitchTab(shift ? -1 : 1); break;
            case Keys.F11: SetFull(!fullscreen); break;
            default: handled = false; break;
        }
        if (handled) { if (usingPad) { usingPad = false; Invalidate(); } return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    // ---------- Souris ----------
    PointF ToLogical(Point p) { return new PointF(p.X / S, p.Y / S); }

    string HitTest(PointF p)
    {
        if (dialog != null) { for (int i = 0; i < dialog.Rects.Length; i++) if (dialog.Rects[i].Contains(p)) return "dlg" + i; return "veil"; }
        if (achOpen) return "ach";
        for (int i = 0; i < tabRects.Length; i++) if (tabRects[i].Contains(p)) return "tab" + i;
        if (rClose.Contains(p)) return "close";
        if (rMin.Contains(p)) return "min";
        if (rFull.Contains(p)) return "full";
        if (p.Y < 92) return "drag";
        p = new PointF(p.X, p.Y - yOff); // le contenu est decale quand l'ecran est plus haut que la mise en page
        if (page == 0)
        {
            if (rPlay.Contains(p)) return "play";
            if (rQuit.Contains(p)) return "quit";
            for (int i = 0; i < 3; i++) if (rCards[i].Contains(p)) return "card" + i;
        }
        else
        {
            var items = pages[page].Items;
            for (int i = 0; i < items.Count; i++) if (items[i].Bounds.Contains(p)) return "row" + i;
        }
        return null;
    }

    static int Num(string h, int prefix) { return int.Parse(h.Substring(prefix)); }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var p = ToLogical(e.Location);
        if (drag != null) { SliderFromX(drag, p.X); return; }
        bool moved = Math.Abs(e.X - lastMouse.X) + Math.Abs(e.Y - lastMouse.Y) > 2; lastMouse = e.Location;
        var h = HitTest(p);
        if (h != hover) { hover = h; Invalidate(); }
        Cursor = h != null && h != "drag" && h != "veil" && h != "ach" ? Cursors.Hand : Cursors.Default;
        if (!moved || h == null) return;
        if (usingPad) { usingPad = false; Invalidate(); }
        if (dialog != null) { if (h.StartsWith("dlg")) { dialog.Focus = Num(h, 3); Invalidate(); } return; }
        if (h == "play") { homeRow = 0; homeCol = 0; }
        else if (h == "quit") { homeRow = 0; homeCol = 1; }
        else if (h.StartsWith("card")) { homeRow = 1; homeCol = Num(h, 4); }
        else if (h.StartsWith("row")) pages[page].Focus = Num(h, 3);
        else return;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (hover != null) { hover = null; Invalidate(); } }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        var p = ToLogical(e.Location); var h = HitTest(p);
        if (h == null) return;
        if (dialog != null) { if (h.StartsWith("dlg")) CloseDialog(Num(h, 3)); return; }
        if (h == "ach") { if (!achRect.Contains(p)) { achOpen = false; Invalidate(); } return; }
        if (h == "drag")
        {
            if (e.Clicks >= 2) SetFull(!fullscreen);
            else if (!fullscreen) { ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); }
            return;
        }
        if (h == "full") { SetFull(!fullscreen); return; }
        if (h.StartsWith("tab")) { SetPage(Num(h, 3)); return; }
        if (h == "close") { RequestClose(); return; }
        if (h == "min") { WindowState = FormWindowState.Minimized; return; }
        if (h == "play") { Play(); return; }
        if (h == "quit") { RequestClose(); return; }
        if (h.StartsWith("card")) { homeRow = 1; homeCol = Num(h, 4); OpenCard(homeCol); return; }
        if (!h.StartsWith("row")) return;
        var pg = pages[page]; int idx = Num(h, 3); pg.Focus = idx; Invalidate();
        var it = pg.Items[idx];
        if (!it.Enabled) return;
        var c = it as ChoiceItem; if (c != null) { c.Step(it.ZoneA.Contains(p) ? -1 : 1); return; }
        var t = it as ToggleItem; if (t != null) { t.Set(!t.Value); return; }
        var s = it as SliderItem; if (s != null) { if (p.X >= s.ZoneA.X - 14) { drag = s; Capture = true; SliderFromX(s, p.X); } return; }
        var a = it as ActionItem; if (a != null && a.Run != null) a.Run();
    }

    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (drag != null) { drag = null; Capture = false; } }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (dialog != null || page == 0 || hover == null || !hover.StartsWith("row")) return;
        var it = pages[page].Items[Num(hover, 3)];
        if (it.Enabled && !(it is ActionItem) && !(it is ToggleItem)) Change(it, e.Delta > 0 ? 1 : -1);
    }

    void SliderFromX(SliderItem s, float x)
    {
        var tr = s.ZoneA; if (tr.Width <= 0) return;
        float f = Math.Max(0, Math.Min(1, (x - tr.X) / tr.Width));
        int v = s.Min + (int)Math.Round(f * (s.Max - s.Min) / s.Step) * s.Step;
        s.Set(v); Invalidate();
    }

    // ---------- Dessin : outils ----------
    readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
    static HashSet<string> installed;
    static readonly StringFormat SF = MakeSF(), CenterSF = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
    static StringFormat MakeSF()
    {
        var f = (StringFormat)StringFormat.GenericTypographic.Clone();
        f.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoClip;
        return f;
    }

    Font F(string fam, float px, FontStyle st = FontStyle.Regular)
    {
        string k = fam + "|" + px + "|" + (int)st; Font f;
        if (fonts.TryGetValue(k, out f)) return f;
        if (installed == null) installed = new HashSet<string>(new InstalledFontCollection().Families.Select(x => x.Name), StringComparer.OrdinalIgnoreCase);
        string name = "Segoe UI";
        foreach (var n in fam.Split(',')) if (installed.Contains(n.Trim())) { name = n.Trim(); break; }
        f = new Font(name, px, st, GraphicsUnit.Pixel);
        fonts[k] = f; return f;
    }

    Color A(Color c, float a = 1f)
    {
        int al = (int)(c.A * a * fade);
        return Color.FromArgb(al < 0 ? 0 : al > 255 ? 255 : al, c.R, c.G, c.B);
    }
    static Color W(Color c, float a) { return Color.FromArgb((int)(Math.Max(0, Math.Min(1, a)) * 255), c.R, c.G, c.B); }
    static Color Mix(Color a, Color b, float t)
    {
        t = Math.Max(0, Math.Min(1, t));
        return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }
    static readonly Color Hair = Color.FromArgb(22, 255, 255, 255);

    static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        rad = Math.Min(rad, Math.Min(r.Width, r.Height) / 2);
        if (rad < 0.5f) { p.AddRectangle(r); return p; }
        float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }
    void FillR(Graphics g, RectangleF r, float rad, Color c) { using (var p = Round(r, rad)) using (var b = new SolidBrush(A(c))) g.FillPath(b, p); }
    void StrokeR(Graphics g, RectangleF r, float rad, Color c, float w) { using (var p = Round(r, rad)) using (var pen = new Pen(A(c), w)) g.DrawPath(pen, p); }
    void FillCircle(Graphics g, float cx, float cy, float r, Color c) { using (var b = new SolidBrush(A(c))) g.FillEllipse(b, cx - r, cy - r, r * 2, r * 2); }
    static RectangleF Inflate(RectangleF r, float d) { return new RectangleF(r.X - d, r.Y - d, r.Width + d * 2, r.Height + d * 2); }

    SizeF Measure(Graphics g, string s, Font f) { return g.MeasureString(s, f, PointF.Empty, SF); }
    void DrawT(Graphics g, string s, Font f, Color c, float x, float y) { using (var b = new SolidBrush(A(c))) g.DrawString(s, f, b, x, y, SF); }
    // texte centre verticalement dans r (a partir de x)
    void DrawTV(Graphics g, string s, Font f, Color c, float x, RectangleF r) { DrawT(g, s, f, c, x, r.Y + (r.Height - f.GetHeight(g)) / 2f); }
    void DrawTRight(Graphics g, string s, Font f, Color c, float right, RectangleF r) { DrawTV(g, s, f, c, right - Measure(g, s, f).Width, r); }
    void DrawTCenter(Graphics g, string s, Font f, Color c, RectangleF r)
    {
        var sz = Measure(g, s, f);
        DrawT(g, s, f, c, r.X + (r.Width - sz.Width) / 2f, r.Y + (r.Height - f.GetHeight(g)) / 2f);
    }
    float DrawSpaced(Graphics g, string s, Font f, Color c, float x, float y, float tracking)
    {
        float x0 = x;
        using (var b = new SolidBrush(A(c)))
            foreach (char ch in s) { var t = ch.ToString(); g.DrawString(t, f, b, x, y, SF); x += Measure(g, t, f).Width + tracking; }
        return x - x0 - tracking;
    }
    float MeasureSpaced(Graphics g, string s, Font f, float tracking) { float w = 0; foreach (char ch in s) w += Measure(g, ch.ToString(), f).Width + tracking; return w - tracking; }
    float DrawWrap(Graphics g, string s, Font f, Color c, RectangleF r)
    {
        using (var b = new SolidBrush(A(c))) g.DrawString(s, f, b, r, SF);
        return g.MeasureString(s, f, new SizeF(r.Width, 1000), SF).Height;
    }
    void Glyph(Graphics g, string glyph, float px, Color c, RectangleF r) { using (var b = new SolidBrush(A(c))) g.DrawString(glyph, F(FIcon, px), b, r, CenterSF); }
    string Ellipsize(Graphics g, string s, Font f, float maxW, bool fromStart = false)
    {
        if (s == null) return "";
        if (Measure(g, s, f).Width <= maxW) return s;
        for (int n = s.Length - 1; n > 0; n--)
        {
            var tail = s.Substring(s.Length - n);
            if (fromStart) { int sep = tail.IndexOf('\\'); if (sep > 0) tail = tail.Substring(sep); } // couper un chemin sur un dossier entier
            var t = fromStart ? "…" + tail : s.Substring(0, n).TrimEnd() + "…";
            if (Measure(g, t, f).Width <= maxW) return t;
        }
        return "…";
    }

    // ---------- Dessin : ensemble ----------
    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (ClientSize.Width < 10 || ClientSize.Height < 10) return;
        if (bgCache == null || !bgValid || bgCache.Size != ClientSize) BuildBackground(ClientSize);
        var g = e.Graphics;
        g.CompositingMode = CompositingMode.SourceCopy;
        g.DrawImageUnscaled(bgCache, 0, 0);
        g.CompositingMode = CompositingMode.SourceOver;
        Render(g, ClientSize);
    }

    // Echelle : la mise en page fait 760 de haut et au moins MinLW de large. Ecran plus large : elle s'etire
    // en largeur ; plus etroit (4:3, fenetre haute) : elle se cale sur la largeur et le contenu se centre en hauteur.
    const float MinLW = 1140f;
    static float ScaleFor(Size px) { return Math.Max(0.05f, Math.Min(px.Height / H, px.Width / MinLW)); }

    void Render(Graphics g, Size px)
    {
        S = ScaleFor(px); LW = px.Width / S; LH = px.Height / S; yOff = (float)Math.Round((LH - H) / 2);
        g.ResetTransform(); g.ScaleTransform(S, S);
        g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        if (firstFrame) { SnapAnims(); firstFrame = false; }
        fade = 1;
        var full = new RectangleF(0, 0, LW, LH);
        if (artFade < 1) using (var b = new SolidBrush(W(Pal.Bg, 1 - artFade))) g.FillRectangle(b, full);
        if (dim > 0.005f) using (var b = new SolidBrush(Color.FromArgb((int)(dim * 150), 5, 6, 8))) g.FillRectangle(b, full);

        float e = 1 - (float)Math.Pow(1 - pageT, 3);
        var st = g.Save();
        g.TranslateTransform((1 - e) * 26 * pageDir, yOff);
        fade = 0.15f + 0.85f * e;
        if (page == 0) DrawHome(g); else DrawSettings(g, pages[page]);
        g.Restore(st);
        fade = 1;
        DrawHeader(g);
        st = g.Save();
        g.TranslateTransform(0, LH - H); // pied de page colle en bas
        DrawFooter(g);
        g.Restore(st);
        if (achOpen) DrawAchievements(g);
        if (dialog != null) DrawDialog(g);
    }

    void Keycap(Graphics g, RectangleF r, string s)
    {
        FillR(g, r, 6, Color.FromArgb(10, 255, 255, 255));
        StrokeR(g, r, 6, Color.FromArgb(95, 255, 255, 255), 1.2f);
        DrawTCenter(g, s, F(FMono, 11f, FontStyle.Bold), Pal.Soft, r);
    }

    // bouton de manette (A/B/X/Y en pastille de couleur, le reste en touche)
    float PadChip(Graphics g, float x, float cy, string s, float h = 22)
    {
        Color c;
        if (s == "A") c = Pal.Success; else if (s == "B") c = Pal.Error; else if (s == "X") c = Pal.Blue; else if (s == "Y") c = Pal.Yellow; else c = Color.Empty;
        if (c != Color.Empty)
        {
            FillCircle(g, x + h / 2, cy, h / 2, W(c, 0.92f));
            DrawTCenter(g, s, F(FUiSemi, h * 0.58f), Pal.Ink, new RectangleF(x, cy - h / 2, h, h));
            return h;
        }
        var f = F(FMono, 10.5f, FontStyle.Bold);
        float w = s == "MENU" ? h + 10 : Math.Max(h + 6, Measure(g, s, f).Width + 14);
        var r = new RectangleF(x, cy - h / 2, w, h);
        FillR(g, r, 6, Color.FromArgb(10, 255, 255, 255)); StrokeR(g, r, 6, Color.FromArgb(95, 255, 255, 255), 1.2f);
        if (s == "MENU") Glyph(g, G.Menu, 11, Pal.Soft, r); else DrawTCenter(g, s, f, Pal.Soft, r);
        return w;
    }

    // ---------- En-tete ----------
    void DrawHeader(Graphics g)
    {
        float x = 40, y = 26, h = 50;
        string kl = usingPad ? "LB" : keyPrev, kr = usingPad ? "RB" : "E";
        float keyW = usingPad ? 34 : 26;
        if (tabRects.Length != pages.Count) tabRects = new RectangleF[pages.Count];
        // a droite : etat de la manette, plein ecran, reduire, fermer
        rClose = new RectangleF(LW - 40 - 44, y + 3, 44, 44);
        rMin = new RectangleF(rClose.X - 52, y + 3, 44, 44);
        rFull = new RectangleF(rMin.X - 52, y + 3, 44, 44);
        string pt = padConnected ? "Manette connectée" : "Aucune manette";
        var fP = F(FUiSemi, 14.5f);
        float pillFull = Measure(g, pt, fP).Width + 52;
        // onglets : du plus aere au plus serre, et la pastille manette se reduit a un point si la place manque
        float[][] modes = { new[] { 15.5f, 44f, 1f }, new[] { 15.5f, 30f, 1f }, new[] { 15.5f, 30f, 0f }, new[] { 14.5f, 22f, 0f }, new[] { 13.5f, 16f, 0f } };
        Font fTab = null; float pad = 44; bool pillText = true;
        foreach (var md in modes)
        {
            fTab = F(FUiSemi, md[0]); pad = md[1]; pillText = md[2] > 0;
            float need = 13 + keyW + 8 + 6 + keyW + 13;
            for (int i = 0; i < pages.Count; i++) need += Measure(g, pages[i].Tab, fTab).Width + pad + 2;
            float right = rFull.X - 12 - (pillText ? pillFull : 44) - 16;
            if (x + need <= right) break;
        }
        var kL = new RectangleF(x + 13, y + (h - 24) / 2, keyW, 24);
        float cx = kL.Right + 8;
        for (int i = 0; i < pages.Count; i++)
        {
            float tw = Measure(g, pages[i].Tab, fTab).Width + pad;
            tabRects[i] = new RectangleF(cx, y + 6, tw, h - 12); cx += tw + 2;
        }
        var kR = new RectangleF(cx + 6, kL.Y, keyW, 24);
        var bar = new RectangleF(x, y, kR.Right + 13 - x, h);
        FillR(g, bar, h / 2, Color.FromArgb(196, 11, 13, 16));
        StrokeR(g, bar, h / 2, Hair, 1);
        Keycap(g, kL, kl); Keycap(g, kR, kr);
        if (!tabPillInit || captureMode) { tabPill = tabRects[page]; tabPillInit = true; }
        FillR(g, tabPill, tabPill.Height / 2, Pal.Cream);
        for (int i = 0; i < pages.Count; i++)
        {
            float overlap = Math.Max(0, Math.Min(tabPill.Right, tabRects[i].Right) - Math.Max(tabPill.X, tabRects[i].X)) / tabRects[i].Width;
            Color c = Mix(hover == "tab" + i ? Pal.Text : Pal.Muted, Pal.Ink, overlap);
            DrawTCenter(g, pages[i].Tab, fTab, c, tabRects[i]);
        }

        foreach (var b in new[] { new { R = rFull, Gl = fullscreen ? G.Window : G.Full, Id = "full" }, new { R = rMin, Gl = G.Min, Id = "min" }, new { R = rClose, Gl = G.Close, Id = "close" } })
        {
            bool hv = hover == b.Id;
            FillR(g, b.R, 22, hv ? (b.Id == "close" ? W(Pal.Error, 0.9f) : Color.FromArgb(60, 255, 255, 255)) : Color.FromArgb(170, 11, 13, 16));
            StrokeR(g, b.R, 22, Hair, 1);
            Glyph(g, b.Gl, 11, hv && b.Id == "close" ? Pal.Ink : Pal.Soft, b.R);
        }
        float pw = pillText ? pillFull : 44;
        var pr = new RectangleF(rFull.X - 12 - pw, y + 3, pw, 44);
        FillR(g, pr, 22, Color.FromArgb(170, 11, 13, 16)); StrokeR(g, pr, 22, Hair, 1);
        float cy = pr.Y + pr.Height / 2, dx = pillText ? pr.X + 21 : pr.X + 22;
        if (padConnected) FillCircle(g, dx, cy, 8, W(Pal.Success, 0.18f));
        FillCircle(g, dx, cy, 4.5f, padConnected ? Pal.Success : Pal.Dim);
        if (pillText) DrawTV(g, pt, fP, padConnected ? Pal.Text : Pal.Muted, pr.X + 35, pr);
    }

    // ---------- Pied de page ----------
    void DrawFooter(Graphics g)
    {
        float cy = 741;
        var hints = new List<KeyValuePair<string[], string>>();
        Action<string, string[]> add = (label, keys) => hints.Add(new KeyValuePair<string[], string>(keys, label));
        if (dialog != null)
        {
            if (usingPad) { add("Valider", new[] { "A" }); add("Annuler", new[] { "B" }); }
            else { add("Choisir", new[] { "←", "→" }); add("Valider", new[] { "Entrée" }); add("Annuler", new[] { "Échap" }); }
        }
        else if (achOpen) add("Fermer", usingPad ? new[] { "B" } : new[] { "Échap" });
        else if (usingPad)
        {
            add("Choisir", new[] { "A" });
            add("Sections", new[] { "LB", "RB" });
            add("Jouer", new[] { "MENU" });
            add(page == 0 ? "Quitter" : "Retour", new[] { "B" });
        }
        else
        {
            add("Choisir", new[] { "Entrée" });
            if (page != 0) add("Modifier", new[] { "←", "→" });
            add("Sections", new[] { keyPrev, "E" });
            add(page == 0 ? "Quitter" : "Retour", new[] { "Échap" });
        }
        var fL = F(FUi, 15f); var fK = F(FMono, 11f, FontStyle.Bold);
        float x = LW - 80;
        for (int i = hints.Count - 1; i >= 0; i--)
        {
            var lbl = hints[i].Value; float lw = Measure(g, lbl, fL).Width;
            x -= lw; DrawT(g, lbl, fL, Pal.Soft, x, cy - fL.GetHeight(g) / 2);
            x -= 9;
            var keys = hints[i].Key;
            for (int k = keys.Length - 1; k >= 0; k--)
            {
                float kw;
                if (usingPad) { kw = PadChipWidth(g, keys[k]); PadChip(g, x - kw, cy, keys[k]); }
                else { kw = Math.Max(24, Measure(g, keys[k], fK).Width + 14); Keycap(g, new RectangleF(x - kw, cy - 11, kw, 22), keys[k]); }
                x -= kw + 5;
            }
            x -= 22;
        }
        float vx = 80;
        float vw = DrawSpaced(g, "R6GOLD LAUNCHER v3.0", F(FMono, 11.5f), Pal.Dim, vx, cy - 8, 1.6f);
        if (!string.IsNullOrEmpty(status))
        {
            float sx = vx + vw + 22, maxW = x - sx - 30;
            if (maxW > 80)
            {
                FillCircle(g, sx + 3, cy, 3.5f, statusKind == 1 ? Pal.Success : statusKind == 2 ? Pal.Error : Pal.Accent);
                var fs = F(FUi, 13.5f);
                DrawT(g, Ellipsize(g, status, fs, maxW), fs, Pal.Muted, sx + 14, cy - fs.GetHeight(g) / 2);
            }
        }
    }

    float PadChipWidth(Graphics g, string s)
    {
        if (s == "A" || s == "B" || s == "X" || s == "Y") return 22;
        if (s == "MENU") return 32;
        return Math.Max(28, Measure(g, s, F(FMono, 10.5f, FontStyle.Bold)).Width + 14);
    }

    // ---------- Accueil ----------
    string PlayText()
    {
        if (launches == 0 && playSeconds < 60) return "Pas encore lancé depuis ce lanceur";
        string t = playSeconds < 3600 ? (int)(playSeconds / 60) + " min jouées" : (playSeconds / 3600).ToString("0.0", Fr) + " h jouées";
        if (lastPlayed != DateTime.MinValue)
        {
            int d = (DateTime.Today - lastPlayed.Date).Days;
            t += " · dernière partie " + (d <= 0 ? "aujourd'hui" : d == 1 ? "hier" : d < 7 ? "il y a " + d + " jours" : "le " + lastPlayed.ToString("d MMMM", Fr));
        }
        return t;
    }

    void DrawHome(Graphics g)
    {
        // bloc titre compact, place entre l'en-tete et les cartes
        float x = 80, y0 = 214;
        DrawSpaced(g, "TOM CLANCY'S RAINBOW SIX 3", F(FDisplaySemi, 13.5f), Pal.Accent, x + 2, y0, 5.5f);
        var ft = F(FDisplay, 80, FontStyle.Bold);
        DrawT(g, "Raven Shield", ft, Pal.Text, x - 5, y0 + 22);
        using (var lg = new LinearGradientBrush(new RectangleF(x, y0 + 113, 10, 69), A(Pal.AccentLight), A(Pal.AccentDeep), 90f))
        {
            lg.WrapMode = WrapMode.TileFlipXY;
            g.DrawString("Gold", ft, lg, x - 5, y0 + 94, SF);
        }

        var gs = GameSize(); int m = Mult();
        string meta = "RAVENSHIELD  ·  UNREAL ENGINE 2  ·  " + (DgvActive ? "DGVOODOO2  ·  DIRECT3D 11" : "DIRECT3D 8 D'ORIGINE");
        DrawSpaced(g, meta, F(FMono, 11.5f), Pal.Soft, x + 2, y0 + 198, 2f);

        var fi = F(FUi, 15.5f); float ly = y0 + 234;
        Glyph(g, G.Clock, 15, Pal.Soft, new RectangleF(x, ly - 12, 20, 24));
        string pt = PlayText();
        DrawT(g, pt, fi, Pal.Text, x + 28, ly - fi.GetHeight(g) / 2);
        if (dirty)
        {
            float cx = x + 28 + Measure(g, pt, fi).Width + 16;
            var fc = F(FUiSemi, 12f); string ct = "Réglages modifiés, appliqués au lancement";
            var cr = new RectangleF(cx, ly - 12, Measure(g, ct, fc).Width + 30, 24);
            if (cr.Right < LW - 40)
            {
                FillR(g, cr, 12, W(Pal.Accent, 0.14f)); StrokeR(g, cr, 12, W(Pal.Accent, 0.35f), 1);
                FillCircle(g, cr.X + 12, cr.Y + 12, 3f, Pal.Accent);
                DrawTV(g, ct, fc, Pal.AccentLight, cr.X + 21, cr);
            }
        }

        // Jouer / Quitter
        rPlay = new RectangleF(x, y0 + 272, 192, 64);
        bool fPlay = homeRow == 0 && homeCol == 0, hPlay = hover == "play";
        float pu = 0.5f + 0.5f * (float)Math.Sin(time * 3.0);
        for (int i = 1; i <= 7; i++) FillR(g, Inflate(rPlay, i * 2.4f), 32 + i * 2.4f, W(Pal.Accent, (fPlay ? 0.055f : 0.03f) * (1 - i / 8f)));
        if (fPlay) StrokeR(g, Inflate(rPlay, 5), 37, W(Color.White, 0.8f + 0.2f * pu), 2.5f);
        using (var path = Round(rPlay, 32))
        using (var lg = new LinearGradientBrush(new RectangleF(rPlay.X, rPlay.Y - 1, rPlay.Width, rPlay.Height + 2),
            A(hPlay ? Pal.AccentLight : Mix(Pal.AccentLight, Pal.Accent, 0.45f)), A(hPlay ? Pal.Accent : Pal.AccentDeep), 90f))
            g.FillPath(lg, path);
        FillCircle(g, rPlay.X + 33, rPlay.Y + 32, 22, Pal.OnAccent);
        using (var tri = new GraphicsPath())
        {   // triangle de lecture plein, legerement decale pour etre centre optiquement
            float tcx = rPlay.X + 35.5f, tcy = rPlay.Y + 32;
            tri.AddPolygon(new[] { new PointF(tcx - 5.5f, tcy - 8.5f), new PointF(tcx + 8.5f, tcy), new PointF(tcx - 5.5f, tcy + 8.5f) });
            using (var b = new SolidBrush(A(Pal.Accent))) g.FillPath(b, tri);
        }
        DrawTV(g, "Jouer", F(FDisplaySemi, 28), Pal.OnAccent, rPlay.X + 70, new RectangleF(rPlay.X, rPlay.Y + 3, rPlay.Width, rPlay.Height));

        rQuit = new RectangleF(rPlay.Right + 22, rPlay.Y + 11, 138, 42);
        bool fQuit = homeRow == 0 && homeCol == 1, hQuit = hover == "quit";
        FillR(g, rQuit, 21, hQuit ? Color.FromArgb(70, 255, 255, 255) : Color.FromArgb(180, 10, 12, 15));
        StrokeR(g, rQuit, 21, Color.FromArgb(fQuit ? 0 : 50, 255, 255, 255), 1.5f);
        if (fQuit) StrokeR(g, Inflate(rQuit, 4), 25, Color.White, 2.5f);
        Glyph(g, G.Power, 14, Pal.Text, new RectangleF(rQuit.X + 16, rQuit.Y, 20, rQuit.Height));
        DrawTV(g, "Quitter", F(FUiSemi, 15.5f), Pal.Text, rQuit.X + 44, rQuit);

        // cartes
        float total = Math.Min(LW - 160, 1060), cw = (total - 36) / 3, cyy = 618, ch = 94;
        for (int i = 0; i < 3; i++) rCards[i] = new RectangleF(x + i * (cw + 18), cyy, cw, ch);
        string aaTxt = aa.Value == "off" ? "sans MSAA" : "MSAA " + aa.Text;
        DrawCard(g, 0, G.Monitor, Pal.Accent, "AFFICHAGE",
            DgvActive ? (gs.Width * m) + " × " + (gs.Height * m) : gs.Width + " × " + gs.Height,
            DgvActive ? "Interface " + gs.Width + " × " + gs.Height + " · " + aaTxt : "Rendu d'origine du jeu");
        DrawCard(g, 1, G.Game, Pal.Success, "MANETTE",
            !padOn.Value ? "Désactivée" : padConnected ? "Manette détectée" : "Non détectée",
            padOn.Value ? "Sensibilité " + sens.Value + (invert.Value ? " · axe inversé" : " · axe normal") : "Clavier et souris");
        DrawCampaignCard(g);
    }

    void DrawCard(Graphics g, int i, string glyph, Color tint, string label, string value, string sub)
    {
        var r = rCards[i];
        bool f = homeRow == 1 && homeCol == i, hv = hover == "card" + i;
        FillR(g, r, 16, hv || f ? Color.FromArgb(225, 22, 26, 32) : Color.FromArgb(205, 14, 17, 21));
        StrokeR(g, r, 16, Hair, 1);
        if (f) StrokeR(g, Inflate(r, 4), 20, Color.White, 2.5f);
        var ic = new RectangleF(r.X + 20, r.Y + (r.Height - 50) / 2, 50, 50);
        FillR(g, ic, 13, W(tint, 0.14f));
        Glyph(g, glyph, 22, tint, ic);
        float tx = ic.Right + 16, maxW = r.Right - 16 - tx;
        DrawSpaced(g, label, F(FMono, 11f), Pal.Label, tx, r.Y + 18, 2.4f);
        var fv = F(FUiSemi, 19.5f);
        DrawT(g, Ellipsize(g, value, fv, maxW), fv, Pal.Text, tx, r.Y + 36);
        var fs = F(FUi, 13.5f);
        DrawT(g, Ellipsize(g, sub, fs, maxW), fs, Pal.Muted, tx, r.Y + 64);
    }

    // ---------- Pages de reglages ----------
    void DrawSettings(Graphics g, Page p)
    {
        float x = 80, y = 116;
        DrawSpaced(g, p.Kicker, F(FDisplaySemi, 14.5f), Pal.Accent, x + 2, y - 6, 5.5f);
        DrawT(g, p.Title, F(FDisplay, 52, FontStyle.Bold), Pal.Text, x - 3, y + 18);
        float pw = Math.Max(560, Math.Min(660, LW - 600));
        DrawWrap(g, p.Desc, F(FUi, 15.5f), Pal.Soft, new RectangleF(x, y + 86, pw, 48));

        const float top = 262;
        float rowH = p.Items.Count <= 7 ? 54 : p.Items.Count <= 9 ? 44 : p.Items.Count == 10 ? 39 : 36; // pages longues : lignes resserrees
        var panel = new RectangleF(x, top, pw, p.Items.Count * rowH + 16);
        for (int i = 0; i < p.Items.Count; i++) p.Items[i].Bounds = new RectangleF(panel.X + 8, panel.Y + 8 + i * rowH, panel.Width - 16, rowH);
        FillR(g, panel, 20, Color.FromArgb(214, 14, 17, 21));
        StrokeR(g, panel, 20, Hair, 1);

        if (p.Focus >= p.Items.Count) p.Focus = 0;
        var target = p.Items[p.Focus].Bounds;
        if (focusSnap || captureMode) { focusRect = target; focusSnap = false; }
        FillR(g, focusRect, 13, Pal.Raised);
        StrokeR(g, Inflate(focusRect, 2), 15, W(Color.White, 0.9f), 2);
        for (int i = 0; i < p.Items.Count; i++)
        {
            if (i > 0 && i != p.Focus && i - 1 != p.Focus)
                using (var pen = new Pen(A(Color.FromArgb(14, 255, 255, 255)), 1)) g.DrawLine(pen, p.Items[i].Bounds.X + 18, p.Items[i].Bounds.Y, p.Items[i].Bounds.Right - 18, p.Items[i].Bounds.Y);
            DrawRow(g, p.Items[i], p.Items[i].Bounds, i == p.Focus);
        }

        var fi = p.Items[p.Focus];
        string hint = fi.Enabled || fi.DisabledHint == null ? fi.Hint : fi.DisabledHint;
        if (!string.IsNullOrEmpty(hint))
        {
            Glyph(g, fi.Enabled ? G.Info : G.Warn, 14, fi.Enabled ? Pal.Accent : Pal.Error, new RectangleF(x + 4, panel.Bottom + 16, 18, 20));
            DrawWrap(g, hint, F(FUi, 14f), Pal.Soft, new RectangleF(x + 32, panel.Bottom + 16, pw - 40, 60));
        }

        float sx = panel.Right + 40, sw = LW - 80 - sx;
        if (sw >= 300)
        {
            var side = new RectangleF(sx, top, sw, p.Side == 3 ? 360 : p.Side == 4 ? 410 : Math.Min(440, 702 - top));
            if (p.Side == 1) SideRender(g, side); else if (p.Side == 2) SidePad(g, side); else if (p.Side == 3) SideState(g, side);
            else if (p.Side == 4) SideXbox(g, side); else if (p.Side == 5) SideMods(g, side); else if (p.Side == 6) SideShots(g, side);
        }
    }

    void DrawRow(Graphics g, Item it, RectangleF r, bool focused)
    {
        bool en = it.Enabled;
        var ai = it as ActionItem;
        Color lc = !en ? Pal.Dim : ai != null && ai.Danger ? Pal.Error : Pal.Text;
        float tx = r.X + 20;
        if (ai != null && ai.Glyph != null)
        {
            Glyph(g, ai.Glyph, 16, ai.Danger ? Pal.Error : focused ? Pal.Accent : Pal.Muted, new RectangleF(tx, r.Y, 22, r.Height));
            tx += 36;
        }
        var fl = F(FUiSemi, 16f);
        DrawTV(g, it.Label, fl, lc, tx, r);
        float right = r.Right - 18;

        var c = it as ChoiceItem;
        if (c != null)
        {
            float cw = 290; var area = new RectangleF(right - cw, r.Y, cw, r.Height);
            it.ZoneA = new RectangleF(area.X, r.Y, 44, r.Height); it.ZoneB = new RectangleF(area.Right - 44, r.Y, 44, r.Height);
            Color ac = !en ? W(Pal.Dim, 0.5f) : focused ? Pal.Text : Pal.Dim;
            Glyph(g, G.Left, 12, ac, it.ZoneA); Glyph(g, G.Right, 12, ac, it.ZoneB);
            var fv = F(FUiSemi, 15f);
            bool dots = c.Options.Count <= 8;
            var vr = new RectangleF(area.X + 44, r.Y - (dots ? 4 : 0), area.Width - 88, r.Height);
            DrawTCenter(g, Ellipsize(g, c.Text, fv, vr.Width), fv, en ? Pal.Text : Pal.Dim, vr);
            if (dots)
            {
                float dw = 12, gap = 4, tw = c.Options.Count * dw + (c.Options.Count - 1) * gap, dx = area.X + (area.Width - tw) / 2;
                for (int i = 0; i < c.Options.Count; i++)
                    FillR(g, new RectangleF(dx + i * (dw + gap), r.Bottom - 13, dw, 3), 1.5f, i == c.Index ? (en ? Pal.Accent : Pal.Dim) : Color.FromArgb(40, 255, 255, 255));
            }
            return;
        }
        var t = it as ToggleItem;
        if (t != null)
        {
            var sw = new RectangleF(right - 52, r.Y + (r.Height - 28) / 2, 52, 28);
            float k = t.Anim;
            FillR(g, sw, 14, en ? Mix(Pal.Track, Pal.Accent, k) : W(Pal.Track, 0.6f));
            float d = 22, kx = sw.X + 3 + k * (sw.Width - 6 - d);
            FillCircle(g, kx + d / 2, sw.Y + 14, d / 2, en ? Mix(Hex(0xAEB4BD), Color.White, k) : Pal.Dim);
            var fs = F(FUi, 14f);
            DrawTRight(g, t.Value ? "Activé" : "Désactivé", fs, en ? Pal.Muted : Pal.Dim, sw.X - 14, r);
            return;
        }
        var s = it as SliderItem;
        if (s != null)
        {
            var fv = F(FUiSemi, 15f);
            float tw = 210, valW = 62;
            var tr = new RectangleF(right - valW - 20 - tw, r.Y + r.Height / 2 - 2, tw, 4);
            it.ZoneA = tr;
            float f = (s.Value - s.Min) / (float)(s.Max - s.Min);
            FillR(g, tr, 2, Pal.Track);
            FillR(g, new RectangleF(tr.X, tr.Y, Math.Max(4, tr.Width * f), 4), 2, en ? Pal.Accent : Pal.Dim);
            float kx = tr.X + f * tr.Width;
            if (focused && en) FillCircle(g, kx, tr.Y + 2, 15, W(Pal.Accent, 0.22f));
            FillCircle(g, kx, tr.Y + 2, 9, en ? Color.White : Pal.Dim);
            DrawTRight(g, s.Value + s.Suffix, fv, en ? Pal.Text : Pal.Dim, right, r);
            return;
        }
        if (ai != null)
        {
            Glyph(g, G.Right, 12, focused ? Pal.Text : Pal.Dim, new RectangleF(right - 20, r.Y, 20, r.Height));
            if (ai.Detail != null)
            {
                var fd = F(FUi, 13.5f);
                float maxW = right - 34 - (tx + Measure(g, it.Label, fl).Width + 30);
                if (maxW > 60) DrawTRight(g, Ellipsize(g, ai.Detail(), fd, maxW, true), fd, Pal.Muted, right - 34, r);
            }
        }
    }

    static Color Hex(int rgb) { return Pal.Hex(rgb); }

    void DrawPanel(Graphics g, RectangleF r, string title)
    {
        FillR(g, r, 20, Color.FromArgb(200, 14, 17, 21));
        StrokeR(g, r, 20, Hair, 1);
        DrawSpaced(g, title, F(FMono, 11f), Pal.Label, r.X + 26, r.Y + 24, 2.4f);
    }

    void KeyValue(Graphics g, RectangleF r, float y, string k, string v)
    {
        var fk = F(FUi, 14.5f); var fv = F(FUiSemi, 14.5f);
        DrawT(g, k, fk, Pal.Muted, r.X + 26, y);
        DrawT(g, v, fv, Pal.Text, r.Right - 26 - Measure(g, v, fv).Width, y);
    }

    void Divider(Graphics g, RectangleF r, float y)
    {
        using (var pen = new Pen(A(Color.FromArgb(18, 255, 255, 255)), 1)) g.DrawLine(pen, r.X + 26, y, r.Right - 26, y);
    }

    void SideRender(Graphics g, RectangleF r)
    {
        DrawPanel(g, r, "APERÇU DU RENDU");
        var gs = GameSize(); int m = Mult();
        float x = r.X + 26, y = r.Y + 60;
        var fl = F(FMono, 10.5f); var fb = F(FDisplaySemi, 36);
        DrawSpaced(g, "INTERFACE DU JEU", fl, Pal.Label, x, y, 1.8f);
        DrawT(g, gs.Width + " × " + gs.Height, fb, Pal.Text, x - 2, y + 16);
        Glyph(g, G.Down, 14, Pal.Accent, new RectangleF(x, y + 64, 18, 22));
        DrawSpaced(g, DgvActive ? "3D CALCULÉE EN" : "3D (SANS DGVOODOO2)", fl, Pal.Label, x, y + 94, 1.8f);
        using (var lg = new LinearGradientBrush(new RectangleF(x, y + 112, 10, 44), A(Pal.AccentLight), A(Pal.AccentDeep), 90f))
        { lg.WrapMode = WrapMode.TileFlipXY; g.DrawString((gs.Width * m) + " × " + (gs.Height * m), fb, lg, x - 2, y + 110, SF); }
        y += 172; Divider(g, r, y); y += 16;
        KeyValue(g, r, y, "Anticrénelage", DgvActive ? aa.Text : "Désactivé"); y += 30;
        KeyValue(g, r, y, "Filtrage", DgvActive ? filter.Text : "Choix du jeu"); y += 30;
        KeyValue(g, r, y, "Réduction", DgvActive ? resample.Text : "Aucune"); y += 30;
        KeyValue(g, r, y, "Images/s", DgvActive && fps.Value != "0" ? fps.Text + " max" : "Sans limite"); y += 30;
        KeyValue(g, r, y, "Synchro verticale", vsync.Value ? "Activée" : "Désactivée"); y += 30;
        KeyValue(g, r, y, "Langue", lang.Value == "frt" ? "Français" : "Anglais");
    }

    void SidePad(Graphics g, RectangleF r)
    {
        DrawPanel(g, r, "BOUTONS DE LA MANETTE");
        float x = r.X + 26, y = r.Y + 52;
        var ft = F(FUi, 13f);
        float chipW = PadMapper.Layout.Max(l => PadChipWidthSmall(g, l[0]));
        foreach (var l in PadMapper.Layout)
        {   // pastilles alignees a droite de leur colonne, collees au texte
            string chip = l[0];
            PadChipSmall(g, x + chipW - PadChipWidthSmall(g, chip), y + 9, chip);
            float tx = x + chipW + 12;
            DrawT(g, Ellipsize(g, l[2], ft, r.Right - 22 - tx), ft, Pal.Soft, tx, y + 9 - ft.GetHeight(g) / 2);
            y += 19f;
        }
        var fn = F(FUi, 12.5f);
        DrawT(g, Ellipsize(g, "Menus du jeu : stick droit = curseur, RT = clic.", fn, r.Width - 52), fn, Pal.Muted, x, y + 6);
    }

    float PadChipWidthSmall(Graphics g, string s)
    {
        if (s.Length == 1) return 17;
        return Measure(g, s, F(FMono, 9.5f, FontStyle.Bold)).Width + 12;
    }
    void PadChipSmall(Graphics g, float x, float cy, string s)
    {
        if (s.Length == 1) { PadChip(g, x, cy, s, 17); return; }
        var f = F(FMono, 9.5f, FontStyle.Bold);
        var rr = new RectangleF(x, cy - 8.5f, Measure(g, s, f).Width + 12, 17);
        FillR(g, rr, 5, Color.FromArgb(10, 255, 255, 255)); StrokeR(g, rr, 5, Color.FromArgb(80, 255, 255, 255), 1f);
        DrawTCenter(g, s, f, Pal.Soft, rr);
    }

    void SideState(Graphics g, RectangleF r)
    {
        if (time - stateCheck > 1 || captureMode)
        {   // verifications disque au plus une fois par seconde
            stateCheck = time;
            stExe = File.Exists(Path.Combine(Sys, "RavenShield.exe"));
            stProfile = File.Exists(ProfilePath);
            stDgv = File.Exists(Path.Combine(Sys, "D3D8.dll"));
            stBackup = Directory.Exists(BackupDir);
        }
        DrawPanel(g, r, "ÉTAT DU JEU");
        float y = r.Y + 58;
        var rows = new[] {
            new { Ok = stExe ? 1 : 2, K = "Jeu", V = stExe ? "Trouvé" : "Introuvable" },
            new { Ok = stProfile ? 1 : 0, K = "Profil joueur", V = stProfile ? "Trouvé" : "Pas encore créé" },
            new { Ok = stDgv ? 1 : 0, K = "dgVoodoo2 dans le jeu", V = stDgv ? "Installé" : "Non installé" },
            new { Ok = langAvailable ? 1 : 0, K = "Textes français", V = langAvailable ? "Disponibles" : "Absents" },
            new { Ok = stBackup ? 1 : 0, K = "Sauvegarde d'origine", V = stBackup ? "Présente" : "Pas encore faite" } };
        var fk = F(FUi, 14.5f); var fv = F(FUiSemi, 14.5f);
        foreach (var row in rows)
        {
            FillCircle(g, r.X + 30, y + 10, 4, row.Ok == 1 ? Pal.Success : row.Ok == 2 ? Pal.Error : Pal.Dim);
            DrawT(g, row.K, fk, Pal.Muted, r.X + 44, y);
            DrawT(g, row.V, fv, Pal.Text, r.Right - 26 - Measure(g, row.V, fv).Width, y);
            y += 31;
        }
        y += 6; Divider(g, r, y); y += 22;
        DrawSpaced(g, "TEMPS DE JEU", F(FMono, 10.5f), Pal.Label, r.X + 26, y, 1.8f);
        DrawT(g, playSeconds < 60 ? "0 min" : Duration(playSeconds), F(FDisplaySemi, 36), Pal.Text, r.X + 24, y + 16);
        DrawT(g, launches + (launches > 1 ? " parties lancées" : " partie lancée") + " depuis ce lanceur", F(FUi, 13.5f), Pal.Muted, r.X + 26, y + 66);
    }

    // ---------- Dialogue ----------
    void DrawDialog(Graphics g)
    {
        using (var b = new SolidBrush(Color.FromArgb(175, 3, 4, 6))) g.FillRectangle(b, 0, 0, LW, LH);
        var d = dialog;
        float w = 540;
        var fT = F(FDisplaySemi, 27); var fB = F(FUi, 15.5f); var fBtn = F(FUiSemi, 15.5f);
        float th = g.MeasureString(d.Text, fB, new SizeF(w - 64, 1000), SF).Height;
        float h = 30 + 40 + 12 + th + 30 + 48 + 28;
        var r = new RectangleF((LW - w) / 2, (LH - h) / 2, w, h);
        for (int i = 1; i <= 6; i++) FillR(g, Inflate(r, i * 4), 22 + i * 4, Color.FromArgb(14, 0, 0, 0));
        FillR(g, r, 22, Hex(0x12151A));
        StrokeR(g, r, 22, Color.FromArgb(26, 255, 255, 255), 1);
        Color tint = d.Danger ? Pal.Error : Pal.Accent;
        var ic = new RectangleF(r.X + 32, r.Y + 32, 36, 36);
        FillR(g, ic, 10, W(tint, 0.15f)); Glyph(g, d.Danger ? G.Warn : G.Info, 17, tint, ic);
        DrawTV(g, d.Title, fT, Pal.Text, ic.Right + 14, ic);
        DrawWrap(g, d.Text, fB, Pal.Soft, new RectangleF(r.X + 32, r.Y + 30 + 40 + 12, w - 64, th + 4));
        if (d.Rects.Length != d.Buttons.Length) d.Rects = new RectangleF[d.Buttons.Length];
        float bx = r.Right - 32, by = r.Bottom - 28 - 48;
        for (int i = 0; i < d.Buttons.Length; i++)
        {
            float bw = Math.Max(124, Measure(g, d.Buttons[i], fBtn).Width + 52);
            var br = new RectangleF(bx - bw, by, bw, 48); d.Rects[i] = br; bx -= bw + 12;
            bool f = d.Focus == i, hv = hover == "dlg" + i;
            if (i == 0) FillR(g, br, 24, hv ? Mix(tint, Color.White, 0.15f) : tint);
            else { FillR(g, br, 24, hv ? Color.FromArgb(60, 255, 255, 255) : Color.FromArgb(14, 255, 255, 255)); StrokeR(g, br, 24, Color.FromArgb(50, 255, 255, 255), 1.2f); }
            if (f) StrokeR(g, Inflate(br, 4), 28, Color.White, 2.5f);
            DrawTCenter(g, d.Buttons[i], fBtn, i == 0 ? Pal.Ink : Pal.Text, br);
        }
    }

    // ---------- Captures (verification du rendu sans lancer le jeu) ----------
    static void RunCapture(string dir)
    {
        Directory.CreateDirectory(dir);
        using (var f = new LauncherForm(true))
        {
            f.SetArt(LoadArt(f.background.Value, Path.Combine(f.gameDir, "maps")));
            var sz = new Size(1280, 760);
            for (int p = 0; p < f.pages.Count; p++) { f.SetPage(p); f.Snap(sz, Path.Combine(dir, "page" + p + ".png")); }
            f.SetPage(0); f.usingPad = true; f.homeRow = 1; f.homeCol = 1; f.Snap(sz, Path.Combine(dir, "home_pad.png"));
            f.usingPad = false; f.homeRow = 0; f.homeCol = 0;
            f.Snap(new Size(1920, 1080), Path.Combine(dir, "home_1080.png"));
            f.SetFull(true);
            f.Snap(new Size(1920, 1200), Path.Combine(dir, "home_1610.png"));
            f.Snap(new Size(1024, 768), Path.Combine(dir, "home_43.png"));
            f.Snap(new Size(2560, 1080), Path.Combine(dir, "home_219.png"));
            f.SetPage(PageSystem); f.Snap(new Size(1024, 768), Path.Combine(dir, "system_43.png"));
            f.SetPage(PageShots); f.Snap(new Size(1024, 768), Path.Combine(dir, "shots_43_vide.png"));
            f.SetFull(false);
            f.SetPage(1); f.Snap(new Size(1000, 860), Path.Combine(dir, "page1_fenetre_haute.png"));
            f.SetPage(0);
            bool d0 = f.dirty; double s0 = f.playSeconds; int l0 = f.launches; var t0 = f.lastPlayed;
            f.dirty = true; f.playSeconds = 4320; f.launches = 3; f.lastPlayed = DateTime.Now.AddDays(-1); f.padConnected = true;
            f.Snap(sz, Path.Combine(dir, "home_state.png"));
            f.dirty = d0; f.playSeconds = s0; f.launches = l0; f.lastPlayed = t0; f.padConnected = false;
            f.SetPage(2); f.pages[2].Focus = 7; f.Snap(sz, Path.Combine(dir, "page2_reshade.png"));
            // fenetre des succes : etat reel, puis une progression fictive pour voir les succes obtenus
            f.SetPage(0); f.OpenCard(2); f.Snap(sz, Path.Combine(dir, "succes.png"));
            int m0 = f.campMissions, df0 = f.campDiff;
            f.campMissions = 5; f.campDiff = 2; f.playSeconds = 4320; f.launches = 3; f.xboxLaunches = 1;
            f.Snap(sz, Path.Combine(dir, "succes_progres.png"));
            f.usingPad = true; f.Snap(new Size(1920, 1080), Path.Combine(dir, "succes_1080_pad.png")); f.usingPad = false;
            f.campMissions = m0; f.campDiff = df0; f.playSeconds = s0; f.launches = l0; f.xboxLaunches = 0; f.achOpen = false;
            // captures : images de test tirees des ecrans de chargement
            var tmp = Path.Combine(Path.GetTempPath(), "r6launcher_captures_test");
            Directory.CreateDirectory(tmp);
            var fake = new List<string>();
            foreach (var a in Arts.Take(6))
            {
                var p = Path.Combine(tmp, a.File + ".bmp");
                if (!File.Exists(p)) { var b = LoadArt(a.File, Path.Combine(f.gameDir, "maps")); if (b == null) continue; b.Save(p, ImageFormat.Bmp); b.Dispose(); }
                fake.Add(p);
            }
            f.shots = fake;
            f.shotChoice.Options = fake.Select(p => new Opt(File.GetLastWriteTime(p).ToString("d MMM yyyy · HH:mm", Fr), p)).ToList();
            f.shotChoice.Index = Math.Min(2, fake.Count - 1);
            f.SetPage(PageShots); f.Snap(sz, Path.Combine(dir, "shots.png"));
            f.Snap(new Size(1920, 1080), Path.Combine(dir, "shots_1080.png"));
            f.SetPage(PageSystem); f.pages[PageSystem].Focus = 6;
            f.Confirm("Restaurer le jeu d'origine ?", "Tous les réglages d'origine du jeu sont remis en place et dgVoodoo2 est retiré.", "Restaurer", true, null);
            f.Snap(sz, Path.Combine(dir, "dialog.png"));
        }
    }

    void Snap(Size sz, string path)
    {
        using (var bmp = new Bitmap(sz.Width, sz.Height, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(bmp))
        {
            BuildBackground(sz);
            for (int pass = 0; pass < 2; pass++) // 2 passes : la premiere calcule les zones (onglets, lignes)
            {
                g.ResetTransform(); g.CompositingMode = CompositingMode.SourceCopy; g.DrawImageUnscaled(bgCache, 0, 0);
                g.CompositingMode = CompositingMode.SourceOver;
                Render(g, sz);
            }
            bmp.Save(path, ImageFormat.Png);
        }
    }
}
