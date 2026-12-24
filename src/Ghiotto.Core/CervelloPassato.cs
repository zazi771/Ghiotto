using System.Text.RegularExpressions;

namespace Ghiotto.Core;

/// <summary>
/// Le domande sul passato con un periodo: "quando sono andato dal dentista l'anno scorso?", "... nel 2025", "... a giugno",
/// "quante volte sono andato dal medico quest'anno?". Il periodo dice DOVE guardare (tra gli appuntamenti passati e le note
/// di quel periodo): non e' una parola da trovare.
/// (Segnalato dall'utente il 23 dicembre: "l'anno scorso" contava come due parole da trovare, il dentista non usciva piu' e la
/// risposta era una mail pescata nella posta con una sola di quelle parole; "nel 2025" e "a giugno" non contavano niente e
/// usciva la volta piu' recente di sempre.)
/// Vale come periodo solo un complemento di tempo chiaro ("l'anno scorso", "nel 2025", "a giugno", "il mese scorso",
/// "due anni fa"): "di novembre" e "del 2025" attaccati a una cosa ("la bolletta di novembre", "il bollo del 2025") restano
/// parte della cosa.
/// </summary>
public sealed partial class Cervello
{
    const string MeseDetto = "(?:gennaio|febbraio|marzo|aprile|maggio|giugno|luglio|agosto|settembre|ottobre|novembre|dicembre)";
    const string ScorsoDetto = "(?:scors[oa]|passat[oa])";
    const string AnnoDetto = @"(?:19|20)\d\d";
    const string StagioneDetta = "(?:estate|inverno|primavera|autunno|natale|pasqua|ferragosto)";
    const string QuantiDetti = @"(?:\d+|un|uno|una|due|tre|quattro|cinque|sei|sette|otto|nove|dieci|undici|dodici|quindici|venti|trenta|qualche|paio)";

    /// <summary>I complementi di tempo di una domanda sul passato (sul testo normalizzato, con uno spazio davanti e uno dietro).</summary>
    static readonly Regex PeriodoDelPassato = new(
        "(?<= )(?:" +
        // "tra gennaio e marzo", "da settembre a novembre 2025", "dal 2020 al 2022"
        $@"(?:tra|fra|da|dal mese di) {MeseDetto}(?: (?:del )?{AnnoDetto})? (?:e|a|ad|al mese di) {MeseDetto}(?: (?:del )?{AnnoDetto})?" +
        $@"|(?:dal|tra il|fra il) {AnnoDetto} (?:al|e il) {AnnoDetto}" +
        // "a giugno", "in giugno", "nel giugno 2025", "a giugno dell'anno scorso", "lo scorso giugno", "a fine giugno", "all'inizio di giugno"
        $@"|(?:a|ad|in|nel|nello|durante|verso|nel mese di|ai primi di|agli ultimi di|(?:a|ad|alle|all|alla|verso|verso la|verso l|verso le) (?:inizio|fine|meta)(?: di)?|(?:lo |il )?scorso) {MeseDetto}" +
            $@"(?: (?:del |dello |nel )?{AnnoDetto})?(?: (?:(?:dell|delle|della|del|dello) )?(?:anno )?{ScorsoDetto})?" +
        // "giugno scorso", "giugno 2025", "giugno dell'anno scorso" (non dopo "di": "la bolletta di novembre 2025" e' una cosa)
        $@"|(?<! (?:di|del|della|dello|dei|delle|degli) ){MeseDetto} (?:(?:del |dello )?{AnnoDetto}|(?:(?:dell|delle|della|del|dello) )?(?:anno )?{ScorsoDetto})" +
        // "nel 2025", "nell'anno 2025", "durante il 2025"
        $@"|(?:nel|nello|nelle|nell|nella|durante il|in tutto il|per tutto il)(?: anno)? {AnnoDetto}" +
        // "l'anno scorso", "lo scorso anno", "nell'anno passato", "il mese scorso", "la settimana scorsa", "la scorsa settimana"
        $@"|(?:(?:nel|nello|nella|nelle|nell|durante|in|per) )?(?:(?:tutto |tutta )?(?:il|lo|la|l) )?(?:(?:anno|mese|settimana) {ScorsoDetto}|{ScorsoDetto} (?:anno|mese|settimana))" +
        // "quest'anno", "questo mese", "questa settimana"
        @"|(?:(?:in|durante|per) )?(?:tutto |tutta )?(?:quest[oa]? (?:anno|mese|settimana)|questanno)" +
        // "l'estate scorsa", "la scorsa estate", "quest'estate", "in estate", "a Natale", "lo scorso Natale"
        $@"|(?:(?:la|l|lo|il|nella|nell|nelle|nello|nel|durante la|durante l|durante il|in|a|ad|per) )?(?:{StagioneDetta} {ScorsoDetto}|{ScorsoDetto} {StagioneDetta})" +
        $@"|(?:quest[oa]?|in|a|ad|durante la|durante l|durante il|per|sotto) {StagioneDetta}" +
        // "ieri", "l'altro ieri"
        @"|(?:l altro ieri|la altro ieri|laltro ieri|avantieri|ieri)" +
        // "due settimane fa", "un mese fa", "tre anni fa", "un paio di mesi fa"
        $@"|(?:(?:circa|piu o meno) )?{QuantiDetti}(?: di)? (?:giorni|giorno|settimane|settimana|mesi|mese|anni|anno) fa" +
        // "negli ultimi tre mesi", "nell'ultimo anno", "nelle ultime due settimane"
        $@"|(?:(?:negli|nelle|nell|nello|nel|in questi|in queste|durante gli|durante le) )?ultim[ie] {QuantiDetti} (?:giorni|settimane|mesi)" +
        @"|(?:(?:nell|nelle|nello|nel|nella|durante l|durante la|in questo|in questa) )?ultim[oa] (?:mese|settimana|anno)" +
        // "di recente", "ultimamente"
        @"|(?:di recente|recentemente|ultimamente)" +
        ")(?= )");

    /// <summary>Il complemento di tempo come lo capisce <see cref="Periodo.Trova"/>: "lo scorso anno" -> "anno scorso",
    /// "durante il 2025" -> "nel 2025", "lo scorso giugno" -> "giugno scorso", "a giugno nel 2025" -> "a giugno 2025".</summary>
    static string PeriodoCanonico(string pezzo)
    {
        var t = pezzo.Trim();
        t = Regex.Replace(t, $@"\b{ScorsoDetto} (anno|mese)\b", "$1 scorso");
        t = Regex.Replace(t, $@"\b{ScorsoDetto} (settimana|{StagioneDetta})\b", "$1 scorsa");
        t = Regex.Replace(t, $@"\b(?:lo |il )?scorso ({MeseDetto})\b", "$1 scorso");
        t = Regex.Replace(t, $@"^(?:nel|nello|nelle|nell|nella|durante il|in tutto il|per tutto il)(?: anno)? ({AnnoDetto})$", "nel $1");
        t = Regex.Replace(t, $@"\b({MeseDetto}) nel ({AnnoDetto})\b", "$1 $2");
        return t;
    }

    /// <summary>
    /// Il periodo detto in una domanda sul passato e la domanda senza quelle parole. Senza un periodo chiaro, o se tolto il
    /// periodo non resta niente da cercare ("cosa ho fatto ieri"), restituisce (null, la domanda com'era): tutto come prima.
    /// </summary>
    internal static (Periodo? Periodo, string Cosa) PeriodoDellaDomanda(string domanda, DateTime ora)
    {
        var s = " " + Regex.Replace(Regex.Replace(Testo.Normalizza(domanda).Replace('\'', ' '), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim() + " ";
        var pezzi = PeriodoDelPassato.Matches(s).Select(m => PeriodoCanonico(m.Value)).ToList();
        if (pezzi.Count == 0) return (null, domanda);
        // "a giugno ... nel 2025": il mese e l'anno detti in due punti della frase sono un periodo solo
        var prove = new List<string>();
        var soloAnno = pezzi.Select(p => Regex.Match(p, $@"^nel ({AnnoDetto})$")).FirstOrDefault(m => m.Success);
        var colMese = pezzi.FirstOrDefault(p => Regex.IsMatch(p, $@"\b{MeseDetto}\b") && !Regex.IsMatch(p, $@"\b{AnnoDetto}\b") && !Regex.IsMatch(p, $@"\b{ScorsoDetto}\b"));
        if (soloAnno != null && colMese != null) prove.Add(colMese + " " + soloAnno.Groups[1].Value);
        prove.AddRange(pezzi);
        Periodo? periodo = null;
        foreach (var p in prove) if ((periodo = Periodo.Trova(p, ora)) != null) break;
        if (periodo == null) return (null, domanda);
        var cosa = Regex.Replace(PeriodoDelPassato.Replace(s, " "), @"\s+", " ").Trim();
        return Memoria.Concetti(cosa).Count == 0 ? (null, domanda) : (periodo, cosa);
    }

    /// <summary>
    /// La risposta a una domanda sul passato, date le volte trovate (dalla piu' pertinente e recente). Con un periodo, o
    /// chiedendo "quante volte", se le volte sono piu' di una dice quante e quando (l'ultima e le tre prima): deciso
    /// dall'utente il 23 dicembre. Senza periodo e senza "quante volte" resta com'era: l'ultima volta.
    /// </summary>
    Risposta? QuanteVolte(List<Ricordo> trovati, Periodo? periodo, string nq, DateTime ora)
    {
        bool quante = Regex.IsMatch(nq, @"\bquante volte\b");
        if ((periodo == null && !quante) || Regex.IsMatch(nq, @"\b(ultima|prima) volta\b")) return null;
        // contano le volte pertinenti quanto la migliore ("visita dal cardiologo" non si conta insieme a una "visita" qualunque)
        var volte = trovati.Where(r => Math.Round(r.Punteggio, 2) >= Math.Round(trovati[0].Punteggio, 2)).OrderByDescending(r => r.Data).ToList();
        var inizio = periodo != null ? Frasi.Maiuscola(periodo.Descrizione) + " l'ho trovato" : "L'ho trovato";
        if (volte.Count == 1)
            return quante ? new($"{inizio} una volta sola: {Frasi.DataLunga(volte[0].Data, ora)}.", Calendario: DateOnly.FromDateTime(volte[0].Data)) : null;
        var date = volte.Take(4).Select(r => Frasi.DataLunga(r.Data, ora)).ToList();
        var quando = volte.Count > 4 ? $"le ultime quattro: {Frasi.Elenco(date)}" : $"l'ultima {date[0]}, prima {Frasi.Elenco(date.Skip(1))}";
        return new($"{inizio} {volte.Count} volte: {quando}.", Calendario: DateOnly.FromDateTime(volte[0].Data));
    }
}
