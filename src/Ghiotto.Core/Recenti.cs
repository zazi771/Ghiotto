using System.Globalization;
using System.Text;

namespace Ghiotto.Core;

/// <summary>Una cosa usata di recente: un programma o un file. Apri = quello che si lancia; Altro = un secondo nome (es. "vlc" per "VLC media player").</summary>
public sealed record CosaRecente(string Nome, string Apri, DateTime Quando, string Altro = "");

/// <summary>Il suggerimento mentre si scrive: "v" propone VLC se e' stato usato da poco; "vo" non lo propone piu'.</summary>
public static class Recenti
{
    static string Piatto(string s)
    {
        var sb = new StringBuilder();
        foreach (var c in s.ToLowerInvariant().Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString();
    }

    /// <summary>0 = non c'entra; 3 = il nome comincia cosi'; 2 = il secondo nome comincia cosi'; 1 = una parola del nome comincia cosi'.</summary>
    static int Voto(CosaRecente c, string scritto)
    {
        var n = Piatto(c.Nome);
        if (n.StartsWith(scritto, StringComparison.Ordinal)) return 3;
        if (c.Altro.Length > 0 && Piatto(c.Altro).StartsWith(scritto, StringComparison.Ordinal)) return 2;
        for (int i = 1; i < n.Length; i++)
            if (!char.IsLetterOrDigit(n[i - 1]) && char.IsLetterOrDigit(n[i]) && string.CompareOrdinal(n, i, scritto, 0, scritto.Length) == 0 && n.Length - i >= scritto.Length) return 1;
        return 0;
    }

    /// <summary>La cosa usata piu' di recente il cui nome comincia con quello che e' stato scritto fin qui (null se nessuna).</summary>
    public static CosaRecente? Suggerisci(IEnumerable<CosaRecente> cose, string scritto)
    {
        var s = Piatto(scritto.TrimStart());
        if (s.Length == 0 || !char.IsLetterOrDigit(s[0])) return null;
        CosaRecente? meglio = null; int votoMeglio = 0;
        foreach (var c in cose)
        {
            int v = Voto(c, s);
            if (v == 0) continue;
            if (v > votoMeglio || v == votoMeglio && c.Quando > meglio!.Quando) { meglio = c; votoMeglio = v; }
        }
        return meglio;
    }

    /// <summary>Le ultime cose usate che cominciano con quello che e' stato scritto: prima quelle il cui nome comincia cosi', poi le piu' recenti.</summary>
    public static List<CosaRecente> SuggerisciTante(IEnumerable<CosaRecente> cose, string scritto, int max = 5)
    {
        var s = Piatto(scritto.TrimStart());
        if (s.Length == 0 || !char.IsLetterOrDigit(s[0])) return new();
        return cose.Select(c => (c, v: Voto(c, s))).Where(x => x.v > 0)
            .OrderByDescending(x => x.v).ThenByDescending(x => x.c.Quando).Take(max).Select(x => x.c).ToList();
    }

    public static string Rot13(string s)
    {
        var a = s.ToCharArray();
        for (int i = 0; i < a.Length; i++)
        {
            char c = a[i];
            if (c is >= 'a' and <= 'z') a[i] = (char)('a' + (c - 'a' + 13) % 26);
            else if (c is >= 'A' and <= 'Z') a[i] = (char)('A' + (c - 'A' + 13) % 26);
        }
        return new string(a);
    }

    /// <summary>Quando e' stato usato l'ultima volta un programma, dal dato che Windows tiene nel registro (72 byte, la data sta al byte 60).</summary>
    public static DateTime? QuandoUsato(byte[]? dato)
    {
        if (dato == null || dato.Length < 68) return null;
        long ft = BitConverter.ToInt64(dato, 60);
        if (ft <= 0) return null;
        try { return DateTime.FromFileTimeUtc(ft).ToLocalTime(); } catch { return null; }
    }

    /// <summary>Tiene una sola voce per nome (la piu' recente) e butta quelle piu' vecchie di <paramref name="giorni"/> giorni.</summary>
    public static List<CosaRecente> Pulisci(IEnumerable<CosaRecente> cose, DateTime adesso, int giorni = 60)
    {
        var per = new Dictionary<string, CosaRecente>();
        foreach (var c in cose)
        {
            if (c.Nome.Trim().Length == 0 || c.Quando < adesso.AddDays(-giorni)) continue;
            var k = Piatto(c.Nome.Trim());
            if (!per.TryGetValue(k, out var v) || c.Quando > v.Quando) per[k] = c;
        }
        return per.Values.OrderByDescending(c => c.Quando).ToList();
    }
}
