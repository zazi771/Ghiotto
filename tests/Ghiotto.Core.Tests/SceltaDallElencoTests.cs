using Ghiotto.Core;

namespace Ghiotto.Core.Tests;

/// <summary>Quello che serve alle prove sulla ricerca: il computer finto e i nomi delle cose che trova.</summary>
static class RicercaBanco
{
    public const string Nov = @"C:\Users\Mario\Documents\Bollette\Bolletta Enel luce novembre 2026.pdf";
    public const string Ott = @"C:\Users\Mario\Documents\Bollette\Bolletta Enel luce ottobre 2026.pdf";
    public const string Referto = @"C:\Users\Mario\Documents\Salute\Referto emocromo.pdf";
    public static string Foto(int i) => $@"C:\Users\Mario\Pictures\Natale 2025\IMG_20251225_{i}.jpg";
    public const string Trovati = "Ho trovato i seguenti risultati.";
    public const string Quale = "Quale? Dimmi il numero.";
    public const string NonCapito = "Scusa, non ho capito. Me lo ripeti?";

    /// <summary>vero = col classificatore dell'app (se c'e'), senno' con quello finto che non riconosce niente.</summary>
    public static (Simulatore s, ComputerFinto pc) Nuovo(bool vero = false)
    {
        var s = new Simulatore();
        var pc = new ComputerFinto();
        s.Cervello.Computer = pc;
        if (!vero) s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        return (s, pc);
    }

    /// <summary>La frase detta a voce col nome davanti, oppure scritta nella barra.</summary>
    public static void Manda(this Simulatore s, string frase, bool scritto)
    {
        if (scritto) s.Scrive(frase); else s.Dice("Ehi Ghiotto, " + frase, wake: true);
    }

    public static bool HaAperto(this Simulatore s) => s.Azioni.Any(a => a.Azione is Azione.Apri or Azione.ApriMail);

    /// <summary>E' partito il discorso dell'appuntamento: l'ha segnato, oppure sta chiedendo qualcosa per segnarlo
    /// ("... giusto?", "A che ora?", "Di mattina o di sera?"). Non dice come va a finire: quello lo provano altre prove.</summary>
    public static bool AppuntamentoAvviato(this Simulatore s)
    {
        var detto = s.UltimaRisposta.TrimEnd();
        return s.Arch.Tutti().Count > 0 || detto.EndsWith("?") && !detto.EndsWith("Ti serve altro?") && detto != NonCapito;
    }
}

/// <summary>
/// Dopo un elenco con piu' cose trovate nel computer non resta nessuna domanda nascosta: un "si'" non apre niente,
/// "aprila" senza dire quale chiede "Quale? Dimmi il numero.". Con UNA cosa sola resta "Vuoi che la apra?".
/// </summary>
public class NienteDomandaNascostaTests
{
    [Theory]
    [InlineData("cerca la bolletta", false)]
    [InlineData("trovami la bolletta della luce", false)]
    [InlineData("cerca le foto di natale", false)]
    [InlineData("bolletta", true)]
    [InlineData("cerca bolletta", true)]
    [InlineData("natale", true)]
    [InlineData("foto di natale", true)]
    public void PiuCose_DiceSoloCheLeHaTrovate_ENonChiedeNiente(string frase, bool scritto)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Manda(frase, scritto);
            var r = s.Azioni[^1];
            Assert.True(r.File is { Count: > 1 }, s.ToString());
            Assert.Equal(RicercaBanco.Trovati, r.Voce);                       // a voce (e nel fumetto) solo la frase corta
            Assert.StartsWith($"Ho trovato {r.File!.Count} cose", s.UltimaRisposta);
            Assert.DoesNotContain("?", s.UltimaRisposta);                      // nessuna domanda, nemmeno scritta
            Assert.DoesNotContain("Ti serve altro", s.UltimaRisposta);
            Assert.False(s.Cervello.AspettaRisposta);
            Assert.False(s.Cervello.AspettaParole);
            Assert.Empty(pc.Aperti);
            // (ASCOLTO-30: e' in piedi, quindi ascolta anche senza il nome come dopo ogni sua frase; dopo 30 secondi senza
            // sentire niente lo dice e torna a dormire. Prima di ASCOLTO-5 dopo un elenco senza il nome non ascoltava per niente)
            Assert.Equal(ModoAscolto.Comando, s.Modo);
            s.Passano(30);
            Assert.True(s.Dorme && s.Nascosto, s.ToString());
            Assert.Equal(ModoAscolto.ParolaMagica, s.Modo);                    // poi a voce senza il nome non sta ascoltando
            Assert.Empty(pc.Aperti);
        }
    }

    /// <summary>Il "si'" (in tutti i modi) dopo l'elenco non apre la prima cosa: non c'era nessuna domanda.
    /// (PD-3: un si' e basta - tutta la frase - adesso chiede "Quale? Dimmi il numero.", come "aprila"; prima rispondeva
    /// "Ok! Ti serve altro?" come se l'elenco non ci fosse. Le parole che da sole non sono un si' per lui restano com'erano.)</summary>
    [Theory]
    [InlineData("sì", true)]
    [InlineData("si", true)]
    [InlineData("Sì.", true)]
    [InlineData("sì sì", true)]
    [InlineData("sì grazie", true)]
    [InlineData("ok", true)]
    [InlineData("okay", true)]
    [InlineData("va bene", true)]
    [InlineData("certo", true)]
    [InlineData("esatto", true)]
    [InlineData("giusto", false)]
    [InlineData("d'accordo", false)]
    [InlineData("sì dai", true)]
    [InlineData("volentieri", false)]
    public void PiuCose_IlSi_NonApreNiente(string si, bool chiedeQuale)
    {
        foreach (var scritto in new[] { true, false })
        foreach (var cerca in new[] { "bolletta", "natale" })
        {
            var (s, pc) = RicercaBanco.Nuovo();
            using (s)
            {
                s.Manda(scritto ? cerca : "cerca " + cerca, scritto);
                s.Manda(si, scritto);
                Assert.True(pc.Aperti.Count == 0 && !s.HaAperto(), s.ToString());
                Assert.True(chiedeQuale == (s.UltimaRisposta == RicercaBanco.Quale), s.ToString());
            }
        }
    }

    /// <summary>A voce senza il nome, dopo un elenco di piu' cose, una volta tornato a dormire (30 secondi senza sentire niente)
    /// Ghiotto non sta ascoltando: non risponde e non apre (ASCOLTO-30: finche' e' in piedi ascolta, vedi
    /// RevAscoltoInPiediTests; con ASCOLTO-5 ascoltava solo 5 secondi, e prima dopo un elenco non ascoltava per niente).</summary>
    [Theory]
    [InlineData("sì")]
    [InlineData("ok")]
    [InlineData("aprila")]
    [InlineData("la prima")]
    [InlineData("la seconda")]
    [InlineData("2")]
    [InlineData("apri la seconda")]
    [InlineData("no")]
    [InlineData("grazie")]
    public void PiuCose_AVoceSenzaNome_TornatoADormire_NonRispondeENonApre(string frase)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, cerca la bolletta", wake: true);
            s.Passano(31);
            Assert.True(s.Dorme && s.Nascosto, s.ToString());
            int detto = s.Detto.Count;
            s.Dice(frase, wake: false);
            Assert.True(s.Detto.Count == detto, s.ToString());
            Assert.Empty(pc.Aperti);
            Assert.False(s.HaAperto());
        }
    }

    [Theory]
    [InlineData("sì", true)]
    [InlineData("sì", false)]
    [InlineData("ok", true)]
    [InlineData("va bene", false)]
    public void PiuCose_IlSi_ChiedeQuale_SenzaElencoRestaUnSi(string si, bool scritto)
    {
        // (PD-3: prima il "si'" davanti all'elenco rispondeva come senza elenco, "Ok! Ti serve altro?", e il papa' non sapeva
        // come aprire; adesso davanti all'elenco di piu' cose chiede quale. Senza aver cercato niente resta un si' e basta.)
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Manda(scritto ? "bolletta" : "cerca la bolletta", scritto);
            s.Manda(si, scritto);
            Assert.Equal(RicercaBanco.Quale, s.UltimaRisposta);
            var (s2, _) = RicercaBanco.Nuovo();
            using (s2)
            {
                s2.Manda(si, scritto);
                Assert.Equal("Ok! Ti serve altro?", s2.UltimaRisposta);         // lo stesso "si'" detto senza aver cercato niente
            }
            Assert.Empty(pc.Aperti);
        }
    }

    /// <summary>Dopo il "si'" che non apre niente l'elenco e' ancora li': si sceglie col numero.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PiuCose_DopoIlSi_SiSceglieAncoraColNumero(bool scritto)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Manda(scritto ? "bolletta" : "cerca la bolletta", scritto);
            s.Manda("sì", scritto);
            Assert.Empty(pc.Aperti);
            s.Manda("la seconda", scritto);
            Assert.Equal(new[] { RicercaBanco.Ott }, pc.Aperti);
            Assert.StartsWith("Ecco qua.", s.UltimaRisposta);
        }
    }

    // ------------------------------------------------------------------ una cosa sola: resta com'era
    [Theory]
    [InlineData("cerca il referto", false)]
    [InlineData("trovami il referto delle analisi", false)]
    [InlineData("referto", true)]
    [InlineData("cerca referto", true)]
    public void UnaCosaSola_ChiedeAncoraSeAprirla(string frase, bool scritto)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Manda(frase, scritto);
            Assert.EndsWith("Vuoi che la apra?", s.UltimaRisposta);
            Assert.EndsWith(RicercaBanco.Trovati, s.Azioni[^1].Voce);          // (davanti puo' esserci "Non ho trovato la parola esatta...")
            Assert.True(s.Cervello.AspettaRisposta);
            Assert.Empty(pc.Aperti);
        }
    }

    [Theory]
    [InlineData("sì")]
    [InlineData("ok")]
    [InlineData("va bene")]
    [InlineData("certo")]
    [InlineData("aprila")]
    [InlineData("aprilo")]
    [InlineData("apri")]
    [InlineData("apri pure")]
    [InlineData("sì aprila")]
    [InlineData("la prima")]
    [InlineData("1")]
    [InlineData("aprile")]
    public void UnaCosaSola_IlSiLaApre_AncheSenzaNome(string si)
    {
        foreach (var modo in new[] { "scritto", "col nome", "senza nome" })
        {
            var (s, pc) = RicercaBanco.Nuovo();
            using (s)
            {
                if (modo == "scritto") s.Scrive("referto"); else s.Dice("Ehi Ghiotto, cerca il referto", wake: true);
                if (modo == "scritto") s.Scrive(si); else if (modo == "col nome") s.Dice("Ehi Ghiotto, " + si, wake: true); else s.Dice(si, wake: false);
                Assert.True(pc.Aperti.SequenceEqual(new[] { RicercaBanco.Referto }), modo + "\n" + s);
                Assert.StartsWith("Ecco qua.", s.UltimaRisposta);
            }
        }
    }

    [Theory]
    [InlineData("no")]
    [InlineData("no grazie")]
    [InlineData("non aprirla")]
    [InlineData("non serve")]
    public void UnaCosaSola_IlNoNonLaApre(string no)
    {
        foreach (var scritto in new[] { true, false })
        {
            var (s, pc) = RicercaBanco.Nuovo();
            using (s)
            {
                s.Manda(scritto ? "referto" : "cerca il referto", scritto);
                if (scritto) s.Scrive(no); else s.Dice(no, wake: false);
                Assert.Empty(pc.Aperti);
                Assert.StartsWith("Va bene.", s.UltimaRisposta);
            }
        }
    }

    [Fact]
    public void UnaCosaSola_UnNumeroTroppoAlto_DiceCheCeNEUnaSola()
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Scrive("referto");
            s.Scrive("2");
            Assert.Equal("Nella lista ce n'è una sola.", s.UltimaRisposta);
            Assert.Empty(pc.Aperti);
            s.Scrive("1");
            Assert.Equal(new[] { RicercaBanco.Referto }, pc.Aperti);
        }
    }
}

/// <summary>"aprila" / "aprilo" / "apri" / "aprimela" senza dire quale, subito dopo un elenco di piu' cose:
/// "Quale? Dimmi il numero." e poi vale una scelta, oppure "niente".</summary>
public class QualeDimmiIlNumeroTests
{
    [Theory]
    [InlineData("aprila")]
    [InlineData("aprilo")]
    [InlineData("apri")]
    [InlineData("aprimela")]
    [InlineData("aprimelo")]
    [InlineData("aprimi")]
    [InlineData("apri pure")]
    [InlineData("aprila pure")]
    [InlineData("apri quella")]
    [InlineData("apri questo")]
    [InlineData("aprire")]
    [InlineData("fammela vedere")]
    [InlineData("fammelo vedere")]
    [InlineData("mostramela")]
    [InlineData("sì aprila")]
    [InlineData("ok aprila")]
    [InlineData("dai aprila")]
    [InlineData("aprila per favore")]
    [InlineData("aprila grazie")]
    [InlineData("aprila subito")]
    [InlineData("voglio che la apra")]
    [InlineData("vorrei aprirla")]
    [InlineData("Aprila!")]
    [InlineData("aprile")]              // "apri le", non il mese: l'elenco e' li' davanti
    [InlineData("aprili")]
    public void ApriSenzaDireQuale_ChiedeQuale(string apri)
    {
        foreach (var scritto in new[] { true, false })
        foreach (var cerca in new[] { "bolletta", "natale" })
        {
            var (s, pc) = RicercaBanco.Nuovo();
            using (s)
            {
                s.Manda(scritto ? cerca : "cerca " + cerca, scritto);
                s.Manda(apri, scritto);
                Assert.True(s.UltimaRisposta == RicercaBanco.Quale, (scritto ? "scritto" : "a voce") + "\n" + s);
                Assert.Empty(pc.Aperti);
                Assert.False(s.HaAperto());
                Assert.True(s.Cervello.AspettaRisposta);                       // adesso la risposta vale anche senza il nome
                Assert.Equal(ModoAscolto.Comando, s.Modo);
            }
        }
    }

    /// <summary>La risposta a "Quale? Dimmi il numero." apre quella riga (a voce senza nome, col nome, scritta).</summary>
    [Theory]
    [InlineData("2", 2)]
    [InlineData("due", 2)]
    [InlineData("il 2", 2)]
    [InlineData("la 2", 2)]
    [InlineData("numero 2", 2)]
    [InlineData("la numero due", 2)]
    [InlineData("la seconda", 2)]
    [InlineData("il secondo", 2)]
    [InlineData("seconda", 2)]
    [InlineData("apri la seconda", 2)]
    [InlineData("apri il 2", 2)]
    [InlineData("sì la seconda", 2)]
    [InlineData("la seconda grazie", 2)]
    [InlineData("la 2 per favore", 2)]
    [InlineData("1", 1)]
    [InlineData("uno", 1)]
    [InlineData("la prima", 1)]
    [InlineData("il primo", 1)]
    [InlineData("la numero uno", 1)]
    [InlineData("3", 3)]
    [InlineData("tre", 3)]
    [InlineData("la terza", 3)]
    [InlineData("aprimi la terza", 3)]
    [InlineData("l'ultima", 3)]
    [InlineData("l'ultimo", 3)]
    public void AllaDomandaQuale_UnaScelta_ApreQuella(string scelta, int riga)
    {
        foreach (var modo in new[] { "scritto", "col nome", "senza nome" })
        {
            var (s, pc) = RicercaBanco.Nuovo();
            using (s)
            {
                s.Manda(modo == "scritto" ? "natale" : "cerca natale", modo == "scritto");
                s.Manda("aprila", modo == "scritto");
                Assert.Equal(RicercaBanco.Quale, s.UltimaRisposta);
                if (modo == "scritto") s.Scrive(scelta); else if (modo == "col nome") s.Dice("Ehi Ghiotto, " + scelta, wake: true); else s.Dice(scelta, wake: false);
                Assert.True(pc.Aperti.SequenceEqual(new[] { RicercaBanco.Foto(riga) }), modo + "\n" + s);
                Assert.Equal("Ecco qua. Ti serve altro?", s.UltimaRisposta);
                Assert.Equal(RicercaBanco.Foto(riga), s.Azioni[^1].Dato);
            }
        }
    }

    [Theory]
    [InlineData("niente")]
    [InlineData("no")]
    [InlineData("nulla")]
    [InlineData("nessuna")]
    [InlineData("nessuno")]
    [InlineData("lascia stare")]
    [InlineData("lascia perdere")]
    [InlineData("annulla")]
    [InlineData("non importa")]
    [InlineData("no niente")]
    [InlineData("no grazie")]
    [InlineData("niente grazie")]
    [InlineData("No.")]
    [InlineData("Niente!")]
    public void AllaDomandaQuale_Niente_NonApreNiente(string niente)
    {
        foreach (var modo in new[] { "scritto", "senza nome" })
        {
            var (s, pc) = RicercaBanco.Nuovo();
            using (s)
            {
                s.Manda(modo == "scritto" ? "bolletta" : "cerca la bolletta", modo == "scritto");
                s.Manda("aprila", modo == "scritto");
                if (modo == "scritto") s.Scrive(niente); else s.Dice(niente, wake: false);
                Assert.True(s.UltimaRisposta == "Va bene. Ti serve altro?", modo + "\n" + s);
                Assert.Empty(pc.Aperti);
                Assert.False(s.Cervello.AspettaParole);                        // la domanda "Quale?" e' chiusa
            }
        }
    }

    /// <summary>"si'" a "Quale?" non dice quale: lo richiede (mai la prima di nascosto), e poi il numero apre.</summary>
    [Theory]
    [InlineData("sì")]
    [InlineData("ok")]
    [InlineData("va bene")]
    [InlineData("certo")]
    [InlineData("aprila")]
    [InlineData("apri")]
    public void AllaDomandaQuale_IlSiNonBasta_LoRichiede(string si)
    {
        foreach (var modo in new[] { "scritto", "senza nome" })
        {
            var (s, pc) = RicercaBanco.Nuovo();
            using (s)
            {
                s.Manda(modo == "scritto" ? "bolletta" : "cerca la bolletta", modo == "scritto");
                s.Manda("aprila", modo == "scritto");
                if (modo == "scritto") s.Scrive(si); else s.Dice(si, wake: false);
                Assert.True(s.UltimaRisposta == RicercaBanco.Quale, modo + "\n" + s);
                Assert.Empty(pc.Aperti);
                if (modo == "scritto") s.Scrive("2"); else s.Dice("due", wake: false);
                Assert.Equal(new[] { RicercaBanco.Ott }, pc.Aperti);
            }
        }
    }

    /// <summary>Un numero che nell'elenco non c'e': una frase corta che dice quante sono, e la domanda resta.</summary>
    [Theory]
    [InlineData("3")]
    [InlineData("la terza")]
    [InlineData("il terzo")]
    [InlineData("5")]
    [InlineData("la quinta")]
    [InlineData("numero 7")]
    [InlineData("apri la 9")]
    [InlineData("25")]
    [InlineData("venti")]
    public void AllaDomandaQuale_FuoriLista_DiceQuanteSono_ELaDomandaResta(string scelta)
    {
        foreach (var modo in new[] { "scritto", "senza nome" })
        {
            var (s, pc) = RicercaBanco.Nuovo();
            using (s)
            {
                s.Manda(modo == "scritto" ? "bolletta" : "cerca la bolletta", modo == "scritto");
                s.Manda("aprila", modo == "scritto");
                if (modo == "scritto") s.Scrive(scelta); else s.Dice(scelta, wake: false);
                Assert.True(s.UltimaRisposta == "Nella lista ce ne sono solo 2.", modo + "\n" + s);
                Assert.Empty(pc.Aperti);
                Assert.True(s.Cervello.AspettaRisposta);
                if (modo == "scritto") s.Scrive("la seconda"); else s.Dice("la seconda", wake: false);
                Assert.Equal(new[] { RicercaBanco.Ott }, pc.Aperti);
            }
        }
    }

    [Fact]
    public void AllaDomandaQuale_UnaRichiestaNuovaColNome_SiFaQuella()
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, cerca la bolletta", wake: true);
            s.Dice("Ehi Ghiotto, aprila", wake: true);
            s.Dice("Ehi Ghiotto, che impegni ho domani", wake: true);
            Assert.StartsWith("Domani non hai impegni.", s.UltimaRisposta);
            Assert.Empty(pc.Aperti);
        }
    }

    [Theory]
    [InlineData("boh")]
    [InlineData("quella di ottobre")]
    [InlineData("restate con noi dopo la pubblicità")]
    public void AllaDomandaQuale_ParoleCheNonRispondono_SenzaNome_NonApronoELaDomandaResta(string frase)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, cerca la bolletta", wake: true);
            s.Dice("Ehi Ghiotto, aprila", wake: true);
            s.Dice(frase, wake: false);
            Assert.Empty(pc.Aperti);
            Assert.True(s.Cervello.AspettaParole, s.ToString());               // "Quale?" e' ancora li'
            s.Dice("la seconda", wake: false);
            Assert.Equal(new[] { RicercaBanco.Ott }, pc.Aperti);
        }
    }

    /// <summary>Il microfono risente la sua domanda: non risponde a se stesso, e la domanda resta.</summary>
    [Theory]
    [InlineData("quale dimmi il numero")]
    [InlineData("dimmi il numero")]
    [InlineData("quale")]
    [InlineData("il numero")]
    public void AllaDomandaQuale_LaSuaVoceRisentita_NonSceglieNiente(string eco)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, cerca la bolletta", wake: true);
            s.Dice("Ehi Ghiotto, aprila", wake: true);
            int detto = s.Detto.Count;
            s.Eco(eco);
            Assert.Empty(pc.Aperti);
            Assert.True(s.Detto.Count == detto, s.ToString());
            Assert.True(s.Cervello.AspettaParole);
            s.Dice("la prima", wake: false);
            Assert.Equal(new[] { RicercaBanco.Nov }, pc.Aperti);
        }
    }

    [Fact]
    public void AllaDomandaQuale_Grazie_Prego()
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Scrive("bolletta");
            s.Scrive("aprila");
            s.Scrive("grazie");
            Assert.Equal("Prego! Ti serve altro?", s.UltimaRisposta);
            Assert.Empty(pc.Aperti);
        }
    }

    /// <summary>"aprile tutte" lo dice chiaro: ne apre una alla volta, la prima (com'era). "aprile" e basta chiede quale.</summary>
    [Theory]
    [InlineData("aprile tutte", true)]
    [InlineData("aprili tutti", true)]
    [InlineData("aprile tutte", false)]
    public void AprileTutte_ApreLaPrima(string frase, bool scritto)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Manda(scritto ? "natale" : "cerca natale", scritto);
            s.Manda(frase, scritto);
            Assert.StartsWith("Ne apro una alla volta: ecco la prima.", s.UltimaRisposta);
            Assert.Equal(new[] { RicercaBanco.Foto(1) }, pc.Aperti);
        }
    }

    /// <summary>Senza un elenco davanti "aprila" non ha niente da aprire e "aprile" resta il mese.</summary>
    [Theory]
    [InlineData("aprila", true)]
    [InlineData("aprila", false)]
    [InlineData("apri", false)]
    public void SenzaElenco_AprilaNonChiedeQuale(string frase, bool scritto)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Manda(frase, scritto);
            Assert.NotEqual(RicercaBanco.Quale, s.UltimaRisposta);
            Assert.Empty(pc.Aperti);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SenzaElenco_AprileEIlMese(bool scritto)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Manda("aprile", scritto);
            Assert.Contains("aprile", s.UltimaRisposta);
            Assert.NotEqual(RicercaBanco.Quale, s.UltimaRisposta);
            Assert.Empty(pc.Aperti);
        }
    }

    /// <summary>Quando l'elenco non e' piu' sullo schermo (la finestra si chiude da sola dopo 3 minuti) "aprile" torna il mese.</summary>
    [Fact]
    public void ElencoChiuso_AprileTornaIlMese()
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Scrive("natale");
            s.Passano(4 * 60);
            s.Scrive("aprile");
            Assert.NotEqual(RicercaBanco.Quale, s.UltimaRisposta);
            Assert.Contains("aprile", s.UltimaRisposta);
            Assert.Empty(pc.Aperti);
        }
    }
}

/// <summary>Decisione 16: dall'elenco aperto si sceglie col numero ("2", "il 2", "la 2", "numero 2", "la numero due", "due",
/// "la seconda", "il secondo", "apri la seconda", "apri il 2", "aprimi la terza", "il primo", "l'ultima"), a voce e scritto.</summary>
public class SceltaColNumeroTests
{
    public static IEnumerable<object[]> Forme() => new (string, int)[]
    {
        ("2", 2), ("il 2", 2), ("la 2", 2), ("numero 2", 2), ("la numero due", 2), ("due", 2), ("la seconda", 2), ("il secondo", 2),
        ("apri la seconda", 2), ("apri il 2", 2), ("aprimi la terza", 3), ("il primo", 1), ("l'ultima", 3),
        ("1", 1), ("uno", 1), ("la prima", 1), ("3", 3), ("tre", 3), ("la terza", 3), ("terza", 3), ("il terzo", 3), ("l'ultimo", 3),
        ("n 2", 2), ("la numero 3", 3), ("il numero 1", 1), ("apri la numero 3", 3), ("apri la 3", 3), ("aprimi la 2", 2),
        ("fammi vedere la seconda", 2), ("mostrami la 2", 2), ("voglio la 2", 2), ("vorrei la terza", 3),
        ("la 3 grazie", 3), ("la seconda per favore", 2), ("sì la 2", 2), ("ok la terza", 3), ("allora la 2", 2),
        ("2.", 2), ("la 2!", 2), ("Apri La Seconda", 2), ("LA SECONDA", 2), ("il terzo file", 3), ("la seconda foto", 2), ("2 foto", 2),
        ("quella 2", 2), ("la 2 della lista", 2), ("il 3 dell'elenco", 3),
    }.Select(x => new object[] { x.Item1, x.Item2 });

    [Theory]
    [MemberData(nameof(Forme))]
    public void Scritto_ConLElencoDavanti_ApreQuellaRiga(string scelta, int riga)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Scrive("natale");
            int cercate = pc.Chiesti.Count;
            s.Scrive(scelta);
            Assert.True(pc.Aperti.SequenceEqual(new[] { RicercaBanco.Foto(riga) }), s.ToString());
            Assert.Equal("Ecco qua. Ti serve altro?", s.UltimaRisposta);
            Assert.Equal(Azione.Apri, s.Azioni[^1].Azione);
            Assert.Equal(RicercaBanco.Foto(riga), s.Azioni[^1].Dato);
            Assert.Equal(cercate, pc.Chiesti.Count);                           // non e' un'altra ricerca
        }
    }

    [Theory]
    [MemberData(nameof(Forme))]
    public void AVoceColNome_ConLElencoDavanti_ApreQuellaRiga(string scelta, int riga)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, cerca le foto di natale", wake: true);
            int cercate = pc.Chiesti.Count;
            s.Dice("Ehi Ghiotto, " + scelta, wake: true);
            Assert.True(pc.Aperti.SequenceEqual(new[] { RicercaBanco.Foto(riga) }), s.ToString());
            Assert.Equal("Ecco qua. Ti serve altro?", s.UltimaRisposta);
            Assert.Equal(cercate, pc.Chiesti.Count);
        }
    }

    /// <summary>Col classificatore vero dell'app le stesse forme scelgono lo stesso (non diventano un appuntamento o altro).</summary>
    [Theory]
    [MemberData(nameof(Forme))]
    public void ColClassificatoreVero_ApreQuellaRiga(string scelta, int riga)
    {
        foreach (var scritto in new[] { true, false })
        {
            var (s, pc) = RicercaBanco.Nuovo(vero: true);
            using (s)
            {
                s.Manda(scritto ? "natale" : "cerca le foto di natale", scritto);
                s.Manda(scelta, scritto);
                Assert.True(pc.Aperti.SequenceEqual(new[] { RicercaBanco.Foto(riga) }), (scritto ? "scritto" : "a voce") + "\n" + s);
            }
        }
    }

    /// <summary>Solo "Ghiotto" davanti (senza "Ehi") vale lo stesso.</summary>
    [Theory]
    [InlineData("Ghiotto, la seconda", 2)]
    [InlineData("Ghiotto apri la terza", 3)]
    [InlineData("Ghiotto, 2", 2)]
    [InlineData("Ghiotto il primo", 1)]
    public void AVoceConGhiottoDavanti(string frase, int riga)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Dice("Ghiotto, cerca le foto di natale", wake: true);
            s.Dice(frase, wake: true);
            Assert.True(pc.Aperti.SequenceEqual(new[] { RicercaBanco.Foto(riga) }), s.ToString());
        }
    }

    /// <summary>Fuori dalla lista: una frase corta che dice quante sono; poi la scelta giusta apre (anche senza nome: e' una domanda sua).</summary>
    [Theory]
    [InlineData("4")]
    [InlineData("il 4")]
    [InlineData("quattro")]
    [InlineData("la quarta")]
    [InlineData("il quarto")]
    [InlineData("numero 5")]
    [InlineData("la numero sei")]
    [InlineData("apri la 7")]
    [InlineData("apri il settimo")]
    [InlineData("il decimo")]
    [InlineData("12")]
    [InlineData("25")]
    [InlineData("99")]
    public void FuoriLista_DiceQuanteSono(string scelta)
    {
        foreach (var scritto in new[] { true, false })
        {
            var (s, pc) = RicercaBanco.Nuovo();
            using (s)
            {
                s.Manda(scritto ? "natale" : "cerca natale", scritto);
                s.Manda(scelta, scritto);
                Assert.True(s.UltimaRisposta == "Nella lista ce ne sono solo 3.", (scritto ? "scritto" : "a voce") + "\n" + s);
                Assert.Empty(pc.Aperti);
                if (scritto) s.Scrive("2"); else s.Dice("la seconda", wake: false);
                Assert.Equal(new[] { RicercaBanco.Foto(2) }, pc.Aperti);
            }
        }
    }

    [Theory]
    [InlineData("0")]
    [InlineData("00")]
    [InlineData("la 0")]
    public void LoZero_NonEUnaRiga(string scelta)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Scrive("natale");
            s.Scrive(scelta);
            Assert.Empty(pc.Aperti);
            Assert.False(s.HaAperto());
        }
    }

    /// <summary>Senza un elenco aperto un numero da solo resta quello che era: non apre niente.</summary>
    [Theory]
    [InlineData("2")]
    [InlineData("due")]
    [InlineData("il 2")]
    [InlineData("la 2")]
    [InlineData("la seconda")]
    [InlineData("apri la seconda")]
    [InlineData("apri il 2")]
    [InlineData("numero 2")]
    [InlineData("l'ultima")]
    [InlineData("il primo")]
    public void SenzaElenco_NonApreNiente(string scelta)
    {
        foreach (var scritto in new[] { true, false })
        {
            var (s, pc) = RicercaBanco.Nuovo();
            using (s)
            {
                s.Manda(scelta, scritto);
                Assert.True(pc.Aperti.Count == 0 && !s.HaAperto(), s.ToString());
                Assert.DoesNotContain("Nella lista", s.UltimaRisposta);
                Assert.NotEqual(RicercaBanco.Quale, s.UltimaRisposta);
            }
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SenzaElenco_UnNumeroDaSolo_NonCapito_EIlGiornoRestaIlGiorno(bool scritto)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Manda("2", scritto);
            Assert.Equal(RicercaBanco.NonCapito, s.UltimaRisposta);
            s.Manda("il 2", scritto);
            Assert.StartsWith("Sabato 2 gennaio 2027 non hai impegni.", s.UltimaRisposta);   // il prossimo giorno 2, com'era
            Assert.Empty(pc.Aperti);
        }
    }

    /// <summary>La finestra dei risultati si e' chiusa (dopo 3 minuti): un numero da solo non sceglie piu' ("il 2" torna il giorno 2),
    /// ma dirlo chiaro ("la seconda", "apri il 2", "numero 2") vale ancora per dieci minuti.</summary>
    [Theory]
    [InlineData("2")]
    [InlineData("due")]
    [InlineData("la 2")]
    [InlineData("il 2")]
    public void ElencoChiuso_UnNumeroDaSoloNonSceglie(string scelta)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Scrive("natale");
            s.Passano(4 * 60);
            s.Scrive(scelta);
            Assert.True(pc.Aperti.Count == 0 && !s.HaAperto(), s.ToString());
            Assert.DoesNotContain("Nella lista", s.UltimaRisposta);
        }
    }

    [Theory]
    [InlineData("la seconda", 2)]
    [InlineData("il secondo", 2)]
    [InlineData("apri la seconda", 2)]
    [InlineData("apri il 2", 2)]
    [InlineData("numero 2", 2)]
    [InlineData("la numero due", 2)]
    [InlineData("aprimi la terza", 3)]
    [InlineData("il primo", 1)]
    [InlineData("l'ultima", 3)]
    public void ElencoChiuso_DettoChiaro_ValeAncoraPerDieciMinuti(string scelta, int riga)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Scrive("natale");
            s.Passano(4 * 60);
            s.Scrive(scelta);
            Assert.True(pc.Aperti.SequenceEqual(new[] { RicercaBanco.Foto(riga) }), s.ToString());
        }
    }

    [Theory]
    [InlineData("la seconda")]
    [InlineData("apri il 2")]
    [InlineData("numero 2")]
    [InlineData("2")]
    public void DopoDieciMinuti_LElencoNonValePiu(string scelta)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Scrive("natale");
            s.Passano(11 * 60);
            s.Scrive(scelta);
            Assert.True(pc.Aperti.Count == 0 && !s.HaAperto(), s.ToString());
        }
    }

    /// <summary>Un giorno o un'ora scritti con l'elenco davanti non sono una riga.</summary>
    [Theory]
    [InlineData("2 dicembre")]
    [InlineData("il 2 dicembre")]
    [InlineData("alle 2")]
    [InlineData("domani alle 2")]
    [InlineData("che impegni ho il 2")]
    public void UnGiornoOUnOra_NonSonoUnaRiga(string frase)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Scrive("natale");
            s.Scrive(frase);
            Assert.True(pc.Aperti.Count == 0 && !s.HaAperto(), s.ToString());
            Assert.DoesNotContain("Nella lista", s.UltimaRisposta);
        }
    }

    /// <summary>C'era un'altra domanda aperta ("A che ora?"): il numero risponde a quella, non sceglie dall'elenco.</summary>
    [Theory]
    [InlineData("9", true)]
    [InlineData("alle 9", true)]
    [InlineData("9", false)]
    [InlineData("alle 9", false)]
    public void UnAltraDomandaAperta_IlNumeroRispondeAQuella(string ora, bool scritto)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Scrive("natale");
            s.Manda("segna il dentista domani", scritto);
            Assert.Equal("A che ora devi andare dal dentista?", s.UltimaRisposta);
            if (scritto) s.Scrive(ora); else s.Dice(ora, wake: false);
            Assert.True(pc.Aperti.Count == 0 && !s.HaAperto(), s.ToString());
            Assert.DoesNotContain("Nella lista", s.UltimaRisposta);
            Assert.Contains("alle 9", s.UltimaRisposta);                       // l'ora dell'appuntamento (salvato, o chiesto "giusto?")
            Assert.Contains("dentista", s.UltimaRisposta);
        }
    }

    [Fact]
    public void ValeLUltimoElenco()
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Scrive("bolletta");
            s.Scrive("natale");
            s.Scrive("3");
            Assert.Equal(new[] { RicercaBanco.Foto(3) }, pc.Aperti);
        }
        (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Scrive("natale");
            s.Scrive("bolletta");
            s.Scrive("3");
            Assert.Equal("Nella lista ce ne sono solo 2.", s.UltimaRisposta);
            Assert.Empty(pc.Aperti);
        }
    }

    [Fact]
    public void SiPuoScegliereDiNuovo_LElencoResta()
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Scrive("natale");
            s.Scrive("2");
            s.Scrive("1");
            s.Scrive("l'ultima");
            Assert.Equal(new[] { RicercaBanco.Foto(2), RicercaBanco.Foto(1), RicercaBanco.Foto(3) }, pc.Aperti);
            // dopo "Ecco qua. Ti serve altro?" a voce vale anche senza il nome
            s.Dice("la seconda", wake: false);
            Assert.Equal(4, pc.Aperti.Count);
        }
    }

    [Fact]
    public void DopoUnaRicercaVuota_LElencoVecchioNonSiApre()
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Scrive("bolletta");
            s.Scrive("xyzqwk");                                                // non trova niente: l'elenco di prima sparisce
            foreach (var scelta in new[] { "2", "la seconda", "apri il 2", "aprila" })
            {
                s.Scrive(scelta);
                Assert.True(pc.Aperti.Count == 0 && !s.HaAperto(), scelta + "\n" + s);
                Assert.NotEqual(RicercaBanco.Quale, s.UltimaRisposta);
            }
        }
    }

    /// <summary>Con un tasto filtro acceso e l'elenco davanti, il numero scritto sceglie dall'elenco: non e' un'altra ricerca.</summary>
    [Theory]
    [InlineData("foto", "2", 2)]
    [InlineData("foto", "il 2", 2)]
    [InlineData("foto", "la numero due", 2)]
    [InlineData("foto", "apri il 3", 3)]
    [InlineData("foto", "l'ultima", 3)]
    [InlineData("file", "due", 2)]
    [InlineData("cartelle", "la terza", 3)]
    public void ColTastoAcceso_IlNumeroSceglie_NonRicerca(string filtro, string scelta, int riga)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Cervello.FiltroCerca = filtro;
            s.Scrive("natale");
            int cercate = pc.Chiesti.Count;
            s.Scrive(scelta);
            Assert.Equal(cercate, pc.Chiesti.Count);
            Assert.True(pc.Aperti.SequenceEqual(new[] { RicercaBanco.Foto(riga) }), s.ToString());
        }
    }

    [Fact]
    public void ColTastoAcceso_AprilaChiedeQuale_NonRicerca()
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Cervello.FiltroCerca = "foto";
            s.Scrive("natale");
            int cercate = pc.Chiesti.Count;
            s.Scrive("aprila");
            Assert.Equal(RicercaBanco.Quale, s.UltimaRisposta);
            s.Scrive("2");
            Assert.Equal(cercate, pc.Chiesti.Count);
            Assert.Equal(new[] { RicercaBanco.Foto(2) }, pc.Aperti);
        }
    }

    /// <summary>La regola per l'app: mentre si scrive una scelta con l'elenco vero aperto, l'elenco resta li'.</summary>
    [Fact]
    public void ScriveUnaScelta_SoloConUnElencoAperto()
    {
        var (s, _) = RicercaBanco.Nuovo();
        using (s)
        {
            Assert.False(s.Cervello.ScriveUnaScelta("2"));
            Assert.False(s.Cervello.ScriveUnaScelta("la seconda"));
            s.Scrive("natale");
            foreach (var pezzo in new[] { "2", "l", "la", "la s", "la seconda", "apri", "apri il", "apri il 2", "numero 2", "il 3" })
                Assert.True(s.Cervello.ScriveUnaScelta(pezzo), pezzo);
            foreach (var altro in new[] { "bolletta", "dentista domani", "natale", "il dentista", "apri word" })
                Assert.False(s.Cervello.ScriveUnaScelta(altro), altro);
            s.Passano(11 * 60);
            Assert.False(s.Cervello.ScriveUnaScelta("2"));
        }
    }
}

/// <summary>Decisione 16 per le mail: dall'elenco delle mail trovate si sceglie col numero (la 1 e' la piu' recente, in alto).</summary>
public class SceltaMailColNumeroTests
{
    static Simulatore Nuovo()
    {
        var s = new Simulatore();
        s.Cervello.Computer = new ComputerFinto();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        return s;
    }

    static string? Aperta(Simulatore s) => s.Azioni.LastOrDefault(a => a.Azione == Azione.ApriMail)?.Dato;

    [Theory]
    [InlineData("1", "pagamento.eml")]
    [InlineData("la 1", "pagamento.eml")]
    [InlineData("uno", "pagamento.eml")]
    [InlineData("la prima", "pagamento.eml")]
    [InlineData("il primo", "pagamento.eml")]
    [InlineData("2", "enel.eml")]
    [InlineData("il 2", "enel.eml")]
    [InlineData("la 2", "enel.eml")]
    [InlineData("due", "enel.eml")]
    [InlineData("numero 2", "enel.eml")]
    [InlineData("la numero due", "enel.eml")]
    [InlineData("la seconda", "enel.eml")]
    [InlineData("il secondo", "enel.eml")]
    [InlineData("apri la seconda", "enel.eml")]
    [InlineData("apri il 2", "enel.eml")]
    [InlineData("apri la 2", "enel.eml")]
    [InlineData("3", "estratto.eml")]
    [InlineData("tre", "estratto.eml")]
    [InlineData("numero 3", "estratto.eml")]
    [InlineData("la terza", "estratto.eml")]
    [InlineData("aprimi la terza", "estratto.eml")]
    [InlineData("la 3 grazie", "estratto.eml")]
    public void ConLElencoDelleMail_IlNumeroApreQuella(string scelta, string mail)
    {
        foreach (var modo in new[] { "scritto", "col nome", "senza nome" })
        {
            using var s = Nuovo();
            if (modo == "scritto") s.Scrive("mail paypal"); else s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
            Assert.True(s.Azioni[^1].Mail is { Count: 3 }, s.ToString());
            if (modo == "scritto") s.Scrive(scelta); else if (modo == "col nome") s.Dice("Ehi Ghiotto, " + scelta, wake: true); else s.Dice(scelta, wake: false);
            Assert.True(Aperta(s) == mail, modo + "\n" + s);
            Assert.Equal("Ecco la mail. Ti serve altro?", s.UltimaRisposta);
        }
    }

    /// <summary>"il 3" subito dopo che lui ha detto "...giovedì 3 dicembre... restringa il campo..." e' fatto solo di parole sue:
    /// senza il nome, nei primi secondi, vale come la sua voce risentita (non apre una mail per sbaglio). Scritto, col nome
    /// o qualche secondo dopo sceglie la terza.</summary>
    [Theory]
    [InlineData("il 3")]
    [InlineData("la 3")]
    public void UnNumeroFattoDiParoleSue_SubitoSenzaNomeEUnEco_PoiVale(string scelta)
    {
        using (var s = Nuovo())
        {
            s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
            int detto = s.Detto.Count;
            s.Dice(scelta, wake: false);
            Assert.True(Aperta(s) == null && s.Detto.Count == detto, s.ToString());
            s.Passano(9);
            s.Dice(scelta, wake: false);
            Assert.True(Aperta(s) == "estratto.eml", s.ToString());
        }
        foreach (var scritto in new[] { true, false })
        {
            using var s = Nuovo();
            s.Manda(scritto ? "mail paypal" : "cerca le mail di paypal", scritto);
            s.Manda(scelta, scritto);
            Assert.True(Aperta(s) == "estratto.eml", s.ToString());
        }
    }

    /// <summary>Per le mail "l'ultima" e' la piu' recente (la prima in alto), e "aprila" apre quella: com'era.</summary>
    [Theory]
    [InlineData("l'ultima")]
    [InlineData("apri l'ultima")]
    [InlineData("aprila")]
    [InlineData("la più recente")]
    public void LUltimaMail_ELaPiuRecente(string frase)
    {
        foreach (var scritto in new[] { true, false })
        {
            using var s = Nuovo();
            s.Manda(scritto ? "mail paypal" : "cerca le mail di paypal", scritto);
            if (scritto) s.Scrive(frase); else s.Dice(frase, wake: false);
            Assert.True(Aperta(s) == "pagamento.eml", s.ToString());
            Assert.NotEqual(RicercaBanco.Quale, s.UltimaRisposta);
        }
    }

    [Theory]
    [InlineData("4")]
    [InlineData("la quarta")]
    [InlineData("il 5")]
    [InlineData("numero 7")]
    [InlineData("apri la 9")]
    [InlineData("la decima")]
    public void FuoriLista_DiceQuanteSono_PoiIlNumeroGiustoApre(string scelta)
    {
        foreach (var scritto in new[] { true, false })
        {
            using var s = Nuovo();
            s.Manda(scritto ? "mail paypal" : "cerca le mail di paypal", scritto);
            if (scritto) s.Scrive(scelta); else s.Dice(scelta, wake: false);
            Assert.True(s.UltimaRisposta == "Ne ho trovate solo 3.", s.ToString());
            Assert.Null(Aperta(s));
            if (scritto) s.Scrive("2"); else s.Dice("2", wake: false);
            Assert.Equal("enel.eml", Aperta(s));
        }
    }

    /// <summary>Una data resta un modo di restringere, non una riga: "il 3 dicembre", "di novembre", "2025".</summary>
    [Theory]
    [InlineData("il 3 dicembre")]
    [InlineData("3 dicembre")]
    [InlineData("di novembre")]
    [InlineData("novembre")]
    [InlineData("2025")]
    [InlineData("dell'anno scorso")]
    public void UnaData_RestringeNonSceglie(string frase)
    {
        foreach (var scritto in new[] { true, false })
        {
            using var s = Nuovo();
            s.Manda(scritto ? "mail paypal" : "cerca le mail di paypal", scritto);
            if (scritto) s.Scrive(frase); else s.Dice(frase, wake: false);
            Assert.True(Aperta(s) == null, s.ToString());
            Assert.DoesNotContain("Ne ho trovate solo", s.UltimaRisposta);
        }
    }

    [Theory]
    [InlineData("2")]
    [InlineData("apri la seconda")]
    [InlineData("la numero due")]
    public void DopoIlNoAlRestringere_IlNumeroApreAncora(string scelta)
    {
        foreach (var modo in new[] { "scritto", "senza nome", "col nome" })
        {
            using var s = Nuovo();
            s.Manda(modo == "scritto" ? "mail paypal" : "cerca le mail di paypal", modo == "scritto");
            if (modo == "scritto") s.Scrive("no"); else s.Dice("no", wake: false);
            Assert.Equal("Va bene. Ti serve altro?", s.UltimaRisposta);
            if (modo == "scritto") s.Scrive(scelta); else if (modo == "col nome") s.Dice("Ehi Ghiotto, " + scelta, wake: true); else s.Dice(scelta, wake: false);
            Assert.True(Aperta(s) == "enel.eml", modo + "\n" + s);
        }
    }

    [Fact]
    public void ElencoDelleMailChiuso_UnNumeroDaSoloNonSceglie_DettoChiaroSi()
    {
        using var s = Nuovo();
        s.Scrive("mail paypal");
        s.Passano(4 * 60);
        s.Scrive("2");
        Assert.Null(Aperta(s));
        s.Scrive("la seconda");
        Assert.Equal("enel.eml", Aperta(s));
    }

    [Fact]
    public void SenzaElencoDiMail_IlNumeroNonApreNiente()
    {
        using var s = Nuovo();
        foreach (var scelta in new[] { "2", "la seconda", "apri la 2", "numero 3" })
        {
            s.Scrive(scelta);
            Assert.True(Aperta(s) == null, scelta + "\n" + s);
        }
    }

    /// <summary>Una mail sola: resta com'era (si dice di chi e', "aprila" la apre).</summary>
    [Fact]
    public void UnaMailSola_AprilaLaApre()
    {
        using var s = Nuovo();
        s.Dice("Ehi Ghiotto, cerca le mail di paypal del 2025", wake: true);
        Assert.True(s.Azioni[^1].Mail is { Count: 1 }, s.ToString());
        s.Dice("Ehi Ghiotto, aprila", wake: true);
        Assert.Equal("estratto.eml", Aperta(s));
    }

    /// <summary>Dopo le mail una ricerca nel computer: il numero sceglie dall'elenco nuovo (le cose del computer), non dalle mail.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DopoLeMail_UnElencoDelComputer_IlNumeroSceglieDaQuello(bool scritto)
    {
        using var s = Nuovo();
        var pc = (ComputerFinto)s.Cervello.Computer!;
        s.Manda(scritto ? "mail paypal" : "cerca le mail di paypal", scritto);
        s.Manda("no", scritto);                                                // (non restringe le mail: senno' "natale" sarebbe un periodo per quelle)
        s.Manda("cerca le foto di natale", scritto);
        Assert.True(s.Azioni[^1].File is { Count: 3 }, s.ToString());
        s.Manda("2", scritto);
        Assert.Null(Aperta(s));
        Assert.Equal(new[] { RicercaBanco.Foto(2) }, pc.Aperti);
    }

    [Fact]
    public void DopoIlComputer_UnElencoDiMail_IlNumeroSceglieDaQuello()
    {
        using var s = Nuovo();
        var pc = (ComputerFinto)s.Cervello.Computer!;
        s.Scrive("cerca natale");
        s.Scrive("mail paypal");
        s.Scrive("2");
        Assert.Equal("enel.eml", Aperta(s));
        Assert.Empty(pc.Aperti);
    }
}
