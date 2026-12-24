using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

// Oggi nel simulatore: martedi' 15 dicembre 2026, ore 10:00.

public class Notte1_appwpf_AvvisoAccensioneSopraDomandaTests
{
    /// <summary>L'orologio di Controllo (ogni 10 s) richiama Sveglia.Tick(): dopo 2 minuti l'avviso dell'accensione non riparte
    /// se nel frattempo Ghiotto ha fatto un'altra domanda e sta aspettando la risposta.
    /// (ASCOLTO-30, deciso dall'utente il 23 dicembre: una sua domanda aspetta la risposta 30 secondi, poi lui torna a dormire e
    /// la domanda cade. Prima aspettava senza limite, e qui il papa' chiedeva le mail dopo un minuto e guardava l'elenco per un
    /// altro minuto; adesso le chiede a 100 secondi dall'avviso, cosi' i 2 minuti scadono mentre la domanda e' ancora aperta.)</summary>
    [Fact]
    public void AvvisoAccensione_NonCopreUnaDomandaAperta()
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 10, 0, 0));
        s.Arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = s.Adesso.Date.AddHours(17), PreavvisoMin = 30 });
        var sveglia = new Sveglia(s.Arch, s.Imp, s.Cervello, () => s.Adesso);
        // come Controllo.Tick(): ogni EventoMattino va a conv.Rispondi
        void Orologio() { foreach (var e in sveglia.Tick()) if (e is EventoMattino m) { s.Conv.Rispondi(m.Domanda).Wait(); s.Conv.Finito().Wait(); } }
        Orologio();
        Assert.StartsWith("Buongiorno", s.UltimaRisposta);
        // il papa' non risponde all'avviso (dopo 30 secondi Ghiotto lo dice e torna a dormire): a 100 secondi chiede un'altra cosa
        for (int i = 0; i < 10; i++) { s.Passano(10); Orologio(); }
        Assert.True(s.Dorme && s.Nascosto, s.ToString());
        s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
        Assert.Contains("restringa il campo", s.UltimaRisposta);
        int detto = s.Detto.Count;
        for (int i = 0; i < 2; i++) { s.Passano(10); Orologio(); }      // guarda l'elenco per venti secondi: i 2 minuti dell'avviso sono passati
        Assert.True(s.Detto.Count == detto, "ha parlato sopra la domanda aperta: " + s.UltimaRisposta + "\n" + s);
        // la domanda "restringo?" e' ancora li': "quelle di novembre" restringe (prima chiede di che anno)
        s.Dice("quelle di novembre", wake: false);
        Assert.True(s.UltimaRisposta.StartsWith("Di che anno?"), s.UltimaRisposta + "\n" + s);
        s.Dice("quest'anno", wake: false);
        Assert.True(s.UltimaRisposta.Contains("mail", StringComparison.OrdinalIgnoreCase) || s.UltimaRisposta.Contains("ne resta una"), s.UltimaRisposta + "\n" + s);
    }

    /// <summary>L'avviso che riparte (dopo "Ti serve altro?" non c'e' una domanda aperta) non toglie dallo schermo
    /// l'elenco delle cose appena trovate: non e' la risposta a una ricerca andata a vuoto.</summary>
    [Fact]
    public void AvvisoAccensione_NonToglieLElencoAppenaTrovato()
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 10, 0, 0));
        s.Cervello.Computer = new ComputerFinto();
        s.Arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = s.Adesso.Date.AddHours(17), PreavvisoMin = 30 });
        var sveglia = new Sveglia(s.Arch, s.Imp, s.Cervello, () => s.Adesso);
        sveglia.Occupato = () => s.Conv.Parlando;
        void Orologio() { foreach (var e in sveglia.Tick()) if (e is EventoMattino m) { s.Conv.Rispondi(m.Domanda, avviso: true).Wait(); s.Conv.Finito().Wait(); } }
        Orologio();
        s.Passano(30);
        s.Dice("Ehi Ghiotto, apri il referto delle analisi", wake: true);      // una cosa sola: la apre, "Ti serve altro?"
        int nascosti = s.RisultatiNascosti;
        // (ASCOLTO-30: a 30 secondi dal "Ti serve altro?" lo dice e torna a dormire, l'elenco resta; a 2 minuti dal primo avviso
        // l'avviso riparte; a 30 secondi da quello torna a dormire di nuovo. Prima qui i giri erano 13 di fila e l'ultima frase
        // era l'avviso.)
        for (int i = 0; i < 9; i++) { s.Passano(10); Orologio(); }
        Assert.StartsWith("Buongiorno", s.UltimaRisposta);       // l'avviso e' ripartito (decisione dell'utente: ogni 2 minuti)
        Assert.Equal(2, s.Detto.Count(d => d.StartsWith("Buongiorno")));
        Assert.Equal(nascosti, s.RisultatiNascosti);
        for (int i = 0; i < 4; i++) { s.Passano(10); Orologio(); }
        Assert.True(s.Dorme && s.Nascosto, s.ToString());
        Assert.Equal(nascosti, s.RisultatiNascosti);             // nemmeno quando torna a dormire toglie l'elenco
    }
}

public class Notte1_appwpf_NonSparisceMentreScriveTests
{
    /// <summary>Controllo chiama Conv.Ricomparso() a ogni tasto battuto nella casella: i 30 secondi ripartono dall'ultimo tasto,
    /// quindi chi scrive piano una frase lunga non vede sparire il gatto (e la casella) a meta'.</summary>
    [Fact]
    public void OgniTastoRimandaIlSonno()
    {
        using var s = new Simulatore();
        s.Conv.Saluta().Wait(); s.Conv.Finito().Wait();
        for (int i = 0; i < 8; i++) { s.Passano(10); s.Conv.Ricomparso(); Assert.False(s.Dorme, $"si e' addormentato dopo {(i + 1) * 10} s mentre scriveva"); }
        s.Passano(40);                                            // smette di scrivere: dopo mezzo minuto dorme come sempre
        Assert.True(s.Dorme);
    }

    /// <summary>Ha gia' usato Ghiotto dopo l'avviso (l'elenco delle cose trovate e' ancora accanto): l'avviso non riparte
    /// mentre lui sta parlando o ha appena risposto.</summary>
    [Fact]
    public void AvvisoAccensione_NonRiparteMentreParla()
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 10, 0, 0));
        s.Arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = s.Adesso.Date.AddHours(17), PreavvisoMin = 30 });
        var sveglia = new Sveglia(s.Arch, s.Imp, s.Cervello, () => s.Adesso);
        sveglia.Occupato = () => true;
        Assert.DoesNotContain(sveglia.Tick(), e => e is EventoMattino);
        sveglia.Occupato = () => false;
        Assert.Contains(sveglia.Tick(), e => e is EventoMattino);       // appena libero lo dice (non ha "consumato" i due minuti)
    }
}

public class Notte1_scritto_ApriRisposta
{
    [Theory]
    [InlineData("apri")]
    [InlineData("aprila")]
    [InlineData("apri pure")]
    [InlineData("aprimela")]
    public void VuoiCheLaApra_RispostoApri_LaApre(string risposta)
    {
        using var s = new Simulatore();
        var pc = new ComputerFinto();
        s.Cervello.Computer = pc;
        s.Scrive("cerca referto");
        Assert.Contains("Vuoi che la apra?", s.UltimaRisposta);
        s.Scrive(risposta);
        Assert.Contains(s.Azioni, a => a.Azione == Azione.Apri);
        Assert.Single(pc.Chiesti);      // non ha cercato "apri" nel computer
    }

    /// <summary>Con piu' cose trovate non c'e' la domanda: "apri" scritto subito dopo non apre la prima e non e' una ricerca
    /// nuova, fa chiedere quale; poi basta il numero.</summary>
    [Theory]
    [InlineData("apri")]
    [InlineData("aprila")]
    [InlineData("apri pure")]
    [InlineData("aprimela")]
    public void PiuCose_RispostoApri_ChiedeQuale(string risposta)
    {
        using var s = new Simulatore();
        var pc = new ComputerFinto();
        s.Cervello.Computer = pc;
        s.Scrive("cerca bolletta");
        Assert.Contains("Ho trovato 2 cose", s.UltimaRisposta);
        Assert.DoesNotContain("Vuoi che la apra?", s.UltimaRisposta);
        s.Scrive(risposta);
        Assert.Equal("Quale? Dimmi il numero.", s.UltimaRisposta);
        Assert.DoesNotContain(s.Azioni, a => a.Azione == Azione.Apri);
        s.Scrive("1");
        Assert.Contains(s.Azioni, a => a.Azione == Azione.Apri && a.Dato!.EndsWith("novembre 2026.pdf"));
        Assert.Single(pc.Chiesti);      // non ha cercato "apri" (ne' "1") nel computer
    }
}

public class Notte1_scritto_OraNuda
{
    [Theory]
    [InlineData("appuntamento", "dentista", "domani")]
    [InlineData("nuovo appuntamento", "barbiere", "sabato")]
    [InlineData("aggiungi", "dentista", "domani")]
    public void AppuntamentoUnPezzoAllaVolta_LOraSoloNumero_LaCapisce(string a, string b, string c)
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Scrive(a); s.Scrive(b); s.Scrive(c);
        Assert.StartsWith("A che ora", s.UltimaRisposta);
        s.Scrive("10");
        Assert.DoesNotContain("non ho capito", s.UltimaRisposta);
        if (s.UltimaRisposta.Contains("giusto?")) s.Scrive("si");
        Assert.Contains(s.Arch.Tutti(), x => !x.Cancellato && x.Inizio.Hour == 10 && x.Titolo.Contains(b));
    }

    /// <summary>Anche a voce (senza nome, e' la risposta alla sua domanda) e con i minuti.</summary>
    [Theory]
    [InlineData("10", 10, 0)]
    [InlineData("10:30", 10, 30)]
    [InlineData("le 11", 11, 0)]
    public void AVoce_UnPezzoAllaVolta_LOraSoloNumero(string ora, int h, int m)
    {
        using var s = new Simulatore();
        s.Dice("Ghiotto aggiungi un appuntamento");
        s.Dice("il dentista", wake: false);
        s.Dice("domani", wake: false);
        Assert.StartsWith("A che ora", s.UltimaRisposta);
        s.Dice(ora, wake: false);
        if (s.UltimaRisposta.Contains("giusto?")) s.Dice("sì", wake: false);
        Assert.True(s.Arch.Tutti().Any(x => !x.Cancellato && x.Inizio == new DateTime(2026, 12, 16, h, m, 0)), s.ToString());
    }
}

public class Notte1_scritto_CercaDaSolo
{
    [Theory]
    [InlineData("trova")]
    [InlineData("cerca")]
    [InlineData("cercami")]
    public void CercaDaSolo_NonChiedeCheMail_EPoiCercaNelComputer(string verbo)
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Scrive(verbo);
        Assert.DoesNotContain("Che mail cerchi", s.UltimaRisposta);
        s.Scrive("natale");
        Assert.DoesNotContain("mail", s.UltimaRisposta);
        Assert.Contains("IMG 20251225", s.UltimaRisposta);
    }

    /// <summary>"cerca" con il tasto Email acceso, o "cerca una mail": li' si' che si parla di posta.</summary>
    [Fact]
    public void CercaUnaMail_ChiedeAncoraCheMail()
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Scrive("cerca una mail");
        Assert.Contains("Che mail cerchi", s.UltimaRisposta);
        s.Scrive("paypal");
        Assert.Contains("email", s.UltimaRisposta);
    }

    /// <summary>A voce col nome: "Ghiotto cerca" -> "Cosa cerco?" -> "le foto di natale" (senza nome: e' la risposta).</summary>
    [Fact]
    public void AVoce_CercaDaSolo_PoiLaCosa()
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Dice("Ghiotto cerca");
        Assert.DoesNotContain("Che mail cerchi", s.UltimaRisposta);
        Assert.EndsWith("?", s.UltimaRisposta);
        s.Dice("natale", wake: false);
        Assert.True(s.UltimaRisposta.Contains("IMG 20251225"), s.ToString());
    }
}

public class Notte1_scritto_ComandoDopoMail
{
    [Theory]
    [InlineData("cerca la mail di paypal", "segna dentista domani alle 10")]
    [InlineData("cerca la mail di paypal", "domani appuntamento dentista 10")]
    [InlineData("mail", "domani appuntamento dentista 10")]
    public void DopoUnaDomandaSulleMail_UnComandoDiCalendarioRestaComando(string prima, string comando)
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Scrive(prima);
        int cercate = s.Posta.Cercate.Count;
        s.SegnaScritto(comando);
        Assert.Equal(cercate, s.Posta.Cercate.Count);       // non l'ha cercato tra le mail
        Assert.Contains(s.Arch.Tutti(), x => x.Titolo.Contains("dentista") && x.Inizio.Hour == 10);
    }
}

public class Notte1_scritto_DataCorretta
{
    [Theory]
    [InlineData("no, il 23")]
    [InlineData("no il 23")]
    [InlineData("il 23")]
    public void DataPassata_CorrettaNellaStessaRisposta_NonPerdeLAppuntamento(string correzione)
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Scrive("il 3 alle 9 analisi del sangue");
        Assert.Contains("giusto?", s.UltimaRisposta);
        s.Scrive(correzione);
        Assert.DoesNotContain("ho sentito", s.UltimaRisposta);
        if (s.UltimaRisposta.Contains("giusto?")) s.Scrive("si");
        Assert.Contains(s.Arch.Tutti(), x => x.Titolo.Contains("analisi") && x.Inizio == new DateTime(2026, 12, 23, 9, 0, 0));
    }
}

public class Notte1_scritto_SpostaIeri
{
    [Fact]
    public void SpostaAIeri_NonSpostaNelPassato()
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.Scrive("sposta il dentista a ieri");
        Assert.Contains("passat", s.UltimaRisposta);
        s.Scrive("si");
        Assert.DoesNotContain(s.Arch.Tutti(), x => !x.Cancellato && x.Inizio < s.Adesso);
    }

    /// <summary>La domanda resta aperta: detta una data buona, lo sposta.</summary>
    [Fact]
    public void SpostaAIeri_PoiUnaDataBuona_LoSposta()
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.Scrive("sposta il dentista a ieri");
        s.Scrive("venerdì");
        Assert.Contains("Sposto", s.UltimaRisposta);
        s.Scrive("si");
        Assert.Contains(s.Arch.Tutti(), x => !x.Cancellato && x.Inizio == new DateTime(2026, 12, 18, 12, 0, 0));
    }

    /// <summary>"Sposto ... a venerdi'?" -> "no, ieri": nemmeno la correzione lo manda nel passato.</summary>
    [Fact]
    public void CorrezioneDellaProposta_NelPassato_NonSposta()
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.Scrive("sposta il dentista a venerdì");
        s.Scrive("no, ieri");
        s.Scrive("si");
        Assert.DoesNotContain(s.Arch.Tutti(), x => !x.Cancellato && x.Inizio < s.Adesso);
    }
}

public class Notte1_scritto_DataInesistente
{
    [Theory]
    [InlineData("il 30 febbraio alle 10 dentista")]
    [InlineData("il 32 alle 10 dentista")]
    [InlineData("segna il dentista il 31 aprile alle 10")]
    public void DataCheNonEsiste_NonSegnaUnAltroGiornoInSilenzio(string frase)
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Scrive(frase);
        Assert.Empty(s.Arch.Tutti());
        Assert.DoesNotContain("Ok!", s.UltimaRisposta);
        Assert.Contains("non esiste", s.UltimaRisposta);
    }

    /// <summary>Cosa e ora restano in sospeso: detto il giorno giusto, lo segna.</summary>
    [Theory]
    [InlineData("il 30 febbraio alle 10 dentista", "il 27 febbraio", 2027, 2, 27)]
    [InlineData("il 32 alle 10 dentista", "il 22", 2026, 12, 22)]
    public void DataCheNonEsiste_PoiIlGiornoGiusto_LoSegna(string frase, string giorno, int a, int m, int g)
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Scrive(frase);
        s.Scrive(giorno);
        if (s.UltimaRisposta.Contains("giusto?")) s.Scrive("si");
        Assert.True(s.Arch.Tutti().Any(x => x.Titolo.Contains("dentista") && x.Inizio == new DateTime(a, m, g, 10, 0, 0)), s.ToString());
    }

    /// <summary>Le date vere di fine mese restano buone.</summary>
    [Theory]
    [InlineData("il 28 febbraio alle 10 dentista", 2027, 2, 28)]
    [InlineData("il 31 dicembre alle 10 dentista", 2026, 12, 31)]
    [InlineData("il 30 alle 10 dentista", 2026, 12, 30)]
    public void DataDiFineMeseVera_SiSegna(string frase, int a, int m, int g)
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.SegnaScritto(frase);
        Assert.True(s.Arch.Tutti().Any(x => x.Titolo.Contains("dentista") && x.Inizio == new DateTime(a, m, g, 10, 0, 0)), s.ToString());
    }
}

public class Notte1_scritto_CancellaDiDomani
{
    [Theory]
    [InlineData("cancella l'appuntamento di domani")]
    [InlineData("cancella l appuntamento di domani")]
    [InlineData("elimina l'impegno di domani")]
    public void CancellaLAppuntamentoDiDomani_ConDueImpegni_NonDiceCheNonLoTrova(string frase)
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.Arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = s.Adesso.Date.AddDays(1).AddHours(16) });
        s.Scrive(frase);
        Assert.DoesNotContain("Non trovo", s.UltimaRisposta);
        Assert.True(s.UltimaRisposta.Contains("dentista") && s.UltimaRisposta.Contains("Quale"), s.UltimaRisposta);
        s.Scrive("la farmacia");
        Assert.Contains("Cancello la farmacia", s.UltimaRisposta);
        s.Scrive("si");
        Assert.Single(s.Arch.Tutti(), x => !x.Cancellato);
    }
}

public class Notte1_scritto_CancellaCorretto
{
    static Simulatore DentistaEFarmacia()
    {
        var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.Arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = s.Adesso.Date.AddDays(1).AddHours(16) });
        return s;
    }

    /// <summary>Ghiotto chiede se cancellare il dentista e la risposta e' un altro nome: propone quello.
    /// (Il comando qui nomina il dentista: "cancella" da solo non propone piu' il primo del calendario, vedi sotto.)</summary>
    [Theory]
    [InlineData("cancella il dentista", "farmacia")]
    [InlineData("elimina la visita al dentista", "la farmacia")]
    [InlineData("cancella il dentista", "no la farmacia")]
    [InlineData("cancella il dentista", "no, la farmacia")]
    public void CancelloIlDentista_RispostoFarmacia_ProponeLaFarmacia(string comando, string risposta)
    {
        using var s = DentistaEFarmacia();
        s.Scrive(comando);
        Assert.Contains("Cancello la visita al dentista", s.UltimaRisposta);
        s.Scrive(risposta);
        Assert.Contains("Cancello la farmacia", s.UltimaRisposta);
        s.Scrive("si");
        Assert.Single(s.Arch.Tutti(), x => !x.Cancellato && x.Titolo.Contains("dentista"));
    }

    /// <summary>"cancella" senza dire che cosa (deciso dall'utente): non propone piu' il dentista (il primo del calendario),
    /// chiede "Quale?"; il nome scritto in risposta ("farmacia", anche con un "no" davanti) porta alla solita conferma.</summary>
    [Theory]
    [InlineData("cancella", "farmacia")]
    [InlineData("elimina", "la farmacia")]
    [InlineData("cancella", "no la farmacia")]
    [InlineData("cancella", "no, la farmacia")]
    public void Cancella_ChiedeQuale_RispostoFarmacia_ProponeLaFarmacia(string comando, string risposta)
    {
        using var s = DentistaEFarmacia();
        s.Scrive(comando);
        Assert.Equal("Quale?", s.UltimaRisposta);
        s.Scrive(risposta);
        Assert.Equal("Cancello la farmacia di domani alle 16?", s.UltimaRisposta);
        s.Scrive("si");
        Assert.Single(s.Arch.Tutti(), x => !x.Cancellato && x.Titolo.Contains("dentista"));
    }

    /// <summary>Il "no" semplice (anche con "grazie", "lascia stare") resta un no; un nome che non c'e' non cancella niente.</summary>
    [Theory]
    [InlineData("no")]
    [InlineData("no grazie")]
    [InlineData("no lascia stare")]
    public void CancelloIlDentista_No_LoLascia(string risposta)
    {
        using var s = DentistaEFarmacia();
        s.Scrive("cancella il dentista");
        Assert.Contains("Cancello la visita al dentista", s.UltimaRisposta);
        s.Scrive(risposta);
        Assert.Equal("Va bene, lo lascio. Ti serve altro?", s.UltimaRisposta);
        Assert.Equal(2, s.Arch.Tutti().Count(x => !x.Cancellato));
    }

    /// <summary>Lo stesso "no" detto a "Quale?": non se ne cancella nessuno.</summary>
    [Theory]
    [InlineData("no")]
    [InlineData("no grazie")]
    [InlineData("no lascia stare")]
    public void Cancella_ChiedeQuale_No_LiLasciaTutti(string risposta)
    {
        using var s = DentistaEFarmacia();
        s.Scrive("cancella");
        Assert.Equal("Quale?", s.UltimaRisposta);
        s.Scrive(risposta);
        Assert.Equal("Va bene, li lascio tutti. Ti serve altro?", s.UltimaRisposta);
        Assert.Equal(2, s.Arch.Tutti().Count(x => !x.Cancellato));
    }
}

public class Notte1_scritto_Doppione
{
    [Fact]
    public void StessoAppuntamentoScrittoDueVolte_NonNeCreaDueUguali()
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.SegnaScritto("domani alle 10 dentista");
        s.Scrive("domani alle 10 dentista");
        Assert.Single(s.Arch.Tutti(), x => !x.Cancellato && x.Titolo == "dentista" && x.Inizio.Hour == 10);
        Assert.Contains("già segnato", s.UltimaRisposta);
    }

    /// <summary>Stessa cosa a un'altra ora, o un'altra cosa alla stessa ora: sono due appuntamenti veri.</summary>
    [Fact]
    public void AltraOraOAltraCosa_SiSegnano()
    {
        using var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.SegnaScritto("domani alle 10 dentista");
        s.SegnaScritto("domani alle 15 dentista");
        s.SegnaScritto("domani alle 10 farmacia");
        Assert.Equal(3, s.Arch.Tutti().Count(x => !x.Cancellato));
    }
}
