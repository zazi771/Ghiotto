using Xunit;
namespace Ghiotto.Core.Tests;

public class ParoleTests
{
    [Theory]
    [InlineData("dentsta", "dentista")]
    [InlineData("oculsta", "oculista")]
    [InlineData("comercialista", "commercialista")]
    [InlineData("parruchiere", "parrucchiere")]
    [InlineData("farmcia", "farmacia")]
    [InlineData("boletta", "bolletta")]
    [InlineData("cardiolgo", "cardiologo")]
    [InlineData("fisoterapia", "fisioterapia")]
    [InlineData("vetrinario", "veterinario")]
    [InlineData("notiao", "notaio")]
    [InlineData("vacino", "vaccino")]
    [InlineData("genaio", "gennaio")]
    [InlineData("risoto", "risotto")]
    [InlineData("mamografia", "mammografia")]
    [InlineData("penzione", "pensione")]
    public void ParolaSbagliata_ProponeQuellaGiusta(string scritta, string giusta) => Assert.Equal(giusta, Parole.Suggerisci(scritta));

    [Theory]
    [InlineData("dentista")] [InlineData("chiamare")] [InlineData("pagare")] [InlineData("bolletta")] [InlineData("otorino")]
    [InlineData("luca")] [InlineData("visita")] [InlineData("oculistica")] [InlineData("cena")] [InlineData("xyzqwk")] [InlineData("tac")]
    [InlineData("vieste")] [InlineData("manfredonia")] [InlineData("regalavo")] [InlineData("dosaggi")] [InlineData("campeggi")] [InlineData("commercialista")] [InlineData("frantoio")] [InlineData("patronato")] [InlineData("nipoti")] [InlineData("revisione")]
    public void ParolaGiustaOSconosciuta_NonProponeNiente(string parola) => Assert.Null(Parole.Suggerisci(parola));

    [Fact]
    public void Scritto_NomeSbagliato_ChiedeEConSiCorregge()
    {
        using var s = new Simulatore();
        s.Scrive("metti dentsta venerdi alle 16");
        Assert.Equal("Intendevi forse \"dentista\"?", s.UltimaRisposta);
        s.Scrive("si");
        Assert.Contains("dentista", s.UltimaRisposta);
        Assert.DoesNotContain("dentsta", s.UltimaRisposta);
        Assert.Contains("alle 16", s.UltimaRisposta);
    }

    [Fact]
    public void Scritto_NomeSbagliato_ConNoRestaComeScritto()
    {
        using var s = new Simulatore();
        s.Scrive("segna oculsta lunedi alle 9");
        Assert.StartsWith("Intendevi forse", s.UltimaRisposta);
        s.Scrive("no");
        Assert.Contains("oculsta", s.UltimaRisposta);
        Assert.Contains("alle 9", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("metti dentista venerdi alle 16")]
    [InlineData("ricordami di chiamare Luca domani alle 9")]
    [InlineData("segna visita oculistica lunedi alle 9")]
    [InlineData("aggiungi cena con Tonino sabato alle 20")]
    public void Scritto_NomeGiusto_NonChiedeNiente(string frase)
    {
        using var s = new Simulatore();
        s.Scrive(frase);
        Assert.DoesNotContain("Intendevi", s.UltimaRisposta);
    }

    [Fact]
    public void AVoce_NonChiedeMai()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, metti dentsta venerdi alle 16", wake: true);
        Assert.DoesNotContain("Intendevi", s.UltimaRisposta);
    }
}
