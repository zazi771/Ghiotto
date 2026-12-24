using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>La stessa parola cercata piu' volte di fila deve dare lo stesso elenco nello stesso ordine (segnalato dall'utente il
/// 23 dicembre: "se premo più volte lo stesso filtro mi cambia l ordine degli oggetti nella lista"). L'ordine cambiava perche' i
/// risultati "per senso" a volte arrivavano in tempo e a volte no: adesso si decide una volta per parola e la decisione si tiene.</summary>
public class DecisoUnaVoltaTests
{
    sealed class Orologio { public DateTime Ora = new(2026, 12, 23, 10, 0, 0); public void Passano(double secondi) => Ora = Ora.AddSeconds(secondi); }

    static (DecisoUnaVolta<string?> d, List<string> chieste, Orologio o) Nuovo(Func<string, int, string?>? cosa = null, int posti = 64)
    {
        var chieste = new List<string>(); var o = new Orologio();
        cosa ??= (domanda, volta) => domanda + "#" + volta;
        var d = new DecisoUnaVolta<string?>(domanda => { chieste.Add(domanda); return Task.FromResult(cosa(domanda, chieste.Count(x => x == domanda))); },
                                           TimeSpan.FromMinutes(2), posti, () => o.Ora);
        return (d, chieste, o);
    }

    [Fact]
    public void LaStessaDomanda_SiDecideUnaVoltaSola()
    {
        var (d, chieste, o) = Nuovo();
        var prima = d.Per("ospedale").Result;
        for (int i = 0; i < 10; i++) { o.Passano(5); Assert.Equal(prima, d.Per("ospedale").Result); }
        Assert.Equal(new[] { "ospedale" }, chieste);
    }

    /// <summary>Anche "niente" e' una decisione: se la prima volta il senso non e' arrivato, le volte dopo non lo si aspetta di nuovo
    /// (se no l'elenco cambierebbe ordine tra una volta e l'altra).</summary>
    [Fact]
    public void AncheNienteEUnaDecisione()
    {
        var (d, chieste, _) = Nuovo((_, volta) => volta == 1 ? null : "arrivato dopo");
        Assert.Null(d.Per("ospedale").Result);
        Assert.Null(d.Per("ospedale").Result);
        Assert.Single(chieste);
    }

    [Fact]
    public void DomandeDiverse_DecisioniDiverse_AncheSoloPerUnaMaiuscola()
    {
        var (d, chieste, _) = Nuovo();
        Assert.Equal("ospedale#1", d.Per("ospedale").Result);
        Assert.Equal("ospedali#1", d.Per("ospedali").Result);
        Assert.Equal("Ospedale#1", d.Per("Ospedale").Result);
        Assert.Equal("ospedale#1", d.Per("ospedale").Result);
        Assert.Equal(3, chieste.Count);
    }

    [Fact]
    public void FincheLaSiUsaResta_DopoDueMinutiSenzaUsarlaSiDecideDaCapo()
    {
        var (d, chieste, o) = Nuovo();
        d.Per("ospedale");
        for (int i = 0; i < 8; i++) { o.Passano(100); Assert.Equal("ospedale#1", d.Per("ospedale").Result); }     // 13 minuti, ma usata ogni 100 s
        o.Passano(121);
        Assert.Equal("ospedale#2", d.Per("ospedale").Result);
        Assert.Equal(2, chieste.Count);
    }

    [Fact]
    public void PostiFiniti_VaViaQuellaUsataMenoDiRecente()
    {
        var (d, chieste, o) = Nuovo(posti: 3);
        d.Per("a"); o.Passano(1); d.Per("b"); o.Passano(1); d.Per("c"); o.Passano(1);
        d.Per("a"); o.Passano(1);                    // "a" e' stata usata di nuovo: la piu' vecchia adesso e' "b"
        d.Per("d");
        Assert.Equal(3, d.Tenute);
        chieste.Clear();
        d.Per("a"); d.Per("c"); d.Per("d");
        Assert.Empty(chieste);
        d.Per("b");
        Assert.Equal(new[] { "b" }, chieste);
    }

    [Fact]
    public void LeScaduteSeNeVanno()
    {
        var (d, _, o) = Nuovo();
        foreach (var x in new[] { "o", "os", "osp", "ospe" }) d.Per(x);
        o.Passano(200);
        d.Per("nuova");
        Assert.Equal(1, d.Tenute);
    }

    [Fact]
    public void Dimentica_SiDecideTuttoDaCapo()
    {
        var (d, chieste, _) = Nuovo();
        d.Per("ospedale"); d.Dimentica();
        Assert.Equal(0, d.Tenute);
        Assert.Equal("ospedale#2", d.Per("ospedale").Result);
        Assert.Equal(2, chieste.Count);
    }

    [Fact]
    public void UnaDecisioneFallita_NonSiTiene()
    {
        int volte = 0;
        var d = new DecisoUnaVolta<string>(_ => ++volte == 1 ? throw new InvalidOperationException("rotto") : Task.FromResult("bene"), TimeSpan.FromMinutes(2));
        Assert.True(d.Per("x").IsFaulted);
        Assert.Equal("bene", d.Per("x").Result);
        Assert.Equal("bene", d.Per("x").Result);
        Assert.Equal(2, volte);
        // (anche quando fallisce dopo, a compito gia' partito)
        var rotto = new TaskCompletionSource<string>();
        int giri = 0;
        var d2 = new DecisoUnaVolta<string>(_ => ++giri == 1 ? rotto.Task : Task.FromResult("bene"), TimeSpan.FromMinutes(2));
        var primo = d2.Per("x");
        Assert.Same(primo, d2.Per("x"));             // finche' non si sa, e' la stessa
        rotto.SetException(new InvalidOperationException("rotto"));
        Assert.Equal("bene", d2.Per("x").Result);
    }

    /// <summary>Mentre la prima decisione e' ancora in corso, chi chiede la stessa cosa aspetta la stessa: non ne parte un'altra.</summary>
    [Fact]
    public void MentreSiDecide_ChiChiedeLaStessaCosaAspettaLaStessa()
    {
        var lenta = new TaskCompletionSource<string?>();
        int volte = 0;
        var d = new DecisoUnaVolta<string?>(_ => { volte++; return lenta.Task; }, TimeSpan.FromMinutes(2));
        var a = d.Per("ospedale"); var b = d.Per("ospedale");
        Assert.Same(a, b);
        Assert.False(a.IsCompleted);
        lenta.SetResult("eccolo");
        Assert.Equal("eccolo", b.Result);
        Assert.Equal(1, volte);
    }

    [Fact]
    public void DaTantiFiliInsieme_UnaDecisionePerDomanda()
    {
        int volte = 0;
        var d = new DecisoUnaVolta<int>(domanda => { Interlocked.Increment(ref volte); return Task.FromResult(domanda.Length); }, TimeSpan.FromMinutes(2), posti: 1000);
        Parallel.For(0, 2000, i => Assert.Equal(("parola" + i % 50).Length, d.Per("parola" + i % 50).Result));
        Assert.Equal(50, volte);
    }
}
