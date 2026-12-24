using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// Revisione, RIP-6: un impegno che cade in piu' giorni della settimana (la ginnastica ogni lunedi', mercoledi' e venerdi').
/// "Tutti i venerdì" - come risposta a "Solo questo o tutte le volte?" o gia' nel comando - NON sono "tutte le volte": si toglie
/// il venerdi' dalla ripetizione, da quel venerdi' in poi, e la conferma dice che cosa va e che cosa resta. Gli altri giorni
/// non spariscono mai; dove il venerdi' non si puo' togliere (cade ogni giorno, non cade di venerdi', la frase dice altro)
/// si richiede "Solo questo o tutte le volte?".
/// Oggi e' mercoledi' 16 dicembre 2026, le 10.
/// </summary>
public class RevTuttiIVenerdiTests
{
    public static IEnumerable<object[]> Modi() => RipetizioniCreazioneTests.Modi();

    static readonly DateTime Oggi = new(2026, 12, 16, 10, 0, 0);
    const DayOfWeek Lun = DayOfWeek.Monday, Mar = DayOfWeek.Tuesday, Mer = DayOfWeek.Wednesday, Gio = DayOfWeek.Thursday,
                    Ven = DayOfWeek.Friday, Sab = DayOfWeek.Saturday, Dom = DayOfWeek.Sunday;

    const string DomandaVenerdi = "Cancello la ginnastica di venerdì 18 dicembre alle 9? Si ripete ogni lunedì, mercoledì e venerdì. " + Rip.SoloOTutte;
    const string DomandaOggi = "Cancello la ginnastica di oggi alle 9? Si ripete ogni lunedì, mercoledì e venerdì. " + Rip.SoloOTutte;
    const string ConfermaVenerdi = "Cancello la ginnastica tutti i venerdì, da venerdì 18 dicembre in poi? Il lunedì e il mercoledì restano.";
    const string FattoVenerdi = "Fatto, ho cancellato la ginnastica tutti i venerdì, da venerdì 18 dicembre in poi. Il lunedì e il mercoledì restano. Ti serve altro?";
    const string ConfermaTutte = "Cancello la ginnastica tutte le volte, da venerdì 18 dicembre in poi?";
    const string SoloQuelVenerdi = "Fatto, ho cancellato solo la ginnastica di venerdì 18 dicembre. Le altre volte restano. Ti serve altro?";
    const string Lascio = "Va bene, lo lascio. Ti serve altro?";

    /// <summary>La ginnastica ogni lunedi', mercoledi' e venerdi' alle 9, da lunedi' 7 dicembre.</summary>
    static Simulatore Casa(params DayOfWeek[] giorni)
    {
        var s = new Simulatore(Oggi);
        s.Serie("la ginnastica", Rip.Ogni(giorni.Length > 0 ? giorni : new[] { Lun, Mer, Ven }), new DateTime(2026, 12, 7, 9, 0, 0));
        return s;
    }

    /// <summary>I giorni (alle 9) in cui cade, da un giorno per tanti giorni, una cosa di quei giorni della settimana.</summary>
    static List<DateTime> Attese(DateTime da, int giorni, params DayOfWeek[] quali) =>
        Enumerable.Range(0, giorni).Select(i => da.Date.AddDays(i)).Where(d => quali.Contains(d.DayOfWeek)).Select(d => d.AddHours(9)).ToList();

    static List<DateTime> Ginnastica(Simulatore s, DateTime da, int giorni) =>
        s.Arch.Tra(da.Date, da.Date.AddDays(giorni)).Where(a => a.Titolo == "la ginnastica").Select(a => a.Inizio).OrderBy(x => x).ToList();

    /// <summary>Non e' cambiato niente: cade ancora lunedi', mercoledi' e venerdi', e ci sono tutte le volte.</summary>
    static void Intatta(Simulatore s)
    {
        Assert.True(s.Arch.SerieVive().Single(x => x.Titolo == "la ginnastica").Regola == Rip.Ogni(Lun, Mer, Ven), s.Regole() + "\n" + s);
        Assert.True(Attese(new DateTime(2026, 12, 7), 60, Lun, Mer, Ven).SequenceEqual(Ginnastica(s, new DateTime(2026, 12, 7), 60)), s.ToString());
    }

    /// <summary>Tolti i venerdi' dal 18 dicembre: restano tutti i lunedi' e i mercoledi', e i venerdi' di prima (l'11).</summary>
    static void SenzaIVenerdi(Simulatore s)
    {
        Assert.True(s.Arch.SerieVive().Single().Regola == Rip.Ogni(Lun, Mer), s.Regole() + "\n" + s);
        Assert.True(Attese(Oggi, 60, Lun, Mer).SequenceEqual(Ginnastica(s, Oggi, 60)), s.ToString());
        Assert.True(Attese(new DateTime(2026, 12, 7), 9, Lun, Mer, Ven).SequenceEqual(Ginnastica(s, new DateTime(2026, 12, 7), 9)), s.ToString());
    }

    // ---------------------------------------------------------------- la risposta a "Solo questo o tutte le volte?"

    [Theory]
    [MemberData(nameof(Modi))]
    public void Risposta_TuttiIVenerdi_ToglieSoloIVenerdi(string modo)
    {
        using var s = Casa();
        s.Battuta(modo, "cancella la ginnastica del venerdì", prima: true);
        Assert.True(s.UltimaRisposta == DomandaVenerdi, s.ToString());
        s.Battuta(modo, "tutti i venerdì");
        Assert.True(s.UltimaRisposta == ConfermaVenerdi, s.ToString());
        Intatta(s);   // prima del si' non si tocca niente
        s.Battuta(modo, "sì");
        Assert.True(s.UltimaRisposta == FattoVenerdi, s.ToString());
        SenzaIVenerdi(s);
        s.Voce("che impegni ho la prossima settimana");
        Assert.Equal("La prossima settimana hai ogni lunedì e mercoledì alle 9 la ginnastica. Ti serve altro?", s.UltimaRisposta);
        s.Voce("che impegni ho venerdì");
        Assert.Equal("Venerdì 18 dicembre non hai impegni. Ti serve altro?", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("tutti i venerdì")]
    [InlineData("tutti i venerdi")]
    [InlineData("ogni venerdì")]
    [InlineData("i venerdì")]
    [InlineData("solo i venerdì")]
    [InlineData("sì, tutti i venerdì")]
    [InlineData("di tutti i venerdì")]
    [InlineData("tutti i venerdì, grazie")]
    [InlineData("cancella tutti i venerdì")]
    [InlineData("quella di tutti i venerdì")]
    [InlineData("la ginnastica di tutti i venerdì")]
    public void Risposta_ModiDiDirlo(string risposta)
    {
        foreach (var modo in new[] { "voce", "scritto" })
        {
            using var s = Casa();
            s.Dialogo(modo, "cancella la ginnastica del venerdì", risposta);
            Assert.True(s.UltimaRisposta == ConfermaVenerdi, modo + "\n" + s);
            Intatta(s);
            s.Battuta(modo, "sì");
            Assert.True(s.UltimaRisposta == FattoVenerdi, modo + "\n" + s);
            SenzaIVenerdi(s);
        }
    }

    [Theory]
    [MemberData(nameof(Modi))]
    public void Risposta_IlNo_NonToglieNiente(string modo)
    {
        using var s = Casa();
        s.Dialogo(modo, "cancella la ginnastica del venerdì", "tutti i venerdì", "no");
        Assert.True(s.UltimaRisposta == Lascio, s.ToString());
        Intatta(s);
    }

    [Theory]
    [MemberData(nameof(Modi))]
    public void LaPiscinaDelMartedi_IlGiovediResta(string modo)
    {
        using var s = new Simulatore(Oggi);
        s.Serie("in piscina", Rip.Ogni(Mar, Gio), new DateTime(2026, 12, 8, 10, 0, 0));
        s.Battuta(modo, "cancella la piscina del martedì", prima: true);
        Assert.True(s.UltimaRisposta == "Cancello in piscina di martedì 22 dicembre alle 10? Si ripete ogni martedì e giovedì. " + Rip.SoloOTutte, s.ToString());
        s.Battuta(modo, "tutti i martedì");
        Assert.True(s.UltimaRisposta == "Cancello in piscina tutti i martedì, da martedì 22 dicembre in poi? Il giovedì resta.", s.ToString());
        s.Battuta(modo, "sì");
        Assert.True(s.UltimaRisposta == "Fatto, ho cancellato in piscina tutti i martedì, da martedì 22 dicembre in poi. Il giovedì resta. Ti serve altro?", s.ToString());
        Assert.True(s.Arch.SerieVive().Single().Regola == Rip.Ogni(Gio), s.Regole());
        var volte = s.Volte("in piscina", 40);
        Assert.True(volte.Count == 6 && volte.All(v => v.DayOfWeek == Gio && v.Hour == 10), s.ToString());
        Assert.Equal(Rip.Il(17, 12, 10), volte[0]);
        s.Voce("che impegni ho la prossima settimana");
        Assert.Equal("La prossima settimana hai ogni giovedì alle 10 in piscina. Ti serve altro?", s.UltimaRisposta);
    }

    [Theory]
    [InlineData(Dom, "cancella la ginnastica di domenica", "tutte le domeniche",
        "Cancello la ginnastica tutte le domeniche, da domenica 20 dicembre in poi? Il lunedì e il mercoledì restano.")]
    [InlineData(Dom, "cancella la ginnastica di domenica", "le domeniche",
        "Cancello la ginnastica tutte le domeniche, da domenica 20 dicembre in poi? Il lunedì e il mercoledì restano.")]
    [InlineData(Dom, "cancella la ginnastica di domenica", "ogni domenica",
        "Cancello la ginnastica tutte le domeniche, da domenica 20 dicembre in poi? Il lunedì e il mercoledì restano.")]
    [InlineData(Sab, "cancella la ginnastica di sabato", "tutti i sabati",
        "Cancello la ginnastica tutti i sabati, da sabato 19 dicembre in poi? Il lunedì e il mercoledì restano.")]
    [InlineData(Sab, "cancella la ginnastica di sabato", "i sabati",
        "Cancello la ginnastica tutti i sabati, da sabato 19 dicembre in poi? Il lunedì e il mercoledì restano.")]
    public void SabatiEDomeniche(DayOfWeek terzo, string comando, string risposta, string conferma)
    {
        using var s = Casa(Lun, Mer, terzo);
        s.Voce(comando).Risponde(risposta);
        Assert.True(s.UltimaRisposta == conferma, s.ToString());
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == conferma.Replace("Cancello", "Fatto, ho cancellato").Replace("in poi?", "in poi.") + " Ti serve altro?", s.ToString());
        Assert.True(s.Arch.SerieVive().Single().Regola == Rip.Ogni(Lun, Mer), s.Regole());
        Assert.True(Attese(Oggi, 40, Lun, Mer).SequenceEqual(Ginnastica(s, Oggi, 40)), s.ToString());
    }

    [Fact]
    public void RestaLaDomenica_LoDiceColSuoArticolo()
    {
        using var s = new Simulatore(Oggi);
        s.Serie("il mercato", Rip.Ogni(Sab, Dom), new DateTime(2026, 12, 5, 8, 0, 0));
        s.Voce("cancella il mercato di sabato").Risponde("tutti i sabati");
        Assert.True(s.UltimaRisposta == "Cancello il mercato tutti i sabati, da sabato 19 dicembre in poi? La domenica resta.", s.ToString());
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == "Fatto, ho cancellato il mercato tutti i sabati, da sabato 19 dicembre in poi. La domenica resta. Ti serve altro?", s.ToString());
        Assert.True(s.Volte("il mercato", 30).All(v => v.DayOfWeek == Dom) && s.Volte("il mercato", 30).Count == 4, s.ToString());
    }

    // ---------------------------------------------------------------- gia' nel comando

    [Theory]
    [InlineData("cancella la ginnastica di tutti i venerdì")]
    [InlineData("cancella la ginnastica tutti i venerdì")]
    [InlineData("cancella la ginnastica ogni venerdì")]
    [InlineData("cancella la ginnastica di ogni venerdì")]
    [InlineData("togli la ginnastica tutti i venerdì")]
    [InlineData("elimina la ginnastica di tutti i venerdì")]
    [InlineData("cancella tutti i venerdì la ginnastica")]
    public void NelComando_ToglieSoloIVenerdi(string comando)
    {
        foreach (var modo in new[] { "voce", "nome", "scritto" })
        {
            using var s = Casa();
            s.Battuta(modo, comando, prima: true);
            Assert.True(s.UltimaRisposta == ConfermaVenerdi, modo + "\n" + s);
            Intatta(s);
            s.Battuta(modo, "sì");
            Assert.True(s.UltimaRisposta == FattoVenerdi, modo + "\n" + s);
            SenzaIVenerdi(s);
        }
    }

    [Theory]
    [MemberData(nameof(Modi))]
    public void NelComando_IlNo_NonToglieNiente(string modo)
    {
        using var s = Casa();
        s.Dialogo(modo, "cancella la ginnastica di tutti i venerdì", "no");
        Assert.True(s.UltimaRisposta == Lascio, s.ToString());
        Intatta(s);
    }

    // ---------------------------------------------------------------- da quando

    [Fact]
    public void DaQuelVenerdiInPoi_IVenerdiDiPrimaRestano()
    {
        using var s = Casa();
        s.Voce("cancella la ginnastica di venerdì 25").Risponde("tutti i venerdì");
        Assert.True(s.UltimaRisposta == "Cancello la ginnastica tutti i venerdì, da venerdì 25 dicembre in poi? Il lunedì e il mercoledì restano.", s.ToString());
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == "Fatto, ho cancellato la ginnastica tutti i venerdì, da venerdì 25 dicembre in poi. Il lunedì e il mercoledì restano. Ti serve altro?", s.ToString());
        var attese = Attese(Oggi, 60, Lun, Mer);
        attese.Add(Rip.Il(18, 12, 9));
        Assert.True(attese.OrderBy(x => x).SequenceEqual(Ginnastica(s, Oggi, 60)), s.ToString());
    }

    [Theory]
    [MemberData(nameof(Modi))]
    public void SiParlavaDiUnAltroGiorno_DalPrimoVenerdi_EQuelloDiOggiResta(string modo)
    {
        using var s = Casa();
        s.Battuta(modo, "cancella la ginnastica", prima: true);
        Assert.True(s.UltimaRisposta == DomandaOggi, s.ToString());
        s.Battuta(modo, "tutti i venerdì");
        Assert.True(s.UltimaRisposta == ConfermaVenerdi, s.ToString());
        s.Battuta(modo, "sì");
        Assert.True(s.UltimaRisposta == FattoVenerdi, s.ToString());
        SenzaIVenerdi(s);   // (quella di oggi, mercoledi', c'e' ancora)
    }

    [Theory]
    [InlineData("cancella la ginnastica", "tutti i venerdì")]
    [InlineData("cancella la ginnastica di tutti i venerdì", null)]
    public void SiParlavaDiUnAltroGiorno_NoSoloQuesto_EIlVenerdi_ELoChiede(string comando, string? risposta)
    {
        using var s = Casa();
        s.Voce(comando);
        if (risposta != null) s.Risponde(risposta);
        Assert.True(s.UltimaRisposta == ConfermaVenerdi, s.ToString());
        s.Risponde("no, solo questo");
        Assert.True(s.UltimaRisposta == "Cancello solo la ginnastica di venerdì 18 dicembre alle 9?", s.ToString());
        Intatta(s);
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == SoloQuelVenerdi, s.ToString());
        Assert.True(s.Arch.SerieVive().Single().Regola == Rip.Ogni(Lun, Mer, Ven), s.Regole());
        Assert.True(Attese(Oggi, 60, Lun, Mer, Ven).Where(d => d != Rip.Il(18, 12, 9)).SequenceEqual(Ginnastica(s, Oggi, 60)), s.ToString());
    }

    [Fact]
    public void OgniDueSettimane_IlLunediDellaSettimanaGiusta()
    {
        using var s = new Simulatore(Oggi);
        s.Serie("la ginnastica", new Regola(Frequenza.Settimana, 2, Regola.Maschera(Lun, Ven)), new DateTime(2026, 12, 18, 9, 0, 0));
        s.Voce("cancella la ginnastica");
        Assert.True(s.UltimaRisposta == "Cancello la ginnastica di venerdì 18 dicembre alle 9? Si ripete ogni due settimane il lunedì e il venerdì. " + Rip.SoloOTutte, s.ToString());
        s.Risponde("tutti i lunedì");
        Assert.True(s.UltimaRisposta == "Cancello la ginnastica tutti i lunedì, da lunedì 28 dicembre in poi? Il venerdì resta.", s.ToString());
        s.Risponde("sì");
        Assert.True(s.UltimaRisposta == "Fatto, ho cancellato la ginnastica tutti i lunedì, da lunedì 28 dicembre in poi. Il venerdì resta. Ti serve altro?", s.ToString());
        Assert.Equal(new[] { Rip.Il(18, 12, 9), Rip.Il(1, 1, 9, 0, 2027), Rip.Il(15, 1, 9, 0, 2027), Rip.Il(29, 1, 9, 0, 2027) }, s.Volte("la ginnastica", 50));
    }

    // ---------------------------------------------------------------- ci ripensa

    [Theory]
    [MemberData(nameof(Modi))]
    public void CiRipensa_NoSoloQuesto(string modo)
    {
        using var s = Casa();
        s.Dialogo(modo, "cancella la ginnastica del venerdì", "tutti i venerdì", "no, solo questo");
        Assert.True(s.UltimaRisposta == SoloQuelVenerdi, s.ToString());
        Assert.True(s.Arch.SerieVive().Single().Regola == Rip.Ogni(Lun, Mer, Ven), s.Regole());
        Assert.True(Attese(Oggi, 60, Lun, Mer, Ven).Where(d => d != Rip.Il(18, 12, 9)).SequenceEqual(Ginnastica(s, Oggi, 60)), s.ToString());
    }

    [Theory]
    [MemberData(nameof(Modi))]
    public void CiRipensa_NoTutteLeVolte_LoDiceEAspetta(string modo)
    {
        using var s = Casa();
        s.Dialogo(modo, "cancella la ginnastica del venerdì", "tutti i venerdì", "no, tutte le volte");
        Assert.True(s.UltimaRisposta == ConfermaTutte, s.ToString());
        Intatta(s);
        s.Battuta(modo, "sì");
        Assert.True(s.UltimaRisposta == "Fatto, ho cancellato la ginnastica tutte le volte, da venerdì 18 dicembre in poi. Ti serve altro?", s.ToString());
        Assert.Empty(Ginnastica(s, new DateTime(2026, 12, 18), 60));
    }

    [Theory]
    [MemberData(nameof(Modi))]
    public void CiRipensa_NoTuttiILunedi(string modo)
    {
        using var s = Casa();
        s.Dialogo(modo, "cancella la ginnastica del venerdì", "tutti i venerdì", "no, tutti i lunedì");
        Assert.True(s.UltimaRisposta == "Cancello la ginnastica tutti i lunedì, da lunedì 21 dicembre in poi? Il mercoledì e il venerdì restano.", s.ToString());
        s.Battuta(modo, "sì");
        Assert.True(s.UltimaRisposta == "Fatto, ho cancellato la ginnastica tutti i lunedì, da lunedì 21 dicembre in poi. Il mercoledì e il venerdì restano. Ti serve altro?", s.ToString());
        Assert.True(s.Arch.SerieVive().Single().Regola == Rip.Ogni(Mer, Ven), s.Regole());
        Assert.True(Attese(Oggi, 60, Mer, Ven).SequenceEqual(Ginnastica(s, Oggi, 60)), s.ToString());
    }

    [Theory]
    [MemberData(nameof(Modi))]
    public void DopoTutteLeVolte_NoTuttiIVenerdi(string modo)
    {
        using var s = Casa();
        s.Dialogo(modo, "cancella la ginnastica del venerdì", "tutte le volte");
        Assert.True(s.UltimaRisposta == ConfermaTutte, s.ToString());
        s.Battuta(modo, "no, tutti i venerdì");
        Assert.True(s.UltimaRisposta == ConfermaVenerdi, s.ToString());
        s.Battuta(modo, "sì");
        Assert.True(s.UltimaRisposta == FattoVenerdi, s.ToString());
        SenzaIVenerdi(s);
    }

    [Theory]
    [MemberData(nameof(Modi))]
    public void DopoSoloQuesto_NoTuttiIVenerdi(string modo)
    {
        using var s = Casa();
        s.Battuta(modo, "cancella solo la ginnastica di venerdì", prima: true);
        Assert.True(s.UltimaRisposta == "Cancello solo la ginnastica di venerdì 18 dicembre alle 9?", s.ToString());
        s.Battuta(modo, "no, tutti i venerdì");
        Assert.True(s.UltimaRisposta == ConfermaVenerdi, s.ToString());
        Intatta(s);
    }

    // ---------------------------------------------------------------- dove non si puo': si richiede, e non sparisce niente

    [Theory]
    [InlineData("tutti i martedì")]               // di martedi' non cade
    [InlineData("ogni sabato")]
    [InlineData("tutti i venerdì di gennaio")]    // dice dell'altro
    [InlineData("tutti i venerdì tranne questo")]
    [InlineData("tutti i venerdì e i lunedì")]    // due giorni insieme
    public void NonChiaro_SiRichiede_ENonSparisceNiente(string risposta)
    {
        foreach (var modo in new[] { "nome", "scritto" })
        {
            using var s = Casa();
            s.Dialogo(modo, "cancella la ginnastica del venerdì", risposta);
            Assert.True(s.UltimaRisposta == Rip.NonCapitoSoloOTutte, modo + "\n" + s);
            Intatta(s);
            // la domanda e' ancora aperta
            s.Battuta(modo, "tutti i venerdì");
            Assert.True(s.UltimaRisposta == ConfermaVenerdi, modo + "\n" + s);
        }
    }

    [Theory]
    [InlineData("tutti i martedì")]
    [InlineData("non tutti i venerdì")]
    [InlineData("tutti i venerdì di gennaio")]
    [InlineData("tutti i venerdì e i lunedì")]
    public void NonChiaro_SenzaNome_MaiTutteLeVolte(string risposta)
    {
        using var s = Casa();
        s.Voce("cancella la ginnastica del venerdì").Risponde(risposta);
        Assert.DoesNotContain("tutte le volte,", s.UltimaRisposta);
        Assert.DoesNotContain("Fatto", s.UltimaRisposta);
        s.Risponde("sì");
        Assert.DoesNotContain("Fatto", s.UltimaRisposta);
        Intatta(s);
    }

    [Theory]
    [MemberData(nameof(Modi))]
    public void OgniGiorno_TuttiIVenerdi_NonSonoTutteLeVolte(string modo)
    {
        using var s = new Simulatore(Oggi);
        s.Pastiglia();
        s.Battuta(modo, "cancella la pastiglia di venerdì", prima: true);
        Assert.True(s.UltimaRisposta == "Cancello la pastiglia di venerdì 18 dicembre alle 8? Si ripete ogni giorno. " + Rip.SoloOTutte, s.ToString());
        s.Battuta(modo, "tutti i venerdì");
        Assert.True(s.UltimaRisposta == Rip.NonCapitoSoloOTutte, s.ToString());
        Assert.Equal(30, s.Volte("la pastiglia", 30).Count);
        s.Battuta(modo, "solo questo");
        Assert.True(s.UltimaRisposta == "Fatto, ho cancellato solo la pastiglia di venerdì 18 dicembre. Le altre volte restano. Ti serve altro?", s.ToString());
        Assert.Equal(29, s.Volte("la pastiglia", 30).Count);
        Assert.Equal("la pastiglia: FREQ=DAILY", s.Regole());
    }

    [Theory]
    [InlineData("cancella la pastiglia di tutti i venerdì")]
    [InlineData("cancella la pastiglia ogni venerdì")]
    public void OgniGiorno_NelComando_SiChiede(string comando)
    {
        foreach (var modo in new[] { "voce", "scritto" })
        {
            using var s = new Simulatore(Oggi);
            s.Pastiglia();
            s.Battuta(modo, comando, prima: true);
            Assert.True(s.UltimaRisposta.EndsWith("Si ripete ogni giorno. " + Rip.SoloOTutte), modo + "\n" + s);
            Assert.Equal(30, s.Volte("la pastiglia", 30).Count);
        }
    }

    [Theory]
    [InlineData("cancella la ginnastica di tutti i sabati")]                        // di sabato non cade
    [InlineData("cancella la ginnastica di tutti i venerdì e di tutti i lunedì")]   // due giorni insieme
    public void NelComando_NonChiaro_SiChiede_MaiTutteLeVolte(string comando)
    {
        foreach (var modo in new[] { "voce", "scritto" })
        {
            using var s = Casa();
            s.Battuta(modo, comando, prima: true);
            Assert.True(s.UltimaRisposta == DomandaOggi, modo + "\n" + s);
            Intatta(s);
        }
    }

    // ---------------------------------------------------------------- quello che non cambia

    [Theory]
    [MemberData(nameof(Modi))]
    public void CadeSoloQuelGiorno_TuttiILunediSonoTutteLeVolte(string modo)
    {
        using var s = new Simulatore(Oggi);
        s.Ginnastica();   // ogni lunedi'
        s.Dialogo(modo, "cancella la ginnastica del lunedì", "tutti i lunedì");
        Assert.True(s.UltimaRisposta == "Cancello la ginnastica tutte le volte, da lunedì 21 dicembre in poi?", s.ToString());
        s.Battuta(modo, "sì");
        Assert.True(s.UltimaRisposta == "Fatto, ho cancellato la ginnastica tutte le volte, da lunedì 21 dicembre in poi. Ti serve altro?", s.ToString());
        Assert.Empty(s.Volte("la ginnastica", 60));
    }

    [Theory]
    [InlineData("cancella la ginnastica di tutti i lunedì")]
    [InlineData("cancella la ginnastica ogni lunedì")]
    public void CadeSoloQuelGiorno_NelComando(string comando)
    {
        using var s = new Simulatore(Oggi);
        s.Ginnastica();
        s.Voce(comando);
        Assert.True(s.UltimaRisposta == "Cancello la ginnastica tutte le volte, da lunedì 21 dicembre in poi?", s.ToString());
    }

    [Theory]
    [MemberData(nameof(Modi))]
    public void TutteLeVolte_RestaTutteLeVolte(string modo)
    {
        using var s = Casa();
        s.Dialogo(modo, "cancella la ginnastica del venerdì", "tutte le volte");
        Assert.True(s.UltimaRisposta == ConfermaTutte, s.ToString());
        s.Battuta(modo, "sì");
        Assert.Empty(Ginnastica(s, new DateTime(2026, 12, 18), 60));
        Assert.Equal(new[] { Rip.Il(16, 12, 9) }, Ginnastica(s, Oggi, 60));
    }

    [Theory]
    [MemberData(nameof(Modi))]
    public void SoloQuesto_RestaSoloQuesto(string modo)
    {
        using var s = Casa();
        s.Dialogo(modo, "cancella la ginnastica del venerdì", "solo questo");
        Assert.True(s.UltimaRisposta == SoloQuelVenerdi, s.ToString());
        Assert.True(s.Arch.SerieVive().Single().Regola == Rip.Ogni(Lun, Mer, Ven), s.Regole());
    }

    // ---------------------------------------------------------------- l'archivio

    [Fact]
    public void Archivio_TagliaLontano_IVenerdiDiPrimaCiSonoTutti_ENienteDoppio()
    {
        using var s = Casa();
        var serie = s.Arch.SerieVive().Single();
        var dal = new DateOnly(2027, 3, 26);   // un venerdi' di marzo: molto piu' in la' di quanto e' gia' preparato
        Assert.True(s.Arch.TogliGiorniSerieDa(serie.Id, Regola.Maschera(Ven), dal) >= 0);
        Assert.True(s.Arch.SerieVive().Single().Regola == Rip.Ogni(Lun, Mer), s.Regole());
        var inizio = new DateTime(2026, 12, 7);
        var tutte = Ginnastica(s, inizio, 200);
        var attese = Attese(inizio, 200, Lun, Mer).Concat(Attese(inizio, 200, Ven).Where(d => DateOnly.FromDateTime(d) < dal)).OrderBy(x => x).ToList();
        Assert.True(attese.SequenceEqual(tutte), string.Join(" ", tutte.Select(d => d.ToString("dd/MM"))));
        // chiedere di nuovo non ne fa il doppio, e non fa tornare i venerdi'
        s.Arch.Assicura(inizio.AddDays(400));
        Assert.True(attese.SequenceEqual(Ginnastica(s, inizio, 200)));
    }

    [Fact]
    public void Archivio_DueGiorniInsieme_RestaIlTerzo()
    {
        using var s = Casa();
        var serie = s.Arch.SerieVive().Single();
        // (ritorna quante ne ha tolte di quelle gia' preparate: qui nessuno le aveva ancora chieste)
        Assert.Equal(0, s.Arch.TogliGiorniSerieDa(serie.Id, Regola.Maschera(Lun, Ven), new DateOnly(2026, 12, 18)));
        Assert.True(s.Arch.SerieVive().Single().Regola == Rip.Ogni(Mer), s.Regole());
        Assert.True(Attese(new DateTime(2026, 12, 18), 60, Mer).SequenceEqual(Ginnastica(s, new DateTime(2026, 12, 18), 60)), s.ToString());
        // quelle di prima (lunedi' 7 e 14, mercoledi' 9 e 16, venerdi' 11) restano
        Assert.True(Attese(new DateTime(2026, 12, 7), 11, Lun, Mer, Ven).SequenceEqual(Ginnastica(s, new DateTime(2026, 12, 7), 11)), s.ToString());
    }

    [Fact]
    public void Archivio_DoveNonSiPuo_NonCambiaNiente()
    {
        using var s = Casa();
        var serie = s.Arch.SerieVive().Single();
        var dal = new DateOnly(2026, 12, 18);
        Assert.Equal(-1, s.Arch.TogliGiorniSerieDa(serie.Id, Regola.Maschera(Mar), dal));             // di martedi' non cade
        Assert.Equal(-1, s.Arch.TogliGiorniSerieDa(serie.Id, Regola.Maschera(Lun, Mer, Ven), dal));   // non resterebbe nessun giorno
        Assert.Equal(-1, s.Arch.TogliGiorniSerieDa(serie.Id + 100, Regola.Maschera(Ven), dal));       // non c'e'
        Intatta(s);
        var pastiglia = s.Pastiglia();
        Assert.Equal(-1, s.Arch.TogliGiorniSerieDa(pastiglia.Id, Regola.Maschera(Ven), dal));         // cade ogni giorno
        Assert.Equal(30, s.Volte("la pastiglia", 30).Count);
        Intatta(s);
    }

    [Fact]
    public void Archivio_QuellaCancellataDaSola_NonTorna_EQuellaSpostataDaSola_RestaDove()
    {
        using var s = Casa();
        var serie = s.Arch.SerieVive().Single();
        var lunedi = s.Arch.DelGiorno(new DateOnly(2026, 12, 21)).Single();
        lunedi.Cancellato = true; s.Arch.Salva(lunedi);
        var mercoledi = s.Arch.DelGiorno(new DateOnly(2026, 12, 23)).Single();
        mercoledi.Inizio = Rip.Il(24, 12, 16); s.Arch.Salva(mercoledi);
        // (di venerdi' gia' preparati ce n'era uno: il 18)
        Assert.Equal(1, s.Arch.TogliGiorniSerieDa(serie.Id, Regola.Maschera(Ven), new DateOnly(2026, 12, 18)));
        s.Arch.Assicura(Oggi.AddDays(60));
        var attese = Attese(Oggi, 40, Lun, Mer).Where(d => d != Rip.Il(21, 12, 9) && d != Rip.Il(23, 12, 9)).Append(Rip.Il(24, 12, 16)).OrderBy(x => x).ToList();
        Assert.True(attese.SequenceEqual(Ginnastica(s, Oggi, 40)), s.ToString());
    }
}
