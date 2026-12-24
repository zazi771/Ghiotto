using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Ghiotto.Core;

/// <summary>
/// Che cosa puo' finire nel registro (ghiotto.log). Regola: quello che si SCRIVE nella barra non ci arriva mai, in nessuna forma:
/// ne' la frase, ne' la risposta di Ghiotto a quella frase (puo' ripeterne le parole), ne' i messaggi d'errore che la riportano.
/// Al suo posto una riga neutra che dice solo che tipo di risposta e' seguita. Quello che si DICE a voce resta scritto com'e'.
/// </summary>
public static class Registro
{
    /// <summary>Quello che compare al posto delle parole scritte.</summary>
    public const string NonRegistrato = "[testo non registrato]";

    /// <summary>Come comincia la riga di una frase detta a voce e accettata: quella resta sempre com'e'.</summary>
    public const string UtenteVoce = "UTENTE (voce): ";
    /// <summary>Come comincia la riga neutra della risposta a una frase scritta.</summary>
    public const string RispostaAScritto = "GHIOTTO: [risposta a una frase scritta: ";

    /// <summary>La riga della frase arrivata al cervello: a voce con le parole, scritta senza.</summary>
    public static string Utente(string testo, bool scritto) => scritto ? "UTENTE (scritto): " + NonRegistrato : UtenteVoce + testo;

    /// <summary>La riga della risposta: a una frase detta, le parole di Ghiotto; a una frase scritta, solo che tipo di risposta e'.</summary>
    public static string Ghiotto(Risposta r, bool aUnaFraseScritta)
        => aUnaFraseScritta ? RispostaAScritto + Genere(r) + "]" : "GHIOTTO: " + r.Testo;

    // ---------------------------------------------------------------- mentre il cervello lavora a una frase scritta
    [ThreadStatic] static int frasiScritte;

    /// <summary>Da tenere aperto (using) sul filo che lavora a una frase scritta, per tutto il lavoro: quello che in quel mentre
    /// altri pezzi del programma scrivono nel registro da quel filo (la posta che corregge una parola, una ricerca non valida)
    /// passa da <see cref="Riga"/> e ci arriva senza parole. Vale solo per quel filo: non segue timer ne' lavori avviati da li'.</summary>
    public static IDisposable FraseScritta() { frasiScritte++; return new Fine(); }

    sealed class Fine : IDisposable
    {
        bool fatto;
        public void Dispose() { if (fatto) return; fatto = true; if (frasiScritte > 0) frasiScritte--; }
    }

    /// <summary>Questo filo sta lavorando a una frase scritta.</summary>
    public static bool InFraseScritta => frasiScritte > 0;

    static readonly Regex InizioRiga = new(@"^(?:\[[^\]\r\n]{1,30}\]\s*)?(?:[^:'""`«“\r\n]{1,40}:(?:\s|$))?");

    /// <summary>Una riga che sta per finire nel registro (ci passa tutto: e' l'unico punto dove lo si scrive). Di solito resta com'e';
    /// se il filo sta lavorando a una frase scritta resta solo chi la scrive ("[posta] Posta: "), senza il resto.</summary>
    public static string Riga(string? riga)
    {
        if (riga == null) return "";
        if (frasiScritte <= 0) return riga;
        return InizioRiga.Match(riga).Value + NonRegistrato;
    }

    /// <summary>Che tipo di risposta e', senza una parola di quello che dice (ne' di quello che e' stato cercato o aperto).</summary>
    public static string Genere(Risposta r)
    {
        var p = new List<string>();
        if (r.Scena == Scena.Confuso) p.Add("non ha capito");
        if (r.File is { Count: > 0 } f) p.Add(f.Count == 1 ? "1 cosa trovata nel computer" : f.Count + " cose trovate nel computer");
        if (r.Mail is { Count: > 0 } m) p.Add(m.Count == 1 ? "1 mail trovata" : m.Count + " mail trovate");
        if (r.Appuntamenti is { Count: > 0 } a) p.Add(a.Count == 1 ? "1 appuntamento trovato" : a.Count + " appuntamenti trovati");
        if (r.Calendario != null) p.Add(r.CalendarioModificato ? "calendario cambiato" : "calendario");
        if (r.Azione != Azione.Nessuna) p.Add("azione " + r.Azione);
        if (r.Testo.TrimEnd().EndsWith('?')) p.Add("con una domanda");
        if (p.Count == 0) p.Add(r.Testo.Trim().Length == 0 ? "senza parole" : "una frase");
        return string.Join(", ", p);
    }

    // Le ultime descrizioni fatte da Errore(): sono fatte solo di nomi del programma (tipi, funzioni) e di numeri, quindi nel
    // registro restano intere anche quando una funzione si chiama come una parola scritta da poco ("Cerca", "Apri", "Segna").
    static readonly Queue<string> erroriDescritti = new();
    const int QuantiErrori = 64;

    /// <summary>Le descrizioni d'errore fatte da poco (per <see cref="ParoleScritte"/>: li' dentro non c'e' niente di scritto).</summary>
    internal static string[] ErroriDescritti() { lock (erroriDescritti) return erroriDescritti.ToArray(); }

    /// <summary>Un errore senza il suo messaggio (che puo' riportare le parole scritte o il nome di un file):
    /// il tipo, il codice e in che punto del programma e' successo.</summary>
    public static string Errore(Exception? e)
    {
        if (e == null) return "(nessun errore)";
        var s = Descrivi(e);
        lock (erroriDescritti)
            if (!erroriDescritti.Contains(s))
            {
                erroriDescritti.Enqueue(s);
                while (erroriDescritti.Count > QuantiErrori) erroriDescritti.Dequeue();
            }
        return s;
    }

    static string Descrivi(Exception e)
    {
        var sb = new System.Text.StringBuilder();
        int giri = 0;
        for (var x = e; x != null && giri < 4; x = x.InnerException, giri++)
        {
            if (giri > 0) sb.Append(" <- ");
            sb.Append(x.GetType().Name);
            if (x.HResult != 0) sb.Append(" 0x").Append(x.HResult.ToString("X8"));
        }
        try
        {
            var dove = new StackTrace(e, false).GetFrames()
                .Select(q => q.GetMethod()).Where(q => q != null)
                .Select(q => (q!.DeclaringType?.Name ?? "?") + "." + q.Name).Take(4).ToList();
            if (dove.Count > 0) sb.Append(" in ").Append(string.Join(" < ", dove));
        }
        catch { }
        return sb.ToString();
    }

    static readonly Regex Citato = new(
        "\"(?:\\\\.|[^\"\\\\])*\"" +        // "tra virgolette" (anche con \" dentro)
        "|`[^`]*`" +                        // `tra accenti`
        "|«[^»]*»|“[^”]*”" +                // «tra caporali» e “virgolette curve”
        "|'[^']*'");                        // 'tra apici'
    static readonly Regex Rimasto = new("[\"`«“'].*$");

    /// <summary>Una riga scritta da un altro programma (il motore di ricerca quando si pianta) senza quello che sta tra
    /// virgolette, apici o accenti: li' dentro ci puo' essere la frase cercata. Resta il punto del programma e il tipo di errore.</summary>
    public static string SenzaCitazioni(string? riga)
    {
        if (string.IsNullOrEmpty(riga)) return "";
        var s = Citato.Replace(riga, m => m.Value[0] + "…" + m.Value[^1]);
        // una virgoletta aperta e mai chiusa: da li' in poi non si sa cosa c'e'
        var resto = Regex.Replace(s, "\"…\"|`…`|«…»|“…”|'…'", "");
        if (Rimasto.Match(resto) is { Success: true } r)
        {
            int taglio = s.LastIndexOf(r.Value, StringComparison.Ordinal);
            if (taglio >= 0) s = s[..taglio] + "…";
        }
        return s;
    }
}

/// <summary>
/// Le parole battute nella barra negli ultimi minuti. La frase scritta e la sua risposta nel registro non ci sono (righe neutre);
/// ma Ghiotto quelle parole le puo' ridire dopo: nella conferma di una cosa cominciata scrivendo e finita a voce, a "ripeti",
/// quando si preme un tasto filtro, e il microfono risente la sua voce che le dice. Per questo, per <see cref="Durata"/>, in tutte
/// le righe scritte dopo quelle parole diventano "…". Una riga sola resta sempre com'e': la frase detta a voce dal papa' e accettata.
/// </summary>
public sealed class ParoleScritte
{
    /// <summary>Per quanto tempo una parola scritta resta fuori dal registro anche nelle righe che vengono dopo.</summary>
    public static readonly TimeSpan Durata = TimeSpan.FromMinutes(10);

    readonly Dictionary<string, DateTime> fino = new();      // parola (minuscola, senza accenti) -> fino a quando non si scrive
    static readonly Regex Parola = new(@"[\p{L}\p{N}]+");
    // parole che non dicono niente di quello che e' stato scritto (e stanno in quasi tutte le frasi di Ghiotto)
    static readonly HashSet<string> Comuni = new((
        "il lo la gli le un uno una di da in con su per tra fra che chi non piu ma ed del dello della dei degli delle al allo alla ai agli alle " +
        "dal dallo dalla dai dagli dalle nel nello nella nei negli nelle sul sullo sulla sui sugli sulle mio mia miei mie tuo tua tuoi tue suo sua " +
        "hai ha abbiamo avete hanno sono sei siamo siete era ero come dove quando cosa quale quali quanto quanti questo questa quello quella " +
        "anche poi ora gia mai solo tutto tutti tutta tutte ghiotto ehi").Split(' '));

    static string Chiave(string parola) => Testo.SenzaAccenti(parola.ToLowerInvariant());
    static bool Conta(string w) => (w.Length >= 3 || w.Any(char.IsDigit)) && !Comuni.Contains(w);

    /// <summary>Una frase scritta nella barra: da adesso le sue parole non si scrivono piu' nel registro, per un po'.</summary>
    public void Scritto(string? testo, DateTime adesso)
    {
        if (string.IsNullOrWhiteSpace(testo)) return;
        lock (fino)
            foreach (Match m in Parola.Matches(testo))
            {
                var w = Chiave(m.Value);
                if (Conta(w)) fino[w] = adesso + Durata;
            }
    }

    /// <summary>Ci sono parole scritte da poco?</summary>
    public bool Qualcuna(DateTime adesso) => Vive(adesso).Length > 0;

    string[] Vive(DateTime adesso)
    {
        lock (fino)
        {
            if (fino.Count == 0) return Array.Empty<string>();
            foreach (var vecchia in fino.Where(x => x.Value <= adesso).Select(x => x.Key).ToList()) fino.Remove(vecchia);
            return fino.Keys.ToArray();
        }
    }

    /// <summary>La riga com'e' da scrivere nel registro: senza le parole scritte da poco (al loro posto "…").
    /// Si guarda solo quello che viene dopo l'etichetta ("GHIOTTO: ", "mentre parlava, ignorato: "), tutta la riga se
    /// un'etichetta non c'e'; le righe neutre e la frase detta a voce e accettata non si toccano.</summary>
    public string Riga(string? riga, DateTime adesso)
    {
        if (string.IsNullOrEmpty(riga)) return riga ?? "";
        try
        {
            var parole = Vive(adesso);
            if (parole.Length == 0) return riga;
            if (riga.StartsWith(Registro.UtenteVoce, StringComparison.Ordinal) || riga.StartsWith(Registro.RispostaAScritto, StringComparison.Ordinal)) return riga;
            int da = riga.IndexOf(": ", StringComparison.Ordinal);
            da = da < 0 ? 0 : da + 2;       // (una riga senza etichetta si guarda tutta)
            var resto = riga[da..];
            // "[testo non registrato]" e' gia' il segno che li' c'era qualcosa di scritto: resta leggibile. E resta intera la
            // descrizione di un errore fatta da Registro.Errore (solo nomi del programma: si deve capire dove si e' rotto)
            var neutri = new List<(int da, int a)>();
            foreach (var intero in Registro.ErroriDescritti().Prepend(Registro.NonRegistrato))
                for (int i = resto.IndexOf(intero, StringComparison.Ordinal); i >= 0; i = resto.IndexOf(intero, i + 1, StringComparison.Ordinal))
                    neutri.Add((i, i + intero.Length));
            return riga[..da] + Parola.Replace(resto, m => !neutri.Any(n => m.Index >= n.da && m.Index < n.a) && Scritta(Chiave(m.Value), parole) ? "…" : m.Value);
        }
        catch { return "[riga non registrata]"; }      // nel dubbio non si scrive niente
    }

    /// <summary>La parola e' una di quelle scritte, o quasi: la stessa corretta dalla posta ("bolleta" -> "bolletta"),
    /// al plurale, o capita un po' male dal microfono quando la dice Ghiotto.</summary>
    static bool Scritta(string w, string[] parole)
    {
        foreach (var p in parole)
        {
            if (w == p) return true;
            int corta = Math.Min(w.Length, p.Length);
            if (corta >= 5 && Math.Abs(w.Length - p.Length) <= 2 && Correzioni.Distanza(w, p) <= (corta >= 8 ? 2 : 1)) return true;
        }
        return false;
    }
}
