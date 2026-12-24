using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

public class RevEcoI_CheMailCerchiTests
{
    static string Tutto(Simulatore s) => "\n" + s + "\n--- log\n" + string.Join("\n", s.Log.TakeLast(10));

    [Theory]
    [InlineData("le ultime", 0)]
    [InlineData("ultime", 1)]
    [InlineData("che nail cerchi", 1)]
    [InlineData("di gosa parla", 1)]
    [InlineData("chi l'ha man data", 0)]
    [InlineData("barl oppure dimmi", 1)]
    public void EcoDiCheMailCerchi_NonDeveCercare(string eco, int dopo)
    {
        var s = new Simulatore();
        var pc = new ComputerFinto();
        s.Cervello.Computer = pc;
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        using (s)
        {
            s.Dice("Ehi Ghiotto cerca una mail", wake: true);
            Assert.StartsWith("Che mail cerchi?", s.UltimaRisposta);
            int cercate = s.Posta.Cercate.Count, chiesti = pc.Chiesti.Count;
            s.Passano(dopo);
            s.Eco(eco);
            Assert.True(s.Posta.Cercate.Count == cercate && pc.Chiesti.Count == chiesti,
                "mail cercate: " + string.Join(" | ", s.Posta.Cercate) + "; file cercati: " + string.Join(" | ", pc.Chiesti) + Tutto(s));
        }
    }
}