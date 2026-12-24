using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// "Cancella" senza dire che cosa (deciso dall'utente): Ghiotto non tira piu' a indovinare (proponeva il primo appuntamento del
/// calendario), chiede "Quale?" e aspetta. E' una domanda sua: la risposta si sente anche senza il nome, e vale come detta dopo
/// "cancella". Il nome ("il dentista"), l'ora ("quello delle 10") o il giorno ("quello di domani") portano alla solita conferma
/// ("Cancello ...?"); "niente", "no", "lascia stare", "nessuno" non cancellano niente; senza appuntamenti lo dice e non chiede.
/// Gli appuntamenti delle prove sono messi direttamente nell'archivio (non dettati).
/// </summary>
public class CancellaQualeTests
{
    const string Quale = "Quale?";
    const string QualeDiNuovo = "Non ho capito. Quale?";
    const string Dentista = "Cancello il dentista di domani alle 10?";
    const string Farmacia = "Cancello la farmacia di giovedì 17 dicembre alle 16?";
    const string Notaio = "Cancello il notaio di giovedì 24 dicembre alle 9 e mezza?";
    const string Fatto = "Fatto, l'ho cancellato. Ti serve altro?";
    const string LoLascio = "Va bene, lo lascio. Ti serve altro?";
    const string LiLascio = "Va bene, li lascio tutti. Ti serve altro?";
    const string NonNeHai = "Non hai appuntamenti segnati. Ti serve altro?";
    const string NonTrovo = "Non trovo quell'appuntamento. Me lo ripeti?";
    const string NonCapito = "Scusa, non ho capito. Me lo ripeti?";

    /// <summary>Martedi' 15 dicembre 2026, ore 10. Il dentista domani alle 10, la farmacia giovedi' 17 alle 16, il notaio
    /// giovedi' 24 alle 9 e mezza.</summary>
    static Simulatore ConTre()
    {
        var s = new Simulatore();
        Metti(s, "dentista", 1, 10);
        Metti(s, "farmacia", 2, 16);
        Metti(s, "notaio", 9, 9, 30);
        return s;
    }
    static void Metti(Simulatore s, string titolo, int traGiorni, int ora, int minuti = 0) =>
        s.Arch.Salva(new Appuntamento { Titolo = titolo, Inizio = s.Adesso.Date.AddDays(traGiorni).AddHours(ora).AddMinutes(minuti) });
    static List<string> Rimasti(Simulatore s) => s.Arch.Tutti().Where(a => !a.Cancellato).OrderBy(a => a.Inizio).Select(a => a.Titolo).ToList();

    /// <summary>Detto a voce col nome.</summary>
    static void Voce(Simulatore s, string frase) => s.Dice("Ehi Ghiotto, " + frase, wake: true);
    /// <summary>La risposta a una domanda sua: senza il nome, dopo qualche secondo (come risponde una persona).</summary>
    static void Risponde(Simulatore s, string frase) { s.Passano(3); s.Dice(frase, wake: false); }
    /// <summary>Che la frase voglia dire "cancella" lo dicono le regole, oppure il classificatore vero (se in questa macchina
    /// non c'e', le frasi che capisce solo lui non si possono provare).</summary>
    static bool SiCapisce(Simulatore s, string frase) =>
        Interprete.Capisci(frase, s.Adesso).Tipo == Tipo.CancellaAppuntamento || ClassificatoreVero.Disponibile;
    static string Conferma(string titolo) => titolo switch { "dentista" => Dentista, "farmacia" => Farmacia, "notaio" => Notaio, _ => throw new ArgumentException(titolo) };

    // ------------------------------------------------------------------ il comando senza dire che cosa

    public static IEnumerable<object[]> SenzaDireCosa() => new[]
    {
        "cancella", "cancello", "cancellare", "cancella l'appuntamento", "cancella un appuntamento", "cancella l'impegno", "cancella un impegno",
        "cancella il mio appuntamento", "cancella un mio appuntamento", "cancellalo", "cancellala", "cancellamelo", "cancellami un appuntamento",
        "cancella quello", "cancella quell'appuntamento", "cancella quest'appuntamento", "cancella quell'impegno", "cancella una cosa",
        "cancella qualcosa", "cancella il promemoria", "cancella un promemoria", "cancella per favore", "cancella dal calendario",
        "cancella un appuntamento dal calendario", "cancellane uno", "cancella un altro appuntamento",
        "togli", "toglilo", "togli l'appuntamento", "togli un appuntamento", "togli un impegno", "togli il promemoria",
        "elimina", "eliminalo", "elimina l'appuntamento", "elimina un appuntamento", "elimina un impegno",
        "disdici", "disdicilo", "disdici l'appuntamento", "disdici un appuntamento",
        "annullalo", "annulla l'appuntamento", "annulla un appuntamento", "leva l'appuntamento", "levami un appuntamento",
        "devo cancellare un appuntamento", "devo cancellare un impegno", "vorrei cancellare un appuntamento", "vorrei cancellare un impegno",
        "voglio cancellare un appuntamento", "puoi cancellare un appuntamento?", "mi puoi cancellare un appuntamento?",
        "mi cancelli un appuntamento?", "bisogna cancellare un appuntamento", "c'è da cancellare un appuntamento",
        "c'è un appuntamento da cancellare", "ho un appuntamento da cancellare", "ne devo cancellare uno", "devo cancellarne uno",
        "devo disdire un appuntamento", "sì cancella", "allora cancella", "ok cancella l'appuntamento", "ora cancella", "cancella adesso",
        "cancella pure", "cancella l'appuntamento che ho", "cancella quello lì", "cancella questo qui", "cancella l'altro",
        "cancella quell'altro", "cancella anche l'appuntamento", "togli un impegno dall'agenda", "cancella un appuntamento nel calendario",
        "mi devi cancellare un appuntamento", "dovresti cancellarmi un appuntamento",
    }.Select(f => new object[] { f });

    [Theory]
    [MemberData(nameof(SenzaDireCosa))]
    public void AVoce_SenzaDireCosa_ChiedeQuale_EAspetta(string frase)
    {
        using var s = ConTre();
        if (!SiCapisce(s, frase)) return;
        Voce(s, frase);
        Assert.True(s.UltimaRisposta == Quale, s.ToString());
        Assert.True(s.Cervello.AspettaParole, "deve aspettare la risposta\n" + s);
        Assert.Equal(3, Rimasti(s).Count);
        // e' una domanda sua: la risposta si sente senza il nome
        Risponde(s, "quello del notaio");
        Assert.True(s.UltimaRisposta == Notaio, s.ToString());
        Assert.Equal(3, Rimasti(s).Count);
    }

    [Theory]
    [MemberData(nameof(SenzaDireCosa))]
    public void Scritto_SenzaDireCosa_ChiedeQuale_EAspetta(string frase)
    {
        using var s = ConTre();
        if (!SiCapisce(s, frase)) return;
        s.Scrive(frase);
        Assert.True(s.UltimaRisposta == Quale, s.ToString());
        Assert.True(s.Cervello.AspettaParole, "deve aspettare la risposta\n" + s);
        Assert.Equal(3, Rimasti(s).Count);
        s.Scrive("la farmacia");
        Assert.True(s.UltimaRisposta == Farmacia, s.ToString());
        Assert.Equal(3, Rimasti(s).Count);
    }

    /// <summary>Anche con un appuntamento solo non lo propone da se': chiede.</summary>
    [Theory]
    [InlineData("cancella")]
    [InlineData("cancella l'appuntamento")]
    [InlineData("cancellalo")]
    [InlineData("togli")]
    [InlineData("elimina")]
    public void ConUnSoloAppuntamento_ChiedeLoStesso(string frase)
    {
        using var s = new Simulatore();
        Metti(s, "dentista", 1, 10);
        Voce(s, frase);
        Assert.True(s.UltimaRisposta == Quale, s.ToString());
        Risponde(s, "il dentista");
        Assert.True(s.UltimaRisposta == Dentista, s.ToString());
        Risponde(s, "sì");
        Assert.True(s.UltimaRisposta == Fatto, s.ToString());
        Assert.Empty(Rimasti(s));
    }

    // ------------------------------------------------------------------ la risposta: il nome, l'ora, il giorno

    public static IEnumerable<object[]> Risposte() => new (string risposta, string titolo)[]
    {
        // il nome
        ("il dentista", "dentista"), ("dentista", "dentista"), ("quello del dentista", "dentista"), ("quello dal dentista", "dentista"),
        ("l'appuntamento dal dentista", "dentista"), ("l'appuntamento del dentista", "dentista"), ("sì il dentista", "dentista"),
        ("allora il dentista", "dentista"), ("cancella il dentista", "dentista"), ("il dentista di domani", "dentista"),
        ("il dentista domani alle 10", "dentista"),
        ("la farmacia", "farmacia"), ("quello in farmacia", "farmacia"), ("la farmacia di giovedì", "farmacia"),
        ("il notaio", "notaio"), ("quello dal notaio", "notaio"), ("quello col notaio", "notaio"),
        // l'ora (anche detta in lettere, come la scrive chi ascolta)
        ("quello delle 10", "dentista"), ("alle 10", "dentista"), ("le 10", "dentista"), ("quello delle dieci", "dentista"),
        ("quello delle 16", "farmacia"), ("alle 16", "farmacia"), ("quello delle sedici", "farmacia"), ("quello delle quattro", "farmacia"),
        ("quello delle 9 e mezza", "notaio"), ("quello delle 9:30", "notaio"), ("quello delle nove e mezza", "notaio"),
        // il giorno
        ("quello di domani", "dentista"), ("domani", "dentista"), ("l'appuntamento di domani", "dentista"), ("quello che ho domani", "dentista"),
        ("quello di domani alle 10", "dentista"), ("domani alle 10", "dentista"),
        ("quello di dopodomani", "farmacia"), ("dopodomani", "farmacia"), ("quello di giovedì", "farmacia"), ("giovedì", "farmacia"),
        ("quello di giovedì 24", "notaio"), ("quello del 24", "notaio"), ("l'appuntamento del 24", "notaio"), ("il 24", "notaio"),
        ("quello della vigilia", "notaio"),
    }.Select(x => new object[] { x.risposta, x.titolo });

    [Theory]
    [MemberData(nameof(Risposte))]
    public void AVoce_LaRispostaSenzaNome_PortaAllaConferma_EIlSiCancella(string risposta, string titolo)
    {
        using var s = ConTre();
        Voce(s, "cancella");
        Assert.True(s.UltimaRisposta == Quale, s.ToString());
        Risponde(s, risposta);
        Assert.True(s.UltimaRisposta == Conferma(titolo), s.ToString());
        Assert.Equal(3, Rimasti(s).Count);            // finche' non dice di si' non cancella niente
        Risponde(s, "sì");
        Assert.True(s.UltimaRisposta == Fatto, s.ToString());
        Assert.Equal(2, Rimasti(s).Count);
        Assert.DoesNotContain(titolo, Rimasti(s));
    }

    [Theory]
    [MemberData(nameof(Risposte))]
    public void Scritto_LaRisposta_PortaAllaConferma_EIlSiCancella(string risposta, string titolo)
    {
        using var s = ConTre();
        s.Scrive("cancella l'appuntamento");
        Assert.True(s.UltimaRisposta == Quale, s.ToString());
        s.Scrive(risposta);
        Assert.True(s.UltimaRisposta == Conferma(titolo), s.ToString());
        Assert.Equal(3, Rimasti(s).Count);
        s.Scrive("sì");
        Assert.True(s.UltimaRisposta == Fatto, s.ToString());
        Assert.Equal(2, Rimasti(s).Count);
        Assert.DoesNotContain(titolo, Rimasti(s));
    }

    /// <summary>La risposta detta col nome ("Ehi Ghiotto, il dentista") vale lo stesso.</summary>
    [Theory]
    [InlineData("il dentista", "dentista")]
    [InlineData("quello del dentista", "dentista")]
    [InlineData("quello delle 16", "farmacia")]
    [InlineData("quello delle dieci", "dentista")]
    [InlineData("quello di domani", "dentista")]
    [InlineData("quello che ho domani", "dentista")]
    [InlineData("dopodomani", "farmacia")]
    [InlineData("l'appuntamento del 24", "notaio")]
    [InlineData("il notaio", "notaio")]
    [InlineData("cancella il notaio", "notaio")]
    public void AVoce_LaRispostaColNome_ValeLoStesso(string risposta, string titolo)
    {
        using var s = ConTre();
        Voce(s, "cancellalo");
        Assert.True(s.UltimaRisposta == Quale, s.ToString());
        s.Passano(3); Voce(s, risposta);
        Assert.True(s.UltimaRisposta == Conferma(titolo), s.ToString());
        Risponde(s, "sì");
        Assert.True(s.UltimaRisposta == Fatto, s.ToString());
        Assert.DoesNotContain(titolo, Rimasti(s));
    }

    /// <summary>Alla conferma si puo' ancora dire di no: resta tutto com'e'.</summary>
    [Theory]
    [InlineData("il dentista")]
    [InlineData("quello delle 10")]
    [InlineData("quello di domani")]
    public void DopoLaRisposta_IlNoAllaConferma_NonCancella(string risposta)
    {
        using var s = ConTre();
        Voce(s, "cancella");
        Risponde(s, risposta);
        Assert.True(s.UltimaRisposta == Dentista, s.ToString());
        Risponde(s, "no");
        Assert.True(s.UltimaRisposta == LoLascio, s.ToString());
        Assert.Equal(3, Rimasti(s).Count);
    }

    /// <summary>Il giorno detto ne ha due: li elenca e chiede quale dei due (come per "cancella l'appuntamento di domani").</summary>
    [Theory]
    [InlineData("quello di domani")]
    [InlineData("domani")]
    [InlineData("l'appuntamento di domani")]
    public void IlGiornoNeHaDue_ChiedeQualeDeiDue(string risposta)
    {
        using var s = new Simulatore();
        Metti(s, "dentista", 1, 10); Metti(s, "farmacia", 1, 16);
        Voce(s, "cancella");
        Assert.True(s.UltimaRisposta == Quale, s.ToString());
        Risponde(s, risposta);
        Assert.True(s.UltimaRisposta == "Domani hai 2 impegni: alle 10 dal dentista e alle 16 in farmacia. Quale cancello? Dimmi l'ora o il nome.", s.ToString());
        Risponde(s, "quello delle 16");
        Assert.True(s.UltimaRisposta == "Cancello la farmacia di domani alle 16?", s.ToString());
        Risponde(s, "sì");
        Assert.Equal(new[] { "dentista" }, Rimasti(s));
    }

    [Theory]
    [InlineData("quello di sabato", "Sabato 19 dicembre non hai impegni da cancellare. Ti serve altro?")]
    [InlineData("quello di venerdì", "Venerdì 18 dicembre non hai impegni da cancellare. Ti serve altro?")]
    public void IlGiornoNonNeHa_LoDice(string risposta, string atteso)
    {
        using var s = ConTre();
        Voce(s, "cancella");
        Risponde(s, risposta);
        Assert.True(s.UltimaRisposta == atteso, s.ToString());
        Assert.Equal(3, Rimasti(s).Count);
    }

    [Fact]
    public void DueNomiNellaRisposta_LiChiedeTuttiEDue()
    {
        using var s = ConTre();
        Voce(s, "cancella");
        Risponde(s, "il dentista e la farmacia");
        Assert.True(s.UltimaRisposta == "Cancello il dentista di domani alle 10 e la farmacia di giovedì 17 dicembre alle 16?", s.ToString());
        Risponde(s, "sì");
        Assert.Equal(new[] { "notaio" }, Rimasti(s));
    }

    /// <summary>"tutti": come "cancella tutto", si chiede di quale giorno (quella decisione non cambia).</summary>
    [Theory]
    [InlineData("tutti")]
    [InlineData("tutti quanti")]
    public void Tutti_ChiedeIlGiorno(string risposta)
    {
        using var s = ConTre();
        Voce(s, "cancella");
        Risponde(s, risposta);
        Assert.True(s.UltimaRisposta == "Di quale giorno cancello gli impegni?", s.ToString());
        Assert.Equal(3, Rimasti(s).Count);
    }

    // ------------------------------------------------------------------ "niente", "no", "lascia stare", "nessuno"

    public static IEnumerable<object[]> Rinunce() => new[]
    {
        "niente", "no", "lascia stare", "nessuno", "no grazie", "nulla", "lascia perdere", "ho sbagliato", "annulla", "basta", "non importa",
        "niente lascia stare", "nessuno grazie", "non cancellare niente", "non cancellare", "no no", "no niente", "no lascia stare",
        "non voglio", "meglio di no", "ho cambiato idea", "ci ho ripensato", "fa niente", "no, nessuno", "niente grazie",
    }.Select(f => new object[] { f });

    [Theory]
    [MemberData(nameof(Rinunce))]
    public void AVoce_Niente_NonSeNeCancellaNessuno(string risposta)
    {
        using var s = ConTre();
        Voce(s, "cancella");
        Assert.True(s.UltimaRisposta == Quale, s.ToString());
        Risponde(s, risposta);
        Assert.True(s.UltimaRisposta == LiLascio, s.ToString());
        Assert.Equal(3, Rimasti(s).Count);
        // la domanda e' chiusa: un nome detto dopo non fa piu' cancellare niente
        Assert.False(s.Cervello.AspettaParole, s.ToString());
        Risponde(s, "il dentista");
        Assert.DoesNotContain("Cancello", s.UltimaRisposta);
        Assert.Equal(3, Rimasti(s).Count);
    }

    [Theory]
    [MemberData(nameof(Rinunce))]
    public void Scritto_Niente_NonSeNeCancellaNessuno(string risposta)
    {
        using var s = ConTre();
        s.Scrive("cancella");
        Assert.True(s.UltimaRisposta == Quale, s.ToString());
        s.Scrive(risposta);
        Assert.True(s.UltimaRisposta == LiLascio, s.ToString());
        Assert.False(s.Cervello.AspettaParole, s.ToString());
        Assert.Equal(3, Rimasti(s).Count);
    }

    /// <summary>Con un appuntamento solo la frase di sempre e' al singolare.</summary>
    [Theory]
    [InlineData("niente")]
    [InlineData("no")]
    [InlineData("lascia stare")]
    [InlineData("nessuno")]
    [InlineData("no grazie")]
    [InlineData("ho sbagliato")]
    public void ConUnSoloAppuntamento_Niente_LoLascia(string risposta)
    {
        using var s = new Simulatore();
        Metti(s, "dentista", 1, 10);
        Voce(s, "cancella");
        Assert.True(s.UltimaRisposta == Quale, s.ToString());
        Risponde(s, risposta);
        Assert.True(s.UltimaRisposta == LoLascio, s.ToString());
        Assert.Single(Rimasti(s));
    }

    // ------------------------------------------------------------------ nessun appuntamento: lo dice, senza domanda

    [Theory]
    [InlineData("cancella")]
    [InlineData("cancella l'appuntamento")]
    [InlineData("cancella un appuntamento")]
    [InlineData("cancellalo")]
    [InlineData("togli")]
    [InlineData("elimina")]
    [InlineData("disdici l'appuntamento")]
    public void CalendarioVuoto_LoDice_ENonChiedeNiente(string frase)
    {
        using var s = new Simulatore();
        Voce(s, frase);
        Assert.True(s.UltimaRisposta == NonNeHai, s.ToString());
        Assert.False(s.Cervello.AspettaParole, s.ToString());

        using var scritto = new Simulatore();
        scritto.Scrive(frase);
        Assert.True(scritto.UltimaRisposta == NonNeHai, scritto.ToString());
        Assert.False(scritto.Cervello.AspettaParole, scritto.ToString());
    }

    /// <summary>Solo appuntamenti gia' passati (stamattina, ieri): da cancellare non c'e' niente.</summary>
    [Theory]
    [InlineData(-3)]
    [InlineData(-26)]
    public void SoloAppuntamentiPassati_LoDice_ENonChiedeNiente(int oreFa)
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "prelievo", Inizio = s.Adesso.AddHours(oreFa) });
        Voce(s, "cancella");
        Assert.True(s.UltimaRisposta == NonNeHai, s.ToString());
        Assert.False(s.Cervello.AspettaParole, s.ToString());
        Assert.Single(Rimasti(s));
    }

    // ------------------------------------------------------------------ risposte che non dicono quale

    /// <summary>Un si' da solo non dice quale: richiede (come le altre domande: "Non ho capito. Di mattina o di sera?").</summary>
    [Theory]
    [InlineData("sì")]
    [InlineData("ok")]
    [InlineData("va bene")]
    [InlineData("certo")]
    public void UnSiDaSolo_RichiedeQuale(string si)
    {
        using var s = ConTre();
        Voce(s, "cancella");
        Risponde(s, si);
        Assert.True(s.UltimaRisposta == QualeDiNuovo, s.ToString());
        Assert.Equal(3, Rimasti(s).Count);
        Risponde(s, "il notaio");
        Assert.True(s.UltimaRisposta == Notaio, s.ToString());

        using var scritto = ConTre();
        scritto.Scrive("cancella");
        scritto.Scrive(si);
        Assert.True(scritto.UltimaRisposta == QualeDiNuovo, scritto.ToString());
        Assert.Equal(3, Rimasti(scritto).Count);
        scritto.Scrive("il notaio");
        Assert.True(scritto.UltimaRisposta == Notaio, scritto.ToString());
    }

    /// <summary>Di nuovo niente che dica quale ("quello", "l'appuntamento", il comando ridetto): richiede.</summary>
    [Theory]
    [InlineData("quello")]
    [InlineData("l'appuntamento")]
    [InlineData("un appuntamento")]
    [InlineData("quell'appuntamento")]
    [InlineData("quello in agenda")]
    [InlineData("cancella")]
    [InlineData("cancellalo")]
    [InlineData("toglilo")]
    public void AncoraSenzaDireQuale_Richiede(string risposta)
    {
        using var s = ConTre();
        Voce(s, "cancella");
        Risponde(s, risposta);
        Assert.True(s.UltimaRisposta == QualeDiNuovo, s.ToString());
        Assert.Equal(3, Rimasti(s).Count);
        Risponde(s, "quello delle 16");
        Assert.True(s.UltimaRisposta == Farmacia, s.ToString());

        using var scritto = ConTre();
        scritto.Scrive("cancella");
        scritto.Scrive(risposta);
        Assert.True(scritto.UltimaRisposta == QualeDiNuovo, scritto.ToString());
        Assert.Equal(3, Rimasti(scritto).Count);
    }

    /// <summary>La domanda si ripete due volte al massimo, poi lascia perdere (e non cancella niente).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RichiedeAlMassimoDueVolte(bool aVoce)
    {
        using var s = ConTre();
        void Dice(string f) { if (aVoce) Risponde(s, f); else s.Scrive(f); }
        if (aVoce) Voce(s, "cancella"); else s.Scrive("cancella");
        Dice("sì");
        Assert.True(s.UltimaRisposta == QualeDiNuovo, s.ToString());
        Dice("sì");
        Assert.True(s.UltimaRisposta == QualeDiNuovo, s.ToString());
        Dice("sì");
        Assert.DoesNotContain("Quale", s.UltimaRisposta);
        Assert.False(s.Cervello.AspettaParole, s.ToString());
        Assert.Equal(3, Rimasti(s).Count);
    }

    /// <summary>Un nome che nel calendario non c'e' (scritto, o detto col nome): lo dice, e il nome ridetto vale ancora come risposta.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NomeCheNonCe_LoDice_EIlNomeGiustoValeAncora(bool aVoceColNome)
    {
        using var s = ConTre();
        void Dice(string f) { if (aVoceColNome) { s.Passano(3); Voce(s, f); } else s.Scrive(f); }
        Dice("cancella");
        Assert.True(s.UltimaRisposta == Quale, s.ToString());
        Dice("il barbiere");
        Assert.True(s.UltimaRisposta == NonTrovo, s.ToString());
        Assert.True(s.Cervello.AspettaParole, s.ToString());
        Dice("il dentista");
        Assert.True(s.UltimaRisposta == Dentista, s.ToString());
        Dice("sì");
        Assert.True(s.UltimaRisposta == Fatto, s.ToString());
        Assert.Equal(new[] { "farmacia", "notaio" }, Rimasti(s));
    }

    /// <summary>Senza il nome, un nome che non c'e' (o la TV): chiede di ripetere come per ogni risposta non capita, e la domanda resta.</summary>
    [Theory]
    [InlineData("il barbiere")]
    [InlineData("restate con noi")]
    [InlineData("boh")]
    public void SenzaNome_UnaRispostaCheNonSiCapisce_LaDomandaResta(string risposta)
    {
        using var s = ConTre();
        Voce(s, "cancella");
        Risponde(s, risposta);
        Assert.True(s.UltimaRisposta == NonCapito, s.ToString());
        Assert.True(s.Cervello.AspettaParole, s.ToString());
        Risponde(s, "il dentista");
        Assert.True(s.UltimaRisposta == Dentista, s.ToString());
        Assert.Equal(3, Rimasti(s).Count);
    }

    /// <summary>Appena fatta la domanda (o con la TV accesa), una frase senza nome che non si capisce non lo fa parlare.</summary>
    [Theory]
    [InlineData("restate con noi")]
    [InlineData("il barbiere")]
    [InlineData("no, non credo proprio")]
    [InlineData("sì certo come no")]
    public void SenzaNome_SubitoDopoLaDomanda_UnaFraseCheNonSiCapisce_RestaZitto(string frase)
    {
        using var s = ConTre();
        Voce(s, "cancella");
        int detto = s.Detto.Count;
        s.Dice(frase, wake: false);
        Assert.True(s.Detto.Count == detto, s.ToString());
        Assert.True(s.Cervello.AspettaParole, s.ToString());
        Risponde(s, "il dentista");
        Assert.True(s.UltimaRisposta == Dentista, s.ToString());
    }

    /// <summary>La sua voce risentita ("quale") non e' la risposta.</summary>
    [Theory]
    [InlineData("quale")]
    [InlineData("Quale?")]
    public void LaSuaVoceRisentita_NonELaRisposta(string eco)
    {
        using var s = ConTre();
        Voce(s, "cancella");
        int detto = s.Detto.Count;
        s.Eco(eco);
        Assert.True(s.Detto.Count == detto, s.ToString());
        Assert.True(s.Cervello.AspettaParole, s.ToString());
        Risponde(s, "il dentista");
        Assert.True(s.UltimaRisposta == Dentista, s.ToString());
    }

    // ------------------------------------------------------------------ un'altra richiesta al posto della risposta

    [Fact]
    public void UnAltraRichiesta_SiFa_ELaDomandaSiChiude()
    {
        using var s = ConTre();
        Voce(s, "cancella");
        Risponde(s, "che ore sono");
        Assert.StartsWith("Sono le 10", s.UltimaRisposta);
        Assert.False(s.Cervello.AspettaParole, s.ToString());
        Risponde(s, "il dentista");
        Assert.DoesNotContain("Cancello", s.UltimaRisposta);
        Assert.Equal(3, Rimasti(s).Count);
    }

    [Fact]
    public void GliImpegniDiUnGiorno_ChiestiPerIntero_NonSonoLaRisposta()
    {
        using var s = ConTre();
        Voce(s, "cancella");
        Risponde(s, "che impegni ho domani");
        Assert.True(s.UltimaRisposta == "Domani hai un impegno: alle 10 dal dentista. Ti serve altro?", s.ToString());
        Assert.Equal(3, Rimasti(s).Count);
    }

    [Fact]
    public void UnAppuntamentoNuovoDettato_NonELaRisposta()
    {
        using var s = ConTre();
        Voce(s, "cancella");
        Risponde(s, "segna il barbiere domani alle 9");
        Assert.True(s.UltimaRisposta == "Domani alle 9 devi andare dal barbiere: giusto?", s.ToString());
        Assert.Equal(3, Rimasti(s).Count);
    }

    [Fact]
    public void Grazie_NonELaRisposta()
    {
        using var s = ConTre();
        Voce(s, "cancella");
        Risponde(s, "grazie");
        Assert.True(s.UltimaRisposta == "Prego! Ti serve altro?", s.ToString());
        Assert.Equal(3, Rimasti(s).Count);
    }

    // ------------------------------------------------------------------ quello che resta com'era

    /// <summary>Se dice quale (il nome, l'ora, il giorno) non c'e' niente da chiedere: subito la conferma di sempre.</summary>
    [Theory]
    [InlineData("cancella il dentista", "dentista")]
    [InlineData("cancella l'appuntamento dal dentista", "dentista")]
    [InlineData("cancella l'appuntamento di domani", "dentista")]
    [InlineData("cancella quello di domani", "dentista")]
    [InlineData("cancella quello delle 10", "dentista")]
    [InlineData("cancella quello delle dieci", "dentista")]
    [InlineData("cancella l'appuntamento delle dieci", "dentista")]
    [InlineData("togli la farmacia", "farmacia")]
    [InlineData("elimina la farmacia", "farmacia")]
    [InlineData("cancella quello delle 16", "farmacia")]
    [InlineData("cancella l'appuntamento di giovedì", "farmacia")]
    [InlineData("disdici il notaio", "notaio")]
    [InlineData("cancella il notaio", "notaio")]
    [InlineData("cancella quello delle nove e mezza", "notaio")]
    [InlineData("cancella l'appuntamento del 24", "notaio")]
    [InlineData("cancella l'appuntamento del ventiquattro", "notaio")]
    [InlineData("cancella l'appuntamento il 24", "notaio")]
    // le parole di contorno ("che ho", "anche", "dall'agenda", "mi devi") non nascondono il nome, l'ora o il giorno
    [InlineData("cancella l'appuntamento che ho domani", "dentista")]
    [InlineData("cancella l'appuntamento che ho dal dentista", "dentista")]
    [InlineData("cancella il dentista dall'agenda", "dentista")]
    [InlineData("mi devi cancellare il dentista", "dentista")]
    [InlineData("cancella anche la farmacia", "farmacia")]
    [InlineData("cancella quello che ho giovedì 24", "notaio")]
    [InlineData("cancella dall'agenda il notaio", "notaio")]
    public void SeDiceQuale_NonChiede(string frase, string titolo)
    {
        using var s = ConTre();
        if (!SiCapisce(s, frase)) return;
        Voce(s, frase);
        Assert.True(s.UltimaRisposta == Conferma(titolo), s.ToString());

        using var scritto = ConTre();
        scritto.Scrive(frase);
        Assert.True(scritto.UltimaRisposta == Conferma(titolo), scritto.ToString());
    }

    /// <summary>Dopo un elenco appena letto "cancellali" chiede solo "Li cancello tutti?".</summary>
    [Theory]
    [InlineData("cancellali")]
    [InlineData("cancellali tutti")]
    [InlineData("eliminali")]
    public void DopoUnElenco_Cancellali_ChiedeSoloSeTutti(string frase)
    {
        using var s = new Simulatore();
        Metti(s, "dentista", 1, 10); Metti(s, "farmacia", 1, 16);
        Voce(s, "che impegni ho domani");
        Assert.Contains("farmacia", s.UltimaRisposta);
        Risponde(s, frase);
        Assert.True(s.UltimaRisposta == "Li cancello tutti?", s.ToString());
    }

    /// <summary>"cancella tutto" chiede ancora di quale giorno.</summary>
    [Theory]
    [InlineData("cancella tutto")]
    [InlineData("cancella tutti gli appuntamenti")]
    [InlineData("cancella gli appuntamenti")]
    public void CancellaTutto_ChiedeIlGiorno(string frase)
    {
        using var s = ConTre();
        Voce(s, frase);
        Assert.True(s.UltimaRisposta == "Di quale giorno cancello gli impegni?", s.ToString());
        Assert.Equal(3, Rimasti(s).Count);
    }

    /// <summary>"cancellalo" subito dopo aver parlato di UN appuntamento e' ancora proprio quello.</summary>
    [Theory]
    [InlineData("cancellalo")]
    [InlineData("toglilo")]
    [InlineData("eliminalo")]
    public void Cancellalo_DopoAverneParlato_EProprioQuello(string frase)
    {
        using var s = ConTre();
        Voce(s, "quando ho il dentista?");
        Assert.Contains("dentista", s.UltimaRisposta);
        Risponde(s, frase);
        Assert.True(s.UltimaRisposta == Dentista, s.ToString());
        Risponde(s, "sì");
        Assert.Equal(new[] { "farmacia", "notaio" }, Rimasti(s));
    }

    [Fact]
    public void Cancellalo_DopoAverloSegnato_EProprioQuello()
    {
        using var s = ConTre();
        s.Segna("Ehi Ghiotto, segna il barbiere domani alle 9", wake: true);
        Assert.Equal(4, Rimasti(s).Count);
        Risponde(s, "cancellalo");
        Assert.True(s.UltimaRisposta == "Cancello il barbiere di domani alle 9?", s.ToString());
        Risponde(s, "sì");
        Assert.Equal(new[] { "dentista", "farmacia", "notaio" }, Rimasti(s));
    }

    // ------------------------------------------------------------------ il comando giusto seguito da un'altra parola

    /// <summary>"cancella l'appuntamento del 24": il comando c'e' gia', parola per parola; la correzione "a suono" non deve
    /// mangiarsi la parola dopo (senza "del" il 24 non era piu' un giorno e si proponeva un altro appuntamento).</summary>
    [Theory]
    [InlineData("cancella l'appuntamento del 24")]
    [InlineData("cancella l'appuntamento del 3")]
    [InlineData("cancella l'appuntamento di domani")]
    [InlineData("cancella l'appuntamento di domani alle 12")]
    [InlineData("cancella l'appuntamento con l'avvocato")]
    [InlineData("cancella l'appuntamento dal dentista")]
    [InlineData("cancella gli appuntamenti del 24")]
    [InlineData("cancella gli appuntamenti di domani")]
    [InlineData("cancella gli impegni di domani")]
    [InlineData("cancellali tutti e due")]
    [InlineData("sposta l'appuntamento di domani a sabato")]
    [InlineData("che impegni ho a gennaio")]
    [InlineData("che ore sono e che impegni ho oggi")]
    [InlineData("apri il calendario di gennaio")]
    [InlineData("mostrami il calendario di gennaio")]
    [InlineData("cerca nella posta la bolletta")]
    [InlineData("cerca nella mail il referto")]
    [InlineData("mostrami le mail di un amico")]
    public void ComandoGiusto_PiuUnaParola_NonSiTocca(string frase) =>
        Assert.Equal(Testo.Normalizza(frase), Testo.Normalizza(Correzioni.Applica(frase)));

    /// <summary>...e il giorno detto dopo il comando arriva dove deve.</summary>
    [Theory]
    [InlineData("cancella gli appuntamenti del 24", "Cancello il notaio di giovedì 24 dicembre alle 9 e mezza?")]
    [InlineData("che appuntamenti ho il 24", "Giovedì 24 dicembre hai un impegno: alle 9 e mezza dal notaio. Ti serve altro?")]
    [InlineData("che appuntamenti ho il 17", "Giovedì 17 dicembre hai un impegno: alle 16 in farmacia. Ti serve altro?")]
    public void IlGiornoDopoIlComando_NonSiPerde(string frase, string atteso)
    {
        using var s = ConTre();
        Voce(s, frase);
        Assert.True(s.UltimaRisposta == atteso, s.ToString());

        using var scritto = ConTre();
        scritto.Scrive(frase);
        Assert.True(scritto.UltimaRisposta == atteso, scritto.ToString());
    }
}
