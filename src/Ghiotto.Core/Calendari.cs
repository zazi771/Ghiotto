using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Ghiotto.Core;

/// <summary>Un evento letto da un calendario remoto. Le date sono in ora locale.</summary>
public sealed record EventoRemoto(string Id, string Titolo, DateTime Inizio, DateTime? Fine, DateTime Modificato, bool Cancellato);

/// <summary>Un calendario in rete (Google, Outlook/Microsoft) da tenere allineato con l'archivio locale.</summary>
public interface ICalendarioRemoto
{
    /// <summary>"google" o "microsoft": e' anche la Fonte degli appuntamenti importati.</summary>
    string Nome { get; }
    /// <summary>Calendario col link (iCal): si legge soltanto, non ci si scrive.</summary>
    bool SoloLettura => false;
    /// <summary>Quanti giorni all'indietro si leggono OGNI VOLTA (e si tengono allineati) i suoi eventi: in questa finestra un
    /// evento collegato che di la' non c'e' piu' si toglie anche qui. Di solito un mese; il calendario di Thunderbird, che sta
    /// sul computer, anche gli anni passati.</summary>
    int GiorniIndietro => 30;
    /// <summary>Lo storico: quanti giorni all'indietro si vanno a prendere gli eventi vecchi, da far vedere nel calendario e
    /// da trovare ("quando sono andato dal dentista l'anno scorso?"). Si leggono ogni tanto (<see cref="Sincronizzatore.PausaStorico"/>),
    /// non ogni dieci minuti, e quello che e' piu' vecchio di <see cref="GiorniIndietro"/> non si toglie mai solo perche' non
    /// arriva piu' (un calendario in rete puo' smettere di darlo: lo storico qui resta). Uguale a GiorniIndietro = nessuno
    /// storico a parte.</summary>
    int GiorniStorico => GiorniIndietro;
    Task<bool> Collegato();
    /// <summary>Fa l'accesso: apre il browser (con la funzione data) e aspetta la risposta.</summary>
    Task Collega(Func<string, Task> apriBrowser, CancellationToken ct);
    Task<List<EventoRemoto>> Leggi(DateTime da, DateTime a, CancellationToken ct);
    /// <summary>Crea l'evento e restituisce il suo id remoto.</summary>
    Task<string> Crea(Appuntamento a, CancellationToken ct);
    /// <summary>Aggiorna l'evento remoto il cui id e' in a.IdEsterno con titolo, inizio e fine di a.</summary>
    Task Aggiorna(Appuntamento a, CancellationToken ct);
    Task Elimina(string idEsterno, CancellationToken ct);
}

/// <summary>Il calendario non e' (piu') collegato: bisogna rifare l'accesso.</summary>
public sealed class CalendarioNonCollegatoException : Exception
{
    public CalendarioNonCollegatoException(string m) : base(m) { }
}

/// <summary>
/// Base comune: OAuth 2.0 per app installate (codice + PKCE + redirect su loopback), token salvato in un file
/// protetto da una coppia di funzioni (l'app WPF ci mette DPAPI), richieste autenticate con rinnovo automatico.
/// </summary>
public abstract class CalendarioOAuth : ICalendarioRemoto
{
    readonly string fileToken;
    readonly Func<byte[], byte[]> proteggi, sproteggi;
    protected readonly HttpClient Http;
    readonly SemaphoreSlim blocco = new(1, 1);
    Token? token;

    sealed class Token
    {
        public string? RefreshToken { get; set; }
        public string? AccessToken { get; set; }
        public DateTime Scade { get; set; }     // UTC
    }

    protected CalendarioOAuth(string fileToken, Func<byte[], byte[]>? proteggi, Func<byte[], byte[]>? sproteggi, HttpClient? http)
    {
        this.fileToken = fileToken;
        this.proteggi = proteggi ?? (b => b);
        this.sproteggi = sproteggi ?? (b => b);
        Http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
    }

    public abstract string Nome { get; }
    /// <summary>Google e Outlook: anche gli anni passati (chiesto dall'utente il 23 dicembre: "metti storico anche di google e
    /// outlook non solo gli ultimi 30 giorni"), quanti quelli di Thunderbird.</summary>
    public int GiorniStorico => Sincronizzatore.GiorniDiStorico;
    protected abstract string ClientId { get; }
    protected virtual string? ClientSecret => null;
    protected abstract string UrlAutorizzazione { get; }
    protected abstract string UrlToken { get; }
    protected abstract string Scope { get; }
    /// <summary>Prefisso del listener e redirect_uri, dato il numero di porta.</summary>
    protected abstract (string Prefisso, string Redirect) Loopback(int porta);
    protected virtual void ParametriAutorizzazione(Dictionary<string, string> p) { }
    /// <summary>Microsoft vuole lo scope anche nelle richieste al token endpoint.</summary>
    protected virtual bool ScopeNelToken => false;

    /// <summary>Cancella il token salvato (per "scollega").</summary>
    public void Scollega()
    {
        token = null;
        try { File.Delete(fileToken); } catch { }
    }

    Token? CaricaToken()
    {
        if (token != null) return token;
        try
        {
            if (!File.Exists(fileToken)) return null;
            var b = sproteggi(File.ReadAllBytes(fileToken));
            token = JsonSerializer.Deserialize<Token>(b);
        }
        catch { token = null; }
        return token;
    }

    void SalvaToken(Token t)
    {
        token = t;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(fileToken))!);
        var tmp = fileToken + ".tmp";
        File.WriteAllBytes(tmp, proteggi(JsonSerializer.SerializeToUtf8Bytes(t)));
        File.Move(tmp, fileToken, true);
    }

    public async Task<bool> Collegato()
    {
        if (string.IsNullOrEmpty(CaricaToken()?.RefreshToken)) return false;
        try { await AccessToken(false, CancellationToken.None); return true; }
        catch (CalendarioNonCollegatoException) { return false; }
        catch { return true; }   // senza rete: il collegamento c'e', riproveremo
    }

    // ---------------------------------------------------------------- accesso

    static string Base64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    static int PortaLibera()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        try { return ((IPEndPoint)l.LocalEndpoint).Port; }
        finally { l.Stop(); }
    }

    public async Task Collega(Func<string, Task> apriBrowser, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(ClientId)) throw new InvalidOperationException($"Manca il client id per {Nome} nelle impostazioni.");
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var state = Base64Url(RandomNumberGenerator.GetBytes(16));
        var (prefisso, redirect) = Loopback(PortaLibera());

        using var listener = new HttpListener();
        listener.Prefixes.Add(prefisso);
        listener.Start();
        try
        {
            var p = new Dictionary<string, string>
            {
                ["client_id"] = ClientId, ["redirect_uri"] = redirect, ["response_type"] = "code", ["scope"] = Scope,
                ["code_challenge"] = challenge, ["code_challenge_method"] = "S256", ["state"] = state,
            };
            ParametriAutorizzazione(p);
            var url = UrlAutorizzazione + "?" + string.Join("&", p.Select(kv => $"{kv.Key}={Uri.EscapeDataString(kv.Value)}"));
            await apriBrowser(url);

            using var tempo = CancellationTokenSource.CreateLinkedTokenSource(ct);
            tempo.CancelAfter(TimeSpan.FromMinutes(10));
            using var reg = tempo.Token.Register(() => { try { listener.Stop(); } catch { } });

            string? code = null;
            while (code == null)
            {
                HttpListenerContext ctx;
                try { ctx = await listener.GetContextAsync(); }
                catch (Exception) when (tempo.IsCancellationRequested) { ct.ThrowIfCancellationRequested(); throw new TimeoutException("Accesso non completato in tempo."); }

                var q = ctx.Request.QueryString;
                string messaggio; bool fine = true;
                if (q["state"] != state) { messaggio = "Richiesta non valida."; fine = false; }        // es. /favicon.ico
                else if (q["error"] is string err) { messaggio = "Accesso non riuscito: " + err; }
                else { code = q["code"]; messaggio = code != null ? "Fatto! Ghiotto è collegato. Puoi chiudere questa finestra." : "Accesso non riuscito."; }

                var html = Encoding.UTF8.GetBytes($"<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>Ghiotto</title></head>" +
                    $"<body style=\"font-family:sans-serif;font-size:28px;text-align:center;margin-top:80px\">{WebUtility.HtmlEncode(messaggio)}</body></html>");
                ctx.Response.ContentType = "text/html; charset=utf-8";
                ctx.Response.ContentLength64 = html.Length;
                await ctx.Response.OutputStream.WriteAsync(html, tempo.Token);
                ctx.Response.Close();
                if (fine && code == null) throw new InvalidOperationException(messaggio);
            }

            var form = new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code", ["code"] = code, ["redirect_uri"] = redirect,
                ["client_id"] = ClientId, ["code_verifier"] = verifier,
            };
            if (ScopeNelToken) form["scope"] = Scope;
            if (!string.IsNullOrEmpty(ClientSecret)) form["client_secret"] = ClientSecret!;
            var risposta = await ChiediToken(form, ct);
            if (string.IsNullOrEmpty(risposta.RefreshToken)) throw new InvalidOperationException("Il server non ha dato un refresh token.");
            SalvaToken(risposta);
        }
        finally { try { listener.Stop(); } catch { } }
    }

    async Task<Token> ChiediToken(Dictionary<string, string> form, CancellationToken ct)
    {
        using var r = await Http.PostAsync(UrlToken, new FormUrlEncodedContent(form), ct);
        var testo = await r.Content.ReadAsStringAsync(ct);
        JsonNode? j = null;
        try { j = JsonNode.Parse(testo); } catch { }
        if (!r.IsSuccessStatusCode)
        {
            var err = j?["error"]?.GetValue<string>();
            if (err is "invalid_grant" or "unauthorized_client" or "invalid_client" or "interaction_required")
                throw new CalendarioNonCollegatoException($"{Nome}: accesso scaduto o revocato ({err}).");
            throw new HttpRequestException($"{Nome}: token endpoint {(int)r.StatusCode}: {err ?? testo}");
        }
        var t = new Token
        {
            AccessToken = j?["access_token"]?.GetValue<string>(),
            RefreshToken = j?["refresh_token"]?.GetValue<string>(),
            Scade = DateTime.UtcNow.AddSeconds((j?["expires_in"]?.GetValueKind() == JsonValueKind.Number ? j!["expires_in"]!.GetValue<double>() : 3600) - 60),
        };
        if (t.AccessToken == null) throw new HttpRequestException($"{Nome}: risposta del token senza access_token.");
        return t;
    }

    async Task<string> AccessToken(bool forza, CancellationToken ct)
    {
        await blocco.WaitAsync(ct);
        try
        {
            var t = CaricaToken();
            if (string.IsNullOrEmpty(t?.RefreshToken)) throw new CalendarioNonCollegatoException($"{Nome} non è collegato.");
            if (!forza && t!.AccessToken != null && t.Scade > DateTime.UtcNow) return t.AccessToken;
            var form = new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token", ["refresh_token"] = t!.RefreshToken!, ["client_id"] = ClientId,
            };
            if (ScopeNelToken) form["scope"] = Scope;
            if (!string.IsNullOrEmpty(ClientSecret)) form["client_secret"] = ClientSecret!;
            Token nuovo;
            try { nuovo = await ChiediToken(form, ct); }
            catch (CalendarioNonCollegatoException) { Scollega(); throw; }
            nuovo.RefreshToken ??= t.RefreshToken;       // Google non lo rimanda; Microsoft si' (e va tenuto il nuovo)
            SalvaToken(nuovo);
            return nuovo.AccessToken!;
        }
        finally { blocco.Release(); }
    }

    /// <summary>Richiesta autenticata; se il server dice 401 rinnova il token e riprova una volta.</summary>
    protected async Task<HttpResponseMessage> Invia(Func<HttpRequestMessage> crea, CancellationToken ct)
    {
        for (int tentativo = 0; ; tentativo++)
        {
            var at = await AccessToken(tentativo > 0, ct);
            var req = crea();
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", at);
            var r = await Http.SendAsync(req, ct);
            if (r.StatusCode == HttpStatusCode.Unauthorized && tentativo == 0) { r.Dispose(); continue; }
            return r;
        }
    }

    protected async Task<JsonNode> InviaJson(Func<HttpRequestMessage> crea, CancellationToken ct)
    {
        using var r = await Invia(crea, ct);
        var testo = await r.Content.ReadAsStringAsync(ct);
        if (!r.IsSuccessStatusCode) throw new HttpRequestException($"{Nome}: {(int)r.StatusCode} {r.ReasonPhrase}: {Taglia(testo)}", null, r.StatusCode);
        return JsonNode.Parse(testo.Length == 0 ? "{}" : testo) ?? new JsonObject();
    }

    protected static string Taglia(string s) => s.Length > 300 ? s[..300] : s;

    protected static StringContent Json(JsonNode n) => new(n.ToJsonString(), Encoding.UTF8, "application/json");

    public abstract Task<List<EventoRemoto>> Leggi(DateTime da, DateTime a, CancellationToken ct);
    public abstract Task<string> Crea(Appuntamento a, CancellationToken ct);
    public abstract Task Aggiorna(Appuntamento a, CancellationToken ct);
    public abstract Task Elimina(string idEsterno, CancellationToken ct);

    /// <summary>Se l'appuntamento non ha fine: un'ora.</summary>
    protected static DateTime FineDi(Appuntamento a) => a.Fine is DateTime f && f > a.Inizio ? f : a.Inizio.AddHours(1);
}

/// <summary>Google Calendar (API v3), calendario principale. Id evento passato in Appuntamento.IdEsterno per Aggiorna.</summary>
public sealed class CalendarioGoogle : CalendarioOAuth
{
    const string Api = "https://www.googleapis.com/calendar/v3/calendars/primary/events";
    readonly Impostazioni imp;

    public CalendarioGoogle(Impostazioni imp, string fileToken, Func<byte[], byte[]>? proteggi = null, Func<byte[], byte[]>? sproteggi = null, HttpClient? http = null)
        : base(fileToken, proteggi, sproteggi, http) { this.imp = imp; }

    public override string Nome => "google";
    protected override string ClientId => imp.GoogleClientId ?? "";
    protected override string? ClientSecret => imp.GoogleClientSecret;
    protected override string UrlAutorizzazione => "https://accounts.google.com/o/oauth2/v2/auth";
    protected override string UrlToken => "https://oauth2.googleapis.com/token";
    protected override string Scope => "https://www.googleapis.com/auth/calendar.events";
    protected override (string, string) Loopback(int porta) => ($"http://127.0.0.1:{porta}/", $"http://127.0.0.1:{porta}/");
    protected override void ParametriAutorizzazione(Dictionary<string, string> p)
    {
        p["access_type"] = "offline";     // per avere il refresh token
        p["prompt"] = "consent";
    }

    static string Rfc3339(DateTime d) => new DateTimeOffset(DateTime.SpecifyKind(d, DateTimeKind.Local)).ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);

    public override async Task<List<EventoRemoto>> Leggi(DateTime da, DateTime a, CancellationToken ct)
    {
        var l = new List<EventoRemoto>();
        string? pagina = null;
        do
        {
            var url = $"{Api}?timeMin={Uri.EscapeDataString(Rfc3339(da))}&timeMax={Uri.EscapeDataString(Rfc3339(a))}" +
                      "&singleEvents=true&showDeleted=true&maxResults=2500" + (pagina != null ? "&pageToken=" + Uri.EscapeDataString(pagina) : "");
            var j = await InviaJson(() => new HttpRequestMessage(HttpMethod.Get, url), ct);
            l.AddRange(LeggiEventiGoogle(j, out pagina));
        } while (pagina != null);
        return l;
    }

    /// <summary>Risposta di events.list -> eventi. Eventi di tutto il giorno: alle 9:00.</summary>
    internal static List<EventoRemoto> LeggiEventiGoogle(JsonNode j, out string? prossimaPagina)
    {
        prossimaPagina = j["nextPageToken"]?.GetValue<string>();
        var l = new List<EventoRemoto>();
        if (j["items"] is not JsonArray items) return l;
        foreach (var e in items)
        {
            if (e == null) continue;
            try
            {
                var id = e["id"]?.GetValue<string>();
                if (string.IsNullOrEmpty(id)) continue;
                var cancellato = e["status"]?.GetValue<string>() == "cancelled";
                var (inizio, tuttoIlGiorno) = DataGoogle(e["start"]);
                var (fine, _) = DataGoogle(e["end"]);
                if (inizio == null && !cancellato) continue;
                var mod = e["updated"]?.GetValue<string>() is string u
                    ? DateTimeOffset.Parse(u, CultureInfo.InvariantCulture).LocalDateTime : DateTime.MinValue;
                l.Add(new EventoRemoto(id, e["summary"]?.GetValue<string>()?.Trim() ?? "", inizio ?? DateTime.MinValue,
                    tuttoIlGiorno ? null : fine, mod, cancellato));
            }
            catch { /* evento strano: saltato */ }
        }
        return l;
    }

    static (DateTime?, bool) DataGoogle(JsonNode? n)
    {
        if (n == null) return (null, false);
        if (n["dateTime"]?.GetValue<string>() is string dt)
            return (DateTimeOffset.Parse(dt, CultureInfo.InvariantCulture).LocalDateTime, false);
        if (n["date"]?.GetValue<string>() is string d)
            return (DateTime.ParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddHours(9), true);
        return (null, false);
    }

    internal static JsonObject CorpoGoogle(Appuntamento a) => new()
    {
        ["summary"] = a.Titolo,
        ["start"] = new JsonObject { ["dateTime"] = Rfc3339(a.Inizio) },
        ["end"] = new JsonObject { ["dateTime"] = Rfc3339(FineDi(a)) },
    };

    public override async Task<string> Crea(Appuntamento a, CancellationToken ct)
    {
        var j = await InviaJson(() => new HttpRequestMessage(HttpMethod.Post, Api) { Content = Json(CorpoGoogle(a)) }, ct);
        return j["id"]?.GetValue<string>() ?? throw new HttpRequestException("google: evento creato senza id");
    }

    public override async Task Aggiorna(Appuntamento a, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(a.IdEsterno)) throw new ArgumentException("IdEsterno mancante");
        await InviaJson(() => new HttpRequestMessage(HttpMethod.Patch, $"{Api}/{Uri.EscapeDataString(a.IdEsterno)}") { Content = Json(CorpoGoogle(a)) }, ct);
    }

    public override async Task Elimina(string idEsterno, CancellationToken ct)
    {
        using var r = await Invia(() => new HttpRequestMessage(HttpMethod.Delete, $"{Api}/{Uri.EscapeDataString(idEsterno)}"), ct);
        if (r.IsSuccessStatusCode || r.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone) return;   // gia' sparito: va bene
        throw new HttpRequestException($"google: elimina {(int)r.StatusCode}: {Taglia(await r.Content.ReadAsStringAsync(ct))}", null, r.StatusCode);
    }
}

/// <summary>Outlook / Microsoft 365 / outlook.com via Microsoft Graph (client pubblico, tenant "common").</summary>
public sealed class CalendarioMicrosoft : CalendarioOAuth
{
    const string Graph = "https://graph.microsoft.com/v1.0";
    readonly Impostazioni imp;

    public CalendarioMicrosoft(Impostazioni imp, string fileToken, Func<byte[], byte[]>? proteggi = null, Func<byte[], byte[]>? sproteggi = null, HttpClient? http = null)
        : base(fileToken, proteggi, sproteggi, http) { this.imp = imp; }

    public override string Nome => "microsoft";
    protected override string ClientId => imp.MicrosoftClientId ?? "";
    protected override string UrlAutorizzazione => "https://login.microsoftonline.com/common/oauth2/v2.0/authorize";
    protected override string UrlToken => "https://login.microsoftonline.com/common/oauth2/v2.0/token";
    protected override string Scope => "offline_access Calendars.ReadWrite";
    protected override bool ScopeNelToken => true;
    // registrare in Entra (piattaforma "Mobile e desktop") il redirect http://localhost: la porta puo' cambiare
    protected override (string, string) Loopback(int porta) => ($"http://localhost:{porta}/", $"http://localhost:{porta}/");
    protected override void ParametriAutorizzazione(Dictionary<string, string> p)
    {
        p["response_mode"] = "query";
        p["prompt"] = "select_account";
    }

    /// <summary>Fuso orario locale per Graph (su Windows il nome Windows, altrove IANA: Graph accetta entrambi).</summary>
    static string Fuso => TimeZoneInfo.Local.Id;

    static string Locale(DateTime d) => d.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);

    /// <summary>Quanti giorni al massimo in una sola domanda a Graph. La finestra di sempre (un mese indietro, un anno avanti)
    /// ci sta tutta, come prima; lo storico di dieci anni si chiede a pezzi (Graph rifiuta le finestre oltre i cinque anni).</summary>
    internal const int GiorniPerDomanda = 400;

    /// <summary>La finestra tagliata in pezzi consecutivi di al massimo <paramref name="giorni"/> giorni.</summary>
    internal static IEnumerable<(DateTime Da, DateTime A)> Pezzi(DateTime da, DateTime a, int giorni = GiorniPerDomanda)
    {
        for (var dal = da; dal < a; dal = dal.AddDays(giorni))
            yield return (dal, dal.AddDays(giorni) < a ? dal.AddDays(giorni) : a);
    }

    public override async Task<List<EventoRemoto>> Leggi(DateTime da, DateTime a, CancellationToken ct)
    {
        var l = new List<EventoRemoto>();
        var visti = new HashSet<string>();      // un evento a cavallo di due pezzi arriva due volte: conta una
        foreach (var (dal, al) in Pezzi(da, a))
        {
            string? url = $"{Graph}/me/calendarView?startDateTime={Uri.EscapeDataString(Locale(dal))}&endDateTime={Uri.EscapeDataString(Locale(al))}" +
                          "&$select=id,subject,start,end,isAllDay,isCancelled,lastModifiedDateTime&$top=500";
            while (url != null)
            {
                var u = url;
                var j = await InviaJson(() =>
                {
                    var r = new HttpRequestMessage(HttpMethod.Get, u);
                    r.Headers.TryAddWithoutValidation("Prefer", $"outlook.timezone=\"{Fuso}\"");
                    return r;
                }, ct);
                foreach (var e in LeggiEventiMicrosoft(j, out url)) if (visti.Add(e.Id)) l.Add(e);
            }
        }
        return l;
    }

    /// <summary>Risposta di calendarView -> eventi. Gli eventi cancellati da Graph non arrivano: li si riconosce perche' mancano.</summary>
    internal static List<EventoRemoto> LeggiEventiMicrosoft(JsonNode j, out string? prossima)
    {
        prossima = j["@odata.nextLink"]?.GetValue<string>();
        var l = new List<EventoRemoto>();
        if (j["value"] is not JsonArray items) return l;
        foreach (var e in items)
        {
            if (e == null) continue;
            try
            {
                var id = e["id"]?.GetValue<string>();
                if (string.IsNullOrEmpty(id)) continue;
                var tuttoIlGiorno = e["isAllDay"]?.GetValueKind() == JsonValueKind.True;
                var inizio = DataGraph(e["start"]);
                if (inizio == null) continue;
                var fine = DataGraph(e["end"]);
                DateTime ini = inizio.Value;
                if (tuttoIlGiorno) { ini = ini.Date.AddHours(9); fine = null; }
                var mod = e["lastModifiedDateTime"]?.GetValue<string>() is string m
                    ? DateTimeOffset.Parse(m, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal).LocalDateTime : DateTime.MinValue;
                l.Add(new EventoRemoto(id, e["subject"]?.GetValue<string>()?.Trim() ?? "", ini, fine, mod,
                    e["isCancelled"]?.GetValueKind() == JsonValueKind.True));
            }
            catch { }
        }
        return l;
    }

    /// <summary>{"dateTime":"2026-12-18T10:00:00.0000000","timeZone":"..."} -> ora locale.</summary>
    static DateTime? DataGraph(JsonNode? n)
    {
        if (n?["dateTime"]?.GetValue<string>() is not string s) return null;
        var d = DateTime.Parse(s, CultureInfo.InvariantCulture, DateTimeStyles.None);
        if (d.Kind == DateTimeKind.Utc) return d.ToLocalTime();
        if (d.Kind == DateTimeKind.Local) return d;
        var tz = n["timeZone"]?.GetValue<string>();
        if (string.IsNullOrEmpty(tz) || tz == TimeZoneInfo.Local.Id || tz == TimeZoneInfo.Local.StandardName) return DateTime.SpecifyKind(d, DateTimeKind.Unspecified);
        if (tz.Equals("UTC", StringComparison.OrdinalIgnoreCase) || tz.Equals("Etc/UTC", StringComparison.OrdinalIgnoreCase))
            return DateTime.SpecifyKind(d, DateTimeKind.Utc).ToLocalTime();
        try
        {
            var zona = TimeZoneInfo.FindSystemTimeZoneById(tz);
            if (zona.HasSameRules(TimeZoneInfo.Local)) return d;
            return TimeZoneInfo.ConvertTime(DateTime.SpecifyKind(d, DateTimeKind.Unspecified), zona, TimeZoneInfo.Local);
        }
        catch { return d; }   // fuso sconosciuto: abbiamo chiesto il nostro col Prefer, quindi e' gia' locale
    }

    internal static JsonObject CorpoMicrosoft(Appuntamento a) => new()
    {
        ["subject"] = a.Titolo,
        ["start"] = new JsonObject { ["dateTime"] = Locale(a.Inizio), ["timeZone"] = Fuso },
        ["end"] = new JsonObject { ["dateTime"] = Locale(FineDi(a)), ["timeZone"] = Fuso },
    };

    public override async Task<string> Crea(Appuntamento a, CancellationToken ct)
    {
        var j = await InviaJson(() => new HttpRequestMessage(HttpMethod.Post, $"{Graph}/me/events") { Content = Json(CorpoMicrosoft(a)) }, ct);
        return j["id"]?.GetValue<string>() ?? throw new HttpRequestException("microsoft: evento creato senza id");
    }

    public override async Task Aggiorna(Appuntamento a, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(a.IdEsterno)) throw new ArgumentException("IdEsterno mancante");
        await InviaJson(() => new HttpRequestMessage(HttpMethod.Patch, $"{Graph}/me/events/{Uri.EscapeDataString(a.IdEsterno)}") { Content = Json(CorpoMicrosoft(a)) }, ct);
    }

    public override async Task Elimina(string idEsterno, CancellationToken ct)
    {
        using var r = await Invia(() => new HttpRequestMessage(HttpMethod.Delete, $"{Graph}/me/events/{Uri.EscapeDataString(idEsterno)}"), ct);
        if (r.IsSuccessStatusCode || r.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone) return;
        throw new HttpRequestException($"microsoft: elimina {(int)r.StatusCode}: {Taglia(await r.Content.ReadAsStringAsync(ct))}", null, r.StatusCode);
    }
}

/// <summary>
/// Sincronizzazione a due vie tra l'archivio locale e i calendari remoti, nella finestra adesso-30 giorni .. adesso+365.
/// In piu', ogni tanto (alla prima volta e poi ogni <see cref="PausaStorico"/>), dei calendari che hanno uno storico si
/// leggono anche gli anni passati: gli eventi vecchi si portano qui (e si aggiornano se di la' cambiano), ma non si tolgono
/// mai solo perche' non arrivano piu', e gli appuntamenti vecchi segnati qui non si mandano di la'.
/// Per gli impegni piu' vecchi di un mese di la' non si scrive mai: cancellati o cambiati qui, di la' restano com'erano.
/// - appuntamenti locali (Fonte "locale") senza evento su un remoto: creati la';
/// - eventi remoti sconosciuti: importati (Fonte = nome del remoto), a meno che ce ne sia gia' uno uguale
///   (stesso titolo, inizio entro un minuto: es. lo stesso evento su Google e su Outlook);
/// - modificati da una parte: copiati dall'altra (se entrambi, vince il piu' recente);
/// - cancellati da una parte: cancellati anche dall'altra.
/// I collegamenti stanno nella tabella collegamenti dell'Archivio. Un remoto che fallisce non blocca gli altri.
/// </summary>
public sealed class Sincronizzatore
{
    readonly Archivio arch;
    readonly List<ICalendarioRemoto> remoti;
    readonly Func<DateTime> adesso;
    readonly SemaphoreSlim inCorso = new(1, 1);

    /// <summary>Fin dove arriva lo storico dei calendari: dieci anni all'indietro (Thunderbird, Google, Outlook, quelli col link).</summary>
    public const int GiorniDiStorico = 3650;

    public Action<string>? Log { get; set; }
    /// <summary>Preavviso per gli appuntamenti importati.</summary>
    public int PreavvisoMin { get; set; } = 30;
    /// <summary>Ogni quanto si rilegge lo storico (gli anni passati) dei calendari in rete: non cambia quasi mai, e leggerlo
    /// ogni dieci minuti sarebbe solo traffico. La prima volta dopo l'accensione (o dopo aver collegato il calendario) subito.</summary>
    public TimeSpan PausaStorico { get; set; } = TimeSpan.FromHours(6);
    /// <summary>Quando e' stato letto l'ultima volta lo storico di ogni calendario (in memoria: a ogni accensione si rilegge).</summary>
    readonly Dictionary<string, DateTime> storicoLetto = new();

    public Sincronizzatore(Archivio arch, IEnumerable<ICalendarioRemoto> remoti, Func<DateTime>? now = null)
    {
        this.arch = arch; this.remoti = remoti.ToList(); adesso = now ?? (() => DateTime.Now);
    }

    static DateTime Secondi(DateTime d) => new(d.Ticks - d.Ticks % TimeSpan.TicksPerSecond, d.Kind);
    /// <summary>Quello che conta per i calendari remoti (non "avvisato"/"confermato", che cambiano Modificato ma non l'evento).</summary>
    internal static string Impronta(Appuntamento a) =>
        $"{a.Titolo}\u001f{a.Inizio:yyyy-MM-dd HH:mm:ss}\u001f{a.Fine:yyyy-MM-dd HH:mm:ss}";
    static bool CambiatoLocale(Appuntamento a, Collegamento k) =>
        k.Impronta.Length > 0 ? Impronta(a) != k.Impronta : Secondi(a.Modificato) > Secondi(k.ModLocale);
    static string Impronta(string titolo, DateTime inizio, DateTime? fine) =>
        Impronta(new Appuntamento { Titolo = titolo, Inizio = inizio, Fine = fine });
    /// <summary>L'evento remoto e' com'era all'ultima sincronizzazione? (senza fine locale si manda +1 ora)</summary>
    static bool ComeAllUltimaVolta(EventoRemoto e, Collegamento k) =>
        k.Impronta.Length > 0
        && (k.Impronta == Impronta(e.Titolo, e.Inizio, e.Fine)
            || (e.Fine is DateTime f && Vicine(f, e.Inizio.AddHours(1)) && k.Impronta == Impronta(e.Titolo, e.Inizio, null)));
    static Collegamento Nuovo(Appuntamento a, string remoto, string id, DateTime modRemoto) =>
        new(a.Id, remoto, id, Secondi(a.Modificato), modRemoto, Impronta(a));
    static bool StessoTitolo(string a, string b) => Testo.Normalizza(a) == Testo.Normalizza(b);
    static bool Vicine(DateTime x, DateTime y) => Math.Abs((x - y).TotalSeconds) < 1;
    static bool Uguale(Appuntamento a, EventoRemoto e) =>
        a.Titolo == e.Titolo && Vicine(a.Inizio, e.Inizio)
        && (a.Fine is DateTime f
                ? e.Fine is DateTime g && Vicine(f, g)
                : e.Fine is not DateTime h || Vicine(h, a.Inizio.AddHours(1)));   // senza fine locale si manda +1 ora

    /// <summary>Una sincronizzazione completa. Restituisce quante modifiche ha fatto (da una parte o dall'altra).</summary>
    public async Task<int> Sincronizza(CancellationToken ct = default)
    {
        if (!await inCorso.WaitAsync(0, ct)) return 0;      // ce n'e' gia' una in corso
        try { return await Esegui(ct); }
        finally { inCorso.Release(); }
    }

    async Task<int> Esegui(CancellationToken ct)
    {
        var ora = adesso();
        DateTime da = ora.AddDays(-30), a = ora.AddDays(365);
        // (ogni calendario ha il suo "da quando": quello di Thunderbird guarda molto piu' indietro)
        DateTime Da(ICalendarioRemoto r) => ora.AddDays(-Math.Max(1, r.GiorniIndietro));
        int modifiche = 0;

        // 1. lettura di tutti i remoti collegati (di solito la finestra di sempre; ogni tanto anche lo storico)
        var letti = new List<(ICalendarioRemoto R, List<EventoRemoto> Eventi, DateTime DaLetto)>();
        foreach (var r in remoti)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                if (!await r.Collegato()) { storicoLetto.Remove(r.Nome); continue; }      // ricollegato: lo storico si rilegge subito
                bool storico = r.GiorniStorico > Math.Max(1, r.GiorniIndietro)
                               && (!storicoLetto.TryGetValue(r.Nome, out var ultima) || ora - ultima >= PausaStorico || ora < ultima);
                var daLetto = storico ? ora.AddDays(-r.GiorniStorico) : Da(r);
                var eventi = await r.Leggi(daLetto, a, ct);
                letti.Add((r, eventi, daLetto));
                // (solo se la lettura e' riuscita: senno' si riprova al prossimo giro)
                if (storico) { storicoLetto[r.Nome] = ora; Log?.Invoke($"{r.Nome}: letto anche lo storico (dieci anni), {eventi.Count} eventi in tutto"); }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception e) { Log?.Invoke($"Sincronizzazione: {r.Nome} non risponde: {e.Message}"); }
        }

        // 2. remoto -> locale (quando arrivano in tanti - lo storico la prima volta - le scritture vanno in blocco)
        foreach (var (r, eventi, daLetto) in letti)
        {
            try
            {
                using var blocco = eventi.Count > 200 ? arch.ScrittureInBlocco() : null;
                modifiche += DaRemoto(r, eventi, daLetto, Da(r), a);
            }
            catch (Exception e) { Log?.Invoke($"Sincronizzazione: errore leggendo {r.Nome}: {e.Message}"); }
        }

        // 3. locale -> remoto
        foreach (var (r, _, _) in letti)
        {
            if (r.SoloLettura) continue;
            ct.ThrowIfCancellationRequested();
            try { modifiche += await VersoRemoto(r, da, a, ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception e) { Log?.Invoke($"Sincronizzazione: errore scrivendo su {r.Nome}: {e.Message}"); }
        }
        return modifiche;
    }

    /// <summary>daLetto = da quando sono stati letti gli eventi questa volta (lo storico, quando tocca); da = da quando il
    /// calendario si tiene allineato: solo da li' in avanti un evento collegato che manca vuol dire "cancellato di la'".</summary>
    int DaRemoto(ICalendarioRemoto r, List<EventoRemoto> eventi, DateTime daLetto, DateTime da, DateTime a)
    {
        int n = 0, vecchi = 0;
        var piuVecchi = adesso().AddDays(-30);
        var colleg = arch.Collegamenti(r.Nome).ToDictionary(k => k.IdEsterno);
        var appCollegati = colleg.Values.Select(k => k.AppId).ToHashSet();
        var visti = new HashSet<string>();

        foreach (var e in eventi)
        {
            visti.Add(e.Id);
            try
            {
                if (colleg.TryGetValue(e.Id, out var k))
                {
                    var app = arch.PerId(k.AppId);
                    if (app == null) { arch.TogliCollegamento(r.Nome, e.Id); continue; }
                    if (e.Cancellato)
                    {
                        // cancellato la': si cancella anche qui (e poi dagli altri remoti, nella fase 3)
                        if (!app.Cancellato) { app.Cancellato = true; arch.Salva(app); n++; Log?.Invoke($"{r.Nome}: cancellato '{app.Titolo}'"); }
                        arch.TogliCollegamento(r.Nome, e.Id);
                        continue;
                    }
                    if (app.Cancellato) continue;                        // cancellato qui: ci pensa la fase 3
                    if (e.Modificato <= k.ModRemoto) continue;
                    if (ComeAllUltimaVolta(e, k))
                    {
                        // data di modifica nuova ma contenuto uguale (es. l'abbiamo appena creato o aggiornato noi)
                        arch.SalvaCollegamento(k with { ModRemoto = e.Modificato });
                        continue;
                    }
                    var cambiatoLocale = CambiatoLocale(app, k);
                    if (!cambiatoLocale || e.Modificato >= app.Modificato)
                    {
                        if (!Uguale(app, e))
                        {
                            if (!Vicine(app.Inizio, e.Inizio) && e.Inizio > adesso()) { app.Avvisato = false; app.Confermato = false; }
                            app.Titolo = e.Titolo; app.Inizio = e.Inizio; app.Fine = e.Fine;
                            arch.Salva(app); n++;
                            Log?.Invoke($"{r.Nome}: aggiornato '{app.Titolo}'");
                        }
                        arch.SalvaCollegamento(k with { ModLocale = Secondi(app.Modificato), ModRemoto = e.Modificato, Impronta = Impronta(app) });
                    }
                    else
                        arch.SalvaCollegamento(k with { ModRemoto = e.Modificato });   // vince il locale: lo manda la fase 3
                    continue;
                }

                if (e.Cancellato || e.Inizio < daLetto || e.Inizio >= a) continue;

                // gia' noto con questo id (es. collegamento perso)?
                var gia = arch.PerEsterno(r.Nome, e.Id);
                if (gia != null && gia.Cancellato)
                {
                    // era stato importato e poi cancellato, ma di la' c'e' (di nuovo): lo si rimette
                    gia.Cancellato = false; gia.Titolo = e.Titolo; gia.Inizio = e.Inizio; gia.Fine = e.Fine;
                    arch.Salva(gia); n++;
                }
                // stesso evento gia' presente (da un altro calendario, o creato qui): si collega, niente doppioni
                gia ??= arch.Tra(e.Inizio.AddMinutes(-1), e.Inizio.AddMinutes(1).AddTicks(1))
                            .FirstOrDefault(x => !appCollegati.Contains(x.Id) && Math.Abs((x.Inizio - e.Inizio).TotalSeconds) <= 60 && StessoTitolo(x.Titolo, e.Titolo));
                if (gia != null)
                {
                    arch.SalvaCollegamento(Nuovo(gia, r.Nome, e.Id, e.Modificato));
                    appCollegati.Add(gia.Id);
                    continue;
                }

                var nuovo = new Appuntamento
                {
                    Titolo = e.Titolo, Inizio = e.Inizio, Fine = e.Fine, Fonte = r.Nome, IdEsterno = e.Id, PreavvisoMin = PreavvisoMin,
                };
                if (e.Inizio <= adesso()) { nuovo.Avvisato = true; nuovo.Confermato = true; }   // gia' passato: niente promemoria
                arch.Salva(nuovo); n++;
                arch.SalvaCollegamento(Nuovo(nuovo, r.Nome, e.Id, e.Modificato));
                appCollegati.Add(nuovo.Id);
                // (quelli dello storico - piu' vecchi di un mese - possono essere migliaia: nel registro una riga sola, col numero)
                if (e.Inizio < piuVecchi) vecchi++; else Log?.Invoke($"{r.Nome}: importato '{nuovo.Titolo}'");
            }
            catch (Exception ex) { Log?.Invoke($"{r.Nome}: evento {e.Id} saltato: {ex.Message}"); }
        }
        if (vecchi > 0) Log?.Invoke($"{r.Nome}: storico, portati qui {vecchi} eventi passati");

        // collegati ma non piu' restituiti: cancellati di la' (Graph non dice "cancellato", sparisce e basta)
        foreach (var k in colleg.Values.Where(k => !visti.Contains(k.IdEsterno)))
        {
            var app = arch.PerId(k.AppId);
            if (app == null) { arch.TogliCollegamento(r.Nome, k.IdEsterno); continue; }
            if (app.Cancellato) continue;                                   // fase 3: Elimina (innocuo se non c'e' piu')
            if (app.Inizio < da.AddDays(1) || app.Inizio >= a.AddDays(-1)) continue;   // fuori finestra: normale che manchi
            if (CambiatoLocale(app, k)) continue;                           // spostato qui: la fase 3 prova ad aggiornarlo
            app.Cancellato = true; arch.Salva(app); n++;
            arch.TogliCollegamento(r.Nome, k.IdEsterno);
            Log?.Invoke($"{r.Nome}: sparito '{app.Titolo}', cancellato anche qui");
        }
        return n;
    }

    async Task<int> VersoRemoto(ICalendarioRemoto r, DateTime da, DateTime a, CancellationToken ct)
    {
        int n = 0;
        var colleg = arch.Collegamenti(r.Nome);
        var collegati = new HashSet<long>();
        foreach (var k in colleg)
        {
            collegati.Add(k.AppId);
            ct.ThrowIfCancellationRequested();
            var app = arch.PerId(k.AppId);
            try
            {
                if (app == null) { arch.TogliCollegamento(r.Nome, k.IdEsterno); continue; }
                // Gli impegni piu' vecchi della finestra di sempre (un mese): quello che gli si fa qui resta qui, di la' non si
                // tocca niente. Deciso dall'utente il 23 dicembre ("Solo da Ghiotto"): un impegno vecchio cancellato in Ghiotto
                // non si cancella da Google o da Outlook. Il collegamento resta, cosi' lo storico non lo riporta qui.
                if (app.Inizio < da && (app.Cancellato || CambiatoLocale(app, k))) continue;
                if (app.Cancellato)
                {
                    await r.Elimina(k.IdEsterno, ct); n++;
                    arch.TogliCollegamento(r.Nome, k.IdEsterno);
                    Log?.Invoke($"{r.Nome}: eliminato '{app.Titolo}'");
                }
                else if (CambiatoLocale(app, k))
                {
                    var copia = Copia(app, k.IdEsterno);
                    try { await r.Aggiorna(copia, ct); }
                    catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
                    {
                        // non c'e' piu' di la': cancellato
                        app.Cancellato = true; arch.Salva(app); n++;
                        arch.TogliCollegamento(r.Nome, k.IdEsterno);
                        continue;
                    }
                    n++;
                    arch.SalvaCollegamento(k with { ModLocale = Secondi(app.Modificato), Impronta = Impronta(app) });
                    Log?.Invoke($"{r.Nome}: aggiornato di la' '{app.Titolo}'");
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) { Log?.Invoke($"{r.Nome}: '{app?.Titolo}' non sincronizzato: {ex.Message}"); }
        }

        // (le volte di un impegno che si ripete restano qui: mandarle di la' una per una riempirebbe il calendario di centinaia di
        // copie. Si leggono senza prepararne altre: SingoliTra)
        foreach (var app in arch.SingoliTra(da, a).Where(x => x.Fonte == "locale" && !collegati.Contains(x.Id)))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var id = await r.Crea(Copia(app, null), ct); n++;
                // ModRemoto sconosciuto: la prossima volta l'evento sembrera' cambiato, ma sara' uguale e non si tocca niente
                arch.SalvaCollegamento(Nuovo(app, r.Nome, id, DateTime.MinValue));
                Log?.Invoke($"{r.Nome}: creato '{app.Titolo}'");
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) { Log?.Invoke($"{r.Nome}: '{app.Titolo}' non creato: {ex.Message}"); }
        }
        return n;
    }

    static Appuntamento Copia(Appuntamento a, string? idEsterno) => new()
    {
        Id = a.Id, Titolo = a.Titolo, Inizio = a.Inizio, Fine = a.Fine, PreavvisoMin = a.PreavvisoMin, Avvisato = a.Avvisato,
        Confermato = a.Confermato, Cancellato = a.Cancellato, Fonte = a.Fonte, IdEsterno = idEsterno, Modificato = a.Modificato,
    };
}
