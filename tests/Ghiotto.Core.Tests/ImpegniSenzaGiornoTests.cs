using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// "Che impegni ho?" SENZA dire il giorno (deciso dall'utente): se oggi ce ne sono ancora risponde con oggi, come prima; se oggi
/// non ce ne sono (o non ce ne sono piu') lo dice e aggiunge il primo giorno che ne ha, con le parole di sempre ("Oggi non hai
/// impegni, ma domani hai un impegno: alle 10 dal dentista."); se non c'e' niente nemmeno dopo dice che non ha appuntamenti
/// segnati. Le domande COL giorno ("che impegni ho domani", "che impegni ho oggi") restano com'erano.
/// Gli appuntamenti delle prove sono messi direttamente nell'archivio (non dettati).
/// </summary>
public class ImpegniSenzaGiornoTests
{
    const string Altro = " Ti serve altro?";
    const string Niente = "Non hai appuntamenti segnati." + Altro;
    const string DomaniDentista = "Oggi non hai impegni, ma domani hai un impegno: alle 10 dal dentista." + Altro;

    /// <summary>Il giorno delle prove e' martedi' 15 dicembre 2026, ore 10 (se non si dice altro).</summary>
    static void Metti(Simulatore s, string titolo, int traGiorni, int ora, int minuti = 0) =>
        s.Arch.Salva(new Appuntamento { Titolo = titolo, Inizio = s.Adesso.Date.AddDays(traGiorni).AddHours(ora).AddMinutes(minuti) });
    static void Voce(Simulatore s, string frase) => s.Dice("Ehi Ghiotto, " + frase, wake: true);
    static void Chiede(Simulatore s, string frase, bool aVoce) { if (aVoce) Voce(s, frase); else s.Scrive(frase); }
    static void Risponde(Simulatore s, string frase) { s.Passano(3); s.Dice(frase, wake: false); }
    static DateOnly? Calendario(Simulatore s) => s.Azioni.Count > 0 ? s.Azioni[^1].Calendario : null;
    /// <summary>Che la frase sia una domanda sugli impegni lo dicono le regole, oppure il classificatore vero (se in questa
    /// macchina non c'e', le frasi che capisce solo lui non si possono provare).</summary>
    static bool SiCapisce(Simulatore s, string frase) =>
        Interprete.Capisci(frase, s.Adesso).Tipo == Tipo.ImpegniDelGiorno || ClassificatoreVero.Disponibile;

    // ------------------------------------------------------------------ i modi di chiederlo senza il giorno

    public static IEnumerable<object[]> SenzaGiorno() => new[]
    {
        "che impegni ho", "che impegni ho?", "cosa devo fare", "cosa devo fare?", "ho impegni?", "ho impegni", "che appuntamenti ho",
        "che appuntamenti ho?", "cosa ho da fare", "che devo fare", "che cosa devo fare", "ho qualcosa da fare?", "ho appuntamenti?",
        "ho appuntamenti", "quali impegni ho", "impegni", "impegni?", "appuntamenti", "dimmi gli impegni", "dimmi gli appuntamenti",
        "leggimi gli impegni", "mi dici gli impegni", "mi dici che impegni ho", "dimmi che impegni ho", "dimmi cosa devo fare",
        "vorrei sapere che impegni ho", "sai dirmi che impegni ho", "mi sai dire che impegni ho?", "puoi dirmi che impegni ho?",
        "come sono messo?", "cosa mi aspetta?", "che programma ho?", "ho altro?", "c'è qualcosa da fare?", "cosa c'è da fare?",
        "che c'è da fare?", "ho niente da fare?", "ho da fare qualcosa?", "cosa c'è in programma?", "cosa ho in programma?",
        "ho qualcosa in programma?", "ho impegni in programma?", "ho qualcosa?", "c'è qualcosa?", "cosa ho?", "che cosa ho in calendario?",
        "cosa c'è in calendario?", "che c'è in agenda?", "ci sono impegni?", "ci sono appuntamenti?", "devo fare qualcosa?",
        "ho qualcosa segnato?", "c'è qualcosa segnato?", "cosa c'è segnato?", "che impegni abbiamo",
        // "qualche", "degli", "quanti": parole giuste di questa domanda, non una frase capita male
        "ho qualche impegno?", "ho degli impegni?", "ho degli appuntamenti?", "ho qualche appuntamento?", "c'è qualche impegno?",
        "ho alcuni impegni?", "quanti impegni ho?", "quanti appuntamenti ho?",
    }.Select(f => new object[] { f });

    [Theory]
    [MemberData(nameof(SenzaGiorno))]
    public void AVoce_OggiNiente_DiceAncheIlPrimoGiornoCheNeHa(string frase)
    {
        using var s = new Simulatore();
        if (!SiCapisce(s, frase)) return;
        Metti(s, "dentista", 1, 10);
        Voce(s, frase);
        Assert.True(s.UltimaRisposta == DomaniDentista, s.ToString());
        Assert.Equal(DateOnly.FromDateTime(s.Adesso.Date.AddDays(1)), Calendario(s));     // il calendario mostra quel giorno
    }

    [Theory]
    [MemberData(nameof(SenzaGiorno))]
    public void Scritto_OggiNiente_DiceAncheIlPrimoGiornoCheNeHa(string frase)
    {
        using var s = new Simulatore();
        if (!SiCapisce(s, frase)) return;
        Metti(s, "dentista", 1, 10);
        s.Scrive(frase);
        Assert.True(s.UltimaRisposta == DomaniDentista, s.ToString());
    }

    /// <summary>Se oggi ce n'e' ancora uno, la risposta e' quella di oggi, come prima (domani non si nomina).</summary>
    [Theory]
    [MemberData(nameof(SenzaGiorno))]
    public void OggiNeHaAncora_RispondeConOggi_ComePrima(string frase)
    {
        using var s = new Simulatore();
        if (!SiCapisce(s, frase)) return;
        Metti(s, "farmacia", 0, 16); Metti(s, "dentista", 1, 10);
        Voce(s, frase);
        Assert.True(s.UltimaRisposta == "Oggi hai un impegno: alle 16 in farmacia." + Altro, s.ToString());
        Assert.Equal(DateOnly.FromDateTime(s.Adesso), Calendario(s));
    }

    /// <summary>Niente oggi e niente dopo: non c'e' proprio niente in arrivo.</summary>
    [Theory]
    [MemberData(nameof(SenzaGiorno))]
    public void CalendarioVuoto_DiceCheNonHaAppuntamenti(string frase)
    {
        using var s = new Simulatore();
        if (!SiCapisce(s, frase)) return;
        Voce(s, frase);
        Assert.True(s.UltimaRisposta == Niente, s.ToString());
    }

    // ------------------------------------------------------------------ che cosa c'e' oggi e dopo

    public static IEnumerable<object[]> QuattroModi() =>
        from frase in new[] { "che impegni ho", "cosa devo fare", "ho impegni?", "che appuntamenti ho" }
        from aVoce in new[] { true, false }
        select new object[] { frase, aVoce };

    [Theory]
    [MemberData(nameof(QuattroModi))]
    public void CalendarioVuoto_AVoceEScritto(string frase, bool aVoce)
    {
        using var s = new Simulatore();
        Chiede(s, frase, aVoce);
        Assert.True(s.UltimaRisposta == Niente, s.ToString());
    }

    [Theory]
    [MemberData(nameof(QuattroModi))]
    public void OggiNeHaAncora_AVoceEScritto(string frase, bool aVoce)
    {
        using var s = new Simulatore();
        Metti(s, "farmacia", 0, 16); Metti(s, "dentista", 1, 10);
        Chiede(s, frase, aVoce);
        Assert.True(s.UltimaRisposta == "Oggi hai un impegno: alle 16 in farmacia." + Altro, s.ToString());
    }

    [Theory]
    [MemberData(nameof(QuattroModi))]
    public void OggiNiente_DomaniDue_LiDiceTuttiEDue(string frase, bool aVoce)
    {
        using var s = new Simulatore();
        Metti(s, "dentista", 1, 10); Metti(s, "farmacia", 1, 16);
        Chiede(s, frase, aVoce);
        Assert.True(s.UltimaRisposta == "Oggi non hai impegni, ma domani hai 2 impegni: alle 10 dal dentista e alle 16 in farmacia." + Altro, s.ToString());
    }

    /// <summary>Oggi ne aveva, ma sono gia' passati: "non hai PIU' impegni", e il giorno dopo.</summary>
    [Theory]
    [MemberData(nameof(QuattroModi))]
    public void OggiSoloPassati_DiceCheNonNeHaPiu_EIlGiornoDopo(string frase, bool aVoce)
    {
        using var s = new Simulatore();
        Metti(s, "prelievo", 0, 8); Metti(s, "dentista", 1, 10); Metti(s, "farmacia", 1, 16);
        Chiede(s, frase, aVoce);
        Assert.True(s.UltimaRisposta == "Oggi non hai più impegni, ma domani hai 2 impegni: alle 10 dal dentista e alle 16 in farmacia." + Altro, s.ToString());
        Assert.Equal(DateOnly.FromDateTime(s.Adesso.Date.AddDays(1)), Calendario(s));
    }

    /// <summary>Oggi uno passato e uno ancora da fare: la risposta di oggi, intera, come prima.</summary>
    [Theory]
    [MemberData(nameof(QuattroModi))]
    public void OggiUnoPassatoEUnoDaFare_RispondeConOggi_ComePrima(string frase, bool aVoce)
    {
        using var s = new Simulatore();
        Metti(s, "prelievo", 0, 8); Metti(s, "farmacia", 0, 16); Metti(s, "dentista", 1, 10);
        Chiede(s, frase, aVoce);
        Assert.True(s.UltimaRisposta == "Oggi hai 2 impegni: alle 8 il prelievo e alle 16 in farmacia." + Altro, s.ToString());
    }

    [Theory]
    [MemberData(nameof(QuattroModi))]
    public void IlPrimoGiornoCheNeHa_ETraNoveGiorni(string frase, bool aVoce)
    {
        using var s = new Simulatore();
        Metti(s, "notaio", 9, 9, 30); Metti(s, "cena da Anna", 9, 20);
        Chiede(s, frase, aVoce);
        Assert.True(s.UltimaRisposta == "Oggi non hai impegni, ma giovedì 24 dicembre hai 2 impegni: alle 9 e mezza dal notaio e alle 20 cena da Anna." + Altro, s.ToString());
        Assert.Equal(new DateOnly(2026, 12, 24), Calendario(s));
    }

    [Theory]
    [MemberData(nameof(QuattroModi))]
    public void IlPrimoGiornoCheNeHa_EIlMeseDopo(string frase, bool aVoce)
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "controllo caldaia", Inizio = new DateTime(2027, 1, 15, 11, 0, 0) });
        Chiede(s, frase, aVoce);
        Assert.True(s.UltimaRisposta == "Oggi non hai impegni, ma venerdì 15 gennaio 2027 hai un impegno: alle 11 il controllo caldaia." + Altro, s.ToString());
        Assert.Equal(new DateOnly(2027, 1, 15), Calendario(s));
    }

    /// <summary>Il giorno si chiama come lo chiama sempre: "domani", poi il giorno della settimana col numero.</summary>
    [Theory]
    [InlineData(1, "domani")]
    [InlineData(2, "giovedì 17 dicembre")]
    [InlineData(3, "venerdì 18 dicembre")]
    [InlineData(5, "domenica 20 dicembre")]
    [InlineData(6, "lunedì 21 dicembre")]
    [InlineData(7, "martedì 22 dicembre")]
    [InlineData(16, "giovedì 31 dicembre")]
    [InlineData(17, "venerdì 1 gennaio 2027")]
    [InlineData(40, "domenica 24 gennaio 2027")]
    public void IlGiornoDopo_SiChiamaComeSempre(int traGiorni, string nome)
    {
        foreach (var aVoce in new[] { true, false })
        {
            using var s = new Simulatore();
            Metti(s, "barbiere", traGiorni, 9);
            Chiede(s, "che impegni ho", aVoce);
            Assert.True(s.UltimaRisposta == $"Oggi non hai impegni, ma {nome} hai un impegno: alle 9 dal barbiere." + Altro, s.ToString());
            Assert.Equal(DateOnly.FromDateTime(s.Adesso.Date.AddDays(traGiorni)), Calendario(s));
        }
    }

    /// <summary>Si dice solo il PRIMO giorno che ne ha, non anche quelli dopo.</summary>
    [Theory]
    [MemberData(nameof(QuattroModi))]
    public void DiceSoloIlPrimoGiornoCheNeHa(string frase, bool aVoce)
    {
        using var s = new Simulatore();
        Metti(s, "oculista", 3, 15, 30); Metti(s, "notaio", 9, 9, 30); Metti(s, "cena da Anna", 9, 20);
        Chiede(s, frase, aVoce);
        Assert.True(s.UltimaRisposta == "Oggi non hai impegni, ma venerdì 18 dicembre hai un impegno: alle 15 e mezza dall'oculista." + Altro, s.ToString());
    }

    /// <summary>Solo appuntamenti passati (ieri, stamattina): in arrivo non c'e' niente.</summary>
    [Theory]
    [MemberData(nameof(QuattroModi))]
    public void SoloAppuntamentiPassati_DiceCheNonHaAppuntamenti(string frase, bool aVoce)
    {
        using var ieri = new Simulatore();
        Metti(ieri, "prelievo", -1, 8);
        Chiede(ieri, frase, aVoce);
        Assert.True(ieri.UltimaRisposta == Niente, ieri.ToString());

        using var stamattina = new Simulatore();
        Metti(stamattina, "prelievo", 0, 8);
        Chiede(stamattina, frase, aVoce);
        Assert.True(stamattina.UltimaRisposta == Niente, stamattina.ToString());
    }

    /// <summary>Anche lontanissimo: "non hai appuntamenti segnati" si dice solo se e' vero.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void IlPrimoGiornoCheNeHa_ETraPiuDiUnAnno(bool aVoce)
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "controllo caldaia", Inizio = new DateTime(2028, 2, 15, 11, 0, 0) });
        Chiede(s, "che impegni ho", aVoce);
        Assert.True(s.UltimaRisposta == "Oggi non hai impegni, ma martedì 15 febbraio 2028 hai un impegno: alle 11 il controllo caldaia." + Altro, s.ToString());
    }

    /// <summary>Un appuntamento cancellato non conta: ne' per oggi ne' per i giorni dopo.</summary>
    [Fact]
    public void GliAppuntamentiCancellati_NonContano()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = s.Adesso.Date.AddHours(16), Cancellato = true });
        s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(10), Cancellato = true });
        Metti(s, "barbiere", 2, 9);
        Voce(s, "che impegni ho");
        Assert.True(s.UltimaRisposta == "Oggi non hai impegni, ma giovedì 17 dicembre hai un impegno: alle 9 dal barbiere." + Altro, s.ToString());
    }

    // ------------------------------------------------------------------ l'ora in cui lo chiede

    /// <summary>La sera, con gli impegni di oggi ormai passati.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LaSera_QuelliDiOggiSonoPassati(bool aVoce)
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 21, 0, 0));
        Metti(s, "prelievo", 0, 8); Metti(s, "barbiere", 0, 15); Metti(s, "farmacia", 1, 16);
        Chiede(s, "che impegni ho", aVoce);
        Assert.True(s.UltimaRisposta == "Oggi non hai più impegni, ma domani hai un impegno: alle 16 in farmacia." + Altro, s.ToString());
    }

    /// <summary>L'ultimo dell'anno: il primo giorno che ne ha e' nell'anno nuovo.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFineAnno_IlGiornoENellAnnoNuovo(bool aVoce)
    {
        using var s = new Simulatore(new DateTime(2026, 12, 31, 22, 0, 0));
        s.Arch.Salva(new Appuntamento { Titolo = "pranzo dai nipoti", Inizio = new DateTime(2027, 1, 2, 13, 0, 0) });
        Chiede(s, "che impegni ho", aVoce);
        Assert.True(s.UltimaRisposta == "Oggi non hai impegni, ma sabato 2 gennaio 2027 hai un impegno: alle 13 pranzo dai nipoti." + Altro, s.ToString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DiSabato_LaMessaDiDomani(bool aVoce)
    {
        using var s = new Simulatore(new DateTime(2026, 12, 19, 10, 0, 0));
        Metti(s, "messa", 1, 11);
        Chiede(s, "cosa devo fare", aVoce);
        Assert.True(s.UltimaRisposta == "Oggi non hai impegni, ma domani hai un impegno: alle 11 messa." + Altro, s.ToString());
    }

    /// <summary>Un impegno appena cominciato (da meno di cinque minuti) c'e' ancora; dopo e' passato.</summary>
    [Theory]
    [InlineData(3, "Oggi hai un impegno: alle 10 dal dentista.")]
    [InlineData(4, "Oggi hai un impegno: alle 10 dal dentista.")]
    [InlineData(10, "Oggi non hai più impegni, ma domani hai un impegno: alle 16 in farmacia.")]
    [InlineData(90, "Oggi non hai più impegni, ma domani hai un impegno: alle 16 in farmacia.")]
    public void UnImpegnoAppenaCominciato_CEAncora(int minutiDopo, string atteso)
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 10, 0, 0).AddMinutes(minutiDopo));
        Metti(s, "dentista", 0, 10); Metti(s, "farmacia", 1, 16);
        Voce(s, "che impegni ho");
        Assert.True(s.UltimaRisposta == atteso + Altro, s.ToString());
    }

    /// <summary>Un impegno cominciato e non ancora finito ("dalle 9 e mezza alle 11") c'e' ancora; finito, e' passato.</summary>
    [Theory]
    [InlineData(10, "Oggi hai un impegno: alle 9 e mezza il prelievo.")]
    [InlineData(12, "Oggi non hai più impegni, ma domani hai un impegno: alle 16 in farmacia.")]
    public void UnImpegnoNonAncoraFinito_CEAncora(int oraAdesso, string atteso)
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, oraAdesso, 0, 0));
        s.Arch.Salva(new Appuntamento { Titolo = "prelievo", Inizio = new DateTime(2026, 12, 15, 9, 30, 0), Fine = new DateTime(2026, 12, 15, 11, 0, 0) });
        Metti(s, "farmacia", 1, 16);
        Voce(s, "che impegni ho");
        Assert.True(s.UltimaRisposta == atteso + Altro, s.ToString());
    }

    // ------------------------------------------------------------------ col giorno resta com'era

    /// <summary>"che impegni ho OGGI": ha chiesto di oggi, e di oggi si risponde (niente giorno dopo).</summary>
    [Theory]
    [InlineData("che impegni ho oggi")]
    [InlineData("che impegni ho oggi?")]
    [InlineData("cosa devo fare oggi")]
    [InlineData("oggi che impegni ho")]
    [InlineData("ho impegni oggi?")]
    [InlineData("ho degli impegni oggi?")]
    [InlineData("oggi")]
    public void ColGiorno_Oggi_RestaComEra(string frase)
    {
        foreach (var aVoce in new[] { true, false })
        {
            using var s = new Simulatore();
            Metti(s, "dentista", 1, 10);
            Chiede(s, frase, aVoce);
            Assert.True(s.UltimaRisposta == "Oggi non hai impegni." + Altro, s.ToString());

            // quelli di oggi gia' passati si dicono ancora, come prima
            using var passati = new Simulatore();
            Metti(passati, "prelievo", 0, 8); Metti(passati, "dentista", 1, 10);
            Chiede(passati, frase, aVoce);
            Assert.True(passati.UltimaRisposta == "Oggi hai un impegno: alle 8 il prelievo." + Altro, passati.ToString());
        }
    }

    [Theory]
    [InlineData("che impegni ho domani", "Domani non hai impegni.")]
    [InlineData("cosa devo fare domani?", "Domani non hai impegni.")]
    [InlineData("ho qualche impegno domani?", "Domani non hai impegni.")]
    [InlineData("che impegni ho dopodomani", "Giovedì 17 dicembre non hai impegni.")]
    [InlineData("che impegni ho giovedì 24", "Giovedì 24 dicembre hai un impegno: alle 9 e mezza dal notaio.")]
    [InlineData("che impegni ho stasera", "Stasera non hai impegni.")]
    [InlineData("che impegni ho stamattina", "Stamattina non hai impegni.")]
    [InlineData("cosa ho oggi pomeriggio", "Oggi pomeriggio non hai impegni.")]
    [InlineData("che impegni ho questa settimana", "Questa settimana non hai impegni.")]
    public void ColGiorno_RestaComEra(string frase, string atteso)
    {
        foreach (var aVoce in new[] { true, false })
        {
            using var s = new Simulatore();
            Metti(s, "notaio", 9, 9, 30);
            Chiede(s, frase, aVoce);
            Assert.True(s.UltimaRisposta == atteso + Altro, s.ToString());
        }
    }

    [Theory]
    [InlineData("che impegni ho domani")]
    [InlineData("cosa devo fare domani?")]
    [InlineData("ho qualche impegno domani?")]
    [InlineData("ho degli appuntamenti domani?")]
    [InlineData("quanti impegni ho domani?")]
    public void ColGiorno_Domani_RestaComEra(string frase)
    {
        foreach (var aVoce in new[] { true, false })
        {
            using var s = new Simulatore();
            Metti(s, "dentista", 1, 10);
            Chiede(s, frase, aVoce);
            Assert.True(s.UltimaRisposta == "Domani hai un impegno: alle 10 dal dentista." + Altro, s.ToString());
        }
    }

    /// <summary>"Qual e' il prossimo?" e' un'altra domanda e ha la sua risposta di sempre.</summary>
    [Fact]
    public void IlProssimo_RestaComEra()
    {
        using var s = new Simulatore();
        Metti(s, "dentista", 1, 10);
        Voce(s, "qual è il prossimo appuntamento?");
        Assert.True(s.UltimaRisposta == "Il prossimo è domani alle 10: dal dentista." + Altro, s.ToString());

        using var vuoto = new Simulatore();
        Voce(vuoto, "qual è il prossimo appuntamento?");
        Assert.True(vuoto.UltimaRisposta == Niente, vuoto.ToString());
    }

    // ------------------------------------------------------------------ dentro una conversazione

    /// <summary>Senza il nome, dopo "Ti serve altro?": la stessa risposta.</summary>
    [Fact]
    public void DopoTiServeAltro_SenzaNome_LaStessaRisposta()
    {
        using var s = new Simulatore();
        Metti(s, "dentista", 1, 10);
        Voce(s, "che ore sono");
        Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
        Risponde(s, "che impegni ho");
        Assert.True(s.UltimaRisposta == DomaniDentista, s.ToString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LOraEGliImpegni_InsiemeAllaStessaDomanda(bool aVoce)
    {
        using var s = new Simulatore();
        Metti(s, "dentista", 1, 10);
        Chiede(s, "che ore sono e che impegni ho", aVoce);
        Assert.True(s.UltimaRisposta == "Sono le 10. " + DomaniDentista, s.ToString());
    }

    /// <summary>L'impegno appena detto e' quello di domani: "cancellalo" e' proprio quello.</summary>
    [Fact]
    public void DopoLaRisposta_Cancellalo_EQuelloAppenaDetto()
    {
        using var s = new Simulatore();
        Metti(s, "dentista", 1, 10); Metti(s, "notaio", 9, 9, 30);
        Voce(s, "che impegni ho");
        Assert.True(s.UltimaRisposta == DomaniDentista, s.ToString());
        Risponde(s, "cancellalo");
        Assert.True(s.UltimaRisposta == "Cancello il dentista di domani alle 10?", s.ToString());
        Risponde(s, "sì");
        Assert.True(s.UltimaRisposta == "Fatto, l'ho cancellato." + Altro, s.ToString());
        Assert.Equal(new[] { "notaio" }, s.Arch.Tutti().Select(a => a.Titolo));
    }

    /// <summary>L'elenco appena letto e' quello di domani: "cancellali" chiede solo "Li cancello tutti?".</summary>
    [Fact]
    public void DopoLaRisposta_Cancellali_SonoQuelliAppenaLetti()
    {
        using var s = new Simulatore();
        Metti(s, "prelievo", 0, 8); Metti(s, "dentista", 1, 10); Metti(s, "farmacia", 1, 16); Metti(s, "notaio", 9, 9, 30);
        Voce(s, "che impegni ho");
        Assert.True(s.UltimaRisposta == "Oggi non hai più impegni, ma domani hai 2 impegni: alle 10 dal dentista e alle 16 in farmacia." + Altro, s.ToString());
        Risponde(s, "cancellali");
        Assert.True(s.UltimaRisposta == "Li cancello tutti?", s.ToString());
        Risponde(s, "sì");
        Assert.True(s.UltimaRisposta == "Sei sicuro? Cancello 2 impegni e poi non si possono recuperare.", s.ToString());
        Risponde(s, "sì");
        Assert.True(s.UltimaRisposta == "Fatto, ho cancellato tutti e 2 gli impegni di domani." + Altro, s.ToString());
        Assert.Equal(new[] { "prelievo", "notaio" }, s.Arch.Tutti().OrderBy(a => a.Inizio).Select(a => a.Titolo));
    }

    /// <summary>Non ha letto nessun elenco ("non hai appuntamenti segnati"): "cancellali" non tocca quello di stamattina.</summary>
    [Theory]
    [InlineData("cancellali")]
    [InlineData("cancellalo")]
    public void DopoNonHaiAppuntamenti_Cancellali_NonCancellaNiente(string frase)
    {
        using var s = new Simulatore();
        Metti(s, "prelievo", 0, 8);
        Voce(s, "che impegni ho");
        Assert.True(s.UltimaRisposta == Niente, s.ToString());
        Risponde(s, frase);
        Assert.True(s.UltimaRisposta == Niente, s.ToString());
        Risponde(s, "sì");
        Assert.Single(s.Arch.Tutti());
    }

    /// <summary>"E il giorno dopo?": quello dopo il giorno appena detto.</summary>
    [Fact]
    public void EIlGiornoDopo_EQuelloDopoIlGiornoAppenaDetto()
    {
        using var s = new Simulatore();
        Metti(s, "dentista", 1, 10); Metti(s, "barbiere", 2, 9);
        Voce(s, "che impegni ho");
        Assert.True(s.UltimaRisposta == DomaniDentista, s.ToString());
        Risponde(s, "e il giorno dopo?");
        Assert.True(s.UltimaRisposta.StartsWith("Giovedì 17 dicembre hai un impegno: alle 9 dal barbiere."), s.ToString());
    }

    /// <summary>Con WhatsApp acceso si offre di mandare proprio gli impegni appena detti (quelli del giorno dopo).</summary>
    [Fact]
    public void ConWhatsApp_MandaGliImpegniAppenaDetti()
    {
        using var s = new Simulatore();
        s.Imp.WhatsAppAttivo = true; s.Imp.WhatsAppNumero = "+391234567890";
        Metti(s, "dentista", 1, 10);
        Voce(s, "che impegni ho");
        Assert.True(s.UltimaRisposta == "Oggi non hai impegni, ma domani hai un impegno: alle 10 dal dentista. Vuoi che te li mandi su WhatsApp?", s.ToString());
        Risponde(s, "sì");
        Assert.Equal(Azione.WhatsApp, s.Azioni[^1].Azione);
        Assert.Contains("10:00  Dentista", s.Azioni[^1].Dato);
        Assert.Contains("mercoledì 16 dicembre", s.Azioni[^1].Dato);
    }
}
