using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

public class CervelloTests : IDisposable
{
    static readonly DateTime Ora = new(2026, 12, 15, 10, 0, 0); // martedi'
    readonly string dir = Path.Combine(Path.GetTempPath(), "ghiotto_test_" + Guid.NewGuid().ToString("N"));
    readonly Archivio arch; readonly Impostazioni imp; readonly Cervello c;
    DateTime adesso = Ora;
    readonly FintaPosta posta = new();

    public CervelloTests()
    {
        arch = new Archivio(Path.Combine(dir, "dati.db"));
        imp = Impostazioni.Carica(Path.Combine(dir, "impostazioni.json"));
        c = new Cervello(arch, imp, posta, () => adesso);
    }
    public void Dispose() { arch.Dispose(); try { Directory.Delete(dir, true); } catch { } }

    sealed class FintaPosta : ICercaMail
    {
        public readonly List<(string d, DateTime? da, DateTime? a)> Chiamate = new();
        static readonly MailTrovata[] PayPal =
        {
            new(new DateTime(2026, 12, 3, 9, 0, 0), "PayPal", "Hai inviato un pagamento", Array.Empty<string>(), null, SalvaMail: () => "pagamento.eml"),
            new(new DateTime(2026, 11, 15, 9, 0, 0), "PayPal", "Ricevuta Enel", new[] { "ricevuta.pdf" }, null, () => "ricevuta.pdf", () => "enel.eml"),
            new(new DateTime(2026, 10, 20, 9, 0, 0), "PayPal", "Estratto conto", Array.Empty<string>(), null),
        };
        public IReadOnlyList<MailTrovata> Cerca(string d, int max = 5, DateTime? da = null, DateTime? a = null)
        {
            Chiamate.Add((d, da, a));
            var n = Testo.Normalizza(d);
            if (n.Contains("referto"))
                return new[] { new MailTrovata(new DateTime(2026, 12, 14, 9, 0, 0), "Laboratorio Analisi", "Referto esami", new[] { "referto.pdf" }, @"D:\Ghiotto\allegati\referto.pdf") };
            if (n.Contains("paypal")) return PayPal.Where(m => (da == null || m.Data >= da) && (a == null || m.Data < a)).ToArray();
            if (n.Contains("ebay")) return new[] { new MailTrovata(new DateTime(2026, 12, 13, 9, 0, 0), "eBay", "Ordine spedito", Array.Empty<string>(), null) };
            if (n == "ospedale") return new[] { Ospedale[0] };
            return Array.Empty<MailTrovata>();
        }
        static readonly MailTrovata[] Ospedale =
        {
            new(new DateTime(2026, 12, 1, 9, 0, 0), "Ospedale San Paolo", "Prenotazione visita", Array.Empty<string>(), null),
            new(new DateTime(2026, 11, 1, 9, 0, 0), "CUP Regione", "Promemoria (ospedale nel testo)", Array.Empty<string>(), null),
        };
        public bool Ovunque;
        public IReadOnlyList<MailTrovata> CercaOvunque(string d, int max = 40, DateTime? da = null, DateTime? a = null)
        {
            Chiamate.Add((d, da, a)); Ovunque = true;
            return Testo.Normalizza(d) == "ospedale" ? (Ospedale.Length > 0 && !SoloUna ? Ospedale : new[] { Ospedale[0] }) : Cerca(d, max, da, a);
        }
        public bool SoloUna;
    }

    [Theory]
    [InlineData("ehi ghiotto, chi ore sono", Tipo.ChiedeOra)]
    [InlineData("ehi ghiotto, ore sono", Tipo.ChiedeOra)]
    [InlineData("ehi ghiotto, di miglioresona", Tipo.ChiedeOra)]
    [InlineData("ehi ghiotto, che impegniò domani", Tipo.ImpegniDelGiorno)]
    [InlineData("ehi ghiotto, impegno domani", Tipo.ImpegniDelGiorno)]
    [InlineData("ehi ghiotto, va a dormire", Tipo.Dormi)]
    [InlineData("ok no", Tipo.Rifiuto)]
    [InlineData("tra due richiama Luigi", Tipo.NuovoAppuntamento)]
    [InlineData("cerkej mi l'ospedale", Tipo.CercaMail)]
    public void RegistrazioniVere(string frase, Tipo atteso)
    {
        Assert.Equal(atteso, Interprete.Capisci(frase, new DateTime(2026, 12, 14, 9, 0, 0)).Tipo);
    }

    [Theory]
    [InlineData("cerca mille ospedale")]
    [InlineData("cerca le mille di paypal")]
    [InlineData("mostrami le mille di ebay")]
    [InlineData("ehi ghiotto, cerca nelle mille ospedale")]
    [InlineData("mille ospedale")]
    public void Mail_CapitaComeMille(string frase)
    {
        Assert.Equal(Tipo.CercaMail, Interprete.Capisci(frase, new DateTime(2026, 12, 14, 9, 0, 0)).Tipo);
    }

    [Theory]
    [InlineData("ho speso mille euro")]
    [InlineData("grazie mille")]
    public void Mille_VeroNonEMail(string frase)
    {
        Assert.NotEqual(Tipo.CercaMail, Interprete.Capisci(frase, new DateTime(2026, 12, 14, 9, 0, 0)).Tipo);
    }

    [Theory]
    [InlineData("ma non ce ne sono altre?")]
    [InlineData("ce ne sono altre?")]
    [InlineData("non ce ne sono altre")]
    [InlineData("e le altre?")]
    [InlineData("solo questa?")]
    [InlineData("ne hai altre?")]
    public void Mail_CeNeSonoAltre_CercaAncheNelTesto(string domanda)
    {
        var posta = new FintaPosta();
        var cv = new Cervello(arch, imp, posta, () => new DateTime(2026, 12, 14, 9, 0, 0));
        var r = cv.Ascolta("cerca email ospedale");
        Assert.Single(r.Mail!);
        r = cv.Ascolta(domanda);
        Assert.True(posta.Ovunque);
        Assert.Equal("ospedale", posta.Chiamate[^1].d);
        Assert.Equal(2, r.Mail!.Count);
        Assert.Contains("ospedale", r.Testo);
    }

    [Fact]
    public void Mail_NonCeNeSonoAltre_LoDice()
    {
        var posta = new FintaPosta { SoloUna = true };
        var cv = new Cervello(arch, imp, posta, () => new DateTime(2026, 12, 14, 9, 0, 0));
        cv.Ascolta("cerca email ospedale");
        var r = cv.Ascolta("ma non ce ne sono altre?");
        Assert.StartsWith("No, con la parola ospedale c'è solo quella.", r.Testo);
    }

    [Theory]
    [InlineData("ma non contengono la parola ospedale")]
    [InlineData("non c'entrano niente con l'ospedale")]
    [InlineData("ma queste non contengono ospedale")]
    public void Mail_NonContengonoLaParola_RifaLaRicerca(string frase)
    {
        var posta = new FintaPosta();
        var cv = new Cervello(arch, imp, posta, () => new DateTime(2026, 12, 14, 9, 0, 0));
        cv.Ascolta("cerca email ospedale");
        var r = cv.Ascolta(frase);
        Assert.StartsWith("Hai ragione, scusa.", r.Testo);
        Assert.Equal("ospedale", posta.Chiamate[^1].d);
        Assert.NotNull(r.Mail);
    }

    [Fact]
    public void SenzaNome_NonCapito_RestaZitto()
    {
        c.Ascolta("che ore sono?");
        Assert.Null(c.Ascolta("are you a took your zone", true));
        Assert.Equal(Azione.Dormi, c.Ascolta("va bene grazie").Azione);   // la domanda "ti serve altro?" e' ancora aperta
    }

    [Fact]
    public void NuovoAppuntamento_Salva_E_Risponde()
    {
        var r = c.Ascolta("ghiotto, giovedì alle 10 e mezza ho la visita oculistica");
        // prima lo ripete e chiede conferma: finché non sente "sì" non segna niente
        Assert.Equal("Giovedì 17 dicembre alle 10 e mezza hai la visita oculistica: giusto?", r.Testo);
        Assert.False(r.CalendarioModificato);
        Assert.Empty(arch.Tutti());
        r = c.Ascolta("sì");
        Assert.Equal("Ok! Giovedì 17 dicembre alle 10 e mezza hai la visita oculistica. Te lo ricordo mezz'ora prima! Ti serve altro?", r.Testo);
        Assert.True(r.CalendarioModificato);
        Assert.Equal(new DateOnly(2026, 12, 17), r.Calendario);
        var a = Assert.Single(arch.Tutti());
        Assert.Equal(new DateTime(2026, 12, 17, 10, 30, 0), a.Inizio);
    }

    [Fact]
    public void AppuntamentoSenzaOra_ChiedeOra()
    {
        var r = c.Ascolta("venerdì ho il dentista");
        Assert.StartsWith("A che ora", r.Testo);
        Assert.Empty(arch.Tutti());
        r = c.Ascolta("alle 4");
        // "alle 4" senza dire se di mattina o di sera: lo chiede, poi ripete tutto e aspetta il sì
        Assert.Equal("Di mattina o di sera?", r.Testo);
        r = c.Ascolta("di pomeriggio");
        Assert.Equal("Venerdì 18 dicembre alle 16 devi andare dal dentista: giusto?", r.Testo);
        Assert.Empty(arch.Tutti());
        r = c.Ascolta("sì");
        Assert.Contains("venerdì 18 dicembre alle 16", r.Testo, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(new DateTime(2026, 12, 18, 16, 0, 0), Assert.Single(arch.Tutti()).Inizio);
    }

    [Fact]
    public void Impegni_E_WhatsApp()
    {
        imp.WhatsAppAttivo = true; imp.WhatsAppNumero = "+391234567890";
        c.Segna("oggi alle 4 ho le analisi del sangue");
        c.Segna("oggi alle 6 devo chiamare Mario");
        var r = c.Ascolta("che impegni ho oggi?");
        Assert.StartsWith("Oggi hai 2 impegni: alle 16 le analisi del sangue e alle 18 ", r.Testo);
        Assert.EndsWith("Vuoi che te li mandi su WhatsApp?", r.Testo);
        r = c.Ascolta("sì grazie");
        Assert.Equal(Azione.WhatsApp, r.Azione);
        Assert.Contains("16:00  Analisi del sangue", r.Dato);
    }

    [Fact]
    public void NessunImpegno()
    {
        var r = c.Ascolta("cosa devo fare domani?");
        Assert.Equal("Domani non hai impegni. Ti serve altro?", r.Testo);
    }

    [Fact]
    public void NonCapito_ScenaConfusa()
    {
        var r = c.Ascolta("blablabla patate");
        Assert.Equal("Scusa, non ho capito. Me lo ripeti?", r.Testo);
        Assert.Equal(Scena.Confuso, r.Scena);
    }

    [Fact]
    public void Memoria_AutoVenduta()
    {
        adesso = new DateTime(2026, 3, 10, 11, 0, 0);
        var r = c.Ascolta("ghiotto ricordati che oggi ho venduto la macchina");
        Assert.StartsWith("Fatto, me lo segno", r.Testo);
        adesso = Ora;
        r = c.Ascolta("quando ho venduto l'auto?");
        Assert.StartsWith("Era martedì 10 marzo 2026", r.Testo);
        Assert.Contains("venduto la macchina", r.Testo);
    }

    [Fact]
    public void Memoria_Appuntamenti_Passati()
    {
        arch.Salva(new Appuntamento { Titolo = "visita dal cardiologo", Inizio = new DateTime(2026, 6, 3, 9, 0, 0) });
        var r = c.Ascolta("quando sono andato dal cardiologo?");
        Assert.StartsWith("Era mercoledì 3 giugno 2026", r.Testo);
    }

    [Theory]
    [InlineData("cancellali")]
    [InlineData("Cellali.")]
    [InlineData("cellali tutti")]
    [InlineData("eliminali")]
    [InlineData("Ehi Ghiotto, cancellali")]
    [InlineData("ok cancellali")]
    [InlineData("toglili")]
    public void Cancellali_DopoLElenco(string frase)
    {
        arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = new DateTime(2026, 12, 16, 12, 0, 0) });
        arch.Salva(new Appuntamento { Titolo = "bollo auto", Inizio = new DateTime(2026, 12, 16, 9, 0, 0) });
        arch.Salva(new Appuntamento { Titolo = "barbiere", Inizio = new DateTime(2026, 12, 17, 9, 0, 0) });
        var r = c.Ascolta("ghiotto che impegni ho domani");
        Assert.Contains("dentista", r.Testo);
        r = c.Ascolta(frase);
        Assert.Contains("Li cancello tutti?", r.Testo);
        r = c.Ascolta("sì");
        Assert.Contains("Sei sicuro", r.Testo);
        r = c.Ascolta("sì");
        Assert.Contains("cancellato tutti e 2", r.Testo);
        Assert.Single(arch.Tutti(), a => !a.Cancellato);
    }

    /// <summary>Caso vero (foto): a "Li cancello tutti?" ha risposto "Tutti." e Ghiotto non ha capito.</summary>
    [Theory]
    [InlineData("Tutti.", "sì")]
    [InlineData("sì, tutti", "tutti")]
    [InlineData("cancellali tutti", "sì sono sicuro")]
    [InlineData("tutti e due", "sì")]
    public void Tutti_ValeComeSi(string prima, string seconda)
    {
        arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = new DateTime(2026, 12, 16, 12, 0, 0) });
        arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = new DateTime(2026, 12, 16, 16, 0, 0) });
        c.Ascolta("che impegni ho domani");
        Assert.Contains("Li cancello tutti?", c.Ascolta("cancellali").Testo);
        Assert.Contains("Sei sicuro", c.Ascolta(prima).Testo);
        Assert.Contains("cancellato tutti e 2", c.Ascolta(seconda).Testo);
        Assert.Empty(arch.Tutti());
    }

    /// <summary>Caso vero (foto): "Mostrami gli appuntamenti di loro" -> rispondeva "Oggi non hai impegni".</summary>
    [Fact]
    public void Appuntamenti_GiornoNonCapito_ChiedeIlGiorno()
    {
        arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = adesso.Date.AddDays(1).AddHours(12) });
        // un giorno che non si capisce: lo chiede invece di rispondere con oggi (non tira a indovinare)
        Assert.StartsWith("Di quale giorno?", c.Ascolta("Mostrami gli appuntamenti di loro").Testo);
        Assert.Contains("dentista", c.Ascolta("domani").Testo);
        Assert.Contains("non hai impegni", c.Ascolta("che impegni ho oggi").Testo);
        Assert.Contains("non hai impegni", c.Ascolta("mostrami gli appuntamenti di oggi").Testo);
        Assert.Contains("dentista", c.Ascolta("mostrami gli appuntamenti di domani").Testo);
        Assert.Contains("dentista", c.Ascolta("a che ora ho il dentista").Testo);
        c.Classificatore = _ => ("IMPEGNI", 0.655f);        // come nell'app vera
        Assert.StartsWith("Di quale giorno?", c.Ascolta("Mostrami gli appuntamenti di loro").Testo);
        Assert.Contains("dentista", c.Ascolta("domani").Testo);
    }

    /// <summary>Caso vero (foto): "Aggiungi domani visita al dentista a mezzogiorno" -> "Te lo ricordo 1 minuti prima"
    /// senza che nessuno avesse chiesto un minuto: deve usare il preavviso delle impostazioni (30 minuti).</summary>
    [Theory]
    [InlineData("Aggiungi domani visita al dentista a mezzogiorno.")]
    [InlineData("Ehi Ghiotto, aggiungi domani visita al dentista a mezzogiorno")]
    [InlineData("ricordami domani la visita al dentista a mezzogiorno")]
    public void Preavviso_NonInventato(string frase)
    {
        c.Classificatore = _ => ("APP", 0.9f);
        var r = c.Segna(frase);
        Assert.Contains("30 minuti prima", r.Testo.Replace("mezz'ora", "30 minuti"));
    }

    /// <summary>Caso vero (foto): "Te lo ricordo 1 minuti prima!".</summary>
    [Fact]
    public void UnMinuto_AlSingolare() => Assert.Equal("un minuto", Testo.DurataParlata(TimeSpan.FromMinutes(1)));

    /// <summary>Chiesto dall'utente il 23 dicembre: "fammi vedere le mail" le mostra tutte (prima chiedeva "Che mail cerchi?").</summary>
    [Theory]
    [InlineData("mostrami le mail")]
    [InlineData("Ehi Ghiotto, mostrami le mail")]
    [InlineData("fammi vedere le mail")]
    [InlineData("mail")]
    public void MostramiLeMail_LeMostraTutte(string frase)
    {
        Assert.Equal(Tipo.CercaMail, Interprete.Capisci(frase, adesso).Tipo);
        var r = c.Ascolta(frase);
        Assert.DoesNotContain("Che mail cerchi?", r.Testo);
        Assert.Contains(posta.Chiamate, x => x.d.Trim() == "");          // tutta la posta, senza parole
    }

    [Theory]
    [InlineData("cerca le mail")]
    [InlineData("cerca una mail")]
    [InlineData("trovami la mail")]
    public void MostramiLeMail(string frase)
    {
        Assert.Equal(Tipo.CercaMail, Interprete.Capisci(frase, adesso).Tipo);
        var r = c.Ascolta(frase);
        Assert.StartsWith("Che mail cerchi?", r.Testo);                  // non cerca "la posta" a caso
        Assert.Empty(posta.Chiamate);
        r = c.Ascolta("paypal");
        Assert.StartsWith("Ho trovato 3 email", r.Testo);
        var r2 = c.Ascolta(frase);
        Assert.StartsWith("Che mail cerchi?", r2.Testo);
        r2 = c.Ascolta("le ultime");
        Assert.True(posta.Chiamate.Any(x => x.d.Trim() == ""), r2.Testo);
    }

    /// <summary>Caso vero: scritto "gennaio" come prima frase -> "Oggi non hai impegni".</summary>
    /// <summary>Il mese da solo, senza contesto: chiede prima. "no" -> "ho capito male" e non fa niente.</summary>
    [Theory]
    [InlineData("gennaio")]
    [InlineData("Gennaio.")]
    [InlineData("a gennaio")]
    [InlineData("Ehi Ghiotto, gennaio")]
    public void SoloIlMese_ChiedePrima(string frase)
    {
        arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = new DateTime(2027, 1, 12, 10, 0, 0) });
        // il classificatore (finto) risponde per la frase col mese; per "si'"/"no" niente
        foreach (var cl in new Func<string, (string tipo, float sicurezza)?>?[] { null, f => f.Contains("ennaio") ? ("IMPEGNI", 0.6f) : null, f => f.Contains("ennaio") ? ("ALTRO", 0.5f) : null })
        {
            c.Classificatore = cl;
            Assert.Equal("Vuoi sapere gli appuntamenti di gennaio?", c.Ascolta(frase).Testo);
            Assert.Contains("dentista", c.Ascolta("sì").Testo);
            Assert.Equal("Vuoi sapere gli appuntamenti di gennaio?", c.Ascolta(frase).Testo);
            var no = c.Ascolta("no");
            Assert.StartsWith("Ok, allora forse ho capito male.", no.Testo);
            Assert.DoesNotContain("dentista", no.Testo);
        }
    }

    [Theory]
    [InlineData("che impegni ho a gennaio")]
    [InlineData("gli appuntamenti di gennaio")]
    [InlineData("cosa ho a gennaio")]
    public void SoloIlMese_ImpegniDelMese(string frase)
    {
        arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = new DateTime(2027, 1, 12, 10, 0, 0) });
        arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = adesso.Date.AddHours(18) });
        foreach (var cl in new Func<string, (string tipo, float sicurezza)?>?[] { null, _ => ("IMPEGNI", 0.6f), _ => ("ALTRO", 0.5f) })
        {
            c.Classificatore = cl;
            var r = c.Ascolta(frase);
            Assert.StartsWith("A gennaio 2027 hai un impegno", r.Testo);
            Assert.Contains("dentista", r.Testo);
        }
    }

    /// <summary>Caso vero: alla domanda sul periodo delle mail si risponde "novembre" e non chiedeva l'anno.</summary>
    [Theory]
    [InlineData("novembre", "quest'anno", 2026)]
    [InlineData("a novembre", "l'anno scorso", 2025)]
    [InlineData("novembre", "2024", 2024)]
    public void Mail_MeseSenzaAnno_ChiedeLAnno(string mese, string anno, int atteso)
    {
        c.Ascolta("cerca le mail di paypal");
        var r = c.Ascolta(mese);
        Assert.StartsWith("Di che anno?", r.Testo);
        posta.Chiamate.Clear();
        c.Ascolta(anno);
        Assert.Contains(posta.Chiamate, x => x.da == new DateTime(atteso, 11, 1));
        // con l'anno detto subito non chiede niente
        c.Ascolta("cerca le mail di paypal");
        posta.Chiamate.Clear();
        c.Ascolta("novembre 2025");
        Assert.Contains(posta.Chiamate, x => x.da == new DateTime(2025, 11, 1));
        posta.Chiamate.Clear();
        Assert.StartsWith("Di che anno?", c.Ascolta("cerca le mail di paypal di novembre").Testo);
        c.Ascolta("2025");
        Assert.Contains(posta.Chiamate, x => x.da == new DateTime(2025, 11, 1) && x.d.Contains("paypal"));
    }

    /// <summary>Storpiature MAI viste prima: devono essere capite dal confronto "a suono", non da una regola per ciascuna.</summary>
    [Theory]
    [InlineData("A che ora e mostramile umildi", "mostrami le mail di")]     // caso vero (foto)
    [InlineData("mostra mi le mai di paypal", "mostrami le mail di")]
    [InlineData("fammi vedere lemail", "fammi vedere le mail")]
    [InlineData("dimmi gli appuntamentti di domani", "dimmi gli appuntamenti di")]
    [InlineData("mostrami il calendarioo", "mostrami il calendario")]
    [InlineData("cancella li tutti", "cancellali tutti")]
    public void Somiglia_AUnComando(string sentito, string atteso) =>
        Assert.Contains(atteso, Correzioni.Applica(sentito), StringComparison.OrdinalIgnoreCase);

    /// <summary>Frasi giuste e diverse dai comandi non vanno toccate.</summary>
    [Theory]
    [InlineData("ricordami il dentista domani alle dieci")]
    [InlineData("mostrami la mail di paypal")]
    [InlineData("domani alle 18 ho il cardiologo")]
    [InlineData("quando ho venduto la macchina")]
    [InlineData("cerca le mail dell'ospedale")]
    public void Somiglia_NonToccaLeFrasiGiuste(string frase) =>
        Assert.Equal(Testo.Normalizza(frase), Testo.Normalizza(Correzioni.Applica(frase)));

    [Fact]
    public void FraseStorpiata_DellaFoto_NonRispondeOggiNonHaiImpegni()
    {
        var r = c.Ascolta("A che ora e mostramile umildi");
        Assert.DoesNotContain("non hai impegni", r.Testo);
        Assert.Equal(Tipo.CercaMail, Interprete.Capisci("A che ora e mostramile umildi", adesso).Tipo);
    }

    [Fact]
    public void Cancellalo_UnoSolo()
    {
        arch.Salva(new Appuntamento { Titolo = "barbiere", Inizio = new DateTime(2026, 12, 17, 9, 0, 0) });
        c.Ascolta("ghiotto che impegni ho dopodomani");
        var r = c.Ascolta("cancellalo");
        Assert.Contains("barbiere", r.Testo);
    }

    [Theory]
    [InlineData("cancella tutti gli appuntamenti di domani")]
    [InlineData("Ehi Ghiotto, togli tutti gli impegni di domani")]
    [InlineData("cancella tutto domani")]
    [InlineData("elimina gli appuntamenti di domani")]
    public void Cancella_TuttiDelGiorno(string frase)
    {
        arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = new DateTime(2026, 12, 16, 12, 0, 0) });
        arch.Salva(new Appuntamento { Titolo = "bollo auto", Inizio = new DateTime(2026, 12, 16, 9, 0, 0) });
        arch.Salva(new Appuntamento { Titolo = "barbiere", Inizio = new DateTime(2026, 12, 17, 9, 0, 0) });
        var r = c.Ascolta(frase);
        Assert.Contains("hai 2 impegni", r.Testo);
        Assert.Contains("Li cancello tutti?", r.Testo);
        Assert.Equal(3, arch.Tutti().Count(a => !a.Cancellato));
        r = c.Ascolta("sì");
        Assert.StartsWith("Sei sicuro?", r.Testo);
        Assert.Equal(3, arch.Tutti().Count(a => !a.Cancellato));
        r = c.Ascolta("sì");
        Assert.StartsWith("Fatto, ho cancellato tutti e 2 gli impegni di domani", r.Testo);
        Assert.Equal("barbiere", Assert.Single(arch.Tutti().Where(a => !a.Cancellato)).Titolo);
    }

    [Fact]
    public void Cancella_Tutti_SeiSicuro_No()
    {
        Tre();
        c.Ascolta("cancella tutti gli appuntamenti di domani");
        c.Ascolta("sì");
        var r = c.Ascolta("no");
        Assert.StartsWith("Va bene, li lascio tutti.", r.Testo);
        Assert.Equal(3, arch.Tutti().Count(a => !a.Cancellato));
    }

    void Tre()
    {
        arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = new DateTime(2026, 12, 16, 12, 0, 0) });
        arch.Salva(new Appuntamento { Titolo = "bollo auto", Inizio = new DateTime(2026, 12, 16, 9, 0, 0) });
        arch.Salva(new Appuntamento { Titolo = "barbiere", Inizio = new DateTime(2026, 12, 16, 16, 30, 0) });
    }

    [Theory]
    [InlineData("solo quello delle 12", "dentista")]
    [InlineData("no, solo il dentista", "dentista")]
    [InlineData("cancella solo il barbiere", "barbiere")]
    [InlineData("il secondo", "dentista")]
    [InlineData("quello delle 9", "bollo auto")]
    [InlineData("solo l'ultimo", "barbiere")]
    public void Cancella_Tutti_PoiSoloUno(string risposta, string cancellato)
    {
        Tre();
        var r = c.Ascolta("cancella tutti gli appuntamenti di domani");
        Assert.Contains("hai 3 impegni, li vedi qui accanto", r.Testo);
        r = c.Ascolta(risposta);
        Assert.StartsWith("Cancello", r.Testo);
        c.Ascolta("sì");
        Assert.Equal(cancellato, Assert.Single(arch.Tutti(true).Where(a => a.Cancellato)).Titolo);
    }

    [Theory]
    [InlineData("cancella l'appuntamento di domani alle 12", "dentista")]
    [InlineData("cancella quello di domani alle 16 e 30", "barbiere")]
    [InlineData("cancella il bollo auto", "bollo auto")]
    [InlineData("togli il barbiere di domani", "barbiere")]
    public void Cancella_UnoPerOraONome(string frase, string cancellato)
    {
        Tre();
        var r = c.Ascolta(frase);
        Assert.StartsWith("Cancello", r.Testo);
        c.Ascolta("sì");
        Assert.Equal(cancellato, Assert.Single(arch.Tutti(true).Where(a => a.Cancellato)).Titolo);
    }

    [Fact]
    public void Cancella_PerPosizioneDopoElenco()
    {
        Tre();
        c.Ascolta("che impegni ho domani?");
        var r = c.Ascolta("cancella il terzo");
        Assert.StartsWith("Cancello il barbiere", r.Testo);
    }

    [Fact]
    public void Cancella_TuttiSenzaGiorno_ChiedeIlGiorno()
    {
        arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = new DateTime(2026, 12, 16, 12, 0, 0) });
        var r = c.Ascolta("cancella tutti gli appuntamenti");
        Assert.Equal("Di quale giorno cancello gli impegni?", r.Testo);
        r = c.Ascolta("domani");
        Assert.StartsWith("Cancello il dentista di domani", r.Testo);
        r = c.Ascolta("no");
        Assert.Single(arch.Tutti().Where(a => !a.Cancellato));
    }

    [Theory]
    [InlineData("fissa ecografia per domani all'una e mezza")]
    [InlineData("Ehi Ghiotto, fissa ecografia per domani alle e mezza.")]
    [InlineData("fissa ecografia per domani alluna e mezza")]
    [InlineData("fissa ecografia per domani all'una e mezzo")]
    public void Appuntamento_AllUnaEMezza(string frase)
    {
        // "all'una e mezza" senza dire se di notte o di pomeriggio: Ghiotto lo chiede, poi ripete tutto e aspetta il sì
        Assert.Equal("Di mattina o di sera?", c.Ascolta(frase).Testo);
        Assert.Equal("Domani alle 13 e mezza hai l'ecografia: giusto?", c.Ascolta("di pomeriggio").Testo);
        c.Ascolta("sì");
        var a = Assert.Single(arch.Tutti());
        Assert.Equal(new DateTime(2026, 12, 16, 13, 30, 0), a.Inizio);
        Assert.Equal("ecografia", a.Titolo);
    }

    [Fact]
    public void Calensario_Meccanico()
    {
        var r = c.Ascolta("Aggiungi al calensario meccanico domani all una e mezza");
        Assert.Equal("Di mattina o di sera?", r.Testo);
        r = c.Ascolta("di pomeriggio");
        Assert.EndsWith("giusto?", r.Testo);
        Assert.DoesNotContain("calensario", r.Testo);
        Assert.DoesNotContain("calendario", r.Testo);
        r = c.Ascolta("sì");
        Assert.DoesNotContain("calensario", r.Testo);
        Assert.DoesNotContain("calendario", r.Testo);
        var a = Assert.Single(arch.Tutti());
        Assert.Equal("meccanico", a.Titolo);
        Assert.Equal(new DateTime(2026, 12, 16, 13, 30, 0), a.Inizio);
    }

    [Theory]
    [InlineData("all'una e mezza", true)]
    [InlineData("l'una e mezza", true)]
    [InlineData("una e mezza", true)]
    [InlineData("alle 13 e 30", false)]
    public void Appuntamento_RispostaOra(string risposta, bool chiedeMattinaOSera)
    {
        var r = c.Ascolta("fissa ecografia per domani");
        Assert.Contains("ora", r.Testo);
        r = c.Ascolta(risposta);
        // "l'una e mezza" può essere di notte o di pomeriggio, e lo chiede; "alle 13 e 30" è già chiaro
        if (chiedeMattinaOSera) { Assert.Equal("Di mattina o di sera?", r.Testo); r = c.Ascolta("di pomeriggio"); }
        Assert.Equal("Domani alle 13 e mezza hai l'ecografia: giusto?", r.Testo);
        c.Ascolta("sì");
        Assert.Equal(new DateTime(2026, 12, 16, 13, 30, 0), Assert.Single(arch.Tutti()).Inizio);
    }

    [Fact]
    public void Cancella_ChiedeConferma()
    {
        c.Segna("giovedì alle 10 ho la visita oculistica");
        var r = c.Ascolta("cancella la visita oculistica");
        Assert.StartsWith("Cancello la visita oculistica di giovedì 17 dicembre", r.Testo);
        Assert.Single(arch.Tutti().Where(a => !a.Cancellato));
        r = c.Ascolta("sì");
        Assert.Equal("Fatto, l'ho cancellato. Ti serve altro?", r.Testo);
        Assert.Empty(arch.Tutti().Where(a => !a.Cancellato));
    }

    [Fact]
    public void Promemoria_Testo_E_Conferma()
    {
        c.Segna("oggi alle 11 ho la visita oculistica");
        var a = Assert.Single(arch.Tutti());
        adesso = new DateTime(2026, 12, 15, 10, 30, 0);
        Assert.Equal("Ricordati che tra mezz'ora hai la visita oculistica!", c.TestoPromemoria(a));
        a.Avvisato = true; arch.Salva(a);
        var r = c.Ascolta("ok ho capito");
        Assert.Equal("Bravo! Allora a dopo!", r.Testo);
        Assert.True(arch.PerId(a.Id)!.Confermato);
    }

    [Theory]
    [InlineData("dal dentista", "devi andare dal dentista")]
    [InlineData("chiamare Mario", "devi chiamare Mario")]
    [InlineData("le analisi del sangue", "hai le analisi del sangue")]
    [InlineData("visita oculistica", "hai la visita oculistica")]
    [InlineData("appuntamento in banca", "hai appuntamento in banca")]
    public void Promemoria_FraseNaturale(string titolo, string atteso) => Assert.Equal(atteso, Frasi.Hai(titolo));

    [Theory]
    [InlineData("dimmi gli appuntamenti di domai")]
    [InlineData("dimmi gli appuntamenti di domani")]
    [InlineData("Ehi Ghiotto, dimmi gli appuntamenti di domani")]
    [InlineData("quali appuntamenti ho domani")]
    [InlineData("gli appuntamenti di domani")]
    [InlineData("che impegni ho domani")]
    public void Appuntamenti_DiDomani_ConClassificatore(string frase)
    {
        arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = adesso.Date.AddDays(1).AddHours(12) });
        c.Classificatore = _ => ("IMPEGNI", 0.655f);        // come risponde davvero il classificatore
        var r = c.Ascolta(frase);
        Assert.Contains("dentista", r.Testo);
    }

    [Theory]
    [InlineData("Ehi Ghiotto, riappari")]
    [InlineData("riappari")]
    [InlineData("Ghiotto ricompari")]
    [InlineData("fatti vedere")]
    [InlineData("Ehi Ghiotto, torna")]
    public void Riappari(string frase) => Assert.Equal(Tipo.Ricompari, Interprete.Capisci(frase, adesso).Tipo);

    [Theory]
    [InlineData("Ehi Ghiotto, occhi le sono?", Tipo.ChiedeOra)]
    [InlineData("Ehi Ghiotto, anch'io le sono.", Tipo.ChiedeOra)]
    [InlineData("Ehi Ghiotto, dimmi che ho resona.", Tipo.ChiedeOra)]
    [InlineData("Ehi Ghiotto, cerca in me l'ospedale.", Tipo.CercaMail)]
    [InlineData("Ehi Ghiotto, dimmi chi ho le sono.", Tipo.ChiedeOra)]
    [InlineData("Ehi Ghiotto, o le sono.", Tipo.ChiedeOra)]
    [InlineData("Sparisci.", Tipo.Nasconditi)]
    public void RegistrazioniVere2(string frase, Tipo atteso) => Assert.Equal(atteso, Interprete.Capisci(frase, adesso).Tipo);

    [Theory]
    [InlineData("Ehi Ghiotto, nasconditi.")]
    [InlineData("Ehi Ghiotto, sparisci.")]
    [InlineData("Nasconditi.")]
    [InlineData("nasconditi")]
    [InlineData("Ghiotto, nasconditi.")]
    [InlineData("Ehi Ghiotto, vai via.")]
    public void Nasconditi_aVoce_InOgniMomento(string frase)
    {
        foreach (var prima in new[] { "", "ghiotto che ore sono", "ghiotto cerca mail ospedale", "ghiotto" })
        {
            var cv = new Cervello(arch, imp, posta, () => adesso);
            if (prima != "") cv.Ascolta(prima);
            var r = cv.Ascolta(frase, true);
            Assert.True(r != null && r.Azione == Azione.Nascondi, $"dopo '{prima}': {r?.Testo}");
            imp.GattoVisibile = true;
        }
    }

    /// <summary>Caso vero: il preavviso era finito a 1 minuto senza volerlo. Un valore strano ora chiede conferma.</summary>
    [Fact]
    public void Preavviso_Strano_ChiedeConferma()
    {
        var r = c.Ascolta("avvisami sempre un minuto prima");
        Assert.Contains("Vuoi che d'ora in poi", r.Testo);
        Assert.Equal(30, imp.PreavvisoMin);
        c.Ascolta("no");
        Assert.Equal(30, imp.PreavvisoMin);
        c.Ascolta("avvisami sempre un minuto prima");
        c.Ascolta("sì");
        Assert.Equal(1, imp.PreavvisoMin);
        c.Classificatore = _ => ("PREAVVISO", 0.9f);       // il classificatore sbaglia: "tra un minuto" non e' un preavviso
        c.Ascolta("ok tra un minuto");
        Assert.Equal(1, imp.PreavvisoMin);
    }

    [Fact]
    public void Impostazioni_aVoce()
    {
        var r = c.Ascolta("ghiotto avvisami un'ora prima d'ora in poi");
        Assert.Equal(60, imp.PreavvisoMin);
        Assert.Contains("un'ora prima", r.Testo);
        r = c.Ascolta("ghiotto nasconditi");
        Assert.Equal(Azione.Nascondi, r.Azione);
        Assert.False(imp.GattoVisibile);
        r = c.Ascolta("ghiotto torna");
        Assert.Equal(Azione.Ricompari, r.Azione);
    }

    [Fact]
    public void Mail_Lista_E_Periodo()
    {
        var r = c.Ascolta("Ehi Ghiotto, cerca nella mail paypal");
        Assert.Equal(3, r.Mail!.Count);
        Assert.StartsWith("Ho trovato 3 email, le vedi qui accanto. La più recente è di ", r.Testo);
        Assert.DoesNotContain("Hai inviato un pagamento", r.Testo);     // l'oggetto non si legge a voce
        Assert.EndsWith("Se vuoi che restringa il campo dimmi mittente, destinatario o data indicativa.", r.Testo);
        Assert.StartsWith("Di che anno?", c.Ascolta("a novembre").Testo);
        r = c.Ascolta("quest'anno");
        Assert.Equal("Ricevuta Enel", Assert.Single(r.Mail!).Oggetto);
        Assert.Equal("paypal", posta.Chiamate[^1].d);
        Assert.Equal(new DateTime(2026, 11, 1), posta.Chiamate[^1].da);
    }

    [Theory]
    [InlineData("cerca nella mail pay pal")]
    [InlineData("Ehi Ghiotto, cerca nella posta Pei Pal.")]
    [InlineData("hai trovato mail di paypal?")]
    [InlineData("Ehi Ghiotto, cerca nella mail People.")]
    [InlineData("cerca nella posta pay paul")]
    public void Mail_PayPalStorpiato(string frase)
    {
        var r = c.Ascolta(frase);
        Assert.Equal(3, r.Mail!.Count);
        Assert.Equal("paypal", posta.Chiamate[^1].d);
    }

    [Theory]
    [InlineData("aprila", Azione.ApriMail, "pagamento.eml")]
    [InlineData("apri la mail", Azione.ApriMail, "pagamento.eml")]
    [InlineData("Ghiotto apri la seconda", Azione.ApriMail, "enel.eml")]
    [InlineData("apri l'allegato della seconda", Azione.ApriFile, "ricevuta.pdf")]
    public void Mail_Apri(string frase, Azione azione, string file)
    {
        c.Ascolta("cerca nella mail paypal");
        var r = c.Ascolta(frase);
        Assert.Equal(azione, r.Azione);
        Assert.Equal(file, r.Dato);
    }

    [Theory]
    [InlineData("ho detto ebay non paypal")]
    [InlineData("no, ho detto eBay")]
    [InlineData("non paypal ma ebay")]
    [InlineData("intendevo ebay")]
    public void Mail_Correzione(string frase)
    {
        c.Ascolta("cerca nella mail paypal");
        var r = c.Ascolta(frase);
        Assert.Equal("eBay", Assert.Single(r.Mail!).Mittente);
    }

    [Theory]
    [InlineData("Mostami le email con paypal gennaio duemilaventicinque.")]
    [InlineData("Mostrami e-mail paypal, gennaio duemilaventicinque.")]
    [InlineData("fammi vedere le mail di paypal di gennaio 2025")]
    [InlineData("le email di paypal del gennaio duemila venticinque")]
    [InlineData("email paypal gennaio 2025")]
    [InlineData("trovami la mail di paypal di gennaio duemilaventicinque")]
    [InlineData("ci sono mail di paypal a gennaio del 2025?")]
    public void Mail_MostramiConAnnoInLettere(string frase)
    {
        var r = c.Ascolta(frase);
        Assert.NotEqual(Scena.Confuso, r.Scena);
        Assert.Equal("paypal", posta.Chiamate[^1].d);
        Assert.Equal(new DateTime(2025, 1, 1), posta.Chiamate[^1].da);
        Assert.Equal(new DateTime(2025, 2, 1), posta.Chiamate[^1].a);
    }

    /// <summary>Dopo una domanda di Ghiotto ("di che periodo?", "quando?", "a che ora?") una richiesta nuova
    /// con dentro "domani" non va presa come risposta.</summary>
    [Theory]
    [InlineData("cerca le mail di paypal")]
    [InlineData("ricordami il barbiere")]
    [InlineData("ricordami il barbiere domani")]
    [InlineData("sposta il dentista")]
    [InlineData("cancella tutti gli appuntamenti")]
    public void Appuntamenti_DiDomani_DopoUnaDomanda(string prima)
    {
        arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = adesso.Date.AddDays(1).AddHours(12) });
        arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = adesso.Date.AddDays(1).AddHours(16) });
        c.Ascolta(prima);
        foreach (var frase in new[] { "dimmi gli appuntamenti di domani", "dimmi gli appuntamenti di domai" })
        {
            var r = c.Ascolta(frase);
            Assert.Null(r.Mail);
            Assert.Contains("dentista", r.Testo);
        }
    }

    [Fact]
    public void Risposta_ConData_FunzionaAncora()
    {
        Assert.Equal(Scena.Ascolta, c.Ascolta("ricordami il barbiere giovedì").Scena);
        Assert.Contains("barbiere", c.Ascolta("alle 10").Testo);
        Assert.StartsWith("Ok!", c.Ascolta("sì").Testo);       // "…giusto?" -> sì
        Assert.Contains(arch.Tutti(), a => a.Titolo.Contains("barbiere"));
        c.Ascolta("cerca le mail di paypal");
        c.Ascolta("a novembre");
        c.Ascolta("quest'anno");
        Assert.Contains(posta.Chiamate, x => x.da?.Month == 11);
    }

    [Fact]
    public void Mail_RicordamiNonECercaMail()
    {
        var r = c.Ascolta("ricordami di controllare la mail domani alle 10");
        Assert.Null(r.Mail);
        Assert.Contains("controllare la mail", r.Testo);
    }

    [Fact]
    public void Ecografia_SentitaMale()
    {
        var r = c.Ascolta("Ehi Ghiotto, fisse coreografia per domani all'una e mezza.");
        Assert.Equal("Di mattina o di sera?", r.Testo);
        r = c.Ascolta("di pomeriggio");
        Assert.EndsWith("giusto?", r.Testo);
        Assert.Contains("ecografia", r.Testo);
        Assert.Contains("13", r.Testo);
    }

    [Theory]
    [InlineData("ok")]
    [InlineData("Ok.")]
    [InlineData("va bene")]
    [InlineData("ho capito")]
    public void Mail_OkDopoLaLista_NonDorme(string frase)
    {
        c.Ascolta("cerca nella mail paypal");
        var r = c.Ascolta(frase);
        Assert.True(r.Azione != Azione.Dormi, r.Testo);
        Assert.EndsWith("Ti serve altro?", r.Testo);
    }

    [Fact]
    public void GrazieDaSolo_NonVaADormire()
    {
        c.Ascolta("che ore sono?");
        var r = c.Ascolta("grazie");
        Assert.NotEqual(Azione.Dormi, r.Azione);
        Assert.StartsWith("Prego!", r.Testo);
        Assert.Equal(Azione.Dormi, c.Ascolta("va bene grazie").Azione);
    }

    [Fact]
    public void Mail_ConPeriodoNellaFrase()
    {
        Assert.StartsWith("Di che anno?", c.Ascolta("cerca le mail di paypal di ottobre").Testo);
        var r = c.Ascolta("quest'anno");
        Assert.Equal("Estratto conto", Assert.Single(r.Mail!).Oggetto);
        Assert.Equal("paypal", posta.Chiamate[^1].d);
    }

    [Theory]
    [InlineData("no")]
    [InlineData("va bene grazie")]
    [InlineData("vai a dormire")]
    public void Silenzio_PoiRisposta_VaADormire(string risposta)
    {
        c.Ascolta("che ore sono?");
        c.NessunaRisposta();           // come se fosse passato il tempo...
        c.RestaInAttesa();             // ...ma resta sveglio ad aspettare
        Assert.True(c.AspettaRisposta);
        Assert.Equal(Azione.Dormi, c.Ascolta(risposta).Azione);
    }

    [Theory]
    [InlineData("")]
    [InlineData("ghiotto")]
    public void No_SenzaDomanda_NonVaADormire(string prima)
    {
        if (prima.Length > 0) c.Ascolta(prima);
        c.RestaInAttesa();                       // l'app lo chiama quando nessuno parla
        var r = c.Ascolta("no");
        Assert.True(r.Azione != Azione.Dormi, r.Testo);
        Assert.EndsWith("Ti serve altro?", r.Testo);   // ora si' che ha chiesto: il secondo "no" lo manda a dormire
        Assert.Equal(Azione.Dormi, c.Ascolta("ghiotto no").Azione);
    }

    [Fact]
    public void Silenzio_DomandaAperta_RestaValida()
    {
        arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = new DateTime(2026, 12, 16, 12, 0, 0) });
        c.Ascolta("cancella tutti gli appuntamenti di domani");
        c.RestaInAttesa();
        c.Ascolta("sì");
        Assert.Empty(arch.Tutti().Where(a => !a.Cancellato));
    }

    [Fact]
    public void Mail_Referto()
    {
        var r = c.Ascolta("è arrivato il referto?");
        Assert.DoesNotContain("Laboratorio Analisi", r.Testo); Assert.Contains("Ho trovato una mail, è di", r.Testo);
        Assert.EndsWith("Vuoi che lo apra?", r.Testo);
        r = c.Ascolta("sì");
        Assert.Equal(Azione.ApriFile, r.Azione);
    }
}

public class SvegliaTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "ghiotto_sv_" + Guid.NewGuid().ToString("N"));
    readonly Archivio arch; readonly Impostazioni imp; readonly Cervello c; readonly Sveglia s;
    DateTime adesso = new(2026, 12, 15, 7, 0, 0);
    public SvegliaTests()
    {
        arch = new Archivio(Path.Combine(dir, "d.db"));
        imp = Impostazioni.Carica(Path.Combine(dir, "i.json"));
        c = new Cervello(arch, imp, null, () => adesso);
        s = new Sveglia(arch, imp, c, () => adesso);
    }
    public void Dispose() { arch.Dispose(); try { Directory.Delete(dir, true); } catch { } }

    [Fact]
    public void Promemoria_PartE_Ripete_Finche_Conferma()
    {
        c.Segna("oggi alle 11 devo andare dal dentista");
        adesso = adesso.AddHours(3).AddMinutes(29);           // 10:29
        Assert.Empty(s.Tick().OfType<EventoPromemoria>());
        adesso = adesso.AddMinutes(1);                        // 10:30
        var e = Assert.Single(s.Tick().OfType<EventoPromemoria>());
        Assert.Equal("Ricordati che tra mezz'ora devi andare dal dentista!", e.Testo);
        Assert.False(e.Ripetizione);
        adesso = adesso.AddMinutes(1);
        Assert.Empty(s.Tick());                               // non ripete subito
        adesso = adesso.AddMinutes(2);
        Assert.True(Assert.Single(s.Tick().OfType<EventoPromemoria>()).Ripetizione);
        Assert.Equal("Bravo! Allora a dopo!", c.Ascolta("va bene ho capito").Testo);
        adesso = adesso.AddMinutes(5);
        Assert.Empty(s.Tick());
    }

    [Fact]
    public void Mattino_Saluta_RipeteOgni2Minuti_FinoAlSi()
    {
        imp.WhatsAppAttivo = true; imp.WhatsAppNumero = "+39123";
        c.Segna("oggi alle 16 ho le analisi"); c.NessunaRisposta();
        adesso = new DateTime(2026, 12, 15, 8, 0, 10);
        var m = Assert.Single(s.Tick().OfType<EventoMattino>());
        Assert.StartsWith("Buongiorno umano", m.Domanda.Testo);
        adesso = adesso.AddMinutes(1);
        Assert.Empty(s.Tick().OfType<EventoMattino>());
        Assert.Contains("richiedo", c.Ascolta("no").Testo);
        adesso = adesso.AddMinutes(1.1);
        Assert.Single(s.Tick().OfType<EventoMattino>());
        var r = c.Ascolta("sì");
        Assert.EndsWith("Vuoi che te li mandi su WhatsApp?", r.Testo);
        adesso = adesso.AddMinutes(5);
        Assert.Empty(s.Tick().OfType<EventoMattino>());
    }

    [Theory]
    [InlineData("e giotto domani a luna ho il dentista", "ehi ghiotto domani all'una ho il dentista")]
    [InlineData("mandami gli impegni su whats up", "mandami gli impegni su whatsapp")]
    public void Correzioni_STT(string dentro, string fuori) => Assert.Equal(fuori, Correzioni.Applica(dentro));

    [Fact]
    public void Correzione_Usata_DaInterprete()
    {
        var r = c.Ascolta("e giotto domani a luna ho il dentista");
        // ha capito "all'una": resta da sapere se di notte o di pomeriggio
        Assert.Equal("Di mattina o di sera?", r.Testo);
        r = c.Ascolta("di pomeriggio");
        Assert.Contains("domani alle 13", r.Testo, StringComparison.OrdinalIgnoreCase);
    }
}

public class PerVoceTests
{
    [Theory]
    [InlineData("giovedì 17 dicembre alle 10 e mezza", "giovedì diciassette dicembre alle dieci e mezza")]
    [InlineData("alle 16:30", "alle sedici e mezza")]
    [InlineData("nel 2026", "nel duemilaventisei")]
    [InlineData("il 23 e il 28", "il ventitré e il ventotto")]
    [InlineData("181", "centottantuno")]
    public void NumeriInParole(string dentro, string fuori) => Assert.Equal(fuori, PerVoce.Converti(dentro));
}

public class RispostaOraTests : IDisposable
{
    static readonly DateTime Ora = new(2026, 12, 15, 10, 0, 0);
    readonly string dir = Path.Combine(Path.GetTempPath(), "ghiotto_test_" + Guid.NewGuid().ToString("N"));
    readonly Archivio arch; readonly Cervello c;
    public RispostaOraTests()
    {
        arch = new Archivio(Path.Combine(dir, "dati.db"));
        c = new Cervello(arch, Impostazioni.Carica(Path.Combine(dir, "i.json")), null, () => Ora);
    }
    public void Dispose() { arch.Dispose(); try { Directory.Delete(dir, true); } catch { } }

    [Theory]
    [InlineData("12", 12, 0)]
    [InlineData("12.", 12, 0)]
    [InlineData("alle 12", 12, 0)]
    [InlineData("a mezzogiorno", 12, 0)]
    [InlineData("mezzogiorno", 12, 0)]
    [InlineData("dodici", 12, 0)]
    [InlineData("le 3", 15, 0, "di pomeriggio")]
    [InlineData("3", 15, 0, "di pomeriggio")]
    [InlineData("15:30", 15, 30)]
    [InlineData("9.30", 9, 30)]
    [InlineData("10 e mezza", 10, 30)]
    [InlineData("alle dieci e un quarto", 10, 15)]
    [InlineData("ore 9", 9, 0)]
    [InlineData("verso le 5", 17, 0, "di pomeriggio")]
    [InlineData("alle 4 del pomeriggio", 16, 0)]
    [InlineData("Ghiotto alle 11", 11, 0)]
    [InlineData("è alle 8 e mezza", 8, 30)]
    public void RispostaAllaDomandaOra(string risposta, int h, int m, string? parte = null)
    {
        var r = c.Ascolta("domani dal dentista");
        Assert.StartsWith("A che ora", r.Testo);
        r = c.Ascolta(risposta);
        // "le 3", "verso le 5": non si sa se di mattina o di sera, e lo chiede; poi ripete tutto e aspetta il sì
        if (parte != null) { Assert.Equal("Di mattina o di sera?", r.Testo); r = c.Ascolta(parte); }
        Assert.EndsWith("giusto?", r.Testo);
        Assert.Empty(arch.Tutti());
        r = c.Ascolta("sì");
        Assert.StartsWith("Ok!", r.Testo);
        Assert.Equal(new DateTime(2026, 12, 16, h, m, 0), Assert.Single(arch.Tutti()).Inizio);
    }

    [Fact]
    public void OraNonCapita_RichiedeSenzaPerdereAppuntamento()
    {
        c.Ascolta("domani dal dentista");
        var r = c.Ascolta("boh");
        Assert.Contains("ora", r.Testo);
        Assert.True(c.AspettaRisposta);
        r = c.Ascolta("alle 12");
        Assert.EndsWith("giusto?", r.Testo);
        r = c.Ascolta("sì");
        Assert.StartsWith("Ok!", r.Testo);
        Assert.Single(arch.Tutti());
    }

    [Fact]
    public void OraDomanda_LasciaStare()
    {
        c.Ascolta("domani dal dentista");
        var r = c.Ascolta("lascia stare");
        Assert.Empty(arch.Tutti());
        Assert.True(c.HaChiestoAltro);                 // non chiede piu' l'ora, ma "Ti serve altro?"
        Assert.EndsWith("Ti serve altro?", r.Testo);
    }

    [Theory]
    [InlineData("ghiotto domani alle 10 dentista")]
    [InlineData("ghiotto che ore sono")]
    [InlineData("ghiotto ricordami che ho preso la pillola")]
    [InlineData("ghiotto che impegni ho domani")]
    public void DopoOgniRisposta_TiServeAltro(string frase)
    {
        // l'appuntamento prima lo ripete ("giusto?"): la risposta che chiude arriva dopo il sì
        var r = frase.Contains("dentista") ? c.Segna(frase) : c.Ascolta(frase);
        Assert.EndsWith("Ti serve altro?", r.Testo);
        if (!frase.Contains("impegni")) Assert.DoesNotContain("non hai impegni", r.Testo);   // risposta giusta, non solo "Ti serve altro?"
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(r.Testo, "Ti serve altro"));
        Assert.Equal(Azione.Dormi, c.Ascolta("no grazie").Azione);
    }
}

public class OraNudaTests
{
    static readonly DateTime Ora = new(2026, 12, 15, 10, 0, 0);
    [Theory]
    [InlineData("ricordami dentista domani 12", 16, 12, 0)]
    [InlineData("dentista domani 12", 16, 12, 0)]
    [InlineData("domani 10 e mezza il barbiere", 16, 10, 30)]
    [InlineData("dopodomani 9:30 analisi", 17, 9, 30)]
    [InlineData("domani 3 il meccanico", 16, 15, 0)]
    [InlineData("ricordami domani ore 11 la banca", 16, 11, 0)]
    public void NumeroDopoIlGiorno_EOra(string frase, int giorno, int h, int m)
    {
        var d = DataOra.Trova(frase, Ora)!;
        Assert.True(d.HaOra);
        Assert.Equal(new DateTime(2026, 12, giorno, h, m, 0), d.Quando);
    }
}

public class DialogoTests : IDisposable
{
    static readonly DateTime Ora = new(2026, 12, 15, 10, 0, 0);
    readonly string dir = Path.Combine(Path.GetTempPath(), "ghiotto_test_" + Guid.NewGuid().ToString("N"));
    readonly Archivio arch; readonly Cervello c;
    public DialogoTests()
    {
        arch = new Archivio(Path.Combine(dir, "dati.db"));
        c = new Cervello(arch, Impostazioni.Carica(Path.Combine(dir, "i.json")), null, () => Ora);
    }
    public void Dispose() { arch.Dispose(); try { Directory.Delete(dir, true); } catch { } }

    [Theory]
    [InlineData("no")] [InlineData("no grazie")] [InlineData("apposto")] [InlineData("a posto")]
    [InlineData("va bene grazie")] [InlineData("ok grazie")] [InlineData("vai a dormire")] [InlineData("basta così")]
    [InlineData("niente")]
    public void TiServeAltro_PoiDorme(string risposta)
    {
        var r = c.Segna("domani alle 10 ho il dentista");
        Assert.EndsWith("Ti serve altro?", r.Testo);
        Assert.True(c.AspettaRisposta);
        r = c.Ascolta(risposta);
        Assert.Equal(Azione.Dormi, r.Azione);
        Assert.False(c.AspettaRisposta);
    }

    /// <summary>La conversazione la chiudono solo no / basta / a posto / grazie: "ok" e "va bene" da soli non lo mandano piu'
    /// a dormire, sono un si' come gli altri ("Dimmi!").</summary>
    [Theory]
    [InlineData("ok")] [InlineData("va bene")]
    public void TiServeAltro_OkEVaBene_SonoUnSi(string risposta)
    {
        var r = c.Segna("domani alle 10 ho il dentista");
        Assert.EndsWith("Ti serve altro?", r.Testo);
        r = c.Ascolta(risposta);
        Assert.Equal("Dimmi!", r.Testo);
        Assert.NotEqual(Azione.Dormi, r.Azione);
    }

    [Fact]
    public void TiServeAltro_Si_Ascolta()
    {
        c.Segna("domani alle 10 ho il dentista");
        var r = c.Ascolta("sì");
        Assert.Equal("Dimmi!", r.Testo);
    }

    [Fact]
    public void TiServeAltro_NuovaRichiesta()
    {
        c.Segna("domani alle 10 ho il dentista");
        var r = c.Segna("e giovedì alle 4 ho il barbiere", parte: "di pomeriggio");
        Assert.StartsWith("Ok!", r.Testo);
        Assert.Equal(2, arch.Tutti().Count);
    }

    [Theory]
    [InlineData("vai a dormire")] [InlineData("dormi pure")] [InlineData("riposati")]
    public void VaiADormire(string f) => Assert.Equal(Azione.Dormi, c.Ascolta(f).Azione);

    [Theory]
    [InlineData("ho fatto")] [InlineData("fatto")] [InlineData("ok")] [InlineData("va bene grazie")] [InlineData("sì grazie")] [InlineData("apposto")]
    public void Promemoria_ConfermatoDa(string f)
    {
        var a = arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = Ora.AddMinutes(20), PreavvisoMin = 30 });
        a.Avvisato = true; arch.Salva(a);
        var r = c.Ascolta(f);
        Assert.StartsWith("Bravo!", r.Testo);
        Assert.Equal(Azione.Dormi, r.Azione);
    }

    [Fact]
    public void GrazieDaSolo_NonConferma()
    {
        var a = arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = Ora.AddMinutes(20), PreavvisoMin = 30 });
        a.Avvisato = true; arch.Salva(a);
        var r = c.Ascolta("grazie");
        Assert.DoesNotContain("Bravo", r.Testo);
        Assert.Single(arch.NonConfermati(Ora));
    }

    [Fact]
    public void FrasiNaturali_Dentista()
    {
        var r = c.Ascolta("domani dentista");
        Assert.Equal("A che ora devi andare dal dentista?", r.Testo);
        r = c.Ascolta("12");
        Assert.Equal("Domani a mezzogiorno devi andare dal dentista: giusto?", r.Testo);
        r = c.Ascolta("sì");
        Assert.StartsWith("Ok! Domani a mezzogiorno devi andare dal dentista.", r.Testo);
        Assert.Equal("Ricordati che tra mezz'ora devi andare dal dentista!", c.TestoPromemoria(arch.Tutti()[0], new DateTime(2026, 12, 16, 11, 30, 0)));
    }

    [Fact]
    public void FrasiNaturali_Verbo()
    {
        var r = c.Ascolta("domani pagare il bollo");
        Assert.Equal("A che ora devi pagare il bollo?", r.Testo);
    }

    [Fact]
    public void Sposta()
    {
        c.Segna("domani alle 10 ho il dentista");
        var r = c.Ascolta("sposta il dentista a venerdì alle 11");
        Assert.StartsWith("Sposto il dentista a venerdì 18 dicembre alle 11?", r.Testo);
        r = c.Ascolta("sì");
        Assert.Equal(new DateTime(2026, 12, 18, 11, 0, 0), Assert.Single(arch.Tutti()).Inizio);
    }

    [Fact]
    public void SalutoMattino()
    {
        arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = Ora.AddHours(3), PreavvisoMin = 30 });
        var r = c.SalutoMattino()!;
        Assert.StartsWith("Buongiorno umano", r.Testo);
        r = c.Ascolta("sì");
        Assert.Contains("dal dentista", r.Testo);
        Assert.True(c.MattinoFatto(DateOnly.FromDateTime(Ora)));
    }

    [Fact]
    public void AcheOraEIlDentista()
    {
        c.Segna("domani alle 10 ho il dentista"); c.NessunaRisposta();
        var r = c.Ascolta("a che ora è il dentista?");
        Assert.StartsWith("Domani alle 10 devi andare dal dentista.", r.Testo);
    }
}
