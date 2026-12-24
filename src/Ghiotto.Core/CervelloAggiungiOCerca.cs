using System.Text.RegularExpressions;

namespace Ghiotto.Core;

/// <summary>
/// "appuntamento dentista", "impegno dal notaio" (chiesto dall'utente): la parola "appuntamento" e una cosa, senza giorno, senza
/// ora e senza un verbo. Non si capisce se lo vuole segnare o sapere quando ce l'ha: Ghiotto lo chiede
/// ("Vuoi che aggiunga un appuntamento o che lo cerchi?") e fa quello che gli rispondono. Vale scritto e a voce.
/// Prima, scritto, partiva da solo a segnarlo ("Quando devi andare dal dentista?"); a voce rispondeva "Non sono sicuro di aver
/// capito (ho sentito "dentista"). Vuoi sapere gli impegni di oggi?".
/// </summary>
public sealed partial class Cervello
{
    /// <summary>La domanda (sempre la stessa, cosi' la voce e' gia' pronta).</summary>
    public const string DomandaAggiungoOCerco = "Vuoi che aggiunga un appuntamento o che lo cerchi?";
    const string RidimmiAggiungoOCerco = "Non ho capito. Dimmi \"aggiungi\" oppure \"cerca\".";

    // "appuntamento dentista", "l'appuntamento dal dentista", "appuntamenti dentista", "un impegno col notaio"
    static readonly Regex AppuntamentoECosa = new(
        @"^(?:(?:e|ma|allora|ok|senti|scusa)\s+)*(?:(?:il|lo|la|l|un|uno|una|gli|i|mio|miei)\s+)*(?:ap+untament[oi]|impegn[oi])\s+(?<cosa>.+)$");
    // le parole tra "appuntamento" e la cosa ("dal dentista", "per la banca", "con il notaio")
    const string ParoleDavanti = "per|di|del|della|dello|dell|dei|delle|degli|da|dal|dalla|dallo|dall|dai|dalle|col|con|coi|al|alla|allo|all|ai|alle|a|ad|in|il|lo|la|l|i|gli|le|un|una|uno|mio|mia";
    static readonly Regex DavantiAllaCosa = new(@"^(?:(?:" + ParoleDavanti + @")\s+)+");
    // le stesse cose sulla frase com'e' stata detta (con gli apostrofi e le maiuscole: "dall'oculista", "dal dottor Rossi")
    static readonly Regex FinoAllaParola = new(@"^.*?\b(?:ap+untament[oi]|impegn[oi])\b[\s,:;.]*", RegexOptions.IgnoreCase);
    static readonly Regex DavantiAllaCosaDetta = new(@"^(?:(?:" + ParoleDavanti + @")\s+|(?:dell|dall|all|nell|l|un)['’]\s*)+", RegexOptions.IgnoreCase);
    // parole che dicono un'altra richiesta (un elenco, un periodo, un ordine): non e' "la parola e una cosa"
    static readonly Regex NonEUnaCosa = new(
        @"\b(prossim\w*|futur\w*|passat\w*|scors\w*|settiman\w*|mes[ei]|ann[oi]|weekend|fine|giorn[oi]|tutt[ieo]|quest\w*|quell\w*|nuov\w*|altr\w*|" +
        @"canc\w*|elimin\w*|togli\w*|annull\w*|spost\w*|rimand\w*|segn\w*|ag+iung\w*|mett\w*|cerc\w*|trov\w*|ricord\w*|avvis\w*|" +
        @"quando|quanti|quante|dove|chi|perche|come|mail|mails|email|elettronic\w*|prima|dopo|ogni|non|no|si)\b" +
        // ("appuntamento alla posta" e' l'ufficio postale; "appuntamenti nella posta" sono le mail)
        @"|\b(?:nella|nelle|nel|tra la|fra la|dentro la|dentro alla)\s+post[ae]\b");

    /// <summary>La cosa di "appuntamento dentista" (senza le parole davanti: "dentista"; con: "dal dentista"); null se la frase
    /// non e' fatta cosi' (c'e' un giorno o un'ora, un verbo, un periodo, o dopo la parola non c'e' una cosa).</summary>
    static (string Cosa, string ConDavanti)? CosaDopoAppuntamento(string frase, DateTime ora)
    {
        var detta = Interprete.SenzaAttivazione(frase).Trim(' ', '.', '?', '!', ',');
        var n = Regex.Replace(Regex.Replace(Testo.Normalizza(detta), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
        if (AppuntamentoECosa.Match(n) is not { Success: true } m) return null;
        // al plurale con "di/per/del/della" e una parola sola ("appuntamenti di loro") e' quasi sempre un giorno sentito male
        // ("appuntamenti di domani"): li' chiede il giorno, com'era ("Di quale giorno? Non ho capito "loro".")
        if (Regex.IsMatch(n, @"\b(?:ap+untamenti|impegni)\s+(?:di|per|del|della)\s+\w+$")) return null;
        var conDavanti = m.Groups["cosa"].Value.Trim();
        // un giorno o un'ora ("appuntamento dentista domani alle 5"): e' un appuntamento da segnare, o gli impegni di quel giorno
        if (DataOra.Trova(detta, ora) is { } t && (t.HaData || t.HaOra)) return null;
        if (Regex.IsMatch(conDavanti, @"\d") || NonEUnaCosa.IsMatch(conDavanti)) return null;
        var cosa = DavantiAllaCosa.Replace(conDavanti, "").Trim();
        // dopo la parola devono restare parole che dicono una cosa ("appuntamenti che ho", "impegni di oggi" no)
        var parole = cosa.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parole.Length == 0 || parole.Length > 5 || !parole.Any(w => w.Length >= 3 && !ParoleImpegni.Contains(w))) return null;
        if (parole.Any(w => ParoleImpegni.Contains(w) && w is not ("mio" or "mia" or "miei" or "mie" or "del" or "della" or "di" or "per" or "a" or "in" or "il" or "lo" or "la" or "le" or "gli" or "i"))) return null;
        // la cosa come l'ha detta lui ("dall'oculista", "Dottor Rossi"): cosi' finisce nel titolo e nelle sue domande
        var dettaCon = FinoAllaParola.Replace(detta, "", 1).Trim();
        var dettaCosa = DavantiAllaCosaDetta.Replace(dettaCon, "").Trim();
        if (dettaCon.Length > 0 && dettaCosa.Length > 0) return (dettaCosa, dettaCon);
        return (cosa, conDavanti);
    }

    static readonly Regex DiceAggiungi = new(@"\b(ag+iung\w*|segn\w*|mett\w*|inseri\w*|crea\w*|fiss\w*|scriv\w*|nuovo|il primo|la prima|primo)\b|^(?:la )?prima$");
    static readonly Regex DiceCerca = new(@"\b(cerc\w*|ricerc\w*|trov\w*|controll\w*|guard\w*|ved\w*|quando|il secondo|la seconda|secondo|seconda)\b");
    // la risposta detta per intero ("cerca", "cercalo nel calendario", "voglio aggiungerlo", "quando ce l'ho"): e' la risposta a
    // questa domanda anche quando da sola sembrerebbe un'altra richiesta ("cerca" = cerca nella posta, "quando e'" = una domanda)
    const string DavantiRisposta = @"^(?:(?:si|ok|okay|allora|dai|ecco|beh|direi|certo|va bene|no|anzi|e)\s+)*";
    const string InFondoRisposta = @"(?:\s+(?:al|nel|in|sul)\s+(?:calendario|agenda))?(?:\s+(?:per favore|per piacere|grazie|dai|pure))*$";
    static readonly Regex RispostaIntera = new(
        DavantiRisposta + @"(?:che\s+)?(?:tu\s+)?(?:(?:me\s+)?(?:lo|la|l|ne)\s+)?(?:(?:voglio|vorrei|devo|dovrei|puoi|potresti)\s+)?(?:ag+iung\w*|segn\w*|mett\w*|inseri\w*|cerc\w*|ricerc\w*|trov\w*|controll\w*|guard\w*)(?:\s+(?:uno|un appuntamento|(?:l|la|lo) appuntamento|uno nuovo|nuovo))?" + InFondoRisposta
        + "|" + DavantiRisposta + @"(?:(?:dimmi|dammi|voglio sapere|vorrei sapere|fammi sapere|sapere|vedere|fammi vedere)\s+)?(?:quando|a che ora|che giorno)(?:\s+(?:e|era|sarebbe|ce (?:l|la|lo) ho|(?:l|la|lo) ho|ho|c e|ci e|devo andare|devo andarci|ci devo andare))?" + InFondoRisposta);
    Func<string, Risposta?>? attesaAggiungoOCerco;      // la domanda aperta e' "Vuoi che aggiunga un appuntamento o che lo cerchi?"
    /// <summary>Con "Vuoi che aggiunga un appuntamento o che lo cerchi?" aperta, la frase e' proprio una delle due risposte ("che lo
    /// cerchi", "cerchi"): sono le parole della sua domanda, ma detta dopo il tempo di una risposta e' il papa' che sceglie.</summary>
    public bool RispondeAAggiungoOCerco(string frase) =>
        attesaTesto != null && ReferenceEquals(attesaTesto, attesaAggiungoOCerco) && RispostaAggiungoOCerco(frase);
    /// <summary>La frase e' per intero una risposta a "Vuoi che aggiunga un appuntamento o che lo cerchi?" ("cerca", "aggiungilo",
    /// "quando ce l'ho"): non e' una richiesta nuova, anche se da sola lo sembrerebbe.</summary>
    static bool RispostaAggiungoOCerco(string frase) =>
        RispostaIntera.IsMatch(Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim());

    static readonly Regex DiceNiente = new(
        @"^(?:(?:no|nono|ma no|vabbe|va be|dai|allora|ok)\s+)*(?:no|niente|nulla|nessuno|nessuna|nessuno dei due|nessuna delle due|ne l uno ne l altro|lascia stare|lascia perdere|lasciamo stare|lasciamo perdere|lascia|annulla|non importa|non fa niente|fa niente)(?: grazie| dai| va)?$");

    /// <summary>"appuntamento dentista": chiede se aggiungerlo o cercarlo. null = la frase non e' fatta cosi' (va avanti come sempre).</summary>
    Risposta? AggiungoOCerco(string frase, DateTime ora)
    {
        // la sua voce risentita non fa domande ("Non trovo nessun appuntamento dal dentista...")
        if (!Scritto && (ForseEco || PezzoEco || EcoForte || SuaVoce(frase))) return null;
        if (CosaDopoAppuntamento(frase, ora) is not var (cosa, conDavanti)) return null;
        // scritto con un tasto acceso sotto la barra: ha gia' detto dove lo vuole cercare (quello che si scrive con un tasto
        // acceso si cerca li': nel calendario, nella posta, tra le foto...)
        if (Scritto && FiltroCerca.Length > 0)
            return FiltroCerca == "calendario" ? CercaCalendario("cerca " + cosa)
                : CercaDoveDiceIlTasto(new Comando(Tipo.CercaFile, Interprete.SenzaAttivazione(frase).Trim(' ', '.', '?', '!', ',')));
        int tentativi = 0;
        Func<string, Risposta?>? scelta = null;
        scelta = risposta =>
        {
            var adessoOra = adesso();
            var detta = Interprete.SenzaCorrezione(Interprete.SenzaAttivazione(risposta)).Trim(' ', '.', '?', '!', ',');
            var n = Regex.Replace(Regex.Replace(Testo.Normalizza(detta), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
            // la sua voce, cominciata mentre parlava: non e' una risposta (e la domanda resta)
            if (EcoForte && !Scritto) { attesaTesto = attesaAggiungoOCerco = scelta; vocePropria = true; return NonCapito(); }
            // mentre bussa un promemoria, "ok", "ho capito", "ci vado", "tra dieci minuti" rispondono a quello
            if (StaBussando && QualcosaBussa(adessoOra)
                && (Interprete.Capisci(risposta, adessoOra).Tipo is Tipo.Conferma or Tipo.Dormi or Tipo.Grazie || HoCapito.IsMatch(n) || Rimandare.IsMatch(n))) return null;
            bool aggiungi = DiceAggiungi.IsMatch(n), cerca = DiceCerca.IsMatch(n);
            if (aggiungi && !cerca) return SegnaLaCosa(cosa, conDavanti, "", adessoOra);
            if (cerca && !aggiungi) return CercaCalendario("cerca " + cosa);
            // tutte e due le parole insieme sono la sua domanda risentita; se no, non si capisce quale delle due
            if (SuaVoce(risposta)) { attesaTesto = attesaAggiungoOCerco = scelta; vocePropria = true; return NonCapito(); }
            if (!aggiungi && DiceNiente.IsMatch(n)) return ConAltro(new("Va bene."));
            // il giorno o l'ora da soli ("domani alle 5", "giovedì"): lo vuole segnare, e ha gia' detto quando
            if (!aggiungi && SoloData(risposta, adessoOra)) return SegnaLaCosa(cosa, conDavanti, detta, adessoOra);
            // un si' da solo (o tutte e due le parole) non dice quale delle due: si richiede; un'altra richiesta e' un'altra richiesta
            bool nonDice = aggiungi || Interprete.Capisci(risposta, adessoOra).Tipo is Tipo.NonCapito or Tipo.Conferma or Tipo.Altro;
            if (!nonDice || ++tentativi > 2) return null;
            attesaTesto = attesaAggiungoOCerco = scelta;
            return new(RidimmiAggiungoOCerco, Scena.Confuso);
        };
        inAttesa = null; correggiAttesa = null;
        attesaTesto = attesaAggiungoOCerco = scelta;
        return new(DomandaAggiungoOCerco, Scena.Ascolta);
    }

    static readonly Regex DiODelDavanti = new(@"^(?:(?:di|del|dello|della|dei|degli|delle|per)\s+|dell['’]\s*)", RegexOptions.IgnoreCase);
    static readonly Regex PerODiDavanti = new(@"^(?:per|di)\s+(?=(?:il|lo|la|i|gli|le|un|una|uno)\s+|(?:l|un)['’])", RegexOptions.IgnoreCase);

    /// <summary>Ha scelto di aggiungerlo: parte il giro di sempre ("Quando devi andare dal dentista?", poi l'ora, poi "...: giusto?").</summary>
    Risposta SegnaLaCosa(string cosa, string conDavanti, string quando, DateTime ora)
    {
        var coda = quando.Length > 0 ? " " + quando : "";
        // il titolo: la cosa come l'ha detta ("dal dentista", "in banca"); "del dentista", "dell'avvocato" no (e' "l'appuntamento
        // DEL dentista": resta "dentista"); "per la revisione della macchina" -> "la revisione della macchina"
        var titoli = new List<string>();
        if (!DiODelDavanti.IsMatch(conDavanti)) titoli.Add(conDavanti);
        else if (PerODiDavanti.IsMatch(conDavanti)) titoli.Add(PerODiDavanti.Replace(conDavanti, "").Trim());
        titoli.Add(cosa);
        foreach (var titolo in titoli)
            if (Interprete.Capisci("segna " + titolo + coda, ora) is { Tipo: Tipo.NuovoAppuntamento, Argomento.Length: > 0 } c) return NuovoAppuntamento(c, ora);
        // (la cosa detta in un modo che da sola non si capisce come appuntamento: il nome e' quello, il giorno si chiede)
        var d = quando.Length > 0 && DataOra.Trova(quando, ora) is { } t ? t with { Resto = cosa } : new DataTrovata(ora, false, false, cosa, null);
        return NuovoAppuntamento(new Comando(Tipo.NuovoAppuntamento, "segna " + cosa + coda, d, Argomento: cosa), ora);
    }
}
