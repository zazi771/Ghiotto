global using Xunit;
using System.Text;
using System.Text.RegularExpressions;
using Ghiotto.Core;
using Ghiotto.Core.Tests;

// Uso: Esplora <copione.txt>  -> stampa cosa risponde Ghiotto.
// Ogni riga del copione e' una conversazione: pezzi separati da " | ".
//   @ora 2026-12-15T10:00      l'orologio (prima di tutto)
//   +titolo@+1g 10:00          un appuntamento (giorni da oggi e ora)   oppure  +titolo@2027-01-15 10:00
//   V: frase                   detta col nome ("Ehi Ghiotto, " davanti)
//   v: frase                   detta senza nome
//   S: frase                   scritta nella barra
//   @s 5                       passano 5 secondi      @m 3  passano 3 minuti
//   @pc                        computer finto acceso
//   @sveglia                   da qui in poi il tempo che passa fa anche bussare i promemoria (la sveglia gira ogni 10 secondi)
//   @salta 2026-12-17T07:25    l'orologio va di colpo a quel momento (il computer e' rimasto spento fino ad allora)
//   *titolo@FREQ=DAILY@2026-12-16 08:00     un impegno che si ripete (la regola come la scrive Regola.Scritta, la prima volta)
//   @filtro calendario         il tasto filtro acceso (calendario, email, file, foto; "@filtro" da solo lo spegne)
//   R: frase                   la riga che la barra mostra mentre si scrive ("Segna nel calendario: ...") e gli appuntamenti trovati
//   # commento
var sb = new StringBuilder();
foreach (var riga0 in File.ReadAllLines(args[0]))
{
    var riga = riga0.Trim();
    if (riga.Length == 0) { sb.AppendLine(); continue; }
    if (riga.StartsWith("#")) { sb.AppendLine(riga); continue; }
    var pezzi = riga.Split(" | ").Select(p => p.Trim()).ToList();
    DateTime? ora = null;
    if (pezzi[0].StartsWith("@ora ")) { ora = DateTime.Parse(pezzi[0][5..]); pezzi.RemoveAt(0); }
    using var s = new Simulatore(ora);
    sb.AppendLine("== " + riga);
    Sveglia? sveglia = null;
    // il tempo che passa, con la sveglia che bussa (come fa l'app): quello che dice mentre passa si stampa
    void Passa(double secondi)
    {
        int prima = s.Detto.Count;
        for (double i = 0; i < secondi; i += 1)
        {
            s.Passano(1);
            if (sveglia == null || s.Adesso.Second % 10 != 0) continue;
            foreach (var e in sveglia.Tick())
                switch (e)
                {
                    case EventoPromemoria p:
                        if (!s.Imp.GattoVisibile) { s.Imp.GattoVisibile = true; s.Conv.Ricomparso(); }
                        _ = s.Conv.Promemoria(p); break;
                    case EventoMattino m: _ = s.Conv.Rispondi(m.Domanda); break;
                }
            s.Conv.Finito().Wait();
        }
        if (sveglia != null && s.Detto.Count > prima)
            sb.AppendLine($"   (passa il tempo, {s.Adesso:dd/MM HH:mm})\n      -> " + string.Join(" // ", s.Detto.Skip(prima).GroupBy(x => x).Select(g => g.Count() > 1 ? $"{g.Key} (x{g.Count()})" : g.Key)));
    }
    foreach (var p in pezzi)
    {
        try
        {
            if (p == "@pc") { s.Cervello.Computer = new ComputerFinto(); continue; }
            if (p.StartsWith("+"))
            {
                var m = Regex.Match(p, @"^\+(.+?)@(?:\+(\d+)g (\d{1,2}):(\d{2})|(-?\d+)h|(\d{4}-\d{2}-\d{2}) (\d{1,2}):(\d{2}))$");
                DateTime quando = m.Groups[2].Success ? s.Adesso.Date.AddDays(int.Parse(m.Groups[2].Value)).AddHours(int.Parse(m.Groups[3].Value)).AddMinutes(int.Parse(m.Groups[4].Value))
                    : m.Groups[5].Success ? s.Adesso.AddHours(int.Parse(m.Groups[5].Value))
                    : DateTime.Parse(m.Groups[6].Value).AddHours(int.Parse(m.Groups[7].Value)).AddMinutes(int.Parse(m.Groups[8].Value));
                s.Arch.Salva(new Appuntamento { Titolo = m.Groups[1].Value, Inizio = quando });
                continue;
            }
            if (p == "@sveglia")
            {
                sveglia = new Sveglia(s.Arch, s.Imp, s.Cervello, () => s.Adesso);
                // (il "toc toc" che si ripete dopo 8 secondi qui non arriva: senno' il giro del promemoria non finisce mai)
                s.Attesa = w => w >= TimeSpan.FromSeconds(8) ? new TaskCompletionSource().Task : Task.CompletedTask;
                continue;
            }
            if (p.StartsWith("@salta ")) { s.Adesso = DateTime.Parse(p[7..]); continue; }
            if (p.StartsWith("*"))
            {
                var m = Regex.Match(p, @"^\*(.+?)@(.+?)@(\d{4}-\d{2}-\d{2} \d{1,2}:\d{2})$");
                s.Arch.CreaSerie(new Serie { Titolo = m.Groups[1].Value, Regola = Regola.Leggi(m.Groups[2].Value)!, Inizio = DateTime.Parse(m.Groups[3].Value) });
                continue;
            }
            if (p.StartsWith("@filtro")) { s.Cervello.FiltroCerca = p[7..].Trim(); continue; }
            if (p.StartsWith("R: "))
            {
                var rigaBarra = s.Cervello.AppuntamentoScritto(p[3..]) is Comando daSegnare ? Cervello.RigaCalendario(daSegnare, s.Adesso) : "(nessuna riga)";
                var trovati = s.Cervello.FiltroCerca == "calendario"
                    ? "  trovati: " + string.Join(" ; ", s.Cervello.CercaAppuntamenti(p[3..]).Select(a => $"{a.Titolo}@{a.Inizio:dd/MM/yy HH:mm}{(a.SiRipete is string r ? " (si ripete " + r + ")" : "")}"))
                    : "";
                sb.AppendLine($"   {p}\n      = {rigaBarra}{trovati}");
                continue;
            }
            if (p.StartsWith("@s ")) { Passa(double.Parse(p[3..])); continue; }
            if (p.StartsWith("@m ")) { Passa(double.Parse(p[3..]) * 60); continue; }
            int prima = s.Detto.Count, primaLog = s.Log.Count;
            var cronometro = System.Diagnostics.Stopwatch.StartNew();
            if (p.StartsWith("V: ")) s.Dice("Ehi Ghiotto, " + p[3..], wake: true);
            else if (p.StartsWith("v: ")) s.Dice(p[3..], wake: false);
            else if (p.StartsWith("S: ")) s.Scrive(p[3..]);
            else { sb.AppendLine("   ?? " + p); continue; }
            // ESPLORA_TEMPI=1: quanto ci ha messo a rispondere (millisecondi)
            if (Environment.GetEnvironmentVariable("ESPLORA_TEMPI") == "1") sb.AppendLine($"      [{cronometro.ElapsedMilliseconds} ms]");
            var detto = s.Detto.Count > prima ? string.Join(" // ", s.Detto.Skip(prima)) : "(zitto)";
            var ult = s.Azioni.LastOrDefault();
            sb.AppendLine($"   {p}\n      -> {detto}" + (s.Detto.Count > prima && ult != null ? $"   [cal={ult.Calendario:dd/MM} ev={ult.Evidenzia} scena={ult.Scena} az={ult.Azione}]" : "")
                + $" {{aspetta={s.Cervello.AspettaRisposta} parole={s.Cervello.AspettaParole} altro={s.Cervello.HaChiestoAltro} dorme={s.Dorme} modo={s.Modo}}}");
            // ESPLORA_LOG=1: anche le righe del registro (perche' una frase e' stata ignorata)
            if (Environment.GetEnvironmentVariable("ESPLORA_LOG") == "1")
                foreach (var l in s.Log.Skip(primaLog)) sb.AppendLine("      . " + l);
        }
        catch (Exception e) { sb.AppendLine("   !! " + p + " : " + e.GetType().Name + " " + e.Message); }
    }
    sb.AppendLine("      rimasti: " + string.Join(", ", s.Arch.Tutti().Select(a => $"{a.Titolo}@{a.Inizio:dd/MM HH:mm}")));
}
Console.Write(sb.ToString());
