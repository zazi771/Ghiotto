using Ghiotto.Core;
using Xunit;
using static Ghiotto.Core.TastoAnteprima;

namespace Ghiotto.Core.Tests;

/// <summary>L'anteprima con la barra spaziatrice: che cosa si mostra per ogni riga e come se ne parla nel registro.</summary>
public class AnteprimeTests
{
    [Theory]
    [InlineData(@"C:\Users\Mario\Documents\Bollette\Bolletta Enel.pdf", ".pdf")]
    [InlineData(@"C:\Users\Mario\Documents\RELAZIONE.DOCX", ".docx")]
    [InlineData(@"C:\Users\Mario\Pictures\mare.2025.JPG", ".jpg")]
    [InlineData(@"C:\Users\Mario\Documents\senza estensione", "")]
    [InlineData(@"C:\Users\Mario\cartella.con.punto\appunti", "")]
    [InlineData(@"C:\Users\Mario\.gitignore", "")]
    [InlineData(@"C:\Users\Mario\nome.", "")]
    [InlineData("/home/mario/foto.png", ".png")]
    [InlineData("foto.png", ".png")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Estensione_SoloQuellaDelNome_Minuscola(string? percorso, string attesa)
        => Assert.Equal(attesa, Anteprime.Estensione(percorso));

    [Theory]
    // i documenti: il visualizzatore di Windows (si sfogliano)
    [InlineData("file", @"C:\a\Bolletta.pdf", Anteprime.Come.Visualizzatore)]
    [InlineData("file", @"C:\a\Lettera.docx", Anteprime.Come.Visualizzatore)]
    [InlineData("file", @"C:\a\Conti.XLSX", Anteprime.Come.Visualizzatore)]
    [InlineData("file", @"C:\a\appunti.txt", Anteprime.Come.Visualizzatore)]
    [InlineData("file", @"C:\a\film.mp4", Anteprime.Come.Visualizzatore)]
    [InlineData("file", @"C:\a\senza estensione", Anteprime.Come.Visualizzatore)]
    // le foto: la figura grande
    [InlineData("file", @"C:\a\mare.jpg", Anteprime.Come.Figura)]
    [InlineData("file", @"C:\a\mare.JPEG", Anteprime.Come.Figura)]
    [InlineData("file", @"C:\a\disegno.png", Anteprime.Come.Figura)]
    [InlineData("file", @"C:\a\foto.heic", Anteprime.Come.Figura)]
    [InlineData("file", @"C:\a\scansione.tiff", Anteprime.Come.Figura)]
    // cartelle e programmi: la figura grande (l'icona)
    [InlineData("cartella", @"C:\Users\Mario\Documents\Bollette", Anteprime.Come.Figura)]
    [InlineData("cartella", @"C:\Users\Mario\Documents\Foto.jpg", Anteprime.Come.Figura)]
    [InlineData("app", @"shell:AppsFolder\WINWORD", Anteprime.Come.Figura)]
    // una mail: si legge li' (mittente, oggetto, data, testo), senza aprire il programma della posta
    [InlineData("mail", "mail:0", Anteprime.Come.Mail)]
    [InlineData("mail", "", Anteprime.Come.Mail)]
    // il resto: niente
    [InlineData("impostazione", "ms-settings:network-wifi", Anteprime.Come.Niente)]
    [InlineData("conto", "", Anteprime.Come.Niente)]
    [InlineData("", @"C:\a\mare.jpg", Anteprime.Come.Niente)]
    [InlineData(null, null, Anteprime.Come.Niente)]
    public void PerRiga_OgniTipoHaLaSuaAnteprima(string? tipo, string? percorso, Anteprime.Come attesa)
        => Assert.Equal(attesa, Anteprime.PerRiga(tipo, percorso));

    [Theory]
    [InlineData("file", @"C:\Users\Mario\Documents\Bolletta Enel segreta.pdf", "file .pdf")]
    [InlineData("file", @"C:\Users\Mario\Documents\Lettera a Giulia.DOCX", "file .docx")]
    [InlineData("file", @"C:\Users\Mario\Documents\appunti di Mario", "file senza estensione")]
    [InlineData("file", @"C:\Users\Mario\Documents\relazione.finale di Mario", "file con un'estensione insolita")]
    [InlineData("file", @"C:\Users\Mario\Documents\conto.Rossi-Bianchi", "file con un'estensione insolita")]
    [InlineData("cartella", @"C:\Users\Mario\Documents\Analisi di Mario", "cartella")]
    [InlineData("app", @"shell:AppsFolder\Banca Segreta", "programma")]
    [InlineData("impostazione", "ms-settings:network-wifi", "impostazione")]
    [InlineData("conto", "2760", "riga")]
    [InlineData("mail", "mail:3", "mail")]
    [InlineData(null, null, "riga")]
    public void Etichetta_NelRegistroSoloIlTipo_MaiIlNome(string? tipo, string? percorso, string attesa)
    {
        var e = Anteprime.Etichetta(tipo, percorso);
        Assert.Equal(attesa, e);
        foreach (var parola in new[] { "Mario", "Giulia", "Enel", "Bolletta", "Rossi", "Segreta", "Analisi", "2760", "wifi", "finale" })
            Assert.DoesNotContain(parola, e, StringComparison.OrdinalIgnoreCase);
    }
    // ------------------------------------------------------------ le frecce: a quale riga dell'elenco si passa
    static readonly (string? Tipo, string? Percorso)[] Elenco =
    {
        ("file", @"C:\Foto\a.jpg"),            // 0
        ("impostazione", "ms-settings:display"), // 1: niente anteprima
        ("file", @"C:\Doc\b.pdf"),             // 2
        ("conto", "2760"),                        // 3: niente anteprima
        ("cartella", @"C:\Doc"),                 // 4
        ("app", @"shell:AppsFolder\WINWORD"),    // 5
    };

    [Theory]
    [InlineData(0, true, 2)]      // avanti: salta l'impostazione
    [InlineData(2, true, 4)]      // avanti: salta il conto
    [InlineData(4, true, 5)]
    [InlineData(5, true, -1)]     // in fondo ci si ferma (niente giro)
    [InlineData(5, false, 4)]
    [InlineData(4, false, 2)]
    [InlineData(2, false, 0)]
    [InlineData(0, false, -1)]    // in cima ci si ferma
    [InlineData(-1, true, -1)]    // la riga in anteprima non e' piu' nell'elenco
    [InlineData(6, false, -1)]
    public void Frecce_LaRigaVicina_SaltaQuelleSenzaAnteprima_ENonFaIlGiro(int qui, bool avanti, int attesa)
        => Assert.Equal(attesa, Anteprime.RigaVicina(Elenco, qui, avanti));

    [Fact]
    public void Frecce_ElencoDiUnaRigaSola_ODiSoleRigheSenzaAnteprima_NonSiVaDaNessunaParte()
    {
        var una = new (string?, string?)[] { ("file", @"C:\a.txt") };
        Assert.Equal(-1, Anteprime.RigaVicina(una, 0, true));
        Assert.Equal(-1, Anteprime.RigaVicina(una, 0, false));
        var senza = new (string?, string?)[] { ("file", @"C:\a.txt"), ("conto", "1"), ("impostazione", "x") };
        Assert.Equal(-1, Anteprime.RigaVicina(senza, 0, true));
        Assert.Equal(-1, Anteprime.RigaVicina(Array.Empty<(string?, string?)>(), 0, true));
    }

    /// <summary>Nell'elenco delle mail ogni riga ha la sua anteprima: le frecce passano alla mail prima e a quella dopo.</summary>
    [Fact]
    public void Frecce_TraLeMail_UnaDopoLAltra()
    {
        var mail = new (string?, string?)[] { ("mail", "mail:0"), ("mail", "mail:1"), ("mail", "mail:2") };
        Assert.Equal(1, Anteprime.RigaVicina(mail, 0, true));
        Assert.Equal(2, Anteprime.RigaVicina(mail, 1, true));
        Assert.Equal(-1, Anteprime.RigaVicina(mail, 2, true));
        Assert.Equal(1, Anteprime.RigaVicina(mail, 2, false));
        Assert.Equal(-1, Anteprime.RigaVicina(mail, 0, false));
    }
}

/// <summary>Quando la barra spaziatrice e' "presa" per l'anteprima e quando passa al programma che ha la tastiera.</summary>
public class TastoAnteprimaTests
{
    // un piccolo banco: la memoria del gancio, l'orologio e lo stato della lista
    sealed class Banco
    {
        public readonly Ricordi M = new();
        public long Ora = 1_000_000;
        public Stato Stato = Stato.SuUnaRiga;
        public bool SullaLista = true, Vivo = true, Mod;

        public Esito Giu(Tasto t, int dopoMs = 30) { Ora += dopoMs; return Decidi(M, t, true, Mod, Stato, SullaLista, Vivo, Ora); }
        public Esito Su(Tasto t, int dopoMs = 60) { Ora += dopoMs; return Decidi(M, t, false, Mod, Stato, SullaLista, Vivo, Ora); }
        /// <summary>Premuto e rilasciato: torna l'esito della pressione, e controlla che il rilascio faccia la stessa fine.</summary>
        public Esito Colpo(Tasto t)
        {
            var giu = Giu(t);
            var su = Su(t);
            Assert.Equal(giu.Inghiotti, su.Inghiotti);
            Assert.Equal(Mossa.Niente, su.Mossa);
            return giu;
        }
    }

    [Fact]
    public void PuntatoreSuUnaRiga_LaBarraSiPrendeEAlterna()
    {
        var b = new Banco();
        var e = b.Colpo(Tasto.Spazio);
        Assert.True(e.Inghiotti);
        Assert.Equal(Mossa.Alterna, e.Mossa);
        Assert.Equal(Perche.Preso, e.Perche);
    }

    [Fact]
    public void ApreEChiude_DueColpi_DueAzioni()
    {
        var b = new Banco();
        Assert.Equal(Mossa.Alterna, b.Colpo(Tasto.Spazio).Mossa);
        b.Stato = Stato.Aperta;                       // la finestra ha aperto l'anteprima
        Assert.Equal(Mossa.Alterna, b.Colpo(Tasto.Spazio).Mossa);
        b.Stato = Stato.SuUnaRiga;                    // richiusa, il puntatore e' ancora sulla riga
        Assert.Equal(Mossa.Alterna, b.Colpo(Tasto.Spazio).Mossa);
    }

    [Fact]
    public void TenutaGiu_UnaSolaAzione_ETuttoInghiottito()
    {
        var b = new Banco();
        var prima = b.Giu(Tasto.Spazio);
        Assert.Equal(Mossa.Alterna, prima.Mossa);
        b.Stato = Stato.Aperta;                       // intanto l'anteprima si e' aperta: le ripetizioni NON la richiudono
        for (int i = 0; i < 40; i++)
        {
            var rip = b.Giu(Tasto.Spazio, 33);
            Assert.True(rip.Inghiotti);
            Assert.Equal(Mossa.Niente, rip.Mossa);
        }
        var su = b.Su(Tasto.Spazio);
        Assert.True(su.Inghiotti);
        Assert.Equal(Mossa.Niente, su.Mossa);
        // dopo il rilascio un colpo nuovo conta di nuovo
        Assert.Equal(Mossa.Alterna, b.Colpo(Tasto.Spazio).Mossa);
    }

    [Fact]
    public void TenutaGiu_ConLaTastieraLenta_NonRichiude()
    {
        // opzioni di accessibilita': la ripetizione puo' arrivare anche ogni due secondi
        var b = new Banco();
        Assert.Equal(Mossa.Alterna, b.Giu(Tasto.Spazio).Mossa);
        b.Stato = Stato.Aperta;
        for (int i = 0; i < 5; i++) Assert.Equal(Mossa.Niente, b.Giu(Tasto.Spazio, 2000).Mossa);
        Assert.True(b.Su(Tasto.Spazio).Inghiotti);
    }

    [Theory]
    [InlineData(Stato.SuUnaRiga)]
    [InlineData(Stato.Aperta)]
    public void ConCtrlAltOWindows_NonSiPrendeMai(Stato stato)
    {
        var b = new Banco { Stato = stato, Mod = true };
        foreach (var t in new[] { Tasto.Spazio, Tasto.Esc })
        {
            var e = b.Colpo(t);
            Assert.False(e.Inghiotti);
            Assert.Equal(Mossa.Niente, e.Mossa);
        }
        Assert.Equal(Perche.Modificatori, b.Giu(Tasto.Spazio).Perche);
    }

    [Fact]
    public void AltSpazio_ChiamaIlGatto_NonLAnteprima_AncheSeAltSiLasciaPrima()
    {
        var b = new Banco { Mod = true };
        Assert.False(b.Giu(Tasto.Spazio).Inghiotti);
        b.Mod = false;                                // Alt rilasciato prima della barra
        Assert.False(b.Giu(Tasto.Spazio, 33).Inghiotti);      // ripetizione: fa la fine della prima pressione
        Assert.False(b.Su(Tasto.Spazio).Inghiotti);
    }

    [Theory]
    [InlineData(Stato.SuUnaRiga)]
    [InlineData(Stato.Aperta)]
    public void FinestraFerma_NonSiInghiotteNiente(Stato stato)
    {
        var b = new Banco { Stato = stato, Vivo = false };
        var e = b.Colpo(Tasto.Spazio);
        Assert.False(e.Inghiotti);
        Assert.Equal(Perche.FinestraFerma, e.Perche);
        Assert.False(b.Colpo(Tasto.Esc).Inghiotti);
    }

    [Fact]
    public void Spento_PassaTutto()
    {
        var b = new Banco { Stato = Stato.Spento };
        var e = b.Colpo(Tasto.Spazio);
        Assert.False(e.Inghiotti);
        Assert.Equal(Perche.Spento, e.Perche);
        Assert.False(b.Colpo(Tasto.Esc).Inghiotti);
        Assert.False(b.Colpo(Tasto.Altro).Inghiotti);
    }

    [Fact]
    public void FuoriDallaLista_AncheSeLaFinestraCredeDiNo_Passa()
    {
        // MouseLeave non e' arrivato: la finestra crede il puntatore sulla riga, ma sopra la lista non c'e' piu'
        var b = new Banco { SullaLista = false };
        var e = b.Colpo(Tasto.Spazio);
        Assert.False(e.Inghiotti);
        Assert.Equal(Perche.FuoriDallaLista, e.Perche);
    }

    [Fact]
    public void AnteprimaAperta_LaBarraChiudeDovunqueSiaIlPuntatore()
    {
        var b = new Banco { Stato = Stato.Aperta, SullaLista = false };
        b.Colpo(Tasto.Altro);                         // anche se ha appena battuto un altro tasto
        var e = b.Colpo(Tasto.Spazio);
        Assert.True(e.Inghiotti);
        Assert.Equal(Mossa.Alterna, e.Mossa);
    }

    [Fact]
    public void Esc_ChiudeSoloSeLAnteprimaEAperta()
    {
        var b = new Banco { Stato = Stato.Aperta };
        var e = b.Colpo(Tasto.Esc);
        Assert.True(e.Inghiotti);
        Assert.Equal(Mossa.Chiudi, e.Mossa);

        b.Stato = Stato.SuUnaRiga;                    // senza anteprima Esc e' del programma che ha la tastiera
        e = b.Colpo(Tasto.Esc);
        Assert.False(e.Inghiotti);
        Assert.Equal(Mossa.Niente, e.Mossa);
    }

    [Fact]
    public void EscTenutoGiu_ChiudeUnaVoltaSola()
    {
        var b = new Banco { Stato = Stato.Aperta };
        Assert.Equal(Mossa.Chiudi, b.Giu(Tasto.Esc).Mossa);
        b.Stato = Stato.SuUnaRiga;
        for (int i = 0; i < 10; i++)
        {
            var rip = b.Giu(Tasto.Esc, 33);
            Assert.True(rip.Inghiotti);               // l'Esc che ha chiuso l'anteprima non arriva (a pezzi) al programma sotto
            Assert.Equal(Mossa.Niente, rip.Mossa);
        }
        Assert.True(b.Su(Tasto.Esc).Inghiotti);
    }

    [Theory]
    [InlineData(Stato.Spento)]
    [InlineData(Stato.SuUnaRiga)]
    [InlineData(Stato.Aperta)]
    public void GliAltriTasti_PassanoSempre(Stato stato)
    {
        var b = new Banco { Stato = stato };
        for (int i = 0; i < 20; i++)
        {
            var giu = b.Giu(Tasto.Altro);
            var su = b.Su(Tasto.Altro);
            Assert.False(giu.Inghiotti);
            Assert.False(su.Inghiotti);
            Assert.Equal(Mossa.Niente, giu.Mossa);
            Assert.Equal(Mossa.Niente, su.Mossa);
        }
    }

    // Deciso dall'utente (22 dic): "Se stai scrivendo nella barra con il puntatore fermo su una riga, la barra spaziatrice
    // scrive uno spazio o apre l'anteprima?" - "Apre anteprima". Col puntatore su una riga la barra e' SEMPRE dell'anteprima.
    [Fact]
    public void StaScrivendo_ConIlPuntatoreSuUnaRiga_LaBarraApreLAnteprima()
    {
        // scrive "ciao mamma come stai" (nella barra di Ghiotto o in un altro programma) e il puntatore e' sopra una riga
        var b = new Banco();
        foreach (var parola in new[] { "ciao", "mamma", "come", "stai" })
        {
            foreach (var _ in parola) Assert.False(b.Colpo(Tasto.Altro).Inghiotti);      // le lettere arrivano tutte a chi scrive
            b.Stato = Stato.SuUnaRiga;
            var apre = b.Colpo(Tasto.Spazio);
            Assert.True(apre.Inghiotti);
            Assert.Equal(Mossa.Alterna, apre.Mossa);
            Assert.Equal(Perche.Preso, apre.Perche);
            b.Stato = Stato.Aperta;                    // e la barra dopo la richiude
            Assert.Equal(Mossa.Alterna, b.Colpo(Tasto.Spazio).Mossa);
        }
    }

    [Fact]
    public void StaScrivendo_ConIlPuntatoreAltrove_GliSpaziSonoSuoi()
    {
        // il puntatore non e' su una riga (lista chiusa, o puntatore fuori): la barra spaziatrice scrive spazi, come sempre
        foreach (var b in new[] { new Banco { Stato = Stato.Spento }, new Banco { Stato = Stato.Spento, SullaLista = false }, new Banco { SullaLista = false } })
            foreach (var parola in new[] { "ciao", "mamma", "come", "stai" })
            {
                foreach (var _ in parola) Assert.False(b.Colpo(Tasto.Altro).Inghiotti);
                var spazio = b.Colpo(Tasto.Spazio);
                Assert.False(spazio.Inghiotti);
                Assert.Equal(Mossa.Niente, spazio.Mossa);
            }
    }

    [Fact]
    public void LaBarraSullaRiga_NonDipendeDaiTastiBattutiPrima_NeDaQuanteVolte()
    {
        // nessuna memoria di "stava scrivendo": dopo qualunque tasto, e quante volte si vuole, sulla riga la barra apre e chiude
        var b = new Banco();
        for (int giro = 0; giro < 30; giro++)
        {
            if (giro % 3 == 0) b.Colpo(Tasto.Altro);
            if (giro % 7 == 0) { b.Mod = true; Assert.False(b.Colpo(Tasto.Spazio).Inghiotti); b.Mod = false; }     // un Ctrl+Spazio di un altro programma in mezzo
            var e = b.Colpo(Tasto.Spazio);
            Assert.True(e.Inghiotti);
            Assert.Equal(Mossa.Alterna, e.Mossa);
            b.Stato = b.Stato == Stato.SuUnaRiga ? Stato.Aperta : Stato.SuUnaRiga;
        }
    }

    [Fact]
    public void IlRilascioFaSempreLaFineDellaPressione_AncheSeIntantoCambiaTutto()
    {
        // presa sulla riga; prima del rilascio la lista si chiude: il rilascio si inghiotte lo stesso
        var b = new Banco();
        Assert.True(b.Giu(Tasto.Spazio).Inghiotti);
        b.Stato = Stato.Spento; b.SullaLista = false; b.Vivo = false; b.Mod = true;
        Assert.True(b.Su(Tasto.Spazio).Inghiotti);

        // lasciata passare (il puntatore non era su una riga); prima del rilascio il puntatore finisce su una riga: il rilascio passa lo stesso
        b = new Banco { Stato = Stato.Spento };
        Assert.False(b.Giu(Tasto.Spazio).Inghiotti);
        b.Stato = Stato.SuUnaRiga;
        Assert.False(b.Giu(Tasto.Spazio, 33).Inghiotti);      // e anche le sue ripetizioni
        Assert.False(b.Su(Tasto.Spazio).Inghiotti);
        Assert.True(b.Colpo(Tasto.Spazio).Inghiotti);         // il colpo DOPO e' nuovo
    }

    [Fact]
    public void RilascioPerso_LaPressioneDopoENuova()
    {
        var b = new Banco();
        Assert.Equal(Mossa.Alterna, b.Giu(Tasto.Spazio).Mossa);
        b.Stato = Stato.Aperta;
        // il rilascio non arriva mai (Windows ha cambiato schermo); molti secondi dopo preme di nuovo
        var e = b.Giu(Tasto.Spazio, TastoAnteprima.Rilascio + 1);
        Assert.True(e.Inghiotti);
        Assert.Equal(Mossa.Alterna, e.Mossa);
        Assert.True(b.Su(Tasto.Spazio).Inghiotti);
    }

    [Fact]
    public void BarraGiaGiuQuandoArrivaIlGancio_NonEUnaPressioneNuova()
    {
        // tiene premuta la barra in un altro programma e intanto il puntatore passa su una riga
        var b = new Banco();
        b.M.Ricomincia(spazioGiaGiu: true, escGiaGiu: false, b.Ora);
        for (int i = 0; i < 5; i++)
        {
            var rip = b.Giu(Tasto.Spazio, 33);
            Assert.False(rip.Inghiotti);
            Assert.Equal(Mossa.Niente, rip.Mossa);
        }
        Assert.False(b.Su(Tasto.Spazio).Inghiotti);
        Assert.Equal(Mossa.Alterna, b.Colpo(Tasto.Spazio).Mossa);
    }

    [Fact]
    public void Ricomincia_DimenticaLaBarraPresaPrima()
    {
        var b = new Banco();
        b.Giu(Tasto.Spazio);
        Assert.True(b.M.Tenuto(b.Ora));
        b.M.Ricomincia(false, false, b.Ora);
        Assert.False(b.M.Tenuto(b.Ora));
        Assert.Equal(Mossa.Alterna, b.Giu(Tasto.Spazio).Mossa);
    }

    [Fact]
    public void Tenuto_FinoAlRilascio_ONonOltreIlTempoMassimo()
    {
        var b = new Banco();
        Assert.False(b.M.Tenuto(b.Ora));
        b.Giu(Tasto.Spazio);
        Assert.True(b.M.Tenuto(b.Ora + 500));
        Assert.False(b.M.Tenuto(b.Ora + TastoAnteprima.Rilascio + 1));    // rilascio perso: il gancio non resta appeso per sempre
        b.Su(Tasto.Spazio);
        Assert.False(b.M.Tenuto(b.Ora));

        b.Stato = Stato.Aperta;
        b.Giu(Tasto.Esc);
        Assert.True(b.M.Tenuto(b.Ora));
        b.Su(Tasto.Esc);
        Assert.False(b.M.Tenuto(b.Ora));

        // una barra lasciata passare non tiene niente
        b.Stato = Stato.Spento;
        b.Giu(Tasto.Spazio);
        Assert.False(b.M.Tenuto(b.Ora));
    }

    /// <summary>Tante tastiere a caso: il programma che ha la tastiera non deve mai vedere un tasto a meta'
    /// (una pressione senza il suo rilascio, o un rilascio senza la sua pressione), e nient'altro che barra ed Esc sparisce.</summary>
    [Fact]
    public void ACaso_NessunTastoAMeta_ESoloBarraEdEscSpariscono()
    {
        var caso = new Random(20261222);
        for (int giro = 0; giro < 400; giro++)
        {
            var b = new Banco { Stato = (Stato)caso.Next(3), SullaLista = caso.Next(4) > 0, Vivo = caso.Next(6) > 0 };
            var giuVero = new Dictionary<Tasto, bool> { [Tasto.Spazio] = false, [Tasto.Esc] = false, [Tasto.Altro] = false };
            var giuVisto = new Dictionary<Tasto, bool> { [Tasto.Spazio] = false, [Tasto.Esc] = false, [Tasto.Altro] = false };   // quello che vede il programma
            var azioniDiQuestaPressione = new Dictionary<Tasto, int> { [Tasto.Spazio] = 0, [Tasto.Esc] = 0, [Tasto.Altro] = 0 };
            var ultimaPressione = new Dictionary<Tasto, long> { [Tasto.Spazio] = 0, [Tasto.Esc] = 0, [Tasto.Altro] = 0 };
            for (int passo = 0; passo < 120; passo++)
            {
                switch (caso.Next(10))
                {
                    case 0: b.Stato = (Stato)caso.Next(3); continue;
                    case 1: b.SullaLista = !b.SullaLista; continue;
                    case 2: b.Mod = caso.Next(4) == 0; continue;
                    case 3: b.Vivo = caso.Next(6) > 0; continue;
                }
                var t = (Tasto)caso.Next(3);
                int attesa = caso.Next(5, 400);
                // giu' (nuova o ripetuta) oppure su. Una tastiera vera non ripete un tasto dopo una pausa piu' lunga di Rilascio
                bool premi = !giuVero[t] || caso.Next(3) > 0 && b.Ora + attesa - ultimaPressione[t] <= TastoAnteprima.Rilascio;
                if (premi)
                {
                    bool nuova = !giuVero[t];
                    var e = b.Giu(t, attesa);
                    giuVero[t] = true; ultimaPressione[t] = b.Ora;
                    if (nuova) azioniDiQuestaPressione[t] = 0;
                    if (e.Mossa != Mossa.Niente) azioniDiQuestaPressione[t]++;
                    Assert.True(azioniDiQuestaPressione[t] <= 1, "una pressione, al massimo un'azione");
                    if (e.Mossa != Mossa.Niente) Assert.True(e.Inghiotti, "se fa qualcosa, il tasto non arriva anche al programma");
                    if (t == Tasto.Altro) Assert.False(e.Inghiotti);
                    if (b.Mod && nuova) Assert.False(e.Inghiotti);
                    // la regola intera, per una pressione nuova: la barra si prende se e solo se (anteprima aperta, o puntatore
                    // davvero su una riga), senza Ctrl/Alt/Windows e con la finestra viva; Esc solo ad anteprima aperta
                    if (nuova && t != Tasto.Altro)
                        Assert.Equal(!b.Mod && b.Vivo && (b.Stato == Stato.Aperta || t == Tasto.Spazio && b.Stato == Stato.SuUnaRiga && b.SullaLista), e.Inghiotti);
                    if (!e.Inghiotti) giuVisto[t] = true;
                    else Assert.False(giuVisto[t], "una ripetizione inghiottita dopo una pressione passata: il programma resterebbe col tasto giu'");
                }
                else
                {
                    var e = b.Su(t, attesa);
                    giuVero[t] = false;
                    Assert.Equal(Mossa.Niente, e.Mossa);
                    if (e.Inghiotti) Assert.False(giuVisto[t], "rilascio inghiottito di un tasto che il programma ha visto premere");
                    else Assert.True(giuVisto[t], "rilascio passato di un tasto che il programma non ha mai visto premere");
                    giuVisto[t] = false;
                }
            }
        }
    }

    // ------------------------------------------------------------ le frecce: ad anteprima aperta cambiano file ("Frecce cambiano file")
    static readonly Tasto[] Frecce = { Tasto.FrecciaSu, Tasto.FrecciaGiu, Tasto.FrecciaSinistra, Tasto.FrecciaDestra };

    [Theory]
    [InlineData(Tasto.FrecciaSu, Mossa.Prima)]
    [InlineData(Tasto.FrecciaSinistra, Mossa.Prima)]
    [InlineData(Tasto.FrecciaGiu, Mossa.Dopo)]
    [InlineData(Tasto.FrecciaDestra, Mossa.Dopo)]
    public void AnteprimaAperta_LeFrecceCambianoFile_DovunqueSiaIlPuntatore(Tasto freccia, Mossa attesa)
    {
        foreach (var sullaLista in new[] { true, false })
        {
            var b = new Banco { Stato = Stato.Aperta, SullaLista = sullaLista };
            var e = b.Colpo(freccia);                  // (Colpo controlla anche che il rilascio faccia la stessa fine)
            Assert.True(e.Inghiotti);
            Assert.Equal(attesa, e.Mossa);
            Assert.Equal(Perche.Preso, e.Perche);
        }
    }

    [Fact]
    public void SenzaAnteprimaAperta_LeFrecceSonoTastiComeGliAltri()
    {
        foreach (var stato in new[] { Stato.Spento, Stato.SuUnaRiga })
            foreach (var freccia in Frecce)
                foreach (var mod in new[] { false, true })
                {
                    var b = new Banco { Stato = stato, Mod = mod };
                    var e = b.Colpo(freccia);
                    Assert.False(e.Inghiotti);
                    Assert.Equal(Mossa.Niente, e.Mossa);
                    // (e non finiscono nel registro come "lasciate passare": col puntatore su una riga le frecce non sono mai nostre)
                    Assert.Contains(e.Perche, new[] { Perche.NonConta, Perche.Spento });
                }
    }

    [Fact]
    public void AnteprimaAperta_FrecciaConCtrlAltOWindows_Passa()
    {
        foreach (var freccia in Frecce)
        {
            var b = new Banco { Stato = Stato.Aperta, Mod = true };     // Ctrl+freccia, Alt+freccia, Windows+freccia: sono di Windows
            var e = b.Colpo(freccia);
            Assert.False(e.Inghiotti);
            Assert.Equal(Mossa.Niente, e.Mossa);
            Assert.Equal(Perche.Modificatori, e.Perche);
        }
    }

    [Fact]
    public void AnteprimaAperta_FinestraFerma_LaFrecciaPassa()
    {
        var b = new Banco { Stato = Stato.Aperta, Vivo = false };
        var e = b.Colpo(Tasto.FrecciaGiu);
        Assert.False(e.Inghiotti);
        Assert.Equal(Mossa.Niente, e.Mossa);
    }

    [Fact]
    public void FrecciaTenutaGiu_CambiaUnFileSolo()
    {
        var b = new Banco { Stato = Stato.Aperta };
        Assert.Equal(Mossa.Dopo, b.Giu(Tasto.FrecciaGiu).Mossa);
        for (int i = 0; i < 25; i++)
        {
            var e = b.Giu(Tasto.FrecciaGiu, 33);       // le ripetizioni della tastiera
            Assert.True(e.Inghiotti);                   // non arrivano al programma che ha la tastiera...
            Assert.Equal(Mossa.Niente, e.Mossa);        // ...e non sfogliano a raffica
        }
        Assert.True(b.Su(Tasto.FrecciaGiu).Inghiotti);
        Assert.Equal(Mossa.Dopo, b.Giu(Tasto.FrecciaGiu).Mossa);     // rilasciata e ripremuta: un altro file
    }

    [Fact]
    public void FrecceUnaDopoLAltra_OgniPressioneUnaMossa()
    {
        var b = new Banco { Stato = Stato.Aperta };
        Assert.Equal(Mossa.Dopo, b.Colpo(Tasto.FrecciaGiu).Mossa);
        Assert.Equal(Mossa.Dopo, b.Colpo(Tasto.FrecciaDestra).Mossa);
        Assert.Equal(Mossa.Prima, b.Colpo(Tasto.FrecciaSu).Mossa);
        Assert.Equal(Mossa.Prima, b.Colpo(Tasto.FrecciaSinistra).Mossa);
        // due frecce giu' insieme: ognuna la sua pressione e il suo rilascio
        Assert.Equal(Mossa.Dopo, b.Giu(Tasto.FrecciaGiu).Mossa);
        Assert.Equal(Mossa.Prima, b.Giu(Tasto.FrecciaSu).Mossa);
        Assert.True(b.Su(Tasto.FrecciaGiu).Inghiotti);
        Assert.True(b.Su(Tasto.FrecciaSu).Inghiotti);
    }

    [Fact]
    public void FrecciaGiaGiuQuandoSiApreLAnteprima_NonEUnaPressioneNuova()
    {
        // tenuta giu' in un altro programma (sta scorrendo un documento) mentre l'anteprima si apre: quel programma ha visto
        // la pressione, quindi deve vedere anche le ripetizioni e il rilascio (mai un tasto a meta')
        var b = new Banco { Stato = Stato.SuUnaRiga };
        Assert.False(b.Giu(Tasto.FrecciaGiu).Inghiotti);
        b.Stato = Stato.Aperta;
        for (int i = 0; i < 5; i++)
        {
            var e = b.Giu(Tasto.FrecciaGiu, 33);
            Assert.False(e.Inghiotti);
            Assert.Equal(Mossa.Niente, e.Mossa);
        }
        Assert.False(b.Su(Tasto.FrecciaGiu).Inghiotti);
        Assert.Equal(Mossa.Dopo, b.Colpo(Tasto.FrecciaGiu).Mossa);     // la pressione dopo e' nuova

        // lo stesso se il gancio viene messo mentre la freccia e' gia' giu'
        var c = new Banco { Stato = Stato.Aperta };
        c.M.Ricomincia(false, false, c.Ora, suGiaGiu: true, giuGiaGiu: true, sinistraGiaGiu: true, destraGiaGiu: true);
        foreach (var freccia in Frecce)
        {
            Assert.False(c.Giu(freccia).Inghiotti);
            Assert.False(c.Su(freccia).Inghiotti);
            Assert.True(c.Colpo(freccia).Inghiotti);
        }
    }

    [Fact]
    public void FrecciaPresaAncoraGiu_IlGancioAspettaIlRilascio()
    {
        var b = new Banco { Stato = Stato.Aperta };
        b.Giu(Tasto.FrecciaDestra);
        Assert.True(b.M.Tenuto(b.Ora + 500));
        Assert.False(b.M.Tenuto(b.Ora + TastoAnteprima.Rilascio + 1));
        b.Su(Tasto.FrecciaDestra);
        Assert.False(b.M.Tenuto(b.Ora));
    }

    [Fact]
    public void LeFrecceNonCambianoLaBarraEdEsc()
    {
        // con le frecce in mezzo, barra ed Esc fanno quello che facevano
        var b = new Banco { Stato = Stato.Aperta };
        Assert.Equal(Mossa.Dopo, b.Colpo(Tasto.FrecciaGiu).Mossa);
        Assert.Equal(Mossa.Alterna, b.Colpo(Tasto.Spazio).Mossa);
        Assert.Equal(Mossa.Prima, b.Colpo(Tasto.FrecciaSu).Mossa);
        Assert.Equal(Mossa.Chiudi, b.Colpo(Tasto.Esc).Mossa);
        b.Stato = Stato.SuUnaRiga;
        Assert.False(b.Colpo(Tasto.FrecciaGiu).Inghiotti);
        Assert.Equal(Mossa.Alterna, b.Colpo(Tasto.Spazio).Mossa);
        Assert.False(b.Colpo(Tasto.Esc).Inghiotti);
    }

    /// <summary>Tante tastiere a caso con le frecce in mezzo: nessun tasto a meta', una pressione al massimo un'azione,
    /// e una freccia si prende se e solo se un'anteprima e' aperta (senza Ctrl/Alt/Windows, con la finestra viva).</summary>
    [Fact]
    public void ACaso_ConLeFrecce_NessunTastoAMeta()
    {
        var tasti = new[] { Tasto.Altro, Tasto.Spazio, Tasto.Esc, Tasto.FrecciaSu, Tasto.FrecciaGiu, Tasto.FrecciaSinistra, Tasto.FrecciaDestra };
        var caso = new Random(20261223);
        for (int giro = 0; giro < 400; giro++)
        {
            var b = new Banco { Stato = (Stato)caso.Next(3), SullaLista = caso.Next(4) > 0, Vivo = caso.Next(6) > 0 };
            var giuVero = tasti.ToDictionary(t => t, _ => false);
            var giuVisto = tasti.ToDictionary(t => t, _ => false);          // quello che vede il programma
            var azioni = tasti.ToDictionary(t => t, _ => 0);
            var ultima = tasti.ToDictionary(t => t, _ => 0L);
            for (int passo = 0; passo < 160; passo++)
            {
                switch (caso.Next(10))
                {
                    case 0: b.Stato = (Stato)caso.Next(3); continue;
                    case 1: b.SullaLista = !b.SullaLista; continue;
                    case 2: b.Mod = caso.Next(4) == 0; continue;
                    case 3: b.Vivo = caso.Next(6) > 0; continue;
                }
                var t = tasti[caso.Next(tasti.Length)];
                int attesa = caso.Next(5, 400);
                bool premi = !giuVero[t] || caso.Next(3) > 0 && b.Ora + attesa - ultima[t] <= TastoAnteprima.Rilascio;
                if (premi)
                {
                    bool nuova = !giuVero[t];
                    var e = b.Giu(t, attesa);
                    giuVero[t] = true; ultima[t] = b.Ora;
                    if (nuova) azioni[t] = 0;
                    if (e.Mossa != Mossa.Niente) azioni[t]++;
                    Assert.True(azioni[t] <= 1, "una pressione, al massimo un'azione");
                    if (e.Mossa != Mossa.Niente) Assert.True(e.Inghiotti, "se fa qualcosa, il tasto non arriva anche al programma");
                    if (t == Tasto.Altro) Assert.False(e.Inghiotti);
                    if (nuova && TastoAnteprima.Freccia(t))
                    {
                        Assert.Equal(!b.Mod && b.Vivo && b.Stato == Stato.Aperta, e.Inghiotti);
                        if (e.Inghiotti) Assert.Equal(t is Tasto.FrecciaSu or Tasto.FrecciaSinistra ? Mossa.Prima : Mossa.Dopo, e.Mossa);
                    }
                    if (!e.Inghiotti) giuVisto[t] = true;
                    else Assert.False(giuVisto[t], "una ripetizione inghiottita dopo una pressione passata: il programma resterebbe col tasto giu'");
                }
                else
                {
                    var e = b.Su(t, attesa);
                    giuVero[t] = false;
                    Assert.Equal(Mossa.Niente, e.Mossa);
                    if (e.Inghiotti) Assert.False(giuVisto[t], "rilascio inghiottito di un tasto che il programma ha visto premere");
                    else Assert.True(giuVisto[t], "rilascio passato di un tasto che il programma non ha mai visto premere");
                    giuVisto[t] = false;
                }
            }
        }
    }

    [Fact]
    public void Ripiego_LeFrecceNonSiPrenotano()
    {
        foreach (Stato stato in Enum.GetValues<Stato>())
            foreach (var freccia in Frecce)
                Assert.Equal(Mossa.Niente, DaPrenotato(freccia, stato));
    }

    // ------------------------------------------------------------ il ripiego: il tasto prenotato (RegisterHotKey)
    [Theory]
    [InlineData(Stato.Spento, true, false, false)]
    [InlineData(Stato.Spento, false, false, false)]
    [InlineData(Stato.SuUnaRiga, true, true, false)]       // sulla riga: la barra, non Esc (senza anteprima Esc e' degli altri programmi)
    [InlineData(Stato.SuUnaRiga, false, false, false)]     // la finestra crede di si', ma il puntatore sopra la lista non c'e' piu'
    [InlineData(Stato.Aperta, true, true, true)]           // anteprima aperta: barra ed Esc la chiudono, dovunque sia il puntatore
    [InlineData(Stato.Aperta, false, true, true)]
    public void Ripiego_SiPrenotaSoloQuelloCheServeAdesso(Stato stato, bool sullaLista, bool spazio, bool esc)
    {
        Assert.Equal(new Prenotati(spazio, esc), DaPrenotare(stato, sullaLista, vivo: true));
        // la finestra di Ghiotto non da' segni di vita: non si prenota niente (la barra non resta tolta a tutti i programmi)
        Assert.Equal(new Prenotati(false, false), DaPrenotare(stato, sullaLista, vivo: false));
    }

    [Theory]
    [InlineData(Tasto.Spazio, Stato.SuUnaRiga, Mossa.Alterna)]
    [InlineData(Tasto.Spazio, Stato.Aperta, Mossa.Alterna)]
    [InlineData(Tasto.Spazio, Stato.Spento, Mossa.Niente)]      // arrivato tardi: non c'e' piu' niente da aprire
    [InlineData(Tasto.Esc, Stato.Aperta, Mossa.Chiudi)]
    [InlineData(Tasto.Esc, Stato.SuUnaRiga, Mossa.Niente)]
    [InlineData(Tasto.Esc, Stato.Spento, Mossa.Niente)]
    [InlineData(Tasto.Altro, Stato.Aperta, Mossa.Niente)]
    [InlineData(Tasto.Altro, Stato.SuUnaRiga, Mossa.Niente)]
    public void Ripiego_IlTastoPrenotatoFaQuelloCheFaIlGancio(Tasto tasto, Stato stato, Mossa attesa)
        => Assert.Equal(attesa, DaPrenotato(tasto, stato));

    [Fact]
    public void Ripiego_EGancio_SonoDAccordoSuQuandoLaBarraENostra()
    {
        // per ogni stato: quello che il gancio prenderebbe (niente Ctrl/Alt/Windows) e' quello che il ripiego prenota
        foreach (Stato stato in Enum.GetValues<Stato>())
            foreach (var sullaLista in new[] { false, true })
                foreach (var vivo in new[] { false, true })
                {
                    Banco B() => new() { Stato = stato, SullaLista = sullaLista, Vivo = vivo };
                    var p = DaPrenotare(stato, sullaLista, vivo);
                    Assert.Equal(p.Spazio, B().Giu(Tasto.Spazio).Inghiotti);
                    Assert.Equal(p.Esc, B().Giu(Tasto.Esc).Inghiotti);
                    if (p.Spazio) Assert.Equal(B().Giu(Tasto.Spazio).Mossa, DaPrenotato(Tasto.Spazio, stato));
                    if (p.Esc) Assert.Equal(B().Giu(Tasto.Esc).Mossa, DaPrenotato(Tasto.Esc, stato));
                }
    }
}

/// <summary>Le figure chieste a Windows (figurine delle righe, figura grande dell'anteprima): una mancata non e' mancata per sempre.</summary>
public class FigureChiesteTests
{
    sealed class Figura { }
    const long T0 = 5_000_000;

    [Fact]
    public void MaiChiesta_VaChiesta_ArrivataSiTiene()
    {
        var f = new FigureChieste<Figura>();
        Assert.Equal(FigureChieste<Figura>.Stato.DaChiedere, f.Guarda("foto.jpg|1024", T0, out var niente));
        Assert.Null(niente);
        var figura = new Figura();
        f.Arrivata("foto.jpg|1024", figura, T0 + 300);
        Assert.Equal(FigureChieste<Figura>.Stato.Pronta, f.Guarda("foto.jpg|1024", T0 + 301, out var presa));
        Assert.Same(figura, presa);
        // anche dopo giorni, e con maiuscole diverse nel percorso (per Windows e' lo stesso file)
        Assert.Equal(FigureChieste<Figura>.Stato.Pronta, f.Guarda("FOTO.JPG|1024", T0 + 86_400_000L * 3, out presa));
        Assert.Same(figura, presa);
        // un'altra grandezza della stessa cosa e' un'altra figura
        Assert.Equal(FigureChieste<Figura>.Stato.DaChiedere, f.Guarda("foto.jpg|72", T0 + 301, out _));
    }

    [Fact]
    public void Mancata_NonEMancataPerSempre()
    {
        // il difetto di prima: una figura che Windows non dava una volta (disco occupato, file ancora in scrittura) restava
        // "senza figura" finche' Ghiotto non veniva riavviato, e l'anteprima di quella cosa non si vedeva piu'
        var f = new FigureChieste<Figura>();
        f.Arrivata("foto.jpg|1024", null, T0);
        // per poco non la si richiede da soli (la lista si ridisegna tante volte al secondo)...
        Assert.Equal(FigureChieste<Figura>.Stato.MancataDaPoco, f.Guarda("foto.jpg|1024", T0 + 1, out var niente));
        Assert.Null(niente);
        Assert.Equal(FigureChieste<Figura>.Stato.MancataDaPoco, f.Guarda("foto.jpg|1024", T0 + FigureChieste<Figura>.RiprovaDopo - 1, out _));
        // ...poi si'
        Assert.Equal(FigureChieste<Figura>.Stato.DaChiedere, f.Guarda("foto.jpg|1024", T0 + FigureChieste<Figura>.RiprovaDopo, out _));
        Assert.Equal(FigureChieste<Figura>.Stato.DaChiedere, f.Guarda("foto.jpg|1024", T0 + 3_600_000, out _));
        // e stavolta arriva: da li' in poi c'e'
        var figura = new Figura();
        f.Arrivata("foto.jpg|1024", figura, T0 + 20_000);
        Assert.Equal(FigureChieste<Figura>.Stato.Pronta, f.Guarda("foto.jpg|1024", T0 + 20_001, out var presa));
        Assert.Same(figura, presa);
    }

    [Fact]
    public void ChiLaVuoleAdesso_LaRichiedeSubito_AncheSeEAppenaMancata()
    {
        // la barra spaziatrice sopra una riga: la figura grande si richiede ogni volta, anche un attimo dopo un fallimento
        var f = new FigureChieste<Figura>();
        f.Arrivata("foto.jpg|1024", null, T0);
        Assert.Equal(FigureChieste<Figura>.Stato.MancataDaPoco, f.Guarda("foto.jpg|1024", T0 + 10, out _));
        Assert.Equal(FigureChieste<Figura>.Stato.DaChiedere, f.Guarda("foto.jpg|1024", T0 + 10, out _, subito: true));
        // se pero' c'e' gia' non si richiede niente
        var figura = new Figura();
        f.Arrivata("foto.jpg|1024", figura, T0 + 500);
        Assert.Equal(FigureChieste<Figura>.Stato.Pronta, f.Guarda("foto.jpg|1024", T0 + 501, out var presa, subito: true));
        Assert.Same(figura, presa);
    }

    [Fact]
    public void DueRichiesteInsieme_IlFallimentoDiUnaNonCancellaLaFiguraDellAltra()
    {
        var f = new FigureChieste<Figura>();
        var figura = new Figura();
        f.Arrivata("foto.jpg|72", figura, T0);
        f.Arrivata("foto.jpg|72", null, T0 + 5);               // la seconda richiesta, partita insieme, e' fallita
        Assert.Equal(FigureChieste<Figura>.Stato.Pronta, f.Guarda("foto.jpg|72", T0 + 6, out var presa));
        Assert.Same(figura, presa);
        // una figura piu' nuova invece prende il posto di quella di prima
        var nuova = new Figura();
        f.Arrivata("foto.jpg|72", nuova, T0 + 10);
        f.Guarda("foto.jpg|72", T0 + 11, out presa);
        Assert.Same(nuova, presa);
    }

    [Fact]
    public void LOrologioCheTornaIndietro_NonLasciaUnaFiguraMancataPerSempre()
    {
        // (l'orologio dei millisecondi riparte quando il computer si riaccende dalla sospensione su certi PC)
        var f = new FigureChieste<Figura>();
        f.Arrivata("foto.jpg|1024", null, T0);
        Assert.Equal(FigureChieste<Figura>.Stato.DaChiedere, f.Guarda("foto.jpg|1024", T0 - 60_000, out _));
    }

    [Fact]
    public void NonCresceSenzaFine_EDaTantiFiliNonSiRompe()
    {
        var f = new FigureChieste<Figura>();
        var errori = new System.Collections.Concurrent.ConcurrentQueue<Exception>();
        var fili = Enumerable.Range(0, 6).Select(n => new Thread(() =>
        {
            try
            {
                for (int i = 0; i < 2000; i++)
                {
                    var chiave = $"cosa{n}_{i}|72";
                    f.Guarda(chiave, T0 + i, out _);
                    f.Arrivata(chiave, i % 3 == 0 ? null : new Figura(), T0 + i);
                    f.Guarda(chiave, T0 + i + 1, out _, subito: i % 2 == 0);
                }
            }
            catch (Exception e) { errori.Enqueue(e); }
        })).ToList();
        fili.ForEach(t => t.Start());
        fili.ForEach(t => Assert.True(t.Join(TimeSpan.FromSeconds(60))));
        Assert.Empty(errori);
        Assert.True(f.Quante <= FigureChieste<Figura>.Massimo + 6, $"ne tiene {f.Quante}");
    }
}
