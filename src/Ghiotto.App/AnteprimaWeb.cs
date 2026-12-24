using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using Ghiotto.Core;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Ghiotto.App;

/// <summary>
/// L'anteprima di PDF e documenti Word col testo che si puo' evidenziare e copiare (chiesto dall'utente il 23 dicembre:
/// "anche pdf e word nelle anteprime devono avere testo selezionabile"). Il visualizzatore di Windows per i PDF mostra
/// solo la figura delle pagine; qui il PDF si apre nel visualizzatore di Edge messo dentro la finestra di Ghiotto
/// (WebView2: fa parte di Windows 11 e dei Windows 10 aggiornati), dove il testo si evidenzia e si copia.
///  - PDF: sempre qui, se sul computer c'e' quel motore;
///  - .docx: se c'e' il visualizzatore di Word (Office) resta quello, piu' fedele; se non c'e', il documento viene
///    trasformato in una pagina (sul computer, niente rete) e mostrato qui;
///  - tutto il resto, e ogni volta che qui qualcosa non va (motore assente, non parte, il file non si apre): null o
///    <c>nonRiuscita</c>, e chi chiama usa il visualizzatore di Windows di prima, poi la figura grande. Mai peggio di prima.
/// E' un'anteprima, non un programma per navigare: niente rete, niente collegamenti, niente scaricamenti, niente stampa.
/// Il documento resta sul computer; nel registro mai il nome del file.
/// </summary>
static class AnteprimaWeb
{
    /// <summary>Quanto si aspetta che il documento compaia prima di tornare al visualizzatore di prima.</summary>
    const int Pazienza = 15;

    /// <summary>Apre l'anteprima. null = non e' roba per questa finestra, o il motore non c'e' (si usa quella di Windows).
    /// Se si rompe DOPO essere comparsa, la finestra si chiude e viene chiamata <paramref name="nonRiuscita"/>.</summary>
    public static Window? Apri(string file, string nome, Action<Window>? nonRiuscita = null)
    {
        string cosa = Anteprime.Etichetta("file", file);
        try
        {
            var est = Anteprime.Estensione(file);
            // (il visualizzatore di Word si cerca solo per i .docx: per i PDF non serve saperlo)
            var come = Anteprime.ConTestoVivo("file", file, est == ".docx" && Anteprima.HaVisualizzatore(est));
            if (come == Anteprime.TestoVivo.No) return null;
            if (!File.Exists(file)) return null;                             // (lo dice poi il visualizzatore di Windows)
            // (in una funzione a parte: se mancassero i pezzi di WebView2 l'errore nasce li' e si prende qui)
            return ApriDavvero(file, nome, cosa, come == Anteprime.TestoVivo.Word, nonRiuscita);
        }
        catch (Exception e)
        {
            Percorsi.Scrivi($"anteprima: {cosa}: visualizzatore di Edge: " + Registro.Errore(e));
            return null;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static Window? ApriDavvero(string file, string nome, string cosa, bool word, Action<Window>? nonRiuscita)
    {
        string? versione = null;
        try { versione = CoreWebView2Environment.GetAvailableBrowserVersionString(); }
        catch (Exception e) { Percorsi.Scrivi($"anteprima: {cosa}: il motore di Edge (WebView2) non c'e' su questo computer ({e.GetType().Name})"); return null; }
        if (string.IsNullOrEmpty(versione)) { Percorsi.Scrivi($"anteprima: {cosa}: il motore di Edge (WebView2) non c'e' su questo computer"); return null; }

        var (w, posto, aiuto) = Anteprima.Cornice(nome);
        aiuto.Text = "Preparo l'anteprima…";
        var web = new WebView2
        {
            // i dati del motore stanno nella cartella di Ghiotto, non in giro per il computer; e "in incognito": dei documenti
            // guardati non resta traccia nella sua cronologia
            CreationProperties = new CoreWebView2CreationProperties
            {
                UserDataFolder = Path.Combine(Percorsi.Dati, "anteprima_web"), Language = "it", IsInPrivateModeEnabled = true,
            },
        };
        posto.Child = web;

        bool decisa = false, chiusa = false, caricato = false;
        string? pagina = null;      // (solo per i .docx: la pagina provvisoria, buttata alla chiusura)
        // la prima volta il motore puo' metterci qualche secondo a partire; se non parte proprio, si torna al visualizzatore di prima
        var tempo = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Pazienza) };
        void Fallita(string perche)
        {
            if (decisa) return;
            decisa = true; tempo.Stop();
            if (chiusa) { Percorsi.Scrivi($"anteprima: {cosa}: chiusa mentre partiva il visualizzatore di Edge"); return; }
            Percorsi.Scrivi($"anteprima: {cosa}: nel visualizzatore di Edge non riesce ({perche})");
            try { w.Close(); } catch { }
            try { nonRiuscita?.Invoke(w); } catch (Exception e) { Percorsi.Scrivi("anteprima: ripiego: " + Registro.Errore(e)); }
        }
        void Riuscita()
        {
            if (decisa) return;
            decisa = true; tempo.Stop();
            aiuto.Text = Anteprima.AiutoSolito + " · il testo si può evidenziare e copiare";
            Percorsi.Scrivi($"anteprima: {cosa}: nel visualizzatore di Edge e' comparso");
        }
        // (se il documento ha cominciato a vedersi ma la conferma non e' arrivata, non si butta via una cosa che si vede)
        tempo.Tick += (_, _) => { if (caricato) Riuscita(); else Fallita("non parte in tempo"); };
        w.Closed += (_, _) =>
        {
            chiusa = true; tempo.Stop();
            try { web.Dispose(); } catch { }
            Butta(pagina);
        };

        async Task Avvia()
        {
            try
            {
                string indirizzo;
                if (word)
                {
                    pagina = await Task.Run(() => PaginaDaWord(file));       // (fuori dal filo della finestra: un documento grosso ci mette un po')
                    indirizzo = new Uri(pagina).AbsoluteUri;
                }
                else indirizzo = new Uri(file).AbsoluteUri;
                if (chiusa) { Butta(pagina); return; }
                await web.EnsureCoreWebView2Async();
                if (chiusa) return;
                var c = web.CoreWebView2;
                var s = c.Settings;
                s.AreDevToolsEnabled = false; s.IsStatusBarEnabled = false; s.IsWebMessageEnabled = false; s.AreHostObjectsAllowed = false;
                if (word) s.IsScriptEnabled = false;                         // la pagina fatta dal documento e' solo testo e figure
                // (impostazioni che i motori vecchi non hanno: se mancano non importa)
                // - niente "cerca" (Ctrl+F): ci si scriverebbe dentro, e la barra spaziatrice chiude l'anteprima
                try { s.AreBrowserAcceleratorKeysEnabled = false; } catch { }
                try { s.IsPasswordAutosaveEnabled = false; s.IsGeneralAutofillEnabled = false; } catch { }
                try { s.IsSwipeNavigationEnabled = false; } catch { }
                try { s.IsReputationCheckingRequired = false; } catch { }       // (i file sono del computer: niente domande alla rete)
                try
                {
                    s.HiddenPdfToolbarItems = CoreWebView2PdfToolbarItems.Save | CoreWebView2PdfToolbarItems.SaveAs | CoreWebView2PdfToolbarItems.Print
                                            | CoreWebView2PdfToolbarItems.Search | CoreWebView2PdfToolbarItems.FullScreen
                                            | CoreWebView2PdfToolbarItems.MoreSettings | CoreWebView2PdfToolbarItems.Bookmarks;
                }
                catch { }
                // - il tasto destro: restano solo "Copia" e "Seleziona tutto"
                try
                {
                    c.ContextMenuRequested += (_, e) =>
                    {
                        try
                        {
                            var voci = e.MenuItems;
                            for (int i = voci.Count - 1; i >= 0; i--) if (!Anteprime.VoceDelMenu(voci[i].Name)) voci.RemoveAt(i);
                            if (voci.Count == 0) e.Handled = true;
                        }
                        catch { e.Handled = true; }
                    };
                }
                catch { }
                // niente finestre nuove, niente scaricamenti, e si resta sul documento (i collegamenti non si seguono)
                string? documento = null; ulong numero = 0;      // il documento come lo chiama il motore, e il numero del suo caricamento
                c.NewWindowRequested += (_, e) => e.Handled = true;
                c.DownloadStarting += (_, e) => { e.Cancel = true; Fallita("vuole scaricare il file invece di mostrarlo"); };
                c.ProcessFailed += (_, e) =>
                {
                    if (e.ProcessFailedKind is not (CoreWebView2ProcessFailedKind.BrowserProcessExited or CoreWebView2ProcessFailedKind.RenderProcessExited)) return;
                    if (!decisa) { Fallita("il motore si e' fermato: " + e.ProcessFailedKind); return; }
                    Percorsi.Scrivi($"anteprima: {cosa}: il motore di Edge si e' fermato ({e.ProcessFailedKind}): chiusa");
                    try { w.Close(); } catch { }
                };
                c.NavigationStarting += (_, e) =>
                {
                    var dove = e.Uri ?? "";
                    if (dove.StartsWith("about:", StringComparison.OrdinalIgnoreCase)) return;      // la pagina vuota di partenza
                    if (documento == null) { documento = dove; numero = e.NavigationId; return; }
                    if (!Anteprime.SiPuoAndare(documento, dove)) e.Cancel = true;
                };
                c.ContentLoading += (_, e) => { if (documento != null && e.NavigationId == numero && !e.IsErrorPage) caricato = true; };
                c.NavigationCompleted += (_, e) =>
                {
                    if (documento == null || e.NavigationId != numero) return;
                    if (e.IsSuccess || caricato) Riuscita(); else Fallita("il file non si apre: " + e.WebErrorStatus);
                };
                c.Navigate(indirizzo);
            }
            catch (Exception e) { Fallita(Registro.Errore(e)); }
        }

        w.Show();
        tempo.Start();
        _ = Avvia();
        Percorsi.Scrivi($"anteprima: {cosa} nel visualizzatore di Edge (testo che si evidenzia), motore {versione}");
        return w;
    }

    // ------------------------------------------------------------------ i documenti Word senza Word

    static string CartellaPagine => Path.Combine(Percorsi.Dati, "anteprima_web_pagine");

    static void Butta(string? pagina)
    {
        try { if (pagina != null && File.Exists(pagina)) File.Delete(pagina); } catch { }
    }

    /// <summary>Trasforma un .docx in una pagina da mostrare (testo, titoli, elenchi, tabelle, figure): tutto sul computer.
    /// La pagina e' un file provvisorio nella cartella di Ghiotto, buttato quando l'anteprima si chiude.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    static string PaginaDaWord(string file)
    {
        Directory.CreateDirectory(CartellaPagine);
        // (pagine rimaste da un'uscita brusca: via)
        try { foreach (var vecchia in Directory.GetFiles(CartellaPagine, "*.html")) if (File.GetLastWriteTimeUtc(vecchia) < DateTime.UtcNow.AddHours(-6)) File.Delete(vecchia); } catch { }

        string corpo;
        using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            corpo = new Mammoth.DocumentConverter().ConvertToHtml(fs).Value ?? "";
        var pagina = Path.Combine(CartellaPagine, Guid.NewGuid().ToString("N") + ".html");
        File.WriteAllText(pagina, Anteprime.PaginaDelDocumento(corpo), new UTF8Encoding(false));
        return pagina;
    }
}
