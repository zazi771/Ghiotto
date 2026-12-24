namespace Ghiotto.Core.Tests;

/// <summary>Dopo "Ti serve altro?" quello che il riconoscimento "inventa" sul rumore non deve farlo addormentare ne'
/// nascondere, e nemmeno tenerlo sveglio piu' a lungo: resta in piedi ad ascoltare per i suoi 30 secondi, poi lo dice e torna a
/// dormire (ASCOLTO-30, deciso dall'utente il 23 dicembre; prima restava sveglio e visibile finche' il papa' non diceva che
/// aveva finito).</summary>
public class StressRumoriTests
{
    // cose che i riconoscitori scrivono sul rumore (colpi, tosse, TV, fruscio)
    public static IEnumerable<object[]> Inventate() => new[]
    {
        "eh", "Eh.", "mh", "Mh.", "mmh", "hm", "ah", "Ah.", "oh", "uh", "uhm", "ehm", ".", "...", "?", "!", "-",
        "Grazie a tutti.", "Grazie per la visione.", "Sottotitoli a cura di QTSS", "Sottotitoli creati dalla comunità Amara.org",
        "Thank you.", "Thanks for watching!", "you", "Bye.", "Amen.", "Musica", "[Musica]", "(applausi)", "Applausi",
        "Ciao a tutti.", "Iscriviti al canale", "E.", "A.", "O.", "I.", "Ma.", "Be'.", "Beh.", "Boh.", "Mah.",
        "pff", "tss", "shh", "Ehi.", "Oi.", "Uffa.", "Ahia.", "Oddio.", "Mamma mia.", "Ecco.", "Allora.", "Dunque.",
        "e poi", "il", "la", "che", "di", "un", "una cosa", "sì sì sì sì sì sì", "no no no no no no no no",
    }.Select(f => new object[] { f });

    static Simulatore DopoServeAltro()
    {
        var s = new Simulatore();
        s.Dice("Ehi Ghiotto, che ore sono?", wake: true);
        Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
        s.Passano(3);
        return s;
    }

    /// <summary>La frase che diceva prima di tornare a dormire: tolta dall'utente il 23 dicembre. Qui solo per controllare che non la dica piu'.</summary>
    const string Torno = "Immagino tu non abbia più bisogno di me al momento, torno a dormire. Se ti servo chiamami.";

    /// <summary>Il rumore non lo manda a dormire: resta in piedi fino ai 30 secondi dalla sua ultima frase (il rumore non li fa
    /// ripartire), poi si addormenta e sparisce (senza dire niente). E non lo fa parlare: al massimo "Dimmi!" quando sembra che il papa'
    /// stia per chiedere qualcosa ("Allora.", "Dunque." in risposta a "Ti serve altro?", com'era gia'), e allora i 30 secondi
    /// si contano da li'.</summary>
    [Theory]
    [MemberData(nameof(Inventate))]
    public void RumoreInventato_NonLoFaDormire_ENonAllungaITrentaSecondi(string sentito)
    {
        using var s = DopoServeAltro();                         // (sono passati 3 secondi dal "Ti serve altro?")
        var prima = s.Detto.Count;
        s.Dice(sentito, wake: false);
        bool dimmi = s.Detto.Count == prima + 1 && s.UltimaRisposta == "Dimmi!";
        Assert.True(s.Detto.Count == prima || dimmi, $"'{sentito}' l'ha fatto parlare: " + s.UltimaRisposta);
        Assert.True(dimmi == sentito is "Allora." or "Dunque.", $"'{sentito}': " + (dimmi ? "ha risposto Dimmi!" : "non ha risposto Dimmi!"));
        Assert.False(s.Dorme, $"'{sentito}' l'ha fatto dormire");
        int detto = s.Detto.Count;
        s.Passano(dimmi ? 29 : 26);                             // 29 secondi dalla sua ultima frase
        Assert.False(s.Dorme, $"'{sentito}' l'ha fatto dormire prima dei 30 secondi: " + string.Join(" / ", s.Detto.Skip(prima)));
        Assert.False(s.Nascosto, $"'{sentito}' l'ha fatto nascondere");
        Assert.True(s.Detto.Count == detto, $"dopo '{sentito}' ha parlato: " + s.UltimaRisposta);
        s.Passano(1);                                           // 30 secondi: il rumore non li ha fatti ripartire
        Assert.True(s.Detto.Count == detto && s.Dorme && s.Nascosto, $"dopo '{sentito}' a 30 secondi non e' tornato a dormire (o ha parlato):\n" + s);
    }

    /// <summary>Nessuno parla: a 30 secondi torna a dormire senza dire niente, e poi resta li' nascosto (prima restava sveglio e
    /// visibile per sempre, poi lo diceva: l'ha cambiato l'utente tutte e due le volte).</summary>
    [Fact]
    public void SilenzioLungo_ATrentaSecondiTornaADormireInSilenzio()
    {
        using var s = DopoServeAltro();
        s.Silenzio();
        s.Passano(26);
        Assert.False(s.Dorme);
        Assert.False(s.Nascosto);
        int detto = s.Detto.Count;
        s.Passano(1);
        Assert.True(s.Detto.Count == detto && !s.Detto.Contains(Torno) && s.Dorme && s.Nascosto, s.ToString());
        s.Passano(1800);
        Assert.True(s.Detto.Count == detto && s.Dorme && s.Nascosto, s.ToString());
    }

    [Theory]
    [InlineData("no")] [InlineData("no grazie")] [InlineData("basta così")] [InlineData("va bene grazie")] [InlineData("niente")]
    public void RispostaVera_VaADormire(string f)
    {
        using var s = DopoServeAltro();
        s.Dice(f, wake: false);
        Assert.True(s.Dorme);
    }
}
