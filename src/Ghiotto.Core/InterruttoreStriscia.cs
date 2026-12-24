namespace Ghiotto.Core;

/// <summary>
/// Il tasto "Appunti" fa da interruttore: un clic apre la striscia delle cose copiate, un altro clic la richiude
/// (segnalato dall'utente il 23 dicembre: "se lo si ripreme non scompare il riquadro sotto").
/// Il guaio era questo: la striscia si chiude da sola appena si clicca fuori da lei, e anche il tasto "Appunti" e' fuori.
/// Cosi' il secondo clic la chiudeva quando il mouse andava giu' e la riapriva quando tornava su. Qui si ricorda che la
/// striscia e' stata chiusa proprio da quel clic: al rilascio non si fa piu' niente, e resta chiusa.
/// </summary>
public sealed class InterruttoreStriscia
{
    public enum Mossa { Niente, Apri, Chiudi }

    const long Attimo = 400;
    long chiusaDaFuori = long.MinValue / 2, premuto = long.MinValue / 2;

    /// <summary>La striscia si e' appena chiusa da sola perche' si e' cliccato fuori (ms = orologio in millisecondi).</summary>
    public void ChiusaDaFuori(long ms) => chiusaDaFuori = ms;

    /// <summary>Il mouse va giu' sul tasto.</summary>
    public void Premuto(long ms) => premuto = ms;

    /// <summary>Il mouse torna su sul tasto: che cosa fare. Se la striscia si e' chiusa da sola da un attimo prima che il
    /// mouse andasse giu' fino a adesso, l'ha chiusa questo stesso clic (anche tenuto giu' a lungo, e in qualunque ordine
    /// Windows consegni le due notizie): non si riapre.</summary>
    public Mossa Rilasciato(bool aperta, long ms)
    {
        if (aperta) return Mossa.Chiudi;
        var giu = ms - premuto is >= 0 and <= 30_000 ? premuto : ms;      // (senza la notizia del mouse giu': conta il rilascio)
        return chiusaDaFuori >= giu - Attimo && chiusaDaFuori <= ms ? Mossa.Niente : Mossa.Apri;
    }
}
