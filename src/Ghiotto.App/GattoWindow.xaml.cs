using System.Windows.Media.Imaging;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Ghiotto.Core;

namespace Ghiotto.App;

public partial class GattoWindow : Window
{
    readonly Fotogrammi f; readonly Impostazioni imp;
    readonly DispatcherTimer pulisciRighe = new() { Interval = TimeSpan.FromSeconds(45) };
    bool attivo, sopra, staScrivendo;
    Point? inizioManiglia; double scalaIniziale;

    internal event Action? Cliccato;            // click semplice sul gatto (non trascinamento)
    internal event Action? ApriImpostazioni;    // tasto destro
    internal event Action<string>? Scritto;     // frase scritta nella casella
    internal event Action? Battuto;             // un tasto battuto nella casella (sta scrivendo)
    /// <summary>Il papa' sta scrivendo a mano nella casella e c'e' del testo non ancora mandato.</summary>
    internal bool StaScrivendoTesto => staScrivendo && Scrivi.Text.Length > 0 && !dettatoInBarra;
    internal event Action? Spostato;

    internal GattoWindow(Fotogrammi fotogrammi, Impostazioni impostazioni)
    {
        InitializeComponent();
        f = fotogrammi; imp = impostazioni;
        ApplicaScala();
        SourceInitialized += (_, _) => Win32.NonAttivabile(this, true);
        Loaded += (_, _) => { Posiziona(); };
        Palco.SizeChanged += TieniAncorato;

        Gatto.MouseLeftButtonDown += Gatto_Giu;
        Gatto.MouseRightButtonUp += (_, e) => { e.Handled = true; ApriImpostazioni?.Invoke(); };
        MouseWheel += (_, e) => { if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) { CambiaScala(imp.Scala * (e.Delta > 0 ? 1.08 : 1 / 1.08)); imp.Salva(); } };
        MouseEnter += (_, _) => { sopra = true; Dissolvi(Maniglia, 1); AggiornaPrimoPiano(); };
        MouseLeave += (_, _) => { sopra = false; if (inizioManiglia == null) Dissolvi(Maniglia, 0); AggiornaPrimoPiano(); };

        Maniglia.MouseLeftButtonDown += (_, e) => { inizioManiglia = PointToScreen(e.GetPosition(this)); scalaIniziale = imp.Scala; Maniglia.CaptureMouse(); e.Handled = true; };
        Maniglia.MouseMove += (_, e) =>
        {
            if (inizioManiglia is not Point p0) return;
            var p = PointToScreen(e.GetPosition(this)); var dpi = VisualTreeHelper.GetDpi(this).DpiScaleY;
            var d = ((p.X - p0.X) + (p.Y - p0.Y)) / 2 / dpi;
            CambiaScala(scalaIniziale * (1 + d / (f.Info.altezza * 0.5)));
        };
        Maniglia.MouseLeftButtonUp += (_, _) => { inizioManiglia = null; Maniglia.ReleaseMouseCapture(); imp.Salva(); if (!sopra) Dissolvi(Maniglia, 0); };

        // casella di testo: per scrivere serve la tastiera, quindi solo qui la finestra si lascia attivare
        Scrivi.PreviewMouseLeftButtonDown += (_, _) => PrendiTastiera();
        svuotaDettato.Tick += (_, _) => SvuotaDettato();
        Scrivi.PreviewKeyDown += (_, _) => { if (dettatoInBarra) { dettatoInBarra = false; svuotaDettato.Stop(); Scrivi.Clear(); } Battuto?.Invoke(); };   // (le parole dettate non si mescolano a quelle battute)
        CreaFiltri();
        Scrivi.TextChanged += (_, _) => { Suggerimento.Visibility = Scrivi.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; if (!svuotando) AggiornaProposta(); };
        // nascosto (Alt+Spazio, "nasconditi", da solo dopo il pisolino): quando torna la barra e' vuota
        IsVisibleChanged += (_, _) => { if (!IsVisible) SvuotaBarra(); };
        Scrivi.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Manda(); e.Handled = true; }      /* Invio cerca sempre; le cose recenti si aprono col clic */ else if (e.Key == Key.Escape) { LasciaTastiera(); RidaiTastiera(); } };
        Scrivi.LostKeyboardFocus += (_, _) => LasciaTastiera();
        Invia.Click += (_, _) => Manda();

        pulisciRighe.Tick += (_, _) => { pulisciRighe.Stop(); if (!attivo) { RigaPapa.Visibility = RigaGhiotto.Visibility = Visibility.Collapsed; } };
    }

    // ---------------------------------------------------------------- disegno
    internal void Mostra(Quadro q)
    {
        Gatto.Source = f.Prendi(q.Clip, q.Indice);
        // mentre dorme niente barra ne' tasti: compaiono quando si alza (resta lo spazio, cosi' il gatto non si sposta)
        var barra = q.Clip == "dorme" ? Visibility.Hidden : Visibility.Visible;
        if (Pillola.Visibility != barra)
        {
            Pillola.Visibility = barra; Filtri.Visibility = barra;
            if (barra == Visibility.Hidden && staScrivendo) LasciaTastiera();
            if (barra == Visibility.Hidden) SvuotaBarra();      // si e' addormentato: quando si rialza la barra e' vuota
        }
        var k = Palco.Width / f.Info.larghezza;
        var naso = new Point(f.Info.naso_dorme[0], f.Info.naso_dorme[1]);
        var r = q.Clip == "dorme" ? q.Bolla * f.Info.scala_bolla : 0;
        BitmapSource? sprite = null;
        if (r > 2 && f.Quanti("bolla") > 0 && f.Info.bolla_ancora is { Length: 2 })
        {   // fotogrammi della bolla: goccia dalla narice -> sfera (indice dalla grandezza)
            var g = Math.Clamp((q.Bolla - 5) / 22.0, 0, 1);
            sprite = f.Prendi("bolla", (int)Math.Round(g * (f.Quanti("bolla") - 1)));
        }
        Bolla.Imposta(naso, r, q.Clip == "dorme" ? q.Scoppio : -1, k, sprite,
                      f.Info.bolla_ancora is { Length: 2 } a ? new Point(a[0], a[1]) : default,
                      27 * f.Info.scala_bolla / Math.Max(1, f.Info.bolla_px_rmax));
    }

    void ApplicaScala()
    {
        imp.Scala = Math.Clamp(imp.Scala, 0.5, 2.2);
        Palco.Width = Math.Round(f.Info.larghezza * 0.5 * imp.Scala);
        Palco.Height = Math.Round(f.Info.altezza * 0.5 * imp.Scala);
        Pillola.Width = Math.Max(300, Palco.Width * 1.05);
    }
    internal void CambiaScala(double s) { imp.Scala = s; ApplicaScala(); }

    // cambiando grandezza il gatto resta "appoggiato" nello stesso punto (le zampe non si spostano)
    void TieniAncorato(object? s, SizeChangedEventArgs e)
    {
        if (!IsLoaded || e.PreviousSize.Width == 0) return;
        Left -= (Math.Max(300, e.NewSize.Width * 1.05) - Math.Max(300, e.PreviousSize.Width * 1.05)) / 2;
        Top -= e.NewSize.Height - e.PreviousSize.Height;
        imp.X = Left; imp.Y = Top;
    }
    const double AltezzaMaxPillola = 112 + 60 + 66;   // le righe, la casella, i tasti dei filtri

    void Posiziona()
    {
        var wa = SystemParameters.WorkArea;
        if (double.IsNaN(imp.X) || double.IsNaN(imp.Y)) { Left = wa.Right - ActualWidth - 20; Top = wa.Bottom - Palco.Height - AltezzaMaxPillola - 16; }
        else { Left = imp.X; Top = imp.Y; }
        // se lo schermo e' cambiato, rientra nei bordi
        var vl = SystemParameters.VirtualScreenLeft; var vt = SystemParameters.VirtualScreenTop;
        Left = Math.Clamp(Left, vl - ActualWidth / 2, vl + SystemParameters.VirtualScreenWidth - ActualWidth / 2);
        Top = Math.Clamp(Top, vt, vt + SystemParameters.VirtualScreenHeight - ActualHeight / 2);
        // i tasti dei filtri stanno in fondo: se finirebbero sotto il bordo dello schermo, il gatto sale quel tanto che basta
        if (Top + ActualHeight > wa.Bottom && Top + ActualHeight - wa.Bottom < 120 && Left >= wa.Left - 10 && Left + ActualWidth <= wa.Right + 10) Top = wa.Bottom - ActualHeight;
    }

    // ---------------------------------------------------------------- mouse
    void Gatto_Giu(object s, MouseButtonEventArgs e)
    {
        if (e.ClickCount > 1) return;      // doppio clic: il secondo non e' un altro "clic sul gatto" (salutava due volte)
        var l = Left; var t = Top;
        try { DragMove(); } catch { }
        if (Math.Abs(Left - l) < 3 && Math.Abs(Top - t) < 3) Cliccato?.Invoke();
        else { imp.X = Left; imp.Y = Top; imp.Salva(); Spostato?.Invoke(); }
    }

    static void Dissolvi(UIElement el, double a) =>
        el.BeginAnimation(OpacityProperty, new DoubleAnimation(a, TimeSpan.FromMilliseconds(180)));

    // ---------------------------------------------------------------- primo piano
    /// <summary>Quando parla, bussa, ascolta o ha il mouse sopra: sempre davanti, ma senza rubare la tastiera.</summary>
    internal event Action? VenutoDavanti;
    internal void Attivo(bool si) { attivo = si; AggiornaPrimoPiano(); if (!si) pulisciRighe.Start(); }
    void AggiornaPrimoPiano()
    {
        if (!IsVisible) return;
        var su = attivo || sopra || staScrivendo;
        Topmost = su;
        Win32.PrimoPiano(this, su);
        VenutoDavanti?.Invoke();       // il calendario aperto torna sopra al gatto
    }

    // ---------------------------------------------------------------- tastiera
    internal void PrendiTastiera()
    {
        if (staScrivendo) return;
        staScrivendo = true;
        var io = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (Win32.GetForegroundWindow() is var davanti && davanti != IntPtr.Zero && davanti != io) finestraDiPrima = davanti;
        Win32.NonAttivabile(this, false);
        Activate(); Scrivi.Focus(); AggiornaPrimoPiano();
    }
    /// <summary>La barra ha la tastiera adesso (il papa' ci ha cliccato dentro e ci sta scrivendo).</summary>
    internal bool HaLaTastiera => staScrivendo;
    /// <summary>La barra si vede (non c'e' finche' e' sdraiato a dormire): solo allora puo' prendere la tastiera.</summary>
    internal bool BarraVisibile => Pillola.Visibility == Visibility.Visible;
    /// <summary>La tastiera torna alla barra dopo che l'anteprima di un documento (che se l'era presa) si e' chiusa: come cliccarci
    /// dentro, col testo e il cursore com'erano. "Il programma di prima" (quello a cui Esc ridà la tastiera) resta quello di
    /// quando il papa' aveva cliccato la barra, non la finestra dell'anteprima. Niente se il gatto e' nascosto o dorme.</summary>
    internal void RiprendiTastiera()
    {
        if (staScrivendo || !IsVisible || Pillola.Visibility != Visibility.Visible) return;
        var prima = finestraDiPrima;
        PrendiTastiera();
        finestraDiPrima = prima;
    }
    void LasciaTastiera()
    {
        if (!staScrivendo) return;
        staScrivendo = false;
        Win32.NonAttivabile(this, true);
        Keyboard.ClearFocus(); AggiornaPrimoPiano();
    }
    IntPtr finestraDiPrima;      // il programma che aveva la tastiera prima della barra
    /// <summary>Esc: la tastiera torna al programma di prima (rimettere "non attivabile" non basta a disattivare la finestra).</summary>
    void RidaiTastiera()
    {
        var io = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (finestraDiPrima != IntPtr.Zero && Win32.GetForegroundWindow() == io) Win32.SetForegroundWindow(finestraDiPrima);
    }
    /// <summary>Chi sa cosa proporre per il testo scritto fin qui: le ultime cose usate (nome da mostrare, cosa aprire); null = niente.</summary>
    internal Func<string, List<(string nome, string apri)>?>? Proponi;
    internal event Action<string, string>? PropostaScelta;   // (nome, cosa aprire)
    internal event Action<string>? MentreScrive;
    /// <summary>La parola scritta nella barra e non ancora mandata ("" = barra vuota, o testo dettato a voce che ci passa soltanto).</summary>
    internal string TestoInBarra => dettatoInBarra ? "" : Scrivi.Text.Trim();
    List<(string nome, string apri)> proposte = new();
    void AggiornaProposta()
    {
        // mentre si scrive, le cose trovate compaiono nella finestra accanto al gatto ("" = barra vuota o testo dettato a voce)
        // (negli errori mai il messaggio: puo' riportare quello che si sta scrivendo, che nel registro non deve finire)
        try { MentreScrive?.Invoke(TestoInBarra); } catch (Exception e) { Percorsi.Scrivi("mentre scrive: " + Registro.Errore(e)); }
        proposte = new();
        // il testo dettato a voce che passa nella barra non e' "scrivere": niente proposte
        if (!dettatoInBarra && Scrivi.Text.Trim().Length > 0)
            try { proposte = Proponi?.Invoke(Scrivi.Text) ?? new(); } catch (Exception e) { Percorsi.Scrivi("proposta: " + Registro.Errore(e)); }
        Proposte.Children.Clear();
        for (int i = 0; i < proposte.Count; i++)
        {
            var p = proposte[i];
            var nome = new TextBlock { Text = p.nome, FontSize = 16, FontWeight = FontWeights.Normal,
                Foreground = new SolidColorBrush(Color.FromRgb(0x1F, 0x29, 0x37)), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            var riga = new DockPanel();
            riga.Children.Add(nome);
            var b = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 0, 2), Cursor = Cursors.Hand, Child = riga,
                Background = new SolidColorBrush(Color.FromArgb(0x0A, 0x00, 0x00, 0x00)), ToolTip = "Fai clic per aprirlo" };
            b.PreviewMouseLeftButtonDown += (_, e) => { ApriProposta(p); e.Handled = true; };
            Proposte.Children.Add(b);
        }
        Proposte.Visibility = proposte.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
    bool ApriProposta((string nome, string apri)? quale = null)
    {
        if (proposte.Count == 0 || Proposte.Visibility != Visibility.Visible) return false;
        var p = quale ?? proposte[0];
        Scrivi.Clear();
        PropostaScelta?.Invoke(p.nome, p.apri);
        return true;
    }
    void Manda()
    {
        var t = Scrivi.Text.Trim();
        if (t.Length == 0) return;
        Scrivi.Clear();
        Scritto?.Invoke(t);
    }
    /// <summary>Il clic sulla riga "Segna nel calendario" dei risultati: fa quello che fa Invio per la frase scritta in QUELLA riga,
    /// qualunque cosa ci sia adesso nella barra. Di solito la barra ha ancora quella frase, e si svuota come con Invio; ma se nel
    /// frattempo il gatto si e' nascosto la barra e' gia' vuota (e la riga e' ancora sullo schermo): il clic vale lo stesso.</summary>
    internal void Invio(string frase)
    {
        frase = frase.Trim();
        if (frase.Length == 0) return;
        if (TestoInBarra == frase) Scrivi.Clear();
        // (barra gia' vuota: l'elenco provvisorio con quella riga se ne va lo stesso, come dopo Invio; se invece ci sta scrivendo
        // altro, quello non si tocca)
        else if (Scrivi.Text.Length == 0)
            try { MentreScrive?.Invoke(""); } catch (Exception e) { Percorsi.Scrivi("mentre scrive: " + Registro.Errore(e)); }
        Scritto?.Invoke(frase);
    }

    /// <summary>La barra e' stata svuotata perche' il gatto si e' addormentato o e' stato nascosto (non dal papa').</summary>
    internal event Action? BarraSvuotata;
    bool svuotando;
    /// <summary>Ogni volta che il gatto si addormenta o viene nascosto la barra torna vuota: quando lo si richiama non c'e' piu'
    /// l'ultima cosa cercata. In silenzio: non e' "scrivere" (niente ricerca mentre si scrive, niente proposte) e l'elenco dei
    /// risultati aperto resta dov'e'. Se ne vanno anche le proposte e le parole dettate rimaste nella barra.</summary>
    void SvuotaBarra()
    {
        svuotaDettato.Stop(); dettatoInBarra = false;
        svuotando = true;
        try
        {
            if (Scrivi.Text.Length > 0) Scrivi.Clear();
            Scrivi.IsUndoEnabled = false; Scrivi.IsUndoEnabled = true;      // nemmeno "annulla" (Ctrl+Z) riporta il testo di prima
        }
        finally { svuotando = false; }
        proposte = new(); Proposte.Children.Clear(); Proposte.Visibility = Visibility.Collapsed;
        Suggerimento.Text = SuggerimentoAdesso(); Suggerimento.Visibility = Visibility.Visible;
        BarraSvuotata?.Invoke();
    }

    // ---------------------------------------------------------------- dettatura
    readonly DispatcherTimer svuotaDettato = new() { Interval = TimeSpan.FromSeconds(2.5) };
    bool dettatoInBarra;
    /// <summary>Ghiotto e' in piedi e ascolta anche senza il nome: nella barra vuota c'e' "Ti ascolto…" e ci resta finche' non
    /// torna a dormire (anche dopo che le parole sentite sono passate nella barra e se ne sono andate).</summary>
    bool inAscolto;
    /// <summary>Quello che c'e' scritto in grigio nella barra vuota, adesso.</summary>
    string SuggerimentoAdesso() => inAscolto ? "Ti ascolto…" : TestoSuggerimento();
    /// <summary>Finche' ascolta: "Ti ascolto…" nella barra; le parole capite compaiono lì, come se le avessi scritte.</summary>
    internal void Ascolto()
    {
        inAscolto = true;
        if (staScrivendo && Scrivi.Text.Length > 0) return;      // sta scrivendo a mano: non tocco
        Suggerimento.Text = "Ti ascolto…";
    }
    /// <summary>Ha smesso di ascoltare senza il nome (e' tornato a dormire, si e' nascosto): via "Ti ascolto…".</summary>
    internal void NonAscolta()
    {
        inAscolto = false;
        if (Suggerimento.Text == "Ti ascolto…") Suggerimento.Text = TestoSuggerimento();
    }
    internal void Dettato(string testo)
    {
        Suggerimento.Text = SuggerimentoAdesso();
        if (staScrivendo && Scrivi.Text.Length > 0 && !dettatoInBarra) return;
        dettatoInBarra = true;
        Scrivi.Text = testo; Scrivi.CaretIndex = testo.Length;
        svuotaDettato.Stop(); svuotaDettato.Start();
    }
    void SvuotaDettato()
    {
        svuotaDettato.Stop();
        if (dettatoInBarra) { dettatoInBarra = false; Scrivi.Clear(); }
        Suggerimento.Text = SuggerimentoAdesso();
    }

    // ---------------------------------------------------------------- righe di dialogo
    static readonly Brush ColPapa = new SolidColorBrush(Color.FromRgb(40, 90, 170));
    static readonly Brush ColGhiotto = new SolidColorBrush(Color.FromRgb(190, 100, 30));
    internal void RigaDelPapa(string testo) => Riga(RigaPapa, "Utente: ", ColPapa, testo);
    internal void RigaDiGhiotto(string testo) { staPreparando = false; Riga(RigaGhiotto, "Ghiotto: ", ColGhiotto, testo); }
    void Riga(TextBlock tb, string chi, Brush col, string testo)
    {
        tb.Inlines.Clear();
        tb.Inlines.Add(new Run(chi) { FontWeight = FontWeights.SemiBold, Foreground = col });
        tb.Inlines.Add(new Run(testo) { Foreground = new SolidColorBrush(Color.FromRgb(30, 30, 34)) });
        tb.Visibility = Visibility.Visible;
        if (tb == RigaPapa) RigaGhiotto.Visibility = Visibility.Collapsed;
        Righe.ScrollToEnd();
        pulisciRighe.Stop(); pulisciRighe.Start();
    }
    internal void Stato(string testo)
    {
        if (testo.Length > 0) { Riga(RigaGhiotto, "", ColGhiotto, testo); staPreparando = true; }
        else if (staPreparando) { staPreparando = false; RigaGhiotto.Visibility = Visibility.Collapsed; }   // pronto: il messaggio sparisce
    }
    bool staPreparando;

    // ---- i tasti dei filtri sotto la barra ----
    /// <summary>Tasto acceso ("app", "cartelle", "file", "email", "calendario", "video", "musica", "foto") o "" se nessuno.</summary>
    internal string Filtro { get; private set; } = "";
    internal event Action<string>? FiltroCambiato;
    internal event Action? ApriAppunti;          // il tasto "Appunti": la striscia con le cose copiate
    internal event Action? PremeAppunti;         // (il mouse va giu' sul tasto: serve a farne un interruttore, vedi InterruttoreStriscia)
    static readonly (string chiave, string nome, string dove)[] TastiFiltro =
    {
        ("app", "App", "tra le app"), ("cartelle", "Cartelle", "tra le cartelle"), ("file", "File", "tra i file"), ("email", "Email", "nelle email"),
        ("calendario", "Calendario", "nel calendario"),      // solo tra gli appuntamenti (accanto a Email: le due cose che non sono file)
        ("video", "Video", "tra i video"), ("musica", "Musica", "nella musica"), ("foto", "Foto", "tra le foto"),
        ("appunti", "Appunti", ""),      // non e' un filtro: apre le cose copiate
    };
    readonly Dictionary<string, (Border cerchio, Canvas disegno, TextBlock nome)> tastiFiltro = new();
    static readonly Brush FiltroSpento = new SolidColorBrush(Color.FromRgb(0xF7, 0xF8, 0xFA)), FiltroAcceso = new SolidColorBrush(Color.FromRgb(0x3A, 0x86, 0xF7)),
        TrattoSpento = new SolidColorBrush(Color.FromRgb(0x4A, 0x50, 0x60));

    void CreaFiltri()
    {
        foreach (var (chiave, nome, dove) in TastiFiltro)
        {
            var disegno = new Canvas { Width = 24, Height = 24 };
            foreach (var s in Icona(chiave)) disegno.Children.Add(s);
            var cerchio = new Border
            {
                Width = 36, Height = 36, CornerRadius = new CornerRadius(18), Background = FiltroSpento, HorizontalAlignment = HorizontalAlignment.Center,
                Child = new Viewbox { Width = 20, Height = 20, Child = disegno },
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 9, ShadowDepth = 2, Opacity = 0.25, Color = Color.FromRgb(0x20, 0x30, 0x40) },
            };
            var scritta = new TextBlock
            {
                // (i margini negativi: una scritta lunga come "Calendario" sporge un poco ai lati invece di allargare tutti i tasti)
                Text = nome, FontSize = 10.5, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(-8, 3, -8, 0),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 4, ShadowDepth = 1, Opacity = 0.85, Color = Colors.Black },
            };
            var tasto = new StackPanel
            {
                Cursor = Cursors.Hand, Background = Brushes.Transparent, MinWidth = 44,
                ToolTip = chiave == "appunti" ? "Le ultime cose che hai copiato: clicca per incollarle." : "Cerca solo " + dove + ". Ripremi per spegnere.",
            };
            tasto.Children.Add(cerchio); tasto.Children.Add(scritta);
            if (chiave == "appunti")
            {
                tasto.PreviewMouseLeftButtonDown += (_, _) => PremeAppunti?.Invoke();
                tasto.MouseLeftButtonUp += (_, e) => { e.Handled = true; ApriAppunti?.Invoke(); };
            }
            else tasto.MouseLeftButtonUp += (_, e) => { e.Handled = true; ImpostaFiltro(Filtro == chiave ? "" : chiave); PrendiTastiera(); };
            // il puntatore sopra: il cerchietto si ingrandisce un poco (come le icone del Dock)
            var scala = new ScaleTransform(1, 1);
            cerchio.RenderTransformOrigin = new Point(0.5, 0.5); cerchio.RenderTransform = scala;
            void Zoom(double a, int ms)
            {
                var an = new DoubleAnimation(a, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                scala.BeginAnimation(ScaleTransform.ScaleXProperty, an); scala.BeginAnimation(ScaleTransform.ScaleYProperty, an);
            }
            tasto.MouseEnter += (_, _) => Zoom(1.18, 140);
            tasto.MouseLeave += (_, _) => Zoom(1, 180);
            tastiFiltro[chiave] = (cerchio, disegno, scritta);
            Filtri.Children.Add(tasto);
        }
        ColoraFiltri();
    }

    internal void ImpostaFiltro(string chiave)
    {
        if (Filtro == chiave) return;
        Filtro = chiave; ColoraFiltri();
        if (Suggerimento.Text != "Ti ascolto…") Suggerimento.Text = TestoSuggerimento();
        FiltroCambiato?.Invoke(chiave);
    }

    /// <summary>Dove cerca un tasto, a parole ("tra i video", "nelle email"); "" se non e' un tasto che cerca.</summary>
    internal static string DoveFiltro(string chiave) => TastiFiltro.FirstOrDefault(t => t.chiave == chiave).dove ?? "";

    string TestoSuggerimento() => Filtro.Length > 0 && TastiFiltro.FirstOrDefault(t => t.chiave == Filtro) is { chiave: not null } t ? $"Cerca {t.dove}…" : "Scrivi qui a Ghiotto…";

    void ColoraFiltri()
    {
        foreach (var (chiave, (cerchio, disegno, nome)) in tastiFiltro)
        {
            var acceso = chiave == Filtro;
            cerchio.Background = acceso ? FiltroAcceso : FiltroSpento;
            nome.FontWeight = acceso ? FontWeights.Bold : FontWeights.Medium;
            foreach (var s in disegno.Children.OfType<System.Windows.Shapes.Shape>()) s.Stroke = acceso ? Brushes.White : TrattoSpento;
        }
    }

    /// <summary>I disegni dei tasti (su un foglio 24x24, solo tratti sottili con le punte tonde).</summary>
    static IEnumerable<System.Windows.Shapes.Shape> Icona(string chiave)
    {
        static T Tratto<T>(T s) where T : System.Windows.Shapes.Shape
        {
            s.StrokeThickness = 1.6; s.StrokeStartLineCap = s.StrokeEndLineCap = PenLineCap.Round; s.StrokeLineJoin = PenLineJoin.Round; s.Fill = Brushes.Transparent;
            return s;
        }
        static System.Windows.Shapes.Shape Riquadro(double x, double y, double w, double h, double r)
        {
            var q = Tratto(new System.Windows.Shapes.Rectangle { Width = w, Height = h, RadiusX = r, RadiusY = r });
            Canvas.SetLeft(q, x); Canvas.SetTop(q, y); return q;
        }
        static System.Windows.Shapes.Shape Tondo(double cx, double cy, double rx, double ry)
        {
            var q = Tratto(new System.Windows.Shapes.Ellipse { Width = rx * 2, Height = ry * 2 });
            Canvas.SetLeft(q, cx - rx); Canvas.SetTop(q, cy - ry); return q;
        }
        static System.Windows.Shapes.Shape Linea(string dati) => Tratto(new System.Windows.Shapes.Path { Data = Geometry.Parse(dati) });
        return chiave switch
        {
            "app" => new[] { Riquadro(4, 4, 6.5, 6.5, 1.8), Riquadro(13.5, 4, 6.5, 6.5, 1.8), Riquadro(4, 13.5, 6.5, 6.5, 1.8), Riquadro(13.5, 13.5, 6.5, 6.5, 1.8) },
            "cartelle" => new[] { Linea("M 3.5,7.5 A 2,2 0 0 1 5.5,5.5 L 9.1,5.5 L 11.1,7.7 L 18.5,7.7 A 2,2 0 0 1 20.5,9.7 L 20.5,17.5 A 2,2 0 0 1 18.5,19.5 L 5.5,19.5 A 2,2 0 0 1 3.5,17.5 Z") },
            "file" => new[] { Linea("M 7,3.5 L 13.5,3.5 L 18,8 L 18,18.5 A 2,2 0 0 1 16,20.5 L 7,20.5 A 2,2 0 0 1 5,18.5 L 5,5.5 A 2,2 0 0 1 7,3.5 Z"), Linea("M 13.5,3.5 L 13.5,8 L 18,8"), Linea("M 8.5,12.5 L 15.5,12.5 M 8.5,16 L 13.5,16") },
            "email" => new[] { Riquadro(3.5, 5.5, 17, 13, 2.2), Linea("M 4.2,7.2 L 12,13.2 L 19.8,7.2") },
            // il foglio del calendario: i due anelli in alto, la riga sotto il mese, due giorni segnati
            "calendario" => new[] { Riquadro(4, 5.5, 16, 15, 2.4), Linea("M 8.5,3.5 L 8.5,7.2 M 15.5,3.5 L 15.5,7.2"), Linea("M 4.3,10.2 L 19.7,10.2"), Linea("M 8.2,14 L 9.4,14 M 14.6,14 L 15.8,14 M 8.2,17.2 L 9.4,17.2") },
            "video" => new[] { Riquadro(3.5, 5.5, 17, 13, 2.6), Linea("M 10.2,9.2 L 10.2,14.8 L 15,12 Z") },
            "appunti" => new[] { Riquadro(5, 5, 14, 15.5, 2.2), Riquadro(9, 3, 6, 4, 1.3), Linea("M 8.5,12 L 15.5,12 M 8.5,15.5 L 13.5,15.5") },
            "musica" => new[] { Linea("M 9.5,17.5 L 9.5,6.2 L 18.5,4.2 L 18.5,15.5"), Tondo(7, 17.5, 2.5, 2), Tondo(16, 15.5, 2.5, 2) },
            _ => new[] { Riquadro(3.5, 5, 17, 14, 2.4), Tondo(8.6, 9.8, 1.6, 1.6), Linea("M 4,16.5 L 8.6,12.5 L 12,15.3 L 15.2,11.7 L 20.2,16.3") },
        };
    }

    // ---- la rotella con la percentuale (lettura dei file del computer) ----
    readonly DispatcherTimer giraRotella = new() { Interval = TimeSpan.FromMilliseconds(85) };
    /// <summary>Mostra la rotella con la percentuale (0-100); null = finito, la rotella sparisce.</summary>
    internal void Indicizzazione(double? pct)
    {
        if (pct is not { } p)
        {
            giraRotella.Stop(); Rotella.Visibility = Visibility.Collapsed; return;
        }
        if (RotellaPunti.Children.Count == 0)
        {   // 12 puntini in cerchio, dal piu' scuro al piu' chiaro: girando a scatti sembra che la luce corra
            for (int i = 0; i < 12; i++)
            {
                var a = i * Math.PI / 6;
                var e = new System.Windows.Shapes.Ellipse { Width = 4.4, Height = 4.4, Fill = new SolidColorBrush(Color.FromRgb(58, 64, 78)), Opacity = 0.12 + 0.88 * i / 11.0 };
                Canvas.SetLeft(e, 12 + 9.2 * Math.Sin(a) - 2.2); Canvas.SetTop(e, 12 - 9.2 * Math.Cos(a) - 2.2);
                RotellaPunti.Children.Add(e);
            }
            giraRotella.Tick += (_, _) => RotellaGiro.Angle = (RotellaGiro.Angle + 30) % 360;
        }
        RotellaPct.Text = $"{Math.Clamp((int)p, 0, 99)}%";
        Rotella.Visibility = Visibility.Visible;
        if (!giraRotella.IsEnabled) giraRotella.Start();
    }

    /// <summary>Rettangolo del gatto sullo schermo (in DIP), per posizionare il calendario sopra.</summary>
    internal Rect RettangoloGatto() => new(Left + (ActualWidth - Palco.ActualWidth) / 2, Top, Palco.ActualWidth, Palco.ActualHeight);
}
