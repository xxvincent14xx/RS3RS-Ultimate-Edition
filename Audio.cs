// Ambiance du lanceur : petits sons de navigation (synthetises, aucun fichier) et musique du menu.
// La musique est lue depuis audio\menu.(wav|mp3|ogg) a cote du lanceur, en boucle, et se coupe pendant la partie.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

partial class LauncherForm
{
    ToggleItem uiSounds; ChoiceItem musicLevel, musicTrack;

    [DllImport("winmm.dll", CharSet = CharSet.Auto)] static extern bool PlaySound(byte[] data, IntPtr mod, uint flags);
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern int mciSendString(string cmd, StringBuilder ret, int len, IntPtr cb);
    const uint SND_ASYNC = 0x1, SND_NODEFAULT = 0x2, SND_MEMORY = 0x4;

    enum Sfx { Move, Select, Back, Tab, Play }
    readonly Dictionary<Sfx, byte[]> sfx = new Dictionary<Sfx, byte[]>();
    double lastSfx;

    void BuildAudio()
    {
        uiSounds = new ToggleItem { Label = "Sons de l'interface", Value = true,
            Hint = "Petits sons quand tu navigues dans le lanceur." };
        musicLevel = new ChoiceItem { Label = "Musique du menu", Changed = () => MusicUpdate(),
            Hint = "Musique de fond du lanceur (fichier audio\\menu dans le dossier du lanceur). Elle se coupe pendant la partie." };
        musicLevel.Options.AddRange(new[] { new Opt("Coupée", "0"), new Opt("Douce", "250"), new Opt("Moyenne", "500"), new Opt("Forte", "850") });
        musicLevel.Index = 1;
        musicLevel.IsEnabled = () => musicTrack.Options.Count > 0;
        musicLevel.DisabledHint = "Aucune musique trouvée : place un fichier menu.wav ou menu.mp3 dans le dossier audio du lanceur.";
        musicTrack = new ChoiceItem { Label = "Morceau du menu", Changed = () => MusicUpdate(),
            Hint = "Les musiques du jeu extraites dans le dossier audio du lanceur. Tu peux y ajouter tes propres fichiers .mp3 ou .wav.",
            IsEnabled = () => musicTrack.Options.Count > 1 && musicLevel.Value != "0",
            DisabledHint = "Un seul morceau disponible, ou musique coupée." };
        LoadMusicTracks();
    }

    // ---------- Sons ----------
    void Sound(Sfx s)
    {
        if (captureMode || uiSounds == null || !uiSounds.Value) return;
        if (s == Sfx.Move && time - lastSfx < 0.045) return; // touche maintenue : pas de crepitement
        lastSfx = time;
        byte[] w;
        if (!sfx.TryGetValue(s, out w)) sfx[s] = w = MakeSfx(s);
        try { PlaySound(w, IntPtr.Zero, SND_ASYNC | SND_MEMORY | SND_NODEFAULT); } catch { }
    }

    // Petites notes douces : sinus avec attaque courte et extinction exponentielle
    static byte[] MakeSfx(Sfx s)
    {
        const int rate = 44100;
        var notes = new List<double[]>(); // frequence, debut (s), duree (s), volume
        switch (s)
        {
            case Sfx.Move: notes.Add(new[] { 1760.0, 0, 0.045, 0.16 }); break;
            case Sfx.Select: notes.Add(new[] { 1318.5, 0, 0.07, 0.22 }); notes.Add(new[] { 1975.5, 0.055, 0.11, 0.2 }); break;
            case Sfx.Back: notes.Add(new[] { 1318.5, 0, 0.06, 0.2 }); notes.Add(new[] { 880.0, 0.05, 0.1, 0.18 }); break;
            case Sfx.Tab: notes.Add(new[] { 1174.7, 0, 0.06, 0.15 }); notes.Add(new[] { 1568.0, 0.03, 0.07, 0.12 }); break;
            case Sfx.Play: notes.Add(new[] { 659.3, 0, 0.35, 0.22 }); notes.Add(new[] { 987.8, 0.07, 0.35, 0.2 }); notes.Add(new[] { 1318.5, 0.14, 0.45, 0.2 }); break;
        }
        double len = 0; foreach (var n in notes) len = Math.Max(len, n[1] + n[2]);
        int count = (int)(len * rate) + 200;
        var buf = new double[count];
        foreach (var n in notes)
        {
            int a = (int)(n[1] * rate), m = (int)(n[2] * rate);
            for (int i = 0; i < m && a + i < count; i++)
            {
                double t = i / (double)rate;
                double env = Math.Min(1, t / 0.004) * Math.Exp(-5.5 * t / n[2]);
                buf[a + i] += n[3] * env * (Math.Sin(2 * Math.PI * n[0] * t) + 0.18 * Math.Sin(4 * Math.PI * n[0] * t));
            }
        }
        var ms = new MemoryStream(); var w = new BinaryWriter(ms);
        w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + count * 2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write(Encoding.ASCII.GetBytes("data")); w.Write(count * 2);
        foreach (var v in buf) w.Write((short)Math.Max(-32767, Math.Min(32767, v * 32767)));
        return ms.ToArray();
    }

    // ---------- Musique ----------
    bool musicOpen, musicPlaying; string musicLoaded; double musicCheck = -10;

    // appele a chaque image : verifie l'etat au plus une fois par seconde
    void MusicTick() { if (time - musicCheck >= 1) { musicCheck = time; MusicUpdate(); } }

    // morceaux disponibles dans audio\ : menu.* d'abord, puis les autres
    List<string> MusicFiles()
    {
        var l = new List<string>();
        try
        {
            var dir = Path.Combine(BaseDir, "audio");
            if (Directory.Exists(dir))
                foreach (var f in Directory.GetFiles(dir))
                {
                    var e = Path.GetExtension(f).ToLowerInvariant();
                    if (e == ".wav" || e == ".mp3" || e == ".wma") l.Add(f);
                }
            l.Sort((a, b) =>
            {
                bool ma = Path.GetFileNameWithoutExtension(a).Equals("menu", StringComparison.OrdinalIgnoreCase);
                bool mb = Path.GetFileNameWithoutExtension(b).Equals("menu", StringComparison.OrdinalIgnoreCase);
                return ma != mb ? (ma ? -1 : 1) : string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
            });
        }
        catch { }
        return l;
    }

    void LoadMusicTracks()
    {
        string cur = musicTrack.Value;
        musicTrack.Options = new List<Opt>();
        int n = 1;
        foreach (var f in MusicFiles())
        {
            var nm = Path.GetFileNameWithoutExtension(f);
            musicTrack.Options.Add(new Opt(nm.Equals("menu", StringComparison.OrdinalIgnoreCase) ? "Thème du menu" : "Thème " + (++n), Path.GetFileName(f)));
        }
        musicTrack.Index = -1; musicTrack.Select(cur);
    }

    string MusicFile()
    {
        var p = musicTrack.Value == "" ? null : Path.Combine(BaseDir, "audio", musicTrack.Value);
        if (p != null && File.Exists(p)) return p;
        var l = MusicFiles(); return l.Count > 0 ? l[0] : null;
    }

    static int Mci(string cmd) { try { return mciSendString(cmd, null, 0, IntPtr.Zero); } catch { return -1; } }

    // joue si le reglage le demande, que le lanceur est visible et qu'aucune partie ne tourne
    void MusicUpdate()
    {
        if (captureMode || musicLevel == null) return;
        int vol; int.TryParse(musicLevel.Value, out vol);
        var file = MusicFile();
        bool want = vol > 0 && file != null && WindowState != System.Windows.Forms.FormWindowState.Minimized && !GameRunning() && System.Diagnostics.Process.GetProcessesByName("xemu").Length == 0;
        if (want && (!musicOpen || musicLoaded != file))
        {
            MusicClose();
            if (Mci("open \"" + file + "\" type mpegvideo alias r6music") == 0) { musicOpen = true; musicLoaded = file; }
        }
        if (!musicOpen) return;
        if (want)
        {
            Mci("setaudio r6music volume to " + vol);
            if (!musicPlaying) { Mci("play r6music repeat"); musicPlaying = true; }
        }
        else if (musicPlaying) { Mci("pause r6music"); musicPlaying = false; }
    }

    void MusicClose()
    {
        if (!musicOpen) return;
        Mci("stop r6music"); Mci("close r6music");
        musicOpen = musicPlaying = false; musicLoaded = null;
    }
}
