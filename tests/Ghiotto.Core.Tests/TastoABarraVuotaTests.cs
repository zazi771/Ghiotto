using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>Un tasto sotto la barra premuto con la barra VUOTA. Quello che si cerca e' quello che c'e' scritto nella barra:
/// con la barra vuota non si cerca niente. La ricerca di prima NON si rifa' mai, ne' accendendo ne' spegnendo ("se ripremo il
/// filtro riapre ospedale anche se la barra è vuota"); se il tasto si e' acceso l'elenco che c'era sullo schermo se ne va
/// (deciso dall'utente: "lo farei sparire"); se si e' spento non tocca niente. E Ghiotto NON dice niente: l'avviso "Non hai
/// ancora scritto niente: scrivi cosa cerco..." e' stato tolto (chiesto dall'utente il 23 dicembre: "toglilo").</summary>
public class TastoABarraVuotaTests
{
    static (Simulatore s, ComputerFinto pc) Nuovo()
    {
        var s = new Simulatore();
        var pc = new ComputerFinto();
        s.Cervello.Computer = pc;
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        return (s, pc);
    }

    static int Elenchi(Simulatore s) => s.Azioni.Count(a => a.File is { Count: > 0 } || a.Mail is { Count: > 0 } || a.Appuntamenti is { Count: > 0 });

    public static IEnumerable<object[]> TastiERicerche()
    {
        var tasti = new[] { ("app", "tra le app"), ("cartelle", "tra le cartelle"), ("file", "tra i file"), ("email", "nelle email"),
                            ("calendario", "nel calendario"), ("video", "tra i video"), ("musica", "nella musica"), ("foto", "tra le foto") };
        // la ricerca di prima: scritta che trova, scritta che non trova, detta, nella posta, nessuna
        var prima = new[] { "scritto:bolletta", "scritto:ospedale", "detto:Ehi Ghiotto, cerca la bolletta", "detto:Ehi Ghiotto, cerca le mail di paypal", "" };
        foreach (var (t, dove) in tasti) foreach (var r in prima) yield return new object[] { t, dove, r };
    }

    static void Prima(Simulatore s, string ricerca)
    {
        if (ricerca.StartsWith("scritto:")) s.Scrive(ricerca[8..]);
        else if (ricerca.StartsWith("detto:")) s.Dice(ricerca[6..], wake: true);
    }

    [Theory]
    [MemberData(nameof(TastiERicerche))]
    public void Acceso_NonDiceNiente_LElencoDiPrimaSeNeVa_ELaRicercaNonSiRifa(string tasto, string dove, string ricerca)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            _ = dove;
            Prima(s, ricerca);
            int cercate = pc.Chiesti.Count, posta = s.Posta.Cercate.Count, elenchi = Elenchi(s), nascosti = s.RisultatiNascosti, dette = s.Detto.Count;
            s.Conv.FiltroCambiato(tasto).Wait(); s.Conv.Finito().Wait();
            Assert.Equal(tasto, s.Cervello.FiltroCerca);
            Assert.Equal(dette, s.Detto.Count);                     // non dice niente (l'avviso e' stato tolto)
            Assert.DoesNotContain(s.Detto, d => d.Contains("Non hai ancora scritto"));
            Assert.Equal(cercate, pc.Chiesti.Count);                // niente ricerca nel computer...
            Assert.Equal(posta, s.Posta.Cercate.Count);             // ...ne' nella posta
            Assert.Equal(elenchi, Elenchi(s));                      // nessun elenco nuovo
            Assert.Equal(nascosti + 1, s.RisultatiNascosti);        // e quello che c'era sullo schermo se ne va
            Assert.Null(s.ElencoFinoA);
        }
    }

    [Theory]
    [MemberData(nameof(TastiERicerche))]
    public void Spento_NonDiceNiente_ENonRiapreLaRicercaDiPrima(string tasto, string dove, string ricerca)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            _ = dove;
            Prima(s, ricerca);
            s.Conv.FiltroCambiato(tasto).Wait(); s.Conv.Finito().Wait();
            int cercate = pc.Chiesti.Count, posta = s.Posta.Cercate.Count, elenchi = Elenchi(s), dette = s.Detto.Count, azioni = s.Azioni.Count, nascosti = s.RisultatiNascosti;
            s.Conv.FiltroCambiato("").Wait(); s.Conv.Finito().Wait();
            Assert.Equal("", s.Cervello.FiltroCerca);
            Assert.Equal(dette, s.Detto.Count);
            Assert.Equal(azioni, s.Azioni.Count);
            Assert.Equal(nascosti, s.RisultatiNascosti);
            Assert.Equal(cercate, pc.Chiesti.Count);
            Assert.Equal(posta, s.Posta.Cercate.Count);
            Assert.Equal(elenchi, Elenchi(s));
        }
    }

    [Fact]
    public void LoStessoTastoPremutoTanteVolte_NonCercaMai_ENonDiceMaiNiente()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Scrive("ospedale");
            int cercate = pc.Chiesti.Count, dette = s.Detto.Count;
            for (int i = 0; i < 6; i++)
            {
                s.Conv.FiltroCambiato(i % 2 == 0 ? "file" : "").Wait(); s.Conv.Finito().Wait();
                Assert.Equal(cercate, pc.Chiesti.Count);
                Assert.Equal(dette, s.Detto.Count);
            }
        }
    }

    [Fact]
    public void DaUnTastoAllAltro_CambiaEBasta()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Conv.FiltroCambiato("foto").Wait(); s.Conv.Finito().Wait();
            s.Conv.FiltroCambiato("calendario").Wait(); s.Conv.Finito().Wait();
            Assert.Equal("calendario", s.Cervello.FiltroCerca);
            Assert.Empty(s.Detto);
            Assert.Empty(pc.Chiesti);
        }
    }

    /// <summary>Acceso senza che ci fosse niente sullo schermo: non interrompe quello che sta dicendo (non c'entra con un elenco).</summary>
    [Fact]
    public void MentreParlaDAltro_NonLoInterrompe()
    {
        var (s, _) = Nuovo();
        using (s)
        {
            Task? tasto = null;
            s.MentreParlaFa(() => tasto = s.Conv.FiltroCambiato("foto"));
            s.Dice("Ehi Ghiotto, che ore sono", wake: true);
            tasto!.Wait(); s.Conv.Finito().Wait();
            Assert.Equal("foto", s.Cervello.FiltroCerca);
            Assert.DoesNotContain("[interrotto]", s.Registro);
            Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
        }
    }

    /// <summary>Acceso mentre parla dell'elenco che se ne va: smette di parlarne.</summary>
    [Fact]
    public void MentreParlaDellElenco_Smette()
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.Posta.Aggiungi(s.Adesso.AddDays(-1), "PayPal", "Ricevuta del pagamento");
            s.Posta.Aggiungi(s.Adesso.AddDays(-2), "PayPal", "Hai ricevuto un pagamento");
            Task? tasto = null;
            s.MentreParlaFa(() => tasto = s.Conv.FiltroCambiato("foto"));
            s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
            tasto!.Wait(); s.Conv.Finito().Wait();
            Assert.Contains("[interrotto]", s.Registro);
            Assert.Null(s.ElencoFinoA);
            int dette = s.Detto.Count;
            s.Dice("la prima", wake: false);                         // l'elenco non c'e' piu': non apre niente
            Assert.DoesNotContain(s.Azioni, a => a.Azione == Azione.ApriMail);
            _ = dette;
        }
    }

    /// <summary>Toccare un tasto e' usare Ghiotto: i 30 secondi dopo i quali sparisce ripartono da li'.</summary>
    [Fact]
    public void Acceso_FaRipartireITrentaSecondi()
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, che ore sono", wake: true);
            s.Passano(20);
            s.Conv.FiltroCambiato("foto").Wait(); s.Conv.Finito().Wait();
            s.Passano(20);                                           // 40 s dalla frase, 20 dal tasto: e' ancora li'
            Assert.True(!s.Dorme && !s.Nascosto, s.ToString());
            s.Passano(10);                                           // 30 s dal tasto: sparisce, senza dire niente
            Assert.True(s.Dorme && s.Nascosto, s.ToString());
            Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
        }
    }

    // ------------------------------------------------------------------ l'elenco di prima se ne va
    /// <summary>Tolto l'elenco dallo schermo, un numero o "la seconda" non aprono piu' niente da li'.</summary>
    [Theory]
    [InlineData("scritto:2")]
    [InlineData("detto:Ehi Ghiotto, apri la seconda")]
    [InlineData("detto:Ehi Ghiotto, la prima")]
    public void DopoIlTasto_UnNumeroNonSceglieDallElencoCheNonCEPiu(string scelta)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Scrive("bolletta");
            Assert.True(s.Azioni[^1].File is { Count: >= 2 }, s.ToString());
            s.Conv.FiltroCambiato("foto").Wait(); s.Conv.Finito().Wait();
            Prima(s, scelta);
            Assert.DoesNotContain(s.Azioni, a => a.Azione == Azione.Apri);
        }
    }

    /// <summary>Una cosa sola trovata: "Vuoi che la apra?". Acceso un tasto a barra vuota l'elenco se ne va e la domanda con lui:
    /// un "si'" detto dopo non apre niente.</summary>
    [Fact]
    public void DopoIlTasto_IlSiAllaDomandaSullElenco_NonApreNiente()
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, cerca il referto", wake: true);
            Assert.True(s.Azioni[^1].File is { Count: 1 }, s.ToString());
            Assert.Contains("Vuoi che", s.UltimaRisposta);
            int dette = s.Detto.Count;
            s.Conv.FiltroCambiato("foto").Wait(); s.Conv.Finito().Wait();
            Assert.Equal(dette, s.Detto.Count);                     // non dice niente
            Assert.False(s.Cervello.AspettaRisposta);               // e la domanda sull'elenco non aspetta piu' una risposta
            s.Dice("sì", wake: false);
            s.Dice("Ehi Ghiotto, sì", wake: true);
            Assert.DoesNotContain(s.Azioni, a => a.Azione == Azione.Apri);
        }
    }

    /// <summary>Spegnere un tasto non tocca l'elenco che c'e': quello di una ricerca fatta (a voce) col tasto acceso resta.</summary>
    [Fact]
    public void Spento_LElencoCheCESulloSchermoResta()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Conv.FiltroCambiato("foto").Wait(); s.Conv.Finito().Wait();
            s.Dice("Ehi Ghiotto, cerca la bolletta", wake: true);
            Assert.True(s.Azioni[^1].File is { Count: >= 2 } && pc.Filtri[^1] == "foto", s.ToString());
            int nascosti = s.RisultatiNascosti;
            s.Conv.FiltroCambiato("").Wait(); s.Conv.Finito().Wait();
            Assert.Equal(nascosti, s.RisultatiNascosti);
            Assert.NotNull(s.ElencoFinoA);
            s.Scrive("2");
            Assert.Contains(s.Azioni, a => a.Azione == Azione.Apri);
        }
    }

    /// <summary>Quando tace (una sua domanda vera in sospeso) non tocca nemmeno l'elenco.</summary>
    [Fact]
    public void QuandoTace_LElencoResta()
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.Cervello.Classificatore = null;
            s.Scrive("bolletta");
            s.Dice("Ehi Ghiotto, segna la visita dal dentista domani alle cinque del pomeriggio", wake: true);
            Assert.EndsWith("giusto?", s.UltimaRisposta);
            int nascosti = s.RisultatiNascosti, dette = s.Detto.Count;
            s.Conv.FiltroCambiato("foto").Wait(); s.Conv.Finito().Wait();
            Assert.Equal(dette, s.Detto.Count);
            Assert.Equal(nascosti, s.RisultatiNascosti);
        }
    }

    // ------------------------------------------------------------------ il tasto acceso vale
    [Theory]
    [InlineData("foto")]
    [InlineData("video")]
    [InlineData("file")]
    public void ColTastoAcceso_QuelloCheSiScriveSiCercaSoloLi(string tasto)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Conv.FiltroCambiato(tasto).Wait(); s.Conv.Finito().Wait();
            s.Scrive("natale");
            Assert.Equal(tasto, pc.Filtri[^1]);
        }
    }

    /// <summary>Decisione 15: il tasto acceso vale anche per le ricerche dette a voce.</summary>
    [Fact]
    public void ColTastoAcceso_LaRicercaDettaSiFaSoloLi()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Conv.FiltroCambiato("foto").Wait(); s.Conv.Finito().Wait();
            s.Dice("Ehi Ghiotto, cerca natale", wake: true);
            Assert.Equal("foto", pc.Filtri[^1]);
        }
    }

    // ------------------------------------------------------------------ quando tace
    [Fact]
    public void ConUnaSuaDomandaInSospeso_Tace_ELaDomandaResta()
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.Cervello.Classificatore = null;
            s.Dice("Ehi Ghiotto, segna la visita dal dentista domani alle cinque del pomeriggio", wake: true);
            Assert.EndsWith("giusto?", s.UltimaRisposta);
            int dette = s.Detto.Count;
            s.Conv.FiltroCambiato("foto").Wait(); s.Conv.Finito().Wait();
            Assert.Equal(dette, s.Detto.Count);                     // non parla sopra la sua domanda
            Assert.Equal("foto", s.Cervello.FiltroCerca);           // ma il tasto e' cambiato
            s.Dice("sì", wake: false);
            Assert.Contains(s.Arch.Tra(s.Adesso, s.Adesso.AddDays(3)), x => x.Titolo.ToLowerInvariant().Contains("dentista"));
        }
    }

    [Fact]
    public void MentreBussaUnPromemoria_Tace()
    {
        var (s, _) = Nuovo();
        using (s)
        {
            // (il promemoria che bussa aspetta "per sempre" tra un colpo e l'altro, come nelle altre prove: se no qui girerebbe a vuoto)
            s.Attesa = t => t >= TimeSpan.FromSeconds(8) ? new TaskCompletionSource().Task : Task.CompletedTask;
            var a = new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.AddMinutes(30), Avvisato = true };
            s.Arch.Salva(a);
            _ = s.Conv.Promemoria(new EventoPromemoria(a, s.Cervello.TestoPromemoria(a, s.Adesso), false));
            Assert.True(s.Conv.PromemoriaInCorso);
            int dette = s.Detto.Count;
            s.Conv.FiltroCambiato("foto").Wait();
            Assert.Equal(dette, s.Detto.Count);
            Assert.True(s.Conv.PromemoriaInCorso);
        }
    }

    /// <summary>L'offerta in coda a una ricerca che ha trovato ("Se vuoi che restringa il campo dimmi mittente...") non e' una
    /// domanda da proteggere: l'elenco se ne va lo stesso (e lui non dice niente).</summary>
    [Fact]
    public void DopoUnaRicercaNellaPostaCheHaTrovato_LElencoSeNeVaLoStesso()
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.Posta.Aggiungi(s.Adesso.AddDays(-1), "PayPal", "Ricevuta del pagamento");
            s.Posta.Aggiungi(s.Adesso.AddDays(-2), "PayPal", "Hai ricevuto un pagamento");
            s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
            Assert.True(s.Azioni[^1].Mail is { Count: > 0 }, s.ToString());
            int dette = s.Detto.Count, nascosti = s.RisultatiNascosti;
            s.Conv.FiltroCambiato("video").Wait(); s.Conv.Finito().Wait();
            Assert.Equal(dette, s.Detto.Count);
            Assert.Equal(nascosti + 1, s.RisultatiNascosti);
            Assert.Null(s.ElencoFinoA);
        }
    }

    // ------------------------------------------------------------------ nel registro
    [Fact]
    public void NelRegistro_IlTasto_ENonLaParolaScrittaPrima()
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.Scrive("bolletta");
            int righe = s.Log.Count;
            s.Conv.FiltroCambiato("file").Wait(); s.Conv.Finito().Wait();
            var nuove = s.Log.Skip(righe).ToList();
            Assert.Contains("UTENTE: tasto filtro \"file\" con la barra vuota", nuove);
            Assert.DoesNotContain(nuove, l => l.StartsWith("GHIOTTO:"));       // non ha detto niente
            Assert.DoesNotContain(s.Log, l => l.Contains("bolletta", StringComparison.OrdinalIgnoreCase));
            righe = s.Log.Count;
            s.Conv.FiltroCambiato("").Wait(); s.Conv.Finito().Wait();
            Assert.Equal(righe, s.Log.Count);                       // spegnere non lascia righe
        }
    }

    // ------------------------------------------------------------------ quello che torna il cervello
    [Theory]
    [InlineData("app", Cervello.TastoVuoto.Acceso)]
    [InlineData("email", Cervello.TastoVuoto.Acceso)]
    [InlineData("calendario", Cervello.TastoVuoto.Acceso)]
    [InlineData("musica", Cervello.TastoVuoto.Acceso)]
    [InlineData("", Cervello.TastoVuoto.Niente)]
    [InlineData("appunti", Cervello.TastoVuoto.Niente)]              // non e' un tasto che cerca
    public void SenzaElenco(string tasto, Cervello.TastoVuoto atteso)
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.Cervello.FiltroCerca = tasto; s.Cervello.PromemoriaAttivo = false;
            Assert.Equal(atteso, s.Cervello.TastoABarraVuota());
        }
    }

    [Fact]
    public void ConUnElenco_DiceCheLoHaTolto()
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.Scrive("bolletta");
            Assert.True(s.Azioni[^1].File is { Count: >= 2 }, s.ToString());
            s.Cervello.FiltroCerca = "foto"; s.Cervello.PromemoriaAttivo = false;
            Assert.Equal(Cervello.TastoVuoto.ElencoTolto, s.Cervello.TastoABarraVuota());
            Assert.Equal(Cervello.TastoVuoto.Acceso, s.Cervello.TastoABarraVuota());      // la seconda volta non c'e' piu' niente da togliere
        }
    }
}
