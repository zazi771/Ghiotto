using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>Il motore di ricerca finto: risponde a seconda delle parole e si segna cosa gli chiedono.</summary>
sealed class ComputerFinto : ICercaFile
{
    public readonly List<string> Chiesti = new(), Aperti = new(), Filtri = new();
    public string Filtro { get; set; } = "";
    public bool Spento;
    public bool Tollerante;      // come il motore vero: trova "Bolletta" anche scrivendo "boleta"
    static FileTrovato F(string nome, string cartella, int punti) => new("file", nome, cartella + "\\" + nome, cartella, new DateTime(2026, 11, 20), cartella + "\\" + nome, Punti: punti);
    static FileTrovato A(string nome, string apri, string tipo = "app") => new(tipo, nome, apri, "", null, apri, Punti: 300);

    public RisultatoFile? Cerca(string testo, int max = 20)
    {
        Chiesti.Add(testo); Filtri.Add(Filtro);
        if (Spento) return null;
        var t = Testo.Normalizza(testo);
        var v = new List<FileTrovato>();
        if (t.Contains("word")) v.Add(A("Word", "shell:AppsFolder\\WINWORD"));
        else if (t.Contains("wifi")) v.Add(A("Wi-Fi", "ms-settings:network-wifi", "impostazione"));
        else if (t.Contains("230")) v.Add(new("conto", "2760", "", "", null, ""));
        else if (t.Contains("natale")) { v.Add(F("IMG_20251225_1.jpg", @"C:\Users\Mario\Pictures\Natale 2025", 150)); v.Add(F("IMG_20251225_2.jpg", @"C:\Users\Mario\Pictures\Natale 2025", 150)); v.Add(F("IMG_20251225_3.jpg", @"C:\Users\Mario\Pictures\Natale 2025", 150)); }
        else if (t.Contains("analisi") || t.Contains("referto")) v.Add(F("Referto emocromo.pdf", @"C:\Users\Mario\Documents\Salute", 200));
        else if (t.Contains("bolletta") || Tollerante && t.Contains("boleta")) { v.Add(F("Bolletta Enel luce novembre 2026.pdf", @"C:\Users\Mario\Documents\Bollette", 250)); v.Add(F("Bolletta Enel luce ottobre 2026.pdf", @"C:\Users\Mario\Documents\Bollette", 150)); }
        return new(v, "", true);
    }

    public void Aperto(string percorso) => Aperti.Add(percorso);
}

public class CercaFileTests
{
    static (Simulatore s, ComputerFinto pc) Nuovo()
    {
        var s = new Simulatore();
        var pc = new ComputerFinto();
        s.Cervello.Computer = pc;
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        return (s, pc);
    }

    [Theory]
    [InlineData("apri word")]
    [InlineData("apri Word per favore")]
    [InlineData("avvia word")]
    [InlineData("fammi partire word")]
    public void ApriUnProgramma_SiApreSubito(string frase)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, " + frase, wake: true);
            Assert.StartsWith("Apro Word.", s.UltimaRisposta);
            Assert.Contains(s.Azioni, a => a.Azione == Azione.Apri && a.Dato == "shell:AppsFolder\\WINWORD");
            Assert.Single(pc.Aperti);
        }
    }

    [Theory]
    [InlineData("impostazioni del wifi")]
    [InlineData("non va il wifi")]
    public void ImpostazioniDiWindows_SenzaApri_SiMostranoENonSiAprono(string frase)
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, " + frase, wake: true);
            Assert.DoesNotContain(s.Azioni, a => a.Azione == Azione.Apri);
            Assert.Contains(s.Azioni, a => a.File is { Count: > 0 });
        }
    }

    [Theory]
    [InlineData("apri le impostazioni del wifi")]
    public void ImpostazioniDiWindows(string frase)
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, " + frase, wake: true);
            Assert.Contains(s.Azioni, a => a.Azione == Azione.Apri && a.Dato == "ms-settings:network-wifi");
        }
    }

    [Fact]
    public void ApriLeImpostazioni_DaSole_SonoQuelleDiGhiotto()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, apri le impostazioni", wake: true);
            Assert.True(s.UltimaRisposta.StartsWith("Ecco le impostazioni."), s.UltimaRisposta);
            Assert.Empty(pc.Chiesti);
        }
    }

    [Theory]
    [InlineData("le foto di natale")]
    [InlineData("fammi vedere le foto di natale")]
    [InlineData("trovami le foto di natale")]
    public void TanteCose_LaListaEPoiSi(string frase)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, " + frase, wake: true);
            Assert.Contains("Ho trovato 3 cose", s.UltimaRisposta);
            // con piu' risultati non c'e' nessuna domanda, nemmeno nascosta: a voce dice solo la frase corta
            Assert.DoesNotContain("Vuoi che la apra?", s.UltimaRisposta);
            Assert.Equal("Ho trovato i seguenti risultati.", s.Azioni[^1].Voce);
            Assert.False(s.Cervello.AspettaRisposta);
            Assert.Contains(s.Azioni, a => a.File is { Count: 3 });
            // un "si'" da solo non apre la prima: tornato a dormire (30 secondi di silenzio) senza nome non lo ascolta nemmeno,
            // col nome chiede quale (PD-3: prima col nome era un si' senza domanda, "Ok! Ti serve altro?").
            // (ASCOLTO-30: finche' e' in piedi il si' senza nome lo sente e chiede quale, vedi RevSiDavantiAllElencoTests)
            s.Passano(31);
            Assert.True(s.Dorme && s.Nascosto, s.ToString());
            int detto = s.Detto.Count;
            s.Dice("sì", wake: false);
            Assert.Equal(detto, s.Detto.Count);
            s.Dice("Ghiotto, sì", wake: true);
            Assert.Equal("Quale? Dimmi il numero.", s.UltimaRisposta);
            Assert.DoesNotContain(s.Azioni, a => a.Azione == Azione.Apri);
            Assert.Empty(pc.Aperti);
        }
    }

    [Theory]
    [InlineData("apri la seconda", "IMG_20251225_2.jpg")]
    [InlineData("la terza", "IMG_20251225_3.jpg")]
    [InlineData("l'ultima", "IMG_20251225_3.jpg")]
    public void TanteCose_SceglieQuale(string scelta, string file)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, le foto di natale", wake: true);
            // dopo l'elenco non c'e' una domanda aperta: tornato a dormire (30 secondi di silenzio) senza il nome non ascolta
            // (la regola del nome), col nome sceglie. (ASCOLTO-30: finche' e' in piedi sceglie anche senza il nome)
            s.Passano(31);
            Assert.True(s.Dorme && s.Nascosto, s.ToString());
            s.Dice(scelta, wake: false);
            Assert.Empty(pc.Aperti);
            s.Dice("Ghiotto, " + scelta, wake: true);
            Assert.Contains(s.Azioni, a => a.Azione == Azione.Apri && a.Dato!.EndsWith(file));
            Assert.Single(pc.Aperti);
        }
    }

    [Fact]
    public void ApriConUnRisultatoNetto_SiApreSubito()
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, apri la bolletta della luce", wake: true);
            Assert.StartsWith("Ecco \"Bolletta Enel luce novembre 2026\", nella cartella Bollette.", s.UltimaRisposta);
            Assert.Contains(s.Azioni, a => a.Azione == Azione.Apri && a.Dato!.EndsWith("novembre 2026.pdf"));
        }
    }

    [Fact]
    public void ScrittoNellaBarra_AncheSenzaCerca_CercaNelComputer()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Scrive("bolletta luce");           // scritto, non e' un comando: si cerca anche senza "cerca"
            Assert.Contains("Bolletta Enel luce novembre 2026", s.UltimaRisposta);
            s.Scrive("cerca bolletta luce");
            Assert.Contains("Bolletta Enel luce novembre 2026", s.UltimaRisposta);
            s.Scrive("trovami la bolletta della luce");
            Assert.Contains("Bolletta Enel luce novembre 2026", s.UltimaRisposta);
        }
    }

    /// <summary>Un comando scritto o capito male NON deve diventare una ricerca nel computer: si richiede.</summary>
    [Theory]
    [InlineData("aggiugni appuntamento domani alle 12")]
    [InlineData("apuntamento bolletta")]
    [InlineData("ricordami la bolletta")]
    [InlineData("bolletta domani")]
    [InlineData("bolletta alle 5")]
    [InlineData("cancela la bolletta")]
    [InlineData("la mail della bolletta luce")]
    [InlineData("il 16 bolletta")]
    public void ComandoCapitoMale_NonCercaNelComputer(string frase)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Scrive(frase);
            Assert.DoesNotContain(s.Azioni, a => a.Azione == Azione.Apri);
            Assert.DoesNotContain(s.Azioni, a => a.File != null);
        }
    }

    /// <summary>Scritto nella barra senza "cerca": se nel computer c'e', si mostra; se non c'e' niente, si richiede.</summary>
    [Fact]
    public void ScrittoSenzaCerca_SeNonTrovaNiente_Richiede()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Scrive("xyzqwk");
            Assert.NotEmpty(pc.Chiesti);
            Assert.DoesNotContain(s.Azioni, a => a.File != null);
        }
    }

    /// <summary>Un tasto acceso sotto la barra (Foto, Video...): quello che si scrive e' una ricerca li', anche se sembra un comando.</summary>
    [Theory]
    [InlineData("foto", "natale")]
    [InlineData("file", "bolletta domani")]
    [InlineData("cartelle", "bolletta")]
    public void TastoFiltroAcceso_LoScrittoSiCercaLi(string filtro, string frase)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Cervello.FiltroCerca = filtro;
            s.Scrive(frase);
            Assert.Single(pc.Chiesti);
            Assert.Equal(filtro, pc.Filtri[0]);
            Assert.Equal("", pc.Filtro);          // dopo la ricerca il motore torna a cercare dappertutto
            s.Cervello.FiltroCerca = "";
            s.Scrive("cerca bolletta luce");
            Assert.Equal("", pc.Filtri[^1]);
        }
    }

    [Fact]
    public void TastoEmailAcceso_LoScrittoSiCercaNellePosta()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Cervello.FiltroCerca = "email";
            s.Scrive("bolletta");
            Assert.Empty(pc.Chiesti);
            Assert.Contains("mail", s.UltimaRisposta);
        }
    }

    [Theory]
    [InlineData(0)]   // nascosto a mano (Alt+Spazio)
    [InlineData(1)]   // nascosto a mano e richiamato (Alt+Spazio di nuovo): ricompare e saluta
    [InlineData(2)]   // "basta": si nasconde da solo
    public void SparitoIlGatto_IlTastoFiltroNonRifaLaRicercaDiPrima(int come)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Scrive("ospedale");
            var prima = pc.Chiesti.Count;
            if (come == 0) s.Conv.Nascosto();
            else if (come == 1) { s.Conv.Nascosto(); s.Conv.Richiamato().Wait(); s.Conv.Finito().Wait(); }
            else { s.Scrive("basta"); s.Conv.Finito().Wait(); }
            s.Cervello.FiltroCerca = "foto";
            s.Conv.FiltroCambiato().Wait(); s.Conv.Finito().Wait();
            Assert.Equal(prima, pc.Chiesti.Count);
        }
    }

    [Fact]
    public void RicercaCheNonTrovaNiente_TogliLElencoDiPrima()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, cerca la bolletta", wake: true);
            Assert.Equal(0, s.RisultatiNascosti);
            s.Dice("Ehi Ghiotto, cerca zzzqqq", wake: true);
            Assert.True(s.RisultatiNascosti >= 1);
        }
    }

    // ---- la sua voce risentita dal microfono non deve far partire altre ricerche (cerca, parla, si risente, ricerca...)
    [Theory]
    [InlineData("o trovato tre imeil le vedi qui acanto la piu resente e di giovedi")]   // quasi tutte parole sue, capite male
    [InlineData("se voi che restringa il campo dimi mittente destinatario")]
    [InlineData("destinatario o data indicativa")]
    public void LaSuaVoceRisentitaDopoLeMail_NonRicerca(string eco)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
            int mail = s.Posta.Cercate.Count, detto = s.Detto.Count;
            s.Dice(eco, wake: false);
            Assert.Equal(mail, s.Posta.Cercate.Count);
            Assert.Empty(pc.Chiesti);
            Assert.Equal(detto, s.Detto.Count);                 // e non dice niente
            s.Passano(6);
            s.Dice("di novembre", wake: false);                 // la risposta vera vale ancora
            Assert.True(s.Detto.Count > detto);                // (qui chiede "Di che anno?")
        }
    }

    [Fact]
    public void CodaStorpiataMentreParlava_NonDiventaUnaRicerca()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.MentreParla(dice => "bolleta enel luce novembre vuoi che la abra olmeda stanza");
            s.Dice("Ehi Ghiotto, cerca la bolletta", wake: true);
            Assert.Single(pc.Chiesti);
            Assert.Empty(s.Posta.Cercate);
        }
    }

    [Fact]
    public void TastoFiltroAcceso_ScrittoCheNonTrova_DiceDove()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Cervello.FiltroCerca = "foto";
            s.Scrive("ospedale");
            Assert.Contains("Non ho trovato niente tra le foto", s.UltimaRisposta);
        }
    }

    [Theory]
    [InlineData("app", "Domani appuntamento dentista 12")]
    [InlineData("foto", "metti il dentista domani alle 12")]
    [InlineData("email", "segna la visita dal dentista domani alle 12")]
    [InlineData("file", "che impegni ho domani")]
    [InlineData("video", "grazie")]
    public void TastoFiltroAcceso_UnComandoVeroRestaUnComando(string filtro, string frase)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Cervello.Classificatore = null;      // qui conta la frase vera, non il classificatore finto di queste prove
            s.Cervello.FiltroCerca = filtro;
            s.Scrive(frase);
            Assert.Empty(pc.Chiesti);
            Assert.Empty(s.Posta.Cercate);
            Assert.DoesNotContain("Non ho trovato", s.UltimaRisposta);
            if (frase.Contains("dentista")) { s.Scrive("sì"); Assert.Contains(s.Arch.Tra(s.Adesso, s.Adesso.AddDays(3)), x => x.Titolo.ToLowerInvariant().Contains("dentista")); }
        }
    }

    [Fact]
    public void TastoFiltroAcceso_AVoceNonCambiaNiente()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Cervello.FiltroCerca = "foto";
            s.Dice("Ehi Ghiotto, che impegni ho domani", wake: true);
            Assert.Empty(pc.Chiesti);
        }
    }

    [Fact]
    public void DettoAVoceSenzaVerbo_NonCercaNelComputer()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, bolletta luce", wake: true);
            Assert.Empty(pc.Chiesti);
        }
    }

    [Fact]
    public void SentitoSenzaNome_NonCercaNelComputer()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            // la TV dice "bolletta luce": niente ricerca, niente risposta
            s.Dice("bolletta luce", wake: false);
            Assert.Empty(pc.Chiesti);
        }
    }

    [Fact]
    public void Conto()
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, quanto fa 230 per 12", wake: true);
            Assert.StartsWith("Fa 2760.", s.UltimaRisposta);
        }
    }

    [Fact]
    public void NienteTrovato_LoDice()
    {
        var (s, _) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, apri il file della pizzeria", wake: true);
            Assert.StartsWith("Non ho trovato niente nel computer.", s.UltimaRisposta);
        }
    }

    [Fact]
    public void MotoreSpento_NonSiBlocca()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            pc.Spento = true;
            s.Dice("Ehi Ghiotto, apri word", wake: true);
            Assert.StartsWith("La ricerca nel computer non mi risponde.", s.UltimaRisposta);
        }
    }

    [Fact]
    public void DoveHoMesso_PrimaLeNotePoiIlComputer()
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            // una cosa detta a Ghiotto: risponde con la nota
            s.Dice("Ehi Ghiotto, segna che gli occhiali li ho messi sul comodino", wake: true);
            s.Dice("Ehi Ghiotto, dove ho messo gli occhiali", wake: true);
            Assert.Contains("comodino", s.UltimaRisposta);
            // una cosa mai detta: la cerca nel computer
            s.Dice("Ehi Ghiotto, dove ho messo la bolletta della luce", wake: true);
            Assert.Contains("Bolletta Enel luce novembre 2026", s.UltimaRisposta);
        }
    }

    [Theory]
    [InlineData("cerca le mail di paypal")]
    [InlineData("apri la mail")]
    [InlineData("apri la seconda")]
    [InlineData("aggiungi un appuntamento domani alle 10")]
    [InlineData("apri il calendario")]
    [InlineData("apri la posta")]
    public void LeCoseDiGhiotto_NonVannoNelComputer(string frase)
    {
        Assert.False(Interprete.DiceFile(Testo.Normalizza(frase)), frase);
    }

    [Theory]
    [InlineData("apri excel")]
    [InlineData("dove ho messo il pdf della banca")]
    [InlineData("le foto del matrimonio")]
    [InlineData("la cartella delle bollette")]
    [InlineData("trovami il file del contratto")]
    [InlineData("collega le cuffie bluetooth")]
    [InlineData("apri il cestino")]
    [InlineData("quanto fa 15 per 4")]
    [InlineData("dov'è finito il documento che ho scaricato ieri")]
    public void CoseDelComputer(string frase)
    {
        Assert.True(Interprete.DiceFile(Testo.Normalizza(frase)), frase);
    }

    /// <summary>Il tempo detto ("le ultime", "di marzo", "dell'anno scorso") arriva intero al motore, che lo capisce lui.</summary>
    [Theory]
    [InlineData("cerca le ultime analisi del sangue", "ultime")]
    [InlineData("trovami l'ultimo referto", "ultimo")]
    [InlineData("cerca le analisi del sangue di marzo", "marzo")]
    [InlineData("cerca le analisi dell'anno scorso", "anno scorso")]
    [InlineData("trova le analisi di due mesi fa", "due mesi fa")]
    [InlineData("dove ho messo le analisi del sangue di ottobre", "ottobre")]
    [InlineData("trova le foto di natale dell'anno scorso", "anno scorso")]
    public void CercaColTempo_IlTempoArrivaAlMotore(string frase, string tempo)
    {
        var (s, pc) = Nuovo();
        using (s)
        {
            s.Dice("Ehi Ghiotto, " + frase, wake: true);
            Assert.Contains(pc.Chiesti, q => Testo.Normalizza(q).Contains(Testo.Normalizza(tempo)));
            Assert.DoesNotContain("appuntament", s.UltimaRisposta);
            Assert.True(s.UltimaRisposta.Contains("Referto emocromo") || s.UltimaRisposta.Contains("Natale"), s.UltimaRisposta);
        }
    }
}
