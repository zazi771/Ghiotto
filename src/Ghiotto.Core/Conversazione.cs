using System.Text.RegularExpressions;

namespace Ghiotto.Core;

/// <summary>Come si ascolta: solo il nome, tutto (dopo una domanda), o conversazione (calendario aperto).</summary>
public enum ModoAscolto { ParolaMagica, Comando, Conversa }

/// <summary>Tutto quello che la conversazione chiede "fuori": voce, animazioni, finestre.
/// Nell'app e' Windows (Controllo); nel simulatore e' finto e registra cosa succede.</summary>
public interface IScena
{
    /// <summary>Dice la frase (voce + bocca). Torna quando ha finito o quando `stop` scatta.</summary>
    Task Dire(string testo, bool confuso, string? parlato, CancellationToken stop);
    /// <summary>Ferma subito l'audio (interrotto).</summary>
    void FermaVoce();
    /// <summary>Le parole del papa' nella barra (anche provvisorie).</summary>
    void Dettato(string testo);
    /// <summary>La riga "Utente: ..." definitiva.</summary>
    void RigaDelPapa(string testo);
    /// <summary>Prima di parlare: calendario, lista mail, ricompari...</summary>
    void PrimaDiParlare(Risposta r);
    /// <summary>Dopo aver parlato: apri file, mail, impostazioni, nasconditi, WhatsApp...</summary>
    void DopoAverParlato(Risposta r);
    /// <summary>Cambia il modo di ascolto del motore voce (e la faccia "ascolto").</summary>
    void Ascolta(ModoAscolto modo);
    /// <summary>Bussa sul vetro (promemoria).</summary>
    Task Bussa();
    /// <summary>Va a dormire (animazione). Ritorna subito se non puo'.</summary>
    Task Addormenta();
    /// <summary>Il gatto e' fermo e sveglio (puo' addormentarsi)?</summary>
    bool PuoDormire { get; }
    bool CalendarioAperto { get; }
    void Attivo(bool si);
    /// <summary>Il gatto ricompare (era nascosto e lo hanno chiamato).</summary>
    void Mostrati();
    /// <summary>Finito il pisolino si nasconde da solo (senza fumetto): cosi' la TV non puo' fargli fare niente.</summary>
    void NascondiDormendo();
    /// <summary>Toglie dallo schermo l'elenco dei risultati di prima (una ricerca nuova non ha trovato niente).</summary>
    void NascondiRisultati() { }
    /// <summary>L'elenco dei risultati di una ricerca (non quello provvisorio mentre si scrive) e' ancora sullo schermo:
    /// finche' si vede, un numero da solo ("2", "il 2") sceglie da li'.</summary>
    bool RisultatiAperti => true;
    /// <summary>Sullo schermo c'e' l'elenco PROVVISORIO, quello che compare mentre si scrive nella barra senza Invio (anche vuoto:
    /// "Niente tra i video"). Che cosa contiene l'app lo dice con <see cref="Conversazione.ElencoDalVivo"/>.</summary>
    bool ElencoProvvisorioAperto => false;
    void Log(string testo);
}

/// <summary>
/// La conversazione: decide cosa tenere di quello che sente (eco, nome, risposte), quando interrompersi,
/// quando restare sveglio e quando dormire. Non sa niente di Windows: cosi' si prova tutta qui, anche col simulatore.
/// </summary>
public sealed class Conversazione
{
    readonly Cervello cervello;
    readonly Archivio arch;
    readonly Impostazioni imp;
    readonly IScena scena;
    readonly Func<DateTime> adesso;
    readonly Func<TimeSpan, Task> attendi;
    readonly SemaphoreSlim turno = new(1, 1);                 // una frase alla volta
    readonly Pensatoio pensatoio = new();                     // un pensiero alla volta (nell'app: fuori dal filo della finestra)
    // quello che si SCRIVE nella barra non finisce nel registro (vedi Registro): le parole scritte da poco, e se la risposta
    // che sta per partire e l'ultima ricerca vengono da una frase scritta
    readonly ParoleScritte scritte = new();
    bool rispostaAScritto;

    bool modoComando; DateTime fineComando;
    // ha fatto una domanda e nessuno ha risposto: resta sveglio finche' non gli dici "no", "ok", "vai a dormire"...
    bool aspettaConferma; DateTime inizioAttesa;
    bool promemoriaInCorso;
    string? staDicendo; bool parlando; CancellationTokenSource? taci;
    DateTime finitoDiParlare;
    DateTime? dormiAlle;                                      // il timer del sonno (30 s dopo aver parlato)

    /// <summary>"Ehi Ghiotto" serve solo a svegliarlo: finche' e' in piedi (sullo schermo e sveglio) ascolta tutto senza il nome,
    /// dopo ogni sua frase, domanda o no. Se per questo tempo non sente niente - contato da quando ha finito l'ultima frase -
    /// torna a dormire e sparisce, SENZA dire niente (la frase "Immagino tu non abbia più bisogno di me..." e' stata tolta: dava
    /// fastidio): da li' lo richiama solo il nome (o Alt+Spazio, o l'icona).</summary>
    public static readonly TimeSpan Sonno = TimeSpan.FromSeconds(30);
    /// <summary>E' in piedi: ha detto una frase da sveglio e sullo schermo, e non e' ancora tornato a dormire. Finche' e' cosi'
    /// quello che sente vale anche senza il nome.</summary>
    bool inPiedi;
    bool tornandoADormire;   // passati i 30 secondi si sta sdraiando (il secondo e mezzo prima di sparire)

    // risposte partite "in sottofondo" (dopo un'interruzione): si tengono, cosi' si sa quando tutto e' finito
    readonly List<Task> inCorso = new();
    void Avvia(Task t) { lock (inCorso) { inCorso.RemoveAll(x => x.IsCompleted); inCorso.Add(t); } }

    /// <summary>Aspetta che tutte le risposte partite siano finite (per il simulatore e per i test).</summary>
    public async Task Finito()
    {
        while (true)
        {
            await pensatoio.Fermo();
            Task[] l; lock (inCorso) { inCorso.RemoveAll(x => x.IsCompleted); l = inCorso.ToArray(); }
            if (l.Length == 0) { if (pensatoio.Occupato) continue; return; }
            await Task.WhenAll(l);
        }
    }

    static readonly Regex RispostaBreve = new(
        @"^\W*(?:ehi )?(?:ghiotto\W*)?(no|si|sì|ok|okay|va bene|basta|a posto|apposto|grazie|niente|nulla|vai a dormire|dormi|ho fatto|fatto|tutto a posto|non mi serve|non serve|sto bene)\b",
        RegexOptions.IgnoreCase);
    /// <summary>Risposta chiara alla fine di una frase ("... no", "... si'", "... va bene grazie").</summary>
    static readonly Regex RispostaInFondo = new(@"\b(no grazie|no|si|sì|ok|okay|va bene grazie|va bene|grazie|a posto|apposto|niente)\W*$");
    static readonly Regex RispostaInTesta = new(@"^(no grazie|no|si|sì|ok|okay|va bene)\b");
    static readonly Regex Nasconditi = new(@"^(dai |su )?(nascond\w*|sparis\w*|parisc\w*)( ci nascond\w*| pure)?$");
    static readonly Regex SiCancella = new(@"^((si|sì)( (si|sì))*( (cancella|cancellali|cancellalo|cancellala|cancellate|cancellare|cancello))?|ok|okay|ok ok|va bene|ho capito|ok grazie|ok basta)$");

    public Conversazione(Cervello cervello, Archivio arch, Impostazioni imp, IScena scena,
                         Func<DateTime>? adesso = null, Func<TimeSpan, Task>? attendi = null)
    {
        this.cervello = cervello; this.arch = arch; this.imp = imp; this.scena = scena;
        this.adesso = adesso ?? (() => DateTime.Now);
        this.attendi = attendi ?? (t => Task.Delay(t));
        this.scena = new ScenaConRiserbo(scena, PerIlRegistro);      // tutto quello che la conversazione scrive nel registro passa dal filtro
    }

    /// <summary>Una riga com'e' da scrivere nel registro: senza le parole battute da poco nella barra (vedi <see cref="ParoleScritte"/>).
    /// La conversazione ci fa passare le sue righe da sola; l'app ci fa passare tutte le altre (posta, motore di ricerca, errori).</summary>
    public string PerIlRegistro(string riga) => scritte.Riga(riga, adesso());

    /// <summary>Quello che c'e' nella barra mentre si scrive (anche a meta', anche se poi Invio non viene premuto): nemmeno
    /// queste parole si scrivono nel registro, come quelle di una frase mandata.</summary>
    public void InBarra(string? testo)
    {
        scritte.Scritto(testo, adesso());
        // (barra vuota, o parole dettate a voce che ci passano soltanto: non sta scrivendo)
        if (string.IsNullOrWhiteSpace(testo)) return;
        // sta scrivendo: i 30 secondi ripartono (non torna a dormire mentre uno scrive)
        if (inPiedi && dormiAlle != null) dormiAlle = adesso() + Sonno;
        // ...e se, passati i 30 secondi, si stava gia' sdraiando per sparire: resta (non sparisce sotto le dita di chi scrive)
        if (tornandoADormire)
        {
            scena.Log("scrive mentre tornavo a dormire: resto");
            tornandoADormire = false; giro++; inPiedi = true; dormiAlle = adesso() + Sonno;
        }
    }

    /// <summary>La scena vera con davanti il filtro del registro. Tutto il resto le arriva com'e'.</summary>
    sealed class ScenaConRiserbo : IScena
    {
        readonly IScena vera; readonly Func<string, string> filtro;
        public ScenaConRiserbo(IScena vera, Func<string, string> filtro) { this.vera = vera; this.filtro = filtro; }
        public Task Dire(string testo, bool confuso, string? parlato, CancellationToken stop) => vera.Dire(testo, confuso, parlato, stop);
        public void FermaVoce() => vera.FermaVoce();
        public void Dettato(string testo) => vera.Dettato(testo);
        public void RigaDelPapa(string testo) => vera.RigaDelPapa(testo);
        public void PrimaDiParlare(Risposta r) => vera.PrimaDiParlare(r);
        public void DopoAverParlato(Risposta r) => vera.DopoAverParlato(r);
        public void Ascolta(ModoAscolto modo) => vera.Ascolta(modo);
        public Task Bussa() => vera.Bussa();
        public Task Addormenta() => vera.Addormenta();
        public bool PuoDormire => vera.PuoDormire;
        public bool CalendarioAperto => vera.CalendarioAperto;
        public void Attivo(bool si) => vera.Attivo(si);
        public void Mostrati() => vera.Mostrati();
        public void NascondiDormendo() => vera.NascondiDormendo();
        public void NascondiRisultati() => vera.NascondiRisultati();
        public bool RisultatiAperti => vera.RisultatiAperti;
        public bool ElencoProvvisorioAperto => vera.ElencoProvvisorioAperto;
        public void Log(string testo) => vera.Log(filtro(testo));
    }

    // ------------------------------------------------------------ il cervello non blocca la finestra
    /// <summary>Nell'app: da qui in poi il cervello lavora su un altro filo (una ricerca nel computer o nella posta puo' durare
    /// un paio di secondi) e la conversazione riprende sul filo di chi chiama. <paramref name="rientro"/>: come tornarci
    /// (se manca: il contesto di chi chiama). Senza questa chiamata tutto gira in linea, come nelle prove.</summary>
    public void PensaFuori(Action<Action>? rientro = null) { pensatoio.Rientro = rientro; pensatoio.Fuori = true; }
    /// <summary>Il cervello sta lavorando a una frase (su un altro filo): le sue cose non si toccano finche' non ha finito.</summary>
    public bool Pensando => pensatoio.Occupato;
    /// <summary>Per l'app: fa <paramref name="cosa"/> subito, o appena il cervello ha finito di pensare (al suo turno, in ordine).</summary>
    public void QuandoLibero(Action cosa) { if (!pensatoio.Rimanda(cosa)) cosa(); }
    /// <summary>Per l'app: una domanda al cervello fatta al suo turno (mai insieme a un altro pensiero) e fuori dal filo della finestra.
    /// <paramref name="ancora"/>: guardato quando arriva il turno; se dice di no la domanda non serve piu' e non si fa (torna il valore vuoto).</summary>
    public async Task<T?> Chiedi<T>(Func<T> domanda, Func<bool>? ancora = null)
    {
        await pensatoio.Libero();
        if (ancora != null && !ancora()) return default;
        return await pensatoio.Pensa(domanda);
    }
    /// <summary>Per l'app: che cosa c'e' adesso nell'elenco provvisorio (quello di mentre si scrive, senza Invio), nell'ordine dei
    /// numeri rossi: le cose del computer, o gli impegni (tasto Calendario), o le mail (tasto Email) con le parole scritte; niente
    /// = e' vuoto ("Niente tra i video"). Il cervello lo viene a sapere al suo turno. Se l'elenco si vede ancora lo dice la scena
    /// (<see cref="IScena.ElencoProvvisorioAperto"/>): finche' si vede, "Ehi Ghiotto, apri la seconda" apre la SUA seconda riga.</summary>
    public void ElencoDalVivo(IReadOnlyList<FileTrovato>? cose, IReadOnlyList<Appuntamento>? impegni = null, IReadOnlyList<MailTrovata>? mail = null, string parole = "")
    {
        if (pensatoio.Rimanda(() => ElencoDalVivo(cose, impegni, mail, parole))) return;
        cervello.ElencoDalVivo(cose, impegni, mail, parole);
    }

    // ------------------------------------------------------------ stato (per l'app e per i test)
    public bool Parlando => parlando;
    public string? StaDicendo => staDicendo;
    public bool PromemoriaInCorso => promemoriaInCorso;
    public bool InAttesaDiRisposta => aspettaConferma || !pensatoio.Occupato && cervello.AspettaRisposta;
    public bool ModoComando => modoComando && adesso() <= fineComando || InPiedi;
    /// <summary>In piedi e in ascolto (non mentre parla, non mentre bussa per un promemoria: li' valgono le loro regole).</summary>
    public bool InPiedi => inPiedi && imp.GattoVisibile && !parlando && !promemoriaInCorso;
    /// <summary>Sta ascoltando tutto (e' in piedi, o dopo il nome, o bussa): le parole provvisorie si possono mostrare.</summary>
    public bool AscoltaTutto(bool wake) => wake || ModoComando || promemoriaInCorso
        || aspettaConferma || !pensatoio.Occupato && cervello.AspettaRisposta;

    // ================================================================ ascolto
    /// <summary>Fa tacere Ghiotto subito (la frase in corso si ferma).</summary>
    public void Interrompi()
    {
        if (!parlando) return;
        scena.Log("interrotto mentre parlava");
        taci?.Cancel();
        scena.FermaVoce();
    }

    /// <summary>Il papa' ha scritto nella barra: interrompe sempre e vale come comando.</summary>
    public async Task Scritto(string testo)
    {
        Interrompi();
        // sta ancora pensando alla frase di prima: quando ha finito la risposta parte, e scrivere la interrompe come sempre
        if (pensatoio.Occupato) { await pensatoio.Libero(); Interrompi(); }
        await Capisci(testo, scritto: true);
    }

    /// <summary>Acceso o spento un tasto filtro sotto la barra, con la barra vuota (il tasto e' quello gia' scritto nel cervello).</summary>
    public Task FiltroCambiato() => FiltroCambiato(null);

    /// <summary>Come sopra, dicendo anche qual e' il tasto acceso ("" = nessuno): lo si cambia qui, al proprio turno,
    /// e non mentre il cervello sta cercando.</summary>
    /// <param name="barraVuota">false = nella barra c'e' una parola scritta e non ancora mandata: il tasto cambia e basta, in silenzio
    /// (l'elenco per la parola nella barra lo rifa' l'app, senza voce). true = nella barra non c'e' scritto niente: il tasto
    /// cambia e basta, e Ghiotto NON dice niente (l'avviso "Non hai ancora scritto niente..." e' stato tolto: chiesto dall'utente);
    /// se si e' acceso, l'elenco di prima se ne va dallo schermo. La ricerca di prima non si rifa' MAI: quello che si cerca e'
    /// quello che c'e' scritto nella barra, e una barra vuota non cerca niente.</param>
    public async Task FiltroCambiato(string? filtro, bool barraVuota = true)
    {
        await pensatoio.Libero();
        if (filtro != null) cervello.FiltroCerca = filtro;
        if (!barraVuota) return;
        cervello.PromemoriaAttivo = promemoriaInCorso;      // lo stato vero, non quello dell'ultima frase capita
        var esito = await pensatoio.Pensa(cervello.TastoABarraVuota);
        if (esito == Cervello.TastoVuoto.Niente) return;
        scena.Log("UTENTE: tasto filtro \"" + cervello.FiltroCerca + "\" con la barra vuota");
        // ha toccato un tasto: i 30 secondi ripartono
        if (inPiedi && dormiAlle != null) dormiAlle = adesso() + Sonno;
        // l'elenco che c'era sullo schermo se ne va (deciso dall'utente): nella barra non c'e' scritto niente
        scena.NascondiRisultati();
        if (esito != Cervello.TastoVuoto.ElencoTolto) return;
        // ...e se ne stava parlando smette; la domanda che lo riguardava ("Vuoi che la apra?") non aspetta piu' una risposta
        Interrompi();
        if (!cervello.AspettaRisposta) { aspettaConferma = false; modoComando = false; }
    }

    /// <summary>Una frase dal motore voce. eco = sentita mentre Ghiotto parlava.</summary>
    public void Sentito(string testo, bool wake, bool eco)
    {
        if (pensatoio.Rimanda(() => Sentito(testo, wake, eco))) return;      // sta pensando: al suo turno
        if (eco) SentitoMentreParla(testo); else Accetta(testo, wake, controllaEco: true);
        inizioFrase = null;
    }

    /// <summary>Il motore voce ha sentito iniziare una frase.</summary>
    public void InizioVoce() { inizioFrase = adesso(); if (imp.GattoVisibile && ModoComando) { scena.Attivo(true); } }
    /// <summary>Quando e' cominciata la frase che sta per arrivare (se il motore voce lo ha detto): la frase arriva solo quando e'
    /// finita e trascritta. Se e' cominciata prima che scadessero i 30 secondi si sente fino in fondo: intanto non torna a dormire.</summary>
    DateTime? inizioFrase;
    /// <summary>Sta arrivando una frase cominciata prima di quel momento (e non da piu' di 20 secondi: oltre era un rumore).</summary>
    bool FraseInArrivoDaPrimaDi(DateTime scadenza) => inizioFrase is DateTime c0 && c0 < scadenza && adesso() - c0 < TimeSpan.FromSeconds(20);

    /// <summary>
    /// Frase sentita mentre Ghiotto parlava: quasi sempre e' la sua stessa voce (eco). Si tolgono le parole che sta dicendo lui;
    /// se resta "si'" o "si' cancella" lo si interrompe e vale come risposta. Tutto il resto si ignora.
    /// </summary>
    void SentitoMentreParla(string testo)
    {
        var sue = new HashSet<string>(MentreParla.Parole(staDicendo ?? "")) { "ehi", "ghiotto", "e" };
        var resto = MentreParla.Resto(testo, staDicendo);
        // "nasconditi" mentre parla (per esempio durante il saluto all'avvio): lui non lo dice mai, quindi non e' eco
        if (Nasconditi.IsMatch(resto))
        {
            scena.Log("nasconditi mentre parlava: " + testo);
            Interrompi();
            modoComando = false;
            Avvia(Capisci("nasconditi", scritto: false));
            return;
        }
        // "fermati", "stop", "zitto", "aspetta": smette di parlare e ascolta ("basta" da solo no: lo dice anche la TV)
        if (MentreParla.Stop.IsMatch(resto))
        {
            scena.Log("fermato mentre parlava: " + testo);
            Interrompi();
            modoComando = true; fineComando = adesso().AddSeconds(15);
            return;
        }
        // una richiesta vera mentre parla ("dimmi gli appuntamenti di domani", "cancellali"): smette e fa quella
        if (parlando && !SiCancella.IsMatch(resto) && MentreParla.Richiesta(testo, staDicendo, adesso()) is string richiesta)
        {
            scena.Log("richiesta nuova mentre parlava: " + testo);
            Interrompi();
            modoComando = false;
            scena.Dettato(Frasi.Maiuscola(richiesta));
            Avvia(Capisci(richiesta, scritto: false, zittoSeNonCapisce: true, forseEco: true, conNome: false, chiamato: false));   // (MentreParla.Richiesta ha gia' controllato che non siano parole sue)
            return;
        }
        if (!SiCancella.IsMatch(resto))
        {
            // la frase e' cominciata mentre Ghiotto finiva di parlare ma e' arrivata quando ha gia' finito:
            // se resta qualcosa che lui non ha detto, e' il papa' che parla (non deve ripetere)
            var tutte = MentreParla.Parole(testo).ToList();
            var dette = new HashSet<string>(MentreParla.Parole(staDicendo ?? ""));
            int ultima = tutte.FindLastIndex(w => w.Length >= 4 && dette.Contains(w));   // l'ultima parola "sua"
            var coda = string.Join(" ", tutte.Skip(ultima + 1));
            bool chiamato = Interprete.HaAttivazione(testo) && !Interprete.HaAttivazione(staDicendo ?? "");
            var pc = coda.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            // una parola sola vale solo se e' un comando ("nasconditi", "sparisci"): un pezzo della sua eco capito male no
            // ...o una risposta breve a una domanda ("Ti serve altro?" -> "Basta."), che lui non dice mai
            if (!parlando && pc.Any(w => !MentreParla.SuaLarga(w, sue))
                && (pc.Length >= 2 || Interprete.Capisci(coda, adesso()).Tipo != Tipo.NonCapito
                    || cervello.AspettaRisposta && RispostaBreve.IsMatch(coda)))
            {
                scena.Log($"cominciata mentre parlava, tengo la fine: {coda}");
                Accetta(coda, chiamato, controllaEco: false, daEco: true);
                return;
            }
            scena.Log($"mentre parlava, ignorato: {testo}");
            return;
        }
        // mentre dice il promemoria, "ok" o "va bene" sentiti senza il nome (la TV) non lo fermano e non lo chiudono:
        // ci vuole una frase chiara ("sì", "ho capito") o il nome. Se ha appena fatto una domanda ("Cancello...?") rispondono a quella
        if (promemoriaInCorso && !cervello.DomandaInCorso && !(Interprete.NomeDetto(testo) && !Interprete.NomeDetto(staDicendo ?? ""))
            && Interprete.Capisci(resto, adesso()).Tipo == Tipo.Conferma && !Cervello.ConfermaChiara(resto))
        {
            scena.Log("promemoria: una parola generica senza 'Ghiotto' non basta, continuo: " + testo);
            return;
        }
        Interrompi();
        modoComando = false;
        scena.Dettato(Frasi.Maiuscola(resto));
        Avvia(Capisci(resto, scritto: false));
    }

    /// <summary>Con che cosa si confronta quello che si sente per riconoscere la voce di Ghiotto: la frase che sta dicendo (o ha
    /// appena detto) e quella di prima, se la sua eco puo' ancora arrivare. Ma quando ha chiesto di ripetere ("Forse ho capito
    /// male, ripetimelo: che appuntamento è?") e ha finito di parlare da almeno un secondo e mezzo, solo quella domanda: la
    /// frase che il papa' ripete somiglia per forza alla conferma detta prima del suo "no" ("ogni martedì alle 9 ho la
    /// ginnastica" dopo "Ogni lunedì alle 9 hai la ginnastica...: giusto?"), e non per questo e' un'eco da ignorare.</summary>
    string? SuaVoceAdesso => !parlando && cervello.AspettaCheRipeta && adesso() - finitoDiParlare >= TimeSpan.FromSeconds(1.5) ? staDicendoSolo : staDicendo;

    /// <summary>Ci sono almeno 4 parole di fila uguali a quelle che Ghiotto ha appena detto? Allora e' la sua voce.</summary>
    bool ContieneLaSuaVoce(string testo)
    {
        if (staDicendo == null || (!parlando && adesso() - finitoDiParlare > TimeSpan.FromSeconds(20))) return false;
        // "dieci" e "10", "ai" e "hai": per l'eco sono la stessa parola
        var sue = MentreParla.Parole(SuaVoceAdesso!).Select(MentreParla.Canonica).ToArray(); var mie = MentreParla.Parole(testo).Select(MentreParla.Canonica).ToArray();
        // ha gia' finito di parlare e la frase comincia con una parola che lui non ha detto ed e' una richiesta chiara
        // ("qual e' il numero del medico?" dopo "me lo segno: il numero del medico..."): e' il papa', non l'eco
        if (!parlando && mie.Length > 0 && !sue.Contains(mie[0])
            && Interprete.Capisci(testo, adesso()).Tipo is not (Tipo.NonCapito or Tipo.Altro or Tipo.Conferma or Tipo.Rifiuto or Tipo.Grazie or Tipo.Saluto)) return false;
        // zitto da almeno un secondo e mezzo, con una domanda aperta: una frase che comincia con un si'/no che lui non ha detto
        // e' la risposta del papa' che riusa le sue parole ("non voglio che restringa il campo"), non l'eco
        if (!parlando && adesso() - finitoDiParlare >= TimeSpan.FromSeconds(1.5) && cervello.AspettaRisposta && mie.Length > 0
            && mie[0] is "si" or "no" or "non" or "ok" && !MentreParla.SuaLarga(mie[0], new HashSet<string>(sue))
            // ("Se vuoi che..." risentito come "Si' vuoi che...": quello e' ancora lui)
            && !(mie[0] == "si" && mie.Length > 1 && Enumerable.Range(0, sue.Length - 1).Any(i => sue[i] == "se" && sue[i + 1] == mie[1]))) return false;
        var quaterne = new HashSet<string>();
        for (int i = 0; i + 4 <= sue.Length; i++) quaterne.Add(string.Join(" ", sue, i, 4));
        for (int i = 0; i + 4 <= mie.Length; i++) if (quaterne.Contains(string.Join(" ", mie, i, 4))) return true;
        return false;
    }

    void Accetta(string testo, bool wake, bool controllaEco, bool daEco = false)
    {
        if (controllaEco && ContieneLaSuaVoce(testo))
        {   // il microfono ha preso anche la voce di Ghiotto: si tiene solo quello che ha detto il papa'
            scena.Log("dentro c'e' la voce di Ghiotto: " + testo);
            SentitoMentreParla(testo);
            return;
        }
        if (modoComando && adesso() > fineComando) modoComando = false;
        // "no no no no no no": la stessa parola 4 volte o piu' e' il riconoscimento che gira a vuoto sul rumore, non una persona
        if (!wake && !promemoriaInCorso && Regex.IsMatch(Testo.Normalizza(testo).Trim(), @"^(\w+)(\W+\1\b){3,}\W*$"))
        {
            scena.Log("stessa parola ripetuta (rumore), ignorato: " + testo);
            return;
        }
        // rumore inventato dal riconoscimento ("eh", "[Musica]", "Thank you."): non e' una risposta a niente
        if (!wake && !promemoriaInCorso && MentreParla.Rumore(testo))
        {
            scena.Log("rumore, ignorato: " + testo);
            return;
        }
        // nascosto: solo "Ehi Ghiotto" (o "riappari") lo richiama, tutto il resto si ignora (TV, gente in casa)
        if (!wake && !imp.GattoVisibile && !promemoriaInCorso)
        {
            scena.Log("nascosto, sentito senza 'Ghiotto', ignorato: " + testo);
            return;
        }
        // lo SVEGLIA solo il nome ("Ghiotto", "Ehi Ghiotto"); poi, finche' e' in piedi, ascolta tutto anche senza il nome
        bool accetta = wake || modoComando || promemoriaInCorso;
        // in piedi (sullo schermo e sveglio): dopo ogni sua frase, domanda o no, vale quello che sente finche' non torna a dormire
        // (30 secondi senza sentire niente: lo fa Tick, che aspetta una frase cominciata in tempo)
        bool inAscolto = !accetta && InPiedi;
        if (inAscolto) accetta = true;
        else if (!accetta && aspettaConferma)    // in attesa di risposta: i primi 2 minuti ascolta tutto, poi solo le risposte brevi
        {
            accetta = (adesso() - inizioAttesa).TotalSeconds < 120 || (RispostaBreve.IsMatch(testo) && testo.Split(' ').Length <= 6 && Interprete.SoloRisposta(testo));
            // una domanda che FA qualcosa ("Cancello...?", "giusto?", "Vuoi che la apra?") lasciata li' da piu' di due minuti:
            // un "si'" senza nome (la TV, qualcuno in casa) non vale piu'. Serve il nome; "no" e "basta" valgono sempre
            if (accetta && (adesso() - inizioAttesa).TotalSeconds >= 120 && cervello.DomandaInCorso
                && Interprete.Capisci(testo, adesso()).Tipo == Tipo.Conferma)
            {
                scena.Log("domanda vecchia (piu' di 2 minuti), un si' senza 'Ghiotto' non vale: " + testo);
                return;
            }
        }
        else if (!accetta) accetta = cervello.AspettaRisposta;
        // appena addormentato (15 s): il papa' spesso aggiunge ancora qualcosa ("gennaio") senza ripetere il nome.
        // Vale solo una richiesta vera: "ok", "grazie", "no", rumori e frasi non capite si ignorano.
        if (!accetta && AppenaAddormentato
            && (Periodo.SoloMese(Interprete.SenzaAttivazione(testo)) != null || Interprete.Capisci(testo, adesso()).Tipo is not
                (Tipo.NonCapito or Tipo.Conferma or Tipo.Rifiuto or Tipo.Grazie or Tipo.Saluto or Tipo.Dormi or Tipo.Altro or Tipo.Insulto)))
        {
            scena.Log("appena addormentato, richiesta senza nome: " + testo);
            appenaDormito = null;
            accetta = true;
        }
        if (!accetta)
        {   // chiacchiere in casa: ignora
            scena.Log("sentito senza 'Ghiotto', ignorato: " + testo);
            return;
        }
        var sentito = testo;
        // (dopo "ripetimelo" la frase che il papa' ripete si confronta solo con quella domanda, non con la conferma di prima)
        var suaVoce = SuaVoceAdesso;
        // un pezzo di fila della frase che ha appena detto (anche storpiato) e' la sua voce risentita:
        // mentre parla o nel primo secondo e mezzo si butta; dopo vale solo come risposta precisa a una domanda aperta
        double daQuanto = (adesso() - finitoDiParlare).TotalSeconds;
        bool pezzo = !wake && (parlando || daQuanto < 8) && MentreParla.PezzoSuo(sentito, suaVoce);
        // ...e anche la sua frase risentita con qualche parola persa (non piu' "di fila")
        // (ma una richiesta chiara che comincia con una parola che lui non ha detto e' del papa':
        // "qual e' il numero del medico?" dopo "me lo segno: il numero del medico...")
        if (!pezzo && !wake && (parlando || daQuanto < 8) && MentreParla.QuasiTuttaSua(sentito, suaVoce)
            && !(MentreParla.Parole(Interprete.SenzaAttivazione(sentito)).FirstOrDefault() is string prima && !MentreParla.Parole(suaVoce ?? "").Contains(prima)
                 && Interprete.Capisci(sentito, adesso()).Tipo is not (Tipo.NonCapito or Tipo.Altro or Tipo.Conferma or Tipo.Rifiuto or Tipo.Grazie or Tipo.Saluto))) pezzo = true;
        // ...e due o piu' parole proprio sue ma NON di fila ("mail serve" da "Ecco la mail. Ti serve altro?", "al gennaio" da
        // "...al 3 gennaio, giusto?"): la sua voce con delle parole perse. Come un pezzo: vale solo come risposta precisa a una domanda
        if (!pezzo && !wake && (parlando || daQuanto < 8) && MentreParla.ParoleSueSparse(sentito, suaVoce)) pezzo = true;
        // nel primo secondo e mezzo una persona non puo' aver risposto: anche una sola parola corta, se e' sua, e' l'eco ("Ok!", "ora")
        if (!pezzo && !wake && !daEco && (parlando || daQuanto < 1.5) && MentreParla.SoloParoleSue(sentito, suaVoce)) pezzo = true;
        // ...e anche dopo, se e' proprio la CODA della sua frase fino all'ultima parola ("devi andari dal notaio giusto" dopo
        // "... devi andare dal notaio: giusto?"): quel "giusto" in fondo e' il suo, non una conferma
        // ("mi serve altro" dopo "Ti serve altro?": detto in prima persona, dopo il tempo di una risposta, e' il papa' che dice di si')
        // ("tutte le volte" dopo "... Solo questo o tutte le volte?": dopo il tempo di una risposta e' il papa' che sceglie una delle due)
        // ("che lo cerchi" dopo "Vuoi che aggiunga un appuntamento o che lo cerchi?": lo stesso)
        if (pezzo && (daEco || parlando || daQuanto < 1.5 || MentreParla.CodaSua(sentito, suaVoce) && !cervello.SiAServeAltro(sentito) && !cervello.RispondeASoloOTutte(sentito) && !cervello.RispondeAAggiungoOCerco(sentito)))
        {
            scena.Log("e' un pezzo della sua frase, ignorato: " + testo);
            return;
        }
        // entro 8 secondi, senza nome: TUTTA la sua frase risentita (anche storpiata: "che appuntamen e'") non e' mai una risposta
        if (!wake && (parlando || daQuanto < 8) && MentreParla.TuttaSua(sentito, suaVoce) && !cervello.SiAServeAltro(sentito))
        {
            scena.Log("e' tutta la sua frase risentita, ignorato: " + testo);
            return;
        }
        testo = SenzaLaSuaCoda(testo, wake, daEco);
        // senza il nome (TV, qualcuno in casa) non risponde "non ho capito": risponde solo se capisce
        bool zitto = !wake && !modoComando && !promemoriaInCorso;
        // appena finito di parlare: una frase strana senza nome e' quasi sempre la coda della sua voce
        // ("Ti serve altro?" capito "Chi sia una altra"): risponde solo se la capisce davvero
        if (!wake && adesso() - finitoDiParlare < TimeSpan.FromSeconds(2.5)) zitto = true;
        // senza il nome, cominciata mentre lui parlava o arrivata subito dopo: puo' essere la sua voce capita male.
        // Il cervello allora non fa partire ricerche a caso (altrimenti: cerca, parla, si risente, ricerca... senza fine)
        // (si guarda la frase com'e' arrivata, prima di toglierle l'inizio; mentre parla ancora vale sempre)
        bool forseEco = !wake && (daEco || parlando
            || pezzo || daQuanto < 2 && (MentreParla.SomigliaAllaSuaVoce(sentito, suaVoce) || MentreParla.SomigliaAllaSuaVoce(testo, suaVoce)));
        // (finche' e' in piedi gli stanno parlando: quello che capisce vale come dopo averlo chiamato; quello che non capisce
        // lo lascia passare in silenzio - "zitto" qui sopra - come ogni frase sentita senza il nome: la TV, la gente in casa)
        bool chiamato = wake || modoComando || promemoriaInCorso || inAscolto;
        bool ecoForte = !wake && (daEco || parlando);
        if (forseEco) zitto = true;
        modoComando = false;
        scena.Dettato(Frasi.Maiuscola(Interprete.SenzaAttivazione(testo)));
        // (mentre il promemoria bussa, nei 12 secondi dopo il nome da solo - "Ghiotto" -> "Dimmi!" - la frase vale come detta col nome)
        Avvia(Capisci(testo, scritto: false, zitto, forseEco, conNome: wake || promemoriaInCorso && adesso() <= chiamatoFinoA, chiamato: chiamato, ecoForte: ecoForte, pezzo: pezzo));
    }

    /// <summary>
    /// Appena finito di parlare, il microfono attacca la coda della sua voce (storpiata) davanti a quello che dice il papa':
    /// "ti sei morto no" = "Ti serve altro?" + "no"; "di me ho fatto" = "Dimmi!" + "ho fatto"; "no ground" = "no" + rumore.
    /// Se la frase intera non si capisce ma un pezzo si', vale quel pezzo.
    /// </summary>
    string SenzaLaSuaCoda(string testo, bool wake, bool daEco = false)
    {
        if (wake || adesso() - finitoDiParlare > TimeSpan.FromSeconds(5)) return testo;
        var ora = adesso();
        static bool Capito(Tipo t) => t is not (Tipo.NonCapito or Tipo.Altro);
        // daEco: la frase e' cominciata mentre lui parlava, quindi l'inizio e' quasi certamente la sua voce
        // ("Dimè il venti dicembre..." = "Dimmi!" + "il venti dicembre...")
        if (!daEco && Capito(Interprete.Capisci(testo, ora).Tipo)) return testo;
        // risposta a "Quando?"/"A che ora?": "domani alle 17:30" non e' un comando ma e' chiarissima, non si taglia
        if (!daEco && cervello.AspettaRisposta && DataOra.Trova(testo, ora) is { } dt && (dt.HaData || dt.HaOra)) return testo;
        foreach (var senza in MentreParla.TogliInizioSuo(testo, staDicendo))
            if (Capito(Interprete.Capisci(senza, ora).Tipo)
                // "la prima grazie", "le ultime grazie": la scelta sta davanti, non si butta per tenere solo il "grazie"
                && !(cervello.AspettaParole && Interprete.Capisci(senza, ora).Tipo is Tipo.Grazie or Tipo.Saluto))
            {
                scena.Log($"coda della sua voce + papa': {testo} -> {senza}");
                return senza;
            }
        if (!cervello.AspettaRisposta) return testo;
        var n = Testo.Normalizza(testo);
        if (RispostaInFondo.Match(n) is { Success: true } fondo && fondo.Index > 0
            && !(cervello.AspettaParole && fondo.Groups[1].Value.StartsWith("grazie"))   // "la prima grazie": la scelta sta davanti
            // "nient'altro grazie", "per ora e' tutto grazie": la parte prima e' gia' una risposta, non l'eco
            && !Regex.IsMatch(n[..fondo.Index], @"^\W*(?:no\W+)?(?:si|sì|niente|nient\W?altro|niente altro|nulla|basta|basta cosi|per ora|per ora e tutto|e tutto|a posto|apposto|tutto a posto|va bene|ok|okay|perfetto|benissimo|certo)\W*$"))
        {
            scena.Log($"eco + risposta, tengo la risposta: {testo} -> {fondo.Groups[1].Value}");
            return fondo.Groups[1].Value;
        }
        // "no ground", "si yep": la risposta e poi una parola straniera inventata sul rumore (in italiano finiscono per vocale)
        if (!cervello.MailRecente && RispostaInTesta.Match(n) is { Success: true } testa
            && MentreParla.Parole(n[testa.Length..]).All(w => w.Length >= 3 && !"aeiou".Contains(w[^1]) && w is not ("per" or "con" or "non")))
        {
            scena.Log($"risposta + rumore, tengo la risposta: {testo} -> {testa.Groups[1].Value}");
            return testa.Groups[1].Value;
        }
        return testo;
    }

    async Task Capisci(string testo, bool scritto, bool zittoSeNonCapisce = false, bool forseEco = false, bool conNome = true, bool chiamato = true, bool ecoForte = false, bool pezzo = false)
    {
        await pensatoio.Libero();
        // nel registro dell'app ogni frase che arriva al cervello, con da dove viene: serve a capire i problemi
        // (quella scritta nella barra no: solo che e' arrivata, senza le parole)
        if (scritto) scritte.Scritto(testo, adesso());
        scena.Log(Registro.Utente(testo, scritto));
        var pulito = Interprete.SenzaAttivazione(testo);
        Risposta r;
        cervello.PromemoriaAttivo = promemoriaInCorso;
        cervello.Scritto = scritto;
        cervello.ForseEco = forseEco && !scritto; cervello.EcoForte = ecoForte && forseEco && !scritto;
        cervello.PezzoEco = pezzo && !scritto;
        cervello.ConNome = conNome || scritto; cervello.Chiamato = chiamato || conNome || scritto;
        cervello.ElencoSulloSchermo = scena.RisultatiAperti;      // (si guarda qui, sul filo della finestra, prima che il cervello pensi)
        cervello.ElencoProvvisorioSulloSchermo = scena.ElencoProvvisorioAperto;
        var nascostoPrima = nascosto;
        try
        {
            var forse = await pensatoio.Pensa(() => { using (scritto ? Registro.FraseScritta() : null) return cervello.Ascolta(testo, zittoSeNonCapisce); });
            if (forse == null)
            {
                scena.Log((cervello.ParolaGenericaIgnorata ? "promemoria: una parola generica senza 'Ghiotto' non basta, continuo ("
                                                            : "senza 'Ghiotto' e non capito: resto zitto (") + (scritto ? Registro.NonRegistrato : testo) + ")");
                scena.Dettato("");
                // (una frase che non capisce - rumore, la sua voce, la TV - non fa ripartire i 30 secondi: lui non ha detto niente)
                return;
            }
            r = forse;
        }
        catch (Exception e) { scena.Log("cervello: " + (scritto ? Registro.Errore(e) : e.ToString())); r = Cervello.NonCapito(); }
        if (nascosto != nascostoPrima && !imp.GattoVisibile && !promemoriaInCorso)
        {   // lo hanno fatto sparire a mano mentre pensava: non ricompare per rispondere. Come se avesse cominciato a parlare
            // e l'avessero zittito subito: quello che c'era da fare (aprire una cosa) si fa, senza dirlo
            scena.Log("nascosto a mano mentre pensava: la risposta non si dice");
            if (r.Azione is not (Azione.Nessuna or Azione.Dormi or Azione.Ricompari)) scena.DopoAverParlato(r);
            return;
        }
        scena.RigaDelPapa(pulito.Length > 0 ? Frasi.Maiuscola(pulito) : (scritto ? testo : "Ghiotto!"));
        if (promemoriaInCorso && !QualcosaBussa) promemoriaInCorso = false;
        cervello.PromemoriaAttivo = promemoriaInCorso;
        rispostaAScritto = scritto;
        await Rispondi(r, saluto: !scritto && conNome && pulito.Trim().Length == 0);
    }

    /// <summary>Clic sul gatto: saluta.</summary>
    public Task Saluta() => Saluta("clic sul gatto");
    async Task Saluta(string come)
    {
        await pensatoio.Libero();
        // clic mentre parla (sta leggendo un elenco lungo): si zittisce subito e ascolta, come con "fermati"
        if (parlando && !salutando && !promemoriaInCorso)
        {
            scena.Log("UTENTE: clic sul gatto mentre parlava, zitto");
            Interrompi();
            modoComando = true; fineComando = adesso().AddSeconds(15);
            return;
        }
        // doppio clic (sul gatto o sull'icona), icona e tasto insieme: un saluto solo. Il secondo arriva mentre dice gia'
        // "Dimmi!" o subito dopo, senza che nel frattempo sia stato detto altro
        if (salutando || salutoFinito is DateTime sf && sf == finitoDiParlare && !parlando && adesso() - sf < TimeSpan.FromSeconds(2.5))
        {
            scena.Log("clic ripetuto sul gatto: ha gia' salutato");
            return;
        }
        scena.Log("UTENTE: " + come);
        salutando = true;
        try
        {
            cervello.ForseEco = false; cervello.EcoForte = false; cervello.PezzoEco = false; cervello.ConNome = true; cervello.Chiamato = true; cervello.Scritto = false;
            cervello.PromemoriaAttivo = promemoriaInCorso;
            await Rispondi(await pensatoio.Pensa(() => cervello.Ascolta("ghiotto")), saluto: true);
            salutoFinito = finitoDiParlare;
        }
        finally { salutando = false; }
    }
    bool salutando; DateTime? salutoFinito;
    string? dettoPrima, staDicendoSolo;
    DateTime chiamatoFinoA;   // mentre un promemoria bussa lo hanno chiamato per nome ("Ghiotto" -> "Dimmi!"): fino a quando vale

    // ================================================================ risposta
    /// <summary>avviso: e' Ghiotto che parla per conto suo (l'avviso degli impegni all'accensione), non la risposta a una frase:
    /// l'elenco delle cose appena trovate resta sullo schermo.</summary>
    public async Task Rispondi(Risposta r, bool saluto = false, bool avviso = false)
    {
        // (la risposta a una frase scritta nel registro e' una riga neutra: lo dice chi chiama, subito prima)
        bool aScritto = rispostaAScritto; rispostaAScritto = false;
        await pensatoio.Libero();
        scena.Log(Registro.Ghiotto(r, aScritto));
        // una ricerca che non trova niente: l'elenco di quella di prima non deve restare sullo schermo
        if (!avviso && cervello.AppenaCercato && r.File is not { Count: > 0 } && r.Mail is not { Count: > 0 } && r.Appuntamenti is not { Count: > 0 }) scena.NascondiRisultati();
        aspettaConferma = false;
        var mioGiro = ++giro;
        // nascosto (dopo il pisolino) e qualcuno lo chiama: prima ricompare, poi risponde
        if (!imp.GattoVisibile && r.Azione != Azione.Nascondi)
        {
            scena.Log("era nascosto: ricompare");
            imp.GattoVisibile = true; imp.Salva();
            scena.Mostrati();
            dormiAlle = null;
        }
        scena.PrimaDiParlare(r);
        var nascostoPrima = nascosto;
        await Dire(r.Testo, r.Scena == Scena.Confuso, r.Voce);
        await pensatoio.Libero();
        // mentre lo diceva e' arrivata una richiesta nuova (scritta, o detta interrompendolo) che ha gia' la sua risposta in coda:
        // il "mi nascondo" / "a dopo" di prima non vale piu' (senno' ricompare, si nasconde e risponde da nascosto)
        bool superata = mioGiro != giro;
        if (r.Azione == Azione.Dormi) { promemoriaInCorso = false; if (!superata) Avvia(Dormi()); return; }
        if (superata && r.Azione == Azione.Nascondi) { scena.Log("richiesta nuova mentre diceva che si nascondeva: resta"); return; }
        scena.DopoAverParlato(r);
        if (nascosto != nascostoPrima && !imp.GattoVisibile && !promemoriaInCorso)
        {   // lo hanno fatto sparire mentre parlava (Alt+Spazio, "Nascondi il gatto"): niente domanda aperta, niente microfono aperto
            cervello.NessunaRisposta();
            modoComando = false; dormiAlle = null; inPiedi = false;
            scena.Ascolta(ModoAscolto.ParolaMagica);
            return;
        }
        if (saluto && promemoriaInCorso) chiamatoFinoA = adesso().AddSeconds(12);
        bool aspetta = cervello.AspettaRisposta || r.Scena == Scena.Ascolta || r.Scena == Scena.Confuso;
        if (promemoriaInCorso)
        {   // mentre un promemoria bussa non cambia niente (li' ascolta sempre, e non va a dormire)
            if (aspetta)
            {
                AscoltaComando();
                cervello.RestaInAttesa();
                aspettaConferma = true; inizioAttesa = adesso();
                dormiAlle = null;
            }
            else if (scena.CalendarioAperto) scena.Ascolta(ModoAscolto.Conversa);
            else scena.Ascolta(ModoAscolto.ParolaMagica);
            return;
        }
        if (!imp.GattoVisibile)
        {   // si e' appena nascosto ("nasconditi"): da nascosto lo richiama solo il nome
            inPiedi = false;
            scena.Ascolta(scena.CalendarioAperto ? ModoAscolto.Conversa : ModoAscolto.ParolaMagica);
            return;
        }
        // E' in piedi: da adesso ascolta tutto senza il nome, che abbia fatto una domanda o no. Il timer del sonno e' gia' partito
        // (30 secondi da quando ha finito di parlare, vedi Dire): se non sente niente lo dice e torna a dormire (Tick).
        inPiedi = true; inizioAttesa = adesso();
        // ha fatto una DOMANDA sua ("a che ora?", "...: giusto?", "Quale?", "Vuoi che la apra?", "Scusa, non ho capito. Me lo ripeti?")
        bool domanda = DomandaAperta || r.Scena is Scena.Ascolta or Scena.Confuso && HaUnaDomanda(r.Testo);
        // (la domanda - anche solo "Ti serve altro?" - resta aperta finche' e' in piedi: se nessuno risponde la lascia cadere
        // quando torna a dormire. Dopo "Dimmi!" detto al nome da solo non c'e' nessuna domanda: un "no" non chiude niente)
        if (domanda || aspetta && !(saluto && !cervello.AspettaRisposta)) { cervello.RestaInAttesa(); aspettaConferma = true; }
        // dopo una domanda sua, per qualche secondo, a una risposta che non capisce dice che non ha capito (come sempre); dopo le
        // altre frasi ("Dimmi!", "... Ti serve altro?", "Ho trovato i seguenti risultati.") quello che non capisce lo lascia
        // passare in silenzio: puo' essere la TV, o gente che parla in casa
        if (domanda) AscoltaComando();
        else { modoComando = false; scena.Ascolta(ModoAscolto.Comando); }
    }

    /// <summary>Nel cervello c'e' una domanda aperta che non e' l'invito "Ti serve altro?" ("A che ora?", "...: giusto?", "Quale?").</summary>
    bool DomandaAperta => cervello.AspettaRisposta && !cervello.SoloServeAltro;
    /// <summary>La frase contiene una domanda sua, che non e' l'invito "Ti serve altro?" in fondo ("Scusa, non ho capito. Me lo ripeti?").</summary>
    static bool HaUnaDomanda(string testo) =>
        (testo.EndsWith(Cervello.FraseAltro) ? testo[..^Cervello.FraseAltro.Length] : testo).Contains('?');

    void AscoltaComando()
    {
        modoComando = true; fineComando = adesso().AddSeconds(12);
        scena.Ascolta(ModoAscolto.Comando);   // ascolta tutto; decide Sentito() cosa tenere
    }

    /// <summary>Il motore voce, dopo aver sentito il nome da solo, ha aspettato una frase e non e' arrivato niente (e' tornato da
    /// solo ad aspettare il nome). Se Ghiotto e' in piedi il microfono si riapre: resta in ascolto finche' non torna a dormire
    /// (30 secondi senza sentire niente: ci pensa <see cref="Tick"/>). Non resta piu' "sveglio in attesa" per sempre.</summary>
    public void SilenzioDopoDomanda()
    {
        if (pensatoio.Rimanda(SilenzioDopoDomanda)) return;
        if (appenaDormito != null)
        {   // e' il motore voce che, dopo il pisolino, torna ad aspettare "Ghiotto": non e' una domanda senza risposta
            appenaDormito = null;
            scena.Log("dopo il pisolino: di nuovo solo con il nome");
            return;
        }
        modoComando = false;
        if (promemoriaInCorso) return;
        if (!InPiedi) { scena.Log("nessuna frase dopo il nome"); return; }
        scena.Log("nessuna frase dopo il nome: resto in piedi ad ascoltare");
        scena.Ascolta(ModoAscolto.Comando);
    }

    /// <summary>In piedi da 30 secondi senza sentire niente: senza dire niente la domanda rimasta senza risposta non vale piu'
    /// (un "sì" detto dopo non la conferma, un appuntamento a meta' non si salva), si addormenta e sparisce. Nel secondo e mezzo
    /// in cui si sdraia lo fermano il nome, un clic (hanno la loro risposta: vedi <see cref="giro"/>) o chi si mette a scrivere.</summary>
    async Task TornaADormire()
    {
        inPiedi = false; tornandoADormire = true;
        try
        {
            cervello.NessunaRisposta();
            aspettaConferma = false; modoComando = false;
            scena.Log($"{Sonno.TotalSeconds:0} secondi senza sentire niente: torno a dormire");
            dormiAlle = null;
            await Dormi();
        }
        finally { tornandoADormire = false; }
    }

    /// <summary>Dice una frase (una alla volta). Mentre parla, quello che sente e' "eco".</summary>
    public async Task Dire(string testo, bool confuso = false, string? parlato = null)
    {
        await turno.WaitAsync();
        // l'eco della frase di prima puo' arrivare mentre dice gia' quella nuova: si confronta con tutte e due
        if (staDicendo != null && adesso() - finitoDiParlare < TimeSpan.FromSeconds(8)) dettoPrima = staDicendoSolo;
        else dettoPrima = null;
        staDicendoSolo = parlato ?? testo;
        staDicendo = dettoPrima == null ? staDicendoSolo : dettoPrima + " " + staDicendoSolo; parlando = true;
        taci = new CancellationTokenSource();
        dormiAlle = null; inizioFrase = null;
        try { await scena.Dire(testo, confuso, parlato, taci.Token); }
        catch (OperationCanceledException) { }
        catch (Exception e) { scena.Log("dire: " + e); }
        finally
        {
            // interrotto da una frase nuova a cui sta ancora pensando: "ha finito di parlare" vale da quando ha pensato
            // (prima quella risposta parte e si mette in coda dietro questa, poi questa si chiude: come quando la finestra restava bloccata)
            await pensatoio.Libero();
            finitoDiParlare = adesso();
            parlando = false;
            turno.Release();
            scena.Attivo(promemoriaInCorso);
            if (!promemoriaInCorso) dormiAlle = adesso() + Sonno;
        }
    }

    /// <summary>Da chiamare spesso (ogni secondo): dopo 30 secondi senza sentire niente lo fa tornare a dormire.</summary>
    public void Tick()
    {
        if (pensatoio.Occupato) return;      // sta pensando a una frase: il sonno si guarda al prossimo giro
        if (appenaDormito is DateTime ad && adesso() - ad >= TimeSpan.FromSeconds(SecondiDopoDormito))
        {
            appenaDormito = null;
            if (!scena.CalendarioAperto && !modoComando && !aspettaConferma && !parlando && !inPiedi) scena.Ascolta(ModoAscolto.ParolaMagica);
        }
        if (dormiAlle is not DateTime t || adesso() < t) return;
        if (promemoriaInCorso) { dormiAlle = null; return; }      // mentre bussa non dorme mai
        if (inPiedi)
        {
            // sta arrivando una frase cominciata prima che scadessero i 30 secondi: si sente fino in fondo
            if (FraseInArrivoDaPrimaDi(t)) return;
            // non puo' andare via adesso (stanno scrivendo nella barra, guardano un'anteprima aperta da li', sta parlando):
            // il timer resta armato e si riprova al prossimo giro
            if (parlando || !imp.GattoVisibile || !scena.PuoDormire) return;
            dormiAlle = null;
            Avvia(TornaADormire());
            return;
        }
        // non era in piedi a parlare con qualcuno (ha finito di bussare per un promemoria, e' ricomparso senza dire niente):
        // si addormenta e basta, senza dirlo
        dormiAlle = null;
        if (!aspettaConferma && scena.PuoDormire) Avvia(Dormi());
    }

    DateTime? appenaDormito;
    public const int SecondiDopoDormito = 15;
    // (prima valeva anche per 15 secondi dopo essersi addormentato; ora solo se il nome e' stato forse sentito: serve sempre il nome)
    bool AppenaAddormentato => forseNomeAlle is DateTime d && adesso() - d < TimeSpan.FromSeconds(SecondiDopoDormito);

    /// <summary>Il motore voce ha forse sentito "Ghiotto" (detto in fretta, poco sicuro): non si sveglia,
    /// ma per qualche secondo tiene una richiesta vera detta senza il nome (come subito dopo il pisolino).</summary>
    DateTime? forseNomeAlle;
    public void ForseNome()
    {
        if (pensatoio.Rimanda(ForseNome)) return;
        if (parlando || aspettaConferma || modoComando || promemoriaInCorso || inPiedi) return;
        // due volte di fila: e' proprio lui che chiama (lo ripete perche' non ho risposto)
        if (forseNomeAlle is DateTime prima && adesso() - prima < TimeSpan.FromSeconds(12))
        {
            forseNomeAlle = null;
            scena.Log("forse ha detto Ghiotto, due volte: mi sveglio");
            Sentito("Ehi Ghiotto", wake: true, eco: false);
            return;
        }
        forseNomeAlle = adesso();
        appenaDormito = adesso();
        scena.Log("forse ha detto Ghiotto: ascolto qualche secondo");
    }

    public async Task Dormi()
    {
        var g = giro;
        aspettaConferma = false; inPiedi = false;
        appenaDormito = adesso();
        // per 15 secondi ascolta ancora tutto (decide Sentito cosa tenere), poi solo con "Ghiotto"
        if (!scena.CalendarioAperto) scena.Ascolta(ModoAscolto.Comando);
        if (promemoriaInCorso) return;
        await attendi(TimeSpan.FromMilliseconds(1500));
        await pensatoio.Libero();
        if (!imp.GattoVisibile || promemoriaInCorso) return;
        // richiamato nel secondo e mezzo prima del pisolino (clic, "Ghiotto"): ha gia' risposto, non si addormenta piu'
        if (g != giro) { appenaDormito = null; return; }
        await scena.Addormenta();
        await pensatoio.Libero();
        // finito il pisolino si nasconde: da nascosto lo richiama solo il nome, quindi niente frasi "inventate" dalla TV
        if (g == giro && !parlando && !aspettaConferma && !promemoriaInCorso && !cervello.AspettaRisposta
            && !scena.CalendarioAperto && imp.GattoVisibile)
        {
            scena.Log("finito il pisolino: mi nascondo (mi richiama solo 'Ehi Ghiotto' o 'riappari')");
            imp.GattoVisibile = false; imp.NascostoDaSolo = true; imp.Salva();
            scena.NascondiDormendo();
            appenaDormito = null; forseNomeAlle = null;
            modoComando = false;
            scena.Ascolta(ModoAscolto.ParolaMagica);
        }
    }
    int giro;   // cresce a ogni risposta: se durante il pisolino ha gia' risposto a qualcos'altro, non si nasconde

    /// <summary>Ricompare (icona, "riappari"): rimette anche il timer del sonno.</summary>
    public void Ricomparso() => dormiAlle = adesso() + Sonno;

    /// <summary>Richiamato con Alt+Spazio o dall'icona vicino all'orologio (l'app lo ha gia' rimesso sullo schermo): si alza da
    /// solo e saluta come dopo un clic sul gatto ("Eccomi, dimmi pure."), poi ascolta come sempre: 30 secondi senza sentire
    /// niente e torna a dormire. (Prima compariva addormentato e restava li' ad aspettare un clic o il nome: un passaggio in piu'.)
    /// Se sta gia' parlando o pensando a una risposta, se un promemoria bussa o c'e' una sua domanda aperta, ricompare e
    /// basta: niente secondo saluto.</summary>
    public Task Richiamato()
    {
        Ricomparso();
        if (pensatoio.Occupato || parlando || promemoriaInCorso) return Task.CompletedTask;
        if (aspettaConferma || cervello.AspettaRisposta)
        {   // la domanda che aveva fatto e' ancora li': e' in piedi ad aspettare la risposta, come prima di sparire
            if (imp.GattoVisibile) { inPiedi = true; scena.Ascolta(ModoAscolto.Comando); }
            return Task.CompletedTask;
        }
        return Saluta("richiamato (Alt+Spazio o icona)");
    }
    /// <summary>Richiamato adesso si alzerebbe a salutare (non sta parlando ne' pensando a una risposta, nessun promemoria bussa,
    /// nessuna sua domanda e' aperta): l'app lo fa comparire sdraiato e alzarsi da solo. Senno' ricompare com'e'.</summary>
    public bool RichiamatoSaluta => !(pensatoio.Occupato || parlando || promemoriaInCorso || aspettaConferma || cervello.AspettaRisposta);

    // ================================================================ promemoria
    const string RipetiPromemoria = "Ehi! Ricordati dell'appuntamento!";
    public static string FraseRipetiPromemoria => RipetiPromemoria;

    /// <summary>Prima bussa sul vetro, POI dice "Ricordati che tra mezz'ora hai...". Continua a bussare finche' non conferma.</summary>
    public Task Promemoria(EventoPromemoria p) => Bussando(p.Testo, p.Ripetizione ? RipetiPromemoria : null);

    /// <summary>L'avviso dei giorni prima ("Ti ricordo che domani hai..."): bussa, lo dice, e continua a bussare finche' non gli
    /// rispondono "ho capito" (deciso dall'utente: come il promemoria). Ogni due minuti la sveglia glielo fa ridire, intero:
    /// chi arriva dopo deve sentire di che cosa si parla.</summary>
    public async Task Preavviso(EventoPreavviso p)
    {
        await pensatoio.Libero();
        if (!cervello.PreavvisoAperto) return;      // nel frattempo gli hanno risposto (o lo hanno mandato via)
        scena.Log(p.Ripetizione ? "avviso dei giorni prima: nessuno ha ancora risposto, lo ridice" : "avviso dei giorni prima: bussa e lo dice");
        await Bussando(p.Testo, null);
    }

    /// <summary>C'e' qualcosa che bussa e aspetta "ho capito": un promemoria non confermato o l'avviso dei giorni prima.</summary>
    bool QualcosaBussa => cervello.PreavvisoAperto || arch.NonConfermati(adesso()).Count > 0;

    async Task Bussando(string testo, string? parlato)
    {
        await pensatoio.Libero();
        var giaInCorso = promemoriaInCorso;
        // (finche' bussa valgono le regole del promemoria: ascolta sempre e non dorme; se nessuno gli risponde, alla fine si
        // riaddormenta senza dire niente, come sempre)
        promemoriaInCorso = true; inPiedi = false;
        scena.Attivo(true);
        await scena.Bussa();
        // la prima volta la frase completa (preparata in anticipo); le ripetizioni con una frase fissa gia' pronta
        await Dire(testo, parlato: parlato);
        AscoltaComando();
        if (giaInCorso) return;            // il ciclo che bussa e' gia' attivo
        // (il ciclo di un promemoria gia' confermato puo' essere ancora nei suoi 8 secondi di attesa: quando si sveglia
        // e ne trova uno nuovo deve uscire, senno' bussano in due)
        var mioCiclo = ++cicloPromemoria;
        // bussa ancora ogni ~8 secondi finche' non risponde "ho capito" (o finche' l'appuntamento e' iniziato da un po')
        while (promemoriaInCorso)
        {
            await attendi(TimeSpan.FromSeconds(8));
            await pensatoio.Libero();
            if (mioCiclo != cicloPromemoria) return;
            if (!promemoriaInCorso || !QualcosaBussa) break;
            if (turno.CurrentCount == 0) continue;   // sta parlando
            await scena.Bussa();
            if (!modoComando) AscoltaComando();
        }
        promemoriaInCorso = false;
        scena.Attivo(false);
        dormiAlle = adesso() + Sonno;
    }

    int cicloPromemoria;   // cresce a ogni ciclo di "toc toc" avviato: ne gira uno solo

    /// <summary>Il calendario grande si e' chiuso.</summary>
    public void CalendarioChiuso()
    {
        if (pensatoio.Rimanda(CalendarioChiuso)) return;
        // sta parlando: come ascoltare lo decide la risposta quando finisce (il calendario ormai e' chiuso)
        if (parlando) return;
        // sta bussando, o e' in piedi (ascolta finche' non torna a dormire), o aspetta ancora una risposta: il microfono resta aperto
        if (promemoriaInCorso || aspettaConferma || cervello.AspettaRisposta || inPiedi)
        {
            scena.Ascolta(ModoComando ? ModoAscolto.Comando : ModoAscolto.Conversa);
            return;
        }
        modoComando = false; scena.Ascolta(ModoAscolto.ParolaMagica);
    }

    /// <summary>Lo hanno fatto sparire a mano (Alt+Spazio, "Nascondi il gatto" dal pannello): smette subito di parlare,
    /// la domanda che aveva fatto non vale piu' e torna ad ascoltare solo il nome (prima continuava a parlare da invisibile
    /// e poi restava col microfono aperto su tutto quello che si diceva in casa).</summary>
    public void Nascosto()
    {
        nascosto++;
        scena.Log("nascosto a mano");
        Interrompi();
        // (se sta pensando a una frase, il resto si fa appena ha finito: il cervello non si tocca da due parti;
        // e se nel frattempo lo hanno fatto ricomparire, la risposta che sta dando resta buona)
        if (!pensatoio.Rimanda(() => { if (!imp.GattoVisibile) NascostoPoi(); })) NascostoPoi();
    }
    void NascostoPoi()
    {
        // l'avviso dei giorni prima: mandato via, non adesso (riprova piu' tardi). Il promemoria di un impegno che sta per
        // cominciare invece va avanti finche' non gli si risponde
        bool soloAvviso = promemoriaInCorso && cervello.PreavvisoAperto && arch.NonConfermati(adesso()).Count == 0;
        cervello.PreavvisoNonOra();
        if (soloAvviso) { promemoriaInCorso = false; cicloPromemoria++; scena.Attivo(false); }
        if (promemoriaInCorso) return;       // sta bussando per un promemoria: quello va avanti finche' non gli si risponde
        cervello.NessunaRisposta();
        modoComando = false; aspettaConferma = false; inPiedi = false; dormiAlle = null;
        appenaDormito = null; forseNomeAlle = null;
        scena.Ascolta(ModoAscolto.ParolaMagica);
    }
    int nascosto;   // cresce ogni volta che lo nascondono a mano: la risposta che stava dicendo non riapre il microfono
}
