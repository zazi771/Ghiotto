using System.Text.RegularExpressions;
using Ghiotto.Core;

namespace Ghiotto.Core.Tests;

/// <summary>
/// Decisione 14a: senza tasti accesi, quello che si scrive nella forma "una cosa + un giorno + un'ora" ("dentista domani alle 5",
/// in qualunque ordine) e' un APPUNTAMENTO: Invio fa partire il discorso dell'appuntamento, mai una ricerca nel computer. Mentre si
/// scrive, la prima riga dei risultati e' quella del calendario ("Segna nel calendario: dentista, domani alle 5"): c'e' esattamente
/// quando Invio farebbe partire un appuntamento nuovo (la regola sta nel cervello: Cervello.AppuntamentoScritto).
/// Le ricerche col periodo ("fattura dicembre", "foto di ieri"), le parole sole, le domande e i comandi restano quello che sono.
/// Oggi e' martedi' 15 dicembre 2026, le 10.
/// </summary>
public class RigaCalendarioTests
{
    static readonly DateTime Ora = new(2026, 12, 15, 10, 0, 0);

    static readonly Regex DueGiorni = new(@"^(Lunedì|Martedì|Mercoledì|Giovedì|Venerdì|Sabato|Domenica) \d{1,2}(?: \w+)? o (?:lunedì|martedì|mercoledì|giovedì|venerdì|sabato|domenica) \d{1,2}(?: \w+)?\?$");

    /// <summary>Ghiotto ha cominciato il discorso dell'appuntamento: l'ha segnato subito, oppure lo ripete e chiede "giusto?",
    /// oppure chiede quello che manca ("A che ora ...?", "Quando ...?", "Di mattina o di sera?", "Lunedì 21 o martedì 22?").
    /// (Come va a finire lo provano le prove della creazione: qui conta solo che sia partito l'appuntamento e non una ricerca.)</summary>
    static bool Avviato(Simulatore s)
    {
        var d = s.UltimaRisposta;
        return s.Arch.Tutti().Count > 0
            || d.EndsWith(": giusto?") || d == AiutiCreazione.MattinaOSera || d.StartsWith("A che ora ") || d.StartsWith("Quando ") || DueGiorni.IsMatch(d);
    }

    /// <summary>Il papa' risponde a quello che Ghiotto chiede, finche' l'appuntamento e' segnato.</summary>
    static void FinoInFondo(Simulatore s)
    {
        for (int i = 0; i < 6 && s.Arch.Tutti().Count == 0; i++)
        {
            var d = s.UltimaRisposta;
            if (d.EndsWith(": giusto?")) s.Scrive("sì");
            else if (d == AiutiCreazione.MattinaOSera) s.Scrive("di sera");
            else if (d.StartsWith("A che ora ")) s.Scrive("alle 10");
            else if (d.StartsWith("Quando ")) s.Scrive("domani alle 10");
            else if (DueGiorni.Match(d) is { Success: true } due) s.Scrive(due.Groups[1].Value);
            else break;
        }
    }

    // ================================================================== la forma: una cosa + un giorno + un'ora (Interprete)
    [Theory]
    [InlineData("dentista domani alle 17", "dentista", "16/12/2026 17:00")]
    [InlineData("dentista domani alle 5", "dentista", "16/12/2026 17:00")]              // (l'ora da chiarire: lo chiede Invio)
    [InlineData("domani alle 10 dentista", "dentista", "16/12/2026 10:00")]
    [InlineData("alle 17 dentista giovedì", "dentista", "17/12/2026 17:00")]
    [InlineData("domani dentista ore 10", "dentista", "16/12/2026 10:00")]
    [InlineData("domani ore 10 dentista", "dentista", "16/12/2026 10:00")]
    [InlineData("foto tessera domani alle 17", "foto tessera", "16/12/2026 17:00")]
    [InlineData("foto tessera lunedì alle 9", "foto tessera", "21/12/2026 09:00")]
    [InlineData("il 20 gennaio alle 9 oculista", "oculista", "20/01/2027 09:00")]
    [InlineData("pranzo da Maria domenica alle 13", "pranzo da maria", "20/12/2026 13:00")]
    [InlineData("bolletta da pagare domani alle 10", "bolletta da pagare", "16/12/2026 10:00")]
    [InlineData("visita cardiologo 3 febbraio ore 15", "visita cardiologo", "03/02/2027 15:00")]
    [InlineData("dentista dopodomani alle 9 e mezza", "dentista", "17/12/2026 09:30")]
    [InlineData("parrucchiere venerdì alle 16", "parrucchiere", "18/12/2026 16:00")]
    [InlineData("dentista oggi alle 18", "dentista", "15/12/2026 18:00")]
    [InlineData("cena con Paolo stasera alle 20", "cena con paolo", "15/12/2026 20:00")]
    [InlineData("tagliando macchina il 12 gennaio alle 8 e mezza", "tagliando macchina", "12/01/2027 08:30")]
    [InlineData("giovedì prossimo alle 15 commercialista", "commercialista", "17/12/2026 15:00")]
    [InlineData("Dentista Domani Alle 10", "dentista", "16/12/2026 10:00")]
    [InlineData("DENTISTA DOMANI ALLE 10", "dentista", "16/12/2026 10:00")]
    [InlineData("dentista, domani alle 10.", "dentista", "16/12/2026 10:00")]
    public void UnaCosaUnGiornoUnOra_InQualunqueOrdine_EUnAppuntamento(string testo, string cosa, string quando)
    {
        var c = Interprete.CosaGiornoOra(testo, Ora);
        Assert.NotNull(c);
        Assert.Equal(Tipo.NuovoAppuntamento, c!.Tipo);
        Assert.Equal(cosa, c.Argomento);
        Assert.True(c.Data is { HaData: true, HaOra: true });
        Assert.Equal(quando, c.Data!.Quando.ToString("dd/MM/yyyy HH:mm"));
        // ed e' la stessa risposta della regola intera, anche senza l'aiuto del classificatore
        Assert.Equal(Tipo.NuovoAppuntamento, Interprete.AppuntamentoScritto(testo, Ora)?.Tipo);
    }

    [Theory]
    // manca la cosa
    [InlineData("domani alle 5")]
    [InlineData("alle 5")]
    [InlineData("giovedì alle 17")]
    [InlineData("il 20 gennaio alle 9")]
    // manca l'ora, o manca il giorno
    [InlineData("dentista domani")]
    [InlineData("dentista alle 5")]
    [InlineData("dentista")]
    // il giorno e' gia' passato: e' una ricerca ("le foto di ieri"), non un appuntamento
    [InlineData("foto di ieri alle 5")]
    [InlineData("ieri dentista alle 5")]
    // una ricerca, un programma da aprire, una domanda, la posta
    [InlineData("cerca dentista domani alle 5")]
    [InlineData("cerca il dentista domani alle 5")]
    [InlineData("trova la bolletta di domani alle 5")]
    [InlineData("trovami il referto di giovedì alle 9")]
    [InlineData("apri word domani alle 5")]
    [InlineData("avvia chrome domani alle 10")]
    [InlineData("mostrami le foto di domani alle 5")]
    [InlineData("fammi vedere la bolletta domani alle 10")]
    [InlineData("che impegni ho domani alle 5")]
    [InlineData("cosa ho domani alle 17")]
    [InlineData("quando ho il dentista domani alle 5")]
    [InlineData("dove ho messo la bolletta di domani alle 5")]
    [InlineData("chi viene domani alle 5")]
    [InlineData("dentista domani alle 5?")]
    [InlineData("mail di paypal di domani alle 5")]
    [InlineData("la posta di domani alle 10")]
    public void NonELaFormaDiUnAppuntamento(string testo) => Assert.Null(Interprete.CosaGiornoOra(testo, Ora));

    /// <summary>Le forme che l'interprete capisce gia' da solo come appuntamento nuovo restano appuntamenti.</summary>
    [Theory]
    [InlineData("segna il dentista domani alle 10")]
    [InlineData("ricordami di chiamare Luigi alle 18")]
    [InlineData("ricordami il dentista domani alle 10")]
    [InlineData("metti in calendario la visita giovedì alle 9")]
    [InlineData("appuntamento dal dentista domani alle 10")]
    [InlineData("domani alle 10 ho il dentista")]
    [InlineData("devo andare dal notaio venerdì alle 11")]
    public void LeFormeCheLInterpreteCapisceGia_RestanoAppuntamenti(string testo) =>
        Assert.Equal(Tipo.NuovoAppuntamento, Interprete.AppuntamentoScritto(testo, Ora)?.Tipo);

    /// <summary>Le ricerche col periodo, le parole sole, le domande e i comandi non diventano appuntamenti.</summary>
    [Theory]
    [InlineData("fattura dicembre")]
    [InlineData("foto di ieri")]
    [InlineData("bolletta novembre")]
    [InlineData("foto natale 2025")]
    [InlineData("foto di natale")]
    [InlineData("bolletta")]
    [InlineData("natale")]
    [InlineData("gdmenu")]
    [InlineData("word")]
    [InlineData("domani")]
    [InlineData("gennaio")]
    [InlineData("16 dicembre")]
    [InlineData("2")]
    [InlineData("la seconda")]
    [InlineData("cerca il dentista")]
    [InlineData("che impegni ho domani")]
    [InlineData("cancella il dentista")]
    [InlineData("sposta il dentista a giovedì")]
    [InlineData("quando ho il dentista")]
    [InlineData("mail di paypal")]
    [InlineData("apri word")]
    [InlineData("ho pagato la bolletta ieri")]
    [InlineData("quanto fa 230 per 12")]
    [InlineData("che ore sono")]
    [InlineData("grazie")]
    [InlineData("sì")]
    [InlineData("no")]
    public void IlResto_NonEUnAppuntamento(string testo) => Assert.Null(Interprete.AppuntamentoScritto(testo, Ora));

    // ================================================================== il testo della riga
    [Theory]
    [InlineData("dentista domani alle 17", "Segna nel calendario: dentista, domani alle 17")]
    [InlineData("domani alle 10 dentista", "Segna nel calendario: dentista, domani alle 10")]
    [InlineData("alle 17 dentista giovedì", "Segna nel calendario: dentista, giovedì 17 dicembre alle 17")]
    [InlineData("foto tessera lunedì alle 9", "Segna nel calendario: foto tessera, lunedì 21 dicembre alle 9")]
    [InlineData("il 20 gennaio alle 9 oculista", "Segna nel calendario: oculista, mercoledì 20 gennaio 2027 alle 9")]
    [InlineData("dentista dopodomani alle 9 e mezza", "Segna nel calendario: dentista, giovedì 17 dicembre alle 9 e mezza")]
    [InlineData("dentista oggi alle 18", "Segna nel calendario: dentista, oggi alle 18")]
    [InlineData("pranzo da Maria domenica alle 13", "Segna nel calendario: pranzo da maria, domenica 20 dicembre alle 13")]
    [InlineData("pranzo dai nonni domani a mezzogiorno", "Segna nel calendario: pranzo dai nonni, domani a mezzogiorno")]
    // l'ora tra l'una e le sette senza mattina ne' sera resta com'e' scritta: Invio chiede "Di mattina o di sera?"
    [InlineData("dentista domani alle 5", "Segna nel calendario: dentista, domani alle 5")]
    [InlineData("dentista domani alle 7 e mezza", "Segna nel calendario: dentista, domani alle 7 e mezza")]
    [InlineData("dentista giovedì all'una", "Segna nel calendario: dentista, giovedì 17 dicembre all'una")]
    // ...detta chiara e' quella
    [InlineData("dentista domani alle 5 di sera", "Segna nel calendario: dentista, domani alle 17")]
    [InlineData("dentista domani alle 5 di mattina", "Segna nel calendario: dentista, domani alle 5")]
    [InlineData("dentista domani alle 17:30", "Segna nel calendario: dentista, domani alle 17 e mezza")]
    // il giorno della settimana che non torna col numero resta com'e' scritto: Invio chiede quale dei due
    [InlineData("martedì 21 dentista alle 10", "Segna nel calendario: dentista, martedì 21 alle 10")]
    [InlineData("dentista lunedì 22 dicembre alle 10", "Segna nel calendario: dentista, lunedì 22 dicembre alle 10")]
    [InlineData("dentista martedì 21 alle 5", "Segna nel calendario: dentista, martedì 21 alle 5")]
    // ...quando torna, e' quel giorno
    [InlineData("dentista lunedì 21 alle 10", "Segna nel calendario: dentista, lunedì 21 dicembre alle 10")]
    public void LaRiga_DiceLaCosaEQuando(string scritto, string riga)
    {
        var c = Interprete.AppuntamentoScritto(scritto, Ora);
        Assert.NotNull(c);
        Assert.Equal(riga, Cervello.RigaCalendario(c!, Ora));
    }

    [Fact]
    public void LaRiga_SenzaIlGiornoOSenzaLOra_DiceQuelloCheCE()
    {
        var domani = new DataTrovata(new DateTime(2026, 12, 16), false, true, "", null);
        var alle18 = new DataTrovata(new DateTime(2026, 12, 15, 18, 0, 0), true, false, "", null);
        Assert.Equal("Segna nel calendario: dentista, domani", Cervello.RigaCalendario(new Comando(Tipo.NuovoAppuntamento, "", domani, Argomento: "dentista"), Ora));
        Assert.Equal("Segna nel calendario: chiamare luigi, alle 18", Cervello.RigaCalendario(new Comando(Tipo.NuovoAppuntamento, "", alle18, Argomento: "chiamare luigi"), Ora));
        Assert.Equal("Segna nel calendario: dentista", Cervello.RigaCalendario(new Comando(Tipo.NuovoAppuntamento, "", null, Argomento: "dentista"), Ora));
        Assert.Equal("Segna nel calendario: domani", Cervello.RigaCalendario(new Comando(Tipo.NuovoAppuntamento, "", domani), Ora));
        Assert.Equal("Segna nel calendario", Cervello.RigaCalendario(new Comando(Tipo.NuovoAppuntamento, ""), Ora));
    }

    /// <summary>Un'ora incerta per oggi, con la mattina gia' passata, e' quella del pomeriggio (Invio non chiede niente).</summary>
    [Fact]
    public void LaRiga_OggiConLaMattinaPassata_ELOraDelPomeriggio()
    {
        var c = Interprete.AppuntamentoScritto("dentista oggi alle 5", Ora);
        Assert.Equal("Segna nel calendario: dentista, oggi alle 17", Cervello.RigaCalendario(c!, Ora));
        // alle tre di notte invece ci sono ancora tutte e due: resta "alle 5"
        var notte = new DateTime(2026, 12, 15, 3, 0, 0);
        Assert.Equal("Segna nel calendario: dentista, oggi alle 5", Cervello.RigaCalendario(Interprete.AppuntamentoScritto("dentista oggi alle 5", notte)!, notte));
    }

    // ================================================================== la riga c'e' esattamente quando Invio segna
    public static IEnumerable<object[]> Scritti()
    {
        // ---- una cosa + un giorno + un'ora: appuntamento (anche quando la cosa sembra un file da cercare)
        foreach (var si in new[]
        {
            "dentista domani alle 5", "dentista domani alle 17", "domani alle 10 dentista", "alle 17 dentista giovedì", "domani dentista ore 10",
            "foto tessera domani alle 17", "foto tessera lunedì alle 9", "il 20 gennaio alle 9 oculista", "pranzo da Maria domenica alle 13",
            "bolletta da pagare domani alle 10", "bolletta domani alle 10", "referto analisi giovedì alle 9", "pranzo di natale domani alle 13",
            "visita cardiologo 3 febbraio ore 15", "dentista dopodomani alle 9 e mezza", "parrucchiere venerdì alle 16", "dentista oggi alle 18",
            "cena con Paolo stasera alle 20", "tagliando macchina il 12 gennaio alle 8 e mezza", "giovedì prossimo alle 15 commercialista",
            "Dentista Domani Alle 10", "DENTISTA DOMANI ALLE 10", "dentista, domani alle 10.", "martedì 21 dentista alle 10", "dentista lunedì 22 alle 5",
            // ---- e quello che e' gia' un comando chiaro
            "segna il dentista domani alle 10", "ricordami di chiamare Luigi alle 18", "appuntamento dal dentista domani alle 10",
            "ricordami il dentista giovedì", "devo andare dal notaio venerdì alle 11",
        }) yield return new object[] { si, true };
        foreach (var no in new[]
        {
            // ---- ricerche col periodo e parole sole: si cercano nel computer
            "fattura dicembre", "foto di ieri", "foto di ieri alle 5", "bolletta novembre", "foto natale 2025", "foto di natale", "bolletta", "natale",
            "gdmenu", "word", "referto", "dent",
            // ---- un giorno o un mese da soli: gli impegni di quel giorno
            "domani", "gennaio", "16 dicembre", "lunedì",
            // ---- pezzi senza la cosa
            "domani alle 5", "alle 5", "giovedì alle 17",
            // ---- comandi, domande, posta
            "cerca il dentista", "cerca dentista domani alle 5", "trova la bolletta di domani alle 5", "che impegni ho domani", "cosa ho domani alle 17",
            "cancella il dentista", "sposta il dentista a giovedì", "quando ho il dentista", "mail di paypal", "apri word", "apri word domani alle 5",
            "ho pagato la bolletta ieri", "quanto fa 230 per 12", "che ore sono", "grazie", "ciao", "sì", "no", "2", "la seconda",
            // ---- un giorno gia' passato
            "ieri dentista alle 5",
        }) yield return new object[] { no, false };
    }

    /// <summary>Senza l'aiuto del classificatore (decidono le regole): la riga del calendario c'e' se e solo se Invio fa partire
    /// l'appuntamento. Quando c'e', nel computer non si cerca, e andando fino in fondo l'appuntamento viene segnato.</summary>
    [Theory]
    [MemberData(nameof(Scritti))]
    public void LaRigaCE_SeESoloSeInvioSegna(string scritto, bool appuntamento)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            Assert.True(appuntamento == (s.Cervello.AppuntamentoScritto(scritto) != null), "la riga: " + scritto);
            Assert.Empty(s.Detto);                                   // guardare se c'e' la riga non cambia niente e non fa dire niente
            Assert.False(s.Cervello.AspettaRisposta);
            s.Scrive(scritto);
            Assert.True(appuntamento == Avviato(s), s.ToString());
            if (!appuntamento) { Assert.Empty(s.Arch.Tutti()); return; }
            Assert.Empty(pc.Chiesti);                                // mai una ricerca nel computer
            Assert.Null(s.Azioni[^1].File);
            FinoInFondo(s);
            Assert.True(s.Arch.Tutti().Count == 1, s.ToString());
        }
    }

    /// <summary>Col classificatore vero dell'app (dove c'e') le due cose vanno ancora insieme, qualunque cosa lui capisca; e la
    /// forma "una cosa + un giorno + un'ora" e' un appuntamento comunque.</summary>
    [Theory]
    [MemberData(nameof(Scritti))]
    public void ColClassificatoreVero_LaRigaEInvioVannoInsieme(string scritto, bool appuntamento)
    {
        var (s, pc) = RicercaBanco.Nuovo(vero: true);
        using (s)
        {
            bool riga = s.Cervello.AppuntamentoScritto(scritto) != null;
            s.Scrive(scritto);
            Assert.True(riga == Avviato(s), $"riga={riga}\n{s}");
            if (Interprete.CosaGiornoOra(scritto, s.Adesso) != null)
            {
                Assert.True(riga && appuntamento, s.ToString());
                Assert.Empty(pc.Chiesti);
            }
            if (riga) { FinoInFondo(s); Assert.True(s.Arch.Tutti().Count == 1, s.ToString()); }
            else Assert.Empty(s.Arch.Tutti());
        }
    }

    // ================================================================== Invio: l'appuntamento, mai la ricerca
    /// <summary>"bolletta" da sola si cerca nel computer (e si trova); "bolletta da pagare domani alle 10" e' un appuntamento.</summary>
    [Theory]
    [InlineData("bolletta", "bolletta da pagare domani alle 10")]
    [InlineData("natale", "pranzo di natale domani alle 13")]
    [InlineData("referto", "referto analisi giovedì alle 9")]
    public void LaStessaParola_DaSolaSiCerca_ColGiornoELOraSiSegna(string parola, string appuntamento)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            Assert.Null(s.Cervello.AppuntamentoScritto(parola));
            s.Scrive(parola);
            Assert.True(s.Azioni[^1].File is { Count: > 0 }, s.ToString());
            Assert.Single(pc.Chiesti);

            Assert.NotNull(s.Cervello.AppuntamentoScritto(appuntamento));
            s.Scrive(appuntamento);
            Assert.True(Avviato(s), s.ToString());
            Assert.Single(pc.Chiesti);                               // nessuna ricerca in piu'
            Assert.Null(s.Azioni[^1].File);
        }
    }

    /// <summary>Invio e il clic sulla riga fanno la stessa cosa (nell'app il clic chiama proprio Invio): l'appuntamento segnato
    /// e' quello che la riga prometteva.</summary>
    [Theory]
    [InlineData("dentista domani alle 17", "dentista", "16/12/2026 17:00")]
    [InlineData("foto tessera lunedì alle 9", "foto tessera", "21/12/2026 09:00")]
    [InlineData("il 20 gennaio alle 9 oculista", "oculista", "20/01/2027 09:00")]
    [InlineData("pranzo da Maria domenica alle 13", "pranzo da maria", "20/12/2026 13:00")]
    public void QuelloCheSiSegna_EQuelloDellaRiga(string scritto, string titolo, string quando)
    {
        var (s, _) = RicercaBanco.Nuovo();
        using (s)
        {
            var c = s.Cervello.AppuntamentoScritto(scritto);
            Assert.NotNull(c);
            Assert.Equal(titolo, c!.Argomento);
            Assert.Equal(quando, c.Data!.Quando.ToString("dd/MM/yyyy HH:mm"));
            s.Scrive(scritto);
            FinoInFondo(s);
            var a = Assert.Single(s.Arch.Tutti());
            Assert.Equal(titolo, a.Titolo);
            Assert.Equal(quando, a.Inizio.ToString("dd/MM/yyyy HH:mm"));
        }
    }

    /// <summary>L'ora da chiarire: la riga dice "alle 5", Invio chiede "Di mattina o di sera?" e poi segna quella detta.</summary>
    [Theory]
    [InlineData("di sera", "16/12/2026 17:00")]
    [InlineData("di mattina", "16/12/2026 05:00")]
    public void LOraDaChiarire_LaRigaNonLaIndovina_InvioLaChiede(string parte, string quando)
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            Assert.Equal("Segna nel calendario: dentista, domani alle 5", Cervello.RigaCalendario(s.Cervello.AppuntamentoScritto("dentista domani alle 5")!, s.Adesso));
            s.Scrive("dentista domani alle 5");
            Assert.Equal(AiutiCreazione.MattinaOSera, s.UltimaRisposta);
            s.Scrive(parte);
            FinoInFondo(s);                                          // ("...: giusto?" -> "sì", se lo chiede)
            Assert.Equal(quando, Assert.Single(s.Arch.Tutti()).Inizio.ToString("dd/MM/yyyy HH:mm"));
            Assert.Empty(pc.Chiesti);
        }
    }

    /// <summary>Il giorno che non torna col numero: la riga lo scrive com'e', Invio chiede quale dei due.</summary>
    [Fact]
    public void IlGiornoCheNonTorna_LaRigaNonLoIndovina_InvioLoChiede()
    {
        var (s, _) = RicercaBanco.Nuovo();
        using (s)
        {
            Assert.Equal("Segna nel calendario: dentista, martedì 21 alle 10", Cervello.RigaCalendario(s.Cervello.AppuntamentoScritto("martedì 21 dentista alle 10")!, s.Adesso));
            s.Scrive("martedì 21 dentista alle 10");
            Assert.Matches(DueGiorni, s.UltimaRisposta);
            Assert.Empty(s.Arch.Tutti());
        }
    }

    // ================================================================== quando la riga non c'e'
    /// <summary>Con un tasto acceso si cerca soltanto li': niente riga del calendario e niente appuntamento.</summary>
    [Theory]
    [InlineData("app")] [InlineData("cartelle")] [InlineData("file")] [InlineData("email")]
    [InlineData("video")] [InlineData("musica")] [InlineData("foto")] [InlineData("calendario")]
    public void ColTastoAcceso_NienteRiga_ENienteAppuntamento(string filtro)
    {
        var (s, _) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Cervello.FiltroCerca = filtro;
            foreach (var scritto in new[] { "dentista domani alle 17", "foto tessera lunedì alle 9", "bolletta da pagare domani alle 10" })
            {
                Assert.Null(s.Cervello.AppuntamentoScritto(scritto));
                s.Scrive(scritto);
                Assert.False(Avviato(s), s.ToString());
            }
            Assert.Empty(s.Arch.Tutti());
            // spento il tasto, la riga torna
            s.Cervello.FiltroCerca = "";
            Assert.NotNull(s.Cervello.AppuntamentoScritto("dentista domani alle 17"));
        }
    }

    /// <summary>Mentre Ghiotto aspetta una risposta quello che si scrive risponde a lui: la riga non c'e'.</summary>
    [Theory]
    [InlineData("dentista domani", "alle 10")]                       // "A che ora devi andare dal dentista?"
    [InlineData("dentista domani alle 5", "di sera")]                // "Di mattina o di sera?"
    [InlineData("dentista domani alle 17", "sì")]                    // "...: giusto?"
    [InlineData("cerca", "bolletta")]                                // "Cosa cerco?"
    [InlineData("mail di paypal", "di novembre")]                    // "Se vuoi che restringa il campo..."
    public void MentreAspettaUnaRisposta_NienteRiga(string prima, string risposta)
    {
        var (s, _) = RicercaBanco.Nuovo(vero: true);
        using (s)
        {
            s.Scrive(prima);
            if (s.Arch.Tutti().Count > 0) return;                    // (l'ha segnato subito, senza chiedere: non c'e' nessuna domanda aperta)
            Assert.True(s.Cervello.AspettaRisposta && !s.Cervello.HaChiestoAltro, s.ToString());
            foreach (var scritto in new[] { risposta, "oculista giovedì alle 9", "segna il dentista domani alle 10" })
                Assert.Null(s.Cervello.AppuntamentoScritto(scritto));
        }
    }

    /// <summary>Dopo UNA cosa trovata ("Vuoi che la apra?") una frase cosi' non risponde alla domanda: Invio segna, quindi la riga c'e'.</summary>
    [Fact]
    public void AllaDomandaVuoiCheLaApra_LAppuntamentoScrittoSiSegna_ELaRigaCE()
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Scrive("referto");
            Assert.EndsWith("Vuoi che la apra?", s.UltimaRisposta);
            Assert.NotNull(s.Cervello.AppuntamentoScritto("dentista domani alle 17"));
            Assert.Null(s.Cervello.AppuntamentoScritto("sì"));
            Assert.Null(s.Cervello.AppuntamentoScritto("aprila"));
            s.Scrive("dentista domani alle 17");
            Assert.True(Avviato(s), s.ToString());
            Assert.Empty(pc.Aperti);
            Assert.Single(pc.Chiesti);
        }
    }

    /// <summary>Con un elenco accanto: "2" e "la seconda" scelgono dall'elenco (niente riga); un appuntamento scritto resta un appuntamento.</summary>
    [Theory]
    [InlineData("bolletta")]                 // un elenco di cose del computer
    [InlineData("mail di paypal")]           // un elenco di mail (qui c'e' anche la domanda del restringere: niente riga)
    public void ConUnElencoAccanto_IlNumeroSceglie_LAppuntamentoSiSegna(string ricerca)
    {
        var (s, _) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Scrive(ricerca);
            foreach (var scelta in new[] { "2", "il 2", "la seconda", "apri la 2", "aprila" }) Assert.Null(s.Cervello.AppuntamentoScritto(scelta));
            bool domanda = s.Cervello.AspettaRisposta;
            Assert.Equal(!domanda, s.Cervello.AppuntamentoScritto("dentista domani alle 17") != null);
            s.Scrive("dentista domani alle 17");
            Assert.True(Avviato(s), s.ToString());
            Assert.False(s.HaAperto());
        }
    }

    /// <summary>Dopo "Ti serve altro?" si puo' scrivere subito un altro appuntamento: la riga c'e' e Invio lo segna.</summary>
    [Fact]
    public void DopoTiServeAltro_LaRigaCE()
    {
        var (s, _) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Scrive("che ore sono");
            Assert.EndsWith("Ti serve altro?", s.UltimaRisposta);
            Assert.NotNull(s.Cervello.AppuntamentoScritto("dentista domani alle 17"));
            Assert.Null(s.Cervello.AppuntamentoScritto("no"));
            Assert.Null(s.Cervello.AppuntamentoScritto("no grazie"));
            s.Scrive("dentista domani alle 17");
            Assert.True(Avviato(s), s.ToString());
        }
    }

    /// <summary>Appena segnato un appuntamento, "alle 11" e "no, giovedì alle 9" parlano di quello (niente riga: Invio non ne segna
    /// uno nuovo); un altro appuntamento intero ha la sua riga e si segna.</summary>
    [Fact]
    public void AppenaSegnato_LeCorrezioniNonHannoLaRiga_UnAltroAppuntamentoSi()
    {
        var (s, _) = RicercaBanco.Nuovo(vero: true);
        using (s)
        {
            s.SegnaScritto("dentista domani alle 10");
            Assert.Single(s.Arch.Tutti());
            foreach (var correzione in new[] { "alle 11", "no, alle 11", "no, giovedì alle 9", "avvisami alle 9", "giovedì alle 9" })
                Assert.Null(s.Cervello.AppuntamentoScritto(correzione));
            Assert.NotNull(s.Cervello.AppuntamentoScritto("oculista giovedì alle 9"));
            s.Scrive("no, alle 11");
            Assert.Equal("16/12/2026 11:00", Assert.Single(s.Arch.Tutti()).Inizio.ToString("dd/MM/yyyy HH:mm"));     // ha corretto quello, non ne ha fatto un altro
            Assert.NotNull(s.Cervello.AppuntamentoScritto("oculista giovedì alle 9"));
            s.SegnaScritto("oculista giovedì alle 9");
            Assert.Equal(2, s.Arch.Tutti().Count);
        }
    }

    /// <summary>Mentre bussa per un promemoria quello che si scrive risponde al promemoria: l'app non mostra la riga.</summary>
    [Fact]
    public void MentreBussaPerUnPromemoria_NienteRiga()
    {
        var (s, _) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Attesa = t => t >= TimeSpan.FromSeconds(8) ? new TaskCompletionSource().Task : Task.CompletedTask;      // il promemoria resta li' a bussare
            var a = new Appuntamento { Titolo = "pastiglia", Inizio = s.Adesso.AddMinutes(30), Avvisato = true };
            s.Arch.Salva(a);
            _ = s.Conv.Promemoria(new EventoPromemoria(a, s.Cervello.TestoPromemoria(a, s.Adesso), false));
            Assert.True(s.Conv.PromemoriaInCorso);
            Assert.Null(s.Cervello.AppuntamentoScritto("dentista domani alle 17", s.Conv.PromemoriaInCorso));
            // chiuso il promemoria, la riga torna
            s.Scrive("ok");
            Assert.False(s.Conv.PromemoriaInCorso);
            Assert.NotNull(s.Cervello.AppuntamentoScritto("dentista domani alle 17", s.Conv.PromemoriaInCorso));
        }
    }

    /// <summary>Troppo poco per capire (una o due lettere) e le frasi vuote: niente riga.</summary>
    [Theory]
    [InlineData("")] [InlineData(" ")] [InlineData("d")] [InlineData("de")] [InlineData("10")]
    public void TroppoPoco_NienteRiga(string scritto)
    {
        var (s, _) = RicercaBanco.Nuovo(vero: true);
        using (s) Assert.Null(s.Cervello.AppuntamentoScritto(scritto));
    }

    /// <summary>Mentre si scrive, lettera dopo lettera: la riga compare solo quando quello che c'e' e' gia' un appuntamento, e
    /// guardare non lascia traccia (nessuna risposta, nessuna domanda aperta, niente in calendario).</summary>
    [Fact]
    public void LetteraDopoLettera_LaRigaCompareQuandoEUnAppuntamento_ENonLasciaTraccia()
    {
        var (s, pc) = RicercaBanco.Nuovo();
        using (s)
        {
            const string intera = "foto tessera domani alle 17";
            var conRiga = new List<string>();
            for (int i = 1; i <= intera.Length; i++)
                if (s.Cervello.AppuntamentoScritto(intera[..i]) != null) conRiga.Add(intera[..i]);
            Assert.Equal(new[] { "foto tessera domani alle 1", "foto tessera domani alle 17" }, conRiga);
            Assert.Empty(s.Detto);
            Assert.Empty(pc.Chiesti);
            Assert.Empty(s.Arch.Tutti());
            Assert.False(s.Cervello.AspettaRisposta);
            Assert.False(s.Cervello.HaChiestoAltro);
        }
    }

    /// <summary>A voce non cambia niente: "foto tessera domani alle 17" detto col nome non e' diventato un appuntamento per
    /// questa regola (la regola e' di quello che si SCRIVE; a voce decidono le frasi di sempre).</summary>
    [Fact]
    public void AVoce_LaRegolaDelloScrittoNonVale()
    {
        var (s, _) = RicercaBanco.Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, foto tessera domani alle 17", wake: true);
            Assert.False(Avviato(s), s.ToString());
            Assert.Empty(s.Arch.Tutti());
        }
    }
}
