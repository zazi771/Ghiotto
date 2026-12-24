using System.Diagnostics;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// I promemoria degli impegni che si ripetono (decisione 8): ogni volta bussa col SUO promemoria (mezz'ora prima, se non si
/// dice altro), e confermarne una non tocca le altre. Qui gira la Sveglia vera sull'archivio del simulatore: decide lei
/// quando bussare.
/// </summary>
public class RipetizioniPromemoriaTests
{
    const string Bravo = "Bravo! Allora a dopo!";
    const string Pastiglia = "Ricordati che tra mezz'ora devi prendere la pastiglia!";

    /// <summary>Il simulatore con la Sveglia vera (il saluto dell'accensione qui non interessa: e' gia' stato fatto).</summary>
    static (Simulatore s, Sveglia sv) ConSveglia()
    {
        var s = new Simulatore();
        s.Attesa = t => t >= TimeSpan.FromSeconds(8) ? new TaskCompletionSource().Task : Task.CompletedTask;
        return (s, new Sveglia(s.Arch, s.Imp, s.Cervello, () => s.Adesso));
    }
    /// <summary>Un giro della sveglia a quell'ora: i promemoria che bussano (Ghiotto li dice).</summary>
    static List<EventoPromemoria> Alle(Simulatore s, Sveglia sv, DateTime ora)
    {
        s.Adesso = ora;
        s.Cervello.MattinoChiuso(DateOnly.FromDateTime(ora));
        var bussano = new List<EventoPromemoria>();
        foreach (var e in sv.Tick())
            if (e is EventoPromemoria p) { bussano.Add(p); _ = s.Conv.Promemoria(p); }
        s.Conv.Finito().Wait();
        return bussano;
    }
    /// <summary>La pastiglia ogni giorno a mezzogiorno, segnata a voce adesso (martedi' 15 alle 10): la prima e' oggi.</summary>
    static (Simulatore s, Sveglia sv) PastigliaAMezzogiorno()
    {
        var (s, sv) = ConSveglia();
        s.Dialogo("voce", "ogni giorno alle 12 prendo la pastiglia", "sì");
        Assert.True(s.UltimaRisposta == "Ok! Ogni giorno a mezzogiorno devi prendere la pastiglia. Te lo ricordo ogni volta mezz'ora prima! Ti serve altro?", s.ToString());
        return (s, sv);
    }
    static Appuntamento Volta(Simulatore s, int giorno, int mese = 12, int anno = 2026) =>
        s.Arch.Tra(new DateTime(anno, mese, giorno), new DateTime(anno, mese, giorno).AddDays(1)).Single();

    [Fact]
    public void OgniVoltaBussaMezzOraPrima_EConfermarneUnaNonToccaLeAltre()
    {
        var (s, sv) = PastigliaAMezzogiorno();
        using var _ = s;
        Assert.Empty(Alle(s, sv, Rip.Il(15, 12, 11, 29)));
        var oggi = Assert.Single(Alle(s, sv, Rip.Il(15, 12, 11, 30)));
        Assert.Equal(Rip.Il(15, 12, 12), oggi.App.Inizio);
        Assert.True(s.UltimaRisposta == Pastiglia, s.ToString());
        // la conferma (col nome) ferma QUESTA volta
        s.Voce("ho capito");
        Assert.True(s.UltimaRisposta == Bravo, s.ToString());
        Assert.True(Volta(s, 15).Confermato);
        Assert.All(new[] { 16, 17, 18 }, g => { var v = Volta(s, g); Assert.False(v.Avvisato); Assert.False(v.Confermato); });
        Assert.Empty(Alle(s, sv, Rip.Il(15, 12, 11, 33)));

        // domani bussa la volta di domani, per conto suo; senza il nome la ferma una frase chiara ("ho fatto")
        Assert.Empty(Alle(s, sv, Rip.Il(16, 12, 11, 29)));
        var domani = Assert.Single(Alle(s, sv, Rip.Il(16, 12, 11, 30)));
        Assert.Equal(Rip.Il(16, 12, 12), domani.App.Inizio);
        Assert.NotEqual(oggi.App.Id, domani.App.Id);
        Assert.True(s.UltimaRisposta == Pastiglia, s.ToString());
        s.Dice("ho fatto", wake: false);
        Assert.True(s.UltimaRisposta == Bravo, s.ToString());
        Assert.True(Volta(s, 16).Confermato);
        Assert.False(Volta(s, 17).Avvisato);

        // e dopodomani ancora
        var dopo = Assert.Single(Alle(s, sv, Rip.Il(17, 12, 11, 30)));
        Assert.Equal(Rip.Il(17, 12, 12), dopo.App.Inizio);
        s.Dice("sì", wake: false);
        Assert.True(s.UltimaRisposta == Bravo, s.ToString());
    }

    /// <summary>Non confermata: continua a bussare ogni due minuti e smette da sola un quarto d'ora dopo l'ora; la volta
    /// del giorno dopo bussa comunque, una volta sola.</summary>
    [Fact]
    public void UnaVoltaNonConfermata_NonFermaQuellaDelGiornoDopo()
    {
        var (s, sv) = PastigliaAMezzogiorno();
        using var _ = s;
        Assert.Single(Alle(s, sv, Rip.Il(15, 12, 11, 30)));
        var ancora = Assert.Single(Alle(s, sv, Rip.Il(15, 12, 11, 32)));
        Assert.Equal(Rip.Il(15, 12, 12), ancora.App.Inizio);
        Assert.Empty(Alle(s, sv, Rip.Il(15, 12, 12, 16)));          // smette da sola
        var domani = Assert.Single(Alle(s, sv, Rip.Il(16, 12, 11, 30)));
        Assert.Equal(Rip.Il(16, 12, 12), domani.App.Inizio);
    }

    [Fact]
    public void OgniLunedi_BussaSoloIlLunedi()
    {
        var (s, sv) = ConSveglia();
        using var _ = s;
        s.Dialogo("voce", "ogni lunedì alle 9 ho la ginnastica", "sì");
        Assert.Empty(Alle(s, sv, Rip.Il(20, 12, 8, 30)));
        var primo = Assert.Single(Alle(s, sv, Rip.Il(21, 12, 8, 30)));
        Assert.True(s.UltimaRisposta == "Ricordati che tra mezz'ora hai la ginnastica!", s.ToString());
        s.Voce("ho capito");
        Assert.True(s.UltimaRisposta == Bravo, s.ToString());
        Assert.Empty(Alle(s, sv, Rip.Il(22, 12, 8, 30)));
        Assert.Empty(Alle(s, sv, Rip.Il(27, 12, 8, 30)));
        var secondo = Assert.Single(Alle(s, sv, Rip.Il(28, 12, 8, 30)));
        Assert.NotEqual(primo.App.Id, secondo.App.Id);
        Assert.Equal(Rip.Il(28, 12, 9), secondo.App.Inizio);
    }

    /// <summary>Anche molto piu' avanti (le volte si preparano man mano): tra tre mesi il lunedi' bussa ancora.</summary>
    [Fact]
    public void TraTreMesi_BussaAncora()
    {
        var (s, sv) = ConSveglia();
        using var _ = s;
        s.Dialogo("voce", "ogni lunedì alle 9 ho la ginnastica", "sì");
        // (il PC resta acceso: la sveglia gira ogni giorno, qui una volta per settimana basta)
        for (var g = Rip.Il(21, 12, 8, 30); g < Rip.Il(15, 3, 0, 0, 2027); g = g.AddDays(7))
        {
            var e = Assert.Single(Alle(s, sv, g));
            Assert.Equal(g.AddMinutes(30), e.App.Inizio);
            s.Voce("ho capito");
        }
        var marzo = Assert.Single(Alle(s, sv, Rip.Il(15, 3, 8, 30, 2027)));
        Assert.Equal(Rip.Il(15, 3, 9, 0, 2027), marzo.App.Inizio);
    }

    /// <summary>Il PC e' rimasto spento per giorni: le volte passate non bussano tutte insieme all'accensione.</summary>
    [Fact]
    public void DopoGiorniDiPcSpento_LeVoltePassateNonBussano()
    {
        var (s, sv) = ConSveglia();
        using var _ = s;
        s.Serie("la pastiglia", Rip.OgniGiorno, Rip.Il(1, 12, 12));        // da due settimane, mai vista dalla sveglia
        Assert.Empty(Alle(s, sv, Rip.Il(15, 12, 10)));
        var oggi = Assert.Single(Alle(s, sv, Rip.Il(15, 12, 11, 30)));
        Assert.Equal(Rip.Il(15, 12, 12), oggi.App.Inizio);
    }

    /// <summary>"Non mi avvisare", appena segnato: vale per tutte le volte.</summary>
    [Theory]
    [InlineData("voce")]
    [InlineData("scritto")]
    public void NonMiAvvisare_ValePerTutteLeVolte(string modo)
    {
        var (s, sv) = PastigliaAMezzogiorno();
        using var _ = s;
        if (modo == "scritto") s.Scrive("non mi avvisare"); else s.Voce("non mi avvisare");
        Assert.True(s.UltimaRisposta == "Va bene, per \"prendo la pastiglia\" non ti avviso. Ti serve altro?", s.ToString());
        foreach (var g in new[] { 15, 16, 17, 25 })
        {
            Assert.Empty(Alle(s, sv, Rip.Il(g, 12, 11, 30)));
            Assert.Empty(Alle(s, sv, Rip.Il(g, 12, 12, 0)));
        }
        // gli impegni ci sono sempre
        s.Voce("che impegni ho domani");
        Assert.Contains("a mezzogiorno la pastiglia", s.UltimaRisposta);
    }

    /// <summary>"Avvisami un'ora prima", appena segnato: ogni volta un'ora prima.</summary>
    [Fact]
    public void AvvisamiUnOraPrima_ValePerTutteLeVolte()
    {
        var (s, sv) = PastigliaAMezzogiorno();
        using var _ = s;
        s.Voce("avvisami un'ora prima");
        Assert.True(s.UltimaRisposta == "Va bene, per \"prendo la pastiglia\" ti avviso ogni volta un'ora prima. Ti serve altro?", s.ToString());
        foreach (var g in new[] { 15, 16, 30 })
        {
            Assert.Empty(Alle(s, sv, Rip.Il(g, 12, 10, 59)));
            var e = Assert.Single(Alle(s, sv, Rip.Il(g, 12, 11, 0)));
            Assert.True(s.UltimaRisposta == "Ricordati che tra un'ora devi prendere la pastiglia!", s.ToString());
            Assert.Equal(Rip.Il(g, 12, 12), e.App.Inizio);
            s.Voce("ho capito");
            Assert.Empty(Alle(s, sv, Rip.Il(g, 12, 11, 30)));
        }
    }

    /// <summary>Il preavviso detto gia' segnandolo ("... avvisami un'ora prima"): ogni volta.</summary>
    [Fact]
    public void PreavvisoDettoSegnandolo_OgniVolta()
    {
        var (s, sv) = ConSveglia();
        using var _ = s;
        s.Dialogo("voce", "ogni lunedì alle 9 ho la ginnastica, avvisami un'ora prima", "sì");
        Assert.True(s.UltimaRisposta == "Ok! Ogni lunedì alle 9 hai la ginnastica. Te lo ricordo ogni volta un'ora prima! Ti serve altro?", s.ToString());
        Assert.Single(Alle(s, sv, Rip.Il(21, 12, 8, 0)));
        s.Voce("ho capito");
        Assert.Single(Alle(s, sv, Rip.Il(28, 12, 8, 0)));
    }

    /// <summary>"Ricordamelo tra dieci minuti" mentre bussa: rimanda questa volta; domani bussa alla solita ora.</summary>
    [Fact]
    public void RicordameloTraDieciMinuti_RimandaSoloQuestaVolta()
    {
        var (s, sv) = PastigliaAMezzogiorno();
        using var _ = s;
        Assert.Single(Alle(s, sv, Rip.Il(15, 12, 11, 30)));
        s.Voce("ricordamelo tra dieci minuti");
        Assert.True(s.UltimaRisposta == "Va bene, te lo ricordo tra 10 minuti.", s.ToString());
        Assert.Empty(Alle(s, sv, Rip.Il(15, 12, 11, 35)));
        Assert.Single(Alle(s, sv, Rip.Il(15, 12, 11, 40)));
        Assert.True(s.UltimaRisposta == "Ricordati che tra 20 minuti devi prendere la pastiglia!", s.ToString());
        s.Voce("fatto");
        Assert.True(s.UltimaRisposta == Bravo, s.ToString());
        Assert.Single(Alle(s, sv, Rip.Il(16, 12, 11, 30)));
        Assert.True(s.UltimaRisposta == Pastiglia, s.ToString());
    }

    /// <summary>Mentre bussa, "cancellalo": e' un impegno che si ripete, e chiede se solo questo o tutte le volte.</summary>
    [Fact]
    public void MentreBussa_Cancellalo_SoloQuesto_DomaniBussaAncora()
    {
        var (s, sv) = PastigliaAMezzogiorno();
        using var _ = s;
        Assert.Single(Alle(s, sv, Rip.Il(15, 12, 11, 30)));
        s.Voce("cancellalo");
        Assert.True(s.UltimaRisposta == "Cancello la pastiglia di oggi a mezzogiorno? Si ripete ogni giorno. Solo questo o tutte le volte?", s.ToString());
        s.Risponde("solo questo");
        Assert.True(s.UltimaRisposta == "Fatto, ho cancellato solo la pastiglia di oggi. Le altre volte restano. Ti serve altro?", s.ToString());
        Assert.Empty(Alle(s, sv, Rip.Il(15, 12, 11, 40)));
        var domani = Assert.Single(Alle(s, sv, Rip.Il(16, 12, 11, 30)));
        Assert.Equal(Rip.Il(16, 12, 12), domani.App.Inizio);
    }

    [Fact]
    public void MentreBussa_Cancellalo_TutteLeVolte_NonBussaPiu()
    {
        var (s, sv) = PastigliaAMezzogiorno();
        using var _ = s;
        Assert.Single(Alle(s, sv, Rip.Il(15, 12, 11, 30)));
        s.Voce("cancellalo");
        s.Risponde("tutte le volte");
        Assert.True(s.UltimaRisposta == "Cancello la pastiglia tutte le volte, da oggi in poi?", s.ToString());
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == "Fatto, ho cancellato la pastiglia tutte le volte, da oggi in poi. Ti serve altro?", s.ToString());
        foreach (var g in new[] { 15, 16, 17, 30 })
        {
            Assert.Empty(Alle(s, sv, Rip.Il(g, 12, 11, 30)));
            Assert.Empty(Alle(s, sv, Rip.Il(g, 12, 12, 0)));
        }
    }

    [Fact]
    public void MentreBussa_SpostaloAlle13_SoloQuesto_BussaDiNuovoPerQuellaVolta()
    {
        var (s, sv) = PastigliaAMezzogiorno();
        using var _ = s;
        Assert.Single(Alle(s, sv, Rip.Il(15, 12, 11, 30)));
        s.Voce("spostalo alle 13");
        Assert.True(s.UltimaRisposta == "Sposto la pastiglia a oggi alle 13? Si ripete ogni giorno. Solo questo o tutte le volte?", s.ToString());
        s.Risponde("solo questo");
        Assert.True(s.UltimaRisposta == "Fatto! Oggi alle 13 devi prendere la pastiglia. Le altre volte restano come prima. Ti serve altro?", s.ToString());
        Assert.Empty(Alle(s, sv, Rip.Il(15, 12, 12, 0)));
        var oggi = Assert.Single(Alle(s, sv, Rip.Il(15, 12, 12, 30)));
        Assert.Equal(Rip.Il(15, 12, 13), oggi.App.Inizio);
        s.Voce("ho capito");
        var domani = Assert.Single(Alle(s, sv, Rip.Il(16, 12, 11, 30)));
        Assert.Equal(Rip.Il(16, 12, 12), domani.App.Inizio);
    }

    /// <summary>Spostate tutte le volte alle 15: da oggi bussa alle 14:30.</summary>
    [Fact]
    public void SpostateTutteLeVolte_BussaAllOraNuova()
    {
        var (s, sv) = PastigliaAMezzogiorno();
        using var _ = s;
        s.Voce("sposta la pastiglia alle 15 tutte le volte");
        Assert.True(s.UltimaRisposta == "Sposto la pastiglia tutte le volte, ogni giorno alle 15 a cominciare da oggi?", s.ToString());
        s.Risponde("sì");
        foreach (var g in new[] { 15, 16, 17 })
        {
            Assert.Empty(Alle(s, sv, Rip.Il(g, 12, 11, 30)));
            var e = Assert.Single(Alle(s, sv, Rip.Il(g, 12, 14, 30)));
            Assert.Equal(Rip.Il(g, 12, 15), e.App.Inizio);
            s.Voce("ho capito");
        }
    }

    /// <summary>Decisione E: per il saluto dell'accensione una volta di oggi di un impegno di ogni giorno conta come ogni
    /// altro impegno di oggi.</summary>
    [Fact]
    public void IlSalutoDellAccensione_ContaLaVoltaDiOggi()
    {
        using var s = new Simulatore();
        Assert.Null(s.Cervello.SalutoMattino());                    // oggi niente: nessun saluto
        s.Serie("la pastiglia", Rip.OgniGiorno, Rip.Il(1, 12, 20));
        var saluto = s.Cervello.SalutoMattino();
        Assert.NotNull(saluto);
        Assert.Contains("hai degli impegni oggi", saluto!.Testo);
    }
}

/// <summary>
/// Le correzioni dette subito dopo aver segnato un impegno che si ripete ("no, alle 10", "anzi il martedì", "non è la
/// ginnastica, è il nuoto", "fino a marzo"): valgono per tutte le volte, come la correzione di un appuntamento da solo vale per
/// quell'appuntamento.
/// </summary>
public class RipetizioniCorrezioniTests
{
    public static IEnumerable<object[]> Modi() => RipetizioniCreazioneTests.Modi();

    static Simulatore Segnata()
    {
        var s = new Simulatore();
        s.Dialogo("voce", "ogni lunedì alle 9 ho la ginnastica", "sì");
        Assert.True(s.UltimaRisposta == "Ok! Ogni lunedì alle 9 hai la ginnastica. Te lo ricordo ogni volta mezz'ora prima! Ti serve altro?", s.ToString());
        return s;
    }

    [Theory]
    [MemberData(nameof(Modi))]
    public void NoAlle10_CambiaLOraDiTutteLeVolte(string modo)
    {
        using var s = Segnata();
        s.Battuta(modo, "no, alle 10");
        Assert.True(s.UltimaRisposta == "Ok, correggo: ogni lunedì alle 10 hai la ginnastica. Ti serve altro?", s.ToString());
        Assert.Equal(new[] { Rip.Il(21, 12, 10), Rip.Il(28, 12, 10), Rip.Il(4, 1, 10, 0, 2027), Rip.Il(11, 1, 10, 0, 2027) }, s.Volte("la ginnastica"));
        Assert.Equal("la ginnastica: FREQ=WEEKLY;BYDAY=MO", s.Regole());
        // una serie sola, senza doppioni
        Assert.Single(s.Arch.SerieVive());
        Assert.All(s.Arch.Tra(s.Adesso, s.Adesso.AddDays(30)), a => { Assert.False(a.Avvisato); Assert.Equal(30, a.PreavvisoMin); });
    }

    [Theory]
    [MemberData(nameof(Modi))]
    public void AnziIlMartedi_CambiaIlGiornoDiTutteLeVolte(string modo)
    {
        using var s = Segnata();
        s.Battuta(modo, "anzi il martedì");
        Assert.True(s.UltimaRisposta == "Ok, correggo: ogni martedì alle 9 hai la ginnastica, a cominciare da martedì 22 dicembre. Ti serve altro?", s.ToString());
        Assert.Equal(new[] { Rip.Il(22, 12, 9), Rip.Il(29, 12, 9), Rip.Il(5, 1, 9, 0, 2027), Rip.Il(12, 1, 9, 0, 2027) }, s.Volte("la ginnastica"));
        Assert.Equal("la ginnastica: FREQ=WEEKLY;BYDAY=TU", s.Regole());
    }

    [Theory]
    [MemberData(nameof(Modi))]
    public void NonELaGinnasticaEIlNuoto_CambiaIlNomeDiTutteLeVolte(string modo)
    {
        using var s = Segnata();
        s.Battuta(modo, "non è la ginnastica, è il nuoto");
        Assert.True(s.UltimaRisposta == "Ok, correggo: ogni lunedì alle 9 hai il nuoto. Ti serve altro?", s.ToString());
        Assert.Empty(s.Volte("la ginnastica"));
        Assert.Equal(new[] { Rip.Il(21, 12, 9), Rip.Il(28, 12, 9), Rip.Il(4, 1, 9, 0, 2027), Rip.Il(11, 1, 9, 0, 2027) }, s.Volte("il nuoto"));
        s.Voce("che impegni ho lunedì 28");
        Assert.True(s.UltimaRisposta == "Lunedì 28 dicembre hai un impegno: alle 9 il nuoto. Ti serve altro?", s.ToString());
    }

    public static IEnumerable<object[]> Correzioni() => new[]
    {
        new object[] { "no, ogni martedì e giovedì", "Ok, correggo: ogni martedì e giovedì alle 9 hai la ginnastica, a cominciare da martedì 22 dicembre. Ti serve altro?", "FREQ=WEEKLY;BYDAY=TU,TH", "2026-12-22 09:00" },
        new object[] { "no, fino a marzo", "Ok, correggo: ogni lunedì alle 9 hai la ginnastica, da lunedì 21 dicembre fino a mercoledì 31 marzo 2027. Ti serve altro?", "FREQ=WEEKLY;BYDAY=MO", "2026-12-21 09:00" },
        new object[] { "no, da gennaio", "Ok, correggo: ogni lunedì alle 9 hai la ginnastica, a cominciare da lunedì 4 gennaio 2027. Ti serve altro?", "FREQ=WEEKLY;BYDAY=MO", "2027-01-04 09:00" },
        new object[] { "no, lunedì alle 9 e mezza", "Ok, correggo: ogni lunedì alle 9 e mezza hai la ginnastica. Ti serve altro?", "FREQ=WEEKLY;BYDAY=MO", "2026-12-21 09:30" },
        new object[] { "no, di sera", "Ok, correggo: ogni lunedì alle 21 hai la ginnastica. Ti serve altro?", "FREQ=WEEKLY;BYDAY=MO", "2026-12-21 21:00" },
        new object[] { "no, il nuoto", "Ok, correggo: ogni lunedì alle 9 hai il nuoto. Ti serve altro?", "FREQ=WEEKLY;BYDAY=MO", "2026-12-21 09:00" },
    };

    [Theory]
    [MemberData(nameof(Correzioni))]
    public void AltreCorrezioni_ColNome(string correzione, string risposta, string regola, string prima)
    {
        using var s = Segnata();
        s.Voce(correzione);
        Assert.True(s.UltimaRisposta == risposta, s.ToString());
        var serie = Assert.Single(s.Arch.SerieVive());
        Assert.Equal(regola, serie.Regola.Scritta());
        Assert.Equal(DateTime.Parse(prima), s.Arch.Tra(s.Adesso, s.Adesso.AddDays(60)).Min(a => a.Inizio));
    }

    [Fact]
    public void FinoAMarzo_LaSerieFinisceDavvero()
    {
        using var s = Segnata();
        s.Voce("no, fino a marzo");
        Assert.Equal(new DateOnly(2027, 3, 31), s.Arch.SerieVive().Single().Fino);
        var volte = s.Volte("la ginnastica", 200);
        Assert.Equal(Rip.Il(29, 3, 9, 0, 2027), volte[^1]);
        Assert.Equal(15, volte.Count);
    }

    /// <summary>"No, alle 5": prima «Di mattina o di sera?», poi la correzione vale per tutte.</summary>
    [Theory]
    [MemberData(nameof(Modi))]
    public void NoAlle5_DiMattinaODiSera(string modo)
    {
        using var s = Segnata();
        s.Battuta(modo, "no, alle 5");
        Assert.True(s.UltimaRisposta == "Di mattina o di sera?", s.ToString());
        s.Battuta(modo, "di sera");
        Assert.True(s.UltimaRisposta == "Ok, correggo: ogni lunedì alle 17 hai la ginnastica. Ti serve altro?", s.ToString());
        Assert.Equal(new[] { Rip.Il(21, 12, 17), Rip.Il(28, 12, 17), Rip.Il(4, 1, 17, 0, 2027), Rip.Il(11, 1, 17, 0, 2027) }, s.Volte("la ginnastica"));
    }

    /// <summary>"No grazie" dopo «Ti serve altro?» non e' una correzione: chiude, e la ripetizione resta com'e'.</summary>
    [Theory]
    [InlineData("no")]
    [InlineData("no grazie")]
    [InlineData("a posto")]
    public void NoGrazie_NonEUnaCorrezione(string frase)
    {
        using var s = Segnata();
        s.Risponde(frase);
        Assert.True(s.UltimaRisposta == "Va bene, a dopo!", s.ToString());
        Assert.Equal("la ginnastica: FREQ=WEEKLY;BYDAY=MO", s.Regole());
        Assert.Equal(new[] { Rip.Il(21, 12, 9), Rip.Il(28, 12, 9), Rip.Il(4, 1, 9, 0, 2027), Rip.Il(11, 1, 9, 0, 2027) }, s.Volte("la ginnastica"));
    }

    /// <summary>Il preavviso, detto dopo: "avvisami un'ora prima", "avvisami alle 8", "non mi avvisare" valgono per ogni volta.</summary>
    [Theory]
    [InlineData("avvisami un'ora prima", "Va bene, per \"la ginnastica\" ti avviso ogni volta un'ora prima. Ti serve altro?", 60)]
    [InlineData("avvisami alle 8", "Va bene, per \"la ginnastica\" ti avviso ogni volta alle 8. Ti serve altro?", 60)]
    [InlineData("avvisami due ore prima della ginnastica", "Va bene, per \"la ginnastica\" ti avviso ogni volta 2 ore prima. Ti serve altro?", 120)]
    public void IlPreavvisoDettoDopo_ValeOgniVolta(string frase, string risposta, int minuti)
    {
        foreach (var modo in new[] { "nome", "scritto" })
        {
            using var s = Segnata();
            s.Battuta(modo, frase);
            Assert.True(s.UltimaRisposta == risposta, modo + "\n" + s);
            var volte = s.Arch.Tra(s.Adesso, s.Adesso.AddDays(30));
            Assert.Equal(4, volte.Count);
            Assert.All(volte, a => Assert.Equal(minuti, a.PreavvisoMin));
            // anche le volte che si preparano piu' avanti
            Assert.All(s.Arch.Tra(s.Adesso.AddDays(200), s.Adesso.AddDays(230)), a => Assert.Equal(minuti, a.PreavvisoMin));
        }
    }

    /// <summary>La correzione di un appuntamento da solo resta quella di prima (non diventa una ripetizione).</summary>
    [Fact]
    public void UnAppuntamentoDaSolo_SiCorreggeComePrima()
    {
        using var s = new Simulatore();
        s.Dialogo("voce", "lunedì alle 9 ho la ginnastica", "sì");
        s.Risponde("no, alle 10");
        Assert.True(s.UltimaRisposta == "Ok, correggo: lunedì 21 dicembre alle 10 hai la ginnastica. Ti serve altro?", s.ToString());
        Assert.Empty(s.Arch.SerieVive());
        Assert.Equal(new[] { Rip.Il(21, 12, 10) }, s.Volte("la ginnastica", 60));
    }

    // ------------------------------------------------------------ appena segnato DA SOLO, dice che si ripete
    const string OgniLunediGiusto = "Ogni lunedì alle 9 hai la ginnastica, a cominciare da lunedì 21 dicembre: giusto?";
    const string OgniLunediOk = "Ok! Ogni lunedì alle 9 hai la ginnastica. Te lo ricordo ogni volta mezz'ora prima! Ti serve altro?";

    /// <summary>"Lunedì alle 9 ho la ginnastica", "sì": segnato da solo (e Ghiotto ha appena chiesto «Ti serve altro?»).</summary>
    static Simulatore SegnatoDaSolo(string frase = "lunedì alle 9 ho la ginnastica")
    {
        var s = new Simulatore();
        s.Dialogo("voce", frase, "sì");
        Assert.True(s.UltimaRisposta.StartsWith("Ok! ") && s.UltimaRisposta.EndsWith("Ti serve altro?"), s.ToString());
        Assert.Empty(s.Arch.SerieVive());
        return s;
    }
    static readonly DateTime[] IQuattroLunedi = { Rip.Il(21, 12, 9), Rip.Il(28, 12, 9), Rip.Il(4, 1, 9, 0, 2027), Rip.Il(11, 1, 9, 0, 2027) };

    public static IEnumerable<object[]> DiceCheSiRipete() =>
        from modo in new[] { "voce", "nome", "scritto" }
        from frase in new[] { "no, ogni lunedì", "sì, ogni lunedì", "anzi tutti i lunedì", "ogni lunedì", "tutti i lunedì", "ogni settimana", "è ogni lunedì",
                              "scusa, ogni lunedì", "no, ogni lunedì alle 9", "no, la ginnastica è ogni lunedì" }
        select new object[] { modo, frase };

    /// <summary>La correzione "no, ogni lunedì" (e la risposta "sì, ogni lunedì" a «Ti serve altro?») appena segnato da solo:
    /// diventa un impegno che si ripete, passando dal solito "...: giusto?", e quello segnato prima e' la sua prima volta.</summary>
    [Theory]
    [MemberData(nameof(DiceCheSiRipete))]
    public void AppenaSegnatoDaSolo_DiceCheSiRipete_ChiedeGiustoEPoiSiRipete(string modo, string frase)
    {
        using var s = SegnatoDaSolo();
        s.Battuta(modo, frase);
        Assert.True(s.UltimaRisposta == OgniLunediGiusto, $"{modo} \"{frase}\"\n{s}");
        // finche' non dice di si' resta l'appuntamento da solo
        Assert.Empty(s.Arch.SerieVive());
        Assert.Equal(new[] { Rip.Il(21, 12, 9) }, s.Volte("la ginnastica", 60));
        s.Battuta(modo, "sì");
        Assert.True(s.UltimaRisposta == OgniLunediOk, $"{modo} \"{frase}\"\n{s}");
        Assert.Equal("la ginnastica: FREQ=WEEKLY;BYDAY=MO", s.Regole());
        Assert.Equal(IQuattroLunedi, s.Volte("la ginnastica"));          // una per lunedi': non ne restano due il 21
        Assert.All(s.Arch.Tra(s.Adesso, s.Adesso.AddDays(30)), a => Assert.NotNull(a.Serie));
    }

    [Theory]
    [InlineData("no")]
    [InlineData("no grazie")]
    public void AppenaSegnatoDaSolo_NoOgniLunedi_PoiNo_RestaDaSolo(string no)
    {
        using var s = SegnatoDaSolo();
        s.Risponde("no, ogni lunedì");
        Assert.True(s.UltimaRisposta == OgniLunediGiusto, s.ToString());
        s.Risponde(no);
        Assert.Empty(s.Arch.SerieVive());
        Assert.Equal(new[] { Rip.Il(21, 12, 9) }, s.Volte("la ginnastica", 60));
    }

    /// <summary>Con un'altra ora o un altro giorno ("no, ogni lunedì alle 10", "no, ogni martedì"): l'appuntamento segnato
    /// prima non resta accanto alla ripetizione.</summary>
    [Theory]
    [InlineData("no, ogni lunedì alle 10", "Ogni lunedì alle 10 hai la ginnastica, a cominciare da lunedì 21 dicembre: giusto?", "FREQ=WEEKLY;BYDAY=MO", "2026-12-21 10:00", "2026-12-28 10:00")]
    [InlineData("no, ogni martedì", "Ogni martedì alle 9 hai la ginnastica, a cominciare da martedì 22 dicembre: giusto?", "FREQ=WEEKLY;BYDAY=TU", "2026-12-22 09:00", "2026-12-29 09:00")]
    [InlineData("no, ogni lunedì e giovedì", "Ogni lunedì e giovedì alle 9 hai la ginnastica, a cominciare da lunedì 21 dicembre: giusto?", "FREQ=WEEKLY;BYDAY=MO,TH", "2026-12-21 09:00", "2026-12-24 09:00")]
    [InlineData("no, tutti i giorni", "Ogni giorno alle 9 hai la ginnastica, a cominciare da lunedì 21 dicembre: giusto?", "FREQ=DAILY", "2026-12-21 09:00", "2026-12-22 09:00")]
    [InlineData("no, ogni lunedì fino a marzo", "Ogni lunedì alle 9 hai la ginnastica, da lunedì 21 dicembre fino a mercoledì 31 marzo 2027: giusto?", "FREQ=WEEKLY;BYDAY=MO", "2026-12-21 09:00", "2026-12-28 09:00")]
    public void AppenaSegnatoDaSolo_ConUnAltraOraOUnAltroGiorno_NonNeRestanoDue(string frase, string giusto, string regola, string prima, string seconda)
    {
        foreach (var modo in new[] { "voce", "nome", "scritto" })
        {
            using var s = SegnatoDaSolo();
            s.Battuta(modo, frase);
            Assert.True(s.UltimaRisposta == giusto, modo + "\n" + s);
            s.Battuta(modo, "sì");
            Assert.True(s.UltimaRisposta.StartsWith("Ok! "), modo + "\n" + s);
            Assert.Equal(regola, s.Arch.SerieVive().Single().Regola.Scritta());
            var volte = s.Volte("la ginnastica");
            Assert.Equal(DateTime.Parse(prima), volte[0]);
            Assert.Equal(DateTime.Parse(seconda), volte[1]);
            Assert.All(s.Arch.Tra(s.Adesso, s.Adesso.AddDays(30)), a => Assert.NotNull(a.Serie));
            Assert.Equal(volte.Count, volte.Distinct().Count());
        }
    }

    /// <summary>La correzione detta a quel "giusto?" ("no, alle 10") vale per la ripetizione; il primo appuntamento non resta.</summary>
    [Fact]
    public void AppenaSegnatoDaSolo_NoOgniLunedi_PoiNoAlle10()
    {
        using var s = SegnatoDaSolo();
        s.Risponde("no, ogni lunedì");
        s.Risponde("no, alle 10");
        Assert.True(s.UltimaRisposta == "Ogni lunedì alle 10 hai la ginnastica, a cominciare da lunedì 21 dicembre: giusto?", s.ToString());
        s.Risponde("sì");
        Assert.Equal(new[] { Rip.Il(21, 12, 10), Rip.Il(28, 12, 10), Rip.Il(4, 1, 10, 0, 2027), Rip.Il(11, 1, 10, 0, 2027) }, s.Volte("la ginnastica"));
        // e subito dopo si corregge ancora, come ogni impegno che si ripete appena segnato
        s.Risponde("no, alle 11");
        Assert.True(s.UltimaRisposta == "Ok, correggo: ogni lunedì alle 11 hai la ginnastica. Ti serve altro?", s.ToString());
        Assert.Single(s.Arch.SerieVive());
    }

    [Theory]
    [InlineData("domani alle 8 prendo la pastiglia", "no, ogni giorno", "Ogni giorno alle 8 devi prendere la pastiglia, a cominciare da domani: giusto?", "FREQ=DAILY")]
    [InlineData("domani alle 8 prendo la pastiglia", "tutti i giorni", "Ogni giorno alle 8 devi prendere la pastiglia, a cominciare da domani: giusto?", "FREQ=DAILY")]
    [InlineData("domani alle 8 prendo la pastiglia", "sì, dal lunedì al venerdì", "Dal lunedì al venerdì alle 8 devi prendere la pastiglia, a cominciare da domani: giusto?", "FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR")]
    [InlineData("il 5 gennaio alle 10 pago l'affitto", "sì, ogni mese", "Il 5 di ogni mese alle 10 devi pagare l'affitto, a cominciare da martedì 5 gennaio 2027: giusto?", "FREQ=MONTHLY;BYMONTHDAY=5")]
    [InlineData("il 20 marzo è il compleanno di Anna", "ogni anno", "Ogni anno il 20 marzo alle 9 hai il compleanno di anna, a cominciare da sabato 20 marzo 2027: giusto?", "FREQ=YEARLY;BYMONTH=3;BYMONTHDAY=20")]
    [InlineData("giovedì alle 17 vado dal fisioterapista", "no, ogni quindici giorni", "Ogni due settimane il giovedì alle 17 devi andare dal fisioterapista, a cominciare da giovedì 17 dicembre: giusto?", "FREQ=WEEKLY;INTERVAL=2;BYDAY=TH")]
    public void AppenaSegnatoDaSolo_LeAltreForme(string frase, string correzione, string giusto, string regola)
    {
        using var s = SegnatoDaSolo(frase);
        var prima = s.Arch.Tra(s.Adesso, s.Adesso.AddDays(400)).Single();
        s.Voce(correzione);
        Assert.True(s.UltimaRisposta == giusto, s.ToString());
        s.Risponde("sì");
        var serie = Assert.Single(s.Arch.SerieVive());
        Assert.Equal(regola, serie.Regola.Scritta());
        Assert.Equal(prima.Titolo, serie.Titolo);
        Assert.Equal(prima.Inizio, serie.Inizio);
        // quello segnato prima e' la prima volta (lo stesso appuntamento, non un altro accanto)
        var primaVolta = s.Arch.Tra(prima.Inizio, prima.Inizio.AddMinutes(1)).Single();
        Assert.Equal(prima.Id, primaVolta.Id);
        Assert.Equal(serie.Id, primaVolta.Serie);
    }

    /// <summary>Il promemoria chiesto per quell'appuntamento ("avvisami un'ora prima") resta, per tutte le volte.</summary>
    [Fact]
    public void AppenaSegnatoDaSolo_IlPreavvisoChiestoResta()
    {
        using var s = SegnatoDaSolo("lunedì alle 9 ho la ginnastica, avvisami un'ora prima");
        s.Risponde("no, ogni lunedì");
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == "Ok! Ogni lunedì alle 9 hai la ginnastica. Te lo ricordo ogni volta un'ora prima! Ti serve altro?", s.ToString());
        Assert.All(s.Arch.Tra(s.Adesso, s.Adesso.AddDays(30)), a => Assert.Equal(60, a.PreavvisoMin));
    }

    /// <summary>Non diventa una ripetizione quello che non lo dice: una forma che nessuno ha chiesto ("ogni due giorni"), una
    /// frase intera con un'altra cosa (e' un impegno nuovo), la domanda sugli impegni, e niente dopo un quarto d'ora.</summary>
    [Fact]
    public void AppenaSegnatoDaSolo_QuelloCheNonLoFaDiventareUnaRipetizione()
    {
        using (var s = SegnatoDaSolo())
        {
            s.Voce("no, ogni due giorni");
            Assert.True(s.UltimaRisposta == "Scusa, non ho capito. Me lo ripeti?", s.ToString());
            Assert.Empty(s.Arch.SerieVive());
            Assert.Equal(new[] { Rip.Il(21, 12, 9) }, s.Volte("la ginnastica", 60));
        }
        using (var s = SegnatoDaSolo())
        {
            // un'altra cosa: un impegno nuovo, e la ginnastica di lunedi' resta com'e'
            s.Voce("ogni giorno alle 8 prendo la pastiglia");
            Assert.True(s.UltimaRisposta == "Ogni giorno alle 8 devi prendere la pastiglia, a cominciare da domani: giusto?", s.ToString());
            s.Risponde("sì");
            Assert.Equal("FREQ=DAILY", s.Arch.SerieVive().Single().Regola.Scritta());
            Assert.Equal(new[] { Rip.Il(21, 12, 9) }, s.Volte("la ginnastica", 60));
            Assert.Null(s.Arch.Tra(Rip.Il(21, 12, 9), Rip.Il(21, 12, 9, 1)).Single().Serie);
        }
        using (var s = SegnatoDaSolo())
        {
            s.Voce("che impegni ho lunedì");
            Assert.True(s.UltimaRisposta == "Lunedì 21 dicembre hai un impegno: alle 9 la ginnastica. Ti serve altro?", s.ToString());
            Assert.Empty(s.Arch.SerieVive());
        }
        using (var s = SegnatoDaSolo())
        {
            s.Passano(20 * 60);
            s.Voce("no, ogni lunedì");
            Assert.False(s.UltimaRisposta.EndsWith("giusto?"), s.ToString());
            Assert.Empty(s.Arch.SerieVive());
            Assert.Equal(new[] { Rip.Il(21, 12, 9) }, s.Volte("la ginnastica", 60));
        }
    }
}

/// <summary>
/// Gli impegni che si ripetono negli altri posti: la ricerca col tasto Calendario (una riga per impegno, non centinaia), i
/// calendari esterni (le volte non si mandano fuori; quello che arriva da fuori entra come sempre), e la velocita' con anni
/// di volte nell'archivio.
/// </summary>
public class RipetizioniAltriPostiTests
{
    static Simulatore ColTasto()
    {
        var s = new Simulatore();
        s.Cervello.FiltroCerca = "calendario";
        return s;
    }
    static IReadOnlyList<Appuntamento> Righe(Simulatore s) => s.Azioni[^1].Appuntamenti ?? Array.Empty<Appuntamento>();

    /// <summary>Con l'unica riga trovata Ghiotto dice la prossima volta e che si ripete.</summary>
    [Fact]
    public void TastoCalendario_UnaRigaPerLImpegnoCheSiRipete()
    {
        using var s = ColTasto();
        s.Pastiglia();
        s.Scrive("pastiglia");
        Assert.True(s.UltimaRisposta == "Ho trovato un appuntamento: domani alle 8 devi prendere la pastiglia. Si ripete ogni giorno. Ti serve altro?", s.ToString());
    }

    [Fact]
    public void TastoCalendario_ConAltriAppuntamenti_UnaRigaPerSerie()
    {
        using var s = ColTasto();
        s.Ginnastica();
        s.Metti("ginnastica posturale", 3, 17);
        s.Metti("il dentista", 1, 10);
        s.Scrive("ginnastica");
        var righe = Righe(s);
        Assert.Equal(2, righe.Count);
        var serie = Assert.Single(righe, a => a.Serie != null);
        Assert.Equal(Rip.Il(21, 12, 9), serie.Inizio);              // la prossima volta
        Assert.Equal("ogni lunedì", serie.SiRipete);
        var sola = Assert.Single(righe, a => a.Serie == null);
        Assert.Equal("ginnastica posturale", sola.Titolo);
        Assert.Null(sola.SiRipete);
    }

    /// <summary>Una volta spostata "solo questa" e' una riga per conto suo, accanto a quella della ripetizione.</summary>
    [Fact]
    public void TastoCalendario_LaVoltaSpostataEUnaRigaASe()
    {
        using var s = new Simulatore();
        s.Ginnastica();
        s.Voce("sposta la ginnastica di lunedì 28 alle 15");
        s.Risponde("solo questo");
        s.Cervello.FiltroCerca = "calendario";
        s.Scrive("ginnastica");
        var righe = Righe(s).OrderBy(a => a.Inizio).ToList();
        Assert.Equal(new[] { Rip.Il(21, 12, 9), Rip.Il(28, 12, 15) }, righe.Select(a => a.Inizio));
    }

    /// <summary>Cercando un periodo si trova la prima volta di quel periodo (anche lontano: le volte si preparano).</summary>
    [Fact]
    public void TastoCalendario_PerPeriodo()
    {
        using var s = ColTasto();
        s.Ginnastica();
        s.Scrive("ginnastica marzo");
        var riga = Assert.Single(Righe(s));
        Assert.Equal(Rip.Il(1, 3, 9, 0, 2027), riga.Inizio);
    }

    /// <summary>Dopo la ricerca "cancellalo" parla di quella volta, e chiede se solo quella o tutte.</summary>
    [Fact]
    public void TastoCalendario_PoiCancellalo_ChiedeSoloOTutte()
    {
        using var s = ColTasto();
        s.Ginnastica();
        s.Scrive("ginnastica");
        s.Scrive("cancellalo");
        Assert.True(s.UltimaRisposta == "Cancello la ginnastica di lunedì 21 dicembre alle 9? Si ripete ogni lunedì. Solo questo o tutte le volte?", s.ToString());
        s.Scrive("solo questo");
        Assert.DoesNotContain(Rip.Il(21, 12, 9), s.Volte("la ginnastica"));
        Assert.Contains(Rip.Il(28, 12, 9), s.Volte("la ginnastica"));
    }

    /// <summary>Tolta la ripetizione ("tutte le volte" = da quella volta in poi), la ricerca trova solo quello che resta: le
    /// volte gia' passate, come per ogni appuntamento passato, e senza dire che si ripete.</summary>
    [Fact]
    public void TastoCalendario_DopoTutteLeVolte_RestanoSoloLeVoltePassate()
    {
        using var s = new Simulatore();
        s.Ginnastica();                                             // da lunedi' 7: il 7 e il 14 sono passati
        s.Voce("cancella la ginnastica tutte le volte");
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == "Fatto, ho cancellato la ginnastica tutte le volte, da lunedì 21 dicembre in poi. Ti serve altro?", s.ToString());
        s.Cervello.FiltroCerca = "calendario";
        s.Scrive("ginnastica");
        var riga = Assert.Single(Righe(s));
        Assert.Equal(Rip.Il(14, 12, 9), riga.Inizio);
        Assert.Null(riga.SiRipete);
        Assert.True(s.UltimaRisposta == "Ho trovato un appuntamento: ieri alle 9, la ginnastica. Ti serve altro?", s.ToString());
    }

    /// <summary>La ripetizione che doveva ancora cominciare, tolta tutta: la ricerca non trova piu' niente.</summary>
    [Fact]
    public void TastoCalendario_TolteTutteLeVoltePrimaCheCominci_NonSiTrovaPiu()
    {
        using var s = new Simulatore();
        s.Dialogo("voce", "ogni lunedì alle 9 ho la ginnastica", "sì");
        s.Voce("cancella la ginnastica tutte le volte");
        s.Risponde("sì");
        Assert.Empty(s.Arch.SerieVive());
        s.Cervello.FiltroCerca = "calendario";
        s.Scrive("ginnastica");
        Assert.Empty(Righe(s));
        Assert.True(s.UltimaRisposta == "Non ho trovato niente nel calendario.", s.ToString());
    }

    // ------------------------------------------------------------------ i calendari esterni

    /// <summary>Le volte di un impegno che si ripete restano sul PC: ai calendari collegati va solo l'appuntamento da solo
    /// (cosi' non si riempiono di centinaia di eventi uguali). Quello che arriva da fuori entra come sempre.</summary>
    [Fact]
    public async Task CalendariEsterni_LeVolteNonSiMandano_GliImportiFunzionanoComePrima()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ghiotto_ripsync_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var ora = DateTime.Today.AddHours(10);
        var arch = new Archivio(Path.Combine(dir, "dati.db")) { Adesso = () => ora };
        try
        {
            var google = new CalendarioFinto("google", true);
            var ms = new CalendarioFinto("microsoft", false);
            var sync = new Sincronizzatore(arch, new ICalendarioRemoto[] { google, ms }, () => ora);
            arch.CreaSerie(new Serie { Titolo = "la pastiglia", Regola = new Regola(Frequenza.Giorno), Inizio = ora.Date.AddDays(1).AddHours(8) });
            arch.CreaSerie(new Serie { Titolo = "la ginnastica", Regola = new Regola(Frequenza.Settimana, 1, Regola.Maschera(new[] { ora.AddDays(2).DayOfWeek })), Inizio = ora.Date.AddDays(2).AddHours(9) });
            arch.Salva(new Appuntamento { Titolo = "Dentista", Inizio = ora.Date.AddDays(3).AddHours(10) });
            Assert.True(arch.Tra(ora, ora.AddDays(30)).Count(a => a.Serie != null) > 30);

            // va fuori solo il dentista, una volta per calendario
            Assert.Equal(2, await sync.Sincronizza(CancellationToken.None));
            Assert.Equal("Dentista", Assert.Single(google.Vivi).Titolo);
            Assert.Equal("Dentista", Assert.Single(ms.Vivi).Titolo);
            Assert.Equal(0, await sync.Sincronizza(CancellationToken.None));
            Assert.Equal(1, google.Creati);

            // quello che arriva da fuori entra come un appuntamento da solo, e le volte non raddoppiano
            var volte = arch.Tra(ora, ora.AddDays(30)).Count(a => a.Serie != null);
            google.Aggiungi("Cardiologo", ora.Date.AddDays(5).AddHours(11));
            Assert.True(await sync.Sincronizza(CancellationToken.None) >= 1);
            var importato = Assert.Single(arch.Tra(ora, ora.AddDays(30)), a => a.Titolo == "Cardiologo");
            Assert.Equal("google", importato.Fonte);
            Assert.Null(importato.Serie);
            Assert.Equal(volte, arch.Tra(ora, ora.AddDays(30)).Count(a => a.Serie != null));
            Assert.Equal(0, await sync.Sincronizza(CancellationToken.None));

            // cancellare e spostare le volte non manda niente fuori
            var domani = arch.Tra(ora.Date.AddDays(1), ora.Date.AddDays(2)).Single(a => a.Titolo == "la pastiglia");
            domani.Cancellato = true; arch.Salva(domani);
            var serie = arch.SerieVive().Single(x => x.Titolo == "la ginnastica");
            arch.CancellaSerieDa(serie.Id, DateOnly.FromDateTime(ora.Date.AddDays(9)));
            Assert.Equal(0, await sync.Sincronizza(CancellationToken.None));
            Assert.Equal(2, google.Vivi.Count);
            Assert.Equal(0, google.Eliminati);
        }
        finally { arch.Dispose(); try { Directory.Delete(dir, true); } catch { } }
    }

    // ------------------------------------------------------------------ la velocita'

    /// <summary>Con anni di volte nell'archivio (la pastiglia di ogni giorno da due anni, la ginnastica, l'affitto) le risposte
    /// restano svelte: l'elenco della settimana, il prossimo impegno, la ricerca, il promemoria da far bussare.</summary>
    [Fact]
    public void ConAnniDiVolte_LeRisposteRestanoSvelte()
    {
        using var s = new Simulatore();
        s.Serie("la pastiglia", Rip.OgniGiorno, new DateTime(2024, 12, 1, 8, 0, 0));
        s.Serie("la ginnastica", Rip.Ogni(DayOfWeek.Monday, DayOfWeek.Thursday), new DateTime(2024, 12, 2, 9, 0, 0));
        s.Serie("l'affitto", new Regola(Frequenza.Mese, 1, 0, 5), new DateTime(2024, 12, 5, 10, 0, 0));
        for (int i = 1; i <= 20; i++) s.Metti("visita " + i, i * 3, 15);
        var sv = new Sveglia(s.Arch, s.Imp, s.Cervello, () => s.Adesso);

        // una volta a vuoto (il classificatore parte, le volte si preparano), poi si misura il giro migliore di tre
        void Giro()
        {
            s.Scrive("che impegni ho questa settimana");
            Assert.Contains("E poi ogni giorno alle 8 la pastiglia", s.UltimaRisposta);
            s.Scrive("qual è il prossimo appuntamento");
            Assert.StartsWith("Il prossimo è", s.UltimaRisposta);
            s.Scrive("che impegni ho a marzo");
            Assert.Contains("ogni giorno alle 8 la pastiglia", s.UltimaRisposta);
            s.Cervello.FiltroCerca = "calendario";
            s.Scrive("pastiglia");
            s.Cervello.FiltroCerca = "";
            s.Cervello.MattinoChiuso(DateOnly.FromDateTime(s.Adesso));
            sv.Tick();
        }
        Giro();
        var migliore = TimeSpan.MaxValue;
        for (int i = 0; i < 3; i++)
        {
            var t = Stopwatch.StartNew();
            Giro();
            if (t.Elapsed < migliore) migliore = t.Elapsed;
        }
        // cinque cose per giro: ben sotto il secondo l'una anche su una macchina carica
        Assert.True(migliore < TimeSpan.FromSeconds(4), $"un giro di 5 richieste: {migliore.TotalMilliseconds:0} ms");
        // e l'archivio non e' cresciuto senza limite: le volte preparate arrivano poco oltre un anno
        Assert.True(s.Arch.Tutti().Count < 3000, s.Arch.Tutti().Count.ToString());
    }
}
