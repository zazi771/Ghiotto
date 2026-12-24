using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

public class RevEcoC_RestringiTests
{
    static string Tutto(Simulatore s) => "\n" + s + "\n--- log\n" + string.Join("\n", s.Log.TakeLast(10));

    [Theory]
    [InlineData("indi cativa", 0)]
    [InlineData("indi cativa", 1)]
    [InlineData("indi cativa", 3)]
    [InlineData("o data", 1)]
    [InlineData("desti natario", 1)]
    [InlineData("ho rovat", 1)]
    [InlineData("dimmi mit tente", 1)]
    [InlineData("che rest ringa il", 0)]
    public void EcoSpezzataDopoRestringi_NonDeveCercare(string eco, int dopo)
    {
        var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        using (s)
        {
            s.Dice("Ehi Ghiotto cerca le mail di paypal", wake: true);
            Assert.Contains("e vuoi che restringa il campo", s.UltimaRisposta);
            int cercate = s.Posta.Cercate.Count;
            s.Passano(dopo);
            s.Eco(eco);
            Assert.True(s.Posta.Cercate.Count == cercate, "cercate: " + string.Join(" | ", s.Posta.Cercate) + Tutto(s));
        }
    }
}