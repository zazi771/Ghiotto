namespace Ghiotto.Core;

/// <summary>
/// Una cosa decisa UNA volta per una stessa domanda e poi tenuta ferma per un po'. Serve alla ricerca nel computer: i risultati
/// "per senso" arrivano da un altro programma, a volte in tempo e a volte no, e la stessa parola cercata due volte di fila
/// (mentre si scrive, poi con Invio, poi con un tasto sotto la barra) dava elenchi in ordine diverso. Qui la prima ricerca
/// decide (li ho / non li ho) e le successive della stessa parola usano la stessa decisione: stesso elenco, stesso ordine.
/// La decisione vale finche' la si usa (scade dopo <c>vale</c> senza essere chiesta); i posti sono pochi: se finiscono va via
/// quella usata meno di recente. Una decisione fallita (eccezione) non si tiene.
/// </summary>
public sealed class DecisoUnaVolta<T>
{
    readonly Func<string, Task<T>> decidi;
    readonly Func<DateTime> adesso;
    readonly TimeSpan vale;
    readonly int posti;
    readonly Dictionary<string, (Task<T> cosa, DateTime usato)> fatte = new(StringComparer.Ordinal);

    public DecisoUnaVolta(Func<string, Task<T>> decidi, TimeSpan vale, int posti = 64, Func<DateTime>? adesso = null)
    {
        this.decidi = decidi; this.vale = vale; this.posti = Math.Max(1, posti); this.adesso = adesso ?? (() => DateTime.UtcNow);
    }

    /// <summary>Quante decisioni tiene in questo momento (per le prove).</summary>
    public int Tenute { get { lock (fatte) return fatte.Count; } }

    /// <summary>La decisione per questa domanda: quella gia' presa se c'e' ed e' ancora buona, se no la si prende adesso.</summary>
    public Task<T> Per(string domanda)
    {
        lock (fatte)
        {
            var ora = adesso();
            if (fatte.TryGetValue(domanda, out var v) && ora - v.usato < vale && !v.cosa.IsFaulted && !v.cosa.IsCanceled)
            {
                fatte[domanda] = (v.cosa, ora);
                return v.cosa;
            }
            foreach (var k in fatte.Where(x => ora - x.Value.usato >= vale || x.Value.cosa.IsFaulted || x.Value.cosa.IsCanceled).Select(x => x.Key).ToList()) fatte.Remove(k);
            fatte.Remove(domanda);
            while (fatte.Count >= posti) fatte.Remove(fatte.MinBy(x => x.Value.usato).Key);
            Task<T> t;
            try { t = decidi(domanda); }
            catch (Exception e) { t = Task.FromException<T>(e); }
            fatte[domanda] = (t, ora);
            return t;
        }
    }

    /// <summary>Si dimentica tutto: le prossime domande si decidono da capo (quando cambia quello su cui si decide).</summary>
    public void Dimentica() { lock (fatte) fatte.Clear(); }
}
