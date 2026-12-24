using System.Text;
using Ghiotto.Core;
using MimeKit;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>Detto dall'utente il 23 dicembre: "perche' se scrivo email 2026 mi escono quelle 2025?". L'anno scritto da solo
/// era una parola da cercare, e uscivano le mail dell'anno prima che il 2026 lo nominavano ("Calendario raccolta 2026").
/// Ora e' il periodo: a voce, con Invio e mentre si scrive col tasto Email acceso (stesso elenco).</summary>
public class MailPerAnnoTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "ghiotto-anno-" + Guid.NewGuid().ToString("N"));
    readonly Posta posta; readonly Archivio arch; readonly Impostazioni imp;
    static readonly DateTime Oggi = new(2026, 12, 23, 18, 40, 0);

    public MailPerAnnoTests()
    {
        Directory.CreateDirectory(dir);
        var m = new List<MimeMessage>();
        // 2026: dodici bollette (una al mese), un calendario delle lezioni, il calendario dell'anno dopo arrivato a dicembre
        for (int i = 0; i < 12; i++) m.Add(Msg($"a{i}@x", "Enel Energia", "Bolletta numero " + i, "Importo da pagare", new DateTime(2026, 1 + i, 10, 9, 0, 0)));
        m.Add(Msg("l1@x", "Scuola di musica", "Calendario lezioni", "Le lezioni riprendono a ottobre", new DateTime(2026, 9, 20, 9, 0, 0)));
        m.Add(Msg("l2@x", "Comune di Vieste", "Calendario raccolta 2027", "Il calendario dell'anno nuovo", new DateTime(2026, 12, 15, 9, 0, 0)));
        // 2025: avvisi del Comune; alcuni nominano il 2026 (nell'oggetto o solo nel testo), una bolletta, un calendario vecchio
        for (int i = 0; i < 12; i++)
            m.Add(Msg($"b{i}@x", "Comune di Vieste", i % 3 == 0 ? "Calendario raccolta 2026" : "Avviso numero " + i,
                      i % 4 == 1 ? "Le tariffe per il 2026 cambiano" : "Testo dell'avviso", new DateTime(2025, 1 + i, 12, 9, 0, 0)));
        m.Add(Msg("b20@x", "Enel Energia", "Bolletta di chiusura", "Importo da pagare", new DateTime(2025, 6, 3, 9, 0, 0)));
        m.Add(Msg("b21@x", "Parrocchia", "Calendario delle messe", "Orari", new DateTime(2025, 3, 3, 9, 0, 0)));
        // 2024: la banca
        for (int i = 0; i < 6; i++) m.Add(Msg($"c{i}@x", "Banca", "Estratto conto " + i, "Saldo", new DateTime(2024, 1 + i, 5, 9, 0, 0)));
        var profilo = Path.Combine(dir, "Profiles", "abcd.default-release");
        var locali = Path.Combine(profilo, "Mail", "Local Folders");
        Directory.CreateDirectory(locali);
        var inbox = Path.Combine(locali, "Inbox");
        File.WriteAllText(inbox + ".msf", "");
        using (var f = new FileStream(inbox, FileMode.Create))
        {
            var opz = FormatOptions.Default.Clone(); opz.NewLineFormat = NewLineFormat.Unix;
            foreach (var x in m) { f.Write(Encoding.ASCII.GetBytes("From - Sun Jan 10 10:00:00 2027\n")); x.WriteTo(opz, f); f.Write("\n"u8); }
        }
        posta = new Posta(Path.Combine(dir, "indice.db"), Path.Combine(dir, "allegati"), () => Oggi);
        posta.Indicizza(profilo);
        arch = new Archivio(Path.Combine(dir, "a.db"));
        imp = Impostazioni.Carica(Path.Combine(dir, "imp.json"));
    }

    public void Dispose()
    {
        posta.Dispose(); arch.Dispose();
        try { Directory.Delete(dir, true); } catch { }
    }

    static MimeMessage Msg(string id, string da, string oggetto, string testo, DateTime data)
    {
        var m = new MimeMessage();
        m.From.Add(new MailboxAddress(da, "mittente@esempio.it"));
        m.To.Add(new MailboxAddress("Papà", "papa@esempio.it"));
        m.Subject = oggetto; m.MessageId = id; m.Date = new DateTimeOffset(data);
        m.Body = new TextPart("plain") { Text = testo };
        return m;
    }

    Cervello Nuovo(string tasto = "", bool scritto = false) =>
        new(arch, imp, posta, () => Oggi) { Caso = _ => 0, ConNome = true, Chiamato = true, FiltroCerca = tasto, Scritto = scritto };

    /// <summary>I quattro modi: mentre si scrive col tasto Email, Invio col tasto Email, Invio senza tasti, a voce.</summary>
    IEnumerable<(string Modo, IReadOnlyList<MailTrovata>? Mail, string? Detto)> Modi(string scritto, bool ancheSenzaTasti = true)
    {
        yield return ("mentre scrive", Nuovo("email", true).CercaMailScritte(scritto), null);
        var r = Nuovo("email", true).Ascolta(scritto, true);
        yield return ("Invio col tasto Email", r?.Mail, r?.Testo);
        if (ancheSenzaTasti)
        {
            r = Nuovo("", true).Ascolta(scritto, true);
            yield return ("Invio senza tasti", r?.Mail, r?.Testo);
        }
        r = Nuovo().Ascolta("Ehi Ghiotto, cerca le " + (scritto.Contains("mail") || scritto.Contains("posta") ? scritto : "mail " + scritto), true);
        yield return ("a voce", r?.Mail, r?.Testo);
    }

    static string Anni(IReadOnlyList<MailTrovata>? l) =>
        l == null ? "niente" : string.Join(" ", l.GroupBy(m => m.Data.Year).OrderByDescending(g => g.Key).Select(g => g.Key + ":" + g.Count()));

    // ---------------------------------------------------------------- l'anno da solo: le mail di quell'anno e basta
    [Theory]
    [InlineData("email 2026", 2026, 14)]
    [InlineData("mail 2026", 2026, 14)]
    [InlineData("le mail 2026", 2026, 14)]
    [InlineData("email del 2026", 2026, 14)]
    [InlineData("mail nel 2026", 2026, 14)]
    [InlineData("email 2025", 2025, 14)]
    [InlineData("le email 2025", 2025, 14)]
    [InlineData("mail 2024", 2024, 6)]
    [InlineData("EMAIL 2024", 2024, 6)]
    public void LAnnoScrittoDaSolo_SonoLeMailDiQuellAnno_InTuttiIModi(string scritto, int anno, int quante)
    {
        foreach (var (modo, mail, detto) in Modi(scritto))
        {
            Assert.True(mail != null, $"«{scritto}» {modo}: nessun elenco ({detto})");
            Assert.True(mail!.Count == quante && mail.All(x => x.Data.Year == anno), $"«{scritto}» {modo}: {Anni(mail)}");
            Assert.True(mail.Zip(mail.Skip(1)).All(x => x.First.Data >= x.Second.Data), $"«{scritto}» {modo}: non in ordine");
            if (detto != null) Assert.StartsWith($"Ho trovato {quante} email nel {anno}", detto);
        }
    }

    [Theory]
    [InlineData("2026", 2026, 14)]
    [InlineData("2025", 2025, 14)]
    [InlineData("2024", 2024, 6)]
    public void ColTastoEmail_BastaLAnno(string scritto, int anno, int quante)
    {
        // (senza tasti accesi un numero da solo non e' una ricerca nella posta: li' si guarda nel computer, come prima)
        foreach (var (modo, mail, detto) in Modi(scritto, ancheSenzaTasti: false))
            Assert.True(mail != null && mail.Count == quante && mail.All(x => x.Data.Year == anno), $"«{scritto}» {modo}: {Anni(mail)} ({detto})");
    }

    [Fact]
    public void ProprioQuelloCheHaScrittoLUtente_Email2026_NonEsconoPiuQuelleDel2025()
    {
        var mail = Nuovo("email", true).CercaMailScritte("email 2026");
        Assert.DoesNotContain(mail, x => x.Data.Year == 2025);
        Assert.Equal("Calendario raccolta 2027", mail[0].Oggetto);                 // la piu' recente del 2026 in alto
        var r = Nuovo("", true).Ascolta("email 2026", true)!;
        Assert.DoesNotContain(r.Mail!, x => x.Data.Year == 2025);
        Assert.Equal(mail.Select(x => x.Oggetto), r.Mail!.Select(x => x.Oggetto));
    }

    [Fact]
    public void UnAnnoSenzaMail_LoDice_ENonTiraFuoriQuelleCheLoNominano()
    {
        foreach (var (modo, mail, detto) in Modi("email 2019"))
        {
            Assert.True(mail == null || mail.Count == 0, $"{modo}: {Anni(mail)}");
            if (detto != null) Assert.StartsWith("Nel 2019 non trovo nessuna mail", detto);
        }
    }

    // ---------------------------------------------------------------- con altre parole: quell'anno, e quelle che lo nominano
    [Fact]
    public void ParolaEAnno_QuelleDiQuellAnno_EQuelleCheLAnnoLoNominano()
    {
        foreach (var (modo, mail, detto) in Modi("calendario 2026", ancheSenzaTasti: false))
        {
            Assert.NotNull(mail);
            // del 2026 con "calendario": le lezioni e la raccolta 2027; del 2025 solo quelle che nominano il 2026 (quattro)
            Assert.True(mail!.Count == 6, $"{modo}: {string.Join(" | ", mail.Select(x => x.Data.Year + " " + x.Oggetto))}");
            Assert.Equal(new[] { "Calendario raccolta 2027", "Calendario lezioni" }, mail.Take(2).Select(x => x.Oggetto));
            Assert.All(mail.Skip(2), x => Assert.Equal("Calendario raccolta 2026", x.Oggetto));
            Assert.DoesNotContain(mail, x => x.Oggetto == "Calendario delle messe");          // del 2025 e non nomina il 2026
            // ci sono mail di due anni: non si dice "nel 2026"
            if (detto != null) { Assert.StartsWith("Ho trovato 6 email,", detto); Assert.DoesNotContain("nel 2026", detto); }
        }
    }

    [Theory]
    [InlineData("bolletta 2026", 2026, 12)]
    [InlineData("email bolletta 2026", 2026, 12)]
    [InlineData("bolletta 2025", 2025, 1)]
    [InlineData("enel 2025", 2025, 1)]
    [InlineData("le mail di enel 2026", 2026, 12)]
    [InlineData("banca 2024", 2024, 6)]
    public void ParolaEAnno_SoloQuelleDiQuellAnno_SeNessunAltraLoNomina(string scritto, int anno, int quante)
    {
        foreach (var (modo, mail, detto) in Modi(scritto, ancheSenzaTasti: scritto.Contains("mail")))
        {
            Assert.True(mail != null && mail.Count == quante && mail.All(x => x.Data.Year == anno), $"«{scritto}» {modo}: {Anni(mail)} ({detto})");
            if (detto != null && quante > 1) Assert.StartsWith($"Ho trovato {quante} email nel {anno}", detto);
        }
    }

    [Fact]
    public void ParolaEAnno_SeNonCeNiente_LoDiceConLAnno_ENonElencaQuelleDegliAltriAnni()
    {
        // (prima "bolletta 2024" elencava tutte le bollette, di qualunque anno)
        foreach (var (modo, mail, detto) in Modi("bolletta 2024", ancheSenzaTasti: false))
        {
            Assert.True(mail == null || mail.Count == 0, $"{modo}: {Anni(mail)}");
            if (detto != null) Assert.StartsWith("Nel 2024 non trovo nessuna mail su bolletta", detto);
        }
    }

    // ---------------------------------------------------------------- quello che NON cambia
    [Fact]
    public void UnAnnoCheDeveAncoraVenire_RestaUnaParola()
    {
        // una mail del 2027 non puo' esserci: "2027" sono quelle che lo nominano (il calendario nuovo, arrivato a dicembre)
        foreach (var (modo, mail, _) in Modi("email 2027"))
            Assert.True(mail is { Count: 1 } && mail[0].Oggetto == "Calendario raccolta 2027", $"{modo}: {Anni(mail)}");
    }

    [Fact]
    public void LaParolaChiestaApposta_RestaUnaParola()
    {
        var r = Nuovo().Ascolta("Ehi Ghiotto, cerca nelle mail la parola 2026", true)!;
        Assert.NotNull(r.Mail);
        Assert.All(r.Mail!, x => Assert.Equal(2025, x.Data.Year));              // quelle che il 2026 lo nominano
        Assert.Equal(6, r.Mail!.Count);                                           // quattro nell'oggetto, tre nel testo (una in tutti e due)
    }

    [Theory]
    [InlineData("email dicembre 2026", 2026, 12, 2)]
    [InlineData("mail di giugno 2025", 2025, 6, 2)]
    [InlineData("bolletta marzo 2026", 2026, 3, 1)]
    public void MeseEAnno_ComePrima_AncheMentreSiScrive(string scritto, int anno, int mese, int quante)
    {
        foreach (var (modo, mail, detto) in Modi(scritto, ancheSenzaTasti: scritto.Contains("mail")))
            Assert.True(mail != null && mail.Count == quante && mail.All(x => x.Data.Year == anno && x.Data.Month == mese), $"«{scritto}» {modo}: {Anni(mail)} ({detto})");
    }

    [Theory]
    [InlineData("mail di quest'anno", 2026, 14)]
    [InlineData("mail dell'anno scorso", 2025, 14)]
    [InlineData("email dal 2024 al 2025", 0, 20)]
    public void GliAltriPeriodi_ComePrima_AncheMentreSiScrive(string scritto, int anno, int quante)
    {
        foreach (var (modo, mail, detto) in Modi(scritto))
            Assert.True(mail != null && mail.Count == quante && (anno == 0 || mail.All(x => x.Data.Year == anno)), $"«{scritto}» {modo}: {Anni(mail)} ({detto})");
    }

    [Theory]
    [InlineData("enel")]
    [InlineData("bolletta")]
    [InlineData("comune")]
    [InlineData("calendario")]
    [InlineData("estratto conto")]
    [InlineData("bol")]
    [InlineData("vieste avviso")]
    public void SenzaPeriodo_NienteCambia_EMentreSiScriveELoStessoDiInvio(string scritto)
    {
        var vivo = Nuovo("email", true).CercaMailScritte(scritto);
        var invio = Nuovo("email", true).Ascolta(scritto, true)!.Mail!;
        Assert.NotEmpty(vivo);
        Assert.Equal(invio.Select(x => (x.Data, x.Oggetto)), vivo.Select(x => (x.Data, x.Oggetto)));
        Assert.True(vivo.Select(x => x.Data.Year).Distinct().Count() >= 1);
    }

    [Theory]
    [InlineData("2026")]
    [InlineData("email 2026")]
    [InlineData("2025")]
    [InlineData("bolletta 2026")]
    [InlineData("calendario 2026")]
    [InlineData("enel 2025")]
    [InlineData("email dicembre 2026")]
    [InlineData("bolletta marzo 2026")]
    [InlineData("comune giugno 2025")]
    [InlineData("mail dell'anno scorso")]
    [InlineData("banca 2024")]
    public void ColPeriodo_MentreSiScriveELoStessoElencoDiInvio(string scritto)
    {
        var vivo = Nuovo("email", true).CercaMailScritte(scritto);
        var invio = Nuovo("email", true).Ascolta(scritto, true)!.Mail!;
        Assert.NotEmpty(vivo);
        Assert.Equal(invio.Select(x => (x.Data, x.Oggetto)), vivo.Select(x => (x.Data, x.Oggetto)));
    }

    [Fact]
    public void ScrivendoLAnnoUnaCifraAllaVolta_AllaQuartaCifraArrivanoLeMailDellAnno()
    {
        var c = Nuovo("email", true);
        // "202": ancora una parola (l'inizio di qualcosa): le mail che hanno una parola che comincia cosi' ("2026", "2027")
        var inizio = c.CercaMailScritte("202");
        Assert.NotEmpty(inizio);
        Assert.DoesNotContain(inizio, x => x.Oggetto.StartsWith("Bolletta numero"));
        var tutte = c.CercaMailScritte("2026");
        Assert.Equal(14, tutte.Count);
        Assert.All(tutte, x => Assert.Equal(2026, x.Data.Year));
    }

    // ---------------------------------------------------------------- restringere il campo con l'anno
    [Fact]
    public void RestringereIlCampo_DicendoLAnno()
    {
        var c = Nuovo();
        var r = c.Ascolta("Ehi Ghiotto, cerca le mail del comune", true)!;
        Assert.Equal(13, r.Mail!.Count);                                           // dodici del 2025 e il calendario 2027
        Assert.Contains("restringa il campo", r.Testo);
        var r2 = c.Ascolta("Ehi Ghiotto, 2025", true)!;
        Assert.Equal(12, r2.Mail!.Count);
        Assert.All(r2.Mail!, x => Assert.Equal(2025, x.Data.Year));
    }

    // ---------------------------------------------------------------- scritto nella barra, come lo scrive il papa'
    [Theory]
    [InlineData("email 2026", 7, "nel 2026")]
    [InlineData("posta 2026", 7, "nel 2026")]
    [InlineData("la posta del 2026", 7, "nel 2026")]
    [InlineData("la posta 2026", 7, "nel 2026")]
    [InlineData("posta del 2025", 5, "nel 2025")]
    [InlineData("le email del 2026", 7, "nel 2026")]
    [InlineData("tutte le email 2026", 7, "nel 2026")]
    [InlineData("mail anno 2026", 7, "nel 2026")]
    [InlineData("mail 2026 enel", 5, "nel 2026")]
    [InlineData("email di enel del 2026", 5, "nel 2026")]
    [InlineData("la posta dell'anno scorso", 5, "l'anno scorso")]
    [InlineData("posta di quest'anno", 7, "quest'anno")]
    public void ScrittoNellaBarra_ConESenzaIlTastoEmail(string scritto, int quante, string periodo)
    {
        foreach (var tasto in new[] { "email", "" })
        {
            var s = new Simulatore { Adesso = Oggi };
            for (int i = 0; i < 5; i++) s.Posta.Aggiungi(new DateTime(2026, 1 + i, 10, 9, 0, 0), "Enel Energia", "Bolletta numero " + i);
            for (int i = 0; i < 4; i++) s.Posta.Aggiungi(new DateTime(2025, 1 + i, 10, 9, 0, 0), "Comune", "Tariffe 2026 numero " + i);
            s.Cervello.FiltroCerca = tasto;
            s.Scrive(scritto);
            var mail = s.Azioni.LastOrDefault()?.Mail;
            Assert.True(mail != null && mail.Count == quante, $"«{scritto}» tasto «{tasto}»: {Anni(mail)} | {s.UltimaRisposta}");
            Assert.StartsWith($"Ho trovato {quante} email {periodo}", s.UltimaRisposta);
        }
    }

    [Theory]
    [InlineData("domani devo andare alla posta")]
    [InlineData("ricordami la posta domani alle 10")]
    public void LUfficioPostale_NonELaPostaElettronica(string frase)
    {
        var c = Interprete.Capisci(frase, Oggi);
        Assert.NotEqual(Tipo.CercaMail, c.Tipo);
    }

    // ---------------------------------------------------------------- la regola, da sola
    [Theory]
    [InlineData("email 2026", 2026)]
    [InlineData("2026", 2026)]
    [InlineData("le mail 2025 di enel", 2025)]
    [InlineData("Bolletta 1998.", 1998)]
    [InlineData("posta (2024)", 2024)]
    [InlineData("mail 1990", 1990)]
    public void AnnoDaSolo_LoRiconosce(string frase, int anno)
    {
        var p = Periodo.AnnoDaSolo(frase, Oggi);
        Assert.NotNull(p);
        Assert.Equal(anno, p!.AnnoSolo);
        Assert.Equal(new DateTime(anno, 1, 1), p.Da);
        Assert.Equal(new DateTime(anno + 1, 1, 1), p.A);
        Assert.Equal("nel " + anno, p.Descrizione);
    }

    [Theory]
    [InlineData("email 2027")]                 // deve ancora venire
    [InlineData("email 2099")]
    [InlineData("mail 1989")]                  // troppo indietro
    [InlineData("mail 2025 2026")]             // due anni: non si sa quale
    [InlineData("fattura 20261")]              // non e' un anno
    [InlineData("codice 120265")]
    [InlineData("mail di enel")]
    [InlineData("")]
    [InlineData("bolletta 26")]
    public void AnnoDaSolo_NonLoInventa(string frase) => Assert.Null(Periodo.AnnoDaSolo(frase, Oggi));

    [Fact]
    public void AnnoDaSolo_LAnnoInCorsoVale_QuelloDopoNo()
    {
        Assert.NotNull(Periodo.AnnoDaSolo("email 2026", new DateTime(2026, 1, 1)));
        Assert.Null(Periodo.AnnoDaSolo("email 2026", new DateTime(2025, 12, 31, 23, 59, 0)));
        // i periodi di sempre restano di Trova (che si chiede prima): qui dentro l'anno da solo non li tocca
        Assert.Null(Periodo.Trova("email 2026", Oggi));
        Assert.Null(Periodo.Trova("dicembre 2025", Oggi)!.AnnoSolo);
        Assert.Null(Periodo.Trova("nel 2025", Oggi)!.AnnoSolo);
    }
}
