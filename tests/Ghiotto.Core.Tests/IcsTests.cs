using System.Net;
using Ghiotto.Core;

namespace Ghiotto.Core.Tests;

public class IcsTests
{
    static DateTime Roma(int y, int m, int d, int h, int min = 0) =>
        TimeZoneInfo.ConvertTime(new DateTime(y, m, d, h, min, 0, DateTimeKind.Unspecified),
                                 TimeZoneInfo.FindSystemTimeZoneById("Europe/Rome"), TimeZoneInfo.Local);

    // come lo esporta Google (righe piegate, VTIMEZONE, VALARM dentro l'evento)
    const string Google = "BEGIN:VCALENDAR\r\nPRODID:-//Google Inc//Google Calendar 70.9054//EN\r\nVERSION:2.0\r\n" +
        "BEGIN:VTIMEZONE\r\nTZID:Europe/Rome\r\nBEGIN:STANDARD\r\nTZOFFSETFROM:+0200\r\nTZOFFSETTO:+0100\r\nEND:STANDARD\r\nEND:VTIMEZONE\r\n" +
        "BEGIN:VEVENT\r\nDTSTART;TZID=Europe/Rome:20270115T103000\r\nDTEND;TZID=Europe/Rome:20270115T113000\r\nDTSTAMP:20261216T120000Z\r\n" +
        "UID:abc123@google.com\r\nSUMMARY:Visita cardiologica\\, dott. Rossi\r\nBEGIN:VALARM\r\nACTION:DISPLAY\r\nSUMMARY:non questo\r\nEND:VALARM\r\nEND:VEVENT\r\n" +
        "BEGIN:VEVENT\r\nDTSTART:20270120T080000Z\r\nDTEND:20270120T090000Z\r\nUID:utc@google.com\r\nSUMMARY:Analisi del \r\n sangue\r\nEND:VEVENT\r\n" +
        "BEGIN:VEVENT\r\nDTSTART;VALUE=DATE:20270125\r\nDTEND;VALUE=DATE:20270126\r\nUID:giorno@google.com\r\nSUMMARY:Compleanno Anna\r\nEND:VEVENT\r\n" +
        "BEGIN:VEVENT\r\nDTSTART;TZID=Europe/Rome:20270201T090000\r\nDTEND;TZID=Europe/Rome:20270201T093000\r\nUID:annullato@google.com\r\nSTATUS:CANCELLED\r\nSUMMARY:Annullato\r\nEND:VEVENT\r\n" +
        "END:VCALENDAR\r\n";

    [Fact]
    public void Eventi_Semplici_ComeLiDaGoogle()
    {
        var l = Ics.Eventi(Google, new DateTime(2027, 1, 1), new DateTime(2027, 12, 31)).OrderBy(e => e.Inizio).ToList();
        Assert.Equal(3, l.Count);                                       // l'annullato non c'e'
        Assert.Equal("Visita cardiologica, dott. Rossi", l[0].Titolo);  // virgola sbloccata, non il titolo dell'allarme
        Assert.Equal(Roma(2027, 1, 15, 10, 30), l[0].Inizio);
        Assert.Equal(Roma(2027, 1, 15, 11, 30), l[0].Fine);
        Assert.Equal("Analisi del sangue", l[1].Titolo);                // riga piegata
        Assert.Equal(new DateTime(2027, 1, 20, 8, 0, 0, DateTimeKind.Utc).ToLocalTime(), l[1].Inizio);
        Assert.Equal(new DateTime(2027, 1, 25, 9, 0, 0), l[2].Inizio);  // tutto il giorno: alle 9
        Assert.Null(l[2].Fine);
    }

    const string Ripetuti = "BEGIN:VCALENDAR\nVERSION:2.0\n" +
        // ogni martedi' e giovedi' alle 18 per 6 volte, tranne giovedi' 7 gennaio
        "BEGIN:VEVENT\nUID:fisio\nDTSTART;TZID=Europe/Rome:20270105T180000\nDTEND;TZID=Europe/Rome:20270105T190000\n" +
        "RRULE:FREQ=WEEKLY;BYDAY=TU,TH;COUNT=6\nEXDATE;TZID=Europe/Rome:20270107T180000\nSUMMARY:Fisioterapia\nEND:VEVENT\n" +
        // la seduta di martedi' 12 spostata alle 17
        "BEGIN:VEVENT\nUID:fisio\nRECURRENCE-ID;TZID=Europe/Rome:20270112T180000\nDTSTART;TZID=Europe/Rome:20270112T170000\n" +
        "DTEND;TZID=Europe/Rome:20270112T180000\nSUMMARY:Fisioterapia (spostata)\nEND:VEVENT\n" +
        // il secondo martedi' di ogni mese fino a marzo
        "BEGIN:VEVENT\nUID:banca\nDTSTART;TZID=Europe/Rome:20270112T100000\nRRULE:FREQ=MONTHLY;BYDAY=2TU;UNTIL=20270331T230000Z\nSUMMARY:Banca\nEND:VEVENT\n" +
        // ogni giorno alle 8, ma solo per 3 giorni
        "BEGIN:VEVENT\nUID:pillola\nDTSTART:20270301T080000\nRRULE:FREQ=DAILY;INTERVAL=2;COUNT=3\nSUMMARY:Pillola\nEND:VEVENT\n" +
        "END:VCALENDAR\n";

    [Fact]
    public void Ripetizioni_Eccezioni_Spostamenti()
    {
        var l = Ics.Eventi(Ripetuti, new DateTime(2027, 1, 1), new DateTime(2027, 12, 31));
        var fisio = l.Where(e => e.Titolo.StartsWith("Fisio")).OrderBy(e => e.Inizio).ToList();
        // 6 occorrenze (5, 7, 12, 14, 19, 21) meno il 7 = 5
        Assert.Equal(5, fisio.Count);
        Assert.DoesNotContain(fisio, e => e.Inizio.Date == new DateTime(2027, 1, 7));
        var spostata = Assert.Single(fisio, e => e.Inizio.Date == new DateTime(2027, 1, 12));
        Assert.Equal("Fisioterapia (spostata)", spostata.Titolo);
        Assert.Equal(Roma(2027, 1, 12, 17), spostata.Inizio);
        Assert.Equal(Roma(2027, 1, 21, 18), fisio[^1].Inizio);
        Assert.Equal(fisio.Count, fisio.Select(e => e.Id).Distinct().Count());   // id diversi per ogni occorrenza

        var banca = l.Where(e => e.Titolo == "Banca").Select(e => e.Inizio.Date).OrderBy(d => d).ToList();
        Assert.Equal(new[] { new DateTime(2027, 1, 12), new DateTime(2027, 2, 9), new DateTime(2027, 3, 9) }, banca);

        var pillola = l.Where(e => e.Titolo == "Pillola").Select(e => e.Inizio).OrderBy(d => d).ToList();
        Assert.Equal(new[] { new DateTime(2027, 3, 1, 8, 0, 0), new DateTime(2027, 3, 3, 8, 0, 0), new DateTime(2027, 3, 5, 8, 0, 0) }, pillola);
    }

    [Fact]
    public void Ripetizione_Senza_Fine_Si_Ferma_Alla_Finestra()
    {
        var ics = "BEGIN:VCALENDAR\nBEGIN:VEVENT\nUID:x\nDTSTART:20200106T090000\nRRULE:FREQ=WEEKLY\nSUMMARY:Mercato\nEND:VEVENT\nEND:VCALENDAR";
        var l = Ics.Eventi(ics, new DateTime(2027, 1, 1), new DateTime(2027, 2, 1));
        Assert.Equal(4, l.Count);    // i lunedi' di gennaio 2027: 4, 11, 18, 25
        Assert.All(l, e => Assert.Equal(DayOfWeek.Monday, e.Inizio.DayOfWeek));
    }

    [Theory]
    [InlineData("webcal://p01-calendars.icloud.com/x.ics", "https://p01-calendars.icloud.com/x.ics")]
    [InlineData("  https://calendar.google.com/calendar/ical/a%40gmail.com/private-1/basic.ics ", "https://calendar.google.com/calendar/ical/a%40gmail.com/private-1/basic.ics")]
    [InlineData("ciao", null)]
    [InlineData("", null)]
    public void Link_Sistemato(string dentro, string? atteso) => Assert.Equal(atteso, CalendarioIcs.Normalizza(dentro));

    sealed class Risposta(string testo) : HttpMessageHandler
    {
        public string Testo = testo;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Testo) });
    }

    // ---- lo storico: anche gli eventi vecchi che il link da' ancora; se poi il link li taglia, qui restano
    [Fact]
    public async Task ConLink_AncheGliAnniPassati_ESeIlLinkLiTagliaQuiRestano()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ghiotto_ics_" + Guid.NewGuid().ToString("N"));
        using var arch = new Archivio(Path.Combine(dir, "dati.db"));
        try
        {
            var adesso = DateTime.Today.AddHours(10);
            static string Ev(string uid, string titolo, DateTime quando) =>
                "BEGIN:VEVENT\nUID:" + uid + "\nDTSTART:" + quando.ToString("yyyyMMdd'T'HHmmss") + "\nDTSTAMP:20200101T000000Z\nSUMMARY:" + titolo + "\nEND:VEVENT\n";
            string Cal(params string[] eventi) => "BEGIN:VCALENDAR\n" + string.Concat(eventi) + "END:VCALENDAR";
            var vecchio = Ev("v1", "Dentista", adesso.AddDays(-400));
            var recente = Ev("r1", "Barbiere", adesso.AddDays(-5));
            var domani = Ev("d1", "Oculista", adesso.AddDays(1));
            var h = new Risposta(Cal(vecchio, recente, domani, Ev("a1", "Notaio", adesso.AddDays(-4000))));
            var ics = new CalendarioIcs(() => new[] { "https://esempio.it/a.ics" }, new HttpClient(h));
            var sync = new Sincronizzatore(arch, new ICalendarioRemoto[] { ics }, () => adesso);

            Assert.Equal(3, await sync.Sincronizza());            // quello di undici anni fa e' troppo indietro
            Assert.Equal(new[] { "Dentista", "Barbiere", "Oculista" }, arch.Tutti().OrderBy(x => x.Inizio).Select(x => x.Titolo));
            Assert.True(arch.Tutti().Single(x => x.Titolo == "Dentista").Avvisato);

            // chi pubblica il link smette di dare gli eventi vecchi (e intanto il barbiere e' stato tolto davvero)
            h.Testo = Cal(domani);
            adesso = adesso.AddHours(7);
            Assert.Equal(1, await sync.Sincronizza());
            Assert.Equal(new[] { "Dentista", "Oculista" }, arch.Tutti().OrderBy(x => x.Inizio).Select(x => x.Titolo));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public async Task Sincronizzazione_ConLink_SoloInArrivo()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ghiotto_ics_" + Guid.NewGuid().ToString("N"));
        using var arch = new Archivio(Path.Combine(dir, "dati.db"));
        try
        {
            var domani = DateTime.Today.AddDays(1).AddHours(10);
            string Cal(string titolo) => "BEGIN:VCALENDAR\nBEGIN:VEVENT\nUID:e1\nDTSTART:" + domani.ToString("yyyyMMdd'T'HHmmss") +
                                         "\nDTSTAMP:" + DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss") + "Z\nSUMMARY:" + titolo + "\nEND:VEVENT\nEND:VCALENDAR";
            var h = new Risposta(Cal("Dentista"));
            var ics = new CalendarioIcs(() => new[] { "https://esempio.it/a.ics" }, new HttpClient(h));
            var sync = new Sincronizzatore(arch, new ICalendarioRemoto[] { ics });
            arch.Salva(new Appuntamento { Titolo = "Detto a Ghiotto", Inizio = domani.AddDays(2) });   // locale: non va mandato

            await sync.Sincronizza();
            var tutti = arch.Tutti();
            Assert.Equal(2, tutti.Count);
            var d = Assert.Single(tutti, a => a.Fonte == "link");
            Assert.Equal("Dentista", d.Titolo);
            Assert.Equal(domani, d.Inizio);

            await sync.Sincronizza();                     // niente doppioni (e DTSTAMP cambia ogni volta)
            Assert.Equal(2, arch.Tutti().Count);

            h.Testo = Cal("Dentista (spostato)");         // cambiato sul telefono
            await Task.Delay(1100);
            h.Testo = Cal("Dentista (spostato)");
            await sync.Sincronizza();
            Assert.Equal("Dentista (spostato)", Assert.Single(arch.Tutti(), a => a.Fonte == "link").Titolo);

            h.Testo = "<html>Errore 500</html>";        // il sito ha un problema: non si cancella niente
            await sync.Sincronizza();
            Assert.Single(arch.Tutti(), a => a.Fonte == "link");

            h.Testo = "BEGIN:VCALENDAR\nEND:VCALENDAR";   // cancellato sul telefono
            await sync.Sincronizza();
            Assert.DoesNotContain(arch.Tutti(), a => a.Fonte == "link");
            Assert.Single(arch.Tutti());
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }
}
