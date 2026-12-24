using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

public class RevEcoG_ACheOraTests
{
    static string Tutto(Simulatore s) => "\n" + s + "\n--- log\n" + string.Join("\n", s.Log.TakeLast(10));

    [Theory]
    [InlineData("ora è il", 0)]
    [InlineData("ora è", 1)]
    [InlineData("ora è ilbollo auto", 3)]
    public void EcoDiACheOra_NonDeveDireLOra(string eco, int dopo)
    {
        var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        using (s)
        {
            s.Dice("Ehi Ghiotto, fissa appuntamento domani bollo auto", wake: true);
            Assert.Equal("A che ora è il bollo auto?", s.UltimaRisposta);
            s.Passano(dopo);
            s.Eco(eco);
            Assert.True(!s.UltimaRisposta.StartsWith("Sono le"), Tutto(s));
        }
    }
}