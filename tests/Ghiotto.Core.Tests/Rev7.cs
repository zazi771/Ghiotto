using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

public class RevPapaGrazieTests
{
    static string Tutto(Simulatore s) => "\n" + s + "\n--- log\n" + string.Join("\n", s.Log.TakeLast(8));

    [Fact]
    public void File_LaPrimaGrazie()
    {
        using var s = new Simulatore();
        var pc = new ComputerFinto();
        s.Cervello.Computer = pc;
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        s.Dice("Ehi Ghiotto cerca la bolletta", wake: true);
        Assert.Contains("Ho trovato 2 cose", s.UltimaRisposta);     // l'elenco, senza domanda: la scelta a voce vuole il nome
        s.Passano(2);
        s.Dice("Ghiotto, la prima grazie", wake: true);
        Assert.True(pc.Aperti.Count == 1, Tutto(s));
    }

    /// <summary>Una cosa sola: alla domanda "Vuoi che la apra?" "la prima grazie" risponde anche senza nome.</summary>
    [Fact]
    public void File_UnaCosaSola_LaPrimaGrazie()
    {
        using var s = new Simulatore();
        var pc = new ComputerFinto();
        s.Cervello.Computer = pc;
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        s.Dice("Ehi Ghiotto cerca il referto", wake: true);
        Assert.Contains("Vuoi che la apra?", s.UltimaRisposta);
        s.Passano(2);
        s.Dice("la prima grazie", wake: false);
        Assert.True(pc.Aperti.Count == 1, Tutto(s));
    }

    [Fact]
    public void CheMailCerchi_LeUltimeGrazie()
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        s.Dice("Ehi Ghiotto cerca una mail", wake: true);
        Assert.StartsWith("Che mail cerchi?", s.UltimaRisposta);
        s.Passano(2);
        s.Dice("le ultime grazie", wake: false);
        Assert.True(s.UltimaRisposta.StartsWith("Ho trovato 3 email") && !s.Posta.Cercate.Contains("grazie"), "cercate: " + string.Join(" | ", s.Posta.Cercate) + Tutto(s));
    }
}