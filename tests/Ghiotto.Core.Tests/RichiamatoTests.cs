using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// Richiamato con Alt+Spazio o dall'icona vicino all'orologio (deciso dall'utente il 23 dicembre: «Si alza e dice «Eccomi!»»):
/// non compare piu' addormentato ad aspettare un clic o il nome, ma si alza da solo e saluta come dopo un clic sul gatto, poi
/// ascolta come sempre (30 secondi senza sentire niente e torna a dormire). Se sta gia' parlando o pensando, se un
/// promemoria bussa o c'e' una sua domanda aperta, ricompare e basta: niente secondo saluto.
/// (La finestra che ricompare, la barra e la tastiera sono dell'app: qui quello che decide la conversazione.)
/// </summary>
public class RichiamatoTests
{
    /// <summary>La frase che diceva prima di tornare a dormire: tolta dall'utente il 23 dicembre ("e' fastidiosa, fallo semplicemente
    /// sparire dopo 30 secondi"). Qui solo per controllare che non la dica piu'.</summary>
    const string Torno = "Immagino tu non abbia più bisogno di me al momento, torno a dormire. Se ti servo chiamami.";
    static string Tutto(Simulatore s) => "\n" + s + "\n--- log\n" + string.Join("\n", s.Log.TakeLast(8));

    /// <summary>L'app lo rimette sullo schermo e avvisa la conversazione.</summary>
    static void Richiama(Simulatore s) { s.Imp.GattoVisibile = true; s.Conv.Richiamato().Wait(); s.Conv.Finito().Wait(); }

    /// <summary>Tornato a dormire da solo (30 secondi di silenzio) e sparito.</summary>
    static Simulatore Sparito()
    {
        var s = new Simulatore();
        s.Dice("Ehi Ghiotto, che ore sono?", wake: true);
        int detto = s.Detto.Count;
        s.Passano(40);
        Assert.True(s.Nascosto && s.Dorme && s.Detto.Count == detto && !s.Detto.Contains(Torno), Tutto(s));
        return s;
    }

    [Fact]
    public void Richiamato_SiAlzaESalutaDaSolo()
    {
        using var s = Sparito();
        int detto = s.Detto.Count;
        Assert.True(s.Conv.RichiamatoSaluta);                       // (l'app lo fa comparire sdraiato e alzarsi da solo)
        Richiama(s);
        Assert.True(s.Detto.Count == detto + 1 && s.UltimaRisposta == "Dimmi!" && !s.Dorme && !s.Nascosto && s.Modo == ModoAscolto.Comando, Tutto(s));
        Assert.Contains("UTENTE: richiamato (Alt+Spazio o icona)", s.Log);
    }

    /// <summary>Lo stesso se lo avevano nascosto a mano (Alt+Spazio) o se si era nascosto con "nasconditi".</summary>
    [Theory]
    [InlineData("a mano")] [InlineData("nasconditi")] [InlineData("a dopo")]
    public void Richiamato_DopoOgniModoDiSparire_Saluta(string come)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, che ore sono?", wake: true);
        s.Passano(5);
        if (come == "a mano") { s.Imp.GattoVisibile = false; s.Conv.Nascosto(); s.Conv.Finito().Wait(); }
        else if (come == "nasconditi") s.Dice("Ghiotto, nasconditi", wake: true);
        else { s.Dice("no", wake: false); s.Passano(10); }
        Assert.True(s.Nascosto, Tutto(s));
        s.Passano(20);
        int detto = s.Detto.Count;
        Richiama(s);
        Assert.True(s.Detto.Count == detto + 1 && s.UltimaRisposta == "Dimmi!" && !s.Dorme && !s.Nascosto, Tutto(s));
    }

    /// <summary>Dopo il saluto si parla senza il nome, come dopo ogni altra sua frase.</summary>
    [Theory]
    [InlineData(2)] [InlineData(10)] [InlineData(29)]
    public void Richiamato_PoiSiParlaSenzaIlNome(int secondi)
    {
        using var s = Sparito();
        Richiama(s);
        s.Passano(secondi);
        s.Dice("che giorno è oggi", wake: false);
        Assert.True(s.UltimaRisposta == "Oggi è martedì 15 dicembre 2026. Ti serve altro?", Tutto(s));
    }

    /// <summary>Richiamato e poi nessuno dice niente: dopo 30 secondi si addormenta e sparisce di nuovo, senza dire niente.</summary>
    [Fact]
    public void Richiamato_PoiTrentaSecondiDiSilenzio_TornaADormire()
    {
        using var s = Sparito();
        Richiama(s);
        s.Passano(29);
        Assert.True(!s.Dorme && !s.Nascosto && s.UltimaRisposta == "Dimmi!", Tutto(s));
        s.Passano(1);
        Assert.True(s.UltimaRisposta == "Dimmi!" && s.Dorme && s.Nascosto && s.Modo == ModoAscolto.ParolaMagica && !s.Detto.Contains(Torno), Tutto(s));
        int detto = s.Detto.Count;
        s.Dice("che ore sono", wake: false);                       // da li' di nuovo solo il nome (o un altro richiamo)
        Assert.True(s.Detto.Count == detto, Tutto(s));
        Richiama(s);
        Assert.True(s.UltimaRisposta == "Dimmi!" && !s.Nascosto, Tutto(s));
    }

    /// <summary>Scrivere funziona subito dopo il richiamo, come sempre.</summary>
    [Fact]
    public void Richiamato_ScrivereFunziona()
    {
        using var s = Sparito();
        Richiama(s);
        s.Scrive("che ore sono");
        Assert.Contains("Sono le", s.UltimaRisposta);
    }

    /// <summary>Icona e tasto insieme (o due volte di fila): un saluto solo.</summary>
    [Fact]
    public void RichiamatoDueVolteDiFila_UnSalutoSolo()
    {
        using var s = Sparito();
        int detto = s.Detto.Count;
        Richiama(s);
        Richiama(s);
        s.Conv.Saluta().Wait(); s.Conv.Finito().Wait();            // ...e anche un clic subito dopo
        Assert.True(s.Detto.Count == detto + 1 && s.UltimaRisposta == "Dimmi!", Tutto(s));
    }

    /// <summary>Richiamato mentre sta parlando: ricompare e basta, continua la sua frase e non saluta una seconda volta.</summary>
    [Fact]
    public void RichiamatoMentreParla_NienteSecondoSaluto()
    {
        using var s = Sparito();
        int detto = s.Detto.Count;
        bool? saluterebbe = null;
        s.MentreParlaFa(() => { saluterebbe = s.Conv.RichiamatoSaluta; s.Conv.Richiamato().Wait(); });
        s.Dice("Ehi Ghiotto, che giorno è oggi", wake: true);
        Assert.False(saluterebbe);                                  // (l'app lo fa ricomparire com'e', seduto)
        Assert.True(s.Detto.Count == detto + 1 && s.UltimaRisposta == "Oggi è martedì 15 dicembre 2026. Ti serve altro?", Tutto(s));
        Assert.DoesNotContain("[interrotto]", s.Registro);
    }

    /// <summary>Richiamato con una sua domanda aperta: niente saluto, la domanda resta e la risposta senza il nome vale.</summary>
    [Fact]
    public void RichiamatoConUnaDomandaAperta_NienteSaluto_LaDomandaResta()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, segna il notaio domani alle 11", wake: true);
        Assert.EndsWith("giusto?", s.UltimaRisposta);
        s.Passano(5);
        int detto = s.Detto.Count;
        Assert.False(s.Conv.RichiamatoSaluta);
        Richiama(s);
        Assert.True(s.Detto.Count == detto && s.Cervello.AspettaRisposta, Tutto(s));
        s.Passano(10);
        s.Dice("sì", wake: false);
        Assert.Single(s.Arch.Tutti());
    }

    /// <summary>Richiamato mentre un promemoria bussa: niente saluto, il promemoria va avanti.</summary>
    [Fact]
    public void RichiamatoMentreBussaUnPromemoria_NienteSaluto()
    {
        using var s = new Simulatore();
        s.Attesa = t => t >= TimeSpan.FromSeconds(8) ? new TaskCompletionSource().Task : Task.CompletedTask;
        var a = new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.AddMinutes(30), Avvisato = true };
        s.Arch.Salva(a);
        _ = s.Conv.Promemoria(new EventoPromemoria(a, s.Cervello.TestoPromemoria(a, s.Adesso), false));
        s.Conv.Finito().Wait();
        int detto = s.Detto.Count;
        Assert.False(s.Conv.RichiamatoSaluta);
        Richiama(s);
        Assert.True(s.Detto.Count == detto && s.Conv.PromemoriaInCorso, Tutto(s));
        s.Dice("ho capito", wake: false);
        Assert.Equal("Bravo! Allora a dopo!", s.UltimaRisposta);
    }
}
