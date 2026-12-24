//! Capisce la richiesta detta o scritta come la direbbe una persona:
//! "apri le foto di Natale", "il pdf che ho scaricato ieri", "dove ho messo la carta d'identita'",
//! "documenti di dicembre 2023", "apri Word", "impostazioni del wifi", "230 per 12".

use crate::testo::{normalizza, vuota};

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Solo {
    Tutto,
    File,
    Cartella,
    App,
    Impostazione,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Categoria {
    Immagine,
    Video,
    Audio,
    Documento,
    Pdf,
    Word,
    Excel,
    Presentazione,
    Testo,
    Archivio,
}

impl Categoria {
    pub fn estensioni(self) -> &'static [&'static str] {
        match self {
            Categoria::Immagine => &["jpg", "jpeg", "png", "gif", "bmp", "heic", "heif", "webp", "tif", "tiff", "raw", "cr2", "nef"],
            Categoria::Video => &["mp4", "mov", "avi", "mkv", "wmv", "m4v", "3gp", "mpg", "mpeg", "webm"],
            Categoria::Audio => &["mp3", "wav", "m4a", "flac", "ogg", "wma", "aac", "opus"],
            // anche le scansioni: i documenti di carta fotografati sono jpg
            Categoria::Documento => &["pdf", "doc", "docx", "odt", "rtf", "txt", "xls", "xlsx", "ods", "ppt", "pptx", "odp", "md", "csv", "eml", "jpg", "jpeg", "png", "heic", "tif", "tiff"],
            Categoria::Pdf => &["pdf"],
            Categoria::Word => &["doc", "docx", "odt", "rtf"],
            Categoria::Excel => &["xls", "xlsx", "ods", "csv"],
            Categoria::Presentazione => &["ppt", "pptx", "odp"],
            Categoria::Testo => &["txt", "md", "rtf"],
            Categoria::Archivio => &["zip", "rar", "7z", "tar", "gz"],
        }
    }

    /// Le estensioni che valgono la parola del tipo scritta da sola ("documenti", "word", "foto"): come `estensioni`,
    /// ma tra i documenti non le figure (le scansioni sono tante: scrivendo "documenti" uscirebbero tutte le foto).
    pub fn estensioni_tipo(self) -> &'static [&'static str] {
        match self {
            Categoria::Documento => &["pdf", "doc", "docx", "odt", "rtf", "txt", "xls", "xlsx", "ods", "ppt", "pptx", "odp"],
            altro => altro.estensioni(),
        }
    }
}

/// Le parole che dicono un tipo di file: "word" -> i documenti Word, "foto" -> le immagini...
const PAROLE_DEL_TIPO: &[(&str, Categoria)] = &[
    ("zip", Categoria::Archivio), ("compresso", Categoria::Archivio), ("compressa", Categoria::Archivio),
    ("foto", Categoria::Immagine), ("fotografie", Categoria::Immagine), ("fotografia", Categoria::Immagine),
    ("immagini", Categoria::Immagine), ("immagine", Categoria::Immagine), ("fotine", Categoria::Immagine),
    ("video", Categoria::Video), ("filmati", Categoria::Video), ("filmato", Categoria::Video), ("filmini", Categoria::Video),
    ("musica", Categoria::Audio), ("canzoni", Categoria::Audio), ("canzone", Categoria::Audio), ("brani", Categoria::Audio),
    ("audio", Categoria::Audio), ("registrazione", Categoria::Audio), ("registrazioni", Categoria::Audio),
    ("documenti", Categoria::Documento), ("documento", Categoria::Documento), ("pdf", Categoria::Pdf),
    ("presentazione", Categoria::Presentazione), ("presentazioni", Categoria::Presentazione),
    ("word", Categoria::Word), ("excel", Categoria::Excel), ("powerpoint", Categoria::Presentazione),
];

/// Il tipo di file che una parola dice, se ne dice uno: nella ricerca anche l'estensione conta.
pub fn tipo_della_parola(p: &str) -> Option<Categoria> {
    PAROLE_DEL_TIPO.iter().find(|(w, _)| *w == p).map(|(_, c)| *c)
}

/// Intervallo di date (secondi unix, giorno intero): "ieri", "di dicembre", "del 2023"...
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct Periodo {
    pub dal: i64,
    pub al: i64,
}

/// Feste e stagioni: valgono OGNI anno (giorno dell'anno, dal..al), oppure come parola nel nome.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct Ricorrenza {
    pub nome: &'static str,
    pub dal: (u32, u32), // (mese, giorno)
    pub al: (u32, u32),
}

const RICORRENZE: &[(&str, Ricorrenza)] = &[
    ("natale", Ricorrenza { nome: "natale", dal: (12, 20), al: (12, 31) }),
    ("vigilia", Ricorrenza { nome: "vigilia", dal: (12, 24), al: (12, 24) }),
    ("capodanno", Ricorrenza { nome: "capodanno", dal: (12, 31), al: (1, 2) }),
    ("ferragosto", Ricorrenza { nome: "ferragosto", dal: (8, 10), al: (8, 20) }),
    ("estate", Ricorrenza { nome: "estate", dal: (6, 21), al: (9, 22) }),
    ("inverno", Ricorrenza { nome: "inverno", dal: (12, 21), al: (3, 20) }),
    ("primavera", Ricorrenza { nome: "primavera", dal: (3, 21), al: (6, 20) }),
    ("autunno", Ricorrenza { nome: "autunno", dal: (9, 23), al: (12, 20) }),
];

#[derive(Debug, Clone, PartialEq)]
pub struct Richiesta {
    /// parole da cercare (gia' normalizzate); ognuna puo' avere dei sinonimi (basta uno)
    pub parole: Vec<Vec<String>>,
    pub solo: Solo,
    pub categoria: Option<Categoria>,
    pub periodo: Option<Periodo>,
    pub ricorrenza: Option<Ricorrenza>,
    /// "che ho scaricato": prima la cartella Download
    pub scaricato: bool,
    /// "l'ultimo", "il piu' recente": in ordine di data
    pub recente: bool,
    /// il verbo era "apri": se c'e' un'app con quel nome, quella
    pub apri: bool,
    /// un conto ("230 per 12")
    pub conto: Option<f64>,
    /// mese/anno detti: valgono come data OPPURE come parola nel nome ("estratto conto di ottobre")
    pub nome_periodo: Vec<String>,
    /// "cambiare / collegare / alzare...": si vuole fare qualcosa, quindi prima le impostazioni
    pub azione: bool,
}

const VERBI: &[&str] = &[
    "aprimi", "apri", "aprire", "avvia", "avviami", "lancia", "esegui", "fai partire", "fammi partire", "accendi",
    "cercami", "cerca", "cercare", "trovami", "trova", "trovare", "mostrami", "mostra", "fammi vedere", "fai vedere",
    "voglio vedere", "vorrei vedere", "vorrei aprire", "voglio aprire", "puoi aprire", "mi apri", "mi trovi", "mi cerchi",
    "dove ho messo", "dove ho salvato", "dove ho scaricato", "dove ho tenuto", "dove sono finite", "dove sono finiti",
    "dove e finita", "dove e finito", "dove si trova", "dove sta", "dove stanno", "dov e", "dove e", "dove sono",
    "c e", "ce l ho", "ho ancora", "riesci a trovare", "riesci a trovarmi", "sai dove", "fammi aprire", "portami a", "vai a",
    "vai su", "vai nelle", "vai nella", "vai nel",
];

const MESI: &[&str] = &[
    "gennaio", "febbraio", "marzo", "aprile", "maggio", "giugno", "luglio", "agosto", "settembre", "ottobre", "novembre", "dicembre",
];

/// Concetti di tutti i giorni: una parola qualunque del gruppo trova anche le altre
/// ("la polizza della macchina" trova "Assicurazione auto"). Si cerca la parola detta, poi le altre (un po' meno).
const CONCETTI: &[&[&str]] = &[
    &["bolletta", "bollette", "fattura", "fatture", "utenza", "utenze"],
    &["ricevuta", "ricevute", "scontrino", "scontrini"],
    &["referto", "referti", "esito", "analisi", "esami", "esame", "risultati"],
    &["sangue", "emocromo", "prelievo", "prelievi", "ematochimici", "ematochimico", "emocromocitometrico"],
    &["foto", "fotografia", "fotografie", "img", "dsc", "photo", "immagini", "pictures"],
    &["identita", "identity", "cie"],
    &["patente", "licenza"],
    &["browser", "internet", "navigatore", "chrome", "edge", "firefox", "opera"],
    &["posta", "email", "mail", "thunderbird", "outlook"],
    &["calcolatrice", "calculator", "calc", "calcoli", "conti"],
    &["musica", "spotify", "music", "canzoni", "brani"],
    &["contratto", "contratti", "accordo"],
    &["macchina", "auto", "automobile", "vettura", "panda", "fiat"],
    &["istruzioni", "manuale", "libretto", "guida"],
    &["cellulare", "telefono", "telefonino", "smartphone"],
    &["medico", "dottore", "dottor", "dott", "dottoressa"],
    &["assicurazione", "polizza", "assicurativa", "rca"],
    &["multa", "multe", "contravvenzione", "sanzione", "vigili", "verbale"],
    &["ricetta", "prescrizione", "impegnativa"],
    &["cu", "cud", "certificazione"],
    &["rubrica", "telefoni", "contatti", "numeri"],
    &["estratto", "movimenti", "saldo"],
    &["libretto", "circolazione"],
    &["rogito", "atto", "acquisto", "compravendita"],
    &["certificato", "green", "vaccinale", "vaccino", "vaccinazione"],
    &["covid", "coronavirus", "vaccino", "green"],
    &["tasse", "tassa", "dichiarazione", "redditi", "730", "imu", "f24", "bollo"],
    &["dichiarazione", "730", "redditi", "modello"],
    &["bollo", "tassa", "proprieta"],
    &["mare", "spiaggia", "vacanze", "vacanza"],
    &["bambini", "nipotini", "nipoti", "bimbi", "nipote"],
    &["festa", "compleanno", "compleanni", "anniversario"],
    &["frigo", "frigorifero"],
    &["spesa", "supermercato", "comprare"],
    &["cestino", "buttato", "buttati", "eliminato", "eliminati", "recuperare", "cancellato", "cancellati"],
    &["casse", "altoparlanti", "suono", "audio", "volume", "sento", "sentire"],
    &["webcam", "fotocamera", "telecamera"],
    &["luminosita", "scuro", "chiaro", "luminoso"],
    &["orologio", "ora", "orario"],
    &["pin", "password", "accesso", "entrare"],
    &["televisione", "televisore", "tv", "proiettare"],
    &["tessera", "tesserino", "tesserina"],
    &["filmato", "filmati", "video", "filmino", "filmini"],
    &["compresso", "zip", "rar"],
    &["installazione", "setup", "installer"],
    &["avvocato", "legale", "studio legale"],
    &["casa", "appartamento", "abitazione"],
    &["banca", "conto", "bancario", "intesa", "unicredit", "poste"],
    &["pensione", "inps", "pensionato"],
    &["scuola", "classe", "compagni"],
    &["schermo", "schermata", "screenshot", "cattura"],
    &["giochi", "gioco", "giocare", "solitario"],
    &["disco", "spazio", "archiviazione"],
    &["videochiamata", "chiamata", "zoom", "skype", "teams"],
];

fn sinonimi(p: &str) -> Vec<String> {
    let mut v = vec![p.to_string()];
    // plurale/singolare italiano semplice: "bollette" ~ "bolletta", "contratti" ~ "contratto"
    let mut forme = vec![p.to_string()];
    if p.len() >= 5 && p.chars().all(|c| c.is_ascii_alphabetic()) {
        let base = &p[..p.len() - 1];
        for f in ["a", "e", "o", "i"] {
            let x = format!("{base}{f}");
            if x != p {
                v.push(x.clone());
                forme.push(x);
            }
        }
    }
    for g in CONCETTI {
        if g.iter().any(|w| forme.iter().any(|f| f == w)) {
            for w in g.iter() {
                if !v.iter().any(|x| x == w) {
                    v.push(w.to_string());
                }
            }
        }
    }
    // il dizionario dei sinonimi: sinonimi "deboli" (con ~ davanti), contano meno e solo a parola intera
    if p.len() >= 4 {
        if let Some(diz) = dizionario_sinonimi() {
            for f in &forme {
                if let Some(l) = diz.get(f.as_str()) {
                    for w in l {
                        if !v.iter().any(|x| x == w || x.strip_prefix('~') == Some(w.as_str())) {
                            v.push(format!("~{w}"));
                        }
                    }
                }
            }
        }
    }
    v
}

/// Il dizionario dei sinonimi (sinonimi.txt accanto al programma): "parola|sin1|sin2...".
/// Si puo' spegnere con GHIOTTO_SENZA_SINONIMI=1 (per misurare quanto aiuta).
fn dizionario_sinonimi() -> Option<&'static std::collections::HashMap<String, Vec<String>>> {
    static D: std::sync::OnceLock<Option<std::collections::HashMap<String, Vec<String>>>> = std::sync::OnceLock::new();
    D.get_or_init(|| {
        if std::env::var_os("GHIOTTO_SENZA_SINONIMI").is_some() {
            return None;
        }
        let mut posti = vec![];
        if let Ok(exe) = std::env::current_exe() {
            if let Some(d) = exe.parent() {
                posti.push(d.join("sinonimi.txt"));
            }
        }
        posti.push(std::path::Path::new(env!("CARGO_MANIFEST_DIR")).join("sinonimi.txt"));
        let testo = posti.iter().find_map(|p| std::fs::read_to_string(p).ok())?;
        let mut m = std::collections::HashMap::new();
        for r in testo.lines().filter(|r| !r.starts_with('#')) {
            let mut it = r.split('|');
            if let Some(h) = it.next() {
                m.insert(h.to_string(), it.map(str::to_string).collect());
            }
        }
        Some(m)
    })
    .as_ref()
}

/// Conto semplice: "230 per 12", "15 + 7", "100 diviso 3", "20 percento di 150".
pub fn conto(testo: &str) -> Option<f64> {
    let t = testo.trim().to_lowercase().replace(',', ".");
    let t = t
        .replace("quanto fa", "")
        .replace("quanto e", "")
        .replace("quanto è", "")
        .replace(" per cento di ", " %di ")
        .replace(" percento di ", " %di ")
        .replace("% di ", " %di ")
        .replace(" moltiplicato ", " * ")
        .replace(" per ", " * ")
        .replace(" x ", " * ")
        .replace(" diviso ", " / ")
        .replace(" più ", " + ")
        .replace(" piu ", " + ")
        .replace(" meno ", " - ")
        .replace('?', "");
    let toks: Vec<&str> = t.split_whitespace().collect();
    if toks.len() < 3 || toks.len() % 2 == 0 {
        return None;
    }
    let num = |s: &str| s.parse::<f64>().ok();
    // prima * e /, poi + e - (precedenza normale)
    let mut valori = vec![num(toks[0])?];
    let mut ops: Vec<char> = vec![];
    let mut i = 1;
    while i + 1 < toks.len() {
        let v = num(toks[i + 1])?;
        match toks[i] {
            "*" => *valori.last_mut()? *= v,
            "/" => *valori.last_mut()? /= v,
            "%di" => *valori.last_mut()? = *valori.last()? * v / 100.0,
            "+" => {
                ops.push('+');
                valori.push(v)
            }
            "-" => {
                ops.push('-');
                valori.push(v)
            }
            _ => return None,
        }
        i += 2;
    }
    let mut r = valori[0];
    for (o, v) in ops.iter().zip(valori.iter().skip(1)) {
        if *o == '+' {
            r += v
        } else {
            r -= v
        }
    }
    r.is_finite().then_some(r)
}

/// giorni dal 1970 -> (anno, mese, giorno) e viceversa (calendario civile)
pub fn data_da_giorni(z: i64) -> (i64, u32, u32) {
    let z = z + 719468;
    let era = if z >= 0 { z } else { z - 146096 } / 146097;
    let doe = z - era * 146097;
    let yoe = (doe - doe / 1460 + doe / 36524 - doe / 146096) / 365;
    let y = yoe + era * 400;
    let doy = doe - (365 * yoe + yoe / 4 - yoe / 100);
    let mp = (5 * doy + 2) / 153;
    let d = (doy - (153 * mp + 2) / 5 + 1) as u32;
    let m = if mp < 10 { mp + 3 } else { mp - 9 } as u32;
    (if m <= 2 { y + 1 } else { y }, m, d)
}

pub fn giorni_da_data(y: i64, m: u32, d: u32) -> i64 {
    let y = if m <= 2 { y - 1 } else { y };
    let era = if y >= 0 { y } else { y - 399 } / 400;
    let yoe = y - era * 400;
    let mp = if m > 2 { m - 3 } else { m + 9 } as i64;
    let doy = (153 * mp + 2) / 5 + d as i64 - 1;
    let doe = yoe * 365 + yoe / 4 - yoe / 100 + doy;
    era * 146097 + doe - 719468
}

fn giorno(y: i64, m: u32, d: u32) -> i64 {
    giorni_da_data(y, m, d) * 86400
}

fn fine_mese(y: i64, m: u32) -> i64 {
    let (ny, nm) = if m == 12 { (y + 1, 1) } else { (y, m + 1) };
    giorno(ny, nm, 1) - 1
}

/// `adesso`: secondi unix (ora locale gia' applicata dal chiamante).
pub fn capisci(testo: &str, adesso: i64) -> Richiesta {
    let mut r = Richiesta {
        parole: vec![],
        solo: Solo::Tutto,
        categoria: None,
        periodo: None,
        ricorrenza: None,
        scaricato: false,
        recente: false,
        apri: false,
        conto: conto(testo),
        nome_periodo: vec![],
        azione: false,
    };
    // (tutto minuscolo prima: "ZuK" scritto com'e' nel nome del file non si spezza in "zu k")
    let mut s = format!(" {} ", normalizza(&testo.to_lowercase()));
    // una lettera sola ("j", scritta con un tasto filtro acceso): e' l'inizio del nome da cercare, non una parola vuota
    // (dentro una frase le lettere da sole restano fuori, come prima: "disco c", "vitamina c")
    {
        let sola = s.trim();
        if sola.chars().count() == 1 && sola.chars().all(|c| c.is_alphabetic()) {
            r.parole.push(vec![sola.to_string()]);
            return r;
        }
    }
    // il nome del gatto davanti
    for n in [" ehi ghiotto ", " ghiotto "] {
        if s.starts_with(n) {
            s = format!(" {}", &s[n.len()..]);
        }
    }
    // verbi e domande davanti (anche piu' di uno: "cerca e apri")
    let mut cambiato = true;
    while cambiato {
        cambiato = false;
        for v in VERBI {
            let v = format!(" {v} ");
            if s.starts_with(&v) {
                if v.contains("apri") || v.contains("avvia") || v.contains("lancia") || v.contains("partire") || v.contains("esegui") {
                    r.apri = true;
                }
                s = format!(" {}", &s[v.len()..]);
                cambiato = true;
            }
        }
        for v in [" mi ", " per favore ", " puoi ", " potresti ", " riesci a ", " e ", " ma "] {
            if s.starts_with(v) {
                s = format!(" {}", &s[v.len()..]);
                cambiato = true;
            }
        }
    }
    let ha = |s: &str, p: &str| s.contains(&format!(" {p} "));
    let togli = |s: &mut String, p: &str| {
        let k = format!(" {p} ");
        while let Some(i) = s.find(&k) {
            s.replace_range(i..i + k.len(), " ");
        }
    };

    // "sul disco d", "nel disco c": la lettera del disco non e' una parola da cercare
    for l in 'a'..='z' {
        let k = format!(" disco {l} ");
        if s.contains(&k) {
            s = s.replace(&k, " ");
        }
    }
    // --- si vuole fare qualcosa al computer?
    const AZIONI: &[&str] = &[
        "cambiare", "cambia", "modificare", "modifica", "attivare", "attiva", "disattivare", "disattiva", "collegare",
        "collega", "connettere", "connetti", "regolare", "regola", "alzare", "alza", "abbassare", "abbassa", "aggiungere",
        "aggiungi", "installare", "installa", "disinstallare", "disinstalla", "configurare", "configura", "impostare",
        "imposta", "togliere", "spegnere", "ingrandire", "ingrandisci", "rimpicciolire", "liberare", "aggiornare", "aggiorna",
    ];
    r.azione = AZIONI.iter().any(|a| ha(&s, a));
    // parole tolte perche' dicono il tipo: se alla fine non resta niente, erano il nome ("apri i documenti")
    let mut tolte: Vec<&str> = vec![];

    // --- che cosa
    if ha(&s, "impostazioni") || ha(&s, "impostazione") || ha(&s, "configurazione") {
        r.solo = Solo::Impostazione;
        tolte.push("impostazioni");
        for p in ["impostazioni", "impostazione", "configurazione", "di windows", "windows"] {
            togli(&mut s, p);
        }
    }
    for (p, solo) in [
        ("cartella", Solo::Cartella), ("cartelle", Solo::Cartella),
        ("programma", Solo::App), ("programmi", Solo::App), ("applicazione", Solo::App), ("app", Solo::App),
        ("file", Solo::File), ("files", Solo::File),
    ] {
        if ha(&s, p) {
            if r.solo == Solo::Tutto {
                r.solo = solo;
            }
            togli(&mut s, p);
            tolte.push(p);
        }
    }
    let solo_parola = |s: &str| s.split_whitespace().filter(|p| !vuota(p)).count() == 1;
    let cat: &[(&str, Categoria)] = &[
        // prima i tipi piu' precisi: "il file compresso con le foto" e' uno zip
        ("zip", Categoria::Archivio), ("compresso", Categoria::Archivio), ("compressa", Categoria::Archivio),
        ("foto", Categoria::Immagine), ("fotografie", Categoria::Immagine), ("fotografia", Categoria::Immagine),
        ("immagini", Categoria::Immagine), ("immagine", Categoria::Immagine), ("fotine", Categoria::Immagine),
        ("video", Categoria::Video), ("filmati", Categoria::Video), ("filmato", Categoria::Video), ("filmini", Categoria::Video),
        ("musica", Categoria::Audio), ("canzoni", Categoria::Audio), ("canzone", Categoria::Audio), ("brani", Categoria::Audio),
        ("audio", Categoria::Audio), ("registrazione", Categoria::Audio), ("registrazioni", Categoria::Audio),
        ("documenti", Categoria::Documento), ("documento", Categoria::Documento), ("pdf", Categoria::Pdf),
        ("presentazione", Categoria::Presentazione), ("presentazioni", Categoria::Presentazione),
        // "foglio" da solo e' anche un foglio di carta: e' excel solo con "excel"/"calcolo"
    ];
    for (p, c) in cat {
        // "apri la musica" da solo e' l'app della musica, non i file
        // con "impostazioni"/"programma" sono nomi ("impostazioni audio", "il programma delle foto")
        if matches!(r.solo, Solo::Impostazione | Solo::App) {
            break;
        }
        if ha(&s, p) && !(r.apri && solo_parola(&s) && *p == "musica") {
            if r.categoria.is_none() {
                r.categoria = Some(*c);
            }
            togli(&mut s, p);
            tolte.push(p);
            if r.solo == Solo::Tutto {
                r.solo = Solo::File;
            }
        }
    }
    // "word"/"excel"/"powerpoint": da soli sono il programma, con "file/documento" il tipo di file
    let mut tipo_office: Option<&str> = None;
    for (p, c) in [("word", Categoria::Word), ("excel", Categoria::Excel), ("powerpoint", Categoria::Presentazione)] {
        if ha(&s, p) && (r.solo == Solo::File || r.categoria.is_some()) {
            r.categoria = Some(c);
            togli(&mut s, p);
            tipo_office = Some(p);
        }
    }

    // --- quando
    let oggi = adesso.div_euclid(86400) * 86400;
    let (anno, mese, _) = data_da_giorni(adesso.div_euclid(86400));
    let periodo = |dal: i64, al: i64| Some(Periodo { dal, al });
    let espressioni: Vec<(&str, Option<Periodo>)> = vec![
        ("l altro ieri", periodo(oggi - 2 * 86400, oggi - 86400 - 1)),
        ("altro ieri", periodo(oggi - 2 * 86400, oggi - 86400 - 1)),
        ("ieri", periodo(oggi - 86400, oggi - 1)),
        ("oggi", periodo(oggi, oggi + 86400 - 1)),
        ("stamattina", periodo(oggi, oggi + 86400 - 1)),
        ("questa settimana", periodo(oggi - 6 * 86400, oggi + 86400 - 1)),
        ("settimana scorsa", periodo(oggi - 14 * 86400, oggi - 7 * 86400 + 86400 - 1)),
        ("ultimi giorni", periodo(oggi - 7 * 86400, oggi + 86400 - 1)),
        ("questo mese", periodo(giorno(anno, mese, 1), fine_mese(anno, mese))),
        ("mese scorso", {
            let (y, m) = if mese == 1 { (anno - 1, 12) } else { (anno, mese - 1) };
            periodo(giorno(y, m, 1), fine_mese(y, m))
        }),
    ];
    for (p, per) in espressioni {
        if ha(&s, p) {
            r.periodo = per;
            togli(&mut s, p);
            break;
        }
    }
    // "tre giorni fa", "qualche giorno fa", "due settimane fa", "un mese fa", "due anni fa"
    let numero = |w: &str| -> Option<i64> {
        Some(match w {
            "un" | "uno" | "una" => 1, "due" => 2, "tre" => 3, "quattro" => 4, "cinque" => 5, "sei" => 6, "sette" => 7,
            "otto" => 8, "nove" => 9, "dieci" => 10, "qualche" | "pochi" | "alcuni" => -1,
            _ => w.parse::<i64>().ok().filter(|n| (1..=60).contains(n))?,
        })
    };
    let mut anno_rel: Option<i64> = None;
    {
        let parole: Vec<String> = s.split_whitespace().map(String::from).collect();
        for i in 0..parole.len().saturating_sub(2) {
            if parole[i + 2] != "fa" {
                continue;
            }
            let n = match numero(&parole[i]) {
                Some(n) => n,
                None => continue,
            };
            let u = parole[i + 1].as_str();
            let fatto = match u {
                "giorno" | "giorni" if n < 0 => { r.periodo = Some(Periodo { dal: oggi - 10 * 86400, al: oggi - 1 }); true }
                "giorno" | "giorni" => { r.periodo = Some(Periodo { dal: oggi - (n + 1) * 86400, al: oggi - (n - 1) * 86400 + 86400 - 1 }); true }
                "settimana" | "settimane" => {
                    let n = n.max(1);
                    r.periodo = Some(Periodo { dal: oggi - (n + 1) * 7 * 86400, al: oggi - (n - 1) * 7 * 86400 + 86400 - 1 });
                    true
                }
                "mese" | "mesi" => {
                    let n = n.max(1);
                    let (mut y, mut m) = (anno, mese as i64 - n);
                    while m < 1 { m += 12; y -= 1; }
                    r.periodo = Some(Periodo { dal: giorno(y, m as u32, 1), al: fine_mese(y, m as u32) });
                    true
                }
                "anno" | "anni" => { anno_rel = Some(anno - n.max(1)); true }
                _ => false,
            };
            if fatto {
                togli(&mut s, &format!("{} {} fa", parole[i], u));
                break;
            }
        }
    }
    for (p, y) in [("anno scorso", anno - 1), ("anno passato", anno - 1), ("quest anno", anno), ("questo anno", anno)] {
        if ha(&s, p) {
            anno_rel = Some(y);
            togli(&mut s, p);
        }
    }
    // feste: "natale scorso" e' l'ultimo passato
    for (p, ric) in RICORRENZE {
        if ha(&s, p) {
            r.ricorrenza = Some(*ric);
            // la parola resta: "natale" nel nome del file vale comunque
        }
    }
    let (_, _, oggi_g) = data_da_giorni(adesso.div_euclid(86400));
    if let Some(ric) = r.ricorrenza {
        if ["scorso", "scorsa", "passato", "passata"].iter().any(|w| ha(&s, w)) {
            let gia = (mese, oggi_g) >= ric.dal;
            anno_rel = Some(if gia { anno } else { anno - 1 });
        }
    }
    // "di dicembre", "dicembre 2023", "del 2023", "il 3 marzo", "luglio dell'anno scorso"
    if r.periodo.is_none() {
        let parole: Vec<String> = s.split_whitespace().map(String::from).collect();
        let anno_detto = parole.iter().filter_map(|p| p.parse::<i64>().ok()).find(|a| (1990..=2100).contains(a));
        if let Some((i, m)) = parole.iter().enumerate().find_map(|(i, p)| MESI.iter().position(|x| x == p).map(|m| (i, m as u32 + 1))) {
            // il giorno prima del mese: "il 3 marzo", "3 di marzo"
            let gi = if i >= 1 && parole[i - 1] == "di" && i >= 2 { i - 2 } else { i.wrapping_sub(1) };
            let giorno_detto = parole.get(gi).and_then(|p| p.parse::<u32>().ok()).filter(|d| (1..=31).contains(d));
            // senza anno: l'ultimo passato (a dicembre "di dicembre" e' questo)
            let passato = match giorno_detto {
                Some(d) => (m, d) <= (mese, oggi_g),
                None => m <= mese,
            };
            let y = anno_detto.or(anno_rel).unwrap_or(if passato { anno } else { anno - 1 });
            r.periodo = Some(match giorno_detto {
                Some(d) => Periodo { dal: giorno(y, m, d), al: giorno(y, m, d) + 86400 - 1 },
                None => Periodo { dal: giorno(y, m, 1), al: fine_mese(y, m) },
            });
            if giorno_detto.is_none() {
                r.nome_periodo.push(parole[i].clone());
            }
            togli(&mut s, &parole[i]);
            if let Some(d) = giorno_detto {
                togli(&mut s, &d.to_string());
            }
            if let Some(a) = anno_detto {
                togli(&mut s, &a.to_string());
                r.nome_periodo.push(a.to_string());
            }
        } else if let Some(a) = anno_detto.or(anno_rel) {
            r.periodo = Some(Periodo { dal: giorno(a, 1, 1), al: giorno(a + 1, 1, 1) - 1 });
            if anno_detto.is_some() {
                togli(&mut s, &a.to_string());
            }
            r.nome_periodo.push(a.to_string());
        }
    }
    // "il mese scorso", "questo mese": un mese intero vale anche come nome ("Estratto conto novembre 2026")
    if let Some(p) = r.periodo {
        if r.nome_periodo.is_empty() {
            let (y1, m1, d1) = data_da_giorni(p.dal.div_euclid(86400));
            let (y2, m2, _) = data_da_giorni(p.al.div_euclid(86400));
            if (y1, m1) == (y2, m2) && d1 == 1 && p.al >= fine_mese(y1, m1) - 86400 {
                const MESI: [&str; 12] = ["gennaio", "febbraio", "marzo", "aprile", "maggio", "giugno", "luglio", "agosto", "settembre", "ottobre", "novembre", "dicembre"];
                r.nome_periodo.push(MESI[m1 as usize - 1].to_string());
            }
        }
    }
    let mut parola_download = None;
    for p in ["scaricato", "scaricata", "scaricati", "scaricate", "scaricare", "download", "downloads", "arrivato", "arrivata"] {
        if ha(&s, p) {
            r.scaricato = true;
            togli(&mut s, p);
            if p.starts_with("download") {
                parola_download = Some(p);
            }
        }
    }
    for p in ["ultimo", "ultima", "ultimi", "ultime", "recente", "recenti", "piu recente", "nuovo", "nuova"] {
        if ha(&s, p) {
            r.recente = true;
            togli(&mut s, p);
        }
    }
    // parole che restano (senza quelle vuote e senza i verbi dentro la frase)
    for p in ["salvato", "salvata", "messo", "messa", "messi", "tenuto", "fatto", "fatta", "fatte", "fatti", "preso", "presa",
              "ricevuto", "ricevuta", "mandato", "mandata", "mandati", "scritto", "scritta", "trovare", "vedere", "aprire",
              "dove", "sta", "stanno", "scorso", "scorsa", "passato", "passata", "giorno", "quando", "quanto", "ero",
              "era", "avevo", "tengo", "teneva", "sul", "computer", "pc", "portatile", "finito", "finita", "finiti", "finite", "ancora", "poi", "adesso", "subito", "tipo",
              "come", "posso", "devo", "faccio", "fare", "si", "alza", "alzare", "abbassa", "abbassare", "cambia", "cambiare",
              "modifica", "modificare", "metti", "mettere", "attiva", "attivare", "disattiva", "disattivare", "accendere",
              "spegnere", "collegare", "collega", "configurare", "sistemare", "regolare", "regola", "funziona", "funzionano",
              "non", "va", "vanno", "piu", "meno", "un", "po", "vorrei", "voglio", "bisogno", "serve", "servono", "aggiungere",
              "aggiungi", "installare", "usare", "usa", "nuovo", "nuova", "altro", "altra"] {
        // "ricevuta" e' anche una parola da cercare: si toglie solo se segue "ho"
        if p == "ricevuta" && !s.contains(" ho ricevuta ") {
            continue;
        }
        togli(&mut s, p);
    }
    for p in s.split_whitespace() {
        if vuota(p) || (p.len() == 1 && !p.chars().all(|c| c.is_ascii_digit())) {
            continue;
        }
        r.parole.push(sinonimi(p));
    }
    // "apri i documenti", "apri le impostazioni", "le foto": la parola del tipo era il nome
    if r.parole.is_empty() && r.periodo.is_none() && !r.scaricato && !r.recente && parola_download.is_none() {
        if let Some(p) = tipo_office {
            // "i file word", "i documenti excel": la parola resta, e vale anche come tipo di file (restano file)
            r.parole.push(vec![p.to_string()]);
            r.categoria = None;
            if !matches!(r.solo, Solo::Impostazione | Solo::Cartella) {
                r.solo = Solo::File;
            }
        } else if let Some(p) = tolte.last() {
            r.parole.push(sinonimi(p));
            r.categoria = None;
            // "apri la cartella immagini": resta una cartella
            if !matches!(r.solo, Solo::Impostazione | Solo::Cartella) {
                r.solo = Solo::Tutto;
            }
        }
    }
    // "la cartella download", "apri download": e' il nome, non "scaricato"
    if let Some(p) = parola_download {
        if r.parole.is_empty() && r.categoria.is_none() && r.periodo.is_none() {
            r.parole.push(vec![p.to_string(), "scaricati".into()]);
            r.scaricato = false;
        }
    }
    r
}

#[cfg(test)]
mod test {
    use super::*;

    // martedi' 15 dicembre 2026, 10:00
    const ADESSO: i64 = 1_797_328_800;

    fn p(r: &Richiesta) -> Vec<String> {
        r.parole.iter().map(|v| v[0].clone()).collect()
    }

    #[test]
    fn una_lettera_sola() {
        // da sola e' la parola da cercare (anche quelle che in una frase sono vuote: "a", "e", "i", "o")
        for l in ["j", "v", "a", "e", "i", "o", "J"] {
            assert_eq!(p(&capisci(l, ADESSO)), vec![l.to_lowercase()], "{l}");
        }
        // dentro una frase resta fuori, come prima
        assert_eq!(p(&capisci("vitamina c", ADESSO)), vec!["vitamina"]);
        assert_eq!(p(&capisci("j k", ADESSO)), Vec::<String>::new());
        // due lettere: la parola, come prima
        assert_eq!(p(&capisci("jk", ADESSO)), vec!["jk"]);
    }

    #[test]
    fn date_civili() {
        assert_eq!(data_da_giorni(giorni_da_data(2026, 12, 15)), (2026, 12, 15));
        assert_eq!(data_da_giorni(ADESSO / 86400), (2026, 12, 15));
        assert_eq!(data_da_giorni(0), (1970, 1, 1));
    }

    #[test]
    fn foto_di_natale() {
        let r = capisci("Ehi Ghiotto, apri le foto di Natale", ADESSO);
        assert_eq!(r.categoria, Some(Categoria::Immagine));
        assert_eq!(p(&r), vec!["natale"]);
        assert_eq!(r.ricorrenza.map(|x| x.nome), Some("natale"));
    }

    #[test]
    fn pdf_scaricato_ieri() {
        let r = capisci("il pdf che ho scaricato ieri", ADESSO);
        assert_eq!(r.categoria, Some(Categoria::Pdf));
        assert!(r.scaricato);
        let per = r.periodo.unwrap();
        assert_eq!(data_da_giorni(per.dal / 86400), (2026, 12, 14));
        assert!(p(&r).is_empty());
    }

    #[test]
    fn dove_ho_messo() {
        let r = capisci("dove ho messo la carta d'identità?", ADESSO);
        assert_eq!(p(&r), vec!["carta", "identita"]);
    }

    #[test]
    fn apri_word_e_app() {
        let r = capisci("apri Word", ADESSO);
        assert!(r.apri);
        assert_eq!(r.categoria, None);
        assert_eq!(p(&r), vec!["word"]);
        let r = capisci("il documento word del contratto", ADESSO);
        assert_eq!(r.categoria, Some(Categoria::Word));
        assert_eq!(p(&r), vec!["contratto"]);
    }

    #[test]
    fn mese_e_anno() {
        let r = capisci("documenti di dicembre 2023", ADESSO);
        assert_eq!(r.categoria, Some(Categoria::Documento));
        let per = r.periodo.unwrap();
        assert_eq!(data_da_giorni(per.dal / 86400), (2023, 12, 1));
        assert_eq!(data_da_giorni(per.al / 86400), (2023, 12, 31));
        let r = capisci("le foto di agosto", ADESSO);
        assert_eq!(data_da_giorni(r.periodo.unwrap().dal / 86400), (2026, 8, 1));
    }

    #[test]
    fn impostazioni() {
        let r = capisci("apri le impostazioni del wifi", ADESSO);
        assert_eq!(r.solo, Solo::Impostazione);
        assert_eq!(p(&r), vec!["wifi"]);
    }

    #[test]
    fn conti() {
        assert_eq!(conto("230 per 12"), Some(2760.0));
        assert_eq!(conto("15 + 7 * 2"), Some(29.0));
        assert_eq!(conto("100 diviso 4"), Some(25.0));
        assert_eq!(conto("20 percento di 150"), Some(30.0));
        assert_eq!(conto("bolletta luce"), None);
    }
}
