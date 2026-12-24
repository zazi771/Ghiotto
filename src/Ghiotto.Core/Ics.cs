using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Ghiotto.Core;

/// <summary>
/// Calendario letto da un "indirizzo segreto" iCal (Google: Impostazioni > Integra calendario; Outlook: Pubblica calendario).
/// Niente chiavi ne' accessi: basta incollare il link. Solo lettura: gli appuntamenti del telefono arrivano a Ghiotto,
/// quelli dettati a Ghiotto restano sul computer.
/// </summary>
public sealed class CalendarioIcs : ICalendarioRemoto
{
    readonly Func<IReadOnlyList<string>> link;
    readonly HttpClient http;

    public CalendarioIcs(Func<IReadOnlyList<string>> link, HttpClient? http = null)
    {
        this.link = link;
        this.http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
    }

    public string Nome => "link";
    public bool SoloLettura => true;
    /// <summary>Anche gli anni passati che il link da' ancora (chi lo pubblica puo' tagliarli: quelli gia' portati qui restano).</summary>
    public int GiorniStorico => Sincronizzatore.GiorniDiStorico;
    public Task<bool> Collegato() => Task.FromResult(link().Count > 0);
    public Task Collega(Func<string, Task> apriBrowser, CancellationToken ct) => Task.CompletedTask;

    /// <summary>"webcal://..." e spazi: lo si sistema. Null se non sembra un link di calendario.</summary>
    public static string? Normalizza(string? s)
    {
        s = (s ?? "").Trim().Trim('"', '\'', '<', '>');
        if (s.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase)) s = "https://" + s[9..];
        if (!Uri.TryCreate(s, UriKind.Absolute, out var u) || (u.Scheme != "https" && u.Scheme != "http")) return null;
        return u.ToString();
    }

    /// <summary>Scarica il link e controlla che sia davvero un calendario. Ritorna quanti eventi ha (o lancia con un messaggio chiaro).</summary>
    public async Task<int> Prova(string url, CancellationToken ct)
    {
        var testo = await Scarica(url, ct);
        if (!testo.Contains("BEGIN:VCALENDAR")) throw new InvalidDataException("Questo link non è un calendario: serve quello che finisce con .ics");
        return Ics.Eventi(testo, DateTime.Now.AddDays(-30), DateTime.Now.AddDays(365)).Count;
    }

    async Task<string> Scarica(string url, CancellationToken ct)
    {
        using var r = await http.GetAsync(url, ct);
        if (r.StatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.Unauthorized)
            throw new InvalidDataException("Il link non funziona più (forse è stato reimpostato): copialo di nuovo.");
        r.EnsureSuccessStatusCode();
        return await r.Content.ReadAsStringAsync(ct);
    }

    public async Task<List<EventoRemoto>> Leggi(DateTime da, DateTime a, CancellationToken ct)
    {
        var tutti = new List<EventoRemoto>();
        foreach (var url in link())
        {
            // ogni link ha il suo prefisso: due calendari con lo stesso UID non si confondono
            var pre = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(Encoding.UTF8.GetBytes(url)))[..8] + ":";
            var testo = await Scarica(url, ct);
            // pagina d'errore al posto del calendario: meglio non leggere niente che cancellare tutto
            if (!testo.Contains("BEGIN:VCALENDAR")) throw new InvalidDataException("il link non ha dato un calendario");
            tutti.AddRange(Ics.Eventi(testo, da, a).Select(e => e with { Id = pre + e.Id }));
        }
        return tutti;
    }

    const string Sola = "Il calendario col link si può solo leggere.";
    public Task<string> Crea(Appuntamento a, CancellationToken ct) => throw new NotSupportedException(Sola);
    public Task Aggiorna(Appuntamento a, CancellationToken ct) => throw new NotSupportedException(Sola);
    public Task Elimina(string idEsterno, CancellationToken ct) => throw new NotSupportedException(Sola);
}

/// <summary>Lettore iCalendar (RFC 5545) quanto basta: eventi, ripetizioni (RRULE/EXDATE/RECURRENCE-ID), fusi orari.</summary>
public static class Ics
{
    internal sealed record Prop(string Nome, Dictionary<string, string> Par, string Valore);

    static List<string> Righe(string testo)
    {
        var righe = new List<string>();
        foreach (var r in testo.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            if (r.Length > 0 && (r[0] == ' ' || r[0] == '\t') && righe.Count > 0) righe[^1] += r[1..];   // riga piegata
            else righe.Add(r);
        }
        return righe;
    }

    internal static Prop? Leggi(string riga)
    {
        // il nome e i parametri finiscono al primo ':' fuori dalle virgolette
        bool virg = false; int due = -1;
        for (int i = 0; i < riga.Length; i++)
        {
            if (riga[i] == '"') virg = !virg;
            else if (riga[i] == ':' && !virg) { due = i; break; }
        }
        if (due < 0) return null;
        var testa = riga[..due].Split(';');
        var par = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in testa.Skip(1))
        {
            var k = p.IndexOf('=');
            if (k > 0) par[p[..k]] = p[(k + 1)..].Trim('"');
        }
        return new Prop(testa[0].ToUpperInvariant(), par, riga[(due + 1)..]);
    }

    static string Testo(string v) =>
        v.Replace("\\n", " ").Replace("\\N", " ").Replace("\\,", ",").Replace("\\;", ";").Replace("\\\\", "\\").Trim();

    internal static TimeZoneInfo? Fuso(string? tzid)
    {
        if (string.IsNullOrEmpty(tzid)) return null;
        tzid = tzid.Trim('/');
        try { return TimeZoneInfo.FindSystemTimeZoneById(tzid); } catch { }
        try { if (TimeZoneInfo.TryConvertIanaIdToWindowsId(tzid, out var w)) return TimeZoneInfo.FindSystemTimeZoneById(w); } catch { }
        try { if (TimeZoneInfo.TryConvertWindowsIdToIanaId(tzid, out var i)) return TimeZoneInfo.FindSystemTimeZoneById(i); } catch { }
        return null;
    }

    /// <summary>Una data dell'ics: ora "da muro" nel suo fuso + come portarla all'ora locale.</summary>
    readonly record struct Data(DateTime Muro, bool Giorno, bool Utc, TimeZoneInfo? Tz)
    {
        public DateTime Locale()
        {
            if (Giorno) return Muro.Date.AddHours(9);                 // tutto il giorno: alle 9 (come Google)
            if (Utc) return DateTime.SpecifyKind(Muro, DateTimeKind.Utc).ToLocalTime();
            if (Tz != null)
            {
                try { return TimeZoneInfo.ConvertTime(DateTime.SpecifyKind(Muro, DateTimeKind.Unspecified), Tz, TimeZoneInfo.Local); }
                catch { }
            }
            return Muro;
        }
        public Data Con(DateTime muro) => this with { Muro = muro };
        public string Chiave => Giorno ? Muro.ToString("yyyyMMdd", CultureInfo.InvariantCulture)
                                       : (Utc ? Locale() : Muro).ToString("yyyyMMdd'T'HHmm", CultureInfo.InvariantCulture);
    }

    static Data? Leggi(Prop? p)
    {
        if (p == null) return null;
        var v = p.Valore.Trim().Split(',')[0];
        bool utc = v.EndsWith('Z'); v = v.TrimEnd('Z');
        bool giorno = v.Length == 8 || (p.Par.TryGetValue("VALUE", out var t) && t.Equals("DATE", StringComparison.OrdinalIgnoreCase));
        string[] formati = { "yyyyMMdd'T'HHmmss", "yyyyMMdd'T'HHmm", "yyyyMMdd" };
        if (!DateTime.TryParseExact(v, formati, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return null;
        p.Par.TryGetValue("TZID", out var tz);
        return new Data(d, giorno, utc, Fuso(tz));
    }

    static List<Data> Lista(IEnumerable<Prop> ps)
    {
        var l = new List<Data>();
        foreach (var p in ps)
            foreach (var v in p.Valore.Split(','))
                if (Leggi(p with { Valore = v }) is Data d) l.Add(d);
        return l;
    }

    static TimeSpan? Durata(string? s)
    {
        if (string.IsNullOrEmpty(s)) return null;
        var m = Regex.Match(s, @"^([+-])?P(?:(\d+)W)?(?:(\d+)D)?(?:T(?:(\d+)H)?(?:(\d+)M)?(?:(\d+)S)?)?$");
        if (!m.Success) return null;
        int N(int g) => m.Groups[g].Success ? int.Parse(m.Groups[g].Value) : 0;
        var t = new TimeSpan(N(2) * 7 + N(3), N(4), N(5), N(6));
        return m.Groups[1].Value == "-" ? -t : t;
    }

    /// <summary>Tutti gli eventi (ripetizioni espanse) che iniziano tra da e a, in ora locale.</summary>
    public static List<EventoRemoto> Eventi(string testo, DateTime da, DateTime a)
    {
        // 1. si raccolgono i VEVENT
        var eventi = new List<List<Prop>>();
        List<Prop>? cur = null; int prof = 0;
        foreach (var r in Righe(testo))
        {
            if (r.StartsWith("BEGIN:VEVENT", StringComparison.OrdinalIgnoreCase)) { cur = new(); prof = 0; continue; }
            if (r.StartsWith("END:VEVENT", StringComparison.OrdinalIgnoreCase)) { if (cur != null) eventi.Add(cur); cur = null; continue; }
            if (cur == null) continue;
            if (r.StartsWith("BEGIN:", StringComparison.OrdinalIgnoreCase)) { prof++; continue; }   // VALARM dentro l'evento
            if (r.StartsWith("END:", StringComparison.OrdinalIgnoreCase)) { prof--; continue; }
            if (prof == 0 && Leggi(r) is Prop p) cur.Add(p);
        }

        // 2. eccezioni (un'occorrenza spostata o cancellata): UID + data originale
        Prop? Uno(List<Prop> e, string n) => e.FirstOrDefault(p => p.Nome == n);
        var eccezioni = new Dictionary<string, List<Prop>>();
        foreach (var e in eventi)
            if (Uno(e, "RECURRENCE-ID") is Prop rid && Uno(e, "UID") is Prop u && Leggi(rid) is Data dr)
                eccezioni[u.Valore + "@" + dr.Chiave] = e;

        var out_ = new List<EventoRemoto>();
        foreach (var e in eventi)
        {
            try
            {
                if (Uno(e, "RECURRENCE-ID") != null) continue;     // aggiunte sotto, al posto dell'occorrenza
                if (Leggi(Uno(e, "DTSTART")) is not Data inizio) continue;
                var uid = Uno(e, "UID")?.Valore ?? (inizio.Chiave + Uno(e, "SUMMARY")?.Valore);
                var titolo = Testo(Uno(e, "SUMMARY")?.Valore ?? "");
                var mod = Leggi(Uno(e, "LAST-MODIFIED")) ?? Leggi(Uno(e, "DTSTAMP"));
                var modLoc = mod?.Locale() ?? DateTime.MinValue;
                var cancellato = Uno(e, "STATUS")?.Valore.Trim().Equals("CANCELLED", StringComparison.OrdinalIgnoreCase) == true;
                var fineD = Leggi(Uno(e, "DTEND"));
                var durata = fineD is Data f ? f.Locale() - inizio.Locale() : Durata(Uno(e, "DURATION")?.Valore);

                EventoRemoto Crea(string id, Data quando, string t, TimeSpan? dur, DateTime m, bool canc)
                {
                    var ini = quando.Locale();
                    DateTime? fine = quando.Giorno || dur is not TimeSpan x || x <= TimeSpan.Zero ? null : ini + x;
                    return new EventoRemoto(id, t, ini, fine, m, canc);
                }
                void Aggiungi(Data occ)
                {
                    var chiave = uid + "@" + occ.Chiave;
                    if (eccezioni.TryGetValue(chiave, out var ex))
                    {
                        if (Leggi(Uno(ex, "DTSTART")) is not Data di) return;
                        var fx = Leggi(Uno(ex, "DTEND"));
                        var dx = fx is Data ff ? ff.Locale() - di.Locale() : Durata(Uno(ex, "DURATION")?.Valore) ?? durata;
                        var cx = Uno(ex, "STATUS")?.Valore.Trim().Equals("CANCELLED", StringComparison.OrdinalIgnoreCase) == true;
                        var mx = (Leggi(Uno(ex, "LAST-MODIFIED")) ?? Leggi(Uno(ex, "DTSTAMP")))?.Locale() ?? modLoc;
                        var ev = Crea(chiave, di, Testo(Uno(ex, "SUMMARY")?.Valore ?? titolo), dx, mx, cx);
                        if (ev.Inizio >= da && ev.Inizio < a && !ev.Cancellato) out_.Add(ev);
                        return;
                    }
                    var ev2 = Crea(chiave, occ, titolo, durata, modLoc, cancellato);
                    if (ev2.Inizio >= da && ev2.Inizio < a && !ev2.Cancellato) out_.Add(ev2);
                }

                if (Uno(e, "RRULE") is not Prop rr)
                {
                    var ev = Crea(uid, inizio, titolo, durata, modLoc, cancellato);
                    if (ev.Inizio >= da && ev.Inizio < a && !ev.Cancellato) out_.Add(ev);
                    continue;
                }
                if (cancellato) continue;
                var esclusi = Lista(e.Where(p => p.Nome == "EXDATE")).Select(x => x.Chiave).ToHashSet();
                foreach (var occ in Ripeti(inizio, rr.Valore, a.AddDays(1)))
                    if (!esclusi.Contains(occ.Chiave)) Aggiungi(occ);
            }
            catch { /* evento strano: saltato */ }
        }
        return out_;
    }

    static readonly string[] Giorni = { "SU", "MO", "TU", "WE", "TH", "FR", "SA" };

    /// <summary>Le occorrenze di una RRULE (ora "da muro" nel fuso dell'evento), fino a "fino".</summary>
    static IEnumerable<Data> Ripeti(Data inizio, string regola, DateTime fino)
    {
        var r = regola.Split(';').Select(x => x.Split('=', 2)).Where(x => x.Length == 2)
                      .ToDictionary(x => x[0].ToUpperInvariant(), x => x[1].ToUpperInvariant());
        var freq = r.GetValueOrDefault("FREQ", "");
        int intervallo = int.TryParse(r.GetValueOrDefault("INTERVAL"), out var iv) && iv > 0 ? iv : 1;
        int? conta = int.TryParse(r.GetValueOrDefault("COUNT"), out var c) ? c : null;
        DateTime? until = null;
        if (r.TryGetValue("UNTIL", out var u) && Leggi(new Prop("UNTIL", new(), u)) is Data du)
            until = du.Utc && inizio.Tz != null ? TimeZoneInfo.ConvertTimeFromUtc(du.Muro, inizio.Tz)
                  : du.Utc ? DateTime.SpecifyKind(du.Muro, DateTimeKind.Utc).ToLocalTime() : du.Giorno ? du.Muro.Date.AddDays(1).AddTicks(-1) : du.Muro;
        var byDay = r.TryGetValue("BYDAY", out var bd)
            ? bd.Split(',').Select(x => Regex.Match(x, @"^([+-]?\d+)?(SU|MO|TU|WE|TH|FR|SA)$")).Where(m => m.Success)
                 .Select(m => (n: m.Groups[1].Success ? int.Parse(m.Groups[1].Value) : 0, g: Array.IndexOf(Giorni, m.Groups[2].Value))).ToList()
            : new();
        var byMonthDay = r.TryGetValue("BYMONTHDAY", out var bm) ? bm.Split(',').Select(x => int.TryParse(x, out var n) ? n : 0).Where(n => n != 0).ToList() : new();

        var d0 = inizio.Muro; var ora = d0.TimeOfDay;
        int fatte = 0, giri = 0;
        bool Fine(DateTime d) => (until is DateTime ut && d > ut) || d > fino || (conta is int k && fatte >= k);

        IEnumerable<DateTime> Periodo(int k)
        {
            switch (freq)
            {
                case "DAILY": yield return d0.AddDays((double)k * intervallo); break;
                case "WEEKLY":
                {
                    var settimana = d0.Date.AddDays(-(((int)d0.DayOfWeek + 6) % 7)).AddDays(7.0 * k * intervallo);   // lunedi'
                    var giorni = byDay.Count > 0 ? byDay.Select(x => x.g).ToList() : new List<int> { (int)d0.DayOfWeek };
                    foreach (var g in giorni.Select(g => (g + 6) % 7).Distinct().OrderBy(x => x)) yield return settimana.AddDays(g) + ora;
                    break;
                }
                case "MONTHLY":
                {
                    var m = new DateTime(d0.Year, d0.Month, 1).AddMonths(k * intervallo);
                    int giorniMese = DateTime.DaysInMonth(m.Year, m.Month);
                    var lista = new List<DateTime>();
                    if (byDay.Count > 0)
                        foreach (var (n, g) in byDay)
                        {
                            var tutti = Enumerable.Range(1, giorniMese).Select(x => m.AddDays(x - 1)).Where(x => (int)x.DayOfWeek == g).ToList();
                            if (n == 0) lista.AddRange(tutti);
                            else if (n > 0 && n <= tutti.Count) lista.Add(tutti[n - 1]);
                            else if (n < 0 && -n <= tutti.Count) lista.Add(tutti[tutti.Count + n]);
                        }
                    else
                        foreach (var md in byMonthDay.Count > 0 ? byMonthDay : new List<int> { d0.Day })
                        {
                            var g = md > 0 ? md : giorniMese + md + 1;
                            if (g >= 1 && g <= giorniMese) lista.Add(m.AddDays(g - 1));
                        }
                    foreach (var x in lista.Distinct().OrderBy(x => x)) yield return x + ora;
                    break;
                }
                case "YEARLY":
                {
                    var anno = d0.Year + k * intervallo;
                    if (d0.Month == 2 && d0.Day == 29 && !DateTime.IsLeapYear(anno)) break;
                    yield return new DateTime(anno, d0.Month, d0.Day) + ora;
                    break;
                }
            }
        }

        if (freq is not ("DAILY" or "WEEKLY" or "MONTHLY" or "YEARLY")) { yield return inizio; yield break; }
        for (int k = 0; giri < 20000; k++)
        {
            bool vuoto = true;
            foreach (var d in Periodo(k))
            {
                giri++; vuoto = false;
                if (d < d0) continue;
                if (Fine(d)) yield break;
                fatte++;
                yield return inizio.Con(d);
            }
            if (vuoto && k > 1000) yield break;
            if (Periodo(k).Any() && Periodo(k).Min() > fino) yield break;
            if (!Periodo(k).Any() && freq == "YEARLY" && d0.AddYears(k * intervallo) > fino) yield break;
        }
    }
}
