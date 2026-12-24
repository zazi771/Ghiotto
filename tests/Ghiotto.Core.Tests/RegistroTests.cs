using System.Reflection;
using System.Text.RegularExpressions;
using Ghiotto.Core;

namespace Ghiotto.Core.Tests;

// Decisione 19: quello che si SCRIVE nella barra non deve finire nel registro (ghiotto.log), in nessuna forma:
// ne' la frase, ne' la risposta di Ghiotto a quella frase, ne' gli errori che la riportano, ne' le righe che vengono dopo
// e la ripetono (la conferma a voce, "ripeti", il tasto filtro, la voce di Ghiotto risentita dal microfono).
// Quello che si DICE a voce resta scritto com'era.

/// <summary>Un motore di ricerca che si rompe riportando nella lamentela la frase cercata (come farebbe un programma vero).</summary>
sealed class ComputerCheSiRompe : ICercaFile
{
    public RisultatoFile? Cerca(string testo, int max = 20) => throw new InvalidOperationException("non riesco a cercare '" + testo + "' nel disco");
}

/// <summary>Un motore che si segna se, mentre lo si interroga, il filo sta lavorando a una frase scritta.</summary>
sealed class ComputerCheGuarda : ICercaFile
{
    readonly ComputerFinto vero = new();
    public readonly List<(string testo, bool scritta, string riga)> Viste = new();
    public string Filtro { get => vero.Filtro; set => vero.Filtro = value; }
    public RisultatoFile? Cerca(string testo, int max = 20)
    {
        // quello che un altro pezzo del programma scriverebbe nel registro proprio adesso (passa da Registro.Riga, come nell'app)
        Viste.Add((testo, Registro.InFraseScritta, Registro.Riga($"[posta] Posta: '{testo}' corretto in '{testo}'")));
        return vero.Cerca(testo, max);
    }
}

public class RegistroTests
{
    static Simulatore Casa()
    {
        var s = new Simulatore();
        s.Cervello.Classificatore = null;
        s.Cervello.Computer = new ComputerFinto();
        return s;
    }

    static string Tutto(Simulatore s) => "\n" + s + "\n--- registro:\n" + string.Join("\n", s.Log);

    /// <summary>Nessuna riga del registro contiene una di queste parole (maiuscole, accenti e pezzi di parola compresi).</summary>
    static void Mai(Simulatore s, params string[] parole)
    {
        foreach (var riga in s.Log)
        {
            var n = Testo.SenzaAccenti(riga.ToLowerInvariant());
            foreach (var p in parole)
                Assert.False(n.Contains(Testo.SenzaAccenti(p.ToLowerInvariant())), $"nel registro c'e' la parola scritta \"{p}\": {riga}" + Tutto(s));
        }
    }

    // ------------------------------------------------------------ la frase scritta e la sua risposta
    [Theory]
    [InlineData("cerca bolletta", "2 cose trovate nel computer", "bolletta")]                    // (dopo un elenco non fa piu' domande)
    [InlineData("cerca le foto di natale", "3 cose trovate nel computer", "natale", "foto")]
    [InlineData("segna il dentista domani alle cinque", "con una domanda", "dentista", "domani", "cinque", "segna")]      // ("Di mattina o di sera?")
    [InlineData("segna il dentista domani alle 17", "con una domanda", "dentista", "domani", "17", "segna")]             // ("...: giusto?")
    [InlineData("ricordami la pastiglia", "con una domanda", "pastiglia", "ricordami")]
    [InlineData("cerca le mail di paypal", "3 mail trovate", "paypal")]
    [InlineData("apri word", "azione Apri, con una domanda", "word")]
    [InlineData("xyzzy qwerty", "non ha capito, con una domanda", "xyzzy", "qwerty")]
    [InlineData("che impegni ho dopodomani", "calendario, con una domanda", "impegni", "dopodomani")]
    [InlineData("nasconditi", "azione Nascondi", "nasconditi")]      // (il nome dell'azione fatta c'e': e' il tipo di risposta, non la parola scritta)
    public void FraseScritta_NelRegistroNonCeUnaParola_SoloCheTipoDiRisposta(string frase, string genere, params string[] parole)
    {
        using var s = Casa();
        s.Scrive(frase);
        Assert.Single(s.Detto);
        Assert.Equal(new[] { "UTENTE (scritto): [testo non registrato]" }, s.Log.Where(l => l.StartsWith("UTENTE")).ToArray());
        Assert.Equal(new[] { "GHIOTTO: [risposta a una frase scritta: " + genere + "]" }, s.Log.Where(l => l.StartsWith("GHIOTTO")).ToArray());
        Mai(s, parole);
        // e non c'e' nemmeno una parola di quello che Ghiotto ha risposto (puo' ripetere quelle scritte)
        var risposta = Regex.Matches(Testo.SenzaAccenti(s.Detto[0].ToLowerInvariant()), @"[a-z]{6,}").Select(m => m.Value)
            .Where(w => !"risposta scritta trovate trovata computer calendario cambiato domanda azione capito parole".Split(' ').Contains(w)).ToArray();
        Mai(s, risposta);
    }

    [Fact]
    public void AppuntamentoScritto_DallaFraseAlSi_NelRegistroSoloRigheNeutre()
    {
        // da quando Ghiotto ripete sempre l'appuntamento ("...: giusto?") le battute scritte sono tre: nessuna lascia una parola
        using var s = Casa();
        s.Scrive("segna il dentista domani alle cinque");
        Assert.Equal(AiutiCreazione.MattinaOSera, s.UltimaRisposta);
        s.Scrive("di sera");
        Assert.Equal("Domani alle 17 devi andare dal dentista: giusto?", s.UltimaRisposta);
        s.Scrive("sì");
        Assert.StartsWith("Ok! Domani alle 17 devi andare dal dentista.", s.UltimaRisposta);
        Assert.Single(s.Arch.Tutti());
        Assert.Equal(new[] { "UTENTE (scritto): [testo non registrato]", "UTENTE (scritto): [testo non registrato]", "UTENTE (scritto): [testo non registrato]" },
                     s.Log.Where(l => l.StartsWith("UTENTE")).ToArray());
        Assert.Equal(new[]
        {
            "GHIOTTO: [risposta a una frase scritta: con una domanda]",
            "GHIOTTO: [risposta a una frase scritta: con una domanda]",
            "GHIOTTO: [risposta a una frase scritta: calendario cambiato, con una domanda]",
        }, s.Log.Where(l => l.StartsWith("GHIOTTO")).ToArray());
        Mai(s, "dentista", "domani", "cinque", "sera", "segna", "ricordo", "mezz");
    }

    [Fact]
    public void FraseScritta_TanteDiFila_NelRegistroSoloRigheNeutre()
    {
        using var s = Casa();
        var frasi = new[]
        {
            "segna la visita dal cardiologo martedì alle 9", "sì", "sposta il cardiologo a mercoledì", "sì", "cancella il cardiologo", "sì",
            "cerca la ricetta del tiramisù", "la prima", "cerca le mail di paypal", "la seconda", "grazie", "no",
        };
        foreach (var f in frasi) s.Scrive(f);
        Assert.Equal(frasi.Length, s.Log.Count(l => l == "UTENTE (scritto): [testo non registrato]"));
        Assert.All(s.Log.Where(l => l.StartsWith("GHIOTTO")), l => Assert.StartsWith(Registro.RispostaAScritto, l));
        Assert.Equal(s.Detto.Count, s.Log.Count(l => l.StartsWith("GHIOTTO")));
        Mai(s, "cardiologo", "visita", "martedi", "mercoledi", "ricetta", "tiramisu", "paypal", "bolletta", "grazie");
    }

    // ------------------------------------------------------------ la voce resta com'era
    [Fact]
    public void FraseDetta_NelRegistroRestaComEra_ConLeSueParoleELaRisposta()
    {
        using var s = Casa();
        var frasi = new[]
        {
            // (dopo un elenco non c'e' una domanda: la scelta si dice col nome, "sì" da solo non risponderebbe a niente)
            "Ehi Ghiotto, cerca la bolletta", "Ehi Ghiotto, apri la prima", "Ehi Ghiotto, segna il dentista domani alle cinque", "di sera", "sì", "no grazie",
        };
        foreach (var f in frasi) s.Dice(f);
        Assert.Equal(frasi.Length, s.Detto.Count);
        var attese = frasi.SelectMany((f, i) => new[] { "UTENTE (voce): " + f, "GHIOTTO: " + s.Detto[i] }).ToList();
        Assert.Equal(attese, s.Log.Where(l => l.StartsWith("UTENTE") || l.StartsWith("GHIOTTO")).ToList());
        Assert.Contains("Bolletta Enel", s.Detto[0]);
        Assert.Equal(AiutiCreazione.MattinaOSera, s.Detto[2]);
        Assert.Equal("Domani alle 17 devi andare dal dentista: giusto?", s.Detto[3]);
        Assert.StartsWith("Ok! Domani alle 17 devi andare dal dentista.", s.Detto[4]);
        Assert.DoesNotContain(s.Log, l => l.Contains("…") || l.Contains(Registro.NonRegistrato));
    }

    [Fact]
    public void SenzaNienteDiScritto_LeRigheDellaConversazioneNonCambianoDiUnaVirgola()
    {
        // tutto quello che la conversazione scrive, quando non e' stato scritto niente nella barra, arriva alla scena com'e'
        using var s = Casa();
        s.Dice("Ehi Ghiotto").Dice("che impegni ho domani?", wake: false);
        s.MentreParla(detto => detto);                                      // il microfono risente la sua voce
        s.Dice("Ehi Ghiotto, segna il dentista giovedì alle 10");
        s.Eco("te lo ricordo mezz'ora prima ti serve altro");
        s.Dice("chiacchiere della televisione sul dentista", wake: false);
        s.Dice("no", wake: false);
        Assert.DoesNotContain(s.Log, l => l.Contains("…") || l.Contains(Registro.NonRegistrato));
        Assert.Contains(s.Log, l => l.Contains("dentista") && !l.StartsWith("UTENTE") && !l.StartsWith("GHIOTTO"));   // (le righe dell'eco, intere)
        foreach (var riga in s.Log) Assert.Equal(riga, s.Conv.PerIlRegistro(riga));
    }

    // ------------------------------------------------------------ le parole scritte non tornano nelle righe dopo
    [Fact]
    public void CominciataScrivendoEFinitaAVoce_LaConfermaNonRiportaLeParoleScritte()
    {
        using var s = Casa();
        s.Scrive("segna dentista");
        Assert.Equal("Quando devi andare dal dentista?", s.UltimaRisposta);
        s.Dice("domani alle cinque", wake: false);
        Assert.Equal(AiutiCreazione.MattinaOSera, s.UltimaRisposta);
        s.Dice("di sera", wake: false);
        Assert.Equal("Domani alle 17 devi andare dal dentista: giusto?", s.UltimaRisposta);   // a voce lo dice...
        Assert.Equal("GHIOTTO: Domani alle 17 devi andare dal …: giusto?", s.Log.Last(l => l.StartsWith("GHIOTTO")));   // ...nel registro no
        s.Dice("sì", wake: false);
        Assert.Contains("dentista", s.UltimaRisposta);
        Mai(s, "dentista", "segna");
        // quello che ha DETTO il papa' resta com'e', e della risposta resta tutto il resto
        Assert.Contains("UTENTE (voce): domani alle cinque", s.Log);
        Assert.Contains("UTENTE (voce): di sera", s.Log);
        Assert.Contains("UTENTE (voce): sì", s.Log);
        var conferma = s.Log.Last(l => l.StartsWith("GHIOTTO"));
        Assert.StartsWith("GHIOTTO: Ok! Domani alle 17 devi andare dal ….", conferma);
        Assert.Single(s.Arch.Tutti());
    }

    [Fact]
    public void Ripeti_DopoUnaFraseScritta_NonRiportaLeParoleScritte()
    {
        using var s = Casa();
        s.Scrive("cerca bolletta");
        s.Dice("Ehi Ghiotto, ripeti");
        Assert.Contains("Bolletta", s.UltimaRisposta);
        Mai(s, "bolletta");
        Assert.Contains("UTENTE (voce): Ehi Ghiotto, ripeti", s.Log);
        Assert.Contains(s.Log, l => l.StartsWith("GHIOTTO: ") && l.Contains("…") && l.Contains("Enel"));   // (il nome del file trovato resta, senza la parola scritta)
    }

    [Fact]
    public void LaSuaVoceRisentitaDalMicrofono_NonRiportaLeParoleScritte()
    {
        using var s = Casa();
        s.MentreParla(detto => detto);                                      // mentre risponde il microfono lo risente
        s.Scrive("segna il dentista domani alle 17");
        Assert.Equal("Domani alle 17 devi andare dal dentista: giusto?", s.UltimaRisposta);
        s.MentreParla(detto => detto);
        s.Scrive("sì");
        Assert.StartsWith("Ok! Domani alle 17 devi andare dal dentista.", s.UltimaRisposta);
        s.Eco("ok domani alle 17 devi andare dal dentista");                // e ancora subito dopo (non marcata come eco)
        s.Eco("devi andare dal dentisti te lo ricordo");                    // capita un po' male
        Assert.Contains(s.Log, l => l.Contains("ignorato: "));
        Mai(s, "dentist", "segna");
        // delle righe dell'eco resta tutto il resto: si capisce ancora che cosa e' successo
        Assert.Contains(s.Log, l => l.Contains("ignorato: ") && l.Contains("devi andare dal …"));
    }

    [Fact]
    public void QuelloCheIlPapaDiceAVoce_RestaIntero_AncheSeUsaLeParoleScrittePrima()
    {
        using var s = Casa();
        s.Scrive("cerca bolletta");
        s.Dice("Ehi Ghiotto, cerca la bolletta del gas");
        Assert.Contains("UTENTE (voce): Ehi Ghiotto, cerca la bolletta del gas", s.Log);
        // la risposta di Ghiotto invece no: per un po' quella parola non la riscrive
        Assert.DoesNotContain(s.Log, l => l.StartsWith("GHIOTTO") && l.ToLowerInvariant().Contains("bolletta"));
    }

    [Fact]
    public void DopoDieciMinuti_LeParoleScritteTornanoNormali()
    {
        using var s = Casa();
        s.SegnaScritto("segna il dentista domani alle cinque", "di sera");   // (la frase, "di sera" e "sì": tutto scritto)
        s.Scrive("no");
        s.Adesso = s.Adesso.AddMinutes(4);
        s.Dice("Ehi Ghiotto, che impegni ho domani?");
        Assert.Contains("dentista", s.UltimaRisposta);
        Mai(s, "dentista");                                                 // dopo 4 minuti ancora no
        s.Dice("no", wake: false);
        s.Adesso = s.Adesso.Add(ParoleScritte.Durata);
        s.Dice("Ehi Ghiotto, che impegni ho domani?");
        Assert.Equal("GHIOTTO: " + s.UltimaRisposta, s.Log.Last(l => l.StartsWith("GHIOTTO")));   // adesso e' un impegno come gli altri
        Assert.Contains("dentista", s.Log.Last(l => l.StartsWith("GHIOTTO")));
    }

    // ------------------------------------------------------------ scritto a meta', senza Invio
    [Fact]
    public void ScrittoAMetaSenzaInvio_NemmenoQuelleParoleArrivanoNelRegistro()
    {
        // mentre si scrive l'app cerca gia' (i risultati dal vivo): quelle parole non sono mai state "mandate", ma nel registro
        // non ci devono finire lo stesso, da nessuna strada (il motore che si lamenta, un errore, Ghiotto che le ridice dopo)
        using var s = Casa();
        foreach (var finQui in new[] { "b", "bo", "bol", "boll", "bolle", "bollet", "bollett", "bolletta", "bolletta ", "bolletta e", "bolletta en", "bolletta ene", "bolletta enel" })
            s.Conv.InBarra(finQui);
        s.Conv.InBarra(""); s.Conv.InBarra(null);                           // barra svuotata: niente da ricordare, niente che si rompe
        Assert.Empty(s.Log);                                                // scrivere non scrive niente nel registro
        // le righe che l'app scrive per conto suo passano dalla conversazione
        Assert.Equal("cerca (errore): thread 'main' panicked: indice fuori posto in …", s.Conv.PerIlRegistro("cerca (errore): thread 'main' panicked: indice fuori posto in bolle"));
        Assert.Equal("cerca (errore): niente da fare per … …", s.Conv.PerIlRegistro("cerca (errore): niente da fare per bolletta enel"));
        Assert.Equal("ERRORE: System.ArgumentException: '…' non va bene", s.Conv.PerIlRegistro("ERRORE: System.ArgumentException: 'bollett' non va bene"));
        // e se poi Ghiotto quelle parole le dice (una ricerca a voce trova la bolletta), nella sua riga non ci sono
        s.Dice("Ehi Ghiotto, cerca la bolletta");
        Assert.Contains("Bolletta Enel", s.UltimaRisposta);
        Assert.Contains("UTENTE (voce): Ehi Ghiotto, cerca la bolletta", s.Log);   // quello che ha DETTO resta com'e'
        var riga = s.Log.Last(l => l.StartsWith("GHIOTTO"));
        Assert.DoesNotContain("olletta", riga);
        Assert.DoesNotContain("Enel", riga);
        Assert.Contains("…", riga);
        // dopo dieci minuti sono parole come le altre
        s.Dice("no", wake: false);
        s.Adesso = s.Adesso.Add(ParoleScritte.Durata).AddSeconds(1);
        s.Dice("Ehi Ghiotto, cerca la bolletta");
        Assert.Equal("GHIOTTO: " + s.UltimaRisposta, s.Log.Last(l => l.StartsWith("GHIOTTO")));
    }

    [Fact]
    public void QuelloCheSiDettaAVoce_NonEScritto_AncheSePassaDallaBarra()
    {
        // le parole dette compaiono nella barra mentre si parla: l'app in quel caso alla conversazione non dice niente ("")
        using var s = Casa();
        s.Conv.InBarra("");
        s.Dice("Ehi Ghiotto, cerca la bolletta");
        Assert.Equal("GHIOTTO: " + s.UltimaRisposta, s.Log.Last(l => l.StartsWith("GHIOTTO")));
        Assert.DoesNotContain(s.Log, l => l.Contains("…") || l.Contains(Registro.NonRegistrato));
    }

    // ------------------------------------------------------------ il tasto Calendario, e l'elenco che si vede
    [Fact]
    public void ColTastoCalendario_QuelloCheSiScriveEGliAppuntamentiTrovati_NelRegistroNonCiSono()
    {
        using var s = Casa();
        s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = new DateTime(2026, 12, 16, 17, 0, 0) });
        s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = new DateTime(2027, 1, 12, 9, 30, 0) });
        s.Arch.Salva(new Appuntamento { Titolo = "oculista", Inizio = new DateTime(2026, 12, 17, 9, 0, 0) });
        s.Cervello.FiltroCerca = "calendario";
        s.Scrive("dentista");
        Assert.Equal(2, s.Azioni[^1].Appuntamenti?.Count);
        Assert.StartsWith(Registro.RispostaAScritto + "2 appuntamenti trovati", s.Log.Last(l => l.StartsWith("GHIOTTO")));
        s.Scrive("oculista");
        Assert.Equal(1, s.Azioni[^1].Appuntamenti?.Count);
        Assert.StartsWith(Registro.RispostaAScritto + "1 appuntamento trovato", s.Log.Last(l => l.StartsWith("GHIOTTO")));
        s.Scrive("zanzibar");                                               // non c'e': la risposta lo ripeterebbe
        Assert.Equal(3, s.Log.Count(l => l == "UTENTE (scritto): " + Registro.NonRegistrato));
        Assert.All(s.Log.Where(l => l.StartsWith("GHIOTTO")), l => Assert.StartsWith(Registro.RispostaAScritto, l));
        Mai(s, "dentista", "oculista", "zanzibar");
    }

    [Fact]
    public void Genere_DiceQuantiAppuntamentiHaTrovato_SenzaUnaParolaDiQuelliTrovati()
    {
        var a = new Appuntamento { Titolo = "dentista", Inizio = new DateTime(2026, 12, 16, 17, 0, 0) };
        Assert.Equal("1 appuntamento trovato", Registro.Genere(new Risposta("Ho trovato un appuntamento: domani alle 17 dal dentista.") { Appuntamenti = new[] { a } }));
        Assert.Equal("2 appuntamenti trovati, con una domanda", Registro.Genere(new Risposta("Dal dentista: quale?") { Appuntamenti = new[] { a, a } }));
        Assert.Equal("una frase", Registro.Genere(new Risposta("Non ho trovato niente nel calendario.") { Appuntamenti = Array.Empty<Appuntamento>() }));
    }

    [Fact]
    public void SeLElencoESulloSchermo_LoDiceLaScenaVera_AncheAttraversoIlFiltroDelRegistro()
    {
        // la conversazione parla con la scena attraverso il filtro del registro: quello che la scena sa (l'elenco dei
        // risultati si vede ancora?) deve arrivare al cervello com'e', non con il valore di ripiego dell'interfaccia
        using var s = Casa();
        s.Scrive("cerca bolletta");
        s.Scrive("che ore sono");
        Assert.True(s.Cervello.ElencoSulloSchermo);
        s.ElencoFinoA = null;                                               // la finestra dei risultati si e' chiusa
        s.Scrive("che giorno è oggi");
        Assert.False(s.Cervello.ElencoSulloSchermo);
    }

    [Fact]
    public void IlFiltroDelRegistro_PassaAllaScenaVeraTuttoQuelloCheLaScenaSaFare()
    {
        // (una cosa nuova aggiunta alla scena con un valore di ripiego, se il filtro non la passa, vale sempre il ripiego: in silenzio)
        var filtro = typeof(Conversazione).GetNestedType("ScenaConRiserbo", BindingFlags.NonPublic);
        Assert.NotNull(filtro);
        var mappa = filtro!.GetInterfaceMap(typeof(IScena));
        var dimenticate = mappa.InterfaceMethods.Zip(mappa.TargetMethods).Where(c => c.Second.DeclaringType != filtro).Select(c => c.First.Name).ToList();
        Assert.True(dimenticate.Count == 0, "il filtro del registro non passa alla scena vera: " + string.Join(", ", dimenticate));
    }

    // ------------------------------------------------------------ mentre il cervello lavora
    [Fact]
    public void MentreLavoraAUnaFraseScritta_QuelloCheScrivonoGliAltriPezziESenzaParole_PerUnaFraseDettaNo()
    {
        using var s = Casa();
        var pc = new ComputerCheGuarda(); s.Cervello.Computer = pc;
        s.Scrive("cerca bolletta");
        s.Dice("Ehi Ghiotto, cerca le foto di natale");
        s.Scrive("cerca referto");
        Assert.Equal(new[] { true, false, true }, pc.Viste.Select(v => v.scritta).ToArray());
        Assert.Equal("[posta] Posta: [testo non registrato]", pc.Viste[0].riga);
        Assert.Contains("natale", pc.Viste[1].riga);
        Assert.Equal("[posta] Posta: [testo non registrato]", pc.Viste[2].riga);
        Assert.False(Registro.InFraseScritta);                              // finito il lavoro, finito il riserbo
        Assert.Equal("una riga qualunque", Registro.Riga("una riga qualunque"));
    }

    [Fact]
    public void ErroreDelCervello_SuUnaFraseScritta_NelRegistroSenzaIlMessaggio_SuUnaDettaComePrima()
    {
        using var s = Casa();
        s.Cervello.Computer = new ComputerCheSiRompe();
        s.Scrive("cerca bolletta");
        var scritta = s.Log.Single(l => l.StartsWith("cervello: "));
        Assert.Contains("InvalidOperationException", scritta);
        Assert.Contains("ComputerCheSiRompe.Cerca", scritta);               // si vede ancora dove si e' rotto
        Mai(s, "bolletta", "riesco", "disco");
        Assert.Equal("Scusa, non ho capito. Me lo ripeti?", s.UltimaRisposta);
        Assert.Equal("GHIOTTO: [risposta a una frase scritta: non ha capito, con una domanda]", s.Log.Last(l => l.StartsWith("GHIOTTO")));

        using var v = Casa();
        v.Cervello.Computer = new ComputerCheSiRompe();
        v.Dice("Ehi Ghiotto, cerca la bolletta");
        Assert.Contains(v.Log, l => l.StartsWith("cervello: System.InvalidOperationException: non riesco a cercare '") && l.Contains("bolletta"));
    }

    // ------------------------------------------------------------ tante frasi, tante strade: la parola scritta non compare mai
    public static IEnumerable<object[]> FrasiConUnaParolaRara() => new[]
    {
        new object[] { "cerca zanzibarro", "zanzibarr" },
        new object[] { "cerca la bolletta zanzibarro", "zanzibarr" },
        new object[] { "cerca le mail di quagliarulo", "quagliarul" },
        new object[] { "cerca la mail quagliarulo", "quagliarul" },
        new object[] { "segna la visita da ermenegildo domani alle nove", "ermenegild" },
        new object[] { "segna ermenegildo", "ermenegild" },
        new object[] { "ricordami di chiamare ermenegildo", "ermenegild" },
        new object[] { "ricordami il vaccino trivalente venerdì alle 8", "trivalent" },
        new object[] { "annota che il codice del cancello è pirimpello", "pirimpell" },
        new object[] { "quando ho venduto la zanzibarro?", "zanzibarr" },
        new object[] { "apri zanzibarro", "zanzibarr" },
        new object[] { "zanzibarro", "zanzibarr" },
        new object[] { "dove ho messo il pdf della zanzibarro", "zanzibarr" },
        new object[] { "cancella l'appuntamento con ermenegildo", "ermenegild" },
        new object[] { "sposta ermenegildo a giovedì", "ermenegild" },
        new object[] { "che impegni ho con ermenegildo", "ermenegild" },
        new object[] { "Zanzibarro!!! ZANZIBARRO...", "zanzibarr" },
        new object[] { "pirimpèllo", "pirimpell" },
    };

    [Theory]
    [MemberData(nameof(FrasiConUnaParolaRara))]
    public void ParolaScritta_NonCompareMai_QualunqueCosaSuccedaDopo(string frase, string rara)
    {
        using var s = Casa();
        s.MentreParla(detto => detto);                                      // il microfono risente la risposta mentre la dice
        s.Scrive(frase);
        s.Eco(s.UltimaRisposta);                                            // e subito dopo
        s.Dice("sì", wake: false);                                          // una risposta a voce alla sua domanda
        s.Dice("Ehi Ghiotto, ripeti");
        s.Eco(s.UltimaRisposta);
        s.Conv.FiltroCambiato("file").Wait();                               // un tasto filtro
        s.Conv.FiltroCambiato("email").Wait();
        s.Conv.FiltroCambiato("").Wait();
        s.Dice("domani alle dieci", wake: false);
        s.MentreParla(detto => "allora " + detto.ToLowerInvariant());
        s.Dice("Ehi Ghiotto, che impegni ho domani?");
        s.Dice("Ehi Ghiotto, dimmi tutti gli impegni della settimana");
        s.Passano(3);
        s.Conv.Saluta().Wait();
        s.Dice("no", wake: false);
        Mai(s, rara);
        // e anche le righe che l'app scrive per conto suo (posta, motore) passando dalla conversazione
        Assert.DoesNotContain(rara, Testo.SenzaAccenti(s.Conv.PerIlRegistro("[posta] Posta: '" + frase + "' corretto in '" + frase + "'").ToLowerInvariant()));
        Assert.DoesNotContain(rara, Testo.SenzaAccenti(s.Conv.PerIlRegistro("cerca (errore): thread 'main' panicked: " + frase).ToLowerInvariant()));
    }

    // ------------------------------------------------------------ i pezzi
    [Fact]
    public void LaScenaConIlFiltroPassaAllaScenaVeraTuttoQuelloCheEsiste()
    {
        // se un domani la scena impara una cosa nuova, anche il filtro davanti deve passarla (se no si perderebbe in silenzio)
        var filtro = typeof(Conversazione).GetNestedType("ScenaConRiserbo", BindingFlags.NonPublic)!;
        var mappa = filtro.GetInterfaceMap(typeof(IScena));
        Assert.NotEmpty(mappa.InterfaceMethods);
        for (int i = 0; i < mappa.InterfaceMethods.Length; i++)
            Assert.True(mappa.TargetMethods[i].DeclaringType == filtro, $"IScena.{mappa.InterfaceMethods[i].Name} non passa dalla scena con il filtro");
    }

    [Fact]
    public void RigaDiUnAltroPezzo_MentreSiLavoraAUnaFraseScritta_RestaSoloChiLaScrive()
    {
        Assert.Equal("[posta] Posta: 'bolleta' corretto in 'bolletta'", Registro.Riga("[posta] Posta: 'bolleta' corretto in 'bolletta'"));
        Assert.Equal("", Registro.Riga(null));
        using (Registro.FraseScritta())
        {
            Assert.True(Registro.InFraseScritta);
            Assert.Equal("[posta] Posta: [testo non registrato]", Registro.Riga("[posta] Posta: 'bolleta' corretto in 'bolletta'"));
            Assert.Equal("[posta] Posta: [testo non registrato]", Registro.Riga("[posta] Posta: ricerca non valida 'bolletta enel*': fts5: syntax error near \"enel\""));
            Assert.Equal("cerca: [testo non registrato]", Registro.Riga("cerca: nessuna risposta per \"bolletta enel\""));
            Assert.Equal("[voce ascolta] [testo non registrato]", Registro.Riga("[voce ascolta] bolletta enel"));
            Assert.Equal("[testo non registrato]", Registro.Riga("bolletta enel"));
            Assert.Equal("[testo non registrato]", Registro.Riga("'bolletta': enel"));            // una "etichetta" con le virgolette non e' un'etichetta
            Assert.Equal("[testo non registrato]", Registro.Riga("una frase lunghissima scritta nella barra che per caso ha i due punti: in fondo"));
            using (Registro.FraseScritta()) Assert.True(Registro.InFraseScritta);
            Assert.True(Registro.InFraseScritta);                           // (uno dentro l'altro)
            // vale solo per il filo che sta lavorando alla frase: gli altri scrivono come sempre
            string? altrove = null; bool dentro = true;
            var t = new Thread(() => { dentro = Registro.InFraseScritta; altrove = Registro.Riga("cerca: indice completo, 120 voci"); });
            t.Start(); t.Join();
            Assert.False(dentro);
            Assert.Equal("cerca: indice completo, 120 voci", altrove);
        }
        Assert.False(Registro.InFraseScritta);
        Assert.Equal("cerca: nessuna risposta", Registro.Riga("cerca: nessuna risposta"));
    }

    [Fact]
    public void Genere_DiceCheTipoDiRispostaE_SenzaUnaParolaDiQuelloCheDice()
    {
        static FileTrovato F(string nome) => new("file", nome, @"C:\x\" + nome, @"C:\x", null, @"C:\x\" + nome);
        static MailTrovata M(string oggetto) => new(new DateTime(2026, 12, 1), "Mario", oggetto, Array.Empty<string>(), null);
        Assert.Equal("una frase", Registro.Genere(new("Sono le 10.")));
        Assert.Equal("senza parole", Registro.Genere(new("  ")));
        Assert.Equal("con una domanda", Registro.Genere(new("Quando devi andare dal dentista?")));
        Assert.Equal("non ha capito, con una domanda", Registro.Genere(new("Scusa, non ho capito. Me lo ripeti?", Scena.Confuso)));
        Assert.Equal("1 cosa trovata nel computer", Registro.Genere(new("Ecco.", File: new[] { F("segreto.pdf") })));
        Assert.Equal("2 cose trovate nel computer, con una domanda", Registro.Genere(new("Vuoi che apra segreto?", File: new[] { F("segreto.pdf"), F("b.pdf") })));
        Assert.Equal("1 mail trovata", Registro.Genere(new("Ecco.", Mail: new[] { M("segreto") })));
        Assert.Equal("3 mail trovate", Registro.Genere(new("Ecco.", Mail: new[] { M("a"), M("b"), M("c") })));
        Assert.Equal("calendario", Registro.Genere(new("Domani hai il segreto.", Calendario: new DateOnly(2026, 12, 16))));
        Assert.Equal("calendario cambiato, con una domanda", Registro.Genere(new("Segnato segreto. Ti serve altro?", Calendario: new DateOnly(2026, 12, 16), CalendarioModificato: true)));
        Assert.Equal("azione Apri", Registro.Genere(new("Apro segreto.", Azione: Azione.Apri, Dato: @"C:\x\segreto.pdf")));
        foreach (var r in new[]
        {
            new Risposta("Apro segreto?", Scena.Confuso, Azione.ApriFile, @"C:\x\segreto.pdf", new DateOnly(2026, 12, 16), 7, true,
                         new[] { M("segreto") }, "segreto", new[] { F("segreto.pdf") }, "segreto"),
        })
        {
            Assert.DoesNotContain("segreto", Registro.Genere(r));
            Assert.DoesNotContain("segreto", Registro.Ghiotto(r, aUnaFraseScritta: true));
            Assert.StartsWith(Registro.RispostaAScritto, Registro.Ghiotto(r, aUnaFraseScritta: true));
            Assert.Equal("GHIOTTO: Apro segreto?", Registro.Ghiotto(r, aUnaFraseScritta: false));
        }
        Assert.Equal("UTENTE (scritto): [testo non registrato]", Registro.Utente("segreto", scritto: true));
        Assert.Equal("UTENTE (voce): segreto", Registro.Utente("segreto", scritto: false));
    }

    [Fact]
    public void Errore_DiceIlTipoEDove_MaiIlMessaggio()
    {
        Exception presa;
        try { new ComputerCheSiRompe().Cerca("la mia frase segreta"); throw new Exception("non arriva qui"); }
        catch (Exception e) { presa = new ApplicationException("involucro con la frase segreta", e); }
        var riga = Registro.Errore(presa);
        Assert.StartsWith("ApplicationException", riga);
        Assert.Contains(" <- InvalidOperationException", riga);
        Assert.Contains("0x", riga);
        Assert.DoesNotContain("segreta", riga);
        Assert.DoesNotContain("frase", riga);
        Assert.DoesNotContain("\n", riga);
        Assert.Equal("(nessun errore)", Registro.Errore(null));
        // un errore mai lanciato (senza punto del programma) e una catena lunghissima: niente sorprese
        Assert.Equal("FormatException 0x80131537", Registro.Errore(new FormatException("la frase segreta")));
        Exception catena = new Exception("0 segreta");
        for (int i = 1; i < 30; i++) catena = new Exception(i + " segreta", catena);
        Assert.DoesNotContain("segreta", Registro.Errore(catena));
        Assert.True(Registro.Errore(catena).Length < 200);
    }

    [Theory]
    [InlineData("thread 'main' panicked at src/cerca.rs:120:9: indice fuori posto in \"bolletta enel\"", "bolletta", "enel")]
    [InlineData("errore: non capisco `bolletta enel` (riga 3)", "bolletta", "enel")]
    [InlineData("errore: frase «bolletta enel» non valida", "bolletta", "enel")]
    [InlineData("errore: frase “bolletta enel” non valida", "bolletta", "enel")]
    [InlineData("errore: parola 'bolletta' e parola 'enel'", "bolletta", "enel")]
    [InlineData("errore: \"bolletta \\\"enel\\\" marzo\" troppo lunga", "bolletta", "enel", "marzo")]
    [InlineData("errore: virgoletta mai chiusa \"bolletta enel marzo", "bolletta", "enel", "marzo")]
    [InlineData("errore: apice mai chiuso dopo 'ok' e poi 'bolletta enel", "bolletta", "enel")]
    public void SenzaCitazioni_ToglieQuelloCheStaTraVirgolette_ELasciaIlResto(string riga, params string[] parole)
    {
        var pulita = Registro.SenzaCitazioni(riga);
        foreach (var p in parole) Assert.DoesNotContain(p, pulita);
        Assert.StartsWith(riga[..6], pulita);                               // l'inizio (chi parla, che errore) resta
        Assert.Contains("…", pulita);
    }

    [Fact]
    public void SenzaCitazioni_UnaRigaSenzaVirgoletteRestaComE()
    {
        Assert.Equal("cerca: indice completo, 120 voci in 3.2 s", Registro.SenzaCitazioni("cerca: indice completo, 120 voci in 3.2 s"));
        Assert.Equal("", Registro.SenzaCitazioni(null));
        Assert.Equal("", Registro.SenzaCitazioni(""));
    }
}

public class ParoleScritteNelRegistroTests
{
    static readonly DateTime Ora = new(2026, 12, 15, 10, 0, 0);

    [Fact]
    public void SenzaNienteDiScritto_OgniRigaRestaComE()
    {
        var p = new ParoleScritte();
        Assert.False(p.Qualcuna(Ora));
        foreach (var riga in new[] { "GHIOTTO: Domani hai il dentista.", "mentre parlava, ignorato: domani hai il dentista", "", "senza due punti" })
            Assert.Equal(riga, p.Riga(riga, Ora));
        Assert.Equal("", p.Riga(null, Ora));
        p.Scritto(null, Ora); p.Scritto("   ", Ora); p.Scritto("di a da in con", Ora);     // niente che conti
        Assert.False(p.Qualcuna(Ora));
        Assert.Equal("GHIOTTO: Vado di la' con te.", p.Riga("GHIOTTO: Vado di la' con te.", Ora));
    }

    [Fact]
    public void LeParoleScritte_SparisconoDaQuelloCheVieneDopoLEtichetta_ESoloDaLi()
    {
        var p = new ParoleScritte();
        p.Scritto("Segna il DENTISTA, domani alle 5!", Ora);
        Assert.True(p.Qualcuna(Ora));
        Assert.Equal("GHIOTTO: Ok! … alle 17 devi andare dal …. Ti serve altro?", p.Riga("GHIOTTO: Ok! Domani alle 17 devi andare dal dentista. Ti serve altro?", Ora));
        Assert.Equal("e' un pezzo della sua frase, ignorato: devi andare dal …", p.Riga("e' un pezzo della sua frase, ignorato: devi andare dal dentista", Ora));
        // il numero scritto ("5") sparisce, quello detto da lui ("17") no; "alle" e "il" sono parole di tutti
        Assert.Equal("GHIOTTO: Sono le … e 17, alle … in punto.", p.Riga("GHIOTTO: Sono le 5 e 17, alle 5 in punto.", Ora));
        // l'etichetta non si tocca, nemmeno se ha dentro una parola scritta
        Assert.Equal("domani: …", p.Riga("domani: domani", Ora));
        // senza etichetta la riga si guarda TUTTA: dal filtro passano tutte le righe dell'app, e se una riportasse quello che
        // e' stato battuto senza i "due punti" davanti non deve passare lo stesso
        Assert.Equal("… …", p.Riga("dentista domani", Ora));
        Assert.Equal("interrotto mentre parlava", p.Riga("interrotto mentre parlava", Ora));    // (le righe fisse restano com'erano)
    }

    [Fact]
    public void LaFraseDettaAVoce_ELeRigheNeutre_NonSiToccano()
    {
        var p = new ParoleScritte();
        p.Scritto("testo registrato risposta frase scritta dentista", Ora);
        Assert.Equal("UTENTE (voce): sposta il dentista", p.Riga("UTENTE (voce): sposta il dentista", Ora));
        Assert.Equal("UTENTE (scritto): [testo non registrato]", p.Riga("UTENTE (scritto): [testo non registrato]", Ora));
        Assert.Equal("GHIOTTO: [risposta a una frase scritta: 2 cose trovate nel computer]", p.Riga("GHIOTTO: [risposta a una frase scritta: 2 cose trovate nel computer]", Ora));
        // (il segno "[testo non registrato]" resta intero anche se quelle parole sono state scritte; "resto" invece somiglia
        //  troppo a "testo", che e' stato scritto: nel dubbio non si scrive)
        Assert.Equal("senza 'Ghiotto' e non capito: … zitto ([testo non registrato])", p.Riga("senza 'Ghiotto' e non capito: resto zitto ([testo non registrato])", Ora));
        Assert.Equal("senza 'Ghiotto' e non capito: sto zitto ([testo non registrato])", p.Riga("senza 'Ghiotto' e non capito: sto zitto ([testo non registrato])", Ora));
        Assert.Equal("[posta] Posta: [testo non registrato] e poi …", p.Riga("[posta] Posta: [testo non registrato] e poi dentista", Ora));
        // una riga senza etichetta (senza "due punti") si guarda tutta: nemmeno li' passa una parola scritta
        Assert.Equal("non trovo il … di ieri", p.Riga("non trovo il dentista di ieri", Ora));
        Assert.Equal("motore voce parla avviato (pid 1234)", p.Riga("motore voce parla avviato (pid 1234)", Ora));
    }

    [Theory]
    [InlineData("bolleta", "bolletta")]          // corretta dalla posta
    [InlineData("dentista", "dentisti")]         // capita male dal microfono
    [InlineData("dentista", "Dentista")]
    [InlineData("tiramisù", "tiramisu")]
    [InlineData("tiramisu", "TIRAMISÙ")]
    [InlineData("cardiologo", "cardiologa")]
    [InlineData("ermenegildo", "ermenegilda")]
    [InlineData("ermenegildo", "ermengildo")]
    [InlineData("a4", "A4")]
    [InlineData("dentista", "dentiera")]         // due lettere diverse su otto: nel dubbio non si scrive
    public void QuasiUguale_ESempreLaParolaScritta(string scritta, string nelRegistro)
    {
        var p = new ParoleScritte();
        p.Scritto("cerca " + scritta, Ora);
        Assert.Equal("GHIOTTO: ecco … qui", p.Riga("GHIOTTO: ecco " + nelRegistro + " qui", Ora));
    }

    [Theory]
    [InlineData("casa", "cosa")]                 // corte: solo uguali
    [InlineData("dentista", "dentifricio")]
    [InlineData("dentista", "dente")]
    [InlineData("bolletta", "bollettino")]
    [InlineData("gas", "gasolio")]
    public void UnaParolaDiversa_Resta(string scritta, string nelRegistro)
    {
        var p = new ParoleScritte();
        p.Scritto("cerca " + scritta, Ora);
        Assert.Equal("GHIOTTO: ecco " + nelRegistro + " qui", p.Riga("GHIOTTO: ecco " + nelRegistro + " qui", Ora));
    }

    // una funzione che si chiama come una parola che il papa' scrive spesso
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void Cerca(string testo) => throw new InvalidOperationException("non riesco a cercare '" + testo + "'");
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void Apri(string cosa) => throw new FileNotFoundException("non trovo " + cosa, cosa);

    [Fact]
    public void LaDescrizioneDiUnErrore_RestaIntera_AncheSeUnaFunzioneSiChiamaComeUnaParolaScritta()
    {
        // "cerca", "apri", "segna" sono parole che si scrivono nella barra E nomi di funzioni del programma: nella descrizione
        // di un errore (fatta solo di nomi del programma, mai del messaggio) devono restare, o non si capisce dove si e' rotto
        var p = new ParoleScritte();
        p.Scritto("cerca la bolletta e poi apri il referto", Ora);
        foreach (var rompi in new Action[] { () => Cerca("bolletta"), () => Apri("referto.pdf") })
        {
            Exception presa;
            try { rompi(); throw new Exception("non arriva qui"); } catch (Exception e) { presa = e; }
            var descritto = Registro.Errore(presa);
            Assert.Matches(@"\.(Cerca|Apri)\b", descritto);
            Assert.DoesNotContain("bolletta", descritto);
            Assert.DoesNotContain("referto", descritto);
            foreach (var riga in new[] { "cervello: " + descritto, "anteprima: gancio: " + descritto, "mentre scrive: " + descritto + " (e basta)" })
                Assert.Equal(riga, p.Riga(riga, Ora));
            // fuori dalla descrizione la stessa parola resta una parola scritta
            Assert.Equal("cervello: " + descritto + " mentre … la …", p.Riga("cervello: " + descritto + " mentre cerca la bolletta", Ora));
        }
        Assert.Equal("GHIOTTO: … qui, … li'", p.Riga("GHIOTTO: Cerca qui, apri li'", Ora));
        // il messaggio intero di un errore (come lo scrive chi non usa Registro.Errore) invece perde le parole scritte
        Assert.Equal("ERRORE: System.InvalidOperationException: non riesco a … '…'", p.Riga("ERRORE: System.InvalidOperationException: non riesco a cerca 'bolletta'", Ora));
    }

    [Fact]
    public void DuranoDieciMinuti_DallUltimaVoltaCheSonoStateScritte()
    {
        var p = new ParoleScritte();
        p.Scritto("dentista", Ora);
        p.Scritto("bolletta", Ora.AddMinutes(6));
        Assert.Equal("GHIOTTO: … e …", p.Riga("GHIOTTO: dentista e bolletta", Ora.AddMinutes(9)));
        Assert.Equal("GHIOTTO: dentista e …", p.Riga("GHIOTTO: dentista e bolletta", Ora.AddMinutes(10)));
        p.Scritto("dentista", Ora.AddMinutes(12));                                           // riscritta: riparte
        Assert.Equal("GHIOTTO: … e …", p.Riga("GHIOTTO: dentista e bolletta", Ora.AddMinutes(15)));
        Assert.Equal("GHIOTTO: … e bolletta", p.Riga("GHIOTTO: dentista e bolletta", Ora.AddMinutes(16)));
        Assert.Equal("GHIOTTO: dentista e bolletta", p.Riga("GHIOTTO: dentista e bolletta", Ora.AddMinutes(22)));
        Assert.False(p.Qualcuna(Ora.AddMinutes(22)));
    }

    [Fact]
    public void DaTantiFiliInsieme_NonSiRompe()
    {
        // nell'app il registro lo scrivono tanti fili (voce, motore, posta) mentre la finestra aggiunge le parole scritte
        // (Prima il controllo partiva "dal cinquantesimo giro" di chi legge, contando che per allora qualcuno avesse gia' scritto:
        // con la macchina carica chi legge puo' fare cinquanta giri prima che chi scrive ne faccia uno, e la prova falliva a caso.
        // Adesso il controllo e' esatto: da quando una frase E' stata scritta - saputo prima di leggere - "dentista" non compare piu'.)
        var p = new ParoleScritte();
        var errori = new System.Collections.Concurrent.ConcurrentQueue<Exception>();
        int scritta = 0;
        var fili = Enumerable.Range(0, 8).Select(n => new Thread(() =>
        {
            try
            {
                for (int i = 0; i < 400; i++)
                {
                    if (n % 2 == 0) { p.Scritto($"parola{n}x{i % 20} dentista", Ora.AddSeconds(i)); Volatile.Write(ref scritta, 1); }
                    else
                    {
                        bool gia = Volatile.Read(ref scritta) == 1;
                        var r = p.Riga("GHIOTTO: il dentista e parola0x3", Ora.AddSeconds(i + 1));
                        if (gia) Assert.DoesNotContain("dentista", r);
                    }
                }
            }
            catch (Exception e) { errori.Enqueue(e); }
        })).ToList();
        fili.ForEach(t => t.Start());
        fili.ForEach(t => Assert.True(t.Join(TimeSpan.FromSeconds(60))));
        Assert.Empty(errori);
        // e alla fine, a bocce ferme, di sicuro (anche se per caso chi leggeva avesse finito prima di chi scriveva)
        Assert.DoesNotContain("dentista", p.Riga("GHIOTTO: il dentista e parola0x3", Ora.AddSeconds(401)));
    }
}
