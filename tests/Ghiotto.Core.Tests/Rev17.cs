using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

public class RevEcoF_QuandoTests
{
    static string Tutto(Simulatore s) => "\n" + s + "\n--- log\n" + string.Join("\n", s.Log.TakeLast(10));

    [Theory]
    [InlineData("quando devi andare", 0)]
    [InlineData("quando devi andare", 1)]
    [InlineData("quando devi andare", 3)]
    [InlineData("quando", 1)]
    [InlineData("quando deviandare dal medico", 1)]
    [InlineData("quando cevi andare dal medico", 1)]
    public void EcoDiQuando_NonDeveCercareNellaPosta(string eco, int dopo)
    {
        var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        using (s)
        {
            s.Dice("Ehi Ghiotto, fissa appuntamento dal medico", wake: true);
            Assert.Equal("Quando devi andare dal medico?", s.UltimaRisposta);
            int cercate = s.Posta.Cercate.Count;
            s.Passano(dopo);
            s.Eco(eco);
            Assert.True(s.Posta.Cercate.Count == cercate, "cercate: " + string.Join(" | ", s.Posta.Cercate) + Tutto(s));
        }
    }
}