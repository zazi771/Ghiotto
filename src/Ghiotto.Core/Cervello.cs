using System.Text.RegularExpressions;

namespace Ghiotto.Core;

public enum Scena { Parla, Confuso, Ascolta, Nessuna }
public enum Azione { Nessuna, Nascondi, Ricompari, WhatsApp, ApriFile, ApriMail, ApriImpostazioni, ApriCalendario, Dormi, Volume, Grandezza, Chiudi, Apri }

/// <summary>Cosa deve fare l'interfaccia dopo una frase del papa'.</summary>
public sealed record Risposta(string Testo, Scena Scena = Scena.Parla, Azione Azione = Azione.Nessuna, string? Dato = null,
                              DateOnly? Calendario = null, long? Evidenzia = null, bool CalendarioModificato = false,
                              IReadOnlyList<MailTrovata>? Mail = null, string? MailCercata = null,
                              IReadOnlyList<FileTrovato>? File = null, string? FileCercato = null)
{
    /// <summary>Quello che dice a voce, se e' piu' corto di quello che scrive (l'elenco delle cose trovate si vede gia': non lo legge).</summary>
    public string? Voce { get; init; }
    /// <summary>Gli appuntamenti trovati cercando nel calendario (tasto "Calendario"): si mostrano nella finestra dei risultati,
    /// come le mail e le cose del computer.</summary>
    public IReadOnlyList<Appuntamento>? Appuntamenti { get; init; }
    /// <summary>Le parole cercate nel calendario (per il titolo della finestra dei risultati).</summary>
    public string? AppuntamentiCercati { get; init; }
    /// <summary>Dopo questa frase non chiede "Ti serve altro?": sta aspettando un'altra cosa (il "ho capito" all'avviso dei
    /// giorni prima, che ha appena ridetto).</summary>
    public bool SenzaAltro { get; init; }
}

/// <summary>Un risultato della ricerca nelle mail (dato dal modulo mail).</summary>
public sealed record MailTrovata(DateTime Data, string Mittente, string Oggetto, IReadOnlyList<string> Allegati, string? FileDaAprire,
                                 Func<string?>? EstraiAllegato = null, Func<string?>? SalvaMail = null)
{
    /// <summary>Il file dell'allegato da aprire: gia' pronto, o estratto adesso dalla posta.</summary>
    public string? Allegato() => FileDaAprire ?? EstraiAllegato?.Invoke();
    /// <summary>La mail per intero, da LEGGERE senza aprirla (l'anteprima con la barra spaziatrice sulla riga). null = non si puo'.</summary>
    public Func<MailLetta?>? Leggi { get; init; }
}

/// <summary>Una mail letta per intero per l'anteprima: chi la manda, a chi, quando, il testo. Solo da leggere.</summary>
public sealed record MailLetta(string Da, string A, string Oggetto, DateTime Data, string Testo, IReadOnlyList<string> Allegati);

public interface ICercaMail
{
    IReadOnlyList<MailTrovata> Cerca(string domanda, int max = 5, DateTime? da = null, DateTime? a = null);
    /// <summary>Corregge le parole scritte o capite male con quelle vere della posta ("payapl" -> "paypal").</summary>
    string Correggi(string domanda) => domanda;
    /// <summary>Come Cerca, ma conta anche le mail che hanno la parola solo dentro il testo (per "ce ne sono altre?").</summary>
    IReadOnlyList<MailTrovata> CercaOvunque(string domanda, int max = 40, DateTime? da = null, DateTime? a = null) => Cerca(domanda, max, da, a);
    /// <summary>Solo le mail che hanno TUTTE le parole (mittente, destinatari, oggetto, testo): per restringere il campo.</summary>
    IReadOnlyList<MailTrovata> CercaTutte(string domanda, int max = 40, DateTime? da = null, DateTime? a = null) => Cerca(domanda, max, da, a);
    /// <summary>Per l'elenco che compare mentre si scrive col tasto Email acceso (senza Invio): come Cerca, ma senza preparare
    /// niente su disco (l'allegato della prima mail si estrae solo se ci si clicca sopra).</summary>
    IReadOnlyList<MailTrovata> CercaMentreScrive(string domanda, int max = 40, DateTime? da = null, DateTime? a = null) => Cerca(domanda, max, da, a);
    /// <summary>Questa posta sa distinguere chi manda da chi riceve (allora, restringendo, di un nome detto da solo si chiede
    /// "e' il mittente o il destinatario?").</summary>
    bool DistingueLePersone => false;
    /// <summary>Per restringere il campo quando si sa chi e' chi: le mail (con TUTTE le parole, nel periodo) mandate DA quel
    /// mittente e/o A quel destinatario (null = non conta).</summary>
    IReadOnlyList<MailTrovata> CercaPersone(string parole, string? mittente, string? destinatario, int max = 40, DateTime? da = null, DateTime? a = null)
        => Array.Empty<MailTrovata>();
}

/// <summary>Il "cervello" di Ghiotto: riceve una frase, decide cosa rispondere e cosa fare. Nessuna dipendenza da Windows.</summary>
public sealed partial class Cervello
{
    readonly Archivio arch; readonly Impostazioni imp; readonly ICercaMail? mail;
    readonly Func<DateTime> adesso;
    Func<bool, Risposta>? inAttesa;               // domanda si'/no in sospeso
    Func<string, Risposta?>? attesaTesto;          // domanda aperta in sospeso ("a che ora?")

    bool chiestoAltro;                             // ha appena chiesto "Ti serve altro?"
    public event Action? CalendarioCambiato;
    /// <summary>Il classificatore di frasi (modello locale): tipo di frase + sicurezza 0..1. Facoltativo.</summary>
    public Func<string, (string tipo, float sicurezza)?>? Classificatore { get; set; }
    /// <summary>True se ha appena chiesto "Ti serve altro?": se non risponde, il gatto torna a dormire.</summary>
    public bool HaChiestoAltro => chiestoAltro;
    /// <summary>L'unica domanda aperta e' "Ti serve altro?" (nessun "giusto?", "Cancello...?", "A che ora?" in sospeso).</summary>
    public bool SoloServeAltro => chiestoAltro && inAttesa == null && attesaTesto == null;
    public const string FraseAltro = "Ti serve altro?";
    public const string FraseNonSo = "Questo non lo so fare. Io ti ricordo gli appuntamenti, mi segno le cose e cerco nelle mail.";
    public const string FraseDormo = "Va bene, a dopo!";

    /// <summary>La ricerca nel computer (file, programmi, impostazioni). Facoltativa.</summary>
    public ICercaFile? Computer { get; set; }

    public Cervello(Archivio a, Impostazioni i, ICercaMail? m = null, Func<DateTime>? now = null)
    {
        arch = a; imp = i; mail = m; adesso = now ?? (() => DateTime.Now);
        // l'archivio prepara le volte degli impegni che si ripetono "da adesso": il suo orologio e' lo stesso del cervello
        if (now != null) a.Adesso = now;
    }

    /// <summary>Il gatto sta bussando per un promemoria: solo allora "ok" vuol dire "ho capito il promemoria" (e va a dormire).</summary>
    public bool PromemoriaAttivo { get; set; } = true;
    /// <summary>C'e' una domanda aperta che vuole una risposta a parole (una scelta, una data), non un si'/no.</summary>
    public bool AspettaParole => attesaTesto != null;
    public bool AspettaRisposta => inAttesa != null || attesaTesto != null || chiestoAltro;
    /// <summary>Il papa' non ha risposto: dimentica le domande in sospeso.</summary>
    public void NessunaRisposta() { inAttesa = null; attesaTesto = null; chiestoAltro = false; }
    /// <summary>Nessuno ha risposto ma il gatto resta sveglio: se non c'e' una domanda aperta, vale come "Ti serve altro?".</summary>
    /// (solo se l'ultima cosa detta era davvero "Ti serve altro?": dopo "Dimmi!" un "no" non lo manda a dormire)
    public void RestaInAttesa() { if (!AspettaRisposta && ultimaChiedevaAltro) chiestoAltro = true; }
    bool ultimaChiedevaAltro;

    public Risposta Ascolta(string frase) => Ascolta(frase, false);

    /// <summary>zittoSeNonCapisce: frase sentita senza il nome (puo' essere la TV o qualcuno in casa):
    /// se non la capisce non risponde "non ho capito" e resta tutto com'era (ritorna null).</summary>
    string fraseAscoltata = "";
    bool senzaNome;   // frase sentita senza "Ehi Ghiotto" (puo' essere la TV): niente ricerche nel computer a caso

    /// <summary>La frase (senza il nome) e' cominciata mentre Ghiotto parlava o e' arrivata subito dopo: puo' essere la sua
    /// stessa voce capita male. Allora una ricerca parte solo se la frase comincia con una richiesta chiara ("cerca...",
    /// "fammi vedere..."): mai dalle parole sciolte dopo "Vuoi che restringa il campo?".</summary>
    public bool ForseEco { get; set; }
    /// <summary>La frase e' cominciata MENTRE Ghiotto parlava: quasi certamente e' la sua voce (non solo "gli somiglia").</summary>
    public bool EcoForte { get; set; }
    /// <summary>La frase e' un pezzo di fila di quello che lui ha appena detto: vale solo come risposta precisa a una domanda aperta.</summary>
    public bool PezzoEco { get; set; }
    /// <summary>La frase e' scritta o detta col nome ("Ehi Ghiotto..."). Falso = sentita senza nome.</summary>
    public bool ConNome { get; set; } = true;
    /// <summary>Col nome, scritta, oppure detta nei pochi secondi in cui Ghiotto ha appena chiesto/salutato e ascolta.</summary>
    public bool Chiamato { get; set; } = true;
    /// <summary>La frase e' fatta solo di parole che Ghiotto ha appena detto (anche capite male): e' la sua voce.</summary>
    bool SoloSue(string frase)
    {
        if (ultimaDetta == null || Scritto || ConNome) return false;
        var sue = new HashSet<string>(MentreParla.Parole(ultimaDetta.Testo));
        var lunghe = MentreParla.Parole(Interprete.SenzaAttivazione(frase)).Where(w => w.Length >= 4).ToList();
        return lunghe.Count > 0 && lunghe.All(w => MentreParla.SuaLarga(w, sue));
    }
    /// <summary>La frase (senza nome, a voce) e' la sua stessa voce risentita: un pezzo di fila di quello che ha appena detto
    /// (anche storpiato: "ora devi anda dal nota") o fatta solo di parole sue. Senza limite di secondi: non dice niente di nuovo.</summary>
    bool vocePropria;      // la frase di adesso e' stata riconosciuta come la sua voce risentita (SuaVoce) davanti a una domanda aperta
    bool SuaVoce(string frase) => !ConNome && !Scritto && ultimaDetta != null
        && (PezzoEco || SoloSue(frase) || MentreParla.PezzoSuo(frase, ultimaDetta.Testo));
    static readonly Regex RichiestaChiara = new(@"^(e |ma |allora |poi |ok |si |ghiotto |ehi ghiotto )*(cerca\w*|trova(mi|la|le|lo|li|mela|mele|melo)?|fammi|mostra\w*|leggi\w*|apri\w*|guarda|controlla|vedi|dimmi|ci sono|sono arrivat\w*|e arrivat\w*|voglio|vorrei|mi serve|mi servono|dov\w*|quando|chi|che cosa|cosa|quali?|quant\w*)\b");
    static readonly Regex RispostaCorta = new(@"^(s[iì]|no|ok|okay|va bene|certo|esatto|giusto|basta|niente|nulla|grazie|no grazie|si grazie|ok grazie|va bene grazie|nient altro|niente altro|a posto|apposto)( s[iì]| no| grazie| dai| certo)*$");
    /// <summary>La frase sospetta (ForseEco) e' fatta solo di parole sue, anche capite male: e' la sua voce, si ignora.
    /// Un "si'/no/ok" che lui non ha detto, una richiesta chiara o parole nuove sono invece del papa'.</summary>
    bool EcoDaIgnorare(string frase)
    {
        if (!ForseEco || Scritto) return false;
        var n = Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"[^a-z0-9ì ]+", " "), @"\s+", " ").Trim();
        if (RichiestaChiara.IsMatch(n)) return false;
        var sue = new HashSet<string>(MentreParla.Parole(ultimaDetta?.Testo ?? ""));
        var parole = MentreParla.Parole(n).ToList();
        if (parole.Any(w => w is "si" or "no" or "ok" or "okay" && !sue.Contains(w))) return false;
        var lunghe = parole.Where(w => w.Length >= 4).ToList();
        bool domandaAperta = inAttesa != null || attesaTesto != null;
        // "la piu' recente" dopo "La piu' recente e' di giovedi'...": con una domanda aperta puo' essere la risposta vera
        if (lunghe.Count > 0 && lunghe.All(w => MentreParla.SuaLarga(w, sue)))
        {
            if (EcoForte) return true;
            // finito di parlare da poco: e' la sua voce solo se anche le parolette sono sue
            // ("non serve che me lo ricordi" dopo "Te lo ricordo... Ti serve altro?" e' del papa')
            return !domandaAperta && parole.Where(w => w.Length < 4).All(sue.Contains);
        }
        // cominciata mentre parlava e fatta solo di parolette ("che ci e"): niente da tenere, a meno che sia una data o un'ora
        if (EcoForte && lunghe.Count == 0) return !(domandaAperta && DataOra.Trova(frase, adesso()) is { } d && (d.HaData || d.HaOra));
        return false;
    }
    bool EcoSenzaRichiesta(string frase) => (ForseEco || !Chiamato) && !Scritto && !RichiestaChiara.IsMatch(Testo.Normalizza(Interprete.SenzaAttivazione(frase)));

    /// <summary>La frase arriva dalla barra (scritta), non dalla voce.</summary>
    public bool Scritto { get; set; }

    /// <summary>Il tasto acceso sotto la barra: "app", "cartelle", "file", "email", "video", "musica", "foto", "calendario"
    /// (vuoto = nessuno). Con un tasto acceso, quello che si SCRIVE e' una ricerca in quel posto, anche senza "cerca";
    /// e le ricerche dette A VOCE ("cerca ...", "trova ...", "fammi vedere le foto di ...") si fanno solo li'.</summary>
    public string FiltroCerca { get; set; } = "";
    /// <summary>L'elenco dei risultati e' ancora sullo schermo (lo dice l'app; la finestra si chiude da sola dopo qualche minuto).
    /// Un numero da solo ("2", "il 2", "due") sceglie dall'elenco solo finche' l'elenco si vede.</summary>
    public bool ElencoSulloSchermo { get; set; } = true;

    // ---------------------------------------------------------------- l'elenco provvisorio (mentre si scrive, senza Invio)
    /// <summary>Sullo schermo adesso c'e' l'elenco PROVVISORIO: quello che compare mentre il papa' scrive nella barra, senza Invio,
    /// coi numeri rossi come l'elenco vero (lo dice l'app, come per <see cref="ElencoSulloSchermo"/>).</summary>
    public bool ElencoProvvisorioSulloSchermo { get; set; }
    // quello che l'app ci ha messo, nell'ordine dei numeri rossi: le cose del computer, o gli impegni (tasto Calendario), o le mail
    // (tasto Email) con le parole scritte; tutti e tre vuoti = c'e' ma non ha righe da scegliere ("Niente tra i video")
    IReadOnlyList<FileTrovato>? vivoCose; List<Appuntamento>? vivoImpegni; IReadOnlyList<MailTrovata>? vivoMail; string vivoParole = "";
    object? vivoPreso;                          // l'elenco provvisorio da cui adesso si sceglie (uno dei tre qui sopra, preso a una scelta detta a voce)
    Func<string, Risposta?>? domandaElenco;     // la domanda aperta che parla dell'elenco dei risultati ("Quale? Dimmi il numero.")

    /// <summary>Per l'app: che cosa c'e' adesso nell'elenco provvisorio. Qui si prende solo nota: l'elenco che il cervello conosce
    /// resta quello dell'ultima ricerca mandata, finche' il papa' non sceglie A VOCE con l'elenco provvisorio davanti
    /// ("Ehi Ghiotto, apri la seconda"): allora si sceglie da quello che vede (vedi <see cref="ElencoDaCuiSceglie"/>).</summary>
    public void ElencoDalVivo(IReadOnlyList<FileTrovato>? cose, IReadOnlyList<Appuntamento>? impegni = null, IReadOnlyList<MailTrovata>? mail = null, string parole = "")
    {
        vivoCose = cose is { Count: > 0 } ? cose.ToList() : null;
        vivoImpegni = vivoCose == null && impegni is { Count: > 0 } ? impegni.ToList() : null;
        vivoMail = vivoCose == null && vivoImpegni == null && mail is { Count: > 0 } ? mail.ToList() : null;
        vivoParole = vivoMail != null ? parole : "";
    }

    /// <summary>Prima di capire una frase: da quale elenco si sceglie? Di solito da quello dell'ultima ricerca, come sempre. Ma se
    /// sullo schermo c'e' l'elenco provvisorio e la frase DETTA sceglie una riga ("apri la seconda", "la prima", "2", "aprila"),
    /// parla di quello che il papa' vede: l'elenco provvisorio prende il posto di quello di prima. Quando poi cambia (ha scritto
    /// ancora) vale quello nuovo, e quando se ne va non ne resta niente da scegliere. Quello che si SCRIVE non sceglie mai
    /// dall'elenco provvisorio: nella barra un numero e' testo, e con Invio quell'elenco se ne va.</summary>
    void ElencoDaCuiSceglie(string frase)
    {
        bool preso = vivoPreso != null && (ReferenceEquals(fileTrovati, vivoPreso) || ReferenceEquals(appTrovati, vivoPreso) || ReferenceEquals(mailTrovate, vivoPreso));
        if (!preso) vivoPreso = null;      // (una ricerca vera ne ha preso il posto)
        bool siVede = ElencoProvvisorioSulloSchermo && !Scritto;
        object? oraSulloSchermo = (object?)vivoCose ?? (object?)vivoImpegni ?? vivoMail;
        if (preso && (!siVede || !ReferenceEquals(vivoPreso, oraSulloSchermo)))
        {   // se n'e' andato, o non e' piu' quello: non ne resta niente (nemmeno la domanda "Quale? Dimmi il numero.")
            if (ReferenceEquals(mailTrovate, vivoPreso)) ultimaMail = null;
            ElencoTolto();
            if (attesaTesto != null && ReferenceEquals(attesaTesto, domandaElenco)) attesaTesto = null;
            vivoPreso = null; preso = false;
        }
        if (preso) { ElencoSulloSchermo = true; return; }
        if (!siVede || ForseEco || PezzoEco || EcoForte || !PareUnaScelta(frase)) return;
        // (un'altra domanda aperta - "A che ora?", "... giusto?", "Quale cancello?" - resta la sua: "due", "la seconda" rispondono a quella)
        bool domandaSullElenco = attesaTesto == null || restringiAperto || ReferenceEquals(attesaTesto, domandaElenco);
        if (!domandaSullElenco || inAttesa != null && !ReferenceEquals(inAttesa, attesaFile) && !ReferenceEquals(inAttesa, attesaRestringi)) return;
        ElencoTolto(); attesaTesto = null; ultimaMail = null; restringiAperto = false;
        if (vivoCose != null) { fileTrovati = vivoCose; ElencoFileMostrato(); }
        else if (vivoImpegni != null) { appTrovati = vivoImpegni; appTrovatiT = adesso(); appTrovatiFrase = frasiSentite; }
        else if (vivoMail != null) { mailTrovate = vivoMail; ultimaMail = vivoParole; ultimaMailT = adesso(); ultimoPeriodo = null; ultimaMailFrase = frasiSentite; }
        vivoPreso = oraSulloSchermo;
        if (vivoPreso != null) ElencoSulloSchermo = true;
    }

    /// <summary>La frase (tutta) sceglie una riga da un elenco: "apri la seconda", "la prima", "il 2", "numero 3", "due", "aprila",
    /// "aprile", "la più vecchia"; per le mail anche "quella di novembre", "quella con l'allegato".</summary>
    bool PareUnaScelta(string frase)
    {
        if (Elenchi.Quale(frase) is not null) return true;
        var n = Elenchi.Piatta(frase);
        return ApriQuella.IsMatch(n) || AprileElenco.IsMatch(n) || ScegliFile.IsMatch(n) || ScegliFilePerData.IsMatch(n)
            || vivoMail != null && Regex.IsMatch(n, @"^(?:e |allora |si |ok )?(?:(?:la |l |quella )?(?:piu recente|piu vecchia|meno recente)(?: mail| email| e mail)?|quella (?:di|del|dell|con|che|da|dal|della|dello)\b.*)$");
    }
    static readonly Regex ParoleMail = new(@"\b(mail|mails|email|e mail|posta)\b");

    // la frase che ha fatto l'ultima ricerca (nel computer o nella posta)
    int frasiSentite, ultimaRicercaFrase = -1;
    /// <summary>L'ultima frase era una ricerca (nel computer o nella posta).</summary>
    /// (solo la frase che ha fatto la ricerca: "Dimmi!" detto dopo, con l'elenco ancora accanto, non e' una ricerca andata a vuoto)
    public bool AppenaCercato { get; private set; }
    static readonly Regex InizioCerca = new(@"^\s*((e|ma|allora)\s+)?(mi\s+)?(cerca|cercami|trova|trovami)\s+((il|lo|la|i|gli|le|un|una|uno)\s+|l['’]\s*)?", RegexOptions.IgnoreCase);
    static readonly Regex PezzoMail = new(@"\b((nella|nelle|tra le|fra le|la|le|una|delle|l['’])\s*)?(mail|mails|email|e-mail|e mail|posta)\b(\s+(di|del|dello|della|dei|degli|delle|su|sul|sulla|con|da|dal|dalla)\b|\s+dell['’])?\s*", RegexOptions.IgnoreCase);

    /// <summary>A voce, dopo una ricerca nel computer con piu' risultati, dice solo questo (l'elenco e' sullo schermo).</summary>
    public static string FraseTrovati(string simili = "") => simili + "Ho trovato i seguenti risultati.";

    /// <summary>Che cosa e' successo premendo un tasto sotto la barra con la barra vuota (vedi <see cref="TastoABarraVuota"/>).</summary>
    public enum TastoVuoto { Niente, Acceso, ElencoTolto }

    /// <summary>
    /// Un tasto sotto la barra e' stato premuto con la barra VUOTA. Non c'e' niente da cercare: la ricerca di prima NON si rifa'
    /// (prima si rifaceva li', e spegnendo il tasto tornava l'elenco vecchio: chiesto dall'utente di toglierlo). Ghiotto NON dice
    /// niente (l'avviso "Non hai ancora scritto niente: scrivi cosa cerco..." e' stato tolto: chiesto dall'utente). Se il tasto si e'
    /// acceso, l'elenco di prima se ne va dallo schermo; se si e' spento, niente.
    /// Niente = non tocca niente (tasto spento, bussa un promemoria, c'e' una sua domanda in sospeso: quella resta);
    /// Acceso = tasto acceso, non c'era nessun elenco; ElencoTolto = tasto acceso e l'elenco di prima (con le sue domande) se n'e' andato.
    /// </summary>
    public TastoVuoto TastoABarraVuota()
    {
        if (PromemoriaAttivo) return TastoVuoto.Niente;
        // una sua domanda vera in sospeso resta ("...giusto?", "Li cancello tutti?", "Che mail cerchi?"). Non contano
        // le domande che riguardano l'elenco di prima ("Vuoi che la apra?", "dimmi mittente, destinatario...", "Quale? Dimmi il
        // numero."): quelle se ne vanno con l'elenco
        // (con il "Vuoi che la apra?" di una cosa sola trovata c'e' anche la scelta a parole: e' la stessa domanda)
        bool offertaFile = inAttesa != null && ReferenceEquals(inAttesa, attesaFile);
        bool soloSullElenco = (inAttesa == null || offertaFile || ReferenceEquals(inAttesa, attesaRestringi))
                           && (attesaTesto == null || offertaFile || restringiAperto || ReferenceEquals(attesaTesto, domandaElenco));
        if (!soloSullElenco) return TastoVuoto.Niente;
        if (FiltroCerca is not ("app" or "cartelle" or "file" or "email" or "calendario" or "video" or "musica" or "foto")) return TastoVuoto.Niente;
        // l'elenco di prima se ne va dallo schermo (deciso dall'utente: nella barra non c'e' scritto niente, non c'e' niente da
        // mostrare) e con lui quello che lo riguardava: dopo, "la seconda" o un "si'" non aprono piu' niente da li'
        bool cEra = fileTrovati != null || mailTrovate != null || appTrovati != null || inAttesa != null || attesaTesto != null;
        ElencoTolto();
        attesaTesto = null;
        return cEra ? TastoVuoto.ElencoTolto : TastoVuoto.Acceso;
    }

    static bool SenzaElenco(Risposta r) => r.File is not { Count: > 0 } && r.Mail is not { Count: > 0 } && r.Appuntamenti is not { Count: > 0 };
    /// <summary>Una ricerca non ha trovato niente (o ha aperto subito una cosa): l'elenco di prima sparisce dallo schermo
    /// (Conversazione.Rispondi), e allora non si puo' piu' "aprire": "la seconda", "aprila" non parlano piu' di quello.
    /// (L'ultima parola cercata nella posta resta: "ho detto paypal, non ebay" rifa' ancora la ricerca.)</summary>
    void ElencoTolto()
    {
        fileTrovati = null; mailTrovate = null; appTrovati = null;
        if (inAttesa != null && (ReferenceEquals(inAttesa, attesaFile) || ReferenceEquals(inAttesa, attesaRestringi))) inAttesa = null;
        if (restringiAperto) { attesaTesto = null; restringiAperto = false; }
    }

    public Risposta? Ascolta(string frase, bool zittoSeNonCapisce)
    {
        AppenaCercato = false; ParolaGenericaIgnorata = false;
        var r = AscoltaFrase(frase, zittoSeNonCapisce);
        return r;
    }

    Risposta? AscoltaFrase(string frase, bool zittoSeNonCapisce)
    {
        if (EcoDaIgnorare(frase)) return zittoSeNonCapisce ? null : NonCapito();
        if (PezzoEco && !Scritto && attesaTesto == null)
        {   // un pezzo della sua frase: senza una domanda aperta e' la sua voce; con un "giusto?" aperto vale solo si'/no
            var tp = Interprete.Capisci(frase, adesso()).Tipo;
            // ("giusto il 3 gennaio" dopo "... al 3 gennaio, giusto?": un si' che ripete le sue parole e' sempre un si')
            bool siConData = inAttesa != null && Regex.IsMatch(Testo.Normalizza(Interprete.SoloSenzaNome(frase)), @"^(si|esatto|esattamente|giusto|certo|confermo)\W+\w");
            // ("cancella", "no non cancellare" dopo "Cancello il dentista...?": rispondono a quella domanda)
            bool aCancello = inAttesa != null && ReferenceEquals(inAttesa, attesaCancella) && !PromemoriaAttivo && RispostaACancello(frase) != null;
            // ("a gennaio" dopo "... al 14 gennaio, giusto?": con la preposizione, che lui non ha detto, e' la risposta del papa')
            bool meseConPrep = inAttesa != null && ReferenceEquals(inAttesa, attesaProposta) && propostaData is { HaData: true }
                && Regex.IsMatch(Testo.Normalizza(Interprete.SoloSenzaNome(frase)).Trim(' ', '.', '!', '?', ','), @"^(a|ad|di|in|per) (gennaio|febbraio|marzo|aprile|maggio|giugno|luglio|agosto|settembre|ottobre|novembre|dicembre)$");
            // ("voglio sapere gli appuntamenti di dicembre" dopo "Vuoi sapere gli appuntamenti di dicembre?", "mi serve altro" dopo
            // "Ti serve altro?": ripetono la sua domanda in prima persona, e' il papa' che dice di si')
            bool siInPrimaPersona = !EcoForte && (RispostaAlMese(frase) == true || chiestoAltro && inAttesa == null && SiServeAltro.IsMatch(Piatta(frase)));
            // ("no, solo questo" dopo "Cancello ... tutte le volte?": col no davanti, che lui non ha detto, e' il papa' che ci ha ripensato)
            bool ciRipensa = RipensaLaPortata(frase);
            // ("vado a prendere la pastiglia" mentre bussa "devi prendere la pastiglia": le parole della cosa sono per forza anche
            // le sue, ma "vado a" lui non l'ha detto: e' il papa' che dice di farla)
            bool dellaCosa = PromemoriaAttivo && !EcoForte && DiceDellaCosaPerNome(frase, adesso());
            if (!siConData && !aCancello && !meseConPrep && !siInPrimaPersona && !ciRipensa && !dellaCosa && !((inAttesa != null || PromemoriaAttivo) && tp is Tipo.Conferma or Tipo.Rifiuto)) return zittoSeNonCapisce ? null : NonCapito();
        }
        // "Ehi Ghiotto" da solo con una domanda aperta: risponde, ma la domanda resta
        if (!Scritto && (inAttesa != null || attesaTesto != null) && Interprete.HaAttivazione(frase)
            && Interprete.SenzaAttivazione(frase).Trim(' ', '.', '!', '?', ',').Length == 0)
            return new("Dimmi!", Scena.Ascolta);
        senzaNome = zittoSeNonCapisce; frasiSentite++; vocePropria = false;
        fraseAscoltata = Testo.Normalizza(frase);
        ElencoDaCuiSceglie(frase);
        // "ripeti", "cosa hai detto?", "non ho capito": ridice l'ultima cosa (le domande in sospeso restano aperte)
        if (ultimaDetta != null && adesso() - ultimaDettaT < TimeSpan.FromMinutes(10) && Ripeti.IsMatch(Testo.Normalizza(Interprete.SenzaAttivazione(frase)).Trim()))
            return ultimaDetta with { Azione = Azione.Nessuna };
        // "che impegni ho domani?" -> "e il giorno dopo?": il giorno dopo quello appena mostrato
        if (!PromemoriaAttivo && ultimaDetta?.Calendario is DateOnly visto && adesso() - ultimaDettaT < TimeSpan.FromMinutes(10)
            && Regex.Match(Testo.Normalizza(Interprete.SenzaAttivazione(frase)).Trim(), @"^(e |ma |allora )?(il giorno (dopo|seguente|successivo|prima|precedente)|l indomani|quello dopo|quello prima)( ancora)?$") is { Success: true } gd)
        {
            var avanti = !Regex.IsMatch(gd.Value, @"\b(prima|precedente)\b");
            var g = visto.AddDays(avanti ? 1 : -1).ToDateTime(TimeOnly.MinValue);
            var r0 = Chiudi(Impegni(new Comando(Tipo.ImpegniDelGiorno, frase, new DataTrovata(g, false, true, "", null)), adesso()));
            if (r0.Testo.Length > 0) { ultimaDetta = r0; ultimaDettaT = adesso(); }
            return r0;
        }
        if (!PromemoriaAttivo && ultimaDetta != null && adesso() - ultimaDettaT < TimeSpan.FromMinutes(10) && Seguito(frase) is Risposta seguito)
        {
            if (seguito.Testo.Length > 0) { ultimaDetta = seguito; ultimaDettaT = adesso(); }
            return seguito;
        }
        var (a, b, c) = (inAttesa, attesaTesto, chiestoAltro);
        var (corrPrima, restrPrima) = (correggiAttesa, restringiAperto);
        var (ucPrima, emPrima) = (ultimoCreato, elencoMostrato);
        Risposta r;
        // con un tasto filtro acceso anche dopo un elenco ("Vuoi che la apra?") quello che si scrive e' un'altra ricerca li',
        // a meno che sia la risposta all'elenco ("si'", "no", "la seconda", "aprila")
        bool dopoElenco = a != null && ReferenceEquals(a, attesaFile) && !RispostaAllElenco(frase);
        // (quello che si dice A VOCE resta una frase come le altre: se e' una ricerca, il tasto acceso la manda li' quando
        // si arriva a farla - vedi CercaDoveDiceIlTasto)
        if (Scritto && FiltroCerca.Length > 0 && (a == null && b == null || dopoElenco) && Testo.Normalizza(frase).Length >= MinLettereConFiltro && !ComandoChiaro(frase) && !SoloCerca(frase)
            // ("2", "la seconda", "aprila" con l'elenco accanto scelgono da quello: non sono un'altra ricerca)
            && !SceltaDallElenco(frase, adesso()))
        {
            if (dopoElenco) { inAttesa = null; attesaTesto = null; chiestoAltro = false; }
            if (FiltroCerca == "email")
                // (una lettera sola - "a", "e" - dentro "cerca la mail a" sarebbe una parola vuota: e' l'inizio della parola cercata)
                r = Testo.Normalizza(frase).Trim() is { Length: 1 } lettera
                    ? Chiudi(CercaMailCon(lettera, null, parolaEsatta: true))
                    : Chiudi(Capisci(ParoleMail.IsMatch(Testo.Normalizza(frase)) ? frase : "cerca la mail " + frase));
            else if (FiltroCerca == "calendario")
                r = Chiudi(CercaCalendario(frase));
            else if (Computer is { } pc)
            {
                pc.Filtro = FiltroCerca;
                try { r = Chiudi(CercaFile(new Comando(Tipo.CercaFile, frase))!); } finally { pc.Filtro = ""; }
            }
            else r = Chiudi(Capisci(frase));
        }
        else r = Chiudi(Capisci(frase));
        if (!ReferenceEquals(elencoMostrato, emPrima) && elencoMostrato != null) { elencoT = adesso(); elencoFrase = frasiSentite; }
        // l'appuntamento di cui si sta parlando: "lo", "la", "quello" nella frase dopo vogliono dire lui
        if (r.Evidenzia is long eid && arch.PerId(eid) is { Cancellato: false } ea) { riferito = ea; riferitoT = adesso(); riferitoFrase = frasiSentite; }
        // (anche l'unico trovato col tasto Calendario: "Ho trovato un appuntamento: ..." -> "cancellalo" e' quello; con piu' d'uno nessuno)
        else if (r.Appuntamenti is { Count: > 0 } cercati) { riferito = cercati.Count == 1 ? cercati[0] : null; riferitoT = adesso(); riferitoFrase = frasiSentite; }
        else if (!ReferenceEquals(elencoMostrato, emPrima) && elencoMostrato != null)
        { riferito = elencoMostrato.Count == 1 ? elencoMostrato[0] : null; riferitoT = adesso(); riferitoFrase = frasiSentite; }
        else if (!ReferenceEquals(ultimoCreato, ucPrima) && ultimoCreato != null) { riferito = ultimoCreato; riferitoT = adesso(); riferitoFrase = frasiSentite; }
        // (alla sua stessa voce risentita davanti a una domanda aperta non risponde mai, nemmeno "non ho capito": parlerebbe da solo)
        // (e nemmeno alla parola generica sentita senza il nome mentre il promemoria bussa: il promemoria continua)
        if (ParolaGenericaIgnorata || (zittoSeNonCapisce || vocePropria && r.Testo == NonCapito().Testo) && (r.Testo == NonCapito().Testo || r.Testo.StartsWith(FraseNonSo)))
        {
            (inAttesa, attesaTesto, chiestoAltro) = (a, b, c);
            (correggiAttesa, restringiAperto) = (corrPrima, restrPrima);
            frasiSentite--;      // come se non fosse mai arrivata (il tasto filtro deve ancora valere per la ricerca di prima)
            return null;
        }
        // senza il nome una frase non capita (la TV, gente in casa) non butta via la domanda aperta: risponde "non ho capito"
        // (se sta ascoltando) e la domanda resta li' ("A che ora?" -> "restate con noi" -> "alle dieci")
        if (SenzaNomeAVoce && !PromemoriaAttivo && r.Testo == NonCapito().Testo && (a != null || b != null || c) && inAttesa == null && attesaTesto == null)
        {
            (inAttesa, attesaTesto, chiestoAltro) = (a, b, c);
            (correggiAttesa, restringiAperto) = (corrPrima, restrPrima);
        }
        // ha appena sentito (o visto cambiare) gli impegni di oggi: il saluto con gli impegni non serve piu'
        if (r.Calendario == DateOnly.FromDateTime(adesso()) && !ReferenceEquals(elencoMostrato, emPrima) && elencoMostrato != null)
            salutoFatto = r.Calendario;
        ultimaChiedevaAltro = r.Testo.EndsWith(FraseAltro);
        if (r.Testo.Length > 0) { ultimaDetta = r; ultimaDettaT = adesso(); }
        // "Cancello il dentista?", "Sei sicuro? Cancello 2 impegni e poi non si possono recuperare."
        ultimaChiedevaCancella = inAttesa != null && r.Testo.Contains('?') && Regex.IsMatch(r.Testo, @"\b(Cancello|cancello|Li cancello|li cancello|Sposto)\b");
        AppenaCercato = ultimaRicercaFrase == frasiSentite;
        if (AppenaCercato && SenzaElenco(r)) ElencoTolto();
        return r;
    }
    /// <summary>Le domande "e ...?" subito dopo una risposta: "a che ora e' il dentista?" -> "e la farmacia?";
    /// "quanti giorni mancano a Natale?" -> "e a capodanno?". Si rifa' la stessa domanda con la cosa nuova.</summary>
    Risposta? Seguito(string frase)
    {
        var n = Testo.Normalizza(Interprete.SenzaAttivazione(frase)).Trim();
        // "a che ora e' il dentista?" -> "dove?": si ripete quello che si sa (il posto e' nel titolo, se l'ha detto)
        if (ultimaDetta?.Evidenzia != null && Regex.IsMatch(n, @"^(e |ma )?(dove|dov e|in che posto|dove devo andare|dove si trova|dov era)( e)?$"))
            return ultimaDetta with { Azione = Azione.Nessuna };
        var m = Regex.Match(n, @"^(?:e|ma|invece|e invece) (.+)$");
        if (!m.Success || ultimaDetta == null) return null;
        var x = m.Groups[1].Value;
        // dopo "Mancano 10 giorni: ..." -> "e a capodanno?", "e per pasqua?"
        if (Regex.IsMatch(ultimaDetta.Testo, @"^(Mancano \d+ giorni|È domani|Manca un giorno)") && Regex.IsMatch(x, @"^(a|ad|al|alla|all|per|per il|per la) \w"))
            return Chiudi(Capisci("quanti giorni mancano " + x));
        // dopo "Domani a mezzogiorno hai la visita al dentista." -> "e la farmacia?", "e il parrucchiere?"
        if (ultimaDetta.Evidenzia != null && Regex.IsMatch(x, @"^(il|lo|la|l|i|gli|le|del|dello|della|dal|dalla|dallo|in) \w")
            && DataOra.Trova(x, adesso()) == null && !Regex.IsMatch(x, @"\b(mail|posta|settimana|mese|prossim\w*)\b"))
            return Chiudi(Capisci("quando è " + x + "?"));
        return null;
    }

    Func<bool, Risposta>? attesaFile;             // il "Vuoi che la apra?" dopo UNA cosa trovata nel computer (con piu' cose non c'e' domanda)
    /// <summary>La frase risponde all'elenco appena mostrato: un si'/no, "la seconda", "aprila".</summary>
    bool RispostaAllElenco(string frase)
    {
        if (Interprete.Capisci(frase, adesso()).Tipo is Tipo.Conferma or Tipo.Rifiuto or Tipo.Dormi or Tipo.Grazie) return true;
        var n = Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
        return ScegliFile.IsMatch(n) || ApriQuella.IsMatch(n) || NonAprire.IsMatch(n) || AprileElenco.IsMatch(n) || Elenchi.Quale(frase) != null;
    }

    bool ultimaChiedevaCancella;
    Risposta? ultimaDetta; DateTime ultimaDettaT;
    Appuntamento? riferito; DateTime riferitoT;
    // a quale frase si e' parlato per l'ultima volta di un appuntamento, di un elenco di mail, di un elenco di file:
    // "cancellala", "la prima" parlano dell'ultima cosa mostrata
    int riferitoFrase = -1, ultimaMailFrase = -1, fileTrovatiFrase = -1;
    /// <summary>L'appuntamento di cui si e' appena parlato (creato, letto, spostato negli ultimi 15 minuti), se c'e' ancora.</summary>
    Appuntamento? Riferito(DateTime ora) => riferito is { } rf && ora - riferitoT < TimeSpan.FromMinutes(15) && arch.PerId(rf.Id) is { Cancellato: false } v ? v : null;
    static readonly Regex Ripeti = new(@"^(scusa |eh |come |cosa )?(ripeti|ripetilo|ripetimelo|ripetimi|ridimmelo|ridillo|ridimmi|puoi ripetere|me lo ripeti|me lo puoi ripetere|ripetere|cosa hai detto|che hai detto|come hai detto|cos hai detto|che cosa hai detto|non ho capito|non ho sentito|non ho sentito bene|non ho capito bene|dillo di nuovo|ridillo di nuovo|ripeti di nuovo)( per favore| per piacere| scusa| ghiotto| di nuovo| ancora)*$");
    /// <summary>Ha appena cercato nella posta: "no, paypal" e' una correzione, non "no" + rumore.</summary>
    public bool MailRecente => ultimaMail != null && adesso() - ultimaMailT < TimeSpan.FromMinutes(5);

    Func<string, Risposta?>? attesaQuando;        // la domanda aperta chiede un giorno ("Quando devi andare dal dentista?")
    static readonly Regex SettimanaProssima = new(@"^(?:(?:la|nella|per la|verso la|in) )?(?:settimana prossima|prossima settimana|settimana che viene)$");
    /// <summary>La frase e' solo un giorno e/o un'ora (anche con "no", "anzi", "volevo dire" davanti), senza altro.</summary>
    static bool SoloData(string frase, DateTime ora) =>
        DataOra.Trova(Interprete.SenzaCorrezione(Interprete.SenzaAttivazione(frase)), ora) is { } t && (t.HaData || t.HaOra)
        && Interprete.Pulisci(t.Resto ?? "").Length == 0;
    /// <summary>La frase e' solo un giorno, senza ora e senza altro ("oggi", "stasera", "giovedi'", "il 16", "16 dicembre").</summary>
    static DataTrovata? GiornoDaSolo(string frase, DateTime ora)
    {
        var detta = Interprete.SenzaAttivazione(frase).Trim(' ', '.', '?', '!', ',');
        if (detta.Length == 0 || detta.Length > 40) return null;
        // solo le parole dei giorni: "natale", "pasqua" scritti da soli restano una cosa da cercare nel computer (le foto di natale)
        if (!Regex.IsMatch(Regex.Replace(Testo.Normalizza(detta), @"[^a-z0-9]+", " ").Trim(), @"^(?:(?:oggi|domani|dopodomani|stasera|stanotte|stamattina|stamani|stamane|pomeriggio|mattina|sera|lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica|prossimo|prossima|questo|questa|il|lo|la|l|di|del|per|gennaio|febbraio|marzo|aprile|maggio|giugno|luglio|agosto|settembre|ottobre|novembre|dicembre|\d{1,4})(?: |$))+$")) return null;
        return DataOra.Trova(detta, ora) is { HaData: true, HaOra: false, Inesistente: null, Preavviso: null, MeseSolo: false } t
               && Regex.Replace(Testo.Normalizza(t.Resto ?? ""), @"\b(e|per|di|il|lo|la|l|del|dell|della|nel|a|al|in)\b|[^a-z0-9]+", " ").Trim().Length == 0 ? t : null;
    }
    /// <summary>"A che ora?" dopo "stasera", "domani mattina": la parte del giorno gia' detta vale anche per l'ora che arriva dopo
    /// ("alle 9" = le 21), se la risposta non ne dice un'altra.</summary>
    static string ConParte(string risposta, string? parte, DateTime ora)
    {
        if (parte == null || DataOra.Trova(risposta, ora)?.Parte != null) return risposta;
        return risposta.Trim().TrimEnd('.', '!', '?', ',') + (parte == "pm" ? " di sera" : parte == "am" ? " di mattina" : " di notte");
    }

    static readonly Regex ParolePeriodo = new(@"\b(periodo|lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica|gennaio|febbraio|marzo|aprile|maggio|giugno|luglio|agosto|settembre|ottobre|novembre|dicembre|20\d\d|scors[oa]|passat[oa]|settimana|settimane|mese|mesi|anno|anni|giorno|giorni|fa|ultim[ieoa]|inizio|fine|meta|ieri|oggi|stamattina|avantieri|questo|questa|quest|estate|inverno|primavera|autunno|natale|ferragosto|pasqua|recente|recentemente|ultimamente|circa|paio|qualche|tra|fra|nel|nell|negli|nelle)\b");
    /// <summary>Le parole degli intervalli e delle date "indicative" ("fino a novembre", "dopo marzo", "dal 3 al 10 marzo", "da marzo in poi",
    /// "verso novembre", "piu' o meno a marzo"): quando nella frase c'e' un periodo fanno parte di quello, non sono parole da cercare.</summary>
    static readonly Regex ParoleIntervallo = new(@"\b(fino|sino|dopo|prima|entro|in poi|in avanti|poi|a partire|partire|successiv[eio]|precedent[ei]|antecedent[ei]|verso|intorno|attorno|all incirca|incirca|piu o meno|piu|meno|primo|primi|[1-9]|[12]\d|3[01])\b");
    internal static string SenzaParolePeriodo(string n) => ParolePeriodo.Replace(ParoleIntervallo.Replace(n, " "), " ");
    /// <summary>La frase e' SOLO un periodo ("questo mese", "di novembre", "quest'anno"), senza "impegni", "appuntamenti", "cosa ho":
    /// con la domanda del restringere aperta (che chiede proprio una data) e' la risposta, non "gli impegni del mese".</summary>
    bool SoloPeriodo(string frase, DateTime ora)
    {
        var detta = Interprete.SenzaAttivazione(frase);
        if (Periodo.Trova(detta, ora) == null) return false;
        var n = Regex.Replace(Testo.Normalizza(detta), @"[^a-z0-9 ]+", " ");
        return Regex.Replace(Riempitivi.Replace(SenzaParolePeriodo(n), " "), @"\s+", " ").Trim().Length == 0;
    }
    /// <summary>"Che appuntamento e'?" -> "appuntamento dal notaio", "e' un appuntamento dal dentista": ripete la sua parola e poi dice la cosa.</summary>
    static readonly Regex TitoloConAppuntamento = new(@"^(?:(?:e|si|allora|ok)\s+)*(?:(?:un|uno|il|la|lo)\s+)?appuntamento\s+(?!di (?:oggi|domani|dopodomani)\b)(?=\w)");
    Func<string, Risposta?>? attesaCosa;          // la domanda aperta e' "Che appuntamento e'?"

    bool NuovaRichiesta(string frase, DateTime ora)
    {
        var t = Interprete.Capisci(frase, ora).Tipo;
        // senza nome una nota o un "nasconditi" valgono solo se la frase lo dice proprio (non "restate con noi")
        if (SenzaNomeAVoce && (t == Tipo.NotaPassato && !NotaEsplicita(frase) || t == Tipo.Nasconditi && !Interprete.SoloNasconditi(frase))) return false;
        return t is Tipo.ImpegniDelGiorno or Tipo.CercaMail or Tipo.Nasconditi
            or Tipo.Ricompari or Tipo.DomandaPassato or Tipo.NotaPassato or Tipo.ChiedeOra;
    }

    /// <summary>Frase sentita a voce senza "Ghiotto" (non scritta): puo' essere la TV o qualcuno in casa.</summary>
    bool SenzaNomeAVoce => !ConNome && !Scritto;

    static readonly Regex FormulaNota = new(@"^(?:(?:e|ma|allora|poi|senti|ok)\W+)*(ricordati|ricorda|segna|segnati|segnami|annota|annotati|appuntati|prendi nota|memorizza|tieni a mente|scrivi|scriviti|ricordami che)\b");
    static readonly Regex FattoInPrimaPersona = new(@"\b(ho|abbiamo|sono|siamo) (gia |appena |finalmente |poi |anche |proprio )?\w+(ato|ata|ati|ate|uto|uta|uti|ute|ito|ita|iti|ite|tto|tta|tti|tte|sto|sta|sti|ste|so|sa|si|se|rso|lto|nto|nta)\b");
    /// <summary>La frase dice proprio di segnare una cosa: una formula ("ricordati che...", "segnati...") o un fatto in prima persona
    /// ("ho pagato la bolletta", "sono andato dal barbiere"), o dove sta una cosa ("le chiavi sono nel cassetto").
    /// Senza nome il solo fiuto del classificatore non basta ("restate con noi" finiva tra le note).</summary>
    bool NotaEsplicita(string frase)
    {
        var n = Testo.Normalizza(Interprete.SenzaAttivazione(frase));
        if (FormulaNota.IsMatch(n) || FattoInPrimaPersona.IsMatch(n)) return true;
        return Regex.IsMatch(n, @"^(il|lo|la|l|i|gli|le|mio|mia|miei|mie) ") && Interprete.Capisci(frase, adesso()).Tipo == Tipo.NotaPassato;
    }

    static readonly Regex ImpegnoInPrimaPersona = new(@"\b(ho|devo|dovrei|dovro|vado|andro|ci vado|mi tocca|mi aspetta|mi aspettano|sono atteso|sono attesa|passo|passero|porto|portero|accompagno|accompagnero|viene|vengono|verra|verranno)\b");
    /// <summary>Un ordine dato a lui di segnare un impegno: l'imperativo ("ricordami", "ricordati", "segna", "mettimi", "mi segni"),
    /// o "appuntamento"/"promemoria" detti come cosa nuova ("appuntamento dal dentista", "un nuovo promemoria").
    /// NON le frasi da annunciatore: "vi ricordo...", "ricordiamo che...", "l'appuntamento e' per domani alle 21".</summary>
    static readonly Regex ComandoImpegno = new(
        // l'imperativo in testa alla frase
        @"^(?:(?:e|ma|allora|poi|senti|ok|si|dai|per favore|per piacere|mi|puoi|potresti|dovresti|devi)\s+)*(?:ricorda|ricordare|segna|segnare|segni|metti|mettere|ag+iungi|ag+iungere|fissa|fissare|prenota|prenotare|annota|appunta|inserisci|crea)\b"
        // le forme rivolte a lui, dovunque ("domani alle 10 ricordami il dentista")
        + @"|\b(?:ricorda(?:mi|ti|melo|mela|meli|mele|telo|rmi|rmelo)|segna(?:mi|ti|lo|la|melo|telo|rmi)|metti(?:mi|lo|la|melo)|ag+iungi(?:mi|lo|la)?|ag+iungermi|avvisami|avvertimi|avvisarmi|fissami|fissarmi|prenotami|prenotarmi|annotati|annotami|appuntati|appuntami|mi (?:ricordi|segni|metti|ag+iungi|fissi|prenoti|avvisi|avverti))\b"
        // "appuntamento dal dentista", "nuovo promemoria": senza articolo determinativo davanti e senza "e'" dopo
        + @"|(?<!\b(?:l|il|lo|la|dell|del|dello|della|all|al|allo|alla|nell|nel|nello|nella|sull|sul|sullo|sulla|dall|dal|dallo|dalla|quell|quel|quello|quella|quest|questo|questa|nostro|vostro|prossimo|solito) )\b(?:ap+untamento|impegno|promemoria)\b(?! (?:e|era|sara|sarebbe)\b)");
    /// <summary>La frase dice proprio di segnare un impegno: un comando ("ricordami", "segna", "metti", "appuntamento") o un
    /// impegno in prima persona ("ho il dentista", "devo andare dal notaio").</summary>
    bool ImpegnoEsplicito(string frase)
    {
        var n = Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
        if (ComandoImpegno.IsMatch(n) || ImpegnoInPrimaPersona.IsMatch(n)) return true;
        // ne ha appena segnato uno: "e anche venerdi' alle 11 il meccanico", "e poi sabato il barbiere" continuano quel comando
        return ultimoCreato != null && adesso() - ultimoCreatoAlle < TimeSpan.FromMinutes(2) && Regex.IsMatch(n, @"^(e anche|e poi|e|anche|poi|inoltre)\b");
    }
    /// <summary>L'ultima cosa detta e' un invito a parlare senza domanda ("Dimmi!", "Eccomi, dimmi pure."): lo hanno appena chiamato.</summary>
    bool AppenaInvitato => ultimaDetta is { Scena: Scena.Ascolta } u && !u.Testo.Contains('?') && adesso() - ultimaDettaT < TimeSpan.FromSeconds(30);

    static readonly Regex ParoleDaCalendario = new(@"\b(ap+untament\w*|impegn\w*|calendario|agenda|promemoria|ricord\w*|avvis\w*|ag+iung\w*|segn\w*|mett\w*|fissa\w*|prenot\w*|devo)\b");
    /// <summary>Con una domanda sulle mail aperta ("... restringa il campo ...", "Che mail cerchi?") una richiesta nuova e chiara,
    /// detta COL NOME o scritta, non e' la parola da cercare nella posta: un appuntamento da segnare, cancellare o spostare,
    /// il volume, una ricerca nel computer ("trova le foto di natale").</summary>
    bool RichiestaNonDiPosta(string frase, DateTime ora)
    {
        if (SenzaNomeAVoce) return false;
        var n = Testo.Normalizza(Interprete.SenzaAttivazione(frase));
        var regole = Interprete.Capisci(frase, ora);
        var t = regole.Tipo;
        if (t is Tipo.CancellaAppuntamento or Tipo.SpostaAppuntamento or Tipo.ApriCalendario or Tipo.ApriImpostazioni or Tipo.ImpostaPreavviso
            or Tipo.WhatsAppImpegni or Tipo.WhatsAppSiNo) return true;
        // un appuntamento: lo dice una parola da calendario ("segna", "ricordami"), oppure c'e' tutto: il giorno, l'ora e la cosa
        // ("domani ho il dentista alle 10", "domani alle 10 dentista"). Una data indicativa per restringere non ha l'ora.
        if (t == Tipo.NuovoAppuntamento)
            return ParoleDaCalendario.IsMatch(n) || regole.Data is { HaData: true, HaOra: true } && Interprete.Pulisci(regole.Data.Resto ?? "").Length > 0;
        // le domande fatte a lui, che hanno una risposta fissa ("mi senti?", "ci sei?", "come ti chiami?", "cosa sai fare?")
        if (t == Tipo.Saluto || t == Tipo.Altro && regole.Argomento is { Length: > 0 } quale && quale != "nonso") return true;
        if (t == Tipo.CercaFile) return Regex.IsMatch(n, @"^(mi |per favore )?(cerca|cercami|trova|trovami|apri|aprimi|avvia|avviami|lancia|fai partire|fammi partire|esegui)\b");
        if (t is Tipo.NonCapito or Tipo.Altro)
        {   // "alza il volume", "fatti piu' grande": li riconosce il classificatore
            (string tipo, float sicurezza)? k = null;
            try { k = Classificatore?.Invoke(frase); } catch { }
            if (k != null && Interprete.Capisci(frase, ora, k.Value.tipo, k.Value.sicurezza).Tipo is Tipo.Volume or Tipo.Grandezza) return true;
        }
        return false;
    }

    Risposta Chiudi(Risposta r)
    {
        // dopo ogni risposta chiede "Ti serve altro?" (tranne quando fa gia' una domanda, dorme, si nasconde o non ha capito)
        if (r.Azione is Azione.Dormi or Azione.Nascondi or Azione.ApriImpostazioni || r.Scena is Scena.Ascolta or Scena.Confuso || r.SenzaAltro) return r;
        return ConAltro(r);
    }

    Risposta Capisci(string frase)
    {
        var ora = adesso();
        var altro = chiestoAltro; chiestoAltro = false;
        numeroNo = false;
        // "Ti serve altro?" -> "eh si'", "si' mi serve un'altra cosa", "mi serve altro": e' un si' (mai un congedo, mai "non ho capito"),
        // quanti che siano i secondi passati
        if (altro && inAttesa == null && attesaTesto == null && !PromemoriaAttivo && !EcoForte && Piatta(frase) is var nAltro
            && (SiServeAltro.IsMatch(nAltro) || Regex.IsMatch(nAltro, @"^(?:(?:eh|ah|oh|beh|ma|e|allora|certo|ok)\s+)+si(?: si)*(?: (?:certo|grazie|dai))*$")))
            return new("Dimmi!", Scena.Ascolta);
        // "Intendevi forse «dentista»?" -> "dentista": la parola ripetuta e' la risposta (non "quando ho il dentista?")
        if (inAttesa != null && ReferenceEquals(inAttesa, attesaIntendevi) && !PezzoEco && !EcoForte && RipeteLaParola(frase) is bool quella)
        { var fi = inAttesa; inAttesa = null; correggiAttesa = null; return fi(quella); }
        // appena segnato "domani alle 10 il dentista" -> "avvisami alle 9": il promemoria a quell'ora
        if (ultimoCreato is { } uc && ora - ultimoCreatoAlle < TimeSpan.FromMinutes(15) && arch.PerId(uc.Id) is { Cancellato: false } ucv
            && Regex.Match(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"^(?:(?:ma|e|pero|ok|si)\W+)?" + AvvisamiAlleDetto + "$") is { Success: true } av
            && DataOra.Trova(av.Groups[1].Value, ucv.Inizio.Date) is { HaOra: true } alle)
        {
            var quandoAvviso = ucv.Inizio.Date + alle.Quando.TimeOfDay;
            // "chiama Luigi alle 5" -> "ricordamelo anche alle 6": un secondo promemoria, dopo il primo (non il giorno prima)
            if (quandoAvviso > ucv.Inizio && Regex.IsMatch(Testo.Normalizza(frase), @"\banche\b"))
            {
                var copia = new Appuntamento { Titolo = ucv.Titolo, Inizio = quandoAvviso, PreavvisoMin = 0 };
                arch.Salva(copia); CalendarioCambiato?.Invoke();
                ultimoCreato = copia; ultimoCreatoAlle = ora;
                return ConAltro(new($"Va bene, te lo ricordo anche {Frasi.Quando(quandoAvviso, ora)}.", Calendario: DateOnly.FromDateTime(quandoAvviso), Evidenzia: copia.Id));
            }
            if (quandoAvviso >= ucv.Inizio) quandoAvviso = quandoAvviso.AddDays(-1);
            var min = (int)Math.Round((ucv.Inizio - quandoAvviso).TotalMinutes);
            if (min > 0 && min <= 2 * 24 * 60)
            {
                // (un impegno che si ripete appena segnato: a quell'ora tutte le volte)
                if (SerieAppenaSegnata(ucv) is Serie sAlle && min < 24 * 60)
                {
                    arch.PreavvisoSerie(sAlle.Id, sAlle.Primo, min, ora); CalendarioCambiato?.Invoke();
                    return ConAltro(new($"Va bene, per \"{ucv.Titolo}\" ti avviso ogni volta {Frasi.Ora(quandoAvviso)}.", Calendario: DateOnly.FromDateTime(ucv.Inizio), Evidenzia: ucv.Id));
                }
                ucv.PreavvisoMin = min; ucv.Avvisato = false; arch.Salva(ucv); CalendarioCambiato?.Invoke();
                return ConAltro(new($"Va bene, per \"{ucv.Titolo}\" ti avviso {Frasi.Quando(quandoAvviso, ora)}.", Calendario: DateOnly.FromDateTime(ucv.Inizio), Evidenzia: ucv.Id));
            }
        }
        // "che ore sono e che impegni ho oggi?", "che impegni ho oggi e che ore sono?": tutte e due le cose
        var ntDue = Testo.Normalizza(Interprete.SenzaAttivazione(frase));
        var oraEImpegni = Regex.Match(ntDue, @"^(?:(?:mi dici|dimmi|sai dirmi|scusa) )?(?:che ore sono|che ora e|che ora fa)\W+(?:(?:e|e poi|poi|e anche)\W+)?(.+)$");
        var impegniEOra = Regex.Match(ntDue, @"^(.+?)\W+(?:(?:e|e poi|e anche)\W+)?(?:che ore sono|che ora e|che ora fa)\W*$");
        var altraParte = oraEImpegni.Success ? oraEImpegni.Groups[1].Value : impegniEOra.Success ? impegniEOra.Groups[1].Value : null;
        if (altraParte != null && !PromemoriaAttivo && Interprete.Capisci(altraParte, ora) is { Tipo: Tipo.ImpegniDelGiorno } ci)
        {
            var ri = Impegni(ci, ora);
            return ri with { Testo = $"Sono {OraParlata(ora)}. {ri.Testo}" };
        }
        // "chi l'ha mandata?" dopo una ricerca: il mittente
        if (MailRecente && mailTrovate is { Count: > 0 } mt
            && Regex.IsMatch(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"^(e )?(chi (la|l|le|me la|me le|ce la)? ?(ha|hanno) (mandata|mandate|mandato|scritta|scritte|scritto|spedita|inviata)|chi e il mittente|chi la manda|da chi (e|viene|arriva)|chi me la manda|di chi e)\b"))
        {
            var chi = mt.Select(m => m.Mittente).Distinct().ToList();
            FineRestringi();
            return ConAltro(new(chi.Count == 1 ? $"L'ha mandata {chi[0]}." : $"Sono di {Frasi.Elenco(chi.Take(4))}."));
        }
        // "quando e' arrivata l'ultima?", "di quando e'?" dopo una ricerca: la data della piu' recente
        if (MailRecente && mailTrovate is { Count: > 0 } mq
            && Regex.IsMatch(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"^(e |ma )?(quando e arrivata|quando l hanno mandata|quando e stata mandata|di quando e|che giorno e arrivata|quando me l hanno mandata|quando l ha mandata)( la mail| l ultima| la ultima| la piu recente| questa| quella)?\W*$"))
        {
            FineRestringi();
            return ConAltro(new($"{(mq.Count == 1 ? "È arrivata" : "La più recente è arrivata")} {Frasi.DataLunga(mq[0].Data, adesso())}."));
        }
        // "di che parla?", "cosa dice?" dopo una ricerca: l'oggetto (la mail intera la apre "aprila")
        // ("di che parla la seconda?", "cosa dice l'ultima?": l'oggetto di QUELLA mail, non una ricerca della parola "seconda")
        if (MailRecente && mailTrovate is { Count: > 0 } mo
            && Regex.Match(Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim(), @"^(e |ma )?(di (che|cosa) parla(no)?|di che si tratta|cosa (mi )?dice(no)?|che (mi )?dice(no)?|che cosa (mi )?dice(no)?|cosa c e scritto|cosa ce scritto|cosa (mi )?scrive(no)?|qual e l oggetto|che oggetto ha|cos e|cosa e|che cos e)(?: la mail| quella mail| questa mail|(?: (?:nella|della|di))?(?: la| l| quella)? (?<quale>prima|seconda|terza|quarta|quinta|sesta|settima|ottava|nona|decima|ultima|piu recente|piu vecchia|meno recente)(?: mail| email)?)?$") is { Success: true } diChe)
        {
            if (diChe.Groups["quale"].Success)
            {
                var quale = diChe.Groups["quale"].Value;
                // (come per "apri l'ultima": l'ultima arrivata e' la piu' recente, cioe' la prima della lista)
                int iq = quale is "ultima" or "piu recente" ? 0 : quale is "piu vecchia" or "meno recente" ? mo.Count - 1 : Array.IndexOf(Ordinali, quale);
                FineRestringi();
                if (iq < 0 || iq >= mo.Count) return ConAltro(new(mo.Count == 1 ? "Ne ho trovata una sola." : $"Ne ho trovate solo {mo.Count}."));
                var nomeQuale = quale switch { "ultima" => "L'ultima", "piu recente" => "La più recente", "piu vecchia" or "meno recente" => "La più vecchia", _ => "La " + quale };
                var una = ConAltro(new($"{nomeQuale} parla di \"{mo[iq].Oggetto}\". Se vuoi te la apro: dimmi \"aprila\"."));
                var mailDetta = mo[iq];
                // "aprila" detto subito dopo apre QUELLA (non la prima della lista); ogni altra scelta ("la terza") vale come sempre
                domandaElenco = attesaTesto = scelta =>
                {
                    if (EcoForte) return null;
                    var ns = Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(scelta)), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
                    if (!ApriQuella.IsMatch(ns) && !Regex.IsMatch(ns, @"^(?:(?:si|ok|allora|dai|certo|va bene)\s+)*(?:leggila|leggimela|leggi|leggimi|fammela leggere)(?: pure| subito| adesso)?(?: per favore| grazie| dai)?$")) return ApriMail(scelta, adesso());
                    var fq = mailDetta.SalvaMail?.Invoke();
                    return fq == null ? new("Non riesco ad aprirla, scusa.", Scena.Confuso) : ConAltro(new("Ecco la mail.", Azione: Azione.ApriMail, Dato: fq));
                };
                return una;
            }
            var ogg = mo.Take(3).Select(m => $"\"{m.Oggetto}\"").ToList();
            var t = mo.Count == 1 ? $"Parla di {ogg[0]}. Se vuoi te la apro: dimmi \"aprila\"."
                : $"La più recente parla di {ogg[0]}{(ogg.Count > 1 ? ", poi " + Frasi.Elenco(ogg.Skip(1)) : "")}. Se vuoi te ne apro una: dimmi \"apri la prima\", \"la seconda\"...";
            // la domanda del restringere e' finita; resta aperta solo la scelta che lui stesso suggerisce ("la seconda",
            // "apri la prima", "aprila"): sono parole appena dette da lui, valgono come risposta precisa (non come eco)
            FineRestringi();
            var parla = ConAltro(new(t));
            domandaElenco = attesaTesto = scelta => EcoForte ? null : ApriMail(scelta, adesso());
            return parla;
        }
        // "cancellala", "rispondi", "stampala" subito dopo aver cercato le mail: parla della mail, non di un appuntamento
        if (MailRecente && ultimaMailT > ultimoCreatoAlle
            && Regex.IsMatch(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"^(si |ok |allora )?(cancellal[ae]|eliminal[ae]|buttal[ae]|cestinal[ae]|stampal[ae]|stampamela|inoltral[ae]|rispondi|rispondigli|rispondile|cancella|elimina|stampa|inoltra)( pure| tutto| tutte)?$"))
            { attesaTesto = null; inAttesa = null; return SoloLeggoMail(); }
        // con l'elenco delle mail davanti: "cancella la prima", "rispondi a paypal", "inoltrala a Luca", "cancellale tutte",
        // "cancella tutte le mail di paypal" parlano delle mail (non sono una parola per restringere, ne' un appuntamento)
        if (MailRecente && mailTrovate is { Count: > 0 } && ultimaMailFrase > riferitoFrase && !PezzoEco && !EcoForte
            && Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim() is var nMail
            && (AzioneSuMail.IsMatch(nMail) || Interprete.Capisci(frase, ora) is { Tipo: Tipo.Altro, Argomento: "mail" }))
            { attesaTesto = null; inAttesa = null; restringiAperto = false; return SoloLeggoMail(); }
        // con l'elenco delle cose del computer davanti: "cancellala", "elimina la seconda" parlano di quelle (mai di un appuntamento
        // che nessuno ha nominato). I file non si cancellano: lo dice, e la domanda "Vuoi che la apra?" resta
        if (fileTrovati is { Count: > 0 } && ora - fileTrovatiT < TimeSpan.FromMinutes(10) && fileTrovatiFrase > riferitoFrase && !PezzoEco && !EcoForte
            && AzioneSuFile.IsMatch(Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim()))
        {
            bool domandaFile = inAttesa != null && ReferenceEquals(inAttesa, attesaFile);
            var nonPosso = "Le cose del computer posso solo cercarle e aprirle: non le posso cancellare.";
            return domandaFile ? new(nonPosso + " Vuoi che apra la prima?", Scena.Ascolta) : ConAltro(new(nonPosso));
        }
        // c'era un'altra domanda aperta ("A che ora?", "... giusto?"): un numero da solo risponde a quella, non sceglie dall'elenco
        bool altraDomanda = attesaTesto != null || inAttesa != null && !ReferenceEquals(inAttesa, attesaFile) && !ReferenceEquals(inAttesa, attesaRestringi);
        if (attesaTesto != null)
        {
            var f = attesaTesto; attesaTesto = null;
            // una richiesta nuova e chiara ("dimmi gli appuntamenti di domani", "cerca la mail...", "nasconditi")
            // non e' la risposta alla domanda di prima, anche se contiene una data
            var restr = restringiAperto; restringiAperto = false;
            bool vuoleData = ReferenceEquals(f, attesaQuando);
            bool domandaMail = restr || ReferenceEquals(f, attesaCheMail) || ReferenceEquals(f, attesaCosaCerco);
            bool nuova = !PezzoEco && (NuovaRichiesta(frase, ora) || domandaMail && RichiestaNonDiPosta(frase, ora))
                // "Vuoi che aggiunga un appuntamento o che lo cerchi?" -> "cerca", "quando ce l'ho": e' la risposta, non una richiesta nuova
                && !(ReferenceEquals(f, attesaAggiungoOCerco) && RispostaAggiungoOCerco(frase))
                // "Ebay è il mittente o il destinatario?" -> "l'ho mandata io", "me l'ha mandata lui": e' la risposta, non un fatto da segnare
                && !(ReferenceEquals(f, attesaRuolo) && RuoloDetto(frase) != null)
                // restringendo, "quelle che ho mandato a ebay", "il mittente è la banca" dicono chi manda o a chi: sono la risposta
                && !(restr && DiceChiMandaOAChi(frase))
                // un giorno o un'ora da soli ("giovedi' prossimo", "no, dopodomani") sono la risposta alla domanda aperta,
                // non la richiesta degli impegni di quel giorno
                // "Vuoi che la apra?" -> "aprile", "aprile tutte": con l'elenco davanti e' il verbo (apri + le), non il mese
                && !(inAttesa != null && ReferenceEquals(inAttesa, attesaFile) && AprileElenco.IsMatch(Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim()))
                && !SoloData(frase, ora) && !(restr && SoloPeriodo(frase, ora)) && !(ReferenceEquals(f, attesaCosa) && TitoloConAppuntamento.IsMatch(Testo.Normalizza(Interprete.SenzaAttivazione(frase)).Trim())) && !(vuoleData && SettimanaProssima.IsMatch(Testo.Normalizza(Interprete.SenzaCorrezione(Interprete.SenzaAttivazione(frase)))))
                // "Quale?" -> "quello che ho domani", "gli appuntamenti di giovedi'": dice quale cancellare, non chiede gli impegni di quel giorno
                && !(ReferenceEquals(f, attesaQuale) && DiceQuale(frase) && Interprete.Capisci(frase, ora).Tipo == Tipo.ImpegniDelGiorno)
                // "l'ultima", "le ultime mail": e' la risposta a "Che mail cerchi?", non una richiesta nuova
                && !Regex.IsMatch(Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"[^a-z0-9 ]+", " ").Trim(), @"^(le |l ?|quelle )?ultim[ae]( mail| email)?$")
                && !(restr && Interprete.Capisci(frase, ora).Tipo == Tipo.CercaMail
                     && !Regex.IsMatch(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"^(cerca|cercami|trova|trovami|mostrami|fammi vedere|ci sono|hai)\b"));
            if (!nuova)
            {
                var r = f(frase);
                // la sua voce risentita (un pezzo della domanda, anche storpiato) che non risponde: non ripete la domanda in catena
                // ("Non ho capito l'ora. A che ora...?" contiene le stesse parole e l'eco dopo lo farebbe ripartire). La domanda resta
                // ("tutti i venerdì" a "Solo questo o tutte le volte?" non e' un pezzo della domanda: "venerdì" l'ha detto lui, "tutti i" no)
                if (r != null && r.Scena == Scena.Confuso && attesaTesto != null && SuaVoce(frase)
                    && !(ReferenceEquals(attesaTesto, attesaScelta) && DiTuttiIGiorni(frase, sceltaDi?.Titolo).Giorno != null)) { restringiAperto = restr; vocePropria = true; return NonCapito(); }
                if (r != null) return r;
            }
            if (PezzoEco && !Scritto)
            {   // un pezzo della sua frase che non risponde alla domanda: e' la sua voce, la domanda resta aperta
                attesaTesto ??= f; restringiAperto = restr;
                return NonCapito();
            }
        }
        numeroNo = altraDomanda;
        if (DellElenco(frase, ora) is Risposta ordinale) return ordinale;
        // l'elenco dei file e' ancora li' accanto (nessuna domanda in sospeso): "apri la seconda", "2", "aprila"
        if (fileTrovati != null && attesaTesto == null && ora - fileTrovatiT < TimeSpan.FromMinutes(10) && !ForseEco && !PezzoEco
            && SceltaFile(frase, domandaAperta: false) is Risposta scelta0) { inAttesa = null; correggiAttesa = null; return scelta0; }
        // lo stesso per gli appuntamenti trovati col tasto Calendario
        if (appTrovati != null && attesaTesto == null && ora - appTrovatiT < TimeSpan.FromMinutes(10) && !ForseEco && !PezzoEco
            && SceltaAppuntamento(frase, domandaAperta: false) is Risposta sceltaApp) { inAttesa = null; correggiAttesa = null; return sceltaApp; }
        if (AltreMail(frase, ora) is Risposta altre) return altre;
        if (CorreggiMail(frase, ora) is Risposta corretta) return corretta;
        if (ApriMail(frase, ora) is Risposta apri) return apri;
        numeroNo = false;
        (string tipo, float sicurezza)? k = null;
        try { k = Classificatore?.Invoke(frase); } catch { }
        var c = Interprete.Capisci(frase, ora, k?.tipo, k?.sicurezza ?? 0);
        // scritto nella barra senza un tasto acceso, "una cosa + un giorno + un'ora" e' un appuntamento, mai una ricerca nel computer
        // ("foto tessera domani alle 5"). E' la stessa regola con cui l'app mostra la riga "Segna nel calendario" mentre si scrive
        if (Scritto && FiltroCerca.Length == 0 && !PromemoriaAttivo && c.Tipo != Tipo.NuovoAppuntamento
            && Interprete.AppuntamentoScritto(frase, ora, k?.tipo, k?.sicurezza ?? 0) is Comando scrittoApp) c = scrittoApp;
        // senza il nome una ricerca non parte dal solo "fiuto" del classificatore: devono dirlo le parole
        if (!ConNome && !Scritto && c.Tipo is Tipo.CercaMail or Tipo.CercaFile && Interprete.Capisci(frase, ora) is { } soloRegole
            && soloRegole.Tipo is not (Tipo.CercaMail or Tipo.CercaFile)) c = soloRegole;
        if (SenzaNomeAVoce && !PromemoriaAttivo)
        {
            // senza il nome un congedo ("a dopo") o un "nasconditi" valgono solo se TUTTA la frase e' una risposta
            // ("basta un poco di zucchero", "dormi bambino", "nasconditi dietro la tenda" sono la TV)
            if ((c.Tipo is Tipo.Dormi or Tipo.Grazie || inAttesa == null && c.Tipo is Tipo.Conferma or Tipo.Rifiuto) && !Interprete.SoloRisposta(frase))
                c = c with { Tipo = Tipo.NonCapito };
            else if (c.Tipo == Tipo.Nasconditi && !Interprete.SoloNasconditi(frase)) c = c with { Tipo = Tipo.NonCapito };
            // ...e una nota si segna solo se la frase lo dice ("ricordati che...", "ho pagato..."): non "restate con noi"
            else if (c.Tipo == Tipo.NotaPassato && !NotaEsplicita(frase)) c = c with { Tipo = Tipo.NonCapito };
            // ...e un appuntamento nuovo solo con una forma di comando o di impegno in prima persona ("ricordami", "segna",
            // "ho il dentista", "devo andare"): "alle otto andiamo a cena", "tra un'ora comincia il film" sono chiacchiere.
            // (dopo "Dimmi!" lo hanno appena chiamato: li' vale tutto)
            else if (c.Tipo == Tipo.NuovoAppuntamento && !AppenaInvitato && !ImpegnoEsplicito(frase)) c = c with { Tipo = Tipo.NonCapito };
        }
        // promemoria aperto: "ok", "ho fatto", "va bene" lo chiudono (prima di ogni altra domanda in sospeso)
        // "ricordamelo tra 10 minuti", "ricordamelo piu' tardi" mentre bussa: rimanda l'avviso (non crea un appuntamento "ricordamelo")
        if (StaBussando && Rimanda(frase, ora) is Risposta rimandato) return rimandato;
        // ("ok", "si' si'", "certo", "ok grazie", "si' ci vado", "gia' fatto", "me lo ricordo": tutti vogliono dire "ho capito")
        // (ma se Ghiotto ha appena chiesto "Cancello il dentista?", il si' risponde a quella domanda)
        // (anche un saluto - "arrivederci", "buonanotte" - detto col nome o scritto, come prima di quando hanno smesso di chiudere la conversazione)
        // ("ho già preso la pastiglia", "sto andando dal dentista": la cosa del promemoria detta per nome)
        bool cosaPerNome = StaBussando && !EcoForte && DiceDellaCosaPerNome(frase, ora);
        if ((c.Tipo is Tipo.Conferma or Tipo.Dormi || c is { Tipo: Tipo.NonCapito, Argomento: Interprete.Saluto } || cosaPerNome
             || HoCapito.IsMatch(Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"^(.+?)(?:\W+\1)+\W*$", "$1")))
            && !(inAttesa != null && ultimaChiedevaCancella && c.Tipo is Tipo.Conferma or Tipo.Rifiuto)
            && StaBussando && QualcosaBussa(ora))
        {
            // SENTITA senza il nome lo chiude solo una frase chiara: "sì", "ho capito", "ho fatto", oppure una frase che parla
            // della cosa ("ci vado", "l'ho già presa", "lo so"). Una parola generica ("va bene", "ok", "certo", "perfetto"...) la
            // dice anche la TV, quindi si fa finta di niente e il promemoria continua a bussare.
            // Col nome ("Ghiotto va bene", "va bene Ghiotto") o scritta vale tutto come prima
            if (SenzaNomeAVoce && !Interprete.NomeDetto(frase) && !ConfermaChiara(frase) && !cosaPerNome) { ParolaGenericaIgnorata = true; return NonCapito(); }
            return Conferma(ora);
        }
        // ...e nemmeno "grazie" o "bravo" sentiti senza il nome (prima, mentre bussava, rispondeva "Prego! Ti serve altro?")
        if (StaBussando && SenzaNomeAVoce && !Interprete.NomeDetto(frase) && c.Tipo == Tipo.Grazie && inAttesa == null && QualcosaBussa(ora))
        { ParolaGenericaIgnorata = true; return NonCapito(); }
        // mentre bussa l'avviso dei giorni prima: "cosa?", "eh?", "ripeti", "quando?" -> lo ridice (e continua ad aspettare "ho capito")
        if (PreavvisoAperto && !Scritto && inAttesa == null && attesaTesto == null && arch.NonConfermati(ora).Count == 0
            && RipetiLAvviso.IsMatch(Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim())
            && TestoPreavviso(ora) is string ancoraAvviso)
            return new(ancoraAvviso) { SenzaAltro = true };
        // mentre bussa, "cancellalo", "non ci vado piu'", "spostalo a domani", "l'hanno spostato" parlano di QUEL promemoria
        if (PromemoriaAttivo && arch.NonConfermati(ora) is { Count: 1 } bussa)
        {
            var nb = Testo.Normalizza(Interprete.SenzaAttivazione(frase));
            var arg = Testo.Normalizza(c.Argomento ?? "");
            // "non ci vado", "oggi non posso andare", "salto": si chiede se cancellarlo
            if (Regex.IsMatch(nb, @"^(ma |no |oggi |stavolta |allora )*(non ci vado|non vado|non ci posso andare|non posso andare|non posso|non ce la faccio|salto|lo salto|la salto|non ci andro|non andro)( piu| oggi| stavolta)?\W*$"))
                return ChiediCancellaUno(bussa[0], ora);
            // "sono in ritardo di mezz'ora", "arrivo un quarto d'ora dopo": si propone di spostarlo
            if (Regex.IsMatch(nb, @"\britard\w*|\bfaccio tardi\b|\barrivo\b") && Spostamento(Regex.Replace(nb, @"\barrivo (con )?", "ritardo di ")) is TimeSpan rit && rit > TimeSpan.Zero)
                return Sposta(new Comando(Tipo.SpostaAppuntamento, frase, new DataTrovata(bussa[0].Inizio + rit, true, true, "", null), Argomento: bussa[0].Titolo), ora);
            if (c.Tipo is Tipo.CancellaAppuntamento or Tipo.SpostaAppuntamento
                && Regex.Replace(arg, @"\b(lo|la|l|li|le|quello|quella|ci|vado|andro|non|piu|appuntamento|impegno|hanno|e|stato|stata|spostato|spostata|annullato|annullata|ma|mi|me|posso|andare|faccio|salta|saltato|saltata|cancell\w*|annull\w*|elimin\w*|togli\w*|disdici\w*|pure|allora|quindi|oggi)\b", " ").Trim().Length == 0)
            {
                if (c.Tipo == Tipo.CancellaAppuntamento) return ChiediCancellaUno(bussa[0], ora);
                c = c with { Argomento = bussa[0].Titolo };
            }
            // "a che ora era?", "dove devo andare?", "cosa?", "eh?": lo ripete
            else if (Regex.IsMatch(nb, @"^(e |ma )?(a che ora|che ora|dove|quando|cosa|che cosa|chi|eh|ripeti|ripetimelo|cosa hai detto|che hai detto|non ho capito)\b") && c.Data == null
                     && c.Tipo is not (Tipo.ChiedeOra or Tipo.CercaMail or Tipo.NuovoAppuntamento or Tipo.SpostaAppuntamento or Tipo.CancellaAppuntamento)
                     // "ma e' oggi?", "gia'?", "adesso?": vuole sapere quando, si ripete
                     || Regex.IsMatch(nb, @"^(e |ma |ah |davvero )?(e |ma )?(oggi|domani|adesso|ora|gia|di gia|stamattina|stasera|subito)( e| davvero)?$"))
                return new($"{Frasi.Maiuscola(Frasi.Quando(bussa[0].Inizio, ora))} {Frasi.Hai(bussa[0].Titolo)}.", Calendario: DateOnly.FromDateTime(bussa[0].Inizio), Evidenzia: bussa[0].Id);
        }
        // "Cancello il dentista di domani alle 10?" -> "si' cancella il dentista", "cancella", "no non cancellare": la risposta
        // che riusa le parole della domanda e' un si' o un no a QUELLA domanda (non un comando nuovo, non una frase non capita)
        // "Cancello la ginnastica tutte le volte...?" -> "no, solo questo" (e "Cancello solo ...?" -> "no, tutte le volte"): ci ha ripensato
        // (un pezzo della sua domanda di prima - "solo questo" - puo' essere la sua voce risentita: col no davanti e' il papa')
        if (inAttesa != null && ReferenceEquals(inAttesa, attesaPortata) && ripensa is { } ripensaci && !PromemoriaAttivo && !EcoForte
            && (!PezzoEco || RipensaLaPortata(frase)) && ripensaci(frase) is Risposta ripensato)
            return ripensato;
        if (inAttesa != null && ReferenceEquals(inAttesa, attesaCancella) && !PromemoriaAttivo && RispostaACancello(frase) is bool rispCanc)
        { var fc = inAttesa; inAttesa = null; correggiAttesa = null; return fc(rispCanc); }
        // "Vuoi sapere gli appuntamenti di dicembre?" -> "si' di dicembre", "voglio sapere gli appuntamenti di dicembre": e' un si'
        if (!EcoForte && RispostaAlMese(frase) == true)
        { var fmese = inAttesa!; inAttesa = null; correggiAttesa = null; return fmese(true); }
        // "Sposto il dentista a venerdi' 18 dicembre alle 10?" -> "si' sposta", "spostalo", "si' spostalo a venerdi'": e' un si';
        // con un altro giorno o un'altra ora e' una correzione (mai un comando nuovo senza appuntamento: "Non trovo quell'appuntamento")
        if (inAttesa != null && ReferenceEquals(inAttesa, attesaSposta) && propostaData is { } psp && !PromemoriaAttivo && !EcoForte
            && Regex.Match(Piatta(frase), "^(?<si>" + SiDavanti + @")(?<v>sposta|spostalo|spostala|sposto|spostare|spostarlo|spostarla|spostamelo|spostamela)(?: pure)?(?: (?<dove>.+))?$") is { Success: true } msp
            // (senza un si' davanti deve essere un ordine: "sposto ..." da solo e' la sua domanda risentita)
            && !(msp.Groups["si"].Value.Length == 0 && (msp.Groups["v"].Value == "sposto" || PezzoEco)))
        {
            if (!msp.Groups["dove"].Success) { var fsp = inAttesa; inAttesa = null; correggiAttesa = null; return fsp(true); }
            var dove = Regex.Replace(msp.Groups["dove"].Value, @"^al (?=\d)", "il ");
            if (DataOra.Trova(dove, ora) is { } dsp && (dsp.HaData || dsp.HaOra) && RestoSuo(dsp.Resto))
            {
                if ((!dsp.HaData || dsp.Quando.Date == psp.Quando.Date) && (!dsp.HaOra || dsp.Quando.TimeOfDay == psp.Quando.TimeOfDay))
                { var fsp = inAttesa; inAttesa = null; correggiAttesa = null; return fsp(true); }
                if (correggiAttesa is { } csp && csp(dove) is Risposta rsp) return rsp;
            }
        }
        // "Cancello il dentista?" -> "si' cancella", "cancellalo", "si', cancello": e' un si' (prima ripeteva la domanda)
        if (inAttesa != null && ultimaChiedevaCancella && c.Tipo == Tipo.CancellaAppuntamento
            && Regex.IsMatch(Testo.Normalizza(c.Testo), @"^((si|ok|va bene|certo)\W+)*(cancella|cancello|cancellalo|cancellala|cancellali|cancellale|cancellare|elimina|eliminalo|eliminala|toglilo|toglila|togli|levalo)(\W+(pure|si|tutto|tutti))?\W*$"))
            c = c with { Tipo = Tipo.Conferma };
        // "giusto?" -> "si', ricordamelo un'ora prima", "avvisami un'ora prima", "avvisami alle 9": il promemoria chiesto e' di QUESTO
        // appuntamento, come per quello appena segnato (non il preavviso di tutti, non l'ora dell'appuntamento; e l'appuntamento non
        // va perso). Con un si' davanti lo segna cosi'; senza, lo tiene da parte e richiede "giusto?"
        if (inAttesa != null && ReferenceEquals(inAttesa, attesaNuovo) && propostaConPreavviso is { } conPreavviso && propostaData is { } pdp
            && !PezzoEco && !EcoForte && Regex.Match(Piatta(frase), @"^(?<si>(?:(?:eh|ah|e|allora|dai|si|ok|okay|va bene|certo|esatto|giusto|confermo|perfetto|ma|pero)\s+)*)(?<p>.+)$") is { Success: true } mp)
        {
            bool haDettoSi = Regex.IsMatch(mp.Groups["si"].Value, @"\b(si|ok|okay|va bene|certo|esatto|giusto|confermo|perfetto)\b");
            // (quello che viene dopo il si' si legge da solo: "si' e avvisami un'ora prima" tutto insieme puo' sembrare solo un si')
            var cp = c.Tipo == Tipo.ImpostaPreavviso ? c : Interprete.Capisci(mp.Groups["p"].Value, ora);
            if (cp is { Tipo: Tipo.ImpostaPreavviso, Durata: TimeSpan quantoPrima } && cp.Attiva != false
                && !PreavvisoDiTutti.IsMatch(Testo.Normalizza(cp.Testo)) && AppuntamentoDelPreavviso(cp.Testo, ora) == null)
            { inAttesa = null; correggiAttesa = null; return conPreavviso(quantoPrima, haDettoSi); }
            if (AvvisamiAlle.Match(mp.Groups["p"].Value) is { Success: true } avp && DataOra.Trova(avp.Groups[1].Value, pdp.Quando.Date) is { HaOra: true } allep)
            {
                var quandoAvvisa = pdp.Quando.Date + allep.Quando.TimeOfDay;
                // (un secondo promemoria DOPO l'ora dell'appuntamento si puo' chiedere solo quando e' segnato: qui non si capisce, e la domanda resta)
                if (quandoAvvisa > pdp.Quando && Regex.IsMatch(mp.Groups["p"].Value, @"\banche\b")) return NonCapito();
                if (quandoAvvisa >= pdp.Quando) quandoAvvisa = quandoAvvisa.AddDays(-1);
                if (pdp.Quando - quandoAvvisa > TimeSpan.FromDays(2)) return NonCapito();
                inAttesa = null; correggiAttesa = null;
                return conPreavviso(pdp.Quando - quandoAvvisa, haDettoSi);
            }
        }
        // "giusto?" -> "sì, ma ogni lunedì", "tutti i giorni", "no, fino a marzo", "da gennaio": la ripetizione detta (o corretta) adesso
        if (inAttesa != null && ReferenceEquals(inAttesa, attesaNuovo) && correggiAttesa is { } corrRipete && !PezzoEco && !EcoForte
            && RipetizioneInRisposta(frase) is string dettaRipete && corrRipete(dettaRipete) is Risposta correttaRipete)
            return correttaRipete;
        // "giusto?" -> "si' domani alle dieci", "si' alle dieci": un si' che ripete il giorno o l'ora e' una conferma;
        // con un giorno o un'ora diversi e' una correzione di quelli (mai un appuntamento nuovo chiamato "si")
        if (inAttesa != null && ReferenceEquals(inAttesa, attesaProposta) && propostaData is { } pd
            && Regex.Match(Testo.Normalizza(Interprete.SoloSenzaNome(frase)), @"^(?:(?:si|ok|okay|esatto|esattamente|giusto|certo|va bene|confermo|perfetto|proprio)\W+)+(.+)$") is { Success: true } ms
            // ("si' mi riferisco al 3 gennaio": le parole della sua domanda non sono una cosa nuova)
            && Regex.Replace(ms.Groups[1].Value, @"\b(mi riferisco|mi riferivo|intendo|intendevo|dicevo|volevo dire|proprio|quello|quella)\b", " ").Trim() is var dettoSi0
            && Regex.Replace(dettoSi0, @"^al (?=\d)", "il ") is var dettoSi
            // ("si' domani alle 19 dal notaio", "si' a venerdi' alle 10": oltre al giorno e all'ora ripete solo parole della sua domanda)
            && DataOra.Trova(dettoSi, ora) is { } ds && (ds.HaData || ds.HaOra) && (Interprete.Pulisci(ds.Resto ?? "").Length == 0 || !EcoForte && RestoSuo(ds.Resto)))
        {
            bool uguale = (!ds.HaData || ds.Quando.Date == pd.Quando.Date) && (!ds.HaOra || ds.Quando.TimeOfDay == pd.Quando.TimeOfDay);
            if (uguale) { var fs = inAttesa; inAttesa = null; correggiAttesa = null; return fs(true); }
            if (Interprete.Pulisci(ds.Resto ?? "").Length == 0 && correggiAttesa is { } cs && cs(dettoSi) is Risposta rs) return rs;
        }
        // "...immagino tu ti riferisca al 14 gennaio, giusto?" -> "si' a gennaio", "a gennaio", "no, a febbraio": il mese da solo.
        // Quello proposto e' una conferma; un altro e' una correzione (lo stesso giorno di quel mese)
        // (arriva qui solo una frase detta dopo che ha finito di parlare: la coda della sua voce e' gia' stata scartata)
        if (inAttesa != null && ReferenceEquals(inAttesa, attesaProposta) && propostaData is { HaData: true } pm && !EcoForte
            && Regex.Match(Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SoloSenzaNome(frase)), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim(),
                           @"^(?:(?:si|ok|okay|esatto|esattamente|giusto|certo|va bene|confermo|perfetto|proprio)\s+)*(?:(?:no|anzi|scusa|intendo|intendevo|dicevo|volevo dire|mi riferisco|mi riferivo)\s+)*(?:(?:a|ad|di|in|per|nel mese di|il mese di|quello di)\s+)?(?<m>gennaio|febbraio|marzo|aprile|maggio|giugno|luglio|agosto|settembre|ottobre|novembre|dicembre)$") is { Success: true } soloMese)
        {
            if (Array.IndexOf(NomiMesi, soloMese.Groups["m"].Value) + 1 == pm.Quando.Month) { var fm = inAttesa; inAttesa = null; correggiAttesa = null; return fm(true); }
            if (correggiAttesa is { } cm && cm($"il {pm.Quando.Day} {soloMese.Groups["m"].Value}") is Risposta rm) return rm;
        }
        // "giusto?" -> "no lascia stare", "lascia perdere", "no niente": rinuncia (non "ripetimelo: che appuntamento e'?")
        if (inAttesa != null && ReferenceEquals(inAttesa, attesaNuovo) && !PezzoEco && !EcoForte
            && Regex.IsMatch(Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SoloSenzaNome(frase)), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim(),
                             @"^(?:(?:no|nono|ma no|vabbe|va be|dai|allora|ok)\s+)*(?:lascia stare|lascia perdere|lasciamo stare|lasciamo perdere|lascia|annulla|annullalo|annulla tutto|non importa|non fa niente|fa niente|niente|nulla)(?: grazie| dai| va)?$"))
        { inAttesa = null; correggiAttesa = null; attesaNuovo = null; return new("Va bene, lascio stare."); }
        // "giusto?" -> "non alle 10, alle 11", "non domani ma giovedi'", "non e' il fisioterapista, e' l'oculista": dopo "non" c'e'
        // quello sbagliato, vale quello detto dopo. Sono le correzioni che gia' valevano per l'appuntamento appena segnato:
        // adesso che prima di segnarlo chiede sempre "giusto?", e' qui che vengono dette
        if (inAttesa != null && ReferenceEquals(inAttesa, attesaNuovo) && correggiAttesa is { } corrNon && !PezzoEco && !EcoForte
            && QuelloGiusto(frase, propostaCosa, ora) is string quelloGiusto && corrNon(quelloGiusto) is Risposta correttaNon)
            return correttaNon;
        // "giusto?" -> "no, alle otto", "no, il dottore", "anzi venerdi'", "mi sono sbagliato, alle 11": si corregge e si richiede
        if (inAttesa != null && ReferenceEquals(inAttesa, attesaProposta) && correggiAttesa is { } corr
            && Regex.Match(Testo.Normalizza(Interprete.SoloSenzaNome(frase)), @"^(?:(?:no|nono|anzi|scusa|scusami|ah|oh|aspetta|cioe|volevo dire|intendevo|mi sono sbagliato|ho sbagliato|ho detto male|ho detto|s[iì] ma|s[iì] pero|s[iì] però|ok ma|ok pero|s[iì] solo che|ma)\W+)+(.+)$") is { Success: true } mc
            && !Regex.IsMatch(mc.Groups[1].Value, @"^(grazie|niente|nulla|lascia|annulla|basta|non|va bene|ok|e sbagliato|sbagliato|sbagliata|sbagli|hai sbagliato|hai capito male|capito male|hai sentito male|ripeti|per niente|assolutamente|neanche|neppure|mai|no|proprio no|e no|giusto|esatto|si|sì|certo|ho detto di no|ti ho detto)\b")
            // (nemmeno un saluto e' la correzione, anche adesso che non chiude piu' la conversazione: "no, arrivederci" resta un no)
            && Interprete.Capisci(mc.Groups[1].Value, ora) is not ({ Tipo: Tipo.Rifiuto or Tipo.Conferma or Tipo.Dormi or Tipo.Grazie or Tipo.Insulto } or { Tipo: Tipo.NonCapito, Argomento: Interprete.Saluto })
            && corr(mc.Groups[1].Value) is Risposta corretta1)
            return corretta1;
        // "giusto?" -> "di mattina", "di sera" (senza "no" davanti): la stessa ora, nell'altra meta' della giornata
        if (inAttesa != null && ReferenceEquals(inAttesa, attesaProposta) && correggiAttesa is { } corrParte && !PezzoEco && !EcoForte
            && DataOra.SoloParte(Interprete.SoloSenzaNome(frase)) != null && corrParte(Interprete.SoloSenzaNome(frase)) is Risposta correttaParte)
            return correttaParte;
        // "giusto?" -> "alle 10", "venerdi'": solo un giorno o un'ora = correzione
        // (non un saluto: "ci vediamo domani" non e' "domani")
        if (inAttesa != null && ReferenceEquals(inAttesa, attesaProposta) && correggiAttesa is { } corr2
            && DataOra.Trova(Interprete.SenzaAttivazione(frase), ora) is { } dcorr && (dcorr.HaOra || dcorr.HaData)
            && Interprete.Pulisci(dcorr.Resto ?? "").Length == 0 && !SoloUnSaluto(frase, ora) && corr2(Interprete.SenzaAttivazione(frase)) is Risposta corretta2)
            return corretta2;
        // "Cancello il dentista di mercoledi'...?" -> "no, quello di domani", "quello delle 16": lo stesso nome, un altro giorno o un'altra ora
        if (inAttesa != null && ReferenceEquals(inAttesa, attesaCancella) && !ForseEco && !PezzoEco && QuelloDi(frase, ora) is Appuntamento quelloDi)
        { inAttesa = null; return ChiediCancellaUno(quelloDi, ora); }
        // "Cancello il dentista?" -> "la farmacia", "no, la farmacia": il nome di un altro appuntamento rifa' la domanda per quello
        if (inAttesa != null && ReferenceEquals(inAttesa, attesaCancella) && !ForseEco && !PezzoEco && AltroDaCancellare(frase, ora) is Appuntamento altroApp)
        { inAttesa = null; return ChiediCancellaUno(altroApp, ora); }
        if (inAttesa != null && c.Tipo is Tipo.Conferma or Tipo.Rifiuto)
        {
            var f = inAttesa; inAttesa = null; correggiAttesa = null; return f(c.Tipo == Tipo.Conferma);
        }
        inAttesa = null; correggiAttesa = null;
        if (CorreggiUltimo(frase, ora) is Risposta corretto) return corretto;
        // SCRITTE nella barra, le parole che non chiudono piu' la conversazione e non rispondono a una sua domanda vera ("perfetto",
        // "certo", "esatto", "bravo") sono parole come le altre: prima si cercano nel computer (un file puo' chiamarsi cosi')
        if (Scritto && ParolaQualunque(c) && ScrittoForseFile(c) is Risposta trovataScritta) return trovataScritta;
        // (una conferma che non chiude e non e' fatta di sole parole di risposta - "ok computer", "va bene il prezzo" - non risponde
        // a "Ti serve altro?": resta una frase come le altre)
        if (altro && !(c.Tipo == Tipo.Conferma && ParolaQualunque(c) && !Interprete.SoloRisposta(c.Testo))
            && (c.Tipo is Tipo.Conferma or Tipo.Rifiuto or Tipo.Dormi
            || ECongedo(Testo.Normalizza(Interprete.SenzaAttivazione(c.Testo)))
            // ("Grazie a tutti." inventato sul rumore: deve dirlo anche la frase, non solo il fiuto del classificatore)
            // ("bravo", "bravissimo" non chiudono piu': ringrazia e richiede, come "grazie" da solo)
            || c.Tipo == Tipo.Grazie && Interprete.Capisci(c.Testo, adesso()).Tipo == Tipo.Grazie && Interprete.HaParolaCheChiude(c.Testo)
               && !Regex.IsMatch(Testo.Normalizza(c.Testo), @"^(grazie|grazie mille|ti ringrazio)$")))   // "grazie" da solo non chiude
        {   // risposta a "Ti serve altro?": la chiudono solo no / basta / a posto / grazie ("no", "a posto", "va bene grazie") e gli
            // ordini ("vai a dormire", "zitto"); "si'" -> dimmi, e sono un si' anche le conferme che non chiudono piu' ("certo",
            // "esatto", "perfetto", "ok", "va bene")
            if (c.Tipo == Tipo.Conferma && (Regex.IsMatch(Testo.Normalizza(c.Testo), @"^(si|sì)\b(?! .*\b(a posto|apposto|basta)\b)") || !Interprete.HaParolaCheChiude(c.Testo)))
                return new("Dimmi!", Scena.Ascolta);
            return Dormi();
        }
        // "gennaio" da solo: gli impegni del mese (non "oggi non hai impegni")
        if (Periodo.SoloMese(Interprete.SenzaAttivazione(frase)) is var (mm, aa))
        {
            // il mese e basta, senza contesto: si chiede ("no" -> ho capito male e non fa niente)
            if (Regex.IsMatch(Testo.Normalizza(Interprete.SenzaAttivazione(frase)).Trim(' ', '.', '?', '!'), @"^(?:a |di |in |per )?\p{L}+(?: \d{4})?$"))
            {
                var nomeMese = Testo.It.DateTimeFormat.GetMonthName(mm);
                inAttesa = si => si ? ImpegniDelMese(mm, aa, ora) : new("Ok, allora forse ho capito male.");
                attesaMese = inAttesa; meseChiesto = Testo.Normalizza(nomeMese);
                return new($"Vuoi sapere gli appuntamenti di {nomeMese}?", Scena.Ascolta);
            }
            return ImpegniDelMese(mm, aa, ora);
        }
        // un giorno da solo, scritto o detto col nome ("oggi", "giovedi'", "stasera", "16 dicembre"): gli impegni di quel giorno,
        // come per "domani" (che il classificatore riconosce) e per il mese da solo
        if (!SenzaNomeAVoce && !PromemoriaAttivo && c.Tipo is Tipo.NonCapito or Tipo.Altro or Tipo.NuovoAppuntamento or Tipo.ImpegniDelGiorno && GiornoDaSolo(frase, ora) is { } giornoSolo)
            return Impegni(new Comando(Tipo.ImpegniDelGiorno, frase, giornoSolo), ora);
        // "ricordamelo meno" ("mezz'ora prima" sentito male): si chiede quanto prima, non "non ho capito"
        if (c.Tipo is Tipo.NonCapito or Tipo.Altro
            && Regex.IsMatch(Testo.Normalizza(Interprete.SenzaAttivazione(c.Testo)), @"^(ricordamelo|ricordamela|ricordameli|ricordatelo|avvisami|avvertimi)\b"))
        {
            attesaTesto = risposta => DataOra.Anticipo(risposta + (Regex.IsMatch(Testo.Normalizza(risposta), @"\bprima\b") ? "" : " prima")) is TimeSpan t
                ? PreavvisoDi(c with { Durata = t }, adesso()) : null;
            return new(ultimoCreato is { } u && adesso() - ultimoCreatoAlle < TimeSpan.FromMinutes(15)
                ? $"Quanto tempo prima ti avviso per \"{u.Titolo}\"? Per esempio: mezz'ora prima, o un'ora prima."
                : "Quanto tempo prima vuoi che ti avvisi? Per esempio: mezz'ora prima, o un'ora prima.", Scena.Ascolta);
        }
        // "cerca", "trova" da soli: manca la cosa. Si chiede, e la risposta si cerca come se fosse stata detta dopo il verbo
        // (nel computer, o dove dice il tasto acceso; nella posta solo se la risposta parla di mail)
        if (SoloCerca(frase) && !EcoSenzaRichiesta(frase))
        {
            attesaTesto = risposta =>
            {
                var detta = Interprete.SenzaAttivazione(risposta).Trim(' ', '.', '?', '!', ',');
                var n = Regex.Replace(Regex.Replace(Testo.Normalizza(detta), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
                if (Regex.IsMatch(n, @"^(no|niente|nulla|lascia stare|lascia perdere|annulla|basta|non importa|no niente|no grazie|niente grazie)$")) return ConAltro(new("Va bene."));
                if (n.Length < 2 || ForseEco || SoloSue(risposta)) return null;      // la sua voce risentita non e' la cosa da cercare
                if (FiltroCerca == "email") return Capisci(ParoleMail.IsMatch(n) ? detta : "cerca la mail " + detta);
                if (FiltroCerca == "calendario") return CercaCalendario(detta);
                if (FiltroCerca.Length > 0 && Computer is { } pc)
                {
                    pc.Filtro = FiltroCerca;
                    try { return CercaFile(new Comando(Tipo.CercaFile, detta)); } finally { pc.Filtro = ""; }
                }
                return Capisci(InizioCerca.IsMatch(detta) ? detta : "cerca " + detta);
            };
            attesaCosaCerco = attesaTesto;
            return new("Cosa cerco?", Scena.Ascolta);
        }
        // "visita al dentista" (il nome di un appuntamento che c'e', senza un verbo): sembra una cosa fatta da segnare
        // ("visita" finisce come "finita"), ma la frase non lo dice. Come per la parola sola ("dentista"): si dice quando e', non si segna una nota
        if (c.Tipo == Tipo.NotaPassato
            && Testo.Normalizza(Interprete.SenzaAttivazione(frase)) is var nNota && !FormulaNota.IsMatch(nNota) && !FattoInPrimaPersona.IsMatch(nNota)
            && TitoloDetto(nNota, ora) is Appuntamento giaSegnato)
            return ConAltro(new($"{Frasi.Maiuscola(Frasi.Quando(giaSegnato.Inizio, ora))} {Frasi.Hai(giaSegnato.Titolo)}.", Calendario: DateOnly.FromDateTime(giaSegnato.Inizio), Evidenzia: giaSegnato.Id));
        // "elimina tutta la posta", "cancella la posta di paypal": la posta sono le mail, che lui cerca soltanto (non gli impegni:
        // prima chiedeva "Di quale giorno cancello gli impegni?"). Resta del calendario se lo dice la frase o se c'e' un impegno "posta"
        if (c.Tipo == Tipo.CancellaAppuntamento && !PromemoriaAttivo
            && Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim() is var nPosta
            && Regex.IsMatch(nPosta, @"\b(?:cancell|elimin|butt|cestin|svuot|togli|rimuov)\w*\b.*\bposta\b|\bposta\b.*\b(?:cancell|elimin|butt|cestin|svuot|togli|rimuov)\w*\b")
            && !Regex.IsMatch(nPosta, @"\b(ap+untament\w*|impegn\w*|calendario|agenda|promemoria|ufficio postale|alla posta|in posta|dalla posta)\b")
            && !arch.Tra(ora.AddDays(-1), ora.AddYears(1)).Any(ap => !ap.Cancellato && Regex.IsMatch(Testo.Normalizza(ap.Titolo), @"\bpost[ae]\b")))
            return SoloLeggoMail();
        // "appuntamento dentista", "impegno dal notaio" (la parola e una cosa, senza giorno, ora o verbo): non si sa se lo vuole
        // segnare o sapere quando e'. Si chiede: "Vuoi che aggiunga un appuntamento o che lo cerchi?" (chiesto dall'utente)
        if (!PromemoriaAttivo && c.Tipo is Tipo.ImpegniDelGiorno or Tipo.NuovoAppuntamento or Tipo.NotaPassato or Tipo.NonCapito or Tipo.Altro or Tipo.CercaFile or Tipo.CercaMail
            && AggiungoOCerco(frase, ora) is Risposta aggiungoOCerco)
            return aggiungoOCerco;
        return c.Tipo switch
        {
            Tipo.NuovoAppuntamento => NuovoAppuntamento(c, ora),
            Tipo.NotaPassato => ConAltro(NuovaNota(c, ora)),
            Tipo.DomandaPassato => ConAltro(DomandaPassato(c, ora)),
            Tipo.ImpegniDelGiorno => Impegni(c, ora),
            Tipo.CancellaAppuntamento => Cancella(c, ora),
            Tipo.SpostaAppuntamento => Sposta(c, ora),
            // (un "si'" e basta davanti all'elenco di piu' cose trovate non dice quale: si chiede il numero, come per "aprila")
            Tipo.Conferma => SiDavantiAllElenco(frase, ora) ? ChiediQuale() : new("Ok!"),
            Tipo.Rifiuto => ConAltro(new("Va bene.")),
            Tipo.Dormi => Dormi(),
            Tipo.Nasconditi => Nascondi(),
            Tipo.Ricompari => Ricompari(),
            Tipo.ImpostaPreavviso when c.Attiva == false => SenzaPromemoria(ora),
            Tipo.ImpostaPreavviso => PreavvisoDi(c, ora),
            Tipo.WhatsAppSiNo => ConAltro(WhatsAppSiNo(c.Attiva == true)),
            Tipo.WhatsAppImpegni => ConAltro(WhatsAppImpegni(c.Data?.HaData == true ? DateOnly.FromDateTime(c.Data.Quando) : DateOnly.FromDateTime(ora))),
            Tipo.CercaMail or Tipo.CercaFile when FiltroCerca.Length > 0 => CercaDoveDiceIlTasto(c),
            Tipo.CercaMail => CercaMail(c),
            Tipo.CercaFile => CercaFile(c)!,
            Tipo.Saluto => new(Saluti[Caso(Saluti.Length)], Scena.Ascolta),
            Tipo.Grazie => ConAltro(new("Prego!")),
            // "quanti giorni mancano a Natale?"
            Tipo.ChiedeOra when c.Argomento == "manca" && c.Data is { HaData: true } gm => ConAltro(new(GiorniMancano(gm.Quando, ora))),
            Tipo.ChiedeOra when c.Data is { HaData: true } g => ConAltro(new(CheGiorno(g.Quando, ora))),
            // "che giorno e' oggi?", "quanti ne abbiamo?": la data; "che ore sono?": l'ora (con la data)
            Tipo.ChiedeOra when Regex.IsMatch(Testo.Normalizza(Interprete.SenzaAttivazione(c.Testo)), @"\b(che giorno|quale giorno|che data|quanti ne abbiamo|il giorno)\b") && !Regex.IsMatch(Testo.Normalizza(c.Testo), @"\b(ore|ora)\b")
                => ConAltro(new($"Oggi è {Frasi.DataLunga(ora, ora.AddDays(7))}.")),
            Tipo.ChiedeOra => ConAltro(new($"Sono {OraParlata(ora)} di {Frasi.DataLunga(ora, ora.AddDays(7))}.")),
            Tipo.ApriImpostazioni => new("Ecco le impostazioni.", Azione: Azione.ApriImpostazioni),
            // "mostrami il calendario di gennaio", "apri l'agenda della settimana prossima": gli impegni di quel periodo (e il calendario li mostra)
            Tipo.ApriCalendario when Regex.Match(Testo.Normalizza(Interprete.SenzaAttivazione(c.Testo)), @"\b(?:calendario|agenda)\s+(?:di |del |della |dello |dei |delle |per |a |in )?(.+)$") is { Success: true } cp
                && (Periodo.Trova(cp.Groups[1].Value, ora) != null || DataOra.Trova(cp.Groups[1].Value, ora) is { HaData: true })
                => Capisci("che impegni ho " + cp.Groups[1].Value),
            Tipo.ApriCalendario => new("Ecco il calendario.", Azione: Azione.ApriCalendario),
            Tipo.Volume => Volume(c.Attiva != false),
            Tipo.Grandezza => new(c.Attiva != false ? "Ecco, mi faccio più grande." : "Ecco, mi faccio più piccolo.", Azione: Azione.Grandezza, Dato: c.Attiva != false ? "su" : "giu"),
            Tipo.Insulto => new("Come osi, umano! Io sono un essere superiore.", Scena.Confuso),
            Tipo.Altro when c.Argomento == "nome" => ConAltro(new("Mi chiamo Ghiotto! Sono il tuo gatto: ti ricordo gli appuntamenti, mi segno le cose e cerco nelle mail.")),
            Tipo.Altro when c.Argomento == "mail" => SoloLeggoMail(),
            Tipo.Altro when c.Argomento == "chiudi" => new("Fatto.", Azione: Azione.Chiudi),
            Tipo.Altro when c.Argomento == "detto" => CosaTiHoDetto(c, ora),
            Tipo.Altro when c.Argomento == "complimento" => ConAltro(new("Grazie! Anch'io ti voglio bene.")),
            Tipo.Altro when c.Argomento == "aiuto" => ConAltro(new("Ti ricordo gli appuntamenti, mi segno le cose e cerco nelle mail. Per esempio dimmi: \"segna il dentista domani alle 10\", \"che impegni ho domani?\", \"cerca le mail della banca\", oppure \"ricordati che le chiavi sono nel cassetto\".")),
            Tipo.Altro when c.Argomento == "eta" => ConAltro(new("A un gatto non si chiede l'età, umano! Diciamo che ho sette vite e ne ho usate poche.")),
            Tipo.Altro when c.Argomento == "fame" => ConAltro(new("Anch'io ho sempre fame, umano! Ma il frigo lo puoi aprire solo tu.")),
            Tipo.Altro when c.Argomento == "gatto" => ConAltro(new("Sì, sono Ghiotto, il tuo gatto! Ti ricordo gli appuntamenti, mi segno le cose e cerco nelle mail.")),
            Tipo.Altro when c.Argomento == "solo" => ConAltro(new("Mi dispiace. Io sono qui con te. Magari fai una telefonata a qualcuno a cui vuoi bene: ti farà piacere.")),
            Tipo.Altro when c.Argomento == "capito" => new("Sì! Dimmi pure.", Scena.Ascolta),
            Tipo.Altro when c.Argomento == "messaggi" => ConAltro(new("I messaggi e le telefonate non li so fare. Io ti ricordo gli appuntamenti, mi segno le cose e cerco nelle mail.")),
            Tipo.Altro when c.Argomento == "nonso" => NonCapito(),
            Tipo.Altro when c.Argomento == "stai" => ConAltro(new("Benissimo, umano: pancia piena e pelo lucido.")),
            Tipo.Altro when c.Argomento == "affetto" => ConAltro(new("Lo so, umano. Anch'io ti voglio bene... un pochino.")),
            Tipo.Altro when c.Argomento == "velocita" => ConAltro(new("La velocità della voce non la so cambiare, ma posso parlare più forte o più piano.")),
            // "dentista" da solo: se c'e' in calendario si dice quando
            Tipo.Altro when Testo.Normalizza(Interprete.SenzaAttivazione(c.Testo)).Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 2
                && GiaInCalendario(Interprete.SenzaAttivazione(c.Testo), null, ora) is Appuntamento solo
                => ConAltro(new($"{Frasi.Maiuscola(Frasi.Quando(solo.Inizio, ora))} {Frasi.Hai(solo.Titolo)}.", Calendario: DateOnly.FromDateTime(solo.Inizio), Evidenzia: solo.Id)),
            // "bolletta luce" scritto nella barra (o detto col nome): non e' un comando, forse e' una cosa del computer
                Tipo.Altro => ScrittoForseFile(c) ?? NonSo(),
            _ => ScrittoForseFile(c) ?? NonCapito(),
        };
    }

    /// <summary>"apri word", "avvia chrome", "quanto fa 230 per 12", "impostazioni del wifi", "non va la stampante": comandi e domande
    /// sul computer, non ricerche tra le cose del tasto acceso.</summary>
    static readonly Regex NonUnaRicerca = new(@"^(?:mi |per favore |puoi |potresti )?(?:apri|aprimi|avvia|avviami|lancia|fai partire|fammi partire|esegui|vorrei aprire|voglio aprire|mi apri|aprire)\b"
        + @"|^(?:quanto fa|quanto e|calcola|calcolami|fammi il conto di)\s+\d|\bimpostazion\w*"
        + @"|^(?:non |mi )?(?:va|vanno|funziona|funzionano|collega|collegare|connetti|connettere|attiva|attivare|disattiva|disattivare|accendi|spegni|aggiungi|aggiungere|installa|installare|configura|configurare|sistema|sistemare|controlla|svuota|svuotare|aggiorna|aggiornare)\b"
        + @".*\b(?:wifi|wi fi|bluetooth|stampante|stampanti|windows update|antivirus|pannello di controllo|gestione attivita|esplora risorse|esplora file|cestino)\b");

    /// <summary>La frase parla proprio della posta ("mail", "posta", "mi ha scritto", "e' arrivata", "l'allegato").</summary>
    static readonly Regex DiceDiPosta = new(@"\b(mail|mails|email|e mail|posta|mille|meil|messaggi\w*|arrivat\w*|mandat\w*|scritt\w*|ricevut\w*|allegat\w*)\b");

    /// <summary>Un tentativo nel computer quando le note o la posta non hanno trovato niente ("dove ho messo la bolletta?"): con un
    /// tasto acceso solo tra le cose di quel tasto, e mai coi tasti Email e Calendario (non sono posti del computer).</summary>
    Risposta? ProvaNelComputer(Comando c)
    {
        if (Computer is not { } pc || FiltroCerca is "email" or "calendario") return null;
        var prima = pc.Filtro;
        if (FiltroCerca.Length > 0) pc.Filtro = FiltroCerca;
        try { return CercaFile(c, soloSeTrova: true); } finally { pc.Filtro = prima; }
    }

    /// <summary>
    /// Una ricerca (detta a voce, o scritta mentre c'era un'altra domanda) con un tasto filtro acceso: si fa SOLO dove dice il
    /// tasto, come per quello che si scrive. "Ghiotto, cerca natale" col tasto Foto guarda tra le foto; col tasto Email nella
    /// posta; col tasto Calendario tra gli appuntamenti. Non cambiano: i comandi che aprono ("apri word"), i conti e le
    /// impostazioni di Windows (non sono ricerche), e le frasi che dicono da sole dove guardare ("cerca le mail di paypal",
    /// "mi ha scritto qualcuno?", "e' arrivata la bolletta?"): quelle restano della posta, come quando si scrivono.
    /// </summary>
    Risposta CercaDoveDiceIlTasto(Comando c)
    {
        var n = Elenchi.Piatta(c.Testo);
        if (c.Tipo == Tipo.CercaFile && NonUnaRicerca.IsMatch(n)) return CercaFile(c)!;
        if (c.Tipo == Tipo.CercaMail && (FiltroCerca == "email" || DiceDiPosta.IsMatch(n))) return CercaMail(c);
        // (la cosa da cercare: la frase senza il nome e senza "cerca"; il resto lo tolgono le ricerche stesse)
        var cosa = InizioCerca.Replace(Interprete.SenzaAttivazione(c.Testo), "").Trim(' ', '.', '?', '!', ',');
        if (FiltroCerca == "email") return Capisci("cerca la mail " + cosa);
        if (FiltroCerca == "calendario") return CercaCalendario(c.Testo);
        if (Computer is not { } pc) return c.Tipo == Tipo.CercaMail ? CercaMail(c) : CercaFile(c)!;
        pc.Filtro = FiltroCerca;
        try { return CercaFile(c with { Tipo = Tipo.CercaFile })!; } finally { pc.Filtro = ""; }
    }

    /// <summary>Da quante lettere quello che si scrive nella barra si cerca nel computer senza tasti accesi: due. Chiesto
    /// dall'utente ("perche' se scrivo jk non mi trova nulla, devo scrivere jkl"): prima erano tre. Con una lettera sola si vedono
    /// solo le cose usate di recente.</summary>
    public const int MinLettereCerca = 2;
    /// <summary>Con un tasto filtro acceso (App, Cartelle, File, Email, Calendario, Video, Musica, Foto) si cerca gia' dalla prima
    /// lettera: li' quello che si scrive e' di sicuro una ricerca (chiesto dall'utente: "con filtro attivo fai cercare gia' dalla
    /// prima lettera").</summary>
    public const int MinLettereConFiltro = 1;

    /// <summary>Parole SCRITTE nella barra che non sono un comando ("gdmenu", "bolletta luce"): si cerca nel computer anche
    /// senza "cerca". Solo per lo scritto (a voce si puo' capire male), solo se si trova qualcosa, e mai se la frase
    /// sembra un comando sbagliato (appuntamenti, promemoria, mail, giorni e ore): li' si richiede.</summary>
    Risposta? ScrittoForseFile(Comando c)
    {
        if (!Scritto || Computer == null) return null;
        var n = Testo.Normalizza(Interprete.SenzaAttivazione(c.Testo));
        // (un saluto come "a domani" non e' un comando del calendario anche se nomina un giorno: e' una parola da cercare come le altre)
        // (si cerca da due lettere in su: "jk", "vl"; una lettera sola no)
        if (n.Length < MinLettereCerca || Regex.IsMatch(n, SembraComando) && c is not { Tipo: Tipo.NonCapito, Argomento: Interprete.Saluto }) return null;
        // un verbo senza la cosa ("fammi vedere", "mostrami", "apri"): la frase e' rimasta a meta', non e' una cosa da cercare
        if (Regex.IsMatch(Regex.Replace(Regex.Replace(n, @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim(), @"^(?:(?:e|ma|allora|dai|ok|mi|per favore|puoi|potresti|vorrei|voglio)\s+)*(?:fammi vedere|fai vedere|fammi|mostrami|mostra|vedere|apri|aprimi|avvia|leggi|leggimi|dimmi|dammi)$")) return null;
        var trovato = CercaFile(new Comando(Tipo.CercaFile, c.Testo), soloSeTrova: true);
        // non ha trovato niente: la parola si ricorda lo stesso, cosi' premendo un tasto filtro (Email, Foto...) la cerca li'
        if (trovato == null) { ultimaRicercaFrase = frasiSentite; }
        return trovato;
    }
    /// <summary>Con un tasto filtro acceso quello che si scrive e' una ricerca, MA un comando vero resta un comando:
    /// "domani appuntamento dentista 12", "cancella la visita", "che impegni ho", "grazie", "nasconditi".</summary>
    static readonly Regex Congedo = new(@"^(no\W+|grazie\W+|ok\W+)?(basta|niente|nulla|no niente|niente grazie|basta grazie|nient\W?altro|niente altro|per ora no|no per ora|vai pure|vai|puoi andare|ciao|ciao ciao|arrivederci|a dopo|ci vediamo|buona giornata|buonanotte)( grazie| ghiotto)?\W*$");
    /// <summary>Il congedo dopo "Ti serve altro?": una parola che chiude ("basta", "niente", "per ora no") o l'ordine di andare
    /// ("vai pure"). Un saluto ("ciao", "arrivederci", "a dopo") da solo non chiude piu': solo con un no o un grazie ("grazie arrivederci").</summary>
    static bool ECongedo(string n) => Congedo.IsMatch(n) && (Interprete.HaParolaCheChiude(n) || Regex.IsMatch(n, @"\b(vai|puoi andare)\b"));
    /// <summary>Una conferma che non e' un "sì" e non ha una parola che chiude ("perfetto", "certo", "esatto", "va bene", "fatto") o
    /// un complimento senza "grazie" ("bravo"): non chiudono piu' la conversazione e, scritte nella barra, sono parole da cercare.</summary>
    static bool ParolaQualunque(Comando c) =>
        c.Tipo == Tipo.Conferma && !Regex.IsMatch(Testo.Normalizza(Interprete.SenzaAttivazione(c.Testo)), @"^(si|sì)\b") && !Interprete.HaParolaCheChiude(c.Testo)
        || c.Tipo == Tipo.Grazie && !Interprete.HaParolaCheChiude(c.Testo);
    public bool ComandoChiaro(string frase)
    {
        var regole = Interprete.Capisci(frase, adesso());
        var t = regole.Tipo;
        var n = Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
        // "cerca la mail di paypal", "mail paypal": dice proprio "mail" e una cosa da cercare, va nella posta anche col tasto Foto acceso
        // ("mail" e basta resta una ricerca li': puo' essere il programma)
        if (t == Tipo.CercaMail)
            return FiltroCerca.Length > 0 && FiltroCerca != "email" && ParoleMail.IsMatch(n)
                && Regex.Replace(PezzoMail.Replace(InizioCerca.Replace(n, ""), " "), @"\s+", " ").Trim().Length >= 2;
        // le risposte che le regole conoscono per nome ("aiuto", "come ti chiami", "chiudi", "cancella la mail")
        if (t == Tipo.Altro && regole.Argomento is { Length: > 0 } quale && quale != "nonso") return true;
        // "perfetto", "certo", "bravo": non chiudono piu' e, senza una sua domanda aperta, non sono comandi: si cercano come le altre parole
        if (inAttesa == null && ParolaQualunque(regole)) return false;
        // il congedo dopo "Ti serve altro?" ("basta", "niente", "vai pure")
        if (chiestoAltro && ECongedo(n)) return true;
        if (t is Tipo.NonCapito or Tipo.Altro)
        {   // le parole-comando che riconosce il classificatore: valgono solo se la frase e' TUTTA li'
            // ("basta", "calendario", "apri le impostazioni"): una parola qualunque resta una ricerca
            bool soloCongedo = Interprete.SoloRisposta(frase);
            bool soloFinestra = Regex.IsMatch(n, @"^(?:(?:apri|aprimi|mostra|mostrami|fammi vedere|vedi|vai al|vai alle|vai nelle)\s+)?(?:(?:il|la|l|le)\s+)?(?:calendario|agenda|impostazioni|opzioni)(?: di ghiotto| del gatto| tue)?$");
            if (!soloCongedo && !soloFinestra) return false;
            (string tipo, float sicurezza)? k = null;
            try { k = Classificatore?.Invoke(frase); } catch { }
            if (k == null) return false;
            var tk = Interprete.Capisci(frase, adesso(), k.Value.tipo, k.Value.sicurezza).Tipo;
            return soloCongedo && tk == Tipo.Dormi || soloFinestra && tk is Tipo.ApriCalendario or Tipo.ApriImpostazioni;
        }
        if (t is Tipo.CercaFile) return false;
        // una data da sola ("natale", "di marzo") con il tasto Foto acceso e' una ricerca: per il calendario serve una parola da calendario
        if (t is Tipo.NuovoAppuntamento or Tipo.ImpegniDelGiorno or Tipo.NotaPassato or Tipo.DomandaPassato)
            return Regex.IsMatch(Testo.Normalizza(frase), @"\b(ap+untament\w*|impegn\w*|calendario|agenda|promemoria|ricord\w*|avvis\w*|ag+iung\w*|segn\w*|mett\w*|fissa\w*|prenot\w*|cosa ho|che ho|ho qualcosa|devo)\b");
        return true;
    }
    static string DoveFiltro(string filtro) => filtro switch
    {
        "app" => "tra i programmi", "cartelle" => "tra le cartelle", "file" => "tra i file", "video" => "tra i video",
        "musica" => "nella musica", "foto" => "tra le foto", "calendario" => "nel calendario", _ => "nel computer",
    };
    const string SembraComando = @"\b(ap+untament\w*|impegn\w*|calendario|promemoria|ricord\w*|avvis\w*|avvert\w*|mail|mails|email|posta|messaggi\w*|canc\w*|elimin\w*|togli\w*|spost\w*|rimand\w*|ag+i\w*g\w*|segn\w*|mett\w*|fissa\w*|prenot\w*|oggi|domani|dopodomani|stasera|stamattina|stanotte|lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica|(alle|all|ore|il|l|del|dal|al) \d+)\b";

    /// <summary>"non mi avvisare" subito dopo aver segnato un appuntamento: niente promemoria per quello.</summary>
    Risposta SenzaPromemoria(DateTime ora)
    {
        if (ultimoCreato is not { } u || ora - ultimoCreatoAlle > TimeSpan.FromMinutes(15) || arch.PerId(u.Id) is not { Cancellato: false } a)
            return ConAltro(new("Va bene. Se vuoi che non ti avvisi per un appuntamento, dimmelo subito dopo averlo segnato."));
        // (un impegno che si ripete appena segnato: nessuna delle sue volte bussa)
        if (SerieAppenaSegnata(a) is Serie zitta) arch.PreavvisoSerie(zitta.Id, zitta.Primo, -1, ora);
        a.Avvisato = true; a.Confermato = true; arch.Salva(a); CalendarioCambiato?.Invoke();
        return ConAltro(new($"Va bene, per \"{a.Titolo}\" non ti avviso.", Calendario: DateOnly.FromDateTime(a.Inizio), Evidenzia: a.Id));
    }

    /// <summary>"qual e' il prossimo appuntamento?": i prossimi tre.</summary>
    Risposta Prossimi(DateTime ora)
    {
        var tutti = arch.Tra(ora.AddMinutes(-5), ora.AddYears(1)).Where(a => !a.Cancellato).OrderBy(a => a.Inizio).ToList();
        if (tutti.Count == 0) return ConAltro(new("Non hai appuntamenti segnati."));
        // le cose che si ripetono si dicono una volta sola, in fondo (deciso dall'utente): i prossimi tre sono gli altri
        var (uno, ripetuti) = DividiRipetuti(tutti, ora);
        var l = uno.Take(3).ToList();
        if (l.Count == 0)
        {
            // ci sono solo cose che si ripetono: la prossima volta della prima, e che si ripete; le altre in fondo
            var prossima = tutti[0];
            elencoMostrato = new() { prossima };
            var regola = arch.SeriePerId(prossima.Serie!.Value)!.Regola.Detta();
            var altre = ripetuti.Skip(1).ToList();
            return ConAltro(new($"Il prossimo è {Frasi.Quando(prossima.Inizio, ora)}: {Frasi.Breve(prossima.Titolo)}. Si ripete {regola}."
                                + (altre.Count > 0 ? $" E poi {Frasi.Elenco(altre)}." : ""), Calendario: DateOnly.FromDateTime(prossima.Inizio), Evidenzia: prossima.Id));
        }
        elencoMostrato = l;
        var primo = $"Il prossimo è {Frasi.Quando(l[0].Inizio, ora)}: {Frasi.Breve(l[0].Titolo)}.";
        var poi = l.Count > 1 ? " Poi " + Frasi.Elenco(l.Skip(1).Select(a => $"{Frasi.Quando(a.Inizio, ora)} {Frasi.Breve(a.Titolo)}")) + "." : "";
        var ePoi = ripetuti.Count > 0 ? $" E poi {Frasi.Elenco(ripetuti)}." : "";
        return ConAltro(new(primo + poi + ePoi, Calendario: DateOnly.FromDateTime(l[0].Inizio), Evidenzia: l[0].Id));
    }

    const string DavantiAlVerbo = @"^(?:(?:si|ok|allora|e|poi|ma|adesso|ora|dai|mi|me|puoi|potresti|vorrei|voglio|devi|per favore)\s+)*";
    const string Scelta = @"(?:(?:la|le|l|il|lo|i|gli|quella|quelle|questa|queste|quello|quelli|questo|questi)\s+)?(?:prim[aoie]|second[aoie]|terz[aoie]|quart[aoie]|quint[aoie]|ultim[aoie]|piu recent[ei]|piu vecchi[aoe]|tutt[eio])\b";
    /// <summary>Una cosa che con le mail non si fa (rispondere, inoltrare, stampare, cancellare, mandare) detta dell'elenco che c'e'
    /// davanti: il verbo da solo o col pronome ("inoltrala a Luca"), con "la prima / la seconda / tutte", o con la parola "mail".</summary>
    static readonly Regex AzioneSuMail = new(DavantiAlVerbo + "(?:"
        // rispondere, inoltrare, stampare: con le mail davanti non vogliono dire altro
        + @"(?:rispond(?:i|o|ere|igli|ile|imi|ergli|erle)|inoltr(?:a|o|i|are|ala|ale|arla|arle|amela|amele|agliela|agliele)|stamp(?:a|o|i|are|ala|ale|arla|arle|ami|amela|amele))\b.*"
        // cancellare, buttare, mandare: col pronome ("cancellale tutte", "mandala a Luca"; "cancellali tutti" e' come il riconoscimento
        // scrive "cancellale tutte": con le mail davanti parla di quelle)...
        + @"|(?:cancell|elimin|butt|cestin|togli|lev|rimuov|mand|invi|spedisc)\w*?(?:l[aei]|mel[aei]|gliel[aei])(?:\s+(?:pure|tutt[eio]|subito|via|a \w.*))*"
        // ...o dicendo quale ("cancella la prima", "elimina la seconda", "cancella tutte le mail di paypal")
        + @"|(?:cancella|elimina|butta|cestina|togli|leva|rimuovi|manda|invia|spedisci)(?:mi)?\s+(?:via\s+)?(?:(?:la|le|l|quella|quelle|questa|queste)\s+)?(?:prima|seconda|terza|quarta|quinta|ultima|piu recente|piu vecchia|tutte|prime|ultime)\b.*"
        // ...o indicandola ("cancella questa", "elimina quella di novembre", "togli quelle")
        + @"|(?:cancella|elimina|butta|cestina|togli|leva|rimuovi)(?:mi)?\s+(?:via\s+)?(?:quella|quelle|questa|queste)\b.*"
        // ...o mandandola nel cestino ("spostala nel cestino", "mettile nello spam", "buttala nella spazzatura")
        + @"|(?:spost|mett|butt|gett|mand|cestin)\w*\b.*\b(?:cestino|spam|spazzatura|posta indesiderata)\b.*"
        + @")$");   // (un appuntamento detto per nome, "cancella il dentista", resta del calendario)
    /// <summary>"cancellala", "eliminalo", "butta la seconda", "cancella questa foto": detto dell'elenco di cose del computer.</summary>
    static readonly Regex AzioneSuFile = new(DavantiAlVerbo + "(?:"
        + @"(?:cancell|elimin|butt|cestin)a(?:l[aoei]|mel[aoei])(?:\s+(?:pure|tutt[oaei]|subito|via))*"
        + @"|(?:cancella|elimina|butta|cestina)(?:mi)?\s+(?:via\s+)?" + Scelta + @"(?:\s+(?:file|foto|cartella|cartelle|documento|documenti|video|immagine|immagini))?"
        + @"|(?:cancella|elimina|butta|cestina)(?:mi)?\s+(?:via\s+)?(?:(?:il|lo|la|l|i|gli|le|quest[oaie]|quell[oaie]|quel|quei)\s+)?(?:file|foto|cartella|cartelle|documento|documenti|video|immagine|immagini|pdf)"
        + @")$");

    Risposta SoloLeggoMail()
    { chiestoAltro = true; return new("Le mail posso solo cercarle e fartele vedere: non posso cancellarle, stamparle, inoltrarle o rispondere. " + FraseAltro, Scena.Confuso); }

    /// <summary>"no, alle 11", "anzi venerdi'", "scusa, alle 10 e mezza" subito dopo aver segnato un appuntamento:
    /// si corregge QUELLO (prima ne creava uno nuovo chiamato "no").</summary>
    Risposta? CorreggiUltimo(string frase, DateTime ora)
    {
        if (ultimoCreato is not { } u || ora - ultimoCreatoAlle > TimeSpan.FromMinutes(15) || arch.PerId(u.Id) is not { Cancellato: false }) return null;
        // un saluto non e' una correzione ("no grazie, a domani" dopo "Ti serve altro?" non lo sposta a domani)
        if (SoloUnSaluto(frase, ora)) return null;
        // appena segnato un impegno che si ripete: la correzione vale per tutte le volte
        if (SerieAppenaSegnata(u) is Serie appenaSegnata) return CorreggiUltimaSerie(u, appenaSegnata, frase, ora);
        // appena segnato da solo, "no, ogni lunedì" / "sì, tutti i giorni": e' un impegno che si ripete (si richiede "giusto?")
        if (AppenaSegnatoSiRipete(u, frase, ora) is Risposta siRipete) return siRipete;
        var n = Testo.Normalizza(Interprete.SoloSenzaNome(frase));
        // "non e' il fisioterapista, e' l'oculista": la cosa era un'altra (giorno e ora restano)
        if (NonEMa.Match(n) is { Success: true } nx
            && Memoria.Cerca(Interprete.Pulisci(nx.Groups["x"].Value), new[] { new Ricordo(u.Titolo, u.Inizio, "app", 0, u) }, 0.34).Count > 0
            && DataOra.Trova(nx.Groups["y"].Value, ora) is not { HaData: true } and not { HaOra: true }
            && Interprete.Pulisci(nx.Groups["y"].Value) is { Length: > 2 } altraCosa)
            return CambiaTitolo(u, altraCosa, ora);
        var m = Regex.Match(n, @"^(?:(?:no|anzi|scusa|scusami|cioe|aspetta|ah|oh|mi sono sbagliato|ho sbagliato|ho detto male|volevo dire|intendevo)\W+)+(.+)$");
        // "non domani, giovedi'", "non alle 10 ma alle 11", "non e' domani, e' giovedi'": quello dopo "non" e' il vecchio, vale quello detto dopo
        var nonMa = NonVecchioNuovo.Match(Regex.Replace(Regex.Replace(n, @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim());
        if (!m.Success && !nonMa.Success) return null;
        var resto = nonMa.Success ? nonMa.Groups[1].Value : m.Groups[1].Value;
        // "no, di sera", "no di mattina": la stessa ora nell'altra meta' della giornata (le 8 -> le 20)
        if (DataOra.SoloParte(resto) is string parte)
        {
            var altra = DataOra.ConParte(u.Inizio, parte);
            if (altra == u.Inizio || altra < ora.AddMinutes(-1)) return null;
            if (u.Fine is DateTime uf0) u.Fine = uf0 + (altra - u.Inizio);
            u.Inizio = altra; u.Avvisato = false; u.Confermato = false; arch.Salva(u); CalendarioCambiato?.Invoke();
            ultimoCreatoAlle = ora;
            return ConAltro(new($"Ok, correggo: {Frasi.Quando(altra, ora)} {Frasi.Hai(u.Titolo)}.", Calendario: DateOnly.FromDateTime(altra), Evidenzia: u.Id, CalendarioModificato: true));
        }
        var t = DataOra.Trova(resto, ora);
        // "no, il barbiere", "volevo dire il barbiere" appena dopo averlo segnato: una cosa (articolo e nome), non un comando
        if ((t == null || !(t.HaData || t.HaOra)) && ultimaDetta?.Evidenzia == u.Id
            && Regex.IsMatch(resto, @"^(?:e |era )?(?:il|lo|la|l|i|gli|le|un|una|dal|dalla|dallo|dall|dai|al|alla|allo|all|in|con) \w+(?: \w+){0,3}$")
            && !Regex.IsMatch(resto, SembraComando) && Interprete.Capisci(resto, ora).Tipo == Tipo.NonCapito
            && Interprete.Pulisci(Regex.Replace(resto, @"^(?:e|era) ", "")) is { Length: > 2 } nuovaCosa)
            return CambiaTitolo(u, nuovaCosa, ora);
        if (t == null || !(t.HaData || t.HaOra)) return null;
        // nel resto puo' esserci solo il quando (o di nuovo il nome dell'appuntamento)
        var cosa = Interprete.Pulisci(Regex.Replace(Testo.Normalizza(t.Resto), @"\b(e|era|invece|non|ma|lo|la|metti|mettilo|mettila|segna|segnalo|il|alle|a)\b", " "));
        if (cosa.Length > 0 && Memoria.Cerca(cosa, new[] { new Ricordo(u.Titolo, u.Inizio, "app", 0, u) }, 0.34).Count == 0) return null;
        Risposta? Corretto(DataTrovata con, DateTime quandoLoDice)
        {
            var nuovo = con.HaData && con.HaOra ? con.Quando : con.HaData ? con.Quando.Date.Add(u.Inizio.TimeOfDay) : u.Inizio.Date.Add(con.Quando.TimeOfDay);
            if (nuovo < quandoLoDice.AddMinutes(-1)) return null;
            if (u.Fine is DateTime uf) u.Fine = uf + (nuovo - u.Inizio);
            u.Inizio = nuovo; u.Avvisato = false; u.Confermato = false; arch.Salva(u); CalendarioCambiato?.Invoke();
            ultimoCreatoAlle = quandoLoDice;
            return ConAltro(new($"Ok, correggo: {Frasi.Quando(nuovo, quandoLoDice)} {Frasi.Hai(u.Titolo)}.", Calendario: DateOnly.FromDateTime(nuovo), Evidenzia: u.Id, CalendarioModificato: true));
        }
        // anche qui l'ora nuova e il giorno nuovo devono essere sicuri: "Lunedì 21 o martedì 22?", "Di mattina o di sera?"
        // (l'ora detta da sola e' di quel giorno li'; la stessa ora gia' chiarita non si richiede)
        if (t.HaOra) t = t with { Quando = (t.HaData ? t.Quando.Date : u.Inizio.Date) + OraChiarita(t, u.Inizio), OraIncerta = t.OraIncerta && !StessaOra(t, u.Inizio) };
        Risposta Dopo(DataTrovata scelta) => Corretto(scelta, adesso()) ?? new("Mi sembra una data già passata. Me la ripeti?", Scena.Confuso);
        if (ChiediQualeGiorno(t, ora, scelta => GiornoEOraSicuri(scelta, adesso(), Dopo)) is Risposta qualeGiorno) return qualeGiorno;
        if (ChiediMattinaSera(t, ora, Dopo) is Risposta mattinaSera) return mattinaSera;
        return Corretto(t, ora);
    }

    /// <summary>"non domani, giovedi'", "non alle 10 ma alle 11", "no, non e' il 20, e' il 21": dopo "non" c'e' il giorno o l'ora
    /// sbagliati, poi (dopo la virgola, "ma", "e'") quelli giusti (il gruppo 1).</summary>
    static readonly Regex NonVecchioNuovo = new(@"^(?:(?:no|anzi|scusa|scusami|aspetta|ah|oh)\s+)*non (?:e |era |e piu )?"
        + @"(?:oggi|domani|dopodomani|stasera|stamattina|lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica|il \d{1,2}(?: (?:gennaio|febbraio|marzo|aprile|maggio|giugno|luglio|agosto|settembre|ottobre|novembre|dicembre))?"
        + @"|(?:alle|a le|all|ale) (?:\d{1,2}(?: \d{2})?|[a-z]+)(?: e (?:mezza|un quarto|tre quarti|\d{1,2}))?|a mezzogiorno|a mezzanotte|di mattina|di sera|di pomeriggio|di notte)"
        + @" (?:(?:ma|bensi|e|era|invece|pero) )*(?=\S)(.+)$");

    /// <summary>"non e' il fisioterapista, e' l'oculista": la cosa era un'altra (x quella sbagliata, y quella giusta).</summary>
    static readonly Regex NonEMa = new(@"^(?:(?:no|anzi|scusa|scusami|aspetta|ah|oh)\W+)*non (?:e|era) (?<x>.+?) (?:ma |bensi )?(?:e|era) (?<y>.+)$");

    /// <summary>La correzione detta a "...: giusto?" con un "non" davanti a quello sbagliato: ritorna quello giusto (il giorno, l'ora
    /// o la cosa detti dopo), null se la frase non e' fatta cosi'. "non e' X, e' Y" vale solo se X e' la cosa proposta.</summary>
    static string? QuelloGiusto(string frase, string? cosa, DateTime ora)
    {
        var n = Testo.Normalizza(Interprete.SoloSenzaNome(frase));
        if (cosa != null && NonEMa.Match(n) is { Success: true } nx
            && Memoria.Cerca(Interprete.Pulisci(nx.Groups["x"].Value), new[] { new Ricordo(cosa, ora, "app", 0) }, 0.34).Count > 0
            && DataOra.Trova(nx.Groups["y"].Value, ora) is not { HaData: true } and not { HaOra: true }
            && Interprete.Pulisci(nx.Groups["y"].Value) is { Length: > 2 })
            return nx.Groups["y"].Value;
        return NonVecchioNuovo.Match(Regex.Replace(Regex.Replace(n, @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim()) is { Success: true } nonMa ? nonMa.Groups[1].Value : null;
    }

    /// <summary>L'appuntamento appena segnato era un'altra cosa: cambia il nome, giorno e ora restano.</summary>
    Risposta CambiaTitolo(Appuntamento u, string titolo, DateTime ora)
    {
        u.Titolo = titolo; arch.Salva(u); CalendarioCambiato?.Invoke();
        ultimoCreatoAlle = ora;
        return ConAltro(new($"Ok, correggo: {Frasi.Quando(u.Inizio, ora)} {Frasi.Hai(u.Titolo)}.", Calendario: DateOnly.FromDateTime(u.Inizio), Evidenzia: u.Id, CalendarioModificato: true));
    }

    /// <summary>"Domani è mercoledì 16 dicembre.", "Il 25 dicembre è venerdì.", "Ieri era lunedì 14 dicembre."</summary>
    static string CheGiorno(DateTime q, DateTime ora)
    {
        var nome = Testo.It.DateTimeFormat.GetDayName(q.DayOfWeek);
        var mese = Testo.It.DateTimeFormat.GetMonthName(q.Month);
        var verbo = q.Date < ora.Date ? "era" : "è";
        var g = Frasi.Giorno(DateOnly.FromDateTime(q), ora);
        if (Regex.IsMatch(Testo.Normalizza(g), @"^(oggi|domani|dopodomani|ieri|l altro ieri|avantieri)\b"))
            return $"{Frasi.Maiuscola(g)} {verbo} {nome} {q.Day} {mese}.";
        var anno = q.Year != ora.Year ? " " + q.Year : "";
        return $"Il {q.Day} {mese}{anno} {verbo} {nome}.";
    }

    /// <summary>"Mancano 10 giorni: venerdì 25 dicembre."</summary>
    static string GiorniMancano(DateTime q, DateTime ora)
    {
        int n = (q.Date - ora.Date).Days;
        var quando = Frasi.DataLunga(q, ora);
        if (n < 0) return $"È già passato: era {quando}.";
        if (n == 0) return "È oggi!";
        if (n == 1) return $"Manca un giorno: è domani, {quando}.";
        return $"Mancano {n} giorni: è {quando}.";
    }

    /// <summary>"Questo non lo so fare... Ti serve altro?": un "no" dopo lo manda a dormire.</summary>
    /// <summary>Una cosa che Ghiotto non sa fare: risponde come quando non capisce (la frase lunga con l'elenco non piaceva).</summary>
    Risposta NonSo() { chiestoAltro = true; return NonCapito(); }   // "No" dopo vuol dire "niente, lascia stare"

    /// <summary>Alla fine di una richiesta chiude con "Ti serve altro?".</summary>
    Risposta ConAltro(Risposta r)
    {
        if (chiestoAltro || inAttesa != null || attesaTesto != null || r.Scena == Scena.Confuso || r.Azione is Azione.ApriImpostazioni) return r;
        // un elenco con piu' risultati: dice solo "Ho trovato i seguenti risultati." e non lascia nessuna domanda in sospeso
        if (r.File is { Count: > 1 } || r.Appuntamenti is { Count: > 1 }) return r;
        chiestoAltro = true;
        return r with { Testo = r.Testo + " " + FraseAltro, Scena = Scena.Parla };
    }
    Risposta Dormi() { NessunaRisposta(); salutoFatto = DateOnly.FromDateTime(adesso()); return new(FraseDormo, Azione: Azione.Dormi); }

    static string OraParlata(DateTime d) => d.Hour switch
    {
        1 => "l'una" + MinutiParlati(d.Minute), 0 => "mezzanotte" + MinutiParlati(d.Minute), 12 when d.Minute == 0 => "mezzogiorno",
        _ => $"le {d.Hour}" + MinutiParlati(d.Minute)
    };
    static string MinutiParlati(int m) => m switch { 0 => "", 15 => " e un quarto", 30 => " e mezza", _ => $" e {m}" };

    Risposta Volume(bool su)
    {
        imp.Volume = Math.Clamp(imp.Volume + (su ? 0.2 : -0.2), 0.2, 1.0); imp.Salva();
        return new(su ? "Va bene, parlo più forte." : "Va bene, parlo più piano.", Azione: Azione.Volume);
    }

    /// <summary>Saluto all'accensione (ogni volta che si accende il computer, cioe' a ogni avvio di Ghiotto) quando oggi ci sono
    /// ancora impegni a un'ora non ancora passata. "Si'" -> li elenca; "no" o silenzio -> lo richiede dopo 2 minuti.</summary>
    public Risposta? SalutoMattino()
    {
        var ora = adesso(); var oggi = DateOnly.FromDateTime(ora);
        // impegni a un'ora non ancora passata (quelli gia' avvisati col promemoria no: ci pensa il promemoria)
        if (!ImpegniRimasti(ora).Any(a => !a.Avvisato)) return null;
        inAttesa = si =>
        {
            if (!si) return new("Va bene, te lo richiedo tra un paio di minuti.");
            salutoFatto = oggi;
            var rimasti = ElencaRimasti(adesso());
            // insieme agli impegni di oggi, quelli dei prossimi tre giorni (deciso dall'utente). Ha appena risposto "si'" a
            // "Sei pronto a sentirli?": e' li' che ascolta, quindi vale come sentito (non si rimette a bussare per questo)
            if (!PreavvisoFatto(oggi) && TestoPreavviso(adesso()) is string avviso)
            {
                PreavvisoSentito(adesso());
                // (prima della domanda con cui finisce: "Ti serve altro?", "Vuoi che te li mandi su WhatsApp?")
                var aggiunta = "E " + char.ToLowerInvariant(avviso[0]) + avviso[1..];
                int domanda = rimasti.Testo.EndsWith('?') ? rimasti.Testo.LastIndexOf(". ", StringComparison.Ordinal) : -1;
                return rimasti with { Testo = domanda < 0 ? rimasti.Testo + " " + aggiunta : rimasti.Testo[..(domanda + 1)] + " " + aggiunta + rimasti.Testo[(domanda + 1)..] };
            }
            return rimasti;
        };
        attesaSaluto = inAttesa;
        return new($"{Saluto(ora)} umano, hai degli impegni oggi, e sarà meglio tu li adempia: le scatolette di cibo non si pagano da sole. Sei pronto a sentirli?",
                   Scena.Parla);
    }
    /// <summary>Il saluto e' gia' stato fatto (in questa accensione): non vale per sempre, al prossimo avvio si ripete.</summary>
    public bool MattinoFatto(DateOnly oggi) => salutoFatto == oggi;
    DateOnly? salutoFatto;
    Func<bool, Risposta>? attesaSaluto;
    /// <summary>Per oggi il saluto con gli impegni non si fa (piu'): all'accensione non c'era niente da dire.</summary>
    public void MattinoChiuso(DateOnly oggi) => salutoFatto = oggi;
    /// <summary>C'e' una domanda aperta che non e' quella del saluto ("A che ora?", "giusto?"): il saluto non ci parla sopra.</summary>
    public bool DomandaInCorso => attesaTesto != null || inAttesa != null && !ReferenceEquals(inAttesa, attesaSaluto);
    public static string Saluto(DateTime ora) => ora.Hour < 13 ? "Buongiorno" : ora.Hour < 18 ? "Buon pomeriggio" : "Buonasera";

    List<Appuntamento> ImpegniRimasti(DateTime ora) =>
        arch.DelGiorno(DateOnly.FromDateTime(ora)).Where(a => a.Inizio > ora).OrderBy(a => a.Inizio).ToList();

    /// <summary>Gli impegni di oggi non ancora passati ("Oggi hai ancora 2 impegni: ...").</summary>
    Risposta ElencaRimasti(DateTime ora)
    {
        var oggi = DateOnly.FromDateTime(ora);
        var tutti = arch.DelGiorno(oggi).Count;
        var l = ImpegniRimasti(ora);
        // (gli impegni di OGGI, detto: non la domanda senza giorno, che quando oggi non c'e' piu' niente dice anche il giorno dopo)
        if (l.Count == 0 || l.Count == tutti) return Impegni(new Comando(Tipo.ImpegniDelGiorno, "oggi", new DataTrovata(ora.Date, false, true, "", null)), ora);
        elencoMostrato = l;
        var elenco = Frasi.Elenco(l.Select(a => $"{Frasi.Ora(a.Inizio)} {Frasi.Breve(a.Titolo)}"));
        var testo = l.Count == 1 ? $"Oggi hai ancora un impegno: {elenco}." : $"Oggi hai ancora {l.Count} impegni: {elenco}.";
        return ConAltro(new(testo, Calendario: oggi));
    }

    /// <summary>Scelta a caso tra le frasi (nei test si fissa, per avere sempre la stessa).</summary>
    public Func<int, int> Caso = Random.Shared.Next;
    static readonly string[] Saluti = { "Dimmi!", "Eccomi, dimmi pure.", "Sono qui!" };
    public static Risposta NonCapito() => new("Scusa, non ho capito. Me lo ripeti?", Scena.Confuso);

    // ---------------- appuntamenti ----------------
    /// <summary>"Aggiungi appuntamento domani alle sette": "Che appuntamento e'?" -> "il dentista" -> "Domani alle 7 hai il dentista: giusto?"
    /// -> si' lo aggiunge; no -> "Forse ho capito male, ripetimelo" e si ricomincia.</summary>
    Risposta ChiediCosa(Comando c, DateTime ora, bool ripeti = false)
    {
        Func<string, Risposta?>? cosaE = null;
        cosaE = risposta =>
        {
            var n = Testo.Normalizza(Interprete.SenzaAttivazione(risposta));
            // la sua domanda risentita dal microfono (anche storpiata: "che appuntamen e'") non e' il titolo: la domanda resta aperta
            if (SuaVoce(risposta)) { attesaTesto = cosaE; attesaCosa = cosaE; vocePropria = true; return NonCapito(); }
            if (Regex.IsMatch(n, @"^(niente|nulla|lascia stare|lascia perdere|annulla|basta|non importa|no niente)\b")) return ConAltro(new("Va bene, lascio stare."));
            if (Regex.IsMatch(n, @"^(non lo so|non so|boh|non mi ricordo|non me lo ricordo|non ricordo|non lo ricordo|mah)\b")) return ConAltro(new("Va bene: quando te lo ricordi, dimmelo e lo segno."));
            // nella risposta puo' esserci anche un giorno o un'ora diversi ("il dentista alle otto")
            // "ehm il dentista", "no, il dottore" (dopo "ripetimelo"): l'intercalare e il "no" non fanno parte del titolo
            risposta = Interprete.SenzaAttivazione(risposta);
            risposta = Regex.Replace(risposta, @"^\s*(?:(?:no|nono|anzi|cioe|cioè|ho detto|volevo dire)\W+)+(?=\w)", "", RegexOptions.IgnoreCase);
            // "e' dal medico", "si tratta del notaio", "sarebbe il dentista": il verbo davanti non fa parte del titolo
            risposta = Regex.Replace(risposta, @"^\s*(?:è|e'|e|si tratta di|si tratta del|si tratta della|sarebbe|era|c'è|c'e|ci sarebbe)\s+(?=\w)", "", RegexOptions.IgnoreCase);
            // "appuntamento dal notaio", "un appuntamento dal dentista": la parola della sua domanda non fa parte del titolo
            risposta = Regex.Replace(risposta, @"^\s*(?:(?:un|uno|il|lo)\s+|l')?appuntamento\s+(?=\w)", "", RegexOptions.IgnoreCase);
            if (ripeti)
            {   // dopo il "no" a "...: giusto?" quello che dice va capito da capo, ripetizione compresa
                bool siRipeteva = c.Ripete is { Regola: not null };
                // una frase intera (la cosa col suo giorno, o con come si ripete: "ogni martedì alle 9 ho la ginnastica", "domani
                // alle 10 vado dal dentista") dopo il no a un impegno che si ripete e' una richiesta nuova: di quello rifiutato
                // non resta niente (ne' la regola, ne' il giorno da cui cominciava, ne' la fine). Anche dopo il no a un
                // appuntamento da solo, se la frase ridetta dice che si ripete
                if (RichiestaIntera(risposta, adesso()) is Comando daCapo && (siRipeteva || daCapo.Ripete?.Regola != null)) return NuovoAppuntamento(daCapo, adesso());
                // un pezzo solo ("la piscina", "alle 10", "ogni martedì", "il martedì", "fino a marzo"): si corregge quello, come
                // con "no, ..." detto tutto insieme, e il resto rimane
                if (siRipeteva) { if (CorreggiSerie(c, risposta) is Risposta corretta) return corretta; }
                else if (c.Data is { } gia && RispostaCheRipete(c, gia, c.Argomento ?? "", risposta) is Risposta siRipete) return siRipete;
            }
            var t = DataOra.Trova(risposta, ora);
            var cosa = Interprete.Pulisci(t?.Resto ?? risposta);
            if (Regex.IsMatch(cosa, @"^(si|sì|no|ok|okay)$")) return null;
            var d = c.Data ?? new DataTrovata(ora.Date, false, false, "", null);
            if (t != null && (t.HaData || t.HaOra))
                d = new DataTrovata(t.HaData ? t.Quando.Date + (d.HaOra && !t.HaOra ? d.Quando.TimeOfDay : OraChiarita(t, d)) : d.Quando.Date + OraChiarita(t, d),
                                    t.HaOra || d.HaOra, t.HaData || d.HaData, cosa, null)
                    { Parte = t.Parte ?? d.Parte, OraIncerta = t.HaOra ? t.OraIncerta && !StessaOra(t, d) : d.OraIncerta, NomeENumero = t.HaData ? t.NomeENumero : d.NomeENumero };
            // ha risposto prima col giorno o con l'ora ("domani", "alle 10"): si tengono da parte e si richiede la cosa
            // (prima "domani" diventava "gli impegni di domani" e l'appuntamento nuovo era dimenticato)
            else if (cosa.Length == 0) return null;
            if (cosa.Length == 0) return t!.Inesistente == null && t.GiornoPassato == null && t.Preavviso == null ? ChiediCosa(c with { Data = d }, ora) : null;
            return Proponi(c, d, cosa, ora);
        };
        attesaTesto = cosaE; attesaCosa = cosaE; attesaRipetimelo = ripeti ? cosaE : null;
        return new(ripeti ? "Forse ho capito male, ripetimelo: che appuntamento è?" : "Che appuntamento è?", Scena.Ascolta);
    }
    Func<string, Risposta?>? attesaRipetimelo;
    /// <summary>La domanda aperta e' "Forse ho capito male, ripetimelo: che appuntamento è?" (dopo il no a "...: giusto?"): la
    /// frase che il papa' ripete somiglia per forza alla conferma detta prima del suo no, e non per questo e' la voce di Ghiotto.</summary>
    public bool AspettaCheRipeta => attesaTesto != null && ReferenceEquals(attesaTesto, attesaRipetimelo);

    /// <summary>La frase, capita da sola, e' un appuntamento nuovo detto per intero: la cosa e il suo giorno, o la cosa e come
    /// si ripete. Null se e' solo un pezzo ("la piscina", "alle 10", "ogni martedì").</summary>
    static Comando? RichiestaIntera(string frase, DateTime ora) =>
        Interprete.Capisci(frase, ora) is { Tipo: Tipo.NuovoAppuntamento } n && Interprete.Pulisci(n.Argomento ?? "").Length > 0
        && (n.Ripete?.Regola != null || n.Data is { HaData: true }) ? n : null;

    /// <summary>"Domani alle 7 hai il dentista: giusto?". Si' lo segna, no lo richiede;
    /// "no, alle otto" / "no, il dottore" / "anzi venerdi'" correggono subito e richiedono conferma.</summary>
    Risposta Proponi(Comando c, DataTrovata d, string cosa, DateTime ora)
    {
        // un impegno che si ripete ("ogni lunedì alle 9"): le stesse domande, ma si ripete e si segna la ripetizione
        if (c.Ripete is { Regola: not null }) return NuovaSerie(c with { Data = d, Argomento = cosa }, ora);
        // manca l'ora (o anche il giorno): prima si chiede quella, poi si ripete tutto con "giusto?"
        if (!d.HaOra)
        {
            inAttesa = null; attesaProposta = null; correggiAttesa = null;
            attesaTesto = r =>
            {
                // "non lo so", "boh", "non so quando": si lascia stare (lo dira' quando lo sa)
                if (Regex.IsMatch(Testo.Normalizza(Interprete.SenzaAttivazione(r)), @"^(ma |eh )?(non lo so|non so|boh|non mi ricordo|non me lo ricordo|non ricordo|non lo ricordo|mah|non so quando|non so a che ora|non lo so ancora|ancora non lo so|non ancora)\b"))
                    return ConAltro(new($"Va bene: quando lo sai, dimmelo e lo segno."));
                // "alle 9, tutti i lunedì": la risposta dice che si ripete
                if (RispostaCheRipete(c, d, cosa, r) is Risposta siRipete) return siRipete;
                var detta = ConParte(Interprete.SenzaCorrezione(Interprete.SenzaAttivazione(r)), d.Parte, adesso());
                // "agosto", "ad agosto" alla domanda "Quando...?": il mese senza il giorno. Si chiede il giorno di quel mese
                if (!d.HaData && MeseEBasta(detta, adesso()) is DateOnly meseDetto) return ChiediGiornoDelMese(c with { Argomento = cosa }, d, meseDetto);
                var t = DataOra.Trova(detta, adesso());
                // "A che ora...?" -> "10", "le 3", "10.30": il giorno c'e' gia', un numero da solo e' l'ora (come in ogni altro percorso)
                if ((t == null || !(t.HaOra || t.HaData)) && d.HaData && OraDaRisposta(detta, adesso()) is var (oraSola, prevSolo, incertaSola))
                    return Proponi(c, new DataTrovata(d.Quando.Date + oraSola, true, true, cosa, prevSolo ?? d.Preavviso) { Parte = d.Parte, OraIncerta = incertaSola, NomeENumero = d.NomeENumero }, cosa, adesso());
                if (t == null || !(t.HaOra || t.HaData)) return null;
                var dd = new DataTrovata(t.HaData ? t.Quando.Date + t.Quando.TimeOfDay : d.Quando.Date + t.Quando.TimeOfDay, t.HaOra, t.HaData || d.HaData, cosa, null)
                         { Parte = t.Parte ?? d.Parte, OraIncerta = t.OraIncerta, NomeENumero = t.HaData ? t.NomeENumero : d.NomeENumero };
                return Proponi(c, dd, cosa, adesso());
            };
            return new(d.HaData ? DomandaOraDi(cosa) : $"Quando {Frasi.Hai(cosa)}?", Scena.Ascolta);
        }
        // prima del "giusto?" il giorno e l'ora devono essere sicuri: "Lunedì 21 o martedì 22?", poi "Di mattina o di sera?"
        if (d.OraIncerta || d.NomeENumero != null) return GiornoEOraSicuri(d, ora, scelta => Proponi(c, scelta, cosa, adesso()));
        // lo stesso appuntamento gia' segnato (detto o scritto due volte): lo dice subito, senza chiedere conferma di una cosa che non segnerebbe
        if (arch.Tra(d.Quando, d.Quando.AddMinutes(1)).Any(x => !x.Cancellato && x.Inizio == d.Quando && Testo.Normalizza(x.Titolo) == Testo.Normalizza(cosa)))
            return Registra(cosa, d.Quando, d.Preavviso, d.Fine);
        var conCosa = c with { Data = d with { GiornoPassato = null }, Argomento = cosa };
        // (il "no" a "...immagino tu ti riferisca al 16 gennaio: ..., giusto?" dice che il mese immaginato non va: si richiede la data)
        inAttesa = si => si ? NuovoAppuntamento(conCosa, adesso(), confermato: true)
                      : d.GiornoPassato != null ? ChiediDataDiNuovo(conCosa, d) : ChiediCosa(conCosa, adesso(), ripeti: true);
        attesaProposta = inAttesa; attesaNuovo = inAttesa; propostaData = d; propostaCosa = cosa; propostaRipete = false;
        propostaConPreavviso = (quantoPrima, si) =>
        {
            var dp = d with { Preavviso = quantoPrima };
            return si ? NuovoAppuntamento(conCosa with { Data = dp with { GiornoPassato = null } }, adesso(), confermato: true) : Proponi(c, dp, cosa, adesso());
        };
        correggiAttesa = resto =>
        {
            // "no, di mattina", "di sera": la stessa ora nell'altra meta' della giornata (mai il nome della cosa)
            if (DataOra.SoloParte(resto) is string parte)
            {
                var altra = DataOra.ConParte(d.Quando, parte);
                return altra == d.Quando ? null : Proponi(c, new DataTrovata(altra, true, d.HaData, cosa, d.Preavviso) { Parte = parte, Fine = d.Fine + (altra - d.Quando) }, cosa, adesso());
            }
            // "sì, ma ogni lunedì", "tutte le settimane": si ripete (lo si ripropone cosi')
            if (RispostaCheRipete(c, d, cosa, resto) is Risposta siRipete) return siRipete;
            var t = DataOra.Trova(resto, adesso());
            var nuovo = Interprete.Pulisci(t?.Resto ?? resto);
            if (Regex.IsMatch(nuovo, @"^(si|sì|no|ok|okay|aspetta|scusa|anzi|e)?$")) nuovo = cosa;
            var dd = d;
            if (t != null && (t.HaData || t.HaOra))
            {
                dd = new DataTrovata(t.HaData ? t.Quando.Date + (d.HaOra && !t.HaOra ? d.Quando.TimeOfDay : OraChiarita(t, d)) : d.Quando.Date + OraChiarita(t, d),
                                     t.HaOra || d.HaOra, t.HaData || d.HaData, nuovo, t.Preavviso ?? d.Preavviso)
                     { OraIncerta = t.HaOra && t.OraIncerta && !StessaOra(t, d), NomeENumero = t.HaData ? t.NomeENumero : null };
                // (l'ora di fine: quella detta adesso, senno' quella di prima spostata quanto l'inizio, come per l'appuntamento gia' segnato)
                dd = dd with { Fine = t.Fine ?? d.Fine + (dd.Quando.TimeOfDay - d.Quando.TimeOfDay) };
            }
            else if (nuovo == cosa) return null;
            return Proponi(c, dd, nuovo, adesso());
        };
        var quando = d.HaOra ? Frasi.Quando(d.Quando, ora) : d.HaData ? Frasi.Giorno(DateOnly.FromDateTime(d.Quando), ora) : "";
        if (d.GiornoPassato is int gpp)
            return new($"{PremessaMeseDopo(gpp, d.Quando)}: {(quando + " " + Frasi.Hai(cosa)).Trim()}, giusto?", Scena.Ascolta);
        return new($"{Frasi.Maiuscola((quando + " " + Frasi.Hai(cosa)).Trim())}: giusto?", Scena.Ascolta);
    }
    Func<string, Risposta?>? correggiAttesa; Func<bool, Risposta>? attesaProposta;
    Func<bool, Risposta>? attesaNuovo;            // la proposta in sospeso e' un appuntamento NUOVO da segnare ("...: giusto?")
    DataTrovata? propostaData;                    // il giorno e l'ora della proposta in sospeso ("...: giusto?", "Sposto...?")
    string? propostaCosa;                         // la cosa dell'appuntamento NUOVO proposto ("...: giusto?")
    Func<TimeSpan, bool, Risposta>? propostaConPreavviso;   // lo stesso appuntamento proposto, col promemoria chiesto (segnato subito se ha detto si')
    static string DomandaOraDi(string cosa) => Frasi.DomandaOra(cosa);

    /// <summary>Le domande che vengono prima della conferma ("...: giusto?", "Sposto...?"): prima "Lunedì 21 o martedì 22?", poi
    /// "Di mattina o di sera?". Quando il giorno e l'ora sono sicuri si va avanti con quelli.</summary>
    Risposta GiornoEOraSicuri(DataTrovata d, DateTime ora, Func<DataTrovata, Risposta> poi, string rinuncia = "Va bene, lascio stare.") =>
        ChiediQualeGiorno(d, ora, scelta => GiornoEOraSicuri(scelta, adesso(), poi, rinuncia), rinuncia)
        ?? ChiediMattinaSera(d, ora, scelta => GiornoEOraSicuri(scelta, adesso(), poi, rinuncia), rinuncia)
        ?? poi(d with { OraIncerta = false, NomeENumero = null });

    /// <summary>"Lunedì 21 o martedì 22?" (decisione dell'utente): "lunedi' 22" quando il 22 e' martedi' non salta piu' da solo al
    /// primo lunedi' 22 che c'e' (mesi dopo). Si chiede quando si segna o si sposta un appuntamento; le domande ("cosa ho lunedi'
    /// 22?") restano com'erano. Risposte: il giorno ("lunedi'") o il numero ("il 21", "21") di uno dei due; il resto si richiede.
    /// null = non c'e' niente da chiedere (nome e numero vanno d'accordo).</summary>
    Risposta? ChiediQualeGiorno(DataTrovata d, DateTime ora, Func<DataTrovata, Risposta> poi, string rinuncia = "Va bene, lascio stare.")
    {
        if (DataOra.DueGiorni(d, ora) is not var (perNome, perNumero)) return null;
        static string Nome(DateOnly g) => Testo.It.DateTimeFormat.GetDayName(g.DayOfWeek);
        static string Mese(DateOnly g) => Testo.It.DateTimeFormat.GetMonthName(g.Month);
        // il mese si dice solo se serve: ognuno il suo se i due giorni sono in mesi diversi, uno solo se non e' questo mese (o se e' stato detto)
        bool stessoMese = (perNome.Year, perNome.Month) == (perNumero.Year, perNumero.Month);
        bool questoMese = stessoMese && (perNumero.Year, perNumero.Month) == (ora.Year, ora.Month) && d.NomeENumero?.Mese == null;
        var domanda = Frasi.Maiuscola(!stessoMese ? $"{Nome(perNome)} {perNome.Day} {Mese(perNome)} o {Nome(perNumero)} {perNumero.Day} {Mese(perNumero)}?"
                                      : $"{Nome(perNome)} {perNome.Day} o {Nome(perNumero)} {perNumero.Day}{(questoMese ? "" : " " + Mese(perNumero))}?");
        // il giorno scelto: l'ora gia' detta resta, e il dubbio non c'e' piu'
        DataTrovata Con(DateOnly g) => d with { Quando = g.ToDateTime(TimeOnly.MinValue) + d.Quando.TimeOfDay, HaData = true, NomeENumero = null };
        int tentativi = 0;
        Func<string, Risposta?>? quale = null;
        quale = risposta =>
        {
            var n = Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(risposta)), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
            var parole = n.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            // il nome o il numero di UNO dei due ("lunedi'", "il 21", "ventuno", "martedi' 22"); intorno solo parole di contorno
            static int? Numero(string w) => w is "un" or "una" ? null : w == "primo" ? 1 : Testo.Numero(w);
            bool Detto(DateOnly g) => parole.Any(w => w == Testo.Giorni[(int)g.DayOfWeek] || Numero(w) == g.Day);
            bool soloQuello = parole.All(w => Array.IndexOf(Testo.Giorni, w) >= 0 || Numero(w) != null || w == Testo.Normalizza(Mese(perNome)) || w == Testo.Normalizza(Mese(perNumero))
                || Regex.IsMatch(w, @"^(il|lo|la|l|di|del|per|e|si|ok|okay|no|allora|quello|quella|giorno|intendevo|intendo|volevo|dire|dicevo|meglio|facciamo|direi|grazie|certo|proprio|eh|ah|ma|anzi|scusa|ho|detto|era)$"));
            if (soloQuello && Detto(perNome) != Detto(perNumero)) return poi(Con(Detto(perNome) ? perNome : perNumero));
            // il resto come per le altre domande aperte ("A che ora...?"): si puo' rinunciare, la sua voce risentita non conta,
            // una richiesta nuova si fa, e una risposta che non si capisce fa ripetere la domanda (due volte)
            var c2 = Interprete.Capisci(risposta, adesso());
            if (c2.Tipo == Tipo.Rifiuto || n.Contains("lascia") || n.Contains("annulla") || n.Contains("niente")) return new(rinuncia);
            if (SuaVoce(risposta)) { attesaTesto = quale; vocePropria = true; return NonCapito(); }
            // ("si'", "ok", "va bene" non dicono quale dei due: si richiede, non e' una richiesta nuova)
            if (c2.Tipo is not (Tipo.NonCapito or Tipo.Conferma) && !SoloData(risposta, adesso()) || ++tentativi > 2) return null;
            attesaTesto = quale;
            return new($"Non ho capito. {domanda}", Scena.Confuso);
        };
        inAttesa = null; correggiAttesa = null;
        attesaTesto = quale;
        return new(domanda, Scena.Ascolta);
    }

    /// <summary>"Di mattina o di sera?" (decisione dell'utente): un'ora tra l'una e le sette detta senza mattina ne' sera non si
    /// segna piu' da soli al pomeriggio. Si chiede quando si mette l'ora NUOVA di un appuntamento (segnarlo, correggerlo,
    /// spostarlo), prima della conferma, e solo se tutte e due le ore devono ancora venire: per oggi, con la mattina gia' passata,
    /// resta il pomeriggio. Risposte: "mattina", "di mattina", "la mattina", "del mattino"; "sera", "di sera", "pomeriggio", "del
    /// pomeriggio"; "di notte" per le ore piccole (fino alle cinque); oppure l'ora per intero ("alle 17", "le cinque del pomeriggio").
    /// In d.Quando c'e' l'ora del pomeriggio. null = non c'e' niente da chiedere.</summary>
    Risposta? ChiediMattinaSera(DataTrovata d, DateTime ora, Func<DataTrovata, Risposta> poi, string rinuncia = "Va bene, lascio stare.")
    {
        if (!OraDaChiedere(d, ora)) return null;
        const string domanda = "Di mattina o di sera?";
        // la fine di "dalle 3 alle 5" segue l'inizio: di mattina finisce alle 5, non alle 17
        TimeSpan? FineCon(TimeSpan inizio) =>
            d.Fine is TimeSpan f && f >= TimeSpan.FromHours(12) && inizio == d.Quando.TimeOfDay - TimeSpan.FromHours(12) ? f - TimeSpan.FromHours(12) : d.Fine;
        int tentativi = 0;
        Func<string, Risposta?>? parte = null;
        parte = risposta =>
        {
            var detta = Interprete.SenzaCorrezione(Interprete.SenzaAttivazione(risposta));
            // "si' di sera", "si' ma alle otto di sera": le parole davanti non cambiano la risposta (un "si'" da solo resta un si')
            detta = Regex.Replace(detta, @"^\s*(?:(?:s[iì]|ok|okay|eh|ah|beh|allora|direi|certo|ma)\b[\s,]*)+(?=\w)", "", RegexOptions.IgnoreCase);
            var n = Regex.Replace(Regex.Replace(Testo.Normalizza(detta), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
            // "di sera grazie", "di mattina presto", "di sera di sera": neanche quelle in fondo, o la risposta detta due volte
            var solo = n;
            solo = Regex.Replace(solo, @"(?:\s+(?:presto|tardi|grazie|per favore|per piacere|certo|ovviamente|naturalmente|ghiotto))+$", "");
            solo = Regex.Replace(solo, @"^(.+?)(?:\s+\1)+$", "$1");
            var t = DataOra.Trova(detta, adesso());
            string? meta = DataOra.SoloParte(solo);
            DateTime giorno = d.Quando.Date;
            // "stasera", "domani mattina": la parte del giorno detta insieme al giorno (il giorno gia' detto nella frase resta quello:
            // "domani alle 4" -> "stasera" vuol dire di sera, non oggi)
            if (meta == null && t is { HaOra: false, Parte: string conGiorno } && Interprete.Pulisci(t.Resto ?? "").Length == 0) { meta = conGiorno; if (t.HaData && !d.HaData) giorno = t.Quando.Date; }
            // ("di notte" si dice delle ore piccole, l'una... le cinque: sono di mattina; "le sei di notte" non e' una risposta)
            if (meta is "am" or "pm" || meta == "notte" && d.Quando.Hour - 12 <= 5)
            {
                var oraScelta = d.Quando.TimeOfDay - (meta == "pm" ? TimeSpan.Zero : TimeSpan.FromHours(12));
                return poi(d with { Quando = giorno + oraScelta, HaData = d.HaData || giorno != d.Quando.Date, OraIncerta = false, Fine = FineCon(oraScelta) });
            }
            // l'ora detta per intero: "alle 17", "le cinque del pomeriggio", "alle 5 di mattina", "17" (un'altra ora ancora incerta si richiede)
            if (meta == null && (SoloData(detta, adesso()) && t is { HaOra: true } || Regex.IsMatch(n, @"^(?:ore )?(?:\d{1,2}(?: \d{2})?|[a-z]+)(?: e (?:mezza|un quarto|tre quarti|[a-z0-9]+))?$"))
                && OraDaRisposta(detta, adesso()) is var (oraDetta, _, ancoraIncerta))
            {
                if (t is { HaOra: true, HaData: true }) giorno = t.Quando.Date;
                var intera = d with { Quando = giorno + oraDetta, HaData = d.HaData || giorno != d.Quando.Date, OraIncerta = ancoraIncerta, Fine = FineCon(oraDetta) };
                return ChiediMattinaSera(intera, adesso(), poi, rinuncia) ?? poi(intera with { OraIncerta = false });
            }
            // il resto come per le altre domande aperte ("A che ora...?"): si puo' rinunciare, la sua voce risentita non conta,
            // una richiesta nuova si fa, e una risposta che non si capisce fa ripetere la domanda (due volte)
            var c2 = Interprete.Capisci(risposta, adesso());
            if (c2.Tipo == Tipo.Rifiuto || n.Contains("lascia") || n.Contains("annulla") || n.Contains("niente")) return new(rinuncia);
            if (SuaVoce(risposta)) { attesaTesto = parte; vocePropria = true; return NonCapito(); }
            // ("si'", "ok", "va bene" non dicono quale delle due: si richiede, non e' una richiesta nuova)
            if (c2.Tipo is not (Tipo.NonCapito or Tipo.Conferma) && !SoloData(risposta, adesso()) || ++tentativi > 2) return null;
            attesaTesto = parte;
            return new($"Non ho capito. {domanda}", Scena.Confuso);
        };
        inAttesa = null; correggiAttesa = null;
        attesaTesto = parte;
        return new(domanda, Scena.Ascolta);
    }

    /// <summary>C'e' da chiedere "Di mattina o di sera?": l'ora e' incerta e tutte e due le ore devono ancora venire (in d.Quando
    /// c'e' quella del pomeriggio; per oggi, con la mattina gia' passata, resta quella senza chiedere).</summary>
    static bool OraDaChiedere(DataTrovata d, DateTime ora) => d.HaOra && d.OraIncerta && d.Quando.AddHours(-12) > ora;

    /// <summary>L'ora detta e' quella gia' proposta: proprio quella, oppure detta senza mattina ne' sera ("alle 5") quando la
    /// proposta e' quella stessa ora gia' chiarita (le 5 di mattina, o le 17).</summary>
    static bool StessaOra(DataTrovata detta, DateTime proposta) =>
        detta.HaOra && (detta.Quando.TimeOfDay == proposta.TimeOfDay || detta.OraIncerta && detta.Quando.TimeOfDay == proposta.TimeOfDay + TimeSpan.FromHours(12));
    static bool StessaOra(DataTrovata detta, DataTrovata prima) => prima.HaOra && !prima.OraIncerta && StessaOra(detta, prima.Quando);
    /// <summary>L'ora di una correzione ("no, venerdi' alle 5"): quella detta; ma se e' incerta ed e' la stessa gia' chiarita
    /// prima (le 5 di mattina), resta quella e non si richiede "Di mattina o di sera?".</summary>
    static TimeSpan OraChiarita(DataTrovata detta, DateTime prima) => detta.OraIncerta && StessaOra(detta, prima) ? prima.TimeOfDay : detta.Quando.TimeOfDay;
    static TimeSpan OraChiarita(DataTrovata detta, DataTrovata prima) => detta.OraIncerta && StessaOra(detta, prima) ? prima.Quando.TimeOfDay : detta.Quando.TimeOfDay;

    /// <summary>"cosa ti ho detto ieri?": le cose segnate quel giorno (o le ultime tre).</summary>
    Risposta CosaTiHoDetto(Comando c, DateTime ora)
    {
        var note = arch.Note().OrderByDescending(n => n.Data).ToList();
        if (c.Data is { HaData: true } d) note = note.Where(n => n.Data.Date == d.Quando.Date).ToList();
        var testi = note.Take(3).Select(n => Frasi.SenzaPuntoPub(n.Testo)).ToList();
        if (testi.Count == 0)
            return ConAltro(new(c.Data is { HaData: true } d2 ? $"{Frasi.Maiuscola(Frasi.Giorno(DateOnly.FromDateTime(d2.Quando), ora))} non mi hai detto niente da ricordare." : "Non mi hai detto niente da ricordare."));
        var quando = c.Data is { HaData: true } d3 ? Frasi.Maiuscola(Frasi.Giorno(DateOnly.FromDateTime(d3.Quando), ora)) + " mi" : "Mi";
        return ConAltro(new($"{quando} hai detto: {string.Join("; ", testi)}."));
    }

    /// <summary>Il prossimo appuntamento con questo nome (quel giorno, se il giorno c'e').</summary>
    Appuntamento? GiaInCalendario(string titolo, DataTrovata? d, DateTime ora)
    {
        var lista = d?.HaData == true ? arch.Tra(d.Quando.Date, d.Quando.Date.AddDays(1)) : arch.Tra(ora.AddHours(-1), ora.AddYears(1));
        var cosa = Regex.Replace(Testo.Normalizza(titolo), @"\b(devo|andare|vado|ho|c e|ci e|il|lo|la|l|dal|dalla|dallo|dall|al|alla|da|di|per|a|un|una)\b", " ").Trim();
        if (cosa.Length < 3) return null;
        // (solo se qualche parola combacia: "prendere la pastiglia" somiglia a "farmacia", ma non e' quello)
        return Memoria.Cerca(cosa, lista.Select(a => new Ricordo(a.Titolo, a.Inizio, "app", 0, a)), 0.5)
                      .Select(r => (Appuntamento)r.Origine!).Where(a => Compatibile(cosa, a.Titolo)).OrderBy(a => a.Inizio).FirstOrDefault();
    }

    /// <summary>"ricordami di chiamare Luigi", "devo pagare la bolletta": la frase dice una cosa DA FARE (di/devo + verbo). Un impegno
    /// gia' segnato e' quello solo se e' la stessa azione ("chiamare Luigi"): "pranzo con Luigi" e' un'altra cosa, e questo e' un
    /// promemoria nuovo. I verbi dell'andarci ("devo andare dal dentista", "devo passare in farmacia") non sono un'azione a parte.</summary>
    static bool StessaAzione(string frase, string titoloEsistente)
    {
        var n = Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"[^a-z0-9 ]+", " ");
        var m = Regex.Match(n, @"\b(?:di|devo|dovrei|dovro|bisogna|da)\s+(\w{2,}(?:are|ere|ire|arsi|ersi|irsi))\b");
        if (!m.Success) return true;
        var verbo = m.Groups[1].Value;
        if (Regex.IsMatch(verbo, @"^(andare|andarci|passare|tornare|venire|recarmi|presentarmi|essere|avere|stare|fare|ricordare|ricordarmi)$")) return true;
        var radice = verbo[..^(verbo.EndsWith("si") ? 4 : 3)];
        return Testo.Normalizza(titoloEsistente).Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(w => w.StartsWith(radice));
    }

    /// <summary>La frase e' proprio il nome di un appuntamento che deve ancora venire ("visita al dentista", "visita dentista"):
    /// tutte le sue parole (tolti articoli e preposizioni) sono parole di quel titolo. Il piu' vicino, o null.</summary>
    Appuntamento? TitoloDetto(string frase, DateTime ora)
    {
        static List<string> Parole(string x) => Testo.Normalizza(x).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => !Regex.IsMatch(w, @"^(il|lo|la|l|i|gli|le|un|una|uno|di|del|della|dello|dell|dei|delle|da|dal|dalla|dallo|dall|dalle|a|al|alla|allo|all|alle|in|con|col|per|mio|mia)$")).ToList();
        var dette = Parole(frase);
        if (dette.Count == 0 || !dette.Any(w => w.Length >= 4)) return null;
        return arch.Tra(ora.AddHours(-1), ora.AddYears(1)).Where(a => !a.Cancellato).OrderBy(a => a.Inizio)
                   .FirstOrDefault(a => Parole(a.Titolo) is var sue && dette.All(sue.Contains));
    }

    /// <summary>La frase da aggiungere quando si segna una volta sola una cosa che si ripete in un modo non previsto
    /// (<see cref="FraseNonSiRipete"/>); null = niente da aggiungere.</summary>
    string? fraseRipete;

    /// <summary>"domani alle 10 il dentista e alle 16 la farmacia": due appuntamenti nella stessa frase.</summary>
    Risposta? DueInsieme(Comando c, DateTime ora) =>
        DueDaSoli(c, ora) is var (a, b, giornoSuo) ? ProponiDue(a.Argomento!, a.Data!, b.Argomento!, b.Data!, giornoSuo, ora) : null;

    /// <summary>I due appuntamenti (da soli) detti nella stessa frase: il secondo senza un giorno suo e' nel giorno del primo.
    /// Null se la frase non ne ha due. (Lo usa anche la riga "Segna nel calendario" mentre si scrive.)</summary>
    static (Comando Primo, Comando Secondo, bool GiornoSuo)? DueDaSoli(Comando c, DateTime ora)
    {
        var testo = Interprete.SenzaAttivazione(c.Testo);
        foreach (Match m in Regex.Matches(testo, @"\s*(?:,\s*)?\b(?:e poi|e dopo|e|poi|dopo)\s+", RegexOptions.IgnoreCase))
        {
            var sx = testo[..m.Index]; var dx = testo[(m.Index + m.Length)..];
            var a = Interprete.Capisci(sx, ora); var b = Interprete.Capisci(dx, ora);
            // "domani alle 10 e alle 16 ho il dentista", "domani ho il dentista alle 10 e alle 16": due ore per la stessa cosa.
            // Da una parte c'e' solo il quando: la cosa e' quella detta dall'altra (prima il secondo orario finiva nel titolo)
            if (Regex.IsMatch(Testo.Normalizza(dx), @"^(alle|all|a|verso le|per le|ore) ") && DataOra.Trova(sx, ora) is { HaOra: true } soloSx && DataOra.Trova(dx, ora) is { HaOra: true } soloDx)
            {
                var cosaSx = Interprete.Pulisci(soloSx.Resto ?? ""); var cosaDx = Interprete.Pulisci(soloDx.Resto ?? "");
                if (cosaSx.Length == 0 && cosaDx.Length > 0 && b.Tipo == Tipo.NuovoAppuntamento)
                    a = new Comando(Tipo.NuovoAppuntamento, sx, soloSx, Argomento: b.Argomento);
                else if (cosaDx.Length == 0 && cosaSx.Length > 0 && a.Tipo == Tipo.NuovoAppuntamento)
                    b = new Comando(Tipo.NuovoAppuntamento, dx, soloDx, Argomento: a.Argomento);
            }
            if (a is not { Tipo: Tipo.NuovoAppuntamento, Data.HaOra: true } || b is not { Tipo: Tipo.NuovoAppuntamento, Data.HaOra: true }) continue;
            if (string.IsNullOrWhiteSpace(a.Argomento) || string.IsNullOrWhiteSpace(b.Argomento)) continue;
            var qa = a.Data!.Quando;
            bool giornoSuo = b.Data!.HaData && Regex.IsMatch(Testo.Normalizza(dx), @"\b(oggi|domani|dopodomani|lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica|\d{1,2} \w+|il \d{1,2})\b");
            var qb = giornoSuo ? b.Data.Quando : qa.Date.Add(b.Data.Quando.TimeOfDay);
            if (qa < ora.AddMinutes(-1) || qb < ora.AddMinutes(-1)) continue;
            return (a, giornoSuo ? b : b with { Data = b.Data with { Quando = qb, NomeENumero = null } }, giornoSuo);
        }
        return null;
    }

    /// <summary>Due appuntamenti detti insieme: come per uno solo, prima di segnarli si ripetono e si chiede "giusto?" (deciso
    /// dall'utente), con UNA conferma sola per tutti e due: "Domani alle 10 devi andare dal dentista, e alle 16 devi andare in
    /// farmacia: giusto?". Si' li segna; "no" (o una correzione: di quale dei due?) li fa ridire. Prima, come per uno solo, il
    /// giorno e l'ora devono essere sicuri: il secondo senza un giorno suo segue il giorno del primo, e la mattina o la sera detta
    /// una volta vale per tutte e due le ore incerte.</summary>
    Risposta ProponiDue(string primo, DataTrovata da, string secondo, DataTrovata db, bool giornoSuo, DateTime ora)
    {
        if (da.OraIncerta || da.NomeENumero != null)
            return GiornoEOraSicuri(da, ora, scelta =>
            {
                var dopo = giornoSuo ? db : db with { Quando = scelta.Quando.Date + db.Quando.TimeOfDay };
                if (da.OraIncerta && db.OraIncerta)
                    dopo = dopo with { Quando = scelta.Quando.Hour < 12 && dopo.Quando.AddHours(-12) > adesso() ? dopo.Quando.AddHours(-12) : dopo.Quando, OraIncerta = false };
                return ProponiDue(primo, scelta, secondo, dopo, giornoSuo, adesso());
            });
        if (db.OraIncerta || db.NomeENumero != null)
            return GiornoEOraSicuri(db, ora, scelta => ProponiDue(primo, da, secondo, scelta, giornoSuo, adesso()));
        var qa = da.Quando; var qb = db.Quando;
        var tutti = $"{Frasi.Quando(qa, ora)} {Frasi.Hai(primo)}, e " + (qa.Date == qb.Date ? $"{Frasi.Ora(qb)} {Frasi.Hai(secondo)}" : $"{Frasi.Quando(qb, ora)} {Frasi.Hai(secondo)}");
        inAttesa = si =>
        {
            if (!si) return Ridimmelo();
            var x = arch.Salva(new Appuntamento { Titolo = primo, Inizio = qa, PreavvisoMin = imp.PreavvisoMin });
            var y = arch.Salva(new Appuntamento { Titolo = secondo, Inizio = qb, PreavvisoMin = imp.PreavvisoMin });
            ultimoCreato = y; ultimoCreatoAlle = adesso();
            CalendarioCambiato?.Invoke();
            return ConAltro(new($"Ok, ne segno due: {tutti}. Te li ricordo {Testo.DurataParlata(TimeSpan.FromMinutes(imp.PreavvisoMin))} prima!",
                                Calendario: DateOnly.FromDateTime(qa), Evidenzia: x.Id, CalendarioModificato: true));
        };
        // "no lascia stare" rinuncia come per uno solo; una correzione ("no, alle 11", "venerdi'") non dice di quale dei due: si fa ridire
        attesaProposta = inAttesa; attesaNuovo = inAttesa; propostaData = null; propostaCosa = null; propostaConPreavviso = null;
        correggiAttesa = _ => { inAttesa = null; correggiAttesa = null; return Ridimmelo(); };
        return new($"{Frasi.Maiuscola(tutti)}: giusto?", Scena.Ascolta, Calendario: DateOnly.FromDateTime(qa));
    }

    /// <summary>"Ok, allora forse ho capito male. Me lo ridici?", dopo il no a piu' appuntamenti detti insieme. E' una domanda
    /// sua e resta aperta: quello che il papa' ridice, anche senza il nome, e' una richiesta nuova capita da capo (e la frase
    /// ripetuta, che somiglia per forza alla conferma detta prima del no, non e' la voce di Ghiotto: vedi AspettaCheRipeta).
    /// Quello che non e' un appuntamento si tratta come ogni altra frase.</summary>
    Risposta Ridimmelo()
    {
        Func<string, Risposta?>? ridetto = null;
        ridetto = risposta =>
        {
            if (SuaVoce(risposta)) { attesaTesto = ridetto; attesaRipetimelo = ridetto; vocePropria = true; return NonCapito(); }
            var detta = Interprete.SenzaAttivazione(risposta);
            if (Regex.IsMatch(Testo.Normalizza(detta), @"^(niente|nulla|lascia stare|lascia perdere|annulla|basta|non importa|no niente)\b")) return ConAltro(new("Va bene, lascio stare."));
            detta = Regex.Replace(detta, @"^\s*(?:(?:no|nono|anzi|cioe|cioè|ho detto|volevo dire)\W+)+(?=\w)", "", RegexOptions.IgnoreCase);
            return Interprete.Capisci(detta, adesso()) is { Tipo: Tipo.NuovoAppuntamento } daCapo && Interprete.Pulisci(daCapo.Argomento ?? "").Length > 0
                ? NuovoAppuntamento(daCapo, adesso()) : null;
        };
        attesaTesto = ridetto; attesaRipetimelo = ridetto;
        return new("Ok, allora forse ho capito male. Me lo ridici?", Scena.Ascolta);
    }

    string? titoloGiaChiesto;   // "Intendevi forse...?" gia' chiesto per questo titolo: non si richiede
    Func<bool, Risposta>? attesaIntendevi;        // la domanda aperta e' "Intendevi forse «dentista»?"
    string[] intendeviGiusta = Array.Empty<string>(), intendeviSbagliata = Array.Empty<string>();
    /// <summary>Alla domanda "Intendevi forse «dentista»?" si risponde anche ripetendo la parola: quella proposta ("dentista",
    /// "si' dentista", "intendevo dentista") vale si'; quella scritta prima ("dentsta", "no, dentsta") vale no.</summary>
    bool? RipeteLaParola(string frase)
    {
        var n = Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
        n = Regex.Replace(n, @"^(?:(?:si|ok|okay|esatto|certo|giusto|no|ma|e|anzi|proprio|intendevo|volevo dire|volevo scrivere|dicevo|ho scritto|ho detto|il|lo|la|l|un|una|dal|dalla|dallo|dall)\s+)+", "");
        string Liscia(string x) => Regex.Replace(Regex.Replace(Testo.Normalizza(x), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
        if (n.Length == 0) return null;
        if (intendeviGiusta.Any(g => Liscia(g) == n)) return true;
        if (intendeviSbagliata.Any(g => Liscia(g) == n)) return false;
        return null;
    }
    /// <summary>Un appuntamento nuovo. Deciso dall'utente: prima di segnarlo lo si ripete SEMPRE con "...: giusto?" (Proponi), anche
    /// quando la frase dice gia' tutto; si segna solo dopo il si' (confermato = e' la risposta a quel "giusto?").</summary>
    Risposta NuovoAppuntamento(Comando c, DateTime ora, bool confermato = false)
    {
        // un impegno che si ripete ("ogni lunedì alle 9 ho la ginnastica"): ha il suo giro, con le stesse domande
        if (c.Ripete is { Regola: not null })
        {
            // due nella stessa frase ("ogni giorno alle 8 e alle 20 devo prendere la pastiglia"): si dicono e si segnano tutti e due
            // (se le ore sono piu' d'una e non si capiscono tutti non se ne segna uno col nome storpiato e un'ora persa: si fa ridire)
            if (!confermato && PiuCheSiRipetono(c, ora) is { } piu) return piu.Count > 0 ? ProponiPiuConRipetizione(piu, ora) : NonCapito();
            return NuovaSerie(c, ora);
        }
        if (!confermato && DueInsieme(c, ora) is Risposta due) return due;
        var d = c.Data!; var titolo = c.Argomento!;
        // si ripete in un modo che non si sa segnare ("ogni due giorni", "il primo lunedì del mese"): si segna una volta, e lo si dice
        fraseRipete = c.Ripete is { Chiesta: false } ? FraseNonSiRipete : fraseRipete;
        // "il 30 febbraio", "il 32": quel giorno non c'e'. Non se ne segna un altro al suo posto: si chiede
        if (d.Inesistente is string nonCe) return ChiediGiornoVero(c, d, nonCe);
        if (titolo.Trim().Length == 0) return ChiediCosa(c, ora);
        // scritto con un errore nel nome della cosa ("dentsta"): la parola non esiste e somiglia a una vera -> "Intendevi forse dentista?"
        if (Scritto && titolo != titoloGiaChiesto && Parole.SuggerisciInFrase(titolo) is var (sbagliata, giusta))
        {
            var corretto = Regex.Replace(titolo, $@"\b{Regex.Escape(sbagliata)}\b", giusta);
            inAttesa = si =>
            {
                titoloGiaChiesto = si ? corretto : titolo;
                return NuovoAppuntamento(c with { Argomento = titoloGiaChiesto }, ora, confermato);
            };
            attesaIntendevi = inAttesa; intendeviGiusta = new[] { giusta, corretto }; intendeviSbagliata = new[] { sbagliata, titolo };
            return new($"Intendevi forse \"{giusta}\"?", Scena.Ascolta);
        }
        // "a marzo ho il notaio", "il mese prossimo ho il dentista": c'e' il mese ma non il giorno. Il mese non e' il nome
        // della cosa: si chiede "Che giorno di marzo?" e il giorno detto dopo e' di quel mese
        if (!d.HaData && DataOra.MeseSenzaGiorno(Interprete.SenzaAttivazione(c.Testo), ora) is var (mese, _))
        {
            var senzaMese = DataOra.MeseSenzaGiorno(titolo, ora) is var (_, restoTitolo) ? Interprete.Pulisci(restoTitolo) : titolo;
            if (senzaMese.Length == 0) return ChiediCosa(c, ora);
            return ChiediGiornoDelMese(c with { Argomento = senzaMese }, d, mese);
        }
        // "il 16" quando il 16 di questo mese e' gia' passato: si propone il mese dopo e si chiede conferma
        // ("ogni 5 del mese", "il 5 di ogni mese": si ripete, e' ovvio che si parla del prossimo)
        if (d.GiornoPassato is int gp)
        {
            if (Regex.IsMatch(Testo.Normalizza(c.Testo), @"\bogni\b")) d = d with { GiornoPassato = null };
            // manca ancora l'ora: prima si conferma il mese, poi si chiede l'ora. Con la frase completa la domanda e' una sola:
            // il mese dopo si dice insieme al "giusto?" che ripete tutto (Proponi), non due conferme di fila
            else if (!d.HaOra && !SenzaOra.IsMatch(Testo.Normalizza(titolo))) return ChiediMeseDopo(c, d, gp, ora);
        }
        // "mostrami gli appuntamenti della settimana": il classificatore a volte lo prende per un appuntamento nuovo
        // ("settimana"): appuntamenti/impegni al plurale, senza ora e senza parole per crearne uno, e' una domanda
        if (!d.HaOra && Regex.IsMatch(Testo.Normalizza(c.Testo), @"\b(appuntamenti|impegni)\b")
            && !Regex.IsMatch(Testo.Normalizza(c.Testo), @"\b(fiss\w*|segn\w*|ricord\w*|aggiung\w*|metti|scriv\w*|annota|prenot\w*)\b"))
            return Impegni(c with { Tipo = Tipo.ImpegniDelGiorno, Argomento = null }, ora);
        // "ho il dentista domani?", "devo andare dal dentista?": senza ora e gia' in calendario (quel giorno, o il prossimo se il
        // giorno non c'e') e' una domanda (o un doppione): si risponde con quello che c'e'
        if (!d.HaOra && !Regex.IsMatch(Testo.Normalizza(c.Testo), @"\b(fiss\w*|segn\w*|aggiung\w*|metti|mettimi|scriv\w*|annota|prenot\w*|crea|nuovo|nuova|un altro|un altra)\b")
            && GiaInCalendario(titolo, d, ora) is Appuntamento gia && StessaAzione(c.Testo, gia.Titolo))
            return ConAltro(new($"{Frasi.Maiuscola(Frasi.Quando(gia.Inizio, ora))} {Frasi.Hai(gia.Titolo)}.",
                                Calendario: DateOnly.FromDateTime(gia.Inizio), Evidenzia: gia.Id));
        if (!d.HaData && !d.HaOra)
        {
            Func<string, Risposta?>? quando = null;
            // "la settimana prossima ho il dentista" -> "mercoledi'": la settimana detta nella prima frase vale per il giorno detto dopo
            string settimana = SettimanaDetta.IsMatch(Testo.Normalizza(Interprete.SenzaAttivazione(c.Testo))) ? "la settimana prossima " : "";
            quando = risposta =>
            {
                // "ogni lunedì alle 9", "tutti i giorni": la risposta dice che si ripete
                if (RispostaCheRipete(c, d, titolo, risposta) is Risposta siRipete) return siRipete;
                var detta = Interprete.SenzaCorrezione(Interprete.SenzaAttivazione(risposta));
                // "la settimana prossima": manca ancora il giorno, lo si chiede
                if (SettimanaProssima.IsMatch(Testo.Normalizza(detta)))
                {
                    settimana = "la settimana prossima ";
                    attesaTesto = attesaQuando = quando;
                    return new("Che giorno della settimana prossima?", Scena.Ascolta);
                }
                // "agosto", "ad agosto": il mese senza il giorno. Si chiede il giorno di quel mese (non sono "gli impegni di agosto")
                if (MeseEBasta(detta, ora) is DateOnly meseDetto) return ChiediGiornoDelMese(c with { Argomento = titolo }, d, meseDetto);
                var t = DataOra.Trova(settimana + detta, ora) ?? DataOra.Trova(detta, ora);
                if (t == null || !(t.HaData || t.HaOra)) return null;
                return NuovoAppuntamento(c with { Data = t }, ora);
            };
            attesaTesto = attesaQuando = quando;
            return new($"Quando {Frasi.Hai(titolo)}?", Scena.Ascolta);
        }
        // "Egnò domani" (= "impegni domani" capito male): una parola strana e un giorno, senza "segna/ricordami/fissa":
        // creare un appuntamento "egno" sarebbe peggio che chiedere
        // (solo a voce: una parola SCRITTA non e' capita male, "domenica messa" e' la messa di domenica e si chiede l'ora)
        if (!Scritto && !d.HaOra && d.HaData && Regex.IsMatch(Testo.Normalizza(titolo), @"^[a-z]{2,7}$")
            && Testo.Normalizza(Interprete.SenzaAttivazione(c.Testo)).Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 3
            && !Regex.IsMatch(Testo.Normalizza(c.Testo), @"\b(fiss\w*|segn\w*|ricord\w*|aggiung\w*|metti|scriv\w*|annota|devo|dovro|ho|c e|appuntament\w*|prenot\w*|visita|dentista|dottor\w*|medico)\b"))
        {
            var quel = c with { Tipo = Tipo.ImpegniDelGiorno, Argomento = null };
            inAttesa = si => si ? Impegni(quel, ora) : new("Ok, allora forse ho capito male. Me lo ridici?", Scena.Ascolta);
            return new($"Non sono sicuro di aver capito (ho sentito \"{titolo}\"). Vuoi sapere gli impegni di {Frasi.Giorno(DateOnly.FromDateTime(d.Quando), ora)}?", Scena.Ascolta);
        }
        // "fra tre giorni scade il bollo", "il 10 scade l'assicurazione", "sabato il compleanno di Anna": non c'e' un'ora,
        // si segna la mattina alle 9 (chiedere "a che ora scade il bollo?" non ha senso)
        if (!d.HaOra && SenzaOra.IsMatch(Testo.Normalizza(titolo)))
        {
            var alle9 = d.Quando.Date.AddHours(9);
            if (alle9 <= ora) alle9 = ora.AddMinutes(5);
            return Proponi(c, d with { Quando = alle9, HaOra = true, OraIncerta = false }, titolo, ora);
        }
        if (!d.HaOra)
        {   // data senza ora: la chiedo
            // ("lunedi' 22" e il 22 e' martedi': il giorno si chiede dopo l'ora; intanto il calendario mostra quel 22, non un lunedi' 22 mesi dopo)
            var mostra = DataOra.DueGiorni(d, ora)?.perNumero ?? DateOnly.FromDateTime(d.Quando);
            int tentativi = 0;
            Func<string, Risposta?>? chiedi = null;
            chiedi = risposta =>
            {
                // "alle 9, tutti i lunedì": la risposta dice che si ripete
                if (RispostaCheRipete(c, d, titolo, risposta) is Risposta siRipete) return siRipete;
                // "no dopodomani", "anzi venerdi'", "giovedi' prossimo": cambia il giorno (e l'ora si richiede, se non c'e')
                var senzaNome = Interprete.SenzaAttivazione(risposta).Trim();
                var detta = Interprete.SenzaCorrezione(senzaNome);
                // (non un saluto: "ci vediamo domani" non e' "domani")
                if (DataOra.Trova(detta, ora) is { HaData: true } tg && Interprete.Pulisci(tg.Resto ?? "").Length == 0
                    && (!tg.HaOra || detta.Length != senzaNome.Length) && !SoloUnSaluto(risposta, ora))
                    return NuovoAppuntamento(c with { Data = tg with { Preavviso = tg.Preavviso ?? d.Preavviso } }, ora);
                // "un momento", "aspetta un attimo" (va a guardare sul foglio): la domanda resta aperta
                if (Aspetta.IsMatch(Regex.Replace(Testo.Normalizza(Interprete.SoloSenzaNome(risposta)), @"[^a-z0-9 ]+", " ").Trim()))
                {
                    attesaTesto = chiedi;
                    return new("Va bene, ti aspetto.", Scena.Ascolta, Calendario: mostra);
                }
                var t = OraDaRisposta(ConParte(risposta, d.Parte, ora), ora);
                if (t != null)
                {
                    var q = d.Quando.Date.Add(t.Value.ora);
                    if (d.Parte == "notte" && q <= ora && t.Value.ora.Hours < 8) q = q.AddDays(1);      // "stanotte" -> "alle 2": la notte che viene
                    // un'ora di oggi gia' passata non si segna: si richiede
                    if (q <= ora)
                    {
                        attesaTesto = chiedi;
                        return new($"Quell'ora oggi è già passata. {Frasi.DomandaOra(titolo)}", Scena.Ascolta, Calendario: mostra);
                    }
                    return Proponi(c, d with { Quando = q, HaOra = true, Preavviso = t.Value.preavviso ?? d.Preavviso, OraIncerta = t.Value.incerta }, titolo, adesso());
                }
                var c2 = Interprete.Capisci(risposta, ora);
                if (c2.Tipo == Tipo.Rifiuto || Testo.Normalizza(risposta) is var n && (n.Contains("lascia") || n.Contains("annulla") || n.Contains("niente")))
                    return new("Va bene, lascio stare.");
                // la sua domanda risentita dal microfono (anche storpiata, anche qualche secondo dopo) non e' un tentativo di risposta
                if (SuaVoce(risposta)) { attesaTesto = chiedi; vocePropria = true; return NonCapito(); }
                if (c2.Tipo != Tipo.NonCapito || ++tentativi > 2) return null;      // ha detto altro: lo tratto come nuova richiesta
                attesaTesto = chiedi;
                return new($"Non ho capito l'ora. {Frasi.DomandaOra(titolo)} Per esempio: alle dieci.", Scena.Confuso,
                           Calendario: mostra);
            };
            attesaTesto = chiedi;
            return new(Frasi.DomandaOra(titolo), Scena.Ascolta, Calendario: mostra);
        }
        if (d.Quando < ora.AddMinutes(-1)) return new("Mi sembra una data già passata. Me la ripeti?", Scena.Confuso);
        return confermato ? Registra(titolo, d.Quando, d.Preavviso, d.Fine, c.Testo) : Proponi(c, d, titolo, ora);
    }

    static readonly Regex SettimanaDetta = new(@"\b(settimana prossima|prossima settimana|settimana che viene)\b");
    /// <summary>Le cose che non hanno un'ora ("scade il bollo", "il compleanno di Anna"): si segnano la mattina alle 9 senza chiederla.</summary>
    static readonly Regex SenzaOra = new(@"^(scade|scadono|scadenza|la scadenza|il compleanno|compleanno|onomastico|l onomastico|anniversario|l anniversario)\b");

    /// <summary>"agosto", "ad agosto", "agosto 2027" e nient'altro: quel mese (il prossimo che viene, o quello dell'anno detto).
    /// null se nella risposta c'e' altro.</summary>
    static DateOnly? MeseEBasta(string detta, DateTime ora)
    {
        var m = Regex.Match(Testo.Normalizza(detta).Trim(' ', '.', '?', '!', ','), @"^(?:(?:a|ad|di|in|per|entro|verso|nel mese di|nel) )?(" + string.Join("|", NomiMesi) + @")(?: (?:del )?(20\d\d))?$");
        if (!m.Success) return null;
        int mese = Array.IndexOf(NomiMesi, m.Groups[1].Value) + 1;
        return new DateOnly(m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : mese < ora.Month ? ora.Year + 1 : ora.Year, mese, 1);
    }

    /// <summary>"Che giorno di marzo?": la cosa (e l'ora, se c'e') gia' dette restano; "il 5", "5", "il 5 alle 10" sono di quel mese.</summary>
    Risposta ChiediGiornoDelMese(Comando c, DataTrovata d, DateOnly mese)
    {
        var nomeMese = NomiMesi[mese.Month - 1];
        Func<string, Risposta?>? giorno = null;
        giorno = risposta =>
        {
            var detta = Interprete.SenzaCorrezione(Interprete.SenzaAttivazione(risposta));
            var n = Testo.Normalizza(detta);
            if (Regex.IsMatch(n, @"^(niente|nulla|lascia stare|lascia perdere|annulla|basta|non importa|no niente|no)\b\W*$")) return ConAltro(new("Va bene, lascio stare."));
            if (Regex.IsMatch(n, @"^(ma |eh )?(non lo so|non so|boh|non mi ricordo|non me lo ricordo|non ricordo|non lo ricordo|mah|non lo so ancora|ancora non lo so|non ancora)\b"))
                return ConAltro(new("Va bene: quando lo sai, dimmelo e lo segno."));
            // un numero senza mese ("il 5", "5 alle 10", "il primo") e' il giorno di quel mese
            var mg = Regex.Match(n, @"^(?:(?:il|l|al|per il|il giorno|giorno) )?(primo|\d{1,2}|[a-z]+)\b(?! (?:" + string.Join("|", NomiMesi) + @")\b)(.*)$");
            if (mg.Success && (mg.Groups[1].Value == "primo" ? 1 : Testo.Numero(mg.Groups[1].Value)) is int g && g >= 1 && g <= 31)
                detta = $"il {g} {nomeMese} {mese.Year}{mg.Groups[2].Value}";
            var t = DataOra.Trova(detta, adesso());
            if (t == null || !t.HaData && t.Inesistente == null) return null;
            var nd = new DataTrovata(t.Quando.Date + (!t.HaOra && d.HaOra ? d.Quando.TimeOfDay : t.Quando.TimeOfDay), t.HaOra || d.HaOra, t.HaData, c.Argomento ?? "", t.Preavviso ?? d.Preavviso)
                     { Parte = t.Parte ?? d.Parte, Inesistente = t.Inesistente, OraIncerta = t.HaOra ? t.OraIncerta : d.OraIncerta, NomeENumero = t.NomeENumero };
            return NuovoAppuntamento(c with { Data = nd }, adesso());
        };
        inAttesa = null; correggiAttesa = null;
        attesaTesto = attesaQuando = giorno;
        return new($"Che giorno di {nomeMese}?", Scena.Ascolta, Calendario: mese);
    }

    /// <summary>"Il 30 febbraio non esiste. Che giorno intendevi?": la cosa e l'ora gia' dette restano, manca solo il giorno vero.</summary>
    Risposta ChiediGiornoVero(Comando c, DataTrovata d, string nonCe)
    {
        // "il 32 alle 10 dentista": quel numero non e' il nome della cosa
        var senza = Regex.IsMatch(nonCe, @"^\d+$")
            ? c with { Argomento = Interprete.Pulisci(Regex.Replace(c.Argomento ?? "", $@"(?i)\b(?:per il|il)\s+{nonCe}\b", " ")) } : c;
        Func<string, Risposta?>? giorno = null;
        giorno = risposta =>
        {
            var detta = Interprete.SenzaCorrezione(Interprete.SenzaAttivazione(risposta));
            if (Regex.IsMatch(Testo.Normalizza(detta), @"^(niente|nulla|lascia stare|lascia perdere|annulla|basta|non importa|no niente|no)\b\W*$")) return ConAltro(new("Va bene, lascio stare."));
            var t = DataOra.Trova(detta, adesso());
            if (t == null || !t.HaData && t.Inesistente == null) return null;
            var nd = new DataTrovata(t.Quando.Date + (!t.HaOra && d.HaOra ? d.Quando.TimeOfDay : t.Quando.TimeOfDay), t.HaOra || d.HaOra, t.HaData, d.Resto, t.Preavviso ?? d.Preavviso)
                     { GiornoPassato = t.GiornoPassato, Parte = t.Parte ?? d.Parte, Inesistente = t.Inesistente, OraIncerta = t.HaOra ? t.OraIncerta : d.OraIncerta, NomeENumero = t.NomeENumero };
            return NuovoAppuntamento(senza with { Data = nd }, adesso());
        };
        inAttesa = null; correggiAttesa = null;
        attesaTesto = attesaQuando = giorno;
        return new($"Il {nonCe} non esiste. Che giorno intendevi?", Scena.Ascolta);
    }

    static readonly string[] NomiMesi = { "gennaio", "febbraio", "marzo", "aprile", "maggio", "giugno", "luglio", "agosto", "settembre", "ottobre", "novembre", "dicembre" };
    static string PremessaMeseDopo(int gp, DateTime quando) =>
        $"Siccome il {gp} di questo mese è passato, immagino tu ti riferisca al {gp} {NomiMesi[quando.Month - 1]}";

    /// <summary>"Siccome il 16 di questo mese e' passato, immagino tu ti riferisca al 16 gennaio, giusto?"
    /// si' -> si va avanti col 16 gennaio; no -> "Allora ripetimi la data" (e si ricomincia con quella).</summary>
    Risposta ChiediMeseDopo(Comando c, DataTrovata d, int gp, DateTime ora)
    {
        var buona = c with { Data = d with { GiornoPassato = null } };
        inAttesa = si => si ? NuovoAppuntamento(buona, adesso()) : ChiediDataDiNuovo(c, d);
        // "no il 20", "no volevo dire il 20", "il 10 febbraio": la data giusta detta subito (senza passare da "ripetimi la data")
        attesaProposta = inAttesa; propostaData = new DataTrovata(d.Quando, false, true, "", null);
        correggiAttesa = resto =>
        {
            var t = DataOra.Trova(resto, adesso());
            if (t == null || !(t.HaData || t.HaOra) || Interprete.Pulisci(t.Resto ?? "").Length > 0) return null;
            inAttesa = null; correggiAttesa = null;
            var nd = new DataTrovata(t.HaData ? t.Quando.Date + (d.HaOra && !t.HaOra ? d.Quando.TimeOfDay : t.Quando.TimeOfDay) : d.Quando.Date + t.Quando.TimeOfDay,
                                     t.HaOra || d.HaOra, true, d.Resto, t.Preavviso ?? d.Preavviso)
                     { GiornoPassato = t.HaData ? t.GiornoPassato : d.GiornoPassato, Parte = t.Parte ?? d.Parte, Inesistente = t.Inesistente,
                       OraIncerta = t.HaOra ? t.OraIncerta : d.OraIncerta, NomeENumero = t.HaData ? t.NomeENumero : null };
            return NuovoAppuntamento(c with { Data = nd }, adesso());
        };
        return new($"{PremessaMeseDopo(gp, d.Quando)}, giusto?", Scena.Ascolta, Calendario: DateOnly.FromDateTime(d.Quando));
    }

    Risposta ChiediDataDiNuovo(Comando c, DataTrovata d)
    {
        attesaTesto = r =>
        {
            var t = DataOra.Trova(Interprete.SenzaAttivazione(r), adesso());
            if (t == null || !t.HaData) return null;
            var nd = new DataTrovata(t.Quando.Date + (d.HaOra && !t.HaOra ? d.Quando.TimeOfDay : t.Quando.TimeOfDay),
                                     t.HaOra || d.HaOra, true, d.Resto, t.Preavviso ?? d.Preavviso)
                     { GiornoPassato = t.GiornoPassato, Parte = t.Parte ?? d.Parte, Inesistente = t.Inesistente, OraIncerta = t.HaOra ? t.OraIncerta : d.OraIncerta, NomeENumero = t.NomeENumero };
            return NuovoAppuntamento(c with { Data = nd }, adesso());
        };
        return new("Allora ripetimi la data, per favore.", Scena.Ascolta);
    }

    /// <summary>Capisce un'ora detta o scritta da sola: "12", "le 3", "9.30", "dieci e mezza", "mezzogiorno", "verso le 5".</summary>
    static readonly Regex Aspetta = new(@"^(?:(?:si|ok|eh|ah|allora|scusa)\s+)*(?:aspetta|aspetti|attendi|un momento|un attimo|un secondo|un minuto|un momentino|un attimino|solo un (?:attimo|momento|secondo|minuto)|aspetta un (?:attimo|momento|secondo|minuto)|aspetta che (?:guardo|controllo|vedo)|ora guardo|adesso guardo|fammi controllare|fammi guardare|fammi pensare)(?:\s+(?:solo|eh|per favore|che guardo|che controllo|che vedo))*$");
    /// <summary>"un momento", "una cosa", "un attimo": qui "un/una" e' un articolo, non l'una.
    /// Sono un'ora solo "l'una", "all'una", "una e mezza", "una meno un quarto", "una di notte"...</summary>
    static readonly Regex ArticoloNonOra = new(@"^(?:un|uno|un altro|un altra|una(?! (?:e|meno) | in punto| precisa| circa| di | del |$))\b");

    static (TimeSpan ora, TimeSpan? preavviso, bool incerta)? OraDaRisposta(string risposta, DateTime adesso)
    {
        var r = Interprete.SenzaAttivazione(risposta).Trim().TrimEnd('.', '!', '?', ',').Trim();
        if (ArticoloNonOra.IsMatch(Testo.Normalizza(r).Trim())) return null;
        r = System.Text.RegularExpressions.Regex.Replace(r, @"\b(\d{1,2})[.,](\d{2})\b", "$1:$2");
        foreach (var prova in new[] { r, "alle " + r,
                     "alle " + System.Text.RegularExpressions.Regex.Replace(r, @"^(?:è|e'|sono|alle|ore|le|verso le|per le|tipo|circa)\s+", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase) })
        {
            var t = DataOra.Trova(prova, adesso);
            if (t != null && t.HaOra) return (t.Quando.TimeOfDay, t.Preavviso, t.OraIncerta);
        }
        return null;
    }

    Appuntamento? ultimoCreato; DateTime ultimoCreatoAlle;

    /// <summary>"avvisami alle 9", "ricordamelo anche alle 6": il promemoria a un'ora precisa (gruppo 1), non quanto tempo prima.</summary>
    const string AvvisamiAlleDetto = @"(?:avvisami|avvertimi|ricordamelo|ricordamela|dimmelo|chiamami)(?: gia| anche| pure)? (alle .+|all una.*|a mezzogiorno.*)";
    static readonly Regex AvvisamiAlle = new("^" + AvvisamiAlleDetto + "$");
    /// <summary>"avvisami sempre un'ora prima", "d'ora in poi...": il preavviso di tutti, non di un appuntamento.</summary>
    static readonly Regex PreavvisoDiTutti = new(@"\b(sempre|di ora in poi|da ora|da adesso|di solito|in generale|ogni|tutti|tutte)\b");

    /// <summary>"ricordamelo mezz'ora prima": se ha appena segnato un appuntamento cambia QUELLO;
    /// con "sempre", "d'ora in poi" (o senza un appuntamento appena segnato) cambia il preavviso di tutti.</summary>
    Risposta PreavvisoDi(Comando c, DateTime ora)
    {
        var t = c.Durata!.Value;
        // "avvisami due ore prima del dentista", "per il dentista avvisami due ore prima": solo quell'appuntamento, il solito resta com'e'
        bool appenaSegnato = ultimoCreato != null && ora - ultimoCreatoAlle < TimeSpan.FromMinutes(15);
        // (un nome che in calendario non c'e': se ne ha appena segnato uno parla di quello, senno' lo dice; il solito non si tocca)
        if (AppuntamentoDelPreavviso(c.Testo, ora) is var (nominato, app) && (app != null || !appenaSegnato))
        {
            if (app == null) return ConAltro(new($"Non trovo {nominato} nel calendario."));
            // (di un impegno che si ripete: da quella volta in poi, tutte)
            if (PreavvisoDellaSerie(app, t, ora) is Risposta diTutte) return diTutte;
            app.PreavvisoMin = (int)t.TotalMinutes; app.Avvisato = false;
            arch.Salva(app);
            CalendarioCambiato?.Invoke();
            return ConAltro(new($"Va bene, per \"{app.Titolo}\" ti avviso {Testo.DurataParlata(t)} prima.",
                                Calendario: DateOnly.FromDateTime(app.Inizio), Evidenzia: app.Id));
        }
        bool generale = PreavvisoDiTutti.IsMatch(Testo.Normalizza(c.Testo));
        if (!generale && ultimoCreato is { } u && ora - ultimoCreatoAlle < TimeSpan.FromMinutes(15))
        {
            if (SerieAppenaSegnata(u) != null && PreavvisoDellaSerie(u, t, ora) is Risposta diTutte) return diTutte;
            u.PreavvisoMin = (int)t.TotalMinutes; u.Avvisato = false;
            arch.Salva(u);
            CalendarioCambiato?.Invoke();
            return ConAltro(new($"Va bene, per \"{u.Titolo}\" ti avviso {Testo.DurataParlata(t)} prima.",
                                Calendario: DateOnly.FromDateTime(u.Inizio), Evidenzia: u.Id));
        }
        return PreavvisoConControllo(t);
    }

    /// <summary>La frase del preavviso nomina un appuntamento ("... prima del dentista", "per il dentista avvisami ..."):
    /// le parole dette e l'appuntamento (null se in calendario non c'e'). Niente nome ("prima di ogni impegno") = null.</summary>
    (string nominato, Appuntamento? app)? AppuntamentoDelPreavviso(string testo, DateTime ora)
    {
        var n = Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(testo)), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
        n = Regex.Replace(Regex.Replace(n, @"\b(per favore|per piacere|per cortesia|grazie|ghiotto)\b", " "), @"\s+", " ").Trim();
        var m = Regex.Match(n, @"\bprima (?:(?:del|della|dello|dell|dei|delle|degli) |(?:per|quando ho|quando c e) (?:(?:il|la|lo|l|i|le|gli) )?)(.+)$");
        if (!m.Success) m = Regex.Match(n, @"^(?:per|quando ho|quando c e) (?:(?:il|la|lo|l|i|le|gli) )?(.+?) (?:avvisami|avvertimi|ricordamelo|ricordamela|dimmelo|fammelo sapere|voglio|vorrei|metti|imposta|il preavviso|preavviso|un preavviso)\b");
        if (!m.Success) return OggettoDelPreavviso(n, ora);
        var nome = m.Groups[1].Value.Trim();
        if (nome.Length < 3 || Regex.IsMatch(nome, @"\b(ogni|tutt[ioe]|appuntament\w*|impegn\w*|tempo|solito|sempre|ora|orario|cosa|cose|qualsiasi|qualunque)\b")) return null;
        var futuri = arch.Tra(ora.AddHours(-1), ora.AddYears(2)).Where(a => !a.Cancellato).ToList();
        var cand = Memoria.Cerca(nome, futuri.Select(a => new Ricordo(a.Titolo, a.Inizio, "app", 0, a)), 0.34).Select(r => (Appuntamento)r.Origine!).ToList();
        if (cand.Count == 0) cand = PerParola(nome, futuri);
        return (nome, cand.Where(a => Compatibile(nome, a.Titolo)).OrderBy(a => a.Inizio).FirstOrDefault());
    }

    /// <summary>"ricordami il dentista due ore prima", "ricordamelo due ore prima il dentista": l'appuntamento e' l'oggetto di
    /// "ricordami/avvisami", prima o dopo la durata. Vale solo se in calendario c'e' (senno' la frase resta com'era).</summary>
    (string nominato, Appuntamento? app)? OggettoDelPreavviso(string n, DateTime ora)
    {
        if (!Regex.IsMatch(n, @"^(?:mi |me lo |me la )?(?:ricordami|ricordamelo|ricordamela|ricordarmi|avvisami|avvertimi|dimmelo|fammelo sapere|ricordi|avvisi)\b")) return null;
        var senza = DataOra.SenzaAnticipo(n);
        if (senza == null) return null;
        var nome = Regex.Replace(senza, @"\b(mi|me|lo|la|ricordami|ricordamelo|ricordamela|ricordarmi|avvisami|avvertimi|dimmelo|fammelo sapere|ricordi|avvisi|prima|di|del|della|dello|dell|per|che ho|che c e|il|l|i|le|gli|un|una)\b", " ");
        nome = Regex.Replace(nome, @"\s+", " ").Trim();
        if (nome.Length < 3 || Regex.IsMatch(nome, @"\b(ogni|tutt[ioe]|appuntament\w*|impegn\w*|tempo|solito|sempre|ora|orario|cosa|cose|qualsiasi|qualunque|poi|d ora|adesso|domani|oggi)\b")) return null;
        var futuri = arch.Tra(ora.AddHours(-1), ora.AddYears(2)).Where(a => !a.Cancellato).ToList();
        var cand = Memoria.Cerca(nome, futuri.Select(a => new Ricordo(a.Titolo, a.Inizio, "app", 0, a)), 0.34).Select(r => (Appuntamento)r.Origine!).ToList();
        if (cand.Count == 0) cand = PerParola(nome, futuri);
        return cand.Where(a => Compatibile(nome, a.Titolo)).OrderBy(a => a.Inizio).FirstOrDefault() is Appuntamento app ? (nome, app) : null;
    }

    Risposta Registra(string titolo, DateTime quando, TimeSpan? preavviso, TimeSpan? fine = null, string? detta = null)
    {
        var min = (int)(preavviso?.TotalMinutes ?? imp.PreavvisoMin);
        // (la frase che l'ha chiesto: quando si segna, l'ultima sentita e' il "si'" detto a "giusto?")
        var fraseDetta = detta != null ? Testo.Normalizza(detta) : fraseAscoltata;
        // "tra mezz'ora devo togliere la pasta", "fra 20 minuti spegni il forno": mezz'ora prima sarebbe adesso (o gia' passato):
        // si avvisa all'ora giusta
        bool vicino = quando.AddMinutes(-min) < adesso().AddMinutes(2)
            // "fra un'ora ricordami di chiamare Mario": tempo detto da adesso + ricordami -> avvisa all'ora giusta
            || (quando - adesso() <= TimeSpan.FromHours(3) && Regex.IsMatch(fraseDetta, @"\b(tra|fra) (un|una|mezz|\d+|[a-z]+) ?(ora|ore|minuti|quarto|mezzora)\b")
                && Regex.IsMatch(fraseDetta, @"\b(ricordami|ricordamelo|avvisami|dimmelo|ricordarmi|avvisarmi)\b"));
        if (vicino) min = 0;
        // lo stesso appuntamento scritto o detto due volte (Invio premuto due volte, "non sono sicuro, lo ridico"): non se ne fanno due
        if (arch.Tra(quando, quando.AddMinutes(1)).FirstOrDefault(x => !x.Cancellato && x.Inizio == quando && Testo.Normalizza(x.Titolo) == Testo.Normalizza(titolo)) is Appuntamento gia)
        {
            ultimoCreato = gia; ultimoCreatoAlle = adesso(); fraseRipete = null;
            return ConAltro(new($"Questo l'avevo già segnato: {Frasi.Quando(quando, adesso())} {Frasi.Hai(titolo)}.", Calendario: DateOnly.FromDateTime(quando), Evidenzia: gia.Id));
        }
        // "dalle 10 alle 12": si segna anche quando finisce
        var a = arch.Salva(new Appuntamento { Titolo = titolo, Inizio = quando, Fine = fine is TimeSpan f && quando.Date + f > quando ? quando.Date + f : null, PreavvisoMin = min });
        ultimoCreato = a; ultimoCreatoAlle = adesso();
        CalendarioCambiato?.Invoke();
        var testo = $"Ok! {Frasi.Maiuscola(Frasi.Quando(quando, adesso()))} {Frasi.Hai(titolo)}. " +
                    (vicino ? $"Te lo ricordo {Frasi.Ora(quando)}!" : $"Te lo ricordo {Testo.DurataParlata(TimeSpan.FromMinutes(a.PreavvisoMin))} prima!") + (fraseRipete ?? "");
        fraseRipete = null;
        return ConAltro(new(testo, Calendario: DateOnly.FromDateTime(quando), Evidenzia: a.Id, CalendarioModificato: true));
    }

    static readonly HashSet<string> ParoleImpegni = new((
        "che cosa cos quali quale qual impegni impegno appuntamenti appuntamento ho hai abbiamo da fare devo dimmi mostrami fammi " +
        "vedere elenca leggimi leggi sono e c ci i il lo la le gli miei mie mio mia mi me per di del della a ad in oggi stamattina " +
        "stasera stanotte pomeriggio calendario agenda programma giornata cosa altro allora senti scusa ok ma poi vorrei sapere " +
        "sai puoi potresti mi dici dici qualcosa niente nulla segnato segnati scritto in programma ora ore orario " +
        // "ho qualche impegno?", "ho degli appuntamenti?", "quanti impegni ho?", "sai dirmi che impegni ho?": parole giuste, non capite male
        "qualche degli dei delle alcuni alcune quanti quante dire dirmi").Split(' '));

    /// <summary>Parole di una domanda sugli impegni che non sono ne' "che impegni ho" ne' un giorno: segno che la frase e' stata capita male.</summary>
    static readonly string[] GiorniDetti = { "oggi", "domani", "dopodomani", "lunedi", "martedi", "mercoledi", "giovedi", "venerdi", "sabato", "domenica" };

    /// <summary>"tu mano" -> domani: un giorno detto ma capito male (si confronta come suona).</summary>
    static DateTime? GiornoStorpiato(string strane, DateTime ora)
    {
        var p = strane.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (int n = Math.Min(3, p.Length); n >= 1; n--)
            for (int i = 0; i + n <= p.Length; i++)
            {
                var pezzo = string.Join(" ", p, i, n);
                foreach (var g in GiorniDetti)
                    if (MentreParla.SuonaCome(pezzo, g) && DataOra.Trova(g, ora) is { HaData: true } d) return d.Quando.Date;
            }
        return null;
    }

    static string ParoleStrane(string testo)
    {
        var p = Regex.Matches(Testo.Normalizza(Interprete.SenzaAttivazione(testo)), @"[a-z]+").Select(m => m.Value)
                     .Where(w => !ParoleImpegni.Contains(w)).ToList();
        return string.Join(" ", p);
    }

    /// <summary>"gennaio", "gli impegni di gennaio": tutti gli impegni del mese (il prossimo gennaio, se non dice l'anno).</summary>
    // "gli appuntamenti della settimana", "cosa ho la settimana prossima"
    static readonly Regex Settimana = new(@"\b(settimana prossima|prossima settimana|questa settimana|della settimana|in settimana|la settimana|settimana)\b");

    Risposta ImpegniDellaSettimana(string testo, DateTime ora)
    {
        var oggi = ora.Date;
        var lun = oggi.AddDays(-(((int)oggi.DayOfWeek + 6) % 7));
        bool prossima = Regex.IsMatch(testo, @"\b(settimana prossima|prossima settimana)\b");
        return ImpegniDellaSettimana(prossima ? lun.AddDays(7) : oggi, prossima ? lun.AddDays(14) : lun.AddDays(7), prossima ? "la prossima settimana" : "questa settimana", ora);
    }

    /// <summary>Gli impegni di una settimana qualunque (da: il primo giorno; a: il giorno dopo l'ultimo), passata o futura.</summary>
    Risposta ImpegniDellaSettimana(DateTime da, DateTime a, string nome, DateTime ora) =>
        ElencoDelPeriodo(arch.Tra(da, a), nome, Regex.Replace(nome, @"^(nella|la) ", ""),
                         x => $"{Frasi.Giorno(DateOnly.FromDateTime(x.Inizio), ora)} {Frasi.Ora(x.Inizio)} {Frasi.Breve(x.Titolo)}",
                         DateOnly.FromDateTime(da), DateOnly.FromDateTime(a.AddDays(-1)), ora, calendario: DateOnly.FromDateTime(da));

    /// <summary>La domanda e' al passato ("avevo", "c'erano", "ho avuto") e il giorno trovato e' nel futuro perche' l'anno non
    /// e' stato detto: il giorno a cui si pensa e' l'ultimo gia' passato. "lunedì" -> lunedì scorso; "il 16 dicembre" -> quello
    /// dell'anno prima; "il 16" -> quello del mese prima. null se la frase non e' al passato o dice "prossimo", "domani"...</summary>
    internal static DateOnly? GiornoGiaPassato(string frase, DateOnly trovato, DateTime ora)
    {
        var s = " " + Regex.Replace(Regex.Replace(Testo.Normalizza(frase), @"[^a-z0-9]+", " "), @"\s+", " ").Trim() + " ";
        if (!Regex.IsMatch(s, @" (avevo|aveva|avevamo|avuto|erano|stati|stato|dovevo) ")) return null;
        if (Regex.IsMatch(s, @" (?:19|20)\d\d | (prossim[oaie]|domani|dopodomani|tra|fra|oggi|stasera|stamattina) ")) return null;
        DateOnly prima;
        if (Regex.IsMatch(s, @" (lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica) ")) prima = trovato.AddDays(-7);
        else if (Regex.IsMatch(s, " (" + string.Join("|", NomiMesi) + ") ")) prima = trovato.AddYears(-1);
        else if (Regex.IsMatch(s, @" (?:il|l|del|dell|delle|al|all|giorno) \d{1,2} ")) prima = trovato.AddMonths(-1);
        else return null;
        return prima <= DateOnly.FromDateTime(ora) ? prima : null;
    }

    // ---------------------------------------------------------------- una settimana o un mese qualunque
    /// <summary>Una settimana o un mese trovati in una domanda sugli impegni. Mese: il numero del mese (e Da e' il suo primo
    /// giorno); per una settimana e' null.</summary>
    internal sealed record PeriodoImpegni(DateTime Da, DateTime A, string Nome, int? Mese);

    /// <summary>Le parole di contorno di una domanda sugli impegni ("dimmi", "che appuntamenti avevo", "elencami gli impegni
    /// di"): tolto il periodo, nella frase devono restare solo queste. Se resta altro (un giorno preciso, una cosa: "il
    /// dentista a gennaio", "il 12 gennaio") non e' "tutti gli impegni di quel periodo".</summary>
    static readonly HashSet<string> ContornoImpegni = new((
        "che cosa cos quali quale qual impegni impegno appuntamenti appuntamento ho hai abbiamo avevo aveva avevamo avuto avro avremo " +
        "c ci ce erano era sono stati stato saranno sara fatto da fare devo dovevo dimmi dirmi dici dire mostrami mostra fammi fai vedere vediamo " +
        "elenca elencami elencare elenco lista leggimi leggi guarda controlla dammi sapere vorrei voglio puoi potresti sai mi me ti " +
        "i il lo la le gli l un una uno miei mie mio mia tutti tutte tutto quanti quante qualche qualcosa niente nulla altro altri " +
        "per di del della dello dell dei degli delle a ad al alla in nel nella nello nell durante entro su sul " +
        "segnato segnati segnate scritto scritti previsto previsti fissato fissati preso presi programma calendario agenda " +
        "e ma poi allora senti scusa ok ehi ghiotto favore grazie anche invece").Split(' '));

    static readonly Dictionary<string, int> NumeriDetti = new()
    {
        ["un"] = 1, ["una"] = 1, ["uno"] = 1, ["due"] = 2, ["un paio di"] = 2, ["tre"] = 3, ["quattro"] = 4, ["cinque"] = 5, ["sei"] = 6,
        ["sette"] = 7, ["otto"] = 8, ["nove"] = 9, ["dieci"] = 10, ["undici"] = 11, ["dodici"] = 12,
    };
    const string NumeroDetto = @"(\d{1,2}|un paio di|un|una|uno|due|tre|quattro|cinque|sei|sette|otto|nove|dieci|undici|dodici)";
    static int Quanti(string detto) => NumeriDetti.TryGetValue(detto, out var n) ? n : int.Parse(detto);

    static string Dal(int giorno) => giorno is 1 or 8 or 11 ? $"dall'{giorno}" : $"dal {giorno}";
    static string Al(int giorno) => giorno is 1 or 8 or 11 ? $"all'{giorno}" : $"al {giorno}";

    /// <summary>"nella settimana dal 4 al 10 gennaio", "nella settimana dal 28 dicembre al 3 gennaio" (con l'anno se e' lontana).</summary>
    static string NomeSettimana(DateTime da, DateTime ora)
    {
        var ultimo = da.AddDays(6);
        string Mese(DateTime d) => Testo.It.DateTimeFormat.GetMonthName(d.Month);
        var anno = Math.Abs((da - ora).TotalDays) > 180 ? " " + ultimo.Year : "";
        return da.Month == ultimo.Month ? $"nella settimana {Dal(da.Day)} {Al(ultimo.Day)} {Mese(ultimo)}{anno}"
                                        : $"nella settimana {Dal(da.Day)} {Mese(da)} {Al(ultimo.Day)} {Mese(ultimo)}{anno}";
    }

    /// <summary>Una settimana o un mese QUALUNQUE (passati compresi) in una domanda sugli impegni (chiesto dall'utente: "deve
    /// essere in grado di elencare appuntamenti ... anche giorno, settimana e mese"): "la settimana scorsa", "tra due
    /// settimane", "tre settimane fa", "la settimana dell'11 gennaio", "la prima settimana di marzo"; "a novembre" (con "avevo":
    /// quello appena passato), "il mese scorso", "tra due mesi", "agosto 2025", "agosto dell'anno scorso", "lo scorso agosto".
    /// null se non c'e' un periodo cosi', o se nella frase resta altro (un giorno preciso, una cosa).</summary>
    internal static PeriodoImpegni? PeriodoDegliImpegni(string frase, DateTime ora)
    {
        var s = " " + Regex.Replace(Regex.Replace(Testo.Normalizza(frase), @"[^a-z0-9]+", " "), @"\s+", " ").Trim() + " ";
        var oggi = ora.Date;
        var lun = oggi.AddDays(-(((int)oggi.DayOfWeek + 6) % 7));
        var mesi = string.Join("|", NomiMesi);
        // tolto il pezzo che dice il periodo, resta solo il contorno?
        bool SoloContorno(string resto) => Regex.Matches(resto, @"[a-z0-9]+").All(w => ContornoImpegni.Contains(w.Value));
        string Senza(Match m) => s.Remove(m.Index, m.Length).Insert(m.Index, " ");
        PeriodoImpegni? Settimana(DateTime da, string? nome, Match m) =>
            SoloContorno(Senza(m)) ? new(da, da.AddDays(7), nome ?? NomeSettimana(da, ora), null) : null;
        PeriodoImpegni? Mese(DateTime primo, Match m) => SoloContorno(Senza(m)) ? new(primo, primo.AddMonths(1), "", primo.Month) : null;
        bool alPassato = Regex.IsMatch(s, @" (avevo|aveva|avevamo|avuto|erano|era|stati|stato|fatto|dovevo) ");

        // ---- la settimana
        if (s.Contains(" settiman"))
        {
            // "la prima settimana di marzo", "l'ultima settimana di gennaio 2027": i giorni 1-7, 8-14, 15-21, 22-28, gli ultimi 7
            if (Regex.Match(s, $@" (prima|seconda|terza|quarta|ultima) settimana (?:di |del mese di |del |delle )?({mesi})(?: (?:del |dell |delle |di |nel )?((?:19|20)\d\d))? ") is { Success: true } ord)
            {
                int mese = Array.IndexOf(NomiMesi, ord.Groups[2].Value) + 1;
                int anno = ord.Groups[3].Success ? int.Parse(ord.Groups[3].Value) : alPassato ? (mese <= ora.Month ? ora.Year : ora.Year - 1) : (mese >= ora.Month ? ora.Year : ora.Year + 1);
                var primo = new DateTime(anno, mese, 1);
                var da = ord.Groups[1].Value switch { "prima" => primo, "seconda" => primo.AddDays(7), "terza" => primo.AddDays(14), "quarta" => primo.AddDays(21), _ => primo.AddMonths(1).AddDays(-7) };
                return Settimana(da, null, ord);
            }
            // "tra due settimane", "fra 3 settimane"; "due settimane fa"
            if (Regex.Match(s, $@" (?:tra|fra) {NumeroDetto} settiman[ae] ") is { Success: true } tra) return Settimana(lun.AddDays(7 * Quanti(tra.Groups[1].Value)), Quanti(tra.Groups[1].Value) == 1 ? "la prossima settimana" : null, tra);
            if (Regex.Match(s, $@" {NumeroDetto} settiman[ae] fa ") is { Success: true } fa) return Settimana(lun.AddDays(-7 * Quanti(fa.Groups[1].Value)), Quanti(fa.Groups[1].Value) == 1 ? "la settimana scorsa" : null, fa);
            if (Regex.Match(s, @" (?:(?:la |della |nella |per la )?settimana (?:prossima|che viene|entrante|ventura|dopo|successiva|seguente)|(?:la |della |nella |per la )?prossima settimana) ") is { Success: true } pros) return Settimana(lun.AddDays(7), "la prossima settimana", pros);
            if (Regex.Match(s, @" (?:(?:la |della |nella )?settimana (?:scorsa|passata)|(?:la |della |nella )?(?:scorsa|passata) settimana) ") is { Success: true } scorsa) return Settimana(lun.AddDays(-7), "la settimana scorsa", scorsa);
            // "la settimana dell'11 gennaio", "la settimana del 20", "la settimana di Natale": quella che ha dentro quel giorno
            if (Regex.Match(s, @" settimana (?:del|dell|delle|della|dal|dall|dalle|dalla|di|che comincia (?:il|l|la|le)|che inizia (?:il|l|la|le)|che parte (?:il|l|la|le)|a partire (?:dal|dall|dalle|dalla)) (.+?) $") is { Success: true } del
                && DataOra.Trova(del.Groups[1].Value, ora) is { HaData: true } giorno && SoloContorno(giorno.Resto ?? "") && SoloContorno(s[..del.Index]))
            {
                var g = giorno.Quando.Date;
                var da = g.AddDays(-(((int)g.DayOfWeek + 6) % 7));
                return new(da, da.AddDays(7), da == lun.AddDays(7) ? "la prossima settimana" : da == lun.AddDays(-7) ? "la settimana scorsa" : NomeSettimana(da, ora), null);
            }
            // "questa settimana", "in settimana", "gli appuntamenti della settimana": da oggi a domenica
            if (Regex.Match(s, @" (?:questa settimana|sta settimana|in settimana|settimana) ") is { Success: true } questa && SoloContorno(Senza(questa)))
                return new(oggi, lun.AddDays(7), "questa settimana", null);
            return null;
        }

        // ---- il mese
        var nomi = Regex.Matches(s, $@"(?<= )(?:{mesi})(?= )");
        if (nomi.Count > 1) return null;
        if (nomi.Count == 1)
        {
            // (le parole arrivano gia' senza apostrofo: "dell'anno scorso" e' "delle anno scorso", "quest'anno" e' "questo anno")
            const string annoDetto = @"(?:(?:dell|delle|della|dello|del|di|nell|nelle|nello|nel|l|la|lo|il) )?(?:anno (?:scorso|passato|prossimo|che viene|venturo)|(?:scorso|prossimo) anno|quest[oa]? anno)";
            var m = Regex.Match(s, $@" (?:(?:lo |il |l |la |dello |dell |delle |nello |nell |nelle )?(scorso|passato|prossimo) )?(?:mese di )?({mesi})(?: (scorso|passato|prossimo|che viene))?(?: (?:del |dell |delle |di |nel |nelle )?((?:19|20)\d\d)| ({annoDetto}))? ");
            if (!m.Success) return null;
            int mese = Array.IndexOf(NomiMesi, m.Groups[2].Value) + 1;
            var quale = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[3].Value;
            int anno;
            if (m.Groups[4].Success) anno = int.Parse(m.Groups[4].Value);
            else if (m.Groups[5].Success) anno = m.Groups[5].Value.Contains("quest") ? ora.Year : Regex.IsMatch(m.Groups[5].Value, "scors|passat") ? ora.Year - 1 : ora.Year + 1;
            else if (quale is "scorso" or "passato") anno = mese < ora.Month ? ora.Year : ora.Year - 1;      // "lo scorso agosto": l'ultimo gia' passato
            else if (quale is "prossimo" or "che viene") anno = mese > ora.Month ? ora.Year : ora.Year + 1;
            else if (alPassato) anno = mese <= ora.Month ? ora.Year : ora.Year - 1;                         // "che appuntamenti avevo a novembre"
            else anno = mese >= ora.Month ? ora.Year : ora.Year + 1;                                        // "a gennaio": il prossimo
            return Mese(new DateTime(anno, mese, 1), m);
        }
        if (s.Contains(" mes"))
        {
            var questo = new DateTime(ora.Year, ora.Month, 1);
            if (Regex.Match(s, $@" (?:tra|fra) {NumeroDetto} mes[ei] ") is { Success: true } tra) return Mese(questo.AddMonths(Quanti(tra.Groups[1].Value)), tra);
            if (Regex.Match(s, $@" {NumeroDetto} mes[ei] fa ") is { Success: true } fa) return Mese(questo.AddMonths(-Quanti(fa.Groups[1].Value)), fa);
            if (Regex.Match(s, @" (?:(?:il |del |nel |per il )?mese (?:prossimo|che viene|entrante|venturo)|(?:il |del |nel |per il )?prossimo mese) ") is { Success: true } pros) return Mese(questo.AddMonths(1), pros);
            if (Regex.Match(s, @" (?:(?:il |del |nel )?mese (?:scorso|passato)|(?:lo |dello |nello )?(?:scorso|passato) mese) ") is { Success: true } scorso) return Mese(questo.AddMonths(-1), scorso);
            if (Regex.Match(s, @" (?:questo mese|sto mese|mese corrente|mese in corso|del mese|nel mese) ") is { Success: true } qm) return Mese(questo, qm);
        }
        return null;
    }

    /// <summary>L'anno detto parlando di impegni: "del 2027", "nel 2025", "2028", "quest'anno", "l'anno prossimo", "l'anno
    /// scorso". null se non c'e' un anno, se ce n'e' piu' d'uno, o se nella frase c'e' anche un giorno o un mese ("il 12 gennaio
    /// 2027", "gennaio 2027", "domani": quelle sono un'altra domanda).</summary>
    internal static int? AnnoDegliImpegni(string frase, DateTime ora)
    {
        var s = " " + Regex.Replace(Regex.Replace(Testo.Normalizza(frase), @"[^a-z0-9]+", " "), @"\s+", " ").Trim() + " ";
        int? anno = null; var resto = s;
        var anni = Regex.Matches(s, @"(?<= )(?:19|20)\d\d(?= )");
        if (anni.Count == 1) { anno = int.Parse(anni[0].Value); resto = s.Remove(anni[0].Index, anni[0].Length); }
        else if (anni.Count == 0 && Regex.Match(s, @" (?:quest anno|questo anno|(?:l |nell |dell |per l )?anno (?:prossimo|che viene|venturo|nuovo|scorso|passato)|(?:il |nel |del |per il )?prossimo anno|(?:lo |nello |dello )?scorso anno) ") is { Success: true } m)
        {
            anno = m.Value.Contains("quest") ? ora.Year : Regex.IsMatch(m.Value, "scors|passat") ? ora.Year - 1 : ora.Year + 1;
            resto = s.Remove(m.Index, m.Length).Insert(m.Index, " ");
        }
        // "tra due anni", "fra 3 anni"; "due anni fa"
        if (anno == null && anni.Count == 0 && Regex.Match(s, $@" (?:tra|fra) {NumeroDetto} ann[oi] ") is { Success: true } traAnni)
        { anno = ora.Year + Quanti(traAnni.Groups[1].Value); resto = s.Remove(traAnni.Index, traAnni.Length).Insert(traAnni.Index, " "); }
        if (anno == null && anni.Count == 0 && Regex.Match(s, $@" {NumeroDetto} ann[oi] fa ") is { Success: true } anniFa)
        { anno = ora.Year - Quanti(anniFa.Groups[1].Value); resto = s.Remove(anniFa.Index, anniFa.Length).Insert(anniFa.Index, " "); }
        if (anno == null) return null;
        if (Regex.IsMatch(resto, @" (?:" + string.Join("|", NomiMesi) + @"|oggi|domani|dopodomani|ieri|stasera|stamattina|settimana|mese|lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica|natale|pasqua|capodanno|ferragosto|\d{1,2}) "))
            return null;
        return anno;
    }

    /// <summary>Gli impegni di un anno intero ("dimmi gli appuntamenti del 2027", "che impegni ho quest'anno"), passato o futuro.
    /// Fino a cinque li dice tutti; di piu' li elenca TUTTI nella finestra dei risultati, in ordine di data (una riga si sceglie
    /// col clic o col numero), e a voce dice quanti sono e il primo (per l'anno in corso: il prossimo).</summary>
    Risposta ImpegniDellAnno(int anno, DateTime ora)
    {
        var da = new DateTime(anno, 1, 1); var a = da.AddYears(1);
        return ElencoDelPeriodo(arch.Tra(da, a), $"nel {anno}", anno.ToString(),
                                x => $"{x.Inizio.Day} {Testo.It.DateTimeFormat.GetMonthName(x.Inizio.Month)} {Frasi.Ora(x.Inizio)} {Frasi.Breve(x.Titolo)}",
                                DateOnly.FromDateTime(da), DateOnly.FromDateTime(a.AddDays(-1)), ora);
    }

    /// <summary>L'elenco degli impegni di un periodo (piu' giorni, una settimana, un mese, un anno; passato o futuro).
    /// Niente: "A gennaio 2027 non hai impegni." (tutto passato: "non avevi"). Fino a cinque li dice tutti: "La prossima
    /// settimana hai 2 impegni: ... e ...". Di piu' li mette TUTTI nella finestra dei risultati, in ordine di data (una riga si
    /// sceglie col clic o col numero), e a voce dice quanti sono e il primo (se il periodo e' in corso: il prossimo). Le cose
    /// che si ripetono si dicono una volta sola, in fondo: "... E poi ogni giorno alle 8 la pastiglia."
    /// <paramref name="periodo"/>: "questa settimana", "a gennaio 2027", "nel 2027"; <paramref name="cercati"/>: il titolo della
    /// finestra; <paramref name="detto"/>: come si dice un impegno (giorno, ora, cosa); dal / al: il primo e l'ultimo giorno;
    /// <paramref name="calendario"/>: il giorno del calendarietto (null: il primo impegno, o oggi / il primo giorno se non ce
    /// ne sono); <paramref name="fineSerie"/>: fin dove guardare per dire "fino a ..." di una cosa che si ripete (null: al).</summary>
    Risposta ElencoDelPeriodo(IEnumerable<Appuntamento> quali, string periodo, string cercati, Func<Appuntamento, string> detto,
                              DateOnly dal, DateOnly al, DateTime ora, DateOnly? calendario = null, DateOnly? fineSerie = null)
    {
        var l = quali.Where(x => !x.Cancellato).OrderBy(x => x.Inizio).ToList();
        elencoMostrato = l;
        var oggi = DateOnly.FromDateTime(ora);
        bool passato = al < oggi, inCorso = dal <= oggi && oggi <= al;
        var verbo = passato ? "avevi" : "hai";
        var p = Frasi.Maiuscola(periodo);
        var (uno, ripetuti) = DividiRipetuti(l, ora, dal, fineSerie ?? al);
        var vuoto = calendario ?? (l.Count > 0 ? DateOnly.FromDateTime(l[0].Inizio) : inCorso ? oggi : dal);
        if (uno.Count == 0 && ripetuti.Count == 0) return ConAltro(new($"{p} non {verbo} impegni.", Calendario: vuoto));
        if (uno.Count == 0) return ConAltro(new($"{p} {verbo} {Frasi.Elenco(ripetuti)}.", Calendario: vuoto));
        var poi = ripetuti.Count == 0 ? "" : $" E poi {Frasi.Elenco(ripetuti)}.";
        if (uno.Count <= 5)
            return ConAltro(new((uno.Count == 1 ? $"{p} {verbo} un impegno: " : $"{p} {verbo} {uno.Count} impegni: ") + Frasi.Elenco(uno.Select(detto)) + "." + poi,
                                Calendario: calendario ?? DateOnly.FromDateTime(uno[0].Inizio)));
        // tanti: tutti nella finestra dei risultati (le volte di un impegno che si ripete sono una riga sola). Niente
        // calendarietto: starebbe sopra la finestra
        var righe = UnaPerSerie(l);
        var prossimo = inCorso ? uno.FirstOrDefault(x => x.Inizio >= ora) : null;
        var primo = prossimo ?? uno[0];
        var qual = prossimo != null ? "Il prossimo è" : passato || primo.Inizio < ora ? "Il primo era" : "Il primo è";
        elencoMostrato = righe;      // "il secondo", "2" scelgono dalle righe che si vedono
        appTrovati = righe; appTrovatiT = ora; appTrovatiFrase = frasiSentite;
        fileTrovati = null; mailTrovate = null; ultimaMail = null; restringiAperto = false;
        inAttesa = null; attesaTesto = null; chiestoAltro = false;
        return new($"{p} {verbo} {uno.Count} impegni, li vedi qui accanto. {qual} {Frasi.Quando(primo.Inizio, ora)}, {Frasi.Breve(primo.Titolo)}.{poi}")
               { Appuntamenti = righe, AppuntamentiCercati = cercati };
    }

    /// <summary>Gli impegni di piu' giorni insieme ("nel fine settimana", "sabato e domenica", "nei prossimi giorni"): giorno, ora e cosa.</summary>
    Risposta ImpegniTra(IEnumerable<Appuntamento> quali, string nome, DateOnly giorno, DateTime ora, DateOnly? fino = null)
    {
        var l = quali.Where(x => !x.Cancellato).OrderBy(x => x.Inizio).ToList();
        var ultimo = l.Count > 0 ? DateOnly.FromDateTime(l[^1].Inizio) : giorno;
        return ElencoDelPeriodo(l, nome, nome, x => $"{Frasi.Giorno(DateOnly.FromDateTime(x.Inizio), ora)} {Frasi.Ora(x.Inizio)} {Frasi.Breve(x.Titolo)}",
                                giorno, fino ?? ultimo, ora, calendario: l.Count == 0 ? giorno : null, fineSerie: ultimo);
    }

    Risposta ImpegniDelMese(int mese, int? anno, DateTime ora)
    {
        var a = anno ?? (mese >= ora.Month ? ora.Year : ora.Year + 1);
        var da = new DateTime(a, mese, 1);
        var nome = $"{Testo.It.DateTimeFormat.GetMonthName(mese)} {a}";
        var giorno = DateOnly.FromDateTime(mese == ora.Month && a == ora.Year ? ora : da);
        return ElencoDelPeriodo(arch.Tra(da, da.AddMonths(1)), $"{(Regex.IsMatch(nome, "^[aeiou]") ? "ad" : "a")} {nome}", nome,
                                x => $"{x.Inizio.Day} {Testo.It.DateTimeFormat.GetMonthName(x.Inizio.Month)} {Frasi.Ora(x.Inizio)} {Frasi.Breve(x.Titolo)}",
                                DateOnly.FromDateTime(da), DateOnly.FromDateTime(da.AddMonths(1).AddDays(-1)), ora, calendario: giorno);
    }

    Risposta Impegni(Comando c, DateTime ora)
    {
        // "gli appuntamenti del 2027", "tutti gli appuntamenti del 2027", "che impegni ho quest'anno", "l'anno prossimo": tutto l'anno
        if (AnnoDegliImpegni(Interprete.SenzaAttivazione(c.Testo), ora) is int annoIntero) return ImpegniDellAnno(annoIntero, ora);
        // una settimana o un mese qualunque, passati compresi: "la settimana scorsa", "tra due settimane", "a novembre", "il mese scorso"
        if (PeriodoDegliImpegni(Interprete.SenzaAttivazione(c.Testo), ora) is PeriodoImpegni per)
            return per.Mese is int meseDetto ? ImpegniDelMese(meseDetto, per.Da.Year, ora) : ImpegniDellaSettimana(per.Da, per.A, per.Nome, ora);
        if (c.Argomento == "*prossimi") return Prossimi(ora);
        // "il mese prossimo", "impegni del prossimo mese", "questo mese": come "a gennaio"
        if (Regex.IsMatch(Testo.Normalizza(c.Testo), @"\b(mese prossimo|prossimo mese|questo mese)\b") && !c.Testo.StartsWith("che impegni ho a "))
        {
            var mm = Regex.IsMatch(Testo.Normalizza(c.Testo), @"\bquesto mese\b") ? ora : ora.AddMonths(1);
            var nomi = new[] { "gennaio", "febbraio", "marzo", "aprile", "maggio", "giugno", "luglio", "agosto", "settembre", "ottobre", "novembre", "dicembre" };
            return Capisci($"che impegni ho a {nomi[mm.Month - 1]} {mm.Year}");
        }
        // "quando e' il prossimo impegno?", "cosa devo fare dopo?": i prossimi
        var tp = Testo.Normalizza(Interprete.SenzaAttivazione(c.Testo));
        if (c.Data?.HaData != true && Regex.IsMatch(tp, @"\bprossim[oi] (appuntament\w*|impegn\w*)\b|^(e )?(cosa|che cosa|che) (devo fare|ho|c e) (dopo|poi|piu tardi|adesso|ora)\W*$"))
            return Prossimi(ora);
        // "nel weekend", "nel fine settimana": sabato e domenica (quelli che vengono, o questi se ci siamo dentro)
        if (Regex.Match(tp, @"\b(weekend|week end|fine settimana|finesettimana)\b") is { Success: true } fs)
        {
            var sabato = ora.Date.AddDays(ora.DayOfWeek == DayOfWeek.Sunday ? -1 : (6 - (int)ora.DayOfWeek));
            if (Regex.IsMatch(tp, @"\b(prossimo (weekend|week end|fine settimana)|(weekend|week end|fine settimana) prossimo)\b") && ora.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) sabato = sabato.AddDays(7);
            if (Regex.IsMatch(tp, @"\b(weekend|week end|fine settimana) (scorso|passato)\b|\bscorso (weekend|week end|fine settimana)\b")) sabato = sabato.AddDays(-7);
            return ImpegniTra(arch.Tra(sabato, sabato.AddDays(2)), "nel fine settimana", DateOnly.FromDateTime(sabato), ora, DateOnly.FromDateTime(sabato.AddDays(1)));
        }
        // "nei prossimi giorni", "in questi giorni": da oggi, una settimana
        if (c.Data?.HaData != true && Regex.IsMatch(tp, @"\b(prossimi|questi) giorni\b"))
            return ImpegniTra(arch.Tra(ora.Date, ora.Date.AddDays(8)).Where(a => a.Inizio >= ora.AddMinutes(-5)), "nei prossimi giorni", DateOnly.FromDateTime(ora), ora, DateOnly.FromDateTime(ora.Date.AddDays(7)));
        // "a che ora e' il dentista?": cerca il prossimo appuntamento con quel nome
        if (c.Argomento is { Length: > 2 } cerca && c.Data?.HaData != true)
        {
            var futuri = arch.Tra(ora.AddHours(-1), ora.AddYears(1));
            var trovato = Memoria.Cerca(cerca, futuri.Select(a => new Ricordo(a.Titolo, a.Inizio, "app", 0, a)), 0.34)
                                 .Select(r => (Appuntamento)r.Origine!).OrderBy(a => a.Inizio).FirstOrDefault();
            if (trovato != null)
                return ConAltro(new($"{Frasi.Maiuscola(Frasi.Quando(trovato.Inizio, ora))} {Frasi.Hai(trovato.Titolo)}.",
                                    Calendario: DateOnly.FromDateTime(trovato.Inizio), Evidenzia: trovato.Id));
            // "quando devo andare dal dottore?" e non c'e': lo si dice, senza tirare a indovinare il giorno
            var dom = Testo.Normalizza(Interprete.SenzaAttivazione(c.Testo));
            var cosaCerco = Regex.Replace(" " + Testo.Normalizza(cerca) + " ", @" (quando|quand|a che ora|che ora|devo|dovro|andare|e|ho|c e|ce|sono|il mio|la mia|mio|mia|prossimo|prossima) ", " ");
            cosaCerco = Regex.Replace(Regex.Replace(cosaCerco, @"^\s*(e|ho)\s+", " "), @"\s+", " ").Trim();
            if (Regex.IsMatch(dom, @"^(quando|quand e|a che ora|che giorno)\b") && cosaCerco.Length > 2 && !Regex.IsMatch(cosaCerco, @"\b(oggi|domani|impegn\w*|appuntament\w*|settimana|mese)\b"))
                return ConAltro(new(Regex.IsMatch(cosaCerco, @"^(da|dal|dalla|dallo|dai|al|alla|allo|ai|in|a) ") ? $"Non trovo nessun appuntamento {cosaCerco} nel calendario." : $"Non trovo {cosaCerco} nel calendario."));
        }
        if (Periodo.SoloMese(Interprete.SenzaAttivazione(c.Testo)) is var (meseN, annoN)) return ImpegniDelMese(meseN, annoN, ora);
        // "sabato e domenica", "domani e dopodomani": tutti e due i giorni
        if (c.Data?.HaData == true && Regex.Match(tp, @"^(.+?) (?:e|ed|e anche|e poi) (.+)$") is { Success: true } due
            && DataOra.Trova(due.Groups[1].Value, ora) is { HaData: true } g1 && DataOra.Trova(due.Groups[2].Value, ora) is { HaData: true } g2
            && g1.Quando.Date != g2.Quando.Date && Generico(Regex.Replace(g2.Resto ?? "", @"\b(ho|che|cosa|impegni|appuntamenti)\b", " ")))
        {
            var (primo, secondo) = g1.Quando.Date < g2.Quando.Date ? (g1.Quando.Date, g2.Quando.Date) : (g2.Quando.Date, g1.Quando.Date);
            var nome2 = $"{Frasi.Giorno(DateOnly.FromDateTime(primo), ora)} e {Frasi.Giorno(DateOnly.FromDateTime(secondo), ora)}";
            return ImpegniTra(arch.Tra(primo, primo.AddDays(1)).Concat(arch.Tra(secondo, secondo.AddDays(1))), nome2, DateOnly.FromDateTime(primo), ora, DateOnly.FromDateTime(secondo));
        }
        if (c.Data?.HaData != true && Testo.Normalizza(Interprete.SenzaAttivazione(c.Testo)) is var tn && Settimana.IsMatch(tn) && !Regex.IsMatch(tn, @"\b(scors|passat)"))
            return ImpegniDellaSettimana(tn, ora);
        // "gli appuntamenti di loro" (domani sentito male): non rispondo con oggi, chiedo il giorno
        if (c.Data?.HaData != true
            && Regex.Match(Testo.Normalizza(Interprete.SenzaAttivazione(c.Testo)), @"\b(?:appuntament\w*|impegn\w*)\s+(?:di|per|del|della)\s+(\w+)\W*$") is { Success: true } g
            && !Regex.IsMatch(g.Groups[1].Value, @"^(oggi|stamattina|stasera|stanotte|giorno|settimana|adesso|ora|questo|questa|solito)$"))
        {
            attesaTesto = risposta => DataOra.Trova(risposta, ora) is { HaData: true } t ? Impegni(c with { Data = t, Argomento = null }, ora) : null;
            return new($"Di quale giorno? Non ho capito \"{g.Groups[1].Value}\".", Scena.Ascolta);
        }
        // nessun giorno detto e parole che non c'entrano ("a che ora e mostramile umildi"): non tiro a indovinare
        if (c.Data?.HaData != true && ParoleStrane(c.Testo) is { Length: > 0 } strane)
        {
            // SCRITTO "appuntamento dentista", "nuovo promemoria bolletta": la parola al singolare e una cosa, senza giorno, e' un
            // appuntamento nuovo a meta': si chiede quello che manca ("Quando ...?"), come per "segna dentista"
            if (Scritto && Regex.Match(Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(c.Testo)), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim(),
                    @"^(?:(?:nuovo|un|un nuovo|un altro|altro)\s+)?(?:appuntamento|promemoria)\s+(?:(?:per|di|del|della|dello|il|lo|la|l)\s+)*(\w.*)$") is { Success: true } nuovoApp
                && Interprete.Capisci("segna " + nuovoApp.Groups[1].Value, ora) is { Tipo: Tipo.NuovoAppuntamento } cn)
                return NuovoAppuntamento(cn, ora);

            // le parole strane forse sono un giorno storpiato ("tu mano" = "domani"): si propone quel giorno, se no oggi
            var forseGiorno = GiornoStorpiato(strane, ora) ?? ora.Date;
            var quel = c with { Data = new DataTrovata(forseGiorno, false, true, "", null), Argomento = null };
            inAttesa = si => si ? Impegni(quel, ora) : new("Ok, allora forse ho capito male. Me lo ridici?", Scena.Ascolta);
            return new($"Non sono sicuro di aver capito ({(Scritto ? "ho letto" : "ho sentito")} \"{strane}\"). Vuoi sapere gli impegni di {Frasi.Giorno(DateOnly.FromDateTime(forseGiorno), ora)}?", Scena.Ascolta);
        }
        var giorno = c.Data?.HaData == true ? DateOnly.FromDateTime(c.Data.Quando) : DateOnly.FromDateTime(ora);
        // detta al PASSATO ("che appuntamenti avevo il 16 dicembre", "... avevo lunedì", "... avevo il 16") e senza l'anno: e' il
        // giorno gia' passato, non il prossimo (a cui pensa chi segna un impegno nuovo)
        if (c.Data?.HaData == true && giorno > DateOnly.FromDateTime(ora) && GiornoGiaPassato(Interprete.SenzaAttivazione(c.Testo), giorno, ora) is DateOnly passatoDetto)
            giorno = passatoDetto;
        // la domanda SENZA giorno ("che impegni ho?", "cosa devo fare?", "ho impegni?"); anche "come sono messo?", "cosa mi aspetta?",
        // per cui l'Interprete mette oggi (proprio quest'ora) al posto del giorno che non e' stato detto
        bool senzaGiorno = c.Data is not ({ HaData: true } or { HaOra: true })
            || c.Data is { HaOra: false } messoOggi && messoOggi.Quando == ora && DataOra.Trova(Interprete.SenzaAttivazione(c.Testo), ora) is not { HaData: true };
        var l = arch.DelGiorno(giorno).OrderBy(a => a.Inizio).ToList();
        var quando = Frasi.Giorno(giorno, ora);
        // "ho qualcosa domani pomeriggio?", "domani mattina sono libero?": solo quella parte della giornata
        var tparte = Testo.Normalizza(Interprete.SenzaAttivazione(c.Testo));
        var libero = Regex.IsMatch(tparte, @"\b(liber[oaie]|impegnat[oaie]|occupat[oaie])\b");
        if (Regex.Match(tparte, @"\b(domattina|stamattina|mattina|mattinata|pomeriggio|stasera|sera|serata)\b") is { Success: true } parte)
        {
            var nomeParte = parte.Value switch { "domattina" or "stamattina" or "mattinata" => "mattina", "stasera" or "serata" => "sera", var x => x };
            Func<DateTime, bool> dentro = nomeParte switch { "mattina" => d => d.Hour < 12, "pomeriggio" => d => d.Hour >= 13 && d.Hour < 18, _ => d => d.Hour >= 18 };
            var tutti = l; l = l.Where(a => dentro(a.Inizio)).ToList();
            var qp = $"{quando} {(nomeParte == "sera" ? "sera" : nomeParte == "mattina" ? "mattina" : "pomeriggio")}";
            if (quando == "oggi") qp = nomeParte == "mattina" ? "stamattina" : nomeParte == "sera" ? "stasera" : "oggi pomeriggio";
            if (l.Count == 0)
            {
                elencoMostrato = tutti;
                var resto = tutti.Count == 0 ? "" : " Durante il resto della giornata hai " + Frasi.Elenco(tutti.Select(a => $"{Frasi.Ora(a.Inizio)} {Frasi.Breve(a.Titolo)}")) + ".";
                return ConAltro(new((libero ? $"Sì, {qp} sei libero." : $"{Frasi.Maiuscola(qp)} non hai impegni.") + resto, Calendario: giorno));
            }
            quando = qp;
            if (libero) quando = "No: " + qp;
        }
        else if (libero && l.Count == 0) return ConAltro(new($"Sì, {quando} sei libero: non hai impegni.", Calendario: giorno));
        // senza giorno, e oggi non c'e' niente (o non c'e' piu' niente: sono tutti passati): "Oggi non hai impegni" non basta,
        // si dice anche il prossimo giorno che ne ha ("Oggi non hai impegni, ma domani hai un impegno: alle 10 dal dentista.")
        // (un impegno cominciato e non ancora finito, "dalle 9 alle 11", c'e' ancora)
        else if (senzaGiorno && !libero && !l.Any(a => a.Inizio > ora.AddMinutes(-5) || a.Fine is DateTime fine && fine > ora))
        {
            // (il prossimo, per lontano che sia: "non hai appuntamenti segnati" si dice solo se e' vero)
            var dopo = arch.Tra(ora.Date.AddDays(1), DateTime.MaxValue).OrderBy(a => a.Inizio).FirstOrDefault();
            // niente nemmeno nei giorni dopo: si dice che non c'e' proprio niente in arrivo (come per "qual e' il prossimo?");
            // non ha elencato niente: un "cancellali" detto dopo non parla di quelli di stamattina
            if (dopo == null) { elencoMostrato = new(); return ConAltro(new("Non hai appuntamenti segnati.", Calendario: giorno)); }
            quando = (l.Count == 0 ? "oggi non hai impegni, ma " : "oggi non hai più impegni, ma ") + Frasi.Giorno(DateOnly.FromDateTime(dopo.Inizio), ora);
            giorno = DateOnly.FromDateTime(dopo.Inizio);
            l = arch.DelGiorno(giorno).OrderBy(a => a.Inizio).ToList();
        }
        elencoMostrato = l;
        // un giorno gia' passato ("ieri", "il 20 agosto 2025"): "avevi"
        bool giornoPassato = giorno < DateOnly.FromDateTime(ora);
        var haiOAvevi = giornoPassato ? "avevi" : "hai";
        if (l.Count == 0) return ConAltro(new($"{Frasi.Maiuscola(quando)} non {haiOAvevi} impegni.", Calendario: giorno));
        var elenco = Frasi.Elenco(l.Select(a => $"{Frasi.Ora(a.Inizio)} {Frasi.Breve(a.Titolo)}"));
        var testo = l.Count == 1 ? $"{Frasi.Maiuscola(quando)} {haiOAvevi} un impegno: {elenco}." : $"{Frasi.Maiuscola(quando)} {haiOAvevi} {l.Count} impegni: {elenco}.";
        if (!giornoPassato && imp.WhatsAppAttivo && !string.IsNullOrWhiteSpace(imp.WhatsAppNumero))
        {
            testo += " Vuoi che te li mandi su WhatsApp?";
            inAttesa = si => ConAltro(si ? WhatsAppImpegni(giorno) : new("Va bene."));
            return new(testo, Calendario: giorno);
        }
        return ConAltro(new(testo, Calendario: giorno));
    }

    /// <summary>Messaggio WhatsApp con gli impegni del giorno.</summary>
    public string TestoWhatsApp(DateOnly giorno)
    {
        var l = arch.DelGiorno(giorno);
        var tit = $"🐱 Impegni di {Testo.It.DateTimeFormat.GetDayName(giorno.DayOfWeek)} {giorno.Day} {Testo.It.DateTimeFormat.GetMonthName(giorno.Month)}";
        if (l.Count == 0) return tit + ":\nnessun impegno.";
        return tit + ":\n" + string.Join("\n", l.Select(a => $"• {a.Inizio:HH:mm}  {Frasi.Maiuscola(Frasi.SenzaArticolo(a.Titolo))}"));
    }

    Risposta WhatsAppImpegni(DateOnly giorno)
    {
        if (string.IsNullOrWhiteSpace(imp.WhatsAppNumero))
            return new("Per mandarti i messaggi mi serve il tuo numero di telefono. Clicca su di me col tasto destro e scrivilo nelle impostazioni.",
                       Azione: Azione.ApriImpostazioni);
        return new("Fatto, te li ho mandati su WhatsApp.", Azione: Azione.WhatsApp, Dato: TestoWhatsApp(giorno));
    }

    Risposta WhatsAppSiNo(bool on)
    {
        imp.WhatsAppAttivo = on; imp.Salva();
        if (on && string.IsNullOrWhiteSpace(imp.WhatsAppNumero))
            return new("Va bene! Però mi serve il tuo numero: clicca su di me col tasto destro e scrivilo nelle impostazioni.", Azione: Azione.ApriImpostazioni);
        return new(on ? $"Va bene! Ogni mattina alle {imp.WhatsAppOra} ti chiederò se vuoi gli impegni su WhatsApp." : "Va bene, niente più messaggi su WhatsApp.");
    }

    // "cancella tutti gli appuntamenti di domani", "togli gli impegni di venerdi", "cancella tutto domani"
    static readonly System.Text.RegularExpressions.Regex Tutti = new(
        @"\b(tutt[oiae]|gli (appuntamenti|impegni)|i (miei )?(appuntamenti|impegni)|le cose|ogni (appuntamento|impegno))\b");

    // l'ultimo elenco di impegni mostrato: "cancella il secondo", "solo quello delle 12"
    List<Appuntamento>? elencoMostrato;
    DateTime elencoT; int elencoFrase = -1;       // quando (e a quale frase) l'elenco e' stato mostrato

    /// <summary>Con l'elenco degli impegni appena mostrato, "il primo", "il secondo alle 17", "a che ora e' l'ultimo?" parlano di
    /// quello dell'elenco anche senza un verbo: da solo si dice quando e'; con un giorno o un'ora si propone di spostarlo
    /// ("Sposto la farmacia a domani alle 17?"). Mai un appuntamento nuovo che si chiama "il secondo".</summary>
    Risposta? DellElenco(string frase, DateTime ora)
    {
        if (elencoMostrato is not { Count: > 0 } em || ora - elencoT > TimeSpan.FromMinutes(5) || inAttesa != null || attesaTesto != null || PezzoEco || EcoForte) return null;
        if (fileTrovatiFrase > elencoFrase || ultimaMailFrase > elencoFrase || appTrovatiFrase > elencoFrase) return null;
        var n = Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"[^a-z0-9:. ]+", " "), @"\s+", " ").Trim();
        var m = Regex.Match(n, @"^(?:(?:e|ma|allora|ok|invece) )*(?<dom>(?:a che ora|che ora|quando|che cosa|cosa|qual|quale) (?:e |ho |c e )?)?(?:(?:il|lo|la|l|quello|quella) )?(?<pos>prim|second|terz|quart|quint|ultim)[oa](?: (?:appuntamento|impegno))?(?: (?<resto>.+))?$");
        if (!m.Success) return null;
        var i = m.Groups["pos"].Value == "ultim" ? em.Count - 1 : Array.IndexOf(Ordinale, m.Groups["pos"].Value);
        if (i < 0 || i >= em.Count || arch.PerId(em[i].Id) is not { Cancellato: false } a) return null;
        if (!m.Groups["resto"].Success)
            return ConAltro(new($"{Frasi.Maiuscola(Frasi.Quando(a.Inizio, ora))} {Frasi.Hai(a.Titolo)}.", Calendario: DateOnly.FromDateTime(a.Inizio), Evidenzia: a.Id));
        if (m.Groups["dom"].Success) return null;
        var resto = Regex.Replace(m.Groups["resto"].Value, @"^(?:a|ad|per) (?=\w)", "");
        if (DataOra.Trova(resto, ora) is not { } t || !(t.HaData || t.HaOra) || Interprete.Pulisci(t.Resto ?? "").Length > 0) return null;
        return SpostaA(a, t, ora);
    }

    Risposta CancellaTutti(Comando c, DateTime ora)
    {
        // senza giorno, ma ha appena elencato gli impegni di un giorno: si parla di quelli
        if (c.Data?.HaData != true && ultimaDetta is { Calendario: { } appenaVisto } && adesso() - ultimaDettaT < TimeSpan.FromMinutes(2)
            && DataOra.Trova(Frasi.DataLunga(appenaVisto.ToDateTime(TimeOnly.MinValue), ora), ora) is { HaData: true } dv)
            c = c with { Data = dv };
        if (c.Data?.HaData != true)
        {
            attesaTesto = risposta =>
            {
                var t = DataOra.Trova(risposta, ora);
                return t is { HaData: true } ? CancellaTutti(c with { Data = t }, ora) : null;
            };
            return new("Di quale giorno cancello gli impegni?", Scena.Ascolta);
        }
        var giorno = DateOnly.FromDateTime(c.Data.Quando);
        var quando = Frasi.Giorno(giorno, ora);
        var l = arch.DelGiorno(giorno).OrderBy(a => a.Inizio).ToList();
        elencoMostrato = l;
        if (l.Count == 0) return ConAltro(new($"{Frasi.Maiuscola(quando)} non hai impegni da cancellare.", Calendario: giorno));
        // (gli impegni di UN giorno: di una cosa che si ripete e' la volta di quel giorno, mai tutte le volte)
        if (l.Count == 1)
        {
            var eraPortata = portataDetta; portataDetta ??= false;
            try { return ChiediCancellaUno(l[0], ora); } finally { portataDetta = eraPortata; }
        }
        // "solo quello delle 12", "no, solo il dentista", "il secondo": se ne cancella uno solo
        attesaTesto = risposta =>
        {
            var n = Testo.Normalizza(Interprete.SenzaAttivazione(risposta));
            // "tutti", "sì, tutti", "cancellali tutti": vale come si'
            if (RispostaTutti.IsMatch(n) && inAttesa is { } siTutti) { inAttesa = null; return siTutti(true); }
            var m = Regex.Match(n, @"^(?:no\W*)?(?:cancella(?:mi)?\s+)?(?:solo|soltanto|unicamente|solamente)\s+(.+)$");
            if (!m.Success) m = Regex.Match(n, @"^(?:no\W*)?(?:cancella(?:mi)?\s+)?((?:quello|quella|il|la|lo)\s+(?:delle|dell|alle|di|del|della|primo|prima|secondo|seconda|terzo|terza|quarto|quarta|quinto|quinta|ultimo|ultima)\b.*)$");
            if (m.Success) return CancellaUno(m.Groups[1].Value, giorno, ora);
            // l'ora o il nome detti da soli ("la farmacia", "il dentista", "alle 9"), come dice la domanda: solo quello.
            // Un si'/no risponde a "Li cancello tutti?"; la sua voce risentita mentre parla non e' una scelta
            if (EcoForte || Interprete.Capisci(risposta, adesso()).Tipo is Tipo.Conferma or Tipo.Rifiuto or Tipo.Dormi or Tipo.Grazie) return null;
            var soloNome = Regex.Replace(n, @"^(?:(?:no|nono|anzi|invece|allora|ok)\W+)+(?=\w)", "");
            if (!(DataOra.Trova(soloNome, adesso()) is { HaOra: true } || Interprete.Pulisci(soloNome).Length > 2)) return null;
            var uno = CancellaUno(soloNome, giorno, adesso());
            return uno.Scena == Scena.Confuso ? null : uno;
        };
        var elenco = l.Count == 2 ? ": " + Frasi.Elenco(l.Select(a => $"{Frasi.Ora(a.Inizio)} {Frasi.Breve(a.Titolo)}")) : ", li vedi qui accanto";
        inAttesa = si =>
        {
            if (!si) return ConAltro(new("Va bene, li lascio tutti."));
            // seconda conferma: cancellarne tanti insieme non si puo' annullare
            attesaTesto = r2 => RispostaTutti.IsMatch(Testo.Normalizza(Interprete.SenzaAttivazione(r2))) && inAttesa is { } ok2 ? Pulisci(ok2) : null;
            inAttesa = sicuro =>
            {
                if (!sicuro) return ConAltro(new("Va bene, li lascio tutti."));
                foreach (var a in l) { a.Cancellato = true; arch.Salva(a); }
                CalendarioCambiato?.Invoke();
                return ConAltro(new($"Fatto, ho cancellato tutti e {l.Count} gli impegni di {quando}.", Calendario: giorno, CalendarioModificato: true));
            };
            return new($"Sei sicuro? Cancello {l.Count} impegni e poi non si possono recuperare.", Calendario: giorno);
        };
        // li ha appena elencati ("che impegni ho domani?" -> "cancellali"): non li ripete, chiede solo la conferma
        if (ultimaDetta is { Calendario: { } visto } && visto == giorno && adesso() - ultimaDettaT < TimeSpan.FromMinutes(2)
            && l.All(a => ultimaDetta.Testo.Contains(Frasi.Breve(a.Titolo), StringComparison.OrdinalIgnoreCase)))
            return new("Li cancello tutti?", Calendario: giorno);
        return new($"{Frasi.Maiuscola(quando)} hai {l.Count} impegni{elenco}. Li cancello tutti? Se vuoi cancellarne solo uno, dimmi l'ora o il nome.",
                   Calendario: giorno);
    }

    static readonly Regex RispostaTutti = new(@"^(?:si\W*|sì\W*|ok\W*|sono sicuro\W*)?(?:cancella(?:li|le|meli|mele)?\W*|elimina(?:li|le)?\W*)?(?:tutti|tutte|tutti quanti|tutte quante|entrambi|entrambe|tutti e due|tutte e due|ambedue)\W*$");
    Risposta Pulisci(Func<bool, Risposta> f) { inAttesa = null; return f(true); }

    static readonly string[] Ordinale = { "prim", "second", "terz", "quart", "quint", "sest", "settim", "ottav" };

    /// <summary>Un solo impegno, indicato con l'ora ("quello delle 12"), il nome ("il dentista") o la posizione ("il secondo").</summary>
    Risposta CancellaUno(string testo, DateOnly? giorno, DateTime ora)
    {
        var n = Testo.Normalizza(testo);
        var lista = giorno is DateOnly g ? arch.DelGiorno(g) : arch.Tra(ora.AddHours(-1), ora.AddYears(2));
        lista = lista.OrderBy(a => a.Inizio).ToList();
        // posizione nell'elenco appena mostrato
        var pos = Regex.Match(n, @"\b(prim|second|terz|quart|quint|sest|settim|ottav|ultim)[oa]\b");
        if (pos.Success && elencoMostrato is { Count: > 0 } em)
        {
            var i = pos.Groups[1].Value == "ultim" ? em.Count - 1 : Array.IndexOf(Ordinale, pos.Groups[1].Value);
            if (i >= 0 && i < em.Count) return ChiediCancellaUno(em[i], ora);
        }
        var cand = lista;
        // "quello delle 12", "quella dell'una", "quello delle dieci" (l'ora in lettere, come la scrive chi ascolta): per leggere
        // l'ora vale come "alle 12"
        var perOraTesto = Regex.Replace(n, @"\b(?:quello|quella|quelli|l appuntamento|appuntamento|impegno)?\s*(?:delle|dell|della)\s+(?=\d|(?:una|mezzogiorno|mezzanotte|" + OraInLettere + @")\b)", " alle ");
        var t = DataOra.Trova(perOraTesto, ora);
        if (t is { HaOra: true })
        {
            if (t.HaData && giorno == null) cand = cand.Where(a => a.Inizio.Date == t.Quando.Date).ToList();
            var perOra = cand.Where(a => a.Inizio.TimeOfDay == t.Quando.TimeOfDay).ToList();
            if (perOra.Count == 0) perOra = cand.Where(a => a.Inizio.Hour == t.Quando.Hour || a.Inizio.Hour == (t.Quando.Hour + 12) % 24).ToList();
            cand = perOra;
        }
        else if (t is { HaData: true } && giorno == null) cand = cand.Where(a => a.Inizio.Date == t.Quando.Date).ToList();
        var arg = Interprete.Pulisci(Regex.Replace(n, @"\b(quello|quella|delle|alle|dell|ore|solo|soltanto|unicamente|solamente|col|coi|con|appuntamento|impegno)\b", " "));
        arg = Regex.Replace(arg, @"\b\d{1,2}([:.]\d{2})?\b", " ").Trim();
        // "cancella", "cancella l'appuntamento", "toglilo" (senza averne appena parlato): non dice QUALE, ne' col nome, ne' con
        // l'ora, ne' col giorno, ne' con la posizione. Non si propone piu' il primo del calendario: si chiede "Quale?"
        if (giorno == null && !pos.Success && t is not ({ HaData: true } or { HaOra: true }) && (arg.Length <= 2 || NonDiceQuale(arg)))
            return ChiediQuale(ora);
        // "l'appuntamento di venerdi'", "quello di domani": detto solo il giorno, senza nome e senza ora.
        // Uno solo quel giorno -> e' lui; piu' di uno -> si chiede quale
        if (giorno == null && t is { HaData: true, HaOra: false } && Generico(t.Resto ?? ""))
        {
            var g0 = DateOnly.FromDateTime(t.Quando);
            if (cand.Count == 1) return ChiediCancellaUno(cand[0], ora);
            if (cand.Count > 1) return ChiediQualeCancellare(cand, g0, ora);
            return ConAltro(new($"{Frasi.Maiuscola(Frasi.Giorno(g0, ora))} non hai impegni da cancellare.", Calendario: g0));
        }
        if (arg.Length > 2 && t?.HaOra != true || cand.Count > 1 && arg.Length > 2)
        {
            var perNome = Memoria.Cerca(arg, cand.Select(a => new Ricordo(a.Titolo, a.Inizio, "app", 0, a)), 0.34)
                                .Select(r => (Appuntamento)r.Origine!).ToList();
            if (perNome.Count == 0) perNome = PerParola(arg, cand);
            perNome = perNome.Where(a => Compatibile(arg, a.Titolo)).ToList();
            // piu' appuntamenti con lo stesso nome ("dentista" domani e mercoledi' 23): si propone il piu' vicino
            if (perNome.Count > 1)
            {
                var stessi = perNome.Where(a => Testo.Normalizza(a.Titolo) == Testo.Normalizza(perNome[0].Titolo)).OrderBy(a => a.Inizio).ToList();
                perNome = stessi.Concat(perNome.Except(stessi)).ToList();
            }
            if (perNome.Count > 0 || t?.HaOra != true) cand = perNome;
        }
        if (cand.Count == 0 && lista.Count == 1 && giorno != null) cand = lista;
        if (cand.Count == 0) return new("Non trovo quell'appuntamento. Me lo ripeti?", Scena.Confuso);
        return ChiediCancellaUno(cand[0], ora);
    }

    // le ore dette in lettere ("quello delle dieci")
    const string OraInLettere = "due|tre|quattro|cinque|sei|sette|otto|nove|dieci|undici|dodici|tredici|quattordici|quindici|sedici|diciassette|diciotto|diciannove|venti|ventuno|ventidue|ventitre|ventiquattro";

    /// <summary>Nel comando di cancellare non c'e' niente che dica QUALE appuntamento: solo il verbo (in ogni forma: "toglilo",
    /// "cancellare", "eliminali"), le parole che non sono un nome (articoli, preposizioni, "quello", "quell'", "questo qui", "un
    /// altro", "ne ... uno", "che ho"), "l'appuntamento", "l'impegno", "il promemoria", "una cosa", "qualcosa" e quelle di contorno
    /// ("devo", "mi puoi", "c'e' da", "per favore", "adesso", "dal calendario").</summary>
    static bool NonDiceQuale(string testo) =>
        Regex.Replace(Regex.Replace(Testo.Normalizza(testo), @"[^a-z0-9 ]+", " "),
            @"\b(cancell\w*|annull\w*|elimin\w*|togli\w*|disdi\w*|rimuov\w*|lev[ao]|levare|leva(mi|lo|la|li|le|melo|mela|meli|mele)"
            + @"|il|lo|la|l|i|gli|le|li|un|uno|una|di|del|dello|della|dei|degli|delle|dell|da|dal|dallo|dalla|dai|dagli|dalle|dall"
            + @"|a|al|allo|alla|ai|agli|alle|all|in|nel|nello|nella|nei|negli|nelle|nell|su|sul|sulla|per|che|mi|me|ti|ne|mio|mia|miei|mie"
            + @"|quest[oaie]?|quell[oaie]?|qui|qua|altr[oaie]|appuntament[oi]|impegn[oi]|promemoria|cos[ae]|qualcosa"
            + @"|favore|piacere|cortesia|grazie|puoi|potresti|posso|potrei|vorrei|voglio|volevo|devo|devi|dovrei|dovresti|dovevo|ho|avrei|c|ci|ce|e|bisogna"
            + @"|si|ok|okay|allora|pure|anche|subito|adesso|ora|calendario|agenda|ghiotto|ehi)\b",
            " ").Trim().Length == 0;

    Func<string, Risposta?>? attesaQuale;         // la domanda aperta e' "Quale?" (ha detto di cancellare, ma non che cosa)
    const string FraseQuale = "Quale?";
    // "niente", "no", "nessuno", "lascia stare", "non cancellare niente", "ho sbagliato": non se ne cancella nessuno
    static readonly Regex NessunoDaCancellare = new(@"^(?:no|nono)(?: no)*(?: grazie)?$|^(?:(?:no|nono|ma|vabbe|va be|dai|allora|ok|guarda|scusa|anzi)\s+)*"
        + @"(?:(?:niente|nulla|nessuno|nessuna|lascia stare|lascia perdere|lasciamo stare|lasciamo perdere|lascia|annulla|basta|non importa|non fa niente|fa niente"
        + @"|ho sbagliato|mi sono sbagliat[oa]|ho cambiato idea|ci ho ripensato|non (?:voglio |devi |devo )?(?:cancell|elimin|togli|annull|disdi)\w*)(?:\s+|$))+(?:grazie|dai|va)?$");
    // un ordine di segnare una cosa nuova ("segna il dentista domani alle 10"): non e' la risposta a "Quale?"
    static readonly Regex VerboPerSegnare = new(@"\b(ricord\w*|segn\w*|ag+iung\w*|mett\w*|fiss\w*|prenot\w*|annot\w*|inserisc\w*|crea\w*|avvisami|avvertimi)\b");
    /// <summary>"Quale?" -> "quello che ho domani", "gli appuntamenti di giovedi'", "l'impegno di stasera": dice quale (comincia con
    /// l'articolo, "quello" o "appuntamento"), non e' la domanda sugli impegni di quel giorno ("che impegni ho domani?").</summary>
    static bool DiceQuale(string frase) =>
        Regex.IsMatch(Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim(),
            @"^(?:(?:si|ok|no|allora|ecco|dunque|anzi|solo|soltanto|proprio)\s+)*(?:tutt[ie]\s+)?(?:il|lo|la|l|i|gli|le|quest[oaie]?|quell[oaie]?|appuntament[oi]|impegn[oi])\b");

    /// <summary>"Cancella" senza dire che cosa: non si tira a indovinare (prima proponeva il primo appuntamento del calendario),
    /// si chiede "Quale?". La risposta vale come se fosse stata detta dopo "cancella": il nome ("il dentista"), l'ora ("quello
    /// delle 10"), il giorno ("quello di domani"); "niente", "no", "lascia stare", "nessuno" = non si cancella niente.
    /// Senza appuntamenti da cancellare lo dice e basta, senza domanda.</summary>
    Risposta ChiediQuale(DateTime ora)
    {
        if (arch.Tra(ora.AddHours(-1), ora.AddYears(2)).Count == 0) return ConAltro(new("Non hai appuntamenti segnati."));
        int tentativi = 0;
        Func<string, Risposta?> quale = null!;
        // la domanda resta aperta (un si' da solo, un nome che non c'e', la TV)
        Risposta Resta(Risposta r) { inAttesa = null; attesaTesto = quale; attesaQuale = quale; return r; }
        static string Piana(string x) => Regex.Replace(Regex.Replace(Testo.Normalizza(x), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
        // la domanda ridetta quando la risposta non dice quale (come le altre: "Non ho capito. Di mattina o di sera?")
        static Risposta Richiedo() => new($"Non ho capito. {FraseQuale}", Scena.Confuso);
        quale = risposta =>
        {
            var adessoOra = adesso();
            var detta = Interprete.SenzaAttivazione(risposta).Trim(' ', '.', '?', '!', ',');
            var n = Piana(detta);
            // la sua voce risentita ("quale") non e' la risposta
            if (n.Length < 2 || EcoForte || SoloSue(risposta)) return null;
            // mentre bussa un promemoria, "ok", "ho capito", "ci vado", "tra dieci minuti" rispondono a quello
            if (StaBussando && QualcosaBussa(adessoOra)
                && (Interprete.Capisci(detta, adessoOra).Tipo is Tipo.Conferma or Tipo.Dormi or Tipo.Grazie || HoCapito.IsMatch(n) || Rimandare.IsMatch(n))) return null;
            Risposta Lascio() => ConAltro(new(arch.Tra(adessoOra.AddHours(-1), adessoOra.AddYears(2)).Count == 1 ? "Va bene, lo lascio." : "Va bene, li lascio tutti."));
            if (NessunoDaCancellare.IsMatch(n)) return Lascio();
            // "si' il dentista", "allora... quello di domani": le parolette davanti non fanno parte della risposta
            var senza = Regex.Replace(detta, @"^(?:(?:s[iì]|ok|okay|no|allora|ecco|dunque|ehm|eh|ah|beh|anzi|scusa)\b\W*)+(?=\w)", "", RegexOptions.IgnoreCase);
            if (Piana(senza).Length >= 2) detta = senza;
            var regole = Interprete.Capisci(detta, adessoOra);
            if (regole.Tipo == Tipo.Rifiuto && (!SenzaNomeAVoce || Interprete.SoloRisposta(risposta))) return Lascio();
            // un si' da solo ("si'", "ok", "va bene") non dice quale: si richiede (due volte al massimo), la domanda resta.
            // (senza il nome vale solo se e' tutta li' la frase: "si' certo, come no, stasera..." e' la TV, e non ci parla sopra)
            if (regole.Tipo == Tipo.Conferma)
                return SenzaNomeAVoce && !Interprete.SoloRisposta(risposta) ? Resta(NonCapito())
                    : ++tentativi > 2 ? null : Resta(Richiedo());
            // un'altra richiesta detta chiaramente ("che ore sono?", "sposta il dentista a venerdi'", "segna...", "domani vado dal
            // notaio", "grazie", "a dopo") non dice quale cancellare: la trattano le solite regole
            // (anche adesso che un saluto - "a dopo", "arrivederci", "a domani" - non chiude piu' la conversazione: non e' il nome
            // ne' il giorno di un appuntamento, "a domani" non e' "quello di domani")
            bool comeRisposta = DiceQuale(detta);
            if (regole.Tipo is not (Tipo.NonCapito or Tipo.Altro or Tipo.CancellaAppuntamento or Tipo.NuovoAppuntamento or Tipo.ImpegniDelGiorno or Tipo.NotaPassato)
                || regole is { Tipo: Tipo.NonCapito, Argomento: Interprete.Saluto }
                || regole.Tipo == Tipo.Altro && regole.Argomento is { Length: > 0 } fissa && fissa != "nonso"
                || regole.Tipo == Tipo.NuovoAppuntamento && !comeRisposta && (VerboPerSegnare.IsMatch(Piana(detta)) || ImpegnoInPrimaPersona.IsMatch(Piana(detta)))
                || regole.Tipo == Tipo.NotaPassato && NotaEsplicita(detta)) return null;
            // la risposta vale come detta dopo "cancella" (direttamente: senza rileggerla come una frase nuova, che puo' voler dire altro)
            var r = Cancella(regole.Tipo == Tipo.CancellaAppuntamento ? regole
                             : new Comando(Tipo.CancellaAppuntamento, "cancella " + detta, DataOra.Trova(detta, adessoOra)), adessoOra);
            // trovato (si chiede "Cancello ...?"), o comunque una risposta chiara ("Sabato non hai impegni da cancellare.")
            if (r.Scena != Scena.Confuso && r.Testo != FraseQuale) return r;
            bool dinuovoNiente = r.Testo == FraseQuale;      // di nuovo niente che dica quale ("quello", "l'appuntamento", "cancella")
            inAttesa = null; attesaTesto = null;
            // nel calendario non c'e', e non e' detta come si dice un appuntamento ("il...", "quello..."): forse e' un'altra
            // richiesta, di quelle che riconosce solo il classificatore ("alza il volume"); "non voglio", "meglio di no" = niente
            if (!dinuovoNiente && !comeRisposta && regole.Tipo is Tipo.NonCapito or Tipo.Altro)
            {
                (string tipo, float sicurezza)? k = null;
                try { k = Classificatore?.Invoke(detta); } catch { }
                var fiuto = k == null ? Tipo.NonCapito : Interprete.Capisci(detta, adessoOra, k.Value.tipo, k.Value.sicurezza).Tipo;
                if (fiuto == Tipo.Rifiuto && (!SenzaNomeAVoce || Interprete.SoloRisposta(risposta))) return Lascio();
                if (fiuto is not (Tipo.NonCapito or Tipo.Altro or Tipo.CancellaAppuntamento or Tipo.NuovoAppuntamento or Tipo.ImpegniDelGiorno or Tipo.NotaPassato or Tipo.Conferma or Tipo.Rifiuto))
                    return null;
            }
            // un nome che non c'e', detto senza "Ghiotto" (la TV, gente in casa, un nome capito male): non ci parla sopra, la domanda resta
            if (SenzaNomeAVoce && !dinuovoNiente) return Resta(NonCapito());
            // la domanda resta aperta altre due volte: la richiede, oppure "Non trovo quell'appuntamento. Me lo ripeti?" (il nome
            // ridetto vale ancora come risposta); alla terza si lascia perdere, come per le altre domande
            if (++tentativi > 2) return dinuovoNiente ? null : r;
            return Resta(dinuovoNiente ? Richiedo() : r);
        };
        inAttesa = null;
        attesaTesto = quale; attesaQuale = quale;
        return new(FraseQuale, Scena.Ascolta);
    }

    /// <summary>Nella frase non c'e' il nome di un appuntamento: solo "l'appuntamento", "quello", articoli, giorni e numeri.</summary>
    static bool Generico(string testo) =>
        Regex.Replace(Testo.Normalizza(testo), @"\b(il|lo|la|l|i|gli|le|un|una|di|del|della|dello|dei|delle|dell|da|dal|dalle|a|al|alle|ad|per|mio|mia|ho|che|c e|ci e|e|quello|quella|appuntamento|impegno|cosa|cancell\w*|annull\w*|elimin\w*|togli\w*|disdici\w*|leva\w*|spost\w*|rimand\w*|anticip\w*|posticip\w*|cambi\w*|modific\w*|corregg\w*|oggi|domani|dopodomani|stasera|stamattina|lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica|prossim[oa]|mattina|pomeriggio|sera|stessa|ora|per favore|ghiotto|dal calendario|calendario|\d{1,2}([:.]\d{2})?)\b", " ").Trim().Length == 0;

    /// <summary>Piu' impegni nel giorno detto: li elenca e chiede quale cancellare (l'ora, il nome o "il primo").</summary>
    Risposta ChiediQualeCancellare(List<Appuntamento> l, DateOnly g, DateTime ora)
    {
        elencoMostrato = l; inAttesa = null;
        attesaTesto = risposta =>
        {
            var n = Testo.Normalizza(Interprete.SenzaAttivazione(risposta));
            if (Regex.IsMatch(n, @"^(no|niente|nessuno|nessuna|lascia stare|lascia perdere|annulla|basta|non importa)\b")) return ConAltro(new("Va bene, li lascio tutti."));
            if (RispostaTutti.IsMatch(n))
                return CancellaTutti(new Comando(Tipo.CancellaAppuntamento, "tutti", new DataTrovata(g.ToDateTime(TimeOnly.MinValue), false, true, "", null)), adesso());
            var r = CancellaUno(risposta, g, adesso());
            return r.Scena == Scena.Confuso ? null : r;
        };
        var elenco = Frasi.Elenco(l.Select(a => $"{Frasi.Ora(a.Inizio)} {Frasi.Breve(a.Titolo)}"));
        return new($"{Frasi.Maiuscola(Frasi.Giorno(g, ora))} hai {l.Count} impegni: {elenco}. Quale cancello? Dimmi l'ora o il nome.", Scena.Ascolta, Calendario: g);
    }

    /// <summary>"sposta tutti gli appuntamenti di domani a giovedi'": stessa ora, altro giorno.</summary>
    Risposta? SpostaTutti(Comando c, DateTime ora, DataTrovata? giornoScelto = null)
    {
        var n = Testo.Normalizza(Interprete.SenzaAttivazione(c.Testo));
        if (!Regex.IsMatch(n, @"\b(tutti|tutte|tutto|entrambi|tutti e due)\b")) return null;
        var m = Regex.Match(n, @"^(.*)\s(?:a|al|ad|per|all|alla)\s(.+)$");
        if (!m.Success) return null;
        var da = DataOra.Trova(m.Groups[1].Value, ora); var a = giornoScelto ?? DataOra.Trova(m.Groups[2].Value, ora);
        if (da is not { HaData: true } || a is not { HaData: true } || da.Quando.Date == a.Quando.Date) return null;
        var lista = arch.DelGiorno(DateOnly.FromDateTime(da.Quando)).Where(x => x.Inizio >= ora).OrderBy(x => x.Inizio).ToList();
        var giornoDa = Frasi.Giorno(DateOnly.FromDateTime(da.Quando), ora); var giornoA = Frasi.Giorno(DateOnly.FromDateTime(a.Quando), ora);
        if (lista.Count == 0) return ConAltro(new($"{Frasi.Maiuscola(giornoDa)} non hai impegni da spostare."));
        // "a lunedi' 22" e il 22 e' martedi': prima si chiede quale dei due giorni, come quando se ne sposta uno solo
        if (ChiediQualeGiorno(a with { HaOra = false }, ora, scelta => SpostaTutti(c, adesso(), scelta) ?? ConAltro(new("Va bene, li lascio dove sono.")), "Va bene, li lascio dove sono.") is Risposta qualeGiorno)
            return qualeGiorno;
        attesaTesto = null;
        inAttesa = si =>
        {
            if (!si) return ConAltro(new("Va bene, li lascio dove sono."));
            var giorni = (a.Quando.Date - da.Quando.Date).Days;
            foreach (var x in lista) { x.Inizio = x.Inizio.AddDays(giorni); if (x.Fine is DateTime f) x.Fine = f.AddDays(giorni); x.Avvisato = false; x.Confermato = false; arch.Salva(x); }
            CalendarioCambiato?.Invoke();
            return ConAltro(new($"Fatto, li ho spostati a {giornoA}.", Calendario: DateOnly.FromDateTime(a.Quando), CalendarioModificato: true));
        };
        var quanti = lista.Count == 1 ? "l'impegno" : $"i {lista.Count} impegni";
        return new($"Sposto {quanti} di {giornoDa} a {giornoA}, alla stessa ora?", Calendario: DateOnly.FromDateTime(da.Quando));
    }

    Risposta? DueDaCancellare(string testo, DateTime ora)
    {
        var parti = Regex.Split(Testo.Normalizza(testo).Trim(), @"\s+(?:e|ed|e anche|e poi)\s+");
        if (parti.Length != 2 || parti.Any(p => Interprete.Pulisci(p).Length < 3)) return null;
        var lista = arch.Tra(ora.AddHours(-1), ora.AddYears(2));
        Appuntamento? Uno(string p)
        {
            var arg = Interprete.Pulisci(p);
            var r = Memoria.Cerca(arg, lista.Select(a => new Ricordo(a.Titolo, a.Inizio, "app", 0, a)), 0.34).Select(x => (Appuntamento)x.Origine!).ToList();
            if (r.Count == 0) r = PerParola(arg, lista);
            r = r.Where(a => Compatibile(arg, a.Titolo)).ToList();
            return r.Count == 1 ? r[0] : null;
        }
        var a1 = Uno(parti[0]); var a2 = Uno(parti[1]);
        if (a1 == null || a2 == null || a1.Id == a2.Id) return null;
        attesaTesto = null;
        inAttesa = si =>
        {
            if (!si) return ConAltro(new("Va bene, li lascio."));
            foreach (var a in new[] { a1, a2 }) { a.Cancellato = true; arch.Salva(a); }
            CalendarioCambiato?.Invoke();
            return ConAltro(new("Fatto, li ho cancellati tutti e due.", Calendario: DateOnly.FromDateTime(a1.Inizio), CalendarioModificato: true));
        };
        return new($"Cancello {Frasi.ConArticolo(a1.Titolo)} di {Frasi.Quando(a1.Inizio, ora)} e {Frasi.ConArticolo(a2.Titolo)} di {Frasi.Quando(a2.Inizio, ora)}?", Calendario: DateOnly.FromDateTime(a1.Inizio));
    }

    Risposta ChiediCancellaUno(Appuntamento a, DateTime ora)
    {
        // un impegno che si ripete (e si ripete ancora dopo questa volta): "Solo questo o tutte le volte?"
        if (arch.SerieDi(a) is Serie siRipete) return ChiediCancellaSerie(a, siRipete, ora);
        attesaTesto = null;
        inAttesa = si =>
        {
            if (!si) return ConAltro(new("Va bene, lo lascio."));
            a.Cancellato = true; arch.Salva(a); CalendarioCambiato?.Invoke();
            return ConAltro(new("Fatto, l'ho cancellato.", Calendario: DateOnly.FromDateTime(a.Inizio), CalendarioModificato: true));
        };
        attesaCancella = inAttesa; daCancellare = a;
        return new($"Cancello {Frasi.ConArticolo(a.Titolo)} di {Frasi.Quando(a.Inizio, ora)}?", Calendario: DateOnly.FromDateTime(a.Inizio), Evidenzia: a.Id);
    }

    Func<bool, Risposta>? attesaCancella; Appuntamento? daCancellare;     // il "Cancello ...?" in sospeso e di quale appuntamento parla

    // ("annulla" da solo no: vuol dire "lascia stare", annulla la domanda)
    const string VerbiCancella = @"cancell\w*|elimin\w*|togli\w*|toglier\w*|disdi\w*|leva|levalo|levala|levare";
    /// <summary>La risposta a "Cancello il dentista di domani alle 10?" che ripete le parole della domanda:
    /// "si' cancella il dentista (di domani)", "cancella", "cancellalo pure" = si'; "no non cancellare", "non cancellarlo" = no.
    /// Vale solo se, tolti si'/no e il verbo, restano soltanto parole della domanda stessa (lo stesso appuntamento, o nessuno):
    /// con un altro nome o un altro giorno ("cancella la farmacia", "quello di venerdi'") decidono le altre regole (null).</summary>
    /// <summary>La frase senza il nome, in minuscolo, senza accenti ne' punteggiatura.</summary>
    static string Piatta(string frase) => Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SoloSenzaNome(frase)), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
    const string SiDavanti = @"(?:(?:si|ok|okay|va bene|certo|dai|allora|esatto|giusto|eh|ah|e)\s+)*";

    /// <summary>"Ti serve altro?" -> "mi serve altro", "si' mi serve un'altra cosa", "ho bisogno di una cosa": un si' detto in prima persona.</summary>
    static readonly Regex SiServeAltro = new("^" + SiDavanti + @"(?:mi serv\w+|mi occorre|mi occorrerebbe|ho bisogno di|avrei bisogno di|ho ancora bisogno di|vorrei|volevo)\s+(?:ancora\s+)?(?:altro|un altra cosa|una altra cosa|un altra|una cosa|qualcosa|qualcos altro|qualcosa d altro|altre cose|due cose)(?: ancora)?$");
    /// <summary>Con "Ti serve altro?" aperta la frase e' un si' in prima persona ("mi serve altro"): non e' la coda della sua voce.</summary>
    public bool SiAServeAltro(string frase) => chiestoAltro && inAttesa == null && attesaTesto == null && SiServeAltro.IsMatch(Piatta(frase));

    Func<bool, Risposta>? attesaMese; string meseChiesto = "";      // la domanda aperta e' "Vuoi sapere gli appuntamenti di <mese>?"
    /// <summary>"Vuoi sapere gli appuntamenti di dicembre?" -> "si' voglio sapere gli appuntamenti di dicembre", "si' di dicembre",
    /// "si' gli appuntamenti", "voglio sapere gli appuntamenti di dicembre": ripete le parole della domanda, e' un si'.
    /// Deve esserci un si' o un verbo in prima persona (la domanda risentita tale e quale non vale), e niente di nuovo (un altro mese).</summary>
    bool? RispostaAlMese(string frase)
    {
        if (inAttesa == null || !ReferenceEquals(inAttesa, attesaMese) || PromemoriaAttivo) return null;
        var n = Piatta(frase);
        if (!Regex.IsMatch(n, @"^(?:(?:eh|ah|e|allora|dai)\s+)*(?:si|ok|okay|va bene|certo|esatto|giusto|voglio|vorrei|volevo|dimmi|dimmeli|dammi|fammi)\b")) return null;
        var resto = Regex.Replace(n, @"\b(si|ok|okay|va bene|certo|esatto|giusto|eh|ah|e|allora|dai|voglio|vorrei|volevo|sapere|sentire|vedere|conoscere|dimmi|dimmeli|dammi|fammi|gli|i|le|miei|mie|tutti|quelli|appuntamenti|appuntamento|impegni|di|del|mese|per|a|in|grazie|per favore|" + meseChiesto + @")\b", " ").Trim();
        if (resto.Length > 0) return null;
        // un si' da solo lo trattano le solite regole: qui serve una parola della domanda
        return Regex.IsMatch(n, @"\b(voglio|vorrei|volevo|sapere|dimmi|dimmeli|appuntament\w*|impegn\w*|" + meseChiesto + @")\b") ? true : null;
    }

    Func<bool, Risposta>? attesaSposta;           // la proposta in sospeso e' "Sposto il dentista a ...?"
    /// <summary>Tolte le parole di una data, quello che resta della risposta sono solo parole della sua domanda ("dal notaio",
    /// "a", "giusto") o un impegno detto in prima persona ("devo andare"): niente di nuovo.</summary>
    bool RestoSuo(string? resto)
    {
        if (ultimaDetta == null) return false;
        var sue = new HashSet<string>(MentreParla.Parole(ultimaDetta.Testo));
        return MentreParla.Parole(resto ?? "").All(w => sue.Contains(w) || w is "a" or "al" or "alla" or "per" or "il" or "lo" or "la" or "di" or "giusto" or "esatto" or "si" or "devo" or "ho" or "vado" or "andare" or "pure");
    }

    bool? RispostaACancello(string frase)
    {
        if (EcoForte || ultimaDetta == null) return null;
        var n = Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SoloSenzaNome(frase)), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
        var no = Regex.Match(n, $@"^(?:(?:no|nono|ma no|ma|allora)\s+)*non\s+(?:lo\s+|la\s+|li\s+|le\s+)?(?:devi\s+|voglio\s+|voglio che tu (?:lo|la)\s+)?(?:{VerbiCancella})\b(.*)$");
        var si = no.Success ? Match.Empty : Regex.Match(n, $@"^((?:(?:si|ok|okay|va bene|certo|dai|allora|esatto|giusto)\s+)*)(?:(?:puoi|devi|voglio)\s+)?({VerbiCancella})\b(.*)$");
        if (!no.Success && !si.Success) return null;
        // senza un si' davanti deve essere un ordine ("cancella", "cancellalo"): "cancello ..." da solo e' la sua domanda risentita
        if (si.Success && si.Groups[1].Value.Length == 0 && si.Groups[2].Value == "cancello") return null;
        var sue = new HashSet<string>(Testo.Normalizza(ultimaDetta.Testo).Split(new[] { ' ', '?', '.', ',', ':', '\'' }, StringSplitOptions.RemoveEmptyEntries));
        var resto = (no.Success ? no.Groups[1].Value : si.Groups[3].Value).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => !Regex.IsMatch(w, @"^(il|lo|la|l|i|gli|le|un|una|uno|di|del|della|dello|dell|da|dal|dalla|dallo|a|al|alla|allo|alle|all|con|per|pure|si|no|niente|nulla|tutto|grazie|quello|quella|appuntamento|impegno|per favore|favore|subito|adesso|ora)$"))
            .ToList();
        // un pezzo della sua domanda risentito ("cancella il dentista di domani" = "Cancello il dentista di domani..."): senza un
        // si'/no davanti vale solo il verbo da solo ("cancella", "cancellalo pure"), che lui non ha detto cosi'
        if ((PezzoEco || ForseEco) && si.Success && si.Groups[1].Value.Length == 0 && resto.Count > 0) return null;
        return resto.All(sue.Contains) ? si.Success : null;
    }

    /// <summary>"Cancello la visita al dentista...?" -> "la farmacia", "no, la farmacia", "no quello della farmacia": la risposta
    /// e' il nome di un ALTRO appuntamento che c'e' (tutte le parole devono essere sue): la domanda si rifa' per quello.</summary>
    Appuntamento? AltroDaCancellare(string frase, DateTime ora)
    {
        if (daCancellare is not { } a) return null;
        var n = Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SoloSenzaNome(frase)), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
        n = Regex.Replace(n, @"^(?:(?:no|nono|anzi|invece|scusa|aspetta|cioe|volevo dire|intendevo|dicevo|ho detto|non quello|non quella|ma|e)\s+)+", "");
        n = Regex.Replace(n, @"^(?:(?:cancella|cancellami|elimina|eliminami|togli|toglimi|annulla|disdici|leva|levami)\s+)?(?:(?:quello|quella|l appuntamento|l impegno)\s+)?", "");
        var parole = n.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                      .Where(w => !Regex.IsMatch(w, @"^(il|lo|la|l|i|gli|le|un|una|uno|di|del|della|dello|dell|dei|delle|da|dal|dalla|dallo|dall|a|al|alla|allo|all|in|con|col|per|mio|mia)$")).ToList();
        if (parole.Count == 0 || parole.Count > 4 || !parole.Any(w => w.Length >= 4)) return null;
        var altri = arch.Tra(ora.AddHours(-1), ora.AddYears(2)).Where(x => !x.Cancellato && x.Id != a.Id).OrderBy(x => x.Inizio).ToList();
        bool Sua(string w, Appuntamento x) => Testo.Normalizza(x.Titolo).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Any(t => t == w || w.Length >= 5 && t.Length >= 5 && Testo.Distanza(w, t) <= 1);
        var trovato = altri.FirstOrDefault(x => parole.All(w => Sua(w, x)));
        // le stesse parole stanno anche in quello gia' proposto ("la visita"): non e' un altro
        if (trovato == null || parole.All(w => Sua(w, a))) return null;
        return trovato;
    }

    /// <summary>"Cancello il dentista di mercoledi' 23...?" -> "no, quello di domani", "quello delle 16", "quello di venerdi' alle 10":
    /// l'appuntamento con lo stesso nome in quel giorno o a quell'ora (o l'unico che c'e' li'). null = la frase non dice questo.</summary>
    Appuntamento? QuelloDi(string frase, DateTime ora)
    {
        if (daCancellare is not { } a) return null;
        var n = Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SoloSenzaNome(frase)), @"[^a-z0-9:. ]+", " "), @"\s+", " ").Trim();
        n = Regex.Replace(n, @"^(?:(?:no|nono|anzi|invece|scusa|aspetta|cioe|volevo dire|intendevo|dicevo|ho detto|non quello|non quella|ma|e)\s+)+", "");
        var m = Regex.Match(n, @"^(?:(?:cancella|cancellami|elimina|togli|annulla|disdici|leva)\s+)?(?:quello|quella|l appuntamento|l impegno)\s+(?<p>di|del|della|delle|dell|alle)\s+(?<q>.+)$");
        if (!m.Success) return null;
        // ("quella del 28", "quello del 3 gennaio": il giorno detto col numero)
        var quando = (m.Groups["p"].Value is "delle" or "dell" or "della" or "alle" ? "alle " : m.Groups["p"].Value == "del" && Regex.IsMatch(m.Groups["q"].Value, @"^\d{1,2}(?: |$)") ? "il " : "") + m.Groups["q"].Value;
        if (DataOra.Trova(quando, ora) is not { } t || !(t.HaData || t.HaOra) || Interprete.Pulisci(t.Resto ?? "").Length > 0) return null;
        bool Li(Appuntamento x) => (!t.HaData || x.Inizio.Date == t.Quando.Date)
            && (!t.HaOra || x.Inizio.TimeOfDay == t.Quando.TimeOfDay || x.Inizio.Minute == t.Quando.Minute && x.Inizio.Hour % 12 == t.Quando.Hour % 12);
        var futuri = arch.Tra(ora.AddHours(-1), ora.AddYears(2)).Where(x => !x.Cancellato).OrderBy(x => x.Inizio).ToList();
        var stessoNome = futuri.Where(x => Testo.Normalizza(x.Titolo) == Testo.Normalizza(a.Titolo) && Li(x)).ToList();
        if (stessoNome.Count > 0) return stessoNome[0];
        return futuri.Where(Li).ToList() is { Count: 1 } unico ? unico[0] : null;
    }

    Risposta Cancella(Comando c, DateTime ora)
    {
        // "cancella la ginnastica tutte le volte", "... di ogni lunedì", "cancella solo la ginnastica di lunedì": la portata detta
        // gia' nel comando vale per un impegno che si ripete (e "tutte le volte" non sono "tutti gli impegni" di un giorno)
        if (portataDetta == null && PortataNelComando(c.Testo) is bool portata && SenzaPortata(Interprete.SenzaAttivazione(c.Testo)) is { Length: > 0 } senzaPortata)
        {
            portataDetta = portata;
            // ("... di tutti i venerdì": di una cosa che cade anche in altri giorni della settimana si tolgono solo i venerdi')
            tuttiIGiorniDetto = portata && TuttiIGiorni.IsMatch(Piatta(c.Testo));
            giornoDetto = tuttiIGiorniDetto ? GiornoDiTutti(Piatta(c.Testo)) : null;
            try { return Cancella(c with { Testo = senzaPortata, Data = DataOra.Trova(senzaPortata, ora) }, ora); }
            finally { portataDetta = null; tuttiIGiorniDetto = false; giornoDetto = null; }
        }
        var n = Testo.Normalizza(c.Testo);
        // "cancellali" / "eliminali tutti" subito dopo l'elenco degli impegni: sono quelli appena detti
        bool plurale = Regex.IsMatch(n, @"\b(cancella|annulla|elimina|disdici|togli|leva)(l[ie]|meli|mele)\b|\btogliel[ie]\b");
        bool singolare = !plurale && Regex.IsMatch(n, @"\b(cancella|annulla|elimina|disdici|togli|leva)(l[oa]|melo|mela)\b|\btogliel[oa]\b");
        // "cancellalo" subito dopo averne parlato ("segna il parrucchiere..." -> "cancellalo"): proprio quello
        if (singolare && c.Data?.HaData != true && Riferito(ora) is { } rif
            && Regex.Replace(n, @"\b(si|ok|no|allora|anzi|ghiotto|ehi|cancella(lo|la|melo|mela)|annulla(lo|la)|elimina(lo|la)|disdici(lo|la)|togli(lo|la|elo|ela)|leva(lo|la)|pure|subito|per favore)\b", " ").Trim().Length == 0)
            return ChiediCancellaUno(rif, ora);
        if ((plurale || singolare) && c.Data?.HaData != true && elencoMostrato is { Count: > 0 } em)
        {
            var vivi = em.Where(a => arch.PerId(a.Id) is { Cancellato: false }).ToList();
            if (vivi.Count == 1) return ChiediCancellaUno(vivi[0], ora);
            var giorni = vivi.Select(a => a.Inizio.Date).Distinct().ToList();
            if (plurale && giorni.Count == 1)
                return CancellaTutti(c with { Data = new DataTrovata(giorni[0], false, true, "", null) }, ora);
        }
        // "cancella gli appuntamenti di domani": il plurale con un giorno vuol dire tutti quelli del giorno
        if ((plurale || Regex.IsMatch(n, @"\b(gli appuntamenti|gli impegni|i miei impegni|i miei appuntamenti|appuntamenti|impegni)\b")) && c.Data?.HaData == true)
            return CancellaTutti(c, ora);
        if (Tutti.IsMatch(n) && !Regex.IsMatch(n, @"\b(solo|soltanto)\b")) return CancellaTutti(c, ora);
        var testo = Regex.Replace(Interprete.SenzaAttivazione(c.Testo), @"(?i)\b(cancella(mi|lo|la)?|cancello|annulla|annullo|togli(mi)?|elimina|elimino|disdici|levami|dal calendario)\b|^\W*(si|sì|ok)\b", " ");
        // "cancella il dentista e la farmacia": due appuntamenti in una frase
        if (DueDaCancellare(testo, ora) is Risposta due) return due;
        return CancellaUno(testo, null, ora);
    }

    /// <summary>"il dentista me l'hanno rimandato", "l'appuntamento dal dentista e' saltato, toglilo": la frase intera
    /// somiglia poco al titolo; si prova parola per parola (solo parole vere, non i verbi del comando) e vale solo se
    /// le parole che somigliano portano tutte allo stesso appuntamento.</summary>
    static List<Appuntamento> PerParola(string testo, List<Appuntamento> lista)
    {
        var parole = Testo.Normalizza(testo).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w.Length >= 4 && !Regex.IsMatch(w, @"^(appuntament\w*|impegn\w*|spost\w*|rimand\w*|anticip\w*|posticip\w*|cancell\w*|annull\w*|togli\w*|elimin\w*|saltat\w*|hanno|stato|stata|sono|della|dello|delle|degli|alle|dalle|nella|quello|quella|calendario|agenda|domani|oggi|dopodomani|lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica|prossim\w*|invece|anche|ancora|adesso|perche|visto|detto|fatto|fare|andare|devo|vado|piu)$"));
        var trovati = new List<Appuntamento>();
        foreach (var w in parole)
            foreach (var r in Memoria.Cerca(w, lista.Select(a => new Ricordo(a.Titolo, a.Inizio, "app", 0, a)), 0.5))
                if (!trovati.Contains((Appuntamento)r.Origine!)) trovati.Add((Appuntamento)r.Origine!);
        if (trovati.Count == 0)
        {   // "il dendista" (sentito storto): una parola lunga quasi uguale a una del titolo
            foreach (var w in parole.Where(w => w.Length >= 6 && !Generiche.IsMatch(w)))
                foreach (var a in lista)
                    if (Testo.Normalizza(a.Titolo).Split(' ').Any(x => x.Length >= 6 && Testo.Distanza(w, x) <= (w.Length >= 8 ? 2 : 1)) && !trovati.Contains(a))
                        trovati.Add(a);
        }
        return trovati.Select(a => a.Titolo).Distinct().Count() == 1 ? trovati : new();
    }

    /// <summary>"la visita oculistica" NON e' "la visita al dentista": se la richiesta ha una parola che distingue
    /// (oculistica, cardiologo, banca...) il titolo deve averla (anche detta un po' storta).</summary>
    static bool Compatibile(string richiesta, string titolo)
    {
        var tw = Testo.Normalizza(titolo).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var forti = Testo.Normalizza(richiesta).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w.Length >= 5 && !Generiche.IsMatch(w)).ToList();
        if (forti.Count == 0) return true;
        return forti.Any(w => tw.Any(x => x.Length >= 4 && (x[..4] == w[..4] || Testo.Distanza(w, x) <= 2)));
    }
    static readonly Regex Generiche = new(@"^(visita|visite|appuntament\w*|impegn\w*|controll\w*|esame|esami|dottor\w*|medic\w*|studio|quello|quella|quelli|adesso|spost\w*|rimand\w*|anticip\w*|posticip\w*|cambia\w*|cancell\w*|annull\w*|elimin\w*|saltat\w*|stata|stato|hanno|detto|detta|sono|della|dello|delle|degli|alle|dalle|nella|calendario|agenda|domani|oggi|dopodomani|lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica|prossim\w*|invece|anche|ancora|perche|fatto|fare|andare|devo|vado|mattina|pomeriggio|sera|settimana|mezza|mezzogiorno|quarto|undici|dodici|tredici|quattordici|quindici|sedici|diciassette|diciotto|diciannove|venti|nuovo|nuova|primo|prima|ultimo|ultima|tutto|tutti|quella|piace|favore|ghiotto|spostalo|spostala|spostami|mettilo|mettila|segnalo)$");

    Risposta Sposta(Comando c, DateTime ora)
    {
        // "sposta la ginnastica alle 10 tutte le volte", "sposta solo la ginnastica di lunedì a martedì": la portata detta gia' nel comando
        if (portataDetta == null && PortataNelComando(c.Testo) is bool portata && SenzaPortata(Interprete.SenzaAttivazione(c.Testo)) is { Length: > 0 } senzaPortata
            && Interprete.Capisci(senzaPortata, ora) is { Tipo: Tipo.SpostaAppuntamento } cs)
        {
            portataDetta = portata;
            try { return Sposta(cs, ora); }
            finally { portataDetta = null; }
        }
        if (SpostaTutti(c, ora) is Risposta tutti) return tutti;
        var futuri = arch.Tra(ora.AddHours(-1), ora.AddYears(2));
        var cand = Memoria.Cerca(c.Argomento ?? "", futuri.Select(a => new Ricordo(a.Titolo, a.Inizio, "app", 0, a)), 0.34)
                         .Select(r => (Appuntamento)r.Origine!).ToList();
        if (cand.Count == 0) cand = PerParola(c.Argomento ?? "", futuri);
        cand = cand.Where(a => Compatibile(c.Argomento ?? "", a.Titolo)).ToList();
        // "il secondo spostalo alle 18": la posizione nell'elenco appena detto
        if (Regex.Match(Testo.Normalizza(c.Testo), @"\b(prim|second|terz|quart|quint|ultim)[oa]\b") is { Success: true } posiz && elencoMostrato is { Count: > 0 } emp)
        {
            var i = posiz.Groups[1].Value == "ultim" ? emp.Count - 1 : Array.IndexOf(Ordinale, posiz.Groups[1].Value);
            if (i >= 0 && i < emp.Count && arch.PerId(emp[i].Id) is { Cancellato: false } scelto) cand = new() { scelto };
        }
        // "da domani a venerdi'", "dalle 12 alle 14", "di domani a dopodomani": la prima dice dov'e' adesso, la seconda dove va
        var tn = Testo.Normalizza(Interprete.SenzaAttivazione(c.Testo));
        var (origine, destinazione) = DaA(tn, ora);
        // "sposta l'appuntamento di venerdi' a sabato": senza nome, indicato col giorno
        if (cand.Count == 0 && origine is { HaData: true } && Generico(c.Argomento ?? ""))
        {
            var g0 = DateOnly.FromDateTime(origine.Quando);
            var delGiorno = arch.DelGiorno(g0).OrderBy(x => x.Inizio).ToList();
            if (origine.HaOra && delGiorno.Where(x => x.Inizio.TimeOfDay == origine.Quando.TimeOfDay).ToList() is { Count: > 0 } aQuellOra) delGiorno = aQuellOra;
            if (delGiorno.Count == 0) return ConAltro(new($"{Frasi.Maiuscola(Frasi.Giorno(g0, ora))} non hai impegni da spostare.", Calendario: g0));
            if (delGiorno.Count > 1)
            {
                elencoMostrato = delGiorno; inAttesa = null;
                attesaTesto = risposta =>
                {
                    var nr = Testo.Normalizza(Interprete.SenzaAttivazione(risposta));
                    if (Regex.IsMatch(nr, @"^(no|niente|nessuno|nessuna|lascia stare|lascia perdere|annulla|basta|non importa)\b")) return ConAltro(new("Va bene, li lascio dove sono."));
                    Appuntamento? scelto = null;
                    if (Regex.Match(nr, @"\b(prim|second|terz|quart|quint|ultim)[oa]\b") is { Success: true } po)
                    {
                        var i = po.Groups[1].Value == "ultim" ? delGiorno.Count - 1 : Array.IndexOf(Ordinale, po.Groups[1].Value);
                        if (i >= 0 && i < delGiorno.Count) scelto = delGiorno[i];
                    }
                    var perOra = Regex.Replace(nr, @"\b(?:quello|quella)?\s*(?:delle|dell|della)\s+(?=\d|una\b|mezzogiorno)", " alle ");
                    if (scelto == null && DataOra.Trova(perOra, adesso()) is { HaOra: true } to)
                        scelto = delGiorno.FirstOrDefault(x => x.Inizio.TimeOfDay == to.Quando.TimeOfDay) ?? delGiorno.FirstOrDefault(x => x.Inizio.Hour % 12 == to.Quando.Hour % 12);
                    if (scelto == null)
                    {
                        var perNome = Memoria.Cerca(nr, delGiorno.Select(x => new Ricordo(x.Titolo, x.Inizio, "app", 0, x)), 0.34).Select(x => (Appuntamento)x.Origine!).ToList();
                        if (perNome.Count == 0) perNome = PerParola(nr, delGiorno);
                        scelto = perNome.FirstOrDefault(x => Compatibile(nr, x.Titolo));
                    }
                    return scelto == null ? null : SpostaA(scelto, destinazione, adesso());
                };
                var elenco = Frasi.Elenco(delGiorno.Select(x => $"{Frasi.Ora(x.Inizio)} {Frasi.Breve(x.Titolo)}"));
                return new($"{Frasi.Maiuscola(Frasi.Giorno(g0, ora))} hai {delGiorno.Count} impegni: {elenco}. Quale sposto? Dimmi l'ora o il nome.", Scena.Ascolta, Calendario: g0);
            }
            cand = delGiorno;
        }
        // "sposta l'appuntamento delle 12 alle 13", "quello delle 12 spostalo alle 13": senza nome, indicato con l'ora
        if (cand.Count == 0
            && Regex.Match(tn, @"\b(?:quello|quella|l appuntamento|appuntamento|l impegno|impegno) (?:delle|dell|della|di) ((?:ore )?(?:\d{1,2}(?:[:.]\d{2})?|[a-z]+)(?: e (?:mezza|mezzo|un quarto|tre quarti|\d{1,2}))?)(?= |$)") is { Success: true } perOra
            && DataOra.Trova("alle " + perOra.Groups[1].Value, ora) is { HaOra: true, HaData: false } oraOrigine
            && Generico(Regex.Replace(Testo.Normalizza(c.Argomento ?? ""), $@"\b{Regex.Escape(perOra.Groups[1].Value)}\b", " ")))
        {
            var aQuellOra = futuri.Where(x => !x.Cancellato && x.Inizio >= ora && x.Inizio.TimeOfDay == oraOrigine.Quando.TimeOfDay).OrderBy(x => x.Inizio).ToList();
            if (aQuellOra.Count == 0) aQuellOra = futuri.Where(x => !x.Cancellato && x.Inizio >= ora && x.Inizio.Minute == oraOrigine.Quando.Minute && x.Inizio.Hour % 12 == oraOrigine.Quando.Hour % 12).OrderBy(x => x.Inizio).ToList();
            if (aQuellOra.Count == 0) return ConAltro(new($"Non trovo nessun appuntamento {Frasi.Ora(oraOrigine.Quando)}."));
            // il primo che viene (se ce n'e' piu' d'uno a quell'ora in giorni diversi, la domanda "Sposto ...?" dice quale)
            var quello = aQuellOra[0];
            cand = new() { quello };
            // la destinazione e' quello che viene dopo l'ora che lo indica ("... delle 12 alle 13", "... delle 12 a venerdi'")
            var dopo = tn[(perOra.Index + perOra.Length)..].Trim();
            dopo = Regex.Replace(dopo, @"^(?:(?:spostal[oa]|mettil[oa]|rimandal[oa]|anticipal[oa]|posticipal[oa]|sposta|metti|rimanda|anticipa|posticipa)\s+)", "");
            origine = new DataTrovata(quello.Inizio, true, true, "", null);
            destinazione = dopo.Length > 0 && DataOra.Trova(Regex.Replace(Regex.Replace(dopo, @"^(?:a|ad|per) (?=\w)", ""), @"^(?:al|per il) (?=\d)", "il "), ora) is { } dd0 && (dd0.HaData || dd0.HaOra) ? dd0 : null;
            if (destinazione == null) return SpostaA(quello, null, ora);
        }
        // "spostalo a venerdi'" senza dire cosa: quello appena segnato, o l'unico appena detto
        if (cand.Count == 0 && Regex.IsMatch(Testo.Normalizza(c.Argomento ?? ""), @"^(lo|la|l|quello|quella|appuntamento|impegno|l appuntamento|l impegno)?$"))
        {
            if (Riferito(ora) is { } rfv) cand = new() { rfv };
            else if (ultimoCreato is { } u && ora - ultimoCreatoAlle < TimeSpan.FromMinutes(15) && arch.PerId(u.Id) is { Cancellato: false } uv) cand = new() { uv };
            else if (elencoMostrato is { Count: 1 } em && arch.PerId(em[0].Id) is { Cancellato: false } ev) cand = new() { ev };
        }
        if (cand.Count == 0)
        {   // "metti il bollo auto sabato alle 4", "domani alle quattro meno un quarto la cena": il classificatore dice
            // "sposta" ma non c'e' niente da spostare e non si parla di spostare: e' un appuntamento nuovo
            if (!Regex.IsMatch(Testo.Normalizza(c.Testo), @"\b(spost\w*|rimand\w*|anticip\w*|posticip\w*|cambia\w*|invece)\b")
                && Interprete.Capisci(c.Testo, ora) is { Tipo: Tipo.NuovoAppuntamento } daCreare)
                return NuovoAppuntamento(daCreare, ora);
            // "la visita oculistica e' stata spostata a martedi'" ma in calendario non c'e': si offre di segnarla
            var cosa = Interprete.Pulisci(Regex.Replace(Testo.Normalizza(c.Argomento ?? ""), @"\b(e stat[oa]|stat[oa]|spostat[oa]|cambiat[oa]|rimandat[oa]|anticipat[oa]|mi ha|mi hanno|hanno|ha|adesso|ora|e|l appuntamento|appuntamento)\b", " "));
            // (mai un appuntamento che si chiama come un'ora o con una parola qualunque: "la delle 12", "l'appuntamento")
            if (cosa.Length > 2 && !Generico(cosa) && !Regex.IsMatch(cosa, @"\b(prim|second|terz|quart|quint|ultim)[oa]\b") && c.Data is { } nd && (nd.HaData || nd.HaOra))
            {
                var daSegnare = new Comando(Tipo.NuovoAppuntamento, c.Testo, new DataTrovata(nd.HaData ? nd.Quando : ora.Date.Add(nd.Quando.TimeOfDay), nd.HaOra, true, cosa, null)
                                                                                       { OraIncerta = nd.OraIncerta, NomeENumero = nd.NomeENumero }, Argomento: cosa);
                if (!nd.HaData && daSegnare.Data!.Quando <= ora) daSegnare = daSegnare with { Data = daSegnare.Data with { Quando = daSegnare.Data.Quando.AddDays(1) } };
                // questa domanda ripete gia' la cosa, il giorno e l'ora: il si' e' la conferma, e si segna (non si richiede anche "giusto?").
                // Il giorno o l'ora ancora da chiarire ("lunedi' 22", "alle 5") qui non si dicono: dopo il si' si chiedono, come
                // l'ora che manca, e alla fine si ripete tutto con "giusto?"
                bool giornoDubbio = DataOra.DueGiorni(daSegnare.Data!, ora) != null, oraDubbia = OraDaChiedere(daSegnare.Data!, ora);
                bool dettoTutto = nd.HaOra && !giornoDubbio && !oraDubbia;
                inAttesa = si => si ? NuovoAppuntamento(daSegnare, adesso(), confermato: dettoTutto) : ConAltro(new("Va bene, lascio stare."));
                if (giornoDubbio) return new($"Non trovo {Frasi.ConArticolo(cosa)} in calendario. Vuoi che lo segni?", Scena.Ascolta);
                var quando = nd.HaOra && !oraDubbia ? Frasi.Quando(daSegnare.Data!.Quando, ora) : Frasi.Giorno(DateOnly.FromDateTime(daSegnare.Data!.Quando), ora);
                return new($"Non trovo {Frasi.ConArticolo(cosa)} in calendario. Vuoi che lo segni per {quando}?", Scena.Ascolta);
            }
            return new("Non trovo quell'appuntamento. Me lo ripeti?", Scena.Confuso);
        }
        var d = c.Data;
        // "da domani a venerdi'": vale solo se l'appuntamento sta davvero dove dice la prima ("da domani")
        if (origine != null && destinazione != null
            && cand.Where(x => (!origine.HaData || x.Inizio.Date == origine.Quando.Date) && (!origine.HaOra || x.Inizio.TimeOfDay == origine.Quando.TimeOfDay)).ToList() is { Count: > 0 } laDove)
        {
            cand = laDove; d = destinazione;
            // "la pastiglia di oggi alle 8": il giorno della volta e' stato detto, l'ora nuova e' per QUEL giorno
            if (origine.HaData && destinazione is { HaData: false, HaOra: true }) d = destinazione with { Quando = origine.Quando.Date + destinazione.Quando.TimeOfDay, HaData = true };
        }
        // "il dentista di domani spostalo a venerdi'": il giorno dopo il verbo e' quello nuovo, quello prima dice quale
        else if (Regex.Match(tn, @"^(.*?)\b(spost\w*|rimand\w*|anticip\w*|posticip\w*|mettil[oa]|mettimel[oa])\b(.*)$") is { Success: true } vm
            && vm.Groups[1].Value.Trim().Length > 0 && DataOra.Trova(vm.Groups[1].Value, ora) is { HaData: true } vecchio
            && DataOra.Trova(vm.Groups[3].Value, ora) is { } nuovoD && (nuovoD.HaData || nuovoD.HaOra))
        {
            d = nuovoD;
            var stessoGiorno = cand.Where(x => x.Inizio.Date == vecchio.Quando.Date).ToList();
            if (stessoGiorno.Count > 0)
            {
                cand = stessoGiorno;
                // (il giorno della volta e' stato detto: l'ora nuova da sola e' per quel giorno)
                if (nuovoD is { HaData: false, HaOra: true }) d = nuovoD with { Quando = vecchio.Quando.Date + nuovoD.Quando.TimeOfDay, HaData = true };
            }
        }
        // (di un impegno che si ripete, la prossima volta)
        var a = PiuVicino(cand);
        // "anticipa il dentista di un'ora", "posticipa il dentista di mezz'ora", "rimandalo di due giorni"
        if ((d == null || !(d.HaData || d.HaOra)) && Spostamento(c.Testo) is TimeSpan delta)
            d = new DataTrovata(a.Inizio + delta, true, true, "", null);
        return SpostaA(a, d, ora);
    }

    /// <summary>"da domani a venerdi'", "dalle 12 alle 14", "di domani alle 12 a venerdi' alle 3": dove sta adesso (dopo da/di)
    /// e dove deve andare (dopo a/alle). Niente = la frase non e' fatta cosi'.</summary>
    static (DataTrovata? da, DataTrovata? a) DaA(string tn, DateTime ora)
    {
        var tagli = Regex.Matches(tn, @" (a|ad|al|alle|per il|per le|per) ").Cast<Match>()
                         .OrderBy(m => m.Groups[1].Value == "alle" || m.Groups[1].Value == "per le" ? 1 : 0).ThenBy(m => m.Index);
        foreach (var taglio in tagli)
        {
            var sx = tn[..taglio.Index]; var dx = tn[(taglio.Index + taglio.Length)..];
            // l'origine comincia con da/di + un giorno o un numero (un giorno anche senza da/di), e arriva fino al taglio
            var inizio = Regex.Matches(sx, @"\b(?:(da|dal|dalle|di|del|della|delle) )?(?:(?:il|le|la) )?(\w+)").Cast<Match>()
                .LastOrDefault(m => Regex.IsMatch(m.Groups[2].Value, @"^(oggi|domani|dopodomani|stasera|stamattina|stanotte|lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica|mezzogiorno|mezzanotte)$")
                                    || m.Groups[1].Success && Testo.Numero(m.Groups[2].Value) != null && (m.Groups[1].Value == "dalle" || m.Groups[2].Value is not ("un" or "una" or "uno")));
            if (inizio == null) continue;
            if (DataOra.Trova(sx[inizio.Index..], ora) is not { } da || !(da.HaData || da.HaOra)) continue;
            var prefisso = taglio.Groups[1].Value switch { "alle" or "per le" => "alle ", "al" or "per il" => "il ", _ => "" };
            if (DataOra.Trova(prefisso + dx, ora) is not { } a || !(a.HaData || a.HaOra)) continue;
            return (da, a);
        }
        return (null, null);
    }

    /// <summary>Sposta l'appuntamento al giorno e/o all'ora detti (quello che manca resta com'era); senza una destinazione,
    /// o se e' gia' li', chiede "A quando sposto...?".</summary>
    Risposta SpostaA(Appuntamento a, DataTrovata? d, DateTime ora)
    {
        // un giorno che non esiste ("al 30 febbraio") o gia' passato ("a ieri"): non si sposta li', si richiede (come quando lo si segna)
        string premessa = "";
        if (d?.Inesistente is string nonCe) { premessa = $"Il {nonCe} non esiste. "; d = null; }
        if (d != null && (d.HaData || d.HaOra))
        {
            // l'ora detta senza mattina ne' sera che e' quella che l'appuntamento ha gia' ("a venerdi' alle 5", ed e' alle 17) non
            // e' un'ora nuova: resta la sua
            if (d.HaOra && d.OraIncerta && StessaOra(d, a.Inizio)) d = d with { Quando = d.Quando.Date + a.Inizio.TimeOfDay, OraIncerta = false };
            // solo l'ora nuova ("sposta la pastiglia alle 8") per un impegno che si ripete, e quell'ora nel giorno di questa volta
            // e' gia' passata: si parla della prima volta in cui l'ora nuova deve ancora venire (quella di oggi resta dov'e')
            if (d.HaOra && !d.HaData && a.Inizio.Date + d.Quando.TimeOfDay < ora.AddMinutes(-1) && arch.SerieDi(a) is Serie siRipete
                && VoltaConOraDaVenire(a, siRipete, d.Quando.TimeOfDay, ora) is Appuntamento dopo) a = dopo;
            var nuovo = d.HaData && d.HaOra ? d.Quando
                      : d.HaData ? d.Quando.Date.Add(a.Inizio.TimeOfDay)
                      : a.Inizio.Date.Add(d.Quando.TimeOfDay);
            // il giorno nuovo e l'ora nuova devono essere sicuri prima di "Sposto...?" (deciso dall'utente, come quando si segna):
            // "Lunedì 21 o martedì 22?", poi "Di mattina o di sera?" (il giorno o l'ora che non dice restano quelli dell'appuntamento)
            var dove = d with { Quando = nuovo, HaData = true, HaOra = true };
            if (DataOra.DueGiorni(dove, ora) != null || OraDaChiedere(dove, ora))
                return GiornoEOraSicuri(dove, ora, scelta => SpostaA(a, scelta, adesso()), "Va bene, lo lascio com'è.");
            if (nuovo < ora.AddMinutes(-1)) { premessa = "Mi sembra una data già passata. "; d = null; }
            else if (nuovo != a.Inizio) return ProponiSposta(a, nuovo, ora);
        }
        // nessuna destinazione, o la stessa di adesso (non c'e' niente da spostare: non si dice "Fatto!")
        bool giaLi = d != null && (d.HaData || d.HaOra);
        inAttesa = null; correggiAttesa = null;
        Func<string, Risposta?>? aQuando = null;
        aQuando = risposta =>
        {
            var t = DataOra.Trova(Interprete.SenzaCorrezione(Interprete.SenzaAttivazione(risposta)), adesso());
            return t != null && (t.HaData || t.HaOra) ? SpostaA(a, t, adesso()) : null;
        };
        attesaTesto = attesaQuando = aQuando;
        var domanda = $"{premessa}A quando sposto {Frasi.ConArticolo(a.Titolo)}?";
        return new(giaLi ? $"{domanda} Adesso è {Frasi.Quando(a.Inizio, ora)}." : domanda, Scena.Ascolta, Calendario: DateOnly.FromDateTime(a.Inizio), Evidenzia: a.Id);
    }

    Risposta ProponiSposta(Appuntamento a, DateTime nuovo, DateTime ora)
    {
        // un impegno che si ripete (e si ripete ancora dopo questa volta): "Solo questo o tutte le volte?"
        if (arch.SerieDi(a) is Serie siRipete) return ProponiSpostaSerie(a, siRipete, nuovo, ora);
        inAttesa = si =>
        {
            if (!si) return ConAltro(new("Va bene, lo lascio com'è."));
            a.Inizio = nuovo; a.Avvisato = false; a.Confermato = false; arch.Salva(a); CalendarioCambiato?.Invoke();
            return ConAltro(new($"Fatto! {Frasi.Maiuscola(Frasi.Quando(nuovo, ora))} {Frasi.Hai(a.Titolo)}.",
                                Calendario: DateOnly.FromDateTime(nuovo), Evidenzia: a.Id, CalendarioModificato: true));
        };
        // "Sposto...?" -> "no venerdi'", "anzi alle 11", "venerdi'": un altro giorno o un'altra ora, e si richiede
        attesaProposta = inAttesa; attesaSposta = inAttesa; propostaData = new DataTrovata(nuovo, true, true, "", null);
        correggiAttesa = resto =>
        {
            // "no, di mattina", "di sera": la stessa ora nell'altra meta' della giornata
            if (DataOra.SoloParte(resto) is string parte)
            {
                var altra = DataOra.ConParte(nuovo, parte);
                if (altra == nuovo) return null;
                inAttesa = null; correggiAttesa = null;
                return SpostaA(a, new DataTrovata(altra, true, true, "", null), adesso());
            }
            var t = DataOra.Trova(resto, adesso());
            if (t == null || !(t.HaData || t.HaOra) || Interprete.Pulisci(t.Resto ?? "").Length > 0) return null;
            inAttesa = null; correggiAttesa = null;
            // (l'ora ridetta senza mattina ne' sera che e' quella gia' proposta resta quella: non si richiede "Di mattina o di sera?")
            var q = t.HaData && t.HaOra ? t.Quando.Date + OraChiarita(t, nuovo) : t.HaData ? t.Quando.Date.Add(nuovo.TimeOfDay) : nuovo.Date.Add(OraChiarita(t, nuovo));
            return SpostaA(a, new DataTrovata(q, true, true, "", null) { OraIncerta = t.HaOra && t.OraIncerta && !StessaOra(t, nuovo), NomeENumero = t.HaData ? t.NomeENumero : null }, adesso());
        };
        return new($"Sposto {Frasi.ConArticolo(a.Titolo)} a {Frasi.Quando(nuovo, ora)}?", Calendario: DateOnly.FromDateTime(nuovo), Evidenzia: a.Id);
    }

    /// <summary>"di un'ora prima/dopo", "anticipa di mezz'ora", "posticipa di due giorni": di quanto e in che verso spostare.</summary>
    static TimeSpan? Spostamento(string testo)
    {
        var n = Testo.Normalizza(Interprete.SenzaAttivazione(testo));
        var m = Regex.Match(n, @"\bdi (un quarto di ora|tre quarti di ora|mezzora|mezza ora|(?:una|un|\d+|[a-z]+) (?:ore|ora|minuti|minuto|giorni|giorno|settimane|settimana)(?: e mezza| e mezzo)?)\b");
        if (!m.Success) return null;
        var q = m.Groups[1].Value;
        TimeSpan? t = q switch
        {
            "un quarto di ora" => TimeSpan.FromMinutes(15),
            "tre quarti di ora" => TimeSpan.FromMinutes(45),
            "mezzora" or "mezza ora" => TimeSpan.FromMinutes(30),
            _ => null,
        };
        if (t == null && Regex.Match(q, @"^(\w+) (\w+)( e mezz[ao])?$") is { Success: true } p
            && (p.Groups[1].Value is "un" or "una" ? 1 : Testo.Numero(p.Groups[1].Value)) is int k)
        {
            var u = p.Groups[2].Value;
            t = u.StartsWith("or") ? TimeSpan.FromMinutes(k * 60 + (p.Groups[3].Success ? 30 : 0))
              : u.StartsWith("minut") ? TimeSpan.FromMinutes(k)
              : u.StartsWith("giorn") ? TimeSpan.FromDays(k) : TimeSpan.FromDays(7 * k);
        }
        if (t == null) return null;
        if (Regex.IsMatch(n, @"\b(anticip\w*|prima|indietro)\b")) return -t;
        if (Regex.IsMatch(n, @"\b(posticip\w*|rimand\w*|dopo|piu tardi|avanti|ritard\w*|spost\w* in avanti)\b")) return t;
        // "sposta il dentista di un'ora": avanti
        if (Regex.IsMatch(n, @"\bspost\w*\b")) return t;
        return null;
    }

    // ---------------- promemoria ----------------
    /// <summary>Frase del promemoria, detta DOPO aver battuto sul vetro.</summary>
    public string TestoPromemoria(Appuntamento a) => TestoPromemoria(a, adesso());
    /// <summary>Come sara' la frase all'ora del promemoria (per prepararne la voce in anticipo).</summary>
    public string TestoPromemoria(Appuntamento a, DateTime quando)
    {
        var mancano = a.Inizio - quando;
        var tra = mancano.TotalMinutes < 2 ? "adesso" : "tra " + Testo.DurataParlata(TimeSpan.FromMinutes(Math.Round(mancano.TotalMinutes / 5) * 5 is var m && m > 0 ? m : 1));
        return $"Ricordati che {tra} {Frasi.Hai(a.Titolo)}!";
    }

    /// <summary>Mentre un promemoria bussa, una frase SENTITA senza il nome lo chiude solo se e' chiara:
    /// - un si' semplice ("sì", "sì sì", "sì grazie", "sì ho capito", "sì va bene"), "ho capito" / "capito", "ho fatto" / "fatto";
    /// - una frase che parla della cosa del promemoria (PROM-1): ci va ("ci vado", "adesso ci vado", "sto uscendo"), l'ha fatta
    ///   o la fa ("l'ho già presa", "l'ho presa", "già fatto", "la prendo subito"), lo sa ("lo so", "me lo ricordo",
    ///   "me ne ero dimenticato", "meno male che me l'hai detto"): vedi <see cref="HcCosa"/>.
    /// Tutta la frase deve essere un modo di dirlo (niente altro dentro: "sì ma dopo", "ho capito che non si può" no).
    /// Le parole generiche da sole ("va bene", "ok", "grazie", "certo", "perfetto", "a posto", "basta", "bravo") si sentono di
    /// continuo alla TV e nei discorsi in casa: senza il nome non bastano.</summary>
    public static bool ConfermaChiara(string frase)
    {
        var n = Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"^(.+?)(?:\W+\1)+\W*$", "$1");
        n = Regex.Replace(n, @"\b(capito|fatt[oaie]) tutto\b", "$1");     // "ho capito tutto", "ho fatto tutto"
        return HoCapito.IsMatch(n) && (Regex.IsMatch(n, @"\b(si|capito|fatt[oaie])\b") || DiceDellaCosa.IsMatch(n));
    }
    /// <summary>L'ultima frase era una parola generica sentita senza il nome mentre il promemoria bussava: non e' stata presa
    /// (Ascolta ha risposto null) e il promemoria va avanti. Serve al registro dell'app per dire perche' e' rimasto zitto.</summary>
    public bool ParolaGenericaIgnorata { get; private set; }

    // ---- "ho capito" mentre un promemoria bussa. Tutta la frase deve essere un modo di dirlo: qualche parola d'avvio, UNA frase
    // (una parola generica, oppure una frase che parla della cosa), al piu' due parole di coda. (Scritte come le lascia
    // Testo.Normalizza: senza accenti, "l'ho" = "la ho", "d'accordo" = "di accordo", "me n'ero" = "me ne ero".)
    const string HcPrima = @"si|ok|okay|va bene|certo|sicuro|di? ?accordo|perfetto|bene|capito|ho capito|ricevuto|gia|fatto|adesso|ora|allora|subito|grazie|grazie ghiotto|grazie mille|ah|eh|oh|ah ecco|ecco|tranquillo|stai tranquillo|non ti preoccupare|non preoccuparti|tra poco|fra poco|tra un po|fra un po|tra un attimo|fra un attimo";
    const string HcDopo = @"grazie|ghiotto|grazie ghiotto|grazie mille|adesso|subito|ora|gia|benissimo|lo stesso|tra poco|fra poco|tra un po|fra un po|tra un attimo|fra un attimo|prima|stamattina|poco fa|da poco";
    /// <summary>Le parole generiche: col nome o scritte chiudono il promemoria, sentite senza il nome no (tranne "sì" e "capito").</summary>
    const string HcGeneriche = @"si|ok|okay|va bene|certo|capito|ho capito|ricevuto|di? ?accordo|perfetto|meno male|menomale|e vero|hai ragione|giusto|non ti preoccupare|non preoccuparti|tranquillo|stai tranquillo|a posto|tutto a posto|stop|fermati|basta";
    // le cose che di solito si devono fare: il participio ("presa"), la prima persona ("prendo"), il gerundio ("prendendo")
    const string HcFatta = @"(?:fatt|pres|chiamat|telefonat|sentit|pagat|comprat|mandat|spedit|spent|portat|ritirat|mess|misurat|prenotat)[oaie]";
    const string HcFa = @"(?:faccio|prendo|chiamo|pago|compro|mando|spedisco|spengo|porto|ritiro|metto|misuro|prenoto)";
    const string HcFacendo = @"(?:facendo|prendendo|chiamando|pagando|comprando|mandando|spedendo|spegnendo|portando|ritirando|mettendo|misurando|prenotando)";
    const string HcLa = @"(?:l|la|lo|le|li) ";
    /// <summary>PROM-1 - le frasi che parlano della cosa del promemoria, in prima persona. Una regola a pezzi, non un elenco:
    /// (1) ci va: "(ci) vado", "(ci) sto andando", "sto per uscire", "esco", "parto", "sono pronto", "mi preparo", "ci sono già andato";
    /// (2) l'ha fatta o la fa: "(l')ho (già / appena) presa", "già presa", "fatto", "presa", "la prendo", "la sto prendendo", "ci penso io";
    /// (3) lo sa: "lo so", "lo sapevo", "me lo ricordo", "mi ricordo", "me lo ricordavo", "ce l'ho in mente";
    /// (4) se n'era dimenticato: "non me lo ricordavo", "me ne ero dimenticato", "me ne stavo dimenticando",
    ///     "meno male che me l'hai detto", "grazie per avermelo ricordato", "hai fatto bene a ricordarmelo".</summary>
    const string HcCosa =
          @"(?:ci )?vado|(?:ci )?(?:sto|stavo)(?: gia| giusto| proprio)? andando|(?:sto|stavo) per (?:andare|andarci|uscire|partire)|esco|(?:sto|stavo)(?: gia)? uscendo|parto|(?:sto|stavo) partendo"
        + @"|sono(?: gia| quasi)? pront[oa]|mi preparo|mi (?:sto|stavo) preparando|ci sono(?: gia)? (?:andat|stat)[oa]|sono(?: gia)? (?:uscit|partit)[oa]"
        + "|(?:" + HcLa + ")?ho (?:gia |appena )?" + HcFatta + "|gia " + HcFatta + @"|(?:fatt|pres)[oaie]"
        + "|" + HcLa + @"(?:adesso |ora |subito )?" + HcFa + "|" + HcLa + "sto " + HcFacendo + @"|ci penso io"
        + @"|(?:gia )?lo (?:so|sapevo)|(?:me lo|me la|me ne|mi|lo|la) (?:ricordo|ricordavo)|me (?:lo|la|ne) sono ricordat[oa]|(?:ce )?(?:l|lo|la) (?:avevo|ho) in mente"
        + @"|non (?:mi|me lo|me la|me ne) ricordavo|me (?:ne? ?|lo |la |l )\W?ero (?:proprio )?(?:dimenticat|scordat)[oa]|me (?:ne|lo|la) stavo (?:dimenticando|scordando)"
        + @"|(?:meno male|menomale|grazie) che me (?:l|la|lo) ?hai (?:detto|ricordato)|grazie per avermelo (?:detto|ricordato)|hai fatto bene a (?:ricordarmelo|dirmelo)";

    static readonly Regex HoCapito = new(@"^(?:(?:" + HcPrima + @")\W*)*(?:" + HcGeneriche + "|" + HcCosa + @")(?:\W+(?:" + HcDopo + @")){0,2}\W*$");
    /// <summary>Come <see cref="HoCapito"/>, ma la frase in mezzo parla della cosa (non e' una parola generica).</summary>
    static readonly Regex DiceDellaCosa = new(@"^(?:(?:" + HcPrima + @")\W*)*(?:" + HcCosa + @")(?:\W+(?:" + HcDopo + @")){0,2}\W*$");
    /// <summary>Quando la cosa e' detta per nome il verbo sta anche senza "la" davanti: "(adesso) prendo [la pastiglia]".</summary>
    static readonly Regex FaLaCosaDetta = new(@"^(?:(?:" + HcPrima + @")\W*)*(?:" + HcFa + "|sto " + HcFacendo + @")(?:\W+(?:" + HcDopo + @")){0,2}\W*$");

    /// <summary>PROM-1 - la cosa del promemoria detta per nome: "ho già preso la pastiglia", "sto andando dal dentista",
    /// "il commercialista l'ho già chiamato". Tolte dalla frase le parole del titolo di quello che sta bussando (con l'articolo
    /// o la preposizione davanti) deve restare una frase che parla della cosa ("ho già preso", "sto andando", "l'ho già chiamato").</summary>
    bool DiceDellaCosaPerNome(string frase, DateTime ora)
    {
        var n = Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
        var parole = arch.NonConfermati(ora).Concat(PreavvisoAperto ? DaPreavvisare(ora) : Enumerable.Empty<Appuntamento>())
            .SelectMany(a => Regex.Matches(Testo.Normalizza(a.Titolo), @"[a-z0-9]+").Select(m => m.Value))
            .Where(w => w.Length >= 3).Distinct().ToList();
        if (parole.Count == 0) return false;
        var senza = Regex.Replace(n, @"\b(?:(?:il|lo|la|l|i|gli|le|un|uno|una|dal|dallo|dalla|dalle|dai|dagli|al|allo|alla|alle|ai|agli|del|dello|della|delle|dei|degli|di|da|a|in|con|per|mio|mia|miei|mie) )*(?:"
            + string.Join("|", parole.Select(Regex.Escape)) + @")\b", " ");
        senza = Regex.Replace(senza, @"\s+", " ").Trim();
        return senza.Length > 0 && senza != n && (DiceDellaCosa.IsMatch(senza) || FaLaCosaDetta.IsMatch(senza));
    }

    static readonly Regex Rimandare = new(@"^(?:(?:si|ok|va bene|aspetta)\W+)?(?:ricordamelo|ricordamela|ricordameli|ripetimelo|ridimmelo|dimmelo|avvisami|richiamami|ricordami|rimandalo|rimanda|me lo ridici|me lo ripeti|me lo ricordi|me la ricordi|me lo dici|me lo rid[iì]ci)\b.*\b(?:tra|fra|dopo|piu tardi|fra poco|tra poco)\b|^(?:dopo|piu tardi|tra poco|fra poco|ricordamelo dopo)$|^(?:(?:si|ok|va bene)\W+)?(?:tra|fra) (?:un quarto di ora|mezzora|\S+ minuti|un minuto|un ora|una ora|\S+ ore)(?: (?:me lo|me la|lo|la)? ?(?:ricordi|ridici|ripeti|dici|richiami|ricordamelo|ridimmelo|dimmelo|avvisami))?$"
        + @"|^(?:dammi |aspetta )?(?:ancora |altri |altre )(?:\S+ minuti|un minuto|un quarto di ora|mezzora|un attimo|un momento)$|^(?:aspetta|aspetta un attimo|aspetta un momento|un attimo|un momento|attimo|un minuto|aspetta un minuto)$");

    /// <summary>Durante il promemoria: "ricordamelo tra 10 minuti" -> l'avviso torna fra 10 minuti (al massimo all'ora dell'appuntamento).</summary>
    Risposta? Rimanda(string frase, DateTime ora)
    {
        var n = Testo.Normalizza(Interprete.SenzaAttivazione(frase));
        if (!Rimandare.IsMatch(n)) return null;
        var aperti = arch.NonConfermati(ora);
        if (aperti.Count == 0 && !PreavvisoAperto) return null;
        var min = 10;
        if (Regex.IsMatch(n, @"\b(?:tra|fra) (?:un )?quarto di ora\b")) min = 15;
        else if (Regex.IsMatch(n, @"\b(un attimo|un momento|un minuto|attimo)\b")) min = 5;
        else if (Regex.Match(n, @"\b(?:tra|fra|ancora|altri|altre) (mezzora|(?:una|un|\d+|[a-z]+) (?:ore|ora|minuti|minuto))\b") is { Success: true } m0
                 && Regex.Match(m0.Groups[1].Value, @"^(\w+) ?(ore|ora|minuti|minuto)?$") is { Success: true } m)
        {
            if (m.Groups[1].Value == "mezzora") min = 30;
            else if ((m.Groups[1].Value is "un" or "una" ? 1 : Testo.Numero(m.Groups[1].Value)) is int q)
                min = m.Groups[2].Value.StartsWith("or") ? q * 60 : q;
        }
        min = Math.Clamp(min, 1, 180);
        // l'avviso dei giorni prima: smette e torna tra quei minuti
        if (PreavvisoAperto) { ChiudiPreavviso(); PreavvisoRimandatoA = ora.AddMinutes(min); }
        if (aperti.Count == 0) { NessunaRisposta(); return new($"Va bene, te lo ricordo tra {Testo.DurataParlata(TimeSpan.FromMinutes(min))}.", Azione: Azione.Dormi); }
        bool allOra = false;
        foreach (var a in aperti)
        {
            // non ancora cominciato: al massimo all'ora dell'appuntamento; gia' cominciato ("Ricordati che adesso..."):
            // proprio tra quei minuti (prima ribussava subito, perche' l'ora dell'appuntamento era gia' passata)
            var fino = ora.AddMinutes(min);
            if (a.Inizio > ora && a.Inizio < fino) { fino = a.Inizio; allOra = true; }
            a.PreavvisoMin = Math.Max(0, (int)Math.Round((a.Inizio - fino).TotalMinutes));
            a.Avvisato = false;
            arch.Salva(a);
            arch.Rimanda(a.Id, fino);
        }
        CalendarioCambiato?.Invoke();
        NessunaRisposta();
        var quando = allOra && aperti.All(a => a.PreavvisoMin == 0) ? "all'ora dell'appuntamento" : "tra " + Testo.DurataParlata(TimeSpan.FromMinutes(min));
        return new($"Va bene, te lo ricordo {quando}.", Azione: Azione.Dormi);
    }

    Risposta Conferma(DateTime ora)
    {
        var aperti = arch.NonConfermati(ora);
        if (aperti.Count == 0 && !PreavvisoAperto) return new("Ok!");
        foreach (var a in aperti) { a.Confermato = true; arch.Salva(a); }
        if (PreavvisoAperto) PreavvisoSentito(ora);      // l'avviso dei giorni prima: sentito, per oggi basta
        NessunaRisposta();
        return new("Bravo! Allora a dopo!", Azione: Azione.Dormi);
    }
    public void ConfermaPromemoria(Appuntamento a) { a.Confermato = true; arch.Salva(a); }

    // ---------------- memoria ----------------
    Risposta NuovaNota(Comando c, DateTime ora)
    {
        var data = c.Data?.HaData == true ? c.Data.Quando.Date : ora.Date;
        var testo = c.Argomento ?? "";
        if (testo.Length < 3) return NonCapito();
        // "il numero del medico e 333": la normalizzazione toglie l'accento, nel fatto si rimette ("e'" = "è")
        if (Frasi.EUnFatto(testo)) testo = Regex.Replace(testo, @"^((?:il|lo|la|l'|l|i|gli|le|mio|mia|miei|mie) (?:\S+ ){0,5}?)e (?=\S)", "$1è ");
        arch.SalvaNota(new Nota { Testo = testo, Data = data });
        // "le chiavi sono nel cassetto": e' un fatto, non una cosa fatta oggi
        if (Frasi.EUnFatto(testo)) return new($"Fatto, me lo segno: {testo}.");
        // "a novembre ho rinnovato la patente": si sa solo il mese
        // "la settimana scorsa ho cambiato le gomme": si sa solo il periodo
        if (c.Data is { PeriodoDetto: string periodo }) return new($"Fatto, me lo segno: {periodo} {Frasi.HaiFatto(testo)}.");
        if (c.Data is { MeseSolo: true })
            return new($"Fatto, me lo segno: a {NomiMesi[data.Month - 1]}{(data.Year != ora.Year ? " " + data.Year : "")} {Frasi.HaiFatto(testo)}.");
        return new($"Fatto, me lo segno: {Frasi.Giorno(DateOnly.FromDateTime(data), ora)} {Frasi.HaiFatto(testo)}.");
    }

    Risposta DomandaPassato(Comando c, DateTime ora)
    {
        var q = c.Argomento ?? c.Testo;
        // "(l'ultima volta che) sono andato dal dentista": conta "dal dentista"
        if (Regex.IsMatch(Testo.Normalizza(Interprete.SenzaAttivazione(c.Testo)), @"\b(ultima|prima) volta\b"))
            q = Regex.Replace(Testo.Normalizza(q), @"^(e stat[oa] |sono |ero |ci sono )?(andat[oa]|stat[oa]|venut[oa])?\s*", "").Trim();
        // "quand'e' il dentista?", "che giorno e' il dentista?", "il dentista e' domani o dopodomani?": e' un appuntamento futuro
        var nq = Testo.Normalizza(Interprete.SenzaAttivazione(c.Testo));
        if (Regex.IsMatch(nq, @"\b(quando e|quando c e|che giorno e|in che giorno e|che giorno ho|che giorno c e|a che ora e|quando devo|quando ho|quando vado|a che ora era|quando era|che giorno era|quanto manca|quanto ci vuole|tra quanto|fra quanto|quanto tempo|quanti giorni|quante ore)\b|\b(oggi|domani|dopodomani|lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica) o (oggi|domani|dopodomani|lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica)\b")
            && !Regex.IsMatch(nq, @"\b(ho|sono) (gia |appena )?\w+(ato|ata|uto|uta|ito|ita|tto|sto|so)\b")
            && (GiaInCalendario(q, null, ora)
                ?? GiaInCalendario(Regex.Replace(Testo.Normalizza(q), @"^(e |ma )?(a che ora|quando|che giorno|in che giorno|che ora)( e| era| c e| c era| ci e| ho| avevo| devo| dovevo| sarebbe)?\s+", ""), null, ora)
                ?? (Regex.IsMatch(nq, @"^(e )?(quanto|quanti|quante|tra quanto|fra quanto)\b") ? GiaInCalendario(Regex.Replace(Testo.Normalizza(q), @"^(di|del|della|dello|dell|dal|dalla|al|alla|a|mia|mio|il|la|lo|l)\s+", ""), null, ora) : null)) is Appuntamento futuro)
        {
            // "quanto manca al dentista?": anche quanto manca
            var manca = futuro.Inizio - ora;
            var quanto = !Regex.IsMatch(nq, @"\b(quanto|tra quanto|fra quanto|quanti giorni|quante ore)\b") || manca <= TimeSpan.Zero ? "" : " " + Manca(manca, futuro.Inizio, ora);
            return ConAltro(new($"{Frasi.Maiuscola(Frasi.Quando(futuro.Inizio, ora))} {Frasi.Hai(futuro.Titolo)}.{quanto}",
                                Calendario: DateOnly.FromDateTime(futuro.Inizio), Evidenzia: futuro.Id));
        }
        // "quanti giorni mancano al compleanno di Anna?" ma non e' segnato: lo si dice chiaro (non si cerca nelle note)
        if (Regex.IsMatch(nq, @"^(e )?(quanto manca|quanto tempo|quanti giorni|quante ore|tra quanto|fra quanto)\b") && Testo.Normalizza(q).Trim().Length > 0)
        {
            var cosaQ = Testo.Normalizza(q).Trim();
            var art = Regex.Match(cosaQ, @"^(al|del|dal|alla|della|dalla|allo|dello|dallo|ai|dei|dai|alle|delle|dalle|agli|degli|dagli|all|dell|dall|a|di)\s+");
            if (art.Success)
            {
                var nuovo = art.Groups[1].Value switch { "al" or "del" or "dal" => "il ", "alla" or "della" or "dalla" => "la ", "allo" or "dello" or "dallo" => "lo ",
                    "ai" or "dei" or "dai" => "i ", "alle" or "delle" or "dalle" => "le ", "agli" or "degli" or "dagli" => "gli ", "all" or "dell" or "dall" => "l'", _ => "" };
                cosaQ = nuovo + cosaQ[art.Length..];
            }
            return ConAltro(new($"Non trovo {cosaQ} nel calendario."));
        }
        // "l'anno scorso", "nel 2025", "a giugno": il periodo dice dove guardare, non e' una parola da trovare
        var (periodo, cosa) = PeriodoDellaDomanda(q, ora);
        var ricordi = Memoria.DaArchivio(arch, ora);
        if (periodo != null) ricordi = ricordi.Where(r => r.Data >= periodo.Da && r.Data < periodo.A);
        var trovati = Memoria.Cerca(cosa, ricordi);
        // (la posta qui non si guarda: una mail con qualcuna di quelle parole non dice quando si e' fatta una cosa. La posta si
        //  cerca solo quando si chiede delle mail: deciso dall'utente il 23 dicembre)
        // "dove ho messo la bolletta?": se non me l'aveva detto, forse e' un file del computer
        if (trovati.Count == 0 && Computer != null && Regex.IsMatch(nq, @"^(e |ma )?(dove|dov e|dov era)\b") && ProvaNelComputer(c) is Risposta rf) return rf;
        if (trovati.Count == 0)
            return new((periodo != null ? Frasi.Maiuscola(periodo.Descrizione) + " non" : "Non") + " trovo niente su questo. Forse non me l'avevi detto.", Scena.Confuso);
        // con un periodo, o chiedendo "quante volte": quante sono e quando
        if (QuanteVolte(trovati, periodo, nq, ora) is Risposta volte) return volte;
        var primo = trovati[0];
        if ((trovati.Count == 1 || Regex.IsMatch(Testo.Normalizza(c.Testo), @"\bultima\b")) && primo.Tipo == "nota" && Frasi.EUnFatto(primo.Testo))
            return ConAltro(new($"Me l'hai detto {Frasi.DataLunga(primo.Data, ora)}: {Frasi.SenzaPuntoPub(primo.Testo)}."));
        return new($"Era {Frasi.DataLunga(primo.Data, ora)}: {Frasi.Racconta(primo)}.", Calendario: DateOnly.FromDateTime(primo.Data));
    }

    /// <summary>"Manca mezz'ora", "Mancano circa 3 ore", "Mancano 5 giorni".</summary>
    static string Manca(TimeSpan m, DateTime quando, DateTime ora)
    {
        if (m.TotalMinutes < 55)
        {
            var min = (int)Math.Max(1, Math.Round(m.TotalMinutes / 5) * 5);
            return min == 30 ? "Manca mezz'ora." : min == 1 ? "Manca un minuto." : $"Mancano {min} minuti.";
        }
        if (m.TotalHours < 20)
        {
            var mezze = (int)Math.Round(m.TotalMinutes / 30);
            var ore = mezze / 2; var mezza = mezze % 2 == 1;
            var testo = ore == 1 ? (mezza ? "un'ora e mezza" : "un'ora") : $"{ore} ore" + (mezza ? " e mezza" : "");
            return (ore == 1 && !mezza ? "Manca circa " : "Mancano circa ") + testo + ".";
        }
        var giorni = (int)Math.Round((quando.Date - ora.Date).TotalDays);
        return giorni <= 1 ? "È domani." : $"Mancano {giorni} giorni.";
    }

    // ultima ricerca nella posta: serve per "ho detto paypal, non ebay" e per restringere col periodo
    string? ultimaMail; DateTime ultimaMailT; IReadOnlyList<MailTrovata>? mailTrovate; Periodo? ultimoPeriodo;

    bool computerGiaProvato;      // per questa frase il computer e' gia' stato interrogato senza trovare niente: non si richiede due volte
    Risposta CercaMail(Comando c)
    {
        try { return CercaMailFrase(c); } finally { computerGiaProvato = false; }
    }

    Risposta CercaMailFrase(Comando c)
    {
        if (EcoSenzaRichiesta(c.Testo)) return NonCapito();
        ultimaRicercaFrase = frasiSentite;
        // "cerca/trova X" senza parole da mail: prima nel computer, se li' non c'e' niente nelle mail
        // (col tasto Email acceso si guarda solo nella posta)
        if (Computer != null && Regex.IsMatch(Testo.Normalizza(Interprete.SenzaAttivazione(c.Testo)), @"^(e |ma |allora )?(mi )?(cerca|cercami|trova|trovami)\b")
            && !Regex.IsMatch(Testo.Normalizza(c.Testo), @"\b(mail|mails|email|e mail|posta|mille|meil|messaggi\w*|arrivat\w*|mandat\w*|ricevut\w*|allegat\w*|scritto|appuntament\w*|impegn\w*|calendario)\b")
            && (computerGiaProvato = true) && ProvaNelComputer(c) is Risposta rf) return rf;
        // "leggimi l'ultima mail", "aprimi l'ultima email": si apre direttamente la piu' recente
        if (Regex.IsMatch(Testo.Normalizza(Interprete.SenzaAttivazione(c.Testo)), @"^((leggimi|leggi|apri|aprimi|fammi vedere|fammi leggere|mostrami|di chi e|chi ha mandato|chi mi ha mandato|chi mi ha scritto|da chi e|cosa dice|che dice|cosa c e scritto nel?) )?(l |la )?(ultima|piu recente) (mail|email|e mail|posta)\b"))
        {
            // "mostrami l'ultima mail di amazon": l'ultima DI amazon
            var di = Regex.Match(Testo.Normalizza(Interprete.SenzaAttivazione(c.Testo)), @"\b(?:mail|email|e mail|posta)\s+(?:di|da|del|della|dell|dalla|dal|dall)\s+(.+)$");
            var r = di.Success ? CercaMailCon(di.Groups[1].Value, null) : CercaMailCon("", null, ultime: true);
            if (mailTrovate is { Count: > 0 } && ApriMail("aprila", adesso()) is Risposta aperta)
            {
                if (aperta.Azione != Azione.ApriMail) return aperta;      // non e' riuscito ad aprirla: lo dice
                // la mail e' aperta e non ha chiesto niente: la domanda del restringere (aperta dalla ricerca qui sopra) non resta
                // in sospeso di nascosto, senno' la prima parola sentita senza nome farebbe un'altra ricerca
                FineRestringi(); inAttesa = null; attesaTesto = null;
                return ConAltro(aperta with { Testo = $"Ecco l'ultima mail, di {mailTrovate[0].Mittente}.", Mail = mailTrovate });
            }
            return r;
        }
        var nuove = PostaNuova.IsMatch(" " + Testo.Normalizza(Interprete.SenzaAttivazione(c.Testo)) + " ");
        // "dai un'occhiata alla posta", "hai controllato le mail?": nessuna parola da cercare
        if (nuove) c = c with { Argomento = Regex.Replace(" " + Testo.Normalizza(c.Argomento ?? c.Testo) + " ", @"\b(dai|da|guarda|guardami|controlla|controllami|hai controllato|controllato|un|una|occhiata|se|ci e|c e|alla|alle|la|le|posta|e ?mail|mail|messaggi|nuovi|nuove|nuova|nuovo|ci sono|di nuovo|nella|per me|arrivat[oa]|qualcosa|niente)\b", " ").Trim() };
        // "cerca la mail con la bolletta" (non "appuntamento con bolletta"), "qualcosa dalle poste" -> "poste", "qualcuno" -> niente
        if (c.Argomento is { } argm)
        {
            var am = " " + Testo.Normalizza(argm) + " ";
            if (!Regex.IsMatch(Testo.Normalizza(c.Testo), @"\bappuntament")) am = Regex.Replace(am, @"^ appuntamento ", " ");
            am = Regex.Replace(am, @"\b(qualcosa|qualcuno|qualche|nessuno|niente|oggi)\b", " ");
            am = Regex.Replace(am, @"^\s*((con|dalle|dai|dagli|dallo|dalla|dal|dall|da|di|del|della|delle|dei|degli|dell|sulla|sul|sulle|sui|per|la|il|le|i|lo|l)\s+)+", " ");
            c = c with { Argomento = Regex.Replace(am, @"\s+", " ").Trim() };
        }
        // "cerca la parola ricevuta", "le mail dove c'e' scritto pagamento": quella parola, anche dentro il testo
        if (Regex.Match(Testo.Normalizza(Interprete.SenzaAttivazione(c.Testo)), @"\b(?:la parola|le parole|parola|con scritto|con la scritta|c e scritto|ce scritto|ci e scritto|dove c e scritto|dove ce scritto|dove ci e scritto|che contengono|che contiene|che contengono la parola|che contiene la parola)\s+(\w{3,}(?: \w{3,})?)\b") is { Success: true } par
            && !Regex.IsMatch(par.Groups[1].Value, @"^(nelle|nella|mail|posta|di|del|della)$"))
        {
            var parola = Regex.Replace(par.Groups[1].Value, @"\s+(nelle|nella|mail|e ?mail|posta|di|del|della)$", "");
            return Periodo.Trova(c.Testo, adesso()) is Periodo qp ? ConAnno(c.Testo, q2 => CercaMailCon(parola, q2, ovunque: true, parolaEsatta: true), qp) : CercaMailCon(parola, null, ovunque: true, parolaEsatta: true);
        }
        return PeriodoMail(c.Testo) is Periodo q ? ConAnno(c.Testo, q2 => CercaMailCon(c.Argomento ?? c.Testo, q2, nuove: nuove), q)
                                                 : CercaMailCon(c.Argomento ?? c.Testo, null, nuove: nuove);
    }

    /// <summary>Il periodo detto o scritto in una ricerca nella posta: quelli di sempre ("a novembre", "ieri", "del 2025") e in
    /// piu' l'anno scritto da solo ("email 2026", "bolletta 2025": prima era una parola da cercare, e uscivano le mail dell'anno
    /// prima che lo nominavano).</summary>
    const string PeriodoNellaRicerca = @"\b(degli|ultimi|ultime|due|tre|quattro|cinque|sei|sette|otto|nove|dieci|undici|dodici|\d{1,2}|gennaio|febbraio|marzo|aprile|maggio|giugno|luglio|agosto|settembre|ottobre|novembre|dicembre|20\d\d|scors[oa]|passat[oa]|settimana|settimane|mese|mesi|anno|anni|giorno|giorni|fa|ultim[ieoa]|inizio|fine|meta|ieri|oggi|stamattina|avantieri|questo|questa|quest|estate|inverno|primavera|autunno|natale|ferragosto|pasqua|recente|recentemente|ultimamente|circa|paio|qualche|tra|fra|nel|nell|del|dal|al|a|ad|e|l|negli|nelle)\b";

    Periodo? PeriodoMail(string frase) => Periodo.Trova(frase, adesso()) ?? Periodo.AnnoDaSolo(frase, adesso());

    /// <summary>Le parole da cercare, tolte quelle del periodo ("la mail di paypal di novembre", "... fino a novembre", "... dopo
    /// marzo": il periodo non e' una parola da cercare). Per l'anno scritto da solo si toglie solo l'anno.</summary>
    static string SenzaIlPeriodo(string cosa, Periodo p) =>
        p.AnnoSolo is int anno
            ? Regex.Replace(cosa, $@"\b{anno}\b", " ")
            : Regex.Replace(ParoleIntervallo.Replace(cosa, " "), PeriodoNellaRicerca, " ");

    /// <summary>"a novembre" senza anno: si chiede di che anno, poi si fa la ricerca.</summary>
    Risposta ConAnno(string frase, Func<Periodo, Risposta> fai, Periodo q)
    {
        if (!Periodo.MeseSenzaAnno(frase)) return fai(q);
        attesaTesto = risposta =>
        {
            if (Periodo.Anno(risposta, adesso()) is not int anno) return null;
            var conAnno = Regex.Replace(Testo.Normalizza(frase), @"\b(gennaio|febbraio|marzo|aprile|maggio|giugno|luglio|agosto|settembre|ottobre|novembre|dicembre)\b", "$1 " + anno);
            return Periodo.Trova(conAnno, adesso()) is Periodo q2 ? fai(q2) : null;
        };
        return new("Di che anno? Quest'anno, l'anno scorso, o dimmi l'anno.", Scena.Ascolta);
    }

    static readonly Regex PostaNuova = new(@" (controlla la posta|qualcuno mi ha (?:mandato|scritto|inviato)|mi ha scritto qualcuno|mi hanno scritto|non lette|non letta|da leggere|(?:mail|e ?mail|posta) importanti|fammi vedere la posta|mostrami la posta|apri (?:la )?posta|aprimi (?:la )?posta|leggimi (?:la )?posta|leggi (?:la )?posta|controlla posta|guarda posta|vediamo la posta|vediamo le (?:e ?)?mail|controlla le (?:e ?)?mail|controlla la (?:e ?)?mail|guarda se c e posta|guarda se ci e posta|ci e posta|guarda se ci sono (?:e ?)?mail|guarda la posta|c e posta|ci sono messaggi nuovi|messaggi nuovi|hai controllato le (?:e ?)?mail|hai controllato la posta|un occhiata alla posta|una occhiata alla posta|un occhiata alle (?:e ?)?mail|una occhiata alle (?:e ?)?mail|c e di nuovo|ce di nuovo|di nuovo nella posta|quante mail|quante (?:e ?)?mail|quante ne ho|arrivat[oa] qualcosa|arrivat[oa] niente|posta per me|posta nuova|nuova posta|qualcosa di nuovo|novita|mail nuove|nuove mail|mail nuova|nuova mail|(?:e ?)?mail per me|mail per me) ");

    /// <summary>Quante mail al massimo in una ricerca: tutte quelle trovate (deciso dall'utente il 23 dicembre: "vorrei le
    /// elencasse tutte anche se sono migliaia"; prima erano le 40 piu' recenti). L'elenco accanto le mette sullo schermo un
    /// po' alla volta, mentre si scorre. Vale a voce, con Invio e anche mentre si scrive col tasto Email acceso, senza Invio
    /// ("deve andare senza invio").</summary>
    internal const int TutteLeMail = 100_000;

    /// <summary>"Le ultime", "quelle nuove", "mi e' arrivato qualcosa?": quante se ne mostrano (chiesto dall'utente: 40).
    /// "Fammi vedere le mail", "tutte le mail" le mostrano tutte.</summary>
    internal const int UltimeMail = 40;

    /// <summary>"cerca una mail", "trovami la mail", "sto cercando una mail": ne cerca UNA e non dice quale (li' si chiede
    /// "Che mail cerchi?"). "fammi vedere le mail", "tutte le mail", "le mail", "la posta" no: quelle si mostrano tutte.</summary>
    /// <summary>"fammi vedere le mail", "mostrami la posta", "le mail", "mail": la posta e basta, senza dire quale.</summary>
    static readonly Regex MostraLaPosta = new(@"^(?:(?:mi |e |ora |adesso |dai |allora |puoi |potresti |mi puoi |mi fai |voglio |vorrei |posso )*(?:fammi vedere|fai vedere|far vedere|farmi vedere|mostrami|mostra|mostri|mostrare|mostrarmi|vediamo|vedere|apri|aprimi|aprire|leggi|leggimi|leggere|elenca|elencami|elencare|dammi|dimmi|fammi un elenco delle|fammi l elenco delle|un elenco delle|l elenco delle|elenco delle|la lista delle|lista delle) )?(?:(?:la |la mia )?posta|(?:le |le mie |delle |mie )?(?:mail|mails|email|emails|e mail))(?: che ho| che ho ricevuto| ricevute| per favore| grazie)*$");

    /// <summary>Chi chiede la posta senza dire quale la vuole vedere TUTTA (chiesto dall'utente: "fammi vedere le mail",
    /// "tutte le mail"): la frase dice "tutte", o chiede quante sono, o e' "fammi vedere le mail" e simili. Le altre frasi senza
    /// una parola da cercare ("cerca una mail", "trovami la mail", una frase tagliata: "mostrami le mail di") restano una
    /// domanda: "Che mail cerchi?".</summary>
    internal static bool VuoleTutteLeMail(string frase)
    {
        var n = Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
        return Regex.IsMatch(n, @"\b(tutte|tutta|quante|quanta)\b") || MostraLaPosta.IsMatch(n);
    }

    /// <summary>La frase e' solo "fammi vedere le mail", "fammi un elenco delle mail", "la posta": dentro non c'e' nessuna
    /// parola da cercare (nemmeno "elenco" o "lista").</summary>
    static bool SoloLaPosta(string frase) =>
        MostraLaPosta.IsMatch(Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim());

    /// <summary>Un numero detto o scritto, da 2 a 59 e 100 ("10", "dieci", "ventitre"): quante mail vuole vedere.</summary>
    internal const string QuanteMailDette = @"\d{1,3}|due|tre|quattro|cinque|sei|sette|otto|nove|dieci|undici|dodici|tredici|quattordici|quindici|sedici|diciassette|diciotto|diciannove|(?:vent|trent|quarant|cinquant)(?:[ia](?:due|tre|quattro|cinque|sei|sette|nove)?|uno|otto)|cento";

    static readonly Regex QuanteUltimeDette = new(
        @"\b(?:ultime|ultimissime|ultimi) (?<n>" + QuanteMailDette + @")\b(?! (?:giorn|settiman|mes[ei]|ann[oi]|ore\b|minut|volte))"
        + @"|\b(?<n>" + QuanteMailDette + @") (?:ultime|ultimissime)\b"
        + @"|\b(?<n>" + QuanteMailDette + @") (?:mail|mails|email|emails|e mail|messaggi) (?:piu recenti|recenti)\b");

    /// <summary>"le ultime", "le piu' recenti" dette nella frase; "le mail delle ultime due settimane" no: li' e' un periodo.</summary>
    static readonly Regex LeUltimeDette = new(
        @"\b(?:le|quelle) (?:ultime|ultimissime|piu recenti)\b(?!(?: (?:" + QuanteMailDette + @"))? (?:giorn|settiman|mes[ei]|ann[oi]|ore\b|minut|volte))"
        + @"|\b(?:mail|mails|email|emails|e mail|messaggi) piu recenti\b");

    /// <summary>"le ultime 10", "le ultime dieci mail", "le 10 ultime", "le dieci mail piu' recenti": quante ne vuole vedere, e la
    /// parola con cui l'ha detto. Il numero sta attaccato a "ultime": "le ultime mail di Tre" cerca Tre, e "le mail delle ultime
    /// due settimane" e' un periodo. null se non lo dice.</summary>
    internal static (int Quante, string Parola)? QuanteUltime(string frase)
    {
        var n = Regex.Replace(Regex.Replace(Testo.Normalizza(frase), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
        if (QuanteUltimeDette.Match(n) is not { Success: true } m) return null;
        var parola = m.Groups["n"].Value;
        return (parola == "cento" ? 100 : Testo.Numero(parola)) is int q and >= 1 ? (q, parola) : null;
    }

    Risposta CercaMailCon(string cosa, Periodo? p, bool ovunque = false, bool ultime = false, bool parolaEsatta = false, bool ancora = false, bool tutte = false, bool nuove = false)
    {
        if (!parolaEsatta && Interprete.HaAttivazione(cosa)) cosa = Interprete.SenzaAttivazione(cosa);
        var cosaDetta = Testo.Normalizza(cosa).Trim();
        if (mail == null) return new("Non riesco a leggere la posta: controlla che Thunderbird sia installato.", Scena.Confuso);
        var ora = adesso();
        // "le ultime", "le piu' recenti" dette proprio cosi' (qui sotto, o da chi chiama): se ne mostrano 40 anche con un nome
        // o un periodo. "mi e' arrivato qualcosa?", "c'e' posta?" (nuove) solo senza nome e senza periodo
        bool leUltime = ultime;
        // "fammi vedere le mail", "tutte le mail", "mostrami la posta", "quante mail ho?": tutte (chiesto dall'utente)
        if (!parolaEsatta && !ultime && VuoleTutteLeMail(fraseAscoltata)) tutte = true;
        // "mi e' arrivato qualcosa?", "c'e' posta per me?": le ultime
        else if (nuove || PostaNuova.IsMatch(" " + Testo.Normalizza(cosa) + " ")) ultime = true;
        // "cerca la mail con l'allegato": solo quelle con un allegato
        bool soloAllegati = Regex.IsMatch(Testo.Normalizza(cosa), @"\ballegat\w*");
        if (soloAllegati)
        {
            cosa = Regex.Replace(Testo.Normalizza(cosa), @"\b(appuntamento )?(con|che hanno|che ha|col|coi) (l |la |lo |gli |il |i |un |una |degli )?allegat\w*|\b(l |la |gli |un )?allegat\w*", " ");
            ultime = true;
        }
        cosa = Regex.Replace(Testo.Normalizza(cosa).Replace("e-mail", "mail"),
            @"\b(sto cercando|devo trovare|devo cercare|cerco|voglio|vorrei|cerca|cercami|cercare|trova|trovami|mostra|mostrami|mostami|mostrare|fammi vedere|fammi|vedere|fai vedere|dammi|elenca|elencami|leggi|leggimi|"
            + @"quante|quanti|quanta|ci sono|c e|ce|ci|chi|qualcuno|niente|nulla|trovato|che ho mandato|che ho inviato|che ho scritto|ha risposto|hanno risposto|risposto|risposta|ho|a|ad|al|alla|allo|che parlano di|che parla di|parla|parlano|con scritto|c e scritto|parlano di|parla di|parlano|riguardo|riguardano|controlla|controllami|vedi|verifica|qualcosa|arrivato|arrivati|mandato|mandata|mandate|mandati|inviato|inviata|vorrei|voglio|puoi|potresti|cercare|leggere|trovare|ho ricevuto|ricevuto|ricevuti|ricevute|ricevuta|arrivate|arrivata|tutte|tutti|quali|che|quelle|quella|hai|ha|hanno|guarda|se|"
            + @"altre|altri|altra|ancora|ma|non|ne|sono|piu|parola|parole|contengono|contiene|contenente|scritto|solo|soltanto|questa|questo|"
            + @"nella|nelle|in|mail|mails|email|emails|posta|inviate|spedite|io|lette|letta|importanti|importante|la|le|di|una|delle|della|del|dei|con|su|sulla|per|da|dalla|dal|dalle|dai|dagli|dallo|dall|degli|dell|e|i|il|lo|gli|mi|me)\b", " ").Trim();
        if (p != null) cosa = SenzaIlPeriodo(cosa, p);
        cosa = Regex.Replace(cosa.Replace('\'', ' '), @"\s+", " ").Trim();
        // "le ultime 10", "le ultime dieci mail", "le ultime tre mail di enel": il numero dice quante ne vuole vedere, non e'
        // una parola da cercare. Senza numero sono 40
        int quanteUltime = UltimeMail;
        // (si guarda la frase intera: li' si vede se il numero sta attaccato a "ultime")
        if (!parolaEsatta && (QuanteUltime(fraseAscoltata) ?? (Regex.IsMatch(Testo.Normalizza(fraseAscoltata), @"\bultim") ? null : QuanteUltime(cosaDetta))) is var (quanteDette, numeroDetto))
        {
            quanteUltime = quanteDette;
            cosa = Regex.Replace(new Regex(@"\b" + Regex.Escape(numeroDetto) + @"\b").Replace(cosa, " ", 1), @"\s+", " ").Trim();
        }
        // con un periodo ("le ultime mail del 2026", "le ultime 10 mail di novembre") la parola "ultime" se n'e' andata insieme
        // alle parole del periodo: si guarda la frase com'era
        if (!parolaEsatta && p != null && !tutte
            && (LeUltimeDette.IsMatch(Regex.Replace(Regex.Replace(Testo.Normalizza(fraseAscoltata), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim()) || LeUltimeDette.IsMatch(cosaDetta)))
        { ultime = true; leUltime = true; }
        // "le ultime mail", "quelle nuove", "le piu' recenti": non e' una parola da cercare
        if (Regex.IsMatch(cosa, @"^(ultime|ultimissime|ultima|piu recenti|piu recente|recenti|nuove|nuova|arrivate oggi|di oggi)$")) { cosa = ""; ultime = true; leUltime = true; }   // "si", "c'e'": nessuna parola da cercare
        // "le ultime mail di enel", "le mail piu' recenti di luigi": le ultime di quello ("ultime" non e' una parola da cercare)
        else if (!parolaEsatta && Regex.IsMatch(cosa, @"\b(ultime|ultimi|piu recenti|recenti)\b") && Regex.Replace(Regex.Replace(cosa, @"\b(ultime|ultimissime|ultimi|piu recenti|recenti)\b", " "), @"\s+", " ").Trim() is { Length: > 0 } senzaUltime)
        { cosa = senzaUltime; ultime = true; leUltime = true; }
        if (parolaEsatta) cosa = cosaDetta;      // "la parola ricevuta": proprio quella, anche se sembra un riempitivo
        else if (tutte && cosa.Length > 0 && SoloLaPosta(fraseAscoltata)) cosa = "";      // "fammi un elenco delle mail": "elenco" non si cerca
        if (cosa.Length > 0 && !parolaEsatta && Posta.Parole(cosa).Count == 0) cosa = "";
        if (cosa.Length > 0) cosa = mail.Correggi(cosa);
        // nessuna parola e nessun periodo, e non ha chiesto ne' tutte ne' le ultime ("cerca una mail", "trovami la mail", una
        // frase tagliata): non si cerca a caso, si chiede quale
        if (cosa.Length == 0 && p == null && !ovunque && !ultime && !tutte)
        {
            attesaTesto = risposta =>
            {
                var n = Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(risposta)), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
                if (Regex.IsMatch(n, @"^(?:si |ok |allora )?(le |l ?|quelle |quella )?(ultime|ultima|piu recenti|recenti|nuove|nuova|di oggi)\b"))
                    return CercaMailCon("", PeriodoMail(risposta), ultime: true);
                if (Regex.IsMatch(n, @"^(?:si |ok |allora )?(le |l ?|quelle |quella )?(tutte|tutte quante|qualsiasi|una qualsiasi|niente di preciso)\b"))
                    return CercaMailCon("", PeriodoMail(risposta), tutte: true);
                if (Interprete.Capisci(risposta, adesso()).Tipo is Tipo.Rifiuto) return ConAltro(new("Va bene."));
                if (ForseEco || SoloSue(risposta)) return null;      // la sua voce risentita non e' la parola da cercare
                var detta = Interprete.SenzaAttivazione(risposta);      // "Ghiotto, quelle di paypal": il nome non si cerca
                return Regex.IsMatch(n, @"\w") ? CercaMailCon(detta, PeriodoMail(detta)) : null;
            };
            attesaCheMail = attesaTesto;
            return new("Che mail cerchi? Dimmi chi l'ha mandata o di cosa parla. Oppure dimmi \"le ultime\".", Scena.Ascolta);
        }
        var prima = mailTrovate;
        ultimaMail = cosa; ultimaMailT = ora; ultimoPeriodo = p; ultimaMailFrase = frasiSentite;
        var chiave = parolaEsatta && cosa.Length > 0 ? $"\"{cosa}\"" : cosa;
        var l = ovunque ? mail.CercaOvunque(chiave, TutteLeMail, p?.Da, p?.A) : mail.Cerca(chiave, TutteLeMail, p?.Da, p?.A);
        // "le mail di Natale": quelle arrivate a Natale e anche quelle che hanno la parola "natale", in qualunque periodo
        if (p?.Festa is string festa) l = ConLaParolaDellaFesta(l, cosa, festa);
        // "calendario 2026", "bolletta 2025": quelle di quell'anno e anche quelle che l'anno lo nominano (l'anno DA SOLO no:
        // "email 2026" sono le mail del 2026 e basta)
        if (p?.AnnoSolo is int annoSolo && cosa.Length > 0) l = ConLaParolaDellaFesta(l, cosa, annoSolo.ToString());
        if (soloAllegati)
        {
            l = l.Where(x => x.Allegati.Count > 0).ToList();
            if (l.Count == 0) { mailTrovate = l; return ConAltro(new(cosa.Trim().Length > 0 ? $"Non trovo mail su {cosa.Trim()} con un allegato." : "Non trovo mail con un allegato.")); }
        }
        // "le ultime", "quelle nuove", "mi e' arrivato qualcosa?": le 40 piu' recenti (chiesto dall'utente). "le ultime di
        // enel", "le ultime di novembre": le 40 piu' recenti di quelle. Chi ha detto "tutte", o una parola o un periodo senza
        // dire "le ultime", le ha tutte
        bool soloUltime = !tutte && !soloAllegati && !ovunque && (leUltime || ultime && cosa.Length == 0 && p == null) && l.Count > quanteUltime;
        if (soloUltime) l = l.Take(quanteUltime).ToList();
        mailTrovate = l;
        if (ovunque && cosa.Length > 0 && prima != null && l.Count <= prima.Count)
            return ConAltro(new(l.Count == 1 ? $"No, con la parola {cosa} c'è solo quella." : $"No, con la parola {cosa} ci sono solo quelle {l.Count}.", Mail: l, MailCercata: cosa));
        var nome = cosa.Length > 0 ? cosa : "la posta";
        if (l.Count == 0)
        {
            // "trova la bolletta della luce": non c'e' nelle mail, magari e' un file nel computer
            if (Computer != null && !computerGiaProvato && cosa.Length > 0 && p == null && !Regex.IsMatch(fraseAscoltata, @"\b(mail|mails|email|e mail|posta|mille|meil|arrivat\w*|mandat\w*|scritt\w*|ricevut\w*|allegat\w*)\b")
                && ProvaNelComputer(new Comando(Tipo.CercaFile, fraseAscoltata)) is Risposta rf) return rf;
            var su = cosa.Length > 0 ? $" su {nome}" : "";
            return ConAltro(new(p != null ? $"{Frasi.Maiuscola(p.Descrizione)} non trovo nessuna mail{su}." : $"No, non trovo nessuna mail{su}."));
        }
        fileTrovati = null; appTrovati = null;      // adesso l'elenco accanto e' quello delle mail
        var m = l[0];
        var quando = Frasi.DataLunga(m.Data, ora);
        if (l.Count == 1)
        {
            var t = $"Ho trovato una mail, è di {quando}, la vedi qui accanto.";       // niente mittente e oggetto a voce: si leggono nella lista
            if (m.FileDaAprire != null)
            {
                t += m.Allegati.Count == 1 ? " C'è un allegato. Vuoi che lo apra?" : $" Ci sono {m.Allegati.Count} allegati. Vuoi che apra il primo?";
                inAttesa = si => si ? new("Ecco qua.", Azione: Azione.ApriFile, Dato: m.FileDaAprire) : ConAltro(new("Va bene."));
                return new(t, Mail: l, MailCercata: nome);
            }
            return ConAltro(new(t, Mail: l, MailCercata: nome));
        }
        // (con l'anno scritto da solo, se tra le trovate ce ne sono di altri anni - lo nominano - non si dice "nel 2026")
        bool tuttoNelPeriodo = p != null && (p.AnnoSolo == null || l.All(x => x.Data >= p.Da && x.Data < p.A));
        var testo = soloUltime ? $"Ecco le ultime {l.Count} email{(cosa.Length > 0 ? " su " + cosa : "")}{(p != null ? " " + DelPeriodo(p) : "")}, le vedi qui accanto. La più recente è di {quando}."
            : $"Ho trovato {l.Count} email{(tuttoNelPeriodo ? " " + DelPeriodo(p!) : "")}{(ovunque && cosa.Length > 0 ? $" che contengono la parola {cosa}, anche dentro il testo" : "")}, le vedi qui accanto. La più recente è di {quando}.";
        // tante mail: si propone di restringere il campo (periodo, chi te la manda o a chi la mandi, una parola che c'e' dentro)
        // (ancora: il campo e' gia' stato ristretto una volta - con il periodo - e allora "ulteriormente ... anche")
        testo += " " + DomandaRestringi(p == null, ancora);
        restringiFalliti = 0;
        AspettaRestringi(cosa, p);
        return new(testo, Scena.Ascolta, Mail: l, MailCercata: nome);
    }

    /// <summary>"a novembre", "la settimana scorsa"; per una festa "di Natale": tra le trovate ci sono anche le mail che ne parlano,
    /// arrivate in un altro periodo ("Ho trovato 3 email di Natale").</summary>
    static string DelPeriodo(Periodo p) => p.Festa is string festa ? "di " + Frasi.Maiuscola(festa) : p.Descrizione;

    /// <summary>Le feste che sono anche parole qualunque (Natale, Pasqua, Ferragosto): alle mail del periodo si aggiungono quelle che
    /// hanno la parola (e le altre parole cercate), senza doppioni, dalla piu' recente. I mesi, le stagioni e "la settimana scorsa"
    /// restano solo periodi.</summary>
    IReadOnlyList<MailTrovata> ConLaParolaDellaFesta(IReadOnlyList<MailTrovata> delPeriodo, string parole, string festa)
    {
        var conParola = mail!.CercaTutte((parole + " " + festa).Trim(), TutteLeMail);
        if (conParola.Count == 0) return delPeriodo;
        var viste = new HashSet<(DateTime, string, string)>();
        return delPeriodo.Concat(conParola).Where(x => viste.Add((x.Data, x.Mittente, x.Oggetto)))
                         .OrderByDescending(x => x.Data).ToList();
    }

    Func<string, Risposta?>? attesaCheMail;        // la domanda aperta e' "Che mail cerchi?"
    Func<string, Risposta?>? attesaCosaCerco;      // la domanda aperta e' "Cosa cerco?" (dopo "cerca" / "trova" da soli)
    static readonly Regex VerboCercaSolo = new(@"^(?:(?:e|ma|allora|dai|ok|senti|mi|per favore|per piacere|puoi|potresti|vorrei|voglio)\s+)*(?:cerca|cercami|cercare|trova|trovami|trovare)(?:\s+(?:una cosa|qualcosa|nel computer|per favore|per piacere))*$");
    /// <summary>La frase e' solo il verbo della ricerca ("cerca", "trovami", "cerca una cosa"), senza la cosa da cercare.</summary>
    static bool SoloCerca(string frase) =>
        VerboCercaSolo.IsMatch(Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim());

    // ================================================================ computer: file, programmi, impostazioni
    IReadOnlyList<FileTrovato>? fileTrovati; DateTime fileTrovatiT;
    /// <summary>Si sta mostrando un elenco di cose del computer: da adesso "aprila", "la seconda", "ce ne sono altre?" parlano
    /// di quello, non delle mail cercate prima.</summary>
    void ElencoFileMostrato() { fileTrovatiT = adesso(); fileTrovatiFrase = frasiSentite; mailTrovate = null; ultimaMail = null; restringiAperto = false; appTrovati = null; }

    static readonly string[] OrdinaliFile = { "prim", "second", "terz", "quart", "quint", "sest", "settim", "ottav", "non", "decim" };

    /// <summary>"apri word", "le foto di natale", "dove ho messo il pdf della banca", "impostazioni del wifi", "quanto fa 230 per 12".
    /// soloSeTrova: se non trova niente ritorna null (serve quando e' un tentativo dopo le note o le mail).</summary>
    Risposta? CercaFile(Comando c, bool soloSeTrova = false, bool chiedi = false)
    {
        if (EcoSenzaRichiesta(c.Testo)) return soloSeTrova ? null : NonCapito();
        if (Computer == null) return soloSeTrova ? null : ConAltro(new("Non riesco a cercare nel computer adesso.", Scena.Confuso));
        var detto = Interprete.SenzaAttivazione(c.Testo);
        var r = Computer.Cerca(detto, 20);
        if (r == null) return soloSeTrova ? null : ConAltro(new("La ricerca nel computer non mi risponde. Riprova tra poco.", Scena.Confuso));
        if (r.Voci.FirstOrDefault(v => v.Tipo == "conto") is FileTrovato conto) return ConAltro(new($"Fa {conto.Nome}."));
        var voci = r.Voci.Where(v => v.Tipo != "conto").ToList();
        if (voci.Count == 0)
        {
            if (soloSeTrova) return null;
            ultimaRicercaFrase = frasiSentite;
            if (r.Completo && Computer.Filtro.Length > 0) return ConAltro(new($"Non ho trovato niente {DoveFiltro(Computer.Filtro)}.", Scena.Confuso));
            return ConAltro(new(r.Completo ? "Non ho trovato niente nel computer. Prova a dirmelo con altre parole."
                                           : "Sto ancora guardando tutti i file del computer: riprova tra qualche minuto.", Scena.Confuso));
        }
        fileTrovati = voci;
        ultimaRicercaFrase = frasiSentite;
        var n = Testo.Normalizza(detto);
        bool apri = Regex.IsMatch(n, @"^(mi |per favore |puoi |potresti )?(apri|aprimi|avvia|avviami|lancia|fai partire|fammi partire|esegui|vorrei aprire|voglio aprire|mi apri|aprire)\b");
        var primo = voci[0];
        bool netto = voci.Count == 1 || primo.Punti - voci[1].Punti >= 40;
        // nessuna delle cose trovate ha proprio quella parola (errore di battitura, o trovate "per somiglianza"): lo dice
        var simili = ParolaEsatta(detto, voci) ? "" : "Non ho trovato la parola esatta, solo risultati simili. ";
        // non era un comando chiaro: si mostra e si chiede, non si apre niente da solo
        if (chiedi)
        {
            ElencoFileMostrato();
            inAttesa = si => si ? ApriCosa(primo, "Ecco qua.") : ConAltro(new("Va bene. Allora dimmelo con altre parole."));
            attesaFile = inAttesa;
            attesaTesto = risposta => SceltaFile(risposta);
            return new($"{simili}Non ho capito un comando, ma nel computer ho trovato {Descrivi(primo)}{(voci.Count > 1 ? " e altre cose, le vedi qui accanto" : "")}. È questo che cerchi?",
                       Scena.Ascolta, File: voci, FileCercato: r.Capito);
        }
        // un programma o un'impostazione: si apre subito ("apri word", "impostazioni del wifi")
        // senza "apri" un programma non parte da solo: si mostra tutto quello che ha quel nome (il programma e' il primo della lista)
        if (primo.EUnProgramma && apri)
            return ApriCosa(primo, primo.Tipo == "impostazione" ? $"Ecco le impostazioni: {primo.Nome}." : $"Apro {primo.Nome}.");
        if (apri && netto) return ApriCosa(primo, $"Ecco {Descrivi(primo)}.");
        var quante = voci.Count == 1 ? "una cosa" : voci.Count >= 20 ? "tante cose" : $"{voci.Count} cose";
        ElencoFileMostrato();
        if (voci.Count > 1)
        {   // piu' cose: si mostrano accanto al gatto e a voce dice solo che le ha trovate. Non resta nessuna domanda in sospeso
            // (prima restava un "Vuoi che la apra?" mai detto: un "si'" dopo apriva la prima). Per aprirne una si sceglie:
            // "la seconda", "2", "apri la 3"; "aprila" da solo chiede quale
            // (nemmeno il "Ti serve altro?" di prima, se la ricerca e' stata scritta con un tasto acceso)
            inAttesa = null; attesaTesto = null; chiestoAltro = false;
            return new($"{simili}Ho trovato {quante}, le vedi qui accanto. La prima è {Descrivi(primo)}.", File: voci, FileCercato: r.Capito) { Voce = FraseTrovati(simili) };
        }
        // una sola: si mostra e si propone di aprirla
        inAttesa = si => si ? ApriCosa(primo, "Ecco qua.") : ConAltro(new("Va bene."));
        attesaFile = inAttesa;
        attesaTesto = risposta => SceltaFile(risposta);
        return new($"{simili}Ho trovato {quante}, le vedi qui accanto. La prima è {Descrivi(primo)}. Vuoi che la apra?", Scena.Ascolta,
                   File: voci, FileCercato: r.Capito) { Voce = FraseTrovati(simili) };
    }

    static readonly Regex ParoleDiContorno = new(@"^(cerca|cercami|cercare|trova|trovami|trovare|apri|aprimi|aprire|avvia|mostrami|mostra|vedere|fammi|voglio|vorrei|dove|sono|sta|stanno|file|files|documento|documenti|cartella|cartelle|foto|fotografie|immagine|immagini|video|musica|canzone|canzoni|programma|programmi|computer|nel|nella|nei|del|della|dei|delle|dello|con|per|che|una|uno|gli|sul|sulla|tra|fra|mio|mia|miei|mie|quel|quella|quello|quelle|tutti|tutte|favore|ghiotto|ehi|gennaio|febbraio|marzo|aprile|maggio|giugno|luglio|agosto|settembre|ottobre|novembre|dicembre|ieri|oggi|settimana|mese|mesi|anno|anni|scorso|scorsa|scorsi|ultimo|ultima|ultimi|ultime|recente|recenti|estate|inverno|primavera|autunno)$");

    /// <summary>I verbi e le parole di servizio della frase ("leggi la bolletta", "dov'e' la bolletta", "ho perso la bolletta",
    /// "mi serve...", "stampa...", "chiudi..."): dicono cosa farne, non sono la cosa cercata, quindi non devono stare nel nome trovato.</summary>
    static readonly Regex ParoleDiServizio = new(@"^(dov|dove|ecco|qui|qua|cosa|quale|quali|qualche|tutto|hai|abbiamo|hanno|avevo|era|ero|stato|stata|puoi|potresti|riesci|devo|sai|prendi|prendimi|dammi|dimmi|portami|"
        + @"legg\w*|stamp\w*|chiud\w*|apr(?:i|o|a|ire|irmi|ila|ilo|imela|imelo)|cerc(?:o|avo|ando|hi)|trov(?:o|i|are|armi)|ved(?:o|i|iamo)|mostr\w*|guard\w*|serv(?:e|ono|iva|irebbe|irebbero)|pers[oaie]|perd\w*|smarrit\w*|mess[oaie]|mett\w*|salvat[oaie]|scaricat[oaie]|lasciat[oaie]|finit[oaie]|"
        + @"vogli\w*|volevo|bisogno|ricord\w*|esist\w*|trovat[oaie]|ritrov\w*|piacere|grazie|scusa|adesso|ora|subito)$");

    /// <summary>Tra le cose trovate ce n'e' almeno una che ha proprio tutte le parole cercate (nel nome, nella cartella o dentro il documento)?
    /// Se no sono solo "simili": un errore di battitura corretto dal motore, o cose trovate per somiglianza.</summary>
    /// <summary>Le parole che dicono un tipo di file, con le sue estensioni (come nel motore di ricerca): anche l'estensione
    /// conta, quindi "word" e' trovata "esatta" in un .docx, "excel" in un .xlsx, "foto" in un .jpg.</summary>
    static readonly Dictionary<string, string[]> EstensioniDelTipo = new()
    {
        ["word"] = new[] { "doc", "docx", "odt", "rtf" },
        ["excel"] = new[] { "xls", "xlsx", "ods", "csv" },
        ["powerpoint"] = new[] { "ppt", "pptx", "odp" }, ["presentazione"] = new[] { "ppt", "pptx", "odp" }, ["presentazioni"] = new[] { "ppt", "pptx", "odp" },
        ["pdf"] = new[] { "pdf" },
        ["zip"] = new[] { "zip", "rar", "7z", "tar", "gz" }, ["compresso"] = new[] { "zip", "rar", "7z", "tar", "gz" }, ["compressa"] = new[] { "zip", "rar", "7z", "tar", "gz" },
        ["foto"] = Figure, ["fotografie"] = Figure, ["fotografia"] = Figure, ["immagini"] = Figure, ["immagine"] = Figure, ["fotine"] = Figure,
        ["video"] = Filmati, ["filmati"] = Filmati, ["filmato"] = Filmati, ["filmini"] = Filmati,
        ["musica"] = Suoni, ["canzoni"] = Suoni, ["canzone"] = Suoni, ["brani"] = Suoni, ["audio"] = Suoni, ["registrazione"] = Suoni, ["registrazioni"] = Suoni,
        ["documenti"] = Carte, ["documento"] = Carte,
    };
    static string[] Figure => new[] { "jpg", "jpeg", "png", "gif", "bmp", "heic", "heif", "webp", "tif", "tiff", "raw", "cr2", "nef" };
    static string[] Filmati => new[] { "mp4", "mov", "avi", "mkv", "wmv", "m4v", "3gp", "mpg", "mpeg", "webm" };
    static string[] Suoni => new[] { "mp3", "wav", "m4a", "flac", "ogg", "wma", "aac", "opus" };
    static string[] Carte => new[] { "pdf", "doc", "docx", "odt", "rtf", "txt", "xls", "xlsx", "ods", "ppt", "pptx", "odp" };

    static bool DelTipo(string parola, FileTrovato v)
    {
        if (v.Tipo != "file" || !EstensioniDelTipo.TryGetValue(parola, out var est)) return false;
        int punto = v.Nome.LastIndexOf('.');
        return punto >= 0 && est.Contains(v.Nome[(punto + 1)..].ToLowerInvariant());
    }

    internal static bool ParolaEsatta(string detto, IReadOnlyList<FileTrovato> voci)
    {
        static string Piatto(string x) => Regex.Replace(Testo.SenzaAccenti(x.ToLowerInvariant()), @"[^a-z0-9]+", " ").Trim();
        var parole = Piatto(detto).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => !ParoleDiContorno.IsMatch(w) && !ParoleDiServizio.IsMatch(w)).ToList();
        if (parole.Count == 0) return true;                     // "le foto del 2024": non c'e' una parola da trovare
        if (parole.All(w => Regex.IsMatch(w, @"^\d+$"))) return true;
        var unita = string.Concat(parole);                      // "c lion" → "clion"
        var lunghe = parole.Where(w => w.Length >= 3 && !Regex.IsMatch(w, @"^\d+$")).ToList();
        // solo parole corte ("jk", "j"): allora contano quelle, come inizio di una parola del nome (senno' ogni ricerca di una o
        // due lettere sarebbe "solo risultati simili")
        var corte = lunghe.Count == 0 ? parole.Where(w => !Regex.IsMatch(w, @"^\d+$")).ToList() : new List<string>();
        foreach (var v in voci)
        {
            if (v.Perche.Contains("testo")) return true;        // trovata dentro il documento
            var dove = Piatto(v.Nome + " " + v.Cartella);
            if (unita.Length >= 3 && dove.Replace(" ", "").Contains(unita)) return true;
            // una frase: devono esserci TUTTE le parole nella stessa cosa trovata ("bolletta enel" con solo "bolletta" e' un simile)
            // (anche l'estensione conta: "word" c'e' in un .docx, "excel" in un .xlsx)
            if (lunghe.Count > 0 && lunghe.All(w => dove.Contains(w) || DelTipo(w, v))) return true;
            if (corte.Count > 0 && corte.All(w => (" " + dove).Contains(" " + w))) return true;
        }
        return false;
    }

    static readonly Regex ScegliFile = new(@"^(?:si |ok |e |allora |dai |no )?(?:apri|aprimi|apra|aprila|aprilo|fammi vedere|mostrami|voglio|vorrei|prendi)?\s*(?:il |lo |la |l |quello |quella |i |le )?(prim|second|terz|quart|quint|sest|settim|ottav|non|decim|ultim)[oaie](?: file| cartella| foto| documento| programma| della lista| dell elenco)?(?: per favore| grazie)?$");
    static readonly Regex ScegliFilePerData = new(@"^(?:si |ok |e |allora |dai |no )?(?:apri|aprimi|apra|aprila|aprilo|fammi vedere|mostrami|voglio|vorrei|prendi)?\s*(?:il |lo |la |l |quello |quella )?(piu recente|piu nuov[oa]|piu vecchi[oa]|meno recente)(?: file| cartella| foto| documento| programma| della lista| dell elenco)?(?: per favore| grazie)?$");
    // ("no, la seconda" dopo "La prima e'... Vuoi che la apra?": non la prima, quella)
    // come ScegliFile, ma dopo l'ordinale puo' esserci il nome della cosa ("apri la seconda bolletta")
    static readonly Regex ScegliFileConNome = new(@"^(?:si |ok |e |allora |dai |no )?(?:apri|aprimi|apra|aprila|aprilo|fammi vedere|mostrami|voglio|vorrei|prendi)?\s*(?:il |lo |la |l |quello |quella |i |le )?(prim|second|terz|quart|quint|sest|settim|ottav|non|decim|ultim)[oaie] (.+?)(?: per favore| grazie)?$");
    /// <summary>"Vuoi che la apra?" -> "aprila", "aprilo", "apri", "apri pure", "fammela vedere", "voglio che la apra": e' un si'.</summary>
    static readonly Regex ApriQuella = new(@"^(?:(?:si|ok|e|allora|dai|certo|va bene)\s+)*(?:apri|aprila|aprilo|aprimela|aprimelo|aprimi|apri quella|apri quello|apri questa|apri questo|aprire|fammela vedere|fammelo vedere|fammela aprire|fammelo aprire|mostramela|mostramelo|voglio che (?:tu )?(?:la|lo) apra|(?:voglio|vorrei) aprirl[ao]|aprila tu|aprilo tu)(?: pure| subito| adesso)?(?: per favore| grazie| dai)?$");
    /// <summary>"aprile", "aprili", "aprile tutte" dette davanti a un elenco: il verbo aprire con "le"/"li" (non il mese di aprile).</summary>
    static readonly Regex AprileElenco = new(@"^(?:(?:si|ok|e|allora|dai|certo|va bene)\s+)*(?:aprile|aprili)( tutte| tutti| tutte quante| tutti quanti)?(?: pure| subito| adesso)?(?: per favore| grazie| dai)?$");
    /// <summary>"non aprirla", "no non voglio che la apra": e' un no.</summary>
    static readonly Regex NonAprire = new(@"^(?:(?:no|nono|ma no)\s+)*(?:non (?:la |lo )?(?:aprire|aprirla|aprirlo|apri|apra)|non voglio(?: che (?:tu )?(?:la|lo) apra| aprirl[ao])?|non serve(?: aprirl[ao])?|non importa)(?: grazie| per ora| adesso)?$");
    static string NomePiatto(FileTrovato f) => " " + Regex.Replace(Testo.SenzaAccenti((f.Nome + " " + f.Cartella.TrimEnd('\\', '/').Split('\\', '/')[^1]).ToLowerInvariant()), @"[^a-z0-9]+", " ").Trim() + " ";

    /// <summary>La risposta all'elenco delle cose trovate nel computer: "la seconda", "apri la terza", "l'ultima" aprono quella;
    /// "aprila", "apri pure", "apri referto emocromo" aprono la prima (o quella con quel nome); "non aprirla" e' un no.
    /// domandaAperta = "Vuoi che la apra?" e' ancora in sospeso (senno' l'elenco e' solo ancora li' accanto).</summary>
    Risposta? SceltaFile(string risposta, bool domandaAperta = true)
    {
        if (fileTrovati is not { Count: > 0 } l) return null;
        var n = Testo.Normalizza(Interprete.SenzaAttivazione(risposta));
        if (EcoForte) return null;
        // "Vuoi che la apra?" (una cosa sola trovata) e' ancora in sospeso: li' "aprila" e' un si'
        bool domandaSullaPrima = inAttesa != null && ReferenceEquals(inAttesa, attesaFile);
        n = Regex.Replace(Regex.Replace(n, @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
        // la frase deve ESSERE la scelta ("la seconda", "apri l'ultimo"): "per la prima volta in Italia" non apre niente
        var m = ScegliFile.Match(n);
        // (non se e' un pezzo della sua frase risentito: "la prima bolletta enel" l'ha appena detto lui)
        if (!m.Success && !PezzoEco && ScegliFileConNome.Match(n) is { Success: true } mn
            && (mn.Groups[1].Value == "ultim" ? l.Count - 1 : Array.IndexOf(OrdinaliFile, mn.Groups[1].Value)) is var k && k >= 0 && k < l.Count
            && mn.Groups[2].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => NomePiatto(l[k]).Contains(" " + w + " ") || w.Length >= 4 && NomePiatto(l[k]).Contains(" " + w[..^1]))) m = mn;
        if (m.Success)
        {
            int i = m.Groups[1].Value == "ultim" ? l.Count - 1 : Array.IndexOf(OrdinaliFile, m.Groups[1].Value);
            // fuori lista: la domanda resta aperta ("la terza" -> "ce ne sono solo 2" -> "la seconda")
            if (i < 0 || i >= l.Count) { domandaElenco = attesaTesto = r2 => SceltaFile(r2); return new(SoloTante(l.Count), Scena.Ascolta); }
            inAttesa = null;
            return ApriCosa(l[i], "Ecco qua.");
        }
        // per numero: "2", "il 2", "la 2", "numero 2", "la numero due", "due", "apri il 2" (come cliccare quella riga)
        if (!PezzoEco && Elenchi.Quale(risposta) is { Ordinale: false } perNumero && NumeroVale(perNumero, domandaAperta))
        {
            if (perNumero.Numero > l.Count) { domandaElenco = attesaTesto = r2 => SceltaFile(r2); return new(SoloTante(l.Count), Scena.Ascolta); }
            inAttesa = null;
            return ApriCosa(l[perNumero.Numero - 1], "Ecco qua.");
        }
        // "la piu' vecchia", "apri il piu' recente": secondo la data delle cose dell'elenco
        if (!PezzoEco && ScegliFilePerData.Match(n) is { Success: true } perData && l.Where(f => f.Data != null).ToList() is { Count: > 0 } conData)
        {
            bool vecchia = perData.Groups[1].Value.StartsWith("piu vecchi") || perData.Groups[1].Value == "meno recente";
            inAttesa = null;
            return ApriCosa(vecchia ? conData.MinBy(f => f.Data)! : conData.MaxBy(f => f.Data)!, "Ecco qua.");
        }
        // "aprila", "apri", "aprimela" senza dire quale: con una cosa sola (o alla domanda "Vuoi che la apra?") si apre quella;
        // con piu' cose non si sceglie la prima di nascosto, si chiede il numero
        if (ApriQuella.IsMatch(n))
        {
            if (l.Count > 1 && !domandaSullaPrima) return ChiediQuale();
            inAttesa = null; return ApriCosa(l[0], "Ecco qua.");
        }
        // "aprile", "aprili tutti" davanti all'elenco (la domanda aperta, o l'elenco ancora sullo schermo): apri + le (quelle
        // dell'elenco), non il mese. "aprile" con piu' cose e' come "aprila": si chiede quale; "aprile tutte" lo dice: una alla volta
        if ((domandaAperta || ElencoDavanti) && AprileElenco.Match(n) is { Success: true } tutte)
        {
            if (l.Count > 1 && !domandaSullaPrima && !tutte.Groups[1].Success) return ChiediQuale();
            inAttesa = null; return ApriCosa(l[0], tutte.Groups[1].Success && l.Count > 1 ? "Ne apro una alla volta: ecco la prima." : "Ecco qua.");
        }
        if (domandaAperta && NonAprire.IsMatch(n)) { inAttesa = null; return ConAltro(new("Va bene.")); }
        // "apri referto emocromo": il nome (o un pezzo del nome) di una delle cose dell'elenco
        if (Regex.Match(n, @"^(?:(?:si|ok|e|allora|dai)\s+)*(?:apri|aprimi|apra|fammi vedere|mostrami)\s+(?:il |lo |la |l |i |le |gli |quello |quella )?(.+?)(?: per favore| grazie)?$") is { Success: true } ma)
        {
            var parole = ma.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 3 && !ParoleDiContorno.IsMatch(w)).ToList();
            if (parole.Count > 0 && l.FirstOrDefault(f => parole.All(w => NomePiatto(f).Contains(" " + w + " "))) is FileTrovato quello)
            { inAttesa = null; return ApriCosa(quello, "Ecco qua."); }
        }
        return null;
    }

    Risposta ApriCosa(FileTrovato f, string testo)
    {
        Computer?.Aperto(f.Percorso);
        return ConAltro(new(testo, Azione: Azione.Apri, Dato: f.Apri));
    }

    // ---------------------------------------------------------------- scegliere dall'elenco dei risultati
    bool numeroNo;      // per questa frase c'era un'altra domanda aperta: un numero da solo non sceglie dall'elenco
    static readonly Regex NienteDaAprire = new(@"^(?:no|niente|nulla|nessun[oa]|lascia stare|lascia perdere|annulla|basta|non importa|no niente|no grazie|niente grazie)$");
    /// <summary>"la quinta" con tre cose nell'elenco: dice quante sono.</summary>
    static string SoloTante(int quante) => quante == 1 ? "Nella lista ce n'è una sola." : $"Nella lista ce ne sono solo {quante}.";
    /// <summary>Un numero sceglie dall'elenco? Sempre se risponde a una domanda sull'elenco ("Quale? Dimmi il numero.") o se la frase
    /// lo dice chiaro ("apri il 2", "la numero due"). Un numero da solo ("2", "il 2", "due") solo con l'elenco sullo schermo e
    /// senza un'altra domanda aperta: senza elenco "il 2" resta il giorno 2, e dopo "A che ora?" resta l'ora.</summary>
    bool NumeroVale(Elenchi.Scelta s, bool domandaAperta) => domandaAperta || s.Esplicita || ElencoDavanti;
    /// <summary>L'elenco dei risultati si vede ancora e non c'e' un'altra domanda aperta: le parole corte ("2", "aprile") parlano di quello.</summary>
    bool ElencoDavanti => !numeroNo && ElencoSulloSchermo && !ForseEco;

    /// <summary>Un "si'" e basta ("sì", "ok", "va bene", "sì grazie": TUTTA la frase e' un si') quando non c'e' nessuna domanda
    /// aperta - nemmeno "Ti serve altro?" - ma accanto al gatto c'e' ancora l'elenco di PIU' cose trovate nel computer: non dice
    /// quale aprire. Prima rispondeva "Ok! Ti serve altro?" come se l'elenco non ci fosse; adesso, come per "aprila", si chiede
    /// il numero. Con l'elenco chiuso, con una cosa sola ("Vuoi che la apra?") o senza elenco resta com'era.
    /// (Per l'elenco degli appuntamenti del tasto Calendario non cambia: li' il "si'" resta un si' senza domanda.)</summary>
    bool SiDavantiAllElenco(string frase, DateTime ora) =>
        !PromemoriaAttivo && !ForseEco && !PezzoEco && ElencoSulloSchermo && inAttesa == null && attesaTesto == null && !chiestoAltro
        && appTrovati == null && fileTrovati is { Count: > 1 } && ora - fileTrovatiT < TimeSpan.FromMinutes(10)
        && Interprete.SoloRisposta(frase);

    /// <summary>"aprila" con piu' cose nell'elenco: si chiede quale. Poi vale una scelta ("2", "la seconda", il nome) o "niente".</summary>
    Risposta ChiediQuale()
    {
        inAttesa = null;
        domandaElenco = attesaTesto = risposta =>
        {
            if (EcoForte) return null;
            if (NienteDaAprire.IsMatch(Elenchi.Piatta(risposta))) return ConAltro(new("Va bene."));
            if ((appTrovati != null ? SceltaAppuntamento(risposta) : SceltaFile(risposta)) is Risposta scelta) return scelta;
            // "si'" e basta non dice quale: si richiede (mai la prima di nascosto)
            return !PezzoEco && Interprete.Capisci(risposta, adesso()).Tipo == Tipo.Conferma ? ChiediQuale() : null;
        };
        return new("Quale? Dimmi il numero.", Scena.Ascolta);
    }

    /// <summary>C'e' un elenco di risultati accanto al gatto e la frase sceglie da quello ("2", "la seconda", "aprila"):
    /// con un tasto filtro acceso non e' un'altra ricerca.</summary>
    bool SceltaDallElenco(string frase, DateTime ora)
    {
        bool file = fileTrovati is { Count: > 0 } && ora - fileTrovatiT < TimeSpan.FromMinutes(10);
        bool posta = mailTrovate is { Count: > 0 } && ora - ultimaMailT <= TimeSpan.FromMinutes(10);
        bool app = appTrovati is { Count: > 0 } && ora - appTrovatiT < TimeSpan.FromMinutes(10);
        if (!file && !posta && !app) return false;
        if (Elenchi.Quale(frase) is { } q) return q.Ordinale || q.Esplicita || ElencoSulloSchermo;
        var n = Elenchi.Piatta(frase);
        return ApriQuella.IsMatch(n) || (file && (ScegliFile.IsMatch(n) || ScegliFilePerData.IsMatch(n) || ElencoSulloSchermo && AprileElenco.IsMatch(n)));
    }

    /// <summary>Per l'app, mentre si scrive con l'elenco vero dei risultati sullo schermo: quello che e' scritto e' (o puo' ancora
    /// diventare) una scelta da quell'elenco ("2", "il 2", "la sec...", "apri la 3")? Allora l'elenco resta li' e non si mostrano
    /// risultati provvisori al suo posto.</summary>
    public bool ScriveUnaScelta(string scritto)
    {
        var ora = adesso();
        bool aperto = fileTrovati is { Count: > 0 } && ora - fileTrovatiT < TimeSpan.FromMinutes(10)
                      || mailTrovate is { Count: > 0 } && ora - ultimaMailT <= TimeSpan.FromMinutes(10)
                      || appTrovati is { Count: > 0 } && ora - appTrovatiT < TimeSpan.FromMinutes(10);
        return aperto && Elenchi.ForseScelta(scritto);
    }

    // ================================================================ calendario: cercare tra gli appuntamenti (tasto "Calendario")
    List<Appuntamento>? appTrovati; DateTime appTrovatiT; int appTrovatiFrase = -1;

    /// <summary>Per l'app (i risultati mentre si scrive col tasto Email acceso, senza Invio): le mail con quelle parole, la piu'
    /// recente in alto, TUTTE (non solo le prime 40: l'utente le vuole tutte anche senza Invio). Non cambia niente nel
    /// cervello: l'elenco che lui conosce resta quello dell'ultima ricerca mandata.
    /// Le parole si cercano come sono scritte (anche a meta'); solo se cosi' non c'e' niente si prova a correggerle.</summary>
    public IReadOnlyList<MailTrovata> CercaMailScritte(string testo)
    {
        if (mail == null) return Array.Empty<MailTrovata>();
        var cosa = Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(testo)).Replace('\'', ' '), @"\s+", " ").Trim();
        if (cosa.Length == 0) return Array.Empty<MailTrovata>();
        // un periodo scritto ("2026", "email 2026", "bolletta dicembre 2025", "ieri"): come con Invio sono le mail di quel
        // periodo, non la parola (scrivendo "email 2026" uscivano quelle del 2025 che il 2026 lo nominavano)
        if (PeriodoMail(cosa) is Periodo p)
        {
            var parole = Regex.Replace(SenzaIlPeriodo(cosa, p), @"\s+", " ").Trim();
            if (Posta.Parole(parole).Count == 0) parole = "";
            var nelPeriodo = mail.CercaMentreScrive(parole, TutteLeMail, p.Da, p.A);
            if (nelPeriodo.Count == 0 && parole.Length > 0 && mail.Correggi(parole) is { Length: > 0 } corretta && corretta != parole)
            { parole = corretta; nelPeriodo = mail.CercaMentreScrive(parole, TutteLeMail, p.Da, p.A); }
            if (p.Festa is string festa) nelPeriodo = ConLaParolaDellaFesta(nelPeriodo, parole, festa);
            if (p.AnnoSolo is int annoSolo && parole.Length > 0) nelPeriodo = ConLaParolaDellaFesta(nelPeriodo, parole, annoSolo.ToString());
            return nelPeriodo;
        }
        if (Posta.Parole(cosa).Count == 0) return Array.Empty<MailTrovata>();
        var l = mail.CercaMentreScrive(cosa, TutteLeMail);
        if (l.Count == 0 && mail.Correggi(cosa) is { Length: > 0 } giusta && giusta != cosa) l = mail.CercaMentreScrive(giusta, TutteLeMail);
        return l;
    }

    /// <summary>Per l'app (i risultati mentre si scrive col tasto Calendario acceso): gli appuntamenti con quelle parole,
    /// prima quelli che devono venire, poi quelli passati. Non cambia niente nel cervello.</summary>
    public IReadOnlyList<Appuntamento> CercaAppuntamenti(string testo) => UnaPerSerie(Elenchi.CercaAppuntamenti(TuttiPerCercare(adesso()), testo, adesso()));

    /// <summary>"domani alle 17 devi andare dal dentista"; per uno gia' passato "martedì 3 novembre alle 10, dal dentista".</summary>
    static string DiceAppuntamento(Appuntamento a, DateTime ora) =>
        a.Inizio >= ora ? $"{Frasi.Quando(a.Inizio, ora)} {Frasi.Hai(a.Titolo)}" : $"{Frasi.Quando(a.Inizio, ora)}, {Frasi.Breve(a.Titolo)}";

    /// <summary>Col tasto Calendario acceso quello che si scrive (o si cerca a voce) si cerca SOLO tra gli appuntamenti, futuri e
    /// passati. I trovati si mostrano nella finestra dei risultati; una riga si sceglie col clic o col numero e apre il
    /// calendario su quel giorno.</summary>
    Risposta CercaCalendario(string frase)
    {
        if (EcoSenzaRichiesta(frase)) return NonCapito();
        var ora = adesso();
        chiestoAltro = false;      // e' una richiesta nuova: il "Ti serve altro?" di prima ha avuto la sua risposta
        ultimaRicercaFrase = frasiSentite;
        var cosa = InizioCerca.Replace(Interprete.SenzaAttivazione(frase), "").Trim(' ', '.', '?', '!', ',');
        var l = UnaPerSerie(Elenchi.CercaAppuntamenti(TuttiPerCercare(ora), cosa, ora)).Take(40).ToList();
        if (l.Count == 0) return ConAltro(new($"Non ho trovato niente {DoveFiltro("calendario")}.", Scena.Confuso));
        appTrovati = l; appTrovatiT = ora; appTrovatiFrase = frasiSentite;
        fileTrovati = null; mailTrovate = null; ultimaMail = null; restringiAperto = false;
        inAttesa = null; attesaTesto = null;
        if (l.Count == 1)
            return ConAltro(new($"Ho trovato un appuntamento: {DiceAppuntamento(l[0], ora)}.{(l[0].SiRipete is string comeRipete ? $" Si ripete {comeRipete}." : "")}") { Appuntamenti = l, AppuntamentiCercati = cosa });
        return new(FraseTrovati()) { Appuntamenti = l, AppuntamentiCercati = cosa };
    }

    /// <summary>La riga scelta tra gli appuntamenti trovati: si dice quando e' e il calendario si apre su quel giorno
    /// (come cliccare la riga).</summary>
    Risposta ApriAppuntamento(Appuntamento trovato, DateTime ora)
    {
        if (arch.PerId(trovato.Id) is not { Cancellato: false } a) return ConAltro(new("Quell'appuntamento non c'è più."));
        return ConAltro(new(Frasi.Maiuscola(DiceAppuntamento(a, ora)) + ".", Calendario: DateOnly.FromDateTime(a.Inizio), Evidenzia: a.Id));
    }

    /// <summary>La scelta dall'elenco degli appuntamenti trovati: "2", "il secondo", "apri la 3", "l'ultimo"; "aprilo" da solo
    /// apre quello (se e' uno) o chiede quale. domandaAperta = risponde a "Quale? Dimmi il numero.".</summary>
    Risposta? SceltaAppuntamento(string risposta, bool domandaAperta = true)
    {
        if (appTrovati is not { Count: > 0 } l || EcoForte) return null;
        var ora = adesso();
        if (Elenchi.Quale(risposta) is { } q && (q.Ordinale || NumeroVale(q, domandaAperta)))
        {
            int i = q.Ultimo ? l.Count - 1 : q.Numero - 1;
            if (i >= l.Count) { domandaElenco = attesaTesto = r2 => SceltaAppuntamento(r2); return new(SoloTante(l.Count), Scena.Ascolta); }
            return ApriAppuntamento(l[i], ora);
        }
        var n = Elenchi.Piatta(risposta);
        if (ApriQuella.IsMatch(n)) return l.Count > 1 ? ChiediQuale() : ApriAppuntamento(l[0], ora);
        if (domandaAperta && NonAprire.IsMatch(n)) return ConAltro(new("Va bene."));
        return null;
    }

    // ================================================================ scritto nella barra: e' un appuntamento?
    /// <summary>
    /// Quello che e' scritto nella barra, se si preme Invio adesso, fa partire un appuntamento nuovo? (E' anche la regola con cui
    /// Invio decide.) Serve all'app per mostrare, mentre si scrive, la riga "Segna nel calendario: ..." in cima ai risultati.
    /// No con un tasto filtro acceso (li' si cerca soltanto), mentre risponde a una domanda, se sceglie dall'elenco, e per un
    /// giorno o un mese da soli ("domani", "gennaio": sono gli impegni di quel giorno). Non cambia niente nel cervello.
    /// promemoria = il gatto sta bussando per un promemoria (li' quello che si scrive risponde al promemoria).
    /// </summary>
    public Comando? AppuntamentoScritto(string scritto, bool promemoria = false)
    {
        // (alla domanda "Vuoi che la apra?" una frase cosi' non risponde: Invio segna l'appuntamento, quindi la riga c'e')
        bool domandaFile = inAttesa != null && ReferenceEquals(inAttesa, attesaFile);
        if (FiltroCerca.Length > 0 || promemoria || !domandaFile && (inAttesa != null || attesaTesto != null)) return null;
        var ora = adesso();
        if (Testo.Normalizza(scritto).Length < 3 || SceltaDallElenco(scritto, ora)) return null;
        (string tipo, float sicurezza)? k = null;
        try { k = Classificatore?.Invoke(scritto); } catch { }
        if (Interprete.AppuntamentoScritto(scritto, ora, k?.tipo, k?.sicurezza ?? 0) is not Comando c) return null;
        if (Periodo.SoloMese(Interprete.SenzaAttivazione(scritto)) != null || GiornoDaSolo(scritto, ora) != null) return null;
        // un giorno o un'ora gia' passati ("ieri dentista alle 5"): Invio risponde "Mi sembra una data gia' passata", non segna niente
        if (c.Data is { Inesistente: null } d && (d.HaData && d.HaOra ? d.Quando < ora.AddMinutes(-1) : d.HaData && d.Quando.Date < ora.Date)) return null;
        // subito dopo aver segnato un appuntamento, "no, alle 11" e "avvisami alle 9" parlano di quello: non ne fanno uno nuovo
        if (ultimoCreato != null && ora - ultimoCreatoAlle < TimeSpan.FromMinutes(15)
            && (string.IsNullOrWhiteSpace(c.Argomento) || Interprete.SenzaCorrezione(scritto).Trim() != scritto.Trim())) return null;
        return c;
    }

    /// <summary>Il testo della riga del calendario mentre si scrive: "Segna nel calendario: dentista, domani alle 17".
    /// Quello che Invio chiedera' ancora non si indovina, si scrive com'e' stato scritto: "alle 5" senza mattina ne' sera resta
    /// "alle 5" (Invio chiede "Di mattina o di sera?"), "martedi' 21" quando il 21 e' lunedi' resta "martedì 21" (Invio chiede
    /// quale dei due giorni).</summary>
    public static string RigaCalendario(Comando c, DateTime ora)
    {
        // un impegno che si ripete: la riga dice come si ripete ("ginnastica, ogni lunedì alle 9")
        if (RigaSerie(c, ora) is string siRipete) return siRipete;
        // due appuntamenti scritti insieme ("pastiglia domani alle 8 e alle 20"): la riga li dice tutti e due
        if (c.Tipo == Tipo.NuovoAppuntamento && c.Ripete == null && DueDaSoli(c, ora) is var (primo, secondo, _))
            return "Segna nel calendario: " + RigaDiPiu(new() { primo, secondo }, ora);
        var d = c.Data;
        var quando = "";
        if (d != null && d.Inesistente == null)
        {
            var q = OraDaChiedere(d, ora) ? d.Quando.AddHours(-12) : d.Quando;
            var giorno = !d.HaData ? ""
                : DataOra.DueGiorni(d, ora) != null && d.NomeENumero is var (nome, numero, mese, anno)
                    ? $"{Testo.It.DateTimeFormat.GetDayName((DayOfWeek)nome)} {numero}{(mese is int me ? " " + Testo.It.DateTimeFormat.GetMonthName(me) : "")}{(anno is int an ? " " + an : "")}"
                    : Frasi.Giorno(DateOnly.FromDateTime(q), ora);
            quando = string.Join(" ", new[] { giorno, d.HaOra ? Frasi.Ora(q) : "" }.Where(x => x.Length > 0));
        }
        var dopo = string.Join(", ", new[] { (c.Argomento ?? "").Trim(), quando }.Where(x => x.Length > 0));
        return dopo.Length > 0 ? "Segna nel calendario: " + dopo : "Segna nel calendario";
    }

    /// <summary>"la bolletta Enel luce novembre 2026, nella cartella Bollette", "la cartella Natale 2025", "il programma Word".</summary>
    static string Descrivi(FileTrovato f)
    {
        var nome = f.Tipo == "file" ? System.IO.Path.GetFileNameWithoutExtension(f.Nome) : f.Nome;
        nome = Regex.Replace(nome.Replace('_', ' ').Replace('-', ' '), @"\s+", " ").Trim();
        var dove = f.Cartella.TrimEnd('\\', '/').Split('\\', '/')[^1];
        return f.Tipo switch
        {
            "cartella" => $"la cartella {nome}",
            "app" => $"il programma {nome}",
            "impostazione" => $"l'impostazione {nome}",
            _ => string.IsNullOrEmpty(dove) ? $"\"{nome}\"" : $"\"{nome}\", nella cartella {dove}",
        };
    }

    /// <summary>Chi manda e a chi, gia' detti per restringere ("ebay" e poi "il mittente"): valgono finche' si restringe quell'elenco.</summary>
    sealed record ChiMail(string? Da = null, string? A = null)
    {
        public bool Vuoto => Da == null && A == null;
    }

    /// <summary>La frase che propone di restringere. La prima volta elenca tutto ("dimmi mittente, destinatario o data
    /// indicativa"); dopo che il campo e' gia' stato ristretto dice "ulteriormente" e chiede solo quello che manca ancora
    /// ("dimmi anche il destinatario"). Se non manca piu' niente, nessuna frase.</summary>
    static string DomandaRestringi(bool anchePeriodo, bool ancora = false, ChiMail? chi = null)
    {
        var manca = new List<string>();
        if (chi?.Da == null) manca.Add("mittente");
        if (chi?.A == null) manca.Add("destinatario");
        if (anchePeriodo) manca.Add("data indicativa");
        if (manca.Count == 0) return "";
        var elenco = manca.Count == 1 ? (manca[0] == "data indicativa" ? "una data indicativa" : "il " + manca[0])
                                      : string.Join(", ", manca.Take(manca.Count - 1)) + " o " + manca[^1];
        return ancora ? $"Se vuoi che restringa il campo ulteriormente dimmi anche {elenco}." : $"Se vuoi che restringa il campo dimmi {elenco}.";
    }

    /// <summary>Dopo "Vuoi che restringa il campo?": "si'" -> dimmi; "no" -> va bene; "di novembre", "mandata da Mario",
    /// "a Luigi", "c'e' la parola bolletta", "di novembre da Enel" -> rifa' la ricerca con tutto insieme.</summary>
    void AspettaRestringi(string cosa, Periodo? p, ChiMail? chi = null)
    {
        restringiAperto = true;
        attesaTesto = risposta => Restringi(risposta, cosa, p, chi);
        inAttesa = si =>
        {
            if (!si) return ConAltro(new("Va bene."));
            restringiAperto = true;
            attesaTesto = risposta => Restringi(risposta, cosa, p, chi);
            return new("Dimmi pure: il periodo, chi te la manda o a chi la mandi, oppure una parola.", Scena.Ascolta);
        };
        attesaRestringi = inAttesa;
    }
    bool restringiAperto;
    Func<bool, Risposta>? attesaRestringi;        // il si'/no della domanda del restringere
    /// <summary>La domanda del restringere e' finita (ha chiesto altro sulle mail trovate, o ne ha aperta una).</summary>
    void FineRestringi()
    {
        if (inAttesa != null && ReferenceEquals(inAttesa, attesaRestringi)) inAttesa = null;
        if (restringiAperto) attesaTesto = null;
        restringiAperto = false;
    }
    int restringiFalliti;      // parole dette senza nome che non hanno trovato niente, dall'ultima ricerca riuscita

    static readonly Regex Riempitivi = new(@"\b(mandata|mandato|mandate|inviata|inviato|spedita|spedito|scritta|scritto|ricevuta|ricevuto|arrivata|arrivato|"
        + @"mittente|destinatario|destinataria|indirizzata|indirizzato|parola|parole|chiave|oggetto|parla|parlava|riguarda|riguardava|"
        + @"c era|c e|ce|ci|era|erano|e|l ho|ho|io|lui|lei|me|mi|che|dentro|con|si|sì|ok|allora|dovrebbe|essere|forse|credo|penso|tipo|"
        + @"una|un|uno|il|lo|la|le|gli|i|l|di|da|dal|dalla|dallo|dall|a|al|alla|allo|all|ai|alle|del|della|dello|dell|dei|degli|delle|nel|nell|sul|sull|su|per|o|oppure|quella|quello|questa|questo|quelle|quelli|queste|questi|soltanto|hanno|avevano|"
        + @"mail|email|posta|messaggio|cerca|cercala|cercami|trova|trovala|vuoi|restringi|restringere|campo|anche|pure|solo|dimmi|chi|qui|qua|"
        // le parole-etichetta della sua domanda ("la data indicativa e' novembre"): dicono quale risposta sta dando, non si cercano
        + @"data|date|indicativa|indicativo|indicativamente)\b");

    /// <summary>Riempitivi che sono anche parole vere degli oggetti delle mail ("Ricevuta Enel", "Il tuo ordine e' stato spedito"):
    /// si tolgono solo quando accompagnano un'altra parola ("mandata da Mario"); da sole sono la parola da cercare.</summary>
    static readonly Regex RiempitiviDiContenuto = new(@"^(mandat[aoe]|inviat[aoe]|spedit[aoe]|scritt[aoe]|ricevut[aoe]|arrivat[aoe]|oggetto|messaggio|posta)$");

    // ---- chi manda e a chi, quando si restringe il campo
    static readonly Regex SegniRuolo = new(@"\b(?:(?<da>mittent[ei]|da|dal|dalla|dallo|dall|dai|dagli|dalle)|(?<a>destinatari[oae]?|a|ad|al|alla|allo|all|ai|agli|alle))\b");
    /// <summary>Parole che dicono che quello che segue e' una parola del testo, non una persona ("con la parola rimborso").</summary>
    /// <summary>"di luigi", "quelle di ebay", "le mail dell'enel": chi le ha mandate.</summary>
    static readonly Regex DiQualcuno = new(@"^(?:(?:solo|quell[aeo]|quelli|la|le|una|mail|email|posta|messaggi\w*|letter[ae])\s+)*(?:di|del|della|dello|dei|degli|delle|dell)\s+\S");
    static readonly Regex DiceUnaParola = new(@"\b(parola|parole|scritto|scritta|parla|parlava|parlano|riguarda\w*|oggetto|dentro|contiene|contengono|chiave)\b");

    /// <summary>Divide la risposta in chi manda, a chi, e parole sciolte: "da mario a luigi", "mittente ebay", "ebay è il
    /// destinatario", "mandata a mario rossi", "me l'ha mandata luigi". Le parole senza un segno davanti restano sciolte.</summary>
    internal static (string Da, string A, string Sciolte) RuoliDetti(string n)
    {
        // (dei verbi restano fuori anche gli ausiliari: "me l'ha mandata luigi" -> "luigi")
        static string Pulito(string x) => Regex.Replace(Riempitivi.Replace(Regex.Replace(x, @"\b(ha|aveva|avevo|abbiamo|stata|stato|state|stati|viene|vengono|arriva|arrivano)\b", " "), " "), @"\s+", " ").Trim();
        var segni = SegniRuolo.Matches(n);
        string da = "", a = "", sciolte = Pulito(segni.Count > 0 ? n[..segni[0].Index] : n);
        for (int i = 0; i < segni.Count; i++)
        {
            int inizio = segni[i].Index + segni[i].Length, fine = i + 1 < segni.Count ? segni[i + 1].Index : n.Length;
            var pezzo = Pulito(n[inizio..fine]);
            bool eDa = segni[i].Groups["da"].Success;
            // "ebay è il mittente": il nome sta davanti alla parola
            if (pezzo.Length == 0 && Regex.IsMatch(segni[i].Value, @"^(mittent|destinatar)") && sciolte.Length > 0 && (eDa ? da : a).Length == 0)
            { pezzo = sciolte; sciolte = ""; }
            if (pezzo.Length == 0) continue;
            if (eDa) da = (da + " " + pezzo).Trim(); else a = (a + " " + pezzo).Trim();
        }
        // "me l'ha mandata luigi", "mi ha scritto la banca": chi manda, anche senza "da"
        if (sciolte.Length > 0 && da.Length == 0 && Regex.IsMatch(n, @"\b(?:me|mi|ce|ci) (?:l |la |le |lo |li )?(?:ha|hanno|aveva|avevano) (?:mandat|scritt|inviat|spedit)\w*"))
        { da = sciolte; sciolte = ""; }
        return (da, a, sciolte);
    }

    /// <summary>Che cosa risponde a "… è il mittente o il destinatario?": "da" (la manda), "a" (la riceve), "parola" (non lo sa,
    /// tutti e due, e' una parola del testo: si cerca dappertutto), "no" (lascia stare). Null: non e' una risposta.</summary>
    internal static string? RuoloDetto(string frase)
    {
        var n = Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
        n = Regex.Replace(n, @"^(?:(?:e|ma|allora|si|ok|beh|be|mah|direi|credo|penso|forse|dovrebbe essere|sarebbe)\s+)+", "");
        bool da = Regex.IsMatch(n, @"\bmittent[ei]\b|^(?:da|dal|dalla|dallo|dall|dai|dagli|dalle)\b|\b(?:me|mi|ce|ci) (?:l |la |le |lo |li )?(?:ha|hanno|manda|mandano|scrive|scrivono|aveva|avevano)\b"
            + @"|^(?:l |la |le |lo |li )?(?:ha|hanno) (?:mandat|scritt|inviat|spedit)\w*|^(?:il |la )?prim[oa]$|\b(?:la |le |li |lo )?manda (?:lui|lei)\b|\b(?:la |le |li |lo )?mandano loro\b|^(?:lui|lei|loro)$"
            + @"|^chi (?:la |le |l |li )?(?:manda|ha mandat\w*|scrive)$");
        bool a = Regex.IsMatch(n, @"\bdestinatari[oae]?\b|^(?:a|ad|al|alla|allo|all|ai|agli|alle)\b|\b(?:l |la |le |lo |li |gliel\w* |gli )?(?:ho|abbiamo|avevo) (?:mandat|scritt|inviat|spedit)\w*"
            + @"|\b(?:mando|mandavo|scrivo|scrivevo) io\b|^(?:il |la )?second[oa]$|^io$|^chi (?:la |le |l |li )?riceve$");
        if (da && a) return null;
        if (da) return "da";
        if (a) return "a";
        if (Regex.IsMatch(n, @"^(?:tutti e due|tutte e due|tutti e 2|tutte e 2|entrambi|entrambe|tutti|tutte|sia l uno che l altro|l uno o l altro|l uno e l altro|uno dei due|uno o l altro|"
            + @"non lo so|non so|non saprei|boh|non ricordo|non mi ricordo|non me lo ricordo|e uguale|uguale|fa lo stesso|e lo stesso|non importa|qualsiasi|qualunque|indifferente|"
            + @"nessuno dei due|ne l uno ne l altro|e una parola|una parola|la parola|parola|nel testo|e nel testo|nell oggetto|dentro|e scritto dentro|c e scritto dentro|dentro la mail|dappertutto|ovunque)(?: grazie| dai)?$")) return "parola";
        if (Regex.IsMatch(n, @"^(?:no|niente|nulla|lascia stare|lascia perdere|lascia|annulla|basta|no niente|no grazie|niente grazie)$")) return "no";
        return null;
    }

    /// <summary>La frase dice chi manda o a chi ("mandate da ebay", "quelle che ho mandato a mario", "il mittente è la banca") e non
    /// comincia come una ricerca nuova ("cerca le mail mandate da..."): con la domanda del restringere aperta e' la risposta.</summary>
    static bool DiceChiMandaOAChi(string frase)
    {
        var n = Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
        if (Regex.IsMatch(n, @"^(cerca|cercami|trova|trovami|mostrami|fammi vedere|ci sono|hai)\b")) return false;
        return Regex.IsMatch(n, @"\b(mittent[ei]|destinatari[oae]?)\b|\b(mandat[aoei]|inviat[aoei]|spedit[aoei]|scritt[aoei]) (da|dal|dalla|dall|dallo|dai|dagli|dalle|a|ad|al|alla|allo|all|ai|agli|alle)\b"
            + @"|\b(mi|me l|me le|me la|me li) (ha|hanno) (mandat|scritt|inviat|spedit)\w*");
    }

    Func<string, Risposta?>? attesaRuolo;          // "Ebay è il mittente o il destinatario?"

    /// <summary>Il papa' ha detto un nome senza dire se manda o riceve ("ebay"): non si indovina, si chiede. La risposta decide
    /// come si restringe: "il mittente", "il destinatario"; "non lo so", "tutti e due" -> il nome si cerca dappertutto.</summary>
    Risposta ChiediRuolo(string nome, Func<string, Risposta> poi, string cosa, Periodo? p, ChiMail chi)
    {
        Func<string, Risposta?>? risponde = null;
        risponde = r2 =>
        {
            if (EcoForte) { restringiAperto = true; attesaTesto = attesaRuolo = risponde; return NonCapito(); }
            switch (RuoloDetto(r2))
            {
                case "no": FineRestringi(); return ConAltro(new("Va bene."));
                case string ruolo: return poi(ruolo);
            }
            // la sua domanda risentita ("mittente o destinatario"), o a voce e senza nome parole che non rispondono (la TV,
            // gente che parla): la domanda resta aperta
            if (SuaVoce(r2)) { restringiAperto = true; attesaTesto = attesaRuolo = risponde; vocePropria = true; return NonCapito(); }
            if (SenzaNomeAVoce) { restringiAperto = true; attesaTesto = attesaRuolo = risponde; return NonCapito(); }
            // scritto o detto col nome: un'altra risposta al restringere ("da paypal", "di luglio", "aprila") vale come sempre
            return Restringi(r2, cosa, p, chi);
        };
        if (inAttesa != null && ReferenceEquals(inAttesa, attesaRestringi)) inAttesa = null;
        restringiAperto = true; attesaTesto = attesaRuolo = risponde;
        return new($"{Frasi.Maiuscola(nome)} è il mittente o il destinatario?", Scena.Ascolta);
    }

    Risposta? Restringi(string risposta, string cosa, Periodo? p, ChiMail? chi = null, string? ruoloChiesto = null)
    {
        if (ForseEco && !EcoForte && ApriMail(risposta, adesso()) is Risposta scelta) return scelta;   // "la più recente": una scelta precisa vale
        // "si' restringi il campo", "non voglio che restringa il campo", "no non restringere": ripete le sue parole ma risponde
        // (comincia con un si'/no che lui non ha detto, o e' un comando): si' -> come; no -> va bene
        var nr = Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(risposta)), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
        if (!EcoForte && Regex.IsMatch(nr, @"\brestring\w*"))
        {
            if (Regex.IsMatch(nr, @"^(no|non)\b|\bnon (lo |la |li |mi |ti )?(voglio|serve|restring\w*|importa|occorre|devi)\b"))
            { FineRestringi(); return ConAltro(new("Va bene.")); }
            bool conSi = Regex.IsMatch(nr, @"^(si|ok|okay|certo|va bene|dai|allora|voglio|vorrei)\b");
            var altroDetto = Riempitivi.Replace(Regex.Replace(nr, @"\b(restring\w*|voglio|vorrei|certo|va bene|okay|dai|ricerca|grazie|per favore|per piacere)\b", " "), " ").Trim();
            // ("restringi il campo": l'ordine, che lui non ha detto cosi' - ha detto "restringa" - e' del papa')
            bool ordine = ultimaDetta != null && Regex.Match(nr, @"^(?:(?:e|allora|dai)\s+)*(restringi\w*)\b") is { Success: true } ord
                && !MentreParla.Parole(ultimaDetta.Testo).Contains(ord.Groups[1].Value);
            if ((conSi || ordine || !PezzoEco) && altroDetto.Length == 0)
            {
                inAttesa = null; restringiAperto = true; attesaTesto = r2 => Restringi(r2, cosa, p, chi);
                return new("Dimmi pure: il periodo, chi te la manda o a chi la mandi, oppure una parola.", Scena.Ascolta);
            }
        }
        if (EcoForte || PezzoEco && Periodo.Trova(risposta, adesso()) == null)
        {   // la sua voce risentita (un periodo, che e' quello che ha chiesto, vale): la domanda resta aperta, niente ricerca nuova
            restringiAperto = true; attesaTesto = r2 => Restringi(r2, cosa, p, chi, ruoloChiesto);
            return NonCapito();
        }
        restringiAperto = false;
        var ora = adesso();
        // "si', di dicembre", "ok, quelle di Mario": il si' davanti non conta
        risposta = Regex.Replace(Interprete.SenzaAttivazione(risposta), @"^\s*(?:s[iì]|ok|certo|allora|va bene)\W+(?=\w+\W+\w|di |da |a |del |dal |della )", "", RegexOptions.IgnoreCase);
        var n = Testo.Normalizza(Interprete.SenzaAttivazione(risposta));
        n = Regex.Replace(Regex.Replace(n, @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
        // "aprila", "ce ne sono altre?", "no, paypal": ci pensano le solite regole
        if ((ApriMail(risposta, ora) ?? AltreMail(risposta, ora) ?? CorreggiMail(risposta, ora)) is Risposta solita) return solita;
        // "grazie" da solo: "Prego!", come dappertutto (la domanda del restringere e' finita)
        if (Regex.IsMatch(n, @"^(grazie|grazie mille|grazie tante|mille grazie|ti ringrazio)( ghiotto)?$"))
        {
            inAttesa = null;
            return ConAltro(new("Prego!"));
        }
        // "ok", "ho capito" mentre guarda la lista: non vuole restringere
        if (Regex.IsMatch(n, @"^(no )?(ok|okay|ok ok|va bene|ho capito|ho visto|perfetto|bene|grazie|ok grazie|va bene grazie|va bene cosi|cosi va bene|ok cosi|cosi e perfetto|cosi va benissimo|va benissimo|basta cosi grazie|non serve|non c e bisogno)( grazie)?$"))
        {
            inAttesa = null;
            return ConAltro(new("Va bene."));
        }
        // "le ultime", "le piu' recenti", "quelle nuove": sono gia' quelle (o si rifa' con le ultime)
        if (Regex.IsMatch(n, @"^(?:si |ok |allora )?(?:le |quelle |l )?(?:ultime|ultima|piu recenti|piu recente|recenti|nuove|di oggi|arrivate oggi)(?: mail| email| e mail| arrivate)?$"))
        { inAttesa = null; return CercaMailCon(cosa.Length > 0 && !Regex.IsMatch(cosa, @"^(ultime|nuove|recenti)$") ? cosa : "", p, ultime: true); }
        var c = Interprete.Capisci(risposta, ora);
        // (nemmeno un saluto - "arrivederci", "a domani" - e' una parola con cui restringere, anche adesso che non chiude piu' la conversazione)
        if (c.Tipo is Tipo.Conferma or Tipo.Rifiuto or Tipo.Dormi or Tipo.Grazie or Tipo.Nasconditi or Tipo.Ricompari or Tipo.Insulto
            or Tipo.ChiedeOra or Tipo.CancellaAppuntamento or Tipo.SpostaAppuntamento || c is { Tipo: Tipo.NonCapito, Argomento: Interprete.Saluto }) return null;
        if (Regex.IsMatch(n, @"^(apri|aprila|aprimi|aprimela|leggi|leggimi|fammi vedere la|mostrami la)\b|\baltre\b|^(no|non) |^(la |lo |le )?(apra|apro|aprire)$")) return null;
        // "e quelle di enel?", "e di amazon?", "e la mail della banca?": un'altra ricerca, non restringere questa
        if (Regex.Match(n, @"^(?:e|ma|invece|e invece) (?:quelle |quella |le mail |la mail |le email |la email )?(?:di|da|dal|dalla|dall|del|della|dei|delle)\s+(\w.*)$") is { Success: true } altra
            && Periodo.Trova(risposta, ora) == null && !Regex.IsMatch(altra.Groups[1].Value, @"^(ieri|oggi|questo|questa|quest|ultim|scors|gennaio|febbraio|marzo|aprile|maggio|giugno|luglio|agosto|settembre|ottobre|novembre|dicembre)"))
        { inAttesa = null; return CercaMailCon(altra.Groups[1].Value, null); }
        // "chiudi", "basta cosi'": chiude, non e' una parola da cercare
        if (Regex.IsMatch(n, @"^(ok |allora )?(chiudi|chiudila|chiudile|chiudi tutto|chiudi la mail|chiudi le mail|chiudi la posta|torna indietro|basta cosi|basta)( grazie)?$")) return null;
        // "l'ultima", "la piu' recente", "la seconda", "quella di novembre": vuole aprirne una, non restringere
        if (Regex.IsMatch(n, @"^(?:e |allora |si |ok )?(?:la |l |quella )?(?:prima|seconda|terza|quarta|quinta|ultima|piu recente|piu vecchia|meno recente)(?: mail| email)?$|^(?:e |allora |si |ok )?quella\b.*\ballegat\w*\b")) return null;
        if (Regex.IsMatch(n, @"^(?:e |allora |si |ok )?quella\b") && UnaSolaDelMese(n) != null) return null;
        if (c.Tipo == Tipo.ImpegniDelGiorno && Regex.IsMatch(n, @"\b(appuntament|impegn)")) return null;
        var q = PeriodoMail(risposta);
        var senzaPeriodo = n;
        if (q != null)
            senzaPeriodo = q.AnnoSolo is int annoDetto ? Regex.Replace(n, $@"\b{annoDetto}\b", " ") : SenzaParolePeriodo(n);
        var resto = Regex.Replace(Riempitivi.Replace(senzaPeriodo, " "), @"\s+", " ").Trim();
        chi ??= new ChiMail();
        bool distingue = mail!.DistingueLePersone;
        // "il mittente", "destinatario" e basta: quale dei due vuole dire lo dice, ma non chi e': si chiede
        if (distingue && q == null && resto.Length == 0
            && Regex.Match(n, @"^(?:(?:il|la|lo|l|e|per|solo|dimmi|ti dico|dico|voglio dire|si|ok|allora|anche)\s+)*(?<r>mittente|destinatari[oa])$") is { Success: true } soloRuolo)
        {
            bool eDa = soloRuolo.Groups["r"].Value == "mittente";
            if (inAttesa != null && ReferenceEquals(inAttesa, attesaRestringi)) inAttesa = null;
            restringiAperto = true;
            attesaTesto = r2 => Restringi(r2, cosa, p, chi, eDa ? "da" : "a");
            return new(eDa ? "Chi è il mittente?" : "Chi è il destinatario?", Scena.Ascolta);
        }
        // "ricevuta", "spedito" da soli: tolti i riempitivi non resta niente, ma la risposta ERA quella parola
        if (q == null && resto.Length < 2 && !PezzoEco && n.Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: 1 or 2 } sole
            && sole.All(w => RiempitiviDiContenuto.IsMatch(w))) resto = string.Join(" ", sole);
        if (q == null && resto.Length < 2) return null;
        // senza nome: una frase lunga e libera (la TV, gente che parla), un mugugno di due lettere, o un'altra parola dopo che
        // la prima non ha trovato niente (non si ripete "non trovo niente" a ogni rumore) non sono la risposta
        if (!ConNome && !Scritto && (resto.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length > 2 || SoloSue(resto)
                                     || q == null && (resto.Length < 3 || restringiFalliti > 0 && !Chiamato)))
        {   // senza nome, una frase lunga e libera (la TV, gente che parla) non e' la risposta: la domanda resta aperta
            restringiAperto = true; attesaTesto = r2 => Restringi(r2, cosa, p, chi, ruoloChiesto);
            return NonCapito();
        }
        // da qui la ricerca si rifa': il si'/no della domanda di prima e' finito (se restano piu' mail AspettaRestringi lo riapre;
        // se ne resta una sola si chiude con "Ti serve altro?" e un "si'" dopo non riapre il restringere)
        if (inAttesa != null && ReferenceEquals(inAttesa, attesaRestringi)) inAttesa = null;

        // la ricerca ristretta: le parole (quelle di prima piu' le nuove), il periodo, chi manda e a chi
        Risposta Rifai(ChiMail chiOra, string nuove, string comeDetto)
        {
            var parole = (cosa + " " + nuove).Trim();
            Risposta Cerca(Periodo? per)
            {
                if (nuove.Length == 0 && chiOra.Vuoto) return CercaMailCon(cosa, per, ancora: true);
                var corrette = mail.Correggi(parole);
                IReadOnlyList<MailTrovata> l;
                if (chiOra.Vuoto)
                {
                    l = mail.CercaTutte(corrette, TutteLeMail, per?.Da, per?.A);
                    if (per?.Festa is string festa) l = ConLaParolaDellaFesta(l, corrette, festa);
                    if (per?.AnnoSolo is int annoSolo) l = ConLaParolaDellaFesta(l, corrette, annoSolo.ToString());
                }
                else l = mail.CercaPersone(corrette, chiOra.Da, chiOra.A, TutteLeMail, per?.Da, per?.A);
                // (per "ce ne sono altre?" e per il titolo dell'elenco: le parole e i nomi)
                var cercata = string.Join(" ", new[] { parole, chiOra.Da, chiOra.A }.Where(x => !string.IsNullOrEmpty(x)));
                ultimaMail = cercata; ultimaMailT = adesso(); ultimoPeriodo = per; ultimaMailFrase = frasiSentite;
                var quanto = per != null ? " " + per.Descrizione : "";
                if (l.Count == 0)
                {
                    AspettaRestringi(cosa, p, chi);      // il campo resta com'era prima di questa risposta
                    if (SenzaNomeAVoce) restringiFalliti++;
                    return new($"Con anche {comeDetto}{quanto} non trovo niente. Prova con {(chiOra == chi ? "un'altra parola" : "un altro nome")}, o dimmi \"no\".", Scena.Ascolta);
                }
                if (per != null) quanto = " " + DelPeriodo(per);
                mailTrovate = l;
                var quando = Frasi.DataLunga(l[0].Data, adesso());
                if (l.Count == 1) return ConAltro(new($"Ecco, ne resta una sola, è di {quando}: la vedi qui accanto.", Mail: l, MailCercata: cercata));
                restringiFalliti = 0;
                var testo = $"Ne restano {l.Count}{quanto}, le vedi qui accanto. La più recente è di {quando}.";
                // ha gia' detto tutto (chi manda, a chi, il periodo): non c'e' altro da chiedere
                if (DomandaRestringi(per == null, true, chiOra) is not { Length: > 0 } domanda) return ConAltro(new(testo, Mail: l, MailCercata: cercata));
                AspettaRestringi(parole, per, chiOra);
                return new($"{testo} {domanda}", Scena.Ascolta, Mail: l, MailCercata: cercata);
            }
            return q != null ? ConAnno(risposta, Cerca, q) : Cerca(p);
        }

        // --- chi manda e a chi (con una posta che li distingue): "da mario", "a luigi", "il mittente è ebay" lo dicono; un nome
        // detto da solo, se tra quelle mail e' di qualcuno che manda o riceve, non si indovina: si chiede (deciso dall'utente il
        // 23 dicembre: "non dovrebbe chiedermi ebay è il mittente o il destinatario se non l'ho già specificato io?")
        if (distingue && resto.Length > 0 && !DiceUnaParola.IsMatch(senzaPeriodo))
        {
            var per0 = q ?? p;
            var (daDetto, aDetto, sciolte) = RuoliDetti(senzaPeriodo);
            if (daDetto.Length == 0 && aDetto.Length == 0 && sciolte.Length == 0) sciolte = resto;      // ("ricevuta" da sola)
            // "Chi è il mittente?" -> "ebay": il nome e' la risposta a quella domanda
            if (ruoloChiesto != null && daDetto.Length == 0 && aDetto.Length == 0) { if (ruoloChiesto == "da") daDetto = sciolte; else aDetto = sciolte; sciolte = ""; }
            // il nome scritto o capito male ("ebai"): se cosi' non c'e' nessuno, si prova con quello vero della posta
            string Vero(string nome, bool manda)
            {
                bool Ce(string x) => mail.CercaPersone(cosa, manda ? x : chi.Da, manda ? chi.A : x, 1, per0?.Da, per0?.A).Count > 0;
                return nome.Length == 0 || Ce(nome) || mail.Correggi(nome) is not { Length: > 0 } giusto || giusto == nome || !Ce(giusto) ? nome : giusto;
            }
            if (daDetto.Length > 0 || aDetto.Length > 0)
            {
                daDetto = Vero(daDetto, true); aDetto = Vero(aDetto, false);
                var chiOra = new ChiMail(daDetto.Length > 0 ? daDetto : chi.Da, aDetto.Length > 0 ? aDetto : chi.A);
                // "da leggere", "a casa": la preposizione da sola non basta; se con quel ruolo non c'e' niente e come parole si',
                // valgono come parole (come prima). "il mittente è ...", "destinatario ..." invece lo dicono proprio
                bool proprio = ruoloChiesto != null || Regex.IsMatch(senzaPeriodo, @"\b(mittent[ei]|destinatari[oae]?)\b");
                if (!proprio && mail.CercaPersone(mail.Correggi((cosa + " " + sciolte).Trim()), chiOra.Da, chiOra.A, 1, per0?.Da, per0?.A).Count == 0
                    && mail.CercaTutte(mail.Correggi((cosa + " " + resto).Trim()), 1, per0?.Da, per0?.A).Count > 0)
                    return Rifai(chi, resto, $"\"{resto}\"");
                var come = Frasi.Elenco(new[] { daDetto.Length > 0 ? $"\"{daDetto}\" come mittente" : "", aDetto.Length > 0 ? $"\"{aDetto}\" come destinatario" : "",
                                               sciolte.Length > 0 ? $"\"{sciolte}\"" : "" }.Where(x => x.Length > 0));
                return Rifai(chiOra, sciolte, come);
            }
            if (sciolte.Length > 0 && (chi.Da == null || chi.A == null))
            {
                bool Manda(string x) => chi.Da == null && mail.CercaPersone(cosa, x, chi.A, 1, per0?.Da, per0?.A).Count > 0;
                bool Riceve(string x) => chi.A == null && mail.CercaPersone(cosa, chi.Da, x, 1, per0?.Da, per0?.A).Count > 0;
                var nome = sciolte;
                bool persona = Manda(nome) || Riceve(nome);
                if (!persona && mail.Correggi(nome) is { Length: > 0 } giusto && giusto != nome && (Manda(giusto) || Riceve(giusto))) { nome = giusto; persona = true; }
                if (persona)
                {
                    // uno dei due l'ha gia' detto: questo e' l'altro
                    if (chi.Da != null) return Rifai(chi with { A = nome }, "", $"\"{nome}\" come destinatario");
                    if (chi.A != null) return Rifai(chi with { Da = nome }, "", $"\"{nome}\" come mittente");
                    // "di luigi", "quelle dell'enel": in italiano una mail "di" qualcuno e' quella che ha mandato lui
                    if (DiQualcuno.IsMatch(senzaPeriodo) && Manda(nome)) return Rifai(chi with { Da = nome }, "", $"\"{nome}\" come mittente");
                    return ChiediRuolo(nome, ruolo => ruolo switch
                    {
                        "da" => Rifai(chi with { Da = nome }, "", $"\"{nome}\" come mittente"),
                        "a" => Rifai(chi with { A = nome }, "", $"\"{nome}\" come destinatario"),
                        _ => Rifai(chi, sciolte, $"\"{sciolte}\""),
                    }, cosa, p, chi);
                }
            }
        }
        return Rifai(chi, resto, $"\"{resto}\"");
    }

    static readonly string[] Ordinali = { "prima", "seconda", "terza", "quarta", "quinta", "sesta", "settima", "ottava", "nona", "decima" };

    /// <summary>"quella di novembre", "quella del 3 dicembre": la mail, se tra quelle trovate ce n'e' una sola di quel mese/giorno.</summary>
    MailTrovata? UnaSolaDelMese(string n)
    {
        if (mailTrovate is not { Count: > 0 } l) return null;
        if (Regex.Match(n, @"\b(?:(\d{1,2}) )?(gennaio|febbraio|marzo|aprile|maggio|giugno|luglio|agosto|settembre|ottobre|novembre|dicembre)\b") is not { Success: true } md) return null;
        var mesi = new[] { "gennaio", "febbraio", "marzo", "aprile", "maggio", "giugno", "luglio", "agosto", "settembre", "ottobre", "novembre", "dicembre" };
        int mese = Array.IndexOf(mesi, md.Groups[2].Value) + 1;
        int? giorno = md.Groups[1].Success ? int.Parse(md.Groups[1].Value) : null;
        var q = l.Where(x => x.Data.Month == mese && (giorno == null || x.Data.Day == giorno)).ToList();
        return q.Count == 1 ? q[0] : null;
    }

    /// <summary>Dopo una ricerca: "aprila", "apri la mail", "apri la seconda", "apri l'allegato".</summary>
    Risposta? ApriMail(string frase, DateTime ora)
    {
        // una mail scelta e aperta chiude la domanda del restringere (cosi' dopo dice "Ti serve altro?")
        var prima = inAttesa;
        bool eraRestringi = prima != null && ReferenceEquals(prima, attesaRestringi);
        if (eraRestringi) inAttesa = null;
        var r = ApriMailScelta(frase, ora);
        if (eraRestringi && (r == null || r.Scena == Scena.Confuso)) inAttesa = prima;
        else if (eraRestringi) restringiAperto = false;
        return r;
    }
    Risposta? ApriMailScelta(string frase, DateTime ora)
    {
        if (mailTrovate is not { Count: > 0 } l || ora - ultimaMailT > TimeSpan.FromMinutes(10)) return null;
        // scelta per numero ("2", "il 2", "la numero due", "due") e con "il primo", "il secondo" (come "la prima", "la seconda")
        if (Elenchi.Quale(frase) is { } perNumero && (perNumero.Ordinale || NumeroVale(perNumero, false) && !PezzoEco && !EcoForte))
        {
            int iq = perNumero.Ultimo ? 0 : perNumero.Numero - 1;       // l'ultima arrivata e' la piu' recente: la prima della lista
            if (iq >= l.Count) return new($"Ne ho trovate solo {l.Count}.", Scena.Confuso);
            var fq = l[iq].SalvaMail?.Invoke();
            return fq == null ? new("Non riesco ad aprirla, scusa.", Scena.Confuso) : ConAltro(new("Ecco la mail.", Azione: Azione.ApriMail, Dato: fq));
        }
        var s = Testo.Normalizza(Interprete.SenzaAttivazione(frase));
        var m = Regex.Match(s, @"^(?:(?:si|ok|okay|allora|dai|certo|va bene|e)\W+)*(?:me la |puoi |potresti |mi |voglio |vorrei )?(?:apri|aprire|aprila|aprimela|aprimi|fammi vedere|fammela vedere|fammi leggere|fammela leggere|mostrami|leggi|leggimi|leggila|leggimela|leggere|vedere)(?:la|mela)?\b(.*)$");
        string resto;
        if (m.Success) resto = m.Groups[1].Value;
        // risposta breve dopo la ricerca: "l'ultima", "la piu' recente", "la seconda", "quella di novembre", "quella con l'allegato"
        else if (Regex.IsMatch(s, @"^(?:e |allora |si |ok )?(?:la |l |quella )?(?:prima|seconda|terza|quarta|quinta|sesta|settima|ottava|nona|decima|ultima|piu recente|piu vecchia|meno recente)(?: mail| email| e mail)?(?: per favore| grazie)?$")
                 || Regex.IsMatch(s, @"^(?:e |allora |si |ok )?quella (?:di|del|dell|con|che|da|dal|della|dello)\b"))
            resto = " " + s;
        else return null;
        var mesi = new[] { "gennaio", "febbraio", "marzo", "aprile", "maggio", "giugno", "luglio", "agosto", "settembre", "ottobre", "novembre", "dicembre" };
        // "quella con l'allegato": la prima che ne ha uno
        if (Regex.IsMatch(resto, @"\b(con|che ha|che hanno) (l |la |gli |un |una |degli |il )?allegat"))
        {
            var conAll = l.FirstOrDefault(x => x.Allegati.Count > 0);
            if (conAll == null) return ConAltro(new("Nessuna di queste mail ha allegati."));
            var fa = conAll.SalvaMail?.Invoke();
            return fa == null ? new("Non riesco ad aprirla, scusa.", Scena.Confuso) : ConAltro(new("Ecco la mail con l'allegato.", Azione: Azione.ApriMail, Dato: fa));
        }
        // "quella di novembre" con piu' mail di novembre: e' un modo di restringere, non di aprirne una
        if (!m.Success && UnaSolaDelMese(resto) == null && Regex.IsMatch(resto, @"\b(gennaio|febbraio|marzo|aprile|maggio|giugno|luglio|agosto|settembre|ottobre|novembre|dicembre)\b")) return null;
        // "quella di novembre", "la mail del 3 dicembre"
        if (Regex.Match(resto, @"\b(?:(\d{1,2}) )?(gennaio|febbraio|marzo|aprile|maggio|giugno|luglio|agosto|settembre|ottobre|novembre|dicembre)\b") is { Success: true } md)
        {
            int mese = Array.IndexOf(mesi, md.Groups[2].Value) + 1;
            int? giorno = md.Groups[1].Success ? int.Parse(md.Groups[1].Value) : null;
            var trovata = l.FirstOrDefault(x => x.Data.Month == mese && (giorno == null || x.Data.Day == giorno));
            if (trovata == null) return ConAltro(new($"Tra queste non ce n'è nessuna {(giorno != null ? "del " + giorno + " " : "di ")}{mesi[mese - 1]}."));
            var fm = trovata.SalvaMail?.Invoke();
            return fm == null ? new("Non riesco ad aprirla, scusa.", Scena.Confuso) : ConAltro(new("Ecco la mail.", Azione: Azione.ApriMail, Dato: fm));
        }
        if (Regex.IsMatch(resto, @"^\s*(le|delle|tutte|altre)\b")) return null;     // "mostrami le mail": e' una ricerca, non "aprila"
        int i = 0;
        for (int k = 0; k < Ordinali.Length; k++) if (Regex.IsMatch(resto, $@"\b{Ordinali[k]}\b")) { i = k; break; }
        if (Regex.Match(resto, @"\b(?:numero )?(\d+)\b") is { Success: true } n) i = int.Parse(n.Groups[1].Value) - 1;
        else if (Regex.Match(resto, @"\bnumero (\w+)\b") is { Success: true } nw && Testo.Numero(nw.Groups[1].Value) is int nn) i = nn - 1;
        if (Regex.IsMatch(resto, @"\b(piu vecchia|meno recente)\b")) i = l.Count - 1;
        else if (Regex.IsMatch(resto, @"\b(ultima|piu recente)\b")) i = 0;   // la lista parte dalla piu' recente
        if (i < 0 || i >= l.Count) return new($"Ne ho trovate solo {l.Count}.", Scena.Confuso);
        var scelta = l[i];
        if (Regex.IsMatch(resto, @"\ballegat"))
        {
            var f = scelta.Allegato();
            return f == null ? ConAltro(new("Questa mail non ha allegati.")) : ConAltro(new("Ecco l'allegato.", Azione: Azione.ApriFile, Dato: f));
        }
        if (!Regex.IsMatch(resto, @"^\s*$|\b(mail|email|posta|prima|seconda|terza|quarta|quinta|sesta|settima|ottava|nona|decima|ultima|piu recente|piu vecchia|meno recente|numero|\d+)\b")) return null;
        var file = scelta.SalvaMail?.Invoke();
        return file == null ? new("Non riesco ad aprirla, scusa.", Scena.Confuso) : ConAltro(new("Ecco la mail.", Azione: Azione.ApriMail, Dato: file));
    }

    /// <summary>Dopo una ricerca: "ce ne sono altre?" cerca la stessa parola anche dentro il testo delle mail;
    /// "ma non contengono la parola ospedale" rifa' la ricerca solo con quella parola.</summary>
    Risposta? AltreMail(string frase, DateTime ora)
    {
        if (ultimaMail == null || ora - ultimaMailT > TimeSpan.FromMinutes(10)) return null;
        if (ForseEco || SoloSue(frase)) return null;     // "altre" risentito da "Ti serve altro?"
        var s = Testo.Normalizza(Interprete.SenzaAttivazione(frase));
        s = Regex.Replace(Regex.Replace(s, @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
        var lamentela = Regex.Match(s, @"\bnon (?:contengono|contiene|c entrano|ci entrano|centrano|c entra|ci entra|hanno|parlano di|parla di|dicono|sono di)\b(?:\s+(?:niente|nulla) (?:di|con))?(?:\s+(?:la|le) parol[ae])?\s*(.*)$");
        if (lamentela.Success)
        {
            var w = lamentela.Groups[1].Value.Trim();
            w = Regex.Replace(w, @"^(?:con |di |la |il |lo |l |le )+", "").Trim();
            if (w.Length < 2) w = ultimaMail;
            var r = CercaMailCon(w, null);
            return r with { Testo = "Hai ragione, scusa. " + r.Testo };
        }
        if (Regex.IsMatch(s, @"^(?:ma |e |allora |senti )?(?:non )?(?:ce ne sono|ci sono|ne hai|ne trovi|hai|trovi|non ne trovi|ce ne)\s+(?:delle |anche )?(?:altre|altri|ancora|di piu|piu)\b|^(?:e |ma )?(?:le |delle )?altre(?: mail| email)?$|^(?:ma )?solo (?:questa|una|quella|queste|quelle)$|^(?:cerca|guarda|cercane) (?:anche |meglio|bene|dentro|nel testo|ancora|di piu|altre)|^cercane (?:delle )?altre\b|^(?:ne voglio|fammi vedere|mostrami) (?:le )?altre\b|\bnessun altra\b"))
            return CercaMailCon(ultimaMail, ultimoPeriodo, ovunque: true);
        return null;
    }

    /// <summary>"ho detto paypal, non ebay", "no, paypal", "non ebay ma paypal": rifa' l'ultima ricerca nella posta.</summary>
    Risposta? CorreggiMail(string frase, DateTime ora)
    {
        if (ultimaMail == null || ora - ultimaMailT > TimeSpan.FromMinutes(5)) return null;
        var s = Interprete.SenzaAttivazione(Testo.Normalizza(frase));
        s = Regex.Replace(Regex.Replace(Testo.Normalizza(s), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
        // "ma no, paypal", "sbagliato, paypal", "hai sbagliato: paypal": il "no" detto in altri modi
        var comeDetto = s;
        s = Regex.Replace(s, @"^(?:ma\s+)?(?:no\s+)?(?:sbagliato|hai sbagliato|non e quello|non e questo|hai capito male)\s+", "no ");
        s = Regex.Replace(s, @"^ma\s+no\s+", "no ");
        bool correzioneChiara = s != comeDetto || Regex.IsMatch(Testo.Normalizza(frase), @"^\W*ma\s+no\b");      // "ma no, ...", "sbagliato, ...": e' proprio una correzione
        var m = Regex.Match(s, @"^(?:no\s+)?non\s+ho detto\s+\S+(?:\s+\S+)?\s+(?:ho detto|ma|bensi)\s+(.+)$");
        if (!m.Success) m = Regex.Match(s, @"^(?:no\s+)?non\s+(?:ho detto\s+)?\S+(?:\s+\S+)?\s+ma\s+(.+)$");
        if (!m.Success) m = Regex.Match(s, @"^(?:no\s+)?(?:ho detto|intendevo|dicevo|volevo dire|voglio dire|vorrei dire|ti ho detto|cerca invece|invece)\s+(.+?)(?:\s+(?:e\s+)?non\s+.+)?$");
        // "no, paypal" (senza altro): vale solo col nome o scritto; sentito senza nome puo' essere "no" + rumore
        if (!m.Success && (ConNome || Scritto || correzioneChiara)) m = Regex.Match(s, @"^no\s+(\S+(?:\s+\S+)?)(?:\s+non\s+.+)?$");
        if (!m.Success) return null;
        var cosa = m.Groups[1].Value.Trim();
        if (ForseEco || SoloSue(cosa)) return null;
        if (cosa.Length < 2 || Regex.IsMatch(cosa, @"^(grazie|grazie mille|niente|nulla|basta|va bene|ok|okay|apposto|a posto|dormi|altro|tutto|ciao|non serve|vai|sto bene|adesso|ora|dopo|aspetta|scusa|sì|si)\b")) return null;
        return CercaMailCon(cosa, null);
    }

    // ---------------- impostazioni ----------------
    Risposta Nascondi() { salutoFatto = DateOnly.FromDateTime(adesso()); PreavvisoNonOra(); imp.GattoVisibile = false; imp.Salva(); return new("Va bene, mi nascondo. Se mi cerchi, sono vicino all'orologio.", Azione: Azione.Nascondi); }
    Risposta Ricompari() { imp.GattoVisibile = true; imp.Salva(); return new("Eccomi, dimmi pure.", Scena.Ascolta, Azione: Azione.Ricompari); }
    /// <summary>Un preavviso strano (meno di 10 minuti o piu' di 3 ore) cambia tutti i promemoria futuri:
    /// prima di salvarlo si chiede conferma (una frase sentita male non deve cambiarlo di nascosto).</summary>
    Risposta PreavvisoConControllo(TimeSpan t)
    {
        if (t.TotalMinutes is >= 10 and <= 180) return ConAltro(Preavviso(t));
        inAttesa = si => ConAltro(si ? Preavviso(t) : new($"Va bene, lascio {Testo.DurataParlata(TimeSpan.FromMinutes(imp.PreavvisoMin))} prima."));
        return new($"Vuoi che d'ora in poi ti avvisi solo {Testo.DurataParlata(t)} prima di ogni impegno?", Scena.Ascolta);
    }

    Risposta Preavviso(TimeSpan t)
    {
        imp.PreavvisoMin = (int)t.TotalMinutes; imp.Salva();
        return new($"Va bene, d'ora in poi ti avviso {Testo.DurataParlata(t)} prima.");
    }
}

/// <summary>Piccoli aiuti per frasi italiane naturali.</summary>
public static class Frasi
{
    public static string Maiuscola(string s) => s.Length == 0 ? s : char.ToUpper(s[0]) + s[1..];
    static readonly Regex Art = new(@"^(?:(?:il|lo|la|le|gli|i|l'|un|una|uno)\s+|l'(?=\w))", RegexOptions.IgnoreCase);
    public static string SenzaArticolo(string t) => Art.Replace(t.Trim(), "");
    public static bool HaArticolo(string t) => Art.IsMatch(t.Trim());

    // chi/dove si "va": "devi andare dal dentista", "in banca", "alla posta"
    static readonly Dictionary<string, string> Luoghi = new()
    {
        ["banca"] = "in banca", ["posta"] = "alla posta", ["ufficio postale"] = "all'ufficio postale", ["farmacia"] = "in farmacia",
        ["comune"] = "in comune", ["ospedale"] = "all'ospedale", ["chiesa"] = "in chiesa", ["mercato"] = "al mercato",
        ["supermercato"] = "al supermercato", ["palestra"] = "in palestra", ["piscina"] = "in piscina", ["patronato"] = "al patronato",
        ["caf"] = "al CAF", ["asl"] = "all'ASL", ["inps"] = "all'INPS", ["anagrafe"] = "all'anagrafe", ["cimitero"] = "al cimitero",
    };
    static readonly HashSet<string> Persone = new()
    {
        "medico", "dottore", "notaio", "avvocato", "meccanico", "barbiere", "parrucchiere", "veterinario", "otorino", "ortopedico",
        "geometra", "ragioniere", "elettrauto", "fabbro", "sarto", "calzolaio", "infermiere", "tecnico",
    };
    static readonly HashSet<string> PersoneF = new() { "dottoressa", "parrucchiera", "estetista", "sarta", "infermiera", "podologa" };
    /// <summary>"dentista" -> "dal dentista", "banca" -> "in banca", "oculista" -> "dall'oculista"; null se non e' un posto/persona.</summary>
    public static string? DoveAndare(string t)
    {
        var w = Testo.Normalizza(SenzaArticolo(t));
        if (Luoghi.TryGetValue(w, out var l)) return l;
        if (w.Contains(' ')) return null;
        bool f = PersoneF.Contains(w);
        if (!f && !Persone.Contains(w) && !Regex.IsMatch(w, @"(ista|iatra|ologo|ologa)$")) return null;
        var orig = SenzaArticolo(t).Trim();
        return "aeiou".Contains(w[0]) ? "dall'" + orig : (f ? "dalla " : (Regex.IsMatch(w, @"^(s[^aeiou]|z|gn|ps)") ? "dallo " : "dal ")) + orig;
    }

    /// <summary>"prendo la pastiglia" -> "la pastiglia", "pago l'affitto" -> "l'affitto", "vado dal dentista" -> "dal dentista": la
    /// cosa detta col verbo in prima persona, quando la si nomina ("Cancello la pastiglia di domani?", "alle 8 la pastiglia"), e'
    /// la cosa (o il posto) che viene dopo il verbo; mai un articolo davanti al verbo ("il prendo la pastiglia"). Solo se dopo il
    /// verbo c'e' un articolo o un posto: "telefono nuovo", "incontro con Mario" restano come sono.</summary>
    static string SenzaVerbo(string t)
    {
        var w0 = t.Split(' ')[0];
        return w0.Length < t.Length && PrimaPersona.ContainsKey(w0.ToLowerInvariant())
            && Regex.IsMatch(t[w0.Length..], @"^ (?:(?:il|lo|la|i|gli|le|un|una|uno|dal|dalla|dallo|dai|dalle|al|alla|allo|ai|alle|in)\s|(?:l'|dall'|all')\w)", RegexOptions.IgnoreCase)
            ? t[(w0.Length + 1)..] : t;
    }

    /// <summary>Per gli elenchi: "dal dentista", "in banca", "la visita".</summary>
    public static string Breve(string t)
    {
        t = SenzaVerbo(t.Trim());
        if (Regex.IsMatch(t, @"^(dal|dalla|dallo|dall'|dai|dalle|al|alla|all'|in)\b", RegexOptions.IgnoreCase)) return t;
        return HaArticolo(t) ? (DoveAndare(t) ?? t) : (DoveAndare(t) ?? ConArticolo(t));
    }

    /// <summary>"A che ora e' la visita?" / "A che ora devi andare dal dentista?" / "A che ora devi pagare il bollo?"</summary>
    public static string DomandaOra(string titolo)
    {
        var h = Hai(titolo);
        if (h.StartsWith("hai ")) return $"A che ora è {h[4..]}?";
        // "il tecnico viene ad aggiustare la lavatrice" -> "A che ora viene il tecnico ad aggiustare la lavatrice?"
        var sv = Regex.Match(h, @"^((?:il|la|lo|l'|i|gli|le|mia|mio|miei|mie)\s+\S+) ((?:ti |ci )?(?:viene|vengono|arriva|arrivano|passa|passano))\b(.*)$", RegexOptions.IgnoreCase);
        if (sv.Success) return $"A che ora {sv.Groups[2].Value} {sv.Groups[1].Value}{sv.Groups[3].Value}?";
        return $"A che ora {h}?";
    }

    /// <summary>"visita oculistica" -> "la visita oculistica" se manca l'articolo e si puo' indovinare.</summary>
    public static string ConArticolo(string t)
    {
        t = SenzaVerbo(t.Trim());
        if (t.Length == 0) return t;
        if (DoveAndare(t) is string dove && !HaArticolo(t) && !Luoghi.ContainsKey(Testo.Normalizza(t)))
        {   // persone: "il dentista", "l'oculista", "la dottoressa"
            var w0 = Testo.Normalizza(t);
            return "aeiou".Contains(w0[0]) ? "l'" + t : PersoneF.Contains(w0) ? "la " + t : (Regex.IsMatch(w0, @"^(s[^aeiou]|z|gn|ps)") ? "lo " : "il ") + t;
        }
        if (HaArticolo(t) || Regex.IsMatch(t, @"^(dal|dalla|dai|dalle|da|al|alla|ai|alle|in|a)\b") || PrimoVerbo(t)) return t;
        var w = t.Split(' ')[0].ToLowerInvariant();
        if (w is "appuntamento" or "riunione" or "lezione" or "messa" or "pranzo" or "cena" or "colazione") return t;
        if ("aeiou".Contains(w[0]) && (w.EndsWith('a') || w.EndsWith('o'))) return "l'" + t;
        if (w.EndsWith('a')) return "la " + t;
        if (w.EndsWith('o')) return (Regex.IsMatch(w, @"^(s[^aeiou]|z|gn|ps|x|y)") ? "lo " : "il ") + t;
        return t;
    }
    static bool PrimoVerbo(string t) => Regex.IsMatch(t.Split(' ')[0].ToLowerInvariant(), @"(are|ere|ire|arsi|ersi|irsi)$");

    /// <summary>"Ricordati che tra mezz'ora ..." + "hai la visita" / "devi andare dal dentista" / "devi chiamare Mario".</summary>
    public static string Hai(string titolo)
    {
        var t = titolo.Trim();
        if (Regex.IsMatch(t, @"^(dal|dalla|dallo|dall'|dai|dalle|da|al|alla|allo|all'|ai|alle|in|a casa)\b", RegexOptions.IgnoreCase)) return "devi andare " + t;
        if (DoveAndare(t) is string dove) return "devi andare " + dove;
        if (PrimoVerbo(t)) return "devi " + t;
        var w0 = t.Split(' ')[0].ToLowerInvariant();
        if (PrimaPersona.TryGetValue(w0, out var inf)) return "devi " + inf + t[w0.Length..];
        if (TerzaPersona.IsMatch(t)) return t;
        // "mia figlia mi viene a prendere", "il fisioterapista viene a casa": c'e' gia' il verbo (e "mi" diventa "ti")
        if (SoggettoVerbo.IsMatch(t)) return Regex.Replace(t, @"\bmi\b", "ti", RegexOptions.IgnoreCase);
        // "la pastiglia", "le gocce": si prendono
        if (Regex.IsMatch(t, @"^(la |le |il |lo |l'|l |i |gli )?(pastiglia|pastiglie|pillola|pillole|medicina|medicine|compressa|compresse|gocce|antibiotico|sciroppo|pastiglietta|pasticca|pasticche)\b", RegexOptions.IgnoreCase))
            return "devi prendere " + ConArticolo(t);
        return "hai " + ConArticolo(t);
    }

    /// <summary>"preso la pastiglia" -> "hai preso la pastiglia"; "sono andato dal medico" -> "sei andato dal medico".</summary>
    /// <summary>"le chiavi sono nel cassetto": comincia con un articolo, non con "ho"/un participio.</summary>
    public static bool EUnFatto(string t) => Regex.IsMatch(t.Trim(), @"^(il|lo|la|l'|l |i|gli|le|un|una|uno|mio|mia|miei|mie)\b.*\b(sono|e|è|stanno|sta|si trova|si trovano)\b", RegexOptions.IgnoreCase);
    public static string SenzaPuntoPub(string s) => s.TrimEnd('.', ' ');
    public static string HaiFatto(string t)
    {
        t = t.Trim();
        if (Regex.IsMatch(t, @"^sono\b", RegexOptions.IgnoreCase)) return "sei" + t[4..];
        if (Regex.IsMatch(t, @"^siamo\b", RegexOptions.IgnoreCase)) return "siete" + t[5..];
        if (Regex.IsMatch(t, @"^(ho|abbiamo)\b", RegexOptions.IgnoreCase)) t = Regex.Replace(t, @"^(ho|abbiamo)\s*", "", RegexOptions.IgnoreCase);
        return "hai " + t;
    }

    // "prendo il treno" -> "devi prendere il treno"; "viene l'idraulico" resta com'e'
    static readonly Dictionary<string, string> PrimaPersona = new()
    {
        ["prendo"] = "prendere", ["vado"] = "andare", ["faccio"] = "fare", ["pago"] = "pagare", ["porto"] = "portare", ["chiamo"] = "chiamare",
        ["compro"] = "comprare", ["ritiro"] = "ritirare", ["passo"] = "passare", ["vedo"] = "vedere", ["incontro"] = "incontrare",
        ["gioco"] = "giocare", ["mangio"] = "mangiare", ["telefono"] = "telefonare", ["accompagno"] = "accompagnare", ["prenoto"] = "prenotare",
        ["consegno"] = "consegnare", ["parto"] = "partire", ["esco"] = "uscire", ["torno"] = "tornare",
    };
    /// <summary>"compro" -> "comprare" (null se non e' una prima persona conosciuta).</summary>
    public static string? Infinito(string w) => PrimaPersona.TryGetValue(w, out var i) ? i : null;
    static readonly Regex SoggettoVerbo = new(@"^(?:(?:il|la|lo|l'|i|gli|le|mia|mio|miei|mie|un|una|uno)\s+)?(?:[^\s]+\s+){0,3}?(?:mi |ci |ti )?(viene|vengono|arriva|arrivano|passa|passano|porta|portano|chiama|chiamano|telefona|aggiusta|ripara)\b", RegexOptions.IgnoreCase);
    static readonly Regex TerzaPersona = new(@"^(viene|vengono|arriva|arrivano|scade|scadono|inizia|iniziano|comincia|cominciano|parte|partono|c'è|c'e|ci sono|chiude|chiudono|apre|aprono|finisce|tocca|passa|passano)\b", RegexOptions.IgnoreCase);

    public static string Ora(DateTime d) => d.Hour switch
    {
        1 => "all'una" + Minuti(d), 0 => "a mezzanotte" + Minuti(d), 12 when d.Minute == 0 => "a mezzogiorno", _ => $"alle {d.Hour}" + Minuti(d)
    };
    static string Minuti(DateTime d) => d.Minute switch { 0 => "", 15 => " e un quarto", 30 => " e mezza", 45 => " e quarantacinque", _ => $" e {d.Minute}" };

    public static string Giorno(DateOnly g, DateTime ora)
    {
        var oggi = DateOnly.FromDateTime(ora);
        if (g == oggi) return "oggi";
        if (g == oggi.AddDays(1)) return "domani";
        if (g == oggi.AddDays(-1)) return "ieri";
        var s = $"{Testo.It.DateTimeFormat.GetDayName(g.DayOfWeek)} {g.Day} {Testo.It.DateTimeFormat.GetMonthName(g.Month)}";
        return g.Year != oggi.Year ? s + " " + g.Year : s;
    }
    public static string Quando(DateTime d, DateTime ora) => $"{Giorno(DateOnly.FromDateTime(d), ora)} {Ora(d)}";
    public static string DataLunga(DateTime d, DateTime ora)
    {
        var g = DateOnly.FromDateTime(d); var oggi = DateOnly.FromDateTime(ora);
        if (g == oggi || g == oggi.AddDays(-1)) return Giorno(g, ora);
        return $"{Testo.It.DateTimeFormat.GetDayName(g.DayOfWeek)} {g.Day} {Testo.It.DateTimeFormat.GetMonthName(g.Month)} {g.Year}";
    }
    public static string Elenco(IEnumerable<string> v)
    {
        var l = v.ToList();
        return l.Count <= 1 ? string.Concat(l) : string.Join(", ", l.Take(l.Count - 1)) + " e " + l[^1];
    }
    public static string Racconta(Ricordo r) => r.Tipo switch
    {
        "appuntamento" => SenzaPunto(ConArticolo(r.Testo)),
        "nota" => HaiFatto(SenzaPunto(r.Testo)),
        _ => SenzaPunto(r.Testo),
    };
    static string SenzaPunto(string s) => s.TrimEnd('.', ' ');
}
