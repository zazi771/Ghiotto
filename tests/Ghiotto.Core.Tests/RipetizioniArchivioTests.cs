using System.Diagnostics;
using Ghiotto.Core;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// Gli impegni che si ripetono nell'archivio (decisione dell'utente n. 8): l'archivio di chi usa gia' Ghiotto viene aggiornato sul
/// posto senza perdere niente; le volte sono appuntamenti veri, preparati un po' alla volta (mai all'infinito, mai due per lo
/// stesso giorno); cancellare e spostare "solo questo" o "tutte le volte".
/// </summary>
public class RipetizioniArchivioTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "ghiotto_rip_" + Guid.NewGuid().ToString("N"));
    readonly string file;
    Archivio? aperto;
    DateTime ora = new(2026, 12, 15, 10, 0, 0);       // martedi'

    public RipetizioniArchivioTests() { Directory.CreateDirectory(dir); file = Path.Combine(dir, "a.db"); }
    public void Dispose() { aperto?.Dispose(); SqliteConnection.ClearAllPools(); try { Directory.Delete(dir, true); } catch { } }

    Archivio Apri()
    {
        aperto?.Dispose();
        aperto = new Archivio(file) { Adesso = () => ora };
        return aperto;
    }

    static DateOnly G(int a, int m, int g) => new(a, m, g);
    static Regola Settimana(params DayOfWeek[] giorni) => new(Frequenza.Settimana, 1, Regola.Maschera(giorni));
    static Serie Pastiglia(DateTime? inizio = null) => new() { Titolo = "la pastiglia", Regola = new Regola(Frequenza.Giorno), Inizio = inizio ?? new DateTime(2026, 12, 16, 8, 0, 0) };
    static Serie Ginnastica() => new() { Titolo = "la ginnastica", Regola = Settimana(DayOfWeek.Monday), Inizio = new DateTime(2026, 12, 21, 9, 0, 0) };

    long Conta(string sql)
    {
        using var db = new SqliteConnection($"Data Source={file}");
        db.Open();
        using var c = db.CreateCommand(); c.CommandText = sql;
        return Convert.ToInt64(c.ExecuteScalar());
    }

    // ================================================================ l'archivio di prima
    /// <summary>Un archivio fatto dalla versione di prima (senza le colonne della serie), con dentro appuntamenti, note, stato e
    /// collegamenti: cosi' com'era sul computer di chi usa gia' Ghiotto.</summary>
    void ArchivioDiPrima()
    {
        using var db = new SqliteConnection($"Data Source={file}");
        db.Open();
        using var c = db.CreateCommand();
        c.CommandText = @"
            PRAGMA journal_mode=WAL;
            CREATE TABLE appuntamenti(
                id INTEGER PRIMARY KEY AUTOINCREMENT, titolo TEXT NOT NULL, inizio TEXT NOT NULL, fine TEXT,
                preavviso INTEGER NOT NULL, avvisato INTEGER NOT NULL DEFAULT 0, confermato INTEGER NOT NULL DEFAULT 0,
                cancellato INTEGER NOT NULL DEFAULT 0, fonte TEXT NOT NULL DEFAULT 'locale', id_esterno TEXT, modificato TEXT NOT NULL);
            CREATE INDEX ix_app_inizio ON appuntamenti(inizio);
            CREATE UNIQUE INDEX ix_app_est ON appuntamenti(fonte, id_esterno) WHERE id_esterno IS NOT NULL;
            CREATE TABLE note(id INTEGER PRIMARY KEY AUTOINCREMENT, testo TEXT NOT NULL, data TEXT NOT NULL, creata TEXT NOT NULL);
            CREATE TABLE stato(chiave TEXT PRIMARY KEY, valore TEXT);
            CREATE TABLE collegamenti(
                app_id INTEGER NOT NULL, remoto TEXT NOT NULL, id_esterno TEXT NOT NULL,
                mod_locale INTEGER NOT NULL, mod_remoto INTEGER NOT NULL, impronta TEXT NOT NULL DEFAULT '', PRIMARY KEY(remoto, id_esterno));
            CREATE INDEX ix_coll_app ON collegamenti(app_id, remoto);
            INSERT INTO appuntamenti(titolo,inizio,fine,preavviso,avvisato,confermato,cancellato,fonte,id_esterno,modificato) VALUES
                ('dentista','2026-12-16 10:00:00',NULL,30,0,0,0,'locale',NULL,'2026-12-01 09:00:00'),
                ('la visita oculistica','2026-11-03 17:30:00','2026-11-03 18:30:00',60,1,1,0,'google','g-123','2026-10-20 12:00:00'),
                ('la banca','2026-12-18 16:00:00',NULL,15,0,0,1,'locale',NULL,'2026-12-02 08:00:00'),
                ('pranzo con Luigi','2027-01-10 13:00:00',NULL,120,0,0,0,'microsoft','ms-9','2026-12-03 08:00:00');
            INSERT INTO note(testo,data,creata) VALUES ('le chiavi sono nel cassetto','2026-12-01 09:00:00','2026-12-01 09:00:00');
            INSERT INTO stato(chiave,valore) VALUES ('ultimo_saluto','2026-12-14');
            INSERT INTO collegamenti(app_id,remoto,id_esterno,mod_locale,mod_remoto,impronta) VALUES (2,'google','g-123',1,2,'x');";
        c.ExecuteNonQuery();
    }

    static string Riga(Appuntamento a) =>
        $"{a.Id}|{a.Titolo}|{a.Inizio:yyyy-MM-dd HH:mm:ss}|{a.Fine:yyyy-MM-dd HH:mm:ss}|{a.PreavvisoMin}|{a.Avvisato}|{a.Confermato}|{a.Cancellato}|{a.Fonte}|{a.IdEsterno}|{a.Modificato:yyyy-MM-dd HH:mm:ss}|{a.Serie}|{a.GiornoSerie}";

    static readonly string[] RigheDiPrima =
    {
        "2|la visita oculistica|2026-11-03 17:30:00|2026-11-03 18:30:00|60|True|True|False|google|g-123|2026-10-20 12:00:00||",
        "1|dentista|2026-12-16 10:00:00||30|False|False|False|locale||2026-12-01 09:00:00||",
        "3|la banca|2026-12-18 16:00:00||15|False|False|True|locale||2026-12-02 08:00:00||",
        "4|pranzo con Luigi|2027-01-10 13:00:00||120|False|False|False|microsoft|ms-9|2026-12-03 08:00:00||",
    };

    [Fact]
    public void LArchivioDiPrima_SiAggiornaSenzaPerdereNiente()
    {
        ArchivioDiPrima();
        Assert.Equal(0, Conta("PRAGMA user_version"));
        var a = Apri();
        // tutto quello che c'era e' rimasto identico (anche l'appuntamento cancellato e le date di modifica)
        Assert.Equal(RigheDiPrima, a.Tutti(ancheCancellati: true).Select(Riga));
        Assert.Equal("le chiavi sono nel cassetto", Assert.Single(a.Note()).Testo);
        Assert.Equal("2026-12-14", a.Stato("ultimo_saluto"));
        var k = Assert.Single(a.Collegamenti("google"));
        Assert.Equal((2L, "g-123", "x"), (k.AppId, k.IdEsterno, k.Impronta));
        Assert.Equal("g-123", a.PerEsterno("google", "g-123")!.IdEsterno);
        // ...e adesso ha la versione nuova
        Assert.Equal(Archivio.Versione, Conta("PRAGMA user_version"));
        Assert.Equal(2, Conta("SELECT COUNT(*) FROM pragma_table_info('appuntamenti') WHERE name IN ('serie','giorno_serie')"));
        Assert.Equal(1, Conta("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='ripetizioni'"));
        Assert.Equal(1, Conta("SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name='ix_app_serie'"));
        Assert.Empty(a.SerieVive());
    }

    [Fact]
    public void AggiornareDueVolte_NonCambiaNiente()
    {
        ArchivioDiPrima();
        Apri();
        var schema = Conta("SELECT COUNT(*) FROM sqlite_master");
        // riaperto piu' volte (ogni avvio dell'app): stesso schema, stesse righe
        for (int i = 0; i < 3; i++)
        {
            var a = Apri();
            Assert.Equal(RigheDiPrima, a.Tutti(ancheCancellati: true).Select(Riga));
            Assert.Equal(schema, Conta("SELECT COUNT(*) FROM sqlite_master"));
            Assert.Equal(Archivio.Versione, Conta("PRAGMA user_version"));
        }
    }

    [Fact]
    public void LArchivioAggiornato_FunzionaComePrimaEInPiuHaLeSerie()
    {
        ArchivioDiPrima();
        var a = Apri();
        // gli appuntamenti vecchi si leggono, si cambiano e si salvano come sempre
        var dentista = a.PerId(1)!;
        dentista.Inizio = dentista.Inizio.AddHours(1);
        a.Salva(dentista);
        Assert.Equal(new DateTime(2026, 12, 16, 11, 0, 0), a.PerId(1)!.Inizio);
        Assert.Null(a.PerId(1)!.Serie);
        var nuovo = a.Salva(new Appuntamento { Titolo = "la farmacia", Inizio = new DateTime(2026, 12, 17, 9, 0, 0) });
        Assert.Equal(5, nuovo.Id);
        // ...e accanto a loro una serie nuova
        var prima = a.CreaSerie(Pastiglia());
        Assert.NotNull(prima);
        Assert.Equal(new DateTime(2026, 12, 16, 8, 0, 0), prima!.Inizio);
        var giorno16 = a.DelGiorno(G(2026, 12, 16)).Select(x => $"{x.Inizio:HH:mm} {x.Titolo}").ToList();
        Assert.Equal(new[] { "08:00 la pastiglia", "11:00 dentista" }, giorno16);
        // riaperto: c'e' ancora tutto
        a = Apri();
        Assert.Equal("la pastiglia", Assert.Single(a.SerieVive()).Titolo);
        Assert.Equal(2, a.DelGiorno(G(2026, 12, 16)).Count);
    }

    [Fact]
    public void UnAggiornamentoRimastoAMeta_SiCompleta()
    {
        // (non puo' succedere, perche' e' una transazione sola; ma se una colonna c'e' gia' e l'altra no si aggiunge quella che manca)
        ArchivioDiPrima();
        using (var db = new SqliteConnection($"Data Source={file}"))
        {
            db.Open();
            using var c = db.CreateCommand(); c.CommandText = "ALTER TABLE appuntamenti ADD COLUMN serie INTEGER";
            c.ExecuteNonQuery();
        }
        var a = Apri();
        Assert.Equal(RigheDiPrima, a.Tutti(ancheCancellati: true).Select(Riga));
        Assert.Equal(Archivio.Versione, Conta("PRAGMA user_version"));
        Assert.NotNull(a.CreaSerie(Pastiglia()));
    }

    [Fact]
    public void UnArchivioNuovo_NasceGiaAggiornato()
    {
        Apri();
        Assert.Equal(Archivio.Versione, Conta("PRAGMA user_version"));
        Assert.Equal(1, Conta("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='ripetizioni'"));
    }

    // ================================================================ le volte
    [Fact]
    public void LeVolte_SonoAppuntamentiVeri()
    {
        var a = Apri();
        var s = Pastiglia();
        var prima = a.CreaSerie(s)!;
        Assert.True(s.Id > 0);
        Assert.Equal((s.Id, G(2026, 12, 16)), (prima.Serie!.Value, prima.GiornoSerie!.Value));
        Assert.Equal(("la pastiglia", 30, "locale"), (prima.Titolo, prima.PreavvisoMin, prima.Fonte));
        Assert.False(prima.Avvisato || prima.Confermato || prima.Cancellato);
        // una settimana: una al giorno, alle 8, ognuna col suo giorno
        var settimana = a.Tra(new DateTime(2026, 12, 16), new DateTime(2026, 12, 23));
        Assert.Equal(7, settimana.Count);
        Assert.All(settimana, x => Assert.Equal(new TimeSpan(8, 0, 0), x.Inizio.TimeOfDay));
        Assert.Equal(Enumerable.Range(16, 7), settimana.Select(x => x.Inizio.Day));
        Assert.Equal(7, settimana.Select(x => x.Id).Distinct().Count());
        Assert.All(settimana, x => Assert.Equal(DateOnly.FromDateTime(x.Inizio), x.GiornoSerie));
        // PerId le ritrova con la loro serie
        Assert.Equal(s.Id, a.PerId(settimana[3].Id)!.Serie);
        // prima della prima volta niente
        Assert.Empty(a.Tra(new DateTime(2026, 12, 1), new DateTime(2026, 12, 16)));
    }

    [Fact]
    public void ChiedereDueVolte_NonNeFaIlDoppio()
    {
        var a = Apri();
        a.CreaSerie(Pastiglia());
        for (int i = 0; i < 5; i++)
        {
            Assert.Equal(7, a.Tra(new DateTime(2026, 12, 16), new DateTime(2026, 12, 23)).Count);
            Assert.Single(a.DelGiorno(G(2026, 12, 20)));
        }
        // un pezzo piu' avanti, poi di nuovo quello di prima, poi tutto insieme
        Assert.Equal(31, a.Tra(new DateTime(2027, 3, 1), new DateTime(2027, 4, 1)).Count);
        Assert.Equal(7, a.Tra(new DateTime(2026, 12, 16), new DateTime(2026, 12, 23)).Count);
        Assert.Equal(16 + 31 + 28 + 31, a.Tra(new DateTime(2026, 12, 16), new DateTime(2027, 4, 1)).Count);
        Assert.Equal(0, Conta("SELECT COUNT(*) FROM (SELECT serie, giorno_serie FROM appuntamenti GROUP BY serie, giorno_serie HAVING COUNT(*) > 1)"));
        // riaperto l'archivio: le stesse
        a = Apri();
        Assert.Equal(16 + 31 + 28 + 31, a.Tra(new DateTime(2026, 12, 16), new DateTime(2027, 4, 1)).Count);
    }

    [Fact]
    public void SiPreparanoSoloQuelleCheServono()
    {
        var a = Apri();
        a.CreaSerie(Pastiglia());
        // appena creata: solo i primi giorni
        Assert.InRange(Conta("SELECT COUNT(*) FROM appuntamenti"), 1, Archivio.GiorniPronti + 2);
        a.DelGiorno(G(2026, 12, 20));
        Assert.InRange(Conta("SELECT COUNT(*) FROM appuntamenti"), 1, Archivio.GiorniPronti + 2);
        // leggere quello che c'e' gia' (Tutti, PerId, GiaTra, SingoliTra) non ne prepara
        a.Tutti(); a.PerId(1); a.GiaTra(ora, ora.AddYears(3)); a.SingoliTra(ora, ora.AddYears(3));
        Assert.InRange(Conta("SELECT COUNT(*) FROM appuntamenti"), 1, Archivio.GiorniPronti + 2);
        // "il prossimo impegno" (senza una fine): poco piu' di un anno, non tutto il futuro
        var tutti = a.Tra(ora, DateTime.MaxValue);
        Assert.InRange(tutti.Count, 366, 402);
        Assert.InRange(Conta("SELECT COUNT(*) FROM appuntamenti"), 366, 402);
        // un giorno lontanissimo: mai oltre il tetto (5 anni da adesso)
        Assert.Empty(a.DelGiorno(G(2060, 1, 1)));
        Assert.Empty(a.Tra(new DateTime(2040, 1, 1), new DateTime(2040, 2, 1)));
        var righe = Conta("SELECT COUNT(*) FROM appuntamenti");
        Assert.InRange(righe, 5 * 365 - 2, 5 * 366 + 2);
        Assert.Equal(ora.AddYears(Archivio.AnniPronti).Date, a.Tutti().Max(x => x.Inizio).Date);
        // ...e rifarlo non aggiunge altro
        a.Tra(new DateTime(2040, 1, 1), new DateTime(2040, 2, 1)); a.Tra(ora, DateTime.MaxValue);
        Assert.Equal(righe, Conta("SELECT COUNT(*) FROM appuntamenti"));
    }

    [Fact]
    public void AnniDiUso_UnaRigaAlGiornoEOgniVoltaIlSuoPromemoria()
    {
        var a = Apri();
        a.CreaSerie(Pastiglia());
        a.CreaSerie(Ginnastica());
        int avvisi = 0, lunedi = 0;
        // tre anni: ogni mattina alle 7:45 (un quarto d'ora dopo l'ora del promemoria della pastiglia) si guarda chi c'e' da avvisare
        for (ora = new DateTime(2026, 12, 16, 7, 45, 0); ora < new DateTime(2029, 12, 16); ora = ora.AddDays(1))
        {
            var da = a.DaAvvisare(ora);
            var pastiglia = Assert.Single(da);
            Assert.Equal(("la pastiglia", ora.Date.AddHours(8)), (pastiglia.Titolo, pastiglia.Inizio));
            pastiglia.Avvisato = true; pastiglia.Confermato = true; a.Salva(pastiglia);
            avvisi++;
            if (ora.DayOfWeek == DayOfWeek.Monday)
            {
                var poi = Assert.Single(a.DaAvvisare(ora.AddMinutes(50)));
                Assert.Equal(("la ginnastica", ora.Date.AddHours(9)), (poi.Titolo, poi.Inizio));
                poi.Avvisato = true; poi.Confermato = true; a.Salva(poi);
                lunedi++;
            }
        }
        Assert.Equal(1096, avvisi);
        Assert.Equal(156, lunedi);
        // nell'archivio: quelle passate piu' i pochi giorni tenuti pronti, non di piu'
        Assert.InRange(Conta("SELECT COUNT(*) FROM appuntamenti WHERE titolo = 'la pastiglia'"), 1096, 1096 + Archivio.GiorniPronti + 1);
        Assert.InRange(Conta("SELECT COUNT(*) FROM appuntamenti WHERE titolo = 'la ginnastica'"), 156, 156 + 2);
        Assert.Equal(0, Conta("SELECT COUNT(*) FROM (SELECT serie, giorno_serie FROM appuntamenti GROUP BY serie, giorno_serie HAVING COUNT(*) > 1)"));
    }

    [Fact]
    public void ConfermareUnaVolta_NonToccaLeAltre()
    {
        var a = Apri();
        a.CreaSerie(Pastiglia());
        ora = new DateTime(2026, 12, 16, 7, 40, 0);
        var oggi = Assert.Single(a.DaAvvisare(ora));
        oggi.Avvisato = true; a.Salva(oggi);
        Assert.Equal(oggi.Id, Assert.Single(a.NonConfermati(ora)).Id);
        oggi.Confermato = true; a.Salva(oggi);
        Assert.Empty(a.NonConfermati(ora));
        Assert.Empty(a.DaAvvisare(ora));
        // domani bussa di nuovo, per la volta di domani
        ora = ora.AddDays(1);
        var domani = Assert.Single(a.DaAvvisare(ora));
        Assert.NotEqual(oggi.Id, domani.Id);
        Assert.Equal(new DateTime(2026, 12, 17, 8, 0, 0), domani.Inizio);
        Assert.False(domani.Avvisato || domani.Confermato);
        Assert.True(a.PerId(oggi.Id)!.Confermato);
    }

    [Fact]
    public void LaFine_DopoNonCeNeSonoPiu()
    {
        var a = Apri();
        var s = Pastiglia(); s.Fino = G(2026, 12, 20);
        a.CreaSerie(s);
        Assert.Equal(new[] { 16, 17, 18, 19, 20 }, a.Tra(ora, ora.AddYears(1)).Select(x => x.Inizio.Day));
        Assert.Equal(5, Conta("SELECT COUNT(*) FROM appuntamenti"));
        // finita: non c'e' piu' niente da preparare, neanche riaprendo
        a = Apri();
        a.Tra(ora, DateTime.MaxValue);
        Assert.Equal(5, Conta("SELECT COUNT(*) FROM appuntamenti"));
    }

    [Fact]
    public void LaFinePrimaDellInizio_NessunaVolta()
    {
        var a = Apri();
        var s = Pastiglia(); s.Fino = G(2026, 12, 10);
        Assert.Null(a.CreaSerie(s));
        Assert.Empty(a.Tra(ora.AddYears(-1), ora.AddYears(1)));
        Assert.Equal(0, Conta("SELECT COUNT(*) FROM appuntamenti"));
    }

    [Fact]
    public void DalleDieciAlleDodici_OgniVoltaHaLaSuaFine()
    {
        var a = Apri();
        var s = Ginnastica(); s.DurataMin = 90; s.PreavvisoMin = 60;
        a.CreaSerie(s);
        var volte = a.Tra(ora, ora.AddDays(30));
        Assert.Equal(4, volte.Count);
        Assert.All(volte, x => Assert.Equal((x.Inizio.AddMinutes(90), 60), (x.Fine!.Value, x.PreavvisoMin)));
    }

    // ================================================================ solo questa / tutte le volte
    [Fact]
    public void CancellataSoloQuesta_NonTornaELeAltreRestano()
    {
        var a = Apri();
        a.CreaSerie(Pastiglia());
        var giovedi = Assert.Single(a.DelGiorno(G(2026, 12, 17)));
        giovedi.Cancellato = true; a.Salva(giovedi);
        Assert.Empty(a.DelGiorno(G(2026, 12, 17)));
        // preparando le altre (anche dopo aver riaperto) quella resta cancellata
        a = Apri();
        var mese = a.Tra(new DateTime(2026, 12, 16), new DateTime(2027, 1, 16));
        Assert.Equal(30, mese.Count);
        Assert.DoesNotContain(mese, x => x.Inizio.Date == new DateTime(2026, 12, 17));
        Assert.True(a.PerId(giovedi.Id)!.Cancellato);
        Assert.Equal(1, Conta("SELECT COUNT(*) FROM appuntamenti WHERE giorno_serie = '2026-12-17'"));
    }

    [Fact]
    public void SpostataSoloQuesta_RestaDoveStataMessa()
    {
        var a = Apri();
        var s = Ginnastica();
        a.CreaSerie(s);
        var lunedi = Assert.Single(a.DelGiorno(G(2026, 12, 28)));
        lunedi.Inizio = new DateTime(2026, 12, 29, 15, 0, 0); a.Salva(lunedi);
        a = Apri();
        var volte = a.Tra(ora, new DateTime(2027, 1, 12)).Select(x => x.Inizio).ToList();
        Assert.Equal(new[] { new DateTime(2026, 12, 21, 9, 0, 0), new DateTime(2026, 12, 29, 15, 0, 0), new DateTime(2027, 1, 4, 9, 0, 0), new DateTime(2027, 1, 11, 9, 0, 0) }, volte);
        // resta una volta di quella serie, col suo giorno d'origine
        var spostata = a.PerId(lunedi.Id)!;
        Assert.Equal((s.Id, G(2026, 12, 28)), (spostata.Serie!.Value, spostata.GiornoSerie!.Value));
    }

    [Fact]
    public void TutteLeVolte_DallaPrima_LaSerieNonCePiu()
    {
        var a = Apri();
        var s = Pastiglia();
        var prima = a.CreaSerie(s)!;
        a.Tra(ora, ora.AddDays(60));
        Assert.True(a.CancellaSerieDa(s.Id, prima.GiornoSerie!.Value) >= 60);
        Assert.Empty(a.Tra(ora, ora.AddYears(2)));
        Assert.Equal(0, Conta("SELECT COUNT(*) FROM appuntamenti"));
        Assert.Empty(a.SerieVive());
        Assert.True(a.SeriePerId(s.Id)!.Cancellata);
        // e non torna, neanche riaprendo
        a = Apri();
        Assert.Empty(a.Tra(ora, DateTime.MaxValue));
        Assert.Empty(a.DaAvvisare(new DateTime(2026, 12, 18, 7, 45, 0)));
    }

    [Fact]
    public void TutteLeVolte_DaUnaInPoi_QuellePrimaRestano()
    {
        var a = Apri();
        var s = Pastiglia();
        a.CreaSerie(s);
        // quelle gia' passate (fatte) e quelle prima del giorno indicato restano
        ora = new DateTime(2026, 12, 20, 10, 0, 0);
        a.Tra(ora, ora.AddDays(30));
        a.CancellaSerieDa(s.Id, G(2026, 12, 22));
        Assert.Equal(new[] { 16, 17, 18, 19, 20, 21 }, a.Tra(new DateTime(2026, 12, 1), new DateTime(2027, 6, 1)).Select(x => x.Inizio.Day));
        var rimasta = a.SeriePerId(s.Id)!;
        Assert.False(rimasta.Cancellata);
        Assert.Equal(G(2026, 12, 21), rimasta.Fino);
        // chi e' una volta di quella serie non ha piu' altre volte dopo: non c'e' niente da chiedere
        Assert.Null(a.SerieDi(a.DelGiorno(G(2026, 12, 21))[0]));
        Assert.NotNull(a.SerieDi(a.DelGiorno(G(2026, 12, 20))[0]));
    }

    [Fact]
    public void TutteLeVolte_AncheQuelleSpostateUnaPerUna_MaNonLeAltreCose()
    {
        var a = Apri();
        var s = Ginnastica();
        a.CreaSerie(s);
        a.CreaSerie(Pastiglia());
        var dentista = a.Salva(new Appuntamento { Titolo = "dentista", Inizio = new DateTime(2026, 12, 28, 9, 0, 0) });
        var spostata = Assert.Single(a.DelGiorno(G(2027, 1, 4)), x => x.Serie == s.Id);
        spostata.Inizio = new DateTime(2027, 1, 5, 18, 0, 0); a.Salva(spostata);
        a.CancellaSerieDa(s.Id, G(2026, 12, 21));
        var rimasti = a.Tra(ora, new DateTime(2027, 1, 20));
        Assert.DoesNotContain(rimasti, x => x.Titolo == "la ginnastica");
        Assert.Contains(rimasti, x => x.Id == dentista.Id);
        Assert.Equal(35, rimasti.Count(x => x.Titolo == "la pastiglia"));
    }

    [Fact]
    public void TutteLeVolte_UnaVoltaCollegataAUnCalendarioEsterno_RestaSegnataCancellata()
    {
        var a = Apri();
        var s = Ginnastica();
        a.CreaSerie(s);
        var volta = Assert.Single(a.DelGiorno(G(2026, 12, 28)));
        a.SalvaCollegamento(new Collegamento(volta.Id, "google", "g-77", DateTime.Now, DateTime.Now));
        a.CancellaSerieDa(s.Id, G(2026, 12, 21));
        // (la sincronizzazione, vedendola cancellata e collegata, la toglie anche di la')
        Assert.True(a.PerId(volta.Id)!.Cancellato);
        Assert.Equal(1, Conta("SELECT COUNT(*) FROM appuntamenti"));
        Assert.Empty(a.Tra(ora, ora.AddYears(1)));
    }

    [Fact]
    public void SpostateTutteLeVolte_DaQuellaInPoiConLaRegolaNuova()
    {
        var a = Apri();
        var s = Ginnastica();          // ogni lunedi' alle 9, dal 21 dicembre
        a.CreaSerie(s);
        a.Tra(ora, new DateTime(2027, 2, 1));
        // la volta del 4 gennaio cancellata "solo questa", quella dell'11 spostata "solo questa"
        var quattro = Assert.Single(a.DelGiorno(G(2027, 1, 4))); quattro.Cancellato = true; a.Salva(quattro);
        var undici = Assert.Single(a.DelGiorno(G(2027, 1, 11))); undici.Inizio = new DateTime(2027, 1, 13, 16, 0, 0); a.Salva(undici);
        // dal 28 dicembre: tutte alle 10 (stesso giorno)
        var ventotto = Assert.Single(a.DelGiorno(G(2026, 12, 28)));
        var nuova = a.SpostaSerieDa(s.Id, ventotto, new DateTime(2026, 12, 28, 10, 0, 0), s.Regola)!;
        Assert.Equal((ventotto.Id, new DateTime(2026, 12, 28, 10, 0, 0)), (nuova.Id, nuova.Inizio));
        var volte = a.Tra(ora, new DateTime(2027, 2, 1)).Select(x => x.Inizio).ToList();
        Assert.Equal(new[]
        {
            new DateTime(2026, 12, 21, 9, 0, 0),      // quella prima resta alle 9
            new DateTime(2026, 12, 28, 10, 0, 0),
            new DateTime(2027, 1, 13, 16, 0, 0),      // spostata "solo questa": resta dov'era stata messa (il 4 resta cancellato)
            new DateTime(2027, 1, 18, 10, 0, 0),
            new DateTime(2027, 1, 25, 10, 0, 0),
        }, volte);
        var serie = a.SeriePerId(s.Id)!;
        Assert.Equal((new DateTime(2026, 12, 28, 10, 0, 0), Settimana(DayOfWeek.Monday)), (serie.Inizio, serie.Regola));
        // ...e avanti cosi' anche per quelle non ancora preparate
        Assert.Equal(new DateTime(2027, 6, 7, 10, 0, 0), Assert.Single(a.DelGiorno(G(2027, 6, 7))).Inizio);
    }

    [Fact]
    public void SpostateTutteLeVolte_AUnAltroGiornoDellaSettimana()
    {
        var a = Apri();
        var s = Ginnastica();
        var prima = a.CreaSerie(s)!;
        a.Tra(ora, new DateTime(2027, 1, 20));
        // dal lunedi' 21 alle 9 al martedi' 22 alle 10, tutte le volte
        var nuova = a.SpostaSerieDa(s.Id, prima, new DateTime(2026, 12, 22, 10, 0, 0), s.Regola.SpostataA(G(2026, 12, 21), G(2026, 12, 22)))!;
        Assert.Equal((prima.Id, G(2026, 12, 22)), (nuova.Id, nuova.GiornoSerie!.Value));
        var volte = a.Tra(ora, new DateTime(2027, 1, 20)).ToList();
        Assert.Equal(new[] { 22, 29, 5, 12, 19 }, volte.Select(x => x.Inizio.Day));
        Assert.All(volte, x => Assert.Equal((DayOfWeek.Tuesday, 10), (x.Inizio.DayOfWeek, x.Inizio.Hour)));
        Assert.Equal(0, Conta("SELECT COUNT(*) FROM appuntamenti WHERE strftime('%w', inizio) = '1'"));
    }

    [Fact]
    public void SpostataLaSerie_IPromemoriaRipartono()
    {
        var a = Apri();
        var s = Pastiglia();
        var prima = a.CreaSerie(s)!;
        prima.Avvisato = true; prima.Confermato = true; a.Salva(prima);
        var nuova = a.SpostaSerieDa(s.Id, prima, new DateTime(2026, 12, 16, 20, 0, 0), s.Regola)!;
        Assert.False(nuova.Avvisato || nuova.Confermato);
        ora = new DateTime(2026, 12, 16, 19, 40, 0);
        Assert.Equal(new DateTime(2026, 12, 16, 20, 0, 0), Assert.Single(a.DaAvvisare(ora)).Inizio);
        ora = new DateTime(2026, 12, 17, 7, 40, 0);
        Assert.Empty(a.DaAvvisare(ora).Where(x => x.Inizio.Date == ora.Date));
    }

    [Fact]
    public void IlNomeEIlPreavviso_CambianoPerTutteDaQuelGiorno()
    {
        var a = Apri();
        var s = Ginnastica();
        a.CreaSerie(s);
        a.Tra(ora, new DateTime(2027, 1, 20));
        a.RinominaSerie(s.Id, G(2026, 12, 28), "lo yoga");
        a.PreavvisoSerie(s.Id, G(2026, 12, 28), 60, ora);
        var volte = a.Tra(ora, new DateTime(2027, 3, 1));
        Assert.Equal(("la ginnastica", 30), (volte[0].Titolo, volte[0].PreavvisoMin));
        Assert.All(volte.Skip(1), x => Assert.Equal(("lo yoga", 60), (x.Titolo, x.PreavvisoMin)));
        Assert.Equal(10, volte.Count);
        Assert.Equal(("lo yoga", 60), (a.SeriePerId(s.Id)!.Titolo, a.SeriePerId(s.Id)!.PreavvisoMin));
    }

    // ================================================================ con gli altri appuntamenti
    [Fact]
    public void UnAppuntamentoUgualeCheCeGia_DiventaQuellaVolta()
    {
        var a = Apri();
        // ieri ha segnato "lunedi' alle 9 la ginnastica"; oggi dice "ogni lunedi' alle 9 la ginnastica"
        var gia = a.Salva(new Appuntamento { Titolo = "La ginnastica", Inizio = new DateTime(2026, 12, 21, 9, 0, 0), PreavvisoMin = 45 });
        var altro = a.Salva(new Appuntamento { Titolo = "dentista", Inizio = new DateTime(2026, 12, 28, 9, 0, 0) });
        var s = Ginnastica();
        var prima = a.CreaSerie(s)!;
        Assert.Equal(gia.Id, prima.Id);
        Assert.Equal((s.Id, G(2026, 12, 21), 45), (prima.Serie!.Value, prima.GiornoSerie!.Value, prima.PreavvisoMin));
        Assert.Single(a.DelGiorno(G(2026, 12, 21)));
        // un'altra cosa alla stessa ora resta un'altra cosa
        var il28 = a.DelGiorno(G(2026, 12, 28));
        Assert.Equal(2, il28.Count);
        Assert.Null(a.PerId(altro.Id)!.Serie);
    }

    [Fact]
    public void SingoliTra_NienteVolteDelleSerie()
    {
        var a = Apri();
        a.CreaSerie(Pastiglia());
        var dentista = a.Salva(new Appuntamento { Titolo = "dentista", Inizio = new DateTime(2026, 12, 18, 10, 0, 0) });
        Assert.Equal(dentista.Id, Assert.Single(a.SingoliTra(ora.AddDays(-30), ora.AddDays(365))).Id);
        // ...e non ne ha preparate per un anno
        Assert.InRange(Conta("SELECT COUNT(*) FROM appuntamenti"), 2, Archivio.GiorniPronti + 3);
    }

    [Fact]
    public void DaAvvisare_ComePrimaPerGliAppuntamentiDaSoli()
    {
        var a = Apri();
        var vicino = a.Salva(new Appuntamento { Titolo = "dentista", Inizio = ora.AddMinutes(20) });
        var lontano = a.Salva(new Appuntamento { Titolo = "notaio", Inizio = ora.AddDays(10) });
        var treGiorniPrima = a.Salva(new Appuntamento { Titolo = "prenotare", Inizio = ora.AddDays(3).AddMinutes(-5), PreavvisoMin = 3 * 24 * 60 });
        var passato = a.Salva(new Appuntamento { Titolo = "vecchio", Inizio = ora.AddHours(-3) });
        var appenaCominciato = a.Salva(new Appuntamento { Titolo = "cominciato", Inizio = ora.AddHours(-1) });
        Assert.Equal(new[] { appenaCominciato.Id, vicino.Id, treGiorniPrima.Id }, a.DaAvvisare(ora).Select(x => x.Id));
        a.Rimanda(vicino.Id, ora.AddMinutes(10));
        Assert.DoesNotContain(a.DaAvvisare(ora), x => x.Id == vicino.Id);
        Assert.Contains(a.DaAvvisare(ora.AddMinutes(10)), x => x.Id == vicino.Id);
        Assert.Contains(a.DaAvvisare(ora.AddDays(10).AddMinutes(-30)), x => x.Id == lontano.Id);
        Assert.DoesNotContain(a.DaAvvisare(ora.AddDays(10).AddMinutes(-31)), x => x.Id == lontano.Id);
        Assert.DoesNotContain(a.DaAvvisare(ora), x => x.Id == passato.Id);
    }

    // ================================================================ tanti anni, tante serie: resta svelto
    [Fact]
    public void CinqueSerieETreAnniDiStoria_LeLettureRestanoSvelte()
    {
        var a = Apri();
        foreach (var (titolo, h) in new[] { ("la pastiglia della pressione", 8), ("le gocce", 13), ("la pastiglia della sera", 20), ("misurare la pressione", 7), ("innaffiare", 18) })
            a.CreaSerie(new Serie { Titolo = titolo, Regola = new Regola(Frequenza.Giorno), Inizio = new DateTime(2026, 12, 16, h, 0, 0) });
        a.CreaSerie(Ginnastica());
        // tre anni dopo
        ora = new DateTime(2029, 12, 16, 10, 0, 0);
        var sw = Stopwatch.StartNew();
        a.Tra(ora, ora.AddDays(7));
        var primaLettura = sw.Elapsed;       // prepara tre anni di arretrato in una volta sola
        Assert.InRange(Conta("SELECT COUNT(*) FROM appuntamenti"), 5 * 1096, 5 * 1110 + 170);
        sw.Restart();
        for (int i = 0; i < 50; i++)
        {
            Assert.Equal(5, a.DelGiorno(DateOnly.FromDateTime(ora).AddDays(i % 7)).Count(x => x.Serie != null && x.Titolo != "la ginnastica"));
            a.DaAvvisare(ora.AddMinutes(i));
            a.NonConfermati(ora);
        }
        var cinquanta = sw.Elapsed;
        sw.Restart();
        var dueAnni = a.Tra(ora.AddHours(-1), ora.AddYears(2));
        var lettiDueAnni = sw.Elapsed;
        Assert.InRange(dueAnni.Count, 5 * 730, 5 * 732 + 106);
        // (limiti larghi: la macchina delle prove puo' essere carica; l'ordine di grandezza e' quello che conta)
        Assert.True(primaLettura < TimeSpan.FromSeconds(3), $"prima lettura {primaLettura.TotalMilliseconds:0} ms");
        Assert.True(cinquanta < TimeSpan.FromSeconds(2), $"50 giri {cinquanta.TotalMilliseconds:0} ms");
        Assert.True(lettiDueAnni < TimeSpan.FromSeconds(2), $"due anni {lettiDueAnni.TotalMilliseconds:0} ms");
    }
}
