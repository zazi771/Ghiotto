using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

public class RevEcoA_NonHoCapitoTests
{
    static string Tutto(Simulatore s) => "\n" + s + "\n--- log\n" + string.Join("\n", s.Log.TakeLast(10));

    [Theory]
    [InlineData("ho capito melo ripeti", 0)]
    [InlineData("ho capito melo ripeti", 1)]
    [InlineData("ho capito melo ripeti", 3)]
    [InlineData("capito me lo lipete", 0)]
    [InlineData("capito me lo lipete", 1)]
    [InlineData("capito me lo lipete", 6)]
    public void EcoDiNonHoCapito_NonDeveMandarloADormire(string eco, int dopo)
    {
        var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        using (s)
        {
            s.Dice("Ehi Ghiotto ricordami domani alle 10 il dentista", wake: true);
            Assert.Equal("Scusa, non ho capito. Me lo ripeti?", s.UltimaRisposta);
            s.Passano(dopo);
            s.Eco(eco);
            Assert.True(!s.Dorme && !s.Nascosto && s.UltimaRisposta != "Va bene, a dopo!", Tutto(s));
        }
    }
}