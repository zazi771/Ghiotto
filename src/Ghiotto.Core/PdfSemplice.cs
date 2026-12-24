using System.Globalization;
using System.Text;

namespace Ghiotto.Core;

/// <summary>Una pagina del PDF: un'immagine JPEG (a colori, 3 componenti) con le sue misure in punti schermo.</summary>
public sealed record PaginaPdf(byte[] Jpeg, int Larghezza, int Altezza);

/// <summary>Scrive un PDF semplice: fogli A4, un'immagine per foglio, in alto e centrata, mai ingrandita oltre la misura naturale.</summary>
public static class PdfSemplice
{
    const double FoglioL = 595, FoglioA = 842, Margine = 36;

    public static void Scrivi(Stream s, IReadOnlyList<PaginaPdf> pagine)
    {
        if (pagine.Count == 0) throw new ArgumentException("nessuna pagina");
        long inizio = s.Position;
        var posizioni = new List<long>();
        void Testo(string t) { var b = Encoding.ASCII.GetBytes(t); s.Write(b, 0, b.Length); }
        void Oggetto(string corpo) { posizioni.Add(s.Position - inizio); Testo($"{posizioni.Count} 0 obj\n{corpo}\nendobj\n"); }
        string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        Testo("%PDF-1.4\n");
        Oggetto("<< /Type /Catalog /Pages 2 0 R >>");
        Oggetto("<< /Type /Pages /Count " + pagine.Count + " /Kids [" + string.Join(" ", Enumerable.Range(0, pagine.Count).Select(i => (3 + i * 3) + " 0 R")) + "] >>");
        for (int i = 0; i < pagine.Count; i++)
        {
            var p = pagine[i];
            int nPagina = 3 + i * 3, nDisegno = nPagina + 1, nImmagine = nPagina + 2;
            double scala = Math.Min(0.75, Math.Min((FoglioL - 2 * Margine) / p.Larghezza, (FoglioA - 2 * Margine) / p.Altezza));
            double l = p.Larghezza * scala, a = p.Altezza * scala, x = (FoglioL - l) / 2, y = FoglioA - Margine - a;
            Oggetto($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {N(FoglioL)} {N(FoglioA)}] /Resources << /XObject << /Im0 {nImmagine} 0 R >> >> /Contents {nDisegno} 0 R >>");
            var disegno = $"q {N(l)} 0 0 {N(a)} {N(x)} {N(y)} cm /Im0 Do Q";
            Oggetto($"<< /Length {disegno.Length} >>\nstream\n{disegno}\nendstream");
            posizioni.Add(s.Position - inizio);
            Testo($"{posizioni.Count} 0 obj\n<< /Type /XObject /Subtype /Image /Width {p.Larghezza} /Height {p.Altezza} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {p.Jpeg.Length} >>\nstream\n");
            s.Write(p.Jpeg, 0, p.Jpeg.Length);
            Testo("\nendstream\nendobj\n");
        }
        long tabella = s.Position - inizio;
        Testo($"xref\n0 {posizioni.Count + 1}\n0000000000 65535 f \n");
        foreach (var pos in posizioni) Testo(pos.ToString("0000000000", CultureInfo.InvariantCulture) + " 00000 n \n");
        Testo($"trailer\n<< /Size {posizioni.Count + 1} /Root 1 0 R >>\nstartxref\n{tabella}\n%%EOF\n");
    }
}
