using Ghiotto.Core;
using MimeKit;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>Nella prima ricerca le parole dell'intervallo ("fino", "dopo", "prima", "entro") non devono finire tra le parole cercate nella posta.</summary>
public class Notte2_mailfile_IntervalloNellaChiave : IDisposable
{
    static readonly DateTime Ora = new(2026, 12, 15, 10, 0, 0);
    readonly string dir = Path.Combine(Path.GetTempPath(), "ghiotto_n2mf_" + Guid.NewGuid().ToString("N"));

    public void Dispose() { try { Directory.Delete(dir, true); } catch { } }

    [Theory]
    [InlineData("fino a novembre 2026", "fino")]
    [InlineData("dopo ottobre 2026", "dopo")]
    [InlineData("prima di dicembre 2026", "prima")]
    [InlineData("entro novembre 2026", "entro")]
    public void LaChiaveMandataAllaPostaESoloPaypal(string periodo, string parola)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, cerca le mail di paypal " + periodo, wake: true);
        Assert.True(!s.Posta.Cercate[^1].Split(' ').Contains(parola), "chiave cercata: \"" + s.Posta.Cercate[^1] + "\"");
    }

    static MimeMessage Msg(string id, string da, string oggetto, DateTime data)
    {
        var m = new MimeMessage();
        m.From.Add(new MailboxAddress(da, "mittente@esempio.it"));
        m.To.Add(new MailboxAddress("Papà", "papa@esempio.it"));
        m.Subject = oggetto; m.MessageId = id; m.Date = new DateTimeOffset(data);
        m.Body = new TextPart("plain") { Text = "testo" };
        return m;
    }

    /// <summary>Con la posta VERA quella chiave ("paypal fino") faceva comparire mail che con PayPal non c'entrano.</summary>
    [Fact]
    public void ConLaPostaVera_LaChiaveSporcaNonTrovaMailDiAltri()
    {
        var profilo = Path.Combine(dir, "Profiles", "abcd.default-release");
        var locali = Path.Combine(profilo, "Mail", "Local Folders");
        Directory.CreateDirectory(locali);
        var inbox = Path.Combine(locali, "Inbox");
        File.WriteAllText(inbox + ".msf", "");
        using (var f = new FileStream(inbox, FileMode.Create))
        {
            var opz = FormatOptions.Default.Clone(); opz.NewLineFormat = NewLineFormat.Unix;
            foreach (var m in new[] { Msg("a@x", "Negozio Scarpe", "Fino al 50% di sconto", Ora.AddDays(-40)),
                                      Msg("b@x", "Banca Carige", "Estratto conto", Ora.AddDays(-45)) })
            {
                f.Write(System.Text.Encoding.ASCII.GetBytes("From - Mon Dec 14 10:00:00 2026\n"));
                m.WriteTo(opz, f);
                f.Write("\n"u8);
            }
        }
        using var posta = new Posta(Path.Combine(dir, "indice.db"), Path.Combine(dir, "allegati"), () => Ora);
        posta.Indicizza(profilo);
        using var arch = new Archivio(Path.Combine(dir, "a.db"));
        var imp = Impostazioni.Carica(Path.Combine(dir, "imp.json"));
        var cervello = new Cervello(arch, imp, posta, () => Ora) { Caso = _ => 0 };
        cervello.ConNome = true; cervello.Chiamato = true;
        var r = cervello.Ascolta("Ehi Ghiotto, cerca le mail di paypal fino a novembre 2026", false);
        // di PayPal non c'e' nessuna mail: non deve mostrare la pubblicita' delle scarpe
        Assert.True(r?.Mail is not { Count: > 0 }, "ha mostrato: " + string.Join(" | ", (r?.Mail ?? Array.Empty<MailTrovata>()).Select(m => m.Mittente + ": " + m.Oggetto)) + "\n" + r?.Testo);
    }
}

/// <summary>Ristretta la ricerca a una mail sola, la domanda del restringere e' finita.</summary>
public class Notte2_mailfile_NeRestaUna
{
    [Theory]
    [InlineData("enel")]
    [InlineData("del mese scorso")]
    public void DopoUnaSola_ChiedeSeServeAltro(string restringe)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
        s.Dice(restringe, wake: false);
        Assert.Single(s.Azioni[^1].Mail!);
        Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("enel")]
    [InlineData("del mese scorso")]
    public void DopoUnaSola_IlSiNonRiapreIlRestringere(string restringe)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
        s.Dice(restringe, wake: false);
        Assert.Single(s.Azioni[^1].Mail!);
        s.Dice("sì", wake: false);
        Assert.DoesNotContain("il periodo", s.UltimaRisposta);
    }

}

/// <summary>"sì aprila" davanti all'elenco delle mail apre la prima (come "aprila" e come "sì apri la seconda").</summary>
public class Notte2_mailfile_SiAprila
{
    [Theory]
    [InlineData("sì aprila")]
    [InlineData("sì, aprila")]
    [InlineData("ok aprila")]
    [InlineData("sì leggila")]
    public void SiAprila_ApreLaPrima(string frase)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
        s.Dice(frase, wake: false);
        Assert.True(s.Azioni.Any(a => a.Azione == Azione.ApriMail && a.Dato == "pagamento.eml"), s.ToString());
    }
}

/// <summary>"di che parla la prima?" davanti all'elenco: l'oggetto di quella mail, non una ricerca della parola "prima".</summary>
public class Notte2_mailfile_DiCheParlaLaPrima
{
    [Theory]
    [InlineData("di che parla la prima?", false)]
    [InlineData("di che parla la seconda?", false)]
    [InlineData("di cosa parla l'ultima?", false)]
    [InlineData("Ghiotto, di che parla la seconda?", true)]
    [InlineData("Ghiotto, cosa dice la prima?", true)]
    public void NonCercaLaParolaPrima(string frase, bool nome)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
        s.Dice(frase, wake: nome);
        Assert.True(s.Posta.Cercate.Count == 1, "ha cercato: " + string.Join(" | ", s.Posta.Cercate) + "\n" + s);
        Assert.DoesNotContain("non trovo niente", s.UltimaRisposta);
    }

    [Fact]
    public void DiceLOggettoDiQuellaMail()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
        s.Dice("di che parla la seconda?", wake: false);
        Assert.Contains("Ricevuta Enel", s.UltimaRisposta);
        Assert.DoesNotContain("Estratto conto", s.UltimaRisposta);
    }
}

/// <summary>Cancellare / spostare una mail: sempre "le mail posso solo cercarle", mai il calendario.</summary>
public class Notte2_mailfile_CancellaMailNonRifiutato
{
    const string Rifiuto = "Le mail posso solo cercarle";

    [Theory]
    [InlineData("Ghiotto, cancella quella di novembre")]
    [InlineData("Ghiotto, toglila")]
    [InlineData("Ghiotto, spostala nel cestino")]
    public void ConLElencoDelleMailDavanti(string frase)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
        s.Dice(frase, wake: true);
        Assert.StartsWith(Rifiuto, s.UltimaRisposta);
    }

    [Theory]
    [InlineData("Ghiotto, cancella questa")]
    [InlineData("Ghiotto, toglila")]
    public void ConUnaMailAppenaAperta(string frase)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
        s.Dice("la seconda", wake: false);
        Assert.Contains(s.Azioni, a => a.Azione == Azione.ApriMail);
        s.Dice(frase, wake: true);
        Assert.StartsWith(Rifiuto, s.UltimaRisposta);
    }

    [Theory]
    [InlineData("Ehi Ghiotto, elimina tutta la posta")]
    [InlineData("Ehi Ghiotto, cancella la posta di paypal")]
    public void DaSolo_LaPostaNonSonoGliImpegni(string frase)
    {
        using var s = new Simulatore();
        s.Dice(frase, wake: true);
        Assert.StartsWith(Rifiuto, s.UltimaRisposta);
    }

    /// <summary>Senza mail davanti "toglila" / "cancella quella di novembre" restano cose del calendario.</summary>
    [Fact]
    public void SenzaMailDavanti_RestaIlCalendario()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = new DateTime(2026, 12, 16, 10, 0, 0) });
        s.Dice("Ghiotto, cancella il dentista", wake: true);
        Assert.DoesNotContain(Rifiuto, s.UltimaRisposta);
    }
}

/// <summary>"la più vecchia" davanti all'elenco dei file non deve far ingrandire il gatto.</summary>
public class Notte2_mailfile_LaPiuVecchia
{
    [Theory]
    [InlineData("la più vecchia", false, 0, 1)]
    [InlineData("la più vecchia", false, 6, 1)]
    [InlineData("la più vecchia", false, 29, 1)]
    [InlineData("la più vecchia", false, 31, 0)]
    [InlineData("Ghiotto, la più vecchia", true, 0, 1)]
    [InlineData("Ghiotto, la più vecchia", true, 6, 1)]
    [InlineData("Ghiotto, la più vecchia", true, 31, 1)]
    public void NonCambiaLaGrandezza(string frase, bool nome, int dopo, int aperte)
    {
        using var s = new Simulatore();
        var pc = new ComputerFinto(); s.Cervello.Computer = pc;
        s.Dice("Ehi Ghiotto, cerca la bolletta", wake: true);
        Assert.EndsWith("nella cartella Bollette.", s.UltimaRisposta);      // l'elenco delle due bollette (senza domanda)
        s.Passano(dopo);
        s.Dice(frase, wake: nome);
        Assert.True(!s.Azioni.Any(a => a.Azione == Azione.Grandezza), s.ToString());
        // col nome sceglie dall'elenco (la bolletta piu' vecchia); senza nome finche' e' in piedi (ASCOLTO-30: fino a 30 secondi
        // dall'elenco; con ASCOLTO-5 erano 5, e prima dopo un elenco senza nome non ascoltava per niente), poi non ascolta
        Assert.True(pc.Aperti.Count == aperte, s.ToString());
    }

    /// <summary>Lo stesso scritto nella barra, e in risposta a "Vuoi che la apra?" (una cosa sola trovata): mai la grandezza.</summary>
    [Theory]
    [InlineData("bolletta", true)]
    [InlineData("referto", true)]
    [InlineData("referto", false)]
    public void NonCambiaLaGrandezza_ScrittoOInRispostaAllaDomanda(string cerca, bool scritto)
    {
        using var s = new Simulatore();
        var pc = new ComputerFinto(); s.Cervello.Computer = pc;
        if (scritto) { s.Scrive(cerca); s.Scrive("la più vecchia"); }
        else { s.Dice("Ehi Ghiotto, cerca il " + cerca, wake: true); s.Dice("la più vecchia", wake: false); }
        Assert.True(!s.Azioni.Any(a => a.Azione == Azione.Grandezza) && pc.Aperti.Count == 1, s.ToString());
    }

    /// <summary>La grandezza detta con le sue parole continua a funzionare.</summary>
    [Theory]
    [InlineData("Ghiotto, fatti più grande")]
    [InlineData("Ghiotto, più grande")]
    [InlineData("Ghiotto, più piccolo")]
    public void LaGrandezzaVeraResta(string frase)
    {
        using var s = new Simulatore();
        s.Dice(frase, wake: true);
        Assert.True(s.Azioni.Any(a => a.Azione == Azione.Grandezza), s.ToString());
    }
}

static class Notte2_nomeeco_Casa
{
    public static Simulatore Casa(bool dentista = true)
    {
        var s = new Simulatore(); s.Cervello.Computer = new ComputerFinto();   // oggi: martedi' 15 dicembre 2026, ore 10
        if (dentista) s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = new DateTime(2026, 12, 16, 10, 0, 0) });
        return s;
    }
    public static string Tutto(Simulatore s) => "\n" + s + "\n--- log:\n" + string.Join("\n", s.Log);
}

public class Notte2_nomeecoSpostoTests
{
    [Theory]
    [InlineData("sì spostalo a venerdì")]
    [InlineData("sì sposta")]
    [InlineData("sì a venerdì alle 10")]
    public void SiCheRipeteLeSueParole_Sposta(string risposta)
    {
        using var s = Notte2_nomeeco_Casa.Casa();
        s.Dice("Ghiotto, sposta il dentista a venerdì", wake: true);
        Assert.Equal("Sposto il dentista a venerdì 18 dicembre alle 10?", s.UltimaRisposta);
        s.Passano(3);
        s.Dice(risposta, wake: false);
        Assert.True(Assert.Single(s.Arch.Tutti()).Inizio == new DateTime(2026, 12, 18, 10, 0, 0), $"'{risposta}' non ha spostato" + Notte2_nomeeco_Casa.Tutto(s));
    }

    /// <summary>Un sì con una destinazione DIVERSA non conferma quella proposta.</summary>
    [Fact]
    public void SiConUnAltroGiorno_NonSpostaAVenerdi()
    {
        using var s = Notte2_nomeeco_Casa.Casa();
        s.Dice("Ghiotto, sposta il dentista a venerdì", wake: true);
        s.Passano(3);
        s.Dice("sì a sabato alle 11", wake: false);
        Assert.True(Assert.Single(s.Arch.Tutti()).Inizio != new DateTime(2026, 12, 18, 10, 0, 0), Notte2_nomeeco_Casa.Tutto(s));
    }
}

public class Notte2_nomeecoMeseTests
{
    [Theory]
    [InlineData("sì voglio sapere gli appuntamenti di dicembre")]
    [InlineData("sì di dicembre")]
    [InlineData("sì gli appuntamenti")]
    [InlineData("voglio sapere gli appuntamenti di dicembre")]
    public void SiCheRipeteLeSueParole_DiceGliAppuntamentiDelMese(string risposta)
    {
        using var s = Notte2_nomeeco_Casa.Casa();
        s.Dice("Ghiotto, dicembre", wake: true);
        Assert.Equal("Vuoi sapere gli appuntamenti di dicembre?", s.UltimaRisposta);
        s.Passano(3);
        s.Dice(risposta, wake: false);
        Assert.True(s.UltimaRisposta.Contains("dentista"), $"'{risposta}' -> {s.UltimaRisposta}" + Notte2_nomeeco_Casa.Tutto(s));
    }
}

public class Notte2_nomeecoGiustoRipetutoTests
{
    [Theory]
    [InlineData("sì domani alle 19 dal notaio")]
    [InlineData("sì dal notaio domani alle 19 giusto")]
    public void SiCheRipeteTuttaLaFrase_Segna(string risposta)
    {
        using var s = Notte2_nomeeco_Casa.Casa(dentista: false);
        s.Dice("Ghiotto, aggiungi appuntamento domani alle sette", wake: true);
        s.Dice("il notaio", wake: false);
        Assert.Equal("Di mattina o di sera?", s.UltimaRisposta);
        s.Dice("di sera", wake: false);
        Assert.Equal("Domani alle 19 devi andare dal notaio: giusto?", s.UltimaRisposta);
        s.Passano(3);
        s.Dice(risposta, wake: false);
        Assert.True(s.Arch.Tutti().Count == 1, $"'{risposta}' non ha confermato" + Notte2_nomeeco_Casa.Tutto(s));
    }
}

public class Notte2_nomeecoServeAltroSiTests
{
    // (dopo "Ti serve altro?" e' in piedi e ascolta senza il nome finche' non torna a dormire, 30 secondi senza sentire niente
    // - ASCOLTO-30; con ASCOLTO-5 erano 5 secondi, prima 8, e prima ancora 2 minuti: il si' va detto li' dentro. Tornato a
    // dormire ci vuole il nome, vedi UnSi_TornatoADormire_SoloColNome. Qui i secondi sono di nuovo 6, 0, 10, 3, piu' 20 e 29)
    [Theory]
    [InlineData("eh sì", 6)]
    [InlineData("sì mi serve un'altra cosa", 0)]
    [InlineData("sì mi serve un'altra cosa", 10)]
    [InlineData("mi serve altro", 3)]
    [InlineData("eh sì", 20)]
    [InlineData("mi serve altro", 29)]
    public void UnSi_NonLoMandaViaENonCadeNelVuoto(string risposta, int dopo)
    {
        using var s = Notte2_nomeeco_Casa.Casa();
        s.Dice("Ghiotto, che ore sono?", wake: true);
        Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
        s.Passano(dopo);
        int detto = s.Detto.Count;
        s.Dice(risposta, wake: false);
        Assert.True(!s.Dorme && !s.Nascosto && s.Detto.Count == detto + 1 && s.UltimaRisposta.StartsWith("Dimmi"),
            $"'{risposta}' dopo {dopo} s -> {(s.Detto.Count == detto ? "(silenzio)" : s.UltimaRisposta)}" + Notte2_nomeeco_Casa.Tutto(s));
    }

    /// <summary>Tornato a dormire (30 secondi senza sentire niente: lo ha detto ed e' sparito) il si' senza il nome non lo sente
    /// piu'; col nome si sveglia e risponde, ma la domanda "Ti serve altro?" e' caduta (ASCOLTO-30, deciso dall'utente: con
    /// ASCOLTO-5, passati i 5 secondi, restava sveglio ad aspettare e col nome il si' valeva ancora: "Dimmi!").</summary>
    [Theory]
    [InlineData("eh sì", 31)]
    [InlineData("sì mi serve un'altra cosa", 45)]
    [InlineData("mi serve altro", 30)]
    public void UnSi_TornatoADormire_SoloColNome(string risposta, int dopo)
    {
        using var s = Notte2_nomeeco_Casa.Casa();
        s.Dice("Ghiotto, che ore sono?", wake: true);
        Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
        s.Passano(dopo);
        Assert.True(s.Dorme && s.Nascosto, Notte2_nomeeco_Casa.Tutto(s));
        int detto = s.Detto.Count;
        s.Dice(risposta, wake: false);
        Assert.True(s.Nascosto && s.Detto.Count == detto,
            $"'{risposta}' senza il nome dopo {dopo} s -> {s.UltimaRisposta}" + Notte2_nomeeco_Casa.Tutto(s));
        s.Dice("Ghiotto, " + risposta, wake: true);
        Assert.True(!s.Dorme && !s.Nascosto && s.Detto.Count == detto + 1,
            $"'Ghiotto, {risposta}' dopo {dopo} s -> {(s.Detto.Count == detto ? "(silenzio)" : s.UltimaRisposta)}" + Notte2_nomeeco_Casa.Tutto(s));
    }
}

public class Notte2_nomeecoRestringiTests
{
    [Theory]
    [InlineData("restringi il campo")]
    [InlineData("la data indicativa è novembre")]
    [InlineData("giovedì 3 dicembre")]
    public void RispostaConLeSueParole_NonCadeNelVuoto(string risposta)
    {
        using var s = Notte2_nomeeco_Casa.Casa();
        s.Dice("Ghiotto, cerca le mail di paypal", wake: true);
        Assert.EndsWith("Se vuoi che restringa il campo dimmi mittente, destinatario o data indicativa.", s.UltimaRisposta);
        s.Passano(3);
        int detto = s.Detto.Count;
        s.Dice(risposta, wake: false);
        Assert.True(s.Detto.Count == detto + 1 && !s.UltimaRisposta.Contains("non ho capito"),
            $"'{risposta}' -> {(s.Detto.Count == detto ? "(silenzio)" : s.UltimaRisposta)}" + Notte2_nomeeco_Casa.Tutto(s));
    }
}

public class Notte2_nomeecoEcoACheOraTests
{
    [Theory]
    [InlineData("oradevi andaredal notaio")]
    [InlineData("ora devi ndare dal otaio")]
    [InlineData("ora devi anda dal nota")]
    public void PezzoStorpiatoDellaDomanda_NonLaRipeteInCatena(string eco)
    {
        using var s = Notte2_nomeeco_Casa.Casa();
        s.Dice("Ghiotto, segna il notaio venerdì", wake: true);
        Assert.Equal("A che ora devi andare dal notaio?", s.UltimaRisposta);
        int detto = s.Detto.Count;
        // ogni volta che parla il microfono risente lo stesso pezzo (la domanda ripetuta lo contiene ancora)
        for (int giro = 0; giro < 3; giro++) { s.Passano(3); s.Eco(eco); }
        Assert.True(s.Detto.Count == detto, $"ha parlato {s.Detto.Count - detto} volte da solo" + Notte2_nomeeco_Casa.Tutto(s));
    }
}
