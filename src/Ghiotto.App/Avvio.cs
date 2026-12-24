using Microsoft.Win32;

namespace Ghiotto.App;

/// <summary>Ghiotto parte da solo quando si accende il computer (solo per questo utente, niente permessi di amministratore).</summary>
static class Avvio
{
    const string Chiave = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string Argomento = "--accensione";
    /// <summary>Attiva o toglie la partenza automatica all'accensione.</summary>
    public static void Imposta(bool attivo)
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (exe == null) return;
            using var k = Registry.CurrentUser.OpenSubKey(Chiave, true) ?? Registry.CurrentUser.CreateSubKey(Chiave);
            if (!attivo) { if (k.GetValue("Ghiotto") != null) k.DeleteValue("Ghiotto", false); return; }
            var val = $"\"{exe}\" {Argomento}";   // cosi' si distingue dall'apertura con l'icona
            if ((k.GetValue("Ghiotto") as string) != val) k.SetValue("Ghiotto", val);
        }
        catch (Exception e) { Percorsi.Scrivi("avvio automatico: " + e.Message); }
    }
}
