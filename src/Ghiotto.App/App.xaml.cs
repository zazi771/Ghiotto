using System.Windows;
using System.Windows.Threading;

namespace Ghiotto.App;

public partial class App : Application
{
    Mutex? unico; Controllo? c;
    const string Segnale = "Ghiotto-mostrati";

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        unico = new Mutex(true, "Ghiotto-un-solo-gatto", out var primo);
        if (!primo)
        {   // gia' aperto: aperto di nuovo con l'icona -> il gatto gia' acceso deve comparire
            try { if (EventWaitHandle.TryOpenExisting(Segnale, out var s)) s.Set(); } catch { }
            Shutdown(); return;
        }
        DispatcherUnhandledException += (_, ev) => { Percorsi.Scrivi("ERRORE: " + ev.Exception); ev.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, ev) => Percorsi.Scrivi("ERRORE GRAVE: " + ev.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, ev) => { Percorsi.Scrivi("ERRORE task: " + ev.Exception); ev.SetObserved(); };
        bool dallIcona = !e.Args.Contains(Avvio.Argomento);
        try
        {
            c = new Controllo(); c.Avvia(mostra: dallIcona);
            var segnale = new EventWaitHandle(false, EventResetMode.AutoReset, Segnale);
            new Thread(() => { while (segnale.WaitOne()) Dispatcher.BeginInvoke(() => c?.MostraGatto()); }) { IsBackground = true }.Start();
        }
        catch (Exception ex)
        {
            Percorsi.Scrivi("avvio fallito: " + ex);
            MessageBox.Show("Ghiotto non è riuscito a partire.\n\n" + ex.Message + "\n\nDettagli in: " + Percorsi.Log, "Ghiotto", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { c?.Dispose(); } catch { }
        unico?.Dispose();
        base.OnExit(e);
    }
}
