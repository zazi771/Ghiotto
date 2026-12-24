using Ghiotto.Core;
using MimeKit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// Decisione 17, "le mail di Natale": i nomi delle feste che sono anche parole qualunque (quelle che Periodo conosce: Natale,
/// Pasqua, Ferragosto) si cercano in TUTTI E DUE i modi: le mail arrivate in quei giorni piu' le mail che hanno la parola
/// ("Foto di Natale" arrivata a giugno), senza doppioni, la piu' recente in alto. I mesi, le stagioni e i periodi come
/// "la settimana scorsa" restano soltanto periodi. La frase finale delle ricerche nella posta resta quella di sempre.
/// Oggi e' domenica 10 gennaio 2027: il Natale appena passato va dal 15 dicembre al 6 gennaio.
/// </summary>
public class MailDiNataleTests : IDisposable
{
    static readonly DateTime Gennaio = new(2027, 1, 10, 10, 0, 0);
    const string Restringi = "Se vuoi che restringa il campo dimmi mittente o destinatario.";
    const string CinqueDiNatale = "24/12/26 Zia Maria: Buone feste a tutti | 20/12/26 Luigi Bianchi: Auguri di Natale | 01/12/26 Cugina Carla: Auguri di Natale a tutti"
                                  + " | 05/11/26 Negozio Rossi: Offerte di Natale | 30/06/26 Anna Verdi: Foto di Natale";

    readonly string dir = Path.Combine(Path.GetTempPath(), "ghiotto_natale_" + Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(dir, true); } catch { } }

    static Simulatore ConPosta(bool vero = false)
    {
        var s = new Simulatore(Gennaio);
        if (!vero) s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        s.Posta.Aggiungi(new DateTime(2026, 12, 24, 18, 0, 0), "Zia Maria", "Buone feste a tutti");               // a Natale, senza la parola
        s.Posta.Aggiungi(new DateTime(2026, 12, 20, 9, 0, 0), "Luigi Bianchi", "Auguri di Natale");                // a Natale E con la parola
        s.Posta.Aggiungi(new DateTime(2026, 12, 1, 9, 0, 0), "Cugina Carla", "Auguri di Natale a tutti");           // prima di Natale, con la parola
        s.Posta.Aggiungi(new DateTime(2026, 11, 5, 9, 0, 0), "Negozio Rossi", "Offerte di Natale");                 // a novembre, con la parola
        s.Posta.Aggiungi(new DateTime(2026, 6, 30, 9, 0, 0), "Anna Verdi", "Foto di Natale");                       // a giugno, con la parola
        s.Posta.Aggiungi(new DateTime(2026, 4, 2, 9, 0, 0), "Banca", "Estratto conto di marzo");                    // a Pasqua, senza la parola
        s.Posta.Aggiungi(new DateTime(2026, 3, 20, 9, 0, 0), "Parrocchia", "Pranzo di Pasqua");                     // a Pasqua E con la parola
        s.Posta.Aggiungi(new DateTime(2026, 2, 10, 9, 0, 0), "Cugina Carla", "Auguri di Pasqua in anticipo");       // prima di Pasqua, con la parola
        s.Posta.Aggiungi(new DateTime(2026, 8, 14, 9, 0, 0), "Comune", "Avviso acqua");                             // a Ferragosto, senza la parola
        s.Posta.Aggiungi(new DateTime(2026, 7, 1, 9, 0, 0), "Pro Loco", "Grigliata di Ferragosto");                 // a luglio, con la parola
        s.Posta.Aggiungi(new DateTime(2026, 11, 20, 9, 0, 0), "Negozio Rossi", "Saldi di dicembre");                // parla di dicembre, ma e' di novembre
        s.Posta.Aggiungi(new DateTime(2026, 5, 20, 9, 0, 0), "Agenzia Viaggi", "Offerte estate");                   // parla dell'estate, ma e' di maggio
        return s;
    }

    static string Righe(Risposta r) => string.Join(" | ", (r.Mail ?? Array.Empty<MailTrovata>()).Select(m => $"{m.Data:dd/MM/yy} {m.Mittente}: {m.Oggetto}"));

    /// <summary>La lista promette "la piu' recente in alto" e non ripete nessuna mail.</summary>
    static void InOrdineESenzaDoppioni(Risposta r)
    {
        var l = r.Mail!;
        Assert.Equal(l.OrderByDescending(m => m.Data).Select(m => m.Data), l.Select(m => m.Data));
        Assert.Equal(l.Count, l.Select(m => (m.Data, m.Mittente, m.Oggetto)).Distinct().Count());
    }

    // ------------------------------------------------------------------ Natale: il periodo PIU' la parola
    [Theory]
    [InlineData("cerca le mail di natale", false)]
    [InlineData("cerca le mail di Natale", false)]
    [InlineData("le mail di natale", false)]
    [InlineData("mail di natale", false)]
    [InlineData("fammi vedere le mail di natale", false)]
    [InlineData("mostrami le email di Natale", false)]
    [InlineData("trova le email di natale", false)]
    [InlineData("cerca nella posta le mail di natale", false)]
    [InlineData("ci sono mail di natale", false)]
    [InlineData("mi sono arrivate mail a natale", false)]
    [InlineData("cerca le mail arrivate a natale", false)]
    [InlineData("mail di natale", true)]
    [InlineData("Mail di Natale", true)]
    [InlineData("cerca le mail di natale", true)]
    [InlineData("le email di natale", true)]
    [InlineData("cerca la posta di natale", false)]
    public void LeMailDiNatale_QuelleDiQueiGiorni_PiuQuelleCheNeParlano(string frase, bool scritto)
    {
        using var s = ConPosta();
        s.Manda(frase, scritto);
        var r = s.Azioni[^1];
        Assert.True(Righe(r) == CinqueDiNatale, s + "\n" + Righe(r));
        InOrdineESenzaDoppioni(r);
        Assert.Equal($"Ho trovato 5 email di Natale, le vedi qui accanto. La più recente è di giovedì 24 dicembre 2026. {Restringi}", s.UltimaRisposta);
        Assert.Contains("[lista mail: 5]", s.Registro);
    }

    /// <summary>Prima di questa decisione si trovavano solo le due arrivate tra il 15 dicembre e il 6 gennaio: adesso ci sono anche
    /// "Foto di Natale" di giugno, "Offerte di Natale" di novembre e gli auguri arrivati il primo dicembre.</summary>
    [Fact]
    public void LaMailCheNeParla_ArrivataInUnAltroPeriodo_SiTrova()
    {
        using var s = ConPosta();
        s.Scrive("mail di natale");
        var trovate = s.Azioni[^1].Mail!;
        Assert.Contains(trovate, m => m.Oggetto == "Foto di Natale" && m.Data.Month == 6);
        Assert.Contains(trovate, m => m.Oggetto == "Offerte di Natale" && m.Data.Month == 11);
        Assert.Contains(trovate, m => m.Oggetto == "Auguri di Natale a tutti" && m.Data.Day == 1);
        // quella arrivata a Natale che non ne parla c'e' ancora
        Assert.Contains(trovate, m => m.Oggetto == "Buone feste a tutti");
        // quella arrivata a Natale che ne parla c'e' una volta sola
        Assert.Single(trovate, m => m.Oggetto == "Auguri di Natale");
        // e non c'e' niente che non sia ne' di quei giorni ne' con la parola
        Assert.DoesNotContain(trovate, m => m.Mittente is "PayPal" or "Banca" or "Parrocchia" or "Comune" or "Pro Loco" or "Agenzia Viaggi");
        Assert.DoesNotContain(trovate, m => m.Oggetto == "Saldi di dicembre");
    }

    [Fact]
    public void AVoceSenzaIlNome_NonSiCerca_ColNomeSi()
    {
        using var s = ConPosta();
        s.Dice("cerca le mail di natale", wake: false);
        Assert.Empty(s.Detto);
        Assert.Empty(s.Posta.Cercate);
        s.Dice("Ghiotto, cerca le mail di natale");
        Assert.True(Righe(s.Azioni[^1]) == CinqueDiNatale, s.ToString());
    }

    [Theory]
    [InlineData("cerca le mail di natale", false)]
    [InlineData("mail di natale", true)]
    [InlineData("la posta di natale", true)]
    [InlineData("cerca la posta di natale", false)]
    [InlineData("fammi vedere le mail di natale", false)]
    public void ColClassificatoreVero_LoStesso(string frase, bool scritto)
    {
        using var s = ConPosta(vero: true);
        s.Manda(frase, scritto);
        Assert.True(Righe(s.Azioni[^1]) == CinqueDiNatale, s + "\n" + Righe(s.Azioni[^1]));
    }

    // ------------------------------------------------------------------ le altre feste che Periodo conosce
    [Theory]
    [InlineData("cerca le mail di pasqua", false)]
    [InlineData("mail di Pasqua", true)]
    [InlineData("fammi vedere le mail di pasqua", false)]
    public void LeMailDiPasqua(string frase, bool scritto)
    {
        using var s = ConPosta();
        s.Manda(frase, scritto);
        var r = s.Azioni[^1];
        Assert.True(Righe(r) == "02/04/26 Banca: Estratto conto di marzo | 20/03/26 Parrocchia: Pranzo di Pasqua | 10/02/26 Cugina Carla: Auguri di Pasqua in anticipo", s + "\n" + Righe(r));
        InOrdineESenzaDoppioni(r);
        Assert.Equal($"Ho trovato 3 email di Pasqua, le vedi qui accanto. La più recente è di giovedì 2 aprile 2026. {Restringi}", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("cerca le mail di ferragosto", false)]
    [InlineData("mail di ferragosto", true)]
    public void LeMailDiFerragosto(string frase, bool scritto)
    {
        using var s = ConPosta();
        s.Manda(frase, scritto);
        var r = s.Azioni[^1];
        Assert.True(Righe(r) == "14/08/26 Comune: Avviso acqua | 01/07/26 Pro Loco: Grigliata di Ferragosto", s + "\n" + Righe(r));
        Assert.Equal($"Ho trovato 2 email di Ferragosto, le vedi qui accanto. La più recente è di venerdì 14 agosto 2026. {Restringi}", s.UltimaRisposta);
    }

    // ------------------------------------------------------------------ i mesi, le stagioni e gli altri periodi restano periodi
    [Theory]
    // (a dicembre ci sono 4 mail; "Saldi di dicembre", arrivata a novembre, NON si aggiunge)
    [InlineData("cerca le mail di dicembre 2026", "24/12/26 Zia Maria: Buone feste a tutti | 20/12/26 Luigi Bianchi: Auguri di Natale | 03/12/26 PayPal: Hai inviato un pagamento | 01/12/26 Cugina Carla: Auguri di Natale a tutti")]
    [InlineData("cerca le mail del mese scorso", "24/12/26 Zia Maria: Buone feste a tutti | 20/12/26 Luigi Bianchi: Auguri di Natale | 03/12/26 PayPal: Hai inviato un pagamento | 01/12/26 Cugina Carla: Auguri di Natale a tutti")]
    [InlineData("cerca le mail di novembre 2026", "20/11/26 Negozio Rossi: Saldi di dicembre | 15/11/26 PayPal: Ricevuta Enel | 05/11/26 Negozio Rossi: Offerte di Natale")]
    // (d'estate ne sono arrivate 3; "Offerte estate", arrivata a maggio, NON si aggiunge)
    [InlineData("cerca le mail dell'estate scorsa", "14/08/26 Comune: Avviso acqua | 01/07/26 Pro Loco: Grigliata di Ferragosto | 30/06/26 Anna Verdi: Foto di Natale")]
    [InlineData("cerca le mail di marzo 2026", "20/03/26 Parrocchia: Pranzo di Pasqua")]
    public void MesiStagioniEPeriodi_SoloLeMailDiQuelPeriodo(string frase, string attese)
    {
        using var s = ConPosta();
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        var r = s.Azioni[^1];
        Assert.True(Righe(r) == attese, s + "\n" + Righe(r));
    }

    [Theory]
    [InlineData("le mail di natale", "natale")]
    [InlineData("a Natale", "natale")]
    [InlineData("mail di natale scorso", "natale")]
    [InlineData("le mail di Pasqua", "pasqua")]
    [InlineData("a ferragosto", "ferragosto")]
    [InlineData("le mail di Ferragosto scorso", "ferragosto")]
    public void LeFeste_SonoUnPeriodoEAncheUnaParola(string frase, string parola) => Assert.Equal(parola, Periodo.Trova(frase, Gennaio)?.Festa);

    [Theory]
    [InlineData("le mail di dicembre 2026")]
    [InlineData("a novembre")]
    [InlineData("il mese scorso")]
    [InlineData("la settimana scorsa")]
    [InlineData("l'anno scorso")]
    [InlineData("nel 2025")]
    [InlineData("ieri")]
    [InlineData("l'estate scorsa")]
    [InlineData("in inverno")]
    [InlineData("in primavera")]
    [InlineData("quest'autunno")]
    [InlineData("negli ultimi 10 giorni")]
    [InlineData("dal 3 al 10 marzo")]
    public void IlResto_ESoloUnPeriodo(string frase)
    {
        var p = Periodo.Trova(frase, Gennaio);
        Assert.NotNull(p);
        Assert.Null(p!.Festa);
    }

    // ------------------------------------------------------------------ con altre parole insieme alla festa
    [Theory]
    // di Luigi a Natale (una, e ne parla anche: una volta sola)
    [InlineData("cerca le mail di luigi di natale", "20/12/26 Luigi Bianchi: Auguri di Natale")]
    // "foto" e "natale": a Natale non c'e', ma quella di giugno ne parla
    [InlineData("cerca la mail con le foto di natale", "30/06/26 Anna Verdi: Foto di Natale")]
    [InlineData("cerca le mail del negozio di natale", "05/11/26 Negozio Rossi: Offerte di Natale")]
    // gli auguri: quelli arrivati a Natale e quelli di Natale arrivati prima (non quelli di Pasqua)
    [InlineData("cerca le mail di auguri di natale", "20/12/26 Luigi Bianchi: Auguri di Natale | 01/12/26 Cugina Carla: Auguri di Natale a tutti")]
    [InlineData("cerca le mail di auguri di pasqua", "10/02/26 Cugina Carla: Auguri di Pasqua in anticipo")]
    public void LaFestaConUnAltraParola_DevonoEsserciTutteEDue(string frase, string attese)
    {
        using var s = ConPosta();
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        var r = s.Azioni[^1];
        Assert.True(Righe(r) == attese, s + "\n" + Righe(r));
        InOrdineESenzaDoppioni(r);
    }

    [Theory]
    [InlineData("cerca le mail di paypal di natale", "A Natale non trovo nessuna mail su paypal. Ti serve altro?")]
    [InlineData("cerca le mail della banca di ferragosto", "A Ferragosto non trovo nessuna mail su banca. Ti serve altro?")]
    public void NeInQueiGiorniNeConLaParola_LoDiceComeSempre(string frase, string risposta)
    {
        using var s = ConPosta();
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.Equal(risposta, s.UltimaRisposta);
        Assert.True(s.Azioni[^1].Mail is not { Count: > 0 });
    }

    [Fact]
    public void SenzaNessunaMailDiNatale_LoDiceComeSempre()
    {
        using var s = new Simulatore(Gennaio);       // solo le tre mail di PayPal: ne' di quei giorni ne' con la parola
        s.Dice("Ehi Ghiotto, cerca le mail di natale", wake: true);
        Assert.Equal("A Natale non trovo nessuna mail. Ti serve altro?", s.UltimaRisposta);
    }

    [Fact]
    public void UnaSola_LaFraseDiSempre()
    {
        using var s = new Simulatore(Gennaio);
        s.Posta.Aggiungi(new DateTime(2026, 6, 30, 9, 0, 0), "Anna Verdi", "Foto di Natale");
        s.Dice("Ehi Ghiotto, cerca le mail di natale", wake: true);
        Assert.Equal("Ho trovato una mail, è di martedì 30 giugno 2026, la vedi qui accanto. Ti serve altro?", s.UltimaRisposta);
        Assert.Equal("30/06/26 Anna Verdi: Foto di Natale", Righe(s.Azioni[^1]));
    }

    // ------------------------------------------------------------------ restringere, scegliere, tasto Email
    [Fact]
    public void Restringere_LeMailDiNatale_PerMittente()
    {
        using var s = ConPosta();
        s.Dice("Ehi Ghiotto, cerca le mail di natale", wake: true);
        s.Dice("di luigi", wake: false);                                    // risponde alla domanda del restringere: senza nome
        Assert.Equal("20/12/26 Luigi Bianchi: Auguri di Natale", Righe(s.Azioni[^1]));
        Assert.Equal("Ecco, ne resta una sola, è di domenica 20 dicembre 2026: la vedi qui accanto. Ti serve altro?", s.UltimaRisposta);
    }

    [Fact]
    public void Restringere_LeMailDiNatale_ConUnaParola_RestanoQuelleDiNataleConQuellaParola()
    {
        using var s = ConPosta();
        s.Dice("Ehi Ghiotto, cerca le mail di natale", wake: true);
        s.Dice("auguri", wake: false);
        var r = s.Azioni[^1];
        Assert.True(Righe(r) == "20/12/26 Luigi Bianchi: Auguri di Natale | 01/12/26 Cugina Carla: Auguri di Natale a tutti", s + "\n" + Righe(r));
        // (dopo il primo restringere la frase cambia: deciso dall'utente il 23 dicembre)
        Assert.Equal("Ne restano 2 di Natale, le vedi qui accanto. La più recente è di domenica 20 dicembre 2026. Se vuoi che restringa il campo ulteriormente dimmi anche mittente o destinatario.", s.UltimaRisposta);
    }

    [Fact]
    public void Restringere_UnaRicercaQualunque_ANatale()
    {
        using var s = ConPosta();
        s.Dice("Ehi Ghiotto, cerca le mail di carla", wake: true);
        Assert.Equal(2, s.Azioni[^1].Mail!.Count);                          // gli auguri di Natale e quelli di Pasqua
        s.Dice("di natale", wake: false);
        Assert.Equal("01/12/26 Cugina Carla: Auguri di Natale a tutti", Righe(s.Azioni[^1]));      // arrivata prima di Natale, ma ne parla
    }

    [Theory]
    [InlineData("4", "offerte_di_natale.eml")]
    [InlineData("la quinta", "foto_di_natale.eml")]
    [InlineData("apri la 5", "foto_di_natale.eml")]
    [InlineData("il primo", "buone_feste_a_tutti.eml")]
    public void DallElencoDiNatale_SiSceglieColNumero(string scelta, string file)
    {
        using var s = ConPosta();
        s.Scrive("mail di natale");
        s.Scrive(scelta);
        var r = s.Azioni[^1];
        Assert.Equal(Azione.ApriMail, r.Azione);
        Assert.Equal(file, r.Dato);
    }

    [Theory]
    [InlineData("natale")]
    [InlineData("mail di natale")]
    public void ColTastoEmail_ScrivendoNatale_LeStesseCinque(string scritto)
    {
        using var s = ConPosta();
        var pc = new ComputerFinto(); s.Cervello.Computer = pc;
        s.Cervello.FiltroCerca = "email";
        s.Scrive(scritto);
        Assert.True(Righe(s.Azioni[^1]) == CinqueDiNatale, s + "\n" + Righe(s.Azioni[^1]));
        Assert.Empty(pc.Chiesti);
    }

    /// <summary>Senza tasti, "natale" scritto da solo resta una ricerca nel computer (le foto di Natale): la posta non c'entra.</summary>
    [Fact]
    public void SenzaTasti_NataleDaSolo_RestaUnaRicercaNelComputer()
    {
        using var s = ConPosta();
        var pc = new ComputerFinto(); s.Cervello.Computer = pc;
        s.Scrive("natale");
        Assert.True(s.Azioni[^1].File is { Count: 3 }, s.ToString());
        Assert.Null(s.Azioni[^1].Mail);
        Assert.Empty(s.Posta.Cercate);
    }

    // ------------------------------------------------------------------ tante mail
    [Fact]
    public void TanteMail_AlMassimoQuaranta_LePiuRecenti()
    {
        using var s = new Simulatore(Gennaio);
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        s.Posta.Aggiungi(new DateTime(2026, 12, 24, 18, 0, 0), "Zia Maria", "Buone feste a tutti");
        for (int i = 0; i < 60; i++) s.Posta.Aggiungi(new DateTime(2026, 11, 30, 9, 0, 0).AddDays(-i), "Negozio " + i, "Offerte di Natale numero " + i);
        s.Dice("Ehi Ghiotto, cerca le mail di natale", wake: true);
        var r = s.Azioni[^1];
        // (deciso dall'utente il 23 dicembre: l'elenco le mostra tutte, non piu' solo le 40 piu' recenti)
        Assert.Equal(61, r.Mail!.Count);
        InOrdineESenzaDoppioni(r);
        Assert.Equal("Buone feste a tutti", r.Mail[0].Oggetto);                       // la piu' recente e' quella arrivata a Natale
        Assert.Equal("Offerte di Natale numero 38", r.Mail[39].Oggetto);              // poi quelle che ne parlano, dalla piu' recente
        Assert.Equal("Offerte di Natale numero 59", r.Mail[60].Oggetto);
        Assert.StartsWith("Ho trovato 61 email di Natale", s.UltimaRisposta);
    }

    // ------------------------------------------------------------------ con la posta vera (l'indice di Thunderbird)
    static MimeMessage Msg(string id, string da, string oggetto, string testo, DateTime data)
    {
        var m = new MimeMessage();
        m.From.Add(new MailboxAddress(da, "mittente@esempio.it"));
        m.To.Add(new MailboxAddress("Papà", "papa@esempio.it"));
        m.Subject = oggetto; m.MessageId = id; m.Date = new DateTimeOffset(data);
        m.Body = new TextPart("plain") { Text = testo };
        return m;
    }

    (Posta posta, Archivio arch, Cervello cervello) PostaVera(params MimeMessage[] messaggi)
    {
        var profilo = Path.Combine(dir, "Profiles", "abcd.default-release");
        var locali = Path.Combine(profilo, "Mail", "Local Folders");
        Directory.CreateDirectory(locali);
        var inbox = Path.Combine(locali, "Inbox");
        File.WriteAllText(inbox + ".msf", "");
        using (var f = new FileStream(inbox, FileMode.Create))
        {
            var opz = FormatOptions.Default.Clone(); opz.NewLineFormat = NewLineFormat.Unix;
            foreach (var m in messaggi)
            {
                f.Write(System.Text.Encoding.ASCII.GetBytes("From - Sun Jan 10 10:00:00 2027\n"));
                m.WriteTo(opz, f);
                f.Write("\n"u8);
            }
        }
        var posta = new Posta(Path.Combine(dir, "indice.db"), Path.Combine(dir, "allegati"), () => Gennaio);
        posta.Indicizza(profilo);
        var arch = new Archivio(Path.Combine(dir, "a.db"));
        var imp = Impostazioni.Carica(Path.Combine(dir, "imp.json"));
        var cervello = new Cervello(arch, imp, posta, () => Gennaio) { Caso = _ => 0, ConNome = true, Chiamato = true };
        return (posta, arch, cervello);
    }

    [Fact]
    public void ConLaPostaVera_QuelleDiNatale_PiuQuelleCheNeParlano_AncheSoloNelTesto()
    {
        var (posta, arch, cervello) = PostaVera(
            Msg("a@x", "Zia Maria", "Buone feste a tutti", "Tanti cari saluti dalla zia", new DateTime(2026, 12, 24, 18, 0, 0)),       // a Natale, senza la parola
            Msg("b@x", "Anna Verdi", "Foto di Natale", "Ti mando le fotografie", new DateTime(2026, 6, 30, 9, 0, 0)),                  // a giugno, la parola nell'oggetto
            Msg("c@x", "Paolo Neri", "Saluti", "Ci vediamo tutti a Natale dai nonni", new DateTime(2026, 10, 10, 9, 0, 0)),            // a ottobre, la parola solo nel testo
            Msg("d@x", "Enel Energia", "Bolletta di novembre", "Importo da pagare 80 euro", new DateTime(2026, 11, 5, 9, 0, 0)),       // non c'entra
            Msg("e@x", "Banca Carige", "Estratto conto", "Saldo disponibile", new DateTime(2026, 9, 1, 9, 0, 0)));                     // non c'entra
        using (posta) using (arch)
        {
            var r = cervello.Ascolta("Ehi Ghiotto, cerca le mail di natale", false);
            Assert.True(Righe(r!) == "24/12/26 Zia Maria: Buone feste a tutti | 10/10/26 Paolo Neri: Saluti | 30/06/26 Anna Verdi: Foto di Natale", Righe(r!) + "\n" + r!.Testo);
            Assert.StartsWith("Ho trovato 3 email di Natale, le vedi qui accanto. La più recente è di giovedì 24 dicembre 2026.", r.Testo);
        }
    }

    [Fact]
    public void ConLaPostaVera_UnMese_SoloLeMailDiQuelMese()
    {
        var (posta, arch, cervello) = PostaVera(
            Msg("a@x", "Negozio Rossi", "Saldi di dicembre", "Sconti in arrivo", new DateTime(2026, 11, 20, 9, 0, 0)),                 // parla di dicembre, ma e' di novembre
            Msg("b@x", "Zia Maria", "Buone feste a tutti", "Tanti cari saluti dalla zia", new DateTime(2026, 12, 24, 18, 0, 0)),
            Msg("c@x", "Luigi Bianchi", "Auguri", "Buon anno", new DateTime(2026, 12, 30, 9, 0, 0)));
        using (posta) using (arch)
        {
            var r = cervello.Ascolta("Ehi Ghiotto, cerca le mail di dicembre 2026", false);
            Assert.True(Righe(r!) == "30/12/26 Luigi Bianchi: Auguri | 24/12/26 Zia Maria: Buone feste a tutti", Righe(r!) + "\n" + r!.Testo);
        }
    }

    // ------------------------------------------------------------------ tutte le mail trovate, non solo le 40 piu' recenti
    // (deciso dall'utente il 23 dicembre: "vorrei le elencasse tutte anche se sono migliaia")
    [Theory]
    [InlineData("trovami tutte le mail del 2022", true)]
    [InlineData("cerca le mail del 2022", true)]
    [InlineData("mail del 2022", false)]
    [InlineData("trova tutte le mail del 2022", false)]
    public void TutteLeMailDelPeriodo_AncheSeSonoTante(string frase, bool voce)
    {
        using var s = new Simulatore(Gennaio);
        for (int i = 0; i < 130; i++) s.Posta.Aggiungi(new DateTime(2022, 12, 30, 9, 0, 0).AddDays(-2 * i), "Mittente " + i, "Oggetto numero " + i);
        s.Posta.Aggiungi(new DateTime(2023, 1, 5, 9, 0, 0), "Fuori", "Dell'anno dopo");
        if (voce) s.Dice("Ehi Ghiotto, " + frase, wake: true); else s.Scrive(frase);
        var r = s.Azioni.Last(x => x.Mail != null);
        Assert.Equal(130, r.Mail!.Count);
        Assert.Equal("Oggetto numero 0", r.Mail[0].Oggetto);            // dalla piu' recente
        Assert.Equal("Oggetto numero 129", r.Mail[129].Oggetto);
        Assert.Contains("Ho trovato 130 email nel 2022, le vedi qui accanto.", string.Join(" ", s.Detto));
    }

    [Fact]
    public void ConUnaParola_TutteQuelleCheCeLHanno()
    {
        using var s = new Simulatore(Gennaio);
        for (int i = 0; i < 75; i++) s.Posta.Aggiungi(new DateTime(2026, 11, 30, 9, 0, 0).AddDays(-i), "Condominio", "Verbale assemblea " + i);
        s.Dice("Ehi Ghiotto, cerca le mail del condominio", wake: true);
        var r = s.Azioni.Last(x => x.Mail != null);
        Assert.Equal(75, r.Mail!.Count);
        Assert.StartsWith("Ho trovato 75 email", s.UltimaRisposta);
    }

    [Fact]
    public void ConLaPostaVera_TutteLeMailDelPeriodo_ETutteQuelleConLaParola()
    {
        var messaggi = new List<MimeMessage>();
        for (int i = 0; i < 120; i++)
            messaggi.Add(Msg($"m{i}@x", i % 2 == 0 ? "Condominio Via Roma" : "Enel Energia", i % 2 == 0 ? "Verbale assemblea " + i : "Bolletta " + i,
                             "Testo della mail numero " + i, new DateTime(2022, 12, 28, 9, 0, 0).AddDays(-3 * i)));
        messaggi.Add(Msg("dopo@x", "Banca", "Estratto conto", "Saldo", new DateTime(2023, 2, 1, 9, 0, 0)));
        var (posta, arch, cervello) = PostaVera(messaggi.ToArray());
        using (posta) using (arch)
        {
            // il periodo senza parole: tutte le 120 del 2022, dalla piu' recente
            var tutte = posta.Cerca("", Cervello.TutteLeMail, new DateTime(2022, 1, 1), new DateTime(2023, 1, 1));
            Assert.Equal(120, tutte.Count);
            Assert.True(tutte.Zip(tutte.Skip(1)).All(x => x.First.Data >= x.Second.Data));
            // con una parola: tutte le 60 del condominio (prima erano le 40 piu' recenti)
            Assert.Equal(60, posta.Cerca("condominio", Cervello.TutteLeMail).Count);
            Assert.Equal(40, posta.Cerca("condominio", 40).Count);
            Assert.Equal(60, posta.CercaTutte("condominio", Cervello.TutteLeMail).Count);
            Assert.Equal(60, posta.CercaOvunque("condominio", Cervello.TutteLeMail).Count);
            // e il gatto lo dice col numero vero
            var r = cervello.Ascolta("Ehi Ghiotto, cerca le mail del 2022", false);
            Assert.Equal(120, r!.Mail!.Count);
            Assert.StartsWith("Ho trovato 120 email nel 2022, le vedi qui accanto.", r.Testo);
        }
    }

    // ------------------------------------------------------------------ anche mentre si scrive col tasto Email acceso, senza Invio
    // (deciso dall'utente il 23 dicembre, dopo la prova 10: "deve andare senza invio"; prima li' restavano le prime 40)
    [Fact]
    public void MentreSiScriveColTastoEmail_TutteSenzaInvio()
    {
        using var s = new Simulatore(Gennaio);
        for (int i = 0; i < 75; i++) s.Posta.Aggiungi(new DateTime(2026, 11, 30, 9, 0, 0).AddDays(-i), "Condominio", "Verbale assemblea " + i);
        s.Posta.Aggiungi(new DateTime(2026, 12, 1, 9, 0, 0), "Banca", "Estratto conto");
        int dette = s.Detto.Count;
        var l = s.Cervello.CercaMailScritte("condominio");
        Assert.Equal(75, l.Count);
        Assert.Equal("Verbale assemblea 0", l[0].Oggetto);              // dalla piu' recente
        Assert.Equal("Verbale assemblea 74", l[74].Oggetto);
        Assert.Equal(75, s.Cervello.CercaMailScritte("verb").Count);    // anche a parola non finita
        Assert.Equal(dette, s.Detto.Count);                             // e senza dire niente: e' solo l'elenco che si aggiorna
    }

    [Fact]
    public void ConLaPostaVera_MentreSiScrive_TutteSenzaInvio_ELoStessoElencoDiInvio()
    {
        var messaggi = new List<MimeMessage>();
        for (int i = 0; i < 120; i++)
            messaggi.Add(Msg($"m{i}@x", i % 2 == 0 ? "Condominio Via Roma" : "Enel Energia", i % 2 == 0 ? "Verbale assemblea " + i : "Bolletta " + i,
                             "Testo della mail numero " + i, new DateTime(2022, 12, 28, 9, 0, 0).AddDays(-3 * i)));
        var (posta, arch, cervello) = PostaVera(messaggi.ToArray());
        using (posta) using (arch)
        {
            // a ogni lettera in piu' l'elenco e' quello intero, non le prime 40
            foreach (var scritto in new[] { "c", "co", "cond", "condominio", "Condominio via roma" })
            {
                var l = cervello.CercaMailScritte(scritto);
                Assert.True(l.Count == 60, $"«{scritto}»: {l.Count}");
                Assert.True(l.Zip(l.Skip(1)).All(x => x.First.Data >= x.Second.Data), scritto);
                Assert.All(l, m => Assert.Equal("Condominio Via Roma", m.Mittente));
            }
            Assert.Equal(120, cervello.CercaMailScritte("testo").Count);       // una parola che c'e' in tutte (dentro il testo)
            Assert.Empty(cervello.CercaMailScritte("zzzqqq"));
            // sbagliando una lettera si corregge come prima, e le trova tutte
            Assert.Equal(60, cervello.CercaMailScritte("condomino").Count);
            // con Invio (tasto Email acceso) l'elenco e' lo stesso: stesse mail, stesso ordine
            cervello.FiltroCerca = "email"; cervello.Scritto = true;
            var invio = cervello.Ascolta("condominio", true);
            Assert.Equal(cervello.CercaMailScritte("condominio").Select(m => m.Oggetto), invio!.Mail!.Select(m => m.Oggetto));
        }
    }
}
