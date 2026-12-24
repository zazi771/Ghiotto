using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>Chiesto dall'utente il 23 dicembre: "perche' se scrivo jk non mi trova nulla, devo scrivere jkl" e poi "con filtro
/// attivo fai cercare gia' dalla prima lettera". Senza tasti accesi quello che si scrive si cerca da DUE lettere (prima tre;
/// con una sola si vedono solo le cose usate di recente, e quelle le mostra l'app); con un tasto acceso gia' dalla PRIMA.</summary>
public class RicercaCortaTests
{
    /// <summary>Un computer finto che fa come il motore: trova i nomi con una parola che comincia come quello che si cerca.</summary>
    sealed class PcIniziali : ICercaFile
    {
        public readonly List<string> Chiesti = new(), Filtri = new();
        public string Filtro { get; set; } = "";
        public bool Qualunque;      // risponde sempre con tutto, anche se il nome non c'entra (i "simili" del motore)
        static readonly string[] Nomi = { "jkl prova.txt", "Lettera JK Rowling.docx", "jolly.png", "vacanze.jpg" };
        public RisultatoFile? Cerca(string testo, int max = 20)
        {
            Chiesti.Add(testo); Filtri.Add(Filtro);
            var t = Testo.Normalizza(testo).Trim();
            var v = Nomi.Where(n => Qualunque || Testo.Normalizza(Path.GetFileNameWithoutExtension(n)).Split(' ').Any(w => w.StartsWith(t)))
                .Select(n => new FileTrovato("file", n, @"C:\Users\Mario\Documents\" + n, @"C:\Users\Mario\Documents", new DateTime(2026, 11, 20), @"C:\Users\Mario\Documents\" + n, Punti: 200)).ToList();
            return new(v, "", true);
        }
        public void Aperto(string percorso) { }
    }

    static (Simulatore s, PcIniziali pc) Nuovo(string tasto = "")
    {
        var s = new Simulatore();
        var pc = new PcIniziali();
        s.Cervello.Computer = pc; s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        if (tasto.Length > 0) { s.Conv.FiltroCambiato(tasto, barraVuota: false).Wait(); s.Conv.Finito().Wait(); }
        return (s, pc);
    }
    const string Simili = "Non ho trovato la parola esatta";

    [Fact]
    public void LeSoglie() { Assert.Equal(2, Cervello.MinLettereCerca); Assert.Equal(1, Cervello.MinLettereConFiltro); }

    // ------------------------------------------------------------------ senza tasti accesi: da due lettere
    [Theory]
    [InlineData("jk", 2)]
    [InlineData("JK", 2)]
    [InlineData("jo", 1)]
    [InlineData("va", 1)]
    public void SenzaTasti_DueLettere_SiCercanoNelComputer(string scritto, int quante)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Scrive(scritto);
            Assert.Equal(new[] { scritto }, pc.Chiesti);
            Assert.Equal(quante, s.Azioni[^1].File?.Count);
            Assert.DoesNotContain(Simili, s.UltimaRisposta);      // il nome comincia proprio cosi': non sono "simili"
        }
    }

    [Theory]
    [InlineData("j")]
    [InlineData("v")]
    [InlineData("a")]
    [InlineData("7")]
    public void SenzaTasti_UnaLetteraSola_NonSiCerca(string scritto)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Scrive(scritto);
            Assert.Empty(pc.Chiesti);
            Assert.DoesNotContain(s.Azioni, a => a.File is { Count: > 0 });
        }
    }

    /// <summary>Due lettere che non trovano niente: resta la risposta di prima, senza elenchi.</summary>
    [Fact]
    public void SenzaTasti_DueLettereCheNonTrovano_NienteElenco()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Scrive("xq");
            Assert.Equal(new[] { "xq" }, pc.Chiesti);
            Assert.DoesNotContain(s.Azioni, a => a.File is { Count: > 0 });
            Assert.StartsWith("Scusa, non ho capito", s.UltimaRisposta);
        }
    }

    /// <summary>"sì" e "no" restano risposte, con o senza tasti: non si cercano.</summary>
    [Theory]
    [InlineData("sì", "")]
    [InlineData("si", "")]
    [InlineData("no", "")]
    [InlineData("sì", "foto")]
    [InlineData("no", "foto")]
    [InlineData("no", "email")]
    public void LeRisposteCorte_NonSiCercano(string scritto, string tasto)
    {
        var (s, pc) = Nuovo(tasto);
        using (s)
        {
            s.Scrive(scritto);
            Assert.Empty(pc.Chiesti);
            Assert.Empty(s.Posta.Cercate);
        }
    }

    /// <summary>Il motore ha risposto con cose che non cominciano cosi' (i suoi "simili"): si dice, anche per due lettere.</summary>
    [Fact]
    public void DueLettere_SeIlNomeNonCominciaCosi_SonoSimili()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            pc.Qualunque = true;
            s.Scrive("zz");
            Assert.StartsWith(Simili, s.UltimaRisposta);
        }
    }

    // ------------------------------------------------------------------ con un tasto acceso: dalla prima lettera
    [Theory]
    [InlineData("foto", "j", 3)]
    [InlineData("app", "j", 3)]
    [InlineData("cartelle", "v", 1)]
    [InlineData("file", "l", 1)]
    [InlineData("video", "r", 1)]
    [InlineData("musica", "p", 1)]
    [InlineData("foto", "a", 0)]
    public void ConUnTasto_UnaLetteraSola_SiCercaLi(string tasto, string lettera, int quante)
    {
        var (s, pc) = Nuovo(tasto);
        using (s)
        {
            s.Scrive(lettera);
            Assert.Equal(new[] { lettera }, pc.Chiesti);
            Assert.Equal(tasto, pc.Filtri[^1]);
            if (quante > 0)
            {
                Assert.Equal(quante, s.Azioni[^1].File?.Count);
                Assert.DoesNotContain(Simili, s.UltimaRisposta);
            }
            else Assert.StartsWith("Non ho trovato niente", s.UltimaRisposta);
        }
    }

    /// <summary>Tasto Email: anche una lettera sola va nella posta, comprese quelle che in una frase sono parole vuote ("a", "e").</summary>
    [Theory]
    [InlineData("j")]
    [InlineData("p")]
    [InlineData("a")]
    [InlineData("e")]
    public void ConIlTastoEmail_UnaLetteraSola_CercaNellaPosta(string lettera)
    {
        var (s, pc) = Nuovo("email");
        using (s)
        {
            s.Scrive(lettera);
            Assert.Empty(pc.Chiesti);
            Assert.Equal(lettera, Assert.Single(s.Posta.Cercate).Trim('"'));
            Assert.DoesNotContain("Che mail cerchi", s.UltimaRisposta);
        }
    }

    /// <summary>Tasto Calendario: una o due lettere trovano gli appuntamenti con una parola del titolo che comincia cosi'
    /// (prima sotto le tre lettere valeva solo la parola intera), anche mentre si scrive.</summary>
    [Theory]
    [InlineData("d", 1)]
    [InlineData("de", 1)]
    [InlineData("v", 1)]
    [InlineData("di", 0)]      // "dicembre" e' il giorno, non il titolo: con una o due lettere conta solo il titolo
    [InlineData("z", 0)]
    public void ConIlTastoCalendario_UnaODueLettere_SonoLInizioDiUnaParolaDelTitolo(string scritto, int quanti)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Cervello.Classificatore = null;
            s.Dice("Ehi Ghiotto, segna la visita dal dentista il 28 dicembre alle cinque del pomeriggio", wake: true);
            s.Dice("sì", wake: false);
            s.Conv.FiltroCambiato("calendario", barraVuota: false).Wait(); s.Conv.Finito().Wait();
            Assert.Equal(quanti, s.Cervello.CercaAppuntamenti(scritto).Count);      // mentre si scrive
            s.Scrive(scritto);                                                       // con Invio
            Assert.Empty(pc.Chiesti);
            if (quanti > 0) Assert.True(s.Azioni[^1].Appuntamenti is { Count: 1 }, s.ToString());
            else Assert.Equal("Non ho trovato niente nel calendario.", s.UltimaRisposta);
        }
    }

    /// <summary>Le ricerche di tre lettere o piu' nel calendario restano com'erano: titolo o giorno.</summary>
    [Fact]
    public void ConIlTastoCalendario_TreLettere_ComePrima()
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.Cervello.Classificatore = null;
            s.Dice("Ehi Ghiotto, segna la visita dal dentista il 28 dicembre alle cinque del pomeriggio", wake: true);
            s.Dice("sì", wake: false);
            Assert.Single(s.Cervello.CercaAppuntamenti("den"));
            Assert.Single(s.Cervello.CercaAppuntamenti("dic"));
            Assert.Single(s.Cervello.CercaAppuntamenti("28"));
            Assert.Empty(s.Cervello.CercaAppuntamenti("29"));
        }
    }
}
