using System.Text;
using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

public class PdfSempliceTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void IlPdf_HaLaTabellaGiusta_ELeImmaginiDentro(int quante)
    {
        var pagine = Enumerable.Range(0, quante).Select(i => new PaginaPdf(Enumerable.Repeat((byte)(200 + i), 500 + i * 37).ToArray(), 800, 600 + i * 900)).ToList();
        using var m = new MemoryStream();
        PdfSemplice.Scrivi(m, pagine);
        var b = m.ToArray();
        var t = Encoding.Latin1.GetString(b);
        Assert.StartsWith("%PDF-1.4", t);
        Assert.EndsWith("%%EOF\n", t);
        int sx = t.LastIndexOf("startxref\n", StringComparison.Ordinal);
        int tabella = int.Parse(t[(sx + 10)..t.IndexOf('\n', sx + 10)]);
        Assert.Equal("xref", t.Substring(tabella, 4));
        var righe = t[tabella..].Split('\n');
        int n = int.Parse(righe[1].Split(' ')[1]);
        Assert.Equal(2 + quante * 3 + 1, n);
        for (int i = 1; i < n; i++)
        {
            int pos = int.Parse(righe[2 + i][..10]);
            Assert.StartsWith($"{i} 0 obj\n", t[pos..]);
        }
        Assert.Contains($"/Count {quante} ", t);
        foreach (var p in pagine) Assert.Contains($"/Length {p.Jpeg.Length} >>\nstream\n" + Encoding.Latin1.GetString(p.Jpeg) + "\nendstream", t);
    }

    [Fact]
    public void SenzaPagine_NonScriveNiente() => Assert.Throws<ArgumentException>(() => PdfSemplice.Scrivi(new MemoryStream(), new List<PaginaPdf>()));
}
