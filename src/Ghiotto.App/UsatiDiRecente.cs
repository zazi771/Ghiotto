using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using Ghiotto.Core;
using Microsoft.Win32;

namespace Ghiotto.App;

/// <summary>
/// Le cose usate di recente sul computer (programmi e file), per il suggerimento mentre si scrive.
/// Le prende da tre posti, tutti sul computer: i programmi che Windows ricorda di aver avviato (registro "UserAssist"),
/// i file recenti di Windows (cartella "Recent") e le cose aperte con Ghiotto (dati\aperti.json: solo nome, percorso e data).
/// </summary>
public sealed class UsatiDiRecente
{
    readonly object blocco = new();
    List<CosaRecente> cose = new();
    readonly List<CosaRecente> miei = new();
    DateTime letto = DateTime.MinValue;
    bool leggendo;
    static string FileMiei => Path.Combine(Percorsi.Dati, "aperti.json");

    public UsatiDiRecente()
    {
        try
        {
            if (File.Exists(FileMiei) && JsonSerializer.Deserialize<List<CosaRecente>>(File.ReadAllText(FileMiei)) is { } l) miei.AddRange(l);
        }
        catch (Exception e) { Percorsi.Scrivi("recenti: " + e.Message); }
        Aggiorna();
    }

    /// <summary>La cosa da proporre per quello che e' stato scritto fin qui (null = niente). Veloce: lavora su un elenco gia' letto.</summary>
    public CosaRecente? Suggerisci(string scritto)
    {
        if ((DateTime.Now - letto).TotalSeconds > 60) Aggiorna();
        List<CosaRecente> l; lock (blocco) l = cose;
        return Recenti.Suggerisci(l, scritto);
    }

    /// <summary>Le ultime cose usate (al massimo 5) che cominciano con quello che e' stato scritto fin qui.</summary>
    public List<CosaRecente> SuggerisciTante(string scritto)
    {
        if ((DateTime.Now - letto).TotalSeconds > 60) Aggiorna();
        List<CosaRecente> l; lock (blocco) l = cose;
        return Recenti.SuggerisciTante(l, scritto);
    }

    /// <summary>Una cosa aperta con Ghiotto: da ora e' tra le recenti.</summary>
    public void Aperta(string nome, string apri)
    {
        if (string.IsNullOrWhiteSpace(nome) || string.IsNullOrWhiteSpace(apri)) return;
        lock (blocco)
        {
            miei.RemoveAll(c => c.Apri.Equals(apri, StringComparison.OrdinalIgnoreCase));
            miei.Insert(0, new CosaRecente(nome, apri, DateTime.Now));
            if (miei.Count > 200) miei.RemoveRange(200, miei.Count - 200);
            try { File.WriteAllText(FileMiei, JsonSerializer.Serialize(miei)); } catch (Exception e) { Percorsi.Scrivi("recenti: " + e.Message); }
            cose = Recenti.Pulisci(cose.Append(miei[0]), DateTime.Now);
        }
    }

    void Aggiorna()
    {
        lock (blocco) { if (leggendo) return; leggendo = true; letto = DateTime.Now; }
        Task.Run(() =>
        {
            try
            {
                var tutte = new List<CosaRecente>();
                try { Programmi(tutte); } catch (Exception e) { Percorsi.Scrivi("recenti programmi: " + e.Message); }
                try { FileRecenti(tutte); } catch (Exception e) { Percorsi.Scrivi("recenti file: " + e.Message); }
                lock (blocco) { tutte.AddRange(miei); cose = Recenti.Pulisci(tutte, DateTime.Now); }
            }
            finally { lock (blocco) leggendo = false; }
        });
    }

    // ---- programmi avviati (Windows li ricorda nel registro, con il nome scritto in ROT13)
    static void Programmi(List<CosaRecente> esce)
    {
        using var ua = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist");
        if (ua == null) return;
        foreach (var gruppo in ua.GetSubKeyNames())
        {
            using var conta = ua.OpenSubKey(gruppo + @"\Count");
            if (conta == null) continue;
            foreach (var nomeCifrato in conta.GetValueNames())
            {
                if (Recenti.QuandoUsato(conta.GetValue(nomeCifrato) as byte[]) is not DateTime quando) continue;
                var percorso = Vero(Recenti.Rot13(nomeCifrato));
                if (percorso == null) continue;
                var est = Path.GetExtension(percorso).ToLowerInvariant();
                if (est != ".exe" && est != ".lnk") continue;
                var file = Path.GetFileNameWithoutExtension(percorso);
                if (Scarta(file) || !File.Exists(percorso)) continue;
                string nome = file;
                if (est == ".exe")
                    try { var d = FileVersionInfo.GetVersionInfo(percorso).FileDescription?.Trim(); if (!string.IsNullOrEmpty(d)) nome = d; } catch { }
                if (Scarta(nome)) continue;
                esce.Add(new CosaRecente(nome, percorso, quando, file));
            }
        }
    }

    static bool Scarta(string nome)
    {
        var n = nome.ToLowerInvariant();
        return n.Length == 0 || n.Contains("unins") || n.Contains("disinstalla") || n.Contains("setup") || n.Contains("install") || n.Contains("ghiotto") || n.Contains("update");
    }

    /// <summary>"{GUID}\VideoLAN\VLC\vlc.exe" → il percorso vero (il GUID e' una cartella nota di Windows, es. Programmi).</summary>
    static string? Vero(string nome)
    {
        if (nome.Length > 3 && nome[1] == ':' && nome[2] == '\\') return nome;
        if (nome.StartsWith('{') && nome.IndexOf('}') is int f && f > 0 && f + 1 < nome.Length && nome[f + 1] == '\\' && Guid.TryParse(nome[..(f + 1)], out var g))
        {
            if (SHGetKnownFolderPath(g, 0, IntPtr.Zero, out var p) != 0 || p == IntPtr.Zero) return null;
            try { return Path.Combine(Marshal.PtrToStringUni(p) ?? "", nome[(f + 2)..]); } finally { Marshal.FreeCoTaskMem(p); }
        }
        return null;
    }

    [DllImport("shell32.dll")]
    static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid rfid, uint dwFlags, IntPtr hToken, out IntPtr ppszPath);

    // ---- file recenti di Windows: un collegamento per ogni file aperto ("lettera.pdf.lnk")
    static void FileRecenti(List<CosaRecente> esce)
    {
        var dir = Environment.GetFolderPath(Environment.SpecialFolder.Recent);
        if (!Directory.Exists(dir)) return;
        foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*.lnk").OrderByDescending(f => f.LastWriteTime).Take(150))
        {
            var nome = Path.GetFileNameWithoutExtension(f.Name);
            if (nome.Length == 0 || nome.StartsWith("ms-", StringComparison.OrdinalIgnoreCase)) continue;
            esce.Add(new CosaRecente(nome, f.FullName, f.LastWriteTime));
        }
    }
}
