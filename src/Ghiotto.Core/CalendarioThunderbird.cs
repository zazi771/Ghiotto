using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace Ghiotto.Core;

/// <summary>
/// Il calendario di Thunderbird (quello dentro il programma della posta), letto dai suoi file sul computer:
/// calendar-data/local.sqlite (i calendari "su questo computer") e calendar-data/cache.sqlite (la copia che Thunderbird
/// tiene dei calendari in rete). Deciso dall'utente il 23 dicembre: vale come i calendari collegati di Google/Outlook
/// (gli impegni si dicono, i promemoria bussano, si vedono nel calendario e si trovano nelle ricerche, anche nel passato).
///
/// SOLA LETTURA, e alla larga dai file di Thunderbird: non si aprono mai con SQLite (che ci scriverebbe accanto i suoi
/// file di servizio); se ne fa una copia in una cartella temporanea, si legge quella e la si butta.
///
/// Com'e' fatto l'archivio (controllato sul codice di Thunderbird, schema 23/24):
///  - cal_events: una riga per evento; le date sono microsecondi dal 1970 in UTC, col fuso accanto (event_start_tz).
///    Fuso "floating" (o vuoto) = "ora da muro": il numero e' gia' l'ora scritta, come fosse UTC. flags & 8 = tutto il giorno.
///  - cal_recurrence: le righe RRULE/EXDATE/RDATE (testo iCalendar) degli eventi che si ripetono (flags & 16).
///  - le volte spostate o cambiate di una serie sono altre righe di cal_events con lo stesso id e recurrence_id pieno.
///  - offline_journal = 4: cancellato (in attesa di dirlo alla rete). ical_status = CANCELLED: annullato.
///  - i calendari veri stanno in prefs.js (calendar.registry.ID.*): quelli spenti ("disabled") o tolti dalla vista
///    (senza "calendar-main-in-composite") non si leggono, come non si vedono in Thunderbird.
/// Gli eventi diventano testo iCalendar e li espande <see cref="Ics.Eventi"/>, lo stesso lettore dei calendari col link.
/// </summary>
public sealed class CalendarioThunderbird : ICalendarioRemoto
{
    readonly Func<string?> profilo;
    readonly string copie;
    readonly object chiave = new();
    string firmaLetta = "";
    Letto? letto;

    /// <param name="profilo">La cartella del profilo di Thunderbird (null = non c'e').</param>
    /// <param name="cartellaCopie">Dove fare la copia da leggere (se manca: la cartella temporanea di Windows).</param>
    public CalendarioThunderbird(Func<string?> profilo, string? cartellaCopie = null)
    {
        this.profilo = profilo;
        copie = cartellaCopie ?? Path.Combine(Path.GetTempPath(), "ghiotto_calendario_thunderbird");
    }

    public string Nome => "thunderbird";
    public bool SoloLettura => true;
    /// <summary>Anche il passato: gli eventi vecchi servono alle domande tipo "quando sono andato dal dentista l'anno scorso".</summary>
    public int GiorniIndietro => Sincronizzatore.GiorniDiStorico;
    /// <summary>Quanti eventi ha dato l'ultima lettura (0 = calendario vuoto, o mai letto).</summary>
    public int Letti { get; private set; }

    public Task Collega(Func<string, Task> apriBrowser, CancellationToken ct) => Task.CompletedTask;
    public Task<bool> Collegato() => Task.FromResult(Archivi().Count > 0);

    const string Sola = "Il calendario di Thunderbird si può solo leggere.";
    public Task<string> Crea(Appuntamento a, CancellationToken ct) => throw new NotSupportedException(Sola);
    public Task Aggiorna(Appuntamento a, CancellationToken ct) => throw new NotSupportedException(Sola);
    public Task Elimina(string idEsterno, CancellationToken ct) => throw new NotSupportedException(Sola);

    /// <summary>I file del calendario che ci sono (local.sqlite e cache.sqlite).</summary>
    List<string> Archivi()
    {
        var l = new List<string>();
        try
        {
            if (profilo() is not { Length: > 0 } p) return l;
            foreach (var nome in new[] { "local.sqlite", "cache.sqlite" })
            {
                var f = Path.Combine(p, "calendar-data", nome);
                if (File.Exists(f)) l.Add(f);
            }
        }
        catch { }
        return l;
    }

    public Task<List<EventoRemoto>> Leggi(DateTime da, DateTime a, CancellationToken ct)
    {
        lock (chiave)
        {
            var archivi = Archivi();
            if (archivi.Count == 0) { Letti = 0; return Task.FromResult(new List<EventoRemoto>()); }
            var prefs = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(archivi[0])!)!, "prefs.js");

            // se i file non sono cambiati dall'ultima volta non si ricopiano: si riusa quello che si era letto
            var firma = Firma(archivi.SelectMany(f => new[] { f, f + "-wal" }).Append(prefs));
            if (letto == null || firma != firmaLetta)
            {
                var ammessi = CalendariInVista(prefs);
                var righe = new List<Riga>(); var regole = new Dictionary<(string Cal, string Id), List<string>>();
                foreach (var f in archivi) { ct.ThrowIfCancellationRequested(); LeggiArchivio(f, ammessi, righe, regole); }
                letto = Componi(righe, regole);
                firmaLetta = firma;
            }

            var eventi = Ics.Eventi(letto.Testo, da, a)
                .Select(e => e with { Titolo = letto.Titolo(e.Titolo) })
                // lo stesso impegno in due calendari (es. quello in rete e la sua copia sul computer) conta una volta
                .OrderBy(e => e.Id, StringComparer.Ordinal)
                .GroupBy(e => (Ghiotto.Core.Testo.Normalizza(e.Titolo), e.Inizio)).Select(g => g.First())
                .OrderBy(e => e.Inizio).ThenBy(e => e.Id, StringComparer.Ordinal).ToList();
            Letti = eventi.Count;
            return Task.FromResult(eventi);
        }
    }

    // ------------------------------------------------------------------ i file

    static string Firma(IEnumerable<string> file)
    {
        var sb = new StringBuilder();
        foreach (var f in file)
        {
            try { var i = new FileInfo(f); sb.Append(f).Append('|').Append(i.Exists ? i.Length : -1).Append('|').Append(i.Exists ? i.LastWriteTimeUtc.Ticks : 0).Append('\n'); }
            catch { sb.Append(f).Append("|?\n"); }
        }
        return sb.ToString();
    }

    static void Copia(string da, string a)
    {
        // (FileShare larga: Thunderbird resta libero di leggere e scrivere mentre si copia)
        using var i = new FileStream(da, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
        using var o = new FileStream(a, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16);
        i.CopyTo(o);
    }

    static void Butta(string file)
    {
        foreach (var f in new[] { file, file + "-wal", file + "-shm", file + "-journal" })
            try { if (File.Exists(f)) File.Delete(f); } catch { }
    }

    /// <summary>Copia l'archivio (e il suo "-wal", dove Thunderbird tiene le ultime modifiche) e legge la copia.
    /// Se Thunderbird ci sta scrivendo proprio in quel momento si riprova; alla terza si rinuncia per questo giro
    /// (meglio non leggere niente che leggere a meta': chi sincronizza, se la lettura fallisce, non tocca niente).</summary>
    void LeggiArchivio(string file, HashSet<string>? ammessi, List<Riga> righe, Dictionary<(string, string), List<string>> regole)
    {
        Directory.CreateDirectory(copie);
        var copia = Path.Combine(copie, Path.GetFileNameWithoutExtension(file) + "_" + Guid.NewGuid().ToString("N")[..8] + ".sqlite");
        try
        {
            bool ferma = false;
            for (int giro = 0; giro < 3 && !ferma; giro++)
            {
                if (giro > 0) Thread.Sleep(200);
                Butta(copia);
                var prima = Firma(new[] { file, file + "-wal" });
                Copia(file, copia);
                if (File.Exists(file + "-wal")) Copia(file + "-wal", copia + "-wal");
                ferma = Firma(new[] { file, file + "-wal" }) == prima;
            }
            if (!ferma) throw new IOException("Thunderbird sta scrivendo il calendario proprio adesso");

            // (sulla COPIA si puo' anche scrivere: serve a SQLite per rimettere a posto le ultime modifiche del "-wal")
            var dove = new SqliteConnectionStringBuilder { DataSource = copia, Mode = SqliteOpenMode.ReadWrite, Pooling = false }.ToString();
            using var db = new SqliteConnection(dove);
            db.Open();
            LeggiTabelle(db, ammessi, righe, regole);
        }
        finally { Butta(copia); }
    }

    static HashSet<string> Colonne(SqliteConnection db, string tabella)
    {
        var s = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var c = db.CreateCommand();
        c.CommandText = $"PRAGMA table_info({tabella})";
        using var r = c.ExecuteReader();
        while (r.Read()) s.Add(r.GetString(1));
        return s;
    }

    static void LeggiTabelle(SqliteConnection db, HashSet<string>? ammessi, List<Riga> righe, Dictionary<(string, string), List<string>> regole)
    {
        var col = Colonne(db, "cal_events");
        if (col.Count == 0) return;                               // calendario mai usato: la tabella non c'e' ancora
        foreach (var serve in new[] { "id", "event_start", "flags" })
            if (!col.Contains(serve)) throw new InvalidDataException("archivio del calendario di Thunderbird non riconosciuto (manca " + serve + ")");
        string C(string nome) => col.Contains(nome) ? nome : "NULL";

        using (var c = db.CreateCommand())
        {
            c.CommandText = $@"SELECT {C("cal_id")}, id, {C("title")}, event_start, {C("event_end")}, {C("event_start_tz")}, {C("event_end_tz")}, flags,
                                      {C("recurrence_id")}, {C("recurrence_id_tz")}, {C("ical_status")}, {C("last_modified")}, {C("offline_journal")}
                               FROM cal_events";
            using var r = c.ExecuteReader();
            while (r.Read())
            {
                try
                {
                    var cal = Stringa(r, 0) ?? ""; var id = Stringa(r, 1);
                    if (string.IsNullOrEmpty(id) || Numero(r, 3) is not long inizio) continue;
                    if (ammessi != null && !ammessi.Contains(cal)) continue;                 // calendario spento o tolto dalla vista
                    if (Numero(r, 12) == 4) continue;                                        // cancellato (in attesa della rete)
                    righe.Add(new Riga(cal, id, (Stringa(r, 2) ?? "").Trim(), inizio, Numero(r, 4), Stringa(r, 5), Stringa(r, 6), Numero(r, 7) ?? 0,
                                       Numero(r, 8), Stringa(r, 9), Stringa(r, 10), Numero(r, 11)));
                }
                catch { /* riga strana: saltata */ }
            }
        }

        var colR = Colonne(db, "cal_recurrence");
        if (!colR.Contains("icalString") || !colR.Contains("item_id")) return;      // (archivi molto vecchi: niente ripetizioni)
        using (var c = db.CreateCommand())
        {
            c.CommandText = $"SELECT {(colR.Contains("cal_id") ? "cal_id" : "NULL")}, item_id, icalString FROM cal_recurrence";
            using var r = c.ExecuteReader();
            while (r.Read())
            {
                var cal = Stringa(r, 0) ?? ""; var id = Stringa(r, 1); var testo = Stringa(r, 2);
                if (string.IsNullOrEmpty(id) || string.IsNullOrWhiteSpace(testo)) continue;
                if (!regole.TryGetValue((cal, id), out var l)) regole[(cal, id)] = l = new();
                l.Add(testo);
            }
        }
    }

    static string? Stringa(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture);
    static long? Numero(SqliteDataReader r, int i)
    {
        if (r.IsDBNull(i)) return null;
        return r.GetValue(i) switch
        {
            long l => l,
            double d when d > -9.2e18 && d < 9.2e18 => (long)d,
            string s when long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) => n,
            _ => null,
        };
    }

    static readonly Regex Pref = new(@"^\s*user_pref\(""calendar\.registry\.([^.""]+)\.([^""]+)"",\s*(.*?)\);\s*$", RegexOptions.Compiled);

    /// <summary>I calendari che in Thunderbird si vedono: registrati, non spenti, con la spunta nell'elenco dei calendari.
    /// null = non si sa (prefs.js non si legge, o non parla di calendari): allora si leggono tutti.</summary>
    internal static HashSet<string>? CalendariInVista(string prefsJs)
    {
        var cal = new Dictionary<string, Dictionary<string, string>>();
        try
        {
            if (!File.Exists(prefsJs)) return null;
            using var fs = new FileStream(prefsJs, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs, Encoding.UTF8);
            while (sr.ReadLine() is { } riga)
            {
                if (!riga.Contains("calendar.registry.", StringComparison.Ordinal)) continue;
                var m = Pref.Match(riga);
                if (!m.Success) continue;
                if (!cal.TryGetValue(m.Groups[1].Value, out var d)) cal[m.Groups[1].Value] = d = new(StringComparer.Ordinal);
                d[m.Groups[2].Value] = m.Groups[3].Value.Trim();
            }
        }
        catch { return null; }
        var registrati = cal.Where(k => k.Value.ContainsKey("type")).ToList();
        if (registrati.Count == 0) return null;
        var accesi = registrati.Where(k => !(k.Value.TryGetValue("disabled", out var v) && v == "true")).ToList();
        // la spunta "si vede nel calendario": Thunderbird la scrive solo per quelli in vista (se non la scrive per nessuno,
        // e' una versione che la chiama in un altro modo: allora valgono tutti quelli accesi)
        const string InVista = "calendar-main-in-composite";
        bool siUsa = registrati.Any(k => k.Value.ContainsKey(InVista));
        return accesi.Where(k => !siUsa || (k.Value.TryGetValue(InVista, out var v) && v == "true")).Select(k => k.Key).ToHashSet(StringComparer.Ordinal);
    }

    // ------------------------------------------------------------------ da righe a iCalendar

    sealed record Riga(string Cal, string Id, string Titolo, long Inizio, long? Fine, string? TzInizio, string? TzFine, long Flag,
                       long? Volta, string? TzVolta, string? Stato, long? Modificato);

    /// <summary>Quello che si e' letto: il testo iCalendar e i titoli (nel testo c'e' solo il loro numero: cosi' nessun
    /// carattere strano di un titolo puo' confondere il lettore).</summary>
    sealed record Letto(string Testo, List<string> Titoli)
    {
        public string Titolo(string segno) =>
            segno.Length > 1 && segno[0] == 'T' && int.TryParse(segno.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n < Titoli.Count ? Titoli[n] : segno;
    }

    enum Modo { Giorno, Muro, Utc, Fuso }
    /// <summary>Come e' scritta la data d'inizio di un evento: da li' dipende come vanno scritte le sue eccezioni,
    /// perche' il lettore le riconosce confrontando giorno e ora "da muro" nel fuso dell'evento.</summary>
    sealed record Forma(Modo Modo, TimeZoneInfo? Zona, string? Tzid, TimeSpan Ora);

    /// <summary>Un momento: assoluto (in UTC), oppure "da muro" (l'ora scritta, senza fuso), oppure solo un giorno.</summary>
    readonly record struct Quando(DateTime Valore, bool Assoluto, bool SoloGiorno);

    const string F = "yyyyMMdd'T'HHmmss", G = "yyyyMMdd";
    static string S(DateTime d, string formato) => d.ToString(formato, CultureInfo.InvariantCulture);

    static DateTime? Utc(long? micro)
    {
        if (micro is not long m) return null;
        const long Limite = 250_000_000_000_000_000;       // (circa 8000 anni di microsecondi: oltre non e' una data)
        return m is < -Limite or > Limite ? null : DateTime.UnixEpoch.AddTicks(m * 10);
    }

    static bool Fluttuante(string? tz) => string.IsNullOrWhiteSpace(tz) || tz.Equals("floating", StringComparison.OrdinalIgnoreCase);
    static bool EUtc(string? tz) => tz != null && (tz.Equals("UTC", StringComparison.OrdinalIgnoreCase) || tz.Equals("Z", StringComparison.OrdinalIgnoreCase));
    /// <summary>Il fuso con quel nome, se questo computer lo conosce e il nome si puo' scrivere cosi' com'e' in una riga.</summary>
    static TimeZoneInfo? Zona(string? tz) =>
        tz == null || Fluttuante(tz) || EUtc(tz) || tz.IndexOfAny(new[] { ':', ';', ',', '"', '\r', '\n' }) >= 0 ? null : Ics.Fuso(tz);

    /// <summary>Una data di cal_events come momento.</summary>
    static Quando Momento(DateTime utc, string? tz, bool giorno) =>
        Fluttuante(tz) ? new Quando(DateTime.SpecifyKind(utc, DateTimeKind.Unspecified), false, giorno) : new Quando(utc, true, giorno);

    static DateTime NelFuso(DateTime utc, TimeZoneInfo? z) => z != null ? TimeZoneInfo.ConvertTimeFromUtc(utc, z) : utc.ToLocalTime();

    /// <summary>La forma dell'inizio di un evento.</summary>
    static Forma FormaDi(DateTime utc, string? tz, bool giorno)
    {
        if (giorno) return new Forma(Modo.Giorno, EUtc(tz) ? TimeZoneInfo.Utc : Zona(tz), null, TimeSpan.Zero);
        if (Fluttuante(tz)) return new Forma(Modo.Muro, null, null, utc.TimeOfDay);
        if (EUtc(tz)) return new Forma(Modo.Utc, null, null, utc.TimeOfDay);
        if (Zona(tz) is { } z) return new Forma(Modo.Fuso, z, tz!.Trim('/'), TimeZoneInfo.ConvertTimeFromUtc(utc, z).TimeOfDay);
        // fuso che questo computer non conosce: il momento e' giusto lo stesso, lo si scrive nell'ora di qui
        return new Forma(Modo.Muro, null, null, utc.ToLocalTime().TimeOfDay);
    }

    /// <summary>Una riga di data (DTSTART, EXDATE, RECURRENCE-ID…) scritta nella forma dell'evento.</summary>
    static string Scrivi(string nome, Quando q, Forma f)
    {
        switch (f.Modo)
        {
            case Modo.Giorno:
                return $"{nome};VALUE=DATE:{S(q.Assoluto ? NelFuso(q.Valore, f.Zona) : q.Valore, G)}";
            case Modo.Utc:
            {
                var u = q.Assoluto && !q.SoloGiorno ? q.Valore
                      : q.SoloGiorno ? DateTime.SpecifyKind(q.Valore.Date + f.Ora, DateTimeKind.Utc)
                      : DateTime.SpecifyKind(q.Valore, DateTimeKind.Local).ToUniversalTime();
                return $"{nome}:{S(u, F)}Z";
            }
            case Modo.Fuso:
            {
                var m = q.Assoluto ? NelFuso(q.Valore, f.Zona) : q.Valore;
                if (q.SoloGiorno) m = m.Date + f.Ora;
                return $"{nome};TZID={f.Tzid}:{S(m, F)}";
            }
            default:
            {
                var m = q.Assoluto ? q.Valore.ToLocalTime() : q.Valore;
                if (q.SoloGiorno) m = m.Date + f.Ora;
                return $"{nome}:{S(m, F)}";
            }
        }
    }

    /// <summary>La data di un evento nella SUA forma (inizio e fine di un evento, anche di un'eccezione).</summary>
    static string ScriviSua(string nome, DateTime utc, string? tz, bool giorno) => Scrivi(nome, Momento(utc, tz, giorno), FormaDi(utc, tz, giorno));

    /// <summary>I valori di una riga EXDATE/RDATE di cal_recurrence.</summary>
    static IEnumerable<Quando> Date(Ics.Prop p)
    {
        p.Par.TryGetValue("TZID", out var tz);
        if (p.Par.TryGetValue("VALUE", out var tipo) && tipo.Equals("PERIOD", StringComparison.OrdinalIgnoreCase)) yield break;
        foreach (var v0 in p.Valore.Split(','))
        {
            var v = v0.Trim(); bool utc = v.EndsWith('Z'); v = v.TrimEnd('Z');
            if (!DateTime.TryParseExact(v, new[] { F, "yyyyMMdd'T'HHmm", G }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) continue;
            if (v.Length == 8) { yield return new Quando(d, false, true); continue; }
            if (utc || EUtc(tz)) { yield return new Quando(DateTime.SpecifyKind(d, DateTimeKind.Utc), true, false); continue; }
            Quando q = new(d, false, false);
            if (Zona(tz) is { } z)
                try { q = new Quando(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(d, DateTimeKind.Unspecified), z), true, false); } catch { }
            yield return q;
        }
    }

    static Letto Componi(List<Riga> righe, Dictionary<(string Cal, string Id), List<string>> regole)
    {
        var titoli = new List<string>();
        var sb = new StringBuilder("BEGIN:VCALENDAR\nVERSION:2.0\n");
        string Titolo(string t)
        {
            t = Regex.Replace(t, @"\s+", " ").Trim();
            titoli.Add(t.Length > 0 ? t : "Impegno");
            return "T" + (titoli.Count - 1).ToString(CultureInfo.InvariantCulture);
        }
        void Comune(Riga r, string uid)
        {
            sb.Append("UID:").Append(uid).Append('\n');
            sb.Append("SUMMARY:").Append(Titolo(r.Titolo)).Append('\n');
            if (Utc(r.Modificato) is DateTime m) sb.Append("LAST-MODIFIED:").Append(S(m, F)).Append("Z\n");
            if (string.Equals(r.Stato?.Trim(), "CANCELLED", StringComparison.OrdinalIgnoreCase)) sb.Append("STATUS:CANCELLED\n");
        }
        void Tempi(Riga r, DateTime inizio, bool giorno)
        {
            sb.Append(ScriviSua("DTSTART", inizio, r.TzInizio, giorno)).Append('\n');
            if (Utc(r.Fine) is DateTime fine && fine > inizio) sb.Append(ScriviSua("DTEND", fine, r.TzFine ?? r.TzInizio, giorno)).Append('\n');
        }

        var madri = new Dictionary<(string, string), Forma>();
        foreach (var r in righe.Where(x => x.Volta == null).OrderBy(x => x.Cal, StringComparer.Ordinal).ThenBy(x => x.Id, StringComparer.Ordinal))
        {
            if (Utc(r.Inizio) is not DateTime inizio || madri.ContainsKey((r.Cal, r.Id))) continue;
            bool giorno = (r.Flag & 8) != 0;
            var forma = FormaDi(inizio, r.TzInizio, giorno);
            var uid = r.Cal + "/" + r.Id;
            madri[(r.Cal, r.Id)] = forma;

            var extra = new List<Quando>();
            sb.Append("BEGIN:VEVENT\n");
            Comune(r, uid);
            Tempi(r, inizio, giorno);
            if (regole.TryGetValue((r.Cal, r.Id), out var rr))
            {
                bool regola = false;
                foreach (var grezza in rr)
                {
                    // (Thunderbird puo' salvare le righe lunghe "piegate": si raddrizzano)
                    var riga = grezza.Replace("\r\n ", "").Replace("\n ", "").Replace("\r", "").Replace("\n", "").Trim();
                    if (Ics.Leggi(riga) is not { } p) continue;
                    if (p.Nome == "RRULE" && !regola) { sb.Append("RRULE:").Append(p.Valore.Trim()).Append('\n'); regola = true; }
                    else if (p.Nome == "EXDATE") foreach (var q in Date(p)) sb.Append(Scrivi("EXDATE", q, forma)).Append('\n');
                    else if (p.Nome == "RDATE") extra.AddRange(Date(p));
                }
            }
            sb.Append("END:VEVENT\n");

            // le date in piu' di una serie (RDATE): ognuna e' un evento a se', lungo quanto la madre
            var dura = Utc(r.Fine) is DateTime ff && ff > inizio ? ff - inizio : (TimeSpan?)null;
            for (int i = 0; i < extra.Count; i++)
            {
                sb.Append("BEGIN:VEVENT\n");
                Comune(r, uid + "#" + i.ToString(CultureInfo.InvariantCulture));
                sb.Append(Scrivi("DTSTART", extra[i], forma)).Append('\n');
                if (!giorno && dura is TimeSpan d) sb.Append("DURATION:PT").Append(((long)d.TotalSeconds).ToString(CultureInfo.InvariantCulture)).Append("S\n");
                sb.Append("END:VEVENT\n");
            }
        }

        // le volte spostate o cambiate di una serie: stessa serie (UID), al posto della volta di quel giorno
        foreach (var r in righe.Where(x => x.Volta != null).OrderBy(x => x.Cal, StringComparer.Ordinal).ThenBy(x => x.Id, StringComparer.Ordinal).ThenBy(x => x.Volta))
        {
            if (!madri.TryGetValue((r.Cal, r.Id), out var forma) || Utc(r.Inizio) is not DateTime inizio || Utc(r.Volta) is not DateTime volta) continue;
            sb.Append("BEGIN:VEVENT\n");
            Comune(r, r.Cal + "/" + r.Id);
            sb.Append(Scrivi("RECURRENCE-ID", Momento(volta, r.TzVolta, (r.Flag & 512) != 0 || forma.Modo == Modo.Giorno), forma)).Append('\n');
            Tempi(r, inizio, (r.Flag & 8) != 0);
            sb.Append("END:VEVENT\n");
        }
        sb.Append("END:VCALENDAR\n");
        return new Letto(sb.ToString(), titoli);
    }
}
