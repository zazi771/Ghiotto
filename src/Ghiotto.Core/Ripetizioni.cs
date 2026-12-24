using System.Text.RegularExpressions;

namespace Ghiotto.Core;

/// <summary>Ogni quanto si ripete un impegno.</summary>
public enum Frequenza { Giorno, Settimana, Mese, Anno }

/// <summary>
/// La regola di un impegno che si ripete (deciso dall'utente): ogni giorno, certi giorni della settimana (uno, piu' d'uno, "dal
/// lunedi' al venerdi'"), ogni due settimane, un giorno del mese, un giorno dell'anno.
/// I conti sono fatti sul calendario, senza fusi orari: le 8 restano le 8 anche quando cambia l'ora legale. Il 29, il 30 e il 31
/// nei mesi piu' corti sono l'ultimo giorno del mese (il 31 e' quindi "l'ultimo giorno di ogni mese"); il 29 febbraio negli anni
/// non bisestili e' il 28.
/// </summary>
/// <param name="Passo">Ogni quanti giorni / settimane / mesi / anni (1 = tutti; 2 = "una settimana si' e una no").</param>
/// <param name="GiorniSettimana">Per le settimane: i giorni, un bit per giorno (bit 0 = domenica, come DayOfWeek).</param>
/// <param name="GiornoMese">Per i mesi e gli anni: il numero del giorno.</param>
/// <param name="Mese">Per gli anni: il mese.</param>
public sealed record Regola(Frequenza Ogni, int Passo = 1, int GiorniSettimana = 0, int? GiornoMese = null, int? Mese = null)
{
    static readonly DayOfWeek[] DaLunedi =
        { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday };
    static readonly string[] Sigle = { "SU", "MO", "TU", "WE", "TH", "FR", "SA" };

    public static int Maschera(IEnumerable<DayOfWeek> giorni) => giorni.Aggregate(0, (m, g) => m | 1 << (int)g);
    public static int Maschera(params DayOfWeek[] giorni) => Maschera((IEnumerable<DayOfWeek>)giorni);
    public bool Ha(DayOfWeek g) => (GiorniSettimana & 1 << (int)g) != 0;
    /// <summary>I giorni della settimana della regola, da lunedi'.</summary>
    public IEnumerable<DayOfWeek> Giorni => DaLunedi.Where(Ha);

    /// <summary>C'e' tutto quello che serve per sapere in che giorni cade ("ogni settimana" senza il giorno non basta).</summary>
    public bool Completa => Passo >= 1 && Ogni switch
    {
        Frequenza.Giorno => true,
        Frequenza.Settimana => (GiorniSettimana & 127) != 0,
        Frequenza.Mese => GiornoMese is >= 1 and <= 31,
        _ => GiornoMese is >= 1 and <= 31 && Mese is >= 1 and <= 12,
    };

    /// <summary>La regola legata a un solo giorno (un giorno della settimana, un giorno del mese, un giorno dell'anno): dire un
    /// altro giorno la cambia. Per le altre ("ogni giorno", "ogni lunedi' e giovedi'") un giorno detto e' solo quando comincia.</summary>
    public bool UnGiornoSolo => Ogni switch
    {
        Frequenza.Giorno => false,
        Frequenza.Settimana => Giorni.Count() <= 1,
        _ => true,
    };

    /// <summary>La stessa regola messa su quel giorno: il suo giorno della settimana, il suo numero, il suo giorno dell'anno.</summary>
    public Regola Su(DateOnly giorno) => Ogni switch
    {
        Frequenza.Settimana => this with { GiorniSettimana = Maschera(giorno.DayOfWeek) },
        Frequenza.Mese => this with { GiornoMese = giorno.Day },
        Frequenza.Anno => this with { Mese = giorno.Month, GiornoMese = giorno.Day },
        _ => this,
    };

    /// <summary>"Tutte le volte" spostate da un giorno a un altro: per un giorno solo e' quello nuovo; per piu' giorni della
    /// settimana quello vecchio lascia il posto a quello nuovo; "ogni giorno" resta ogni giorno.</summary>
    public Regola SpostataA(DateOnly vecchio, DateOnly nuovo)
    {
        if (vecchio == nuovo) return this;
        if (Ogni == Frequenza.Settimana && !UnGiornoSolo)
            return vecchio.DayOfWeek == nuovo.DayOfWeek ? this
                : this with { GiorniSettimana = GiorniSettimana & ~(1 << (int)vecchio.DayOfWeek) | 1 << (int)nuovo.DayOfWeek };
        return Su(nuovo);
    }

    static DateOnly Lunedi(DateOnly g) => g.AddDays(-(((int)g.DayOfWeek + 6) % 7));
    static int GiornoNelMese(int anno, int mese, int giorno) => Math.Min(giorno, DateTime.DaysInMonth(anno, mese));

    /// <summary>Quel giorno e' una delle volte? <paramref name="prima"/> e' il giorno della prima volta: prima di allora niente, e da li'
    /// si contano le settimane (o i mesi, gli anni) di "una si' e una no".</summary>
    public bool Cade(DateOnly g, DateOnly prima)
    {
        if (g < prima || !Completa) return false;
        switch (Ogni)
        {
            case Frequenza.Giorno: return (g.DayNumber - prima.DayNumber) % Passo == 0;
            case Frequenza.Settimana: return Ha(g.DayOfWeek) && (Lunedi(g).DayNumber - Lunedi(prima).DayNumber) / 7 % Passo == 0;
            case Frequenza.Mese:
                return g.Day == GiornoNelMese(g.Year, g.Month, GiornoMese!.Value) && (g.Year * 12 + g.Month - (prima.Year * 12 + prima.Month)) % Passo == 0;
            default:
                return g.Month == Mese && g.Day == GiornoNelMese(g.Year, g.Month, GiornoMese!.Value) && (g.Year - prima.Year) % Passo == 0;
        }
    }

    /// <summary>I giorni in cui cade, da <paramref name="da"/> ad <paramref name="a"/> compresi (mai prima della prima volta).</summary>
    public IEnumerable<DateOnly> Volte(DateOnly prima, DateOnly da, DateOnly a)
    {
        if (!Completa) yield break;
        var g = da < prima ? prima : da;
        switch (Ogni)
        {
            case Frequenza.Giorno:
            {
                int resto = (g.DayNumber - prima.DayNumber) % Passo;
                if (resto != 0) g = g.AddDays(Passo - resto);
                for (; g <= a; g = g.AddDays(Passo)) { yield return g; if (g.DayNumber + Passo > DateOnly.MaxValue.DayNumber) yield break; }
                break;
            }
            case Frequenza.Settimana:
                for (; g <= a; g = g.AddDays(1)) { if (Cade(g, prima)) yield return g; if (g == DateOnly.MaxValue) yield break; }
                break;
            case Frequenza.Mese:
                for (int m = g.Year * 12 + g.Month - 1; m / 12 <= 9999; m++)
                {
                    var c = new DateOnly(m / 12, m % 12 + 1, GiornoNelMese(m / 12, m % 12 + 1, GiornoMese!.Value));
                    if (c > a) yield break;
                    if (c >= g && Cade(c, prima)) yield return c;
                }
                break;
            default:
                for (int y = g.Year; y <= 9999; y++)
                {
                    var c = new DateOnly(y, Mese!.Value, GiornoNelMese(y, Mese.Value, GiornoMese!.Value));
                    if (c > a) yield break;
                    if (c >= g && Cade(c, prima)) yield return c;
                }
                break;
        }
    }

    /// <summary>La prima volta da quel giorno in poi (quel giorno compreso). Senza una prima volta gia' fissata si conta da li'.</summary>
    public DateOnly? Prossima(DateOnly da, DateOnly? prima = null)
    {
        if (!Completa) return null;
        var p = prima ?? da;
        var fine = da.Year >= 9980 ? DateOnly.MaxValue : da.AddYears(Ogni == Frequenza.Anno ? 8 * Passo + 1 : 2 * Passo + 1);
        foreach (var g in Volte(p, da, fine)) return g;
        return null;
    }

    // ------------------------------------------------------------ come si scrive nell'archivio
    /// <summary>La regola scritta come nei calendari (RRULE): "FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,TH".</summary>
    public string Scritta()
    {
        var p = new List<string> { "FREQ=" + Ogni switch { Frequenza.Giorno => "DAILY", Frequenza.Settimana => "WEEKLY", Frequenza.Mese => "MONTHLY", _ => "YEARLY" } };
        if (Passo != 1) p.Add("INTERVAL=" + Passo);
        if (Ogni == Frequenza.Settimana && GiorniSettimana != 0) p.Add("BYDAY=" + string.Join(",", Giorni.Select(g => Sigle[(int)g])));
        if (Ogni == Frequenza.Anno && Mese is int m) p.Add("BYMONTH=" + m);
        if (Ogni is Frequenza.Mese or Frequenza.Anno && GiornoMese is int d) p.Add("BYMONTHDAY=" + d);
        return string.Join(";", p);
    }

    /// <summary>La regola letta dall'archivio; null se il testo non e' una regola che conosce.</summary>
    public static Regola? Leggi(string? testo)
    {
        if (string.IsNullOrWhiteSpace(testo)) return null;
        Frequenza? ogni = null; int passo = 1, giorni = 0; int? giornoMese = null, mese = null;
        foreach (var pezzo in testo.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var kv = pezzo.Split('=', 2);
            if (kv.Length != 2) return null;
            switch (kv[0].ToUpperInvariant())
            {
                case "FREQ":
                    ogni = kv[1].ToUpperInvariant() switch { "DAILY" => Frequenza.Giorno, "WEEKLY" => Frequenza.Settimana, "MONTHLY" => Frequenza.Mese, "YEARLY" => Frequenza.Anno, _ => null };
                    if (ogni == null) return null;
                    break;
                case "INTERVAL": if (!int.TryParse(kv[1], out passo) || passo < 1) return null; break;
                case "BYDAY":
                    foreach (var s in kv[1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        int i = Array.IndexOf(Sigle, s.ToUpperInvariant());
                        if (i < 0) return null;
                        giorni |= 1 << i;
                    }
                    break;
                case "BYMONTHDAY": if (!int.TryParse(kv[1], out var d) || d < 1 || d > 31) return null; giornoMese = d; break;
                case "BYMONTH": if (!int.TryParse(kv[1], out var m) || m < 1 || m > 12) return null; mese = m; break;
                default: return null;
            }
        }
        return ogni is Frequenza f ? new Regola(f, passo, giorni, giornoMese, mese) : null;
    }

    // ------------------------------------------------------------ come si dice
    static string NomeGiorno(DayOfWeek g) => Testo.It.DateTimeFormat.GetDayName(g);
    static string ConArticolo(DayOfWeek g) => (g == DayOfWeek.Sunday ? "la " : "il ") + NomeGiorno(g);
    static string AlGiorno(DayOfWeek g) => (g == DayOfWeek.Sunday ? "alla " : "al ") + NomeGiorno(g);
    static string DalGiorno(DayOfWeek g) => (g == DayOfWeek.Sunday ? "dalla " : "dal ") + NomeGiorno(g);

    /// <summary>"il 5", "l'8", "l'11": il numero del giorno con il suo articolo.</summary>
    public static string IlNumero(int n) => n is 8 or 11 ? "l'" + n : "il " + n;

    /// <summary>I giorni di fila (almeno tre, anche a cavallo della domenica): il primo e l'ultimo. Null se non sono di fila.</summary>
    (DayOfWeek Da, DayOfWeek A)? DiFila()
    {
        var l = Giorni.ToList();
        if (l.Count < 3 || l.Count == 7) return null;
        // il primo della fila e' quello che non ha il giorno prima
        var primi = l.Where(g => !Ha((DayOfWeek)(((int)g + 6) % 7))).ToList();
        if (primi.Count != 1) return null;
        return (primi[0], (DayOfWeek)(((int)primi[0] + l.Count - 1) % 7));
    }

    /// <summary>"ogni giorno", "ogni lunedì e giovedì", "dal lunedì al venerdì", "ogni due settimane il martedì", "il 5 di ogni mese",
    /// "l'ultimo giorno di ogni mese", "ogni anno il 3 marzo". Dopo viene l'ora: "ogni lunedì alle 9".</summary>
    public string Detta()
    {
        switch (Ogni)
        {
            case Frequenza.Giorno:
                return Passo == 1 ? "ogni giorno" : $"ogni {Passo} giorni";
            case Frequenza.Settimana:
            {
                var l = Giorni.ToList();
                string ogniQuante = Passo == 1 ? "" : Passo == 2 ? "ogni due settimane" : $"ogni {Passo} settimane";
                if (l.Count == 0) return Passo == 1 ? "ogni settimana" : ogniQuante;
                if (l.Count == 7) return Passo == 1 ? "ogni giorno" : ogniQuante + " tutti i giorni";
                if (DiFila() is var (da, a))
                    return (Passo == 1 ? "" : ogniQuante + " ") + $"{DalGiorno(da)} {AlGiorno(a)}";
                if (Passo == 1) return "ogni " + Frasi.Elenco(l.Select(NomeGiorno));
                return ogniQuante + " " + Frasi.Elenco(l.Select(ConArticolo));
            }
            case Frequenza.Mese:
            {
                var mesi = Passo == 1 ? "di ogni mese" : $"ogni {Passo} mesi";
                return GiornoMese switch { null => "ogni mese", 1 => "il primo " + mesi, 31 => "l'ultimo giorno " + mesi, int n => $"{IlNumero(n)} {mesi}" };
            }
            default:
            {
                var anni = Passo == 1 ? "ogni anno" : $"ogni {Passo} anni";
                if (GiornoMese is not int n || Mese is not int m) return anni;
                return $"{anni} {(n == 1 ? "il primo" : IlNumero(n))} {Testo.It.DateTimeFormat.GetMonthName(m)}";
            }
        }
    }
}

/// <summary>
/// Un impegno che si ripete, com'e' scritto nell'archivio: la regola, la prima volta (giorno e ora), fino a quando, il promemoria.
/// Le singole volte sono appuntamenti veri (Appuntamento.Serie = Id), creati un po' alla volta man mano che servono.
/// </summary>
public sealed class Serie
{
    public long Id { get; set; }
    public string Titolo { get; set; } = "";
    public Regola Regola { get; set; } = new(Frequenza.Giorno);
    /// <summary>Il giorno e l'ora della prima volta (le altre hanno la stessa ora).</summary>
    public DateTime Inizio { get; set; }
    /// <summary>L'ultimo giorno in cui puo' cadere (compreso); null = senza fine.</summary>
    public DateOnly? Fino { get; set; }
    /// <summary>Quanto dura ogni volta ("dalle 10 alle 12"), in minuti; null = non detto.</summary>
    public int? DurataMin { get; set; }
    public int PreavvisoMin { get; set; } = 30;
    /// <summary>"Non mi avvisare" detto per tutta la serie (PreavvisoMin negativo): le sue volte non bussano.</summary>
    public bool SenzaPromemoria => PreavvisoMin < 0;
    /// <summary>Le volte dei giorni prima di questo sono gia' nell'archivio.</summary>
    public DateTime GeneratoFino { get; set; }
    /// <summary>Tolta del tutto ("tutte le volte" dalla prima).</summary>
    public bool Cancellata { get; set; }
    public DateTime Modificato { get; set; } = DateTime.Now;

    /// <summary>Si ripete ancora da quel giorno in poi (non e' stata tolta e non e' finita).</summary>
    public bool Attiva(DateOnly da) => !Cancellata && (Fino is not DateOnly f || f >= da) && Regola.Prossima(da < Primo ? Primo : da, Primo) is DateOnly p && (Fino is not DateOnly f2 || p <= f2);
    public DateOnly Primo => DateOnly.FromDateTime(Inizio);
    /// <summary>I giorni in cui cade tra i due (compresi), dentro l'inizio e la fine della serie.</summary>
    public IEnumerable<DateOnly> Volte(DateOnly da, DateOnly a) => Regola.Volte(Primo, da, Fino is DateOnly f && f < a ? f : a);
    /// <summary>A che ora (e che giorno) cade la volta di quel giorno.</summary>
    public DateTime Quando(DateOnly giorno) => giorno.ToDateTime(TimeOnly.MinValue) + Inizio.TimeOfDay;
}

/// <summary>
/// La ripetizione detta in una frase ("ogni lunedì alle 9 la ginnastica fino a marzo"): la regola, quello che resta della frase
/// (l'ora, la cosa, il giorno da cui comincia) e fino a quando.
/// </summary>
/// <param name="Regola">La regola capita; puo' non essere completa ("ogni settimana" senza il giorno: lo dice il giorno da cui
/// comincia, o lo si chiede). Null se la frase si ripete in un modo che Ghiotto non sa segnare, o se dice solo l'inizio o la fine.</param>
/// <param name="Resto">La frase (minuscola, senza accenti) senza le parole della ripetizione: "da domani" resta "domani".</param>
public sealed record Ripetizione(Regola? Regola, string Resto)
{
    /// <summary>False: si ripete, ma in un modo che non e' tra quelli chiesti ("ogni due giorni", "il primo lunedì del mese",
    /// "ogni giorno tranne la domenica"): si segna una volta sola, come prima, e lo si dice.</summary>
    public bool Chiesta { get; init; } = true;
    /// <summary>Fino a quando, con le parole dette ("il 30 marzo", "natale", "fine mese", "venerdi"): si legge con <see cref="Fine"/>.</summary>
    public string? Fino { get; init; }
    /// <summary>"per due settimane", "per 10 giorni": quanti e di che cosa ('g' giorni, 's' settimane, 'm' mesi, 'a' anni).</summary>
    public (int Quanti, char Unita)? Per { get; init; }
    /// <summary>Da quando, se detto con parole che non sono un giorno preciso: "settimana" (la prossima), "mese", "anno", oppure
    /// il mese ("gennaio", "gennaio 2028"). Un giorno preciso ("da domani", "dal 12 gennaio") resta nel <see cref="Resto"/>.</summary>
    public string? Da { get; init; }
    /// <summary>"ogni mattina", "ogni sera", "ogni lunedì pomeriggio": "am", "pm" o "notte" (c'e' anche nel resto, per chi legge l'ora).</summary>
    public string? Parte { get; init; }
    /// <summary>Il giorno rimasto nel <see cref="Resto"/> e' stato detto come inizio ("da domani", "dal 12 gennaio", "da lunedì"):
    /// e' il giorno da cui comincia, non il giorno della regola.</summary>
    public bool DaGiorno { get; init; }
    /// <summary>La serie appena segnata che questa corregge ("no, alle 10" subito dopo averla segnata): invece di segnarne
    /// un'altra, quella diventa cosi'.</summary>
    public long? Sostituisce { get; init; }
    /// <summary>L'appuntamento da solo appena segnato che diventa questo impegno ("lunedì alle 9 ho la ginnastica" ... "no, ogni
    /// lunedì"): segnata la ripetizione non ne restano due (alla stessa ora e' gia' la sua prima volta, altrimenti si toglie).</summary>
    public long? AlPostoDi { get; init; }
    /// <summary>La frase intera com'e' stata detta o scritta (senza il nome), con le parole della ripetizione: serve a chi deve
    /// rileggerla quando dentro ci sono due impegni ("ogni giorno alle 8 e alle 20 devo prendere la pastiglia").</summary>
    public string? Frase { get; init; }

    /// <summary>Dice quando finisce ("fino a...", "per due settimane").</summary>
    public bool HaFine => Fino != null || Per != null;

    /// <summary>Il giorno da cui comincia detto senza un giorno preciso ("da gennaio" = il primo gennaio che viene, "dalla settimana
    /// prossima" = lunedi' prossimo, "dal mese prossimo" = il primo). Null se non e' stato detto cosi'.</summary>
    public DateOnly? Dal(DateTime ora)
    {
        if (Da == null) return null;
        var oggi = DateOnly.FromDateTime(ora);
        switch (Da)
        {
            case "settimana": return oggi.AddDays(7 - ((int)oggi.DayOfWeek + 6) % 7);
            case "mese": { var m = oggi.AddMonths(1); return new DateOnly(m.Year, m.Month, 1); }
            case "anno": return new DateOnly(oggi.Year + 1, 1, 1);
        }
        var p = Da.Split(' ');
        int mese = Array.IndexOf(Testo.Mesi, p[0]) + 1;
        if (mese < 1) return null;
        int anno = p.Length > 1 && int.TryParse(p[1], out var a) ? a : mese < oggi.Month ? oggi.Year + 1 : oggi.Year;
        return new DateOnly(anno, mese, 1);
    }

    /// <summary>L'ultimo giorno in cui cade (compreso), contando dalla prima volta: "per due settimane" dalla prima volta;
    /// "fino a venerdì", "fino al 30 marzo" sono il primo venerdi' (o 30 marzo) che non viene prima della prima volta.
    /// Null se non e' stato detto (o non si capisce).</summary>
    public DateOnly? Fine(DateOnly prima, DateTime ora)
    {
        if (Per is var (n, u))
            return u switch { 'g' => prima.AddDays(n - 1), 's' => prima.AddDays(7 * n - 1), 'm' => prima.AddMonths(n).AddDays(-1), _ => prima.AddYears(n).AddDays(-1) };
        if (Fino == null) return null;
        var f = Ripetizioni.LeggiFine(Fino, ora);
        if (f is DateOnly g && g < prima) f = Ripetizioni.LeggiFine(Fino, prima.ToDateTime(TimeOnly.MinValue)) ?? f;
        return f;
    }

    /// <summary>La stessa ripetizione corretta da quello che e' stato detto dopo ("no, ogni martedì", "fino a marzo", "da gennaio"):
    /// vale il pezzo nuovo, il resto rimane.</summary>
    public Ripetizione Con(Ripetizione nuova) => this with
    {
        Regola = nuova.Regola ?? Regola,
        Fino = nuova.HaFine ? nuova.Fino : Fino, Per = nuova.HaFine ? nuova.Per : Per,
        Da = nuova.Da ?? (nuova.DaGiorno ? null : Da), Parte = nuova.Parte ?? Parte, Resto = nuova.Resto, DaGiorno = nuova.DaGiorno,
    };
}

/// <summary>
/// Capisce le frasi che dicono che un impegno si ripete (deciso dall'utente): "ogni giorno", "tutti i giorni", "ogni lunedì",
/// "ogni lunedì e giovedì", "dal lunedì al venerdì", "ogni settimana", "ogni due settimane", "ogni 15 giorni", "una settimana sì
/// e una no", "il 5 di ogni mese", "ogni anno", e la fine ("fino al 30 marzo", "fino a Natale", "per due settimane").
/// Solo le parole che lo dicono davvero fanno una ripetizione ("ogni", "tutti i", "tutte le", "una settimana sì e una no", "dal
/// lunedì al venerdì"): "lunedì alle 9 ho la ginnastica" resta un appuntamento solo, "dal 3 al 10 sono in vacanza" anche.
/// </summary>
public static class Ripetizioni
{
    const string GS = "lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica";
    const string GSP = GS + "|sabati|domeniche";
    static readonly string MESI = string.Join("|", Testo.Mesi);
    const string PARTI = "mattina|mattino|mattinata|pomeriggio|sera|serata|notte";
    const string FESTE = "natale|pasqua|pasquetta|capodanno|ferragosto|epifania|befana|vigilia|santo|stefano|san|silvestro|immacolata|ognissanti";

    static DayOfWeek Giorno(string nome) =>
        (DayOfWeek)Array.IndexOf(Testo.Giorni, nome switch { "sabati" => "sabato", "domeniche" => "domenica", _ => nome });
    /// <summary>"5", "cinque", "primo" = un giorno del mese (1-31); "un", "una" sono articoli.</summary>
    static int? GiornoDelMese(string w) => w == "primo" ? 1 : w is "un" or "una" or "uno" ? null : Testo.Numero(w) is int n && n is >= 1 and <= 31 ? n : null;
    static string ParteDi(string w) => w switch { "pomeriggio" or "sera" or "serata" => "pm", "notte" => "notte", _ => "am" };
    static string ParteDetta(string parte) => parte switch { "pm" => " di sera ", "notte" => " di notte ", _ => " di mattina " };

    /// <summary>I giorni da uno all'altro, compresi ("dal lunedì al venerdì"; anche a cavallo della domenica: "dal sabato al lunedì").</summary>
    static int DaA(DayOfWeek da, DayOfWeek a)
    {
        int m = 0;
        for (int g = (int)da; ; g = (g + 1) % 7) { m |= 1 << g; if (g == (int)a) break; }
        return m;
    }

    /// <summary>Toglie dalla frase la prima cosa che corrisponde (e per cui <paramref name="f"/> dice di si'), mettendo al suo
    /// posto <paramref name="alPosto"/>. Ritorna se ha tolto qualcosa.</summary>
    static bool Togli(ref string s, string modello, Func<Match, bool> f, Func<Match, string>? alPosto = null)
    {
        foreach (Match m in Regex.Matches(s, modello))
        {
            if (!f(m)) continue;
            s = s[..m.Index] + (alPosto?.Invoke(m) ?? " ") + s[(m.Index + m.Length)..];
            return true;
        }
        return false;
    }
    static bool Togli(ref string s, string modello) => Togli(ref s, modello, _ => true);

    /// <summary>Le parole che fanno pensare a una ripetizione: senza, la frase non si guarda nemmeno.</summary>
    static readonly Regex Segnale = new(@" (?:ogni|tutti|tutte) | settimana si | (?:dal|dalla) (?:" + GS + @") | altern[ei] | volt[ae] (?:al|alla|alle|a|ogni|per|il|la) | si (?:e )?(?:uno|una|un|l|la) | (?:primo|prima|secondo|seconda|terzo|terza|quarto|quarta|ultimo|ultima) (?:" + GS + @") ");

    /// <summary>Un'altra ripetizione rimasta nella frase dopo aver tolto quelle capite ("ogni giorno ... e ogni mese ..."), o una
    /// che non si sa segnare ("ogni ora", "tutti i fine settimana"): parole di ripetizione davanti a una parola di tempo.</summary>
    static readonly Regex AltraRipetizione = new(@" (?:ogni|tutti i|tutte le|tutti gli) (?:(?:\d+|[a-z]+) )?(?:giorn[oi]|settiman[ae]|mes[ei]|ann[oi]|or[ae]|mezzora|mezza ora|minut[oi]|mattin[aeo]|ser[ae]|serat[ae]|pomerigg\w*|nott[ei]|weekend|week end|fine settimana|festiv[oi]|ferial[ei]|lavorativ[oi]|" + GSP + @")\b| (?:ogni|tutti i) \d{1,2} ");

    /// <summary>La ripetizione detta nella frase; null se la frase non dice che si ripete.
    /// <paramref name="ancheSenzaRegola"/>: la frase e' la risposta a una domanda su un impegno che si ripete gia' ("no, fino a
    /// marzo", "da gennaio", "per due settimane"): l'inizio e la fine si leggono anche da soli.</summary>
    public static Ripetizione? Trova(string frase, bool ancheSenzaRegola = false)
    {
        // "fino all'8 marzo", "dall'8 gennaio": e' il giorno 8, non le otto (l'apostrofo sciolto lo farebbe sembrare un'ora)
        var cruda = Regex.Replace(frase, @"\b((?:fino|sino|fin)\s+)all['’]\s*(?=\d|otto\b|undici\b)", "$1al ", RegexOptions.IgnoreCase);
        cruda = Regex.Replace(cruda, @"\bdall['’]\s*(?=\d|otto\b|undici\b)", "dal ", RegexOptions.IgnoreCase);
        var intera = Testo.Normalizza(cruda);
        var s = " " + intera + " ";
        if (!ancheSenzaRegola && !Segnale.IsMatch(s)) return null;

        bool passo2 = false, ogniGiorno = false, ogniSettimana = false, ogniMese = false, ogniAnno = false, nonChiesta = false;
        int giorni = 0; int? giornoMese = null, meseAnno = null;
        string? parte = null, fino = null, da = null; (int, char)? per = null; bool daGiorno = false;

        // ---- le forme che non si sanno segnare (non sono tra quelle chieste): si riconoscono per dirlo
        // "il primo lunedì del mese", "ogni ultimo venerdì"
        if (Regex.IsMatch(s, @" ogni (?:primo|prima|secondo|seconda|terzo|terza|quarto|quarta|ultimo|ultima) (?:" + GS + @") ")
            || Regex.IsMatch(s, @" (?:primo|prima|secondo|seconda|terzo|terza|quarto|quarta|ultimo|ultima) (?:" + GS + @") (?:di ogni mese|di ciascun mese|dei mesi|del mese(?! prossimo| scorso| che viene| di )) "))
            nonChiesta = true;
        // "a giorni alterni", "un giorno sì e uno no", "un mese sì e uno no"
        if (Regex.IsMatch(s, @" (?:a|ad) (?:giorni|settimane|mesi|anni) altern[ei] | un (?:giorno|mese|anno) si (?:e )?(?:uno|un giorno|un mese|un anno|l altro|la altro) no "))
            nonChiesta = true;
        // "due volte al giorno", "una volta al mese", "tre volte alla settimana"
        if (Regex.IsMatch(s, @" (?:\d+|una|due|tre|quattro|cinque|sei|piu) volt[ae] (?:al|alla|alle|a|ogni|per|il|la) (?:giorno|di|settimana|mese|anno) "))
            nonChiesta = true;
        // "ogni ora", "ogni altro giorno", "tutti i fine settimana", "tutti i giorni feriali"
        if (Regex.IsMatch(s, @" ogni (?:ora|mezzora|mezza ora|minuto|quarto di ora|altr[oa] (?:giorno|settimana|mese|anno)|fine settimana|weekend|week end|giorno (?:feriale|festivo|lavorativo)) | tutti i (?:fine settimana|weekend|week end|giorni (?:feriali|festivi|lavorativi)|festivi|feriali) "))
            nonChiesta = true;
        bool eccezione = Regex.IsMatch(s, @" (?:tranne|esclus[oaie]|eccetto|(?:a|ad) eccezione) ");

        // ---- una settimana si' e una no
        if (Togli(ref s, @" ogni (?:due|2) settimane | ogni (?:15|quindici|14|quattordici) giorni | una settimana si (?:e )?(?:una|una settimana|l altra|la altra) no ")) passo2 = ogniSettimana = true;
        if (Togli(ref s, @" ogni (?:7|sette) giorni ")) ogniSettimana = true;
        // "ogni due giorni", "ogni tre mesi", "ogni due lunedì": non tra quelle chieste
        if (Regex.Matches(s, @" ogni (\d+|[a-z]+) (?:giorni|settimane|mesi|anni|ore|minuti|" + GSP + @") ").Any(m => m.Groups[1].Value is not ("un" or "una" or "uno") && Testo.Numero(m.Groups[1].Value) != null))
            nonChiesta = true;

        // ---- "dal lunedì al venerdì" (con l'articolo: e' l'abitudine, non questo lunedi' e questo venerdi')
        if (Togli(ref s, @" (?:dal|dalla) (?<a>" + GS + @") (?:fino )?(?:al|alla) (?<b>" + GS + @")(?= )(?! \d)", m => { giorni |= DaA(Giorno(m.Groups["a"].Value), Giorno(m.Groups["b"].Value)); return true; }))
            ogniSettimana = true;

        // ---- "ogni lunedì", "tutti i lunedì e i giovedì", "ogni lunedì mercoledì e venerdì", "tutte le domeniche mattina"
        while (Togli(ref s, @" (?:ogni|tutti i|tutte le|tutti gli) (?<g>" + GSP + @")(?<altri>(?: (?:e |ed |o )?(?:(?:ogni|tutti i|tutte le|il|la|i|le|di|al|alla) )?(?:" + GSP + @"))*)(?: (?:(?:di|alla|al|la|in|nel) )?(?<p>" + PARTI + @"))?(?= )",
            m =>
            {
                giorni |= 1 << (int)Giorno(m.Groups["g"].Value);
                foreach (Match altro in Regex.Matches(m.Groups["altri"].Value, GSP)) giorni |= 1 << (int)Giorno(altro.Value);
                if (m.Groups["p"].Success) parte = ParteDi(m.Groups["p"].Value);
                return true;
            }, m => m.Groups["p"].Success ? ParteDetta(ParteDi(m.Groups["p"].Value)) : " "))
            ogniSettimana = true;

        // ---- un giorno del mese: "il 5 di ogni mese", "ogni 5 del mese", "ogni mese il 5", "il 5 ogni mese", "ogni primo del mese"
        const string N = @"(?<n>\d{1,2}|[a-z]+)";
        bool Numero(Match m) { if (giornoMese != null || GiornoDelMese(m.Groups["n"].Value) is not int n) return false; giornoMese = n; return true; }
        if (Togli(ref s, @" (?:il |lo |la |l |al |ogni |tutti i |il giorno |giorno )" + N + @" (?:giorno )?(?:di|del|dei) (?:ogni|ciascun|tutti i) mes[ei] ", Numero)
            || Togli(ref s, @" (?:ogni|tutti i) " + N + @" (?:giorno )?(?:del|di) mese ", Numero)
            || Togli(ref s, @" (?:ogni mese|tutti i mesi) (?:il |la |l |al |il giorno |giorno )" + N + @"(?= )(?! (?:" + MESI + @"|e mezza|meno|di (?:" + MESI + @"))\b)", Numero)
            || Togli(ref s, @" (?:il|la|l|al|il giorno|giorno) " + N + @" (?:di )?(?:ogni mese|tutti i mesi) ", Numero))
            ogniMese = true;
        // "ogni fine mese", "alla fine di ogni mese", "l'ultimo giorno di ogni mese": il 31 (nei mesi corti, l'ultimo giorno)
        if (giornoMese == null && Togli(ref s, @" (?:a |ad |alla |la )?(?:ogni )?fine (?:di |del )?(?:ogni )?mese(?: (?:di )?ogni mese)? | ogni mese (?:a|alla) fine (?:del )?mese | (?:il |lo |la |l )?(?:ogni )?ultimo (?:giorno )?(?:di|del) (?:ogni )?mese(?: (?:di )?ogni mese)? ",
                                      m => m.Value.Contains(" ogni ")))
        { giornoMese = 31; ogniMese = true; }

        // ---- un giorno dell'anno: "ogni anno il 3 marzo", "il 3 marzo di ogni anno", "ogni 3 marzo"
        bool GiornoEMese(Match m)
        {
            if (giornoMese != null || GiornoDelMese(m.Groups["n"].Value) is not int n) return false;
            giornoMese = n; meseAnno = Array.IndexOf(Testo.Mesi, m.Groups["m"].Value) + 1; return true;
        }
        const string M = @"(?: di)? (?<m>gennaio|febbraio|marzo|aprile|maggio|giugno|luglio|agosto|settembre|ottobre|novembre|dicembre)";
        if (!ogniMese && (Togli(ref s, @" (?:ogni anno|tutti gli anni) (?:il |lo |la |l |al )?" + N + M + " ", GiornoEMese)
            || Togli(ref s, @" (?:il |lo |la |l |al )?" + N + M + @" (?:di )?(?:ogni anno|tutti gli anni) ", GiornoEMese)
            || Togli(ref s, @" (?:ogni|tutti i|tutti gli) " + N + M + " ", GiornoEMese)))
            ogniAnno = true;

        // ---- le parole da sole: "ogni giorno", "tutte le sere", "ogni settimana", "ogni mese", "ogni anno"
        if (Togli(ref s, @" (?:ogni|tutti i) (?:sant[oi] |benedett[oi] )?giorn[oi](?: della settimana)?(?= )")) ogniGiorno = true;
        if (Togli(ref s, @" (?:ogni|tutte le|tutti i) (?<p>mattina|mattino|mattine|mattini|sera|sere|serata|serate|pomeriggio|pomeriggi|notte|notti)(?= )",
                  m => { parte = ParteDi(m.Groups["p"].Value.StartsWith("mattin") ? "mattina" : m.Groups["p"].Value.StartsWith("ser") ? "sera" : m.Groups["p"].Value.StartsWith("pomerigg") ? "pomeriggio" : "notte"); return true; },
                  _ => ParteDetta(parte!)))
            ogniGiorno = true;
        if (Togli(ref s, @" (?:ogni settimana|tutte le settimane)(?= )")) ogniSettimana = true;
        if (Togli(ref s, @" (?:di )?(?:ogni mese|tutti i mesi)(?= )")) ogniMese = true;
        if (Togli(ref s, @" (?:di )?(?:ogni anno|tutti gli anni)(?= )")) ogniAnno = true;

        // ---- con "ogni settimana" (o una si' e una no) il giorno e' quello detto: "il lunedì", "di martedì", "lunedì e giovedì"
        if (ogniSettimana && giorni == 0)
        {
            // "da lunedì a venerdì" (qui e' l'abitudine: c'e' "ogni settimana")
            if (!Togli(ref s, @" da (?<a>" + GS + @") a (?<b>" + GS + @")(?= )(?! \d)", m => { giorni |= DaA(Giorno(m.Groups["a"].Value), Giorno(m.Groups["b"].Value)); return true; }))
                Togli(ref s, @"(?<!(?: da| dal| dalla| fino| sino| fin| fino a| sino a| fino al| sino al| fino alla| sino alla)) (?:(?:il|la|di|al|alla|i|le) )?(?<g>" + GSP + @")(?<altri>(?: (?:e |ed )?(?:(?:il|la|di|al|alla) )?(?:" + GSP + @"))*)(?= )(?! \d| prossim)",
                    m =>
                    {
                        giorni |= 1 << (int)Giorno(m.Groups["g"].Value);
                        foreach (Match altro in Regex.Matches(m.Groups["altri"].Value, GSP)) giorni |= 1 << (int)Giorno(altro.Value);
                        return true;
                    });
        }

        bool regolaDetta = passo2 || ogniGiorno || ogniSettimana || ogniMese || ogniAnno;
        if (!regolaDetta && !ancheSenzaRegola)
            // parole di ripetizione che non si sanno segnare ("ogni due giorni alle 8", "tutti i fine settimana"): lo si dice
            return nonChiesta || AltraRipetizione.IsMatch(s) ? new Ripetizione(null, intera) { Chiesta = false } : null;

        // ---- da quando: "da domani", "dal 12 gennaio", "a partire da lunedì", "da gennaio", "dalla settimana prossima"
        Togli(ref s, @" (?:a partire|a cominciare|a incominciare|a iniziare|cominciando|incominciando|iniziando|partendo|a decorrere) (?=(?:da|dal|dalla|dalle|dall) )");
        // "dal 3 al 10", "dal 28 dicembre al 5 gennaio": il primo e' l'inizio, il secondo la fine
        Togli(ref s, @" dal (?:giorno )?(?<a>\d{1,2}|primo)(?: (?<ma>" + MESI + @"))? (?:fino )?al (?:giorno )?(?<b>\d{1,2})(?: (?<mb>" + MESI + @"))?(?: (?<anno>\d{4}))?(?= )", m =>
        {
            fino = "il " + m.Groups["b"].Value + (m.Groups["mb"].Success ? " " + m.Groups["mb"].Value : "") + (m.Groups["anno"].Success ? " " + m.Groups["anno"].Value : "");
            return daGiorno = true;
        }, m => $" il {m.Groups["a"].Value}{(m.Groups["ma"].Success ? " " + m.Groups["ma"].Value : m.Groups["mb"].Success && int.Parse(m.Groups["b"].Value) >= (GiornoDelMese(m.Groups["a"].Value) ?? 1) ? " " + m.Groups["mb"].Value : "")} ");
        // "da lunedì a venerdì", "da domani a domenica" (senza articolo: quel lunedi' e quel venerdi')
        Togli(ref s, @" da (?<a>oggi|domani|dopodomani|(?:" + GS + @")(?: prossim[oa])?) (?:fino )?a (?<b>domani|dopodomani|(?:" + GS + @")(?: prossim[oa])?)(?= )(?! \d)", m => { fino = m.Groups["b"].Value; return daGiorno = true; }, m => $" {m.Groups["a"].Value} ");
        // "dalla settimana prossima", "dal mese prossimo", "dall'anno prossimo"
        Togli(ref s, @" (?:da|dal|dalla|dalle|dall) (?:la |il |l )?(?:prossim[oa] (?<u>settimana|mese|anno)|(?<u>settimana|mese|anno) (?:prossim[oa]|che viene|ventur[oa]|nuov[oa]))(?= )", m => { da = m.Groups["u"].Value; return true; });
        // "da gennaio", "dal mese di marzo", "da marzo 2028"
        Togli(ref s, @" (?:da|dal mese di|dal) (?<m>" + MESI + @")(?: (?:del )?(?<anno>\d{4}))?(?= )", m => { da = m.Groups["m"].Value + (m.Groups["anno"].Success ? " " + m.Groups["anno"].Value : ""); return true; });
        // "da domani", "da lunedì", "da Natale": resta il giorno, che e' quello da cui comincia
        if (Togli(ref s, @" da (?=(?:oggi|domani|dopodomani|stasera|stamattina|domattina|questo|questa|natale|pasqua|pasquetta|capodanno|ferragosto|" + GS + @")\b)")) daGiorno = true;
        // "dal 5", "dal primo marzo", "dal 12 gennaio"
        if (Togli(ref s, @" dal (?:giorno )?(?=(?:\d{1,2}|primo)\b(?! ?[:.]\d))", _ => true, _ => " il ")) daGiorno = true;

        // ---- fino a quando: "fino al 30 marzo", "fino a Natale", "fino a fine mese", "fino a venerdì"
        if (fino == null && Regex.Match(s, @" (?:fino|sino|fin) (?<resto>.+)$") is { Success: true } mf)
        {
            var parole = mf.Groups["resto"].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            int i = 0;
            // (davanti: "a", "al", "alla"...; "alle" e' un'ora: "fino alle 10" non e' una data)
            if (i < parole.Length && Regex.IsMatch(parole[i], @"^(a|al|alla|allo|ad|ai|all)$")) i++;
            if (i + 1 < parole.Length && parole[i] is "tutto" or "tutta") i++;
            int inizio = i, ultimaVera = -1;
            for (; i < parole.Length; i++)
            {
                var w = parole[i];
                bool vera = Regex.IsMatch(w, @"^(?:\d{1,2}|\d{4}|" + GS + "|" + MESI + "|" + FESTE + @"|domani|dopodomani|oggi|ieri|stasera|fine|mese|anno|settimana)$") || GiornoDelMese(w) != null;
                if (vera) ultimaVera = i;
                else if (!Regex.IsMatch(w, @"^(?:il|lo|la|l|del|della|dello|dell|delle|di|giorno|prossimo|prossima)$")) break;
                else if (w is "prossimo" or "prossima") ultimaVera = i;
            }
            // (un numero da solo dopo "fino a" non basta: "fino a 10" potrebbe essere un'ora; "fino al 10" e' il giorno)
            bool soloNumero = ultimaVera == inizio && Regex.IsMatch(parole[inizio], @"^\d{1,2}$") && !Regex.IsMatch(mf.Value, @"^ (?:fino|sino|fin) al ");
            if (ultimaVera >= inizio && !soloNumero)
            {
                fino = string.Join(" ", parole[inizio..(ultimaVera + 1)]);
                s = s[..mf.Index] + " " + string.Join(" ", parole[(ultimaVera + 1)..]) + " ";
            }
        }
        // "per due settimane", "per 10 giorni", "per i prossimi tre mesi"
        if (fino == null)
            Togli(ref s, @" per (?:i prossimi |le prossime |i primi |le prime |altri |altre |ancora )?(?<n>\d{1,3}|[a-z]+) (?<u>giorn[oi]|settiman[ae]|mes[ei]|ann[oi])(?= )", m =>
            {
                int? n = m.Groups["n"].Value is "un" or "una" or "uno" ? 1 : Testo.Numero(m.Groups["n"].Value);
                if (n is not int q || q < 1) return false;
                per = (q, m.Groups["u"].Value[0] switch { 'g' => 'g', 's' => 's', 'm' => 'm', _ => 'a' });
                return true;
            });
        // "per tutto il mese", "per tutta la settimana", "per tutto gennaio"
        if (fino == null && per == null)
        {
            Togli(ref s, @" per tutt[oa] (?:il |la |l )(?<u>mese|settimana|anno)(?= )", m => { fino = "fine " + m.Groups["u"].Value; return true; });
            Togli(ref s, @" per tutto (?<m>" + MESI + @")(?= )", m => { fino = m.Groups["m"].Value; return true; });
        }
        Togli(ref s, @" (?:fino a nuovo ordine|per sempre|senza fine|senza scadenza|a tempo indeterminato)(?= )");

        // "ogni sera devo prendere le gocce": senza un'ora, "di sera" non e' nella frase che resta (c'e' in Parte, per l'ora detta dopo)
        if (parte != null && DataOra.Trova(s, new DateTime(2026, 1, 1, 12, 0, 0))?.HaOra != true)
            s = new Regex(Regex.Escape(ParteDetta(parte))).Replace(s, " ", 1);
        var resto = Regex.Replace(s, @"\s+", " ").Trim();
        if (!regolaDetta)
            // (solo l'inizio o la fine, per un impegno che si ripete gia')
            return fino != null || per != null || da != null || daGiorno ? new Ripetizione(null, resto) { Fino = fino, Per = per, Da = da, DaGiorno = daGiorno } : null;

        // un'altra ripetizione ancora ("ogni giorno ... tranne la domenica", "ogni lunedì e ogni due mesi"): cosi' non si sa segnare
        if (nonChiesta || eccezione || AltraRipetizione.IsMatch(s)) return new Ripetizione(null, intera) { Chiesta = false };

        Regola regola =
            giorni != 0 ? ((giorni & 127) == 127 && !passo2 ? new Regola(Frequenza.Giorno) : new Regola(Frequenza.Settimana, passo2 ? 2 : 1, giorni))
            : passo2 ? new Regola(Frequenza.Settimana, 2)
            : ogniAnno && meseAnno != null ? new Regola(Frequenza.Anno, 1, 0, giornoMese, meseAnno)
            : ogniMese && giornoMese != null ? new Regola(Frequenza.Mese, 1, 0, giornoMese)
            : ogniGiorno ? new Regola(Frequenza.Giorno)
            : ogniSettimana ? new Regola(Frequenza.Settimana)
            : ogniMese ? new Regola(Frequenza.Mese)
            : new Regola(Frequenza.Anno);
        return new Ripetizione(regola, resto) { Fino = fino, Per = per, Da = da, Parte = parte, DaGiorno = daGiorno };
    }

    /// <summary>Il giorno detto dopo "fino a" ("il 30 marzo", "natale", "fine mese", "marzo", "venerdi", "10"), contando da
    /// <paramref name="ora"/>: il primo che viene. Null se non si capisce.</summary>
    public static DateOnly? LeggiFine(string testo, DateTime ora)
    {
        var t = " " + Testo.Normalizza(testo) + " ";
        var oggi = DateOnly.FromDateTime(ora);
        static DateOnly UltimoDelMese(int anno, int mese) => new(anno, mese, DateTime.DaysInMonth(anno, mese));
        // "fine anno", "la fine dell'anno", "l'anno prossimo"
        if (Regex.Match(t, @"^ (?:la )?(?:fine (?:del |dell |delle |della |di )?)?(?:la |l )?(?:(?<p>prossimo) anno|anno(?<p> prossimo)?) $") is { Success: true } ma)
            return new DateOnly(oggi.Year + (ma.Groups["p"].Success ? 1 : 0), 12, 31);
        // "fine mese", "la fine del mese", "il mese prossimo"
        if (Regex.Match(t, @"^ (?:la )?(?:fine (?:del |di )?)?(?:il )?(?:(?<p>prossimo) mese|mese(?<p> prossimo)?) $") is { Success: true } mm)
        {
            var m0 = mm.Groups["p"].Success ? oggi.AddMonths(1) : oggi;
            return UltimoDelMese(m0.Year, m0.Month);
        }
        // "fine settimana", "la fine della settimana", "la settimana prossima": la domenica
        if (Regex.Match(t, @"^ (?:la )?(?:fine (?:della |di )?)?(?:la )?(?:(?<p>prossima) settimana|settimana(?<p> prossima)?) $") is { Success: true } ms)
            return oggi.AddDays((7 - (int)oggi.DayOfWeek) % 7 + (ms.Groups["p"].Success ? 7 : 0));
        // "marzo", "fine marzo", "la fine di marzo", "marzo 2028": l'ultimo giorno di quel mese
        if (Regex.Match(t, @"^ (?:la )?(?:fine (?:di |del mese di )?)?(?:il mese di )?(?<m>" + MESI + @")(?: (?:del )?(?<a>\d{4}))? $") is { Success: true } me)
        {
            int mese = Array.IndexOf(Testo.Mesi, me.Groups["m"].Value) + 1;
            int anno = me.Groups["a"].Success ? int.Parse(me.Groups["a"].Value) : mese < oggi.Month ? oggi.Year + 1 : oggi.Year;
            return UltimoDelMese(anno, mese);
        }
        // un giorno: "il 30 marzo", "natale", "venerdi", "domani", "10"
        var giorno = Regex.Replace(t.Trim(), @"^(?:giorno )?(\d{1,2})$", "il $1");
        if (GiornoDelMese(giorno) is int n && !Regex.IsMatch(giorno, @"^\d")) giorno = "il " + n;
        return DataOra.Trova(giorno, ora) is { HaData: true, Inesistente: null } d ? DateOnly.FromDateTime(d.Quando) : null;
    }

    /// <summary>La prima volta di un impegno che si ripete: dal giorno detto (o da oggi) in poi, a quell'ora; se cade oggi e
    /// l'ora e' gia' passata, la volta dopo. Da li' si contano le settimane di "una si' e una no". Null se la regola non e' completa.</summary>
    public static DateTime? PrimaVolta(Regola regola, DateOnly? dal, TimeSpan orario, DateTime ora)
    {
        var oggi = DateOnly.FromDateTime(ora);
        var da = dal is DateOnly d && d > oggi ? d : oggi;
        var ogniVolta = regola with { Passo = 1 };
        if (ogniVolta.Prossima(da) is not DateOnly g) return null;
        if (g.ToDateTime(TimeOnly.MinValue) + orario <= ora)
        {
            if (ogniVolta.Prossima(g.AddDays(1)) is not DateOnly dopo) return null;
            g = dopo;
        }
        return g.ToDateTime(TimeOnly.MinValue) + orario;
    }
}
