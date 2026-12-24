using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// "appuntamento dentista" (chiesto dall'utente il 23 dicembre: "se scrivo appuntamento dentista non capisce, dovrebbe chiedermi
/// vuoi che aggiungo un appuntamento o che lo cerchi?"). La parola "appuntamento" (o "impegno") e una cosa, senza giorno, senza
/// ora e senza un verbo: Ghiotto chiede "Vuoi che aggiunga un appuntamento o che lo cerchi?" e fa quello che gli rispondono.
/// Vale scritto e a voce. Prima, scritto, partiva da solo a segnarlo; a voce rispondeva "Non sono sicuro di aver capito...".
/// </summary>
public class AggiungoOCercoTests
{
    const string Domanda = "Vuoi che aggiunga un appuntamento o che lo cerchi?";
    const string Ridimmi = "Non ho capito. Dimmi \"aggiungi\" oppure \"cerca\".";
    const string Trovato = "Ho trovato un appuntamento: venerdì 18 dicembre alle 10 devi andare dal dentista. Ti serve altro?";

    static Simulatore Nuovo(bool conDentista = true)
    {
        var s = new Simulatore();      // martedi' 15 dicembre 2026, le 10
        s.Cervello.Computer = new ComputerFinto();
        if (conDentista) s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.AddDays(3).Date.AddHours(10) });
        return s;
    }
    static void Manda(Simulatore s, string frase, bool voce, bool nome = true)
    {
        if (!voce) s.Scrive(frase);
        else if (nome) s.Dice("Ehi Ghiotto, " + frase, wake: true);
        else s.Dice(frase, wake: false);
    }
    static Simulatore Chiesto(bool voce, bool conDentista = true, string frase = "appuntamento dentista")
    {
        var s = Nuovo(conDentista);
        Manda(s, frase, voce);
        Assert.Equal(Domanda, s.UltimaRisposta);
        Assert.True(s.Cervello.AspettaRisposta);
        return s;
    }

    static IEnumerable<object[]> ScrittoEVoce(params string[] frasi) => frasi.SelectMany(f => new[] { new object[] { f, false }, new object[] { f, true } });
    public static IEnumerable<object[]> Dati1 => ScrittoEVoce("appuntamento dentista", "Appuntamento dentista.", "appuntamento dal dentista", "appuntamenti dentista", "impegno dentista", "appuntamento col notaio", "appuntamento medico", "un appuntamento per la banca", "appuntamento con il commercialista", "appuntamento visita oculistica", "appuntamento del dentista", "impegno di lavoro", "appuntamento di lavoro", "l'appuntamento dal dentista", "il mio appuntamento dal dentista", "appuntamento dall'oculista", "appuntamento dell'avvocato", "appuntamento per la revisione della macchina", "appuntamento alla posta", "un appuntamento per il vaccino");
    public static IEnumerable<object[]> Dati2 => ScrittoEVoce("appuntamento dentista domani", "appuntamento dentista domani alle 5", "appuntamento", "appuntamenti", "impegni", "appuntamento domani", "appuntamenti della settimana", "appuntamenti di gennaio", "appuntamenti che ho", "nuovo appuntamento dentista", "dentista", "che appuntamenti ho", "cancella l'appuntamento dal dentista", "cerca appuntamento dentista", "quando ho il dentista", "appuntamenti di loro", "impegni di lavoro", "appuntamenti nella posta", "appuntamento mail");
    public static IEnumerable<object[]> Dati3 => ScrittoEVoce("aggiungi", "aggiungilo", "aggiungere", "voglio aggiungerlo", "segnalo", "nuovo", "il primo", "aggiunga", "aggiungilo per favore", "aggiungi un appuntamento", "sì aggiungilo", "mettilo nel calendario");
    public static IEnumerable<object[]> Dati4 => ScrittoEVoce("cerca", "cercalo", "trovalo", "il secondo", "la seconda", "cercalo nel calendario", "voglio cercarlo", "cerchi", "che lo cerchi", "sì cercalo", "quando è", "quando ce l'ho");
    public static IEnumerable<object[]> Dati5 => ScrittoEVoce("no", "niente", "lascia stare", "no grazie", "nessuno dei due");
    public static IEnumerable<object[]> Dati6 => ScrittoEVoce("sì", "boh", "aggiungi anzi cerca");

    // ------------------------------------------------------------ quando lo chiede
    [Theory]
    [MemberData(nameof(Dati1))]
    public void LaParolaEUnaCosa_LoChiede(string frase, bool voce)
    {
        using var s = Nuovo();
        Manda(s, frase, voce);
        Assert.Equal(Domanda, s.UltimaRisposta);
        Assert.Single(s.Arch.Tutti());                            // non ha segnato niente
    }

    /// <summary>In piedi (dopo "Ehi Ghiotto") vale anche senza il nome, come ogni altra richiesta: e' cosi' che l'utente l'ha provato.</summary>
    [Fact]
    public void InPiedi_SenzaIlNome_LoChiede()
    {
        using var s = Nuovo();
        s.Dice("Ehi Ghiotto", wake: true);
        s.Passano(3);
        s.Dice("Appuntamento dentista.", wake: false);
        Assert.Equal(Domanda, s.UltimaRisposta);
    }

    /// <summary>Con un giorno o un'ora e' un appuntamento da segnare (o gli impegni di quel giorno), come prima; e le richieste
    /// di sempre restano quelle di sempre.</summary>
    [Theory]
    [MemberData(nameof(Dati2))]
    public void LeAltreFrasi_NonLoChiedono(string frase, bool voce)
    {
        using var s = Nuovo();
        Manda(s, frase, voce);
        Assert.NotEqual(Domanda, s.UltimaRisposta);
    }

    [Theory]
    [InlineData("appuntamento dentista domani", "A che ora devi andare dal dentista?")]
    [InlineData("appuntamento dentista domani alle 5", "Di mattina o di sera?")]
    [InlineData("appuntamento", "Che appuntamento è?")]
    [InlineData("nuovo appuntamento dentista", "Quando devi andare dal dentista?")]
    public void ConIlGiornoOConNuovo_SiSegnaComePrima(string frase, string attesa)
    {
        foreach (var voce in new[] { false, true })
        {
            using var s = Nuovo(conDentista: false);
            Manda(s, frase, voce);
            Assert.Equal(attesa, s.UltimaRisposta);
        }
    }

    /// <summary>Al plurale con "di" e una parola sola e' quasi sempre un giorno sentito male ("appuntamenti di domani" capito
    /// "appuntamenti di loro"): li' chiede il giorno, com'era.</summary>
    [Theory]
    [InlineData("appuntamenti di loro", "loro")]
    [InlineData("impegni di lavoro", "lavoro")]
    public void AlPluraleConDiEUnaParola_ChiedeIlGiorno(string frase, string parola)
    {
        foreach (var voce in new[] { false, true })
        {
            using var s = Nuovo();
            Manda(s, frase, voce);
            Assert.Equal($"Di quale giorno? Non ho capito \"{parola}\".", s.UltimaRisposta);
        }
    }

    /// <summary>Col tasto Calendario acceso quello che si scrive si cerca nel calendario: qui non c'e' niente da chiedere.</summary>
    [Fact]
    public void ColTastoCalendarioAcceso_Scritto_LoCercaSubito()
    {
        using var s = Nuovo();
        s.Conv.FiltroCambiato("calendario").Wait(); s.Conv.Finito().Wait();
        s.Scrive("appuntamento dentista");
        Assert.Equal(Trovato, s.UltimaRisposta);
    }

    /// <summary>Con un altro tasto acceso (Foto, File, Email...) quello che si scrive si cerca li', come ogni altra cosa scritta.</summary>
    [Theory]
    [InlineData("foto")] [InlineData("file")] [InlineData("video")] [InlineData("app")] [InlineData("cartelle")] [InlineData("musica")]
    public void ConUnAltroTastoAcceso_Scritto_SiCercaLi(string tasto)
    {
        using var s = Nuovo();
        var pc = (ComputerFinto)s.Cervello.Computer!;
        s.Conv.FiltroCambiato(tasto).Wait(); s.Conv.Finito().Wait();
        s.Scrive("appuntamento dentista");
        Assert.True(s.UltimaRisposta != Domanda && !s.Cervello.AspettaParole, tasto + ": " + s.UltimaRisposta);
        Assert.Contains(tasto, pc.Filtri);
        Assert.Single(s.Arch.Tutti());
    }

    [Fact]
    public void ColTastoEmailAcceso_Scritto_LoCercaNellaPosta()
    {
        using var s = Nuovo();
        s.Conv.FiltroCambiato("email").Wait(); s.Conv.Finito().Wait();
        s.Scrive("appuntamento dentista");
        Assert.True(s.UltimaRisposta != Domanda, s.UltimaRisposta);
        Assert.Single(s.Posta.Cercate);
    }

    /// <summary>A voce il tasto acceso non cambia niente: la frase detta e' una frase come le altre, e lo chiede.</summary>
    [Fact]
    public void ColTastoAcceso_AVoce_LoChiede()
    {
        using var s = Nuovo();
        s.Conv.FiltroCambiato("foto").Wait(); s.Conv.Finito().Wait();
        s.Dice("Ehi Ghiotto, appuntamento dentista", wake: true);
        Assert.Equal(Domanda, s.UltimaRisposta);
        s.Dice("cercalo", wake: false);
        Assert.Equal(Trovato, s.UltimaRisposta);
    }

    // ------------------------------------------------------------ "aggiungi"
    [Theory]
    [MemberData(nameof(Dati3))]
    public void Aggiungi_ParteIlGiroDiSempre(string risposta, bool voce)
    {
        using var s = Chiesto(voce);
        Manda(s, risposta, voce, nome: false);
        Assert.Equal("Quando devi andare dal dentista?", s.UltimaRisposta);
        Assert.Single(s.Arch.Tutti());                            // ancora niente di segnato: prima chiede giorno, ora e "giusto?"
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void Aggiungi_FinoInFondo_LoSegnaDopoIlGiusto(bool voce)
    {
        using var s = Chiesto(voce, conDentista: false);
        Manda(s, "aggiungi", voce, nome: false);
        Assert.Equal("Quando devi andare dal dentista?", s.UltimaRisposta);
        Manda(s, "giovedì", voce, nome: false);
        Assert.Equal("A che ora devi andare dal dentista?", s.UltimaRisposta);
        Manda(s, "alle 10", voce, nome: false);
        Assert.EndsWith("giusto?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        Manda(s, "sì", voce, nome: false);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(2026, 12, 17, 10, 0, 0), a.Inizio);
        Assert.Contains("dentista", a.Titolo.ToLowerInvariant());
    }

    /// <summary>Il giorno o l'ora detti come risposta: lo vuole segnare, e ha gia' detto quando.</summary>
    [Theory]
    [InlineData("domani alle 10", "Domani alle 10 devi andare dal dentista: giusto?")]
    [InlineData("giovedì", "A che ora devi andare dal dentista?")]
    public void IlGiornoComeRisposta_LoSegnaConQuello(string risposta, string attesa)
    {
        foreach (var voce in new[] { false, true })
        {
            using var s = Chiesto(voce, conDentista: false);
            Manda(s, risposta, voce, nome: false);
            Assert.Equal(attesa, s.UltimaRisposta);
        }
    }

    /// <summary>Il titolo e' la cosa come l'ha detta (con gli apostrofi); "del dentista" resta "dentista", "per la revisione..." "la revisione...".</summary>
    [Theory]
    [InlineData("appuntamento dall'oculista", "aggiungi", "Quando devi andare dall'oculista?")]
    [InlineData("appuntamento all'ospedale", "domani alle 10", "Domani alle 10 devi andare all'ospedale: giusto?")]
    [InlineData("appuntamento dell'avvocato", "domani alle 10", "Domani alle 10 devi andare dall'avvocato: giusto?")]
    [InlineData("appuntamento del dentista", "aggiungi", "Quando devi andare dal dentista?")]
    [InlineData("appuntamento per la revisione della macchina", "aggiungi", "Quando hai la revisione della macchina?")]
    [InlineData("appuntamento per la banca", "aggiungi", "Quando devi andare in banca?")]
    [InlineData("appuntamento visita oculistica", "domani alle 10", "Domani alle 10 hai la visita oculistica: giusto?")]
    [InlineData("Appuntamento, dentista.", "aggiungi", "Quando devi andare dal dentista?")]
    [InlineData("appuntamento alla posta", "aggiungi", "Quando devi andare alla posta?")]
    public void IlTitolo_EQuelloDetto(string frase, string risposta, string attesa)
    {
        foreach (var voce in new[] { false, true })
        {
            using var s = Chiesto(voce, conDentista: false, frase);
            Manda(s, risposta, voce, nome: false);
            Assert.Equal(attesa, s.UltimaRisposta);
        }
    }

    [Theory]
    [InlineData("appuntamento col notaio", "notaio")]
    [InlineData("un appuntamento per la banca", "banca")]
    [InlineData("appuntamento visita oculistica", "visita oculistica")]
    public void Aggiungi_ConOgniCosa_ChiedeQuando(string frase, string cosa)
    {
        foreach (var voce in new[] { false, true })
        {
            using var s = Chiesto(voce, conDentista: false, frase);
            Manda(s, "aggiungi", voce, nome: false);
            Assert.True(s.UltimaRisposta.StartsWith("Quando ") && s.UltimaRisposta.Contains(cosa), s.ToString());
        }
    }

    // ------------------------------------------------------------ "cerca"
    [Theory]
    [MemberData(nameof(Dati4))]
    public void Cerca_LoCercaNelCalendario(string risposta, bool voce)
    {
        using var s = Chiesto(voce);
        Manda(s, risposta, voce, nome: false);
        Assert.Equal(Trovato, s.UltimaRisposta);
        Assert.Single(s.Arch.Tutti());
        Assert.Empty(s.Posta.Cercate);                            // "cerca" qui non e' la posta
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void Cerca_SeNonCE_LoDice(bool voce)
    {
        using var s = Chiesto(voce, conDentista: false);
        Manda(s, "cercalo", voce, nome: false);
        Assert.StartsWith("Non ho trovato niente nel calendario.", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void Cerca_SeSonoTanti_LiElenca(bool voce)
    {
        using var s = Nuovo();
        s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.AddDays(20).Date.AddHours(16) });
        Manda(s, "appuntamento dentista", voce);
        Manda(s, "cerca", voce, nome: false);
        Assert.True(s.Azioni[^1].Appuntamenti is { Count: 2 }, s.ToString());
    }

    // ------------------------------------------------------------ le altre risposte
    [Theory]
    [MemberData(nameof(Dati5))]
    public void No_LasciaStare(string risposta, bool voce)
    {
        using var s = Chiesto(voce);
        Manda(s, risposta, voce, nome: false);
        Assert.Equal("Va bene. Ti serve altro?", s.UltimaRisposta);
        Assert.Single(s.Arch.Tutti());
    }

    /// <summary>Un "sì" non dice quale delle due: lo richiede (due volte al massimo), e la domanda resta.</summary>
    [Theory]
    [MemberData(nameof(Dati6))]
    public void NonDiceQuale_LoRichiede(string risposta, bool voce)
    {
        using var s = Chiesto(voce);
        Manda(s, risposta, voce, nome: false);
        Assert.Equal(Ridimmi, s.UltimaRisposta);
        Manda(s, "cerca", voce, nome: false);
        Assert.Equal(Trovato, s.UltimaRisposta);
    }

    /// <summary>Un'altra richiesta e' un'altra richiesta: la domanda cade.</summary>
    [Theory]
    [InlineData("che ore sono", "Sono le 10")]
    [InlineData("che impegni ho domani", "Domani non hai impegni")]
    [InlineData("cerca le mail di paypal", "")]
    public void UnAltraRichiesta_FaQuella(string richiesta, string comincia)
    {
        foreach (var voce in new[] { false, true })
        {
            using var s = Chiesto(voce);
            Manda(s, richiesta, voce, nome: false);
            Assert.True(s.UltimaRisposta != Domanda && s.UltimaRisposta != Ridimmi && s.UltimaRisposta != Trovato && s.UltimaRisposta.StartsWith(comincia), s.ToString());
            if (richiesta.Contains("mail")) Assert.Single(s.Posta.Cercate);
        }
    }

    /// <summary>Nessuno risponde: dopo 30 secondi sparisce (senza dire niente) e la domanda cade; un "aggiungi" detto dopo non segna.</summary>
    [Fact]
    public void SenzaRisposta_DopoTrentaSecondi_LaDomandaCade()
    {
        using var s = Chiesto(voce: true, conDentista: false);
        int detto = s.Detto.Count;
        s.Passano(31);
        Assert.True(s.Dorme && s.Nascosto && s.Detto.Count == detto && !s.Cervello.AspettaRisposta, s.ToString());
        s.Dice("aggiungi", wake: false);
        Assert.Equal(detto, s.Detto.Count);
        Assert.Empty(s.Arch.Tutti());
    }

    /// <summary>La sua domanda risentita dal microfono non si risponde da sola.</summary>
    [Fact]
    public void LaSuaVoceRisentita_NonRisponde()
    {
        using var s = Nuovo();
        s.MentreParla(detto => detto == Domanda ? "vuoi che aggiunga un appuntamento o che lo cerchi" : "");
        s.Dice("Ehi Ghiotto, appuntamento dentista", wake: true);
        Assert.Equal(Domanda, s.UltimaRisposta);
        int detto = s.Detto.Count;
        s.Eco("che lo cerchi");                                   // la coda, subito dopo
        Assert.Equal(detto, s.Detto.Count);
        Assert.True(s.Cervello.AspettaRisposta);
        s.Passano(3);
        s.Dice("cercalo", wake: false);                           // poi risponde il papa'
        Assert.Equal(Trovato, s.UltimaRisposta);
    }

    /// <summary>Mentre bussa un promemoria la frase non apre domande nuove: li' si risponde al promemoria.</summary>
    [Fact]
    public void MentreBussaUnPromemoria_NonLoChiede()
    {
        using var s = Nuovo(conDentista: false);
        // (il promemoria che bussa aspetta "per sempre" tra un colpo e l'altro, come nelle altre prove)
        s.Attesa = t => t >= TimeSpan.FromSeconds(8) ? new TaskCompletionSource().Task : Task.CompletedTask;
        var a = new Appuntamento { Titolo = "farmacia", Inizio = s.Adesso.AddMinutes(30), Avvisato = true };
        s.Arch.Salva(a);
        _ = s.Conv.Promemoria(new EventoPromemoria(a, s.Cervello.TestoPromemoria(a, s.Adesso), false));
        Assert.True(s.Conv.PromemoriaInCorso);
        s.Dice("Ehi Ghiotto, appuntamento dentista", wake: true);
        Assert.DoesNotContain(Domanda, s.Detto);
    }

    [Fact]
    public void LaDomandaEQuellaDecisa() => Assert.Equal(Domanda, Cervello.DomandaAggiungoOCerco);
}
