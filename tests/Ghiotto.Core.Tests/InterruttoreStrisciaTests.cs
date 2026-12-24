using Ghiotto.Core;
using Xunit;
using static Ghiotto.Core.InterruttoreStriscia;

namespace Ghiotto.Core.Tests;

/// <summary>Il tasto "Appunti" e' un interruttore (segnalato dall'utente il 23 dicembre: "se lo si ripreme non scompare il
/// riquadro sotto"). La striscia vera si chiude da sola quando si clicca fuori da lei: qui si rifa' quella sequenza.</summary>
public class InterruttoreStrisciaTests
{
    /// <summary>La striscia finta: si chiude da sola al mouse giu' fuori da lei, come quella vera.</summary>
    sealed class Striscia
    {
        public readonly InterruttoreStriscia I = new();
        public bool Aperta; public long Ora = 1_000_000;
        /// <summary>Un clic sul tasto "Appunti", tenuto giu' per "tenuto" millisecondi.</summary>
        public Striscia ClicSulTasto(int tenuto = 120, bool ruba = true, bool primaIlMouse = false, bool senzaMouseGiu = false)
        {
            // il mouse giu' sul gatto le toglie la finestra attiva: si chiude da sola (di solito un attimo PRIMA della notizia del mouse giu')
            void Ruba() { if (Aperta && ruba) { I.ChiusaDaFuori(Ora); Aperta = false; } }
            if (!primaIlMouse) Ruba();
            Ora += 8; if (!senzaMouseGiu) I.Premuto(Ora);
            if (primaIlMouse) { Ora += 5; Ruba(); }
            Ora += tenuto;
            var m = I.Rilasciato(Aperta, Ora);
            if (m == Mossa.Apri) Aperta = true; else if (m == Mossa.Chiudi) Aperta = false;
            return this;
        }
        public Striscia ClicAltrove() { if (Aperta) { I.ChiusaDaFuori(Ora); Aperta = false; } return this; }
        public Striscia Passano(int ms) { Ora += ms; return this; }
    }

    [Theory]
    [InlineData(60)] [InlineData(120)] [InlineData(450)] [InlineData(900)] [InlineData(3000)]
    public void UnClicApre_UnAltroChiude_EAvanti(int tenuto)
    {
        var s = new Striscia();
        for (int giro = 0; giro < 6; giro++)
        {
            s.ClicSulTasto(tenuto);
            Assert.True(s.Aperta == (giro % 2 == 0), $"giro {giro}, tenuto {tenuto} ms: aperta={s.Aperta}");
            s.Passano(giro * 700 + 50);
        }
    }

    [Theory]
    [InlineData(60, true, false)] [InlineData(900, true, false)] [InlineData(60, false, true)] [InlineData(200, false, true)]
    public void InQualunqueOrdineArrivinoLeNotizie(int tenuto, bool primaIlMouse, bool senzaMouseGiu)
    {
        var s = new Striscia();
        for (int giro = 0; giro < 6; giro++)
        {
            s.ClicSulTasto(tenuto, primaIlMouse: primaIlMouse, senzaMouseGiu: senzaMouseGiu);
            Assert.True(s.Aperta == (giro % 2 == 0), $"giro {giro}: aperta={s.Aperta}");
            s.Passano(1200);
        }
    }

    [Fact]
    public void DoppioClicVeloce_ApreEChiude()
    {
        var s = new Striscia();
        s.ClicSulTasto(40).Passano(60).ClicSulTasto(40);
        Assert.False(s.Aperta);
    }

    [Fact]
    public void ChiusaCliccandoAltrove_IlTastoLaRiapre()
    {
        var s = new Striscia();
        s.ClicSulTasto(); Assert.True(s.Aperta);
        s.Passano(2000).ClicAltrove(); Assert.False(s.Aperta);
        s.Passano(1500).ClicSulTasto(); Assert.True(s.Aperta);
        // anche subito dopo (mezzo secondo): e' un altro clic, la riapre
        s.Passano(900).ClicAltrove().Passano(500).ClicSulTasto();
        Assert.True(s.Aperta);
    }

    [Fact]
    public void SeIlClicNonLeToglieLaFinestraAttiva_SiChiudeLoStesso()
    {
        var s = new Striscia();
        s.ClicSulTasto(); Assert.True(s.Aperta);
        s.Passano(800).ClicSulTasto(ruba: false); Assert.False(s.Aperta);
        s.Passano(800).ClicSulTasto(ruba: false); Assert.True(s.Aperta);
    }

    [Fact]
    public void ChiusaColSuoTastoChiudi_IlTastoLaRiapre()
    {
        var s = new Striscia();
        s.ClicSulTasto(); s.Aperta = false;          // "Chiudi", Esc, o una cosa incollata: non e' un clic fuori
        s.Passano(100).ClicSulTasto();
        Assert.True(s.Aperta);
    }
}
