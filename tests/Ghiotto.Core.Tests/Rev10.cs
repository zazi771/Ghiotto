using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

public class RevStatiDopoDimmiTests
{
    static Simulatore Nuovo()
    {
        var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        return s;
    }
    static string Tutto(Simulatore s) => "\n" + s + "\n--- log\n" + string.Join("\n", s.Log.TakeLast(10));

    // (ASCOLTO-30: dopo "Dimmi!" e' in piedi e ascolta senza il nome finche' non torna a dormire, 30 secondi senza sentire
    // niente; un rumore o un'esitazione non chiudono il microfono e non allungano i 30 secondi. Con ASCOLTO-5 i secondi erano
    // 5, prima 12: la richiesta qui arrivava a 4 secondi dal "Dimmi!", e prima ancora a 4-7 secondi)
    [Theory]
    [InlineData("di me", 1)]        // "Dimmi!" risentito (esempio nei commenti di SenzaLaSuaCoda)
    [InlineData("dimmi", 3)]        // eco arrivata tardi: somiglia alla sua voce fino a 8 s
    [InlineData("allora", 1)]       // il papa' che prende tempo
    [InlineData("aspetta", 2)]
    [InlineData("ecco", 2)]
    public void DopoDimmi_UnRumoreOUnEsitazione_NonDeveChiudereIlMicrofono(string rumore, int dopo)
    {
        foreach (var quando in new[] { 4, 7, 15, 29 })
        {
            using var s = Nuovo();
            s.Dice("Ehi Ghiotto", wake: true);
            Assert.Equal("Dimmi!", s.UltimaRisposta);
            s.Passano(dopo);
            s.Dice(rumore, wake: false);
            s.Passano(quando - dopo);
            s.Dice("che impegni ho domani", wake: false);       // siamo a 4, 7, 15, 29 s dal "Dimmi!"
            Assert.True(s.UltimaRisposta.StartsWith("Domani"), $"a {quando} s" + Tutto(s));
        }
    }

    /// <summary>...ma non lo tiene nemmeno in piedi piu' a lungo: a 30 secondi dal "Dimmi!" lo dice e torna a dormire, e ci vuole
    /// di nuovo il nome.</summary>
    [Theory]
    [InlineData("allora", 1)]
    [InlineData("aspetta", 2)]
    [InlineData("dimmi", 4)]
    [InlineData("di me", 20)]
    public void DopoDimmi_UnRumoreOUnEsitazione_NonAllungaITrentaSecondi(string rumore, int dopo)
    {
        using var s = Nuovo();
        s.Dice("Ehi Ghiotto", wake: true);
        s.Passano(dopo);
        s.Dice(rumore, wake: false);
        s.Passano(29 - dopo);
        Assert.True(!s.Dorme && !s.Nascosto && s.UltimaRisposta == "Dimmi!", Tutto(s));     // 29 s dal "Dimmi!": ancora in piedi
        s.Passano(1);
        Assert.True(s.Dorme && s.Nascosto, Tutto(s));
        int detto = s.Detto.Count;
        s.Dice("che impegni ho domani", wake: false);           // tornato a dormire: senza il nome non sente
        Assert.True(s.Detto.Count == detto, Tutto(s));
        s.Dice("Ghiotto, che impegni ho domani", wake: true);
        Assert.True(s.UltimaRisposta.StartsWith("Domani"), Tutto(s));
    }

    [Fact]
    public void DopoIlClic_UnRumore_NonDeveChiudereIlMicrofono()
    {
        using var s = Nuovo();
        s.Conv.Saluta().Wait(); s.Conv.Finito().Wait();
        s.Passano(1);
        s.Dice("di me", wake: false);
        s.Passano(3);
        s.Dice("che impegni ho domani", wake: false);
        Assert.True(s.UltimaRisposta.StartsWith("Domani"), Tutto(s));
    }

    [Fact]
    public void DopoDimmi_UnRumore_PoiSilenzio_DeveTornareAdAspettareIlNome()
    {
        using var s = Nuovo();
        s.Dice("Ehi Ghiotto", wake: true);
        s.Passano(1);
        s.Dice("di me", wake: false);
        s.Passano(14);                                          // 15 s dal "Dimmi!": e' ancora in piedi ad ascoltare (ASCOLTO-30)
        Assert.True(s.Modo == ModoAscolto.Comando, "modo = " + s.Modo + Tutto(s));
        s.Passano(15);                                          // 30 s dal "Dimmi!": lo ha detto ed e' tornato a dormire
        Assert.True(s.Modo == ModoAscolto.ParolaMagica && s.Dorme && s.Nascosto, "modo = " + s.Modo + Tutto(s));
    }
}