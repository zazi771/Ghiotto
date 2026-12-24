//! Il motore: tiene l'indice, lo aggiorna in sottofondo e risponde alle ricerche.

use crate::contenuto::{self, Contenuto};
use crate::indice::{Indice, Risultato, Senso, Tipo, SENSO_MARGINE, SENSO_PESO, SENSO_SOGLIA};
use crate::linguaggio::{capisci, data_da_giorni, Categoria, Richiesta, Solo};
use crate::{scansione, sistema};
use serde_json::{json, Value};
use std::collections::HashSet;
use std::path::{Path, PathBuf};
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Arc, Mutex, RwLock};
use std::time::{Duration, Instant, SystemTime, UNIX_EPOCH};
use std::io::Write;

pub struct Opzioni {
    pub dati: PathBuf,
    pub radici: Vec<PathBuf>,
    /// cartella dell'utente: i documenti qui dentro si leggono anche nel contenuto
    pub utente: Option<PathBuf>,
    pub app: bool,
    pub contenuto: bool,
    pub controllo: bool,
}

pub type Uscita = Arc<dyn Fn(Value) + Send + Sync>;

pub struct Motore {
    pub indice: Arc<RwLock<Indice>>,
    contenuto: Arc<Mutex<Option<Contenuto>>>,
    pub pronto: Arc<AtomicBool>,
    cambiato: Arc<AtomicBool>,
    opz: Arc<Opzioni>,
    uscita: Uscita,
    _controllo: Mutex<Option<notify::RecommendedWatcher>>,
}

pub fn adesso_utc() -> i64 {
    SystemTime::now().duration_since(UNIX_EPOCH).map(|d| d.as_secs() as i64).unwrap_or(0)
}

impl Motore {
    pub fn avvia(opz: Opzioni, uscita: Uscita) -> Arc<Motore> {
        let _ = std::fs::create_dir_all(&opz.dati);
        // 1) indice salvato: pronti subito
        let mut ix = std::fs::File::open(opz.dati.join("indice.bin"))
            .ok()
            .and_then(|f| Indice::carica(&mut std::io::BufReader::new(f)).ok())
            .unwrap_or_default();
        let gia = ix.vive > 0;
        sistema::carica_impostazioni(&mut ix);
        let app_salvate: Vec<(String, String)> = std::fs::read(opz.dati.join("app.json"))
            .ok()
            .and_then(|b| serde_json::from_slice(&b).ok())
            .unwrap_or_default();
        sistema::carica_app(&mut ix, &app_salvate);
        let contenuto = if opz.contenuto { Contenuto::apri(&opz.dati.join("contenuto.sqlite")).ok() } else { None };
        let m = Arc::new(Motore {
            indice: Arc::new(RwLock::new(ix)),
            contenuto: Arc::new(Mutex::new(contenuto)),
            pronto: Arc::new(AtomicBool::new(gia)),
            cambiato: Arc::new(AtomicBool::new(false)),
            opz: Arc::new(opz),
            uscita,
            _controllo: Mutex::new(None),
        });
        (m.uscita)(json!({"ev": "pronto", "voci": m.indice.read().unwrap().vive, "completo": gia}));

        // 2) app dal menu Start (lento) in sottofondo
        if m.opz.app {
            let m2 = m.clone();
            std::thread::spawn(move || {
                let app = sistema::leggi_app_da_windows();
                if !app.is_empty() {
                    let _ = std::fs::write(m2.opz.dati.join("app.json"), serde_json::to_vec(&app).unwrap_or_default());
                    sistema::carica_app(&mut m2.indice.write().unwrap(), &app);
                }
            });
        }

        // 3) controllo dei cambiamenti (prima della lettura completa, cosi' non si perde niente)
        let coda: Arc<Mutex<Vec<PathBuf>>> = Arc::new(Mutex::new(vec![]));
        if m.opz.controllo {
            use notify::Watcher;
            let c2 = coda.clone();
            let radici = m.opz.radici.clone();
            if let Ok(mut w) = notify::recommended_watcher(move |ev: notify::Result<notify::Event>| {
                if let Ok(ev) = ev {
                    if matches!(ev.kind, notify::EventKind::Access(_)) {
                        return;
                    }
                    let mut c = c2.lock().unwrap();
                    for p in ev.paths {
                        if !scansione::percorso_da_saltare(&p, &radici) {
                            c.push(p);
                        }
                    }
                }
            }) {
                for r in &m.opz.radici {
                    let _ = w.watch(r, notify::RecursiveMode::Recursive);
                }
                *m._controllo.lock().unwrap() = Some(w);
            }
        }

        // 4) lettura completa dei dischi, poi i cambiamenti, poi il contenuto dei documenti
        let m2 = m.clone();
        std::thread::spawn(move || {
            sotto_priorita();
            // la lettura dei dischi usa thread suoi, a bassa priorita' (anche per il disco):
            // le ricerche restano veloci e il computer non rallenta
            let n = std::thread::available_parallelism().map(|n| n.get()).unwrap_or(4);
            let pool = rayon::ThreadPoolBuilder::new()
                .num_threads((n / 2).clamp(2, 8))
                .start_handler(|_| sotto_priorita())
                .build()
                .expect("thread");
            let mut ultima_completa = Instant::now();
            pool.install(|| m2.lettura_completa());
            let mut ultimo_salvataggio = Instant::now();
            let mut contenuto_fatto = false;
            loop {
                std::thread::sleep(Duration::from_millis(700));
                let cambi: Vec<PathBuf> = std::mem::take(&mut *coda.lock().unwrap());
                if !cambi.is_empty() {
                    let unici: HashSet<PathBuf> = cambi.into_iter().collect();
                    let mut ix = m2.indice.write().unwrap();
                    let ix_ref: &mut Indice = &mut ix;
                    pool.install(|| {
                        for p in &unici {
                            scansione::aggiorna(ix_ref, p, &m2.opz.radici);
                        }
                    });
                    if ix.voci.len() > ix.vive * 2 + 10_000 {
                        ix.compatta();
                    }
                    drop(ix);
                    m2.cambiato.store(true, Ordering::Relaxed);
                    m2.contenuto_di(&unici.into_iter().collect::<Vec<_>>());
                }
                if m2.cambiato.load(Ordering::Relaxed) && ultimo_salvataggio.elapsed() > Duration::from_secs(300) {
                    m2.salva();
                    ultimo_salvataggio = Instant::now();
                }
                if !contenuto_fatto {
                    m2.contenuto_tutto();
                    contenuto_fatto = true;
                }
                // una volta al giorno si rilegge tutto (cambiamenti persi a computer spento)
                if ultima_completa.elapsed() > Duration::from_secs(24 * 3600) {
                    pool.install(|| m2.lettura_completa());
                    m2.contenuto_tutto();
                    ultima_completa = Instant::now();
                }
            }
        });
        m
    }

    fn lettura_completa(&self) {
        let t = Instant::now();
        // la percentuale: quante cose c'erano l'ultima volta (la prima volta: una stima dallo spazio occupato)
        let prima = self.indice.read().unwrap().voci.iter().filter(|v| v.viva && matches!(v.tipo, Tipo::File | Tipo::Cartella)).count();
        let attese = if prima > 1000 { prima } else { scansione::stima_voci(&self.opz.radici) };
        let ultimo = std::sync::atomic::AtomicU64::new(0);
        let mut nuovo = scansione::indice_completo_con(&self.opz.radici, &|n| {
            let ora = t.elapsed().as_millis() as u64;
            let u = ultimo.load(Ordering::Relaxed);
            if ora >= u + 700 && ultimo.compare_exchange(u, ora, Ordering::Relaxed, Ordering::Relaxed).is_ok() {
                (self.uscita)(json!({"ev": "lettura", "voci": n, "attese": attese}));
            }
        });
        {
            let vecchio = self.indice.read().unwrap();
            nuovo.uso = vecchio.uso.clone();
            for v in vecchio.voci.iter().filter(|v| v.viva && matches!(v.tipo, Tipo::App | Tipo::Impostazione)) {
                sistema::aggiungi(&mut nuovo, &v.nome, "", v.tipo, &v.apri);
                if let Some(u) = nuovo.voci.last_mut() {
                    u.norm = v.norm.clone();
                    u.maschera = v.maschera;
                }
            }
        }
        let n = nuovo.vive;
        *self.indice.write().unwrap() = nuovo;
        self.pronto.store(true, Ordering::Relaxed);
        self.salva();
        (self.uscita)(json!({"ev": "indice", "voci": n, "secondi": t.elapsed().as_secs_f32()}));
    }

    pub fn salva(&self) {
        let tmp = self.opz.dati.join("indice.bin.tmp");
        let ok = (|| -> std::io::Result<()> {
            let f = std::fs::File::create(&tmp)?;
            let mut w = std::io::BufWriter::new(f);
            self.indice.read().unwrap().salva(&mut w)?;
            use std::io::Write;
            w.flush()
        })();
        if ok.is_ok() {
            let _ = std::fs::rename(&tmp, self.opz.dati.join("indice.bin"));
            self.cambiato.store(false, Ordering::Relaxed);
        }
    }

    /// I documenti dell'utente da leggere dentro (solo nella sua cartella, non nei programmi).
    fn documento_utente(&self, p: &Path) -> bool {
        let ok_posto = match &self.opz.utente {
            Some(u) => p.starts_with(u),
            None => true,
        };
        let est = p.extension().and_then(|e| e.to_str()).map(|e| e.to_lowercase()).unwrap_or_default();
        ok_posto && contenuto::ESTENSIONI.contains(&est.as_str())
    }

    fn contenuto_tutto(&self) {
        if self.contenuto.lock().unwrap().is_none() {
            return;
        }
        let candidati: Vec<(String, i64, u64)> = {
            let ix = self.indice.read().unwrap();
            ix.voci
                .iter()
                .filter(|v| v.viva && v.tipo == Tipo::File && contenuto::ESTENSIONI.contains(&&*v.est))
                .map(|v| (ix.percorso(v), v.mtime, v.dim))
                .filter(|(p, _, _)| self.documento_utente(Path::new(p)))
                .collect()
        };
        let vivi: HashSet<&str> = candidati.iter().map(|c| c.0.as_str()).collect();
        // via quelli che non ci sono piu'
        if let Some(c) = &*self.contenuto.lock().unwrap() {
            c.inizia();
            for p in c.percorsi() {
                if !vivi.contains(p.as_str()) {
                    let _ = c.togli(&p);
                }
            }
            c.conferma();
        }
        for pezzo in candidati.chunks(50) {
            let da_fare: Vec<&(String, i64, u64)> = {
                let g = self.contenuto.lock().unwrap();
                let c = g.as_ref().unwrap();
                pezzo.iter().filter(|(p, m, d)| c.da_leggere(p, *m, *d)).collect()
            };
            if da_fare.is_empty() {
                continue;
            }
            // la lettura dei file e' fuori dal blocco: le ricerche non aspettano
            let testi: Vec<(&(String, i64, u64), String)> = da_fare.into_iter().map(|x| (x, contenuto::estrai(Path::new(&x.0)))).collect();
            let g = self.contenuto.lock().unwrap();
            let c = g.as_ref().unwrap();
            c.inizia();
            for ((p, m, d), t) in testi {
                let _ = c.metti(p, *m, *d, &t);
            }
            c.conferma();
        }
    }

    fn contenuto_di(&self, cambi: &[PathBuf]) {
        let g = self.contenuto.lock().unwrap();
        let c = match g.as_ref() {
            Some(c) => c,
            None => return,
        };
        for p in cambi {
            let s = p.to_string_lossy();
            match std::fs::metadata(p) {
                Ok(m) if m.is_file() && self.documento_utente(p) => {
                    let mt = m.modified().ok().and_then(|t| t.duration_since(UNIX_EPOCH).ok()).map(|d| d.as_secs() as i64).unwrap_or(0);
                    if c.da_leggere(&s, mt, m.len()) {
                        let _ = c.metti(&s, mt, m.len(), &contenuto::estrai(p));
                    }
                }
                Ok(_) => {}
                Err(_) => {
                    let _ = c.togli(&s);
                }
            }
        }
    }

    /// Una ricerca. `adesso` e' l'ora locale in secondi (Ghiotto la manda; se no UTC).
    /// I documenti dell'utente (niente programmi ne' file di sistema), uno per riga "percorso\tmtime":
    /// il processo della voce li "legge" col modello per la ricerca per senso.
    pub fn elenco(&self, file: &str) -> std::io::Result<usize> {
        const TECNICI: &[&str] = &["dll", "sys", "json", "xml", "js", "css", "ico", "mui", "pak", "bin", "dat", "tmp", "log", "ini",
            "cfg", "cab", "msi", "manifest", "cat", "db", "sqlite", "lock", "map", "pyc", "class", "o", "obj", "lib", "h", "c", "cpp"];
        let ix = self.indice.read().unwrap();
        let mut out = std::io::BufWriter::new(std::fs::File::create(file)?);
        let mut n = 0;
        for v in ix.voci.iter().filter(|v| v.viva && matches!(v.tipo, Tipo::File | Tipo::Cartella)) {
            let c = &ix.cartelle[v.cartella as usize];
            if c.peso < 0 || TECNICI.contains(&&*v.est) || v.nome.starts_with('.') || v.nome.starts_with('~') {
                continue;
            }
            writeln!(out, "{}\t{}", ix.percorso(v), v.mtime)?;
            n += 1;
        }
        Ok(n)
    }

    pub fn cerca(&self, testo: &str, adesso: i64, limite: usize) -> Value {
        self.cerca_senso(testo, adesso, limite, &[])
    }

    /// Con i candidati "per senso" del modello (percorso, somiglianza), se ci sono.
    pub fn cerca_senso(&self, testo: &str, adesso: i64, limite: usize, senso: &[(String, f32)]) -> Value {
        self.cerca_filtro(testo, adesso, limite, senso, "")
    }

    /// Come `cerca_senso`, ma solo tra le cose di un tipo (i tasti sotto la barra):
    /// "app", "cartelle", "file", "video", "musica", "foto". Vuoto = tutto.
    pub fn cerca_filtro(&self, testo: &str, adesso: i64, limite: usize, senso: &[(String, f32)], filtro: &str) -> Value {
        let t = Instant::now();
        let mut r = capisci(testo, adesso);
        match filtro {
            "app" => r.solo = Solo::App,
            "cartelle" => r.solo = Solo::Cartella,
            "file" => r.solo = Solo::File,
            "video" | "musica" | "foto" => {
                r.solo = Solo::File;
                r.categoria = Some(match filtro {
                    "video" => crate::linguaggio::Categoria::Video,
                    "musica" => crate::linguaggio::Categoria::Audio,
                    _ => crate::linguaggio::Categoria::Immagine,
                });
            }
            _ => {}
        }
        let mut risultati = {
            let ix = self.indice.read().unwrap();
            let mut s = Senso { peso: SENSO_PESO, soglia: SENSO_SOGLIA, margine: SENSO_MARGINE, ..Default::default() };
            for (p, c) in senso {
                if let Some(i) = ix.trova(p) {
                    s.voci.insert(i, *c);
                }
            }
            ix.cerca_senso(&r, adesso, limite, &s)
        };
        // col tasto "file", "foto", "video", "musica" si vogliono proprio i file (non la cartella che li contiene)
        match filtro {
            "file" | "video" | "musica" | "foto" => risultati.retain(|x| x.tipo == Tipo::File),
            "cartelle" => risultati.retain(|x| x.tipo == Tipo::Cartella),
            "app" => risultati.retain(|x| matches!(x.tipo, Tipo::App | Tipo::Impostazione)),
            _ => {}
        }
        // dentro i documenti
        let cerca_dentro = !r.parole.is_empty() && matches!(r.solo, Solo::Tutto | Solo::File) && matches!(filtro, "" | "file");
        let mut estratti = std::collections::HashMap::new();
        if cerca_dentro {
            if let Some(c) = &*self.contenuto.lock().unwrap() {
                let gia: HashSet<String> = risultati.iter().map(|x| x.percorso.clone()).collect();
                for (k, f) in c.cerca(&r.parole, limite).into_iter().enumerate() {
                    if gia.contains(&f.percorso) {
                        estratti.insert(f.percorso, f.estratto);
                        continue;
                    }
                    let p = Path::new(&f.percorso);
                    let est = p.extension().and_then(|e| e.to_str()).map(|e| e.to_lowercase()).unwrap_or_default();
                    if let Some(cat) = r.categoria {
                        if !cat.estensioni().contains(&est.as_str()) {
                            continue;
                        }
                    }
                    let m = match std::fs::metadata(p) {
                        Ok(m) => m,
                        Err(_) => continue,
                    };
                    let mt = m.modified().ok().and_then(|t| t.duration_since(UNIX_EPOCH).ok()).map(|d| d.as_secs() as i64).unwrap_or(0);
                    if let Some(per) = r.periodo {
                        if mt < per.dal || mt > per.al {
                            continue;
                        }
                    }
                    estratti.insert(f.percorso.clone(), f.estratto);
                    risultati.push(Risultato {
                        punti: 75 * r.parole.len() as i32 - k as i32,
                        tipo: Tipo::File,
                        nome: p.file_name().map(|n| n.to_string_lossy().to_string()).unwrap_or_default(),
                        cartella: p.parent().map(|n| n.to_string_lossy().to_string()).unwrap_or_default(),
                        apri: f.percorso.clone(),
                        percorso: f.percorso,
                        mtime: mt,
                        dim: m.len(),
                        perche: "testo",
                    });
                }
                if !r.recente {
                    risultati.sort_by(|a, b| b.punti.cmp(&a.punti));
                }
                risultati.truncate(limite);
            }
        }
        let mut voci: Vec<Value> = vec![];
        // un conto: basta il risultato
        if r.conto.is_some() {
            risultati.clear();
        }
        if let Some(x) = r.conto {
            let s = if x.fract().abs() < 1e-9 { format!("{}", x as i64) } else { format!("{:.4}", x).trim_end_matches('0').replace('.', ",") };
            voci.push(json!({"tipo": "conto", "nome": s, "percorso": "", "cartella": "", "data": 0, "dim": 0, "perche": "conto", "apri": ""}));
        }
        for x in &risultati {
            let mut v = json!({
                "tipo": x.tipo.nome(), "nome": x.nome, "percorso": x.percorso, "cartella": x.cartella,
                "data": x.mtime, "dim": x.dim, "perche": x.perche, "apri": x.apri, "punti": x.punti,
            });
            if let Some(e) = estratti.get(&x.percorso) {
                v["estratto"] = json!(e);
                if x.perche == "nome" {
                    v["perche"] = json!("nome e testo");
                }
            }
            voci.push(v);
        }
        json!({
            "ev": "risultati", "ms": t.elapsed().as_secs_f64() * 1000.0, "capito": descrivi(&r),
            "completo": self.pronto.load(Ordering::Relaxed), "voci": voci,
        })
    }

    pub fn aperto(&self, percorso: &str, adesso: i64) {
        self.indice.write().unwrap().segna_uso(percorso, adesso);
        self.cambiato.store(true, Ordering::Relaxed);
    }
}

/// Quello che ha capito, in breve: "foto, natale, dicembre 2023".
pub fn descrivi(r: &Richiesta) -> String {
    let mut v: Vec<String> = vec![];
    match r.solo {
        Solo::App => v.push("programmi".into()),
        Solo::Cartella => v.push("cartelle".into()),
        Solo::Impostazione => v.push("impostazioni".into()),
        _ => {}
    }
    if let Some(c) = r.categoria {
        v.push(
            match c {
                Categoria::Immagine => "foto",
                Categoria::Video => "video",
                Categoria::Audio => "musica e audio",
                Categoria::Documento => "documenti",
                Categoria::Pdf => "pdf",
                Categoria::Word => "documenti word",
                Categoria::Excel => "fogli excel",
                Categoria::Presentazione => "presentazioni",
                Categoria::Testo => "testi",
                Categoria::Archivio => "archivi zip",
            }
            .into(),
        );
    }
    for p in &r.parole {
        v.push(p[0].clone());
    }
    if let Some(p) = r.periodo {
        const MESI: [&str; 12] = ["gennaio", "febbraio", "marzo", "aprile", "maggio", "giugno", "luglio", "agosto", "settembre", "ottobre", "novembre", "dicembre"];
        let (y1, m1, d1) = data_da_giorni(p.dal.div_euclid(86400));
        let (y2, m2, d2) = data_da_giorni(p.al.div_euclid(86400));
        v.push(if (y1, m1, d1) == (y2, m2, d2) {
            format!("del {d1} {} {y1}", MESI[m1 as usize - 1])
        } else if y1 == y2 && m1 == m2 && d1 == 1 {
            format!("di {} {y1}", MESI[m1 as usize - 1])
        } else if y1 == y2 && (m1, d1, m2, d2) == (1, 1, 12, 31) {
            format!("del {y1}")
        } else {
            format!("dal {d1}/{m1}/{y1} al {d2}/{m2}/{y2}")
        });
    }
    if r.scaricato {
        v.push("scaricati".into());
    }
    if r.recente {
        v.push("i più recenti".into());
    }
    v.join(", ")
}

#[cfg(windows)]
fn sotto_priorita() {
    use windows_sys::Win32::System::Threading::{GetCurrentThread, SetThreadPriority, THREAD_MODE_BACKGROUND_BEGIN};
    unsafe {
        SetThreadPriority(GetCurrentThread(), THREAD_MODE_BACKGROUND_BEGIN);
    }
}
#[cfg(not(windows))]
fn sotto_priorita() {}
