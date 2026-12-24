using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>Verifica delle ipotesi sull'eco: ogni test FALLISCE se il difetto c'e'.</summary>
public class EcoVerificaCervelloTests
{
    static (Simulatore s, ComputerFinto pc) Nuovo(string classe = "ALTRO")
    {
        var s = new Simulatore();
        var pc = new ComputerFinto();
        s.Cervello.Computer = pc;
        s.Cervello.Classificatore = _ => (classe, 0.4f);
        return (s, pc);
    }

    static string Tutto(Simulatore s, ComputerFinto pc, string nome)
    {
        var t = s + "\n--- posta cercata: " + string.Join(" | ", s.Posta.Cercate) + "\n--- computer cercato: " + string.Join(" | ", pc.Chiesti)
            + "\n--- aperti: " + string.Join(" | ", pc.Aperti) + "\n--- log:\n" + string.Join("\n", s.Log);
        return "\n" + t;
    }

    /// <summary>Il microfono sente una frase senza nome (non marcata eco), `dopo` secondi dopo.</summary>
    static void Microfono(Simulatore s, string frase, double dopo = 1) { s.Passano(dopo); s.Eco(frase); }

    // ---------------------------------------------------------------- 1
    [Fact]
    public void H1_DopoRestringi_FrasiDellaTv_NonCercano()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
            Assert.Contains("e vuoi che restringa il campo", s.UltimaRisposta);
            int posta = s.Posta.Cercate.Count, detto = s.Detto.Count;
            s.Passano(8); s.Silenzio();
            Microfono(s, "stasera in tv c'è la partita della juventus", 40);
            Microfono(s, "il governo ha approvato la manovra", 100);
            Microfono(s, "previsioni del tempo su tutta la penisola", 100);
            var t = Tutto(s, pc, "H1_restringi");
            // (ASCOLTO-30: a 30 secondi dalla sua domanda dice che torna a dormire - una frase in piu', la sola - e la domanda cade)
            Assert.True(s.Posta.Cercate.Count == posta && s.Detto.Count == detto && s.Dorme && s.Nascosto && pc.Chiesti.Count == 0, t);
        }
    }

    [Fact]
    public void H1_DopoTiServeAltro_FrasiDellaTv_NonCercano()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, che ore sono", wake: true);
            Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
            int detto = s.Detto.Count;
            s.Passano(8); s.Silenzio();
            Microfono(s, "ha scritto una mail al presidente", 60);
            Microfono(s, "le foto del matrimonio reale", 30);
            var t = Tutto(s, pc, "H1_altro");
            // (ASCOLTO-30: a 30 secondi dal "Ti serve altro?" dice che torna a dormire - una frase in piu', la sola)
            Assert.True(s.Posta.Cercate.Count == 0 && pc.Chiesti.Count == 0 && s.Detto.Count == detto && s.Dorme && s.Nascosto, t);
        }
    }

    // ---------------------------------------------------------------- 2
    [Theory]
    [InlineData("nella cartella bollette")]      // coda esatta
    [InlineData("nella cartella bolle te")]      // nome cartella storpiato
    [InlineData("nella cartella bollettino")]
    [InlineData("seguenti risultati")]
    [InlineData("trovato i seguenti")]
    [InlineData("nella cartella")]
    public void H2_CodaDellaRicercaFile_NonRicerca(string coda)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, cerca la bolletta", wake: true);
            // due bollette: l'elenco, senza nessuna domanda in sospeso
            Assert.EndsWith("nella cartella Bollette.", s.UltimaRisposta);
            int chiesti = pc.Chiesti.Count, detto = s.Detto.Count;
            for (int i = 0; i < 4; i++) Microfono(s, coda, 1);
            var t = Tutto(s, pc, "H2_" + coda.Replace(' ', '_'));
            Assert.True(pc.Chiesti.Count == chiesti && s.Posta.Cercate.Count == 0 && pc.Aperti.Count == 0 && s.Detto.Count == detto, t);
        }
    }

    /// <summary>Lo stesso con una cosa sola trovata: li' la domanda "Vuoi che la apra?" resta aperta e lui ascolta, ma la coda
    /// della sua frase non e' una risposta (non apre, non cerca, non parla).</summary>
    [Theory]
    [InlineData("nella cartella salute")]
    [InlineData("seguenti risultati")]
    [InlineData("trovato i seguenti")]
    [InlineData("nella cartella")]
    [InlineData("vuoi che la apra")]
    public void H2_CodaDellaRicercaFile_UnaCosaSola_NonRicercaENonApre(string coda)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, cerca il referto", wake: true);
            Assert.Contains("nella cartella Salute. Vuoi che la apra?", s.UltimaRisposta);
            int chiesti = pc.Chiesti.Count, detto = s.Detto.Count;
            for (int i = 0; i < 4; i++) Microfono(s, coda, 1);
            var t = Tutto(s, pc, "H2_una_" + coda.Replace(' ', '_'));
            Assert.True(pc.Chiesti.Count == chiesti && s.Posta.Cercate.Count == 0 && pc.Aperti.Count == 0 && s.Detto.Count == detto, t);
        }
    }

    // ---------------------------------------------------------------- 3
    [Theory]
    [InlineData("mittente")]
    [InlineData("destinatario")]
    // (resta aperto, detto all'utente: "che cento" — una parola tutta diversa dalle sue non si puo' distinguere da una risposta vera)
    // (resta aperto, detto all'utente: "parola cento" — una parola tutta diversa dalle sue non si puo' distinguere da una risposta vera)
    [InlineData("data indicativa")]
    [InlineData("o data indicativa")]
    [InlineData("dimmi mittente")]
    [InlineData("destinatario o data")]
    public void H3_CodaCortaDiRestringi_NonCerca(string coda)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
            Assert.Contains("destinatario o data indicativa.", s.UltimaRisposta);
            int posta = s.Posta.Cercate.Count, detto = s.Detto.Count;
            Microfono(s, coda, 1);
            var t = Tutto(s, pc, "H3_" + coda.Replace(' ', '_').Replace("'", ""));
            Assert.True(s.Posta.Cercate.Count == posta && pc.Chiesti.Count == 0 && s.Detto.Count == detto, t);
        }
    }

    [Theory]
    [InlineData("prova con")]
    [InlineData("un'altra parola")]
    [InlineData("dimmi no")]
    public void H3_CodaDiConAnche_NonCerca(string coda)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
            s.Passano(3);
            s.Dice("la parola bolletta", wake: false);     // il papa' restringe davvero: non c'e'
            Assert.Contains("non trovo niente. Prova con un'altra parola, o dimmi \"no\".", s.UltimaRisposta);
            int posta = s.Posta.Cercate.Count, detto = s.Detto.Count;
            Microfono(s, coda, 1);
            var t = Tutto(s, pc, "H3b_" + coda.Replace(' ', '_').Replace("'", ""));
            Assert.True(s.Posta.Cercate.Count == posta && pc.Chiesti.Count == 0 && s.Detto.Count == detto, t);
        }
    }

    // ---------------------------------------------------------------- 4
    [Fact]
    public void H4_EcoStorpiataArrivataDopo_NonApreIlFile()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, cerca la bolletta", wake: true);
            Assert.Contains("La prima è", s.UltimaRisposta);
            s.Passano(1);
            // frase cominciata mentre parlava (eco=true) e consegnata quando ha finito: la sua voce storpiata
            s.Conv.Sentito("accanto le prime bolle", wake: false, eco: true);
            s.Conv.Finito().Wait();
            var t = Tutto(s, pc, "H4_eco");
            Assert.True(pc.Aperti.Count == 0 && !s.Azioni.Any(a => a.Azione == Azione.Apri), t);
        }
    }

    [Theory]
    [InlineData("secondo me domani piove", 60)]
    [InlineData("per la prima volta in italia", 60)]
    [InlineData("è arrivato ultimo al traguardo", 90)]
    public void H4_OrdinaleInUnaFraseQualsiasi_NonApreIlFile(string frase, int dopo)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, cerca la bolletta", wake: true);
            s.Passano(8); s.Silenzio();
            Microfono(s, frase, dopo);
            var t = Tutto(s, pc, "H4_" + frase.Split(' ')[0] + dopo);
            Assert.True(pc.Aperti.Count == 0 && !s.Azioni.Any(a => a.Azione == Azione.Apri), t);
        }
    }

    // ---------------------------------------------------------------- 5
    [Theory]
    [InlineData("no ground")]
    [InlineData("no nient'altro")]
    [InlineData("no trovo")]
    [InlineData("altre")]
    [InlineData("no grazie")]          // controllo: deve chiudere senza cercare
    public void H5_DopoRicercaMail_NoPiuRumore_NonRicerca(string frase)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
            s.Passano(3);
            s.Dice("no", wake: false);
            Assert.Equal("Va bene. Ti serve altro?", s.UltimaRisposta);
            int posta = s.Posta.Cercate.Count;
            Microfono(s, frase, 2);
            if (frase == "altre") Microfono(s, frase, 3);
            var t = Tutto(s, pc, "H5_" + frase.Replace(' ', '_').Replace("'", ""));
            Assert.True(s.Posta.Cercate.Count == posta && pc.Chiesti.Count == 0, t);
        }
    }

    // ---------------------------------------------------------------- 6
    [Fact]
    public void H6A_CheMailCerchi_EcoStorpiata_NonCerca()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, cerca una mail", wake: true);
            Assert.StartsWith("Che mail cerchi?", s.UltimaRisposta);
            int posta = s.Posta.Cercate.Count;
            s.Passano(1);
            s.Conv.Sentito("di cosa parla oppure dimmi le ultimi", wake: false, eco: true);
            s.Conv.Finito().Wait();
            var t = Tutto(s, pc, "H6A_eco");
            Assert.True(s.Posta.Cercate.Count == posta && pc.Chiesti.Count == 0, t);
        }
    }

    [Theory]
    [InlineData("dimmi le ultime")]
    [InlineData("le ultime")]
    [InlineData("di cosa parla")]
    [InlineData("oppure dimmi")]
    public void H6A_CheMailCerchi_CodaNonMarcata_NonCercaParoleSue(string coda)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, cerca una mail", wake: true);
            int posta = s.Posta.Cercate.Count;
            Microfono(s, coda, 1);
            var t = Tutto(s, pc, "H6A_" + coda.Replace(' ', '_'));
            // "le ultime" puo' mostrare le ultime (ricerca vuota): il difetto e' cercare le SUE parole o andare nel computer
            Assert.True(s.Posta.Cercate.Skip(posta).All(c => c.Trim().Length == 0) && pc.Chiesti.Count == 0, t);
        }
    }

    [Theory]
    [InlineData("tisane altro", "MAIL")]
    [InlineData("ti serve altro", "MAIL")]
    [InlineData("chi sia una altra", "MAIL")]
    [InlineData("tisane altro", "ALTRO")]      // controllo
    public void H6B_ClassificatoreMail_SuCodaStorpiata_NonCerca(string coda, string classe)
    {
        var (s, pc) = Nuovo(classe);
        using (s)
        {
            s.Dice("Ehi Ghiotto, che ore sono", wake: true);
            Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
            int detto = s.Detto.Count;
            Microfono(s, coda, 1);
            var t = Tutto(s, pc, "H6B_" + classe + "_" + coda.Replace(' ', '_'));
            Assert.True(s.Posta.Cercate.Count == 0 && pc.Chiesti.Count == 0 && s.Detto.Count == detto, t);
        }
    }
}
