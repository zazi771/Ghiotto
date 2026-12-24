using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>Gli intervalli di tempo: "da ... a ...", due date una dopo l'altra, "dal 3 al 10", "da ... in poi", "fino a ...".</summary>
public class IntervalliTests
{
    static readonly DateTime Ora = new(2026, 12, 15, 10, 0, 0);

    [Theory]
    [InlineData("febbraio 2021, marzo 2022", "2021-02-01", "2022-04-01")]
    [InlineData("Febbraio duemilaventuno, marzo duemilaventidue.", "2021-02-01", "2022-04-01")]
    [InlineData("da febbraio 2021 a marzo 2022", "2021-02-01", "2022-04-01")]
    [InlineData("tra febbraio 2021 e marzo 2022", "2021-02-01", "2022-04-01")]
    [InlineData("dal febbraio 2021 al marzo 2022", "2021-02-01", "2022-04-01")]
    [InlineData("da febbraio a marzo 2022", "2022-02-01", "2022-04-01")]
    [InlineData("da novembre 2021 a marzo", "2021-11-01", "2022-04-01")]
    [InlineData("da novembre a marzo 2022", "2021-11-01", "2022-04-01")]
    [InlineData("dal 2020 al 2022", "2020-01-01", "2023-01-01")]
    [InlineData("tra il 2020 e il 2022", "2020-01-01", "2023-01-01")]
    [InlineData("dal 3 al 10 marzo 2022", "2022-03-03", "2022-03-11")]
    [InlineData("dal 3 febbraio al 10 marzo 2022", "2022-02-03", "2022-03-11")]
    [InlineData("dal 3 febbraio 2021 al 10 marzo 2022", "2021-02-03", "2022-03-11")]
    [InlineData("da marzo 2021 a oggi", "2021-03-01", "2026-12-16")]
    [InlineData("da febbraio 2021 in poi", "2021-02-01", "2026-12-16")]
    [InlineData("dopo febbraio 2021", "2021-03-01", "2026-12-16")]
    [InlineData("fino a marzo 2022", "1990-01-01", "2022-04-01")]
    [InlineData("prima di marzo 2022", "1990-01-01", "2022-03-01")]
    [InlineData("le mail di paypal da febbraio 2021 a marzo 2022", "2021-02-01", "2022-04-01")]
    // quello che funzionava gia'
    [InlineData("a febbraio 2021", "2021-02-01", "2021-03-01")]
    [InlineData("nel 2024", "2024-01-01", "2025-01-01")]
    [InlineData("tra settembre e ottobre", "2026-09-01", "2026-11-01")]
    [InlineData("da settembre a novembre", "2026-09-01", "2026-12-01")]
    public void Intervallo(string frase, string da, string a)
    {
        var p = Periodo.Trova(frase, Ora);
        Assert.NotNull(p);
        Assert.Equal(DateTime.Parse(da), p!.Da);
        Assert.Equal(DateTime.Parse(a), p.A);
    }

    [Theory]
    [InlineData("la fattura numero 2021")] [InlineData("ho speso 2020 euro")] [InlineData("paypal")] [InlineData("alle 10 di domani")]
    public void NonEUnIntervallo(string frase) => Assert.Null(Periodo.Trova(frase, Ora));

    [Fact]
    public void Restringi_ConUnIntervallo()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
        s.Passano(3); s.Dice("Febbraio duemilaventuno, marzo duemilaventidue.", wake: false);
        Assert.Contains("da febbraio 2021 a marzo 2022", s.UltimaRisposta, StringComparison.OrdinalIgnoreCase);
    }
}
