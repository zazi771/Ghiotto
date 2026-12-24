using Xunit;
namespace Ghiotto.Core.Tests;

public class AppuntiTests
{
    [Theory]
    [InlineData("Tr0ub4dor&3")]
    [InlineData("Mario1958!")]
    [InlineData("xK9#mPq2$vL7")]
    [InlineData("Ciao2024")]
    [InlineData("giuseppe1950roma")]
    [InlineData("P@ssw0rd")]
    public void SembraPassword_NonSiRicorda(string t) => Assert.True(AppuntiRegole.SembraPassword(t));

    [Theory]
    [InlineData("Buongiorno")]
    [InlineData("appuntamento")]
    [InlineData("Ci vediamo domani alle 5")]
    [InlineData("https://www.inps.it/Pagina?id=A1b2")]
    [InlineData("mario.rossi@gmail.com")]
    [InlineData(@"C:\Users\Mario\Documents\Bolletta2026.pdf")]
    [InlineData("0805551234")]
    [InlineData("1.250,50")]
    [InlineData("17/12/2026")]
    [InlineData("RSSMRA50A01A662X")]
    [InlineData("IT60X0542811101000000123456")]
    [InlineData("bolletta_luce.pdf")]
    [InlineData("casa")]
    [InlineData("")]
    public void TestoNormale_SiRicorda(string t) => Assert.False(AppuntiRegole.SembraPassword(t));

    [Fact]
    public void Anteprima_TagliaIlTestoLungo()
    {
        Assert.Equal("ciao", AppuntiRegole.Anteprima("  ciao  "));
        Assert.EndsWith("…", AppuntiRegole.Anteprima(new string('a', 500)));
        Assert.Equal("5 minuti fa", AppuntiRegole.QuantoFa(new(2026, 12, 17, 10, 0, 0), new(2026, 12, 17, 10, 5, 30)));
    }
}
