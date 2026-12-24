namespace Ghiotto.Core;

public abstract record Evento;
/// <summary>Il gatto deve bussare sul vetro e POI dire il promemoria. Ripetuto finche' il papa' non conferma.</summary>
public sealed record EventoPromemoria(Appuntamento App, string Testo, bool Ripetizione) : Evento;
/// <summary>Saluto all'accensione: "Buongiorno umano, hai degli impegni oggi... Sei pronto a sentirli?"</summary>
public sealed record EventoMattino(Risposta Domanda) : Evento;
/// <summary>L'avviso dei giorni prima ("Ti ricordo che domani hai..."): il gatto bussa, lo dice e continua a bussare finche'
/// non gli rispondono "ho capito", come per il promemoria. Ripetizione: lo ridice perche' nessuno ha ancora risposto.</summary>
public sealed record EventoPreavviso(string Testo, bool Ripetizione) : Evento;

/// <summary>Orologio interno: chiamare Tick() ogni ~15 secondi. Decide quando far partire promemoria e domanda del mattino.</summary>
public sealed class Sveglia
{
    readonly Archivio arch; readonly Impostazioni imp; readonly Cervello cervello; readonly Func<DateTime> adesso;
    readonly Dictionary<long, DateTime> ultimaVolta = new();
    DateTime? ultimoSaluto;
    DateTime ultimoPreavviso;
    /// <summary>L'avviso dei giorni prima a cui nessuno ha risposto: dopo quanto riprova (di giorno).</summary>
    public TimeSpan Riprova { get; set; } = TimeSpan.FromHours(1);
    /// <summary>Le ore in cui riprova da solo (dalle 9 alle 21): la mattina alle 9 se il computer e' rimasto acceso.</summary>
    public const int PrimaOra = 9, UltimaOra = 21;
    /// <summary>Nessun giro da piu' di cosi': il computer era sospeso (i giri sono ogni 15 secondi) e lo hanno risvegliato.</summary>
    public TimeSpan Sospeso { get; set; } = TimeSpan.FromMinutes(10);
    DateTime? ultimoGiro;
    public TimeSpan Ripeti { get; set; } = TimeSpan.FromMinutes(2);   // ogni quanto ripete la frase se non confermato
    public TimeSpan Smetti { get; set; } = TimeSpan.FromMinutes(15);  // smette di insistere 15 min dopo l'inizio

    /// <summary>Ghiotto sta parlando adesso: il saluto dell'accensione non gli parla sopra, si riprova al giro dopo
    /// (senza contare i due minuti come gia' spesi).</summary>
    public Func<bool>? Occupato { get; set; }
    /// <summary>Stanno parlando con Ghiotto (e' in piedi che ascolta, o aspetta una risposta): l'avviso dei giorni prima non
    /// si mette in mezzo, parte quando hanno finito.</summary>
    public Func<bool>? Impegnato { get; set; }

    public Sveglia(Archivio a, Impostazioni i, Cervello c, Func<DateTime>? now = null)
    { arch = a; imp = i; cervello = c; adesso = now ?? (() => DateTime.Now); }

    /// <summary>Da quando si contano i 15 minuti: l'inizio, o l'ora a cui il papa' ha chiesto di ridirglielo ("tra 10 minuti") se e' dopo.</summary>
    DateTime Base(Appuntamento a) => arch.RimandatoFino(a.Id) is DateTime f && f > a.Inizio ? f : a.Inizio;

    public List<Evento> Tick()
    {
        var ora = adesso(); var ev = new List<Evento>();
        // il computer era sospeso e lo hanno risvegliato: per l'avviso dei giorni prima e' come un'accensione (chi lo sospende
        // invece di spegnerlo non lo "accende" mai). Di notte no: non e' qualcuno che si e' seduto li' (e nemmeno il salto dell'ora legale)
        if (ultimoGiro is DateTime giro && ora - giro > Sospeso && ora.Hour >= 5) cervello.PreavvisoDaCapo();
        ultimoGiro = ora;

        foreach (var a in arch.DaAvvisare(ora))
        {
            a.Avvisato = true; arch.Salva(a);
            if (Base(a) + Smetti < ora) continue; // troppo tardi (PC spento)
            ultimaVolta[a.Id] = ora;
            ev.Add(new EventoPromemoria(a, cervello.TestoPromemoria(a), false));
        }
        foreach (var a in arch.NonConfermati(ora))
        {
            if (Base(a) + Smetti < ora) { a.Confermato = true; arch.Salva(a); ultimaVolta.Remove(a.Id); continue; }
            if (ultimaVolta.TryGetValue(a.Id, out var u) && ora - u < Ripeti) continue;
            if (ev.OfType<EventoPromemoria>().Any(e => e.App.Id == a.Id)) continue;
            ultimaVolta[a.Id] = ora;
            ev.Add(new EventoPromemoria(a, cervello.TestoPromemoria(a), true));
        }

        // saluto all'accensione (e poi ogni 2 minuti finche' non risponde "si'"), solo se oggi ci sono ancora impegni
        var oggi = DateOnly.FromDateTime(ora);
        // (mai sopra un'altra domanda aperta: "A che ora?", "giusto?"...)
        if (ora.Hour >= 5 && !cervello.MattinoFatto(oggi) && ev.Count == 0 && !CiSonoPromemoriaAperti && !cervello.DomandaInCorso && Occupato?.Invoke() != true
            && (ultimoSaluto == null || ora - ultimoSaluto >= Ripeti))
        {
            if (cervello.SalutoMattino() is Risposta saluto)
            {
                ultimoSaluto = ora;
                ev.Add(new EventoMattino(saluto));
            }
            // e' il saluto dell'ACCENSIONE: se non c'e' (piu') niente da dire, per oggi non nasce dopo
            // (un impegno segnato adesso dal papa' lo sa gia')
            else cervello.MattinoChiuso(oggi);
        }

        // l'avviso dei giorni prima (domani, dopodomani, tra tre giorni)
        if (cervello.PreavvisoAperto)
        {
            // sta bussando: dopo un quarto d'ora senza risposta smette (riprova piu' tardi); intanto ogni due minuti lo ridice
            if (ora - cervello.PreavvisoDal >= Smetti || cervello.TestoPreavviso(ora) is not string ancora) cervello.ChiudiPreavviso();
            else if (ev.Count == 0 && !CiSonoPromemoriaAperti && !cervello.DomandaInCorso && Occupato?.Invoke() != true && ora - ultimoPreavviso >= Ripeti)
            {
                ultimoPreavviso = ora;
                ev.Add(new EventoPreavviso(ancora, true));
            }
        }
        // (quando oggi ci sono impegni lo dice il saluto qui sopra, dopo il "si'": da solo parte quando il saluto non c'e')
        else if (ev.Count == 0 && cervello.MattinoFatto(oggi) && !cervello.PreavvisoFatto(oggi) && PreavvisoDovuto(ora)
                 && !CiSonoPromemoriaAperti && !cervello.DomandaInCorso && Occupato?.Invoke() != true && Impegnato?.Invoke() != true)
        {
            if (cervello.ApriPreavviso(ora) is string avviso)
            {
                ultimoPreavviso = ora;
                ev.Add(new EventoPreavviso(avviso, false));
            }
        }
        return ev;
    }

    /// <summary>E' il momento dell'avviso dei giorni prima? All'accensione (o al risveglio del computer sospeso); se resta acceso, la mattina alle 9;
    /// se nessuno ha risposto, di nuovo ogni ora (dalle 9 alle 21) finche' qualcuno risponde; se l'hanno rimandato
    /// ("ricordamelo tra dieci minuti"), a quell'ora.</summary>
    bool PreavvisoDovuto(DateTime ora)
    {
        if (cervello.PreavvisoRimandatoA is DateTime rimandato) return ora >= rimandato;
        if (cervello.PreavvisoTentato is not DateTime ultimo) return true;           // all'accensione
        if (ora.Hour < PrimaOra || ora.Hour >= UltimaOra) return false;
        return ultimo < ora.Date.AddHours(PrimaOra) || ora - ultimo >= Riprova;
    }

    /// <summary>Quanto aspettare prima del prossimo evento utile (per non svegliare il PC inutilmente).</summary>
    public bool CiSonoPromemoriaAperti => arch.NonConfermati(adesso()).Count > 0;
}
