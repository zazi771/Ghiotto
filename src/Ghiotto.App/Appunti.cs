using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Ghiotto.Core;

namespace Ghiotto.App;

/// <summary>Una cosa copiata: un testo, un'immagine o dei file.</summary>
sealed record Appunto(string? Testo, BitmapSource? Immagine, string[]? File, DateTime Quando)
{
    public string Tipo => Immagine != null ? "Immagine" : File != null ? (File.Length == 1 ? "File" : $"{File.Length} file") : "Testo";
}

/// <summary>Ricorda le ultime cose copiate (Ctrl+C), SOLO in memoria: niente su disco, si svuota chiudendo Ghiotto.
/// Le password non si ricordano: ne' quelle che i programmi segnano come riservate, ne' i testi che sembrano una password.</summary>
sealed class Appunti : IDisposable
{
    [DllImport("user32.dll", SetLastError = true)] static extern bool AddClipboardFormatListener(IntPtr h);
    [DllImport("user32.dll", SetLastError = true)] static extern bool RemoveClipboardFormatListener(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    const int WM_CLIPBOARDUPDATE = 0x031D;
    const int Massimo = 40, MassimoImmagini = 8;

    readonly HwndSource finestra;
    readonly DispatcherTimer davanti = new() { Interval = TimeSpan.FromMilliseconds(400) };
    readonly uint ioPid = (uint)Environment.ProcessId;
    int daIgnorare;
    public List<Appunto> Voci { get; } = new();
    public event Action? Cambiato;
    /// <summary>L'ultima finestra di un altro programma che era davanti: li' si incolla.</summary>
    public IntPtr UltimaFinestra { get; private set; }

    public Appunti()
    {
        finestra = new HwndSource(new HwndSourceParameters("ghiotto-appunti") { Width = 0, Height = 0, WindowStyle = 0 });
        finestra.AddHook(Hook);
        if (!AddClipboardFormatListener(finestra.Handle)) Percorsi.Scrivi("appunti: non riesco ad ascoltare le cose copiate");
        davanti.Tick += (_, _) =>
        {
            var h = Win32.GetForegroundWindow();
            if (h != IntPtr.Zero && GetWindowThreadProcessId(h, out var pid) != 0 && pid != ioPid) UltimaFinestra = h;
        };
        davanti.Start();
    }

    IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool fatto)
    {
        if (msg == WM_CLIPBOARDUPDATE) Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, () => Leggi(0));
        return IntPtr.Zero;
    }

    void Leggi(int tentativo)
    {
        if (daIgnorare > 0) { daIgnorare--; return; }       // l'ho appena messo io
        try
        {
            var d = Clipboard.GetDataObject();
            if (d == null) return;
            // i programmi (gestori di password, browser) segnano cosi' le cose riservate: non si toccano
            if (d.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing") || d.GetDataPresent("Clipboard Viewer Ignore")) return;
            if (d.GetDataPresent("CanIncludeInClipboardHistory") && d.GetData("CanIncludeInClipboardHistory") is MemoryStream m && m.Length >= 4)
            {
                var b = new byte[4]; m.Position = 0; _ = m.Read(b, 0, 4);
                if (BitConverter.ToInt32(b, 0) == 0) return;
            }
            Appunto? nuovo = null;
            if (Clipboard.ContainsFileDropList())
            {
                var f = Clipboard.GetFileDropList().Cast<string>().Where(x => !string.IsNullOrWhiteSpace(x)).ToArray();
                if (f.Length > 0) nuovo = new(null, null, f, DateTime.Now);
            }
            else if (Clipboard.ContainsText())
            {
                var t = Clipboard.GetText();
                if (string.IsNullOrWhiteSpace(t) || AppuntiRegole.SembraPassword(t)) return;
                nuovo = new(t, null, null, DateTime.Now);
            }
            else if (Clipboard.ContainsImage())
            {
                var img = Clipboard.GetImage();
                if (img != null) { if (img.CanFreeze) img.Freeze(); nuovo = new(null, img, null, DateTime.Now); }
            }
            if (nuovo == null) return;
            // la stessa cosa copiata di nuovo: torna in cima, non si ripete
            Voci.RemoveAll(v => (nuovo.Testo != null && v.Testo == nuovo.Testo) || (nuovo.File != null && v.File != null && v.File.SequenceEqual(nuovo.File)));
            Voci.Insert(0, nuovo);
            foreach (var vecchia in Voci.Where(v => v.Immagine != null).Skip(MassimoImmagini).ToList()) Voci.Remove(vecchia);
            if (Voci.Count > Massimo) Voci.RemoveRange(Massimo, Voci.Count - Massimo);
            Cambiato?.Invoke();
        }
        catch (Exception e)
        {   // un altro programma sta usando gli appunti in questo istante: si riprova tra poco
            if (tentativo < 3) _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, async () => { await Task.Delay(80); Leggi(tentativo + 1); });
            else Percorsi.Scrivi("appunti: " + e.Message);
        }
    }

    /// <summary>Rimette una cosa negli appunti di Windows (pronta da incollare) e la porta in cima.</summary>
    public bool Metti(Appunto a)
    {
        for (int i = 0; i < 4; i++)
            try
            {
                daIgnorare++;
                if (a.Testo != null) Clipboard.SetDataObject(new DataObject(DataFormats.UnicodeText, a.Testo), true);
                else if (a.Immagine != null) Clipboard.SetImage(a.Immagine);
                else if (a.File != null) { var c = new System.Collections.Specialized.StringCollection(); c.AddRange(a.File); Clipboard.SetFileDropList(c); }
                Voci.Remove(a); Voci.Insert(0, a with { Quando = DateTime.Now });
                Cambiato?.Invoke();
                return true;
            }
            catch { daIgnorare = Math.Max(0, daIgnorare - 1); Thread.Sleep(60); }
        Percorsi.Scrivi("appunti: non riesco a rimettere negli appunti");
        return false;
    }

    /// <summary>Piu' cose scelte insieme: i testi diventano un testo solo (uno per riga), i file un elenco solo.
    /// Cose di tipo diverso (o piu' immagini) non stanno insieme negli appunti di Windows: va solo la prima.</summary>
    public bool MettiInsieme(IReadOnlyList<Appunto> cose)
    {
        if (cose.Count == 0) return false;
        if (cose.Count == 1) return Metti(cose[0]);
        Appunto? unita = cose.All(c => c.Testo != null) ? new(string.Join(Environment.NewLine, cose.Select(c => c.Testo)), null, null, DateTime.Now)
            : cose.All(c => c.File != null) ? new(null, null, cose.SelectMany(c => c.File!).Distinct().ToArray(), DateTime.Now) : null;
        return Metti(unita ?? cose[0]);
    }

    public void Togli(Appunto a) { Voci.Remove(a); Cambiato?.Invoke(); }
    public void Svuota() { Voci.Clear(); Cambiato?.Invoke(); }

    public void Dispose()
    {
        davanti.Stop();
        try { RemoveClipboardFormatListener(finestra.Handle); finestra.Dispose(); } catch { }
        Voci.Clear();
    }
}

/// <summary>La striscia in basso con le anteprime delle cose copiate: clic sceglie, doppio clic copia, tasto destro salva.</summary>
sealed class AppuntiFinestra : Window
{
    readonly Appunti appunti;
    readonly StackPanel schede = new() { Orientation = Orientation.Horizontal };
    readonly ScrollViewer scorri;
    readonly TextBlock vuoto;
    readonly List<Appunto> scelti = new();            // le schede scelte (clic, Ctrl+clic)
    readonly Dictionary<Appunto, Border> bordi = new();
    bool salvando;
    static readonly Brush Inchiostro = new SolidColorBrush(Color.FromRgb(30, 30, 34)), Grigio = new SolidColorBrush(Color.FromRgb(0x6A, 0x70, 0x80)),
        Azzurro = new SolidColorBrush(Color.FromRgb(0x3A, 0x86, 0xF7));

    public AppuntiFinestra(Appunti a)
    {
        appunti = a;
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false; Topmost = true;
        ResizeMode = ResizeMode.NoResize; Title = "Appunti di Ghiotto"; FontFamily = new FontFamily("Segoe UI");

        var svuota = Tasto("Svuota tutto", () => appunti.Svuota());
        var chiudi = Tasto("Chiudi", Hide);
        var testa = new DockPanel { Margin = new Thickness(4, 0, 4, 10), LastChildFill = false };
        DockPanel.SetDock(chiudi, Dock.Right); DockPanel.SetDock(svuota, Dock.Right);
        testa.Children.Add(chiudi); testa.Children.Add(svuota);

        scorri = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = schede, Focusable = false };
        // la rotella del mouse scorre le schede di lato
        scorri.PreviewMouseWheel += (_, e) => { scorri.ScrollToHorizontalOffset(scorri.HorizontalOffset - e.Delta); e.Handled = true; };
        vuoto = new TextBlock
        {
            Text = "Copia qualcosa e comparirà qui.", FontSize = 16, Foreground = Grigio,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        var corpo = new Grid(); corpo.Children.Add(scorri); corpo.Children.Add(vuoto);
        var tutto = new DockPanel(); DockPanel.SetDock(testa, Dock.Top); tutto.Children.Add(testa); tutto.Children.Add(corpo);
        Content = new Border
        {
            CornerRadius = new CornerRadius(22), Padding = new Thickness(16, 12, 16, 12), Margin = new Thickness(14), Child = tutto,
            BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(0x90, 255, 255, 255)),
            Background = new LinearGradientBrush(Color.FromArgb(0xF7, 255, 255, 255), Color.FromArgb(0xF2, 0xEE, 0xF1, 0xF7), 90),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 22, ShadowDepth = 3, Opacity = 0.32, Color = Color.FromRgb(0x20, 0x30, 0x40) },
        };
        appunti.Cambiato += () => { if (IsVisible) Aggiorna(); };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Hide(); };
        // un clic fuori la chiude (si ricorda quando: se il clic era sul tasto "Appunti", quel clic non deve riaprirla)
        Deactivated += (_, _) =>
        {
            if (salvando) return;
            if (IsVisible) interruttore.ChiusaDaFuori(Environment.TickCount64);
            Hide();
        };
    }
    readonly InterruttoreStriscia interruttore = new();

    /// <summary>Il mouse e' andato giu' sul tasto "Appunti" (il rilascio arriva ad <see cref="Alterna"/>).</summary>
    public void Premuto() => interruttore.Premuto(Environment.TickCount64);

    Border Tasto(string testo, Action fai)
    {
        var b = new Border
        {
            CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(8, 0, 0, 0), Cursor = Cursors.Hand,
            Background = new SolidColorBrush(Color.FromRgb(0xE6, 0xEA, 0xF1)), Child = new TextBlock { Text = testo, FontSize = 13, Foreground = Inchiostro },
        };
        b.MouseLeftButtonUp += (_, e) => { e.Handled = true; fai(); };
        return b;
    }

    /// <summary>Apre la striscia in basso sullo schermo dove c'e' il mouse (o la richiude se e' gia' aperta).</summary>
    public void Alterna()
    {
        var mossa = interruttore.Rilasciato(IsVisible, Environment.TickCount64);
        if (mossa == InterruttoreStriscia.Mossa.Chiudi) Hide();
        if (mossa != InterruttoreStriscia.Mossa.Apri) return;
        scelti.Clear();
        var wa = SystemParameters.WorkArea;
        Width = Math.Min(wa.Width - 40, 1500); Height = 250;
        Left = wa.Left + (wa.Width - Width) / 2; Top = wa.Bottom - Height - 6;
        Aggiorna();
        Show(); Activate();
        scorri.ScrollToHorizontalOffset(0);
    }

    void Aggiorna()
    {
        schede.Children.Clear(); bordi.Clear(); scelti.RemoveAll(x => !appunti.Voci.Contains(x));
        var ora = DateTime.Now;
        foreach (var a in appunti.Voci) schede.Children.Add(Scheda(a, ora));
        vuoto.Visibility = appunti.Voci.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    FrameworkElement Scheda(Appunto a, DateTime ora)
    {
        var tipo = new TextBlock { Text = a.Tipo, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White };
        var quando = new TextBlock { Text = AppuntiRegole.QuantoFa(a.Quando, ora), FontSize = 11.5, Foreground = new SolidColorBrush(Color.FromArgb(0xE0, 255, 255, 255)), Margin = new Thickness(8, 1, 0, 0) };
        var togli = new TextBlock { Text = "✕", FontSize = 12, Foreground = Brushes.White, Cursor = Cursors.Hand, Padding = new Thickness(6, 0, 2, 0), ToolTip = "Togli questa", HorizontalAlignment = HorizontalAlignment.Right };
        togli.MouseLeftButtonUp += (_, e) => { e.Handled = true; appunti.Togli(a); };
        var riga = new DockPanel { LastChildFill = false }; DockPanel.SetDock(togli, Dock.Right);
        riga.Children.Add(togli); riga.Children.Add(tipo); riga.Children.Add(quando);
        var colore = a.Immagine != null ? Color.FromRgb(0xE0, 0x6A, 0x9A) : a.File != null ? Color.FromRgb(0xE8, 0x9B, 0x3C) : Color.FromRgb(0x3A, 0x86, 0xF7);
        var testa = new Border { Background = new SolidColorBrush(colore), CornerRadius = new CornerRadius(13, 13, 0, 0), Padding = new Thickness(10, 6, 8, 6), Child = riga };

        FrameworkElement dentro;
        if (a.Immagine != null)
            dentro = new Image { Source = a.Immagine, Stretch = Stretch.Uniform, Margin = new Thickness(6), StretchDirection = StretchDirection.DownOnly };
        else if (a.File != null)
            dentro = new TextBlock
            {
                Text = string.Join("\n", a.File.Take(5).Select(f => "📄 " + Path.GetFileName(f.TrimEnd('\\', '/')))) + (a.File.Length > 5 ? $"\n… e altri {a.File.Length - 5}" : ""),
                FontSize = 13.5, Foreground = Inchiostro, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(10, 8, 10, 8),
            };
        else
            dentro = new TextBlock
            {
                Text = AppuntiRegole.Anteprima(a.Testo ?? ""), FontSize = 13.5, Foreground = Inchiostro, TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(10, 8, 10, 8),
            };
        var corpo = new DockPanel(); DockPanel.SetDock(testa, Dock.Top); corpo.Children.Add(testa); corpo.Children.Add(dentro);
        var scheda = new Border
        {
            Width = 200, Height = 150, Margin = new Thickness(5, 2, 5, 8), CornerRadius = new CornerRadius(14), Background = Brushes.White, Cursor = Cursors.Hand,
            BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, Child = corpo, ClipToBounds = true,
            ToolTip = a.Testo is { Length: > 0 } t ? (t.Length > 600 ? t[..600] + "…" : t) : a.File != null ? string.Join("\n", a.File.Take(12)) : "Doppio clic per copiare",
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 8, ShadowDepth = 1, Opacity = 0.18, Color = Colors.Black },
        };
        bordi[a] = scheda;
        Colora(a, false);
        scheda.MouseEnter += (_, _) => Colora(a, true);
        scheda.MouseLeave += (_, _) => Colora(a, false);
        scheda.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            if (e.ClickCount >= 2)
            {   // doppio clic: copia (questa, o tutte quelle scelte se e' una di loro)
                Copia(scelti.Count > 1 && scelti.Contains(a) ? Ordinati() : new[] { a });
                return;
            }
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            if (ctrl) { if (!scelti.Remove(a)) scelti.Add(a); }
            else { scelti.Clear(); scelti.Add(a); }
            foreach (var x in bordi.Keys) Colora(x, x == a);
        };
        scheda.MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (!scelti.Contains(a)) { scelti.Clear(); scelti.Add(a); foreach (var x in bordi.Keys) Colora(x, x == a); }
            var cose = Ordinati();
            bool salvabili = cose.Any(c => c.File == null);
            var menu = new ContextMenu { FontSize = 14 };
            MenuItem Voce(string testo, Action fai, bool attiva = true)
            {
                var m = new MenuItem { Header = testo, IsEnabled = attiva, Padding = new Thickness(6, 5, 6, 5) };
                m.Click += (_, _) => fai();
                return m;
            }
            menu.Items.Add(Voce("Copia", () => Copia(cose)));
            menu.Items.Add(new Separator());
            menu.Items.Add(Voce("Salva come immagine…", () => Salva(cose, false), salvabili));
            menu.Items.Add(Voce("Salva come PDF…", () => Salva(cose, true), salvabili));
            menu.PlacementTarget = scheda; menu.IsOpen = true;
        };
        return scheda;
    }

    /// <summary>Le schede scelte, nell'ordine in cui si vedono.</summary>
    Appunto[] Ordinati() => appunti.Voci.Where(scelti.Contains).ToArray();

    void Colora(Appunto a, bool sotto)
    {
        if (!bordi.TryGetValue(a, out var b)) return;
        bool scelto = scelti.Contains(a);
        b.BorderBrush = scelto || sotto ? Azzurro : Brushes.Transparent;
        b.BorderThickness = new Thickness(scelto ? 3 : 2);
    }

    void Copia(IReadOnlyList<Appunto> cose)
    {
        scelti.Clear();
        Hide();
        if (appunti.MettiInsieme(cose)) Copiato.Mostra();
    }

    // ------------------------------------------------------------ salva come immagine / PDF
    void Salva(IReadOnlyList<Appunto> cose, bool pdf)
    {
        var buone = cose.Where(c => c.File == null).ToList();
        if (buone.Count == 0) return;
        salvando = true;
        try
        {
            Hide();
            var d = new Microsoft.Win32.SaveFileDialog
            {
                Title = pdf ? "Salva come PDF" : "Salva come immagine",
                Filter = pdf ? "Documento PDF|*.pdf" : "Immagine PNG|*.png",
                DefaultExt = pdf ? ".pdf" : ".png", AddExtension = true, OverwritePrompt = true,
                FileName = "Copiato " + DateTime.Now.ToString("yyyy-MM-dd HH.mm"),
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            };
            if (d.ShowDialog() != true) return;
            if (pdf)
            {
                var pagine = new List<PaginaPdf>();
                foreach (var c in buone)
                    foreach (var img in c.Immagine != null ? new[] { SuBianco(c.Immagine) } : PagineDiTesto(c.Testo ?? ""))
                        pagine.Add(new PaginaPdf(Jpeg(img), img.PixelWidth, img.PixelHeight));
                using var f = File.Create(d.FileName);
                PdfSemplice.Scrivi(f, pagine);
            }
            else
            {
                for (int i = 0; i < buone.Count; i++)
                {
                    var c = buone[i];
                    var img = c.Immagine ?? TestoIntero(c.Testo ?? "");
                    // piu' cose scelte: "nome.png", "nome (2).png", "nome (3).png"
                    var nome = i == 0 ? d.FileName : Path.Combine(Path.GetDirectoryName(d.FileName) ?? "", Path.GetFileNameWithoutExtension(d.FileName) + $" ({i + 1})" + Path.GetExtension(d.FileName));
                    var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(img));
                    using var f = File.Create(nome); png.Save(f);
                }
            }
            Copiato.Mostra("Salvato");
        }
        catch (Exception e)
        {
            Percorsi.Scrivi("appunti, salva: " + e);
            MessageBox.Show("Non sono riuscito a salvare il file.\n" + e.Message, "Ghiotto", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { salvando = false; }
    }

    const double LarghezzaTesto = 700, Riga = 23, BordoTesto = 40;
    const int RighePerPagina = 44, Nitidezza = 2;

    static FormattedText Scritto(string testo) => new(testo.Length > 60000 ? testo[..60000] + "…" : testo, System.Globalization.CultureInfo.CurrentUICulture,
        FlowDirection.LeftToRight, new Typeface("Segoe UI"), 15.5, Inchiostro, 1.0)
    { MaxTextWidth = LarghezzaTesto, LineHeight = Riga, Trimming = TextTrimming.None };

    /// <summary>Disegna un pezzo del testo (da "daY", alto "alto") su fondo bianco, con "bordo" tutt'intorno.</summary>
    static BitmapSource DisegnaTesto(FormattedText ft, double daY, double alto, double bordo)
    {
        double l = LarghezzaTesto + 2 * bordo, a = alto + 2 * bordo;
        var v = new DrawingVisual();
        using (var g = v.RenderOpen())
        {
            g.DrawRectangle(Brushes.White, null, new Rect(0, 0, l, a));
            g.PushClip(new RectangleGeometry(new Rect(bordo, bordo, LarghezzaTesto, alto)));
            g.DrawText(ft, new Point(bordo, bordo - daY));
            g.Pop();
        }
        var r = new RenderTargetBitmap((int)(l * Nitidezza), (int)Math.Ceiling(a * Nitidezza), 96 * Nitidezza, 96 * Nitidezza, PixelFormats.Pbgra32);
        r.Render(v); r.Freeze();
        return r;
    }

    /// <summary>Tutto il testo in un'immagine sola (alta al massimo 300 righe).</summary>
    static BitmapSource TestoIntero(string testo)
    {
        var ft = Scritto(testo);
        return DisegnaTesto(ft, 0, Math.Min(Math.Max(Riga, Math.Ceiling(ft.Height / Riga) * Riga), 300 * Riga), BordoTesto);
    }

    /// <summary>Il testo diviso in fogli, tagliando sempre tra una riga e l'altra.</summary>
    static IEnumerable<BitmapSource> PagineDiTesto(string testo)
    {
        var ft = Scritto(testo);
        int righe = Math.Max(1, (int)Math.Ceiling(ft.Height / Riga));
        for (int da = 0; da < righe && da < RighePerPagina * 60; da += RighePerPagina)
            yield return DisegnaTesto(ft, da * Riga, Math.Min(RighePerPagina, righe - da) * Riga, 0);
    }

    /// <summary>Le parti trasparenti diventano bianche (nel PDF e nel JPEG il trasparente verrebbe nero).</summary>
    static BitmapSource SuBianco(BitmapSource img)
    {
        var v = new DrawingVisual();
        using (var g = v.RenderOpen())
        {
            g.DrawRectangle(Brushes.White, null, new Rect(0, 0, img.PixelWidth, img.PixelHeight));
            g.DrawImage(img, new Rect(0, 0, img.PixelWidth, img.PixelHeight));
        }
        var r = new RenderTargetBitmap(img.PixelWidth, img.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        r.Render(v); r.Freeze();
        return r;
    }

    static byte[] Jpeg(BitmapSource img)
    {
        var rgb = new FormatConvertedBitmap(img, PixelFormats.Bgr24, null, 0);
        var j = new JpegBitmapEncoder { QualityLevel = 92 }; j.Frames.Add(BitmapFrame.Create(rgb));
        using var m = new MemoryStream(); j.Save(m);
        return m.ToArray();
    }
}

/// <summary>Il segno "Copiato": un cerchio chiaro in trasparenza al centro dello schermo, che svanisce da solo. Non prende mai la tastiera.</summary>
static class Copiato
{
    static Window? finestra;

    public static void Mostra(string scritta = "Copiato")
    {
        try
        {
            finestra?.Close();
            var spunta = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 5,12.6 L 9.6,17.2 L 19,7.4"), Stroke = new SolidColorBrush(Color.FromRgb(0x2F, 0x7F, 0xE6)), StrokeThickness = 2.2,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
                Width = 24, Height = 24, Stretch = Stretch.None,
            };
            var dentro = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            dentro.Children.Add(new Viewbox { Width = 58, Height = 58, Child = spunta });
            dentro.Children.Add(new TextBlock { Text = scritta, FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(0x1F, 0x2D, 0x3D)), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) });
            var cerchio = new Border
            {
                Width = 150, Height = 150, CornerRadius = new CornerRadius(75), Child = dentro, Margin = new Thickness(12),
                Background = new SolidColorBrush(Color.FromArgb(0xB4, 255, 255, 255)), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(0xD0, 255, 255, 255)),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 1, Opacity = 0.22, Color = Colors.Black },
            };
            var w = new Window
            {
                WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ShowInTaskbar = false, Topmost = true,
                ShowActivated = false, Focusable = false, IsHitTestVisible = false, ResizeMode = ResizeMode.NoResize, SizeToContent = SizeToContent.WidthAndHeight,
                WindowStartupLocation = WindowStartupLocation.CenterScreen, Content = cerchio, FontFamily = new FontFamily("Segoe UI"), Title = "Ghiotto",
            };
            finestra = w;
            w.Show();
            var via = new System.Windows.Media.Animation.DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(350)) { BeginTime = TimeSpan.FromMilliseconds(900) };
            via.Completed += (_, _) => { try { w.Close(); } catch { } if (ReferenceEquals(finestra, w)) finestra = null; };
            w.BeginAnimation(UIElement.OpacityProperty, via);
        }
        catch (Exception e) { Percorsi.Scrivi("segno copiato: " + e.Message); }
    }
}
