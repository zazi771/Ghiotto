//! ghiotto_cerca: cerca file, cartelle, app e impostazioni su tutti i dischi.
//! Parla con Ghiotto con righe JSON su stdin/stdout:
//!   -> {"cmd":"cerca","id":1,"testo":"le foto di natale","limite":20,"adesso":1797328800}
//!   <- {"ev":"risultati","id":1,"ms":3.2,"capito":"foto, natale","voci":[...]}
//!   -> {"cmd":"aperto","percorso":"C:\\..."}   (per mettere prima le cose usate spesso)
//!   -> {"cmd":"cerca",...,"senso":[["C:\\...\\file.pdf",0.41],...]}   (candidati per senso dal modello)
//!      "filtro": "app" | "cartelle" | "file" | "video" | "musica" | "foto" (i tasti sotto la barra; senza = tutto)
//!   -> {"cmd":"elenco","file":"C:\\...\\elenco.txt"}   (i documenti per il modello)
//!   -> {"cmd":"stato"}   -> {"cmd":"salva"}   -> {"cmd":"esci"}
//! Con --cerca "frase" fa una ricerca sola e stampa i risultati (per provare).

use ghiotto_cerca::motore::{adesso_utc, Motore, Opzioni};
use serde_json::{json, Value};
use std::io::{BufRead, Write};
use std::path::PathBuf;
use std::sync::{Arc, Mutex};

fn main() {
    let args: Vec<String> = std::env::args().collect();
    let arg = |k: &str| args.iter().position(|a| a == k).and_then(|i| args.get(i + 1)).cloned();
    let flag = |k: &str| args.iter().any(|a| a == k);

    let dati = arg("--dati").map(PathBuf::from).unwrap_or_else(|| {
        std::env::var_os("LOCALAPPDATA")
            .map(|p| PathBuf::from(p).join("Ghiotto").join("cerca"))
            .unwrap_or_else(|| PathBuf::from("dati_cerca"))
    });
    let radici: Vec<PathBuf> = match arg("--radici") {
        Some(r) => r.split(';').filter(|s| !s.is_empty()).map(PathBuf::from).collect(),
        None => ghiotto_cerca::scansione::dischi(),
    };
    let utente = arg("--utente")
        .map(PathBuf::from)
        .or_else(|| std::env::var_os("USERPROFILE").map(PathBuf::from))
        .or_else(|| std::env::var_os("HOME").map(PathBuf::from));
    let opz = Opzioni {
        dati,
        radici,
        utente,
        app: !flag("--senza-app"),
        contenuto: !flag("--senza-contenuto"),
        controllo: !flag("--senza-controllo"),
    };

    let stdout = Arc::new(Mutex::new(std::io::stdout()));
    let so = stdout.clone();
    let uscita: ghiotto_cerca::motore::Uscita = Arc::new(move |v: Value| {
        let mut o = so.lock().unwrap();
        let _ = writeln!(o, "{v}");
        let _ = o.flush();
    });

    if let Some(q) = arg("--cerca") {
        // prova veloce da riga di comando: aspetta la lettura completa se non c'e' l'indice salvato
        let m = Motore::avvia(Opzioni { controllo: false, ..opz }, Arc::new(|_| {}));
        while !m.pronto.load(std::sync::atomic::Ordering::Relaxed) {
            std::thread::sleep(std::time::Duration::from_millis(100));
        }
        let r = m.cerca(&q, adesso_utc(), arg("--limite").and_then(|l| l.parse().ok()).unwrap_or(10));
        println!("{}", serde_json::to_string_pretty(&r).unwrap());
        m.salva();
        return;
    }

    let m = Motore::avvia(opz, uscita.clone());
    let stdin = std::io::stdin();
    for riga in stdin.lock().lines() {
        let riga = match riga {
            Ok(r) => r,
            Err(_) => break,
        };
        let c: Value = match serde_json::from_str(&riga) {
            Ok(c) => c,
            Err(_) => {
                uscita(json!({"ev": "errore", "messaggio": "riga non valida"}));
                continue;
            }
        };
        let adesso = c["adesso"].as_i64().unwrap_or_else(adesso_utc);
        match c["cmd"].as_str().unwrap_or("") {
            "cerca" => {
                let limite = c["limite"].as_u64().unwrap_or(20).clamp(1, 500) as usize;
                // candidati per senso dal modello: [[percorso, somiglianza], ...]
                let senso: Vec<(String, f32)> = c["senso"]
                    .as_array()
                    .map(|a| a.iter().filter_map(|x| Some((x[0].as_str()?.to_string(), x[1].as_f64()? as f32))).collect())
                    .unwrap_or_default();
                let mut r = m.cerca_filtro(c["testo"].as_str().unwrap_or(""), adesso, limite, &senso, c["filtro"].as_str().unwrap_or(""));
                r["id"] = c["id"].clone();
                uscita(r);
            }
            "aperto" => m.aperto(c["percorso"].as_str().unwrap_or(""), adesso),
            "stato" => {
                let ix = m.indice.read().unwrap();
                uscita(json!({"ev": "stato", "id": c["id"], "voci": ix.vive, "cartelle": ix.cartelle.len(),
                              "completo": m.pronto.load(std::sync::atomic::Ordering::Relaxed)}));
            }
            "elenco" => {
                let file = c["file"].as_str().unwrap_or("");
                match m.elenco(file) {
                    Ok(n) => uscita(json!({"ev": "elenco", "id": c["id"], "file": file, "voci": n})),
                    Err(e) => uscita(json!({"ev": "errore", "id": c["id"], "messaggio": e.to_string()})),
                }
            }
            "salva" => m.salva(),
            "esci" => break,
            _ => uscita(json!({"ev": "errore", "messaggio": "comando sconosciuto"})),
        }
    }
    m.salva();
}
