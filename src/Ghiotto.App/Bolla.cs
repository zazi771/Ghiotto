using System.Diagnostics;
using System.Windows;
using System.Windows.Media;

namespace Ghiotto.App;

/// <summary>
/// La bolla dal naso mentre dorme: pellicola sottile quasi trasparente, bordo luminoso, riflessi della finestra
/// e iridescenza leggera che gira lentamente. Si gonfia e sgonfia col respiro, scoppia al risveglio.
/// </summary>
sealed class Bolla : FrameworkElement
{
    double r, scala = 1; int scoppio = -1; Point naso;
    readonly Stopwatch tempo = Stopwatch.StartNew();

    public Bolla() { IsHitTestVisible = false; }

    ImageSource? sprite; Point ancora; double pxScala;

    /// <param name="spriteBolla">fotogramma gia' pronto della bolla (se c'e' si usa quello, piu' realistico)</param>
    /// <param name="ancoraSprite">pixel della narice dentro il fotogramma</param>
    /// <param name="scalaSprite">pixel del gatto per pixel del fotogramma</param>
    public void Imposta(Point nasoPx, double raggio, int scoppioFrame, double scalaVista,
                        ImageSource? spriteBolla = null, Point ancoraSprite = default, double scalaSprite = 1)
    {
        if (raggio <= 2 && scoppioFrame < 0 && r <= 2 && scoppio < 0) return;
        naso = nasoPx; r = raggio; scoppio = scoppioFrame; scala = scalaVista;
        sprite = spriteBolla; ancora = ancoraSprite; pxScala = scalaSprite;
        InvalidateVisual();
    }

    static Color Hsl(double h, double s, double l, double a)
    {
        h = ((h % 360) + 360) % 360 / 360; 
        double q = l < 0.5 ? l * (1 + s) : l + s - l * s, p = 2 * l - q;
        double T(double t) { t = (t + 1) % 1; return t < 1 / 6.0 ? p + (q - p) * 6 * t : t < 0.5 ? q : t < 2 / 3.0 ? p + (q - p) * (2 / 3.0 - t) * 6 : p; }
        return Color.FromArgb((byte)(a * 255), (byte)(T(h + 1 / 3.0) * 255), (byte)(T(h) * 255), (byte)(T(h - 1 / 3.0) * 255));
    }
    static Color C(byte r, byte g, byte b, double a) => Color.FromArgb((byte)(a * 255), r, g, b);

    static RadialGradientBrush Radiale(Point c, double raggio, params (double off, Color col)[] stop)
    {
        var g = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, Center = c, GradientOrigin = c, RadiusX = raggio, RadiusY = raggio };
        foreach (var (o, col) in stop) g.GradientStops.Add(new GradientStop(col, o));
        return g;
    }

    static LinearGradientBrush Iride(Point c, double R, double ang, double[] hues, double s, double l, double a)
    {
        var g = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute,
            StartPoint = new Point(c.X + Math.Cos(ang) * R, c.Y + Math.Sin(ang) * R), EndPoint = new Point(c.X - Math.Cos(ang) * R, c.Y - Math.Sin(ang) * R) };
        for (int i = 0; i < hues.Length; i++) g.GradientStops.Add(new GradientStop(Hsl(hues[i], s, l, a), i / (double)(hues.Length - 1)));
        return g;
    }

    static readonly double[] Hue1 = { 300, 40, 180, 120, 280, 30, 190 }, Hue2 = { 190, 320, 50, 160 };

    protected override void OnRender(DrawingContext dc)
    {
        if (r <= 2 && scoppio < 0) return;
        var k = scala; var R = r * k; var t = tempo.Elapsed.TotalSeconds;
        var n = new Point(naso.X * k, naso.Y * k);
        var w = 0.035 * Math.Sin(t * 2.1);
        double rx = R * (1 + w), ry = R * (1 - w * 0.8);
        var c = new Point(n.X + 0.30 * R + 1.5 * k, n.Y + 0.92 * R);

        if (scoppio >= 0) { Scoppio(dc, c, k); return; }
        if (sprite != null)
        {
            var s = pxScala * k;
            dc.DrawImage(sprite, new Rect(n.X - ancora.X * s, n.Y - ancora.Y * s, sprite.Width * s, sprite.Height * s));
            return;
        }

        // collo attaccato al naso
        var collo = new StreamGeometry();
        using (var g = collo.Open())
        {
            g.BeginFigure(new Point(n.X - 0.16 * R, n.Y + 0.02 * R), true, true);
            g.QuadraticBezierTo(new Point(n.X + 0.05 * R, n.Y + 0.22 * R), new Point(c.X - 0.55 * rx, c.Y - 0.62 * ry), true, true);
            g.LineTo(new Point(c.X + 0.05 * rx, c.Y - 0.98 * ry), true, true);
            g.QuadraticBezierTo(new Point(n.X + 0.35 * R, n.Y + 0.05 * R), new Point(n.X + 0.12 * R, n.Y - 0.04 * R), true, true);
        }
        dc.DrawGeometry(new SolidColorBrush(C(235, 242, 250, 0.30)), null, collo);

        // corpo: quasi trasparente al centro, bordo luminoso
        dc.DrawEllipse(Radiale(c, R, (0, C(240, 246, 255, 0.03)), (0.72, C(240, 246, 255, 0.07)), (0.9, C(225, 236, 250, 0.22)),
                                (0.97, C(245, 250, 255, 0.55)), (1, C(255, 255, 255, 0))), null, c, rx, ry);

        // iridescenza (dentro la bolla)
        dc.PushClip(new EllipseGeometry(c, rx, ry));
        dc.DrawEllipse(null, new Pen(Iride(c, R, t * 0.6, Hue1, 0.85, 0.65, 0.30), 0.10 * R), c, rx - 0.05 * R, ry - 0.05 * R);
        dc.DrawEllipse(null, new Pen(Iride(c, R, -t * 0.45, Hue2, 0.80, 0.68, 0.16), 0.07 * R), c, rx - 0.2 * R, ry - 0.2 * R);
        var fondo = new Point(c.X + 0.1 * R, c.Y + 0.75 * R);   // il pelo scuro riflesso sul fondo
        dc.DrawRectangle(Radiale(fondo, 0.6 * R, (0, C(60, 45, 35, 0.22)), (1, C(60, 45, 35, 0))), null, new Rect(c.X - R, c.Y - R, 2 * R, 2 * R));
        dc.Pop();

        // contorno sottile
        dc.DrawEllipse(null, new Pen(new SolidColorBrush(C(205, 220, 240, 0.75)), Math.Max(0.8, 0.025 * R)), c, rx, ry);

        // riflesso principale: "finestra" inclinata in alto a sinistra
        var f = new Point(c.X - 0.42 * R, c.Y - 0.42 * R);
        dc.PushTransform(new RotateTransform(-45, f.X, f.Y));
        var lf = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(f.X, f.Y - 0.12 * R), EndPoint = new Point(f.X, f.Y + 0.12 * R) };
        lf.GradientStops.Add(new GradientStop(C(255, 255, 255, 0.95), 0)); lf.GradientStops.Add(new GradientStop(C(255, 255, 255, 0.35), 1));
        dc.DrawEllipse(lf, null, f, 0.3 * R, 0.1 * R);
        dc.Pop();
        var alone = new Point(c.X - 0.38 * R, c.Y - 0.38 * R);
        dc.PushClip(new EllipseGeometry(c, rx, ry));
        dc.DrawEllipse(Radiale(alone, 0.5 * R, (0, C(255, 255, 255, 0.35)), (1, C(255, 255, 255, 0))), null, alone, 0.5 * R, 0.5 * R);
        dc.Pop();
        dc.DrawEllipse(new SolidColorBrush(C(255, 255, 255, 0.9)), null, new Point(c.X - 0.12 * R, c.Y - 0.6 * R), 0.045 * R, 0.045 * R);

        // riflesso secondario: falce sottile lungo il bordo in basso a destra
        double a1 = 0.12 * Math.PI, a2 = 0.36 * Math.PI, ex = rx * 0.84, ey = ry * 0.84;
        var arco = new StreamGeometry();
        using (var g = arco.Open())
        {
            g.BeginFigure(new Point(c.X + ex * Math.Cos(a1), c.Y + ey * Math.Sin(a1)), false, false);
            g.ArcTo(new Point(c.X + ex * Math.Cos(a2), c.Y + ey * Math.Sin(a2)), new Size(ex, ey), 0, false, SweepDirection.Clockwise, true, false);
        }
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(C(255, 255, 255, 0.55)), Math.Max(0.8, 0.045 * R)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, arco);
    }

    /// <summary>Scoppio: la pellicola si strappa in un anello che si allarga e svanisce, con goccioline.</summary>
    void Scoppio(DrawingContext dc, Point c, double k)
    {
        if (scoppio >= 7) return;
        var t = scoppio / 6.0; var rr = 22 * (1 + 1.2 * t) * k; var a = 1 - t;
        var anello = new Pen(new SolidColorBrush(C(235, 242, 255, 0.7 * a)), Math.Max(0.8, 1.2 * k)) { DashStyle = new DashStyle(new[] { 3.0, 2.0 + 4 * t }, 0) };
        dc.DrawEllipse(null, anello, c, rr, rr);
        var gocc = new SolidColorBrush(C(240, 246, 255, 0.85 * a));
        for (int i = 0; i < 10; i++)
        {
            var ang = i * Math.PI / 5 + 0.3 + 0.2 * Math.Sin(i * 7.1); var d = rr * (1.15 + 0.25 * ((i * 37) % 5) / 5.0);
            var raggio = (1.2 + (i % 3) * 0.6) * k * (1 - 0.5 * t);
            dc.DrawEllipse(gocc, null, new Point(c.X + d * Math.Cos(ang), c.Y + d * Math.Sin(ang) + 6 * t * t * k), raggio, raggio);
        }
    }
}
