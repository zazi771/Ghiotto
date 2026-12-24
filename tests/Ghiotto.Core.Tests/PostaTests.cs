using Ghiotto.Core;
using MimeKit;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace Ghiotto.Core.Tests;

public class PostaTests : IDisposable
{
    static readonly DateTime Ora = new(2026, 12, 15, 10, 0, 0);
    readonly string dir = Path.Combine(Path.GetTempPath(), "ghiotto_posta_" + Guid.NewGuid().ToString("N"));
    readonly string profilo, inbox, cestino, imap, allegati;
    readonly Posta posta;

    public PostaTests()
    {
        profilo = Path.Combine(dir, "Profiles", "abcd.default-release");
        var locali = Path.Combine(profilo, "Mail", "Local Folders");
        Directory.CreateDirectory(locali);
        inbox = Path.Combine(locali, "Inbox");
        cestino = Path.Combine(locali, "Trash");
        File.WriteAllText(inbox + ".msf", "");
        File.WriteAllText(cestino + ".msf", "");
        var imapDir = Path.Combine(profilo, "ImapMail", "imap.esempio.it");
        Directory.CreateDirectory(imapDir);
        imap = Path.Combine(imapDir, "INBOX");                 // senza .msf: riconosciuto da "From "
        File.WriteAllText(Path.Combine(imapDir, "msgFilterRules.dat"), "version=\"9\"\n");
        allegati = Path.Combine(dir, "allegati");

        ScriviMbox(inbox, false, Referto(), HtmlSoltanto(), Auguri(), Vecchio());
        ScriviMbox(cestino, false, Msg("<cestino@x>", "Spam Spa", "Referto falso", "falso referto da buttare", Ora.AddDays(-1)));
        ScriviMbox(imap, false, Msg("<imap1@x>", "Comune di Genova", "Tassa rifiuti", "pagamento TARI scadenza", Ora.AddDays(-3)));

        posta = new Posta(Path.Combine(dir, "indice.db"), allegati, () => Ora);
    }

    public void Dispose() { posta.Dispose(); try { Directory.Delete(dir, true); } catch { } }

    // ---------------------------------------------------------------- messaggi finti

    static byte[] PdfConTesto(string testo)
    {
        var b = new PdfDocumentBuilder();
        var pagina = b.AddPage(PageSize.A4);
        var font = b.AddStandard14Font(Standard14Font.Helvetica);
        pagina.AddText(testo, 12, new PdfPoint(25, 700), font);
        return b.Build();
    }

    static MimeMessage Msg(string id, string da, string oggetto, string testo, DateTime data)
    {
        var m = new MimeMessage();
        m.From.Add(new MailboxAddress(da, "mittente@esempio.it"));
        m.To.Add(new MailboxAddress("Papà", "papa@esempio.it"));
        m.Subject = oggetto; m.MessageId = id.Trim('<', '>'); m.Date = new DateTimeOffset(data);
        m.Body = new TextPart("plain") { Text = testo };
        return m;
    }

    static MimeMessage Referto()
    {
        var m = Msg("<referto@ospedale>", "Ospedale San Martino", "Esami del sangue: referti disponibili",
            "Gentile signore, in allegato trova il documento richiesto.", Ora.AddDays(-2));
        var bb = new BodyBuilder { TextBody = "Gentile signore, in allegato trova il documento richiesto." };
        var a = (MimePart)bb.Attachments.Add("esito.pdf", PdfConTesto("Emocromo completo: valori riportati"), new ContentType("application", "pdf"));
        a.FileName = "../Esito: 2026.pdf";                     // nome "cattivo" dal mittente
        m.Body = bb.ToMessageBody();
        return m;
    }

    static MimeMessage HtmlSoltanto()
    {
        var m = Msg("<banca@x>", "", "Comunicazione", "", Ora.AddDays(-5));
        m.From.Clear(); m.From.Add(new MailboxAddress("", "avvisi@banca.it"));
        m.Body = new TextPart("html") { Text = "<html><body><p>Il suo <b>estratto conto</b> &egrave; disponibile.</p><script>var x='nascosto';</script></body></html>" };
        return m;
    }

    static MimeMessage Auguri() => Msg("<auguri@x>", "Mario Rossi", "Auguri di Natale", "Tanti auguri a te e famiglia", Ora.AddDays(-1));
    static MimeMessage Vecchio() => Msg("<vecchio@x>", "Ospedale", "Referto antico", "referto di tanto tempo fa", Ora.AddYears(-20));

    static void ScriviMbox(string file, bool aggiungi, params MimeMessage[] messaggi)
    {
        using var s = new FileStream(file, aggiungi ? FileMode.Append : FileMode.Create);
        var opz = FormatOptions.Default.Clone(); opz.NewLineFormat = NewLineFormat.Unix;
        foreach (var m in messaggi)
        {
            s.Write(System.Text.Encoding.ASCII.GetBytes("From - Mon Dec 14 10:00:00 2026\n"));
            m.WriteTo(opz, s);
            s.Write("\n"u8);
        }
    }

    // ---------------------------------------------------------------- test

    [Fact]
    public void FileMbox_Salta_Cestino_E_File_Non_Mbox()
    {
        var f = Posta.FileMbox(profilo).Select(Path.GetFileName).ToList();
        Assert.Contains("Inbox", f);
        Assert.Contains("INBOX", f);
        Assert.DoesNotContain("Trash", f);
        Assert.DoesNotContain("msgFilterRules.dat", f);
        Assert.DoesNotContain("Inbox.msf", f);
    }

    [Fact]
    public void Destinatario_SiTrova_ECercaTutteRestringe()
    {
        posta.Indicizza(profilo);
        // ogni messaggio finto e' indirizzato a "Papà <papa@esempio.it>": il destinatario ora e' nell'indice
        Assert.NotEmpty(posta.CercaTutte("papa"));
        // tutte le parole: "tari" + "papa" c'e', "tari" + "referto" no (non si allarga a "almeno una")
        Assert.Single(posta.CercaTutte("tari papa"));
        Assert.Empty(posta.CercaTutte("tari referto"));
    }

    [Fact]
    public void IndiceVecchio_SiRifaDaCapo()
    {
        posta.Indicizza(profilo);
        var file = Path.Combine(dir, "indice.db");
        posta.Dispose();
        using (var c = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={file}"))
        { c.Open(); using var k = c.CreateCommand(); k.CommandText = "PRAGMA user_version = 1"; k.ExecuteNonQuery(); }
        using var p2 = new Posta(file, allegati, () => Ora);
        Assert.Empty(p2.Cerca("tari"));                       // vuoto: si rifa'
        Assert.Equal(4, p2.Indicizza(profilo));
        Assert.Single(p2.CercaTutte("tari papa"));
    }

    [Fact]
    public void Indicizza_E_Trova_Il_Referto()
    {
        Assert.Equal(4, posta.Indicizza(profilo));            // referto, html, auguri, tari (vecchio e cestino no)
        Assert.Equal(4, posta.Quanti());

        var l = posta.Cerca("è arrivato il referto?");
        Assert.NotEmpty(l);
        var m = l[0];
        Assert.Equal("Esami del sangue: referti disponibili", m.Oggetto);
        Assert.Equal("Ospedale San Martino", m.Mittente);
        Assert.Equal(Ora.AddDays(-2), m.Data);
        Assert.Equal(new[] { "../Esito: 2026.pdf" }, m.Allegati);
        Assert.DoesNotContain(l, x => x.Oggetto.Contains("falso") || x.Oggetto.Contains("antico"));

        // allegato estratto nella cartella, nome ripulito
        Assert.NotNull(m.FileDaAprire);
        Assert.StartsWith(allegati, m.FileDaAprire);
        Assert.True(File.Exists(m.FileDaAprire));
        Assert.Equal("Esito_ 2026.pdf", Path.GetFileName(m.FileDaAprire));   // niente percorsi ne' caratteri strani
        var byte_ = File.ReadAllBytes(m.FileDaAprire!);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(byte_, 0, 4));

        // la seconda volta riusa lo stesso file
        Assert.Equal(m.FileDaAprire, posta.Cerca("c'è la mail dell'ospedale?")[0].FileDaAprire);
    }

    [Fact]
    public void Testo_Del_Pdf_E_Html_Si_Cercano()
    {
        posta.Indicizza(profilo);
        var l = posta.Cerca("mi hanno mandato l'emocromo?");
        Assert.Single(l);
        Assert.Equal("Esami del sangue: referti disponibili", l[0].Oggetto);

        var h = posta.Cerca("è arrivato l'estratto conto della banca?");
        Assert.NotEmpty(h);
        Assert.Equal("Comunicazione", h[0].Oggetto);
        Assert.Equal("avvisi@banca.it", h[0].Mittente);       // senza nome: l'indirizzo
        Assert.Null(h[0].FileDaAprire);
        Assert.Empty(h[0].Allegati);

        Assert.Empty(posta.Cerca("nascosto"));                 // lo script dell'HTML non conta
        Assert.Empty(posta.Cerca("falso"));                    // cestino ignorato
        Assert.Equal("Auguri di Natale", posta.Cerca("Mario Rossi mi ha scritto?")[0].Oggetto);
    }

    [Fact]
    public void Senza_Parole_Utili_Restituisce_Le_Piu_Recenti()
    {
        posta.Indicizza(profilo);
        var l = posta.Cerca("è arrivata posta?", 2);
        Assert.Equal(2, l.Count);
        Assert.Equal("Auguri di Natale", l[0].Oggetto);
    }

    [Fact]
    public void Reindicizza_Solo_I_Nuovi_E_Niente_Doppioni()
    {
        Assert.Equal(4, posta.Indicizza(profilo));
        Assert.Equal(0, posta.Indicizza(profilo));            // niente di nuovo

        ScriviMbox(inbox, true, Msg("<nuovo@x>", "Studio Dentistico", "Promemoria visita", "la aspettiamo giovedi", Ora));
        Assert.Equal(1, posta.Indicizza(profilo));
        Assert.Equal(5, posta.Quanti());
        Assert.Equal("Promemoria visita", posta.Cerca("il dentista?")[0].Oggetto);

        // stesso Message-ID in un'altra cartella: non si duplica
        ScriviMbox(imap, true, Auguri());
        Assert.Equal(0, posta.Indicizza(profilo));
        Assert.Equal(5, posta.Quanti());
        Assert.Single(posta.Cerca("auguri"));

        // un messaggio senza Message-ID; poi lo si "ritocca" sul posto: se si rileggesse da capo diventerebbe un doppione
        var senzaId = Msg("<x@x>", "Anonimo", "Oggetto AAAA", "senza identificativo", Ora);
        senzaId.Headers.Remove(HeaderId.MessageId);
        ScriviMbox(inbox, true, senzaId);
        Assert.Equal(1, posta.Indicizza(profilo));
        var testo = File.ReadAllText(inbox);
        File.WriteAllText(inbox, testo.Replace("Oggetto AAAA", "Oggetto BBBB"));
        ScriviMbox(inbox, true, Msg("<ultimo@x>", "Farmacia", "Ricetta pronta", "ricetta", Ora));
        Assert.Equal(1, posta.Indicizza(profilo));            // solo "Ricetta pronta": i byte vecchi non si rileggono
        Assert.Equal(7, posta.Quanti());
        Assert.Empty(posta.Cerca("BBBB"));

        // l'allegato si estrae ancora (offset giusti anche dopo l'aggiunta)
        Assert.NotNull(posta.Cerca("referto")[0].FileDaAprire);
    }

    [Fact]
    public void File_Compattato_Viene_Riletto()
    {
        posta.Indicizza(profilo);
        // Thunderbird compatta: via gli auguri e la banca, il file si accorcia
        ScriviMbox(inbox, false, Referto());
        posta.Indicizza(profilo);
        Assert.Equal(2, posta.Quanti());                      // referto + tari
        Assert.Empty(posta.Cerca("auguri natale"));
        var r = posta.Cerca("referto");
        Assert.Single(r);
        Assert.NotNull(r[0].FileDaAprire);                    // offset aggiornato dopo la rilettura
    }

    [Fact]
    public void Messaggi_Rovinati_Non_Fermano_Niente()
    {
        File.AppendAllText(inbox, "From - rotto\nquesta non e' una mail\n\nFrom - Mon Dec 14 10:00:00 2026\nSubject: =?utf-8?B?!!!rotto?=\nContent-Type: multipart/mixed; boundary=\"manca\"\n\n--manca\nContent-Type: application/pdf\nContent-Transfer-Encoding: base64\nContent-Disposition: attachment; filename=x.pdf\n\n%%%%non-base64\n");
        var n = posta.Indicizza(profilo);
        Assert.True(n >= 4);
        Assert.NotEmpty(posta.Cerca("referto"));
    }

    [Fact]
    public void Parole_E_Query()
    {
        Assert.Equal(new[] { "referto" }, Posta.Parole("È arrivato il referto?"));
        Assert.Equal(new[] { "dottore", "bianchi" }, Posta.Parole("c'è una mail del dottore Bianchi?"));
        Assert.Empty(Posta.Parole("mi hanno mandato una e-mail?"));
        Assert.Equal("(\"refert\"* OR \"referto\"*)", Posta.Query(new[] { "referto" }, true));
        Assert.Equal("\"asl\"* AND (\"analis\"* OR \"analisi\"*)", Posta.Query(new[] { "asl", "analisi" }, true));
    }

    [Fact]
    public void NomePulito_Toglie_Caratteri_Pericolosi()
    {
        Assert.Equal("passwd", Posta.NomePulito("../../etc/passwd"));
        Assert.Equal("a_b_.pdf", Posta.NomePulito("a:b?.pdf"));
        Assert.Equal("_CON.txt", Posta.NomePulito("CON.txt"));
        Assert.Equal("allegato", Posta.NomePulito("..."));
    }

    [Fact]
    public void Trova_Profilo_Da_Profiles_Ini()
    {
        var tb = Path.Combine(dir, "tb");
        Directory.CreateDirectory(Path.Combine(tb, "Profiles", "vecchio.default"));
        Directory.CreateDirectory(Path.Combine(tb, "Profiles", "nuovo.default-release"));
        File.WriteAllText(Path.Combine(tb, "profiles.ini"),
            "[Profile1]\nName=default\nIsRelative=1\nPath=Profiles/vecchio.default\nDefault=1\n\n" +
            "[Profile0]\nName=default-release\nIsRelative=1\nPath=Profiles/nuovo.default-release\n\n" +
            "[General]\nStartWithLastProfile=1\nVersion=2\n\n[Install6AFDA46A1A8AD48]\nDefault=Profiles/nuovo.default-release\nLocked=1\n");
        Assert.Equal(Path.GetFullPath(Path.Combine(tb, "Profiles", "nuovo.default-release")), Posta.TrovaProfiloThunderbird(tb));

        // senza sezione Install: quello con Default=1
        File.WriteAllText(Path.Combine(tb, "profiles.ini"),
            "[Profile0]\nName=a\nIsRelative=1\nPath=Profiles/nuovo.default-release\n\n[Profile1]\nName=b\nIsRelative=1\nPath=Profiles/vecchio.default\nDefault=1\n");
        Assert.Equal(Path.GetFullPath(Path.Combine(tb, "Profiles", "vecchio.default")), Posta.TrovaProfiloThunderbird(tb));

        Assert.Null(Posta.TrovaProfiloThunderbird(Path.Combine(dir, "non-esiste")));
    }

    [Theory]
    [InlineData("payapl", "paypal")]
    [InlineData("paipal", "paypal")]
    [InlineData("pyapal", "paypal")]
    [InlineData("ebya", "ebay")]
    [InlineData("estrato conto", "estratto conto")]
    [InlineData("paypal", "paypal")]
    [InlineData("enel", "enel")]
    [InlineData("pagam", "pagam")]          // inizio di una parola vera: resta com'e'
    public void Correggi_ConLeParoleDellaPosta(string scritto, string atteso)
    {
        ScriviMbox(inbox, true,
            Msg("<pp1@x>", "PayPal", "Ricevuta del pagamento a Enel Energia", "x", new DateTime(2026, 11, 15, 9, 0, 0)),
            Msg("<pp3@x>", "PayPal", "Estratto conto di ottobre", "x", new DateTime(2026, 10, 20, 9, 0, 0)),
            Msg("<eb1@x>", "eBay", "Il tuo ordine e' stato spedito", "x", new DateTime(2026, 12, 13, 9, 0, 0)));
        posta.Indicizza(profilo);
        Assert.Equal(atteso, posta.Correggi(scritto));
    }

    [Fact]
    public void PayPal_Non_Diventa_eBay_E_Periodo()
    {
        ScriviMbox(inbox, true,
            Msg("<pp1@x>", "PayPal", "Ricevuta del pagamento a Enel Energia", "Hai pagato 50 euro", new DateTime(2026, 11, 15, 9, 0, 0)),
            Msg("<pp2@x>", "PayPal", "Hai inviato un pagamento", "Hai pagato 24,90 euro", new DateTime(2026, 12, 3, 9, 0, 0)),
            Msg("<pp3@x>", "PayPal", "Estratto conto di ottobre", "Il tuo estratto conto", new DateTime(2026, 10, 20, 9, 0, 0)),
            Msg("<eb1@x>", "eBay", "Il tuo ordine e' stato spedito",
                "Hai pagato con PayPal. PayPal ti ha addebitato. Grazie per aver usato PayPal, PayPal, PayPal.", new DateTime(2026, 12, 13, 9, 0, 0)));
        posta.Indicizza(profilo);
        var l = posta.Cerca("paypal", 40);
        Assert.Equal(3, l.Count);
        Assert.All(l, m => Assert.Equal("PayPal", m.Mittente));
        Assert.Equal("Hai inviato un pagamento", l[0].Oggetto);           // la piu' recente in cima
        var nov = posta.Cerca("paypal", 40, new DateTime(2026, 11, 1), new DateTime(2026, 12, 1));
        Assert.Equal("Ricevuta del pagamento a Enel Energia", Assert.Single(nov).Oggetto);
        Assert.Equal("eBay", posta.Cerca("ebay")[0].Mittente);
    }

    // ---------------------------------------------------------------- leggere una mail senza aprirla (l'anteprima)

    [Fact]
    public void Leggi_DaChiAChiQuandoEIlTesto()
    {
        posta.Indicizza(profilo);
        var m = posta.Cerca("Mario Rossi")[0];
        var letta = m.Leggi!()!;
        Assert.Equal("Mario Rossi <mittente@esempio.it>", letta.Da);
        Assert.Equal("Papà <papa@esempio.it>", letta.A);
        Assert.Equal("Auguri di Natale", letta.Oggetto);
        Assert.Equal(m.Data, letta.Data);
        Assert.Equal("Tanti auguri a te e famiglia", letta.Testo);
        Assert.Empty(letta.Allegati);
    }

    [Fact]
    public void Leggi_ConAllegato_IlTestoEINomiDegliAllegati_SenzaEstrarli()
    {
        posta.Indicizza(profilo);
        // (leggera: la ricerca non tira fuori l'allegato della prima mail, come fa l'elenco mentre si scrive)
        var m = posta.CercaMentreScrive("ospedale").First(x => x.Allegati.Count > 0);
        var letta = m.Leggi!()!;
        Assert.Contains("in allegato trova il documento richiesto", letta.Testo);
        Assert.DoesNotContain("Emocromo", letta.Testo);                  // il testo del PDF non e' il testo della mail
        Assert.Equal(m.Allegati, letta.Allegati);
        Assert.False(Directory.Exists(allegati) && Directory.EnumerateFiles(allegati, "*", SearchOption.AllDirectories).Any(),
            "leggere la mail non deve tirare fuori gli allegati");
    }

    [Fact]
    public void Leggi_MailSoloPagina_IlTestoSenzaSegniNeProgrammi()
    {
        posta.Indicizza(profilo);
        var letta = posta.Cerca("estratto conto")[0].Leggi!()!;
        Assert.Equal("avvisi@banca.it", letta.Da);
        Assert.Contains("Il suo estratto conto è disponibile.", letta.Testo);
        Assert.DoesNotContain("nascosto", letta.Testo);
        Assert.DoesNotContain("<", letta.Testo);
    }

    [Fact]
    public void Leggi_TestoSpezzatoARighe_FormatFlowed_TornaInParagrafi()
    {
        var m = Msg("<flowed@x>", "Luigi Bianchi", "Pranzo di domenica", "", Ora.AddDays(-1));
        var parte = new TextPart("plain") { Text = "Ciao, domenica vi aspettiamo tutti a pranzo \nverso l'una, portate solo il dolce. \nA presto\n\nLuigi\n" };
        parte.ContentType.Parameters.Add("format", "flowed");
        m.Body = parte;
        ScriviMbox(inbox, true, m);
        posta.Indicizza(profilo);
        var letta = posta.Cerca("Luigi Bianchi")[0].Leggi!()!;
        Assert.Equal("Ciao, domenica vi aspettiamo tutti a pranzo verso l'una, portate solo il dolce. A presto\n\nLuigi", letta.Testo);
    }

    [Fact]
    public void Leggi_TestoSempliceDiDueRighe_EPaginaLunga_SiLeggeLaPagina()
    {
        var m = Msg("<avviso@x>", "Banca Sicura", "Novità sul conto", "", Ora.AddDays(-1));
        var lungo = string.Join(" ", Enumerable.Repeat("Dal mese prossimo cambiano le condizioni del conto corrente.", 12));
        var bb = new BodyBuilder { TextBody = "Per leggere questo messaggio serve un programma che mostra le pagine.", HtmlBody = "<html><body><p>" + lungo + "</p></body></html>" };
        m.Body = bb.ToMessageBody();
        ScriviMbox(inbox, true, m);
        posta.Indicizza(profilo);
        var letta = posta.Cerca("Banca Sicura")[0].Leggi!()!;
        Assert.StartsWith("Dal mese prossimo cambiano le condizioni", letta.Testo);
        Assert.DoesNotContain("serve un programma", letta.Testo);
    }

    [Fact]
    public void Leggi_SeIlFileDellaPostaNonCEPiu_RestaIlTestoMessoDaParte()
    {
        posta.Indicizza(profilo);
        var m = posta.Cerca("Mario Rossi")[0];
        File.Delete(inbox);
        var letta = m.Leggi!()!;
        Assert.Equal("Auguri di Natale", letta.Oggetto);
        Assert.Equal("Mario Rossi", letta.Da);                           // (il nome che c'era nell'elenco)
        Assert.Contains("Tanti auguri", letta.Testo);
    }

    [Fact]
    public void Leggi_SeIlFileEStatoRifatto_NonMostraUnAltraMail()
    {
        posta.Indicizza(profilo);
        var m = posta.Cerca("Mario Rossi")[0];
        // Thunderbird ha "compattato" la cartella: allo stesso punto adesso c'e' un altro messaggio
        ScriviMbox(inbox, false, Msg("<altro1@x>", "Uno Qualunque", "Tutt'altro", new string('x', 4000), Ora), Msg("<altro2@x>", "Due Qualunque", "Altro ancora", new string('y', 4000), Ora),
            Msg("<altro3@x>", "Tre Qualunque", "E ancora", new string('z', 4000), Ora), Msg("<altro4@x>", "Quattro Qualunque", "Ultimo", new string('w', 4000), Ora));
        var letta = m.Leggi!()!;
        Assert.Equal("Auguri di Natale", letta.Oggetto);
        Assert.Contains("Tanti auguri", letta.Testo);
        Assert.DoesNotContain("xxxx", letta.Testo);
        Assert.DoesNotContain("Qualunque", letta.Da);
    }

    [Fact]
    public void Leggi_NonScriveNiente_NeNellaPostaNeAltrove()
    {
        posta.Indicizza(profilo);
        // (prima si cerca - la ricerca tira fuori l'allegato della mail piu' recente, da sempre - poi si guarda che cosa cambia LEGGENDO)
        var trovate = posta.Cerca("referto", 40).Concat(posta.Cerca("auguri", 40)).Concat(posta.Cerca("estratto conto", 40)).ToList();
        Assert.True(trovate.Count >= 3);
        Dictionary<string, (long, DateTime)> Stato() => Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Where(f => !f.Contains("indice.db"))
            .ToDictionary(f => f, f => (new FileInfo(f).Length, File.GetLastWriteTimeUtc(f)));
        var prima = Stato();
        foreach (var m in trovate) Assert.False(string.IsNullOrWhiteSpace(m.Leggi!()!.Testo));
        Assert.Equal(prima, Stato());
    }

    [Theory]
    [InlineData("riga uno   \r\nriga due\t\r\n\r\n\r\n\r\n\r\nriga tre\r\n\r\n", "riga uno\nriga due\n\nriga tre")]
    [InlineData("\n\n  solo questo  \n\n", "solo questo")]
    [InlineData("", "")]
    [InlineData("a\rb", "a\nb")]
    public void DaLeggere_MetteInOrdine(string testo, string atteso) => Assert.Equal(atteso, Posta.DaLeggere(testo));

    [Fact]
    public void DaLeggere_UnTestoEnorme_SiFermaConITrePuntini()
    {
        var t = Posta.DaLeggere(new string('a', 500_000));
        Assert.True(t.Length < 61_000 && t.EndsWith("…\n" + Posta.Continua), t.Length.ToString());
        // (uno appena sotto il limite resta intero)
        Assert.Equal(59_000, Posta.DaLeggere(new string('a', 59_000)).Length);
    }

    [Fact]
    public void Apre_La_Mail_Come_Eml()
    {
        posta.Indicizza(profilo);
        var m = posta.Cerca("Mario Rossi")[0];
        var f = m.SalvaMail!();
        Assert.NotNull(f);
        Assert.EndsWith(".eml", f);
        var letto = MimeMessage.Load(f!);
        Assert.Equal("Auguri di Natale", letto.Subject);
        Assert.Contains("Tanti auguri", letto.TextBody);
    }

    // ---------------------------------------------------------------- una lettera sola (col tasto Email acceso si cerca dalla prima)
    [Fact]
    public void Parole_UnaLetteraSola_ELaParolaDaCercare_InUnaFraseNo()
    {
        Assert.Equal(new[] { "t" }, Posta.Parole("t"));
        Assert.Equal(new[] { "a" }, Posta.Parole("A"));            // anche quelle che in una frase sono vuote
        Assert.Equal(new[] { "5" }, Posta.Parole("5"));
        Assert.Equal(new[] { "vitamina" }, Posta.Parole("vitamina c"));
        Assert.Empty(Posta.Parole("a e"));
        Assert.Empty(Posta.Parole(""));
    }

    [Theory]
    [InlineData("t", "Tassa rifiuti")]                             // non "Auguri" ("Tanti auguri a te") ne' il referto ("trova"): li' sta nel testo
    [InlineData("g", "Tassa rifiuti")]                             // "Comune di Genova"; non il referto ("Gentile signore")
    [InlineData("o", "Esami del sangue: referti disponibili")]     // "Ospedale San Martino"
    [InlineData("n", "Auguri di Natale")]
    public void UnaLetteraSola_TrovaSoloChiScriveELOggetto(string lettera, string oggetto)
    {
        posta.Indicizza(profilo);
        foreach (var l in new[] { posta.CercaMentreScrive(lettera), posta.Cerca(lettera, 40), posta.Cerca($"\"{lettera}\"", 40) })
            Assert.Equal(oggetto, Assert.Single(l).Oggetto);
    }

    [Fact]
    public void UnaLetteraSola_PiuMail_LaPiuRecentePrima_ESenzaNienteSeNessunaCominciaCosi()
    {
        posta.Indicizza(profilo);
        // "Comunicazione" (5 giorni fa) e "Comune di Genova" (3 giorni fa)
        Assert.Equal(new[] { "Tassa rifiuti", "Comunicazione" }, posta.CercaMentreScrive("c").Select(m => m.Oggetto));
        Assert.Empty(posta.CercaMentreScrive("z"));
        // due lettere, come prima: dappertutto, anche nel testo
        Assert.Contains(posta.CercaMentreScrive("ta"), m => m.Oggetto == "Tassa rifiuti");
    }
}
