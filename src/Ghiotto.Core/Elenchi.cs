using System.Text.RegularExpressions;

namespace Ghiotto.Core;

/// <summary>
/// Gli elenchi dei risultati accanto al gatto (cose del computer, mail, appuntamenti trovati): come si sceglie una riga
/// per numero ("2", "il 2", "la numero due", "la seconda") e come si cerca tra gli appuntamenti (tasto "Calendario").
/// Niente stato: sono funzioni pure, cosi' si provano da sole.
/// </summary>
public static class Elenchi
{
    // ================================================================ scegliere per numero
    // le parole della scelta, in fila: "si' / apri / la / numero / due / foto / grazie". Ogni passo si puo' saltare, tranne il numero
    static readonly string[] Davanti = { "si", "ok", "e", "allora", "dai", "no", "certo", "va bene" };
    static readonly string[] Verbi = { "apri", "aprimi", "apra", "aprila", "aprilo", "aprimela", "aprimelo", "aprire", "fammi vedere", "mostrami", "mostra", "leggi", "leggimi", "voglio", "vorrei", "prendi" };
    static readonly string[] Articoli = { "il", "lo", "la", "l", "quello", "quella" };
    static readonly string[] ParolaNumero = { "numero", "n" };
    static readonly string[] Numeri =
    {
        "uno", "due", "tre", "quattro", "cinque", "sei", "sette", "otto", "nove", "dieci", "undici", "dodici", "tredici", "quattordici",
        "quindici", "sedici", "diciassette", "diciotto", "diciannove", "venti",
    };
    static readonly string[] Radici = { "prim", "second", "terz", "quart", "quint", "sest", "settim", "ottav", "non", "decim" };
    static readonly string[] Ordinali = Radici.Append("ultim").SelectMany(r => new[] { r + "o", r + "a", r + "i", r + "e" }).ToArray();
    // ("dell'elenco" arriva qui come "delle elenco": gli apostrofi sono gia' sciolti)
    static readonly string[] Dopo = { "file", "cartella", "foto", "documento", "programma", "mail", "email", "appuntamento", "impegno", "risultato", "della lista", "dell elenco", "delle elenco" };
    static readonly string[] InFondo = { "per favore", "per piacere", "grazie" };

    static string Alt(IEnumerable<string> v) => string.Join("|", v.OrderByDescending(x => x.Length).Select(Regex.Escape));
    static readonly Regex ConNumero = new(
        $@"^(?:(?:{Alt(Davanti)}) )*(?:(?<verbo>{Alt(Verbi)}) )?(?:(?:{Alt(Articoli)}) )?(?:(?<num>{Alt(ParolaNumero)}) )?(?:(?<n>\d{{1,2}}|{Alt(Numeri)})|(?<o>{Alt(Ordinali)}))(?: (?:{Alt(Dopo)}))?(?: (?:{Alt(InFondo)}))?$");

    /// <summary>La riga scelta. Numero parte da 1; Ultimo = "l'ultimo/l'ultima" (quale sia lo decide l'elenco);
    /// Ordinale = detta con "primo, seconda..." (non con una cifra); Esplicita = con un verbo o con la parola "numero"
    /// ("apri il 2", "la numero due"): non si puo' confondere con un giorno o un'ora.</summary>
    public sealed record Scelta(int Numero, bool Ultimo, bool Ordinale, bool Esplicita);

    /// <summary>La frase come la guardano le regole degli elenchi: minuscola, senza accenti, senza il nome, senza punteggiatura.</summary>
    public static string Piatta(string frase) =>
        Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();

    /// <summary>"2", "il 2", "la 2", "numero 2", "la numero due", "due", "la seconda", "il secondo", "apri la seconda", "apri il 2",
    /// "aprimi la terza", "il primo", "l'ultima": la riga scelta. null se la frase non e' (solo) questo.</summary>
    public static Scelta? Quale(string frase)
    {
        var m = ConNumero.Match(Piatta(frase));
        if (!m.Success) return null;
        bool esplicita = m.Groups["verbo"].Success || m.Groups["num"].Success;
        if (m.Groups["o"].Success)
        {
            var radice = m.Groups["o"].Value[..^1];
            return new(Array.IndexOf(Radici, radice) + 1, radice == "ultim", true, esplicita);
        }
        var w = m.Groups["n"].Value;
        int k = char.IsDigit(w[0]) ? int.Parse(w) : Array.IndexOf(Numeri, w) + 1;
        return k >= 1 ? new(k, false, false, esplicita) : null;
    }

    /// <summary>Quello che si sta scrivendo puo' ancora diventare una scelta ("i", "il", "il 2"; "la s", "la seconda"; "apri")?
    /// Serve mentre si scrive con l'elenco vero sullo schermo: finche' e' cosi' l'elenco resta li' e non si mostrano altre cose.</summary>
    public static bool ForseScelta(string scritto)
    {
        var n = Regex.Replace(Regex.Replace(Testo.Normalizza(scritto), @"[^a-z0-9 ]+", " "), @"\s+", " ").TrimStart();
        return n.Length > 0 && Inizia(n, 0);
    }

    static readonly string[][] Passi = { Davanti, Verbi, Articoli, ParolaNumero, Numeri.Concat(Ordinali).ToArray(), Dopo, InFondo };
    const int PassoNumero = 4;
    static bool Inizia(string r, int passo)
    {
        if (r.Length == 0) return true;                                  // tutto quello che e' scritto e' l'inizio di una scelta
        if (passo >= Passi.Length) return false;
        if (passo == PassoNumero && Regex.Match(r, @"^\d{1,2}(?: |$)") is { Success: true } cifre && Inizia(r[cifre.Length..], passo + 1)) return true;
        foreach (var a in Passi[passo])
        {
            if (a.StartsWith(r, StringComparison.Ordinal)) return true;  // sta ancora scrivendo questa parola
            if (r.StartsWith(a + " ", StringComparison.Ordinal) && (Inizia(r[(a.Length + 1)..], passo + 1) || passo == 0 && Inizia(r[(a.Length + 1)..], 0))) return true;
        }
        // (dopo un verbo la frase puo' finire li': "aprila", "apri")
        return passo != PassoNumero && Inizia(r, passo + 1);
    }

    // ================================================================ cercare tra gli appuntamenti (tasto "Calendario")
    static readonly HashSet<string> Vuote = new((
        "cerca cercami cercare trova trovami trovare mostra mostrami fammi vedere dimmi dammi quando che ho avevo c ci e " +
        "il lo la i gli le l un una uno di del della dello dei degli delle a ad al alla allo ai agli alle da dal dalla dallo dai dagli dalle " +
        "in nel nella nello nei negli nelle con col per su sul sulla tra fra " +
        "mio mia miei mie appuntamento appuntamenti impegno impegni calendario agenda ore").Split(' '));

    /// <summary>Le parole con cui si trova un appuntamento: quelle del titolo e quelle del suo giorno ("16", "dicembre", "2026",
    /// "mercoledi", e "oggi" / "domani" / "dopodomani" / "ieri" quando e' quel giorno).</summary>
    static List<string> Voci(Appuntamento a, DateTime ora, bool conGiorno)
    {
        var voci = Regex.Replace(Testo.Normalizza(a.Titolo), @"[^a-z0-9]+", " ").Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (!conGiorno) return voci;
        voci.Add(a.Inizio.Day.ToString()); voci.Add(Testo.Mesi[a.Inizio.Month - 1]); voci.Add(a.Inizio.Year.ToString());
        voci.Add(Testo.Normalizza(Testo.It.DateTimeFormat.GetDayName(a.Inizio.DayOfWeek)));
        var giorni = (a.Inizio.Date - ora.Date).Days;
        if (giorni is >= -1 and <= 2) voci.Add(giorni switch { -1 => "ieri", 0 => "oggi", 1 => "domani", _ => "dopodomani" });
        return voci;
    }

    /// <summary>La parola cercata c'e'? Come nelle altre ricerche: senza accenti e maiuscole, anche solo l'inizio della parola
    /// ("dent" trova "dentista", "visite" trova "visita"); i numeri devono essere proprio quelli.</summary>
    static bool Combacia(List<string> voci, string parola)
    {
        if (parola.All(char.IsDigit)) return voci.Contains(parola);
        var radice = Posta.Radice(parola);
        return voci.Any(v => v == parola || parola.Length >= 3 && !char.IsDigit(v[0]) && (v.StartsWith(parola, StringComparison.Ordinal) || v.StartsWith(radice, StringComparison.Ordinal)));
    }

    /// <summary>Le parole che non fanno parte del periodo capito ("dentista la settimana scorsa" -> "dentista"): devono stare nel
    /// titolo. Un numero e' del periodo solo se il periodo l'ha usato ("dal 3 al 10 marzo", "novembre 2025", "tre giorni fa"):
    /// in "16 dicembre" il periodo capito e' tutto dicembre e il 16 resta fuori, cosi' vale quel giorno e non tutto il mese.</summary>
    static List<string> FuoriDalPeriodo(List<string> parole, Periodo periodo)
    {
        var usati = Regex.Matches(periodo.Descrizione, @"\d+").Select(m => m.Value.TrimStart('0')).ToHashSet();
        var fuori = Cervello.SenzaParolePeriodo(string.Join(" ", parole.Where(w => Testo.Numero(w) == null))).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        fuori.AddRange(parole.Where(w => Testo.Numero(w) is int n && !usati.Contains(n.ToString())));
        return fuori;
    }

    // I periodi come li intende il calendario, dove si guarda anche avanti: "questa settimana", "questo mese", "quest'anno"
    // sono interi (non "fino a oggi" come per le mail), e ci sono "la settimana prossima", "il mese prossimo", "l'anno prossimo",
    // "il fine settimana", "nei prossimi giorni" (gli stessi che gia' capisce "che impegni ho ...?")
    static readonly Regex PeriodoAvanti = new(
        @"\b(?:(?<fine>(?:prossimo )?(?:weekend|week end|fine settimana|finesettimana)(?: prossimo| scorso| passato)?)" +
        @"|(?<giorni>(?:prossimi|questi) giorni)" +
        @"|(?<dopo>prossim[oa] (?<cosa>settimana|mese|anno)|(?<cosa>settimana|mese|anno) (?:prossim[oa]|che viene))" +
        @"|quest[oa]? (?<cosa>settimana|mese|anno)|in (?<cosa>settimana))\b");

    static (DateTime Da, DateTime A) Avanti(Match m, DateTime ora)
    {
        var oggi = ora.Date;
        var lunedi = oggi.AddDays(-(((int)oggi.DayOfWeek + 6) % 7));
        if (m.Groups["fine"].Success)
        {   // sabato e domenica: quelli che vengono, o questi se ci siamo dentro
            var sabato = lunedi.AddDays(5);
            var detto = m.Groups["fine"].Value;
            if (detto.Contains("prossimo") && oggi >= sabato) sabato = sabato.AddDays(7);
            if (detto.Contains("scorso") || detto.Contains("passato")) sabato = sabato.AddDays(-7);
            return (sabato, sabato.AddDays(2));
        }
        if (m.Groups["giorni"].Success) return (oggi, oggi.AddDays(8));
        int dopo = m.Groups["dopo"].Success ? 1 : 0;
        var mese = new DateTime(oggi.Year, oggi.Month, 1);
        return m.Groups["cosa"].Value switch
        {
            "settimana" => (lunedi.AddDays(7 * dopo), lunedi.AddDays(7 * dopo + 7)),
            "mese" => (mese.AddMonths(dopo), mese.AddMonths(dopo + 1)),
            _ => (new DateTime(oggi.Year + dopo, 1, 1), new DateTime(oggi.Year + dopo + 1, 1, 1)),
        };
    }

    static List<string> Parole(string piatta) =>
        piatta.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => !Vuote.Contains(w)).Distinct().ToList();

    /// <summary>
    /// Cerca tra gli appuntamenti (futuri e passati, non cancellati). Devono esserci tutte le parole scritte, nel titolo o nel
    /// giorno ("dentista", "dentista dicembre", "16 dicembre", "domani"); in piu' valgono i periodi ("la settimana prossima",
    /// "questo mese", "la settimana scorsa", "il mese scorso") e i giorni che le date gia' capiscono
    /// ("dentista dopodomani alle 5": quel giorno, l'ora non conta; "Natale": il 25 dicembre, come in "che impegni ho a Natale").
    /// Prima quelli che devono ancora venire (dal piu' vicino), poi quelli passati (dal piu' recente).
    /// Una o due lettere da sole ("d", "de") sono l'inizio di una parola del titolo.
    /// </summary>
    public static List<Appuntamento> CercaAppuntamenti(IEnumerable<Appuntamento> tutti, string testo, DateTime ora)
    {
        var piatta = Piatta(testo);
        // una o due lettere e basta ("d", "de": si sta scrivendo col tasto Calendario acceso, dove si cerca gia' dalla prima lettera):
        // e' l'inizio di una parola del titolo, anche se da sola sarebbe una parola vuota ("di" verso "dieta"). Nel titolo invece
        // le parole vuote non contano ("d" non trova "pranzo da Maria"). I numeri restano giorni.
        if (piatta.Trim() is { Length: 1 or 2 } corta && corta.All(char.IsLetter))
        {
            var iniziano = tutti.Where(a => !a.Cancellato
                && Voci(a, ora, conGiorno: false).Any(v => !Vuote.Contains(v) && v.StartsWith(corta, StringComparison.Ordinal))).ToList();
            return iniziano.Where(a => a.Inizio >= ora).OrderBy(a => a.Inizio)
                           .Concat(iniziano.Where(a => a.Inizio < ora).OrderByDescending(a => a.Inizio)).ToList();
        }
        var parole = Parole(piatta);
        if (parole.Count == 0) return new();
        // il periodo: prima come lo intende il calendario (anche in avanti), poi come lo intendono le altre ricerche (indietro)
        (DateTime Da, DateTime A)? periodo = null;
        var fuoriPeriodo = parole;
        if (PeriodoAvanti.Match(piatta) is { Success: true } avanti)
        { periodo = Avanti(avanti, ora); fuoriPeriodo = Parole(piatta.Remove(avanti.Index, avanti.Length)); }
        // (non le feste: "a Natale" per le mail sono tre settimane e "a Pasqua" due mesi, per il calendario sono quel giorno)
        else if (Periodo.Trova(testo, ora) is { Festa: null } indietro)
        { periodo = (indietro.Da, indietro.A); fuoriPeriodo = FuoriDalPeriodo(parole, indietro); }
        // un giorno detto come quando si segna un appuntamento ("dentista dopodomani alle 5", "giovedi' prossimo"): quel giorno
        var giorno = DataOra.Trova(testo, ora) is { HaData: true, Inesistente: null, MeseSolo: false, PeriodoDetto: null } d ? d : null;
        var oltreIlGiorno = giorno == null ? parole
            : Piatta(giorno.Resto).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => !Vuote.Contains(w)).ToList();
        var trovati = new List<Appuntamento>();
        foreach (var a in tutti)
        {
            if (a.Cancellato) continue;
            var voci = Voci(a, ora, conGiorno: true);
            var titolo = Voci(a, ora, conGiorno: false);
            bool tutte = parole.All(w => Combacia(voci, w));
            bool nelPeriodo = periodo is var (da, fino) && a.Inizio >= da && a.Inizio < fino && fuoriPeriodo.All(w => Combacia(titolo, w));
            bool quelGiorno = giorno != null && a.Inizio.Date == giorno.Quando.Date && oltreIlGiorno.All(w => Combacia(titolo, w));
            if (tutte || nelPeriodo || quelGiorno) trovati.Add(a);
        }
        return trovati.Where(a => a.Inizio >= ora).OrderBy(a => a.Inizio)
                      .Concat(trovati.Where(a => a.Inizio < ora).OrderByDescending(a => a.Inizio)).ToList();
    }
}
