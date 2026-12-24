using Xunit;
namespace Ghiotto.Core.Tests;

/// <summary>Comandi scritti con errori di battitura: si capiscono lo stesso.</summary>
public class RefusiComandiTests
{
    static readonly DateTime Ora = new(2026, 12, 17, 15, 0, 0);

    [Theory]
    [InlineData("aggiugni appuntamento domani alle 12", Tipo.NuovoAppuntamento)]
    [InlineData("apuntamento dentista domani alle 5", Tipo.NuovoAppuntamento)]
    [InlineData("appuntamento dentista domani alle 5", Tipo.NuovoAppuntamento)]
    [InlineData("appuntamento con Luca venerdi alle 10", Tipo.NuovoAppuntamento)]
    [InlineData("agiungi apuntamento dal dentista lunedi alle 10", Tipo.NuovoAppuntamento)]
    [InlineData("aggiungi appuntamneto con Luca sabato alle 18", Tipo.NuovoAppuntamento)]
    [InlineData("ricordmi di chiamare Luca domani alle 9", Tipo.NuovoAppuntamento)]
    [InlineData("promemora per domani alle 8 pagare la bolletta", Tipo.NuovoAppuntamento)]
    [InlineData("cancela l'appuntamento di domani", Tipo.CancellaAppuntamento)]
    [InlineData("che impgni ho domani", Tipo.ImpegniDelGiorno)]
    [InlineData("impegni di dmani", Tipo.ImpegniDelGiorno)]
    [InlineData("appuntamento domani", Tipo.ImpegniDelGiorno)]
    [InlineData("appuntamento di domani alle 5", Tipo.ImpegniDelGiorno)]
    [InlineData("appuntamenti domani", Tipo.ImpegniDelGiorno)]
    [InlineData("cerca la mial di Luca", Tipo.CercaMail)]
    [InlineData("cerca le emial di Luca", Tipo.CercaMail)]
    [InlineData("nasconiti", Tipo.Nasconditi)]
    public void ComandoConRefuso_SiCapisce(string frase, Tipo atteso) => Assert.Equal(atteso, Interprete.Capisci(frase, Ora).Tipo);

    [Theory]
    [InlineData("cerca la mial di Luca")]
    [InlineData("cerca le emial di Luca")]
    public void MailScrittaMale_NonFinisceTraLeParoleDaCercare(string frase)
        => Assert.DoesNotContain("ial", Interprete.Capisci(frase, Ora).Argomento ?? "");
}
