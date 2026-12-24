using System.Text.RegularExpressions;

namespace Ghiotto.Core;

/// <summary>
/// L'avviso dei giorni prima (chiesto dal papa': "che Ghiotto lo avvisi a partire da 3 giorni prima di un appuntamento, ogni
/// giorno"). Deciso dall'utente:
/// - QUANDO: all'accensione, insieme al saluto con gli impegni di oggi; se il computer resta acceso per giorni, la mattina alle 9;
/// - bussa finche' non gli si risponde, come il promemoria di mezz'ora prima;
/// - gli impegni che si ripetono ogni giorno o ogni settimana NO (sono abitudini); quelli di ogni mese o di ogni anno si'.
/// Una volta sentito ("ho capito"), per quel giorno non si ripete piu' (nemmeno riaccendendo il computer). Se nessuno risponde
/// smette dopo un quarto d'ora e riprova ogni ora (dalle 9 alle 21), e alla prossima accensione o al risveglio del computer.
/// </summary>
public sealed partial class Cervello
{
    /// <summary>Da quanti giorni prima si avvisa: domani, dopodomani e tra tre giorni.</summary>
    internal const int GiorniDiPreavviso = 3;

    /// <summary>Gli impegni dei prossimi tre giorni da ricordare in anticipo, in ordine. Non quelli di oggi (li dice il saluto
    /// dell'accensione, e mezz'ora prima il promemoria) e non le abitudini (ogni giorno, ogni settimana).</summary>
    internal List<Appuntamento> DaPreavvisare(DateTime ora)
    {
        var domani = ora.Date.AddDays(1);
        var l = arch.Tra(domani, domani.AddDays(GiorniDiPreavviso)).Where(a => !a.Cancellato).OrderBy(a => a.Inizio).ToList();
        if (l.Count == 0) return l;
        var intorno = arch.Tra(domani.AddDays(-15), domani.AddDays(GiorniDiPreavviso + 15)).Where(a => !a.Cancellato).ToList();
        return l.Where(a => !Abitudine(a, intorno)).ToList();
    }

    /// <summary>Un impegno che si ripete ogni giorno o ogni settimana (o piu' spesso): un'abitudine, che non si annuncia tre
    /// giorni prima. Ogni due settimane, ogni mese, ogni anno no: quelli si annunciano.</summary>
    bool Abitudine(Appuntamento a, List<Appuntamento> intorno)
    {
        if (a.Serie is long id && arch.SeriePerId(id) is Serie s)
            return s.Regola.Ogni == Frequenza.Giorno && s.Regola.Passo <= 7 || s.Regola.Ogni == Frequenza.Settimana && s.Regola.Passo <= 1;
        // arrivato da un altro calendario (Google, Outlook, Thunderbird): li' le volte di una ripetizione sono impegni staccati.
        // La stessa cosa alla stessa ora almeno altre due volte, a un giorno o a una settimana di distanza: e' un'abitudine
        var titolo = Testo.Normalizza(a.Titolo);
        bool Ce(int giorni) => intorno.Any(x => x.Id != a.Id && x.Inizio == a.Inizio.AddDays(giorni) && Testo.Normalizza(x.Titolo) == titolo);
        return Ce(-7) && (Ce(-14) || Ce(7)) || Ce(7) && Ce(14) || Ce(-1) && (Ce(-2) || Ce(1)) || Ce(1) && Ce(2);
    }

    /// <summary>La frase dell'avviso: "Ti ricordo che domani hai un impegno: alle 10 dal dentista. Dopodomani hai 2 impegni:
    /// alle 9 dall'oculista e alle 16 dal notaio. Tra tre giorni, sabato 26 dicembre, hai un impegno: alle 11 dal barbiere."
    /// null se nei prossimi tre giorni non c'e' niente da ricordare.</summary>
    public string? TestoPreavviso(DateTime ora)
    {
        var l = DaPreavvisare(ora);
        if (l.Count == 0) return null;
        var oggi = DateOnly.FromDateTime(ora);
        var pezzi = l.GroupBy(a => DateOnly.FromDateTime(a.Inizio)).OrderBy(g => g.Key).Select(g =>
        {
            var quando = (g.Key.DayNumber - oggi.DayNumber) switch
            {
                1 => "domani",
                2 => "dopodomani",
                _ => $"tra tre giorni, {Testo.It.DateTimeFormat.GetDayName(g.Key.DayOfWeek)} {g.Key.Day} {Testo.It.DateTimeFormat.GetMonthName(g.Key.Month)},",
            };
            var elenco = Frasi.Elenco(g.Select(a => $"{Frasi.Ora(a.Inizio)} {Frasi.Breve(a.Titolo)}"));
            return g.Count() == 1 ? $"{quando} hai un impegno: {elenco}." : $"{quando} hai {g.Count()} impegni: {elenco}.";
        }).ToList();
        return "Ti ricordo che " + pezzi[0] + string.Concat(pezzi.Skip(1).Select(p => " " + Frasi.Maiuscola(p)));
    }

    /// <summary>Sta bussando per l'avviso dei giorni prima e aspetta che gli si risponda ("ho capito").</summary>
    public bool PreavvisoAperto { get; private set; }
    /// <summary>Da quando bussa (dopo un quarto d'ora senza risposta la sveglia lo fa smettere).</summary>
    public DateTime PreavvisoDal { get; private set; }
    /// <summary>L'ultima volta che l'avviso e' partito, in questa accensione (null: mai).</summary>
    public DateTime? PreavvisoTentato { get; private set; }
    /// <summary>"Ricordamelo tra dieci minuti": non prima di allora.</summary>
    public DateTime? PreavvisoRimandatoA { get; private set; }

    const string ChiavePreavviso = "preavviso_giorni_sentito";
    /// <summary>Oggi l'avviso e' gia' stato sentito ("ho capito"): per oggi basta, anche riaccendendo il computer.</summary>
    public bool PreavvisoFatto(DateOnly oggi)
    {
        // (lo chiede la sveglia a ogni giro: dall'archivio si legge una volta sola)
        if (!sentitoLetto) { sentitoLetto = true; sentitoIl = DateOnly.TryParseExact(arch.Stato(ChiavePreavviso), "yyyy-MM-dd", out var g) ? g : null; }
        return sentitoIl == oggi;
    }
    DateOnly? sentitoIl; bool sentitoLetto;

    /// <summary>L'avviso parte adesso: da qui Ghiotto bussa e aspetta "ho capito". Rende la frase da dire; null (e non parte
    /// niente) se non c'e' niente da ricordare.</summary>
    public string? ApriPreavviso(DateTime ora)
    {
        var testo = TestoPreavviso(ora);
        PreavvisoTentato = ora; PreavvisoRimandatoA = null;
        if (testo == null) return null;
        PreavvisoAperto = true; PreavvisoDal = ora;
        return testo;
    }

    /// <summary>Smette di bussare senza che nessuno abbia risposto (o perche' e' stato rimandato): NON e' sentito, torna alla
    /// prossima accensione, o la mattina dopo (o all'ora a cui e' stato rimandato).</summary>
    public void ChiudiPreavviso() => PreavvisoAperto = false;

    /// <summary>Lo hanno mandato via ("nasconditi", Alt+Spazio) mentre bussava per l'avviso, o un momento prima che partisse:
    /// non adesso. Non e' sentito: riprova piu' tardi (vedi <see cref="Sveglia"/>).</summary>
    public void PreavvisoNonOra()
    {
        // (se oggi ha gia' provato e nessuno ha risposto, l'ora della prossima prova non si sposta)
        if (PreavvisoAperto || PreavvisoTentato == null) PreavvisoTentato = adesso();
        PreavvisoAperto = false;
    }

    /// <summary>Il computer e' stato risvegliato dopo una sospensione: come un'accensione, l'avviso (se oggi non e' gia' stato
    /// sentito) riparte subito. Se era stato rimandato a un'ora ("ricordamelo tra mezz'ora"), vale quell'ora.</summary>
    public void PreavvisoDaCapo() { PreavvisoAperto = false; PreavvisoTentato = null; }

    /// <summary>"Ho capito": sentito, per oggi non si ripete.</summary>
    void PreavvisoSentito(DateTime ora)
    {
        PreavvisoAperto = false; PreavvisoRimandatoA = null; PreavvisoTentato = ora;
        sentitoIl = DateOnly.FromDateTime(ora); sentitoLetto = true;
        arch.Stato(ChiavePreavviso, sentitoIl.Value.ToString("yyyy-MM-dd"));
    }

    /// <summary>Sta bussando per un promemoria, oppure l'avviso dei giorni prima aspetta ancora la sua risposta (anche se nel
    /// frattempo gli hanno detto "no, non mi serve altro" e si e' rimesso giu': "ho capito" lo chiude lo stesso).</summary>
    bool StaBussando => PromemoriaAttivo || PreavvisoAperto;

    /// <summary>C'e' qualcosa che bussa e aspetta una risposta: un promemoria non confermato, o l'avviso dei giorni prima.</summary>
    bool QualcosaBussa(DateTime ora) => PreavvisoAperto || arch.NonConfermati(ora).Count > 0;

    /// <summary>Mentre bussa l'avviso: "cosa?", "eh?", "ripeti", "non ho capito", "quando?" -> lo ridice.</summary>
    static readonly Regex RipetiLAvviso = new(@"^(?:e |ma |scusa |scusami )*(?:cosa|che cosa|che|eh|come|come hai detto|come scusa|ripeti|ripetilo|ripetimelo|me lo ripeti|puoi ripetere|cosa hai detto|che hai detto|non ho capito|non ho sentito|quando|che giorno|a che ora|quali|quale)\W*$");
}
