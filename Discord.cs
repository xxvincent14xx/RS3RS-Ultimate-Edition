// Statut Discord (Rich Presence) par le canal local de l'application Discord (\\.\pipe\discord-ipc-N).
// Aucune bibliotheque : trames [opcode int32][longueur int32][JSON UTF-8]. Sans Discord ouvert, rien ne se passe.
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;

class DiscordRpc
{
    readonly string clientId;
    readonly object gate = new object();
    string wanted;          // activite voulue (JSON) ; null = aucune
    bool changed = true;
    volatile bool stop;
    public volatile bool Connected;

    public DiscordRpc(string id)
    {
        clientId = id;
        new Thread(Run) { IsBackground = true, Name = "Discord" }.Start();
    }

    public static bool ValidId(string id)
    {
        if (string.IsNullOrEmpty(id) || id.Length < 17 || id.Length > 20) return false;
        foreach (char c in id) if (c < '0' || c > '9') return false;
        return true;
    }

    public void SetActivity(string details, string state, DateTime start, string largeText)
    {
        var sb = new StringBuilder("{\"details\":").Append(Q(details));
        if (!string.IsNullOrEmpty(state)) sb.Append(",\"state\":").Append(Q(state));
        if (start != DateTime.MinValue)
            sb.Append(",\"timestamps\":{\"start\":").Append(((long)(start.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds).ToString(CultureInfo.InvariantCulture)).Append('}');
        sb.Append(",\"assets\":{\"large_image\":\"logo\",\"large_text\":").Append(Q(largeText)).Append("}}");
        Want(sb.ToString());
    }

    public void Clear() { Want(null); }
    public void Stop() { stop = true; lock (gate) Monitor.PulseAll(gate); }

    void Want(string json)
    {
        lock (gate) { if (json == wanted && !changed) return; wanted = json; changed = true; Monitor.PulseAll(gate); }
    }

    void Run()
    {
        while (!stop)
        {
            NamedPipeClientStream pipe = null;
            int pause = 15000;
            try
            {
                pipe = Connect();
                if (pipe != null)
                {
                    Write(pipe, 0, "{\"v\":1,\"client_id\":" + Q(clientId) + "}");
                    int op; var ready = Read(pipe, out op);
                    if (op == 1 && ready.Contains("\"READY\""))
                    {
                        Connected = true;
                        lock (gate) changed = true; // renvoyer l'etat courant a chaque connexion
                        int nonce = 0;
                        while (!stop)
                        {
                            string json;
                            lock (gate)
                            {
                                if (!changed) Monitor.Wait(gate, 30000);
                                if (stop) break;
                                if (!changed) { if (!pipe.IsConnected) break; continue; }
                                json = wanted; changed = false;
                            }
                            Write(pipe, 1, "{\"cmd\":\"SET_ACTIVITY\",\"args\":{\"pid\":" + Process.GetCurrentProcess().Id +
                                ",\"activity\":" + (json ?? "null") + "},\"nonce\":\"" + (++nonce) + "\"}");
                            Read(pipe, out op);
                            if (op == 2) break; // Discord ferme la connexion
                        }
                    }
                    else pause = 60000; // identifiant d'application refuse
                }
            }
            catch { pause = 5000; }
            finally
            {
                Connected = false;
                if (pipe != null) try { pipe.Dispose(); } catch { }
            }
            if (stop) break;
            lock (gate) Monitor.Wait(gate, pause);
        }
    }

    static NamedPipeClientStream Connect()
    {
        for (int i = 0; i < 10; i++)
        {
            var p = new NamedPipeClientStream(".", "discord-ipc-" + i, PipeDirection.InOut);
            try { p.Connect(250); return p; } catch { p.Dispose(); }
        }
        return null;
    }

    static void Write(Stream s, int op, string json)
    {
        var payload = Encoding.UTF8.GetBytes(json);
        var buf = new byte[8 + payload.Length];
        BitConverter.GetBytes(op).CopyTo(buf, 0);
        BitConverter.GetBytes(payload.Length).CopyTo(buf, 4);
        payload.CopyTo(buf, 8);
        s.Write(buf, 0, buf.Length); s.Flush();
    }

    static string Read(Stream s, out int op)
    {
        var h = ReadN(s, 8);
        op = BitConverter.ToInt32(h, 0); int len = BitConverter.ToInt32(h, 4);
        if (len < 0 || len > (1 << 20)) throw new IOException("trame invalide");
        return Encoding.UTF8.GetString(ReadN(s, len));
    }

    static byte[] ReadN(Stream s, int n)
    {
        var b = new byte[n]; int o = 0;
        while (o < n) { int r = s.Read(b, o, n - o); if (r <= 0) throw new IOException("fermé"); o += r; }
        return b;
    }

    static string Q(string s)
    {
        var sb = new StringBuilder("\"");
        foreach (char c in s ?? "")
        {
            if (c == '"' || c == '\\') sb.Append('\\').Append(c);
            else if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
            else sb.Append(c);
        }
        return sb.Append('"').ToString();
    }
}
