using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>Una parola scritta nella barra non e' mai un saluto: o si cerca, o "non ho capito". (Col classificatore vero.)</summary>
public class ParoleScritteTests
{
    public static IEnumerable<object[]> Parole() => new[]
    {
        "leggi", "leggimi", "Leggimi", "leggimi tutto", "mario", "apri", "guarda", "senti", "allora", "dunque", "ecco", "prova", "test",
        "ospedale", "bolletta", "foto", "ricetta", "pensione", "inps", "medico", "vacanze", "musica", "word", "excel", "calcolatrice",
        "fattura", "contratto", "garanzia", "assicurazione", "banca", "poste", "enel", "telefono", "nipoti", "natale", "macchina",
        "istruzioni", "manuale", "elenco", "numeri", "documento", "lettera", "curriculum", "biglietto", "treno", "analisi", "esami",
        "hghj", "asdf", "qwerty", "aaa", "ok computer", "senti un po", "dai", "su", "forza", "vediamo", "aspetta", "un attimo",
    }.Select(p => new object[] { p });

    [Theory]
    [MemberData(nameof(Parole))]
    public void ParolaScritta_NonEUnSaluto(string parola)
    {
        foreach (var prima in new[] { null, "che appuntamenti ho domani", "che ore sono" })
        {
            using var s = new Simulatore();
            s.Cervello.Computer = new ComputerFinto();
            if (prima != null) s.Scrive(prima);
            s.Scrive(parola);
            Assert.DoesNotContain(s.UltimaRisposta, new[] { "Dimmi!", "Eccomi, dimmi pure.", "Sono qui!" });
            Assert.DoesNotContain("Come osi", s.UltimaRisposta);
        }
    }

    [Theory]
    [InlineData("sei scemo")] [InlineData("stupido gatto")] [InlineData("non capisci niente")]
    public void Insulti_NessunaRispostaSpeciale(string f)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.DoesNotContain("Come osi", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("che ore sono")] [InlineData("riappari")] [InlineData("domani alle 10 dentista")] [InlineData("ciao")]
    public void SenzaNome_ESenzaDomandaAperta_NonRisponde(string f)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, che ore sono", wake: true);
        s.Passano(3); s.Dice("no grazie", wake: false);     // chiude "Ti serve altro?"
        int detto = s.Detto.Count, app = s.Arch.Tutti().Count;
        s.Passano(5); s.Dice(f, wake: false);
        Assert.Equal(detto, s.Detto.Count);
        Assert.Equal(app, s.Arch.Tutti().Count);
    }
}
