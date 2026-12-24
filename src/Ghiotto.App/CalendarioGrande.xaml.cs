using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Ghiotto.Core;

namespace Ghiotto.App;

/// <summary>Calendario grande in stile Google: mese intero, clic su un giorno per vedere/aggiungere/cancellare.</summary>
public partial class CalendarioGrande : Window
{
    readonly Archivio arch; readonly Impostazioni imp;
    DateOnly mese, scelto;
    internal event Action? Cambiato;

    internal CalendarioGrande(Archivio a, Impostazioni i)
    {
        InitializeComponent();
        arch = a; imp = i;
        var oggi = DateOnly.FromDateTime(DateTime.Now);
        mese = new DateOnly(oggi.Year, oggi.Month, 1); scelto = oggi;
        var it = Testo.It.DateTimeFormat;
        foreach (var d in new[] { 1, 2, 3, 4, 5, 6, 0 })
            Intestazione.Children.Add(new TextBlock { Text = it.GetAbbreviatedDayName((DayOfWeek)d).TrimEnd('.').ToUpperInvariant(), FontSize = 14,
                                                      Foreground = Brushes.Gray, Margin = new Thickness(8, 0, 0, 0) });
        for (int h = 7; h <= 21; h++) foreach (var m in new[] { 0, 30 }) NuovaOra.Items.Add($"{h:00}:{m:00}");
        NuovaOra.Text = "10:00";
        Oggi.Click += (_, _) => { mese = new DateOnly(oggi.Year, oggi.Month, 1); scelto = DateOnly.FromDateTime(DateTime.Now); Disegna(); };
        Prima.Click += (_, _) => { mese = mese.AddMonths(-1); Disegna(); };
        Dopo.Click += (_, _) => { mese = mese.AddMonths(1); Disegna(); };
        Aggiungi.Click += (_, _) => AggiungiNuovo();
        NuovoTitolo.KeyDown += (_, e) => { if (e.Key == Key.Enter) AggiungiNuovo(); };
        PreviewMouseWheel += (_, e) => { if (e.OriginalSource is DependencyObject d && IsInGriglia(d)) { mese = mese.AddMonths(e.Delta < 0 ? 1 : -1); Disegna(); e.Handled = true; } };
        Disegna();
    }

    bool IsInGriglia(DependencyObject d) { while (d != null) { if (d == Griglia) return true; d = VisualTreeHelper.GetParent(d); } return false; }

    internal void Disegna()
    {
        var it = Testo.It.DateTimeFormat;
        Mese.Text = Frasi.Maiuscola(it.GetMonthName(mese.Month)) + " " + mese.Year;
        Griglia.Children.Clear();
        int off = ((int)mese.DayOfWeek + 6) % 7;
        var inizio = mese.AddDays(-off);
        var tutti = arch.Tra(inizio.ToDateTime(TimeOnly.MinValue), inizio.AddDays(42).ToDateTime(TimeOnly.MinValue));
        var oggi = DateOnly.FromDateTime(DateTime.Now);
        for (int k = 0; k < 42; k++)
        {
            var g = inizio.AddDays(k);
            var app = tutti.Where(a => DateOnly.FromDateTime(a.Inizio) == g).OrderBy(a => a.Inizio).ToList();
            var sp = new StackPanel();
            var num = new TextBlock { Text = g.Day.ToString(), FontSize = 17, Margin = new Thickness(2, 0, 0, 2), FontWeight = g == oggi ? FontWeights.Bold : FontWeights.Normal,
                                      Foreground = g == oggi ? Brushes.White : g.Month == mese.Month ? Brushes.Black : Brushes.LightGray };
            sp.Children.Add(g == oggi ? new Border { Child = num, Background = new SolidColorBrush(Color.FromRgb(0x1A, 0x73, 0xE8)), CornerRadius = new CornerRadius(12),
                                                     Padding = new Thickness(6, 0, 6, 0), HorizontalAlignment = HorizontalAlignment.Left } : num);
            foreach (var a in app.Take(3))
                sp.Children.Add(new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(0xE8, 0xF0, 0xFE)), CornerRadius = new CornerRadius(5), Margin = new Thickness(0, 2, 2, 0), Padding = new Thickness(4, 1, 4, 1),
                    Child = new TextBlock { Text = $"{a.Inizio:HH:mm} {a.Titolo}", FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis,
                                            // gia' passato: barrato e grigio
                                            TextDecorations = a.Inizio < DateTime.Now ? TextDecorations.Strikethrough : null,
                                            Foreground = new SolidColorBrush(a.Inizio < DateTime.Now ? Color.FromRgb(0x80, 0x86, 0x90) : Color.FromRgb(0x17, 0x4E, 0xA6)) }
                });
            if (app.Count > 3) sp.Children.Add(new TextBlock { Text = $"altri {app.Count - 3}", FontSize = 13, Foreground = Brushes.Gray, Margin = new Thickness(4, 1, 0, 0) });
            var cella = new Border
            {
                Child = sp, BorderThickness = new Thickness(0.5), BorderBrush = new SolidColorBrush(Color.FromRgb(0xDA, 0xDC, 0xE0)), Padding = new Thickness(4),
                Background = g == scelto ? new SolidColorBrush(Color.FromRgb(0xF1, 0xF3, 0xF4)) : Brushes.White, Cursor = Cursors.Hand,
            };
            cella.MouseLeftButtonUp += (_, _) => { scelto = g; if (g.Month != mese.Month) mese = new DateOnly(g.Year, g.Month, 1); Disegna(); };
            Griglia.Children.Add(cella);
        }
        DisegnaGiorno();
    }

    void DisegnaGiorno()
    {
        var it = Testo.It.DateTimeFormat;
        GiornoScelto.Text = $"{Frasi.Maiuscola(it.GetDayName(scelto.DayOfWeek))} {scelto.Day} {it.GetMonthName(scelto.Month)}";
        ListaGiorno.Children.Clear();
        var app = arch.DelGiorno(scelto);
        if (app.Count == 0) ListaGiorno.Children.Add(new TextBlock { Text = "Nessun impegno.", Foreground = Brushes.Gray });
        foreach (var a in app)
        {
            var riga = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var canc = new Button { Content = "Cancella", Style = (Style)FindResource("BottoneRosso"), FontSize = 14, Padding = new Thickness(12, 4, 12, 4) };
            // un impegno che si ripete (e si ripete ancora dopo questa volta): "Solo questo o tutte le volte?", come a voce
            var serie = arch.SerieDi(a);
            canc.Click += (_, _) =>
            {
                if (serie != null)
                {
                    var tutte = ChiediSoloOTutte($"«{a.Titolo}» delle {a.Inizio:HH:mm} si ripete {serie.Regola.Detta()}.\nCancello solo questo o tutte le volte?");
                    if (tutte == null) return;
                    if (tutte == true) arch.CancellaSerieDa(serie.Id, a.GiornoSerie ?? DateOnly.FromDateTime(a.Inizio));
                    else { a.Cancellato = true; a.Modificato = DateTime.Now; arch.Salva(a); }
                    Cambiato?.Invoke(); Disegna();
                    return;
                }
                if (MessageBox.Show(this, $"Cancello «{a.Titolo}» delle {a.Inizio:HH:mm}?", "Ghiotto", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                a.Cancellato = true; a.Modificato = DateTime.Now; arch.Salva(a); Cambiato?.Invoke(); Disegna();
            };
            DockPanel.SetDock(canc, Dock.Right); riga.Children.Add(canc);
            var testo = new StackPanel();
            bool passato = a.Inizio < DateTime.Now;
            var barra = passato ? TextDecorations.Strikethrough : null;
            testo.Children.Add(new TextBlock { Text = a.Inizio.ToString("HH:mm"), FontWeight = FontWeights.SemiBold, TextDecorations = barra, Foreground = passato ? Brushes.Gray : Brushes.Black });
            testo.Children.Add(new TextBlock { Text = a.Titolo, TextWrapping = TextWrapping.Wrap, TextDecorations = barra, Foreground = passato ? Brushes.Gray : Brushes.Black });
            if (a.Fonte != "locale") testo.Children.Add(new TextBlock { Text = a.Fonte == "google" ? "da Google" : a.Fonte == "thunderbird" ? "da Thunderbird" : "da Outlook", FontSize = 13, Foreground = Brushes.Gray });
            if (serie != null) testo.Children.Add(new TextBlock { Text = "Si ripete " + serie.Regola.Detta(), FontSize = 13, Foreground = Brushes.Gray });
            riga.Children.Add(testo);
            ListaGiorno.Children.Add(riga);
        }
    }

    /// <summary>"Solo questo o tutte le volte?" con tre bottoni grandi: true = tutte le volte (da quel giorno in poi), false = solo
    /// questo, null = lascia stare (anche chiudendo la finestra).</summary>
    bool? ChiediSoloOTutte(string testo)
    {
        bool? scelta = null;
        var finestra = new Window
        {
            Owner = this, Title = "Ghiotto", SizeToContent = SizeToContent.WidthAndHeight, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
        };
        var pannello = new StackPanel { Margin = new Thickness(24) };
        pannello.Children.Add(new TextBlock { Text = testo, FontSize = 18, TextWrapping = TextWrapping.Wrap, MaxWidth = 440, Margin = new Thickness(0, 0, 0, 18) });
        Button Bottone(string scritta, bool? vale)
        {
            var b = new Button { Content = scritta, FontSize = 16, Padding = new Thickness(16, 8, 16, 8), Margin = new Thickness(0, 0, 0, 8) };
            b.Click += (_, _) => { scelta = vale; finestra.Close(); };
            return b;
        }
        pannello.Children.Add(Bottone("Solo questo", false));
        pannello.Children.Add(Bottone("Tutte le volte, da questo giorno in poi", true));
        pannello.Children.Add(Bottone("Lascia stare", null));
        finestra.Content = pannello;
        finestra.ShowDialog();
        return scelta;
    }

    void AggiungiNuovo()
    {
        var t = NuovoTitolo.Text.Trim();
        if (t.Length == 0) { NuovoTitolo.Focus(); return; }
        if (!TimeOnly.TryParse(NuovaOra.Text.Replace('.', ':'), out var ora)) { MessageBox.Show(this, "Scrivi l'ora così: 10:30", "Ghiotto"); return; }
        arch.Salva(new Appuntamento { Titolo = t, Inizio = scelto.ToDateTime(ora), PreavvisoMin = imp.PreavvisoMin });
        NuovoTitolo.Clear(); Cambiato?.Invoke(); Disegna();
    }
}
