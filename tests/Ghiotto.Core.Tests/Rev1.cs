using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

public class RevPapaMeseTests
{
    static (Simulatore s, ComputerFinto pc) Nuovo()
    {
        var s = new Simulatore();
        var pc = new ComputerFinto();
        s.Cervello.Computer = pc;
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        return (s, pc);
    }
    static string Tutto(Simulatore s) => "\n" + s + "\n--- log\n" + string.Join("\n", s.Log.TakeLast(8));

    [Theory]
    [InlineData("dicembre", 2)]
    [InlineData("di dicembre", 2)]
    [InlineData("di dicembre", 6)]
    [InlineData("il periodo dicembre", 3)]
    [InlineData("le email di dicembre", 3)]
    [InlineData("dicembre 2026", 3)]
    public void Restringi_IlMeseCheHaAppenaNominato(string risposta, double dopo)
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto cerca le mail di paypal", wake: true);
            Assert.Contains("e vuoi che restringa il campo", s.UltimaRisposta);
            int detto = s.Detto.Count;
            s.Passano(dopo);
            s.Dice(risposta, wake: false);
            Assert.True(s.Detto.Count > detto, "il gatto resta zitto" + Tutto(s));
            Assert.True(s.UltimaRisposta.StartsWith("Di che anno?") || s.UltimaRisposta.StartsWith("Ho trovato una mail"), Tutto(s));
        }
    }

    [Fact]
    public void Restringi_DopoDimmiPure_Dicembre()
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto cerca le mail di paypal", wake: true);
            s.Passano(2);
            s.Dice("sì", wake: false);
            Assert.StartsWith("Dimmi pure", s.UltimaRisposta);
            s.Passano(2);
            s.Dice("dicembre", wake: false);
            Assert.True(s.UltimaRisposta.StartsWith("Di che anno?"), Tutto(s));
        }
    }
}