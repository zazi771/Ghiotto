namespace Ghiotto.Core.Tests;

/// <summary>Chiesto dall'utente: "fammi vedere le mail" e "tutte le mail" le mostrano TUTTE; "le ultime" ne mostra 40.
/// Solo a chi ne cerca una senza dire quale ("cerca una mail") si chiede "Che mail cerchi?".</summary>
public class TutteLeMailELeUltimeTests
{
    static readonly DateTime Adesso = new(2026, 12, 23, 20, 30, 0);
    const string Restringi = " Se vuoi che restringa il campo dimmi mittente, destinatario o data indicativa.";

    /// <summary>(La posta finta del simulatore ha gia' tre mail sue: con 60 aggiunte sono 63.)</summary>
    static Simulatore Con(int quante = 60, bool chiamato = true)
    {
        var s = new Simulatore(Adesso);
        for (int i = 0; i < quante; i++) s.Posta.Aggiungi(Adesso.AddDays(-i * 9), i % 2 == 0 ? "Enel" : "Luigi Bianchi", "oggetto numero " + i);
        if (chiamato) s.Dice("ehi ghiotto");
        return s;
    }

    [Theory]
    [InlineData("fammi vedere le mail")]
    [InlineData("tutte le mail")]
    [InlineData("fammi vedere tutte le mail")]
    [InlineData("mostrami le mail")]
    [InlineData("mostrami tutte le email")]
    [InlineData("elenca le mail")]
    [InlineData("le mail")]
    [InlineData("mostrami la posta")]
    [InlineData("fammi vedere la posta")]
    [InlineData("apri la posta")]
    [InlineData("voglio vedere tutte le mie mail")]
    [InlineData("mi fai vedere le mail")]
    [InlineData("fammi un elenco delle mail")]             // "elenco" non e' una parola da cercare
    [InlineData("la lista delle mail")]
    [InlineData("vediamo le mail")]
    [InlineData("quante mail ho")]                         // quante: si contano tutte
    public void AVoce_LeMostraTutte(string frase)
    {
        using var s = Con();
        s.Dice(frase);
        Assert.Equal("Ho trovato 63 email, le vedi qui accanto. La più recente è di oggi." + Restringi, s.UltimaRisposta);
        Assert.Equal(63, s.Azioni[^1].Mail!.Count);
    }

    [Theory]
    [InlineData("fammi vedere le mail")]
    [InlineData("tutte le mail")]
    [InlineData("mail")]
    [InlineData("email")]
    [InlineData("posta")]
    public void Scritto_LeMostraTutte(string frase)
    {
        using var s = Con(chiamato: false);
        s.Scrive(frase);
        Assert.StartsWith("Ho trovato 63 email, le vedi qui accanto.", s.UltimaRisposta);
        Assert.Equal(63, s.Azioni[^1].Mail!.Count);
    }

    [Theory]
    [InlineData("le ultime mail")]
    [InlineData("fammi vedere le ultime mail")]
    [InlineData("leggimi le ultime mail")]
    [InlineData("le mail più recenti")]
    [InlineData("mi è arrivato qualcosa")]
    [InlineData("controlla la posta")]                     // (detta senza il nome non veniva capita)
    [InlineData("guarda se c'è posta")]
    [InlineData("controlla le mail")]
    // "le ultime" e basta, come l'ha chiesto l'utente ("se dico le ultime deve mostrarne 40")
    [InlineData("le ultime")]
    [InlineData("fammi vedere le ultime")]
    [InlineData("mostrami le ultime")]
    [InlineData("le più recenti")]
    [InlineData("le ultime arrivate")]
    [InlineData("fammi vedere le ultime arrivate")]
    public void LeUltime_NeMostraQuaranta(string frase)
    {
        using var s = Con();
        s.Dice(frase);
        Assert.Equal("Ecco le ultime 40 email, le vedi qui accanto. La più recente è di oggi." + Restringi, s.UltimaRisposta);
        var mail = s.Azioni[^1].Mail!;
        Assert.Equal(40, mail.Count);
        Assert.Equal(Adesso, mail[0].Data);                                                  // dalla piu' recente
        Assert.True(mail.Zip(mail.Skip(1), (a, b) => a.Data >= b.Data).All(x => x));
    }

    [Fact]
    public void LeUltime_Scritto_NeMostraQuaranta()
    {
        using var s = Con(chiamato: false);
        s.Scrive("le ultime mail");
        Assert.StartsWith("Ecco le ultime 40 email", s.UltimaRisposta);
        Assert.Equal(40, s.Azioni[^1].Mail!.Count);
    }

    [Fact]
    public void LeUltime_EBasta_Scritto_NeMostraQuaranta()
    {
        using var s = Con(chiamato: false);
        s.Scrive("le ultime");
        Assert.StartsWith("Ecco le ultime 40 email", s.UltimaRisposta);
        Assert.Equal(40, s.Azioni[^1].Mail!.Count);
    }

    /// <summary>"Le ultime 10", "le ultime dieci mail": il numero dice quante ne vuole vedere, non e' una parola da cercare
    /// (prima: "No, non trovo nessuna mail su dieci"). Senza numero sono 40.</summary>
    [Theory]
    [InlineData("le ultime 10 mail", 10)]
    [InlineData("le ultime dieci mail", 10)]
    [InlineData("le ultime 10", 10)]
    [InlineData("le ultime cinque", 5)]
    [InlineData("fammi vedere le ultime 5 mail", 5)]
    [InlineData("dammi le ultime venti", 20)]
    [InlineData("le ultime ventitre mail", 23)]
    [InlineData("le 5 ultime", 5)]
    [InlineData("le dieci mail più recenti", 10)]
    [InlineData("le ultime 2 mail", 2)]
    [InlineData("dammi le ultime 40", 40)]
    [InlineData("le ultime quaranta mail", 40)]
    [InlineData("fammi vedere le ultime 40 mail", 40)]
    public void LeUltimeConIlNumero_NeMostraQuelle(string frase, int quante)
    {
        using var s = Con();
        s.Dice(frase);
        Assert.Equal($"Ecco le ultime {quante} email, le vedi qui accanto. La più recente è di oggi." + Restringi, s.UltimaRisposta);
        var mail = s.Azioni[^1].Mail!;
        Assert.Equal(quante, mail.Count);
        Assert.Equal(Adesso, mail[0].Data);
        Assert.True(mail.Zip(mail.Skip(1), (a, b) => a.Data >= b.Data).All(x => x));
    }

    [Fact]
    public void LeUltimeConIlNumero_Scritto()
    {
        using var s = Con(chiamato: false);
        s.Scrive("le ultime 10");
        Assert.StartsWith("Ecco le ultime 10 email", s.UltimaRisposta);
        Assert.Equal(10, s.Azioni[^1].Mail!.Count);
    }

    [Fact]
    public void LeUltimeConIlNumero_DiQualcuno()
    {
        using var s = Con();
        s.Dice("le ultime tre mail di enel");
        Assert.StartsWith("Ecco le ultime 3 email su enel, le vedi qui accanto.", s.UltimaRisposta);
        var mail = s.Azioni[^1].Mail!;
        Assert.Equal(3, mail.Count);
        Assert.All(mail, m => Assert.Equal("Enel", m.Mittente));
    }

    /// <summary>Un numero piu' grande delle mail che ci sono: tutte, con la frase di sempre.</summary>
    [Theory]
    [InlineData("le ultime 100 mail")]
    [InlineData("le ultime cento mail")]
    public void LeUltimeConUnNumeroGrande_TutteQuelleCheCiSono(string frase)
    {
        using var s = Con();
        s.Dice(frase);
        Assert.StartsWith("Ho trovato 63 email, le vedi qui accanto.", s.UltimaRisposta);
        Assert.Equal(63, s.Azioni[^1].Mail!.Count);
    }

    /// <summary>Il numero conta solo attaccato a "ultime": "le ultime mail di Tre" cerca Tre (la ditta dei telefoni).</summary>
    [Fact]
    public void IlNumeroLontanoDaUltime_SiCerca()
    {
        using var s = Con();
        s.Posta.Aggiungi(Adesso.AddDays(-1), "Tre", "la tua fattura");
        s.Dice("le ultime mail di tre");
        var mail = s.Azioni[^1].Mail!;
        Assert.True(mail.Count == 1 && mail[0].Mittente == "Tre", s.UltimaRisposta);
    }

    /// <summary>"Le ultime due settimane" e' un periodo, non "le ultime due mail".</summary>
    [Fact]
    public void LeUltimeDueSettimane_SonoUnPeriodo()
    {
        using var s = Con();
        s.Dice("le mail delle ultime due settimane");
        Assert.StartsWith("Ho trovato 2 email nelle ultime 2 settimane, le vedi qui accanto.", s.UltimaRisposta);
        Assert.Equal(2, s.Azioni[^1].Mail!.Count);
    }

    /// <summary>Con un periodo: le ultime di quel periodo (prima, col periodo, "le ultime" si perdeva e uscivano tutte).</summary>
    [Theory]
    [InlineData("le ultime mail del 2026", 40)]
    [InlineData("le ultime 10 mail del 2026", 10)]
    [InlineData("le dieci mail più recenti del 2026", 10)]
    public void LeUltimeDiUnPeriodo(string frase, int quante)
    {
        using var s = Con();
        s.Dice(frase);
        Assert.StartsWith($"Ecco le ultime {quante} email nel 2026, le vedi qui accanto.", s.UltimaRisposta);
        var mail = s.Azioni[^1].Mail!;
        Assert.Equal(quante, mail.Count);
        Assert.All(mail, m => Assert.Equal(2026, m.Data.Year));
    }

    /// <summary>Senza "le ultime" un periodo le mostra tutte, come prima.</summary>
    [Fact]
    public void UnPeriodoSenzaLeUltime_Tutte()
    {
        using var s = Con();
        s.Dice("le mail del 2026");
        Assert.StartsWith("Ho trovato 42 email nel 2026, le vedi qui accanto.", s.UltimaRisposta);
    }

    /// <summary>"Le ultime" di un'altra cosa non sono le mail.</summary>
    [Theory]
    [InlineData("le ultime notizie")]
    [InlineData("le ultime foto")]
    [InlineData("le ultime parole famose")]
    public void LeUltimeDiUnAltraCosa_NonSonoLeMail(string frase)
    {
        using var s = Con();
        int prima = s.Posta.Cercate.Count;
        s.Dice(frase);
        Assert.True(s.Posta.Cercate.Count == prima && s.Azioni.All(r => r.Mail is not { Count: > 0 }), $"\"{frase}\" ha cercato nella posta\n{s}");
    }

    /// <summary>Se in tutto sono meno di 40 non c'e' niente da tagliare: la frase resta quella di sempre.</summary>
    [Fact]
    public void LeUltime_QuandoSonoPoche_TutteQuelleCheCiSono()
    {
        using var s = Con(quante: 12);
        s.Dice("le ultime mail");
        Assert.StartsWith("Ho trovato 15 email, le vedi qui accanto.", s.UltimaRisposta);
        Assert.Equal(15, s.Azioni[^1].Mail!.Count);
    }

    [Theory]
    [InlineData("cerca una mail")]
    [InlineData("trovami la mail")]
    [InlineData("leggi la mail")]
    [InlineData("sto cercando una mail")]
    [InlineData("mostrami le mail di")]                    // frase tagliata: il nome non si e' sentito
    public void ChiNeCercaUnaSenzaDireQuale_GlieloChiede(string frase)
    {
        using var s = Con();
        s.Dice(frase);
        Assert.Equal("Che mail cerchi? Dimmi chi l'ha mandata o di cosa parla. Oppure dimmi \"le ultime\".", s.UltimaRisposta);
    }

    [Fact]
    public void AllaDomandaCheMailCerchi_LeUltimeSonoQuaranta_TutteSonoTutte()
    {
        using var s = Con();
        s.Dice("cerca una mail").Dice("le ultime");
        Assert.StartsWith("Ecco le ultime 40 email", s.UltimaRisposta);
        Assert.Equal(40, s.Azioni[^1].Mail!.Count);
        using var s2 = Con();
        s2.Dice("cerca una mail").Dice("tutte");
        Assert.StartsWith("Ho trovato 63 email", s2.UltimaRisposta);
        Assert.Equal(63, s2.Azioni[^1].Mail!.Count);
    }

    /// <summary>"le ultime mail di enel": "ultime" non e' una parola da cercare (prima: "non trovo nessuna mail su ultime enel").</summary>
    [Fact]
    public void LeUltimeDiQualcuno_SonoLeSue_AlMassimoQuaranta()
    {
        using var s = Con();
        s.Dice("le ultime mail di enel");
        Assert.StartsWith("Ho trovato 30 email, le vedi qui accanto.", s.UltimaRisposta);       // sono 30 in tutto: niente da tagliare
        Assert.All(s.Azioni[^1].Mail!, m => Assert.Equal("Enel", m.Mittente));
        using var s2 = Con(quante: 120);
        s2.Dice("le ultime mail di enel");
        Assert.StartsWith("Ecco le ultime 40 email su enel, le vedi qui accanto.", s2.UltimaRisposta);
        Assert.Equal(40, s2.Azioni[^1].Mail!.Count);
        Assert.All(s2.Azioni[^1].Mail!, m => Assert.Equal("Enel", m.Mittente));
    }

    /// <summary>Con una parola o un periodo, senza "ultime", restano tutte quelle trovate.</summary>
    [Fact]
    public void ConUnaParolaOUnPeriodo_Tutte()
    {
        using var s = Con(quante: 120);
        s.Dice("fammi vedere tutte le mail di enel");
        Assert.StartsWith("Ho trovato 60 email, le vedi qui accanto.", s.UltimaRisposta);
        Assert.Equal(60, s.Azioni[^1].Mail!.Count);
    }

    /// <summary>Dopo un elenco, "le ultime" sono le 40 piu' recenti di quell'elenco.</summary>
    [Fact]
    public void DopoUnElenco_LeUltime_SonoLeQuarantaDiQuello()
    {
        using var s = Con(quante: 120);
        s.Dice("fammi vedere le mail di enel");
        Assert.Equal(60, s.Azioni[^1].Mail!.Count);
        s.Dice("le ultime");
        Assert.StartsWith("Ecco le ultime 40 email su enel", s.UltimaRisposta);
        Assert.Equal(40, s.Azioni[^1].Mail!.Count);
        Assert.All(s.Azioni[^1].Mail!, m => Assert.Equal("Enel", m.Mittente));
    }

    /// <summary>"mi e' arrivato qualcosa?" con un nome o un periodo: tutte quelle trovate, come prima.</summary>
    [Fact]
    public void PostaNuovaConUnNome_Tutte()
    {
        using var s = Con(quante: 120);
        s.Dice("mi ha scritto qualcuno dell'enel");
        Assert.Equal(60, s.Azioni[^1].Mail!.Count);
    }

    [Theory]
    [InlineData("fammi vedere le mail", true)]
    [InlineData("tutte le mail", true)]
    [InlineData("Ehi Ghiotto, mostrami tutta la posta", true)]
    [InlineData("posta", true)]
    [InlineData("quante mail ho?", true)]
    [InlineData("cerca una mail", false)]
    [InlineData("trovami la mail", false)]
    [InlineData("le ultime mail", false)]
    [InlineData("a che ora e mostrami le mail di", false)]
    [InlineData("mi è arrivato qualcosa?", false)]
    public void VuoleTutteLeMail_Regola(string frase, bool tutte) => Assert.Equal(tutte, Cervello.VuoleTutteLeMail(frase));

    /// <summary>Dopo "le ultime" si restringe su tutta la posta, non sulle sole 40.</summary>
    [Fact]
    public void DopoLeUltime_SiRestringeSuTutte()
    {
        using var s = Con(quante: 120);
        s.Dice("le ultime mail").Dice("enel").Dice("mittente");
        Assert.Equal(60, s.Azioni[^1].Mail!.Count);
    }
}
