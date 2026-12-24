using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// Le frasi che dicono che un impegno si ripete (Ripetizioni.Trova): la regola capita, quello che resta della frase (l'ora, la
/// cosa, il giorno da cui comincia), fino a quando. E le frasi che NON devono diventare una ripetizione.
/// </summary>
public class RipetizioniFraseTests
{
    static readonly DateTime Ora = new(2026, 12, 23, 10, 0, 0);       // mercoledi'

    /// <summary>Quello che Trova ha capito, in una riga: regola | resto [| fino=...] [| per=...] [| da=...] [| parte=...].</summary>
    static string Capito(string frase, bool ancheSenzaRegola = false)
    {
        var r = Ripetizioni.Trova(frase, ancheSenzaRegola);
        if (r == null) return "niente";
        if (!r.Chiesta) return "non chiesta";
        var s = (r.Regola?.Scritta() ?? "-") + " | " + r.Resto;
        if (r.Fino != null) s += " | fino=" + r.Fino;
        if (r.Per is var (n, u)) s += $" | per={n}{u}";
        if (r.Da != null) s += " | da=" + r.Da;
        if (r.Parte != null) s += " | parte=" + r.Parte;
        return s;
    }

    // ------------------------------------------------------------ ogni giorno
    [Theory]
    [InlineData("ogni giorno alle 8 la pastiglia", "FREQ=DAILY | alle 8 la pastiglia")]
    [InlineData("Ogni giorno alle 8 la pastiglia.", "FREQ=DAILY | alle 8 la pastiglia")]
    [InlineData("tutti i giorni alle 8 devo prendere la pastiglia", "FREQ=DAILY | alle 8 devo prendere la pastiglia")]
    [InlineData("ricordami di prendere la pastiglia tutti i giorni alle 8", "FREQ=DAILY | ricordami di prendere la pastiglia alle 8")]
    [InlineData("devo misurare la pressione ogni giorno alle sette e mezza", "FREQ=DAILY | devo misurare la pressione alle sette e mezza")]
    [InlineData("ogni santo giorno alle 7 la pressione", "FREQ=DAILY | alle 7 la pressione")]
    [InlineData("tutti i giorni della settimana alle 13 il pranzo", "FREQ=DAILY | alle 13 il pranzo")]
    [InlineData("ogni giorno prendo la pastiglia", "FREQ=DAILY | prendo la pastiglia")]
    [InlineData("la pastiglia ogni giorno", "FREQ=DAILY | la pastiglia")]
    public void OgniGiorno(string frase, string atteso) => Assert.Equal(atteso, Capito(frase));

    // (non chiesto dall'utente ma accettato dal capo: "ogni mattina", "ogni sera" = ogni giorno, con la parte del giorno)
    [Theory]
    [InlineData("ogni mattina alle 8 la pastiglia", "FREQ=DAILY | di mattina alle 8 la pastiglia | parte=am")]
    [InlineData("ogni sera alle 8 la pastiglia", "FREQ=DAILY | di sera alle 8 la pastiglia | parte=pm")]
    [InlineData("tutte le sere alle 9 le gocce", "FREQ=DAILY | di sera alle 9 le gocce | parte=pm")]
    // (senza un'ora, "di mattina" non resta nella frase: e' in Parte, per l'ora detta dopo)
    [InlineData("tutte le mattine misuro la pressione", "FREQ=DAILY | misuro la pressione | parte=am")]
    [InlineData("ogni sera devo prendere le gocce", "FREQ=DAILY | devo prendere le gocce | parte=pm")]
    [InlineData("ogni sabato sera la pizza", "FREQ=WEEKLY;BYDAY=SA | la pizza | parte=pm")]
    [InlineData("ogni pomeriggio alle 4 la merenda", "FREQ=DAILY | di sera alle 4 la merenda | parte=pm")]
    [InlineData("ogni notte alle 2 la medicina", "FREQ=DAILY | di notte alle 2 la medicina | parte=notte")]
    public void OgniMattinaOgniSera(string frase, string atteso) => Assert.Equal(atteso, Capito(frase));

    // ------------------------------------------------------------ i giorni della settimana
    [Theory]
    [InlineData("ogni lunedì alle 9 ho la ginnastica", "FREQ=WEEKLY;BYDAY=MO | alle 9 ho la ginnastica")]
    [InlineData("ogni lunedi alle 9 ho la ginnastica", "FREQ=WEEKLY;BYDAY=MO | alle 9 ho la ginnastica")]
    [InlineData("tutti i lunedì alle 9 la ginnastica", "FREQ=WEEKLY;BYDAY=MO | alle 9 la ginnastica")]
    [InlineData("ho la ginnastica ogni lunedì alle 9", "FREQ=WEEKLY;BYDAY=MO | ho la ginnastica alle 9")]
    [InlineData("ogni martedì vado al mercato", "FREQ=WEEKLY;BYDAY=TU | vado al mercato")]
    [InlineData("tutte le domeniche alle 11 la messa", "FREQ=WEEKLY;BYDAY=SU | alle 11 la messa")]
    [InlineData("tutti i sabati alle 10 il mercato", "FREQ=WEEKLY;BYDAY=SA | alle 10 il mercato")]
    [InlineData("ogni lunedì e giovedì alle 18 vado in palestra", "FREQ=WEEKLY;BYDAY=MO,TH | alle 18 vado in palestra")]
    [InlineData("tutti i lunedì e i giovedì alle 18 la palestra", "FREQ=WEEKLY;BYDAY=MO,TH | alle 18 la palestra")]
    [InlineData("ogni lunedì e ogni giovedì alle 18 la palestra", "FREQ=WEEKLY;BYDAY=MO,TH | alle 18 la palestra")]
    [InlineData("ogni lunedì, mercoledì e venerdì alle 10 la fisioterapia", "FREQ=WEEKLY;BYDAY=MO,WE,FR | alle 10 la fisioterapia")]
    [InlineData("tutti i sabati e le domeniche alle 10 la passeggiata", "FREQ=WEEKLY;BYDAY=SA,SU | alle 10 la passeggiata")]
    [InlineData("ogni sabato sera alle 8 la pizza", "FREQ=WEEKLY;BYDAY=SA | di sera alle 8 la pizza | parte=pm")]
    [InlineData("tutti i lunedì mattina alle 9 il prelievo", "FREQ=WEEKLY;BYDAY=MO | di mattina alle 9 il prelievo | parte=am")]
    public void GiorniDellaSettimana(string frase, string atteso) => Assert.Equal(atteso, Capito(frase));

    [Theory]
    [InlineData("dal lunedì al venerdì alle 8 la pastiglia", "FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR | alle 8 la pastiglia")]
    [InlineData("tutti i giorni dal lunedì al venerdì alle 7 la sveglia", "FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR | alle 7 la sveglia")]
    [InlineData("dal lunedì al sabato alle 13 il pranzo", "FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR,SA | alle 13 il pranzo")]
    [InlineData("la pastiglia alle 8 dal lunedì al venerdì", "FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR | la pastiglia alle 8")]
    [InlineData("dal venerdì alla domenica alle 20 la cena fuori", "FREQ=WEEKLY;BYDAY=FR,SA,SU | alle 20 la cena fuori")]
    [InlineData("dal lunedì alla domenica alle 8 la pastiglia", "FREQ=DAILY | alle 8 la pastiglia")]
    [InlineData("ogni settimana da lunedì a venerdì alle 8 la pastiglia", "FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR | alle 8 la pastiglia")]
    public void DalLunediAlVenerdi(string frase, string atteso) => Assert.Equal(atteso, Capito(frase));

    // ------------------------------------------------------------ ogni settimana, una si' e una no
    [Theory]
    [InlineData("ogni settimana il lunedì alle 9 la ginnastica", "FREQ=WEEKLY;BYDAY=MO | alle 9 la ginnastica")]
    [InlineData("tutte le settimane di martedì alle 10 il mercato", "FREQ=WEEKLY;BYDAY=TU | alle 10 il mercato")]
    [InlineData("il giovedì ogni settimana alle 15 le carte", "FREQ=WEEKLY;BYDAY=TH | alle 15 le carte")]
    [InlineData("ogni settimana il lunedì e il giovedì alle 18 la palestra", "FREQ=WEEKLY;BYDAY=MO,TH | alle 18 la palestra")]
    [InlineData("ogni settimana ho la ginnastica", "FREQ=WEEKLY | ho la ginnastica")]
    [InlineData("ogni sette giorni la puntura", "FREQ=WEEKLY | la puntura")]
    [InlineData("ogni due settimane il martedì alle 10 la fisioterapia", "FREQ=WEEKLY;INTERVAL=2;BYDAY=TU | alle 10 la fisioterapia")]
    [InlineData("ogni 2 settimane di martedì alle 10 la fisioterapia", "FREQ=WEEKLY;INTERVAL=2;BYDAY=TU | alle 10 la fisioterapia")]
    [InlineData("ogni 15 giorni il sabato alle 9 il parrucchiere", "FREQ=WEEKLY;INTERVAL=2;BYDAY=SA | alle 9 il parrucchiere")]
    [InlineData("ogni quindici giorni vado dal parrucchiere", "FREQ=WEEKLY;INTERVAL=2 | vado dal parrucchiere")]
    [InlineData("ogni quattordici giorni la puntura", "FREQ=WEEKLY;INTERVAL=2 | la puntura")]
    [InlineData("una settimana sì e una no il giovedì alle 15 le carte", "FREQ=WEEKLY;INTERVAL=2;BYDAY=TH | alle 15 le carte")]
    [InlineData("una settimana si e una no il giovedi alle 15 le carte", "FREQ=WEEKLY;INTERVAL=2;BYDAY=TH | alle 15 le carte")]
    [InlineData("il martedì una settimana sì e una no alle 10 la fisioterapia", "FREQ=WEEKLY;INTERVAL=2;BYDAY=TU | alle 10 la fisioterapia")]
    [InlineData("ogni lunedì una settimana sì e una no alle 10 la fisioterapia", "FREQ=WEEKLY;INTERVAL=2;BYDAY=MO | alle 10 la fisioterapia")]
    public void OgniSettimana_UnaSiEUnaNo(string frase, string atteso) => Assert.Equal(atteso, Capito(frase));

    // ------------------------------------------------------------ ogni mese
    [Theory]
    [InlineData("il 5 di ogni mese pago l'affitto", "FREQ=MONTHLY;BYMONTHDAY=5 | pago la affitto")]
    [InlineData("ogni 5 del mese alle 9 l'affitto", "FREQ=MONTHLY;BYMONTHDAY=5 | alle 9 la affitto")]
    [InlineData("ogni mese il 27 ritiro la pensione", "FREQ=MONTHLY;BYMONTHDAY=27 | ritiro la pensione")]
    [InlineData("tutti i mesi il 27 ritiro la pensione", "FREQ=MONTHLY;BYMONTHDAY=27 | ritiro la pensione")]
    [InlineData("il cinque di ogni mese l'affitto", "FREQ=MONTHLY;BYMONTHDAY=5 | la affitto")]
    [InlineData("il 10 ogni mese la rata", "FREQ=MONTHLY;BYMONTHDAY=10 | la rata")]
    [InlineData("il primo di ogni mese la bolletta", "FREQ=MONTHLY;BYMONTHDAY=1 | la bolletta")]
    [InlineData("ogni primo del mese la bolletta", "FREQ=MONTHLY;BYMONTHDAY=1 | la bolletta")]
    [InlineData("l'8 di ogni mese il controllo", "FREQ=MONTHLY;BYMONTHDAY=8 | il controllo")]
    [InlineData("il 31 di ogni mese la lettura del gas", "FREQ=MONTHLY;BYMONTHDAY=31 | la lettura del gas")]
    [InlineData("ogni mese pago l'affitto", "FREQ=MONTHLY | pago la affitto")]
    public void OgniMese(string frase, string atteso) => Assert.Equal(atteso, Capito(frase));

    // (non chiesto dall'utente ma accettato dal capo: "ogni fine mese" = l'ultimo giorno di ogni mese)
    [Theory]
    [InlineData("ogni fine mese pago la colf", "FREQ=MONTHLY;BYMONTHDAY=31 | pago la colf")]
    [InlineData("alla fine di ogni mese pago la colf", "FREQ=MONTHLY;BYMONTHDAY=31 | pago la colf")]
    [InlineData("l'ultimo giorno di ogni mese la lettura del gas", "FREQ=MONTHLY;BYMONTHDAY=31 | la lettura del gas")]
    public void OgniFineMese(string frase, string atteso) => Assert.Equal(atteso, Capito(frase));

    // ------------------------------------------------------------ ogni anno
    [Theory]
    [InlineData("ogni anno il 3 marzo il compleanno di Giulia", "FREQ=YEARLY;BYMONTH=3;BYMONTHDAY=3 | il compleanno di giulia")]
    [InlineData("il 3 marzo di ogni anno il compleanno di Giulia", "FREQ=YEARLY;BYMONTH=3;BYMONTHDAY=3 | il compleanno di giulia")]
    [InlineData("tutti gli anni il 15 giugno l'anniversario", "FREQ=YEARLY;BYMONTH=6;BYMONTHDAY=15 | la anniversario")]
    [InlineData("ogni 25 dicembre il pranzo dai nonni", "FREQ=YEARLY;BYMONTH=12;BYMONTHDAY=25 | il pranzo dai nonni")]
    [InlineData("ogni anno il 29 febbraio il compleanno di Ugo", "FREQ=YEARLY;BYMONTH=2;BYMONTHDAY=29 | il compleanno di ugo")]
    [InlineData("ogni anno il primo maggio la gita", "FREQ=YEARLY;BYMONTH=5;BYMONTHDAY=1 | la gita")]
    [InlineData("ogni anno pago il bollo", "FREQ=YEARLY | pago il bollo")]
    [InlineData("il compleanno di Giulia è il 3 marzo, tutti gli anni", "FREQ=YEARLY;BYMONTH=3;BYMONTHDAY=3 | il compleanno di giulia e")]
    // (il giorno detto lontano da "ogni anno" resta nella frase: e' quello da cui comincia, e dice anche il giorno della regola)
    [InlineData("il 3 marzo è il compleanno di Giulia, ogni anno", "FREQ=YEARLY | il 3 marzo e il compleanno di giulia")]
    public void OgniAnno(string frase, string atteso) => Assert.Equal(atteso, Capito(frase));

    // ------------------------------------------------------------ da quando
    [Theory]
    [InlineData("da lunedì prossimo ogni giorno alle 8 la pastiglia", "FREQ=DAILY | lunedi prossimo alle 8 la pastiglia")]
    [InlineData("ogni giorno alle 8 la pastiglia da domani", "FREQ=DAILY | alle 8 la pastiglia domani")]
    [InlineData("da domani ogni mattina alle 8 la pastiglia", "FREQ=DAILY | domani di mattina alle 8 la pastiglia | parte=am")]
    [InlineData("ogni lunedì alle 9 la ginnastica a partire dal 12 gennaio", "FREQ=WEEKLY;BYDAY=MO | alle 9 la ginnastica il 12 gennaio")]
    [InlineData("ogni lunedì alle 9 la ginnastica a cominciare da lunedì 11 gennaio", "FREQ=WEEKLY;BYDAY=MO | alle 9 la ginnastica lunedi 11 gennaio")]
    [InlineData("dall'8 gennaio ogni giorno alle 9 le gocce", "FREQ=DAILY | il 8 gennaio alle 9 le gocce")]
    [InlineData("ogni lunedì alle 9 la ginnastica da gennaio", "FREQ=WEEKLY;BYDAY=MO | alle 9 la ginnastica | da=gennaio")]
    [InlineData("ogni giorno alle 8 la pastiglia dalla settimana prossima", "FREQ=DAILY | alle 8 la pastiglia | da=settimana")]
    [InlineData("dal mese prossimo ogni lunedì alle 9 la piscina", "FREQ=WEEKLY;BYDAY=MO | alle 9 la piscina | da=mese")]
    [InlineData("dall'anno prossimo ogni lunedì alle 9 la piscina", "FREQ=WEEKLY;BYDAY=MO | alle 9 la piscina | da=anno")]
    [InlineData("ogni due settimane da martedì alle 10 la fisioterapia", "FREQ=WEEKLY;INTERVAL=2 | martedi alle 10 la fisioterapia")]
    public void DaQuando(string frase, string atteso) => Assert.Equal(atteso, Capito(frase));

    // ------------------------------------------------------------ fino a quando
    [Theory]
    [InlineData("ogni giorno alle 8 l'antibiotico fino a venerdì", "FREQ=DAILY | alle 8 la antibiotico | fino=venerdi")]
    [InlineData("ogni giorno alle 8 l'antibiotico fino al 30 marzo", "FREQ=DAILY | alle 8 la antibiotico | fino=30 marzo")]
    [InlineData("fino al 30 marzo prendo l'antibiotico ogni giorno alle 8", "FREQ=DAILY | prendo la antibiotico alle 8 | fino=30 marzo")]
    [InlineData("ogni giorno alle 8 la pastiglia fino a Natale", "FREQ=DAILY | alle 8 la pastiglia | fino=natale")]
    [InlineData("ogni lunedì alle 9 la ginnastica fino a fine mese", "FREQ=WEEKLY;BYDAY=MO | alle 9 la ginnastica | fino=fine mese")]
    [InlineData("ogni lunedì alle 9 la ginnastica fino alla fine dell'anno", "FREQ=WEEKLY;BYDAY=MO | alle 9 la ginnastica | fino=fine delle anno")]
    [InlineData("ogni lunedì alle 9 la ginnastica fino a giugno", "FREQ=WEEKLY;BYDAY=MO | alle 9 la ginnastica | fino=giugno")]
    [InlineData("ogni giorno fino all'8 marzo alle 8 le gocce", "FREQ=DAILY | alle 8 le gocce | fino=8 marzo")]
    [InlineData("ogni giorno alle 8 le gocce fino al 10", "FREQ=DAILY | alle 8 le gocce | fino=10")]
    [InlineData("ogni giorno alle 8 le gocce sino a domenica prossima", "FREQ=DAILY | alle 8 le gocce | fino=domenica prossima")]
    [InlineData("ogni giorno alle 8 l'antibiotico per 10 giorni", "FREQ=DAILY | alle 8 la antibiotico | per=10g")]
    [InlineData("ogni giorno alle 8 l'antibiotico per due settimane", "FREQ=DAILY | alle 8 la antibiotico | per=2s")]
    [InlineData("per una settimana ogni sera alle 9 le gocce", "FREQ=DAILY | di sera alle 9 le gocce | per=1s | parte=pm")]
    [InlineData("ogni lunedì alle 9 la ginnastica per tre mesi", "FREQ=WEEKLY;BYDAY=MO | alle 9 la ginnastica | per=3m")]
    [InlineData("ogni giorno dal 3 al 10 alle 8 l'antibiotico", "FREQ=DAILY | il 3 alle 8 la antibiotico | fino=il 10")]
    [InlineData("ogni giorno dal 28 dicembre al 5 gennaio alle 8 l'antibiotico", "FREQ=DAILY | il 28 dicembre alle 8 la antibiotico | fino=il 5 gennaio")]
    [InlineData("ogni giorno da lunedì a venerdì alle 8 l'antibiotico", "FREQ=DAILY | lunedi alle 8 la antibiotico | fino=venerdi")]
    [InlineData("ogni giorno alle 8 la pastiglia per sempre", "FREQ=DAILY | alle 8 la pastiglia")]
    // ("fino alle 10" e' un'ora, non la fine della ripetizione)
    [InlineData("ogni giorno dalle 9 fino alle 10 la fisioterapia", "FREQ=DAILY | dalle 9 fino alle 10 la fisioterapia")]
    // (il titolo puo' avere "fino": non e' una data)
    [InlineData("ogni giorno alle 8 cammino fino al parco", "FREQ=DAILY | alle 8 cammino fino al parco")]
    public void FinoAQuando(string frase, string atteso) => Assert.Equal(atteso, Capito(frase));

    // ------------------------------------------------------------ si ripete, ma non in uno dei modi chiesti
    [Theory]
    [InlineData("ogni due giorni alle 8 la pastiglia")]
    [InlineData("ogni tre giorni la puntura")]
    [InlineData("ogni 10 giorni il controllo")]
    [InlineData("ogni tre settimane il parrucchiere")]
    [InlineData("ogni tre mesi il dentista")]
    [InlineData("ogni sei mesi il controllo dal dentista")]
    [InlineData("ogni due anni la revisione")]
    [InlineData("ogni due lunedì la riunione")]
    [InlineData("il primo lunedì del mese la riunione")]
    [InlineData("ogni primo lunedì del mese la riunione")]
    [InlineData("l'ultimo venerdì di ogni mese la cena")]
    [InlineData("ogni giorno tranne la domenica alle 8 la pastiglia")]
    [InlineData("tutti i giorni escluso il sabato alle 8 la pastiglia")]
    [InlineData("a giorni alterni alle 8 la pastiglia")]
    [InlineData("un giorno sì e uno no alle 8 la pastiglia")]
    [InlineData("due volte al giorno la pastiglia")]
    [InlineData("una volta al mese il controllo")]
    [InlineData("ogni ora le gocce")]
    [InlineData("tutti i fine settimana vado al mare")]
    [InlineData("ogni weekend vado al mare")]
    [InlineData("ogni giorno feriale alle 7 la sveglia")]
    [InlineData("ogni giorno alle 8 e ogni due mesi il controllo")]
    public void NonChiesta(string frase) => Assert.Equal("non chiesta", Capito(frase));

    // ------------------------------------------------------------ non e' una ripetizione
    [Theory]
    [InlineData("lunedì alle 9 ho la ginnastica")]
    [InlineData("il lunedì alle 9 ho la ginnastica")]
    [InlineData("domani alle 10 il dentista")]
    [InlineData("dal 3 al 10 sono in vacanza")]
    [InlineData("da lunedì a venerdì sono in vacanza")]
    [InlineData("dalle 9 alle 10 la fisioterapia domani")]
    [InlineData("ogni tanto mi gira la testa")]
    [InlineData("ogni volta che ti chiamo non rispondi")]
    [InlineData("in ogni caso domani alle 10 vado dal dentista")]
    [InlineData("il primo lunedì del mese prossimo ho la riunione")]
    [InlineData("tutte le volte")]
    [InlineData("solo questo")]
    [InlineData("cancella tutti gli appuntamenti di domani")]
    [InlineData("il compleanno di Giulia è il 3 marzo")]
    [InlineData("a fine mese pago l'affitto")]
    [InlineData("il 5 del mese prossimo pago l'affitto")]
    [InlineData("l'ultimo giorno del mese pago la colf")]
    [InlineData("venerdì ho il dentista e sabato il mercato")]
    [InlineData("tra due settimane ho il dentista")]
    [InlineData("fino a venerdì sono al mare")]
    [InlineData("per due settimane sono in vacanza")]
    [InlineData("domani porto tutti i documenti al commercialista")]
    public void NonSiRipete(string frase) => Assert.Equal("niente", Capito(frase));

    // ------------------------------------------------------------ la risposta che dice solo l'inizio o la fine
    [Theory]
    [InlineData("fino a marzo", "- |  | fino=marzo")]
    [InlineData("no, fino al 30 marzo", "- | no | fino=30 marzo")]
    [InlineData("da gennaio", "- |  | da=gennaio")]
    [InlineData("per due settimane", "- |  | per=2s")]
    [InlineData("ogni martedì", "FREQ=WEEKLY;BYDAY=TU | ")]
    public void SoloInizioOFine(string frase, string atteso) => Assert.Equal(atteso, Capito(frase, ancheSenzaRegola: true));

    [Theory]
    [InlineData("alle 10")]
    [InlineData("la piscina")]
    [InlineData("di sera")]
    [InlineData("sì")]
    public void SoloInizioOFine_AltreRisposte(string frase) => Assert.Equal("niente", Capito(frase, ancheSenzaRegola: true));

    // ------------------------------------------------------------ la fine come giorno
    [Theory]
    [InlineData("venerdi", "2026-12-25")]
    [InlineData("natale", "2026-12-25")]
    [InlineData("domani", "2026-12-24")]
    [InlineData("fine mese", "2026-12-31")]
    [InlineData("fine del mese", "2026-12-31")]
    [InlineData("mese prossimo", "2027-01-31")]
    [InlineData("fine anno", "2026-12-31")]
    [InlineData("fine delle anno", "2026-12-31")]
    [InlineData("fine settimana", "2026-12-27")]
    [InlineData("settimana prossima", "2027-01-03")]
    [InlineData("marzo", "2027-03-31")]
    [InlineData("fine marzo", "2027-03-31")]
    [InlineData("febbraio", "2027-02-28")]
    [InlineData("febbraio 2028", "2028-02-29")]
    [InlineData("dicembre", "2026-12-31")]
    [InlineData("30 marzo", "2027-03-30")]
    [InlineData("8 marzo", "2027-03-08")]
    [InlineData("10", "2027-01-10")]
    [InlineData("il 28", "2026-12-28")]
    [InlineData("dieci", "2027-01-10")]
    [InlineData("domenica prossima", "2026-12-27")]
    [InlineData("pasqua", "2027-03-28")]
    public void LeggiFine(string testo, string atteso) =>
        Assert.Equal(atteso, Ripetizioni.LeggiFine(testo, Ora)?.ToString("yyyy-MM-dd"));

    [Fact]
    public void LeggiFine_NonSiCapisce() => Assert.Null(Ripetizioni.LeggiFine("quando te lo dico", Ora));

    [Fact]
    public void Fine_PerTantoTempo_SiContaDallaPrimaVolta()
    {
        var prima = new DateOnly(2026, 12, 24);
        DateOnly? Per(int n, char u) => new Ripetizione(new Regola(Frequenza.Giorno), "") { Per = (n, u) }.Fine(prima, Ora);
        Assert.Equal(new DateOnly(2027, 1, 2), Per(10, 'g'));       // dieci giorni: dal 24 dicembre al 2 gennaio
        Assert.Equal(new DateOnly(2026, 12, 24), Per(1, 'g'));
        Assert.Equal(new DateOnly(2027, 1, 6), Per(2, 's'));
        Assert.Equal(new DateOnly(2027, 3, 23), Per(3, 'm'));
        Assert.Equal(new DateOnly(2027, 12, 23), Per(1, 'a'));
    }

    [Fact]
    public void Fine_IlGiornoDetto_E_IlPrimoCheNonVienePrimaDellaPrimaVolta()
    {
        DateOnly? Fino(string testo, DateOnly prima) => new Ripetizione(new Regola(Frequenza.Giorno), "") { Fino = testo }.Fine(prima, Ora);
        // "da lunedì (28) fino a venerdì": il venerdi' dopo quel lunedi', non quello di questa settimana
        Assert.Equal(new DateOnly(2027, 1, 1), Fino("venerdi", new DateOnly(2026, 12, 28)));
        Assert.Equal(new DateOnly(2026, 12, 25), Fino("venerdi", new DateOnly(2026, 12, 24)));
        // "dal 28 fino al 5": il 5 dopo il 28
        Assert.Equal(new DateOnly(2027, 1, 5), Fino("il 5", new DateOnly(2026, 12, 28)));
        // "da aprile fino al 30 marzo": il 30 marzo dell'anno dopo
        Assert.Equal(new DateOnly(2028, 3, 30), Fino("30 marzo", new DateOnly(2027, 4, 5)));
        Assert.Null(Fino("quando te lo dico", new DateOnly(2026, 12, 24)));
        Assert.Null(new Ripetizione(new Regola(Frequenza.Giorno), "").Fine(new DateOnly(2026, 12, 24), Ora));
    }

    [Theory]
    [InlineData("settimana", "2026-12-28")]
    [InlineData("mese", "2027-01-01")]
    [InlineData("anno", "2027-01-01")]
    [InlineData("gennaio", "2027-01-01")]
    [InlineData("dicembre", "2026-12-01")]
    [InlineData("novembre", "2027-11-01")]
    [InlineData("marzo 2028", "2028-03-01")]
    public void Dal(string da, string atteso) =>
        Assert.Equal(atteso, new Ripetizione(new Regola(Frequenza.Giorno), "") { Da = da }.Dal(Ora)?.ToString("yyyy-MM-dd"));

    // ------------------------------------------------------------ la prima volta
    static string? Prima(string regola, string? dal, string orario) =>
        Ripetizioni.PrimaVolta(Regola.Leggi(regola)!, dal == null ? null : DateOnly.Parse(dal), TimeSpan.Parse(orario), Ora)?.ToString("yyyy-MM-dd HH:mm");

    [Theory]
    // oggi e' mercoledi' 23 dicembre 2026, sono le 10
    [InlineData("FREQ=DAILY", null, "08:00", "2026-12-24 08:00")]                  // le 8 di oggi sono passate: da domani
    [InlineData("FREQ=DAILY", null, "11:00", "2026-12-23 11:00")]                  // le 11 devono ancora venire: da oggi
    [InlineData("FREQ=DAILY", null, "10:00", "2026-12-24 10:00")]                  // proprio adesso: da domani
    [InlineData("FREQ=DAILY", "2026-12-28", "08:00", "2026-12-28 08:00")]
    [InlineData("FREQ=DAILY", "2026-12-01", "11:00", "2026-12-23 11:00")]          // un inizio gia' passato: da oggi
    [InlineData("FREQ=WEEKLY;BYDAY=MO", null, "09:00", "2026-12-28 09:00")]
    [InlineData("FREQ=WEEKLY;BYDAY=WE", null, "09:00", "2026-12-30 09:00")]        // mercoledi' alle 9 e' passato: il prossimo
    [InlineData("FREQ=WEEKLY;BYDAY=WE", null, "11:00", "2026-12-23 11:00")]
    [InlineData("FREQ=WEEKLY;BYDAY=MO,TH", null, "18:00", "2026-12-24 18:00")]
    [InlineData("FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR", null, "08:00", "2026-12-24 08:00")]
    [InlineData("FREQ=WEEKLY;BYDAY=MO", "2027-01-12", "09:00", "2027-01-18 09:00")]   // dal 12 gennaio (martedi'): il primo lunedi' dopo
    // una settimana si' e una no: la prima e' il primo martedi' che viene, non quello tra due settimane
    [InlineData("FREQ=WEEKLY;INTERVAL=2;BYDAY=TU", null, "10:00", "2026-12-29 10:00")]
    [InlineData("FREQ=WEEKLY;INTERVAL=2;BYDAY=WE", null, "09:00", "2026-12-30 09:00")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=5", null, "09:00", "2027-01-05 09:00")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=31", null, "09:00", "2026-12-31 09:00")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=23", null, "09:00", "2027-01-23 09:00")]   // il 23 alle 9 e' passato: il mese dopo
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=23", null, "15:00", "2026-12-23 15:00")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=31", "2027-02-01", "09:00", "2027-02-28 09:00")]   // il 31 a febbraio: l'ultimo giorno
    [InlineData("FREQ=YEARLY;BYMONTH=3;BYMONTHDAY=3", null, "09:00", "2027-03-03 09:00")]
    [InlineData("FREQ=YEARLY;BYMONTH=2;BYMONTHDAY=29", null, "09:00", "2027-02-28 09:00")]  // il 29 febbraio in un anno che non ce l'ha
    [InlineData("FREQ=YEARLY;BYMONTH=12;BYMONTHDAY=23", null, "09:00", "2027-12-23 09:00")]
    [InlineData("FREQ=YEARLY;BYMONTH=12;BYMONTHDAY=25", null, "13:00", "2026-12-25 13:00")]
    public void PrimaVolta(string regola, string? dal, string orario, string atteso) => Assert.Equal(atteso, Prima(regola, dal, orario));

    [Fact]
    public void PrimaVolta_RegolaSenzaGiorno_Niente() => Assert.Null(Prima("FREQ=WEEKLY", null, "09:00"));

    [Fact]
    public void Con_LaCorrezioneCambiaSoloQuelloCheDice()
    {
        var prima = Ripetizioni.Trova("ogni lunedì alle 9 la ginnastica fino a marzo")!;
        // "no, ogni martedì": cambia la regola, la fine resta
        var poi = prima.Con(Ripetizioni.Trova("ogni martedì", ancheSenzaRegola: true)!);
        Assert.Equal(("FREQ=WEEKLY;BYDAY=TU", "marzo"), (poi.Regola!.Scritta(), poi.Fino));
        // "fino a giugno": cambia la fine, la regola resta
        poi = prima.Con(Ripetizioni.Trova("fino a giugno", ancheSenzaRegola: true)!);
        Assert.Equal(("FREQ=WEEKLY;BYDAY=MO", "giugno"), (poi.Regola!.Scritta(), poi.Fino));
        // "per due settimane" al posto di "fino a marzo"
        poi = prima.Con(Ripetizioni.Trova("per due settimane", ancheSenzaRegola: true)!);
        Assert.Equal(("FREQ=WEEKLY;BYDAY=MO", null, (2, 's')), (poi.Regola!.Scritta(), poi.Fino, poi.Per!.Value));
    }
}
