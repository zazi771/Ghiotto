using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// Revisione, APP-2: l'elenco PROVVISORIO - quello che compare mentre il papa' scrive nella barra, senza Invio, coi numeri rossi
/// come l'elenco vero - adesso il cervello lo conosce (Conversazione.ElencoDalVivo + IScena.ElencoProvvisorioAperto).
/// Finche' e' sullo schermo, una scelta DETTA ("Ehi Ghiotto, apri la seconda") parla di lui: apre la sua seconda riga, non la
/// seconda della ricerca di cinque minuti prima. Quando cambia vale quello nuovo; quando se ne va non ne resta niente.
/// Quello che si SCRIVE non sceglie mai da li' (nella barra un numero e' testo), e tutto il resto e' come prima: detto chiaro,
/// dall'elenco vero che si e' chiuso da solo si sceglie ancora per dieci minuti.
/// </summary>
public class RevElencoSulloSchermoTests
{
    const string NonCapito = "Scusa, non ho capito. Me lo ripeti?";
    const string EccoQua = "Ecco qua. Ti serve altro?";

    static (Simulatore s, ComputerFinto pc) Nuovo()
    {
        var s = new Simulatore();
        var pc = new ComputerFinto();
        s.Cervello.Computer = pc;
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        return (s, pc);
    }

    static FileTrovato Foto(string nome) => new("file", nome, @"C:\Foto\Mare\" + nome, @"C:\Foto\Mare", new DateTime(2026, 8, 10), @"C:\Foto\Mare\" + nome);
    static readonly FileTrovato[] Mare = { Foto("mare 1.jpg"), Foto("mare 2.jpg"), Foto("mare 3.jpg") };
    static readonly FileTrovato[] Monti = { Foto("monti 1.jpg"), Foto("monti 2.jpg") };
    const string CartellaBollette = @"C:\Users\Mario\Documents\Bollette";

    static MailTrovata Mail(int giorno, string mittente, string oggetto, string file) =>
        new(new DateTime(2026, 12, giorno, 9, 0, 0), mittente, oggetto, Array.Empty<string>(), null, SalvaMail: () => file);
    static readonly MailTrovata[] Ospedale =
    {
        Mail(12, "Ospedale San Paolo", "Referto pronto", "referto.eml"),
        Mail(9, "Ospedale San Paolo", "Prenotazione visita", "prenotazione.eml"),
        Mail(2, "CUP", "Ospedale: promemoria", "promemoria.eml"),
    };

    static List<string> Aperte(Simulatore s) => s.Azioni.Where(a => a.Azione == Azione.Apri).Select(a => a.Dato ?? "").ToList();
    static List<string> MailAperte(Simulatore s) => s.Azioni.Where(a => a.Azione == Azione.ApriMail).Select(a => a.Dato ?? "").ToList();

    // ---------------------------------------------------------------- a voce si sceglie da quello che si vede

    [Theory]
    [InlineData("apri la seconda", 1)]
    [InlineData("la seconda", 1)]
    [InlineData("apri la 2", 1)]
    [InlineData("apri il 3", 2)]
    [InlineData("la prima", 0)]
    [InlineData("aprimi la terza", 2)]
    [InlineData("la numero due", 1)]
    [InlineData("il 2", 1)]
    [InlineData("due", 1)]
    [InlineData("l'ultima", 2)]
    public void DalVivo_AVoce_SiSceglieDaQuelloCheSiVede(string frase, int quale)
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.DalVivo(Mare);
            s.Voce(frase);
            Assert.True(s.UltimaRisposta == EccoQua, s.ToString());
            Assert.Equal(new[] { Mare[quale].Apri }, Aperte(s));
        }
    }

    [Theory]
    [InlineData(5)]     // l'elenco della ricerca di prima si e' chiuso da solo da un pezzo
    [InlineData(1)]     // o c'era ancora, e quello di mentre scrive ha preso il suo posto sullo schermo
    public void DopoUnaRicercaDiPrima_ApriLaSeconda_ApreQuellaCheSiVede(int minutiDopo)
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.Voce("cerca la bolletta");
            Assert.StartsWith("Ho trovato 2 cose", s.UltimaRisposta);
            s.Passano(minutiDopo * 60);
            s.DalVivo(Mare);     // adesso scrive "foto mare" nella barra, senza Invio
            s.Voce("apri la seconda");
            Assert.True(s.UltimaRisposta == EccoQua, s.ToString());
            Assert.Equal(new[] { Mare[1].Apri }, Aperte(s));
        }
    }

    [Fact]
    public void DalVivo_PiuCoseEAprila_ChiedeQuale_ENonApreLaPrimaDiNascosto()
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.DalVivo(Mare);
            s.Voce("aprila");
            Assert.True(s.UltimaRisposta == "Quale? Dimmi il numero.", s.ToString());
            Assert.Empty(Aperte(s));
            s.Risponde("la terza");
            Assert.True(s.UltimaRisposta == EccoQua, s.ToString());
            Assert.Equal(new[] { Mare[2].Apri }, Aperte(s));
        }
    }

    [Fact]
    public void DalVivo_UnaCosaSola_AprilaLaApre()
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.DalVivo(Mare[0]);
            s.Voce("aprila");
            Assert.True(s.UltimaRisposta == EccoQua, s.ToString());
            Assert.Equal(new[] { Mare[0].Apri }, Aperte(s));
        }
    }

    [Fact]
    public void DalVivo_NumeroTroppoGrande_DiceQuanteSono_EPoiSiSceglie()
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.DalVivo(Mare);
            s.Voce("apri la quinta");
            Assert.True(s.UltimaRisposta == "Nella lista ce ne sono solo 3.", s.ToString());
            Assert.Empty(Aperte(s));
            s.Risponde("la seconda");
            Assert.Equal(new[] { Mare[1].Apri }, Aperte(s));
        }
    }

    [Fact]
    public void DalVivo_Cambia_ValeQuelloNuovo()
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.DalVivo(Mare);
            s.Voce("apri la seconda");
            s.Passano(20);
            s.DalVivo(Monti);       // ha scritto un'altra parola: sullo schermo adesso c'e' questo
            s.Voce("apri la prima");
            Assert.Equal(new[] { Mare[1].Apri, Monti[0].Apri }, Aperte(s));
            s.Passano(20);
            s.Voce("apri la terza");
            Assert.True(s.UltimaRisposta == "Nella lista ce ne sono solo 2.", s.ToString());
        }
    }

    [Fact]
    public void DalVivo_DopoQualeLElencoCambia_SiSceglieDaQuelloNuovo()
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.DalVivo(Mare);
            s.Voce("aprila");
            Assert.True(s.UltimaRisposta == "Quale? Dimmi il numero.", s.ToString());
            s.DalVivo(Monti);
            s.Risponde("la seconda");
            Assert.Equal(new[] { Monti[1].Apri }, Aperte(s));
        }
    }

    // ---------------------------------------------------------------- quando se ne va non ne resta niente

    [Theory]
    [InlineData("apri la prima")]
    [InlineData("la seconda")]
    [InlineData("apri la 2")]
    [InlineData("aprila")]
    [InlineData("2")]
    public void DalVivo_Tolto_NonNeRestaNiente(string frase)
    {
        // (la frase fa quello che fa quando non c'e' nessun elenco: di solito "Scusa, non ho capito")
        string senzaElenco;
        {
            var (s0, _) = Nuovo();
            using (s0) { s0.Voce(frase); senzaElenco = s0.UltimaRisposta; Assert.Empty(Aperte(s0)); }
        }
        if (frase != "apri la 2") Assert.Equal(NonCapito, senzaElenco);
        foreach (var comeSeNeVa in new[] { "tolto", "chiuso da solo", "chiuso dal papà" })
        {
            var (s, _) = Nuovo();
            using (s)
            {
                s.Voce("cerca la bolletta");
                s.Passano(30);
                s.DalVivo(Mare);
                s.Voce("apri la seconda");
                Assert.Equal(new[] { Mare[1].Apri }, Aperte(s));
                if (comeSeNeVa == "tolto") { s.Passano(30); s.DalVivoTolto(); }      // la barra e' stata svuotata
                else if (comeSeNeVa == "chiuso da solo") s.Passano(4 * 60);
                else { s.Passano(30); s.ProvvisorioFinoA = null; }
                s.Voce(frase);
                // ne' una riga dell'elenco provvisorio, ne' una della ricerca di prima (di cui lui aveva preso il posto)
                Assert.True(s.UltimaRisposta == senzaElenco, comeSeNeVa + "\n" + s);
                Assert.Equal(new[] { Mare[1].Apri }, Aperte(s));
            }
        }
    }

    [Fact]
    public void DalVivo_DopoQualeSeNeVa_LaDomandaNonRestaAperta()
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.DalVivo(Mare);
            s.Voce("aprila");
            Assert.True(s.UltimaRisposta == "Quale? Dimmi il numero.", s.ToString());
            s.DalVivoTolto();
            s.Voce("la seconda");
            Assert.True(s.UltimaRisposta == NonCapito, s.ToString());
            Assert.Empty(Aperte(s));
            Assert.False(s.Cervello.AspettaParole);      // "Quale? Dimmi il numero." non e' rimasta aperta
        }
    }

    [Fact]
    public void DalVivo_PoiUnaRicercaVera_SiSceglieDaQuella()
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.DalVivo(Mare);
            s.Voce("apri la seconda");
            s.Passano(20);
            s.Voce("cerca la bolletta");      // l'elenco vero prende il posto di quello provvisorio
            Assert.StartsWith("Ho trovato 2 cose", s.UltimaRisposta);
            s.Passano(20);
            s.Voce("apri la seconda");
            Assert.Equal(2, Aperte(s).Count);
            Assert.StartsWith(CartellaBollette, Aperte(s)[1]);
            // e l'elenco vero resta quello che e' anche dopo: detto chiaro vale ancora quando si e' chiuso da solo
            s.Passano(4 * 60);
            s.Voce("apri la prima");
            Assert.Equal(3, Aperte(s).Count);
            Assert.StartsWith(CartellaBollette, Aperte(s)[2]);
        }
    }

    // ---------------------------------------------------------------- con un tasto acceso: gli impegni, le mail, "Niente tra i video"

    [Theory]
    [InlineData("apri la seconda")]
    [InlineData("2")]
    [InlineData("la seconda")]
    [InlineData("il secondo")]
    public void DalVivo_ColTastoCalendario_SiSceglieLImpegno(string frase)
    {
        var (s, _) = Nuovo();
        using (s)
        {
            var dentista = s.Metti("il dentista", 2, 15);
            var oculista = s.Metti("l'oculista", 9, 11);
            s.DalVivo(new[] { dentista, oculista });
            s.Voce(frase);
            Assert.True(s.UltimaRisposta.Contains("oculista") && s.Azioni[^1].Evidenzia == oculista.Id, s.ToString());
        }
    }

    [Theory]
    [InlineData("apri la seconda", "prenotazione.eml")]
    [InlineData("la terza", "promemoria.eml")]
    [InlineData("apri la 2", "prenotazione.eml")]
    [InlineData("la prima", "referto.eml")]
    [InlineData("l'ultima", "referto.eml")]          // come per l'elenco vero delle mail: l'ultima arrivata e' la prima della lista
    [InlineData("la più recente", "referto.eml")]
    public void DalVivo_ColTastoEmail_SiSceglieLaMail(string frase, string aperta)
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.Voce("cerca la mail di paypal");     // la ricerca di prima: tre mail di PayPal
            s.Passano(60);
            s.DalVivo(Ospedale, "ospedale");
            s.Voce(frase);
            Assert.True(s.UltimaRisposta == "Ecco la mail. Ti serve altro?", s.ToString());
            Assert.Equal(new[] { aperta }, MailAperte(s));
        }
    }

    [Fact]
    public void DalVivo_LeMail_QuandoSeNeVanno_NonNeRestaNiente()
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.DalVivo(Ospedale, "ospedale");
            s.Voce("apri la seconda");
            Assert.Equal(new[] { "prenotazione.eml" }, MailAperte(s));
            s.Passano(30);
            s.DalVivoTolto();
            foreach (var frase in new[] { "apri la prima", "la terza", "aprila" })
            {
                s.Voce(frase);
                Assert.True(s.UltimaRisposta == NonCapito, frase + "\n" + s);
                s.Passano(10);
            }
            Assert.Single(MailAperte(s));
        }
    }

    [Theory]
    [InlineData("apri la seconda")]
    [InlineData("la prima")]
    [InlineData("aprila")]
    [InlineData("2")]
    public void DalVivo_NienteTraIVideo_NonCENienteDaScegliere(string frase)
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.Voce("cerca la bolletta");
            s.Passano(60);
            s.DalVivoNiente();      // tasto Video acceso, "ospedale" scritto: "Niente tra i video" al posto dell'elenco di prima
            s.Voce(frase);
            Assert.True(s.UltimaRisposta == NonCapito, s.ToString());
            Assert.Empty(Aperte(s));
        }
    }

    // ---------------------------------------------------------------- quello che si scrive non sceglie da li'

    [Theory]
    [InlineData("2")]
    [InlineData("la seconda")]
    [InlineData("apri la 3")]
    [InlineData("aprila")]
    public void DalVivo_QuelloCheSiScrive_NonSceglieDaLi(string scritto)
    {
        // (nella barra un numero e' testo: con l'elenco provvisorio davanti, scritto e Invio fa quello che fa senza)
        string senza;
        {
            var (s0, _) = Nuovo();
            using (s0) { s0.Scrive(scritto); senza = s0.UltimaRisposta; Assert.Empty(Aperte(s0)); }
        }
        var (s, _) = Nuovo();
        using (s)
        {
            s.DalVivo(Mare);
            s.Scrive(scritto);
            Assert.True(s.UltimaRisposta == senza, s.ToString());
            Assert.Empty(Aperte(s));
        }
    }

    [Theory]
    [InlineData("2")]
    [InlineData("la terza")]
    public void DalVivo_DopoUnaSceltaAVoce_QuelloCheSiScriveNonSceglieDaLi(string scritto)
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.DalVivo(Mare);
            s.Voce("apri la seconda");
            s.Passano(10);
            s.Scrive(scritto);      // (Invio subito: l'elenco provvisorio e' ancora li' per un attimo)
            Assert.Equal(new[] { Mare[1].Apri }, Aperte(s));
        }
    }

    [Theory]
    [InlineData("la seconda")]
    [InlineData("apri il 2")]
    [InlineData("numero 2")]
    public void ElencoVeroChiusoDaSolo_ScrittoChiaro_ValeAncora_AncheSeMentreScriveComparePerUnAttimoQuelloProvvisorio(string scritto)
    {
        // (come SceltaColNumeroTests.ElencoChiuso_DettoChiaro_ValeAncoraPerDieciMinuti, ma com'e' nell'app vera: mentre scrive
        // "la seconda" lettera per lettera, il computer trova qualcosa anche con quelle lettere e lo fa vedere)
        var (s, _) = Nuovo();
        using (s)
        {
            s.Scrive("bolletta");
            s.Passano(4 * 60);
            s.DalVivo(Mare);
            s.Scrive(scritto);
            Assert.True(s.UltimaRisposta == EccoQua, s.ToString());
            Assert.StartsWith(CartellaBollette, Assert.Single(Aperte(s)));
        }
    }

    // ---------------------------------------------------------------- quello che non cambia

    [Fact]
    public void ComparsoETolto_SenzaSceglierne_LElencoDiPrimaValeComePrima()
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.Voce("cerca la bolletta");
            s.Passano(60);
            s.DalVivo(Mare);        // scrive qualcosa...
            s.Passano(10);
            s.DalVivoTolto();       // ...e cancella: nessuno ha scelto niente dall'elenco provvisorio
            s.Voce("apri la seconda");
            Assert.True(s.UltimaRisposta == EccoQua, s.ToString());
            Assert.StartsWith(CartellaBollette, Assert.Single(Aperte(s)));
        }
    }

    [Theory]
    [InlineData("che ore sono")]
    [InlineData("che impegni ho domani")]
    [InlineData("grazie")]
    public void DalVivo_UnaFraseCheNonSceglie_NonToccaNiente(string frase)
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.Voce("cerca la bolletta");
            s.Passano(60);
            s.DalVivo(Mare);
            s.Voce(frase);
            Assert.Empty(Aperte(s));
            s.Passano(10);
            s.DalVivoTolto();
            s.Voce("apri la seconda");       // l'elenco di prima e' ancora quello di prima
            Assert.StartsWith(CartellaBollette, Assert.Single(Aperte(s)));
        }
    }

    [Fact]
    public void DalVivo_UnAltraDomandaAperta_IlNumeroRispondeAQuella()
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.Voce("ricordami il dentista domani");
            Assert.True(s.UltimaRisposta.EndsWith("?"), s.ToString());       // "A che ora?"
            s.DalVivo(Mare);
            s.Risponde("alle 3");
            Assert.Empty(Aperte(s));
            Assert.DoesNotContain("Ecco qua", s.UltimaRisposta);
        }
    }

    [Fact]
    public void DalVivo_LaSuaDomandaSullaCosaTrovataPrima_IlSiRispondeAQuella()
    {
        // "Vuoi che lo apra?" e' una domanda sua su UNA cosa: il si' risponde a quella, non sceglie dall'elenco provvisorio
        var (s, _) = Nuovo();
        using (s)
        {
            s.Voce("cerca il referto");
            Assert.EndsWith("?", s.UltimaRisposta);
            s.DalVivo(Mare);
            s.Risponde("sì");
            Assert.EndsWith("Referto emocromo.pdf", Assert.Single(Aperte(s)));
        }
    }
}
