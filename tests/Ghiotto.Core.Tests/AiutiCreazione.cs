using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// Aiuti per le prove in cui segnare un appuntamento e' solo la preparazione (o in cui conta come la frase viene capita, non
/// il dialogo). Da quando Ghiotto ripete SEMPRE l'appuntamento e chiede "giusto?" prima di segnarlo (deciso dall'utente), per
/// segnarne uno servono due battute: la frase e il "sì". Le prove che guardano proprio quel dialogo lo scrivono per esteso.
/// </summary>
public static class AiutiCreazione
{
    public const string MattinaOSera = "Di mattina o di sera?";

    /// <summary>Il papa' detta un appuntamento e risponde "sì" quando Ghiotto lo ripete con "giusto?" (che DEVE chiederlo).
    /// Se prima Ghiotto chiede "Di mattina o di sera?" (ora tra l'una e le sette), il papa' risponde con <paramref name="parte"/>:
    /// senza, la prova fallisce (quella domanda non era prevista).</summary>
    public static Simulatore Segna(this Simulatore s, string frase, bool? wake = null, string? parte = null)
    {
        s.Dice(frase, wake);
        return s.Conferma(parte);
    }

    /// <summary>Come <see cref="Segna(Simulatore, string, bool?, string?)"/>, ma scritto nella barra (anche il "sì").</summary>
    public static Simulatore SegnaScritto(this Simulatore s, string frase, string? parte = null)
    {
        s.Scrive(frase);
        if (s.UltimaRisposta == MattinaOSera)
        {
            Assert.True(parte != null, $"\"{frase}\": non mi aspettavo \"{MattinaOSera}\"");
            s.Scrive(parte!);
        }
        Assert.EndsWith("giusto?", s.UltimaRisposta);
        return s.Scrive("sì");
    }

    /// <summary>Il seguito di una frase gia' detta: risponde a "Di mattina o di sera?" (se lo chiede) e poi "sì" a "giusto?".</summary>
    public static Simulatore Conferma(this Simulatore s, string? parte = null)
    {
        if (s.UltimaRisposta == MattinaOSera)
        {
            Assert.True(parte != null, $"non mi aspettavo \"{MattinaOSera}\"\n{s}");
            s.Dice(parte!);
        }
        Assert.EndsWith("giusto?", s.UltimaRisposta);
        return s.Dice("sì");
    }

    /// <summary>Lo stesso parlando direttamente col cervello: ritorna la risposta data dopo il "sì".</summary>
    public static Risposta Segna(this Cervello c, string frase, string? parte = null)
    {
        var r = c.Ascolta(frase);
        if (r.Testo == MattinaOSera)
        {
            Assert.True(parte != null, $"\"{frase}\": non mi aspettavo \"{MattinaOSera}\"");
            r = c.Ascolta(parte!);
        }
        Assert.EndsWith("giusto?", r.Testo);
        return c.Ascolta("sì");
    }
}
