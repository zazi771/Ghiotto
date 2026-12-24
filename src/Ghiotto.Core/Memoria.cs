using System.Text.RegularExpressions;

namespace Ghiotto.Core;

public sealed record Ricordo(string Testo, DateTime Data, string Tipo, double Punteggio, object? Origine = null);

/// <summary>
/// Cerca nel passato (appuntamenti passati, note, mail) per significato:
/// "quando ho venduto l'auto?" trova "venduta la macchina".
/// Radici delle parole + sinonimi; niente servizi esterni.
/// </summary>
public static class Memoria
{
    static readonly HashSet<string> Vuote = new(
        ("il lo la i gli le un uno una di a da in con su per tra fra e o ma che chi cosa quando come dove perche " +
         "ho hai ha abbiamo avete hanno sono sei e siamo siete stato stata stati andato andata fatto fatta ultima ultimo volta volte " +
         "mio mia miei mie tuo tua suo sua del della dei delle dal dalla dai dalle al alla ai alle nel nella nei nelle sul sulla " +
         "quante quanti quanto ci mi ti si ne non piu gia ancora anche poi oggi ieri domani ghiotto gatto mai").Split(' '));

    // gruppi di sinonimi: la prima parola e' quella "canonica"
    static readonly string[][] Sinonimi =
    {
        new[] { "auto", "macchina", "automobile", "vettura", "panda", "fiat" },
        new[] { "vend", "ced", "vendit" },
        new[] { "compr", "acquist", "pres" },
        new[] { "medic", "dottor", "dottoress", "medico" },
        new[] { "visit", "control", "appuntament" },
        new[] { "dentist", "dent", "odontoiatr" },
        new[] { "cardiolog", "cuor", "elettrocardiogramm", "ecg" },
        new[] { "ocul", "occh", "oculist", "vist" },
        new[] { "anali", "prelie", "sangu", "esam" },
        new[] { "tac", "risonanz", "radiograf", "lastr", "ecograf" },
        new[] { "referto", "refert", "risultat", "esit" },
        new[] { "farmac", "medicin", "ricett", "pastigl" },
        new[] { "bollett", "bollo", "pag", "tass", "f24" },
        new[] { "banc", "post", "pension" },
        new[] { "barbier", "parrucchier", "capell" },
        new[] { "cas", "appartament" },
        new[] { "figli", "figlio", "figlia" },
    };
    static readonly Dictionary<string, string> Canonica = Crea();
    static Dictionary<string, string> Crea()
    {
        var d = new Dictionary<string, string>();
        foreach (var g in Sinonimi) foreach (var w in g) d[w] = g[0];
        return d;
    }

    static readonly string[] Suffissi =
        { "amento", "imento", "azione", "ndosi", "ando", "endo", "ato", "ata", "ati", "ate", "uto", "uta", "uti", "ute", "ito", "ita", "iti", "ite",
          "are", "ere", "ire", "ava", "eva", "iva", "ai", "ei", "o", "a", "i", "e" };

    public static string Radice(string w)
    {
        if (w.Length <= 3) return w;
        foreach (var s in Suffissi)
            if (w.EndsWith(s) && w.Length - s.Length >= 3) { w = w[..^s.Length]; break; }
        return w;
    }

    /// <summary>Parola -> concetto (radice, poi sinonimo canonico se c'e').</summary>
    public static string Concetto(string w)
    {
        if (Canonica.TryGetValue(w, out var c)) return c;
        var r = Radice(w);
        if (Canonica.TryGetValue(r, out c)) return c;
        foreach (var (k, v) in Canonica) if (k.Length >= 4 && r.StartsWith(k)) return v;
        return r;
    }

    public static HashSet<string> Concetti(string testo) =>
        Regex.Split(Testo.Normalizza(testo), @"[^a-z0-9]+").Where(w => w.Length > 1 && !Vuote.Contains(w)).Select(Concetto).ToHashSet();

    public static double Somiglianza(HashSet<string> domanda, HashSet<string> ricordo)
    {
        if (domanda.Count == 0) return 0;
        int ok = domanda.Count(ricordo.Contains);
        return (double)ok / domanda.Count;
    }

    /// <summary>Cerca tra i ricordi; restituisce i migliori (punteggio &gt;= soglia), dal piu' pertinente e recente.</summary>
    public static List<Ricordo> Cerca(string domanda, IEnumerable<Ricordo> ricordi, double soglia = 0.5)
    {
        var q = Concetti(domanda);
        return ricordi.Select(r => r with { Punteggio = Somiglianza(q, Concetti(r.Testo)) })
                      .Where(r => r.Punteggio >= soglia)
                      .OrderByDescending(r => Math.Round(r.Punteggio, 2)).ThenByDescending(r => r.Data).ToList();
    }

    /// <summary>Tutto il passato conosciuto: appuntamenti gia' avvenuti e note.</summary>
    public static IEnumerable<Ricordo> DaArchivio(Archivio a, DateTime ora) =>
        a.Tutti().Where(x => x.Inizio <= ora).Select(x => new Ricordo(x.Titolo, x.Inizio, "appuntamento", 0, x))
         .Concat(a.Note().Select(n => new Ricordo(n.Testo, n.Data, "nota", 0, n)));
}
