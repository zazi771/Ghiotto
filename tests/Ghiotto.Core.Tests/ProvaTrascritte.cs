namespace Ghiotto.Core.Tests;

public class ProvaTrascritte
{
    [Fact]
    public void Trascritte()
    {
        var f = Environment.GetEnvironmentVariable("GHIOTTO_TRASCRITTE");
        if (f == null || !File.Exists(f)) return;
        var ora = new DateTime(2026, 12, 14, 9, 0, 0);
        var righe = new List<string>();
        int tot = 0, err = 0;
        foreach (var l in File.ReadAllLines(f))
        {
            var p = l.Split('\t'); if (p.Length < 3) continue;
            var a = Interprete.Capisci(p[0], ora, null, 0).Tipo;
            var b = p[2] == "1" ? (Tipo?)null : Interprete.Capisci(p[1], ora, null, 0).Tipo;
            tot++;
            if (a != b) { err++; righe.Add($"{p[0]} [{a}] => {p[1]} [{(b?.ToString() ?? "SCARTATA")}]"); }
        }
        righe.Insert(0, $"errori {err}/{tot}");
        File.WriteAllLines(f + ".esito.txt", righe);
    }
}
