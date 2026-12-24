using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

// Le tre decisioni sulla creazione degli appuntamenti:
//   1) prima di segnare un appuntamento NUOVO Ghiotto lo ripete sempre e chiede "giusto?": lo segna solo dopo un sì;
//   2) un'ora dall'una alle sette detta senza mattina/sera: chiede "Di mattina o di sera?" prima del "giusto?";
//   4) giorno della settimana e numero che non vanno d'accordo ("lunedì 22" quando il 22 è martedì): chiede "Lunedì 21 o martedì 22?".
// L'ordine delle domande per una frase: quello che manca (cosa, giorno, ora) -> quale giorno -> mattina o sera -> "giusto?".

/// <summary>I dubbi li trova chi legge la data (DataOra): qui senza dialogo, solo la frase e quello che se ne capisce.</summary>
public class DubbiNellaDataTests
{
    static readonly DateTime Ora = new(2026, 12, 15, 10, 0, 0);     // martedì

    public static IEnumerable<object[]> OreIncerte()
    {
        string[] parole = { "", "una", "due", "tre", "quattro", "cinque", "sei", "sette", "otto" };
        for (int h = 1; h <= 7; h++)
        {
            var alle = h == 1 ? "all'1" : $"alle {h}";
            var alleParola = h == 1 ? "all'una" : $"alle {parole[h]}";
            yield return new object[] { $"domani {alle} ho il dentista", h, 0 };
            yield return new object[] { $"domani {alleParola} ho il dentista", h, 0 };
            yield return new object[] { $"domani {alle} e mezza ho il dentista", h, 30 };
            yield return new object[] { $"domani {alleParola} e un quarto ho il dentista", h, 15 };
            yield return new object[] { $"segna il dentista domani {alle}", h, 0 };
            yield return new object[] { $"ricordami domani {alle} di chiamare Mario", h, 0 };
            // "alle 5 meno un quarto" sono le 4 e 45 ("le otto meno un quarto" resta di mattina, come prima: sotto)
            if (h <= 6) yield return new object[] { $"domani alle {parole[h + 1]} meno un quarto ho il dentista", h, 45 };
        }
        yield return new object[] { "domani verso le 5 ho il dentista", 5, 0 };
        yield return new object[] { "domani alle ore 4 ho il dentista", 4, 0 };
        yield return new object[] { "domani alle 6.30 ho il dentista", 6, 30 };
        yield return new object[] { "domani alle 7 e 20 ho il dentista", 7, 20 };
        yield return new object[] { "giovedì alle 5 e mezza devo andare dal medico", 5, 30 };
    }

    /// <summary>Dall'una alle sette senza dire se di mattina o di sera: l'ora proposta è quella del pomeriggio, ma è segnata come incerta.</summary>
    [Theory]
    [MemberData(nameof(OreIncerte))]
    public void DallUnaAlleSette_SenzaParteDelGiorno_LOraEIncerta(string frase, int h, int m)
    {
        var d = DataOra.Trova(frase, Ora)!;
        Assert.True(d.HaOra, frase);
        Assert.True(d.OraIncerta, $"\"{frase}\": l'ora doveva essere incerta");
        Assert.Equal(new TimeSpan(h + 12, m, 0), d.Quando.TimeOfDay);
    }

    /// <summary>La parte del giorno detta (in tutti i modi che già si capivano), l'ora a 24 ore o con lo zero davanti: nessun dubbio.</summary>
    [Theory]
    [InlineData("domani alle 5 di mattina ho il dentista", 5, 0)]
    [InlineData("domani alle 5 del mattino ho il dentista", 5, 0)]
    [InlineData("domani mattina alle 5 ho il dentista", 5, 0)]
    [InlineData("domattina alle 6 ho il dentista", 6, 0)]
    [InlineData("stamattina alle 7 ho il dentista", 7, 0)]
    [InlineData("domani alle 5 di sera ho il dentista", 17, 0)]
    [InlineData("domani sera alle 7 ho il dentista", 19, 0)]
    [InlineData("stasera alle 7 ho il dentista", 19, 0)]
    [InlineData("domani alle 3 del pomeriggio ho il dentista", 15, 0)]
    [InlineData("domani pomeriggio alle 3 ho il dentista", 15, 0)]
    [InlineData("domani alle 4 e mezza di pomeriggio ho il dentista", 16, 30)]
    [InlineData("domani alle 2 di notte ho il volo", 2, 0)]
    [InlineData("stanotte alle 2 ho il volo", 2, 0)]
    [InlineData("domani alle 17 ho il dentista", 17, 0)]
    [InlineData("domani alle 13 ho il dentista", 13, 0)]
    [InlineData("domani alle 23 ho il dentista", 23, 0)]
    [InlineData("domani alle 15:30 ho il dentista", 15, 30)]
    [InlineData("domani alle 05:30 ho il dentista", 5, 30)]
    [InlineData("domani alle 07:00 ho il dentista", 7, 0)]
    [InlineData("domani alle 07 ho il dentista", 7, 0)]
    public void ParteDelGiornoDetta_OAVentiquattrOre_NessunDubbio(string frase, int h, int m)
    {
        var d = DataOra.Trova(frase, Ora)!;
        Assert.False(d.OraIncerta, $"\"{frase}\": qui l'ora è chiara");
        Assert.Equal(new TimeSpan(h, m, 0), d.Quando.TimeOfDay);
    }

    /// <summary>Dalle otto a mezzogiorno resta tutto com'era (di mattina, senza dubbi), anche "le otto meno un quarto".</summary>
    [Theory]
    [InlineData("domani alle 8 ho il dentista", 8, 0)]
    [InlineData("domani alle 9 ho il dentista", 9, 0)]
    [InlineData("domani alle 10 e mezza ho il dentista", 10, 30)]
    [InlineData("domani alle 11 ho il dentista", 11, 0)]
    [InlineData("domani alle 12 ho il dentista", 12, 0)]
    [InlineData("domani a mezzogiorno ho il dentista", 12, 0)]
    [InlineData("domani alle otto meno un quarto ho il dentista", 7, 45)]
    [InlineData("domani alle otto meno dieci ho il treno", 7, 50)]
    public void DalleOttoInPoi_ComePrima(string frase, int h, int m)
    {
        var d = DataOra.Trova(frase, Ora)!;
        Assert.False(d.OraIncerta, frase);
        Assert.Equal(new TimeSpan(h, m, 0), d.Quando.TimeOfDay);
    }

    /// <summary>Le parole che già decidevano la parte del giorno continuano a deciderla da sole (sveglia, prelievo, treno, cena...).</summary>
    [Theory]
    [InlineData("domani metti la sveglia alle 6", 6)]
    [InlineData("domani alle 7 ho il prelievo", 7)]
    [InlineData("domani alle 6 parte il treno", 6)]
    [InlineData("domani alle 7 cena da Mario", 19)]
    [InlineData("sabato alle 6 cinema con Anna", 18)]
    public void ParoleCheDiconoLaParteDelGiorno_NessunDubbio(string frase, int h)
    {
        var d = DataOra.Trova(frase, Ora)!;
        Assert.False(d.OraIncerta, frase);
        Assert.Equal(h, d.Quando.Hour);
    }

    /// <summary>Una durata non è un'ora del giorno: "tra 5 ore" non ha niente di incerto.</summary>
    [Theory]
    [InlineData("tra 5 ore devo prendere la pastiglia")]
    [InlineData("fra 3 ore chiama Luigi")]
    [InlineData("tra 2 giorni ho il dentista")]
    public void Durate_NessunDubbio(string frase) => Assert.False(DataOra.Trova(frase, Ora)!.OraIncerta, frase);

    // ---- giorno della settimana e numero

    static (DateOnly perNome, DateOnly perNumero)? Due(string frase, DateTime ora) => DataOra.DueGiorni(DataOra.Trova(frase, ora)!, ora);

    /// <summary>"lunedì 22" quando il 22 è martedì: i due giorni tra cui scegliere (il lunedì più vicino a quel numero, e il 22).</summary>
    [Theory]
    // giovedì 17 dicembre 2026, ore 10
    [InlineData("2026-12-17 10:00", "lunedì 22 ho il dentista", "2026-12-21", "2026-12-22")]
    [InlineData("2026-12-17 10:00", "lunedì 22 alle 10 ho il dentista", "2026-12-21", "2026-12-22")]
    [InlineData("2026-12-17 10:00", "mercoledì 22 ho il dentista", "2026-12-23", "2026-12-22")]
    [InlineData("2026-12-17 10:00", "venerdì 22 ho il dentista", "2026-12-25", "2026-12-22")]
    [InlineData("2026-12-17 10:00", "sabato 22 ho il dentista", "2026-12-19", "2026-12-22")]
    // il giorno per nome è quello più vicino a quel numero, anche se è nella settimana prima: "domenica 21" (il 21 è lunedì)
    // è uno sbaglio di un giorno, tra domenica 20 e lunedì 21 (non la domenica 27)
    [InlineData("2026-12-17 10:00", "domenica 21 ho il dentista", "2026-12-20", "2026-12-21")]
    [InlineData("2026-12-17 10:00", "domenica 22 ho il dentista", "2026-12-20", "2026-12-22")]
    // il mese detto: è il 22 di quel mese (gennaio 2027: il 22 è venerdì)
    [InlineData("2026-12-17 10:00", "lunedì 22 dicembre ho il dentista", "2026-12-21", "2026-12-22")]
    [InlineData("2026-12-17 10:00", "lunedì 22 gennaio ho il dentista", "2027-01-25", "2027-01-22")]
    [InlineData("2026-12-17 10:00", "giovedì 22 gennaio ho il dentista", "2027-01-21", "2027-01-22")]
    // a cavallo del mese e dell'anno: il primo gennaio 2027 è venerdì, il giovedì più vicino è il 31 dicembre
    [InlineData("2026-12-15 10:00", "giovedì 1 ho il dentista", "2026-12-31", "2027-01-01")]
    [InlineData("2026-12-15 10:00", "sabato 31 ho il dentista", "2027-01-02", "2026-12-31")]
    [InlineData("2026-12-15 10:00", "lunedì 2 gennaio ho il dentista", "2027-01-04", "2027-01-02")]
    // il giorno per nome più vicino è già passato: è quello della settimana dopo (tutti e due devono ancora venire)
    [InlineData("2026-12-17 10:00", "mercoledì 18 ho il dentista", "2026-12-23", "2026-12-18")]
    // il numero di questo mese è già passato: è quello del mese dopo (il 10 gennaio 2027 è domenica)
    [InlineData("2026-12-17 10:00", "lunedì 10 ho il dentista", "2027-01-11", "2027-01-10")]
    public void NomeENumeroDiversi_IDueGiorni(string adesso, string frase, string perNome, string perNumero)
    {
        var due = Due(frase, DateTime.Parse(adesso));
        Assert.True(due != null, $"\"{frase}\": doveva esserci il dubbio sul giorno");
        Assert.Equal(DateOnly.Parse(perNome), due!.Value.perNome);
        Assert.Equal(DateOnly.Parse(perNumero), due.Value.perNumero);
    }

    /// <summary>Quando vanno d'accordo (o c'è solo uno dei due) non c'è niente da chiedere.</summary>
    [Theory]
    [InlineData("martedì 22 ho il dentista")]
    [InlineData("martedì 22 dicembre alle 10 ho il dentista")]
    [InlineData("venerdì 22 gennaio ho il dentista")]
    [InlineData("lunedì ho il dentista")]
    [InlineData("il 22 ho il dentista")]
    [InlineData("il 22 dicembre alle 10 ho il dentista")]
    [InlineData("domani alle 10 ho il dentista")]
    // "una" dopo il giorno è un articolo, non il primo del mese
    [InlineData("lunedì una visita dal medico")]
    [InlineData("giovedì un controllo dal dentista")]
    public void NomeENumeroDAccordo_NessunDubbio(string frase) => Assert.Null(Due(frase, new DateTime(2026, 12, 17, 10, 0, 0)));

    /// <summary>Con l'ora detta "deve ancora venire" guarda anche l'ora: oggi è martedì 15, ma alle 9 è già passato.</summary>
    [Fact]
    public void ConLOra_IlGiornoDiOggiGiaPassato_NonEUnaScelta()
    {
        // oggi (martedì 15) alle 18 deve ancora venire: resta una delle due scelte
        Assert.Equal((new DateOnly(2026, 12, 21), new DateOnly(2026, 12, 15)), Due("lunedì 15 alle 18 ho il dentista", Ora));
        // alle 9 è passato: il 15 che viene è quello di gennaio (venerdì), il lunedì più vicino è il 18
        Assert.Equal((new DateOnly(2027, 1, 18), new DateOnly(2027, 1, 15)), Due("lunedì 15 alle 9 ho il dentista", Ora));
    }
}

/// <summary>Decisione 1: ogni appuntamento nuovo viene prima ripetuto con "giusto?" e segnato solo dopo un sì.</summary>
public class SempreGiustoTests
{
    const string Frase = "Ehi Ghiotto, domani alle 10 ho il dentista";
    const string Giusto = "Domani alle 10 devi andare dal dentista: giusto?";
    const string Segnato = "Ok! Domani alle 10 devi andare dal dentista. Te lo ricordo mezz'ora prima! Ti serve altro?";
    static readonly DateTime Domani10 = new(2026, 12, 16, 10, 0, 0);

    [Fact]
    public void FraseCompleta_PrimaLaRipete_ESegnaSoloColSi()
    {
        using var s = new Simulatore();
        s.Dice(Frase, wake: true);
        Assert.Equal(Giusto, s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());                       // finché non sente il sì non c'è niente in calendario
        Assert.True(s.Cervello.AspettaRisposta);
        s.Dice("sì");
        Assert.Equal(Segnato, s.UltimaRisposta);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(Domani10, a.Inizio);
        Assert.Equal("il dentista", a.Titolo);
        Assert.Equal(30, a.PreavvisoMin);                   // il promemoria di sempre: mezz'ora prima
    }

    /// <summary>I modi di dire sì che il passo "giusto?" già capiva (col nome o senza: è la risposta alla SUA domanda).</summary>
    [Theory]
    [InlineData("sì")] [InlineData("sì grazie")] [InlineData("sì sì")] [InlineData("esatto")] [InlineData("giusto")]
    [InlineData("va bene")] [InlineData("ok")] [InlineData("certo")] [InlineData("confermo")] [InlineData("perfetto")]
    [InlineData("sì è giusto")] [InlineData("proprio così")] [InlineData("sì, domani alle 10")] [InlineData("sì dal dentista")]
    [InlineData("esatto, domani alle 10 dal dentista")] [InlineData("Ghiotto, sì")] [InlineData("sì Ghiotto")]
    public void OgniSi_LoSegna(string si)
    {
        using var s = new Simulatore();
        s.Dice(Frase, wake: true);
        s.Dice(si);
        Assert.True(s.UltimaRisposta == Segnato, $"\"{si}\" non ha segnato\n{s}");
        Assert.Equal(Domani10, Assert.Single(s.Arch.Tutti()).Inizio);
    }

    /// <summary>Un no non segna niente: Ghiotto chiede di ridirglielo, come ha sempre fatto il passo "giusto?".</summary>
    [Theory]
    [InlineData("no")] [InlineData("no grazie")] [InlineData("sbagliato")] [InlineData("no, è sbagliato")] [InlineData("non è giusto")]
    public void UnNo_NonSegna_EChiedeDiRidirlo(string no)
    {
        using var s = new Simulatore();
        s.Dice(Frase, wake: true);
        s.Dice(no);
        Assert.True(s.UltimaRisposta == "Forse ho capito male, ripetimelo: che appuntamento è?", $"\"{no}\"\n{s}");
        Assert.Empty(s.Arch.Tutti());
    }

    [Fact]
    public void No_PoiLaCosaGiusta_PoiSi()
    {
        using var s = new Simulatore();
        s.Dice(Frase, wake: true);
        s.Dice("no");
        s.Dice("il dottore");
        Assert.Equal("Domani alle 10 devi andare dal dottore: giusto?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        s.Dice("sì");
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal("il dottore", a.Titolo);
        Assert.Equal(Domani10, a.Inizio);
    }

    [Theory]
    [InlineData("no lascia stare")] [InlineData("annulla")] [InlineData("lascia perdere")] [InlineData("no niente")]
    public void LasciaStare_Rinuncia(string frase)
    {
        using var s = new Simulatore();
        s.Dice(Frase, wake: true);
        s.Dice(frase);
        Assert.True(s.UltimaRisposta == "Va bene, lascio stare. Ti serve altro?", $"\"{frase}\"\n{s}");
        Assert.Empty(s.Arch.Tutti());
        // la domanda non è più aperta: un sì detto dopo non segna niente
        s.Dice("sì");
        Assert.Empty(s.Arch.Tutti());
    }

    /// <summary>Le correzioni dette a "giusto?": Ghiotto ripete tutto con quello nuovo e richiede "giusto?"; segna solo col sì.
    /// Sono quelle che il passo "giusto?" già capiva e quelle che valevano per l'appuntamento appena segnato
    /// ("non alle 10, alle 11"): adesso che la domanda viene sempre, è qui che vengono dette.</summary>
    [Theory]
    [InlineData("no, alle 11", "Domani alle 11 devi andare dal dentista: giusto?", "2026-12-16 11:00", "il dentista")]
    [InlineData("alle 11", "Domani alle 11 devi andare dal dentista: giusto?", "2026-12-16 11:00", "il dentista")]
    [InlineData("sì ma alle 11", "Domani alle 11 devi andare dal dentista: giusto?", "2026-12-16 11:00", "il dentista")]
    [InlineData("no, alle 10 e mezza", "Domani alle 10 e mezza devi andare dal dentista: giusto?", "2026-12-16 10:30", "il dentista")]
    [InlineData("no, giovedì", "Giovedì 17 dicembre alle 10 devi andare dal dentista: giusto?", "2026-12-17 10:00", "il dentista")]
    [InlineData("giovedì", "Giovedì 17 dicembre alle 10 devi andare dal dentista: giusto?", "2026-12-17 10:00", "il dentista")]
    [InlineData("anzi venerdì", "Venerdì 18 dicembre alle 10 devi andare dal dentista: giusto?", "2026-12-18 10:00", "il dentista")]
    [InlineData("no, dopodomani", "Giovedì 17 dicembre alle 10 devi andare dal dentista: giusto?", "2026-12-17 10:00", "il dentista")]
    [InlineData("no, giovedì alle 11", "Giovedì 17 dicembre alle 11 devi andare dal dentista: giusto?", "2026-12-17 11:00", "il dentista")]
    [InlineData("no, il dottore", "Domani alle 10 devi andare dal dottore: giusto?", "2026-12-16 10:00", "il dottore")]
    [InlineData("di sera", "Domani alle 22 devi andare dal dentista: giusto?", "2026-12-16 22:00", "il dentista")]
    [InlineData("no, di sera", "Domani alle 22 devi andare dal dentista: giusto?", "2026-12-16 22:00", "il dentista")]
    // quelle con "non" davanti a quello sbagliato
    [InlineData("non alle 10, alle 11", "Domani alle 11 devi andare dal dentista: giusto?", "2026-12-16 11:00", "il dentista")]
    [InlineData("non alle 10 ma alle 11", "Domani alle 11 devi andare dal dentista: giusto?", "2026-12-16 11:00", "il dentista")]
    [InlineData("no, non alle 10, alle 11", "Domani alle 11 devi andare dal dentista: giusto?", "2026-12-16 11:00", "il dentista")]
    [InlineData("non domani, giovedì", "Giovedì 17 dicembre alle 10 devi andare dal dentista: giusto?", "2026-12-17 10:00", "il dentista")]
    [InlineData("non domani ma giovedì", "Giovedì 17 dicembre alle 10 devi andare dal dentista: giusto?", "2026-12-17 10:00", "il dentista")]
    [InlineData("non è domani, è giovedì", "Giovedì 17 dicembre alle 10 devi andare dal dentista: giusto?", "2026-12-17 10:00", "il dentista")]
    [InlineData("non è il dentista, è l'oculista", "Domani alle 10 devi andare dall'oculista: giusto?", "2026-12-16 10:00", "l'oculista")]
    // e le parole che aprono una correzione
    [InlineData("mi sono sbagliato, alle 11", "Domani alle 11 devi andare dal dentista: giusto?", "2026-12-16 11:00", "il dentista")]
    [InlineData("scusami, alle 11", "Domani alle 11 devi andare dal dentista: giusto?", "2026-12-16 11:00", "il dentista")]
    [InlineData("intendevo alle 11", "Domani alle 11 devi andare dal dentista: giusto?", "2026-12-16 11:00", "il dentista")]
    [InlineData("volevo dire giovedì", "Giovedì 17 dicembre alle 10 devi andare dal dentista: giusto?", "2026-12-17 10:00", "il dentista")]
    [InlineData("ho detto male, giovedì", "Giovedì 17 dicembre alle 10 devi andare dal dentista: giusto?", "2026-12-17 10:00", "il dentista")]
    public void Correzione_RipeteConQuelloNuovo_ESegnaColSi(string correzione, string ripete, string quando, string titolo)
    {
        using var s = new Simulatore();
        s.Dice(Frase, wake: true);
        s.Dice(correzione);
        Assert.True(s.UltimaRisposta == ripete, $"\"{correzione}\"\n{s}");
        Assert.Empty(s.Arch.Tutti());
        s.Dice("sì");
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(DateTime.Parse(quando), a.Inizio);
        Assert.Equal(titolo, a.Titolo);
    }

    /// <summary>Scritto nella barra è lo stesso: lo ripete, e lo segna quando si scrive sì.</summary>
    [Theory]
    [InlineData("domani alle 10 dentista")]
    [InlineData("domani appuntamento dentista 10")]
    [InlineData("segna dentista domani alle 10")]
    [InlineData("domani alle 10 ho il dentista")]
    public void Scritto_PrimaLoRipete_ESegnaColSiScritto(string frase)
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Scrive(frase);
        Assert.Equal(Giusto, s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        s.Scrive("sì");
        Assert.Equal(Segnato, s.UltimaRisposta);
        Assert.Equal(Domani10, Assert.Single(s.Arch.Tutti()).Inizio);
        Assert.Empty(((ComputerFinto)s.Cervello.Computer).Chiesti);          // niente di tutto questo è stato cercato nel computer
    }

    [Theory]
    [InlineData("no", "Forse ho capito male, ripetimelo: che appuntamento è?")]
    [InlineData("annulla", "Va bene, lascio stare. Ti serve altro?")]
    public void Scritto_ColNo_NonSegna(string risposta, string attesa)
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Scrive("domani alle 10 dentista");
        s.Scrive(risposta);
        Assert.Equal(attesa, s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
    }

    [Theory]
    [InlineData("no, alle 11", "2026-12-16 11:00", "dentista")]
    [InlineData("non alle 10, alle 11", "2026-12-16 11:00", "dentista")]
    [InlineData("non domani, giovedì", "2026-12-17 10:00", "dentista")]
    [InlineData("giovedì", "2026-12-17 10:00", "dentista")]
    [InlineData("mi sono sbagliato, alle 11", "2026-12-16 11:00", "dentista")]
    [InlineData("non è il dentista, è l'oculista", "2026-12-16 10:00", "l'oculista")]
    public void Scritto_LaCorrezione_RipeteESegnaColSi(string correzione, string quando, string titolo)
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Scrive("domani alle 10 dentista");
        s.Scrive(correzione);
        Assert.True(s.UltimaRisposta.EndsWith("giusto?"), $"\"{correzione}\"\n{s}");
        Assert.Empty(s.Arch.Tutti());
        s.Scrive("sì");
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(DateTime.Parse(quando), a.Inizio);
        Assert.Equal(titolo, a.Titolo);
        Assert.Empty(((ComputerFinto)s.Cervello.Computer).Chiesti);
    }

    /// <summary>A voce senza il nome Ghiotto non reagisce: nessuna domanda, niente in calendario.</summary>
    [Fact]
    public void SenzaNome_NonReagisce()
    {
        using var s = new Simulatore();
        s.Dice("domani alle 10 ho il dentista", wake: false);
        Assert.Empty(s.Detto);
        Assert.Empty(s.Arch.Tutti());
    }

    /// <summary>Dopo "Ti serve altro?" sta ancora ascoltando: l'appuntamento detto senza nome viene ripetuto e chiesto come sempre.</summary>
    [Fact]
    public void SenzaNome_DopoTiServeAltro_LoRipeteELoChiede()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, che ore sono?", wake: true);
        Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
        s.Dice("domani alle 10 ho il dentista", wake: false);
        Assert.Equal(Giusto, s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        s.Dice("sì", wake: false);
        Assert.Equal(Domani10, Assert.Single(s.Arch.Tutti()).Inizio);
    }

    /// <summary>Dopo il sì tutto continua come prima: "Ti serve altro?" -> "no" -> a dormire.</summary>
    [Fact]
    public void DopoIlSi_TiServeAltro_No_ADopo()
    {
        using var s = new Simulatore();
        s.Dice(Frase, wake: true);
        s.Dice("sì");
        Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
        s.Dice("no");
        Assert.Equal("Va bene, a dopo!", s.UltimaRisposta);
        Assert.Single(s.Arch.Tutti());
    }

    /// <summary>Nessuno risponde a "giusto?": niente viene segnato.</summary>
    [Fact]
    public void NessunaRisposta_NonSegna()
    {
        using var s = new Simulatore();
        s.Dice(Frase, wake: true);
        s.Silenzio();
        s.Passano(120);
        Assert.Empty(s.Arch.Tutti());
    }

    /// <summary>Le note e i fatti non sono appuntamenti: si segnano subito, senza "giusto?".</summary>
    [Theory]
    [InlineData("Ehi Ghiotto, ricordati che oggi ho venduto la macchina")]
    [InlineData("Ehi Ghiotto, segnati che ho pagato la bolletta")]
    public void UnaNota_NonChiedeGiusto(string frase)
    {
        using var s = new Simulatore();
        s.Dice(frase, wake: true);
        Assert.DoesNotContain("giusto?", s.UltimaRisposta);
        Assert.StartsWith("Fatto, me lo segno", s.UltimaRisposta);
        Assert.Single(s.Arch.Note());
        Assert.Empty(s.Arch.Tutti());
    }

    /// <summary>Spostare e cancellare chiedevano già conferma: resta UNA domanda sola (nessun "giusto?" in più).</summary>
    [Fact]
    public void Sposta_ECancella_UnaSolaConferma()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "il dentista", Inizio = Domani10 });
        s.Dice("Ehi Ghiotto, sposta il dentista a venerdì alle 11", wake: true);
        Assert.Equal("Sposto il dentista a venerdì 18 dicembre alle 11?", s.UltimaRisposta);
        s.Dice("sì");
        Assert.DoesNotContain("giusto?", s.UltimaRisposta);
        Assert.Equal(new DateTime(2026, 12, 18, 11, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
        s.Dice("Ehi Ghiotto, cancella il dentista", wake: true);
        Assert.StartsWith("Cancello il dentista", s.UltimaRisposta);
        s.Dice("sì");
        Assert.DoesNotContain("giusto?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
    }

    /// <summary>Due appuntamenti nella stessa frase: una conferma sola che li ripete tutti e due.</summary>
    [Theory]
    [InlineData("domani alle 10 ho il dentista e alle 11 il barbiere", "Domani alle 10 devi andare dal dentista, e alle 11 devi andare dal barbiere: giusto?", "2026-12-16 11:00")]
    [InlineData("domani alle 10 ho il dentista e giovedì alle 11 il barbiere", "Domani alle 10 devi andare dal dentista, e giovedì 17 dicembre alle 11 devi andare dal barbiere: giusto?", "2026-12-17 11:00")]
    public void DueNellaStessaFrase_UnaConfermaSola(string frase, string ripete, string secondo)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.Equal(ripete, s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        s.Dice("sì");
        Assert.StartsWith("Ok, ne segno due:", s.UltimaRisposta);
        var l = s.Arch.Tutti().OrderBy(a => a.Inizio).ToList();
        Assert.Equal(2, l.Count);
        Assert.Equal(("il dentista", Domani10), (l[0].Titolo, l[0].Inizio));
        Assert.Equal(("il barbiere", DateTime.Parse(secondo)), (l[1].Titolo, l[1].Inizio));
    }

    [Fact]
    public void DueNellaStessaFrase_ColNo_NonNeSegnaNessuno()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, domani alle 10 ho il dentista e alle 11 il barbiere", wake: true);
        s.Dice("no");
        Assert.Equal("Ok, allora forse ho capito male. Me lo ridici?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
    }

    /// <summary>Lo stesso appuntamento già in calendario: lo dice subito, senza chiedere conferma di una cosa che non segnerebbe.</summary>
    [Fact]
    public void GiaSegnato_LoDiceSubito()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "il dentista", Inizio = Domani10 });
        s.Dice(Frase, wake: true);
        Assert.StartsWith("Questo l'avevo già segnato", s.UltimaRisposta);
        Assert.Single(s.Arch.Tutti());
    }

    /// <summary>Dopo averlo segnato le correzioni di prima valgono ancora ("no, alle 11" corregge quello, non ne crea un altro).</summary>
    [Theory]
    [InlineData("no, alle 11", "2026-12-16 11:00")]
    [InlineData("non alle 10, alle 11", "2026-12-16 11:00")]
    [InlineData("anzi giovedì", "2026-12-17 10:00")]
    public void DopoAverloSegnato_LaCorrezioneCambiaQuello(string correzione, string quando)
    {
        using var s = new Simulatore();
        s.Segna(Frase, wake: true);
        s.Dice(correzione);
        Assert.StartsWith("Ok, correggo:", s.UltimaRisposta);
        Assert.Equal(DateTime.Parse(quando), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    // ---- il promemoria

    /// <summary>Il promemoria chiesto nella frase resta quello anche se a "giusto?" si corregge l'ora o il giorno.</summary>
    [Theory]
    [InlineData("sì", "2026-12-16 10:00")]
    [InlineData("no, alle 11", "2026-12-16 11:00")]
    [InlineData("no, giovedì", "2026-12-17 10:00")]
    public void PromemoriaDettoNellaFrase_RestaQuello(string risposta, string quando)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, domani alle 10 ho il dentista, avvisami un'ora prima", wake: true);
        s.Dice(risposta);
        if (risposta != "sì") s.Dice("sì");
        Assert.Contains("Te lo ricordo un'ora prima!", s.UltimaRisposta);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(DateTime.Parse(quando), a.Inizio);
        Assert.Equal(60, a.PreavvisoMin);
    }

    /// <summary>"sì, ricordamelo un'ora prima" a "giusto?": è un sì, e il promemoria è di QUESTO appuntamento (prima cambiava
    /// il preavviso di tutti e l'appuntamento andava perso).</summary>
    [Theory]
    [InlineData("sì, ricordamelo un'ora prima", 60)]
    [InlineData("sì e avvisami un'ora prima", 60)]
    [InlineData("sì ma avvisami un'ora prima", 60)]
    [InlineData("va bene, avvisami due ore prima", 120)]
    [InlineData("sì, avvisami alle 9", 60)]
    [InlineData("sì e ricordamelo alle 8", 120)]
    public void SiConIlPromemoria_LoSegnaConQuello(string risposta, int minuti)
    {
        using var s = new Simulatore();
        s.Dice(Frase, wake: true);
        s.Dice(risposta);
        var a = s.Arch.Tutti().SingleOrDefault();
        Assert.True(a != null, $"\"{risposta}\": l'appuntamento è andato perso\n{s}");
        Assert.StartsWith("Ok! Domani alle 10 devi andare dal dentista.", s.UltimaRisposta);
        Assert.Equal(Domani10, a!.Inizio);                  // l'ora dell'appuntamento non cambia
        Assert.Equal(minuti, a.PreavvisoMin);
        Assert.Equal(30, s.Imp.PreavvisoMin);               // il preavviso di tutti gli altri resta com'era
    }

    /// <summary>Senza un sì davanti il promemoria viene tenuto da parte e la domanda resta: segna solo col sì.</summary>
    [Theory]
    [InlineData("avvisami un'ora prima", 60)]
    [InlineData("ricordamelo due ore prima", 120)]
    [InlineData("avvisami alle 9", 60)]
    public void PromemoriaSenzaSi_RichiedeGiusto_PoiLoSegnaConQuello(string risposta, int minuti)
    {
        using var s = new Simulatore();
        s.Dice(Frase, wake: true);
        s.Dice(risposta);
        Assert.True(s.UltimaRisposta == Giusto, $"\"{risposta}\"\n{s}");
        Assert.Empty(s.Arch.Tutti());
        s.Dice("sì");
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(Domani10, a.Inizio);
        Assert.Equal(minuti, a.PreavvisoMin);
        Assert.Equal(30, s.Imp.PreavvisoMin);
    }

    /// <summary>"avvisami SEMPRE un'ora prima" resta il preavviso di tutti, come prima.</summary>
    [Fact]
    public void PromemoriaDiTutti_RestaDiTutti()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, avvisami sempre un'ora prima", wake: true);
        Assert.Equal(60, s.Imp.PreavvisoMin);
    }

    /// <summary>Dopo il sì "avvisami un'ora prima" cambia l'appuntamento appena segnato, come prima.</summary>
    [Fact]
    public void DopoIlSi_AvvisamiUnOraPrima_CambiaQuello()
    {
        using var s = new Simulatore();
        s.Segna(Frase, wake: true);
        s.Dice("avvisami un'ora prima");
        Assert.Equal("Va bene, per \"il dentista\" ti avviso un'ora prima. Ti serve altro?", s.UltimaRisposta);
        Assert.Equal(60, Assert.Single(s.Arch.Tutti()).PreavvisoMin);
        Assert.Equal(30, s.Imp.PreavvisoMin);
    }

    // ---- "dalle 10 alle 12"

    /// <summary>L'ora di fine detta nella frase non si perde se a "giusto?" si corregge il giorno o l'ora.</summary>
    [Theory]
    [InlineData("sì", "2026-12-16 10:00", "2026-12-16 12:00")]
    [InlineData("no, giovedì", "2026-12-17 10:00", "2026-12-17 12:00")]
    [InlineData("no, alle 11", "2026-12-16 11:00", "2026-12-16 13:00")]
    [InlineData("no, dalle 11 alle 12", "2026-12-16 11:00", "2026-12-16 12:00")]
    public void DalleAlle_LaFineResta(string risposta, string inizio, string fine)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, domani dalle 10 alle 12 ho la riunione", wake: true);
        Assert.EndsWith("giusto?", s.UltimaRisposta);
        s.Dice(risposta);
        if (risposta != "sì") s.Dice("sì");
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(DateTime.Parse(inizio), a.Inizio);
        Assert.Equal(DateTime.Parse(fine), a.Fine);
    }

    // ---- quando manca qualcosa: prima quello, poi "giusto?"

    [Fact]
    public void MancaLOra_LaChiede_PoiRipeteTutto()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, domani ho il dentista", wake: true);
        Assert.Equal("A che ora devi andare dal dentista?", s.UltimaRisposta);
        s.Dice("alle 10");
        Assert.Equal(Giusto, s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        s.Dice("sì");
        Assert.Equal(Domani10, Assert.Single(s.Arch.Tutti()).Inizio);
    }

    [Fact]
    public void MancanoGiornoEOra_LiChiede_PoiRipeteTutto()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, segna il dentista", wake: true);
        Assert.Equal("Quando devi andare dal dentista?", s.UltimaRisposta);
        s.Dice("domani");
        Assert.Equal("A che ora devi andare dal dentista?", s.UltimaRisposta);
        s.Dice("alle 10");
        Assert.Equal(Giusto, s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        s.Dice("sì");
        Assert.Equal(Domani10, Assert.Single(s.Arch.Tutti()).Inizio);
    }

    /// <summary>Il giorno di questo mese già passato: una domanda sola, che dice il mese dopo e ripete tutto.</summary>
    [Fact]
    public void GiornoGiaPassato_UnaDomandaSola_ColMeseDopo()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, il 10 alle 9 ho il dentista", wake: true);
        Assert.Equal("Siccome il 10 di questo mese è passato, immagino tu ti riferisca al 10 gennaio: domenica 10 gennaio 2027 alle 9 devi andare dal dentista, giusto?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        s.Dice("sì");
        Assert.StartsWith("Ok!", s.UltimaRisposta);
        Assert.Equal(new DateTime(2027, 1, 10, 9, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    [Fact]
    public void GiornoGiaPassato_ColNo_RichiedeLaData()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, il 10 alle 9 ho il dentista", wake: true);
        s.Dice("no");
        Assert.Equal("Allora ripetimi la data, per favore.", s.UltimaRisposta);
        s.Dice("il 20");
        Assert.Equal("Domenica 20 dicembre alle 9 devi andare dal dentista: giusto?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        s.Dice("sì");
        Assert.Equal(new DateTime(2026, 12, 20, 9, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    /// <summary>"Non trovo il barbiere in calendario. Vuoi che lo segni per ...?": ha già ripetuto tutto, il sì lo segna (una conferma sola).</summary>
    [Fact]
    public void SpostaUnoCheNonCe_VuoiCheLoSegni_IlSiLoSegna()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, sposta il barbiere a venerdì alle 11", wake: true);
        Assert.StartsWith("Non trovo il barbiere in calendario. Vuoi che lo segni per venerdì 18 dicembre alle 11?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        s.Dice("sì");
        Assert.StartsWith("Ok!", s.UltimaRisposta);
        Assert.Equal(new DateTime(2026, 12, 18, 11, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }
}

/// <summary>Decisione 2: dall'una alle sette senza mattina/sera Ghiotto chiede "Di mattina o di sera?" prima del "giusto?".</summary>
public class MattinaOSeraTests
{
    const string Domanda = "Di mattina o di sera?";
    static DateTime Domani(int h, int m = 0) => new(2026, 12, 16, h, m, 0);

    /// <summary>Ogni ora dall'una alle sette, in cifre, in lettere, con la mezza, il quarto, "meno un quarto": lo chiede,
    /// e l'appuntamento va all'ora scelta (di mattina o di sera).</summary>
    [Theory]
    [MemberData(nameof(DubbiNellaDataTests.OreIncerte), MemberType = typeof(DubbiNellaDataTests))]
    public void DallUnaAlleSette_LoChiede_EVaDoveDiceIlPapa(string frase, int h, int m)
    {
        // (la data delle frasi con "giovedì" è il 17; le altre sono di domani)
        var giorno = frase.Contains("giovedì") ? new DateTime(2026, 12, 17) : new DateTime(2026, 12, 16);
        foreach (var (risposta, ore) in new[] { ("di mattina", h), ("di sera", h + 12) })
        {
            using var s = new Simulatore();
            s.Dice("Ehi Ghiotto, " + frase, wake: true);
            Assert.True(s.UltimaRisposta == Domanda, $"\"{frase}\": doveva chiedere se di mattina o di sera\n{s}");
            Assert.Empty(s.Arch.Tutti());
            s.Dice(risposta);
            Assert.True(s.UltimaRisposta.EndsWith("giusto?"), $"\"{frase}\" + \"{risposta}\"\n{s}");
            Assert.Empty(s.Arch.Tutti());
            s.Dice("sì");
            var a = Assert.Single(s.Arch.Tutti());
            Assert.Equal(giorno.AddHours(ore).AddMinutes(m), a.Inizio);
        }
    }

    /// <summary>Le risposte che valgono: la parte del giorno in tutti i modi, oppure l'ora detta per intero.</summary>
    [Theory]
    [InlineData("mattina", 5)] [InlineData("di mattina", 5)] [InlineData("la mattina", 5)] [InlineData("del mattino", 5)]
    [InlineData("di mattina presto", 5)] [InlineData("sì, di mattina", 5)]
    [InlineData("sera", 17)] [InlineData("di sera", 17)] [InlineData("la sera", 17)]
    [InlineData("pomeriggio", 17)] [InlineData("di pomeriggio", 17)] [InlineData("del pomeriggio", 17)]
    [InlineData("di sera grazie", 17)] [InlineData("Ghiotto, di sera", 17)]
    [InlineData("di notte", 5)]
    [InlineData("alle 17", 17)] [InlineData("le cinque del pomeriggio", 17)] [InlineData("alle 5 di sera", 17)]
    [InlineData("alle 5 di mattina", 5)] [InlineData("le cinque di mattina", 5)]
    public void LeRisposteCheValgono(string risposta, int ore)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, domani alle 5 ho il dentista", wake: true);
        Assert.Equal(Domanda, s.UltimaRisposta);
        s.Dice(risposta);
        Assert.True(s.UltimaRisposta == $"Domani alle {ore} devi andare dal dentista: giusto?", $"\"{risposta}\"\n{s}");
        s.Dice("sì");
        Assert.Equal(Domani(ore), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    /// <summary>"di notte" si dice delle ore piccole (dall'una alle cinque: sono di mattina); per le sei e le sette non è una risposta.</summary>
    [Theory]
    [InlineData(1, true)] [InlineData(2, true)] [InlineData(3, true)] [InlineData(4, true)] [InlineData(5, true)]
    [InlineData(6, false)] [InlineData(7, false)]
    public void DiNotte_ValeSoloPerLeOrePiccole(int h, bool vale)
    {
        using var s = new Simulatore();
        s.Dice($"Ehi Ghiotto, domani {(h == 1 ? "all'una" : "alle " + h)} ho il dentista", wake: true);
        Assert.Equal(Domanda, s.UltimaRisposta);
        s.Dice("di notte");
        if (!vale) { Assert.Equal("Non ho capito. " + Domanda, s.UltimaRisposta); return; }
        Assert.EndsWith("giusto?", s.UltimaRisposta);
        s.Dice("sì");
        Assert.Equal(Domani(h), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    /// <summary>Una risposta che non serve: lo richiede (come le altre domande aperte), e l'appuntamento non va perso.</summary>
    [Theory]
    [InlineData("boh")] [InlineData("sì")] [InlineData("ok")] [InlineData("non lo so")] [InlineData("forse")]
    public void RispostaCheNonServe_LoRichiede(string risposta)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, domani alle 5 ho il dentista", wake: true);
        s.Dice(risposta);
        Assert.True(s.UltimaRisposta == "Non ho capito. " + Domanda, $"\"{risposta}\"\n{s}");
        Assert.Empty(s.Arch.Tutti());
        s.Dice("di sera");
        Assert.Equal("Domani alle 17 devi andare dal dentista: giusto?", s.UltimaRisposta);
        s.Dice("sì");
        Assert.Equal(Domani(17), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    /// <summary>Come le altre domande aperte: dopo due "non ho capito" non insiste più, e non segna niente.</summary>
    [Fact]
    public void TreRisposteCheNonServono_NonInsiste_ENonSegna()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, domani alle 5 ho il dentista", wake: true);
        s.Dice("boh");
        s.Dice("forse");
        Assert.Equal("Non ho capito. " + Domanda, s.UltimaRisposta);
        int detto = s.Detto.Count;
        s.Dice("mah");
        Assert.DoesNotContain(s.Detto.Skip(detto), d => d.Contains(Domanda));
        s.Dice("sì");
        Assert.Empty(s.Arch.Tutti());
    }

    /// <summary>"no" e "lascia stare" alla domanda: rinuncia, come alle altre domande aperte.</summary>
    [Theory]
    [InlineData("no")] [InlineData("lascia stare")] [InlineData("niente")]
    public void No_Rinuncia(string risposta)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, domani alle 5 ho il dentista", wake: true);
        s.Dice(risposta);
        Assert.True(s.UltimaRisposta == "Va bene, lascio stare. Ti serve altro?", $"\"{risposta}\"\n{s}");
        Assert.Empty(s.Arch.Tutti());
    }

    /// <summary>La parte del giorno detta nella frase (o l'ora a 24 ore, o con lo zero davanti): non chiede niente, solo "giusto?".</summary>
    [Theory]
    [InlineData("domani alle 5 di mattina ho il dentista", 5, 0)]
    [InlineData("domani mattina alle 5 ho il dentista", 5, 0)]
    [InlineData("domattina alle 6 ho il dentista", 6, 0)]
    [InlineData("domani alle 5 del mattino ho il dentista", 5, 0)]
    [InlineData("domani alle 5 di sera ho il dentista", 17, 0)]
    [InlineData("domani sera alle 7 ho il dentista", 19, 0)]
    [InlineData("domani alle 3 del pomeriggio ho il dentista", 15, 0)]
    [InlineData("domani pomeriggio alle 3 ho il dentista", 15, 0)]
    [InlineData("domani alle 4 e mezza di pomeriggio ho il dentista", 16, 30)]
    [InlineData("domani alle 2 di notte ho il volo", 2, 0)]
    [InlineData("domani alle 17 ho il dentista", 17, 0)]
    [InlineData("domani alle 13 e 30 ho il dentista", 13, 30)]
    [InlineData("domani alle 05:30 ho il dentista", 5, 30)]
    [InlineData("domani alle 07:00 ho il dentista", 7, 0)]
    // dalle otto a mezzogiorno come prima
    [InlineData("domani alle 8 ho il dentista", 8, 0)]
    [InlineData("domani alle 9 e mezza ho il dentista", 9, 30)]
    [InlineData("domani alle 12 ho il dentista", 12, 0)]
    [InlineData("domani alle otto meno un quarto ho il dentista", 7, 45)]
    // le parole che già dicevano la parte del giorno
    [InlineData("domani alle 7 ho il prelievo", 7, 0)]
    [InlineData("domani alle 6 parte il treno", 6, 0)]
    [InlineData("domani alle 7 cena da Mario", 19, 0)]
    public void ParteDelGiornoChiara_NonLoChiede(string frase, int h, int m)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.True(s.UltimaRisposta.EndsWith("giusto?"), $"\"{frase}\"\n{s}");
        Assert.DoesNotContain(s.Detto, d => d.Contains(Domanda));
        s.Dice("sì");
        Assert.Equal(Domani(h, m), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    // ---- oggi: se una delle due è già passata vale l'altra, senza chiedere

    [Fact]
    public void Oggi_LaMattinaGiaPassata_ESenzaChiedereDiSera()
    {
        using var s = new Simulatore();                                  // sono le 10
        s.Dice("Ehi Ghiotto, oggi alle 5 ho il dentista", wake: true);
        Assert.Equal("Oggi alle 17 devi andare dal dentista: giusto?", s.UltimaRisposta);
        s.Dice("sì");
        Assert.Equal(new DateTime(2026, 12, 15, 17, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    [Fact]
    public void Oggi_SenzaDireOggi_LaMattinaGiaPassata_ESenzaChiedereDiSera()
    {
        using var s = new Simulatore();                                  // sono le 10
        s.Dice("Ehi Ghiotto, alle 5 ho il dentista", wake: true);
        Assert.Equal("Oggi alle 17 devi andare dal dentista: giusto?", s.UltimaRisposta);
        s.Dice("sì");
        Assert.Equal(new DateTime(2026, 12, 15, 17, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    [Fact]
    public void Oggi_PrimaDellAlba_TutteEDueDevonoVenire_LoChiede()
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 4, 0, 0));
        s.Dice("Ehi Ghiotto, oggi alle 5 ho il dentista", wake: true);
        Assert.Equal(Domanda, s.UltimaRisposta);
        s.Dice("di mattina");
        Assert.Equal("Oggi alle 5 devi andare dal dentista: giusto?", s.UltimaRisposta);
        s.Dice("sì");
        Assert.Equal(new DateTime(2026, 12, 15, 5, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    [Fact]
    public void Oggi_TutteEDuePassate_DataGiaPassata()
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 18, 0, 0));
        s.Dice("Ehi Ghiotto, oggi alle 5 ho il dentista", wake: true);
        Assert.Equal("Mi sembra una data già passata. Me la ripeti?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
    }

    // ---- ogni volta che arriva un'ora NUOVA per un appuntamento

    [Fact]
    public void LOraArrivaDopo_AllaDomandaACheOra_LoChiede()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, domani ho il dentista", wake: true);
        Assert.Equal("A che ora devi andare dal dentista?", s.UltimaRisposta);
        s.Dice("alle 5");
        Assert.Equal(Domanda, s.UltimaRisposta);
        s.Dice("di sera");
        Assert.Equal("Domani alle 17 devi andare dal dentista: giusto?", s.UltimaRisposta);
        s.Dice("sì");
        Assert.Equal(Domani(17), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    [Theory]
    [InlineData("alle 5 di sera", 17)] [InlineData("alle 5 di mattina", 5)] [InlineData("alle 17", 17)] [InlineData("alle 10", 10)]
    public void LOraArrivaDopo_GiaChiara_NonLoChiede(string ora, int h)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, domani ho il dentista", wake: true);
        s.Dice(ora);
        Assert.Equal($"Domani alle {h} devi andare dal dentista: giusto?", s.UltimaRisposta);
    }

    /// <summary>"stasera" o "domani mattina" detti nella frase valgono anche per l'ora che arriva dopo.</summary>
    [Theory]
    [InlineData("domani mattina ho il dentista", "alle 7", "2026-12-16 07:00")]
    [InlineData("domani sera ho il dentista", "alle 7", "2026-12-16 19:00")]
    [InlineData("stasera ho il dentista", "alle 6", "2026-12-15 18:00")]
    public void LaParteDelGiornoDettaPrima_ValeAncheDopo(string frase, string ora, string quando)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.StartsWith("A che ora", s.UltimaRisposta);
        s.Dice(ora);
        Assert.EndsWith("giusto?", s.UltimaRisposta);
        s.Dice("sì");
        Assert.Equal(DateTime.Parse(quando), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    /// <summary>L'ora nuova detta per correggere a "giusto?": anche lì lo chiede.</summary>
    [Fact]
    public void CorrezioneAGiusto_ConUnOraIncerta_LoChiede()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, domani alle 10 ho il dentista", wake: true);
        s.Dice("no, alle 5");
        Assert.Equal(Domanda, s.UltimaRisposta);
        s.Dice("di pomeriggio");
        Assert.Equal("Domani alle 17 devi andare dal dentista: giusto?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        s.Dice("sì");
        Assert.Equal(Domani(17), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    /// <summary>La correzione detta DOPO averlo segnato ("no, alle 5") mette un'ora nuova: lo chiede anche lì, e intanto
    /// l'appuntamento resta dov'era.</summary>
    [Theory]
    [InlineData("di sera", "Ok, correggo: domani alle 17 devi andare dal dentista. Ti serve altro?", 17)]
    [InlineData("di mattina", "Ok, correggo: domani alle 5 devi andare dal dentista. Ti serve altro?", 5)]
    public void DopoAverloSegnato_CorrezioneConUnOraIncerta_LoChiede(string risposta, string corretto, int ore)
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, domani alle 10 ho il dentista", wake: true);
        s.Dice("no, alle 5");
        Assert.Equal(Domanda, s.UltimaRisposta);
        Assert.Equal(Domani(10), Assert.Single(s.Arch.Tutti()).Inizio);
        s.Dice(risposta);
        Assert.Equal(corretto, s.UltimaRisposta);
        Assert.Equal(Domani(ore), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    [Fact]
    public void DopoAverloSegnato_CorrezioneConUnOraIncerta_SeRinuncia_RestaDovEra()
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, domani alle 10 ho il dentista", wake: true);
        s.Dice("no, alle 5");
        s.Dice("boh");
        Assert.Equal("Non ho capito. " + Domanda, s.UltimaRisposta);
        s.Dice("lascia stare");
        Assert.Equal("Va bene, lascio stare. Ti serve altro?", s.UltimaRisposta);
        Assert.Equal(Domani(10), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    /// <summary>Dopo averlo segnato alle 17, "no, giovedì alle 5" ridice la stessa ora già chiarita: non si richiede.</summary>
    [Fact]
    public void DopoAverloSegnato_LaStessaOraGiaChiarita_NonSiRichiede()
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, domani alle 5 ho il dentista", wake: true, parte: "di sera");
        s.Dice("no, giovedì alle 5");
        Assert.Equal("Ok, correggo: giovedì 17 dicembre alle 17 devi andare dal dentista. Ti serve altro?", s.UltimaRisposta);
        Assert.Equal(new DateTime(2026, 12, 17, 17, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    /// <summary>Corretta solo la cosa o solo il giorno: l'ora già chiarita non si richiede.</summary>
    [Theory]
    [InlineData("no, il dottore", "Domani alle 17 devi andare dal dottore: giusto?")]
    [InlineData("no, giovedì", "Giovedì 17 dicembre alle 17 devi andare dal dentista: giusto?")]
    [InlineData("no, giovedì alle 5", "Giovedì 17 dicembre alle 17 devi andare dal dentista: giusto?")]
    [InlineData("no, di mattina", "Domani alle 5 devi andare dal dentista: giusto?")]
    public void OraGiaChiarita_NonSiRichiede(string correzione, string ripete)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, domani alle 5 ho il dentista", wake: true);
        s.Dice("di sera");
        Assert.Equal("Domani alle 17 devi andare dal dentista: giusto?", s.UltimaRisposta);
        s.Dice(correzione);
        Assert.True(s.UltimaRisposta == ripete, $"\"{correzione}\"\n{s}");
        Assert.Equal(1, s.Detto.Count(d => d == Domanda));
    }

    /// <summary>Spostare un appuntamento a un'ora dall'una alle sette: lo chiede prima di "Sposto ...?".</summary>
    [Theory]
    [InlineData("sposta il dentista alle 5", "di sera", "Sposto il dentista a domani alle 17?", "2026-12-16 17:00")]
    [InlineData("sposta il dentista alle 5", "di mattina", "Sposto il dentista a domani alle 5?", "2026-12-16 05:00")]
    [InlineData("sposta il dentista a venerdì alle 5 e mezza", "di pomeriggio", "Sposto il dentista a venerdì 18 dicembre alle 17 e mezza?", "2026-12-18 17:30")]
    [InlineData("sposta il dentista alle sette meno un quarto", "di sera", "Sposto il dentista a domani alle 18 e quarantacinque?", "2026-12-16 18:45")]
    public void Sposta_ConUnOraIncerta_LoChiede(string frase, string risposta, string domanda, string quando)
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "il dentista", Inizio = Domani(10) });
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.True(s.UltimaRisposta == Domanda, $"\"{frase}\"\n{s}");
        s.Dice(risposta);
        Assert.Equal(domanda, s.UltimaRisposta);
        Assert.Equal(Domani(10), Assert.Single(s.Arch.Tutti()).Inizio);         // ancora dov'era
        s.Dice("sì");
        Assert.Equal(DateTime.Parse(quando), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    [Theory]
    [InlineData("sposta il dentista alle 5 di sera", "Sposto il dentista a domani alle 17?")]
    [InlineData("sposta il dentista a venerdì alle 17", "Sposto il dentista a venerdì 18 dicembre alle 17?")]
    [InlineData("sposta il dentista a venerdì mattina alle 7", "Sposto il dentista a venerdì 18 dicembre alle 7?")]
    [InlineData("sposta il dentista a venerdì", "Sposto il dentista a venerdì 18 dicembre alle 10?")]
    [InlineData("sposta il dentista alle 11", "Sposto il dentista a domani alle 11?")]
    public void Sposta_ConUnOraChiara_NonLoChiede(string frase, string domanda)
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "il dentista", Inizio = Domani(10) });
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.Equal(domanda, s.UltimaRisposta);
    }

    /// <summary>Spostato di giorno: l'ora resta la sua (le 17 che ha già), e non c'è niente da chiedere.</summary>
    [Fact]
    public void Sposta_SoloIlGiorno_LOraCheHaGiaNonSiChiede()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "il dentista", Inizio = Domani(17) });
        s.Dice("Ehi Ghiotto, sposta il dentista a venerdì", wake: true);
        Assert.Equal("Sposto il dentista a venerdì 18 dicembre alle 17?", s.UltimaRisposta);
    }

    /// <summary>Alla domanda "Sposto ...?" si corregge con un'ora incerta: lo chiede anche lì.</summary>
    [Fact]
    public void Sposta_CorrezioneConUnOraIncerta_LoChiede()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "il dentista", Inizio = Domani(10) });
        s.Dice("Ehi Ghiotto, sposta il dentista a venerdì alle 11", wake: true);
        Assert.Equal("Sposto il dentista a venerdì 18 dicembre alle 11?", s.UltimaRisposta);
        s.Dice("no, alle 5");
        Assert.Equal(Domanda, s.UltimaRisposta);
        s.Dice("di sera");
        Assert.Equal("Sposto il dentista a venerdì 18 dicembre alle 17?", s.UltimaRisposta);
        s.Dice("sì");
        Assert.Equal(new DateTime(2026, 12, 18, 17, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    /// <summary>Le domande e le ricerche non segnano niente: restano com'erano, nessun "Di mattina o di sera?".</summary>
    [Theory]
    [InlineData("cosa ho alle 5?")]
    [InlineData("che impegni ho domani alle 5?")]
    [InlineData("cosa ho domani alle 3?")]
    [InlineData("ho qualcosa giovedì alle 4?")]
    public void LeDomande_NonLoChiedono(string frase)
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "il dentista", Inizio = Domani(17) });
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.DoesNotContain(s.Detto, d => d.Contains(Domanda));
        Assert.DoesNotContain(s.Detto, d => d.Contains("giusto?"));
        Assert.Single(s.Arch.Tutti());
    }

    /// <summary>Una durata non è un'ora del giorno: "tra 5 ore" non ha mattina né sera.</summary>
    [Theory]
    [InlineData("tra 5 ore devo prendere la pastiglia", "2026-12-15 15:00")]
    [InlineData("ricordami fra 3 ore di chiamare Luigi", "2026-12-15 13:00")]
    public void LeDurate_NonLoChiedono(string frase, string quando)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.DoesNotContain(s.Detto, d => d.Contains(Domanda));
        Assert.EndsWith("giusto?", s.UltimaRisposta);
        s.Dice("sì");
        Assert.Equal(DateTime.Parse(quando), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    /// <summary>Scritto nella barra: stessa domanda, e la risposta scritta non viene cercata nel computer.</summary>
    [Theory]
    [InlineData("pomeriggio", 17)] [InlineData("di mattina", 5)] [InlineData("sera", 17)] [InlineData("alle 17", 17)]
    public void Scritto_LoChiede_ELaRispostaScrittaVale(string risposta, int ore)
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Scrive("domani alle 5 dentista");
        Assert.Equal(Domanda, s.UltimaRisposta);
        s.Scrive(risposta);
        Assert.Equal($"Domani alle {ore} devi andare dal dentista: giusto?", s.UltimaRisposta);
        s.Scrive("sì");
        Assert.Equal(Domani(ore), Assert.Single(s.Arch.Tutti()).Inizio);
        Assert.Empty(((ComputerFinto)s.Cervello.Computer).Chiesti);
    }

    /// <summary>"dalle 3 alle 5": una domanda sola, e la fine segue l'inizio (di mattina le 5, di pomeriggio le 17).</summary>
    [Theory]
    [InlineData("di mattina", 3, 5)]
    [InlineData("di pomeriggio", 15, 17)]
    public void DalleAlle_UnaDomandaSola_ELaFineSegue(string risposta, int inizio, int fine)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, domani dalle 3 alle 5 ho la riunione", wake: true);
        Assert.Equal(Domanda, s.UltimaRisposta);
        s.Dice(risposta);
        Assert.Equal($"Domani alle {inizio} hai la riunione: giusto?", s.UltimaRisposta);
        s.Dice("sì");
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(Domani(inizio), a.Inizio);
        Assert.Equal(Domani(fine), a.Fine);
        Assert.Equal(1, s.Detto.Count(d => d == Domanda));
    }

    /// <summary>Due appuntamenti con l'ora incerta nella stessa frase: lo chiede una volta, vale per tutti e due.</summary>
    [Theory]
    [InlineData("di pomeriggio", 16, 18)]
    [InlineData("di mattina", 4, 6)]
    public void DueNellaStessaFrase_LoChiedeUnaVolta(string risposta, int primo, int secondo)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, domani alle 4 ho il dentista e alle 6 il barbiere", wake: true);
        Assert.Equal(Domanda, s.UltimaRisposta);
        s.Dice(risposta);
        Assert.Equal($"Domani alle {primo} devi andare dal dentista, e alle {secondo} devi andare dal barbiere: giusto?", s.UltimaRisposta);
        s.Dice("sì");
        var l = s.Arch.Tutti().OrderBy(a => a.Inizio).ToList();
        Assert.Equal(new[] { Domani(primo), Domani(secondo) }, l.Select(a => a.Inizio));
    }

    /// <summary>La parte del giorno detta insieme a un giorno ("stasera") dice solo mattina o sera: il giorno della frase resta.</summary>
    [Fact]
    public void RispostaStasera_IlGiornoDettoResta()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, domani alle 4 ho il dentista", wake: true);
        s.Dice("stasera");
        Assert.Equal("Domani alle 16 devi andare dal dentista: giusto?", s.UltimaRisposta);
    }
}

/// <summary>Decisione 4: "lunedì 22" quando il 22 è martedì. Chi segna o sposta chiede "Lunedì 21 o martedì 22?".</summary>
public class GiornoENumeroTests
{
    /// <summary>Giovedì 17 dicembre 2026, ore 10: il 22 è martedì.</summary>
    static Simulatore Giovedi17() => new(new DateTime(2026, 12, 17, 10, 0, 0));

    [Theory]
    [InlineData("lunedì", 21)] [InlineData("il 21", 21)] [InlineData("21", 21)] [InlineData("lunedì 21", 21)]
    [InlineData("martedì", 22)] [InlineData("il 22", 22)] [InlineData("22", 22)] [InlineData("martedì 22", 22)]
    [InlineData("Ghiotto, martedì", 22)] [InlineData("sì, lunedì", 21)]
    public void NonVannoDAccordo_ChiedeQuale_ETutteEDueLeRisposteValgono(string risposta, int giorno)
    {
        using var s = Giovedi17();
        s.Dice("Ehi Ghiotto, lunedì 22 alle 10 ho il dentista", wake: true);
        Assert.Equal("Lunedì 21 o martedì 22?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        s.Dice(risposta);
        var nome = giorno == 21 ? "Lunedì 21" : "Martedì 22";
        Assert.True(s.UltimaRisposta == $"{nome} dicembre alle 10 devi andare dal dentista: giusto?", $"\"{risposta}\"\n{s}");
        Assert.Empty(s.Arch.Tutti());
        s.Dice("sì");
        Assert.Equal(new DateTime(2026, 12, giorno, 10, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    /// <summary>Il giorno per nome è quello più vicino al numero: "domenica 21" (il 21 è lunedì) è tra domenica 20 e lunedì 21.</summary>
    [Theory]
    [InlineData("domenica", 20)] [InlineData("il 20", 20)] [InlineData("lunedì", 21)] [InlineData("il 21", 21)]
    public void IlGiornoAccanto_ChiedeTraIDueVicini(string risposta, int giorno)
    {
        using var s = Giovedi17();
        s.Dice("Ehi Ghiotto, domenica 21 alle 10 ho il dentista", wake: true);
        Assert.Equal("Domenica 20 o lunedì 21?", s.UltimaRisposta);
        s.Dice(risposta);
        Assert.EndsWith("giusto?", s.UltimaRisposta);
        s.Dice("sì");
        Assert.Equal(new DateTime(2026, 12, giorno, 10, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    /// <summary>Col mese detto è il numero di quel mese, e la domanda lo dice.</summary>
    [Theory]
    [InlineData("lunedì 22 dicembre alle 10 ho il dentista", "Lunedì 21 o martedì 22 dicembre?", "lunedì", "2026-12-21 10:00")]
    [InlineData("lunedì 22 dicembre alle 10 ho il dentista", "Lunedì 21 o martedì 22 dicembre?", "il 22", "2026-12-22 10:00")]
    [InlineData("giovedì 22 gennaio alle 10 ho il dentista", "Giovedì 21 o venerdì 22 gennaio?", "giovedì", "2027-01-21 10:00")]
    [InlineData("giovedì 22 gennaio alle 10 ho il dentista", "Giovedì 21 o venerdì 22 gennaio?", "22", "2027-01-22 10:00")]
    public void ColMese_ChiedeTraIDueDiQuelMese(string frase, string domanda, string risposta, string quando)
    {
        using var s = Giovedi17();
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.Equal(domanda, s.UltimaRisposta);
        s.Dice(risposta);
        Assert.EndsWith("giusto?", s.UltimaRisposta);
        s.Dice("sì");
        Assert.Equal(DateTime.Parse(quando), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    /// <summary>A cavallo del mese (e dell'anno): il primo gennaio 2027 è venerdì, il giovedì più vicino è il 31 dicembre.</summary>
    [Theory]
    [InlineData("giovedì", "2026-12-31 10:00")] [InlineData("il 31", "2026-12-31 10:00")] [InlineData("31", "2026-12-31 10:00")]
    [InlineData("venerdì", "2027-01-01 10:00")] [InlineData("il primo", "2027-01-01 10:00")] [InlineData("l'1", "2027-01-01 10:00")] [InlineData("1", "2027-01-01 10:00")]
    public void ACavalloDelMese_LaDomandaDiceIMesi(string risposta, string quando)
    {
        using var s = new Simulatore();                                  // martedì 15 dicembre 2026
        s.Dice("Ehi Ghiotto, giovedì 1 alle 10 ho il dentista", wake: true);
        Assert.Equal("Giovedì 31 dicembre o venerdì 1 gennaio?", s.UltimaRisposta);
        s.Dice(risposta);
        Assert.True(s.UltimaRisposta.EndsWith("giusto?"), $"\"{risposta}\"\n{s}");
        s.Dice("sì");
        Assert.Equal(DateTime.Parse(quando), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    /// <summary>Se vanno d'accordo non c'è nessuna domanda in più.</summary>
    [Theory]
    [InlineData("martedì 22 alle 10 ho il dentista", "Martedì 22 dicembre alle 10 devi andare dal dentista: giusto?")]
    [InlineData("martedì 22 dicembre alle 10 ho il dentista", "Martedì 22 dicembre alle 10 devi andare dal dentista: giusto?")]
    [InlineData("il 22 alle 10 ho il dentista", "Martedì 22 dicembre alle 10 devi andare dal dentista: giusto?")]
    [InlineData("lunedì alle 10 ho il dentista", "Lunedì 21 dicembre alle 10 devi andare dal dentista: giusto?")]
    [InlineData("lunedì alle 10 una visita dal medico", "Lunedì 21 dicembre alle 10 hai la visita dal medico: giusto?")]
    public void VannoDAccordo_NessunaDomandaInPiu(string frase, string ripete)
    {
        using var s = Giovedi17();
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.Equal(ripete, s.UltimaRisposta);
    }

    /// <summary>Una risposta che non serve: lo richiede, come le altre domande aperte; poi quella buona vale.</summary>
    [Theory]
    [InlineData("boh")] [InlineData("sì")] [InlineData("mercoledì")] [InlineData("il 25")] [InlineData("non lo so")]
    public void RispostaCheNonServe_LoRichiede(string risposta)
    {
        using var s = Giovedi17();
        s.Dice("Ehi Ghiotto, lunedì 22 alle 10 ho il dentista", wake: true);
        s.Dice(risposta);
        Assert.True(s.UltimaRisposta == "Non ho capito. Lunedì 21 o martedì 22?", $"\"{risposta}\"\n{s}");
        Assert.Empty(s.Arch.Tutti());
        s.Dice("martedì");
        Assert.Equal("Martedì 22 dicembre alle 10 devi andare dal dentista: giusto?", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("no")] [InlineData("lascia stare")]
    public void No_Rinuncia(string risposta)
    {
        using var s = Giovedi17();
        s.Dice("Ehi Ghiotto, lunedì 22 alle 10 ho il dentista", wake: true);
        s.Dice(risposta);
        Assert.Equal("Va bene, lascio stare. Ti serve altro?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
    }

    /// <summary>Le domande non segnano niente: "cosa ho lunedì 22?" resta com'era (nessuna scelta da fare).</summary>
    [Theory]
    [InlineData("cosa ho lunedì 22?")]
    [InlineData("che impegni ho lunedì 22?")]
    public void LeDomande_RestanoComErano(string frase)
    {
        using var s = Giovedi17();
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.DoesNotContain(s.Detto, d => d.Contains(" o martedì 22"));
        Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
    }

    /// <summary>Anche spostando: prima chiede quale giorno, poi "Sposto ...?".</summary>
    [Theory]
    [InlineData("lunedì", "Sposto il dentista a lunedì 21 dicembre alle 10?", 21)]
    [InlineData("il 22", "Sposto il dentista a martedì 22 dicembre alle 10?", 22)]
    public void Sposta_ChiedeQualeGiorno(string risposta, string domanda, int giorno)
    {
        using var s = Giovedi17();
        s.Arch.Salva(new Appuntamento { Titolo = "il dentista", Inizio = new DateTime(2026, 12, 18, 10, 0, 0) });
        s.Dice("Ehi Ghiotto, sposta il dentista a lunedì 22", wake: true);
        Assert.Equal("Lunedì 21 o martedì 22?", s.UltimaRisposta);
        s.Dice(risposta);
        Assert.Equal(domanda, s.UltimaRisposta);
        s.Dice("sì");
        Assert.Equal(new DateTime(2026, 12, giorno, 10, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    [Fact]
    public void Sposta_SeRinuncia_RestaDovEra()
    {
        using var s = Giovedi17();
        s.Arch.Salva(new Appuntamento { Titolo = "il dentista", Inizio = new DateTime(2026, 12, 18, 10, 0, 0) });
        s.Dice("Ehi Ghiotto, sposta il dentista a lunedì 22", wake: true);
        s.Dice("no");
        Assert.Equal("Va bene, lo lascio com'è. Ti serve altro?", s.UltimaRisposta);
        Assert.Equal(new DateTime(2026, 12, 18, 10, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    /// <summary>Scritto nella barra: stessa domanda, e la risposta scritta ("21") non viene cercata nel computer.</summary>
    [Theory]
    [InlineData("21", 21)] [InlineData("martedì", 22)]
    public void Scritto_ChiedeQuale(string risposta, int giorno)
    {
        using var s = Giovedi17();
        s.Cervello.Computer = new ComputerFinto();
        s.Scrive("lunedì 22 alle 10 dentista");
        Assert.Equal("Lunedì 21 o martedì 22?", s.UltimaRisposta);
        s.Scrive(risposta);
        Assert.EndsWith("giusto?", s.UltimaRisposta);
        s.Scrive("sì");
        Assert.Equal(new DateTime(2026, 12, giorno, 10, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
        Assert.Empty(((ComputerFinto)s.Cervello.Computer).Chiesti);
    }

    /// <summary>La correzione detta DOPO averlo segnato ("no, lunedì 22"): chiede quale giorno anche lì.</summary>
    [Theory]
    [InlineData("martedì", 22)] [InlineData("il 21", 21)]
    public void DopoAverloSegnato_CorrezioneConGiornoENumeroDiversi_ChiedeQuale(string risposta, int giorno)
    {
        using var s = Giovedi17();
        s.Segna("Ehi Ghiotto, domani alle 10 ho il dentista", wake: true);
        s.Dice("no, lunedì 22");
        Assert.Equal("Lunedì 21 o martedì 22?", s.UltimaRisposta);
        Assert.Equal(new DateTime(2026, 12, 18, 10, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
        s.Dice(risposta);
        Assert.StartsWith("Ok, correggo:", s.UltimaRisposta);
        Assert.Equal(new DateTime(2026, 12, giorno, 10, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    /// <summary>Il giorno sbagliato detto per correggere a "giusto?": lo chiede anche lì.</summary>
    [Fact]
    public void CorrezioneAGiusto_ConGiornoENumeroDiversi_ChiedeQuale()
    {
        using var s = Giovedi17();
        s.Dice("Ehi Ghiotto, domani alle 10 ho il dentista", wake: true);
        s.Dice("no, lunedì 22");
        Assert.Equal("Lunedì 21 o martedì 22?", s.UltimaRisposta);
        s.Dice("lunedì");
        Assert.Equal("Lunedì 21 dicembre alle 10 devi andare dal dentista: giusto?", s.UltimaRisposta);
    }
}

/// <summary>Le domande una dopo l'altra, nell'ordine deciso: quello che manca, quale giorno, mattina o sera, "giusto?".</summary>
public class DomandeInFilaTests
{
    static Simulatore Giovedi17() => new(new DateTime(2026, 12, 17, 10, 0, 0));

    [Fact]
    public void FraseCompleta_QualeGiorno_PoiMattinaOSera_PoiGiusto()
    {
        using var s = Giovedi17();
        s.Dice("Ehi Ghiotto, lunedì 22 alle 5 ho il dentista", wake: true);
        Assert.Equal("Lunedì 21 o martedì 22?", s.UltimaRisposta);
        // a ogni domanda sua il microfono ascolta la risposta anche senza il nome
        Assert.NotEqual(ModoAscolto.ParolaMagica, s.Modo);
        s.Dice("martedì", wake: false);
        Assert.Equal("Di mattina o di sera?", s.UltimaRisposta);
        Assert.NotEqual(ModoAscolto.ParolaMagica, s.Modo);
        s.Dice("di sera", wake: false);
        Assert.Equal("Martedì 22 dicembre alle 17 devi andare dal dentista: giusto?", s.UltimaRisposta);
        Assert.NotEqual(ModoAscolto.ParolaMagica, s.Modo);
        Assert.Empty(s.Arch.Tutti());
        s.Dice("sì", wake: false);
        Assert.Equal("Ok! Martedì 22 dicembre alle 17 devi andare dal dentista. Te lo ricordo mezz'ora prima! Ti serve altro?", s.UltimaRisposta);
        Assert.Equal(new DateTime(2026, 12, 22, 17, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    [Fact]
    public void MancaLOra_PoiQualeGiorno_PoiMattinaOSera_PoiGiusto()
    {
        using var s = Giovedi17();
        s.Dice("Ehi Ghiotto, lunedì 22 ho il dentista", wake: true);
        Assert.Equal("A che ora devi andare dal dentista?", s.UltimaRisposta);
        s.Dice("alle 5");
        Assert.Equal("Lunedì 21 o martedì 22?", s.UltimaRisposta);
        s.Dice("lunedì");
        Assert.Equal("Di mattina o di sera?", s.UltimaRisposta);
        s.Dice("di mattina");
        Assert.Equal("Lunedì 21 dicembre alle 5 devi andare dal dentista: giusto?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        s.Dice("sì");
        Assert.Equal(new DateTime(2026, 12, 21, 5, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    [Fact]
    public void MancaLaCosa_PoiQualeGiorno_PoiMattinaOSera_PoiGiusto()
    {
        using var s = Giovedi17();
        s.Dice("Ehi Ghiotto, aggiungi un appuntamento lunedì 22 alle 5", wake: true);
        Assert.Equal("Che appuntamento è?", s.UltimaRisposta);
        s.Dice("il dentista");
        Assert.Equal("Lunedì 21 o martedì 22?", s.UltimaRisposta);
        s.Dice("il 22");
        Assert.Equal("Di mattina o di sera?", s.UltimaRisposta);
        s.Dice("pomeriggio");
        Assert.Equal("Martedì 22 dicembre alle 17 devi andare dal dentista: giusto?", s.UltimaRisposta);
        s.Dice("sì");
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(2026, 12, 22, 17, 0, 0), a.Inizio);
        Assert.Equal("il dentista", a.Titolo);
    }

    /// <summary>Tutte e tre, e alla fine una correzione a "giusto?": riparte solo quello che serve.</summary>
    [Fact]
    public void DopoLeDomande_UnaCorrezioneAGiusto()
    {
        using var s = Giovedi17();
        s.Dice("Ehi Ghiotto, lunedì 22 alle 5 ho il dentista", wake: true);
        s.Dice("lunedì");
        s.Dice("di sera");
        Assert.Equal("Lunedì 21 dicembre alle 17 devi andare dal dentista: giusto?", s.UltimaRisposta);
        s.Dice("no, alle 6");
        Assert.Equal("Di mattina o di sera?", s.UltimaRisposta);
        s.Dice("di sera");
        Assert.Equal("Lunedì 21 dicembre alle 18 devi andare dal dentista: giusto?", s.UltimaRisposta);
        s.Dice("sì");
        Assert.Equal(new DateTime(2026, 12, 21, 18, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    /// <summary>Spostando: quale giorno, poi mattina o sera, poi "Sposto ...?".</summary>
    [Fact]
    public void Sposta_QualeGiorno_PoiMattinaOSera_PoiSposto()
    {
        using var s = Giovedi17();
        s.Arch.Salva(new Appuntamento { Titolo = "il dentista", Inizio = new DateTime(2026, 12, 18, 10, 0, 0) });
        s.Dice("Ehi Ghiotto, sposta il dentista a lunedì 22 alle 5", wake: true);
        Assert.Equal("Lunedì 21 o martedì 22?", s.UltimaRisposta);
        s.Dice("martedì");
        Assert.Equal("Di mattina o di sera?", s.UltimaRisposta);
        s.Dice("di sera");
        Assert.Equal("Sposto il dentista a martedì 22 dicembre alle 17?", s.UltimaRisposta);
        s.Dice("sì");
        Assert.Equal(new DateTime(2026, 12, 22, 17, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    /// <summary>Durante le domande nuove la voce di Ghiotto risentita dal microfono non risponde al posto del papà.</summary>
    [Theory]
    [InlineData("domani alle 5 ho il dentista", "di mattina o di sera")]
    [InlineData("domani alle 5 ho il dentista", "di sera")]
    [InlineData("domani alle 10 ho il dentista", "giusto")]
    [InlineData("domani alle 10 ho il dentista", "dal dentista giusto")]
    public void LaSuaVoceRisentita_NonRispondeAlPostoDelPapa(string frase, string eco)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        int detto = s.Detto.Count;
        s.Eco(eco);
        Assert.True(s.Arch.Tutti().Count == 0 && s.Detto.Count == detto, $"la sua voce (\"{eco}\") ha fatto qualcosa\n{s}");
    }
}
