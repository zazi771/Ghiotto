using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

public class RecentiTests
{
    static readonly DateTime Ora = new(2026, 12, 17, 10, 0, 0);
    static readonly CosaRecente[] Cose =
    {
        new("VLC media player", "vlc.exe", Ora.AddHours(-2), "vlc"),
        new("Visita cardiologo.pdf", "a.lnk", Ora.AddDays(-3)),
        new("Google Chrome", "chrome.exe", Ora.AddHours(-1), "chrome"),
        new("Città vecchia.jpg", "c.lnk", Ora.AddDays(-1)),
        new("Blocco note", "notepad.exe", Ora.AddDays(-2), "notepad"),
    };

    [Theory]
    [InlineData("v", "VLC media player")]
    [InlineData("V", "VLC media player")]
    [InlineData("vl", "VLC media player")]
    [InlineData("vlc", "VLC media player")]
    [InlineData("vlc m", "VLC media player")]
    [InlineData("vi", "Visita cardiologo.pdf")]
    [InlineData("g", "Google Chrome")]
    [InlineData("chr", "Google Chrome")]      // parola dentro il nome / nome del programma
    [InlineData("citta", "Città vecchia.jpg")] // senza accento
    [InlineData("note", "Blocco note")]
    [InlineData("notep", "Blocco note")]
    public void Propone(string scritto, string atteso) => Assert.Equal(atteso, Recenti.Suggerisci(Cose, scritto)?.Nome);

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("vo")]
    [InlineData("vlcx")]
    [InlineData("z")]
    [InlineData("lc")]      // non a meta' parola
    [InlineData(".")]
    public void NonPropone(string scritto) => Assert.Null(Recenti.Suggerisci(Cose, scritto));

    [Fact]
    public void IlNomeCheCominciaCosiVincePrimaDellaParolaInMezzo()
    {
        var cose = new[] { new CosaRecente("Foto mare.jpg", "a", Ora), new CosaRecente("Mare.docx", "b", Ora.AddDays(-5)) };
        Assert.Equal("Mare.docx", Recenti.Suggerisci(cose, "ma")!.Nome);
    }

    [Fact]
    public void TraDueUgualiVinceIlPiuRecente()
    {
        var cose = new[] { new CosaRecente("Word", "a", Ora.AddDays(-5)), new CosaRecente("WordPad", "b", Ora) };
        Assert.Equal("WordPad", Recenti.Suggerisci(cose, "wo")!.Nome);
    }

    [Fact]
    public void Rot13_VaEViene() { Assert.Equal("vlc.exe", Recenti.Rot13("iyp.rkr")); Assert.Equal("C:\\Prog 1", Recenti.Rot13(Recenti.Rot13("C:\\Prog 1"))); }

    [Fact]
    public void QuandoUsato_LeggeLaData()
    {
        var d = new byte[72];
        BitConverter.GetBytes(new DateTime(2026, 12, 16, 9, 0, 0, DateTimeKind.Utc).ToFileTimeUtc()).CopyTo(d, 60);
        Assert.Equal(new DateTime(2026, 12, 16, 9, 0, 0, DateTimeKind.Utc), Recenti.QuandoUsato(d)!.Value.ToUniversalTime());
        Assert.Null(Recenti.QuandoUsato(new byte[72]));
        Assert.Null(Recenti.QuandoUsato(new byte[10]));
        Assert.Null(Recenti.QuandoUsato(null));
    }

    [Fact]
    public void Pulisci_UnaVocePerNome_ENienteVecchi()
    {
        var l = Recenti.Pulisci(new[] { new CosaRecente("VLC", "a", Ora.AddDays(-1)), new CosaRecente("vlc", "b", Ora), new CosaRecente("Vecchio", "c", Ora.AddDays(-90)) }, Ora);
        Assert.Single(l); Assert.Equal("b", l[0].Apri);
    }

    [Fact]
    public void Elenco_AlMassimoCinque_PrimaIlNomeCheCominciaCosi_PoiIPiuRecenti()
    {
        var cose = Enumerable.Range(0, 8).Select(i => new CosaRecente("Verbale " + i, "v" + i, Ora.AddDays(-i))).Append(new CosaRecente("Foto vacanze", "f", Ora.AddMinutes(5))).ToList();
        var l = Recenti.SuggerisciTante(cose, "v");
        Assert.Equal(new[] { "Verbale 0", "Verbale 1", "Verbale 2", "Verbale 3", "Verbale 4" }, l.Select(c => c.Nome));
        Assert.Equal(new[] { "Foto vacanze" }, Recenti.SuggerisciTante(cose, "va").Select(c => c.Nome));
        Assert.Empty(Recenti.SuggerisciTante(cose, "vo"));
        Assert.Empty(Recenti.SuggerisciTante(cose, ""));
    }
}
