using System.Text.RegularExpressions;

namespace Ghiotto.Core;

/// <summary>Un periodo approssimativo detto a voce: "a novembre", "il mese scorso", "l'estate scorsa", "un paio di settimane fa".</summary>
public sealed record Periodo(DateTime Da, DateTime A, string Descrizione)
{
    /// <summary>Il periodo e' una festa il cui nome e' anche una parola qualunque ("natale", "pasqua", "ferragosto"): chi cerca
    /// "le mail di Natale" vuole quelle di quei giorni MA ANCHE quelle che ne parlano ("Auguri di Natale"). Qui c'e' la parola.</summary>
    public string? Festa { get; init; }

    /// <summary>Il periodo viene da un anno scritto DA SOLO, senza "del" o "nel" ("email 2026", "bolletta 2025"): qui c'e' l'anno.
    /// Da solo vale tutto quell'anno; con altre parole ("calendario 2026") valgono le mail di quell'anno e anche quelle che
    /// l'anno lo nominano (il "Calendario 2026" arrivato a dicembre 2025).</summary>
    public int? AnnoSolo { get; init; }

    static readonly string[] Mesi =
        { "gennaio", "febbraio", "marzo", "aprile", "maggio", "giugno", "luglio", "agosto", "settembre", "ottobre", "novembre", "dicembre" };
    const string M = "(gennaio|febbraio|marzo|aprile|maggio|giugno|luglio|agosto|settembre|ottobre|novembre|dicembre)";

    static int Mese(string n) => Array.IndexOf(Mesi, n) + 1;

    /// <summary>"novembre", "a novembre" senza anno ("2025", "scorso", "quest'anno"): bisogna chiedere l'anno.</summary>
    public static bool MeseSenzaAnno(string frase)
    {
        var s = " " + Testo.Normalizza(frase) + " ";
        return Regex.IsMatch(s, $@"\b{M}\b") && !Regex.IsMatch(s, @"\b(20\d\d|scors\w*|passat\w*|quest\w*|prossim\w*)\b|\btra \w+ e \b|\bda \w+ a \b");
    }

    /// <summary>"quest'anno" -> 2026, "l'anno scorso" -> 2025, "2024" -> 2024; null se non e' un anno.</summary>
    public static int? Anno(string risposta, DateTime ora)
    {
        var s = Testo.Normalizza(risposta);
        if (Regex.Match(s, @"\b(20\d\d)\b") is { Success: true } m) return int.Parse(m.Groups[1].Value);
        if (Regex.IsMatch(s, @"\b(quest|questo anno|anno corrente|questanno)")) return ora.Year;
        if (Regex.IsMatch(s, @"\b(due anni fa|di due anni fa)\b")) return ora.Year - 2;
        if (Regex.IsMatch(s, @"\b(scorso|passato|l anno prima|anno fa)\b")) return ora.Year - 1;
        return null;
    }

    /// <summary>Il numero del mese se la frase e' solo un mese ("gennaio", "a gennaio", "gli impegni di gennaio 2027").</summary>
    public static (int mese, int? anno)? SoloMese(string frase)
    {
        // un mese (e magari l'anno) e intorno solo parole "da impegni": "per gli appuntamenti di gennaio",
        // "fammi vedere cosa ho a gennaio 2027". Se c'e' altro ("ricordami di pagare a gennaio") non e' questo.
        var s = Testo.Normalizza(frase).Trim(' ', '.', '?', '!');
        var parole = Regex.Matches(s, @"[a-z0-9]+").Select(x => x.Value).ToList();
        var mesi = parole.Where(w => Array.IndexOf(Testo.Mesi, w) >= 0).ToList();
        if (mesi.Count != 1) return null;
        int? anno = null;
        foreach (var w in parole)
        {
            if (w == mesi[0] || Riempitivi.Contains(w)) continue;
            if (Regex.IsMatch(w, @"^20\d\d$") && anno == null) { anno = int.Parse(w); continue; }
            return null;
        }
        return (Array.IndexOf(Testo.Mesi, mesi[0]) + 1, anno);
    }

    static readonly HashSet<string> Riempitivi = new((
        "a ad di del della dello per in nel nella mese il lo la i gli le e c ci mi me che cosa cos quali quale ho abbiamo " +
        "impegni impegno appuntamenti appuntamento cose da fare mostrami mostra fammi vedere dimmi dici elenca leggimi leggi " +
        "miei mie mio mia sono tutti tutte quelli quelle puoi potresti vorrei sapere voglio ehi ghiotto ok allora e poi anche prossimo questo quest").Split(' '));

    /// <summary>Il mese passato piu' vicino con quel nome (a dicembre, "a novembre" e' quest'anno; a febbraio e' l'anno scorso).</summary>
    static DateTime InizioMese(int mese, int? anno, DateTime ora)
    {
        var a = anno ?? (mese <= ora.Month ? ora.Year : ora.Year - 1);
        return new DateTime(a, mese, 1);
    }

    static int Numero(string s) => int.TryParse(s, out var n) ? n : Testo.Numero(s) ?? (s is "un" or "uno" or "una" ? 1 : s == "paio" ? 2 : s == "qualche" ? 3 : 0);

    /// <summary>Cerca un periodo nella frase; null se non ce n'e'.</summary>
    // un punto nel tempo dentro una frase: "3 febbraio 2021", "febbraio 2021", "febbraio", "2021", "oggi"
    static readonly Regex Punto = new($@"(?:(\d{{1,2}}|primo) (?:di )?)?{M}(?: (?:del |dello |dell anno )?((?:19|20)\d\d))?|(?<![\d:] ?)\b((?:19|20)\d\d)\b|\b(oggi|adesso|ora|ieri)\b");
    sealed record Pt(int? Giorno, int? Mese, int? Anno, bool Oggi, bool Ieri, int Inizio, int Fine);

    /// <summary>Due date nella stessa frase ("da ... a ...", "tra ... e ...", "dal ... al ...", o messe una dopo l'altra) = tutto quello che c'e' in mezzo.
    /// Anche "da febbraio 2021 in poi", "dopo febbraio 2021", "fino a marzo 2022", "prima di marzo 2022".</summary>
    static Periodo? Intervallo(string s, DateTime ora)
    {
        var oggi = ora.Date;
        // "dal 3 al 10 marzo (2022)"
        var g = Regex.Match(s, $@" (?:dal|dall|da|tra il|fra il|tra|fra) (\d{{1,2}}|primo) (?:al|all|a|e il|e l|e|fino al) (\d{{1,2}}) (?:di )?{M}(?: (?:del )?((?:19|20)\d\d))? ");
        if (g.Success)
        {
            int g1 = g.Groups[1].Value == "primo" ? 1 : int.Parse(g.Groups[1].Value), g2 = int.Parse(g.Groups[2].Value), me = Mese(g.Groups[3].Value);
            var m0 = InizioMese(me, g.Groups[4].Success ? int.Parse(g.Groups[4].Value) : null, ora);
            int ult = DateTime.DaysInMonth(m0.Year, me);
            if (g1 >= 1 && g1 <= g2 && g2 <= ult)
                return new(m0.AddDays(g1 - 1), m0.AddDays(g2), $"dal {g1} al {g2} {g.Groups[3].Value}{(g.Groups[4].Success ? " " + g.Groups[4].Value : "")}");
        }
        var pt = new List<Pt>();
        foreach (Match x in Punto.Matches(s))
        {
            if (x.Groups[5].Success)
            {   // "ora"/"adesso"/"oggi" contano solo come fine ("da marzo a oggi", "fino ad adesso")
                if (!Regex.IsMatch(s[..x.Index], @" (a|ad|al|fino a|fino ad|e) $")) continue;
                pt.Add(new(null, null, null, x.Groups[5].Value != "ieri", x.Groups[5].Value == "ieri", x.Index, x.Index + x.Length));
            }
            else if (x.Groups[4].Success) pt.Add(new(null, null, int.Parse(x.Groups[4].Value), false, false, x.Index, x.Index + x.Length));
            else pt.Add(new(x.Groups[1].Success ? (x.Groups[1].Value == "primo" ? 1 : int.Parse(x.Groups[1].Value)) : null, Mese(x.Groups[2].Value),
                            x.Groups[3].Success ? int.Parse(x.Groups[3].Value) : null, false, false, x.Index, x.Index + x.Length));
        }
        static string Nome(Pt p) => p.Oggi ? "oggi" : p.Ieri ? "ieri" : ((p.Giorno != null ? p.Giorno + " " : "") + (p.Mese != null ? Mesi[p.Mese.Value - 1] + (p.Anno != null ? " " : "") : "") + p.Anno).Trim();
        // inizio e fine (esclusa) di un punto, dato l'anno
        (DateTime da, DateTime a)? Lim(Pt p, int anno)
        {
            if (p.Oggi) return (oggi, oggi.AddDays(1));
            if (p.Ieri) return (oggi.AddDays(-1), oggi);
            if (p.Mese == null) return (new DateTime(anno, 1, 1), new DateTime(anno + 1, 1, 1));
            var m1 = new DateTime(anno, p.Mese.Value, 1);
            if (p.Giorno is int gg) return gg >= 1 && gg <= DateTime.DaysInMonth(anno, p.Mese.Value) ? (m1.AddDays(gg - 1), m1.AddDays(gg)) : null;
            return (m1, m1.AddMonths(1));
        }
        if (pt.Count == 2)
        {
            var (p1, p2) = (pt[0], pt[1]);
            var prima = s[..p1.Inizio]; var mezzo = s[p1.Fine..p2.Inizio].Trim();
            bool conDa = Regex.IsMatch(prima, @" (da|dal|dall|dallo|dalla|tra|fra|tra il|fra il|tra l|fra l|dal mese di|a partire da|a partire dal) $");
            bool sep = Regex.IsMatch(mezzo, @"^(a|ad|al|all|allo|alla|e|e il|e l|e a|fino a|fino al|fino ad|sino a|sino al|al mese di)$");
            // "febbraio 2021 marzo 2022" (uno dopo l'altro): vale se almeno il primo ha l'anno o sono due mesi
            bool attaccati = mezzo.Length == 0 && !p1.Oggi && !p2.Oggi && (p1.Anno != null || p1.Mese != null && p2.Mese != null) && !(p1.Mese == null && p2.Mese != null && p2.Giorno == null && p2.Anno == null);
            // due mesi senza nessun anno li tratta gia' la regola di sotto ("tra settembre e ottobre")
            bool nessunAnno = p1.Anno == null && p2.Anno == null && p1.Giorno == null && p2.Giorno == null && !p2.Oggi && !p2.Ieri;
            if ((sep || attaccati) && !(nessunAnno && sep && conDa) && !(p1.Mese == null && p1.Anno == null))
            {
                int a2 = p2.Anno ?? (p2.Oggi || p2.Ieri ? oggi.Year : p1.Anno ?? (p2.Mese is int mm ? InizioMese(mm, null, ora).Year : oggi.Year));
                if (p2.Anno == null && p1.Anno != null && !p2.Oggi && !p2.Ieri && Lim(p1, p1.Anno.Value) is { } l1a && Lim(p2, a2) is { } l2a && l2a.a <= l1a.da) a2++;
                int a1 = p1.Anno ?? a2;
                if (Lim(p1, a1) is { } l1 && Lim(p2, a2) is { } l2)
                {
                    if (p1.Anno == null && l1.da >= l2.a) { a1--; if (Lim(p1, a1) is { } l1b) l1 = l1b; }
                    if (l1.da < l2.a)
                        return new(l1.da, l2.a, $"{(p1.Giorno != null ? "dal" : "da")} {Nome(p1 with { Anno = p1.Anno ?? (p2.Anno != null && a1 != a2 ? a1 : null) })} {(p2.Giorno != null ? "al" : p2.Mese == null && !p2.Oggi && !p2.Ieri ? "al" : "a")} {Nome(p2)}");
                }
            }
        }
        if (pt.Count == 1 && !pt[0].Oggi && !pt[0].Ieri)
        {
            var p = pt[0]; var prima = s[..p.Inizio]; var dopo = s[p.Fine..];
            int anno = p.Anno ?? (p.Mese is int mm ? InizioMese(mm, null, ora).Year : oggi.Year);
            if (Lim(p, anno) is { } l)
            {
                // "da febbraio 2021 in poi", "dopo febbraio 2021", "a partire da marzo"
                if (Regex.IsMatch(prima, @" (dopo|dopo il|dopo l|a partire da|a partire dal|successiv[ei] a|successiv[ei] al) $")
                    || Regex.IsMatch(prima, @" (da|dal|dall) $") && Regex.IsMatch(dopo, @"^ (in poi|in avanti|a oggi|ad oggi|fino a oggi|fino ad oggi|a adesso|ad adesso|fino a adesso|fino ad adesso) "))
                {
                    var da = Regex.IsMatch(prima, @" dopo( il| l)? $") ? l.a : l.da;
                    if (da <= oggi) return new(da, oggi.AddDays(1), $"da {Nome(p)} in poi");
                }
                // "fino a marzo 2022", "prima di marzo 2022", "entro marzo"
                if (Regex.IsMatch(prima, @" (fino a|fino al|fino ad|sino a|sino al|entro|entro il) $")) return new(new DateTime(1990, 1, 1), l.a, $"fino a {Nome(p)}");
                if (Regex.IsMatch(prima, @" (prima di|prima del|prima dell|precedenti a|precedenti al|antecedenti a) $")) return new(new DateTime(1990, 1, 1), l.da, $"prima di {Nome(p)}");
            }
        }
        return null;
    }

    /// <summary>Un anno scritto da solo in mezzo alla frase, senza "del" o "nel" ("email 2026", "le mail 2025 di enel"): per chi
    /// cerca nella posta e' quell'anno, non la parola "2026" (che c'e' nelle mail dell'anno prima: "tariffe 2026"). Vale per gli
    /// anni che ci sono gia' stati, dal 1990 a quello in corso (una mail dell'anno prossimo non puo' esserci: li' resta una
    /// parola), e solo se nella frase l'anno e' uno. Va chiesto DOPO <see cref="Trova"/>: "dicembre 2025", "dal 2020 al 2022"
    /// sono gia' periodi per conto loro.</summary>
    public static Periodo? AnnoDaSolo(string frase, DateTime ora)
    {
        var s = " " + Regex.Replace(Regex.Replace(Testo.Normalizza(frase), @"[^a-z0-9]+", " "), @"\s+", " ").Trim() + " ";
        var anni = Regex.Matches(s, @"(?<= )(?:19|20)\d\d(?= )");
        if (anni.Count != 1) return null;
        int y = int.Parse(anni[0].Value);
        if (y < 1990 || y > ora.Year) return null;
        return new(new DateTime(y, 1, 1), new DateTime(y + 1, 1, 1), $"nel {y}") { AnnoSolo = y };
    }

    public static Periodo? Trova(string frase, DateTime ora)
    {
        // "quest'anno", "quest'estate": l'apostrofo rimasto e' uno spazio (come si dice a voce)
        var s = " " + Regex.Replace(Testo.Normalizza(frase).Replace('\'', ' '), @"\s+", " ").Trim() + " ";
        var oggi = ora.Date;
        Match m;

        // "da febbraio 2021 a marzo 2022", "febbraio 2021, marzo 2022", "dal 3 al 10 marzo", "dal 2020 al 2022", "da marzo 2021 a oggi"
        if (Intervallo(s, ora) is Periodo tra) return tra;

        // "tra settembre e ottobre", "da settembre a novembre"
        m = Regex.Match(s, $@" (?:tra|fra|da|dal mese di) {M} (?:e|a|al mese di) {M}(?: (\d{{4}}))? ");
        if (m.Success)
        {
            int? anno = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : null;
            var a1 = InizioMese(Mese(m.Groups[2].Value), anno, ora);
            var d1 = new DateTime(a1.Year, Mese(m.Groups[1].Value), 1);
            if (d1 > a1) d1 = d1.AddYears(-1);
            return new(d1, a1.AddMonths(1), $"tra {m.Groups[1].Value} e {m.Groups[2].Value}");
        }
        // "inizio novembre", "fine ottobre", "a meta novembre", "a novembre", "nel novembre 2025", "di ottobre"
        m = Regex.Match(s, $@" (?:(inizio|fine|meta|primi di|ultimi di|primi giorni di|fine del mese di) (?:di )?)?{M}(?: (?:del |dello )?(\d{{4}}))?(?: (?:dell |delle |della |del )?(anno )?(scorso|passato))? ");
        if (m.Success)
        {
            int? anno = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : m.Groups[4].Success ? ora.Year - 1 : null;
            var mese = Mese(m.Groups[2].Value);
            var d = InizioMese(mese, anno, ora);
            if (m.Groups[5].Success && anno == null && d.Year == ora.Year && mese == ora.Month) d = d.AddYears(-1);
            var fine = d.AddMonths(1);
            var parte = m.Groups[1].Value;
            var nome = m.Groups[2].Value + (anno != null ? " " + anno : "");
            return parte switch
            {
                "inizio" or "primi di" or "primi giorni di" => new(d.AddDays(-3), d.AddDays(12), $"a inizio {nome}"),
                "fine" or "ultimi di" or "fine del mese di" => new(fine.AddDays(-12), fine.AddDays(3), $"a fine {nome}"),
                "meta" => new(d.AddDays(8), d.AddDays(23), $"a metà {nome}"),
                _ => new(d, fine, $"{(Regex.IsMatch(nome, "^[aeiou]") ? "ad" : "a")} {nome}"),
            };
        }
        // anno: "nel 2024", "del 2025"
        m = Regex.Match(s, @" (?:nel|del|anno) (20\d\d) ");
        if (m.Success) { var y = int.Parse(m.Groups[1].Value); return new(new DateTime(y, 1, 1), new DateTime(y + 1, 1, 1), $"nel {y}"); }
        // l'anno da solo, senza preposizione ("2025", "il 2025"): tutto quell'anno (non una parola da cercare)
        m = Regex.Match(s, @"^ (?:(?:il|l|la|nel|nell|nelle|del|dell|delle|di|anno|per il) )*((?:19|20)\d\d) $");
        if (m.Success) { var y = int.Parse(m.Groups[1].Value); return new(new DateTime(y, 1, 1), new DateTime(y + 1, 1, 1), $"nel {y}"); }

        if (Regex.IsMatch(s, @" (oggi|stamattina|stamani|stasera) ")) return new(oggi, oggi.AddDays(1), "oggi");
        // ("l'altro ieri" va guardato prima di "ieri": senno' valeva come ieri)
        if (Regex.IsMatch(s, @" (avantieri|altro ieri|laltro ieri|la altro ieri) ")) return new(oggi.AddDays(-2), oggi.AddDays(-1), "l'altro ieri");
        if (Regex.IsMatch(s, @" ieri ")) return new(oggi.AddDays(-1), oggi, "ieri");
        var lun = oggi.AddDays(-(((int)oggi.DayOfWeek + 6) % 7));
        if (Regex.IsMatch(s, @" (questa settimana|in settimana) ")) return new(lun, oggi.AddDays(1), "questa settimana");
        if (Regex.IsMatch(s, @" (la )?settimana (scorsa|passata) ")) return new(lun.AddDays(-7), lun, "la settimana scorsa");
        var mese1 = new DateTime(ora.Year, ora.Month, 1);
        if (Regex.IsMatch(s, @" (questo mese|in questo mese) ")) return new(mese1, oggi.AddDays(1), "questo mese");
        if (Regex.IsMatch(s, @" (il )?mese (scorso|passato) ")) return new(mese1.AddMonths(-1), mese1, "il mese scorso");
        var anno1 = new DateTime(ora.Year, 1, 1);
        if (Regex.IsMatch(s, @" (questo anno|questanno|quest anno|nel corso di questo anno) ")) return new(anno1, oggi.AddDays(1), "quest'anno");
        if (Regex.IsMatch(s, @" (la |l )?anno (scorso|passato) ")) return new(anno1.AddYears(-1), anno1, "l'anno scorso");

        // stagioni: "in estate", "l'estate scorsa", "a natale"
        m = Regex.Match(s, @" (estate|inverno|primavera|autunno|natale|ferragosto|pasqua)( scors[oa]| passat[oa])? ");
        if (m.Success)
        {
            var (m1, durata) = m.Groups[1].Value switch
            {
                "estate" => (6, 3), "autunno" => (9, 3), "primavera" => (3, 3), "inverno" => (12, 3), "natale" => (12, 1),
                "ferragosto" => (8, 1), _ => (3, 2),
            };
            var d = new DateTime(ora.Year, m1, 1);
            if (d > oggi) d = d.AddYears(-1);
            if (m.Groups[2].Success && d.AddMonths(durata) > oggi) d = d.AddYears(-1);
            if (m.Groups[1].Value == "natale") return new(d.AddDays(14), d.AddDays(37), "a Natale") { Festa = "natale" };
            if (m.Groups[1].Value == "ferragosto") return new(d.AddDays(9), d.AddDays(22), "a Ferragosto") { Festa = "ferragosto" };
            if (m.Groups[1].Value == "pasqua") return new(d, d.AddMonths(durata), "a Pasqua") { Festa = "pasqua" };
            return new(d, d.AddMonths(durata), "in " + m.Groups[1].Value);
        }

        // "ultimi 10 giorni", "nelle ultime due settimane", "negli ultimi tre mesi"
        m = Regex.Match(s, @" ultim[ie] (\d+|[a-z]+) (giorni|settimane|mesi) ");
        if (m.Success && Numero(m.Groups[1].Value) is int n && n > 0)
        {
            var da = m.Groups[2].Value switch { "giorni" => oggi.AddDays(-n), "settimane" => oggi.AddDays(-7 * n), _ => oggi.AddMonths(-n) };
            // ("nelle ultime 2 settimane": prima diceva "negli ultimi 2 settimane")
            return new(da, oggi.AddDays(1), $"{(m.Groups[2].Value == "settimane" ? "nelle ultime" : "negli ultimi")} {n} {m.Groups[2].Value}");
        }
        // "nell'ultimo mese", "dell'ultima settimana", "l'ultimo anno": al singolare, senza numero
        m = Regex.Match(s, @" ultim[oa] (mese|settimana|anno) ");
        if (m.Success)
            return m.Groups[1].Value switch
            {
                "settimana" => new(oggi.AddDays(-7), oggi.AddDays(1), "nell'ultima settimana"),
                "mese" => new(oggi.AddDays(-30), oggi.AddDays(1), "nell'ultimo mese"),
                _ => new(oggi.AddMonths(-12), oggi.AddDays(1), "nell'ultimo anno"),
            };
        // "una settimana fa", "un paio di mesi fa", "tre giorni fa", "qualche giorno fa"
        m = Regex.Match(s, @" (\d+|[a-z]+)(?: di)? (giorni|giorno|settimane|settimana|mesi|mese|anni|anno) fa ");
        if (m.Success && Numero(m.Groups[1].Value) is int k && k > 0)
        {
            var u = m.Groups[2].Value;
            if (u.StartsWith("giorn")) { var c = oggi.AddDays(-k); return new(c.AddDays(-Math.Max(2, k / 2)), c.AddDays(Math.Max(2, k / 2) + 1), $"circa {k} giorni fa"); }
            if (u.StartsWith("settiman")) { var c = oggi.AddDays(-7 * k); return new(c.AddDays(-5), c.AddDays(6), k == 1 ? "circa una settimana fa" : $"circa {k} settimane fa"); }
            if (u.StartsWith("mes")) { var c = oggi.AddMonths(-k); return new(c.AddDays(-20), c.AddDays(21), k == 1 ? "circa un mese fa" : $"circa {k} mesi fa"); }
            { var c = oggi.AddYears(-k); return new(c.AddMonths(-4), c.AddMonths(4), k == 1 ? "circa un anno fa" : $"circa {k} anni fa"); }
        }
        if (Regex.IsMatch(s, @" (di recente|recentemente|ultimamente|negli ultimi giorni|in questi giorni|da poco) "))
            return new(oggi.AddDays(-30), oggi.AddDays(1), "di recente");
        return null;
    }
}
