using System.Text.RegularExpressions;

namespace Ghiotto.Core;

/// <summary>
/// Errori tipici del riconoscimento vocale corretti prima di interpretare la frase.
/// Il file D:\Ghiotto\dati\correzioni.txt puo' aggiungerne altri: una riga "sbagliato => giusto".
/// </summary>
public static class Correzioni
{
    static readonly List<(Regex, string)> Regole = new();

    static Correzioni()
    {
        foreach (var (a, b) in new[]
        {
            (@"\ba luna\b", "all'una"), (@"\balluna\b", "all'una"), (@"\balle una\b", "all'una"),
            // "all'una e mezza" sentito "alle luna e mezza", "allun e mezzo"
            (@"\b(?:alle luna|alla luna|allun|all un)(?= e (?:mezz[ao]|un quarto|tre quarti|\d)|\W*$| di | del | per )", "all'una"),
            (@"\b(?:all'una|all una) e mezzo\b", "all'una e mezza"),
            (@"\b(della|questa|la|prossima|in|alla|nella) settima\b(?! (?:volta|ora|classe|elementare|sinfonia))", "$1 settimana"),
            (@"\b(e|ei|hey|ehi) (giotto|ghiotti|gotto|biotto|chiotto|ghiott)\b", "ehi ghiotto"),
            (@"\bmezza ora\b", "mezz'ora"), (@"\bmezzo ora\b", "mezz'ora"),
            (@"\bdopo domani\b", "dopodomani"), (@"(?i)\bdopo domanda\b", "dopodomani"), (@"(?i)\bdomanda le (?=\d)", "domani alle "),
            (@"(?i)\b(oggi|domani|dopodomani|stasera|stamattina) le (?=\d)", "$1 alle "),
            (@"(?i)^((?:ehi ghiotto|ghiotto),? )?egna(?:ti| di| mi)?\b", "$1segnati"), (@"\bmezzo giorno\b", "mezzogiorno"),
            (@"\bcardio logo\b", "cardiologo"),
            // abbreviazioni scritte: "dott. Rossi", "dott.ssa Bianchi", "h 10", "ore 10"
            (@"(?i)\bdott\.?ssa\b", "dottoressa"), (@"(?i)\bdott\b\.?", "dottor"), (@"(?i)\bprof\b\.?", "professor"), (@"(?i)\bsig\.?ra\b", "signora"),
            (@"(?i)\bh\.? ?(\d{1,2})(?=\b)", "alle $1"),
            (@"\bwhats ?up+\b", "whatsapp"), (@"\bwatsapp\b", "whatsapp"), (@"\bwhat's app\b", "whatsapp"),
            (@"\bpro memoria\b", "promemoria"), (@"\bre ferto\b", "referto"),
            // nomi di ditte che il riconoscimento spezza o storpia (per cercare nella posta)
            (@"\b(pay ?pal|pei ?pal|pai ?pal|pay ?pall|pei ?pol|paypol|people|pipol|pipl|pi pol|pay ?paul|pei ?paul|pepal|pa e pa|paypa|pay pa|peypal|paypall|pay pol|pei pel)\b", "paypal"),
            (@"\b(e-?bay|e bay|ebei|e bei|ebai|i bay)\b", "ebay"),
            (@"\b(coreografia|eco grafia|ecco grafia|ecografie a)\b", "ecografia"), (@"^(?:(ehi ghiotto|ghiotto) )?fisse\b", "$1 fissa"),
            (@"\b(?:paipal|paipa|paipà|paipan|paypan|paipol|pipa ?pal|peipal|paypa)\b", "paypal"), (@"\bpaipaldi\b", "paypal di"),
            (@"\bnella (?:me il|mia il|mie il|medi|mei|mia|mie|me)\b", "nella mail"),
            (@"^da (due|tre|quattro|cinque|sei|un'|una|mezz'ora|\d+) (or[ae]|minuti)\b", "tra $1 $2"),
            (@"\b(venti|trenta|trentuno|dieci|undici|dodici|tredici|quattordici|quindici|sedici|diciassette|diciotto|diciannove|ventuno|ventidue|ventitre|ventiquattro|venticinque|ventisei|ventisette|ventotto|ventinove)(gennaio|febbraio|marzo|aprile|maggio|giugno|luglio|agosto|settembre|ottobre|novembre|dicembre)\b", "$1 $2"),
            // "sposta il dentista..." con la s mangiata: "posto il dentista venerdi'"
            (@"^((?:ehi ghiotto|ghiotto),? )?posto (il|la|lo|l'|gli|le|i)\b", "$1sposta $2"),
            (@"\b(?:per i|pei|pay|pai|pe|per) pallo\b|\bgr[ae]y ?(?:paul|pal|pol)\b", "paypal"),
            (@"\b(mail|email|mille|e-mail) di (?:b|bi|be|bee)\W*$", "mail di ebay"),
            // "tra due ore chiama Luigi" senza il "tra"
            (@"^((?:ehi ghiotto|ghiotto),? )?(due|tre|quattro|cinque|un'|una) or[ae] (chiama|ricordami|devo|vado|telefona)\b", "$1tra $2 ore $3"),
            (@"\b(?:dimmi )?(?:che |chi )?(?:ho |o )?(?:resona|risona|lisona|rezona|rizona|resono)\b|\bche (?:ho|o) (?:rezo|reso|rizo)\b", "che ore sono"),
            (@"\bascondi(ti)?\b", "nasconditi"),
            // "l'ho presa la pastiglia", "la pastiglia l'ho presa": "ho preso la pastiglia"
            (@"^((?:ehi ghiotto|ghiotto),? )?(?:gi[aà] )?(?:l['’ ]?|la |lo )ho (?:gi[aà] )?(\w{3,}?)[aeio]\b ?(?=(?:la|il|lo|le|i|gli|l['’]|un|una|gi[aà]|oggi|stamattina|ieri|stasera)\b)", "$1ho $2o "),
            (@"^((?:ehi ghiotto|ghiotto),? )?((?:la|il|lo|le|i|gli) [^,]+?),? (?:l['’ ]?|la |lo )ho (?:gi[aà] )?(\w{3,}?)[aeio]\b(.*)$", "$1ho $3o $2$4"),
            // "un'oretta prima", "una mezzoretta": diminutivi
            (@"\bmezz['’ ]?oretta\b", "mezz'ora"), (@"\bun['’ ]?oretta\b", "un'ora"), (@"\boretta\b", "ora"), (@"\borette\b", "ore"),
            // "metti la farmacia un'ora dopo" = "posticipa la farmacia di un'ora"; "... mezz'ora prima" = "anticipa ... di mezz'ora"
            (@"^((?:ehi ghiotto|ghiotto),? )?(?:metti|mettimi|sposta|spostami|porta|fai)\s+(.+?)\s+((?:un['’ ]?ora|una ora|mezz['’ ]?ora|mezzora|un quarto d['’ ]?ora|\d+ minuti|\w+ minuti|\w+ ore)(?: e mezza)?)\s+(?:dopo|più tardi|piu tardi|più avanti|in avanti)\W*$", "$1posticipa $2 di $3"),
            (@"^((?:ehi ghiotto|ghiotto),? )?(?:metti|mettimi|sposta|spostami|porta|fai)\s+(.+?)\s+((?:un['’ ]?ora|una ora|mezz['’ ]?ora|mezzora|un quarto d['’ ]?ora|\d+ minuti|\w+ minuti|\w+ ore)(?: e mezza)?)\s+(?:prima|in anticipo|indietro)\W*$", "$1anticipa $2 di $3"),
            // parole spezzate dal riconoscimento: "ricorda mi", "segna mi", "giove di", "alle die ci"
            (@"\b(ricorda|segna|metti|sposta|cancella|aggiungi|avvisa|dim|fam|leggi|cerca|trova)\s(mi|melo|mela|meli)\b", "$1$2"),
            (@"\b(lune|marte|giove|vener)\sd[iì]\b", "$1dì"), (@"\bmercole\s?d[iì]\b", "mercoledì"), (@"\bmerco ledi\b", "mercoledì"),
            (@"\bdie ci\b", "dieci"), (@"\bun dici\b", "undici"), (@"\bdo dici\b", "dodici"), (@"\btre dici\b", "tredici"),
            (@"\bquin dici\b", "quindici"), (@"\bdici otto\b", "diciotto"), (@"\bdicia sette\b", "diciassette"),
            (@"\bden tista\b", "dentista"), (@"\bfar macia\b", "farmacia"), (@"\bappunta mento\b", "appuntamento"),
            (@"\balle sedi\b", "alle sei"), (@"\balle si (di|del|e)\b", "alle sei $1"), (@"\ba cina (da|con|dal|dalla|dai)\b", "a cena $1"), (@"\bcontempono\b", "contengono"), (@"\b(sei|sette|otto|nove|dieci|undici) di sar[aà]\b", "$1 di sera"),
            // visti nelle registrazioni vere
            (@"\bchi or[ae] (sono|e)\b", "che ore $1"), (@"\bdi miglior[ea] ?son[ao]\b|\bdimmi che risona\b|\bdimmi chi ho resona\b", "dimmi che ore sono"),
            (@"\bimpegni[oò]\b|\bimpegn[oò] ho\b", "impegni ho"), (@"(?<!\b(?:un|uno|nuovo|l|quell|quello)\s)\bimpegno (domani|oggi|dopodomani)\b", "impegni $1"),
            (@"\btra (due|tre|quattro|cinque|sei|un'|una) richiama\b", "tra $1 ore chiama"),
            (@"\b(?:cerkej|czekaj|cerchei|cerkei|cercai)\b", "cerca"), (@"\bcerca mi l'?\s*", "cerca mail "), (@"\bcerca in me l'?\s*", "cerca mail "),
            (@"\b(?:occhi|anch'?\s?io|che io|che ho|chi ho|chi o|che o|o) le sono\b|\bdimmi che ho resona\b", "che ore sono"),
            // "cancellali" con l'inizio mangiato: "cellali", "celale", "ancellali"
            (@"\b(?:cellal|celal|ancellal|cancelal|cancellal)(li|i|e|o|a)\b", "cancellal$1"), (@"\bcancellalli\b", "cancellali"), (@"\b(?:domai|dmani|doman|domni|odmani|dimani)\b", "domani"),
            // "mail" capito "mille"/"mil"/"meil": dopo un verbo o un articolo e non seguito da un numero o da "euro" e' la posta
            (@"\b(cerca|cercami|cercare|mostrami|mostra|fammi vedere|trova|trovami|leggi|leggimi|apri|dammi|le|nella|nelle|delle|ultime|nuove|tutte le|altre|ultima|nuova|una|la|alle|sulle|sulla)( le| la)? (?:mille|mil|meil|meyl|mayl|mel|mei|mails?)\b(?! (?:euro|lire|volte|persone|anni|metri|chilometri|grazie|di questi))", "$1$2 mail"),
            (@"^(?:(ehi ghiotto|ghiotto),? )?(?:mille|meil|mayl)( .*)?$", "$1 mail$2"),
            // "mostrami le mail" detto in fretta (visti nelle prove): "mostra mille", "basta mille e-mail", "mas a mi"
            (@"^(?:(ehi ghiotto|ghiotto),? )?(?:mostra|basta|massa|mastra|mostram|mostrav[io]|mas a|maestra|mostro) (?:mille|mi le|mil le)\b", "$1 mostrami le"),
            (@"\b(?:le |gli )?(?:medie|media|medi|mille|mil|mie|mia il|mia di|mia) (?=(?:di |da |del |della )?(?:paypal|ebay|amazon|e-?bay|bye|bay|poste|inps|banca|enel)\b)", "le mail "),
            (@"\b(?:le |gli )?(?:mail|email|e-mail|medie|media) (?:di |da )?(?:bye|bay|by|bai|bei|e bye)\b", "le mail di ebay"),
            (@"\blemme\b", "le mail"), (@"\baggiunge\b", "aggiungi"), (@"\bparla (?:blu|piu'|pu) ", "parla più "),
            (@"\b(?:sparishi|spanishi|sparisci?i|spa rishi|sparish|spider shit)\b", "sparisci"),
            (@"\bamazzon\b", "amazon"), (@"\bposte italiane\b", "poste italiane"), (@"\bin ps\b", "inps"),
            (@"\bsottotitoli.*$", ""), (@"\bgrazie per la visione\b", ""), // allucinazioni note di Whisper sul silenzio
        })
            Regole.Add((new Regex(a, RegexOptions.IgnoreCase | RegexOptions.Compiled), b));
    }

    public static void CaricaFile(string file)
    {
        if (!File.Exists(file)) return;
        foreach (var r in File.ReadAllLines(file))
        {
            var p = r.Split("=>", 2);
            if (p.Length == 2 && p[0].Trim().Length > 0 && !r.TrimStart().StartsWith('#'))
                Regole.Add((new Regex(@"\b" + Regex.Escape(p[0].Trim()) + @"\b", RegexOptions.IgnoreCase), p[1].Trim()));
        }
    }

    public static string Applica(string s)
    {
        foreach (var (re, sost) in Regole) s = re.Replace(s, sost);
        // "ho da prendere un volo", "avevo da fare la spesa": vuol dire "devo"
        s = Regex.Replace(s, @"(?i)\b(ho|c\W?ho|avevo|avro) da (?=\w+(are|ere|ire)\b)", m => m.Groups[1].Value.ToLower() switch { "avevo" => "dovevo ", "avro" => "dovro ", _ => "devo " });
        s = Somiglia(s);
        s = Mesi(s);
        s = Refusi(s);
        s = Semplifica(s);
        // esitazioni a voce: "eeh", "ehm", "coso", "come si dice", "aspetta che ci penso", "il... il meccanico"
        s = Regex.Replace(s, @"(?i)(^|[\s,.;]+)(e{2,}h*|e+h+m+|e+m+|m{2,}|u+h*m+|ah+m+|coso|come si dice|come si chiama|aspetta che ci penso|fammi pensare|aspetta che mi ricordo|vediamo un po)(?=[\s,.;!?]|$)", "$1");
        s = Regex.Replace(s, @"(?i)^\s*[,.;]*\s*(allora|dunque|cio[eè] volevo dire|volevo dire|cio[eè])\s*[,.;]+\s*", "");
        s = Regex.Replace(s, @"(?i)(^\s*|[,.;!]\s*)cio[eè] volevo dire\s+", "$1");
        s = Regex.Replace(s, @"(?i)\b(il|la|lo|i|le|gli|al|alla|dal|dalla)\s*[.,]+\s*\1\b", "$1");
        // "domani alle dieci o alle undici, non ricordo": tiene la prima ora
        s = Regex.Replace(s, @"(?i)\s+o (alle|verso le) \w+(\s*[,.]?\s*(non (mi )?ricordo|non so|non sono sicur[oa]))?\b", "");
        s = Regex.Replace(s, @"\s*([,.;])\s*([,.;]\s*)+", "$1 ");
        s = AutoCorrezione(s);
        // "giovedi' il cardiologo alle nove, ma non sono sicuro dell'ora": il dubbio detto a voce non e' parte del comando
        s = Regex.Replace(s, @"(?i)\s*[,.;]?\s*\b(ma )?(non sono sicur[oa]|non ne sono sicur[oa]|non mi ricordo bene|mi pare|mi sembra)\b( (dell|della|del)\W?(ora|orario|giorno|data))?\s*[.!]?\s*$", "");
        return Regex.Replace(s, @"\s{2,}", " ").Trim();
    }

    const string OraDetta = @"(?:alle|all|verso le) (?:\d{1,2}(?:[:.]\d{2})?|una|due|tre|quattro|cinque|sei|sette|otto|nove|dieci|undici|dodici|tredici|quattordici|quindici|sedici|diciassette|diciotto|diciannove|venti|ventuno|ventidue|ventitre|mezzogiorno|mezzanotte)(?: e (?:mezza|un quarto|tre quarti|mezzo|\w+)| meno (?:un quarto|\w+))?";
    const string GiornoDetto = @"(?:oggi|domani|dopodomani|luned[iì]|marted[iì]|mercoled[iì]|gioved[iì]|venerd[iì]|sabato|domenica)";
    const string CambioIdea = @"\s*[,.;]?\s*\b(?:anzi|no aspetta|aspetta no|aspetta|no no|no|cio[eè]|scusa|volevo dire|ho sbagliato|mi sono sbagliato|mi sono sbagliata)(?:\s*[,.;]?\s*(?:no|anzi|scusa|aspetta))*\s*[,.;]?\s*";
    /// <summary>"alle 10 ho il dentista anzi alle 11" -> "alle 11 ho il dentista"; "lunedi' no aspetta martedi'" -> "martedi'".</summary>
    public static string AutoCorrezione(string s)
    {
        foreach (var p in new[] { OraDetta, GiornoDetto })
        {
            var m = Regex.Match(s, $@"(?i)" + $@"^(?<pre>.*?)\b(?<a>{p})\b(?<mid>.*?){CambioIdea}\b(?<b>{p})\b(?<post>.*)$");
            if (m.Success && !string.Equals(m.Groups["a"].Value, m.Groups["b"].Value, StringComparison.OrdinalIgnoreCase))
                s = Regex.Replace($"{m.Groups["pre"].Value}{m.Groups["b"].Value}{m.Groups["mid"].Value}{m.Groups["post"].Value}", @"\s+", " ").Trim();
        }
        return s;
    }

    // ---------------------------------------------------------------- modi cortesi e infiniti
    static readonly Dictionary<string, string> Imperativo = new()
    {
        ["aggiungere"] = "aggiungi", ["segnare"] = "segna", ["mettere"] = "metti", ["fissare"] = "fissa", ["inserire"] = "inserisci",
        ["creare"] = "crea", ["ricordare"] = "ricorda", ["cancellare"] = "cancella", ["spostare"] = "sposta", ["cercare"] = "cerca",
        ["mostrare"] = "mostra", ["leggere"] = "leggi", ["aprire"] = "apri", ["eliminare"] = "elimina", ["togliere"] = "togli",
        ["annullare"] = "annulla", ["rimandare"] = "rimanda", ["trovare"] = "trova", ["annotare"] = "annota", ["prenotare"] = "segna",
        ["dire"] = "dimmi", ["sapere"] = "dimmi", ["vedere"] = "fammi vedere", ["controllare"] = "controlla",
    };
    static readonly Regex Cortese = new(
        @"(?i)\b(?:(mi)\s+)?(?:vorrei che|vorrei|voglio|volevo|puoi|potresti|riesci a|riusciresti a|dovresti|ti chiedo di|mi fai il favore di|fammi il favore di|ti dispiacerebbe|ti dispiace|avrei bisogno di|ho bisogno di|saresti cos[iì] gentile da|sei cos[iì] gentile da|faresti|sapresti|mi sapresti)"
        + @"(?:\s+(?:per favore|per piacere|per cortesia|gentilmente|cortesemente))?\s+(?:(mi)\s+)?"
        + @"(aggiunger|segnar|metter|fissar|inserir|crear|ricordar|cancellar|spostar|cercar|mostrar|legger|aprir|eliminar|toglier|annullar|rimandar|trovar|annotar|prenotar|dir|saper|veder|controllar)"
        + @"(e|mi|lo|la|li|le|melo|mela|meli|mele)\b");

    /// <summary>"vorrei aggiungere un appuntamento" -> "aggiungi un appuntamento"; "mi puoi ricordare il dentista" -> "ricordami il dentista";
    /// "segna un appuntamento per favore" -> "segna un appuntamento". Vale per tutti i comandi, non frase per frase.</summary>
    public static string Semplifica(string s)
    {
        s = Cortese.Replace(s, m =>
        {
            // "volevo dire paypal", "voglio dire il dentista" = "intendevo": non e' "dimmi"
            if (m.Groups[3].Value.Equals("dir", StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(m.Value, @"(?i)\b(volevo|voglio|vorrei) dire\b")) return m.Value;
            var v = Imperativo[m.Groups[3].Value.ToLowerInvariant() + "e"];
            bool mi = m.Groups[1].Success || m.Groups[2].Success;
            var pron = m.Groups[4].Value.ToLowerInvariant();
            if (pron == "e") pron = "";
            // "cercarmi", "segnarmi", "dirmi": il "mi" attaccato
            if (pron == "mi") { mi = true; pron = ""; }
            if (v.Contains(' ') || v == "dimmi") return v + (pron.Length > 0 && v != "dimmi" ? pron : "");
            if (pron.Length > 0) return v + pron;
            return mi ? v + "mi" : v;
        });
        // "potresti per favore segnami...", "puoi dimmi..." (il riconoscimento ha gia' l'imperativo): il "potresti" non serve
        s = Regex.Replace(s, @"(?i)\b(?:mi\s+)?(?:puoi|potresti|riesci a|riusciresti a|ti dispiacerebbe|ti dispiace|saresti cos[iì] gentile da|faresti|sapresti|mi sapresti)(?:\s+(?:per favore|per piacere|per cortesia|gentilmente|cortesemente))?\s+(?=(?:segna|metti|aggiungi|cerca|ricorda|dimmi|fammi|mostra|leggi|apri|sposta|cancella|togli|elimina|fissa|scrivi|annota|controlla|trova|inserisci)\w*\b)", "");
        // "volevo chiederti se mi e' arrivata...", "vorrei sapere se ho impegni", "mi sono dimenticato, a che ora era...": la premessa non conta
        s = Regex.Replace(s, @"(?i)^((?:ehi\s+)?ghiotto\W*)?(?:(?:scusa|senti|allora|ascolta|guarda)\W+)*(?:volevo chiederti|ti volevo chiedere|vorrei chiederti|ti vorrei chiedere|volevo sapere|vorrei sapere|mi chiedevo)(?:\s+(?:se|di))?\s+", "$1");
        // "hai visto se mi ha scritto mia figlia?", "sai se e' arrivata la bolletta?", "guarda se c'e' posta"
        s = Regex.Replace(s, @"(?i)^((?:ehi\s+)?ghiotto\W*)?(?:hai visto|sai|guarda|controlla|vedi|puoi vedere|puoi guardare|puoi controllare|mi dici)\s+se\s+(?=(?:mi |ci |c\W|e |è |sono |ho |hanno |ha |qualcuno |arrivat|scritto))", "$1");
        s = Regex.Replace(s, @"(?i)^((?:ehi\s+)?ghiotto\W*)?(?:(?:scusa|senti|allora)\W+)*(?:mi sono dimenticat[oa]|me ne sono dimenticat[oa]|mi sono scordat[oa]|ho dimenticato|non mi ricordo|non me lo ricordo)(?:\s+pi[uù])?(?:\W+|\s+)(?=(?:quando|a che ora|che giorno|dove|cosa|che cosa|chi|come|se)\b)", "$1");
        // "domani alle 10 ho il dentista, segnatelo", "..., me lo segni?": il comando in fondo
        s = Regex.Replace(s, @"(?i)^(.*\w)[,\s]+(?:segnatelo|segnatela|segnalo|segnala|segnamelo|segnamela|me lo segni|me la segni|me lo puoi segnare|me la puoi segnare|me lo scrivi|scrivilo|scrivila|annotalo|annotala|mettilo|mettila|mettimelo|ricordamelo|ricordamela|ricordatelo|ricordatela)\W*$", "$1");
        // "... per favore" in fondo (ma "grazie" da solo resta: chiude la conversazione)
        s = Regex.Replace(s, @"(?i)^(.*\S)[,\s]+(per favore|per piacere|cortesemente|se puoi|se riesci)\W*$", "$1");
        s = Regex.Replace(s, @"(?i)^((?:ehi\s+)?ghiotto\W*)?(per favore|per piacere|cortesemente)[,\s]+", "$1");
        return s;
    }

    // ---------------------------------------------------------------- frasi che "suonano" come un comando
    /// <summary>Le frasi-comando di Ghiotto. Un pezzo di frase che, tolti gli spazi, differisce di poche lettere
    /// ("mostramile umildi" = "mostramilemaildi") diventa la frase giusta. Vale per tutte le storpiature,
    /// non solo per quelle gia' viste: non serve aggiungerle una per una.</summary>
    static readonly string[] Comandi =
    {
        "mostrami le mail di", "mostrami le mail", "mostrami la mail di", "mostrami la mail", "fammi vedere le mail di", "fammi vedere le mail", "cerca le mail di",
        "cerca nella mail", "cerca nella posta", "leggimi le mail", "le ultime mail", "aprimi la mail", "apri la mail",
        "mostrami gli appuntamenti di", "dimmi gli appuntamenti di", "mostrami gli appuntamenti", "dimmi gli appuntamenti",
        "che impegni ho", "cosa ho da fare", "che appuntamenti ho", "mostrami il calendario", "apri il calendario",
        "cancellali tutti", "cancella l'appuntamento", "sposta l'appuntamento",
        // il plurale va tenuto: "cancella gli appuntamenti" diventava "cancella l'appuntamento"
        "cancella gli appuntamenti", "cancella gli impegni", "ricordami di", "segnami",
        "che ore sono", "che giorno è oggi", "vai a dormire", "nasconditi", "fatti vedere",
    };
    static readonly (string frase, string lettere)[] ComandiLettere =
        Comandi.Select(c => (c, Lettere(c))).ToArray();
    static readonly HashSet<string> Esatti = Comandi.Select(Testo.Normalizza).ToHashSet();
    static string Lettere(string t) => Regex.Replace(Testo.SenzaAccenti(t.ToLowerInvariant()), @"[^a-z]", "");

    static string Somiglia(string s)
    {
        var parole = Regex.Matches(s, @"[\p{L}']+").Cast<Match>().ToList();
        if (parole.Count == 0) return s;
        // dal pezzo piu' lungo: si sostituisce al massimo una volta per frase (il comando e' uno)
        for (int lung = Math.Min(6, parole.Count); lung >= 1; lung--)
            for (int i = 0; i + lung <= parole.Count; i++)
            {
                var da = parole[i].Index; var fine = parole[i + lung - 1].Index + parole[i + lung - 1].Length;
                var pezzo = s[da..fine];
                var l = Lettere(pezzo);
                if (l.Length < 9) continue;                     // pezzi corti: troppo facile sbagliare
                if (Esatti.Contains(Testo.Normalizza(pezzo))) continue;   // e' gia' un comando giusto
                foreach (var (frase, lettere) in ComandiLettere)
                {
                    if (Math.Abs(lettere.Length - l.Length) > 3 || Testo.Normalizza(pezzo) == frase) continue;
                    // il comando c'e' gia', parola per parola, e dopo viene un'altra parola ("cancella l'appuntamento del 24"):
                    // non e' una storpiatura, e "correggerla" si mangerebbe quella parola (senza "del" il 24 non e' piu' un giorno)
                    if (Testo.Normalizza(pezzo).StartsWith(Testo.Normalizza(frase) + " ")) continue;
                    var d = Distanza(l, lettere);
                    // al massimo una lettera su 7 diversa, e la prima lettera uguale (il suono iniziale non si perde)
                    if (d <= Math.Max(1, lettere.Length / 7) && l[0] == lettere[0])
                        return s[..da] + frase + s[fine..];
                }
            }
        return s;
    }

    // ---------------------------------------------------------------- errori di battitura
    /// <summary>Parole di comando: una parola scritta quasi uguale ("calensario", "domnai", "ricordmi") viene corretta.</summary>
    static readonly string[] Vocabolario =
    {
        "calendario", "agenda", "promemoria", "aggiungi", "aggiungimi", "ricordami", "ricordati", "ricordamelo",
        "appuntamento", "appuntamenti", "impegni", "impegno", "cancella", "cancellami", "cancellalo", "elimina", "sposta",
        "spostalo", "spostala", "rimanda", "domani", "dopodomani", "lunedi", "martedi", "mercoledi", "giovedi", "venerdi",
        "sabato", "domenica", "settimana", "settimane", "prossima", "prossimo", "mezzogiorno", "mezzanotte", "ghiotto",
        "nasconditi", "sparisci", "ricompari", "riappari", "cancellali", "cancellale", "cancellalo", "cancellala",
        "eliminali", "eliminale", "eliminalo", "eliminala", "toglili", "toglile", "annullali", "annullale", "whatsapp", "gennaio", "febbraio", "aprile", "maggio", "giugno", "luglio", "agosto",
        "settembre", "ottobre", "novembre", "dicembre", "pomeriggio", "stamattina", "stasera", "segnami", "scrivimi",
    };

    /// <summary>Parole italiane giuste che somigliano a una parola di comando: non si correggono mai.</summary>
    static readonly HashSet<string> Giuste = new()
    {
        "spostato", "spostata", "spostati", "spostate", "spostare", "spostarlo", "spostarla", "segnati", "segnato", "segnata",
        "segnare", "segnala", "impegnato", "impegnata", "impegnati", "impegnate", "impegna", "nasconderti", "nascondermi",
        "nascondi", "cancello", "cancelli", "cancellato", "cancellata", "cancellare", "cancellarlo", "eliminato", "eliminata",
        "eliminare", "aprire", "domande", "domanda", "giovani", "giovane", "rimando", "rimandato", "rimandata", "rimandare",
        "ricordare", "ricordarmi", "ricordarlo", "ricordato", "ricordata", "ricordarti", "aggiunto", "aggiunta", "aggiungere",
        "prossime", "prossimi", "settimanale", "stamattine", "maggiore", "maggiori", "ottobrata", "agende", "calendarietto",
        "aprila", "aprilo", "aprile", "aprili", "aprimela", "aprimelo", "aprimi", "apritela", "leggila", "leggimela",
        "sposato", "sposata", "sposati", "sposta", "giorni", "giorno", "domanie", "sabati", "domeniche", "lunghi", "luglie",
    };

    // ---------------------------------------------------------------- i mesi scritti male
    static readonly string[] NomiDeiMesi = { "gennaio", "febbraio", "marzo", "aprile", "maggio", "giugno", "luglio", "agosto", "settembre", "ottobre", "novembre", "dicembre" };

    /// <summary>Nomi di persona che somigliano a un mese: non sono mai un mese scritto male, nemmeno dopo un numero.</summary>
    static readonly HashSet<string> Persone = new()
    { "mario", "maria", "marco", "marzio", "marzia", "marta", "gennaro", "gennara", "augusto", "augusta", "agostino", "agostina", "maggie" };

    /// <summary>Cognomi, posti e parole vere che somigliano a un mese: dopo "a", "di", "da" restano come sono ("mail di Maggi");
    /// subito dopo il numero del giorno ("20 maggi") sono il mese.</summary>
    static readonly HashSet<string> SomiglianoAUnMese = new()
    { "maggi", "marzi", "gennari", "agosti", "agosta", "aprili", "lugli", "mazzo", "manzo", "giungo", "grugno", "aosta", "ottone", "marso", "magio" };

    const string NumeroDelGiorno = @"\d{1,2}|primo|uno|due|tre|quattro|cinque|sei|sette|otto|nove|dieci|undici|dodici|tredici|quattordici|quindici|sedici|diciassette|diciotto|diciannove"
        + "|venti|ventuno|ventidue|ventitre|ventiquattro|venticinque|ventisei|ventisette|ventotto|ventinove|trenta|trentuno";
    static readonly Regex DopoIlGiorno = new(@"(?:^|[^\p{L}\d])(?:" + NumeroDelGiorno + @")(?:\s+di|\s+del\s+mese\s+di)?\s+$", RegexOptions.IgnoreCase);
    static readonly Regex PrimaDellAnno = new(@"^\s+(?:del\s+)?(?:19|20)\d\d\b");
    static readonly Regex DopoLaPreposizione = new(@"(?:^|[^\p{L}\d])(?:a|ad|di|in|per|entro|verso|nel|dal|al|da|fino\s+a|fino\s+ad|mese\s+di|fine|inizio|inizi\s+di|primi\s+di|met[aà]|met[aà]\s+di|tutto|prossimo|scorso)\s+$", RegexOptions.IgnoreCase);

    /// <summary>Il mese a cui la parola somiglia ("agotsto", "agost", "mrazo", "setembre"); null se non somiglia a nessuno o
    /// somiglia allo stesso modo a due. Una lettera sbagliata, in piu', in meno o scambiata; due nei mesi lunghi.</summary>
    static string? MeseVicino(string l)
    {
        string? migliore = null; int dMin = int.MaxValue; bool pari = false;
        foreach (var mese in NomiDeiMesi)
        {
            if (Math.Abs(mese.Length - l.Length) > 2) continue;
            var d = Distanza(l, mese);
            if (d < dMin) { dMin = d; migliore = mese; pari = false; } else if (d == dMin) pari = true;
        }
        return migliore != null && !pari && dMin <= (migliore.Length >= 7 ? 2 : 1) ? migliore : null;
    }

    /// <summary>
    /// I mesi scritti male tornano giusti, per tutti e dodici: "25 agost", "il 5 di mrazo", "agotsto 2027", "ad agsto", "lulio".
    /// (Senza, il mese non veniva capito e il giorno finiva nel mese corrente: "dentista 25 agost" segnava dicembre.)
    /// Vale dove un mese ci sta: subito dopo il numero del giorno o subito prima dell'anno (li' e' un mese per forza, a meno
    /// che sia una parola usata o un nome: "alle 5 aprire", "il 25 Mario"); dopo "a", "di", "in", "per"... o da sola, ma solo se
    /// non e' una parola italiana, un cognome noto o un nome scritto con la maiuscola ("mail di Maggi", "a Marzi").
    /// </summary>
    internal static string Mesi(string s) => s.Length < 4 ? s : Regex.Replace(s, @"\p{L}+", m =>
    {
        var w = m.Value;
        if (w.Length < 4 || w.Length > 11) return w;
        var l = Testo.SenzaAccenti(w.ToLowerInvariant());
        if (Array.IndexOf(NomiDeiMesi, l) >= 0 || Persone.Contains(l) || Giuste.Contains(l)) return w;
        if (MeseVicino(l) is not string mese) return w;
        var prima = s[..m.Index]; var dopo = s[(m.Index + m.Length)..];
        // ("april" tra le parole usate c'e' solo come nome inglese)
        bool usata = l != "april" && Parole.Comune(l);
        if (DopoIlGiorno.IsMatch(prima) || PrimaDellAnno.IsMatch(dopo)) return usata ? w : mese;
        if (l.Length < 5 || usata || SomiglianoAUnMese.Contains(l)) return w;
        bool sola = Regex.IsMatch(prima, @"^\W*(?:(?:ehi\s+)?ghiotto\W+)?$", RegexOptions.IgnoreCase) && Regex.IsMatch(dopo, @"^\W*$");
        if (!sola && !DopoLaPreposizione.IsMatch(prima)) return w;
        // un nome proprio a meta' frase ("a Marzi") non si tocca
        if (char.IsUpper(w[0]) && prima.Trim().Length > 0 && !Regex.IsMatch(prima, @"[.!?]\s*$")) return w;
        return mese;
    });

    static string Refusi(string s) => Regex.Replace(s, @"\p{L}+", m =>
    {
        var w = m.Value;
        // "mail" e' corta ma si sbaglia spesso: le lettere scambiate si rimettono a posto
        if (Regex.IsMatch(w, @"^(mial|maill|mmail|amil|mai1|emial|emali|eamil|emaill|emai|meail|mails?l)$", RegexOptions.IgnoreCase)) return w.StartsWith("e", StringComparison.OrdinalIgnoreCase) ? "email" : "mail";
        if (w.Length < 6) return w;
        // un nome proprio a meta' frase ("da Romani", "con Martina") non si tocca
        if (char.IsUpper(w[0]) && m.Index > 0 && !Regex.IsMatch(s[..m.Index], @"(^|[.!?]\s*)$|^\W*(ehi\s+)?ghiotto\W*$", RegexOptions.IgnoreCase)) return w;
        var l = Testo.SenzaAccenti(w.ToLowerInvariant());
        if (Array.IndexOf(Vocabolario, l) >= 0 || Giuste.Contains(l)) return w;
        string? migliore = null; int dMin = int.MaxValue, quanti = 0;
        foreach (var v in Vocabolario)
        {
            if (Math.Abs(v.Length - l.Length) > 2) continue;
            var d = Distanza(l, v);
            if (d < dMin) { dMin = d; migliore = v; quanti = 1; } else if (d == dMin) quanti++;
        }
        var soglia = l.Length >= 9 ? 2 : 1;
        if (migliore == null || dMin > soglia || quanti != 1) return w;
        // una parola italiana vera e comune ("dimentica") non e' "domenica" scritta male: resta com'e'
        return Parole.Comune(l) ? w : migliore;
    });

    /// <summary>Distanza tra due parole (lettere da cambiare, aggiungere, togliere o scambiare).</summary>
    internal static int Distanza(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (int j = 0; j <= b.Length; j++) d[0, j] = j;
        for (int i = 1; i <= a.Length; i++)
            for (int j = 1; j <= b.Length; j++)
            {
                int c = a[i - 1] == b[j - 1] ? 0 : 1;
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + c);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
            }
        return d[a.Length, b.Length];
    }
}
