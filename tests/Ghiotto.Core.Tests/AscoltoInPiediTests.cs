using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// ASCOLTO-30 (al posto dei 5 secondi di ASCOLTO-5) - "Ehi Ghiotto" serve solo a svegliarlo: finche' e' IN PIEDI (sullo
/// schermo e sveglio) ascolta tutto senza il nome, dopo ogni sua frase, domanda o no. Se per 30 secondi - contati da quando
/// ha finito la sua ultima frase - non sente niente, dice "Immagino tu non abbia più bisogno di me al momento, torno a
/// dormire. Se ti servo chiamami.", si addormenta e sparisce: da li' lo richiama solo il nome (o un clic, o una frase scritta).
/// Quello che sente senza il nome e non capisce (la TV, la gente in casa) lo lascia passare in silenzio e i 30 secondi non
/// ripartono. Una sua domanda rimasta senza risposta cade quando torna a dormire: un "sì" detto dopo non la conferma.
/// Non cambiano: il promemoria che bussa, "Va bene, a dopo!", "nasconditi", quello che fa da nascosto o addormentato.
/// (Qui dopo "Ti serve altro?", "Dimmi!" e le sue domande; dopo un elenco di cose trovate e' in RevAscoltoInPiediTests.)
/// </summary>
public class AscoltoInPiediTests
{
    const string Richiesta = "che giorno è oggi";
    const string Risposta = "Oggi è martedì 15 dicembre 2026. Ti serve altro?";
    const string ADopo = "Va bene, a dopo!";
    // la frase che diceva prima di tornare a dormire: TOLTA (chiesto dall'utente il 23 dicembre: "è fastidiosa, fallo semplicemente
    // sparire dopo 30 secondi"). Resta qui per controllare che non la dica piu'
    const string Torno = "Immagino tu non abbia più bisogno di me al momento, torno a dormire. Se ti servo chiamami.";
    const string NonCapito = "Scusa, non ho capito. Me lo ripeti?";
    const string AChe = "A che ora devi andare dal notaio?";

    /// <summary>Ha appena risposto e chiesto "Ti serve altro?" (domani alle 10 c'e' il dentista).</summary>
    static Simulatore DopoServeAltro(bool scritto = false)
    {
        var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(10) });
        if (scritto) s.Scrive("che ore sono"); else s.Dice("Ehi Ghiotto, che ore sono?", wake: true);
        Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
        return s;
    }

    static string Tutto(Simulatore s) => "\n" + s + "\n--- log\n" + string.Join("\n", s.Log.TakeLast(8));
    static void Sentita(Simulatore s, string cosa) => Assert.True(s.UltimaRisposta == Risposta, $"{cosa}: la richiesta senza il nome non e' stata sentita" + Tutto(s));
    static void NonSentita(Simulatore s, int dettoPrima, string cosa) =>
        Assert.True(s.Detto.Count == dettoPrima, $"{cosa}: la richiesta senza il nome e' stata sentita" + Tutto(s));
    /// <summary>Senza dire niente (la frase del sonno non c'e' piu') si e' addormentato e poi e' sparito: in quest'ordine, e
    /// dopo l'ultima cosa che ha detto.</summary>
    static void TornatoADormire(Simulatore s, string cosa)
    {
        Assert.True(!s.Detto.Contains(Torno), $"{cosa}: ha detto la frase del sonno, che e' stata tolta" + Tutto(s));
        int dice = s.Registro.FindLastIndex(r => r.StartsWith("Ghiotto: ")), dorme = s.Registro.LastIndexOf("[dorme]"), via = s.Registro.LastIndexOf("[si nasconde]");
        Assert.True(dorme > dice && via > dorme, $"{cosa}: dopo l'ultima frase non dice piu' niente, dorme e poi sparisce" + Tutto(s));
        Assert.True(s.Dorme && s.Nascosto && s.Modo == ModoAscolto.ParolaMagica, $"{cosa}: non e' addormentato e nascosto, col microfono che aspetta il nome" + Tutto(s));
    }
    static void AncoraInPiedi(Simulatore s, string cosa) =>
        Assert.True(!s.Dorme && !s.Nascosto && !s.Detto.Contains(Torno) && s.Modo == ModoAscolto.Comando && s.Conv.AscoltaTutto(wake: false),
            $"{cosa}: non e' piu' in piedi ad ascoltare" + Tutto(s));

    [Fact]
    public void IlTempoEQuelloDeciso()
    {
        Assert.Equal(TimeSpan.FromSeconds(30), Conversazione.Sonno);
    }

    // ------------------------------------------------------------ in piedi ascolta senza il nome
    public static IEnumerable<object[]> Situazioni() => new[] { "serve altro", "serve altro scritto", "nome da solo", "clic", "senza domanda", "domanda" }.Select(x => new object[] { x });

    /// <summary>In piedi dopo: una risposta con "Ti serve altro?" (chiesta a voce o scritta), "Dimmi!" (il nome da solo, il clic),
    /// una frase che non chiede niente ("Ecco le impostazioni."), una sua domanda ("A che ora...?").</summary>
    static Simulatore InPiedi(string come)
    {
        if (come == "serve altro") return DopoServeAltro();
        if (come == "serve altro scritto") return DopoServeAltro(scritto: true);
        var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(10) });
        switch (come)
        {
            case "nome da solo": s.Dice("Ehi Ghiotto", wake: true); Assert.Equal("Dimmi!", s.UltimaRisposta); break;
            case "clic": s.Conv.Saluta().Wait(); s.Conv.Finito().Wait(); Assert.Equal("Dimmi!", s.UltimaRisposta); break;
            case "senza domanda":
                s.Dice("Ehi Ghiotto, apri le impostazioni", wake: true);
                Assert.Equal("Ecco le impostazioni.", s.UltimaRisposta);
                Assert.False(s.Cervello.AspettaRisposta);
                break;
            case "domanda": s.Dice("Ehi Ghiotto, segna il notaio domani", wake: true); Assert.Equal(AChe, s.UltimaRisposta); break;
        }
        return s;
    }

    [Theory]
    [MemberData(nameof(Situazioni))]
    public void InPiedi_SenzaIlNome_SenteFinoAVentinoveSecondi(string come)
    {
        foreach (var secondi in new[] { 2, 4, 6, 9, 15, 20, 29 })
        {
            using var s = InPiedi(come);
            s.Passano(secondi);
            AncoraInPiedi(s, $"{come}, dopo {secondi} s");
            s.Dice(Richiesta, wake: false);
            Sentita(s, $"{come}, dopo {secondi} s");
        }
    }

    /// <summary>Il microfono resta aperto per tutti i 30 secondi (non torna ad aspettare il nome dopo 5).</summary>
    [Theory]
    [MemberData(nameof(Situazioni))]
    public void InPiedi_IlMicrofonoRestaAperto(string come)
    {
        using var s = InPiedi(come);
        for (int i = 1; i <= 29; i++)
        {
            s.Passano(1);
            Assert.True(s.Modo == ModoAscolto.Comando && s.Conv.AscoltaTutto(wake: false) && s.Conv.ModoComando, $"{come}, dopo {i} s" + Tutto(s));
        }
    }

    /// <summary>Le risposte corte valgono senza il nome per tutto il tempo che e' in piedi (con ASCOLTO-5 solo per 5 secondi).</summary>
    [Theory]
    [InlineData("no", ADopo)] [InlineData("no grazie", ADopo)] [InlineData("basta", ADopo)] [InlineData("a posto", ADopo)]
    [InlineData("niente", ADopo)] [InlineData("tutto a posto", ADopo)] [InlineData("vai a dormire", ADopo)]
    [InlineData("sì", "Dimmi!")] [InlineData("grazie", "Prego! Ti serve altro?")]
    public void InPiedi_LaRispostaCorta_ValeSenzaIlNome(string risposta, string atteso)
    {
        foreach (var secondi in new[] { 2, 4, 6, 9, 20, 29 })
        {
            using var s = DopoServeAltro();
            s.Passano(secondi);
            s.Dice(risposta, wake: false);
            Assert.True(s.UltimaRisposta == atteso, $"\"{risposta}\" dopo {secondi} s -> {s.UltimaRisposta}" + Tutto(s));
        }
    }

    /// <summary>"Va bene, a dopo!" e' gia' il suo saluto: si addormenta subito, senza dire anche la frase dei 30 secondi.</summary>
    [Theory]
    [InlineData("no")] [InlineData("basta")] [InlineData("vai a dormire")]
    public void DopoVaBeneADopo_SiAddormentaSenzaLaFraseDeiTrentaSecondi(string frase)
    {
        using var s = DopoServeAltro();
        s.Passano(10);
        s.Dice(frase, wake: false);
        Assert.Equal(ADopo, s.UltimaRisposta);
        s.Passano(90);
        Assert.True(s.Dorme && s.Nascosto && !s.Detto.Contains(Torno) && s.UltimaRisposta == ADopo, Tutto(s));
    }

    /// <summary>Il motore voce avvisa "nessuno ha parlato" (succede 8 secondi dopo il nome da solo): resta in piedi ad ascoltare,
    /// col microfono aperto, e i 30 secondi non ricominciano da li'.</summary>
    [Theory]
    [MemberData(nameof(Situazioni))]
    public void IlSilenzioDelMotoreVoce_NonCambiaNiente(string come)
    {
        using (var s = InPiedi(come))
        {
            s.Passano(8); s.Silenzio();
            Assert.Equal(ModoAscolto.Comando, s.Modo);
            s.Passano(12);
            AncoraInPiedi(s, $"{come}: 8 s + silenzio + 12 s");
            s.Dice(Richiesta, wake: false);
            Sentita(s, $"{come}: 8 s + silenzio + 12 s");
        }
        using (var s = InPiedi(come))
        {
            s.Passano(8); s.Silenzio(); s.Passano(21);
            AncoraInPiedi(s, $"{come}: 8 s + silenzio + 21 s");
            s.Passano(1);                                         // 30 secondi da quando ha finito di parlare, non dal silenzio
            TornatoADormire(s, $"{come}: 8 s + silenzio + 22 s");
        }
    }

    /// <summary>Un appuntamento detto alla buona mentre e' in piedi non si segna da solo: prima chiede "giusto?" come sempre.</summary>
    [Theory]
    [InlineData(3)] [InlineData(12)] [InlineData(28)]
    public void InPiedi_UnAppuntamento_ChiedePrimaGiusto(int secondi)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto", wake: true);
        s.Passano(secondi);
        s.Dice("domani alle dieci il notaio", wake: false);
        Assert.Equal("Domani alle 10 devi andare dal notaio: giusto?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        s.Passano(20);
        s.Dice("sì", wake: false);
        Assert.Single(s.Arch.Tutti());
    }

    // ------------------------------------------------------------ 30 secondi senza sentire niente
    [Theory]
    [MemberData(nameof(Situazioni))]
    public void TrentaSecondiDiSilenzio_LoDice_SiAddormenta_Sparisce(string come)
    {
        using var s = InPiedi(come);
        s.Passano(29);
        AncoraInPiedi(s, $"{come}, a 29 s");
        s.Passano(1);
        TornatoADormire(s, $"{come}, a 30 s");
        s.Passano(600);                                           // e resta cosi': non lo ridice, non ricompare
        TornatoADormire(s, $"{come}, dieci minuti dopo");
    }

    /// <summary>Da addormentato e nascosto lo richiama solo il nome: senza il nome non sente piu' niente, nemmeno un "sì".</summary>
    [Theory]
    [InlineData("che giorno è oggi")] [InlineData("che ore sono")] [InlineData("sì")] [InlineData("no")] [InlineData("grazie")] [InlineData("basta")]
    [InlineData("domani alle dieci il notaio")] [InlineData("cerca le mail di paypal")] [InlineData("aspetta")] [InlineData("resta qui")]
    public void TornatoADormire_SenzaIlNome_NonSentePiuNiente(string frase)
    {
        foreach (var dopo in new[] { 0, 1, 3, 10, 20, 120 })
        {
            using var s = DopoServeAltro();
            s.Passano(30);
            TornatoADormire(s, "a 30 s");
            s.Passano(dopo);
            int detto = s.Detto.Count, appuntamenti = s.Arch.Tutti().Count;
            s.Dice(frase, wake: false);
            Assert.True(s.Detto.Count == detto && s.Nascosto && s.Dorme && s.Arch.Tutti().Count == appuntamenti && s.Posta.Cercate.Count == 0,
                $"\"{frase}\" {dopo} s dopo essere tornato a dormire e' stata sentita" + Tutto(s));
        }
    }

    /// <summary>Richiamato col nome ricompare e risponde come sempre; e i 30 secondi ricominciano.</summary>
    [Theory]
    [InlineData("Ehi Ghiotto", "Dimmi!")]
    [InlineData("Ghiotto", "Dimmi!")]
    [InlineData("Ehi Ghiotto, che giorno è oggi", Risposta)]
    public void TornatoADormire_ColNome_Ricompare_EITrentaSecondiRicominciano(string chiamata, string atteso)
    {
        using var s = DopoServeAltro();
        s.Passano(45);
        TornatoADormire(s, "a 45 s");
        s.Dice(chiamata, wake: true);
        Assert.True(s.UltimaRisposta == atteso && !s.Nascosto && !s.Dorme && s.Modo == ModoAscolto.Comando, Tutto(s));
        s.Passano(29);
        Assert.True(!s.Dorme && !s.Nascosto && s.UltimaRisposta == atteso, Tutto(s));
        s.Dice(Richiesta, wake: false);                           // di nuovo in piedi: senza il nome
        Sentita(s, "29 s dopo essere stato richiamato");
        s.Passano(30);
        Assert.True(!s.Detto.Contains(Torno) && s.Dorme && s.Nascosto, Tutto(s));
    }

    /// <summary>Lo stesso richiamandolo con un clic o scrivendogli.</summary>
    [Fact]
    public void TornatoADormire_ColClicOScrivendo_Ricompare()
    {
        using (var s = DopoServeAltro())
        {
            s.Passano(40);
            s.Conv.Saluta().Wait(); s.Conv.Finito().Wait();
            Assert.True(s.UltimaRisposta == "Dimmi!" && !s.Nascosto && !s.Dorme, Tutto(s));
            s.Passano(15); s.Dice(Richiesta, wake: false);
            Sentita(s, "15 s dopo il clic");
        }
        using (var s = DopoServeAltro())
        {
            s.Passano(40);
            s.Scrive(Richiesta);
            Assert.True(s.UltimaRisposta == Risposta && !s.Nascosto && !s.Dorme, Tutto(s));
            s.Passano(15); s.Dice("che ore sono", wake: false);
            Assert.StartsWith("Sono le", s.UltimaRisposta);
        }
    }

    /// <summary>All'accensione si alza e saluta come sempre; poi valgono gli stessi 30 secondi.</summary>
    [Fact]
    public void AllAccensione_SalutaEPoiGliStessiTrentaSecondi()
    {
        using var s = new Simulatore();
        s.Conv.Saluta().Wait(); s.Conv.Finito().Wait();
        Assert.Equal("Dimmi!", s.UltimaRisposta);
        s.Passano(29);
        AncoraInPiedi(s, "29 s dopo il saluto dell'accensione");
        s.Passano(1);
        TornatoADormire(s, "30 s dopo il saluto dell'accensione");
    }

    // ------------------------------------------------------------ che cosa fa ripartire i 30 secondi
    /// <summary>Tutto quello a cui risponde li fa ripartire: contano da quando ha finito la sua ultima frase.</summary>
    [Fact]
    public void UnaFraseACuiRisponde_FaRipartireITrentaSecondi()
    {
        using var s = DopoServeAltro();
        for (int giro = 1; giro <= 4; giro++)
        {
            s.Passano(25);
            s.Dice(Richiesta, wake: false);
            Sentita(s, $"giro {giro}");
        }
        s.Passano(29);
        AncoraInPiedi(s, "29 s dopo l'ultima risposta (129 s dalla prima)");
        s.Passano(1);
        TornatoADormire(s, "30 s dopo l'ultima risposta");
    }

    /// <summary>Una frase senza il nome che non capisce (la TV, gente che parla in casa): resta zitto, non fa niente, e i 30
    /// secondi NON ripartono (restano quelli da quando ha finito di parlare lui).</summary>
    [Theory]
    [InlineData("restate con noi")] [InlineData("e adesso la pubblicità")] [InlineData("blabla bla")] [InlineData("arrivederci")]
    [InlineData("buonasera a tutti")]
    public void UnaFraseNonCapitaSenzaIlNome_Silenzio_ENonFaRipartireNiente(string frase)
    {
        foreach (var come in new[] { "serve altro", "nome da solo", "senza domanda" })
        foreach (var quando in new[] { 2, 10, 20, 28 })
        {
            using var s = InPiedi(come);
            s.Passano(quando);
            int detto = s.Detto.Count, appuntamenti = s.Arch.Tutti().Count;
            s.Dice(frase, wake: false);
            Assert.True(s.Detto.Count == detto && s.Arch.Tutti().Count == appuntamenti && s.Posta.Cercate.Count == 0,
                $"{come}: \"{frase}\" dopo {quando} s non e' passata in silenzio" + Tutto(s));
            AncoraInPiedi(s, $"{come}: dopo \"{frase}\" a {quando} s");
            // (il simulatore consegna la frase almeno un secondo e mezzo dopo che lui ha parlato)
            s.Passano(29 - Math.Max(quando, 2));
            AncoraInPiedi(s, $"{come}: a 29 s, con \"{frase}\" a {quando} s");
            s.Passano(1);
            TornatoADormire(s, $"{come}: a 30 s, con \"{frase}\" a {quando} s");
        }
    }

    /// <summary>Tante frasi non capite di fila (la TV accesa): sempre zitto, e a 30 secondi torna a dormire lo stesso.</summary>
    [Fact]
    public void LaTVAccesa_NonLoTieneSveglio()
    {
        using var s = DopoServeAltro();
        int detto = s.Detto.Count;
        foreach (var frase in new[] { "restate con noi", "e adesso la pubblicità", "ed è subito sera", "blabla bla", "buonasera a tutti", "a più tardi" })
        {
            s.Passano(4);
            s.Dice(frase, wake: false);
            Assert.True(s.Detto.Count == detto, $"\"{frase}\"" + Tutto(s));
        }
        AncoraInPiedi(s, "a 24 s");
        s.Passano(6);
        TornatoADormire(s, "a 30 s, con la TV accesa");
    }

    /// <summary>Detta col nome (o scritta) la stessa frase non capita ha la risposta di sempre, e i 30 secondi ripartono.</summary>
    [Fact]
    public void LaFraseNonCapita_ColNomeOScritta_RispondeComeSempre()
    {
        foreach (var scritta in new[] { false, true })
        foreach (var quando in new[] { 2, 20 })
        {
            using var s = DopoServeAltro();
            s.Passano(quando);
            if (scritta) s.Scrive("blabla bla"); else s.Dice("Ghiotto, blabla bla", wake: true);
            Assert.True(s.UltimaRisposta == NonCapito, $"scritta={scritta}, a {quando} s" + Tutto(s));
            s.Passano(29);
            AncoraInPiedi(s, $"scritta={scritta}: 29 s dopo \"non ho capito\"");
            s.Passano(1);
            TornatoADormire(s, $"scritta={scritta}: 30 s dopo \"non ho capito\"");
        }
    }

    /// <summary>Scrivere nella barra fa ripartire i 30 secondi a ogni lettera.</summary>
    [Fact]
    public void ScrivereNellaBarra_FaRipartireITrentaSecondi()
    {
        using var s = DopoServeAltro();
        s.Passano(20); s.Conv.InBarra("o");
        s.Passano(20); s.Conv.InBarra("os");
        s.Passano(20); s.Conv.InBarra("osp");
        s.Passano(29);
        AncoraInPiedi(s, "29 s dopo l'ultima lettera (89 s dalla sua frase)");
        s.Passano(1);
        TornatoADormire(s, "30 s dopo l'ultima lettera");
    }

    /// <summary>La barra che si svuota da sola (le parole dettate che ci passano e se ne vanno) non e' scrivere: non rimanda niente.</summary>
    [Fact]
    public void LaBarraVuota_NonRimandaNiente()
    {
        using var s = DopoServeAltro();
        s.Passano(10); s.Conv.InBarra("");
        s.Passano(10); s.Conv.InBarra(null);
        s.Passano(9);
        AncoraInPiedi(s, "a 29 s");
        s.Passano(1);
        TornatoADormire(s, "a 30 s");
    }

    /// <summary>Finche' sta scrivendo (o guarda un'anteprima aperta dalla barra) non se ne va: il timer resta armato e riprova,
    /// e appena ha finito torna a dormire (prima il timer si spegneva e non si addormentava piu').</summary>
    [Fact]
    public void MentreScrive_NonSeNeVa_PoiSi()
    {
        using var s = DopoServeAltro();
        s.Passano(25);
        s.StaScrivendo = true;
        s.Passano(120);
        AncoraInPiedi(s, "sta scrivendo da due minuti");
        s.Dice(Richiesta, wake: false);                           // e intanto ascolta ancora
        Sentita(s, "mentre scrive");
        s.Passano(60);
        AncoraInPiedi(s, "sta ancora scrivendo");
        s.StaScrivendo = false;
        s.Passano(1);
        TornatoADormire(s, "appena ha smesso di scrivere (i 30 secondi erano gia' passati)");
    }

    // ------------------------------------------------------------ la frase cominciata in tempo
    /// <summary>Una frase cominciata prima che scadano i 30 secondi si sente fino in fondo: intanto non torna a dormire.</summary>
    [Fact]
    public void LaFraseCominciataPrimaDeiTrentaSecondi_SiSenteFinoInFondo()
    {
        using var s = DopoServeAltro();
        s.Passano(29); s.Conv.InizioVoce(); s.Passano(5);
        AncoraInPiedi(s, "frase cominciata a 29 s, siamo a 34 s");
        s.Dice(Richiesta, wake: false);
        Sentita(s, "cominciata a 29 s, arrivata a 34 s");
        s.Passano(29);
        AncoraInPiedi(s, "29 s dopo la risposta");
        s.Passano(1);
        TornatoADormire(s, "30 s dopo la risposta");
    }

    /// <summary>Se quella frase poi non la capisce, torna a dormire subito (i 30 secondi erano gia' passati).</summary>
    [Fact]
    public void LaFraseCominciataInTempoMaNonCapita_PoiTornaADormire()
    {
        using var s = DopoServeAltro();
        s.Passano(29); s.Conv.InizioVoce(); s.Passano(4);
        int detto = s.Detto.Count;
        s.Dice("restate con noi", wake: false);
        NonSentita(s, detto, "\"restate con noi\"");
        s.Passano(1);
        TornatoADormire(s, "dopo la frase non capita");
    }

    /// <summary>Un rumore che il motore voce ha sentito cominciare e poi ha buttato via non lo tiene in piedi: se era vecchio
    /// non conta; se era appena cominciato lo aspetta al massimo 20 secondi.</summary>
    [Fact]
    public void UnRumoreSenzaFrase_NonLoTieneInPiedi()
    {
        using (var s = DopoServeAltro())
        {
            s.Passano(5); s.Conv.InizioVoce(); s.Passano(24);
            AncoraInPiedi(s, "a 29 s");
            s.Passano(1);
            TornatoADormire(s, "a 30 s, con un rumore a 5 s");
        }
        using (var s = DopoServeAltro())
        {
            s.Passano(28); s.Conv.InizioVoce(); s.Passano(19);
            AncoraInPiedi(s, "a 47 s, con un rumore a 28 s");
            s.Passano(2);
            TornatoADormire(s, "a 49 s, con un rumore a 28 s");
        }
    }

    /// <summary>Una frase cominciata DOPO i 30 secondi non lo ferma: sta gia' tornando a dormire.</summary>
    [Fact]
    public void LaFraseCominciataDopoITrentaSecondi_NonLoFerma()
    {
        using var s = DopoServeAltro();
        s.StaScrivendo = true;                                    // (per arrivare oltre i 30 secondi ancora in piedi)
        s.Passano(35); s.Conv.InizioVoce();
        s.StaScrivendo = false;
        s.Passano(1);
        TornatoADormire(s, "voce cominciata a 35 s");
    }

    // ------------------------------------------------------------ le sue domande rimaste senza risposta
    /// <summary>"...: giusto?" senza risposta: a 30 secondi torna a dormire e la domanda cade. Un "sì" detto dopo - senza il
    /// nome o col nome - non segna piu' niente.</summary>
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void GiustoSenzaRisposta_Cade_ENonSiSegnaPiu(bool silenzioDelMotore)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, segna il notaio domani alle 11", wake: true);
        Assert.Equal("Domani alle 11 devi andare dal notaio: giusto?", s.UltimaRisposta);
        if (silenzioDelMotore) { s.Passano(8); s.Silenzio(); s.Passano(21); } else s.Passano(29);
        AncoraInPiedi(s, "a 29 s");
        Assert.True(s.Cervello.AspettaRisposta);
        s.Passano(1);
        TornatoADormire(s, "a 30 s");
        Assert.False(s.Cervello.AspettaRisposta);
        Assert.Empty(s.Arch.Tutti());
        int detto = s.Detto.Count;
        s.Dice("sì", wake: false);
        NonSentita(s, detto, "\"sì\" senza il nome");
        Assert.Empty(s.Arch.Tutti());
        s.Dice("Ghiotto, sì", wake: true);                        // col nome lo sveglia, ma la domanda non c'e' piu'
        Assert.True(s.Arch.Tutti().Count == 0 && !s.UltimaRisposta.Contains("notaio"), Tutto(s));
        s.Dice("sì", wake: false);
        Assert.Empty(s.Arch.Tutti());
    }

    /// <summary>Risposto in tempo (anche al ventinovesimo secondo, senza il nome) si segna come sempre.</summary>
    [Theory]
    [InlineData(3)] [InlineData(12)] [InlineData(29)]
    public void GiustoConRispostaInTempo_SiSegna(int secondi)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, segna il notaio domani alle 11", wake: true);
        s.Passano(secondi);
        s.Dice("sì", wake: false);
        Assert.True(s.Arch.Tutti().Count == 1, $"\"sì\" dopo {secondi} s" + Tutto(s));
    }

    /// <summary>"A che ora?" senza risposta: l'appuntamento a meta' non si salva, e l'ora detta dopo non lo completa.</summary>
    [Fact]
    public void AppuntamentoAMeta_SenzaRisposta_NonSiSalva()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, segna il notaio domani", wake: true);
        Assert.Equal(AChe, s.UltimaRisposta);
        s.Passano(30);
        TornatoADormire(s, "a 30 s");
        Assert.True(!s.Cervello.AspettaRisposta && s.Arch.Tutti().Count == 0, Tutto(s));
        int detto = s.Detto.Count;
        s.Dice("alle undici", wake: false);
        NonSentita(s, detto, "\"alle undici\" senza il nome");
        s.Dice("Ghiotto, alle undici", wake: true);
        Assert.True(s.Arch.Tutti().Count == 0 && !s.UltimaRisposta.Contains("notaio"), Tutto(s));
    }

    /// <summary>"Cancello il dentista...?" senza risposta: non si cancella, nemmeno col "sì" detto dopo averlo richiamato.</summary>
    [Fact]
    public void CancelloSenzaRisposta_NonSiCancella()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(10) });
        s.Dice("Ehi Ghiotto, cancella il dentista", wake: true);
        Assert.Equal("Cancello il dentista di domani alle 10?", s.UltimaRisposta);
        s.Passano(30);
        TornatoADormire(s, "a 30 s");
        s.Dice("sì", wake: false);
        s.Dice("Ghiotto, sì", wake: true);
        s.Dice("sì", wake: false);
        Assert.True(s.Arch.Tutti().Count == 1, Tutto(s));
    }

    /// <summary>Anche "Ti serve altro?" senza risposta: non resta piu' sveglio ad aspettare per sempre.</summary>
    [Theory]
    [InlineData(60)] [InlineData(1800)]
    public void TiServeAltroSenzaRisposta_NonRestaSveglioPerSempre(int secondi)
    {
        foreach (var silenzio in new[] { true, false })
        {
            using var s = DopoServeAltro();
            if (silenzio) s.Silenzio();
            s.Passano(secondi);
            TornatoADormire(s, $"dopo {secondi} s (silenzio del motore: {silenzio})");
            Assert.False(s.Cervello.AspettaRisposta);
        }
    }

    /// <summary>Dopo una sua domanda, per qualche secondo, a una risposta che non capisce dice che non ha capito (come sempre),
    /// e i 30 secondi ripartono da li'.</summary>
    [Fact]
    public void DopoUnaSuaDomanda_LaRispostaNonCapita_LoDice()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, segna il notaio domani alle 11", wake: true);
        s.Passano(3);
        s.Dice("blabla bla", wake: false);
        Assert.True(s.UltimaRisposta == NonCapito && s.Detto.Count == 2, Tutto(s));
        s.Passano(29);
        AncoraInPiedi(s, "29 s dopo \"non ho capito\"");
        s.Passano(1);
        TornatoADormire(s, "30 s dopo \"non ho capito\"");
        Assert.Empty(s.Arch.Tutti());
    }

    // ------------------------------------------------------------ il promemoria che bussa
    static (Simulatore s, Appuntamento a) ConPromemoria(Action<Simulatore>? prima = null)
    {
        var s = new Simulatore();
        s.Attesa = t => t >= TimeSpan.FromSeconds(8) ? new TaskCompletionSource().Task : Task.CompletedTask;
        prima?.Invoke(s);
        var a = new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.AddMinutes(30), Avvisato = true };
        s.Arch.Salva(a);
        _ = s.Conv.Promemoria(new EventoPromemoria(a, s.Cervello.TestoPromemoria(a, s.Adesso), false));
        s.Conv.Finito().Wait();
        return (s, a);
    }

    /// <summary>Il promemoria che bussa non e' interrotto dai 30 secondi: non dice che torna a dormire, non si addormenta, e
    /// ascolta sempre (anche dopo due minuti).</summary>
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void IlPromemoriaCheBussa_NonEInterrottoDaiTrentaSecondi(bool eraInPiedi)
    {
        var (s, a) = ConPromemoria(eraInPiedi ? x => { x.Dice("Ehi Ghiotto", wake: true); x.Passano(10); } : null);
        using (s)
        {
            s.Passano(120);
            Assert.True(!s.Detto.Contains(Torno) && !s.Dorme && !s.Nascosto, Tutto(s));
            s.Dice("ho capito", wake: false);
            Assert.Equal("Bravo! Allora a dopo!", s.UltimaRisposta);
            Assert.True(s.Arch.Tutti().Single().Confermato);
            s.Passano(60);
            Assert.True(!s.Detto.Contains(Torno) && s.Dorme, Tutto(s));      // confermato: va a dormire come sempre, senza la frase
        }
    }

    // ------------------------------------------------------------ mentre si sdraia (il secondo e mezzo prima di sparire)
    /// <summary>Fa succedere una cosa nel secondo e mezzo in cui, passati i 30 secondi, si sta sdraiando per sparire.</summary>
    static Func<bool> MentreSiSdraia(Simulatore s, Action cosa)
    {
        bool fatto = false;
        s.Attesa = t =>
        {
            if (t == TimeSpan.FromMilliseconds(1500) && !fatto) { fatto = true; cosa(); }
            return Task.CompletedTask;
        };
        return () => fatto;
    }

    /// <summary>Richiamato col nome mentre si sta sdraiando: non si addormenta e non sparisce, risponde come sempre.</summary>
    [Fact]
    public void MentreSiSdraia_IlNome_LoFerma()
    {
        using var s = DopoServeAltro();
        var chiamato = MentreSiSdraia(s, () => s.Conv.Sentito("Ehi Ghiotto", wake: true, eco: false));
        s.Passano(30);
        Assert.True(chiamato() && !s.Detto.Contains(Torno) && s.UltimaRisposta == "Dimmi!" && !s.Dorme && !s.Nascosto, Tutto(s));
        Assert.DoesNotContain("[si nasconde]", s.Registro);
        s.Passano(20); s.Dice(Richiesta, wake: false);
        Sentita(s, "20 s dopo");
    }

    /// <summary>Si mettono a scrivere nella barra mentre si sta sdraiando: resta (non sparisce sotto le dita di chi scrive), e
    /// i 30 secondi ripartono da li'.</summary>
    [Fact]
    public void MentreSiSdraia_SiMettonoAScrivere_Resta()
    {
        using var s = DopoServeAltro();
        var scritto = MentreSiSdraia(s, () => s.Conv.InBarra("o"));
        s.Passano(30);
        Assert.True(scritto() && !s.Dorme && !s.Nascosto, Tutto(s));
        Assert.DoesNotContain("[si nasconde]", s.Registro);
        s.Conv.InBarra("");                                       // (ha cancellato la lettera: non sta piu' scrivendo)
        s.Passano(29);
        Assert.True(!s.Dorme && !s.Nascosto, Tutto(s));
        s.Dice(Richiesta, wake: false);                           // ed e' di nuovo in piedi: sente senza il nome
        Sentita(s, "29 s dopo aver scritto mentre si sdraiava");
        s.Passano(30);
        TornatoADormire(s, "30 s dopo");
    }

    /// <summary>"sì", "ok", "va bene", una frase qualunque sentiti senza il nome mentre si sta sdraiando non lo fermano e non
    /// hanno risposta: i 30 secondi sono passati, da li' ci vuole il nome.</summary>
    [Theory]
    [InlineData("sì")] [InlineData("ok")] [InlineData("va bene")] [InlineData("ok grazie")] [InlineData("che giorno è oggi")] [InlineData("restate con noi")]
    public void MentreSiSdraia_SenzaIlNome_NonLoFerma(string frase)
    {
        using var s = DopoServeAltro();
        int detto = s.Detto.Count;
        var sentita = MentreSiSdraia(s, () => s.Conv.Sentito(frase, wake: false, eco: false));
        s.Passano(30);
        Assert.True(sentita() && s.Detto.Count == detto, Tutto(s));
        TornatoADormire(s, $"\"{frase}\" mentre si sdraiava");
    }

    /// <summary>Con la domanda "...: giusto?" lasciata cadere, il "sì" detto mentre si sdraia non segna niente.</summary>
    [Fact]
    public void MentreSiSdraia_IlSiAllaDomandaCaduta_NonSegnaNiente()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, segna il notaio domani alle 11", wake: true);
        Assert.EndsWith("giusto?", s.UltimaRisposta);
        var sentita = MentreSiSdraia(s, () => s.Conv.Sentito("sì", wake: false, eco: false));
        s.Passano(30);
        Assert.True(sentita(), Tutto(s));
        TornatoADormire(s, "\"sì\" mentre si sdraiava");
        Assert.Empty(s.Arch.Tutti());
    }

    // ------------------------------------------------------------ quando non e' in piedi
    /// <summary>Dopo "nasconditi" e' nascosto: senza il nome non sente niente, e non dice nessuna frase del sonno.</summary>
    [Fact]
    public void Nascosto_SenzaIlNomeNonSente_ENonDiceNiente()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, nasconditi", wake: true);
        Assert.True(s.Nascosto && s.Modo == ModoAscolto.ParolaMagica, Tutto(s));
        s.Passano(3);
        int detto = s.Detto.Count;
        s.Dice("che ore sono", wake: false);
        s.Passano(60);
        Assert.True(s.Detto.Count == detto && s.Nascosto, Tutto(s));
    }

    /// <summary>Fatto sparire a mano mentre e' in piedi: niente frase, niente microfono aperto.</summary>
    [Fact]
    public void NascostoAMano_NienteFrase()
    {
        using var s = DopoServeAltro();
        s.Passano(10);
        s.Imp.GattoVisibile = false; s.Conv.Nascosto(); s.Conv.Finito().Wait();
        Assert.Equal(ModoAscolto.ParolaMagica, s.Modo);
        int detto = s.Detto.Count;
        s.Dice(Richiesta, wake: false);
        s.Passano(60);
        Assert.True(s.Detto.Count == detto, Tutto(s));
    }

    /// <summary>Col calendario grande aperto: in piedi ascolta allo stesso modo e a 30 secondi lo dice e si addormenta, ma
    /// (come prima) non sparisce finche' il calendario e' aperto; da addormentato lo sveglia solo il nome.</summary>
    [Fact]
    public void ColCalendarioGrandeAperto_SiAddormentaMaNonSparisce()
    {
        using var s = DopoServeAltro();
        s.CalendarioAperto = true;
        s.Passano(20);
        s.Dice(Richiesta, wake: false);
        Sentita(s, "col calendario aperto, a 20 s");
        s.Passano(30);
        Assert.True(!s.Detto.Contains(Torno) && s.Dorme && !s.Nascosto, Tutto(s));
        Assert.DoesNotContain("[si nasconde]", s.Registro);
        int detto = s.Detto.Count;
        s.Dice(Richiesta, wake: false);
        NonSentita(s, detto, "addormentato col calendario aperto");
        s.Dice("Ehi Ghiotto, " + Richiesta, wake: true);
        Assert.True(s.UltimaRisposta == Risposta && !s.Dorme, Tutto(s));
    }
}
