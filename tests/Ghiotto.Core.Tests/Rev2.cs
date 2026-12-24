using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

public class RevPapaSiRestringiTests
{
    static string Tutto(Simulatore s) => "\n" + s + "\n--- log\n" + string.Join("\n", s.Log.TakeLast(8));

    [Theory]
    [InlineData("sì restringi", "Dimmi pure")]
    [InlineData("sì restringi a dicembre", "Di che anno?")]
    public void Restringi_SiRestringi(string risposta, string attesa)
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        s.Dice("Ehi Ghiotto cerca le mail di paypal", wake: true);
        Assert.Contains("e vuoi che restringa il campo", s.UltimaRisposta);
        s.Passano(2);
        s.Dice(risposta, wake: false);
        Assert.True(s.UltimaRisposta.StartsWith(attesa), Tutto(s));
    }
}