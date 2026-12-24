using System.Text.RegularExpressions;

namespace Ghiotto.Core;

public enum Tipo
{
    NonCapito,
    NuovoAppuntamento,     // "ricordami la visita venerdi alle 10"
    NotaPassato,           // "ricordati che oggi ho venduto la macchina"
    DomandaPassato,        // "quando ho venduto l'auto?"
    ImpegniDelGiorno,      // "cosa ho oggi / domani?"
    CancellaAppuntamento,  // "cancella la visita di venerdi"
    Conferma,              // "si", "ho capito", "ok"
    Rifiuto,               // "no"
    Nasconditi,            // "nasconditi", "vai via"
    Ricompari,             // "torna", "fatti vedere"
    ImpostaPreavviso,      // "avvisami sempre un'ora prima"
    WhatsAppImpegni,       // "mandami gli impegni su whatsapp"
    WhatsAppSiNo,          // "attiva / disattiva whatsapp"
    CercaMail,             // "e' arrivato il referto?"
    Saluto,                // "ciao ghiotto"
    SpostaAppuntamento,    // "sposta il dentista a venerdi"
    Dormi,                 // "vai a dormire", "basta cosi'"
    Grazie,                // "grazie mille", "sei bravo"
    ChiedeOra,             // "che ore sono", "che giorno e'"
    ApriImpostazioni,      // "apri le impostazioni"
    ApriCalendario,        // "fammi vedere il calendario"
    Volume,                // "parla piu' forte" (Attiva = su)
    Grandezza,             // "fatti piu' grande" (Attiva = su)
    Insulto,               // "sei scemo"
    Altro,                 // cose che Ghiotto non sa fare
    CercaFile,             // "apri word", "dove ho messo la bolletta della luce", "le foto di natale", "impostazioni del wifi"
}

public sealed record Comando(Tipo Tipo, string Testo, DataTrovata? Data = null, TimeSpan? Durata = null, bool? Attiva = null, string? Argomento = null)
{
    /// <summary>L'appuntamento nuovo si ripete ("ogni lunedì alle 9 la ginnastica"): la ripetizione detta. Testo, Data e Argomento
    /// sono allora quelli della frase SENZA le parole della ripetizione (l'ora, la cosa, il giorno da cui comincia).
    /// Con <see cref="Ripetizione.Chiesta"/> falso ("ogni due giorni") il comando e' quello di sempre: si segna una volta sola, e lo si dice.</summary>
    public Ripetizione? Ripete { get; init; }
}

/// <summary>Capisce cosa vuole il papa' da una frase (dettata o scritta).</summary>
public static class Interprete
{
    /// <summary>Parole d'attivazione: "ehi ghiotto", "ghiotto" (e storpiature tipiche del riconoscimento vocale).</summary>
    public static readonly Regex Attivazione = new(@"^(?:\s*(?:ehi|hey|ei|e)?\s*(?:ghiott[oa]|giotto|gotto|ghiotti|biotto)\b[\s,.!]*)+", RegexOptions.IgnoreCase);   // anche ripetuto: "Ehi Ghiotto, Ghiotto ascolta"

    public static bool HaAttivazione(string frase) => Attivazione.IsMatch(Testo.SenzaAccenti(frase));
    /// <summary>Il nome e' nella frase, anche non all'inizio ("va bene Ghiotto", "ok grazie Ghiotto"): sta parlando con lui.</summary>
    public static bool NomeDetto(string frase) => Regex.IsMatch(Testo.SenzaAccenti(frase), @"\b(?:ghiott[oa]|giotto)\b", RegexOptions.IgnoreCase);
    /// <summary>La frase come l'ha detta (accenti compresi) ma senza "ehi Ghiotto" davanti: per mostrarla nel riquadro.</summary>
    public static string SenzaAttivazione(string frase) => SenzaIntercalari(Attivazione.Replace(Correzioni.Applica(frase), "").Trim());
    public static string TogliAttivazione(string frase) => SenzaIntercalari(Attivazione.Replace(Testo.SenzaAccenti(frase), "").Trim());

    /// <summary>"allora senti", "ehm", "volevo dirti che", "ah giusto", "scusa Ghiotto" all'inizio: non sono il comando
    /// (prima finivano nel titolo: "allora senti ho il dentista"). Si tolgono solo se dopo resta qualcosa.</summary>
    static readonly Regex Intercalare = new(@"^\s*(?:(?:scusa se ti disturbo|scusami se ti disturbo|scusa il disturbo|allora|senti|senta|ascolta|ascoltami|ehm+|ehi|eh|mh+|mmh+|ah|oh|beh|be|dunque|ecco|aspetta(?! un (?:attimo|momento|secondo))|scusa|scusami|ma|giusto|allora allora|senti una cosa|senti un po|ah giusto|ah si|ah sì|ah già|ah gia|a proposito|volevo dirti che|volevo dirti|ti volevo dire che|ti volevo dire|devo dirti che|ti devo dire che|sai che|ho una cosa da dirti|una cosa|per cortesia|per favore|per piacere|cortesemente|gentilmente|mi faresti (?:il|un) piacere(?: di)?|fammi (?:il|un) piacere(?: di)?|sarebbe possibile|e possibile|è possibile|ti dispiace(?: di)?|ti dispiacerebbe|se puoi|se non ti dispiace|quando puoi|buongiorno|buonasera|ciao)(?:[\s,.!:;]+|$)(?:(?:ehi |ehi, )?(?:ghiott[oa]|giotto)[\s,.!:;]*)?)+", RegexOptions.IgnoreCase);
    /// <summary>Senza "ehi Ghiotto" ma con gli intercalari ("scusa, alle 11" resta com'e').</summary>
    public static string SoloSenzaNome(string frase) => Attivazione.Replace(Correzioni.Applica(frase), "").Trim();
    public static string SenzaIntercalari(string s)
    {
        var m = Intercalare.Match(s);
        if (!m.Success || m.Length == 0) return s;
        var resto = s[m.Length..].Trim();
        // resta almeno un comando di due parole ("aspetta" da solo, "scusa" da solo, "niente" da solo restano com'erano)
        return resto.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 2 ? resto : s;
    }

    static readonly HashSet<string> ParoleDiRisposta = new((
        "si no nono ok okay va bene benissimo certo perfetto esatto grazie mille tante ti ringrazio niente nulla nient altro basta cosi " +
        "a posto apposto tutto per ora adesso il momento oggi vai pure puoi andare dormire dormi nanna riposati riposare pisolino fatti un " +
        "ciao arrivederci dopo piu tardi presto ci vediamo sentiamo buona buon giornata serata pomeriggio buonanotte notte non mi serve servono " +
        "ho bisogno di voglio fatto finito sto sono lascia stare perdere ghiotto ehi e ma allora dai eh ah beh gentile gentilissimo sei stato " +
        "bravo bravissimo domani tranquillo tranquilla accordo daccordo capito visto gia proprio davvero lo stesso anche hai stufato stancato " +
        "stufata stancata lasciami in pace zitto zitta stai silenzio fai smettila smetti parlare taci vado letto esco via me ne io anch " +
        "una cosa senti ancora altra dimmi ricevuto sicuro annulla te era sbagliato sbagliata con").Split(' '));
    /// <summary>TUTTA la frase e' una risposta ("no grazie", "a posto cosi'", "vai a dormire", "va bene grazie Ghiotto"): solo parole da
    /// risposta. "basta un poco di zucchero", "tutto a posto a casa", "ok il prezzo e' giusto" cominciano come una risposta ma non lo sono.</summary>
    public static bool SoloRisposta(string frase)
    {
        var p = Regex.Matches(Testo.Normalizza(SenzaAttivazione(frase)), @"[a-z0-9]+").Select(m => m.Value).ToList();
        return p.Count > 0 && p.All(ParoleDiRisposta.Contains);
    }
    /// <summary>Le sole parole che chiudono la conversazione: no, basta, a posto, grazie ("niente", "nulla", "non mi serve" sono un
    /// no). Un saluto o un "va bene" senza una di queste non la chiude ("arrivederci", "buonanotte", "a domani", "certo", "perfetto").</summary>
    static readonly Regex ParolaCheChiude = new(@"\b(no|nono|non|niente|nient|nulla|null|basta|a posto|apposto|grazie|ringrazio)\b");
    public static bool HaParolaCheChiude(string frase) => ParolaCheChiude.IsMatch(Testo.Normalizza(SenzaAttivazione(frase)));
    /// <summary>Un saluto riconosciuto ("arrivederci", "a domani", "buonanotte", "vado a letto"): non e' un comando e non chiude la
    /// conversazione. Vale come una frase non capita (scritto nella barra si cerca nel computer) e il classificatore non lo cambia.</summary>
    public const string Saluto = "saluto";
    static readonly HashSet<string> ParoleNasconditi = new((
        "vai via vattene togliti levati fuori dai piedi puoi pure ghiotto ehi per favore adesso ora grazie su ok va bene allora un po di mezzo da li " +
        "mettiti parte spostati andare e ti mi ci non voglio vedere vedo piu basta").Split(' '));
    /// <summary>TUTTA la frase dice di nascondersi ("nasconditi", "dai sparisci", "vai via per favore"): "nasconditi dietro la tenda" no.</summary>
    public static bool SoloNasconditi(string frase)
    {
        var p = Regex.Matches(Testo.Normalizza(SenzaAttivazione(frase)), @"[a-z0-9]+").Select(m => m.Value).ToList();
        return p.Count > 0 && p.All(w => ParoleNasconditi.Contains(w) || Regex.IsMatch(w, @"^(nascon\w*|s?paris\w*|scompar\w*)$"));
    }

    const string NonFile = @"\b(mail|mails|email|e mail|posta elettronica|mille|meil|allegat\w*|appuntament\w*|impegn\w*|calendario|agenda|promemoria|ricordami|ricordarmi|segna|segnami|ghiotto|gatto|gattino)\b";
    const string CosaDelComputer = @"\b(file|cartella|cartelle|documento|documenti|pdf|foto|fotografie|fotografia|immagini|video|filmato|filmati|filmino|filmini|canzone|canzoni|musica|programma|programmi|applicazione|word|excel|powerpoint|scansione|scansioni|computer|pc|disco|chiavetta|scaricato|scaricata|scaricati|salvato|salvata|download)\b";

    /// <summary>La frase chiede una cosa del computer (file, cartella, programma, impostazione di Windows, un conto)?</summary>
    public static bool DiceFile(string s)
    {
        s = Regex.Replace(s.Replace('\'', ' '), @"\s+", " ");   // "dov'e'" -> "dov e"
        if (Regex.IsMatch(s, NonFile)) return false;
        // "apri word", "avvia chrome", "apri la bolletta della luce"
        var ap = Regex.Match(s, @"^(?:mi |per favore |puoi |potresti )?(?:apri|aprimi|avvia|avviami|lancia|fai partire|fammi partire|esegui|vorrei aprire|voglio aprire|mi apri|aprire)\s+(.+)$");
        if (ap.Success)
        {
            var o = ap.Groups[1].Value;
            // "apri la seconda", "aprila", "apri quella di dicembre": la lista che c'e' gia'
            if (Regex.IsMatch(o, @"^(la |il |lo |l |i |le |gli )?(prim[oaie]|second[oaie]|terz[oaie]|quart[oaie]|quint[oaie]|ultim[oaie]|quell[oaie]|quest[oaie]|quelli|uno|una|altr[oaie]|stess[oa])\b")) return false;
            // "apri le impostazioni" (di Ghiotto), "apri la posta"
            if (Regex.IsMatch(o, @"^(le |l |la )?(impostazioni|opzioni|posta|tue impostazioni)( per favore)?$")) return false;
            return true;
        }
        if (Regex.IsMatch(s, @"^(?:e |ma |allora )?(?:mi )?(?:cerca|cercami|trova|trovami|fammi vedere|fai vedere|fammi aprire|mostrami|mostra|dove ho messo|dove ho salvato|dove ho scaricato|dove avevo messo|dove avevo salvato|dove sono finit\w*|dove e finit\w*|dov e|dove sta|dove stanno|dove si trova|dove sono|c e|ce l ho|hai trovato|riesci a trovare|riesci a trovarmi|sai dove)\b") && Regex.IsMatch(s, CosaDelComputer))
            return true;
        // "le foto di natale", "il pdf della banca", "la cartella delle bollette": comincia col tipo
        if (Regex.IsMatch(s, @"^(?:le |la |il |i |gli |l |un |una |tutte le |tutti i )?(foto|fotografie|immagini|video|filmati|filmini|pdf|documento|documenti|file|cartella|canzoni|programma)\b")) return true;
        // impostazioni del computer: "impostazioni del wifi", "collega le cuffie bluetooth"
        if (Regex.IsMatch(s, @"\bimpostazion\w* (del|della|dello|dei|delle|di|per|sul|sulla|dell|audio|schermo|wifi|internet|rete|bluetooth|stampante|windows|computer)\b")
            // "wifi", "bluetooth"...: solo con un'azione ("la password del wifi e' gattone" e' una cosa da ricordare)
            || (Regex.IsMatch(s, @"\b(wifi|wi fi|bluetooth|stampante|stampanti|windows update|antivirus|pannello di controllo|gestione attivita|esplora risorse|esplora file|cestino)\b")
                && Regex.IsMatch(s, @"^(non |mi )?(va|vanno|funziona|funzionano|apri|aprimi|collega|collegare|connetti|connettere|attiva|attivare|disattiva|disattivare|accendi|spegni|aggiungi|aggiungere|installa|installare|configura|configurare|sistema|sistemare|controlla|svuota|svuotare|aggiorna|aggiornare)\b")
                && !Regex.IsMatch(s, @"\b(password|codice|chiave|pin|si chiama|e)\b.*\b(e|era|sono)\s+\w+$|\b(ricordati|ricorda|segnati|segna)\b")))
            return true;
        // conti: "quanto fa 230 per 12"
        if (Regex.IsMatch(s, @"^(quanto fa|quanto e|calcola|calcolami|fammi il conto di)\s+\d")) return true;
        return false;
    }

    public static Comando Capisci(string frase, DateTime ora) => ConRipetizione(CapisciFrase(frase, ora), frase, ora);

    /// <summary>Una domanda ("cosa faccio ogni lunedì?", "quando ho la ginnastica?"): non e' un impegno da segnare.</summary>
    static readonly Regex Domanda = new(@"^(?:(?:e|ma|allora|scusa|senti|dimmi|sai)\s+)*(?:cosa|cos|che|quando|quanto|quanti|quante|quale|quali|qual|chi|come|dove|perche|a che ora|ogni quanto|ho qualcosa|ho impegni|ho appuntamenti|dimmi|fammi|mostrami|leggimi|elenca|elencami)\b");
    static bool SembraDomanda(string frase) => frase.Contains('?') || Domanda.IsMatch(Testo.Normalizza(TogliAttivazione(Correzioni.Applica(frase))));

    /// <summary>L'impegno nuovo che si ripete (deciso dall'utente): "ogni lunedì alle 9 ho la ginnastica", "tutti i giorni alle 8 la
    /// pastiglia", "il 5 di ogni mese pago l'affitto". Le parole della ripetizione le legge <see cref="Ripetizioni.Trova"/>; il
    /// resto della frase (l'ora, la cosa, il giorno da cui comincia) si capisce come per ogni altro appuntamento. Vale solo per una
    /// frase che e' gia' un appuntamento nuovo, o che senza quelle parole non si capiva ("ogni settimana ho la ginnastica") e non
    /// e' una domanda. Cancellare, spostare, chiedere restano quello che sono.</summary>
    static Comando ConRipetizione(Comando c, string frase, DateTime ora)
    {
        if (c.Ripete != null || c.Tipo is not (Tipo.NuovoAppuntamento or Tipo.NonCapito or Tipo.Altro)) return c;
        if (c.Tipo == Tipo.Altro && !string.IsNullOrEmpty(c.Argomento)) return c;
        var orig = TogliAttivazione(Correzioni.Applica(frase));
        if (Ripetizioni.Trova(orig) is not { } rip) return c;
        bool eraNuovo = c.Tipo == Tipo.NuovoAppuntamento;
        // si ripete in un modo che non si sa segnare ("ogni due giorni"): l'appuntamento resta quello di sempre, lo si dice e basta
        if (rip.Regola == null) return eraNuovo ? c with { Ripete = rip } : c;
        if (!eraNuovo && SembraDomanda(frase)) return c;
        // la cosa, l'ora e il giorno da cui comincia: dal resto della frase, come per ogni altro appuntamento
        var nuovo = CapisciFrase(rip.Resto, ora) is { Tipo: Tipo.NuovoAppuntamento } dalleRegole ? dalleRegole : DaIntento("APP", rip.Resto, ora);
        if (nuovo == null)
        {
            if (!eraNuovo) return c;
            nuovo = new Comando(Tipo.NuovoAppuntamento, rip.Resto, DataOra.Trova(rip.Resto, ora) ?? new DataTrovata(ora, false, false, "", null), Argomento: "");
        }
        if (!eraNuovo && (nuovo.Argomento ?? "").Length < 3) return c;
        var data = nuovo.Data ?? new DataTrovata(ora, false, false, nuovo.Argomento ?? "", null);
        // "ogni sera" senza l'ora: la parte del giorno vale per l'ora detta dopo ("A che ora...?" -> "alle 8" = le 20)
        if (rip.Parte != null && data.Parte == null) data = data with { Parte = rip.Parte };
        return nuovo with { Data = data, Ripete = rip with { Frase = orig } };
    }

    static Comando CapisciFrase(string frase, DateTime ora)
    {
        var orig = TogliAttivazione(Correzioni.Applica(frase));
        var s = Testo.Normalizza(orig);
        bool Ha(string p) => Regex.IsMatch(s, p);

        if (s.Length == 0) return new(Tipo.Saluto, orig);
        // "domani alle 10 ho il dentista, anzi alle 11", "lunedi', no aspetta, martedi'": vale quello detto dopo
        // "il medico mi ha detto di tornare tra due settimane" -> "devo tornare dal medico tra due settimane"
        if (Regex.Match(s, @"^(il|la|lo|l) (\w+) (?:mi ha detto|mi hanno detto|ha detto|mi ha chiesto|vuole) di (tornare|ripassare|rifare la visita|rifare gli esami|richiamarlo|richiamarla)\b(.*)$") is { Success: true } td)
        {
            var dal = td.Groups[1].Value switch { "la" => "dalla", "lo" => "dallo", "l" => "dall", _ => "dal" };
            var verbo = td.Groups[3].Value is "richiamarlo" or "richiamarla" ? "richiamare" : td.Groups[3].Value;
            orig = s = verbo == "richiamare" ? $"devo richiamare {td.Groups[1].Value} {td.Groups[2].Value}{td.Groups[4].Value}" : $"devo {verbo} {dal} {td.Groups[2].Value}{td.Groups[4].Value}";
        }
        // "appuntamento", "un promemoria", "nuovo impegno" detti da soli: vuole segnarne uno (si chiede "Che appuntamento e'?")
        if (Ha(@"^(un |nuovo |nuova |un nuovo )?(appuntamento|promemoria|impegno)( nuovo)?$")) orig = s = "aggiungi un appuntamento";
        if (Ha(@"^(ok|okay|allora|beh|eh) no( grazie)?$")) return new(Tipo.Rifiuto, orig);
        // "a posto cosi'" = ho finito, vai pure (anche senza "Ti serve altro?")
        // "non mi serve niente", "per ora niente", "mi hai stufato", "lasciami in pace": a dormire
        if (Ha(@"^(no |ok |va bene )?(non mi serve (niente|nulla|altro)|non serve (niente|nulla)|per ora niente|per ora nulla|niente per ora|nulla per ora|non ho bisogno di (niente|nulla)|non voglio niente|mi hai stufato|mi hai stancato|mi hai stufata|mi hai stancata|lasciami in pace|lasciami stare|lasciami tranquillo|lasciami tranquilla)( grazie| ghiotto)?$")) return new(Tipo.Dormi, orig);
        if (Ha(@"^(ok |va bene )?(a posto|apposto|tutto a posto) cosi( grazie| grazie mille)?$")) return new(Tipo.Dormi, orig);
        // "(cosa) ho fatto ieri?", "(cosa) devo fare oggi?" (il riconoscimento ha perso "cosa"): domande sugli impegni, non "ho fatto"
        if (Ha(@"^(che |cosa |che cosa )?(ho fatto|avevo|devo fare|dovevo fare|ho da fare) (ieri|oggi|domani|dopodomani|stamattina|stasera|ieri sera|ieri mattina|oggi pomeriggio|domani mattina|domani pomeriggio|questa settimana|la settimana scorsa|la settimana prossima|lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica)( scorso| scorsa| prossimo| prossima)?$")
            && (orig.Contains('?') || Ha(@"^(che|cosa)\b")))
            return new(Tipo.ImpegniDelGiorno, orig, DataOra.Trova(orig, ora));
        if (Ha(@"^(si|sì|ok|okay|va bene|certo|d'accordo|daccordo|ho capito|capito|perfetto|esatto|esattamente|giusto|e giusto|corretto|e corretto|e esatto|tutto giusto|tutto corretto|sicuro|sicurissimo|sicuramente|confermo|proprio cosi|fatto|ho fatto|gia fatto|apposto|a posto|tutto a posto|ricevuto)( .*)?$") && !Ha(@"\b(quando|cosa|ricorda|segna|sposta|cancell\w*|elimin\w*|domani|oggi|alle|ci vediamo|arrivederci|a presto|ci sentiamo|buonanotte)\b"))
            return new(Tipo.Conferma, orig);
        if (Ha(@"^(no|nono|no no|no grazie|non adesso|non ora|lascia stare|lascia perdere|annulla|niente|niente grazie|non serve|non mi serve)( grazie| niente| altro)?$")) return new(Tipo.Rifiuto, orig);
        // "nient'altro grazie", "niente altro, grazie": e' un congedo, non un ringraziamento
        // "no grazie, sei stato gentile", "no grazie, sei stato bravissimo": un congedo gentile (prima sembrava un insulto)
        if (Ha(@"^no\W*grazie\b") && !Ha(@"\b(ma|pero|segna|ricorda|cerca|cancell\w*|sposta|domani|oggi|alle|quando|cosa|che ore)\b")) return new(Tipo.Dormi, orig);
        if (Ha(@"^(no |no grazie )?(nient\W?altro|niente altro|nulla altro|null\W?altro)( grazie| grazie mille)?$")) return new(Tipo.Dormi, orig);
        if (Ha(@"^(grazie|grazie mille|grazie tante|ti ringrazio|sei bravo|bravo|bravissimo)( ghiotto)?$")) return new(Tipo.Grazie, orig);
        // "non è quello", "hai capito male", "sbagliato": e' un no (prima "no hai capito male" sembrava un insulto)
        if (Ha(@"^(no\W*)*(non e quello|non e questo|non e cosi|non e giusto|non e vero|hai capito male|ha capito male|capito male|hai sentito male|sbagliato|e sbagliato|non ho detto cosi|non ho detto questo|neanche per sogno|per niente|assolutamente no)\b")) return new(Tipo.Rifiuto, orig);
        if (Ha(@"^(vai a dormire|va a dormire|vada a dormire|vai a nanna|dormi|dormi pure|puoi dormire|riposati|riposati pure|fatti un pisolino|basta cosi|basta per ora)\b")) return new(Tipo.Dormi, orig);
        // i saluti ("buonanotte", "a domani", "arrivederci", "vado a letto") e "e' tutto" non chiudono piu' la conversazione: la
        // chiudono solo no / basta / a posto / grazie. Restano riconosciuti come saluti, cioe' frasi che non sono un comando
        // ("a domani" non diventa "che impegni ho domani?"); con una di quelle parole chiudono come prima ("grazie, a domani")
        Comando Congedo() => ParolaCheChiude.IsMatch(s) ? new(Tipo.Dormi, orig) : new(Tipo.NonCapito, orig, Argomento: Saluto);
        if (Ha(@"^(per ora e tutto|e tutto|buonanotte)\b")) return Congedo();

        // "zitto", "silenzio", "smettila": smette di parlare e va a dormire
        if (Ha(@"^(zitto|zitta|stai zitto|stai zitta|silenzio|fai silenzio|smettila|smetti|smetti di parlare|basta parlare|taci|chiudi il becco)( ghiotto)?( per favore)?$")) return new(Tipo.Dormi, orig);
        // "chiudi", "chiudi la mail", "chiudi il calendario", "torna indietro": chiude le finestre aperte
        if (Ha(@"^(chiudi|chiudila|chiudilo|chiudile|chiudili|torna indietro|indietro|chiudi tutto)( la mail| le mail| la email| il calendario| la lista| tutto| la finestra| le finestre| quella| quello)?( per favore)?$")) return new(Tipo.Altro, orig, Argomento: "chiudi");
        if (Ha(@"^(ciao |ehi )?(ghiotto )?(come stai|come va|come andiamo|come ti senti|stai bene|tutto bene)( oggi| ghiotto| oggi ghiotto)?$")) return new(Tipo.Altro, orig, Argomento: "stai");
        if (Ha(@"^(ti voglio bene|ti voglio tanto bene|sei simpatico|sei simpatica|sei carino|sei bello|sei forte|sei un amico|sei il mio amico|mi piaci|sei un tesoro)( ghiotto)?$")) return new(Tipo.Altro, orig, Argomento: "affetto");
        if (Ha(@"\b(parla|parli|puoi parlare)\b.*\b(lentamente|piu lento|piu adagio|piu veloce|piu velocemente|piu in fretta|velocemente)\b")) return new(Tipo.Altro, orig, Argomento: "velocita");
        // "a domani", "ci vediamo", "arrivederci": e' un congedo (prima "a domani" diceva gli impegni di domani)
        if (Ha(@"^((ok|okay|va bene|grazie|grazie mille|allora|perfetto|bene|benissimo|d accordo)\W+)*(a domani|a dopo|a piu tardi|a presto|ci vediamo|ci vediamo dopo|ci vediamo domani|ci sentiamo|ci sentiamo dopo|ci sentiamo domani|arrivederci|ciao ciao|buona giornata|buona serata|buon pomeriggio)( ghiotto)?( grazie)?$")) return Congedo();
        if (Ha(@"^(ma )?(sei|tu sei) (un|il) (gatto|gattino|micio|micino)( vero)?$|^(ma )?(chi|cosa|che cosa) sei( tu)?$")) return new(Tipo.Altro, orig, Argomento: "gatto");
        if (Ha(@"^(oggi )?(mi sento|sono|mi sento cosi|sono cosi|mi sento un po|sono un po) (solo|sola|triste|giu|malinconico|malinconica|annoiato|annoiata)( oggi)?$")) return new(Tipo.Altro, orig, Argomento: "solo");
        // "cosa sai fare?", "aiuto", "mi aiuti?", "come funzioni?": spiega con qualche esempio
        if (Ha(@"^(ma |e |allora )?(cosa|che cosa|che) (sai|puoi|riesci a) fare( tu)?$|^(aiuto|aiutami|mi aiuti|mi puoi aiutare|puoi aiutarmi|come funzioni|come ti uso|come si fa|cosa ti posso chiedere|cosa posso chiederti|che cosa posso chiederti|cosa posso dirti)( per favore| ghiotto)?$"))
            return new(Tipo.Altro, orig, Argomento: "aiuto");
        if (Ha(@"^(ma )?(quanti anni hai|quanti anni ha|quando sei nato|quando e il tuo compleanno)$")) return new(Tipo.Altro, orig, Argomento: "eta");
        if (Ha(@"^(ho fame|che fame|ho un po di fame|che si mangia( oggi| stasera)?|cosa si mangia( oggi| stasera)?|cosa mangio( oggi| stasera)?)$")) return new(Tipo.Altro, orig, Argomento: "fame");
        // "scusa, ho sbagliato", "non era per te", "stavo parlando con mia moglie": torna a dormire senza fare niente
        if (Ha(@"^(no )?(niente |scusa |scusami |ah )?(ho sbagliato|mi sono sbagliat[oa]|non era per te|non dicevo a te|non parlavo con te|non ce l\W?avevo con te|non stavo parlando con te|stavo parlando con (mia|mio|la|il|un|una) \w+|parlavo con (mia|mio|la|il|un|una) \w+)$")) return new(Tipo.Dormi, orig);
        // "vado a letto", "esco, ci vediamo dopo", "vado a dormire anch'io": saluta e va a fare il pisolino
        if (Ha(@"^(io )?(adesso |ora |allora )?(vado a letto|vado a dormire|vado a riposare|vado a fare un pisolino|esco|vado via|me ne vado)( anch\W?io| adesso| ora)?( ci vediamo( dopo| piu tardi| domani)?| a dopo| ciao| buonanotte)?$")) return Congedo();
        if (Ha(@"^(hai capito|mi hai capito|hai sentito|mi hai sentito|mi senti|ci sei|sei sveglio|sei li)( ghiotto)?$")) return new(Tipo.Altro, orig, Argomento: "capito");
        // musica, luce, tv, telefonate: non le sa fare (prima "metti la musica" diventava un appuntamento)
        if (Ha(@"^(metti|mettimi|accendi|accendimi|spegni|spegnimi|fammi sentire|suona|alza|abbassa)\b.*\b(musica|radio|canzone|canzoni|tv|televisione|tele|televisore|luce|luci|riscaldamento|stufa|condizionatore|tapparella|tapparelle|serranda)\b")
            && !Ha(@"\b(ricordami|ricordarmi|devo|dovro|segna|segnami|promemoria|appuntamento|domani|dopodomani|alle|stasera)\b")) return new(Tipo.Altro, orig, Argomento: "nonso");
        if (Ha(@"^(chiama|chiamami|telefona|telefonami|fai una telefonata|manda un messaggio|mandami un messaggio|scrivi un messaggio|manda un sms|manda un whatsapp|videochiama)\b") && !Ha(@"\b(ricordami|ricordarmi|devo|dovro|segna|promemoria|domani|dopodomani|alle|stasera|tra|fra)\b"))
            return new(Tipo.Altro, orig, Argomento: "messaggi");
        // "quanti giorni mancano a Natale?", "quanto manca al 31?": una data, non un appuntamento
        if (Ha(@"^(e )?(quanti giorni|quanto) (manca|mancano|ci vuole|ci vogliono) (ancora )?(a|al|alla|all|allo|ai|per|fino a|fino al)\b") && DataOra.Trova(orig, ora) is { HaData: true } dm
            && Regex.Replace(Testo.Normalizza(dm.Resto ?? ""), @"\b(e|quanti|giorni|quanto|manca|mancano|ci|vuole|vogliono|ancora|a|al|alla|all|allo|ai|per|fino|il|lo|la|giorno|di|del)\b", " ").Trim().Length == 0)
            return new(Tipo.ChiedeOra, orig, dm, Argomento: "manca");
        // "che giorno e' il 25?", "Natale che giorno e'?", "in che giorno cade il 6 gennaio?"
        if ((Ha(@"^(in )?(che giorno|che giorno della settimana) (e|sara|era|cade|capita|viene|sarà)\b") || Ha(@"\b(che giorno|che giorno della settimana) (e|sara|era|cade|capita|viene)$"))
            && !Ha(@"^(che giorno|che data|che giorno della settimana) (e|sara|era) (oggi)?$") && !Ha(@"\b(appuntament\w*|impegn\w*|dentista|dottore|medico|visita|mail)\b")
            && DataOra.Trova(orig, ora) is { HaData: true } dg)
            return new(Tipo.ChiedeOra, orig, dg);
        if (Ha(@"^(come ti chiami|chi sei|qual e il tuo nome|come si chiama|tu chi sei)\b")) return new(Tipo.Altro, orig, Argomento: "nome");
        // "rispondi a paypal", "rispondigli", "inoltra a Luca": anche senza dire "mail" si risponde e si inoltra solo una mail
        // (prima "rispondi" finiva tra le parole cercate nella posta)
        if (Ha(@"^(?:(?:e|ma|allora|ok|si|dai|per favore|puoi|potresti|mi|adesso|ora)\s+)*(?:rispondi|rispondigli|rispondile|rispondere|rispondergli|risponderle|inoltra|inoltrala|inoltrale|inoltrare|inoltrarla)(?:\s+(?:pure|subito|tu))?(?:\s+(?:a|ad|al|alla|allo|all|ai|agli|alle)\s+(?!me\b|noi\b|telefono\b|citofono\b|campanello\b|domanda\b|mia domanda\b|quello che\b)\w.*)?$"))
            return new(Tipo.Altro, orig, Argomento: "mail");
        // le mail Ghiotto le cerca e le legge soltanto: "cancella la mail" NON deve cancellare un appuntamento
        if (Ha(@"\b(mail|email|e mail|posta elettronica|messaggio|messaggi)\b") && Ha(@"\b(stampa|stampala|stampami|stampamela|rispondi|rispondigli|rispondile|inoltra|inoltrala|inoltrale|cancella|cancellala|cancellale|elimina|eliminala|eliminale|butta|buttala|cestina|cestinala|scrivi|scrivigli|scrivile|scrivimi|manda|mandami|mandagli|mandale|invia|inviami|inviagli|spedisci|spediscimi)\b")
            && !Ha(@"\b(ricordami|ricordarmi|devo|dovro|segna|segnami|promemoria|appuntamento|domani|dopodomani|alle)\b"))
            return new(Tipo.Altro, orig, Argomento: "mail");

        // file, programmi e impostazioni del computer: "apri word", "le foto di natale", "dove ho messo il pdf della banca"
        // "apri le impostazioni" da solo: quelle di Ghiotto (quelle di Windows hanno sempre un "di cosa")
        if (Ha(@"^(apri|aprimi|mostrami|fammi vedere|vai nelle|vai alle) (le |l )?(impostazioni|opzioni)( di ghiotto| del gatto| tue)?( per favore)?$")) return new(Tipo.ApriImpostazioni, orig);
        if (DiceFile(s)) return new(Tipo.CercaFile, orig, Argomento: orig);

        if (Ha(@"\b(scem[oa]|stupid[oa]|cretin[oa]|idiota|deficiente|tont[oa]|imbecille|rimbambit[oa]|somaro|incapace|inutile|vaffanculo|fanculo|vaffa|stronz[oa]|coglione)\b|non capisci (niente|nulla|un tubo|una mazza|mai)|buono a nulla|non servi a niente|(vai|va|vada) a quel paese"))
            { }   // gli insulti non hanno piu' una risposta: sono una frase come le altre
        if (Ha(@"^(a )?che or[ae] (e|devo|ho)\b") && !Ha(@"^(a )?che or[ae] (e|sono)( adesso)?$") && !Ha(@"\b(mail|email|posta)\b") && DaIntento("IMPEGNI", frase, ora) is Comando qo) return qo;
        if (Ha(@"^(che giorno|che data|che giorno della settimana) (e|sara|era|sarà) (domani|dopodomani|ieri)$")) return new(Tipo.ChiedeOra, orig, DataOra.Trova(orig, ora));
        if (Ha(@"^(?:a |e |ma |mi dici |dimmi |sai )?(?:che |a che )?or[ae] (e|sono|fa|abbiamo)\b|^che giorno e( oggi)?$|^quanti ne abbiamo") && !Ha(@"\b(mail|email|posta)\b")) return new(Tipo.ChiedeOra, orig);
        // "che ore sono" capito male dal riconoscimento: "le sono", "chi le sono", "chiude sono", "chi ore sono"
        if (Ha(@"^(?:che |chi |chiu\w* |dimmi |dimmi che |e )?(?:le |l |ure |ore |or )?sono$") && Ha(@"\b(le|ore|ure|or|chiu\w*)\b")) return new(Tipo.ChiedeOra, orig);
        // "mostrami ..." / "fammi vedere ...": e' sempre una cosa da FAR VEDERE, mai un appuntamento nuovo che si chiama "mostra".
        // "Mostrami le email di PayPal" capito "Mostra mille Emilio dei Vallo": "mille", "emilio" sono la mail storpiata
        if (Ha(@"^(mostra|mostrami|fammi vedere|fai vedere|fammele vedere)\b") && Ha(@"\b(mille|meil|mei|meli|emilia|emilio|e mail|mails)\b") && !Ha(@"\b(appuntament\w*|impegn\w*|calendario)\b"))
            return new(Tipo.CercaMail, orig, Argomento: Argomento(Regex.Replace(s, @"^(mostra|mostrami|fammi vedere|fai vedere|fammele vedere)\b|\b(le|la|il|mille|meil|mei|meli|emilia|emilio|e mail|mails|mail|email|di|del|della|dei|da)\b", " ")));
        // "cerca ..." per Ghiotto e' sempre cercare (nelle mail): "cerca le mie di Ray Paul" non e' "non lo so fare"
        if (Ha(@"^(cerca|cercami|trova|trovami)\b") && !Ha(@"\b(appuntament\w*|impegn\w*|calendario)\b"))
            return new(Tipo.CercaMail, orig, Argomento: Argomento(Regex.Replace(s, @"^(cerca|cercami|trova|trovami)\b|\b(le|la|il|nella|nelle|mail|email|mie|posta|di|del|della|da)\b", " ")));
        // nascondi / ricompari
        if (Ha(@"\b(nasconditi|nascondersi|nasconderti|nascondi|vai via|andare via|togliti|levati|scompari|scomparire|fuori dai piedi)\b|\bspar(iscii?|isce|iscio|isca|ire|ici|ischi|iscimi|is|isc|i piu)\b")) return new(Tipo.Nasconditi, orig);
        if (Ha(@"\b(torna|ricompari|riappari|riapparire|ricomparire|compari|fatti vedere|vieni fuori|dove sei|esci fuori)\b")) return new(Tipo.Ricompari, orig);

        // whatsapp
        // (la parola da sola non chiede niente: scritta nella barra e' il programma da cercare)
        if (Ha(@"\bwhats ?app\b|\bwhatsup\b|\bwazzap\b|\bvozap\b") && !Ha(@"^(?:(?:su|il|lo|con|per) )?(?:whats ?app|whatsup|wazzap|vozap)$"))
        {
            if (Ha(@"\b(disattiva|spegni|non mandare|basta|smetti)\b")) return new(Tipo.WhatsAppSiNo, orig, Attiva: false);
            if (Ha(@"\b(attiva|accendi)\b")) return new(Tipo.WhatsAppSiNo, orig, Attiva: true);
            var d = DataOra.Trova(orig, ora);
            return new(Tipo.WhatsAppImpegni, orig, d);
        }

        // "non mi avvisare", "non serve che me lo ricordi": quell'appuntamento senza promemoria
        if (Ha(@"^(no )?(non mi avvisare|non avvisarmi|non mi avvertire|non serve che mi avvisi|non serve che me lo ricordi|non me lo ricordare|non c e bisogno di avvisarmi|non serve il promemoria|niente promemoria|senza promemoria|non serve avvisarmi)\b"))
            return new(Tipo.ImpostaPreavviso, orig, Attiva: false);
        // "ricordamelo mezz'ora prima" (di solito subito dopo aver segnato un appuntamento)
        if (Ha(@"^(ricordamelo|ricordamela|ricordameli|ricordatelo|avvisami|avvertimi|avvisamelo|avvertimelo|dimmelo|dimmela|fammelo sapere)\b") && DataOra.Anticipo(orig) is TimeSpan ant
            && !Ha(@"\b(domani|dopodomani|oggi|alle|lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica)\b"))
            return new(Tipo.ImpostaPreavviso, orig, Durata: ant);

        // "cambia il preavviso a 15 minuti", "imposta il preavviso a un'ora", "metti il preavviso di mezz'ora": il preavviso, non un appuntamento
        if (Ha(@"\bpreavviso\b") && !Ha(@"\bprima\b")
            && Regex.Match(s, @"\bpreavviso (?:(?:di tutti|di sempre|solito|generale|predefinito|dei promemoria|degli appuntamenti|degli impegni) )?(?:a|ad|di|su|in|e di|deve essere di|deve essere) (.+)$") is { Success: true } pv
            && DataOra.Anticipo(pv.Groups[1].Value + " prima") is TimeSpan quantoPrima)
            return new(Tipo.ImpostaPreavviso, orig, Durata: quantoPrima);
        // preavviso generale: "avvisami sempre un'ora prima", "d'ora in poi avvisami 15 minuti prima"
        if (Ha(@"\b(sempre|di ora in poi|da ora|da adesso|di solito|in generale)\b") && Ha(@"\bprima\b"))
        {
            var d = DataOra.Trova(orig, ora);
            if (d?.Preavviso is TimeSpan p) return new(Tipo.ImpostaPreavviso, orig, Durata: p);
        }

        // "che giorno e' il dentista?", "il dentista e' domani o dopodomani?" (DomandaPassato guarda prima il futuro)
        if (Ha(@"^(che giorno|in che giorno|che data) (e|ho|c e) (il|lo|la|l|i|gli|le)\b") || Ha(GiornoParola + " o " + GiornoParola + @"\W*$"))
            return new(Tipo.DomandaPassato, orig, null, Argomento: Pulisci(Regex.Replace(s, @"\b(che giorno|in che giorno|che data|e|ho|c e|o)\b|" + GiornoParola, " ")));
        // "quando torno ricordami di chiamare Mario": "quando torno" non e' una domanda sul passato
        if (Ha(@"^quando (torno|ritorno|esco|rientro|arrivo|sono a casa|torno a casa)\b") && Ha(@"\b(ricordami|ricordamelo|avvisami|avvertimi|dimmi)\b"))
            return Capisci(Regex.Replace(s, @"^quando (torno|ritorno|esco|rientro|arrivo|sono a casa|torno a casa)( a casa)?\s*", ""), ora);
        // "quanto manca al dentista?", "tra quanto ho il dentista?": quando c'e'
        if (QuantoManca.IsMatch(s) && !Ha(@"^(quanto manca|tra quanto|fra quanto)( a| al| alle)? (natale|capodanno|pasqua)\b"))
            return new(Tipo.DomandaPassato, orig, null, Argomento: Pulisci(Regex.Replace(s, @"^(quanto manca|quanto ci vuole|tra quanto|fra quanto|quanto tempo (ho|manca|mi resta|c e)( ancora)?( prima)?|quanti giorni (mancano|manca|ci sono)( ancora)?|quante ore (mancano|manca|ho))( (ho|devo andare|devo|c e|e|ci e))?\b", " ")));
        // domande sul passato
        if (Ha(@"^(quando|l ultima volta|la ultima volta|ultima volta|quante volte|da quanto)\b") || Ha(@"\bquando (ho|sono|abbiamo|e)\b"))
            return new(Tipo.DomandaPassato, orig, DataOra.Trova(orig, ora), Argomento: Argomento(s));
        if (Ha(@"^cosa (ho fatto|e successo|avevo)\b"))
            return new(Tipo.DomandaPassato, orig, DataOra.Trova(orig, ora), Argomento: Argomento(s));

        // "dov'e' il mio pacco di amazon?", "e' partito l'ordine di ebay?": le notizie arrivano per mail (si cerca la ditta)
        if (Ha(@"\b(pacco|pacchi|spedizione|spedizioni|ordine|ordini|consegna|corriere)\b") && Regex.Match(s, @"\b(amazon|ebay|poste|bartolini|brt|gls|dhl|sda|ups|zalando|temu|shein|paypal)\b") is { Success: true } ditta)
            return new(Tipo.CercaMail, orig, Argomento: ditta.Value);
        // mail
        // "mail"/"email" detta chiaramente basta (Ghiotto le mail le cerca soltanto); "posta", "referto"... vogliono anche un verbo
        // "c'e' la bolletta del gas?", "e' arrivata la fattura?": arrivano per mail
        if (Ha(@"\b(bolletta|bollette|fattura|fatture|estratto conto|ricevuta|multa|cartella esattoriale|avviso di pagamento)\b") && Ha(@"^(c e|ce|ci e|e arrivat\w*|arrivat\w*|mi e arrivat\w*|mi hanno mandato|hanno mandato|hai trovato|trovi|cerca)\b"))
            return new(Tipo.CercaMail, orig, Argomento: Argomento(Regex.Replace(s, @"^(c e|ce|ci e|e arrivat\w*|arrivat\w*|mi e arrivat\w*|mi hanno mandato|hanno mandato|hai trovato|trovi|cerca)\b|\b(la|il|le|i|del|della|dei|delle)\b", " ")));
        if (Ha(@"\b(e ?mail|mail|email|mails|emails)\b") && !Ha(@"\b(manda|mandami|mandare|invia|inviare|scrivi|scrivere|rispondi|ricordami|ricordarmi|ricorda|promemoria|segnami|appuntamento|devo)\b")
            || Ha(@"\b(mail|email|posta|referto|referti|e arrivat[oa]|arrivato qualcosa|risultati|esito)\b")
               && Ha(@"\b(arrivat|c e|ci e|ce|ci sono|hai trovato|cerca|leggi|apri|guarda|mostra|fammi vedere|trova|dammi|elenca|ricevut)\w*")
            // "chi mi ha scritto oggi?", "mi ha scritto qualcuno?": le ultime mail
            || Ha(@"^(chi|qualcuno) mi ha (scritto|mandato)|\bmi ha scritto qualcuno\b|\bmi hanno scritto\b")
            // "c'e' niente da paypal?", "paypal mi ha scritto?": le ditte che mandano mail
            // "c'e' qualcosa dalla banca?", "e' arrivato niente dal comune?"
            || Ha(@"\b(c e|ci e|ce|e arrivato|e arrivata|arrivato|arrivata) (niente|qualcosa|nulla) (dal|dalla|dall|dallo|dai|dalle|dagli) \w+") && !Ha(@"\b(da fare|in programma|in calendario)\b")
            || Ha(@"\b(paypal|ebay|amazon|enel|inps|poste|banca|agenzia delle entrate)\b") && Ha(@"\b(ci e|c e) (niente|qualcosa|nulla)\b|\b(mi ha|ha|hanno) (scritto|mandato)\b")
            // "controlla la posta", "guarda se c'e' posta": la posta elettronica (detta senza il nome non veniva capita)
            || Ha(@"^(?:mi |e |ora |adesso |dai |allora )*(?:controlla|controllami|controllare|guarda|guardami|vedi|vediamo)(?: un po| un attimo)?(?: se c e| se ce| se ci e| se ci sono| se e arrivata| se e arrivato)? (?:la |le |della |delle |nella |nelle )?(?:mia |mie )?(?:posta|mail|email|e mail)(?: nuova| nuove| per favore)?$")
            // "le ultime", "fammi vedere le ultime", "le piu' recenti" e basta (chiesto dall'utente: "se dico le ultime deve
            // mostrarne 40"): le ultime mail; "le ultime dieci", "le ultime arrivate". Vale solo se la frase e' tutta li'
            || Ha(@"^(?:mi |e |ora |adesso |dai |allora )*(?:(?:fammi|fai|facci) vedere |mostrami |mostra |dammi |dimmi |leggimi |leggi |vediamo |voglio vedere |vorrei vedere |voglio |vorrei )?(?:solo )?le (?:(?:ultime|ultimissime)(?: (?:" + Cervello.QuanteMailDette + @"))?(?: arrivate| ricevute)?|(?:" + Cervello.QuanteMailDette + @") (?:ultime|ultimissime)|piu recenti)(?: per favore| grazie)?$")
            // "la posta del 2026", "posta dell'anno scorso", "la posta di novembre": la posta di un periodo passato e' quella
            // elettronica (non l'ufficio postale: li' ci si va, e non "nel 2025")
            || Ha(@"^(?:(?:tutta|la|mia)\s+)*posta\b") && !Ha(@"\b(ufficio|andare|vado|vai|devo|dobbiamo|appuntament\w*|impegn\w*|ricordami|segna\w*|domani|dopodomani)\b")
               && (Periodo.Trova(orig, ora) ?? Periodo.AnnoDaSolo(orig, ora)) != null)
            return new(Tipo.CercaMail, orig, Argomento: Argomento(s));

        // "qual e' il prossimo appuntamento?", "dimmi i miei appuntamenti", "cosa devo fare adesso?": i prossimi
        if (Ha(@"\b(prossimo appuntamento|prossimo impegno|prossimi appuntamenti|prossimi impegni|miei appuntamenti|miei impegni|cosa devo fare adesso|che devo fare adesso|cosa ho adesso|cosa c e adesso|tutti gli appuntamenti|tutti gli impegni|tutti i miei)\b")
            && !Ha(@"\b(cancell\w*|annull\w*|elimin\w*|togli\w*|spost\w*)\b") && DataOra.Trova(orig, ora) is not { HaData: true })
            return new(Tipo.ImpegniDelGiorno, orig, null, Argomento: "*prossimi");
        // "oggi com'e' messa?", "come sono messo domani?", "com'e' la giornata?": gli impegni del giorno
        if (Ha(@"\b(?:com\W?e|come e|come) (?:messa|messo|la giornata|la mia giornata|la settimana|la mia settimana)\b|\bcome (?:sono|siamo|sto) mess[oaie]\b|\b(?:cosa|che) mi aspetta\b"))
            return new(Tipo.ImpegniDelGiorno, orig, DataOra.Trova(orig, ora) ?? new DataTrovata(ora, false, true, "", null));
        // "c'e' qualcosa da fare domani?", "ho niente stasera?", "domani ho qualcosa?": e' una domanda sugli impegni
        if (Regex.IsMatch(Testo.Normalizza(DataOra.Trova(orig, ora)?.Resto ?? s), @"^(e |ma |allora |senti |scusa )?(c e|ci e|ce|ho|avro|abbiamo|avevo|c era|c e mica) (qualcosa|niente|nulla|impegni)( da fare| in programma| di importante| segnato| in calendario| in agenda)?$"))
            return new(Tipo.ImpegniDelGiorno, orig, DataOra.Trova(orig, ora));
        // "il mese prossimo", "mostrami domani", "torna a oggi", "fammi vedere gennaio": il periodo da solo = i suoi impegni
        if (Ha(@"^(e )?((mostrami|fammi vedere|fai vedere|vediamo|torna a|torna al|vai a|vai al|passa a|passa al)\s+)?(il |la |questo |questa |quest )?(mese prossimo|prossimo mese|settimana prossima|prossima settimana|questo mese|questa settimana|mese|settimana|oggi|domani|dopodomani|lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica)( prossimo| prossima)?$")
            && !Ha(@"^(oggi|domani|dopodomani|lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica)$"))
        {
            // "il mese prossimo" -> "a gennaio" (il calendario sa gia' rispondere ai mesi)
            if (Ha(@"\b(mese prossimo|prossimo mese|questo mese)\b"))
            {
                var mm = Ha(@"\bquesto mese\b") ? ora : ora.AddMonths(1);
                var nomi = new[] { "gennaio", "febbraio", "marzo", "aprile", "maggio", "giugno", "luglio", "agosto", "settembre", "ottobre", "novembre", "dicembre" };
                orig = $"che impegni ho a {nomi[mm.Month - 1]} {mm.Year}";
            }
            return new(Tipo.ImpegniDelGiorno, orig, DataOra.Trova(orig, ora));
        }
        // "oggi ho finito?", "ho finito per oggi?", "devo uscire domani?", "devo andare da qualche parte oggi?": domande sugli impegni
        if (Ha(@"^(oggi |per oggi |domani )?(ho finito|ho gia finito|sono libero|sono libera|ho altro)( per oggi| oggi| domani)?$")
            || Ha(@"^(oggi |domani |dopodomani )?(devo uscire|devo andare da qualche parte|devo andare in qualche posto|devo fare qualcosa)( oggi| domani| dopodomani| stasera| stamattina| oggi pomeriggio| domani mattina| domani pomeriggio)?$") && orig.Contains('?') && !Ha(@"\b(alle|ricordami|segna)\b"))
            return new(Tipo.ImpegniDelGiorno, orig, DataOra.Trova(orig, ora));
        // impegni del giorno
        if ((!Ha(@"^(ricordami|ricordati|segna|segnati|annota|scrivi|memorizza) che\b") && Ha(@"\b(cosa|che cosa|che|cos) (ho|avevo|devo fare|dovevo fare|c e|ci e|c era)\b") || Ha(@"\b(impegni|appuntamenti|programma)\b|^(?:(?:che|quali|quale|quanti) )?(?:impegn[oi]|appuntament[oi])\b"))
            && !Ha(@"\b(cancell\w*|annull\w*|togli\w*|elimin\w*|disdici\w*|leva|levami|levali|levale|sposta\w*|rimanda\w*)\b")
            // "appuntamento dentista domani alle 5": una cosa e un'ora, e' un appuntamento da segnare, non una domanda
            && !(Ha(@"^appuntamento\b") && !orig.Contains('?') && DataOra.Trova(orig, ora) is { HaOra: true } da
                 && Regex.IsMatch(Testo.Normalizza(da.Resto), @"^appuntamento (?!di$|del$|delle$|per$|a$|alle$)\S")))
        {
            var d = DataOra.Trova(orig, ora);
            return new(Tipo.ImpegniDelGiorno, orig, d);
        }

        if ((Ha(@"\b(un altro giorno|un altra volta|un altro momento|piu avanti|in un altro momento)\b") && Ha(@"\b(la faccio|lo faccio|ci vado|vado|lo|la|li|le)\b") && !Ha(@"\b(ricordami|segna|segnami)\b")
             || Ha(@"\b(sposta|spostalo|spostala|spostami|rimanda|anticipa|posticipa|spostamel[oa]|anticipal[oa]|posticipal[oa]|rimandal[oa]|mettil[oa]|mettimel[oa])\b")
             // "modifica il dentista", "cambia l'appuntamento del dentista", "correggi il dentista": si cambia quando, non si cancella
             || Ha(Modificare) && !Ha(@"\b(cancell\w*|elimin\w*|togli\w*|annull\w*|disdi\w*|voce|volume|grandezza|nome|password|colore|canale|musica|impostazion\w*|idea|discorso|argomento|preavviso)\b")
             // "il dentista non e' domani, e' venerdi' alle 11", "il dentista va a venerdi'", "il dentista passa a venerdi'"
             // "il dentista e' alle 11, non alle 12", "non alle 12 ma alle 11"
             || Ha(@"\balle \w+(?: e \w+)?,? non (?:alle|a) \w+|\bnon (?:e )?(?:alle|a) \w+(?: e \w+)?,? (?:ma|e) (?:alle|a) \w+")
             || Ha(@"\bnon e (?:piu )?" + GiornoParola + @"\b.*\b(?:e|ma) " + GiornoParola + @"\b|\b(?:va|passa|slitta) (?:a|al|alle|ad) " + GiornoParola + @"\b"))
            && DaIntento("SPOSTA", frase, ora) is Comando sp) return sp;
        if (Ha(@"\bnon (vado|andro|ci vado|posso andare|riesco ad andare|posso piu andare)( piu)? (dal|dalla|dallo|dall|al|alla|allo|all|in|a|da)\b") && !Ha(@"\b(ricordami|segna|devo)\b")
            || Ha(@"\b(cancella|(?<!\b(?:del|il|al|dal|nel|sul|un|al mio|il mio) )cancello|annulla|annullo|togli|elimina|elimino|disdici|levami|leva)\b|\b(cancella|annulla|elimina|disdici)(l[ioae]|meli|mela|melo)\b|\btogli(l[ioae]|el[ioae]|meli)\b|\blevali\b|\blevale\b"))
            return new(Tipo.CancellaAppuntamento, orig, DataOra.Trova(orig, ora), Argomento: Argomento(s));

        // "ho tempo venerdi' mattina?", "sono libero giovedi'?", "ho da fare domani?": gli impegni di quel giorno
        if (Ha(@"^(e |ma |allora )?(ho tempo|sono liber[oa]|ho da fare|sono impegnat[oa]|sono occupat[oa]|ho niente|ho qualcosa)\b") && DataOra.Trova(orig, ora) is { HaData: true } dl)
            return new(Tipo.ImpegniDelGiorno, orig, dl);
        // "mi ha risposto il geometra?", "mi ha scritto Giulia?": una mail
        if (Ha(@"^(e |ma )?(mi ha|mi hanno|ha|hanno) (risposto|scritto|mandato una mail|mandato una e ?mail|mandato la mail|mandato qualcosa)\b") && !Ha(@"\b(appuntament\w*|ricordami|segna)\b"))
            return new(Tipo.CercaMail, orig, Argomento: Argomento(Regex.Replace(s, @"^(e |ma )?(mi ha|mi hanno|ha|hanno) (risposto|scritto|mandato una mail|mandato una e ?mail|mandato la mail|mandato qualcosa)\b|\b(il|lo|la|l|i|gli|le)\b", " ")));
        // complimenti: "ti voglio bene", "sei bravissimo"
        if (Ha(@"^(ghiotto )?(ti voglio bene|ti voglio tanto bene|sei (bravo|bravissimo|brava|bravissima|bello|bellissimo|simpatico|simpaticissimo|carino|un tesoro|gentile|gentilissimo|forte|un amico|il migliore|proprio bravo))( ghiotto)?$"))
            return new(Tipo.Altro, orig, Argomento: "complimento");
        // "dove sono le chiavi?", "dove ho messo gli occhiali?": lo cerca in quello che si e' segnato
        if (Ha(@"^(e |ma |sai |ti ricordi )?dove (sono|e|ho messo|ho lasciato|avevo messo|avevo lasciato|stanno|sta|si trova|si trovano|ho nascosto|tengo)\b") && !Ha(@"\b(devo|dovro|domani|dopodomani|appuntamento|vado|andare)\b"))
            return new(Tipo.DomandaPassato, orig, null, Argomento: Argomento(s));
        // dove sta una cosa: "ricordati che le chiavi sono nel cassetto", "segna che gli occhiali li ho messi sul comodino"
        if (!orig.TrimEnd().EndsWith('?') && Ha(@"^(ricordati|ricorda|segna|segnati|annota|annotati|appuntati|prendi nota|memorizza|tieni a mente) (che|bene che) ")
            && Ha(@"\b(sono|e|stanno|sta|si trova|si trovano|li ho messi|le ho messe|l ho messo|l ho messa|la ho messa|lo ho messo|ho messo|ho lasciato|li ho lasciati|le ho lasciate|ho nascosto|ho riposto) (nel|nella|nello|nei|nelle|sul|sulla|sullo|sui|sulle|in|dentro|sotto|sopra|dietro|vicino|accanto|a|al|alla|da|dal|dalla)\b")
            && !Ha(@"\b(domani|dopodomani|alle|devo|dovro)\b"))
        {
            var dove = PulisciNota(s);
            // "gli occhiali li ho messi sul comodino" -> "ho messo gli occhiali sul comodino"
            dove = Regex.Replace(dove, @"^(.+?) (?:li|le|lo|la|l) ho (mess|lasciat|nascost|ripost)[oiae] (.+)$", "ho $2o $1 $3");
            return new(Tipo.NotaPassato, orig, null, Argomento: dove);
        }
        // un fatto da tenere a mente: "ricordati che il codice del cancello e' 1234", "segna che il numero del medico e' ..."
        if (!orig.TrimEnd().EndsWith('?') && Ha(@"^(ricordati|ricorda|segna|segnati|annota|annotati|appuntati|prendi nota|memorizza|tieni a mente) (che|bene che) (il|lo|la|l|i|gli|le|mio|mia|miei|mie) \w+.* (e|sono) \S")
            && !Ha(@"\b(domani|dopodomani|alle|devo|dovro|appuntamento|stasera|stamattina)\b"))
            return new(Tipo.NotaPassato, orig, null, Argomento: PulisciNota(s));
        // un fatto detto senza "ricordati": "le chiavi sono nel cassetto della cucina", "il numero del medico e' 333..."
        if (!orig.TrimEnd().EndsWith('?')
            && (Ha(@"^(il|lo|la|l|i|gli|le|mio|mia|miei|mie) (\w+ ){0,4}(sono|e|stanno|sta|si trova|si trovano) (nel|nella|nello|nei|nelle|sul|sulla|sullo|sui|sulle|dentro|sotto|sopra|dietro|vicino|accanto)\b")
                || Ha(@"^(il|lo|la|l|i) (numero|password|codice|pin|indirizzo|telefono|cellulare|targa|combinazione|parola d ordine)\b.* (e|sono) \S"))
            && !Ha(@"\b(domani|dopodomani|alle|oggi|stasera|devo|dovro|appuntament\w*|visita|dentista|medico che|cena|pranzo|riunione|festa|impegn\w*)\b"))
            return new(Tipo.NotaPassato, orig, null, Argomento: PulisciNota(s));
        // "cosa ti ho detto ieri?", "cosa ti avevo detto?": le note di quel giorno (o le ultime)
        if (Ha(@"^(e |ma |allora )?(cosa|che cosa|che) ti (ho|avevo) (detto|chiesto di ricordare|fatto segnare|detto di ricordare)\b"))
            return new(Tipo.Altro, orig, DataOra.Trova(orig, ora), Argomento: "detto");
        // "qual e' il codice del cancello?", "qual e' il numero del medico?": lo cerca in quello che si e' segnato
        if (Ha(@"^(e |ma |sai |ti ricordi )?(qual e|quale e|quali sono|qual era|quale era|che numero ha|cos e|com e) (il|lo|la|l|i|gli|le|mio|mia|miei|mie) \w")
            && !Ha(@"\b(appuntament\w*|impegn\w*|giorno|ora|ore|data|tempo|nome|tuo|tua|mese|anno|prossim\w*)\b"))
            return new(Tipo.DomandaPassato, orig, null, Argomento: Argomento(s));
        // nota sul passato: "ricordati che oggi ho venduto la macchina", "segna che ieri ho pagato il bollo"
        if (!orig.TrimEnd().EndsWith('?') && (Ha(@"\b(ricordati|segna|segnati|annota|annotati|appuntati|prendi nota|scrivi|memorizza|tieni a mente)\b") || Ha(@"^ricordami che\b")) && Ha(@"\b(ho|sono|abbiamo|e stato|e venuto|e arrivato)\b")
            // il passato vuole il participio ("ho preso", "sono andato"): "ricordami che ho pranzo da Maria" e' futuro
            && Ha(@"\b(ho|sono|abbiamo|siamo|e) (gia |appena )?\w+(ato|ata|ati|ate|uto|uta|uti|ito|ita|iti|tto|tta|sto|sta|so|sa|rso|lto|nto|nta)\b|\be (stato|venuto|arrivato|passato)\b")
            && !Ha(@"\b(devo|dovro|ho appuntamento|ho la|ho il|ho una|ho un)\b(?! .*\bfatto\b)"))
        {
            var d = DataOra.Trova(orig, ora, passato: true);
            if (d == null || d.Quando.Date <= ora.Date)
                return new(Tipo.NotaPassato, orig, d, Argomento: PulisciNota(d?.Resto ?? s));
        }

        // "mangiato il risotto", "preso la pastiglia" (il riconoscimento ha perso "ho"): e' una cosa fatta da segnare
        if (Ha(@"^(ho |ho gia |gia ho |ho appena |gia |appena )?(?!(?:spostat|cancellat|annullat|rimandat|anticipat|posticipat|saltat|arrivat|fissat|segnat|capit|sentit|finit|detto|fatto|mandat|inviat|spedit|ricevut|scritt|indirizzat|cercat|trovat|prenotat|dimenticat|pers|mess)\w*\b)[a-z]{2,}(ato|ata|ati|ate|uto|uta|uti|ito|ita|iti|eso|esa|eso)\b (il|lo|la|l|i|gli|le|un|una|uno|del|della|dei|delle|al|alla|dal|dalla|in|a|da|con|tutto|tutta)\b")
            && (DataOra.Trova(orig, ora) is not { } dn0 || !dn0.HaData || dn0.Quando.Date <= ora.Date))
            return new(Tipo.NotaPassato, orig, DataOra.Trova(orig, ora), Argomento: PulisciNota(DataOra.Trova(orig, ora)?.Resto ?? s));
        // "sono andato dal barbiere", "ieri sono stata in banca", "stamattina siamo passati in farmacia": cose fatte, da segnare
        if (!orig.TrimEnd().EndsWith('?') && Ha(@"^(oggi |ieri |stamattina |stamani |oggi pomeriggio |ieri sera |ieri mattina |poco fa |prima |adesso |ora |gia |finalmente )*(sono|siamo) (gia |appena |finalmente )?(andat[oaie]|stat[oaie]|passat[oaie]|tornat[oaie]|uscit[oaie]) (dal|dalla|dallo|dall|dai|da|in|al|alla|allo|all|a|nel|nella|ad|alle|ai)\b")
            && !Ha(@"\b(domani|dopodomani|prossim\w*|devo|dovro)\b")
            && (DataOra.Trova(orig, ora, passato: true) is not { } dn1 || !dn1.HaData || dn1.Quando.Date <= ora.Date))
            return new(Tipo.NotaPassato, orig, DataOra.Trova(orig, ora, passato: true), Argomento: PulisciNota(DataOra.Trova(orig, ora, passato: true)?.Resto ?? s));
        // "oggi ho telefonato a Maria", "due settimane fa ho visto il dottore": un giorno gia' passato (o oggi) e "ho" + participio
        // sono una cosa gia' fatta, da segnare; non un appuntamento che si chiama "telefonato a Maria"
        if (CosaFatta(orig, ora) is Comando fatta) return fatta;
        // nuovo appuntamento: serve una data o un'ora
        var dt = DataOra.Trova(orig, ora);
        // "e venerdi'?", "e per dopodomani?", "e la settimana prossima?" (dopo gli impegni di un giorno): solo un giorno, niente cosa
        if (dt is { HaData: true, HaOra: false } && Ha(@"^(e|ed|e per|e invece|invece|e poi|e per il|e il|e la|e di)\b")
            && Regex.Replace(Testo.Normalizza(dt.Resto), @"\b(e|ed|per|invece|poi|il|la|di|ho|c e|cosa|qualcosa|allora)\b", " ").Trim().Length == 0)
            return new(Tipo.ImpegniDelGiorno, orig, dt);
        // "sabato e domenica", "domani e dopodomani": due giorni e nessuna cosa = gli impegni di quei giorni
        if (dt is { HaData: true, HaOra: false } && AltroGiorno(dt.Resto, ora))
            return new(Tipo.ImpegniDelGiorno, orig, dt);
        if (dt != null && (dt.HaOra || dt.HaData))
        {
            var titolo = Pulisci(dt.Resto);
            if (Regex.IsMatch(titolo, @"^(per|a|al|alla|alle|di|da|il|la|lo|le|in|nel|con|su)$")) titolo = "";
            // "ricordamelo tra 10 minuti": "ricordamelo" non e' il titolo (si chiede cosa)
            if (Regex.IsMatch(titolo, @"^(il |lo |la )?(ricordamelo|ricordamela|ricordameli|ricordatelo|dimmelo|dimmela|avvisami|avvertimi|ripetimelo|ridimmelo)$")) titolo = "";   // "metti un appuntamento per domani"
            if (NonTitolo.IsMatch(titolo)) titolo = "";
            // "ricordami una cosa domani alle 9", "segnami qualcosa per venerdi'": la cosa non l'ha detta (si chiede)
            if (CosaQualunque.IsMatch(titolo)) titolo = "";
            if (Ordinale.IsMatch(titolo) || AltroGiorno(titolo, ora)) titolo = "";
            if (titolo.Length > 0) return new(Tipo.NuovoAppuntamento, orig, dt, Argomento: titolo);
            if (CreaSenzaCosa.IsMatch(s)) return new(Tipo.NuovoAppuntamento, orig, dt, Argomento: "");
            // frase troncata: "domani alle...", "venerdi' devo...", "il 20 ho la...": si chiede cosa
            if (Regex.IsMatch(s.TrimEnd(), @"\b(alle|all|verso le|devo|dovro|devo andare|ho un|ho una|ho il|ho la|ho lo|ho l|ho appuntamento|c e un|c e una)$")) return new(Tipo.NuovoAppuntamento, orig, dt, Argomento: "");
        }
        // "aggiungi un appuntamento", "nuovo appuntamento": senza giorno e senza cosa
        if (NuovoVuoto.IsMatch(s))
            return new(Tipo.NuovoAppuntamento, orig, new DataTrovata(ora, false, false, "", null), Argomento: "");
        if (SegnaUnaParola.Match(s) is { Success: true } una && !Regex.IsMatch(una.Groups[1].Value, @"^(appuntamento|impegno|promemoria|questo|quello|tutto|niente|grazie)$"))
            return new(Tipo.NuovoAppuntamento, orig, new DataTrovata(ora, false, false, una.Groups[1].Value, null), Argomento: una.Groups[1].Value);
        // "ricordami di chiamare Luigi", "segnami il parrucchiere": e' un appuntamento anche senza giorno (si chiede quando)
        if (Esplicito.IsMatch(s) && Pulisci(s) is { Length: > 2 } cosa)
            return new(Tipo.NuovoAppuntamento, orig, new DataTrovata(ora, false, false, cosa, null), Argomento: cosa);
        // "ciao", "buongiorno"... non sono piu' un comando: lo attiva solo il suo nome. Resta "ci sei?", "mi senti?"
        if (Ha(@"^(sei sveglio|sei sveglia|ci sei|mi senti|sei li|sei qui|sei qua)$")) return new(Tipo.Saluto, orig);
        return new(Tipo.NonCapito, orig);
    }

    /// <summary>
    /// Unisce le regole e il classificatore (modello che riconosce il tipo di frase).
    /// Il classificatore decide il TIPO quando e' sicuro; giorno, ora e "cosa" li estraggono sempre le regole.
    /// </summary>
    /// <summary>Parole che chiedono proprio di segnare qualcosa per il futuro.</summary>
    /// <summary>"aggiungi un appuntamento", "mi segni un appuntamento", "puoi segnarmi una cosa", "segna": senza giorno e senza cosa.</summary>
    /// <summary>"quanto manca al dentista?", "fra quanto devo andare in banca?", "quanto tempo ho prima del dentista?"</summary>
    static readonly Regex QuantoManca = new(@"^(e )?(quanto manca|quanto ci vuole|tra quanto|fra quanto|quanto tempo (ho|manca|mi resta|c e)( ancora)? prima|quanto tempo manca|quanti giorni (mancano|manca)( ancora)? (a|al|alla|allo|all|ai|alle)|quante ore (mancano|manca) (a|al|alla|allo|all))\b");
    static readonly Regex NuovoVuoto = new(@"^(?:(?:mi |me )?(?:aggiung\w*|inserisc\w*|segna|segnami|segni|segnare|segnarmi|metti|mettimi|mettere|fissa|fissami|fissi|fissare|crea|creami|scrivi|scrivimi|annota|annotami|prendi nota)|(?:puoi|potresti|vorrei|voglio|devo|mi puoi|me lo puoi) (?:aggiungere|segnare|segnarmi|mettere|mettermi|fissare|fissarmi|scrivere|annotare|creare))(?: in calendario| sul calendario| nel calendario| in agenda)?(?: un| una| un altro| un altra)?(?: nuovo| nuova)?(?: (?:appuntamento|impegno|promemoria|cosa|evento))?(?: in calendario| sul calendario| nel calendario| in agenda)?$|^nuovo (?:appuntamento|impegno)$"
        // "ho un appuntamento", "devo andare", "ricordami di" (e poi si e' fermato)
        + @"|^(?:io )?(?:ho|avrei|c e|ce|ho fissato|mi hanno fissato|ho preso|ho prenotato)(?: un| l| una)? ?(?:appuntamento|impegno|visita)(?: nuovo| fissato| fissata)?(?: con| per| da| dal| dalla| alle| a)?$"
        + @"|^(?:ricordami|ricordati|ricordarmi|mi ricordi|mi devi ricordare|devi ricordarmi|segnami|segnati)(?: di)? (?:una cosa|qualcosa|un impegno|un appuntamento)$"
        + @"|^(?:devo andare|devo andare a|devo andare da|devo andare dal|ricordami|ricordami di|ricordami che|ricordati di|ricordati che|mi devo ricordare|mi devo ricordare di|mi ricordi di)$");
    /// <summary>"segna dottore", "fissami parrucchiere": il verbo e una cosa sola.</summary>
    static readonly Regex SegnaUnaParola = new(@"^(?:segna|segnami|ricordami|fissa|fissami|aggiungi|aggiungimi|mettimi|prenota|prenotami|annota) ([a-z]{4,})$");
    static readonly Regex Esplicito = new(@"^(ricordami|ricordarmi|segnami|segna|segnati|annota|annotati|appuntati|metti in agenda|metti|mettimi|aggiungi|aggiungimi|inserisci|crea|fissa|fissami|devo|dovro|mi devo ricordare|avvisami|avvertimi) (?:piu tardi |poi |dopo )?(di |che devo |che ho |che c e |che )?(chiamare|telefonare|andare|pagare|comprare|prendere|portare|ritirare|passare|fare|prenotare|mandare|il |la |lo |l |gli |le |un |una |dal |dalla |dallo |dall |al |alla |da |pranzo|cena|colazione|visita|riunione|appuntamento)");

    /// <summary>"si'", "no", "anzi", "volevo dire" rimasti da soli accanto a una data: sono una risposta o una correzione,
    /// mai il nome di un appuntamento ("si' domani alle dieci" segnava un appuntamento chiamato "si").</summary>
    /// <summary>"una cosa", "qualcosa", "un impegno": non e' il nome dell'appuntamento, e' che non l'ha ancora detto.</summary>
    static readonly Regex CosaQualunque = new(@"^(?:una |un |qualche |un altra |un altro )?(?:cosa|cosetta|qualcosa|qualche cosa|impegno|appuntamento|faccenda|roba)$");
    /// <summary>"il secondo", "la prima", "l'ultimo" da soli: indicano una cosa di un elenco, non sono mai il nome di un appuntamento.</summary>
    static readonly Regex Ordinale = new(@"^(?:(?:il|lo|la|l'|l|quello|quella) ?)?(?:primo|prima|secondo|seconda|terzo|terza|quarto|quarta|quinto|quinta|ultimo|ultima)$");
    /// <summary>Quello che resta accanto a un giorno e' una congiunzione e un altro giorno ("e domenica", "o dopodomani"):
    /// non e' il nome di una cosa.</summary>
    static bool AltroGiorno(string? resto, DateTime ora) =>
        Regex.Match(Testo.Normalizza(resto ?? ""), @"^(?:e|ed|o|oppure|e anche|e poi) (.+)$") is { Success: true } m
        && DataOra.Trova(m.Groups[1].Value, ora) is { HaData: true, HaOra: false } d2 && Pulisci(d2.Resto ?? "").Length == 0;
    public static readonly Regex NonTitolo = new(@"^(?:(?:si|sì|no|nono|ok|okay|esatto|giusto|certo|anzi|scusa|scusami|cioe|aspetta|volevo dire|intendevo|ho detto|mi sono sbagliato|ho sbagliato)\s*)+$");

    /// <summary>Toglie le parole di correzione davanti ("no, il 20", "anzi venerdi'", "no volevo dire il 20"): resta il dato nuovo.</summary>
    public static string SenzaCorrezione(string frase) =>
        Regex.Replace(frase.Trim(), @"^(?:(?:no|nono|anzi|scusa|scusami|cioè|cioe|aspetta|ah|oh|volevo dire|intendevo dire|intendevo|ho detto|mi sono sbagliato|mi sono sbagliata|ho sbagliato|ho detto male)\b[\s,.!:;]*)+(?=\S)", "", RegexOptions.IgnoreCase);

    const string GiornoParola = @"(?:oggi|domani|dopodomani|lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica|il \d{1,2}|il primo)";
    /// <summary>Parole che dicono proprio di spostare (o che e' stato spostato).</summary>
    /// <summary>"modifica", "cambia", "correggi" un appuntamento: e' uno spostamento (mai una cancellazione).</summary>
    const string Modificare = @"^(?:(?:mi|me lo|me la|puoi|potresti|vorrei|voglio|devo) )?(?:modific\w*|cambi(?:a|ami|alo|ala|are|armi|arlo|arla)|corregg\w*)\b";
    static readonly Regex Spostare = new(@"\b(spost\w*|rimand\w*|anticip\w*|posticip\w*|cambia\w*|modific\w*|corregg\w*|invece|slitt\w*|passat[oa]|non e piu)\b|\bnon e " + GiornoParola + @"\b|\b(?:va|passa) (?:a|al|alle|ad) " + GiornoParola + @"\b");
    static readonly Regex Cancellare = new(@"\b(cancell\w*|annull\w*|togli\w*|elimin\w*|disdi\w*|disdett\w*|lev\w*|saltat\w*|salta|non c e piu|non (vado|devo|si fa|ci vado) piu|non (vado|andro|ci vado|posso andare) (dal|dalla|dallo|dall|al|alla|in|a|da)|niente)\b");

    public static Comando Capisci(string frase, DateTime ora, string? intento, float sicurezza) =>
        ConRipetizione(CapisciConIntento(frase, ora, intento, sicurezza), frase, ora);

    static Comando CapisciConIntento(string frase, DateTime ora, string? intento, float sicurezza)
    {
        var r = CapisciFrase(frase, ora);
        if (intento == null) return r;
        // "ogni mese pago l'affitto", "tutti i giorni alle 8 la pastiglia": la ripetizione detta a parole, in una frase che per le
        // regole e' un impegno da segnare (o che senza quelle parole non capivano) e che non e' una domanda. Di ripetizioni il
        // classificatore non ne ha mai viste (per lui "ogni mese pago l'affitto" e' la posta): qui valgono le regole. Restano sue
        // le domande ("cosa faccio ogni lunedì?") e i comandi detti con le loro parole (cancella, sposta)
        if (r.Tipo is Tipo.NuovoAppuntamento or Tipo.NonCapito or Tipo.Altro && ConRipetizione(r, frase, ora) is { Ripete.Regola: not null } serie
            && !SembraDomanda(frase) && !(sicurezza >= 0.55f && intento == "IMPEGNI")
            && !(sicurezza >= 0.55f && Testo.Normalizza(SenzaAttivazione(frase)) is var nrip && (intento == "CANCELLA" && Cancellare.IsMatch(nrip) || intento == "SPOSTA" && Spostare.IsMatch(nrip))))
            return serie;
        // "si'", "no", "ok" da soli: sono risposte, qualunque cosa pensi il classificatore
        if (r.Tipo is Tipo.Conferma or Tipo.Rifiuto && Testo.Normalizza(SenzaAttivazione(frase)).Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 2
            && intento is not ("SI" or "NO" or "DORMI" or "GRAZIE")) return r;
        // risposte speciali ("come ti chiami", "cancella la mail") e congedi ("a domani"): le regole sono sicure
        if (r.Tipo == Tipo.Altro && r.Argomento != null) return r;
        // un saluto ("arrivederci", "a domani", "buonanotte") non e' un comando, qualunque cosa pensi il classificatore
        if (r.Tipo == Tipo.NonCapito && r.Argomento == Saluto) return r;
        if (r.Tipo == Tipo.ImpegniDelGiorno && r.Argomento == "*prossimi") return r;
        // "che giorno e' il 25?", "quanti giorni mancano a Natale?": domanda sul calendario, non un appuntamento
        if (r.Tipo == Tipo.ChiedeOra && r.Data != null) return r;
        if (r.Tipo == Tipo.DomandaPassato && QuantoManca.IsMatch(Testo.Normalizza(SenzaAttivazione(frase)))) return r;
        // "segnati che oggi ho preso la pastiglia": e' da segnare, non una domanda (anche se il classificatore dice "passato")
        if (r.Tipo == Tipo.NotaPassato && intento is "PASSATO" or "NOTA" && !frase.TrimEnd().EndsWith('?')
            && Regex.IsMatch(Testo.Normalizza(SenzaAttivazione(frase)), @"^(segna|segnati|segnami|annota|annotati|scrivi|scriviti|ricordati|memorizza|prendi nota|tieni a mente)\b")) return r;
        // "cancella"/"sposta" dal classificatore ma nella frase non c'e' nessuna parola per farlo: vale quello che dicono le regole
        // ("non mi ricordo piu' quando ho il dentista" non e' una cancellazione)
        if (r.Tipo != Tipo.NonCapito && Testo.Normalizza(SenzaAttivazione(frase)) is var nint
            && (intento == "CANCELLA" && !Cancellare.IsMatch(nint) || intento == "SPOSTA" && !Spostare.IsMatch(nint))) return r;
        if (r.Tipo == Tipo.Dormi && intento is not ("DORMI" or "GRAZIE")) return r;
        // "cambia il preavviso a due ore": le regole hanno visto la parola "preavviso" e una durata; non e' uno spostamento
        // ("a due ore" non e' "alle 2") ne' un appuntamento che si chiama "preavviso"
        if (r.Tipo == Tipo.ImpostaPreavviso && r.Durata != null && intento is not "PREAVVISO" && Regex.IsMatch(Testo.Normalizza(SenzaAttivazione(frase)), @"\bpreavviso\b")) return r;
        // "oggi ho telefonato a Maria": una cosa gia' fatta (giorno non futuro, "ho" + participio) non e' un appuntamento nuovo
        if (r.Tipo == Tipo.NotaPassato && intento is "APP" or "IMPEGNI" or "ALTRO" && CosaFatta(TogliAttivazione(Correzioni.Applica(frase)), ora) != null) return r;
        // "appuntamento", "promemoria" da soli: si apre il giro "Che appuntamento e'?"
        if (Regex.IsMatch(Testo.Normalizza(SenzaAttivazione(frase)).Trim(), @"^(un |nuovo |nuova |un nuovo )?(appuntamento|promemoria|impegno)( nuovo)?$")) return r;
        // "c'e' qualcosa dalla banca?": le regole hanno visto proprio la posta
        if (r.Tipo == Tipo.CercaMail && intento is "IMPEGNI" or "APP" or "ALTRO" or "PASSATO") return r;
        if (sicurezza >= 0.55f || (r.Tipo == Tipo.NonCapito && sicurezza >= 0.35f))
        {
            // "il dentista va a venerdi'", "cancella il dentista domani alle 10": il verbo dice gia' cosa fare
            if (r.Tipo is Tipo.SpostaAppuntamento or Tipo.CancellaAppuntamento && intento == "APP") return r;
            if (r.Tipo == Tipo.NuovoAppuntamento)
            {
                var n = Testo.Normalizza(SenzaAttivazione(frase));
                // "segna una cena con Luigi", "fissa il parrucchiere": chiede proprio di segnare, non e' "altro"
                if (intento is "ALTRO" or "IMPEGNI" or "GRAZIE" && (Esplicito.IsMatch(n) || NuovoVuoto.IsMatch(n) || SegnaUnaParola.IsMatch(n))) return r;
                // "ho un impegno giovedi' alle 16": lo sta dicendo (c'e' l'ora, non e' una domanda), manca solo cosa
                if (intento == "IMPEGNI" && r.Data is { HaOra: true } && !frase.Contains('?')
                    && Regex.IsMatch(n, @"^(?:\w+ ){0,3}?(?:ho|avrei|c e|ci sarebbe|mi hanno (?:dato|fissato|messo)|ho preso|ho fissato) (?:un|una|un altro|un altra) (?:impegno|appuntamento|visita|cosa)\b")) return r;
                // "giovedi' mi tocca andare dal dentista alle 5": senza un verbo di spostamento non si sposta niente
                if (intento == "SPOSTA" && !Spostare.IsMatch(n)) return r;
                // ...e senza una parola di cancellazione non si cancella niente
                if (intento == "CANCELLA" && !Cancellare.IsMatch(n)) return r;
            }
            return DaIntento(intento, frase, ora) ?? r;
        }
        // "che si mangia oggi": le regole vedono un giorno e pensano a un appuntamento; il classificatore dice di no
        if (intento == "ALTRO" && sicurezza >= 0.4f && r.Tipo == Tipo.NuovoAppuntamento && Testo.Normalizza(SenzaAttivazione(frase)) is var na
            && !Esplicito.IsMatch(na) && !NuovoVuoto.IsMatch(na) && !SegnaUnaParola.IsMatch(na)) return new Comando(Tipo.Altro, frase);
        return r;
    }

    public static Comando? DaIntento(string intento, string frase, DateTime ora)
    {
        var orig = TogliAttivazione(Correzioni.Applica(frase));
        var s = Testo.Normalizza(orig);
        bool Ha(string p) => Regex.IsMatch(s, p);
        switch (intento)
        {
            case "APP":
            {
                var d = DataOra.Trova(orig, ora);
                var titolo = Pulisci(d?.Resto ?? s);
                if (Regex.IsMatch(titolo, @"^(per|a|al|alla|alle|di|da|il|la|lo|le|in|nel|con|su)$")) titolo = "";
            // "ricordamelo tra 10 minuti": "ricordamelo" non e' il titolo (si chiede cosa)
            if (Regex.IsMatch(titolo, @"^(il |lo |la )?(ricordamelo|ricordamela|ricordameli|ricordatelo|dimmelo|dimmela|avvisami|avvertimi|ripetimelo|ridimmelo)$")) titolo = "";
                if (NonTitolo.IsMatch(titolo)) titolo = "";
                if (CosaQualunque.IsMatch(titolo)) titolo = "";
                if (Ordinale.IsMatch(titolo) || d != null && AltroGiorno(titolo, ora)) titolo = "";
                if (titolo.Length == 0)
                    return CreaSenzaCosa.IsMatch(s) ? new(Tipo.NuovoAppuntamento, orig, d ?? new DataTrovata(ora, false, false, "", null), Argomento: "") : null;
                return new(Tipo.NuovoAppuntamento, orig, d ?? new DataTrovata(ora, false, false, titolo, null), Argomento: titolo);
            }
            // "ho gia' preso la pastiglia oggi?": col punto di domanda e' una domanda, non una cosa da segnare
            case "NOTA" when orig.TrimEnd().EndsWith('?'): return new(Tipo.DomandaPassato, orig, DataOra.Trova(orig, ora), Argomento: Argomento(s));
            case "NOTA":
            {
                // una cosa gia' fatta: "il 3 dicembre ho fatto il vaccino" e' il 3 dicembre passato, non il prossimo
                var d = DataOra.Trova(orig, ora, passato: true);
                if (d is { HaData: true } && d.Quando.Date > ora.Date) d = DataOra.Trova(orig, ora);
                return new(Tipo.NotaPassato, orig, d, Argomento: PulisciNota(d?.Resto ?? s));
            }
            case "PASSATO": return new(Tipo.DomandaPassato, orig, DataOra.Trova(orig, ora), Argomento: Argomento(s));
            case "IMPEGNI":
            {
                var d = DataOra.Trova(orig, ora);
                var arg = Pulisci(Regex.Replace(d?.Resto ?? s, @"\b(a che ora|che ora|quando|e|c e|ho|devo|sono|libero|occupato|impegni|impegnato|qualcosa|cosa|che|da fare|in programma|programma|dimmi|leggimi|gli|i|appuntamenti|agenda|l agenda|della|del|di|per|questa|settimana|fare|andare)\b", " "));
                return new(Tipo.ImpegniDelGiorno, orig, d, Argomento: arg.Length > 2 ? arg : null);
            }
            case "CANCELLA": return new(Tipo.CancellaAppuntamento, orig, DataOra.Trova(orig, ora), Argomento: Argomento(Regex.Replace(s, @"\b(non vado piu|non devo piu andare|non c e piu|e saltat[oa]|l hanno annullat[oa]|non la faccio piu|non lo faccio piu|levami|cancellami|toglimi|dal calendario)\b", " ")));
            case "SPOSTA":
            {
                // "... alle 11, non alle 12": l'ora vecchia non e' quella nuova
                orig = Regex.Replace(orig, @"(?i),?\s*\bnon (?:è |e )?(?:alle|a|all')\s*\w+(?: e (?:mezza|un quarto|tre quarti|\d+))?\b", " ");
                orig = Regex.Replace(orig, @"(?i)\s+ma\s+(?=alle|a |all')", " ");
                // "sposta il dentista al 20": "al 20" e' il giorno 20, come "il 20" ("al 3 gennaio" lo era gia')
                var conGiorno = Regex.Replace(orig, @"(?i)\b(?:al|a il) (\d{1,2})(?![\d:\.,]|\s*(?:e mezza|e un quarto|meno|piano)\b)", m => int.Parse(m.Groups[1].Value) is >= 1 and <= 31 ? "il " + m.Groups[1].Value : m.Value);
                var d = DataOra.Trova(conGiorno, ora);
                var arg = Pulisci(Regex.Replace(d?.Resto ?? s, @"\b(sposta|spostami|spostalo|spostala|rimanda|anticipa|posticipa|la faccio|lo faccio|ci vado|un altro giorno|un altra volta|un altro momento|in un altro momento|piu avanti|cambia l ora di|cambia|cambiami|cambial[oa]|cambiare|modific\w*|corregg\w*|alla stessa ora|stessa ora|l hanno spostat[oa]|e stat[oa] spostat[oa]|e passat[oa]|spostat[oa]|invece|non e piu|ma|metti|mettil[oa]|mettimel[oa]|spostamel[oa]|anticipal[oa]|posticipal[oa]|rimandal[oa]|a|al|alle|da|di)\b", " "));
                return new(Tipo.SpostaAppuntamento, orig, d, Argomento: arg);
            }
            // si', no, grazie: decidono cose (cancellare, chiudere): il classificatore da solo non basta, ci vuole la parola
            // (banco di prova: "che impegno tu mano" era "GRAZIE" -> "Prego!")
            case "SI": return Ha(@"\b(si|sì|ok|okay|certo|va bene|esatto|giusto|corretto|d accordo|daccordo|perfetto|vai|fallo|procedi|confermo|sicuro|sicuramente|volentieri|magari)\b") ? new(Tipo.Conferma, orig) : null;
            case "NO": return Ha(@"\b(no|non|niente|nulla|lascia|lascia stare|annulla|aspetta|basta|macche|neanche)\b") ? new(Tipo.Rifiuto, orig) : null;
            // il classificatore da solo non basta: "a seconda" (= "apri la seconda" capito male) era "DORMI" e lo mandava a dormire
            // (e ci vuole un ordine - "dormi", "riposati", "vai" - o una parola che chiude - "basta", "a posto", "grazie", "niente":
            // "buonanotte", "ciao", "ok", "va bene", "tutto bene", "ho finito" non lo mandano piu' a dormire)
            case "DORMI": return Ha(@"\b(dorm\w*|nanna|ripos\w*|pisolino|basta|vai|va(?! ben)|andare|posto|apposto|grazie|niente|nulla)\b") ? new(Tipo.Dormi, orig) : null;
            // il classificatore da solo non basta: "aprio secondo", "dimmi che ho resona" non sono "nasconditi"
            case "NASCONDI": return Ha(@"\b(nascond\w*|spar\w*|scompar\w*|vattene|via|togliti|levati|spostati|sposta|parte|esci|lasciami|giu|mezzo|torno|vedere)\b") ? new(Tipo.Nasconditi, orig) : null;
            // ("fammi vedere", "mostrami": chiede di far vedere una cosa A LUI, non al gatto di farsi vedere)
            case "TORNA":
                return Regex.IsMatch(Regex.Replace(s, @"\b(?:fammi|fammelo|fammela|fammeli|fammele|farmi|facci|fateci|mi fai|mi fate|mi puoi far|mi puoi fare|mi vuoi far|mi vuoi fare|mi faresti|fai|far|fare) (?:un po |un attimo |subito )?(?:ri)?vedere\b", " "),
                                     @"\b(torn\w*|ritorn\w*|ricompar\w*|riappar\w*|dove|vedere|vedo|vieni|esci|fuori|mostrati|vivo|rivedere|qua|qui|nascondiglio)\b") ? new(Tipo.Ricompari, orig) : null;
            case "PREAVVISO":
            {
                // il classificatore da solo non basta: deve esserci "avvisami/avvertimi ... prima/anticipo"
                // "preavvisami di un'ora" = "un'ora prima"
                var conPrima = Regex.Replace(orig, @"\b(preavvis\w*) di (.+)$", "$1 $2 prima", RegexOptions.IgnoreCase);
                conPrima = Regex.Replace(conPrima, @"\b(avanti|in anticipo|di anticipo|d'anticipo|prima del tempo)\W*$", "prima", RegexOptions.IgnoreCase);
                if (!Ha(@"\b(avvis\w*|avvert\w*|preavvis\w*|promemoria|ricord\w*|dimmelo|dimmela|dimmi|fammelo|sapere)\b")
                    || !Regex.IsMatch(Testo.Normalizza(conPrima), @"\bprima\b|anticipo")) return null;
                var d = DataOra.Trova(Regex.Replace(conPrima, @"di anticipo|d'anticipo|in anticipo", "prima"), ora);
                return d?.Preavviso is TimeSpan p ? new(Tipo.ImpostaPreavviso, orig, Durata: p) : null;
            }
            // i messaggi: il fiuto del classificatore non basta ("password", "sms", "messaggio" scritti da soli accendevano
            // WhatsApp e aprivano le impostazioni). Per mandare ci vuole un verbo per mandare (o il nome WhatsApp in una frase);
            // per accendere o spegnere, che cambia un'impostazione salvata, ci vuole il verbo che lo dice
            case "WA_INVIA":
                return s.Contains(' ') && Ha(@"\b(mand\w*|invi\w*|spedisc\w*|scriv\w*|whats ?app|whatsup|wazzap|vozap)\b") ? new(Tipo.WhatsAppImpegni, orig, DataOra.Trova(orig, ora)) : null;
            case "WA_ON":
                return s.Contains(' ') && Ha(@"\b(attiv\w*|riattiv\w*|accend\w*|riaccend\w*|abilit\w*|rimett\w*|mett\w*|voglio|vorrei|mand\w*|invi\w*|ricominci\w*|riprend\w*)\b") ? new(Tipo.WhatsAppSiNo, orig, Attiva: true) : null;
            case "WA_OFF":
                return s.Contains(' ') && Ha(@"\b(disattiv\w*|spegn\w*|spent\w*|disabilit\w*|togli\w*|leva\w*|ferm\w*|smett\w*|basta|stop|non|niente|senza)\b") ? new(Tipo.WhatsAppSiNo, orig, Attiva: false) : null;
            case "MAIL": return new(Tipo.CercaMail, orig, Argomento: Argomento(Regex.Replace(s, @"\b(mi|ha|hanno|scritto|e|arrivat[oa]|qualcosa|c e|una|qualche|se|vedi|guarda|controlla|posta|dall|dalla|dal|della|del|dell|da|di)\b", " ")));
            // solo "Ghiotto" / "Ehi Ghiotto" (o un saluto vero: "ciao", "ci sei?") lo fa rispondere "Dimmi!":
            // il fiuto del classificatore non basta ("leggimi" scritto nella barra era SALUTO)
            case "SALUTO": return null;
            case "GRAZIE": return Ha(@"\b(grazie|ringrazi\w*|gentile|bravo|brava|grande|sei un tesoro)\b") ? new(Tipo.Grazie, orig) : null;
            case "ORA": return new(Tipo.ChiedeOra, orig);
            case "IMPOSTAZIONI": return new(Tipo.ApriImpostazioni, orig);
            case "CALENDARIO": return new(Tipo.ApriCalendario, orig);
            // "atti più picco" (= "fatti più piccolo" capito male) arrivava come VOLUME: "parlo più forte"
            case "VOLUME" when Ha(@"\b(picc\w*|picol\w*|grand\w*|gross\w*|rimpicciol\w*|ingrand\w*)"):
                return new(Tipo.Grandezza, orig, Attiva: !Ha(@"\b(picc|picol|rimpiccio|troppo grande|meno)\w*"));
            case "VOLUME": return new(Tipo.Volume, orig, Attiva: !Ha(@"\b(piano|abbassa|basso|bassa|meno|troppo forte|urli|zitto)\b"));
            // la grandezza del gatto deve dirla una parola della frase ("grande", "piccolo", "ingrandisci"...): "la più vecchia",
            // detto davanti a un elenco, arrivava come GRANDEZZA ("più ...") e il gatto si ingrandiva
            case "GRANDEZZA":
                return Ha(@"\b(grand|gross|picc|picol|rimpicc|impicc|ingrand|ingross|allarg|zoom|dimension|minuscol|enorm|gigant|ridimension)\w*")
                    ? new(Tipo.Grandezza, orig, Attiva: !Ha(@"\b(picc|picol|rimpiccio|troppo grande|meno)\w*")) : null;
            // "no hai capito male" era INSULTO: ci vuole una parola offensiva
            case "INSULTO": return null;
            case "ALTRO": return new(Tipo.Altro, orig);
        }
        return null;
    }

    // ================================================================ il testo scritto nella barra che e' un appuntamento
    /// <summary>Quello che non e' "una cosa": una ricerca, un programma da aprire, una domanda, la posta.</summary>
    static readonly Regex NonUnaCosa = new(@"^(?:(?:e|ma|allora|mi|per favore|puoi|potresti|vorrei|voglio)\s+)*(?:cerc\w*|trov\w*|apri\w*|avvia\w*|lancia|esegui|mostr\w*|fammi|fai|legg\w*|dove|dov|che|cosa|cos|chi|come|quando|perche|quant\w*|qual\w*)\b|\b(?:mail|mails|email|e mail|posta)\b");

    /// <summary>"Una cosa + un giorno + un'ora", in qualunque ordine ("dentista domani alle 5", "alle 17 dentista giovedi'",
    /// "foto tessera lunedi' alle 9"): e' un appuntamento. Non lo e' se il giorno e' gia' passato ("foto di ieri alle 5"),
    /// se manca la cosa, o se e' una ricerca, una domanda, un programma da aprire.</summary>
    public static Comando? CosaGiornoOra(string testo, DateTime ora)
    {
        if (testo.Contains('?') || NonUnaCosa.IsMatch(Testo.Normalizza(SenzaAttivazione(testo)))) return null;
        return DaIntento("APP", testo, ora) is { Data: { HaData: true, HaOra: true, Inesistente: null } d, Argomento: { Length: > 0 } } c
               && d.Quando.Date >= ora.Date ? c : null;
    }

    /// <summary>
    /// Il testo SCRITTO nella barra (senza un tasto filtro acceso) fa partire un appuntamento nuovo? Si' quando l'interprete lo
    /// capisce gia' cosi' ("dentista domani", "ricordami di chiamare Luigi", "segna il dentista domani alle 10") e sempre quando ha
    /// la forma "una cosa + un giorno + un'ora" ("foto tessera domani alle 5": mai una ricerca nel computer). Le ricerche col
    /// periodo ("fattura dicembre", "foto di ieri"), le parole sole, le domande e i comandi restano quello che sono.
    /// intento e sicurezza: quello che dice il classificatore, come per Capisci. Ritorna l'appuntamento capito, o null.
    /// </summary>
    public static Comando? AppuntamentoScritto(string testo, DateTime ora, string? intento = null, float sicurezza = 0)
    {
        var c = Capisci(testo, ora, intento, sicurezza);
        if (c.Tipo == Tipo.NuovoAppuntamento) return c;
        return c.Tipo is Tipo.CercaFile or Tipo.NonCapito || c.Tipo == Tipo.Altro && string.IsNullOrEmpty(c.Argomento) ? CosaGiornoOra(testo, ora) : null;
    }

    static readonly string[] Riempitivi =
    {
        "e anche", "e poi", "anche", "poi", "e inoltre", "inoltre",
        "mi raccomando", "mi aggiungi", "mi fissi", "mi inserisci", "mi scrivi", "mi annoti", "mi prendi", "chiamami che", "chiamami perche", "chiamami", "svegliami che", "svegliami perche", "mi e venuto in mente che", "mi e venuto in mente", "mi sono ricordato che", "mi sono ricordata che", "guarda che", "senti", "ascolta", "sai che",
        "avvisami che", "avvisami di", "avvisami", "avvertimi che", "avvertimi di", "avvertimi", "piu tardi", "quando torno", "quando esco", "quando rientro",
        "prendi nota di", "prendi nota che", "prendi nota", "prendere nota di", "prendere nota", "non farmi dimenticare di", "non farmi dimenticare", "non fammi dimenticare di", "non fammi dimenticare", "fammi ricordare di", "fammi ricordare", "mi vedo", "mi incontro", "ci vediamo", "mi devo ricordare di", "mi devo ricordare", "devo ricordarmi di", "non devo dimenticare di", "non dimenticare di", "non dimenticarti di", "per",
        "mi hanno fissato", "mi hanno dato", "mi hanno messo", "mi hanno prenotato", "ho prenotato", "ho fissato", "mi ricordi di", "mi ricordi", "mi segni", "mi segneresti", "segnare", "segnarmi", "mi metti", "mettere", "aggiungere", "di segnare", "di mettere", "di ricordarmi", "mi ricorderai di", "puoi ricordarmi di", "ricordarmi di", "ricordami", "ricorda", "ricordati", "che", "devo", "dovro", "andare", "segna", "segnami", "scrivi", "annota", "metti",
        "ho", "ci e", "c e", "ce", "un", "una", "appuntamento", "per favore", "grazie", "di", "memorizza", "tieni a mente",
        "quando e che", "e stata l ultima volta che", "e stata la ultima volta che", "e stata la prima volta che", "l ultima volta che", "la ultima volta che", "ti ricordi", "ricordi", "sai", "mi sai dire", "mi dici", "quando", "l ultima volta", "la ultima volta", "ultima volta", "quante volte", "cosa", "cancella", "annulla", "togli",
        "elimina", "disdici", "e arrivato", "e arrivata", "cerca", "leggi", "apri", "guarda", "hai trovato", "la mail", "mail",
        "aggiungi", "aggiungimi", "inserisci", "mettimi", "segnati", "scrivimi", "fissa", "fissami", "nota", "promemoria",
        "vado", "andro", "ogni",
        "fammi un promemoria", "fammi il promemoria", "fammi promemoria", "fai un promemoria", "fai promemoria", "fammi un appuntamento", "fai un appuntamento",
        "imposta", "impostami", "impostare",
        "impegno", "nuovo", "nuova", "evento", "un nuovo", "una nuova", "crea", "creami", "fissato", "fissata", "preso",
    };

    /// <summary>"spegni il forno" in un promemoria e' "spegnere il forno".</summary>
    static readonly Dictionary<string, string> Imperativi = new()
    {
        ["spegni"] = "spegnere", ["accendi"] = "accendere", ["chiama"] = "chiamare", ["richiama"] = "richiamare", ["telefona"] = "telefonare",
        ["prendi"] = "prendere", ["togli"] = "togliere", ["compra"] = "comprare", ["porta"] = "portare", ["ritira"] = "ritirare", ["paga"] = "pagare",
        ["controlla"] = "controllare", ["innaffia"] = "innaffiare", ["annaffia"] = "annaffiare", ["butta"] = "buttare", ["prepara"] = "preparare",
        ["manda"] = "mandare", ["misura"] = "misurare", ["ricarica"] = "ricaricare", ["lava"] = "lavare", ["chiudi"] = "chiudere", ["apri"] = "aprire",
        ["stendi"] = "stendere", ["svuota"] = "svuotare", ["prenota"] = "prenotare", ["disdici"] = "disdire",
    };

    /// <summary>"aggiungi appuntamento domani alle sette": chiede di creare, ma non dice cosa (si chiedera' "Che appuntamento e'?").</summary>
    static readonly Regex CreaSenzaCosa = new(@"\b(ricordami|ricordarmi|ricordati|ricordamelo|ricordamela|ricordameli|ricordatelo|dimmelo|dimmela|avvisami|avvertimi|ripetimelo|ridimmelo|aggiung\w*|inserisc\w*|segna|segnami|segnati|metti|mettimi|fissa|fissami|crea|nuovo appuntamento|nuovo impegno|appuntamento|impegno|promemoria)\b");

    /// <summary>Toglie le parole di comando lasciando il "cosa": "ricordami che devo andare dal dentista" -> "dal dentista".</summary>
    public static string Pulisci(string s)
    {
        s = " " + Regex.Replace(Testo.Normalizza(s), @"[:;]", " ") + " ";
        // "ehm", "mmm" e le parole ripetute ("domani domani", "il il dentista"): il riconoscimento le lascia, nel titolo no
        s = Regex.Replace(s, @" (?:ehm+|eh+m|uhm+|mmm+|ehh+|emm+|ah+m) ", " ");
        s = Regex.Replace(s, @"\b(\w+)(?: \1\b)+", "$1");
        // "ogni giorno", "tutti i martedi'": nel titolo non va (Ghiotto lo dice a parte)
        s = Regex.Replace(s, @"\b(?:ogni|tutti i) \d{1,2} (?:del|di ogni|di) mese\b|\bdi ogni mese\b", " ");
        s = Regex.Replace(s, @"\b(ogni|tutti i|tutte le) (giorno|giorni|mattina|mattine|sera|sere|settimana|mese|lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica|sabati|domeniche)\b", " ");
        s = Regex.Replace(s, @"\b(ogni|tutti i|tutte le|tutti gli)(?=\s*$|\s+(alle|all|al|a|di|per|verso)\b)", " ");   // "tutti i (lunedi)": il giorno l ha preso la data
        // "aggiungi al calendario ...", "segna in agenda ...": il calendario non e' il "cosa"
        s = Regex.Replace(s, @" (?:(?:al|nel|sul|sulla|in|nella|all)\s?)(?:mio )?(?:calendario|agenda|promemoria) ", " ");
        // "si', segnami il parrucchiere...", "ok ricordami di...": il si' davanti non fa parte del titolo
        s = Regex.Replace(s, @"^ (?:(?:si|ok|okay|certo|va bene|allora si|e poi|poi)\s)+(?=(?:segna|segnami|ricorda|ricordami|ricordamelo|aggiungi|metti|mettimi|fissa|fissami|scrivi|scrivimi|crea|devo|ho|avvisami|annota|annotami)\b)", " ");
        bool cambiato = true;
        while (cambiato)
        {
            cambiato = false;
            foreach (var r in Riempitivi)
            {
                var t = s.TrimStart();
                if (t.StartsWith(r + " ")) { s = " " + t[(r.Length + 1)..]; cambiato = true; }
            }
        }
        s = Regex.Replace(s, @"\s+", " ").Trim();
        // "ma non sono sicuro dell'ora", "credo", "mi pare": dubbi detti a voce, non fanno parte del titolo
        s = Regex.Replace(s, @"\s*\b(ma )?(non sono sicur[oa]|non ne sono sicur[oa]|non mi ricordo bene|credo|mi pare|mi sembra|penso|forse)\b( (dell|della|del)\W?(ora|orario|giorno|data))?(?=\s*$)", "");
        // parole rimaste appese alla fine: "ecografia per", "dentista alle"
        string prima;
        do { prima = s; s = Regex.Replace(s, @"\s+(per|all|alle|al|a|di|da|il|la|lo|le|e|che|verso|entro|tra|fra|ore|delle|della|dell|del)$", ""); } while (s != prima);
        s = Regex.Replace(s, @"^\s*(di|che)\s+", "");
        // "mia figlia viene" -> "viene mia figlia"
        s = Regex.Replace(s.Trim(), @"^((?:mia|mio|i miei|le mie|il mio|la mia|mi[ae]) \w+) (viene|vengono|arriva|arrivano|passa|passano|parte|partono)$", "$2 $1");
        // "la prossima settimana devo andare in banca": il giorno lo si chiede, non e' nel titolo
        s = Regex.Replace(s, @"\b(la |per la )?(prossima settimana|settimana prossima|questa settimana)\b", " ").Trim();
        s = Regex.Replace(s, @"^(devo|dovro|ho)\s+", "");
        s = Regex.Replace(s, @"\s+", " ");
        // "(ho appuntamento) con l'avvocato" -> "appuntamento con l'avvocato"; "a cena da Maria" -> "la cena da Maria"
        s = Regex.Replace(s, @"^col ", "con il "); s = Regex.Replace(s, @"^coi ", "con i "); s = Regex.Replace(s, @"^colla ", "con la ");
        if (Regex.IsMatch(s, @"^con \w")) s = "appuntamento " + s;
        // "(domenica) a pranzo vengono i miei figli" -> "vengono i miei figli a pranzo"
        s = Regex.Replace(s, @"^(?:a |il )?(pranzo|cena) (vengono|viene|arriva|arrivano|passa|passano) (.+)$", "$2 $3 a $1");
        s = Regex.Replace(s, @"^pranziamo\b", "il pranzo"); s = Regex.Replace(s, @"^ceniamo\b", "la cena");
        s = Regex.Replace(s, @"^a (pranzo|colazione)\b", "il $1");
        s = Regex.Replace(s, @"^a cena\b", "la cena");
        // "devo uscire, avvisami": il comando in fondo non e' il titolo
        s = Regex.Replace(s, @"\s+(avvisami|avvertimi|ricordamelo|ricordamela|dimmelo|per favore|grazie)$", "");
        // "svegliami" -> "la sveglia"
        if (Regex.IsMatch(s, @"^(svegliami|sveglia|svegliarmi)$")) s = "la sveglia";
        // "la pressione me la devo misurare" -> "misurare la pressione"; "il pane lo compro" -> "comprare il pane"
        if (Regex.Match(s, @"^((?:il|la|lo|l|i|gli|le) \w+(?: (?!me\b|mi\b)\w+)?) (?:me |mi )?(?:lo|la|li|le) (?:devo |dovro |vado a )?(\w+)$") is { Success: true } og)
        {
            var v = og.Groups[2].Value;
            var inf = Regex.IsMatch(v, @"(are|ere|ire)$") ? v : Frasi.Infinito(v);
            if (inf != null) s = inf + " " + og.Groups[1].Value;
        }
        // "a fare le analisi" -> "fare le analisi"
        s = Regex.Replace(s, @"^a (?=\w+(are|ere|ire)\b)", "");
        // "e il compleanno di Giulia" ("il 28 e' il compleanno..."), "c'e' la riunione": il verbo non fa parte del titolo
        s = Regex.Replace(s, @"^(e|c e|ce|ci sara|sara) (?=(il|lo|la|l|i|gli|le|un|una|uno)\b)", "");
        // "passa in farmacia" -> "passare in farmacia" (ma "passa Maria" resta: e' Maria che passa)
        s = Regex.Replace(s, @"^passa (?=(in|da|dal|dalla|dallo|dai|al|alla|allo|ai|a|a prendere|per)\b)", "passare ");
        // "spegni il forno" -> "spegnere il forno"; "telefona Carlo" -> "telefonare a carlo"
        if (Regex.Match(s, @"^(\w+)\b(.*)$") is { Success: true } im && Imperativi.TryGetValue(im.Groups[1].Value, out var infImp))
        {
            var resto = im.Groups[2].Value;
            if (infImp == "telefonare" && !Regex.IsMatch(resto, @"^ (a|al|alla|allo|ai|alle|all|in|il|la|lo|l)\b") && resto.Trim().Length > 0) resto = " a" + resto;
            s = infImp + resto;
        }
        // la normalizzazione scioglie l'apostrofo ("l'idraulico" -> "la idraulico", "all'ospedale" -> "alle ospedale"): nel titolo si rimette
        s = Regex.Replace(s, @"\b(la|lo) (?=[aeiou])", "l'");
        s = Regex.Replace(s, @"\b(alle|dalle|delle|nelle) (?=[aeiou]\w*[aeo]\b)(?!otto\b|undici\b|una\b)", m => m.Groups[1].Value[..^1] + "'");
        return s;
    }

    /// <summary>"ho"/"abbiamo" + participio passato (-ato, -uto, -ito e gli irregolari piu' comuni). Non i verbi con cui si parla
    /// di un appuntamento ("ho fissato", "ho prenotato", "ho spostato"...): quelli restano alle loro regole.</summary>
    static readonly Regex HoParticipio = new(@"^(?:(?:poco fa|prima|gia|finalmente|poi|e|allora|ma|io|noi) )*(?:ho|abbiamo) (?:gia |appena |finalmente |anche |pure |poi )*"
        + @"(?!(?:spostat|cancellat|annullat|rimandat|anticipat|posticipat|fissat|segnat|prenotat|dimenticat|saltat|disdett)\w*\b)"
        + @"(?:[a-z]{2,}(?:ato|uto|ito)|visto|rivisto|fatto|rifatto|preso|ripreso|messo|rimesso|detto|scritto|letto|chiuso|aperto|perso|speso|rotto|vinto|chiesto|risposto|corso|acceso|spento|tolto|scelto|raccolto|reso|deciso|offerto|cotto|steso|dipinto|promesso|concluso|discusso|diviso|pianto|sistemato)\b");

    /// <summary>Una cosa gia' fatta detta col giorno ("oggi ho telefonato a Maria", "due settimane fa ho visto il dottore",
    /// "ieri abbiamo comprato il divano"): il giorno non e' nel futuro, non c'e' un'ora, e il resto e' "ho" + participio.</summary>
    static Comando? CosaFatta(string orig, DateTime ora)
    {
        if (orig.TrimEnd().EndsWith('?')) return null;
        var d = DataOra.Trova(orig, ora, passato: true);
        if (d is not { HaData: true, HaOra: false, Inesistente: null } || d.Quando.Date > ora.Date) return null;
        var resto = Regex.Replace(Regex.Replace(Testo.Normalizza(d.Resto ?? ""), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
        if (!HoParticipio.IsMatch(resto) || Regex.IsMatch(resto, @"\b(domani|dopodomani|prossim\w*|devo|dovro)\b")) return null;
        var testo = PulisciNota(d.Resto ?? "");
        return testo.Length < 3 ? null : new(Tipo.NotaPassato, orig, d, Argomento: testo);
    }

    /// <summary>Come Pulisci, ma il participio resta: "ho preso la pastiglia" -> "preso la pastiglia" (non "la pastiglia").</summary>
    static string PulisciNota(string s)
    {
        var r = Pulisci(s);
        var m = Regex.Match(Testo.Normalizza(s), @"(?:\b(?:ho|abbiamo) |^)(?:gia |appena )?(preso|presa|fissato|fissata)\b");
        return m.Success && !Regex.IsMatch(r, @"^(gia |appena )?" + m.Groups[1].Value + @"\b") ? m.Groups[1].Value + " " + r : r;
    }

    static string Argomento(string s) => Pulisci(Regex.Replace(s, @"\b(sono stato|sono andato|ho fatto|ho)\b", " $1 "));
}
