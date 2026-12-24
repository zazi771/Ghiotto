using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace Ghiotto.Core;

/// <summary>
/// L'anteprima con la barra spaziatrice (puntatore su una riga dei risultati + barra): qui le decisioni che non hanno bisogno
/// di Windows, cosi' si provano. Che cosa si mostra per una riga, e come se ne parla nel registro (mai il nome: solo il tipo).
/// </summary>
public static class Anteprime
{
    /// <summary>Come si mostra una cosa in grande.</summary>
    public enum Come
    {
        /// <summary>Niente anteprima (un'impostazione di Windows, il risultato di un conto).</summary>
        Niente,
        /// <summary>La figura grande: la foto stessa, o l'icona di una cartella o di un programma.</summary>
        Figura,
        /// <summary>Il visualizzatore di Windows per quel tipo di file (si sfoglia); se non c'e' o non ce la fa, la figura grande.</summary>
        Visualizzatore,
        /// <summary>Una mail: chi la manda, a chi, quando e il testo, da leggere senza aprirla (chiesto dall'utente).</summary>
        Mail,
    }

    static readonly HashSet<string> Foto = new() { ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".heic", ".tif", ".tiff", ".ico" };
    static readonly Regex EstensioneVera = new(@"^\.[a-z0-9]{1,8}$");

    /// <summary>L'estensione di un file ("C:\a.b\Relazione.PDF" -> ".pdf"; senza estensione -> ""), minuscola.
    /// (A mano: il percorso e' di Windows anche quando le prove girano altrove.)</summary>
    public static string Estensione(string? percorso)
    {
        if (string.IsNullOrEmpty(percorso)) return "";
        int barra = Math.Max(percorso.LastIndexOf('\\'), percorso.LastIndexOf('/'));
        int punto = percorso.LastIndexOf('.');
        if (punto <= barra + 1 || punto == percorso.Length - 1) return "";      // niente punto nel nome, o solo in testa (".gitignore") o in coda
        return percorso[punto..].ToLowerInvariant();
    }

    /// <summary>Che anteprima ha una riga dei risultati: tipo = "file", "cartella", "app", "impostazione", "conto", "mail".</summary>
    public static Come PerRiga(string? tipo, string? percorso) => tipo switch
    {
        "file" => Foto.Contains(Estensione(percorso)) ? Come.Figura : Come.Visualizzatore,
        "cartella" or "app" => Come.Figura,
        "mail" => Come.Mail,
        _ => Come.Niente,
    };

    /// <summary>I documenti che Ghiotto mostra da se', in una finestra dove il testo si evidenzia e si copia (chiesto
    /// dall'utente: "anche pdf e word nelle anteprime devono avere testo selezionabile").</summary>
    public enum TestoVivo
    {
        /// <summary>Non e' roba sua: il visualizzatore di Windows, o la figura grande.</summary>
        No,
        /// <summary>Un PDF: sempre (il visualizzatore di Windows per i PDF mostra solo la figura delle pagine).</summary>
        Pdf,
        /// <summary>Un documento Word (.docx) su un computer senza il visualizzatore di Word: lo trasforma lui in una pagina.</summary>
        Word,
    }

    /// <summary>Questa riga si mostra nella finestra col testo che si evidenzia? <paramref name="windowsHaIlSuo"/> = Windows ha
    /// un suo visualizzatore per quell'estensione (per Word: c'e' Office, e resta quello, piu' fedele).
    /// I .doc vecchi no: senza Word non si sanno leggere.</summary>
    public static TestoVivo ConTestoVivo(string? tipo, string? percorso, bool windowsHaIlSuo)
    {
        if (PerRiga(tipo, percorso) != Come.Visualizzatore) return TestoVivo.No;
        return Estensione(percorso) switch
        {
            ".pdf" => TestoVivo.Pdf,
            ".docx" => windowsHaIlSuo ? TestoVivo.No : TestoVivo.Word,
            _ => TestoVivo.No,
        };
    }

    /// <summary>Un indirizzo senza l'ancora in fondo ("file:///C:/a.pdf#page=3" -> "file:///C:/a.pdf").</summary>
    public static string SenzaAncora(string? indirizzo)
    {
        if (string.IsNullOrEmpty(indirizzo)) return "";
        int i = indirizzo.IndexOf('#');
        return i < 0 ? indirizzo : indirizzo[..i];
    }

    /// <summary>Dentro l'anteprima di un documento si resta su quel documento: un collegamento (alla rete, a un altro file)
    /// non si segue. <paramref name="documento"/> = l'indirizzo del documento in anteprima; si puo' andare solo a un altro
    /// punto dello stesso documento (un'ancora), o alla pagina vuota del motore.</summary>
    public static bool SiPuoAndare(string? documento, string? dove)
    {
        if (string.IsNullOrEmpty(dove)) return false;
        if (dove.StartsWith("about:", StringComparison.OrdinalIgnoreCase)) return true;
        return documento is { Length: > 0 } && string.Equals(SenzaAncora(dove), SenzaAncora(documento), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>La pagina che mostra un documento Word trasformato: un foglio bianco col testo (<paramref name="corpo"/> = il
    /// documento gia' trasformato in titoli, paragrafi, tabelle e figure). Dentro la pagina niente programmi e niente rete:
    /// solo testo, stile e le figure del documento stesso.</summary>
    public static string PaginaDelDocumento(string? corpo)
    {
        if (string.IsNullOrWhiteSpace(corpo)) corpo = "<p class=\"vuoto\">(Questo documento non ha testo da mostrare.)</p>";
        const string stile =
            "html{background:#f2f2f7}" +
            "body{margin:0;padding:24px 16px 40px;font-family:Calibri,'Segoe UI',Arial,sans-serif;font-size:12.5pt;line-height:1.45;color:#1c1c1e}" +
            ".foglio{background:#fff;max-width:820px;margin:0 auto;padding:48px 56px;box-shadow:0 1px 8px rgba(0,0,0,.18);overflow-wrap:break-word}" +
            "h1{font-size:20pt}h2{font-size:16pt}h3{font-size:13.5pt}h1,h2,h3,h4{margin:1em 0 .4em;line-height:1.25}" +
            "p{margin:0 0 .7em}img{max-width:100%;height:auto}" +
            "table{border-collapse:collapse;margin:.6em 0}td,th{border:1px solid #b9b9c0;padding:4px 8px;vertical-align:top}" +
            ".vuoto{color:#6e6e73;text-align:center}";
        return "<!DOCTYPE html><html lang=\"it\"><head><meta charset=\"utf-8\">"
             + "<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; img-src data:; style-src 'unsafe-inline'\">"
             + "<style>" + stile + "</style></head><body><div class=\"foglio\">" + corpo + "</div></body></html>";
    }

    /// <summary>Le voci del menu del tasto destro che restano nell'anteprima di un documento: copiare e selezionare tutto.
    /// (Stampa, salva, cerca nel web, ricarica... non sono cose da anteprima.)</summary>
    public static bool VoceDelMenu(string? nome) => nome is "copy" or "selectAll";

    /// <summary>Le frecce ad anteprima aperta: a quale riga dell'elenco si passa. <paramref name="righe"/> = le righe sullo
    /// schermo, nell'ordine in cui si vedono (tipo e percorso); <paramref name="qui"/> = quella in anteprima adesso.
    /// Le righe senza anteprima si saltano; in cima e in fondo ci si ferma (niente giro). -1 = non c'e' dove andare.</summary>
    public static int RigaVicina(IReadOnlyList<(string? Tipo, string? Percorso)> righe, int qui, bool avanti)
    {
        if (qui < 0 || qui >= righe.Count) return -1;
        int passo = avanti ? 1 : -1;
        for (int i = qui + passo; i >= 0 && i < righe.Count; i += passo)
            if (PerRiga(righe[i].Tipo, righe[i].Percorso) != Come.Niente) return i;
        return -1;
    }

    // ---------------------------------------------------------------- i file di testo, mostrati da Ghiotto
    // (Il visualizzatore dei testi di Windows, ospitato dentro Ghiotto, bloccava le frecce dell'anteprima per 8-14 secondi
    // quando si passava a un altro file ("si blocca al secondo risultato"), anche con file di poche righe. Il perche' non si
    // e' trovato: fuori da Ghiotto risponde in millesimi di secondo. Il testo lo mostra Ghiotto: compare subito, si
    // evidenzia e si copia. Provato dall'utente sul suo PC il 23 dicembre: le frecce non si bloccano piu'.)
    /// <summary>Quanti byte di un file di testo si leggono per l'anteprima.</summary>
    public const int ByteDiTesto = 400_000;
    /// <summary>Quanti caratteri di un file di testo si mostrano in anteprima (oltre, l'anteprima dice che il file continua).</summary>
    public const int MaxTesto = 100_000;
    public const string TestoContinua = "(Il file continua: per vederlo tutto fai clic sulla sua riga.)";

    static readonly Lazy<System.Text.Encoding> Windows1252 = new(() =>
    {
        try
        {
            System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
            return System.Text.Encoding.GetEncoding(1252);
        }
        catch { return System.Text.Encoding.Latin1; }
    });

    static string Decodifica(System.Text.Encoding alfabeto, byte[] dati, int da)
    {
        // (col decodificatore, e senza "chiudere": un carattere tagliato a meta' in fondo - si legge solo l'inizio del file -
        // non e' un errore, semplicemente non c'e')
        var d = alfabeto.GetDecoder();
        var caratteri = new char[alfabeto.GetMaxCharCount(dati.Length - da)];
        int n = d.GetChars(dati, da, dati.Length - da, caratteri, 0, flush: false);
        return new string(caratteri, 0, n);
    }

    /// <summary>Il testo di un file da mostrare in anteprima, dai suoi primi byte. null = non e' un testo (un programma, una
    /// figura, un archivio): niente anteprima di testo. <paramref name="tronco"/> = il file e' piu' lungo dei byte letti.
    /// Alfabeti: quello segnato in testa al file; senza segno UTF-8 se lo e' davvero, se no quello vecchio di Windows.</summary>
    public static string? TestoDelFile(byte[]? dati, bool tronco)
    {
        if (dati == null) return null;
        if (dati.Length == 0) return "";
        string testo;
        if (dati.Length >= 3 && dati[0] == 0xEF && dati[1] == 0xBB && dati[2] == 0xBF) testo = Decodifica(new System.Text.UTF8Encoding(false, false), dati, 3);
        else if (dati.Length >= 2 && dati[0] == 0xFF && dati[1] == 0xFE) testo = Decodifica(System.Text.Encoding.Unicode, dati, 2);
        else if (dati.Length >= 2 && dati[0] == 0xFE && dati[1] == 0xFF) testo = Decodifica(System.Text.Encoding.BigEndianUnicode, dati, 2);
        else
        {
            int guardati = Math.Min(dati.Length, 8192), pari = 0, dispari = 0;
            for (int i = 0; i < guardati; i++) if (dati[i] == 0) { if (i % 2 == 0) pari++; else dispari++; }
            if (pari + dispari > 0)
            {
                // byte a zero: o e' UTF-16 senza segno in testa (un byte si' e uno no e' zero), o non e' un testo
                int meta = guardati / 2;
                if (meta > 0 && dispari * 10 >= meta * 6 && pari * 20 <= meta) testo = Decodifica(System.Text.Encoding.Unicode, dati, 0);
                else if (meta > 0 && pari * 10 >= meta * 6 && dispari * 20 <= meta) testo = Decodifica(System.Text.Encoding.BigEndianUnicode, dati, 0);
                else return null;
            }
            else
            {
                try { testo = Decodifica(new System.Text.UTF8Encoding(false, true), dati, 0); }
                catch (System.Text.DecoderFallbackException) { testo = Windows1252.Value.GetString(dati); }
            }
        }
        // un "testo" pieno di caratteri di comando non e' un testo
        int comandi = 0, quanti = Math.Min(testo.Length, 4000);
        for (int i = 0; i < quanti; i++) { char c = testo[i]; if (c == '\uFFFD' || c < ' ' && c is not ('\t' or '\n' or '\r' or '\f')) comandi++; }
        if (quanti > 0 && comandi * 20 > quanti) return null;
        testo = testo.Replace("\r\n", "\n").Replace('\r', '\n');
        if (testo.Length > 0 && testo[0] == '\uFEFF') testo = testo[1..];
        testo = Regex.Replace(testo, @"[\x00-\x08\x0B\x0C\x0E-\x1F]", "");
        bool continua = tronco;
        if (testo.Length > MaxTesto) { testo = testo[..MaxTesto]; continua = true; }
        if (!continua) return testo;
        // (tagliato: si finisce a fine riga, se ce n'e' una li' vicino, non a meta' di una parola)
        int riga = testo.LastIndexOf('\n');
        if (riga > testo.Length - 2000 && riga > 0) testo = testo[..riga];
        return testo.TrimEnd() + "\n…\n" + TestoContinua;
    }

    /// <summary>Come si chiama la riga nel registro: il tipo e, per i file, l'estensione. MAI il nome o la cartella.
    /// Un "estensione" strana ("relazione.finale di mario") e' un pezzo del nome: non si scrive.</summary>
    public static string Etichetta(string? tipo, string? percorso)
    {
        switch (tipo)
        {
            case "cartella": return "cartella";
            case "app": return "programma";
            case "impostazione": return "impostazione";
            case "mail": return "mail";
            case "file":
                var e = Estensione(percorso);
                return e.Length == 0 ? "file senza estensione" : EstensioneVera.IsMatch(e) ? "file " + e : "file con un'estensione insolita";
            default: return "riga";
        }
    }
}

/// <summary>
/// Quando la barra spaziatrice e' "presa" per l'anteprima. La lista dei risultati non ha mai la tastiera, quindi il tasto si
/// guarda con un gancio di tastiera di Windows che vede TUTTI i tasti, di qualunque programma: qui si decide, tasto per tasto,
/// se quel tasto e' nostro (si inghiotte e si apre/chiude l'anteprima) o se passa al programma che lo aspetta.
/// Regole:
///  - solo barra spaziatrice (apre e chiude), Esc (chiude, solo ad anteprima aperta) e le quattro frecce (solo ad anteprima
///    aperta: su e sinistra = la riga prima dell'elenco, giu' e destra = la riga dopo, come in Quick Look del Mac; deciso
///    dall'utente: "Frecce cambiano file"); tutti gli altri tasti passano sempre, e le frecce senza anteprima aperta pure;
///  - mai con Ctrl, Alt o il tasto Windows premuti (Alt+Spazio chiama il gatto);
///  - ad anteprima chiusa: solo se il puntatore e' davvero sopra la lista, su una riga che ha un'anteprima;
///  - col puntatore su una riga la barra apre SEMPRE l'anteprima, anche mentre si sta scrivendo nella barra di Ghiotto o in un
///    altro programma (deciso dall'utente: "Apre anteprima"). Nessun'altra condizione;
///  - tenere premuto non apre e chiude a raffica: vale la prima pressione, le ripetizioni fanno la fine della prima;
///  - di un tasto inghiottito si inghiotte anche il rilascio; di un tasto lasciato passare passa anche il rilascio;
///  - se la finestra di Ghiotto non da' segni di vita (occupata) non si inghiotte niente.
/// </summary>
public static class TastoAnteprima
{
    public enum Tasto { Altro, Spazio, Esc, FrecciaSu, FrecciaGiu, FrecciaSinistra, FrecciaDestra }

    /// <summary>E' una delle quattro frecce.</summary>
    public static bool Freccia(Tasto t) => t is Tasto.FrecciaSu or Tasto.FrecciaGiu or Tasto.FrecciaSinistra or Tasto.FrecciaDestra;

    /// <summary>Lo stato della lista dei risultati, deciso dalla finestra.</summary>
    public enum Stato
    {
        /// <summary>Niente da prendere (il gancio non dovrebbe nemmeno esserci).</summary>
        Spento,
        /// <summary>Il puntatore e' su una riga che ha un'anteprima.</summary>
        SuUnaRiga,
        /// <summary>Un'anteprima e' aperta.</summary>
        Aperta,
    }

    public enum Mossa
    {
        Niente, Alterna, Chiudi,
        /// <summary>Freccia su o sinistra ad anteprima aperta: l'anteprima passa alla riga prima dell'elenco.</summary>
        Prima,
        /// <summary>Freccia giu' o destra ad anteprima aperta: l'anteprima passa alla riga dopo dell'elenco.</summary>
        Dopo,
    }

    /// <summary>Perche' una pressione e' stata presa o lasciata passare (finisce nel registro: serve a capire un "non succede niente").</summary>
    public enum Perche
    {
        /// <summary>Non e' una pressione nuova della barra o di Esc (un altro tasto, un rilascio, una ripetizione, Esc senza anteprima).</summary>
        NonConta,
        Preso,
        /// <summary>Ctrl, Alt o il tasto Windows sono giu'.</summary>
        Modificatori,
        /// <summary>La finestra di Ghiotto non da' segni di vita: non aprirebbe niente.</summary>
        FinestraFerma,
        /// <summary>Non c'e' ne' una riga sotto il puntatore ne' un'anteprima aperta.</summary>
        Spento,
        /// <summary>La finestra crede il puntatore su una riga, ma sopra la lista non c'e' piu'.</summary>
        FuoriDallaLista,
    }

    /// <summary>Inghiotti = il tasto non arriva al programma che ha la tastiera. Mossa = cosa deve fare la finestra.</summary>
    public readonly record struct Esito(bool Inghiotti, Mossa Mossa, Perche Perche);

    /// <summary>Un tasto che puo' restare giu'.</summary>
    public struct Premuto
    {
        /// <summary>E' giu' (dalla prima pressione al rilascio).</summary>
        public bool Giu;
        /// <summary>Quella pressione l'abbiamo presa noi: si inghiottono anche ripetizioni e rilascio.</summary>
        public bool Preso;
        /// <summary>Quando e' arrivata l'ultima pressione (anche ripetuta), in millisecondi.</summary>
        public long Alle;
    }

    /// <summary>Quello che il gancio ricorda tra un tasto e l'altro.</summary>
    public sealed class Ricordi
    {
        public Premuto Spazio, Esc, FrecciaSu, FrecciaGiu, FrecciaSinistra, FrecciaDestra;

        /// <summary>Il gancio e' appena stato messo: una barra che e' gia' giu' (tenuta premuta in un altro programma)
        /// non e' una pressione nuova, e le sue ripetizioni passano. Lo stesso per Esc e per le frecce.</summary>
        public void Ricomincia(bool spazioGiaGiu, bool escGiaGiu, long adesso,
                               bool suGiaGiu = false, bool giuGiaGiu = false, bool sinistraGiaGiu = false, bool destraGiaGiu = false)
        {
            Spazio = new Premuto { Giu = spazioGiaGiu, Alle = adesso };
            Esc = new Premuto { Giu = escGiaGiu, Alle = adesso };
            FrecciaSu = new Premuto { Giu = suGiaGiu, Alle = adesso };
            FrecciaGiu = new Premuto { Giu = giuGiaGiu, Alle = adesso };
            FrecciaSinistra = new Premuto { Giu = sinistraGiaGiu, Alle = adesso };
            FrecciaDestra = new Premuto { Giu = destraGiaGiu, Alle = adesso };
        }

        /// <summary>Un tasto che abbiamo preso e' ancora giu': il suo rilascio deve trovare il gancio ancora al suo posto.</summary>
        public bool Tenuto(long adesso) => Tenuto(Spazio, adesso) || Tenuto(Esc, adesso)
            || Tenuto(FrecciaSu, adesso) || Tenuto(FrecciaGiu, adesso) || Tenuto(FrecciaSinistra, adesso) || Tenuto(FrecciaDestra, adesso);
        static bool Tenuto(in Premuto t, long adesso) => t.Preso && adesso - t.Alle <= Rilascio;
    }

    /// <summary>Un tasto tenuto giu' si ripete (al piu' tardi ogni due secondi, con la tastiera rallentata delle opzioni di
    /// accessibilita'). Se dall'ultima pressione e' passato piu' di cosi', il rilascio e' andato perso (capita quando Windows
    /// cambia schermo): la prossima pressione e' nuova, non una ripetizione.</summary>
    public const int Rilascio = 3000;

    /// <param name="m">la memoria del gancio (viene aggiornata)</param>
    /// <param name="tasto">quale tasto</param>
    /// <param name="giu">premuto (anche le ripetizioni di un tasto tenuto giu') oppure rilasciato</param>
    /// <param name="modificatori">Ctrl, Alt o il tasto Windows sono giu'</param>
    /// <param name="stato">lo stato della lista deciso dalla finestra</param>
    /// <param name="sullaLista">il puntatore e' davvero sopra la finestra della lista (guardato adesso)</param>
    /// <param name="vivo">la finestra di Ghiotto ha dato segni di vita da poco</param>
    /// <param name="adesso">l'ora, in millisecondi</param>
    public static Esito Decidi(Ricordi m, Tasto tasto, bool giu, bool modificatori, Stato stato, bool sullaLista, bool vivo, long adesso)
    {
        if (tasto == Tasto.Altro) return new(false, Mossa.Niente, Perche.NonConta);
        ref Premuto t = ref m.Spazio;
        switch (tasto)
        {
            case Tasto.Esc: t = ref m.Esc; break;
            case Tasto.FrecciaSu: t = ref m.FrecciaSu; break;
            case Tasto.FrecciaGiu: t = ref m.FrecciaGiu; break;
            case Tasto.FrecciaSinistra: t = ref m.FrecciaSinistra; break;
            case Tasto.FrecciaDestra: t = ref m.FrecciaDestra; break;
        }
        if (!giu)
        {
            bool preso = t.Preso;
            t = default;
            return new(preso, Mossa.Niente, Perche.NonConta);
        }
        if (t.Giu && adesso - t.Alle <= Rilascio)
        {   // tenuto giu': fa la fine della prima pressione
            t.Alle = adesso;
            return new(t.Preso, Mossa.Niente, Perche.NonConta);
        }
        t = new Premuto { Giu = true, Alle = adesso };
        Perche p =
            stato == Stato.Spento ? Perche.Spento
            : Freccia(tasto) && stato != Stato.Aperta ? Perche.NonConta   // le frecce senza un'anteprima aperta sono tasti come gli altri
            : modificatori ? Perche.Modificatori
            : !vivo ? Perche.FinestraFerma
            : stato == Stato.Aperta ? Perche.Preso
            : tasto == Tasto.Esc ? Perche.NonConta           // Esc senza un'anteprima aperta e' un tasto come gli altri
            : !sullaLista ? Perche.FuoriDallaLista
            : Perche.Preso;
        if (p == Perche.Preso)
        {
            t.Preso = true;
            // (tenere giu' una freccia non sfoglia a raffica: una pressione, un file; le ripetizioni fanno la fine della prima)
            return new(true, tasto switch
            {
                Tasto.Spazio => Mossa.Alterna,
                Tasto.Esc => Mossa.Chiudi,
                Tasto.FrecciaSu or Tasto.FrecciaSinistra => Mossa.Prima,
                _ => Mossa.Dopo,
            }, p);
        }
        return new(false, Mossa.Niente, p);
    }

    // ---------------------------------------------------------------- il ripiego: il tasto prenotato
    /// <summary>I tasti da prenotare a Windows (RegisterHotKey) quando il gancio di tastiera non si riesce a mettere.
    /// Un tasto prenotato Windows lo toglie a TUTTI i programmi finche' resta prenotato, senza chiedere niente tasto per tasto:
    /// quindi si prenota solo nel momento in cui serve davvero.</summary>
    public readonly record struct Prenotati(bool Spazio, bool Esc);

    /// <summary>Che cosa prenotare adesso: la barra spaziatrice finche' il puntatore e' davvero sopra la lista su una riga che ha
    /// un'anteprima, o finche' un'anteprima e' aperta (per chiuderla); Esc solo finche' un'anteprima e' aperta.
    /// Niente se la finestra di Ghiotto non da' segni di vita: non aprirebbe nulla e la barra resterebbe tolta a tutti.</summary>
    /// <param name="stato">lo stato della lista deciso dalla finestra</param>
    /// <param name="sullaLista">il puntatore e' davvero sopra la finestra della lista (guardato adesso)</param>
    /// <param name="vivo">la finestra di Ghiotto ha dato segni di vita da poco</param>
    public static Prenotati DaPrenotare(Stato stato, bool sullaLista, bool vivo) => !vivo ? default : stato switch
    {
        Stato.Aperta => new(true, true),
        Stato.SuUnaRiga => new(sullaLista, false),
        _ => default,
    };

    /// <summary>Un tasto prenotato e' arrivato (Windows l'ha gia' tolto al programma che aveva la tastiera): che cosa fare.
    /// La barra apre o chiude; Esc chiude, e solo se un'anteprima e' aperta. (Le frecce con il ripiego non si prenotano:
    /// cambiano file solo con il gancio di tastiera, che e' il modo normale.)</summary>
    public static Mossa DaPrenotato(Tasto tasto, Stato stato) => tasto switch
    {
        Tasto.Spazio when stato != Stato.Spento => Mossa.Alterna,
        Tasto.Esc when stato == Stato.Aperta => Mossa.Chiudi,
        _ => Mossa.Niente,
    };
}

/// <summary>
/// Le figure gia' chieste a Windows (la figurina di una riga, la figura grande dell'anteprima), per non richiederle ogni volta
/// che la lista si ridisegna. Una figura arrivata si tiene. Una NON arrivata (il disco era occupato, il file era ancora in
/// scrittura, Windows ci ha messo troppo) si ricorda solo per poco: passato quel tempo la si richiede, e chi la vuole proprio
/// adesso (ha premuto la barra spaziatrice) la richiede subito. Prima un fallimento restava per sempre: di quella cosa
/// la figura non compariva piu' finche' Ghiotto non veniva riavviato.
/// </summary>
public sealed class FigureChieste<T> where T : class
{
    /// <summary>Per quanto non si richiede da soli una figura che Windows non ha dato (millisecondi).</summary>
    public const int RiprovaDopo = 15_000;
    /// <summary>Quante se ne tengono al massimo; oltre, si ricomincia da capo.</summary>
    public const int Massimo = 600;

    public enum Stato
    {
        /// <summary>Mai chiesta, o mancata da abbastanza tempo: va chiesta a Windows.</summary>
        DaChiedere,
        /// <summary>C'e' gia'.</summary>
        Pronta,
        /// <summary>Windows non l'ha data poco fa: per ora non si richiede (a meno che la si voglia proprio adesso).</summary>
        MancataDaPoco,
    }

    readonly ConcurrentDictionary<string, (T? figura, long alle)> gia = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="chiave">quale figura (la cosa e la grandezza)</param>
    /// <param name="adesso">l'ora, in millisecondi</param>
    /// <param name="figura">la figura, se c'e' gia'</param>
    /// <param name="subito">la si vuole proprio adesso: una mancata da poco si richiede lo stesso</param>
    public Stato Guarda(string chiave, long adesso, out T? figura, bool subito = false)
    {
        figura = null;
        if (!gia.TryGetValue(chiave, out var v)) return Stato.DaChiedere;
        if (v.figura != null) { figura = v.figura; return Stato.Pronta; }
        long passati = adesso - v.alle;
        return !subito && passati >= 0 && passati < RiprovaDopo ? Stato.MancataDaPoco : Stato.DaChiedere;
    }

    /// <summary>Windows ha risposto: la figura, o niente (null).</summary>
    public void Arrivata(string chiave, T? figura, long adesso)
    {
        if (gia.Count > Massimo) gia.Clear();
        // (due richieste insieme per la stessa cosa: una figura buona non viene sostituita dal fallimento dell'altra)
        gia.AddOrUpdate(chiave, (figura, adesso), (_, prima) => figura == null && prima.figura != null ? prima : (figura, adesso));
    }

    public int Quante => gia.Count;
}
