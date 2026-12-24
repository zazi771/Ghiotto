using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>Il tasto sotto la barra acceso, spento o cambiato mentre nella barra c'e' una parola scritta e NON ancora mandata
/// (deciso dall'utente: "i filtri devono funzionare senza che prema Invio"). L'elenco provvisorio per quella parola lo rifa'
/// l'app; il cervello cambia solo il tasto, in silenzio, e NON rifa' la ricerca di prima.</summary>
public class FiltroSenzaInvioTests
{
    static (Simulatore s, ComputerFinto pc) Nuovo()
    {
        var s = new Simulatore();
        var pc = new ComputerFinto();
        s.Cervello.Computer = pc;
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        return (s, pc);
    }

    [Theory]
    [InlineData("foto")]
    [InlineData("video")]
    [InlineData("file")]
    [InlineData("email")]
    [InlineData("calendario")]
    public void ConLaParolaNellaBarra_IlTastoCambiaInSilenzio_ELaRicercaDiPrimaNonSiRifa(string tasto)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Scrive("bolletta");                              // una ricerca mandata con Invio: e' "la ricerca di prima"
            int cercate = pc.Chiesti.Count, dette = s.Detto.Count, posta = s.Posta.Cercate.Count;
            s.Conv.FiltroCambiato(tasto, barraVuota: false).Wait(); s.Conv.Finito().Wait();
            Assert.Equal(tasto, s.Cervello.FiltroCerca);       // il tasto vale gia'
            Assert.Equal(cercate, pc.Chiesti.Count);           // ma la ricerca di prima non si e' rifatta...
            Assert.Equal(posta, s.Posta.Cercate.Count);
            Assert.Equal(dette, s.Detto.Count);                // ...e Ghiotto non ha detto niente
        }
    }

    [Fact]
    public void AccesoFotoSenzaInvio_PoiInvio_CercaTraLeFoto()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Conv.FiltroCambiato("foto", barraVuota: false).Wait();
            s.Scrive("natale");
            Assert.Single(pc.Chiesti);
            Assert.Equal("foto", pc.Filtri[0]);
        }
    }

    [Fact]
    public void SpentoIlTastoSenzaInvio_PoiInvio_CercaDappertutto()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Conv.FiltroCambiato("foto", barraVuota: false).Wait();
            s.Scrive("natale");
            s.Conv.FiltroCambiato("", barraVuota: false).Wait(); s.Conv.Finito().Wait();
            Assert.Single(pc.Chiesti);                         // spegnere il tasto con una parola nella barra non rifa' "natale"
            s.Scrive("bolletta");
            Assert.Equal(2, pc.Chiesti.Count);
            Assert.Equal("", pc.Filtri[1]);
        }
    }

    [Fact]
    public void CambiatoDaFotoAVideoSenzaInvio_ValeLUltimo()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Conv.FiltroCambiato("foto", barraVuota: false).Wait();
            s.Conv.FiltroCambiato("video", barraVuota: false).Wait();
            s.Scrive("natale");
            Assert.Equal("video", pc.Filtri[^1]);
        }
    }

    // ------------------------------------------------------------ tasto Email: le mail mentre si scrive (senza Invio)
    [Fact]
    public void TastoEmail_MentreScrive_LeMailConQuelleParole_LaPiuRecenteInAlto()
    {
        var (s, _) = Nuovo();
        using (s)
        {
            var vecchia = s.Posta.Aggiungi(new DateTime(2026, 10, 3, 9, 0, 0), "Enel Energia", "La tua bolletta di ottobre");
            var nuova = s.Posta.Aggiungi(new DateTime(2026, 11, 4, 9, 0, 0), "Enel Energia", "La tua bolletta di novembre");
            s.Posta.Aggiungi(new DateTime(2026, 11, 6, 9, 0, 0), "Comune", "Avviso di pagamento");
            var l = s.Cervello.CercaMailScritte("bolletta");
            Assert.Equal(new[] { nuova, vecchia }, l);
            Assert.Empty(s.Cervello.CercaMailScritte("   "));
            Assert.Empty(s.Cervello.CercaMailScritte("zzzqqq"));
        }
    }

    [Fact]
    public void TastoEmail_MentreScrive_NonCambiaNienteNelCervello()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Posta.Aggiungi(new DateTime(2026, 11, 4, 9, 0, 0), "Enel Energia", "La tua bolletta di novembre");
            int dette = s.Detto.Count;
            Assert.Single(s.Cervello.CercaMailScritte("bolletta"));
            Assert.Equal(dette, s.Detto.Count);                // non ha detto niente
            Assert.False(s.Cervello.AspettaRisposta);          // non ha aperto nessuna domanda
            Assert.Equal("", s.Cervello.FiltroCerca);          // non ha toccato il tasto
            // l'elenco che il cervello conosce non e' quello provvisorio: "aprila" non apre una mail che lui non ha cercato
            s.Dice("Ehi Ghiotto, aprila", wake: true);
            Assert.DoesNotContain(s.Azioni, r => r.Azione == Azione.ApriMail);
            Assert.Empty(pc.Aperti);
        }
    }
}
