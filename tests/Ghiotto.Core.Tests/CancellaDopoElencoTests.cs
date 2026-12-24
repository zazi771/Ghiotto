using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>Se gli impegni li ha appena elencati, "cancellali" non li ripete: chiede solo "Li cancello tutti?".</summary>
public class CancellaDopoElencoTests
{
    static Simulatore ConDue()
    {
        var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "analisi del sangue", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(16) });
        return s;
    }

    [Theory]
    [InlineData("cancellali")] [InlineData("cancella gli appuntamenti")] [InlineData("cancellali tutti")]
    public void DopoLElenco_SoloLaDomanda(string f)
    {
        using var s = ConDue();
        s.Dice("Ehi Ghiotto, che appuntamenti ho domani", wake: true);
        Assert.Contains("dentista", s.UltimaRisposta);
        s.Passano(3); s.Dice(f, wake: false);
        Assert.Equal("Li cancello tutti?", s.UltimaRisposta);
        s.Passano(2); s.Dice("sì", wake: false);
        Assert.StartsWith("Sei sicuro?", s.UltimaRisposta);
        s.Passano(2); s.Dice("sì", wake: false);
        Assert.Empty(s.Arch.Tutti().Where(a => !a.Cancellato));
    }

    [Fact]
    public void AFreddo_LiElencaPrima()
    {
        using var s = ConDue();
        s.Dice("Ehi Ghiotto, cancella gli appuntamenti di domani", wake: true);
        Assert.Contains("dentista", s.UltimaRisposta);
        Assert.Contains("Li cancello tutti?", s.UltimaRisposta);
    }
}
