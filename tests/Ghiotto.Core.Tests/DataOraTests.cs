using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

public class DataOraTests
{
    // martedi 15 dicembre 2026, ore 10:00
    static readonly DateTime Ora = new(2026, 12, 15, 10, 0, 0);

    [Theory]
    [InlineData("visita oculistica venerdì 18 alle dieci", "2026-12-18 10:00", "visita oculistica")]
    [InlineData("domani alle 15 e 30 dal dentista", "2026-12-16 15:30", "dal dentista")]
    [InlineData("il 3 gennaio all'una analisi del sangue", "2027-01-03 13:00", "analisi del sangue")]
    [InlineData("giovedì alle sei meno dieci di sera chiamare Mario", "2026-12-17 17:50", "chiamare mario")]
    [InlineData("stasera alle 8 cena da Luisa", "2026-12-15 20:00", "cena da luisa")]
    [InlineData("dopodomani a mezzogiorno pranzo con Anna", "2026-12-17 12:00", "pranzo con anna")]
    [InlineData("il 22 dicembre alle 9 e un quarto TAC", "2026-12-22 09:15", "tac")]
    [InlineData("diciotto dicembre alle undici e mezza farmacia", "2026-12-18 11:30", "farmacia")]
    [InlineData("lunedì prossimo alle 10:30 commercialista", "2026-12-21 10:30", "commercialista")]
    [InlineData("alle 3 ritirare il referto", "2026-12-15 15:00", "ritirare il referto")]
    [InlineData("alle 9 della mattina prelievo", "2026-12-16 09:00", "prelievo")]
    [InlineData("il 5/1 alle 16 cardiologo", "2027-01-05 16:00", "cardiologo")]
    [InlineData("martedì prossimo alle quattro e tre quarti fisioterapia", "2026-12-22 16:45", "fisioterapia")]
    public void CapisceDataEOra(string frase, string atteso, string titolo)
    {
        var r = DataOra.Trova(frase, Ora);
        Assert.NotNull(r);
        Assert.Equal(DateTime.Parse(atteso), r!.Quando);
        Assert.Equal(titolo, r.Resto);
    }

    [Fact]
    public void TraMezzora()
    {
        var r = DataOra.Trova("tra mezz'ora prendere la pastiglia", Ora)!;
        Assert.Equal(Ora.AddMinutes(30), r.Quando);
        Assert.Equal("prendere la pastiglia", r.Resto);
    }

    [Fact]
    public void TraDueOre() => Assert.Equal(Ora.AddHours(2), DataOra.Trova("fra due ore chiamare il dottore", Ora)!.Quando);

    [Theory]
    [InlineData("visita venerdì alle 10 avvisami un'ora prima", 60)]
    [InlineData("visita venerdì alle 10, ricordamelo 15 minuti prima", 15)]
    [InlineData("visita venerdì alle 10 dimmelo mezz'ora prima", 30)]
    public void Preavviso(string frase, int minuti)
    {
        var r = DataOra.Trova(frase, Ora)!;
        Assert.Equal(TimeSpan.FromMinutes(minuti), r.Preavviso);
        Assert.Equal(new DateTime(2026, 12, 18, 10, 0, 0), r.Quando);
        Assert.Equal("visita", r.Resto);
    }

    [Fact]
    public void SenzaDataNienteRisultato() => Assert.Null(DataOra.Trova("come stai gatto", Ora));

    [Theory]
    [InlineData("ventitre", 23)] [InlineData("trentuno", 31)] [InlineData("ventotto", 28)] [InlineData("diciotto", 18)] [InlineData("quarantacinque", 45)]
    public void Numeri(string w, int n) => Assert.Equal(n, Testo.Numero(w));
}
