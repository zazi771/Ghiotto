using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

public class RevEcoB_OkDomaniTests
{
    static string Tutto(Simulatore s) => "\n" + s + "\n--- log\n" + string.Join("\n", s.Log.TakeLast(10));

    [Theory]
    [InlineData("ok oman", 0, false)]
    [InlineData("ok oman", 1, false)]
    [InlineData("ok oman", 3, false)]
    [InlineData("ok oman", 6, true)]
    [InlineData("ok om ani", 1, false)]
    public void EcoDiOkDomani_NonDeveMandarloADormire(string eco, int dopo, bool cominciataMentreParlava)
    {
        var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        using (s)
        {
            s.Segna("Ehi Ghiotto, metti il dentista domani alle dieci", wake: true);
            Assert.StartsWith("Ok! Domani alle 10 devi andare dal dentista.", s.UltimaRisposta);
            s.Passano(dopo);
            s.Conv.Sentito(eco, false, eco: cominciataMentreParlava);
            s.Conv.Finito().Wait();
            Assert.True(!s.Dorme && !s.Nascosto && s.UltimaRisposta != "Va bene, a dopo!", Tutto(s));
        }
    }
}