using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

public class RevStatiFiltroDomandaTests
{
    static Simulatore Nuovo()
    {
        var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        return s;
    }
    static string Tutto(Simulatore s) => "\n" + s + "\n--- log\n" + string.Join("\n", s.Log.TakeLast(10));

    [Theory]
    [InlineData("email")]
    [InlineData("foto")]
    public void CheMailCerchi_PremereUnTastoFiltro_NonDeveCancellareLaDomanda(string tasto)
    {
        using var s = Nuovo();
        s.Dice("Ehi Ghiotto cerca una mail", wake: true);
        Assert.StartsWith("Che mail cerchi?", s.UltimaRisposta);
        int detto = s.Detto.Count;
        s.Cervello.FiltroCerca = tasto;
        s.Conv.FiltroCambiato().Wait(); s.Conv.Finito().Wait();
        Assert.Equal(detto, s.Detto.Count);                     // il tasto non dice niente (non c'e' niente da rifare)...
        s.Passano(3);
        s.Dice("paypal", wake: false);                           // ...ma la risposta alla domanda deve valere ancora
        Assert.True(s.Posta.Cercate.Contains("paypal"), "cercate: " + string.Join("|", s.Posta.Cercate) + Tutto(s));
    }
}