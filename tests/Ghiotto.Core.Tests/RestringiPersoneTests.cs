using System.Text;
using Ghiotto.Core;
using Microsoft.Data.Sqlite;
using MimeKit;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>Detto dall'utente il 23 dicembre: "quando dico cercami mail luglio 2025 e me le elenca, poi dice se vuoi che
/// restringa il campo dimmi mittente o destinatario e scrivo ebay mi richiede la stessa cosa. Non dovrebbe chiedermi ebay è il
/// mittente o il destinatario se non l'ho già specificato io? E poi dovrebbe dire se vuoi che restringa il campo ulteriormente
/// dimmi anche il destinatario o mittente a seconda della scelta precedente". Qui con la posta vera (un file di Thunderbird).</summary>
public class RestringiPersoneTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "ghiotto-chi-" + Guid.NewGuid().ToString("N"));
    readonly Posta posta; readonly Archivio arch; readonly Impostazioni imp; readonly string profilo;
    static readonly DateTime Oggi = new(2026, 12, 23, 19, 30, 0);
    static readonly (string Nome, string Indirizzo) Papa = ("Papà", "papa@esempio.it");

    public RestringiPersoneTests()
    {
        Directory.CreateDirectory(dir);
        var m = new List<MimeMessage>();
        DateTime Luglio(int g) => new(2025, 7, g, 9, 0, 0);
        // luglio 2025: cinque mail DA eBay, due mandate dal papa' A eBay, tre bollette, una ricevuta (PayPal solo nell'indirizzo),
        // una di Mario che di eBay parla soltanto, una del papa' a Mario con Luigi in copia
        for (int i = 1; i <= 5; i++) m.Add(Msg($"e{i}@x", ("eBay", "ebay@ebay.it"), Papa, "Il tuo ordine numero " + i + (i == 3 ? " è partito" : ""), "Grazie per l'acquisto", Luglio(i)));
        m.Add(Msg("p1@x", Papa, ("Assistenza eBay", "assistenza@ebay.it"), "Richiesta di rimborso", "Vorrei un rimborso", Luglio(8)));
        m.Add(Msg("p2@x", Papa, ("Assistenza eBay", "assistenza@ebay.it"), "Reclamo", "Il pacco non arriva", Luglio(9)));
        for (int i = 1; i <= 3; i++) m.Add(Msg($"b{i}@x", ("Enel Energia", "bollette@enel.it"), Papa, "Bolletta di luglio " + i, "Importo da pagare", Luglio(10 + i)));
        m.Add(Msg("y1@x", ("Servizio clienti", "noreply@paypal.it"), Papa, "Ricevuta", "Hai pagato", Luglio(15)));
        m.Add(Msg("m1@x", ("Mario Rossi", "mario.rossi@esempio.it"), Papa, "Asta su ebay finita", "Hai visto?", Luglio(16)));
        m.Add(Msg("m2@x", Papa, ("Mario Rossi", "mario.rossi@esempio.it"), "Foto delle vacanze", "Eccole", Luglio(17), ("Luigi Bianchi", "luigi@esempio.it")));
        // fuori da luglio 2025
        for (int i = 1; i <= 2; i++) m.Add(Msg($"f{i}@x", ("eBay", "ebay@ebay.it"), Papa, "Offerte di agosto " + i, "Sconti", new DateTime(2025, 8, i, 9, 0, 0)));
        for (int i = 1; i <= 3; i++) m.Add(Msg($"g{i}@x", ("eBay", "ebay@ebay.it"), Papa, "Novità " + i, "Novità", new DateTime(2026, 3, i, 9, 0, 0)));
        profilo = Path.Combine(dir, "Profiles", "abcd.default-release");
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
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(dir, true); } catch { }
    }

    static MimeMessage Msg(string id, (string Nome, string Indirizzo) da, (string Nome, string Indirizzo) a, string oggetto, string testo, DateTime data,
                           (string Nome, string Indirizzo)? copia = null)
    {
        var m = new MimeMessage();
        m.From.Add(new MailboxAddress(da.Nome, da.Indirizzo));
        m.To.Add(new MailboxAddress(a.Nome, a.Indirizzo));
        if (copia is { } c) m.Cc.Add(new MailboxAddress(c.Nome, c.Indirizzo));
        m.Subject = oggetto; m.MessageId = id; m.Date = new DateTimeOffset(data);
        m.Body = new TextPart("plain") { Text = testo };
        return m;
    }

    Cervello Nuovo(string tasto = "", bool scritto = true, ICercaMail? conPosta = null) =>
        new(arch, imp, conPosta ?? posta, () => Oggi) { Caso = _ => 0, ConNome = true, Chiamato = true, FiltroCerca = tasto, Scritto = scritto };

    /// <summary>La conversazione: ogni frase e la sua risposta (l'ultima e' quella che conta).</summary>
    static Risposta Dice(Cervello c, params string[] frasi)
    {
        Risposta? r = null;
        foreach (var f in frasi) r = c.Ascolta(f, true);
        Assert.NotNull(r);
        return r!;
    }

    const string Prima = "Se vuoi che restringa il campo dimmi mittente o destinatario.";
    const string AncheDestinatario = "Se vuoi che restringa il campo ulteriormente dimmi anche il destinatario.";
    const string AncheMittente = "Se vuoi che restringa il campo ulteriormente dimmi anche il mittente.";
    const string AncheTuttiEDue = "Se vuoi che restringa il campo ulteriormente dimmi anche mittente o destinatario.";

    static string Fine(Risposta r) => r.Testo[(r.Testo.IndexOf(". Se vuoi", StringComparison.Ordinal) is var i && i >= 0 ? i + 2 : 0)..];

    // ---------------------------------------------------------------- il caso dell'utente, parola per parola
    [Theory]
    [InlineData("")]
    [InlineData("email")]
    public void LuglioPoiEbay_ChiedeSeMittenteODestinatario_EPoiDiceUlteriormente(string tasto)
    {
        var c = Nuovo(tasto);
        var r = Dice(c, "cercami mail luglio 2025");
        Assert.Equal(13, r.Mail!.Count);
        Assert.EndsWith(Prima, r.Testo);
        r = Dice(c, "ebay");
        Assert.Equal("Ebay è il mittente o il destinatario?", r.Testo);
        Assert.Null(r.Mail);                                  // l'elenco di prima resta li' mentre chiede
        Assert.True(c.AspettaParole);
        r = Dice(c, "mittente");
        Assert.Equal(5, r.Mail!.Count);
        Assert.All(r.Mail, m => Assert.Equal("eBay", m.Mittente));
        Assert.StartsWith("Ne restano 5 a luglio 2025, le vedi qui accanto.", r.Testo);
        Assert.EndsWith(AncheDestinatario, r.Testo);
        Assert.DoesNotContain(Prima, r.Testo);
    }

    [Theory]
    [InlineData("")]
    [InlineData("email")]
    public void SeEIlDestinatario_RestanoQuelleMandateALui_EPoiChiedeIlMittente(string tasto)
    {
        var c = Nuovo(tasto);
        var r = Dice(c, "cercami mail luglio 2025", "ebay", "destinatario");
        Assert.Equal(2, r.Mail!.Count);
        Assert.All(r.Mail, m => Assert.Equal("Papà", m.Mittente));
        Assert.EndsWith(AncheMittente, r.Testo);
    }

    /// <summary>Tutti i modi di dire quale dei due, anche a parole sue.</summary>
    [Theory]
    [InlineData("mittente", 5)]
    [InlineData("il mittente", 5)]
    [InlineData("è il mittente", 5)]
    [InlineData("Mittente.", 5)]
    [InlineData("direi il mittente", 5)]
    [InlineData("me l'ha mandata lui", 5)]
    [InlineData("me le ha mandate ebay", 5)]
    [InlineData("mi ha scritto lui", 5)]
    [InlineData("le manda lui", 5)]
    [InlineData("da ebay", 5)]
    [InlineData("il primo", 5)]
    [InlineData("destinatario", 2)]
    [InlineData("il destinatario", 2)]
    [InlineData("è il destinatario", 2)]
    [InlineData("l'ho mandata io", 2)]
    [InlineData("gliel'ho scritta io", 2)]
    [InlineData("le ho mandate io", 2)]
    [InlineData("a ebay", 2)]
    [InlineData("il secondo", 2)]
    [InlineData("io", 2)]
    public void LaRispostaAllaDomanda_InTantiModi(string risposta, int quante)
    {
        foreach (var tasto in new[] { "", "email" })
        {
            var r = Dice(Nuovo(tasto), "cercami mail luglio 2025", "ebay", risposta);
            Assert.True(r.Mail?.Count == quante, $"«{risposta}» tasto «{tasto}»: {r.Mail?.Count} | {r.Testo}");
            Assert.EndsWith(quante == 5 ? AncheDestinatario : AncheMittente, r.Testo);
        }
    }

    /// <summary>Non lo sa, o tutti e due: il nome si cerca dappertutto (chi manda, chi riceve, oggetto e testo), come prima.</summary>
    [Theory]
    [InlineData("non lo so")]
    [InlineData("boh")]
    [InlineData("tutti e due")]
    [InlineData("entrambi")]
    [InlineData("non mi ricordo")]
    [InlineData("è uguale")]
    [InlineData("nessuno dei due")]
    public void NonLoSa_OTuttiEDue_IlNomeSiCercaDappertutto(string risposta)
    {
        var r = Dice(Nuovo(), "cercami mail luglio 2025", "ebay", risposta);
        Assert.Equal(8, r.Mail!.Count);                       // cinque da eBay, due a eBay, una che ne parla nell'oggetto
        Assert.EndsWith(AncheTuttiEDue, r.Testo);
    }

    [Theory]
    [InlineData("no")]
    [InlineData("niente")]
    [InlineData("lascia stare")]
    public void No_LasciaStare(string risposta)
    {
        var c = Nuovo();
        var r = Dice(c, "cercami mail luglio 2025", "ebay", risposta);
        Assert.Equal("Va bene. Ti serve altro?", r.Testo);
        Assert.False(c.AspettaParole);
    }

    // ---------------------------------------------------------------- se lo dice gia' lui, non si chiede
    [Theory]
    [InlineData("da ebay", 5, AncheDestinatario)]
    [InlineData("mandate da ebay", 5, AncheDestinatario)]
    [InlineData("quelle che mi ha mandato ebay", 5, AncheDestinatario)]
    [InlineData("il mittente è ebay", 5, AncheDestinatario)]
    [InlineData("mittente ebay", 5, AncheDestinatario)]
    [InlineData("ebay è il mittente", 5, AncheDestinatario)]
    [InlineData("mittente enel", 3, AncheDestinatario)]
    [InlineData("di ebay", 5, AncheDestinatario)]                   // una mail "di" qualcuno e' quella che ha mandato lui
    [InlineData("quelle di ebay", 5, AncheDestinatario)]
    [InlineData("le mail di ebay", 5, AncheDestinatario)]
    [InlineData("dell'enel", 3, AncheDestinatario)]
    [InlineData("a ebay", 2, AncheMittente)]
    [InlineData("mandate a ebay", 2, AncheMittente)]
    [InlineData("quelle che ho mandato a ebay", 2, AncheMittente)]
    [InlineData("il destinatario è ebay", 2, AncheMittente)]
    [InlineData("destinatario ebay", 2, AncheMittente)]
    [InlineData("ebay è il destinatario", 2, AncheMittente)]
    public void SeDiceGiaChiManda_OAChi_NonChiedeNiente(string risposta, int quante, string fine)
    {
        foreach (var tasto in new[] { "", "email" })
        {
            var r = Dice(Nuovo(tasto), "cercami mail luglio 2025", risposta);
            Assert.True(r.Mail?.Count == quante, $"«{risposta}» tasto «{tasto}»: {r.Mail?.Count} | {r.Testo}");
            Assert.EndsWith(fine, r.Testo);
        }
    }

    [Fact]
    public void DiQualcunoCheNonMandaMai_LoChiede()
    {
        // Luigi in quelle mail c'e' solo in copia: "di luigi" non puo' voler dire "mandate da lui", quindi si chiede
        var r = Dice(Nuovo(), "cercami mail luglio 2025", "di luigi");
        Assert.Equal("Luigi è il mittente o il destinatario?", r.Testo);
    }

    [Fact]
    public void TuttiEDueInsieme_DaMarioALuigi()
    {
        var r = Dice(Nuovo(), "cercami mail luglio 2025", "mandate dal papà a mario");
        Assert.Single(r.Mail!);
        Assert.Equal("Foto delle vacanze", r.Mail![0].Oggetto);
        Assert.StartsWith("Ecco, ne resta una sola", r.Testo);
    }

    /// <summary>"Mittente" e basta: dice quale dei due, non chi. Si chiede il nome.</summary>
    [Theory]
    [InlineData("mittente", "Chi è il mittente?", "ebay", 5, AncheDestinatario)]
    [InlineData("il mittente", "Chi è il mittente?", "enel", 3, AncheDestinatario)]
    [InlineData("destinatario", "Chi è il destinatario?", "ebay", 2, AncheMittente)]
    [InlineData("il destinatario", "Chi è il destinatario?", "assistenza", 2, AncheMittente)]
    public void SoloMittenteOSoloDestinatario_ChiedeChiE(string risposta, string domanda, string nome, int quante, string fine)
    {
        var c = Nuovo();
        var r = Dice(c, "cercami mail luglio 2025", risposta);
        Assert.Equal(domanda, r.Testo);
        r = Dice(c, nome);
        Assert.Equal(quante, r.Mail!.Count);
        Assert.EndsWith(fine, r.Testo);
    }

    // ---------------------------------------------------------------- uno l'ha detto: il nome dopo e' l'altro
    [Fact]
    public void DopoIlMittente_IlNomeCheDiceEIlDestinatario_SenzaChiedere()
    {
        var c = Nuovo();
        var r = Dice(c, "cercami mail luglio 2025", "ebay", "mittente", "papà");
        Assert.Equal(5, r.Mail!.Count);
        // ha detto il periodo, chi manda e a chi: non c'e' altro da chiedere
        Assert.Equal("Ne restano 5 a luglio 2025, le vedi qui accanto. La più recente è di sabato 5 luglio 2025. Ti serve altro?", r.Testo);
        Assert.False(c.AspettaParole);
    }

    [Fact]
    public void DopoIlDestinatario_IlNomeCheDiceEIlMittente_SenzaChiedere()
    {
        var c = Nuovo();
        var r = Dice(c, "cercami mail luglio 2025", "mario", "destinatario");
        Assert.Single(r.Mail!);
        c = Nuovo();
        r = Dice(c, "cercami mail luglio 2025", "ebay", "destinatario", "papà");
        Assert.Equal(2, r.Mail!.Count);
        Assert.EndsWith("Ti serve altro?", r.Testo);
        Assert.DoesNotContain("restringa", r.Testo);
    }

    [Fact]
    public void DopoIlMittente_UnaParolaCheNonEUnaPersona_RestringeConLaParola()
    {
        var r = Dice(Nuovo(), "cercami mail luglio 2025", "ebay", "mittente", "partito");
        Assert.Single(r.Mail!);
        Assert.Equal("Il tuo ordine numero 3 è partito", r.Mail![0].Oggetto);
    }

    // ---------------------------------------------------------------- quando NON si chiede
    [Theory]
    [InlineData("bolletta", 3)]            // una parola dell'oggetto: non e' nessuno
    [InlineData("ordine", 5)]
    [InlineData("con la parola ebay", 8)]  // lo dice lui che e' una parola
    [InlineData("c'è scritto ebay", 8)]
    [InlineData("parla di ebay", 8)]
    public void UnaParolaCheNonEUnaPersona_SiCercaComePrima_MaDiceUlteriormente(string risposta, int quante)
    {
        foreach (var tasto in new[] { "", "email" })
        {
            var r = Dice(Nuovo(tasto), "cercami mail luglio 2025", risposta);
            Assert.True(r.Mail?.Count == quante, $"«{risposta}» tasto «{tasto}»: {r.Mail?.Count} | {r.Testo}");
            Assert.EndsWith(AncheTuttiEDue, r.Testo);
            Assert.DoesNotContain("è il mittente o il destinatario", r.Testo);
        }
    }

    [Fact]
    public void UnaSolaRimasta_NonChiedeAltro()
    {
        var r = Dice(Nuovo(), "cercami mail luglio 2025", "rimborso");
        Assert.Single(r.Mail!);
        Assert.StartsWith("Ecco, ne resta una sola", r.Testo);
    }

    [Fact]
    public void NienteConQuelNome_LoDice_EIlCampoRestaComEra()
    {
        var c = Nuovo();
        var r = Dice(c, "cercami mail luglio 2025", "mittente zzzqqq");
        Assert.Equal("Con anche \"zzzqqq\" come mittente a luglio 2025 non trovo niente. Prova con un altro nome, o dimmi \"no\".", r.Testo);
        r = Dice(c, "mittente enel");
        Assert.Equal(3, r.Mail!.Count);
        r = Dice(Nuovo(), "cercami mail luglio 2025", "zzzqqq");
        Assert.Equal("Con anche \"zzzqqq\" a luglio 2025 non trovo niente. Prova con un'altra parola, o dimmi \"no\".", r.Testo);
    }

    // ---------------------------------------------------------------- nomi veri della posta
    [Fact]
    public void IlNomeCheSta_SoloNellIndirizzo_EUnaPersona()
    {
        var c = Nuovo();
        var r = Dice(c, "cercami mail luglio 2025", "paypal");
        Assert.Equal("Paypal è il mittente o il destinatario?", r.Testo);
        r = Dice(c, "mittente");
        Assert.Single(r.Mail!);
        Assert.Equal("Ricevuta", r.Mail![0].Oggetto);
    }

    [Fact]
    public void IlNomeScrittoMale_SiCorreggeConQuelloVero()
    {
        var c = Nuovo();
        var r = Dice(c, "cercami mail luglio 2025", "ebai");
        Assert.Equal("Ebay è il mittente o il destinatario?", r.Testo);
        r = Dice(c, "il mittente");
        Assert.Equal(5, r.Mail!.Count);
    }

    [Fact]
    public void ChiStaInCopia_EUnDestinatario()
    {
        var c = Nuovo();
        var r = Dice(c, "cercami mail luglio 2025", "luigi");
        Assert.Equal("Luigi è il mittente o il destinatario?", r.Testo);
        r = Dice(c, "destinatario");
        Assert.Single(r.Mail!);
        Assert.Equal("Foto delle vacanze", r.Mail![0].Oggetto);
        // come mittente non c'e'
        r = Dice(Nuovo(), "cercami mail luglio 2025", "luigi", "mittente");
        Assert.StartsWith("Con anche \"luigi\" come mittente a luglio 2025 non trovo niente.", r.Testo);
    }

    // ---------------------------------------------------------------- senza il periodo all'inizio
    [Fact]
    public void SenzaPeriodo_LaPrimaVoltaChiedeTutto_DopoLaData_SoloMittenteODestinatario()
    {
        var c = Nuovo();
        var r = Dice(c, "cercami le mail di ebay");
        Assert.EndsWith("Se vuoi che restringa il campo dimmi mittente, destinatario o data indicativa.", r.Testo);
        r = Dice(c, "luglio 2025");
        Assert.StartsWith("Ho trovato 6 email a luglio 2025", r.Testo);      // (cinque da eBay, piu' quella che ne parla nell'oggetto)
        Assert.EndsWith(AncheTuttiEDue, r.Testo);
        r = Dice(c, "mittente");
        Assert.Equal("Chi è il mittente?", r.Testo);
        r = Dice(c, "ebay");
        Assert.Equal(5, r.Mail!.Count);
        Assert.EndsWith(AncheDestinatario, r.Testo);
    }

    [Fact]
    public void SenzaPeriodo_DopoIlMittente_ChiedeAncheDestinatarioOData()
    {
        var c = Nuovo();
        var r = Dice(c, "cercami le mail di ebay", "ebay", "mittente");
        Assert.Equal(10, r.Mail!.Count);
        Assert.EndsWith("Se vuoi che restringa il campo ulteriormente dimmi anche destinatario o data indicativa.", r.Testo);
        r = Dice(c, "luglio 2025");
        Assert.Equal(5, r.Mail!.Count);
        Assert.EndsWith(AncheDestinatario, r.Testo);
    }

    // ---------------------------------------------------------------- a voce e scritto, dentro la conversazione vera
    static Simulatore ConLuglio()
    {
        var s = new Simulatore { Adesso = Oggi };
        for (int i = 1; i <= 5; i++) s.Posta.Aggiungi(new DateTime(2025, 7, i, 9, 0, 0), "eBay", "Il tuo ordine numero " + i, "papa");
        s.Posta.Aggiungi(new DateTime(2025, 7, 8, 9, 0, 0), "Papa", "Richiesta di rimborso", "assistenza ebay");
        s.Posta.Aggiungi(new DateTime(2025, 7, 9, 9, 0, 0), "Papa", "Reclamo", "assistenza ebay");
        for (int i = 1; i <= 3; i++) s.Posta.Aggiungi(new DateTime(2025, 7, 10 + i, 9, 0, 0), "Enel Energia", "Bolletta di luglio " + i, "papa");
        return s;
    }

    [Theory]
    [InlineData("")]
    [InlineData("email")]
    public void ScrittoNellaBarra_ComeLHaScrittoLUtente(string tasto)
    {
        var s = ConLuglio();
        s.Cervello.FiltroCerca = tasto;
        s.Scrive("cercami mail luglio 2025");
        Assert.EndsWith(Prima, s.UltimaRisposta);
        s.Scrive("ebay");
        Assert.Equal("Ebay è il mittente o il destinatario?", s.UltimaRisposta);
        s.Scrive("mittente");
        Assert.StartsWith("Ne restano 5 a luglio 2025", s.UltimaRisposta);
        Assert.EndsWith(AncheDestinatario, s.UltimaRisposta);
        Assert.Equal(5, s.Azioni.Last().Mail!.Count);
    }

    [Fact]
    public void AVoce_SenzaRidireIlNome_LaRispostaVale()
    {
        var s = ConLuglio();
        s.Dice("Ehi Ghiotto, cercami le mail di luglio 2025");
        Assert.EndsWith(Prima, s.UltimaRisposta);
        s.Passano(8).Dice("ebay", wake: false);
        Assert.Equal("Ebay è il mittente o il destinatario?", s.UltimaRisposta);
        s.Passano(6).Dice("il destinatario", wake: false);
        Assert.StartsWith("Ne restano 2 a luglio 2025", s.UltimaRisposta);
        Assert.EndsWith(AncheMittente, s.UltimaRisposta);
    }

    [Fact]
    public void AVoce_UnaFraseCheNonRisponde_SenzaNome_LaDomandaRestaAperta()
    {
        var s = ConLuglio();
        s.Dice("Ehi Ghiotto, cercami le mail di luglio 2025");
        s.Passano(8).Dice("ebay", wake: false);
        Assert.Equal("Ebay è il mittente o il destinatario?", s.UltimaRisposta);
        int dette = s.Azioni.Count;
        s.Passano(6).Dice("stasera in televisione danno la partita", wake: false);
        Assert.True(s.Cervello.AspettaParole);
        s.Passano(6).Dice("mittente", wake: false);
        Assert.StartsWith("Ne restano 5 a luglio 2025", s.UltimaRisposta);
    }

    // ---------------------------------------------------------------- l'indice di prima (senza chi manda e a chi)
    [Fact]
    public void LIndiceFattoPrima_NonSiRifa_ChiMandaEAChiSiLeggonoDalFile()
    {
        posta.Dispose();
        SqliteConnection.ClearAllPools();
        var indice = Path.Combine(dir, "indice.db");
        // com'era l'indice della versione di prima: senza le due colonne
        using (var db = new SqliteConnection($"Data Source={indice}"))
        {
            db.Open();
            using var c0 = db.CreateCommand(); c0.CommandText = "ALTER TABLE messaggi DROP COLUMN da; ALTER TABLE messaggi DROP COLUMN a;"; c0.ExecuteNonQuery();
        }
        SqliteConnection.ClearAllPools();
        using var vecchia = new Posta(indice, Path.Combine(dir, "allegati"), () => Oggi);
        Assert.Equal(18, vecchia.Quanti());                    // le mail ci sono ancora tutte: l'indice non e' ripartito da capo
        // subito, senza aspettare niente: chi manda e a chi si leggono dal file al momento
        var cv = Nuovo(conPosta: vecchia);
        var r = Dice(cv, "cercami mail luglio 2025", "ebay");
        Assert.Equal("Ebay è il mittente o il destinatario?", r.Testo);
        r = Dice(cv, "destinatario");
        Assert.Equal(2, r.Mail!.Count);
        Assert.Equal(5, vecchia.CercaPersone("", "ebay", null, 100, new DateTime(2025, 7, 1), new DateTime(2025, 8, 1)).Count);
        Assert.Equal(10, vecchia.CercaPersone("", "ebay", null, 100).Count);
        Assert.Equal(15, vecchia.CercaPersone("", null, "papà", 100).Count);
        // e al giro dopo dell'indice si riempiono tutte (nessuna mail nuova: zero aggiunte)
        Assert.Equal(0, vecchia.Indicizza(profilo));
        using (var db = new SqliteConnection($"Data Source={indice}"))
        {
            db.Open();
            using var c1 = db.CreateCommand(); c1.CommandText = "SELECT COUNT(*) FROM messaggi WHERE da IS NULL OR a IS NULL";
            Assert.Equal(0L, (long)c1.ExecuteScalar()!);
            using var c2 = db.CreateCommand(); c2.CommandText = "SELECT COUNT(*) FROM messaggi WHERE da LIKE '%ebay@ebay.it%'";
            Assert.Equal(10L, (long)c2.ExecuteScalar()!);
            using var c3 = db.CreateCommand(); c3.CommandText = "SELECT COUNT(*) FROM messaggi WHERE a LIKE '%luigi@esempio.it%'";
            Assert.Equal(1L, (long)c3.ExecuteScalar()!);
        }
        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public void CercaPersone_ChiManda_AChi_ETuttiEDue()
    {
        DateTime da = new(2025, 7, 1), a = new(2025, 8, 1);
        Assert.Equal(5, posta.CercaPersone("", "ebay", null, 100, da, a).Count);
        Assert.Equal(2, posta.CercaPersone("", null, "ebay", 100, da, a).Count);
        Assert.Equal(2, posta.CercaPersone("", "papà", "ebay", 100, da, a).Count);
        Assert.Empty(posta.CercaPersone("", "ebay", "ebay", 100, da, a));
        Assert.Equal(3, posta.CercaPersone("", "enel energia", null, 100, da, a).Count);
        Assert.Single(posta.CercaPersone("", "paypal", null, 100, da, a));          // solo nell'indirizzo
        Assert.Single(posta.CercaPersone("", "mario rossi", null, 100, da, a));
        Assert.Single(posta.CercaPersone("", null, "mario", 100, da, a));
        Assert.Single(posta.CercaPersone("", null, "luigi bianchi", 100, da, a));   // in copia
        Assert.Empty(posta.CercaPersone("", "asta", null, 100, da, a));             // una parola dell'oggetto non e' una persona
        Assert.Single(posta.CercaPersone("rimborso", null, "ebay", 100, da, a));    // con una parola in piu'
        Assert.Equal(10, posta.CercaPersone("", "ebay", null, 100).Count);          // senza periodo: tutte
        // l'inizio del nome basta, un nome diverso no
        Assert.Equal(5, posta.CercaPersone("", "eba", null, 100, da, a).Count);
        Assert.Empty(posta.CercaPersone("", "maria", null, 100, da, a));
        // le piu' recenti prima
        var l = posta.CercaPersone("", "ebay", null, 100);
        Assert.Equal(l.OrderByDescending(m => m.Data).Select(m => m.Oggetto), l.Select(m => m.Oggetto));
    }

    // ---------------------------------------------------------------- una posta che non distingue: tutto come prima
    sealed class SenzaRuoli(Posta p) : ICercaMail
    {
        public IReadOnlyList<MailTrovata> Cerca(string d, int max = 5, DateTime? da = null, DateTime? a = null) => p.Cerca(d, max, da, a);
        public IReadOnlyList<MailTrovata> CercaTutte(string d, int max = 40, DateTime? da = null, DateTime? a = null) => p.CercaTutte(d, max, da, a);
        public string Correggi(string d) => p.Correggi(d);
    }

    [Fact]
    public void UnaPostaCheNonDistingue_NonChiede_RestringeConLaParola()
    {
        var c = Nuovo(conPosta: new SenzaRuoli(posta));
        var r = Dice(c, "cercami mail luglio 2025", "ebay");
        Assert.Equal(8, r.Mail!.Count);
        Assert.EndsWith(AncheTuttiEDue, r.Testo);
        r = Dice(Nuovo(conPosta: new SenzaRuoli(posta)), "cercami mail luglio 2025", "mandate da ebay");
        Assert.Equal(8, r.Mail!.Count);
    }

    // ---------------------------------------------------------------- le regole, da sole
    [Theory]
    [InlineData("ebay", "", "", "ebay")]
    [InlineData("da ebay", "ebay", "", "")]
    [InlineData("mandata da mario rossi", "mario rossi", "", "")]
    [InlineData("a luigi", "", "luigi", "")]
    [InlineData("da mario a luigi", "mario", "luigi", "")]
    [InlineData("mittente ebay", "ebay", "", "")]
    [InlineData("il mittente e ebay", "ebay", "", "")]
    [InlineData("ebay e il mittente", "ebay", "", "")]
    [InlineData("ebay e il destinatario", "", "ebay", "")]
    [InlineData("destinatario mario mittente luigi", "luigi", "mario", "")]
    [InlineData("me l ha mandata luigi", "luigi", "", "")]
    [InlineData("quelle di enel", "", "", "enel")]
    [InlineData("dall inps", "inps", "", "")]
    [InlineData("al comune", "", "comune", "")]
    [InlineData("bolletta da enel", "enel", "", "bolletta")]
    public void RuoliDetti(string frase, string da, string a, string sciolte) =>
        Assert.Equal((da, a, sciolte), Cervello.RuoliDetti(frase));

    [Theory]
    [InlineData("mittente", "da")]
    [InlineData("il mittente", "da")]
    [InlineData("destinatario", "a")]
    [InlineData("la destinataria", "a")]
    [InlineData("non lo so", "parola")]
    [InlineData("tutti e due", "parola")]
    [InlineData("no", "no")]
    [InlineData("il mittente o il destinatario", null)]        // la domanda ripetuta non e' una risposta
    [InlineData("paypal", null)]
    [InlineData("domani ho il dentista", null)]
    public void RuoloDetto(string frase, string? ruolo) => Assert.Equal(ruolo, Cervello.RuoloDetto(frase));
}
