using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

// Oggi nel simulatore: martedi' 15 dicembre 2026, ore 10:00.

static class Notte1_4
{
    public static (Simulatore s, ComputerFinto pc) Casa()
    {
        var s = new Simulatore();                 // classificatore vero, posta finta (3 mail di PayPal)
        var pc = new ComputerFinto(); s.Cervello.Computer = pc;
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        return (s, pc);
    }
    public static string Tutto(Simulatore s, ComputerFinto pc) => "\n" + s + "\n  posta: " + string.Join(" | ", s.Posta.Cercate) + "\n  pc: " + string.Join(" | ", pc.Chiesti);

    public static (Simulatore s, ComputerFinto pc) Dopo(string frase, double secondi = 3)
    {
        var s = new Simulatore(); var pc = new ComputerFinto(); s.Cervello.Computer = pc;
        s.Arch.Salva(new Appuntamento { Titolo = "Oculista", Inizio = new DateTime(2026, 12, 16, 9, 0, 0) });
        s.Dice(frase); s.Passano(secondi);
        return (s, pc);
    }
    public static string Tutto(Simulatore s) => "\n" + s + "\n--- log\n" + string.Join("\n", s.Log.TakeLast(8));
}

/// <summary>Dopo la domanda del restringere il papa' chiede "di che parla?" o apre una mail: la domanda del restringere
/// e' finita. Prima restava aperta: mancava "Ti serve altro?", un "si'" faceva ripartire "Dimmi pure: il periodo...", e le parole che
/// Ghiotto stesso suggerisce (dimmi "apri la prima", "la seconda") non venivano ascoltate.</summary>
public class Notte1_mailfile_07_RestringiRestaApertoDopoLaRisposta
{
    [Theory]
    [InlineData("la seconda", "enel.eml")]
    [InlineData("apri la prima", "pagamento.eml")]
    [InlineData("aprila", "pagamento.eml")]
    public void DiCheParla_PoiLeParoleCheHaSuggerito(string risposta, string eml)
    {
        var (s, pc) = Notte1_4.Casa(); using var _ = s;
        s.Dice("Ehi Ghiotto, cerca le mail di paypal");
        s.Dice("di che parla", wake: false);
        Assert.Contains("\"la seconda\"", s.UltimaRisposta);
        s.Dice(risposta, wake: false);
        Assert.True(s.Azioni.Any(a => a.Azione == Azione.ApriMail && a.Dato == eml), Notte1_4.Tutto(s, pc) + "\n  log: " + string.Join(" // ", s.Log.TakeLast(3)));
    }

    /// <summary>Controllo: le stesse parole risentite SUBITO dal microfono sono la sua voce, non aprono niente; e il "no" lo congeda.</summary>
    [Fact]
    public void Controllo_DiCheParla_LaSuaVoceRisentitaNonApre_EIlNoCongeda()
    {
        var (s, pc) = Notte1_4.Casa(); using var _ = s;
        s.Dice("Ehi Ghiotto, cerca le mail di paypal");
        s.Dice("di che parla", wake: false);
        Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
        s.Eco("apri la prima");
        s.Eco("la seconda");
        Assert.DoesNotContain(s.Azioni, a => a.Azione == Azione.ApriMail);
        s.Dice("no", wake: false);
        Assert.Equal("Va bene, a dopo!", s.UltimaRisposta);
    }

    [Fact]
    public void DiCheParla_PoiSi_NonRiapreIlRestringere()
    {
        var (s, pc) = Notte1_4.Casa(); using var _ = s;
        s.Dice("Ehi Ghiotto, cerca le mail di paypal");
        s.Dice("di che parla", wake: false);
        s.Dice("sì", wake: false);
        Assert.DoesNotContain("il periodo", s.UltimaRisposta);
    }

    [Fact]
    public void ApertaLaMail_DiceTiServeAltro_EIlSiNonRiapreIlRestringere()
    {
        var (s, pc) = Notte1_4.Casa(); using var _ = s;
        s.Dice("Ehi Ghiotto, cerca le mail di paypal");
        s.Dice("la prima", wake: false);
        Assert.Contains(s.Azioni, a => a.Azione == Azione.ApriMail);
        Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
        s.Dice("sì", wake: false);
        Assert.DoesNotContain("il periodo", s.UltimaRisposta);
    }
}

/// <summary>"Che mail cerchi?" -> "Ghiotto, quelle di paypal": il nome non e' una parola da cercare.</summary>
public class Notte1_mailfile_08_IlNomeFinisceNellaRicerca
{
    [Theory]
    [InlineData("Ghiotto, quelle di paypal")]
    [InlineData("Ehi Ghiotto, di paypal")]
    public void CheMailCerchi_RispostaColNome(string risposta)
    {
        var (s, pc) = Notte1_4.Casa(); using var _ = s;
        s.Dice("Ehi Ghiotto, cerca la mail");
        Assert.StartsWith("Che mail cerchi?", s.UltimaRisposta);
        s.Dice(risposta);
        Assert.NotEmpty(s.Posta.Cercate);
        Assert.True(!s.Posta.Cercate.Any(q => q.Contains("ghiotto")) && !s.Azioni.Any(a => (a.MailCercata ?? "").Contains("ghiotto")), Notte1_4.Tutto(s, pc));
    }
}

/// <summary>"quest'anno" (con l'apostrofo), "l'ultimo mese", "l'ultima settimana" sono periodi, non parole da cercare.</summary>
public class Notte1_mailfile_09_PeriodiNonCapiti
{
    [Theory]
    [InlineData("Ehi Ghiotto, cerca le mail di quest'anno", "quest")]
    [InlineData("Ehi Ghiotto, cerca le mail dell'ultimo mese", "ultimo")]
    [InlineData("Ehi Ghiotto, cerca le mail dell'ultima settimana", "ultima")]
    [InlineData("Ehi Ghiotto, cerca le mail di paypal nell'ultimo mese", "ultimo")]
    public void NonEUnaParolaDaCercare(string frase, string parola)
    {
        var (s, pc) = Notte1_4.Casa(); using var _ = s;
        s.Dice(frase);
        Assert.True(!s.Posta.Cercate.Any(q => q.Contains(parola)) && !s.UltimaRisposta.Contains("nessuna mail su " + parola), Notte1_4.Tutto(s, pc));
    }

    [Theory]
    [InlineData("quest'anno")]
    [InlineData("di quest'anno")]
    public void Restringi_QuestAnno(string risposta)
    {
        var (s, pc) = Notte1_4.Casa(); using var _ = s;
        s.Dice("Ehi Ghiotto, cerca le mail di paypal");     // 2 del 2026, una del 2025
        s.Dice(risposta, wake: false);
        Assert.True(!s.UltimaRisposta.Contains("non trovo niente") && s.Azioni.Last(a => a.Mail != null).Mail!.Count == 2, Notte1_4.Tutto(s, pc));
    }

    [Fact]
    public void Periodo_Trova_QuestAnno()
    {
        var ora = new DateTime(2026, 12, 15, 10, 0, 0);
        Assert.NotNull(Periodo.Trova("questo anno", ora));        // controllo: senza apostrofo lo capisce
        Assert.NotNull(Periodo.Trova("quest'anno", ora));
        Assert.NotNull(Periodo.Trova("nell'ultimo mese", ora));
        Assert.NotNull(Periodo.Trova("nell'ultima settimana", ora));
    }
}

/// <summary>Alla domanda del restringere -> "questo mese": e' la risposta alla SUA domanda, non "gli impegni del mese".</summary>
public class Notte1_mailfile_10_QuestoMeseLeggeGliImpegni
{
    [Fact]
    public void Restringi_QuestoMese()
    {
        var (s, pc) = Notte1_4.Casa(); using var _ = s;
        s.Dice("Ehi Ghiotto, cerca le mail di paypal");     // una sola e' di dicembre 2026
        s.Dice("questo mese", wake: false);
        Assert.True(!s.UltimaRisposta.Contains("impegn") && s.Azioni.Last(a => a.Mail != null).Mail!.Count == 1, Notte1_4.Tutto(s, pc));
    }

    /// <summary>Controllo: "il mese scorso" (e anche "di questo mese") restringono.</summary>
    [Fact]
    public void Controllo_IlMeseScorso()
    {
        var (s, pc) = Notte1_4.Casa(); using var _ = s;
        s.Dice("Ehi Ghiotto, cerca le mail di paypal");
        s.Dice("il mese scorso", wake: false);
        Assert.True(s.Azioni.Last(a => a.Mail != null).Mail!.Count == 1 && s.UltimaRisposta.Contains("15 novembre"), Notte1_4.Tutto(s, pc));
    }
}

public class Notte1_nomeeco_FraseConOraCreaAppuntamento
{
    [Theory]
    [InlineData("alle otto andiamo a cena")] [InlineData("tra un'ora comincia il film")] [InlineData("sono le 10 e che giorno è")] [InlineData("domani alle 9 hai detto")]
    public void DopoTiServeAltro_FraseConUnOraSenzaComando_NonCreaAppuntamento(string frase)
    {
        var (s, _) = Notte1_4.Dopo("Ghiotto che appuntamenti ho domani");
        using (s)
        {
            Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
            s.Dice(frase, wake: false);
            Assert.True(s.Arch.Tutti().Count == 1, Notte1_4.Tutto(s));
        }
    }

    /// <summary>Controllo: dopo "Dimmi!" lo hanno appena chiamato: quello che segue e' per lui anche senza una forma di comando.</summary>
    [Fact]
    public void Controllo_DopoDimmi_FraseConOra_LoSegna()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto");
        s.Dice("il notaio domani alle 9", wake: false);
        if (s.UltimaRisposta.EndsWith("giusto?")) s.Dice("sì", wake: false);
        Assert.True(s.Arch.Tutti().Count == 1, Notte1_4.Tutto(s));
    }

    /// <summary>Controllo: con una forma di comando o di impegno in prima persona l'appuntamento si segna ancora.</summary>
    [Theory]
    [InlineData("ricordami il notaio domani alle 9")] [InlineData("domani alle 9 ho il notaio")] [InlineData("segna il notaio domani alle 9")]
    public void Controllo_DopoTiServeAltro_ConIlComando_LoSegna(string frase)
    {
        var (s, _) = Notte1_4.Dopo("Ghiotto che appuntamenti ho domani");
        using (s)
        {
            s.Dice(frase, wake: false);
            if (s.UltimaRisposta.EndsWith("giusto?")) s.Dice("sì", wake: false);
            Assert.True(s.Arch.Tutti().Count == 2, Notte1_4.Tutto(s));
        }
    }
}

public class Notte1_nomeeco_RestringaRisposta
{
    [Theory]
    [InlineData("sì restringi il campo")] [InlineData("non voglio che restringa il campo")] [InlineData("no non restringere il campo")]
    public void VuoiCheRestringa_RispostaCheRipeteLeSueParole_Capita(string risposta)
    {
        var (s, _) = Notte1_4.Dopo("Ghiotto cerca le mail di paypal");
        using (s)
        {
            int detto = s.Detto.Count;
            s.Dice(risposta, wake: false);
            Assert.True(s.Detto.Count == detto + 1 && !s.UltimaRisposta.Contains("appuntamento") && !s.UltimaRisposta.Contains("non ho capito"), Notte1_4.Tutto(s));
        }
    }
}

public class Notte1_nomeeco_CheAppuntamentoE
{
    [Fact]
    public void CheAppuntamentoE_AppuntamentoDalNotaio_Capito()
    {
        var (s, _) = Notte1_4.Dopo("Ghiotto metti un appuntamento");
        using (s)
        {
            Assert.Equal("Che appuntamento è?", s.UltimaRisposta);
            s.Dice("appuntamento dal notaio", wake: false);
            Assert.True(s.UltimaRisposta.Contains("notaio") && !s.UltimaRisposta.Contains("Non sono sicuro"), Notte1_4.Tutto(s));
        }
    }
}

/// <summary>Il saluto con gli impegni riparte (ogni 2 minuti) anche mentre Ghiotto aspetta la risposta a un'altra domanda.</summary>
public class Notte1_statiSalutoInMezzoTests
{
    static void Passa(Simulatore s, Sveglia sv, int secondi)
    {
        for (int i = 0; i < secondi; i++)
        {
            s.Adesso = s.Adesso.AddSeconds(1);
            s.Conv.Tick(); s.Conv.Finito().Wait();
            if (s.Adesso.Second % 10 == 0) Giro(s, sv);
        }
    }
    // il giro dell'orologio dell'app (Controllo.Tick)
    static void Giro(Simulatore s, Sveglia sv)
    {
        foreach (var e in sv.Tick())
            switch (e)
            {
                case EventoPromemoria p: _ = s.Conv.Promemoria(p); break;
                case EventoMattino m: _ = s.Conv.Rispondi(m.Domanda); break;
            }
        s.Conv.Finito().Wait();
    }

    /// <summary>"Cancello il medico...?" e' ancora aperta quando riparte il saluto: il "si'" del papa' non deve finire al saluto.</summary>
    [Fact]
    public void DomandaCancelloAperta_ArrivaIlSaluto_IlSiNonCancellaPiu()
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 10, 0, 0));
        s.Arch.Salva(new Appuntamento { Titolo = "cena", Inizio = s.Adesso.Date.AddHours(20), PreavvisoMin = 30 });
        s.Arch.Salva(new Appuntamento { Titolo = "medico", Inizio = new DateTime(2026, 12, 17, 12, 0, 0), PreavvisoMin = 30 });
        var sv = new Sveglia(s.Arch, s.Imp, s.Cervello, () => s.Adesso);
        Giro(s, sv);                                                   // "Buongiorno umano... Sei pronto a sentirli?"
        s.Dice("no");
        Assert.StartsWith("Va bene, te lo richiedo tra un paio di minuti.", s.UltimaRisposta);
        Passa(s, sv, 100);
        s.Dice("Ghiotto cancella il medico", wake: true);
        Assert.StartsWith("Cancello il medico", s.UltimaRisposta);
        var domanda = s.UltimaRisposta;
        Passa(s, sv, 25);                                              // il papa' ci pensa un momento: intanto scattano i 2 minuti
        var inMezzo = s.UltimaRisposta == domanda ? "" : "mentre aspettava la risposta a '" + domanda + "' ha detto: " + s.UltimaRisposta + "\n";
        s.Dice("sì");
        Assert.True(s.Arch.Tutti().All(a => a.Titolo != "medico"), inMezzo + "il 'si'' non ha cancellato il medico, ha risposto: " + s.UltimaRisposta);
    }
}

/// <summary>"Ricordamelo tra 10 minuti" quando l'appuntamento e' gia' cominciato ("Ricordati che adesso devi...").</summary>
public class Notte1_statiRimandaAdessoTests
{
    static void Giro(Simulatore s, Sveglia sv)
    {
        foreach (var e in sv.Tick())
            if (e is EventoPromemoria p) { if (!s.Imp.GattoVisibile) { s.Imp.GattoVisibile = true; s.Conv.Ricomparso(); } _ = s.Conv.Promemoria(p); }
        s.Conv.Finito().Wait();
    }
    static void Passa(Simulatore s, Sveglia sv, int secondi)
    {
        for (int i = 0; i < secondi; i++)
        {
            s.Adesso = s.Adesso.AddSeconds(1);
            s.Conv.Tick(); s.Conv.Finito().Wait();
            if (s.Adesso.Second % 10 == 0) Giro(s, sv);
        }
    }

    [Theory]
    [InlineData("ricordamelo tra 10 minuti")]
    [InlineData("più tardi")]
    public void PromemoriaAllOraDellAppuntamento_Rimandato_NonRisuonaSubito(string frase)
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 10, 0, 0));
        s.Attesa = t => t >= TimeSpan.FromSeconds(8) ? new TaskCompletionSource().Task : Task.CompletedTask;
        // la pastiglia delle 10 e 1, col promemoria all'ora giusta (come quando si segna un impegno a pochi minuti)
        s.Arch.Salva(new Appuntamento { Titolo = "pastiglia", Inizio = s.Adesso.AddMinutes(1), PreavvisoMin = 0 });
        var sv = new Sveglia(s.Arch, s.Imp, s.Cervello, () => s.Adesso);
        Passa(s, sv, 70);
        Assert.Contains("adesso", s.UltimaRisposta);                   // "Ricordati che adesso devi prendere la pastiglia!"
        s.Dice(frase);
        Assert.StartsWith("Va bene, te lo ricordo", s.UltimaRisposta);
        int detti = s.Detto.Count, bussate = s.Registro.Count(r => r == "[toc toc]");
        Passa(s, sv, 120);                                             // due minuti dopo: aveva chiesto dieci minuti
        Assert.True(s.Detto.Count == detti && s.Registro.Count(r => r == "[toc toc]") == bussate,
            "ha chiesto di rimandare di 10 minuti e dopo meno di 2 minuti ha gia' ribussato: " + string.Join(" / ", s.Detto.Skip(detti)) + "\n" + s);
    }
}

/// <summary>Il calendario grande si chiude mentre Ghiotto aspetta una risposta.</summary>
public class Notte1_statiCalendarioChiusoTests
{
    [Fact]
    public void ApriIlCalendario_PoiLoChiude_LaRispostaSenzaNomeSiDevePoterSentire()
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto apri il calendario", wake: true);
        Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
        s.CalendarioAperto = true;                                     // l'app lo apre dopo la risposta
        s.Passano(20);
        s.CalendarioAperto = false; s.Conv.CalendarioChiuso();         // il papa' chiude la finestra del calendario
        s.Passano(60);
        // se Ghiotto aspetta ancora una risposta da sveglio, il microfono non puo' essere su "solo il nome"
        // (ASCOLTO-30: qui a 30 secondi dal "Ti serve altro?" ha detto che tornava a dormire, e allora "solo il nome" e' giusto)
        Assert.False(s.Conv.InAttesaDiRisposta && !s.Dorme && s.Modo == ModoAscolto.ParolaMagica,
            $"aspetta una risposta (sveglio, non si addormenta) ma il motore voce ascolta solo il nome: modo={s.Modo}\n" + s);
    }

    [Fact]
    public void ACheOra_ColCalendarioAperto_PoiChiuso_LOraSiDevePoterSentire()
    {
        using var s = new Simulatore();
        s.CalendarioAperto = true;
        s.Dice("Ghiotto segna il dentista domani", wake: true);
        Assert.StartsWith("A che ora", s.UltimaRisposta);
        s.CalendarioAperto = false; s.Conv.CalendarioChiuso();
        Assert.True(s.Modo != ModoAscolto.ParolaMagica, "ha chiesto 'A che ora?' ma il motore voce ascolta solo il nome: " + s.Modo);
    }
}

/// <summary>Una domanda si'/no lasciata li' per un'ora risponde ancora al primo "si'" che passa (TV, qualcuno in casa).</summary>
public class Notte1_statiDomandaVecchiaTests
{
    [Fact]
    public void CancelloIlDentista_UnOraDopo_UnSiSenzaNome_NonCancella()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.AddDays(1).Date.AddHours(11), PreavvisoMin = 30 });
        s.Dice("Ghiotto cancella il dentista", wake: true);
        Assert.StartsWith("Cancello il dentista", s.UltimaRisposta);
        s.Passano(8); s.Silenzio();                                    // il papa' se n'e' andato senza rispondere
        s.Passano(3600);
        s.Dice("sì", wake: false);                                     // un'ora dopo: la TV, o qualcuno che parla d'altro
        Assert.True(s.Arch.Tutti().Count == 1, "un 'si'' sentito un'ora dopo la domanda ha cancellato l'appuntamento: " + s.UltimaRisposta);
    }

    /// <summary>Controllo: finche' e' in piedi ad aspettare la risposta (30 secondi) il "si'" senza nome vale ancora.
    /// (ASCOLTO-30: prima valeva "entro un paio di minuti", e qui il si' arrivava un minuto dopo.)</summary>
    [Fact]
    public void Controllo_CancelloIlDentista_VentiSecondiDopo_IlSiCancella()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.AddDays(1).Date.AddHours(11), PreavvisoMin = 30 });
        s.Dice("Ghiotto cancella il dentista", wake: true);
        s.Passano(8); s.Silenzio();
        s.Passano(12);
        s.Dice("sì", wake: false);
        Assert.True(s.Arch.Tutti().Count == 0, s.ToString());
    }

    /// <summary>Un minuto dopo la domanda e' caduta (a 30 secondi ha detto che tornava a dormire): il "si'" non cancella piu',
    /// ne' senza il nome ne' col nome.</summary>
    [Fact]
    public void CancelloIlDentista_UnMinutoDopo_LaDomandaECaduta_IlSiNonCancella()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.AddDays(1).Date.AddHours(11), PreavvisoMin = 30 });
        s.Dice("Ghiotto cancella il dentista", wake: true);
        s.Passano(8); s.Silenzio();
        s.Passano(60);
        Assert.True(s.Dorme && s.Nascosto, s.ToString());
        s.Dice("sì", wake: false);
        Assert.True(s.Arch.Tutti().Count == 1, s.ToString());
        s.Dice("Ghiotto, sì", wake: true);
        Assert.True(s.Arch.Tutti().Count == 1 && s.UltimaRisposta == "Ok! Ti serve altro?", s.ToString());
    }
}

/// <summary>Dopo il pisolino si nasconde e lo SALVAVA: al prossimo avvio del computer partiva nascosto e non diceva "Eccomi".</summary>
public class Notte1_statiAvvioNascostoTests
{
    [Fact]
    public void NascostoDaSoloDopoIlPisolino_AlRiavvioNonDeveRestareNascosto()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ghiotto_n1_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var orologio = new DateTime(2026, 12, 15, 10, 0, 0);
            using (var arch = new Archivio(Path.Combine(dir, "a.db")))
            {
                var imp = Impostazioni.Carica(Path.Combine(dir, "imp.json"));
                var s = new Simulatore();                              // solo come scena finta
                var c = new Cervello(arch, imp, s.Posta, () => orologio) { Caso = _ => 0 };
                var conv = new Conversazione(c, arch, imp, s, () => orologio, _ => Task.CompletedTask);
                conv.Sentito("Ghiotto che ore sono", true, false); conv.Finito().Wait();
                orologio = orologio.AddSeconds(3);
                conv.Sentito("no", false, false); conv.Finito().Wait();
                Assert.Equal("Va bene, a dopo!", s.UltimaRisposta);
                Assert.False(imp.GattoVisibile);                       // nascosto dopo il pisolino: giusto
                s.Dispose();
            }
            // il computer si spegne e si riaccende: l'app rilegge le impostazioni e saluta ("Eccomi") solo se il gatto e' visibile
            var riavvio = Impostazioni.Carica(Path.Combine(dir, "imp.json"));
            Assert.True(riavvio.GattoVisibile, "al riavvio il gatto parte nascosto (non l'ha nascosto il papa': si e' nascosto da solo dopo il pisolino), quindi all'avvio non dice 'Eccomi'");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }
}
