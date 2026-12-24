using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Ghiotto.Core;

/// <summary>
/// Le espressioni regolari usate "al volo" (Regex.IsMatch(testo, "..."), Regex.Replace(...) e simili, in centinaia di punti del
/// cervello) vengono costruite da .NET alla prima chiamata e tenute in una memoria che di suo ne conserva solo 15: con piu'
/// pattern diversi di cosi', a ogni frase si ricostruivano quasi tutte, e una risposta arrivava a costare un secondo.
/// Qui quella memoria si allarga, una volta sola e prima di ogni uso: l'inizializzatore del modulo gira prima di qualsiasi altro
/// codice di Ghiotto.Core, e cosi' vale per l'app, per le prove e per la sonda allo stesso modo. Nient'altro all'avvio (niente
/// fili di riscaldamento): ogni espressione si costruisce la prima volta che serve, e poi resta.
/// </summary>
public static class Espressioni
{
    /// <summary>Quante espressioni .NET tiene pronte (Regex.CacheSize): abbastanza per tutte quelle del cervello.</summary>
    public const int InMemoria = 5000;

#pragma warning disable CA2255 // in una libreria l'inizializzatore di modulo qui e' voluto: deve valere per chiunque la carichi
    [ModuleInitializer]
    internal static void Allarga()
    {
        if (Regex.CacheSize < InMemoria) Regex.CacheSize = InMemoria;
    }
#pragma warning restore CA2255
}
