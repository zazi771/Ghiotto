using Ghiotto.Core;
namespace Ghiotto.Core.Tests;

/// <summary>Giro 2, correzione 5: la sua voce risentita a 3-6 secondi con parole perse (parole sue non di fila) non e' una risposta.</summary>
public class Notte2_nomeecoEcoMailTests
{
    internal static Simulatore Casa(bool dentista = true)
    {
        var s = new Simulatore(); s.Cervello.Computer = new ComputerFinto();   // oggi: martedi' 15 dicembre 2026, ore 10
        if (dentista) s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = new DateTime(2026, 12, 16, 10, 0, 0) });
        return s;
    }
    internal static string Tutto(Simulatore s) => "\n" + s + "\n--- log:\n" + string.Join("\n", s.Log);

    [Theory]
    [InlineData(3)]
    [InlineData(6)]
    public void EccoLaMail_DueParoleSueRisentite_NonCercaNellaPosta(int dopo)
    {
        using var s = Casa();
        s.Dice("Ghiotto, cerca le mail di paypal", wake: true);
        s.Dice("apri la prima", wake: false);
        Assert.Equal("Ecco la mail. Ti serve altro?", s.UltimaRisposta);
        s.Passano(dopo);
        int cercate = s.Posta.Cercate.Count, detto = s.Detto.Count, tolti = s.RisultatiNascosti;
        s.Eco("mail serve");
        Assert.True(s.Posta.Cercate.Count == cercate && s.Detto.Count == detto && s.RisultatiNascosti == tolti,
            "cercate: " + string.Join(" | ", s.Posta.Cercate) + Tutto(s));
    }
}

public class Notte2_nomeecoEcoCheAppuntamentoTests
{
    [Theory]
    [InlineData("Che appuntamento è?", 3)]
    [InlineData("che appuntamento è", 6)]
    [InlineData("cheappuntamento è", 3)]
    [InlineData("che appuntamen è", 6)]
    public void LaDomandaRisentita_NonDiventaIlTitolo(string eco, int dopo)
    {
        using var s = Notte2_nomeecoEcoMailTests.Casa(dentista: false);
        s.Dice("Ghiotto, aggiungi appuntamento domani alle sette", wake: true);
        Assert.Equal("Che appuntamento è?", s.UltimaRisposta);
        s.Passano(dopo);
        int detto = s.Detto.Count;
        s.Eco(eco);
        Assert.True(s.Detto.Count == detto, "ha risposto alla sua stessa voce: " + s.UltimaRisposta + Notte2_nomeecoEcoMailTests.Tutto(s));
    }

    /// <summary>Dopo l'eco scartata la domanda resta aperta: il papa' risponde e l'appuntamento si segna col titolo giusto.</summary>
    [Fact]
    public void DopoLaDomandaRisentita_LaRispostaVeraValeAncora()
    {
        using var s = Notte2_nomeecoEcoMailTests.Casa(dentista: false);
        s.Dice("Ghiotto, aggiungi appuntamento domani alle sette", wake: true);
        s.Passano(3);
        s.Eco("che appuntamento è");
        s.Passano(2);
        s.Dice("il dentista", wake: false);
        Assert.Equal("Di mattina o di sera?", s.UltimaRisposta);
        s.Dice("di sera", wake: false);
        Assert.True(s.UltimaRisposta.Contains("dentista") && s.UltimaRisposta.EndsWith("giusto?"), s.UltimaRisposta + Notte2_nomeecoEcoMailTests.Tutto(s));
    }
}

public class Notte2_nomeecoEcoParoleSparseTests
{
    [Fact]
    public void GiornoPassato_ParoleSueSparse_NonFannoPerdereLAppuntamento()
    {
        using var s = Notte2_nomeecoEcoMailTests.Casa(dentista: false);
        s.Dice("Ghiotto, segna il notaio il 3 alle 11", wake: true);
        Assert.Equal("Siccome il 3 di questo mese è passato, immagino tu ti riferisca al 3 gennaio: domenica 3 gennaio 2027 alle 11 devi andare dal notaio, giusto?", s.UltimaRisposta);
        s.Passano(3);
        s.Eco("al gennaio");            // "...riferisca AL 3 GENNAIO, giusto?" con parole perse
        s.Passano(2);
        s.Dice("sì", wake: false);      // il papa' risponde alla domanda che ha sentito lui
        Assert.True(s.Arch.Tutti().Count == 1, "il sì del papa' non ha segnato il notaio" + Notte2_nomeecoEcoMailTests.Tutto(s));
    }

    [Fact]
    public void DiQualeGiornoCancello_ParoleSueSparse_NonDiceLOra()
    {
        using var s = Notte2_nomeecoEcoMailTests.Casa();
        s.Dice("Ghiotto, cancella tutto", wake: true);
        Assert.Equal("Di quale giorno cancello gli impegni?", s.UltimaRisposta);
        s.Passano(3);
        int detto = s.Detto.Count;
        s.Eco("giorno gli");
        Assert.True(s.Detto.Count == detto, "ha risposto alla sua stessa voce: " + s.UltimaRisposta + Notte2_nomeecoEcoMailTests.Tutto(s));
    }

    /// <summary>Gli altri pezzi a parole alterne del sondaggio: a 3 e 6 secondi non lo fanno parlare.</summary>
    [Theory]
    [InlineData("Ghiotto, cerca le mail di paypal", "campo dimmi", 3)]
    [InlineData("Ghiotto, cerca le mail di paypal", "vuoi il", 6)]
    [InlineData("Ghiotto, che impegni ho domani", "domani dentista", 3)]
    [InlineData("Ghiotto, che impegni ho domani", "serve ti", 6)]
    public void ParoleSueNonDiFila_NonLoFannoParlare(string richiesta, string eco, int dopo)
    {
        using var s = Notte2_nomeecoEcoMailTests.Casa();
        s.Dice(richiesta, wake: true);
        s.Passano(dopo);
        int detto = s.Detto.Count, cercate = s.Posta.Cercate.Count;
        s.Eco(eco);
        Assert.True(s.Detto.Count == detto && s.Posta.Cercate.Count == cercate, "ha risposto alla sua stessa voce: " + s.UltimaRisposta + Notte2_nomeecoEcoMailTests.Tutto(s));
    }

    /// <summary>Le risposte vere del papa' che riusano le sue parole valgono ancora.</summary>
    [Fact]
    public void GiustoDaSolo_ValeAncoraComeSi()
    {
        using var s = Notte2_nomeecoEcoMailTests.Casa(dentista: false);
        s.Dice("Ghiotto, segna il notaio il 3 alle 11", wake: true);
        s.Passano(3);
        s.Dice("giusto", wake: false);
        Assert.True(s.Arch.Tutti().Count == 1, Notte2_nomeecoEcoMailTests.Tutto(s));
    }

    [Fact]
    public void ServeAltro_NoDelPapa_ValeAncora()
    {
        using var s = Notte2_nomeecoEcoMailTests.Casa();
        s.Dice("Ghiotto, che impegni ho domani", wake: true);
        s.Passano(3);
        s.Dice("no", wake: false);
        Assert.Equal("Va bene, a dopo!", s.UltimaRisposta);
    }
}
