using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

// Oggi nel simulatore: martedi' 15 dicembre 2026, ore 10:00.

static class Notte1Casa1
{
    public static (Simulatore s, ComputerFinto pc) Casa()
    {
        var s = new Simulatore();                 // classificatore vero, posta finta (3 mail di PayPal)
        var pc = new ComputerFinto(); s.Cervello.Computer = pc;
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        return (s, pc);
    }
    public static (Simulatore s, ComputerFinto pc) Dopo(string frase, double secondi = 3)
    {
        var s = new Simulatore(); var pc = new ComputerFinto(); s.Cervello.Computer = pc;
        s.Arch.Salva(new Appuntamento { Titolo = "Oculista", Inizio = new DateTime(2026, 12, 16, 9, 0, 0) });
        s.Dice(frase); s.Passano(secondi);
        return (s, pc);
    }
    public static string Tutto(Simulatore s, ComputerFinto pc) => "\n" + s + "\n  posta: " + string.Join(" | ", s.Posta.Cercate) + "\n  pc: " + string.Join(" | ", pc.Chiesti);
    public static string Tutto(Simulatore s) => "\n" + s + "\n--- log\n" + string.Join("\n", s.Log.TakeLast(8));
    public static string Stato(Simulatore s, ComputerFinto pc) =>
        $"detto={s.Detto.Count} posta={s.Posta.Cercate.Count} pc={pc.Chiesti.Count} app={s.Arch.Tutti().Count} note={s.Arch.Note().Count} dorme={s.Dorme} nascosto={s.Nascosto}";
}

/// <summary>Ha cercato una mail e POI un file: "aprila", "apri la seconda", "ce ne sono altre?" parlano dell'elenco dei file
/// che ha davanti, non della mail di prima.</summary>
public class Notte1_mailfile_01_MailVecchiaDopoRicercaFile
{
    [Theory]
    [InlineData(null, "Ghiotto, aprila")]
    [InlineData("no", "Ghiotto, apri la seconda")]
    [InlineData("sì", "Ghiotto, apri la seconda")]
    public void Apri_NonApreLaMailDiPrima(string? rispostaAllaDomanda, string frase)
    {
        var (s, pc) = Notte1Casa1.Casa(); using var _ = s;
        s.Dice("Ehi Ghiotto, cerca le mail di paypal");
        s.Dice("no", wake: false);
        s.Dice("Ehi Ghiotto, cerca la bolletta");
        // due bollette: l'elenco, senza "Vuoi che la apra?" (ne' detta ne' nascosta)
        Assert.EndsWith("nella cartella Bollette.", s.UltimaRisposta);
        // un "si'" o un "no" da soli dopo l'elenco non rispondono a niente e non aprono niente
        if (rispostaAllaDomanda != null) s.Dice(rispostaAllaDomanda, wake: false);
        Assert.False(s.Azioni.Any(a => a.Azione is Azione.Apri or Azione.ApriMail), Notte1Casa1.Tutto(s, pc));
        s.Dice(frase);
        Assert.False(s.Azioni.Any(a => a.Azione == Azione.ApriMail), "ha aperto una mail di PayPal: si parlava della bolletta" + Notte1Casa1.Tutto(s, pc));
        if (rispostaAllaDomanda == null)
        {   // "aprila" con due bollette davanti: chiede quale (non apre la prima, e nemmeno la mail di prima)
            Assert.Equal("Quale? Dimmi il numero.", s.UltimaRisposta);
            Assert.False(s.Azioni.Any(a => a.Azione == Azione.Apri), Notte1Casa1.Tutto(s, pc));
            s.Dice("la prima", wake: false);
            Assert.True(s.Azioni.Any(a => a.Azione == Azione.Apri && a.Dato!.EndsWith("novembre 2026.pdf")), Notte1Casa1.Tutto(s, pc));
        }
        else    // "apri la seconda" (col nome): la seconda bolletta
            Assert.True(s.Azioni.Any(a => a.Azione == Azione.Apri && a.Dato!.EndsWith("ottobre 2026.pdf")), Notte1Casa1.Tutto(s, pc));
    }

    [Theory]
    [InlineData("ce ne sono altre?")]
    [InlineData("altre")]
    public void Altre_NonRifaLaRicercaDelleMail(string frase)
    {
        var (s, pc) = Notte1Casa1.Casa(); using var _ = s;
        s.Dice("Ehi Ghiotto, cerca le mail di paypal");
        s.Dice("Ehi Ghiotto, cerca la bolletta");
        int prima = s.Posta.Cercate.Count;
        s.Dice(frase, wake: false);
        Assert.True(prima == s.Posta.Cercate.Count && !s.UltimaRisposta.Contains("paypal"), Notte1Casa1.Tutto(s, pc));
    }

    /// <summary>Controllo: senza una ricerca di file in mezzo, "aprila" apre ancora la mail.</summary>
    [Fact]
    public void Controllo_DopoLaMail_AprilaApreLaMail()
    {
        var (s, pc) = Notte1Casa1.Casa(); using var _ = s;
        s.Dice("Ehi Ghiotto, cerca le mail di paypal");
        s.Dice("no", wake: false);
        s.Dice("Ghiotto, aprila");
        Assert.True(s.Azioni.Any(a => a.Azione == Azione.ApriMail), Notte1Casa1.Tutto(s, pc));
    }
}

/// <summary>"Vuoi che la apra?" (una cosa sola trovata) -> "aprila", "aprilo", "apri", "apri pure", "aprimela", "fammela vedere" sono un si'.
/// Con piu' cose trovate la domanda non c'e': le stesse parole, dette col nome, fanno chiedere quale.</summary>
public class Notte1_mailfile_02_VuoiCheLaApraAprila
{
    [Theory]
    [InlineData("aprila")]
    [InlineData("aprilo")]
    [InlineData("apri")]
    [InlineData("apri pure")]
    [InlineData("aprimela")]
    [InlineData("fammela vedere")]
    public void AVoce(string risposta)
    {
        var (s, pc) = Notte1Casa1.Casa(); using var _ = s;
        s.Dice("Ehi Ghiotto, cerca il referto");
        Assert.EndsWith("Vuoi che la apra?", s.UltimaRisposta);
        s.Dice(risposta, wake: false);
        Assert.True(s.Azioni.Any(a => a.Azione == Azione.Apri && a.Dato!.EndsWith("Referto emocromo.pdf")), Notte1Casa1.Tutto(s, pc));
        Assert.Single(pc.Chiesti);
    }

    [Theory]
    [InlineData("aprila")]
    [InlineData("aprilo")]
    [InlineData("apri")]
    [InlineData("apri pure")]
    [InlineData("aprimela")]
    [InlineData("fammela vedere")]
    public void AVoce_ConPiuCose_ChiedeQuale(string risposta)
    {
        var (s, pc) = Notte1Casa1.Casa(); using var _ = s;
        s.Dice("Ehi Ghiotto, cerca la bolletta");
        Assert.EndsWith("nella cartella Bollette.", s.UltimaRisposta);
        // tornato a dormire (30 secondi senza sentire niente) senza il nome non ascolta: non c'e' nessuna domanda aperta
        // (ASCOLTO-30: finche' e' in piedi si', vedi RevAscoltoInPiediTests; con ASCOLTO-5 solo per 5 secondi)
        s.Passano(31);
        int detto = s.Detto.Count;
        s.Dice(risposta, wake: false);
        Assert.True(s.Detto.Count == detto && pc.Aperti.Count == 0, Notte1Casa1.Tutto(s, pc));
        s.Dice("Ghiotto, " + risposta, wake: true);
        Assert.True(s.UltimaRisposta == "Quale? Dimmi il numero." && pc.Aperti.Count == 0, Notte1Casa1.Tutto(s, pc));
        s.Dice("la seconda", wake: false);
        Assert.True(s.Azioni.Any(a => a.Azione == Azione.Apri && a.Dato!.EndsWith("ottobre 2026.pdf")), Notte1Casa1.Tutto(s, pc));
        Assert.Single(pc.Chiesti);
    }

    [Theory]
    [InlineData("aprilo")]
    [InlineData("apri")]
    [InlineData("aprila")]
    public void Scritto(string risposta)
    {
        var (s, pc) = Notte1Casa1.Casa(); using var _ = s;
        s.Scrive("referto");
        Assert.EndsWith("Vuoi che la apra?", s.UltimaRisposta);
        s.Scrive(risposta);
        Assert.True(s.Azioni.Any(a => a.Azione == Azione.Apri && a.Dato!.EndsWith("Referto emocromo.pdf")), Notte1Casa1.Tutto(s, pc));
        Assert.Equal(0, s.RisultatiNascosti);
    }
}

/// <summary>Domanda sul restringere il campo o "Che mail cerchi?" aperte: una richiesta nuova detta COL NOME (o scritta)
/// non e' una parola da cercare nella posta.</summary>
public class Notte1_mailfile_03_DomandaMailMangiaLaRichiesta
{
    [Theory]
    [InlineData("Ghiotto, ricordami domani alle 10 il barbiere")]
    [InlineData("Ghiotto, segna domani alle 10 il barbiere")]
    [InlineData("Ghiotto, ho un appuntamento domani alle 10 dal barbiere")]
    [InlineData("@domani appuntamento barbiere 10")]          // scritto nella barra
    public void Restringi_Appuntamento(string frase)
    {
        var (s, pc) = Notte1Casa1.Casa(); using var _ = s;
        s.Dice("Ehi Ghiotto, cerca le mail di paypal");
        Assert.Contains("che restringa il campo", s.UltimaRisposta);
        if (frase[0] == '@') s.Scrive(frase[1..]); else s.Dice(frase);
        Assert.True(!s.Posta.Cercate.Any(q => q.Contains("barbiere")) && s.UltimaRisposta.Contains("barbiere") && !s.UltimaRisposta.Contains("non trovo"), Notte1Casa1.Tutto(s, pc));
    }

    [Fact]
    public void Restringi_AlzaIlVolume()
    {
        var (s, pc) = Notte1Casa1.Casa(); using var _ = s;
        s.Dice("Ehi Ghiotto, cerca le mail di paypal");
        s.Dice("Ghiotto, alza il volume");
        Assert.True(!s.Posta.Cercate.Any(q => q.Contains("volume")) && s.Azioni.Any(a => a.Azione == Azione.Volume), Notte1Casa1.Tutto(s, pc));
    }

    [Fact]
    public void Restringi_TrovaLeFoto_CercaNelComputer()
    {
        var (s, pc) = Notte1Casa1.Casa(); using var _ = s;
        s.Dice("Ehi Ghiotto, cerca le mail di paypal");
        s.Dice("Ghiotto, trova le foto di natale");
        Assert.True(s.UltimaRisposta.Contains("Ho trovato 3 cose") && !s.Posta.Cercate.Any(q => q.Contains("foto")), Notte1Casa1.Tutto(s, pc));
    }

    [Fact]
    public void CheMailCerchi_Appuntamento()
    {
        var (s, pc) = Notte1Casa1.Casa(); using var _ = s;
        s.Dice("Ehi Ghiotto, cerca la mail");
        Assert.StartsWith("Che mail cerchi?", s.UltimaRisposta);
        s.Segna("Ghiotto, ricordami domani alle 10 il barbiere");
        Assert.True(!s.Posta.Cercate.Any(q => q.Contains("barbiere")) && s.Arch.Tutti().Any(a => !a.Cancellato && a.Titolo.Contains("barbiere")), Notte1Casa1.Tutto(s, pc));
    }

    [Fact]
    public void CheMailCerchi_CancellaIlDentista()
    {
        var (s, pc) = Notte1Casa1.Casa(); using var _ = s;
        s.Dice("Ehi Ghiotto, cerca la mail");
        s.Dice("Ghiotto, cancella il dentista");
        Assert.True(!s.Posta.Cercate.Any(q => q.Contains("dentista")) && s.UltimaRisposta.StartsWith("Cancello la visita al dentista"), Notte1Casa1.Tutto(s, pc));
    }

    /// <summary>Controllo: le stesse frasi, senza la domanda aperta, funzionano.</summary>
    [Fact]
    public void Controllo_SenzaDomandaApertaFunzionano()
    {
        var (s, pc) = Notte1Casa1.Casa(); using var _ = s;
        s.Segna("Ehi Ghiotto, ricordami domani alle 10 il barbiere");
        Assert.Contains(s.Arch.Tutti(), a => !a.Cancellato && a.Titolo.Contains("barbiere"));
        s.Dice("Ehi Ghiotto, alza il volume");
        Assert.Contains(s.Azioni, a => a.Azione == Azione.Volume);
    }

    /// <summary>Controllo: la risposta vera alla domanda (una parola, un mittente, un periodo) restringe ancora.</summary>
    [Theory]
    [InlineData("enel")]
    [InlineData("di novembre 2026")]
    [InlineData("da Mario")]
    public void Controllo_LaRispostaVeraRestringeAncora(string risposta)
    {
        var (s, pc) = Notte1Casa1.Casa(); using var _ = s;
        s.Dice("Ehi Ghiotto, cerca le mail di paypal");
        int prima = s.Posta.Cercate.Count;
        s.Dice(risposta, wake: false);
        Assert.True(s.Posta.Cercate.Count > prima, Notte1Casa1.Tutto(s, pc));
    }
}

public class Notte1_nomeeco_ACheOraUnMomento
{
    [Theory]
    [InlineData("un momento")] [InlineData("un attimo")] [InlineData("una cosa")]
    public void ACheOra_UnMomento_NonSegnaLAppuntamentoAlleTredici(string frase)
    {
        var (s, _) = Notte1Casa1.Dopo("Ghiotto domani appuntamento dentista");
        using (s)
        {
            Assert.StartsWith("A che ora", s.UltimaRisposta);
            s.Dice(frase, wake: false);
            Assert.True(s.Arch.Tutti().Count == 1, Notte1Casa1.Tutto(s));
            // la domanda e' rimasta aperta: l'ora vera arriva dopo
            s.Dice("alle dieci", wake: false).Conferma();
            Assert.True(s.Arch.Tutti().Any(a => a.Inizio == new DateTime(2026, 12, 16, 10, 0, 0)), Notte1Casa1.Tutto(s));
        }
    }

    /// <summary>Controllo: "all'una", "l'una", "una e mezza" restano un'ora.</summary>
    [Theory]
    [InlineData("all'una", 13, 0)] [InlineData("l'una", 13, 0)] [InlineData("una e mezza", 13, 30)] [InlineData("all'una e un quarto", 13, 15)]
    public void ACheOra_AllUna_RestaUnOra(string frase, int h, int m)
    {
        var (s, _) = Notte1Casa1.Dopo("Ghiotto domani appuntamento dentista");
        using (s)
        {
            s.Dice(frase, wake: false);
            // l'una è un'ora (non "una cosa"): resta da sapere se di notte o di pomeriggio
            Assert.Equal("Di mattina o di sera?", s.UltimaRisposta);
            s.Conferma("di pomeriggio");
            Assert.True(s.Arch.Tutti().Any(a => a.Inizio == new DateTime(2026, 12, 16, h, m, 0)), Notte1Casa1.Tutto(s));
        }
    }
}

public class Notte1_nomeeco_ServeAltroFraseLunga
{
    [Theory]
    [InlineData("basta un poco di zucchero")] [InlineData("tutto il resto è noia")] [InlineData("ok il prezzo è giusto")]
    [InlineData("dormi bambino")] [InlineData("tutto a posto a casa")] [InlineData("non è vero")] [InlineData("è giusto così")]
    [InlineData("nasconditi dietro la tenda")]
    public void DopoTiServeAltro_FraseLungaNonPerLui_NonLoFaSparire(string frase)
    {
        var (s, _) = Notte1Casa1.Dopo("Ghiotto che ore sono");
        using (s)
        {
            Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
            s.Dice(frase, wake: false);
            s.Passano(5);
            Assert.True(!s.Dorme && !s.Nascosto, Notte1Casa1.Tutto(s));
        }
    }

    // finche' e' in piedi ad ascoltare senza il nome (ASCOLTO-30: 30 secondi; prima 8 secondi e poi "solo le risposte brevi",
    // prima ancora due minuti) una frase lunga che comincia come una risposta non lo fa sparire e non lo fa nemmeno parlare
    [Theory]
    [InlineData("basta un poco di zucchero")] [InlineData("ok il prezzo è giusto")] [InlineData("tutto a posto a casa")]
    public void DopoTiServeAltro_PiuTardi_FraseLunga_NonLoFaSparire(string frase)
    {
        foreach (var secondi in new[] { 9, 20 })
        {
            var (s, _) = Notte1Casa1.Dopo("Ghiotto che ore sono");
            using (s)
            {
                s.Silenzio(); s.Passano(secondi);
                int detto = s.Detto.Count;
                s.Dice(frase, wake: false);
                s.Passano(5);
                Assert.True(!s.Dorme && !s.Nascosto, $"dopo {secondi} s" + Notte1Casa1.Tutto(s));
                Assert.True(s.Detto.Count == detto, $"dopo {secondi} s lo ha fatto parlare" + Notte1Casa1.Tutto(s));
            }
        }
        {   // dopo due minuti e' gia' tornato a dormire da solo (30 secondi di silenzio): la frase non lo sveglia e non lo fa parlare
            var (s, _) = Notte1Casa1.Dopo("Ghiotto che ore sono");
            using (s)
            {
                s.Silenzio(); s.Passano(130);
                Assert.True(s.Dorme && s.Nascosto, Notte1Casa1.Tutto(s));
                int detto = s.Detto.Count;
                s.Dice(frase, wake: false);
                s.Passano(5);
                Assert.True(s.Detto.Count == detto && s.Nascosto, "dopo 130 s lo ha fatto parlare o ricomparire" + Notte1Casa1.Tutto(s));
            }
        }
    }

    /// <summary>Controllo: le risposte vere chiudono ancora.</summary>
    [Theory]
    [InlineData("no")] [InlineData("no grazie")] [InlineData("basta così")] [InlineData("a posto")] [InlineData("niente grazie")]
    [InlineData("vai a dormire")] [InlineData("no grazie Ghiotto")] [InlineData("va bene grazie")] [InlineData("tutto a posto")]
    public void Controllo_LeRisposteVereChiudono(string frase)
    {
        var (s, _) = Notte1Casa1.Dopo("Ghiotto che ore sono");
        using (s)
        {
            s.Dice(frase, wake: false);
            Assert.True(s.UltimaRisposta == "Va bene, a dopo!", Notte1Casa1.Tutto(s));
        }
    }
}

public class Notte1_nomeeco_RestringaRumore
{
    [Theory]
    [InlineData("eh")] [InlineData("mh")] [InlineData("Thank you.")] [InlineData("[Musica]")] [InlineData("Grazie a tutti.")] [InlineData("Mamma mia.")]
    [InlineData("Amen.")]
    public void DopoVuoiCheRestringa_UnRumore_NonCercaENonParla(string rumore)
    {
        var (s, pc) = Notte1Casa1.Dopo("Ghiotto cerca le mail di paypal");
        using (s)
        {
            Assert.Contains("che restringa il campo", s.UltimaRisposta);
            var prima = Notte1Casa1.Stato(s, pc);
            s.Dice(rumore, wake: false);
            Assert.True(prima == Notte1Casa1.Stato(s, pc), prima + " => " + Notte1Casa1.Stato(s, pc) + Notte1Casa1.Tutto(s));
        }
    }
}

public class Notte1_nomeeco_GiornoPassatoSi
{
    [Theory]
    [InlineData("sì il 3 gennaio")] [InlineData("sì mi riferisco al 3 gennaio")] [InlineData("esatto il 3 gennaio")] [InlineData("giusto il 3 gennaio")]
    public void GiornoPassato_SiCheRipeteLeSueParole_Conferma(string risposta)
    {
        var (s, _) = Notte1Casa1.Dopo("Ghiotto il 3 appuntamento dentista alle 10");
        using (s)
        {
            Assert.EndsWith("al 3 gennaio: domenica 3 gennaio 2027 alle 10 devi andare dal dentista, giusto?", s.UltimaRisposta);
            s.Dice(risposta, wake: false);
            Assert.True(s.Arch.Tutti().Any(a => a.Inizio == new DateTime(2027, 1, 3, 10, 0, 0)), Notte1Casa1.Tutto(s));
        }
    }
}

public class Notte1_nomeeco_VuoiCheLaApra
{
    [Theory]
    [InlineData("aprila")] [InlineData("apri referto emocromo")] [InlineData("voglio che la apra")]
    public void VuoiCheLaApra_RispostaSenzaSi_Apre(string risposta)
    {
        var (s, _) = Notte1Casa1.Dopo("Ghiotto cerca il referto");
        using (s)
        {
            Assert.EndsWith("Vuoi che la apra?", s.UltimaRisposta);
            s.Dice(risposta, wake: false);
            Assert.True(s.Azioni.Any(a => a.Azione == Azione.Apri), Notte1Casa1.Tutto(s));
        }
    }

    [Fact]
    public void VuoiCheLaApra_NoCheRipeteLeSueParole_EUnNo()
    {
        var (s, _) = Notte1Casa1.Dopo("Ghiotto cerca il referto");
        using (s)
        {
            int detto = s.Detto.Count;
            s.Dice("no non voglio che la apra", wake: false);
            Assert.True(s.Detto.Count == detto + 1 && !s.UltimaRisposta.Contains("non ho capito") && !s.Azioni.Any(a => a.Azione == Azione.Apri), Notte1Casa1.Tutto(s));
        }
    }
}

public class Notte1_nomeeco_FraseQualsiasiSegnata
{
    [Theory]
    [InlineData("restate con noi")] [InlineData("fermati un attimo a pensare")]
    public void DopoTiServeAltro_FraseQualsiasi_NonFinisceTraLeNote(string frase)
    {
        var (s, _) = Notte1Casa1.Dopo("Ghiotto che ore sono");
        using (s)
        {
            s.Dice(frase, wake: false);
            Assert.True(s.Arch.Note().Count == 0 && s.Arch.Tutti().Count == 1, Notte1Casa1.Tutto(s));
        }
    }

    [Fact]
    public void ACheOra_FraseQualsiasi_NonSegnaUnaNotaENonPerdeLaDomanda()
    {
        var (s, _) = Notte1Casa1.Dopo("Ghiotto domani appuntamento dentista");
        using (s)
        {
            s.Dice("restate con noi", wake: false);
            Assert.True(s.Arch.Note().Count == 0, Notte1Casa1.Tutto(s));
            s.Dice("alle dieci", wake: false).Conferma();
            Assert.True(s.Arch.Tutti().Any(a => a.Inizio == new DateTime(2026, 12, 16, 10, 0, 0)), Notte1Casa1.Tutto(s));
        }
    }

    /// <summary>Controllo: senza nome, una nota detta con la formula ("ricordati che...") o un fatto in prima persona si segna ancora.</summary>
    [Theory]
    [InlineData("ricordati che le chiavi sono nel cassetto")]
    [InlineData("ho pagato la bolletta della luce")]
    public void Controllo_LaNotaVeraSiSegnaAncora(string frase)
    {
        var (s, _) = Notte1Casa1.Dopo("Ghiotto che ore sono");
        using (s)
        {
            s.Dice(frase, wake: false);
            Assert.True(s.Arch.Note().Count == 1, Notte1Casa1.Tutto(s));
        }
    }
}

public class Notte1_nomeeco_EcoParolaSola
{
    [Theory]
    [InlineData("Ghiotto domani appuntamento dentista alle 12", "giusto?", 0)]
    [InlineData("Ghiotto domani appuntamento dentista alle 12", "giusto?", 1)]
    [InlineData("Ghiotto cerca il telecomando", "No,", 0)]
    [InlineData("Ghiotto cerca il telecomando", "No,", 1)]
    [InlineData("Ghiotto cerca le mail di paypal", "qui", 1)]
    [InlineData("Ghiotto domani appuntamento dentista", "ora", 0)]
    [InlineData("Ghiotto domani appuntamento dentista", "ora", 1)]
    [InlineData("Ghiotto metti un appuntamento", "è?", 1)]
    public void Eco_UnaParolaDellaSuaFrase_EntroUnSecondo_NonFaNiente(string frase, string eco, int dopo)
    {
        var (s, pc) = Notte1Casa1.Dopo(frase, dopo);
        using (s)
        {
            Assert.Contains(Testo.Normalizza(eco).Trim(), Testo.Normalizza(s.UltimaRisposta));
            var prima = Notte1Casa1.Stato(s, pc);
            s.Eco(eco);
            Assert.True(prima == Notte1Casa1.Stato(s, pc), prima + " => " + Notte1Casa1.Stato(s, pc) + Notte1Casa1.Tutto(s));
        }
    }

    /// <summary>Lo stesso dopo il "sì" a "giusto?": la prima parola di "Ok! Domani a mezzogiorno..." risentita non fa niente.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Eco_DiOk_DopoAverSegnato_EntroUnSecondo_NonFaNiente(int dopo)
    {
        var (s, pc) = Notte1Casa1.Dopo("Ghiotto domani appuntamento dentista alle 12");
        using (s)
        {
            Assert.EndsWith("giusto?", s.UltimaRisposta);
            s.Dice("sì", wake: false); s.Passano(dopo);
            Assert.StartsWith("Ok!", s.UltimaRisposta);
            var prima = Notte1Casa1.Stato(s, pc);
            s.Eco("Ok!");
            Assert.True(prima == Notte1Casa1.Stato(s, pc), prima + " => " + Notte1Casa1.Stato(s, pc) + Notte1Casa1.Tutto(s));
        }
    }
}

/// <summary>Una paroletta sentita subito dopo la domanda sulle mail ("chi", "qui") non e' la parola con cui restringere.</summary>
public class Notte1_nomeeco_ParolettaDopoLeMail
{
    [Theory]
    [InlineData("chi", 0)] [InlineData("chi", 1)] [InlineData("qui", 0)]
    public void UnaParoletta_EntroUnSecondo_NonCercaENonParla(string parola, int dopo)
    {
        var (s, pc) = Notte1Casa1.Dopo("Ghiotto cerca le mail di paypal", dopo);
        using (s)
        {
            var prima = Notte1Casa1.Stato(s, pc);
            s.Eco(parola);
            Assert.True(prima == Notte1Casa1.Stato(s, pc), prima + " => " + Notte1Casa1.Stato(s, pc) + Notte1Casa1.Tutto(s));
        }
    }
}

public class Notte1_nomeeco_EcoParolePerse
{
    [Theory]
    [InlineData("Ghiotto il 3 appuntamento dentista alle 10", "siccome il di questo mese passato immagino tu riferisca al 3 giusto", 0)]
    [InlineData("Ghiotto il 3 appuntamento dentista alle 10", "siccome il di questo mese passato immagino tu riferisca al 3 giusto", 1)]
    [InlineData("Ghiotto metti un appuntamento dal dentista", "quando devi dal dentista", 0)]
    [InlineData("Ghiotto metti un appuntamento dal dentista", "quando devi dal dentista", 1)]
    [InlineData("Ghiotto cerca le foto di natale", "la rima e img 0251225 1 nella artella natale 2025", 1)]
    [InlineData("Ghiotto cerca la bolletta", "la rima e bolletta nel luce novembre 026 nella cartella ollette", 1)]
    public void Eco_FraseSuaConParolePerse_EntroUnSecondo_NonFaNiente(string frase, string eco, int dopo)
    {
        var (s, pc) = Notte1Casa1.Dopo(frase, dopo);
        using (s)
        {
            var prima = Notte1Casa1.Stato(s, pc);
            s.Eco(eco);
            Assert.True(prima == Notte1Casa1.Stato(s, pc), prima + " => " + Notte1Casa1.Stato(s, pc) + Notte1Casa1.Tutto(s));
        }
    }

    [Theory]
    [InlineData("Ghiotto che appuntamenti ho domani", "alle 9 oculista", 3)]
    [InlineData("Ghiotto che appuntamenti ho domani", "alle 9 oculista", 6)]
    [InlineData("Ghiotto che appuntamenti ho domani", "domani hai impegno alle 9 oculista ti serve", 3)]
    [InlineData("Ghiotto domani appuntamento dentista alle 12", "ok domani mezzogiorno devi andare dentista te lo mezzora prima ti altro", 3)]
    [InlineData("Ghiotto domani appuntamento dentista alle 12", "ok domani mezzogiorno devi andare dentista te lo mezzora prima ti altro", 6)]
    public void Eco_FraseSuaConParolePerse_ATreESeiSecondi_NonCreaAppuntamenti(string frase, string eco, int dopo)
    {
        var (s, _) = Notte1Casa1.Dopo(frase, dopo);
        using (s)
        {
            int quanti = s.Arch.Tutti().Count;
            s.Eco(eco);
            Assert.True(s.Arch.Tutti().Count == quanti, Notte1Casa1.Tutto(s));
        }
    }
}

/// <summary>Il saluto con gli impegni ("... Sei pronto a sentirli?") non riparte da solo dopo che li ha gia' sentiti o dopo un congedo.</summary>
public class Notte1_statiSalutoImpegniTests
{
    // la casa come la collega l'app (Controllo.Tick): ogni secondo Conv.Tick, ogni 10 secondi la Sveglia
    static void Passa(Simulatore s, Sveglia sv, int secondi)
    {
        for (int i = 0; i < secondi; i++)
        {
            s.Adesso = s.Adesso.AddSeconds(1);
            s.Conv.Tick(); s.Conv.Finito().Wait();
            if (s.Adesso.Second % 10 == 0) Giro(s, sv);
        }
    }
    static void Giro(Simulatore s, Sveglia sv)
    {
        foreach (var e in sv.Tick())
            switch (e)
            {
                case EventoPromemoria p:
                    if (!s.Imp.GattoVisibile) { s.Imp.GattoVisibile = true; s.Conv.Ricomparso(); }
                    _ = s.Conv.Promemoria(p); break;
                case EventoMattino m: _ = s.Conv.Rispondi(m.Domanda); break;
            }
        s.Conv.Finito().Wait();
    }
    static int Saluti(Simulatore s) => s.Detto.Count(d => d.Contains("Sei pronto a sentirli?"));
    static string Tutto(Simulatore s) => "\n" + s;

    [Fact]
    public void SegnaUnImpegnoPerOggi_PoiNo_NonRicompareAChiedereSeVuoleSentirli()
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 10, 0, 0));
        var sv = new Sveglia(s.Arch, s.Imp, s.Cervello, () => s.Adesso);
        Giro(s, sv);                                                   // accensione: nessun impegno, niente da dire
        s.Dice("Ghiotto segna la cena oggi alle venti", wake: true);
        Assert.Contains("Oggi alle 20", s.UltimaRisposta);
        Assert.EndsWith("giusto?", s.UltimaRisposta);
        s.Dice("sì");
        Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
        s.Dice("no");
        Assert.Equal("Va bene, a dopo!", s.UltimaRisposta);
        Assert.True(s.Nascosto);
        Passa(s, sv, 300);
        Assert.True(Saluti(s) == 0 && s.Nascosto,
            $"in 5 minuti ha chiesto {Saluti(s)} volte 'Sei pronto a sentirli?' (nascosto={s.Nascosto})" + Tutto(s));
    }

    [Fact]
    public void ImpegniDiOggiGiaSentiti_PoiNo_NonRicompare()
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 10, 0, 0));
        s.Arch.Salva(new Appuntamento { Titolo = "cena", Inizio = s.Adesso.Date.AddHours(20), PreavvisoMin = 30 });
        var sv = new Sveglia(s.Arch, s.Imp, s.Cervello, () => s.Adesso);
        Giro(s, sv);                                                   // accensione: "Buongiorno umano... Sei pronto a sentirli?"
        Assert.Equal(1, Saluti(s));
        s.Dice("Ghiotto che impegni ho oggi", wake: true);
        Assert.Contains("cena", s.UltimaRisposta);
        s.Dice("no");
        Assert.True(s.Nascosto);
        Passa(s, sv, 600);
        Assert.True(Saluti(s) == 1 && s.Nascosto,
            $"dopo averli sentiti e aver detto 'no', in 10 minuti l'ha richiesto altre {Saluti(s) - 1} volte (nascosto={s.Nascosto})");
    }

    /// <summary>Mandato via con "nasconditi" senza aver risposto alla domanda: non ricompare da solo a richiederlo.</summary>
    [Theory]
    [InlineData("Ghiotto nasconditi")]
    [InlineData("Ghiotto vai a dormire")]
    public void MandatoVia_NonRicompareARichiederlo(string congedo)
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 10, 0, 0));
        s.Arch.Salva(new Appuntamento { Titolo = "cena", Inizio = s.Adesso.Date.AddHours(20), PreavvisoMin = 30 });
        var sv = new Sveglia(s.Arch, s.Imp, s.Cervello, () => s.Adesso);
        Giro(s, sv);
        Assert.Equal(1, Saluti(s));
        s.Dice(congedo, wake: true);
        Passa(s, sv, 600);
        Assert.True(Saluti(s) == 1 && s.Nascosto, $"saluti={Saluti(s)} nascosto={s.Nascosto}" + Tutto(s));
    }
}

/// <summary>Controlli: le correzioni sull'eco e sul rumore non devono zittire il papa' quando risponde davvero.</summary>
public class Notte1_nomeeco_ControlliRisposteVere
{
    [Fact]
    public void DopoNonTrovoNiente_UnAltraParolaSenzaNome_CercaAncora()
    {
        var (s, pc) = Notte1Casa1.Dopo("Ghiotto cerca le mail di paypal");
        using (s)
        {
            s.Dice("bolletta", wake: false);
            Assert.Contains("non trovo niente", s.UltimaRisposta);
            int prima = s.Posta.Cercate.Count;
            s.Dice("enel", wake: false);
            Assert.True(s.Posta.Cercate.Count > prima && s.UltimaRisposta.StartsWith("Ecco, ne resta una sola"), Notte1Casa1.Tutto(s));
        }
    }

    /// <summary>"No, non ho trovato niente... Ti serve altro?" -> "no" (parola che ha appena detto anche lui): e' il papa', chiude.</summary>
    [Fact]
    public void IlNoDelPapa_DopoUnaFraseCheCominciaConNo_Chiude()
    {
        var (s, pc) = Notte1Casa1.Dopo("Ghiotto cerca le mail di zucchine", 0);
        using (s)
        {
            Assert.StartsWith("No, non trovo", s.UltimaRisposta);
            s.Dice("no", wake: false);
            Assert.True(s.UltimaRisposta == "Va bene, a dopo!", Notte1Casa1.Tutto(s));
        }
    }

    [Fact]
    public void SiUnaCosa_DopoTiServeAltro_Dimmi()
    {
        var (s, _) = Notte1Casa1.Dopo("Ghiotto che ore sono");
        using (s)
        {
            s.Dice("sì una cosa", wake: false);
            Assert.True(s.UltimaRisposta == "Dimmi!", Notte1Casa1.Tutto(s));
        }
    }

    /// <summary>"giusto?" -> "giusto" / "no, alle 11" detti dal papa' dopo un secondo e mezzo valgono ancora.</summary>
    [Fact]
    public void GiustoDelPapa_Conferma()
    {
        var (s, _) = Notte1Casa1.Dopo("Ghiotto aggiungi appuntamento domani alle 7", 0);
        using (s)
        {
            s.Dice("il dentista", wake: false);
            Assert.Equal("Di mattina o di sera?", s.UltimaRisposta);
            s.Dice("di sera", wake: false);
            Assert.EndsWith("giusto?", s.UltimaRisposta);
            s.Dice("giusto", wake: false);
            Assert.True(s.Arch.Tutti().Any(a => a.Inizio == new DateTime(2026, 12, 16, 19, 0, 0)), Notte1Casa1.Tutto(s));
        }
    }
}
