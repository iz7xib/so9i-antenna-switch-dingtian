// Commutatore antenne SO9I 6x1 tramite scheda relè Dingtian.
// La selezione usa "Input Mutual Control" della scheda: un solo comando accende
// il relè dell'antenna scelta e la scheda spegne da sola gli altri.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

public class DingtianBoard
{
    private readonly string baseUrl;
    private readonly string user;
    private readonly string pass;
    private string cookie;
    private readonly object sync = new object();

    public DingtianBoard(string host, string user, string pass)
    {
        this.baseUrl = "http://" + host;
        this.user = user;
        this.pass = pass;
    }

    private string Http(string method, string path, string body)
    {
        HttpWebRequest req = (HttpWebRequest)WebRequest.Create(baseUrl + path);
        req.Method = method;
        req.Timeout = 4000;
        req.ReadWriteTimeout = 4000;
        req.AllowAutoRedirect = false;
        req.KeepAlive = false;
        if (cookie != null) req.Headers[HttpRequestHeader.Cookie] = cookie;
        if (body != null)
        {
            byte[] data = Encoding.ASCII.GetBytes(body);
            req.ContentType = "application/json";
            req.ContentLength = data.Length;
            using (Stream s = req.GetRequestStream()) s.Write(data, 0, data.Length);
        }
        using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
        {
            string setCookie = resp.Headers["Set-Cookie"];
            if (setCookie != null)
            {
                Match m = Regex.Match(setCookie, @"session=\d+");
                if (m.Success) cookie = m.Value;
            }
            using (StreamReader sr = new StreamReader(resp.GetResponseStream()))
                return sr.ReadToEnd();
        }
    }

    private void Login()
    {
        cookie = null;
        string r = Http("GET", "/login.cgi?user=" + Uri.EscapeDataString(user) +
                               "&passwd=" + Uri.EscapeDataString(pass) + "&", null);
        if (cookie == null) throw new Exception("Login fallito (utente o password errati?) risposta: " + r);
    }

    private static bool NeedsLogin(string r)
    {
        // Sessione assente o scaduta: risposta vuota/redirect oppure "status":302.
        return !Regex.IsMatch(r, "\"status\"\\s*:") || Regex.IsMatch(r, "\"status\"\\s*:\\s*302");
    }

    private string Call(string method, string path, string body)
    {
        lock (sync)
        {
            if (cookie == null) Login();
            string r = Http(method, path, body);
            if (NeedsLogin(r))
            {
                Login();
                r = Http(method, path, body);
            }
            return r;
        }
    }

    private static int Status(string r)
    {
        Match m = Regex.Match(r, "\"status\"\\s*:\\s*(-?\\d+)");
        return m.Success ? int.Parse(m.Groups[1].Value) : -1;
    }

    /// <summary>Stato dei relè (1 = acceso), letto da /api/v2/relay.cgi.</summary>
    public int[] GetRelays()
    {
        string r = Call("GET", "/api/v2/relay.cgi", null);
        if (Status(r) != 0) throw new Exception("Lettura stato fallita: " + r);
        Match m = Regex.Match(r, "\"on\"\\s*:\\s*\\[([^\\]]*)\\]");
        if (!m.Success) throw new Exception("Risposta inattesa: " + r);
        List<int> list = new List<int>();
        foreach (string p in m.Groups[1].Value.Split(','))
        {
            string t = p.Trim();
            if (t.Length > 0) list.Add(int.Parse(t));
        }
        Match pw = Regex.Match(r, "\"relay_password\"\\s*:\\s*\"?([0-9]*)");
        if (pw.Success) relayPassword = pw.Groups[1].Value;
        return list.ToArray();
    }

    private string relayPassword = "0";

    /// <summary>
    /// Spegne i relè 1..count accesi (antenne tutte a massa sullo switch), con il comando
    /// della pagina "Relay Control": relay_cgi.cgi?type=0&relay=N&on=0. Risposta "&0&0&N&0&".
    /// </summary>
    public void AllOff(int count)
    {
        int[] state = GetRelays();
        for (int i = 0; i < count && i < state.Length; i++)
        {
            if (state[i] == 0) continue;
            RelayOff(i);
        }
    }

    private void RelayOff(int index)
    {
        string path = "/relay_cgi.cgi?type=0&relay=" + index + "&on=0&time=0&pwd=" + Uri.EscapeDataString(relayPassword) + "&";
        lock (sync)
        {
            if (cookie == null) Login();
            string r = Http("GET", path, null);
            // Senza sessione valida la scheda risponde "&302&/&".
            if (!Regex.IsMatch(r, "^&-?\\d+&") || r.StartsWith("&302&"))
            {
                Login();
                r = Http("GET", path, null);
            }
            string[] parts = r.Split('&');
            if (parts.Length < 2 || parts[1] != "0")
                throw new Exception("La scheda ha rifiutato lo spegnimento del relè " + (index + 1) + " risposta: " + r);
        }
    }

    /// <summary>Seleziona l'antenna (0-based) tramite Input Mutual Control.</summary>
    public void SelectAntenna(int index)
    {
        string r = Call("POST", "/api/v2/i_mutual_control_send.cgi",
                        "{\"i\":" + index + ",\"on\":1}");
        if (Status(r) != 0)
            throw new Exception("La scheda ha rifiutato il comando (Input Mutual Control abilitato?) risposta: " + r);
    }
}

