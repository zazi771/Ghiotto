using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Ghiotto.Core;

namespace Ghiotto.App;

/// <summary>Pannello di vetro accanto a Ghiotto (tasto destro): tutte le impostazioni, grandi e chiare.</summary>
public partial class PannelloImpostazioni : Window
{
    readonly Impostazioni imp;
    internal event Action? NascondiGatto, CalendarioGrande, Prova, PostaCambiata;
    internal event Func<string, Task<string>>? CollegaCalendario;   // "google" | "microsoft" -> messaggio
    internal Func<string, bool>? HaChiave;                          // c'e' la chiave per il collegamento completo?
    internal Func<string, Task<string>>? CollegaConLink;            // link iCal incollato -> messaggio
    internal Func<string>? ScollegaConLink;
    static readonly string[] Ore = { "07:00", "08:00", "09:00", "10:00" };
    bool restaAperto, chiudendo;   // mentre si collega un calendario il browser prende il fuoco: non chiudere
    internal event Action<double>? Grandezza_;
    static readonly (string testo, int min)[] Tempi = { ("15 min", 15), ("30 min", 30), ("1 ora", 60), ("2 ore", 120) };
    static readonly (string testo, double scala)[] Misure = { ("Piccolo", 0.75), ("Medio", 1.0), ("Grande", 1.4) };

    internal PannelloImpostazioni(Impostazioni i, string statoCalendari, string statoPosta)
    {
        InitializeComponent();
        Vetro.AngoliTondi(Forma, 40);
        imp = i;
        Segmenti(Preavviso, Tempi.Select(t => t.testo).ToArray(), Array.FindIndex(Tempi, t => t.min == imp.PreavvisoMin),
                 k => { imp.PreavvisoMin = Tempi[k].min; imp.Salva(); });
        var vicina = Misure.Select((m, k) => (k, d: Math.Abs(m.scala - imp.Scala))).OrderBy(x => x.d).First().k;
        Segmenti(Grandezza, Misure.Select(m => m.testo).ToArray(), vicina,
                 k => { Grandezza_?.Invoke(Misure[k].scala); imp.Salva(); });

        MaxHeight = SystemParameters.WorkArea.Height - 16;   // su schermi bassi si scorre, niente resta tagliato fuori
        WhatsApp.IsChecked = imp.WhatsAppAttivo;
        WaDettagli.Visibility = imp.WhatsAppAttivo ? Visibility.Visible : Visibility.Collapsed;
        WhatsApp.Click += (_, _) =>
        {
            imp.WhatsAppAttivo = WhatsApp.IsChecked == true; imp.Salva();
            WaDettagli.Visibility = imp.WhatsAppAttivo ? Visibility.Visible : Visibility.Collapsed;
            if (imp.WhatsAppAttivo && string.IsNullOrWhiteSpace(WaNumero.Text)) WaNumero.Focus();
        };
        var ore = Ore.Contains(imp.WhatsAppOra) ? Ore : Ore.Append(imp.WhatsAppOra).OrderBy(x => x).ToArray();
        Segmenti(WaOra, ore.Select(o => o.TrimStart('0')).ToArray(), Array.IndexOf(ore, imp.WhatsAppOra),
                 k => { imp.WhatsAppOra = ore[k]; imp.Salva(); });
        WaNumero.Text = imp.WhatsAppNumero;
        WaSegnaposto.Visibility = WaNumero.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        WaNumero.TextChanged += (_, _) => WaSegnaposto.Visibility = WaNumero.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        WaNumero.LostFocus += (_, _) => { imp.WhatsAppNumero = WaNumero.Text.Trim(); imp.Salva(); };
        WaProva.Click += (_, _) => { imp.WhatsAppNumero = WaNumero.Text.Trim(); imp.Salva(); Prova?.Invoke(); };

        StatoCalendari.Text = statoCalendari;
        Google.Click += async (_, _) => await Collega("google");
        Microsoft.Click += async (_, _) => await Collega("microsoft");
        ScollegaLink.Visibility = imp.CalendariLink.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ScollegaLink.Click += (_, _) =>
        {
            if (ScollegaConLink != null) StatoCalendari.Text = ScollegaConLink();
            ScollegaLink.Visibility = Visibility.Collapsed;
        };
        Link.TextChanged += (_, _) => LinkSegnaposto.Visibility = Link.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ApriPagina.Click += (_, _) =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo((string)ApriPagina.Tag) { UseShellExecute = true }); }
            catch (Exception e) { StatoCalendari.Text = "Non riesco ad aprire il browser: " + e.Message; }
        };
        CollegaLink.Click += async (_, _) =>
        {
            if (CollegaConLink == null || Link.Text.Trim().Length == 0) { Link.Focus(); return; }
            CollegaLink.IsEnabled = false;
            StatoCalendari.Text = "Controllo il link…";
            try
            {
                StatoCalendari.Text = await CollegaConLink(Link.Text);
                if (imp.CalendariLink.Count > 0 && StatoCalendari.Text.StartsWith("Fatto"))
                {
                    Link.Text = ""; Guida.Visibility = Visibility.Collapsed; ScollegaLink.Visibility = Visibility.Visible;
                }
            }
            catch (Exception e) { StatoCalendari.Text = "Non sono riuscito a collegarlo: " + e.Message; }
            finally { CollegaLink.IsEnabled = true; }
        };
        Posta.IsChecked = imp.LeggiMail;
        if (!string.IsNullOrWhiteSpace(statoPosta)) StatoPosta.Text = statoPosta;
        Posta.Click += (_, _) => { imp.LeggiMail = Posta.IsChecked == true; imp.Salva(); PostaCambiata?.Invoke(); };
        AvvioAuto.IsChecked = imp.AvvioAutomatico;
        AvvioAuto.Click += (_, _) => { imp.AvvioAutomatico = AvvioAuto.IsChecked == true; imp.Salva(); Avvio.Imposta(imp.AvvioAutomatico); };

        Calendario.Click += (_, _) => { CalendarioGrande?.Invoke(); Close(); };
        Nascondi.Click += (_, _) => { NascondiGatto?.Invoke(); Close(); };
        Chiudi.Click += (_, _) => Close();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        // clic fuori: si chiude (una volta sola: chiudendo, Windows manda di nuovo "disattivato" e Close() darebbe errore)
        Closing += (_, _) => chiudendo = true;
        // con la guida aperta si va nel browser a copiare il link: il pannello resta li' ad aspettare
        Deactivated += (_, _) => { if (IsLoaded && !restaAperto && !chiudendo && Guida.Visibility != Visibility.Visible) { chiudendo = true; Dispatcher.BeginInvoke(new Action(Close)); } };
        Closing += (_, _) => { imp.WhatsAppNumero = WaNumero.Text.Trim(); imp.Salva(); };
    }

    /// <summary>Senza chiave: la guida per copiare il link del calendario (niente account sviluppatore, niente chiavi).</summary>
    void MostraGuida(string quale)
    {
        bool g = quale == "google";
        GuidaTitolo.Text = g ? "Collegare Google Calendar" : "Collegare il calendario di Outlook";
        Passo1.Text = g ? "1. Premi qui sotto: si apre Google Calendar. A sinistra, sotto «Impostazioni dei miei calendari», clicca sul tuo nome."
                        : "1. Premi qui sotto: si aprono le impostazioni di Outlook. Sotto «Pubblica un calendario» scegli «Calendario» e «Può visualizzare tutti i dettagli», poi premi «Pubblica».";
        ApriPagina.Content = g ? "Apri Google Calendar" : "Apri Outlook";
        ApriPagina.Tag = g ? "https://calendar.google.com/calendar/r/settings" : "https://outlook.live.com/calendar/0/options/calendar/SharedCalendars";
        Passo2.Text = g ? "2. Scendi fino a «Indirizzo segreto in formato iCal» e premi il tasto per copiarlo."
                        : "2. Compare un link ICS: cliccaci sopra e scegli «Copia link».";
        Guida.Visibility = Visibility.Visible;
        Link.Text = "";
        Dispatcher.BeginInvoke(() => Guida.BringIntoView(), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    async Task Collega(string quale)
    {
        if (HaChiave?.Invoke(quale) != true) { MostraGuida(quale); return; }
        if (CollegaCalendario == null) return;
        restaAperto = true; Google.IsEnabled = Microsoft.IsEnabled = false;
        StatoCalendari.Text = "Si apre il browser: accedi e consenti l'accesso al calendario…";
        try { StatoCalendari.Text = await CollegaCalendario(quale); }
        catch (Exception e) { StatoCalendari.Text = "Non sono riuscito a collegarmi: " + e.Message; }
        finally { Google.IsEnabled = Microsoft.IsEnabled = true; restaAperto = false; Activate(); }
    }

    /// <summary>Si apre accanto al gatto (a sinistra se c'e' spazio), con lo sfondo sfocato dietro.</summary>
    internal void MostraAccanto(Rect gatto)
    {
        Contenitore.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var w = Width; var h = Math.Max(300, Contenitore.DesiredSize.Height + 36);
        var wa = SystemParameters.WorkArea;
        Left = gatto.Left - w + 10 >= wa.Left ? gatto.Left - w + 10 : gatto.Right - 10;
        Top = gatto.Bottom - h;
        Left = Math.Clamp(Left, wa.Left, Math.Max(wa.Left, wa.Right - w)); Top = Math.Clamp(Top, wa.Top, Math.Max(wa.Top, wa.Bottom - h));
        var dpi = VisualTreeHelper.GetDpi(Application.Current.MainWindow ?? this);
        var img = Vetro.Cattura(new Rect(Left + 18, Top + 18, Math.Max(1, w - 36), Math.Max(1, h - 36)), dpi.DpiScaleX, dpi.DpiScaleY);
        Sfondo.Background = img == null ? null : new ImageBrush(img) { Stretch = Stretch.UniformToFill };
        Show(); Activate();
    }

    static void Segmenti(UniformGrid g, string[] voci, int scelto, Action<int> cambia)
    {
        var bordi = new List<Border>();
        void Evidenzia(int k)
        {
            for (int j = 0; j < bordi.Count; j++)
            {
                var on = j == k;
                bordi[j].Background = on ? Brushes.White : Brushes.Transparent;
                bordi[j].Effect = on ? new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 6, ShadowDepth = 1, Opacity = 0.18 } : null;
                ((TextBlock)bordi[j].Child).FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
            }
        }
        for (int k = 0; k < voci.Length; k++)
        {
            var kk = k;
            var b = new Border { CornerRadius = new CornerRadius(11), Padding = new Thickness(4, 9, 4, 9), Cursor = Cursors.Hand,
                                 Child = new TextBlock { Text = voci[k], FontSize = 17, HorizontalAlignment = HorizontalAlignment.Center } };
            b.MouseLeftButtonUp += (_, _) => { Evidenzia(kk); cambia(kk); };
            bordi.Add(b); g.Children.Add(b);
        }
        Evidenzia(scelto);
    }
}
