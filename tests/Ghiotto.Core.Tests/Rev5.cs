using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

public class RevPapaFileLaPrimaTests
{
    // (ASCOLTO-30: dopo l'elenco e' in piedi e ascolta anche senza il nome finche' non torna a dormire, 30 secondi senza
    // sentire niente - vedi File_LaPrima_InPiedi qui sotto e RevAscoltoInPiediTests; con ASCOLTO-5 ascoltava 5 secondi e qui i
    // secondi erano 6, 9, 6, 7; prima ancora non ascoltava per niente, e i secondi erano 2, 6, 2, 3)
    [Theory]
    [InlineData("la prima", 30)]
    [InlineData("la prima", 45)]
    [InlineData("apri la prima", 31)]
    [InlineData("prima", 90)]
    public void File_LaPrima(string risposta, double dopo)
    {
        using var s = new Simulatore();
        var pc = new ComputerFinto();
        s.Cervello.Computer = pc;
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        s.Dice("Ehi Ghiotto cerca la bolletta", wake: true);
        Assert.Contains("Ho trovato 2 cose", s.UltimaRisposta);     // l'elenco: nessuna domanda; tornato a dormire, senza nome non ascolta
        Assert.DoesNotContain("Vuoi che la apra?", s.UltimaRisposta);
        s.Passano(dopo);
        Assert.True(s.Dorme && s.Nascosto, s.ToString());
        s.Dice(risposta, wake: false);
        Assert.True(pc.Aperti.Count == 0, "\n" + s);
        s.Dice("Ghiotto, " + risposta, wake: true);                 // col nome sceglie dall'elenco
        Assert.True(pc.Aperti.Count == 1 && s.Azioni[^1].Azione == Azione.Apri && s.Azioni[^1].Dato!.EndsWith("novembre 2026.pdf"), "\n" + s + "\n" + string.Join("\n", s.Log.TakeLast(6)));
    }

    /// <summary>Finche' e' in piedi davanti all'elenco "la prima" vale anche senza il nome.</summary>
    [Theory]
    [InlineData("la prima", 2)]
    [InlineData("apri la prima", 2)]
    [InlineData("prima", 3)]
    [InlineData("la prima", 6)]
    [InlineData("la prima", 9)]
    [InlineData("apri la prima", 20)]
    [InlineData("prima", 29)]
    public void File_LaPrima_InPiedi(string risposta, double dopo)
    {
        using var s = new Simulatore();
        var pc = new ComputerFinto();
        s.Cervello.Computer = pc;
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        s.Dice("Ehi Ghiotto cerca la bolletta", wake: true);
        Assert.Contains("Ho trovato 2 cose", s.UltimaRisposta);
        s.Passano(dopo);
        s.Dice(risposta, wake: false);
        Assert.True(pc.Aperti.Count == 1 && s.Azioni[^1].Azione == Azione.Apri && s.Azioni[^1].Dato!.EndsWith("novembre 2026.pdf"), "\n" + s + "\n" + string.Join("\n", s.Log.TakeLast(6)));
    }

    /// <summary>Una cosa sola trovata: la domanda "Vuoi che la apra?" c'e' ancora e "la prima" risponde anche senza nome.</summary>
    [Theory]
    [InlineData("la prima", 2)]
    [InlineData("la prima", 6)]
    [InlineData("apri la prima", 2)]
    [InlineData("prima", 3)]
    public void File_UnaCosaSola_LaPrima(string risposta, double dopo)
    {
        using var s = new Simulatore();
        var pc = new ComputerFinto();
        s.Cervello.Computer = pc;
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        s.Dice("Ehi Ghiotto cerca il referto", wake: true);
        Assert.Contains("Vuoi che la apra?", s.UltimaRisposta);
        s.Passano(dopo);
        s.Dice(risposta, wake: false);
        Assert.True(pc.Aperti.Count == 1 && s.Azioni[^1].Azione == Azione.Apri, "\n" + s + "\n" + string.Join("\n", s.Log.TakeLast(6)));
    }

    /// <summary>Scritto nella barra dopo l'elenco: "la prima" sceglie, senza un'altra ricerca.</summary>
    [Theory]
    [InlineData("la prima")]
    [InlineData("apri la prima")]
    [InlineData("prima")]
    public void File_LaPrima_Scritta(string risposta)
    {
        using var s = new Simulatore();
        var pc = new ComputerFinto();
        s.Cervello.Computer = pc;
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        s.Scrive("bolletta");
        s.Scrive(risposta);
        Assert.True(pc.Aperti.Count == 1 && pc.Chiesti.Count == 1 && s.Azioni[^1].Azione == Azione.Apri, "\n" + s);
    }
}