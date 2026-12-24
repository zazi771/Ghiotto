using Microsoft.Data.Sqlite;

namespace Ghiotto.Core;

public sealed class Appuntamento
{
    public long Id { get; set; }
    public string Titolo { get; set; } = "";
    public DateTime Inizio { get; set; }
    public DateTime? Fine { get; set; }
    public int PreavvisoMin { get; set; } = 30;
    public bool Avvisato { get; set; }            // il promemoria e' gia' partito
    public bool Confermato { get; set; }          // il papa' ha detto "ho capito"
    public bool Cancellato { get; set; }
    public string Fonte { get; set; } = "locale"; // locale | google | microsoft
    public string? IdEsterno { get; set; }
    public DateTime Modificato { get; set; } = DateTime.Now;
    /// <summary>E' una delle volte di un impegno che si ripete: l'Id della serie (null = un appuntamento da solo).</summary>
    public long? Serie { get; set; }
    /// <summary>Il giorno in cui questa volta cade secondo la regola (resta quello anche se poi viene spostata "solo questa").</summary>
    public DateOnly? GiornoSerie { get; set; }
    /// <summary>Non si salva: per chi mostra il risultato di una ricerca, come si ripete ("ogni lunedì") quando questa riga sta
    /// per tutte le volte di un impegno che si ripete (la prossima). Null = una riga come le altre.</summary>
    public string? SiRipete { get; set; }
    public DateTime OraPromemoria => Inizio.AddMinutes(-PreavvisoMin);
}

/// <summary>
/// Un appuntamento locale collegato a un evento remoto. Mod* = date di modifica viste all'ultima sincronizzazione;
/// Impronta = titolo/inizio/fine dell'appuntamento all'ultima sincronizzazione (per capire se e' cambiato davvero).
/// </summary>
public sealed record Collegamento(long AppId, string Remoto, string IdEsterno, DateTime ModLocale, DateTime ModRemoto, string Impronta = "");

public sealed class Nota
{
    public long Id { get; set; }
    public string Testo { get; set; } = "";
    public DateTime Data { get; set; }
    public DateTime Creata { get; set; } = DateTime.Now;
}

/// <summary>Archivio locale (SQLite) di appuntamenti e note. Un solo file, sul disco scelto (D:).</summary>
public sealed class Archivio : IDisposable
{
    readonly SqliteConnection db;
    readonly object chiave = new();

    public Archivio(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        db = new SqliteConnection($"Data Source={file}");
        db.Open();
        Esegui(@"
            PRAGMA journal_mode=WAL;
            CREATE TABLE IF NOT EXISTS appuntamenti(
                id INTEGER PRIMARY KEY AUTOINCREMENT, titolo TEXT NOT NULL, inizio TEXT NOT NULL, fine TEXT,
                preavviso INTEGER NOT NULL, avvisato INTEGER NOT NULL DEFAULT 0, confermato INTEGER NOT NULL DEFAULT 0,
                cancellato INTEGER NOT NULL DEFAULT 0, fonte TEXT NOT NULL DEFAULT 'locale', id_esterno TEXT, modificato TEXT NOT NULL);
            CREATE INDEX IF NOT EXISTS ix_app_inizio ON appuntamenti(inizio);
            CREATE UNIQUE INDEX IF NOT EXISTS ix_app_est ON appuntamenti(fonte, id_esterno) WHERE id_esterno IS NOT NULL;
            CREATE TABLE IF NOT EXISTS note(
                id INTEGER PRIMARY KEY AUTOINCREMENT, testo TEXT NOT NULL, data TEXT NOT NULL, creata TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS stato(chiave TEXT PRIMARY KEY, valore TEXT);
            CREATE TABLE IF NOT EXISTS collegamenti(
                app_id INTEGER NOT NULL, remoto TEXT NOT NULL, id_esterno TEXT NOT NULL,
                mod_locale INTEGER NOT NULL, mod_remoto INTEGER NOT NULL, impronta TEXT NOT NULL DEFAULT '', PRIMARY KEY(remoto, id_esterno));
            CREATE INDEX IF NOT EXISTS ix_coll_app ON collegamenti(app_id, remoto);");
        Aggiorna();
    }

    /// <summary>La versione dell'archivio (PRAGMA user_version): 0 = prima degli impegni che si ripetono, 1 = con.</summary>
    public const int Versione = 1;

    /// <summary>Porta l'archivio di chi usa gia' Ghiotto alla versione di adesso, sul posto e senza perdere niente: aggiunge agli
    /// appuntamenti le colonne della serie e crea la tabella delle ripetizioni. Tutto in una transazione sola (o tutto o niente);
    /// rifarlo non cambia niente (guarda quello che c'e' gia', non solo il numero di versione).</summary>
    void Aggiorna()
    {
        lock (chiave)
        {
            using var t = db.BeginTransaction();
            inCorso = t;
            try
            {
                var colonne = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using (var c = Comando("PRAGMA table_info(appuntamenti)"))
                using (var r = c.ExecuteReader())
                    while (r.Read()) colonne.Add(r.GetString(1));
                if (!colonne.Contains("serie")) Esegui("ALTER TABLE appuntamenti ADD COLUMN serie INTEGER");
                if (!colonne.Contains("giorno_serie")) Esegui("ALTER TABLE appuntamenti ADD COLUMN giorno_serie TEXT");
                Esegui(@"
                    CREATE TABLE IF NOT EXISTS ripetizioni(
                        id INTEGER PRIMARY KEY AUTOINCREMENT, titolo TEXT NOT NULL, regola TEXT NOT NULL, inizio TEXT NOT NULL, fino TEXT,
                        durata INTEGER, preavviso INTEGER NOT NULL, generato_fino TEXT NOT NULL, cancellata INTEGER NOT NULL DEFAULT 0,
                        modificato TEXT NOT NULL);
                    CREATE UNIQUE INDEX IF NOT EXISTS ix_app_serie ON appuntamenti(serie, giorno_serie) WHERE serie IS NOT NULL;");
                long versione;
                using (var c = Comando("PRAGMA user_version")) versione = (long)c.ExecuteScalar()!;
                if (versione < Versione) Esegui($"PRAGMA user_version = {Versione}");
                t.Commit();
            }
            finally { inCorso = null; }
        }
    }

    /// <summary>La transazione aperta (dentro il lucchetto): i comandi fatti intanto ne fanno parte.</summary>
    SqliteTransaction? inCorso;
    SqliteCommand Comando(string sql, params (string, object?)[] p)
    {
        var c = db.CreateCommand(); c.CommandText = sql; c.Transaction = inCorso;
        foreach (var (n, v) in p) c.Parameters.AddWithValue(n, v ?? DBNull.Value);
        return c;
    }

    // ---- tante scritture insieme (lo storico di un calendario: anche migliaia di eventi portati qui in un colpo)
    int inBlocco; long sicurezzaPrima = -1;
    /// <summary>Finche' non si chiude quello che restituisce, ogni scrittura non aspetta che il disco abbia finito: su un
    /// disco lento migliaia di eventi sarebbero minuti di lavorio. L'archivio resta sano anche se salta la corrente proprio
    /// in quel momento (e' in WAL): al piu' quegli eventi si riportano qui al giro dopo. Alla fine tutto torna come prima e
    /// quello che e' stato scritto si scarica sul disco. Si puo' aprire piu' volte (conta l'ultima chiusura).</summary>
    public IDisposable ScrittureInBlocco()
    {
        lock (chiave)
        {
            if (inBlocco++ == 0 && inCorso == null)
                try
                {
                    using (var c = Comando("PRAGMA synchronous")) sicurezzaPrima = Convert.ToInt64(c.ExecuteScalar());
                    if (sicurezzaPrima > 1) Esegui("PRAGMA synchronous=NORMAL"); else sicurezzaPrima = -1;
                }
                catch { sicurezzaPrima = -1; }
        }
        return new FineBlocco(this);
    }
    sealed class FineBlocco(Archivio a) : IDisposable
    {
        int chiuso;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref chiuso, 1) == 1) return;
            lock (a.chiave)
            {
                if (--a.inBlocco > 0 || a.sicurezzaPrima < 0) return;
                try { a.Esegui($"PRAGMA synchronous={a.sicurezzaPrima}"); a.Esegui("PRAGMA wal_checkpoint(PASSIVE)"); } catch { }
                a.sicurezzaPrima = -1;
            }
        }
    }
    /// <summary>Per le prove: il livello di sicurezza delle scritture adesso (2 = aspetta il disco a ogni scrittura, 1 = in blocco).</summary>
    internal long SicurezzaScritture() { lock (chiave) { using var c = Comando("PRAGMA synchronous"); return Convert.ToInt64(c.ExecuteScalar()); } }

    /// <summary>Che ora e' (lo dice il cervello: nelle prove l'orologio e' finto). Serve solo a non preparare troppo in anticipo
    /// le volte degli impegni che si ripetono.</summary>
    public Func<DateTime> Adesso { get; set; } = () => DateTime.Now;

    const string F = "yyyy-MM-dd HH:mm:ss";
    static string D(DateTime d) => d.ToString(F);
    static DateTime P(string s) => DateTime.ParseExact(s, F, null);

    static string G(DateOnly g) => g.ToString("yyyy-MM-dd");
    static DateOnly PG(string s) => DateOnly.ParseExact(s, "yyyy-MM-dd", null);

    int Esegui(string sql, params (string, object?)[] p)
    {
        lock (chiave)
        {
            using var c = Comando(sql, p);
            return c.ExecuteNonQuery();
        }
    }

    public Appuntamento Salva(Appuntamento a)
    {
        a.Modificato = DateTime.Now;
        lock (chiave)
        {
            using var c = Comando("");
            if (a.Id == 0)
                c.CommandText = @"INSERT INTO appuntamenti(titolo,inizio,fine,preavviso,avvisato,confermato,cancellato,fonte,id_esterno,modificato,serie,giorno_serie)
                                  VALUES($t,$i,$f,$p,$a,$c,$x,$s,$e,$m,$ser,$gs); SELECT last_insert_rowid();";
            else
                c.CommandText = @"UPDATE appuntamenti SET titolo=$t,inizio=$i,fine=$f,preavviso=$p,avvisato=$a,confermato=$c,cancellato=$x,
                                  fonte=$s,id_esterno=$e,modificato=$m,serie=$ser,giorno_serie=$gs WHERE id=$id; SELECT $id;";
            c.Parameters.AddWithValue("$ser", (object?)a.Serie ?? DBNull.Value);
            c.Parameters.AddWithValue("$gs", a.Serie != null && a.GiornoSerie is DateOnly gs ? G(gs) : DBNull.Value);
            c.Parameters.AddWithValue("$t", a.Titolo); c.Parameters.AddWithValue("$i", D(a.Inizio));
            c.Parameters.AddWithValue("$f", a.Fine is DateTime f ? D(f) : DBNull.Value); c.Parameters.AddWithValue("$p", a.PreavvisoMin);
            c.Parameters.AddWithValue("$a", a.Avvisato ? 1 : 0); c.Parameters.AddWithValue("$c", a.Confermato ? 1 : 0);
            c.Parameters.AddWithValue("$x", a.Cancellato ? 1 : 0); c.Parameters.AddWithValue("$s", a.Fonte);
            c.Parameters.AddWithValue("$e", (object?)a.IdEsterno ?? DBNull.Value); c.Parameters.AddWithValue("$m", D(a.Modificato));
            c.Parameters.AddWithValue("$id", a.Id);
            a.Id = (long)c.ExecuteScalar()!;
        }
        return a;
    }

    List<Appuntamento> Leggi(string where, params (string, object?)[] p)
    {
        var l = new List<Appuntamento>();
        lock (chiave)
        {
            using var c = Comando("SELECT id,titolo,inizio,fine,preavviso,avvisato,confermato,cancellato,fonte,id_esterno,modificato,serie,giorno_serie FROM appuntamenti WHERE " + where + " ORDER BY inizio", p);
            using var r = c.ExecuteReader();
            while (r.Read())
                l.Add(new Appuntamento
                {
                    Id = r.GetInt64(0), Titolo = r.GetString(1), Inizio = P(r.GetString(2)), Fine = r.IsDBNull(3) ? null : P(r.GetString(3)),
                    PreavvisoMin = r.GetInt32(4), Avvisato = r.GetInt32(5) == 1, Confermato = r.GetInt32(6) == 1, Cancellato = r.GetInt32(7) == 1,
                    Fonte = r.GetString(8), IdEsterno = r.IsDBNull(9) ? null : r.GetString(9), Modificato = P(r.GetString(10)),
                    Serie = r.IsDBNull(11) ? null : r.GetInt64(11), GiornoSerie = r.IsDBNull(11) || r.IsDBNull(12) ? null : PG(r.GetString(12)),
                });
        }
        return l;
    }

    /// <summary>Gli appuntamenti tra i due momenti, comprese le volte degli impegni che si ripetono (preparate qui, se mancano).</summary>
    public List<Appuntamento> Tra(DateTime da, DateTime a, bool ancheCancellati = false)
    {
        Assicura(FinoADove(da, a));
        return Leggi("inizio >= $da AND inizio < $a" + (ancheCancellati ? "" : " AND cancellato = 0"), ("$da", D(da)), ("$a", D(a)));
    }
    /// <summary>Come <see cref="Tra"/>, ma solo gli appuntamenti da soli: niente volte delle serie, e non ne prepara
    /// (per la sincronizzazione coi calendari esterni, che non deve riempirsi di centinaia di eventi uguali).</summary>
    public List<Appuntamento> SingoliTra(DateTime da, DateTime a) =>
        Leggi("inizio >= $da AND inizio < $a AND cancellato = 0 AND serie IS NULL", ("$da", D(da)), ("$a", D(a)));
    /// <summary>Quello che c'e' gia' tra i due momenti, serie comprese, senza preparare altre volte.</summary>
    public List<Appuntamento> GiaTra(DateTime da, DateTime a) =>
        Leggi("inizio >= $da AND inizio < $a AND cancellato = 0", ("$da", D(da)), ("$a", D(a)));
    public List<Appuntamento> DelGiorno(DateOnly g) => Tra(g.ToDateTime(TimeOnly.MinValue), g.AddDays(1).ToDateTime(TimeOnly.MinValue));
    /// <summary>Appuntamenti futuri con un preavviso assurdo (1-4 minuti, salvato per errore): si rimette quello normale.</summary>
    public int SistemaPreavvisi(int minuti, DateTime ora)
    {
        int n = 0;
        foreach (var a in Tutti().Where(a => a.Inizio > ora && !a.Avvisato && a.PreavvisoMin < 5))
        { a.PreavvisoMin = minuti; Salva(a); n++; }
        return n;
    }

    public List<Appuntamento> Tutti(bool ancheCancellati = false) => Leggi(ancheCancellati ? "1=1" : "cancellato = 0");
    public Appuntamento? PerId(long id) => Leggi("id = $id", ("$id", id)).FirstOrDefault();
    public Appuntamento? PerEsterno(string fonte, string id) => Leggi("fonte = $f AND id_esterno = $e", ("$f", fonte), ("$e", id)).FirstOrDefault();

    /// <summary>Promemoria da far partire ora: non ancora avvisati, ora del promemoria passata, appuntamento non ancora iniziato da piu' di 2 ore.</summary>
    public List<Appuntamento> DaAvvisare(DateTime ora)
    {
        // le volte dei prossimi giorni degli impegni che si ripetono ci devono essere (il promemoria puo' essere chiesto giorni prima)
        Assicura(ora.AddDays(GiorniPronti));
        // (i lontani non si leggono nemmeno: con gli impegni che si ripetono sono migliaia; restano quelli col promemoria chiesto
        // piu' di due giorni prima)
        return Leggi("cancellato = 0 AND avvisato = 0 AND inizio > $min AND (inizio <= $vicino OR preavviso > 2880)",
                     ("$min", D(ora.AddHours(-2))), ("$vicino", D(ora.AddDays(2).AddMinutes(1))))
            .Where(a => a.OraPromemoria <= ora && !(RimandatoFino(a.Id) is DateTime f && ora < f)).ToList();
    }
    /// <summary>Per quanti giorni in avanti le volte degli impegni che si ripetono sono sempre pronte.</summary>
    public const int GiorniPronti = 8;

    // "ricordamelo tra 10 minuti": non prima di allora, anche se l'appuntamento e' gia' cominciato (vale finche' l'app e' accesa)
    readonly Dictionary<long, DateTime> rimandati = new();
    public void Rimanda(long id, DateTime fino) { lock (rimandati) rimandati[id] = fino; }
    public DateTime? RimandatoFino(long id) { lock (rimandati) return rimandati.TryGetValue(id, out var f) ? f : null; }

    /// <summary>Promemoria partiti ma non ancora confermati (il gatto continua a bussare).</summary>
    public List<Appuntamento> NonConfermati(DateTime ora) =>
        Leggi("cancellato = 0 AND avvisato = 1 AND confermato = 0 AND inizio > $min", ("$min", D(ora.AddHours(-2))));

    public Nota SalvaNota(Nota n)
    {
        lock (chiave)
        {
            using var c = db.CreateCommand();
            c.CommandText = "INSERT INTO note(testo,data,creata) VALUES($t,$d,$c); SELECT last_insert_rowid();";
            c.Parameters.AddWithValue("$t", n.Testo); c.Parameters.AddWithValue("$d", D(n.Data)); c.Parameters.AddWithValue("$c", D(n.Creata));
            n.Id = (long)c.ExecuteScalar()!;
        }
        return n;
    }

    public List<Nota> Note()
    {
        var l = new List<Nota>();
        lock (chiave)
        {
            using var c = db.CreateCommand(); c.CommandText = "SELECT id,testo,data,creata FROM note ORDER BY data";
            using var r = c.ExecuteReader();
            while (r.Read()) l.Add(new Nota { Id = r.GetInt64(0), Testo = r.GetString(1), Data = P(r.GetString(2)), Creata = P(r.GetString(3)) });
        }
        return l;
    }

    public string? Stato(string k)
    {
        lock (chiave)
        {
            using var c = db.CreateCommand(); c.CommandText = "SELECT valore FROM stato WHERE chiave=$k"; c.Parameters.AddWithValue("$k", k);
            return c.ExecuteScalar() as string;
        }
    }
    public void Stato(string k, string? v) => Esegui("INSERT INTO stato(chiave,valore) VALUES($k,$v) ON CONFLICT(chiave) DO UPDATE SET valore=$v", ("$k", k), ("$v", v));

    /// <summary>Collegamenti appuntamento locale <-> evento di un calendario remoto (usati dal Sincronizzatore).</summary>
    public List<Collegamento> Collegamenti(string? remoto = null)
    {
        var l = new List<Collegamento>();
        lock (chiave)
        {
            using var c = db.CreateCommand();
            c.CommandText = "SELECT app_id,remoto,id_esterno,mod_locale,mod_remoto,impronta FROM collegamenti" + (remoto != null ? " WHERE remoto=$r" : "");
            if (remoto != null) c.Parameters.AddWithValue("$r", remoto);
            using var r = c.ExecuteReader();
            while (r.Read())
                l.Add(new Collegamento(r.GetInt64(0), r.GetString(1), r.GetString(2), new DateTime(r.GetInt64(3)), new DateTime(r.GetInt64(4)), r.GetString(5)));
        }
        return l;
    }

    public void SalvaCollegamento(Collegamento k)
    {
        lock (chiave)
        {
            using var t = db.BeginTransaction();
            using var c = db.CreateCommand(); c.Transaction = t;
            // un appuntamento ha al massimo un evento per ogni calendario remoto
            c.CommandText = @"DELETE FROM collegamenti WHERE app_id=$a AND remoto=$r AND id_esterno<>$e;
                              INSERT INTO collegamenti(app_id,remoto,id_esterno,mod_locale,mod_remoto,impronta) VALUES($a,$r,$e,$l,$m,$i)
                              ON CONFLICT(remoto,id_esterno) DO UPDATE SET app_id=$a, mod_locale=$l, mod_remoto=$m, impronta=$i;";
            c.Parameters.AddWithValue("$a", k.AppId); c.Parameters.AddWithValue("$r", k.Remoto); c.Parameters.AddWithValue("$e", k.IdEsterno);
            c.Parameters.AddWithValue("$l", k.ModLocale.Ticks); c.Parameters.AddWithValue("$m", k.ModRemoto.Ticks);
            c.Parameters.AddWithValue("$i", k.Impronta);
            c.ExecuteNonQuery();
            t.Commit();
        }
    }

    public void TogliCollegamento(string remoto, string idEsterno) =>
        Esegui("DELETE FROM collegamenti WHERE remoto=$r AND id_esterno=$e", ("$r", remoto), ("$e", idEsterno));

    // ================================================================ impegni che si ripetono
    // Ogni volta e' una riga vera degli appuntamenti (serie = id della ripetizione, giorno_serie = il giorno in cui cade secondo
    // la regola): cosi' promemoria, conferme, elenchi e calendario la trattano come ogni altro appuntamento. Le righe si creano
    // un po' alla volta (Assicura) e mai due per lo stesso giorno (indice unico): una volta cancellata o spostata "solo questa"
    // resta com'e' anche quando si preparano le altre.

    /// <summary>Quanto in avanti, al massimo, si preparano le volte (anche se si chiede di un giorno piu' lontano).</summary>
    public const int AnniPronti = 5;
    const string Mai = "9999-12-31 00:00:00";      // generato_fino di una serie che non ha piu' volte da preparare
    DateTime? daPreparare;                           // il generato_fino piu' indietro tra le serie vive (null = da rileggere)

    /// <summary>Fin dove servono le volte per leggere tra i due momenti: fino alla fine, ma per una domanda senza fine ("il
    /// prossimo impegno") basta poco piu' di un anno, e mai oltre <see cref="AnniPronti"/> anni da adesso.</summary>
    DateTime FinoADove(DateTime da, DateTime a)
    {
        var ora = Adesso();
        var tetto = ora.AddYears(AnniPronti);
        if (a.Year >= 9000 || a > da.AddYears(AnniPronti)) a = (da > ora ? da : ora).AddDays(400);
        return a < tetto ? a : tetto;
    }

    /// <summary>Prepara le volte di tutte le serie fino a quel momento (quelle che mancano; in una transazione sola).</summary>
    public void Assicura(DateTime fino)
    {
        lock (chiave)
        {
            if (inCorso != null) return;
            if (daPreparare == null)
            {
                using var c = Comando("SELECT MIN(generato_fino) FROM ripetizioni WHERE cancellata = 0");
                daPreparare = c.ExecuteScalar() is string m ? P(m) : DateTime.MaxValue;
            }
            if (fino < daPreparare) return;
            var tetto = Adesso().AddYears(AnniPronti);
            if (fino > tetto) fino = tetto;
            var giorno = DateOnly.FromDateTime(fino);
            var daFare = LeggiSerie("cancellata = 0 AND generato_fino <= $f", ("$f", D(fino)));
            if (daFare.Count > 0)
            {
                using var t = db.BeginTransaction();
                inCorso = t;
                try
                {
                    foreach (var s in daFare) Prepara(s, giorno);
                    t.Commit();
                }
                finally { inCorso = null; }
            }
            daPreparare = null;
        }
    }

    /// <summary>Le volte di una serie fino a quel giorno compreso, da dove era arrivata (e segna fin dove e' arrivata).</summary>
    void Prepara(Serie s, DateOnly fino)
    {
        Genera(s, DateOnly.FromDateTime(s.GeneratoFino), fino);
        var finita = !s.Regola.Completa || s.Fino is DateOnly fine && fine <= fino;
        Esegui("UPDATE ripetizioni SET generato_fino=$g WHERE id=$id", ("$g", finita ? Mai : D(fino.AddDays(1).ToDateTime(TimeOnly.MinValue))), ("$id", s.Id));
    }

    /// <summary>Le volte di una serie tra i due giorni (compresi) che non ci sono ancora; rifarlo non ne fa il doppio (indice
    /// unico per serie e giorno). Un appuntamento da solo che c'e' gia' alla stessa ora con lo stesso nome diventa lui quella
    /// volta (non se ne fanno due).</summary>
    void Genera(Serie s, DateOnly da, DateOnly fino)
    {
        var ultimo = s.Fino is DateOnly f && f < fino ? f : fino;
        if (!s.Regola.Completa || ultimo < da) return;
        var titolo = Testo.Normalizza(s.Titolo);
        var uguali = new Dictionary<string, long>();
        using (var c = Comando("SELECT id,inizio,titolo FROM appuntamenti WHERE serie IS NULL AND cancellato = 0 AND inizio >= $da AND inizio < $a AND substr(inizio, 12) = $ora",
                               ("$da", D(da.ToDateTime(TimeOnly.MinValue))), ("$a", D(ultimo.AddDays(1).ToDateTime(TimeOnly.MinValue))), ("$ora", s.Inizio.ToString("HH:mm:ss"))))
        using (var r = c.ExecuteReader())
            while (r.Read())
                if (Testo.Normalizza(r.GetString(2)) == titolo) uguali.TryAdd(r.GetString(1), r.GetInt64(0));
        using var nuova = Comando(@"INSERT OR IGNORE INTO appuntamenti(titolo,inizio,fine,preavviso,avvisato,confermato,cancellato,fonte,id_esterno,modificato,serie,giorno_serie)
                                    VALUES($t,$i,$f,$p,$zitta,$zitta,0,'locale',NULL,$m,$s,$g)");
        var pi = nuova.Parameters.Add("$i", SqliteType.Text); var pf = nuova.Parameters.Add("$f", SqliteType.Text); var pg = nuova.Parameters.Add("$g", SqliteType.Text);
        // (una serie "senza promemoria": le sue volte nascono gia' avvisate, come l'appuntamento per cui si dice "non mi avvisare")
        nuova.Parameters.AddWithValue("$t", s.Titolo); nuova.Parameters.AddWithValue("$p", Math.Max(0, s.PreavvisoMin)); nuova.Parameters.AddWithValue("$zitta", s.SenzaPromemoria ? 1 : 0);
        nuova.Parameters.AddWithValue("$m", D(DateTime.Now)); nuova.Parameters.AddWithValue("$s", s.Id);
        foreach (var g in s.Volte(da, ultimo))
        {
            var q = s.Quando(g);
            if (uguali.TryGetValue(D(q), out var id))
            {
                if (Esegui("UPDATE OR IGNORE appuntamenti SET serie=$s, giorno_serie=$g WHERE id=$id", ("$s", s.Id), ("$g", G(g)), ("$id", id)) > 0) continue;
            }
            pi.Value = D(q); pf.Value = s.DurataMin is int d ? D(q.AddMinutes(d)) : DBNull.Value; pg.Value = G(g);
            nuova.ExecuteNonQuery();
        }
    }

    List<Serie> LeggiSerie(string where, params (string, object?)[] p)
    {
        var l = new List<Serie>();
        lock (chiave)
        {
            using var c = Comando("SELECT id,titolo,regola,inizio,fino,durata,preavviso,generato_fino,cancellata,modificato FROM ripetizioni WHERE " + where + " ORDER BY id", p);
            using var r = c.ExecuteReader();
            while (r.Read())
                l.Add(new Serie
                {
                    Id = r.GetInt64(0), Titolo = r.GetString(1), Regola = Regola.Leggi(r.GetString(2)) ?? new Regola(Frequenza.Settimana),
                    Inizio = P(r.GetString(3)), Fino = r.IsDBNull(4) ? null : PG(r.GetString(4)), DurataMin = r.IsDBNull(5) ? null : r.GetInt32(5),
                    PreavvisoMin = r.GetInt32(6), GeneratoFino = P(r.GetString(7)), Cancellata = r.GetInt32(8) == 1, Modificato = P(r.GetString(9)),
                });
        }
        return l;
    }

    public Serie? SeriePerId(long id) => LeggiSerie("id = $id", ("$id", id)).FirstOrDefault();
    /// <summary>Le serie non tolte (anche quelle gia' finite).</summary>
    public List<Serie> SerieVive() => LeggiSerie("cancellata = 0");
    /// <summary>La serie di cui l'appuntamento e' una volta, se si ripete ancora da quel giorno in poi (dopo di lui c'e' almeno
    /// un'altra volta): solo allora ha senso chiedere "Solo questo o tutte le volte?".</summary>
    public Serie? SerieDi(Appuntamento a) =>
        a.Serie is long id && a.GiornoSerie is DateOnly g && SeriePerId(id) is { } s && s.Attiva(g.AddDays(1)) ? s : null;
    /// <summary>Le volte gia' preparate di una serie da quel giorno in poi (anche quelle cancellate, se richiesto).</summary>
    public List<Appuntamento> VolteDi(long serie, DateOnly dal, bool ancheCancellate = false) =>
        Leggi("serie = $s AND giorno_serie >= $g" + (ancheCancellate ? "" : " AND cancellato = 0"), ("$s", serie), ("$g", G(dal)));

    /// <summary>La volta di quella serie che secondo la regola cade in quel giorno (dovunque sia stata poi messa), preparata
    /// se manca ancora: solo lei, non tutte quelle prima. Null se quel giorno la serie non cade, o se quella volta e' stata cancellata.</summary>
    public Appuntamento? VoltaDel(long serie, DateOnly giorno)
    {
        lock (chiave)
        {
            Appuntamento? Letta() => Leggi("serie = $s AND giorno_serie = $g", ("$s", serie), ("$g", G(giorno))).FirstOrDefault();
            if (Letta() is { } gia) return gia.Cancellato ? null : gia;
            if (SeriePerId(serie) is not { Cancellata: false } s || !s.Volte(giorno, giorno).Any()) return null;
            Genera(s, giorno, giorno);
            return Letta() is { Cancellato: false } nuova ? nuova : null;
        }
    }

    /// <summary>Scrive la serie (nuova o cambiata). Per una nuova le volte si preparano dalla prima.</summary>
    public Serie SalvaSerie(Serie s)
    {
        s.Modificato = DateTime.Now;
        lock (chiave)
        {
            if (s.Id == 0) s.GeneratoFino = s.Inizio.Date;
            using var c = Comando(s.Id == 0
                ? @"INSERT INTO ripetizioni(titolo,regola,inizio,fino,durata,preavviso,generato_fino,cancellata,modificato)
                    VALUES($t,$r,$i,$f,$d,$p,$g,$x,$m); SELECT last_insert_rowid();"
                : @"UPDATE ripetizioni SET titolo=$t,regola=$r,inizio=$i,fino=$f,durata=$d,preavviso=$p,generato_fino=$g,cancellata=$x,modificato=$m
                    WHERE id=$id; SELECT $id;",
                ("$t", s.Titolo), ("$r", s.Regola.Scritta()), ("$i", D(s.Inizio)), ("$f", s.Fino is DateOnly f ? G(f) : null), ("$d", s.DurataMin),
                ("$p", s.PreavvisoMin), ("$g", D(s.GeneratoFino)), ("$x", s.Cancellata ? 1 : 0), ("$m", D(s.Modificato)), ("$id", s.Id));
            s.Id = (long)c.ExecuteScalar()!;
            daPreparare = null;
        }
        return s;
    }

    /// <summary>Un impegno nuovo che si ripete: scrive la serie, prepara le prime volte e ritorna la prima (null se non ne ha
    /// nessuna: la fine viene prima dell'inizio).</summary>
    public Appuntamento? CreaSerie(Serie s)
    {
        lock (chiave)
        {
            SalvaSerie(s);
            Assicura(s.Inizio.AddDays(GiorniPronti));
            return Leggi("serie = $s AND giorno_serie >= $g AND cancellato = 0", ("$s", s.Id), ("$g", G(s.Primo))).FirstOrDefault();
        }
    }

    /// <summary>La riga e' collegata a un evento di un calendario esterno: non si elimina (si segna cancellata, cosi' la
    /// sincronizzazione la toglie anche di la').</summary>
    bool Collegata(long id, string fonte)
    {
        if (fonte != "locale") return true;
        using var c = Comando("SELECT 1 FROM collegamenti WHERE app_id=$a LIMIT 1", ("$a", id));
        return c.ExecuteScalar() != null;
    }

    /// <summary>"Tutte le volte": la serie finisce il giorno prima di quello, e le volte che stanno in quel giorno o dopo
    /// spariscono (anche quelle spostate una per una; conta il giorno in cui una volta sta ADESSO: "da mercoledì 30 in poi" non
    /// tocca quelle che vengono prima del 30). Le volte prima restano. Ritorna quante ne ha tolte tra quelle gia' preparate.</summary>
    public int CancellaSerieDa(long serie, DateOnly dal)
    {
        lock (chiave)
        {
            if (SeriePerId(serie) is not { } s) return 0;
            int n = 0;
            using var t = db.BeginTransaction();
            inCorso = t;
            try
            {
                foreach (var a in Leggi("serie = $s AND inizio >= $da AND cancellato = 0", ("$s", serie), ("$da", D(dal.ToDateTime(TimeOnly.MinValue)))))
                {
                    if (Collegata(a.Id, a.Fonte)) Esegui("UPDATE appuntamenti SET cancellato=1, modificato=$m WHERE id=$id", ("$m", D(DateTime.Now)), ("$id", a.Id));
                    else Esegui("DELETE FROM appuntamenti WHERE id=$id", ("$id", a.Id));
                    n++;
                }
                bool tutta = dal <= s.Primo;
                var fino = tutta ? s.Primo : dal.AddDays(-1);
                Esegui("UPDATE ripetizioni SET fino=$f, generato_fino=$g, cancellata=$x, modificato=$m WHERE id=$id",
                       ("$f", G(fino)), ("$g", Mai), ("$x", tutta || s.Cancellata ? 1 : 0), ("$m", D(DateTime.Now)), ("$id", serie));
                t.Commit();
            }
            finally { inCorso = null; }
            daPreparare = null;
            return n;
        }
    }

    /// <summary>"Tutti i venerdì" tolti da un impegno che cade in piu' giorni della settimana: da quel giorno in poi la serie non
    /// cade piu' in quei giorni (maschera come <see cref="Regola.GiorniSettimana"/>). Gli altri giorni restano, e le volte di
    /// prima restano com'erano. Ritorna quante volte gia' preparate ha tolto; -1 se non si puo' (la serie non c'e', non e' "ogni settimana",
    /// non cade in quei giorni, o non le resterebbe nessun giorno): allora non cambia niente.</summary>
    public int TogliGiorniSerieDa(long serie, int giorni, DateOnly dal)
    {
        lock (chiave)
        {
            if (SeriePerId(serie) is not { Cancellata: false } s || s.Regola.Ogni != Frequenza.Settimana) return -1;
            int prima = s.Regola.GiorniSettimana & 127, restano = prima & ~giorni;
            if (restano == 0 || restano == prima) return -1;
            var arrivata = s.GeneratoFino;
            int n = 0;
            using var t = db.BeginTransaction();
            inCorso = t;
            try
            {
                // le volte di prima del cambio non ancora preparate: con la regola nuova non si saprebbe piu' quali erano
                if (arrivata.Year < 9000 && DateOnly.FromDateTime(arrivata) < dal) Genera(s, DateOnly.FromDateTime(arrivata), dal.AddDays(-1));
                foreach (var a in Leggi("serie = $s AND giorno_serie >= $g AND cancellato = 0", ("$s", serie), ("$g", G(dal))))
                {
                    if (a.GiornoSerie is not DateOnly g || (giorni & 1 << (int)g.DayOfWeek) == 0) continue;
                    if (Collegata(a.Id, a.Fonte)) Esegui("UPDATE appuntamenti SET cancellato=1, modificato=$m WHERE id=$id", ("$m", D(DateTime.Now)), ("$id", a.Id));
                    else Esegui("DELETE FROM appuntamenti WHERE id=$id", ("$id", a.Id));
                    n++;
                }
                Esegui("UPDATE ripetizioni SET regola=$r, modificato=$m WHERE id=$id",
                       ("$r", (s.Regola with { GiorniSettimana = restano }).Scritta()), ("$m", D(DateTime.Now)), ("$id", serie));
                t.Commit();
            }
            finally { inCorso = null; }
            daPreparare = null;
            return n;
        }
    }

    /// <summary>"Tutte le volte" spostate: da quella volta in poi la serie segue la regola nuova e l'ora nuova (la volta indicata
    /// va a <paramref name="nuovoInizio"/> e diventa la prima). Le volte che vengono prima del giorno in cui lei sta adesso (e
    /// del giorno nuovo) restano com'erano; quelle dopo gia' cancellate o spostate una per una restano come sono state lasciate.
    /// Ritorna la volta indicata, aggiornata.</summary>
    public Appuntamento? SpostaSerieDa(long serie, Appuntamento volta, DateTime nuovoInizio, Regola nuova)
    {
        lock (chiave)
        {
            if (SeriePerId(serie) is not { } s || volta.GiornoSerie == null) return null;
            var vecchiaOra = s.Inizio.TimeOfDay;
            var primo = DateOnly.FromDateTime(nuovoInizio);
            // da che giorno cambia: quello in cui la volta indicata sta ADESSO (per una volta gia' spostata da sola non e' piu' il
            // giorno della regola: le volte che vengono prima di lei restano), o quello nuovo se viene prima
            var dal = DateOnly.FromDateTime(volta.Inizio);
            if (primo < dal) dal = primo;
            var arrivata = s.GeneratoFino;
            using (var t = db.BeginTransaction())
            {
                inCorso = t;
                try
                {
                    // le volte di prima del cambio non ancora preparate: con la regola nuova non si saprebbe piu' quali erano
                    if (arrivata.Year < 9000 && DateOnly.FromDateTime(arrivata) < dal) Genera(s, DateOnly.FromDateTime(arrivata), dal.AddDays(-1));
                    foreach (var a in Leggi("serie = $s AND giorno_serie >= $g AND cancellato = 0 AND id <> $id", ("$s", serie), ("$g", G(dal)), ("$id", volta.Id)))
                    {
                        // spostata "solo questa" (non e' piu' all'ora della regola): resta dov'e' stata messa
                        if (a.GiornoSerie is not DateOnly g || a.Inizio != g.ToDateTime(TimeOnly.MinValue) + vecchiaOra) continue;
                        if (!Collegata(a.Id, a.Fonte)) Esegui("DELETE FROM appuntamenti WHERE id=$id", ("$id", a.Id));
                        else if (nuova.Cade(g, primo))
                            Esegui("UPDATE appuntamenti SET inizio=$i, avvisato=0, confermato=0, modificato=$m WHERE id=$id",
                                   ("$i", D(g.ToDateTime(TimeOnly.MinValue) + nuovoInizio.TimeOfDay)), ("$m", D(DateTime.Now)), ("$id", a.Id));
                        else Esegui("UPDATE appuntamenti SET cancellato=1, modificato=$m WHERE id=$id", ("$m", D(DateTime.Now)), ("$id", a.Id));
                    }
                    // la volta indicata diventa la prima della regola nuova (se quel giorno ce n'era un'altra, lascia il posto)
                    Esegui("DELETE FROM appuntamenti WHERE serie=$s AND giorno_serie=$g AND id<>$id", ("$s", serie), ("$g", G(primo)), ("$id", volta.Id));
                    var fine = volta.Fine is DateTime vf ? nuovoInizio + (vf - volta.Inizio) : (DateTime?)null;
                    Esegui("UPDATE appuntamenti SET inizio=$i, fine=$f, giorno_serie=$g, avvisato=0, confermato=0, modificato=$m WHERE id=$id",
                           ("$i", D(nuovoInizio)), ("$f", fine is DateTime nf ? D(nf) : null), ("$g", G(primo)), ("$m", D(DateTime.Now)), ("$id", volta.Id));
                    Esegui("UPDATE ripetizioni SET regola=$r, inizio=$i, generato_fino=$g, modificato=$m WHERE id=$id",
                           ("$r", nuova.Scritta()), ("$i", D(nuovoInizio)), ("$g", D(nuovoInizio.Date)), ("$m", D(DateTime.Now)), ("$id", serie));
                    t.Commit();
                }
                finally { inCorso = null; }
            }
            daPreparare = null;
            // le volte dopo, con la regola nuova, fin dove erano gia' pronte
            var fin = arrivata.Year >= 9000 ? Adesso().AddYears(AnniPronti) : arrivata.AddDays(-1);
            var minimo = nuovoInizio.AddDays(GiorniPronti);
            Assicura(fin > minimo ? fin : minimo);
            return PerId(volta.Id);
        }
    }

    /// <summary>Il nome nuovo di una serie, da quel giorno in poi (le volte che avevano il nome vecchio).</summary>
    public void RinominaSerie(long serie, DateOnly dal, string titolo)
    {
        lock (chiave)
        {
            if (SeriePerId(serie) is not { } s) return;
            Esegui("UPDATE appuntamenti SET titolo=$n, modificato=$m WHERE serie=$s AND giorno_serie >= $g AND titolo=$v",
                   ("$n", titolo), ("$m", D(DateTime.Now)), ("$s", serie), ("$g", G(dal)), ("$v", s.Titolo));
            Esegui("UPDATE ripetizioni SET titolo=$n, modificato=$m WHERE id=$id", ("$n", titolo), ("$m", D(DateTime.Now)), ("$id", serie));
        }
    }

    /// <summary>Quanto prima avvisare per una serie, da quel giorno in poi (le volte che devono ancora venire). Un numero
    /// negativo = senza promemoria ("non mi avvisare"): quelle volte, e quelle che si prepareranno, non bussano.</summary>
    public void PreavvisoSerie(long serie, DateOnly dal, int minuti, DateTime ora)
    {
        lock (chiave)
        {
            if (SeriePerId(serie) is not { } s) return;
            if (minuti < 0)
                Esegui("UPDATE appuntamenti SET avvisato=1, confermato=1, modificato=$m WHERE serie=$s AND giorno_serie >= $g AND cancellato=0 AND inizio > $ora",
                       ("$m", D(DateTime.Now)), ("$s", serie), ("$g", G(dal)), ("$ora", D(ora)));
            else
                // (se prima era senza promemoria, le volte tornano a bussare)
                Esegui("UPDATE appuntamenti SET preavviso=$p, avvisato=0, confermato=CASE WHEN $era = 1 THEN 0 ELSE confermato END, modificato=$m WHERE serie=$s AND giorno_serie >= $g AND cancellato=0 AND inizio > $ora",
                       ("$p", minuti), ("$era", s.SenzaPromemoria ? 1 : 0), ("$m", D(DateTime.Now)), ("$s", serie), ("$g", G(dal)), ("$ora", D(ora)));
            Esegui("UPDATE ripetizioni SET preavviso=$p, modificato=$m WHERE id=$id", ("$p", minuti < 0 ? -1 : minuti), ("$m", D(DateTime.Now)), ("$id", serie));
        }
    }

    public void Dispose() => db.Dispose();
}
