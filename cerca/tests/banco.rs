//! Banco di prova: il computer di un papa' (file veri + tanto rumore) e richieste come si dicono a voce.
//! Ogni richiesta ha il risultato giusto: deve essere il primo (o almeno tra i primi 3).

use ghiotto_cerca::indice::{Indice, Tipo};
use ghiotto_cerca::linguaggio::{capisci, giorni_da_data};
use ghiotto_cerca::sistema;

const ADESSO: i64 = 1_797_328_800; // martedi' 15/12/2026 10:00
const U: &str = "C:\\Users\\Mario";

fn g(y: i64, m: u32, d: u32) -> i64 {
    giorni_da_data(y, m, d) * 86400 + 11 * 3600
}

fn pc() -> Indice {
    let mut ix = Indice::default();
    let doc = format!("{U}\\Documents");
    let dl = format!("{U}\\Downloads");
    let img = format!("{U}\\Pictures");
    let desk = format!("{U}\\Desktop");
    let f = |ix: &mut Indice, c: &str, n: &str, t: i64| ix.aggiungi(c, n, Tipo::File, t, 120_000, "");
    let d = |ix: &mut Indice, c: &str, n: &str, t: i64| ix.aggiungi(c, n, Tipo::Cartella, t, 0, "");

    // --- i file veri (quelli da trovare)
    d(&mut ix, &doc, "Bollette", g(2026, 11, 3));
    f(&mut ix, &format!("{doc}\\Bollette"), "Bolletta Enel luce novembre 2026.pdf", g(2026, 11, 20));
    f(&mut ix, &format!("{doc}\\Bollette"), "Bolletta Enel luce ottobre 2026.pdf", g(2026, 10, 18));
    f(&mut ix, &format!("{doc}\\Bollette"), "fattura_gas_ENI_2026_09.pdf", g(2026, 9, 25));
    f(&mut ix, &format!("{doc}\\Bollette"), "Acqua - Acea 2026 terzo trimestre.pdf", g(2026, 10, 2));
    f(&mut ix, &format!("{doc}\\Bollette"), "TIM fattura telefono dicembre.pdf", g(2026, 12, 5));
    d(&mut ix, &doc, "Casa", g(2025, 2, 1));
    f(&mut ix, &format!("{doc}\\Casa"), "Contratto affitto box via Verdi.pdf", g(2023, 3, 10));
    f(&mut ix, &format!("{doc}\\Casa"), "Verbale assemblea condominio 2026.docx", g(2026, 5, 20));
    f(&mut ix, &format!("{doc}\\Casa"), "Rogito notaio Bianchi.pdf", g(2004, 6, 15));
    f(&mut ix, &format!("{doc}\\Casa"), "IMU 2026 F24.pdf", g(2026, 6, 10));
    f(&mut ix, &format!("{doc}\\Casa"), "Manuale lavatrice Bosch Serie 6.pdf", g(2021, 1, 7));
    f(&mut ix, &format!("{doc}\\Casa"), "garanzia frigorifero.jpg", g(2022, 8, 8));
    d(&mut ix, &doc, "Salute", g(2026, 1, 1));
    f(&mut ix, &format!("{doc}\\Salute"), "Referto analisi del sangue 2026-10-12.pdf", g(2026, 10, 12));
    f(&mut ix, &format!("{doc}\\Salute"), "Esito ecografia addome.pdf", g(2025, 4, 3));
    f(&mut ix, &format!("{doc}\\Salute"), "Ricetta cardiologo Dott Rossi.pdf", g(2026, 11, 2));
    f(&mut ix, &format!("{doc}\\Salute"), "Certificato vaccinale COVID.pdf", g(2021, 7, 1));
    f(&mut ix, &format!("{doc}\\Salute"), "Tessera sanitaria fronte retro.jpg", g(2020, 2, 2));
    d(&mut ix, &doc, "Documenti personali", g(2022, 1, 1));
    f(&mut ix, &format!("{doc}\\Documenti personali"), "Carta d'identità Mario.jpg", g(2022, 3, 3));
    f(&mut ix, &format!("{doc}\\Documenti personali"), "Patente di guida.pdf", g(2019, 5, 5));
    f(&mut ix, &format!("{doc}\\Documenti personali"), "Codice fiscale.png", g(2019, 5, 5));
    f(&mut ix, &format!("{doc}\\Documenti personali"), "Passaporto scansione.pdf", g(2018, 9, 9));
    d(&mut ix, &doc, "Banca", g(2026, 1, 1));
    f(&mut ix, &format!("{doc}\\Banca"), "Estratto conto Intesa novembre 2026.pdf", g(2026, 12, 2));
    f(&mut ix, &format!("{doc}\\Banca"), "Estratto conto Intesa ottobre 2026.pdf", g(2026, 11, 2));
    f(&mut ix, &format!("{doc}\\Banca"), "Mutuo piano ammortamento.xlsx", g(2015, 1, 1));
    f(&mut ix, &format!("{doc}\\Banca"), "Dichiarazione dei redditi 730 2026.pdf", g(2026, 7, 15));
    f(&mut ix, &format!("{doc}\\Banca"), "Spese mediche 2025.xlsx", g(2026, 2, 1));
    d(&mut ix, &doc, "Auto", g(2026, 1, 1));
    f(&mut ix, &format!("{doc}\\Auto"), "Assicurazione auto Unipol 2026.pdf", g(2026, 3, 1));
    f(&mut ix, &format!("{doc}\\Auto"), "Libretto Fiat Panda.pdf", g(2017, 3, 1));
    f(&mut ix, &format!("{doc}\\Auto"), "Multa Comune di Roma.pdf", g(2026, 9, 1));
    f(&mut ix, &format!("{doc}\\Auto"), "Bollo auto 2026.pdf", g(2026, 1, 30));
    f(&mut ix, &doc, "Lettera all'avvocato Ferri.docx", g(2026, 11, 28));
    f(&mut ix, &doc, "Ricette della nonna.docx", g(2012, 12, 12));
    f(&mut ix, &doc, "Ricetta tiramisù.txt", g(2016, 4, 4));
    f(&mut ix, &doc, "Elenco telefoni parenti.xlsx", g(2024, 1, 20));
    f(&mut ix, &doc, "Testamento bozza.docx", g(2025, 10, 1));
    f(&mut ix, &doc, "Pensione INPS CU 2026.pdf", g(2026, 3, 15));
    f(&mut ix, &doc, "Cedolino pensione novembre.pdf", g(2026, 11, 30));
    f(&mut ix, &doc, "Discorso matrimonio Giulia.docx", g(2019, 6, 1));
    f(&mut ix, &doc, "Presentazione viaggio Sicilia.pptx", g(2023, 9, 30));
    f(&mut ix, &doc, "Albero genealogico famiglia.pdf", g(2020, 12, 1));
    f(&mut ix, &doc, "Password.txt", g(2024, 2, 2));
    // scaricati
    f(&mut ix, &dl, "biglietto_treno_Roma_Milano.pdf", ADESSO - 86400);
    f(&mut ix, &dl, "Prenotazione visita oculistica CUP.pdf", ADESSO - 3 * 86400);
    f(&mut ix, &dl, "Orari farmacia di turno.pdf", ADESSO - 20 * 86400);
    f(&mut ix, &dl, "ChromeSetup.exe", ADESSO - 200 * 86400);
    f(&mut ix, &dl, "modulo_rimborso_spese.docx", ADESSO - 9 * 86400);
    f(&mut ix, &dl, "foto_cena_classe.zip", ADESSO - 30 * 86400);
    // foto
    for (cartella, base, y, m, dd, n) in [
        ("Natale 2025", "IMG_20251225_", 2025, 12, 25, 40),
        ("Vacanze Sardegna 2024", "DSC_", 2024, 8, 10, 60),
        ("Matrimonio Giulia", "IMG_20190601_", 2019, 6, 1, 30),
        ("Compleanno nipote Luca", "IMG_20260412_", 2026, 4, 12, 20),
    ] {
        d(&mut ix, &img, cartella, g(y, m, dd));
        for k in 0..n {
            f(&mut ix, &format!("{img}\\{cartella}"), &format!("{base}{:06}.jpg", 100_000 + k), g(y, m, dd));
        }
    }
    // foto del telefono senza cartella: la data e' solo nel nome
    d(&mut ix, &img, "Telefono", g(2026, 12, 1));
    for (y, m, dd) in [(2024, 12, 24), (2024, 12, 25), (2025, 7, 20), (2025, 8, 15), (2026, 3, 3), (2026, 12, 14)] {
        for k in 0..15 {
            f(&mut ix, &format!("{img}\\Telefono"), &format!("IMG_{y}{m:02}{dd:02}_{:06}.jpg", 120_000 + k * 7), g(2026, 12, 1));
        }
    }
    for k in 0..200 {
        f(&mut ix, &format!("{img}\\WhatsApp Images"), &format!("IMG-2026{:02}{:02}-WA{:04}.jpg", 1 + k % 11, 1 + k % 27, k), g(2026, 1 + k % 11, 1 + (k % 27) as u32));
    }
    f(&mut ix, &desk, "Gatto Ghiotto.lnk", g(2026, 12, 1));
    f(&mut ix, &desk, "Lista della spesa.txt", ADESSO - 2 * 3600);
    f(&mut ix, &desk, "Video nipotini al mare.mp4", g(2025, 8, 2));
    f(&mut ix, &format!("{U}\\Music"), "Lucio Battisti - Emozioni.mp3", g(2010, 1, 1));
    f(&mut ix, &format!("{U}\\Music"), "Mina - Grande grande grande.mp3", g(2010, 1, 1));
    f(&mut ix, &format!("{U}\\Videos"), "Filmino comunione Luca 2023.mp4", g(2023, 5, 20));
    f(&mut ix, "D:\\Archivio\\Lavoro", "Relazione tecnica cantiere 1998.doc", g(1998, 5, 5));
    f(&mut ix, "D:\\Archivio\\Lavoro", "Preventivo ristrutturazione bagno.xlsx", g(2022, 4, 4));
    d(&mut ix, "D:\\", "Archivio", g(2022, 1, 1));
    d(&mut ix, "D:\\Archivio", "Lavoro", g(2022, 1, 1));

    // --- rumore: programmi, librerie, cache, tante foto e documenti di altro
    let tecnici = ["setup", "update", "config", "resources", "manifest", "license", "readme", "helper", "service", "driver",
        "runtime", "library", "plugin", "locale", "icon", "theme", "cache", "index", "data", "core", "bolletta_template",
        "lettera_modello", "patente_icona", "contratto_tipo", "word_addin", "excel_addin", "foto_editor", "natale_theme"];
    let est = ["dll", "exe", "json", "xml", "png", "dat", "js", "css", "ico", "mui", "pak", "bin", "html"];
    let mut x: u64 = 7;
    let mut rnd = || {
        x ^= x << 13;
        x ^= x >> 7;
        x ^= x << 17;
        x
    };
    for k in 0..150_000 {
        let c = format!("C:\\Program Files\\Prog{}\\modulo{}", rnd() % 300, rnd() % 20);
        let n = format!("{}_{}{}.{}", tecnici[(rnd() % 28) as usize], tecnici[(rnd() % 28) as usize], k % 100, est[(rnd() % 13) as usize]);
        ix.aggiungi(&c, &n, Tipo::File, g(2024, 1, 1), 5000, "");
    }
    let altri = ["appunti", "documento", "scansione", "nuovo", "copia", "bozza", "elenco", "foglio", "nota", "file", "senza titolo"];
    for k in 0..30_000 {
        let c = format!("{U}\\Documents\\Vecchi\\Cartella {}", rnd() % 200);
        let n = format!("{} {}.{}", altri[(rnd() % 11) as usize], k, ["docx", "pdf", "txt", "xlsx", "jpg"][(rnd() % 5) as usize]);
        ix.aggiungi(&c, &n, Tipo::File, g(2010 + (rnd() % 14) as i64, 1 + (rnd() % 12) as u32, 1 + (rnd() % 28) as u32), 8000, "");
    }
    sistema::carica_impostazioni(&mut ix);
    sistema::carica_app(&mut ix, &[
        ("Google Chrome".into(), "shell:AppsFolder\\Chrome".into()),
        ("Microsoft Edge".into(), "shell:AppsFolder\\MSEdge".into()),
        ("Word".into(), "shell:AppsFolder\\Microsoft.Office.WINWORD.EXE.15".into()),
        ("Excel".into(), "shell:AppsFolder\\Microsoft.Office.EXCEL.EXE.15".into()),
        ("PowerPoint".into(), "shell:AppsFolder\\Microsoft.Office.POWERPNT.EXE.15".into()),
        ("Mozilla Thunderbird".into(), "shell:AppsFolder\\Thunderbird".into()),
        ("WhatsApp".into(), "shell:AppsFolder\\WhatsApp".into()),
        ("Foto".into(), "shell:AppsFolder\\Microsoft.Windows.Photos".into()),
        ("Lettore multimediale".into(), "shell:AppsFolder\\Microsoft.ZuneMusic".into()),
        ("Adobe Acrobat Reader".into(), "shell:AppsFolder\\Acrobat".into()),
        ("Solitario".into(), "shell:AppsFolder\\Solitaire".into()),
        ("Skype".into(), "shell:AppsFolder\\Skype".into()),
        ("Zoom".into(), "shell:AppsFolder\\Zoom".into()),
        ("VLC media player".into(), "shell:AppsFolder\\VLC".into()),
        ("Ghiotto".into(), "D:\\Ghiotto\\Ghiotto.exe".into()),
        ("Impostazioni".into(), "shell:AppsFolder\\windows.immersivecontrolpanel".into()),
    ]);
    ix
}

/// (richiesta, cosa deve uscire: un pezzo del nome, oppure "cartella:<pezzo del percorso>" per le foto)
const CASI: &[(&str, &str)] = &[
    // nomi semplici, detti male, con errori
    ("bolletta della luce", "Bolletta Enel luce novembre 2026.pdf"),
    ("la bolletta della luce di ottobre", "Bolletta Enel luce ottobre 2026.pdf"),
    ("boletta luce", "Bolletta Enel luce novembre 2026.pdf"),
    ("la fattura del gas", "fattura_gas_ENI_2026_09.pdf"),
    ("la bolletta del gas", "fattura_gas_ENI_2026_09.pdf"),
    ("la bolletta dell'acqua", "Acqua - Acea 2026 terzo trimestre.pdf"),
    ("la bolletta del telefono", "TIM fattura telefono dicembre.pdf"),
    ("il contratto del box", "Contratto affitto box via Verdi.pdf"),
    ("contratto d'affitto", "Contratto affitto box via Verdi.pdf"),
    ("il verbale del condominio", "Verbale assemblea condominio 2026.docx"),
    ("l'assemblea condominiale", "Verbale assemblea condominio 2026.docx"),
    ("il rogito", "Rogito notaio Bianchi.pdf"),
    ("il rogito del notaio", "Rogito notaio Bianchi.pdf"),
    ("l'imu", "IMU 2026 F24.pdf"),
    ("f24", "IMU 2026 F24.pdf"),
    ("il manuale della lavatrice", "Manuale lavatrice Bosch Serie 6.pdf"),
    ("le istruzioni della lavatrice", "Manuale lavatrice Bosch Serie 6.pdf"),
    ("la garanzia del frigo", "garanzia frigorifero.jpg"),
    ("le analisi del sangue", "Referto analisi del sangue 2026-10-12.pdf"),
    ("il referto delle analisi", "Referto analisi del sangue 2026-10-12.pdf"),
    ("l'ecografia", "Esito ecografia addome.pdf"),
    ("la ricetta del cardiologo", "Ricetta cardiologo Dott Rossi.pdf"),
    ("il certificato del vaccino", "Certificato vaccinale COVID.pdf"),
    ("la tessera sanitaria", "Tessera sanitaria fronte retro.jpg"),
    ("la carta d'identità", "Carta d'identità Mario.jpg"),
    ("carta di identita", "Carta d'identità Mario.jpg"),
    ("la carta identità", "Carta d'identità Mario.jpg"),
    ("la patente", "Patente di guida.pdf"),
    ("il codice fiscale", "Codice fiscale.png"),
    ("il passaporto", "Passaporto scansione.pdf"),
    ("l'estratto conto", "Estratto conto Intesa novembre 2026.pdf"),
    ("l'ultimo estratto conto", "Estratto conto Intesa novembre 2026.pdf"),
    ("l'estratto conto di ottobre", "Estratto conto Intesa ottobre 2026.pdf"),
    ("il mutuo", "Mutuo piano ammortamento.xlsx"),
    ("il 730", "Dichiarazione dei redditi 730 2026.pdf"),
    ("la dichiarazione dei redditi", "Dichiarazione dei redditi 730 2026.pdf"),
    ("le spese mediche", "Spese mediche 2025.xlsx"),
    ("l'assicurazione della macchina", "Assicurazione auto Unipol 2026.pdf"),
    ("assicurazione auto", "Assicurazione auto Unipol 2026.pdf"),
    ("il libretto della panda", "Libretto Fiat Panda.pdf"),
    ("la multa", "Multa Comune di Roma.pdf"),
    ("il bollo dell'auto", "Bollo auto 2026.pdf"),
    ("la lettera all'avvocato", "Lettera all'avvocato Ferri.docx"),
    ("la lettera per l'avvocato ferri", "Lettera all'avvocato Ferri.docx"),
    ("le ricette della nonna", "Ricette della nonna.docx"),
    ("la ricetta del tiramisù", "Ricetta tiramisù.txt"),
    ("ricetta tiramisu", "Ricetta tiramisù.txt"),
    ("i numeri di telefono dei parenti", "Elenco telefoni parenti.xlsx"),
    ("il testamento", "Testamento bozza.docx"),
    ("la cu della pensione", "Pensione INPS CU 2026.pdf"),
    ("il cedolino della pensione", "Cedolino pensione novembre.pdf"),
    ("il discorso per il matrimonio di giulia", "Discorso matrimonio Giulia.docx"),
    ("la presentazione del viaggio in sicilia", "Presentazione viaggio Sicilia.pptx"),
    ("l'albero genealogico", "Albero genealogico famiglia.pdf"),
    ("il file delle password", "Password.txt"),
    ("la lista della spesa", "Lista della spesa.txt"),
    ("la relazione del cantiere", "Relazione tecnica cantiere 1998.doc"),
    ("il preventivo del bagno", "Preventivo ristrutturazione bagno.xlsx"),
    // scaricati, date
    ("il biglietto del treno", "biglietto_treno_Roma_Milano.pdf"),
    ("il pdf che ho scaricato ieri", "biglietto_treno_Roma_Milano.pdf"),
    ("l'ultimo file scaricato", "biglietto_treno_Roma_Milano.pdf"),
    ("la prenotazione della visita oculistica", "Prenotazione visita oculistica CUP.pdf"),
    ("la prenotazione dell'oculista", "Prenotazione visita oculistica CUP.pdf"),
    ("gli orari della farmacia", "Orari farmacia di turno.pdf"),
    ("il modulo per il rimborso", "modulo_rimborso_spese.docx"),
    ("il documento word che ho scaricato", "modulo_rimborso_spese.docx"),
    // foto e video
    ("le foto di natale", "cartella:Natale 2025"),
    ("foto di natale 2025", "cartella:Natale 2025"),
    ("le foto delle vacanze in sardegna", "cartella:Vacanze Sardegna 2024"),
    ("le foto della sardegna", "cartella:Vacanze Sardegna 2024"),
    ("le foto del matrimonio di giulia", "cartella:Matrimonio Giulia"),
    ("le foto del compleanno di luca", "cartella:Compleanno nipote Luca"),
    ("foto del compleanno del nipote", "cartella:Compleanno nipote Luca"),
    ("le foto di natale 2024", "IMG_20241225_"),
    ("le foto di ferragosto", "IMG_20250815_"),
    ("le foto di ieri", "IMG_20261214_"),
    ("il video dei nipotini al mare", "Video nipotini al mare.mp4"),
    ("il filmino della comunione", "Filmino comunione Luca 2023.mp4"),
    ("emozioni di battisti", "Lucio Battisti - Emozioni.mp3"),
    ("la canzone di mina", "Mina - Grande grande grande.mp3"),
    // cartelle
    ("la cartella delle bollette", "Bollette"),
    ("apri la cartella archivio", "Archivio"),
    ("la cartella download", "Download"),
    ("apri i documenti", "Documenti"),
    // app
    ("apri chrome", "Google Chrome"),
    ("apri internet", "Google Chrome"),
    ("apri word", "Word"),
    ("apri excel", "Excel"),
    ("apri powerpoint", "PowerPoint"),
    ("apri la posta", "Mozilla Thunderbird"),
    ("apri thunderbird", "Mozilla Thunderbird"),
    ("apri whatsapp", "WhatsApp"),
    ("apri il solitario", "Solitario"),
    ("voglio giocare a solitario", "Solitario"),
    ("apri zoom", "Zoom"),
    ("apri skype", "Skype"),
    ("apri la calcolatrice", "Calcolatrice"),
    ("apri il blocco note", "Blocco note"),
    ("apri il cestino", "Cestino"),
    ("apri acrobat", "Adobe Acrobat Reader"),
    ("apri vlc", "VLC media player"),
    ("apri esplora file", "Esplora file"),
    ("apri il pannello di controllo", "Pannello di controllo"),
    ("il computer si è bloccato", "Gestione attivita"),
    // impostazioni
    ("impostazioni del wifi", "Wi-Fi"),
    ("apri le impostazioni del wi-fi", "Wi-Fi"),
    ("collegare il bluetooth", "Bluetooth e dispositivi"),
    ("collegare le cuffie", "Bluetooth e dispositivi"),
    ("impostazioni della stampante", "Stampanti e scanner"),
    ("aggiungere una stampante", "Stampanti e scanner"),
    ("alzare il volume", "Suono"),
    ("impostazioni audio", "Suono"),
    ("la luminosità dello schermo", "Schermo"),
    ("ingrandire le scritte", "Dimensioni del testo"),
    ("caratteri più grandi", "Dimensioni del testo"),
    ("cambiare lo sfondo", "Sfondo"),
    ("disinstallare un programma", "App installate"),
    ("aggiornamenti di windows", "Windows Update"),
    ("aggiornare windows", "Windows Update"),
    ("l'antivirus", "Sicurezza di Windows"),
    ("la data e l'ora", "Data e ora"),
    ("cambiare la password", "Opzioni di accesso"),
    ("liberare spazio sul disco", "Archiviazione"),
    ("modalità aereo", "Modalita aereo"),
    ("impostazioni del microfono", "Microfono (privacy)"),
    ("la batteria", "Alimentazione e batteria"),
];

fn trova(ix: &Indice, q: &str, atteso: &str, n: usize) -> bool {
    let r = ix.cerca(&capisci(q, ADESSO), ADESSO, n);
    r.iter().any(|x| match atteso.strip_prefix("cartella:") {
        Some(c) => x.percorso.contains(c),
        None => x.nome.contains(atteso) || x.nome.starts_with(atteso),
    })
}

#[test]
fn banco_papa() {
    let ix = pc();
    let mut primo = 0;
    let mut tre = 0;
    let mut errori = vec![];
    let t = std::time::Instant::now();
    for (q, atteso) in CASI {
        let p = trova(&ix, q, atteso, 1);
        let t3 = trova(&ix, q, atteso, 3);
        primo += p as usize;
        tre += t3 as usize;
        if !p {
            let r = ix.cerca(&capisci(q, ADESSO), ADESSO, 3);
            errori.push(format!(
                "{} «{q}» -> atteso {atteso}; usciti {:?}  capito {:?}",
                if t3 { "(nei 3)" } else { "MANCA " },
                r.iter().map(|x| format!("{} [{}]", x.nome, x.punti)).collect::<Vec<_>>(),
                capisci(q, ADESSO).parole.iter().map(|p| p[0].clone()).collect::<Vec<_>>()
            ));
        }
    }
    let ms = t.elapsed().as_secs_f64() * 1000.0 / (CASI.len() * 3) as f64;
    for e in &errori {
        println!("{e}");
    }
    println!("primo: {primo}/{}  primi tre: {tre}/{}  ({} voci, {ms:.1} ms a ricerca)", CASI.len(), CASI.len(), ix.vive);
    assert!(primo * 100 >= CASI.len() * 97, "primo risultato giusto: {primo}/{}", CASI.len());
    assert_eq!(tre, CASI.len(), "tra i primi tre");
}

#[path = "casi_nuovi.rs"]
mod casi_nuovi;

/// Richieste scritte da un altro, senza guardare come funziona il motore.
#[test]
fn banco_richieste_nuove() {
    let ix = pc();
    let casi = casi_nuovi::CASI_NUOVI;
    let (mut primo, mut tre) = (0, 0);
    for (q, atteso) in casi {
        let p = trova(&ix, q, atteso, 1);
        let t3 = trova(&ix, q, atteso, 3);
        primo += p as usize;
        tre += t3 as usize;
        if !p {
            let r = ix.cerca(&capisci(q, ADESSO), ADESSO, 3);
            println!(
                "{} «{q}» -> atteso {atteso}; usciti {:?}  capito {:?}",
                if t3 { "(nei 3)" } else { "MANCA " },
                r.iter().map(|x| format!("{} [{}]", x.nome, x.punti)).collect::<Vec<_>>(),
                capisci(q, ADESSO).parole.iter().map(|p| p[0].clone()).collect::<Vec<_>>()
            );
        }
    }
    println!("NUOVE primo: {primo}/{}  primi tre: {tre}/{}", casi.len(), casi.len());
    assert!(primo * 100 >= casi.len() * 95, "primo: {primo}/{}", casi.len());
    assert!(tre * 100 >= casi.len() * 98, "tre: {tre}/{}", casi.len());
}
