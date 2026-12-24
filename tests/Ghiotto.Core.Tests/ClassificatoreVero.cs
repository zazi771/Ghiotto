using System.Collections.Concurrent;
using System.Diagnostics;

namespace Ghiotto.Core.Tests;

/// <summary>
/// Il classificatore delle frasi VERO, lo stesso modello che gira nell'app (un processo Python tenuto aperto).
/// Senza di lui il simulatore non vede gli errori del modello ("leggimi" scambiato per un saluto).
/// Spento con GHIOTTO_CLS=0; se il modello o Python non ci sono, il simulatore resta senza classificatore.
/// </summary>
public static class ClassificatoreVero
{
    static readonly object blocco = new();
    static Process? p; static bool provato;
    static readonly ConcurrentDictionary<string, (string, float)?> gia = new();
    // Lo script e il modello: dalle variabili GHIOTTO_CLS_SCRIPT e GHIOTTO_CLS_MODELLO; se mancano si cercano
    // strumenti_test/cls.py e modelli/intenti risalendo dalla cartella delle prove. Se non ci sono, le prove che usano il
    // classificatore vero vanno avanti senza.
    static readonly string Script = Environment.GetEnvironmentVariable("GHIOTTO_CLS_SCRIPT") ?? Risalendo(Path.Combine("strumenti_test", "cls.py"));
    static readonly string Modello = Environment.GetEnvironmentVariable("GHIOTTO_CLS_MODELLO") ?? Risalendo(Path.Combine("modelli", "intenti"));

    static string Risalendo(string relativo)
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
        {
            var p = Path.Combine(d.FullName, relativo);
            if (File.Exists(p) || Directory.Exists(p)) return p;
        }
        return relativo;
    }

    public static bool Disponibile
    {
        get
        {
            if (Environment.GetEnvironmentVariable("GHIOTTO_CLS") == "0") return false;
            lock (blocco)
            {
                if (provato) return p != null;
                provato = true;
                try
                {
                    if (!File.Exists(Script) || !File.Exists(Path.Combine(Modello, "intenti_int8.onnx"))) return false;
                    var psi = new ProcessStartInfo("python3", $"\"{Script}\" \"{Modello}\"")
                    { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
                    var q = Process.Start(psi)!;
                    q.ErrorDataReceived += (_, _) => { }; q.BeginErrorReadLine();
                    q.StandardInput.WriteLine("prova"); q.StandardInput.Flush();
                    if (q.StandardOutput.ReadLine() == null) { try { q.Kill(); } catch { } return false; }
                    p = q;
                    AppDomain.CurrentDomain.ProcessExit += (_, _) => { try { q.Kill(); } catch { } };
                }
                catch { p = null; }
                return p != null;
            }
        }
    }

    public static (string tipo, float sicurezza)? Classifica(string frase)
    {
        if (!Disponibile) return null;
        var f = frase.Replace('\n', ' ').Replace('\r', ' ');
        return gia.GetOrAdd(f, _ =>
        {
            lock (blocco)
            {
                try
                {
                    p!.StandardInput.WriteLine(f); p.StandardInput.Flush();
                    var r = p.StandardOutput.ReadLine()?.Split('\t');
                    if (r is { Length: 2 }) return (r[0], float.Parse(r[1], System.Globalization.CultureInfo.InvariantCulture));
                }
                catch { }
                return null;
            }
        });
    }
}
