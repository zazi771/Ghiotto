using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using MimeKit;
using UglyToad.PdfPig;

namespace Ghiotto.Core;

/// <summary>
/// La posta di Thunderbird, in sola lettura. Legge i file mbox del profilo, li mette in un indice
/// (SQLite + FTS5, in un file suo) e risponde a domande come "è arrivato il referto?".
/// Non interpreta niente: trova e riferisce. Gli allegati si estraggono solo quando servono.
/// </summary>
public sealed class Posta : ICercaMail, IDisposable
{
    const int MaxCorpo = 20_000;
    const int MaxPdf = 50_000;
    const long MaxPdfByte = 40L * 1024 * 1024;     // PDF piu' grandi: niente testo, solo il nome
    const int Lotto = 200;                          // messaggi per transazione
    const string F = "yyyy-MM-dd HH:mm:ss";

    readonly SqliteConnection db;
    readonly object chiave = new();
    readonly string cartellaAllegati;
    readonly Func<DateTime> adesso;

    /// <summary>Messaggi e problemi dell'indicizzazione (facoltativo).</summary>
    public Action<string>? Log { get; set; }

    public Posta(string fileIndice, string cartellaAllegati, Func<DateTime>? now = null)
    {
        this.cartellaAllegati = cartellaAllegati;
        adesso = now ?? (() => DateTime.Now);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(fileIndice))!);
        db = new SqliteConnection($"Data Source={fileIndice}");
        db.Open();
        // versione 2: nell'indice anche i destinatari ("la mail che ho mandato a Mario"): l'indice vecchio si rifa' da capo
        if (Versione() < 2)
        {
            Esegui("DROP TABLE IF EXISTS testi; DROP TABLE IF EXISTS messaggi; DROP TABLE IF EXISTS cartelle;");
            Esegui("PRAGMA user_version = 2;");
        }
        Esegui(@"
            PRAGMA journal_mode=WAL;
            CREATE TABLE IF NOT EXISTS messaggi(
                id INTEGER PRIMARY KEY AUTOINCREMENT, msgid TEXT NOT NULL UNIQUE, data TEXT NOT NULL,
                mittente TEXT NOT NULL, oggetto TEXT NOT NULL, allegati TEXT NOT NULL,
                file TEXT NOT NULL, offset INTEGER NOT NULL, estratto TEXT, da TEXT, a TEXT);
            CREATE INDEX IF NOT EXISTS ix_msg_file ON messaggi(file);
            CREATE INDEX IF NOT EXISTS ix_msg_data ON messaggi(data);
            CREATE VIRTUAL TABLE IF NOT EXISTS testi USING fts5(
                oggetto, mittente, corpo, allegati, pdf, tokenize='unicode61 remove_diacritics 2');
            CREATE TABLE IF NOT EXISTS cartelle(
                file TEXT PRIMARY KEY, offset INTEGER NOT NULL, lunghezza INTEGER NOT NULL, mtime INTEGER NOT NULL);");
        // chi manda e a chi, separati (per "Ebay e' il mittente o il destinatario?"): due colonne in piu'. L'indice NON si rifa':
        // per le mail che c'erano gia' restano vuote (NULL) e si riempiono rileggendo le sole intestazioni dal file di Thunderbird
        if (!HaColonna("messaggi", "da")) Esegui("ALTER TABLE messaggi ADD COLUMN da TEXT; ALTER TABLE messaggi ADD COLUMN a TEXT;");
    }

    bool HaColonna(string tabella, string colonna)
    {
        lock (chiave)
        {
            using var c = db.CreateCommand(); c.CommandText = $"PRAGMA table_info({tabella})";
            using var r = c.ExecuteReader();
            while (r.Read()) if (string.Equals(r.GetString(1), colonna, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ profilo

    /// <summary>
    /// Cerca il profilo di Thunderbird: %APPDATA%\Thunderbird\profiles.ini (su Linux anche ~/.thunderbird).
    /// Preferisce il profilo della sezione [Install...], poi quello con Default=1, poi il primo. null se non c'e'.
    /// </summary>
    public static string? TrovaProfiloThunderbird()
    {
        var basi = new List<string>
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Thunderbird"),
        };
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(home)) basi.Add(Path.Combine(home, ".thunderbird"));
        foreach (var b in basi)
        {
            var p = TrovaProfiloThunderbird(b);
            if (p != null) return p;
        }
        return null;
    }

    /// <summary>Come sopra, ma nella cartella di Thunderbird indicata (quella che contiene profiles.ini).</summary>
    public static string? TrovaProfiloThunderbird(string cartellaThunderbird)
    {
        try
        {
            var ini = Path.Combine(cartellaThunderbird, "profiles.ini");
            if (!File.Exists(ini)) return null;
            var sezioni = new List<(string Nome, Dictionary<string, string> Valori)>();
            foreach (var riga0 in File.ReadAllLines(ini))
            {
                var riga = riga0.Trim();
                if (riga.Length == 0 || riga[0] == ';' || riga[0] == '#') continue;
                if (riga.StartsWith('[') && riga.EndsWith(']')) { sezioni.Add((riga[1..^1], new(StringComparer.OrdinalIgnoreCase))); continue; }
                var i = riga.IndexOf('=');
                if (i > 0 && sezioni.Count > 0) sezioni[^1].Valori[riga[..i].Trim()] = riga[(i + 1)..].Trim();
            }

            string? Risolvi(string percorso, bool relativo)
            {
                percorso = percorso.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
                var d = relativo ? Path.Combine(cartellaThunderbird, percorso) : percorso;
                return Directory.Exists(d) ? Path.GetFullPath(d) : null;
            }

            var profili = sezioni.Where(s => s.Nome.StartsWith("Profile", StringComparison.OrdinalIgnoreCase) && s.Valori.ContainsKey("Path")).ToList();

            // 1. sezione [InstallXXXX] Default=Profiles/xxx.default-release (Thunderbird 68+)
            foreach (var s in sezioni.Where(s => s.Nome.StartsWith("Install", StringComparison.OrdinalIgnoreCase)))
                if (s.Valori.TryGetValue("Default", out var p) && Risolvi(p, !Path.IsPathRooted(p)) is string r) return r;
            // 2. [ProfileN] con Default=1
            foreach (var s in profili.Where(s => s.Valori.GetValueOrDefault("Default") == "1"))
                if (Risolvi(s.Valori["Path"], s.Valori.GetValueOrDefault("IsRelative", "1") != "0") is string r) return r;
            // 3. il primo che esiste
            foreach (var s in profili)
                if (Risolvi(s.Valori["Path"], s.Valori.GetValueOrDefault("IsRelative", "1") != "0") is string r) return r;
        }
        catch { }
        return null;
    }

    // ------------------------------------------------------------------ indicizzazione

    static readonly string[] CartelleDaSaltare =
    {
        "trash", "junk", "spam", "cestino", "indesiderata", "posta indesiderata", "deleted items", "deleted messages",
        "elementi eliminati", "posta eliminata", "bin", "bulk mail",
    };

    static bool DaSaltare(string profilo, string file)
    {
        var rel = Path.GetRelativePath(profilo, file);
        foreach (var pezzo0 in rel.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        {
            var pezzo = pezzo0.EndsWith(".sbd", StringComparison.OrdinalIgnoreCase) ? pezzo0[..^4] : pezzo0;
            pezzo = pezzo.Trim().ToLowerInvariant();
            if (CartelleDaSaltare.Contains(pezzo)) return true;
        }
        return false;
    }

    static bool InizioMbox(string file)
    {
        try
        {
            using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            Span<byte> b = stackalloc byte[5];
            return s.Read(b) == 5 && b.SequenceEqual("From "u8);
        }
        catch { return false; }
    }

    /// <summary>I file mbox del profilo (Mail/ e ImapMail/), senza cestino e spam.</summary>
    public static List<string> FileMbox(string profilo)
    {
        var l = new List<string>();
        foreach (var sotto in new[] { "Mail", "ImapMail" })
        {
            var radice = Path.Combine(profilo, sotto);
            if (!Directory.Exists(radice)) continue;
            IEnumerable<string> tutti;
            try { tutti = Directory.EnumerateFiles(radice, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }); }
            catch { continue; }
            foreach (var f in tutti)
            {
                var ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext is ".msf" or ".dat" or ".json" or ".html" or ".htm" or ".sqlite" or ".mozlz4" or ".bak" or ".tmp") continue;
                if (DaSaltare(profilo, f)) continue;
                if (File.Exists(f + ".msf") || InizioMbox(f)) l.Add(f);
            }
        }
        l.Sort(StringComparer.Ordinal);
        return l;
    }

    sealed record StatoFile(long Offset, long Lunghezza, long Mtime);

    StatoFile? LeggiStato(string file)
    {
        lock (chiave)
        {
            using var c = db.CreateCommand();
            c.CommandText = "SELECT offset,lunghezza,mtime FROM cartelle WHERE file=$f"; c.Parameters.AddWithValue("$f", file);
            using var r = c.ExecuteReader();
            return r.Read() ? new StatoFile(r.GetInt64(0), r.GetInt64(1), r.GetInt64(2)) : null;
        }
    }

    /// <summary>Persone: mittente e destinatari (nomi e indirizzi), solo per la ricerca.</summary>
    sealed record Pronto(string MsgId, DateTime Data, string Mittente, string Oggetto, string Corpo, List<string> Allegati, string Pdf, long Offset, string Persone = "",
                         string Da = "", string A = "");

    /// <summary>
    /// Indicizza (o aggiorna) la posta del profilo. Legge solo i byte nuovi di ogni mbox;
    /// se un file si e' accorciato (Thunderbird lo ha compattato) lo rilegge da capo. Restituisce i messaggi aggiunti.
    /// </summary>
    public int Indicizza(string profilo, CancellationToken ct = default)
    {
        if (!Monitor.TryEnter(indicizzando)) return 0;      // ce n'e' gia' una in corso
        try { return IndicizzaTutto(profilo, ct); }
        finally { Monitor.Exit(indicizzando); }
    }

    readonly object indicizzando = new();

    int IndicizzaTutto(string profilo, CancellationToken ct)
    {
        var file = FileMbox(profilo);
        int aggiunti = 0;

        // file spariti (cartelle cancellate): via dall'indice
        var presenti = new HashSet<string>(file.Select(f => Path.GetFullPath(f)));
        var noti = new List<string>();
        lock (chiave)
        {
            using var c = db.CreateCommand(); c.CommandText = "SELECT file FROM cartelle";
            using var r = c.ExecuteReader(); while (r.Read()) noti.Add(r.GetString(0));
        }
        var radice = Path.GetFullPath(profilo);
        foreach (var n in noti.Where(n => n.StartsWith(radice, StringComparison.Ordinal) && !presenti.Contains(n)))
            DimenticaFile(n, true);

        foreach (var f0 in file)
        {
            ct.ThrowIfCancellationRequested();
            var f = Path.GetFullPath(f0);
            try { aggiunti += IndicizzaFile(f, ct); }
            catch (OperationCanceledException) { throw; }
            catch (Exception e) { Log?.Invoke($"Posta: non riesco a leggere {f}: {e.Message}"); }
        }
        try { RiempiPersone(ct); }
        catch (OperationCanceledException) { throw; }
        catch (Exception e) { Log?.Invoke("Posta: chi manda e a chi: " + e.GetType().Name); }
        return aggiunti;
    }

    // ------------------------------------------------------------------ chi manda e a chi
    /// <summary>Chi manda (nomi e indirizzi) e a chi (destinatari e in copia), come stanno nel messaggio.</summary>
    static (string Da, string A) Persone(MimeMessage m)
    {
        static string Nomi(IEnumerable<MailboxAddress> chi) =>
            string.Join(" ", chi.SelectMany(x => new[] { x.Name ?? "", x.Address ?? "" }).Where(x => x.Length > 0));
        return (Nomi(m.From.Mailboxes), Nomi(m.To.Mailboxes.Concat(m.Cc.Mailboxes)));
    }

    /// <summary>Le sole intestazioni del messaggio che comincia in quel punto del file (senza la riga "From " che separa i
    /// messaggi): per sapere chi manda e a chi non serve leggere tutta la mail con gli allegati.</summary>
    static byte[]? Intestazioni(FileStream fs, long offset)
    {
        if (offset < 0 || offset >= fs.Length) return null;
        fs.Seek(offset, SeekOrigin.Begin);
        var buf = new byte[1 << 13];
        int n = 0, fine = -1;
        while (fine < 0 && n < (1 << 19))
        {
            if (n == buf.Length) Array.Resize(ref buf, buf.Length * 2);
            int letti = fs.Read(buf, n, buf.Length - n);
            if (letti <= 0) break;
            int da = Math.Max(0, n - 2);
            n += letti;
            for (int i = da; i + 1 < n; i++)
                if (buf[i] == '\n' && (buf[i + 1] == '\n' || buf[i + 1] == '\r' && i + 2 < n && buf[i + 2] == '\n')) { fine = i + 1; break; }
        }
        if (fine < 0) fine = n;
        int inizio = 0;
        while (inizio < fine && (buf[inizio] == '\r' || buf[inizio] == '\n')) inizio++;
        if (fine - inizio >= 5 && buf.AsSpan(inizio, 5).SequenceEqual("From "u8))
        {
            while (inizio < fine && buf[inizio] != '\n') inizio++;
            inizio++;
        }
        return inizio >= fine ? null : buf.AsSpan(inizio, fine - inizio).ToArray();
    }

    /// <summary>Chi manda e a chi, riletti dal file di Thunderbird (in sola lettura). Null se li' non c'e' piu' quel messaggio
    /// (file sparito o compattato: ci pensa il prossimo giro dell'indice).</summary>
    static (string Da, string A)? LeggiPersone(FileStream fs, long offset, string msgid)
    {
        try
        {
            var testa = Intestazioni(fs, offset);
            if (testa == null) return null;
            using var ms = new MemoryStream(testa);
            using var m = MimeMessage.Load(ms);
            if (!msgid.StartsWith("senza-id:") && (m.MessageId ?? "").Trim() != msgid) return null;
            return Persone(m);
        }
        catch { return null; }
    }

    sealed record SenzaPersone(long Id, string File, long Offset, string MsgId, string Mittente);

    /// <summary>Legge dai file chi manda e a chi per quelle mail e lo mette da parte nell'indice. Quelle che non si riescono a
    /// rileggere restano con il solo nome di chi manda (e nessun destinatario).</summary>
    Dictionary<long, (string Da, string A)> LeggiESalvaPersone(IReadOnlyList<SenzaPersone> mail, CancellationToken ct = default)
    {
        var lette = new Dictionary<long, (string Da, string A)>();
        foreach (var perFile in mail.GroupBy(x => x.File))
        {
            FileStream? fs = null;
            try
            {
                try { if (File.Exists(perFile.Key)) fs = new FileStream(perFile.Key, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 14); }
                catch { fs = null; }
                foreach (var x in perFile.OrderBy(x => x.Offset))
                {
                    if (ct.IsCancellationRequested) break;
                    var p = fs == null ? null : LeggiPersone(fs, x.Offset, x.MsgId);
                    lette[x.Id] = p is { } ok ? (ok.Da.Length > 0 ? ok.Da : x.Mittente, ok.A) : (x.Mittente, "");
                }
            }
            finally { fs?.Dispose(); }
        }
        if (lette.Count > 0)
            lock (chiave)
            {
                using var t = db.BeginTransaction();
                using var c = db.CreateCommand(); c.Transaction = t;
                c.CommandText = "UPDATE messaggi SET da=$d, a=$a WHERE id=$id";
                var pd = c.Parameters.Add("$d", SqliteType.Text); var pa = c.Parameters.Add("$a", SqliteType.Text); var pi = c.Parameters.Add("$id", SqliteType.Integer);
                foreach (var (id, chi) in lette) { pd.Value = chi.Da; pa.Value = chi.A; pi.Value = id; c.ExecuteNonQuery(); }
                t.Commit();
            }
        return lette;
    }

    /// <summary>Dopo l'indice: per le mail messe nell'indice prima che sapesse distinguere chi manda da chi riceve, lo legge
    /// adesso (un po' alla volta, solo le intestazioni).</summary>
    void RiempiPersone(CancellationToken ct)
    {
        int fatte = 0;
        while (!ct.IsCancellationRequested)
        {
            var lotto = new List<SenzaPersone>();
            lock (chiave)
            {
                using var c = db.CreateCommand();
                c.CommandText = "SELECT id,file,offset,msgid,mittente FROM messaggi WHERE da IS NULL ORDER BY file, offset LIMIT 500";
                using var r = c.ExecuteReader();
                while (r.Read()) lotto.Add(new(r.GetInt64(0), r.GetString(1), r.GetInt64(2), r.GetString(3), r.GetString(4)));
            }
            if (lotto.Count == 0) break;
            fatte += LeggiESalvaPersone(lotto, ct).Count;
            ct.ThrowIfCancellationRequested();
        }
        if (fatte > 0) Log?.Invoke($"Posta: letto chi manda e a chi per {fatte} mail che c'erano gia'");
    }

    static string[] ParolePersona(string? nome) =>
        Regex.Split(Testo.Normalizza(nome ?? ""), @"[^a-z0-9]+").Where(w => w.Length > 0).Distinct().ToArray();

    /// <summary>Ogni parola del nome e' l'inizio di una parola di quel campo ("ebay" in "eBay ebay@ebay.it", "ross" in "Mario Rossi").</summary>
    static bool HaIlNome(string campo, string[] nome)
    {
        var w = Regex.Split(Testo.Normalizza(campo), @"[^a-z0-9]+");
        return nome.All(p => w.Any(x => x.StartsWith(p, StringComparison.Ordinal)));
    }

    /// <summary>Questa posta sa distinguere chi manda da chi riceve.</summary>
    public bool DistingueLePersone => true;

    /// <summary>Per restringere il campo quando si sa chi e' chi: le mail (con TUTTE le parole, nel periodo) mandate DA quel
    /// mittente e/o A quel destinatario (null = non conta), le piu' recenti prima.</summary>
    public IReadOnlyList<MailTrovata> CercaPersone(string parole, string? mittente, string? destinatario, int max = 40, DateTime? da = null, DateTime? a = null)
    {
        var pm = ParolePersona(mittente); var pd = ParolePersona(destinatario);
        if (pm.Length == 0 && pd.Length == 0) return CercaTutte(parole, max, da, a);
        // nell'indice per la ricerca chi manda e chi riceve stanno insieme in una colonna: prima le mail che hanno quei nomi li',
        // poi per ognuna si guarda chi e' chi
        var pezzi = pm.Concat(pd).Distinct().Select(w => $"{{mittente}} : \"{w}\"*").ToList();
        var altre = Parole(parole);
        if (altre.Count > 0) pezzi.Add("(" + Query(altre, true) + ")");
        string filtro = (da != null ? " AND m.data >= $da" : "") + (a != null ? " AND m.data < $a" : "");
        var righe = new List<(Riga R, string MsgId, string? Da, string? A)>();
        try
        {
            lock (chiave)
            {
                using var c = db.CreateCommand();
                c.CommandText = $@"SELECT m.id,m.data,m.mittente,m.oggetto,m.allegati,m.file,m.offset,m.estratto,m.msgid,m.da,m.a
                                   FROM testi JOIN messaggi m ON m.id = testi.rowid
                                   WHERE testi MATCH $q{filtro} ORDER BY m.data DESC";
                c.Parameters.AddWithValue("$q", string.Join(" AND ", pezzi));
                if (da != null) c.Parameters.AddWithValue("$da", da.Value.ToString(F));
                if (a != null) c.Parameters.AddWithValue("$a", a.Value.ToString(F));
                using var r = c.ExecuteReader();
                while (r.Read()) righe.Add((LeggiRiga(r), r.GetString(8), r.IsDBNull(9) ? null : r.GetString(9), r.IsDBNull(10) ? null : r.GetString(10)));
            }
        }
        catch (SqliteException e) { Log?.Invoke("Posta: ricerca per persona non valida: " + e.Message); return Array.Empty<MailTrovata>(); }
        // quelle messe nell'indice prima (senza chi manda e a chi): si leggono adesso dal file, e restano
        var senza = righe.Where(x => x.Da == null).Select(x => new SenzaPersone(x.R.Id, x.R.File, x.R.Offset, x.MsgId, x.R.Mittente)).ToList();
        var lette = senza.Count > 0 ? LeggiESalvaPersone(senza) : new();
        var trovate = new List<Riga>();
        foreach (var x in righe)
        {
            var (chiDa, chiA) = x.Da != null ? (x.Da, x.A ?? "") : lette.TryGetValue(x.R.Id, out var l) ? l : (x.R.Mittente, "");
            if (pm.Length > 0 && !HaIlNome(chiDa, pm) || pd.Length > 0 && !HaIlNome(chiA, pd)) continue;
            trovate.Add(x.R);
            if (trovate.Count >= max) break;
        }
        return DaRighe(trovate, leggera: true);
    }

    void DimenticaFile(string file, bool ancheStato)
    {
        lock (chiave)
        {
            using var t = db.BeginTransaction();
            using var c = db.CreateCommand(); c.Transaction = t;
            c.CommandText = @"DELETE FROM testi WHERE rowid IN (SELECT id FROM messaggi WHERE file=$f);
                              DELETE FROM messaggi WHERE file=$f;" + (ancheStato ? " DELETE FROM cartelle WHERE file=$f;" : "");
            c.Parameters.AddWithValue("$f", file);
            c.ExecuteNonQuery();
            t.Commit();
        }
    }

    int IndicizzaFile(string file, CancellationToken ct)
    {
        var info = new FileInfo(file);
        if (!info.Exists) return 0;
        long lunghezza = info.Length, mtime = info.LastWriteTimeUtc.Ticks;
        var stato = LeggiStato(file);
        if (stato != null && stato.Lunghezza == lunghezza && stato.Mtime == mtime && stato.Offset >= lunghezza) return 0;

        using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
        long inizio = 0;
        if (stato != null)
        {
            inizio = stato.Offset;
            // file piu' corto, o al punto salvato non comincia un messaggio: compattato, si rifa' tutto
            if (lunghezza < stato.Offset || (inizio > 0 && inizio < lunghezza && !IniziaConFrom(fs, inizio)))
            {
                Log?.Invoke($"Posta: {Path.GetFileName(file)} e' cambiato, lo rileggo da capo");
                DimenticaFile(file, false);
                inizio = 0;
            }
        }
        if (inizio >= lunghezza) { SalvaStato(file, lunghezza, lunghezza, mtime, new()); return 0; }

        fs.Seek(inizio, SeekOrigin.Begin);
        var parser = new MimeParser(fs, MimeFormat.Mbox, MimeContentStorage.Memory);
        var limite = adesso().AddYears(-15);
        var lotto = new List<Pronto>();
        int aggiunti = 0;
        long fatto = inizio;         // fine dell'ultimo messaggio letto e messo nel lotto: da qui si riprende

        while (!parser.IsEndOfStream)
        {
            if (ct.IsCancellationRequested) break;
            MimeMessage msg;
            long offset;
            try
            {
                msg = parser.ParseMessage(ct);
                offset = parser.MboxMarkerOffset;
            }
            catch (OperationCanceledException) { break; }
            catch (FormatException e)
            {
                // probabilmente fine file o mbox rovinato: ci fermiamo qui per questo file
                Log?.Invoke($"Posta: {Path.GetFileName(file)} rovinato a {parser.Position}: {e.Message}");
                break;
            }
            catch (Exception e) { Log?.Invoke($"Posta: errore in {Path.GetFileName(file)}: {e.Message}"); break; }

            if (lotto.Count >= Lotto)
            {
                aggiunti += SalvaLotto(file, lotto, offset, lunghezza, mtime);
                lotto.Clear();
            }
            try
            {
                var p = Prepara(msg, offset, limite, file);
                if (p != null) lotto.Add(p);
            }
            catch (Exception e) { Log?.Invoke($"Posta: messaggio saltato ({e.Message})"); }
            finally { msg.Dispose(); }
            fatto = parser.Position;
        }

        long fine = ct.IsCancellationRequested ? fatto : Math.Max(parser.Position, inizio);
        aggiunti += SalvaLotto(file, lotto, fine, ct.IsCancellationRequested ? -1 : lunghezza, mtime);
        ct.ThrowIfCancellationRequested();
        return aggiunti;
    }

    static bool IniziaConFrom(FileStream fs, long offset)
    {
        fs.Seek(offset, SeekOrigin.Begin);
        Span<byte> b = stackalloc byte[7];
        var n = fs.ReadAtLeast(b, 7, false);
        var v = b[..n];
        // al punto salvato deve cominciare un messaggio (al massimo dopo un a capo)
        var ok = v.StartsWith("From "u8) || v.StartsWith("\nFrom "u8) || v.StartsWith("\r\nFrom "u8);
        fs.Seek(0, SeekOrigin.Begin);
        return ok;
    }

    void SalvaStato(string file, long offset, long lunghezza, long mtime, List<Pronto> lotto) =>
        SalvaLotto(file, lotto, offset, lunghezza, mtime);

    int SalvaLotto(string file, List<Pronto> lotto, long offset, long lunghezza, long mtime)
    {
        int n = 0;
        lock (chiave)
        {
            using var t = db.BeginTransaction();
            foreach (var p in lotto)
            {
                using var c = db.CreateCommand(); c.Transaction = t;
                c.CommandText = @"INSERT OR IGNORE INTO messaggi(msgid,data,mittente,oggetto,allegati,file,offset,da,a)
                                  VALUES($id,$d,$m,$o,$a,$f,$off,$chida,$chia)";
                c.Parameters.AddWithValue("$chida", p.Da.Length > 0 ? p.Da : p.Mittente); c.Parameters.AddWithValue("$chia", p.A);
                c.Parameters.AddWithValue("$id", p.MsgId); c.Parameters.AddWithValue("$d", p.Data.ToString(F));
                c.Parameters.AddWithValue("$m", p.Mittente); c.Parameters.AddWithValue("$o", p.Oggetto);
                c.Parameters.AddWithValue("$a", string.Join("\n", p.Allegati)); c.Parameters.AddWithValue("$f", file);
                c.Parameters.AddWithValue("$off", p.Offset);
                if (c.ExecuteNonQuery() == 0) continue;           // gia' presente (stesso Message-ID)
                using var c2 = db.CreateCommand(); c2.Transaction = t;
                c2.CommandText = "INSERT INTO testi(rowid,oggetto,mittente,corpo,allegati,pdf) VALUES(last_insert_rowid(),$o,$m,$c,$a,$p)";
                c2.Parameters.AddWithValue("$o", p.Oggetto); c2.Parameters.AddWithValue("$m", p.Persone.Length > 0 ? p.Persone : p.Mittente);
                c2.Parameters.AddWithValue("$c", p.Corpo); c2.Parameters.AddWithValue("$a", string.Join(" ", p.Allegati));
                c2.Parameters.AddWithValue("$p", p.Pdf);
                c2.ExecuteNonQuery();
                n++;
            }
            using (var c = db.CreateCommand())
            {
                c.Transaction = t;
                // lunghezza -1: interrotto a meta', la prossima volta si riprende da offset
                c.CommandText = @"INSERT INTO cartelle(file,offset,lunghezza,mtime) VALUES($f,$o,$l,$m)
                                  ON CONFLICT(file) DO UPDATE SET offset=$o, lunghezza=$l, mtime=$m";
                c.Parameters.AddWithValue("$f", file); c.Parameters.AddWithValue("$o", offset);
                c.Parameters.AddWithValue("$l", lunghezza); c.Parameters.AddWithValue("$m", mtime);
                c.ExecuteNonQuery();
            }
            t.Commit();
        }
        return n;
    }

    Pronto? Prepara(MimeMessage m, long offset, DateTime limite, string file)
    {
        var mittente = m.From.Mailboxes.FirstOrDefault() is MailboxAddress mb
            ? (string.IsNullOrWhiteSpace(mb.Name) ? mb.Address : mb.Name.Trim())
            : (m.From.FirstOrDefault()?.ToString() ?? "");
        var oggetto = (m.Subject ?? "").Trim();
        // "messaggio" vuoto (riga "From " non protetta dentro un altro messaggio): niente intestazioni utili
        if (mittente.Length == 0 && oggetto.Length == 0 && string.IsNullOrEmpty(m.MessageId)) return null;

        DateTime data = m.Date != DateTimeOffset.MinValue ? m.Date.LocalDateTime : DataDaMarcatore(file);
        if (data < limite) return null;

        var corpo = "";
        try { corpo = m.TextBody ?? ""; } catch { }
        if (string.IsNullOrWhiteSpace(corpo))
            try { corpo = m.HtmlBody is string h ? DaHtml(h) : ""; } catch { }
        corpo = Regex.Replace(corpo, @"[ \t\r\f\v]+", " ");
        corpo = Regex.Replace(corpo, @"\n\s*\n+", "\n");
        if (corpo.Length > MaxCorpo) corpo = corpo[..MaxCorpo];

        var allegati = new List<string>();
        var pdf = new StringBuilder();
        foreach (var part in Allegati(m))
        {
            var nome = NomeAllegato(part);
            allegati.Add(nome);
            if (pdf.Length < MaxPdf && EPdf(part, nome))
            {
                var t = TestoPdf(part);
                if (t.Length > 0) pdf.Append(t).Append('\n');
            }
        }
        var testoPdf = pdf.Length > MaxPdf ? pdf.ToString(0, MaxPdf) : pdf.ToString();

        var id = string.IsNullOrWhiteSpace(m.MessageId)
            ? "senza-id:" + Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes($"{mittente}|{oggetto}|{data:O}|{corpo.Length}")))
            : m.MessageId.Trim();
        // per la ricerca: chi l'ha mandata e a chi (nomi e indirizzi)
        var persone = string.Join(" ", m.From.Mailboxes.Concat(m.To.Mailboxes).Concat(m.Cc.Mailboxes)
            .SelectMany(x => new[] { x.Name ?? "", x.Address ?? "" }).Where(x => x.Length > 0));
        if (persone.Length == 0) persone = mittente;
        var (chiDa, chiA) = Persone(m);
        return new Pronto(id, data, mittente, oggetto, corpo, allegati, testoPdf, offset, persone, chiDa, chiA);
    }

    DateTime DataDaMarcatore(string file)
    {
        try { return File.GetLastWriteTime(file); } catch { return adesso(); }
    }

    /// <summary>Le parti che sono allegati veri (non il testo della mail, non le immagini dentro l'HTML).</summary>
    static IEnumerable<MimePart> Allegati(MimeMessage m)
    {
        foreach (var e in m.BodyParts)
        {
            if (e is not MimePart p) continue;
            var nome = p.FileName;
            if (p.IsAttachment) { yield return p; continue; }
            if (string.IsNullOrEmpty(nome)) continue;
            if (p is TextPart && p.ContentDisposition == null) continue;
            if (!string.IsNullOrEmpty(p.ContentId) && p.ContentType.MediaType.Equals("image", StringComparison.OrdinalIgnoreCase)) continue;
            yield return p;
        }
    }

    static string NomeAllegato(MimePart p)
    {
        var n = p.FileName;
        if (string.IsNullOrWhiteSpace(n)) n = "allegato" + (p.ContentType.MimeType.Equals("application/pdf", StringComparison.OrdinalIgnoreCase) ? ".pdf" : "");
        return n.Trim();
    }

    static bool EPdf(MimePart p, string nome) =>
        p.ContentType.MimeType.Equals("application/pdf", StringComparison.OrdinalIgnoreCase)
        || nome.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);

    static string TestoPdf(MimePart p)
    {
        try
        {
            if (p.Content == null) return "";
            using var ms = new MemoryStream();
            p.Content.DecodeTo(ms);
            if (ms.Length == 0 || ms.Length > MaxPdfByte) return "";
            using var doc = PdfDocument.Open(ms.ToArray());
            var sb = new StringBuilder();
            foreach (var pagina in doc.GetPages())
            {
                foreach (var w in pagina.GetWords()) { sb.Append(w.Text).Append(' '); }
                sb.Append('\n');
                if (sb.Length >= MaxPdf) break;
            }
            return sb.Length > MaxPdf ? sb.ToString(0, MaxPdf) : sb.ToString();
        }
        catch { return ""; }   // PDF protetto, rovinato, scansione senza testo...
    }

    /// <summary>HTML -> testo semplice (alla buona, ma basta per cercare).</summary>
    internal static string DaHtml(string html)
    {
        var s = Regex.Replace(html, @"<(script|style|head)\b[^>]*>.*?</\1\s*>", " ", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"<!--.*?-->", " ", RegexOptions.Singleline);
        s = Regex.Replace(s, @"<\s*(br|/p|/div|/tr|/li|/h\d)\b[^>]*>", "\n", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"<[^>]+>", " ");
        s = WebUtility.HtmlDecode(s).Replace(' ', ' ');
        s = Regex.Replace(s, @"[ \t\r]+", " ");
        s = Regex.Replace(s, @"\s*\n\s*", "\n");
        return s.Trim();
    }

    // ------------------------------------------------------------------ ricerca

    static readonly HashSet<string> Vuote = new(StringComparer.Ordinal)
    {
        // articoli, preposizioni, pronomi, ausiliari
        "il", "lo", "la", "i", "gli", "le", "un", "uno", "una", "di", "da", "del", "dello", "della", "dei", "degli", "delle",
        "dal", "dallo", "dalla", "dai", "dagli", "dalle", "a", "al", "allo", "alla", "ai", "agli", "alle", "in", "nel", "nello",
        "nella", "nei", "negli", "nelle", "su", "sul", "sulla", "sui", "sulle", "per", "con", "tra", "fra", "e", "ed", "o", "od",
        "che", "chi", "cosa", "come", "quando", "dove", "se", "non", "si", "no", "mi", "ti", "ci", "vi", "me", "te", "ce", "ne",
        "lui", "lei", "loro", "io", "tu", "noi", "voi", "mio", "mia", "miei", "mie", "tuo", "tua", "suo", "sua", "suoi", "sue",
        "questo", "questa", "quello", "quella", "qualche", "qualcosa", "qualcuno", "nessuno", "niente", "nulla", "gia", "ancora",
        "anche", "ma", "pero", "poi", "proprio", "per caso", "caso", "forse", "oggi", "ieri", "stamattina", "adesso", "ora",
        "e'", "c'e", "ce", "sono", "sei", "siamo", "siete", "era", "ho", "hai", "ha", "abbiamo", "avete", "hanno", "avuto", "stato",
        "stata", "essere", "avere",
        // verbi tipici della domanda
        "arrivato", "arrivata", "arrivati", "arrivate", "arriva", "arrivano", "arrivare", "giunto", "giunta",
        "mandato", "mandata", "mandati", "mandate", "manda", "inviato", "inviata", "inviati", "spedito", "spedita", "spediti",
        "scritto", "scritta", "ricevuto", "ricevuta", "ricevuti", "trovato", "trovata", "trovi", "trova", "cerca", "cercami",
        "guarda", "controlla", "vedi", "dimmi", "sai", "sapere", "fammi", "leggi", "leggimi", "c", "e-mail",
        // la posta stessa
        "mail", "email", "mails", "posta", "messaggio", "messaggi", "lettera", "lettere", "nuova", "nuove", "nuovo", "nuovi",
        "elettronica", "casella", "allegato", "allegati",
        // domande di seguito ("ce ne sono altre?", "non contengono la parola...")
        "altre", "altri", "altra", "altro", "parola", "parole", "contengono", "contiene", "solo", "soltanto", "piu",
    };

    /// <summary>Le parole che contano nella domanda (normalizzate, senza parole vuote).</summary>
    internal static List<string> Parole(string domanda)
    {
        var l = new List<string>();
        // "la parola ricevuta": tra virgolette vale sempre, anche se di solito e' una parola vuota
        foreach (Match q in Regex.Matches(domanda, "\"([^\"]+)\""))
            foreach (var w in Regex.Replace(Testo.Normalizza(q.Groups[1].Value), @"[^a-z0-9]+", " ").Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (w.Length > 1 && !l.Contains(w)) l.Add(w);
        var s = Testo.Normalizza(domanda);
        s = Regex.Replace(s, @"[^a-z0-9]+", " ");
        // una lettera sola e basta ("j", scritta col tasto Email acceso): e' l'inizio della parola da cercare. Dentro una frase
        // le lettere da sole restano fuori, come prima
        if (l.Count == 0 && s.Trim() is { Length: 1 } sola) { l.Add(sola); return l; }
        foreach (var w in s.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            if (!Vuote.Contains(w) && w.Length > 1 && !l.Contains(w)) l.Add(w);
        return l;
    }

    /// <summary>Radice grossolana: "referto"/"referti" -> "refert", "analisi" -> "analis".</summary>
    internal static string Radice(string w)
    {
        if (w.Length >= 5 && "aeio".Contains(w[^1])) w = w[..^1];
        if (w.Length >= 7 && (w.EndsWith("zion") || w.EndsWith("sion"))) w = w[..^1];   // "prenotazione" -> "prenotazio"
        return w;
    }

    /// <summary>
    /// Espressione FTS5: ogni parola diventa (radice* OR parola*). Con tutte=true le parole sono in AND.
    /// "referto" -> ("refert"* OR "referto"*).
    /// </summary>
    internal static string Query(IReadOnlyList<string> parole, bool tutte)
    {
        var gruppi = parole.Select(w =>
        {
            // una lettera sola: solo chi scrive e l'oggetto (nel testo di ogni mail c'e' una parola che comincia cosi')
            if (w.Length == 1) return $"{{oggetto mittente}} : \"{w}\"*";
            var r = Radice(w);
            return r == w ? $"\"{w}\"*" : $"(\"{r}\"* OR \"{w}\"*)";
        });
        return string.Join(tutte ? " AND " : " OR ", gruppi);
    }

    sealed record Riga(long Id, DateTime Data, string Mittente, string Oggetto, string Allegati, string File, long Offset, string? Estratto);

    public IReadOnlyList<MailTrovata> CercaOvunque(string domanda, int max = 40, DateTime? da = null, DateTime? a = null)
        => Cerca(domanda, max, da, a, ovunque: true);

    public IReadOnlyList<MailTrovata> Cerca(string domanda, int max = 5, DateTime? da = null, DateTime? a = null) => Cerca(domanda, max, da, a, false);
    public IReadOnlyList<MailTrovata> CercaTutte(string domanda, int max = 40, DateTime? da = null, DateTime? a = null) => Cerca(domanda, max, da, a, true, tutte: true);
    /// <summary>Per l'elenco mentre si scrive: come Cerca, ma l'allegato della prima mail non si estrae finche' non ci si clicca.</summary>
    public IReadOnlyList<MailTrovata> CercaMentreScrive(string domanda, int max = 40, DateTime? da = null, DateTime? a = null) => Cerca(domanda, max, da, a, false, leggera: true);

    IReadOnlyList<MailTrovata> Cerca(string domanda, int max, DateTime? da, DateTime? a, bool ovunque, bool tutte = false, bool leggera = false)
    {
        var parole = Parole(domanda);
        List<Riga> righe;
        string filtro = (da != null ? " AND m.data >= $da" : "") + (a != null ? " AND m.data < $a" : "");
        if (parole.Count == 0)
            righe = Leggi($"SELECT m.id,m.data,m.mittente,m.oggetto,m.allegati,m.file,m.offset,m.estratto FROM messaggi m WHERE 1=1{filtro} ORDER BY m.data DESC LIMIT $n", null, max, da, a);
        else
        {
            // prima: tutte le parole presenti; poi, se niente, almeno una
            righe = CercaFts(Query(parole, true), max, parole, filtro, da, a, ovunque);
            // nessuna mail con tutte le parole: si prova con una sola, ma solo con parole che contano (almeno 4 lettere)
            var forti = parole.Where(w => w.Length >= 4 && !w.All(char.IsDigit)).ToList();
            if (!tutte && righe.Count == 0 && parole.Count > 1 && forti.Count > 0) righe = CercaFts(Query(forti, false), max, forti, filtro, da, a, ovunque);
        }
        return DaRighe(righe, leggera);
    }

    /// <summary>L'allegato si estrae subito solo per la piu' recente (e mai con "leggera"); le altre quando ci si clicca sopra.</summary>
    IReadOnlyList<MailTrovata> DaRighe(List<Riga> righe, bool leggera) =>
        righe.Select((r, i) => new MailTrovata(r.Data, r.Mittente, r.Oggetto,
            r.Allegati.Length == 0 ? Array.Empty<string>() : r.Allegati.Split('\n'),
            r.Allegati.Length == 0 || i > 0 || leggera ? null : Estrai(r),
            r.Allegati.Length == 0 ? null : () => Estrai(r),
            () => SalvaEml(r)) { Leggi = () => LeggiMail(r) }).ToList();

    // ---- parole vere della posta (mittenti e oggetti), per correggere "payapl" -> "paypal"
    Dictionary<string, int>? vocabolario; DateTime vocabolarioT;
    Dictionary<string, int> Vocabolario()
    {
        if (vocabolario != null && DateTime.Now - vocabolarioT < TimeSpan.FromMinutes(30)) return vocabolario;
        var v = new Dictionary<string, int>();
        lock (chiave)
        {
            using var c = db.CreateCommand(); c.CommandText = "SELECT mittente, oggetto FROM messaggi";
            using var r = c.ExecuteReader();
            while (r.Read())
                foreach (var w in Parole(r.GetString(0) + " " + r.GetString(1)))
                    if (w.Length >= 3 && !w.All(char.IsDigit)) v[w] = v.GetValueOrDefault(w) + 1;
        }
        vocabolarioT = DateTime.Now;
        return vocabolario = v;
    }

    /// <summary>Ogni parola che nella posta non c'e' si sostituisce con la piu' simile che c'e' (la piu' frequente a parita').</summary>
    public string Correggi(string domanda)
    {
        try
        {
            var v = Vocabolario();
            if (v.Count == 0) return domanda;
            var fuori = new List<string>();
            foreach (var w in Regex.Split(Testo.Normalizza(domanda), @"[^a-z0-9]+").Where(x => x.Length > 0))
            {
                if (w.Length < 4 || w.Any(char.IsDigit) || v.ContainsKey(w) || v.Keys.Any(k => k.StartsWith(w) && k.Length - w.Length <= 3)) { fuori.Add(w); continue; }
                int soglia = w.Length >= 7 ? 2 : 1;
                var migliore = v.Where(k => Math.Abs(k.Key.Length - w.Length) <= soglia)
                                .Select(k => (k.Key, d: Correzioni.Distanza(w, k.Key), n: k.Value))
                                .Where(x => x.d <= soglia).OrderBy(x => x.d).ThenByDescending(x => x.n).FirstOrDefault();
                if (migliore.Key != null) Log?.Invoke($"Posta: '{w}' corretto in '{migliore.Key}'");
                fuori.Add(migliore.Key ?? w);
            }
            return string.Join(" ", fuori);
        }
        catch (Exception e) { Log?.Invoke("Posta: correzione: " + e.Message); return domanda; }
    }

    /// <summary>La parola cercata e' nel mittente o nell'oggetto? (una mail DI PayPal conta piu' di una che nomina PayPal nel testo)</summary>
    static bool InIntestazione(Riga r, IReadOnlyList<string> parole)
    {
        var t = Regex.Replace(Testo.Normalizza(r.Mittente + " " + r.Oggetto), @"[^a-z0-9]+", " ");
        var w = t.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parole.All(p => { var rad = Radice(p); return w.Any(x => x.StartsWith(rad) || x.StartsWith(p)); });
    }

    List<Riga> CercaFts(string fts, int max, IReadOnlyList<string> parole, string filtro, DateTime? da, DateTime? a, bool ovunque = false)
    {
        // bm25: oggetto e nomi degli allegati contano di piu'. Si prendono i migliori, poi si ordina per data.
        var sql = $@"
            SELECT m.id,m.data,m.mittente,m.oggetto,m.allegati,m.file,m.offset,m.estratto, bm25(testi, 5.0, 3.0, 1.0, 3.0, 1.0) AS punti
            FROM testi JOIN messaggi m ON m.id = testi.rowid
            WHERE testi MATCH $q{filtro}
            ORDER BY punti, m.data DESC
            LIMIT $tanti";
        List<(Riga R, double Punti)> l = new();
        try
        {
            lock (chiave)
            {
                using var c = db.CreateCommand(); c.CommandText = sql;
                c.Parameters.AddWithValue("$q", fts); c.Parameters.AddWithValue("$tanti", Math.Max(max * 4, 200));
                if (da != null) c.Parameters.AddWithValue("$da", da.Value.ToString(F));
                if (a != null) c.Parameters.AddWithValue("$a", a.Value.ToString(F));
                using var r = c.ExecuteReader();
                while (r.Read()) l.Add((LeggiRiga(r), r.GetDouble(8)));
            }
        }
        catch (SqliteException e) { Log?.Invoke($"Posta: ricerca non valida '{fts}': {e.Message}"); return new(); }
        if (l.Count == 0) return new();
        if (ovunque)    // "ce ne sono altre?": tutte quelle che hanno la parola, prima mittente/oggetto, poi il testo
            return l.OrderByDescending(x => InIntestazione(x.R, parole)).ThenByDescending(x => x.R.Data).Select(x => x.R).Take(max).ToList();
        // se ci sono mail con la parola nel mittente o nell'oggetto, contano solo quelle
        var testa = l.Where(x => InIntestazione(x.R, parole)).ToList();
        if (testa.Count > 0) return testa.Select(x => x.R).OrderByDescending(x => x.Data).Take(max).ToList();
        // altrimenti quelle abbastanza vicine alla migliore (bm25 e' negativo: piu' basso = meglio), le piu' recenti prima
        var migliore = l[0].Punti;
        return l.Where(x => x.Punti <= migliore * 0.5)
                .Select(x => x.R).OrderByDescending(x => x.Data).Take(max).ToList();
    }

    List<Riga> Leggi(string sql, string? q, int n, DateTime? da = null, DateTime? a = null)
    {
        var l = new List<Riga>();
        lock (chiave)
        {
            using var c = db.CreateCommand(); c.CommandText = sql;
            if (q != null) c.Parameters.AddWithValue("$q", q);
            if (da != null) c.Parameters.AddWithValue("$da", da.Value.ToString(F));
            if (a != null) c.Parameters.AddWithValue("$a", a.Value.ToString(F));
            c.Parameters.AddWithValue("$n", n);
            using var r = c.ExecuteReader();
            while (r.Read()) l.Add(LeggiRiga(r));
        }
        return l;
    }

    static Riga LeggiRiga(SqliteDataReader r) =>
        new(r.GetInt64(0), DateTime.ParseExact(r.GetString(1), F, null), r.GetString(2), r.GetString(3), r.GetString(4),
            r.GetString(5), r.GetInt64(6), r.IsDBNull(7) ? null : r.GetString(7));

    /// <summary>Numero di messaggi nell'indice.</summary>
    public int Quanti()
    {
        lock (chiave)
        {
            using var c = db.CreateCommand(); c.CommandText = "SELECT count(*) FROM messaggi";
            return Convert.ToInt32(c.ExecuteScalar());
        }
    }

    // ------------------------------------------------------------------ allegati

    /// <summary>Tira fuori dal mbox il primo PDF (o il primo allegato) del messaggio; restituisce il percorso o null.</summary>
    /// <summary>Copia la mail intera in un file .eml (si apre con Thunderbird). Sola lettura: la posta non si tocca.</summary>
    string? SalvaEml(Riga r)
    {
        try
        {
            if (!File.Exists(r.File)) return null;
            string msgid;
            lock (chiave)
            {
                using var c = db.CreateCommand(); c.CommandText = "SELECT msgid FROM messaggi WHERE id=$id"; c.Parameters.AddWithValue("$id", r.Id);
                msgid = (string)c.ExecuteScalar()!;
            }
            using var fs = new FileStream(r.File, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (r.Offset >= fs.Length) return null;
            fs.Seek(r.Offset, SeekOrigin.Begin);
            var parser = new MimeParser(fs, MimeFormat.Mbox, MimeContentStorage.Memory);
            using var m = parser.ParseMessage();
            if (!msgid.StartsWith("senza-id:") && (m.MessageId ?? "").Trim() != msgid) return null;
            var dir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(cartellaAllegati))!, "mail_aperte");
            Directory.CreateDirectory(dir);
            var nome = NomePulito((string.IsNullOrWhiteSpace(m.Subject) ? "mail" : m.Subject));
            if (nome.Length > 60) nome = nome[..60];
            var percorso = Path.Combine(dir, $"{r.Data:yyyy-MM-dd} {nome} {r.Id}.eml");
            if (!File.Exists(percorso)) m.WriteTo(percorso);
            return percorso;
        }
        catch (Exception e) { Log?.Invoke("Posta: apri mail: " + e.Message); return null; }
    }

    const int MaxDaLeggere = 60_000;

    /// <summary>La mail per intero, da leggere senza aprirla (anteprima). Si rilegge dal file di Thunderbird, in sola lettura
    /// (non si scrive niente da nessuna parte); se il file non c'e' piu' o e' stato compattato resta il testo messo da parte per
    /// la ricerca. Nel registro mai una parola della mail.</summary>
    MailLetta? LeggiMail(Riga r)
    {
        string da = r.Mittente, a = "", oggetto = r.Oggetto, testo = "";
        var allegati = r.Allegati.Length == 0 ? Array.Empty<string>() : r.Allegati.Split('\n');
        try
        {
            if (File.Exists(r.File))
            {
                string msgid;
                lock (chiave)
                {
                    using var c = db.CreateCommand(); c.CommandText = "SELECT msgid FROM messaggi WHERE id=$id"; c.Parameters.AddWithValue("$id", r.Id);
                    msgid = (string)c.ExecuteScalar()!;
                }
                using var fs = new FileStream(r.File, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (r.Offset < fs.Length)
                {
                    fs.Seek(r.Offset, SeekOrigin.Begin);
                    var parser = new MimeParser(fs, MimeFormat.Mbox, MimeContentStorage.Memory);
                    using var m = parser.ParseMessage();
                    // e' ancora lo stesso messaggio? (il file potrebbe essere stato compattato)
                    if (msgid.StartsWith("senza-id:") || (m.MessageId ?? "").Trim() == msgid)
                    {
                        if (Chi(m.From) is { Length: > 0 } d) da = d;
                        a = Chi(m.To);
                        if (!string.IsNullOrWhiteSpace(m.Subject)) oggetto = m.Subject.Trim();
                        testo = TestoDi(m);
                    }
                }
            }
        }
        catch (Exception e) { Log?.Invoke("Posta: leggi mail: " + e.GetType().Name); }
        if (string.IsNullOrWhiteSpace(testo))
            try
            {
                lock (chiave)
                {
                    using var c = db.CreateCommand(); c.CommandText = "SELECT corpo FROM testi WHERE rowid=$id"; c.Parameters.AddWithValue("$id", r.Id);
                    testo = c.ExecuteScalar() as string ?? "";
                }
            }
            catch (Exception e) { Log?.Invoke("Posta: leggi mail (testo messo da parte): " + e.GetType().Name); }
        return new MailLetta(da, a, oggetto, r.Data, DaLeggere(testo), allegati);
    }

    /// <summary>Il testo di un messaggio, da leggere: quello semplice se c'e' (con le righe di "format=flowed", come scrive
    /// Thunderbird, riunite in paragrafi); quello della pagina se il semplice manca o e' solo un avviso di due righe ("per vedere
    /// questo messaggio serve un programma che legge le pagine") mentre la pagina dice molto di piu'.</summary>
    internal static string TestoDi(MimeMessage m)
    {
        string testo = "";
        try
        {
            testo = m.TextBody ?? "";
            var parte = m.BodyParts.OfType<TextPart>().FirstOrDefault(p => !p.IsAttachment && p.IsPlain);
            if (parte is { IsFlowed: true } && parte.Text == testo)
            {
                bool delsp = parte.ContentType.Parameters.TryGetValue("delsp", out string? v) && string.Equals(v, "yes", StringComparison.OrdinalIgnoreCase);
                testo = new MimeKit.Text.FlowedToText { DeleteSpace = delsp }.Convert(testo);
            }
        }
        catch { }
        try
        {
            int n = testo.Trim().Length;
            if (n < 200 && m.HtmlBody is string h && DaHtml(h) is { Length: > 0 } pagina && (n == 0 || pagina.Length > 2 * n + 200)) testo = pagina;
        }
        catch { }
        return testo;
    }

    /// <summary>"Mario Rossi &lt;mario@esempio.it&gt;, ...": i nomi (con l'indirizzo) di chi manda o riceve.</summary>
    static string Chi(InternetAddressList l) => string.Join(", ", l.Mailboxes.Select(mb =>
        string.IsNullOrWhiteSpace(mb.Name) ? mb.Address : string.IsNullOrWhiteSpace(mb.Address) ? mb.Name.Trim() : $"{mb.Name.Trim()} <{mb.Address}>"));

    /// <summary>Il testo di una mail messo in ordine per leggerlo: righe senza spazi in coda, mai piu' di una riga vuota di fila.</summary>
    internal const string Continua = "(La mail continua: per leggerla tutta fai clic sulla sua riga.)";
    internal static string DaLeggere(string testo)
    {
        testo = (testo ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
        testo = Regex.Replace(testo, @"[ \t\f\v\u00A0]+\n", "\n");
        testo = Regex.Replace(testo, @"\n{3,}", "\n\n").Trim();
        return testo.Length > MaxDaLeggere ? testo[..MaxDaLeggere].TrimEnd() + "\n…\n" + Continua : testo;
    }

    string? Estrai(Riga r)
    {
        try
        {
            if (r.Estratto != null && File.Exists(r.Estratto)) return r.Estratto;
            if (!File.Exists(r.File)) return null;
            string msgid;
            lock (chiave)
            {
                using var c = db.CreateCommand(); c.CommandText = "SELECT msgid FROM messaggi WHERE id=$id"; c.Parameters.AddWithValue("$id", r.Id);
                msgid = (string)c.ExecuteScalar()!;
            }
            using var fs = new FileStream(r.File, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (r.Offset >= fs.Length) return null;
            fs.Seek(r.Offset, SeekOrigin.Begin);
            var parser = new MimeParser(fs, MimeFormat.Mbox, MimeContentStorage.Memory);
            using var m = parser.ParseMessage();
            // controllo: e' ancora lo stesso messaggio? (il file potrebbe essere stato compattato)
            if (!msgid.StartsWith("senza-id:") && (m.MessageId ?? "").Trim() != msgid) return null;
            var parti = Allegati(m).ToList();
            var scelta = parti.FirstOrDefault(p => EPdf(p, NomeAllegato(p))) ?? parti.FirstOrDefault();
            if (scelta?.Content == null) return null;

            Directory.CreateDirectory(cartellaAllegati);
            var percorso = NomeLibero(cartellaAllegati, NomePulito(NomeAllegato(scelta)));
            var tmp = percorso + ".tmp";
            using (var o = File.Create(tmp)) scelta.Content.DecodeTo(o);
            File.Move(tmp, percorso);
            lock (chiave)
            {
                using var c = db.CreateCommand(); c.CommandText = "UPDATE messaggi SET estratto=$e WHERE id=$id";
                c.Parameters.AddWithValue("$e", percorso); c.Parameters.AddWithValue("$id", r.Id);
                c.ExecuteNonQuery();
            }
            return percorso;
        }
        catch (Exception e) { Log?.Invoke($"Posta: non riesco a estrarre l'allegato: {e.Message}"); return null; }
    }

    internal static string NomePulito(string nome)
    {
        nome = Path.GetFileName(nome.Replace('\\', '/'));
        var cattivi = new HashSet<char>(Path.GetInvalidFileNameChars().Concat(new[] { '<', '>', ':', '"', '/', '\\', '|', '?', '*' }));
        var sb = new StringBuilder();
        foreach (var ch in nome) sb.Append(cattivi.Contains(ch) || char.IsControl(ch) ? '_' : ch);
        var s = sb.ToString().Trim().TrimEnd('.', ' ');
        if (s.Length == 0 || s.Trim('_', '.').Length == 0) s = "allegato";
        var b = Path.GetFileNameWithoutExtension(s).ToUpperInvariant();
        if (b is "CON" or "PRN" or "AUX" or "NUL" || Regex.IsMatch(b, @"^(COM|LPT)\d$")) s = "_" + s;
        if (s.Length > 120)
        {
            var ext = Path.GetExtension(s);
            if (ext.Length > 10) ext = "";
            s = s[..(120 - ext.Length)] + ext;
        }
        return s;
    }

    static string NomeLibero(string cartella, string nome)
    {
        var p = Path.Combine(cartella, nome);
        var b = Path.GetFileNameWithoutExtension(nome); var ext = Path.GetExtension(nome);
        for (int i = 2; File.Exists(p); i++) p = Path.Combine(cartella, $"{b} ({i}){ext}");
        return p;
    }

    long Versione()
    {
        lock (chiave) { using var c = db.CreateCommand(); c.CommandText = "PRAGMA user_version"; return (long)(c.ExecuteScalar() ?? 0L); }
    }

    void Esegui(string sql)
    {
        lock (chiave) { using var c = db.CreateCommand(); c.CommandText = sql; c.ExecuteNonQuery(); }
    }

    public void Dispose() => db.Dispose();
}
