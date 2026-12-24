using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// Decisione 13 - le chiusure. La conversazione la chiudono SOLO no / basta / a posto / grazie (con le loro varianti di sempre:
/// "no grazie", "niente", "nient'altro", "basta così", "sono a posto", "tutto a posto", "va bene grazie"...), ognuna con la
/// risposta di prima ("grazie" da solo resta "Prego! Ti serve altro?"). Tutto il resto che prima chiudeva non chiude piu':
/// i saluti (arrivederci, buonanotte, a domani, a dopo, ci vediamo, ciao) sono frasi che non capisce, le conferme (certo,
/// esatto, perfetto, ok, va bene) tornano a essere un si', i complimenti (bravo) un grazie. Scritte nella barra sono parole
/// come le altre: si cercano nel computer. "vai a dormire", "nasconditi", "sparisci" sono comandi e restano com'erano.
/// </summary>
public class AscoltoCongediTests
{
    const string ADopo = "Va bene, a dopo!";
    const string NonCapito = "Scusa, non ho capito. Me lo ripeti?";
    const string Prego = "Prego! Ti serve altro?";

    /// <summary>Un computer finto dove c'e' un file per ogni nome dato ("perfetto.pdf", "arrivederci.pdf"...).</summary>
    sealed class ComputerConFile : ICercaFile
    {
        readonly string[] nomi;
        public readonly List<string> Chiesti = new(), Filtri = new();
        public ComputerConFile(params string[] nomi) { this.nomi = nomi.Select(Testo.Normalizza).ToArray(); }
        public string Filtro { get; set; } = "";
        public RisultatoFile? Cerca(string testo, int max = 20)
        {
            Chiesti.Add(testo); Filtri.Add(Filtro);
            var t = Testo.Normalizza(testo);
            var v = nomi.Where(n => t.Contains(n))
                .Select(n => new FileTrovato("file", n + ".pdf", @"C:\Doc\" + n + ".pdf", @"C:\Doc", new DateTime(2026, 11, 20), @"C:\Doc\" + n + ".pdf", Punti: 250)).ToList();
            return new(v, "", true);
        }
    }

    /// <summary>Ha appena risposto a voce e chiesto "Ti serve altro?"; sono passati 3 secondi.</summary>
    static Simulatore DopoServeAltro(ICercaFile? pc = null)
    {
        var s = new Simulatore();
        s.Cervello.Computer = pc;
        s.Dice("Ehi Ghiotto, che ore sono?", wake: true);
        Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
        s.Passano(3);
        return s;
    }
    /// <summary>La stessa cosa, ma la domanda era scritta nella barra.</summary>
    static Simulatore DopoServeAltroScritto(ICercaFile? pc = null)
    {
        var s = new Simulatore();
        s.Cervello.Computer = pc;
        s.Scrive("che ore sono");
        Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
        return s;
    }

    static void Chiuso(Simulatore s, string frase) =>
        Assert.True(s.Dorme && s.UltimaRisposta == ADopo, $"\"{frase}\" doveva chiudere con \"{ADopo}\" -> {s.UltimaRisposta}\n{s}");
    static void NonChiuso(Simulatore s, string frase) =>
        Assert.True(!s.Dorme && !s.Nascosto && !s.Detto.Contains(ADopo), $"\"{frase}\" ha chiuso la conversazione\n{s}");

    // ============================================================ le chiusure rimaste: no / basta / a posto / grazie
    static readonly string[] ChiusureRimaste =
    {
        // no
        "no", "No.", "no no", "no grazie", "no, grazie", "niente", "niente grazie", "nient'altro", "niente altro", "nulla", "no niente",
        "per ora no", "non mi serve niente", "non mi serve altro", "non serve",
        // basta
        "basta", "basta così", "basta grazie", "no basta", "ok basta",
        // a posto
        "a posto", "apposto", "sono a posto", "tutto a posto", "a posto così", "a posto grazie", "ok a posto",
        // grazie (con qualcos'altro: da solo e' "Prego! Ti serve altro?")
        "ok grazie", "va bene grazie", "perfetto grazie", "grazie tante", "grazie ghiotto",
        // un saluto insieme a una di quelle parole chiude come prima
        "grazie arrivederci", "grazie a dopo", "no grazie a dopo", "grazie ciao", "no, ciao", "grazie, buonanotte", "grazie mille, a domani",
    };
    public static IEnumerable<object[]> Chiusure() => ChiusureRimaste.Select(f => new object[] { f });
    // ("sono a posto" scritto o detto col nome non lo capiva nemmeno prima: chiude solo sentito senza il nome)
    public static IEnumerable<object[]> ChiusureScritte() => ChiusureRimaste.Where(f => f != "sono a posto").Select(f => new object[] { f });

    [Theory]
    [MemberData(nameof(Chiusure))]
    public void Chiusura_SentitaSenzaIlNome_Chiude(string frase)
    {
        using var s = DopoServeAltro();
        s.Dice(frase, wake: false);
        Chiuso(s, frase);
    }

    [Theory]
    [MemberData(nameof(ChiusureScritte))]
    public void Chiusura_ColNome_Chiude(string frase)
    {
        using var s = DopoServeAltro();
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Chiuso(s, frase);
    }

    [Theory]
    [MemberData(nameof(ChiusureScritte))]
    public void Chiusura_Scritta_Chiude(string frase)
    {
        using var s = DopoServeAltroScritto();
        s.Scrive(frase);
        Chiuso(s, frase);
    }

    [Theory]
    [InlineData("grazie")] [InlineData("grazie mille")] [InlineData("ti ringrazio")] [InlineData("Grazie.")]
    public void GrazieDaSolo_PregoTiServeAltro(string frase)
    {
        using (var s = DopoServeAltro()) { s.Dice(frase, wake: false); Assert.Equal(Prego, s.UltimaRisposta); NonChiuso(s, frase); }
        using (var s = DopoServeAltroScritto()) { s.Scrive(frase); Assert.Equal(Prego, s.UltimaRisposta); NonChiuso(s, frase); }
    }

    /// <summary>Senza una domanda aperta, col nome: "basta" lo manda a dormire, "no" resta "Va bene. Ti serve altro?" (come prima).</summary>
    [Theory]
    [InlineData("basta", ADopo)] [InlineData("basta così", ADopo)] [InlineData("nient'altro", ADopo)] [InlineData("a posto così", ADopo)]
    [InlineData("non mi serve niente", ADopo)] [InlineData("no", "Va bene. Ti serve altro?")] [InlineData("no grazie", "Va bene. Ti serve altro?")]
    [InlineData("niente", "Va bene. Ti serve altro?")] [InlineData("grazie", Prego)] [InlineData("a posto", "Ok! Ti serve altro?")]
    public void ColNome_SenzaDomandaAperta_ComePrima(string frase, string atteso)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.Equal(atteso, s.UltimaRisposta);
    }

    // ============================================================ i comandi restano comandi
    [Theory]
    [InlineData("vai a dormire")] [InlineData("dormi")] [InlineData("dormi pure")] [InlineData("riposati")] [InlineData("zitto")]
    [InlineData("silenzio")] [InlineData("vai pure")] [InlineData("puoi andare")] [InlineData("lasciami in pace")] [InlineData("mi hai stufato")]
    [InlineData("ho sbagliato")] [InlineData("non era per te")]
    public void Comando_ChiudeComePrima(string frase)
    {
        using (var s = DopoServeAltro()) { s.Dice(frase, wake: false); Chiuso(s, frase + " (sentito)"); }
        using (var s = new Simulatore()) { s.Dice("Ehi Ghiotto, " + frase, wake: true); Chiuso(s, frase + " (col nome)"); }
        using (var s = DopoServeAltroScritto()) { s.Scrive(frase); Chiuso(s, frase + " (scritto)"); }
    }

    [Theory]
    [InlineData("nasconditi")] [InlineData("sparisci")]
    public void Nasconditi_RestaUnComando(string frase)
    {
        using (var s = DopoServeAltro()) { s.Dice(frase, wake: false); Assert.True(s.Nascosto, s.ToString()); }
        using (var s = new Simulatore()) { s.Dice("Ehi Ghiotto, " + frase, wake: true); Assert.True(s.Nascosto, s.ToString()); }
        using (var s = new Simulatore()) { s.Scrive(frase); Assert.True(s.Nascosto, s.ToString()); }
    }

    // ============================================================ i saluti non chiudono piu'
    static readonly string[] SalutiTolti =
    {
        "arrivederci", "buonanotte", "a domani", "a dopo", "a presto", "a più tardi", "ci vediamo", "ci vediamo dopo", "ci vediamo domani",
        "ci sentiamo", "ciao ciao", "buona giornata", "buona serata", "è tutto", "per ora è tutto", "vado a letto", "vado a dormire",
        "esco", "me ne vado", "va bene a domani", "perfetto arrivederci", "allora a dopo", "buonanotte ghiotto", "arrivederci ghiotto",
    };
    public static IEnumerable<object[]> Saluti() => SalutiTolti.Append("ciao").Select(f => new object[] { f });
    public static IEnumerable<object[]> SalutiCheChiudevanoColNome() => SalutiTolti.Select(f => new object[] { f });

    /// <summary>Sentito dopo "Ti serve altro?": non chiude, e' una frase che non capisce; senza il nome la lascia passare in
    /// silenzio (prima di ASCOLTO-5 rispondeva "Scusa, non ho capito. Me lo ripeti?"). Poi "no" chiude come sempre, anche
    /// senza il nome, finche' e' in piedi (ASCOLTO-30: con ASCOLTO-5 solo dentro i 5 secondi). La frase non capita non fa
    /// ripartire i 30 secondi: a 30 secondi dal "Ti serve altro?" lo dice e torna a dormire, e li' "no" senza il nome non lo sente.</summary>
    [Theory]
    [MemberData(nameof(Saluti))]
    public void Saluto_SentitoDopoTiServeAltro_NonChiude(string frase)
    {
        using (var s = DopoServeAltro())
        {
            int detto = s.Detto.Count;
            s.Dice(frase, wake: false);
            NonChiuso(s, frase);
            Assert.True(s.Detto.Count == detto, $"\"{frase}\" senza il nome doveva passare in silenzio -> {s.UltimaRisposta}\n{s}");
            s.Passano(1);
            s.Dice("no", wake: false);
            Chiuso(s, "no (dopo \"" + frase + "\")");
        }
        foreach (var secondi in new[] { 3, 12, 26 })
        {
            using var s = DopoServeAltro();
            s.Dice(frase, wake: false);
            s.Passano(secondi);                                   // 6, 15, 29 secondi dal "Ti serve altro?": e' ancora in piedi e sente
            NonChiuso(s, frase);
            s.Dice("no", wake: false);
            Chiuso(s, $"no ({secondi} s dopo \"{frase}\")");
        }
        using (var s = DopoServeAltro())
        {
            s.Dice(frase, wake: false);
            s.Passano(27);                                        // 30 secondi dal "Ti serve altro?": lo dice e torna a dormire
            Assert.True(s.Dorme && s.Nascosto && !s.Detto.Contains(ADopo), $"dopo \"{frase}\"\n{s}");
            int detto = s.Detto.Count;
            s.Dice("no", wake: false);                            // tornato a dormire: senza il nome non sente piu'
            Assert.True(s.Detto.Count == detto && s.Nascosto, $"\"no\" dopo che era tornato a dormire e' stato sentito\n{s}");
        }
    }

    /// <summary>Detto col nome senza niente in sospeso: prima lo mandava a dormire, adesso e' un saluto e i saluti non sono comandi.</summary>
    [Theory]
    [MemberData(nameof(Saluti))]
    public void Saluto_ColNome_NonChiudeENonFaNiente(string frase)
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(10) });
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        NonChiuso(s, frase);
        Assert.Equal(NonCapito, s.UltimaRisposta);
        Assert.Single(s.Arch.Tutti());                       // niente segnato, niente cancellato
        Assert.Empty(s.Posta.Cercate);
    }

    [Theory]
    [MemberData(nameof(Saluti))]
    public void Saluto_Scritto_NonChiude(string frase)
    {
        using (var s = DopoServeAltroScritto()) { s.Scrive(frase); NonChiuso(s, frase + " (dopo Ti serve altro?)"); Assert.Equal(NonCapito, s.UltimaRisposta); }
        using (var s = new Simulatore()) { s.Scrive(frase); NonChiuso(s, frase); Assert.Equal(NonCapito, s.UltimaRisposta); }
    }

    /// <summary>Venti secondi dopo "Ti serve altro?" un saluto senza il nome passa in silenzio e non chiude (ASCOLTO-30: e' in
    /// piedi e lo sente, ma non e' una frase che capisce; prima, passati gli 8 secondi, non era nemmeno sentito).</summary>
    [Theory]
    [InlineData("arrivederci")] [InlineData("buonanotte")] [InlineData("a domani")] [InlineData("ciao")] [InlineData("a dopo")]
    public void Saluto_DopoVentiSecondi_PassaInSilenzio(string frase)
    {
        using var s = DopoServeAltro();
        s.Passano(17);
        int detto = s.Detto.Count;
        s.Dice(frase, wake: false);
        Assert.Equal(detto, s.Detto.Count);
        NonChiuso(s, frase);
    }

    /// <summary>"a domani" non dice gli impegni di domani, nemmeno se il classificatore pensa che sia una domanda sugli impegni.</summary>
    [Theory]
    [InlineData("a domani")] [InlineData("ci vediamo domani")] [InlineData("va bene a domani")]
    public void ADomani_NonSonoGliImpegniDiDomani(string frase)
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(10) });
        s.Cervello.Classificatore = _ => ("IMPEGNI", 0.9f);
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.Equal(NonCapito, s.UltimaRisposta);
        Assert.DoesNotContain("dentista", string.Join(" ", s.Detto));
    }

    // ============================================================ le conferme tornano a essere un si'
    static readonly string[] ConfermeTolte = { "certo", "esatto", "perfetto", "ok", "okay", "va bene", "ok ok", "sicuro", "ho capito", "fatto", "ho fatto", "ricevuto" };
    public static IEnumerable<object[]> Conferme() => ConfermeTolte.Select(f => new object[] { f });

    /// <summary>"Ti serve altro?" -> "certo": e' un si' ("Dimmi!"), non lo manda piu' a dormire; e la richiesta dopo la sente.</summary>
    [Theory]
    [MemberData(nameof(Conferme))]
    public void Conferma_SentitaDopoTiServeAltro_EUnSi(string frase)
    {
        using var s = DopoServeAltro();
        s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(10) });
        s.Dice(frase, wake: false);
        NonChiuso(s, frase);
        Assert.Equal("Dimmi!", s.UltimaRisposta);
        s.Passano(4);
        s.Dice("che impegni ho domani", wake: false);
        Assert.Contains("dentista", s.UltimaRisposta);
    }

    [Theory]
    [MemberData(nameof(Conferme))]
    public void Conferma_ScrittaDopoTiServeAltro_EUnSi(string frase)
    {
        using var s = DopoServeAltroScritto();
        s.Scrive(frase);
        NonChiuso(s, frase);
        Assert.Equal("Dimmi!", s.UltimaRisposta);
    }

    /// <summary>Col nome e niente in sospeso resta "Ok! Ti serve altro?" come prima.</summary>
    [Theory]
    [MemberData(nameof(Conferme))]
    public void Conferma_ColNomeSenzaDomanda_ComePrima(string frase)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.Equal("Ok! Ti serve altro?", s.UltimaRisposta);
    }

    /// <summary>Venti secondi dopo "Ti serve altro?" e' ancora in piedi: "ok" e "va bene" li sente anche senza il nome e sono
    /// un si', non una chiusura (ASCOLTO-30; con ASCOLTO-5 passati i 5 secondi non li sentiva piu', e prima ancora era cosi').</summary>
    [Theory]
    [InlineData("ok")] [InlineData("okay")] [InlineData("va bene")]
    public void OkEVaBene_DopoVentiSecondi_SonoUnSi(string frase)
    {
        using var s = DopoServeAltro();
        s.Passano(17);
        s.Dice(frase, wake: false);
        Assert.Equal("Dimmi!", s.UltimaRisposta);
        NonChiuso(s, frase);
    }

    /// <summary>Tornato a dormire (30 secondi di silenzio) "ok" e "va bene" senza il nome non li sente piu'; col nome si sveglia,
    /// ma la domanda "Ti serve altro?" e' caduta: e' un si' senza domanda ("Ok! Ti serve altro?"), non una chiusura.</summary>
    [Theory]
    [InlineData("ok")] [InlineData("okay")] [InlineData("va bene")]
    public void OkEVaBene_TornatoADormire_SoloColNome(string frase)
    {
        using var s = DopoServeAltro();
        s.Passano(40);
        Assert.True(s.Dorme && s.Nascosto, s.ToString());
        int detto = s.Detto.Count;
        s.Dice(frase, wake: false);
        Assert.True(s.Detto.Count == detto && s.Nascosto, $"\"{frase}\" senza il nome dopo che era tornato a dormire e' stato sentito\n{s}");
        s.Dice("Ghiotto, " + frase, wake: true);
        Assert.Equal("Ok! Ti serve altro?", s.UltimaRisposta);
        NonChiuso(s, frase);
    }

    /// <summary>Una conferma con altre parole dietro ("ok computer") non risponde a "Ti serve altro?": ne' chiude ne' e' un si'.</summary>
    [Theory]
    [InlineData("ok computer")] [InlineData("va bene il prezzo")]
    public void ConfermaConAltreParole_Scritta_NeChiusuraNeSi(string frase)
    {
        using var s = DopoServeAltroScritto();
        s.Scrive(frase);
        NonChiuso(s, frase);
        Assert.NotEqual("Dimmi!", s.UltimaRisposta);
    }

    /// <summary>Mentre sta ancora dicendo "... Ti serve altro?" un "va bene" lo interrompe come prima, ma e' un si' e non una chiusura.</summary>
    [Theory]
    [InlineData("va bene")] [InlineData("ok")]
    public void MentreChiedeTiServeAltro_OkEVaBeneSonoUnSi(string frase)
    {
        using var s = new Simulatore();
        s.MentreParla(_ => frase);
        s.Dice("Ehi Ghiotto, che ore sono?", wake: true);
        s.Conv.Finito().Wait();
        Assert.Equal("Dimmi!", s.UltimaRisposta);
        NonChiuso(s, frase);
    }

    // ============================================================ i complimenti: come "grazie" da solo
    [Theory]
    [InlineData("bravo")] [InlineData("bravissimo")] [InlineData("sei bravo")] [InlineData("bravo ghiotto")]
    public void Bravo_PregoTiServeAltro_NonChiude(string frase)
    {
        using (var s = DopoServeAltro()) { s.Dice(frase, wake: false); Assert.Equal(Prego, s.UltimaRisposta); NonChiuso(s, frase); }
        using (var s = DopoServeAltroScritto()) { s.Scrive(frase); Assert.Equal(Prego, s.UltimaRisposta); NonChiuso(s, frase); }
        using (var s = new Simulatore()) { s.Dice("Ehi Ghiotto, " + frase, wake: true); Assert.Equal(Prego, s.UltimaRisposta); NonChiuso(s, frase); }
    }

    // ============================================================ dove aspetta un si' o un no
    [Theory]
    [InlineData("certo")] [InlineData("esatto")] [InlineData("perfetto")] [InlineData("ok")] [InlineData("va bene")] [InlineData("sì")]
    public void Cancello_LaConfermaEUnSi(string frase)
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(10) });
        s.Dice("Ehi Ghiotto, cancella il dentista", wake: true);
        Assert.Equal("Cancello il dentista di domani alle 10?", s.UltimaRisposta);
        s.Passano(3);
        s.Dice(frase, wake: false);
        Assert.Equal("Fatto, l'ho cancellato. Ti serve altro?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
    }

    [Theory]
    [InlineData("certo")] [InlineData("esatto")] [InlineData("perfetto")] [InlineData("ok")] [InlineData("va bene")]
    public void Giusto_LaConfermaEUnSi(string frase)
    {
        foreach (var scritto in new[] { false, true })
        {
            using var s = new Simulatore();
            s.Cervello.Computer = new ComputerConFile("certo", "esatto", "perfetto", "va bene");   // anche se c'e' un file con quel nome
            if (scritto) s.Scrive("segna il notaio domani alle 11"); else s.Dice("Ehi Ghiotto, segna il notaio domani alle 11", wake: true);
            Assert.EndsWith("giusto?", s.UltimaRisposta);
            s.Passano(3);
            if (scritto) s.Scrive(frase); else s.Dice(frase, wake: false);
            Assert.True(s.Arch.Tutti().Count == 1, $"\"{frase}\" ({(scritto ? "scritto" : "detto")}) non ha confermato\n{s}");
        }
    }

    /// <summary>Con una sua domanda aperta un saluto non la chiude e non risponde: la domanda resta, e il si' dopo vale.</summary>
    [Theory]
    [InlineData("arrivederci")] [InlineData("buonanotte")] [InlineData("ci vediamo")]
    public void Cancello_UnSalutoNonChiude_LaDomandaResta(string frase)
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(10) });
        s.Dice("Ehi Ghiotto, cancella il dentista", wake: true);
        s.Passano(3);
        s.Dice(frase, wake: false);
        NonChiuso(s, frase);
        Assert.Single(s.Arch.Tutti());
        s.Passano(3);
        s.Dice("sì", wake: false);
        Assert.Empty(s.Arch.Tutti());
    }

    /// <summary>"basta" e "no" con una domanda aperta: come prima.</summary>
    [Fact]
    public void Cancello_BastaENo_ComePrima()
    {
        using (var s = new Simulatore())
        {
            s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(10) });
            s.Dice("Ehi Ghiotto, cancella il dentista", wake: true);
            s.Passano(3); s.Dice("basta", wake: false);
            Chiuso(s, "basta");
            Assert.Single(s.Arch.Tutti());
        }
        using (var s = new Simulatore())
        {
            s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(10) });
            s.Dice("Ehi Ghiotto, cancella il dentista", wake: true);
            s.Passano(3); s.Dice("no", wake: false);
            Assert.Equal("Va bene, lo lascio. Ti serve altro?", s.UltimaRisposta);
            Assert.Single(s.Arch.Tutti());
        }
    }

    // ============================================================ un saluto non e' nemmeno il contenuto di una risposta
    // Dove le altre domande mettevano da parte un congedo ("arrivederci" dopo "Quale?", dopo "... giusto?" -> "no, ...", dopo
    // "Se vuoi che restringa il campo...") il saluto resta da parte anche adesso che non chiude piu': non e' il nome o il giorno
    // di un appuntamento, non e' la correzione, non e' una parola da cercare nelle mail. Non lo capisce, e basta.
    static readonly string[] SalutiSemplici =
    {
        "arrivederci", "buonanotte", "a domani", "a dopo", "a presto", "ci vediamo", "ci vediamo domani", "buona giornata", "buona serata",
        "vado a letto", "ok a domani", "va bene a domani", "allora arrivederci",
    };
    public static IEnumerable<object[]> SalutiConDomanda() => SalutiSemplici.Select(f => new object[] { f });

    /// <summary>Martedi' 15 dicembre: il dentista domani alle 10, il notaio giovedi' alle 11. "Cancella" -> "Quale?".</summary>
    static Simulatore DopoQuale()
    {
        var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(10) });
        s.Arch.Salva(new Appuntamento { Titolo = "notaio", Inizio = s.Adesso.Date.AddDays(2).AddHours(11) });
        s.Dice("Ehi Ghiotto, cancella", wake: true);
        Assert.Equal("Quale?", s.UltimaRisposta);
        s.Passano(3);
        return s;
    }
    static List<string> Titoli(Simulatore s) => s.Arch.Tutti().Where(a => !a.Cancellato).Select(a => a.Titolo).OrderBy(t => t).ToList();

    /// <summary>"Quale?" -> un saluto sentito senza il nome: non chiude, non propone di cancellare niente ("a domani" non e'
    /// "quello di domani") e la domanda resta: il nome detto dopo vale ancora.</summary>
    [Theory]
    [MemberData(nameof(SalutiConDomanda))]
    public void Quale_UnSalutoSentito_NonDiceQuale_ELaDomandaResta(string frase)
    {
        using var s = DopoQuale();
        s.Dice(frase, wake: false);
        NonChiuso(s, frase);
        Assert.True(s.UltimaRisposta == NonCapito, $"\"{frase}\" -> {s.UltimaRisposta}\n{s}");
        Assert.Equal(new[] { "dentista", "notaio" }, Titoli(s));
        s.Passano(3);
        s.Dice("il notaio", wake: false);
        Assert.True(s.UltimaRisposta == "Cancello il notaio di giovedì 17 dicembre alle 11?", s.ToString());
        s.Passano(3);
        s.Dice("sì", wake: false);
        Assert.Equal(new[] { "dentista" }, Titoli(s));
    }

    /// <summary>Lo stesso col nome o scritto nella barra: non capisce, non chiude, non propone e non cancella niente
    /// (nemmeno col si' detto dopo).</summary>
    [Theory]
    [MemberData(nameof(SalutiConDomanda))]
    public void Quale_UnSalutoColNomeOScritto_NonCancellaNiente(string frase)
    {
        foreach (var scritto in new[] { false, true })
        {
            using var s = DopoQuale();
            if (scritto) s.Scrive(frase); else s.Dice("Ehi Ghiotto, " + frase, wake: true);
            NonChiuso(s, frase);
            Assert.True(s.UltimaRisposta == NonCapito, $"\"{frase}\" ({(scritto ? "scritto" : "col nome")}) -> {s.UltimaRisposta}\n{s}");
            s.Passano(3);
            if (scritto) s.Scrive("sì"); else s.Dice("sì", wake: false);
            Assert.DoesNotContain("cancellat", s.UltimaRisposta);
            Assert.Equal(new[] { "dentista", "notaio" }, Titoli(s));
        }
    }

    /// <summary>Il giorno detto come si dice un giorno resta la risposta: solo il saluto non lo e'.</summary>
    [Theory]
    [InlineData("domani")] [InlineData("quello di domani")]
    public void Quale_IlGiornoDettoDavvero_ValeComePrima(string frase)
    {
        using var s = DopoQuale();
        s.Dice(frase, wake: false);
        Assert.True(s.UltimaRisposta == "Cancello il dentista di domani alle 10?", s.ToString());
    }

    /// <summary>Col no davanti resta un no, come prima: non se ne cancella nessuno e la domanda e' chiusa.</summary>
    [Theory]
    [InlineData("no arrivederci")] [InlineData("no, arrivederci")] [InlineData("no buonanotte")] [InlineData("no vado a letto")]
    public void Quale_NoEUnSaluto_RestaUnNo(string frase)
    {
        foreach (var modo in new[] { "sentito", "col nome", "scritto" })
        {
            using var s = DopoQuale();
            if (modo == "scritto") s.Scrive(frase); else s.Dice(modo == "col nome" ? "Ehi Ghiotto, " + frase : frase, wake: modo == "col nome");
            Assert.True(s.UltimaRisposta == "Va bene. Ti serve altro?", $"\"{frase}\" ({modo}) -> {s.UltimaRisposta}\n{s}");
            Assert.False(s.Cervello.AspettaParole, s.ToString());
            Assert.Equal(new[] { "dentista", "notaio" }, Titoli(s));
        }
    }

    /// <summary>"... giusto?" -> "no, arrivederci": il saluto non e' la correzione (non diventa il titolo: "alle 11 hai
    /// arrivederci: giusto?"; ne' il giorno: "Domani alle 11 hai a: giusto?"). Resta un no, e non si segna niente.</summary>
    [Theory]
    [InlineData("no arrivederci")] [InlineData("no, arrivederci")] [InlineData("no buonanotte")] [InlineData("no vado a letto")]
    [InlineData("no a dopo")] [InlineData("no ci vediamo")] [InlineData("no, a domani")] [InlineData("anzi a domani")] [InlineData("scusa arrivederci")]
    public void Giusto_NoEUnSaluto_IlSalutoNonELaCorrezione(string frase)
    {
        foreach (var modo in new[] { "sentito", "col nome", "scritto" })
        {
            using var s = new Simulatore();
            s.Dice("Ehi Ghiotto, segna il notaio giovedì alle 11", wake: true);
            Assert.True(s.UltimaRisposta == "Giovedì 17 dicembre alle 11 devi andare dal notaio: giusto?", s.ToString());
            s.Passano(3);
            if (modo == "scritto") s.Scrive(frase); else s.Dice(modo == "col nome" ? "Ehi Ghiotto, " + frase : frase, wake: modo == "col nome");
            NonChiuso(s, frase);
            // non e' una proposta nuova col saluto dentro
            Assert.True(!s.UltimaRisposta.Contains("giusto?"), $"\"{frase}\" ({modo}) -> {s.UltimaRisposta}\n{s}");
            Assert.True(s.UltimaRisposta is "Forse ho capito male, ripetimelo: che appuntamento è?" or NonCapito, $"\"{frase}\" ({modo}) -> {s.UltimaRisposta}\n{s}");
            Assert.Empty(s.Arch.Tutti());
        }
    }

    /// <summary>La correzione vera dopo il no vale come prima.</summary>
    [Fact]
    public void Giusto_LaCorrezioneVera_ValeComePrima()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, segna il notaio giovedì alle 11", wake: true);
        s.Passano(3);
        s.Dice("no, il dentista", wake: false);
        Assert.True(s.UltimaRisposta == "Giovedì 17 dicembre alle 11 devi andare dal dentista: giusto?", s.ToString());
        s.Passano(3);
        s.Dice("no, domani", wake: false);
        Assert.True(s.UltimaRisposta == "Domani alle 11 devi andare dal dentista: giusto?", s.ToString());
    }

    /// <summary>Dopo le mail trovate ("Se vuoi che restringa il campo...") un saluto non e' una parola con cui restringere:
    /// non rifa' la ricerca ("Con anche "arrivederci" non trovo niente"), non chiude. Sentito senza il nome la domanda resta.</summary>
    [Theory]
    [MemberData(nameof(SalutiConDomanda))]
    public void Restringi_UnSalutoNonEUnaParolaDaCercare(string frase)
    {
        foreach (var modo in new[] { "sentito", "col nome", "scritto" })
        {
            using var s = new Simulatore();
            s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
            Assert.Contains("Se vuoi che restringa il campo", s.UltimaRisposta);
            int cercate = s.Posta.Cercate.Count;
            s.Passano(3);
            if (modo == "scritto") s.Scrive(frase); else s.Dice(modo == "col nome" ? "Ehi Ghiotto, " + frase : frase, wake: modo == "col nome");
            NonChiuso(s, frase);
            Assert.True(s.UltimaRisposta == NonCapito, $"\"{frase}\" ({modo}) -> {s.UltimaRisposta}\n{s}");
            Assert.Equal(cercate, s.Posta.Cercate.Count);
            if (modo != "sentito") continue;
            // la domanda e' ancora li': una parola detta dopo restringe
            Assert.True(s.Cervello.AspettaParole, s.ToString());
            s.Passano(3);
            s.Dice("rimborso", wake: false);
            Assert.True(s.Posta.Cercate.Count > cercate, s.ToString());
        }
    }

    // ============================================================ scritte nella barra: si cercano nel computer
    static readonly string[] ScritteDaCercare = { "perfetto", "arrivederci", "certo", "esatto", "bravo", "buonanotte", "va bene", "ciao", "a dopo", "a domani", "bravissimo", "ci vediamo" };
    public static IEnumerable<object[]> DaCercare() => ScritteDaCercare.Select(f => new object[] { f });

    /// <summary>Un file si chiama cosi': scrivendo la parola (senza "cerca" davanti) lo trova.</summary>
    [Theory]
    [MemberData(nameof(DaCercare))]
    public void ParolaTolta_Scritta_TrovaIlFile(string parola)
    {
        var pc = new ComputerConFile(ScritteDaCercare);
        using var s = new Simulatore();
        s.Cervello.Computer = pc;
        s.Scrive(parola);
        Assert.Contains(parola, pc.Chiesti);
        Assert.True(s.Azioni.Last().File is { Count: 1 }, $"\"{parola}\" scritto non ha trovato il file -> {s.UltimaRisposta}");
        Assert.Contains("Ho trovato una cosa", s.UltimaRisposta);
        Assert.EndsWith("Vuoi che la apra?", s.UltimaRisposta);
        NonChiuso(s, parola);
    }

    [Theory]
    [MemberData(nameof(DaCercare))]
    public void ParolaTolta_ScrittaDopoTiServeAltro_TrovaIlFile(string parola)
    {
        var pc = new ComputerConFile(ScritteDaCercare);
        using var s = DopoServeAltroScritto(pc);
        s.Scrive(parola);
        Assert.Contains(parola, pc.Chiesti);
        Assert.True(s.Azioni.Last().File is { Count: 1 }, $"\"{parola}\" scritto non ha trovato il file -> {s.UltimaRisposta}");
        NonChiuso(s, parola);
    }

    /// <summary>Nessun file con quel nome: la ricerca si fa lo stesso, poi risponde come una frase qualunque (mai chiudendo).</summary>
    [Theory]
    [InlineData("perfetto", "Ok! Ti serve altro?", "Dimmi!")] [InlineData("certo", "Ok! Ti serve altro?", "Dimmi!")]
    [InlineData("esatto", "Ok! Ti serve altro?", "Dimmi!")] [InlineData("bravo", Prego, Prego)]
    [InlineData("arrivederci", NonCapito, NonCapito)] [InlineData("buonanotte", NonCapito, NonCapito)] [InlineData("a dopo", NonCapito, NonCapito)]
    public void ParolaTolta_Scritta_SenzaFile(string parola, string senzaDomanda, string dopoServeAltro)
    {
        var pc = new ComputerConFile("bolletta");
        using (var s = new Simulatore())
        {
            s.Cervello.Computer = pc;
            s.Scrive(parola);
            Assert.Contains(parola, pc.Chiesti);
            Assert.Equal(senzaDomanda, s.UltimaRisposta);
            NonChiuso(s, parola);
        }
        pc.Chiesti.Clear();
        using (var s = DopoServeAltroScritto(pc))
        {
            s.Scrive(parola);
            Assert.Contains(parola, pc.Chiesti);
            Assert.Equal(dopoServeAltro, s.UltimaRisposta);
            NonChiuso(s, parola);
        }
    }

    /// <summary>A voce no: per cercare nel computer ci vuole "cerca" o "trova", anche se il file c'e'.</summary>
    [Theory]
    [InlineData("perfetto")] [InlineData("arrivederci")] [InlineData("certo")]
    public void ParolaTolta_AVoce_NonCercaNelComputer(string parola)
    {
        var pc = new ComputerConFile(ScritteDaCercare);
        using (var s = new Simulatore()) { s.Cervello.Computer = pc; s.Dice("Ehi Ghiotto, " + parola, wake: true); }
        using (var s = DopoServeAltro(pc)) { s.Dice(parola, wake: false); }
        Assert.Empty(pc.Chiesti);
    }

    /// <summary>Le parole che chiudono restano comandi anche scritte e anche se un file si chiama cosi'.</summary>
    [Theory]
    [InlineData("basta", ADopo)] [InlineData("niente", ADopo)] [InlineData("a posto", ADopo)] [InlineData("no grazie", ADopo)]
    [InlineData("grazie", Prego)] [InlineData("vai a dormire", ADopo)]
    public void ParolaCheChiude_Scritta_NonSiCerca(string parola, string atteso)
    {
        var pc = new ComputerConFile("basta", "niente", "a posto", "no grazie", "grazie", "vai a dormire");
        using var s = DopoServeAltroScritto(pc);
        s.Scrive(parola);
        Assert.Equal(atteso, s.UltimaRisposta);
        Assert.Empty(pc.Chiesti);
    }

    /// <summary>Con un tasto filtro acceso quello che si scrive si cerca li': anche "perfetto" e "arrivederci", che non sono piu' comandi.</summary>
    [Theory]
    [InlineData("perfetto")] [InlineData("arrivederci")] [InlineData("certo")] [InlineData("bravo")] [InlineData("buonanotte")]
    public void ParolaTolta_ScrittaColTastoFiltro_SiCercaLi(string parola)
    {
        var pc = new ComputerConFile(ScritteDaCercare);
        using var s = new Simulatore();
        s.Cervello.Computer = pc;
        s.Cervello.FiltroCerca = "file";
        s.Scrive(parola);
        Assert.Contains(parola, pc.Chiesti);
        Assert.Equal("file", pc.Filtri.Last());
        Assert.True(s.Azioni.Last().File is { Count: 1 }, s.UltimaRisposta);
    }

    [Theory]
    [InlineData("perfetto")] [InlineData("certo")] [InlineData("esatto")] [InlineData("bravo")] [InlineData("arrivederci")] [InlineData("buonanotte")]
    [InlineData("a domani")] [InlineData("va bene")] [InlineData("ciao")]
    public void ComandoChiaro_LeParoleTolteNonSonoComandi(string parola)
    {
        using var s = new Simulatore();
        Assert.False(s.Cervello.ComandoChiaro(parola), parola);
        using var dopo = DopoServeAltroScritto();
        Assert.False(dopo.Cervello.ComandoChiaro(parola), parola + " (dopo Ti serve altro?)");
    }

    [Theory]
    [InlineData("no")] [InlineData("no grazie")] [InlineData("basta")] [InlineData("grazie")] [InlineData("niente")] [InlineData("vai a dormire")]
    [InlineData("nasconditi")] [InlineData("sì")]
    public void ComandoChiaro_LeChiusureRestanoComandi(string parola)
    {
        using var dopo = DopoServeAltroScritto();
        Assert.True(dopo.Cervello.ComandoChiaro(parola), parola);
    }

    // ============================================================ il classificatore non fa rientrare le parole tolte
    [Theory]
    [InlineData("buonanotte")] [InlineData("arrivederci")] [InlineData("ciao")] [InlineData("a domani")] [InlineData("a dopo")]
    [InlineData("ok")] [InlineData("va bene")] [InlineData("certo")] [InlineData("perfetto")] [InlineData("esatto")] [InlineData("bravo")]
    [InlineData("tutto bene")] [InlineData("ho finito")] [InlineData("ok ciao")]
    public void ClassificatoreDiceDormi_LaParolaToltaNonChiude(string frase)
    {
        foreach (var conNome in new[] { false, true })
        {
            using var s = DopoServeAltro();
            s.Cervello.Classificatore = _ => ("DORMI", 0.97f);
            s.Dice(conNome ? "Ehi Ghiotto, " + frase : frase, wake: conNome);
            NonChiuso(s, frase + (conNome ? " (col nome)" : ""));
        }
        using var solo = new Simulatore();
        solo.Cervello.Classificatore = _ => ("DORMI", 0.97f);
        solo.Dice("Ehi Ghiotto, " + frase, wake: true);
        NonChiuso(solo, frase + " (col nome, niente aperto)");
    }

    [Theory]
    [InlineData("basta")] [InlineData("a posto")] [InlineData("sono a posto")] [InlineData("niente")] [InlineData("no grazie")]
    [InlineData("vai a dormire")] [InlineData("dormi")] [InlineData("vai pure")] [InlineData("grazie basta così")]
    public void ClassificatoreDiceDormi_LaChiusuraChiude(string frase)
    {
        using var s = DopoServeAltro();
        s.Cervello.Classificatore = _ => ("DORMI", 0.97f);
        s.Dice(frase, wake: false);
        Chiuso(s, frase);
    }

    [Theory]
    [InlineData("SALUTO")] [InlineData("GRAZIE")] [InlineData("NO")] [InlineData("SI")] [InlineData("IMPEGNI")] [InlineData("APP")] [InlineData("ALTRO")]
    public void QualunqueCosaDicaIlClassificatore_IlSalutoNonChiude(string intento)
    {
        foreach (var frase in new[] { "arrivederci", "buonanotte", "a domani", "ci vediamo", "a dopo" })
        {
            using var s = DopoServeAltro();
            s.Cervello.Classificatore = _ => (intento, 0.97f);
            s.Dice(frase, wake: false);
            NonChiuso(s, $"{frase} ({intento})");
            Assert.Empty(s.Arch.Tutti());
        }
    }

    // ============================================================ le regole, da sole
    [Theory]
    [InlineData("arrivederci")] [InlineData("buonanotte")] [InlineData("a domani")] [InlineData("a dopo")] [InlineData("ci vediamo")]
    [InlineData("ci vediamo domani")] [InlineData("ciao ciao")] [InlineData("buona giornata")] [InlineData("vado a letto")] [InlineData("esco")]
    [InlineData("è tutto")] [InlineData("va bene a domani")] [InlineData("Ehi Ghiotto, arrivederci")] [InlineData("buonanotte a tutti")]
    public void Interprete_IlSalutoERiconosciutoMaNonEUnComando(string frase)
    {
        var ora = new DateTime(2026, 12, 15, 10, 0, 0);
        var c = Interprete.Capisci(frase, ora);
        Assert.Equal(Tipo.NonCapito, c.Tipo);
        Assert.Equal(Interprete.Saluto, c.Argomento);
        // ...e il classificatore non lo cambia, qualunque cosa pensi
        foreach (var intento in new[] { "DORMI", "SALUTO", "IMPEGNI", "GRAZIE", "SI", "NO", "APP", "MAIL" })
        {
            var k = Interprete.Capisci(frase, ora, intento, 0.99f);
            Assert.True(k.Tipo == Tipo.NonCapito && k.Argomento == Interprete.Saluto, $"\"{frase}\" con {intento} -> {k.Tipo}");
        }
    }

    [Theory]
    [InlineData("grazie, a domani")] [InlineData("grazie arrivederci")] [InlineData("grazie mille a dopo")] [InlineData("arrivederci grazie")]
    [InlineData("buonanotte grazie")] [InlineData("no grazie, ci vediamo")] [InlineData("basta così")] [InlineData("vai a dormire")]
    [InlineData("non mi serve niente")] [InlineData("a posto così")] [InlineData("nient'altro")] [InlineData("zitto")]
    public void Interprete_ConUnaParolaCheChiudeOUnComando_RestaDormi(string frase) =>
        Assert.Equal(Tipo.Dormi, Interprete.Capisci(frase, new DateTime(2026, 12, 15, 10, 0, 0)).Tipo);

    [Theory]
    [InlineData("no", true)] [InlineData("no grazie", true)] [InlineData("niente", true)] [InlineData("nient'altro", true)] [InlineData("nulla", true)]
    [InlineData("basta", true)] [InlineData("basta così", true)] [InlineData("a posto", true)] [InlineData("apposto", true)]
    [InlineData("sono a posto", true)] [InlineData("grazie", true)] [InlineData("va bene grazie", true)] [InlineData("ti ringrazio", true)]
    [InlineData("non mi serve altro", true)] [InlineData("Ehi Ghiotto, no", true)]
    [InlineData("arrivederci", false)] [InlineData("buonanotte", false)] [InlineData("a domani", false)] [InlineData("bravo", false)]
    [InlineData("certo", false)] [InlineData("esatto", false)] [InlineData("perfetto", false)] [InlineData("ok", false)] [InlineData("va bene", false)]
    [InlineData("ciao", false)] [InlineData("a dopo", false)] [InlineData("ci vediamo", false)] [InlineData("notaio", false)] [InlineData("il posto", false)]
    public void HaParolaCheChiude(string frase, bool atteso) => Assert.Equal(atteso, Interprete.HaParolaCheChiude(frase));

    /// <summary>Il "fiuto" del classificatore per DORMI vale solo con un ordine o con una parola che chiude.</summary>
    [Theory]
    [InlineData("buonanotte", false)] [InlineData("ciao", false)] [InlineData("ok", false)] [InlineData("va bene", false)] [InlineData("tutto bene", false)]
    [InlineData("ho finito", false)] [InlineData("buona notte", false)]
    [InlineData("sono a posto", true)] [InlineData("siamo a posto", true)] [InlineData("puoi andare", true)] [InlineData("adesso basta", true)]
    [InlineData("riposati un po'", true)] [InlineData("per me niente", true)]
    public void Interprete_DormiDalClassificatore(string frase, bool dorme) =>
        Assert.Equal(dorme, Interprete.Capisci(frase, new DateTime(2026, 12, 15, 10, 0, 0), "DORMI", 0.99f).Tipo == Tipo.Dormi);
}
