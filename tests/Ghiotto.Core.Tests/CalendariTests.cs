using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Ghiotto.Core;

namespace Ghiotto.Core.Tests;

/// <summary>Calendario remoto finto, in memoria. "Stile Google": i cancellati restano con Cancellato=true; "stile Graph": spariscono.</summary>
sealed class CalendarioFinto : ICalendarioRemoto
{
    public string Nome { get; }
    public readonly Dictionary<string, EventoRemoto> Eventi = new();
    public bool CancellatiVisibili;          // true = come Google (showDeleted)
    public bool Rotto;                       // Leggi lancia un'eccezione
    public bool Scollegato;                  // l'accesso non c'e' (piu')
    public int Storico;                      // > 0 = come Google e Outlook veri: ogni tanto si leggono anche gli anni passati
    public int GiorniStorico => Storico > 0 ? Storico : 30;
    public readonly List<(DateTime Da, DateTime A)> Letture = new();
    public int Creati, Aggiornati, Eliminati;
    int prossimo = 1;

    public CalendarioFinto(string nome, bool cancellatiVisibili) { Nome = nome; CancellatiVisibili = cancellatiVisibili; }

    static DateTime Adesso => DateTime.Now;

    public string Aggiungi(string titolo, DateTime inizio, DateTime? fine = null, DateTime? modificato = null)
    {
        var id = $"{Nome}-{prossimo++}";
        Eventi[id] = new EventoRemoto(id, titolo, inizio, fine ?? inizio.AddHours(1), modificato ?? Adesso, false);
        return id;
    }
    public void Cambia(string id, Func<EventoRemoto, EventoRemoto> f, DateTime? quando = null) =>
        Eventi[id] = f(Eventi[id]) with { Modificato = quando ?? Adesso.AddSeconds(1) };
    public void CancellaDiLa(string id)
    {
        if (CancellatiVisibili) Eventi[id] = Eventi[id] with { Cancellato = true, Modificato = Adesso.AddSeconds(1) };
        else Eventi.Remove(id);
    }

    public Task<bool> Collegato() => Task.FromResult(!Scollegato);
    public Task Collega(Func<string, Task> apriBrowser, CancellationToken ct) => Task.CompletedTask;
    public Task<List<EventoRemoto>> Leggi(DateTime da, DateTime a, CancellationToken ct)
    {
        if (Rotto) throw new HttpRequestException("rete giu'");
        Letture.Add((da, a));
        return Task.FromResult(Eventi.Values.Where(e => e.Inizio < a && (e.Fine ?? e.Inizio) >= da).ToList());
    }
    public Task<string> Crea(Appuntamento a, CancellationToken ct)
    {
        Creati++;
        return Task.FromResult(Aggiungi(a.Titolo, a.Inizio, a.Fine));
    }
    public Task Aggiorna(Appuntamento a, CancellationToken ct)
    {
        Aggiornati++;
        if (!Eventi.ContainsKey(a.IdEsterno!)) throw new HttpRequestException("non c'e'", null, HttpStatusCode.NotFound);
        Eventi[a.IdEsterno!] = Eventi[a.IdEsterno!] with { Titolo = a.Titolo, Inizio = a.Inizio, Fine = a.Fine ?? a.Inizio.AddHours(1), Modificato = Adesso };
        return Task.CompletedTask;
    }
    public Task Elimina(string id, CancellationToken ct)
    {
        Eliminati++;
        if (Eventi.ContainsKey(id)) CancellaDiLa(id);
        return Task.CompletedTask;
    }
    public List<EventoRemoto> Vivi => Eventi.Values.Where(e => !e.Cancellato).ToList();
}

public class SincronizzatoreTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "ghiotto_sync_" + Guid.NewGuid().ToString("N"));
    readonly Archivio arch;
    readonly CalendarioFinto google = new("google", true), ms = new("microsoft", false);
    readonly Sincronizzatore sync;
    readonly List<string> log = new();
    static readonly DateTime Domani = DateTime.Today.AddDays(1).AddHours(10);

    public SincronizzatoreTests()
    {
        arch = new Archivio(Path.Combine(dir, "dati.db"));
        sync = new Sincronizzatore(arch, new ICalendarioRemoto[] { google, ms }, () => DateTime.Now) { Log = log.Add };
    }
    public void Dispose() { arch.Dispose(); try { Directory.Delete(dir, true); } catch { } }

    Task<int> Sync() => sync.Sincronizza(CancellationToken.None);
    List<Appuntamento> Vivi() => arch.Tutti();

    [Fact]
    public async Task Locale_Va_Su_Tutti_I_Remoti_Una_Volta_Sola()
    {
        var a = arch.Salva(new Appuntamento { Titolo = "Dentista", Inizio = Domani });
        Assert.Equal(2, await Sync());
        Assert.Single(google.Vivi); Assert.Single(ms.Vivi);
        Assert.Equal("Dentista", google.Vivi[0].Titolo);
        Assert.Equal(Domani, ms.Vivi[0].Inizio);

        Assert.Equal(0, await Sync());
        Assert.Equal(0, await Sync());
        Assert.Single(Vivi());
        Assert.Single(google.Vivi); Assert.Single(ms.Vivi);
        Assert.Equal(1, google.Creati); Assert.Equal(0, google.Aggiornati);
        Assert.Equal("locale", arch.PerId(a.Id)!.Fonte);
        Assert.Equal(2, arch.Collegamenti().Count);
    }

    [Fact]
    public async Task Remoto_Viene_Importato_Una_Volta_Sola()
    {
        var id = google.Aggiungi("Cardiologo", Domani.AddDays(3), Domani.AddDays(3).AddMinutes(30));
        Assert.Equal(1, await Sync());
        var a = Assert.Single(Vivi());
        Assert.Equal("Cardiologo", a.Titolo);
        Assert.Equal("google", a.Fonte);
        Assert.Equal(id, a.IdEsterno);
        Assert.Equal(Domani.AddDays(3).AddMinutes(30), a.Fine);
        Assert.Equal(0, ms.Creati);                            // gli eventi di Google non si copiano su Outlook

        Assert.Equal(0, await Sync());
        Assert.Single(Vivi());
    }

    [Fact]
    public async Task Eventi_Fuori_Finestra_O_Cancellati_Non_Si_Importano()
    {
        google.Aggiungi("Troppo lontano", DateTime.Now.AddDays(400));
        google.Aggiungi("Troppo vecchio", DateTime.Now.AddDays(-60));
        var c = google.Aggiungi("Annullato", Domani); google.CancellaDiLa(c);
        Assert.Equal(0, await Sync());
        Assert.Empty(arch.Tutti(true));
    }

    [Fact]
    public async Task Modifica_Locale_Va_Sui_Remoti()
    {
        var a = arch.Salva(new Appuntamento { Titolo = "Dentista", Inizio = Domani });
        await Sync();
        a.Titolo = "Dentista Rossi"; a.Inizio = Domani.AddHours(2); arch.Salva(a);
        Assert.Equal(2, await Sync());
        Assert.Equal("Dentista Rossi", google.Vivi[0].Titolo);
        Assert.Equal(Domani.AddHours(2), ms.Vivi[0].Inizio);
        Assert.Equal(0, await Sync());
    }

    [Fact]
    public async Task Promemoria_Partito_Non_Conta_Come_Modifica()
    {
        var a = arch.Salva(new Appuntamento { Titolo = "Dentista", Inizio = Domani });
        await Sync();
        a.Avvisato = true; a.Confermato = true; arch.Salva(a);
        Assert.Equal(0, await Sync());
        Assert.Equal(0, google.Aggiornati + ms.Aggiornati);
    }

    [Fact]
    public async Task Modifica_Remota_Arriva_In_Locale_E_Sull_Altro_Remoto()
    {
        var a = arch.Salva(new Appuntamento { Titolo = "Dentista", Inizio = Domani });
        await Sync();
        var gid = google.Vivi[0].Id;
        google.Cambia(gid, e => e with { Titolo = "Dentista (spostato)", Inizio = Domani.AddDays(1), Fine = Domani.AddDays(1).AddHours(1) });

        Assert.Equal(2, await Sync());                         // locale + Outlook
        var l = arch.PerId(a.Id)!;
        Assert.Equal("Dentista (spostato)", l.Titolo);
        Assert.Equal(Domani.AddDays(1), l.Inizio);
        Assert.Equal("Dentista (spostato)", ms.Vivi[0].Titolo);
        Assert.Equal(Domani.AddDays(1), ms.Vivi[0].Inizio);
        Assert.Equal(0, google.Aggiornati);                    // non si rimanda indietro a Google
        Assert.Equal(0, await Sync());
    }

    [Fact]
    public async Task Modificati_Da_Entrambe_Le_Parti_Vince_Il_Piu_Recente()
    {
        var a = arch.Salva(new Appuntamento { Titolo = "Visita", Inizio = Domani });
        await Sync();
        var gid = google.Vivi[0].Id;

        // remoto modificato prima, locale dopo: vince il locale
        google.Cambia(gid, e => e with { Titolo = "Visita (remoto)" }, DateTime.Now.AddMinutes(-5));
        a.Titolo = "Visita (locale)"; arch.Salva(a);
        await Sync();
        Assert.Equal("Visita (locale)", arch.PerId(a.Id)!.Titolo);
        Assert.Equal("Visita (locale)", google.Eventi[gid].Titolo);

        // locale modificato, remoto modificato "dopo": vince il remoto
        a = arch.PerId(a.Id)!; a.Titolo = "Visita (locale 2)"; arch.Salva(a);
        google.Cambia(gid, e => e with { Titolo = "Visita (remoto 2)" }, DateTime.Now.AddMinutes(5));
        await Sync();
        Assert.Equal("Visita (remoto 2)", arch.PerId(a.Id)!.Titolo);
        Assert.Equal("Visita (remoto 2)", google.Eventi[gid].Titolo);
        Assert.Equal("Visita (remoto 2)", ms.Vivi[0].Titolo);
    }

    [Fact]
    public async Task Cancellato_In_Locale_Sparisce_Dai_Remoti()
    {
        var a = arch.Salva(new Appuntamento { Titolo = "Dentista", Inizio = Domani });
        await Sync();
        a.Cancellato = true; arch.Salva(a);
        Assert.Equal(2, await Sync());
        Assert.Empty(google.Vivi); Assert.Empty(ms.Vivi);
        Assert.Empty(arch.Collegamenti());
        Assert.Equal(0, await Sync());
        Assert.Empty(Vivi());
    }

    [Fact]
    public async Task Cancellato_Su_Google_Si_Cancella_In_Locale_E_Su_Outlook()
    {
        var a = arch.Salva(new Appuntamento { Titolo = "Dentista", Inizio = Domani });
        await Sync();
        google.CancellaDiLa(google.Vivi[0].Id);
        Assert.Equal(2, await Sync());
        Assert.True(arch.PerId(a.Id)!.Cancellato);
        Assert.Empty(ms.Vivi);
        Assert.Equal(0, await Sync());
        Assert.Empty(google.Vivi);
    }

    [Fact]
    public async Task Sparito_Da_Outlook_Si_Cancella_In_Locale_E_Su_Google()
    {
        var mid = ms.Aggiungi("Riunione condominio", Domani.AddDays(2));
        await Sync();
        var a = Assert.Single(Vivi());
        Assert.Equal("microsoft", a.Fonte);
        // anche su Google lo stesso evento? no: importato da Outlook resta solo li'
        Assert.Empty(google.Vivi);

        ms.CancellaDiLa(mid);                                  // Graph: semplicemente non c'e' piu'
        Assert.Equal(1, await Sync());
        Assert.True(arch.PerId(a.Id)!.Cancellato);
        Assert.Equal(0, await Sync());
    }

    [Fact]
    public async Task Stesso_Evento_Su_Google_E_Outlook_Non_Fa_Doppioni()
    {
        google.Aggiungi("Pranzo con Luisa", Domani);
        ms.Aggiungi("pranzo con luisa", Domani.AddSeconds(40));     // stesso evento, copiato a mano
        Assert.Equal(1, await Sync());
        var a = Assert.Single(Vivi());
        Assert.Equal("google", a.Fonte);
        Assert.Equal(2, arch.Collegamenti().Count);
        Assert.Equal(0, google.Creati + ms.Creati);
        Assert.Equal(0, await Sync());
        Assert.Single(Vivi());

        // cancellato su Google: sparisce anche dall'altro
        google.CancellaDiLa(google.Vivi[0].Id);
        await Sync();
        Assert.Empty(Vivi());
        Assert.Empty(ms.Vivi);
    }

    [Fact]
    public async Task Evento_Remoto_Uguale_A_Uno_Locale_Si_Collega()
    {
        arch.Salva(new Appuntamento { Titolo = "Dentista", Inizio = Domani });
        google.Aggiungi("Dentista", Domani);                  // gia' messo a mano anche su Google
        await Sync();
        Assert.Single(Vivi());
        Assert.Single(google.Vivi);                            // non creato una seconda volta
        Assert.Single(ms.Vivi);
    }

    [Fact]
    public async Task Un_Remoto_Rotto_Non_Blocca_L_Altro()
    {
        google.Rotto = true;
        arch.Salva(new Appuntamento { Titolo = "Dentista", Inizio = Domani });
        ms.Aggiungi("Barbiere", Domani.AddDays(1));
        Assert.Equal(2, await Sync());                         // creato su Outlook + importato da Outlook
        Assert.Equal(2, Vivi().Count);
        Assert.Single(ms.Eventi.Values, e => e.Titolo == "Dentista");
        Assert.Contains(log, l => l.Contains("google"));

        google.Rotto = false;
        Assert.Equal(1, await Sync());                         // ora anche su Google (solo il locale)
        Assert.Single(google.Vivi);
        Assert.Equal(0, await Sync());
    }
}

public class CalendariParsingTests
{
    [Fact]
    public void Google_Json_In_EventoRemoto()
    {
        var j = JsonNode.Parse("""
        {
          "nextPageToken": "pag2",
          "items": [
            { "id": "a1", "status": "confirmed", "summary": " Dentista ", "updated": "2026-12-01T08:30:00.000Z",
              "start": { "dateTime": "2026-12-18T10:00:00+01:00", "timeZone": "Europe/Rome" },
              "end":   { "dateTime": "2026-12-18T11:00:00+01:00" } },
            { "id": "a2", "status": "confirmed", "summary": "Compleanno Anna", "updated": "2026-12-02T10:00:00Z",
              "start": { "date": "2026-12-20" }, "end": { "date": "2026-12-21" } },
            { "id": "a3", "status": "cancelled" },
            { "status": "confirmed", "summary": "senza id" }
          ]
        }
        """)!;
        var l = CalendarioGoogle.LeggiEventiGoogle(j, out var pagina);
        Assert.Equal("pag2", pagina);
        Assert.Equal(3, l.Count);

        var a = l[0];
        Assert.Equal("a1", a.Id);
        Assert.Equal("Dentista", a.Titolo);
        Assert.Equal(new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.FromHours(1)).LocalDateTime, a.Inizio);
        Assert.Equal(new DateTimeOffset(2026, 12, 18, 11, 0, 0, TimeSpan.FromHours(1)).LocalDateTime, a.Fine);
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 8, 30, 0, TimeSpan.Zero).LocalDateTime, a.Modificato);
        Assert.False(a.Cancellato);

        Assert.Equal(new DateTime(2026, 12, 20, 9, 0, 0), l[1].Inizio);   // tutto il giorno: alle 9
        Assert.Null(l[1].Fine);
        Assert.True(l[2].Cancellato);
        Assert.Equal("a3", l[2].Id);

        CalendarioGoogle.LeggiEventiGoogle(JsonNode.Parse("{\"items\":[]}")!, out pagina);
        Assert.Null(pagina);
    }

    [Fact]
    public void Microsoft_Json_In_EventoRemoto()
    {
        var locale = TimeZoneInfo.Local.Id;
        var j = JsonNode.Parse($$"""
        {
          "@odata.nextLink": "https://graph.microsoft.com/v1.0/me/calendarView?$skip=10",
          "value": [
            { "id": "m1", "subject": "Riunione", "isAllDay": false, "isCancelled": false,
              "lastModifiedDateTime": "2026-12-01T08:30:00.1234567Z",
              "start": { "dateTime": "2026-12-18T10:00:00.0000000", "timeZone": "{{locale}}" },
              "end":   { "dateTime": "2026-12-18T11:30:00.0000000", "timeZone": "{{locale}}" } },
            { "id": "m2", "subject": "Ferie", "isAllDay": true, "isCancelled": false,
              "lastModifiedDateTime": "2026-12-01T08:30:00Z",
              "start": { "dateTime": "2026-12-22T00:00:00.0000000", "timeZone": "{{locale}}" },
              "end":   { "dateTime": "2026-12-23T00:00:00.0000000", "timeZone": "{{locale}}" } },
            { "id": "m3", "subject": "Annullata", "isAllDay": false, "isCancelled": true,
              "lastModifiedDateTime": "2026-12-01T08:30:00Z",
              "start": { "dateTime": "2026-12-19T09:00:00.0000000", "timeZone": "UTC" },
              "end":   { "dateTime": "2026-12-19T10:00:00.0000000", "timeZone": "UTC" } }
          ]
        }
        """)!;
        var l = CalendarioMicrosoft.LeggiEventiMicrosoft(j, out var dopo);
        Assert.StartsWith("https://graph.microsoft.com/", dopo);
        Assert.Equal(3, l.Count);
        Assert.Equal(new DateTime(2026, 12, 18, 10, 0, 0), l[0].Inizio);
        Assert.Equal(new DateTime(2026, 12, 18, 11, 30, 0), l[0].Fine);
        Assert.Equal(new DateTime(2026, 12, 1, 8, 30, 0, DateTimeKind.Utc).AddTicks(1234567).ToLocalTime(), l[0].Modificato);
        Assert.Equal("Riunione", l[0].Titolo);
        Assert.Equal(new DateTime(2026, 12, 22, 9, 0, 0), l[1].Inizio);
        Assert.Null(l[1].Fine);
        Assert.True(l[2].Cancellato);
        Assert.Equal(new DateTime(2026, 12, 19, 9, 0, 0, DateTimeKind.Utc).ToLocalTime(), l[2].Inizio);
    }

    [Fact]
    public void Corpi_Delle_Richieste()
    {
        var a = new Appuntamento { Titolo = "Dentista", Inizio = new DateTime(2026, 12, 18, 10, 0, 0) };
        var g = CalendarioGoogle.CorpoGoogle(a);
        Assert.Equal("Dentista", g["summary"]!.GetValue<string>());
        Assert.StartsWith("2026-12-18T10:00:00", g["start"]!["dateTime"]!.GetValue<string>());
        Assert.StartsWith("2026-12-18T11:00:00", g["end"]!["dateTime"]!.GetValue<string>());   // senza fine: un'ora
        var m = CalendarioMicrosoft.CorpoMicrosoft(a);
        Assert.Equal("Dentista", m["subject"]!.GetValue<string>());
        Assert.Equal("2026-12-18T10:00:00", m["start"]!["dateTime"]!.GetValue<string>());
        Assert.Equal(TimeZoneInfo.Local.Id, m["start"]!["timeZone"]!.GetValue<string>());
    }

    /// <summary>Server finto: risponde al token endpoint e all'API, e registra le richieste.</summary>
    sealed class ServerFinto : HttpMessageHandler
    {
        public readonly List<(HttpMethod Metodo, string Url, string? Auth, string? Prefer, string Corpo)> Richieste = new();
        public Func<HttpRequestMessage, string, (HttpStatusCode, string)> Risposta = (_, _) => (HttpStatusCode.OK, "{}");
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            var corpo = r.Content != null ? await r.Content.ReadAsStringAsync(ct) : "";
            Richieste.Add((r.Method, r.RequestUri!.ToString(), r.Headers.Authorization?.ToString(),
                r.Headers.TryGetValues("Prefer", out var p) ? string.Join(",", p) : null, corpo));
            var (s, t) = Risposta(r, corpo);
            return new HttpResponseMessage(s) { Content = new StringContent(t, Encoding.UTF8, "application/json") };
        }
    }

    static string FileTokenFinto(string dir, Func<byte[], byte[]> proteggi)
    {
        Directory.CreateDirectory(dir);
        var f = Path.Combine(dir, "token.bin");
        File.WriteAllBytes(f, proteggi(Encoding.UTF8.GetBytes("{\"RefreshToken\":\"rt-vecchio\",\"AccessToken\":null,\"Scade\":\"2000-01-01T00:00:00Z\"}")));
        return f;
    }

    [Fact]
    public async Task Google_Rinnova_Il_Token_E_Legge()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ghiotto_tok_" + Guid.NewGuid().ToString("N"));
        try
        {
            static byte[] Xor(byte[] b) => b.Select(x => (byte)(x ^ 0x5A)).ToArray();
            var file = FileTokenFinto(dir, Xor);
            var srv = new ServerFinto();
            srv.Risposta = (r, corpo) => r.RequestUri!.Host == "oauth2.googleapis.com"
                ? (HttpStatusCode.OK, "{\"access_token\":\"at-1\",\"expires_in\":3600,\"token_type\":\"Bearer\"}")
                : (HttpStatusCode.OK, "{\"items\":[{\"id\":\"x\",\"summary\":\"Prova\",\"updated\":\"2026-12-01T08:00:00Z\",\"start\":{\"dateTime\":\"2026-12-18T10:00:00Z\"},\"end\":{\"dateTime\":\"2026-12-18T11:00:00Z\"}}]}");
            var imp = new Impostazioni { GoogleClientId = "cid", GoogleClientSecret = "segreto" };
            var g = new CalendarioGoogle(imp, file, Xor, Xor, new HttpClient(srv));

            Assert.True(await g.Collegato());
            var l = await g.Leggi(new DateTime(2026, 12, 1), new DateTime(2027, 1, 1), CancellationToken.None);
            Assert.Single(l);

            var tok = srv.Richieste[0];
            Assert.Equal(HttpMethod.Post, tok.Metodo);
            Assert.Contains("grant_type=refresh_token", tok.Corpo);
            Assert.Contains("refresh_token=rt-vecchio", tok.Corpo);
            Assert.Contains("client_secret=segreto", tok.Corpo);
            var get = srv.Richieste.Last();
            Assert.Equal("Bearer at-1", get.Auth);
            Assert.StartsWith("https://www.googleapis.com/calendar/v3/calendars/primary/events?", get.Url);
            Assert.Contains("singleEvents=true", get.Url);
            Assert.Contains("showDeleted=true", get.Url);
            Assert.Contains("timeMin=2026-12-01T00%3A00%3A00", get.Url);
            Assert.Equal(1, srv.Richieste.Count(r => r.Url.Contains("oauth2")));   // token tenuto in memoria e su file

            // il file resta protetto e contiene ancora il refresh token
            var salvato = Encoding.UTF8.GetString(Xor(File.ReadAllBytes(file)));
            Assert.Contains("rt-vecchio", salvato);
            Assert.Contains("at-1", salvato);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public async Task Microsoft_Usa_Prefer_E_Tiene_Il_Nuovo_Refresh_Token()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ghiotto_tok_" + Guid.NewGuid().ToString("N"));
        try
        {
            var file = FileTokenFinto(dir, b => b);
            var srv = new ServerFinto();
            srv.Risposta = (r, corpo) =>
                r.RequestUri!.Host == "login.microsoftonline.com"
                    ? (HttpStatusCode.OK, "{\"access_token\":\"at-ms\",\"refresh_token\":\"rt-nuovo\",\"expires_in\":3600}")
                    : r.Method == HttpMethod.Post ? (HttpStatusCode.Created, "{\"id\":\"nuovo-id\"}")
                    : r.Method == HttpMethod.Delete ? (HttpStatusCode.NotFound, "{}")
                    : (HttpStatusCode.OK, "{\"value\":[]}");
            var imp = new Impostazioni { MicrosoftClientId = "ms-cid" };
            var m = new CalendarioMicrosoft(imp, file, http: new HttpClient(srv));

            Assert.Empty(await m.Leggi(DateTime.Today, DateTime.Today.AddDays(1), CancellationToken.None));
            var tok = srv.Richieste[0];
            Assert.Contains("scope=offline_access", tok.Corpo);
            Assert.DoesNotContain("client_secret", tok.Corpo);
            Assert.Contains("rt-nuovo", File.ReadAllText(file));

            var get = srv.Richieste[1];
            Assert.StartsWith("https://graph.microsoft.com/v1.0/me/calendarView?", get.Url);
            Assert.Equal($"outlook.timezone=\"{TimeZoneInfo.Local.Id}\"", get.Prefer);

            var id = await m.Crea(new Appuntamento { Titolo = "Prova", Inizio = DateTime.Today.AddHours(15) }, CancellationToken.None);
            Assert.Equal("nuovo-id", id);
            await m.Elimina("non-esiste", CancellationToken.None);   // 404: gia' sparito, nessun errore
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    // ---- lo storico di Outlook: Graph non accetta finestre troppo lunghe, i dieci anni si chiedono a pezzi
    [Fact]
    public void Microsoft_LaFinestraDiSempreE_UnaDomandaSola_LoStoricoVaAPezzi()
    {
        var ora = new DateTime(2026, 12, 23, 18, 0, 0);
        var solita = CalendarioMicrosoft.Pezzi(ora.AddDays(-30), ora.AddDays(365)).ToList();
        Assert.Equal(new[] { (ora.AddDays(-30), ora.AddDays(365)) }, solita);                 // come prima: una domanda
        var storico = CalendarioMicrosoft.Pezzi(ora.AddDays(-Sincronizzatore.GiorniDiStorico), ora.AddDays(365)).ToList();
        Assert.Equal(11, storico.Count);
        Assert.Equal(ora.AddDays(-Sincronizzatore.GiorniDiStorico), storico[0].Da);
        Assert.Equal(ora.AddDays(365), storico[^1].A);
        Assert.All(storico, p => Assert.InRange((p.A - p.Da).TotalDays, 0.5, CalendarioMicrosoft.GiorniPerDomanda));
        Assert.All(storico.Zip(storico.Skip(1)), c => Assert.Equal(c.First.A, c.Second.Da));   // uno dopo l'altro, senza buchi
        Assert.Empty(CalendarioMicrosoft.Pezzi(ora, ora));
    }

    [Fact]
    public async Task Microsoft_LoStoricoSiChiedeAPezzi_EUnEventoACavalloContaUnaVolta()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ghiotto_tok_" + Guid.NewGuid().ToString("N"));
        try
        {
            var file = FileTokenFinto(dir, b => b);
            var srv = new ServerFinto();
            int domande = 0;
            srv.Risposta = (r, corpo) =>
            {
                if (r.RequestUri!.Host == "login.microsoftonline.com") return (HttpStatusCode.OK, "{\"access_token\":\"at-ms\",\"refresh_token\":\"rt-nuovo\",\"expires_in\":3600}");
                int n = ++domande;
                // ogni pezzo da' un evento suo e uno che dura a cavallo di due pezzi (lo stesso id): quello conta una volta sola
                return (HttpStatusCode.OK, "{\"value\":[" +
                    "{\"id\":\"solo-" + n + "\",\"subject\":\"Evento " + n + "\",\"start\":{\"dateTime\":\"2020-01-01T10:00:00\"},\"end\":{\"dateTime\":\"2020-01-01T11:00:00\"}}," +
                    "{\"id\":\"cavallo\",\"subject\":\"Viaggio\",\"start\":{\"dateTime\":\"2020-01-01T10:00:00\"},\"end\":{\"dateTime\":\"2020-01-03T11:00:00\"}}]}");
            };
            var m = new CalendarioMicrosoft(new Impostazioni { MicrosoftClientId = "ms-cid" }, file, http: new HttpClient(srv));
            var ora = new DateTime(2026, 12, 23, 18, 0, 0);

            var l = await m.Leggi(ora.AddDays(-Sincronizzatore.GiorniDiStorico), ora.AddDays(365), CancellationToken.None);
            var viste = srv.Richieste.Where(x => x.Url.Contains("/me/calendarView?")).ToList();
            Assert.Equal(11, viste.Count);
            Assert.Equal(12, l.Count);                                    // 11 eventi diversi + quello a cavallo, una volta
            Assert.Single(l, e => e.Id == "cavallo");
            // ogni domanda sta sotto il tetto, e insieme coprono tutta la finestra senza buchi
            var finestre = viste.Select(x => System.Web.HttpUtility.ParseQueryString(new Uri(x.Url).Query))
                                .Select(q => (Da: DateTime.Parse(q["startDateTime"]!, System.Globalization.CultureInfo.InvariantCulture),
                                              A: DateTime.Parse(q["endDateTime"]!, System.Globalization.CultureInfo.InvariantCulture))).ToList();
            Assert.Equal(ora.AddDays(-Sincronizzatore.GiorniDiStorico), finestre[0].Da);
            Assert.Equal(ora.AddDays(365), finestre[^1].A);
            Assert.All(finestre, f => Assert.True((f.A - f.Da).TotalDays <= CalendarioMicrosoft.GiorniPerDomanda));
            Assert.All(finestre.Zip(finestre.Skip(1)), c => Assert.Equal(c.First.A, c.Second.Da));

            // la finestra di sempre resta una domanda sola
            srv.Richieste.Clear();
            await m.Leggi(ora.AddDays(-30), ora.AddDays(365), CancellationToken.None);
            Assert.Single(srv.Richieste, x => x.Url.Contains("/me/calendarView?"));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void GoogleEOutlook_HannoLoStoricoDiDieciAnni_ComeThunderbird()
    {
        ICalendarioRemoto g = new CalendarioGoogle(new Impostazioni(), Path.Combine(Path.GetTempPath(), "non-c-e-g.bin"));
        ICalendarioRemoto m = new CalendarioMicrosoft(new Impostazioni(), Path.Combine(Path.GetTempPath(), "non-c-e-m.bin"));
        ICalendarioRemoto link = new CalendarioIcs(() => Array.Empty<string>());
        ICalendarioRemoto tb = new CalendarioThunderbird(() => null);
        foreach (var r in new[] { g, m, link })
        {
            Assert.Equal(30, r.GiorniIndietro);                           // allineati (anche le cancellazioni) nel mese di sempre
            Assert.Equal(3650, r.GiorniStorico);                          // ma letti, ogni tanto, dieci anni indietro
        }
        Assert.Equal(3650, tb.GiorniIndietro);                            // Thunderbird sta sul computer: tutto, ogni volta
        Assert.Equal(3650, tb.GiorniStorico);
    }

    [Fact]
    public async Task Token_Revocato_Vuol_Dire_Non_Collegato()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ghiotto_tok_" + Guid.NewGuid().ToString("N"));
        try
        {
            var file = FileTokenFinto(dir, b => b);
            var srv = new ServerFinto { Risposta = (_, _) => (HttpStatusCode.BadRequest, "{\"error\":\"invalid_grant\"}") };
            var g = new CalendarioGoogle(new Impostazioni { GoogleClientId = "cid" }, file, http: new HttpClient(srv));
            Assert.False(await g.Collegato());
            Assert.False(File.Exists(file));
            await Assert.ThrowsAsync<CalendarioNonCollegatoException>(() => g.Leggi(DateTime.Today, DateTime.Today.AddDays(1), CancellationToken.None));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }
}
