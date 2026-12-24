using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

public class RevPapaSiLeUltimeTests
{
    [Fact]
    public void CheMailCerchi_SiLeUltime()
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        s.Dice("Ehi Ghiotto cerca una mail", wake: true);
        Assert.StartsWith("Che mail cerchi?", s.UltimaRisposta);
        s.Passano(2);
        s.Dice("sì le ultime", wake: false);
        Assert.True(s.UltimaRisposta.StartsWith("Ho trovato 3 email"), "cercate: " + string.Join(" | ", s.Posta.Cercate) + "\n" + s + "\n" + string.Join("\n", s.Log.TakeLast(6)));
    }
}