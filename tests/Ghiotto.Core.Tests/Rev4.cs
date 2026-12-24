using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

public class RevPapaLeUltimeTests
{
    [Theory]
    [InlineData("le ultime mail", 2)]
    [InlineData("le ultime mail", 6)]
    public void CheMailCerchi_LeUltimeMail(string risposta, double dopo)
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        s.Dice("Ehi Ghiotto cerca una mail", wake: true);
        Assert.StartsWith("Che mail cerchi?", s.UltimaRisposta);
        s.Passano(dopo);
        s.Dice(risposta, wake: false);
        Assert.True(s.UltimaRisposta.StartsWith("Ho trovato 3 email"), "\n" + s + "\n" + string.Join("\n", s.Log.TakeLast(6)));
    }
}