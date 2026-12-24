using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

public class RevPapaParolaNuovaTests
{
    [Fact]
    public void Restringi_CeDentroLaParolaEnel()
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        s.Dice("Ehi Ghiotto cerca le mail di paypal", wake: true);
        Assert.Contains("e vuoi che restringa il campo", s.UltimaRisposta);
        s.Passano(3);
        s.Dice("c'è dentro la parola enel", wake: false);
        Assert.True(s.Posta.Cercate.Contains("paypal enel"), "cercate: " + string.Join(" | ", s.Posta.Cercate) + "\n" + s + "\n" + string.Join("\n", s.Log.TakeLast(6)));
    }
}