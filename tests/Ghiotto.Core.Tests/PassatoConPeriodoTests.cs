using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// Le domande sul passato con un periodo (segnalato dall'utente il 23 dicembre: "se chiedo quando sono andato dal dentista
/// l anno scorso mi da una strana risposta" - "credo abbia cercato una mail").
/// - "l'anno scorso", "nel 2025", "a giugno", "il mese scorso", "due anni fa": dicono DOVE guardare, non sono parole da trovare;
/// - con un periodo, o chiedendo "quante volte": se le volte sono piu' di una dice quante e quando (deciso dall'utente);
/// - la posta non si guarda mai (deciso dall'utente: "la posta si cerca soltanto quando chiedi delle mail");
/// - "di novembre", "del 2025" attaccati a una cosa ("la bolletta di novembre") restano parte della cosa;
/// - senza periodo e senza "quante volte" resta com'era: l'ultima volta.
/// </summary>
public class PassatoConPeriodoTests
{
    static readonly DateTime Ora = new(2026, 12, 15, 10, 0, 0);      // martedi', come il Simulatore

    /// <summary>Le lettere dicono che cosa c'e' nel calendario e nelle note.</summary>
    static Simulatore Nuovo(string dati)
    {
        var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        void A(string titolo, int anno, int mese, int giorno, int ore = 9) =>
            s.Arch.Salva(new Appuntamento { Titolo = titolo, Inizio = new DateTime(anno, mese, giorno, ore, 0, 0), Avvisato = true, Confermato = true });
        if (dati.Contains('a')) A("dentista", 2024, 11, 5);        // martedi' 5 novembre 2024
        if (dati.Contains('b')) A("dentista", 2025, 2, 3);         // lunedi' 3 febbraio 2025
        if (dati.Contains('c')) A("dentista", 2025, 6, 26, 16);    // giovedi' 26 giugno 2025
        if (dati.Contains('d')) A("dentista", 2026, 3, 10);        // martedi' 10 marzo 2026
        if (dati.Contains('e')) A("dentista", 2027, 1, 20);        // deve ancora venire: non e' "passato"
        if (dati.Contains('f')) A("oculista", 2025, 2, 10);        // un'altra cosa, nello stesso anno
        if (dati.Contains('g')) A("dentista", 2026, 11, 12);       // giovedi' 12 novembre 2026 (il mese scorso)
        if (dati.Contains('h')) A("dentista", 2026, 12, 9);        // mercoledi' 9 dicembre 2026 (la settimana scorsa)
        if (dati.Contains('i')) A("dentista", 2026, 12, 14, 15);   // ieri
        if (dati.Contains('m')) { A("dentista", 2025, 3, 4); A("dentista", 2025, 9, 9); A("dentista", 2025, 12, 1); }   // con b e c: cinque nel 2025
        if (dati.Contains('n')) s.Arch.SalvaNota(new Nota { Testo = "venduto la macchina", Data = new DateTime(2025, 5, 10) });
        if (dati.Contains('o')) s.Arch.SalvaNota(new Nota { Testo = "pagato la bolletta di novembre", Data = new DateTime(2026, 12, 5) });
        if (dati.Contains('p')) s.Arch.SalvaNota(new Nota { Testo = "pagato il bollo del 2025", Data = new DateTime(2026, 1, 15) });
        if (dati.Contains('z')) s.Posta.Aggiungi(new DateTime(2025, 6, 26, 9, 0, 0), "Studio dentistico", "Promemoria: il dentista l'anno scorso");
        return s;
    }

    static string Risposta(string dati, string frase, bool voce)
    {
        using var s = Nuovo(dati);
        if (voce) s.Dice(frase, true); else s.Scrive(frase);
        return string.Join(" | ", s.Detto);
    }

    // ------------------------------------------------------------------ piu' volte nel periodo: quante e quando
    public static IEnumerable<object[]> PiuVolte()
    {
        const string due = " l'ho trovato 2 volte: l'ultima giovedì 26 giugno 2025, prima lunedì 3 febbraio 2025. Ti serve altro?";
        var casi = new (string Frase, string Inizio)[]
        {
            ("quando sono andato dal dentista l'anno scorso", "L'anno scorso"),
            ("quando sono andato dal dentista l anno scorso", "L'anno scorso"),
            ("quando sono andato dal dentista lo scorso anno", "L'anno scorso"),
            ("quando sono andato dal dentista l'anno passato", "L'anno scorso"),
            ("quando sono andata dal dentista l'anno scorso", "L'anno scorso"),
            ("quando sono stato dal dentista l'anno scorso", "L'anno scorso"),
            ("l'anno scorso quando sono andato dal dentista", "L'anno scorso"),
            ("quante volte sono andato dal dentista l'anno scorso", "L'anno scorso"),
            ("quando sono andato dal dentista nel 2025", "Nel 2025"),
            ("quando sono andato dal dentista nell'anno 2025", "Nel 2025"),
            ("quando sono andato dal dentista durante il 2025", "Nel 2025"),
            ("quante volte sono andato dal dentista nel 2025", "Nel 2025"),
            ("nel 2025 quando sono andato dal dentista", "Nel 2025"),
        };
        foreach (var (frase, inizio) in casi)
            foreach (var voce in new[] { false, true })
                yield return new object[] { frase, voce, inizio + due };
    }

    [Theory, MemberData(nameof(PiuVolte))]
    public void PiuVolteNelPeriodo_DiceQuanteEQuando(string frase, bool voce, string attesa) =>
        Assert.Equal(attesa, Risposta("abcdef", frase, voce));

    [Theory]
    [InlineData(false), InlineData(true)]
    public void CinqueVolteNelPeriodo_DiceLeUltimeQuattro(bool voce) =>
        Assert.Equal("L'anno scorso l'ho trovato 5 volte: le ultime quattro: lunedì 1 dicembre 2025, martedì 9 settembre 2025, giovedì 26 giugno 2025 e martedì 4 marzo 2025. Ti serve altro?",
            Risposta("abcdm", "quando sono andato dal dentista l'anno scorso", voce));

    [Theory]
    [InlineData(false), InlineData(true)]
    public void DueAnniFa_ContaQuelleIntornoAQuelPeriodo(bool voce) =>
        Assert.Equal("Circa 2 anni fa l'ho trovato 2 volte: l'ultima lunedì 3 febbraio 2025, prima martedì 5 novembre 2024. Ti serve altro?",
            Risposta("abcdef", "quando sono andato dal dentista due anni fa", voce));

    // ------------------------------------------------------------------ una volta sola nel periodo: quando
    [Theory]
    [InlineData("quando sono andato dal dentista a giugno dell'anno scorso", "Era giovedì 26 giugno 2025: il dentista. Ti serve altro?")]
    [InlineData("quando sono andato dal dentista a giugno 2025", "Era giovedì 26 giugno 2025: il dentista. Ti serve altro?")]
    [InlineData("quando sono andato dal dentista a giugno del 2025", "Era giovedì 26 giugno 2025: il dentista. Ti serve altro?")]
    [InlineData("quando sono andato dal dentista nel giugno 2025", "Era giovedì 26 giugno 2025: il dentista. Ti serve altro?")]
    [InlineData("quando sono andato dal dentista a giugno nel 2025", "Era giovedì 26 giugno 2025: il dentista. Ti serve altro?")]
    [InlineData("quando sono andato dal dentista nel 2025 a giugno", "Era giovedì 26 giugno 2025: il dentista. Ti serve altro?")]
    [InlineData("quando sono andato dal dentista a fine giugno 2025", "Era giovedì 26 giugno 2025: il dentista. Ti serve altro?")]
    [InlineData("quando sono andato dal dentista a febbraio 2025", "Era lunedì 3 febbraio 2025: il dentista. Ti serve altro?")]
    [InlineData("quando sono andato dal dentista a novembre 2024", "Era martedì 5 novembre 2024: il dentista. Ti serve altro?")]
    [InlineData("quando sono andato dal dentista nel 2024", "Era martedì 5 novembre 2024: il dentista. Ti serve altro?")]
    [InlineData("quando sono andato dal dentista a marzo", "Era martedì 10 marzo 2026: il dentista. Ti serve altro?")]
    [InlineData("quando sono andato dal dentista in marzo", "Era martedì 10 marzo 2026: il dentista. Ti serve altro?")]
    [InlineData("quando sono andato dal dentista quest'anno", "Era martedì 10 marzo 2026: il dentista. Ti serve altro?")]
    [InlineData("quando sono andato dal dentista quest anno", "Era martedì 10 marzo 2026: il dentista. Ti serve altro?")]
    [InlineData("quante volte sono andato dal dentista quest'anno", "Quest'anno l'ho trovato una volta sola: martedì 10 marzo 2026. Ti serve altro?")]
    [InlineData("quante volte sono andato dal dentista nel 2024", "Nel 2024 l'ho trovato una volta sola: martedì 5 novembre 2024. Ti serve altro?")]
    [InlineData("l'ultima volta che sono andato dal dentista l'anno scorso", "Era giovedì 26 giugno 2025: il dentista. Ti serve altro?")]
    [InlineData("quando sono andato dall'oculista l'anno scorso", "Era lunedì 10 febbraio 2025: l'oculista. Ti serve altro?")]
    public void UnaVoltaNelPeriodo(string frase, string attesa)
    {
        Assert.Equal(attesa, Risposta("abcdef", frase, false));
        Assert.Equal(attesa, Risposta("abcdef", frase, true));
    }

    [Theory]
    [InlineData("g", "quando sono andato dal dentista il mese scorso", "Era giovedì 12 novembre 2026: il dentista. Ti serve altro?")]
    [InlineData("g", "quando sono andato dal dentista lo scorso mese", "Era giovedì 12 novembre 2026: il dentista. Ti serve altro?")]
    [InlineData("gh", "quando sono andato dal dentista la settimana scorsa", "Era mercoledì 9 dicembre 2026: il dentista. Ti serve altro?")]
    [InlineData("gh", "quando sono andato dal dentista la scorsa settimana", "Era mercoledì 9 dicembre 2026: il dentista. Ti serve altro?")]
    [InlineData("ghi", "quando sono andato dal dentista ieri", "Era ieri: il dentista. Ti serve altro?")]
    [InlineData("abcdgh", "quando sono andato dal dentista negli ultimi tre mesi", "Negli ultimi 3 mesi l'ho trovato 2 volte: l'ultima mercoledì 9 dicembre 2026, prima giovedì 12 novembre 2026. Ti serve altro?")]
    public void MeseScorso_SettimanaScorsa_Ieri(string dati, string frase, string attesa)
    {
        Assert.Equal(attesa, Risposta(dati, frase, false));
        Assert.Equal(attesa, Risposta(dati, frase, true));
    }

    /// <summary>Anche le note ("ricordati che ho venduto la macchina") si guardano nel periodo.</summary>
    [Theory]
    [InlineData("quando ho venduto la macchina l'anno scorso")]
    [InlineData("quando ho venduto la macchina nel 2025")]
    [InlineData("quando ho venduto l'auto a maggio 2025")]
    public void LeNoteNelPeriodo(string frase)
    {
        Assert.StartsWith("Era sabato 10 maggio 2025: ", Risposta("abcdn", frase, false));
        Assert.StartsWith("Era sabato 10 maggio 2025: ", Risposta("abcdn", frase, true));
    }

    // ------------------------------------------------------------------ niente nel periodo
    [Theory]
    [InlineData("d", "quando sono andato dal dentista l'anno scorso", "L'anno scorso non trovo niente su questo. Forse non me l'avevi detto.")]
    [InlineData("d", "quando sono andato dal dentista nel 2025", "Nel 2025 non trovo niente su questo. Forse non me l'avevi detto.")]
    [InlineData("abcd", "quando sono andato dal dentista nel 2023", "Nel 2023 non trovo niente su questo. Forse non me l'avevi detto.")]
    [InlineData("abcd", "quando sono andato dal dentista a giugno", "A giugno non trovo niente su questo. Forse non me l'avevi detto.")]      // giugno 2026
    [InlineData("abcd", "quando sono andato dal dentista lo scorso giugno", "A giugno non trovo niente su questo. Forse non me l'avevi detto.")]
    [InlineData("abcd", "quando sono andato dal dentista il mese scorso", "Il mese scorso non trovo niente su questo. Forse non me l'avevi detto.")]
    [InlineData("abcde", "quando sono andato dal dentista ieri", "Ieri non trovo niente su questo. Forse non me l'avevi detto.")]
    [InlineData("n", "quando ho venduto la macchina quest'anno", "Quest'anno non trovo niente su questo. Forse non me l'avevi detto.")]
    [InlineData("", "quando sono andato dal dentista l'anno scorso", "L'anno scorso non trovo niente su questo. Forse non me l'avevi detto.")]
    public void NienteNelPeriodo_LoDiceColPeriodo(string dati, string frase, string attesa)
    {
        Assert.Equal(attesa, Risposta(dati, frase, false));
        Assert.Equal(attesa, Risposta(dati, frase, true));
    }

    /// <summary>L'appuntamento che deve ancora venire non e' una volta in cui "sono andato".</summary>
    [Fact]
    public void QuelloCheDeveAncoraVenire_NonConta()
    {
        Assert.Equal("Era martedì 10 marzo 2026: il dentista. Ti serve altro?", Risposta("de", "quando sono andato dal dentista quest'anno", false));
        Assert.Equal("L'ho trovato 4 volte: l'ultima martedì 10 marzo 2026, prima giovedì 26 giugno 2025, lunedì 3 febbraio 2025 e martedì 5 novembre 2024. Ti serve altro?",
            Risposta("abcde", "quante volte sono andato dal dentista", false));
    }

    // ------------------------------------------------------------------ la posta non si guarda mai
    public static IEnumerable<object[]> MaiLaPosta()
    {
        foreach (var frase in new[]
        {
            "quando sono andato dal dentista l'anno scorso", "quando sono andato dal dentista l anno scorso", "quando sono andato dal dentista",
            "quando sono andato dal dentista nel 2025", "quando sono andato dal dentista a giugno 2025", "quante volte sono andato dal dentista",
            "l'ultima volta che sono andato dal dentista", "quando ho visto il dentista", "quando ho pagato il dentista", "quando sono stato dal dentista",
        })
            foreach (var voce in new[] { false, true })
                yield return new object[] { frase, voce };
    }

    /// <summary>Nel calendario non c'e' niente e nella posta c'e' una mail con quelle parole: non la tira fuori, e la posta non la cerca.</summary>
    [Theory, MemberData(nameof(MaiLaPosta))]
    public void NienteNelCalendario_NonRispondeConUnaMail(string frase, bool voce)
    {
        using var s = Nuovo("z");
        if (voce) s.Dice(frase, true); else s.Scrive(frase);
        Assert.EndsWith("on trovo niente su questo. Forse non me l'avevi detto.", s.UltimaRisposta);
        Assert.DoesNotContain("mail", string.Join(" ", s.Detto));
        Assert.Empty(s.Posta.Cercate);
    }

    // ------------------------------------------------------------------ senza periodo resta com'era
    [Theory]
    [InlineData("quando sono andato dal dentista")]
    [InlineData("quando sono andato dal dentista?")]
    [InlineData("l'ultima volta che sono andato dal dentista")]
    [InlineData("quando sono stato dal dentista")]
    public void SenzaPeriodo_LUltimaVolta_ComePrima(string frase)
    {
        Assert.Equal("Era martedì 10 marzo 2026: il dentista. Ti serve altro?", Risposta("abcdef", frase, false));
        Assert.Equal("Era martedì 10 marzo 2026: il dentista. Ti serve altro?", Risposta("abcdef", frase, true));
    }

    [Theory]
    [InlineData(false), InlineData(true)]
    public void QuanteVolte_SenzaPeriodo_LeContaTutte(bool voce) =>
        Assert.Equal("L'ho trovato 4 volte: l'ultima martedì 10 marzo 2026, prima giovedì 26 giugno 2025, lunedì 3 febbraio 2025 e martedì 5 novembre 2024. Ti serve altro?",
            Risposta("abcdef", "quante volte sono andato dal dentista", voce));

    /// <summary>"la bolletta di novembre", "il bollo del 2025": il mese e l'anno fanno parte della cosa, non sono il periodo
    /// (la bolletta di novembre si paga a dicembre, il bollo del 2025 a gennaio del 2026).</summary>
    [Theory]
    [InlineData("o", "quando ho pagato la bolletta di novembre", "Era sabato 5 dicembre 2026: ")]
    [InlineData("p", "quando ho pagato il bollo del 2025", "Era giovedì 15 gennaio 2026: ")]
    public void MeseEAnnoAttaccatiAUnaCosa_NonSonoIlPeriodo(string dati, string frase, string inizio)
    {
        Assert.StartsWith(inizio, Risposta(dati, frase, false));
        Assert.StartsWith(inizio, Risposta(dati, frase, true));
    }

    // ------------------------------------------------------------------ il periodo, da solo
    [Theory]
    [InlineData("quando sono andato dal dentista l'anno scorso", "2025-01-01", "2026-01-01")]
    [InlineData("quando sono andato dal dentista l anno scorso", "2025-01-01", "2026-01-01")]
    [InlineData("quando sono andato dal dentista lo scorso anno", "2025-01-01", "2026-01-01")]
    [InlineData("quando sono andato dal dentista nell'anno scorso", "2025-01-01", "2026-01-01")]
    [InlineData("quando sono andato dal dentista l'anno passato", "2025-01-01", "2026-01-01")]
    [InlineData("quando sono andato dal dentista nel 2025", "2025-01-01", "2026-01-01")]
    [InlineData("quando sono andato dal dentista durante il 2025", "2025-01-01", "2026-01-01")]
    [InlineData("quando sono andato dal dentista nell'anno 2025", "2025-01-01", "2026-01-01")]
    [InlineData("quando sono andato dal dentista nel 1998", "1998-01-01", "1999-01-01")]
    [InlineData("quando sono andato dal dentista a giugno 2025", "2025-06-01", "2025-07-01")]
    [InlineData("quando sono andato dal dentista nel giugno del 2025", "2025-06-01", "2025-07-01")]
    [InlineData("quando sono andato dal dentista a giugno dell'anno scorso", "2025-06-01", "2025-07-01")]
    [InlineData("quando sono andato dal dentista a giugno nel 2025", "2025-06-01", "2025-07-01")]
    [InlineData("quando sono andato dal dentista nel 2025 a giugno", "2025-06-01", "2025-07-01")]
    [InlineData("quando sono andato dal dentista giugno 2025", "2025-06-01", "2025-07-01")]
    [InlineData("quando sono andato dal dentista a giugno", "2026-06-01", "2026-07-01")]
    [InlineData("quando sono andato dal dentista in giugno", "2026-06-01", "2026-07-01")]
    [InlineData("quando sono andato dal dentista ad agosto", "2026-08-01", "2026-09-01")]
    [InlineData("quando sono andato dal dentista lo scorso giugno", "2026-06-01", "2026-07-01")]
    [InlineData("quando sono andato dal dentista giugno scorso", "2026-06-01", "2026-07-01")]
    [InlineData("quando sono andato dal dentista a dicembre scorso", "2025-12-01", "2026-01-01")]
    [InlineData("quando sono andato dal dentista quest'anno", "2026-01-01", "2026-12-16")]
    [InlineData("quando sono andato dal dentista quest anno", "2026-01-01", "2026-12-16")]
    [InlineData("quando sono andato dal dentista questo mese", "2026-12-01", "2026-12-16")]
    [InlineData("quando sono andato dal dentista il mese scorso", "2026-11-01", "2026-12-01")]
    [InlineData("quando sono andato dal dentista lo scorso mese", "2026-11-01", "2026-12-01")]
    [InlineData("quando sono andato dal dentista la settimana scorsa", "2026-12-07", "2026-12-14")]
    [InlineData("quando sono andato dal dentista la scorsa settimana", "2026-12-07", "2026-12-14")]
    [InlineData("quando sono andato dal dentista ieri", "2026-12-14", "2026-12-15")]
    [InlineData("quando sono andato dal dentista l'altro ieri", "2026-12-13", "2026-12-14")]
    [InlineData("quando sono andato dal dentista l'estate scorsa", "2026-06-01", "2026-09-01")]
    [InlineData("quando sono andato dal dentista la scorsa estate", "2026-06-01", "2026-09-01")]
    [InlineData("quando sono andato dal dentista tra gennaio e marzo", "2026-01-01", "2026-04-01")]
    [InlineData("quando sono andato dal dentista dal 2020 al 2022", "2020-01-01", "2023-01-01")]
    [InlineData("quando sono andato dal dentista nell'ultimo anno", "2025-12-15", "2026-12-16")]
    public void IlPeriodoDetto(string frase, string da, string a)
    {
        var (p, cosa) = Cervello.PeriodoDellaDomanda(frase, Ora);
        Assert.NotNull(p);
        Assert.Equal(DateTime.Parse(da), p!.Da);
        Assert.Equal(DateTime.Parse(a), p.A);
        // il periodo non resta tra le parole da trovare: resta solo la cosa
        Assert.Equal(new[] { "dentist" }, Memoria.Concetti(cosa).ToArray());
    }

    [Theory]
    [InlineData("quando sono andato dal dentista")]
    [InlineData("l'ultima volta che sono andato dal dentista")]
    [InlineData("quando ho pagato la bolletta di novembre")]
    [InlineData("quando ho pagato la bolletta di novembre 2025")]
    [InlineData("quando ho pagato il bollo del 2025")]
    [InlineData("quando ho comprato il regalo di natale")]
    [InlineData("quando ho fatto l'albero di natale")]
    [InlineData("quando ho visto il dottor Maggio")]
    [InlineData("quando ho sentito Marzo")]
    [InlineData("cosa ho fatto ieri")]                       // tolto il periodo non resta niente da cercare: come prima
    [InlineData("cosa ho fatto l'anno scorso")]
    [InlineData("quando ho pagato le ultime rate")]
    public void SenzaUnPeriodoChiaro_LaDomandaRestaComEra(string frase)
    {
        var (p, cosa) = Cervello.PeriodoDellaDomanda(frase, Ora);
        Assert.Null(p);
        Assert.Equal(frase, cosa);
    }
}
