using System.Text.RegularExpressions;
using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// Revisione, PD-1: le risposte erano diventate lente (anche un secondo) perche' .NET tiene pronte solo 15 espressioni regolari
/// tra quelle usate al volo, e il cervello ne usa centinaia: a ogni frase le ricostruiva quasi tutte. Ghiotto.Core allarga quella
/// memoria appena viene caricato (<see cref="Espressioni"/>). Se l'impostazione sparisce, questa prova fallisce.
/// </summary>
public class RevVelocitaTests
{
    [Fact]
    public void LeEspressioniRestanoInMemoria()
    {
        // basta usare una cosa qualsiasi di Ghiotto.Core: l'impostazione e' gia' stata messa prima
        Assert.Equal("ciao", Testo.Normalizza("Ciao"));
        Assert.True(Regex.CacheSize >= 5000, $"Regex.CacheSize = {Regex.CacheSize}: le espressioni del cervello verrebbero ricostruite a ogni frase");
        Assert.Equal(5000, Espressioni.InMemoria);
    }

    /// <summary>Capire una frase una seconda volta non deve piu' costare quanto la prima: le espressioni sono rimaste pronte.
    /// (Margine larghissimo: con la memoria di 15 il secondo giro costava quanto il primo.)</summary>
    [Fact]
    public void LaSecondaVoltaNonSiRicostruisceNiente()
    {
        var ora = new DateTime(2026, 12, 15, 10, 0, 0);
        string[] frasi =
        {
            "che impegni ho domani", "ogni lunedì alle 9 ho la ginnastica", "sposta il dentista a venerdì alle 11", "cancella la farmacia",
            "domani alle 10 vado dal dentista", "cerca le foto di Natale", "quando ho il cardiologo", "che ore sono",
        };
        foreach (var f in frasi) Interprete.Capisci(f, ora);          // il primo giro costruisce
        long Giro()
        {
            var t = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 5; i++) foreach (var f in frasi) Interprete.Capisci(f, ora);
            return t.ElapsedTicks;
        }
        Giro();
        long prima = GC.GetAllocatedBytesForCurrentThread();
        Giro();
        long allocati = GC.GetAllocatedBytesForCurrentThread() - prima;
        // 40 frasi capite: misurati 68 MB con le espressioni pronte, 1765 MB ricostruendole ogni volta (memoria di 15)
        Assert.True(allocati < 400_000_000, $"40 frasi hanno allocato {allocati / 1_000_000} MB: le espressioni vengono ricostruite?");
    }
}
