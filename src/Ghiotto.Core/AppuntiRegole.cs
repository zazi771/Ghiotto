using System.Text.RegularExpressions;

namespace Ghiotto.Core;

/// <summary>Regole per gli appunti (le cose copiate): cosa NON va ricordato.</summary>
public static class AppuntiRegole
{
    /// <summary>Un testo copiato che sembra una password (una sola "parola" con lettere, numeri e simboli mescolati):
    /// non va tenuto negli appunti. Meglio scartare un codice in piu' che tenere una password.</summary>
    public static bool SembraPassword(string? testo)
    {
        var t = (testo ?? "").Trim();
        if (t.Length < 8 || t.Length > 64 || t.Any(char.IsWhiteSpace)) return false;
        // indirizzi internet, mail, percorsi di file, numeri (telefono, importi, date): non sono password
        if (Regex.IsMatch(t, @"^(https?://|www\.|ftp://|mailto:)", RegexOptions.IgnoreCase)) return false;
        if (Regex.IsMatch(t, @"^[\w.+-]+@[\w-]+(\.[\w-]+)+$")) return false;
        if (Regex.IsMatch(t, @"^([A-Za-z]:\\|\\\\|/|~/|\./)")) return false;
        if (Regex.IsMatch(t, @"^[\d\s.,:/+\-()€$%]+$")) return false;
        if (Regex.IsMatch(t, @"^[\w-]+(\.[\w-]+)*\.(it|com|org|net|eu|gov|edu|pdf|docx?|xlsx?|jpe?g|png|txt|zip|exe|mp[34])$", RegexOptions.IgnoreCase)) return false;
        int minuscole = t.Any(char.IsLower) ? 1 : 0, maiuscole = t.Any(char.IsUpper) ? 1 : 0, cifre = t.Any(char.IsDigit) ? 1 : 0,
            simboli = t.Any(c => !char.IsLetterOrDigit(c)) ? 1 : 0;
        var classi = minuscole + maiuscole + cifre + simboli;
        // una parola normale ("Buongiorno", "appuntamento") ha solo lettere; un codice fiscale o un IBAN hanno solo maiuscole e cifre
        if (classi >= 3) return true;
        return classi == 2 && cifre == 1 && simboli == 0 && minuscole == 1 && t.Length >= 10 && t.Count(char.IsDigit) >= 2 && t.Count(char.IsDigit) < t.Length - 2 && !Regex.IsMatch(t, @"^[a-z]+\d{1,4}$");
    }

    /// <summary>Le prime righe di un testo, per l'anteprima nella scheda.</summary>
    public static string Anteprima(string testo, int massimo = 220)
    {
        var t = Regex.Replace(testo.Trim(), @"[ \t]+", " ");
        t = Regex.Replace(t, @"(\r?\n\s*){2,}", "\n");
        return t.Length <= massimo ? t : t[..massimo].TrimEnd() + "…";
    }

    /// <summary>"adesso", "5 minuti fa", "2 ore fa".</summary>
    public static string QuantoFa(DateTime quando, DateTime adesso)
    {
        var d = adesso - quando;
        if (d < TimeSpan.FromMinutes(1)) return "adesso";
        if (d < TimeSpan.FromHours(1)) return (int)d.TotalMinutes == 1 ? "1 minuto fa" : $"{(int)d.TotalMinutes} minuti fa";
        return (int)d.TotalHours == 1 ? "1 ora fa" : $"{(int)d.TotalHours} ore fa";
    }
}
