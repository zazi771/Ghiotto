using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

public class RevEcoH_LaPiuRecenteTests
{
    static string Tutto(Simulatore s) => "\n" + s + "\n--- log\n" + string.Join("\n", s.Log.TakeLast(10));

    [Theory]
    [InlineData("La più recente", 0)]
    [InlineData("la più recente", 1)]
    [InlineData("più recente", 1)]
    public void EcoDiLaPiuRecente_NonDeveAprireLaMail(string eco, int dopo)
    {
        var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        using (s)
        {
            s.Dice("Ehi Ghiotto cerca le mail di paypal", wake: true);
            Assert.Contains("La più recente è di", s.UltimaRisposta);
            s.Passano(dopo);
            s.Eco(eco);
            Assert.True(!s.Azioni.Any(a => a.Azione == Azione.ApriMail || a.Azione == Azione.ApriFile || a.Azione == Azione.Apri) && s.UltimaRisposta != "Ecco la mail.", Tutto(s));
        }
    }
}