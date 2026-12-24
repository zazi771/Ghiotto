using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// Revisione, RIP-1: due ore (o due cose) nella stessa frase che si ripete ("ogni giorno alle 8 e alle 20 devo prendere la
/// pastiglia") sono DUE impegni che si ripetono, detti tutti e due in una sola conferma e segnati insieme ("Ok, ne segno due"),
/// come fa gia' il dialogo degli appuntamenti da soli. Mai un nome con dentro la seconda ora ("20 devo prendere la pastiglia"),
/// mai un'ora persa in silenzio, mai il giovedi' all'ora del lunedi'.
/// </summary>
public class RevDueOreCheSiRipetonoTests
{
    public static IEnumerable<object[]> Modi() => RipetizioniCreazioneTests.Modi();
    static readonly DateTime Ora = new(2026, 12, 15, 10, 0, 0);   // martedi'
    const string MattinaESera = "Ogni giorno alle 8 devi prendere la pastiglia, a cominciare da domani, e alle 20 devi prendere la pastiglia, a cominciare da oggi: giusto?";
    const string Ridici = "Ok, allora forse ho capito male. Me lo ridici?";

    static string Serie(Simulatore s) => string.Join(" | ", s.Arch.SerieVive().OrderBy(x => x.Inizio.TimeOfDay).ThenBy(x => x.Id)
        .Select(x => $"{x.Titolo}: {x.Regola.Scritta()} {x.Inizio:dd/MM HH:mm}{(x.Fino is DateOnly f ? $" fino {f:dd/MM/yyyy}" : "")}"));

    // ------------------------------------------------------------------ due ore per la stessa cosa
    [Theory]
    [MemberData(nameof(Modi))]
    public void DueOrePerLaStessaCosa_SonoDueImpegniCheSiRipetono(string modo)
    {
        using var s = new Simulatore();
        s.Battuta(modo, "ogni giorno alle 8 e alle 20 devo prendere la pastiglia", prima: true);
        Assert.True(s.UltimaRisposta == MattinaESera, s.ToString());
        // prima del si' non c'e' niente
        Assert.Empty(s.Arch.SerieVive());
        Assert.Empty(s.Arch.Tutti());
        s.Battuta(modo, "sì");
        Assert.True(s.UltimaRisposta == "Ok, ne segno due: ogni giorno alle 8 devi prendere la pastiglia, e alle 20 devi prendere la pastiglia. Te li ricordo ogni volta mezz'ora prima! Ti serve altro?", s.ToString());
        Assert.Equal("prendere la pastiglia: FREQ=DAILY 16/12 08:00 | prendere la pastiglia: FREQ=DAILY 15/12 20:00", Serie(s));
        // tutte e due bussano: la sera di oggi, la mattina e la sera di domani...
        var volte = s.Arch.Tra(Ora, new DateTime(2026, 12, 18)).Where(a => !a.Cancellato).OrderBy(a => a.Inizio).Select(a => $"{a.Inizio:dd HH:mm} {a.PreavvisoMin}").ToList();
        Assert.Equal(new[] { "15 20:00 30", "16 08:00 30", "16 20:00 30", "17 08:00 30", "17 20:00 30" }, volte);
        // ...e nessun nome ha dentro un'ora
        Assert.DoesNotContain(s.Arch.Tutti(), a => a.Titolo.Any(char.IsDigit));
    }

    /// <summary>Gli altri modi di dirlo trovati dalla revisione, e quelli vicini: la stessa proposta.</summary>
    [Theory]
    [InlineData("voce", "tutti i giorni prendo la pastiglia alle 8 e alle 20")]
    [InlineData("voce", "ogni giorno prendo la pastiglia alle 8 di mattina e alle 8 di sera")]
    [InlineData("voce", "ogni giorno alle 8 di mattina e alle 8 di sera prendo la pastiglia")]
    [InlineData("voce", "ogni giorno alle 8 di mattina e di sera devo prendere la pastiglia")]
    [InlineData("voce", "ogni giorno prendo la pastiglia alle otto di mattina e di sera")]
    [InlineData("voce", "ogni giorno alle otto e alle venti devo prendere la pastiglia")]
    [InlineData("voce", "ogni giorno alle 8 e alle 20 la pastiglia")]
    [InlineData("voce", "ogni giorno alle 8 e poi alle 20 devo prendere la pastiglia")]
    [InlineData("voce", "ogni giorno devo prendere la pastiglia alle 8 e alle 20")]
    [InlineData("nome", "tutti i giorni alle 8 e alle 20 prendo la pastiglia")]
    [InlineData("scritto", "pastiglia ogni giorno alle 8 e alle 20")]
    [InlineData("scritto", "ogni giorno alle 8 e alle 20 pastiglia")]
    [InlineData("scritto", "pastiglia tutti i giorni alle 8, alle 20")]
    public void AltriModiDiDirlo_LaStessaProposta(string modo, string frase)
    {
        using var s = new Simulatore();
        s.Battuta(modo, frase, prima: true);
        Assert.True(s.UltimaRisposta == MattinaESera, s.ToString());
        s.Battuta(modo, "sì");
        var serie = s.Arch.SerieVive().OrderBy(x => x.Inizio.TimeOfDay).ToList();
        Assert.Equal(2, serie.Count);
        Assert.Equal(new[] { Rip.Il(16, 12, 8), Rip.Il(15, 12, 20) }, serie.Select(x => x.Inizio));
        Assert.All(serie, x => Assert.Equal("FREQ=DAILY", x.Regola.Scritta()));
        Assert.Equal(serie[0].Titolo, serie[1].Titolo);
        Assert.DoesNotContain(serie, x => x.Titolo.Any(char.IsDigit) || x.Titolo.Contains("sera") || x.Titolo.Contains("mattina"));
    }

    [Fact]
    public void LeMezzeOre_RestanoAttaccateAllaLoroOra()
    {
        using var s = new Simulatore();
        s.Voce("ogni giorno alle 8 e mezza e alle 20 e un quarto prendo la pastiglia");
        Assert.True(s.UltimaRisposta == "Ogni giorno alle 8 e mezza devi prendere la pastiglia, a cominciare da domani, e alle 20 e un quarto devi prendere la pastiglia, a cominciare da oggi: giusto?", s.ToString());
        s.Risponde("sì");
        Assert.Equal("prendo la pastiglia: FREQ=DAILY 16/12 08:30 | prendo la pastiglia: FREQ=DAILY 15/12 20:15", Serie(s));
    }

    // ------------------------------------------------------------------ ognuno la sua regola
    [Theory]
    [InlineData("voce", "ogni lunedì alle 9 e ogni giovedì alle 15 ho la fisioterapia")]
    [InlineData("nome", "ogni lunedì alle 9 e ogni giovedì alle 15 ho la fisioterapia")]
    [InlineData("scritto", "ogni lunedì alle 9 e ogni giovedì alle 15 ho la fisioterapia")]
    // il giorno detto da solo dopo "ogni lunedì ...", senza una cosa sua: un altro giorno della stessa ripetizione
    [InlineData("voce", "ogni lunedì alle 9 e giovedì alle 15 ho la fisioterapia")]
    [InlineData("voce", "ogni lunedì alle 9 e il giovedì alle 15 ho la fisioterapia")]
    [InlineData("voce", "tutti i lunedì alle 9 e tutti i giovedì alle 15 ho la fisioterapia")]
    public void OgnunoLaSuaRegola_IlGiovediNonFinisceAllOraDelLunedi(string modo, string frase)
    {
        using var s = new Simulatore();
        s.Battuta(modo, frase, prima: true);
        Assert.True(s.UltimaRisposta == "Ogni lunedì alle 9 hai la fisioterapia, a cominciare da lunedì 21 dicembre, e ogni giovedì alle 15 hai la fisioterapia, a cominciare da giovedì 17 dicembre: giusto?", s.ToString());
        s.Battuta(modo, "sì");
        Assert.True(s.UltimaRisposta == "Ok, ne segno due: ogni lunedì alle 9 hai la fisioterapia, e ogni giovedì alle 15 hai la fisioterapia. Te li ricordo ogni volta mezz'ora prima! Ti serve altro?", s.ToString());
        Assert.Equal("la fisioterapia: FREQ=WEEKLY;BYDAY=MO 21/12 09:00 | la fisioterapia: FREQ=WEEKLY;BYDAY=TH 17/12 15:00", Serie(s));
    }

    /// <summary>Piu' giorni alla stessa ora restano UN impegno, come prima.</summary>
    [Fact]
    public void PiuGiorniAllaStessaOra_RestaUnImpegnoSolo()
    {
        using var s = new Simulatore();
        s.Voce("ogni lunedì e giovedì alle 9 ho la ginnastica");
        Assert.True(s.UltimaRisposta == "Ogni lunedì e giovedì alle 9 hai la ginnastica, a cominciare da giovedì 17 dicembre: giusto?", s.ToString());
        s.Risponde("sì");
        Assert.Equal("la ginnastica: FREQ=WEEKLY;BYDAY=MO,TH 17/12 09:00", Serie(s));
    }

    [Fact]
    public void PiuGiorniAUnOraEUnAltroGiornoAUnAltra()
    {
        using var s = new Simulatore();
        s.Voce("ogni lunedì e mercoledì alle 9 e ogni venerdì alle 10 ho la ginnastica");
        Assert.True(s.UltimaRisposta == "Ogni lunedì e mercoledì alle 9 hai la ginnastica, a cominciare da domani, e ogni venerdì alle 10 hai la ginnastica, a cominciare da venerdì 18 dicembre: giusto?", s.ToString());
        s.Risponde("sì");
        Assert.Equal("la ginnastica: FREQ=WEEKLY;BYDAY=MO,WE 16/12 09:00 | la ginnastica: FREQ=WEEKLY;BYDAY=FR 18/12 10:00", Serie(s));
    }

    // ------------------------------------------------------------------ due cose diverse
    [Theory]
    [MemberData(nameof(Modi))]
    public void DueCoseDiverse_OgnunaLaSuaOra(string modo)
    {
        using var s = new Simulatore();
        s.Battuta(modo, "ogni giorno alle 8 prendo la pastiglia e alle 20 le gocce", prima: true);
        Assert.True(s.UltimaRisposta == "Ogni giorno alle 8 devi prendere la pastiglia, a cominciare da domani, e alle 20 devi prendere le gocce, a cominciare da oggi: giusto?", s.ToString());
        s.Battuta(modo, "sì");
        Assert.True(s.UltimaRisposta == "Ok, ne segno due: ogni giorno alle 8 devi prendere la pastiglia, e alle 20 devi prendere le gocce. Te li ricordo ogni volta mezz'ora prima! Ti serve altro?", s.ToString());
        Assert.Equal("prendo la pastiglia: FREQ=DAILY 16/12 08:00 | le gocce: FREQ=DAILY 15/12 20:00", Serie(s));
    }

    [Fact]
    public void DueCoseDiverse_NelloStessoGiornoDellaSettimana()
    {
        using var s = new Simulatore();
        s.Voce("ogni lunedì alle 9 vado alle terme e alle 15 dal dentista");
        Assert.True(s.UltimaRisposta == "Ogni lunedì alle 9 devi andare alle terme, e alle 15 devi andare dal dentista, a cominciare da lunedì 21 dicembre: giusto?", s.ToString());
        s.Risponde("sì");
        var serie = s.Arch.SerieVive().OrderBy(x => x.Inizio).ToList();
        Assert.Equal(new[] { Rip.Il(21, 12, 9), Rip.Il(21, 12, 15) }, serie.Select(x => x.Inizio));
        Assert.All(serie, x => Assert.Equal("FREQ=WEEKLY;BYDAY=MO", x.Regola.Scritta()));
    }

    /// <summary>Uno si ripete e l'altro ha il suo giorno: un impegno che si ripete e un appuntamento da solo.</summary>
    [Fact]
    public void UnoSiRipeteELAltroHaIlSuoGiorno()
    {
        using var s = new Simulatore();
        s.Voce("ogni giorno alle 8 prendo la pastiglia e domani alle 10 vado dal dentista");
        Assert.True(s.UltimaRisposta == "Ogni giorno alle 8 devi prendere la pastiglia, a cominciare da domani, e domani alle 10 devi andare dal dentista: giusto?", s.ToString());
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == "Ok, ne segno due: ogni giorno alle 8 devi prendere la pastiglia, e domani alle 10 devi andare dal dentista. Te li ricordo mezz'ora prima! Ti serve altro?", s.ToString());
        Assert.Equal("prendo la pastiglia: FREQ=DAILY 16/12 08:00", Serie(s));
        var dentista = Assert.Single(s.Arch.Tutti(), a => a.Serie == null);
        Assert.Equal(Rip.Il(16, 12, 10), dentista.Inizio);
    }

    /// <summary>Col nome di una cosa sua, il giorno detto dopo e' un appuntamento di quel giorno (la conferma lo dice chiaro).</summary>
    [Fact]
    public void IlGiornoConLaSuaCosa_EUnAppuntamentoDiQuelGiorno()
    {
        using var s = new Simulatore();
        s.Voce("ogni lunedì alle 9 ho la ginnastica e giovedì alle 15 il dentista");
        Assert.True(s.UltimaRisposta == "Ogni lunedì alle 9 hai la ginnastica, a cominciare da lunedì 21 dicembre, e giovedì 17 dicembre alle 15 devi andare dal dentista: giusto?", s.ToString());
    }

    // ------------------------------------------------------------------ tre ore
    [Theory]
    [InlineData("ogni giorno devo prendere la pastiglia alle 8, alle 14 e alle 20")]
    [InlineData("ogni giorno devo prendere la pastiglia alle 8 alle 14 e alle 20")]             // a voce le virgole non ci sono
    [InlineData("ogni giorno devo prendere la pastiglia alle otto alle quattordici e alle venti")]
    [InlineData("ogni giorno alle 8, alle 14 e alle 20 devo prendere la pastiglia")]
    public void TreOre_TreImpegni(string frase)
    {
        using var s = new Simulatore();
        s.Voce(frase);
        Assert.True(s.UltimaRisposta == "Ogni giorno alle 8 devi prendere la pastiglia, a cominciare da domani, alle 14 devi prendere la pastiglia, a cominciare da oggi, e alle 20 devi prendere la pastiglia, a cominciare da oggi: giusto?", s.ToString());
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == "Ok, ne segno tre: ogni giorno alle 8 devi prendere la pastiglia, alle 14 devi prendere la pastiglia, e alle 20 devi prendere la pastiglia. Te li ricordo ogni volta mezz'ora prima! Ti serve altro?", s.ToString());
        Assert.Equal("prendere la pastiglia: FREQ=DAILY 16/12 08:00 | prendere la pastiglia: FREQ=DAILY 15/12 14:00 | prendere la pastiglia: FREQ=DAILY 15/12 20:00", Serie(s));
    }

    // ------------------------------------------------------------------ da quando, fino a quando, quanto prima
    [Fact]
    public void LaFineDettaUnaVolta_ValePerTuttiEDue()
    {
        using var s = new Simulatore();
        s.Voce("ogni giorno alle 8 e alle 20 devo prendere la pastiglia fino a marzo");
        Assert.True(s.UltimaRisposta == "Ogni giorno alle 8 devi prendere la pastiglia, da domani fino a mercoledì 31 marzo 2027, e alle 20 devi prendere la pastiglia, da oggi fino a mercoledì 31 marzo 2027: giusto?", s.ToString());
        s.Risponde("sì");
        Assert.Equal("prendere la pastiglia: FREQ=DAILY 16/12 08:00 fino 31/03/2027 | prendere la pastiglia: FREQ=DAILY 15/12 20:00 fino 31/03/2027", Serie(s));
    }

    [Fact]
    public void PerDueSettimane_OgnunoLeSueQuattordiciVolte()
    {
        using var s = new Simulatore();
        s.Voce("ogni giorno alle 8 e alle 20 devo prendere la pastiglia per due settimane");
        Assert.True(s.UltimaRisposta == "Ogni giorno alle 8 devi prendere la pastiglia, da domani fino a martedì 29 dicembre, e alle 20 devi prendere la pastiglia, da oggi fino a lunedì 28 dicembre: giusto?", s.ToString());
        s.Risponde("sì");
        Assert.Equal("prendere la pastiglia: FREQ=DAILY 16/12 08:00 fino 29/12/2026 | prendere la pastiglia: FREQ=DAILY 15/12 20:00 fino 28/12/2026", Serie(s));
    }

    [Theory]
    [InlineData("da lunedì ogni giorno alle 8 e alle 20 devo prendere la pastiglia")]
    [InlineData("ogni giorno alle 8 e alle 20 devo prendere la pastiglia da lunedì")]
    public void LInizioDettoUnaVolta_ValePerTuttiEDue_ESiDiceUnaVoltaSola(string frase)
    {
        using var s = new Simulatore();
        s.Voce(frase);
        Assert.True(s.UltimaRisposta == "Ogni giorno alle 8 devi prendere la pastiglia, e alle 20 devi prendere la pastiglia, a cominciare da lunedì 21 dicembre: giusto?", s.ToString());
        s.Risponde("sì");
        Assert.Equal("prendere la pastiglia: FREQ=DAILY 21/12 08:00 | prendere la pastiglia: FREQ=DAILY 21/12 20:00", Serie(s));
    }

    [Fact]
    public void IlGiornoCheNonTornaColNumero_SiChiedeUnaVoltaPerTuttiEDue()
    {
        using var s = new Simulatore();
        s.Voce("da lunedì 22 ogni giorno alle 8 e alle 20 devo prendere la pastiglia");
        Assert.True(s.UltimaRisposta == "Lunedì 21 o martedì 22?", s.ToString());
        s.Risponde("martedì");
        Assert.True(s.UltimaRisposta == "Ogni giorno alle 8 devi prendere la pastiglia, e alle 20 devi prendere la pastiglia, a cominciare da martedì 22 dicembre: giusto?", s.ToString());
    }

    [Fact]
    public void IlPromemoriaDettoUnaVolta_ValePerTuttiEDue()
    {
        using var s = new Simulatore();
        s.Voce("ogni giorno alle 8 e alle 20 devo prendere la pastiglia, avvisami 10 minuti prima");
        Assert.True(s.UltimaRisposta == MattinaESera, s.ToString());
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == "Ok, ne segno due: ogni giorno alle 8 devi prendere la pastiglia, e alle 20 devi prendere la pastiglia. Te li ricordo ogni volta 10 minuti prima! Ti serve altro?", s.ToString());
        Assert.All(s.Arch.SerieVive(), x => Assert.Equal(10, x.PreavvisoMin));
        Assert.All(s.Arch.Tra(Ora, Ora.AddDays(2)), a => Assert.Equal(10, a.PreavvisoMin));
    }

    /// <summary>La prima volta e' tra dieci minuti: per quella il promemoria di mezz'ora prima e' gia' passato, si avvisa all'ora giusta.</summary>
    [Fact]
    public void LaPrimaVoltaVicinissima_BussaAllOraGiusta()
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 19, 50, 0));
        s.Voce("ogni giorno alle 8 e alle 20 devo prendere la pastiglia");
        Assert.True(s.UltimaRisposta == MattinaESera, s.ToString());
        s.Risponde("sì");
        var stasera = Assert.Single(s.Arch.DelGiorno(new DateOnly(2026, 12, 15)));
        Assert.Equal(Rip.Il(15, 12, 20), stasera.Inizio);
        Assert.Equal(0, stasera.PreavvisoMin);
        Assert.All(s.Arch.DelGiorno(new DateOnly(2026, 12, 16)), a => Assert.Equal(30, a.PreavvisoMin));
    }

    // ------------------------------------------------------------------ di mattina o di sera
    [Theory]
    [InlineData("di mattina", "Ogni giorno alle 5 devi prendere la pastiglia, e alle 8 devi prendere la pastiglia, a cominciare da domani: giusto?", "05:00", "08:00")]
    [InlineData("di sera", "Ogni giorno alle 17 devi prendere la pastiglia, a cominciare da oggi, e alle 8 devi prendere la pastiglia, a cominciare da domani: giusto?", "08:00", "17:00")]
    public void UnOraIncerta_SiChiedeComeSempre(string risposta, string proposta, string prima, string seconda)
    {
        using var s = new Simulatore();
        s.Voce("ogni giorno alle 5 e alle 8 devo prendere la pastiglia");
        Assert.True(s.UltimaRisposta == "Di mattina o di sera?", s.ToString());
        s.Risponde(risposta);
        Assert.True(s.UltimaRisposta == proposta, s.ToString());
        s.Risponde("sì");
        Assert.Equal(new[] { prima, seconda }, s.Arch.SerieVive().Select(x => x.Inizio.ToString("HH:mm")).OrderBy(x => x));
    }

    /// <summary>La mattina o la sera detta una volta vale per tutte e due le ore incerte (come per due appuntamenti da soli).</summary>
    [Theory]
    [InlineData("di sera", "Ogni giorno alle 18 devi prendere la pastiglia, e alle 19 devi prendere la pastiglia, a cominciare da oggi: giusto?")]
    [InlineData("di mattina", "Ogni giorno alle 6 devi prendere la pastiglia, e alle 7 devi prendere la pastiglia, a cominciare da domani: giusto?")]
    public void DueOreIncerte_UnaDomandaSola(string risposta, string proposta)
    {
        using var s = new Simulatore();
        s.Voce("ogni giorno alle 6 e alle 7 devo prendere la pastiglia");
        Assert.True(s.UltimaRisposta == "Di mattina o di sera?", s.ToString());
        s.Risponde(risposta);
        Assert.True(s.UltimaRisposta == proposta, s.ToString());
    }

    // ------------------------------------------------------------------ no, correzioni, gia' segnati
    [Theory]
    [MemberData(nameof(Modi))]
    public void No_NonSegnaNiente_EFaRidire(string modo)
    {
        using var s = new Simulatore();
        s.Dialogo(modo, "ogni giorno alle 8 e alle 20 devo prendere la pastiglia", "no");
        Assert.True(s.UltimaRisposta == Ridici, s.ToString());
        Assert.Empty(s.Arch.SerieVive());
        // la frase ridetta (anche senza il nome: e' la risposta alla sua domanda) si capisce da capo
        s.Battuta(modo, "ogni giorno alle 8 e alle 21 devo prendere la pastiglia");
        Assert.True(s.UltimaRisposta == "Ogni giorno alle 8 devi prendere la pastiglia, a cominciare da domani, e alle 21 devi prendere la pastiglia, a cominciare da oggi: giusto?", s.ToString());
        s.Battuta(modo, "sì");
        Assert.Equal("prendere la pastiglia: FREQ=DAILY 16/12 08:00 | prendere la pastiglia: FREQ=DAILY 15/12 21:00", Serie(s));
    }

    /// <summary>La stessa frase ridetta uguale somiglia per forza alla conferma detta prima del no: non e' la voce di Ghiotto.</summary>
    [Theory]
    [MemberData(nameof(Modi))]
    public void No_ELaStessaFraseRidetta_NonRestaZitto(string modo)
    {
        using var s = new Simulatore();
        s.Dialogo(modo, "ogni giorno alle 8 e alle 20 devo prendere la pastiglia", "no", "ogni giorno alle 8 e alle 20 devo prendere la pastiglia");
        Assert.True(s.UltimaRisposta == MattinaESera, s.ToString());
    }

    /// <summary>Una correzione non dice di quale dei due: si fa ridire (come per due appuntamenti da soli), e non si segna niente.</summary>
    [Theory]
    [InlineData("no, alle 9")]
    [InlineData("no, ogni lunedì")]
    [InlineData("no, le gocce")]
    public void UnaCorrezione_FaRidire(string correzione)
    {
        using var s = new Simulatore();
        s.Voce("ogni giorno alle 8 e alle 20 devo prendere la pastiglia").Risponde(correzione);
        Assert.True(s.UltimaRisposta == Ridici, s.ToString());
        Assert.Empty(s.Arch.SerieVive());
        s.Risponde("ogni giorno alle 9 e alle 20 devo prendere la pastiglia").Risponde("sì");
        Assert.Equal("prendere la pastiglia: FREQ=DAILY 16/12 09:00 | prendere la pastiglia: FREQ=DAILY 15/12 20:00", Serie(s));
    }

    [Theory]
    [InlineData("niente")]
    [InlineData("lascia stare")]
    public void DopoIlNo_Rinuncia(string rinuncia)
    {
        using var s = new Simulatore();
        s.Voce("ogni giorno alle 8 e alle 20 devo prendere la pastiglia").Risponde("no").Risponde(rinuncia);
        Assert.True(s.UltimaRisposta == "Va bene, lascio stare. Ti serve altro?", s.ToString());
        Assert.Empty(s.Arch.SerieVive());
    }

    [Fact]
    public void NoLasciaStare_Rinuncia()
    {
        using var s = new Simulatore();
        s.Voce("ogni giorno alle 8 e alle 20 devo prendere la pastiglia").Risponde("no lascia stare");
        Assert.True(s.UltimaRisposta == "Va bene, lascio stare. Ti serve altro?", s.ToString());
        Assert.Empty(s.Arch.SerieVive());
    }

    /// <summary>Dopo il no, un'altra richiesta si fa come sempre.</summary>
    [Fact]
    public void DopoIlNo_UnAltraRichiesta()
    {
        using var s = new Simulatore();
        s.Voce("ogni giorno alle 8 e alle 20 devo prendere la pastiglia").Risponde("no").Voce("che impegni ho domani");
        Assert.True(s.UltimaRisposta == "Domani non hai impegni. Ti serve altro?", s.ToString());
    }

    [Fact]
    public void DettiDueVolte_LiHaGiaSegnati()
    {
        using var s = new Simulatore();
        s.Voce("ogni giorno alle 8 e alle 20 devo prendere la pastiglia").Risponde("sì");
        s.Voce("ogni giorno alle 8 e alle 20 devo prendere la pastiglia");
        Assert.True(s.UltimaRisposta == "Questi li avevo già segnati: ogni giorno alle 8 devi prendere la pastiglia, e alle 20 devi prendere la pastiglia. Ti serve altro?", s.ToString());
        Assert.Equal(2, s.Arch.SerieVive().Count);
    }

    /// <summary>Quello della mattina c'e' gia': resta da segnare solo quello della sera, col suo giro di sempre.</summary>
    [Fact]
    public void UnoCEGia_SiProponeSoloLAltro()
    {
        using var s = new Simulatore();
        s.Serie("prendere la pastiglia", Rip.OgniGiorno, new DateTime(2026, 12, 1, 8, 0, 0));
        s.Voce("ogni giorno alle 8 e alle 20 devo prendere la pastiglia");
        Assert.True(s.UltimaRisposta == "Ogni giorno alle 20 devi prendere la pastiglia, a cominciare da oggi: giusto?", s.ToString());
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == "Ok! Ogni giorno alle 20 devi prendere la pastiglia. Te lo ricordo ogni volta mezz'ora prima! Ti serve altro?", s.ToString());
        Assert.Equal(2, s.Arch.SerieVive().Count);
    }

    /// <summary>La stessa ora detta due volte e' un impegno solo.</summary>
    [Fact]
    public void LaStessaOraDueVolte_EUnoSolo()
    {
        using var s = new Simulatore();
        s.Voce("ogni giorno alle 8 e alle 8 devo prendere la pastiglia");
        Assert.True(s.UltimaRisposta == "Ogni giorno alle 8 devi prendere la pastiglia, a cominciare da domani: giusto?", s.ToString());
    }

    // ------------------------------------------------------------------ quello che resta un impegno solo
    [Theory]
    [InlineData("ogni giorno alle 8 e mezza prendo la pastiglia", "Ogni giorno alle 8 e mezza devi prendere la pastiglia, a cominciare da domani: giusto?")]
    [InlineData("ogni giorno alle 8 e 30 prendo la pastiglia", "Ogni giorno alle 8 e mezza devi prendere la pastiglia, a cominciare da domani: giusto?")]
    [InlineData("ogni sabato alle 20 cena con Mario e Luisa", "Ogni sabato alle 20 hai cena con mario e luisa, a cominciare da sabato 19 dicembre: giusto?")]
    [InlineData("ogni lunedì alle 9 vado alle terme", "Ogni lunedì alle 9 devi andare alle terme, a cominciare da lunedì 21 dicembre: giusto?")]
    [InlineData("ogni lunedì ho la ginnastica dalle 9 alle 11", "Ogni lunedì alle 9 hai la ginnastica, a cominciare da lunedì 21 dicembre: giusto?")]
    public void UnOraSola_RestaUnImpegnoSolo(string frase, string proposta)
    {
        using var s = new Simulatore();
        s.Voce(frase);
        Assert.True(s.UltimaRisposta == proposta, s.ToString());
        s.Risponde("sì");
        Assert.Single(s.Arch.SerieVive());
    }

    [Fact]
    public void DalleAlle_NonSonoDueOre_ELaDurataResta()
    {
        using var s = new Simulatore();
        s.Voce("ogni lunedì ho la ginnastica dalle 9 alle 11").Risponde("sì");
        var serie = Assert.Single(s.Arch.SerieVive());
        Assert.Equal(Rip.Il(21, 12, 9), serie.Inizio);
        Assert.Equal(120, serie.DurataMin);
    }

    [Fact]
    public void DueVolteNelloStessoGiorno_OgnunaLaSuaDurata()
    {
        using var s = new Simulatore();
        s.Voce("ogni lunedì dalle 9 alle 11 e dalle 15 alle 17 ho la ginnastica");
        Assert.True(s.UltimaRisposta == "Ogni lunedì alle 9 hai la ginnastica, e alle 15 hai la ginnastica, a cominciare da lunedì 21 dicembre: giusto?", s.ToString());
        s.Risponde("sì");
        var serie = s.Arch.SerieVive().OrderBy(x => x.Inizio).ToList();
        Assert.Equal(new[] { Rip.Il(21, 12, 9), Rip.Il(21, 12, 15) }, serie.Select(x => x.Inizio));
        Assert.All(serie, x => Assert.Equal(120, x.DurataMin));
    }

    /// <summary>Piu' ore ma manca il giorno della settimana: non si segna niente di storpiato, si fa ridire.</summary>
    [Fact]
    public void PiuOreMaNonSiCapisconoTutti_SiFaRidire()
    {
        using var s = new Simulatore();
        s.Voce("ogni settimana alle 9 e alle 15 ho la fisioterapia");
        Assert.True(s.UltimaRisposta == "Scusa, non ho capito. Me lo ripeti?", s.ToString());
        Assert.Empty(s.Arch.SerieVive());
        Assert.Empty(s.Arch.Tutti());
    }

    // ------------------------------------------------------------------ due appuntamenti da soli: come prima
    [Fact]
    public void DueAppuntamentiDaSoli_ComePrima()
    {
        using var s = new Simulatore();
        s.Voce("domani alle 8 e alle 20 devo prendere la pastiglia");
        Assert.True(s.UltimaRisposta == "Domani alle 8 devi prendere la pastiglia, e alle 20 devi prendere la pastiglia: giusto?", s.ToString());
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == "Ok, ne segno due: domani alle 8 devi prendere la pastiglia, e alle 20 devi prendere la pastiglia. Te li ricordo mezz'ora prima! Ti serve altro?", s.ToString());
        Assert.Empty(s.Arch.SerieVive());
        Assert.Equal(new[] { Rip.Il(16, 12, 8), Rip.Il(16, 12, 20) }, s.Arch.Tutti().Select(a => a.Inizio).OrderBy(x => x));
    }

    /// <summary>Anche per due appuntamenti da soli "Me lo ridici?" e' una domanda sua: la frase ridetta senza il nome si capisce.</summary>
    [Fact]
    public void DueAppuntamentiDaSoli_DopoIlNo_LaFraseRidettaSenzaNome()
    {
        using var s = new Simulatore();
        s.Voce("domani alle 8 e alle 20 devo prendere la pastiglia").Risponde("no");
        Assert.True(s.UltimaRisposta == Ridici, s.ToString());
        s.Risponde("domani alle 8 e alle 21 devo prendere la pastiglia");
        Assert.True(s.UltimaRisposta == "Domani alle 8 devi prendere la pastiglia, e alle 21 devi prendere la pastiglia: giusto?", s.ToString());
        s.Risponde("sì");
        Assert.Equal(new[] { Rip.Il(16, 12, 8), Rip.Il(16, 12, 21) }, s.Arch.Tutti().Select(a => a.Inizio).OrderBy(x => x));
    }

    // ------------------------------------------------------------------ la riga della barra
    [Theory]
    [InlineData("pastiglia ogni giorno alle 8 e alle 20", "Segna nel calendario: pastiglia, ogni giorno alle 8 e alle 20")]
    [InlineData("ogni giorno alle 8 e alle 20 pastiglia", "Segna nel calendario: pastiglia, ogni giorno alle 8 e alle 20")]
    [InlineData("ogni giorno alle 8 pastiglia e alle 20 gocce", "Segna nel calendario: pastiglia, ogni giorno alle 8 e gocce, alle 20")]
    [InlineData("fisioterapia ogni lunedì alle 9 e ogni giovedì alle 15", "Segna nel calendario: fisioterapia, ogni lunedì alle 9 e ogni giovedì alle 15")]
    [InlineData("pastiglia ogni giorno alle 8, alle 14 e alle 20", "Segna nel calendario: pastiglia, ogni giorno alle 8, alle 14 e alle 20")]
    [InlineData("pastiglia ogni giorno alle 8 e alle 20 fino a marzo", "Segna nel calendario: pastiglia, ogni giorno alle 8 e alle 20, fino a mercoledì 31 marzo 2027")]
    [InlineData("pastiglia ogni giorno alle 8 e alle 20 da lunedì", "Segna nel calendario: pastiglia, ogni giorno alle 8 e alle 20, da lunedì 21 dicembre")]
    // l'ora da chiarire resta com'e' scritta (Invio chiede "Di mattina o di sera?")
    [InlineData("pastiglia ogni giorno alle 5 e alle 8", "Segna nel calendario: pastiglia, ogni giorno alle 5 e alle 8")]
    // un impegno solo: come prima
    [InlineData("ginnastica ogni lunedì alle 9", "Segna nel calendario: ginnastica, ogni lunedì alle 9")]
    [InlineData("ginnastica ogni lunedì e giovedì alle 9", "Segna nel calendario: ginnastica, ogni lunedì e giovedì alle 9")]
    [InlineData("ginnastica ogni lunedì dalle 9 alle 11", "Segna nel calendario: ginnastica, ogni lunedì alle 9")]
    // due appuntamenti da soli scritti insieme: la riga li dice tutti e due (prima "pastiglia 20, domani alle 8")
    [InlineData("pastiglia domani alle 8 e alle 20", "Segna nel calendario: pastiglia, domani alle 8 e alle 20")]
    [InlineData("dentista domani alle 10 e farmacia venerdì alle 16", "Segna nel calendario: dentista, domani alle 10 e farmacia, venerdì 18 dicembre alle 16")]
    public void LaRigaDellaBarra_LiDiceTutti(string scritto, string riga)
    {
        var c = Interprete.AppuntamentoScritto(scritto, Ora);
        Assert.NotNull(c);
        Assert.Equal(riga, Cervello.RigaCalendario(c!, Ora));
    }

    /// <summary>La riga e Invio dicono la stessa cosa: scritta la frase e premuto Invio si arriva ai due impegni.</summary>
    [Fact]
    public void LaRigaEInvio_VannoDAccordo()
    {
        using var s = new Simulatore();
        s.Scrive("pastiglia ogni giorno alle 8 e alle 20");
        Assert.True(s.UltimaRisposta == MattinaESera, s.ToString());
        s.Scrive("sì");
        Assert.Equal("pastiglia: FREQ=DAILY 16/12 08:00 | pastiglia: FREQ=DAILY 15/12 20:00", Serie(s));
    }
}
