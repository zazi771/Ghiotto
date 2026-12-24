using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

public class RevEcoE_CheCeDentroTests
{
    static string Tutto(Simulatore s) => "\n" + s + "\n--- log\n" + string.Join("\n", s.Log.TakeLast(10));

    [Theory]
    [InlineData("data indicatifa", 0)]
    [InlineData("data indicatifa", 1)]
    [InlineData("data indicatifa", 3)]
    [InlineData("o data", 0)]
    [InlineData("o data", 1)]
    public void EcoDiCheCeDentro_NonDeveProporreGliImpegni(string eco, int dopo)
    {
        var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        using (s)
        {
            s.Dice("Ehi Ghiotto cerca le mail di paypal", wake: true);
            int detto = s.Detto.Count;
            s.Passano(dopo);
            s.Eco(eco);
            Assert.True(s.Detto.Count == detto || !s.UltimaRisposta.Contains("impegni"), Tutto(s));
        }
    }
}