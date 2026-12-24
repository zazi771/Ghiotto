using Ghiotto.Core;

namespace Ghiotto.Core.Tests;

/// <summary>
/// Decisione 15: il tasto filtro acceso (App, Cartelle, File, Email, Video, Musica, Foto, Calendario) vale anche per le
/// ricerche fatte a voce, proprio come per quelle scritte. Decisione 14: con un tasto acceso quello che si scrive si cerca
/// SOLO in quella sezione (anche se sembra un appuntamento).
/// </summary>
public class FiltroAVoceTests
{
    public static readonly string[] NelComputer = { "app", "cartelle", "file", "video", "musica", "foto" };
    public static readonly string[] Tutti = { "app", "cartelle", "file", "email", "calendario", "video", "musica", "foto" };

    static string Dove(string filtro) => filtro switch
    {
        "app" => "tra i programmi", "cartelle" => "tra le cartelle", "file" => "tra i file", "video" => "tra i video",
        "musica" => "nella musica", "foto" => "tra le foto", _ => "nel calendario",
    };

    // ------------------------------------------------------------------ a voce, nel computer
    [Theory]
    [InlineData("cerca natale")]
    [InlineData("trova natale")]
    [InlineData("cercami natale")]
    [InlineData("cerca le foto di natale")]
    [InlineData("fammi vedere le foto di natale")]
    [InlineData("mostrami le foto di natale")]
    [InlineData("le foto di natale")]
    [InlineData("cerca la bolletta")]
    [InlineData("trovami la bolletta della luce")]
    [InlineData("cerca il referto")]
    [InlineData("cerca word")]
    [InlineData("cerca pippo")]
    public void AVoce_ColTastoAcceso_SiCercaSoloLi(string frase)
    {
        foreach (var filtro in NelComputer)
        {
            var (s, pc) = RicercaBanco.Nuovo();
            using (s)
            {
                s.Cervello.FiltroCerca = filtro;
                s.Dice("Ehi Ghiotto, " + frase, wake: true);
                Assert.True(pc.Chiesti.Count == 1 && pc.Filtri[0] == filtro, filtro + "\n" + s);
                Assert.Equal("", pc.Filtro);                                   // dopo la ricerca il motore torna com'era
                Assert.Empty(s.Posta.Cercate);                                 // e nella posta non si guarda
            }
        }
    }

    /// <summary>A voce e scritto, con lo stesso tasto acceso, si cerca nello stesso posto.</summary>
    [Theory]
    [InlineData("natale")]
    [InlineData("bolletta")]
    [InlineData("referto")]
    [InlineData("pippo")]
    public void AVoce_ComeScritto(string cosa)
    {
        foreach (var filtro in NelComputer)
        {
            var (voce, pcVoce) = RicercaBanco.Nuovo();
            var (scritto, pcScritto) = RicercaBanco.Nuovo();
            using (voce) using (scritto)
            {
                voce.Cervello.FiltroCerca = filtro; scritto.Cervello.FiltroCerca = filtro;
                voce.Dice("Ehi Ghiotto, cerca " + cosa, wake: true);
                scritto.Scrive(cosa);
                Assert.Equal(pcScritto.Filtri, pcVoce.Filtri);
                Assert.Equal(new[] { filtro }, pcVoce.Filtri);
                Assert.Equal(scritto.Azioni[^1].File?.Count, voce.Azioni[^1].File?.Count);
                Assert.Equal(scritto.Azioni[^1].Voce, voce.Azioni[^1].Voce);
            }
        }
    }

    [Fact]
    public void AVoce_NonTrovaLi_LoDice_ENonCercaAltrove()
    {
        foreach (var filtro in NelComputer)
        {
            var (s, pc) = RicercaBanco.Nuovo();
            using (s)
            {
                s.Cervello.FiltroCerca = filtro;
                s.Dice("Ehi Ghiotto, cerca pippo", wake: true);
                Assert.Equal($"Non ho trovato niente {Dove(filtro)}.", s.UltimaRisposta);
                Assert.Single(pc.Chiesti);                                     // non riprova dappertutto
                Assert.Empty(s.Posta.Cercate);                                 // ne' nella posta
            }
        }
    }

    [Fact]
    public void AVoce_SenzaTasti_SiCercaDappertutto_ComePrima()
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, cerca natale", wake: true);
            Assert.Equal(new[] { "" }, pc.Filtri);
            // acceso e poi spento: la ricerca dopo torna dappertutto
            s.Cervello.FiltroCerca = "foto";
            s.Dice("Ehi Ghiotto, cerca la bolletta", wake: true);
            s.Cervello.FiltroCerca = "";
            s.Dice("Ehi Ghiotto, cerca il referto", wake: true);
            Assert.Equal(new[] { "", "foto", "" }, pc.Filtri);
        }
    }

    /// <summary>Con il classificatore vero dell'app vale lo stesso.</summary>
    [Theory]
    [InlineData("foto", "cerca natale")]
    [InlineData("foto", "trovami la bolletta della luce")]
    [InlineData("foto", "fammi vedere le foto di natale")]
    [InlineData("cartelle", "cerca le foto di natale")]
    [InlineData("video", "cerca pippo")]
    [InlineData("musica", "cerca natale")]
    [InlineData("file", "cerca il referto")]
    [InlineData("app", "cerca word")]
    public void ColClassificatoreVero_AVoce_SiCercaLi(string filtro, string frase)
    {
        var (s, pc) = RicercaBanco.Nuovo(vero: true);
        using (s)
        {
            s.Cervello.FiltroCerca = filtro;
            s.Dice("Ehi Ghiotto, " + frase, wake: true);
            Assert.True(pc.Chiesti.Count == 1 && pc.Filtri[0] == filtro, s.ToString());
            Assert.Empty(s.Posta.Cercate);
        }
    }

    /// <summary>Le regole della voce restano: senza il nome (e senza che stia ascoltando) non si cerca niente.</summary>
    [Fact]
    public void AVoce_SenzaNome_NonSiCerca_ColNomeODopoTiServeAltroSi()
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Cervello.FiltroCerca = "foto";
            s.Dice("cerca natale", wake: false);
            Assert.Empty(pc.Chiesti);
            Assert.Empty(s.Detto);
            s.Dice("Ehi Ghiotto, grazie", wake: true);
            Assert.Equal("Prego! Ti serve altro?", s.UltimaRisposta);
            s.Dice("cerca natale", wake: false);                               // risponde a "Ti serve altro?"
            Assert.Equal(new[] { "foto" }, pc.Filtri);
        }
    }

    /// <summary>"Cerca" e basta -> "Cosa cerco?": la risposta si cerca dove dice il tasto.</summary>
    [Theory]
    [InlineData("foto")]
    [InlineData("video")]
    [InlineData("file")]
    public void Cerca_CosaCerco_LaRispostaSiCercaLi(string filtro)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Cervello.FiltroCerca = filtro;
            s.Dice("Ehi Ghiotto, cerca", wake: true);
            Assert.Equal("Cosa cerco?", s.UltimaRisposta);
            s.Dice("natale", wake: false);
            Assert.Equal(new[] { filtro }, pc.Filtri);
            Assert.True(s.Azioni[^1].File is { Count: 3 }, s.ToString());
        }
    }

    [Fact]
    public void Cerca_CosaCerco_ColTastoEmail_NellaPosta_ColTastoCalendario_TraGliAppuntamenti()
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Cervello.FiltroCerca = "email";
            s.Dice("Ehi Ghiotto, cerca", wake: true);
            s.Dice("paypal", wake: false);
            Assert.True(s.Azioni[^1].Mail is { Count: 3 }, s.ToString());
            Assert.Empty(pc.Chiesti);
        }
        (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(17) });
            s.Cervello.FiltroCerca = "calendario";
            s.Dice("Ehi Ghiotto, cerca", wake: true);
            s.Dice("dentista", wake: false);
            Assert.True(s.Azioni[^1].Appuntamenti is { Count: 1 }, s.ToString());
            Assert.Empty(pc.Chiesti);
            Assert.Empty(s.Posta.Cercate);
        }
    }

    /// <summary>Dall'elenco trovato a voce col tasto acceso si sceglie col numero: non e' un'altra ricerca.</summary>
    [Theory]
    [InlineData("la seconda", 2)]
    [InlineData("2", 2)]
    [InlineData("apri la terza", 3)]
    public void AVoce_ColTastoAcceso_PoiIlNumeroSceglie(string scelta, int riga)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Cervello.FiltroCerca = "foto";
            s.Dice("Ehi Ghiotto, cerca natale", wake: true);
            s.Dice("Ehi Ghiotto, " + scelta, wake: true);
            Assert.Single(pc.Chiesti);
            Assert.Equal(new[] { RicercaBanco.Foto(riga) }, pc.Aperti);
        }
    }

    // ------------------------------------------------------------------ a voce: quello che non e' una ricerca resta com'era
    [Theory]
    [InlineData("apri word")]
    [InlineData("avvia word")]
    [InlineData("apri word per favore")]
    public void AVoce_ApriUnProgramma_SiApreLoStesso_QualunqueTasto(string frase)
    {
        foreach (var filtro in Tutti)
        {
            var (s, pc) = RicercaBanco.Nuovo();
            using (s)
            {
                s.Cervello.FiltroCerca = filtro;
                s.Dice("Ehi Ghiotto, " + frase, wake: true);
                Assert.True(s.UltimaRisposta.StartsWith("Apro Word."), filtro + "\n" + s);
                Assert.Equal("", pc.Filtri[^1]);                               // i programmi si aprono da dovunque: non c'entra il tasto
                Assert.Single(pc.Aperti);
            }
        }
    }

    [Theory]
    [InlineData("che impegni ho domani", "Domani non hai impegni.")]
    [InlineData("che ore sono", "Sono le 10")]
    [InlineData("grazie", "Prego!")]
    public void AVoce_LeAltreRichieste_NonSonoRicerche(string frase, string inizio)
    {
        foreach (var filtro in Tutti)
        {
            var (s, pc) = RicercaBanco.Nuovo();
            using (s)
            {
                s.Cervello.FiltroCerca = filtro;
                s.Dice("Ehi Ghiotto, " + frase, wake: true);
                Assert.True(s.UltimaRisposta.StartsWith(inizio), filtro + "\n" + s);
                Assert.Empty(pc.Chiesti);
                Assert.Empty(s.Posta.Cercate);
            }
        }
    }

    [Fact]
    public void AVoce_SegnareUnAppuntamento_NonEUnaRicerca()
    {
        foreach (var filtro in Tutti)
        {
            var (s, pc) = RicercaBanco.Nuovo();
            using (s)
            {
                s.Cervello.FiltroCerca = filtro;
                s.Dice("Ehi Ghiotto, segna il dentista domani alle 10", wake: true);
                Assert.True(s.AppuntamentoAvviato(), filtro + "\n" + s);
                Assert.Empty(pc.Chiesti);
                Assert.Empty(s.Posta.Cercate);
            }
        }
    }

    [Fact]
    public void AVoce_IConti_ELeImpostazioniDiWindows_NonSiFiltrano()
    {
        foreach (var filtro in NelComputer)
        {
            var (s, pc) = RicercaBanco.Nuovo();
            using (s)
            {
                s.Cervello.FiltroCerca = filtro;
                s.Dice("Ehi Ghiotto, quanto fa 230 per 12", wake: true);
                Assert.True(s.UltimaRisposta.StartsWith("Fa 2760."), filtro + "\n" + s);
                s.Dice("Ehi Ghiotto, apri le impostazioni del wifi", wake: true);
                Assert.Contains(s.Azioni, a => a.Azione == Azione.Apri && a.Dato == "ms-settings:network-wifi");
                Assert.All(pc.Filtri, f => Assert.Equal("", f));
            }
        }
    }

    // ------------------------------------------------------------------ a voce: la posta
    /// <summary>Chi dice proprio "mail" (o parla di posta arrivata) cerca nella posta anche col tasto Foto acceso: come scritto.</summary>
    [Theory]
    [InlineData("cerca le mail di paypal")]
    [InlineData("trova le email di paypal")]
    [InlineData("cerca la mail di paypal")]
    [InlineData("fammi vedere le mail di paypal")]
    [InlineData("mi ha scritto qualcuno")]
    [InlineData("è arrivata la bolletta")]
    public void AVoce_ChiDiceMail_CercaNellaPosta_QualunqueTasto(string frase)
    {
        foreach (var filtro in new[] { "foto", "file", "video", "calendario", "email" })
        {
            var (s, pc) = RicercaBanco.Nuovo();
            using (s)
            {
                s.Cervello.FiltroCerca = filtro;
                s.Dice("Ehi Ghiotto, " + frase, wake: true);
                Assert.True(s.Posta.Cercate.Count > 0 && pc.Chiesti.Count == 0, filtro + "\n" + s);
            }
        }
    }

    /// <summary>Col tasto Email acceso una ricerca a voce va SOLO nella posta (senza tasti, non trovando, guardava nel computer).</summary>
    [Theory]
    [InlineData("cerca la bolletta")]
    [InlineData("trovami la bolletta")]
    [InlineData("cerca il referto")]
    [InlineData("cerca natale")]
    [InlineData("fammi vedere le foto di natale")]
    [InlineData("cerca word")]
    public void AVoce_ColTastoEmail_SoloNellaPosta(string frase)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Cervello.FiltroCerca = "email";
            s.Dice("Ehi Ghiotto, " + frase, wake: true);
            Assert.True(pc.Chiesti.Count == 0 && pc.Aperti.Count == 0, s.ToString());
            Assert.NotEmpty(s.Posta.Cercate);
            Assert.Contains("mail", s.UltimaRisposta);
            Assert.DoesNotContain(s.Azioni, a => a.File is { Count: > 0 });
        }
    }

    [Theory]
    [InlineData("cerca paypal")]
    [InlineData("trova paypal")]
    [InlineData("cercami paypal")]
    [InlineData("cerca le mail di paypal")]
    public void AVoce_ColTastoEmail_TrovaLeMail(string frase)
    {
        foreach (var vero in new[] { false, true })
        {
            var (s, pc) = RicercaBanco.Nuovo(vero);
            using (s)
            {
                s.Cervello.FiltroCerca = "email";
                s.Dice("Ehi Ghiotto, " + frase, wake: true);
                Assert.True(s.Azioni[^1].Mail is { Count: 3 }, s.ToString());
                Assert.Empty(pc.Chiesti);
            }
        }
    }

    [Fact]
    public void AVoce_SenzaTasti_LaBollettaNonTrovataNellaPostaSiCercaNelComputer_ColTastoEmailNo()
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, cerca la bolletta", wake: true);
            Assert.True(s.Azioni[^1].File is { Count: 2 }, s.ToString());          // com'era: senza tasti la trova nel computer
        }
        (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Cervello.FiltroCerca = "email";
            s.Dice("Ehi Ghiotto, cerca la bolletta", wake: true);
            Assert.StartsWith("No, non trovo nessuna mail su bolletta.", s.UltimaRisposta);
            Assert.Empty(pc.Chiesti);
        }
    }

    /// <summary>"Dove ho messo la bolletta?": non trovandola tra le cose dette, la cerca nel computer dove dice il tasto
    /// (e con Email o Calendario accesi nel computer non guarda).</summary>
    [Theory]
    [InlineData("musica", true)]
    [InlineData("file", true)]
    [InlineData("foto", true)]
    [InlineData("email", false)]
    [InlineData("calendario", false)]
    public void DoveHoMesso_ColTastoAcceso(string filtro, bool nelComputer)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Cervello.FiltroCerca = filtro;
            s.Dice("Ehi Ghiotto, dove ho messo la bolletta", wake: true);
            if (nelComputer) Assert.True(pc.Filtri.SequenceEqual(new[] { filtro }), s.ToString());
            else Assert.True(pc.Chiesti.Count == 0, s.ToString());
        }
    }

    // ------------------------------------------------------------------ scritto: con un tasto acceso si cerca solo li'
    [Theory]
    [InlineData("dentista domani alle 5")]
    [InlineData("foto tessera domani alle 5")]
    [InlineData("pranzo da Maria domenica alle 13")]
    [InlineData("dentista domani")]
    [InlineData("bolletta domani")]
    [InlineData("natale")]
    [InlineData("fattura dicembre")]
    [InlineData("foto di ieri")]
    [InlineData("bolletta")]
    [InlineData("oculista il 20 gennaio alle 9")]
    public void Scritto_ColTastoAcceso_SiCercaSoloLi_AncheSeSembraUnAppuntamento(string frase)
    {
        foreach (var filtro in NelComputer)
        {
            var (s, pc) = RicercaBanco.Nuovo();
            using (s)
            {
                s.Cervello.FiltroCerca = filtro;
                s.Scrive(frase);
                Assert.True(pc.Chiesti.Count == 1 && pc.Filtri[0] == filtro && pc.Chiesti[0] == frase, filtro + "\n" + s);
                Assert.Empty(s.Arch.Tutti());                                  // nessun appuntamento segnato
                Assert.Empty(s.Posta.Cercate);
                Assert.False(s.Cervello.AspettaParole);                        // e nessuna domanda da appuntamento ("A che ora?")
            }
        }
    }

    [Theory]
    [InlineData("dentista domani alle 5")]
    [InlineData("bolletta")]
    [InlineData("paypal")]
    [InlineData("natale")]
    public void Scritto_ColTastoEmail_SoloNellaPosta(string frase)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Cervello.FiltroCerca = "email";
            s.Scrive(frase);
            Assert.True(pc.Chiesti.Count == 0, s.ToString());
            Assert.NotEmpty(s.Posta.Cercate);
            Assert.Empty(s.Arch.Tutti());
        }
    }

    /// <summary>Un comando vero resta un comando anche con un tasto acceso (com'era): "che impegni ho domani", "segna...".</summary>
    [Fact]
    public void Scritto_ColTastoAcceso_UnComandoVeroRestaUnComando()
    {
        foreach (var filtro in Tutti)
        {
            var (s, pc) = RicercaBanco.Nuovo();
            using (s)
            {
                s.Cervello.FiltroCerca = filtro;
                s.Scrive("che impegni ho domani");
                Assert.True(s.UltimaRisposta.StartsWith("Domani non hai impegni."), filtro + "\n" + s);
                s.Scrive("segna il dentista domani alle 10");
                Assert.True(s.AppuntamentoAvviato(), filtro + "\n" + s);
                Assert.Empty(pc.Chiesti);
            }
        }
    }

    /// <summary>Senza tasti la stessa frase scritta e' un appuntamento (decisione 14): col tasto no.</summary>
    [Fact]
    public void LaStessaFrase_SenzaTastiEUnAppuntamento_ColTastoEUnaRicerca()
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Scrive("dentista domani alle 10");
            Assert.True(s.AppuntamentoAvviato(), s.ToString());
            Assert.Empty(pc.Chiesti);
        }
        (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Cervello.FiltroCerca = "file";
            s.Scrive("dentista domani alle 10");
            Assert.Equal(new[] { "file" }, pc.Filtri);
            Assert.Empty(s.Arch.Tutti());
        }
    }
}
