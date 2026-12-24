using Ghiotto.Core;

namespace Ghiotto.Core.Tests;

public class PeriodoTests
{
    static readonly DateTime Ora = new(2026, 12, 15, 10, 0, 0);   // martedi'

    [Theory]
    [InlineData("a novembre", "2026-11-01", "2026-12-01")]
    [InlineData("ad agosto", "2026-08-01", "2026-09-01")]
    [InlineData("a dicembre dell'anno scorso", "2025-12-01", "2026-01-01")]
    [InlineData("a gennaio", "2026-01-01", "2026-02-01")]
    [InlineData("novembre 2025", "2025-11-01", "2025-12-01")]
    [InlineData("tra settembre e ottobre", "2026-09-01", "2026-11-01")]
    [InlineData("il mese scorso", "2026-11-01", "2026-12-01")]
    [InlineData("la settimana scorsa", "2026-12-07", "2026-12-14")]
    [InlineData("l'anno scorso", "2025-01-01", "2026-01-01")]
    [InlineData("nel 2024", "2024-01-01", "2025-01-01")]
    [InlineData("ieri", "2026-12-14", "2026-12-15")]
    [InlineData("negli ultimi 10 giorni", "2026-12-05", "2026-12-16")]
    [InlineData("in estate", "2026-06-01", "2026-09-01")]
    [InlineData("di recente", "2026-11-15", "2026-12-16")]
    public void Trova(string frase, string da, string a)
    {
        var p = Periodo.Trova(frase, Ora);
        Assert.NotNull(p);
        Assert.Equal(DateTime.Parse(da), p!.Da);
        Assert.Equal(DateTime.Parse(a), p.A);
    }

    [Theory]
    [InlineData("un paio di settimane fa")]
    [InlineData("circa un mese fa")]
    [InlineData("a inizio novembre")]
    [InlineData("a fine ottobre")]
    public void Trova_Approssimativo(string frase)
    {
        var p = Periodo.Trova(frase, Ora);
        Assert.NotNull(p);
        Assert.True(p!.Da < p.A && p.A <= Ora.AddDays(5));
    }

    [Theory]
    [InlineData("paypal")]
    [InlineData("va bene grazie")]
    [InlineData("apri il primo")]
    public void Niente(string frase) => Assert.Null(Periodo.Trova(frase, Ora));
}

public class RefusiTests
{
    [Theory]
    [InlineData("aggiungi al calensario bollo auto", "aggiungi al calendario bollo auto")]
    [InlineData("cancela tutti gli appuntamneti di domani", "cancella tutti gli appuntamenti di domani")]
    [InlineData("il cancello è rotto", "il cancello è rotto")]
    [InlineData("vado da Romani domani", "vado da Romani domani")]
    [InlineData("compleanno di Martina sabato", "compleanno di Martina sabato")]
    [InlineData("è stato spostato a giovedì", "è stato spostato a giovedì")]
    [InlineData("aprila", "aprila")]
    public void Corregge_Solo_I_Refusi(string frase, string atteso) => Assert.Equal(atteso, Correzioni.Applica(frase));
}
