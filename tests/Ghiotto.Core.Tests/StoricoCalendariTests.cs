using Ghiotto.Core;

namespace Ghiotto.Core.Tests;

/// <summary>
/// Lo storico dei calendari in rete (chiesto dall'utente il 23 dicembre: "metti storico anche di google e outlook non solo
/// gli ultimi 30 giorni"). Google, Outlook e i calendari col link portano qui anche gli anni passati (dieci, come Thunderbird):
/// - si leggono alla prima sincronizzazione e poi ogni tanto, non ogni dieci minuti;
/// - gli eventi vecchi diventano appuntamenti gia' passati (non bussano), senza doppioni;
/// - un evento vecchio non si toglie mai solo perche' non arriva piu'; si toglie se di la' risulta proprio cancellato;
/// - gli appuntamenti vecchi segnati qui non si mandano di la'; nella finestra di sempre (un mese) tutto resta com'era.
/// </summary>
public class StoricoCalendariTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "ghiotto_storico_" + Guid.NewGuid().ToString("N"));
    readonly Archivio arch;
    readonly CalendarioFinto google = new("google", true) { Storico = Sincronizzatore.GiorniDiStorico };
    readonly CalendarioFinto ms = new("microsoft", false) { Storico = Sincronizzatore.GiorniDiStorico };
    readonly Sincronizzatore sync;
    readonly List<string> log = new();
    DateTime adesso = DateTime.Today.AddHours(10);

    public StoricoCalendariTests()
    {
        arch = new Archivio(Path.Combine(dir, "dati.db"));
        sync = new Sincronizzatore(arch, new ICalendarioRemoto[] { google, ms }, () => adesso) { Log = log.Add };
    }
    public void Dispose() { arch.Dispose(); try { Directory.Delete(dir, true); } catch { } }

    Task<int> Sync() => sync.Sincronizza(CancellationToken.None);
    DateTime Giorni(int g, int ora = 16) => adesso.Date.AddDays(g).AddHours(ora);
    /// <summary>Passano le ore: la prossima sincronizzazione rilegge anche lo storico.</summary>
    void PassaLaPausa() => adesso = adesso.AddHours(7);

    [Fact]
    public async Task LaPrimaVolta_PortaQuiAncheGliAnniPassati()
    {
        google.Aggiungi("Dentista", Giorni(-60));
        google.Aggiungi("Dentista", Giorni(-400));
        google.Aggiungi("Oculista", Giorni(-3000));
        google.Aggiungi("Notaio", Giorni(-4000));                 // piu' di dieci anni fa: troppo indietro
        google.Aggiungi("Cardiologo", Giorni(10));
        google.Aggiungi("Tra due anni", Giorni(700));             // oltre l'anno: non ancora
        ms.Aggiungi("Commercialista", Giorni(-200));
        Assert.Equal(5, await Sync());
        var tutti = arch.Tutti().OrderBy(x => x.Inizio).ToList();
        Assert.Equal("Oculista | Dentista | Commercialista | Dentista | Cardiologo", string.Join(" | ", tutti.Select(x => x.Titolo)));
        Assert.Equal(new[] { "google", "google", "microsoft", "google", "google" }, tutti.Select(x => x.Fonte));
        // quelli gia' passati non devono bussare; quello a venire si'
        Assert.All(tutti.Where(x => x.Inizio < adesso), x => Assert.True(x.Avvisato && x.Confermato));
        Assert.False(tutti.Single(x => x.Titolo == "Cardiologo").Avvisato);
        // niente e' stato scritto di la'
        Assert.Equal(0, google.Creati + google.Aggiornati + google.Eliminati + ms.Creati + ms.Aggiornati + ms.Eliminati);
        // rifatta subito: niente di nuovo, niente doppioni
        Assert.Equal(0, await Sync());
        Assert.Equal(5, arch.Tutti().Count);
    }

    [Fact]
    public async Task NelRegistro_QuelliDelloStoricoSonoUnaRigaSola_SenzaTitoli()
    {
        for (int i = 0; i < 40; i++) google.Aggiungi("Visita riservata " + i, Giorni(-100 - i));
        google.Aggiungi("Cardiologo", Giorni(10));
        Assert.Equal(41, await Sync());
        Assert.Contains("google: storico, portati qui 40 eventi passati", log);
        Assert.DoesNotContain(log, r => r.Contains("Visita riservata"));
        Assert.Contains("google: importato 'Cardiologo'", log);        // quelli della finestra di sempre come prima
    }

    [Fact]
    public async Task LoStoricoSiLeggeOgniTanto_NonAOgniGiro()
    {
        google.Aggiungi("Dentista", Giorni(-400));
        await Sync();
        Assert.Contains("google: letto anche lo storico (dieci anni), 1 eventi in tutto", log);
        Assert.Contains("microsoft: letto anche lo storico (dieci anni), 0 eventi in tutto", log);
        log.Clear();
        Assert.Equal(adesso.AddDays(-Sincronizzatore.GiorniDiStorico), google.Letture[^1].Da);       // la prima volta: dieci anni
        Assert.Equal(adesso.AddDays(365), google.Letture[^1].A);
        adesso = adesso.AddMinutes(10);
        await Sync();
        Assert.DoesNotContain(log, r => r.Contains("storico"));
        Assert.Equal(adesso.AddDays(-30), google.Letture[^1].Da);                                    // dieci minuti dopo: il mese di sempre
        adesso = adesso.AddHours(5);
        await Sync();
        Assert.Equal(adesso.AddDays(-30), google.Letture[^1].Da);
        adesso = adesso.AddHours(1);                                                                 // sei ore dalla prima: di nuovo tutto
        await Sync();
        Assert.Equal(adesso.AddDays(-Sincronizzatore.GiorniDiStorico), google.Letture[^1].Da);
        Assert.Equal(adesso.AddDays(-Sincronizzatore.GiorniDiStorico), ms.Letture[^1].Da);
        Assert.Equal(4, google.Letture.Count);
    }

    [Fact]
    public async Task UnEventoArrivatoDopoNelPassato_EntraAlProssimoGiroDelloStorico()
    {
        await Sync();
        google.Aggiungi("Dentista", Giorni(-90));                 // segnato adesso sul telefono, con la data di tre mesi fa
        adesso = adesso.AddMinutes(10);
        Assert.Equal(0, await Sync());                            // il giro breve non guarda cosi' indietro
        Assert.Empty(arch.Tutti());
        PassaLaPausa();
        Assert.Equal(1, await Sync());
        Assert.Equal("Dentista", Assert.Single(arch.Tutti()).Titolo);
    }

    [Fact]
    public async Task SeLaReteNonVa_LoStoricoSiRiprovaAlGiroDopo()
    {
        google.Aggiungi("Dentista", Giorni(-400));
        google.Rotto = true;
        Assert.Equal(0, await Sync());
        Assert.Empty(arch.Tutti());
        google.Rotto = false;
        adesso = adesso.AddMinutes(10);
        Assert.Equal(1, await Sync());                            // non aspetta sei ore: la prima lettura non era riuscita
        Assert.Equal("Dentista", Assert.Single(arch.Tutti()).Titolo);
    }

    [Fact]
    public async Task CalendarioCollegatoDopo_LoStoricoArrivaSubito()
    {
        google.Scollegato = true;
        google.Aggiungi("Dentista", Giorni(-400));
        Assert.Equal(0, await Sync());
        adesso = adesso.AddMinutes(10);
        google.Scollegato = false;                                // fa l'accesso adesso
        Assert.Equal(1, await Sync());
        // scollegato e ricollegato (un altro giro di accesso): alla prima sincronizzazione si rilegge tutto
        google.Scollegato = true; adesso = adesso.AddMinutes(10); await Sync();
        google.Aggiungi("Oculista", Giorni(-500));
        google.Scollegato = false; adesso = adesso.AddMinutes(10);
        Assert.Equal(1, await Sync());
        Assert.Equal(2, arch.Tutti().Count);
    }

    [Fact]
    public async Task UnEventoVecchioCheNonArrivaPiu_QuiResta()
    {
        var vecchioG = google.Aggiungi("Dentista", Giorni(-200));
        var vecchioM = ms.Aggiungi("Commercialista", Giorni(-300));
        var recente = ms.Aggiungi("Barbiere", Giorni(-5));
        Assert.Equal(3, await Sync());
        // di la' spariscono senza dire niente (un calendario puo' smettere di dare gli eventi vecchi)
        google.Eventi.Remove(vecchioG); ms.Eventi.Remove(vecchioM); ms.Eventi.Remove(recente);
        PassaLaPausa();
        Assert.Equal(1, await Sync());
        var rimasti = arch.Tutti().OrderBy(x => x.Inizio).Select(x => x.Titolo).ToList();
        Assert.Equal(new[] { "Commercialista", "Dentista" }, rimasti);      // lo storico resta; quello del mese di sempre si toglie, come prima
        Assert.Equal(0, google.Eliminati + ms.Eliminati);
        // e non tornano doppi quando di la' ricompaiono
        ms.Eventi[vecchioM] = new EventoRemoto(vecchioM, "Commercialista", Giorni(-300), Giorni(-300).AddHours(1), DateTime.Now, false);
        PassaLaPausa();
        Assert.Equal(0, await Sync());
        Assert.Equal(2, arch.Tutti().Count);
    }

    [Fact]
    public async Task UnEventoVecchioCancellatoDavveroSuGoogle_SiToglieAncheQui()
    {
        var id = google.Aggiungi("Dentista", Giorni(-200));
        google.Aggiungi("Oculista", Giorni(-250));
        await Sync();
        google.CancellaDiLa(id);                                  // Google lo dice: "cancellato"
        adesso = adesso.AddMinutes(10);
        Assert.Equal(0, await Sync());                            // il giro breve non lo vede
        PassaLaPausa();
        Assert.Equal(1, await Sync());
        Assert.Equal("Oculista", Assert.Single(arch.Tutti()).Titolo);
    }

    [Fact]
    public async Task UnEventoVecchioCambiatoDiLa_SiAggiornaQui()
    {
        var id = ms.Aggiungi("Dentista", Giorni(-200));
        await Sync();
        ms.Cambia(id, e => e with { Titolo = "Dentista, otturazione", Inizio = Giorni(-201), Fine = Giorni(-201).AddHours(1) });
        PassaLaPausa();
        Assert.Equal(1, await Sync());
        var a = Assert.Single(arch.Tutti());
        Assert.Equal("Dentista, otturazione", a.Titolo);
        Assert.Equal(Giorni(-201), a.Inizio);
        Assert.True(a.Avvisato);                                  // resta passato: non bussa
        Assert.Equal(0, ms.Aggiornati);
    }

    [Fact]
    public async Task GliAppuntamentiVecchiSegnatiQui_NonSiMandanoDiLa()
    {
        arch.Salva(new Appuntamento { Titolo = "Idraulico", Inizio = Giorni(-100) });       // tre mesi fa, mai mandato
        arch.Salva(new Appuntamento { Titolo = "Barbiere", Inizio = Giorni(-10) });         // dieci giorni fa: come prima, ci va
        arch.Salva(new Appuntamento { Titolo = "Dentista", Inizio = Giorni(3) });
        Assert.Equal(4, await Sync());
        Assert.Equal(new[] { "Barbiere", "Dentista" }, google.Vivi.OrderBy(e => e.Inizio).Select(e => e.Titolo));
        Assert.Equal(new[] { "Barbiere", "Dentista" }, ms.Vivi.OrderBy(e => e.Inizio).Select(e => e.Titolo));
        Assert.Equal(3, arch.Tutti().Count);
    }

    [Fact]
    public async Task LoStessoImpegnoGiaSegnatoQui_NonDiventaDoppio()
    {
        var mio = arch.Salva(new Appuntamento { Titolo = "Dentista", Inizio = Giorni(-100), Avvisato = true, Confermato = true });
        google.Aggiungi("dentista", Giorni(-100));                // lo stesso, scritto anche sul telefono
        ms.Aggiungi("Dentista", Giorni(-100));
        Assert.Equal(0, await Sync());
        var a = Assert.Single(arch.Tutti());
        Assert.Equal(mio.Id, a.Id);
        Assert.Equal("locale", a.Fonte);
        Assert.Equal(2, arch.Collegamenti().Count);
        Assert.Equal(0, google.Creati + ms.Creati);
        PassaLaPausa();
        Assert.Equal(0, await Sync());
        Assert.Single(arch.Tutti());
    }

    // ---- deciso dall'utente il 23 dicembre ("Solo da Ghiotto"): un impegno piu' vecchio di un mese cancellato in Ghiotto
    // sparisce solo da Ghiotto; su Google e su Outlook resta. Per quelli dell'ultimo mese e quelli a venire tutto come prima.
    [Fact]
    public async Task UnoVecchioCancellatoQui_DiLaResta_EQuiNonTorna()
    {
        var idG = google.Aggiungi("Dentista", Giorni(-200));
        var idM = ms.Aggiungi("Commercialista", Giorni(-300));
        await Sync();
        foreach (var a in arch.Tutti()) { a.Cancellato = true; arch.Salva(a); }       // tolti dal calendario di Ghiotto
        adesso = adesso.AddMinutes(10);
        Assert.Equal(0, await Sync());
        Assert.Equal(0, google.Eliminati + ms.Eliminati + google.Aggiornati + ms.Aggiornati);
        Assert.False(google.Eventi[idG].Cancellato);              // su Google c'e' ancora
        Assert.True(ms.Eventi.ContainsKey(idM));                  // e su Outlook pure
        // e lo storico, quando si rilegge, non li riporta in Ghiotto
        PassaLaPausa();
        Assert.Equal(0, await Sync());
        Assert.Empty(arch.Tutti());
        PassaLaPausa();
        Assert.Equal(0, await Sync());
        Assert.Empty(arch.Tutti());
        Assert.Equal(0, google.Eliminati + ms.Eliminati);
        // nemmeno se di la' intanto lo ritoccano (cambia il nome): qui era stato tolto, resta tolto
        google.Cambia(idG, e => e with { Titolo = "Dentista (igiene)" });
        PassaLaPausa();
        Assert.Equal(0, await Sync());
        Assert.Empty(arch.Tutti());
    }

    [Fact]
    public async Task UnoDellUltimoMeseOFuturoCancellatoQui_SiCancellaAncheDiLa_ComePrima()
    {
        var recente = google.Aggiungi("Barbiere", Giorni(-5));
        var futuro = ms.Aggiungi("Oculista", Giorni(4));
        await Sync();
        foreach (var a in arch.Tutti()) { a.Cancellato = true; arch.Salva(a); }
        adesso = adesso.AddMinutes(10);
        Assert.Equal(2, await Sync());
        Assert.True(google.Eventi[recente].Cancellato);
        Assert.False(ms.Eventi.ContainsKey(futuro));
        Assert.Equal(1, google.Eliminati); Assert.Equal(1, ms.Eliminati);
    }

    [Fact]
    public async Task UnoSegnatoQuiEMandatoDiLa_DiventatoVecchio_CancellatoQuiDiLaResta()
    {
        var mio = arch.Salva(new Appuntamento { Titolo = "Idraulico", Inizio = Giorni(-3) });
        Assert.Equal(2, await Sync());                            // mandato a Google e a Outlook
        adesso = adesso.AddDays(60);                              // due mesi dopo e' un impegno vecchio
        var a = arch.PerId(mio.Id)!; a.Cancellato = true; arch.Salva(a);
        Assert.Equal(0, await Sync());
        Assert.Single(google.Vivi); Assert.Single(ms.Vivi);
        Assert.Equal(0, google.Eliminati + ms.Eliminati);
        Assert.Empty(arch.Tutti());
        PassaLaPausa();
        Assert.Equal(0, await Sync());
        Assert.Empty(arch.Tutti());                               // e non rientra da Google come se fosse nuovo
    }

    [Fact]
    public async Task UnoVecchioCambiatoQui_DiLaRestaComEra()
    {
        var id = google.Aggiungi("Dentista", Giorni(-200));
        await Sync();
        var a = Assert.Single(arch.Tutti());
        a.Titolo = "Dentista, prima visita"; a.Inizio = Giorni(-199); a.Fine = Giorni(-199).AddHours(1); arch.Salva(a);
        adesso = adesso.AddMinutes(10);
        Assert.Equal(0, await Sync());
        Assert.Equal(0, google.Aggiornati);
        Assert.Equal("Dentista", google.Eventi[id].Titolo);
        Assert.Equal(Giorni(-200), google.Eventi[id].Inizio);
        PassaLaPausa();
        Assert.Equal(0, await Sync());
        Assert.Equal("Dentista, prima visita", Assert.Single(arch.Tutti()).Titolo);      // qui resta come l'ho cambiato
    }

    [Fact]
    public async Task UnoVecchioSpostatoQuiAUnGiornoCheDeveVenire_EUnImpegnoDiAdesso_VaAncheDiLa()
    {
        var id = google.Aggiungi("Dentista", Giorni(-40));
        await Sync();
        var a = Assert.Single(arch.Tutti());
        a.Inizio = Giorni(7); a.Fine = Giorni(7).AddHours(1); a.Avvisato = false; a.Confermato = false; arch.Salva(a);
        adesso = adesso.AddMinutes(10);
        Assert.Equal(1, await Sync());
        Assert.Equal(1, google.Aggiornati);
        Assert.Equal(Giorni(7), google.Eventi[id].Inizio);
        Assert.Equal("Dentista", Assert.Single(arch.Tutti()).Titolo);
    }

    [Fact]
    public async Task UnoVecchioToltoQui_SeDiLaLoCancellanoDavvero_NonSuccedeNiente()
    {
        var id = google.Aggiungi("Dentista", Giorni(-200));
        await Sync();
        var a = Assert.Single(arch.Tutti()); a.Cancellato = true; arch.Salva(a);
        adesso = adesso.AddMinutes(10); await Sync();
        google.CancellaDiLa(id);
        PassaLaPausa();
        Assert.Equal(0, await Sync());
        Assert.Empty(arch.Tutti());
        Assert.Empty(arch.Collegamenti());                        // non c'e' piu' da nessuna parte: il collegamento si scioglie
        Assert.Equal(0, google.Eliminati);
    }

    [Fact]
    public async Task ChiNonHaStorico_RestaAlMeseDiSempre()
    {
        var senza = new CalendarioFinto("google", true);
        var s2 = new Sincronizzatore(arch, new ICalendarioRemoto[] { senza }, () => adesso);
        senza.Aggiungi("Troppo vecchio", Giorni(-60));
        senza.Aggiungi("Barbiere", Giorni(-5));
        Assert.Equal(1, await s2.Sincronizza());
        Assert.Equal(adesso.AddDays(-30), senza.Letture[^1].Da);
        Assert.Equal("Barbiere", Assert.Single(arch.Tutti()).Titolo);
    }

    [Fact]
    public async Task TantiEventi_SiPortanoQuiInFretta_ELeVolteDopoNonCostanoNiente()
    {
        for (int i = 0; i < 3000; i++) google.Aggiungi("Impegno " + i, Giorni(-3 - i, 9 + i % 8));
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal(3000, await Sync());
        var prima = sw.Elapsed;
        Assert.Equal(3000, arch.Tutti().Count);
        adesso = adesso.AddMinutes(10); sw.Restart();
        Assert.Equal(0, await Sync());                            // giro breve
        var breve = sw.Elapsed;
        PassaLaPausa(); sw.Restart();
        Assert.Equal(0, await Sync());                            // giro con lo storico, senza novita'
        var lungo = sw.Elapsed;
        Assert.True(prima < TimeSpan.FromSeconds(60) && breve < TimeSpan.FromSeconds(5) && lungo < TimeSpan.FromSeconds(5), $"prima {prima}, breve {breve}, storico {lungo}");
    }

    // ------------------------------------------------------------------ tante scritture insieme
    [Fact]
    public void ScrittureInBlocco_NonAspettanoIlDisco_PoiTornaTuttoComePrima_ENonSiPerdeNiente()
    {
        long prima = arch.SicurezzaScritture();
        Assert.True(prima >= 2, "di solito ogni scrittura aspetta il disco: " + prima);
        using (arch.ScrittureInBlocco())
        {
            Assert.Equal(1, arch.SicurezzaScritture());
            using (arch.ScrittureInBlocco()) arch.Salva(new Appuntamento { Titolo = "Dentista", Inizio = Giorni(-100) });
            Assert.Equal(1, arch.SicurezzaScritture());           // quello di fuori e' ancora aperto
            arch.Salva(new Appuntamento { Titolo = "Oculista", Inizio = Giorni(-50) });
        }
        Assert.Equal(prima, arch.SicurezzaScritture());
        var b = arch.ScrittureInBlocco(); b.Dispose(); b.Dispose();        // chiuso due volte: conta una
        Assert.Equal(prima, arch.SicurezzaScritture());
        using (arch.ScrittureInBlocco()) Assert.Equal(1, arch.SicurezzaScritture());
        // riaperto l'archivio c'e' tutto
        using var di_nuovo = new Archivio(Path.Combine(dir, "dati.db"));
        Assert.Equal(new[] { "Dentista", "Oculista" }, di_nuovo.Tutti().OrderBy(x => x.Inizio).Select(x => x.Titolo));
    }

    [Fact]
    public async Task DopoAverPortatoQuiLoStorico_LeScrittureTornanoSicure()
    {
        long prima = arch.SicurezzaScritture();
        for (int i = 0; i < 300; i++) google.Aggiungi("Impegno " + i, Giorni(-40 - i));
        Assert.Equal(300, await Sync());
        Assert.Equal(prima, arch.SicurezzaScritture());
    }

    // ------------------------------------------------------------------ col cervello: le domande sul passato li trovano
    [Fact]
    public void QuandoSonoAndatoDalDentista_TrovaQuelloDiGoogleDiUnAnnoFa()
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        var g = new CalendarioFinto("google", true) { Storico = Sincronizzatore.GiorniDiStorico };
        var sinc = new Sincronizzatore(s.Arch, new ICalendarioRemoto[] { g }, () => s.Adesso);
        g.Aggiungi("Dentista", new DateTime(2025, 6, 26, 16, 0, 0));
        g.Aggiungi("Dentista", new DateTime(2024, 3, 5, 9, 0, 0));
        Assert.Equal(2, sinc.Sincronizza().Result);
        s.Dice("Ehi Ghiotto, quando sono andato dal dentista l'anno scorso?", wake: true);
        Assert.Contains("26 giugno", s.UltimaRisposta);
        Assert.DoesNotContain("marzo", s.UltimaRisposta);
        s.Dice("Ehi Ghiotto, quando sono andato dal dentista nel 2024?", wake: true);
        Assert.Contains("5 marzo", s.UltimaRisposta);
    }
}
