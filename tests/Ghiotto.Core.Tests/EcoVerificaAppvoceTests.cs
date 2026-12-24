using System.Reflection;
using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>Verifica delle ipotesi sull'eco (solo prove: il codice dell'app non e' toccato).
/// Ogni test FALLISCE se il difetto c'e'.</summary>
public class EcoVerificaAppvoceTests
{
    static (Simulatore s, ComputerFinto pc) Nuovo()
    {
        var s = new Simulatore();
        var pc = new ComputerFinto();
        s.Cervello.Computer = pc;
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        return (s, pc);
    }
    static string Tutto(Simulatore s, ComputerFinto pc) => "\n" + s + "\n--- posta: " + string.Join(" | ", s.Posta.Cercate)
        + "\n--- pc: " + string.Join(" | ", pc.Chiesti.Zip(pc.Filtri, (a, b) => a + "[" + b + "]")) + "\n--- modo " + s.Modo + ", dorme " + s.Dorme
        + ", ForseEco " + s.Cervello.ForseEco + "\n--- log: " + string.Join(" / ", s.Log.TakeLast(6));

    /// <summary>Come Simulatore.MentreParla ma la frase arriva NON marcata eco (il motore voce non l'ha riconosciuta come eco).</summary>
    static void MentreParlaNonEco(Simulatore s, string sentito)
    {
        var q = (Queue<Action<string>>)typeof(Simulatore).GetField("durante", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(s)!;
        q.Enqueue(_ => { s.Registro.Add("(mentre parla, NON eco) microfono: " + sentito); s.Conv.Sentito(sentito, false, eco: false); });
    }

    // ---------------------------------------------------------------- ipotesi 1
    // (ASCOLTO-30, deciso dall'utente il 23 dicembre: dopo il saluto e' in piedi e per 30 secondi ascolta tutto senza il nome,
    // quindi una frase detta a 20 secondi adesso la sente; a 30 secondi dice che torna a dormire e da li' senza il nome non
    // sente piu' niente. Prima qui i secondi erano 20, 100, 100, 130 e dopo il saluto non diceva nient'altro.)
    [Theory]
    [InlineData(30, "la bolletta della luce è arrivata ieri")]
    [InlineData(100, "la bolletta della luce è arrivata ieri")]
    [InlineData(100, "cerca il referto delle analisi")]
    [InlineData(130, "la bolletta della luce è arrivata ieri")]      // controllo: oltre i 120 s
    public void H1_DopoIlSaluto_UnaFraseSenzaNome_NonFaPartireRicerche(int dopoSecondi, string frase)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Conv.Saluta().Wait(); s.Conv.Finito().Wait();
            Assert.Equal("Dimmi!", s.UltimaRisposta);
            s.Passano(dopoSecondi);
            s.Dice(frase, wake: false);
            Assert.True(s.Posta.Cercate.Count == 0 && pc.Chiesti.Count == 0 && s.Detto.Count == 1 && s.Dorme && s.Nascosto, Tutto(s, pc));
        }
    }

    [Fact]
    public void H1_DopoIlSaluto_SeNessunoParla_TornaAlNomeESiAddormenta()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Conv.Saluta().Wait(); s.Conv.Finito().Wait();
            s.Passano(600);
            Assert.True(s.Modo == ModoAscolto.ParolaMagica && s.Dorme, Tutto(s, pc));
        }
    }

    // ---------------------------------------------------------------- ipotesi 2
    // Ghiotto ha detto: "...Se vuoi che restringa il campo dimmi mittente, destinatario o data indicativa."
    [Theory]
    [InlineData("o data indicatva")]
    [InlineData("data indicatia")]
    [InlineData("o data indi cativa")]
    [InlineData("destinatario o data indicatifa")]
    [InlineData("mittente destinatario o data")]
    [InlineData("o data indicativa")]                // controllo: 4 parole di fila uguali
    [InlineData("destinatario data indicativa")]         // controllo: somiglia
    public void H2_CodaDellaSuaVoce_NonMarcataEco_NonFaUnaRicerca(string coda)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
            Assert.EndsWith("destinatario o data indicativa.", s.UltimaRisposta);
            s.Passano(1);
            s.Eco(coda);
            Assert.True(s.Posta.Cercate.Count == 1 && s.Detto.Count == 1, Tutto(s, pc));
        }
    }

    // ---------------------------------------------------------------- ipotesi 3
    // (la frase B era, in tre casi su quattro, l'avviso del tasto acceso a barra vuota: l'utente l'ha tolto il 23 dicembre,
    // adesso li' non dice niente. Resta il saluto, che e' una frase nuova detta subito dopo la A come lo era quell'avviso)
    [Theory]
    [InlineData("mittente destinatario o data indicativa")]
    [InlineData("ho trovato 3 email le vedi qui accanto")]
    [InlineData("dimmi mittente destinatario")]
    [InlineData("vuoi che restringa il campo")]
    public void H3_EcoDellaFraseDiPrima_MentreDiceQuellaNuova_NonLoInterrompe(string ecoDiA)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Scrive("cerca le mail di paypal");                       // frase A
            Assert.Contains(MentreParla.Parole(ecoDiA).First(w => w.Length >= 4), MentreParla.Parole(s.Detto[0]));
            s.Passano(1);
            s.MentreParla(_ => ecoDiA);                                // l'eco di A arriva mentre dice B
            s.Conv.Saluta().Wait();
            s.Conv.Finito().Wait();
            Assert.True(s.Detto.Count == 2 && !s.Registro.Contains("[interrotto]"), Tutto(s, pc));
        }
    }

    /// <summary>...e il tasto acceso a barra vuota, subito dopo la frase A, non dice piu' niente (e toglie l'elenco delle mail).</summary>
    [Fact]
    public void H3_IlTastoABarraVuota_DopoLaFraseA_NonDiceNiente()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Scrive("cerca le mail di paypal");                       // frase A
            s.Passano(1);
            s.MentreParla(_ => "mittente destinatario o data indicativa");
            s.Cervello.FiltroCerca = "video"; s.Conv.FiltroCambiato().Wait();
            s.Conv.Finito().Wait();
            Assert.True(s.Detto.Count == 1 && s.Posta.Cercate.Count == 1, Tutto(s, pc));
        }
    }

    // ---------------------------------------------------------------- ipotesi 4
    [Theory]
    [InlineData("cerca le mail di paypal", "o trovato tre meil di pei pal le vedi qui a canto")]
    [InlineData("cerca le mail di paypal", "ho trovato tre mail le vedi qui")]
    [InlineData("cerca la bolletta", "la prima")]
    [InlineData("cerca la bolletta", "ho trovato due cose le vedi qui accanto")]   // controllo: 4 parole di fila
    public void H4_LaSuaVoceArrivataNonEco_MentreParla_NonFaNiente(string richiesta, string sentito)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, " + richiesta, wake: true);
            s.Passano(8);
            MentreParlaNonEco(s, sentito);
            s.Dice("Ehi Ghiotto, " + richiesta, wake: true);
            Assert.True(s.Detto.Count == 2 && s.Posta.Cercate.Count(x => x != "paypal") == 0 && pc.Chiesti.Count <= 2
                && !s.Azioni.Any(a => a.Azione == Azione.Apri), Tutto(s, pc));
        }
    }

    // ---------------------------------------------------------------- ipotesi 6
    [Theory]
    [InlineData("ospedale", "scusa capito ripeti")]
    [InlineData("ospedale", "scusa capito")]
    [InlineData("ospedale", "scusa o capito me lo ripeti")]
    [InlineData("ospedale", "scusa no capito ripeti")]
    // (voluto: le sue parole + un "si'" in piu' che lui non ha detto valgono come il si' del papa' detto sopra la sua voce)
    public void H6_FraseSospettaEco_NonValeComeRisposta(string scritto, string eco)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Scrive(scritto);
            foreach (var w in MentreParla.Parole(eco).Where(w => w.Length >= 5)) Assert.Contains(w, MentreParla.Parole(s.Detto[0]));
            s.Passano(1);
            s.Eco(eco);
            Assert.True(s.Detto.Count == 1 && !s.Nascosto && s.Azioni.All(a => a.Azione == Azione.Nessuna), Tutto(s, pc));
        }
    }
}
