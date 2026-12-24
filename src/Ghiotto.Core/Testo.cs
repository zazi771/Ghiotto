using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Ghiotto.Core;

/// <summary>Normalizzazione del testo italiano e numeri scritti a parole.</summary>
public static class Testo
{
    /// <summary>minuscolo, senza accenti, apostrofi sciolti ("all'una" -> "alle una"), spazi singoli.</summary>
    public static string Normalizza(string s)
    {
        s = s.ToLowerInvariant().Replace('’', '\'').Replace('`', '\'');
        s = Regex.Replace(s, @"\ball'", "alle ");
        s = Regex.Replace(s, @"\bdall'", "dalle ");
        s = Regex.Replace(s, @"\bdell'", "delle ");
        s = Regex.Replace(s, @"\bnell'", "nelle ");
        s = Regex.Replace(s, @"\bun'", "una ");
        s = Regex.Replace(s, @"\bd'", "di ");
        s = Regex.Replace(s, @"\bc'", "ci ");
        s = Regex.Replace(s, @"\bquand'", "quando ");
        s = Regex.Replace(s, @"\bl'", "la ");
        // "m'hai detto", "t'ho scritto", "s'e' rotto", "me n'ero dimenticato": come "l'" e "c'"
        s = Regex.Replace(s, @"\bm'", "mi "); s = Regex.Replace(s, @"\bt'", "ti "); s = Regex.Replace(s, @"\bs'", "si ");
        s = Regex.Replace(s, @"\bn'", "ne "); s = Regex.Replace(s, @"\bv'", "vi ");
        s = Regex.Replace(s, @"\bmezz'ora\b", "mezzora");
        s = Regex.Replace(s, @"\bmezz\s+ora\b", "mezzora");
        s = SenzaAccenti(s);
        s = Regex.Replace(s, @"[!?;,""«»()]", " ");
        // "all'una" detto in fretta: il riconoscimento scrive "all una", "alluna", "allune" o perde l'una ("alle e mezza")
        s = Regex.Replace(s, @"\b(?:all una|alluna|allune|all uno|alla una|la una|verso la una|per la una)\b", "alle una");
        s = Regex.Replace(s, @"\b(?:alle|all|a) e (mezza|mezzo|un quarto|quaranta ?cinque|trenta|quindici)\b", "alle una e $1");
        s = Regex.Replace(s, @"\be mezzo\b", "e mezza");
        // anni detti a parole: "duemilaventicinque", "duemila venticinque" -> 2025
        s = Regex.Replace(s, @"\bduemila ?(" + string.Join("|", AnniParole.Keys.OrderByDescending(k => k.Length)) + @")?\b",
                          m => (2000 + (m.Groups[1].Success ? AnniParole[m.Groups[1].Value] : 0)).ToString());
        s = Regex.Replace(s, @"\.(?!\d)", " ");          // punto finale si', "10.30" no
        s = Regex.Replace(s, @"\s+", " ").Trim();
        return s;
    }

    static readonly Dictionary<string, int> AnniParole = new()
    {
        ["uno"] = 1, ["due"] = 2, ["tre"] = 3, ["quattro"] = 4, ["cinque"] = 5, ["sei"] = 6, ["sette"] = 7, ["otto"] = 8, ["nove"] = 9,
        ["dieci"] = 10, ["undici"] = 11, ["dodici"] = 12, ["tredici"] = 13, ["quattordici"] = 14, ["quindici"] = 15, ["sedici"] = 16,
        ["diciassette"] = 17, ["diciotto"] = 18, ["diciannove"] = 19, ["venti"] = 20, ["ventuno"] = 21, ["ventidue"] = 22,
        ["ventitre"] = 23, ["ventiquattro"] = 24, ["venticinque"] = 25, ["ventisei"] = 26, ["ventisette"] = 27, ["ventotto"] = 28,
        ["ventinove"] = 29, ["trenta"] = 30,
    };

    public static string SenzaAccenti(string s)
    {
        var d = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length);
        foreach (var c in d)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    static readonly Dictionary<string, int> Unita = new()
    {
        ["zero"] = 0, ["un"] = 1, ["uno"] = 1, ["una"] = 1, ["due"] = 2, ["tre"] = 3, ["quattro"] = 4, ["cinque"] = 5,
        ["sei"] = 6, ["sette"] = 7, ["otto"] = 8, ["nove"] = 9, ["dieci"] = 10, ["undici"] = 11, ["dodici"] = 12,
        ["tredici"] = 13, ["quattordici"] = 14, ["quindici"] = 15, ["sedici"] = 16, ["diciassette"] = 17,
        ["diciotto"] = 18, ["diciannove"] = 19,
    };
    static readonly (string, int)[] Decine = { ("venti", 20), ("trenta", 30), ("quaranta", 40), ("cinquanta", 50) };

    /// <summary>"diciotto" -> 18, "ventitre" -> 23, "trentuno" -> 31, "15" -> 15. null se non e' un numero.</summary>
    public static int? Numero(string w)
    {
        if (int.TryParse(w, out var n)) return n;
        if (Unita.TryGetValue(w, out n)) return n;
        foreach (var (pref, val) in Decine)
        {
            var radice = pref[..^1];                                     // "vent", "trent", ...
            if (w == pref) return val;
            if (!w.StartsWith(radice)) continue;
            var resto = w[radice.Length..];
            if (resto.Length > 0 && (resto[0] == 'u' || resto[0] == 'o')) { if (Unita.TryGetValue(resto, out var u)) return val + u; }
            else if (resto.Length > 1) { resto = resto[1..]; if (Unita.TryGetValue(resto, out var u) && u < 10) return val + u; }
        }
        return null;
    }

    public static readonly string[] Mesi =
        { "gennaio", "febbraio", "marzo", "aprile", "maggio", "giugno", "luglio", "agosto", "settembre", "ottobre", "novembre", "dicembre" };
    public static readonly string[] Giorni = { "domenica", "lunedi", "martedi", "mercoledi", "giovedi", "venerdi", "sabato" };

    public static readonly CultureInfo It = CultureInfo.GetCultureInfo("it-IT");

    /// <summary>"giovedì 18 dicembre alle 10" (per leggere a voce).</summary>
    public static string DataParlata(DateTime d, bool conOra = true)
    {
        var s = $"{It.DateTimeFormat.GetDayName(d.DayOfWeek)} {d.Day} {It.DateTimeFormat.GetMonthName(d.Month)}";
        if (!conOra) return s;
        var ora = d.Hour == 1 ? "all'una" : d.Hour == 0 ? "a mezzanotte" : d.Hour == 12 && d.Minute == 0 ? "a mezzogiorno" : $"alle {d.Hour}";
        if (d.Hour == 12 && d.Minute == 0) return $"{s} {ora}";
        return d.Minute switch
        {
            0 => $"{s} {ora}",
            15 => $"{s} {ora} e un quarto",
            30 => $"{s} {ora} e mezza",
            _ => $"{s} {ora} e {d.Minute}",
        };
    }

    /// <summary>Quante lettere bisogna cambiare per passare da una parola all'altra (Levenshtein).</summary>
    public static int Distanza(string a, string b)
    {
        var d = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) d[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            int prec = d[0]; d[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int tmp = d[j];
                d[j] = Math.Min(Math.Min(d[j] + 1, d[j - 1] + 1), prec + (a[i - 1] == b[j - 1] ? 0 : 1));
                prec = tmp;
            }
        }
        return d[b.Length];
    }

    public static string DurataParlata(TimeSpan t)
    {
        if (t.TotalMinutes == 1) return "un minuto";
        if (t.TotalMinutes == 30) return "mezz'ora";
        if (t.TotalMinutes == 60) return "un'ora";
        if (t.TotalMinutes % 60 == 0) return $"{(int)t.TotalHours} ore";
        if (t.TotalMinutes == 90) return "un'ora e mezza";
        return $"{(int)t.TotalMinutes} minuti";
    }
}

/// <summary>Prepara il testo per la sintesi vocale: i numeri in cifre diventano parole ("17" -> "diciassette").</summary>
public static class PerVoce
{
    static readonly string[] U = { "zero", "uno", "due", "tre", "quattro", "cinque", "sei", "sette", "otto", "nove", "dieci",
        "undici", "dodici", "tredici", "quattordici", "quindici", "sedici", "diciassette", "diciotto", "diciannove" };
    static readonly string[] D = { "", "", "venti", "trenta", "quaranta", "cinquanta", "sessanta", "settanta", "ottanta", "novanta" };

    public static string InLettere(int n)
    {
        if (n < 0) return "meno " + InLettere(-n);
        if (n < 20) return U[n];
        if (n < 100)
        {
            var d = D[n / 10]; var u = n % 10;
            if (u == 0) return d;
            if (u == 1 || u == 8) d = d[..^1];             // ventuno, ventotto
            return d + (u == 3 ? "tré" : U[u]);
        }
        if (n < 1000)
        {
            var c = n / 100 == 1 ? "cento" : U[n / 100] + "cento"; var r = n % 100;
            if (r == 0) return c;
            if (r / 10 == 8) c = c[..^1];                   // centottanta
            return c + InLettere(r);
        }
        if (n < 1_000_000)
        {
            var m = n / 1000 == 1 ? "mille" : InLettere(n / 1000) + "mila"; var r = n % 1000;
            return r == 0 ? m : m + InLettere(r);
        }
        return n.ToString();
    }

    public static string Converti(string s)
    {
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\b(\d{1,2})[:.](\d{2})\b", m =>
        {
            var h = int.Parse(m.Groups[1].Value); var mi = int.Parse(m.Groups[2].Value);
            var hs = h == 1 ? "una" : InLettere(h);
            return mi == 0 ? hs : mi == 30 ? hs + " e mezza" : mi == 15 ? hs + " e un quarto" : hs + " e " + InLettere(mi);
        });
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\b\d{1,6}\b", m => InLettere(int.Parse(m.Value)));
        return s;
    }
}
