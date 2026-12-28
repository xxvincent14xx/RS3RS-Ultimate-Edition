// Traducteur manette Xbox (XInput) -> clavier/souris pour Rainbow Six 3 Gold.
// Le moteur du jeu (2003) ne gere ni les gachettes separees ni la croix : on envoie donc au jeu
// les touches et la souris de TES raccourcis (lus dans Save\Profiles\user.ini).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

class PadMapper
{
    // ---------- XInput ----------
    [StructLayout(LayoutKind.Sequential)]
    struct XGAMEPAD { public ushort wButtons; public byte bLeftTrigger, bRightTrigger; public short sThumbLX, sThumbLY, sThumbRX, sThumbRY; }
    [StructLayout(LayoutKind.Sequential)]
    struct XSTATE { public uint dwPacketNumber; public XGAMEPAD Gamepad; }
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")] static extern uint XInputGetState14(uint i, out XSTATE s);
    [DllImport("xinput9_1_0.dll", EntryPoint = "XInputGetState")] static extern uint XInputGetState910(uint i, out XSTATE s);
    static bool use14 = true;
    static bool GetState(uint i, out XSTATE s)
    {
        if (use14) { try { return XInputGetState14(i, out s) == 0; } catch (DllNotFoundException) { use14 = false; } }
        return XInputGetState910(i, out s) == 0;
    }

    const ushort DPAD_UP = 0x0001, DPAD_DOWN = 0x0002, DPAD_LEFT = 0x0004, DPAD_RIGHT = 0x0008, START = 0x0010, BACK = 0x0020,
                 LTHUMB = 0x0040, RTHUMB = 0x0080, LB = 0x0100, RB = 0x0200, BTN_A = 0x1000, BTN_B = 0x2000, BTN_X = 0x4000, BTN_Y = 0x8000;

    // ---------- SendInput ----------
    [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Explicit)] struct INPUTUNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
    [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public INPUTUNION u; }
    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint mapType);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

    const uint KEYEVENTF_EXTENDEDKEY = 1, KEYEVENTF_KEYUP = 2, KEYEVENTF_SCANCODE = 8;
    const uint MOUSE_MOVE = 1, LDOWN = 2, LUP = 4, RDOWN = 8, RUP = 0x10, MDOWN = 0x20, MUP = 0x40, WHEEL = 0x800;

    static void Send(INPUT i) { SendInput(1, new[] { i }, Marshal.SizeOf(typeof(INPUT))); }
    static void MouseMove(int dx, int dy) { var i = new INPUT { type = 0 }; i.u.mi.dx = dx; i.u.mi.dy = dy; i.u.mi.dwFlags = MOUSE_MOVE; Send(i); }
    static void MouseFlag(uint f, uint data = 0) { var i = new INPUT { type = 0 }; i.u.mi.dwFlags = f; i.u.mi.mouseData = data; Send(i); }
    static readonly HashSet<int> Extended = new HashSet<int> { 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0x2D, 0x2E, 0xA3, 0xA5 };
    static void Key(int vk, bool down)
    {
        var i = new INPUT { type = 1 };
        i.u.ki.wVk = (ushort)vk; i.u.ki.wScan = (ushort)MapVirtualKey((uint)vk, 0);
        i.u.ki.dwFlags = KEYEVENTF_SCANCODE | (down ? 0 : KEYEVENTF_KEYUP) | (Extended.Contains(vk) ? KEYEVENTF_EXTENDEDKEY : 0);
        Send(i);
    }

    // ---------- Noms de touches Unreal -> code Windows ----------
    static int UeKeyToVk(string k)
    {
        if (k.Length == 1 && char.IsLetterOrDigit(k[0])) return char.ToUpperInvariant(k[0]);
        switch (k.ToLowerInvariant())
        {
            case "leftmouse": return -1; case "rightmouse": return -2; case "middlemouse": return -3;
            case "mousewheelup": return -4; case "mousewheeldown": return -5;
            case "space": return 0x20; case "escape": return 0x1B; case "tab": return 0x09; case "enter": return 0x0D; case "backspace": return 0x08;
            case "shift": return 0x10; case "ctrl": return 0x11; case "alt": return 0x12;
            case "up": return 0x26; case "down": return 0x28; case "left": return 0x25; case "right": return 0x27;
            case "pageup": return 0x21; case "pagedown": return 0x22; case "home": return 0x24; case "end": return 0x23;
            case "insert": return 0x2D; case "delete": return 0x2E;
            case "comma": return 0xBC; case "period": return 0xBE; case "tilde": return 0xC0; case "semicolon": return 0xBA;
            case "leftbracket": return 0xDB; case "rightbracket": return 0xDD; case "slash": return 0xBF; case "backslash": return 0xDC;
            case "equals": return 0xBB; case "minus": return 0xBD; case "singlequote": return 0xDE;
        }
        var m = Regex.Match(k, @"^F(\d{1,2})$", RegexOptions.IgnoreCase); if (m.Success) return 0x6F + int.Parse(m.Groups[1].Value);
        m = Regex.Match(k, @"^NumPad(\d)$", RegexOptions.IgnoreCase); if (m.Success) return 0x60 + int.Parse(m.Groups[1].Value);
        return 0;
    }

    // ---------- Schema des boutons (action du jeu) ----------
    // Affiche dans le lanceur : bouton, action du jeu, description
    public static readonly string[][] Layout = {
        new[] { "RT", "PrimaryFire", "Tirer (et cliquer dans les menus)" },
        new[] { "LT", "Zoom", "Viser tant qu'on tient ; appui bref = zoom fixe (cran suivant)" },
        new[] { "LB / RB", "PeekLeft/PeekRight", "Se pencher à gauche / à droite" },
        new[] { "A", "Action", "Action (portes, échelles, otages) ; maintenu = roue d'action, choix au stick gauche ; valider" },
        new[] { "B", "LowerPosture", "S'abaisser (accroupi, couché) ; retour" },
        new[] { "Y", "RaisePosture", "Se relever" },
        new[] { "X", "Reload", "Recharger" },
        new[] { "Croix ↑ ↓", "PrimaryWeapon/SecondaryWeapon", "Arme principale / secondaire" },
        new[] { "Croix ← →", "GadgetOne/GadgetTwo", "Gadget 1 / gadget 2" },
        new[] { "L3 / R3", "ToggleNightVision/ChangeRateOfFire", "Vision nocturne / mode de tir" },
        new[] { "View", "ToggleMap", "Carte (appui court)" },
        new[] { "View + A B X Y", "GoCode…", "Codes Go Alpha, Bravo, Charlie, Zulu" },
        new[] { "View + ↑", "ToggleAllTeamsHold", "Toutes les équipes en attente" },
        new[] { "View + ← →", "PreviousTeam/NextTeam", "Équipe précédente / suivante" },
        new[] { "Menu", "Menu", "Menu pause" },
        new[] { "Stick gauche", "Move…", "Se déplacer (poussé loin = courir)" },
        new[] { "Stick droit", "souris", "Regarder / déplacer le curseur" },
    };

    // ---------- Etat ----------
    readonly Dictionary<string, int> bind = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, bool> held = new Dictionary<string, bool>();
    bool running; // course au stick gauche (avec hysteresis)
    public double Sensitivity = 9;   // 1..20
    public bool InvertY;
    volatile bool stop;
    Thread thread;
    double accX, accY;

    public PadMapper(string profilePath)
    {
        LoadBindings(profilePath);
    }

    public static bool ControllerConnected() { XSTATE s; for (uint i = 0; i < 4; i++) if (GetState(i, out s)) return true; return false; }

    // Lecture brute pour la navigation dans le lanceur (index 0..3)
    public static bool ReadPad(int index, out ushort buttons, out short lx, out short ly)
    {
        XSTATE s; buttons = 0; lx = ly = 0;
        try { if (!GetState((uint)index, out s)) return false; } catch { return false; }
        buttons = s.Gamepad.wButtons; lx = s.Gamepad.sThumbLX; ly = s.Gamepad.sThumbLY;
        return true;
    }

    void LoadBindings(string path)
    {
        // valeurs par defaut du jeu (clavier AZERTY detecte par le jeu ou non, on lit le profil s'il existe)
        var defaults = new Dictionary<string, string> {
            {"PrimaryFire","LeftMouse"},{"Zoom","Shift"},{"PeekLeft","A"},{"PeekRight","E"},{"Action","Space"},{"LowerPosture","X"},
            {"RaisePosture","C"},{"Reload","R"},{"PrimaryWeapon","1"},{"SecondaryWeapon","2"},{"GadgetOne","3"},{"GadgetTwo","4"},
            {"ToggleNightVision","5"},{"ChangeRateOfFire","B"},{"ToggleMap","G"},{"Menu","Escape"},{"MoveForward","Z"},{"MoveBackward","S"},
            {"StrafeLeft","Q"},{"StrafeRight","D"},{"Run","RightMouse"},
            {"GoCodeAlpha","J"},{"GoCodeBravo","K"},{"GoCodeCharlie","L"},{"GoCodeZulu","Comma"},
            {"ToggleAllTeamsHold","H"},{"NextTeam","PageUp"},{"PreviousTeam","PageDown"} };
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (File.Exists(path))
        {
            bool inInput = false;
            foreach (var raw in File.ReadAllLines(path, Encoding.Default))
            {
                var line = raw.Trim();
                if (line.StartsWith("[")) { inInput = line.Equals("[Engine.Input]", StringComparison.OrdinalIgnoreCase); continue; }
                if (!inInput || line.StartsWith("Aliases")) continue;
                int eq = line.IndexOf('='); if (eq <= 0 || eq == line.Length - 1) continue;
                var key = line.Substring(0, eq).Trim(); var action = line.Substring(eq + 1).Trim();
                if (key.StartsWith("Joy", StringComparison.OrdinalIgnoreCase)) continue;
                if (!found.ContainsKey(action)) found[action] = key;
            }
        }
        foreach (var kv in defaults)
        {
            string k; if (!found.TryGetValue(kv.Key, out k)) k = kv.Value;
            int vk = UeKeyToVk(k); if (vk != 0) bind[kv.Key] = vk;
        }
        bind["MenuClick"] = -1;   // clic gauche
        bind["MenuBack"] = 0x1B;  // Echap
    }

    void Press(string action, bool down)
    {
        bool was; held.TryGetValue(action, out was);
        if (was == down) return;
        held[action] = down;
        int vk; if (!bind.TryGetValue(action, out vk)) return;
        switch (vk)
        {
            case -1: MouseFlag(down ? LDOWN : LUP); break;
            case -2: MouseFlag(down ? RDOWN : RUP); break;
            case -3: MouseFlag(down ? MDOWN : MUP); break;
            case -4: if (down) MouseFlag(WHEEL, 120); break;
            case -5: if (down) MouseFlag(WHEEL, unchecked((uint)-120)); break;
            default: Key(vk, down); break;
        }
    }

    void ReleaseAll() { running = false; foreach (var a in new List<string>(held.Keys)) Press(a, false); }

    static bool GameInFront()
    {
        uint pid; GetWindowThreadProcessId(GetForegroundWindow(), out pid);
        try { return Process.GetProcessById((int)pid).ProcessName.Equals("RavenShield", StringComparison.OrdinalIgnoreCase); } catch { return false; }
    }

    static double Stick(short v, double dead)
    {
        double x = v / 32767.0; if (x < -1) x = -1;
        double a = Math.Abs(x); if (a < dead) return 0;
        return Math.Sign(x) * (a - dead) / (1 - dead);
    }

    // Demarre la traduction ; s'arrete toute seule quand le jeu est ferme.
    public void Start(Action<string> status)
    {
        stop = false;
        thread = new Thread(() => Run(status)) { IsBackground = true, Name = "PadMapper" };
        thread.Start();
    }
    public void Stop() { stop = true; }

    void Run(Action<string> status)
    {
        var watch = Stopwatch.StartNew(); bool seenGame = false; var lastSeen = Stopwatch.StartNew();
        status("Manette : en attente du jeu…");
        while (!stop)
        {
            bool gameRunning = Process.GetProcessesByName("RavenShield").Length > 0;
            if (gameRunning) { if (!seenGame) status("Manette active."); seenGame = true; lastSeen.Restart(); }
            else if ((seenGame && lastSeen.Elapsed.TotalSeconds > 15) || (!seenGame && watch.Elapsed.TotalSeconds > 120)) break;

            XSTATE st; uint idx = 0; bool ok = false;
            for (; idx < 4; idx++) if (GetState(idx, out st)) { ok = true; Tick(st.Gamepad); break; }
            if (!ok) ReleaseAll();
            Thread.Sleep(8);
        }
        ReleaseAll();
        status("Manette : arrêtée (jeu fermé).");
    }

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int l, t, r, b; }
    [DllImport("user32.dll")] static extern bool GetClipCursor(out RECT r);

    // Menus : les ecrans de menu du jeu tournent en 640x480 (souris limitee a 640x480).
    // Le menu pause, lui, garde la resolution de jeu : on le suit grace au bouton Start.
    // pauseClose : apres un choix (A ou B) dans le menu pause, on reste en mode menu 4 s, au cas ou une fenetre de confirmation
    // s'ouvre (« Quitter ? ») ; on repasse en mode jeu des que le stick gauche ou une gachette sert, ou au bout du delai.
    bool pauseOpen; int pauseClose; ushort prevButtons;
    // View maintenu = ordres aux equipes ; un appui court sur View seul ouvre la carte
    bool viewCombo; int viewDownAt, mapTap;
    // LT : zoom (voir Tick)
    bool ltDown; int ltDownAt, zoomTap;
    // A : roue d'action au stick gauche (voir Tick)
    int aDownAt; bool wheelOn, wheelDecided;
    bool InMenu()
    {
        RECT r; if (GetClipCursor(out r) && r.r - r.l == 640 && r.b - r.t == 480) { pauseOpen = false; pauseClose = 0; return true; }
        if (pauseOpen && pauseClose != 0 && Environment.TickCount - pauseClose > 0) { pauseOpen = false; pauseClose = 0; }
        return pauseOpen;
    }

    void Tick(XGAMEPAD g)
    {
        if (!GameInFront()) { ReleaseAll(); accX = accY = 0; return; }
        ushort b = g.wButtons;
        ushort pressed = (ushort)(b & ~prevButtons), released = (ushort)(~b & prevButtons); prevButtons = b;
        if ((pressed & START) != 0) { pauseOpen = !pauseOpen; pauseClose = 0; }
        if (pauseOpen && pauseClose != 0 && (Math.Abs((int)g.sThumbLX) > 16000 || Math.Abs((int)g.sThumbLY) > 16000 || g.bLeftTrigger > 60)) { pauseOpen = false; pauseClose = 0; }
        bool menu = InMenu();

        // couche « ordres » : View maintenu en partie
        bool view = (b & BACK) != 0;
        if ((pressed & BACK) != 0) { viewCombo = false; viewDownAt = Environment.TickCount; }
        bool orders = view && !menu;
        const ushort OrderButtons = BTN_A | BTN_B | BTN_X | BTN_Y | DPAD_UP | DPAD_LEFT | DPAD_RIGHT;
        if (orders && (b & OrderButtons) != 0) viewCombo = true;
        Press("GoCodeAlpha", orders && (b & BTN_A) != 0);
        Press("GoCodeBravo", orders && (b & BTN_B) != 0);
        Press("GoCodeCharlie", orders && (b & BTN_X) != 0);
        Press("GoCodeZulu", orders && (b & BTN_Y) != 0);
        Press("ToggleAllTeamsHold", orders && (b & DPAD_UP) != 0);
        Press("PreviousTeam", orders && (b & DPAD_LEFT) != 0);
        Press("NextTeam", orders && (b & DPAD_RIGHT) != 0);
        if ((released & BACK) != 0 && !viewCombo && Environment.TickCount - viewDownAt < 450) mapTap = 4; // appui court : carte
        Press("ToggleMap", mapTap > 0);
        if (mapTap > 0) mapTap--;
        ushort free = orders ? (ushort)(b & ~OrderButtons) : b; // boutons non pris par les ordres

        if (menu)
        {   // A = cliquer (valider), B = retour ; RT clique aussi
            Press("Action", false); Press("LowerPosture", false);
            Press("MenuClick", (b & BTN_A) != 0 || g.bRightTrigger > 60);
            Press("MenuBack", (b & BTN_B) != 0);
            if ((pressed & (BTN_A | BTN_B)) != 0 && pauseOpen) pauseClose = Environment.TickCount + 4000; // un choix ferme en general le menu pause (voir pauseClose)
            Press("PrimaryFire", false);
        }
        else
        {
            Press("MenuClick", false); Press("MenuBack", false);
            Press("PrimaryFire", g.bRightTrigger > 60);
            Press("Action", (free & BTN_A) != 0);
            Press("LowerPosture", (free & BTN_B) != 0);
        }
        // LT : la commande Zoom du jeu est un interrupteur (un appui zoome, le suivant dezoome ; cran suivant sur les fusils de precision),
        // et zoome le perso ne court plus. Appui bref (< 300 ms) = interrupteur, comme avant ; LT tenue = viser tant qu'on tient :
        // au relachement on renvoie Zoom pour revenir a la vue normale.
        bool lt = g.bLeftTrigger > 60;
        if (lt && !ltDown) { ltDown = true; ltDownAt = Environment.TickCount; zoomTap = 3; }
        else if (!lt && ltDown) { ltDown = false; if (Environment.TickCount - ltDownAt >= 300) zoomTap = -3; }
        // envoi d'une pression breve (3 ticks enfonce), la seconde attend que la touche soit relachee
        if (zoomTap > 0) { Press("Zoom", true); zoomTap--; }
        else if (zoomTap < 0) { bool hz; held.TryGetValue("Zoom", out hz); if (hz) Press("Zoom", false); else { zoomTap = 3; } }
        else Press("Zoom", false);
        Press("PeekLeft", (b & LB) != 0);
        Press("PeekRight", (b & RB) != 0);
        Press("RaisePosture", (free & BTN_Y) != 0);
        Press("Reload", (free & BTN_X) != 0);
        Press("PrimaryWeapon", (free & DPAD_UP) != 0);
        Press("SecondaryWeapon", (free & DPAD_DOWN) != 0);
        Press("GadgetOne", (free & DPAD_LEFT) != 0);
        Press("GadgetTwo", (free & DPAD_RIGHT) != 0);
        Press("ToggleNightVision", (b & LTHUMB) != 0);
        Press("ChangeRateOfFire", (b & RTHUMB) != 0);
        Press("Menu", (b & START) != 0);

        // stick gauche : deplacement (touches) en 8 directions, pousse loin = course.
        // Zone morte ronde (pas par axe) : les diagonales comptent autant que les directions droites.
        // La course demarre a 80 % de la course du stick et ne s'arrete que sous 65 % (pas de clignotement
        // quand on tient le stick pres du seuil), et 90 % du stick physique compte deja comme « a fond ».
        double sx = Math.Max(-1, g.sThumbLX / 32767.0), sy = Math.Max(-1, g.sThumbLY / 32767.0);
        double mag = Math.Sqrt(sx * sx + sy * sy);
        double m = mag < 0.22 ? 0 : Math.Min(1, (mag - 0.22) / (0.90 - 0.22));
        // A maintenu en partie : le jeu ouvre la roue d'action (portes : ouvrir, entrebailler, grenade…), qui se choisit
        // a la souris. Le stick gauche pilote alors la souris au lieu du deplacement (le perso ne bouge pas pendant la roue).
        // Seulement si A est tenu au moins 300 ms ET que le stick gauche est au repos a ce moment-la : un appui bref sur A
        // (ouvrir une porte, une echelle) ou A tenu en marchant ne fait pas tourner la camera.
        bool aHeld = !menu && (free & BTN_A) != 0;
        if (!aHeld) { aDownAt = 0; wheelOn = false; }
        else if (aDownAt == 0) { aDownAt = Environment.TickCount; wheelOn = false; wheelDecided = false; }
        else if (!wheelDecided && Environment.TickCount - aDownAt >= 300) { wheelDecided = true; wheelOn = mag < 0.30; }
        bool wheel = aHeld && wheelOn;
        if (wheel)
        {
            double wx = Stick(g.sThumbLX, 0.20), wy = Stick(g.sThumbLY, 0.20);
            accX += wx * Sensitivity * 2.0; accY += -wy * Sensitivity * 2.0;
            m = 0;
        }
        bool moving = m > 0;
        double ux = moving ? sx / mag : 0, uy = moving ? sy / mag : 0; // direction seule
        const double sector = 0.38; // sin(22,5°) : 8 secteurs de 45°
        Press("MoveForward", moving && uy > sector);
        Press("MoveBackward", moving && uy < -sector);
        Press("StrafeLeft", moving && ux < -sector);
        Press("StrafeRight", moving && ux > sector);
        if (m >= 0.80) running = true; else if (m < 0.65) running = false;
        // Le jeu court par defaut et la touche « Run » fait MARCHER tant qu'elle est tenue (verifie en jeu) :
        // on la tient donc quand le stick est peu pousse.
        Press("Run", moving && !running);

        // stick droit : souris avec courbe de reponse
        double rx = Stick(g.sThumbRX, 0.15), ry = Stick(g.sThumbRY, 0.15);
        double speed = Sensitivity * 2.0; // pixels par tick (~120 ticks/s) a fond
        accX += Math.Sign(rx) * Math.Pow(Math.Abs(rx), 1.8) * speed;
        accY += -Math.Sign(ry) * Math.Pow(Math.Abs(ry), 1.8) * speed * (InvertY ? -1 : 1);
        int dx = (int)accX, dy = (int)accY;
        if (dx != 0 || dy != 0) { MouseMove(dx, dy); accX -= dx; accY -= dy; }
    }
}
