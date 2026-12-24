using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>L'anteprima col testo che si evidenzia e si copia (chiesto dall'utente: "anche pdf e word nelle anteprime
/// devono avere testo selezionabile"): quali documenti mostra Ghiotto da se', e che cosa ci si puo' fare dentro.
/// La finestra vera e' di Windows e non si prova qui: qui le regole.</summary>
public class AnteprimaConTestoVivoTests
{
    [Theory]
    [InlineData(@"C:\Users\papa\Documents\Bolletta.pdf")]
    [InlineData(@"C:\Users\papa\Documents\BOLLETTA.PDF")]
    [InlineData(@"D:\archivio.vecchio\referto 2022.Pdf")]
    [InlineData("/home/papa/referto.pdf")]
    public void Un_pdf_si_mostra_sempre_col_testo_vivo(string percorso)
    {
        Assert.Equal(Anteprime.TestoVivo.Pdf, Anteprime.ConTestoVivo("file", percorso, windowsHaIlSuo: true));
        Assert.Equal(Anteprime.TestoVivo.Pdf, Anteprime.ConTestoVivo("file", percorso, windowsHaIlSuo: false));
    }

    [Theory]
    [InlineData(@"C:\Users\papa\Documents\Lettera.docx")]
    [InlineData(@"C:\Users\papa\Documents\LETTERA.DOCX")]
    public void Un_docx_lo_trasforma_Ghiotto_solo_dove_manca_il_visualizzatore_di_Word(string percorso)
    {
        Assert.Equal(Anteprime.TestoVivo.Word, Anteprime.ConTestoVivo("file", percorso, windowsHaIlSuo: false));
        Assert.Equal(Anteprime.TestoVivo.No, Anteprime.ConTestoVivo("file", percorso, windowsHaIlSuo: true));
    }

    [Theory]
    [InlineData("file", @"C:\a\vecchio.doc")]          // i .doc di una volta: senza Word non si leggono
    [InlineData("file", @"C:\a\conti.xlsx")]
    [InlineData("file", @"C:\a\appunti.txt")]
    [InlineData("file", @"C:\a\lettera.rtf")]
    [InlineData("file", @"C:\a\foto.jpg")]             // le foto hanno la figura grande
    [InlineData("file", @"C:\a\senza estensione")]
    [InlineData("file", @"C:\a\relazione.pdf.exe")]    // conta l'ultima estensione
    [InlineData("file", @"C:\cartella.pdf\appunti")]   // il punto e' nella cartella, non nel nome
    [InlineData("file", "")]
    [InlineData("file", null)]
    [InlineData("cartella", @"C:\a\Bollette.pdf")]     // una cartella che si chiama cosi'
    [InlineData("app", @"C:\a\lettore.pdf")]
    [InlineData("mail", @"C:\a\posta.pdf")]
    [InlineData("impostazione", "ms-settings:display")]
    [InlineData(null, @"C:\a\referto.pdf")]
    public void Tutto_il_resto_resta_come_prima(string? tipo, string? percorso)
    {
        Assert.Equal(Anteprime.TestoVivo.No, Anteprime.ConTestoVivo(tipo, percorso, windowsHaIlSuo: false));
        Assert.Equal(Anteprime.TestoVivo.No, Anteprime.ConTestoVivo(tipo, percorso, windowsHaIlSuo: true));
    }

    [Theory]
    [InlineData("file:///C:/a/referto.pdf", "file:///C:/a/referto.pdf")]
    [InlineData("file:///C:/a/referto.pdf#page=3", "file:///C:/a/referto.pdf")]
    [InlineData("file:///C:/a/referto.pdf#", "file:///C:/a/referto.pdf")]
    [InlineData("#in-fondo", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void L_ancora_in_fondo_a_un_indirizzo_non_conta(string? indirizzo, string senza) =>
        Assert.Equal(senza, Anteprime.SenzaAncora(indirizzo));

    const string Doc = "file:///C:/Users/papa/Documents/referto%20del%202022.pdf";

    [Theory]
    [InlineData(Doc)]                                                            // se stesso (ricaricato)
    [InlineData(Doc + "#page=4")]                                                // un altro punto dello stesso documento
    [InlineData("FILE:///c:/users/PAPA/Documents/referto%20del%202022.pdf#x")]   // Windows non distingue maiuscole e minuscole
    [InlineData("about:blank")]                                                  // la pagina vuota del motore
    [InlineData("about:blank#blocked")]
    public void Dentro_l_anteprima_si_resta_sul_documento(string dove) => Assert.True(Anteprime.SiPuoAndare(Doc, dove));

    [Theory]
    [InlineData("https://www.esempio.it/")]                                      // un collegamento alla rete
    [InlineData("http://www.esempio.it/referto%20del%202022.pdf")]
    [InlineData("mailto:qualcuno@esempio.it")]
    [InlineData("ftp://esempio.it/a.pdf")]
    [InlineData("file:///C:/Users/papa/Documents/altro.pdf")]                    // un altro file del computer
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("file:///C:/Users/papa/Documents/referto%20del%202022.pdf.exe")]
    [InlineData("file:///C:/Users/papa/Documents/")]
    [InlineData("javascript:alert(1)")]
    [InlineData("edge://settings")]
    [InlineData("")]
    [InlineData(null)]
    public void I_collegamenti_non_si_seguono(string? dove) => Assert.False(Anteprime.SiPuoAndare(Doc, dove));

    [Fact]
    public void Finche_il_documento_non_si_sa_non_si_va_da_nessuna_parte_tranne_la_pagina_vuota()
    {
        Assert.False(Anteprime.SiPuoAndare(null, Doc));
        Assert.False(Anteprime.SiPuoAndare("", Doc));
        Assert.False(Anteprime.SiPuoAndare("", ""));
        Assert.True(Anteprime.SiPuoAndare(null, "about:blank"));
    }

    [Theory]
    [InlineData("copy", true)]
    [InlineData("selectAll", true)]
    [InlineData("print", false)]
    [InlineData("saveAs", false)]
    [InlineData("saveImageAs", false)]
    [InlineData("webSearch", false)]
    [InlineData("reload", false)]
    [InlineData("back", false)]
    [InlineData("inspectElement", false)]
    [InlineData("share", false)]
    [InlineData("rotateCw", false)]
    [InlineData("Copy", false)]          // i nomi del motore sono scritti cosi': uno diverso non e' quello
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Col_tasto_destro_restano_solo_copia_e_seleziona_tutto(string? voce, bool resta) =>
        Assert.Equal(resta, Anteprime.VoceDelMenu(voce));

    [Fact]
    public void La_pagina_di_un_documento_Word_e_un_foglio_col_suo_testo_senza_programmi_e_senza_rete()
    {
        var pagina = Anteprime.PaginaDelDocumento("<h1>Relazione</h1><p>Caro Mario, perché &amp; però: 12 €.</p>");
        Assert.StartsWith("<!DOCTYPE html>", pagina);
        Assert.Contains("<meta charset=\"utf-8\">", pagina);
        Assert.Contains("<div class=\"foglio\"><h1>Relazione</h1><p>Caro Mario, perché &amp; però: 12 €.</p></div>", pagina);
        // la regola che vieta tutto tranne lo stile e le figure del documento stesso (niente programmi, niente rete)
        Assert.Contains("Content-Security-Policy", pagina);
        Assert.Contains("default-src 'none'; img-src data:; style-src 'unsafe-inline'", pagina);
        Assert.DoesNotContain("<script", pagina);
        Assert.DoesNotContain("http://", pagina);
        Assert.DoesNotContain("https://", pagina);
        // la regola sta PRIMA del testo del documento (vale per tutto quello che viene dopo)
        Assert.True(pagina.IndexOf("Content-Security-Policy", StringComparison.Ordinal) < pagina.IndexOf("Relazione", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \r\n ")]
    public void Un_documento_Word_senza_testo_lo_dice(string? corpo)
    {
        var pagina = Anteprime.PaginaDelDocumento(corpo);
        Assert.Contains("(Questo documento non ha testo da mostrare.)", pagina);
        Assert.Contains("<div class=\"foglio\">", pagina);
    }
}
