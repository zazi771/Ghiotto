using System.Text.Json;

namespace Ghiotto.Core;

/// <summary>Impostazioni (poche): salvate in un file JSON accanto ai dati.</summary>
public sealed class Impostazioni
{
    public int PreavvisoMin { get; set; } = 30;
    /// <summary>Per correggere una volta sola i dati salvati da versioni con errori.</summary>
    public int Versione { get; set; }
    /// <summary>True se all'avvio sono state corrette impostazioni sbagliate (allora si sistemano anche gli appuntamenti).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool Corretta { get; private set; }

    bool gattoVisibile = true;
    public bool GattoVisibile { get => gattoVisibile; set { gattoVisibile = value; NascostoDaSolo = false; } }
    /// <summary>Si e' nascosto da solo dopo il pisolino (non l'ha nascosto il papa'): vale finche' l'app e' accesa, su disco
    /// non resta "nascosto". Cosi' alla prossima accensione compare e dice "Eccomi".</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool NascostoDaSolo { get; set; }
    public double X { get; set; } = double.NaN;      // posizione sullo schermo (NaN = in basso a destra)
    public double Y { get; set; } = double.NaN;
    public double Scala { get; set; } = 1.0;          // grandezza del gatto

    public bool WhatsAppAttivo { get; set; } = false;
    public string WhatsAppNumero { get; set; } = "";  // numero di papa', con prefisso: +39...
    public string WhatsAppOra { get; set; } = "08:00"; // a che ora chiedere "ti mando gli impegni?"
    public bool WhatsAppInvioAutomatico { get; set; } = true; // preme Invio da solo

    public string? ProfiloThunderbird { get; set; }   // null = trovato da solo
    public bool LeggiMail { get; set; } = true;
    /// <summary>Il tasto che fa apparire Ghiotto (e ripremuto lo nasconde), da qualunque programma ("" = nessuno).</summary>
    public string TastoGatto { get; set; } = "Alt+Space";

    public string? GoogleClientId { get; set; }
    public string? GoogleClientSecret { get; set; }
    public string? MicrosoftClientId { get; set; }
    /// <summary>Indirizzi iCal dei calendari (Google / Outlook): li legge senza chiavi ne' accessi.</summary>
    public List<string> CalendariLink { get; set; } = new();

    public double Volume { get; set; } = 1.0;
    /// <summary>Ghiotto parte da solo quando si accende il computer.</summary>
    public bool AvvioAutomatico { get; set; } = true;
    /// <summary>Quanto aspettare la voce di Ghiotto per una frase nuova (sul processore ci vogliono 10-25 s) prima di usare la voce di Windows.</summary>
    public int AttesaVoceSecondi { get; set; } = 40;
    /// <summary>"auto" (in base alla memoria), "large-v3-turbo" (piu' preciso) o "small" (per PC con poca memoria).</summary>
    public string ModelloAscolto { get; set; } = "auto";

    [System.Text.Json.Serialization.JsonIgnore] public string File { get; private set; } = "";

    static readonly JsonSerializerOptions Opz = new() { WriteIndented = true, NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };

    public static Impostazioni Carica(string file)
    {
        Impostazioni i;
        try { i = System.IO.File.Exists(file) ? JsonSerializer.Deserialize<Impostazioni>(System.IO.File.ReadAllText(file), Opz) ?? new() : new(); }
        catch { i = new(); }
        i.File = file;
        if (i.Versione < 2)
        {   // versioni vecchie: una parola capita male prima di "prima" diventava "1 minuto" e restava salvata
            if (i.PreavvisoMin < 10) i.PreavvisoMin = 30;
            i.Versione = 2; i.Corretta = true;
            if (System.IO.File.Exists(file)) i.Salva();
        }
        return i;
    }

    readonly object salvando = new();

    public void Salva()
    {
        // uno alla volta: nell'app salva anche il cervello, che pensa su un altro filo, e il file provvisorio e' uno solo
        lock (salvando)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(File))!);
            var tmp = File + ".tmp";
            System.Text.Json.Nodes.JsonNode nodo;
            try { nodo = JsonSerializer.SerializeToNode(this, Opz)!; }
            // (l'elenco dei calendari cambiato dall'altro filo proprio in quell'istante: si rilegge)
            catch (InvalidOperationException) { nodo = JsonSerializer.SerializeToNode(this, Opz)!; }
            if (NascostoDaSolo) nodo[nameof(GattoVisibile)] = true;
            System.IO.File.WriteAllText(tmp, nodo.ToJsonString(Opz));
            System.IO.File.Move(tmp, File, true);
        }
    }
}
