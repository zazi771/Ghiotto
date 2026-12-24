using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// Cancellare un impegno che si ripete (decisione 8): Ghiotto chiede «Solo questo o tutte le volte?». "Solo questo" toglie
/// quella volta e le altre restano; "tutte le volte" toglie la ripetizione da quella volta in poi, e solo dopo un altro si'
/// (non si puo' annullare). Una serie intera non si cancella MAI senza un "tutte le volte" detto chiaro. Una risposta non
/// chiara si richiede come le altre domande ("Non ho capito. ..." due volte al massimo, poi lascia perdere).
/// </summary>
public class RipetizioniCancellaTests
{
    public static IEnumerable<object[]> Modi() => RipetizioniCreazioneTests.Modi();

    const string Domanda = "Cancello la ginnastica di lunedì 21 dicembre alle 9? Si ripete ogni lunedì. Solo questo o tutte le volte?";
    const string ConfermaTutte = "Cancello la ginnastica tutte le volte, da lunedì 21 dicembre in poi?";
    const string FattoSolo = "Fatto, ho cancellato solo la ginnastica di lunedì 21 dicembre. Le altre volte restano. Ti serve altro?";
    const string FattoTutte = "Fatto, ho cancellato la ginnastica tutte le volte, da lunedì 21 dicembre in poi. Ti serve altro?";
    static readonly DateTime[] Lunedi = { Rip.Il(21, 12, 9), Rip.Il(28, 12, 9), Rip.Il(4, 1, 9, 0, 2027), Rip.Il(11, 1, 9, 0, 2027) };

    /// <summary>La ginnastica del lunedi' (da lunedi' 7 dicembre) e la domanda gia' fatta.</summary>
    static Simulatore Chiesto(string modo = "voce")
    {
        var s = new Simulatore();
        s.Ginnastica();
        s.Battuta(modo, "cancella la ginnastica", prima: true);
        Assert.True(s.UltimaRisposta == Domanda, s.ToString());
        return s;
    }
    /// <summary>Le volte passate (7 e 14 dicembre) ci sono ancora.</summary>
    static void LePassateRestano(Simulatore s) =>
        Assert.Equal(new[] { Rip.Il(7, 12, 9), Rip.Il(14, 12, 9) },
                     s.Arch.Tra(Rip.Il(1, 12, 0), Rip.Il(15, 12, 0)).Where(a => a.Titolo == "la ginnastica").Select(a => a.Inizio).OrderBy(x => x));

    // ------------------------------------------------------------------ solo questo

    [Theory]
    [MemberData(nameof(Modi))]
    public void SoloQuesto_ToglieQuellaVolta_LeAltreRestano(string modo)
    {
        using var s = Chiesto(modo);
        // finche' non risponde non si tocca niente
        Assert.Equal(Lunedi, s.Volte("la ginnastica"));

        s.Battuta(modo, "solo questo");
        Assert.True(s.UltimaRisposta == FattoSolo, s.ToString());
        Assert.Equal(Lunedi.Skip(1), s.Volte("la ginnastica"));
        Assert.Equal("la ginnastica: FREQ=WEEKLY;BYDAY=MO", s.Regole());
        LePassateRestano(s);
        // e quella volta non torna quando si preparano le volte piu' avanti
        s.Arch.Assicura(s.Adesso.AddDays(300));
        Assert.DoesNotContain(Rip.Il(21, 12, 9), s.Volte("la ginnastica", 300));
        Assert.Contains(Rip.Il(18, 1, 9, 0, 2027), s.Volte("la ginnastica", 300));
    }

    [Theory]
    [InlineData("solo questo")]
    [InlineData("solo questa")]
    [InlineData("solo questa volta")]
    [InlineData("questa volta")]
    [InlineData("soltanto questo")]
    [InlineData("solamente questa")]
    [InlineData("solo quello")]
    [InlineData("questo")]
    [InlineData("una volta sola")]
    [InlineData("solo lunedì")]
    [InlineData("solo quella di lunedì")]
    [InlineData("solo la prossima")]
    [InlineData("no, solo questo")]
    [InlineData("non tutte, solo questo")]
    [InlineData("non tutte le volte, solo questa")]
    [InlineData("cancella solo questo")]
    [InlineData("sì, solo questa volta")]
    public void SoloQuesto_ComunqueLoDica(string risposta)
    {
        using var s = Chiesto();
        s.Risponde(risposta);
        Assert.True(s.UltimaRisposta == FattoSolo, s.ToString());
        Assert.Equal(Lunedi.Skip(1), s.Volte("la ginnastica"));

        using var scritto = Chiesto("scritto");
        scritto.Scrive(risposta);
        Assert.True(scritto.UltimaRisposta == FattoSolo, scritto.ToString());
        Assert.Equal(Lunedi.Skip(1), scritto.Volte("la ginnastica"));
    }

    // ------------------------------------------------------------------ tutte le volte

    [Theory]
    [MemberData(nameof(Modi))]
    public void TutteLeVolte_ChiedeAncoraUnSi_EPoiToglieDaQuellaVoltaInPoi(string modo)
    {
        using var s = Chiesto(modo);
        s.Battuta(modo, "tutte le volte");
        Assert.True(s.UltimaRisposta == ConfermaTutte, s.ToString());
        // ancora niente: aspetta il si'
        Assert.Equal(Lunedi, s.Volte("la ginnastica"));

        s.Battuta(modo, "sì");
        Assert.True(s.UltimaRisposta == FattoTutte, s.ToString());
        Assert.Empty(s.Volte("la ginnastica", 400));
        // le volte gia' passate restano dove sono, e la ripetizione non riparte piu'
        LePassateRestano(s);
        s.Arch.Assicura(s.Adesso.AddDays(400));
        Assert.Empty(s.Volte("la ginnastica", 400));
        LePassateRestano(s);
    }

    [Theory]
    [InlineData("tutte le volte")]
    [InlineData("tutte")]
    [InlineData("tutti")]
    [InlineData("tutte quante")]
    [InlineData("sempre")]
    [InlineData("ogni volta")]
    [InlineData("tutti i lunedì")]
    [InlineData("ogni lunedì")]
    [InlineData("anche le altre")]
    [InlineData("d'ora in poi")]
    [InlineData("sì, tutte le volte")]
    [InlineData("cancellale tutte")]
    [InlineData("non solo questo, tutte")]
    [InlineData("tutte le altre volte")]
    public void TutteLeVolte_ComunqueLoDica_NonToglieNienteSenzaIlSi(string risposta)
    {
        using var s = Chiesto();
        s.Risponde(risposta);
        Assert.True(s.UltimaRisposta == ConfermaTutte, s.ToString());
        Assert.Equal(Lunedi, s.Volte("la ginnastica"));
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == FattoTutte, s.ToString());
        Assert.Empty(s.Volte("la ginnastica", 400));

        using var scritto = Chiesto("scritto");
        scritto.Scrive(risposta);
        Assert.True(scritto.UltimaRisposta == ConfermaTutte, scritto.ToString());
        Assert.Equal(Lunedi, scritto.Volte("la ginnastica"));
    }

    [Theory]
    [MemberData(nameof(Modi))]
    public void TutteLeVolte_PoiNo_RestaTutto(string modo)
    {
        using var s = Chiesto(modo);
        s.Battuta(modo, "tutte le volte");
        s.Battuta(modo, "no");
        Assert.True(s.UltimaRisposta == "Va bene, lo lascio. Ti serve altro?", s.ToString());
        Assert.Equal(Lunedi, s.Volte("la ginnastica"));
        Assert.Equal("la ginnastica: FREQ=WEEKLY;BYDAY=MO", s.Regole());
    }

    /// <summary>"Cancello ... tutte le volte?" - "no, solo questo": ci ha ripensato, e toglie solo quella volta.</summary>
    [Theory]
    [MemberData(nameof(Modi))]
    public void TutteLeVolte_PoiCiRipensa_SoloQuesto(string modo)
    {
        using var s = Chiesto(modo);
        s.Battuta(modo, "tutte le volte");
        s.Battuta(modo, "no, solo questo");
        Assert.True(s.UltimaRisposta == FattoSolo, s.ToString());
        Assert.Equal(Lunedi.Skip(1), s.Volte("la ginnastica"));
    }

    /// <summary>Alla conferma di "tutte le volte" una frase che non e' un si' non cancella niente.</summary>
    [Theory]
    [InlineData("boh")]
    [InlineData("tutte le volte")]
    [InlineData("la ginnastica")]
    [InlineData("come dici")]
    public void AllaConfermaDiTutte_SenzaUnSi_NonToglieNiente(string risposta)
    {
        using var s = Chiesto();
        s.Risponde("tutte le volte");
        s.Risponde(risposta);
        Assert.Equal(Lunedi, s.Volte("la ginnastica"));
        Assert.DoesNotContain("Fatto", s.UltimaRisposta);
    }

    // ------------------------------------------------------------------ risposte che non scelgono

    [Theory]
    [MemberData(nameof(Modi))]
    public void No_LoLascia(string modo)
    {
        using var s = Chiesto(modo);
        s.Battuta(modo, "no");
        Assert.True(s.UltimaRisposta == "Va bene, lo lascio. Ti serve altro?", s.ToString());
        Assert.Equal(Lunedi, s.Volte("la ginnastica"));
    }

    [Theory]
    [InlineData("lascia stare")]
    [InlineData("no, lascia stare")]
    [InlineData("nessuno")]
    [InlineData("no no")]
    [InlineData("niente")]
    public void UnNoComunqueDetto_LoLascia(string risposta)
    {
        using var s = Chiesto();
        s.Risponde(risposta);
        Assert.True(s.UltimaRisposta.StartsWith("Va bene, lo lascio."), s.ToString());
        Assert.Equal(Lunedi, s.Volte("la ginnastica"));
    }

    /// <summary>Un si' da solo, "cancella", "boh", "tutte quelle di gennaio" non dicono quale delle due: la domanda si rifa'
    /// (come «Non ho capito. Quale?» e «Non ho capito. Di mattina o di sera?»), e non si tocca niente.</summary>
    [Theory]
    [InlineData("sì")]
    [InlineData("ok")]
    [InlineData("va bene")]
    [InlineData("boh")]
    [InlineData("tutte quelle di gennaio")]
    [InlineData("tutte tranne questa")]
    public void RispostaNonChiara_SiRichiede(string risposta)
    {
        using var s = Chiesto();
        s.Risponde(risposta);
        Assert.True(s.UltimaRisposta == Rip.NonCapitoSoloOTutte, s.ToString());
        Assert.Equal(Lunedi, s.Volte("la ginnastica"));
        // e la risposta chiara vale ancora
        s.Risponde("solo questo");
        Assert.True(s.UltimaRisposta == FattoSolo, s.ToString());

        using var scritto = Chiesto("scritto");
        scritto.Scrive(risposta);
        Assert.True(scritto.UltimaRisposta == Rip.NonCapitoSoloOTutte, scritto.ToString());
        Assert.Equal(Lunedi, scritto.Volte("la ginnastica"));
        scritto.Scrive("tutte le volte");
        Assert.True(scritto.UltimaRisposta == ConfermaTutte, scritto.ToString());
    }

    /// <summary>Le parole della sua stessa domanda ("cancella" ~ "Cancello", "solo questo o tutte le volte" intera): scritte o
    /// dette col nome non scelgono, e la domanda si rifa'; sentite senza il nome possono essere la sua voce risentita, e allora
    /// sta zitto. In ogni caso non si cancella niente e la risposta chiara vale ancora.</summary>
    [Theory]
    [InlineData("cancella")]
    [InlineData("cancellalo")]
    [InlineData("solo questo e tutte le volte")]
    [InlineData("solo questo o tutte le volte")]
    public void LeParoleDellaSuaDomanda_NonScelgono(string risposta)
    {
        using var s = Chiesto();
        int detto = s.Detto.Count;
        s.Risponde(risposta);
        Assert.True(s.Detto.Count == detto || s.UltimaRisposta == Rip.NonCapitoSoloOTutte, s.ToString());
        Assert.Equal(Lunedi, s.Volte("la ginnastica"));
        s.Risponde("solo questo");
        Assert.True(s.UltimaRisposta == FattoSolo, s.ToString());

        foreach (var modo in new[] { "nome", "scritto" })
        {
            using var chiaro = Chiesto(modo);
            int prima = chiaro.Detto.Count;
            chiaro.Battuta(modo, risposta);
            // (la sua domanda ridetta per intero, anche col nome davanti, e' presa per la sua voce nel microfono: li' sta zitto)
            Assert.True(chiaro.UltimaRisposta == Rip.NonCapitoSoloOTutte || modo == "nome" && chiaro.Detto.Count == prima, modo + "\n" + chiaro);
            Assert.Equal(Lunedi, chiaro.Volte("la ginnastica"));
        }
    }

    /// <summary>La domanda si ripete due volte al massimo, poi lascia perdere: e non ha cancellato niente.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RichiedeAlMassimoDueVolte_ENonCancella(bool aVoce)
    {
        using var s = Chiesto(aVoce ? "voce" : "scritto");
        void Dice(string f) { if (aVoce) s.Risponde(f); else s.Scrive(f); }
        Dice("sì");
        Assert.True(s.UltimaRisposta == Rip.NonCapitoSoloOTutte, s.ToString());
        Dice("sì");
        Assert.True(s.UltimaRisposta == Rip.NonCapitoSoloOTutte, s.ToString());
        Dice("sì");
        Assert.DoesNotContain("Solo questo", s.UltimaRisposta);
        Assert.DoesNotContain("Fatto", s.UltimaRisposta);
        Assert.False(s.Cervello.AspettaParole, s.ToString());
        Assert.Equal(Lunedi, s.Volte("la ginnastica"));
        Assert.Equal("la ginnastica: FREQ=WEEKLY;BYDAY=MO", s.Regole());
    }

    // ------------------------------------------------------------------ un'altra volta, un altro appuntamento

    /// <summary>"quella del 28": parla di un'altra volta, e la domanda si rifa' per quella.</summary>
    [Theory]
    [MemberData(nameof(Modi))]
    public void QuellaDel28_LaDomandaSiRifaPerQuellaVolta(string modo)
    {
        using var s = Chiesto(modo);
        s.Battuta(modo, "quella del 28");
        Assert.True(s.UltimaRisposta == "Cancello la ginnastica di lunedì 28 dicembre alle 9? Si ripete ogni lunedì. Solo questo o tutte le volte?", s.ToString());
        s.Battuta(modo, "solo questa");
        Assert.True(s.UltimaRisposta == "Fatto, ho cancellato solo la ginnastica di lunedì 28 dicembre. Le altre volte restano. Ti serve altro?", s.ToString());
        Assert.Equal(new[] { Lunedi[0], Lunedi[2], Lunedi[3] }, s.Volte("la ginnastica"));
    }

    /// <summary>"Tutte le volte" detto per la volta del 28: da quella in poi. Quella del 21 resta.</summary>
    [Theory]
    [MemberData(nameof(Modi))]
    public void TutteLeVolteDaUnaVoltaPiuAvanti_QuellePrimaRestano(string modo)
    {
        using var s = new Simulatore();
        s.Ginnastica();
        s.Battuta(modo, "cancella la ginnastica di lunedì 28", prima: true);
        Assert.True(s.UltimaRisposta == "Cancello la ginnastica di lunedì 28 dicembre alle 9? Si ripete ogni lunedì. Solo questo o tutte le volte?", s.ToString());
        s.Battuta(modo, "tutte le volte");
        Assert.True(s.UltimaRisposta == "Cancello la ginnastica tutte le volte, da lunedì 28 dicembre in poi?", s.ToString());
        s.Battuta(modo, "sì");
        Assert.True(s.UltimaRisposta == "Fatto, ho cancellato la ginnastica tutte le volte, da lunedì 28 dicembre in poi. Ti serve altro?", s.ToString());
        Assert.Equal(new[] { Lunedi[0] }, s.Volte("la ginnastica", 400));
        s.Arch.Assicura(s.Adesso.AddDays(400));
        Assert.Equal(new[] { Lunedi[0] }, s.Volte("la ginnastica", 400));
        // e adesso la ginnastica finisce: negli elenchi di piu' giorni e' un impegno come gli altri
        s.Voce("che impegni ho la settimana prossima");
        Assert.True(s.UltimaRisposta == "La prossima settimana hai un impegno: lunedì 21 dicembre alle 9 la ginnastica. Ti serve altro?", s.ToString());
    }

    /// <summary>Con la domanda aperta nomina un altro appuntamento: la domanda si rifa' per quello (che non si ripete).</summary>
    [Fact]
    public void NominaUnAltroAppuntamento_SiParlaDiQuello()
    {
        using var s = new Simulatore();
        s.Ginnastica();
        s.Metti("il dentista", 1, 10);
        s.Voce("cancella la ginnastica");
        Assert.True(s.UltimaRisposta == Domanda, s.ToString());
        s.Risponde("no, il dentista");
        Assert.True(s.UltimaRisposta == "Cancello il dentista di domani alle 10?", s.ToString());
        s.Risponde("sì");
        Assert.Empty(s.Volte("il dentista"));
        Assert.Equal(Lunedi, s.Volte("la ginnastica"));
    }

    // ------------------------------------------------------------------ la scelta gia' nel comando

    [Theory]
    [InlineData("cancella la ginnastica tutte le volte")]
    [InlineData("cancella tutte le volte la ginnastica")]
    [InlineData("cancella la ginnastica per sempre")]
    [InlineData("cancella la ginnastica di tutti i lunedì")]
    [InlineData("cancella la ginnastica di ogni lunedì")]
    [InlineData("togli la ginnastica tutte le volte")]
    [InlineData("non vado più a ginnastica, cancellala tutte le volte")]
    public void TutteLeVolteGiaNelComando_RestaSoloIlSi(string comando)
    {
        using var s = new Simulatore();
        s.Ginnastica();
        s.Voce(comando);
        Assert.True(s.UltimaRisposta == ConfermaTutte, s.ToString());
        Assert.Equal(Lunedi, s.Volte("la ginnastica"));
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == FattoTutte, s.ToString());
        Assert.Empty(s.Volte("la ginnastica", 400));

        using var scritto = new Simulatore();
        scritto.Ginnastica();
        scritto.Scrive(comando);
        Assert.True(scritto.UltimaRisposta == ConfermaTutte, scritto.ToString());
        scritto.Scrive("no");
        Assert.True(scritto.UltimaRisposta == "Va bene, lo lascio. Ti serve altro?", scritto.ToString());
        Assert.Equal(Lunedi, scritto.Volte("la ginnastica"));
    }

    [Theory]
    [InlineData("cancella solo la ginnastica di lunedì")]
    [InlineData("cancella la ginnastica solo questa volta")]
    [InlineData("cancella la ginnastica di lunedì, solo quella")]
    public void SoloQuestoGiaNelComando_RestaSoloIlSi(string comando)
    {
        using var s = new Simulatore();
        s.Ginnastica();
        s.Voce(comando);
        Assert.True(s.UltimaRisposta == "Cancello solo la ginnastica di lunedì 21 dicembre alle 9?", s.ToString());
        Assert.Equal(Lunedi, s.Volte("la ginnastica"));
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == FattoSolo, s.ToString());
        Assert.Equal(Lunedi.Skip(1), s.Volte("la ginnastica"));
    }

    /// <summary>"Cancello solo ...?" - "no, tutte le volte": ci ha ripensato, ma per tutte ci vuole ancora il suo si'.</summary>
    [Fact]
    public void SoloNelComando_PoiTutteLeVolte_ChiedeAncoraIlSi()
    {
        using var s = new Simulatore();
        s.Ginnastica();
        s.Voce("cancella solo la ginnastica di lunedì");
        s.Risponde("no, tutte le volte");
        Assert.True(s.UltimaRisposta == ConfermaTutte, s.ToString());
        Assert.Equal(Lunedi, s.Volte("la ginnastica"));
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == FattoTutte, s.ToString());
    }

    // ------------------------------------------------------------------ insieme alle decisioni 5 e 6

    /// <summary>Decisione 5: "cancella" senza dire che cosa chiede «Quale?»; se la risposta e' un impegno che si ripete,
    /// poi chiede se solo quello o tutte le volte.</summary>
    [Theory]
    [MemberData(nameof(Modi))]
    public void CancellaSenzaDireCosa_Quale_PoiSoloOTutte(string modo)
    {
        using var s = new Simulatore();
        s.Ginnastica();
        s.Metti("il dentista", 1, 10);
        s.Battuta(modo, "cancella", prima: true);
        Assert.True(s.UltimaRisposta == "Quale?", s.ToString());
        s.Battuta(modo, "la ginnastica");
        Assert.True(s.UltimaRisposta == Domanda, s.ToString());
        s.Battuta(modo, "solo questo");
        Assert.True(s.UltimaRisposta == FattoSolo, s.ToString());
        Assert.Equal(Lunedi.Skip(1), s.Volte("la ginnastica"));
        Assert.Single(s.Volte("il dentista"));
    }

    /// <summary>Nel calendario c'e' solo un impegno che si ripete: le sue volte sono tanti appuntamenti, e "cancella
    /// l'appuntamento" chiede «Quale?»; poi una serie non si toglie con un si'.</summary>
    [Fact]
    public void CancellaConSoloUnaSerieNelCalendario_Quale_PoiSoloOTutte()
    {
        using var s = new Simulatore();
        s.Ginnastica();
        s.Voce("cancella l'appuntamento");
        Assert.True(s.UltimaRisposta == "Quale?", s.ToString());
        s.Risponde("la ginnastica");
        Assert.True(s.UltimaRisposta == Domanda, s.ToString());
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == Rip.NonCapitoSoloOTutte, s.ToString());
        Assert.Equal(Lunedi, s.Volte("la ginnastica"));
    }

    /// <summary>Dopo un elenco di un giorno, "cancellalo" parla della volta elencata.</summary>
    [Fact]
    public void DopoLElencoDiUnGiorno_Cancellalo_ChiedeSoloOTutte()
    {
        using var s = new Simulatore();
        s.Ginnastica();
        s.Voce("che impegni ho lunedì");
        Assert.True(s.UltimaRisposta == "Lunedì 21 dicembre hai un impegno: alle 9 la ginnastica. Ti serve altro?", s.ToString());
        s.Voce("cancellalo");
        Assert.True(s.UltimaRisposta == Domanda, s.ToString());
        s.Risponde("tutte le volte");
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == FattoTutte, s.ToString());
    }

    /// <summary>Un appuntamento che non si ripete non fa la domanda nuova (anche se nel calendario ci sono impegni che si ripetono).</summary>
    [Fact]
    public void UnAppuntamentoDaSolo_NonChiedeSoloOTutte()
    {
        using var s = new Simulatore();
        s.Ginnastica();
        s.Pastiglia();
        s.Metti("il dentista", 1, 10);
        s.Voce("cancella il dentista");
        Assert.True(s.UltimaRisposta == "Cancello il dentista di domani alle 10?", s.ToString());
        s.Risponde("sì");
        Assert.Empty(s.Volte("il dentista"));
        Assert.Equal(Lunedi, s.Volte("la ginnastica"));
        Assert.Equal(30, s.Volte("la pastiglia").Count);
    }

    // ------------------------------------------------------------------ ogni giorno, la fine, l'ultima volta

    /// <summary>La pastiglia di ogni giorno: senza dire quale volta, parla della prossima (domani alle 8).</summary>
    [Theory]
    [MemberData(nameof(Modi))]
    public void OgniGiorno_SoloQuesto_ToglieSoloDomani(string modo)
    {
        using var s = new Simulatore();
        s.Pastiglia();
        s.Battuta(modo, "cancella la pastiglia", prima: true);
        Assert.True(s.UltimaRisposta == "Cancello la pastiglia di domani alle 8? Si ripete ogni giorno. Solo questo o tutte le volte?", s.ToString());
        s.Battuta(modo, "solo questa");
        Assert.True(s.UltimaRisposta == "Fatto, ho cancellato solo la pastiglia di domani. Le altre volte restano. Ti serve altro?", s.ToString());
        var volte = s.Volte("la pastiglia", 10);
        Assert.DoesNotContain(Rip.Il(16, 12, 8), volte);
        Assert.Contains(Rip.Il(17, 12, 8), volte);
        Assert.Equal(9, volte.Count);       // oggi (gia' passata) e gli altri otto giorni
    }

    [Fact]
    public void OgniGiorno_TutteLeVolte_DaDomaniInPoi_OggiResta()
    {
        using var s = new Simulatore();
        s.Pastiglia();
        s.Voce("cancella la pastiglia");
        s.Risponde("tutte le volte");
        Assert.True(s.UltimaRisposta == "Cancello la pastiglia tutte le volte, da domani in poi?", s.ToString());
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == "Fatto, ho cancellato la pastiglia tutte le volte, da domani in poi. Ti serve altro?", s.ToString());
        // restano le volte gia' passate, fino a quella di stamattina
        Assert.Equal(new[] { Rip.Il(15, 12, 8) }, s.Volte("la pastiglia", 400));
        Assert.Equal(15, s.Arch.Tra(Rip.Il(1, 12, 0), Rip.Il(16, 12, 0)).Count(a => a.Titolo == "la pastiglia"));
        s.Voce("che impegni ho domani");
        Assert.True(s.UltimaRisposta == "Domani non hai impegni. Ti serve altro?", s.ToString());
    }

    /// <summary>Una volta precisa di un impegno di ogni giorno: "cancella la pastiglia di venerdì".</summary>
    [Fact]
    public void OgniGiorno_UnGiornoPreciso()
    {
        using var s = new Simulatore();
        s.Pastiglia();
        s.Voce("cancella la pastiglia di venerdì");
        Assert.True(s.UltimaRisposta == "Cancello la pastiglia di venerdì 18 dicembre alle 8? Si ripete ogni giorno. Solo questo o tutte le volte?", s.ToString());
        s.Risponde("solo venerdì");
        Assert.True(s.UltimaRisposta == "Fatto, ho cancellato solo la pastiglia di venerdì 18 dicembre. Le altre volte restano. Ti serve altro?", s.ToString());
        var volte = s.Volte("la pastiglia", 10);
        Assert.DoesNotContain(Rip.Il(18, 12, 8), volte);
        Assert.Contains(Rip.Il(17, 12, 8), volte);
        Assert.Contains(Rip.Il(19, 12, 8), volte);
    }

    /// <summary>L'ultima volta di una ripetizione che finisce: dopo non ce ne sono altre, "solo questo" e "tutte le volte" sono
    /// la stessa cosa, e la domanda non si fa (basta il si' di sempre). La penultima invece la fa.</summary>
    [Fact]
    public void SerieCheFinisce_LUltimaVoltaNonFaLaDomanda()
    {
        using var s = new Simulatore();
        s.Serie("la ginnastica", Rip.Ogni(DayOfWeek.Monday), Rip.Il(7, 12, 9), new DateOnly(2026, 12, 28));
        s.Voce("cancella la ginnastica di lunedì 28");
        Assert.True(s.UltimaRisposta == "Cancello la ginnastica di lunedì 28 dicembre alle 9?", s.ToString());
        s.Risponde("sì");
        Assert.Equal(new[] { Rip.Il(21, 12, 9) }, s.Volte("la ginnastica", 400));

        using var penultima = new Simulatore();
        penultima.Serie("la ginnastica", Rip.Ogni(DayOfWeek.Monday), Rip.Il(7, 12, 9), new DateOnly(2026, 12, 28));
        penultima.Voce("cancella la ginnastica");
        Assert.True(penultima.UltimaRisposta == "Cancello la ginnastica di lunedì 21 dicembre alle 9? Si ripete ogni lunedì. Solo questo o tutte le volte?", penultima.ToString());
        penultima.Risponde("tutte le volte");
        penultima.Risponde("sì");
        Assert.Empty(penultima.Volte("la ginnastica", 400));
    }

    /// <summary>"Cancella gli impegni di lunedì": solo le volte di quel giorno, mai la ripetizione intera.</summary>
    [Fact]
    public void CancellaGliImpegniDiUnGiorno_SoloLeVolteDiQuelGiorno()
    {
        using var s = new Simulatore();
        s.Ginnastica();
        s.Pastiglia();
        s.Voce("cancella tutti gli appuntamenti di lunedì");
        s.Risponde("sì");
        s.Risponde("sì");
        Assert.Equal(Lunedi.Skip(1), s.Volte("la ginnastica"));
        var pastiglie = s.Volte("la pastiglia", 10);
        Assert.DoesNotContain(Rip.Il(21, 12, 8), pastiglie);
        Assert.Contains(Rip.Il(20, 12, 8), pastiglie);
        Assert.Contains(Rip.Il(22, 12, 8), pastiglie);
        Assert.Equal(2, s.Arch.SerieVive().Count);
    }

    /// <summary>Due impegni che si ripetono con lo stesso giorno: ognuno e' cancellato per conto suo.</summary>
    [Fact]
    public void DueSerie_SiCancellaSoloQuellaNominata()
    {
        using var s = new Simulatore();
        s.Ginnastica();
        s.Pastiglia();
        s.Voce("cancella la ginnastica tutte le volte");
        s.Risponde("sì");
        Assert.Empty(s.Volte("la ginnastica", 400));
        Assert.Equal(30, s.Volte("la pastiglia").Count);
        s.Voce("che impegni ho lunedì");
        Assert.True(s.UltimaRisposta == "Lunedì 21 dicembre hai un impegno: alle 8 la pastiglia. Ti serve altro?", s.ToString());
    }

    /// <summary>Segnato a voce e poi cancellato a voce: il dialogo intero.</summary>
    [Fact]
    public void DialogoIntero_SegnaECancellaTutteLeVolte()
    {
        using var s = new Simulatore();
        s.Dialogo("voce", "ogni giorno alle 8 prendo la pastiglia", "sì");
        var titolo = s.Arch.SerieVive().Single().Titolo;
        Assert.Equal(29, s.Volte(titolo).Count);       // da domani (oggi le 8 sono gia' passate)
        s.Voce("non prendo più la pastiglia, cancellala");
        Assert.True(s.UltimaRisposta == "Cancello la pastiglia di domani alle 8? Si ripete ogni giorno. Solo questo o tutte le volte?", s.ToString());
        s.Risponde("tutte le volte");
        Assert.True(s.UltimaRisposta == "Cancello la pastiglia tutte le volte, da domani in poi?", s.ToString());
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == "Fatto, ho cancellato la pastiglia tutte le volte, da domani in poi. Ti serve altro?", s.ToString());
        Assert.Empty(s.Volte(titolo, 400));
        Assert.Empty(s.Arch.SerieVive());
        s.Voce("che impegni ho questa settimana");
        Assert.True(s.UltimaRisposta == "Questa settimana non hai impegni. Ti serve altro?", s.ToString());
    }
}

/// <summary>
/// Spostare un impegno che si ripete: la stessa domanda. "Solo questo" sposta quella volta (le altre restano dov'erano);
/// "tutte le volte" cambia la ripetizione da quella volta in poi, e solo dopo un altro si' che dice come diventa.
/// </summary>
public class RipetizioniSpostaTests
{
    public static IEnumerable<object[]> Modi() => RipetizioniCreazioneTests.Modi();

    const string Domanda = "Sposto la ginnastica a lunedì 21 dicembre alle 10? Si ripete ogni lunedì. Solo questo o tutte le volte?";
    const string ConfermaTutte = "Sposto la ginnastica tutte le volte, ogni lunedì alle 10 a cominciare da lunedì 21 dicembre?";
    const string FattoSolo = "Fatto! Lunedì 21 dicembre alle 10 hai la ginnastica. Le altre volte restano come prima. Ti serve altro?";
    const string FattoTutte = "Fatto! Ogni lunedì alle 10 hai la ginnastica, a cominciare da lunedì 21 dicembre. Ti serve altro?";
    static readonly DateTime[] Lunedi = { Rip.Il(21, 12, 9), Rip.Il(28, 12, 9), Rip.Il(4, 1, 9, 0, 2027), Rip.Il(11, 1, 9, 0, 2027) };
    static readonly DateTime[] LunediAlle10 = Lunedi.Select(x => x.AddHours(1)).ToArray();

    static Simulatore Chiesto(string modo = "voce")
    {
        var s = new Simulatore();
        s.Ginnastica();
        s.Battuta(modo, "sposta la ginnastica alle 10", prima: true);
        Assert.True(s.UltimaRisposta == Domanda, s.ToString());
        return s;
    }

    [Theory]
    [MemberData(nameof(Modi))]
    public void SoloQuesto_SpostaQuellaVolta_LeAltreRestano(string modo)
    {
        using var s = Chiesto(modo);
        Assert.Equal(Lunedi, s.Volte("la ginnastica"));         // finche' non risponde non si tocca niente
        s.Battuta(modo, "solo questo");
        Assert.True(s.UltimaRisposta == FattoSolo, s.ToString());
        Assert.Equal(new[] { Rip.Il(21, 12, 10), Lunedi[1], Lunedi[2], Lunedi[3] }, s.Volte("la ginnastica"));
        Assert.Equal("la ginnastica: FREQ=WEEKLY;BYDAY=MO", s.Regole());
        Assert.Equal(Rip.Il(7, 12, 9), s.Arch.SerieVive().Single().Inizio);
        // quella volta resta una volta della ginnastica (col suo promemoria da fare), e preparando le altre non raddoppia
        var spostata = s.Arch.Tra(Rip.Il(21, 12, 0), Rip.Il(22, 12, 0)).Single();
        Assert.NotNull(spostata.Serie);
        Assert.False(spostata.Avvisato);
        Assert.Equal(30, spostata.PreavvisoMin);
        s.Arch.Assicura(s.Adesso.AddDays(300));
        Assert.Single(s.Arch.Tra(Rip.Il(21, 12, 0), Rip.Il(22, 12, 0)));
    }

    [Theory]
    [MemberData(nameof(Modi))]
    public void TutteLeVolte_DiceComeDiventa_EDopoIlSiCambiaDaQuellaVoltaInPoi(string modo)
    {
        using var s = Chiesto(modo);
        s.Battuta(modo, "tutte le volte");
        Assert.True(s.UltimaRisposta == ConfermaTutte, s.ToString());
        Assert.Equal(Lunedi, s.Volte("la ginnastica"));         // ancora niente
        s.Battuta(modo, "sì");
        Assert.True(s.UltimaRisposta == FattoTutte, s.ToString());
        Assert.Equal(LunediAlle10, s.Volte("la ginnastica"));
        // le volte gia' passate restano alle 9
        Assert.Equal(new[] { Rip.Il(7, 12, 9), Rip.Il(14, 12, 9) },
                     s.Arch.Tra(Rip.Il(1, 12, 0), Rip.Il(15, 12, 0)).Select(a => a.Inizio).OrderBy(x => x));
        // e quelle che si preparano piu' avanti seguono l'ora nuova
        s.Arch.Assicura(s.Adesso.AddDays(300));
        Assert.All(s.Volte("la ginnastica", 300), v => Assert.Equal(10, v.Hour));
        Assert.All(s.Volte("la ginnastica", 300), v => Assert.Equal(DayOfWeek.Monday, v.DayOfWeek));
    }

    [Theory]
    [MemberData(nameof(Modi))]
    public void TutteLeVolte_PoiNo_RestaTutto(string modo)
    {
        using var s = Chiesto(modo);
        s.Battuta(modo, "tutte le volte");
        s.Battuta(modo, "no");
        Assert.True(s.UltimaRisposta == "Va bene, lo lascio com'è. Ti serve altro?", s.ToString());
        Assert.Equal(Lunedi, s.Volte("la ginnastica"));
    }

    [Theory]
    [MemberData(nameof(Modi))]
    public void TutteLeVolte_PoiCiRipensa_SoloQuesto(string modo)
    {
        using var s = Chiesto(modo);
        s.Battuta(modo, "tutte le volte");
        s.Battuta(modo, "no, solo questo");
        Assert.True(s.UltimaRisposta == FattoSolo, s.ToString());
        Assert.Equal(new[] { Rip.Il(21, 12, 10), Lunedi[1], Lunedi[2], Lunedi[3] }, s.Volte("la ginnastica"));
    }

    [Theory]
    [MemberData(nameof(Modi))]
    public void No_LoLasciaComE(string modo)
    {
        using var s = Chiesto(modo);
        s.Battuta(modo, "no");
        Assert.True(s.UltimaRisposta == "Va bene, lo lascio com'è. Ti serve altro?", s.ToString());
        Assert.Equal(Lunedi, s.Volte("la ginnastica"));
    }

    [Theory]
    [InlineData("sì")]
    [InlineData("ok")]
    [InlineData("boh")]
    [InlineData("tutte quelle di gennaio")]
    public void RispostaNonChiara_SiRichiede(string risposta)
    {
        using var s = Chiesto();
        s.Risponde(risposta);
        Assert.True(s.UltimaRisposta == Rip.NonCapitoSoloOTutte, s.ToString());
        Assert.Equal(Lunedi, s.Volte("la ginnastica"));
        s.Risponde("solo questo");
        Assert.True(s.UltimaRisposta == FattoSolo, s.ToString());

        using var scritto = Chiesto("scritto");
        scritto.Scrive(risposta);
        Assert.True(scritto.UltimaRisposta == Rip.NonCapitoSoloOTutte, scritto.ToString());
        Assert.Equal(Lunedi, scritto.Volte("la ginnastica"));
    }

    /// <summary>"sposta", "spostalo" (le parole della sua domanda: "Sposto ...?"): scritte o col nome non scelgono e la domanda
    /// si rifa'; sentite senza il nome possono essere la sua voce, e sta zitto. Non si sposta niente.</summary>
    [Theory]
    [InlineData("sposta")]
    [InlineData("spostalo")]
    public void LeParoleDellaSuaDomanda_NonScelgono(string risposta)
    {
        using var s = Chiesto();
        int detto = s.Detto.Count;
        s.Risponde(risposta);
        Assert.True(s.Detto.Count == detto || s.UltimaRisposta == Rip.NonCapitoSoloOTutte, s.ToString());
        Assert.Equal(Lunedi, s.Volte("la ginnastica"));
        s.Risponde("solo questo");
        Assert.True(s.UltimaRisposta == FattoSolo, s.ToString());

        foreach (var modo in new[] { "nome", "scritto" })
        {
            using var chiaro = Chiesto(modo);
            chiaro.Battuta(modo, risposta);
            Assert.True(chiaro.UltimaRisposta == Rip.NonCapitoSoloOTutte, modo + "\n" + chiaro);
            Assert.Equal(Lunedi, chiaro.Volte("la ginnastica"));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RichiedeAlMassimoDueVolte_ENonSposta(bool aVoce)
    {
        using var s = Chiesto(aVoce ? "voce" : "scritto");
        void Dice(string f) { if (aVoce) s.Risponde(f); else s.Scrive(f); }
        Dice("sì");
        Assert.True(s.UltimaRisposta == Rip.NonCapitoSoloOTutte, s.ToString());
        Dice("sì");
        Assert.True(s.UltimaRisposta == Rip.NonCapitoSoloOTutte, s.ToString());
        Dice("sì");
        Assert.DoesNotContain("Solo questo", s.UltimaRisposta);
        Assert.DoesNotContain("Fatto", s.UltimaRisposta);
        Assert.Equal(Lunedi, s.Volte("la ginnastica"));
        Assert.Equal("la ginnastica: FREQ=WEEKLY;BYDAY=MO", s.Regole());
    }

    /// <summary>"no, alle 11": ha corretto l'ora, e la domanda si rifa' con l'ora giusta.</summary>
    [Theory]
    [MemberData(nameof(Modi))]
    public void NoAlle11_LaDomandaSiRifaConLOraGiusta(string modo)
    {
        using var s = Chiesto(modo);
        s.Battuta(modo, "no, alle 11");
        Assert.True(s.UltimaRisposta == "Sposto la ginnastica a lunedì 21 dicembre alle 11? Si ripete ogni lunedì. Solo questo o tutte le volte?", s.ToString());
        s.Battuta(modo, "solo questo");
        Assert.True(s.UltimaRisposta == "Fatto! Lunedì 21 dicembre alle 11 hai la ginnastica. Le altre volte restano come prima. Ti serve altro?", s.ToString());
        Assert.Equal(new[] { Rip.Il(21, 12, 11), Lunedi[1], Lunedi[2], Lunedi[3] }, s.Volte("la ginnastica"));
    }

    /// <summary>A un altro giorno: "solo questo" porta quella volta al martedi'; "tutte le volte" fa diventare la
    /// ginnastica del martedi'.</summary>
    [Theory]
    [MemberData(nameof(Modi))]
    public void AUnAltroGiorno_SoloQuesto(string modo)
    {
        using var s = new Simulatore();
        s.Ginnastica();
        s.Battuta(modo, "sposta la ginnastica a martedì 22", prima: true);
        Assert.True(s.UltimaRisposta == "Sposto la ginnastica di lunedì 21 dicembre a martedì 22 dicembre alle 9? Si ripete ogni lunedì. Solo questo o tutte le volte?", s.ToString());
        s.Battuta(modo, "solo questo");
        Assert.True(s.UltimaRisposta == "Fatto! Martedì 22 dicembre alle 9 hai la ginnastica. Le altre volte restano come prima. Ti serve altro?", s.ToString());
        Assert.Equal(new[] { Rip.Il(22, 12, 9), Lunedi[1], Lunedi[2], Lunedi[3] }, s.Volte("la ginnastica"));
        // negli elenchi di piu' giorni la volta spostata si dice per conto suo, e la ripetizione alla fine
        s.Voce("che impegni ho la settimana prossima");
        Assert.True(s.UltimaRisposta == "La prossima settimana hai un impegno: martedì 22 dicembre alle 9 la ginnastica. Ti serve altro?", s.ToString());
    }

    [Theory]
    [MemberData(nameof(Modi))]
    public void AUnAltroGiorno_TutteLeVolte_CambiaIlGiornoDellaRipetizione(string modo)
    {
        using var s = new Simulatore();
        s.Ginnastica();
        s.Battuta(modo, "sposta la ginnastica a martedì 22", prima: true);
        s.Battuta(modo, "tutte le volte");
        Assert.True(s.UltimaRisposta == "Sposto la ginnastica tutte le volte, ogni martedì alle 9 a cominciare da martedì 22 dicembre?", s.ToString());
        s.Battuta(modo, "sì");
        Assert.True(s.UltimaRisposta == "Fatto! Ogni martedì alle 9 hai la ginnastica, a cominciare da martedì 22 dicembre. Ti serve altro?", s.ToString());
        Assert.Equal(new[] { Rip.Il(22, 12, 9), Rip.Il(29, 12, 9), Rip.Il(5, 1, 9, 0, 2027), Rip.Il(12, 1, 9, 0, 2027) }, s.Volte("la ginnastica"));
        Assert.Equal("la ginnastica: FREQ=WEEKLY;BYDAY=TU", s.Regole());
        s.Arch.Assicura(s.Adesso.AddDays(300));
        Assert.All(s.Volte("la ginnastica", 300), v => Assert.Equal(DayOfWeek.Tuesday, v.DayOfWeek));
    }

    [Theory]
    [InlineData("sposta la ginnastica alle 10 tutte le volte")]
    [InlineData("sposta tutte le volte la ginnastica alle 10")]
    [InlineData("d'ora in poi la ginnastica spostala alle 10")]
    public void TutteLeVolteGiaNelComando_RestaSoloIlSi(string comando)
    {
        using var s = new Simulatore();
        s.Ginnastica();
        s.Voce(comando);
        Assert.True(s.UltimaRisposta == ConfermaTutte, s.ToString());
        Assert.Equal(Lunedi, s.Volte("la ginnastica"));
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == FattoTutte, s.ToString());
        Assert.Equal(LunediAlle10, s.Volte("la ginnastica"));
    }

    [Fact]
    public void SoloQuestoGiaNelComando_RestaSoloIlSi()
    {
        using var s = new Simulatore();
        s.Ginnastica();
        s.Voce("sposta la ginnastica alle 10 solo questa volta");
        Assert.True(s.UltimaRisposta == "Sposto la ginnastica a lunedì 21 dicembre alle 10, solo questa volta?", s.ToString());
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == FattoSolo, s.ToString());
        Assert.Equal(new[] { Rip.Il(21, 12, 10), Lunedi[1], Lunedi[2], Lunedi[3] }, s.Volte("la ginnastica"));
    }

    /// <summary>Un'ora dall'una alle sette: prima «Di mattina o di sera?», come per ogni altro spostamento.</summary>
    [Theory]
    [MemberData(nameof(Modi))]
    public void OraDallUnaAlleSette_DiMattinaODiSera(string modo)
    {
        using var s = new Simulatore();
        s.Ginnastica();
        s.Battuta(modo, "sposta la ginnastica alle 5", prima: true);
        Assert.True(s.UltimaRisposta == "Di mattina o di sera?", s.ToString());
        s.Battuta(modo, "di sera");
        Assert.True(s.UltimaRisposta == "Sposto la ginnastica a lunedì 21 dicembre alle 17? Si ripete ogni lunedì. Solo questo o tutte le volte?", s.ToString());
        s.Battuta(modo, "tutte le volte");
        s.Battuta(modo, "sì");
        Assert.True(s.UltimaRisposta == "Fatto! Ogni lunedì alle 17 hai la ginnastica, a cominciare da lunedì 21 dicembre. Ti serve altro?", s.ToString());
        Assert.Equal(Lunedi.Select(x => x.AddHours(8)), s.Volte("la ginnastica"));
    }

    /// <summary>La pastiglia di ogni giorno spostata "tutte le volte": resta di ogni giorno, all'ora nuova, da domani.</summary>
    [Fact]
    public void OgniGiorno_TutteLeVolte_OraNuovaDaDomani()
    {
        using var s = new Simulatore();
        s.Pastiglia();
        s.Voce("sposta la pastiglia alle 9");
        Assert.True(s.UltimaRisposta == "Sposto la pastiglia a domani alle 9? Si ripete ogni giorno. Solo questo o tutte le volte?", s.ToString());
        s.Risponde("tutte le volte");
        Assert.True(s.UltimaRisposta == "Sposto la pastiglia tutte le volte, ogni giorno alle 9 a cominciare da domani?", s.ToString());
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == "Fatto! Ogni giorno alle 9 devi prendere la pastiglia, a cominciare da domani. Ti serve altro?", s.ToString());
        var volte = s.Volte("la pastiglia", 10);
        Assert.Equal(Rip.Il(15, 12, 8), volte[0]);              // quella di stamattina resta alle 8
        Assert.All(volte.Skip(1), v => Assert.Equal(9, v.Hour));
        Assert.Equal(10, volte.Count);
        Assert.Equal("la pastiglia: FREQ=DAILY", s.Regole());
    }

    /// <summary>Solo la pastiglia di domani, piu' tardi: le altre restano alle 8.</summary>
    [Fact]
    public void OgniGiorno_SoloDomani()
    {
        using var s = new Simulatore();
        s.Pastiglia();
        s.Voce("sposta la pastiglia di domani alle 11");
        Assert.True(s.UltimaRisposta == "Sposto la pastiglia a domani alle 11? Si ripete ogni giorno. Solo questo o tutte le volte?", s.ToString());
        s.Risponde("solo domani");
        Assert.True(s.UltimaRisposta == "Fatto! Domani alle 11 devi prendere la pastiglia. Le altre volte restano come prima. Ti serve altro?", s.ToString());
        var volte = s.Volte("la pastiglia", 4);
        Assert.Equal(new[] { Rip.Il(15, 12, 8), Rip.Il(16, 12, 11), Rip.Il(17, 12, 8), Rip.Il(18, 12, 8) }, volte);
    }

    /// <summary>Spostata una volta e poi cambiata l'ora di tutte: la volta spostata a mano resta dov'e' stata messa.</summary>
    [Fact]
    public void UnaVoltaSpostataAMano_RestaDovE_QuandoCambianoTutteLeAltre()
    {
        using var s = new Simulatore();
        s.Ginnastica();
        s.Voce("sposta la ginnastica di lunedì 28 alle 15");
        s.Risponde("solo questo");
        Assert.Contains(Rip.Il(28, 12, 15), s.Volte("la ginnastica"));
        s.Voce("sposta la ginnastica di lunedì 21 alle 10 tutte le volte");
        s.Risponde("sì");
        Assert.Equal(new[] { Rip.Il(21, 12, 10), Rip.Il(28, 12, 15), Rip.Il(4, 1, 10, 0, 2027), Rip.Il(11, 1, 10, 0, 2027) }, s.Volte("la ginnastica"));
    }

    /// <summary>Un appuntamento che non si ripete si sposta come sempre, senza la domanda nuova.</summary>
    [Fact]
    public void UnAppuntamentoDaSolo_NonChiedeSoloOTutte()
    {
        using var s = new Simulatore();
        s.Ginnastica();
        s.Metti("il dentista", 1, 10);
        s.Voce("sposta il dentista alle 11");
        Assert.DoesNotContain("Solo questo", s.UltimaRisposta);
        Assert.True(s.UltimaRisposta == "Sposto il dentista a domani alle 11?", s.ToString());
        s.Risponde("sì");
        Assert.Equal(new[] { Rip.Il(16, 12, 11) }, s.Volte("il dentista"));
        Assert.Equal(Lunedi, s.Volte("la ginnastica"));
    }
}

/// <summary>
/// I saluti e le domande della ripetizione (la regola del gruppo "ascolto": un saluto non chiude piu' la conversazione, ma
/// non e' nemmeno il contenuto di una risposta). "A domani", "arrivederci", "ci vediamo domani", "buonanotte" detti mentre
/// Ghiotto aspetta una risposta non scelgono niente, non dicono un giorno e non correggono niente: «Scusa, non ho capito. Me
/// lo ripeti?», e la domanda resta. Con un no davanti ("no, arrivederci") resta un no.
/// </summary>
public class RipetizioniSalutiTests
{
    const string NonCapito = "Scusa, non ho capito. Me lo ripeti?";
    static readonly DateTime[] Lunedi = { Rip.Il(21, 12, 9), Rip.Il(28, 12, 9), Rip.Il(4, 1, 9, 0, 2027), Rip.Il(11, 1, 9, 0, 2027) };

    public static IEnumerable<object[]> Saluti() => new[] { "a domani", "arrivederci", "buonanotte", "ci vediamo domani", "va bene a domani", "ci sentiamo domani", "a presto" }
        .Select(x => new object[] { x });

    [Theory]
    [MemberData(nameof(Saluti))]
    public void SoloOTutte_PerCancellare_UnSalutoNonSceglie(string saluto)
    {
        using var s = new Simulatore();
        s.Ginnastica();
        s.Voce("cancella la ginnastica");
        s.Risponde(saluto);
        Assert.True(s.UltimaRisposta == NonCapito, s.ToString());
        Assert.Equal(Lunedi, s.Volte("la ginnastica"));
        // la domanda e' ancora aperta
        s.Risponde("solo questo");
        Assert.True(s.UltimaRisposta == "Fatto, ho cancellato solo la ginnastica di lunedì 21 dicembre. Le altre volte restano. Ti serve altro?", s.ToString());
    }

    /// <summary>La pastiglia di ogni giorno: "a domani" non e' "quella di domani", e non cancella niente.</summary>
    [Theory]
    [MemberData(nameof(Saluti))]
    public void SoloOTutte_OgniGiorno_ADomaniNonEQuellaDiDomani(string saluto)
    {
        using var s = new Simulatore();
        s.Pastiglia();
        s.Voce("cancella la pastiglia di venerdì");
        s.Risponde(saluto);
        Assert.True(s.UltimaRisposta == NonCapito, s.ToString());
        Assert.Equal(30, s.Volte("la pastiglia").Count);
    }

    [Theory]
    [InlineData("no, arrivederci")]
    [InlineData("no, a domani")]
    [InlineData("no grazie, a domani")]
    [InlineData("no buonanotte")]
    public void SoloOTutte_UnNoColSaluto_RestaUnNo(string risposta)
    {
        using var s = new Simulatore();
        s.Ginnastica();
        s.Voce("cancella la ginnastica");
        s.Risponde(risposta);
        Assert.True(s.UltimaRisposta.StartsWith("Va bene, lo lascio."), s.ToString());
        Assert.Equal(Lunedi, s.Volte("la ginnastica"));

        using var sposta = new Simulatore();
        sposta.Ginnastica();
        sposta.Voce("sposta la ginnastica alle 10");
        sposta.Risponde(risposta);
        Assert.True(sposta.UltimaRisposta.StartsWith("Va bene, lo lascio com'è."), sposta.ToString());
        Assert.Equal(Lunedi, sposta.Volte("la ginnastica"));
    }

    [Theory]
    [MemberData(nameof(Saluti))]
    public void ConfermaDiTutteLeVolte_UnSalutoNonEUnSi(string saluto)
    {
        using var s = new Simulatore();
        s.Ginnastica();
        s.Voce("cancella la ginnastica");
        s.Risponde("tutte le volte");
        s.Risponde(saluto);
        Assert.True(s.UltimaRisposta == NonCapito, s.ToString());
        Assert.Equal(Lunedi, s.Volte("la ginnastica"));
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == "Fatto, ho cancellato la ginnastica tutte le volte, da lunedì 21 dicembre in poi. Ti serve altro?", s.ToString());
    }

    /// <summary>Spostare: "ci vediamo domani", "arrivederci" non dicono dove spostarlo e non scelgono.</summary>
    [Theory]
    [InlineData("arrivederci")]
    [InlineData("buonanotte")]
    [InlineData("ci vediamo domani")]
    [InlineData("ci sentiamo domani")]
    [InlineData("va bene a domani")]
    public void SoloOTutte_PerSpostare_UnSalutoNonSceglieENonSposta(string saluto)
    {
        using var s = new Simulatore();
        s.Ginnastica();
        s.Voce("sposta la ginnastica alle 10");
        s.Risponde(saluto);
        Assert.True(s.UltimaRisposta == NonCapito, s.ToString());
        Assert.Equal(Lunedi, s.Volte("la ginnastica"));
        s.Risponde("solo questo");
        Assert.True(s.UltimaRisposta == "Fatto! Lunedì 21 dicembre alle 10 hai la ginnastica. Le altre volte restano come prima. Ti serve altro?", s.ToString());
    }

    /// <summary>«A cominciare da che giorno?»: "ci vediamo domani" non e' "da domani".</summary>
    [Theory]
    [MemberData(nameof(Saluti))]
    public void ACominciareDaCheGiorno_UnSalutoNonEIlGiorno(string saluto)
    {
        using var s = new Simulatore();
        s.Voce("ogni settimana alle 10 ho la ginnastica");
        Assert.True(s.UltimaRisposta == "A cominciare da che giorno?", s.ToString());
        s.Risponde(saluto);
        Assert.True(s.UltimaRisposta == NonCapito, s.ToString());
        Assert.Empty(s.Arch.SerieVive());
        // la domanda e' ancora aperta
        s.Risponde("da giovedì");
        Assert.True(s.UltimaRisposta == "Ogni giovedì alle 10 hai la ginnastica, a cominciare da giovedì 17 dicembre: giusto?", s.ToString());
    }

    [Theory]
    [InlineData("no, arrivederci")]
    [InlineData("no grazie, a domani")]
    public void ACominciareDaCheGiorno_UnNoColSaluto_LasciaStare(string risposta)
    {
        using var s = new Simulatore();
        s.Voce("ogni settimana alle 10 ho la ginnastica");
        s.Risponde(risposta);
        Assert.True(s.UltimaRisposta.StartsWith("Va bene, lascio stare."), s.ToString());
        Assert.Empty(s.Arch.SerieVive());
        Assert.Empty(s.Arch.Tutti());
    }

    /// <summary>«A che ora ...?» di un impegno che si ripete: un saluto non dice l'ora ne' il giorno.</summary>
    [Theory]
    [MemberData(nameof(Saluti))]
    public void ACheOra_UnSalutoNonDiceNeLOraNeIlGiorno(string saluto)
    {
        using var s = new Simulatore();
        s.Voce("ogni lunedì ho la ginnastica");
        Assert.True(s.UltimaRisposta == "A che ora è la ginnastica?", s.ToString());
        s.Risponde(saluto);
        Assert.True(s.UltimaRisposta == "Non ho capito l'ora. A che ora è la ginnastica? Per esempio: alle dieci.", s.ToString());
        s.Risponde("alle 9");
        Assert.True(s.UltimaRisposta == "Ogni lunedì alle 9 hai la ginnastica, a cominciare da lunedì 21 dicembre: giusto?", s.ToString());
    }

    /// <summary>«...: giusto?» di un impegno che si ripete: un saluto non e' un si', e "ci vediamo domani" non e' una correzione.</summary>
    [Theory]
    [MemberData(nameof(Saluti))]
    [InlineData("no, a domani")]
    [InlineData("anzi a domani")]
    public void Giusto_UnSalutoNonEUnSiENonCorregge(string saluto)
    {
        using var s = new Simulatore();
        s.Voce("ogni lunedì alle 9 ho la ginnastica");
        s.Risponde(saluto);
        Assert.True(s.UltimaRisposta == NonCapito, s.ToString());
        Assert.Empty(s.Arch.SerieVive());
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == "Ok! Ogni lunedì alle 9 hai la ginnastica. Te lo ricordo ogni volta mezz'ora prima! Ti serve altro?", s.ToString());
        Assert.Equal("la ginnastica: FREQ=WEEKLY;BYDAY=MO", s.Regole());
    }

    /// <summary>Appena segnato, "no grazie, a domani" (la risposta a «Ti serve altro?») non sposta la ripetizione a domani.</summary>
    [Theory]
    [InlineData("no, a domani")]
    [InlineData("no a domani")]
    [InlineData("anzi a domani")]
    [InlineData("no grazie, a domani")]
    [InlineData("a domani")]
    [InlineData("ci vediamo domani")]
    [InlineData("arrivederci")]
    [InlineData("no, arrivederci")]
    public void AppenaSegnato_UnSalutoNonCorreggeLaRipetizione(string saluto)
    {
        foreach (var modo in new[] { "voce", "nome", "scritto" })
        {
            using var s = new Simulatore();
            s.Dialogo("voce", "ogni lunedì alle 9 ho la ginnastica", "sì");
            s.Battuta(modo, saluto);
            Assert.True(!s.UltimaRisposta.Contains("correggo"), modo + "\n" + s);
            Assert.True(s.Regole() == "la ginnastica: FREQ=WEEKLY;BYDAY=MO", modo + "\n" + s);
            Assert.True(s.Volte("la ginnastica").SequenceEqual(Lunedi), modo + "\n" + s);
        }
    }

    /// <summary>Lo stesso per un appuntamento da solo (la stessa regola, nello stesso punto del codice).</summary>
    [Theory]
    [InlineData("no, a domani")]
    [InlineData("anzi a domani")]
    [InlineData("no grazie, a domani")]
    [InlineData("ci vediamo domani")]
    public void AppenaSegnatoUnAppuntamentoDaSolo_UnSalutoNonLoSposta(string saluto)
    {
        foreach (var modo in new[] { "voce", "nome", "scritto" })
        {
            using var s = new Simulatore();
            s.Dialogo("voce", "lunedì alle 9 ho la ginnastica", "sì");
            s.Battuta(modo, saluto);
            Assert.True(!s.UltimaRisposta.Contains("correggo"), modo + "\n" + s);
            Assert.True(s.Volte("la ginnastica").SequenceEqual(new[] { Rip.Il(21, 12, 9) }), modo + "\n" + s);
        }
    }

    /// <summary>Una correzione vera, invece, vale ancora: "no, domani" (senza "a") sposta l'appuntamento appena segnato.</summary>
    [Fact]
    public void AppenaSegnato_UnaCorrezioneVeraValeAncora()
    {
        using var s = new Simulatore();
        s.Dialogo("voce", "lunedì alle 9 ho la ginnastica", "sì");
        s.Risponde("no, domani");
        Assert.True(s.UltimaRisposta == "Ok, correggo: domani alle 9 hai la ginnastica. Ti serve altro?", s.ToString());

        using var serie = new Simulatore();
        serie.Dialogo("voce", "ogni lunedì alle 9 ho la ginnastica", "sì");
        serie.Risponde("no, alle 10");
        Assert.True(serie.UltimaRisposta == "Ok, correggo: ogni lunedì alle 10 hai la ginnastica. Ti serve altro?", serie.ToString());
    }

    /// <summary>«A che ora ...?» e «...: giusto?» di un appuntamento da solo: "ci vediamo domani" non e' "domani".</summary>
    [Fact]
    public void AppuntamentoDaSolo_CiVediamoDomaniNonEDomani()
    {
        using var s = new Simulatore();
        s.Voce("lunedì alle 9 ho la ginnastica");
        s.Risponde("ci vediamo domani");
        Assert.True(s.UltimaRisposta == NonCapito, s.ToString());
        s.Risponde("sì");
        Assert.Equal(new[] { Rip.Il(21, 12, 9) }, s.Volte("la ginnastica"));

        using var ora = new Simulatore();
        ora.Voce("lunedì ho la ginnastica");
        Assert.True(ora.UltimaRisposta == "A che ora è la ginnastica?", ora.ToString());
        ora.Risponde("ci vediamo domani");
        Assert.DoesNotContain("omani", ora.UltimaRisposta);
        ora.Risponde("alle 9");
        Assert.True(ora.UltimaRisposta == "Lunedì 21 dicembre alle 9 hai la ginnastica: giusto?", ora.ToString());
    }
}
