using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

public class InterpreteTests
{
    static readonly DateTime Ora = new(2026, 12, 15, 10, 0, 0);

    [Theory]
    [InlineData("Ehi Ghiotto, ricordami la visita oculistica venerdì alle dieci", Tipo.NuovoAppuntamento, "la visita oculistica")]
    [InlineData("ghiotto devo andare dal dentista domani alle 15", Tipo.NuovoAppuntamento, "dal dentista")]
    [InlineData("aggiungi al calendario bollo auto domani", Tipo.NuovoAppuntamento, "bollo auto")]
    [InlineData("aggiungi al calensario bollo auto domani", Tipo.NuovoAppuntamento, "bollo auto")]
    [InlineData("aggiungi al calendaro dentista dopodomnai alle 10", Tipo.NuovoAppuntamento, "dentista")]
    [InlineData("ricordmai la visita venredi alle 9", Tipo.NuovoAppuntamento, "la visita")]
    [InlineData("segna sul calendario la revisione della macchina venerdi alle 9", Tipo.NuovoAppuntamento, "la revisione della macchina")]
    [InlineData("metti in agenda dentista domani alle 12", Tipo.NuovoAppuntamento, "dentista")]
    [InlineData("segna che giovedì alle 9 ho le analisi del sangue", Tipo.NuovoAppuntamento, "le analisi del sangue")]
    [InlineData("ricordati che oggi ho venduto la macchina", Tipo.NotaPassato, "venduto la macchina")]
    [InlineData("segna che ieri ho pagato il bollo", Tipo.NotaPassato, "pagato il bollo")]
    [InlineData("quando ho venduto l'auto?", Tipo.DomandaPassato, "venduto l'auto")]
    [InlineData("l'ultima volta che sono andato dal cardiologo", Tipo.DomandaPassato, null)]
    [InlineData("cosa ho domani?", Tipo.ImpegniDelGiorno, null)]
    [InlineData("che impegni ho oggi", Tipo.ImpegniDelGiorno, null)]
    [InlineData("sì, ho capito", Tipo.Conferma, null)]
    [InlineData("ok grazie", Tipo.Conferma, null)]
    [InlineData("no", Tipo.Rifiuto, null)]
    [InlineData("ghiotto nasconditi", Tipo.Nasconditi, null)]
    [InlineData("ghiotto sparisci", Tipo.Nasconditi, null)]
    [InlineData("Ehi Ghiotto, sparisce.", Tipo.Nasconditi, null)]
    [InlineData("sparisci per favore", Tipo.Nasconditi, null)]
    [InlineData("ghiotto scompari", Tipo.Nasconditi, null)]
    [InlineData("ghiotto torna", Tipo.Ricompari, null)]
    [InlineData("mandami gli impegni su whatsapp", Tipo.WhatsAppImpegni, null)]
    [InlineData("disattiva whatsapp", Tipo.WhatsAppSiNo, null)]
    [InlineData("è arrivato il referto della TAC?", Tipo.CercaMail, null)]
    [InlineData("cancella la visita di venerdì", Tipo.CancellaAppuntamento, null)]
    [InlineData("e poi la cosa del coso", Tipo.NonCapito, null)]
    [InlineData("ghiotto", Tipo.Saluto, null)]
    public void Capisce(string frase, Tipo tipo, string? arg)
    {
        var c = Interprete.Capisci(frase, Ora);
        Assert.Equal(tipo, c.Tipo);
        if (arg != null) Assert.Equal(arg, c.Argomento);
    }

    [Fact]
    public void PreavvisoGenerale()
    {
        var c = Interprete.Capisci("d'ora in poi avvisami un'ora prima", Ora);
        Assert.Equal(Tipo.ImpostaPreavviso, c.Tipo);
        Assert.Equal(TimeSpan.FromHours(1), c.Durata);
    }

    [Fact]
    public void AppuntamentoConPreavvisoProprio()
    {
        var c = Interprete.Capisci("visita dal cardiologo venerdì alle 10 avvisami un'ora prima", Ora);
        Assert.Equal(Tipo.NuovoAppuntamento, c.Tipo);
        Assert.Equal(TimeSpan.FromHours(1), c.Data!.Preavviso);
        Assert.Equal(new DateTime(2026, 12, 18, 10, 0, 0), c.Data.Quando);
    }

    [Theory]
    [InlineData("Ehi Ghiotto, che ore sono", true)]
    [InlineData("ghiotto", true)]
    [InlineData("Giotto ricordami", true)]
    [InlineData("oggi piove", false)]
    public void Attivazione(string f, bool si) => Assert.Equal(si, Interprete.HaAttivazione(f));
}
