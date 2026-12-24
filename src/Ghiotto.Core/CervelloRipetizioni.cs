using System.Text.RegularExpressions;

namespace Ghiotto.Core;

/// <summary>
/// Gli impegni che si ripetono (deciso dall'utente): "ogni lunedì alle 9 ho la ginnastica". Si segnano con lo stesso dialogo di
/// ogni altro appuntamento (quello che manca si chiede, poi si ripete tutto con "...: giusto?" e si segna solo dopo il si'); negli
/// elenchi di piu' giorni si dicono una volta sola, in fondo; cancellarli o spostarli chiede "Solo questo o tutte le volte?".
/// </summary>
public sealed partial class Cervello
{
    // ================================================================ segnarli
    /// <summary>Quello che si dice quando la frase si ripete in un modo che non si sa segnare ("ogni due giorni", "il primo
    /// lunedì del mese"): l'appuntamento si segna una volta sola, come prima.</summary>
    const string FraseNonSiRipete = " Le cose che si ripetono così non le so ancora segnare: per ora lo segno solo questa volta.";

    static readonly Regex NonLoSo = new(@"^(ma |eh )?(non lo so|non so|boh|non mi ricordo|non me lo ricordo|non ricordo|non lo ricordo|mah|non so quando|non so a che ora|non lo so ancora|ancora non lo so|non ancora)\b");

    /// <summary>"ogni lunedì alle 9 hai la ginnastica", "dal lunedì al venerdì alle 8 devi prendere la pastiglia".</summary>
    static string DettaSerie(Regola regola, TimeSpan orario, string titolo) =>
        $"{regola.Detta()} {Frasi.Ora(DateTime.MinValue.Date + orario)} {Frasi.Hai(titolo)}";

    /// <summary>La risposta a una domanda fatta mentre si segna un impegno che si ripete puo' ridire o correggere la ripetizione
    /// ("no, ogni martedì", "fino a marzo", "da gennaio", "per due settimane"): il comando con la ripetizione aggiornata e la
    /// risposta senza quelle parole (l'ora, il giorno, la cosa). Senza parole di ripetizione tornano com'erano.</summary>
    static (Comando c, string resto, Ripetizione? detta) ConRipetizioneDetta(Comando c, string risposta)
    {
        if (c.Ripete is not { Regola: not null } prima || Ripetizioni.Trova(risposta, ancheSenzaRegola: true) is not { Chiesta: true } detta) return (c, risposta, null);
        return (c with { Ripete = prima.Con(detta) }, detta.Resto, detta);
    }

    /// <summary>La risposta a "...: giusto?" parla di ripetizioni ("sì, ma ogni lunedì", "tutti i giorni", e per un impegno che
    /// si ripete gia' anche "no, fino a marzo", "da gennaio", "per due settimane"): quello che ha detto, senza il si' o il no
    /// davanti. Null se non ne parla.</summary>
    string? RipetizioneInRisposta(string frase)
    {
        var n = Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SoloSenzaNome(frase)), @"[^a-z0-9: ]+", " "), @"\s+", " ").Trim();
        n = Regex.Replace(n, @"^(?:(?:si|no|nono|ok|okay|esatto|giusto|certo|va bene|ma|pero|anzi|scusa|scusami|ah|oh|eh|e|aspetta|cioe|volevo dire|intendevo|solo che|mi sono sbagliato|ho sbagliato) )+", "");
        if (n.Length == 0) return null;
        bool serie = propostaRipete;
        return Ripetizioni.Trova(n, ancheSenzaRegola: serie) is { Chiesta: true } r && (serie || r.Regola != null) ? n : null;
    }
    /// <summary>La proposta in sospeso ("...: giusto?") e' un impegno che si ripete.</summary>
    bool propostaRipete;

    /// <summary>La risposta a una domanda fatta mentre si segna un appuntamento (da solo) dice che si ripete ("A che ora?" ->
    /// "alle 9, tutti i lunedì"; "...: giusto?" -> "sì, ma ogni settimana"): diventa un impegno che si ripete, con la cosa, il
    /// giorno e l'ora gia' detti e quelli che dice la risposta. Null se la risposta non parla di ripetizioni.</summary>
    Risposta? RispostaCheRipete(Comando c, DataTrovata d, string cosa, string risposta, long? alPostoDi = null)
    {
        if (c.Ripete?.Regola != null) return null;
        var detta = Interprete.SenzaCorrezione(Interprete.SenzaAttivazione(risposta));
        if (Ripetizioni.Trova(detta) is not { Regola: not null } rip) return null;
        var ora = adesso();
        var t = DataOra.Trova(rip.Resto, ora);
        if (cosa.Trim().Length == 0) cosa = Interprete.Pulisci(t?.Resto ?? rip.Resto);
        var dd = d;
        if (t != null && (t.HaData || t.HaOra))
            dd = new DataTrovata((t.HaData ? t.Quando.Date : d.Quando.Date) + (t.HaOra ? t.Quando.TimeOfDay : d.Quando.TimeOfDay), t.HaOra || d.HaOra, t.HaData || d.HaData, cosa, t.Preavviso ?? d.Preavviso)
                 { Parte = t.Parte ?? d.Parte, OraIncerta = t.HaOra ? t.OraIncerta : d.OraIncerta, NomeENumero = t.HaData ? t.NomeENumero : d.NomeENumero, Inesistente = t.Inesistente, Fine = t.Fine ?? d.Fine };
        if (rip.Parte != null && dd.Parte == null) dd = dd with { Parte = rip.Parte };
        return NuovaSerie(c with { Data = dd with { GiornoPassato = null }, Argomento = cosa, Ripete = rip with { AlPostoDi = alPostoDi } }, ora);
    }

    /// <summary>Le parole davanti a una ripetizione detta da sola: la risposta a «Ti serve altro?» ("sì, ogni lunedì"), la
    /// correzione ("no, ogni lunedì", "anzi tutti i giorni"), "è ogni lunedì", "si ripete ogni settimana", "segnalo ogni lunedì".</summary>
    static readonly Regex DavantiAllaRipetizione = new(@"^(?:(?:si|no|nono|ok|okay|ma|pero|anzi|invece|scusa|scusami|ah|oh|eh|e|era|aspetta|cioe|volevo dire|intendevo dire|intendevo|solo che|guarda che|mi sono sbagliato|mi sono sbagliata|ho sbagliato|ho detto male|si ripete|ripetilo|ripetila|segnalo|segnala|mettilo|mettila|fallo|falla|lo faccio|la faccio|ci vado|lo devo fare|la devo fare) )+");

    /// <summary>Appena segnato un appuntamento da solo dice che si ripete: "no, ogni lunedì", "anzi tutti i giorni", "sì, ogni
    /// lunedì" (a «Ti serve altro?»), "è ogni settimana", "no, ogni lunedì alle 10". Quell'appuntamento diventa un impegno che si
    /// ripete: come ogni impegno nuovo che si ripete si ridice tutto con "...: giusto?" e si segna solo dopo il si' (e allora
    /// l'appuntamento segnato prima e' la sua prima volta: non ne restano due).
    /// Null se la frase non dice solo questo: una frase intera con un'altra cosa ("ogni giorno alle 8 prendo la pastiglia") e'
    /// un impegno nuovo; un'ora o un giorno detti senza una parola di correzione davanti anche.</summary>
    Risposta? AppenaSegnatoSiRipete(Appuntamento u, string frase, DateTime ora)
    {
        if (u.Serie != null) return null;
        var n = Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SoloSenzaNome(frase)), @"[^a-z0-9: ]+", " "), @"\s+", " ").Trim();
        var detta = DavantiAllaRipetizione.Replace(n, "");
        bool conAvvio = detta.Length < n.Length;
        if (detta.Length == 0 || Ripetizioni.Trova(detta) is not { Regola: not null, Chiesta: true } rip) return null;
        // oltre alla ripetizione puo' esserci solo il quando, o di nuovo il nome della cosa
        var t = DataOra.Trova(rip.Resto, ora);
        bool quando = t != null && (t.HaData || t.HaOra);
        var cosa = Interprete.Pulisci(Regex.Replace(Testo.Normalizza(quando ? t!.Resto : rip.Resto), @"\b(e|era|invece|non|ma|lo|la|metti|mettilo|mettila|segna|segnalo|segnala|il|alle|a|ho|devo|c e|ci vado|vado)\b", " "));
        if (cosa.Length > 0 && Memoria.Cerca(cosa, new[] { new Ricordo(u.Titolo, u.Inizio, "app", 0, u) }, 0.34).Count == 0) return null;
        if (!conAvvio && (quando || cosa.Length > 0)) return null;
        // il promemoria chiesto per quell'appuntamento ("avvisami un'ora prima") resta, per tutte le volte
        TimeSpan? preavviso = u.PreavvisoMin > 0 && u.PreavvisoMin != imp.PreavvisoMin ? TimeSpan.FromMinutes(u.PreavvisoMin) : null;
        var d = new DataTrovata(u.Inizio, true, true, u.Titolo, preavviso) { Fine = u.Fine is DateTime f && f.Date == u.Inizio.Date && f > u.Inizio ? f.TimeOfDay : null };
        return RispostaCheRipete(new Comando(Tipo.NuovoAppuntamento, frase, d, Argomento: u.Titolo), d, u.Titolo, detta, alPostoDi: u.Id);
    }

    /// <summary>Un impegno nuovo che si ripete. Come per ogni altro appuntamento: quello che manca si chiede (la cosa, l'ora, il
    /// giorno se la regola non lo dice: "A cominciare da che giorno?"), poi "Di mattina o di sera?" per le ore tra l'una e le sette,
    /// poi si ripete tutto, ripetizione compresa, con "...: giusto?" e si segna solo dopo il si'.
    /// In c.Data ci sono l'ora e, se detto, il giorno da cui comincia; in c.Ripete la regola e la fine.</summary>
    Risposta NuovaSerie(Comando c, DateTime ora)
    {
        var rip = c.Ripete!; var d = c.Data ?? new DataTrovata(ora, false, false, "", null); var titolo = c.Argomento ?? "";
        fraseRipete = null;
        // "dal 30 febbraio": quel giorno non c'e'
        if (d.Inesistente is string nonCe) return ChiediGiornoVero(c, d, nonCe);
        if (titolo.Trim().Length == 0) return ChiediCosa(c, ora);
        // scritto con un errore nel nome della cosa ("ginastica"): "Intendevi forse ...?", come per ogni altro appuntamento
        if (Scritto && titolo != titoloGiaChiesto && Parole.SuggerisciInFrase(titolo) is var (sbagliata, giusta))
        {
            var corretto = Regex.Replace(titolo, $@"\b{Regex.Escape(sbagliata)}\b", giusta);
            inAttesa = si =>
            {
                titoloGiaChiesto = si ? corretto : titolo;
                return NuovaSerie(c with { Argomento = titoloGiaChiesto }, adesso());
            };
            attesaIntendevi = inAttesa; intendeviGiusta = new[] { giusta, corretto }; intendeviSbagliata = new[] { sbagliata, titolo };
            return new($"Intendevi forse \"{giusta}\"?", Scena.Ascolta);
        }
        var regola = rip.Regola!;
        // "ogni settimana", "ogni mese", "ogni anno" senza dire il giorno: e' quello del giorno da cui comincia, se e' stato detto
        if (!regola.Completa && d.HaData) regola = regola.Su(DateOnly.FromDateTime(d.Quando));
        // manca l'ora: si chiede (le scadenze e i compleanni no: la mattina alle 9, come sempre)
        if (!d.HaOra)
        {
            if (!SenzaOra.IsMatch(Testo.Normalizza(titolo))) return ChiediOraSerie(c, d, titolo);
            d = d with { Quando = d.Quando.Date.AddHours(9), HaOra = true, OraIncerta = false };
        }
        // manca il giorno ("ogni settimana ho la ginnastica", "ogni mese pago l'affitto")
        if (!regola.Completa) return ChiediDaCheGiorno(c with { Data = d }, d, regola);
        // "da lunedì 22" e il 22 e' martedi': "Lunedì 21 o martedì 22?"
        if (d.HaData && ChiediQualeGiorno(d, ora, scelta => NuovaSerie(c with { Data = scelta }, adesso())) is Risposta qualeGiorno) return qualeGiorno;
        // "alle 5": di mattina o di sera? Si ripete: tutte e due le ore devono ancora venire, anche se oggi la mattina e' passata
        if (d.OraIncerta)
        {
            var poi = d with { Quando = ora.Date.AddDays(2) + d.Quando.TimeOfDay };
            if (ChiediMattinaSera(poi, ora, scelta => NuovaSerie(c with { Data = d with { Quando = d.Quando.Date + scelta.Quando.TimeOfDay, OraIncerta = false, Fine = scelta.Fine } }, adesso())) is Risposta mattinaSera)
                return mattinaSera;
            d = d with { OraIncerta = false };
        }
        // la prima volta: dal giorno detto ("da domani", "dal 12 gennaio", "da gennaio") o da oggi, se l'ora deve ancora venire
        var orario = d.Quando.TimeOfDay;
        DateOnly? dal = d.HaData ? DateOnly.FromDateTime(d.Quando) : rip.Dal(ora);
        if (Ripetizioni.PrimaVolta(regola, dal, orario, ora) is not DateTime prima) return NonCapito();
        var primoGiorno = DateOnly.FromDateTime(prima);
        var fino = rip.Fine(primoGiorno, ora);
        if (rip.HaFine && fino == null) return new("Non ho capito fino a quando. Me lo ripeti?", Scena.Confuso);
        if (fino is DateOnly ultimo)
        {
            if (ultimo < DateOnly.FromDateTime(ora)) return new("Mi sembra una data già passata. Me la ripeti?", Scena.Confuso);
            if (ultimo < primoGiorno) return new("Così finirebbe prima di cominciare. Me lo ripeti?", Scena.Confuso);
            // una volta sola ("ogni lunedì fino a lunedì"): e' un appuntamento come gli altri
            if (rip.Sostituisce == null && regola.Volte(primoGiorno, primoGiorno, ultimo).Take(2).Count() == 1)
                return Proponi(c with { Ripete = null }, d with { Quando = prima, HaData = true, HaOra = true, NomeENumero = null, GiornoPassato = null }, titolo, ora);
        }
        // la correzione di quello appena segnato ("no, alle 10"): quello diventa cosi', senza un altro "giusto?"
        if (rip.Sostituisce is long daCorreggere && arch.SeriePerId(daCorreggere) is { Cancellata: false } vecchia)
            return SostituisciSerie(vecchia, titolo, regola, prima, fino, d.Fine, d.Preavviso);
        // lo stesso impegno gia' segnato cosi' (detto o scritto due volte): lo dice subito, senza chiedere conferma di una cosa che non segnerebbe
        if (arch.SerieVive().Any(x => x.Attiva(primoGiorno) && Testo.Normalizza(x.Titolo) == Testo.Normalizza(titolo) && x.Regola.Scritta() == regola.Scritta() && x.Inizio.TimeOfDay == orario))
            return ConAltro(new($"Questo l'avevo già segnato: {DettaSerie(regola, orario, titolo)}."));

        var conTutto = c with { Data = d with { GiornoPassato = null, NomeENumero = null }, Argomento = titolo, Ripete = rip with { Regola = regola } };
        Risposta Segna(TimeSpan? preavviso) => RegistraSerie(titolo, regola, prima, fino, d.Fine, preavviso ?? d.Preavviso, rip.AlPostoDi);
        inAttesa = si => si ? Segna(null) : ChiediCosa(conTutto, adesso(), ripeti: true);
        attesaTesto = null;
        attesaProposta = inAttesa; attesaNuovo = inAttesa; propostaData = new DataTrovata(prima, true, true, titolo, d.Preavviso); propostaCosa = titolo;
        propostaRipete = true;
        // "giusto?" -> "sì, avvisami un'ora prima": il promemoria chiesto e' di tutte le volte
        propostaConPreavviso = (quantoPrima, si) => si ? Segna(quantoPrima) : NuovaSerie(conTutto with { Data = conTutto.Data! with { Preavviso = quantoPrima } }, adesso());
        correggiAttesa = resto => CorreggiSerie(conTutto, resto);
        var quando = fino is DateOnly f
            ? $"da {Frasi.Giorno(primoGiorno, ora)} fino a {Frasi.Giorno(f, ora)}"
            : $"a cominciare da {Frasi.Giorno(primoGiorno, ora)}";
        return new($"{Frasi.Maiuscola(DettaSerie(regola, orario, titolo))}, {quando}: giusto?", Scena.Ascolta);
    }

    // ================================================================ due (o tre) nella stessa frase
    /// <summary>Dove la frase si puo' dividere in piu' impegni: una virgola, "e", "poi", "e poi".</summary>
    static readonly Regex TraUnoELAltro = new(@"\s*,\s*(?:(?:e poi|e dopo|e|poi|dopo)\s+)?|\s+(?:e poi|e dopo|e|poi|dopo)\s+", RegexOptions.IgnoreCase);
    /// <summary>...e davanti a un'altra ora detta di fila, senza niente in mezzo ("alle 8 alle 14 e alle 20": a voce le virgole non ci sono).</summary>
    static readonly Regex DavantiAUnOra = new(@"\s+(?=(?:alle|all')\s*\w)", RegexOptions.IgnoreCase);
    /// <summary>"... alle 8 di mattina" in fondo: l'ora, per chi dice subito dopo solo l'altra parte del giorno ("e di sera").</summary>
    static readonly Regex OraConLaParte = new(@"\b((?:alle|all'|verso le|per le)\s*\w+(?:\s+e\s+(?:mezz[ao]|un quarto|tre quarti|\d{1,2}))?)\s+(?:di|del|della|la|alla|al)\s+(?:mattina|mattino|sera|pomeriggio|notte)\s*$", RegexOptions.IgnoreCase);
    static readonly Regex SoloLaParte = new(@"^(?:di|del|della|la|alla|al)\s+(?:mattina|mattino|sera|pomeriggio|notte)\b", RegexOptions.IgnoreCase);
    /// <summary>Il giorno della settimana detto da solo in testa ("giovedì alle 15", "il giovedì alle 15"; non "giovedì 17",
    /// "giovedì prossimo"): dopo "ogni lunedì alle 9 e ..." e' un altro giorno della stessa ripetizione.</summary>
    static readonly Regex GiornoDaSoloInTesta = new(@"^(?:il |di |al |la )?(?:lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica)(?! (?:\d|prossim|scors|che viene))\b");

    /// <summary>Piu' impegni nella stessa frase, e almeno uno si ripete: "ogni giorno alle 8 e alle 20 devo prendere la pastiglia"
    /// (due ore per la stessa cosa), "ogni giorno alle 8 prendo la pastiglia e alle 20 le gocce" (due cose), "ogni lunedì alle 9
    /// e ogni giovedì alle 15 ho la fisioterapia" (ognuno la sua regola), "... alle 8, alle 14 e alle 20" (tre). Ogni impegno ha
    /// la sua ora: il pezzo senza un'ora sua resta attaccato a quello prima ("alle 8 e mezza", "la pastiglia e le gocce", "ogni
    /// lunedì e giovedì", "dalle 9 alle 11"). Quello che un impegno non dice (la cosa, come si ripete, da quando, fino a quando,
    /// quanto prima avvisare) e' quello detto per gli altri; uno col suo giorno e senza ripetizione ("... e domani alle 10 vado
    /// dal dentista") e' un appuntamento da solo.
    /// Null se nella frase c'e' un'ora sola (e' un impegno solo, come sempre); vuoto se le ore sono piu' d'una ma gli impegni non
    /// si capiscono tutti: allora non se ne segna uno col nome storpiato e un'ora persa, si fa ridire.</summary>
    static List<Comando>? PiuCheSiRipetono(Comando c, DateTime ora)
    {
        if (c.Ripete is not { Regola: not null, Frase: string frase }) return null;
        DataTrovata? Letta(string testo) => DataOra.Trova(Ripetizioni.Trova(testo)?.Resto ?? testo, ora);
        bool HaLOra(string testo) => Letta(testo) is { HaOra: true };
        // i pezzi tra un taglio e l'altro, rimessi insieme finche' non ci sono due ore: ogni impegno ha la sua
        List<string> Dividi(string testo, Regex tagli, bool diFila)
        {
            var fatti = new List<string>();
            int da = 0; string corrente = "", taglio = "";
            void Aggiungi(string pezzo)
            {
                // "alle 8 di mattina e di sera": la stessa ora nell'altra parte del giorno
                if (!diFila && SoloLaParte.IsMatch(pezzo) && OraConLaParte.Match(corrente) is { Success: true } stessaOra) pezzo = $"{stessaOra.Groups[1].Value} {pezzo}";
                // (due ore di fila senza niente in mezzo sono due impegni, ma "dalle 9 alle 11" e' uno solo, con la sua fine)
                if (corrente.Length > 0 && HaLOra(corrente) && HaLOra(pezzo) && !(diFila && Letta(corrente + taglio + pezzo) is { Fine: not null })) { fatti.Add(corrente); corrente = pezzo; }
                else corrente = corrente.Length == 0 ? pezzo : corrente + taglio + pezzo;
            }
            foreach (Match m in tagli.Matches(testo))
            {
                if (m.Index > da) { Aggiungi(testo[da..m.Index]); taglio = m.Value; }
                else taglio += m.Value;
                da = m.Index + m.Length;
            }
            if (da < testo.Length) Aggiungi(testo[da..]);
            if (corrente.Length > 0) fatti.Add(corrente);
            return fatti;
        }
        // prima dove c'e' una virgola o una "e"; poi, dentro ogni pezzo, dove due ore sono dette di fila
        var pezzi = Dividi(frase, TraUnoELAltro, diFila: false).SelectMany(x => Dividi(x, DavantiAUnOra, diFila: true)).ToList();
        if (pezzi.Count < 2) return null;
        return VociDi(pezzi, ora) ?? new List<Comando>();
    }

    /// <summary>Gli impegni detti nei pezzi della frase (ognuno con la sua ora), completati l'uno con l'altro. Null se non si
    /// capiscono tutti.</summary>
    static List<Comando>? VociDi(List<string> pezzi, DateTime ora)
    {
        if (pezzi.Count >= QuantiSegno.Length) return null;
        var voci = new List<(Ripetizione? Rip, DataTrovata D, string Cosa)>();
        foreach (var pezzo in pezzi) { if (UnoDeiPiu(pezzo, ora) is not { } v) return null; voci.Add(v); }
        int n = voci.Count;
        var regole = voci.Select(v => v.Rip?.Regola).ToArray();
        if (regole.All(r => r == null)) return null;
        var date = voci.Select(v => v.D).ToArray();
        var cose = voci.Select(v => v.Cosa).ToArray();
        // "ogni lunedì alle 9 e giovedì alle 15 ho la fisioterapia": il giorno detto da solo, senza una cosa sua, dopo un
        // impegno di ogni settimana, e' un altro giorno della stessa ripetizione (non un appuntamento di questo giovedi')
        for (int i = 1; i < n; i++)
            if (regole[i] == null && date[i].HaData && date[i].NomeENumero == null && voci[i].Rip?.DaGiorno != true && GiornoDaSoloInTesta.IsMatch(Testo.Normalizza(pezzi[i]))
                && (cose[i].Length == 0 || i == n - 1 && cose.Take(i).All(x => x.Length == 0))
                && regole.Take(i).LastOrDefault(r => r != null) is { Ogni: Frequenza.Settimana, Completa: true } diPrima)
            {
                regole[i] = diPrima with { GiorniSettimana = Regola.Maschera(date[i].Quando.DayOfWeek) };
                date[i] = date[i] with { HaData = false };
            }
        // la cosa detta una volta sola vale per le altre ore: quella detta dopo ("alle 8 e alle 20 devo prendere..."), o prima
        for (int i = 0; i < n; i++)
            if (cose[i].Length == 0)
                cose[i] = voci.Skip(i + 1).Select(v => v.Cosa).FirstOrDefault(x => x.Length > 0) ?? voci.Take(i).Select(v => v.Cosa).LastOrDefault(x => x.Length > 0) ?? "";
        // (un'ora rimasta nel nome della cosa: c'erano piu' ore di quelle capite)
        if (cose.Any(x => x.Length == 0 || DataOra.Trova(x, ora) is { HaOra: true })) return null;
        // come si ripete, detto una volta sola, vale per tutti; ma chi ha un giorno suo e' un appuntamento di quel giorno
        var dette = regole.ToArray();
        for (int i = 0; i < n; i++)
            if (regole[i] == null && !(date[i].HaData && voci[i].Rip?.DaGiorno != true))
                regole[i] = dette.Take(i).LastOrDefault(r => r != null) ?? dette.Skip(i + 1).First(r => r != null);
        for (int i = 0; i < n; i++)
        {   // "ogni settimana da lunedì alle 9": il giorno detto e' quello della regola
            if (regole[i] is { Completa: false } r && date[i].HaData) regole[i] = r.Su(DateOnly.FromDateTime(date[i].Quando));
            if (regole[i] is { Completa: false }) return null;
        }
        // da quando, fino a quando e quanto prima avvisare, detti una volta sola, valgono per tutti
        var dal = voci.Select(v => v.Rip?.Da).ToArray();
        var fino = voci.Select(v => v.Rip?.Fino).ToArray();
        var per = voci.Select(v => v.Rip?.Per).ToArray();
        bool HaInizio(int i) => date[i].HaData || dal[i] != null;
        int conInizio = Enumerable.Range(0, n).Where(i => regole[i] != null && HaInizio(i)).DefaultIfEmpty(-1).First();
        int conFine = Enumerable.Range(0, n).Where(i => regole[i] != null && voci[i].Rip is { HaFine: true }).DefaultIfEmpty(-1).First();
        var preavviso = date.Select(d => d.Preavviso).FirstOrDefault(x => x != null);
        for (int i = 0; i < n; i++)
        {
            if (date[i].Preavviso == null && preavviso != null) date[i] = date[i] with { Preavviso = preavviso };
            if (regole[i] == null) continue;
            if (conInizio >= 0 && !HaInizio(i))
            {
                date[i] = date[i] with { Quando = date[conInizio].Quando.Date + date[i].Quando.TimeOfDay, HaData = date[conInizio].HaData, NomeENumero = date[conInizio].NomeENumero };
                dal[i] = dal[conInizio];
            }
            if (conFine >= 0 && voci[i].Rip is not { HaFine: true }) (fino[i], per[i]) = (fino[conFine], per[conFine]);
        }
        return Enumerable.Range(0, n).Select(i => new Comando(Tipo.NuovoAppuntamento, pezzi[i], date[i] with { Resto = cose[i] }, Argomento: cose[i])
                                                  { Ripete = regole[i] == null ? null : new Ripetizione(regole[i], "") { Da = dal[i], Fino = fino[i], Per = per[i] } }).ToList();
    }

    /// <summary>Uno degli impegni della frase: come si ripete (se lo dice), il giorno e l'ora, la cosa (vuota se non la dice:
    /// "ogni giorno alle 8", "alle 20"). Null se non ha un'ora, o se si ripete in un modo che non si sa segnare.</summary>
    static (Ripetizione? Rip, DataTrovata D, string Cosa)? UnoDeiPiu(string testo, DateTime ora)
    {
        var rip = Ripetizioni.Trova(testo) ?? Ripetizioni.Trova(testo, ancheSenzaRegola: true);
        if (rip is { Chiesta: false }) return null;
        var resto = rip?.Resto ?? testo;
        if (DataOra.Trova(resto, ora) is not { HaOra: true, Inesistente: null } d) return null;
        if (rip?.Parte != null && d.Parte == null) d = d with { Parte = rip.Parte };
        var cosa = Interprete.Pulisci(d.Resto ?? "");
        // (la cosa come la capisce una frase intera: "devo prendere la pastiglia" e' "la pastiglia" che si prende)
        if (cosa.Length > 0 && Interprete.Capisci(resto, ora) is { Tipo: Tipo.NuovoAppuntamento, Argomento: { Length: > 0 } capita }) cosa = capita;
        return (rip, d, cosa);
    }

    static readonly string[] QuantiSegno = { "", "uno", "due", "tre", "quattro", "cinque", "sei" };

    /// <summary>Piu' impegni detti insieme di cui almeno uno si ripete. Come per due appuntamenti da soli: UNA conferma per tutti
    /// ("Ogni giorno alle 8 devi prendere la pastiglia, e alle 20 devi prendere le gocce, a cominciare da domani: giusto?"), col
    /// si' si segnano tutti ("Ok, ne segno due: ..."), col no (o con una correzione, che non dice di quale) si fa ridire.
    /// Prima, come sempre, il giorno e l'ora devono essere sicuri: "Lunedì 21 o martedì 22?", e "Di mattina o di sera?" per le
    /// ore dall'una alle sette (detta una volta vale per tutte le ore incerte).</summary>
    Risposta ProponiPiuConRipetizione(List<Comando> voci, DateTime ora)
    {
        // "da lunedì 22" e il 22 e' martedi': il giorno scelto vale per tutti quelli che cominciano li'
        if (voci.FindIndex(v => v.Data!.HaData && DataOra.DueGiorni(v.Data, ora) != null) is int dubbio and >= 0)
        {
            var detto = voci[dubbio].Data!.NomeENumero;
            if (ChiediQualeGiorno(voci[dubbio].Data!, ora, scelta => ProponiPiuConRipetizione(voci.Select(v => v.Data!.HaData && v.Data.NomeENumero == detto
                    ? v with { Data = v.Data with { Quando = scelta.Quando.Date + v.Data.Quando.TimeOfDay, NomeENumero = null } } : v).ToList(), adesso())) is Risposta qualeGiorno)
                return qualeGiorno;
        }
        // "alle 5": di mattina o di sera? Di un impegno che si ripete tutte e due le ore devono ancora venire, anche se oggi la mattina e' passata
        if (voci.FindIndex(v => v.Data!.OraIncerta) is int incerta and >= 0)
        {
            var v0 = voci[incerta]; var d0 = v0.Data!;
            var perChiedere = v0.Ripete != null ? d0 with { Quando = ora.Date.AddDays(2) + d0.Quando.TimeOfDay } : d0;
            List<Comando> Chiarite(DataTrovata? scelta) => voci.Select((v, i) =>
                i == incerta ? v with { Data = scelta == null ? d0 with { OraIncerta = false }
                                               : v.Ripete != null ? d0 with { Quando = d0.Quando.Date + scelta.Quando.TimeOfDay, OraIncerta = false, Fine = scelta.Fine }
                                               : scelta with { OraIncerta = false } }
                : scelta != null && v.Data!.OraIncerta
                    ? v with { Data = v.Data with { Quando = scelta.Quando.Hour < 12 && (v.Ripete != null || v.Data.Quando.AddHours(-12) > adesso()) ? v.Data.Quando.AddHours(-12) : v.Data.Quando, OraIncerta = false } }
                : v).ToList();
            return ChiediMattinaSera(perChiedere, ora, scelta => ProponiPiuConRipetizione(Chiarite(scelta), adesso())) ?? ProponiPiuConRipetizione(Chiarite(null), ora);
        }
        // ognuno com'e': la regola (null = un appuntamento da solo), la prima volta, fino a quando
        var pronti = new List<(Regola? Regola, DateTime Prima, DateOnly? Fino, string Titolo, DataTrovata D)>();
        var daSegnare = new List<Comando>();
        foreach (var x in voci)
        {
            var d = x.Data!; var titolo = x.Argomento!;
            (Regola? Regola, DateTime Prima, DateOnly? Fino, string Titolo, DataTrovata D) pronto;
            if (x.Ripete is not { Regola: { } regola } rip)
            {
                if (d.Quando < ora.AddMinutes(-1)) return new("Mi sembra una data già passata. Me la ripeti?", Scena.Confuso);
                pronto = (null, d.Quando, null, titolo, d);
            }
            else
            {
                DateOnly? dal = d.HaData ? DateOnly.FromDateTime(d.Quando) : rip.Dal(ora);
                if (Ripetizioni.PrimaVolta(regola, dal, d.Quando.TimeOfDay, ora) is not DateTime prima) return NonCapito();
                var primoGiorno = DateOnly.FromDateTime(prima);
                var fino = rip.Fine(primoGiorno, ora);
                if (rip.HaFine && fino == null) return new("Non ho capito fino a quando. Me lo ripeti?", Scena.Confuso);
                if (fino is DateOnly ultimo && ultimo < DateOnly.FromDateTime(ora)) return new("Mi sembra una data già passata. Me la ripeti?", Scena.Confuso);
                if (fino is DateOnly fine && fine < primoGiorno) return new("Così finirebbe prima di cominciare. Me lo ripeti?", Scena.Confuso);
                pronto = (regola, prima, fino, titolo, d);
            }
            // la stessa cosa alla stessa ora nello stesso modo, detta due volte, e' una sola
            if (pronti.Any(y => Testo.Normalizza(y.Titolo) == Testo.Normalizza(pronto.Titolo) && y.Regola?.Scritta() == pronto.Regola?.Scritta()
                                && (pronto.Regola == null ? y.Prima == pronto.Prima : y.Prima.TimeOfDay == pronto.Prima.TimeOfDay))) continue;
            pronti.Add(pronto); daSegnare.Add(x);
        }
        // quelli che ci sono gia' cosi' non si segnano un'altra volta: restano da segnare gli altri
        bool Gia((Regola? Regola, DateTime Prima, DateOnly? Fino, string Titolo, DataTrovata D) x) => x.Regola is Regola r
            ? arch.SerieVive().Any(s => s.Attiva(DateOnly.FromDateTime(x.Prima)) && Testo.Normalizza(s.Titolo) == Testo.Normalizza(x.Titolo) && s.Regola.Scritta() == r.Scritta() && s.Inizio.TimeOfDay == x.Prima.TimeOfDay)
            : arch.Tra(x.Prima, x.Prima.AddMinutes(1)).Any(y => !y.Cancellato && y.Inizio == x.Prima && Testo.Normalizza(y.Titolo) == Testo.Normalizza(x.Titolo));
        // "ogni giorno alle 8 devi prendere la pastiglia, e alle 20 devi prendere le gocce": la regola uguale a quella di prima non si ridice
        string Detto(int i) => pronti[i].Regola is not Regola r ? $"{Frasi.Quando(pronti[i].Prima, ora)} {Frasi.Hai(pronti[i].Titolo)}"
            : i > 0 && pronti[i - 1].Regola?.Scritta() == r.Scritta() ? $"{Frasi.Ora(pronti[i].Prima)} {Frasi.Hai(pronti[i].Titolo)}"
            : DettaSerie(r, pronti[i].Prima.TimeOfDay, pronti[i].Titolo);
        string Elenco(Func<int, string> voce) => string.Join(", ", Enumerable.Range(0, pronti.Count).Select(i => (i > 0 && i == pronti.Count - 1 ? "e " : "") + voce(i)));
        var gia = pronti.Select(Gia).ToList();
        if (pronti.Count > 1 && gia.All(x => x)) return ConAltro(new($"Questi li avevo già segnati: {Elenco(Detto)}."));
        if (gia.Any(x => x) && !gia.All(x => x))
        {
            daSegnare = daSegnare.Where((_, i) => !gia[i]).ToList();
            if (daSegnare.Count > 1) return ProponiPiuConRipetizione(daSegnare, ora);
        }
        // ne e' rimasto uno solo (gli altri c'erano gia', o era lo stesso detto due volte): il suo giro di sempre
        if (daSegnare.Count == 1) return daSegnare[0].Ripete != null ? NuovaSerie(daSegnare[0], ora) : Proponi(daSegnare[0], daSegnare[0].Data!, daSegnare[0].Argomento!, ora);
        var tutti = Elenco(Detto);
        // da quando (e fino a quando): detto una volta in fondo se e' lo stesso per tutti, senno' ognuno il suo
        string DaQuando(int i) => pronti[i].Regola == null ? ""
            : pronti[i].Fino is DateOnly f ? $", da {Frasi.Giorno(DateOnly.FromDateTime(pronti[i].Prima), ora)} fino a {Frasi.Giorno(f, ora)}"
            : $", a cominciare da {Frasi.Giorno(DateOnly.FromDateTime(pronti[i].Prima), ora)}";
        var proposta = pronti.All(x => x.Regola != null) && Enumerable.Range(0, pronti.Count).Select(DaQuando).Distinct().Count() == 1
            ? tutti + DaQuando(0) : Elenco(i => Detto(i) + DaQuando(i));

        inAttesa = si =>
        {
            if (!si) return Ridimmelo();
            var segnati = new List<Appuntamento>();
            foreach (var x in pronti)
            {
                int min = (int)(x.D.Preavviso?.TotalMinutes ?? imp.PreavvisoMin);
                if (x.Regola is not Regola r) { segnati.Add(arch.Salva(new Appuntamento { Titolo = x.Titolo, Inizio = x.Prima, PreavvisoMin = min })); continue; }
                int? durata = x.D.Fine is TimeSpan f && f > x.Prima.TimeOfDay ? (int)(f - x.Prima.TimeOfDay).TotalMinutes : null;
                if (arch.CreaSerie(new Serie { Titolo = x.Titolo, Regola = r, Inizio = x.Prima, Fino = x.Fino, DurataMin = durata, PreavvisoMin = min }) is not { } primo) continue;
                // la prima volta e' cosi' vicina che l'ora del promemoria e' gia' passata: per quella si avvisa all'ora giusta
                if (primo.OraPromemoria < adesso().AddMinutes(2) && primo.PreavvisoMin > 0) { primo.PreavvisoMin = 0; arch.Salva(primo); }
                segnati.Add(primo);
            }
            if (segnati.Count == 0) return new("Mi sembra una data già passata. Me la ripeti?", Scena.Confuso);
            ultimoCreato = segnati[^1]; ultimoCreatoAlle = adesso(); serieAppenaSegnata = null;
            CalendarioCambiato?.Invoke();
            var ogniVolta = pronti.All(x => x.Regola != null) ? " ogni volta" : "";
            var quantoPrima = pronti.Select(x => (int)(x.D.Preavviso?.TotalMinutes ?? imp.PreavvisoMin)).Distinct().ToList();
            var ricordo = quantoPrima.Count > 1 ? "Te li ricordo!" : quantoPrima[0] > 0 ? $"Te li ricordo{ogniVolta} {Testo.DurataParlata(TimeSpan.FromMinutes(quantoPrima[0]))} prima!" : $"Te li ricordo{ogniVolta} a quell'ora!";
            return ConAltro(new($"Ok, ne segno {QuantiSegno[pronti.Count]}: {tutti}. {ricordo}",
                                Calendario: DateOnly.FromDateTime(segnati[0].Inizio), Evidenzia: segnati[0].Id, CalendarioModificato: true));
        };
        attesaTesto = null;
        attesaProposta = inAttesa; attesaNuovo = inAttesa; propostaData = null; propostaCosa = null; propostaConPreavviso = null; propostaRipete = false;
        correggiAttesa = _ => { inAttesa = null; correggiAttesa = null; return Ridimmelo(); };
        return new($"{Frasi.Maiuscola(proposta)}: giusto?", Scena.Ascolta, Calendario: DateOnly.FromDateTime(pronti[0].Prima));
    }

    /// <summary>"...: giusto?" -> "no, alle 10", "no, ogni martedì", "il martedì", "no, la piscina", "fino a marzo", "da gennaio",
    /// "di sera": si corregge quel pezzo e si richiede conferma. Null = la risposta non corregge niente.</summary>
    Risposta? CorreggiSerie(Comando c, string resto, bool tieniCosa = false)
    {
        var d = c.Data!; var cosa = c.Argomento!;
        // "no, di mattina", "di sera": la stessa ora nell'altra meta' della giornata
        if (DataOra.SoloParte(resto) is string parte)
        {
            var altra = DataOra.ConParte(d.Quando, parte);
            return altra == d.Quando ? null : NuovaSerie(c with { Data = d with { Quando = altra, Parte = parte, Fine = d.Fine + (altra - d.Quando) } }, adesso());
        }
        var (c2, senza, detta) = ConRipetizioneDetta(c, resto);
        var rip = c2.Ripete!;
        var t = DataOra.Trova(senza, adesso());
        var nuovo = Interprete.Pulisci(t?.Resto ?? senza);
        if (tieniCosa || Regex.IsMatch(nuovo, @"^(si|sì|no|ok|okay|aspetta|scusa|anzi|e|ma|pero|solo)?$")) nuovo = cosa;
        var dd = d;
        if (t != null && (t.HaData || t.HaOra))
        {
            var quando = (t.HaData ? t.Quando.Date : d.Quando.Date) + (t.HaOra ? OraChiarita(t, d) : d.Quando.TimeOfDay);
            dd = new DataTrovata(quando, true, t.HaData || d.HaData, nuovo, t.Preavviso ?? d.Preavviso)
                 { OraIncerta = t.HaOra && t.OraIncerta && !StessaOra(t, d), NomeENumero = t.HaData ? t.NomeENumero : null, Parte = t.Parte ?? d.Parte,
                   Fine = t.Fine ?? d.Fine + (quando.TimeOfDay - d.Quando.TimeOfDay) };
            if (t.HaData)
            {
                // un altro giorno detto da solo ("no, il martedì", "martedì") cambia la regola che ha un giorno solo; detto come
                // inizio ("da martedì", "dal 12 gennaio"), o per le altre regole, e' il giorno da cui comincia
                if (detta?.Regola == null && detta?.DaGiorno != true && rip.Regola!.UnGiornoSolo) rip = rip with { Regola = rip.Regola.Su(DateOnly.FromDateTime(t.Quando)) };
                rip = rip with { Da = null };
            }
        }
        else if (nuovo == cosa && detta == null) return null;
        // ("da gennaio" detto adesso: il giorno preciso detto prima non vale piu')
        if (detta?.Da != null) dd = dd with { HaData = false, NomeENumero = null };
        return NuovaSerie(c2 with { Data = dd, Argomento = nuovo, Ripete = rip }, adesso());
    }

    /// <summary>"A che ora ...?" per un impegno che si ripete. La risposta puo' dire anche il giorno ("il lunedì alle 9") o
    /// correggere la ripetizione; il resto come per ogni altro appuntamento.</summary>
    Risposta ChiediOraSerie(Comando c, DataTrovata d, string titolo)
    {
        int tentativi = 0;
        Func<string, Risposta?>? chiedi = null;
        chiedi = risposta =>
        {
            var ora = adesso();
            var n = Testo.Normalizza(Interprete.SenzaAttivazione(risposta));
            if (NonLoSo.IsMatch(n)) return ConAltro(new("Va bene: quando lo sai, dimmelo e lo segno."));
            // "un momento", "aspetta un attimo" (va a guardare sul foglio): la domanda resta aperta
            if (Aspetta.IsMatch(Regex.Replace(Testo.Normalizza(Interprete.SoloSenzaNome(risposta)), @"[^a-z0-9 ]+", " ").Trim()))
            {
                attesaTesto = chiedi;
                return new("Va bene, ti aspetto.", Scena.Ascolta);
            }
            // un saluto ("ci vediamo domani", "no, arrivederci") non dice ne' l'ora ne' il giorno
            if (SoloUnSaluto(risposta, ora))
            {
                if (NoEUnSaluto(risposta, ora)) return new("Va bene, lascio stare.");
                if (SuaVoce(risposta)) { attesaTesto = chiedi; vocePropria = true; return NonCapito(); }
                if (++tentativi > 2) return null;
                attesaTesto = chiedi;
                return new($"Non ho capito l'ora. {Frasi.DomandaOra(titolo)} Per esempio: alle dieci.", Scena.Confuso);
            }
            var (c2, senza, detta) = ConRipetizioneDetta(c, Interprete.SenzaCorrezione(Interprete.SenzaAttivazione(risposta)));
            var conParte = ConParte(senza, d.Parte, ora);
            var t = DataOra.Trova(conParte, ora);
            var giorno = t is { HaData: true } ? t.Quando.Date : d.Quando.Date;
            var dd = t is { HaData: true } ? d with { Quando = giorno + d.Quando.TimeOfDay, HaData = true, NomeENumero = t.NomeENumero, Inesistente = t.Inesistente } : d;
            if (detta?.Parte != null) dd = dd with { Parte = detta.Parte };
            if (OraDaRisposta(conParte, ora) is var (oraDetta, preavviso, incerta))
                return NuovaSerie(c2 with { Data = dd with { Quando = giorno + oraDetta, HaOra = true, Preavviso = preavviso ?? d.Preavviso, OraIncerta = incerta, Fine = t?.Fine } }, ora);
            // ha detto il giorno, o ha corretto la ripetizione, ma non l'ora: si tiene e l'ora si richiede
            if (detta != null || t is { HaData: true } && Interprete.Pulisci(t.Resto ?? "").Length == 0) return NuovaSerie(c2 with { Data = dd }, ora);
            var c3 = Interprete.Capisci(risposta, ora);
            if (c3.Tipo == Tipo.Rifiuto || n.Contains("lascia") || n.Contains("annulla") || n.Contains("niente")) return new("Va bene, lascio stare.");
            // la sua domanda risentita dal microfono non e' un tentativo di risposta
            if (SuaVoce(risposta)) { attesaTesto = chiedi; vocePropria = true; return NonCapito(); }
            if (c3.Tipo != Tipo.NonCapito || ++tentativi > 2) return null;      // ha detto altro: e' una richiesta nuova
            attesaTesto = chiedi;
            return new($"Non ho capito l'ora. {Frasi.DomandaOra(titolo)} Per esempio: alle dieci.", Scena.Confuso);
        };
        inAttesa = null; attesaProposta = null; correggiAttesa = null;
        attesaTesto = chiedi;
        return new(Frasi.DomandaOra(titolo), Scena.Ascolta);
    }

    /// <summary>"A cominciare da che giorno?": la regola non dice il giorno ("ogni settimana ho la ginnastica", "ogni mese pago
    /// l'affitto", "ogni anno il bollo"). La risposta e' un giorno ("lunedì", "da lunedì", "il 5", "il 3 marzo", "domani"): la
    /// regola prende il suo giorno della settimana, il suo numero o il suo giorno dell'anno, e comincia da li'.</summary>
    Risposta ChiediDaCheGiorno(Comando c, DataTrovata d, Regola regola)
    {
        const string domanda = "A cominciare da che giorno?";
        int tentativi = 0;
        Func<string, Risposta?>? giorno = null;
        giorno = risposta =>
        {
            var ora = adesso();
            var n = Regex.Replace(Regex.Replace(Testo.Normalizza(Interprete.SenzaCorrezione(Interprete.SenzaAttivazione(risposta))), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
            if (NonLoSo.IsMatch(n)) return ConAltro(new("Va bene: quando lo sai, dimmelo e lo segno."));
            // un saluto non dice il giorno ("ci vediamo domani" non e' "da domani"): col no davanti resta un no, senno' non
            // lo capisce e la domanda resta
            if (SoloUnSaluto(risposta, ora)) return NoEUnSaluto(risposta, ora) ? new("Va bene, lascio stare.") : null;
            var (c2, senza, detta) = ConRipetizioneDetta(c, Interprete.SenzaCorrezione(Interprete.SenzaAttivazione(risposta)));
            // la regola ridetta per intero ("ogni lunedì", "il 5 di ogni mese"): basta quella
            if (detta?.Regola is { Completa: true }) return NuovaSerie(c2, ora);
            var ns = Regex.Replace(Regex.Replace(Testo.Normalizza(senza), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
            ns = Regex.Replace(ns, @"^(?:(?:si|ok|allora|eh|ah|beh|direi|facciamo|diciamo|comincio|cominciamo|a cominciare|a partire|da|dal|di|il giorno|giorno) )+(?=\w)", "");
            // per "ogni mese" un numero da solo e' il giorno del mese ("il 5", "5", "cinque", "il primo", "l'ultimo")
            if (regola.Ogni == Frequenza.Mese)
            {
                if (Regex.Match(ns, @"^(?:(?:il|lo|la|l|al) )?(\d{1,2}|[a-z]+)(?: (?:di ogni mese|del mese))?$") is { Success: true } num
                    && (num.Groups[1].Value == "primo" ? 1 : num.Groups[1].Value is "un" or "una" or "uno" ? null : Testo.Numero(num.Groups[1].Value)) is int g && g is >= 1 and <= 31)
                    return NuovaSerie(c2 with { Ripete = c2.Ripete! with { Regola = regola with { GiornoMese = g } } }, ora);
                if (Regex.IsMatch(ns, @"^(?:(?:il|lo|la|l|al|alla) )?(?:ultimo(?: giorno)?(?: del mese)?|fine(?: del)? mese|fine)$"))
                    return NuovaSerie(c2 with { Ripete = c2.Ripete! with { Regola = regola with { GiornoMese = 31 } } }, ora);
            }
            // per "ogni settimana" i giorni detti per nome ("il lunedì", "lunedì e giovedì")
            if (regola.Ogni == Frequenza.Settimana && detta?.DaGiorno != true
                && Regex.IsMatch(ns, @"^(?:(?:il|la|di|al|alla|ogni|tutti i|tutte le|e|ed) |(?:lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica|sabati|domeniche)(?: |$))+$")
                && Regex.Matches(ns, @"\b(lunedi|martedi|mercoledi|giovedi|venerdi|sabato|domenica|sabati|domeniche)\b") is { Count: > 0 } nomi)
            {
                int giorni = 0;
                foreach (Match nome in nomi)
                    giorni |= 1 << Array.IndexOf(Testo.Giorni, nome.Value switch { "sabati" => "sabato", "domeniche" => "domenica", var x => x });
                return NuovaSerie(c2 with { Ripete = c2.Ripete! with { Regola = regola with { GiorniSettimana = giorni } } }, ora);
            }
            // un giorno ("domani", "lunedì", "il 12 gennaio", "il 3 marzo"): la regola prende quel giorno, e comincia da li'
            if (DataOra.Trova(Regex.Replace(ns, @"^(\d{1,2})$", "il $1"), ora) is { HaData: true } t && Interprete.Pulisci(t.Resto ?? "").Length == 0)
                return NuovaSerie(c2 with { Data = d with { Quando = t.Quando.Date + (t.HaOra ? t.Quando.TimeOfDay : d.Quando.TimeOfDay), HaData = true, NomeENumero = t.NomeENumero, Inesistente = t.Inesistente,
                                                            OraIncerta = t.HaOra ? t.OraIncerta : d.OraIncerta } }, ora);
            // "da gennaio", "dal mese prossimo" non dicono il giorno; il resto come per le altre domande aperte
            var c3 = Interprete.Capisci(risposta, ora);
            if (c3.Tipo == Tipo.Rifiuto || n.Contains("lascia") || n.Contains("annulla") || n.Contains("niente")) return new("Va bene, lascio stare.");
            if (SuaVoce(risposta)) { attesaTesto = giorno; vocePropria = true; return NonCapito(); }
            if (c3.Tipo is not (Tipo.NonCapito or Tipo.Conferma) && detta == null || ++tentativi > 2) return null;
            attesaTesto = giorno;
            return new($"Non ho capito. {domanda}", Scena.Confuso);
        };
        inAttesa = null; attesaProposta = null; correggiAttesa = null;
        attesaTesto = attesaQuando = giorno;
        return new(domanda, Scena.Ascolta);
    }

    /// <summary>Segna l'impegno che si ripete (dopo il si' a "...: giusto?"): la regola e le prime volte; le altre si preparano
    /// man mano. Ogni volta ha il suo promemoria.</summary>
    Risposta RegistraSerie(string titolo, Regola regola, DateTime prima, DateOnly? fino, TimeSpan? fineOra, TimeSpan? preavviso, long? alPostoDi = null)
    {
        var ora = adesso();
        var min = (int)(preavviso?.TotalMinutes ?? imp.PreavvisoMin);
        int? durata = fineOra is TimeSpan f && f > prima.TimeOfDay ? (int)(f - prima.TimeOfDay).TotalMinutes : null;
        var primo = arch.CreaSerie(new Serie { Titolo = titolo, Regola = regola, Inizio = prima, Fino = fino, DurataMin = durata, PreavvisoMin = min });
        if (primo == null) return new("Mi sembra una data già passata. Me la ripeti?", Scena.Confuso);
        // "no, ogni lunedì" detto appena segnato da solo: quell'appuntamento e' diventato questo impegno. Alla stessa ora e' gia'
        // la sua prima volta; a un'altra ora o in un altro giorno ("no, ogni martedì") si toglie, per non lasciarne due
        if (alPostoDi is long solo && arch.PerId(solo) is { Cancellato: false, Serie: null } daSolo) { daSolo.Cancellato = true; arch.Salva(daSolo); }
        // la prima volta e' cosi' vicina che l'ora del promemoria e' gia' passata: per quella si avvisa all'ora giusta
        if (primo.OraPromemoria < ora.AddMinutes(2) && primo.PreavvisoMin > 0) { primo.PreavvisoMin = 0; arch.Salva(primo); }
        ultimoCreato = primo; ultimoCreatoAlle = ora; serieAppenaSegnata = (primo.Serie!.Value, primo.Id);
        CalendarioCambiato?.Invoke();
        var finoA = fino is DateOnly u ? $", fino a {Frasi.Giorno(u, ora)}" : "";
        var ricordo = min > 0 ? $"Te lo ricordo ogni volta {Testo.DurataParlata(TimeSpan.FromMinutes(min))} prima!" : "Te lo ricordo ogni volta a quell'ora!";
        return ConAltro(new($"Ok! {Frasi.Maiuscola(DettaSerie(regola, prima.TimeOfDay, titolo))}{finoA}. {ricordo}",
                            Calendario: DateOnly.FromDateTime(prima), Evidenzia: primo.Id, CalendarioModificato: true));
    }

    // ================================================================ correggerlo appena segnato
    (long serie, long primo)? serieAppenaSegnata;
    /// <summary>L'appuntamento appena segnato e' la prima volta di un impegno che si ripete, segnato adesso: le correzioni dette
    /// subito dopo ("no, alle 10", "non mi avvisare", "avvisami un'ora prima") valgono per tutte le volte.</summary>
    Serie? SerieAppenaSegnata(Appuntamento u) =>
        serieAppenaSegnata is var (sid, pid) && pid == u.Id && arch.SeriePerId(sid) is { Cancellata: false } s ? s : null;

    /// <summary>L'impegno che si ripete appena segnato, corretto: si segna com'e' adesso e si toglie com'era (tutte le volte: e'
    /// appena stato segnato). Il promemoria resta quello di prima, se non ne dice un altro.</summary>
    Risposta SostituisciSerie(Serie vecchia, string titolo, Regola regola, DateTime prima, DateOnly? fino, TimeSpan? fineOra, TimeSpan? preavviso)
    {
        var ora = adesso();
        if (Testo.Normalizza(vecchia.Titolo) == Testo.Normalizza(titolo) && vecchia.Regola.Scritta() == regola.Scritta() && vecchia.Inizio == prima && vecchia.Fino == fino && preavviso == null)
            return ConAltro(new($"Questo l'avevo già segnato: {DettaSerie(regola, prima.TimeOfDay, titolo)}."));
        int? durata = fineOra is TimeSpan f && f > prima.TimeOfDay ? (int)(f - prima.TimeOfDay).TotalMinutes : vecchia.DurataMin;
        arch.CancellaSerieDa(vecchia.Id, vecchia.Primo);
        var primo = arch.CreaSerie(new Serie { Titolo = titolo, Regola = regola, Inizio = prima, Fino = fino, DurataMin = durata,
                                              PreavvisoMin = preavviso is TimeSpan p ? (int)p.TotalMinutes : vecchia.PreavvisoMin });
        if (primo == null) return new("Mi sembra una data già passata. Me la ripeti?", Scena.Confuso);
        if (primo.OraPromemoria < ora.AddMinutes(2) && primo.PreavvisoMin > 0 && !primo.Avvisato) { primo.PreavvisoMin = 0; arch.Salva(primo); }
        ultimoCreato = primo; ultimoCreatoAlle = ora; serieAppenaSegnata = (primo.Serie!.Value, primo.Id);
        CalendarioCambiato?.Invoke();
        var da = DateOnly.FromDateTime(prima) != vecchia.Primo || fino != null ? $", {(fino != null ? "da" : "a cominciare da")} {Frasi.Giorno(DateOnly.FromDateTime(prima), ora)}" : "";
        var finoA = fino is DateOnly u ? $" fino a {Frasi.Giorno(u, ora)}" : "";
        return ConAltro(new($"Ok, correggo: {DettaSerie(regola, prima.TimeOfDay, titolo)}{da}{finoA}.",
                            Calendario: DateOnly.FromDateTime(prima), Evidenzia: primo.Id, CalendarioModificato: true));
    }

    /// <summary>"no, alle 10", "anzi il martedì", "no, ogni martedì", "no, fino a marzo", "no, di sera", "non è la ginnastica, è
    /// il nuoto" subito dopo aver segnato un impegno che si ripete: si corregge QUELLO, tutte le volte. Le stesse correzioni che
    /// valgono per l'appuntamento da solo appena segnato; null = la frase non corregge niente.</summary>
    Risposta? CorreggiUltimaSerie(Appuntamento u, Serie serie, string frase, DateTime ora)
    {
        var n = Testo.Normalizza(Interprete.SoloSenzaNome(frase));
        var segnato = new Comando(Tipo.NuovoAppuntamento, frase,
                                  new DataTrovata(serie.Inizio, true, true, serie.Titolo, null) { Fine = serie.DurataMin is int dm ? serie.Inizio.TimeOfDay + TimeSpan.FromMinutes(dm) : null },
                                  Argomento: serie.Titolo)
        {
            Ripete = new Ripetizione(serie.Regola, "") { Sostituisce = serie.Id, Fino = serie.Fino is DateOnly f ? $"il {f.Day} {Testo.Mesi[f.Month - 1]} {f.Year}" : null },
        };
        var questa = new[] { new Ricordo(serie.Titolo, serie.Inizio, "app", 0, u) };
        // "non e' la ginnastica, e' il nuoto": la cosa era un'altra (la ripetizione e l'ora restano)
        if (NonEMa.Match(n) is { Success: true } nx && Memoria.Cerca(Interprete.Pulisci(nx.Groups["x"].Value), questa, 0.34).Count > 0
            && DataOra.Trova(nx.Groups["y"].Value, ora) is not { HaData: true } and not { HaOra: true }
            && Interprete.Pulisci(nx.Groups["y"].Value) is { Length: > 2 } altraCosa)
            return NuovaSerie(segnato with { Argomento = altraCosa }, ora);
        var m = Regex.Match(n, @"^(?:(?:no|anzi|scusa|scusami|cioe|aspetta|ah|oh|mi sono sbagliato|ho sbagliato|ho detto male|volevo dire|intendevo)\W+)+(.+)$");
        var nonMa = NonVecchioNuovo.Match(Regex.Replace(Regex.Replace(n, @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim());
        if (!m.Success && !nonMa.Success) return null;
        var resto = nonMa.Success ? nonMa.Groups[1].Value : m.Groups[1].Value;
        if (DataOra.SoloParte(resto) != null) return CorreggiSerie(segnato, resto);
        var (_, senza, detta) = ConRipetizioneDetta(segnato, resto);
        var t = DataOra.Trova(senza, ora);
        if (detta == null && (t == null || !(t.HaData || t.HaOra)))
        {
            // "no, il nuoto", "volevo dire il nuoto" appena dopo averlo segnato: una cosa (articolo e nome), non un comando
            if (ultimaDetta?.Evidenzia == u.Id
                && Regex.IsMatch(resto, @"^(?:e |era )?(?:il|lo|la|l|i|gli|le|un|una|dal|dalla|dallo|dall|dai|al|alla|allo|all|in|con) \w+(?: \w+){0,3}$")
                && !Regex.IsMatch(resto, SembraComando) && Interprete.Capisci(resto, ora).Tipo == Tipo.NonCapito
                && Interprete.Pulisci(Regex.Replace(resto, @"^(?:e|era) ", "")) is { Length: > 2 } nuovaCosa)
                return NuovaSerie(segnato with { Argomento = nuovaCosa }, ora);
            return null;
        }
        // nel resto puo' esserci solo il quando e la ripetizione (o di nuovo il nome della cosa)
        var cosa = Interprete.Pulisci(Regex.Replace(Testo.Normalizza(t?.Resto ?? senza), @"\b(e|era|invece|non|ma|lo|la|metti|mettilo|mettila|segna|segnalo|il|alle|a)\b", " "));
        if (cosa.Length > 0 && Memoria.Cerca(cosa, questa, 0.34).Count == 0) return null;
        return CorreggiSerie(segnato, resto, tieniCosa: true);
    }

    /// <summary>"avvisami due ore prima" per un impegno che si ripete: vale da quella volta in poi, tutte. Null se non si ripete.</summary>
    Risposta? PreavvisoDellaSerie(Appuntamento a, TimeSpan quantoPrima, DateTime ora)
    {
        if (arch.SerieDi(a) is not Serie serie || a.GiornoSerie is not DateOnly dal) return null;
        arch.PreavvisoSerie(serie.Id, dal, (int)quantoPrima.TotalMinutes, ora);
        CalendarioCambiato?.Invoke();
        return ConAltro(new($"Va bene, per \"{a.Titolo}\" ti avviso ogni volta {Testo.DurataParlata(quantoPrima)} prima.", Calendario: DateOnly.FromDateTime(a.Inizio), Evidenzia: a.Id));
    }

    // ================================================================ negli elenchi di piu' giorni
    /// <summary>Gli impegni di un elenco di PIU' giorni (la settimana, il mese, i prossimi): quelli da dire uno per uno e, a
    /// parte, le cose che si ripetono, che si dicono una volta sola in fondo ("E poi ogni giorno alle 8 la pastiglia.") invece
    /// che una volta per giorno. Una volta spostata o lasciata fuori dalla sua regola ("solo questo") si dice come le altre cose.
    /// da / a: il primo e l'ultimo giorno dell'elenco, se li ha (per dire "da ..." o "fino a ..." quando la serie comincia o
    /// finisce li' in mezzo).</summary>
    (List<Appuntamento> unoPerUno, List<string> ripetuti) DividiRipetuti(IEnumerable<Appuntamento> elenco, DateTime ora, DateOnly? da = null, DateOnly? a = null)
    {
        var uno = new List<Appuntamento>(); var serie = new Dictionary<long, Serie?>(); var viste = new List<Serie>();
        var tutto = elenco.ToList();
        var quante = tutto.Where(x => x.Serie != null).GroupBy(x => x.Serie!.Value).ToDictionary(x => x.Key, x => x.Count());
        foreach (var x in tutto)
        {
            if (x.Serie is long id && x.GiornoSerie is DateOnly g)
            {
                if (!serie.TryGetValue(id, out var s)) serie[id] = s = arch.SeriePerId(id);
                // (di regola: all'ora della serie, col suo nome)
                // (l'ultima volta di una ripetizione finita, da sola nell'elenco, e' un impegno come gli altri: "ogni lunedì" non
                // sarebbe piu' vero. E' la stessa regola per cui cancellandola non si chiede "Solo questo o tutte le volte?")
                if (s != null && x.Inizio == s.Quando(g) && Testo.Normalizza(x.Titolo) == Testo.Normalizza(s.Titolo)
                    && !(quante[id] == 1 && !s.Attiva(g.AddDays(1))))
                {
                    if (!viste.Contains(s)) viste.Add(s);
                    continue;
                }
            }
            uno.Add(x);
        }
        var detti = viste.Select(s =>
        {
            var t = $"{s.Regola.Detta()} {Frasi.Ora(s.Inizio)} {Frasi.Breve(s.Titolo)}";
            // comincia o finisce in mezzo all'elenco: lo si dice, cosi' la frase resta vera
            // (cioe': tra i giorni dell'elenco ce ne sono, prima o dopo, in cui cadrebbe e invece non c'e')
            var ogni = s.Regola with { Passo = 1 };
            var oggi = DateOnly.FromDateTime(ora);
            bool comincia = da is DateOnly d0 && (d0 > oggi ? d0 : oggi) is var dalPrimo && s.Primo > dalPrimo && ogni.Volte(dalPrimo, dalPrimo, s.Primo.AddDays(-1)).Any();
            bool finisce = a is DateOnly a0 && s.Fino is DateOnly f0 && f0 < a0 && ogni.Volte(f0.AddDays(1), f0.AddDays(1), a0).Any();
            if (comincia && finisce) t += $", da {Frasi.Giorno(s.Primo, ora)} fino a {Frasi.Giorno(s.Fino!.Value, ora)}";
            else if (comincia) t += $", da {Frasi.Giorno(s.Primo, ora)}";
            else if (finisce) t += $", fino a {Frasi.Giorno(s.Fino!.Value, ora)}";
            return t;
        }).ToList();
        return (uno, detti);
    }

    // ================================================================ un saluto non e' una risposta
    static readonly Regex DavantiAlSaluto = new(@"^(?:(?:no|nono|anzi|scusa|scusami|ah|oh|eh|beh|allora|aspetta|cioe|si|ok|okay|va bene|ma|grazie|grazie mille|ti ringrazio)\W+)+(?=\w)");
    /// <summary>La frase e' solo un saluto ("a domani", "arrivederci", "ci vediamo domani", "buonanotte"), anche con un no, un
    /// "anzi" o un grazie davanti ("no, a domani", "anzi a domani", "no grazie, a domani"). Un saluto non e' mai il contenuto di
    /// una risposta ne' una correzione (la regola del gruppo "ascolto", da quando i saluti non chiudono piu'): "ci vediamo
    /// domani" non e' il giorno "domani", "no, a domani" non sposta niente a domani.</summary>
    static bool SoloUnSaluto(string frase, DateTime ora)
    {
        var detta = Interprete.SenzaAttivazione(frase);
        if (Interprete.Capisci(detta, ora) is { Tipo: Tipo.NonCapito, Argomento: Interprete.Saluto }) return true;
        var n = Regex.Replace(Regex.Replace(Testo.Normalizza(detta), @"[^a-z0-9 ]+", " "), @"\s+", " ").Trim();
        var senza = DavantiAlSaluto.Replace(n, "");
        return senza != n && senza.Length > 0 && Interprete.Capisci(senza, ora) is { Tipo: Tipo.NonCapito, Argomento: Interprete.Saluto };
    }
    /// <summary>Il saluto e' detto con un no davanti ("no, arrivederci", "no grazie, a domani"): alla domanda resta un no.</summary>
    static bool NoEUnSaluto(string frase, DateTime ora) =>
        SoloUnSaluto(frase, ora) && Regex.IsMatch(Testo.Normalizza(Interprete.SenzaAttivazione(frase)), @"^(?:no|nono)\b");

    // ================================================================ scritti nella barra
    /// <summary>La riga "Segna nel calendario: ..." per una frase che si ripete: "ginnastica, ogni lunedì alle 9", "pastiglia,
    /// ogni giorno alle 8, da domani", "ginnastica, ogni lunedì alle 9, fino a mercoledì 31 marzo 2027". Come per gli altri
    /// appuntamenti, quello che Invio chiedera' ancora non si indovina: "alle 5" resta "alle 5", senza l'ora resta senza,
    /// "ogni settimana" senza il giorno resta "ogni settimana". Null se la frase non si ripete (in uno dei modi che si sanno segnare).</summary>
    static string? RigaSerie(Comando c, DateTime ora)
    {
        if (c.Ripete is not { Regola: { } regola } rip) return null;
        // piu' impegni nella stessa frase ("pastiglia ogni giorno alle 8 e alle 20"): la riga li dice tutti
        if (PiuCheSiRipetono(c, ora) is { } piu) return piu.Count > 0 ? "Segna nel calendario: " + RigaDiPiu(piu, ora) : "Segna nel calendario";
        var d = c.Data is { Inesistente: null } data ? data : null;
        bool inizio = d is { HaData: true };
        // il giorno detto da' il giorno alla regola che non ce l'ha ("ogni settimana da lunedì"); senno' e' il giorno da cui comincia
        if (inizio && !regola.Completa) regola = regola.Su(DateOnly.FromDateTime(d!.Quando));
        var pezzi = new List<string>();
        if ((c.Argomento ?? "").Trim() is { Length: > 0 } cosa) pezzi.Add(cosa);
        pezzi.Add(regola.Detta() + (d is { HaOra: true } ? " " + OraScritta(d) : ""));
        pezzi.AddRange(DaEFino(c, ora));
        return "Segna nel calendario: " + string.Join(", ", pezzi);
    }

    /// <summary>L'ora come si scrive nella riga: quella ancora da chiarire ("alle 5") resta com'e' stata scritta.</summary>
    static string OraScritta(DataTrovata d) => Frasi.Ora(d.OraIncerta && d.Quando.Hour >= 12 ? d.Quando.AddHours(-12) : d.Quando);

    /// <summary>"da lunedì 21 dicembre", "per 2 settimane", "fino a mercoledì 31 marzo 2027": i pezzi in fondo alla riga.</summary>
    static List<string> DaEFino(Comando c, DateTime ora)
    {
        var pezzi = new List<string>();
        if (c.Ripete is not { Regola: { } regola } rip) return pezzi;
        var d = c.Data is { Inesistente: null } data ? data : null;
        if (d is { HaData: true } && regola.Completa) pezzi.Add("da " + Frasi.Giorno(DateOnly.FromDateTime(d.Quando), ora));
        else if (rip.Dal(ora) is DateOnly dal) pezzi.Add("da " + Frasi.Giorno(dal, ora));
        if (rip.Per is var (quanti, unita))
            pezzi.Add($"per {quanti} " + unita switch { 'g' => quanti == 1 ? "giorno" : "giorni", 's' => quanti == 1 ? "settimana" : "settimane", 'm' => quanti == 1 ? "mese" : "mesi", _ => quanti == 1 ? "anno" : "anni" });
        else if (rip.Fino != null && Ripetizioni.LeggiFine(rip.Fino, ora) is DateOnly fine) pezzi.Add("fino a " + Frasi.Giorno(fine, ora));
        return pezzi;
    }

    /// <summary>La riga per piu' impegni scritti insieme: "pastiglia, ogni giorno alle 8 e alle 20", "pastiglia, ogni giorno alle
    /// 8 e gocce, alle 20", "fisioterapia, ogni lunedì alle 9 e ogni giovedì alle 15". La cosa e la regola uguali a quelle di
    /// prima non si riscrivono.</summary>
    static string RigaDiPiu(List<Comando> voci, DateTime ora)
    {
        var parti = new List<string>();
        for (int i = 0; i < voci.Count; i++)
        {
            var v = voci[i]; var d = v.Data!;
            bool stessaCosa = i > 0 && Testo.Normalizza(voci[i - 1].Argomento ?? "") == Testo.Normalizza(v.Argomento ?? "");
            bool stessaRegola = i > 0 && v.Ripete?.Regola is Regola questa && voci[i - 1].Ripete?.Regola?.Scritta() == questa.Scritta();
            bool stessoGiorno = i > 0 && v.Ripete == null && voci[i - 1].Ripete == null && voci[i - 1].Data!.Quando.Date == d.Quando.Date;
            var quando = v.Ripete?.Regola is Regola regola ? (stessaRegola ? "" : regola.Detta() + " ") + OraScritta(d)
                       : (stessoGiorno ? "" : Frasi.Giorno(DateOnly.FromDateTime(d.Quando), ora) + " ") + OraScritta(d);
            parti.Add(stessaCosa ? quando : $"{(v.Argomento ?? "").Trim()}, {quando}");
        }
        var riga = string.Join(", ", parti.Take(parti.Count - 1)) + " e " + parti[^1];
        // da quando e fino a quando (detti una volta valgono per tutti quelli che si ripetono)
        if (voci.FirstOrDefault(v => v.Ripete != null) is { } prima) riga += string.Concat(DaEFino(prima, ora).Select(x => ", " + x));
        return riga;
    }

    // ================================================================ cercarli (tasto Calendario)
    /// <summary>Quanto in avanti si cercano le volte di un impegno che si ripete ("ginnastica marzo", "pastiglia"): poco piu' di un anno.</summary>
    const int GiorniDaCercare = 400;
    /// <summary>Gli appuntamenti tra cui cercare: tutti, con le volte delle cose che si ripetono pronte per poco piu' di un anno.</summary>
    List<Appuntamento> TuttiPerCercare(DateTime ora)
    {
        arch.Assicura(ora.AddDays(GiorniDaCercare));
        return arch.Tutti();
    }

    /// <summary>Tra gli appuntamenti trovati (prima quelli che devono venire, dal piu' vicino; poi quelli passati) le volte di un
    /// impegno che si ripete diventano una riga sola: la prossima (o l'ultima, se sono tutte passate), che dice come si ripete.
    /// Senno' "pastiglia" troverebbe quaranta righe uguali. Una volta spostata o cambiata "solo questa" resta una riga sua.</summary>
    List<Appuntamento> UnaPerSerie(List<Appuntamento> trovati)
    {
        var serie = new Dictionary<long, Serie?>();
        var viste = new HashSet<long>();
        var l = new List<Appuntamento>();
        foreach (var a in trovati)
        {
            if (a.Serie is long sid && a.GiornoSerie is DateOnly g)
            {
                if (!serie.TryGetValue(sid, out var s)) serie[sid] = s = arch.SeriePerId(sid);
                if (s != null && a.Inizio == s.Quando(g) && Testo.Normalizza(a.Titolo) == Testo.Normalizza(s.Titolo))
                {
                    if (!viste.Add(sid)) continue;
                    a.SiRipete = arch.SerieDi(a)?.Regola.Detta();
                }
            }
            l.Add(a);
        }
        return l;
    }

    // ================================================================ cancellarli e spostarli: "Solo questo o tutte le volte?"
    const string SoloOTutte = "Solo questo o tutte le volte?";
    const string GiorniRipetuti = "lunedi|martedi|mercoledi|giovedi|venerdi|sabato|sabati|domenica|domeniche";
    /// <summary>"tutte le volte", "tutte", "sempre", "ogni volta", "tutti i lunedì", "ogni giorno", "anche le altre", "d'ora in poi".</summary>
    static readonly Regex TutteDetto = new(@"\b(?:tutt[ei] le volte|tutte le altre|tutte quante|tutti quanti|tutte|tutti|tutto|tutta|sempre|ogni volta|ogni (?:giorno|settimana|mese|anno|mattina|sera|" + GiorniRipetuti + @")|anche le altre|anche gli altri|le altre volte|(?:d|di|da) ora in poi|da adesso in poi|da oggi in poi|in poi|definitivamente|del tutto|la seconda|il secondo)\b");
    /// <summary>"solo questo", "solo questa volta", "solo lunedì", "questo", "questa volta", "una volta sola".</summary>
    static readonly Regex SoloDetto = new(@"\b(?:solo|soltanto|solamente|unicamente|questo|questa|quest|quello|quella|stavolta|una volta|una sola|uno solo|la prima|il primo)\b");
    /// <summary>Le parole che in una risposta a "Solo questo o tutte le volte?" non aggiungono niente: se oltre a queste (e al
    /// nome della cosa, e al suo giorno) c'e' dell'altro ("tutte quelle di gennaio", "tranne domani") la risposta non e' chiara.</summary>
    static readonly Regex ParoleDellaScelta = new(@"\b(?:si|no|nono|ok|okay|va bene|certo|allora|eh|ah|beh|direi|dai|ma|e|o|pure|grazie|per favore|per piacere|ghiotto|ehi"
        + @"|cancell\w*|elimin\w*|togli\w*|leva\w*|disdi\w*|annull\w*|spost\w*|mett\w*|cambi\w*|rimand\w*|anticip\w*|posticip\w*"
        + @"|il|lo|la|l|i|gli|le|li|un|una|di|del|della|dello|dei|delle|a|al|alla|per|che|quante|quanti|qui|qua|volta|volte|sola|solo|altre|altri|anche|dopo"
        + @"|appuntament\w*|impegn\w*|giorno|giorni|settimana|settimane|mese|mesi|anno|anni|mattina|sera|serie)\b");

    static string SenzaNegati(string n) =>
        Regex.Replace(n, @"\bnon (?:solo |soltanto )?(?:tutt[ei] le volte|tutte le altre|tutte|tutti|tutto|sempre|ogni volta|questo|questa|quello|quella|questa volta|una volta)\b", " ");

    /// <summary>La risposta a "Solo questo o tutte le volte?": true = tutte le volte, false = solo questo; null = non lo dice
    /// chiaramente (un si' da solo, tutte e due le cose, o qualcos'altro ancora: "tutte quelle di gennaio"). Mai "tutte" per
    /// una risposta che non lo dice proprio.</summary>
    bool? Portata(string risposta, Appuntamento a)
    {
        var n = SenzaNegati(Piatta(risposta));
        bool tutte = TutteDetto.IsMatch(n), solo = SoloDetto.IsMatch(n);
        if (tutte == solo) return null;
        // oltre alle parole della scelta ci sono solo quelle della cosa e del SUO giorno ("solo lunedì", "solo domani", "tutti i
        // lunedì"): un altro giorno ("quella di venerdì", "solo quella del 28") parla di un'altra volta, e non e' una scelta
        var resto = ParoleDellaScelta.Replace(SoloDetto.Replace(TutteDetto.Replace(n, " "), " "), " ");
        var ora = adesso();
        var sue = new HashSet<string>(Regex.Matches(Testo.Normalizza($"{a.Titolo} {Frasi.DataLunga(a.Inizio, a.Inizio.AddYears(-2))} {Frasi.Giorno(DateOnly.FromDateTime(a.Inizio), ora)}"), @"[a-z0-9]+").Select(m => m.Value));
        if (a.Inizio.Date == ora.Date) sue.UnionWith(new[] { "stasera", "stamattina", "stanotte", "oggi" });
        // ("la prossima" e' questa solo se e' davvero la prossima volta)
        if (a.Serie is long sid && arch.VolteDi(sid, DateOnly.FromDateTime(ora)).FirstOrDefault(x => x.Inizio >= ora)?.Id == a.Id) sue.UnionWith(new[] { "prossima", "prossimo" });
        return Regex.Matches(resto, @"[a-z0-9]+").All(m => sue.Contains(m.Value)) ? tutte : null;
    }

    /// <summary>"quella di venerdì", "solo quella del 28", "no, quella delle 16": con "Solo questo o tutte le volte?" aperta parla
    /// di un'altra volta (o di un altro appuntamento con lo stesso nome). L'appuntamento e se ha detto "solo".</summary>
    (Appuntamento altro, bool solo)? UnAltraVolta(string risposta, Appuntamento a, DateTime ora)
    {
        var n = Piatta(risposta);
        var senzaSolo = Regex.Replace(n, @"^((?:(?:no|nono|si|ok|anzi|invece)\s+)*)(?:solo|soltanto|solamente)\s+(?=quell|l appuntamento|l impegno)", "$1");
        return QuelloDi(senzaSolo, ora) is Appuntamento quello && quello.Id != a.Id ? (quello, senzaSolo != n) : null;
    }

    /// <summary>La portata detta gia' nel comando ("cancella la ginnastica tutte le volte", "... di ogni lunedì", "... per sempre";
    /// "cancella solo la ginnastica di lunedì"): true = tutte le volte, false = solo questo, null = non la dice.</summary>
    static readonly Regex TutteNelComando = new(@"\b(?:(?:per |di )?tutt[ei] le volte|ogni volta|per sempre|sempre|definitivamente|del tutto|(?:d|di|da) ora in poi|da adesso in poi|da oggi in poi|(?:(?:di|per|del|della|dei|delle) )?(?:tutti i|tutte le|tutti gli) (?:giorni|mesi|anni|settimane|mattine|sere|" + GiorniRipetuti + @")|(?:(?:di|per) )?ogni (?:giorno|settimana|mese|anno|mattina|sera|" + GiorniRipetuti + @"))\b");
    static readonly Regex SoloNelComando = new(@"\b(?:solo|soltanto|solamente|unicamente)(?: per)?(?: (?:questa volta|stavolta|questo|questa|una volta))?\b");
    static bool? PortataNelComando(string testo)
    {
        var n = SenzaNegati(Piatta(testo));
        bool tutte = TutteNelComando.IsMatch(n), solo = SoloNelComando.IsMatch(n);
        return tutte == solo ? null : tutte;
    }
    /// <summary>Il comando senza le parole della portata ("cancella la ginnastica tutte le volte" -> "cancella la ginnastica").</summary>
    static string SenzaPortata(string testo) =>
        Regex.Replace(SoloNelComando.Replace(TutteNelComando.Replace(Regex.Replace(Testo.Normalizza(testo), @"[^a-z0-9:. ]+", " "), " "), " "), @"\s+", " ").Trim();

    bool? portataDetta;      // la portata detta nel comando che si sta eseguendo (cancella / sposta)
    bool tuttiIGiorniDetto;  // ...era "di tutti i venerdì", "ogni venerdì": tutte le volte di UN giorno della settimana
    DayOfWeek? giornoDetto;  // ...e quale giorno (null se la frase non lo dice chiaramente: due giorni, "non tutti i venerdì")

    /// <summary>"tutti i venerdì", "tutte le domeniche", "ogni venerdì", "i venerdì", "solo i venerdì": tutte le volte di UN giorno
    /// della settimana.</summary>
    static readonly Regex TuttiIGiorni = new(@"\b(?:(?:tutt[ei] (?:i|le|gli)|ogni) (lunedi|martedi|mercoledi|giovedi|venerdi|sabato|sabati|domenica|domeniche)|i (lunedi|martedi|mercoledi|giovedi|venerdi|sabati)|le (domeniche))\b");
    /// <summary>Il giorno della settimana di "tutti i venerdì" (la frase gia' appiattita). Null se non lo dice, o se nomina piu' giorni.</summary>
    static DayOfWeek? GiornoDiTutti(string piatta)
    {
        if (TuttiIGiorni.Match(piatta) is not { Success: true } m || Regex.Matches(piatta, $@"\b(?:{GiorniRipetuti})\b").Count != 1) return null;
        var nome = m.Groups.Cast<Group>().Skip(1).First(g => g.Success).Value switch { "sabati" => "sabato", "domeniche" => "domenica", var x => x };
        return (DayOfWeek)Array.IndexOf(Testo.Giorni, nome);
    }
    /// <summary>Che cosa dice una frase di "tutti i &lt;giorno&gt;". Detto = ne parla; Giorno = quale, se dice quello e basta (con le
    /// parole della scelta - "sì", "solo", "cancella" - e della cosa); null se c'e' dell'altro e non e' chiaro ("non tutti i
    /// venerdì", "tutti i venerdì di gennaio", "tutti i venerdì tranne questo", "tutti i venerdì e i lunedì").</summary>
    static (bool Detto, DayOfWeek? Giorno) DiTuttiIGiorni(string frase, string? titolo)
    {
        var n = Piatta(frase);
        if (!TuttiIGiorni.IsMatch(n)) return (false, null);
        if (GiornoDiTutti(n) is not DayOfWeek g || Regex.IsMatch(n, @"\b(?:non|tranne|eccetto|esclus[oaie]|a parte|meno)\b")) return (true, null);
        var sue = new HashSet<string>(Regex.Matches(Testo.Normalizza(titolo ?? ""), @"[a-z0-9]+").Select(m => m.Value)) { "quella", "quello", "quelle", "quelli" };
        var resto = ParoleDellaScelta.Replace(TuttiIGiorni.Replace(n, " "), " ");
        return (true, Regex.Matches(resto, @"[a-z0-9]+").All(m => sue.Contains(m.Value)) ? g : null);
    }
    /// <summary>"tutti i venerdì", "tutti i sabati", "tutte le domeniche".</summary>
    static string TuttiI(DayOfWeek g) => g switch { DayOfWeek.Sunday => "tutte le domeniche", DayOfWeek.Saturday => "tutti i sabati", _ => $"tutti i {Testo.It.DateTimeFormat.GetDayName(g)}" };
    /// <summary>"il lunedì e il mercoledì", "il lunedì, il mercoledì e la domenica".</summary>
    static string GiorniConArticolo(IEnumerable<DayOfWeek> giorni)
    {
        var nomi = giorni.Select(g => (g == DayOfWeek.Sunday ? "la " : "il ") + Testo.It.DateTimeFormat.GetDayName(g)).ToList();
        return nomi.Count <= 1 ? string.Concat(nomi) : string.Join(", ", nomi.Take(nomi.Count - 1)) + " e " + nomi[^1];
    }

    /// <summary>La volta piu' vicina tra quelle trovate: di un impegno che si ripete si parla della prossima volta, se non se ne
    /// indica un'altra.</summary>
    static Appuntamento PiuVicino(List<Appuntamento> cand) =>
        cand[0].Serie is long sid ? cand.Where(x => x.Serie == sid).MinBy(x => x.Inizio)! : cand[0];

    /// <summary>La prima volta dopo questa, dello stesso impegno che si ripete, nel cui giorno quell'ora deve ancora venire
    /// ("sposta la pastiglia alle 8" detto alle tre del pomeriggio: quella di domani). Null se non ce n'e' un'altra.</summary>
    Appuntamento? VoltaConOraDaVenire(Appuntamento a, Serie serie, TimeSpan orario, DateTime ora)
    {
        var g = a.GiornoSerie ?? DateOnly.FromDateTime(a.Inizio);
        for (int giri = 0; giri < 12; giri++)
        {
            if (serie.Regola.Prossima(g.AddDays(1), serie.Primo) is not DateOnly poi || serie.Fino is DateOnly fine && poi > fine) return null;
            g = poi;
            // (una volta cancellata "solo questa" non c'e': si guarda quella dopo)
            if (arch.VoltaDel(serie.Id, g) is Appuntamento volta && volta.Inizio.Date + orario >= ora.AddMinutes(-1)) return volta;
        }
        return null;
    }

    /// <summary>Cancellare un impegno che si ripete (deciso dall'utente): "Cancello la ginnastica di lunedì 21 dicembre alle 9?
    /// Si ripete ogni lunedì. Solo questo o tutte le volte?". "Solo questo" toglie quella volta; "tutte le volte" toglie quella e
    /// tutte quelle dopo (quelle gia' passate restano). Mai tutte senza che lo dica: un si' da solo o una risposta non chiara fa
    /// ripetere la domanda (due volte), poi si lascia tutto com'e'. Se la portata era gia' nel comando ("cancella la ginnastica
    /// tutte le volte") basta un si'.</summary>
    Risposta ChiediCancellaSerie(Appuntamento a, Serie serie, DateTime ora)
    {
        var giorno = DateOnly.FromDateTime(a.Inizio);
        var cosa = Frasi.ConArticolo(a.Titolo);
        var daQui = $"da {Frasi.Giorno(giorno, ora)} in poi";
        Risposta Solo()
        {
            a.Cancellato = true; arch.Salva(a); CalendarioCambiato?.Invoke();
            return ConAltro(new($"Fatto, ho cancellato solo {cosa} di {Frasi.Giorno(giorno, adesso())}. Le altre volte restano.", Calendario: giorno, CalendarioModificato: true));
        }
        Risposta Tutte()
        {
            // (dal giorno detto, cioe' quello in cui questa volta sta adesso: se era stata spostata da sola piu' avanti, le
            // volte che vengono prima restano)
            arch.CancellaSerieDa(serie.Id, giorno);
            CalendarioCambiato?.Invoke();
            return ConAltro(new($"Fatto, ho cancellato {cosa} tutte le volte, {daQui}.", Calendario: giorno, CalendarioModificato: true));
        }
        // "tutte le volte" non si puo' annullare, e sono anche le ultime parole della sua domanda (la sua voce risentita non deve
        // cancellare niente): prima di toglierle dice che cosa toglie e aspetta un si'
        Risposta ConfermaTutte()
        {
            attesaTesto = null; attesaScelta = null; daCancellare = a;
            inAttesa = si => si ? Tutte() : ConAltro(new("Va bene, lo lascio."));
            attesaCancella = inAttesa;
            // "no, solo questo": ci ha ripensato
            correggiAttesa = null; attesaPortata = inAttesa; sceltaDi = a;
            // (e "no, tutti i venerdì" quando cade anche in altri giorni: solo quel giorno)
            ripensa = detto =>
            {
                if (UnGiornoSolo(detto) is var (parlaDiUnGiorno, togli) && parlaDiUnGiorno) return togli;
                if (Portata(detto, a) != false) return null;
                ChiudiPortata(); return Solo();
            };
            return new($"Cancello {cosa} tutte le volte, {daQui}?", Scena.Ascolta, Calendario: giorno, Evidenzia: a.Id);
        }
        Risposta ConfermaSolo()
        {
            attesaTesto = null; attesaScelta = null; daCancellare = a;
            inAttesa = si => si ? Solo() : ConAltro(new("Va bene, lo lascio."));
            attesaCancella = inAttesa;
            // "no, tutte le volte"
            correggiAttesa = null; attesaPortata = inAttesa; sceltaDi = a;
            ripensa = detto => UnGiornoSolo(detto) is var (parlaDiUnGiorno, togli) && parlaDiUnGiorno ? togli : Portata(detto, a) == true ? ConfermaTutte() : null;
            return new($"Cancello solo {cosa} di {Frasi.Quando(a.Inizio, ora)}?", Scena.Ascolta, Calendario: giorno, Evidenzia: a.Id);
        }
        // "tutti i venerdì" di un impegno che cade anche in altri giorni della settimana NON sono "tutte le volte": si toglie il
        // venerdi' dalla ripetizione, da li' in poi, e la conferma dice che cosa va e che cosa resta. Null se l'impegno non
        // cade cosi' (non e' di ogni settimana, non cade quel giorno, o cade solo quel giorno)
        bool SoloDi(DayOfWeek g) => serie.Regola is { Ogni: Frequenza.Settimana } r && r.Ha(g) && r.Giorni.Count() == 1;
        Risposta? ConfermaGiorno(DayOfWeek g)
        {
            if (serie.Regola is not { Ogni: Frequenza.Settimana } regola || !regola.Ha(g) || regola.Giorni.Count() < 2) return null;
            // da quando: dalla volta di cui si parla, se e' una di quel giorno (anche se poi e' stata spostata da sola); senno'
            // dalla prima volta di quel giorno che viene dopo
            DateOnly? primo = a.GiornoSerie is DateOnly suo && suo.DayOfWeek == g ? suo : giorno;
            for (int giri = 0; giri < 40 && primo is DateOnly p && p.DayOfWeek != g; giri++) primo = regola.Prossima(p.AddDays(1), serie.Primo);
            if (primo is not DateOnly dal || dal.DayOfWeek != g || serie.Fino is DateOnly fine && dal > fine) return null;
            // "questo", da qui in poi, e' la volta di quel giorno (se si parlava di quella di oggi, mercoledi', e poi di "tutti i
            // venerdì", un "no, solo questo" non deve togliere il mercoledi')
            var questa = a.GiornoSerie == dal ? a : arch.VoltaDel(serie.Id, dal);
            var tutti = TuttiI(g);
            var daLi = $"da {Frasi.Giorno(dal, ora)} in poi";
            var altri = regola.Giorni.Where(x => x != g).ToList();
            var restano = $"{Frasi.Maiuscola(GiorniConArticolo(altri))} {(altri.Count == 1 ? "resta" : "restano")}.";
            Risposta Togli()
            {
                if (arch.TogliGiorniSerieDa(serie.Id, Regola.Maschera(g), dal) < 0) return ConAltro(new("Non ci sono riuscito, non ho cancellato niente."));
                CalendarioCambiato?.Invoke();
                return ConAltro(new($"Fatto, ho cancellato {cosa} {tutti}, {daLi}. {restano}", Calendario: dal, CalendarioModificato: true));
            }
            attesaTesto = null; attesaScelta = null; daCancellare = a;
            inAttesa = si => si ? Togli() : ConAltro(new("Va bene, lo lascio."));
            attesaCancella = inAttesa;
            // "no, solo questo", "no, tutte le volte", "no, tutti i lunedì": ci ha ripensato
            correggiAttesa = null; attesaPortata = inAttesa; sceltaDi = questa ?? a;
            ripensa = detto =>
            {
                if (UnGiornoSolo(detto) is var (parlaDiUnGiorno, togli) && parlaDiUnGiorno) return togli;
                if (Portata(detto, questa ?? a) is not bool tutte) return null;
                if (tutte) return ConfermaTutte();
                if (questa == null) return null;
                if (questa.Id == a.Id) { ChiudiPortata(); return Solo(); }
                // (di un'altra volta da quella di prima: lo dice e aspetta il si')
                var era = (portataDetta, tuttiIGiorniDetto, giornoDetto);
                portataDetta = false; tuttiIGiorniDetto = false; giornoDetto = null;
                try { return ChiediCancellaUno(questa, adesso()); } finally { (portataDetta, tuttiIGiorniDetto, giornoDetto) = era; }
            };
            return new($"Cancello {cosa} {tutti}, {daLi}? {restano}", Scena.Ascolta, Calendario: dal, Evidenzia: (questa ?? a).Id);
        }
        // la frase parla di "tutti i <giorno>" e l'impegno non cade solo quel giorno li' (Detto): la conferma per quel giorno, se
        // la frase e' chiara e quel giorno si puo' togliere; senno' null - non e' ne' "solo questo" ne' "tutte le volte", e
        // non si prende MAI per "tutte le volte" (sparirebbero anche gli altri giorni)
        (bool Detto, Risposta? Togli) UnGiornoSolo(string frase)
        {
            var (detto, chiaro) = DiTuttiIGiorni(frase, a.Titolo);
            if (!detto || GiornoDiTutti(Piatta(frase)) is DayOfWeek unico && SoloDi(unico)) return (false, null);
            return (true, chiaro is DayOfWeek g ? ConfermaGiorno(g) : null);
        }
        attesaTesto = null; attesaScelta = null; correggiAttesa = null; daCancellare = a;
        // la portata era gia' nel comando ("cancella la ginnastica tutte le volte", "cancella solo la ginnastica di lunedì"): resta da confermare
        // ("cancella la ginnastica di tutti i venerdì" quando cade anche in altri giorni: solo i venerdi'; se non si puo', o non
        // e' chiaro, si chiede "Solo questo o tutte le volte?" come senza)
        bool giornoNonChiaro = false;
        if (portataDetta == true && tuttiIGiorniDetto && !(giornoDetto is DayOfWeek soloLui && SoloDi(soloLui)))
        {
            if (giornoDetto is DayOfWeek nelComando && ConfermaGiorno(nelComando) is Risposta togliQuelGiorno) return togliQuelGiorno;
            giornoNonChiaro = true;
        }
        if (portataDetta == true && !giornoNonChiaro) return ConfermaTutte();
        if (portataDetta == false) return ConfermaSolo();
        int tentativi = 0;
        Func<string, Risposta?>? scelta = null;
        scelta = risposta =>
        {
            var adessoOra = adesso();
            var n = Piatta(risposta);
            // la sua voce, cominciata mentre parlava: non e' una risposta (e la domanda resta)
            if (EcoForte && !Scritto) { attesaTesto = attesaScelta = scelta; vocePropria = true; return NonCapito(); }
            // mentre bussa un promemoria, "ok", "ho capito", "ci vado", "tra dieci minuti" rispondono a quello
            if (StaBussando && QualcosaBussa(adessoOra)
                && (Interprete.Capisci(risposta, adessoOra).Tipo is Tipo.Conferma or Tipo.Dormi or Tipo.Grazie || HoCapito.IsMatch(n) || Rimandare.IsMatch(n))) return null;
            // un saluto non sceglie ("a domani" non e' "quella di domani"): col no davanti resta un no ("no, arrivederci"),
            // senno' non lo capisce e la domanda resta
            if (SoloUnSaluto(risposta, adessoOra)) return NoEUnSaluto(risposta, adessoOra) ? ConAltro(new("Va bene, lo lascio.")) : null;
            // "tutti i venerdì" quando cade anche in altri giorni: solo i venerdi' (mai "tutte le volte"); se non si puo' togliere
            // quel giorno (cade ogni giorno, o mai di venerdi') la risposta non e' chiara, e si richiede
            // (anche se somiglia alla sua voce: "venerdì" l'ha appena detto lui, ma "tutti i venerdì" no, e qui si chiede solo conferma)
            var (diUnGiorno, togliIlGiorno) = UnGiornoSolo(risposta);
            if (togliIlGiorno != null) return togliIlGiorno;
            if (diUnGiorno)
            {
                if (++tentativi > 2) return null;
                attesaTesto = attesaScelta = scelta;
                return new($"Non ho capito. {SoloOTutte}", Scena.Confuso);
            }
            // "quella di venerdì", "solo quella del 28": parla di un'altra volta, e la domanda si rifa' per quella
            if (!ForseEco && !PezzoEco && UnAltraVolta(risposta, a, adessoOra) is var (altraVolta, soloQuella))
            {
                var eraPortata = portataDetta; if (soloQuella) portataDetta = false;
                try { return ChiediCancellaUno(altraVolta, adessoOra); } finally { portataDetta = eraPortata; }
            }
            if (Portata(risposta, a) is bool tutte) return tutte ? ConfermaTutte() : Solo();
            // "la farmacia", "no, il dentista": parla di un altro appuntamento, e la domanda si rifa' per quello
            if (!ForseEco && !PezzoEco && AltroDaCancellare(risposta, adessoOra) is Appuntamento altro) return ChiediCancellaUno(altro, adessoOra);
            var c2 = Interprete.Capisci(risposta, adessoOra);
            if (c2.Tipo == Tipo.Rifiuto || NessunoDaCancellare.IsMatch(n) || RispostaACancello(risposta) == false) return ConAltro(new("Va bene, lo lascio."));
            if (SuaVoce(risposta)) { attesaTesto = attesaScelta = scelta; vocePropria = true; return NonCapito(); }
            // un si' da solo, "cancella", "cancellalo" non dicono quale delle due: si richiede; un'altra richiesta e' un'altra richiesta
            bool nonDice = c2.Tipo is Tipo.NonCapito or Tipo.Conferma || c2.Tipo == Tipo.CancellaAppuntamento && NonDiceQuale(n);
            if (!nonDice || ++tentativi > 2) return null;
            attesaTesto = attesaScelta = scelta;
            return new($"Non ho capito. {SoloOTutte}", Scena.Confuso);
        };
        inAttesa = null; attesaCancella = null;
        attesaTesto = attesaScelta = scelta; sceltaDi = a;
        return new($"Cancello {cosa} di {Frasi.Quando(a.Inizio, ora)}? Si ripete {serie.Regola.Detta()}. {SoloOTutte}", Scena.Ascolta, Calendario: giorno, Evidenzia: a.Id);
    }

    Func<string, Risposta?>? attesaScelta; Appuntamento? sceltaDi;    // la domanda aperta e' "Solo questo o tutte le volte?", e di quale impegno
    Func<bool, Risposta>? attesaPortata; Func<string, Risposta?>? ripensa;   // "Cancello ... tutte le volte?" / "Cancello solo ...?" -> "no, solo questo" / "no, tutte le volte"
    /// <summary>Con "Solo questo o tutte le volte?" aperta, la frase e' proprio una delle due risposte ("tutte le volte", "solo
    /// questo"): sono le parole della sua domanda, ma detta dopo il tempo di una risposta e' il papa' che sceglie. (E "tutte le
    /// volte" non toglie niente da sola: chiede ancora un si'.)</summary>
    public bool RispondeASoloOTutte(string frase) =>
        attesaTesto != null && ReferenceEquals(attesaTesto, attesaScelta) && sceltaDi is { } di && (Portata(frase, di) != null || DiTuttiIGiorni(frase, di.Titolo).Giorno != null);
    /// <summary>Con "Cancello ... tutte le volte?" (o "... solo ...?", o le stesse per spostare) aperta, la frase comincia con un
    /// no e dice una portata ("no, solo questo", "no, tutte le volte"): ci ha ripensato. Il no davanti lui non l'ha detto: non e'
    /// la sua voce risentita, anche se "solo questo" e "tutte le volte" sono parole della sua domanda di prima.</summary>
    bool RipensaLaPortata(string frase) =>
        inAttesa != null && ReferenceEquals(inAttesa, attesaPortata) && ripensa != null && !PromemoriaAttivo && !EcoForte && sceltaDi is { } di
        && Regex.IsMatch(Piatta(frase), @"^(?:no|nono|anzi|invece)\b") && (Portata(frase, di) != null || DiTuttiIGiorni(frase, di.Titolo).Giorno != null);
    /// <summary>La domanda sulla portata e' chiusa (ha scelto, o ci ha ripensato): non resta nessun si'/no in sospeso.</summary>
    void ChiudiPortata()
    {
        inAttesa = null; attesaCancella = null; attesaProposta = null; attesaSposta = null; correggiAttesa = null; attesaPortata = null; ripensa = null;
    }

    /// <summary>Spostare un impegno che si ripete: la stessa domanda. "Solo questo" sposta quella volta (le altre restano);
    /// "tutte le volte" cambia la ripetizione da quella volta in poi (il giorno nuovo e l'ora nuova valgono per tutte).</summary>
    Risposta ProponiSpostaSerie(Appuntamento a, Serie serie, DateTime nuovo, DateTime ora)
    {
        var cosa = Frasi.ConArticolo(a.Titolo);
        var giornoNuovo = DateOnly.FromDateTime(nuovo);
        var regolaNuova = serie.Regola.SpostataA(a.GiornoSerie ?? DateOnly.FromDateTime(a.Inizio), giornoNuovo);
        // "Tutte le volte" a un giorno piu' avanti in cui l'impegno cade gia' (ogni giorno; lo stesso giorno della settimana o del
        // mese) e a un'altra ora: i giorni restano quelli, cambia l'ora, e cambia DA QUEL GIORNO ("ogni giorno alle 8 a
        // cominciare da domani"). Le volte che vengono prima, compresa quella da cui si e' partiti (la pastiglia di stasera),
        // restano com'erano: nessuna sparisce senza che sia stato detto.
        var daQui = a;
        if (giornoNuovo > DateOnly.FromDateTime(a.Inizio) && regolaNuova == serie.Regola && nuovo.TimeOfDay != serie.Inizio.TimeOfDay
            && serie.Volte(giornoNuovo, giornoNuovo).Any() && arch.VoltaDel(serie.Id, giornoNuovo) is Appuntamento diQuelGiorno)
            daQui = diQuelGiorno;
        Risposta Solo()
        {
            if (a.Fine is DateTime fine) a.Fine = fine + (nuovo - a.Inizio);
            a.Inizio = nuovo; a.Avvisato = false; a.Confermato = false; arch.Salva(a); CalendarioCambiato?.Invoke();
            return ConAltro(new($"Fatto! {Frasi.Maiuscola(Frasi.Quando(nuovo, adesso()))} {Frasi.Hai(a.Titolo)}. Le altre volte restano come prima.",
                                Calendario: giornoNuovo, Evidenzia: a.Id, CalendarioModificato: true));
        }
        Risposta Tutte()
        {
            var spostata = arch.SpostaSerieDa(serie.Id, daQui, nuovo, regolaNuova) ?? daQui;
            CalendarioCambiato?.Invoke();
            return ConAltro(new($"Fatto! {Frasi.Maiuscola(DettaSerie(regolaNuova, nuovo.TimeOfDay, a.Titolo))}, a cominciare da {Frasi.Giorno(giornoNuovo, adesso())}.",
                                Calendario: giornoNuovo, Evidenzia: spostata.Id, CalendarioModificato: true));
        }
        // di quale volta si parla, se cambia giorno ("la ginnastica di lunedì 21 dicembre a martedì 22 ...")
        string DaQuando() => DateOnly.FromDateTime(a.Inizio) == giornoNuovo ? "" : $" di {Frasi.Giorno(DateOnly.FromDateTime(a.Inizio), ora)}";
        // "no, alle 11", "mercoledì", "di sera": un altro giorno o un'altra ora, e si richiede
        Risposta? Correggi(string resto)
        {
            // (il giorno conta come detto solo se non e' quello della volta: corretta la sola ora, se nel suo giorno e' gia'
            // passata si parla della volta dopo, come quando l'ora e' detta nel comando)
            bool AltroGiorno(DateTime q) => q.Date != a.Inizio.Date;
            if (DataOra.SoloParte(resto) is string parte)
            {
                var altra = DataOra.ConParte(nuovo, parte);
                return altra == nuovo ? null : SpostaA(a, new DataTrovata(altra, true, AltroGiorno(altra), "", null), adesso());
            }
            var t = DataOra.Trova(resto, adesso());
            if (t == null || !(t.HaData || t.HaOra) || Interprete.Pulisci(t.Resto ?? "").Length > 0) return null;
            var q = t.HaData && t.HaOra ? t.Quando.Date + OraChiarita(t, nuovo) : t.HaData ? t.Quando.Date.Add(nuovo.TimeOfDay) : nuovo.Date.Add(OraChiarita(t, nuovo));
            if (q == nuovo) return null;
            return SpostaA(a, new DataTrovata(q, true, t.HaData || AltroGiorno(q), "", null) { OraIncerta = t.HaOra && t.OraIncerta && !StessaOra(t, nuovo), NomeENumero = t.HaData ? t.NomeENumero : null }, adesso());
        }
        // "tutte le volte": prima di cambiare la ripetizione dice come diventa e aspetta un si' (come quando la si segna; e le
        // parole "tutte le volte" sono le ultime della sua domanda: la sua voce risentita non deve spostare niente)
        Risposta Conferma(bool tutte)
        {
            attesaTesto = null; attesaScelta = null;
            inAttesa = si => si ? (tutte ? Tutte() : Solo()) : ConAltro(new("Va bene, lo lascio com'è."));
            attesaProposta = inAttesa; attesaSposta = inAttesa; propostaData = new DataTrovata(nuovo, true, true, "", null);
            // "no, solo questo" / "no, tutte le volte": ci ha ripensato
            attesaPortata = inAttesa; sceltaDi = a;
            ripensa = detto =>
            {
                if (Portata(detto, a) is not bool altra || altra == tutte) return null;
                if (altra) return Conferma(true);
                ChiudiPortata();
                return Solo();
            };
            correggiAttesa = resto =>
            {
                // "no, alle 11", "mercoledì": un'altra ora o un altro giorno
                var (prima, corr) = (inAttesa, correggiAttesa);
                inAttesa = null; correggiAttesa = null;
                portataDetta = tutte;
                try
                {
                    var corretta = Correggi(resto);
                    if (corretta == null) { inAttesa = prima; correggiAttesa = corr; }
                    return corretta;
                }
                finally { portataDetta = null; }
            };
            return new(tutte ? $"Sposto {cosa} tutte le volte, {DettaRegola(regolaNuova, nuovo.TimeOfDay)} a cominciare da {Frasi.Giorno(giornoNuovo, ora)}?"
                             : $"Sposto {cosa}{DaQuando()} a {Frasi.Quando(nuovo, ora)}, solo questa volta?", Scena.Ascolta, Calendario: giornoNuovo, Evidenzia: a.Id);
        }
        attesaTesto = null; attesaScelta = null;
        // la portata era gia' nel comando ("sposta la ginnastica alle 10 tutte le volte"): resta da confermare
        if (portataDetta is bool detta) return Conferma(detta);
        int tentativi = 0;
        Func<string, Risposta?>? scelta = null;
        scelta = risposta =>
        {
            var adessoOra = adesso();
            var n = Piatta(risposta);
            if (EcoForte && !Scritto) { attesaTesto = attesaScelta = scelta; vocePropria = true; return NonCapito(); }
            if (StaBussando && QualcosaBussa(adessoOra)
                && (Interprete.Capisci(risposta, adessoOra).Tipo is Tipo.Conferma or Tipo.Dormi or Tipo.Grazie || HoCapito.IsMatch(n) || Rimandare.IsMatch(n))) return null;
            if (Portata(risposta, a) is bool tutte) return tutte ? Conferma(true) : Solo();
            // "no, alle 11", "anzi mercoledì": la destinazione corretta (e la domanda si rifa')
            var senzaNo = Regex.Replace(Interprete.SenzaCorrezione(Interprete.SenzaAttivazione(risposta)), @"^\s*(?:(?:s[iì]|no|ok|anzi|scusa|aspetta|ma|pero|però)\b[\s,]*)+(?=\w)", "", RegexOptions.IgnoreCase);
            // un saluto non sceglie e non dice dove spostarlo ("a domani", "ci vediamo domani" non sono "domani"): col no davanti
            // resta un no, senno' non lo capisce e la domanda resta
            if (SoloUnSaluto(risposta, adessoOra)) return NoEUnSaluto(risposta, adessoOra) ? ConAltro(new("Va bene, lo lascio com'è.")) : null;
            if (!PezzoEco && Correggi(Regex.Replace(senzaNo, @"^(?:a|ad|per) (?=\w)", "")) is Risposta corretta) return corretta;
            var c2 = Interprete.Capisci(risposta, adessoOra);
            if (c2.Tipo == Tipo.Rifiuto || NessunoDaCancellare.IsMatch(n) || n.Contains("lascia") || n.Contains("annulla")) return ConAltro(new("Va bene, lo lascio com'è."));
            if (SuaVoce(risposta)) { attesaTesto = attesaScelta = scelta; vocePropria = true; return NonCapito(); }
            bool nonDice = c2.Tipo is Tipo.NonCapito or Tipo.Conferma || c2.Tipo == Tipo.SpostaAppuntamento && Regex.IsMatch(n, @"^(?:(?:si|ok|va bene|certo)\s+)*(?:sposta|spostalo|spostala|spostare|spostalo pure|spostala pure)$");
            if (!nonDice || ++tentativi > 2) return null;
            attesaTesto = attesaScelta = scelta;
            return new($"Non ho capito. {SoloOTutte}", Scena.Confuso);
        };
        inAttesa = null; attesaProposta = null; attesaSposta = null; correggiAttesa = null;
        attesaTesto = attesaScelta = scelta; sceltaDi = a;
        return new($"Sposto {cosa}{DaQuando()} a {Frasi.Quando(nuovo, ora)}? Si ripete {serie.Regola.Detta()}. {SoloOTutte}", Scena.Ascolta, Calendario: giornoNuovo, Evidenzia: a.Id);
    }

    /// <summary>"ogni lunedì alle 9", "il 5 di ogni mese alle 10".</summary>
    static string DettaRegola(Regola regola, TimeSpan orario) => $"{regola.Detta()} {Frasi.Ora(DateTime.MinValue.Date + orario)}";
}
