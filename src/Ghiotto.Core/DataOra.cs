using System.Text.RegularExpressions;

namespace Ghiotto.Core;

/// <summary>Risultato della lettura di data/ora da una frase.</summary>
public sealed record DataTrovata(DateTime Quando, bool HaOra, bool HaData, string Resto, TimeSpan? Preavviso)
{
    /// <summary>"il 16" detto quando il 16 di questo mese e' gia' passato: si e' preso quello del mese dopo (va confermato).</summary>
    public int? GiornoPassato { get; init; }
    /// <summary>La parte del giorno detta senza l'ora ("stasera", "domani mattina"): "pm", "am" o "notte".
    /// Serve quando l'ora arriva dopo ("A che ora?" -> "alle 9" = le 21).</summary>
    public string? Parte { get; init; }
    /// <summary>Solo il mese, senza il giorno ("a novembre ho rinnovato la patente"): vale per le cose gia' fatte.</summary>
    public bool MeseSolo { get; init; }
    /// <summary>Il giorno detto non esiste ("30 febbraio", "31 aprile", "il 32"): non si segna un altro giorno al suo posto, si chiede.</summary>
    public string? Inesistente { get; init; }
    /// <summary>Un periodo passato detto senza il giorno ("la settimana scorsa", "il mese scorso", "l'anno scorso"): vale per le
    /// cose gia' fatte; Quando e' un giorno di quel periodo e qui ci sono le parole dette (per ripeterle).</summary>
    public string? PeriodoDetto { get; init; }
    /// <summary>"dalle 10 alle 12": l'ora in cui finisce (l'inizio e' Quando).</summary>
    public TimeSpan? Fine { get; init; }
    /// <summary>Un'ora tra l'una e le sette detta senza dire se di mattina o di sera ("alle 7", "alle 5 e mezza", "alle 7 meno un
    /// quarto"): Quando ha quella del pomeriggio, come sempre, ma chi segna o sposta un appuntamento chiede "Di mattina o di sera?".
    /// Non lo e' con la parte del giorno ("alle 7 di sera", "stasera", "domattina"), con le parole che la dicono gia' (la sveglia,
    /// il prelievo, il treno, la cena) e con l'ora scritta a 24 ore ("alle 17", "alle 05:30" = di mattina).</summary>
    public bool OraIncerta { get; init; }
    /// <summary>"lunedi' 22" (anche col mese: "lunedi' 22 dicembre") quando quel 22 NON e' un lunedi': il giorno della settimana
    /// (0 = domenica), il numero, e il mese e l'anno se sono stati detti. Quando resta quello di sempre (il primo 22 che cade di
    /// lunedi', o il 22 di quel mese); chi segna o sposta un appuntamento chiede quale dei due (DataOra.DueGiorni).</summary>
    public (int Giorno, int Numero, int? Mese, int? Anno)? NomeENumero { get; init; }
}

/// <summary>
/// Capisce date e orari detti a voce in italiano:
/// "giovedì 18 alle dieci", "domani alle 15 e 30", "il 3 aprile all'una", "tra mezz'ora",
/// "alle sei meno dieci di sera", "stasera alle 8", "a mezzogiorno", "avvisami un'ora prima".
/// Restituisce anche il testo rimasto (il titolo dell'impegno).
/// </summary>
public static class DataOra
{
    const string NUM = @"(\d{1,2}|[a-z]+)";

    public static DataTrovata? Trova(string frase, DateTime ora) => Trova(frase, ora, false);

    /// <summary>passato: la frase racconta una cosa gia' fatta ("lunedi' ho portato la macchina dal meccanico",
    /// "il 3 dicembre ho fatto il vaccino"): un giorno gia' passato resta quello passato, non diventa il prossimo.</summary>
    public static DataTrovata? Trova(string frase, DateTime ora, bool passato)
    {
        var s = Feste(" " + Testo.Normalizza(frase) + " ", ora);
        // "domani l'altro", "posdomani", "dopo domani" = dopodomani; "ieri l'altro" = l'altro ieri
        s = Regex.Replace(s, @" (?:domani (?:l|la) altro|posdomani|dopo domani) ", " dopodomani ");
        s = Regex.Replace(s, @" ieri (?:l|la) altro ", " altro ieri ");
        // "la settimana prossima martedi'", "la prossima settimana di giovedi'" = "martedi' della settimana prossima"
        s = Regex.Replace(s, @" (?:(?:la|nella|per la|della) )?(prossima settimana|settimana prossima|settimana che viene),? (?:(?:di|il|al|a) )?(lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica) ", " $2 della $1 ");
        // "domani alle 10, no, alle 11": vale l'ultima ("no", "anzi", "cioe'" correggono quella prima)
        s = Regex.Replace(s, @" (?:alle|all|a) [a-z0-9]+(?: e (?:mezza|un quarto|tre quarti|[a-z0-9]+))? (?:no|anzi|cioe|no anzi|anzi no|no no) (?=(?:alle|all|a mezzogiorno|a mezzanotte) )", " ");
        s = Regex.Replace(s, @" (?:oggi|domani|dopodomani|lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica) (?:no|anzi|cioe|no anzi|anzi no|no no) (?=(?:oggi|domani|dopodomani|lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica) )", " ");
        // "invece che domani e' dopodomani", "invece di lunedi' martedi'": quello dopo "invece che" e' il vecchio
        s = Regex.Replace(s, @" invece (?:che|di|del) (?:oggi|domani|dopodomani|lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica|il \d{1,2}|alle \S+)(?: e)? ", " ");
        // "a febbraio il 3", "febbraio il 3" -> "il 3 febbraio"
        s = Regex.Replace(s, @" (?:a |ad |in |di |nel mese di )?(gennaio|febbraio|marzo|aprile|maggio|giugno|luglio|agosto|settembre|ottobre|novembre|dicembre),? il (\d{1,2}) ", " il $2 $1 ");
        // "dell'anno prossimo", "del prossimo anno": il mese detto e' comunque il prossimo
        s = Regex.Replace(s, @" (?:delle |dell |dello |del |la |l |nel |nell |nelle )?(?:anno prossimo|prossimo anno) ", " ");
        // "a ora di pranzo", "all'ora di cena": le 13 e le 20
        s = Regex.Replace(s, @" (?:a|all|alla|alle|verso|per)\s?(?:l )?ora di pranzo ", " alle 13 ");
        s = Regex.Replace(s, @" (?:a|all|alla|alle|verso|per)\s?(?:l )?ora di cena ", " alle 20 ");
        // "a fine mese", "a meta' gennaio", "a inizio febbraio": un giorno preciso (l'ultimo, il 15, il primo)
        s = Regex.Replace(s, @" (?:a |alla |per )?fine (?:del )?mese ", m => { var u = new DateTime(ora.Year, ora.Month, DateTime.DaysInMonth(ora.Year, ora.Month)); return $" il {u.Day} {Mesi[u.Month - 1]} "; });
        s = Regex.Replace(s, @" (?:a |alla |per )?(?:meta|metà) (?:di )?(gennaio|febbraio|marzo|aprile|maggio|giugno|luglio|agosto|settembre|ottobre|novembre|dicembre) ", " il 15 $1 ");
        s = Regex.Replace(s, @" (?:a |all |per )?inizio (?:di )?(gennaio|febbraio|marzo|aprile|maggio|giugno|luglio|agosto|settembre|ottobre|novembre|dicembre) ", " il 1 $1 ");
        s = Regex.Replace(s, @" (?:a |alla |per )?fine (gennaio|febbraio|marzo|aprile|maggio|giugno|luglio|agosto|settembre|ottobre|novembre|dicembre) ", m => { var mi = Array.IndexOf(Mesi, m.Groups[1].Value) + 1; var an = mi < ora.Month ? ora.Year + 1 : ora.Year; return $" il {DateTime.DaysInMonth(an, mi)} {m.Groups[1].Value} "; });
        // "domani domani alle 10": il riconoscimento a volte ripete una parola
        s = Regex.Replace(s, @" (oggi|domani|dopodomani|stasera|stamattina|lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica|alle|il)(?: \1)+ ", " $1 ");
        // "ogni 5 del mese", "il 5 di ogni mese": per ora vale il prossimo 5
        s = Regex.Replace(s, @" (?:ogni|tutti i) (\d{1,2}) (?:del|di ogni|di) mese ", " il $1 ");
        s = Regex.Replace(s, @" il (\d{1,2}) di ogni mese ", " il $1 ");
        // "non e' piu' domani ma giovedi'", "non e' piu' alle 10 ma alle 11": quella vecchia non conta
        s = Regex.Replace(s, @" non (?:e |e piu |piu )(?:(?:oggi|domani|dopodomani|lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica|il \d{1,2}|alle \S+|a mezzogiorno)(?: \S+)?) (?:ma|e|bensi) ", " ");
        TimeSpan? preavviso = null;
        // "domani alle 10 il dentista, ma avvisami alle 9": il promemoria a un'ora precisa
        TimeSpan? avvisoAlle = null;
        if (Regex.Match(s, @" (?:ma |e |pero )?(?:avvisami|avvertimi|ricordamelo|ricordamela|dimmelo|chiamami) (?:gia )?(alle \S+(?: e (?:mezza|un quarto|tre quarti|\S+))?|all una(?: e mezza)?|a mezzogiorno)(?: di (?:mattina|sera|pomeriggio))? ") is { Success: true } av
            && !Regex.IsMatch(s[..av.Index], @"^\s*$") && Trova(av.Groups[1].Value, ora.Date) is { HaOra: true } ta)
        {
            avvisoAlle = ta.Quando.TimeOfDay;
            s = s.Remove(av.Index, av.Length).Insert(av.Index, " ");
        }
        s = TogliAnticipo(s, ref preavviso);

        string? periodoDetto = null; (int h, int m)? fine = null;
        DateOnly? data = null; int? hh = null, mm = null; bool pm = false, am = false, notte = false, relativo = false, oggiPerNome = false, menoOtto = false, meseSolo = false; int? giornoPassato = null; string? inesistente = null;
        // l'ora scritta con lo zero davanti ("05:30", "alle 07") e' a 24 ore: di mattina; l'ora tra l'una e le sette senza mattina/sera
        bool conZero = false, oraIncerta = false; (int, int, int?, int?)? nomeENumero = null;
        static bool Zero(string cifre) => cifre.Length == 2 && cifre[0] == '0';
        DateTime? assoluto = null;

        // "tra le 9 e le 10" = alle 9; "entro le 12" = alle 12; "entro venerdi'" = venerdi'
        s = Regex.Replace(s, @" (?:tra|fra) le (\S+(?: e (?:mezza|un quarto|\S+))?) e le \S+(?: e (?:mezza|un quarto))? ", " alle $1 ");
        s = Regex.Replace(s, @" (?:entro|non oltre|prima del?le) le ", " alle ");
        s = Regex.Replace(s, @" entro (?:il )?mezzogiorno ", " a mezzogiorno ");
        s = Regex.Replace(s, @" entro (?=(?:il |la |l |questo |questa |stasera|oggi|domani|dopodomani|lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica|fine|\d))", " ");
        // "a fine mese", "alla fine del mese": l'ultimo giorno del mese; "il primo del mese", "ai primi del mese": il primo del mese dopo
        s = Togli(s, @" (?:a |alla |per )?fine (?:del )?mese | alla fine del mese ", m =>
        { var d0 = DateOnly.FromDateTime(ora); data = new DateOnly(d0.Year, d0.Month, DateTime.DaysInMonth(d0.Year, d0.Month)); });
        // "il 20 del mese prossimo", "il mese prossimo il 5": quel giorno del mese dopo
        s = Togli(s, @" (?:(?:il|per il|al) )?(\d{1,2}|[a-z]+) (?:del|di|nel) (?:mese prossimo|prossimo mese) | (?:(?:il|nel|del|per il) )?(?:mese prossimo|prossimo mese),? (?:il|al) (\d{1,2}|[a-z]+) ", m =>
        {
            if (Testo.Numero(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value) is not int g || g < 1 || g > 31) return false;
            var d0 = DateOnly.FromDateTime(ora).AddMonths(1);
            data = new DateOnly(d0.Year, d0.Month, Math.Min(g, DateTime.DaysInMonth(d0.Year, d0.Month))); return true;
        });
        // "due giorni fa", "una settimana fa", "tre mesi fa"
        s = Togli(s, @" (un|una|\d+|[a-z]+) (giorni|giorno|settimane|settimana|mesi|mese|anni|anno) fa ", m =>
        {
            if (Num(m.Groups[1].Value) is not int n || n < 1) return false;
            var u = m.Groups[2].Value;
            data = DateOnly.FromDateTime(u.StartsWith("giorn") ? ora.AddDays(-n) : u.StartsWith("settiman") ? ora.AddDays(-7 * n) : u.StartsWith("mes") ? ora.AddMonths(-n) : ora.AddYears(-n));
            return true;
        });
        // "la settimana scorsa ho cambiato le gomme", "il mese scorso ho fatto la revisione": per le cose gia' fatte,
        // un giorno di quel periodo (le parole non restano nel testo)
        if (passato && data == null)
        {
            s = Togli(s, @" (?:(?:la|nella|durante la|della) )?(?:settimana (?:scorsa|passata)|(?:scorsa|passata) settimana) ", m =>
            { data = DateOnly.FromDateTime(ora.AddDays(-7)); periodoDetto = "la settimana scorsa"; });
            if (data == null) s = Togli(s, @" (?:(?:il|nel|durante il|del) )?(?:mese (?:scorso|passato)|(?:scorso|passato) mese) ", m =>
            { data = DateOnly.FromDateTime(ora.AddMonths(-1)); periodoDetto = "il mese scorso"; });
            if (data == null) s = Togli(s, @" (?:(?:l|la|lo|nel|nell|nelle|durante l|durante la|dell|delle) )?(?:anno (?:scorso|passato)|(?:scorso|passato) anno) ", m =>
            { data = DateOnly.FromDateTime(ora.AddYears(-1)); periodoDetto = "l'anno scorso"; });
        }
        s = Togli(s, @" (?:il |al |ai )?(?:primo|primi|inizio) (?:del )?mese(?: prossimo)? ", m =>
        { var d0 = DateOnly.FromDateTime(ora).AddMonths(1); data = new DateOnly(d0.Year, d0.Month, 1); });

        // "tra un quarto d'ora", "fra tre quarti d'ora"
        s = Togli(s, @" (?:tra|fra) (un|tre) quart[oi] (?:di |d )?ora ", m => { assoluto = ora.AddMinutes(m.Groups[1].Value == "tre" ? 45 : 15); });
        // --- "tra/fra mezz'ora", "tra 2 ore", "tra 3 giorni", "tra una settimana", "tra un mese"
        // (con la coda delle ore: "tra un'ora e mezza", "fra due ore e un quarto", "tra un'ora e dieci minuti")
        s = Togli(s, @" (?:tra|fra) (un|una|mezzora|\d+|[a-z]+) ?(ore|ora|minuti|minuto|giorni|giorno|settimane|settimana|mesi|mese)?(?:(?<=or[ae]) e (mezza|mezzo|un quarto|tre quarti|(?:\d+|[a-z]+) minut[oi]))? ", m =>
        {
            var u = m.Groups[2].Value; var q = m.Groups[1].Value;
            if (q == "mezzora") { assoluto = ora.AddMinutes(30); return; }
            var n = Testo.Numero(q) ?? 1;
            int coda = m.Groups[3].Value switch { "" => 0, "mezza" or "mezzo" => 30, "un quarto" => 15, "tre quarti" => 45, var x => Num(x.Split(' ')[0]) ?? 0 };
            if (u.StartsWith("giorn")) data = DateOnly.FromDateTime(ora.AddDays(n));
            else if (u.StartsWith("settiman")) data = DateOnly.FromDateTime(ora.AddDays(7 * n));
            else if (u.StartsWith("mes")) data = DateOnly.FromDateTime(ora.AddMonths(n));
            else if (u.StartsWith("or")) assoluto = ora.AddHours(n).AddMinutes(coda);
            else if (u.StartsWith("minut")) assoluto = ora.AddMinutes(n);
        });
        if (assoluto != null) relativo = true;

        // --- momento della giornata
        // "il due di gennaio" = "il 2 gennaio"
        s = Regex.Replace(s, @" (il |l )?(\d{1,2}|[a-z]+) di (gennaio|febbraio|marzo|aprile|maggio|giugno|luglio|agosto|settembre|ottobre|novembre|dicembre) ", " $1$2 $3 ");
        // "dopo pranzo", "dopo cena": un'ora indicativa (si puo' correggere con "no, alle 3")
        if (!Regex.IsMatch(s, @" (?:alle|all|ore|verso le|a mezzogiorno) "))
        {
            s = Regex.Replace(s, @" (?:subito )?dopo (?:il )?pranzo ", " alle 14 ");
            s = Regex.Replace(s, @" (?:subito )?dopo (?:la )?cena ", " alle 21 ");
            s = Regex.Replace(s, @" prima (?:di |del )?pranzo ", " alle 12 ");
            s = Regex.Replace(s, @" prima (?:di |della )?cena ", " alle 19 ");
        }
        // "domattina" = domani mattina
        s = Togli(s, @" (domattina|domani mattina|domani mattino|domani in mattinata)(?: presto)? ", m => { data ??= DateOnly.FromDateTime(ora.AddDays(1)); am = true; });
        s = Togli(s, @" (stasera|stanotte|stamattina|stamani|stamane|oggi pomeriggio|questo pomeriggio|questa sera|questa mattina|oggi in mattinata) ", m =>
        {
            data ??= DateOnly.FromDateTime(ora);
            var w = m.Groups[1].Value;
            if (w is "stasera" or "oggi pomeriggio" or "questo pomeriggio" or "questa sera") pm = true; else if (w.StartsWith("stam") || w.Contains("matt")) am = true;
            if (w == "stanotte") notte = true;
        });
        s = Togli(s, @" (?:di |del |della |la |nel |in )?(mattina|mattino|pomeriggio|sera|notte)(?: presto| tardi)? ", m =>
        {
            if (m.Groups[1].Value is "pomeriggio" or "sera") pm = true; else if (m.Groups[1].Value.StartsWith("matt")) am = true;
            if (m.Groups[1].Value == "notte") notte = true;
        });

        // --- giorni relativi
        s = Togli(s, @" (oggi|domani|dopodomani|ieri|altro ieri|ieri l'altro) ", m =>
        {
            var d = m.Groups[1].Value switch { "oggi" => 0, "domani" => 1, "dopodomani" => 2, "ieri" => -1, _ => -2 };
            data = DateOnly.FromDateTime(ora.AddDays(d));
        });

        // --- data esplicita "18/12", "18-12-2026", "18.12"
        s = Togli(s, @" (?:(?<gs>lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica) )?(?:il |del |dal )?(\d{1,2})[/\-](\d{1,2})(?:[/\-](\d{2,4}))? ", m =>
        {
            int g = int.Parse(m.Groups[1].Value), me = int.Parse(m.Groups[2].Value);
            int? a = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : null; if (a < 100) a += 2000;
            if (me < 1 || me > 12) return true;
            data = Costruisci(g, me, a, ora, passato);
            if (data.Value.Day != g) inesistente = $"{g} {Mesi[me - 1]}";
            // "lunedi' 22/12" quando il 22 dicembre non e' lunedi': chi segna lo chiede
            else if (m.Groups["gs"].Success && Array.IndexOf(Testo.Giorni, m.Groups["gs"].Value) is var wd0 && wd0 != (int)data.Value.DayOfWeek) nomeENumero = (wd0, g, me, a);
            return true;
        });
        // --- "18 dicembre (2026)", "diciotto dicembre", "il primo marzo"
        var mesi = string.Join("|", Testo.Mesi);
        s = Togli(s, $@" (?:(?<gs>lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica) )?(?:il |del |dal |lo |l )?(primo|{NUM}) ({mesi})(?: (\d{{4}}))? ", m =>
        {
            var g = m.Groups[1].Value == "primo" ? 1 : Testo.Numero(m.Groups[1].Value);
            if (g is null or < 1 or > 31) return false;
            var me = Array.IndexOf(Testo.Mesi, m.Groups[3].Value) + 1;
            int? a = m.Groups[4].Success ? int.Parse(m.Groups[4].Value) : null;
            data = Costruisci(g.Value, me, a, ora, passato);
            if (data.Value.Day != g.Value) inesistente = $"{g.Value} {Mesi[me - 1]}";
            // "lunedi' 22 dicembre" quando il 22 dicembre non e' lunedi': chi segna lo chiede
            else if (m.Groups["gs"].Success && Array.IndexOf(Testo.Giorni, m.Groups["gs"].Value) is var wd0 && wd0 != (int)data.Value.DayOfWeek) nomeENumero = (wd0, g.Value, me, a);
            return true;
        });
        // "a novembre ho rinnovato la patente": solo il mese, per le cose gia' fatte (l'ultimo novembre)
        if (passato && data == null)
            s = Togli(s, $@" (?:a|ad|in|nel mese di|nel) ({mesi})(?: (\d{{4}}))? ", m =>
            {
                var me = Array.IndexOf(Testo.Mesi, m.Groups[1].Value) + 1;
                var an = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : me <= ora.Month ? ora.Year : ora.Year - 1;
                data = new DateOnly(an, me, 1); meseSolo = true;
            });
        // --- giorno della settimana, eventualmente col numero: "giovedi 18", "giovedi prossimo"
        var gg = string.Join("|", Testo.Giorni);
        // ("questo sabato", "il prossimo lunedi'": la parola davanti al giorno fa parte della data, non del titolo)
        s = Togli(s, $@" (?:il |la |lo |di |per )?(?:(?:questo|questa|prossimo|prossima) )?({gg}) (\d{{1,2}}|[a-z]+) ", m =>
        {   // "giovedi 18": il prossimo 18 che cade di giovedi
            // ("lunedi' una visita dal medico": "una" qui e' un articolo, non il giorno 1)
            if (m.Groups[2].Value is "un" or "una" or "uno") return false;
            if (Testo.Numero(m.Groups[2].Value) is not int g || g < 1 || g > 31) return false;
            var wd = Array.IndexOf(Testo.Giorni, m.Groups[1].Value);
            // il primo mese (da questo in poi) in cui quel numero cade in quel giorno: "lunedi' 4" detto a dicembre = lunedi' 4 gennaio
            var oggi0 = DateOnly.FromDateTime(ora);
            var c0 = Costruisci(g, ora.Month, ora.Year, ora);
            if (c0 < oggi0.AddDays(-1)) { var n0 = oggi0.AddMonths(1); c0 = Costruisci(g, n0.Month, n0.Year, ora); }
            var c = c0;
            // quel numero, il primo che viene, non cade in quel giorno ("lunedi' 22" e il 22 e' martedi'): chi segna lo chiede
            if ((int)c0.DayOfWeek != wd) nomeENumero = (wd, g, null, null);
            for (int k = 0; k < 12 && (int)c.DayOfWeek != wd; k++) { var n = new DateOnly(c.Year, c.Month, 1).AddMonths(1); c = Costruisci(g, n.Month, n.Year, ora); }
            // nessun mese vicino torna (giorno o numero sentiti male): vale il numero nel mese piu' vicino
            data = (int)c.DayOfWeek == wd && c <= oggi0.AddMonths(12) ? c : c0; return true;
        });
        s = Togli(s, $@" (?:il |la |di |per )?({gg}) (?:della|dell|la) (?:prossima settimana|settimana prossima|settimana che viene) ", m =>
        {   // "martedi' della prossima settimana": il martedi' della settimana dopo questa (da lunedi')
            if (data != null) return true;
            var wd = Array.IndexOf(Testo.Giorni, m.Groups[1].Value);
            var lun = DateOnly.FromDateTime(ora).AddDays(-(((int)ora.DayOfWeek + 6) % 7)).AddDays(7);
            data = lun.AddDays((wd + 6) % 7); return true;
        });
        s = Togli(s, $@" (?:il |la |lo |di |per )?(?:(?<pre>questo|questa|prossimo|prossima|scorso|scorsa) )?(?<g>{gg})(?: (?<suf>prossimo|prossima|scorso|scorsa))? ", m =>
        {
            if (data != null) return true;
            var wd = Array.IndexOf(Testo.Giorni, m.Groups["g"].Value);
            // "il prossimo lunedi'" = "lunedi' prossimo"; "lo scorso lunedi'" = "lunedi' scorso"; "questo sabato" = "sabato"
            var quale = m.Groups["suf"].Success ? m.Groups["suf"].Value : m.Groups["pre"].Value;
            if (quale.StartsWith("quest")) quale = "";
            // solo "lunedi' scorso" detto in modo esplicito e' l'ultimo che c'e' stato: "sabato" da solo e' sempre il prossimo (deciso dall'utente)
            if (quale.StartsWith("scors"))
            {
                var indietro = (((int)ora.DayOfWeek - wd) + 7) % 7;
                data = DateOnly.FromDateTime(ora).AddDays(-(indietro == 0 ? 7 : indietro)); return true;
            }
            var diff = ((wd - (int)ora.DayOfWeek) + 7) % 7;
            if (quale.Length > 0 && diff == 0) diff = 7;
            oggiPerNome = diff == 0;
            data = DateOnly.FromDateTime(ora).AddDays(diff); return true;
        });
        // --- "il primo" senza mese = il giorno 1 che viene ("il primo ho il dentista alle 9", "ho il dentista il primo alle 9").
        // Non quando conta le cose di un elenco: "sposta il primo alle 11", "il primo appuntamento", "il primo spostalo"
        s = Togli(s, @"(?<! (?:spost|cancell|elimin|togli|annull|rimand|anticip|posticip|apr|legg|disdic|lev|cambi|modific|mett|ved|mostr|dimm)\w*| e| era| sara) (?:il|per il) primo (?=(?:alle|all|ore|verso|a mezzogiorno|a mezzanotte|ho|devo|dovro|c e|ci e|ci sara|vado|andro|viene|vengono)\b|$)", m =>
        {
            if (data != null) return false;
            var oggi1 = DateOnly.FromDateTime(ora);
            data = oggi1.Day == 1 ? oggi1 : new DateOnly(oggi1.Year, oggi1.Month, 1).AddMonths(1);
            return true;
        });
        // --- "il 18" da solo
        s = TogliPrimo(s, @" (?:il|per il|del) (\d{1,2}|[a-z]+) ", m =>
        {
            if (data != null || Testo.Numero(m.Groups[1].Value) is not int g || g < 1) return false;
            // "il 32": un giorno che non c'e' in nessun mese (resta scritto, ma si ricorda che e' stato detto)
            if (g > 31) { if (Regex.IsMatch(m.Value, @"^ (?:il|per il) \d{2} $")) inesistente ??= g.ToString(); return false; }
            // "il 10" detto il 15 dicembre e' il 10 gennaio (il mese dopo), non il 10 dicembre dell'anno dopo
            var c = Costruisci(g, ora.Month, ora.Year, ora);
            // regola unica: un giorno gia' passato (anche ieri, a qualunque ora) e' quello del mese dopo
            if (c < DateOnly.FromDateTime(ora) && !passato) { giornoPassato = g; var n = DateOnly.FromDateTime(ora).AddMonths(1); c = Costruisci(g, n.Month, n.Year, ora); }
            if (c.Day != g) inesistente = $"{g} {Mesi[c.Month - 1]}";       // "il 31" in un mese di 30 giorni
            data = c; return true;
        });

        // --- "dalle 10 alle 12", "dalle 3 alle 5 e mezza", "dalle 10 fino all'una": comincia alla prima; la seconda e' quando finisce
        // (non fa parte del titolo: prima restava "alle 12 ho la riunione")
        s = Regex.Replace(s, @" ((?:dalle|dall) (?:ore )?(\d{1,2}|[a-z]+)(?:[:\.,]\d{2}| e (?:mezza|un quarto|tre quarti|\d{1,2}))?) (?:fino )?(?:alle|all|a le) (?:ore )?(\d{1,2}|[a-z]+)(?:[:\.,](\d{2})| e (mezza|un quarto|tre quarti|\d{1,2}))? ", m =>
        {
            // ("passo dalle poste alle 10": li' "dalle" non e' un'ora, resta tutto com'e')
            if (fine != null || Testo.Numero(m.Groups[2].Value) is not int h1 || h1 > 24) return m.Value;
            if (Testo.Numero(m.Groups[3].Value) is not int h || h > 24) return m.Value;
            int min = m.Groups[4].Success ? int.Parse(m.Groups[4].Value) : m.Groups[5].Value switch { "" => 0, "mezza" => 30, "un quarto" => 15, "tre quarti" => 45, var x => int.Parse(x) };
            if (min > 59) return m.Value;
            fine = (h, min);
            return " " + m.Groups[1].Value + " ";
        });
        // --- orario
        s = Togli(s, @" (?:a |verso )?(mezzogiorno|mezzanotte)(?: e (mezza|un quarto))? ", m =>
        {
            hh = m.Groups[1].Value == "mezzogiorno" ? 12 : 0; mm = m.Groups[2].Value switch { "mezza" => 30, "un quarto" => 15, _ => 0 };
        });
        s = Togli(s, @" (?:alle|ale|verso le|per le|dalle|a le|le) (?:ore )?(\d{1,2})[:\.,](\d{2}) ", m => { hh = int.Parse(m.Groups[1].Value); mm = int.Parse(m.Groups[2].Value); conZero = Zero(m.Groups[1].Value); });
        s = Togli(s, $@" (?:alle|ale|verso le|per le|dalle|a le|ore|le) (?:ore )?{NUM}(?: (e|meno) (mezza|un quarto|tre quarti|{NUM})(?: minuti)?)? ", m =>
        {
            var h = Testo.Numero(m.Groups[1].Value); if (h is null or > 24) return false;
            int min = 0;
            if (m.Groups[2].Success)
            {
                var q = m.Groups[3].Value;
                var v = q switch { "mezza" => 30, "un quarto" => 15, "tre quarti" => 45, _ => Testo.Numero(q) ?? 0 };
                if (m.Groups[2].Value == "meno") { if (h == 8) menoOtto = true; h -= 1; min = 60 - v; if (h < 0) h = 23; } else min = v;
            }
            hh = h; mm = min; conZero = Zero(m.Groups[1].Value); return true;
        });
        // STT che scrive "10:30" senza "alle"
        if (hh == null)
            s = Togli(s, @" (\d{1,2}):(\d{2}) ", m => { hh = int.Parse(m.Groups[1].Value); mm = int.Parse(m.Groups[2].Value); conZero = Zero(m.Groups[1].Value); });

        // "dentista domani 12", "domani 10 e mezza": c'e' gia' il giorno, un numero da solo e' l'ora
        if (hh == null && data != null && assoluto == null)
            s = TogliPrimo(s, $@" (?:ore )?(\d{{1,2}}|[a-z]+)(?:[:\.](\d{{2}}))?(?: (e|meno) (mezza|un quarto|tre quarti|\d{{1,2}}))? ", m =>
            {
                // "una cena con Luigi domani": "una" qui e' un articolo, non l'una
                if (m.Groups[1].Value is "un" or "una" or "uno") return false;
                if (Testo.Numero(m.Groups[1].Value) is not int h || h > 24) return false;
                int min = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : 0;
                if (m.Groups[3].Success)
                {
                    var v = m.Groups[4].Value switch { "mezza" => 30, "un quarto" => 15, "tre quarti" => 45, var x => int.Parse(x) };
                    if (m.Groups[3].Value == "meno") { if (h == 8) menoOtto = true; h -= 1; min = 60 - v; } else min = v;
                }
                hh = h; mm = min; conZero = Zero(m.Groups[1].Value); return true;
            });

        var parte = notte ? "notte" : pm ? "pm" : am ? "am" : null;
        if (data == null && hh == null && assoluto == null)
            return preavviso == null ? null : new DataTrovata(ora, false, false, Regex.Replace(s, @"\s+", " ").Trim(), preavviso);

        // "metti la sveglia alle 7", "svegliami alle 6": la sveglia e' di mattina
        if (!pm && Regex.IsMatch(s, @"\bsvegli\w*")) am = true;
        // "il prelievo alle 7 e mezza", "le analisi alle 7": si fanno a digiuno, di mattina
        if (!pm && !notte && hh is >= 6 and <= 8 && !Regex.IsMatch(s, @"\britir\w*|\brisultat\w*") && Regex.IsMatch(s, @"\b(prelievo|prelievi|analisi|esami del sangue|esame del sangue|digiuno|colazione)\b")) am = true;
        // "alle 7 e 45 prendo il treno", "alle 6 parte l'aereo": i viaggi presto sono di mattina
        if (!pm && !notte && hh is >= 4 and <= 7 && Regex.IsMatch(s, @"\b(treno|treni|aereo|aerei|volo|aeroporto|stazione|partenza|parto|parte|partiamo|pullman|corriera|navetta|traghetto|nave)\b")) am = true;
        if (hh is int H)
        {
            // "alle 3 di notte", "stanotte alle 2" = 3:00 / 2:00; "alle 11 di notte" = 23:00
            if (notte && !pm) { if (H >= 8 && H < 12) H += 12; else if (H == 12) H = 0; }
            else if (pm && H < 12) H += 12;
            // "la cena alle 8", "il cenone alle 9": di sera
            else if (!am && !pm && H >= 1 && H <= 11 && Regex.IsMatch(s, @"\b(cena|cene|cenone|cenetta|aperitivo|cinema|teatro|concerto)\b")) H += 12;
            // "alle 3" = 15:00 (appuntamenti di giorno; "le otto meno dieci" = 7:50), ma non si sa: chi segna chiede "Di mattina o di sera?"
            // ("alle 05:30", "alle 07": scritta a 24 ore, e' di mattina)
            else if (!am && !pm && H >= 1 && H <= 7 && !menoOtto && !conZero) { H += 12; oraIncerta = true; }
            if (H == 24) H = 0;
            hh = H;
        }

        DateTime quando;
        if (assoluto is DateTime abs)
            quando = hh is int h1 ? abs.Date.AddHours(h1).AddMinutes(mm ?? 0) : abs;
        else
        {
            var d = data ?? DateOnly.FromDateTime(ora);
            quando = d.ToDateTime(new TimeOnly(hh ?? 9, mm ?? 0));
            if (data == null && quando <= ora) quando = quando.AddDays(1);   // "alle 10" gia' passate -> domani
            if (notte && quando <= ora && quando.Hour < 8 && d == DateOnly.FromDateTime(ora)) quando = quando.AddDays(1);   // "stanotte alle 2": la notte che viene
            // "martedi' alle 9" detto di martedi' alle 10: e' martedi' prossimo, non una data passata
            if (oggiPerNome && hh != null && quando <= ora) quando = quando.AddDays(7);
        }

        if (avvisoAlle is TimeSpan aa && hh != null)
        {
            var avv = quando.Date + aa;
            if (avv >= quando) avv = avv.AddDays(-1);
            if (quando - avv <= TimeSpan.FromDays(2)) preavviso = quando - avv;
        }
        var resto = Regex.Replace(s, @"\s+", " ").Trim();
        // la fine di "dalle 3 alle 5": dopo l'inizio (le 15 -> le 17)
        TimeSpan? fineOra = null;
        if (fine is var (fh, fm) && hh != null)
        {
            var f = new TimeSpan(fh % 24, fm, 0);
            if (f <= quando.TimeOfDay && fh < 12) f += TimeSpan.FromHours(12);
            if (f > quando.TimeOfDay) fineOra = f;
        }
        return new DataTrovata(quando, hh != null || relativo, data != null || relativo, resto, preavviso)
        { GiornoPassato = giornoPassato, Parte = parte, MeseSolo = meseSolo && hh == null, Inesistente = inesistente, PeriodoDetto = hh == null ? periodoDetto : null, Fine = fineOra,
          OraIncerta = oraIncerta, NomeENumero = inesistente == null ? nomeENumero : null };
    }

    /// <summary>"lunedi' 22" quando il 22 e' martedi' (decisione dell'utente: non si salta piu' da soli al primo lunedi' 22 che
    /// c'e', mesi dopo): i due giorni tra cui scegliere. Prima il giorno detto per nome, nella data piu' vicina a quel numero
    /// (mai piu' di tre giorni prima o dopo); poi il numero, col giorno che e' davvero. Tutti e due devono ancora venire: il
    /// numero gia' passato e' quello del mese dopo (dell'anno dopo, se il mese e' stato detto), il giorno gia' passato quello
    /// della settimana dopo. null se la frase non li dice tutti e due, o se vanno d'accordo.</summary>
    public static (DateOnly perNome, DateOnly perNumero)? DueGiorni(DataTrovata d, DateTime ora)
    {
        if (d.NomeENumero is not var (wd, g, mese, anno)) return null;
        // con l'ora gia' detta "deve ancora venire" guarda anche l'ora (oggi alle 9, detto alle 10, e' passato)
        bool Viene(DateOnly x) => d.HaOra ? x.ToDateTime(TimeOnly.MinValue) + d.Quando.TimeOfDay > ora : x >= DateOnly.FromDateTime(ora);
        static DateOnly? Giorno(int a, int me, int g) => g <= DateTime.DaysInMonth(a, me) ? new DateOnly(a, me, g) : null;
        DateOnly? numero = null;
        if (mese is int me)
        {
            numero = Giorno(anno ?? ora.Year, me, g);
            if (anno == null && (numero is not DateOnly n0 || !Viene(n0))) numero = Giorno(ora.Year + 1, me, g);
        }
        else
            for (var m0 = new DateOnly(ora.Year, ora.Month, 1); numero == null && m0 < new DateOnly(ora.Year, ora.Month, 1).AddMonths(14); m0 = m0.AddMonths(1))
                if (Giorno(m0.Year, m0.Month, g) is DateOnly x && Viene(x)) numero = x;
        if (numero is not DateOnly b || !Viene(b) || (int)b.DayOfWeek == wd) return null;
        int dopo = ((wd - (int)b.DayOfWeek) + 7) % 7;                 // quanti giorni dopo viene quel giorno della settimana (1..6)
        var perNome = b.AddDays(dopo <= 3 ? dopo : dopo - 7);
        if (!Viene(perNome)) perNome = perNome.AddDays(7);
        return (perNome, b);
    }

    /// <summary>Solo il mese, senza il giorno, in una frase che parla del futuro ("a marzo ho il notaio", "il mese prossimo
    /// ho il dentista"): il primo giorno di quel mese (il prossimo che viene) e la frase senza quelle parole. null se non c'e'.</summary>
    public static (DateOnly mese, string resto)? MeseSenzaGiorno(string frase, DateTime ora)
    {
        var s = " " + Testo.Normalizza(frase) + " ";
        var mesi = string.Join("|", Testo.Mesi);
        var m = Regex.Match(s, $@" (?:a|ad|in|per|entro|verso|nel mese di|nel) ({mesi})(?: (\d{{4}}))? | (?:(?:il|nel|del|per il|entro il|durante il) )?(?<pross>mese prossimo|prossimo mese) ");
        if (!m.Success) return null;
        DateOnly mese;
        if (m.Groups["pross"].Success) { var p = DateOnly.FromDateTime(ora).AddMonths(1); mese = new DateOnly(p.Year, p.Month, 1); }
        else
        {
            var me = Array.IndexOf(Testo.Mesi, m.Groups[1].Value) + 1;
            var an = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : me < ora.Month ? ora.Year + 1 : ora.Year;
            mese = new DateOnly(an, me, 1);
        }
        return (mese, Regex.Replace(s.Remove(m.Index, m.Length).Insert(m.Index, " "), @"\s+", " ").Trim());
    }

    /// <summary>La frase e' SOLO una parte del giorno ("di mattina", "di sera", "nel pomeriggio", "era di sera"): "am", "pm" o "notte".
    /// Detta come correzione vuol dire "la stessa ora, ma di mattina/di sera"; non e' mai il nome di una cosa.</summary>
    public static string? SoloParte(string frase)
    {
        var m = Regex.Match(Regex.Replace(Testo.Normalizza(frase), @"[^a-z0-9 ]+", " ").Trim(),
            @"^(?:(?:e|era|ma|intendevo|intendo|volevo dire|dicevo|ho detto)\s+)*(?:di |del |della |la |il |nel |in |al |alla |alle |a )?(mattina|mattino|mattinata|pomeriggio|sera|serata|notte)$");
        if (!m.Success) return null;
        return m.Groups[1].Value switch { "pomeriggio" or "sera" or "serata" => "pm", "notte" => "notte", _ => "am" };
    }

    /// <summary>La stessa ora nell'altra meta' della giornata: le 17 e mezza "di mattina" = le 5 e mezza; le 8 "di sera" = le 20.</summary>
    public static DateTime ConParte(DateTime quando, string parte)
    {
        int h = quando.Hour;
        if (parte == "am") { if (h >= 12) h -= 12; }
        else if (parte == "pm") { if (h < 12) h += 12; }
        else if (h >= 8 && h < 12) h += 12;                 // "di notte": le 11 = le 23, le 3 del pomeriggio = le 3 di notte
        else if (h == 12) h = 0;
        else if (h >= 13 && h < 20) h -= 12;
        return quando.Date.AddHours(h).AddMinutes(quando.Minute);
    }

    static DateOnly Costruisci(int g, int me, int? anno, DateTime ora, bool passato = false)
    {
        var a = anno ?? ora.Year;
        var d = new DateOnly(a, me, Math.Min(g, DateTime.DaysInMonth(a, me)));
        // "il 3 gennaio" detto a dicembre (il giorno si rifa' con l'anno nuovo: il 29 febbraio c'e' solo negli anni bisestili)
        if (anno == null && !passato && d < DateOnly.FromDateTime(ora).AddDays(-1)) d = new DateOnly(a + 1, me, Math.Min(g, DateTime.DaysInMonth(a + 1, me)));
        return d;
    }

    const string AVVISA = @"(?:avvisami|avvertimi|ricordamelo|ricordamela|ricordameli|dimmelo|chiamami|ricordami|ricordatelo|avvisa|ricorda)? ?";

    /// <summary>"mezz'ora prima", "un quarto d'ora prima", "un'ora e mezza prima", "15 minuti prima", "il giorno prima".
    /// Solo quantita' vere: una parola sconosciuta prima di "prima" NON diventa "1 minuto".</summary>
    public static TimeSpan? Anticipo(string frase)
    {
        TimeSpan? p = null;
        // "con un'ora di anticipo" = "un'ora prima"
        var n = Regex.Replace(" " + Testo.Normalizza(frase) + " ", @" con (?=(un|una|mezz|\d|due|tre|dieci|venti|quindici|trenta)\w*)", " ");
        n = Regex.Replace(n, @" (di|d|in) ?anticipo ", " prima ");
        TogliAnticipo(n, ref p);
        return p;
    }

    /// <summary>La frase (gia' normalizzata) senza "due ore prima", "mezz'ora prima"...; null se non c'e' un anticipo.</summary>
    public static string? SenzaAnticipo(string normalizzata)
    {
        TimeSpan? p = null;
        var r = TogliAnticipo(" " + normalizzata + " ", ref p);
        return p == null ? null : Regex.Replace(r, @"\s+", " ").Trim();
    }

    static string TogliAnticipo(string s, ref TimeSpan? preavviso)
    {
        TimeSpan? trovato = null;
        var prove = new (string pattern, Func<Match, TimeSpan?> durata)[]
        {
            (@" " + AVVISA + @"(?:un )?quarto di ora prima ", _ => TimeSpan.FromMinutes(15)),
            (@" " + AVVISA + @"(?:tre )?quarti di ora prima ", _ => TimeSpan.FromMinutes(45)),
            (@" " + AVVISA + @"(un|una|\d+|[a-z]+) or[ae] e mezz[ao] prima ", m => Num(m.Groups[1].Value) is int n ? TimeSpan.FromMinutes(n * 60 + 30) : null),
            (@" " + AVVISA + @"(?:una )?(?:mezzora|mezza ora) prima ", _ => TimeSpan.FromMinutes(30)),
            (@" " + AVVISA + @"(?:il|un|1) giorno prima ", _ => TimeSpan.FromDays(1)),
            (@" " + AVVISA + @"(\d+|[a-z]+) giorni prima ", m => Num(m.Groups[1].Value) is int n ? TimeSpan.FromDays(n) : null),
            (@" " + AVVISA + @"(un|una|\d+|[a-z]+) (ore|ora|minuti|minuto) prima ", m => Num(m.Groups[1].Value) is int n
                ? (m.Groups[2].Value.StartsWith("or") ? TimeSpan.FromHours(n) : TimeSpan.FromMinutes(n)) : null),
            (@" " + AVVISA + @"(\d+|[a-z]+) prima ", m => Num(m.Groups[1].Value) is int n && n >= 5 ? TimeSpan.FromMinutes(n) : null),
        };
        foreach (var (pattern, durata) in prove)
        {
            var m = Regex.Match(s, pattern);
            if (!m.Success || durata(m) is not TimeSpan d || d <= TimeSpan.Zero) continue;
            trovato = d;
            s = s.Remove(m.Index, m.Length).Insert(m.Index, " ");
            break;
        }
        if (trovato != null) preavviso = trovato;
        return s;
    }

    /// <summary>Le feste come date: "a Natale" = "il 25 dicembre", "la vigilia" = "il 24 dicembre", "a Pasqua"...
    /// (la data di quest'anno, o del prossimo se e' gia' passata: ci pensa chi legge "il 25 dicembre").</summary>
    static string Feste(string s, DateTime ora)
    {
        if (!Regex.IsMatch(s, @" (natale|vigilia|stefano|capodanno|anno|silvestro|befana|epifania|ferragosto|pasqua|pasquetta|liberazione|repubblica|lavoratori|santi|immacolata|maggio) ")) return s;
        var feste = new (string re, string data)[]
        {
            (@"(?:la )?vigilia di natale|(?:la )?vigilia", "il 24 dicembre"),
            (@"(?:il giorno di |a |per )?natale", "il 25 dicembre"),
            (@"(?:a |per |il giorno di )?santo stefano", "il 26 dicembre"),
            (@"(?:a |per )?san silvestro|(?:l |la |il )?ultimo (?:dell|delle|del|di|d) anno|(?:la )?notte di capodanno", "il 31 dicembre"),
            (@"(?:a |per |il giorno di )?capodanno|(?:il )?primo (?:dell|delle|del|di|d) anno", "il 1 gennaio"),
            (@"(?:alla |per la |la |a )?(?:befana|epifania)", "il 6 gennaio"),
            (@"(?:a |per )?ferragosto", "il 15 agosto"),
            (@"(?:alla |per la )?festa della liberazione", "il 25 aprile"),
            (@"(?:alla |per la )?festa della repubblica", "il 2 giugno"),
            (@"(?:alla |per la )?festa dei lavoratori|(?:il )?primo maggio", "il 1 maggio"),
            (@"(?:a |per )?(?:ognissanti|tutti i santi)", "il 1 novembre"),
            (@"(?:all |per l )?immacolata", "il 8 dicembre"),
        };
        // "il pranzo di Natale", "la cena della vigilia", "gli auguri di capodanno": e' il nome della cosa, non il giorno
        // (se il giorno e' detto anche a parte: "il 25 alle 13 pranzo di Natale")
        // "capodanno alle 9 di sera", "il cenone di capodanno": la sera del 31 (il veglione), non il primo gennaio
        if (!Regex.IsMatch(s, @" (il giorno di|pranzo di) capodanno ") && Regex.IsMatch(s, @" capodanno ")
            && Regex.IsMatch(s, @" (di sera|sera|stasera|cena|cenone|cenetta|festa|veglione|brindisi|mezzanotte|alle (?:19|20|21|22|23)) "))
            s = Regex.Replace(s, @" (?:a |per |la sera di |la notte di )?capodanno ", " il 31 dicembre ");
        bool altraData = Regex.IsMatch(s, @" (il|del|per il) \d{1,2} | (lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica|oggi|domani|dopodomani) ");
        foreach (var (re, data) in feste)
            s = Regex.Replace(s, @" (?:" + re + @") ", m => altraData && Regex.IsMatch(s[..m.Index] + " ", @" (pranzo|cena|cenone|festa|auguri|regali|albero|presepe|messa|vacanze|tombolata|cenetta|pranzetto) (di|della|del) $") ? m.Value : " " + data + " ");
        // Pasqua e Pasquetta cambiano ogni anno
        if (Regex.IsMatch(s, @" (?:a |per |il giorno di |il lunedi di )?(?:pasqua|pasquetta) "))
        {
            var p = Pasqua(ora.Year);
            if (p.AddDays(1) < DateOnly.FromDateTime(ora)) p = Pasqua(ora.Year + 1);
            string Data(DateOnly d) => $" il {d.Day} {Mesi[d.Month - 1]} {d.Year} ";
            s = Regex.Replace(s, @" (?:a |per |il )?(?:pasquetta|lunedi di pasqua|lunedi dell angelo) ", Data(p.AddDays(1)));
            s = Regex.Replace(s, @" (?:a |per |il giorno di )?pasqua ", Data(p));
        }
        return s;
    }
    static readonly string[] Mesi = { "gennaio", "febbraio", "marzo", "aprile", "maggio", "giugno", "luglio", "agosto", "settembre", "ottobre", "novembre", "dicembre" };

    /// <summary>Domenica di Pasqua (calendario gregoriano).</summary>
    public static DateOnly Pasqua(int y)
    {
        int a = y % 19, b = y / 100, c = y % 100, d = b / 4, e = b % 4, f = (b + 8) / 25, g = (b - f + 1) / 3;
        int h = (19 * a + b - d - g + 15) % 30, i = c / 4, k = c % 4, l = (32 + 2 * e + 2 * i - h - k) % 7, m = (a + 11 * h + 22 * l) / 451;
        int mese = (h + l - 7 * m + 114) / 31, giorno = (h + l - 7 * m + 114) % 31 + 1;
        return new DateOnly(y, mese, giorno);
    }

    static int? Num(string q) => q is "un" or "una" ? 1 : Testo.Numero(q);


    /// <summary>Cerca il pattern; se f lo accetta (true) lo toglie dalla frase.
    /// Prova tutte le corrispondenze: "le analisi ... alle una" non si ferma a " le analisi ".</summary>
    static string Togli(string s, string pattern, Func<Match, bool> f) => TogliPrimo(s, pattern, f);
    /// <summary>Come Togli, ma prova tutte le corrispondenze finche' f ne accetta una.</summary>
    static string TogliPrimo(string s, string pattern, Func<Match, bool> f)
    {
        var re = new Regex(pattern);
        for (var m = re.Match(s); m.Success; m = re.Match(s, m.Index + 1))
            if (f(m)) return s.Remove(m.Index, m.Length).Insert(m.Index, " ");
        return s;
    }
    static string Togli(string s, string pattern, Action<Match> f) => Togli(s, pattern, m => { f(m); return true; });
}
