using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>Conversazioni intere giocate nel simulatore. Ogni scenario e' un problema vero segnalato dal papa'.</summary>
public class ScenariTests
{
    static Appuntamento App(Simulatore s, string titolo, int giorni, int ora) =>
        s.Arch.Salva(new Appuntamento { Titolo = titolo, Inizio = s.Adesso.Date.AddDays(giorni).AddHours(ora) });

    /// <summary>Foto 1: mentre leggeva gli impegni il papa' ha detto "fammi vedere le mail" e la sua eco
    /// + la frase erano diventate un appuntamento "un impegno la visita al dentista ti serve altro fammi vedere le mail".</summary>
    [Fact]
    public void EcoPiuRichiesta_NonCreaAppuntamenti()
    {
        using var s = new Simulatore();
        App(s, "visita al dentista", 1, 12);
        s.MentreParla(dice => "e un impegno la visita al dentista ti serve altro fammi vedere le mail");
        s.Scrive("che impegni ho domani");
        Assert.Single(s.Arch.Tutti());                                         // nessun appuntamento nuovo
        Assert.Contains(s.Registro, r => r == "[interrotto]");                 // si e' fermato
        Assert.Contains("mail", s.UltimaRisposta, StringComparison.OrdinalIgnoreCase);   // e ha fatto quello chiesto
    }

    /// <summary>Foto 1-2: "cancellali" mentre legge l'elenco lo ferma; poi "Tutti." vale come si'.</summary>
    [Fact]
    public void Cancellali_MentreLegge_PoiTutti()
    {
        using var s = new Simulatore();
        App(s, "visita al dentista", 1, 12); App(s, "farmacia", 1, 16);
        s.MentreParla(dice => "a mezzogiorno la visita cancellali");
        s.Scrive("che impegni ho domani");
        Assert.Contains(s.Registro, r => r == "[interrotto]");
        Assert.Contains("Li cancello tutti?", s.UltimaRisposta);
        s.Dice("Tutti.");
        Assert.Contains("Sei sicuro", s.UltimaRisposta);
        s.Dice("sì");
        Assert.Empty(s.Arch.Tutti());
    }

    /// <summary>"basta" detto dalla TV mentre parla: non si ferma. "fermati": si ferma.</summary>
    [Fact]
    public void Basta_NonFerma_Fermati_Si()
    {
        using var s = new Simulatore();
        App(s, "dentista", 1, 12);
        s.MentreParla(dice => "basta");
        s.Scrive("che impegni ho domani");
        Assert.DoesNotContain("[interrotto]", s.Registro);
        s.MentreParla(dice => "domani hai fermati");
        s.Scrive("che impegni ho domani");
        Assert.Contains("[interrotto]", s.Registro);
    }

    /// <summary>"dimmi gli appuntamenti di domani" scritto dopo una ricerca mail (prima cercava le mail di domani).</summary>
    [Fact]
    public void AppuntamentiDiDomani_DopoRicercaMail()
    {
        using var s = new Simulatore();
        App(s, "dentista", 1, 12);
        s.Scrive("cerca le mail di paypal");
        Assert.Contains("restringa il campo", s.UltimaRisposta);
        var cercate = s.Posta.Cercate.Count;
        s.Scrive("dimmi gli appuntamenti di domai");
        Assert.Contains("dentista", s.UltimaRisposta);
        Assert.Equal(cercate, s.Posta.Cercate.Count);
    }

    /// <summary>Mese da solo: chiede. "no" -> ho capito male, non fa niente.</summary>
    [Fact]
    public void MeseDaSolo_Chiede()
    {
        using var s = new Simulatore();
        s.Scrive("gennaio");
        Assert.Equal("Vuoi sapere gli appuntamenti di gennaio?", s.UltimaRisposta);
        s.Dice("no");
        Assert.StartsWith("Ok, allora forse ho capito male", s.UltimaRisposta);
    }

    /// <summary>Ricerca mail: il mese senza anno fa chiedere l'anno; poi cerca davvero in quel mese.</summary>
    [Fact]
    public void Mail_Mese_ChiedeAnno()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, cerca le mail di paypal");
        s.Dice("novembre");
        Assert.StartsWith("Di che anno?", s.UltimaRisposta);
        s.Dice("l'anno scorso");
        Assert.Contains("Ho trovato una mail", s.UltimaRisposta);
    }

    /// <summary>"Ti serve altro?" e nessuno risponde: resta in piedi ad ascoltare 30 secondi, e li' una risposta corta vale
    /// anche senza il nome: "ok" non lo fa dormire (e' un si': "Dimmi!"), "no" si'. (ASCOLTO-30, deciso dall'utente il 23
    /// dicembre; prima NON si addormentava da solo, e con ASCOLTO-5 passati i 5 secondi senza il nome non sentiva piu'.)</summary>
    [Fact]
    public void TiServeAltro_Silenzio_RestaInPiediTrentaSecondi_PoiOk()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, che ore sono?");
        Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
        s.Silenzio().Passano(20);
        Assert.False(s.Dorme);
        s.Dice("ok");                                      // senza nome, dopo venti secondi: e' in piedi, lo sente
        Assert.Equal("Dimmi!", s.UltimaRisposta);
        s.Passano(3);
        Assert.False(s.Dorme);
    }

    [Fact]
    public void TiServeAltro_Silenzio_RestaInPiediTrentaSecondi_PoiNo()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, che ore sono?");
        Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
        s.Silenzio().Passano(20);
        Assert.False(s.Dorme);
        s.Dice("no");                                      // senza nome, dopo venti secondi: e' in piedi, lo sente
        Assert.Equal(Cervello.FraseDormo, s.UltimaRisposta);
        s.Passano(3);
        Assert.True(s.Dorme);
    }

    /// <summary>...e se per 30 secondi nessuno dice niente lo dice, si addormenta e sparisce: da li' senza il nome non sente piu',
    /// e la domanda "Ti serve altro?" e' caduta (col nome "ok" e' un si' senza domanda, "no" non lo manda a dormire un'altra volta).</summary>
    [Fact]
    public void TiServeAltro_TrentaSecondiDiSilenzio_TornaADormire_PoiSoloColNome()
    {
        foreach (var (frase, risposta) in new[] { ("ok", "Ok! Ti serve altro?"), ("no", "Va bene. Ti serve altro?") })
        {
            using var s = new Simulatore();
            s.Dice("Ehi Ghiotto, che ore sono?");
            s.Silenzio().Passano(120);
            Assert.True(s.Dorme && s.Nascosto, s.ToString());
            Assert.True(s.Dorme && s.Nascosto, s.ToString());
            int detto = s.Detto.Count;
            s.Dice(frase);                                 // senza nome, dopo due minuti: non lo sente
            Assert.Equal(detto, s.Detto.Count);
            Assert.True(s.Dorme && s.Nascosto, s.ToString());
            s.Dice("Ghiotto, " + frase);                   // col nome si sveglia
            Assert.Equal(risposta, s.UltimaRisposta);
            Assert.False(s.Nascosto);
        }
    }

    /// <summary>...e detto subito "no" vale senza il nome, come sempre.</summary>
    [Fact]
    public void TiServeAltro_NoSubito_SenzaNome()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, che ore sono?");
        Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
        s.Passano(3);
        s.Dice("no");
        Assert.Equal(Cervello.FraseDormo, s.UltimaRisposta);
        s.Passano(3);
        Assert.True(s.Dorme);
    }

    /// <summary>"grazie" da solo: "Prego! Ti serve altro?" (non va a dormire).</summary>
    [Fact]
    public void Grazie_DaSolo()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, che ore sono?");
        s.Dice("grazie");
        Assert.Equal("Prego! Ti serve altro?", s.UltimaRisposta);
        Assert.False(s.Dorme);
    }

    /// <summary>Chiacchiere in casa senza il nome mentre dorme: ignorate.</summary>
    [Fact]
    public void Chiacchiere_SenzaNome_Ignorate()
    {
        using var s = new Simulatore();
        s.Dice("che impegni ho domani", wake: false);
        s.Dice("ho giocato al lotto", wake: false);
        Assert.Empty(s.Detto);
    }

    /// <summary>"nasconditi" durante il saluto all'avvio: lo interrompe e si nasconde.</summary>
    [Fact]
    public void Nasconditi_DuranteIlSaluto()
    {
        using var s = new Simulatore();
        s.MentreParla(dice => "nasconditi");
        s.Conv.Rispondi(new Risposta("Buongiorno umano, oggi non hai impegni.")).Wait();
        s.Conv.Finito().Wait();
        Assert.Contains("[interrotto]", s.Registro);
        Assert.True(s.Nascosto);
        Assert.Contains(s.Registro, r => r.Contains("[Nascondi]"));
    }

    /// <summary>"mail" da solo: chiede cosa cercare, non cerca "la posta".</summary>
    [Fact]
    public void MailDaSola_Chiede()
    {
        // (chiesto dall'utente il 23 dicembre: "mail", "fammi vedere le mail" le mostrano tutte; si chiede solo a chi ne cerca una)
        using var s = new Simulatore();
        s.Scrive("cerca una mail");
        Assert.StartsWith("Che mail cerchi?", s.UltimaRisposta);
        Assert.Empty(s.Posta.Cercate);
        s.Dice("paypal");
        Assert.StartsWith("Ho trovato 3 email", s.UltimaRisposta);
    }

    [Fact]
    public void MailDaSola_LeMostraTutte()
    {
        using var s = new Simulatore();
        s.Scrive("mail");
        Assert.StartsWith("Ho trovato", s.UltimaRisposta);
        Assert.Contains(s.Posta.Cercate, c => c.Trim().Length == 0);
    }

    /// <summary>Foto: "A che ora e mostramile umildi" -> non "Oggi non hai impegni".</summary>
    [Fact]
    public void FraseStorpiata_Chiede()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, a che ora e mostramile umildi");
        Assert.DoesNotContain("non hai impegni", s.UltimaRisposta);
        Assert.StartsWith("Che mail cerchi?", s.UltimaRisposta);
    }

    /// <summary>Promemoria: bussa, poi parla; "ho capito" lo chiude.</summary>
    [Fact]
    public void Promemoria_BussaPoiParla_HoCapito()
    {
        using var s = new Simulatore();
        var a = App(s, "dentista", 0, 11);
        var p = new EventoPromemoria(a, s.Cervello.TestoPromemoria(a, s.Adesso), false);
        var t = s.Conv.Promemoria(p);
        var i = s.Registro.IndexOf("[toc toc]");
        Assert.True(i >= 0 && s.Registro[i + 1].StartsWith("Ghiotto:"));     // prima bussa, poi parla
        s.Dice("ho capito");
        Assert.False(s.Conv.PromemoriaInCorso);
    }
}

public class AppenaAddormentatoTests
{
    static Appuntamento App(Simulatore s, string titolo, int giorni, int ora) =>
        s.Arch.Salva(new Appuntamento { Titolo = titolo, Inizio = s.Adesso.Date.AddDays(giorni).AddHours(ora) });

    /// <summary>Video: "No" -> "vado a fare un pisolino", poi dopo 6 s "gennaio" senza il nome: veniva ignorato.</summary>
    [Fact]
    public void Gennaio_SubitoDopoIlPisolino()
    {
        using var s = new Simulatore();
        App(s, "dentista", 30, 10);
        s.Scrive("che ore sono");
        s.Dice("No.");
        Assert.Contains("a dopo", s.UltimaRisposta);
        Assert.Equal(ModoAscolto.ParolaMagica, s.Modo);      // nascosto: solo col nome
        // finito il pisolino si nasconde: senza il nome non sente piu' niente (la TV non puo' fargli fare nulla)
        Assert.True(s.Nascosto);
        s.Passano(6);
        int prima = s.Detto.Count;
        s.Dice("Gennaio");
        Assert.Equal(prima, s.Detto.Count);
        s.Dice("Ehi Ghiotto, gennaio");
        Assert.False(s.Nascosto);
        Assert.True(s.UltimaRisposta.Contains("gennaio", StringComparison.OrdinalIgnoreCase), s + "\n" + string.Join("\n", s.Log));
    }

    [Fact]
    public void SubitoDopoIlPisolino_OkGrazieRumoriIgnorati()
    {
        using var s = new Simulatore();
        s.Scrive("che ore sono");
        s.Dice("No.");
        int n = s.Detto.Count;
        foreach (var f in new[] { "Ok.", "Grazie.", "No.", "Sì.", "Ciao.", "eh", "My name is" }) s.Dice(f);
        Assert.Equal(n, s.Detto.Count);
    }

    [Fact]
    public void SilenzioDopoIlPisolino_NonLoTieneSveglio()
    {
        using var s = new Simulatore();
        s.Scrive("che ore sono");
        s.Dice("No.");
        s.Passano(8);
        s.Silenzio();                                  // il motore voce: 8 s senza niente
        Assert.True(s.Dorme);
        int n = s.Detto.Count;
        s.Dice("Gennaio");
        Assert.Equal(n, s.Detto.Count);                // ora serve il nome
    }

    [Fact]
    public void DopoQuindiciSecondi_SoloColNome()
    {
        using var s = new Simulatore();
        s.Scrive("che ore sono");
        s.Dice("No.");
        s.Passano(20);
        Assert.Equal(ModoAscolto.ParolaMagica, s.Modo);
        int n = s.Detto.Count;
        s.Dice("Gennaio");
        Assert.Equal(n, s.Detto.Count);
    }
}

public class ForseNomeTests
{
    /// <summary>Log 18:34:58: il rilevatore ha sentito il nome ma poco sicuro (2 conferme su 4): veniva ignorato.</summary>
    [Fact]
    public void ForseNome_PoiRichiesta_Risponde()
    {
        using var s = new Simulatore();
        s.Conv.ForseNome();
        s.Dice("che appuntamenti ho domani");
        Assert.Contains("Domani", s.UltimaRisposta);
    }

    [Fact]
    public void ForseNome_PoiRumoreOkGrazie_ResteZitto()
    {
        using var s = new Simulatore();
        s.Conv.ForseNome();
        foreach (var f in new[] { "Ok.", "Grazie.", "eh", "Thank you", "sì" }) s.Dice(f);
        Assert.Empty(s.Detto);
    }

    [Fact]
    public void ForseNome_DueVolte_SiSveglia()
    {
        using var s = new Simulatore();
        s.Conv.ForseNome();
        s.Passano(4);
        s.Conv.ForseNome();
        s.Conv.Finito().Wait();
        Assert.True(s.Detto.Count == 1, s + "\n" + string.Join("\n", s.Log));
    }

    [Fact]
    public void ForseNome_DopoQualcheSecondo_SoloColNome()
    {
        using var s = new Simulatore();
        s.Conv.ForseNome();
        s.Passano(20);
        s.Dice("che appuntamenti ho domani");
        Assert.Empty(s.Detto);
    }
}

public class VideoBolloAutoTests
{
    /// <summary>Video: "Fissa appuntamento domani bollo auto" / "Alle dieci" / poi la coda della sua voce
    /// ("Ti serve altro?" capito "Chi sia una altra") -> "Questo non lo so fare"; poi "No" -> "Va bene. Ti serve altro?".</summary>
    [Fact]
    public void BolloAuto_CodaDellaSuaVoce_PoiNo()
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto!", wake: true);
        s.Dice("Fissa appuntamento domani Bollo Auto.");
        Assert.Contains("A che ora", s.UltimaRisposta);
        s.Dice("Alle dieci.");
        Assert.Equal("Domani alle 10 hai il bollo auto: giusto?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        s.Dice("Sì.");
        Assert.Contains("Te lo ricordo mezz'ora prima", s.UltimaRisposta);
        int n = s.Detto.Count;
        s.Dice("Chi sia una altra");                          // subito dopo: e' la sua eco
        Assert.Equal(n, s.Detto.Count);
        s.Dice("No");
        Assert.Contains("a dopo", s.UltimaRisposta);
        Assert.Single(s.Arch.Tutti());
    }

    /// <summary>Il papa' ha detto solo "No": "ti sei morto" e' la coda di "Ti serve altro?".</summary>
    [Fact]
    public void EcoDiTiServeAltro_PiuNo_VaADormire()
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto!", wake: true);
        s.Dice("Fissa appuntamento domani Bollo Auto.");
        s.Dice("Alle dieci.");
        s.Conferma();                                         // "…giusto?" -> sì
        Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
        s.Dice("Ti sei morto no");
        Assert.Contains(s.Log, l => l.Contains("eco + risposta") || l.Contains("coda della sua voce"));
        Assert.Contains("a dopo", s.UltimaRisposta);
    }

    [Fact]
    public void NonLoSoFare_PoiNo_VaADormire()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = f => f.Contains("volo") ? ("ALTRO", 0.9f) : ("NONCAPITO", 0.1f);
        s.Dice("Ghiotto, prenotami un volo per Parigi", wake: true);
        Assert.True(s.UltimaRisposta.StartsWith("Scusa, non ho capito"), string.Join(" | ", s.Detto));
        s.Dice("No");
        Assert.Contains("a dopo", s.UltimaRisposta);
    }
}

/// <summary>Dal banco di prova audio: la coda della sua voce attaccata alla risposta del papa'.</summary>
public class BancoCodaTests
{
    [Fact]
    public void Dimmi_PoiDiMeHoFatto_ValeHoFatto()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto", wake: true);
        s.Dice("di me ho fatto");
        Assert.Contains(s.Log, l => l.Contains("coda della sua voce"));
    }

    /// <summary>Banco #42: "Dimmi!" e subito l'appuntamento: la frase e' cominciata durante la sua voce.</summary>
    [Fact]
    public void Dimmi_EcoAttaccataAllAppuntamento()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto", wake: true);
        s.Conv.Sentito("Dimè il venti dicembre alle sei di sera cena da Mario.", false, eco: true);
        s.Conv.Finito().Wait();
        Assert.EndsWith("giusto?", s.UltimaRisposta);
        Assert.Contains("cena da mario", s.UltimaRisposta, StringComparison.OrdinalIgnoreCase);
        s.Dice("sì");
        Assert.DoesNotContain("dim", s.Arch.Tutti().Single().Titolo);
    }

    [Theory]
    [InlineData("nascondo.")]
    [InlineData("Nasconti, ci nascondi.")]
    public void MentreParla_NascondiStorpiato(string sentito)
    {
        using var s = new Simulatore();
        s.MentreParla(_ => sentito);
        s.Scrive("che impegni ho domani");
        Assert.True(s.Nascosto, s.ToString());
    }

    [Fact]
    public void Classificatore_GrazieSenzaGrazie_NonDicePrego()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("GRAZIE", 0.61f);
        s.Dice("Ehi Ghiotto", wake: true);
        s.Dice("che impegno tu mano?");
        Assert.DoesNotContain("Prego", s.UltimaRisposta);
    }

    [Fact]
    public void TiServeAltro_NoGround_VaADormire()
    {
        using var s = new Simulatore();
        s.Scrive("che ore sono");
        s.Dice("No ground.");
        Assert.Contains("a dopo", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("Basta.")]
    [InlineData("niente")]
    public void TiServeAltro_Basta_VaADormire(string frase)
    {
        using var s = new Simulatore();
        s.Scrive("che ore sono");
        s.Passano(3);
        s.Dice(frase);
        Assert.Contains("a dopo", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("no aspetta")]
    [InlineData("no il dentista")]
    public void NoSeguitoDaParoleItaliane_NonSiTaglia(string frase)
    {
        Assert.Equal("no aspetta".Length > 0, true);
        using var s = new Simulatore();
        s.Scrive("che ore sono");
        s.Dice(frase);
        Assert.DoesNotContain(s.Log, l => l.Contains("risposta + rumore"));
    }

    [Theory]
    [InlineData("ti sei morto no", "Ti serve altro?", "no")]
    [InlineData("di me ho fatto", "Dimmi!", "ho fatto")]
    [InlineData("dimmi gli appuntamenti di domani", "Dimmi!", "gli appuntamenti di domani")]
    public void TogliInizioSuo(string sentito, string detto, string atteso)
        => Assert.Contains(atteso, MentreParla.TogliInizioSuo(sentito, detto));

    [Theory]
    [InlineData("che ore sono", "Ti serve altro?")]
    [InlineData("domani alle dieci dentista", "Ti serve altro?")]
    [InlineData("cancella il dentista", "Domani hai 2 impegni: a mezzogiorno la visita al dentista e alle 16 in farmacia. Ti serve altro?")]
    public void TogliInizioSuo_NonTocca(string sentito, string detto)
        => Assert.Empty(MentreParla.TogliInizioSuo(sentito, detto));
}

/// <summary>Dal banco di prova: "impegni" e "domani" capiti male non devono creare appuntamenti strani.</summary>
public class BancoStorpiatiTests
{
    [Fact]
    public void EgnoDomani_ChiedeGliImpegniDiDomani()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = null;   // qui si provano le regole da sole (col classificatore risponde subito, senza chiedere)
        s.Dice("Ehi Ghiotto, Egnò domani.", wake: true);
        Assert.Contains("impegni di domani", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        s.Dice("sì");
        Assert.Contains("Domani", s.UltimaRisposta);
    }

    [Fact]
    public void CheImpegnoTuMano_ProponeDomani()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto", wake: true);
        s.Dice("che impegno tu mano?");
        Assert.Contains("impegni di domani", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("Ehi Ghiotto, dentista domani")]
    [InlineData("Ehi Ghiotto, parrucchiere domani")]
    [InlineData("Ehi Ghiotto, segna pizza domani")]
    public void TitoloVeroConGiorno_ChiedeLOra(string frase)
    {
        using var s = new Simulatore();
        s.Dice(frase, wake: true);
        Assert.Contains("A che ora", s.UltimaRisposta);
    }
}

/// <summary>Dal banco delle frasi varie.</summary>
public class BancoFrasiTests
{
    [Fact]
    public void MartediDettoDiMartedi_OraPassata_EMartediProssimo()
    {
        using var s = new Simulatore();      // martedi' 15 dicembre 2026, ore 10
        s.Segna("Ehi Ghiotto, martedì alle 9 e 45 ho l'oculista", wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(2026, 12, 22, 9, 45, 0), a.Inizio);
    }

    [Fact]
    public void MartediDettoDiMartedi_OraFutura_EOggi()
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, martedì alle 18 ho l'oculista", wake: true);
        Assert.Equal(new DateTime(2026, 12, 15, 18, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    [Fact]
    public void CancellaColDentista()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.Dice("Ehi Ghiotto, cancella l'appuntamento di domani col dentista", wake: true);
        Assert.Contains("dentista", s.UltimaRisposta);
        Assert.DoesNotContain("Non trovo", s.UltimaRisposta);
    }

    [Fact]
    public void MettiClassificatoComeSposta_CreaNuovo()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("SPOSTA", 0.68f);
        s.Segna("Ehi Ghiotto, metti il bollo auto sabato alle quattro meno un quarto", wake: true, parte: "di pomeriggio");
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(2026, 12, 19, 15, 45, 0), a.Inizio);
    }
}

/// <summary>Dal banco audio, giro 3.</summary>
public class BancoGiro3Tests
{
    [Theory]
    [InlineData("Ehi Ghiotto, Le sono.")]
    [InlineData("Ehi Ghiotto, chi le sono")]
    [InlineData("Ehi Ghiotto, chiude sono")]
    [InlineData("Ehi Ghiotto, chi ore sono?")]
    public void CheOreSono_Storpiato(string frase)
    {
        using var s = new Simulatore();
        s.Dice(frase, wake: true);
        Assert.StartsWith("Sono le", s.UltimaRisposta);
    }

    [Fact]
    public void SonoLeDieci_NonEUnaDomanda()
        => Assert.NotEqual(Tipo.ChiedeOra, Interprete.Capisci("sono le dieci", new DateTime(2026, 12, 15, 10, 0, 0)).Tipo);

    [Fact]
    public void Cerca_EsempreLeMail()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.5f);
        s.Dice("Ehi Ghiotto, cerca le mie di Ray Paul.", wake: true);
        Assert.NotEmpty(s.Posta.Cercate);
    }

    [Fact]
    public void Dimmi_PoiSiCancello()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.Dice("Ehi Ghiotto", wake: true);
        s.Conv.Sentito("dimmi. Sì, cancello.", false, eco: true);
        s.Conv.Finito().Wait();
        // il comando si capisce ancora; ma "cancello" senza dire che cosa non propone piu' il primo del calendario (era il
        // dentista): chiede "Quale?" (deciso dall'utente), e la risposta porta alla solita conferma
        Assert.True(s.UltimaRisposta == "Quale?", s + "\n" + string.Join("\n", s.Log));
        s.Passano(3); s.Dice("il dentista", wake: false);
        Assert.True(s.UltimaRisposta == "Cancello la visita al dentista di domani a mezzogiorno?", s + "\n" + string.Join("\n", s.Log));
    }
}


/// <summary>Conferma di una cancellazione: i "no" detti in tanti modi non cancellano MAI; i "si'" cancellano.</summary>
public class ConfermaCancellaTests
{
    static Simulatore Chiede()
    {
        var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.Dice("Ehi Ghiotto, cancella il dentista", wake: true);
        Assert.Contains("?", s.UltimaRisposta);
        return s;
    }

    [Theory]
    [InlineData("no")] [InlineData("No.")] [InlineData("no no")] [InlineData("nono")] [InlineData("no aspetta")]
    [InlineData("lascia stare")] [InlineData("non cancellare")] [InlineData("no, non cancellarlo")] [InlineData("ma no")]
    [InlineData("ok no")] [InlineData("Ok, no.")] [InlineData("no grazie")] [InlineData("aspetta")] [InlineData("annulla")]
    [InlineData("no lascialo")] [InlineData("ti sei morto no")] [InlineData("no ground")] [InlineData("niente")]
    [InlineData("non lo so")] [InlineData("boh")] [InlineData("chi sia una altra")]
    public void No_NonCancella(string risposta)
    {
        using var s = Chiede();
        s.Dice(risposta);
        Assert.True(s.Arch.Tutti().Count == 1, $"\"{risposta}\" ha cancellato!\n{s}");
    }

    [Theory]
    [InlineData("sì")] [InlineData("Sì.")] [InlineData("si si")] [InlineData("sì cancella")] [InlineData("certo")]
    [InlineData("sì grazie")] [InlineData("va bene")] [InlineData("ok")] [InlineData("cancellalo")] [InlineData("sì, cancello")]
    public void Si_Cancella(string risposta)
    {
        using var s = Chiede();
        s.Dice(risposta);
        Assert.True(s.Arch.Tutti().Count == 0, $"\"{risposta}\" non ha cancellato\n{s}");
    }
}

/// <summary>"A che ora e' il bollo auto?": le risposte dette in tanti modi.</summary>
public class RispostaOraVarieTests
{
    [Theory]
    [InlineData("alle dieci", 10, 0)] [InlineData("dieci", 10, 0)] [InlineData("10", 10, 0)] [InlineData("alle 10 e mezza", 10, 30)]
    [InlineData("verso le dieci", 10, 0)] [InlineData("alle nove di mattina", 9, 0)] [InlineData("a mezzogiorno", 12, 0)]
    [InlineData("alle tre del pomeriggio", 15, 0)] [InlineData("alle tre", 15, 0, "di pomeriggio")] [InlineData("le dieci", 10, 0)]
    [InlineData("Alle dieci.", 10, 0)] [InlineData("alle 9 e un quarto", 9, 15)] [InlineData("alle undici meno un quarto", 10, 45)]
    [InlineData("dieci e mezza", 10, 30)] [InlineData("alle 16", 16, 0)] [InlineData("alle quattro e mezza", 16, 30, "di pomeriggio")]
    [InlineData("mi sembra alle dieci", 10, 0)] [InlineData("ok alle dieci", 10, 0)]
    public void RispostaOra(string risposta, int h, int m, string? parte = null)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, fissa appuntamento domani bollo auto", wake: true);
        Assert.Contains("A che ora", s.UltimaRisposta);
        s.Dice(risposta);
        // "alle tre", "alle quattro e mezza": prima chiede se di mattina o di sera; poi ripete tutto e aspetta il sì
        Assert.Equal(parte != null, s.UltimaRisposta == "Di mattina o di sera?");
        s.Conferma(parte);
        var a = s.Arch.Tutti().SingleOrDefault();
        Assert.True(a != null, $"\"{risposta}\": non ha creato\n{s}");
        Assert.Equal(new DateTime(2026, 12, 16, h, m, 0), a!.Inizio);
    }

    [Theory]
    [InlineData("no lascia stare")] [InlineData("annulla")] [InlineData("niente")] [InlineData("no")]
    public void RispostaOra_Annulla(string risposta)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, fissa appuntamento domani bollo auto", wake: true);
        s.Dice(risposta);
        Assert.Empty(s.Arch.Tutti());
    }
}

/// <summary>"Ti serve altro?": le chiusure dette in tanti modi lo mandano a dormire; le richieste si fanno.</summary>
public class TiServeAltroVarieTests
{
    static Simulatore Chiede() { var s = new Simulatore(); s.Scrive("che ore sono"); Assert.EndsWith("Ti serve altro?", s.UltimaRisposta); return s; }

    [Theory]
    [InlineData("no")] [InlineData("no grazie")] [InlineData("No, grazie.")] [InlineData("niente")] [InlineData("niente grazie")]
    [InlineData("ok grazie")] [InlineData("va bene grazie")] [InlineData("basta")]
    [InlineData("basta così")] [InlineData("a posto così")] [InlineData("apposto così")] [InlineData("no no")] [InlineData("nient'altro")]
    [InlineData("no, a posto")] [InlineData("sono a posto")] [InlineData("per ora no")] [InlineData("no per ora")] [InlineData("vai pure")]
    [InlineData("puoi andare")] [InlineData("grazie ciao")] [InlineData("no, ciao")]
    [InlineData("niente altro")] [InlineData("non mi serve niente")] [InlineData("tutto a posto")]
    public void Chiusure_VaADormire(string risposta)
    {
        using var s = Chiede();
        s.Dice(risposta);
        Assert.True(s.Dorme && s.UltimaRisposta.Contains("a dopo"), $"\"{risposta}\" -> {s.UltimaRisposta}");
    }

    /// <summary>Chiudono solo no / basta / a posto / grazie: "ok" e "va bene" da soli sono un si' ("Dimmi!") e non lo mandano a dormire.</summary>
    [Theory]
    [InlineData("ok")] [InlineData("va bene")]
    public void OkEVaBene_SonoUnSi(string risposta)
    {
        using var s = Chiede();
        s.Dice(risposta);
        Assert.False(s.Dorme, $"\"{risposta}\" -> {s.UltimaRisposta}");
        Assert.False(s.Nascosto);
        Assert.Equal("Dimmi!", s.UltimaRisposta);
    }

    /// <summary>Un saluto senza una di quelle parole ("ciao", "è tutto") non chiude piu': e' una frase che non capisce
    /// (qui la domanda era scritta: sentita senza il nome, una frase non capita non lo fa parlare).</summary>
    [Theory]
    [InlineData("ciao")] [InlineData("ciao ghiotto")] [InlineData("è tutto")]
    public void Saluti_NonChiudonoPiu(string risposta)
    {
        using var s = Chiede();
        int detto = s.Detto.Count;
        s.Dice(risposta);
        Assert.False(s.Dorme, $"\"{risposta}\" -> {s.UltimaRisposta}");
        Assert.False(s.Nascosto);
        Assert.Equal(detto, s.Detto.Count);
    }

    [Theory]
    [InlineData("che impegni ho domani", "Domani")] [InlineData("sì, che impegni ho domani", "Domani")]
    [InlineData("sì", "Dimmi")] [InlineData("grazie", "Prego")] [InlineData("sì grazie", "Dimmi")]
    public void Richieste(string risposta, string atteso)
    {
        using var s = Chiede();
        s.Dice(risposta);
        Assert.Contains(atteso, s.UltimaRisposta);
    }
}

/// <summary>Il mese detto in tanti modi.</summary>
public class MeseVarieTests
{
    [Theory]
    [InlineData("gennaio")] [InlineData("Gennaio.")] [InlineData("e gennaio?")] [InlineData("a gennaio")] [InlineData("per gennaio")]
    [InlineData("di gennaio")] [InlineData("e a gennaio?")] [InlineData("gennaio 2027")] [InlineData("gennaio prossimo")]
    [InlineData("per gli appuntamenti di gennaio")] [InlineData("gli appuntamenti di gennaio")] [InlineData("e per gennaio?")]
    public void Mese_ConIlNome(string frase)
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "cardiologo", Inizio = new DateTime(2027, 1, 3, 11, 0, 0) });
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        var r = s.UltimaRisposta;
        Assert.True(r.Contains("gennaio") && (r.Contains("cardiologo") || r.StartsWith("Vuoi sapere")), $"\"{frase}\" -> {r}");
        if (r.StartsWith("Vuoi sapere")) { s.Dice("sì"); Assert.Contains("cardiologo", s.UltimaRisposta); }
    }

    [Theory]
    [InlineData("sì")] [InlineData("sì grazie")] [InlineData("certo")] [InlineData("ok")] [InlineData("va bene")] [InlineData("sì sì")]
    public void VuoiSapere_Si(string risposta)
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "cardiologo", Inizio = new DateTime(2027, 1, 3, 11, 0, 0) });
        s.Scrive("gennaio");
        Assert.StartsWith("Vuoi sapere", s.UltimaRisposta);
        s.Dice(risposta);
        Assert.Contains("cardiologo", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("no")] [InlineData("no grazie")] [InlineData("ok no")] [InlineData("lascia stare")]
    public void VuoiSapere_No(string risposta)
    {
        using var s = new Simulatore();
        s.Scrive("gennaio");
        s.Dice(risposta);
        Assert.DoesNotContain("gennaio 2027", s.UltimaRisposta);
    }
}

/// <summary>Il preavviso detto in tanti modi subito dopo aver segnato un appuntamento.</summary>
public class PreavvisoVarieTests
{
    [Theory]
    [InlineData("ricordamelo mezz'ora prima", 30)] [InlineData("avvisami un'ora prima", 60)] [InlineData("avvisami il giorno prima", 1440)]
    [InlineData("ricordamelo un quarto d'ora prima", 15)] [InlineData("avvertimi due ore prima", 120)] [InlineData("ricordamelo 10 minuti prima", 10)]
    [InlineData("avvisami 20 minuti prima", 20)] [InlineData("ricordamelo un'ora e mezza prima", 90)] [InlineData("ricordamelo mezzora prima", 30)]
    [InlineData("avvisami con un'ora di anticipo", 60)] [InlineData("ricordamelo tre quarti d'ora prima", 45)]
    public void Preavviso(string frase, int minuti)
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, domani alle 10 dentista", wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        s.Dice(frase);
        a = Assert.Single(s.Arch.Tutti());
        Assert.True(a.PreavvisoMin == minuti, $"\"{frase}\": {a.PreavvisoMin} min\n{s}");
    }

    [Theory]
    [InlineData("ricordamelo meno")] [InlineData("ricordamelo")] [InlineData("ricordamelo prima")] [InlineData("avvisami")]
    public void PreavvisoNonChiaro_NonMetteUnMinuto(string frase)
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, domani alle 10 dentista", wake: true);
        s.Dice(frase);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.True(a.PreavvisoMin >= 5, $"\"{frase}\": {a.PreavvisoMin} min\n{s}");
    }
}

/// <summary>Dal banco audio, giro 4.</summary>
public class BancoGiro4Tests
{
    [Fact]
    public void TiServeAltro_BastaArrivatoComeEco_VaADormire()
    {
        using var s = new Simulatore();
        s.Scrive("che ore sono");
        s.Passano(1);
        s.Conv.Sentito("Basta.", false, eco: true);
        s.Conv.Finito().Wait();
        Assert.Contains("a dopo", s.UltimaRisposta);
    }

    [Fact]
    public void ClassificatoreDormi_SenzaParoleDiSonno_NonDorme()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("DORMI", 0.44f);
        s.Dice("Ehi Ghiotto", wake: true);
        s.Dice("a seconda.");
        Assert.False(s.Dorme);
    }
}

public class MostramiMailStorpiataTests
{
    [Theory]
    [InlineData("Ehi Ghiotto, Mostra mille Emilio dei Vallo di gennaio duemilaventicinque.")]
    [InlineData("Ehi Ghiotto, mostrami le mille di PayPal")]
    public void MostraMille_ECercaMail(string frase)
    {
        using var s = new Simulatore();
        s.Dice(frase, wake: true);
        Assert.NotEmpty(s.Posta.Cercate);
        Assert.Empty(s.Arch.Tutti());
    }
}


/// <summary>Banco giro 5: settimana e "fatti più picco".</summary>
public class BancoGiro5Tests
{
    [Theory]
    [InlineData("cancella gli appuntamenti di domani")]
    [InlineData("cancella gli impegni di domani")]
    public void CancellaGliAppuntamentiDiDomani_ChiedeTutti(string frase)
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.Arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = s.Adesso.Date.AddDays(1).AddHours(16) });
        s.Cervello.Classificatore = f => f.Contains("cancella") ? ("CANCELLA", 0.7f) : ("SI", 0.6f);
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.Contains("Li cancello tutti", s.UltimaRisposta);
        s.Dice("sì"); s.Dice("sì");
        Assert.Empty(s.Arch.Tutti());
    }

    [Theory]
    [InlineData("APP")]
    [InlineData("IMPEGNI")]
    public void AppuntamentiDellaSettimana_LiElenca(string classe)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => (classe, 0.7f);
        s.Dice("Ehi Ghiotto, Mostrami gli appuntamenti della settimana", wake: true);
        Assert.Contains("Questa settimana", s.UltimaRisposta);
        Assert.DoesNotContain("Non sono sicuro", s.UltimaRisposta);
    }

    [Fact]
    public void SettimanaProssima_LaElenca()
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, che impegni ho la settimana prossima?", wake: true);
        Assert.Contains("prossima settimana", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("VOLUME", "fatti più picco")]
    [InlineData("GRANDEZZA", "fatti più picco")]
    [InlineData("VOLUME", "atti più picco")]
    public void PiuPicco_DiventaPiuPiccolo(string classe, string frase)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => (classe, 0.7f);
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.Contains("più piccolo", s.UltimaRisposta);
    }
}

/// <summary>Finito il pisolino si nasconde: lo richiama solo "Ehi Ghiotto" (o "riappari"); la TV non puo' fargli fare niente.</summary>
public class NascostoDopoPisolinoTests
{
    static Simulatore Addormentato()
    {
        var s = new Simulatore();
        s.Dice("Ehi Ghiotto, che ore sono?", wake: true);
        s.Dice("No grazie");
        Assert.Contains("a dopo", s.UltimaRisposta);
        Assert.True(s.Nascosto, s.ToString());
        Assert.Equal(ModoAscolto.ParolaMagica, s.Modo);
        return s;
    }

    [Theory]
    [InlineData("che ore sono")]
    [InlineData("dimmi gli appuntamenti di domani")]
    [InlineData("domani alle 10 dentista")]
    [InlineData("cerca la mail di paypal")]
    [InlineData("sì")]
    [InlineData("gennaio")]
    [InlineData("Ti serve altro?")]
    public void Nascosto_SenzaNome_IgnoraTutto(string tv)
    {
        using var s = Addormentato();
        int n = s.Detto.Count, app = s.Arch.Tutti().Count;
        s.Passano(20);
        s.Dice(tv, wake: false);
        Assert.Equal(n, s.Detto.Count);
        Assert.Equal(app, s.Arch.Tutti().Count);
        Assert.Empty(s.Posta.Cercate);
        Assert.True(s.Nascosto);
    }

    [Fact]
    public void Nascosto_EhiGhiotto_RicompareERisponde()
    {
        using var s = Addormentato();
        s.Passano(60);
        s.Dice("Ehi Ghiotto", wake: true);
        Assert.False(s.Nascosto);
        Assert.Equal("Dimmi!", s.UltimaRisposta);
        s.Dice("che ore sono");                 // dopo "Dimmi!" ascolta senza nome
        Assert.StartsWith("Sono le", s.UltimaRisposta);
    }

    [Fact]
    public void Nascosto_EhiGhiottoConComando_RicompareEFaIlComando()
    {
        using var s = Addormentato();
        s.Dice("Ehi Ghiotto, cerca la mail di PayPal", wake: true);
        Assert.False(s.Nascosto);
        Assert.NotEmpty(s.Posta.Cercate);
    }

    [Theory]
    [InlineData("Riappari")]
    [InlineData("Ricompari")]
    [InlineData("Dove sei?")]
    public void Nascosto_Riappari_Ricompare(string frase)
    {
        using var s = Addormentato();
        s.Passano(60);
        s.Dice(frase, wake: true);              // il motore voce lo manda come se ci fosse il nome
        Assert.False(s.Nascosto);
        Assert.Equal("Eccomi, dimmi pure.", s.UltimaRisposta);
    }

    [Fact]
    public void Nasconditi_PoiEhiGhiotto_Ricompare()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, nasconditi", wake: true);
        Assert.True(s.Nascosto);
        s.Dice("Ehi Ghiotto, che ore sono?", wake: true);
        Assert.False(s.Nascosto);
        Assert.StartsWith("Sono le", s.UltimaRisposta);
    }

    [Fact]
    public void DopoUnaRisposta_SiAddormentaESiNasconde()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, che ore sono?", wake: true);
        s.Silenzio();                            // nessuno risponde a "Ti serve altro?": resta in attesa
        Assert.False(s.Nascosto);
        s.Dice("no");
        Assert.True(s.Nascosto);
    }

    [Fact]
    public void ColCalendarioAperto_NonSiNasconde()
    {
        using var s = new Simulatore();
        s.CalendarioAperto = true;
        s.Dice("Ehi Ghiotto, che ore sono?", wake: true);
        s.Dice("no");
        Assert.False(s.Nascosto);
    }
}

/// <summary>Ogni volta che si accende il computer: se oggi ci sono impegni a un'ora non ancora passata, Ghiotto avvisa.</summary>
public class AvvisoAllAccensioneTests
{
    static Appuntamento App(Simulatore s, string titolo, int ora, int min = 0)
    {
        var a = new Appuntamento { Titolo = titolo, Inizio = s.Adesso.Date.AddHours(ora).AddMinutes(min), PreavvisoMin = 30 };
        s.Arch.Salva(a); return a;
    }

    static List<Evento> Accendi(Simulatore s) => new Sveglia(s.Arch, s.Imp, s.Cervello, () => s.Adesso).Tick();

    [Fact]
    public void ImpegnoDopo_Avvisa_AncheSeEraNascosto()
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 10, 0, 0));
        App(s, "dentista", 16);
        s.Imp.GattoVisibile = false;                         // si era nascosto dopo l'ultimo pisolino
        var m = Assert.Single(Accendi(s).OfType<EventoMattino>());
        s.Conv.Rispondi(m.Domanda).Wait(); s.Conv.Finito().Wait();
        Assert.False(s.Nascosto);
        Assert.StartsWith("Buongiorno umano", s.UltimaRisposta);
        s.Dice("sì");
        Assert.Contains("dentista", s.UltimaRisposta);
    }

    [Fact]
    public void ImpegnoGiaPassato_NonAvvisa()
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 10, 0, 0));
        App(s, "dentista", 9);
        Assert.Empty(Accendi(s).OfType<EventoMattino>());
    }

    [Fact]
    public void NessunImpegno_NonAvvisa()
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 10, 0, 0));
        Assert.Empty(Accendi(s).OfType<EventoMattino>());
    }

    [Fact]
    public void ImpegnoDomani_NonAvvisa()
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 10, 0, 0));
        s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = new DateTime(2026, 12, 16, 9, 0, 0), PreavvisoMin = 30 });
        Assert.Empty(Accendi(s).OfType<EventoMattino>());
    }

    [Fact]
    public void ElencaSoloQuelliNonPassati()
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 14, 0, 0));
        App(s, "dentista", 9);
        App(s, "farmacia", 17);
        var m = Assert.Single(Accendi(s).OfType<EventoMattino>());
        Assert.StartsWith("Buon pomeriggio umano", m.Domanda.Testo);
        s.Conv.Rispondi(m.Domanda).Wait(); s.Conv.Finito().Wait();
        s.Dice("sì");
        Assert.Contains("ancora un impegno", s.UltimaRisposta);
        Assert.Contains("farmacia", s.UltimaRisposta);
        Assert.DoesNotContain("dentista", s.UltimaRisposta);
    }

    [Fact]
    public void Riacceso_LoStessoGiorno_AvvisaDiNuovo()
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 8, 0, 0));
        App(s, "dentista", 18);
        var m = Assert.Single(Accendi(s).OfType<EventoMattino>());
        s.Conv.Rispondi(m.Domanda).Wait(); s.Conv.Finito().Wait();
        s.Dice("sì");
        // si spegne e si riaccende alle 19 meno qualcosa... prima: alle 15
        s.Adesso = new DateTime(2026, 12, 15, 15, 0, 0);
        var c2 = new Cervello(s.Arch, s.Imp, s.Posta, () => s.Adesso);
        var e = new Sveglia(s.Arch, s.Imp, c2, () => s.Adesso).Tick();
        var m2 = Assert.Single(e.OfType<EventoMattino>());
        Assert.StartsWith("Buon pomeriggio umano", m2.Domanda.Testo);
    }

    [Fact]
    public void Sera_Buonasera()
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 19, 0, 0));
        App(s, "cena da Luigi", 20, 30);
        var m = Assert.Single(Accendi(s).OfType<EventoMattino>());
        Assert.StartsWith("Buonasera umano", m.Domanda.Testo);
    }
}

/// <summary>"Vuoi che restringa il campo?": periodo, mittente, destinatario o una parola chiave.</summary>
public class RestringiCampoTests
{
    static Simulatore Cercato()
    {
        var s = new Simulatore();
        s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
        Assert.Contains("e vuoi che restringa il campo", s.UltimaRisposta);
        Assert.DoesNotContain("Ti serve altro", s.UltimaRisposta);
        return s;
    }

    [Theory]
    [InlineData("a Luigi", "enel.eml")]
    [InlineData("l'ho mandata a Luigi Bianchi", "enel.eml")]
    [InlineData("c'era la parola enel", "enel.eml")]
    [InlineData("parla dell'estratto conto", "estratto.eml")]
    [InlineData("era indirizzata a Luigi", "enel.eml")]
    public void UnaParola_NeRestaUna(string risposta, string file)
    {
        using var s = Cercato();
        s.Dice(risposta);
        var r = s.Azioni.Last();
        Assert.True(r.Mail is { Count: 1 }, s.ToString());
        Assert.Equal(file, r.Mail![0].SalvaMail!());
        Assert.Contains("ne resta una sola", s.UltimaRisposta);
    }

    [Fact]
    public void Destinatario_NeRestanoDue_ESiPuoRestringereAncora()
    {
        using var s = Cercato();
        s.Dice("mandata a Mario");
        Assert.Contains("Ne restano 2", s.UltimaRisposta);
        s.Dice("dell'anno scorso");
        Assert.Equal("estratto.eml", Assert.Single(s.Azioni.Last().Mail!).SalvaMail!());
    }

    [Fact]
    public void PeriodoEPersonaInsieme()
    {
        using var s = Cercato();
        s.Dice("a Mario, di dicembre quest'anno");
        Assert.Equal("pagamento.eml", Assert.Single(s.Azioni.Last().Mail!).SalvaMail!());
    }

    [Fact]
    public void SoloPeriodo_ComePrima()
    {
        using var s = Cercato();
        s.Dice("di novembre");
        Assert.StartsWith("Di che anno?", s.UltimaRisposta);
        s.Dice("quest'anno");
        Assert.Equal("enel.eml", Assert.Single(s.Azioni.Last().Mail!).SalvaMail!());
    }

    [Fact]
    public void Si_PoiLaParola()
    {
        using var s = Cercato();
        s.Dice("sì");
        Assert.StartsWith("Dimmi pure", s.UltimaRisposta);
        // un nome detto da solo non si indovina: si chiede chi e' (deciso dall'utente il 23 dicembre)
        s.Dice("Luigi");
        Assert.Equal("Luigi è il mittente o il destinatario?", s.UltimaRisposta);
        s.Dice("il destinatario");
        Assert.Equal("enel.eml", Assert.Single(s.Azioni.Last().Mail!).SalvaMail!());
    }

    [Fact]
    public void No_VaBene()
    {
        using var s = Cercato();
        s.Dice("no");
        Assert.Equal("Va bene. Ti serve altro?", s.UltimaRisposta);
        s.Dice("no grazie");
        Assert.True(s.Dorme);
    }

    [Fact]
    public void NienteConQuellaParola_LoDice()
    {
        using var s = Cercato();
        s.Dice("mandata a Giovanni");
        Assert.Contains("non trovo niente", s.UltimaRisposta);
        s.Dice("a Luigi");
        Assert.Equal("enel.eml", Assert.Single(s.Azioni.Last().Mail!).SalvaMail!());
    }

    [Fact]
    public void Aprila_ApreLaMail()
    {
        using var s = Cercato();
        s.Dice("apri la seconda");
        Assert.Equal(Azione.ApriMail, s.Azioni.Last().Azione);
        Assert.Equal("enel.eml", s.Azioni.Last().Dato);
    }
}

/// <summary>"Aggiungi appuntamento domani alle sette": chiede cosa, ripete e chiede conferma; "no" -> lo fa ripetere (loop).</summary>
public class AggiungiSenzaCosaTests
{
    // "alle sette" senza "di mattina": per Ghiotto sono le 19 (lo dice nella conferma, cosi' si puo' correggere)
    static readonly DateTime Domani7 = new(2026, 12, 16, 19, 0, 0);

    [Theory]
    [InlineData("aggiungi appuntamento domani alle sette")]
    [InlineData("aggiungi un appuntamento domani alle 7")]
    [InlineData("segna un impegno domani alle sette")]
    [InlineData("nuovo appuntamento domani alle 7")]
    [InlineData("metti un appuntamento per domani alle sette")]
    public void ChiedeCosa_Conferma_Aggiunge(string frase)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.Equal("Che appuntamento è?", s.UltimaRisposta);
        s.Dice("il dentista");
        // "alle sette" senza dire se di mattina o di sera: prima lo chiede
        Assert.Equal("Di mattina o di sera?", s.UltimaRisposta);
        s.Dice("di sera");
        Assert.EndsWith("giusto?", s.UltimaRisposta);
        Assert.Contains("dentista", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());                     // non ancora
        s.Dice("sì");
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(Domani7, a.Inizio);
        Assert.Contains("dentista", a.Titolo);
    }

    [Fact]
    public void No_ForseHoCapitoMale_Ripete_FinoAlSi()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, aggiungi appuntamento domani alle sette", wake: true);
        s.Dice("il tentista");
        Assert.Equal("Di mattina o di sera?", s.UltimaRisposta);
        s.Dice("di sera");
        s.Dice("no");
        Assert.Equal("Forse ho capito male, ripetimelo: che appuntamento è?", s.UltimaRisposta);
        s.Dice("il notaio");
        Assert.Contains("notaio", s.UltimaRisposta);
        s.Dice("no");
        Assert.StartsWith("Forse ho capito male", s.UltimaRisposta);
        s.Dice("il dentista");
        s.Dice("sì");
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Contains("dentista", a.Titolo);
        Assert.Equal(Domani7, a.Inizio);
    }

    [Fact]
    public void ConIlClassificatore_APP()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = f => f.Contains("aggiungi") ? ("APP", 0.7f) : null;
        s.Dice("Ehi Ghiotto, aggiungi appuntamento domani alle sette", wake: true);
        Assert.Equal("Che appuntamento è?", s.UltimaRisposta);
    }

    [Fact]
    public void SenzaGiorno_ChiedeCosa_PoiQuando()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, aggiungi un appuntamento", wake: true);
        Assert.Equal("Che appuntamento è?", s.UltimaRisposta);
        s.Dice("il parrucchiere");
        Assert.StartsWith("Quando", s.UltimaRisposta);
        s.Dice("venerdì alle 10");
        Assert.EndsWith("giusto?", s.UltimaRisposta);
        s.Dice("sì");
        Assert.Equal(new DateTime(2026, 12, 18, 10, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    [Fact]
    public void NellaRisposta_AncheLOraGiusta()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, aggiungi appuntamento domani alle sette", wake: true);
        s.Dice("il dentista alle sette di mattina");
        Assert.Contains("alle 7", s.UltimaRisposta);
        s.Dice("sì");
        Assert.Equal(new DateTime(2026, 12, 16, 7, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    [Fact]
    public void LasciaStare()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, aggiungi appuntamento domani alle sette", wake: true);
        s.Dice("lascia stare");
        Assert.Empty(s.Arch.Tutti());
        Assert.StartsWith("Va bene", s.UltimaRisposta);
    }
}

/// <summary>Papa' simulato: "Quando hai pranzo da Maria?" -> "domani alle 17:30" veniva tagliato ("Oggi alle 17").</summary>
public class RispostaQuandoTests
{
    [Fact]
    public void Quando_DomaniAlle1730_NonSiTaglia()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, vorrei segnare un promemoria", wake: true);
        s.Dice("pranzo da Maria");
        Assert.StartsWith("Quando", s.UltimaRisposta);
        s.Passano(2);
        s.Dice("domani alle 17:30");
        Assert.EndsWith("giusto?", s.UltimaRisposta);
        s.Dice("sì giusto");
        Assert.Equal(new DateTime(2026, 12, 16, 17, 30, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }
}
