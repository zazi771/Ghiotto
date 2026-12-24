using Ghiotto.Core;
using Xunit;

namespace Ghiotto.Core.Tests;

/// <summary>
/// PD-3 - Dopo una ricerca nel computer che trova PIU' cose ("Ho trovato i seguenti risultati.") non c'e' nessuna domanda in
/// sospeso. Un "si'" e basta ("sì", "ok", "va bene", "sì grazie": TUTTA la frase e' un si') detto col nome, scritto nella barra,
/// o senza il nome entro i 5 secondi, rispondeva "Ok! Ti serve altro?" come se l'elenco non ci fosse, e il papa' non sapeva come
/// aprire. Adesso, come per "aprila", chiede "Quale? Dimmi il numero." e non apre mai la prima di nascosto.
/// Resta com'era: una cosa sola trovata ("Vuoi che la apra?" -> "sì" la apre), nessun elenco ("Ok! Ti serve altro?"),
/// l'elenco chiuso, "no" / "grazie" / "basta", il "sì" a "Ti serve altro?" ("Dimmi!"), il promemoria che bussa.
/// </summary>
public class RevSiDavantiAllElencoTests
{
    const string Ok = "Ok! Ti serve altro?";

    /// <summary>Ha appena mostrato l'elenco delle due bollette (cercate a voce col nome, oppure scritte nella barra).</summary>
    static (Simulatore s, ComputerFinto pc) DopoLElenco(bool scritto = false, string cosa = "bolletta")
    {
        var (s, pc) = RicercaBanco.Nuovo();
        s.Manda(scritto ? cosa : "cerca " + cosa, scritto);
        Assert.True(s.Azioni[^1].File is { Count: > 1 } && s.Azioni[^1].Voce == RicercaBanco.Trovati, s.ToString());
        Assert.False(s.Cervello.AspettaRisposta);                // nessuna domanda in sospeso, nemmeno "Ti serve altro?"
        return (s, pc);
    }

    static string Tutto(Simulatore s) => "\n" + s + "\n--- log\n" + string.Join("\n", s.Log.TakeLast(8));

    public static IEnumerable<object[]> Si() => new[]
    {
        "sì", "si", "Sì.", "sì sì", "sì grazie", "sì dai", "sì, certo", "sì va bene", "ok", "okay", "ok grazie", "ok va bene",
        "va bene", "va bene grazie", "certo", "esatto", "perfetto",
    }.Select(f => new object[] { f });

    // ------------------------------------------------------------ il si' e basta chiede quale
    [Theory]
    [MemberData(nameof(Si))]
    public void ColNome_IlSi_ChiedeQuale_ENonApre(string si)
    {
        foreach (var cosa in new[] { "bolletta", "natale" })
        {
            var (s, pc) = DopoLElenco(cosa: cosa);
            using (s)
            {
                s.Dice("Ehi Ghiotto, " + si, wake: true);
                Assert.True(s.UltimaRisposta == RicercaBanco.Quale, $"\"{si}\"" + Tutto(s));
                Assert.True(pc.Aperti.Count == 0 && !s.HaAperto(), Tutto(s));
                Assert.True(s.Cervello.AspettaRisposta && s.Cervello.AspettaParole, Tutto(s));     // adesso aspetta il numero
            }
        }
    }

    [Theory]
    [MemberData(nameof(Si))]
    public void Scritto_IlSi_ChiedeQuale_ENonApre(string si)
    {
        foreach (var cercatoScrivendo in new[] { true, false })
        {
            var (s, pc) = DopoLElenco(cercatoScrivendo);
            using (s)
            {
                s.Scrive(si);
                Assert.True(s.UltimaRisposta == RicercaBanco.Quale, $"\"{si}\"" + Tutto(s));
                Assert.True(pc.Aperti.Count == 0 && !s.HaAperto(), Tutto(s));
            }
        }
    }

    /// <summary>ASCOLTO-30: finche' e' in piedi davanti all'elenco il si' vale anche senza il nome; tornato a dormire (30 secondi
    /// senza sentire niente) non lo sente piu'. (Con ASCOLTO-5 valeva solo nei primi 5 secondi.)</summary>
    [Theory]
    [InlineData("sì")] [InlineData("sì sì")] [InlineData("ok")] [InlineData("va bene")] [InlineData("certo")] [InlineData("sì grazie")]
    public void SenzaIlNome_InPiedi_ChiedeQuale_TornatoADormireNonSente(string si)
    {
        foreach (var scritto in new[] { false, true })
        foreach (var secondi in new[] { 2, 4, 6, 15, 29 })
        {
            var (s, pc) = DopoLElenco(scritto);
            using (s)
            {
                s.Passano(secondi);
                s.Dice(si, wake: false);
                Assert.True(s.UltimaRisposta == RicercaBanco.Quale && pc.Aperti.Count == 0, $"\"{si}\" {secondi} s dopo l'elenco" + Tutto(s));
            }
        }
        foreach (var secondi in new[] { 30, 31, 60 })
        {
            var (s, pc) = DopoLElenco();
            using (s)
            {
                s.Passano(secondi);
                Assert.True(s.Dorme && s.Nascosto, $"{secondi} s dopo l'elenco" + Tutto(s));
                int detto = s.Detto.Count;
                s.Dice(si, wake: false);
                Assert.True(s.Detto.Count == detto && pc.Aperti.Count == 0, $"\"{si}\" {secondi} s dopo l'elenco" + Tutto(s));
            }
        }
    }

    // ------------------------------------------------------------ dopo "Quale? Dimmi il numero."
    /// <summary>La domanda e' sua: finche' e' in piedi si risponde senza il nome. Dopo 30 secondi senza risposta torna a dormire
    /// e la domanda cade (ASCOLTO-30, deciso dall'utente: prima aspettava la risposta senza limite); l'elenco pero' resta sullo
    /// schermo, quindi la scelta scritta nella barra, o detta col nome, apre ancora.</summary>
    [Theory]
    [InlineData("la seconda", RicercaBanco.Ott)]
    [InlineData("2", RicercaBanco.Ott)]
    [InlineData("due", RicercaBanco.Ott)]
    [InlineData("la prima", RicercaBanco.Nov)]
    [InlineData("apri la prima", RicercaBanco.Nov)]
    [InlineData("l'ultima", RicercaBanco.Ott)]
    public void DopoQuale_LaScelta_Apre(string scelta, string file)
    {
        foreach (var secondi in new[] { 3, 20, 29, 90 })
        foreach (var scritto in new[] { false, true })
        {
            var (s, pc) = DopoLElenco(scritto);
            using (s)
            {
                s.Manda("sì", scritto);
                Assert.Equal(RicercaBanco.Quale, s.UltimaRisposta);
                s.Passano(secondi);
                if (scritto) s.Scrive(scelta);
                else if (secondi < 30) s.Dice(scelta, wake: false);
                else
                {   // e' tornato a dormire: senza il nome non sente, col nome sceglie dall'elenco che e' ancora li'
                    Assert.True(s.Dorme && s.Nascosto && !s.Cervello.AspettaRisposta, Tutto(s));
                    int detto = s.Detto.Count;
                    s.Dice(scelta, wake: false);
                    Assert.True(s.Detto.Count == detto && pc.Aperti.Count == 0, $"\"{scelta}\" senza il nome {secondi} s dopo \"Quale?\"" + Tutto(s));
                    s.Dice("Ghiotto, " + scelta, wake: true);
                }
                Assert.True(pc.Aperti.SequenceEqual(new[] { file }), $"\"{scelta}\" {secondi} s dopo \"Quale?\"" + Tutto(s));
                Assert.Equal("Ecco qua. Ti serve altro?", s.UltimaRisposta);
            }
        }
    }

    /// <summary>Un altro "si'" non dice ancora quale: lo richiede (mai la prima di nascosto). "niente" / "no" lo chiudono.</summary>
    [Theory]
    [InlineData("niente")] [InlineData("no")] [InlineData("lascia stare")] [InlineData("no grazie")]
    public void DopoQuale_UnAltroSi_LoRichiede_ENienteLoChiude(string niente)
    {
        var (s, pc) = DopoLElenco();
        using (s)
        {
            s.Dice("Ehi Ghiotto, sì", wake: true);
            Assert.Equal(RicercaBanco.Quale, s.UltimaRisposta);
            s.Risponde("sì");
            Assert.Equal(RicercaBanco.Quale, s.UltimaRisposta);
            s.Risponde("ok");
            Assert.Equal(RicercaBanco.Quale, s.UltimaRisposta);
            s.Risponde(niente);
            Assert.True(s.UltimaRisposta == "Va bene. Ti serve altro?" && pc.Aperti.Count == 0 && !s.HaAperto(), Tutto(s));
        }
    }

    [Fact]
    public void DopoQuale_UnNumeroCheNonCE_DiceQuanteSono()
    {
        var (s, pc) = DopoLElenco();
        using (s)
        {
            s.Dice("Ehi Ghiotto, sì", wake: true);
            s.Risponde("la terza");
            Assert.True(s.UltimaRisposta.StartsWith("Nella lista ce ne sono solo 2.") && pc.Aperti.Count == 0, Tutto(s));
            s.Risponde("la seconda");
            Assert.True(pc.Aperti.SequenceEqual(new[] { RicercaBanco.Ott }), Tutto(s));
        }
    }

    // ------------------------------------------------------------ quello che resta com'era
    /// <summary>Una frase che comincia con un si' ma dice altro non e' "un si' e basta": non chiede quale.</summary>
    [Theory]
    [InlineData("sì ma dov'è")] [InlineData("sì però non è questa")] [InlineData("ok il prezzo è giusto")] [InlineData("va bene così com'è la situazione")]
    public void UnaFraseCheNonETuttaUnSi_NonChiedeQuale(string frase)
    {
        var (s, pc) = DopoLElenco();
        using (s)
        {
            s.Dice("Ehi Ghiotto, " + frase, wake: true);
            Assert.True(s.UltimaRisposta != RicercaBanco.Quale && pc.Aperti.Count == 0 && !s.HaAperto(), $"\"{frase}\"" + Tutto(s));
        }
    }

    /// <summary>"no", "grazie", "basta" davanti all'elenco rispondono come prima.</summary>
    [Theory]
    [InlineData("no", "Va bene. Ti serve altro?")]
    [InlineData("niente", "Va bene. Ti serve altro?")]
    [InlineData("grazie", "Prego! Ti serve altro?")]
    public void NoEGrazie_ComePrima(string frase, string risposta)
    {
        foreach (var scritto in new[] { false, true })
        {
            if (scritto && frase == "niente") continue;                  // (scritto nella barra "niente" e' una parola da cercare)
            var (s, pc) = DopoLElenco(scritto);
            using (s)
            {
                s.Manda(frase, scritto);
                Assert.True(s.UltimaRisposta == risposta && pc.Aperti.Count == 0, $"\"{frase}\"{(scritto ? " scritto" : "")}" + Tutto(s));
            }
        }
    }

    /// <summary>Una cosa sola trovata: li' la domanda c'e' ("Vuoi che la apra?") e il si' la apre, come sempre.</summary>
    [Theory]
    [InlineData("sì")] [InlineData("ok")] [InlineData("va bene")]
    public void UnaCosaSola_IlSi_LaApre(string si)
    {
        foreach (var scritto in new[] { false, true })
        {
            var (s, pc) = RicercaBanco.Nuovo();
            using (s)
            {
                s.Manda(scritto ? "referto" : "cerca il referto", scritto);
                Assert.EndsWith("Vuoi che la apra?", s.UltimaRisposta);
                s.Manda(si, scritto);
                Assert.True(pc.Aperti.SequenceEqual(new[] { RicercaBanco.Referto }) && s.UltimaRisposta == "Ecco qua. Ti serve altro?", Tutto(s));
            }
        }
    }

    /// <summary>Senza aver cercato niente, o cercando qualcosa che non c'e', il si' resta un si' senza domanda.</summary>
    [Theory]
    [InlineData("sì")] [InlineData("ok")] [InlineData("va bene")] [InlineData("certo")]
    public void SenzaElenco_IlSi_ComePrima(string si)
    {
        foreach (var scritto in new[] { false, true })
        {
            var (s, pc) = RicercaBanco.Nuovo();
            using (s)
            {
                s.Manda(si, scritto);
                Assert.True(s.UltimaRisposta == Ok && pc.Aperti.Count == 0, $"\"{si}\"{(scritto ? " scritto" : "")}" + Tutto(s));
            }
        }
    }

    /// <summary>L'elenco non si vede piu' (la finestra dei risultati e' stata chiusa): il si' non parla di quello.</summary>
    [Theory]
    [InlineData("sì")] [InlineData("ok")] [InlineData("va bene")]
    public void ElencoChiuso_IlSi_ComePrima(string si)
    {
        foreach (var scritto in new[] { false, true })
        {
            var (s, pc) = DopoLElenco(scritto);
            using (s)
            {
                s.ElencoFinoA = null;                                    // la finestra dei risultati si e' chiusa
                s.Manda(si, scritto);
                Assert.True(s.UltimaRisposta == Ok && pc.Aperti.Count == 0, $"\"{si}\"{(scritto ? " scritto" : "")}" + Tutto(s));
            }
        }
    }

    /// <summary>Dopo "... Ti serve altro?" il si' risponde a quella domanda ("Dimmi!"), anche con l'elenco ancora li' accanto.</summary>
    [Fact]
    public void DopoTiServeAltro_IlSi_RispondeAQuello()
    {
        var (s, pc) = DopoLElenco();
        using (s)
        {
            s.Dice("Ehi Ghiotto, apri la prima", wake: true);
            Assert.Equal("Ecco qua. Ti serve altro?", s.UltimaRisposta);
            s.Risponde("sì");
            Assert.True(s.UltimaRisposta == "Dimmi!" && pc.Aperti.Count == 1, Tutto(s));
        }
        (s, pc) = DopoLElenco();
        using (s)
        {
            s.Dice("Ehi Ghiotto, grazie", wake: true);
            Assert.Equal("Prego! Ti serve altro?", s.UltimaRisposta);
            s.Risponde("sì");
            Assert.True(s.UltimaRisposta == "Dimmi!" && pc.Aperti.Count == 0, Tutto(s));
        }
    }

    /// <summary>Mentre un promemoria bussa il "si'" e' la conferma del promemoria, non una domanda sull'elenco.</summary>
    [Fact]
    public void MentreBussaIlPromemoria_IlSi_FermaIlPromemoria()
    {
        var (s, pc) = DopoLElenco();
        using (s)
        {
            s.Attesa = t => t >= TimeSpan.FromSeconds(8) ? new TaskCompletionSource().Task : Task.CompletedTask;
            var a = new Appuntamento { Titolo = "dentista", Inizio = s.Adesso.AddMinutes(30), Avvisato = true };
            s.Arch.Salva(a);
            _ = s.Conv.Promemoria(new EventoPromemoria(a, s.Cervello.TestoPromemoria(a, s.Adesso), false));
            Assert.True(s.Conv.PromemoriaInCorso, Tutto(s));
            s.Dice("sì", wake: false);
            Assert.True(!s.Conv.PromemoriaInCorso && s.Arch.Tutti().Single().Confermato && s.UltimaRisposta == "Bravo! Allora a dopo!", Tutto(s));
            Assert.Empty(pc.Aperti);
        }
    }

    /// <summary>L'elenco degli appuntamenti del tasto Calendario non cambia: li' il si' resta un si' senza domanda
    /// (lo fissa anche TastoCalendarioTests.DopoLElenco_UnSi_NonApreNiente).</summary>
    [Fact]
    public void ElencoDelTastoCalendario_IlSi_ComePrima()
    {
        var (s, _) = RicercaBanco.Nuovo();
        using (s)
        {
            foreach (var q in new[] { new DateTime(2026, 12, 16, 17, 0, 0), new DateTime(2027, 1, 12, 9, 30, 0) })
                s.Arch.Salva(new Appuntamento { Titolo = "dentista", Inizio = q });
            s.Cervello.FiltroCerca = "calendario";
            s.Dice("Ehi Ghiotto, cerca il dentista", wake: true);
            Assert.True(s.Azioni[^1].Appuntamenti is { Count: 2 } && s.UltimaRisposta == RicercaBanco.Trovati, s.ToString());
            s.Dice("Ehi Ghiotto, sì", wake: true);
            Assert.True(s.UltimaRisposta == Ok, Tutto(s));
        }
    }
}
