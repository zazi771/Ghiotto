using Ghiotto.Core;

namespace Ghiotto.Core.Tests;

/// <summary>
/// Le regole degli elenchi dei risultati, da sole (senza dialogo): come si dice quale riga ("2", "il 2", "la numero due",
/// "la seconda", "apri la seconda", "l'ultima") e come si cerca tra gli appuntamenti col tasto "Calendario".
/// </summary>
public class ElenchiTests
{
    // ------------------------------------------------------------------ quale riga
    [Theory]
    // la cifra da sola o con l'articolo
    [InlineData("2", 2)]
    [InlineData("il 2", 2)]
    [InlineData("la 2", 2)]
    [InlineData("lo 2", 2)]
    [InlineData("quella 2", 2)]
    [InlineData("1", 1)]
    [InlineData("12", 12)]
    [InlineData("2.", 2)]
    [InlineData("la 2!", 2)]
    [InlineData("  il   3  ", 3)]
    // il numero a parole
    [InlineData("uno", 1)]
    [InlineData("due", 2)]
    [InlineData("tre", 3)]
    [InlineData("la tre", 3)]
    [InlineData("dieci", 10)]
    [InlineData("venti", 20)]
    [InlineData("DUE", 2)]
    // con "si'", "ok", "allora" davanti e la cortesia in fondo
    [InlineData("sì la 2", 2)]
    [InlineData("ok il 3", 3)]
    [InlineData("allora la 2", 2)]
    [InlineData("no, la 2", 2)]
    [InlineData("la 3 grazie", 3)]
    [InlineData("il 2 per favore", 2)]
    // con il nome di Ghiotto davanti
    [InlineData("Ghiotto, il 2", 2)]
    [InlineData("Ehi Ghiotto, la 3", 3)]
    // con la cosa dopo
    [InlineData("2 foto", 2)]
    [InlineData("la 2 della lista", 2)]
    [InlineData("il 3 dell'elenco", 3)]
    public void UnNumero_SceglieQuellaRiga(string frase, int numero)
    {
        var s = Elenchi.Quale(frase);
        Assert.NotNull(s);
        Assert.Equal(numero, s!.Numero);
        Assert.False(s.Ultimo);
        Assert.False(s.Ordinale);
        Assert.False(s.Esplicita);
    }

    [Theory]
    [InlineData("la prima", 1)]
    [InlineData("il primo", 1)]
    [InlineData("la seconda", 2)]
    [InlineData("il secondo", 2)]
    [InlineData("seconda", 2)]
    [InlineData("la terza", 3)]
    [InlineData("terza", 3)]
    [InlineData("il quarto", 4)]
    [InlineData("la quinta", 5)]
    [InlineData("la sesta", 6)]
    [InlineData("il settimo", 7)]
    [InlineData("settima", 7)]
    [InlineData("l'ottava", 8)]
    [InlineData("la nona", 9)]
    [InlineData("il decimo", 10)]
    [InlineData("La Seconda", 2)]
    [InlineData("la seconda foto", 2)]
    [InlineData("il terzo file", 3)]
    [InlineData("la prima mail", 1)]
    [InlineData("il secondo appuntamento", 2)]
    [InlineData("sì, la seconda", 2)]
    [InlineData("no la seconda", 2)]
    [InlineData("la prima grazie", 1)]
    [InlineData("Ghiotto, la seconda", 2)]
    [InlineData("Ehi Ghiotto, il terzo", 3)]
    public void PrimoSecondoTerzo_SceglieQuellaRiga(string frase, int numero)
    {
        var s = Elenchi.Quale(frase);
        Assert.NotNull(s);
        Assert.Equal(numero, s!.Numero);
        Assert.True(s.Ordinale);
        Assert.False(s.Ultimo);
        Assert.False(s.Esplicita);
    }

    [Theory]
    [InlineData("l'ultima")]
    [InlineData("l'ultimo")]
    [InlineData("ultima")]
    [InlineData("l ultima")]
    [InlineData("quella ultima")]
    [InlineData("l'ultima foto")]
    [InlineData("Ghiotto, l'ultima")]
    public void LUltima_LoDecideLElenco(string frase)
    {
        var s = Elenchi.Quale(frase);
        Assert.NotNull(s);
        Assert.True(s!.Ultimo);
        Assert.True(s.Ordinale);
    }

    /// <summary>Con un verbo ("apri", "fammi vedere") o con la parola "numero" non si puo' confondere con un giorno o un'ora.</summary>
    [Theory]
    [InlineData("apri il 2", 2, false)]
    [InlineData("apri la 2", 2, false)]
    [InlineData("apri la seconda", 2, true)]
    [InlineData("aprimi la terza", 3, true)]
    [InlineData("apri la numero 3", 3, false)]
    [InlineData("numero 2", 2, false)]
    [InlineData("la numero due", 2, false)]
    [InlineData("il numero 1", 1, false)]
    [InlineData("n 2", 2, false)]
    [InlineData("fammi vedere la seconda", 2, true)]
    [InlineData("mostrami la 2", 2, false)]
    [InlineData("leggi la prima", 1, true)]
    [InlineData("leggimi la 2", 2, false)]
    [InlineData("voglio la 2", 2, false)]
    [InlineData("vorrei la terza", 3, true)]
    [InlineData("Apri La Seconda", 2, true)]
    [InlineData("sì apri la seconda", 2, true)]
    [InlineData("apri la seconda per favore", 2, true)]
    [InlineData("Ghiotto, apri il 2", 2, false)]
    [InlineData("Ehi Ghiotto, apri la seconda", 2, true)]
    public void ColVerboOConNumero_EUnaSceltaEsplicita(string frase, int numero, bool ordinale)
    {
        var s = Elenchi.Quale(frase);
        Assert.NotNull(s);
        Assert.Equal(numero, s!.Numero);
        Assert.Equal(ordinale, s.Ordinale);
        Assert.True(s.Esplicita);
    }

    /// <summary>Tutto il resto non e' una scelta: parole, giorni, ore, richieste, numeri che non sono una riga.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("sì")]
    [InlineData("ok")]
    [InlineData("no")]
    [InlineData("grazie")]
    [InlineData("apri")]
    [InlineData("aprila")]
    [InlineData("aprile")]
    [InlineData("la")]
    [InlineData("numero")]
    [InlineData("0")]
    [InlineData("00")]
    [InlineData("123")]
    [InlineData("2025")]
    [InlineData("dentista")]
    [InlineData("bolletta")]
    [InlineData("il dentista")]
    [InlineData("il 2 dicembre")]
    [InlineData("2 dicembre")]
    [InlineData("alle 2")]
    [InlineData("le 2")]
    [InlineData("domani alle 2")]
    [InlineData("il 2 alle 5")]
    [InlineData("la seconda guerra mondiale")]
    [InlineData("che impegni ho il 2")]
    [InlineData("cerca la seconda")]
    [InlineData("apri word")]
    [InlineData("apri la bolletta")]
    [InlineData("due foto di natale")]
    [InlineData("2 e 3")]
    [InlineData("la 2 e la 3")]
    [InlineData("segna il dentista il 2")]
    [InlineData("cancella la seconda")]
    [InlineData("quanto fa 2 per 2")]
    [InlineData("2 per 2")]
    public void IlResto_NonEUnaScelta(string frase) => Assert.Null(Elenchi.Quale(frase));

    // ------------------------------------------------------------------ mentre si scrive una scelta
    /// <summary>Mentre si scrive una scelta con l'elenco vero sullo schermo, ogni pezzo scritto puo' ancora diventarla.</summary>
    [Theory]
    [InlineData("la seconda")]
    [InlineData("il 2")]
    [InlineData("apri la seconda")]
    [InlineData("apri il 2")]
    [InlineData("numero 2")]
    [InlineData("la numero due")]
    [InlineData("aprimi la terza")]
    [InlineData("l'ultima")]
    [InlineData("sì la 2")]
    [InlineData("fammi vedere la prima")]
    [InlineData("la 3 grazie")]
    public void MentreSiScriveUnaScelta_OgniPezzoLoE(string scelta)
    {
        Assert.NotNull(Elenchi.Quale(scelta));
        for (int i = 1; i <= scelta.Length; i++)
            Assert.True(Elenchi.ForseScelta(scelta[..i]), $"«{scelta[..i]}»");
    }

    [Theory]
    [InlineData("2")]
    [InlineData("25")]
    [InlineData("apri")]
    [InlineData("aprila")]
    [InlineData("aprimela")]
    [InlineData("la")]
    [InlineData("il ")]
    [InlineData("numero")]
    [InlineData("seconda")]
    [InlineData("ultima")]
    public void PezziDiUnaScelta(string scritto) => Assert.True(Elenchi.ForseScelta(scritto));

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("bolletta")]
    [InlineData("dentista")]
    [InlineData("natale")]
    [InlineData("il dentista")]
    [InlineData("la bolletta")]
    [InlineData("apri word")]
    [InlineData("apri la bolletta")]
    [InlineData("2 dicembre")]
    [InlineData("il 2 dicembre")]
    [InlineData("la seconda guerra")]
    [InlineData("dentista domani alle 5")]
    [InlineData("foto di natale")]
    [InlineData("mail di paypal")]
    [InlineData("123")]
    [InlineData("cerca la seconda")]
    public void AltreCoseScritte_NonSonoUnaScelta(string scritto) => Assert.False(Elenchi.ForseScelta(scritto));

    // ------------------------------------------------------------------ cercare tra gli appuntamenti
    static readonly DateTime Ora = new(2026, 12, 15, 10, 0, 0);       // martedi' 15 dicembre 2026, le 10

    static List<Appuntamento> Agenda() => new()
    {
        new() { Id = 1, Titolo = "dentista", Inizio = new DateTime(2026, 12, 16, 17, 0, 0) },              // domani
        new() { Id = 2, Titolo = "dentista", Inizio = new DateTime(2026, 11, 3, 10, 0, 0) },               // passato
        new() { Id = 3, Titolo = "oculista", Inizio = new DateTime(2026, 12, 17, 9, 0, 0) },               // dopodomani
        new() { Id = 4, Titolo = "pranzo di Natale da Maria", Inizio = new DateTime(2026, 12, 25, 13, 0, 0) },
        new() { Id = 5, Titolo = "ginnastica", Inizio = new DateTime(2026, 12, 18, 18, 0, 0), Cancellato = true },
        new() { Id = 6, Titolo = "visita dal cardiologo", Inizio = new DateTime(2027, 1, 20, 9, 0, 0) },
        new() { Id = 7, Titolo = "farmacia", Inizio = new DateTime(2026, 12, 10, 16, 0, 0) },              // giovedi' scorso
        new() { Id = 8, Titolo = "compleanno di Anna", Inizio = new DateTime(2026, 12, 15, 20, 0, 0) },    // stasera
        new() { Id = 9, Titolo = "analisi del sangue", Inizio = new DateTime(2026, 12, 14, 8, 0, 0) },     // ieri
    };

    static long[] Trova(string testo) => Elenchi.CercaAppuntamenti(Agenda(), testo, Ora).Select(a => a.Id).ToArray();

    [Theory]
    [InlineData("dentista")]
    [InlineData("Dentista")]
    [InlineData("DENTISTA")]
    [InlineData("il dentista")]
    [InlineData("dal dentista")]
    [InlineData("dent")]
    [InlineData("dentist")]
    [InlineData("cerca il dentista")]
    [InlineData("trova il dentista")]
    [InlineData("trovami l'appuntamento dal dentista")]
    [InlineData("quando ho il dentista")]
    [InlineData("Ehi Ghiotto, cerca il dentista")]
    [InlineData("Ghiotto, trova l'appuntamento del dentista")]
    [InlineData("fammi vedere gli appuntamenti dal dentista")]
    public void LaParolaDelTitolo_PrimaQuelliCheDevonoVenire_PoiIPassati(string testo) =>
        Assert.Equal(new long[] { 1, 2 }, Trova(testo));

    [Theory]
    [InlineData("oculista", new long[] { 3 })]
    [InlineData("ocul", new long[] { 3 })]
    [InlineData("farmacia", new long[] { 7 })]
    [InlineData("cardiologo", new long[] { 6 })]
    [InlineData("visita", new long[] { 6 })]
    [InlineData("visite", new long[] { 6 })]                  // plurale o singolare, come nelle altre ricerche
    [InlineData("visita cardiologo", new long[] { 6 })]
    [InlineData("cardiologo visita", new long[] { 6 })]
    [InlineData("maria", new long[] { 4 })]
    [InlineData("pranzo maria", new long[] { 4 })]
    [InlineData("compleanno", new long[] { 8 })]
    [InlineData("anna", new long[] { 8 })]
    [InlineData("analisi", new long[] { 9 })]
    [InlineData("sangue", new long[] { 9 })]
    public void UnaParolaOPiu_TutteDevonoEsserci(string testo, long[] attesi) => Assert.Equal(attesi, Trova(testo));

    [Theory]
    [InlineData("ginnastica")]                 // cancellato: non si trova piu'
    [InlineData("pizza")]
    [InlineData("dentista maria")]             // nessuno ha tutte e due le parole
    [InlineData("oculista domani")]            // l'oculista e' dopodomani
    [InlineData("xyz")]
    public void QuelloCheNonCE_NonSiTrova(string testo) => Assert.Empty(Trova(testo));

    /// <summary>Senza parole da cercare ("cerca", "il", "") non si trova niente (non tutto il calendario).</summary>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("cerca")]
    [InlineData("trova")]
    [InlineData("il")]
    [InlineData("gli appuntamenti")]
    [InlineData("cerca nel calendario")]
    [InlineData("Ehi Ghiotto, cerca")]
    public void SenzaParole_Niente(string testo) => Assert.Empty(Trova(testo));

    /// <summary>Il giorno fa parte delle parole: mese, numero del giorno, giorno della settimana, oggi / domani / dopodomani / ieri.</summary>
    [Theory]
    [InlineData("dentista dicembre", new long[] { 1 })]
    [InlineData("dentista novembre", new long[] { 2 })]
    [InlineData("dentista 2026", new long[] { 1, 2 })]
    [InlineData("3 novembre", new long[] { 2 })]
    [InlineData("dentista 3 novembre", new long[] { 2 })]
    [InlineData("domani", new long[] { 1 })]
    [InlineData("dentista domani", new long[] { 1 })]
    [InlineData("dopodomani", new long[] { 3 })]
    [InlineData("oculista dopodomani", new long[] { 3 })]
    [InlineData("oggi", new long[] { 8 })]
    [InlineData("ieri", new long[] { 9 })]
    [InlineData("gennaio", new long[] { 6 })]
    [InlineData("cardiologo gennaio", new long[] { 6 })]
    [InlineData("mercoledì", new long[] { 1, 6 })]             // il 16 dicembre e il 20 gennaio sono mercoledi'
    [InlineData("dentista mercoledì", new long[] { 1 })]
    public void IlGiornoFaParteDelleParole(string testo, long[] attesi) => Assert.Equal(attesi, Trova(testo));

    /// <summary>Un giorno detto come quando si segna un appuntamento ("dentista domani alle 5"): quel giorno, l'ora non conta.</summary>
    [Theory]
    [InlineData("dentista domani alle 5", new long[] { 1 })]
    [InlineData("dentista domani alle 9", new long[] { 1 })]
    [InlineData("oculista dopodomani alle 9", new long[] { 3 })]
    [InlineData("oculista giovedì", new long[] { 3 })]
    [InlineData("oculista giovedì alle 9", new long[] { 3 })]
    [InlineData("pranzo il 25 dicembre alle 13", new long[] { 4 })]
    [InlineData("oculista domani alle 9", new long[0])]
    [InlineData("dentista dopodomani alle 5", new long[0])]
    public void IlGiornoDettoComeUnAppuntamento(string testo, long[] attesi) => Assert.Equal(attesi, Trova(testo));

    /// <summary>I periodi che le date gia' capiscono: "la settimana scorsa", "il mese scorso", "a novembre".</summary>
    [Theory]
    [InlineData("la settimana scorsa", new long[] { 7 })]
    [InlineData("farmacia la settimana scorsa", new long[] { 7 })]
    [InlineData("dentista la settimana scorsa", new long[0])]
    [InlineData("il mese scorso", new long[] { 2 })]
    [InlineData("dentista il mese scorso", new long[] { 2 })]
    [InlineData("dentista a novembre", new long[] { 2 })]
    [InlineData("novembre 2026", new long[] { 2 })]
    [InlineData("dal 10 al 20 dicembre", new long[] { 8, 1, 3, 9, 7 })]
    public void IPeriodi(string testo, long[] attesi) => Assert.Equal(attesi, Trova(testo));

    /// <summary>Una festa nel calendario e' quel giorno (come in "che impegni ho a Natale": il 25 dicembre) e la parola nel
    /// titolo: non le tre settimane "di Natale" o i due mesi "di Pasqua" che valgono per le mail.</summary>
    [Theory]
    [InlineData("natale", new long[] { 4 })]
    [InlineData("a natale", new long[] { 4 })]
    [InlineData("Natale", new long[] { 4 })]
    [InlineData("pranzo di natale", new long[] { 4 })]
    [InlineData("pranzo natale", new long[] { 4 })]
    [InlineData("maria natale", new long[] { 4 })]
    [InlineData("dentista natale", new long[0])]                           // a Natale il dentista non c'e'
    [InlineData("dentista a natale", new long[0])]
    [InlineData("pasqua", new long[0])]
    [InlineData("ferragosto", new long[0])]
    public void LeFeste_SonoQuelGiornoELaParola(string testo, long[] attesi) => Assert.Equal(attesi, Trova(testo));

    [Fact]
    public void LeFeste_IlGiornoAncheSenzaLaParolaNelTitolo_ELaParolaAncheInUnAltroGiorno()
    {
        var agenda = Agenda();
        agenda.Add(new() { Id = 20, Titolo = "messa", Inizio = new DateTime(2026, 12, 25, 10, 0, 0) });             // il giorno di Natale
        agenda.Add(new() { Id = 21, Titolo = "regali di Natale", Inizio = new DateTime(2026, 12, 19, 16, 0, 0) });  // la parola, un altro giorno
        agenda.Add(new() { Id = 22, Titolo = "pranzo di Pasqua", Inizio = new DateTime(2027, 3, 28, 13, 0, 0) });
        agenda.Add(new() { Id = 23, Titolo = "gita", Inizio = new DateTime(2027, 8, 15, 9, 0, 0) });                // a Ferragosto
        agenda.Add(new() { Id = 24, Titolo = "controllo", Inizio = new DateTime(2026, 3, 20, 9, 0, 0) });           // marzo scorso: non c'entra con Pasqua
        long[] Cerca(string t) => Elenchi.CercaAppuntamenti(agenda, t, Ora).Select(a => a.Id).ToArray();
        Assert.Equal(new long[] { 21, 20, 4 }, Cerca("natale"));
        Assert.Equal(new long[] { 20 }, Cerca("messa a natale"));
        Assert.Equal(new long[] { 22 }, Cerca("pasqua"));
        Assert.Equal(new long[] { 23 }, Cerca("ferragosto"));
        Assert.Equal(new long[] { 23 }, Cerca("gita a ferragosto"));
    }

    /// <summary>Nel calendario si guarda anche avanti: "questa settimana" e' tutta (da lunedi' a domenica, non "fino a oggi"
    /// come per le mail), e ci sono "la settimana prossima", "il mese prossimo", "il fine settimana", "nei prossimi giorni".</summary>
    [Theory]
    [InlineData("questa settimana", new long[] { 8, 1, 3, 9 })]            // da lunedi' 14 a domenica 20 (la ginnastica e' cancellata)
    [InlineData("in settimana", new long[] { 8, 1, 3, 9 })]
    [InlineData("la settimana prossima", new long[] { 4 })]                // da lunedi' 21 a domenica 27
    [InlineData("settimana prossima", new long[] { 4 })]
    [InlineData("la prossima settimana", new long[] { 4 })]
    [InlineData("la settimana che viene", new long[] { 4 })]
    [InlineData("cerca gli appuntamenti della settimana prossima", new long[] { 4 })]
    [InlineData("pranzo la settimana prossima", new long[] { 4 })]
    [InlineData("dentista la settimana prossima", new long[0])]
    [InlineData("dentista questa settimana", new long[] { 1 })]
    [InlineData("questo mese", new long[] { 8, 1, 3, 4, 9, 7 })]
    [InlineData("dentista questo mese", new long[] { 1 })]
    [InlineData("il mese prossimo", new long[] { 6 })]
    [InlineData("il prossimo mese", new long[] { 6 })]
    [InlineData("cardiologo il mese prossimo", new long[] { 6 })]
    [InlineData("dentista il mese prossimo", new long[0])]
    [InlineData("quest'anno", new long[] { 8, 1, 3, 4, 9, 7, 2 })]
    [InlineData("l'anno prossimo", new long[] { 6 })]
    [InlineData("nei prossimi giorni", new long[] { 8, 1, 3 })]
    [InlineData("il fine settimana", new long[0])]                         // sabato 19 e domenica 20: niente
    [InlineData("nel weekend", new long[0])]
    public void IPeriodiInAvanti(string testo, long[] attesi) => Assert.Equal(attesi, Trova(testo));

    [Fact]
    public void IlFineSettimana_SabatoEDomenica()
    {
        var agenda = new List<Appuntamento>
        {
            new() { Id = 1, Titolo = "pizza con Luigi", Inizio = new DateTime(2026, 12, 19, 20, 0, 0) },       // sabato
            new() { Id = 2, Titolo = "messa", Inizio = new DateTime(2026, 12, 20, 11, 0, 0) },                 // domenica
            new() { Id = 3, Titolo = "dentista", Inizio = new DateTime(2026, 12, 18, 17, 0, 0) },              // venerdi'
            new() { Id = 4, Titolo = "tombolata", Inizio = new DateTime(2026, 12, 26, 21, 0, 0) },             // il sabato dopo
            new() { Id = 5, Titolo = "pranzo dalla zia", Inizio = new DateTime(2026, 12, 13, 13, 0, 0) },      // domenica scorsa
        };
        long[] T(string testo, DateTime ora) => Elenchi.CercaAppuntamenti(agenda, testo, ora).Select(a => a.Id).ToArray();
        Assert.Equal(new long[] { 1, 2 }, T("il fine settimana", Ora));
        Assert.Equal(new long[] { 1, 2 }, T("nel weekend", Ora));
        Assert.Equal(new long[] { 1 }, T("pizza nel fine settimana", Ora));
        Assert.Equal(new long[] { 5 }, T("il fine settimana scorso", Ora));
        // di sabato "il fine settimana" e' questo, "il prossimo fine settimana" quello dopo
        var sabato = new DateTime(2026, 12, 19, 9, 0, 0);
        Assert.Equal(new long[] { 1, 2 }, T("il fine settimana", sabato));
        Assert.Equal(new long[] { 4 }, T("il prossimo fine settimana", sabato));
    }

    /// <summary>Un giorno preciso non diventa tutto il suo mese: "16 dicembre" e' il 16, non dicembre.</summary>
    [Theory]
    [InlineData("16 dicembre", new long[] { 1 })]
    [InlineData("il 16 dicembre", new long[] { 1 })]
    [InlineData("17 dicembre", new long[] { 3 })]
    [InlineData("il 25 dicembre", new long[] { 4 })]
    [InlineData("10 dicembre", new long[] { 7 })]
    [InlineData("il 20 gennaio", new long[] { 6 })]
    [InlineData("20 gennaio 2027", new long[] { 6 })]
    [InlineData("dentista 16 dicembre", new long[] { 1 })]
    [InlineData("oculista 16 dicembre", new long[0])]
    [InlineData("19 dicembre", new long[0])]
    [InlineData("dicembre", new long[] { 8, 1, 3, 4, 9, 7 })]          // il mese da solo: tutto il mese
    public void UnGiornoPreciso_NonETuttoIlMese(string testo, long[] attesi) => Assert.Equal(attesi, Trova(testo));

    [Fact]
    public void Ordine_FuturiDalPiuVicino_PoiPassatiDalPiuRecente()
    {
        var agenda = new List<Appuntamento>
        {
            new() { Id = 1, Titolo = "visita", Inizio = Ora.AddDays(-40) },
            new() { Id = 2, Titolo = "visita", Inizio = Ora.AddDays(30) },
            new() { Id = 3, Titolo = "visita", Inizio = Ora.AddDays(-2) },
            new() { Id = 4, Titolo = "visita", Inizio = Ora.AddDays(3) },
            new() { Id = 5, Titolo = "visita", Inizio = Ora.AddMinutes(20) },
            new() { Id = 6, Titolo = "visita", Inizio = Ora.AddMinutes(-20) },
            new() { Id = 7, Titolo = "visita", Inizio = Ora.AddDays(400) },
            new() { Id = 8, Titolo = "visita", Inizio = Ora.AddDays(-400) },
        };
        var trovati = Elenchi.CercaAppuntamenti(agenda, "visita", Ora).Select(a => a.Id).ToArray();
        Assert.Equal(new long[] { 5, 4, 2, 7, 6, 3, 1, 8 }, trovati);
    }

    [Fact]
    public void ICancellatiNonSiTrovanoMai()
    {
        var agenda = Agenda();
        foreach (var a in agenda) a.Cancellato = true;
        foreach (var testo in new[] { "dentista", "domani", "natale", "la settimana scorsa", "oculista giovedì alle 9" })
            Assert.Empty(Elenchi.CercaAppuntamenti(agenda, testo, Ora));
    }

    [Fact]
    public void AgendaVuota_Niente() => Assert.Empty(Elenchi.CercaAppuntamenti(new List<Appuntamento>(), "dentista", Ora));
}
