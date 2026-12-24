using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// Anche l'estensione conta nella ricerca (deciso dall'utente il 23 dicembre: "se scrivo word non deve trovare solo le parole
/// con word ma anche i file con quell estensione, questo vale per tutto"). Il motore trova i file per tipo; qui: quei file
/// non sono "solo risultati simili" (la parola e' trovata proprio, nel tipo del file).
/// </summary>
public class TipoDiFileTests
{
    static FileTrovato F(string nome, string tipo = "file") => new(tipo, nome, @"C:\Users\Mario\Documents\" + nome, @"C:\Users\Mario\Documents", new DateTime(2026, 11, 20), "");

    [Theory]
    [InlineData("word", "ZuK.docx")]
    [InlineData("word", "NevTo.doc")]
    [InlineData("word", "appunti.odt")]
    [InlineData("excel", "bilancio.xlsx")]
    [InlineData("excel", "conti vecchi.xls")]
    [InlineData("powerpoint", "slide riunione.pptx")]
    [InlineData("pdf", "ricevuta.PDF")]
    [InlineData("foto", "tramonto.jpg")]
    [InlineData("immagini", "tramonto.png")]
    [InlineData("video", "saggio di danza.mov")]
    [InlineData("musica", "canzone.mp3")]
    [InlineData("zip", "backup.rar")]
    [InlineData("documenti", "relazione.pdf")]
    [InlineData("word zuk", "ZuK.docx")]
    [InlineData("zuk word", "ZuK.docx")]
    [InlineData("zuk", "ZuK.docx")]
    [InlineData("nevto", "NevTo.doc")]
    [InlineData("docx", "ZuK.docx")]
    public void IlTipoDelFile_ValeLaParola(string cercato, string nome) =>
        Assert.True(Cervello.ParolaEsatta(cercato, new[] { F(nome) }));

    [Theory]
    [InlineData("word", "bilancio.xlsx")]          // un foglio non e' un documento Word
    [InlineData("excel", "ZuK.docx")]
    [InlineData("powerpoint", "relazione.pdf")]
    [InlineData("word rossi", "ZuK.docx")]         // il tipo c'e', ma "rossi" no
    [InlineData("ospedle", "timbri ospedale.jpg")] // una parola storpiata resta "simile"
    [InlineData("word", "Documenti", "cartella")]  // il tipo vale per i file, non per le cartelle
    public void SennoRestaUnRisultatoSimile(string cercato, string nome, string tipo = "file") =>
        Assert.False(Cervello.ParolaEsatta(cercato, new[] { F(nome, tipo) }));
}
