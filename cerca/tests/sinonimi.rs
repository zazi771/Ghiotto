//! Banco "parole diverse dal nome": il papa' descrive i file con parole sue (sinonimi, giri di parole).
//! Misura quanto aiuta il dizionario dei sinonimi (GHIOTTO_SENZA_SINONIMI=1 per confrontare).

use ghiotto_cerca::indice::{Indice, Tipo};
use ghiotto_cerca::linguaggio::{capisci, giorni_da_data};

#[path = "casi_sinonimi.rs"]
mod casi_sinonimi;

const ADESSO: i64 = 1_797_328_800; // 15/12/2026 10:00
const U: &str = "C:\\Users\\Mario";

fn data(s: &str) -> i64 {
    let p: Vec<i64> = s.split('-').map(|x| x.parse().unwrap()).collect();
    giorni_da_data(p[0], p[1] as u32, p[2] as u32) * 86400 + 11 * 3600
}

fn pc() -> Indice {
    let mut ix = Indice::default();
    let mut cartelle = std::collections::BTreeSet::new();
    for (c, n, d) in casi_sinonimi::FILE_SIN {
        let c = format!("{U}\\{c}");
        let mut su = c.clone();
        while let Some(i) = su.rfind('\\') {
            if su.len() <= U.len() {
                break;
            }
            cartelle.insert((su[..i].to_string(), su[i + 1..].to_string()));
            su.truncate(i);
        }
        ix.aggiungi(&c, n, Tipo::File, data(d), 120_000, "");
    }
    for (c, n) in cartelle {
        ix.aggiungi(&c, &n, Tipo::Cartella, data("2020-01-01"), 0, "");
    }
    // rumore come in banco.rs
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
        ix.aggiungi(&c, &n, Tipo::File, data("2024-01-01"), 5000, "");
    }
    let altri = ["appunti", "documento", "scansione", "nuovo", "copia", "bozza", "elenco", "foglio", "nota", "file", "senza titolo"];
    for k in 0..30_000 {
        let c = format!("{U}\\Documents\\Vecchi\\Cartella {}", rnd() % 200);
        let n = format!("{} {}.{}", altri[(rnd() % 11) as usize], k, ["docx", "pdf", "txt", "xlsx", "jpg"][(rnd() % 5) as usize]);
        ix.aggiungi(&c, &n, Tipo::File, data("2015-06-01"), 8000, "");
    }
    ix
}

#[test]
fn banco_sinonimi() {
    let ix = pc();
    let casi = casi_sinonimi::CASI_SIN;
    let (mut primo, mut tre) = (0, 0);
    for (q, atteso) in casi {
        let r = ix.cerca(&capisci(q, ADESSO), ADESSO, 3);
        // giusto: il file, oppure la cartella che lo contiene (si apre la cartella e il file e' li')
        let cartella_di = casi_sinonimi::FILE_SIN.iter().find(|f| f.1 == *atteso).map(|f| format!("{U}\\{}", f.0)).unwrap_or_default();
        let ok = |x: &ghiotto_cerca::indice::Risultato| x.nome == *atteso || (x.tipo == Tipo::Cartella && x.percorso.replace('/', "\\") == cartella_di);
        let p = r.first().map(ok).unwrap_or(false);
        let t3 = r.iter().any(ok);
        primo += p as usize;
        tre += t3 as usize;
        if !p {
            println!(
                "{} «{q}» -> atteso {atteso}; usciti {:?}",
                if t3 { "(nei 3)" } else { "MANCA " },
                r.iter().map(|x| format!("{} [{}]", x.nome, x.punti)).collect::<Vec<_>>()
            );
        }
    }
    println!("SINONIMI primo: {primo}/{}  primi tre: {tre}/{}", casi.len(), casi.len());
}

/// Per provare la fusione col modello: i primi 20 del motore per ogni frase, in JSON (solo se GHIOTTO_SCARICA e' impostato).
#[test]
fn scarica() {
    let Some(dove) = std::env::var_os("GHIOTTO_SCARICA") else { return };
    let ix = pc();
    let mut righe = vec![];
    for (q, _) in casi_sinonimi::CASI_SIN {
        let r = ix.cerca(&capisci(q, ADESSO), ADESSO, 20);
        let v: Vec<String> = r.iter().map(|x| format!("[{:?},{},{}]", x.percorso.replace('/', "\\").strip_prefix(&format!("{U}\\")).unwrap_or(&x.percorso).to_string(), x.punti, (x.tipo == Tipo::Cartella) as u8)).collect();
        righe.push(format!("[{:?},[{}]]", q, v.join(",")));
    }
    std::fs::write(std::path::Path::new(&dove).join("sinonimi.json"), format!("[{}]", righe.join(",\n"))).unwrap();
}

/// Motore + candidati per senso (da /dev/shm/fusione/senso_sinonimi.json). GHIOTTO_GRIGLIA="peso:soglia,peso:soglia"
#[test]
fn fusione() {
    let Ok(t) = std::fs::read_to_string("/dev/shm/fusione/senso_sinonimi.json") else { return };
    let senso: Vec<Vec<(String, f32)>> = serde_json::from_str(&t).unwrap();
    let ix = pc();
    let griglia = std::env::var("GHIOTTO_GRIGLIA").unwrap_or("1000:0.2:0.1".into());
    let dettagli = true && std::env::var("GHIOTTO_DETTAGLI").is_ok();
    for g in griglia.split(',') {
        let v: Vec<f32> = g.split(':').map(|x| x.parse().unwrap()).collect();
        let (peso, soglia, margine) = (v[0], v[1], *v.get(2).unwrap_or(&1.0));
        let (mut primo, mut tre) = (0, 0);
        for (k, (q, atteso)) in casi_sinonimi::CASI_SIN.iter().enumerate() {
            let mut s = ghiotto_cerca::indice::Senso { peso, soglia, margine, ..Default::default() };
            for (p, c) in &senso[k] {
                if let Some(i) = ix.trova(p) {
                    s.voci.insert(i, *c);
                }
            }
            let r = ix.cerca_senso(&capisci(q, ADESSO), ADESSO, 3, &s);
            let cartella_di = casi_sinonimi::FILE_SIN.iter().find(|f| f.1 == *atteso).map(|f| format!("{U}\\{}", f.0)).unwrap_or_default();
            let ok = |x: &ghiotto_cerca::indice::Risultato| x.nome == *atteso || (x.tipo == Tipo::Cartella && x.percorso.replace('/', "\\") == cartella_di);
            let p = r.first().map(ok).unwrap_or(false);
            primo += p as usize;
            tre += r.iter().any(ok) as usize;
            if dettagli && !p {
                println!("X «{q}» -> {atteso} | {:?}", r.iter().map(|x| format!("{} [{}]", x.nome, x.punti)).collect::<Vec<_>>());
            }
        }
        let n = casi_sinonimi::CASI_SIN.len();
        println!("FUSIONE sinonimi {g}: primo {primo}/{n} ({:.1}%)  tre {tre}/{n}", primo as f64 * 100.0 / n as f64);
    }
}
