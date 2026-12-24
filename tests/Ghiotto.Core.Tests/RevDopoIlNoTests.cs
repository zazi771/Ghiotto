using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// Revisione, RIP-4: dopo il "no" a "Ogni ...: giusto?" ("Forse ho capito male, ripetimelo: che appuntamento è?") quello che il
/// papa' ripete va capito da capo, ripetizione compresa. Una frase intera (la cosa col suo giorno, o con come si ripete) e' una
/// richiesta nuova: della ripetizione rifiutata non resta niente (ne' la regola, ne' il giorno da cui cominciava, ne' la fine).
/// Un pezzo solo ("la piscina", "alle 10", "ogni martedì") corregge quel pezzo. E la frase ripetuta, che somiglia per forza alla
/// conferma detta da Ghiotto prima del no, non viene scambiata per la sua voce: non resta mai zitto.
/// </summary>
public class RevDopoIlNoTests
{
    public static IEnumerable<object[]> Modi() => RipetizioniCreazioneTests.Modi();
    const string Ripetimelo = "Forse ho capito male, ripetimelo: che appuntamento è?";
    const string Ginnastica = "Ogni lunedì alle 9 hai la ginnastica, a cominciare da lunedì 21 dicembre: giusto?";

    static Simulatore Rifiutata(string modo, string frase = "ogni lunedì alle 9 ho la ginnastica")
    {
        var s = new Simulatore();
        s.Dialogo(modo, frase, "no");
        Assert.True(s.UltimaRisposta == Ripetimelo, s.ToString());
        return s;
    }

    [Theory]
    [MemberData(nameof(Modi))]
    public void UnAltraRipetizione_SiCapisceDaCapo(string modo)
    {
        using var s = Rifiutata(modo);
        s.Battuta(modo, "ogni giorno alle 8 prendo la pastiglia");
        Assert.True(s.UltimaRisposta == "Ogni giorno alle 8 devi prendere la pastiglia, a cominciare da domani: giusto?", s.ToString());
        Assert.Empty(s.Arch.SerieVive());
        s.Battuta(modo, "sì");
        Assert.True(s.UltimaRisposta == "Ok! Ogni giorno alle 8 devi prendere la pastiglia. Te lo ricordo ogni volta mezz'ora prima! Ti serve altro?", s.ToString());
        var serie = Assert.Single(s.Arch.SerieVive());
        Assert.Equal("prendo la pastiglia: FREQ=DAILY", s.Regole());
        Assert.Equal(Rip.Il(16, 12, 8), serie.Inizio);
        Assert.Null(serie.Fino);
    }

    /// <summary>Un giorno preciso, senza ripetizione: e' un appuntamento solo (prima restava "ogni giorno alle 10").</summary>
    [Theory]
    [MemberData(nameof(Modi))]
    public void UnGiornoPreciso_EUnAppuntamentoSolo(string modo)
    {
        using var s = Rifiutata(modo, "ogni giorno alle 8 prendo la pastiglia");
        s.Battuta(modo, "domani alle 10 vado dal dentista");
        Assert.True(s.UltimaRisposta == "Domani alle 10 devi andare dal dentista: giusto?", s.ToString());
        s.Battuta(modo, "sì");
        Assert.Empty(s.Arch.SerieVive());
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(Rip.Il(16, 12, 10), a.Inizio);
        Assert.Null(a.Serie);
    }

    /// <summary>La stessa frase col giorno giusto: mai di nuovo il giorno appena rifiutato, e mai una settimana saltata.</summary>
    [Theory]
    [InlineData("voce", "ogni martedì alle 9 ho la ginnastica", "Ogni martedì alle 9 hai la ginnastica, a cominciare da martedì 22 dicembre: giusto?", "FREQ=WEEKLY;BYDAY=TU")]
    [InlineData("nome", "ogni martedì alle 9 ho la ginnastica", "Ogni martedì alle 9 hai la ginnastica, a cominciare da martedì 22 dicembre: giusto?", "FREQ=WEEKLY;BYDAY=TU")]
    [InlineData("scritto", "ogni martedì alle 9 ginnastica", "Ogni martedì alle 9 hai la ginnastica, a cominciare da martedì 22 dicembre: giusto?", "FREQ=WEEKLY;BYDAY=TU")]
    [InlineData("voce", "ogni martedì alle 10 vado in piscina", "Ogni martedì alle 10 devi andare in piscina, a cominciare da martedì 22 dicembre: giusto?", "FREQ=WEEKLY;BYDAY=TU")]
    [InlineData("voce", "tutti i giovedì alle 9 ho la ginnastica", "Ogni giovedì alle 9 hai la ginnastica, a cominciare da giovedì 17 dicembre: giusto?", "FREQ=WEEKLY;BYDAY=TH")]
    [InlineData("voce", "ogni lunedì e giovedì alle 9 ho la ginnastica", "Ogni lunedì e giovedì alle 9 hai la ginnastica, a cominciare da giovedì 17 dicembre: giusto?", "FREQ=WEEKLY;BYDAY=MO,TH")]
    public void LaStessaFraseCorretta_IlGiornoNuovo(string modo, string frase, string conferma, string regola)
    {
        using var s = Rifiutata(modo);
        s.Battuta(modo, frase);
        Assert.True(s.UltimaRisposta == conferma, s.ToString());
        s.Battuta(modo, "sì");
        Assert.Equal(regola, Assert.Single(s.Arch.SerieVive()).Regola.Scritta());
    }

    /// <summary>Col nome, due volte di fila: non si resta chiusi nel giro "Ogni lunedì ... lunedì 28".</summary>
    [Fact]
    public void ColNome_DueNoDiFila_OgniVoltaLaFraseNuova()
    {
        using var s = Rifiutata("voce");
        s.Voce("ogni martedì alle 9 ho la ginnastica");
        Assert.True(s.UltimaRisposta == "Ogni martedì alle 9 hai la ginnastica, a cominciare da martedì 22 dicembre: giusto?", s.ToString());
        s.Risponde("no");
        Assert.True(s.UltimaRisposta == Ripetimelo, s.ToString());
        s.Voce("ogni mercoledì alle 9 ho la ginnastica");
        Assert.True(s.UltimaRisposta == "Ogni mercoledì alle 9 hai la ginnastica, a cominciare da domani: giusto?", s.ToString());
        Assert.Empty(s.Arch.SerieVive());
    }

    /// <summary>"Il 5 di ogni mese" rifiutato, "il 10 di ogni mese" ridetto senza il nome: prima restava zitto (quattro parole di
    /// fila uguali alla conferma di prima), e il "sì" dopo rispondeva "Ok!" senza segnare niente.</summary>
    [Fact]
    public void OgniMese_AltroNumero_NonRestaZitto()
    {
        using var s = Rifiutata("voce", "il 5 di ogni mese alle 10 pago l'affitto");
        s.Risponde("il 10 di ogni mese alle 10 pago l'affitto");
        Assert.True(s.UltimaRisposta == "Il 10 di ogni mese alle 10 devi pagare l'affitto, a cominciare da domenica 10 gennaio 2027: giusto?", s.ToString());
        s.Risponde("sì");
        Assert.Equal("pago l'affitto: FREQ=MONTHLY;BYMONTHDAY=10", s.Regole());
        Assert.Equal(Rip.Il(10, 1, 10, anno: 2027), Assert.Single(s.Arch.SerieVive()).Inizio);
    }

    /// <summary>La fine e l'inizio detti per quello rifiutato non passano alla frase nuova.</summary>
    [Theory]
    [InlineData("ogni lunedì alle 9 ho la ginnastica fino a marzo")]
    [InlineData("ogni lunedì alle 9 ho la ginnastica da gennaio")]
    [InlineData("da gennaio a marzo ogni lunedì alle 9 ho la ginnastica")]
    public void LaFineELInizioDiQuelloRifiutato_NonRestano(string prima)
    {
        using var s = Rifiutata("voce", prima);
        s.Risponde("ogni giorno alle 8 prendo la pastiglia");
        Assert.True(s.UltimaRisposta == "Ogni giorno alle 8 devi prendere la pastiglia, a cominciare da domani: giusto?", s.ToString());
        s.Risponde("sì");
        var serie = Assert.Single(s.Arch.SerieVive());
        Assert.Null(serie.Fino);
        Assert.Equal(Rip.Il(16, 12, 8), serie.Inizio);
    }

    /// <summary>Un pezzo solo corregge quel pezzo (come "no, ..." detto tutto insieme); il resto rimane.</summary>
    [Theory]
    [InlineData("la piscina", "Ogni lunedì alle 9 devi andare in piscina, a cominciare da lunedì 21 dicembre: giusto?")]
    [InlineData("alle 10", "Ogni lunedì alle 10 hai la ginnastica, a cominciare da lunedì 21 dicembre: giusto?")]
    [InlineData("la piscina alle 10", "Ogni lunedì alle 10 devi andare in piscina, a cominciare da lunedì 21 dicembre: giusto?")]
    [InlineData("ogni martedì", "Ogni martedì alle 9 hai la ginnastica, a cominciare da martedì 22 dicembre: giusto?")]
    [InlineData("il martedì", "Ogni martedì alle 9 hai la ginnastica, a cominciare da martedì 22 dicembre: giusto?")]
    [InlineData("tutti i giorni", "Ogni giorno alle 9 hai la ginnastica, a cominciare da domani: giusto?")]
    [InlineData("fino a marzo", "Ogni lunedì alle 9 hai la ginnastica, da lunedì 21 dicembre fino a mercoledì 31 marzo 2027: giusto?")]
    public void UnPezzoSolo_CorreggeQuello(string pezzo, string conferma)
    {
        using var s = Rifiutata("voce");
        s.Risponde(pezzo);
        Assert.True(s.UltimaRisposta == conferma, s.ToString());
        Assert.Empty(s.Arch.SerieVive());
    }

    [Theory]
    [InlineData("niente")]
    [InlineData("lascia stare")]
    public void Niente_LasciaStare(string risposta)
    {
        using var s = Rifiutata("voce");
        s.Risponde(risposta);
        Assert.True(s.UltimaRisposta == "Va bene, lascio stare. Ti serve altro?", s.ToString());
        s.Risponde("ogni martedì alle 9 ho la ginnastica");      // senza il nome, a "Ti serve altro?": non e' una risposta
        Assert.Empty(s.Arch.SerieVive());
        Assert.Empty(s.Arch.Tutti());
    }

    /// <summary>La stessa frase ridetta uguale (aveva detto no per sbaglio): la stessa proposta, e col sì si segna.</summary>
    [Fact]
    public void LaStessaFraseUguale_LaStessaProposta()
    {
        using var s = Rifiutata("voce");
        s.Risponde("ogni lunedì alle 9 ho la ginnastica");
        Assert.True(s.UltimaRisposta == Ginnastica, s.ToString());
        s.Risponde("sì");
        Assert.Equal("la ginnastica: FREQ=WEEKLY;BYDAY=MO", s.Regole());
    }

    // ------------------------------------------------------------------ dopo il no a un appuntamento da solo

    /// <summary>Anche dopo il no a un appuntamento da solo la frase ridetta puo' dire che si ripete: prima "ogni" si perdeva.</summary>
    [Theory]
    [InlineData("ogni martedì alle 9 ho la ginnastica")]
    [InlineData("ogni martedì")]
    [InlineData("tutti i martedì")]
    public void DaSolo_LaFraseRidettaDiceCheSiRipete(string frase)
    {
        using var s = new Simulatore();
        s.Voce("lunedì alle 9 ho la ginnastica");
        Assert.True(s.UltimaRisposta == "Lunedì 21 dicembre alle 9 hai la ginnastica: giusto?", s.ToString());
        s.Risponde("no");
        Assert.True(s.UltimaRisposta == Ripetimelo, s.ToString());
        s.Risponde(frase);
        Assert.True(s.UltimaRisposta == "Ogni martedì alle 9 hai la ginnastica, a cominciare da martedì 22 dicembre: giusto?", s.ToString());
        s.Risponde("sì");
        Assert.Equal("la ginnastica: FREQ=WEEKLY;BYDAY=TU", s.Regole());
        Assert.Equal(new[] { Rip.Il(22, 12, 9), Rip.Il(29, 12, 9) }, s.Volte("la ginnastica", 15));
    }

    /// <summary>Senza parole di ripetizione resta com'era: il pezzo detto corregge, il resto (l'ora) rimane.</summary>
    [Theory]
    [InlineData("martedì alle 9 ho la ginnastica", "Martedì 22 dicembre alle 9 hai la ginnastica: giusto?")]
    [InlineData("la piscina", "Lunedì 21 dicembre alle 9 devi andare in piscina: giusto?")]
    [InlineData("venerdì dal dottore", "Venerdì 18 dicembre alle 9 devi andare dal dottore: giusto?")]
    public void DaSolo_SenzaRipetizione_ComePrima(string frase, string conferma)
    {
        using var s = new Simulatore();
        s.Voce("lunedì alle 9 ho la ginnastica");
        s.Risponde("no");
        s.Risponde(frase);
        Assert.True(s.UltimaRisposta == conferma, s.ToString());
    }

    // ------------------------------------------------------------------ la voce di Ghiotto resta la sua

    /// <summary>La sua domanda risentita dal microfono ("che appuntamento è") non e' una risposta; e nel primo secondo e mezzo
    /// anche la conferma di prima risentita e' ancora la sua voce. Poi la frase del papa' vale.</summary>
    [Fact]
    public void LaSuaVoceRisentita_NonELaRisposta_PoiLaFraseDelPapaVale()
    {
        using var s = Rifiutata("voce");
        int detti = s.Detto.Count;
        s.Eco("ogni lunedì alle 9 hai la ginnastica a cominciare da lunedì 21 dicembre giusto");     // subito: la sua voce
        s.Eco("che appuntamento è");
        Assert.Equal(detti, s.Detto.Count);
        s.Passano(3);
        s.Dice("che appuntamento è", wake: false);                                                    // la sua domanda, anche dopo
        Assert.Empty(s.Arch.SerieVive());
        s.Risponde("ogni martedì alle 9 ho la ginnastica");
        Assert.True(s.UltimaRisposta == "Ogni martedì alle 9 hai la ginnastica, a cominciare da martedì 22 dicembre: giusto?", s.ToString());
    }

    /// <summary>Fuori da "ripetimelo" niente cambia: dopo "...: giusto?" la sua conferma risentita (anche dopo tre secondi)
    /// non e' un sì e non segna niente.</summary>
    [Fact]
    public void FuoriDaRipetimelo_LaConfermaRisentitaNonSegna()
    {
        using var s = new Simulatore();
        s.Voce("ogni lunedì alle 9 ho la ginnastica");
        Assert.True(s.UltimaRisposta == Ginnastica, s.ToString());
        s.Passano(3);
        s.Dice("ogni lunedì alle 9 hai la ginnastica a cominciare da lunedì 21 dicembre", wake: false);
        Assert.Empty(s.Arch.SerieVive());
        Assert.True(s.UltimaRisposta == Ginnastica, s.ToString());
    }
}
