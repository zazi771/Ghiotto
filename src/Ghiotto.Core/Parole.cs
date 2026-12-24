using System.Text.RegularExpressions;

namespace Ghiotto.Core;

/// <summary>Le parole italiane piu' usate (circa 49.000, in ordine di frequenza): servono a capire se una parola scritta
/// esiste o se e' un errore di battitura ("dentsta"), e in quel caso a proporre quella giusta ("dentista").</summary>
public static class Parole
{
    static readonly HashSet<string> proponibili = new();
    static readonly Lazy<(Dictionary<string, int> posto, string[] lista)> dati = new(() =>
    {
        var posto = new Dictionary<string, int>(60000);
        var lista = new List<string>(50000);
        using var s = typeof(Parole).Assembly.GetManifestResourceStream("parole_it.txt");
        if (s != null)
        {
            using var r = new StreamReader(s);
            while (r.ReadLine() is { } riga)
            {
                if (riga.Length == 0 || riga[0] == '#') continue;
                var buona = riga[0] == '+';
                if (buona) riga = riga[1..];
                lista.Add(riga);
                if (posto.TryAdd(Testo.SenzaAccenti(riga), lista.Count - 1) && buona) proponibili.Add(Testo.SenzaAccenti(riga));
            }
        }
        // parole da appuntamento che nei film si sentono poco
        foreach (var w in Altre) { if (posto.TryAdd(w, 9000)) lista.Add(w); proponibili.Add(w); }
        return (posto, lista.ToArray());
    });

    static readonly string[] Altre =
    {
        "otorino", "urologo", "ortopedico", "reumatologo", "diabetologo", "geriatra", "fisiatra", "angiologo", "nefrologo", "pneumologo",
        "endocrinologo", "gastroenterologo", "ematologo", "allergologo", "logopedista", "osteopata", "igienista", "ortottista", "audiometria",
        "ecocardiogramma", "elettrocardiogramma", "ecodoppler", "holter", "moc", "gastroscopia", "colonscopia", "mammografia", "spirometria",
        "patronato", "caf", "inps", "asl", "cup", "tari", "imu", "isee", "frantoio", "revisione", "tagliando", "gommista", "carrozziere",
        "elettrauto", "caldaista", "idraulico", "antennista", "podologo", "pedicure", "manicure", "estetista", "barbiere", "geometra", "notaio",
        "amministratore", "condominio", "confraternita", "prelievo", "emocromo", "vaccino", "richiamo", "medicazione", "fisioterapista",
    };

    /// <summary>Altre parole vere, meno usate (dal dizionario): si riconoscono ma non si propongono.</summary>
    static readonly Lazy<HashSet<string>> vere = new(() =>
    {
        var h = new HashSet<string>();
        using var s = typeof(Parole).Assembly.GetManifestResourceStream("parole_vere_it.txt");
        if (s != null)
        {
            using var r = new StreamReader(s);
            while (r.ReadLine() is { } riga) if (riga.Length > 0 && riga[0] != '#') h.Add(riga);
        }
        return h;
    });

    static bool Esiste(string w)
    {
        if (dati.Value.posto.ContainsKey(w) || vere.Value.Contains(w)) return true;
        // il dizionario ha "oculistico": valgono anche "oculistica", "oculistici", "oculistiche"
        if (w.Length < 5) return false;
        var radice = w.EndsWith("che") || w.EndsWith("ghe") ? w[..^2] : w.EndsWith("chi") || w.EndsWith("ghi") ? w[..^2] : w[..^1];
        // "cinquant" (cinquant'anni), "dosaggi" (dosaggio), "itinerari" (itinerario)
        if (w.EndsWith("ant") || w.EndsWith("ent") || dati.Value.posto.ContainsKey(w + "o") || vere.Value.Contains(w + "o") || dati.Value.posto.ContainsKey(w + "a")) return true;
        foreach (var fine in new[] { "o", "a", "e", "i", "are", "ere", "ire" })
            if (dati.Value.posto.ContainsKey(radice + fine) || vere.Value.Contains(radice + fine)) return true;
        // i verbi coniugati ("regalavo", "restituiscono", "firmai"): il dizionario ha solo "regalare", "restituire", "firmare"
        var mv = FineVerbo.Match(w);
        if (mv.Success && mv.Index >= 2)
            foreach (var fine in new[] { "are", "ere", "ire", "arsi", "ersi", "irsi" })
                if (dati.Value.posto.ContainsKey(w[..mv.Index] + fine) || vere.Value.Contains(w[..mv.Index] + fine)) return true;
        // "ciambellone", "casetta", "lettino", "velocemente": parola vera con una coda
        var mc = Regex.Match(w, @"(one|oni|ona|ino|ina|ini|ine|etto|etta|etti|ette|ello|ella|elli|elle|uccio|uccia|accio|accia|issimo|issima|issimi|issime|mente|ale|ali|ico|ica|ici|iche|oso|osa|osi|ose|ista|isti|iste|zione|zioni|tore|tori|trice)$");
        if (mc.Success && mc.Index >= 4)
            foreach (var fine in new[] { "o", "a", "e", "i", "", "io", "ia" })
                if (dati.Value.posto.ContainsKey(w[..mc.Index] + fine) || vere.Value.Contains(w[..mc.Index] + fine)) return true;
        return false;
    }

    static readonly Regex FineVerbo = new(@"(isc[oi]|isce|iscono|iamo|iate|[aei]te|[aeo]no|[aei]v[oi]|[aei]va|[aei]vamo|[aei]vate|[aei]vano|ai|asti|ammo|aste|arono|ei|esti|emmo|este|erono|ii|isti|immo|iste|irono|[aei]r[oò]|[aei]rai|[aei]ra|[aei]remo|[aei]rete|[aei]ranno|[aei]rei|[aei]resti|[aei]rebbe|[aei]remmo|[aei]reste|[aei]rebbero|[ae]ndo|at[oaie]|ut[oaie]|it[oaie]|ass[ie]|ess[ie]|iss[ie]|[aei]rl[oaie]|[aei]rmi|[aei]rti|[aei]rci|[aei]rvi|[aei]rne|[oaei])$");

    /// <summary>La parola (minuscola, senza accenti) e' tra quelle conosciute.</summary>
    public static bool Conosciuta(string parola) => Esiste(Testo.SenzaAccenti(parola.ToLowerInvariant()));

    /// <summary>La parola, cosi' com'e' scritta, e' tra quelle italiane piu' usate (senza desinenze indovinate).</summary>
    public static bool Comune(string parola) => dati.Value.posto.ContainsKey(Testo.SenzaAccenti(parola.ToLowerInvariant()));

    /// <summary>Il posto della parola tra le piu' usate (0 = la piu' usata); -1 se non c'e'.</summary>
    public static int Posto(string parola) => dati.Value.posto.TryGetValue(Testo.SenzaAccenti(parola.ToLowerInvariant()), out var posto) ? posto : -1;

    /// <summary>Se la parola non esiste ma somiglia molto a una parola comune, quella parola; altrimenti null.</summary>
    public static string? Suggerisci(string parola)
    {
        var w = Testo.SenzaAccenti(parola.ToLowerInvariant());
        if (w.Length < 5 || !Regex.IsMatch(w, @"^[a-z]+$") || Esiste(w)) return null;
        // l'errore piu' comune in italiano: una doppia dimenticata ("vacino", "genaio", "risoto")
        for (int i = 0; i < w.Length; i++)
        {
            var doppia = w[..(i + 1)] + w[i] + w[(i + 1)..];
            if (proponibili.Contains(doppia) && dati.Value.posto.TryGetValue(doppia, out var pd)) return dati.Value.lista[pd] is var trovata && Testo.SenzaAccenti(trovata) == doppia ? trovata : doppia;
        }
        var soglia = w.Length >= 12 ? 2 : 1;
        string? migliore = null; int dMin = int.MaxValue, postoMin = int.MaxValue;
        foreach (var (v, posto) in dati.Value.posto)
        {
            if (posto >= 40000 || Math.Abs(v.Length - w.Length) > soglia || v.Length < 4 || !proponibili.Contains(v)) continue;
            // quasi sempre la prima lettera e' giusta: si risparmia tempo e si evitano proposte strane
            if (v[0] != w[0] && !(v.Length > 1 && w.Length > 1 && v[0] == w[1] && v[1] == w[0])) continue;
            var d = Correzioni.Distanza(w, v);
            if (d > soglia) continue;
            if (d < dMin || (d == dMin && posto < postoMin)) { dMin = d; postoMin = posto; migliore = dati.Value.lista[posto < dati.Value.lista.Length && Testo.SenzaAccenti(dati.Value.lista[posto]) == v ? posto : Array.FindIndex(dati.Value.lista, x => Testo.SenzaAccenti(x) == v)]; }
        }
        return migliore;
    }

    /// <summary>La prima parola sbagliata di un titolo ("visita dal dentsta") e quella giusta da proporre.</summary>
    public static (string sbagliata, string giusta)? SuggerisciInFrase(string frase)
    {
        foreach (Match m in Regex.Matches(frase, @"\p{L}+"))
        {
            // un nome proprio (Maiuscola) non si tocca
            if (char.IsUpper(m.Value[0])) continue;
            if (Suggerisci(m.Value) is { } g) return (m.Value, g);
        }
        return null;
    }
}
