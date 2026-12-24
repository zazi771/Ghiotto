namespace Ghiotto.Core.Tests;

/// <summary>I mesi scritti male ("agotsto", "agost", "mrazo", "setembre") sono capiti come il mese giusto, per tutti e dodici.
/// (Senza, il mese non veniva capito e il giorno finiva nel mese corrente: "dentista 25 agost" segnava dicembre.)
/// I nomi di persona e le parole vere che somigliano a un mese ("Mario", "Gennaro", "aprire", "mail di Maggi") restano.</summary>
public class MesiScrittiMaleTests
{
    static readonly string[] Mesi = { "gennaio", "febbraio", "marzo", "aprile", "maggio", "giugno", "luglio", "agosto", "settembre", "ottobre", "novembre", "dicembre" };
    static readonly DateTime Adesso = new(2026, 12, 23, 20, 30, 0);

    /// <summary>Gli errori di battitura di una parola: due lettere scambiate, una in meno, una doppia in piu', una "t" in piu'.</summary>
    static IEnumerable<string> Storpiature(string w)
    {
        var viste = new HashSet<string> { w };
        for (int i = 0; i + 1 < w.Length; i++) if (w[i] != w[i + 1]) { var t = w[..i] + w[i + 1] + w[i] + w[(i + 2)..]; if (viste.Add(t)) yield return t; }
        for (int i = 0; i < w.Length; i++) { var t = w[..i] + w[(i + 1)..]; if (viste.Add(t)) yield return t; }
        for (int i = 0; i < w.Length; i++) { var t = w[..i] + w[i] + w[i..]; if (viste.Add(t)) yield return t; }
        for (int i = 1; i < w.Length; i++) { var t = w[..i] + "t" + w[i..]; if (viste.Add(t)) yield return t; }
    }

    /// <summary>Una parola che esiste davvero (o un nome) non e' un errore: "maggi" dopo "di" e' un cognome, "giungo" un verbo.</summary>
    static bool ParolaVera(string w) => w != "april" && Parole.Comune(w);

    public static IEnumerable<object[]> TuttiIMesi() => Mesi.Select(m => new object[] { m });

    [Theory]
    [MemberData(nameof(TuttiIMesi))]
    public void DopoIlNumeroDelGiorno_OgniErroreTornaIlMese(string mese)
    {
        int provate = 0;
        foreach (var storta in Storpiature(mese))
        {
            if (ParolaVera(storta)) continue;
            provate++;
            Assert.Equal($"dentista 25 {mese} alle 10", Correzioni.Applica($"dentista 25 {storta} alle 10"));
            Assert.Equal($"il 5 di {mese} notaio", Correzioni.Applica($"il 5 di {storta} notaio"));
            // anche con la maiuscola, e prima dell'anno
            Assert.Equal($"Dentista 25 {mese} alle 10", Correzioni.Applica($"Dentista 25 {char.ToUpper(storta[0]) + storta[1..]} alle 10"));
            Assert.Equal($"visita {mese} 2027", Correzioni.Applica($"visita {storta} 2027"));
        }
        Assert.True(provate >= 15, $"{mese}: provate solo {provate} storpiature");
    }

    [Theory]
    [MemberData(nameof(TuttiIMesi))]
    public void DopoLaPreposizioneEDaSolo_OgniErroreTornaIlMese(string mese)
    {
        // (dopo "a", "di" restano com'erano i cognomi e i posti che somigliano a un mese: "mail di Maggi", "a Marzi")
        var cognomi = new[] { "maggi", "marzi", "gennari", "agosti", "agosta", "aprili", "lugli", "mazzo", "manzo", "giungo", "grugno", "aosta", "ottone", "marso", "magio" };
        int provate = 0;
        foreach (var storta in Storpiature(mese))
        {
            if (ParolaVera(storta) || storta.Length < 5 || cognomi.Contains(storta)) continue;
            provate++;
            Assert.Equal($"che impegni ho a {mese}", Correzioni.Applica($"che impegni ho a {storta}"));
            Assert.Equal($"gli appuntamenti di {mese}", Correzioni.Applica($"gli appuntamenti di {storta}"));
            Assert.Equal(mese, Correzioni.Applica(storta));
        }
        Assert.True(provate >= 10, $"{mese}: provate solo {provate} storpiature");
    }

    [Theory]
    [InlineData("il 25 mario compie gli anni")]
    [InlineData("il 25 Marco viene a cena")]
    [InlineData("ricordami di telefonare a mario domani alle 10")]
    [InlineData("mail di gennaro")]
    [InlineData("il 19 gennaro fa gli anni")]
    [InlineData("mail di maggi")]
    [InlineData("mail di Agosti")]
    [InlineData("scrivi a Marzi")]
    [InlineData("domani alle 5 aprire il cancello")]
    [InlineData("cena con marco il 5 alle 20")]
    [InlineData("viaggio 2027")]
    [InlineData("ho comprato un mazzo di fiori")]
    [InlineData("alle 7 genio della lampada")]
    public void NomiEParoleVere_RestanoComeSono(string frase) => Assert.Equal(frase, Correzioni.Applica(frase));

    [Theory]
    [InlineData("dentista 25 agotsto alle 10", "25 agosto 2027 alle 10")]
    [InlineData("dentista 25 agost alle 10", "25 agosto 2027 alle 10")]
    [InlineData("dentista 25 agsto alle 10", "25 agosto 2027 alle 10")]
    [InlineData("dentista 25 mrazo alle 10", "25 marzo 2027 alle 10")]
    [InlineData("il 20 maggi dentista alle 9", "20 maggio 2027 alle 9")]
    [InlineData("dentista 5 giungo alle 9", "5 giugno 2027 alle 9")]
    [InlineData("dentista 25 genaio alle 10", "25 gennaio 2027 alle 10")]
    [InlineData("dentista 25 febraio alle 10", "25 febbraio 2027 alle 10")]
    [InlineData("dentista 25 aprlie alle 10", "25 aprile 2027 alle 10")]
    [InlineData("dentista 25 lulio alle 10", "25 luglio 2027 alle 10")]
    [InlineData("dentista 25 setembre alle 10", "25 settembre 2027 alle 10")]
    [InlineData("dentista 25 otobre alle 10", "25 ottobre 2027 alle 10")]
    [InlineData("dentista 25 novmbre alle 10", "25 novembre 2027 alle 10")]
    [InlineData("dentista 28 dicmbre alle 10", "28 dicembre alle 10")]
    public void SegnareConIlMeseScrittoMale_SegnaQuelMese_NonIlMeseCorrente(string frase, string attesa)
    {
        using var s = new Simulatore(Adesso);
        s.Scrive(frase);
        Assert.Contains(attesa, s.UltimaRisposta);
        Assert.EndsWith("giusto?", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("che impegni ho ad agost", "Ad agosto 2027")]
    [InlineData("che impegni ho a marzp", "A marzo 2027")]
    [InlineData("che impegni ho a setembre", "A settembre 2027")]
    [InlineData("che impegni ho ad otobre", "Ad ottobre 2027")]
    [InlineData("che impegni ho ad aprle", "Ad aprile 2027")]
    public void GliImpegniDiUnMeseScrittoMale(string frase, string inizio)
    {
        using var s = new Simulatore(Adesso);
        s.Scrive(frase);
        Assert.StartsWith(inizio, s.UltimaRisposta);
    }

    /// <summary>Alla domanda "Quando devi andare dal dentista?" il mese da solo non sono "gli impegni di agosto": manca il giorno.</summary>
    [Theory]
    [InlineData("segna dentista", "agosto")]
    [InlineData("segna dentista", "ad agotsto")]
    [InlineData("segna dentista", "agost")]
    public void AllaDomandaQuando_IlMeseDaSolo_ChiedeIlGiorno(string prima, string mese)
    {
        using var s = new Simulatore(Adesso);
        s.Scrive(prima);
        Assert.Equal("Quando devi andare dal dentista?", s.UltimaRisposta);
        s.Scrive(mese);
        Assert.Equal("Che giorno di agosto?", s.UltimaRisposta);
        s.Scrive("il 20");
        s.Scrive("alle 10");
        Assert.Equal("Venerdì 20 agosto 2027 alle 10 devi andare dal dentista: giusto?", s.UltimaRisposta);
    }

    [Fact]
    public void AggiungiAppuntamento_PoiLaCosa_PoiIlMeseDaSolo_ChiedeIlGiorno()
    {
        using var s = new Simulatore(Adesso);
        s.Scrive("aggiungi appuntamento").Scrive("dentista").Scrive("agost");
        Assert.Equal("Che giorno di agosto?", s.UltimaRisposta);
    }

    [Fact]
    public void LeMailDiUnMeseScrittoMale()
    {
        using var s = new Simulatore(Adesso);
        for (int i = 0; i < 60; i++) s.Posta.Aggiungi(Adesso.AddDays(-i * 9), "Enel", "bolletta numero " + i);
        s.Scrive("email agost 2025");
        Assert.StartsWith("Ho trovato 3 email ad agosto 2025", s.UltimaRisposta);
    }
}
