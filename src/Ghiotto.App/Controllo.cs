using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Ghiotto.Core;

namespace Ghiotto.App;

/// <summary>
/// Il "direttore": collega orecchie/voce (motore Python), cervello (Ghiotto.Core), animazioni, promemoria e finestre.
/// Tutto gira sul thread dell'interfaccia; le cose lente (sintesi, posta, calendari) in sottofondo.
/// </summary>
sealed class Controllo : IDisposable, IScena
{
    readonly Impostazioni imp;
    readonly Archivio arch;
    readonly Cervello cervello;
    readonly Sveglia sveglia;
    readonly Fotogrammi foto;
    readonly Audio audio = new();
    readonly Voce voce = new();
    readonly Regista regista;
    readonly GattoWindow gatto;
    readonly CalendarioPillola pillola = new();
    readonly ListaMail listaMail = new();
    Appunti? appunti;
    readonly CercaComputer computer = new();
    readonly UsatiDiRecente usati = new();
    TastoGlobale? tastoGatto;
    readonly Vassoio vassoio;
    readonly Integrazioni integrazioni;
    readonly Conversazione conv;
    readonly DispatcherTimer orologio = new() { Interval = TimeSpan.FromSeconds(10) };
    readonly DispatcherTimer secondo = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly Dispatcher ui = Application.Current.Dispatcher;
    CalendarioGrande? finCal;

    public Controllo()
    {
        imp = Impostazioni.Carica(Percorsi.Impostazioni);
        audio.Volume = (float)Math.Clamp(imp.Volume, 0, 1);
        arch = new Archivio(Percorsi.Archivio);
        if (imp.Corretta)
        {
            int n = arch.SistemaPreavvisi(imp.PreavvisoMin, DateTime.Now);
            Percorsi.Scrivi($"preavviso sistemato: {imp.PreavvisoMin} min, appuntamenti corretti: {n}");
        }
        Correzioni.CaricaFile(Path.Combine(Percorsi.Dati, "correzioni.txt"));
        integrazioni = new Integrazioni(arch, imp, ui);
        cervello = new Cervello(arch, imp, integrazioni.Posta);
        if (computer.Disponibile) cervello.Computer = computer;
        else Percorsi.Scrivi("cerca: ghiotto_cerca.exe non c'e', niente ricerca nel computer");
        sveglia = new Sveglia(arch, imp, cervello);
        foto = new Fotogrammi(Percorsi.Gatto);
        gatto = new GattoWindow(foto, imp);
        regista = new Regista(foto, audio, q => gatto.Mostra(q));
        conv = new Conversazione(cervello, arch, imp, this);
        // quello che si scrive nella barra non finisce nel registro: da qui in poi OGNI riga (posta, motore di ricerca, voce, errori)
        // passa dal filtro della conversazione, che sa quali parole sono state scritte da poco
        Percorsi.Riserbo = conv.PerIlRegistro;
        // il cervello pensa fuori dal filo della finestra (una ricerca nel computer o nella posta puo' durare un paio di secondi):
        // la finestra non si blocca, e la conversazione riprende qui appena ha finito
        conv.PensaFuori(a => ui.BeginInvoke(a));
        sveglia.Occupato = () => conv.Parlando;      // l'avviso dell'accensione non parte mentre sta gia' parlando
        // l'avviso dei giorni prima non si mette in mezzo a una conversazione: parte quando hanno finito
        sveglia.Impegnato = () => conv.InPiedi || conv.InAttesaDiRisposta || gatto.StaScrivendoTesto;
        vassoio = new Vassoio();

        // ---- finestra del gatto
        gatto.Cliccato += () => _ = conv.Saluta();
        gatto.ApriImpostazioni += ApriImpostazioni;
        gatto.VenutoDavanti += pillola.Davanti;
        gatto.VenutoDavanti += listaMail.Davanti;
        gatto.Scritto += t => _ = conv.Scritto(t);   // scrivere lo interrompe sempre
        gatto.Battuto += conv.Ricomparso;            // ogni tasto nella casella rimanda il sonno: non sparisce mentre si scrive
        // mentre scrive: propone la cosa usata di recente che comincia cosi' ("v" → VLC); non quando Ghiotto aspetta una risposta ne' per un comando vero
        gatto.MentreScrive += t => MentreScrive(t);
        gatto.BarraSvuotata += () => giroScrive++;   // barra svuotata perche' dorme o e' nascosto: una ricerca "mentre scrive" ancora in giro non fa comparire niente
        gatto.PropostaScelta += (nome, apri) => { CercaComputer.Apri(apri); usati.Aperta(nome, apri); };
        // ---- vassoio (icona vicino all'orologio)
        vassoio.Mostra += () => { Richiama(); imp.Salva(); };
        vassoio.Impostazioni += ApriImpostazioni;
        vassoio.Calendario += ApriCalendario;
        vassoio.Esci += () => Application.Current.Shutdown();
        listaMail.BarraHaLaTastiera = () => gatto.HaLaTastiera;      // l'anteprima di un documento prende la tastiera: quando si chiude
        listaMail.TastieraAllaBarra = gatto.RiprendiTastiera;        // torna alla barra, se il papa' stava scrivendo li'
        listaMail.CosaAperta += p => computer.Aperto(p);
        listaMail.CosaAperta += _ => conv.Interrompi();     // scelto dall'elenco mentre lo leggeva: smette subito di leggere
        listaMail.CosaAperta += p => { if (File.Exists(p) || Directory.Exists(p)) usati.Aperta(Path.GetFileName(p.TrimEnd('\\')), p); };
        // un appuntamento scelto dall'elenco (tasto Calendario): si vede il calendario a quel giorno, con l'appuntamento evidenziato
        listaMail.AppuntamentoScelto += a => { conv.Interrompi(); MostraCalendario(DateOnly.FromDateTime(a.Inizio), a.Id, false); };
        // ---- Alt+Spazio: Ghiotto appare con la barra pronta a scrivere (comandi e ricerca nel computer) e, ripremuto, sparisce. Subito: niente animazioni ne' salvataggi prima.
        if (!string.IsNullOrWhiteSpace(imp.TastoGatto))
        {
            try { tastoGatto = new TastoGlobale(imp.TastoGatto); tastoGatto.Premuto += AlternaGatto; }
            catch (Exception e) { Percorsi.Scrivi("tasto gatto: " + e.Message); }
        }
        // ---- voce
        voce.Sentito += (t, wake, eco) => ui.BeginInvoke(() => conv.Sentito(t, wake, eco));
        // (la conversazione segna quando la frase e' cominciata: se comincia prima che scadano i 30 secondi di silenzio dopo i
        // quali torna a dormire, la sente fino in fondo)
        voce.InizioVoce += () => ui.BeginInvoke(() => { conv.InizioVoce(); if (imp.GattoVisibile && conv.ModoComando) gatto.Ascolto(); });
        voce.FineAttesa += () => ui.BeginInvoke(conv.SilenzioDopoDomanda);
        // (appena sente, o forse sente, il nome: tra poco rispondera', e l'uscita audio comincia a svegliarsi)
        voce.ForseNome += () => ui.BeginInvoke(() => { audio.Scalda(); conv.ForseNome(); });
        voce.Parziale += (t, wake) => ui.BeginInvoke(() =>
        {   // le parole compaiono nella barra mentre parla (solo se poi la frase verra' ascoltata)
            if (wake) audio.Scalda();
            if (conv.Parlando || !imp.GattoVisibile) return;
            if (conv.AscoltaTutto(wake)) gatto.Dettato(Frasi.Maiuscola(Interprete.SenzaAttivazione(t)) + "…");
        });
        cervello.Classificatore = voce.Classifica;
        computer.Senso = voce.Senso; computer.ElencoPronto += voce.SensoElenco;
        // il tasto acceso sotto la barra (cambia al suo turno: mai mentre il cervello cerca).
        // Con una parola scritta nella barra e non ancora mandata, il tasto vale SUBITO per quella parola, senza Invio: l'elenco
        // provvisorio si rifa' con il tasto nuovo (acceso, spento o cambiato), in silenzio, e la ricerca di prima non si rifa'.
        // Con la barra vuota non c'e' niente da cercare: il tasto cambia, la ricerca di prima NON si rifa' (nemmeno spegnendolo),
        // e se si e' acceso Ghiotto avvisa che non c'e' scritto niente (chiesto dall'utente).
        gatto.FiltroCambiato += f =>
        {
            var t = gatto.TestoInBarra;
            _ = conv.FiltroCambiato(f, barraVuota: t.Length == 0);
            if (t.Length > 0) MentreScrive(t);
        };
        // ---- le cose copiate (solo in memoria, niente password): il tasto "Appunti" apre la striscia con le anteprime
        try
        {
            appunti = new Appunti();
            var striscia = new AppuntiFinestra(appunti);
            gatto.PremeAppunti += striscia.Premuto;
            gatto.ApriAppunti += striscia.Alterna;
        }
        catch (Exception e) { Percorsi.Scrivi("appunti: " + e.Message); }
        // ---- la rotella con la percentuale: la prima volta meta' e' la lettura dei dischi e meta' la lettura dei documenti;
        //      le volte dopo si vede solo se ci sono tanti documenti nuovi da leggere
        bool primaLettura = false;
        var spegniRotella = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        spegniRotella.Tick += (_, _) => { spegniRotella.Stop(); primaLettura = false; gatto.Indicizzazione(null); };
        computer.Lettura += (letti, attesi, prima) => ui.BeginInvoke(() =>
        {
            if (!prima && !primaLettura) return;
            primaLettura = true;
            gatto.Indicizzazione(Math.Min(48, 50.0 * letti / Math.Max(1, attesi)));
        });
        computer.LetturaFinita += () => ui.BeginInvoke(() =>
        {   // se il modello del senso non c'e', dopo un po' la rotella sparisce da sola
            if (primaLettura) { gatto.Indicizzazione(50); spegniRotella.Stop(); spegniRotella.Start(); }
        });
        voce.SensoProgresso += (fatti, daFare) => ui.BeginInvoke(() =>
        {
            spegniRotella.Stop();
            if (fatti < 0 || daFare <= 0) { primaLettura = false; gatto.Indicizzazione(null); return; }
            if (!primaLettura && daFare < 300) return;
            double inizio = primaLettura ? 50 : 0;
            gatto.Indicizzazione(inizio + (100 - inizio) * fatti / daFare);
        });
        voce.Stato += s => ui.BeginInvoke(() => gatto.Stato(s));
        // ---- calendari esterni
        integrazioni.Cambiato += () => ui.BeginInvoke(() => finCal?.Disegna());
        cervello.CalendarioCambiato += () => ui.BeginInvoke(integrazioni.SincronizzaPresto);   // (il cervello pensa su un altro filo: il timer si tocca da qui)

        orologio.Tick += (_, _) => Tick();
        // (finche' il gatto e' in piedi, parla o bussa, l'uscita audio resta sveglia: la frase si sente dalla prima sillaba, vedi
        // Audio.Scalda. Quando dorme o e' nascosto no: un suono sempre acceso terrebbe sveglio anche il computer)
        secondo.Tick += (_, _) =>
        {
            conv.Tick();
            if (imp.GattoVisibile && gatto.IsVisible && (conv.InPiedi || conv.Parlando || conv.PromemoriaInCorso)) audio.Scalda();
        };
    }

    /// <summary>Aperto con l'icona: il gatto si vede sempre, anche se prima era stato nascosto.</summary>
    public void MostraGatto() { Richiama(); imp.Salva(); Percorsi.Scrivi("aperto con l'icona: il gatto ricompare"); }

    public void Avvia(bool mostra = false)
    {
        if (mostra && !imp.GattoVisibile) { imp.GattoVisibile = true; imp.Salva(); }
        acceso = DateTime.Now;
        foto.Precarica("dorme"); foto.Precarica("pisolino");
        // all'accensione dorme con la bolla (la voce ci mette un po' a caricarsi); appena e' pronta si alza da solo e dice "Eccomi" o gli impegni
        if (imp.GattoVisibile) { regista.DormiSubito(); gatto.Show(); }
        vassoio.Visibile(true);
        voce.Avvia();
        orologio.Start();
        secondo.Start();
        integrazioni.Avvia();
        // frasi fisse: il motore le prepara in anticipo (cache), cosi' le risposte comuni sono istantanee
        _ = Task.Run(async () =>
        {
            for (int i = 0; i < 120 && !voce.Pronta; i++) await Task.Delay(1000);
            _ = ui.BeginInvoke(Tick);   // appena ha la voce: il saluto (o gli impegni di oggi) senza aspettare il giro dopo
            voce.Prepara(FrasiFisse);
            // (la frase dell'elenco trovato e la domanda "aggiungo o cerco?": pronte, cosi' le dice subito)
            voce.Prepara(new[] { Cervello.FraseTrovati(), Cervello.DomandaAggiungoOCerco });
            voce.Prepara(arch.Tra(DateTime.Now, DateTime.Now.AddDays(3)).Select(a => cervello.TestoPromemoria(a, a.OraPromemoria)));
            // (l'avviso dei giorni prima, che ridice ogni due minuti finche' non gli rispondono)
            if (cervello.TestoPreavviso(DateTime.Now) is string avviso) voce.Prepara(new[] { avviso });
        });
        Avvio.Imposta(imp.AvvioAutomatico);
        // all'accensione: se oggi ci sono impegni il gatto si alza subito e saluta
        _ = Task.Delay(2500).ContinueWith(_ => ui.BeginInvoke(Tick));
        Percorsi.Scrivi("Ghiotto avviato");
    }

    static readonly string[] FrasiFisse =
    {
        Conversazione.FraseRipetiPromemoria,
        "Scusa, non ho capito. Me lo ripeti?", "Dimmi!", "Eccomi, dimmi pure.", "Sono qui!", "Bravo! Allora a dopo!",
        "Va bene.", "Ok!", "Fatto, l'ho cancellato.", "Va bene, lo lascio.", "Ecco qua.", "Eccomi!",
        "Va bene, mi nascondo. Se mi cerchi, sono vicino all'orologio.", "Oggi non hai impegni.", "Domani non hai impegni.",
        "Ti serve altro?", "Va bene, a dopo!", "Prego!",
        "Va bene, te lo richiedo tra un paio di minuti.", "Va bene, lascio stare.", "Vuoi che te li mandi su WhatsApp?",
        "Buongiorno umano, hai degli impegni oggi, e sarà meglio tu li adempia: le scatolette di cibo non si pagano da sole. Sei pronto a sentirli?",
        "Buon pomeriggio umano, hai degli impegni oggi, e sarà meglio tu li adempia: le scatolette di cibo non si pagano da sole. Sei pronto a sentirli?",
        "Buonasera umano, hai degli impegni oggi, e sarà meglio tu li adempia: le scatolette di cibo non si pagano da sole. Sei pronto a sentirli?",
    };

    // ================================================================ la scena (cio' che la conversazione chiede a Windows)
    // Tutte le decisioni (eco, nome, risposte, quando dormire) sono in Ghiotto.Core.Conversazione: qui solo voce, animazioni, finestre.

    async Task IScena.Dire(string testo, bool confuso, string? parlato, CancellationToken stop)
    {
        audio.Scalda();                                                 // l'uscita audio si sveglia mentre prepara la frase e si alza
        gatto.Attivo(true);
        // nel fumetto compare quello che dice (dopo una ricerca: solo "Ho trovato i seguenti risultati."); il promemoria ripetuto resta scritto intero
        gatto.RigaDiGhiotto(parlato != null && parlato != Conversazione.FraseRipetiPromemoria ? parlato : testo);
        var pezzi = voce.Parla(parlato ?? testo);                       // parte subito, intanto si sveglia
        // "nasconditi" segna gia' il gatto come nascosto, ma e' ancora sullo schermo: prima si alza e lo dice
        bool visibile = imp.GattoVisibile || gatto.IsVisible;
        if (visibile) await regista.Sveglia();
        var lettore = await pezzi;
        bool pronto = lettore != null && await AspettaPrimoPezzo(lettore, stop);
        // interrotto (ha scritto, premuto un filtro, detto "stop") prima ancora che partisse l'audio: la frase vecchia non si dice piu'
        if (stop.IsCancellationRequested) return;
        if (lettore == null || !pronto)
        {   // motore voce non disponibile: il testo e' gia' scritto nel riquadro (MAI la voce di Windows)
            // (senza la frase: se risponde a qualcosa di scritto nella barra puo' ripeterne le parole; a voce c'e' gia' la riga "GHIOTTO:")
            Percorsi.Scrivi($"voce non disponibile: la frase ({testo.Length} caratteri) resta solo scritta nel fumetto");
            try { await Task.Delay(1500 + testo.Length * 40, stop); } catch (OperationCanceledException) { }
            return;
        }
        var flusso = new FlussoVoce();
        _ = Task.Run(async () =>
        {
            try { await foreach (var (wav, env) in lettore.ReadAllAsync()) if (File.Exists(wav)) flusso.Aggiungi(wav, env); }
            catch (Exception e) { Percorsi.Scrivi("voce pezzi: " + e.Message); }
            finally { flusso.Completa(); }
        });
        voce.Muto(true);
        voce.EcoInizio();
        flusso.Suonato = voce.EcoSuonato;
        try
        {
            // (l'audio parte dentro la sequenza del regista, un attimo dopo: se nel frattempo l'hanno interrotto non parte)
            if (visibile) await regista.Parla(flusso.Bocca, confuso, () => { if (!stop.IsCancellationRequested) audio.Avvia(flusso); });
            else if (!stop.IsCancellationRequested) { audio.Avvia(flusso); while (audio.StaParlando) await Task.Delay(100); }
        }
        finally { flusso.Suonato = null; voce.EcoFine(); await Task.Delay(200); voce.Muto(false); }
        pillola.Rimani(TimeSpan.FromSeconds(40));
    }

    static async Task<bool> AspettaPrimoPezzo(System.Threading.Channels.ChannelReader<(string wav, float[] env)> r, CancellationToken stop)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(stop);
        cts.CancelAfter(TimeSpan.FromSeconds(8));
        try { return await r.WaitToReadAsync(cts.Token); } catch (OperationCanceledException) { return false; }
    }

    void IScena.FermaVoce() => audio.Ferma();
    void IScena.Dettato(string testo) => gatto.Dettato(testo);
    void IScena.RigaDelPapa(string testo) => gatto.RigaDelPapa(testo);
    void IScena.Attivo(bool si) => gatto.Attivo(si);
    void IScena.Mostrati() => Ricompari();
    void IScena.NascondiDormendo() { gatto.Attivo(false); gatto.Hide(); Percorsi.Scrivi("dorme e si nasconde"); }
    void IScena.NascondiRisultati() => listaMail.Nascondi();
    // l'elenco vero dei risultati e' sullo schermo (non quello provvisorio di mentre si scrive): li' "2" sceglie la seconda riga
    bool IScena.RisultatiAperti => listaMail.Aperto && !listaDaScrittura;
    // (l'elenco provvisorio, quello di mentre si scrive: che cosa contiene il cervello lo sa da conv.ElencoDalVivo, qui sotto)
    bool IScena.ElencoProvvisorioAperto => listaMail.Aperto && listaDaScrittura;
    void IScena.Log(string testo) => Percorsi.Scrivi(testo);
    bool IScena.CalendarioAperto => CalendarioAperto;
    // (mentre il papa' sta scrivendo nella casella non si addormenta: sparirebbe la finestra sotto le dita)
    // (mentre guarda l'anteprima di un documento aperta scrivendo nella barra e' come se scrivesse ancora: il gatto non si
    // nasconde, e quello che aveva scritto resta li' per quando la chiude)
    bool IScena.PuoDormire => !regista.Occupato && regista.Adesso == Regista.Stato.Sveglio && !gatto.StaScrivendoTesto
        && !(listaMail.AnteprimaDallaBarra && gatto.TestoInBarra.Length > 0);
    Task IScena.Bussa() => regista.Bussa(1);

    // ---------------------------------------------------------------- mentre scrive
    // Gia' mentre si scrive (senza Invio) le cose compaiono nella finestra accanto al gatto: prima quelle usate di recente
    // che cominciano cosi', poi (da 2 lettere; con un tasto acceso dalla prima) quelle trovate nel computer. Invio fa la ricerca
    // intera, con la risposta di Ghiotto.
    int giroScrive; bool listaDaScrittura;
    async void MentreScrive(string t)
    {
        int giro = ++giroScrive;
        conv.InBarra(t);      // anche le parole scritte a meta' (senza Invio) restano fuori dal registro
        try
        {
            var filtro = gatto.Filtro;
            // Le domande al cervello ("sta scegliendo dall'elenco? aspetta delle parole? e' un comando?") si fanno al suo turno e
            // fuori dal filo della finestra (puo' aspettare il classificatore); se intanto e' stato battuto altro non servono piu'.
            // Sul filo del cervello vale "frase scritta": quello che li' si scrive nel registro ci arriva senza parole.
            bool forseScelta = t.Length > 0 && !listaDaScrittura && listaMail.Aperto;
            bool forseComando = t.Length > 0 && filtro != "email";
            var sa = (scelta: false, aspetta: false, comando: false);
            if (forseScelta || forseComando)
                sa = await conv.Chiedi(() =>
                {
                    using (Registro.FraseScritta())
                    {
                        // sta scegliendo dall'elenco vero dei risultati ("2", "la seconda", "apri la 3"): quell'elenco resta li' com'e'
                        if (forseScelta && cervello.ScriveUnaScelta(t)) return (true, false, false);
                        if (!forseComando) return (false, false, false);
                        // un comando vero non si cerca nel computer; senza tasti accesi puo' pero' essere un appuntamento da segnare (la riga del calendario)
                        bool aspetta = cervello.AspettaParole;
                        return (false, aspetta, !aspetta && cervello.ComandoChiaro(t));
                    }
                }, () => giro == giroScrive);
            if (giro != giroScrive || sa.scelta) return;
            bool comando = sa.comando;
            // (senza tasti accesi si cerca da due lettere in su - con una sola restano le cose usate di recente; con un tasto
            // acceso gia' dalla prima lettera)
            int min = filtro.Length > 0 ? Cervello.MinLettereConFiltro : Cervello.MinLettereCerca;
            if (t.Length == 0 || sa.aspetta || comando && (filtro.Length > 0 || t.Length < 3) || filtro == "email" && t.Length < min)
            {
                // barra vuota (anche dopo Invio: fra un attimo arriva l'elenco vero): l'elenco provvisorio se ne va
                await Task.Delay(700);
                // (se Ghiotto sta ancora pensando alla frase, si guarda appena ha risposto: l'elenco non deve sparire e ricomparire)
                conv.QuandoLibero(() => { if (giro == giroScrive && listaDaScrittura) { listaDaScrittura = false; listaMail.Nascondi(); } });
                return;
            }
            if (filtro == "calendario")
            {   // tasto Calendario: gli appuntamenti con quelle parole compaiono gia' mentre si scrive
                var trovati = await conv.Chiedi(() => { using (Registro.FraseScritta()) return cervello.CercaAppuntamenti(t); }, () => giro == giroScrive);
                if (giro != giroScrive || trovati == null) return;
                if (trovati.Count > 0) { listaDaScrittura = true; listaMail.MostraAppuntamenti(trovati, t, gatto.RettangoloGatto()); conv.ElencoDalVivo(null, trovati); }
                else Niente(sicuro: true);
                return;
            }
            if (filtro == "email")
            {   // tasto Email: le mail con quelle parole compaiono gia' mentre si scrive (dalla prima lettera, quando si ferma un attimo);
                // se Ghiotto sta aspettando delle parole (una sua domanda) quello che si scrive e' la risposta, non una ricerca
                await Task.Delay(200);
                if (giro != giroScrive) return;
                var (aspetta, mail) = await conv.Chiedi(() =>
                {
                    using (Registro.FraseScritta())
                        return cervello.AspettaParole ? (true, (IReadOnlyList<MailTrovata>)Array.Empty<MailTrovata>()) : (false, cervello.CercaMailScritte(t));
                }, () => giro == giroScrive);
                if (giro != giroScrive || mail == null) return;
                if (mail.Count > 0) { listaDaScrittura = true; listaMail.Mostra(mail, t, gatto.RettangoloGatto()); conv.ElencoDalVivo(null, null, mail, t); }
                else Niente(sicuro: !aspetta);
                return;
            }
            var cose = new List<FileTrovato>();
            string? segna = null;
            bool cercato = false;      // il motore ha risposto davvero (se non risponde non si puo' dire "niente")
            if (filtro.Length == 0 && !comando)
                foreach (var c in usati.SuggerisciTante(t))
                {
                    var tipo = c.Apri.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) ? "app" : Directory.Exists(c.Apri) ? "cartella" : "file";
                    cose.Add(new FileTrovato(tipo, c.Nome, c.Apri, tipo == "app" ? "" : Path.GetDirectoryName(c.Apri) ?? "", null, c.Apri, "recente"));
                }
            if (cose.Count > 0) Mostra();
            if (t.Length >= min)
            {
                await Task.Delay(200);                       // sta ancora scrivendo: si cerca quando si ferma un attimo
                if (giro != giroScrive) return;
                // senza tasti accesi, se Invio segnerebbe un appuntamento ("dentista domani alle 5") la prima riga e' quella del
                // calendario: "Segna nel calendario: dentista, domani alle 5" (la regola e' la stessa di Invio, sta nel cervello:
                // anche questa domanda al suo turno e fuori dal filo della finestra)
                if (filtro.Length == 0)
                {
                    bool promemoria = conv.PromemoriaInCorso;
                    segna = await conv.Chiedi(() =>
                    {
                        using (Registro.FraseScritta())
                            return cervello.AppuntamentoScritto(t, promemoria) is Comando daSegnare ? Cervello.RigaCalendario(daSegnare, DateTime.Now) : null;
                    }, () => giro == giroScrive);
                    if (giro != giroScrive) return;
                    if (segna != null) Mostra();
                }
            }
            if (t.Length >= min && computer.Disponibile && !comando)
            {
                // (il tasto acceso vale per questa ricerca; quello che resta al motore per il cervello si cambia quando non sta cercando)
                conv.QuandoLibero(() => computer.Filtro = filtro);
                var r = await computer.CercaAsync(t, 12, 1500, filtro);
                if (giro != giroScrive) return;
                cercato = r != null;
                foreach (var v in r?.Voci ?? new List<FileTrovato>())
                    if (v.Tipo != "conto" && !cose.Any(c => string.Equals(c.Apri, v.Apri, StringComparison.OrdinalIgnoreCase))) cose.Add(v);
                if (cose.Count > 0) Mostra();
            }
            if (cose.Count == 0 && segna == null) Niente(sicuro: cercato);
            // (la riga "Segna nel calendario" porta con se' la frase per cui e' stata scritta: il clic segna QUELLA, anche se intanto
            // la barra e' stata svuotata perche' il gatto si e' nascosto)
            // (il cervello viene a sapere che cosa c'e' nell'elenco provvisorio, coi numeri rossi in quest'ordine: finche' si vede,
            // "Ehi Ghiotto, apri la seconda" apre la SUA seconda riga e non quella della ricerca di prima)
            void Mostra() { listaDaScrittura = true; listaMail.MostraFile(cose, t, gatto.RettangoloGatto(), segna, () => gatto.Invio(t)); conv.ElencoDalVivo(cose.ToList()); }
            // Non c'e' niente da far vedere. Con un tasto acceso sotto la barra (quello che si scrive e' di sicuro una ricerca, e la
            // ricerca e' stata fatta davvero) l'elenco resta e lo dice, senza Invio e senza voce: "Niente tra i video". Vale sia
            // premendo il tasto con la parola gia' scritta, sia scrivendo con il tasto gia' acceso (chiesto dall'utente).
            // Senza tasti accesi resta com'era, l'elenco provvisorio se ne va: li' quello che si scrive puo' essere una frase per Ghiotto.
            void Niente(bool sicuro)
            {
                if (sicuro && filtro.Length > 0 && t.Length >= min)
                {
                    listaDaScrittura = true;
                    listaMail.MostraNiente(t, GattoWindow.DoveFiltro(filtro), gatto.RettangoloGatto());
                    conv.ElencoDalVivo(null);      // (c'e', ma non ha righe da scegliere)
                }
                else if (listaDaScrittura) { listaDaScrittura = false; listaMail.Nascondi(); }
            }
        }
        catch (Exception e) { Percorsi.Scrivi("mentre scrive: " + Registro.Errore(e)); }      // (mai il messaggio: puo' riportare quello che si stava scrivendo)
    }

    void IScena.PrimaDiParlare(Risposta r)
    {
        if (r.File is { Count: > 0 } || r.Mail is { Count: > 0 } || r.Appuntamenti is { Count: > 0 }) listaDaScrittura = false;     // e' l'elenco vero: resta
        if (r.Azione == Azione.Ricompari) Ricompari();
        if (r.Calendario is DateOnly g && imp.GattoVisibile) MostraCalendario(g, r.Evidenzia, r.CalendarioModificato);
        if (r.File is { Count: > 0 } cose)
        {
            try { listaMail.MostraFile(cose, r.FileCercato ?? "", gatto.RettangoloGatto()); }
            catch (Exception e) { Percorsi.Scrivi("lista file: " + e.Message); }
        }
        if (r.Mail is { Count: > 0 } trovate)
        {
            try { listaMail.Mostra(trovate, r.MailCercata ?? "", gatto.RettangoloGatto()); }
            catch (Exception e) { Percorsi.Scrivi("lista mail: " + e.Message); }
        }
        if (r.Appuntamenti is { Count: > 0 } impegni)
        {   // gli appuntamenti trovati col tasto Calendario, nella stessa finestra
            try { listaMail.MostraAppuntamenti(impegni, r.AppuntamentiCercati ?? "", gatto.RettangoloGatto()); }
            catch (Exception e) { Percorsi.Scrivi("lista appuntamenti: " + e.Message); }
        }
        // la voce di Ghiotto e' lenta da creare: la frase del promemoria si prepara subito, cosi' all'ora giusta e' pronta
        if (r.CalendarioModificato && r.Evidenzia is long id && arch.PerId(id) is Appuntamento nuovo)
            voce.Prepara(new[] { cervello.TestoPromemoria(nuovo, nuovo.OraPromemoria) });
    }

    void IScena.DopoAverParlato(Risposta r)
    {
        switch (r.Azione)
        {
            case Azione.Nascondi: Nascondi(); break;
            case Azione.WhatsApp: _ = WhatsApp.Invia(imp.WhatsAppNumero, r.Dato ?? "", imp.WhatsAppInvioAutomatico); break;
            case Azione.ApriFile when r.Dato != null && File.Exists(r.Dato):
                try { Process.Start(new ProcessStartInfo(r.Dato) { UseShellExecute = true }); } catch (Exception e) { Percorsi.Scrivi("apri: " + e.Message); }
                break;
            case Azione.ApriMail: listaMail.ApriFile(r.Dato, mail: true); break;
            case Azione.Apri when !string.IsNullOrEmpty(r.Dato): CercaComputer.Apri(r.Dato); break;
            case Azione.ApriImpostazioni: ApriImpostazioni(); break;
            case Azione.ApriCalendario:
                try { ApriCalendario(); } catch (Exception e) { Percorsi.Scrivi("calendario grande: " + e); }
                break;
            case Azione.Chiudi:
                try { pillola.Nascondi(); listaMail.Nascondi(); finCal?.Close(); } catch (Exception e) { Percorsi.Scrivi("chiudi: " + e.Message); }
                break;
            case Azione.Volume: audio.Volume = (float)Math.Clamp(imp.Volume, 0, 1); break;
            case Azione.Grandezza: gatto.CambiaScala(Math.Clamp(imp.Scala * (r.Dato == "giu" ? 1 / 1.2 : 1.2), 0.4, 3)); imp.Salva(); break;
        }
    }

    void IScena.Ascolta(ModoAscolto modo)
    {
        switch (modo)
        {
            // (da qui in poi - dorme, e' nascosto - sente solo il nome: "Ti ascolto…" nella barra non sarebbe piu' vero)
            case ModoAscolto.ParolaMagica: voce.AscoltaParolaMagica(); gatto.NonAscolta(); break;
            case ModoAscolto.Conversa: voce.AscoltaConversa(); if (imp.GattoVisibile) gatto.Ascolto(); break;
            case ModoAscolto.Comando: voce.AscoltaConversa(); gatto.Ascolto(); break;
        }
    }

    async Task IScena.Addormenta()
    {
        if (regista.Occupato) return;
        pillola.Rimani(TimeSpan.FromSeconds(25));   // non sparisce appena si addormenta: c'e' tempo per leggerlo
        await regista.Addormenta();
        gatto.Attivo(false);
    }

    // ================================================================ promemoria
    bool salutatoAvvio;
    DateTime acceso = DateTime.Now;
    void Tick()
    {
        // appena acceso la voce ci mette un po' a caricarsi: l'avviso degli impegni e i promemoria aspettano che sia pronta
        // (al massimo due minuti, poi si va avanti col solo testo). Prima l'avviso partiva muto e poi arrivava solo "Dimmi!"
        if (!voce.Pronta && DateTime.Now - acceso < TimeSpan.FromMinutes(2)) return;
        // il cervello sta pensando a una frase (su un altro filo): promemoria e saluto si guardano appena ha finito
        if (conv.Pensando) { conv.QuandoLibero(Tick); return; }
        List<Evento> ev;
        try { ev = sveglia.Tick(); } catch (Exception e) { Percorsi.Scrivi("sveglia: " + e.Message); return; }
        foreach (var e in ev)
        {
            switch (e)
            {
                case EventoPromemoria p:
                    audio.Scalda();                             // (sta per bussare e parlare)
                    if (!imp.GattoVisibile) Ricompari();
                    MostraCalendario(DateOnly.FromDateTime(p.App.Inizio), p.App.Id, false);
                    _ = conv.Promemoria(p);
                    break;
                case EventoMattino m: _ = conv.Rispondi(m.Domanda, avviso: true); break;
                case EventoPreavviso a:                        // l'avviso dei giorni prima: bussa e lo dice, come il promemoria
                    audio.Scalda();
                    if (!imp.GattoVisibile) Ricompari();
                    _ = conv.Preavviso(a);
                    break;
            }
        }
        // appena acceso, se non ha impegni o promemoria da dire: "Eccomi", come quando lo si richiama
        if (!salutatoAvvio && voce.Pronta)
        {
            salutatoAvvio = true;
            if (ev.Count == 0 && imp.GattoVisibile) _ = conv.Saluta();
        }
    }

    bool CalendarioAperto => finCal is { IsLoaded: true, IsVisible: true };

    // ================================================================ calendario
    void MostraCalendario(DateOnly g, long? evid, bool nuovo)
    {
        try
        {
            var primo = new DateOnly(g.Year, g.Month, 1);
            var conImpegni = arch.Tra(primo.ToDateTime(TimeOnly.MinValue), primo.AddMonths(1).ToDateTime(TimeOnly.MinValue))
                                 .Select(a => DateOnly.FromDateTime(a.Inizio)).ToHashSet();
            pillola.Mostra(g, arch.DelGiorno(g), conImpegni, evid, nuovo, gatto.RettangoloGatto(), TimeSpan.FromSeconds(60));
        }
        catch (Exception e) { Percorsi.Scrivi("pillola: " + e.Message); }
    }

    void ApriCalendario()
    {
        if (finCal is { IsLoaded: true }) { finCal.Activate(); voce.AscoltaConversa(); return; }
        finCal = new CalendarioGrande(arch, imp);
        finCal.Cambiato += () => integrazioni.SincronizzaPresto();
        finCal.Closed += (_, _) => { finCal = null; conv.CalendarioChiuso(); };
        finCal.Show(); finCal.Activate();
        voce.AscoltaConversa();      // col calendario aperto si parla senza dover dire "Ghiotto" ogni volta
    }

    // ================================================================ impostazioni / visibilita'
    PannelloImpostazioni? pannello;

    /// <summary>Tasto destro: il pannello di vetro accanto al gatto (tutte le impostazioni).</summary>
    void ApriImpostazioni()
    {
        if (pannello is { IsLoaded: true }) { pannello.Activate(); return; }
        pannello = new PannelloImpostazioni(imp, integrazioni.StatoCalendari(), integrazioni.StatoPosta());
        pannello.NascondiGatto += Nascondi;
        pannello.Grandezza_ += s => gatto.CambiaScala(s);
        pannello.CalendarioGrande += ApriCalendario;
        // (il cervello si usa al suo turno: mai mentre sta pensando a una frase su un altro filo)
        pannello.Prova += () => conv.QuandoLibero(() => _ = WhatsApp.Invia(imp.WhatsAppNumero, cervello.TestoWhatsApp(DateOnly.FromDateTime(DateTime.Now)), imp.WhatsAppInvioAutomatico));
        pannello.CollegaCalendario += integrazioni.Collega;
        pannello.HaChiave = integrazioni.HaChiave;
        pannello.CollegaConLink = integrazioni.CollegaLink;
        pannello.ScollegaConLink = integrazioni.ScollegaLink;
        pannello.PostaCambiata += integrazioni.RiavviaPosta;
        pannello.MostraAccanto(gatto.RettangoloGatto());
    }

    void Nascondi()
    {
        imp.GattoVisibile = false; imp.Salva();
        pillola.Nascondi(); listaMail.Nascondi(); gatto.Hide();
        conv.Nascosto();      // smette di parlare e torna ad ascoltare solo il nome
        vassoio.Fumetto("Ghiotto è qui", "Clicca sul gattino per farlo tornare.");
    }
    /// <summary>Alt+Spazio. Prima si mostra/nasconde la finestra, il resto (salvare le impostazioni) dopo, quando c'e' tempo.</summary>
    void AlternaGatto()
    {
        if (imp.GattoVisibile && gatto.IsVisible)
        {
            gatto.Hide(); pillola.Nascondi(); listaMail.Nascondi();
            imp.GattoVisibile = false;
            conv.Nascosto();      // smette di parlare e torna ad ascoltare solo il nome
        }
        else
        {
            imp.GattoVisibile = true;
            Richiama();
        }
        ui.BeginInvoke(DispatcherPriority.Background, () => { try { imp.Salva(); } catch (Exception e) { Percorsi.Scrivi("salva: " + e.Message); } });
    }

    /// <summary>Richiamato (Alt+Spazio, icona vicino all'orologio): compare sdraiato, si alza subito da solo e saluta come quando
    /// ci si clicca sopra ("Eccomi, dimmi pure."), con la barra e la tastiera gia' nella barra; poi ascolta come sempre (30
    /// secondi senza sentire niente e torna a dormire). Prima compare, cosi' la comparsa resta istantanea; il saluto parte
    /// subito dopo. (Prima compariva addormentato e restava li' ad aspettare un clic o "Ehi Ghiotto": un passaggio in piu', tolto.)
    /// Se sta gia' parlando, se un promemoria bussa o c'e' una sua domanda aperta ricompare com'e' e basta: lo decide la conversazione.</summary>
    void Richiama()
    {
        audio.Scalda();                                          // (sta per salutare)
        imp.GattoVisibile = true;
        // era nascosto e sta per salutare: compare sdraiato e si alza (il filmato del pisolino al contrario, lo stesso del clic
        // sul gatto che dorme). Si alza comunque, anche se poi il saluto non parte (richiamato due volte di fila)
        if (!gatto.IsVisible && conv.RichiamatoSaluta) regista.DormiSubito();
        gatto.Show(); gatto.Attivo(true);
        var inPiedi = regista.Sveglia();                         // (gia' seduto: non fa niente)
        // la tastiera va nella barra: subito se la barra c'e', senno' (era rimasto sdraiato a dormire, come appena acceso)
        // appena si e' alzato e la barra e' comparsa
        if (gatto.BarraVisibile) gatto.PrendiTastiera();
        else _ = inPiedi.ContinueWith(_ => ui.BeginInvoke(() => { if (imp.GattoVisibile && gatto.IsVisible) gatto.PrendiTastiera(); }));
        ui.BeginInvoke(DispatcherPriority.Background, () => { if (imp.GattoVisibile) _ = conv.Richiamato(); });
    }

    void Ricompari()
    {
        imp.GattoVisibile = true; imp.Salva();
        gatto.Show(); gatto.Attivo(true);
        conv.Ricomparso();
    }

    public void Dispose()
    {
        orologio.Stop(); secondo.Stop();
        integrazioni.Dispose();
        try { tastoGatto?.Dispose(); computer.Dispose(); appunti?.Dispose(); } catch { }
        voce.Dispose(); audio.Dispose(); vassoio.Dispose();
        arch.Dispose();
    }
}
