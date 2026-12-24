using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

public class RevEcoD_NomeDelFileTests
{
    static string Tutto(Simulatore s) => "\n" + s + "\n--- log\n" + string.Join("\n", s.Log.TakeLast(10));

    [Theory]
    [InlineData("i seguenti risultati", 0)]
    [InlineData("i seguenti risultati", 1)]
    [InlineData("i seguenti risultati", 3)]
    public void EcoDelNomeDelFile_NonDeveLeggereGliImpegni(string eco, int dopo)
    {
        var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        using (s)
        {
            s.Dice("Ehi Ghiotto cerca la bolletta", wake: true);
            Assert.EndsWith("nella cartella Bollette.", s.UltimaRisposta);      // due bollette: l'elenco, senza domanda
            int detto = s.Detto.Count;
            s.Passano(dopo);
            s.Eco(eco);
            Assert.True(s.Detto.Count == detto, Tutto(s));                      // non ascolta: l'eco non fa dire niente
        }
    }

    /// <summary>Con una cosa sola la domanda "Vuoi che la apra?" e' aperta e lui ascolta: l'eco non deve far leggere gli impegni.</summary>
    [Theory]
    [InlineData("i seguenti risultati", 0)]
    [InlineData("i seguenti risultati", 1)]
    [InlineData("i seguenti risultati", 3)]
    public void EcoDelNomeDelFile_UnaCosaSola_NonDeveLeggereGliImpegni(string eco, int dopo)
    {
        var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        using (s)
        {
            s.Dice("Ehi Ghiotto cerca il referto", wake: true);
            Assert.EndsWith("Vuoi che la apra?", s.UltimaRisposta);
            int detto = s.Detto.Count;
            s.Passano(dopo);
            s.Eco(eco);
            Assert.True(s.Detto.Count == detto || s.UltimaRisposta.EndsWith("Vuoi che la apra?") || s.UltimaRisposta.StartsWith("Scusa"), Tutto(s));
            Assert.True(!s.Azioni.Any(a => a.Azione == Azione.Apri), Tutto(s));
        }
    }
}