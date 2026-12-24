using System.Drawing;
using System.Drawing.Imaging;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Ghiotto.App;

/// <summary>
/// Effetto "liquid glass": fotografa lo schermo dietro al riquadro prima di mostrarlo,
/// lo sfoca e lo usa come sfondo (funziona su qualsiasi Windows, niente trucchi non documentati).
/// </summary>
static class Vetro
{
    public static BitmapSource? Cattura(Rect dip, double dpiX, double dpiY)
    {
        try
        {
            int x = (int)(dip.X * dpiX), y = (int)(dip.Y * dpiY), w = Math.Max(1, (int)(dip.Width * dpiX)), h = Math.Max(1, (int)(dip.Height * dpiY));
            // scattiamo a 1/4 della risoluzione: tanto va sfocato
            using var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(x, y, 0, 0, new System.Drawing.Size(w, h));
            using var small = new Bitmap(bmp, Math.Max(1, w / 4), Math.Max(1, h / 4));
            var hb = small.GetHbitmap();
            try
            {
                var src = Imaging.CreateBitmapSourceFromHBitmap(hb, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                src.Freeze(); return src;
            }
            finally { DeleteObject(hb); }
        }
        catch { return null; }
    }
    /// <summary>Taglia il contenuto con gli angoli ARROTONDATI (ClipToBounds taglia a rettangolo: angoli a punta e doppio bordo).</summary>
    public static void AngoliTondi(System.Windows.Controls.Border b, double r)
    {
        void Taglia() => b.Clip = new RectangleGeometry(new Rect(0, 0, b.ActualWidth, b.ActualHeight), r, r);
        b.SizeChanged += (_, _) => Taglia();
        b.Loaded += (_, _) => Taglia();
    }

    [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
}
