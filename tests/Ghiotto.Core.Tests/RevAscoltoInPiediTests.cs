using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// ASCOLTO-30, dopo un elenco di cose trovate ("Ho trovato i seguenti risultati."): e' in piedi, quindi ascolta senza il nome
/// finche' non torna a dormire (con ASCOLTO-5 solo per 5 secondi). "la seconda" la apre, "aprila" chiede "Quale? Dimmi il
/// numero.", "grazie" risponde "Prego! Ti serve altro?", una richiesta nuova la fa; quello che non capisce lo lascia passare
/// in silenzio e i 30 secondi non ripartono. Dopo 30 secondi senza sentire niente lo dice, si addormenta e sparisce: l'elenco
/// resta sullo schermo com'era, e col nome si sceglie ancora. Una sua domanda ("Vuoi che la apra?", "Quale?") rimasta senza
/// risposta cade quando torna a dormire.
/// </summary>
public class RevAscoltoInPiediTests
{
    const string Torno = "Immagino tu non abbia più bisogno di me al momento, torno a dormire. Se ti servo chiamami.";

    /// <summary>Ha appena mostrato l'elenco delle due bollette (cercate a voce col nome, oppure scritte nella barra).</summary>
    static (Simulatore s, ComputerFinto pc) DopoLElenco(bool scritto = false)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        s.Manda(scritto ? "bolletta" : "cerca la bolletta", scritto);
        Assert.True(s.Azioni[^1].File is { Count: 2 } && s.Azioni[^1].Voce == RicercaBanco.Trovati, s.ToString());
        Assert.False(s.Cervello.AspettaRisposta);                // nessuna domanda in sospeso, nemmeno "Ti serve altro?"
        return (s, pc);
    }

    static string Tutto(Simulatore s) => "\n" + s + "\n--- log\n" + string.Join("\n", s.Log.TakeLast(8));
    static void TornatoADormire(Simulatore s, string cosa) =>
        // (la frase del sonno e' stata tolta, chiesto dall'utente: sparisce senza dire niente)
        Assert.True(!s.Detto.Contains(Torno) && s.Dorme && s.Nascosto && s.Modo == ModoAscolto.ParolaMagica,
            $"{cosa}: ha detto la frase del sonno (tolta), o non e' addormentato e nascosto" + Tutto(s));
    static void AncoraInPiedi(Simulatore s, string cosa) =>
        Assert.True(!s.Dorme && !s.Nascosto && !s.Detto.Contains(Torno) && s.Modo == ModoAscolto.Comando && s.Conv.AscoltaTutto(wake: false),
            $"{cosa}: non e' piu' in piedi ad ascoltare" + Tutto(s));

    // ------------------------------------------------------------ in piedi davanti all'elenco: si sceglie senza il nome
    [Theory]
    [InlineData("la seconda", RicercaBanco.Ott)]
    [InlineData("il secondo", RicercaBanco.Ott)]
    [InlineData("2", RicercaBanco.Ott)]
    [InlineData("due", RicercaBanco.Ott)]
    [InlineData("apri la seconda", RicercaBanco.Ott)]
    [InlineData("apri il 2", RicercaBanco.Ott)]
    [InlineData("la numero due", RicercaBanco.Ott)]
    [InlineData("l'ultima", RicercaBanco.Ott)]
    [InlineData("la prima", RicercaBanco.Nov)]
    [InlineData("apri la prima", RicercaBanco.Nov)]
    [InlineData("la prima grazie", RicercaBanco.Nov)]
    [InlineData("1", RicercaBanco.Nov)]
    public void InPiedi_LaSceltaSenzaIlNome_Apre(string frase, string file)
    {
        foreach (var scritto in new[] { false, true })
        foreach (var secondi in new[] { 2, 4, 6, 15, 29 })
        {
            var (s, pc) = DopoLElenco(scritto);
            using (s)
            {
                s.Passano(secondi);
                s.Dice(frase, wake: false);
                Assert.True(pc.Aperti.SequenceEqual(new[] { file }), $"\"{frase}\" {secondi} s dopo l'elenco{(scritto ? " (cercato scrivendo)" : "")}" + Tutto(s));
                Assert.StartsWith("Ecco qua.", s.UltimaRisposta);
            }
        }
    }

    /// <summary>Tornato a dormire (30 secondi di silenzio) senza il nome non sente piu' niente: non risponde e non apre.
    /// L'elenco e' rimasto sullo schermo: col nome si sceglie ancora.</summary>
    [Theory]
    [InlineData("la seconda")] [InlineData("2")] [InlineData("apri la seconda")] [InlineData("la prima")]
    [InlineData("aprila")] [InlineData("sì")] [InlineData("ok")] [InlineData("no")] [InlineData("grazie")] [InlineData("basta")]
    [InlineData("che ore sono")] [InlineData("cerca il referto")]
    public void TornatoADormire_SenzaIlNome_NonRispondeENonApre(string frase)
    {
        foreach (var scritto in new[] { false, true })
        foreach (var secondi in new[] { 30, 31, 60 })
        {
            var (s, pc) = DopoLElenco(scritto);
            using (s)
            {
                int nascosti = s.RisultatiNascosti;
                s.Passano(secondi);
                TornatoADormire(s, $"{secondi} s dopo l'elenco");
                Assert.True(s.RisultatiNascosti == nascosti && s.ElencoFinoA != null, "l'elenco non e' rimasto sullo schermo" + Tutto(s));
                int detto = s.Detto.Count, cercate = pc.Chiesti.Count;
                s.Dice(frase, wake: false);
                Assert.True(s.Detto.Count == detto && pc.Aperti.Count == 0 && !s.HaAperto() && pc.Chiesti.Count == cercate && s.Nascosto,
                    $"\"{frase}\" {secondi} s dopo l'elenco e' stata sentita" + Tutto(s));
                s.Dice("Ghiotto, la seconda", wake: true);
                Assert.True(pc.Aperti.SequenceEqual(new[] { RicercaBanco.Ott }) && !s.Nascosto, $"col nome, dopo \"{frase}\" a {secondi} s" + Tutto(s));
            }
        }
    }

    /// <summary>"aprila" senza dire quale: chiede quale e non apre niente; la risposta vale finche' e' in piedi.</summary>
    [Theory]
    [InlineData("aprila")] [InlineData("aprilo")] [InlineData("apri")] [InlineData("apri pure")] [InlineData("aprimela")] [InlineData("fammela vedere")]
    public void InPiedi_Aprila_ChiedeQuale(string frase)
    {
        foreach (var poi in new[] { 3, 8, 29 })
        {
            var (s, pc) = DopoLElenco();
            using (s)
            {
                s.Passano(20);
                s.Dice(frase, wake: false);
                Assert.True(s.UltimaRisposta == RicercaBanco.Quale && pc.Aperti.Count == 0, $"\"{frase}\"" + Tutto(s));
                s.Passano(poi);
                s.Dice("la seconda", wake: false);
                Assert.True(pc.Aperti.SequenceEqual(new[] { RicercaBanco.Ott }), $"\"la seconda\" {poi} s dopo \"Quale?\"" + Tutto(s));
            }
        }
    }

    /// <summary>"Quale? Dimmi il numero." senza risposta: a 30 secondi torna a dormire e la domanda cade.</summary>
    [Fact]
    public void QualeSenzaRisposta_Cade()
    {
        var (s, pc) = DopoLElenco();
        using (s)
        {
            s.Passano(3);
            s.Dice("aprila", wake: false);
            Assert.Equal(RicercaBanco.Quale, s.UltimaRisposta);
            s.Passano(29);
            AncoraInPiedi(s, "29 s dopo \"Quale?\"");
            s.Passano(1);
            TornatoADormire(s, "30 s dopo \"Quale?\"");
            Assert.False(s.Cervello.AspettaRisposta);
            int detto = s.Detto.Count;
            s.Dice("la seconda", wake: false);
            Assert.True(s.Detto.Count == detto && pc.Aperti.Count == 0, Tutto(s));
        }
    }

    /// <summary>Un numero che nell'elenco non c'e': lo dice, e la scelta giusta dopo vale.</summary>
    [Fact]
    public void InPiedi_UnNumeroCheNonCE_LoDice()
    {
        var (s, pc) = DopoLElenco();
        using (s)
        {
            s.Passano(12);
            s.Dice("la terza", wake: false);
            Assert.True(s.UltimaRisposta == "Nella lista ce ne sono solo 2." && pc.Aperti.Count == 0, Tutto(s));
            s.Passano(20);
            s.Dice("la seconda", wake: false);
            Assert.True(pc.Aperti.SequenceEqual(new[] { RicercaBanco.Ott }), Tutto(s));
        }
    }

    [Theory]
    [InlineData(3)] [InlineData(20)]
    public void InPiedi_Grazie_Prego(int secondi)
    {
        var (s, pc) = DopoLElenco();
        using (s)
        {
            s.Passano(secondi);
            s.Dice("grazie", wake: false);
            Assert.True(s.UltimaRisposta == "Prego! Ti serve altro?" && pc.Aperti.Count == 0, Tutto(s));
        }
    }

    /// <summary>"basta", "vai a dormire" lo mandano a dormire come quando si dicono col nome, senza la frase dei 30 secondi (qui
    /// senza il classificatore finto delle altre prove, che non riconosce niente: decidono le regole).</summary>
    [Theory]
    [InlineData("basta")] [InlineData("basta così")] [InlineData("vai a dormire")]
    public void InPiedi_Basta_LoMandaADormire(string frase)
    {
        foreach (var secondi in new[] { 3, 20 })
        {
            using var s = new Simulatore();
            var pc = new ComputerFinto(); s.Cervello.Computer = pc;
            s.Dice("Ehi Ghiotto, cerca la bolletta", wake: true);
            Assert.True(s.Azioni[^1].File is { Count: 2 }, s.ToString());
            s.Passano(secondi);
            s.Dice(frase, wake: false);
            Assert.True(s.UltimaRisposta == "Va bene, a dopo!" && s.Dorme && pc.Aperti.Count == 0, Tutto(s));
            s.Passano(60);
            Assert.DoesNotContain(Torno, s.Detto);
        }
    }

    /// <summary>Una richiesta nuova detta normalmente la fa, come dopo "Ti serve altro?".</summary>
    [Theory]
    [InlineData(3)] [InlineData(25)]
    public void InPiedi_UnaRichiestaNuova_LaFa(int secondi)
    {
        var (s, pc) = DopoLElenco();
        using (s)
        {
            s.Passano(secondi);
            s.Dice("che giorno è oggi", wake: false);
            Assert.True(s.UltimaRisposta == "Oggi è martedì 15 dicembre 2026. Ti serve altro?" && pc.Aperti.Count == 0, Tutto(s));
        }
        (s, pc) = DopoLElenco();
        using (s)
        {
            s.Passano(secondi);
            s.Dice("cerca il referto", wake: false);
            Assert.True(s.UltimaRisposta.EndsWith("Vuoi che la apra?") && s.Azioni[^1].File is { Count: 1 } && pc.Aperti.Count == 0, Tutto(s));
        }
    }

    /// <summary>Un appuntamento detto mentre e' in piedi davanti all'elenco non si segna da solo: prima chiede "giusto?" come sempre.</summary>
    [Theory]
    [InlineData(3)] [InlineData(25)]
    public void InPiedi_UnAppuntamento_ChiedePrimaGiusto(int secondi)
    {
        var (s, pc) = DopoLElenco();
        using (s)
        {
            s.Passano(secondi);
            s.Dice("ricordami di comprare il pane domani alle nove", wake: false);
            Assert.True(s.UltimaRisposta == "Domani alle 9 devi comprare il pane: giusto?" && s.Arch.Tutti().Count == 0, Tutto(s));
        }
    }

    /// <summary>Quello che sente senza il nome e non capisce (la TV, un saluto, la sua stessa voce risentita) lo lascia passare
    /// in silenzio: non risponde, non apre, non segna, non cerca. L'elenco resta li' e subito dopo si sceglie ancora; e i 30
    /// secondi non ripartono.</summary>
    [Theory]
    [InlineData("restate con noi")] [InlineData("e adesso la pubblicità")] [InlineData("arrivederci")] [InlineData("blabla bla")]
    [InlineData("domani alle dieci andiamo dal notaio")] [InlineData("tra un'ora comincia il film")]
    [InlineData("ho trovato i seguenti risultati")]
    public void InPiedi_UnaFraseNonCapita_Silenzio(string frase)
    {
        var (s, pc) = DopoLElenco();
        using (s)
        {
            s.Passano(12);
            int detto = s.Detto.Count, cercate = pc.Chiesti.Count;
            s.Dice(frase, wake: false);
            Assert.True(s.Detto.Count == detto && pc.Aperti.Count == 0 && pc.Chiesti.Count == cercate && s.Arch.Tutti().Count == 0 && !s.Dorme && !s.Nascosto,
                $"\"{frase}\" 12 s dopo l'elenco" + Tutto(s));
            Assert.Empty(s.Posta.Cercate);
            s.Passano(17);                                        // siamo a 29 secondi dall'elenco: ascolta ancora
            s.Dice("la seconda", wake: false);
            Assert.True(pc.Aperti.SequenceEqual(new[] { RicercaBanco.Ott }), $"\"la seconda\" 29 s dopo l'elenco, con \"{frase}\" in mezzo" + Tutto(s));
        }
        (s, pc) = DopoLElenco();
        using (s)
        {
            s.Passano(12); s.Dice(frase, wake: false);
            s.Passano(17);
            AncoraInPiedi(s, $"a 29 s, con \"{frase}\" in mezzo");
            s.Passano(1);                                         // a 30 secondi: la frase non capita non ha allungato niente
            TornatoADormire(s, $"a 30 s, con \"{frase}\" in mezzo");
            int detto = s.Detto.Count;
            s.Dice("la seconda", wake: false);
            Assert.True(s.Detto.Count == detto && pc.Aperti.Count == 0, $"\"la seconda\" dopo essere tornato a dormire, con \"{frase}\" in mezzo" + Tutto(s));
        }
    }

    // ------------------------------------------------------------ i 30 secondi, e il microfono
    /// <summary>Una frase cominciata prima dei 30 secondi e arrivata dopo vale; cominciata dopo, no (sta gia' tornando a dormire).</summary>
    [Fact]
    public void LaFraseCominciataPrimaDeiTrentaSecondi_Vale()
    {
        var (s, pc) = DopoLElenco();
        using (s)
        {
            s.Passano(29); s.Conv.InizioVoce(); s.Passano(3);
            Assert.Equal(ModoAscolto.Comando, s.Modo);            // la frase sta arrivando: non e' ancora tornato a dormire
            s.Dice("la seconda", wake: false);
            Assert.True(pc.Aperti.SequenceEqual(new[] { RicercaBanco.Ott }), Tutto(s));
        }
        (s, pc) = DopoLElenco();
        using (s)
        {
            s.Passano(31); s.Conv.InizioVoce(); s.Passano(1);
            int detto = s.Detto.Count;
            s.Dice("la seconda", wake: false);
            Assert.True(s.Detto.Count == detto && pc.Aperti.Count == 0, Tutto(s));
        }
    }

    /// <summary>Il microfono ascolta tutto finche' e' in piedi: 29 secondi; al trentesimo lo dice, si addormenta e sparisce
    /// (con ASCOLTO-5 dopo 5 secondi aspettava il nome, e dopo altri 30 si addormentava senza dire niente).</summary>
    [Fact]
    public void IlMicrofono_ApertoFinoATrentaSecondi_PoiTornaADormire()
    {
        var (s, pc) = DopoLElenco();
        using (s)
        {
            for (int i = 0; i < 29; i++)
            {
                Assert.True(s.Modo == ModoAscolto.Comando && s.Conv.AscoltaTutto(wake: false), $"dopo {i} s" + Tutto(s));
                s.Passano(1);
            }
            AncoraInPiedi(s, "a 29 s");
            s.Passano(1);
            TornatoADormire(s, "a 30 s");
            Assert.False(s.Conv.AscoltaTutto(wake: false));
            Assert.True(s.Conv.AscoltaTutto(wake: true));
        }
    }

    /// <summary>Il motore voce avvisa "nessuno ha parlato": resta in piedi ad ascoltare e i 30 secondi non ricominciano.</summary>
    [Fact]
    public void IlSilenzioDelMotoreVoce_NonCambiaNiente()
    {
        var (s, pc) = DopoLElenco();
        using (s)
        {
            s.Passano(8); s.Silenzio(); s.Passano(12);
            Assert.Equal(ModoAscolto.Comando, s.Modo);
            s.Dice("la seconda", wake: false);
            Assert.True(pc.Aperti.SequenceEqual(new[] { RicercaBanco.Ott }), Tutto(s));
        }
        (s, pc) = DopoLElenco();
        using (s)
        {
            s.Passano(8); s.Silenzio(); s.Passano(21);
            AncoraInPiedi(s, "8 s + silenzio + 21 s");
            s.Passano(1);
            TornatoADormire(s, "8 s + silenzio + 22 s");
        }
    }

    // ------------------------------------------------------------ gli altri elenchi e le sue domande
    /// <summary>L'elenco degli appuntamenti trovati col tasto Calendario: lo stesso.</summary>
    [Fact]
    public void ElencoDegliAppuntamenti_InPiediSiSceglie_TornatoADormireNo()
    {
        static Simulatore ConTreDentisti()
        {
            var (s, _) = RicercaBanco.Nuovo();
            foreach (var q in new[] { new DateTime(2026, 12, 16, 17, 0, 0), new DateTime(2026, 11, 3, 10, 0, 0), new DateTime(2027, 1, 12, 9, 30, 0) })
                s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = q });
            s.Cervello.FiltroCerca = "calendario";
            s.Dice("Ehi Ghiotto, cerca il dentista", wake: true);
            Assert.True(s.Azioni[^1].Appuntamenti is { Count: 3 } && s.UltimaRisposta == RicercaBanco.Trovati, s.ToString());
            return s;
        }
        foreach (var secondi in new[] { 3, 15, 29 })
        {
            using var s = ConTreDentisti();
            s.Passano(secondi);
            s.Dice("il secondo", wake: false);
            Assert.True(s.Azioni[^1].Calendario == new DateOnly(2027, 1, 12) && s.UltimaRisposta.EndsWith("Ti serve altro?"), $"dopo {secondi} s" + Tutto(s));
        }
        using (var s = ConTreDentisti())
        {
            s.Passano(30);
            TornatoADormire(s, "a 30 s");
            int detto = s.Detto.Count;
            s.Dice("il secondo", wake: false);
            s.Dice("due", wake: false);
            Assert.True(s.Detto.Count == detto, Tutto(s));
            s.Dice("Ehi Ghiotto, il secondo", wake: true);
            Assert.True(s.Azioni[^1].Calendario == new DateOnly(2027, 1, 12), Tutto(s));
        }
    }

    /// <summary>Una cosa sola trovata: "Vuoi che la apra?" e' una sua domanda, il si' senza il nome vale finche' e' in piedi.</summary>
    [Theory]
    [InlineData(3)] [InlineData(6)] [InlineData(20)] [InlineData(29)]
    public void UnaCosaSola_VuoiCheLaApra_IlSiValeFinoATrentaSecondi(int secondi)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, cerca il referto", wake: true);
            Assert.EndsWith("Vuoi che la apra?", s.UltimaRisposta);
            s.Passano(secondi);
            s.Dice("sì", wake: false);
            Assert.True(pc.Aperti.SequenceEqual(new[] { RicercaBanco.Referto }), $"\"sì\" {secondi} s dopo \"Vuoi che la apra?\"" + Tutto(s));
        }
    }

    /// <summary>"Vuoi che la apra?" senza risposta: a 30 secondi torna a dormire e la domanda cade. Un "sì" detto dopo - senza
    /// il nome, o col nome dopo averlo richiamato - non apre piu' niente (prima restava sveglio ad aspettare per due minuti).</summary>
    [Theory]
    [InlineData(30)] [InlineData(60)] [InlineData(110)]
    public void UnaCosaSola_VuoiCheLaApra_SenzaRispostaCade(int secondi)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, cerca il referto", wake: true);
            Assert.EndsWith("Vuoi che la apra?", s.UltimaRisposta);
            s.Passano(secondi);
            TornatoADormire(s, $"{secondi} s dopo \"Vuoi che la apra?\"");
            s.Dice("sì", wake: false);
            s.Dice("Ghiotto, sì", wake: true);
            s.Dice("sì", wake: false);
            Assert.True(pc.Aperti.Count == 0 && !s.HaAperto(), $"\"sì\" {secondi} s dopo \"Vuoi che la apra?\" ha aperto" + Tutto(s));
        }
    }

    /// <summary>L'avviso del tasto premuto a barra vuota ("Non hai ancora scritto niente: scrivi cosa cerco tra le foto.") e' una
    /// sua frase come le altre: resta in piedi ad ascoltare, e dopo 30 secondi di silenzio torna a dormire.</summary>
    [Theory]
    [InlineData("foto", "tra le foto")]
    [InlineData("email", "nelle email")]
    [InlineData("calendario", "nel calendario")]
    public void DopoIlTastoABarraVuota_InPiediComeSempre(string tasto, string dove)
    {
        foreach (var secondi in new[] { 2, 4, 6, 20, 29, 30, 40 })
        {
            using var s = new Simulatore();
            s.Dice("Ehi Ghiotto", wake: true);
            s.Passano(8);
            s.Conv.FiltroCambiato(tasto).Wait(); s.Conv.Finito().Wait();
            Assert.Equal("Dimmi!", s.UltimaRisposta); _ = dove;      // (il tasto a barra vuota non dice piu' niente: i 30 secondi ripartono da li')
            Assert.False(s.Cervello.AspettaRisposta);
            Assert.Equal(ModoAscolto.Comando, s.Modo);
            s.Passano(secondi);
            bool sente = secondi < 30;
            int detto = s.Detto.Count;
            if (!sente) TornatoADormire(s, $"{secondi} s dopo l'avviso del tasto {tasto}");
            s.Dice("che ore sono", wake: false);
            Assert.True(sente == s.Detto.Count > detto, $"\"che ore sono\" {secondi} s dopo l'avviso del tasto {tasto}" + Tutto(s));
            if (sente) Assert.StartsWith("Sono le", s.UltimaRisposta);
            else
            {
                s.Dice("Ehi Ghiotto, che ore sono", wake: true);
                Assert.StartsWith("Sono le", s.UltimaRisposta);
            }
        }
    }
}
