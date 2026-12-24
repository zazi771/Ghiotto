using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>Clic sul gatto mentre parla (sta leggendo un elenco): si zittisce subito, non dice "Dimmi!", e ascolta.</summary>
public class ClicZittisceTests
{
    [Fact]
    public void ClicMentreParla_SmetteENonSaluta()
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 10, 0, 0));
        s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(10), PreavvisoMin = 30 });
        s.MentreParlaFa(() => s.Conv.Saluta().Wait());
        s.Dice("Ehi Ghiotto, che impegni ho domani", wake: true);
        Assert.Contains(s.Log, l => l.Contains("clic sul gatto mentre parlava"));
        Assert.Contains(s.Log, l => l.Contains("interrotto mentre parlava"));
        Assert.DoesNotContain(s.Detto, d => d.StartsWith("Dimmi") || d.StartsWith("Eccomi"));
        Assert.False(s.Nascosto);
        // dopo il clic ascolta: una richiesta senza nome vale
        s.Dice("che impegni ho domani", wake: false);
        Assert.Contains("dentista", s.UltimaRisposta);
    }

    [Fact]
    public void ClicQuandoNonParla_SalutaComePrima()
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 10, 0, 0));
        s.Conv.Saluta().Wait(); s.Conv.Finito().Wait();
        Assert.Contains(s.Detto, d => d.StartsWith("Dimmi") || d.StartsWith("Eccomi"));
    }
}

/// <summary>Dopo una ricerca con piu' risultati a voce dice solo "Ho trovato i seguenti risultati." (l'elenco e' sullo schermo).</summary>
public class VoceCortaDopoLaRicercaTests
{
    [Fact]
    public void PiuRisultati_AVoceSoloLaFraseCorta()
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 10, 0, 0));
        s.Cervello.Computer = new ComputerFinto();
        s.Scrive("bolletta");
        var r = s.Azioni.Last(a => a.File != null);
        Assert.True(r.File!.Count > 1);
        Assert.Equal("Ho trovato i seguenti risultati.", r.Voce);
        // nessuna domanda in sospeso: "aprila" non apre piu' la prima di nascosto, fa chiedere quale
        Assert.False(s.Cervello.AspettaRisposta);
        s.Dice("Ghiotto, aprila");
        Assert.Equal("Quale? Dimmi il numero.", s.UltimaRisposta);
        Assert.DoesNotContain(s.Azioni, a => a.Azione == Azione.Apri);
        s.Dice("la prima", wake: false);
        Assert.Contains("Ecco qua", s.UltimaRisposta);
    }
}
