using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Ghiotto.Core;

namespace Ghiotto.App;

/// <summary>L'anteprima dei file di testo (appunti, elenchi, sorgenti di programmi...) la fa Ghiotto da se', nella stessa
/// finestra delle altre anteprime dei documenti: il testo compare subito, si scorre, si evidenzia e si copia.
/// Prima li mostrava il visualizzatore dei testi di Windows, in un suo processo: passare a un altro file con le frecce
/// bloccava Ghiotto per 8-14 secondi ("si blocca al secondo risultato"), anche con file di poche righe; il perche' non si
/// e' trovato (fuori da Ghiotto quel visualizzatore risponde in millesimi di secondo).
/// Del file si legge solo l'inizio (in sola lettura, fuori dal filo della finestra); nel registro mai il nome ne' una parola.</summary>
static class AnteprimaTesto
{
    /// <summary>Questo file lo mostra lui? Si', se Windows per quel tipo userebbe il suo visualizzatore dei testi.</summary>
    public static bool FaPerLui(string file)
    {
        try { return Anteprima.EDeiTestiDiWindows(Path.GetExtension(file)); } catch { return false; }
    }

    /// <summary>Apre la finestra col testo. null = non e' un testo che si legge (chi chiama mette la figura grande). Se lo si
    /// scopre DOPO che la finestra e' comparsa (un disco lento), la finestra si chiude e viene chiamata <paramref name="nonRiuscita"/>.</summary>
    public static Window? Apri(string file, string nome, Action<Window>? nonRiuscita = null)
    {
        string cosa = Anteprime.Etichetta("file", file);
        Window? finestra = null;
        try
        {
            // di solito e' questione di un attimo: lo si aspetta poco, cosi' la finestra compare gia' piena; se tarda (un disco
            // lento, una chiavetta) la finestra compare lo stesso e il testo arriva appena c'e'
            var lettura = Task.Run(() => Leggi(file, cosa));
            bool subito = false;
            try { subito = lettura.Wait(150); } catch { }
            if (subito && lettura.Result == null) return null;

            var (w, posto, aiuto) = Anteprima.Cornice(nome);
            finestra = w;
            aiuto.Text = Anteprima.AiutoSolito + " · il testo si può evidenziare e copiare";
            var scuro = new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1E));
            var grigio = new SolidColorBrush(Color.FromRgb(0x6E, 0x6E, 0x73));
            var testo = new TextBox
            {
                IsReadOnly = true, IsReadOnlyCaretVisible = false, IsUndoEnabled = false, IsTabStop = false, FocusVisualStyle = null,
                BorderThickness = new Thickness(0), Background = Brushes.White, Foreground = scuro, Padding = new Thickness(18, 12, 6, 12),
                FontFamily = new FontFamily("Consolas, Courier New"), FontSize = 15,
                TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, AcceptsTab = true,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                IsInactiveSelectionHighlightEnabled = true, Cursor = Cursors.IBeam,
            };
            var copia = new MenuItem { Header = "Copia" };
            copia.Click += (_, _) => { try { if (testo.SelectionLength == 0) testo.SelectAll(); testo.Copy(); } catch (Exception e) { Percorsi.Scrivi("anteprima: testo: copia: " + e.GetType().Name); } };
            var tutto = new MenuItem { Header = "Seleziona tutto" };
            tutto.Click += (_, _) => { try { testo.Focus(); testo.SelectAll(); } catch { } };
            testo.ContextMenu = new ContextMenu { Items = { copia, tutto } };
            posto.Child = testo;

            bool chiusa = false;
            w.Closed += (_, _) => chiusa = true;
            void Metti(string scritto)
            {
                if (scritto.Length == 0) { testo.Text = "(Questo file è vuoto.)"; testo.Foreground = grigio; }
                else { testo.Text = scritto; testo.Foreground = scuro; }
                Percorsi.Scrivi($"anteprima: {cosa} come testo, mostrato da Ghiotto ({scritto.Length} caratteri)");
            }
            if (subito) Metti(lettura.Result!);
            else
            {
                testo.Text = "Leggo il file…"; testo.Foreground = grigio;
                lettura.ContinueWith(t => w.Dispatcher.BeginInvoke(() =>
                {
                    if (chiusa) return;
                    if (t.Status == TaskStatus.RanToCompletion && t.Result is string scritto) { Metti(scritto); return; }
                    // non era un testo, o non si legge: via questa finestra, e chi ha chiamato mette la figura grande
                    try { w.Close(); } catch { }
                    try { nonRiuscita?.Invoke(w); } catch (Exception e) { Percorsi.Scrivi("anteprima: ripiego sulla figura: " + Registro.Errore(e)); }
                }));
            }
            w.Show();
            return w;
        }
        catch (Exception e)
        {
            Percorsi.Scrivi($"anteprima: {cosa}: come testo: " + Registro.Errore(e));
            try { finestra?.Close(); } catch { }
            return null;
        }
    }

    /// <summary>L'inizio del file come testo da mostrare; null = non c'e', non si legge, o non e' un testo.</summary>
    static string? Leggi(string file, string cosa)
    {
        try
        {
            using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            long lungo = fs.Length;
            var dati = new byte[(int)Math.Min(lungo, Anteprime.ByteDiTesto)];
            int letti = 0;
            while (letti < dati.Length)
            {
                int n = fs.Read(dati, letti, dati.Length - letti);
                if (n <= 0) break;
                letti += n;
            }
            if (letti < dati.Length) Array.Resize(ref dati, letti);
            var testo = Anteprime.TestoDelFile(dati, lungo > letti);
            if (testo == null) Percorsi.Scrivi($"anteprima: {cosa}: dentro non c'e' un testo che si legge");
            return testo;
        }
        catch (Exception e)
        {
            Percorsi.Scrivi($"anteprima: {cosa}: il file non si legge ({e.GetType().Name})");
            return null;
        }
    }
}
