using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace Ghiotto.Core;

/// <summary>
/// Un pensiero alla volta. Il cervello (<see cref="Cervello"/>) quando cerca nel computer o nella posta puo' metterci
/// un paio di secondi: nell'app quel lavoro gira su un altro filo, cosi' la finestra non si blocca, e qui si tiene l'ordine:
///  - mai due pensieri insieme (il cervello non e' fatto per due fili);
///  - mentre un pensiero gira, tutto quello che arriva e ha bisogno del cervello (una frase sentita, un clic, il timer...)
///    si mette in fila e riparte NELL'ORDINE D'ARRIVO appena il pensiero e' finito: prima continua chi stava pensando
///    (fino alla sua prima vera attesa: di solito ha gia' cominciato a rispondere), poi gli altri.
///    E' quello che succedeva quando la finestra restava bloccata, senza bloccarla;
///  - niente attese ferme: nessuno aspetta nessuno tenendo occupato un filo, quindi niente stalli.
/// Nelle prove (e dovunque non sia chiesto altro) il pensiero gira subito sul filo di chi chiama, come prima.
/// </summary>
public sealed class Pensatoio
{
    readonly object chiave = new();
    readonly Queue<Action> fila = new();
    bool occupato;
    TaskCompletionSource? fermo;

    /// <summary>I pensieri girano su un altro filo (l'app). Falso: subito, sul filo di chi chiama (le prove, il simulatore).</summary>
    public bool Fuori { get; set; }

    /// <summary>Come si torna sul filo di chi ha chiamato quando il pensiero e' finito (nell'app: il filo della finestra).
    /// Se manca si usa il contesto (SynchronizationContext) di chi ha chiamato; se manca anche quello il pensiero gira in linea.</summary>
    public Action<Action>? Rientro { get; set; }

    /// <summary>Un pensiero sta girando su un altro filo: il cervello non si tocca.</summary>
    public bool Occupato { get { lock (chiave) return occupato; } }

    /// <summary>Se un pensiero sta girando, mette da parte <paramref name="dopo"/> (ripartira' al suo turno) e dice vero.
    /// Se no dice falso e non fa niente: chi chiama va avanti subito.</summary>
    public bool Rimanda(Action dopo)
    {
        lock (chiave)
        {
            if (!occupato) return false;
            fila.Enqueue(dopo);
            return true;
        }
    }

    /// <summary>Da aspettare (await) prima di toccare il cervello: passa subito se nessun pensiero gira, altrimenti al proprio turno.</summary>
    public AttesaLibero Libero() => new(this);

    /// <summary>Un pensiero: <paramref name="lavoro"/> gira (su un altro filo se <see cref="Fuori"/>) e chi aspetta (await)
    /// riparte sul suo filo con il risultato, prima di chiunque si sia messo in fila nel frattempo.
    /// Parte quando lo si aspetta; se un altro pensiero sta girando, parte al suo turno.</summary>
    public Pensiero<T> Pensa<T>(Func<T> lavoro) => new(this, lavoro);

    /// <summary>Finisce quando nessun pensiero gira e la fila e' vuota (per le prove).</summary>
    public Task Fermo()
    {
        lock (chiave)
        {
            if (!occupato && fila.Count == 0) return Task.CompletedTask;
            return (fermo ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
        }
    }

    void Comincia() { lock (chiave) occupato = true; }

    /// <summary>Il pensiero e' finito e siamo di nuovo sul filo di chi l'aveva chiesto.</summary>
    void Finisce(Action chiPensava)
    {
        lock (chiave) occupato = false;
        try { chiPensava(); }
        finally { Scola(); }
    }

    /// <summary>Fa ripartire, in ordine, quelli in fila; si ferma se uno di loro comincia un altro pensiero (gli altri aspettano quello).</summary>
    void Scola()
    {
        while (true)
        {
            Action prossimo;
            TaskCompletionSource? avvisa = null;
            lock (chiave)
            {
                if (occupato) return;
                if (fila.Count == 0) { avvisa = fermo; fermo = null; prossimo = null!; }
                else prossimo = fila.Dequeue();
            }
            if (prossimo == null) { avvisa?.TrySetResult(); return; }
            try { prossimo(); }
            catch { Scola(); throw; }       // uno che si rompe non lascia fermi quelli dietro
        }
    }

    /// <summary>L'attesa del proprio turno (vedi <see cref="Libero"/>).</summary>
    public readonly struct AttesaLibero : INotifyCompletion
    {
        readonly Pensatoio p;
        internal AttesaLibero(Pensatoio p) => this.p = p;
        public AttesaLibero GetAwaiter() => this;
        public bool IsCompleted => !p.Occupato;
        public void OnCompleted(Action continua) { if (!p.Rimanda(continua)) continua(); }
        public void GetResult() { }
    }

    /// <summary>Un pensiero in corso (vedi <see cref="Pensa"/>).</summary>
    public sealed class Pensiero<T> : INotifyCompletion
    {
        readonly Pensatoio p;
        readonly Func<T> lavoro;
        readonly Action<Action>? rientro;
        T? risultato; ExceptionDispatchInfo? errore;
        volatile bool finito;
        Action? continua;

        internal Pensiero(Pensatoio p, Func<T> lavoro)
        {
            this.p = p; this.lavoro = lavoro;
            if (p.Fuori)
            {
                rientro = p.Rientro;
                if (rientro == null && SynchronizationContext.Current is SynchronizationContext contesto) rientro = a => contesto.Post(static x => ((Action)x!)(), a);
            }
            // in linea: subito, qui (le prove; o non c'e' un filo su cui tornare)
            if (rientro == null) { Esegui(); finito = true; }
        }

        public Pensiero<T> GetAwaiter() => this;
        public bool IsCompleted => finito;

        public T GetResult()
        {
            errore?.Throw();
            return risultato!;
        }

        public void OnCompleted(Action continuazione)
        {
            continua = continuazione;
            if (!p.Rimanda(Parti)) Parti();
        }

        void Parti()
        {
            p.Comincia();
            Task.Run(() =>
            {
                Esegui();
                rientro!(Torna);
            });
        }

        void Esegui()
        {
            try { risultato = lavoro(); }
            catch (Exception e) { errore = ExceptionDispatchInfo.Capture(e); }
        }

        void Torna()
        {
            finito = true;
            p.Finisce(continua!);
        }
    }
}
