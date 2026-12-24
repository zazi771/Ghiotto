using System.IO;

namespace Ghiotto.App;

/// <summary>
/// Tutto sta in UNA cartella (es. D:\Ghiotto), mai su C: — il papa' ha poco spazio su C.
///   D:\Ghiotto\app\       programma (Ghiotto.exe + assets)
///   D:\Ghiotto\voce\      motore voce (python + modelli)
///   D:\Ghiotto\dati\      appuntamenti, note, impostazioni, indice posta, log
/// </summary>
static class Percorsi
{
    public static readonly string App = AppContext.BaseDirectory.TrimEnd('\\', '/');
    public static readonly string Base = Path.GetFileName(App).Equals("app", StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(App)! : App;
    public static readonly string Dati = Crea(Path.Combine(Base, "dati"));
    public static readonly string Voce = Path.Combine(Base, "voce");
    public static readonly string Assets = Path.Combine(App, "assets");
    public static readonly string Gatto = Path.Combine(Assets, "gatto");
    public static readonly string Suoni = Path.Combine(Assets, "suoni");
    public static readonly string Allegati = Crea(Path.Combine(Dati, "allegati"));
    public static readonly string Temp = Crea(Path.Combine(Dati, "temp"));
    public static string Archivio => Path.Combine(Dati, "ghiotto.db");
    public static string Impostazioni => Path.Combine(Dati, "impostazioni.json");
    public static string IndicePosta => Path.Combine(Dati, "posta.db");
    public static string Log => Path.Combine(Dati, "ghiotto.log");
    static string Crea(string d) { Directory.CreateDirectory(d); return d; }

    /// <summary>Le parole scritte da poco nella barra non si scrivono nel registro (<see cref="Ghiotto.Core.Conversazione.PerIlRegistro"/>):
    /// lo mette il direttore appena c'e' la conversazione.</summary>
    public static Func<string, string>? Riserbo;

    static readonly object lk = new();
    /// <summary>L'UNICO punto in cui si scrive nel registro (ghiotto.log). Quello che si scrive nella barra non ci deve arrivare
    /// in nessuna forma: ogni riga passa di qui, e qui perde le parole scritte (vedi <see cref="Ghiotto.Core.Registro"/>).</summary>
    public static void Scrivi(string msg)
    {
        try
        {
            // il filo sta lavorando a una frase scritta: resta solo chi scrive la riga; e comunque via le parole scritte da poco
            msg = Ghiotto.Core.Registro.Riga(msg);
            if (Riserbo is { } riserbo) msg = riserbo(msg);
            lock (lk)
            {
                var fi = new FileInfo(Log);
                if (fi.Exists && fi.Length > 2_000_000) File.Move(Log, Log + ".vecchio", true);
                File.AppendAllText(Log, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {msg}{Environment.NewLine}");
            }
        }
        catch { }
    }
}
