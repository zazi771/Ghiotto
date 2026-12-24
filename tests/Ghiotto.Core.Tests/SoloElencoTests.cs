using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>Il nome di un programma da solo mostra l'elenco (non lo apre); "ciao" non e' piu' un comando.</summary>
public class SoloElencoTests
{
    static (Simulatore s, ComputerFinto pc) Nuovo()
    {
        var s = new Simulatore();
        var pc = new ComputerFinto();
        s.Cervello.Computer = pc;
        return (s, pc);
    }

    [Theory]
    [InlineData("word")]
    [InlineData("cerca word")]
    public void IlNomeDiUnProgrammaScritto_MostraLElenco_NonLoApre(string scritto)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Scrive(scritto);
            Assert.DoesNotContain(s.Azioni, a => a.Azione == Azione.Apri);
            Assert.Empty(pc.Aperti);
            Assert.Contains(s.Azioni, a => a.File is { Count: > 0 });
        }
    }

    [Fact]
    public void ConApri_SiApreAncora()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Scrive("apri word");
            Assert.Contains(s.Azioni, a => a.Azione == Azione.Apri && a.Dato == "shell:AppsFolder\\WINWORD");
        }
    }

    [Theory]
    [InlineData("ciao")]
    [InlineData("buongiorno")]
    [InlineData("salve")]
    [InlineData("buonasera")]
    public void UnSalutoScritto_NonLoFaRispondereDimmi(string saluto)
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.Scrive(saluto);
            Assert.DoesNotContain(s.UltimaRisposta, new[] { "Dimmi!", "Eccomi, dimmi pure.", "Sono qui!" });
        }
    }

    [Theory]
    [InlineData("ciao")]
    [InlineData("buongiorno")]
    public void UnSalutoAVoceSenzaNome_NonLoAttiva(string saluto)
    {
        var (s, _) = Nuovo();
        using (s)
        {
            int detto = s.Detto.Count;
            s.Dice(saluto, wake: false);
            Assert.Equal(detto, s.Detto.Count);
        }
    }

    [Theory]
    [InlineData("cerca la boleta", true)]          // errore di battitura: il motore trova "Bolletta", ma la parola esatta non c'e'
    [InlineData("cerca la bolletta", false)]
    [InlineData("cerca bolletta enel", false)]
    [InlineData("cerca bolletta enel luce novembre", false)]
    [InlineData("cerca bolletta del gas", true)]            // frase: "gas" non c'e' in nessuna delle bollette trovate
    [InlineData("cerca la bolletta della tari", true)]
    [InlineData("cerca le foto di natale", false)]
    public void SeNonCeLaParolaEsatta_LoDice(string frase, bool simili)
    {
        var s = new Simulatore();
        var pc = new ComputerFinto { Tollerante = true };
        s.Cervello.Computer = pc;
        using (s)
        {
            s.Dice("Ehi Ghiotto, " + frase, wake: true);
            Assert.Contains(s.Azioni, a => a.File is { Count: > 0 });
            Assert.Equal(simili, s.UltimaRisposta.StartsWith("Non ho trovato la parola esatta, solo risultati simili."));
        }
    }
}
