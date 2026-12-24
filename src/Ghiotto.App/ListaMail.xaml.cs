using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Ghiotto.Core;

namespace Ghiotto.App;

/// <summary>Le mail trovate, in una lista di vetro accanto al gatto: la piu' recente in alto ed evidenziata.</summary>
public partial class ListaMail : Window
{
    readonly DispatcherTimer chiudi = new() { Interval = TimeSpan.FromMinutes(3) };
    bool aperto;

    public ListaMail()
    {
        InitializeComponent();
        Vetro.AngoliTondi(Forma, 36);
        SourceInitialized += (_, _) => Win32.NonAttivabile(this, true);
        chiudi.Tick += (_, _) => { if (anteprima == null) Nascondi(); };      // (non sparisce da sola mentre si guarda un'anteprima)
        Chiudi.Click += (_, _) => { TastieraDiNuovoAllaBarra(); Nascondi(); };
        // la finestra si sposta trascinando la testata; dove la mette il papa' resta li' (finche' Ghiotto e' acceso)
        Testata.MouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject d && Dentro(d, Chiudi)) return;
            var l = Left; var t = Top;
            try { DragMove(); } catch { }
            if (Math.Abs(Left - l) >= 3 || Math.Abs(Top - t) >= 3) messaDalPapa = new Point(Left, Top);
        };
        gancio = new GancioSpazio(Dispatcher, DalGancio);
        SourceInitialized += (_, _) => maniglia = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        PreviewMouseMove += (_, e) => Puntato(RigaDi(e.OriginalSource as DependencyObject));
        MouseLeave += (_, _) => Puntato(null);
        Scorri.ScrollChanged += (_, _) => { AltreMailSeServe(); RicalcolaDopo(); };
        polso.Tick += (_, _) => { gancio.Vivo(); Ricalcola(); AggiornaGancio(); };      // (se il filo del gancio fosse morto, qui riparte)
        Closed += (_, _) => { polso.Stop(); gancio.Dispose(); };
        if (Application.Current is Application app) app.Exit += (_, _) => gancio.Dispose();
    }

    Point? messaDalPapa;
    static bool Dentro(DependencyObject d, DependencyObject padre)
    {
        for (DependencyObject? x = d; x != null; x = x is Visual ? VisualTreeHelper.GetParent(x) : LogicalTreeHelper.GetParent(x)) if (x == padre) return true;
        return false;
    }

    // ---------------------------------------------------------------- anteprima con la barra spaziatrice
    // Il puntatore sopra una riga + barra spaziatrice: la cosa si vede in grande; di nuovo la barra (o Esc, un clic, la X): sparisce.
    // Sempre, anche mentre si sta scrivendo nella barra di Ghiotto o in un altro programma (deciso dall'utente).
    // La lista non prende mai la tastiera: la barra la vede un gancio di tastiera (GancioSpazio) che c'e' solo mentre il puntatore
    // e' su una riga o un'anteprima e' aperta. Quale riga sta sotto il puntatore NON si sa solo da MouseEnter/MouseLeave (quando la
    // lista si rifa' sotto un puntatore fermo non arrivano): si ricalcola dalla posizione vera del puntatore, anche a intervalli.
    readonly GancioSpazio gancio;
    readonly DispatcherTimer polso = new(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(400) };
    IntPtr maniglia;
    FileTrovato? sottoIlPuntatore, inAnteprima; Window? anteprima;
    bool daRicalcolare, ricalcoloRotto;

    /// <summary>La riga (che ha un'anteprima) di cui fa parte questo pezzo della finestra.</summary>
    FileTrovato? RigaDi(DependencyObject? d)
    {
        if (!aperto) return null;
        for (var x = d; x != null && !ReferenceEquals(x, this); x = x is Visual ? VisualTreeHelper.GetParent(x) : LogicalTreeHelper.GetParent(x))
            if (x is FrameworkElement { Tag: FileTrovato f }) return Anteprime.PerRiga(f.Tipo, f.Percorso) != Anteprime.Come.Niente ? f : null;
        return null;
    }

    void Puntato(FileTrovato? f)
    {
        if (ReferenceEquals(f, sottoIlPuntatore)) return;
        sottoIlPuntatore = f;
        AggiornaGancio();
    }

    /// <summary>Dice al gancio che cosa c'e' da prendere; il polso batte finche' la lista o un'anteprima sono aperte.</summary>
    void AggiornaGancio()
    {
        var stato = anteprima != null ? TastoAnteprima.Stato.Aperta
                  : aperto && sottoIlPuntatore != null ? TastoAnteprima.Stato.SuUnaRiga : TastoAnteprima.Stato.Spento;
        gancio.Imposta(stato, maniglia);
        bool serve = aperto || anteprima != null;
        if (serve && !polso.IsEnabled) polso.Start();
        else if (!serve && polso.IsEnabled) polso.Stop();
    }

    /// <summary>Quale riga c'e' ADESSO sotto il puntatore, guardando dove sta davvero (non gli eventi del mouse).</summary>
    void Ricalcola()
    {
        FileTrovato? sotto = null;
        try
        {
            if (aperto && IsVisible && GancioSpazio.Puntatore(out var dove) && GancioSpazio.Sopra(dove, maniglia))
            {
                UpdateLayout();
                if (InputHitTest(PointFromScreen(new Point(dove.X, dove.Y))) is DependencyObject d) sotto = RigaDi(d);
            }
        }
        catch (Exception e)
        {
            if (!ricalcoloRotto) { ricalcoloRotto = true; Percorsi.Scrivi("anteprima: riga sotto il puntatore: " + Registro.Errore(e)); }
        }
        Puntato(sotto);
    }

    /// <summary>Ricalcola appena la finestra ha finito di sistemarsi (dopo che le righe sono state rifatte o sono scorse).</summary>
    void RicalcolaDopo()
    {
        if (daRicalcolare) return;
        daRicalcolare = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => { daRicalcolare = false; Ricalcola(); });
    }

    /// <summary>La barra spaziatrice (o Esc) e' nostra: lo dice il gancio, qui siamo sul filo della finestra.</summary>
    void DalGancio(TastoAnteprima.Mossa mossa)
    {
        try
        {
            if (mossa == TastoAnteprima.Mossa.Chiudi) ChiudiAnteprima("Esc");
            else if (mossa is TastoAnteprima.Mossa.Prima or TastoAnteprima.Mossa.Dopo) Freccia(mossa == TastoAnteprima.Mossa.Dopo);
            else Spazio();
        }
        catch (Exception e) { Percorsi.Scrivi("anteprima: " + Registro.Errore(e)); }
        finally { AggiornaGancio(); }
    }

    void Spazio()
    {
        if (anteprima != null) { ChiudiAnteprima("barra spaziatrice"); return; }
        Ricalcola();
        if (sottoIlPuntatore is not FileTrovato f)
        {
            Percorsi.Scrivi("anteprima: barra spaziatrice presa, ma sotto il puntatore non c'e' piu' una riga" + (aperto ? "" : " (la lista e' chiusa)"));
            return;
        }
        chiudi.Stop(); chiudi.Start();
        bool nellaBarra = BarraConLaTastiera();      // (si guarda PRIMA: l'anteprima di un documento, comparendo, se la prende)
        barraPrimaDellAnteprima = nellaBarra;
        var w = FinestraAnteprima(f);
        eraNellaBarra = nellaBarra && w.ShowActivated;
        Tieni(w, f);
    }

    // ---- la tastiera: l'anteprima di un documento (PDF, Word, testo...) viene in primo piano e se la prende; la figura grande no.
    // Se il papa' stava scrivendo nella barra del gatto, quando l'anteprima si chiude (barra spaziatrice, Esc, la X, un clic, la
    // lista che cambia) la tastiera torna nella barra, e lui continua a scrivere senza doverci cliccare di nuovo.
    /// <summary>Per l'app: la barra del gatto ha la tastiera adesso?</summary>
    internal Func<bool>? BarraHaLaTastiera;
    /// <summary>Per l'app: rida' la tastiera alla barra del gatto (se il gatto si vede).</summary>
    internal Action? TastieraAllaBarra;
    bool barraPrimaDellAnteprima;      // la barra del gatto aveva la tastiera quando l'anteprima e' comparsa (serve a quella della mail,
                                       // che la tastiera la prende solo se ci si clicca dentro)
    bool eraNellaBarra;      // l'anteprima aperta ha tolto la tastiera alla barra del gatto: quando si chiude gliela si rida'
    /// <summary>Il papa' sta guardando un'anteprima che ha tolto la tastiera alla barra: e' come se stesse ancora scrivendo.</summary>
    internal bool AnteprimaDallaBarra => anteprima != null && eraNellaBarra;
    bool BarraConLaTastiera() { try { return BarraHaLaTastiera?.Invoke() == true; } catch { return false; } }
    void TastieraDiNuovoAllaBarra()
    {
        if (!eraNellaBarra) return;
        eraNellaBarra = false;
        try { TastieraAllaBarra?.Invoke(); } catch (Exception e) { Percorsi.Scrivi("anteprima: tastiera alla barra: " + Registro.Errore(e)); }
    }

    /// <summary>La finestra dell'anteprima di una riga (gia' sullo schermo).</summary>
    Window FinestraAnteprima(FileTrovato f)
    {
        // i documenti (PDF, Word, Excel, testi, video...): l'anteprima vera di Windows, che si sfoglia. Le foto e il resto: la figura grande.
        // Se il visualizzatore di Windows non c'e' o non ce la fa (anche dopo essere comparso): la figura grande, mai "non succede niente"
        Window? w = null;
        if (Anteprime.PerRiga(f.Tipo, f.Percorso) == Anteprime.Come.Mail)
        {
            Percorsi.Scrivi("anteprima: mail da leggere");
            return FiguraMail(f);
        }
        if (Anteprime.PerRiga(f.Tipo, f.Percorso) == Anteprime.Come.Visualizzatore)
        {
            // PDF (e Word, dove manca il visualizzatore di Word): nella finestra dove il testo si evidenzia e si copia; se li'
            // non si puo' o non riesce, il visualizzatore di Windows di sempre (che cosa hanno fatto lo scrivono loro nel registro)
            w = AnteprimaWeb.Apri(f.Percorso, f.Nome, rotta => WebRotto(rotta, f));
            // i file di testo li mostra Ghiotto da se': il visualizzatore dei testi di Windows bloccava le frecce ("si blocca
            // al secondo risultato"). Se non e' un testo che si legge: la figura grande
            if (w == null && AnteprimaTesto.FaPerLui(f.Percorso)) w = AnteprimaTesto.Apri(f.Percorso, f.Nome, rotta => VisualizzatoreRotto(rotta, f));
            else w ??= Anteprima.Apri(f.Percorso, f.Nome, rotta => VisualizzatoreRotto(rotta, f));
        }
        if (w == null)
        {
            w = Figura(f);
            Percorsi.Scrivi("anteprima: " + Anteprime.Etichetta(f.Tipo, f.Percorso) + " come figura grande");
        }
        return w;
    }

    static bool Stessa(FileTrovato a, FileTrovato b) =>
        a.Tipo == b.Tipo && string.Equals(a.Percorso, b.Percorso, StringComparison.OrdinalIgnoreCase) && string.Equals(a.Apri, b.Apri, StringComparison.OrdinalIgnoreCase);

    /// <summary>Le frecce ad anteprima aperta (deciso dall'utente: "Frecce cambiano file"): l'anteprima passa alla riga prima
    /// (su, sinistra) o dopo (giu', destra) dell'elenco che c'e' sullo schermo, come in Quick Look del Mac. Le righe senza
    /// anteprima si saltano; in cima e in fondo ci si ferma. Nel registro una riga per freccia, senza nomi.</summary>
    void Freccia(bool avanti)
    {
        if (anteprima is not Window vecchia || inAnteprima is not FileTrovato adesso) return;
        var righe = new List<FileTrovato>();
        foreach (var x in Elenco.Children) if (x is FrameworkElement { Tag: FileTrovato f }) righe.Add(f);
        int qui = righe.FindIndex(f => Stessa(f, adesso));
        // (le mail si creano a pezzi: arrivati all'ultima riga creata, se ce ne sono altre se ne aggiunge un pezzo)
        if (avanti && qui >= righe.Count - 1 && AltreMail(mailMesse + PezzoDiMail))
        {
            righe.Clear();
            foreach (var x in Elenco.Children) if (x is FrameworkElement { Tag: FileTrovato f }) righe.Add(f);
        }
        int la = Anteprime.RigaVicina(righe.Select(f => ((string?)f.Tipo, (string?)f.Percorso)).ToList(), qui, avanti);
        string verso = avanti ? "avanti" : "indietro";
        if (la < 0)
        {
            Percorsi.Scrivi($"anteprima: freccia {verso}: " + (qui < 0 ? "la riga in anteprima non e' piu' nell'elenco" : avanti ? "e' gia' l'ultima riga" : "e' gia' la prima riga"));
            return;
        }
        chiudi.Stop(); chiudi.Start();
        Percorsi.Scrivi($"anteprima: freccia {verso}: dalla riga {qui + 1} alla riga {la + 1} di {righe.Count}");
        // prima compare la nuova, poi se ne va la vecchia: niente buco in mezzo (se la nuova non riesce, la vecchia resta com'e')
        var nuova = righe[la];
        // (la tastiera: era nella barra se gliel'aveva tolta l'anteprima di prima, o se ce l'ha adesso)
        bool nellaBarra = eraNellaBarra || BarraConLaTastiera();
        barraPrimaDellAnteprima = nellaBarra;
        var w = FinestraAnteprima(nuova);
        Tieni(w, nuova);
        eraNellaBarra = nellaBarra;
        // la figura grande non prende la tastiera: se la vecchia l'aveva tolta alla barra, ci torna adesso (prima di chiuderla)
        if (!w.ShowActivated) TastieraDiNuovoAllaBarra();
        try { vecchia.Close(); } catch (Exception e) { Percorsi.Scrivi("anteprima: chiusura: " + Registro.Errore(e)); }
    }

    // ---- la riga che si sta guardando in anteprima ha un alone blu (e si porta in vista): scorrendo con le frecce si vede dove si e'
    FrameworkElement? rigaSegnata;
    static readonly System.Windows.Media.Effects.DropShadowEffect Alone = Congela(new System.Windows.Media.Effects.DropShadowEffect
        { Color = Color.FromRgb(0x3A, 0x86, 0xF7), BlurRadius = 16, ShadowDepth = 0, Opacity = 0.95 });
    static T Congela<T>(T f) where T : Freezable { f.Freeze(); return f; }
    void SegnaRiga(bool portaInVista = false)
    {
        FrameworkElement? riga = null;
        if (anteprima != null && inAnteprima is FileTrovato a)
            foreach (var x in Elenco.Children) if (x is FrameworkElement { Tag: FileTrovato f } r && Stessa(f, a)) { riga = r; break; }
        if (!ReferenceEquals(riga, rigaSegnata))
        {
            if (rigaSegnata != null) rigaSegnata.Effect = null;
            if (riga != null) riga.Effect = Alone;
            rigaSegnata = riga;
        }
        if (portaInVista && riga != null) try { riga.BringIntoView(); } catch { }
    }

    void Tieni(Window w, FileTrovato f)
    {
        anteprima = w; inAnteprima = f;
        // si chiude da sola (la X, Esc, la sua barra spaziatrice): la tastiera torna alla barra, se era li' (prima che la finestra
        // sparisca: finche' c'e' lei Windows lascia passare la tastiera a un'altra finestra di Ghiotto)
        w.Closing += (_, _) => { if (ReferenceEquals(anteprima, w)) TastieraDiNuovoAllaBarra(); };
        w.Closed += (_, _) =>
        {   // chiusa da sola (la X, un clic, la sua tastiera): la barra torna libera
            if (!ReferenceEquals(anteprima, w)) return;
            anteprima = null; inAnteprima = null;
            SegnaRiga();
            AggiornaGancio(); RicalcolaDopo();
        };
        // ogni anteprima sta DAVANTI alla lista (che e' "sempre in primo piano" anche lei e altrimenti ne coprirebbe il centro):
        // subito, e di nuovo ogni volta che la lista torna davanti (Davanti)
        try { Win32.PrimoPiano(w, true); } catch (Exception e) { Percorsi.Scrivi("anteprima: primo piano: " + Registro.Errore(e)); }
        SegnaRiga(portaInVista: true);
        AggiornaGancio();
    }

    /// <summary>Il visualizzatore di Windows si e' rotto dopo che la sua finestra era gia' comparsa (e si e' gia' richiusa).</summary>
    /// <summary>La finestra col testo che si evidenzia non ce l'ha fatta dopo essere comparsa: al suo posto il visualizzatore
    /// di Windows di sempre e, se nemmeno lui, la figura grande.</summary>
    void WebRotto(Window rotta, FileTrovato f)
    {
        if (anteprima != null && !ReferenceEquals(anteprima, rotta)) return;     // intanto ne ha aperta un'altra
        if (ReferenceEquals(anteprima, rotta)) { anteprima = null; inAnteprima = null; SegnaRiga(); }
        if (!aperto) { AggiornaGancio(); return; }
        try
        {
            // (la finestra rotta, chiudendosi, ha ridato la tastiera alla barra se era li': quella nuova se la riprende)
            bool nellaBarra = BarraConLaTastiera();
            var w = Anteprima.Apri(f.Percorso, f.Nome, r => VisualizzatoreRotto(r, f));
            if (w == null)
            {
                w = Figura(f);
                Percorsi.Scrivi("anteprima: " + Anteprime.Etichetta(f.Tipo, f.Percorso) + " come figura grande");
            }
            eraNellaBarra = nellaBarra && w.ShowActivated;
            Tieni(w, f);
        }
        catch (Exception e) { Percorsi.Scrivi("anteprima: ripiego: " + Registro.Errore(e)); AggiornaGancio(); }
    }

    void VisualizzatoreRotto(Window rotta, FileTrovato f)
    {
        if (anteprima != null && !ReferenceEquals(anteprima, rotta)) return;     // intanto ne ha aperta un'altra
        if (ReferenceEquals(anteprima, rotta)) { anteprima = null; inAnteprima = null; SegnaRiga(); }
        if (!aperto) { AggiornaGancio(); return; }
        try
        {
            var w = Figura(f);
            Percorsi.Scrivi("anteprima: " + Anteprime.Etichetta(f.Tipo, f.Percorso) + " come figura grande (il visualizzatore di Windows non ce l'ha fatta)");
            Tieni(w, f);
        }
        catch (Exception e) { Percorsi.Scrivi("anteprima: figura: " + Registro.Errore(e)); AggiornaGancio(); }
    }

    static string Segno(string tipo) => tipo switch { "app" => "▣", "impostazione" => "⚙", "cartella" => "📁", _ => "📄" };

    /// <summary>La figura grande: la foto stessa, o l'icona. Compare SUBITO con il nome e il segno del tipo di cosa;
    /// la figura (prima piccola, poi grande) prende il posto del segno appena arriva, se arriva.</summary>
    Window Figura(FileTrovato f)
    {
        var wa = SystemParameters.WorkArea;
        double lato = Math.Min(wa.Width, wa.Height) * 0.72;
        var figura = new Image { Stretch = Stretch.Uniform, MaxWidth = lato, MaxHeight = lato, MinWidth = 160, MinHeight = 160 };
        RenderOptions.SetBitmapScalingMode(figura, BitmapScalingMode.HighQuality);
        var segno = new TextBlock { Text = Segno(f.Tipo), FontSize = 96, Foreground = Grigio, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var posto = new Grid(); posto.Children.Add(segno); posto.Children.Add(figura);
        var nome = new TextBlock { Text = f.Nome, FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = Scuro, TextTrimming = TextTrimming.CharacterEllipsis,
                                   HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0), MaxWidth = lato };
        var aiuto = new TextBlock { Text = "Frecce: file prima e dopo · barra spaziatrice o clic per chiudere", FontSize = 13, Foreground = Grigio, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) };
        var pila = new StackPanel(); pila.Children.Add(posto); pila.Children.Add(nome); pila.Children.Add(aiuto);
        var bordo = new Border { Child = pila, CornerRadius = new CornerRadius(26), Padding = new Thickness(18), Margin = new Thickness(20), Background = new SolidColorBrush(Color.FromArgb(0xF4, 0xFF, 0xFF, 0xFF)),
                                 Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 30, ShadowDepth = 6, Opacity = 0.35 } };
        var w = new Window { WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = null, ShowInTaskbar = false, ResizeMode = ResizeMode.NoResize,
                             ShowActivated = false, Topmost = true, SizeToContent = SizeToContent.WidthAndHeight, Content = bordo, Cursor = Cursors.Hand };
        bool chiusa = false;
        w.SourceInitialized += (_, _) => Win32.NonAttivabile(w, true);
        w.Closed += (_, _) => chiusa = true;
        w.MouseLeftButtonUp += (_, _) => { if (ReferenceEquals(anteprima, w)) ChiudiAnteprima("clic"); else w.Close(); };
        void Centra() { w.Left = wa.Left + (wa.Width - w.ActualWidth) / 2; w.Top = wa.Top + (wa.Height - w.ActualHeight) / 2; }
        w.SizeChanged += (_, _) => Centra();
        w.Show(); Centra();
        // prima la figurina piccola (di solito c'e' gia'), poi quella grande appena e' pronta. Se Windows non le da' (succede:
        // disco occupato, file che non c'e' piu') la finestra resta com'e', con il nome e il segno: mai una finestra che non si vede.
        // E si richiedono a ogni barra spaziatrice: un fallimento di prima non vale per sempre
        var cosa = f.Tipo == "app" ? f.Apri : f.Percorso;
        var etichetta = Anteprime.Etichetta(f.Tipo, f.Percorso);
        bool grande = false, piccola = false;
        void Metti(ImageSource img) { if (chiusa) return; figura.Source = img; segno.Visibility = Visibility.Collapsed; }
        Icone.Chiedi(cosa, 72, img => { piccola = true; if (!grande) Metti(img); }, subito: true);
        Icone.Chiedi(cosa, 1024, img => { grande = true; Metti(img); }, subito: true,
                     mancata: () => Percorsi.Scrivi("anteprima: " + etichetta + ": Windows non ha dato la figura grande, " + (piccola ? "resta quella piccola" : "restano il nome e il segno")));
        return w;
    }

    /// <summary>Il puntatore sopra una riga: la riga si ingrandisce un poco (come le icone del Dock), cosi' si capisce dove si e'.</summary>
    static void Ingrandisci(Border b)
    {
        var scala = new ScaleTransform(1, 1);
        b.RenderTransformOrigin = new Point(0.5, 0.5);
        b.RenderTransform = scala;
        void Vai(double a, int ms)
        {
            var an = new DoubleAnimation(a, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            scala.BeginAnimation(ScaleTransform.ScaleXProperty, an);
            scala.BeginAnimation(ScaleTransform.ScaleYProperty, an);
        }
        b.MouseEnter += (_, _) => { Panel.SetZIndex(b, 1); Vai(1.035, 140); };
        b.MouseLeave += (_, _) => { Panel.SetZIndex(b, 0); Vai(1, 180); };
    }

    void ChiudiAnteprima(string? come = null)
    {
        var w = anteprima; anteprima = null; inAnteprima = null;
        SegnaRiga();
        if (w == null) return;
        TastieraDiNuovoAllaBarra();
        try { w.Close(); } catch (Exception e) { Percorsi.Scrivi("anteprima: chiusura: " + Registro.Errore(e)); }
        if (come != null) Percorsi.Scrivi("anteprima: chiusa (" + come + ")");
        AggiornaGancio();
        Ricalcola();
    }

    internal bool Aperto => aperto;

    /// <summary>Il papa' ha aperto una cosa del computer dalla lista (per metterla prima la prossima volta).</summary>
    internal event Action<string>? CosaAperta;

    // ---- le mail dell'elenco possono essere migliaia: le righe si creano a pezzi (le prime subito, le altre man mano che si
    // scorre verso il fondo, o che le frecce dell'anteprima ci arrivano). Cosi' l'elenco compare subito anche con tantissime mail.
    IReadOnlyList<MailTrovata> mailElenco = Array.Empty<MailTrovata>();
    int mailMesse;
    const int PezzoDiMail = 60;
    /// <summary>Crea le righe delle mail fino alla numero <paramref name="finoA"/> (se non ci sono gia'). true = ne ha aggiunte.</summary>
    bool AltreMail(int finoA)
    {
        finoA = Math.Min(finoA, mailElenco.Count);
        if (mailMesse >= finoA) return false;
        for (; mailMesse < finoA; mailMesse++) Elenco.Children.Add(Riga(mailElenco[mailMesse], mailMesse));
        return true;
    }
    /// <summary>Scorrendo si e' vicini al fondo delle righe gia' create: se ne aggiunge un altro pezzo.</summary>
    void AltreMailSeServe()
    {
        if (mailMesse >= mailElenco.Count) return;
        if (Scorri.VerticalOffset + Scorri.ViewportHeight >= Scorri.ExtentHeight - 600) AltreMail(mailMesse + PezzoDiMail);
    }

    internal void Mostra(IReadOnlyList<MailTrovata> mail, string cercata, Rect gatto)
    {
        Titolo.Text = $"Mail su \"{cercata}\"";
        Icona.Text = "✉";
        Sotto.Text = mail.Count == 1 ? "1 trovata" : $"{mail.Count.ToString("N0", Testo.It)} trovate · la più recente in alto";
        ChiudiAnteprima("la lista e' cambiata");
        Elenco.Children.Clear();
        mailDiRiga.Clear();
        // possono essere migliaia (deciso dall'utente: "vorrei le elencasse tutte"): le prime righe subito, le altre mentre si scorre
        mailElenco = mail; mailMesse = 0;
        AltreMail(PezzoDiMail);
        Piede.Text = "Clic per aprirla · barra spaziatrice: la leggi qui · 📎 apre l'allegato";
        Piede.Visibility = Visibility.Visible;
        Scorri.ScrollToTop();
        Posiziona(gatto);
    }

    /// <summary>Le cose trovate nel computer (file, cartelle, programmi), nella stessa lista di vetro.
    /// segna = mentre si scrive un appuntamento ("dentista domani alle 5"): la prima riga e' quella del calendario
    /// ("Segna nel calendario: dentista, domani alle 17") e un clic li' fa quello che fa Invio (segnaScelto).</summary>
    internal void MostraFile(IReadOnlyList<FileTrovato> cose, string capito, Rect gatto, string? segna = null, Action? segnaScelto = null)
    {
        Titolo.Text = capito.Trim().Length > 0 ? $"Risultati per \"{capito.Trim()}\"" : "Nel computer";
        Icona.Text = "🔍";
        Sotto.Text = cose.Count == 0 && segna != null ? "Un appuntamento da segnare" : (cose.Count == 1 ? "1 trovata" : $"{cose.Count} trovate") + " nel computer";
        // la lista si rifa' (anche a ogni lettera battuta, o quando arriva la risposta): l'anteprima aperta resta se la sua riga c'e' ancora
        if (inAnteprima is FileTrovato a && !cose.Any(c => c.Tipo == a.Tipo && string.Equals(c.Percorso, a.Percorso, StringComparison.OrdinalIgnoreCase)
                                                           && string.Equals(c.Apri, a.Apri, StringComparison.OrdinalIgnoreCase)))
            ChiudiAnteprima("la sua riga non c'e' piu'");
        Elenco.Children.Clear();
        mailElenco = Array.Empty<MailTrovata>(); mailMesse = 0;
        conRigaSegna = segna != null;
        if (segna != null) Elenco.Children.Add(RigaSegna(segna, segnaScelto));
        for (int i = 0; i < cose.Count; i++) Elenco.Children.Add(RigaFile(cose[i], i));
        rigaSegnata = null; SegnaRiga();      // (le righe sono nuove: se l'anteprima e' rimasta aperta, l'alone torna sulla sua)
        Piede.Text = cose.Count == 0 && segna != null ? "Premi Invio (o fai clic sulla riga) per segnarlo" : "Clic per aprire · barra spaziatrice: anteprima · tasto destro: cartella";
        Piede.Visibility = Visibility.Visible;
        Scorri.ScrollToTop();
        Posiziona(gatto);
    }
    bool conRigaSegna;      // in cima c'e' la riga del calendario: e' lei la prima (quella evidenziata), non il primo file

    /// <summary>Con un tasto acceso sotto la barra la parola scritta non trova niente: l'elenco resta, vuoto, e lo dice
    /// ("Niente tra i video") invece di sparire senza spiegazioni.</summary>
    internal void MostraNiente(string capito, string dove, Rect gatto)
    {
        Titolo.Text = $"Risultati per \"{capito.Trim()}\"";
        Icona.Text = "🔍";
        Sotto.Text = ("Niente " + dove).Trim();
        ChiudiAnteprima("la lista e' cambiata");
        Elenco.Children.Clear();
        mailElenco = Array.Empty<MailTrovata>(); mailMesse = 0;
        conRigaSegna = false;
        Piede.Visibility = Visibility.Collapsed;
        Scorri.ScrollToTop();
        Posiziona(gatto);
    }

    /// <summary>La riga "Segna nel calendario: ..." in cima ai risultati mentre si scrive un appuntamento.</summary>
    UIElement RigaSegna(string testo, Action? scelto)
    {
        var segno = new TextBlock { Text = "📅", FontSize = 24, Width = 36, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                                    Foreground = Blu, Margin = new Thickness(40, 0, 0, 0) };
        var righe = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
        righe.Children.Add(new TextBlock { Text = testo, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Scuro, TextWrapping = TextWrapping.Wrap });
        righe.Children.Add(new TextBlock { Text = "Premi Invio, oppure fai clic qui", FontSize = 13.5, Foreground = Grigio });
        var g = new DockPanel();
        DockPanel.SetDock(segno, Dock.Left); g.Children.Add(segno);
        g.Children.Add(righe);
        var b = new Border
        {
            Child = g, CornerRadius = new CornerRadius(20), Padding = new Thickness(10, 9, 14, 9), Margin = new Thickness(0, 0, 0, 8), Cursor = Cursors.Hand,
            Background = Brushes.White, BorderBrush = Blu, BorderThickness = new Thickness(2),
        };
        b.MouseLeftButtonUp += (_, _) => { chiudi.Stop(); chiudi.Start(); scelto?.Invoke(); };
        Ingrandisci(b);
        return b;
    }

    /// <summary>Il papa' ha scelto un appuntamento dalla lista (tasto Calendario): si mostra il calendario a quel giorno.</summary>
    internal event Action<Appuntamento>? AppuntamentoScelto;

    /// <summary>Gli appuntamenti trovati col tasto Calendario, nella stessa lista di vetro: prima quelli che devono ancora
    /// venire (dal piu' vicino), poi quelli passati. Un clic mostra il calendario a quel giorno.</summary>
    internal void MostraAppuntamenti(IReadOnlyList<Appuntamento> trovati, string cercato, Rect gatto)
    {
        Titolo.Text = cercato.Trim().Length > 0 ? $"Nel calendario: \"{cercato.Trim()}\"" : "Nel calendario";
        Icona.Text = "📅";
        Sotto.Text = trovati.Count == 1 ? "1 appuntamento" : $"{trovati.Count} appuntamenti · i prossimi in alto";
        ChiudiAnteprima("la lista e' cambiata");      // (gli appuntamenti non hanno un'anteprima: la riga sotto il puntatore si ricalcola in Posiziona)
        Elenco.Children.Clear();
        mailElenco = Array.Empty<MailTrovata>(); mailMesse = 0;
        for (int i = 0; i < trovati.Count; i++) Elenco.Children.Add(RigaAppuntamento(trovati[i], i));
        Piede.Text = "Clic su un appuntamento per vederlo nel calendario";
        Piede.Visibility = Visibility.Visible;
        Scorri.ScrollToTop();
        Posiziona(gatto);
    }

    /// <summary>Il numero rosso davanti a una riga: quello da dire o scrivere per aprirla ("la 2", "apri il 3").</summary>
    static TextBlock Numero(int i) => new()
    {
        // (le mail possono essere migliaia: con tre cifre e piu' il numero si stringe, la riga resta larga uguale)
        Text = (i + 1).ToString(), FontSize = i < 99 ? 20 : i < 999 ? 15 : i < 9999 ? 12 : 10, FontWeight = FontWeights.Bold, Foreground = Rosso, Width = 34,
        TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
    };

    UIElement RigaAppuntamento(Appuntamento a, int i)
    {
        bool prima = i == 0;
        var adesso = DateTime.Now;
        // la tessera con il giorno, come nelle righe delle mail
        var data = new StackPanel { Width = 48, VerticalAlignment = VerticalAlignment.Center };
        data.Children.Add(new TextBlock { Text = a.Inizio.Day.ToString(), FontSize = 22, FontWeight = FontWeights.Bold, Foreground = Scuro, HorizontalAlignment = HorizontalAlignment.Center });
        var mese = Testo.It.DateTimeFormat.GetAbbreviatedMonthName(a.Inizio.Month).TrimEnd('.').ToUpperInvariant() + (a.Inizio.Year != adesso.Year ? " " + (a.Inizio.Year % 100).ToString("00") : "");
        data.Children.Add(new TextBlock { Text = mese, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Rosso, HorizontalAlignment = HorizontalAlignment.Center });

        var testo = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        testo.Children.Add(new TextBlock { Text = Frasi.Maiuscola(a.Titolo), FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Scuro, TextTrimming = TextTrimming.CharacterEllipsis });
        var quando = Frasi.Maiuscola(Frasi.Quando(a.Inizio, adesso)) + (a.Inizio < adesso ? " · già passato" : "");
        // un impegno che si ripete sta in una riga sola (la prossima volta), e si dice come si ripete
        if (a.SiRipete is string siRipete) quando += " · si ripete " + siRipete;
        testo.Children.Add(new TextBlock { Text = quando, FontSize = 15, Foreground = Grigio, TextTrimming = TextTrimming.CharacterEllipsis });

        var g = new DockPanel { LastChildFill = true };
        var numero = Numero(i);
        DockPanel.SetDock(numero, Dock.Left); g.Children.Add(numero);
        DockPanel.SetDock(data, Dock.Left); g.Children.Add(data);
        g.Children.Add(testo);
        var b = new Border
        {
            Child = g, CornerRadius = new CornerRadius(20), Padding = new Thickness(10, 10, 14, 10), Margin = new Thickness(0, 0, 0, 8), Cursor = Cursors.Hand,
            Background = new SolidColorBrush(prima ? Colors.White : Color.FromArgb(0x8C, 0xFF, 0xFF, 0xFF)),
            BorderBrush = prima ? Blu : null, BorderThickness = new Thickness(prima ? 2 : 0),
        };
        b.MouseLeftButtonUp += (_, _) => { chiudi.Stop(); chiudi.Start(); AppuntamentoScelto?.Invoke(a); };
        b.MouseEnter += (_, _) => { if (!prima) b.Background = new SolidColorBrush(Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF)); };
        b.MouseLeave += (_, _) => { if (!prima) b.Background = new SolidColorBrush(Color.FromArgb(0x8C, 0xFF, 0xFF, 0xFF)); };
        Ingrandisci(b);
        return b;
    }

    UIElement RigaFile(FileTrovato f, int i)
    {
        var numero = new TextBlock { Text = (i + 1).ToString(), FontSize = 20, FontWeight = FontWeights.Bold, Foreground = Rosso, Width = 34,
                                     TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var testo = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
        testo.Children.Add(new TextBlock { Text = f.Nome, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Scuro, TextTrimming = TextTrimming.CharacterEllipsis });
        var sotto = f.Tipo switch { "app" => "Programma", "impostazione" => "Impostazione di Windows", "cartella" => "Cartella in " + f.Cartella, _ => f.Cartella };
        if (f.Data is DateTime d && f.Tipo == "file") sotto += " · " + d.ToLocalTime().ToString("d MMM yyyy", Testo.It);
        testo.Children.Add(new TextBlock { Text = sotto, FontSize = 13.5, Foreground = Grigio, TextTrimming = TextTrimming.CharacterEllipsis });
        // la figurina, come in Windows: icona del programma, anteprima della foto, icona del tipo di file, cartella
        var figura = new Image { Width = 36, Height = 36, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
        RenderOptions.SetBitmapScalingMode(figura, BitmapScalingMode.HighQuality);
        var segno = new TextBlock { Text = Segno(f.Tipo), FontSize = 24, Width = 36,
                                    TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = Grigio, Margin = new Thickness(6, 0, 0, 0) };
        var posto = new Grid(); posto.Children.Add(segno); posto.Children.Add(figura);
        Icone.Chiedi(f.Tipo == "app" ? f.Apri : f.Percorso, 72, img => { figura.Source = img; segno.Visibility = Visibility.Hidden; });
        var g = new DockPanel();
        DockPanel.SetDock(numero, Dock.Left); g.Children.Add(numero);
        DockPanel.SetDock(posto, Dock.Left); g.Children.Add(posto);
        g.Children.Add(testo);
        bool prima = i == 0 && !conRigaSegna;
        var b = new Border
        {
            Child = g, CornerRadius = new CornerRadius(20), Padding = new Thickness(10, 9, 14, 9), Margin = new Thickness(0, 0, 0, 8), Cursor = Cursors.Hand,
            Background = new SolidColorBrush(prima ? Colors.White : Color.FromArgb(0x8C, 0xFF, 0xFF, 0xFF)),
            BorderBrush = prima ? Blu : null, BorderThickness = new Thickness(prima ? 2 : 0), ToolTip = f.Percorso,
        };
        b.MouseLeftButtonUp += (_, _) => { chiudi.Stop(); chiudi.Start(); CercaComputer.Apri(f.Apri); CosaAperta?.Invoke(f.Percorso); };
        b.MouseRightButtonUp += (_, _) => { if (f.Tipo is "file" or "cartella") CercaComputer.MostraNellaCartella(f.Percorso); };
        b.MouseEnter += (_, _) => { if (!prima) b.Background = new SolidColorBrush(Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF)); };
        b.MouseLeave += (_, _) => { if (!prima) b.Background = new SolidColorBrush(Color.FromArgb(0x8C, 0xFF, 0xFF, 0xFF)); };
        Ingrandisci(b);
        b.Tag = f;      // da qui si riconosce la riga sotto il puntatore (RigaDi)
        return b;
    }

    void Posiziona(Rect gatto)
    {

        // accanto al gatto, dal lato con piu' spazio
        Contenitore.Measure(new Size(Width - 36, double.PositiveInfinity));
        var w = Width; var h = Contenitore.DesiredSize.Height + 36;
        var wa = SystemParameters.WorkArea;
        var spazioSx = gatto.Left - wa.Left; var spazioDx = wa.Right - gatto.Right;
        Left = spazioSx >= w - 10 || spazioSx >= spazioDx ? gatto.Left - w + 10 : gatto.Right - 10;
        Top = gatto.Top + gatto.Height / 2 - h / 2;
        if (messaDalPapa is Point mp) { Left = mp.X; Top = mp.Y; }     // l'ha spostata lui: resta dove l'ha messa
        Left = Math.Clamp(Left, wa.Left, Math.Max(wa.Left, wa.Right - w));
        Top = Math.Clamp(Top, wa.Top, Math.Max(wa.Top, wa.Bottom - h));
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
            var e = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.3 };
            var verso = Left < gatto.Left ? 40 : -40;
            Contenitore.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)));
            Scala.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.8, 1, TimeSpan.FromMilliseconds(400)) { EasingFunction = e });
            Scala.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.8, 1, TimeSpan.FromMilliseconds(400)) { EasingFunction = e });
            Sposta.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(verso, 0, TimeSpan.FromMilliseconds(400)) { EasingFunction = e });
        }
        chiudi.Stop(); chiudi.Start();
        // le righe sono nuove e il puntatore puo' essere fermo sopra: la riga sotto si ricalcola (MouseEnter non arriverebbe)
        AggiornaGancio(); RicalcolaDopo();
    }

    internal void Davanti()
    {
        if (aperto && IsVisible) Win32.PrimoPiano(this, true);
        // l'anteprima aperta resta sopra la lista (che e' appena tornata davanti a tutto)
        if (anteprima is Window sopra) try { Win32.PrimoPiano(sopra, true); } catch { }
    }

    internal void Nascondi()
    {
        eraNellaBarra = false;      // (la lista si chiude perche' il gatto si nasconde, o da sola: la tastiera non si sposta)
        ChiudiAnteprima("la lista si chiude");
        sottoIlPuntatore = null;
        if (!aperto) { AggiornaGancio(); return; }
        aperto = false; chiudi.Stop();
        AggiornaGancio();
        var a = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(220));
        a.Completed += (_, _) => { if (!aperto) Hide(); };
        Contenitore.BeginAnimation(OpacityProperty, a);
    }

    internal void ApriFile(string? file, bool mail) => Apri(file, mail);

    void Apri(string? file, bool mail)
    {
        chiudi.Stop(); chiudi.Start();
        try
        {
            if (file == null || !File.Exists(file)) { Percorsi.Scrivi($"lista mail: {(mail ? "mail" : "allegato")} non trovato"); return; }
            // la mail si apre con Thunderbird anche se il programma predefinito per le .eml e' un altro
            // "-file": apre solo quella mail in una finestra sua (senza, Thunderbird apre la finestra con tutta la posta)
            if (mail && Thunderbird() is string tb) Process.Start(new ProcessStartInfo(tb) { ArgumentList = { "-file", file }, UseShellExecute = false });
            else Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
        }
        catch (Exception e) { Percorsi.Scrivi("lista mail: apri: " + e.Message); }
    }

    static string? Thunderbird()
    {
        try
        {
            using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\thunderbird.exe");
            if (k?.GetValue(null) is string p && File.Exists(p.Trim('"'))) return p.Trim('"');
        }
        catch { }
        foreach (var dir in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) })
        {
            var p = Path.Combine(dir, "Mozilla Thunderbird", "thunderbird.exe");
            if (File.Exists(p)) return p;
        }
        return null;
    }

    static readonly SolidColorBrush Rosso = new(Color.FromRgb(0xFF, 0x3B, 0x30)), Blu = new(Color.FromRgb(0x3A, 0x86, 0xF7)),
                                    Scuro = new(Color.FromRgb(0x1C, 0x1C, 0x1E)), Grigio = new(Color.FromRgb(0x3A, 0x3A, 0x3C));

    UIElement Riga(MailTrovata m, int i)
    {
        bool prima = i == 0;
        var it = Testo.It.DateTimeFormat;
        var data = new StackPanel { Width = 48, VerticalAlignment = VerticalAlignment.Center };
        data.Children.Add(new TextBlock { Text = m.Data.Day.ToString(), FontSize = 22, FontWeight = FontWeights.Bold, Foreground = Scuro, HorizontalAlignment = HorizontalAlignment.Center });
        var sotto = it.GetAbbreviatedMonthName(m.Data.Month).TrimEnd('.').ToUpperInvariant() + (m.Data.Year != DateTime.Now.Year ? " " + (m.Data.Year % 100).ToString("00") : "");
        data.Children.Add(new TextBlock { Text = sotto, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Rosso, HorizontalAlignment = HorizontalAlignment.Center });

        var testo = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        testo.Children.Add(new TextBlock { Text = string.IsNullOrWhiteSpace(m.Mittente) ? "(senza mittente)" : m.Mittente, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Scuro, TextTrimming = TextTrimming.CharacterEllipsis });
        testo.Children.Add(new TextBlock { Text = string.IsNullOrWhiteSpace(m.Oggetto) ? "(senza oggetto)" : m.Oggetto, FontSize = 15, Foreground = Grigio, TextTrimming = TextTrimming.CharacterEllipsis });

        var g = new DockPanel { LastChildFill = true };
        // il numero della riga, come per le cose del computer: e' quello da dire o scrivere per aprirla ("la 2")
        var numero = Numero(i);
        DockPanel.SetDock(numero, Dock.Left); g.Children.Add(numero);
        DockPanel.SetDock(data, Dock.Left); g.Children.Add(data);
        if (m.Allegati.Count > 0)
        {
            var clip = new TextBlock { Text = "📎", FontSize = 18, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0),
                                       ToolTip = string.Join("\n", m.Allegati) };
            DockPanel.SetDock(clip, Dock.Right); g.Children.Add(clip);
        }
        g.Children.Add(testo);

        var b = new Border
        {
            Child = g, CornerRadius = new CornerRadius(20), Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 0, 8),
            Background = new SolidColorBrush(prima ? Colors.White : Color.FromArgb(0x8C, 0xFF, 0xFF, 0xFF)),
            BorderBrush = prima ? Blu : null, BorderThickness = new Thickness(prima ? 2 : 0),
        };
        // clic sulla mail: si apre in Thunderbird; clic sulla graffetta: si apre l'allegato
        b.Cursor = Cursors.Hand;
        b.MouseLeftButtonUp += (_, e) =>
        {
            if (e.OriginalSource is TextBlock { Text: "📎" }) return;
            Apri(m.SalvaMail?.Invoke(), mail: true);
        };
        if (g.Children.OfType<TextBlock>().FirstOrDefault(t => t.Text == "📎") is TextBlock graffetta)
        {
            graffetta.Cursor = Cursors.Hand;
            graffetta.MouseLeftButtonUp += (_, e) => { e.Handled = true; Apri(m.Allegato(), mail: false); };
        }
        b.MouseEnter += (_, _) => { if (!prima) b.Background = new SolidColorBrush(Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF)); };
        b.MouseLeave += (_, _) => { if (!prima) b.Background = new SolidColorBrush(Color.FromArgb(0x8C, 0xFF, 0xFF, 0xFF)); };
        Ingrandisci(b);
        // la riga ha un'anteprima (barra spaziatrice col puntatore sopra: la mail si legge li', senza aprire Thunderbird). Per il
        // resto della finestra una riga con anteprima e' una "cosa trovata": questa sta al posto della mail, che si ritrova da qui
        var posto = new FileTrovato("mail", m.Oggetto, "mail:" + i, "", m.Data, "");
        mailDiRiga[posto.Percorso] = m;
        b.Tag = posto;
        return b;
    }

    // ---------------------------------------------------------------- l'anteprima di una mail
    readonly Dictionary<string, MailTrovata> mailDiRiga = new();

    /// <summary>La mail da leggere senza aprirla: mittente, destinatario, data, oggetto e testo in una finestra grande. Comparendo
    /// non prende la tastiera (le frecce passano alla mail prima e dopo, la barra spaziatrice la chiude); il testo lungo si scorre
    /// con la rotella. In alto a destra il tasto "Apri" la apre in Thunderbird, e il testo si puo' evidenziare col mouse e copiare
    /// (chiesti dall'utente il 23 dicembre): per questo un clic sul testo NON la chiude piu' - la chiude un clic sul bordo bianco.
    /// La mail si legge dal file della posta in sola lettura, fuori dal filo della finestra: intanto si vedono gia' mittente e
    /// oggetto. Nel registro mai una parola della mail.</summary>
    Window FiguraMail(FileTrovato f)
    {
        mailDiRiga.TryGetValue(f.Percorso, out var m);
        var wa = SystemParameters.WorkArea;
        double largo = Math.Min(760, wa.Width * 0.6), alto = wa.Height * 0.8;
        // le scritte sono caselle di testo "mute" (senza bordo, non ci si scrive): cosi' si evidenziano col mouse e si copiano
        // con Ctrl+C o col tasto destro
        static TextBox Scritto(string testo, double grande, Brush colore, FontWeight? peso = null)
        {
            var t = new TextBox
            {
                Text = testo, IsReadOnly = true, IsReadOnlyCaretVisible = false, IsUndoEnabled = false, IsTabStop = false, FocusVisualStyle = null,
                BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(0), Margin = new Thickness(-2, 0, 0, 0),
                FontSize = grande, Foreground = colore, FontWeight = peso ?? FontWeights.Normal, TextWrapping = TextWrapping.Wrap,
                SelectionBrush = Blu, IsInactiveSelectionHighlightEnabled = true, Cursor = Cursors.IBeam,
            };
            var copia = new MenuItem { Header = "Copia" };
            copia.Click += (_, _) => { try { if (t.SelectionLength == 0) t.SelectAll(); t.Copy(); } catch (Exception e) { Percorsi.Scrivi("anteprima: mail: copia: " + e.GetType().Name); } };
            var tutto = new MenuItem { Header = "Seleziona tutto" };
            tutto.Click += (_, _) => { try { t.Focus(); t.SelectAll(); } catch { } };
            t.ContextMenu = new ContextMenu { Items = { copia, tutto } };
            return t;
        }
        (FrameworkElement Riga, TextBox Valore) Voce(string nome, string valore)
        {
            var etichetta = new TextBlock { Text = nome, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Grigio, Margin = new Thickness(0, 0, 6, 0) };
            var v = Scritto(valore, 15, Scuro);
            var p = new DockPanel { Margin = new Thickness(0, 2, 0, 0) };
            DockPanel.SetDock(etichetta, Dock.Left); p.Children.Add(etichetta); p.Children.Add(v);
            return (p, v);
        }
        var oggetto = Scritto(string.IsNullOrWhiteSpace(m?.Oggetto) ? "(senza oggetto)" : m!.Oggetto, 21, Scuro, FontWeights.Bold);
        var (rigaDa, da) = Voce("Da:", string.IsNullOrWhiteSpace(m?.Mittente) ? "(senza mittente)" : m!.Mittente);
        var (rigaA, a) = Voce("A:", ""); rigaA.Visibility = Visibility.Collapsed;
        var (rigaQuando, _) = Voce("Data:", m == null ? "" : m.Data.ToString("dddd d MMMM yyyy, HH:mm", Testo.It));
        var (rigaAllegati, _) = Voce("Allegati:", m == null ? "" : string.Join(", ", m.Allegati)); rigaAllegati.Visibility = m is { Allegati.Count: > 0 } ? Visibility.Visible : Visibility.Collapsed;
        var testa = new StackPanel(); testa.Children.Add(oggetto); testa.Children.Add(rigaDa); testa.Children.Add(rigaA); testa.Children.Add(rigaQuando); testa.Children.Add(rigaAllegati);
        // in alto a destra: "Apri" (la mail in Thunderbird, come il clic sulla sua riga)
        var apri = new Border
        {
            CornerRadius = new CornerRadius(15), Padding = new Thickness(20, 7, 20, 8), Margin = new Thickness(16, 0, 4, 0), Background = Blu, Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Top, ToolTip = "Apre questa mail in Thunderbird",
            Child = new TextBlock { Text = "Apri", FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White },
            Visibility = m?.SalvaMail != null ? Visibility.Visible : Visibility.Collapsed,
        };
        apri.MouseEnter += (_, _) => apri.Opacity = 0.85;
        apri.MouseLeave += (_, _) => apri.Opacity = 1;
        var cima = new Grid();
        cima.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); cima.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(testa, 0); Grid.SetColumn(apri, 1); cima.Children.Add(testa); cima.Children.Add(apri);
        // il testo: scorre da se' (rotella, o la sua barra a destra)
        var corpo = Scritto("Leggo la mail…", 16.5, Grigio);
        corpo.AcceptsReturn = true; corpo.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; corpo.Margin = new Thickness(-2, 12, 0, 0);
        TextBlock.SetLineHeight(corpo, 24);
        var riga = new Border { Height = 1, Background = new SolidColorBrush(Color.FromArgb(0x30, 0x00, 0x00, 0x00)), Margin = new Thickness(0, 12, 0, 0) };
        var aiuto = new TextBlock { Text = "Frecce: mail prima e dopo · barra spaziatrice per chiudere · il testo si può evidenziare e copiare", FontSize = 13, Foreground = Grigio,
                                    HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0) };
        var griglia = new Grid();
        griglia.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); griglia.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        griglia.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); griglia.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(cima, 0); Grid.SetRow(riga, 1); Grid.SetRow(corpo, 2); Grid.SetRow(aiuto, 3);
        griglia.Children.Add(cima); griglia.Children.Add(riga); griglia.Children.Add(corpo); griglia.Children.Add(aiuto);
        var bordo = new Border { Child = griglia, CornerRadius = new CornerRadius(26), Padding = new Thickness(26, 22, 22, 16), Margin = new Thickness(20), Background = new SolidColorBrush(Color.FromArgb(0xFA, 0xFF, 0xFF, 0xFF)),
                                 Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 30, ShadowDepth = 6, Opacity = 0.35 } };
        // larga sempre uguale; alta quanto serve al testo, fino a quasi tutto lo schermo (oltre, il testo scorre)
        var w = new Window { WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = null, ShowInTaskbar = false, ResizeMode = ResizeMode.NoResize,
                             ShowActivated = false, Topmost = true, Width = largo + 40, SizeToContent = SizeToContent.Height, MaxHeight = alto + 40, Content = bordo, Cursor = Cursors.Hand };
        bool chiusa = false;
        // (comparendo non prende la tastiera; un clic dentro si' - serve per evidenziare il testo - e allora, se la tastiera era
        // nella barra del gatto, quando l'anteprima si chiude gliela si rida')
        w.SourceInitialized += (_, _) => Win32.NonAttivabile(w, false);
        w.Activated += (_, _) => { if (ReferenceEquals(anteprima, w) && barraPrimaDellAnteprima) eraNellaBarra = true; };
        w.Closed += (_, _) => chiusa = true;
        void Chiudi(string come) { if (ReferenceEquals(anteprima, w)) ChiudiAnteprima(come); else w.Close(); }
        apri.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            Percorsi.Scrivi("anteprima: mail: aperta col tasto Apri");
            Chiudi("tasto Apri");
            Apri(m?.SalvaMail?.Invoke(), mail: true);
        };
        // un clic sul bordo bianco la chiude (come la figura grande); sul testo no (li' si evidenzia), e nemmeno sulla barra di
        // scorrimento o sul menu del tasto destro
        w.MouseLeftButtonUp += (_, e) =>
        {
            for (var x = e.OriginalSource as DependencyObject; x != null; x = x is Visual ? VisualTreeHelper.GetParent(x) : LogicalTreeHelper.GetParent(x))
                if (x is System.Windows.Controls.Primitives.ScrollBar or System.Windows.Controls.Primitives.TextBoxBase or MenuItem or System.Windows.Controls.ContextMenu) return;
            Chiudi("clic");
        };
        // (di solito barra spaziatrice ed Esc li prende il gancio della tastiera; questo vale se la finestra ha la tastiera e il gancio no)
        w.PreviewKeyDown += (_, e) => { if (e.Key is Key.Escape or Key.Space) { e.Handled = true; Chiudi(e.Key == Key.Escape ? "Esc" : "barra spaziatrice"); } };
        void Centra() { w.Left = wa.Left + (wa.Width - w.ActualWidth) / 2; w.Top = wa.Top + Math.Max(0, (wa.Height - w.ActualHeight) / 2); }
        w.SizeChanged += (_, _) => Centra();

        const string NonSiLegge = "Questa mail non si riesce a leggere qui: premi «Apri» qui sopra per aprirla.";
        void Metti(MailLetta? letta)
        {
            if (letta == null || string.IsNullOrWhiteSpace(letta.Testo))
            {
                corpo.Text = letta == null ? NonSiLegge : "(Questa mail non ha un testo da leggere: premi «Apri» qui sopra per aprirla.)";
                corpo.Foreground = Grigio;
                Percorsi.Scrivi("anteprima: mail: " + (letta == null ? "non si e' riusciti a leggerla" : "senza testo"));
            }
            else { corpo.Text = letta.Testo; corpo.Foreground = Scuro; }
            if (letta == null) return;
            if (!string.IsNullOrWhiteSpace(letta.Da)) da.Text = letta.Da;
            if (!string.IsNullOrWhiteSpace(letta.A)) { a.Text = letta.A; rigaA.Visibility = Visibility.Visible; }
            if (!string.IsNullOrWhiteSpace(letta.Oggetto)) oggetto.Text = letta.Oggetto;
        }
        // la mail si legge fuori dal filo della finestra (il file della posta puo' essere grosso o su un disco lento). Di solito
        // e' questione di un attimo: la si aspetta un decimo di secondo, cosi' la finestra compare gia' piena e della misura giusta;
        // se tarda, la finestra compare lo stesso con mittente e oggetto, e il testo arriva appena c'e'
        if (m?.Leggi is not { } leggi) { Metti(null); w.Show(); Centra(); return w; }
        var lettura = Task.Run(() => { try { return leggi(); } catch (Exception e) { Percorsi.Scrivi("anteprima: mail: " + e.GetType().Name); return null; } });
        bool subito = false;
        try { subito = lettura.Wait(120); } catch { }
        if (subito) Metti(lettura.Result);
        w.Show(); Centra();
        if (!subito)
            lettura.ContinueWith(t => w.Dispatcher.BeginInvoke(() => { if (!chiusa) Metti(t.Result); }));
        return w;
    }
}
