using System.Security.Cryptography;
using Ghiotto.Core;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>Un profilo di Thunderbird finto, con l'archivio del calendario fatto come quello vero (schema 23:
/// cal_events, cal_recurrence, prefs.js con i calendari registrati).</summary>
sealed class ThunderbirdFinto : IDisposable
{
    public readonly string Profilo = Path.Combine(Path.GetTempPath(), "ghiotto_tb_" + Guid.NewGuid().ToString("N"));
    public readonly string Copie;
    public string Dati => Path.Combine(Profilo, "calendar-data");
    public string Local => Path.Combine(Dati, "local.sqlite");
    public string Cache => Path.Combine(Dati, "cache.sqlite");
    public string Prefs => Path.Combine(Profilo, "prefs.js");
    public static readonly TimeZoneInfo Roma = TimeZoneInfo.FindSystemTimeZoneById("Europe/Rome");

    public ThunderbirdFinto(bool conLocal = true)
    {
        Copie = Path.Combine(Profilo, "_copie_di_ghiotto");
        Directory.CreateDirectory(Dati);
        if (conLocal) Crea(Local);
    }

    public CalendarioThunderbird Calendario() => new(() => Profilo, Copie);

    static SqliteConnection Apri(string file)
    {
        var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString());
        c.Open();
        return c;
    }
    static void Esegui(SqliteConnection c, string sql, params (string, object?)[] par)
    {
        using var k = c.CreateCommand();
        k.CommandText = sql;
        foreach (var (n, v) in par) k.Parameters.AddWithValue(n, v ?? DBNull.Value);
        k.ExecuteNonQuery();
    }

    public const string Tabelle = @"
        CREATE TABLE cal_calendar_schema_version (version INTEGER);
        INSERT INTO cal_calendar_schema_version VALUES (23);
        CREATE TABLE cal_events (cal_id TEXT, id TEXT, time_created INTEGER, last_modified INTEGER, title TEXT, priority INTEGER, privacy TEXT,
            ical_status TEXT, flags INTEGER, event_start INTEGER, event_end INTEGER, event_stamp INTEGER, event_start_tz TEXT, event_end_tz TEXT,
            recurrence_id INTEGER, recurrence_id_tz TEXT, alarm_last_ack INTEGER, offline_journal INTEGER);
        CREATE TABLE cal_recurrence (item_id TEXT, cal_id TEXT, icalString TEXT);
        CREATE TABLE cal_properties (item_id TEXT, key TEXT, value BLOB, recurrence_id INTEGER, recurrence_id_tz TEXT, cal_id TEXT);";

    public void Crea(string file) { using var c = Apri(file); Esegui(c, Tabelle); }

    public static long Micro(DateTime utc) => (DateTime.SpecifyKind(utc, DateTimeKind.Utc) - DateTime.UnixEpoch).Ticks / 10;
    /// <summary>Un'ora di Roma come la salva Thunderbird: il momento vero, in microsecondi.</summary>
    public static long DiRoma(int a, int m, int g, int h = 0, int min = 0) =>
        Micro(TimeZoneInfo.ConvertTimeToUtc(new DateTime(a, m, g, h, min, 0, DateTimeKind.Unspecified), Roma));
    /// <summary>Un'ora "da muro" (fuso floating): Thunderbird la salva come fosse UTC.</summary>
    public static long DaMuro(int a, int m, int g, int h = 0, int min = 0) => Micro(new DateTime(a, m, g, h, min, 0, DateTimeKind.Utc));
    /// <summary>Quell'ora di Roma, nell'ora di questo computer (e' cosi' che Ghiotto tiene le date).</summary>
    public static DateTime Qui(int a, int m, int g, int h = 0, int min = 0) =>
        TimeZoneInfo.ConvertTime(new DateTime(a, m, g, h, min, 0, DateTimeKind.Unspecified), Roma, TimeZoneInfo.Local);

    public void Evento(string cal, string id, string? titolo, long inizio, long? fine, string? tz = "Europe/Rome", long flag = 0,
                       long? volta = null, string? tzVolta = null, string? stato = null, long? diario = null, string? file = null, string? tzFine = null)
    {
        using var c = Apri(file ?? Local);
        Esegui(c, @"INSERT INTO cal_events (cal_id, id, time_created, last_modified, title, ical_status, flags, event_start, event_end, event_stamp,
                                            event_start_tz, event_end_tz, recurrence_id, recurrence_id_tz, offline_journal)
                    VALUES ($c, $i, $m, $m, $t, $s, $f, $da, $a, $m, $tz, $tzf, $v, $tzv, $d)",
               ("$c", cal), ("$i", id), ("$m", Micro(new DateTime(2026, 12, 1, 8, 0, 0))), ("$t", titolo), ("$s", stato), ("$f", flag), ("$da", inizio), ("$a", fine),
               ("$tz", tz), ("$tzf", tzFine ?? tz), ("$v", volta), ("$tzv", volta == null ? null : tzVolta ?? tz), ("$d", diario));
    }
    public void Regola(string cal, string id, string riga, string? file = null)
    {
        using var c = Apri(file ?? Local);
        Esegui(c, "INSERT INTO cal_recurrence (item_id, cal_id, icalString) VALUES ($i, $c, $r)", ("$i", id), ("$c", cal), ("$r", riga));
    }
    public void Togli(string cal, string id, string? file = null)
    {
        using var c = Apri(file ?? Local);
        Esegui(c, "DELETE FROM cal_events WHERE cal_id = $c AND id = $i", ("$c", cal), ("$i", id));
    }

    /// <summary>prefs.js: per ogni calendario "id" (in vista), "id-" (tolto dalla vista), "id!" (spento).</summary>
    public void Calendari(params string[] quali)
    {
        var righe = new List<string> { "// Mozilla User Preferences", "user_pref(\"app.update.lastUpdateTime.addon-background-update-timer\", 1766480000);" };
        foreach (var q in quali)
        {
            var id = q.TrimEnd('-', '!');
            righe.Add($"user_pref(\"calendar.registry.{id}.type\", \"storage\");");
            righe.Add($"user_pref(\"calendar.registry.{id}.uri\", \"moz-storage-calendar://\");");
            righe.Add($"user_pref(\"calendar.registry.{id}.name\", \"Calendario {id}\");");
            if (q.Contains('!')) righe.Add($"user_pref(\"calendar.registry.{id}.disabled\", true);");
            if (!q.Contains('-')) righe.Add($"user_pref(\"calendar.registry.{id}.calendar-main-in-composite\", true);");
        }
        File.WriteAllLines(Prefs, righe);
    }

    public Dictionary<string, string> Impronte() =>
        Directory.GetFiles(Dati).OrderBy(f => f, StringComparer.Ordinal)
                 .ToDictionary(f => Path.GetFileName(f), f => Convert.ToHexString(SHA256.HashData(LeggiTutto(f))) + " " + File.GetLastWriteTimeUtc(f).Ticks);
    static byte[] LeggiTutto(string f)
    {
        using var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var m = new MemoryStream(); s.CopyTo(m); return m.ToArray();
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(Profilo, true); } catch { }
    }
}

/// <summary>
/// Il calendario di Thunderbird letto come i calendari collegati (chiesto dall'utente il 23 dicembre: "fai si che cerchi
/// anche nel calendario di thunderbird" - deciso: "come suoi", cioe' impegni detti, promemoria, calendario, ricerche e passato).
/// Sola lettura: i file di Thunderbird non si toccano.
/// </summary>
public class CalendarioThunderbirdTests
{
    static readonly DateTime Da = new(2016, 1, 1), A = new(2028, 1, 1);
    static List<EventoRemoto> Leggi(ThunderbirdFinto tb, DateTime? da = null, DateTime? a = null) =>
        tb.Calendario().Leggi(da ?? Da, a ?? A, CancellationToken.None).GetAwaiter().GetResult();
    static string Righe(IEnumerable<EventoRemoto> e) =>
        string.Join(" | ", e.Select(x => $"{x.Inizio:dd/MM/yy HH:mm} {x.Titolo}" + (x.Fine is DateTime f ? $" fino {f:HH:mm}" : "")));
    static string R(DateTime d) => d.ToString("dd/MM/yy HH:mm");

    [Fact]
    public void SenzaThunderbird_NonECollegato()
    {
        var c = new CalendarioThunderbird(() => null);
        Assert.False(c.Collegato().Result);
        Assert.Empty(c.Leggi(Da, A, CancellationToken.None).Result);
        var d = new CalendarioThunderbird(() => Path.Combine(Path.GetTempPath(), "non_esiste_" + Guid.NewGuid().ToString("N")));
        Assert.False(d.Collegato().Result);
        Assert.Empty(d.Leggi(Da, A, CancellationToken.None).Result);
    }

    [Fact]
    public void SiLeggeSoltanto()
    {
        using var tb = new ThunderbirdFinto();
        var c = tb.Calendario();
        Assert.True(c.SoloLettura);
        Assert.Equal("thunderbird", c.Nome);
        Assert.True(c.GiorniIndietro >= 3650);
        // (non si puo' scrivere: lo dice subito, senza toccare niente)
        static bool Rifiuta(Action f) { try { f(); return false; } catch (NotSupportedException) { return true; } }
        Assert.True(Rifiuta(() => c.Crea(new Appuntamento { Titolo = "x", Inizio = DateTime.Now }, CancellationToken.None)));
        Assert.True(Rifiuta(() => c.Aggiorna(new Appuntamento { Titolo = "x", Inizio = DateTime.Now }, CancellationToken.None)));
        Assert.True(Rifiuta(() => c.Elimina("x", CancellationToken.None)));
    }

    [Fact]
    public void CalendarioMaiUsato_ZeroEventi_SenzaErrori()
    {
        using var tb = new ThunderbirdFinto(conLocal: false);
        File.WriteAllBytes(tb.Local, Array.Empty<byte>());        // il file c'e', ma dentro non c'e' ancora niente
        var c = tb.Calendario();
        Assert.True(c.Collegato().Result);
        Assert.Empty(c.Leggi(Da, A, CancellationToken.None).Result);
        Assert.Equal(0, c.Letti);
        using var tb2 = new ThunderbirdFinto();                    // tabelle fatte, nessun evento (come sul PC di prova)
        Assert.Empty(Leggi(tb2));
    }

    [Fact]
    public void EventoConIlFuso_ArrivaNellOraDiQui()
    {
        using var tb = new ThunderbirdFinto();
        tb.Evento("cal1", "ev1", "Dentista", ThunderbirdFinto.DiRoma(2026, 12, 16, 10), ThunderbirdFinto.DiRoma(2026, 12, 16, 11));
        tb.Evento("cal1", "ev2", "Cena d'estate", ThunderbirdFinto.DiRoma(2026, 7, 10, 20, 30), ThunderbirdFinto.DiRoma(2026, 7, 10, 23));      // ora legale
        var e = Leggi(tb);
        Assert.Equal($"{R(ThunderbirdFinto.Qui(2026, 7, 10, 20, 30))} Cena d'estate fino {ThunderbirdFinto.Qui(2026, 7, 10, 23):HH:mm} | "
                   + $"{R(ThunderbirdFinto.Qui(2026, 12, 16, 10))} Dentista fino {ThunderbirdFinto.Qui(2026, 12, 16, 11):HH:mm}", Righe(e));
        Assert.Equal("cal1/ev1", e[1].Id);
        Assert.False(e[1].Cancellato);
        Assert.Equal(new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc).ToLocalTime(), e[1].Modificato);
    }

    [Fact]
    public void OraDaMuro_Utc_EFusoSconosciuto()
    {
        using var tb = new ThunderbirdFinto();
        tb.Evento("cal1", "muro", "Farmacia", ThunderbirdFinto.DaMuro(2026, 12, 17, 15, 30), ThunderbirdFinto.DaMuro(2026, 12, 17, 16), tz: "floating");
        tb.Evento("cal1", "vuoto", "Barbiere", ThunderbirdFinto.DaMuro(2026, 12, 18, 9, 15), null, tz: null);
        tb.Evento("cal1", "utc", "Telefonata", ThunderbirdFinto.Micro(new DateTime(2026, 12, 19, 14, 0, 0)), ThunderbirdFinto.Micro(new DateTime(2026, 12, 19, 14, 30, 0)), tz: "UTC");
        const string strano = "BEGIN:VTIMEZONE\r\nTZID:Fuso Di Fantasia\r\nBEGIN:STANDARD\r\nTZOFFSETFROM:+0500\r\nTZOFFSETTO:+0500\r\nEND:STANDARD\r\nEND:VTIMEZONE";
        tb.Evento("cal1", "strano", "Videochiamata", ThunderbirdFinto.Micro(new DateTime(2026, 12, 20, 7, 0, 0)), ThunderbirdFinto.Micro(new DateTime(2026, 12, 20, 8, 0, 0)), tz: strano);
        var e = Leggi(tb);
        DateTime L(int g, int h, int m) => new DateTime(2026, 12, g, h, m, 0, DateTimeKind.Utc).ToLocalTime();
        Assert.Equal("17/12/26 15:30 Farmacia fino 16:00 | 18/12/26 09:15 Barbiere | "
                   + $"{R(L(19, 14, 0))} Telefonata fino {L(19, 14, 30):HH:mm} | {R(L(20, 7, 0))} Videochiamata fino {L(20, 8, 0):HH:mm}", Righe(e));
    }

    [Fact]
    public void TuttoIlGiorno_AlleNove_SenzaFine()
    {
        using var tb = new ThunderbirdFinto();
        tb.Evento("cal1", "natale", "Pranzo di Natale", ThunderbirdFinto.DaMuro(2026, 12, 25), ThunderbirdFinto.DaMuro(2026, 12, 26), tz: "floating", flag: 8);
        tb.Evento("cal1", "ferie", "Ferie", ThunderbirdFinto.DaMuro(2026, 8, 10), ThunderbirdFinto.DaMuro(2026, 8, 20), tz: "floating", flag: 8);
        Assert.Equal("10/08/26 09:00 Ferie | 25/12/26 09:00 Pranzo di Natale", Righe(Leggi(tb)));
    }

    [Fact]
    public void SenzaTitolo_ETitoliStrani()
    {
        using var tb = new ThunderbirdFinto();
        tb.Evento("cal1", "a", null, ThunderbirdFinto.DiRoma(2026, 12, 16, 10), null);
        tb.Evento("cal1", "b", "  Visita; cardiologo, \"Rossi\" \\n C:\\nuovo: 100%\r\nseconda riga ", ThunderbirdFinto.DiRoma(2026, 12, 16, 11), null);
        tb.Evento("cal1", "c", "T0", ThunderbirdFinto.DiRoma(2026, 12, 16, 12), null);
        var e = Leggi(tb);
        Assert.Equal(new[] { "Impegno", "Visita; cardiologo, \"Rossi\" \\n C:\\nuovo: 100% seconda riga", "T0" }, e.Select(x => x.Titolo).ToArray());
    }

    [Fact]
    public void CancellatiEAnnullati_NonSiLeggono()
    {
        using var tb = new ThunderbirdFinto();
        tb.Evento("cal1", "buono", "Dentista", ThunderbirdFinto.DiRoma(2026, 12, 16, 10), null);
        tb.Evento("cal1", "tolto", "Cancellato fuori rete", ThunderbirdFinto.DiRoma(2026, 12, 16, 11), null, diario: 4);
        tb.Evento("cal1", "annullato", "Annullato", ThunderbirdFinto.DiRoma(2026, 12, 16, 12), null, stato: "CANCELLED");
        tb.Evento("cal1", "nuovo", "Creato fuori rete", ThunderbirdFinto.DiRoma(2026, 12, 16, 13), null, diario: 1);
        tb.Evento("cal1", "forse", "Da confermare", ThunderbirdFinto.DiRoma(2026, 12, 16, 14), null, stato: "TENTATIVE");
        Assert.Equal(new[] { "Dentista", "Creato fuori rete", "Da confermare" }, Leggi(tb).Select(x => x.Titolo).ToArray());
    }

    [Fact]
    public void SerieSettimanale_UnaVoltaTolta_UnaSpostata_ELOraLegale()
    {
        using var tb = new ThunderbirdFinto();
        // ogni lunedi' alle 10 dal 2 marzo 2026 (l'ora legale arriva il 29 marzo: deve restare alle 10 di Roma)
        tb.Evento("cal1", "fisio", "Fisioterapia", ThunderbirdFinto.DiRoma(2026, 3, 2, 10), ThunderbirdFinto.DiRoma(2026, 3, 2, 11), flag: 16 | 32);
        tb.Regola("cal1", "fisio", "RRULE:FREQ=WEEKLY;BYDAY=MO\r\n");
        tb.Regola("cal1", "fisio", "EXDATE:20260316T090000Z\r\n");                                  // tolta (scritta in UTC, come fa spesso Thunderbird)
        tb.Regola("cal1", "fisio", "EXDATE;TZID=Europe/Rome:20260406T100000\r\n");                  // tolta (scritta col fuso)
        // quella del 23 marzo spostata a martedi' 24 alle 15, con un altro nome
        tb.Evento("cal1", "fisio", "Fisioterapia (spostata)", ThunderbirdFinto.DiRoma(2026, 3, 24, 15), ThunderbirdFinto.DiRoma(2026, 3, 24, 16),
                  volta: ThunderbirdFinto.DiRoma(2026, 3, 23, 10));
        var e = Leggi(tb, new DateTime(2026, 3, 1), new DateTime(2026, 4, 15));
        string Q(int m, int g, int h) => R(ThunderbirdFinto.Qui(2026, m, g, h));
        Assert.Equal($"{Q(3, 2, 10)} Fisioterapia fino {ThunderbirdFinto.Qui(2026, 3, 2, 11):HH:mm} | {Q(3, 9, 10)} Fisioterapia fino {ThunderbirdFinto.Qui(2026, 3, 9, 11):HH:mm} | "
                   + $"{Q(3, 24, 15)} Fisioterapia (spostata) fino {ThunderbirdFinto.Qui(2026, 3, 24, 16):HH:mm} | {Q(3, 30, 10)} Fisioterapia fino {ThunderbirdFinto.Qui(2026, 3, 30, 11):HH:mm} | "
                   + $"{Q(4, 13, 10)} Fisioterapia fino {ThunderbirdFinto.Qui(2026, 4, 13, 11):HH:mm}", Righe(e));
        Assert.Equal(e.Count, e.Select(x => x.Id).Distinct().Count());        // ogni volta ha il suo nome: serve a tenerle allineate
        Assert.All(e, x => Assert.StartsWith("cal1/fisio@", x.Id));
    }

    [Fact]
    public void SerieDiGiorniInteri_ComeICompleanni()
    {
        using var tb = new ThunderbirdFinto();
        tb.Evento("cal1", "comp", "Compleanno di Maria", ThunderbirdFinto.DaMuro(2020, 5, 14), ThunderbirdFinto.DaMuro(2020, 5, 15), tz: "floating", flag: 8 | 16);
        tb.Regola("cal1", "comp", "RRULE:FREQ=YEARLY");
        tb.Regola("cal1", "comp", "EXDATE;VALUE=DATE:20250514");
        Assert.Equal("14/05/24 09:00 Compleanno di Maria | 14/05/26 09:00 Compleanno di Maria | 14/05/27 09:00 Compleanno di Maria",
                     Righe(Leggi(tb, new DateTime(2024, 1, 1), new DateTime(2027, 12, 31))));
    }

    [Fact]
    public void SerieDaMuro_ConRegolaPiegata_EDateInPiu()
    {
        using var tb = new ThunderbirdFinto();
        tb.Evento("cal1", "pill", "Pastiglia", ThunderbirdFinto.DaMuro(2026, 12, 14, 8), ThunderbirdFinto.DaMuro(2026, 12, 14, 8, 10), tz: "floating", flag: 16);
        tb.Regola("cal1", "pill", "RRULE:FREQ=DAILY;COU\r\n NT=4");                               // riga "piegata" a meta'
        tb.Regola("cal1", "pill", "EXDATE:20261215T080000");
        tb.Regola("cal1", "pill", "RDATE:20261220T193000");                                       // una volta in piu', fuori regola
        tb.Regola("cal1", "pill", "EXRULE:FREQ=YEARLY");                                          // (non si usa: non deve rompere niente)
        Assert.Equal("14/12/26 08:00 Pastiglia fino 08:10 | 16/12/26 08:00 Pastiglia fino 08:10 | 17/12/26 08:00 Pastiglia fino 08:10 | 20/12/26 19:30 Pastiglia fino 19:40",
                     Righe(Leggi(tb)));
    }

    [Fact]
    public void CalendariSpentiOTolitDallaVista_NonSiLeggono()
    {
        using var tb = new ThunderbirdFinto();
        tb.Evento("vista", "1", "Si vede", ThunderbirdFinto.DiRoma(2026, 12, 16, 10), null);
        tb.Evento("nascosto", "2", "Festività tolte dalla vista", ThunderbirdFinto.DiRoma(2026, 12, 16, 11), null);
        tb.Evento("spento", "3", "Calendario spento", ThunderbirdFinto.DiRoma(2026, 12, 16, 12), null);
        tb.Evento("orfano", "4", "Calendario eliminato", ThunderbirdFinto.DiRoma(2026, 12, 16, 13), null);
        // senza prefs.js non si sa quali si vedono: si leggono tutti
        Assert.Equal(4, Leggi(tb).Count);
        tb.Calendari("vista", "nascosto-", "spento!");
        Assert.Equal(new[] { "Si vede" }, Leggi(tb).Select(x => x.Titolo).ToArray());
        // una versione di Thunderbird che non scrive la spunta "in vista" per nessuno: valgono tutti quelli accesi
        tb.Calendari("vista-", "nascosto-", "spento!-");
        Assert.Equal(new[] { "Si vede", "Festività tolte dalla vista" }, Leggi(tb).Select(x => x.Titolo).ToArray());
        // tutti quelli accesi tolti dalla vista (la spunta resta solo a quello spento): in Thunderbird non si vede niente, e nemmeno qui
        tb.Calendari("vista-", "nascosto-", "spento!");
        Assert.Empty(Leggi(tb));
        // prefs.js che non parla di calendari: tutti
        File.WriteAllText(tb.Prefs, "user_pref(\"mail.server.server1.name\", \"x\");\n");
        Assert.Equal(4, Leggi(tb).Count);
    }

    [Fact]
    public void AncheICalendariInRete_ELoStessoImpegnoUnaVoltaSola()
    {
        using var tb = new ThunderbirdFinto();
        tb.Crea(tb.Cache);
        tb.Evento("cal1", "a", "Dentista", ThunderbirdFinto.DiRoma(2026, 12, 16, 10), ThunderbirdFinto.DiRoma(2026, 12, 16, 11));
        tb.Evento("rete", "b", "Oculista", ThunderbirdFinto.DiRoma(2026, 12, 17, 9), null, file: tb.Cache);
        tb.Evento("rete", "c", "dentista", ThunderbirdFinto.DiRoma(2026, 12, 16, 10), ThunderbirdFinto.DiRoma(2026, 12, 16, 11), file: tb.Cache);   // lo stesso, nell'altro calendario
        var e = Leggi(tb);
        Assert.Equal(new[] { "Dentista", "Oculista" }, e.Select(x => x.Titolo).ToArray());
        Assert.Equal("cal1/a", e[0].Id);
        // solo la copia dei calendari in rete (nessun calendario "sul computer")
        using var tb2 = new ThunderbirdFinto(conLocal: false);
        tb2.Crea(tb2.Cache);
        tb2.Evento("rete", "b", "Oculista", ThunderbirdFinto.DiRoma(2026, 12, 17, 9), null, file: tb2.Cache);
        Assert.True(tb2.Calendario().Collegato().Result);
        Assert.Equal(new[] { "Oculista" }, Leggi(tb2).Select(x => x.Titolo).ToArray());
    }

    [Fact]
    public void IFileDiThunderbird_NonSiToccano()
    {
        using var tb = new ThunderbirdFinto();
        tb.Crea(tb.Cache);
        tb.Calendari("cal1", "rete");
        tb.Evento("cal1", "a", "Dentista", ThunderbirdFinto.DiRoma(2026, 12, 16, 10), null);
        tb.Evento("rete", "b", "Oculista", ThunderbirdFinto.DiRoma(2026, 12, 17, 9), null, file: tb.Cache);
        var prima = tb.Impronte(); var prefs = File.ReadAllText(tb.Prefs) + File.GetLastWriteTimeUtc(tb.Prefs).Ticks;
        var c = tb.Calendario();
        for (int i = 0; i < 3; i++) Assert.Equal(2, c.Leggi(Da, A, CancellationToken.None).Result.Count);
        Assert.Equal(prima, tb.Impronte());                                     // stessi file (nessun -wal, -shm o -journal in piu'), stesso contenuto, stessa data
        Assert.Equal(prefs, File.ReadAllText(tb.Prefs) + File.GetLastWriteTimeUtc(tb.Prefs).Ticks);
        Assert.True(!Directory.Exists(tb.Copie) || Directory.GetFiles(tb.Copie).Length == 0, "le copie da leggere vanno buttate");
    }

    [Fact]
    public void LeUltimeModifiche_AncoraNelWal_SiLeggono()
    {
        using var tb = new ThunderbirdFinto(conLocal: false);
        // come Thunderbird: archivio in modalita' WAL, tenuto aperto; le ultime scritture stanno nel file "-wal" accanto
        var aperto = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = tb.Local, Pooling = false }.ToString());
        aperto.Open();
        try
        {
            void Sql(string s) { using var k = aperto.CreateCommand(); k.CommandText = s; k.ExecuteNonQuery(); }
            Sql("PRAGMA journal_mode=WAL"); Sql("PRAGMA wal_autocheckpoint=0");
            Sql(ThunderbirdFinto.Tabelle);
            Sql($"INSERT INTO cal_events (cal_id, id, title, flags, event_start, event_start_tz) VALUES ('cal1', 'a', 'Dentista', 0, {ThunderbirdFinto.DiRoma(2026, 12, 16, 10)}, 'Europe/Rome')");
            Assert.True(new FileInfo(tb.Local + "-wal").Length > 0);
            var c = tb.Calendario();
            Assert.Equal(new[] { "Dentista" }, c.Leggi(Da, A, CancellationToken.None).Result.Select(x => x.Titolo).ToArray());
            // Thunderbird ne aggiunge un altro: alla lettura dopo c'e'
            Sql($"INSERT INTO cal_events (cal_id, id, title, flags, event_start, event_start_tz) VALUES ('cal1', 'b', 'Oculista', 0, {ThunderbirdFinto.DiRoma(2026, 12, 17, 9)}, 'Europe/Rome')");
            Assert.Equal(new[] { "Dentista", "Oculista" }, c.Leggi(Da, A, CancellationToken.None).Result.Select(x => x.Titolo).ToArray());
            // e Thunderbird continua a poterci scrivere (nessuno gli ha bloccato l'archivio)
            Sql("DELETE FROM cal_events WHERE id = 'a'");
            Assert.Equal(new[] { "Oculista" }, c.Leggi(Da, A, CancellationToken.None).Result.Select(x => x.Titolo).ToArray());
        }
        finally { aperto.Dispose(); }
    }

    [Fact]
    public void LaFinestraChiesta_ELeModificheTraUnaLetturaELAltra()
    {
        using var tb = new ThunderbirdFinto();
        tb.Evento("cal1", "vecchio", "Dentista", ThunderbirdFinto.DiRoma(2019, 5, 6, 10), null);
        tb.Evento("cal1", "nuovo", "Oculista", ThunderbirdFinto.DiRoma(2026, 12, 17, 9), null);
        var c = tb.Calendario();
        Assert.Equal(2, c.Leggi(Da, A, CancellationToken.None).Result.Count);
        Assert.Equal(2, c.Letti);
        Assert.Equal(new[] { "Oculista" }, c.Leggi(new DateTime(2026, 1, 1), A, CancellationToken.None).Result.Select(x => x.Titolo).ToArray());
        Assert.Equal(new[] { "Dentista" }, c.Leggi(Da, new DateTime(2020, 1, 1), CancellationToken.None).Result.Select(x => x.Titolo).ToArray());
        tb.Togli("cal1", "vecchio");
        tb.Evento("cal1", "altro", "Notaio", ThunderbirdFinto.DiRoma(2026, 12, 18, 9), null);
        Assert.Equal(new[] { "Oculista", "Notaio" }, c.Leggi(Da, A, CancellationToken.None).Result.Select(x => x.Titolo).ToArray());
    }

    [Fact]
    public void ArchivioFattoInUnAltroModo_NonSiInventaNiente()
    {
        using var tb = new ThunderbirdFinto(conLocal: false);
        using (var k = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = tb.Local, Pooling = false }.ToString()))
        {
            k.Open();
            using var cmd = k.CreateCommand();
            cmd.CommandText = "CREATE TABLE cal_events (qualcosa TEXT, altro INTEGER)";
            cmd.ExecuteNonQuery();
        }
        // la lettura fallisce (chi sincronizza, se la lettura fallisce, lascia tutto com'e')
        Assert.ThrowsAny<Exception>(() => tb.Calendario().Leggi(Da, A, CancellationToken.None).GetAwaiter().GetResult());
    }
}

/// <summary>Il calendario di Thunderbird dentro Ghiotto: gli eventi diventano appuntamenti suoi (anche quelli passati),
/// si tengono allineati, e il gatto li dice e li ritrova.</summary>
public class ThunderbirdNelCalendarioDiGhiottoTests
{
    static readonly DateTime Ora = new(2026, 12, 15, 10, 0, 0);      // martedi', come il Simulatore

    static (Simulatore S, ThunderbirdFinto Tb, Sincronizzatore Sinc, List<string> Log) Nuovo()
    {
        var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        var tb = new ThunderbirdFinto();
        var log = new List<string>();
        var sinc = new Sincronizzatore(s.Arch, new ICalendarioRemoto[] { tb.Calendario() }, () => s.Adesso) { Log = log.Add };
        return (s, tb, sinc, log);
    }
    // (le date del Simulatore sono "ora di qui": gli eventi si mettono da muro, cosi' la prova non dipende dal fuso della macchina)
    static void Ev(ThunderbirdFinto tb, string id, string titolo, int a, int m, int g, int h, int min = 0) =>
        tb.Evento("cal1", id, titolo, ThunderbirdFinto.DaMuro(a, m, g, h, min), ThunderbirdFinto.DaMuro(a, m, g, h + 1, min), tz: "floating");

    [Fact]
    public void GliEventiDiventanoAppuntamenti_AncheQuelliPassati()
    {
        var (s, tb, sinc, log) = Nuovo();
        using (s) using (tb)
        {
            Ev(tb, "p1", "Dentista", 2025, 6, 26, 16);            // l'anno scorso
            Ev(tb, "p2", "Dentista", 2018, 3, 5, 9);              // otto anni fa: ancora dentro
            Ev(tb, "p3", "Notaio", 2010, 3, 5, 9);                // sedici anni fa: troppo indietro
            Ev(tb, "f1", "Oculista", 2026, 12, 16, 11);           // domani
            Ev(tb, "f2", "Revisione auto", 2027, 6, 1, 9);
            Ev(tb, "f3", "Tra due anni", 2028, 12, 20, 9);        // oltre l'anno: non ancora
            Assert.Equal(4, sinc.Sincronizza().Result);
            var tutti = s.Arch.Tutti().OrderBy(x => x.Inizio).ToList();
            Assert.Equal("05/03/18 09:00 Dentista | 26/06/25 16:00 Dentista | 16/12/26 11:00 Oculista | 01/06/27 09:00 Revisione auto",
                         string.Join(" | ", tutti.Select(x => $"{x.Inizio:dd/MM/yy HH:mm} {x.Titolo}")));
            Assert.All(tutti, x => Assert.Equal("thunderbird", x.Fonte));
            // quelli gia' passati non devono bussare; quelli a venire si' (col preavviso solito)
            Assert.All(tutti.Where(x => x.Inizio < Ora), x => Assert.True(x.Avvisato && x.Confermato));
            Assert.All(tutti.Where(x => x.Inizio > Ora), x => Assert.False(x.Avvisato));
            Assert.Equal(new DateTime(2026, 12, 16, 12, 0, 0), tutti[2].Fine);
            // rifatta subito: niente da fare, nessun doppione
            Assert.Equal(0, sinc.Sincronizza().Result);
            Assert.Equal(4, s.Arch.Tutti().Count);
            Assert.DoesNotContain(log, l => l.Contains("errore") || l.Contains("non risponde"));
            // nel registro quelli vecchi sono una riga sola col numero (possono essere migliaia), senza titoli
            Assert.Contains("thunderbird: storico, portati qui 2 eventi passati", log);
            Assert.Equal(2, log.Count(l => l.Contains("importato '")));
        }
    }

    [Fact]
    public void CambiatiOToltiInThunderbird_CambianoAncheQui()
    {
        var (s, tb, sinc, _) = Nuovo();
        using (s) using (tb)
        {
            Ev(tb, "a", "Oculista", 2026, 12, 16, 11);
            Ev(tb, "b", "Dentista", 2025, 6, 26, 16);
            Ev(tb, "c", "Notaio", 2026, 12, 18, 9);
            Assert.Equal(3, sinc.Sincronizza().Result);
            // tolti da Thunderbird (uno a venire e uno passato): spariscono anche da Ghiotto
            tb.Togli("cal1", "a"); tb.Togli("cal1", "b");
            Assert.Equal(2, sinc.Sincronizza().Result);
            Assert.Equal(new[] { "Notaio" }, s.Arch.Tutti().Select(x => x.Titolo).ToArray());
            // rimesso: torna
            Ev(tb, "a", "Oculista", 2026, 12, 16, 11);
            sinc.Sincronizza().Wait();
            Assert.Equal(new[] { "Oculista", "Notaio" }, s.Arch.Tutti().OrderBy(x => x.Inizio).Select(x => x.Titolo).ToArray());
        }
    }

    [Fact]
    public void QuelliSegnatiAGhiotto_NonVannoInThunderbird_ENonSiDoppiano()
    {
        var (s, tb, sinc, log) = Nuovo();
        using (s) using (tb)
        {
            // lo stesso impegno gia' dettato a Ghiotto: si riconosce, non diventa doppio
            s.Arch.Salva(new Appuntamento { Titolo = "oculista", Inizio = new DateTime(2026, 12, 16, 11, 0, 0) });
            s.Arch.Salva(new Appuntamento { Titolo = "Barbiere", Inizio = new DateTime(2026, 12, 19, 9, 0, 0) });
            Ev(tb, "a", "Oculista", 2026, 12, 16, 11);
            var prima = tb.Impronte();
            sinc.Sincronizza().Wait();
            Assert.Equal(new[] { "oculista", "Barbiere" }, s.Arch.Tutti().OrderBy(x => x.Inizio).Select(x => x.Titolo).ToArray());
            Assert.Equal(prima, tb.Impronte());          // in Thunderbird non e' stato scritto niente (il Barbiere resta solo di Ghiotto)
            Assert.DoesNotContain(log, l => l.Contains("errore"));
        }
    }

    [Fact]
    public void IlGattoLiDice_ELiRitrovaNelPassato()
    {
        var (s, tb, sinc, _) = Nuovo();
        using (s) using (tb)
        {
            Ev(tb, "p1", "Dentista", 2025, 6, 26, 16);
            Ev(tb, "f1", "Oculista", 2026, 12, 16, 11);
            sinc.Sincronizza().Wait();
            s.Dice("che impegni ho domani", true);
            Assert.Contains("oculista", s.UltimaRisposta, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("11", s.UltimaRisposta);
            s.Dice("quando sono andato dal dentista l'anno scorso", true);
            Assert.Contains("giovedì 26 giugno 2025", string.Join(" | ", s.Detto));
        }
    }

    [Fact]
    public void SeLaLetturaFallisce_NonSiCancellaNiente()
    {
        var (s, tb, sinc, log) = Nuovo();
        using (s) using (tb)
        {
            Ev(tb, "a", "Oculista", 2026, 12, 16, 11);
            sinc.Sincronizza().Wait();
            Assert.Single(s.Arch.Tutti());
            // l'archivio di Thunderbird diventa illeggibile (file rovinato)
            SqliteConnection.ClearAllPools();
            File.WriteAllBytes(tb.Local, Enumerable.Repeat((byte)'x', 5000).ToArray());
            Assert.Equal(0, sinc.Sincronizza().Result);
            Assert.Single(s.Arch.Tutti());
            Assert.Contains(log, l => l.Contains("thunderbird non risponde"));
        }
    }
}
