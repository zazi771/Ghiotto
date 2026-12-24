using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

public class MentreParlaTests
{
    static readonly DateTime adesso = new(2026, 12, 14, 9, 0, 0);
    const string Legge = "Ho trovato 3 email, le vedi qui accanto. La più recente è questa: 3 dicembre, da PayPal: Hai inviato un pagamento.";

    [Theory]
    [InlineData("fermati")]
    [InlineData("Ghiotto, fermati!")]
    [InlineData("stop")]
    [InlineData("Stai zitto.")]
    [InlineData("aspetta")]
    [InlineData("ok basta")]
    [InlineData("la più recente è questa fermati")]       // con dentro la sua eco
    public void SiFerma(string sentito) => Assert.Matches(MentreParla.Stop, MentreParla.Resto(sentito, Legge));

    [Theory]
    [InlineData("basta")]                                  // la TV: non si ferma
    [InlineData("la più recente è questa")]
    [InlineData("da PayPal hai inviato")]
    public void NonSiFerma(string sentito) => Assert.DoesNotMatch(MentreParla.Stop, MentreParla.Resto(sentito, Legge));

    [Theory]
    [InlineData("Dimmi gli appuntamenti di domani")]
    [InlineData("le vedi qui accanto dimmi gli appuntamenti di domani")]
    [InlineData("Ehi Ghiotto, cosa ho mercoledì")]
    [InlineData("che ore sono")]
    public void RichiestaNuova(string sentito) => Assert.NotNull(MentreParla.Richiesta(sentito, Legge, adesso));

    [Theory]
    [InlineData("la più recente è questa 3 dicembre")]     // solo la sua eco
    [InlineData("da PayPal hai inviato un pagamento")]
    [InlineData("sì")]
    [InlineData("grazie")]
    [InlineData("eh mah")]
    public void SoloEco_NonInterrompe(string sentito) => Assert.Null(MentreParla.Richiesta(sentito, Legge, adesso));

    [Fact]
    public void LaSuaEco_DegliImpegni_NonDiventaUnComando()
    {
        const string dice = "Domani hai il dentista alle 12 e la farmacia alle 16.";
        Assert.Null(MentreParla.Richiesta("domani hai il dentista alle dodici", dice, adesso));
        Assert.NotNull(MentreParla.Richiesta("cosa ho dopodomani", dice, adesso));
    }

    /// <summary>Caso vero (foto): la sua eco + "fammi vedere le mail" era diventato un appuntamento
    /// "un impegno la visita al dentista ti serve altro fammi vedere le mail".</summary>
    [Fact]
    public void Eco_PiuRichiesta_NonCreaAppuntamenti()
    {
        const string dice = "Domani hai un impegno: a mezzogiorno la visita al dentista. Ti serve altro?";
        Assert.Null(MentreParla.Richiesta("e un impegno la visita al dentista ti serve altro ricordami il barbiere domani alle 10", dice, adesso));
        Assert.Equal("fammi vedere le mail", MentreParla.Coda("a mezzogiorno e un impegno la visita al dentista ti serve altro fammi vedere le mail", dice));
    }

    [Theory]
    [InlineData("cancellali")]
    [InlineData("la visita al dentista cancellali")]
    [InlineData("eliminali")]
    public void Cancellali_MentreLegge(string sentito)
    {
        const string dice = "Domani hai 2 impegni: a mezzogiorno la visita al dentista e alle 16 la farmacia. Ti serve altro?";
        Assert.Equal(Tipo.CancellaAppuntamento, Interprete.Capisci(MentreParla.Richiesta(sentito, dice, adesso)!, adesso).Tipo);
    }
}

public class MentreParlaEcoStorpiataTests
{
    /// <summary>Simulatore audio: la sua eco trascritta un po' male ("ai due impeni") lo faceva fermare da solo.</summary>
    [Fact]
    public void EcoCapitaMale_NonERichiesta()
    {
        var dice = "Domani hai 2 impegni: a mezzogiorno la visita al dentista e alle 16 in farmacia. Ti serve altro?";
        Assert.Null(MentreParla.Richiesta("Domani ai due impeni, a mezzogiorno la visita dentista.", dice, DateTime.Now));
        Assert.Null(MentreParla.Richiesta("domani è due.", dice, DateTime.Now));
        // il papa' che chiede davvero resta valido
        Assert.NotNull(MentreParla.Richiesta("dimmi gli appuntamenti di dopodomani", dice, DateTime.Now));
        Assert.NotNull(MentreParla.Richiesta("al dentista cancellali", dice, DateTime.Now));
        Assert.NotNull(MentreParla.Richiesta("nasconditi", dice, DateTime.Now));
    }
}

public class MentreParlaNumeriTests
{
    const string Impegni = "Domani hai 2 impegni: a mezzogiorno la visita al dentista e alle 16 in farmacia.";

    [Theory]
    [InlineData("domani hai due impegni. A mezzogiorno la visita sparisce.", "sparisce")]
    [InlineData("domani hai due impegni fermati", "fermati")]
    [InlineData("ai due impegni nasconditi", "nasconditi")]
    public void NumeriDettiAVoceSonoSuoi(string sentito, string atteso) => Assert.Equal(atteso, MentreParla.Resto(sentito, Impegni));
}
