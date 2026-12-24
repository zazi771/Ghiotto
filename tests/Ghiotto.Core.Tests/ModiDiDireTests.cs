using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>Frasi del catalogo strumenti/modi_di_dire.py che erano sbagliate, con l'etichetta (anche sbagliata) che dava
/// il classificatore: le regole devono comunque fare la cosa giusta.</summary>
public class ModiDiDireTests
{
    static Simulatore ConDentista(string? intento = null, float p = 0f)
    {
        var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        if (intento != null) s.Cervello.Classificatore = _ => (intento, p);
        return s;
    }

    [Theory]
    [InlineData("giovedì mi tocca andare dal dentista alle cinque del pomeriggio", "SPOSTA", 17, 0)]
    [InlineData("il dentista mi ha detto di andare giovedì a mezzogiorno", "SPOSTA", 12, 0)]
    [InlineData("giovedì mi tocca andare per la visita cardiologica alle dieci", "CANCELLA", 10, 0)]
    [InlineData("giovedì ho un appuntamento fissato con il notaio alle 10", "APP", 10, 0)]
    [InlineData("ho un appuntamento fissato con il commercialista per giovedì alle 11", "APP", 11, 0)]
    [InlineData("giovedì ho appuntamento con Mario alle 9", "APP", 9, 0)]
    [InlineData("segna le analisi del sangue giovedì all'una", "APP", 13, 0)]
    [InlineData("crea un appuntamento dall'oculista giovedì all'una", "APP", 13, 0)]
    [InlineData("giovedì devo essere per le analisi del sangue all'una", "APP", 13, 0)]
    public void Nuovo_SenzaToccareIlDentista(string frase, string intento, int h, int m)
    {
        using var s = ConDentista(intento, 0.72f);
        var prima = s.Adesso.Date.AddDays(1).AddHours(12);
        s.Segna("Ehi Ghiotto, " + frase, wake: true, parte: "di pomeriggio");
        Assert.Contains(s.Arch.Tutti(), a => a.Inizio == new DateTime(2026, 12, 17, h, m, 0));
        Assert.Contains(s.Arch.Tutti(), a => a.Titolo == "visita al dentista" && a.Inizio == prima);
    }

    [Theory]
    [InlineData("segna una cena con Luigi")]
    [InlineData("fissa il parrucchiere")]
    public void Esplicito_ConClassificatoreAltro_ChiedeQuando(string frase)
    {
        using var s = ConDentista("ALTRO", 0.56f);
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.Contains("Quando", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("preavvisami di un'ora")]
    [InlineData("voglio il promemoria un'ora prima")]
    [InlineData("fammelo sapere un'ora prima")]
    public void Preavviso(string frase)
    {
        using var s = ConDentista("PREAVVISO", 0.66f);
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.True(s.UltimaRisposta.Contains("ti avviso") || s.UltimaRisposta.Contains("Quanto tempo prima"), s.UltimaRisposta);
    }

    [Fact]
    public void Sposta_ConParoleInPiu()
    {
        using var s = ConDentista("SPOSTA", 0.73f);
        s.Dice("Ehi Ghiotto, il dentista me l'hanno rimandato a venerdì alle 11", wake: true);
        Assert.StartsWith("Sposto", s.UltimaRisposta);
    }

    [Fact]
    public void Cancella_ConParoleInPiu()
    {
        using var s = ConDentista("CANCELLA", 0.70f);
        s.Dice("Ehi Ghiotto, l'appuntamento dal dentista è saltato, toglilo", wake: true);
        Assert.Contains("dentista", s.UltimaRisposta);
        Assert.Contains("?", s.UltimaRisposta);
        Assert.DoesNotContain("Non trovo", s.UltimaRisposta);
    }
}

public class SentitoMaleTests
{
    [Theory]
    [InlineData("Fissa ecografia per domani alle luna e mezza", 13, 30)]
    [InlineData("fissa ecografia per domani allun e mezzo", 13, 30)]
    public void LUnaEMezza(string frase, int h, int m)
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, " + frase, wake: true, parte: "di pomeriggio");
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(2026, 12, 16, h, m, 0), a.Inizio);
    }

    [Fact]
    public void DellaSettima_ESettimana()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, mostra gli appuntamenti della settima", wake: true);
        Assert.Contains("settimana", s.UltimaRisposta);
    }
}

public class DialoghiNuoviTests
{
    [Theory]
    [InlineData("nient'altro grazie")]
    [InlineData("niente altro, grazie")]
    [InlineData("per ora è tutto grazie")]
    public void DopoGliImpegni_Congedo_VaADormire(string fine)
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.Dice("Ehi Ghiotto, che impegni ho domani", wake: true);
        s.Dice(fine);
        Assert.True(s.Dorme, string.Join(" / ", s.Detto));
    }

    [Theory]
    [InlineData("quand'è che ho preso la pastiglia?")]
    [InlineData("ti ricordi quando ho preso la pastiglia?")]
    public void Nota_PoiDomanda(string domanda)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, segnati che ho preso la pastiglia", wake: true);
        s.Dice("Ehi Ghiotto, " + domanda, wake: true);
        Assert.StartsWith("Era", s.UltimaRisposta);
    }

    [Fact]
    public void Levami_Cancella()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.Dice("Ehi Ghiotto, levami il dentista", wake: true);
        Assert.Contains("dentista", s.UltimaRisposta);
        s.Dice("sì");
        Assert.Empty(s.Arch.Tutti());
    }
}

public class FrasiDaAnzianoTests
{
    [Theory]
    [InlineData("il dentista non è domani, è venerdì alle 11", "SPOSTA")]
    [InlineData("il dentista va a venerdì alle 11", "APP")]
    [InlineData("il dentista passa a venerdì alle 11", null)]
    public void SpostaSenzaDireSposta(string frase, string? intento)
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        if (intento != null) s.Cervello.Classificatore = _ => (intento, 0.72f);
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.StartsWith("Sposto", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("dimmelo un'ora avanti")]
    [InlineData("voglio sapere un'ora prima")]
    public void PreavvisoDetto_InAltriModi(string frase)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("PREAVVISO", 0.64f);
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.True(s.UltimaRisposta.Contains("ti avviso") || s.UltimaRisposta.Contains("Quanto tempo prima"), s.UltimaRisposta);
    }

    [Theory]
    [InlineData("a proposito, giovedì alle 10 ho il dentista")]
    [InlineData("volevo dirti che giovedì alle 10 ho il dentista")]
    [InlineData("segnatelo: il dentista giovedì alle 10")]
    [InlineData("giovedì alle 10 c'ho il dentista")]
    [InlineData("guarda che giovedì alle 10 ho il dentista")]
    public void NuovoDettoAllaBuona(string frase)
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, " + frase, wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(2026, 12, 17, 10, 0, 0), a.Inizio);
        Assert.Contains("dentista", a.Titolo);
    }
}

public class AltreFrasiTests
{
    [Fact]
    public void CeNienteDaPaypal_CercaNellePosta()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, c'è niente da paypal?", wake: true);
        Assert.NotEmpty(s.Posta.Cercate);
    }

    [Fact]
    public void CheAvevoOggi_SonoGliImpegni()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("ORA", 0.45f);
        s.Dice("Ehi Ghiotto, che avevo oggi?", wake: true);
        Assert.Equal(DateOnly.FromDateTime(s.Adesso), s.Azioni.Last().Calendario);
    }
}

public class VolevoDireTests
{
    [Theory]
    [InlineData("volevo dire paypal")]
    [InlineData("voglio dire paypal")]
    [InlineData("ma no, paypal")]
    [InlineData("sbagliato, paypal")]
    [InlineData("non ho detto ebay, ho detto paypal")]
    public void CorreggeLaRicerca(string correzione)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, cerca le mail di ebay", wake: true);
        s.Dice(correzione);
        Assert.Equal("paypal", s.Posta.Cercate.Last());
    }
}

/// <summary>Quando suona il promemoria: tutti i modi di dire "ho capito" lo chiudono; altre richieste non lo chiudono per sbaglio.</summary>
public class PromemoriaRisposteTests
{
    static (Simulatore s, Task t) Suona()
    {
        var s = new Simulatore();
        s.Attesa = t => t >= TimeSpan.FromSeconds(8) ? new TaskCompletionSource().Task : Task.CompletedTask;   // il "toc toc" dopo 8 s non arriva durante il test
        var a = new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.AddMinutes(30), Avvisato = true };
        s.Arch.Salva(a);
        var t = s.Conv.Promemoria(new EventoPromemoria(a, s.Cervello.TestoPromemoria(a, s.Adesso), false));
        return (s, t);
    }

    // sentite SENZA il nome lo chiudono solo le frasi chiare: un si', "ho capito", "ho fatto"
    [Theory]
    [InlineData("ho capito")] [InlineData("sì sì")] [InlineData("capito")] [InlineData("sì ci vado")] [InlineData("sì me lo ricordo")]
    [InlineData("già fatto")] [InlineData("ho fatto")] [InlineData("sì grazie")]
    public void HoCapito_Chiude(string frase)
    {
        var (s, _) = Suona();
        using (s)
        {
            s.Dice(frase);
            Assert.False(s.Conv.PromemoriaInCorso, string.Join(" / ", s.Detto));
            Assert.True(s.Arch.Tutti().Single().Confermato);
        }
    }

    public static IEnumerable<object[]> ParoleGeneriche() => new[]
    {
        "ok", "va bene", "ok grazie", "ricevuto", "va bene grazie", "certo", "d'accordo", "a posto", "ok ok", "perfetto",
    }.Select(f => new object[] { f });

    // (PROM-1, deciso dall'utente: "sto andando" e "ok ci vado" stavano tra le parole generiche; parlano della cosa del promemoria
    // e adesso lo chiudono anche sentite senza il nome)
    [Theory]
    [InlineData("sto andando", true)] [InlineData("ok ci vado", true)] [InlineData("sto andando", false)] [InlineData("ok ci vado", false)]
    public void FraseSullaCosa_ColNomeESenza_Chiude(string frase, bool colNome)
    {
        var (s, _) = Suona();
        using (s)
        {
            if (colNome) s.Dice("Ehi Ghiotto, " + frase, wake: true); else s.Dice(frase);
            Assert.False(s.Conv.PromemoriaInCorso, string.Join(" / ", s.Detto));
            Assert.True(s.Arch.Tutti().Single().Confermato);
        }
    }

    // le parole generiche ("ok", "va bene", "certo"...) lo chiudono come prima se dette col nome...
    [Theory]
    [MemberData(nameof(ParoleGeneriche))]
    public void ParolaGenerica_ColNome_Chiude(string frase)
    {
        var (s, _) = Suona();
        using (s)
        {
            s.Dice("Ehi Ghiotto, " + frase, wake: true);
            Assert.False(s.Conv.PromemoriaInCorso, string.Join(" / ", s.Detto));
            Assert.True(s.Arch.Tutti().Single().Confermato);
        }
    }

    // ...sentite senza il nome no (le dice anche la TV accesa): fa finta di niente e il promemoria va avanti
    [Theory]
    [MemberData(nameof(ParoleGeneriche))]
    public void ParolaGenerica_SenzaNome_IlPromemoriaContinua(string frase)
    {
        var (s, _) = Suona();
        using (s)
        {
            int detto = s.Detto.Count;
            s.Dice(frase);
            Assert.True(s.Conv.PromemoriaInCorso, string.Join(" / ", s.Detto));
            Assert.False(s.Arch.Tutti().Single().Confermato);
            Assert.Equal(detto, s.Detto.Count);
        }
    }

    [Theory]
    [InlineData("ricordamelo tra 10 minuti", 10)]
    [InlineData("ricordamelo fra cinque minuti", 5)]
    [InlineData("ok, ricordamelo tra un quarto d'ora", 15)]
    [InlineData("ricordamelo più tardi", 10)]
    [InlineData("dopo", 10)]
    [InlineData("avvisami tra 20 minuti", 20)]
    public void RimandaLAvviso(string frase, int minuti)
    {
        var (s, _) = Suona();
        using (s)
        {
            s.Dice(frase);
            var a = s.Arch.Tutti().Single();
            Assert.False(s.Conv.PromemoriaInCorso, string.Join(" / ", s.Detto));
            Assert.False(a.Avvisato);
            Assert.True(Math.Abs((s.Adesso.AddMinutes(minuti) - (DateTime)a.OraPromemoria!).TotalSeconds) < 5);
            Assert.StartsWith("Va bene, te lo ricordo", s.UltimaRisposta);
        }
    }

    [Fact]
    public void RimandaOltreLInizio_AllOraDellAppuntamento()
    {
        var (s, _) = Suona();
        using (s)
        {
            s.Dice("ricordamelo tra un'ora");
            var a = s.Arch.Tutti().Single();
            Assert.Equal(a.Inizio, a.OraPromemoria);
            Assert.Contains("all'ora dell'appuntamento", s.UltimaRisposta);
        }
    }

    [Fact]
    public void SenzaPromemoria_RicordameloTra10Minuti_ChiedeCosa()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, ricordamelo tra 10 minuti", wake: true);
        Assert.Equal("Che appuntamento è?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
    }

    [Theory]
    [InlineData("che ore sono")]
    [InlineData("che impegni ho domani")]
    public void AltraDomanda_NonConferma(string frase)
    {
        var (s, _) = Suona();
        using (s)
        {
            s.Dice(frase);
            var confermato = s.Arch.Tutti().Single().Confermato;
            s.Dice("ho capito");          // chiude il promemoria (se no continua a bussare)
            Assert.False(confermato);
        }
    }
}

/// <summary>Dall'esplorazione di frasi difficili (22:30): ognuna era sbagliata.</summary>
public class EsplorazioneTests
{
    static Simulatore ConDue()
    {
        var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.Arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = s.Adesso.Date.AddDays(1).AddHours(16) });
        return s;
    }

    [Fact]
    public void CancellaTuttoQuelloCheHoDomani_Cancella()
    {
        using var s = ConDue();
        s.Dice("Ehi Ghiotto, cancella tutto quello che ho domani", wake: true);
        Assert.Contains("Li cancello tutti?", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("quand'è il dentista?")]
    [InlineData("che giorno è il dentista?")]
    [InlineData("il dentista è domani o dopodomani?")]
    [InlineData("ho il dentista domani?")]
    [InlineData("devo andare dal dentista?")]
    [InlineData("quando ho il dentista?")]
    public void DomandaSuUnAppuntamento_Risponde(string frase)
    {
        using var s = ConDue();
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.StartsWith("Domani a mezzogiorno hai la visita al dentista", s.UltimaRisposta);
        Assert.Equal(2, s.Arch.Tutti().Count);
    }

    [Fact]
    public void CePostaNuova_LeUltime()
    {
        using var s = ConDue();
        s.Dice("Ehi Ghiotto, c'è posta nuova?", wake: true);
        Assert.DoesNotContain("Che mail cerchi", s.UltimaRisposta);
    }

    [Fact]
    public void ChiMiHaScrittoOggi_CercaNellaPosta()
    {
        using var s = ConDue();
        s.Dice("Ehi Ghiotto, chi mi ha scritto oggi?", wake: true);
        Assert.DoesNotContain("A che ora", s.UltimaRisposta);
        Assert.Contains("mail", s.UltimaRisposta);
    }

    [Fact]
    public void LeggimiLUltimaMail_LaApre()
    {
        using var s = ConDue();
        s.Dice("Ehi Ghiotto, leggimi l'ultima mail", wake: true);
        Assert.StartsWith("Ecco l'ultima mail", s.UltimaRisposta);
        Assert.Contains(s.Azioni, r => r.Azione == Azione.ApriMail);
    }

    [Theory]
    [InlineData("il dentista è alle 11 non alle 12", 11, 0, 0)]
    [InlineData("il dentista non è alle 12 ma alle 11", 11, 0, 0)]
    [InlineData("anticipa il dentista di un'ora", 11, 0, 0)]
    [InlineData("posticipa il dentista di mezz'ora", 12, 30, 0)]
    [InlineData("rimanda il dentista di due giorni", 12, 0, 2)]
    public void Sposta_Relativo(string frase, int h, int m, int giorniDopo)
    {
        using var s = ConDue();
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.StartsWith("Sposto", s.UltimaRisposta);
        s.Dice("sì");
        Assert.Contains(s.Arch.Tutti(), a => a.Titolo == "visita al dentista" && a.Inizio == s.Adesso.Date.AddDays(1 + giorniDopo).AddHours(h).AddMinutes(m));
        Assert.Equal(2, s.Arch.Tutti().Count);
    }

    [Theory]
    [InlineData("il 24 alle 20 cenone", 24)]
    [InlineData("a Natale alle 13 pranzo da mia figlia", 25)]
    [InlineData("la vigilia alle 8 di sera cena dai nipoti", 24)]
    [InlineData("a Santo Stefano alle 12 pranzo da Mario", 26)]
    [InlineData("a San Silvestro alle 21 cenone", 31)]
    public void Feste(string frase, int giorno)
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, " + frase, wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateOnly(2026, 12, giorno), DateOnly.FromDateTime(a.Inizio));
        Assert.DoesNotContain("natale", a.Titolo);
        Assert.DoesNotContain("vigilia", a.Titolo);
    }

    [Fact]
    public void Capodanno_AnnoProssimo()
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, a Capodanno alle 13 pranzo dai suoceri", wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(2027, 1, 1, 13, 0, 0), a.Inizio);
    }

    [Fact]
    public void Pasqua2027() => Assert.Equal(new DateOnly(2027, 3, 28), DataOra.Pasqua(2027));

    [Fact]
    public void VadoDalBarbiere_TitoloPulito()
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, domani pomeriggio alle 4 vado dal barbiere", wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.DoesNotContain("vado", a.Titolo);
    }
}

/// <summary>Errori del riconoscimento visti nel giro audio 7.</summary>
public class SentitoMaleGiro7Tests
{
    [Fact]
    public void PostoIlDentista_ESposta()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.Dice("Ehi Ghiotto, posto il dentista venerdì alle undici.", wake: true);
        Assert.StartsWith("Sposto", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("Mostra mille per i pallo di gennaio 2025")]
    [InlineData("cerca le mail di Grey Paul")]
    public void PaypalStorpiato(string frase)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.Contains("paypal", string.Join(",", s.Posta.Cercate) + s.UltimaRisposta, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DueOraChiamaLuigi_TraDueOre()
    {
        using var s = new Simulatore();
        var detto = s.Adesso;       // "tra due ore" conta da quando lo dice, non da quando risponde "sì" a "giusto?"
        s.Segna("Ehi Ghiotto, due ora chiama Luigi.", wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(detto.AddHours(2), a.Inizio);
    }

    [Theory]
    [InlineData("Aprio secondo.")]
    [InlineData("dimmi che ho resona")]
    public void NonSiNascondePerSbaglio(string frase)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("NASCONDI", 0.6f);
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.False(s.Nascosto);
    }

    [Fact]
    public void Resona_EChe0reSono()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, dimmi che ho resona", wake: true);
        Assert.StartsWith("Sono le", s.UltimaRisposta);
    }

    [Fact]
    public void SiGrazie_AlTiServeAltro_EDimmi()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, che ore sono", wake: true);
        s.Dice("Sì, grazie.");
        Assert.DoesNotContain("Prego", s.UltimaRisposta);
    }
}

/// <summary>Giro di esplorazione notturno: frasi libere che prima andavano storte.</summary>
public class EsplorazioneNotteTests
{
    static Simulatore ConDentista(string? tipo = null, float p = 0.8f)
    {
        var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        if (tipo != null) s.Cervello.Classificatore = _ => (tipo, p);
        return s;
    }

    [Theory]
    [InlineData("no, alle 11", null)]
    [InlineData("anzi, alle 11", "APP")]
    [InlineData("no scusa, alle 11", "SPOSTA")]
    [InlineData("ah no, il meccanico è alle 11", null)]
    public void CorreggereLOraAppenaDetta(string correzione, string? tipo)
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, domani alle 10 il meccanico", wake: true);
        if (tipo != null) s.Cervello.Classificatore = _ => (tipo, 0.6f);
        s.Dice(correzione);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(s.Adesso.Date.AddDays(1).AddHours(11), a.Inizio);
        Assert.StartsWith("Ok, correggo", s.UltimaRisposta);
    }

    [Fact]
    public void AnziVenerdi_CambiaIlGiornoTieneLOra()
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, domani alle 10 il meccanico", wake: true);
        s.Dice("anzi, venerdì");
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(DayOfWeek.Friday, a.Inizio.DayOfWeek);
        Assert.Equal(10, a.Inizio.Hour);
    }

    [Fact]
    public void NoConUnAltroAppuntamento_NonCorregge()
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, domani alle 10 il meccanico", wake: true);
        s.Segna("no, venerdì alle 9 ho il dottore");
        Assert.Equal(2, s.Arch.Tutti().Count);
    }

    [Fact]
    public void SpostaloSubitoDopo()
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, domani alle 10 il meccanico", wake: true);
        s.Cervello.Classificatore = _ => ("SPOSTA", 0.72f);
        s.Dice("spostalo a venerdì");
        Assert.StartsWith("Sposto il meccanico", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("cancella la mail", "CANCELLA")]
    [InlineData("elimina quella mail", "CANCELLA")]
    [InlineData("rispondi alla mail", "MAIL")]
    [InlineData("stampa la mail", "MAIL")]
    [InlineData("inoltra la mail a mia figlia", "MAIL")]
    public void AzioniSulleMail_NonToccanoIlCalendario(string frase, string tipo)
    {
        using var s = ConDentista(tipo, 0.64f);
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.StartsWith("Le mail posso solo", s.UltimaRisposta);
        Assert.Single(s.Arch.Tutti());
        Assert.Empty(s.Posta.Cercate);
    }

    [Theory]
    [InlineData("cancellala")]
    [InlineData("eliminala")]
    [InlineData("rispondi")]
    public void DopoLeMail_CancellalaParlaDellaMail(string frase)
    {
        using var s = ConDentista();
        s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
        s.Cervello.Classificatore = _ => ("CANCELLA", 0.6f);
        s.Dice(frase);
        Assert.StartsWith("Le mail posso solo", s.UltimaRisposta);
        Assert.Single(s.Arch.Tutti());
    }

    [Fact]
    public void RicordamiLaMailDomani_ResteUnAppuntamento()
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, ricordami domani alle 10 di scrivere la mail a Luigi", wake: true);
        Assert.Single(s.Arch.Tutti());
    }

    [Theory]
    [InlineData("tra mezz'ora devo togliere la pasta", 30)]
    [InlineData("fra 20 minuti spegni il forno", 20)]
    [InlineData("tra 10 minuti chiama Luigi", 10)]
    public void TraPocoTempo_AvvisaAllOraGiusta(string frase, int min)
    {
        using var s = new Simulatore();
        var detto = s.Adesso;       // "tra mezz'ora" conta da quando lo dice, non da quando risponde "sì" a "giusto?"
        s.Segna("Ehi Ghiotto, " + frase, wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(detto.AddMinutes(min), a.Inizio);
        Assert.Equal(0, a.PreavvisoMin);
        Assert.DoesNotContain("mezz'ora prima", s.UltimaRisposta);
    }

    [Fact]
    public void TraUnOra_RicordamiSuonaAllOraDetta()
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, ricordami fra un'ora di chiamare mia figlia", wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(0, a.PreavvisoMin);
    }

    [Theory]
    [InlineData("domattina alle 8 le medicine", 1, 8)]
    [InlineData("domani mattina alle 7 le analisi", 1, 7)]
    [InlineData("svegliami domani alle 7", 1, 7)]
    [InlineData("metti la sveglia alle 6", 1, 6)]
    [InlineData("questo pomeriggio alle 4 il parrucchiere", 0, 16)]
    [InlineData("questa sera alle 9 la partita", 0, 21)]
    public void MomentiDellaGiornata(string frase, int giorni, int ora)
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, " + frase, wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(s.Adesso.Date.AddDays(giorni).AddHours(ora), a.Inizio);
        Assert.DoesNotContain("domattina", a.Titolo);
    }

    [Fact]
    public void MiRicordi_NonEntraNelTitolo()
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, mi ricordi domani di prendere le medicine alle otto", wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal("prendere le medicine", a.Titolo);
    }

    [Theory]
    [InlineData("e venerdì?")]
    [InlineData("e per dopodomani?")]
    [InlineData("e sabato")]
    public void EGiorno_DopoGliImpegni(string frase)
    {
        using var s = ConDentista();
        s.Dice("Ehi Ghiotto, che impegni ho domani", wake: true);
        s.Dice(frase);
        Assert.Matches("(non hai impegni|hai .*impegn)", s.UltimaRisposta);
        Assert.Single(s.Arch.Tutti());
    }

    [Theory]
    [InlineData("quanto manca al dentista?")]
    [InlineData("tra quanto ho il dentista?")]
    public void QuantoManca(string frase)
    {
        using var s = ConDentista("CANCELLA", 0.32f);
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.Contains("dentista", s.UltimaRisposta);
        Assert.Contains("domani", s.UltimaRisposta, StringComparison.OrdinalIgnoreCase);
        Assert.Single(s.Arch.Tutti());
    }

    [Theory]
    [InlineData("c'è qualcosa dalla banca?")]
    [InlineData("è arrivato niente dal comune?")]
    public void QualcosaDallaDitta_EUnaMail(string frase)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("IMPEGNI", 0.63f);
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.NotEmpty(s.Posta.Cercate);
    }

    [Fact]
    public void QualcosaDaFare_ResteImpegni()
    {
        using var s = ConDentista();
        s.Dice("Ehi Ghiotto, c'è qualcosa da fare domani?", wake: true);
        Assert.Empty(s.Posta.Cercate);
        Assert.Contains("dentista", s.UltimaRisposta);
    }

    /// <summary>Un saluto non e' un comando: "a domani" non dice gli impegni di domani (anche se il classificatore lo pensa) e,
    /// da quando la conversazione la chiudono solo no / basta / a posto / grazie, non lo manda nemmeno a dormire.</summary>
    [Theory]
    [InlineData("a domani")]
    [InlineData("ci vediamo dopo")]
    [InlineData("arrivederci")]
    [InlineData("a dopo ghiotto")]
    public void Congedi_NonSonoComandi(string frase)
    {
        using var s = ConDentista("IMPEGNI", 0.67f);
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.Equal("Scusa, non ho capito. Me lo ripeti?", s.UltimaRisposta);
        Assert.DoesNotContain("dentista", string.Join(" ", s.Detto));
        Assert.False(s.Dorme);
        Assert.False(s.Nascosto);
    }

    /// <summary>Con un "grazie" o un "no" davanti il saluto chiude come prima ("Va bene, a dopo!").</summary>
    [Theory]
    [InlineData("grazie, a domani")]
    [InlineData("grazie arrivederci")]
    [InlineData("no grazie, ci vediamo dopo")]
    public void Congedi_ConGrazieONo_VaADormire(string frase)
    {
        using var s = ConDentista("IMPEGNI", 0.67f);
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.Equal(Cervello.FraseDormo, s.UltimaRisposta);
        Assert.True(s.Dorme);
    }

    [Fact]
    public void ComeTiChiami()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.56f);
        s.Dice("Ehi Ghiotto, come ti chiami", wake: true);
        Assert.StartsWith("Mi chiamo Ghiotto", s.UltimaRisposta);
    }
}

/// <summary>Secondo giro di esplorazione notturno.</summary>
public class EsplorazioneNotte2Tests
{
    static Simulatore ConDentista(string? tipo = null, float p = 0.8f)
    {
        var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        if (tipo != null) s.Cervello.Classificatore = _ => (tipo, p);
        return s;
    }

    [Theory]
    [InlineData("la visita oculistica è stata spostata a martedì")]
    [InlineData("sposta la visita cardiologica a venerdì")]
    [InlineData("l'oculista mi ha cambiato l'appuntamento, adesso è mercoledì alle 9")]
    public void SpostareUnAltro_NonToccaIlDentista(string frase)
    {
        using var s = ConDentista("SPOSTA", 0.72f);
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.DoesNotContain("dentista", s.UltimaRisposta);
        s.Dice("sì");
        Assert.Contains(s.Arch.Tutti(), a => a.Titolo == "visita al dentista" && a.Inizio == s.Adesso.Date.AddDays(1).AddHours(12));
    }

    [Fact]
    public void SpostareUnoCheNonCe_OffreDiSegnarlo()
    {
        using var s = ConDentista("SPOSTA", 0.72f);
        s.Dice("Ehi Ghiotto, l'oculista mi ha cambiato l'appuntamento, adesso è mercoledì alle 9", wake: true);
        Assert.StartsWith("Non trovo", s.UltimaRisposta);
        Assert.Contains("Vuoi che lo segni", s.UltimaRisposta);
        s.Dice("sì");
        Assert.Contains(s.Arch.Tutti(), a => a.Titolo.Contains("oculista") && a.Inizio.DayOfWeek == DayOfWeek.Wednesday && a.Inizio.Hour == 9);
    }

    [Theory]
    [InlineData("sposta il dentista a venerdì")]
    [InlineData("sposta il dendista a venerdì")]
    [InlineData("sposta la visita a venerdì")]
    public void SpostareIlDentista_FunzionaAncora(string frase)
    {
        using var s = ConDentista("SPOSTA", 0.72f);
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.StartsWith("Sposto la visita al dentista", s.UltimaRisposta);
    }

    [Fact]
    public void CancellareUnAltro_NonProponeIlDentista()
    {
        using var s = ConDentista("CANCELLA", 0.72f);
        s.Dice("Ehi Ghiotto, cancella la visita oculistica", wake: true);
        Assert.DoesNotContain("dentista", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("domani non vado dal dentista", "CANCELLA")]
    [InlineData("domani non vado dal dentista", null)]
    [InlineData("non posso andare dal dentista", null)]
    public void NonVado_Cancella(string frase, string? tipo)
    {
        using var s = ConDentista(tipo, 0.68f);
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.StartsWith("Cancello la visita al dentista", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("dopodomani verso le 10 viene l'idraulico", "viene l'idraulico", 2, 10)]
    [InlineData("domani tra le 9 e le 10 passa il tecnico", "passa il tecnico", 1, 9)]
    [InlineData("venerdì entro le 12 devo consegnare i documenti", "consegnare i documenti", -1, 12)]
    [InlineData("ho appuntamento con l'avvocato giovedì alle 11", "appuntamento con l'avvocato", -1, 11)]
    [InlineData("mi hanno fissato la risonanza per il 20 gennaio alle 8", "la risonanza", -1, 8)]
    public void TitoliPuliti(string frase, string titolo, int giorni, int ora)
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, " + frase, wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(titolo, a.Titolo);
        Assert.Equal(ora, a.Inizio.Hour);
        if (giorni >= 0) Assert.Equal(s.Adesso.Date.AddDays(giorni), a.Inizio.Date);
        Assert.DoesNotContain(" la i", s.UltimaRisposta);
        Assert.DoesNotContain("hai viene", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("alle 5 e un quarto prendo il treno", "devi prendere il treno")]
    [InlineData("dopodomani alle 10 viene l'idraulico", "viene l'idraulico")]
    public void FrasiNaturali(string frase, string atteso)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.Contains(atteso, s.UltimaRisposta);
    }

    [Theory]
    [InlineData("fra tre giorni scade il bollo", 3)]
    [InlineData("domani scade l'assicurazione", 1)]
    [InlineData("sabato il compleanno di Anna", -1)]
    public void Scadenze_SenzaChiedereLOra(string frase, int giorni)
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, " + frase, wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(9, a.Inizio.Hour);
        if (giorni >= 0) Assert.Equal(s.Adesso.Date.AddDays(giorni), a.Inizio.Date);
    }

    [Theory]
    [InlineData("devo tornare dal dottore tra un mese", 1)]
    [InlineData("tra due mesi la visita di controllo", 2)]
    public void TraUnMese(string frase, int mesi)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.StartsWith("A che ora", s.UltimaRisposta);
        s.Dice("alle 10").Conferma();
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(s.Adesso.Date.AddMonths(mesi), a.Inizio.Date);
    }

    [Fact]
    public void FineMese()
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, a fine mese alle 10 pago l'affitto", wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(DateTime.DaysInMonth(s.Adesso.Year, s.Adesso.Month), a.Inizio.Day);
        Assert.Contains("devi pagare", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("che giorno è domani", "Domani è")]
    [InlineData("che giorno era ieri", "Ieri era")]
    public void CheGiornoEDomani(string frase, string inizio)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.StartsWith(inizio, s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
    }

    [Theory]
    [InlineData("non mi avvisare")]
    [InlineData("non serve che me lo ricordi")]
    public void NonMiAvvisare(string frase)
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, domani alle 10 dentista", wake: true);
        s.Cervello.Classificatore = _ => ("INSULTO", 0.47f);
        s.Dice(frase);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.True(a.Avvisato && a.Confermato);
        Assert.Contains("non ti avviso", s.UltimaRisposta);
    }

    [Fact]
    public void NotaConDomanda_NonSiSegna()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("NOTA", 0.71f);
        s.Dice("Ehi Ghiotto, ho già preso la pastiglia oggi?", wake: true);
        Assert.Empty(s.Arch.Note());
    }

    [Theory]
    [InlineData("ho già preso la pastiglia", "hai già preso la pastiglia")]
    [InlineData("ieri sono andato dal medico", "sei andato dal medico")]
    public void NotaDettaBene(string frase, string atteso)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("NOTA", 0.71f);
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.Contains(atteso.Replace("già", "gia"), Testo.SenzaAccenti(s.UltimaRisposta));
    }

    [Theory]
    [InlineData("hai trovato niente da Amazon?", "amazon")]
    [InlineData("dov'è il mio pacco di amazon?", "amazon")]
    public void MailDitte(string frase, string cosa)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("MAIL", 0.35f);
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.Contains(s.Posta.Cercate, c => c.Trim() == cosa);
    }
}

public class EsplorazioneNotte3Tests
{
    [Fact]
    public void Il10_DettoDopoIl10_EIlMeseDopo()
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 10, 0, 0));
        s.Dice("Ehi Ghiotto, il 10 scade l'assicurazione", wake: true);
        Assert.Equal("Siccome il 10 di questo mese è passato, immagino tu ti riferisca al 10 gennaio: domenica 10 gennaio 2027 alle 9 scade l'assicurazione, giusto?", s.UltimaRisposta);
        s.Dice("sì");
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(2027, 1, 10, 9, 0, 0), a.Inizio);
    }

    [Fact]
    public void Il20_DettoPrimaDel20_EQuestoMese()
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 10, 0, 0));
        s.Segna("Ehi Ghiotto, il 20 alle 10 il dentista", wake: true);
        Assert.Equal(new DateTime(2026, 12, 20, 10, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    [Fact]
    public void PassaIlTecnico()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, domani alle 9 passa il tecnico", wake: true);
        Assert.Contains("alle 9 passa il tecnico", s.UltimaRisposta);
    }

    [Fact]
    public void LaProssimaSettimana_ChiedeQuando()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.8f);
        s.Dice("Ehi Ghiotto, la prossima settimana devo andare in banca", wake: true);
        Assert.Equal("Quando devi andare in banca?", s.UltimaRisposta);
    }
}

public class EsplorazioneNotte4Tests
{
    static Simulatore ConDue()
    {
        var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.Arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = s.Adesso.Date.AddDays(1).AddHours(16) });
        return s;
    }

    [Theory]
    [InlineData("il secondo spostalo alle 18")]
    [InlineData("sposta il secondo alle 18")]
    public void SpostaIlSecondo(string frase)
    {
        using var s = ConDue();
        s.Dice("Ehi Ghiotto, che impegni ho domani", wake: true);
        s.Cervello.Classificatore = _ => ("SPOSTA", 0.72f);
        s.Dice(frase);
        Assert.StartsWith("Sposto la farmacia", s.UltimaRisposta);
        s.Dice("sì");
        Assert.Contains(s.Arch.Tutti(), a => a.Titolo == "farmacia" && a.Inizio.Hour == 18);
        Assert.Equal(2, s.Arch.Tutti().Count);
    }

    [Theory]
    [InlineData("domani alle 10 dentista e alle 16 farmacia", "dentista", 10, "farmacia", 16)]
    [InlineData("domani ho il dentista alle 10 e poi la farmacia alle 16", "il dentista", 10, "la farmacia", 16)]
    public void DueAppuntamentiInUnaFrase(string frase, string t1, int h1, string t2, int h2)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        // prima li ripete tutti e due e chiede conferma (una volta sola): solo col sì li segna
        Assert.EndsWith("giusto?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        s.Dice("sì");
        var l = s.Arch.Tutti().OrderBy(a => a.Inizio).ToList();
        Assert.Equal(2, l.Count);
        Assert.Equal((t1, s.Adesso.Date.AddDays(1).AddHours(h1)), (l[0].Titolo, l[0].Inizio));
        Assert.Equal((t2, s.Adesso.Date.AddDays(1).AddHours(h2)), (l[1].Titolo, l[1].Inizio));
        Assert.StartsWith("Ok, ne segno due", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("domani alle 10 e mezza dal dentista")]
    [InlineData("domani alle 4 e un quarto il dentista")]
    [InlineData("domani alle 10 pane e latte")]
    public void UnoSolo(string frase)
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, " + frase, wake: true, parte: "di pomeriggio");
        Assert.Single(s.Arch.Tutti());
    }

    [Theory]
    [InlineData("ripeti")]
    [InlineData("cosa hai detto?")]
    [InlineData("puoi ripetere?")]
    [InlineData("non ho capito")]
    [InlineData("ripeti per favore")]
    public void Ripeti(string frase)
    {
        using var s = ConDue();
        s.Dice("Ehi Ghiotto, che impegni ho domani", wake: true);
        var prima = s.UltimaRisposta;
        s.Dice(frase);
        Assert.Equal(prima, s.UltimaRisposta);
    }

    [Fact]
    public void RipetiDuranteUnaDomanda_LaDomandaResta()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, aggiungi appuntamento domani alle sette", wake: true);
        s.Dice("cosa hai detto?");
        Assert.Equal("Che appuntamento è?", s.UltimaRisposta);
        s.Dice("il dentista");
        // "alle sette" senza dire se di mattina o di sera: prima lo chiede
        Assert.Equal("Di mattina o di sera?", s.UltimaRisposta);
        s.Dice("di sera");
        Assert.EndsWith("giusto?", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("zitto")]
    [InlineData("stai zitto")]
    [InlineData("silenzio")]
    [InlineData("smettila")]
    public void Zitto(string frase)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.Equal(Cervello.FraseDormo, s.UltimaRisposta);
    }

    [Theory]
    [InlineData("chiudi")]
    [InlineData("chiudi la mail")]
    [InlineData("chiudi il calendario")]
    public void Chiudi(string frase)
    {
        using var s = ConDue();
        s.Cervello.Classificatore = _ => ("CANCELLA", 0.69f);
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.Equal(2, s.Arch.Tutti().Count);
        Assert.Contains(s.Azioni, r => r.Azione == Azione.Chiudi);
    }

    [Fact]
    public void ParlaPiuLentamente_NonAlzaIlVolume()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("VOLUME", 0.57f);
        s.Dice("Ehi Ghiotto, parla più lentamente", wake: true);
        Assert.DoesNotContain("più forte.", s.UltimaRisposta.Split("ma posso")[0]);
    }

    [Theory]
    [InlineData("come stai")]
    [InlineData("ti voglio bene")]
    [InlineData("sei simpatico")]
    public void Chiacchiere(string frase)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("GRAZIE", 0.62f);
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.DoesNotContain("non ho capito", s.UltimaRisposta);
        Assert.DoesNotContain("Dimmi", s.UltimaRisposta);
    }

    [Fact]
    public void ChiLHaMandata()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
        s.Dice("chi l'ha mandata?");
        Assert.Contains("PayPal", s.UltimaRisposta);
        Assert.DoesNotContain("Ho trovato", s.UltimaRisposta);
    }

    /// <summary>Decisione 8: gli impegni che si ripetono si segnano davvero, tutte le volte (prima: una volta sola, con la frase
    /// "Le cose che si ripetono non le so ancora segnare"). Il titolo resta quello di prima, senza le parole della ripetizione.</summary>
    [Theory]
    [InlineData("ricordami ogni giorno alle 8 di prendere la pastiglia", "prendere la pastiglia", "FREQ=DAILY", "2026-12-16 08:00", "2026-12-17 08:00")]
    [InlineData("ogni lunedì alle 10 ho la ginnastica", "la ginnastica", "FREQ=WEEKLY;BYDAY=MO", "2026-12-21 10:00", "2026-12-28 10:00")]
    public void Ripetuti_SiSegnanoTutteLeVolte(string frase, string titolo, string regola, string prima, string seconda)
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, " + frase, wake: true);
        var serie = Assert.Single(s.Arch.SerieVive());
        Assert.Equal(titolo, serie.Titolo);
        Assert.Equal(regola, serie.Regola.Scritta());
        var volte = s.Arch.Tra(s.Adesso, s.Adesso.AddDays(30)).OrderBy(a => a.Inizio).ToList();
        Assert.True(volte.Count >= 4, s.ToString());
        Assert.All(volte, a => { Assert.Equal(titolo, a.Titolo); Assert.Equal(serie.Id, a.Serie); Assert.Equal(30, a.PreavvisoMin); });
        Assert.Equal(DateTime.Parse(prima), volte[0].Inizio);
        Assert.Equal(DateTime.Parse(seconda), volte[1].Inizio);
        // non dice piu' che non le sa segnare: dice che lo ricorda ogni volta
        Assert.DoesNotContain("si ripetono", s.UltimaRisposta);
        Assert.DoesNotContain("solo questa volta", s.UltimaRisposta);
        Assert.Contains("Te lo ricordo ogni volta mezz'ora prima", s.UltimaRisposta);
    }

    /// <summary>Le forme di ripetizione che nessuno ha chiesto ("ogni due giorni", "il primo lunedì del mese") restano come
    /// prima della decisione 8: si segna una volta sola, e Ghiotto lo dice.</summary>
    [Theory]
    [InlineData("ogni due giorni alle 8 prendo la pastiglia")]
    [InlineData("il primo lunedì del mese alle 10 ho la riunione")]
    [InlineData("ogni tre mesi alle 9 ho il controllo dal dentista")]
    public void RipetutiInUnModoNonChiesto_SegnaUnaVoltaELoDice(string frase)
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, " + frase, wake: true);
        Assert.Single(s.Arch.Tutti());
        Assert.Empty(s.Arch.SerieVive());
        Assert.Contains("si ripetono", s.UltimaRisposta);
        Assert.Contains("solo questa volta", s.UltimaRisposta);
    }

    [Fact]
    public void TraUnQuartoDOra()
    {
        using var s = new Simulatore();
        var detto = s.Adesso;       // "tra un quarto d'ora" conta da quando lo dice, non da quando risponde "sì" a "giusto?"
        s.Segna("Ehi Ghiotto, tra un quarto d'ora chiama Luigi", wake: true);
        Assert.Equal(detto.AddMinutes(15), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    [Fact]
    public void MiaFigliaViene()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, mia figlia viene sabato", wake: true);
        Assert.Equal("A che ora viene mia figlia?", s.UltimaRisposta);
    }
}

public class EsplorazioneNotte5Tests
{
    static Simulatore ConDue()
    {
        var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.Arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = s.Adesso.Date.AddDays(1).AddHours(16) });
        return s;
    }

    [Theory]
    [InlineData("domani devo andare a fare le analisi alle 8 a digiuno", "fare le analisi a digiuno")]
    [InlineData("giovedì alle 9 e mezza ho la visita dal cardiologo all'ospedale", "la visita dal cardiologo all'ospedale")]
    [InlineData("dopodomani mattina presto il prelievo alle 7", "il prelievo")]
    [InlineData("il 25 alle 13 pranzo di Natale", "pranzo di natale")]
    [InlineData("segnami per il 7 gennaio alle 10 il controllo della pressione", "il controllo della pressione")]
    [InlineData("domani alle 10 le analisi del sangue", "le analisi del sangue")]
    [InlineData("domani alle 10 la riunione delle otto", "la riunione delle otto")]
    public void TitoliPuliti(string frase, string titolo)
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, " + frase, wake: true);
        Assert.Equal(titolo, Assert.Single(s.Arch.Tutti()).Titolo);
    }

    [Fact]
    public void MiDevoRicordare()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, mi devo ricordare di chiamare l'idraulico domani", wake: true);
        Assert.Equal("A che ora devi chiamare l'idraulico?", s.UltimaRisposta);
    }

    [Fact]
    public void PranzoDiNatale_SenzaAltraData_EIl25()
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 10, 0, 0));
        s.Segna("Ehi Ghiotto, a Natale alle 13 pranzo da mia figlia", wake: true);
        Assert.Equal(new DateTime(2026, 12, 25, 13, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    [Theory]
    [InlineData("qual è il prossimo appuntamento?")]
    [InlineData("dimmi i miei appuntamenti")]
    [InlineData("cosa devo fare adesso?")]
    public void Prossimi(string frase)
    {
        using var s = ConDue();
        s.Cervello.Classificatore = _ => ("IMPEGNI", 0.75f);
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.StartsWith("Il prossimo è domani a mezzogiorno", s.UltimaRisposta);
        Assert.Contains("farmacia", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("c'è la bolletta del gas?", "bolletta gas")]
    [InlineData("è arrivata la fattura della luce?", "fattura luce")]
    [InlineData("cerca le mail che parlano di assicurazione", "assicurazione")]
    public void MailBollette(string frase, string cosa)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("MAIL", 0.30f);
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.Contains(s.Posta.Cercate, c => c.Trim() == cosa);
    }

    [Fact]
    public void UltimaMailDiAmazon_CercaAmazon()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, mostrami l'ultima mail di amazon", wake: true);
        Assert.Contains(s.Posta.Cercate, c => c.Trim() == "amazon");
        Assert.DoesNotContain("PayPal", s.UltimaRisposta);
    }
}

public class EsplorazioneNotte6Tests
{
    [Theory]
    [InlineData("allora senti domani alle dieci ho il dentista", "il dentista")]
    [InlineData("ehm ricordami che domani c'è il mercato alle otto", "il mercato")]
    [InlineData("volevo dirti che venerdì alle 11 vado dal notaio", "dal notaio")]
    [InlineData("ascolta domani pomeriggio alle 5 viene Mario", "viene mario")]
    [InlineData("ah giusto domani alle 3 la fisioterapia", "la fisioterapia")]
    [InlineData("dunque dunque domani mattina alle 9 il medico", "il medico")]
    [InlineData("scusa ghiotto domani alle 9 il medico", "il medico")]
    [InlineData("a proposito, giovedì alle 10 la banca", "la banca")]
    public void IntercalariFuoriDalTitolo(string frase, string titolo)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.8f);
        s.Segna("Ehi Ghiotto, " + frase, wake: true, parte: "di pomeriggio");
        Assert.Equal(titolo, Assert.Single(s.Arch.Tutti()).Titolo);
    }

    [Fact]
    public void AspettaNoAlle11()
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, aspetta, domani alle 10, no, alle 11 il meccanico", wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(("il meccanico", s.Adesso.Date.AddDays(1).AddHours(11)), (a.Titolo, a.Inizio));
    }

    [Fact]
    public void DomaniNoDopodomani()
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, domani no dopodomani alle 10 il meccanico", wake: true);
        Assert.Equal(s.Adesso.Date.AddDays(2).AddHours(10), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    [Fact]
    public void ScusaAlle11_CorreggeAncora()
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, domani alle 10 il meccanico", wake: true);
        s.Dice("scusa, alle 11");
        Assert.Equal(11, Assert.Single(s.Arch.Tutti()).Inizio.Hour);
    }

    [Theory]
    [InlineData("aspetta un attimo")]
    [InlineData("aspetta")]
    public void AspettaDopoCancello_NonCancella(string frase)
    {
        using var s = new Simulatore();
        s.Segna("Ehi Ghiotto, domani alle 10 il meccanico", wake: true);
        s.Dice("cancellalo");
        s.Dice(frase);
        Assert.Single(s.Arch.Tutti());
    }

    [Theory]
    [InlineData("mi segni un appuntamento")]
    [InlineData("puoi segnare un appuntamento?")]
    [InlineData("vorrei aggiungere un appuntamento")]
    [InlineData("segna")]
    public void NuovoSenzaNiente_ChiedeCosa(string frase)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.39f);
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.Equal("Che appuntamento è?", s.UltimaRisposta);
        s.Cervello.Classificatore = null;
        s.Dice("domani alle 10 dal dentista");
        Assert.EndsWith("giusto?", s.UltimaRisposta);
        s.Dice("sì");
        Assert.Single(s.Arch.Tutti());
    }

    [Fact]
    public void SegnaDottore()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.51f);
        s.Dice("Ehi Ghiotto, segna dottore", wake: true);
        Assert.Equal("Quando devi andare dal dottore?", s.UltimaRisposta);
        s.Dice("martedì alle 10").Conferma();
        Assert.Single(s.Arch.Tutti());
    }

    [Fact]
    public void DentistaDaSolo_DiceQuando()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.Cervello.Classificatore = _ => ("ALTRO", 0.53f);
        s.Dice("Ehi Ghiotto, dentista", wake: true);
        Assert.StartsWith("Domani a mezzogiorno", s.UltimaRisposta);
    }

    [Fact]
    public void RestringiSoloQuelle()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
        s.Dice("solo quelle di novembre 2026");
        Assert.DoesNotContain("quelle", s.UltimaRisposta);
    }
}

public class SentitoMaleGiro8Tests
{
    [Theory]
    [InlineData("mangiato il risotto", "mangiato il risotto")]
    [InlineData("preso la pastiglia", "preso la pastiglia")]
    [InlineData("pagato il bollo ieri", "pagato il bollo")]
    public void NotaSenzaHo(string frase, string nota)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.Equal(nota, Assert.Single(s.Arch.Note()).Testo);
    }

    [Theory]
    [InlineData("spostato il dentista a venerdì")]
    [InlineData("fissato il dentista domani alle 10")]
    public void ParticipiDiComando_NonSonoNote(string frase)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.Empty(s.Arch.Note());
    }

    [Fact]
    public void AllaSettima()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.Dice("Ehi Ghiotto, Mostrami gli appuntamenti alla settima.", wake: true);
        Assert.StartsWith("Questa settimana", s.UltimaRisposta);
    }

    [Fact]
    public void CheHoRezo()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, dimmi che ho rezo.", wake: true);
        Assert.StartsWith("Sono le", s.UltimaRisposta);
    }
}

public class EsplorazioneNotte7Tests
{
    [Theory]
    [InlineData("lunedì 4 alle 9 l'oculista", 2027, 1, 4)]
    [InlineData("venerdì 18 alle 9 l'oculista", 2026, 12, 18)]
    [InlineData("il due di gennaio alle dieci il dentista", 2027, 1, 2)]
    [InlineData("martedì della prossima settimana alle 10 il dentista", 2026, 12, 22)]
    [InlineData("giovedì della prossima settimana alle 10 il dentista", 2026, 12, 24)]
    public void Date(string frase, int a, int m, int g)
    {
        using var s = new Simulatore(new DateTime(2026, 12, 15, 10, 0, 0));
        s.Segna("Ehi Ghiotto, " + frase, wake: true);
        var x = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateOnly(a, m, g), DateOnly.FromDateTime(x.Inizio));
        Assert.DoesNotContain("gennaio", x.Titolo);
        Assert.DoesNotContain("della", x.Titolo);
    }

    [Theory]
    [InlineData("ricordami più tardi di chiamare la Luisa", "Quando devi chiamare la luisa?")]
    [InlineData("quando torno ricordami di chiamare Mario", "Quando devi chiamare mario?")]
    public void PiuTardi_ChiedeQuando(string frase, string atteso)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("VOLUME", 0.43f);
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.Equal(atteso, s.UltimaRisposta, ignoreCase: true);
    }

    [Theory]
    [InlineData("dopo pranzo devo chiamare Anna", 14, "chiamare anna")]
    [InlineData("domani dopo cena le gocce", 21, "le gocce")]
    [InlineData("avvisami tra mezz'ora che devo uscire", -1, "uscire")]
    [InlineData("tra mezz'ora devo uscire, avvisami", -1, "uscire")]
    [InlineData("domani svegliami alle 6 e mezza", 6, "la sveglia")]
    [InlineData("la pressione me la devo misurare domani mattina alle 8", 8, "misurare la pressione")]
    public void TitoliEOre(string frase, int ora, string titolo)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.7f);
        s.Segna("Ehi Ghiotto, " + frase, wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(titolo, a.Titolo);
        if (ora >= 0) Assert.Equal(ora, a.Inizio.Hour);
    }

    [Fact]
    public void IlPaneLoCompro()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, il pane lo compro domani", wake: true);
        Assert.Equal("A che ora devi comprare il pane?", s.UltimaRisposta);
    }
}

public class EsplorazioneNotte8Tests
{
    static Simulatore Domani()
    {
        var s = new Simulatore();
        s.Dice("Ehi Ghiotto, aggiungi appuntamento domani alle sette", wake: true);
        Assert.Equal("Che appuntamento è?", s.UltimaRisposta);
        s.Dice("il dentista");
        // "alle sette" senza dire se di mattina o di sera: prima lo chiede, poi ripete tutto
        Assert.Equal("Di mattina o di sera?", s.UltimaRisposta);
        s.Dice("di sera");
        Assert.EndsWith("giusto?", s.UltimaRisposta);
        return s;
    }

    [Theory]
    [InlineData("esatto")]
    [InlineData("sì giusto")]
    [InlineData("certo")]
    [InlineData("sicuro")]
    [InlineData("esattamente")]
    public void Giusto_Si(string si)
    {
        using var s = Domani();
        s.Dice(si);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(19, a.Inizio.Hour);
    }

    [Theory]
    [InlineData("no, alle otto", 8, "dentista")]
    [InlineData("no alle 8", 8, "dentista")]
    [InlineData("anzi alle nove", 9, "dentista")]
    [InlineData("no, il dottore", 19, "dottore")]
    [InlineData("no, l'oculista alle 10", 10, "oculista")]
    public void Giusto_NoCorregge(string no, int ora, string cosa)
    {
        using var s = Domani();
        s.Dice(no);
        Assert.Empty(s.Arch.Tutti());
        Assert.EndsWith("giusto?", s.UltimaRisposta);
        Assert.Contains(cosa, s.UltimaRisposta);
        s.Dice("sì");
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(ora, a.Inizio.Hour);
        Assert.Contains(cosa, a.Titolo);
    }

    [Fact]
    public void Giusto_NoSemplice_Richiede()
    {
        using var s = Domani();
        s.Dice("no");
        Assert.StartsWith("Forse ho capito male", s.UltimaRisposta);
        s.Dice("lascia stare");
        Assert.Empty(s.Arch.Tutti());
    }

    [Fact]
    public void SiSegnami_TitoloPulito()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, che impegni ho domani", wake: true);
        s.Segna("sì, segnami il parrucchiere venerdì alle 10");
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal("il parrucchiere", a.Titolo);
    }

    [Theory]
    [InlineData("no grazie sei stato gentile")]
    [InlineData("no grazie, sei stato bravissimo")]
    public void NoGrazieGentile_Dorme(string f)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("INSULTO", 0.45f);
        s.Dice("Ehi Ghiotto, che ore sono", wake: true);
        s.Dice(f);
        Assert.True(s.Dorme);
        Assert.DoesNotContain("osi", s.UltimaRisposta);
    }

    [Fact]
    public void CancellaSicuro()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = new DateTime(2026, 12, 16, 16, 0, 0) });
        s.Dice("Ehi Ghiotto, cancella la farmacia", wake: true);
        s.Dice("sicuro");
        Assert.Empty(s.Arch.Tutti());
    }

    [Theory]
    [InlineData("l'ultima", "pagamento.eml")]
    [InlineData("la più recente", "pagamento.eml")]
    [InlineData("la seconda", "enel.eml")]
    [InlineData("la più vecchia", "estratto.eml")]
    [InlineData("aprimi quella di dicembre", "pagamento.eml")]
    [InlineData("quella di dicembre", "pagamento.eml")]
    [InlineData("quella del 15 novembre", "enel.eml")]
    [InlineData("apri la mail del 3 dicembre", "pagamento.eml")]
    [InlineData("apri quella del 20 novembre", "estratto.eml")]
    public void Mail_RispostaBreve_Apre(string f, string file)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
        s.Dice(f);
        Assert.Contains(s.Azioni, r => r.Azione == Azione.ApriMail && (string?)r.Dato == file);
    }

    [Fact]
    public void Mail_QuellaConAllegato_NessunaNeHa()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
        s.Dice("apri quella con l'allegato");
        Assert.StartsWith("Nessuna di queste mail ha allegati", s.UltimaRisposta);
    }
}

public class EsplorazioneNotte9Tests
{
    static Simulatore ConDentista()
    {
        var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.Arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = s.Adesso.Date.AddDays(1).AddHours(16) });
        return s;
    }

    [Theory]
    [InlineData("la farmacia mettila alle 5 del pomeriggio", "Sposto la farmacia a domani alle 17?")]
    [InlineData("il dentista non è più domani ma giovedì", "Sposto la visita al dentista a giovedì 17 dicembre a mezzogiorno?")]
    [InlineData("il dentista non è più domani, ma venerdì", "Sposto la visita al dentista a venerdì 18 dicembre a mezzogiorno?")]
    public void Sposta(string frase, string atteso)
    {
        using var s = ConDentista();
        s.Cervello.Classificatore = _ => ("APP", 0.63f);
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.Equal(atteso, s.UltimaRisposta);
        Assert.Equal(2, s.Arch.Tutti().Count());
    }

    [Fact]
    public void Sposta_OraSenzaMattinaNeSera_PrimaLoChiede()
    {
        using var s = ConDentista();
        s.Cervello.Classificatore = _ => ("APP", 0.63f);
        s.Dice("Ehi Ghiotto, la farmacia mettila alle 5", wake: true);
        Assert.Equal("Di mattina o di sera?", s.UltimaRisposta);
        s.Dice("di sera");
        Assert.Equal("Sposto la farmacia a domani alle 17?", s.UltimaRisposta);
        Assert.Equal(2, s.Arch.Tutti().Count());
    }

    [Theory]
    [InlineData("segna l'affitto ogni 5 del mese alle 9")]
    [InlineData("il 5 di ogni mese alle 9 l'affitto")]
    public void OgniMese(string frase)
    {
        // decisione 8: si segna il 5 di ogni mese (prima: solo il 5 gennaio, con "Le cose che si ripetono non le so ancora segnare")
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.77f);
        s.Segna("Ehi Ghiotto, " + frase, wake: true);
        var serie = Assert.Single(s.Arch.SerieVive());
        Assert.Equal("FREQ=MONTHLY;BYMONTHDAY=5", serie.Regola.Scritta());
        Assert.Equal("l'affitto", serie.Titolo);
        var volte = s.Arch.Tra(s.Adesso, s.Adesso.AddDays(100)).OrderBy(a => a.Inizio).ToList();
        Assert.Equal(new[] { new DateTime(2027, 1, 5, 9, 0, 0), new DateTime(2027, 2, 5, 9, 0, 0), new DateTime(2027, 3, 5, 9, 0, 0) }, volte.Select(a => a.Inizio));
        Assert.All(volte, a => { Assert.Equal("l'affitto", a.Titolo); Assert.Equal(serie.Id, a.Serie); });
        Assert.DoesNotContain("si ripetono", s.UltimaRisposta);
        Assert.Contains("Il 5 di ogni mese alle 9", s.UltimaRisposta);
    }
}

public class EsplorazioneNotte10Tests
{
    [Theory]
    [InlineData("ricorda mi domani alle 10 il medico", "il medico", 10)]
    [InlineData("segna mi il meccanico venerdi alle 9", "il meccanico", 9)]
    [InlineData("domani alle die ci il medico", "il medico", 10)]
    [InlineData("giove di alle un dici il dentista", "il dentista", 11)]
    public void ParoleSpezzate(string frase, string titolo, int ora)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.8f);
        s.Segna("Ehi Ghiotto, " + frase, wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(titolo, a.Titolo);
        Assert.Equal(ora, a.Inizio.Hour);
    }

    [Fact]
    public void SpostaGioveDi()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.Dice("Ehi Ghiotto, sposta il dentista a giove di", wake: true);
        Assert.Equal("Sposto la visita al dentista a giovedì 17 dicembre a mezzogiorno?", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("di che parla")]
    [InlineData("cosa dice")]
    [InlineData("di cosa parlano")]
    [InlineData("che dice la mail")]
    public void Mail_DiCheParla(string f)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
        s.Dice(f);
        Assert.StartsWith("La più recente parla di \"Hai inviato un pagamento\"", s.UltimaRisposta);
    }

    [Fact]
    public void Mail_Chiudi()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
        s.Dice("chiudi");
        Assert.Contains(s.Azioni, r => r.Azione == Azione.Chiudi);
        Assert.Single(s.Posta.Cercate);
    }

    [Theory]
    [InlineData("le mail che ho mandato a Mario", "mario")]
    [InlineData("ha risposto il dottore", "dottore")]
    public void Mail_ParoleInutili(string f, string cercato)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("MAIL", 0.6f);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.Equal(cercato, s.Posta.Cercate.Last());
    }
}

public class EsplorazioneNotte11Tests
{
    [Theory]
    [InlineData("che giorno è il 25", "Il 25 dicembre è venerdì.")]
    [InlineData("in che giorno cade natale", "Il 25 dicembre è venerdì.")]
    [InlineData("il 6 gennaio che giorno è", "Il 6 gennaio 2027 è mercoledì.")]
    [InlineData("che giorno è domani", "Domani è mercoledì 16 dicembre.")]
    [InlineData("quanti giorni mancano a natale", "Mancano 10 giorni: è venerdì 25 dicembre 2026.")]
    [InlineData("quanto manca a capodanno", "Mancano 17 giorni: è venerdì 1 gennaio 2027.")]
    [InlineData("come va oggi", "Benissimo, umano: pancia piena e pelo lucido. Ti serve altro?")]
    [InlineData("hai capito", "Sì! Dimmi pure.")]
    [InlineData("metti la musica", "Scusa, non ho capito. Me lo ripeti?")]
    [InlineData("accendi la luce", "Scusa, non ho capito. Me lo ripeti?")]
    [InlineData("manda un messaggio a Lucia", "I messaggi e le telefonate non li so fare. Io ti ricordo gli appuntamenti, mi segno le cose e cerco nelle mail. Ti serve altro?")]
    [InlineData("chiama mia figlia", "I messaggi e le telefonate non li so fare. Io ti ricordo gli appuntamenti, mi segno le cose e cerco nelle mail. Ti serve altro?")]
    public void Risposte(string frase, string atteso)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.55f);
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.StartsWith(atteso, s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
    }

    [Fact]
    public void QuantoMancaAlDentista_ResteAppuntamento()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.Dice("Ehi Ghiotto, quanto manca al dentista", wake: true);
        Assert.Contains("dentista", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("l'ho presa la pastiglia oggi")]
    [InlineData("la pastiglia l'ho presa")]
    [InlineData("già l'ho presa la pastiglia")]
    public void LhoPresa_Nota(string frase)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("MAIL", 0.37f);
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.Equal("Fatto, me lo segno: oggi hai preso la pastiglia. Ti serve altro?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
    }
}

public class EsplorazioneNotte12Tests
{
    [Theory]
    [InlineData("ricordati che le chiavi sono nel cassetto", "Fatto, me lo segno: le chiavi sono nel cassetto.", "dove sono le chiavi", "Me l'hai detto oggi: le chiavi sono nel cassetto.")]
    [InlineData("segna che gli occhiali li ho messi sul comodino", "Fatto, me lo segno: oggi hai messo gli occhiali sul comodino.", "dove ho messo gli occhiali", "Era oggi: hai messo gli occhiali sul comodino.")]
    public void DoveStanno(string nota, string risposta, string domanda, string ricordo)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.45f);
        s.Dice("Ehi Ghiotto, " + nota, wake: true);
        Assert.StartsWith(risposta, s.UltimaRisposta);
        s.Dice("no");
        s.Dice("Ehi Ghiotto, " + domanda, wake: true);
        Assert.StartsWith(ricordo, s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
    }
}

public class EsplorazioneNotte13Tests
{
    [Theory]
    [InlineData("il 28 è il compleanno di Giulia", "il compleanno di giulia", 9)]
    [InlineData("tra 20 minuti spegni il forno", "spegnere il forno", 10)]
    [InlineData("alle 6 di stasera telefona Carlo", "telefonare a carlo", 18)]
    [InlineData("domani alle 9 chiama il medico", "chiamare il medico", 9)]
    [InlineData("domani alle 11 passa in farmacia", "passare in farmacia", 11)]
    [InlineData("domani alle 16 passa Maria", "passa maria", 16)]
    public void Titoli(string frase, string titolo, int ora)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.8f);
        s.Segna("Ehi Ghiotto, " + frase, wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(titolo, a.Titolo);
        Assert.Equal(ora, a.Inizio.Hour);
        Assert.DoesNotContain(" la passa", s.UltimaRisposta);
        Assert.DoesNotContain("hai spegni", s.UltimaRisposta);
    }

    [Fact]
    public void PassaMaria_ChiedeOra()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, domani pomeriggio passa Maria", wake: true);
        Assert.Equal("A che ora passa maria?", s.UltimaRisposta, ignoreCase: true);
    }
}

/// <summary>Mentre il promemoria bussa: le risposte parlano di QUEL promemoria.</summary>
public class PromemoriaContestoTests
{
    static Simulatore Suona(string? intento = null)
    {
        var s = new Simulatore();
        if (intento != null) s.Cervello.Classificatore = _ => (intento, 0.6f);
        s.Attesa = t => t >= TimeSpan.FromSeconds(8) ? new TaskCompletionSource().Task : Task.CompletedTask;
        var a = new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.AddMinutes(30), Avvisato = true };
        s.Arch.Salva(a);
        _ = s.Conv.Promemoria(new EventoPromemoria(a, s.Cervello.TestoPromemoria(a, s.Adesso), false));
        return s;
    }

    // (dette col nome: sentite senza il nome lo chiudono solo "sì", "ho capito", "ho fatto")
    [Theory]
    [InlineData("adesso vado")] [InlineData("stop")] [InlineData("ora vado")]
    public void Chiude(string f)
    {
        using var s = Suona();
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.True(s.Arch.Tutti().Single().Confermato);
    }

    // (PROM-1, deciso dall'utente: "adesso vado" e "ora vado" parlano della cosa e adesso lo chiudono anche senza il nome;
    // "stop" e' una parola generica e resta fuori)
    [Theory]
    [InlineData("stop")] [InlineData("va bene")] [InlineData("a posto")]
    public void SenzaIlNome_NonChiude(string f)
    {
        using var s = Suona();
        int detto = s.Detto.Count;
        s.Dice(f);
        Assert.False(s.Arch.Tutti().Single().Confermato);
        Assert.True(s.Conv.PromemoriaInCorso);
        Assert.Equal(detto, s.Detto.Count);
    }

    [Theory]
    [InlineData("adesso vado")] [InlineData("ora vado")]
    public void SenzaIlNome_LaFraseSullaCosa_Chiude(string f)
    {
        using var s = Suona();
        s.Dice(f);
        Assert.True(s.Arch.Tutti().Single().Confermato, string.Join(" / ", s.Detto));
        Assert.False(s.Conv.PromemoriaInCorso);
    }

    [Theory]
    [InlineData("non ci vado più")] [InlineData("cancellalo")]
    public void Cancella(string f)
    {
        using var s = Suona("CANCELLA");
        s.Dice(f);
        Assert.StartsWith("Cancello la visita al dentista", s.UltimaRisposta);
        s.Dice("sì");
        Assert.Empty(s.Arch.Tutti());
    }

    [Theory]
    [InlineData("spostalo a domani", "Sposto la visita al dentista a domani")]
    [InlineData("l'hanno spostato", "A quando sposto la visita al dentista?")]
    [InlineData("a che ora era", "Oggi alle 10 e mezza hai la visita al dentista.")]
    [InlineData("dove devo andare", "Oggi alle 10 e mezza hai la visita al dentista.")]
    [InlineData("cosa?", "Oggi alle 10 e mezza hai la visita al dentista.")]
    public void Riferimento(string f, string atteso)
    {
        using var s = Suona(f.Contains("spost") ? "SPOSTA" : "ALTRO");
        s.Dice(f);
        Assert.StartsWith(atteso, s.UltimaRisposta);
    }

    [Fact]
    public void TraUnQuartoDOra_Rimanda()
    {
        using var s = Suona();
        s.Dice("tra un quarto d'ora");
        Assert.Equal("Va bene, te lo ricordo tra 15 minuti.", s.UltimaRisposta);
    }
}

/// <summary>"aggiungi appuntamento ..." -> "Che appuntamento è?" -> (ora se manca) -> "giusto?" -> sì/no/correzione.</summary>
public class CicloAppuntamentoTests
{
    static void Gioca(Simulatore s, params string[] turni)
    {
        s.Dice("Ehi Ghiotto, " + turni[0], wake: true);
        foreach (var t in turni.Skip(1)) s.Dice(t);
    }

    [Theory]
    [InlineData("il dentista", 20, "aggiungi appuntamento domani alle sette", "il dentista", "di sera", "sì ma alle otto di sera", "sì")]
    [InlineData("il dentista", 20, "aggiungi appuntamento domani alle sette", "il dentista", "di sera", "alle 8 di sera", "sì")]
    [InlineData("il dentista", 19, "segnami un appuntamento domani alle sette", "ehm il dentista", "di sera", "sì")]
    [InlineData("il dottore", 19, "aggiungi appuntamento domani alle sette", "il dentista", "di sera", "no", "no il dottore", "sì")]
    [InlineData("il notaio", 10, "domani ho un appuntamento fissato con", "il notaio", "alle 10", "sì")]
    [InlineData("appuntamento con il notaio", 10, "domani ho un appuntamento alle 10", "col notaio", "sì")]
    [InlineData("dall'ortopedico", 11, "mi hanno dato appuntamento per giovedì", "dall'ortopedico", "alle 11", "sì")]
    [InlineData("il dentista", 19, "aggiungi appuntamento", "il dentista", "domani", "alle sette di sera", "sì")]
    [InlineData("il dentista", 19, "aggiungi appuntamento", "il dentista", "domani alle sette di sera", "sì")]
    public void Ciclo(string titolo, int ora, params string[] turni)
    {
        using var s = new Simulatore();
        Gioca(s, turni);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(titolo, a.Titolo);
        Assert.Equal(ora, a.Inizio.Hour);
    }

    [Fact]
    public void ManCaOra_Chiede()
    {
        using var s = new Simulatore();
        Gioca(s, "domani ho un appuntamento fissato con", "il notaio");
        Assert.Equal("A che ora devi andare dal notaio?", s.UltimaRisposta);
        s.Dice("alle 10");
        Assert.Equal("Domani alle 10 devi andare dal notaio: giusto?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
    }
}

public class EsplorazioneNotte14Tests
{
    [Fact]
    public void QuellaDiNovembre_DueMail_Restringe()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
        s.Dice("quella di novembre");
        Assert.StartsWith("Di che anno?", s.UltimaRisposta);
        Assert.DoesNotContain(s.Azioni, r => r.Azione == Azione.ApriMail);
    }

    [Theory]
    [InlineData("no sbagliato")] [InlineData("no hai capito male")] [InlineData("no, non è giusto")] [InlineData("no no")]
    public void Giusto_NoSbagliato_Richiede(string no)
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, aggiungi appuntamento domani alle sette", wake: true);
        s.Dice("il dentista");
        Assert.Equal("Di mattina o di sera?", s.UltimaRisposta);
        s.Dice("di sera");
        s.Dice(no);
        Assert.StartsWith("Forse ho capito male", s.UltimaRisposta);
    }
}

public class OrettaTests
{
    [Theory]
    [InlineData("avvisami un'oretta prima", "Va bene, per \"il meccanico\" ti avviso un'ora prima.")]
    [InlineData("avvisami una mezzoretta prima", "Va bene, per \"il meccanico\" ti avviso mezz'ora prima.")]
    public void Preavviso(string f, string atteso)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = t => t.Contains("prima") ? ("PREAVVISO", 0.61f) : ("APP", 0.8f);
        s.Segna("Ehi Ghiotto, domani alle 10 il meccanico", wake: true);
        s.Dice(f);
        Assert.StartsWith(atteso, s.UltimaRisposta);
    }
}

public class EsplorazioneNotte15Tests
{
    [Theory]
    [InlineData("stanotte alle 2 la pastiglia", 2026, 12, 16, 2, "la pastiglia")]
    [InlineData("alle 3 di notte la pastiglia", 2026, 12, 16, 3, "la pastiglia")]
    [InlineData("domani alle 11 di notte la pastiglia", 2026, 12, 16, 23, "la pastiglia")]
    [InlineData("a febbraio il 3 alle 9 il dentista", 2027, 2, 3, 9, "il dentista")]
    [InlineData("il 3 febbraio dell'anno prossimo alle 9 il dentista", 2027, 2, 3, 9, "il dentista")]
    public void Date(string frase, int a, int m, int g, int h, string titolo)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.8f);
        s.Segna("Ehi Ghiotto, " + frase, wake: true);
        var x = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(a, m, g, h, 0, 0), x.Inizio);
        Assert.Equal(titolo, x.Titolo);
    }
}

public class EsplorazioneNotte16Tests
{
    [Theory]
    [InlineData("cerca le mail di paypal degli ultimi tre mesi", "paypal")]
    [InlineData("cerca la mail di paypal che parla di enel", "paypal enel")]
    public void ParoleCercate(string f, string cercato)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("MAIL", 0.64f);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.Equal(cercato, s.Posta.Cercate.Last());
    }

    [Fact]
    public void SiDiDicembre_Restringe()
    {
        using var s = new Simulatore();
        s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
        s.Dice("sì, di dicembre");
        Assert.DoesNotContain("Dimmi pure", s.UltimaRisposta);
    }
}

public class BanchiNuoviTests
{
    [Theory]
    [InlineData("aggiungi un impegno domani alle 10", "IMPEGNI")]
    [InlineData("aggiungi un impegno domani alle 10", "GRAZIE")]
    [InlineData("segna un impegno per domani alle 10", "IMPEGNI")]
    public void AggiungiImpegno_ChiedeCosa(string f, string intento)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => (intento, 0.64f);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.Equal("Che appuntamento è?", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("oggi com'è messa?")] [InlineData("come sono messo domani")] [InlineData("com'è la giornata oggi")]
    public void ComeSonoMesso(string f)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.42f);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.Contains("impegni", s.UltimaRisposta);
    }
}

public class EsplorazioneNotte17Tests
{
    static Simulatore ConDue()
    {
        var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.Arch.Salva(new Appuntamento { Titolo = "farmacia", Inizio = s.Adesso.Date.AddDays(1).AddHours(16) });
        return s;
    }

    [Fact]
    public void CancellaDue()
    {
        using var s = ConDue();
        s.Cervello.Classificatore = _ => ("CANCELLA", 0.72f);
        s.Dice("Ehi Ghiotto, cancella il dentista e la farmacia", wake: true);
        Assert.StartsWith("Cancello la visita al dentista di domani a mezzogiorno e la farmacia di domani alle 16?", s.UltimaRisposta);
        s.Dice("sì");
        Assert.Empty(s.Arch.Tutti());
    }

    [Fact]
    public void SpostaTutti()
    {
        using var s = ConDue();
        s.Cervello.Classificatore = _ => ("SPOSTA", 0.71f);
        s.Dice("Ehi Ghiotto, sposta tutti gli appuntamenti di domani a giovedì", wake: true);
        Assert.StartsWith("Sposto i 2 impegni di domani a", s.UltimaRisposta);
        s.Dice("sì");
        Assert.All(s.Arch.Tutti(), a => Assert.Equal(17, a.Inizio.Day));
        Assert.Contains(s.Arch.Tutti(), a => a.Inizio.Hour == 16);
    }

    [Theory]
    [InlineData("il dentista invece che domani è dopodomani", "SPOSTA", "Sposto la visita al dentista a giovedì 17 dicembre a mezzogiorno?")]
    [InlineData("metti la farmacia un'ora dopo", "PREAVVISO", "Sposto la farmacia a domani alle 17?")]
    [InlineData("metti la farmacia mezz'ora prima", "PREAVVISO", "Sposto la farmacia a domani alle 15 e mezza?")]
    [InlineData("la farmacia la faccio un altro giorno", "PREAVVISO", "A quando sposto la farmacia?")]
    public void Sposta(string f, string intento, string atteso)
    {
        using var s = ConDue();
        s.Cervello.Classificatore = _ => (intento, 0.58f);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.Equal(atteso, s.UltimaRisposta);
    }
}

public class EsplorazioneNotte18Tests
{
    [Theory]
    [InlineData("scusa se ti disturbo, ma mi segni il dentista venerdì alle 10?", "il dentista", 10)]
    [InlineData("per cortesia mi ricordi di chiamare Anna alle 6?", "chiamare anna", 18)]
    [InlineData("mi faresti il piacere di segnare la visita lunedì alle 9?", "la visita", 9)]
    [InlineData("sarebbe possibile segnare la cena di sabato alle 8?", "la cena", 20)]
    [InlineData("per favore domani alle 10 il dentista", "il dentista", 10)]
    [InlineData("buongiorno, domani alle 10 il dentista", "il dentista", 10)]
    public void Educate(string frase, string titolo, int ora)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.79f);
        s.Segna("Ehi Ghiotto, " + frase, wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(titolo, a.Titolo);
        Assert.Equal(ora, a.Inizio.Hour);
    }

    [Fact]
    public void AvvisamiAlle9()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.79f);
        s.Segna("Ehi Ghiotto, domani alle 10 il dentista ma avvisami alle 9", wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal("il dentista", a.Titolo);
        Assert.Equal(60, a.PreavvisoMin);
    }

    [Theory]
    [InlineData("ok perfetto grazie a domani")] [InlineData("va bene grazie ci vediamo")] [InlineData("grazie mille, a presto")]
    public void Congedi(string f)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("DORMI", 0.25f);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.True(s.Dorme);
        Assert.Empty(s.Arch.Tutti());
    }
}

public class GiroAudio10Tests
{
    [Theory]
    [InlineData("venti dicembre alle si di sera a Cina da Mario", "alle sei di sera a cena da Mario")]
    public void ParoleSentiteMale(string sentito, string atteso)
        => Assert.Contains(atteso, Ghiotto.Core.Correzioni.Applica(sentito));
}

public class EsplorazioneNotte19Tests
{
    [Theory]
    [InlineData("giovedì mi vedo con Franco al bar alle cinque", "appuntamento con franco al bar", 17)]
    [InlineData("il 4 gennaio devo andare a fare il prelievo alle 7 e mezza", "fare il prelievo", 7)]
    [InlineData("domani le analisi alle 7", "le analisi", 7)]
    [InlineData("non farmi dimenticare la pastiglia stasera alle 10", "la pastiglia", 22)]
    public void Titoli(string frase, string titolo, int ora)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.79f);
        s.Segna("Ehi Ghiotto, " + frase, wake: true, parte: "di pomeriggio");
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(titolo, a.Titolo);
        Assert.Equal(ora, a.Inizio.Hour);
    }

    [Fact]
    public void MattinaPresto_NonNelTitolo()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.79f);
        s.Dice("Ehi Ghiotto, domani mattina presto devo portare la macchina dal meccanico", wake: true);
        Assert.DoesNotContain("presto", s.UltimaRisposta);
        Assert.Contains("portare la macchina dal meccanico", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("mi è arrivato qualcosa?")] [InlineData("c'è posta per me?")] [InlineData("ci sono mail nuove?")]
    public void PostaNuova_LeUltime(string frase)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("MAIL", 0.63f);
        s.Dice("Ehi Ghiotto, " + frase, wake: true);
        Assert.DoesNotContain("Che mail cerchi", s.UltimaRisposta);
    }

    static Simulatore Suona(string? intento = null)
    {
        var s = new Simulatore();
        if (intento != null) s.Cervello.Classificatore = _ => (intento, 0.6f);
        s.Attesa = t => t >= TimeSpan.FromSeconds(8) ? new TaskCompletionSource().Task : Task.CompletedTask;
        var a = new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.AddMinutes(30), Avvisato = true };
        s.Arch.Salva(a);
        _ = s.Conv.Promemoria(new EventoPromemoria(a, s.Cervello.TestoPromemoria(a, s.Adesso), false));
        return s;
    }

    // (dette col nome: sentite senza il nome lo chiudono solo "sì", "ho capito", "ho fatto")
    [Theory]
    [InlineData("ci sono già andato")] [InlineData("sono pronto")] [InlineData("ci sto andando")]
    public void Promemoria_Chiude(string f)
    {
        using var s = Suona("ALTRO");
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.True(s.Arch.Tutti().Single().Confermato);
    }

    // (PROM-1, deciso dall'utente: queste tre frasi parlano della cosa del promemoria e adesso lo chiudono anche senza il nome;
    // prima questa prova chiedeva che NON lo chiudessero. Le parole generiche restano fuori)
    [Theory]
    [InlineData("ci sono già andato")] [InlineData("sono pronto")] [InlineData("ci sto andando")]
    public void Promemoria_SenzaIlNome_LaFraseSullaCosa_Chiude(string f)
    {
        using var s = Suona("ALTRO");
        s.Dice(f);
        Assert.True(s.Arch.Tutti().Single().Confermato, string.Join(" / ", s.Detto));
        Assert.False(s.Conv.PromemoriaInCorso);
    }

    [Theory]
    [InlineData("va bene")] [InlineData("ok")] [InlineData("a posto")] [InlineData("certo")]
    public void Promemoria_SenzaIlNome_NonChiude(string f)
    {
        using var s = Suona("ALTRO");
        int detto = s.Detto.Count;
        s.Dice(f);
        Assert.False(s.Arch.Tutti().Single().Confermato);
        Assert.True(s.Conv.PromemoriaInCorso);
        Assert.Equal(detto, s.Detto.Count);
    }

    [Theory]
    [InlineData("me lo ridici più tardi")] [InlineData("me lo ripeti tra dieci minuti")]
    public void Promemoria_Rimanda(string f)
    {
        using var s = Suona("ALTRO");
        s.Dice(f);
        Assert.StartsWith("Va bene, te lo ricordo", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("sei un gatto?", "gatto")] [InlineData("mi sento solo", "qui con te")]
    public void Chiacchiere(string f, string pezzo)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.5f);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.Contains(pezzo, s.UltimaRisposta);
    }

    [Fact]
    public void QuandoDevoAndareDalDottore_NonCe()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("IMPEGNI", 0.74f);
        s.Dice("Ehi Ghiotto, quando devo andare dal dottore?", wake: true);
        Assert.StartsWith("Non trovo nessun appuntamento dal dottore nel calendario", s.UltimaRisposta);
    }
}

public class MedicineTests
{
    [Theory]
    [InlineData("la pastiglia", "devi prendere la pastiglia")] [InlineData("le gocce", "devi prendere le gocce")] [InlineData("il dentista", "devi andare dal dentista")]
    public void Hai(string t, string atteso) => Assert.Equal(atteso, Frasi.Hai(t));
}

public class EsplorazioneNotte20Tests
{
    static Simulatore ConDentista()
    {
        var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        return s;
    }

    [Fact]
    public void TrenoDelle8_TitoloPulito()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.8f);
        s.Segna("Ehi Ghiotto, domani devo prendere il treno delle 8", wake: true);
        Assert.Equal("prendere il treno", Assert.Single(s.Arch.Tutti()).Titolo);
    }

    [Fact]
    public void RitirareLeAnalisiAlle5_DiPomeriggio()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.8f);
        s.Segna("Ehi Ghiotto, ricordami alle 5 di ritirare le analisi", wake: true);
        Assert.Equal(17, Assert.Single(s.Arch.Tutti()).Inizio.Hour);
    }

    [Fact]
    public void IlDentistaDiDomaniSpostaloAVenerdi()
    {
        using var s = ConDentista();
        s.Cervello.Classificatore = _ => ("SPOSTA", 0.72f);
        s.Dice("Ehi Ghiotto, il dentista di domani spostalo a venerdì", wake: true);
        Assert.StartsWith("Sposto la visita al dentista a venerdì", s.UltimaRisposta);
    }

    [Fact]
    public void SpostaDiUnOra_Avanti()
    {
        using var s = ConDentista();
        s.Cervello.Classificatore = _ => ("SPOSTA", 0.69f);
        s.Dice("Ehi Ghiotto, sposta il dentista di un'ora", wake: true);
        Assert.StartsWith("Sposto la visita al dentista a domani alle 13", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("ho tempo venerdì mattina?")] [InlineData("sono libero giovedì?")]
    public void HoTempo_Impegni(string f)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.46f);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.Contains("non hai impegni", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("mi ha risposto il geometra?", "geometra")] [InlineData("quante mail ho?", null)] [InlineData("cosa c'è di nuovo nella posta?", null)]
    public void Mail(string f, string? parola)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.3f);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.DoesNotContain("Che mail cerchi", s.UltimaRisposta);
        Assert.DoesNotContain("non ho capito", s.UltimaRisposta);
        if (parola != null) Assert.Contains(s.Posta.Cercate, c => c.Contains(parola));
        Assert.DoesNotContain(s.Posta.Cercate, c => c.Contains("quante"));
    }

    [Theory]
    [InlineData("ghiotto ti voglio bene")] [InlineData("sei bravissimo")]
    public void Complimenti(string f)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("GRAZIE", 0.65f);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.Matches("^(Grazie!|Lo so, umano)", s.UltimaRisposta);
    }

    [Fact]
    public void CodiceDelCancello_SiSegnaESiRitrova()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.25f);
        s.Dice("Ehi Ghiotto, ricordati che il codice del cancello è 1234", wake: true);
        Assert.StartsWith("Fatto", s.UltimaRisposta);
        s.Dice("Ehi Ghiotto, qual è il codice del cancello?", wake: true);
        Assert.Contains("1234", s.UltimaRisposta);
    }

    static Simulatore Suona(string? intento = null)
    {
        var s = new Simulatore();
        if (intento != null) s.Cervello.Classificatore = _ => (intento, 0.6f);
        s.Attesa = t => t >= TimeSpan.FromSeconds(8) ? new TaskCompletionSource().Task : Task.CompletedTask;
        var a = new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.AddMinutes(30), Avvisato = true };
        s.Arch.Salva(a);
        _ = s.Conv.Promemoria(new EventoPromemoria(a, s.Cervello.TestoPromemoria(a, s.Adesso), false));
        return s;
    }

    [Theory]
    [InlineData("non ci vado")] [InlineData("oggi non posso andare")]
    public void Promemoria_NonCiVado_ChiedeCancella(string f)
    {
        using var s = Suona("NO");
        s.Dice(f);
        Assert.StartsWith("Cancello la visita al dentista", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("sono in ritardo di mezz'ora")] [InlineData("ritardo di mezz'ora")]
    public void Promemoria_Ritardo_Sposta(string f)
    {
        using var s = Suona("PREAVVISO");
        s.Dice(f);
        Assert.StartsWith("Sposto la visita al dentista", s.UltimaRisposta);
        s.Dice("sì");
        Assert.Equal(s.Adesso.AddMinutes(60).Minute, s.Arch.Tutti().Single().Inizio.Minute);
    }
}

public class PrendiNotaTests
{
    [Fact]
    public void PrendiNota_NonNelTitolo()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.7f);
        s.Segna("Ehi Ghiotto, prendi nota: la cena da Mario dopodomani alle 9", wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal("la cena da mario", a.Titolo);
        Assert.Equal(21, a.Inizio.Hour);
    }
}

public class EsplorazioneNotte21Tests
{
    static Simulatore ConFarmacia()
    {
        var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "in farmacia", Inizio = s.Adesso.Date.AddDays(1).AddHours(16) });
        return s;
    }

    [Fact]
    public void RicordamiLaPastiglia_NonELaFarmacia()
    {
        using var s = ConFarmacia();
        s.Cervello.Classificatore = _ => ("APP", 0.44f);
        s.Dice("Ehi Ghiotto, ricordami di prendere la pastiglia", wake: true);
        Assert.DoesNotContain("farmacia", s.UltimaRisposta);
        s.Dice("alle 8 di sera").Conferma();
        Assert.Contains(s.Arch.Tutti(), a => a.Titolo == "prendere la pastiglia" && a.Inizio.Hour == 20);
    }

    [Fact]
    public void ChiediCosa_NonLoSo()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.38f);
        s.Dice("Ehi Ghiotto, aggiungi appuntamento", wake: true);
        Assert.Equal("Che appuntamento è?", s.UltimaRisposta);
        s.Dice("non lo so");
        Assert.StartsWith("Va bene", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
    }

    [Fact]
    public void EIlGiornoDopo()
    {
        using var s = ConFarmacia();
        s.Cervello.Classificatore = _ => ("IMPEGNI", 0.76f);
        s.Dice("Ehi Ghiotto, che impegni ho oggi?", wake: true);
        s.Cervello.Classificatore = _ => ("ALTRO", 0.31f);
        s.Dice("e il giorno dopo?");
        Assert.Contains("farmacia", s.UltimaRisposta);
    }

    [Fact]
    public void CapodannoDiSera_Il31()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.8f);
        s.Segna("Ehi Ghiotto, capodanno a casa di Paolo alle 9 di sera", wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(s.Adesso.Year, 12, 31, 21, 0, 0), a.Inizio);
        Assert.Contains("devi andare a casa di paolo", s.UltimaRisposta);
    }
}

public class FrasiSporcheTests
{
    [Theory]
    [InlineData("ehm domani ehm alle dieci il dentista")] [InlineData("domani domani alle 10 il dentista")] [InlineData("domani alle 10 il il dentista")]
    public void TitoloPulito(string f)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.8f);
        s.Segna("Ehi Ghiotto, " + f, wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal("il dentista", a.Titolo);
        Assert.Equal(10, a.Inizio.Hour);
    }
}

public class EsplorazioneNotte22Tests
{
    [Theory]
    [InlineData("le chiavi sono nel cassetto della cucina", "dove sono le chiavi?", "cassetto")]
    [InlineData("il numero del medico è 333 1234567", "qual è il numero del medico?", "333")]
    [InlineData("la password del wifi è gattone", "qual è la password del wifi?", "gattone")]
    public void FattiSenzaRicordati(string fatto, string domanda, string pezzo)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.3f);
        s.Dice("Ehi Ghiotto, " + fatto, wake: true);
        Assert.StartsWith("Fatto", s.UltimaRisposta);
        s.Dice("Ehi Ghiotto, " + domanda, wake: true);
        Assert.Contains(pezzo, s.UltimaRisposta);
    }

    [Fact]
    public void CosaTiHoDetto()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("NOTA", 0.5f);
        s.Dice("Ehi Ghiotto, ho messo le chiavi nel cassetto", wake: true);
        s.Dice("Ehi Ghiotto, cosa ti ho detto oggi?", wake: true);
        Assert.Contains("chiavi nel cassetto", s.UltimaRisposta);
        s.Dice("Ehi Ghiotto, cosa ti ho detto ieri?", wake: true);
        Assert.Contains("non mi hai detto niente", s.UltimaRisposta);
    }

    [Fact]
    public void LaCenaEDaMario_NonEUnaNota()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.8f);
        s.Segna("Ehi Ghiotto, la cena è da Mario sabato alle 8", wake: true);
        Assert.Single(s.Arch.Tutti());
    }
}

public class FattoSubitoDopoTests
{
    [Fact]
    public void DomandaSubitoDopo_NonEEco()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.3f);
        s.Dice("Ehi Ghiotto, il numero del medico è 333 1234567", wake: true);
        Assert.Contains("il numero del medico è 333", s.UltimaRisposta);
        s.Dice("qual è il numero del medico?");
        Assert.StartsWith("Me l'hai detto oggi: il numero del medico è 333", s.UltimaRisposta);
    }
}

public class UltimaVoltaTests
{
    [Fact]
    public void UltimaVoltaDalDentista()
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "il dentista", Inizio = s.Adesso.AddDays(-20) });
        s.Cervello.Classificatore = _ => ("PASSATO", 0.73f);
        s.Dice("Ehi Ghiotto, quando è stata l'ultima volta che sono andato dal dentista?", wake: true);
        Assert.Contains("dentista", s.UltimaRisposta);
        Assert.DoesNotContain("Non trovo", s.UltimaRisposta);
    }
}

public class PromemoriaRisposte2Tests
{
    static Simulatore Suona(string? intento = null)
    {
        var s = new Simulatore();
        if (intento != null) s.Cervello.Classificatore = _ => (intento, 0.6f);
        s.Attesa = t => t >= TimeSpan.FromSeconds(8) ? new TaskCompletionSource().Task : Task.CompletedTask;
        var a = new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.AddMinutes(30), Avvisato = true };
        s.Arch.Salva(a);
        _ = s.Conv.Promemoria(new EventoPromemoria(a, s.Cervello.TestoPromemoria(a, s.Adesso), false));
        return s;
    }

    // (col nome, anche in mezzo alla frase: sentite senza il nome lo chiudono solo "sì", "ho capito", "ho fatto")
    [Theory]
    [InlineData("grazie ghiotto ci vado")] [InlineData("Ehi Ghiotto, lo so lo so")] [InlineData("Ehi Ghiotto, non mi ricordavo grazie")]
    [InlineData("Ehi Ghiotto, meno male che me l'hai detto")] [InlineData("Ehi Ghiotto, ah è vero")] [InlineData("Ehi Ghiotto, hai ragione")]
    public void Chiude(string f)
    {
        using var s = Suona("ALTRO");
        s.Dice(f);
        Assert.True(s.Arch.Tutti().Single().Confermato, string.Join(" / ", s.Detto));
    }

    // (PROM-1, deciso dall'utente: "lo so lo so", "non mi ricordavo grazie", "meno male che me l'hai detto" parlano della cosa e
    // adesso lo chiudono anche senza il nome; "ah è vero", "hai ragione" e "meno male" da soli sono generici e restano fuori)
    [Theory]
    [InlineData("ah è vero")] [InlineData("hai ragione")] [InlineData("meno male")]
    public void SenzaIlNome_NonChiude(string f)
    {
        using var s = Suona("ALTRO");
        int detto = s.Detto.Count;
        s.Dice(f);
        Assert.False(s.Arch.Tutti().Single().Confermato, string.Join(" / ", s.Detto));
        Assert.True(s.Conv.PromemoriaInCorso);
        Assert.Equal(detto, s.Detto.Count);
    }

    [Theory]
    [InlineData("lo so lo so")] [InlineData("non mi ricordavo grazie")] [InlineData("meno male che me l'hai detto")]
    public void SenzaIlNome_LaFraseSullaCosa_Chiude(string f)
    {
        using var s = Suona("ALTRO");
        s.Dice(f);
        Assert.True(s.Arch.Tutti().Single().Confermato, string.Join(" / ", s.Detto));
        Assert.False(s.Conv.PromemoriaInCorso);
    }

    [Theory]
    [InlineData("fra dieci minuti me lo ricordi", 10)] [InlineData("dammi ancora dieci minuti", 10)]
    [InlineData("aspetta un attimo", 5)] [InlineData("altri cinque minuti", 5)]
    public void Rimanda(string f, int minuti)
    {
        using var s = Suona("APP");
        s.Dice(f);
        Assert.Equal($"Va bene, te lo ricordo tra {minuti} minuti.", s.UltimaRisposta);
        Assert.Single(s.Arch.Tutti());
    }
}

public class OraEImpegniTests
{
    [Theory]
    [InlineData("che ore sono e che impegni ho oggi?")] [InlineData("che impegni ho oggi e che ore sono?")]
    public void TutteEDue(string f)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("IMPEGNI", 0.7f);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.StartsWith("Sono le", s.UltimaRisposta);
        Assert.Contains("impegni", s.UltimaRisposta);
    }
}

public class FrasiTroncateTests
{
    [Theory]
    [InlineData("ho un appuntamento", "dal dentista", "domani alle 10", 10)]
    [InlineData("devo andare", "in banca", "venerdì alle 9", 9)]
    [InlineData("ricordami di", "chiamare Anna", "stasera alle 7", 19)]
    public void ChiedeCosa_PoiQuando(string f, string cosa, string quando, int ora)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.42f);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.Equal("Che appuntamento è?", s.UltimaRisposta);
        s.Dice(cosa);
        Assert.StartsWith("Quando", s.UltimaRisposta);
        s.Dice(quando);
        Assert.EndsWith("giusto?", s.UltimaRisposta);
        s.Dice("sì");
        Assert.Equal(ora, Assert.Single(s.Arch.Tutti()).Inizio.Hour);
    }

    [Theory]
    [InlineData("domani alle")] [InlineData("venerdì devo")]
    public void ConGiorno_ChiedeCosa(string f)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.5f);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.Equal("Che appuntamento è?", s.UltimaRisposta);
    }
}

public class EsplorazioneNotte25Tests
{
    [Fact]
    public void AvvisamiAlle9_DopoAverSegnato()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.7f);
        s.Segna("Ehi Ghiotto, domani alle 10 il dentista", wake: true);
        s.Dice("avvisami alle 9");
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(60, a.PreavvisoMin);
        Assert.StartsWith("Va bene, per \"il dentista\" ti avviso domani alle 9", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("quando è il prossimo impegno?")] [InlineData("cosa devo fare dopo?")]
    public void Prossimi(string f)
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.Cervello.Classificatore = _ => ("IMPEGNI", 0.75f);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.StartsWith("Il prossimo", s.UltimaRisposta);
    }
}

public class EspressioniTempoTests
{
    [Theory]
    [InlineData("domani alle otto meno dieci il treno", 7, 50)]
    [InlineData("dopodomani a ora di pranzo da Lucia", 13, 0)]
    [InlineData("giovedì all'ora di cena da Lucia", 20, 0)]
    [InlineData("domani alle tre meno un quarto il dottore", 14, 45)]
    public void Ore(string f, int h, int m)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.8f);
        s.Segna("Ehi Ghiotto, " + f, wake: true, parte: "di pomeriggio");
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(h, a.Inizio.Hour); Assert.Equal(m, a.Inizio.Minute);
    }

    [Theory]
    [InlineData("a fine mese alle 10 il bollo", 12, 31)]
    [InlineData("a metà gennaio alle 9 la revisione", 1, 15)]
    [InlineData("a inizio febbraio alle 9 la revisione", 2, 1)]
    public void Giorni(string f, int mese, int giorno)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.8f);
        s.Segna("Ehi Ghiotto, " + f, wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(mese, a.Inizio.Month); Assert.Equal(giorno, a.Inizio.Day);
    }
}

public class MailModiTests
{
    [Theory]
    [InlineData("controlla la posta")] [InlineData("guarda se c'è posta")] [InlineData("dai un'occhiata alla posta")] [InlineData("hai controllato le mail?")]
    [InlineData("ci sono messaggi nuovi nella posta?")]
    public void LeUltime(string f)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("MAIL", 0.6f);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.DoesNotContain("Che mail cerchi", s.UltimaRisposta);
        Assert.DoesNotContain(s.Posta.Cercate, c => c.Contains("occhiata") || c.Contains("controll"));
    }

    [Theory]
    [InlineData("cerca nella posta la parola ricevuta", "ricevuta")] [InlineData("cerca le mail dove c'è scritto pagamento", "pagamento")]
    public void LaParola(string f, string parola)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("MAIL", 0.6f);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.Contains(s.Posta.Cercate, c => c.Trim('"') == parola);
    }
}

public class ParoleTraVirgoletteTests
{
    [Fact]
    public void ParolaVuotaTraVirgolette_Resta()
    {
        Assert.Contains("ricevuta", Posta.Parole("\"ricevuta\""));
        Assert.DoesNotContain("ricevuta", Posta.Parole("ricevuta"));
    }
}

public class ComandiBaseTests
{
    [Theory]
    [InlineData("non mi serve niente")] [InlineData("per ora niente")] [InlineData("mi hai stufato")] [InlineData("lasciami in pace")]
    public void ADormire(string f)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("NO", 0.6f);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.True(s.Dorme);
    }

}

public class EsplorazioneNotte29Tests
{
    [Theory]
    [InlineData("cerca la mail con la bolletta della luce", "bolletta luce")]
    [InlineData("c'è qualcosa dalle poste?", "poste")]
    public void MailParolePulite(string f, string atteso)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("MAIL", 0.65f);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.Contains(atteso, s.Posta.Cercate.Last());
        Assert.DoesNotContain("appuntamento", s.Posta.Cercate.Last());
        Assert.DoesNotContain("dalle", s.Posta.Cercate.Last());
    }

    [Fact]
    public void TuttiILunediNonNelTitolo()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.8f);
        s.Segna("Ehi Ghiotto, ho la fisioterapia tutti i lunedì alle dieci", wake: true);
        // decisione 8: e' la fisioterapia di ogni lunedi' (prima: solo lunedi' 21); "tutti i lunedì" non e' nel titolo di nessuna volta
        var serie = Assert.Single(s.Arch.SerieVive());
        Assert.Equal("la fisioterapia", serie.Titolo);
        Assert.Equal("FREQ=WEEKLY;BYDAY=MO", serie.Regola.Scritta());
        var volte = s.Arch.Tra(s.Adesso, s.Adesso.AddDays(30)).OrderBy(a => a.Inizio).ToList();
        Assert.Equal(new[] { new DateTime(2026, 12, 21, 10, 0, 0), new DateTime(2026, 12, 28, 10, 0, 0), new DateTime(2027, 1, 4, 10, 0, 0), new DateTime(2027, 1, 11, 10, 0, 0) },
                     volte.Select(a => a.Inizio));
        Assert.All(volte, a => Assert.Equal("la fisioterapia", a.Titolo));
    }

    [Fact]
    public void IlMedicoMiHaDettoDiTornare()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("SPOSTA", 0.42f);
        s.Dice("Ehi Ghiotto, il medico mi ha detto di tornare tra due settimane", wake: true);
        Assert.Contains("A che ora", s.UltimaRisposta);
        Assert.Contains("medico", s.UltimaRisposta);
        s.Dice("alle dieci");
        s.Dice("sì");
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(2026, 12, 29, 10, 0, 0), a.Inizio);
        Assert.Contains("medico", a.Titolo);
    }
}

public class PromemoriaGiaLoSapevoTests
{
    static Simulatore Suona()
    {
        var s = new Simulatore();
        s.Attesa = t => t >= TimeSpan.FromSeconds(8) ? new TaskCompletionSource().Task : Task.CompletedTask;
        var a = new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.AddMinutes(30), Avvisato = true };
        s.Arch.Salva(a);
        _ = s.Conv.Promemoria(new EventoPromemoria(a, s.Cervello.TestoPromemoria(a, s.Adesso), false));
        return s;
    }

    // (dette col nome; "l'ho già fatto" e' una frase chiara e basta da sola)
    [Theory]
    [InlineData("Ehi Ghiotto, lo sapevo già")] [InlineData("Ehi Ghiotto, lo so già")] [InlineData("Ehi Ghiotto, già lo so")]
    [InlineData("Ehi Ghiotto, non ti preoccupare")] [InlineData("Ehi Ghiotto, tranquillo, ci penso io")] [InlineData("Ehi Ghiotto, me lo ricordavo")]
    [InlineData("Ehi Ghiotto, l'ho già presa")] [InlineData("l'ho già fatto")] [InlineData("Ehi Ghiotto, ho già pagato")]
    public void Conferma(string f)
    {
        using var s = Suona();
        s.Dice(f);
        Assert.False(s.Conv.PromemoriaInCorso, string.Join(" / ", s.Detto));
        Assert.True(s.Arch.Tutti().Single().Confermato);
    }

    // (PROM-1, deciso dall'utente: le frasi che parlano della cosa - lo sa, l'ha gia' fatta, ci pensa lui - adesso lo chiudono
    // anche sentite senza il nome; prima questa prova chiedeva che non bastassero. Le parole generiche restano fuori)
    [Theory]
    [InlineData("lo sapevo già")] [InlineData("lo so già")] [InlineData("già lo so")]
    [InlineData("tranquillo, ci penso io")] [InlineData("me lo ricordavo")] [InlineData("l'ho già presa")] [InlineData("ho già pagato")]
    public void SenzaIlNome_LaFraseSullaCosa_Conferma(string f)
    {
        using var s = Suona();
        s.Dice(f);
        Assert.False(s.Conv.PromemoriaInCorso, string.Join(" / ", s.Detto));
        Assert.True(s.Arch.Tutti().Single().Confermato);
    }

    // le parole generiche sentite senza il nome non bastano: il promemoria va avanti
    [Theory]
    [InlineData("non ti preoccupare")] [InlineData("tranquillo")] [InlineData("stai tranquillo")] [InlineData("va bene")]
    public void SenzaIlNome_NonConferma(string f)
    {
        using var s = Suona();
        int detto = s.Detto.Count;
        s.Dice(f);
        Assert.True(s.Conv.PromemoriaInCorso, string.Join(" / ", s.Detto));
        Assert.False(s.Arch.Tutti().Single().Confermato);
        Assert.Equal(detto, s.Detto.Count);
    }
}

public class EsplorazioneNotte31Tests
{
    [Theory]
    [InlineData("mi raccomando ricordami che sabato alle dieci c'è il mercato", "il mercato")]
    [InlineData("mi è venuto in mente che domani alle dieci devo chiamare il comune", "chiamare il comune")]
    [InlineData("a natale pranziamo da mio fratello all'una", "il pranzo da mio fratello")]
    [InlineData("senti Ghiotto, domani alle otto devo andare a fare le analisi", "fare le analisi")]
    [InlineData("la befana alle quattro viene mia nipote", "mia nipote")]
    public void TitoliPuliti(string f, string titolo)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.8f);
        s.Segna("Ehi Ghiotto, " + f, wake: true, parte: "di pomeriggio");
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Contains(titolo, a.Titolo);
        Assert.DoesNotContain("raccomando", a.Titolo);
        Assert.DoesNotContain("mente", a.Titolo);
    }

    [Fact]
    public void BefanaESeiGennaio()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.8f);
        s.Segna("Ehi Ghiotto, la befana alle quattro viene mia nipote", wake: true, parte: "di pomeriggio");
        Assert.Equal(new DateTime(2027, 1, 6, 16, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    [Theory]
    [InlineData("oggi ho finito?")] [InlineData("devo uscire domani?")] [InlineData("ho finito per oggi?")]
    public void DomandeImpegni(string f)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("IMPEGNI", 0.3f);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.Empty(s.Arch.Tutti());
        Assert.Matches("impegn", s.UltimaRisposta);
    }

    [Fact]
    public void FammiVedereLaPosta()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("MAIL", 0.64f);
        s.Dice("Ehi Ghiotto, fammi vedere la posta", wake: true);
        Assert.StartsWith("Ho trovato", s.UltimaRisposta);
    }
}

public class SonoAndatoTests
{
    [Theory]
    [InlineData("sono andato dal barbiere", "quando sono andato dal barbiere?", "barbiere")]
    [InlineData("ieri sono stata in banca", "quando sono stata in banca?", "banca")]
    [InlineData("stamattina sono passato in farmacia", "quando sono passato in farmacia?", "farmacia")]
    public void SegnaERisponde(string nota, string domanda, string parola)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.51f);
        s.Dice("Ehi Ghiotto, " + nota, wake: true);
        Assert.StartsWith("Fatto, me lo segno", s.UltimaRisposta);
        s.Cervello.Classificatore = _ => ("PASSATO", 0.72f);
        s.Dice("Ehi Ghiotto, " + domanda, wake: true);
        Assert.Contains(parola, s.UltimaRisposta);
        Assert.DoesNotContain("Non trovo", s.UltimaRisposta);
    }

    [Fact]
    public void DomandaNonENota()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("PASSATO", 0.72f);
        s.Dice("Ehi Ghiotto, sono andato dal barbiere?", wake: true);
        Assert.DoesNotContain("me lo segno", s.UltimaRisposta);
    }
}

public class CambioIdeaNellaFraseTests
{
    [Theory]
    [InlineData("domani alle 10 ho il dentista anzi alle 11", 16, 11, "dentista")]
    [InlineData("segna il dentista domani alle 10 no aspetta alle 11", 16, 11, "dentista")]
    [InlineData("lunedì no anzi martedì alle nove il parrucchiere", 22, 9, "parrucchiere")]
    [InlineData("giovedì ho il cardiologo alle nove ma non sono sicuro dell'ora", 17, 9, "cardiologo")]
    [InlineData("domani alle dieci, cioè alle dieci e mezza, vado dal medico", 16, 10, "medico")]
    public void ValeQuelloDettoDopo(string f, int giorno, int ora, string titolo)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.8f);
        s.Segna("Ehi Ghiotto, " + f, wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(giorno, a.Inizio.Day);
        Assert.Equal(ora, a.Inizio.Hour);
        Assert.Contains(titolo, a.Titolo);
        Assert.DoesNotMatch(@"\b(anzi|aspetta|alle|sicuro|cioe|cioè)\b", a.Titolo);
    }

    [Theory]
    [InlineData("tra un quarto d'ora chiamami che devo uscire", "uscire")]
    [InlineData("domenica alle una a pranzo vengono i miei figli", "vengono i miei figli")]
    public void Titoli(string f, string titolo)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.8f);
        s.Segna("Ehi Ghiotto, " + f, wake: true, parte: "di pomeriggio");
        var a = Assert.Single(s.Arch.Tutti());
        Assert.StartsWith(titolo, a.Titolo);
    }
}

public class GiroAudio11Tests
{
    [Theory]
    [InlineData("ho fatto ieri?")] [InlineData("devo fare oggi?")] [InlineData("cosa ho fatto ieri?")] [InlineData("devo fare domani?")]
    public void DomandaSenzaCosa(string f)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("SI", 0.4f);
        s.Dice("Ehi Ghiotto, che ore sono?", wake: true);
        s.Dice(f);
        Assert.False(s.Dorme);
        Assert.Matches("impegn|dentista", s.UltimaRisposta);
    }

    /// <summary>Dopo "Ti serve altro?" chiudono solo no / basta / a posto / grazie: "ho fatto" non lo manda piu' a dormire,
    /// e' una conferma come "ok" (cioe' un si': "Dimmi!"). "a posto" chiude come prima.</summary>
    [Fact]
    public void HoFattoResta()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("SI", 0.6f);
        s.Dice("Ehi Ghiotto, che ore sono?", wake: true);
        s.Dice("ho fatto");
        Assert.False(s.Dorme);
        Assert.Equal("Dimmi!", s.UltimaRisposta);
    }

    [Fact]
    public void APostoResta()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("SI", 0.6f);
        s.Dice("Ehi Ghiotto, che ore sono?", wake: true);
        s.Dice("a posto");
        Assert.True(s.Dorme);
        Assert.Equal(Cervello.FraseDormo, s.UltimaRisposta);
    }
}

public class SeguitiTests
{
    static Simulatore Nuovo(string tipo = "APP")
    {
        var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.Arch.Salva(new Appuntamento { Titolo = "in farmacia", Inizio = s.Adesso.Date.AddDays(1).AddHours(16) });
        s.Cervello.Classificatore = f => Testo.Normalizza(f) switch
        {
            var x when x.Contains("cancell") => ("CANCELLA", 0.69f),
            var x when x.Contains("spost") => ("SPOSTA", 0.72f),
            var x when x.Contains("che ora") => ("IMPEGNI", 0.76f),
            _ => (tipo, 0.8f)
        };
        return s;
    }

    [Fact]
    public void CancellaloDopoAverloSegnato()
    {
        using var s = Nuovo();
        s.Segna("Ehi Ghiotto, segna il parrucchiere giovedì alle 10", wake: true);
        s.Dice("cancellalo");
        Assert.Contains("parrucchiere", s.UltimaRisposta);
        s.Dice("sì");
        Assert.DoesNotContain(s.Arch.Tutti(), a => a.Titolo.Contains("parrucchiere"));
        Assert.Contains(s.Arch.Tutti(), a => a.Titolo.Contains("dentista"));
    }

    [Fact]
    public void SpostaloDopoLaDomanda()
    {
        using var s = Nuovo();
        s.Dice("Ehi Ghiotto, a che ora è il dentista?", wake: true);
        s.Dice("spostalo alle tre");
        // "alle tre" senza dire se di mattina o di sera: prima lo chiede
        Assert.Equal("Di mattina o di sera?", s.UltimaRisposta);
        s.Dice("di pomeriggio");
        Assert.StartsWith("Sposto la visita al dentista", s.UltimaRisposta);
        s.Dice("sì");
        Assert.Contains(s.Arch.Tutti(), a => a.Titolo.Contains("dentista") && a.Inizio.Hour == 15);
    }

    [Fact]
    public void ELaFarmacia()
    {
        using var s = Nuovo();
        s.Dice("Ehi Ghiotto, a che ora è il dentista?", wake: true);
        s.Cervello.Classificatore = _ => ("ALTRO", 0.53f);
        s.Dice("e la farmacia?");
        Assert.Contains("farmacia", s.UltimaRisposta);
        Assert.DoesNotContain("dentista", s.UltimaRisposta);
    }

    [Fact]
    public void Dove()
    {
        using var s = Nuovo();
        s.Dice("Ehi Ghiotto, a che ora è il dentista?", wake: true);
        s.Cervello.Classificatore = _ => ("TORNA", 0.48f);
        s.Dice("dove?");
        Assert.Contains("dentista", s.UltimaRisposta);
    }

    [Fact]
    public void EACapodanno()
    {
        using var s = Nuovo("ORA");
        s.Dice("Ehi Ghiotto, quanti giorni mancano a natale?", wake: true);
        s.Cervello.Classificatore = _ => ("ALTRO", 0.46f);
        s.Dice("e a capodanno?");
        Assert.StartsWith("Mancano 17 giorni", s.UltimaRisposta);
    }

    [Fact]
    public void EAncheIlMeccanico()
    {
        using var s = Nuovo();
        s.Segna("Ehi Ghiotto, segna il parrucchiere giovedì alle 10", wake: true);
        s.Segna("e anche venerdì alle 11 il meccanico");
        Assert.Contains(s.Arch.Tutti(), a => a.Titolo == "il meccanico" && a.Inizio == new DateTime(2026, 12, 18, 11, 0, 0));
    }

    [Fact]
    public void RicordameloAncheAlleSei()
    {
        using var s = Nuovo();
        s.Segna("Ehi Ghiotto, ricordami di chiamare Luigi alle 5", wake: true);
        s.Dice("ricordamelo anche alle 6");
        Assert.Equal(2, s.Arch.Tutti().Count(a => a.Titolo.Contains("luigi", StringComparison.OrdinalIgnoreCase)));
        Assert.Contains(s.Arch.Tutti(), a => a.Inizio == new DateTime(2026, 12, 15, 18, 0, 0));
    }

    [Fact]
    public void EQuelleDiEnel()
    {
        using var s = Nuovo("MAIL");
        s.Dice("Ehi Ghiotto, cerca le mail di paypal", wake: true);
        s.Cervello.Classificatore = _ => ("ALTRO", 0.45f);
        s.Dice("e quelle di enel?");
        Assert.Equal("enel", s.Posta.Cercate.Last());
    }
}

public class PromemoriaRisposte3Tests
{
    static Simulatore Suona()
    {
        var s = new Simulatore();
        s.Attesa = t => t >= TimeSpan.FromSeconds(8) ? new TaskCompletionSource().Task : Task.CompletedTask;
        var a = new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.AddMinutes(30), Avvisato = true };
        s.Arch.Salva(a);
        _ = s.Conv.Promemoria(new EventoPromemoria(a, s.Cervello.TestoPromemoria(a, s.Adesso), false));
        return s;
    }

    [Theory]
    [InlineData("ma è oggi?")] [InlineData("oggi?")] [InlineData("già?")]
    public void ChiedeQuando(string f)
    {
        using var s = Suona();
        s.Cervello.Classificatore = _ => ("ORA", 0.55f);
        s.Dice(f);
        Assert.Contains("dentista", s.UltimaRisposta);
        Assert.DoesNotContain("Sono le", s.UltimaRisposta);
    }

    // (dette col nome: sentite senza il nome lo chiudono solo "sì", "ho capito", "ho fatto")
    [Theory]
    [InlineData("me n'ero dimenticato, grazie")] [InlineData("me lo stavo dimenticando")]
    public void Chiude(string f)
    {
        using var s = Suona();
        s.Cervello.Classificatore = _ => ("NO", 0.18f);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.False(s.Conv.PromemoriaInCorso, string.Join(" / ", s.Detto));
    }

    // (PROM-1, deciso dall'utente: "me n'ero dimenticato" e "me lo stavo dimenticando" parlano della cosa e adesso lo chiudono
    // anche sentite senza il nome; prima questa prova chiedeva che non bastassero. Le parole generiche restano fuori)
    [Theory]
    [InlineData("me n'ero dimenticato, grazie")] [InlineData("me lo stavo dimenticando")]
    public void SenzaIlNome_LaFraseSullaCosa_Chiude(string f)
    {
        using var s = Suona();
        s.Cervello.Classificatore = _ => ("NO", 0.18f);
        s.Dice(f);
        Assert.False(s.Conv.PromemoriaInCorso, string.Join(" / ", s.Detto));
        Assert.True(s.Arch.Tutti().Single().Confermato);
    }

    [Theory]
    [InlineData("meno male")] [InlineData("ah, è vero")] [InlineData("grazie")]
    public void SenzaIlNome_NonChiude(string f)
    {
        using var s = Suona();
        s.Cervello.Classificatore = _ => ("NO", 0.18f);
        int detto = s.Detto.Count;
        s.Dice(f);
        Assert.True(s.Conv.PromemoriaInCorso, string.Join(" / ", s.Detto));
        Assert.False(s.Arch.Tutti().Single().Confermato);
        Assert.Equal(detto, s.Detto.Count);
    }
}

public class ChiacchiereTests
{
    [Theory]
    [InlineData("cosa sai fare?", "Per esempio")] [InlineData("aiuto", "Per esempio")] [InlineData("mi aiuti?", "Per esempio")]
    [InlineData("che cosa puoi fare?", "Per esempio")] [InlineData("quanti anni hai?", "gatto")] [InlineData("ho fame", "frigo")]
    public void Risposte(string f, string parola)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.5f);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.Contains(parola, s.UltimaRisposta);
    }

    /// <summary>I saluti non chiudono piu' la conversazione (la chiudono solo no / basta / a posto / grazie) e non sono comandi:
    /// non lo mandano a dormire, non segnano niente, e il classificatore non li scambia per un'altra richiesta.</summary>
    [Theory]
    [InlineData("vado a letto")] [InlineData("esco, ci vediamo dopo")] [InlineData("adesso vado a dormire anch'io")]
    public void Saluta(string f)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("TORNA", 0.3f);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.False(s.Dorme);
        Assert.False(s.Nascosto);
        Assert.Equal("Scusa, non ho capito. Me lo ripeti?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
    }
}

public class AbbreviazioniTests
{
    [Theory]
    [InlineData("dott rossi domani alle 10", "dottor rossi")]
    [InlineData("domani h 10 dottore", "dottore")]
    [InlineData("domani alle 11 dott.ssa Bianchi", "dottoressa bianchi")]
    public void Titoli(string f, string titolo)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.8f);
        s.Segna("Ehi Ghiotto, " + f, wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Contains(titolo, a.Titolo, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(" h ", " " + a.Titolo + " ");
    }

    [Fact]
    public void LeggiPosta()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("MAIL", 0.61f);
        s.Dice("Ehi Ghiotto, leggi posta", wake: true);
        Assert.StartsWith("Ho trovato", s.UltimaRisposta);
    }
}

public class CicloAppuntamento2Tests
{
    [Fact]
    public void MiAggiungiUnAppuntamento()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.68f);
        s.Dice("Ehi Ghiotto, mi aggiungi un appuntamento alle 5?", wake: true);
        Assert.Equal("Che appuntamento è?", s.UltimaRisposta);
        s.Cervello.Classificatore = _ => ("ALTRO", 0.32f);
        s.Dice("l'avvocato");
        Assert.EndsWith("giusto?", s.UltimaRisposta);
        s.Dice("sì");
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Contains("avvocato", a.Titolo);
        Assert.Equal(17, a.Inizio.Hour);
    }

    [Fact]
    public void EDalMedico()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.46f);
        s.Dice("Ehi Ghiotto, voglio aggiungere un appuntamento", wake: true);
        s.Dice("è dal medico");
        Assert.Equal("Quando devi andare dal medico?", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("non so quando")] [InlineData("non lo so")] [InlineData("boh")]
    public void NonLoSoQuando(string f)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.5f);
        s.Dice("Ehi Ghiotto, segna un appuntamento", wake: true);
        s.Dice("il dentista");
        s.Dice(f);
        Assert.StartsWith("Va bene: quando lo sai", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
    }
}

public class QuantoMancaTests
{
    [Theory]
    [InlineData("quanto manca al dentista?", "CANCELLA", 0.32f)]
    [InlineData("fra quanto devo andare dal dentista?", "IMPEGNI", 0.73f)]
    [InlineData("quanto tempo ho prima del dentista?", "IMPEGNI", 0.62f)]
    [InlineData("tra quanto è il dentista?", "IMPEGNI", 0.69f)]
    [InlineData("quanti giorni mancano al dentista?", "CANCELLA", 0.35f)]
    public void DiceQuantoManca(string f, string intento, float sic)
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(3).AddHours(12) });
        s.Cervello.Classificatore = _ => (intento, sic);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.Contains("dentista", s.UltimaRisposta);
        Assert.Contains("Mancano", s.UltimaRisposta);
    }

    [Fact]
    public void NonSegnato()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("CANCELLA", 0.35f);
        s.Dice("Ehi Ghiotto, quanti giorni mancano al compleanno di mia nipote?", wake: true);
        Assert.StartsWith("Non trovo il compleanno di mia nipote nel calendario", s.UltimaRisposta);
    }
}

public class CortesiaTests
{
    [Theory]
    [InlineData("potresti per favore segnarmi il dentista domani alle 10", "dentista")]
    [InlineData("avrei bisogno di segnare una visita dal cardiologo giovedì alle 9", "cardiologo")]
    [InlineData("Ghiotto ascolta, domani alle 10 ho il dentista, segnatelo", "dentista")]
    [InlineData("allora, domani mattina alle nove devo andare in posta, me lo segni?", "posta")]
    [InlineData("ti dispiacerebbe ricordarmi di chiamare Anna stasera alle 8?", "chiamare anna")]
    public void TitoloPulito(string f, string parola)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.8f);
        s.Segna("Ehi Ghiotto, " + f, wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Contains(parola, a.Titolo, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch(@"\b(potresti|favore|bisogno|segnare|segnatelo|segni|ghiotto|ascolta|dispiacerebbe)\b", a.Titolo.ToLowerInvariant());
    }

    [Theory]
    [InlineData("saresti così gentile da cercarmi le mail di paypal?", "paypal")]
    [InlineData("volevo chiederti se mi è arrivata la mail della banca", "banca")]
    public void Mail(string f, string cercata)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("MAIL", 0.64f);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.Equal(cercata, s.Posta.Cercate.Last());
    }

    [Theory]
    [InlineData("mi sono dimenticato, a che ora era il dentista?", "PASSATO", 0.72f)]
    [InlineData("non mi ricordo più quando ho il dentista", "CANCELLA", 0.56f)]
    public void Premesse(string f, string intento, float sic)
    {
        using var s = new Simulatore();
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = s.Adesso.Date.AddDays(1).AddHours(12) });
        s.Cervello.Classificatore = _ => (intento, sic);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.StartsWith("Domani a mezzogiorno", s.UltimaRisposta);
        Assert.DoesNotContain("Cancello", s.UltimaRisposta);
    }
}

public class MailModi2Tests
{
    [Theory]
    [InlineData("ci sono mail non lette?")] [InlineData("mail importanti")] [InlineData("qualcuno mi ha mandato una mail?")]
    public void UltimeMail(string f)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("MAIL", 0.5f);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.StartsWith("Ho trovato", s.UltimaRisposta);
    }

    [Fact]
    public void UltimaDiPaypalSenzaVerbo()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("MAIL", 0.65f);
        s.Dice("Ehi Ghiotto, l'ultima mail di paypal", wake: true);
        Assert.StartsWith("Ecco l'ultima mail", s.UltimaRisposta);
    }

    [Theory]
    [InlineData("mandami una mail")] [InlineData("scrivimi una mail")]
    public void NonScrive(string f)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("MAIL", 0.63f);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.StartsWith("Le mail posso solo cercarle", s.UltimaRisposta);
    }

    [Fact]
    public void Inviate()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("MAIL", 0.62f);
        s.Dice("Ehi Ghiotto, le mail inviate", wake: true);
        Assert.DoesNotContain("inviate", s.Posta.Cercate.LastOrDefault() ?? "");
    }
}

public class CalendarioVistaTests
{
    [Theory]
    [InlineData("mostrami il calendario di gennaio", "gennaio")]
    [InlineData("il mese prossimo", "gennaio")]
    [InlineData("mostrami domani", "Domani")]
    [InlineData("fammi vedere la settimana prossima", "settimana")]
    public void MostraPeriodo(string f, string parola)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("IMPEGNI", 0.6f);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.Contains(parola, s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
    }
}

public class GiroAudio12Tests
{
    [Theory]
    [InlineData("Dopo domanda le 9.45 analisi del sangue", 17, 9, 45)]
    public void DopoDomanda(string f, int g, int h, int m)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.8f);
        s.Segna("Ehi Ghiotto, " + f, wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(2026, 12, g, h, m, 0), a.Inizio);
        Assert.DoesNotContain("domanda", a.Titolo);
    }

    [Fact]
    public void EgnaDiChe()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("PASSATO", 0.6f);
        s.Dice("Ehi Ghiotto, egna di che oggi ho preso la pastiglia.", wake: true);
        Assert.StartsWith("Fatto, me lo segno", s.UltimaRisposta);
    }

    [Fact]
    public void Canonica()
    {
        Assert.Equal("10", MentreParla.Canonica("dieci"));
        Assert.Equal("hai", MentreParla.Canonica("ai"));
    }
}

public class FrasiConVerboTests
{
    [Theory]
    [InlineData("mia figlia mi viene a prendere", "mia figlia ti viene a prendere")]
    [InlineData("il fisioterapista viene a casa", "il fisioterapista viene a casa")]
    [InlineData("viene l'idraulico", "viene l'idraulico")]
    [InlineData("la visita", "hai la visita")]
    public void Hai(string titolo, string atteso) => Assert.Equal(atteso, Frasi.Hai(titolo));

    [Fact]
    public void DomandaOra() => Assert.Equal("A che ora viene il tecnico ad aggiustare la lavatrice?", Frasi.DomandaOra("il tecnico viene ad aggiustare la lavatrice"));
}

public class EsitazioniTests
{
    [Theory]
    [InlineData("allora... domani... aspetta che ci penso... alle dieci il dentista", "dentista", 10)]
    [InlineData("eeh come si dice, l'oculista, giovedì alle tre", "oculista", 15)]
    [InlineData("domani, ehm, devo andare, coso, dal dottore alle nove", "dottore", 9)]
    [InlineData("domani alle dieci o alle undici, non ricordo, il dentista", "dentista", 10)]
    [InlineData("cioè volevo dire domani alle dieci il dentista", "dentista", 10)]
    public void TitoloPulito(string f, string atteso, int ora)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.8f);
        s.Segna("Ehi Ghiotto, " + f, wake: true, parte: "di pomeriggio");
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Contains(atteso, a.Titolo);
        Assert.DoesNotMatch(@"(?i)coso|eeh|ehm|aspetta|come si dice|volevo|ricordo|undici", a.Titolo);
        Assert.Equal(ora, a.Inizio.Hour);
    }

    [Theory]
    [InlineData("niente, ho sbagliato")]
    [InlineData("scusa ho sbagliato")]
    [InlineData("non era per te")]
    [InlineData("non dicevo a te")]
    [InlineData("stavo parlando con mia moglie")]
    public void NonEraPerTe(string f)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("ALTRO", 0.4f);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.True(s.Dorme);
        Assert.Empty(s.Arch.Tutti());
    }
}

public class PromemoriaRelativoTests
{
    [Theory]
    [InlineData("fra un'ora ricordami di chiamare Mario", 11, 0)]
    [InlineData("ricordami tra venti minuti di prendere la pastiglia", 10, 20)]
    public void AvvisaAllOraGiusta(string f, int h, int m)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.8f);
        s.Segna("Ehi Ghiotto, " + f, wake: true);
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new TimeSpan(h, m, 0), a.Inizio.TimeOfDay);
        Assert.Equal(0, a.PreavvisoMin);
    }

    [Fact]
    public void HaiVistoSe_NonCercaVisto()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("MAIL", 0.6f);
        s.Dice("Ehi Ghiotto, hai visto se mi ha scritto mia figlia?", wake: true);
        Assert.DoesNotContain(s.Posta.Cercate, c => c.Contains("visto"));
    }
}

public class ParteDelGiornoTests
{
    static Simulatore ConDue()
    {
        var s = new Simulatore();
        var d = s.Adesso.Date.AddDays(1);
        s.Arch.Salva(new Appuntamento { Titolo = "visita al dentista", Inizio = d.AddHours(12) });
        s.Arch.Salva(new Appuntamento { Titolo = "in farmacia", Inizio = d.AddHours(16) });
        s.Cervello.Classificatore = _ => ("IMPEGNI", 0.76f);
        return s;
    }

    [Fact]
    public void DomaniPomeriggio_SoloQuelli()
    {
        using var s = ConDue();
        s.Dice("Ehi Ghiotto, ho qualcosa domani pomeriggio?", wake: true);
        Assert.Contains("farmacia", s.UltimaRisposta);
        Assert.DoesNotContain("dentista", s.UltimaRisposta);
    }

    [Fact]
    public void DomaniMattinaLibero()
    {
        using var s = ConDue();
        s.Dice("Ehi Ghiotto, domani mattina sono libero?", wake: true);
        Assert.StartsWith("Sì, domani mattina sei libero", s.UltimaRisposta);
    }

    [Fact]
    public void GiovediLibero()
    {
        using var s = ConDue();
        s.Dice("Ehi Ghiotto, sono libero dopodomani?", wake: true);
        Assert.StartsWith("Sì,", s.UltimaRisposta);
    }
}

public class UltimaMailDomandaTests
{
    [Theory]
    [InlineData("di chi è l'ultima mail?")]
    [InlineData("chi mi ha scritto l'ultima mail?")]
    [InlineData("leggi l'ultima mail")]
    public void ApreLUltima(string f)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("MAIL", 0.6f);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.StartsWith("Ecco l'ultima mail", s.UltimaRisposta);
    }
}


public class PromemoriaCancellaloTests
{
    [Theory]
    [InlineData("non ci vado più, cancellalo")]
    [InlineData("cancellalo pure")]
    public void ChiedeDiCancellareQuello(string f)
    {
        var s = new Simulatore();
        s.Attesa = t => t >= TimeSpan.FromSeconds(8) ? new TaskCompletionSource().Task : Task.CompletedTask;
        var a = new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.AddMinutes(30), Avvisato = true };
        s.Arch.Salva(a);
        _ = s.Conv.Promemoria(new EventoPromemoria(a, s.Cervello.TestoPromemoria(a, s.Adesso), false));
        using (s)
        {
            s.Dice(f);
            Assert.StartsWith("Cancello", s.UltimaRisposta);
            Assert.Contains("dentista", s.UltimaRisposta);
        }
    }
}

public class ViaggiDiMattinaTests
{
    [Theory]
    [InlineData("domani alle 7 e 45 prendo il treno per Roma", 7, 45)]
    [InlineData("domani alle sei parte l'aereo", 6, 0)]
    [InlineData("domani alle sette dal dentista", 19, 0)]
    public void Ora(string f, int h, int m)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("APP", 0.8f);
        s.Segna("Ehi Ghiotto, " + f, wake: true, parte: "di sera");
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new TimeSpan(h, m, 0), a.Inizio.TimeOfDay);
    }
}

public class ParolaSolaTests
{
    [Theory]
    [InlineData("appuntamento", "ALTRO")]
    [InlineData("promemoria", "NASCONDI")]
    [InlineData("nuovo appuntamento", "APP")]
    public void ChiedeCheAppuntamento(string f, string intento)
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => (intento, 0.4f);
        s.Dice("Ehi Ghiotto, " + f, wake: true);
        Assert.Equal("Che appuntamento è?", s.UltimaRisposta);
    }

    [Fact]
    public void CheGiornoEOggi()
    {
        using var s = new Simulatore();
        s.Cervello.Classificatore = _ => ("ORA", 0.63f);
        s.Dice("Ehi Ghiotto, che giorno è oggi?", wake: true);
        Assert.StartsWith("Oggi è ", s.UltimaRisposta);
    }
}

public class GiornoGiaPassatoTests
{
    static Simulatore Il17() => new(new DateTime(2026, 12, 17, 10, 0, 0));

    [Fact]
    public void ChiedeConferma_SiLoAggiunge()
    {
        using var s = Il17();
        s.Dice("Ehi Ghiotto, il 16 ho da prendere un volo alle 4 di mattina", wake: true);
        Assert.Equal("Siccome il 16 di questo mese è passato, immagino tu ti riferisca al 16 gennaio: sabato 16 gennaio 2027 alle 4 devi prendere un volo, giusto?", s.UltimaRisposta);
        Assert.Empty(s.Arch.Tutti());
        s.Dice("sì");
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(2027, 1, 16, 4, 0, 0), a.Inizio);
        Assert.Contains("prendere un volo", a.Titolo);
    }

    [Fact]
    public void No_ChiedeLaData_PoiLaUsa()
    {
        using var s = Il17();
        s.Dice("Ehi Ghiotto, il 16 alle 4 di mattina ho il volo", wake: true);
        s.Dice("no");
        Assert.Equal("Allora ripetimi la data, per favore.", s.UltimaRisposta);
        s.Dice("il 26");
        Assert.Equal("Sabato 26 dicembre alle 4 hai il volo: giusto?", s.UltimaRisposta);
        s.Dice("sì");
        var a = Assert.Single(s.Arch.Tutti());
        Assert.Equal(new DateTime(2026, 12, 26, 4, 0, 0), a.Inizio);
    }

    [Fact]
    public void No_EUnAltroGiornoPassato_RichiedeConferma()
    {
        using var s = Il17();
        s.Dice("Ehi Ghiotto, il 16 alle 4 di mattina ho il volo", wake: true);
        s.Dice("no");
        s.Dice("il 10");
        Assert.StartsWith("Siccome il 10 di questo mese è passato", s.UltimaRisposta);
        s.Dice("sì");
        Assert.Equal(new DateTime(2027, 1, 10, 4, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }

    [Fact]
    public void GiornoNonPassato_NessunaDomanda()
    {
        using var s = Il17();
        s.Dice("Ehi Ghiotto, il 20 alle 10 ho il dentista", wake: true);
        // nessuna domanda sul mese: solo la conferma di sempre
        Assert.Equal("Domenica 20 dicembre alle 10 devi andare dal dentista: giusto?", s.UltimaRisposta);
        s.Dice("sì");
        Assert.StartsWith("Ok!", s.UltimaRisposta);
    }

    [Fact]
    public void ConChiediCosa_UnaSolaDomanda()
    {
        using var s = Il17();
        s.Dice("Ehi Ghiotto, aggiungi appuntamento il 16 alle 10", wake: true);
        Assert.Equal("Che appuntamento è?", s.UltimaRisposta);
        s.Dice("il dentista");
        Assert.StartsWith("Siccome il 16 di questo mese è passato, immagino tu ti riferisca al 16 gennaio:", s.UltimaRisposta);
        Assert.EndsWith("giusto?", s.UltimaRisposta);
        s.Dice("sì");
        Assert.Equal(new DateTime(2027, 1, 16, 10, 0, 0), Assert.Single(s.Arch.Tutti()).Inizio);
    }
}
