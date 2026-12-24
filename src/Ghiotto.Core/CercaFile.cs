namespace Ghiotto.Core;

/// <summary>Una cosa trovata nel computer: file, cartella, programma o impostazione di Windows (o il risultato di un conto).</summary>
/// <param name="Tipo">"file", "cartella", "app", "impostazione", "conto"</param>
/// <param name="Apri">cosa passare a Windows per aprirlo (percorso, shell:..., ms-settings:...)</param>
/// <param name="Perche">"nome", "testo" (trovato dentro il documento), "nome e testo"</param>
public sealed record FileTrovato(string Tipo, string Nome, string Percorso, string Cartella, DateTime? Data, string Apri,
                                 string Perche = "nome", string? Estratto = null, int Punti = 0, long Dimensione = 0)
{
    public bool EUnProgramma => Tipo is "app" or "impostazione";
}

/// <summary>Il risultato di una ricerca: le cose trovate, cosa ha capito ("foto, natale, del 2024"), e se l'indice e' completo.</summary>
public sealed record RisultatoFile(IReadOnlyList<FileTrovato> Voci, string Capito, bool Completo);

/// <summary>Cerca file, cartelle, programmi e impostazioni in tutto il computer (il motore e' ghiotto_cerca.exe).</summary>
public interface ICercaFile
{
    /// <summary>null se il motore non risponde.</summary>
    RisultatoFile? Cerca(string testo, int max = 20);
    /// <summary>Cerca solo tra le cose di un tipo: "app", "cartelle", "file", "video", "musica", "foto". Vuoto = tutto.</summary>
    string Filtro { get => ""; set { } }
    /// <summary>Il papa' ha aperto questa cosa: la prossima volta viene prima.</summary>
    void Aperto(string percorso) { }
}
