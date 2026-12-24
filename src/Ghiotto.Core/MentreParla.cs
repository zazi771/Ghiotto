using System.Text.RegularExpressions;

namespace Ghiotto.Core;

/// <summary>Cosa fare di una frase sentita mentre Ghiotto parla (dentro c'e' anche la sua voce).</summary>
public static class MentreParla
{
    /// <summary>"fermati", "stop", "zitto", "aspetta": smette di parlare. "basta" da solo no (lo dice anche la TV).</summary>
    public static readonly Regex Stop = new(@"^(ok |no |dai |ghiotto )?(fermati|ferma|fermo|stop|zitto|stai zitto|zitta|silenzio|smettila|smetti|aspetta|aspetta un attimo|un attimo|basta cosi|basta basta|basta ghiotto|ghiotto basta|ok basta)( ghiotto)?$");

    /// <summary>Le parole della frase che Ghiotto non sta dicendo ("si'" resta sempre).</summary>
    public static string Resto(string testo, string? staDicendo)
    {
        var sue = new HashSet<string>(Parole(staDicendo ?? "")) { "ehi", "ghiotto", "e" };
        // "due" per "2", "ai" per "hai": sono sue lo stesso (prima "domani hai due impegni... sparisci" lasciava "due sparisci")
        // "si'" e' quasi sempre il papa' che risponde... tranne quando lo sta dicendo lui ("non si possono recuperare")
        bool siSuo = sue.Contains("si");
        return string.Join(" ", Parole(testo).Where(w => (w == "si" && !siSuo) || !SuaEsatta(w, sue)));
    }

    /// <summary>La parola e' sua anche se capita MOLTO male: iniziale diversa ("centro" per "dentro"), attaccata a un'altra
    /// ("cedentro"), tagliata ("bolle" per "bollette") o con la stessa radice ("bollettino").</summary>
    public static bool SuaLarga(string w, HashSet<string> sue)
    {
        if (Sua(w, sue)) return true;
        if (w.Length < 4) return false;
        foreach (var x in sue)
        {
            if (x.Length < 4) continue;
            if (w.Length >= 5 && x.Length >= 5 && Math.Abs(x.Length - w.Length) <= 1 && Distanza(x, w) <= 1) return true;
            if (w.Length >= x.Length + 2 && w.Contains(x)) return true;            // "cedentro" contiene "dentro", "lemail" contiene "mail"
            if (w.Length >= 5 && x.StartsWith(w)) return true;                     // "bolle" inizio di "bollette"
            int comune = 0; while (comune < x.Length && comune < w.Length && x[comune] == w[comune]) comune++;
            if (comune >= 6) return true;                                          // "bollettino" / "bollette"
        }
        return false;
    }

    /// <summary>E' quasi certamente la sua voce risentita dal microfono: una frase corta (fino a 4 parole) fatta solo di parole sue,
    /// oppure una piu' lunga in cui almeno meta' delle parole lunghe (e almeno due) sono sue, anche capite male.</summary>
    public static bool SomigliaAllaSuaVoce(string testo, string? staDicendo)
    {
        if (string.IsNullOrEmpty(staDicendo)) return false;
        var sue = new HashSet<string>(Parole(staDicendo));
        var tutte = Parole(testo).ToList();
        var lunghe = tutte.Where(w => w.Length >= 4).ToList();
        int n = lunghe.Count(w => SuaLarga(w, sue));
        if (tutte.Count <= 4) return n >= 1 && n == lunghe.Count;
        return n >= 2 && n * 2 >= lunghe.Count;
    }

    /// <summary>Rumore che il riconoscimento "inventa" (TV, colpi di tosse, musica): un mugugno ("eh", "mh"), una scritta tra
    /// parentesi ("[Musica]"), le frasi tipiche che scrive sul silenzio ("Thank you.", "Grazie a tutti.", "Amen.", "Mamma mia.").</summary>
    public static bool Rumore(string testo)
    {
        var t = testo.Trim();
        if (Regex.IsMatch(t, @"^[\[\(\*♪].*[\]\)\*♪]\W*$") || t.Contains('♪')) return true;
        var p = Parole(t).ToList();
        if (p.Count == 0) return true;
        if (p.All(w => Regex.IsMatch(w, @"^(e+h+|ehm+|m+h*|mh+m*|h+m+|u+h+m*|a+h+|o+h+|uff+a?|bah|mhm|pff+|ssh+|sh+)$"))) return true;
        return Regex.IsMatch(string.Join(" ", p), @"^(thank you( very much| so much)?|thanks( for watching)?|bye( bye)?|you|okay bye|grazie a tutti|grazie per (la attenzione|la visione|la ascolto|aver guardato.*)|sottotitoli.*|mamma mia|amen|musica|applausi|risate)$");
    }

    /// <summary>La frase e' fatta SOLO di parole che lui ha appena detto (proprio quelle, anche una sola e corta: "ok", "no", "ora").</summary>
    public static bool SoloParoleSue(string frase, string? sua)
    {
        if (string.IsNullOrWhiteSpace(sua)) return false;
        var sue = new HashSet<string>(Parole(sua).Select(Canonica));
        var mie = Parole(Interprete.SenzaAttivazione(frase)).Select(Canonica).ToList();
        return mie.Count > 0 && mie.All(sue.Contains);
    }

    /// <summary>La frase (almeno 2 parole) e' fatta solo di parole sue ma NON di fila ("mail serve" da "Ecco la mail. Ti serve altro?",
    /// "al gennaio" da "...al 3 gennaio, giusto?"): e' la sua voce risentita con delle parole perse, non una richiesta nuova.</summary>
    public static bool ParoleSueSparse(string frase, string? sua)
        => Parole(Interprete.SenzaAttivazione(frase)).Count() >= 2 && SoloParoleSue(frase, sua);

    /// <summary>La frase e' TUTTA la sua ultima frase, dall'inizio alla fine, anche attaccata o un po' storpiata
    /// ("che appuntamen e" dopo "Che appuntamento e'?"): nessuno risponde ripetendo la domanda intera.</summary>
    public static bool TuttaSua(string frase, string? sua)
    {
        if (string.IsNullOrWhiteSpace(sua)) return false;
        static string L(string t) => Regex.Replace(Testo.Normalizza(t), "[^a-z0-9]", "");
        var a = L(Interprete.SenzaAttivazione(frase)); var b = L(sua);
        if (a.Length < 8 || b.Length < 8) return false;
        int max = Math.Max(1, b.Length / 6);
        if (Math.Abs(a.Length - b.Length) > max) return false;
        // i numeri devono essere proprio quelli
        if (Regex.Replace(a, "[^0-9]", "") != Regex.Replace(b, "[^0-9]", "")) return false;
        return Distanza(a, b) <= max;
    }

    /// <summary>Quasi tutte le parole (almeno 3, e almeno 4 su 5) sono sue, anche senza l'inizio ("rima" per "prima", "artella" per
    /// "cartella") o capite un po' male: e' la sua frase risentita con qualche parola persa, non piu' un pezzo "di fila".</summary>
    public static bool QuasiTuttaSua(string frase, string? sua)
    {
        if (string.IsNullOrWhiteSpace(sua)) return false;
        var sue = new HashSet<string>(Parole(sua).Select(Canonica));
        var mie = Parole(Interprete.SenzaAttivazione(frase)).Select(Canonica).ToList();
        if (mie.Count < 3) return false;
        bool Mia(string w) => sue.Contains(w) || Sua(w, sue)
            || w.Length >= 3 && sue.Any(x => x.Length > w.Length && x.Length - w.Length <= 2 && (x.EndsWith(w) || x.StartsWith(w)));
        return mie.Count(Mia) * 5 >= mie.Count * 4;
    }

    public static IEnumerable<string> Parole(string t) => Regex.Matches(Testo.Normalizza(t), @"[a-z0-9]+").Select(m => m.Value);

    /// <summary>Le parole dette dal papa' dopo l'eco: si tolgono le parole iniziali che sono di Ghiotto
    /// ("...la visita al dentista ti serve altro fammi vedere le mail" -> "fammi vedere le mail").</summary>
    public static string Coda(string testo, string? staDicendo)
    {
        var sue = new HashSet<string>(Parole(staDicendo ?? "")) { "ehi", "ghiotto", "e" };
        var p = Parole(testo).ToList();
        int i = 0;
        while (i < p.Count && Sua(p[i], sue)) i++;
        return string.Join(" ", p.Skip(i));
    }

    static readonly string[] Numeri = { "zero", "uno", "due", "tre", "quattro", "cinque", "sei", "sette", "otto", "nove", "dieci",
        "undici", "dodici", "tredici", "quattordici", "quindici", "sedici", "diciassette", "diciotto", "diciannove", "venti" };

    /// <summary>La forma "di confronto" di una parola: i numeri in cifre, "ai" -> "hai", "e'" -> "e".</summary>
    public static string Canonica(string w)
    {
        int k = Array.IndexOf(Numeri, w);
        if (k >= 0) return k.ToString();
        return w switch { "ai" => "hai", "a" => "ha", "o" => "ho", _ => w };
    }

    static bool SuaEsatta(string w, HashSet<string> sue)
    {
        if (sue.Contains(w)) return true;
        if (w.Length >= 2 && (w.StartsWith('h') ? sue.Contains(w[1..]) : sue.Contains("h" + w))) return true;
        int k = Array.IndexOf(Numeri, w);
        if (k >= 0 && sue.Contains(k.ToString())) return true;
        return int.TryParse(w, out var n) && n >= 0 && n < Numeri.Length && sue.Contains(Numeri[n]);
    }

    /// <summary>La parola e' di Ghiotto anche se il riconoscimento l'ha capita un po' male
    /// ("ai" per "hai", "due" per "2", "impeni" per "impegni").</summary>
    public static bool Sua(string w, HashSet<string> sue)
    {
        if (sue.Contains(w)) return true;
        if (w.StartsWith('h') ? sue.Contains(w[1..]) : sue.Contains("h" + w)) return true;
        int k = Array.IndexOf(Numeri, w);
        if (k >= 0 && sue.Contains(k.ToString())) return true;
        if (int.TryParse(w, out var n) && n >= 0 && n < Numeri.Length && sue.Contains(Numeri[n])) return true;
        if (w.Length < 4) return false;
        int max = w.Length >= 7 ? 2 : 1;
        foreach (var x in sue)
            if (Math.Abs(x.Length - w.Length) <= max && x[0] == w[0] && Distanza(x, w) <= max) return true;
        return false;
    }

    /// <summary>L'inizio della frase puo' essere la fine di quello che Ghiotto ha appena detto, storpiata parola per parola
    /// ("Ti serve altro?" sentito "ti sei morto", "Dimmi!" sentito "di me"): si confronta come SUONA, non le parole.
    /// Ritorna i resti possibili (frase senza quel pezzo), dal piu' probabile; vuoto se niente somiglia.</summary>
    public static List<string> TogliInizioSuo(string testo, string? detto)
    {
        var p = Parole(testo).ToList();
        var d = Parole(detto ?? "").ToList();
        var trovati = new List<(double voto, int k)>();
        if (p.Count < 2 || d.Count == 0) return new();
        for (int k = p.Count - 1; k >= 1; k--)
        {
            var a = Suono(string.Concat(p.Take(k)));
            if (a.Length < 3) continue;
            double meglio = 9;
            for (int m = 1; m <= Math.Min(5, d.Count); m++)
            {
                var b = Suono(string.Concat(d.Skip(d.Count - m)));
                if (Math.Abs(a.Length - b.Length) > b.Length / 2 + 1) continue;
                int dist = Distanza(a, b);
                if (dist <= Math.Max(1, (int)(b.Length * 0.5))) meglio = Math.Min(meglio, (double)dist / b.Length);
            }
            if (meglio < 9) trovati.Add((meglio, k));
        }
        return trovati.OrderBy(x => x.voto).ThenByDescending(x => x.k).Select(x => string.Join(" ", p.Skip(x.k))).ToList();
    }

    /// <summary>Due parole (o pezzi di frase) suonano quasi uguali? ("tu mano" ~ "domani", "dime" ~ "dimmi")</summary>
    public static bool SuonaCome(string a, string b, double quanto = 0.34)
    {
        var x = Suono(Regex.Replace(Testo.Normalizza(a), "[^a-z]", "")); var y = Suono(Regex.Replace(Testo.Normalizza(b), "[^a-z]", ""));
        if (x.Length < 3 || y.Length < 3) return x == y;
        return Distanza(x, y) <= Math.Max(1, (int)(y.Length * quanto));
    }

    /// <summary>Le lettere come suonano, piu' o meno: niente h, doppie semplici, suoni vicini uguali (r/l, b/v, d/t, c/g/k, z/s).</summary>
    static string Suono(string w)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var c0 in w)
        {
            if (c0 == 'h') continue;
            var c = c0 switch { 'l' => 'r', 'v' => 'b', 'd' => 't', 'g' or 'k' or 'q' => 'c', 'z' => 's', 'y' or 'j' => 'i', 'w' => 'u', _ => c0 };
            if (sb.Length > 0 && sb[^1] == c) continue;
            sb.Append(c);
        }
        return sb.ToString();
    }

    static int Distanza(string a, string b)
    {
        var d = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) d[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            int prec = d[0]; d[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int t = d[j];
                d[j] = Math.Min(Math.Min(d[j] + 1, d[j - 1] + 1), prec + (a[i - 1] == b[j - 1] ? 0 : 1));
                prec = t;
            }
        }
        return d[b.Length];
    }

    /// <summary>Comandi che si possono dare mentre Ghiotto parla: smette e fa quello.
    /// Mai "aggiungi" o "segna" (con dentro la sua eco si creerebbero appuntamenti sbagliati).</summary>
    public static readonly Tipo[] Sicuri = { Tipo.ImpegniDelGiorno, Tipo.CercaMail, Tipo.ChiedeOra, Tipo.Nasconditi, Tipo.Ricompari, Tipo.Dormi, Tipo.CancellaAppuntamento };

    /// <summary>Una richiesta vera ("dimmi gli appuntamenti di domani", "cancellali"), non un pezzo della sua eco.
    /// Si guarda SOLO quello che resta dopo la sua voce. Ritorna la frase da eseguire o null.</summary>
    public static string? Richiesta(string testo, string? staDicendo, DateTime ora)
    {
        var coda = Coda(testo, staDicendo);
        var n = coda.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        if (n == 0) return null;
        // quasi tutte parole sue (capite un po' male): e' la sua eco, non il papa'
        var sue = new HashSet<string>(Parole(staDicendo ?? "")) { "ehi", "ghiotto", "e" };
        var pc = coda.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (n >= 2 && pc.Count(w => SuaLarga(w, sue)) * 10 >= n * 6) return null;
        var t = Interprete.Capisci(coda, ora).Tipo;
        if (Array.IndexOf(Sicuri, t) < 0) return null;
        // una parola sola vale solo se e' un comando che lui non dice mai ("cancellali", "nasconditi")
        if (n < 2 && !Regex.IsMatch(coda, @"^(cancell|elimin|togli|lev|nascond|sparisc|ricompar|riappar)\w*$")) return null;
        return coda;
    }

    /// <summary>La frase, a lettere unite, e' un pezzo DI FILA di quello che lui ha appena detto (anche un po' storpiato:
    /// "ho capito melo ripeti", "quando cevi andare", "den tro"). Le parole sparse riusate dal papa' non lo sono.</summary>
    public static bool PezzoSuo(string frase, string? sua)
    {
        if (string.IsNullOrWhiteSpace(sua)) return false;
        static string L(string t) => Regex.Replace(Testo.Normalizza(t), "[^a-z0-9]", "");
        var a = L(Interprete.SenzaAttivazione(frase)); var b = L(sua);
        if (a.Length < 4 || a.Length > b.Length + 2) return false;
        int max = a.Length / 6;
        var prima = new int[a.Length + 1]; var ora = new int[a.Length + 1];
        for (int i = 0; i <= a.Length; i++) prima[i] = i;
        int meglio = prima[a.Length];
        for (int j = 1; j <= b.Length; j++)
        {
            ora[0] = 0;
            for (int i = 1; i <= a.Length; i++)
            {   // i numeri devono essere proprio quelli ("alle 11" non e' un pezzo di "alle 10")
                int ca = char.IsDigit(a[i - 1]) ? 10 : 1, cb = char.IsDigit(b[j - 1]) ? 10 : 1;
                ora[i] = Math.Min(prima[i - 1] + (a[i - 1] == b[j - 1] ? 0 : Math.Max(ca, cb)), Math.Min(prima[i] + cb, ora[i - 1] + ca));
            }
            meglio = Math.Min(meglio, ora[a.Length]);
            (prima, ora) = (ora, prima);
        }
        return meglio <= max;
    }

    /// <summary>La frase (almeno 3 parole) e' la CODA di quello che lui ha appena detto, fino alla sua ultima parola, anche con le
    /// parole attaccate o un po' storpiate ("deviandare dalnotaio giusto" dopo "...devi andare dal notaio: giusto?"): e' la fine
    /// della sua voce risentita, non una risposta. "giusto", "si' giusto", "giusto il 3 gennaio" non sono la sua coda.</summary>
    public static bool CodaSua(string frase, string? sua)
    {
        if (string.IsNullOrWhiteSpace(sua)) return false;
        static string L(string t) => Regex.Replace(Testo.Normalizza(t), "[^a-z0-9]", "");
        if (Parole(Interprete.SenzaAttivazione(frase)).Count() < 3) return false;
        var a = L(Interprete.SenzaAttivazione(frase));
        if (a.Length < 8) return false;
        int max = Math.Max(1, a.Length / 8);
        // la coda comincia all'inizio di una sua parola ("si' le ultime" dopo "...dimmi le ultime" NON e' la coda: quel "si'" e' del papa')
        var sue = Parole(sua).ToList();
        for (int m = 2; m <= sue.Count; m++)
        {
            var fine = string.Concat(sue.Skip(sue.Count - m));
            if (fine.Length > a.Length + max) break;
            if (fine.Length < a.Length - max) continue;
            // i numeri devono essere proprio quelli ("alle 11 giusto" non e' la coda di "... alle 10: giusto?")
            if (Regex.Replace(a, "[^0-9]", "") != Regex.Replace(fine, "[^0-9]", "")) continue;
            if (Distanza(a, fine) <= max) return true;
        }
        return false;
    }
}
