using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// Decisione 11 - il promemoria che bussa con la TV accesa. SENTITA senza il nome lo ferma solo una frase chiara: un si'
/// ("sì", "sì sì", "sì grazie"), "ho capito" / "capito", "ho fatto" / "fatto" e (PROM-1, deciso dall'utente) le frasi che
/// parlano della cosa: "ci vado", "adesso ci vado", "l'ho già presa", "l'ho presa", "già fatto", "lo so", "me lo ricordo" e le
/// loro varianti. Le parole generiche ("va bene", "ok", "a posto", "grazie", "certo", "perfetto", "bravo"...) si sentono di
/// continuo alla TV: senza il nome fa finta di niente e continua a bussare.
/// Col nome ("Ghiotto va bene") e scritte nella barra valgono tutte come prima. Rimandare ("ricordamelo tra dieci minuti"),
/// "non ci vado" e le altre richieste sul promemoria restano com'erano.
/// </summary>
public class AscoltoPromemoriaTests
{
    const string Bravo = "Bravo! Allora a dopo!";

    /// <summary>Il promemoria del dentista (tra mezz'ora) sta bussando: ha detto il testo e aspetta il prossimo "toc toc".</summary>
    static Simulatore Bussa(string titolo = "dentista")
    {
        var s = new Simulatore();
        s.Attesa = t => t >= TimeSpan.FromSeconds(8) ? new TaskCompletionSource().Task : Task.CompletedTask;
        Parte(s, titolo);
        return s;
    }
    static void Parte(Simulatore s, string titolo = "dentista")
    {
        var a = new Appuntamento { Titolo = titolo, Inizio = s.Adesso.AddMinutes(30), Avvisato = true };
        s.Arch.Salva(a);
        _ = s.Conv.Promemoria(new EventoPromemoria(a, s.Cervello.TestoPromemoria(a, s.Adesso), false));
    }

    static void Fermato(Simulatore s, string frase) =>
        Assert.True(!s.Conv.PromemoriaInCorso && s.Arch.Tutti().Single().Confermato && s.UltimaRisposta == Bravo,
            $"\"{frase}\" doveva fermare il promemoria\n{s}");

    static void VaAvanti(Simulatore s, string frase, int dettoPrima)
    {
        Assert.True(s.Conv.PromemoriaInCorso && !s.Arch.Tutti().Single().Confermato, $"\"{frase}\" ha fermato il promemoria\n{s}");
        Assert.True(s.Detto.Count == dettoPrima, $"\"{frase}\" lo ha fatto parlare\n{s}");
    }

    // ------------------------------------------------------------ le frasi chiare
    public static IEnumerable<object[]> Chiare() => new[]
    {
        // un si'
        "sì", "Sì.", "sì sì", "sì grazie", "sì va bene", "sì certo", "sì, certo", "sì ok", "ok sì", "eh sì", "ah sì", "allora sì",
        "sì ci vado", "sì, va bene, grazie",
        // ho capito
        "ho capito", "Ho capito!", "capito", "capito capito", "ho capito, ho capito", "ok ho capito", "va bene ho capito",
        "ho capito grazie", "ho capito, grazie Ghiotto", "ho capito tutto", "sì ho capito", "sì sì ho capito",
        // ho fatto
        "ho fatto", "fatto", "già fatto", "l'ho fatto", "l'ho già fatto", "ho fatto tutto", "fatto, grazie", "sì l'ho fatto",
    }.Select(f => new object[] { f });

    [Theory]
    [MemberData(nameof(Chiare))]
    public void FraseChiara_SenzaIlNome_LoFerma(string frase)
    {
        using var s = Bussa();
        s.Dice(frase, wake: false);
        Fermato(s, frase);
    }

    [Theory]
    [MemberData(nameof(Chiare))]
    public void FraseChiara_ColNome_LoFerma(string frase)
    {
        using var s = Bussa();
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Fermato(s, frase);
    }

    [Theory]
    [MemberData(nameof(Chiare))]
    public void FraseChiara_Scritta_LoFerma(string frase)
    {
        using var s = Bussa();
        s.Scrive(frase);
        Fermato(s, frase);
    }

    // ------------------------------------------------------------ PROM-1: le frasi che parlano della cosa
    /// <summary>Dicono che ci va, che l'ha fatta (o la fa), che lo sa: lo fermano anche sentite senza il nome.</summary>
    public static IEnumerable<object[]> DellaCosa() => new[]
    {
        // ci va
        "ci vado", "adesso ci vado", "ci vado adesso", "ci vado subito", "ora ci vado", "sì ci vado", "ok ci vado", "va bene, ci vado",
        "allora ci vado", "vado", "adesso vado", "vado subito", "sto andando", "ci sto andando", "sto già andando", "stavo andando",
        "sto per andare", "sto per uscire", "esco", "adesso esco", "sto uscendo", "parto", "sto partendo", "sono pronto", "sono pronta",
        "sono quasi pronto", "mi preparo", "mi sto preparando", "tra poco ci vado", "ci vado tra poco", "tra poco esco",
        "ci sono già andato", "ci sono andata", "ci sono già stato", "sono già uscito", "ci vado, grazie", "ci vado subito, grazie",
        // l'ha fatta, o la fa
        "l'ho già presa", "l'ho presa", "l'ho appena presa", "le ho prese", "le ho già prese", "ho già preso", "già presa", "già prese",
        "presa", "l'ho presa prima", "l'ho presa stamattina", "l'ho già presa, grazie", "già fatto", "già fatta", "l'ho già fatto",
        "l'ho fatta", "ho già pagato", "l'ho pagata", "l'ho già chiamato", "l'ho chiamato", "ho già telefonato", "l'ho già comprato",
        "l'ho spenta", "la prendo", "la prendo subito", "adesso la prendo", "la sto prendendo", "lo faccio", "lo faccio subito",
        "adesso lo faccio", "lo sto facendo", "lo chiamo subito", "ci penso io",
        // lo sa
        "lo so", "lo so già", "già lo so", "lo sapevo", "sì lo so", "lo so, lo so", "va bene lo so", "me lo ricordo", "me lo ricordavo",
        "me ne ricordo", "mi ricordo", "sì sì mi ricordo", "ce l'ho in mente", "l'avevo in mente",
        // se n'era dimenticato
        "me n'ero dimenticato", "me ne ero dimenticata", "me l'ero scordato", "me ne stavo dimenticando", "non me lo ricordavo",
        "meno male che me l'hai detto", "meno male che me l'hai ricordato", "grazie per avermelo ricordato", "grazie che me l'hai detto",
        "hai fatto bene a ricordarmelo",
    }.Select(f => new object[] { f });

    [Theory]
    [MemberData(nameof(DellaCosa))]
    public void FraseSullaCosa_SenzaIlNome_LoFerma(string frase)
    {
        using var s = Bussa();
        s.Dice(frase, wake: false);
        Fermato(s, frase);
    }

    [Theory]
    [MemberData(nameof(DellaCosa))]
    public void FraseSullaCosa_ColNome_LoFerma(string frase)
    {
        using var s = Bussa();
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Fermato(s, frase);
    }

    [Theory]
    [MemberData(nameof(DellaCosa))]
    public void FraseSullaCosa_Scritta_LoFerma(string frase)
    {
        using var s = Bussa();
        s.Scrive(frase);
        Fermato(s, frase);
    }

    /// <summary>La cosa del promemoria detta per nome: tolte le parole del titolo resta una frase che dice di farla.</summary>
    [Theory]
    [InlineData("prendere la pastiglia", "ho già preso la pastiglia")]
    [InlineData("prendere la pastiglia", "ho preso la pastiglia")]
    [InlineData("prendere la pastiglia", "la pastiglia l'ho già presa")]
    [InlineData("prendere la pastiglia", "l'ho già presa la pastiglia")]
    [InlineData("prendere la pastiglia", "vado a prendere la pastiglia")]
    [InlineData("prendere la pastiglia", "adesso prendo la pastiglia")]
    [InlineData("dentista", "sto andando dal dentista")]
    [InlineData("dentista", "vado dal dentista")]
    [InlineData("dentista", "adesso vado dal dentista")]
    [InlineData("dentista", "dal dentista ci vado")]
    [InlineData("chiamare Luca", "ho già chiamato Luca")]
    [InlineData("chiamare Luca", "Luca l'ho già chiamato")]
    [InlineData("pagare la bolletta", "ho pagato la bolletta")]
    [InlineData("pagare la bolletta", "la bolletta l'ho pagata")]
    public void LaCosaDettaPerNome_LoFerma(string titolo, string frase)
    {
        foreach (var modo in new[] { "senza nome", "col nome", "scritta" })
        {
            using var s = Bussa(titolo);
            if (modo == "senza nome") s.Dice(frase, wake: false);
            else if (modo == "col nome") s.Dice("Ehi Ghiotto, " + frase, wake: true);
            else s.Scrive(frase);
            Fermato(s, frase + " (" + modo + ")");
        }
    }

    /// <summary>Frasi che somigliano ma NON dicono di farla (o dicono il contrario), sentite senza il nome: non lo fermano.</summary>
    [Theory]
    [InlineData("dentista", "non lo so")] [InlineData("dentista", "non mi ricordo")] [InlineData("dentista", "ci vado domani")]
    [InlineData("dentista", "sto andando a Roma")] [InlineData("dentista", "esco con Maria")] [InlineData("dentista", "ho preso un caffè")]
    [InlineData("dentista", "lo so che è difficile")] [InlineData("dentista", "me lo ricordo bene quel giorno")]
    [InlineData("dentista", "ho già visto questo film")] [InlineData("dentista", "il dentista è bravo")]
    [InlineData("dentista", "non vado dal dentista oggi pomeriggio perché piove")]
    [InlineData("prendere la pastiglia", "non l'ho presa")] [InlineData("prendere la pastiglia", "non ho preso la pastiglia")]
    [InlineData("prendere la pastiglia", "dov'è la pastiglia")] [InlineData("prendere la pastiglia", "la prendo dopo")]
    [InlineData("prendere la pastiglia", "che pastiglia")]
    // (la sua stessa frase risentita, intera o a pezzi: "Ricordati che tra mezz'ora devi prendere la pastiglia!")
    [InlineData("prendere la pastiglia", "ricordati che tra mezz'ora devi prendere la pastiglia")]
    [InlineData("prendere la pastiglia", "devi prendere la pastiglia")] [InlineData("prendere la pastiglia", "prendere la pastiglia")]
    [InlineData("prendere la pastiglia", "la pastiglia")] [InlineData("dentista", "devi andare dal dentista")]
    [InlineData("dentista", "andare dal dentista")] [InlineData("dentista", "dal dentista")] [InlineData("dentista", "ricordati che tra mezz'ora")]
    public void FraseCheNonDiceDiFarla_SenzaIlNome_NonLoFerma(string titolo, string frase)
    {
        using var s = Bussa(titolo);
        s.Dice(frase, wake: false);
        Assert.True(s.Conv.PromemoriaInCorso && !s.Arch.Tutti().Single().Confermato, $"\"{frase}\" ha fermato il promemoria\n{s}");
    }

    // ------------------------------------------------------------ le parole generiche
    /// <summary>Quello che prima bastava a fermarlo (o lo faceva rispondere "Prego!") e che si sente anche alla TV.</summary>
    static readonly string[] ParoleGeneriche =
    {
        "va bene", "ok", "okay", "grazie", "grazie mille", "d'accordo", "certo", "perfetto", "bravo", "ok grazie", "va bene grazie",
        "ricevuto", "giusto", "esatto", "va bene, va bene", "certo, certo", "ok, d'accordo, grazie", "perfetto, grazie mille",
        "e va bene", "ah ok", "bene grazie", "a posto", "tutto a posto", "ok ok", "sicuro", "basta", "stop",
        "buonanotte", "arrivederci", "vai a dormire", "bravo, bravissimo", "va benissimo",
        "benissimo", "volentieri", "hai ragione", "è vero", "tranquillo", "non ti preoccupare",
        // (PROM-1: "ci vado", "sto andando", "me lo ricordo", "lo so", "lo so già", "sono pronto", "adesso vado", "l'ho già presa",
        // "ho già pagato", "ci sono già andato", "me n'ero dimenticato", "meno male che me l'hai detto", "grazie per avermelo
        // ricordato" stavano qui: parlano della cosa, adesso lo fermano anche senza il nome - vedi DellaCosa piu' sotto)
        "meno male", "ok va bene", "va bene, a posto", "ok, tutto a posto", "certo, tranquillo", "fermati", "giusto, hai ragione",
    };
    /// <summary>Tra quelle, le poche che nemmeno col nome hanno mai chiuso il promemoria ("grazie" -> "Prego!", "benissimo" non lo capisce).</summary>
    static readonly string[] MaiChiuso = { "grazie", "grazie mille", "bravo", "bravo, bravissimo", "bene grazie", "va benissimo", "benissimo", "volentieri" };

    public static IEnumerable<object[]> Generiche() => ParoleGeneriche.Select(f => new object[] { f });
    public static IEnumerable<object[]> GenericheCheChiudevano() => ParoleGeneriche.Except(MaiChiuso).Select(f => new object[] { f });

    [Theory]
    [MemberData(nameof(Generiche))]
    public void ParolaGenerica_SenzaIlNome_NonLoFerma(string frase)
    {
        using var s = Bussa();
        int detto = s.Detto.Count;
        s.Dice(frase, wake: false);
        VaAvanti(s, frase, detto);
    }

    [Theory]
    [MemberData(nameof(GenericheCheChiudevano))]
    public void ParolaGenerica_ColNome_LoFermaComePrima(string frase)
    {
        using var s = Bussa();
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Fermato(s, frase);
    }

    [Theory]
    [InlineData("Ghiotto va bene")] [InlineData("Ghiotto ok grazie")] [InlineData("Ghiotto, d'accordo")] [InlineData("Ehi Ghiotto ok")]
    [InlineData("va bene Ghiotto")] [InlineData("ok Ghiotto")] [InlineData("ok grazie Ghiotto")] [InlineData("grazie Ghiotto ci vado")]
    public void IlNome_DavantiOInFondo_Basta(string frase)
    {
        using var s = Bussa();
        s.Dice(frase);
        Fermato(s, frase);
    }

    [Theory]
    [MemberData(nameof(GenericheCheChiudevano))]
    public void ParolaGenerica_Scritta_LoFermaComePrima(string frase)
    {
        using var s = Bussa();
        s.Scrive(frase);
        Fermato(s, frase);
    }

    /// <summary>"grazie" col nome o scritto: come prima risponde "Prego!" e il promemoria resta li' (non era una conferma).</summary>
    [Theory]
    [InlineData(true)] [InlineData(false)]
    public void Grazie_ColNomeOScritto_ComePrima(bool scritto)
    {
        using var s = Bussa();
        if (scritto) s.Scrive("grazie"); else s.Dice("Ehi Ghiotto, grazie", wake: true);
        Assert.Equal("Prego! Ti serve altro?", s.UltimaRisposta);
        Assert.False(s.Arch.Tutti().Single().Confermato);
        Assert.True(s.Conv.PromemoriaInCorso);
    }

    /// <summary>Nel registro dell'app resta scritto perche' non ha risposto.</summary>
    [Fact]
    public void ParolaGenerica_NelRegistroDiceIlPerche()
    {
        using var s = Bussa();
        s.Dice("va bene", wake: false);
        Assert.Contains(s.Log, l => l.StartsWith("promemoria: una parola generica senza 'Ghiotto' non basta"));
    }

    // ------------------------------------------------------------ il nome da solo, poi la parola
    [Fact]
    public void DopoIlNomeDaSolo_LaParolaGenericaVale()
    {
        using var s = Bussa();
        s.Dice("Ehi Ghiotto", wake: true);
        Assert.Equal("Dimmi!", s.UltimaRisposta);
        s.Passano(5);
        s.Dice("va bene", wake: false);
        Fermato(s, "va bene");
    }

    [Fact]
    public void DopoIlNomeDaSolo_PassatiDodiciSecondi_LaParolaGenericaNonValePiu()
    {
        using var s = Bussa();
        s.Dice("Ehi Ghiotto", wake: true);
        s.Passano(14);
        int detto = s.Detto.Count;
        s.Dice("va bene", wake: false);
        VaAvanti(s, "va bene", detto);
        s.Dice("ho capito", wake: false);
        Fermato(s, "ho capito");
    }

    [Fact]
    public void ParoleGenericheInFila_PoiLaFraseChiara()
    {
        using var s = Bussa();
        int detto = s.Detto.Count;
        foreach (var f in new[] { "va bene", "ok", "grazie", "certo", "perfetto" })
        {
            s.Passano(2);
            s.Dice(f, wake: false);
            VaAvanti(s, f, detto);
        }
        s.Dice("ho capito", wake: false);
        Fermato(s, "ho capito");
    }

    // ------------------------------------------------------------ la TV
    /// <summary>Frasi da televisione che cominciano con una parola da conferma: non lo fermano e non lo fanno parlare.</summary>
    [Theory]
    [InlineData("sì ma non è questo il punto")] [InlineData("ho capito che non c'è niente da fare")]
    [InlineData("va bene allora ci vediamo domani")] [InlineData("grazie a tutti e buonanotte")] [InlineData("ok ragazzi andiamo avanti")]
    [InlineData("certo che la situazione è difficile")] [InlineData("e adesso la pubblicità")] [InlineData("fatto sta che nessuno lo sa")]
    [InlineData("grazie per averci seguito")] [InlineData("ok, linea allo studio")] [InlineData("grazie a voi e arrivederci")]
    [InlineData("buonasera e benvenuti")] [InlineData("e questo è tutto, buonanotte")] [InlineData("allora siamo d'accordo")]
    [InlineData("grazie, grazie a tutti")]
    public void FraseDellaTV_NonLoFerma(string frase)
    {
        using var s = Bussa();
        int detto = s.Detto.Count;
        s.Dice(frase, wake: false);
        VaAvanti(s, frase, detto);
    }

    /// <summary>Altre frasi da televisione che lui scambia ancora per una richiesta (succedeva gia' prima): comunque non lo fermano.</summary>
    [Theory]
    [InlineData("perfetto, passiamo alla prossima domanda")] [InlineData("restate con noi")] [InlineData("bene, passiamo alla prossima notizia")]
    [InlineData("va bene così, a domani")] [InlineData("sì, certo, come no")]
    public void FraseDellaTV_AncheSeLoFaParlare_NonLoFerma(string frase)
    {
        using var s = Bussa();
        s.Dice(frase, wake: false);
        Assert.False(s.Arch.Tutti().Single(a => a.Titolo == "dentista").Confermato, $"\"{frase}\" ha fermato il promemoria\n{s}");
        Assert.NotEqual(Bravo, s.UltimaRisposta);
    }

    /// <summary>Un minuto di televisione mentre bussa: continua a bussare ogni 8 secondi e non dice niente; poi "ho capito" lo ferma.</summary>
    [Fact]
    public void UnMinutoDiTV_ContinuaABussare_PoiHoCapito()
    {
        using var s = new Simulatore();
        var attese = new List<(DateTime quando, TaskCompletionSource t)>();
        s.Attesa = d =>
        {
            if (d < TimeSpan.FromSeconds(8)) return Task.CompletedTask;
            var t = new TaskCompletionSource(); attese.Add((s.Adesso + d, t)); return t.Task;
        };
        void Passa(int secondi)
        {
            for (int i = 0; i < secondi; i++)
            {
                s.Adesso = s.Adesso.AddSeconds(1);
                foreach (var x in attese.Where(x => x.quando <= s.Adesso).ToList()) { attese.Remove(x); x.t.SetResult(); }
                s.Conv.Tick(); s.Conv.Finito().Wait();
            }
        }
        Parte(s);
        int detto = s.Detto.Count, bussatePrima = s.Registro.Count(r => r == "[toc toc]");
        var tv = new[] { "va bene", "ok ragazzi andiamo avanti", "grazie", "certo", "perfetto", "grazie a tutti e buonanotte", "d'accordo", "ok", "bravo", "arrivederci" };
        foreach (var frase in tv)
        {
            Passa(6);
            s.Dice(frase, wake: false);
            VaAvanti(s, frase, detto);
        }
        int bussate = s.Registro.Count(r => r == "[toc toc]") - bussatePrima;
        Assert.True(bussate >= 6, $"in un minuto ha bussato solo {bussate} volte\n{s}");
        s.Dice("ho capito", wake: false);
        Fermato(s, "ho capito");
    }

    // ------------------------------------------------------------ mentre dice il promemoria
    [Theory]
    [InlineData("va bene")] [InlineData("ok")] [InlineData("okay")] [InlineData("ok ok")] [InlineData("certo")] [InlineData("ok grazie")]
    public void MentreDiceIlPromemoria_LaParolaGenericaNonLoFerma(string frase)
    {
        using var s = new Simulatore();
        s.Attesa = t => t >= TimeSpan.FromSeconds(8) ? new TaskCompletionSource().Task : Task.CompletedTask;
        s.MentreParla(_ => frase);
        Parte(s);
        s.Conv.Finito().Wait();
        Assert.True(s.Conv.PromemoriaInCorso && !s.Arch.Tutti().Single().Confermato, $"\"{frase}\" detto mentre parlava ha fermato il promemoria\n{s}");
        Assert.DoesNotContain(Bravo, s.Detto);
    }

    // (mentre parla lo interrompono solo poche parole: "sì", "ho capito" - e, col nome, anche "ok" e "va bene")
    [Theory]
    [InlineData("ho capito")] [InlineData("sì")] [InlineData("sì sì")] [InlineData("Ghiotto va bene")] [InlineData("Ehi Ghiotto, ok")]
    [InlineData("va bene Ghiotto")]
    public void MentreDiceIlPromemoria_LaFraseChiaraOIlNomeLoFermano(string frase)
    {
        using var s = new Simulatore();
        s.Attesa = t => t >= TimeSpan.FromSeconds(8) ? new TaskCompletionSource().Task : Task.CompletedTask;
        s.MentreParla(_ => frase);
        Parte(s);
        s.Conv.Finito().Wait();
        Fermato(s, frase);
    }

    /// <summary>Il microfono sente la voce di Ghiotto e, in coda, la parola: "va bene" e "ok" non bastano, "ho capito" e "sì" si'.</summary>
    [Theory]
    [InlineData("va bene", false)] [InlineData("ok", false)] [InlineData("ho capito", true)] [InlineData("sì", true)]
    public void MentreDiceIlPromemoria_LaSuaVoceEInCodaLaParola(string frase, bool loFerma)
    {
        using var s = new Simulatore();
        s.Attesa = t => t >= TimeSpan.FromSeconds(8) ? new TaskCompletionSource().Task : Task.CompletedTask;
        s.MentreParla(dice => dice + " " + frase);
        Parte(s);
        s.Conv.Finito().Wait();
        Assert.True(s.Arch.Tutti().Single().Confermato == loFerma, $"\"{frase}\" in coda alla sua voce\n{s}");
        Assert.Equal(!loFerma, s.Conv.PromemoriaInCorso);
    }

    /// <summary>Mentre fa una SUA domanda ("Cancello il dentista...?") "va bene" e "ok" rispondono a quella, anche senza il nome.</summary>
    [Theory]
    [InlineData("va bene")] [InlineData("ok")] [InlineData("sì")]
    public void MentreChiedeSeCancellare_LaParolaGenericaRisponde(string frase)
    {
        using var s = Bussa();
        s.MentreParla(_ => frase);
        s.Dice("non ci vado", wake: false);
        s.Conv.Finito().Wait();
        Assert.Empty(s.Arch.Tutti());
        Assert.Equal("Fatto, l'ho cancellato. Ti serve altro?", s.UltimaRisposta);
    }

    // ------------------------------------------------------------ le altre richieste sul promemoria: come prima
    [Theory]
    [InlineData("ricordamelo tra dieci minuti", 10)] [InlineData("ricordamelo più tardi", 10)] [InlineData("tra un quarto d'ora", 15)]
    public void Rimandare_ComePrima(string frase, int minuti)
    {
        using var s = Bussa();
        s.Dice(frase, wake: false);
        Assert.Equal($"Va bene, te lo ricordo tra {minuti} minuti.", s.UltimaRisposta);
        var a = s.Arch.Tutti().Single();
        Assert.False(a.Confermato);
        Assert.False(a.Avvisato);
        Assert.False(s.Conv.PromemoriaInCorso);
    }

    /// <summary>"non ci vado" chiede se cancellarlo: li' "va bene", "ok", "certo" rispondono alla SUA domanda e valgono anche senza il nome.</summary>
    [Theory]
    [InlineData("sì")] [InlineData("va bene")] [InlineData("ok")] [InlineData("certo")] [InlineData("perfetto")] [InlineData("va bene grazie")]
    public void NonCiVado_PoiLaConferma_LoCancella(string conferma)
    {
        using var s = Bussa();
        s.Dice("non ci vado", wake: false);
        Assert.Equal("Cancello il dentista di oggi alle 10 e mezza?", s.UltimaRisposta);
        s.Passano(3);
        s.Dice(conferma, wake: false);
        Assert.Equal("Fatto, l'ho cancellato. Ti serve altro?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
    }

    [Fact]
    public void NonCiVado_PoiNo_LoLascia()
    {
        using var s = Bussa();
        s.Dice("non ci vado", wake: false);
        s.Passano(3);
        s.Dice("no", wake: false);
        Assert.Equal("Va bene, lo lascio. Ti serve altro?", s.UltimaRisposta);
        Assert.False(s.Arch.Tutti().Single().Confermato);
    }

    [Fact]
    public void LeDomandeSulPromemoria_ComePrima()
    {
        using var s = Bussa();
        s.Dice("a che ora era", wake: false);
        Assert.Equal("Oggi alle 10 e mezza devi andare dal dentista. Ti serve altro?", s.UltimaRisposta);
        Assert.True(s.Conv.PromemoriaInCorso);
        Assert.False(s.Arch.Tutti().Single().Confermato);
    }

    /// <summary>Dopo una sua risposta ("... Ti serve altro?") il promemoria bussa ancora: le parole generiche restano ignorate.</summary>
    [Theory]
    [InlineData("va bene")] [InlineData("grazie")] [InlineData("ok")] [InlineData("perfetto")]
    public void DopoUnaSuaRisposta_LaParolaGenericaRestaIgnorata(string frase)
    {
        using var s = Bussa();
        s.Dice("che ore sono", wake: false);
        Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
        s.Passano(3);
        int detto = s.Detto.Count;
        s.Dice(frase, wake: false);
        VaAvanti(s, frase, detto);
        s.Dice("ho capito", wake: false);
        Fermato(s, "ho capito");
    }

    [Fact]
    public void No_NonEUnaConferma()
    {
        using var s = Bussa();
        s.Dice("no", wake: false);
        Assert.False(s.Arch.Tutti().Single().Confermato);
        Assert.NotEqual(Bravo, s.UltimaRisposta);
    }

    [Fact]
    public void Nasconditi_RestaUnComando()
    {
        using var s = Bussa();
        s.Dice("nasconditi", wake: false);
        Assert.True(s.Nascosto);
        Assert.False(s.Arch.Tutti().Single().Confermato);
    }

    // ------------------------------------------------------------ con un'altra sua domanda aperta: "Quale?" (cancella, senza dire cosa)
    /// <summary>Gli hanno detto "cancella" e ha chiesto "Quale?" (ci sono il notaio e la visita); intanto parte il promemoria del dentista.</summary>
    static Simulatore QualePoiBussa()
    {
        var s = new Simulatore();
        s.Attesa = t => t >= TimeSpan.FromSeconds(8) ? new TaskCompletionSource().Task : Task.CompletedTask;
        s.Arch.Salva(new Appuntamento { Titolo = "notaio", Inizio = s.Adesso.Date.AddDays(1).AddHours(10) });
        s.Arch.Salva(new Appuntamento { Titolo = "visita", Inizio = s.Adesso.Date.AddDays(2).AddHours(9) });
        s.Dice("Ehi Ghiotto, cancella", wake: true);
        Assert.Equal("Quale?", s.UltimaRisposta);
        Parte(s);
        return s;
    }
    static Appuntamento Dentista(Simulatore s) => s.Arch.Tutti().Single(a => a.Titolo == "dentista");
    static void FermatoSenzaCancellare(Simulatore s, string frase) =>
        Assert.True(!s.Conv.PromemoriaInCorso && Dentista(s).Confermato && s.UltimaRisposta == Bravo && s.Arch.Tutti().Count(a => !a.Cancellato) == 3,
            $"\"{frase}\" doveva fermare il promemoria (e non cancellare niente)\n{s}");

    /// <summary>Quello che col nome o scritto fermava il promemoria lo ferma anche con "Quale?" aperto: le parole generiche e i saluti
    /// (che non sono piu' un "vai a dormire") non diventano il nome di un appuntamento da cercare.</summary>
    public static IEnumerable<object[]> ColNomeLoFermavano() => new[]
    {
        "va bene", "ok", "ok grazie", "certo", "perfetto", "ho capito", "sì", "fatto", "arrivederci", "buonanotte", "a dopo", "a domani", "ci vediamo",
    }.Select(f => new object[] { f });

    [Theory]
    [MemberData(nameof(ColNomeLoFermavano))]
    public void ConQualeAperto_ColNome_LoFermaComePrima(string frase)
    {
        using var s = QualePoiBussa();
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        FermatoSenzaCancellare(s, frase);
    }

    [Theory]
    [MemberData(nameof(ColNomeLoFermavano))]
    public void ConQualeAperto_Scritta_LoFermaComePrima(string frase)
    {
        using var s = QualePoiBussa();
        s.Scrive(frase);
        FermatoSenzaCancellare(s, frase);
    }

    [Theory]
    [InlineData("sì")] [InlineData("ho capito")] [InlineData("capito")] [InlineData("ho fatto")] [InlineData("fatto")] [InlineData("sì grazie")]
    public void ConQualeAperto_SenzaIlNome_LaFraseChiaraLoFerma(string frase)
    {
        using var s = QualePoiBussa();
        s.Dice(frase, wake: false);
        FermatoSenzaCancellare(s, frase);
    }

    /// <summary>Senza il nome la parola generica (la TV) non ferma il promemoria e non risponde a "Quale?": la domanda resta aperta
    /// e il nome dell'appuntamento, detto dopo, vale ancora.</summary>
    [Theory]
    [InlineData("va bene")] [InlineData("ok")] [InlineData("ok grazie")] [InlineData("grazie")] [InlineData("certo")] [InlineData("perfetto")]
    [InlineData("bravo")] [InlineData("arrivederci")] [InlineData("buonanotte")] [InlineData("a dopo")]
    public void ConQualeAperto_SenzaIlNome_LaParolaGenericaNonFaNiente(string frase)
    {
        using var s = QualePoiBussa();
        int detto = s.Detto.Count;
        s.Dice(frase, wake: false);
        Assert.True(s.Conv.PromemoriaInCorso && !Dentista(s).Confermato, $"\"{frase}\" ha fermato il promemoria\n{s}");
        Assert.True(s.Detto.Count == detto, $"\"{frase}\" lo ha fatto parlare\n{s}");
        s.Dice("il notaio", wake: false);
        Assert.Equal("Cancello il notaio di domani alle 10?", s.UltimaRisposta);
        Assert.Equal(3, s.Arch.Tutti().Count(a => !a.Cancellato));
    }

    // ------------------------------------------------------------ la regola da sola
    [Theory]
    [InlineData("sì")] [InlineData("sì sì")] [InlineData("sì grazie")] [InlineData("sì ho capito")] [InlineData("ho capito")] [InlineData("capito")]
    [InlineData("ho fatto")] [InlineData("fatto")] [InlineData("già fatto")] [InlineData("l'ho fatto")] [InlineData("Ehi Ghiotto, ho capito")]
    [InlineData("ok ho capito")] [InlineData("ho capito tutto")] [InlineData("ho fatto tutto")] [InlineData("sì va bene")]
    // (PROM-1: le frasi che parlano della cosa)
    [InlineData("ci vado")] [InlineData("adesso ci vado")] [InlineData("sto andando")] [InlineData("lo so")] [InlineData("me lo ricordo")]
    [InlineData("l'ho già presa")] [InlineData("l'ho presa")] [InlineData("la prendo subito")] [InlineData("tra poco ci vado")]
    [InlineData("me n'ero dimenticato")] [InlineData("meno male che me l'hai detto")] [InlineData("ok, ci vado")] [InlineData("va bene, lo so")]
    public void ConfermaChiara_Si(string frase) => Assert.True(Cervello.ConfermaChiara(frase), frase);

    [Theory]
    [InlineData("va bene")] [InlineData("ok")] [InlineData("okay")] [InlineData("grazie")] [InlineData("d'accordo")] [InlineData("certo")]
    [InlineData("perfetto")] [InlineData("bravo")] [InlineData("ok grazie")] [InlineData("ricevuto")]
    [InlineData("basta")] [InlineData("a posto")] [InlineData("")]
    // (PROM-1: "ci vado", "sto andando", "lo so" stavano qui; adesso sono chiare. Restano fuori quelle che non lo dicono)
    [InlineData("non ci vado")] [InlineData("non lo so")] [InlineData("ci vado domani")] [InlineData("sto andando a Roma")]
    [InlineData("lo so che è difficile")] [InlineData("meno male")] [InlineData("hai ragione")] [InlineData("tutto a posto")]
    [InlineData("tranquillo")] [InlineData("non ti preoccupare")] [InlineData("la prendo dopo")] [InlineData("non l'ho presa")]
    [InlineData("sì ma non è questo il punto")] [InlineData("ho capito che non c'è niente da fare")] [InlineData("fatto sta che nessuno lo sa")]
    [InlineData("non ho capito")] [InlineData("non ho fatto niente")]
    public void ConfermaChiara_No(string frase) => Assert.False(Cervello.ConfermaChiara(frase), frase);
}
