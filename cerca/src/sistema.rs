//! App installate (menu Start e Store) e impostazioni di Windows, con i nomi che si dicono a voce.

use crate::indice::{Indice, Tipo};
use crate::testo::normalizza;
use std::path::Path;

/// (nome mostrato, altri modi di chiamarla, cosa aprire)
pub const IMPOSTAZIONI: &[(&str, &str, &str)] = &[
    ("Wi-Fi", "wifi wireless rete senza fili internet connessione", "ms-settings:network-wifi"),
    ("Rete e Internet", "rete internet connessione ethernet cavo", "ms-settings:network"),
    ("Bluetooth e dispositivi", "bluetooth cuffie auricolari mouse tastiera dispositivi", "ms-settings:bluetooth"),
    ("Stampanti e scanner", "stampante stampanti scanner stampare", "ms-settings:printers"),
    ("Schermo", "schermo display monitor risoluzione luminosita scala grandezza testo", "ms-settings:display"),
    ("Luce notturna", "luce notturna luce blu occhi", "ms-settings:nightlight"),
    ("Suono", "suono audio volume altoparlanti casse microfono", "ms-settings:sound"),
    ("Microfono (privacy)", "microfono permesso privacy", "ms-settings:privacy-microphone"),
    ("Fotocamera (privacy)", "fotocamera webcam telecamera permesso privacy", "ms-settings:privacy-webcam"),
    ("Notifiche", "notifiche avvisi non disturbare", "ms-settings:notifications"),
    ("Alimentazione e batteria", "batteria alimentazione risparmio energia spegnimento sospensione", "ms-settings:powersleep"),
    ("Archiviazione", "spazio disco memoria archiviazione pulizia liberare spazio", "ms-settings:storagesense"),
    ("Sfondo", "sfondo desktop immagine sfondo", "ms-settings:personalization-background"),
    ("Colori e tema", "colori tema scuro chiaro modalita scura", "ms-settings:colors"),
    ("Schermata di blocco", "schermata blocco", "ms-settings:lockscreen"),
    ("Barra delle applicazioni", "barra applicazioni barra in basso", "ms-settings:taskbar"),
    ("Caratteri", "caratteri font", "ms-settings:fonts"),
    ("App installate", "app installate programmi disinstallare rimuovere programma disinstalla", "ms-settings:appsfeatures"),
    ("App predefinite", "app predefinite programma predefinito aprire con", "ms-settings:defaultapps"),
    ("App di avvio", "avvio automatico esecuzione automatica", "ms-settings:startupapps"),
    ("Account", "account utente profilo", "ms-settings:yourinfo"),
    ("Opzioni di accesso", "password pin accesso impronta riconoscimento facciale", "ms-settings:signinoptions"),
    ("Posta e account", "account email posta", "ms-settings:emailandaccounts"),
    ("Data e ora", "data ora orologio fuso orario", "ms-settings:dateandtime"),
    ("Lingua e area geografica", "lingua italiano regione tastiera lingua", "ms-settings:regionlanguage"),
    ("Riconoscimento vocale", "voce riconoscimento vocale parlato", "ms-settings:speech"),
    ("Accessibilita", "accessibilita ingrandimento lente testo grande assistente vista", "ms-settings:easeofaccess"),
    ("Dimensioni del testo", "testo grande caratteri grandi scritte grandi ingrandire testo", "ms-settings:easeofaccess-display"),
    ("Lente di ingrandimento", "lente ingrandimento zoom", "ms-settings:easeofaccess-magnifier"),
    ("Puntatore del mouse", "puntatore mouse freccia cursore", "ms-settings:easeofaccess-mousepointer"),
    ("Mouse", "mouse velocita doppio clic", "ms-settings:mousetouchpad"),
    ("Tastiera", "tastiera tasti", "ms-settings:typing"),
    ("Windows Update", "aggiornamenti update aggiornare windows", "ms-settings:windowsupdate"),
    ("Sicurezza di Windows", "sicurezza antivirus defender virus protezione controllo scansione", "windowsdefender:"),
    ("Backup", "backup copia sicurezza", "ms-settings:backup"),
    ("Ripristino", "ripristino ripristinare reimpostare", "ms-settings:recovery"),
    ("Informazioni sul sistema", "informazioni sistema computer versione windows nome pc", "ms-settings:about"),
    ("Privacy e sicurezza", "privacy", "ms-settings:privacy"),
    ("Posizione", "posizione gps localizzazione", "ms-settings:privacy-location"),
    ("Modalita aereo", "aereo modalita aereo", "ms-settings:network-airplanemode"),
    ("VPN", "vpn", "ms-settings:network-vpn"),
    ("Hotspot", "hotspot condividere connessione", "ms-settings:network-mobilehotspot"),
    ("Proiettare (secondo schermo)", "secondo schermo proiettare televisore tv duplicare", "ms-settings:project"),
    ("Telefono collegato", "telefono cellulare collegamento", "ms-settings:mobile-devices"),
    ("Giochi", "giochi game", "ms-settings:gaming-gamebar"),
    ("Impostazioni", "impostazioni", "ms-settings:"),
];

/// Programmi di Windows che si chiamano con nomi di tutti i giorni.
pub const APP_DI_SISTEMA: &[(&str, &str, &str)] = &[
    ("Esplora file", "esplora risorse file explorer gestione file", "explorer.exe"),
    ("Questo PC", "questo pc computer risorse del computer dischi", "shell:MyComputerFolder"),
    ("Cestino", "cestino spazzatura file eliminati", "shell:RecycleBinFolder"),
    ("Download", "scaricati download cartella download", "shell:Downloads"),
    ("Documenti", "documenti cartella documenti", "shell:Personal"),
    ("Immagini", "immagini foto cartella immagini", "shell:My Pictures"),
    ("Desktop", "desktop scrivania", "shell:Desktop"),
    ("Pannello di controllo", "pannello controllo", "control.exe"),
    ("Gestione attivita", "gestione attivita task manager programmi bloccati bloccato", "taskmgr.exe"),
    ("Blocco note", "blocco note notepad appunti testo", "notepad.exe"),
    ("Calcolatrice", "calcolatrice calcoli conti calculator", "calc.exe"),
    ("Paint", "paint disegno disegnare", "mspaint.exe"),
    ("Prompt dei comandi", "prompt comandi cmd terminale", "cmd.exe"),
    ("Strumento di cattura", "cattura screenshot foto dello schermo schermata", "ms-screenclip:"),
    ("Tastiera su schermo", "tastiera su schermo", "osk.exe"),
    ("Pulizia disco", "pulizia disco", "cleanmgr.exe"),
];

/// Una voce con altri nomi (cercabili, ma mostrata col suo nome).
pub fn aggiungi(ix: &mut Indice, nome: &str, alias: &str, tipo: Tipo, apri: &str) {
    ix.aggiungi("", nome, tipo, 0, 0, apri);
    if !alias.is_empty() {
        if let Some(v) = ix.voci.last_mut() {
            v.norm = format!("{}{} ", v.norm, normalizza(alias)).into();
            v.maschera = crate::testo::maschera(&v.norm);
        }
    }
}

pub fn carica_impostazioni(ix: &mut Indice) {
    ix.togli_tipo(Tipo::Impostazione);
    for (n, a, u) in IMPOSTAZIONI {
        aggiungi(ix, n, a, Tipo::Impostazione, u);
    }
}

/// App dal menu Start: (nome, cosa aprire). `fonte` e' l'elenco gia' letto (dalla cache o da Windows).
pub fn carica_app(ix: &mut Indice, app: &[(String, String)]) {
    ix.togli_tipo(Tipo::App);
    for (n, a, u) in APP_DI_SISTEMA {
        aggiungi(ix, n, a, Tipo::App, u);
    }
    for (nome, apri) in app {
        let l = nome.to_lowercase();
        // le voci che non sono programmi da aprire
        if l.contains("uninstall") || l.contains("disinstall") || l.contains("readme") || l.contains("leggimi") || l.contains("help") {
            continue;
        }
        aggiungi(ix, nome, alias_app(&l), Tipo::App, apri);
    }
}

/// Modi di chiamare le app famose.
fn alias_app(l: &str) -> &'static str {
    if l.contains("chrome") || l.contains("edge") || l.contains("firefox") || l.contains("opera") || l.contains("brave") {
        "browser internet navigatore navigare"
    } else if l.contains("thunderbird") || l.contains("outlook") {
        "posta email mail"
    } else if l == "word" || l.contains("winword") {
        "scrivere lettera documento"
    } else if l == "excel" {
        "tabelle foglio calcolo"
    } else if l.contains("whatsapp") {
        "whatsapp messaggi"
    } else if l.contains("spotify") || l.contains("lettore multimediale") || l.contains("media player") {
        "musica canzoni"
    } else if l.contains("foto") || l == "photos" {
        "foto immagini"
    } else if l.contains("acrobat") || l.contains("pdf") {
        "pdf"
    } else if l.contains("solitar") || l.contains("mahjong") || l.contains("scacchi") || l.contains("chess") || l.contains("minesweeper") || l.contains("campo minato") {
        "gioco giochi giocare carte"
    } else if l.contains("skype") || l.contains("teams") || l.contains("zoom") {
        "videochiamata chiamata"
    } else {
        ""
    }
}

/// Legge le app del menu Start da Windows (anche quelle dello Store). Lento (1-3 s): si fa in sottofondo.
#[cfg(windows)]
pub fn leggi_app_da_windows() -> Vec<(String, String)> {
    use std::os::windows::process::CommandExt;
    let mut v = vec![];
    let out = std::process::Command::new("powershell")
        .args(["-NoProfile", "-NonInteractive", "-Command", "[Console]::OutputEncoding=[Text.Encoding]::UTF8; Get-StartApps | ConvertTo-Json -Compress"])
        .creation_flags(0x0800_0000) // senza finestra
        .output();
    if let Ok(o) = out {
        if let Ok(j) = serde_json::from_slice::<serde_json::Value>(&o.stdout) {
            let elenco = if j.is_array() { j.as_array().cloned().unwrap_or_default() } else { vec![j] };
            for a in elenco {
                if let (Some(n), Some(id)) = (a["Name"].as_str(), a["AppID"].as_str()) {
                    v.push((n.to_string(), format!("shell:AppsFolder\\{id}")));
                }
            }
        }
    }
    if v.is_empty() {
        // riserva: i collegamenti del menu Start
        for base in [std::env::var("ProgramData").ok().map(|p| format!("{p}\\Microsoft\\Windows\\Start Menu\\Programs")),
                     std::env::var("APPDATA").ok().map(|p| format!("{p}\\Microsoft\\Windows\\Start Menu\\Programs"))]
            .into_iter()
            .flatten()
        {
            collegamenti(Path::new(&base), &mut v, 0);
        }
    }
    v
}

#[cfg(not(windows))]
pub fn leggi_app_da_windows() -> Vec<(String, String)> {
    vec![]
}

#[allow(dead_code)]
fn collegamenti(dir: &Path, v: &mut Vec<(String, String)>, livello: u32) {
    if livello > 3 {
        return;
    }
    if let Ok(it) = std::fs::read_dir(dir) {
        for e in it.flatten() {
            let p = e.path();
            if p.is_dir() {
                collegamenti(&p, v, livello + 1);
            } else if let Some(ext) = p.extension().and_then(|e| e.to_str()) {
                if ext.eq_ignore_ascii_case("lnk") || ext.eq_ignore_ascii_case("url") {
                    if let Some(n) = p.file_stem().and_then(|s| s.to_str()) {
                        v.push((n.to_string(), p.to_string_lossy().to_string()));
                    }
                }
            }
        }
    }
}

#[cfg(test)]
mod test {
    use super::*;
    use crate::linguaggio::capisci;

    fn ix() -> Indice {
        let mut ix = Indice::default();
        carica_impostazioni(&mut ix);
        carica_app(&mut ix, &[
            ("Google Chrome".into(), "shell:AppsFolder\\Chrome".into()),
            ("Word".into(), "shell:AppsFolder\\Word".into()),
            ("Excel".into(), "shell:AppsFolder\\Excel".into()),
            ("Mozilla Thunderbird".into(), "shell:AppsFolder\\Thunderbird".into()),
            ("WhatsApp".into(), "shell:AppsFolder\\WhatsApp".into()),
            ("Uninstall Chrome".into(), "x".into()),
        ]);
        ix
    }

    fn primo(ix: &Indice, q: &str) -> String {
        ix.cerca(&capisci(q, 0), 0, 3).first().map(|r| r.nome.clone()).unwrap_or_default()
    }

    #[test]
    fn modi_di_dire() {
        let ix = ix();
        for (q, atteso) in [
            ("apri internet", "Google Chrome"),
            ("apri il browser", "Google Chrome"),
            ("apri chrome", "Google Chrome"),
            ("apri word", "Word"),
            ("excel", "Excel"),
            ("apri la posta", "Mozilla Thunderbird"),
            ("apri whatsapp", "WhatsApp"),
            ("impostazioni del wifi", "Wi-Fi"),
            ("come si alza il volume", "Suono"),
            ("stampante", "Stampanti e scanner"),
            ("apri il cestino", "Cestino"),
            ("disinstallare un programma", "App installate"),
            ("aggiornamenti di windows", "Windows Update"),
            ("ingrandire il testo", "Dimensioni del testo"),
            ("calcolatrice", "Calcolatrice"),
            ("apri il blocco note", "Blocco note"),
            ("la cartella download", "Download"),
            ("il computer si e bloccato", "Gestione attivita"),
        ] {
            assert_eq!(primo(&ix, q), atteso, "{q}");
        }
    }
}
