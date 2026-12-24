using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>"...oppure una parola che c'e' dentro" -> "ricevuta": e' una parola come un'altra (c'e' la mail "Ricevuta Enel").
/// Prima: silenzio; detta col nome: "Scusa, non ho capito".</summary>
public class Notte1_mailfile_11_ParolaRicevutaIgnorata
{
    static (Simulatore s, ComputerFinto pc) Casa()
    {
        var s = new Simulatore();                 // classificatore vero, posta finta (3 mail di PayPal)
        var pc = new ComputerFinto(); s.Cervello.Computer = pc;
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        return (s, pc);
    }
    static string Tutto(Simulatore s, ComputerFinto pc) => "\n" + s + "\n  posta: " + string.Join(" | ", s.Posta.Cercate) + "\n  pc: " + string.Join(" | ", pc.Chiesti);

    [Theory]
    [InlineData("ricevuta", false)]
    [InlineData("Ghiotto, ricevuta", true)]
    public void Restringi_LaParolaRicevuta(string risposta, bool wake)
    {
        var (s, pc) = Casa(); using var _ = s;
        s.Dice("Ehi Ghiotto, cerca le mail di paypal");
        s.Dice("sì", wake: false);
        Assert.StartsWith("Dimmi pure", s.UltimaRisposta);
        s.Dice(risposta, wake: wake);
        var l = s.Azioni.Last(a => a.Mail != null).Mail!;
        Assert.True(l.Count == 1 && l[0].Oggetto == "Ricevuta Enel", Tutto(s, pc));
    }
}

/// <summary>"cerca zzzqqq" (non c'e' ne' nel computer ne' nella posta): il computer va interrogato UNA volta sola (prima due).</summary>
public class Notte1_mailfile_12_RicercaDoppiaNelComputer
{
    static (Simulatore s, ComputerFinto pc) Casa()
    {
        var s = new Simulatore();
        var pc = new ComputerFinto(); s.Cervello.Computer = pc;
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        return (s, pc);
    }
    static string Tutto(Simulatore s, ComputerFinto pc) => "\n" + s + "\n  posta: " + string.Join(" | ", s.Posta.Cercate) + "\n  pc: " + string.Join(" | ", pc.Chiesti);

    [Theory]
    [InlineData("Ehi Ghiotto, cerca zzzqqq")]
    [InlineData("Ehi Ghiotto, trova la patente")]
    public void UnaSolaRicerca(string frase)
    {
        var (s, pc) = Casa(); using var _ = s;
        s.Dice(frase);
        Assert.True(pc.Chiesti.Count == 1, Tutto(s, pc));
    }
}

/// <summary>Scelte sull'elenco dei file che si perdevano: "la terza" -> "ce ne sono solo 2" -> "la seconda" (silenzio);
/// "no, la seconda" (prendeva solo il no); scritto, aperta una, "la prima" (la cercava nel computer come fosse un nome e toglieva l'elenco).</summary>
public class Notte1_mailfile_13_ScelteSullElencoFilePerse
{
    static (Simulatore s, ComputerFinto pc) Casa()
    {
        var s = new Simulatore();
        var pc = new ComputerFinto(); s.Cervello.Computer = pc;
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        return (s, pc);
    }
    static string Tutto(Simulatore s, ComputerFinto pc) => "\n" + s + "\n  posta: " + string.Join(" | ", s.Posta.Cercate) + "\n  pc: " + string.Join(" | ", pc.Chiesti);

    [Fact]
    public void FuoriLista_PoiLaSeconda()
    {
        var (s, pc) = Casa(); using var _ = s;
        s.Dice("Ehi Ghiotto, cerca la bolletta");
        // (dopo l'elenco non c'e' una domanda aperta: a voce la scelta si dice col nome)
        s.Dice("Ghiotto, la terza");
        Assert.Equal("Nella lista ce ne sono solo 2.", s.UltimaRisposta);
        s.Dice("la seconda", wake: false);              // ora ha chiesto lui: la risposta vale anche senza nome
        Assert.True(s.Azioni.Any(a => a.Azione == Azione.Apri && a.Dato!.EndsWith("ottobre 2026.pdf")), Tutto(s, pc));
    }

    [Fact]
    public void Scritto_FuoriLista_PoiLaSeconda()
    {
        var (s, pc) = Casa(); using var _ = s;
        s.Scrive("bolletta");
        s.Scrive("la terza");
        Assert.Equal("Nella lista ce ne sono solo 2.", s.UltimaRisposta);
        s.Scrive("la seconda");
        Assert.True(s.Azioni.Any(a => a.Azione == Azione.Apri && a.Dato!.EndsWith("ottobre 2026.pdf")), Tutto(s, pc));
        Assert.Single(pc.Chiesti);
    }

    [Theory]
    [InlineData("no la seconda")]
    [InlineData("no, la seconda")]
    public void NoLaSeconda(string risposta)
    {
        var (s, pc) = Casa(); using var _ = s;
        s.Dice("Ehi Ghiotto, cerca la bolletta");
        s.Dice("Ghiotto, " + risposta);                 // col nome: dopo l'elenco non c'e' una domanda aperta
        Assert.True(s.Azioni.Any(a => a.Azione == Azione.Apri && a.Dato!.EndsWith("ottobre 2026.pdf")), Tutto(s, pc));
    }

    [Theory]
    [InlineData("no la seconda")]
    [InlineData("no, la seconda")]
    public void Scritto_NoLaSeconda(string risposta)
    {
        var (s, pc) = Casa(); using var _ = s;
        s.Scrive("bolletta");
        s.Scrive(risposta);
        Assert.True(s.Azioni.Any(a => a.Azione == Azione.Apri && a.Dato!.EndsWith("ottobre 2026.pdf")), Tutto(s, pc));
        Assert.Single(pc.Chiesti);
    }

    [Fact]
    public void Scritto_ApertaUna_PoiUnAltra()
    {
        var (s, pc) = Casa(); using var _ = s;
        s.Scrive("foto di natale");
        s.Scrive("la seconda");
        Assert.True(s.Azioni.Any(a => a.Azione == Azione.Apri && a.Dato!.EndsWith("IMG_20251225_2.jpg")), Tutto(s, pc));
        s.Scrive("la prima");
        Assert.True(!pc.Chiesti.Contains("la prima") && s.Azioni.Any(a => a.Azione == Azione.Apri && a.Dato!.EndsWith("IMG_20251225_1.jpg")), Tutto(s, pc));
    }
}

/// <summary>Chiamato nel secondo e mezzo prima del pisolino: rispondeva "Dimmi!" e poi si addormentava e spariva lo stesso.</summary>
public class Notte1_statiChiamatoPrimaDelPisolinoTests
{
    [Theory]
    [InlineData("clic")]
    [InlineData("voce")]
    public void ADopo_ESubitoLoRichiama_NonDeveSparire(string come)
    {
        using var s = new Simulatore();
        TaskCompletionSource? primaDelPisolino = null;
        // il secondo e mezzo tra "Va bene, a dopo!" e il pisolino dura davvero (nel simulatore di solito e' subito)
        s.Attesa = t => t < TimeSpan.FromSeconds(8) ? (primaDelPisolino = new TaskCompletionSource()).Task : Task.CompletedTask;
        s.Conv.Sentito("Ghiotto che ore sono", true, false);
        Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
        s.Adesso = s.Adesso.AddSeconds(3);
        s.Conv.Sentito("no", false, false);
        Assert.Equal("Va bene, a dopo!", s.UltimaRisposta);
        Assert.NotNull(primaDelPisolino);                              // sta aspettando il secondo e mezzo
        s.Adesso = s.Adesso.AddSeconds(1);
        if (come == "clic") s.Conv.Saluta().Wait(); else s.Conv.Sentito("Ghiotto", true, false);
        Assert.Equal("Dimmi!", s.UltimaRisposta);
        s.Adesso = s.Adesso.AddSeconds(0.5);
        primaDelPisolino!.SetResult();                                 // passa il secondo e mezzo
        s.Conv.Finito().Wait();
        Assert.True(!s.Nascosto && s.Modo == ModoAscolto.Comando,
            $"l'ha appena chiamato ({come}) e ha risposto 'Dimmi!', ma mezzo secondo dopo: nascosto={s.Nascosto}, modo={s.Modo}\n" + s);
    }
}

/// <summary>Due cicli di "toc toc" insieme: il primo promemoria confermato pochi secondi prima che parta il secondo.</summary>
public class Notte1_statiDoppioBussareTests
{
    [Fact]
    public void ConfermaIlPrimo_ParteIlSecondo_BussaOgniOttoSecondiNonIlDoppio()
    {
        using var s = new Simulatore();
        var attese = new List<(DateTime quando, TaskCompletionSource t)>();
        s.Attesa = d =>
        {
            if (d < TimeSpan.FromSeconds(8)) return Task.CompletedTask;
            var t = new TaskCompletionSource(); attese.Add((s.Adesso + d, t)); return t.Task;
        };
        void Passa(int secondi)
        {
            for (int i = 0; i < secondi; i++)
            {
                s.Adesso = s.Adesso.AddSeconds(1);
                foreach (var x in attese.Where(x => x.quando <= s.Adesso).ToList()) { attese.Remove(x); x.t.SetResult(); }
                s.Conv.Tick(); s.Conv.Finito().Wait();
            }
        }
        var dentista = new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.AddMinutes(30), Avvisato = true };
        var farmacia = new Appuntamento { Titolo = "farmacia", Inizio = s.Adesso.AddMinutes(30).AddSeconds(30), Avvisato = false };
        s.Arch.Salva(dentista); s.Arch.Salva(farmacia);
        _ = s.Conv.Promemoria(new EventoPromemoria(dentista, s.Cervello.TestoPromemoria(dentista, s.Adesso), false));
        Passa(27);
        s.Dice("ho capito");                                           // conferma il dentista
        Assert.False(s.Conv.PromemoriaInCorso);
        Passa(3);                                                      // 3 secondi dopo scatta il promemoria della farmacia
        farmacia.Avvisato = true; s.Arch.Salva(farmacia);
        _ = s.Conv.Promemoria(new EventoPromemoria(farmacia, s.Cervello.TestoPromemoria(farmacia, s.Adesso), false));
        int prima = s.Registro.Count(r => r == "[toc toc]");
        Passa(80);
        int bussate = s.Registro.Count(r => r == "[toc toc]") - prima;
        Assert.True(bussate <= 10, $"in 80 secondi ha bussato {bussate} volte (una ogni 8 secondi sarebbero 10)");
    }
}

public class Notte1_appwpf_ScriveMentreSiNascondeTests
{
    /// <summary>Mentre dice "Va bene, mi nascondo..." il papa' scrive un comando e preme Invio (Controllo: gatto.Scritto -> conv.Scritto, non atteso).
    /// La risposta nuova lo fa ricomparire: il "nasconditi" di prima non deve piu' nasconderlo.</summary>
    /// (Gira in Task.Run: la risposta scritta resta in coda dietro la frase in corso e riparte "dopo"; sul filo dei test di xUnit
    /// quel "dopo" aspetterebbe un filo libero mentre questo test lo aspetta fermo: con altre tre classi fatte cosi' la suite si blocca.)
    [Fact]
    public void ScriveMentreSiStaNascondendo_NonSiNascondeDopoEssereRicomparso() => Task.Run(() =>
    {
        using var s = new Simulatore();
        Task? scritto = null;
        s.MentreParla(_ => { scritto = s.Conv.Scritto("che ore sono"); return ""; });
        s.Dice("Ehi Ghiotto, nasconditi", wake: true);
        scritto!.Wait(); s.Conv.Finito().Wait();
        Assert.Contains("Sono le", s.UltimaRisposta);
        int ricompare = s.Registro.FindLastIndex(x => x == "[ricompare]"), nasconde = s.Registro.FindLastIndex(x => x == "[Nascondi]");
        Assert.True(nasconde < ricompare, "sullo schermo: ricompare e poi si nasconde, mentre risponde\n" + s);
    }).GetAwaiter().GetResult();
}
