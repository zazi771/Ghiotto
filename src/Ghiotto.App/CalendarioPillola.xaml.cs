using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Ghiotto.Core;

namespace Ghiotto.App;

/// <summary>Il calendario di vetro (mese + impegni del giorno) che compare accanto al gatto solo quando legge o scrive un appuntamento.</summary>
public partial class CalendarioPillola : Window
{
    readonly DispatcherTimer chiudi = new();
    bool aperto;

    public CalendarioPillola()
    {
        InitializeComponent();
        Vetro.AngoliTondi(Forma, 36);
        SourceInitialized += (_, _) => Win32.NonAttivabile(this, true);
        chiudi.Tick += (_, _) => { chiudi.Stop(); Nascondi(); };
        MouseLeftButtonUp += (_, _) => Nascondi();
    }

    internal void Mostra(DateOnly giorno, IReadOnlyList<Appuntamento> app, ISet<DateOnly> conImpegni, long? evidenzia, bool nuovo, Rect gatto, TimeSpan durata)
    {
        var it = Testo.It;
        Mese_(giorno, conImpegni);
        Mese.Text = it.DateTimeFormat.GetAbbreviatedMonthName(giorno.Month).TrimEnd('.').ToUpperInvariant();
        Numero.Text = giorno.Day.ToString();
        var g = it.DateTimeFormat.GetDayName(giorno.DayOfWeek);
        var oggi = DateOnly.FromDateTime(DateTime.Now);
        Giorno.Text = giorno == oggi ? "Oggi" : giorno == oggi.AddDays(1) ? "Domani" : char.ToUpper(g[0]) + g[1..];
        if (giorno.Year != oggi.Year) Giorno.Text += " " + giorno.Year;

        Elenco.Children.Clear();
        if (app.Count == 0) Elenco.Children.Add(Voce("Nessun impegno", null, false));
        var mostra = app.OrderBy(a => a.Inizio).ToList();
        if (mostra.Count > 6)   // tiene quello evidenziato
        {
            var ev = mostra.FindIndex(a => a.Id == evidenzia);
            var da = Math.Clamp(ev - 1, 0, mostra.Count - 6);
            mostra = mostra.Skip(da).Take(6).ToList();
        }
        foreach (var a in mostra)
            Elenco.Children.Add(Voce(Frasi.Maiuscola(a.Titolo), a.Inizio.ToString("HH:mm"), a.Id == evidenzia, nuovo && a.Id == evidenzia, a.Inizio < DateTime.Now));

        // posizione: ACCANTO al gatto (mai dietro), dal lato dove c'e' piu' spazio, all'altezza della testa
        Contenitore.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var w = Contenitore.DesiredSize.Width; var h = Contenitore.DesiredSize.Height;
        var wa = SystemParameters.WorkArea;
        var spazioSx = gatto.Left - wa.Left; var spazioDx = wa.Right - gatto.Right;
        Left = spazioSx >= w - 10 || spazioSx >= spazioDx ? gatto.Left - w + 10 : gatto.Right - 10;
        Top = gatto.Top + gatto.Height * 0.15;
        Left = Math.Clamp(Left, wa.Left, Math.Max(wa.Left, wa.Right - w));
        Top = Math.Clamp(Top, wa.Top, Math.Max(wa.Top, wa.Bottom - h));

        // vetro: fotografa quello che c'e' dietro PRIMA di comparire
        if (!aperto)
        {
            var dpi = VisualTreeHelper.GetDpi(Application.Current.MainWindow ?? this);
            var img = Vetro.Cattura(new Rect(Left + 18, Top + 18, Math.Max(1, w - 36), Math.Max(1, h - 36)), dpi.DpiScaleX, dpi.DpiScaleY);
            Sfondo.Background = img == null ? null : new ImageBrush(img) { Stretch = Stretch.UniformToFill };
        }

        Show(); Davanti();
        if (!aperto)
        {
            aperto = true;
            var e = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 };
            Contenitore.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)));
            Scala.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.55, 1, TimeSpan.FromMilliseconds(420)) { EasingFunction = e });
            Scala.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.55, 1, TimeSpan.FromMilliseconds(420)) { EasingFunction = e });
            Sposta.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(40, 0, TimeSpan.FromMilliseconds(420)) { EasingFunction = e });
        }
        fine = DateTime.Now + durata; chiudi.Stop(); chiudi.Interval = durata; chiudi.Start();
    }

    internal void Nascondi()
    {
        if (!aperto) return;
        aperto = false; chiudi.Stop();
        var e = new CubicEase { EasingMode = EasingMode.EaseIn };
        var a = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(240)) { EasingFunction = e };
        a.Completed += (_, _) => { if (!aperto) Hide(); };
        Contenitore.BeginAnimation(OpacityProperty, a);
        Scala.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, 0.7, TimeSpan.FromMilliseconds(240)) { EasingFunction = e });
        Scala.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, 0.7, TimeSpan.FromMilliseconds(240)) { EasingFunction = e });
        Sposta.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, 30, TimeSpan.FromMilliseconds(240)) { EasingFunction = e });
    }

    /// <summary>Sempre sopra il gatto (lo richiama il gatto ogni volta che viene in primo piano).</summary>
    internal void Davanti() { if (aperto && IsVisible) Win32.PrimoPiano(this, true); }

    internal bool Aperto => aperto;

    // ---------------------------------------------------------------- mese
    static readonly string[] Iniziali = { "L", "M", "M", "G", "V", "S", "D" };

    void Mese_(DateOnly giorno, ISet<DateOnly> conImpegni)
    {
        var it = Testo.It;
        var nm = it.DateTimeFormat.GetMonthName(giorno.Month);
        TitoloMese.Text = char.ToUpper(nm[0]) + nm[1..] + " " + giorno.Year;
        if (Settimana.Children.Count == 0)
            for (int i = 0; i < 7; i++)
                Settimana.Children.Add(new TextBlock { Text = Iniziali[i], FontSize = 13, FontWeight = FontWeights.SemiBold, Width = 38,
                    TextAlignment = TextAlignment.Center, Foreground = new SolidColorBrush(i >= 5 ? Color.FromRgb(0xA0, 0xA0, 0xA6) : Color.FromRgb(0x6E, 0x6E, 0x73)) });
        Giorni.Children.Clear();
        var primo = new DateOnly(giorno.Year, giorno.Month, 1);
        int vuoti = ((int)primo.DayOfWeek + 6) % 7;           // lunedi' = 0
        for (int i = 0; i < vuoti; i++) Giorni.Children.Add(new Border { Width = 38, Height = 38 });
        var oggi = DateOnly.FromDateTime(DateTime.Now);
        var rosso = Color.FromRgb(0xFF, 0x3B, 0x30);
        for (int d = 1; d <= DateTime.DaysInMonth(giorno.Year, giorno.Month); d++)
        {
            var g = new DateOnly(giorno.Year, giorno.Month, d);
            bool scelto = g == giorno, eOggi = g == oggi, festivo = g.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
            var num = new TextBlock { Text = d.ToString(), FontSize = 16, HorizontalAlignment = HorizontalAlignment.Center,
                FontWeight = scelto || eOggi ? FontWeights.Bold : FontWeights.Normal,
                Foreground = new SolidColorBrush(scelto ? Colors.White : eOggi ? rosso : festivo ? Color.FromRgb(0x8E, 0x8E, 0x93) : Color.FromRgb(0x1C, 0x1C, 0x1E)) };
            var punto = new Border { Width = 5, Height = 5, CornerRadius = new CornerRadius(2.5), HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 1, 0, 0), Background = conImpegni.Contains(g) ? new SolidColorBrush(scelto ? Colors.White : rosso) : Brushes.Transparent };
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(num); sp.Children.Add(punto);
            Giorni.Children.Add(new Border { Width = 34, Height = 34, Margin = new Thickness(2), CornerRadius = new CornerRadius(17), Child = sp,
                Background = scelto ? new SolidColorBrush(rosso) : Brushes.Transparent,
                BorderBrush = eOggi && !scelto ? new SolidColorBrush(rosso) : null, BorderThickness = new Thickness(eOggi && !scelto ? 1.5 : 0) });
        }
    }

    /// <summary>Allunga il tempo prima di chiudersi (mentre il gatto parla).</summary>
    internal void Rimani(TimeSpan t)
    {
        if (!aperto || DateTime.Now + t <= fine) return;     // allunga soltanto, non accorcia mai
        fine = DateTime.Now + t; chiudi.Stop(); chiudi.Interval = t; chiudi.Start();
    }
    DateTime fine;

    static UIElement Voce(string titolo, string? ora, bool evid, bool appenaScritto = false, bool passato = false)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 0) };
        var pallino = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Margin = new Thickness(0, 0, 10, 0),
                                   Background = new SolidColorBrush(evid ? Color.FromRgb(0xFF, 0x3B, 0x30) : Color.FromRgb(0x8E, 0x8E, 0x93)),
                                   VerticalAlignment = VerticalAlignment.Center };
        sp.Children.Add(pallino);
        if (ora != null) sp.Children.Add(new TextBlock { Text = ora, FontSize = 17, FontWeight = FontWeights.SemiBold, Width = 56,
                                                         Foreground = new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x3C)) });
        var t = new TextBlock { Text = titolo, FontSize = 17, MaxWidth = 190, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis,
                                FontWeight = evid ? FontWeights.SemiBold : FontWeights.Normal, Foreground = new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1E)) };
        sp.Children.Add(t);
        if (passato)
        {   // gia' passato: barrato e piu' chiaro
            t.TextDecorations = TextDecorations.Strikethrough; t.Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x8E, 0x93));
            if (sp.Children.Count >= 3 && sp.Children[1] is TextBlock o) { o.TextDecorations = TextDecorations.Strikethrough; o.Foreground = t.Foreground; }
        }
        if (appenaScritto)
        {
            // il nuovo appuntamento "si scrive": compare da sinistra con una spunta
            t.Opacity = 0;
            var tr = new TranslateTransform(-14, 0); t.RenderTransform = tr;
            t.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(500)) { BeginTime = TimeSpan.FromMilliseconds(350) });
            tr.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-14, 0, TimeSpan.FromMilliseconds(500)) { BeginTime = TimeSpan.FromMilliseconds(350), EasingFunction = new CubicEase() });
            var ok = new TextBlock { Text = "  ✓", FontSize = 17, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(0x34, 0xC7, 0x59)), Opacity = 0 };
            ok.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(300)) { BeginTime = TimeSpan.FromMilliseconds(900) });
            sp.Children.Add(ok);
        }
        return sp;
    }
}
