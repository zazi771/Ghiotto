namespace Ghiotto.Core.Tests;

/// <summary>"Dimmi gli appuntamenti del 2027" (e di qualunque anno, passato o futuro): li elenca. Fino a cinque li dice tutti;
/// di piu' li mostra tutti nella finestra dei risultati e dice quanti sono e il primo.</summary>
public class ImpegniDellAnnoTests
{
    static readonly DateTime Adesso = new(2026, 12, 23, 20, 30, 0);

    static Simulatore Con(bool chiamato = true)
    {
        var s = new Simulatore(Adesso);
        s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = new DateTime(2027, 1, 12, 10, 0, 0) });
        s.Arch.Salva(new Appuntamento { Titolo = "oculista", Inizio = new DateTime(2027, 8, 20, 9, 0, 0) });
        s.Arch.Salva(new Appuntamento { Titolo = "notaio", Inizio = new DateTime(2026, 12, 28, 11, 0, 0) });
        s.Arch.Salva(new Appuntamento { Titolo = "cardiologo", Inizio = new DateTime(2025, 8, 20, 9, 0, 0) });
        s.Arch.Salva(new Appuntamento { Titolo = "commercialista", Inizio = new DateTime(2028, 3, 3, 9, 0, 0) });
        if (chiamato) s.Dice("ehi ghiotto");
        return s;
    }

    const string Del2027 = "Nel 2027 hai 2 impegni: 12 gennaio alle 10 dal dentista e 20 agosto alle 9 dall'oculista.";

    [Theory]
    [InlineData("dimmi appuntamenti del 2027")]
    [InlineData("dimmi gli appuntamenti del 2027")]
    [InlineData("che appuntamenti ho nel 2027")]
    [InlineData("quali appuntamenti ho nel 2027")]
    [InlineData("elencami gli appuntamenti del 2027")]
    [InlineData("fammi vedere gli appuntamenti del 2027")]
    [InlineData("dimmi tutti gli appuntamenti del 2027")]
    [InlineData("lista appuntamenti 2027")]
    [InlineData("che impegni ho l'anno prossimo")]
    [InlineData("appuntamenti dell'anno prossimo")]
    [InlineData("cosa ho in programma nel 2027")]
    public void AVoce_GliAppuntamentiDellAnno(string frase)
    {
        using var s = Con();
        s.Dice(frase);
        Assert.StartsWith(Del2027, s.UltimaRisposta);
    }

    [Theory]
    [InlineData("dimmi appuntamenti del 2027")]
    [InlineData("appuntamenti 2027")]
    [InlineData("impegni del 2027")]
    [InlineData("calendario 2027")]
    public void Scritto_GliAppuntamentiDellAnno(string frase)
    {
        using var s = Con(chiamato: false);
        s.Scrive(frase);
        Assert.StartsWith(Del2027, s.UltimaRisposta);
    }

    [Theory]
    [InlineData("dimmi appuntamenti del 2028", "Nel 2028 hai un impegno: 3 marzo alle 9 dal commercialista.")]
    [InlineData("che appuntamenti ho quest'anno", "Nel 2026 hai un impegno: 28 dicembre alle 11 dal notaio.")]
    [InlineData("impegni del 2026", "Nel 2026 hai un impegno: 28 dicembre alle 11 dal notaio.")]
    [InlineData("dimmi appuntamenti del 2025", "Nel 2025 avevi un impegno: 20 agosto alle 9 dal cardiologo.")]
    [InlineData("che appuntamenti avevo l'anno scorso", "Nel 2025 avevi un impegno: 20 agosto alle 9 dal cardiologo.")]
    [InlineData("dimmi gli impegni del 2030", "Nel 2030 non hai impegni.")]
    [InlineData("dimmi gli impegni del 2024", "Nel 2024 non avevi impegni.")]
    public void QualunqueAnno_PassatoOFuturo(string frase, string attesa)
    {
        using var s = Con();
        s.Dice(frase);
        Assert.StartsWith(attesa, s.UltimaRisposta);
    }

    /// <summary>Con un mese o un giorno non e' "tutto l'anno"; senza anno resta com'era.</summary>
    [Theory]
    [InlineData("appuntamenti di gennaio 2027", "A gennaio 2027 hai un impegno")]
    [InlineData("appuntamenti del 12 gennaio 2027", "Martedì 12 gennaio 2027 hai un impegno")]
    [InlineData("dimmi tutti gli appuntamenti", "Il prossimo è lunedì 28 dicembre alle 11")]
    [InlineData("quando sono andato dal cardiologo nel 2025", "Era mercoledì 20 agosto 2025")]
    public void ConUnMeseOUnGiorno_OSenzaAnno_RestaComEra(string frase, string inizio)
    {
        using var s = Con();
        s.Dice(frase);
        Assert.StartsWith(inizio, s.UltimaRisposta);
    }

    [Fact]
    public void Tanti_LiElencaTuttiNellaFinestra_ESiScelgonoColNumero()
    {
        using var s = new Simulatore(Adesso);
        for (int i = 1; i <= 8; i++) s.Arch.Salva(new Appuntamento { Titolo = i % 2 == 0 ? "dentista" : "oculista", Inizio = new DateTime(2027, i, 10 + i, 9 + i, 0, 0) });
        s.Dice("ehi ghiotto").Dice("dimmi gli appuntamenti del 2027");
        Assert.Equal("Nel 2027 hai 8 impegni, li vedi qui accanto. Il primo è lunedì 11 gennaio 2027 alle 10, dall'oculista.", s.UltimaRisposta);
        var r = s.Azioni[^1];
        Assert.Equal(8, r.Appuntamenti!.Count);
        Assert.Equal("2027", r.AppuntamentiCercati);
        Assert.Equal(Enumerable.Range(1, 8), r.Appuntamenti.Select(a => a.Inizio.Month));      // tutti, in ordine di data
        s.Dice("il terzo");
        Assert.StartsWith("Sabato 13 marzo 2027 a mezzogiorno devi andare dall'oculista.", s.UltimaRisposta);
    }

    [Fact]
    public void QuelliCheSiRipetono_UnaRigaSola_EDettiUnaVolta()
    {
        using var s = new Simulatore(Adesso);
        for (int i = 1; i <= 8; i++) s.Arch.Salva(new Appuntamento { Titolo = i % 2 == 0 ? "dentista" : "oculista", Inizio = new DateTime(2027, i, 10 + i, 9 + i, 0, 0) });
        s.Dice("ehi ghiotto").Dice("segna ginnastica ogni lunedì alle 9").Dice("sì");
        s.Dice("dimmi gli appuntamenti del 2027");
        Assert.Equal("Nel 2027 hai 8 impegni, li vedi qui accanto. Il primo è lunedì 11 gennaio 2027 alle 10, dall'oculista. E poi ogni lunedì alle 9 la ginnastica.", s.UltimaRisposta);
        var righe = s.Azioni[^1].Appuntamenti!;
        Assert.Equal(9, righe.Count);                                         // otto da soli + una riga per la ginnastica
        Assert.Single(righe, a => a.Titolo == "ginnastica");
        s.Dice("il secondo");
        Assert.StartsWith("Lunedì 11 gennaio 2027 alle 10 devi andare dall'oculista.", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("gli appuntamenti del 2027", 2027)]
    [InlineData("che impegni ho quest'anno", 2026)]
    [InlineData("l'anno prossimo che impegni ho", 2027)]
    [InlineData("impegni dell'anno scorso", 2025)]
    [InlineData("appuntamenti di gennaio 2027", null)]
    [InlineData("appuntamenti del 12 gennaio 2027", null)]
    [InlineData("appuntamenti di domani", null)]
    [InlineData("dal 2025 al 2027", null)]
    public void LAnnoDetto(string frase, int? anno) => Assert.Equal(anno, Cervello.AnnoDegliImpegni(frase, Adesso));
}
