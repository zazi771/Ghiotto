using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

// Oggi nel simulatore: martedi' 15 dicembre 2026, ore 10:00.

public class Notte1_appwpf_DoppioClicTests
{
    static readonly string[] Saluti = { "Dimmi!", "Eccomi, dimmi pure.", "Sono qui!" };

    /// <summary>Doppio clic sul gatto (o sull'icona vicino all'orologio): Controllo chiama Saluta() due volte, la seconda mentre dice gia' "Dimmi!".</summary>
    [Fact]
    public void DoppioClicSulGatto_SalutaUnaVoltaSola()
    {
        using var s = new Simulatore();
        Task? secondo = null;
        s.MentreParla(_ => { secondo = s.Conv.Saluta(); return ""; });   // il secondo clic arriva mentre parla
        s.Conv.Saluta().Wait();
        secondo!.Wait(); s.Conv.Finito().Wait();
        Assert.True(s.Detto.Count(d => Saluti.Contains(d)) == 1, "saluti detti: " + string.Join(" / ", s.Detto) + "\n" + s);
    }

    /// <summary>Due clic uno dopo l'altro (il primo saluto e' appena finito): non lo ripete.</summary>
    [Fact]
    public void SecondoClicSubitoDopoIlSaluto_NonLoRipete()
    {
        using var s = new Simulatore();
        s.Conv.Saluta().Wait();
        s.Conv.Saluta().Wait(); s.Conv.Finito().Wait();
        Assert.True(s.Detto.Count(d => Saluti.Contains(d)) == 1, "saluti detti: " + string.Join(" / ", s.Detto) + "\n" + s);
        Assert.Equal(ModoAscolto.Comando, s.Modo);
    }

    /// <summary>Un clic qualche secondo dopo (non e' un doppio clic) saluta di nuovo; e un clic dopo una risposta vera pure.</summary>
    [Fact]
    public void ClicDopoQualcheSecondo_SalutaAncora()
    {
        using var s = new Simulatore();
        s.Conv.Saluta().Wait();
        s.Passano(5);
        s.Conv.Saluta().Wait(); s.Conv.Finito().Wait();
        Assert.Equal(2, s.Detto.Count(d => Saluti.Contains(d)));
    }
}

public class Notte1_appwpf_CalendarioChiusoTests
{
    /// <summary>Il calendario grande viene chiuso (con la X) mentre Ghiotto aspetta la risposta a "A che ora?":
    /// Controllo chiama CalendarioChiuso(), che rimetteva il microfono su "solo col nome".</summary>
    [Fact]
    public void CalendarioChiuso_ConUnaDomandaAperta_AscoltaAncoraLaRisposta()
    {
        using var s = new Simulatore();
        s.CalendarioAperto = true;
        s.Dice("Ehi Ghiotto, aggiungi un appuntamento domani dal dentista", wake: true);
        Assert.Contains("ora", s.UltimaRisposta);
        s.Passano(2);
        s.CalendarioAperto = false; s.Conv.CalendarioChiuso();
        Assert.True(s.Modo != ModoAscolto.ParolaMagica, "microfono tornato a 'solo col nome' con la domanda \"" + s.UltimaRisposta + "\" ancora aperta\n" + s);
        s.Dice("alle dieci", wake: false).Conferma();
        Assert.Contains(s.Arch.Tutti(), x => x.Inizio == s.Adesso.Date.AddDays(1).AddHours(10));
    }

    /// <summary>Chiuso subito dopo "Dimmi!": e' in piedi, la frase senza nome vale ancora finche' non torna a dormire
    /// (ASCOLTO-30: 30 secondi senza sentire niente; prima erano i 12 secondi di ascolto dopo "Dimmi!", poi 5).</summary>
    [Fact]
    public void CalendarioChiuso_DopoDimmi_AscoltaAncora()
    {
        using var s = new Simulatore();
        s.CalendarioAperto = true;
        s.Dice("Ehi Ghiotto", wake: true);
        s.Passano(2);
        s.CalendarioAperto = false; s.Conv.CalendarioChiuso();
        Assert.Equal(ModoAscolto.Comando, s.Modo);
        s.Passano(15);
        Assert.Equal(ModoAscolto.Comando, s.Modo);
        s.Dice("che ore sono", wake: false);
        Assert.StartsWith("Sono le", s.UltimaRisposta);
        s.Passano(30);
        Assert.True(s.Dorme && s.Nascosto, s.ToString());
        Assert.Equal(ModoAscolto.ParolaMagica, s.Modo);
        Assert.True(s.Dorme && s.Nascosto, s.ToString());
    }

    /// <summary>Chiuso mentre sta ancora dicendo la domanda: quando finisce deve ascoltare la risposta.</summary>
    [Fact]
    public void CalendarioChiuso_MentreParla_NonTornaAlSoloNome()
    {
        using var s = new Simulatore();
        s.CalendarioAperto = true; s.Modo = ModoAscolto.Conversa;      // col calendario aperto si parla senza nome
        ModoAscolto? durante = null;
        s.MentreParla(_ => { s.CalendarioAperto = false; s.Conv.CalendarioChiuso(); durante = s.Modo; return ""; });
        s.Dice("Ehi Ghiotto, aggiungi un appuntamento domani dal dentista", wake: true);
        Assert.True(durante != ModoAscolto.ParolaMagica, "mentre parlava: " + durante + "\n" + s);
        Assert.NotEqual(ModoAscolto.ParolaMagica, s.Modo);
    }

    /// <summary>Senza domande aperte, chiuso il calendario torna ad ascoltare solo il nome (com'era).</summary>
    [Fact]
    public void CalendarioChiuso_SenzaDomande_TornaAlSoloNome()
    {
        using var s = new Simulatore();
        s.CalendarioAperto = true; s.Modo = ModoAscolto.Conversa;
        s.CalendarioAperto = false; s.Conv.CalendarioChiuso();
        Assert.Equal(ModoAscolto.ParolaMagica, s.Modo);
    }
}

/// <summary>Alt+Spazio (o "Nascondi il gatto" dal pannello) mentre parla: Controllo segna il gatto nascosto e chiama Conv.Nascosto().
/// Prima continuava a parlare da invisibile e poi restava col microfono aperto su tutto (domanda "Ti serve altro?" aperta).</summary>
public class Notte1_appwpf_NascostoAManoTests
{
    [Fact]
    public void NascostoMentreParla_SmetteENonLasciaIlMicrofonoAperto()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.MentreParla(_ => { s.Imp.GattoVisibile = false; s.Conv.Nascosto(); return ""; });
        s.Dice("Ghiotto, che impegni ho domani?", wake: true);
        Assert.Contains("[interrotto]", s.Registro);
        Assert.True(s.Nascosto, "e' ricomparso\n" + s);
        Assert.Equal(ModoAscolto.ParolaMagica, s.Modo);
        Assert.False(s.Conv.InAttesaDiRisposta, "domanda ancora aperta\n" + s);
        int detti = s.Detto.Count;
        s.Passano(3);
        s.Dice("no", wake: false);                    // la TV: non c'e' nessuna domanda a cui rispondere
        s.Dice("che impegni ho oggi", wake: false);
        Assert.Equal(detti, s.Detto.Count);
        Assert.True(s.Nascosto);
    }

    [Fact]
    public void NascostoDopoUnaDomanda_LaDomandaNonValePiu_ESiRichiamaColNome()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, aggiungi un appuntamento domani dal dentista", wake: true);
        Assert.Contains("ora", s.UltimaRisposta);
        s.Passano(2);
        s.Imp.GattoVisibile = false; s.Conv.Nascosto();
        Assert.Equal(ModoAscolto.ParolaMagica, s.Modo);
        int detti = s.Detto.Count;
        s.Dice("alle dieci", wake: false);            // senza nome, da nascosto: ignorato
        Assert.Equal(detti, s.Detto.Count);
        Assert.Empty(s.Arch.Tutti());
        s.Dice("Ehi Ghiotto", wake: true);            // il nome lo richiama, come sempre
        Assert.False(s.Nascosto);
        Assert.Contains(s.UltimaRisposta, new[] { "Dimmi!", "Eccomi, dimmi pure.", "Sono qui!" });
    }

    /// <summary>"Nasconditi" detto a voce passa di li' anche lui (Controllo.Nascondi): resta com'era.</summary>
    [Fact]
    public void NasconditiAVoce_RestaComEra()
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, nasconditi", wake: true);
        s.Conv.Nascosto();
        Assert.True(s.Nascosto);
        Assert.Equal(ModoAscolto.ParolaMagica, s.Modo);
        Assert.StartsWith("Va bene, mi nascondo", s.UltimaRisposta);
    }
}

public class Notte1_scritto_IntendeviRipetuto
{
    [Theory]
    [InlineData("si dentista")]
    [InlineData("intendevo dentista")]
    [InlineData("il dentista")]
    public void IntendeviForse_ParolaGiustaRipetuta_ValeSi(string risposta)
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Scrive("domani appuntamento dentsta 10");
        Assert.Contains("Intendevi forse", s.UltimaRisposta);
        s.Scrive(risposta);
        // la parola ora e' quella giusta: lo ripete, come ogni appuntamento nuovo, e aspetta il sì
        Assert.Equal("Domani alle 10 devi andare dal dentista: giusto?", s.UltimaRisposta);
        s.Scrive("sì");
        Assert.Contains(s.Arch.Tutti(), x => x.Titolo == "dentista" && x.Inizio.Hour == 10);
    }

    /// <summary>La parola com'era scritta, ripetuta: voleva proprio quella (vale "no").</summary>
    [Fact]
    public void IntendeviForse_ParolaDiPrimaRipetuta_ValeNo()
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Scrive("domani appuntamento dentsta 10");
        s.Scrive("dentsta");
        Assert.EndsWith("dentsta: giusto?", s.UltimaRisposta);
        s.Scrive("sì");
        Assert.Contains(s.Arch.Tutti(), x => x.Titolo == "dentsta" && x.Inizio.Hour == 10);
    }

    [Fact]
    public void IntendeviForseDentista_RispostoDentista_SegnaLAppuntamento()
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.Scrive("domani appuntamento dentsta 10");
        Assert.Contains("Intendevi forse", s.UltimaRisposta);
        s.Scrive("dentista");
        Assert.Equal("Domani alle 10 devi andare dal dentista: giusto?", s.UltimaRisposta);
        s.Scrive("sì");
        Assert.Contains(s.Arch.Tutti(), x => x.Titolo == "dentista" && x.Inizio.Hour == 10);
    }
}

public class Notte1_scritto_FammiVedere
{
    [Fact]
    public void FammiVedere_DaSolo_NonEUnSaluto()
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Scrive("fammi vedere");
        Assert.DoesNotContain(s.UltimaRisposta, new[] { "Dimmi!", "Eccomi, dimmi pure.", "Sono qui!" });
        Assert.DoesNotContain(s.Azioni, r => r.Azione == Azione.Ricompari);
        Assert.Equal("Scusa, non ho capito. Me lo ripeti?", s.UltimaRisposta);
    }

    /// <summary>"fatti vedere" e "dove sei" restano il modo di farlo ricomparire.</summary>
    [Theory]
    [InlineData("fatti vedere")]
    [InlineData("dove sei")]
    [InlineData("torna")]
    public void FattiVedere_LoFaRicomparire(string frase)
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Dice("Ghiotto, nasconditi", wake: true);
        Assert.True(s.Nascosto);
        s.Scrive(frase);
        Assert.False(s.Nascosto, s.ToString());
    }

    /// <summary>"fammi vedere" con la cosa resta una richiesta vera.</summary>
    [Fact]
    public void FammiVedereGliImpegniDiDomani_Funziona()
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Scrive("fammi vedere gli impegni di domani");
        Assert.Contains("Domani non hai impegni", s.UltimaRisposta);
    }
}

public class Notte1_scritto_GiornoDaSolo
{
    [Theory]
    [InlineData("oggi", "Oggi non hai impegni")]
    [InlineData("giovedi", "Giovedì 17 dicembre non hai impegni")]
    [InlineData("stasera", "non hai impegni")]
    [InlineData("lunedi", "Lunedì 21 dicembre non hai impegni")]
    [InlineData("sabato prossimo", "non hai impegni")]
    [InlineData("16 dicembre", "Domani hai 2 impegni")]
    [InlineData("dopodomani", "Giovedì 17 dicembre non hai impegni")]
    public void GiornoDaSolo_ComeDomani_DiceGliImpegni(string giorno, string attesa)
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.Arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = s.Adesso.Date.AddDays(1).AddHours(16) });
        s.Scrive("domani");
        Assert.Contains("Domani hai 2 impegni", s.UltimaRisposta);      // "domani" da solo funziona
        s.Scrive(giorno);
        Assert.Contains(attesa, s.UltimaRisposta);
    }
}

public class Notte1_scritto_GiornoDaSoloAVoce
{
    /// <summary>Detto col nome vale come scritto; senza nome e senza domande aperte si ignora come tutto il resto.</summary>
    [Fact]
    public void OggiColNome_DiceGliImpegni_SenzaNomeNo()
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, oggi", wake: true);
        Assert.Contains("Oggi non hai impegni", s.UltimaRisposta);
        s.Dice("no", wake: false);
        s.Passano(40);
        int detti = s.Detto.Count;
        s.Dice("giovedi", wake: false);
        Assert.Equal(detti, s.Detto.Count);
    }

    /// <summary>Con "A che ora?" aperta un giorno da solo e' la risposta a quella domanda (cambia il giorno), non gli impegni.</summary>
    [Fact]
    public void GiornoDaSolo_ConUnaDomandaAperta_RispondeAllaDomanda()
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Scrive("segna il dentista domani");
        Assert.Contains("ora", s.UltimaRisposta);
        s.Scrive("giovedi");
        Assert.DoesNotContain("non hai impegni", s.UltimaRisposta);
        s.Scrive("alle 10");
        Assert.EndsWith("giusto?", s.UltimaRisposta);
        s.Scrive("sì");
        Assert.Contains(s.Arch.Tutti(), x => x.Inizio == new DateTime(2026, 12, 17, 10, 0, 0));
    }
}

public class Notte1_scritto_Rispondi
{
    [Theory]
    [InlineData("rispondigli")]
    [InlineData("inoltra a luca")]
    [InlineData("rispondi alla banca")]
    public void RispondereEInoltrare_SenzaDireMail_NonSiPuo(string frase)
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Scrive(frase);
        Assert.Contains("non posso", s.UltimaRisposta);
        Assert.Empty(s.Posta.Cercate);
    }

    /// <summary>Cercare le mail di PayPal resta una ricerca.</summary>
    [Fact]
    public void CercaLaMailDiPaypal_CercaAncora()
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Scrive("cerca la mail di paypal");
        Assert.NotEmpty(s.Posta.Cercate);
        Assert.Contains("Ho trovato", s.UltimaRisposta);
    }

    [Fact]
    public void RispondiAPaypal_DiceCheNonPuoRispondere()
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Scrive("rispondi a paypal");
        Assert.Contains("non posso", s.UltimaRisposta);
        Assert.Empty(s.Posta.Cercate);
    }
}

public class Notte1_scritto_GrazieDopoMail
{
    [Fact]
    public void GrazieDopoLElencoDelleMail_RispondePrego()
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Scrive("cerca la mail di paypal");
        s.Scrive("grazie");
        Assert.Equal("Prego! Ti serve altro?", s.UltimaRisposta);
        s.Scrive("no");
        Assert.Equal("Va bene, a dopo!", s.UltimaRisposta);
    }

    [Fact]
    public void GrazieAVoceDopoLElencoDelleMail_RispondePrego()
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, cerca la mail di paypal", wake: true);
        s.Passano(3);
        s.Dice("grazie", wake: false);
        Assert.Equal("Prego! Ti serve altro?", s.UltimaRisposta);
    }

    /// <summary>"no" e "va bene" alla domanda del restringere restano com'erano.</summary>
    [Fact]
    public void NoDopoLElencoDelleMail_RestaVaBene()
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Scrive("cerca la mail di paypal");
        s.Scrive("no");
        Assert.Equal("Va bene. Ti serve altro?", s.UltimaRisposta);
    }
}

public class Notte1_calendario_TitoloSporco
{
    [Theory]
    [InlineData("questo sabato alle 20 cena da Piero", "questo")]
    [InlineData("il prossimo lunedì alle 9 analisi", "prossimo")]
    [InlineData("fammi un promemoria per le medicine alle 8 di sera", "promemoria")]
    [InlineData("imposta un promemoria per domani alle 7 sveglia", "promemoria")]
    [InlineData("domani alle 10 e alle 16 ho il dentista", "16")]
    public void IlTitoloNonContiene(string frase, string sporco)
    {
        using var s = new Simulatore();
        s.Segna("Ghiotto, " + frase, wake: true);
        Assert.NotEmpty(s.Arch.Tutti());
        Assert.All(s.Arch.Tutti(), a => Assert.DoesNotContain(sporco, a.Titolo));
    }

    [Theory]
    [InlineData("questo sabato alle 20 cena da Piero", "2026-12-19 20:00", "cena da piero")]
    [InlineData("il prossimo lunedì alle 9 analisi", "2026-12-21 09:00", "analisi")]
    [InlineData("fammi un promemoria per le medicine alle 8 di sera", "2026-12-15 20:00", "le medicine")]
    [InlineData("imposta un promemoria per domani alle 7 sveglia", "2026-12-16 07:00", "la sveglia")]
    [InlineData("il prossimo martedì alle 9 analisi", "2026-12-22 09:00", "analisi")]     // oggi e' martedi': il prossimo e' tra una settimana
    [InlineData("sabato prossimo alle 20 cena da Piero", "2026-12-19 20:00", "cena da piero")]
    public void GiornoOraETitoloGiusti(string frase, string quando, string titolo)
    {
        using var s = new Simulatore();
        s.Segna("Ghiotto, " + frase, wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(quando, a.Inizio.ToString("yyyy-MM-dd HH:mm"));
        Assert.Equal(titolo, a.Titolo);
    }

    /// <summary>Due ore per la stessa cosa: due appuntamenti con lo stesso titolo (prima uno solo, intitolato "16 ho il dentista").</summary>
    [Theory]
    [InlineData("domani alle 10 e alle 16 ho il dentista")]
    [InlineData("domani ho il dentista alle 10 e alle 16")]
    public void DueOrePerLaStessaCosa_DueAppuntamenti(string frase)
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto, " + frase, wake: true);
        // una conferma sola che li ripete tutti e due: col sì li segna
        Assert.Equal("Domani alle 10 devi andare dal dentista, e alle 16 devi andare dal dentista: giusto?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        s.Dice("sì");
        var l = s.Arch.Tutti().OrderBy(a => a.Inizio).ToList();
        Assert.True(l.Count == 2, s.ToString());
        Assert.Equal(new DateTime(2026, 12, 16, 10, 0, 0), l[0].Inizio);
        Assert.Equal(new DateTime(2026, 12, 16, 16, 0, 0), l[1].Inizio);
        Assert.All(l, a => Assert.Contains("dentista", a.Titolo));
        Assert.Equal(l[0].Titolo, l[1].Titolo);
    }

    /// <summary>"alle 10 e mezza", "alle 10 e 30" restano un'ora sola.</summary>
    [Theory]
    [InlineData("domani alle 10 e mezza ho il dentista")]
    [InlineData("domani alle 10 e 30 ho il dentista")]
    public void OraConIMinuti_UnAppuntamentoSolo(string frase)
    {
        using var s = new Simulatore();
        s.Segna("Ghiotto, " + frase, wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(2026, 12, 16, 10, 30, 0), a.Inizio);
    }
}

public class Notte1_calendario_RisposteAGiusto
{
    static Simulatore FinoAGiusto()
    {
        var s = new Simulatore();
        s.Dice("Ghiotto, segna un appuntamento domani alle 10", wake: true);
        s.Dice("il dentista", wake: false);
        Assert.Contains("giusto?", s.UltimaRisposta);
        return s;
    }

    [Theory]
    [InlineData("è giusto")]
    [InlineData("corretto")]
    [InlineData("è corretto")]
    public void Conferme(string frase)
    {
        using var s = FinoAGiusto();
        s.Dice(frase, wake: false);
        Assert.Single(s.Arch.Tutti());
    }

    [Fact]
    public void NoLasciaStare_Rinuncia()
    {
        using var s = FinoAGiusto();
        s.Dice("no lascia stare", wake: false);
        Assert.DoesNotContain("che appuntamento è", s.UltimaRisposta);
        Assert.StartsWith("Va bene, lascio stare.", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        s.Dice("si", wake: false);                    // la proposta non c'e' piu': un si' dopo non la segna
        Assert.Empty(s.Arch.Tutti());
    }

    /// <summary>"no" da solo resta com'era: forse ha capito male, richiede cosa.</summary>
    [Fact]
    public void NoDaSolo_RichiedeCosa()
    {
        using var s = FinoAGiusto();
        s.Dice("no", wake: false);
        Assert.Contains("che appuntamento è", s.UltimaRisposta);
    }

    /// <summary>"no, alle 11" resta una correzione.</summary>
    [Fact]
    public void NoAlleUndici_Corregge()
    {
        using var s = FinoAGiusto();
        s.Dice("no, alle 11", wake: false);
        Assert.Contains("giusto?", s.UltimaRisposta);
        s.Dice("corretto", wake: false);
        Assert.Equal(11, Assert.Single(s.Arch.Tutti()).Inizio.Hour);
    }
}
