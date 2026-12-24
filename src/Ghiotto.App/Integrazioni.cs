using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Windows.Threading;
using Ghiotto.Core;

namespace Ghiotto.App;

/// <summary>Posta di Thunderbird (solo lettura) e calendari Google/Outlook, tutto in sottofondo: se qualcosa non va, il gatto funziona lo stesso.</summary>
sealed class Integrazioni : IDisposable
{
    readonly Archivio arch; readonly Impostazioni imp;
    readonly Posta posta;
    readonly CalendarioGoogle google; readonly CalendarioMicrosoft microsoft;
    readonly CalendarioIcs ics;
    readonly CalendarioThunderbird thunderbird;
    readonly Sincronizzatore sinc;
    readonly CancellationTokenSource stop = new();
    readonly DispatcherTimer tPosta = new() { Interval = TimeSpan.FromMinutes(30) };
    readonly DispatcherTimer tCal = new() { Interval = TimeSpan.FromMinutes(10) };
    readonly DispatcherTimer presto = new() { Interval = TimeSpan.FromSeconds(5) };
    int inCorsoPosta, inCorsoCal;
    string ultimoCal = "", ultimoPosta = "";

    public ICercaMail Posta { get; }
    public event Action? Cambiato;

    public Integrazioni(Archivio a, Impostazioni i, Dispatcher ui)
    {
        arch = a; imp = i;
        posta = new Posta(Percorsi.IndicePosta, Percorsi.Allegati) { Log = m => Percorsi.Scrivi("[posta] " + m) };
        Posta = new SoloSeAttiva(posta, imp);
        static byte[] P(byte[] b) => ProtectedData.Protect(b, null, DataProtectionScope.CurrentUser);
        static byte[] S(byte[] b) => ProtectedData.Unprotect(b, null, DataProtectionScope.CurrentUser);
        google = new CalendarioGoogle(imp, Path.Combine(Percorsi.Dati, "token_google.bin"), P, S);
        microsoft = new CalendarioMicrosoft(imp, Path.Combine(Percorsi.Dati, "token_microsoft.bin"), P, S);
        ics = new CalendarioIcs(() => imp.CalendariLink);
        // il calendario dentro Thunderbird: si legge dal suo archivio sul computer (mai scritto), come la posta
        thunderbird = new CalendarioThunderbird(() => imp.ProfiloThunderbird is { Length: > 0 } p && Directory.Exists(p) ? p : Core.Posta.TrovaProfiloThunderbird());
        sinc = new Sincronizzatore(arch, new ICalendarioRemoto[] { google, microsoft, ics, thunderbird }) { Log = m => Percorsi.Scrivi("[calendari] " + m), PreavvisoMin = imp.PreavvisoMin };
        tPosta.Tick += (_, _) => IndicizzaPosta();
        tCal.Tick += (_, _) => _ = Sincronizza();
        presto.Tick += (_, _) => { presto.Stop(); _ = Sincronizza(); };
    }

    public void Avvia()
    {
        // al primo avvio aspetta un minuto: il computer del papa' deve prima finire di accendersi
        var t0 = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
        t0.Tick += (_, _) => { t0.Stop(); IndicizzaPosta(); _ = Sincronizza(); };
        t0.Start(); tPosta.Start(); tCal.Start();
    }

    // ---------------------------------------------------------------- posta
    void IndicizzaPosta()
    {
        if (!imp.LeggiMail || Interlocked.Exchange(ref inCorsoPosta, 1) == 1) return;
        Task.Run(() =>
        {
            try
            {
                var prof = imp.ProfiloThunderbird is { Length: > 0 } p && Directory.Exists(p) ? p : Core.Posta.TrovaProfiloThunderbird();
                if (prof == null) { ultimoPosta = "Thunderbird non trovato su questo computer."; return; }
                // priorita' bassa: non deve rallentare il computer
                try { Thread.CurrentThread.Priority = ThreadPriority.BelowNormal; } catch { }
                var n = posta.Indicizza(prof, stop.Token);
                ultimoPosta = $"Mail lette: {posta.Quanti()} (nuove ora: {n}).";
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { ultimoPosta = "Errore nella lettura della posta."; Percorsi.Scrivi("posta: " + e); }
            finally { Interlocked.Exchange(ref inCorsoPosta, 0); }
        });
    }
    public void RiavviaPosta() { if (imp.LeggiMail) IndicizzaPosta(); }
    public string StatoPosta() => imp.LeggiMail ? (ultimoPosta.Length > 0 ? ultimoPosta : "La lettura parte un minuto dopo l'accensione.") : "Spento.";

    // ---------------------------------------------------------------- calendari
    public void SincronizzaPresto() { presto.Stop(); presto.Start(); }

    /// <summary>Una sincronizzazione chiesta mentre ce n'era gia' una in corso (quella che legge anche lo storico dura di piu'):
    /// non si perde, si fa appena l'altra finisce. Cosi' un appuntamento appena segnato arriva subito anche sugli altri calendari.</summary>
    bool calDaRifare;

    async Task Sincronizza()
    {
        if (Interlocked.Exchange(ref inCorsoCal, 1) == 1) { calDaRifare = true; return; }
        try
        {
            if (!await google.Collegato() && !await microsoft.Collegato() && !await ics.Collegato() && !await thunderbird.Collegato()) return;
            sinc.PreavvisoMin = imp.PreavvisoMin;
            var n = await Task.Run(() => sinc.Sincronizza(stop.Token));
            ultimoCal = $"Ultimo aggiornamento: {DateTime.Now:HH:mm}.";
            if (n > 0) Cambiato?.Invoke();
        }
        catch (Exception e) { Percorsi.Scrivi("sincronizzazione: " + e.Message); ultimoCal = "Non riesco ad aggiornare i calendari (internet?)."; }
        finally
        {
            Interlocked.Exchange(ref inCorsoCal, 0);
            if (calDaRifare) { calDaRifare = false; SincronizzaPresto(); }
        }
    }

    public string StatoCalendari()
    {
        var g = File.Exists(Path.Combine(Percorsi.Dati, "token_google.bin"));
        var m = File.Exists(Path.Combine(Percorsi.Dati, "token_microsoft.bin"));
        var nomi = new List<string>();
        if (g) nomi.Add("Google");
        if (m) nomi.Add("Outlook");
        int n = imp.CalendariLink.Count;
        if (n > 0) nomi.Add(n == 1 ? "1 calendario col link" : $"{n} calendari col link");
        if (thunderbird.Letti > 0) nomi.Add("il calendario di Thunderbird");
        var s = nomi.Count == 0 ? "Gli appuntamenti del telefono arrivano anche a Ghiotto. Non è obbligatorio."
                                : "Collegato: " + string.Join(", ", nomi) + ".";
        return ultimoCal.Length > 0 ? s + " " + ultimoCal : s;
    }

    /// <summary>C'e' la chiave per il collegamento completo (anche in scrittura)? Senza, si usa il link.</summary>
    public bool HaChiave(string quale) =>
        !string.IsNullOrWhiteSpace(quale == "google" ? imp.GoogleClientId : imp.MicrosoftClientId);

    /// <summary>Il link iCal incollato: si controlla che funzioni, si salva e si leggono subito gli appuntamenti.</summary>
    public async Task<string> CollegaLink(string testo)
    {
        var url = CalendarioIcs.Normalizza(testo);
        if (url == null) return "Questo non sembra un link. Copialo di nuovo e incollalo qui.";
        if (imp.CalendariLink.Contains(url)) return "Questo calendario è già collegato. " + StatoCalendari();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        cts.CancelAfter(TimeSpan.FromSeconds(60));
        int n;
        try { n = await ics.Prova(url, cts.Token); }
        catch (InvalidDataException e) { return e.Message; }
        catch (Exception e) { Percorsi.Scrivi("link calendario: " + e.Message); return "Non riesco ad aprire il link (internet?). Riprova tra poco."; }
        imp.CalendariLink.Add(url); imp.Salva();
        await Sincronizza();
        return $"Fatto! Calendario collegato ({n} appuntamenti nei prossimi mesi). " + StatoCalendari();
    }

    /// <summary>Toglie i calendari col link (gli appuntamenti gia' arrivati restano).</summary>
    public string ScollegaLink()
    {
        imp.CalendariLink.Clear(); imp.Salva();
        return StatoCalendari();
    }

    public async Task<string> Collega(string quale)
    {
        ICalendarioRemoto cal = quale == "google" ? google : microsoft;
        if (quale == "google" && string.IsNullOrWhiteSpace(imp.GoogleClientId))
            return "Manca la chiave Google (GoogleClientId nelle impostazioni): vedi la guida LEGGIMI, sezione Calendari.";
        if (quale == "microsoft" && string.IsNullOrWhiteSpace(imp.MicrosoftClientId))
            return "Manca la chiave Microsoft (MicrosoftClientId nelle impostazioni): vedi la guida LEGGIMI, sezione Calendari.";
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        cts.CancelAfter(TimeSpan.FromMinutes(5));
        await cal.Collega(url => { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); return Task.CompletedTask; }, cts.Token);
        await Sincronizza();
        return (quale == "google" ? "Google" : "Outlook") + " collegato! " + StatoCalendari();
    }

    public void Dispose() { stop.Cancel(); tPosta.Stop(); tCal.Stop(); posta.Dispose(); }

    /// <summary>Se la lettura della posta e' spenta nelle impostazioni, non cerca nulla.</summary>
    sealed class SoloSeAttiva(Posta p, Impostazioni i) : ICercaMail
    {
        public IReadOnlyList<MailTrovata> Cerca(string d, int max = 5, DateTime? da = null, DateTime? a = null) =>
            i.LeggiMail ? p.Cerca(d, max, da, a) : Array.Empty<MailTrovata>();
        public string Correggi(string d) => i.LeggiMail ? p.Correggi(d) : d;
        public IReadOnlyList<MailTrovata> CercaOvunque(string d, int max = 40, DateTime? da = null, DateTime? a = null) =>
            i.LeggiMail ? p.CercaOvunque(d, max, da, a) : Array.Empty<MailTrovata>();
        public IReadOnlyList<MailTrovata> CercaTutte(string d, int max = 40, DateTime? da = null, DateTime? a = null) =>
            i.LeggiMail ? p.CercaTutte(d, max, da, a) : Array.Empty<MailTrovata>();
        public IReadOnlyList<MailTrovata> CercaMentreScrive(string d, int max = 40, DateTime? da = null, DateTime? a = null) =>
            i.LeggiMail ? p.CercaMentreScrive(d, max, da, a) : Array.Empty<MailTrovata>();
        public bool DistingueLePersone => p.DistingueLePersone;
        public IReadOnlyList<MailTrovata> CercaPersone(string parole, string? mittente, string? destinatario, int max = 40, DateTime? da = null, DateTime? a = null) =>
            i.LeggiMail ? p.CercaPersone(parole, mittente, destinatario, max, da, a) : Array.Empty<MailTrovata>();
    }
}
