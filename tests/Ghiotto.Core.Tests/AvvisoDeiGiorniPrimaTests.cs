using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// L'avviso dei giorni prima (chiesto dal papa': "che Ghiotto lo avvisi a partire da 3 giorni prima di un appuntamento, ogni
/// giorno"). Deciso dall'utente: all'accensione, insieme al saluto con gli impegni di oggi (e la mattina alle 9 se il computer
/// resta acceso); bussa finche' non gli si risponde, come il promemoria di mezz'ora prima; gli impegni che si ripetono ogni
/// giorno o ogni settimana no, quelli di ogni mese e di ogni anno si'.
/// Oggi e' mercoledi' 23 dicembre 2026.
/// </summary>
public class AvvisoDeiGiorniPrimaTests
{
    const string Bravo = "Bravo! Allora a dopo!";
    const string Dentista = "Ti ricordo che domani hai un impegno: alle 10 dal dentista.";
    static readonly DateTime Mattina = new(2026, 12, 23, 8, 0, 0);

    /// <summary>La casa del papa': il simulatore, la sveglia che gira ogni 15 secondi e il tempo che passa davvero (gli otto
    /// secondi tra un "toc toc" e l'altro).</summary>
    sealed class Casa : IDisposable
    {
        public readonly Simulatore S;
        public Sveglia Sv;
        readonly List<(DateTime quando, TaskCompletionSource t)> attese = new();
        public bool InMezzo = true;      // come nell'app: l'avviso non si mette in mezzo a una conversazione

        public Casa(DateTime? adesso = null)
        {
            S = new Simulatore(adesso ?? Mattina);
            S.Attesa = d =>
            {
                if (d < TimeSpan.FromSeconds(8)) return Task.CompletedTask;
                var t = new TaskCompletionSource(); attese.Add((S.Adesso + d, t)); return t.Task;
            };
            Sv = NuovaSveglia(S.Cervello);
        }
        Sveglia NuovaSveglia(Cervello c) => new(S.Arch, S.Imp, c, () => S.Adesso)
        {
            Occupato = () => S.Conv.Parlando,
            Impegnato = () => InMezzo && (S.Conv.InPiedi || S.Conv.InAttesaDiRisposta),
        };
        public void Dispose() => S.Dispose();

        public Appuntamento Impegno(string titolo, int traGiorni, int ora, int minuti = 0)
        {
            var a = new Appuntamento { Titolo = titolo, Inizio = S.Adesso.Date.AddDays(traGiorni).AddHours(ora).AddMinutes(minuti) };
            S.Arch.Salva(a);
            return a;
        }

        /// <summary>Cancella un impegno (come fa Ghiotto: lo segna cancellato).</summary>
        public void Cancella(string titolo)
        {
            foreach (var a in S.Arch.Tutti().Where(a => a.Titolo == titolo)) { a.Cancellato = true; S.Arch.Salva(a); }
        }

        /// <summary>Un giro della sveglia: quello che decide lo fa fare al gatto, come l'app.</summary>
        public List<Evento> Giro()
        {
            var ev = Sv.Tick();
            foreach (var e in ev)
                switch (e)
                {
                    case EventoPromemoria p:
                        if (!S.Imp.GattoVisibile) { S.Imp.GattoVisibile = true; S.Conv.Ricomparso(); }
                        _ = S.Conv.Promemoria(p); break;
                    case EventoMattino m: _ = S.Conv.Rispondi(m.Domanda, avviso: true); break;
                    case EventoPreavviso a:
                        if (!S.Imp.GattoVisibile) { S.Imp.GattoVisibile = true; S.Conv.Ricomparso(); }
                        _ = S.Conv.Preavviso(a); break;
                }
            S.Conv.Finito().Wait();
            return ev;
        }
        void Scocca()
        {
            foreach (var x in attese.Where(x => x.quando <= S.Adesso).ToList()) { attese.Remove(x); x.t.SetResult(); }
            S.Conv.Tick(); S.Conv.Finito().Wait();
        }
        /// <summary>Passano i secondi, uno alla volta (la sveglia gira ogni 15).</summary>
        public Casa Passa(int secondi)
        {
            for (int i = 0; i < secondi; i++)
            {
                S.Adesso = S.Adesso.AddSeconds(1);
                Scocca();
                if (S.Adesso.Second % 15 == 0) Giro();
            }
            return this;
        }
        /// <summary>Arriva a un'ora col computer acceso: la sveglia gira ogni cinque minuti (e all'ora detta).</summary>
        public Casa Alle(DateTime quando)
        {
            while (S.Adesso < quando)
            {
                var poi = S.Adesso.AddMinutes(5);
                S.Adesso = poi < quando ? poi : quando;
                Scocca();
                Giro();
            }
            return this;
        }
        /// <summary>Il computer viene sospeso e risvegliato a quell'ora: nel frattempo la sveglia non gira.</summary>
        public Casa SospesoFinoAlle(int ora, int minuti = 0, int giorni = 0)
        {
            S.Adesso = Mattina.Date.AddDays(giorni).AddHours(ora).AddMinutes(minuti);
            Scocca();
            Giro();
            return this;
        }
        public Casa Alle(int ora, int minuti = 0, int giorni = 0) => Alle(Mattina.Date.AddDays(giorni).AddHours(ora).AddMinutes(minuti));

        public int Bussate => S.Registro.Count(r => r == "[toc toc]");
        public int Avvisi => S.Detto.Count(d => d.StartsWith("Ti ricordo che"));
        public bool Bussa => S.Conv.PromemoriaInCorso;
        public bool Sentito => S.Cervello.PreavvisoFatto(DateOnly.FromDateTime(S.Adesso));
        /// <summary>Si spegne e si riaccende il computer: Ghiotto riparte da capo, l'archivio e' quello di prima.</summary>
        public Cervello Riacceso()
        {
            var c = new Cervello(S.Arch, S.Imp, S.Posta, () => S.Adesso) { Caso = _ => 0 };
            Sv = NuovaSveglia(c);
            return c;
        }
        public override string ToString() => "\n" + S;
    }

    /// <summary>Acceso alle 8 con il dentista domani alle 10: ha bussato, l'ha detto e aspetta.</summary>
    static Casa Bussando(DateTime? adesso = null)
    {
        var c = new Casa(adesso);
        c.Impegno("dentista", 1, 10);
        c.Giro();
        Assert.True(c.Bussa && c.S.UltimaRisposta == Dentista && c.Bussate == 1, "all'accensione doveva bussare e dire l'avviso" + c);
        return c;
    }

    // ------------------------------------------------------------ la frase
    [Fact]
    public void Frase_Domani()
    {
        using var c = new Casa();
        c.Impegno("dentista", 1, 10);
        Assert.Equal(Dentista, c.S.Cervello.TestoPreavviso(c.S.Adesso));
    }

    [Fact]
    public void Frase_Dopodomani()
    {
        using var c = new Casa();
        c.Impegno("oculista", 2, 9);
        Assert.Equal("Ti ricordo che dopodomani hai un impegno: alle 9 dall'oculista.", c.S.Cervello.TestoPreavviso(c.S.Adesso));
    }

    [Fact]
    public void Frase_TraTreGiorni_DiceIlGiorno()
    {
        using var c = new Casa();
        c.Impegno("barbiere", 3, 11);
        Assert.Equal("Ti ricordo che tra tre giorni, sabato 26 dicembre, hai un impegno: alle 11 dal barbiere.", c.S.Cervello.TestoPreavviso(c.S.Adesso));
    }

    [Fact]
    public void Frase_TuttiETreIGiorni_InOrdine()
    {
        using var c = new Casa();
        c.Impegno("barbiere", 3, 11);
        c.Impegno("notaio", 2, 16);
        c.Impegno("dentista", 1, 10);
        c.Impegno("oculista", 2, 9);
        Assert.Equal("Ti ricordo che domani hai un impegno: alle 10 dal dentista. Dopodomani hai 2 impegni: alle 9 dall'oculista e alle 16 dal notaio. "
                   + "Tra tre giorni, sabato 26 dicembre, hai un impegno: alle 11 dal barbiere.", c.S.Cervello.TestoPreavviso(c.S.Adesso));
    }

    /// <summary>Oggi no (lo dice il saluto dell'accensione, e mezz'ora prima il promemoria); da quattro giorni in poi nemmeno.</summary>
    [Theory]
    [InlineData(0, 20)] [InlineData(4, 10)] [InlineData(5, 10)] [InlineData(30, 10)] [InlineData(-1, 10)]
    public void Frase_FuoriDaiTreGiorni_Niente(int traGiorni, int ora)
    {
        using var c = new Casa();
        c.Impegno("dentista", traGiorni, ora);
        Assert.Null(c.S.Cervello.TestoPreavviso(c.S.Adesso));
    }

    /// <summary>Tre giorni si contano sul calendario, non sulle ore: alle 23 di oggi, un impegno alle 7 di domani e' "domani";
    /// uno alle 23:30 di sabato e' ancora "tra tre giorni".</summary>
    [Fact]
    public void Frase_IGiorniSonoQuelliDelCalendario()
    {
        using var c = new Casa(new DateTime(2026, 12, 23, 23, 0, 0));
        c.Impegno("prelievo", 1, 7);
        c.Impegno("treno", 3, 23, 30);
        Assert.Equal("Ti ricordo che domani hai un impegno: alle 7 il prelievo. Tra tre giorni, sabato 26 dicembre, hai un impegno: alle 23 e mezza il treno.",
            c.S.Cervello.TestoPreavviso(c.S.Adesso));
    }

    [Fact]
    public void Frase_ImpegnoCancellato_Niente()
    {
        using var c = new Casa();
        c.Impegno("dentista", 1, 10);
        c.Cancella("dentista");
        Assert.Null(c.S.Cervello.TestoPreavviso(c.S.Adesso));
    }

    // ------------------------------------------------------------ all'accensione
    [Fact]
    public void Accensione_Bussa_LoDice_EContinuaABussare()
    {
        using var c = Bussando();
        int prima = c.Bussate;
        c.Passa(60);
        Assert.True(c.Bussate - prima >= 6, $"in un minuto ha bussato solo {c.Bussate - prima} volte" + c);
        Assert.True(c.Bussa && !c.Sentito && c.Avvisi == 1, "in un minuto senza risposta: bussa ancora, e l'avviso l'ha detto una volta sola" + c);
    }

    [Fact]
    public void Accensione_NienteNeiProssimiTreGiorni_NonBussa()
    {
        using var c = new Casa();
        c.Impegno("dentista", 4, 10);
        Assert.Empty(c.Giro());
        c.Passa(120);
        Assert.True(c.Bussate == 0 && c.S.Detto.Count == 0 && !c.Bussa, "non c'era niente da ricordare" + c);
    }

    [Fact]
    public void Accensione_SenzaImpegni_NonBussa()
    {
        using var c = new Casa();
        Assert.Empty(c.Giro());
        c.Passa(120);
        Assert.True(c.Bussate == 0 && c.S.Detto.Count == 0, c.ToString());
    }

    // ------------------------------------------------------------ "ho capito"
    public static IEnumerable<object[]> Chiare() => new[]
    {
        "sì", "sì sì", "sì grazie", "sì va bene", "ho capito", "Ho capito!", "capito", "ok ho capito", "va bene ho capito", "ho capito grazie",
        "sì ho capito", "lo so", "me lo ricordo", "sì lo so",
    }.Select(f => new object[] { f });

    [Theory]
    [MemberData(nameof(Chiare))]
    public void FraseChiara_SenzaIlNome_LoFerma(string frase)
    {
        using var c = Bussando();
        c.S.Dice(frase, wake: false);
        Assert.True(c.S.UltimaRisposta == Bravo && !c.Bussa && c.Sentito, $"\"{frase}\" doveva chiudere l'avviso" + c);
        int prima = c.Bussate;
        c.Passa(300);
        Assert.True(c.Bussate == prima && c.Avvisi == 1, $"dopo \"{frase}\" ha bussato o l'ha ridetto" + c);
    }

    /// <summary>Le parole che dice anche la televisione, sentite senza il nome, non bastano (come per il promemoria).</summary>
    [Theory]
    [InlineData("va bene")] [InlineData("ok")] [InlineData("certo")] [InlineData("perfetto")] [InlineData("grazie")] [InlineData("a posto")]
    [InlineData("basta")] [InlineData("hai ragione")] [InlineData("tranquillo")]
    public void ParolaGenerica_SenzaIlNome_NonLoFerma(string frase)
    {
        using var c = Bussando();
        int detto = c.S.Detto.Count;
        c.S.Dice(frase, wake: false);
        Assert.True(c.Bussa && !c.Sentito && c.S.Detto.Count == detto, $"\"{frase}\" senza il nome ha chiuso l'avviso (o lo ha fatto parlare)" + c);
    }

    [Theory]
    [InlineData("Ghiotto va bene")] [InlineData("ok Ghiotto")] [InlineData("Ghiotto ho capito")] [InlineData("va bene Ghiotto, grazie")]
    [InlineData("Ghiotto a posto")]
    public void ColNome_ValeTutto(string frase)
    {
        using var c = Bussando();
        c.S.Dice(frase, wake: true);
        Assert.True(c.S.UltimaRisposta == Bravo && !c.Bussa && c.Sentito, $"\"{frase}\" doveva chiudere l'avviso" + c);
    }

    [Theory]
    [InlineData("ok")] [InlineData("va bene")] [InlineData("ho capito")] [InlineData("capito")] [InlineData("sì")]
    public void Scritto_ValeTutto(string frase)
    {
        using var c = Bussando();
        c.S.Scrive(frase);
        Assert.True(c.S.UltimaRisposta == Bravo && !c.Bussa && c.Sentito, $"\"{frase}\" scritto doveva chiudere l'avviso" + c);
    }

    /// <summary>Sentito: per oggi basta, anche spegnendo e riaccendendo il computer. Domani si ricomincia.</summary>
    [Fact]
    public void Sentito_OggiNonSiRipete_NemmenoRiaccendendo()
    {
        using var c = Bussando();
        c.Impegno("barbiere", 3, 11);
        c.S.Dice("ho capito", wake: false);
        var riacceso = c.Riacceso();
        Assert.True(riacceso.PreavvisoFatto(DateOnly.FromDateTime(c.S.Adesso)), "riacceso, non ricordava di averlo gia' detto");
        Assert.DoesNotContain(c.Giro(), e => e is EventoPreavviso);
        c.Alle(15).Alle(20);
        Assert.True(c.Avvisi == 1, "l'ha ridetto lo stesso giorno" + c);
        // il giorno dopo, riacceso: adesso il barbiere e' dopodomani (il dentista e' oggi: lo dice il saluto)
        c.Riacceso();
        c.S.Adesso = Mattina.AddDays(1);
        c.Cancella("dentista");
        Assert.Equal("Ti ricordo che dopodomani hai un impegno: alle 11 dal barbiere.", c.Sv.Tick().OfType<EventoPreavviso>().Single().Testo);
    }

    // ------------------------------------------------------------ nessuno risponde
    [Fact]
    public void NessunoRisponde_LoRidiceOgniDueMinuti_ESmetteDopoUnQuartoDOra()
    {
        using var c = Bussando();
        c.Passa(14 * 60);
        Assert.True(c.Bussa, "dopo 14 minuti doveva bussare ancora" + c);
        Assert.True(c.Avvisi is >= 7 and <= 8, $"in 14 minuti l'ha detto {c.Avvisi} volte (una ogni due minuti)" + c);
        Assert.All(c.S.Detto, d => Assert.Equal(Dentista, d));
        c.Passa(90);
        int avvisi = c.Avvisi, bussate = c.Bussate;
        Assert.True(!c.Bussa && !c.Sentito, "dopo un quarto d'ora doveva smettere (senza darlo per sentito)" + c);
        c.Passa(20 * 60);
        Assert.True(c.Avvisi == avvisi && c.Bussate == bussate, "dopo aver smesso ha bussato o parlato ancora" + c);
    }

    /// <summary>Nessuno ha risposto: riprova ogni ora, finche' qualcuno risponde.</summary>
    [Fact]
    public void NessunoRisponde_RiprovaOgniOra()
    {
        using var c = Bussando(new DateTime(2026, 12, 23, 10, 0, 0));
        c.Passa(16 * 60);
        int avvisi = c.Avvisi;
        c.Alle(10, 59);
        Assert.True(c.Avvisi == avvisi && !c.Bussa, "prima che sia passata un'ora non riprova" + c);
        c.Alle(11, 0);
        Assert.True(c.Avvisi == avvisi + 1 && c.Bussa, "dopo un'ora doveva riprovare" + c);
        c.Passa(16 * 60);
        avvisi = c.Avvisi;
        c.Alle(12, 0);
        Assert.True(c.Avvisi == avvisi + 1 && c.Bussa, "dopo un'altra ora doveva riprovare ancora" + c);
        c.S.Dice("ho capito", wake: false);
        avvisi = c.Avvisi;
        c.Alle(13, 0).Alle(14, 0).Alle(18, 0);
        Assert.True(c.Avvisi == avvisi && !c.Bussa, "dopo \"ho capito\" non doveva riprovare" + c);
    }

    /// <summary>Acceso presto e nessuno risponde: riprova alle 9, non prima.</summary>
    [Fact]
    public void AccesoPresto_NessunoRisponde_RiprovaAlle9()
    {
        using var c = Bussando(new DateTime(2026, 12, 23, 6, 30, 0));
        c.Passa(16 * 60);
        int avvisi = c.Avvisi;
        c.Alle(7, 31).Alle(8, 0).Alle(8, 59);
        Assert.True(c.Avvisi == avvisi && !c.Bussa, "prima delle 9 non riprova" + c);
        c.Alle(9, 0);
        Assert.True(c.Avvisi == avvisi + 1 && c.Bussa, "alle 9 doveva riprovare" + c);
    }

    /// <summary>La sera non riprova: dalle 21 alle 9 del mattino dopo sta zitto.</summary>
    [Fact]
    public void NessunoRisponde_DiSeraNonRiprova_LaMattinaDopoAlle9Si()
    {
        using var c = Bussando(new DateTime(2026, 12, 23, 20, 30, 0));
        c.Passa(16 * 60);
        int avvisi = c.Avvisi;
        c.Alle(21, 30).Alle(22, 30).Alle(23, 59).Alle(3, 0, giorni: 1).Alle(5, 0, giorni: 1).Alle(8, 59, giorni: 1);
        Assert.True(c.Avvisi == avvisi && !c.Bussa, "di sera e di notte non doveva riprovare" + c);
        c.Alle(9, 0, giorni: 1);
        // (il dentista adesso e' oggi: lo dice il saluto dell'accensione, che qui e' la domanda "Sei pronto a sentirli?")
        Assert.True(c.S.UltimaRisposta.EndsWith("Sei pronto a sentirli?"), c.ToString());
    }

    // ------------------------------------------------------------ il computer resta acceso
    [Fact]
    public void RestaAcceso_LaMattinaDopoAlle9_LoRidice()
    {
        using var c = Bussando();
        c.Impegno("barbiere", 3, 11);
        c.Impegno("notaio", 4, 16);
        c.S.Dice("ho capito", wake: false);
        int avvisi = c.Avvisi;
        c.Alle(12).Alle(18).Alle(23);
        Assert.True(c.Avvisi == avvisi, "sentito: oggi non lo ridice" + c);
        // il giorno dopo il dentista e' oggi (ci pensa il saluto): lo tolgo per guardare solo l'avviso
        c.Cancella("dentista");
        c.Alle(5, 0, giorni: 1).Alle(7, 0, giorni: 1).Alle(8, 59, giorni: 1);
        Assert.True(c.Avvisi == avvisi && !c.Bussa, "prima delle 9 non lo dice" + c);
        c.Alle(9, 0, giorni: 1);
        Assert.True(c.Bussa && c.Avvisi == avvisi + 1, "la mattina dopo alle 9 doveva ridirlo" + c);
        Assert.Equal("Ti ricordo che dopodomani hai un impegno: alle 11 dal barbiere. Tra tre giorni, domenica 27 dicembre, hai un impegno: alle 16 dal notaio.", c.S.UltimaRisposta);
        c.S.Dice("sì", wake: false);
        Assert.True(c.S.UltimaRisposta == Bravo && !c.Bussa, c.ToString());
        // e il giorno dopo ancora: ogni giorno, finche' l'impegno non arriva
        avvisi = c.Avvisi;
        c.Alle(9, 0, giorni: 2);
        Assert.True(c.Bussa && c.Avvisi == avvisi + 1, "ogni giorno: anche il terzo" + c);
        Assert.Equal("Ti ricordo che domani hai un impegno: alle 11 dal barbiere. Dopodomani hai un impegno: alle 16 dal notaio.", c.S.UltimaRisposta);
    }

    // ------------------------------------------------------------ il computer sospeso e risvegliato
    /// <summary>Chi sospende il computer invece di spegnerlo non lo "accende" mai: il risveglio vale come un'accensione.</summary>
    [Fact]
    public void Risvegliato_LaMattinaDopo_LoDiceSubito_AnchePrimaDelle9()
    {
        using var c = Bussando();
        c.Impegno("barbiere", 3, 11);
        c.S.Dice("ho capito", wake: false);
        c.Cancella("dentista");
        int avvisi = c.Avvisi;
        c.Alle(22).SospesoFinoAlle(7, 30, giorni: 1);
        Assert.True(c.Bussa && c.Avvisi == avvisi + 1, "risvegliato alle 7 e mezza doveva dirlo subito" + c);
        Assert.Equal("Ti ricordo che dopodomani hai un impegno: alle 11 dal barbiere.", c.S.UltimaRisposta);
    }

    [Fact]
    public void Risvegliato_LoStessoGiorno_SeLAvevaGiaSentito_Niente()
    {
        using var c = Bussando();
        c.S.Dice("ho capito", wake: false);
        int avvisi = c.Avvisi, bussate = c.Bussate;
        c.Alle(9).SospesoFinoAlle(11).SospesoFinoAlle(15).SospesoFinoAlle(19);
        Assert.True(c.Avvisi == avvisi && c.Bussate == bussate && !c.Bussa, "gia' sentito: al risveglio non lo ridice" + c);
    }

    /// <summary>Nessuno aveva risposto: al risveglio riprova subito, senza aspettare che sia passata l'ora.</summary>
    [Fact]
    public void Risvegliato_LoStessoGiorno_SeNessunoAvevaRisposto_Riprova()
    {
        using var c = Bussando(new DateTime(2026, 12, 23, 10, 0, 0));
        c.Passa(16 * 60);
        int avvisi = c.Avvisi;
        c.SospesoFinoAlle(10, 40);
        Assert.True(c.Bussa && c.Avvisi == avvisi + 1, "risvegliato, doveva riprovare" + c);
    }

    /// <summary>Di notte il computer che si risveglia da solo (aggiornamenti) non fa bussare il gatto.</summary>
    [Fact]
    public void RisvegliatoDiNotte_NonBussa()
    {
        using var c = Bussando();
        c.Impegno("barbiere", 3, 11);
        c.S.Dice("ho capito", wake: false);
        c.Cancella("dentista");
        int avvisi = c.Avvisi, bussate = c.Bussate;
        c.Alle(22).SospesoFinoAlle(3, 0, giorni: 1);
        c.Passa(10 * 60);
        Assert.True(c.Avvisi == avvisi && c.Bussate == bussate && !c.Bussa, "alle 3 di notte non doveva bussare" + c);
    }

    // ------------------------------------------------------------ insieme al saluto dell'accensione
    /// <summary>Oggi ci sono impegni: all'accensione chiede "Sei pronto a sentirli?" e, dopo il si', dice quelli di oggi e poi
    /// quelli dei prossimi tre giorni. Ha appena risposto: non si rimette a bussare.</summary>
    [Fact]
    public void ConIlSaluto_DopoIlSi_DiceOggiEPoiIProssimiGiorni()
    {
        using var c = new Casa();
        c.Impegno("cena", 0, 20);
        c.Impegno("dentista", 1, 10);
        var ev = c.Giro();
        Assert.True(ev.Count == 1 && ev[0] is EventoMattino && c.S.UltimaRisposta.EndsWith("Sei pronto a sentirli?"), c.ToString());
        Assert.True(c.Bussate == 0 && !c.Bussa, "col saluto non bussa: fa la sua domanda" + c);
        c.S.Dice("sì", wake: false);
        Assert.Equal("Oggi hai un impegno: alle 20 cena. E ti ricordo che domani hai un impegno: alle 10 dal dentista. Ti serve altro?", c.S.UltimaRisposta);
        Assert.True(c.Sentito && !c.Bussa, "detto dopo il si': vale come sentito" + c);
        int detto = c.S.Detto.Count;
        c.S.Dice("no", wake: false);
        c.Passa(10 * 60);
        Assert.True(c.Bussate == 0 && c.Avvisi == 0 && c.S.Detto.Count == detto + 1, "dopo averlo detto col saluto non doveva bussare" + c);
    }

    /// <summary>Con WhatsApp acceso l'elenco di oggi finisce con una domanda ("Vuoi che te li mandi su WhatsApp?"): l'avviso
    /// dei prossimi giorni va prima della domanda, che resta l'ultima cosa detta (e il si' dopo risponde a quella).</summary>
    [Fact]
    public void ConIlSaluto_ConWhatsApp_LAvvisoVaPrimaDellaDomanda()
    {
        using var c = new Casa();
        c.S.Imp.WhatsAppAttivo = true; c.S.Imp.WhatsAppNumero = "3330000000";
        c.Impegno("cena", 0, 20);
        c.Impegno("dentista", 1, 10);
        c.Giro();
        c.S.Dice("sì", wake: false);
        Assert.Equal("Oggi hai un impegno: alle 20 cena. E ti ricordo che domani hai un impegno: alle 10 dal dentista. Vuoi che te li mandi su WhatsApp?", c.S.UltimaRisposta);
        Assert.True(c.Sentito && !c.Bussa, c.ToString());
    }

    [Fact]
    public void ConIlSaluto_FincheNonRisponde_LAvvisoNonParteDaSolo()
    {
        using var c = new Casa();
        c.Impegno("cena", 0, 20);
        c.Impegno("dentista", 1, 10);
        c.Giro();
        c.S.Dice("no", wake: false);
        Assert.StartsWith("Va bene, te lo richiedo tra un paio di minuti.", c.S.UltimaRisposta);
        c.Passa(5 * 60);
        Assert.True(c.S.Detto.Count(d => d.EndsWith("Sei pronto a sentirli?")) >= 2, "il saluto doveva richiederlo" + c);
        Assert.True(c.Bussate == 0 && c.Avvisi == 0 && !c.Sentito, "mentre aspetta il si' al saluto non parte l'avviso" + c);
    }

    /// <summary>Oggi c'e' un impegno ma nei prossimi tre giorni niente: il saluto resta quello di sempre.</summary>
    [Fact]
    public void ConIlSaluto_SenzaProssimiGiorni_RestaComEra()
    {
        using var c = new Casa();
        c.Impegno("cena", 0, 20);
        c.Giro();
        c.S.Dice("sì", wake: false);
        Assert.Equal("Oggi hai un impegno: alle 20 cena. Ti serve altro?", c.S.UltimaRisposta);
    }

    /// <summary>Gli impegni di oggi li ha chiesti lui ("che impegni ho oggi?") invece di rispondere al saluto: l'avviso dei
    /// prossimi giorni arriva lo stesso, quando ha finito di parlare con Ghiotto.</summary>
    [Fact]
    public void ImpegniDiOggiChiestiDaLui_LAvvisoArrivaDopo()
    {
        using var c = new Casa();
        c.Impegno("cena", 0, 20);
        c.Impegno("dentista", 1, 10);
        c.Giro();
        c.S.Dice("Ghiotto che impegni ho oggi", wake: true);
        Assert.Contains("cena", c.S.UltimaRisposta);
        c.Passa(20);
        Assert.True(c.Avvisi == 0, "mentre parlano non si mette in mezzo" + c);
        c.S.Dice("no", wake: false);
        c.Passa(60);
        Assert.True(c.Avvisi == 1 && c.Bussa, "finito di parlare doveva arrivare l'avviso" + c);
    }

    // ------------------------------------------------------------ gli impegni che si ripetono
    static Serie Ripetuto(Casa c, string titolo, Regola regola, int traGiorni, int ora) =>
        new() { Titolo = titolo, Regola = regola, Inizio = c.S.Adesso.Date.AddDays(traGiorni).AddHours(ora) };

    [Fact]
    public void OgniGiorno_NonSiAnnuncia()
    {
        using var c = new Casa();
        c.S.Arch.CreaSerie(Ripetuto(c, "pastiglia", new Regola(Frequenza.Giorno), -10, 8));
        Assert.Null(c.S.Cervello.TestoPreavviso(c.S.Adesso));
        Assert.Empty(c.Giro().OfType<EventoPreavviso>());
    }

    [Fact]
    public void OgniSettimana_NonSiAnnuncia()
    {
        using var c = new Casa();
        // (ogni venerdi': il prossimo e' dopodomani)
        c.S.Arch.CreaSerie(Ripetuto(c, "ginnastica", new Regola(Frequenza.Settimana, GiorniSettimana: Regola.Maschera(DayOfWeek.Friday)), -12, 17));
        Assert.Null(c.S.Cervello.TestoPreavviso(c.S.Adesso));
    }

    [Fact]
    public void PiuGiorniAllaSettimana_NonSiAnnuncia()
    {
        using var c = new Casa();
        c.S.Arch.CreaSerie(Ripetuto(c, "fisioterapia", new Regola(Frequenza.Settimana, GiorniSettimana: Regola.Maschera(DayOfWeek.Thursday, DayOfWeek.Saturday)), -14, 9));
        Assert.Null(c.S.Cervello.TestoPreavviso(c.S.Adesso));
    }

    [Fact]
    public void OgniMese_SiAnnuncia()
    {
        using var c = new Casa();
        c.S.Arch.CreaSerie(Ripetuto(c, "bolletta", new Regola(Frequenza.Mese, GiornoMese: 25), -28, 9));
        Assert.Equal("Ti ricordo che dopodomani hai un impegno: alle 9 la bolletta.", c.S.Cervello.TestoPreavviso(c.S.Adesso));
    }

    [Fact]
    public void OgniAnno_SiAnnuncia()
    {
        using var c = new Casa();
        c.S.Arch.CreaSerie(Ripetuto(c, "compleanno di Maria", new Regola(Frequenza.Anno, GiornoMese: 24, Mese: 12), -364, 12));
        Assert.Equal("Ti ricordo che domani hai un impegno: a mezzogiorno il compleanno di Maria.", c.S.Cervello.TestoPreavviso(c.S.Adesso));
    }

    [Fact]
    public void OgniDueSettimane_SiAnnuncia()
    {
        using var c = new Casa();
        c.S.Arch.CreaSerie(Ripetuto(c, "podologo", new Regola(Frequenza.Settimana, Passo: 2, GiorniSettimana: Regola.Maschera(DayOfWeek.Thursday)), -13, 15));
        Assert.Equal("Ti ricordo che domani hai un impegno: alle 15 dal podologo.", c.S.Cervello.TestoPreavviso(c.S.Adesso));
    }

    /// <summary>Un impegno che si ripete, accanto a uno che no: si annuncia solo quello che no.</summary>
    [Fact]
    public void RipetutoEUnoDaSolo_SiAnnunciaSoloQuelloDaSolo()
    {
        using var c = new Casa();
        c.S.Arch.CreaSerie(Ripetuto(c, "pastiglia", new Regola(Frequenza.Giorno), -10, 8));
        c.Impegno("dentista", 1, 10);
        Assert.Equal(Dentista, c.S.Cervello.TestoPreavviso(c.S.Adesso));
    }

    /// <summary>Arrivati da un altro calendario (Google, Outlook, Thunderbird) le volte di una ripetizione sono impegni staccati:
    /// la stessa cosa alla stessa ora ogni settimana (o ogni giorno) e' un'abitudine lo stesso.</summary>
    [Theory]
    [InlineData(7)] [InlineData(1)]
    public void DaUnAltroCalendario_StessaCosaOgniSettimanaOOgniGiorno_NonSiAnnuncia(int ogni)
    {
        using var c = new Casa();
        for (int i = -3; i <= 3; i++) c.Impegno("corso di ballo", 1 + i * ogni, 18);
        c.Impegno("dentista", 1, 10);
        Assert.Equal(Dentista, c.S.Cervello.TestoPreavviso(c.S.Adesso));
    }

    /// <summary>Due volte sole (la settimana scorsa e questa) non sono un'abitudine: si annuncia.</summary>
    [Fact]
    public void DaUnAltroCalendario_DueVolteSole_SiAnnuncia()
    {
        using var c = new Casa();
        c.Impegno("fisioterapia", 1, 18);
        c.Impegno("fisioterapia", -6, 18);
        Assert.Equal("Ti ricordo che domani hai un impegno: alle 18 la fisioterapia.", c.S.Cervello.TestoPreavviso(c.S.Adesso));
    }

    // ------------------------------------------------------------ mentre bussa
    [Theory]
    [InlineData("ricordamelo tra dieci minuti", 10)]
    [InlineData("ricordamelo più tardi", 10)]
    [InlineData("ricordamelo tra mezz'ora", 30)]
    public void Rimandato_SmetteETornaAllOra(string frase, int minuti)
    {
        using var c = Bussando();
        c.S.Dice(frase, wake: false);
        Assert.StartsWith("Va bene, te lo ricordo tra", c.S.UltimaRisposta);
        Assert.True(!c.Bussa && !c.Sentito, "rimandato: smette di bussare ma non e' sentito" + c);
        int avvisi = c.Avvisi, bussate = c.Bussate;
        c.Passa((minuti - 1) * 60);
        Assert.True(c.Avvisi == avvisi && c.Bussate == bussate, "prima dell'ora ha bussato o parlato" + c);
        c.Passa(90);
        Assert.True(c.Avvisi == avvisi + 1 && c.Bussa, $"dopo {minuti} minuti doveva tornare" + c);
    }

    [Theory]
    [InlineData("cosa?")] [InlineData("eh?")] [InlineData("ripeti")] [InlineData("non ho capito")] [InlineData("come?")] [InlineData("quando?")]
    public void NonHaSentito_LoRidice(string frase)
    {
        using var c = Bussando();
        c.S.Dice(frase, wake: false);
        Assert.True(c.Avvisi == 2 && c.S.UltimaRisposta == Dentista && c.Bussa && !c.Sentito, $"\"{frase}\": doveva ridirlo e continuare ad aspettare" + c);
    }

    /// <summary>Mentre bussa gli si puo' chiedere altro: risponde, e l'avviso resta li' finche' non gli dicono "ho capito".</summary>
    [Fact]
    public void MentreBussa_UnAltraDomanda_RispondeEResta()
    {
        using var c = Bussando();
        c.S.Dice("Ghiotto che ore sono", wake: true);
        Assert.Contains("8", c.S.UltimaRisposta);
        Assert.True(c.Bussa && !c.Sentito, "un'altra domanda non chiude l'avviso" + c);
        int prima = c.Bussate;
        c.Passa(40);
        Assert.True(c.Bussate > prima, "dopo la risposta doveva continuare a bussare" + c);
        c.S.Dice("ho capito", wake: false);
        Assert.True(c.S.UltimaRisposta == Bravo && !c.Bussa && c.Sentito, c.ToString());
    }

    /// <summary>Mentre bussa gli chiedono un'altra cosa e poi dicono "no" a "Ti serve altro?": se ne va, ma l'avviso non e'
    /// sentito. Richiamato, "ho capito" lo chiude lo stesso (prima rispondeva "Dimmi!" e due minuti dopo tornava a bussare).</summary>
    [Fact]
    public void DopoNoNonMiServeAltro_HoCapitoLoChiudeLoStesso()
    {
        using var c = Bussando();
        c.S.Dice("Ghiotto che ore sono", wake: true);
        c.S.Dice("no", wake: false);
        Assert.Equal("Va bene, a dopo!", c.S.UltimaRisposta);
        Assert.True(!c.Sentito, "\"no\" a \"Ti serve altro?\" non e' \"ho capito\"" + c);
        c.Passa(10);
        c.S.Dice("Ehi Ghiotto", wake: true);
        c.S.Dice("ho capito", wake: false);
        Assert.True(c.S.UltimaRisposta == Bravo && c.Sentito && !c.Bussa, "\"ho capito\" doveva chiudere l'avviso" + c);
        int avvisi = c.Avvisi, bussate = c.Bussate;
        c.Passa(10 * 60);
        Assert.True(c.Avvisi == avvisi && c.Bussate == bussate, "sentito: non doveva tornare" + c);
    }

    /// <summary>Se nessuno dice "ho capito", dopo il "no" torna a dirlo (entro due minuti), come il promemoria.</summary>
    [Fact]
    public void DopoNoNonMiServeAltro_SenzaHoCapito_Torna()
    {
        using var c = Bussando();
        c.S.Dice("Ghiotto che ore sono", wake: true);
        c.S.Dice("no", wake: false);
        int avvisi = c.Avvisi;
        c.Passa(150);
        Assert.True(c.Avvisi == avvisi + 1 && c.Bussa && !c.S.Nascosto, "non sentito: doveva tornare a dirlo" + c);
    }

    /// <summary>Una parola scritta nella barra mentre bussa e' una ricerca, non "ripetimelo".</summary>
    [Theory]
    [InlineData("cosa")] [InlineData("quando")] [InlineData("come")]
    public void ScrittoNellaBarra_NonLoRidice(string parola)
    {
        using var c = Bussando();
        c.S.Scrive(parola);
        Assert.True(c.Avvisi == 1 && !c.Sentito, $"\"{parola}\" scritto nella barra ha fatto ridire l'avviso" + c);
    }

    /// <summary>Mentre bussa per l'avviso arriva anche il promemoria di un impegno di oggi: "ho capito" li chiude tutti e due.</summary>
    [Fact]
    public void AvvisoEPromemoriaInsieme_HoCapitoLiChiudeTuttiEDue()
    {
        using var c = Bussando(new DateTime(2026, 12, 23, 9, 0, 0));
        var oggi = c.Impegno("prelievo", 0, 9, 40);           // (arriva adesso da un altro calendario; il promemoria e' alle 9 e 10)
        c.Passa(11 * 60);
        Assert.Contains(c.S.Detto, d => d.StartsWith("Ricordati che") && d.Contains("prelievo"));
        Assert.True(c.Bussa, c.ToString());
        c.S.Dice("ho capito", wake: false);
        Assert.Equal(Bravo, c.S.UltimaRisposta);
        Assert.True(c.Sentito && !c.Bussa && c.S.Arch.PerId(oggi.Id)!.Confermato, "doveva chiudere l'avviso e confermare il promemoria" + c);
        int detto = c.S.Detto.Count, bussate = c.Bussate;
        c.Passa(10 * 60);
        Assert.True(c.S.Detto.Count == detto && c.Bussate == bussate, "chiusi tutti e due: non doveva piu' bussare ne' parlare" + c);
    }

    /// <summary>"Nasconditi" mentre bussa: sparisce e non torna subito; non e' sentito, riprova dopo un'ora.</summary>
    [Fact]
    public void Nasconditi_NonTornaSubito_RiprovaDopoUnOra()
    {
        using var c = Bussando(new DateTime(2026, 12, 23, 10, 0, 0));
        c.S.Dice("Ghiotto nasconditi", wake: true);
        Assert.True(c.S.Nascosto && !c.Sentito, c.ToString());
        int avvisi = c.Avvisi, bussate = c.Bussate;
        c.Passa(10 * 60);
        Assert.True(c.S.Nascosto && c.Avvisi == avvisi && c.Bussate == bussate && !c.Bussa, "mandato via, e' tornato a bussare" + c);
        c.Alle(11, 0);
        Assert.True(c.Avvisi == avvisi + 1 && c.Bussa && !c.S.Nascosto, "dopo un'ora doveva riprovare" + c);
    }

    /// <summary>Nascosto a mano (Alt+Spazio, "Nascondi il gatto") mentre bussa: lo stesso.</summary>
    [Fact]
    public void NascostoAMano_NonTornaSubito_RiprovaDopoUnOra()
    {
        using var c = Bussando(new DateTime(2026, 12, 23, 10, 0, 0));
        c.S.Imp.GattoVisibile = false; c.S.Conv.Nascosto(); c.S.Conv.Finito().Wait();
        int avvisi = c.Avvisi, bussate = c.Bussate;
        c.Passa(10 * 60);
        Assert.True(c.Avvisi == avvisi && c.Bussate == bussate && !c.Bussa && !c.Sentito, "nascosto a mano, e' tornato a bussare" + c);
        c.Alle(11, 0);
        Assert.True(c.Avvisi == avvisi + 1 && c.Bussa, "dopo un'ora doveva riprovare" + c);
    }

    /// <summary>L'impegno viene cancellato mentre bussa: non c'e' piu' niente da ricordare, smette.</summary>
    [Fact]
    public void ImpegnoCancellatoMentreBussa_Smette()
    {
        using var c = Bussando();
        c.Cancella("dentista");
        int avvisi = c.Avvisi;
        c.Passa(5 * 60);
        Assert.True(!c.Bussa && c.Avvisi == avvisi, "senza piu' impegni doveva smettere" + c);
    }

    // ------------------------------------------------------------ insieme al promemoria di mezz'ora prima
    /// <summary>Un promemoria sta gia' bussando: l'avviso dei giorni prima aspetta che gli rispondano.</summary>
    [Fact]
    public void MentreBussaUnPromemoria_LAvvisoAspetta()
    {
        using var c = new Casa(new DateTime(2026, 12, 23, 9, 35, 0));
        var oggi = c.Impegno("prelievo", 0, 10);
        oggi.PreavvisoMin = 30; c.S.Arch.Salva(oggi);
        c.Impegno("dentista", 1, 10);
        c.Giro();
        Assert.True(c.Bussa && c.S.UltimaRisposta.StartsWith("Ricordati che"), c.ToString());
        c.Passa(60);
        Assert.True(c.Avvisi == 0, "l'avviso si e' messo sopra al promemoria" + c);
        c.S.Dice("ho capito", wake: false);
        Assert.Equal(Bravo, c.S.UltimaRisposta);
        Assert.True(!c.Sentito, "ha confermato il promemoria, non l'avviso (che non aveva ancora sentito)" + c);
        c.Passa(60);
        Assert.True(c.Avvisi == 1 && c.Bussa, "confermato il promemoria, doveva arrivare l'avviso" + c);
    }

    // ------------------------------------------------------------ in mezzo a una conversazione
    [Fact]
    public void InMezzoAUnaConversazione_Aspetta()
    {
        using var c = new Casa(new DateTime(2026, 12, 23, 10, 0, 0));
        Assert.Empty(c.Giro());                               // accensione: niente da dire
        c.Impegno("dentista", 1, 10);                         // (arriva dopo, da un altro calendario)
        c.Alle(10, 59, 0);
        Assert.True(c.Avvisi == 0, "non e' ancora passata un'ora" + c);
        c.S.Dice("Ehi Ghiotto", wake: true);
        c.Passa(20);
        c.S.Dice("che ore sono", wake: false);                // "Sono le 10 e 59... Ti serve altro?"
        c.Passa(20);
        c.S.Dice("che giorno è oggi", wake: false);
        c.Passa(25);                                          // le 11 sono passate, ma sta parlando con lui
        Assert.True(c.S.Adesso >= new DateTime(2026, 12, 23, 11, 0, 0) && c.Avvisi == 0 && c.Bussate == 0, "si e' messo in mezzo alla conversazione" + c);
        c.Passa(90);                                          // mezzo minuto di silenzio: Ghiotto torna a dormire, e allora l'avviso parte
        Assert.True(c.Avvisi >= 1 && c.Bussa, "finita la conversazione doveva arrivare" + c);
    }
}
