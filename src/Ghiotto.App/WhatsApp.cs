using System.Diagnostics;

namespace Ghiotto.App;

/// <summary>
/// Manda un messaggio sulla chat "Tu" del papa' (il suo stesso numero) con WhatsApp Desktop ufficiale.
/// Gratis, nessuna API esterna: apre il link whatsapp://send e preme Invio.
/// </summary>
static class WhatsApp
{
    public static async Task<bool> Invia(string numero, string testo, bool premiInvio)
    {
        var num = new string(numero.Where(char.IsDigit).ToArray());
        if (num.Length < 8) return false;
        if (num.Length == 10 && num.StartsWith('3')) num = "39" + num;      // cellulare italiano senza prefisso
        var url = $"whatsapp://send?phone={num}&text={Uri.EscapeDataString(testo)}";
        var prima = Win32.GetForegroundWindow();
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception e)
        {
            Percorsi.Scrivi("whatsapp: " + e.Message);
            try { Process.Start(new ProcessStartInfo($"https://wa.me/{num}?text={Uri.EscapeDataString(testo)}") { UseShellExecute = true }); return true; }
            catch { return false; }
        }
        if (!premiInvio) return true;
        // aspetta che WhatsApp sia davanti con la chat aperta, poi Invio
        for (int i = 0; i < 40; i++)
        {
            await Task.Delay(250);
            var h = Win32.GetForegroundWindow();
            var wa = Process.GetProcesses().Where(x => x.ProcessName.Contains("WhatsApp", StringComparison.OrdinalIgnoreCase))
                            .Select(x => { try { return x.MainWindowHandle; } catch { return IntPtr.Zero; } })
                            .FirstOrDefault(x => x != IntPtr.Zero);
            if (wa != IntPtr.Zero && h == wa)
            {
                await Task.Delay(1800);              // la chat carica il testo
                if (Win32.GetForegroundWindow() == wa) Win32.PremiInvio();
                await Task.Delay(600);
                if (prima != IntPtr.Zero) Win32.SetForegroundWindow(prima);
                return true;
            }
        }
        return true; // aperto ma non confermato: il papa' puo' premere Invio da solo
    }
}
