using Ghiotto.Core;

namespace Ghiotto.Core.Tests;

/// <summary>
/// Decisione 14, il tasto "Calendario": con quel tasto acceso quello che si scrive (e quello che si cerca a voce) si cerca SOLO
/// tra gli appuntamenti, futuri e passati, non cancellati. Prima quelli che devono venire, poi quelli passati. Una riga si
/// sceglie col numero (o col clic) e apre il calendario su quel giorno.
/// </summary>
public class TastoCalendarioTests
{
    const string Niente = "Non ho trovato niente nel calendario.";
    static readonly DateOnly Domani = new(2026, 12, 16), Gennaio = new(2027, 1, 12), Novembre = new(2026, 11, 3), Giovedi = new(2026, 12, 17);

    static Appuntamento Metti(Simulatore s, string titolo, DateTime quando, bool cancellato = false)
    {
        var a = new Appuntamento { Titolo = titolo, Inizio = quando, Cancellato = cancellato };
        s.Arch.Salva(a);
        return a;
    }

    /// <summary>Oggi e' martedi' 15 dicembre 2026, le 10.</summary>
    static (Simulatore s, ComputerFinto pc) ConAgenda(string filtro = "calendario", bool vero = false)
    {
        var (s, pc) = RicercaBanco.Nuovo(vero);
        Metti(s, "dentista", new DateTime(2026, 12, 16, 17, 0, 0));                          // domani
        Metti(s, "dentista", new DateTime(2026, 11, 3, 10, 0, 0));                           // gia' passato
        Metti(s, "oculista", new DateTime(2026, 12, 17, 9, 0, 0));                           // giovedi'
        Metti(s, "dentista", new DateTime(2027, 1, 12, 9, 30, 0));                           // tra un mese
        Metti(s, "pranzo da Maria", new DateTime(2026, 12, 20, 13, 0, 0));                   // domenica
        Metti(s, "ginnastica", new DateTime(2026, 12, 18, 18, 0, 0), cancellato: true);      // cancellata
        Metti(s, "pranzo di Natale", new DateTime(2026, 12, 25, 13, 0, 0));
        s.Cervello.FiltroCerca = filtro;
        return (s, pc);
    }

    static string Righe(Risposta r) => string.Join(" | ", (r.Appuntamenti ?? new List<Appuntamento>()).Select(a => $"{a.Titolo} {a.Inizio:dd/MM/yy HH:mm}"));
    const string TreDentisti = "dentista 16/12/26 17:00 | dentista 12/01/27 09:30 | dentista 03/11/26 10:00";

    /// <summary>L'ultima risposta ha aperto il calendario su quel giorno, con quell'appuntamento in evidenza.</summary>
    static void Aperto(Simulatore s, DateOnly giorno, string titolo)
    {
        var r = s.Azioni[^1];
        Assert.True(r.Calendario == giorno, s.ToString());
        Assert.True(r.Evidenzia is long id && s.Arch.PerId(id) is { } a && a.Titolo == titolo && DateOnly.FromDateTime(a.Inizio) == giorno, s.ToString());
        Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
    }
    static bool HaApertoIlCalendario(Simulatore s) => s.Azioni.Any(a => a.Calendario != null || a.Evidenzia != null);

    // ------------------------------------------------------------------ cercare
    [Theory]
    [InlineData("dentista", true)]
    [InlineData("Dentista", true)]
    [InlineData("il dentista", true)]
    [InlineData("dent", true)]
    [InlineData("cerca dentista", true)]
    [InlineData("cerca il dentista", false)]
    [InlineData("trova il dentista", false)]
    [InlineData("trovami il dentista", false)]
    [InlineData("cercami dentista", false)]
    [InlineData("cerca dentista", false)]
    public void PiuAppuntamenti_ElencoCoiProssimiInAlto_ENessunaDomanda(string frase, bool scritto)
    {
        var (s, pc) = ConAgenda();
        using (s)
        {
            s.Manda(frase, scritto);
            var r = s.Azioni[^1];
            Assert.True(Righe(r) == TreDentisti, s + "\n" + Righe(r));           // prima domani, poi gennaio, poi quello passato
            Assert.Equal(RicercaBanco.Trovati, s.UltimaRisposta);              // dice solo che li ha trovati
            Assert.False(s.Cervello.AspettaRisposta);                          // nessuna domanda in sospeso
            Assert.Null(r.Calendario);                                         // il calendario non si apre da solo
            Assert.Empty(pc.Chiesti);                                          // nel computer non si guarda
            Assert.Empty(s.Posta.Cercate);                                     // e nemmeno nella posta
            Assert.Contains("[lista appuntamenti: 3]", s.Registro);
            // (ASCOLTO-30: e' in piedi, quindi ascolta anche senza il nome come dopo ogni sua frase; dopo 30 secondi senza sentire
            // niente lo dice e torna a dormire, e da li' solo il nome. L'elenco resta sullo schermo.)
            Assert.Equal(ModoAscolto.Comando, s.Modo);
            int nascosti = s.RisultatiNascosti;
            s.Passano(30);
            Assert.True(s.Dorme && s.Nascosto, s.ToString());
            Assert.Equal(ModoAscolto.ParolaMagica, s.Modo);
            Assert.Equal(nascosti, s.RisultatiNascosti);
        }
    }

    [Theory]
    [InlineData("oculista", true, "giovedì 17 dicembre alle 9 devi andare dall'oculista")]
    [InlineData("cerca l'oculista", false, "giovedì 17 dicembre alle 9 devi andare dall'oculista")]
    [InlineData("trovami l'oculista", false, "giovedì 17 dicembre alle 9 devi andare dall'oculista")]
    [InlineData("maria", true, "domenica 20 dicembre alle 13")]
    [InlineData("novembre", true, "martedì 3 novembre alle 10, dal dentista")]      // uno gia' passato si dice senza "devi"
    public void UnoSolo_LoDice_ELoMostra(string frase, bool scritto, string dice)
    {
        var (s, pc) = ConAgenda();
        using (s)
        {
            s.Manda(frase, scritto);
            Assert.True(s.Azioni[^1].Appuntamenti is { Count: 1 }, s.ToString());
            Assert.StartsWith("Ho trovato un appuntamento: " + dice, s.UltimaRisposta);
            Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
            Assert.Empty(pc.Chiesti);
            Assert.Empty(s.Posta.Cercate);
        }
    }

    [Theory]
    [InlineData("pizza", true)]
    [InlineData("ginnastica", true)]                    // c'era, ma e' stata cancellata
    [InlineData("bolletta", true)]                      // nel computer ci sarebbe: col tasto Calendario non si guarda
    [InlineData("paypal", true)]                        // nella posta ci sarebbe
    [InlineData("natale 2019", true)]
    [InlineData("cerca la bolletta", false)]
    [InlineData("trovami le foto di natale", false)]
    [InlineData("cerca paypal", false)]
    [InlineData("cerca word", false)]
    public void Niente_LoDice_ENonCercaAltrove(string frase, bool scritto)
    {
        var (s, pc) = ConAgenda();
        using (s)
        {
            s.Manda(frase, scritto);
            Assert.Equal(Niente, s.UltimaRisposta);
            Assert.Null(s.Azioni[^1].Appuntamenti);
            Assert.Empty(pc.Chiesti);
            Assert.Empty(s.Posta.Cercate);
            Assert.Empty(pc.Aperti);
        }
    }

    /// <summary>Si cerca anche per giorno e per periodo, non solo per nome.</summary>
    [Theory]
    [InlineData("domani", "dentista 16/12/26 17:00")]
    [InlineData("dopodomani", "oculista 17/12/26 09:00")]
    [InlineData("giovedì", "oculista 17/12/26 09:00")]
    [InlineData("domenica", "pranzo da Maria 20/12/26 13:00")]
    [InlineData("16 dicembre", "dentista 16/12/26 17:00")]
    [InlineData("3 novembre", "dentista 03/11/26 10:00")]
    [InlineData("gennaio", "dentista 12/01/27 09:30")]
    [InlineData("dentista gennaio", "dentista 12/01/27 09:30")]
    [InlineData("dentista domani", "dentista 16/12/26 17:00")]
    [InlineData("dentista domani alle 5", "dentista 16/12/26 17:00")]          // col tasto acceso e' una ricerca, non un appuntamento nuovo
    [InlineData("questa settimana", "dentista 16/12/26 17:00 | oculista 17/12/26 09:00 | pranzo da Maria 20/12/26 13:00")]
    [InlineData("la settimana prossima", "pranzo di Natale 25/12/26 13:00")]
    [InlineData("il mese prossimo", "dentista 12/01/27 09:30")]
    [InlineData("il mese scorso", "dentista 03/11/26 10:00")]
    [InlineData("natale", "pranzo di Natale 25/12/26 13:00")]
    [InlineData("pranzo", "pranzo da Maria 20/12/26 13:00 | pranzo di Natale 25/12/26 13:00")]
    [InlineData("dicembre", "dentista 16/12/26 17:00 | oculista 17/12/26 09:00 | pranzo da Maria 20/12/26 13:00 | pranzo di Natale 25/12/26 13:00")]
    public void PerGiornoEPerPeriodo(string scritto, string righe)
    {
        var (s, pc) = ConAgenda();
        using (s)
        {
            int prima = s.Arch.Tutti().Count;
            s.Scrive(scritto);
            Assert.True(Righe(s.Azioni[^1]) == righe, s + "\n" + Righe(s.Azioni[^1]));
            Assert.Equal(prima, s.Arch.Tutti().Count);                         // niente di nuovo nel calendario
            Assert.Empty(pc.Chiesti);
        }
    }

    /// <summary>Scritto col tasto Calendario acceso, anche "una cosa + giorno + ora" si cerca soltanto: non segna niente.</summary>
    [Theory]
    [InlineData("farmacia domani alle 10")]
    [InlineData("parrucchiere venerdì alle 15")]
    [InlineData("foto tessera domani alle 5")]
    public void Scritto_SembraUnAppuntamento_MaColTastoSiCercaSoltanto(string frase)
    {
        var (s, pc) = ConAgenda();
        using (s)
        {
            int prima = s.Arch.Tutti().Count;
            s.Scrive(frase);
            Assert.Equal(Niente, s.UltimaRisposta);
            Assert.Equal(prima, s.Arch.Tutti().Count);
            Assert.False(s.Cervello.AspettaParole);
            Assert.Null(s.Cervello.AppuntamentoScritto(frase));                // e mentre si scrive non c'e' la riga "Segna nel calendario"
        }
    }

    /// <summary>Mentre si scrive (prima di Invio) l'app chiede al cervello gli appuntamenti con quelle lettere: non cambia niente.</summary>
    [Fact]
    public void MentreSiScrive_GliAppuntamentiConQuelleLettere_SenzaToccareNiente()
    {
        var (s, pc) = ConAgenda();
        using (s)
        {
            Assert.Equal(3, s.Cervello.CercaAppuntamenti("den").Count);        // bastano le prime tre lettere
            Assert.Equal(3, s.Cervello.CercaAppuntamenti("dentista").Count);
            // col tasto acceso si cerca gia' dalla prima lettera (chiesto dall'utente il 23 dicembre; prima sotto le tre niente):
            // una o due lettere sono l'inizio di una parola del titolo
            Assert.Equal(3, s.Cervello.CercaAppuntamenti("de").Count);
            Assert.Equal(3, s.Cervello.CercaAppuntamenti("d").Count);           // non "pranzo da Maria" ne' "pranzo di Natale"
            Assert.Equal(2, s.Cervello.CercaAppuntamenti("p").Count);
            Assert.Empty(s.Cervello.CercaAppuntamenti("di"));
            Assert.Equal(new[] { "oculista" }, s.Cervello.CercaAppuntamenti("o").Select(a => a.Titolo));
            Assert.Empty(s.Cervello.CercaAppuntamenti("g"));                    // la ginnastica e' cancellata
            Assert.Empty(s.Cervello.CercaAppuntamenti("z"));
            Assert.Equal(new[] { "oculista" }, s.Cervello.CercaAppuntamenti("ocu").Select(a => a.Titolo));
            Assert.Empty(s.Cervello.CercaAppuntamenti("ginn"));                 // cancellata
            Assert.Empty(s.Cervello.CercaAppuntamenti(""));
            Assert.Empty(s.Cervello.CercaAppuntamenti("   "));
            // prima quelli che vengono, poi quelli passati
            Assert.Equal(new[] { Domani, Gennaio, Novembre }, s.Cervello.CercaAppuntamenti("dentista").Select(a => DateOnly.FromDateTime(a.Inizio)));
            // non e' una ricerca fatta: nessun elenco da cui scegliere, nessuna domanda, niente detto
            Assert.False(s.Cervello.AspettaRisposta);
            Assert.Empty(s.Detto);
            s.Scrive("2");
            Assert.False(HaApertoIlCalendario(s), s.ToString());
        }
    }

    [Fact]
    public void TantiAppuntamenti_NellElencoAlMassimoQuaranta()
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            for (int i = 1; i <= 55; i++) Metti(s, "ginnastica", s.Adesso.Date.AddDays(i).AddHours(18));
            s.Cervello.FiltroCerca = "calendario";
            s.Scrive("ginnastica");
            Assert.Equal(40, s.Azioni[^1].Appuntamenti!.Count);
            Assert.Equal(RicercaBanco.Trovati, s.UltimaRisposta);
            s.Scrive("40");
            Aperto(s, DateOnly.FromDateTime(s.Adesso.Date.AddDays(40)), "ginnastica");
            s.Scrive("41");
            Assert.Equal("Nella lista ce ne sono solo 40.", s.UltimaRisposta);
        }
    }

    // ------------------------------------------------------------------ scegliere una riga
    public static IEnumerable<object[]> Scelte()
    {
        var forme = new (string frase, int riga)[]
        {
            ("1", 1), ("2", 2), ("3", 3), ("il 2", 2), ("la 3", 3), ("numero 2", 2), ("il numero due", 2), ("la numero 3", 3),
            ("uno", 1), ("due", 2), ("tre", 3), ("il primo", 1), ("la prima", 1), ("il secondo", 2), ("la seconda", 2), ("il terzo", 3),
            ("l'ultimo", 3), ("l'ultima", 3), ("apri il 2", 2), ("apri il secondo", 2), ("aprimi il terzo", 3), ("fammi vedere il secondo", 2),
            ("quello numero 2", 2), ("il secondo per favore", 2),
        };
        foreach (var (frase, riga) in forme)
            foreach (var scritto in new[] { true, false })
                yield return new object[] { frase, riga, scritto };
    }

    [Theory]
    [MemberData(nameof(Scelte))]
    public void ColNumero_ApreIlCalendarioSuQuelGiorno(string scelta, int riga, bool scritto)
    {
        var (s, pc) = ConAgenda();
        using (s)
        {
            s.Manda("cerca dentista", scritto);
            Assert.True(Righe(s.Azioni[^1]) == TreDentisti, s.ToString());
            s.Manda(scelta, scritto);
            Aperto(s, riga == 1 ? Domani : riga == 2 ? Gennaio : Novembre, "dentista");
            Assert.Contains("dentista", s.UltimaRisposta);
            Assert.Empty(pc.Chiesti);                                          // non e' un'altra ricerca
            Assert.Empty(pc.Aperti);
        }
    }

    [Fact]
    public void LaRigaScelta_DiceQuandoE()
    {
        var (s, pc) = ConAgenda();
        using (s)
        {
            s.Scrive("dentista");
            s.Scrive("1");
            Assert.Equal("Domani alle 17 devi andare dal dentista. Ti serve altro?", s.UltimaRisposta);
            s.Scrive("dentista");
            s.Scrive("l'ultimo");
            Assert.Equal("Martedì 3 novembre alle 10, dal dentista. Ti serve altro?", s.UltimaRisposta);
        }
    }

    [Theory]
    [InlineData("4")]
    [InlineData("il quarto")]
    [InlineData("la quinta")]
    [InlineData("apri la 7")]
    [InlineData("numero 12")]
    public void FuoriDallElenco_DiceQuantiSono_EPoiSiSceglie(string scelta)
    {
        foreach (var scritto in new[] { true, false })
        {
            var (s, pc) = ConAgenda();
            using (s)
            {
                s.Manda("cerca dentista", scritto);
                s.Manda(scelta, scritto);
                Assert.Equal("Nella lista ce ne sono solo 3.", s.UltimaRisposta);
                Assert.False(HaApertoIlCalendario(s), s.ToString());
                s.Manda("2", scritto);
                Aperto(s, Gennaio, "dentista");
            }
        }
    }

    [Theory]
    [InlineData("aprilo")]
    [InlineData("aprila")]
    [InlineData("apri")]
    [InlineData("aprimelo")]
    [InlineData("fammelo vedere")]
    public void ApriloSenzaDireQuale_ConPiuDUno_ChiedeIlNumero(string apri)
    {
        foreach (var scritto in new[] { true, false })
        {
            var (s, pc) = ConAgenda();
            using (s)
            {
                s.Manda("cerca dentista", scritto);
                s.Manda(apri, scritto);
                Assert.Equal(RicercaBanco.Quale, s.UltimaRisposta);
                Assert.False(HaApertoIlCalendario(s), s.ToString());            // mai il primo di nascosto
                Assert.True(s.Cervello.AspettaParole);
                // adesso sta ascoltando la risposta: a voce vale anche senza il nome
                if (scritto) s.Scrive("il secondo"); else s.Dice("il secondo", wake: false);
                Aperto(s, Gennaio, "dentista");
            }
        }
    }

    [Theory]
    [InlineData("niente")]
    [InlineData("no")]
    [InlineData("lascia stare")]
    [InlineData("nessuno")]
    public void AllaDomandaQuale_Niente_NonApreNiente(string no)
    {
        var (s, pc) = ConAgenda();
        using (s)
        {
            s.Scrive("dentista");
            s.Scrive("aprilo");
            s.Scrive(no);
            Assert.Equal("Va bene. Ti serve altro?", s.UltimaRisposta);
            Assert.False(HaApertoIlCalendario(s), s.ToString());
        }
    }

    [Theory]
    [InlineData("sì")]
    [InlineData("ok")]
    [InlineData("va bene")]
    public void AllaDomandaQuale_UnSiNonDiceQuale_LoRichiede(string si)
    {
        var (s, pc) = ConAgenda();
        using (s)
        {
            s.Scrive("dentista");
            s.Scrive("aprilo");
            s.Scrive(si);
            Assert.Equal(RicercaBanco.Quale, s.UltimaRisposta);
            Assert.False(HaApertoIlCalendario(s), s.ToString());
            s.Scrive("3");
            Aperto(s, Novembre, "dentista");
        }
    }

    /// <summary>Dopo l'elenco non c'e' nessuna domanda nascosta: un "si'" non apre niente.</summary>
    [Theory]
    [InlineData("sì")]
    [InlineData("ok")]
    [InlineData("va bene")]
    [InlineData("certo")]
    public void DopoLElenco_UnSi_NonApreNiente(string si)
    {
        foreach (var scritto in new[] { true, false })
        {
            var (s, pc) = ConAgenda();
            using (s)
            {
                s.Manda("cerca dentista", scritto);
                s.Manda(si, scritto);
                Assert.False(HaApertoIlCalendario(s), s.ToString());
                Assert.NotEqual(RicercaBanco.Quale, s.UltimaRisposta);
            }
        }
    }

    [Theory]
    [InlineData("aprilo")]
    [InlineData("apri")]
    [InlineData("1")]
    [InlineData("il primo")]
    [InlineData("l'ultimo")]
    public void ConUnoSolo_ApriloLoApre(string apri)
    {
        foreach (var scritto in new[] { true, false })
        {
            var (s, pc) = ConAgenda();
            using (s)
            {
                s.Manda("cerca oculista", scritto);
                s.Manda(apri, scritto);
                Aperto(s, Giovedi, "oculista");
            }
        }
    }

    [Fact]
    public void ConUnoSolo_IlDue_DiceCheCeNEUnoSolo()
    {
        var (s, pc) = ConAgenda();
        using (s)
        {
            s.Scrive("oculista");
            s.Scrive("2");
            Assert.Equal("Nella lista ce n'è una sola.", s.UltimaRisposta);
            Assert.False(HaApertoIlCalendario(s), s.ToString());
        }
    }

    /// <summary>Le regole della voce: tornato a dormire (30 secondi senza sentire niente) senza il nome non ascolta, col nome
    /// si' e l'elenco e' ancora li' (ASCOLTO-30: finche' e' in piedi ascolta, vedi RevAscoltoInPiediTests; con ASCOLTO-5 ascoltava
    /// solo 5 secondi, e prima dopo un elenco non ascoltava per niente).</summary>
    [Fact]
    public void AVoce_DopoLElenco_TornatoADormire_SenzaIlNomeNonAscolta_ColNomeSi()
    {
        var (s, pc) = ConAgenda();
        using (s)
        {
            s.Dice("Ehi Ghiotto, cerca il dentista", wake: true);
            s.Passano(31);
            Assert.True(s.Dorme && s.Nascosto, s.ToString());
            int detto = s.Detto.Count;
            s.Dice("due", wake: false);
            s.Dice("il secondo", wake: false);
            Assert.Equal(detto, s.Detto.Count);
            Assert.False(HaApertoIlCalendario(s), s.ToString());
            s.Dice("Ehi Ghiotto, il secondo", wake: true);
            Aperto(s, Gennaio, "dentista");
        }
    }

    [Fact]
    public void LAppuntamentoSceltoNonCEPiu_LoDice()
    {
        var (s, pc) = ConAgenda();
        using (s)
        {
            s.Scrive("dentista");
            var primo = s.Azioni[^1].Appuntamenti![0];
            primo.Cancellato = true; s.Arch.Salva(primo);
            s.Scrive("1");
            Assert.Equal("Quell'appuntamento non c'è più. Ti serve altro?", s.UltimaRisposta);
            Assert.False(HaApertoIlCalendario(s), s.ToString());
        }
    }

    /// <summary>Un numero sceglie solo finche' l'elenco e' li': senza elenco "2" non apre niente.</summary>
    [Fact]
    public void SenzaElenco_UnNumeroNonApreNiente()
    {
        var (s, pc) = ConAgenda();
        using (s)
        {
            s.Scrive("2");
            Assert.False(HaApertoIlCalendario(s), s.ToString());
            s.Scrive("pizza");                                                 // una ricerca che non trova niente non lascia elenchi
            s.Scrive("1");
            Assert.False(HaApertoIlCalendario(s), s.ToString());
        }
    }

    /// <summary>L'elenco piu' recente e' quello da cui si sceglie: cose del computer prima, appuntamenti dopo, e viceversa.</summary>
    [Fact]
    public void LElencoPiuRecenteVince()
    {
        var (s, pc) = ConAgenda(filtro: "");
        using (s)
        {
            s.Scrive("bolletta");                                              // due bollette nel computer
            Assert.True(s.Azioni[^1].File is { Count: 2 }, s.ToString());
            s.Cervello.FiltroCerca = "calendario";
            s.Scrive("dentista");
            s.Scrive("2");
            Aperto(s, Gennaio, "dentista");
            Assert.Empty(pc.Aperti);
        }
        (s, pc) = ConAgenda();
        using (s)
        {
            s.Scrive("dentista");
            s.Cervello.FiltroCerca = "";
            s.Scrive("bolletta");
            s.Scrive("2");
            Assert.Equal(new[] { RicercaBanco.Ott }, pc.Aperti);
            Assert.False(HaApertoIlCalendario(s), s.ToString());
        }
    }

    // ------------------------------------------------------------------ quello che non e' una ricerca resta com'era
    [Theory]
    [InlineData("quando ho il dentista", false, "Domani alle 17 devi andare dal dentista.")]
    [InlineData("che impegni ho domani", false, "Domani hai un impegno: alle 17 dal dentista.")]
    [InlineData("che impegni ho domani", true, "Domani hai un impegno: alle 17 dal dentista.")]
    [InlineData("cosa devo fare giovedì", false, "Giovedì 17 dicembre hai un impegno: alle 9 dall'oculista.")]
    [InlineData("che ore sono", false, "Sono le 10")]
    [InlineData("che ore sono", true, "Sono le 10")]
    public void LeDomande_RestanoDomande(string frase, bool scritto, string inizio)
    {
        var (s, pc) = ConAgenda();
        using (s)
        {
            s.Manda(frase, scritto);
            Assert.True(s.UltimaRisposta.StartsWith(inizio), s.ToString());
            Assert.Null(s.Azioni[^1].Appuntamenti);
        }
    }

    /// <summary>Scritta col tasto acceso, una domanda senza parole "da comando" e' una ricerca li' (come con gli altri tasti):
    /// "quando ho il dentista" mostra i dentisti, il prossimo in alto.</summary>
    [Fact]
    public void Scritto_QuandoHoIlDentista_MostraIDentisti()
    {
        var (s, pc) = ConAgenda();
        using (s)
        {
            s.Scrive("quando ho il dentista");
            Assert.True(Righe(s.Azioni[^1]) == TreDentisti, s.ToString());
        }
    }

    [Fact]
    public void SegnareECancellare_RestanoComandi()
    {
        foreach (var scritto in new[] { true, false })
        {
            var (s, pc) = ConAgenda();
            using (s)
            {
                int prima = s.Arch.Tutti().Count;
                s.Manda("segna la farmacia domani alle 10", scritto);
                Assert.True(s.Arch.Tutti().Count > prima || s.UltimaRisposta.TrimEnd().EndsWith("?") && !s.UltimaRisposta.EndsWith("Ti serve altro?"), s.ToString());
                Assert.NotEqual(Niente, s.UltimaRisposta);
            }
            (s, pc) = ConAgenda();
            using (s)
            {
                s.Manda("cancella l'oculista", scritto);
                Assert.Contains("oculista", s.UltimaRisposta);
                Assert.NotEqual(Niente, s.UltimaRisposta);
                Assert.Null(s.Azioni[^1].Appuntamenti);
            }
        }
    }

    /// <summary>L'unico appuntamento trovato e' quello di cui si sta parlando: "cancellalo", "spostalo" dopo vogliono dire lui
    /// (non un altro), come dopo "quando ho l'oculista?".</summary>
    [Theory]
    [InlineData("cancellalo")]
    [InlineData("spostalo a venerdì")]
    public void LUnicoTrovato_ELui_PerLaFraseDopo(string dopo)
    {
        foreach (var scritto in new[] { true, false })
        {
            var (s, pc) = ConAgenda();
            using (s)
            {
                s.Manda("cerca oculista", scritto);
                s.Manda(dopo, scritto);
                Assert.True(s.Azioni[^1].Evidenzia is long id && s.Arch.PerId(id)!.Titolo == "oculista", s.ToString());
                Assert.Contains("oculista", s.UltimaRisposta);
                Assert.DoesNotContain("dentista", s.UltimaRisposta);
            }
        }
    }

    [Fact]
    public void LaRigaScelta_ELui_PerLaFraseDopo()
    {
        var (s, pc) = ConAgenda();
        using (s)
        {
            s.Scrive("dentista");
            s.Scrive("2");                                                     // quello di gennaio
            s.Scrive("cancellalo");
            Assert.True(s.Azioni[^1].Evidenzia is long id && DateOnly.FromDateTime(s.Arch.PerId(id)!.Inizio) == Gennaio, s.ToString());
        }
    }

    /// <summary>Con piu' appuntamenti trovati non ce n'e' uno "di cui si parla": quello nominato prima non vale piu'.</summary>
    [Fact]
    public void ConPiuTrovati_QuelloDiPrimaNonEPiuLui()
    {
        var (s, pc) = ConAgenda(filtro: "");
        using (s)
        {
            s.Scrive("quando ho l'oculista");
            s.Cervello.FiltroCerca = "calendario";
            s.Scrive("dentista");
            s.Scrive("cancellalo");
            Assert.False(s.Azioni[^1].Evidenzia is long id && s.Arch.PerId(id)!.Titolo == "oculista", s.ToString());
        }
    }

    /// <summary>Quando il gatto sparisce l'elenco di prima non c'e' piu': un tasto premuto dopo non rifa' nessuna ricerca (non la
    /// rifa' mai: con la barra vuota non c'e' niente da cercare) e un numero da solo non sceglie.</summary>
    [Fact]
    public void QuandoIlGattoSparisce_LaRicercaSiDimentica()
    {
        var (s, pc) = ConAgenda();
        using (s)
        {
            s.Scrive("dentista");
            // (nell'app, nascondendo il gatto si chiude anche la finestra dei risultati)
            s.ElencoFinoA = null; s.Conv.Nascosto();
            int elenchi = s.Azioni.Count(a => a.Appuntamenti is { Count: > 0 } || a.File is { Count: > 0 });
            s.Cervello.FiltroCerca = "foto"; s.Conv.FiltroCambiato(); s.Conv.Finito().Wait();
            s.Cervello.FiltroCerca = "calendario"; s.Conv.FiltroCambiato(); s.Conv.Finito().Wait();
            Assert.Equal(elenchi, s.Azioni.Count(a => a.Appuntamenti is { Count: > 0 } || a.File is { Count: > 0 }));
            Assert.Empty(pc.Chiesti);
            // e un numero da solo, senza piu' l'elenco davanti, non sceglie
            s.Scrive("2");
            Assert.False(HaApertoIlCalendario(s), s.ToString());
        }
    }

    /// <summary>Col classificatore vero dell'app vale lo stesso.</summary>
    [Theory]
    [InlineData("cerca il dentista", false)]
    [InlineData("trovami il dentista", false)]
    [InlineData("dentista", true)]
    public void ColClassificatoreVero_ElencoEScelta(string frase, bool scritto)
    {
        var (s, pc) = ConAgenda(vero: true);
        using (s)
        {
            s.Manda(frase, scritto);
            Assert.True(Righe(s.Azioni[^1]) == TreDentisti, s.ToString());
            Assert.Equal(RicercaBanco.Trovati, s.UltimaRisposta);
            s.Manda("il secondo", scritto);
            Aperto(s, Gennaio, "dentista");
            Assert.Empty(pc.Chiesti);
        }
    }

    /// <summary>Senza il tasto Calendario niente di tutto questo: la stessa parola scritta va dove andava prima.</summary>
    [Fact]
    public void SenzaIlTasto_NessunElencoDiAppuntamenti()
    {
        foreach (var filtro in new[] { "", "foto", "file", "email" })
        {
            var (s, pc) = ConAgenda(filtro);
            using (s)
            {
                s.Scrive("dentista");
                Assert.True(s.Azioni.All(a => a.Appuntamenti == null), filtro + "\n" + s);
            }
        }
    }
}
