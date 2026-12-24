using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

public class RevStatiDomandaPoiSalutoTests
{
    static Simulatore Nuovo()
    {
        var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        return s;
    }
    static string Tutto(Simulatore s) => "\n" + s + "\n--- log\n" + string.Join("\n", s.Log.TakeLast(10));

    [Fact]
    public void DomandaAperta_PoiEhiGhiotto_LaRispostaDeveValereAncora()
    {
        using var s = Nuovo();
        s.Dice("Ehi Ghiotto aggiungi un appuntamento domani", wake: true);
        Assert.Equal("Che appuntamento è?", s.UltimaRisposta);
        s.Passano(3);
        s.Dice("Ehi Ghiotto", wake: true);
        s.Passano(3);
        s.Dice("il dentista", wake: false);
        Assert.True(s.UltimaRisposta.Contains("dentista"), Tutto(s));
    }

    [Fact]
    public void VuoiCheLaApra_PoiEhiGhiotto_Si_DeveAprire()
    {
        using var s = Nuovo();
        s.Dice("Ehi Ghiotto cerca il referto", wake: true);     // una cosa sola: la domanda c'e'
        Assert.EndsWith("Vuoi che la apra?", s.UltimaRisposta);
        s.Passano(3);
        s.Dice("Ehi Ghiotto", wake: true);
        s.Passano(3);
        s.Dice("sì", wake: false);
        Assert.True(s.Azioni.Any(r => r.Azione == Azione.Apri), Tutto(s));
    }

    /// <summary>Con piu' cose trovate non c'e' nessuna domanda: "Ehi Ghiotto" e poi "si'" non aprono la prima.</summary>
    [Fact]
    public void ElencoDiPiuCose_PoiEhiGhiotto_Si_NonApreNiente()
    {
        using var s = Nuovo();
        s.Dice("Ehi Ghiotto cerca le foto di natale", wake: true);
        Assert.Contains("Ho trovato 3 cose", s.UltimaRisposta);
        Assert.DoesNotContain("Vuoi che la apra?", s.UltimaRisposta);
        s.Passano(3);
        s.Dice("Ehi Ghiotto", wake: true);
        s.Passano(3);
        s.Dice("sì", wake: false);
        Assert.True(!s.Azioni.Any(r => r.Azione == Azione.Apri), Tutto(s));
    }

    [Fact]
    public void DomandaAperta_PoiEhiGhiotto_Dopo15Secondi_NonDeveIgnorareENascondersi()
    {
        using var s = Nuovo();
        s.Dice("Ehi Ghiotto aggiungi un appuntamento domani", wake: true);
        s.Passano(3);
        s.Dice("Ehi Ghiotto", wake: true);
        s.Passano(15);
        int detto = s.Detto.Count;
        s.Dice("il dentista", wake: false);
        // (ASCOLTO-30: la domanda che fa adesso, "A che ora devi andare dal dentista?", aspetta 30 secondi; prima qui passavano
        // 40 secondi e doveva essere ancora visibile, perche' una domanda aperta aspettava senza limite)
        s.Passano(25);
        Assert.True(s.Detto.Count == detto + 1 && s.UltimaRisposta.Contains("dentista") && !s.Nascosto && !s.Dorme, "nascosto=" + s.Nascosto + Tutto(s));
        s.Passano(15);
        Assert.True(s.Dorme && s.Nascosto && s.Arch.Tutti().Count == 0, Tutto(s));
    }
}