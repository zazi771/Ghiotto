using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>Foto: "ricordamelo mezz'ora prima" -> "ricordamelo meno"; promemoria sempre 1 minuto prima;
/// "per gli appuntamenti di gennaio" -> "Di quale giorno?".</summary>
public class PreavvisoMeseTests
{
    [Theory]
    [InlineData("ricordamelo mezz'ora prima", 30)]
    [InlineData("ricordamelo mezzora prima", 30)]
    [InlineData("ricordamelo mezza ora prima", 30)]
    [InlineData("avvisami un quarto d'ora prima", 15)]
    [InlineData("avvisami un'ora e mezza prima", 90)]
    [InlineData("ricordamelo un'ora prima", 60)]
    [InlineData("ricordamelo 2 ore prima", 120)]
    [InlineData("ricordamelo 15 minuti prima", 15)]
    [InlineData("ricordamelo il giorno prima", 1440)]
    public void Anticipi(string frase, int minuti) => Assert.Equal(TimeSpan.FromMinutes(minuti), DataOra.Anticipo(frase));

    [Theory]
    [InlineData("ricordamelo meno prima")]
    [InlineData("ricordamelo poco prima")]
    [InlineData("vado dal dentista prima")]
    [InlineData("ricordamelo prima")]
    public void ParoleStrane_NonDiventanoUnMinuto(string frase) => Assert.Null(DataOra.Anticipo(frase));

    [Fact]
    public void AppuntamentoSegnato_PoiRicordameloMezzoraPrima_CambiaQuello()
    {
        using var s = new Simulatore();
        s.SegnaScritto("domani alle 12 dal dentista");
        Assert.Contains("mezz'ora prima", s.UltimaRisposta);                      // preavviso normale, non 1 minuto
        s.Scrive("ricordamelo un'ora prima");
        Assert.Contains("un'ora prima", s.UltimaRisposta);
        Assert.Equal(60, s.Arch.Tutti().Single().PreavvisoMin);
        Assert.Equal(30, s.Imp.PreavvisoMin);                                      // gli altri non cambiano
    }

    [Fact]
    public void RicordameloMeno_ChiedeQuantoPrima()
    {
        using var s = new Simulatore();
        s.SegnaScritto("domani alle 12 dal dentista");
        s.Dice("Ricordamelo meno", wake: true);
        Assert.Contains("Quanto tempo prima", s.UltimaRisposta);
        s.Dice("mezz'ora", wake: true);
        Assert.Contains("mezz'ora prima", s.UltimaRisposta);
        Assert.Equal(30, s.Arch.Tutti().Single().PreavvisoMin);
    }

    [Fact]
    public void SegnatoIlGiornoPrima_NonUnMinuto()
    {
        using var s = new Simulatore();
        s.Scrive("dopodomani alle 10 visita, ricordamelo il giorno prima");
        Assert.DoesNotContain("minut", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("Per gli appuntamenti di gennaio")]
    [InlineData("fammi vedere cosa ho a gennaio")]
    [InlineData("quali appuntamenti ho nel mese di gennaio")]
    [InlineData("gli impegni di gennaio 2027")]
    public void Mese_ConParoleDaImpegni(string frase)
    {
        using var s = new Simulatore();
        s.Scrive(frase);
        Assert.DoesNotContain("Di quale giorno", s.UltimaRisposta);
        Assert.Contains("gennaio", s.UltimaRisposta, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("ricordami di pagare la bolletta a gennaio")]
    [InlineData("mostrami le mail di gennaio")]
    public void Mese_ConAltro_NonELaListaDelMese(string frase) => Assert.Null(Periodo.SoloMese(frase));
}

public class PreavvisoVecchioTests
{
    [Fact]
    public void ImpostazioniVecchieAUnMinuto_TornanoAMezzora()
    {
        var f = Path.Combine(Path.GetTempPath(), "gh_imp_" + Guid.NewGuid() + ".json");
        File.WriteAllText(f, "{\"PreavvisoMin\": 1}");
        try
        {
            var i = Impostazioni.Carica(f);
            Assert.Equal(30, i.PreavvisoMin);
            Assert.True(i.Corretta);
            var j = Impostazioni.Carica(f);               // la seconda volta non si tocca piu'
            Assert.False(j.Corretta, File.ReadAllText(f));
            j.PreavvisoMin = 15; j.Salva();
            Assert.Equal(15, Impostazioni.Carica(f).PreavvisoMin);
        }
        finally { File.Delete(f); }
    }
}

public class PreavvisoMaiDiNascostoTests
{
    /// <summary>Il papa' non ha mai detto "prima": il preavviso di tutti non deve cambiare da solo.</summary>
    [Theory]
    [InlineData("ricordami del dentista")]
    [InlineData("ricordami la visita")]
    [InlineData("avvisami quando c'è il dentista")]
    [InlineData("ricordami di chiamare Mario")]
    [InlineData("domani alle 12 dal dentista")]
    [InlineData("ricordamelo")]
    [InlineData("avvisami")]
    public void FrasiSenzaPrima_NonCambianoIlPreavviso(string frase)
    {
        using var s = new Simulatore();
        s.Scrive(frase);
        s.Dice("sì", wake: true);
        Assert.Equal(30, s.Imp.PreavvisoMin);
        Assert.All(s.Arch.Tutti(), a => Assert.True(a.PreavvisoMin >= 10, s.ToString()));
    }
}
