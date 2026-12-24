//! Indice in memoria di file, cartelle, app e impostazioni, con il punteggio dei risultati.

use crate::linguaggio::{data_da_giorni, giorni_da_data, tipo_della_parola, Categoria, Richiesta, Solo};
use crate::testo::{maschera, normalizza, normalizza_unita, un_errore};
use rayon::prelude::*;
use std::collections::HashMap;
use std::io::{self, Read, Write};

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Tipo {
    File = 0,
    Cartella = 1,
    App = 2,
    Impostazione = 3,
}

impl Tipo {
    fn da(n: u8) -> Tipo {
        match n {
            1 => Tipo::Cartella,
            2 => Tipo::App,
            3 => Tipo::Impostazione,
            _ => Tipo::File,
        }
    }
    pub fn nome(self) -> &'static str {
        match self {
            Tipo::File => "file",
            Tipo::Cartella => "cartella",
            Tipo::App => "app",
            Tipo::Impostazione => "impostazione",
        }
    }
}

#[derive(Debug, Clone)]
pub struct Voce {
    pub nome: Box<str>,
    /// nome normalizzato con uno spazio davanti e dietro: " bolletta luce 2024 pdf "
    pub norm: Box<str>,
    /// estensione minuscola ("pdf"), vuota per cartelle/app
    pub est: Box<str>,
    pub cartella: u32,
    pub tipo: Tipo,
    pub mtime: i64,
    /// data scritta nel nome (IMG_20231225...), 0 se non c'e'
    pub data_nome: i64,
    pub dim: u64,
    /// per app e impostazioni: cosa aprire (shell:AppsFolder\..., ms-settings:..., percorso .lnk)
    pub apri: Box<str>,
    pub viva: bool,
    /// lettere presenti nel nome (per scartare subito)
    pub maschera: u64,
    /// le parole del nome nel dizionario
    pub ids: Box<[u32]>,
}

#[derive(Debug, Clone)]
pub struct Cartella {
    pub percorso: Box<str>,
    pub norm: Box<str>,
    /// +15 cartelle dell'utente, -40 cartelle di sistema
    pub peso: i32,
    pub download: bool,
}

/// Come pesare il senso (misurati sul banco di sviluppo, non su quello finale)
pub const SENSO_PESO: f32 = 1500.0;
pub const SENSO_SOGLIA: f32 = 0.2;
pub const SENSO_MARGINE: f32 = 0.15;
/// Quanto vale una parola che il file ha solo come tipo ("word" per un .docx): meno della parola scritta nel nome.
const PUNTI_TIPO: i32 = 55;

/// I candidati "per senso" del modello: voce -> somiglianza (coseno), e come pesarli.
#[derive(Default)]
pub struct Senso {
    pub voci: HashMap<u32, f32>,
    /// punti per ogni unita' di somiglianza sopra la soglia
    pub peso: f32,
    pub soglia: f32,
    /// senza le parole della frase, una voce entra solo se somiglia almeno (migliore - margine)
    pub margine: f32,
}

impl Senso {
    pub fn migliore(&self) -> f32 {
        self.voci.values().copied().fold(0.0, f32::max)
    }
}

#[derive(Default)]
pub struct Indice {
    pub voci: Vec<Voce>,
    pub cartelle: Vec<Cartella>,
    pub mappa: HashMap<Box<str>, u32>,
    /// percorso -> (volte aperto, ultima volta)
    pub uso: HashMap<String, (u32, i64)>,
    pub vive: usize,
    /// dizionario delle parole dei nomi: ogni nome e' una lista di numeri
    pub dizionario: Vec<Box<str>>,
    pub id_parola: HashMap<Box<str>, u32>,
    /// per ogni parola del dizionario: le voci che la contengono
    pub elenchi: Vec<Vec<u32>>,
    /// per ogni cartella: le voci dentro
    pub figli: Vec<Vec<u32>>,
    /// app e impostazioni (poche: si guardano sempre)
    pub speciali: Vec<u32>,
}

#[derive(Debug, Clone)]
pub struct Risultato {
    pub punti: i32,
    pub tipo: Tipo,
    pub nome: String,
    pub percorso: String,
    pub cartella: String,
    pub mtime: i64,
    pub dim: u64,
    pub perche: &'static str,
    pub apri: String,
}

pub const SEP: char = if cfg!(windows) { '\\' } else { '/' };

/// Cartelle che contano di piu' o di meno (nomi normalizzati di un pezzo del percorso).
fn peso_cartella(norm: &str) -> i32 {
    let mut p = 0;
    for (k, v) in [
        (" desktop ", 15), (" documenti ", 15), (" documents ", 15), (" download ", 15), (" downloads ", 15),
        (" immagini ", 15), (" pictures ", 15), (" video ", 10), (" videos ", 10), (" musica ", 10), (" music ", 10),
        (" onedrive ", 10), (" scrivania ", 15),
    ] {
        if norm.contains(k) {
            p = p.max(v);
        }
    }
    for k in [
        " windows ", " program files ", " program files x 86 ", " programdata ", " appdata ", " system 32 ", " winsxs ",
        " cache ", " caches ", " temp ", " tmp ", " node modules ", " git ", " site packages ", " lib ", " obj ", " bin ",
        " recycle bin ", " msocache ", " drivers ", " locale ", " locales ", " resources ", " assets ", " dist ",
    ] {
        if norm.contains(k) {
            return -40;
        }
    }
    p
}

/// "IMG_20231225_101010" / "2023-12-25" / "25 12 2023" nel nome -> giorno (secondi unix)
fn data_nel_nome(norm: &str) -> i64 {
    let w: Vec<&str> = norm.split_whitespace().collect();
    let valida = |y: i64, m: u32, d: u32| (1990..=2100).contains(&y) && (1..=12).contains(&m) && (1..=31).contains(&d);
    for (i, p) in w.iter().enumerate() {
        if p.len() == 8 && p.bytes().all(|b| b.is_ascii_digit()) {
            let y: i64 = p[..4].parse().unwrap_or(0);
            let m: u32 = p[4..6].parse().unwrap_or(0);
            let d: u32 = p[6..].parse().unwrap_or(0);
            if valida(y, m, d) {
                return giorni_da_data(y, m, d) * 86400;
            }
        }
        if i + 2 < w.len() && [p, &w[i + 1], &w[i + 2]].iter().all(|x| x.bytes().all(|b| b.is_ascii_digit())) {
            let (a, b, c) = (p.parse::<i64>().unwrap_or(0), w[i + 1].parse::<u32>().unwrap_or(0), w[i + 2].parse::<u32>().unwrap_or(0));
            if p.len() == 4 && valida(a, b, c) {
                return giorni_da_data(a, b, c) * 86400;
            }
            if w[i + 2].len() == 4 && valida(c as i64, b, a as u32) {
                return giorni_da_data(c as i64, b, a as u32) * 86400;
            }
        }
    }
    0
}

fn estensione(nome: &str) -> Box<str> {
    match nome.rsplit_once('.') {
        Some((a, e)) if !a.is_empty() && e.len() <= 5 && !e.contains(' ') => e.to_lowercase().into(),
        _ => "".into(),
    }
}

impl Indice {
    pub fn cartella(&mut self, percorso: &str) -> u32 {
        if let Some(&i) = self.mappa.get(percorso) {
            return i;
        }
        let norm = format!(" {} ", normalizza(percorso));
        let i = self.cartelle.len() as u32;
        self.figli.push(Vec::new());
        self.cartelle.push(Cartella {
            peso: peso_cartella(&norm),
            download: norm.contains(" download ") || norm.contains(" downloads "),
            norm: norm.into(),
            percorso: percorso.into(),
        });
        self.mappa.insert(percorso.into(), i);
        i
    }

    fn parola(&mut self, w: &str) -> u32 {
        if let Some(&i) = self.id_parola.get(w) {
            return i;
        }
        let i = self.dizionario.len() as u32;
        self.dizionario.push(w.into());
        self.elenchi.push(Vec::new());
        self.id_parola.insert(w.into(), i);
        i
    }

    pub fn aggiungi(&mut self, cartella: &str, nome: &str, tipo: Tipo, mtime: i64, dim: u64, apri: &str) {
        let c = self.cartella(cartella);
        let norm = normalizza(nome);
        let est = if tipo == Tipo::File { estensione(nome) } else { "".into() };
        let mut ids: Vec<u32> = norm.split(' ').filter(|w| !w.is_empty()).map(|w| self.parola(w)).collect();
        // "ZuK.docx" si spezza in "zu k docx": chi scrive "zuk" tutto attaccato lo deve trovare lo stesso
        if nome.chars().any(|c| c.is_uppercase()) {
            let unita = normalizza_unita(nome);
            if unita != norm {
                for w in unita.split(' ').filter(|w| !w.is_empty()) {
                    let id = self.parola(w);
                    if !ids.contains(&id) {
                        ids.push(id);
                    }
                }
            }
        }
        let ids: Box<[u32]> = ids.into();
        self.collega(self.voci.len() as u32, &ids, c, tipo);
        self.voci.push(Voce {
            ids,
            maschera: maschera(&norm),
            data_nome: if tipo == Tipo::File { data_nel_nome(&norm) } else { 0 },
            norm: format!(" {norm} ").into(),
            nome: nome.into(),
            est,
            cartella: c,
            tipo,
            mtime,
            dim,
            apri: apri.into(),
            viva: true,
        });
        self.vive += 1;
    }

    /// Toglie tutto quello che sta direttamente dentro `cartella` (prima di rileggerla).
    pub fn svuota_cartella(&mut self, cartella: &str) {
        if let Some(&c) = self.mappa.get(cartella) {
            let mut tolte = 0;
            for v in self.voci.iter_mut().filter(|v| v.cartella == c && v.viva && matches!(v.tipo, Tipo::File | Tipo::Cartella)) {
                v.viva = false;
                tolte += 1;
            }
            self.vive -= tolte;
        }
    }

    /// Toglie un percorso (file o cartella, con tutto quello che c'e' dentro).
    pub fn togli(&mut self, percorso: &str) {
        let (padre, nome) = match percorso.rsplit_once(['/', '\\']) {
            Some(x) => x,
            None => return,
        };
        let padre = if padre.is_empty() || padre.ends_with(':') { format!("{padre}{SEP}") } else { padre.to_string() };
        let dentro: Vec<u32> = self
            .mappa
            .iter()
            .filter(|(k, _)| &***k == percorso || (k.starts_with(percorso) && k[percorso.len()..].starts_with(['/', '\\'])))
            .map(|(_, &v)| v)
            .collect();
        let pc = self.mappa.get(padre.as_str()).copied();
        let mut tolte = 0;
        for v in self.voci.iter_mut().filter(|v| v.viva) {
            if (Some(v.cartella) == pc && &*v.nome == nome) || dentro.contains(&v.cartella) {
                v.viva = false;
                tolte += 1;
            }
        }
        self.vive -= tolte;
    }

    /// Toglie le voci morte (dopo tanti cambiamenti).
    pub fn compatta(&mut self) {
        self.voci.retain(|v| v.viva);
        self.vive = self.voci.len();
        self.ricollega();
    }

    /// Toglie app e impostazioni (prima di ricaricarle).
    pub fn togli_tipo(&mut self, t: Tipo) {
        let n = self.voci.iter().filter(|v| v.tipo == t && v.viva).count();
        self.voci.retain(|v| v.tipo != t);
        self.vive -= n;
        self.ricollega();
    }

    fn collega(&mut self, i: u32, ids: &[u32], c: u32, tipo: Tipo) {
        if matches!(tipo, Tipo::App | Tipo::Impostazione) {
            self.speciali.push(i);
            return;
        }
        for &w in ids {
            let e = &mut self.elenchi[w as usize];
            if e.last() != Some(&i) {
                e.push(i);
            }
        }
        self.figli[c as usize].push(i);
    }

    /// Rifa' gli elenchi dopo che le voci hanno cambiato posto.
    fn ricollega(&mut self) {
        self.elenchi.iter_mut().for_each(Vec::clear);
        self.figli.iter_mut().for_each(Vec::clear);
        self.speciali.clear();
        let voci = std::mem::take(&mut self.voci);
        for (i, v) in voci.iter().enumerate() {
            self.collega(i as u32, &v.ids, v.cartella, v.tipo);
        }
        self.voci = voci;
    }

    pub fn percorso(&self, v: &Voce) -> String {
        match v.tipo {
            Tipo::App | Tipo::Impostazione => v.apri.to_string(),
            _ => {
                let c = &self.cartelle[v.cartella as usize].percorso;
                if c.ends_with(['/', '\\']) {
                    format!("{c}{}", v.nome)
                } else {
                    format!("{c}{SEP}{}", v.nome)
                }
            }
        }
    }

    pub fn segna_uso(&mut self, percorso: &str, adesso: i64) {
        let e = self.uso.entry(percorso.to_string()).or_insert((0, 0));
        e.0 += 1;
        e.1 = adesso;
    }

    /// La voce di un percorso (file o cartella), se c'e'.
    pub fn trova(&self, percorso: &str) -> Option<u32> {
        let i = percorso.rfind(['\\', '/'])?;
        let (c, n) = (&percorso[..i], &percorso[i + 1..]);
        let ci = self.mappa.get(c).or_else(|| self.mappa.get(&percorso[..=i]))?;
        self.figli[*ci as usize].iter().copied().find(|&v| self.voci[v as usize].viva && &*self.voci[v as usize].nome == n)
    }

    pub fn cerca(&self, r: &Richiesta, adesso: i64, limite: usize) -> Vec<Risultato> {
        self.cerca_senso(r, adesso, limite, &Senso::default())
    }

    /// Come cerca, con in piu' i candidati "per senso" del modello (voce -> somiglianza):
    /// entrano anche se le parole non ci sono, e valgono di piu' quanto piu' somigliano.
    pub fn cerca_senso(&self, r: &Richiesta, adesso: i64, limite: usize, senso: &Senso) -> Vec<Risultato> {
        let senza_parole = r.parole.is_empty();
        if senza_parole && r.categoria.is_none() && r.periodo.is_none() && !r.scaricato {
            return vec![];
        }
        // punteggio di ogni cartella per ogni parola (una volta sola per ricerca)
        let per_cartella: Vec<Vec<u8>> = r
            .parole
            .iter()
            .map(|alt| self.cartelle.par_iter().map(|c| punti_parola(&c.norm, alt, false) as u8).collect())
            .collect();
        // per ogni parola: le maschere delle sue forme (per scartare i nomi che non possono contenerla)
        let maschere: Vec<Vec<(u64, bool)>> =
            r.parole.iter().map(|alt| alt.iter().map(|a| { let a = a.trim_start_matches('~'); (maschera(a), a.len() >= 4 && !a.contains(' ')) }).collect()).collect();
        // punti di ogni parola del dizionario, una volta sola per ricerca
        let per_parola: Vec<Vec<u8>> = r
            .parole
            .iter()
            .map(|alt| {
                self.dizionario
                    .par_iter()
                    .map(|w| {
                        let mut p = 0;
                        for (k, a) in alt.iter().enumerate() {
                            if a.contains(' ') {
                                continue;
                            }
                            p = p.max(match a.strip_prefix('~') {
                                // sinonimo del dizionario: solo parola intera o inizio, e conta meno
                                Some(d) => { let q = punti_singola(w, d); if q >= 80 { q * 6 / 10 } else { 0 } }
                                None => { let q = punti_singola(w, a); if k == 0 { q } else { q * 9 / 10 } }
                            });
                        }
                        p as u8
                    })
                    .collect()
            })
            .collect();
        let con_spazi: Vec<bool> = r.parole.iter().map(|alt| alt.iter().any(|a| a.contains(' '))).collect();
        let est_ok = |v: &Voce, c: Categoria| c.estensioni().contains(&&*v.est);
        // anche l'estensione conta: "word" trova i documenti Word (.doc, .docx) anche se nel nome non c'e' scritto,
        // "excel" i fogli, "foto" le immagini... Vale per i file, se le altre parole dette sono nel nome ("word zuk").
        // Non quando si e' detto di aprire un programma o si cerca tra programmi, impostazioni o cartelle.
        let tipi: Vec<Option<Categoria>> = r
            .parole
            .iter()
            .map(|alt| {
                if r.apri || r.categoria.is_some() || matches!(r.solo, Solo::App | Solo::Impostazione | Solo::Cartella) {
                    None
                } else {
                    tipo_della_parola(&alt[0])
                }
            })
            .collect();
        let del_tipo = |v: &Voce, c: Categoria| v.tipo == Tipo::File && c.estensioni_tipo().contains(&&*v.est);

        // quanto conta ogni parola: le parole rare contano di piu', quelle che non ci sono da nessuna parte
        // ("devo stampare...", "fa un rumore strano") non contano proprio: chi parla aggiunge sempre qualcosa
        let n_tot = self.vive.max(1) as f64;
        let usabili: Vec<usize> = (0..r.parole.len()).filter(|&k| !con_spazi[k]).collect();
        let insiemi: Vec<(usize, Vec<u32>)> = usabili
            .par_iter()
            .map(|&k| {
                let mut v: Vec<u32> = vec![];
                for (w, &p) in per_parola[k].iter().enumerate() {
                    if p > 0 {
                        v.extend_from_slice(&self.elenchi[w]);
                    }
                }
                for (c, &p) in per_cartella[k].iter().enumerate() {
                    if p > 0 {
                        v.extend_from_slice(&self.figli[c]);
                    }
                }
                for &i in &self.speciali {
                    if punti_parola(&self.voci[i as usize].norm, &r.parole[k], true) > 0 {
                        v.push(i);
                    }
                }
                if let Some(c) = tipi[k] {
                    v.extend(self.voci.iter().enumerate().filter(|(_, x)| x.viva && del_tipo(x, c)).map(|(i, _)| i as u32));
                }
                v.par_sort_unstable();
                v.dedup();
                (k, v)
            })
            .collect();
        let mut pesi: Vec<f64> = vec![1.0; r.parole.len()];
        for (k, v) in &insiemi {
            let ricorrenza = r.ricorrenza.map(|x| x.nome == r.parole[*k][0]).unwrap_or(false);
            pesi[*k] = if v.is_empty() && !ricorrenza { 0.0 } else { (n_tot / (v.len() as f64 + 1.0)).ln().max(0.0) + 1.0 };
        }
        let positivi: Vec<f64> = pesi.iter().copied().filter(|&p| p > 0.0).collect();
        if !senza_parole && positivi.is_empty() && senso.voci.is_empty() {
            return vec![];
        }
        let media = if positivi.is_empty() { 1.0 } else { positivi.iter().sum::<f64>() / positivi.len() as f64 };
        let fattori: Vec<f64> = pesi.iter().map(|&p| if p > 0.0 { (p / media).clamp(0.4, 2.0) } else { 0.0 }).collect();
        let peso_tot: f64 = pesi.iter().sum();
        let frase: String = r.parole.iter().zip(&pesi).filter(|(_, &p)| p > 0.0).map(|(a, _)| a[0].as_str()).collect::<Vec<_>>().join(" ");
        let frase_sp = format!(" {frase} ");
        let n_utili = positivi.len();
        // con una festa ("le foto di natale") contano anche le date: si guarda tutto
        let serve_tutto = senza_parole || r.ricorrenza.is_some() || con_spazi.iter().any(|&x| x);
        let candidati: Option<Vec<u32>> = if serve_tutto {
            None
        } else {
            let mut u: Vec<u32> = insiemi.into_iter().filter(|(k, _)| pesi[*k] > 0.0).flat_map(|(_, v)| v).collect();
            u.extend(senso.voci.keys().copied());
            u.par_sort_unstable();
            u.dedup();
            Some(u)
        };
        // parola con un errore di battitura: nei nomi del computer non c'e' mai scritta cosi', ma ce n'e' una quasi uguale
        let storpiata = per_parola.iter().any(|p| {
            let m = p.iter().copied().max().unwrap_or(0);
            m > 0 && m <= 50
        });
        let tutti: Vec<u32>;
        let elenco: &[u32] = match &candidati {
            Some(c) => c,
            None => {
                tutti = (0..self.voci.len() as u32).collect();
                &tutti
            }
        };

        let grezzi: Vec<(i32, i64, u32, u8)> = elenco
            .par_iter()
            .filter_map(|&i| {
                let v = &self.voci[i as usize];
                if !v.viva {
                    return None;
                }
                // il tipo detto ("la cartella", "il programma", "il file") conta molto ma non esclude:
                // "esplora file" e' un programma, "la cartella download" e' un collegamento
                let fuori_tipo = match (r.solo, v.tipo) {
                    (Solo::Tutto, _) => false,
                    (Solo::File, Tipo::File) | (Solo::Cartella, Tipo::Cartella) | (Solo::App, Tipo::App) => false,
                    (Solo::Impostazione, Tipo::Impostazione) => false,
                    (Solo::App, Tipo::Impostazione) => false,
                    (Solo::Cartella, Tipo::App) if v.apri.starts_with("shell:") && !v.apri.starts_with("shell:AppsFolder") => false,
                    (Solo::File, Tipo::Cartella) if !senza_parole => false,
                    _ if senza_parole => return None,
                    _ => true,
                };
                // il tipo di file detto ("foto", "musica") esclude gli altri file;
                // app e impostazioni restano possibili ma dopo ("il lettore per la musica", "lo sfondo con una foto")
                let mut fuori_categoria = false;
                if let Some(c) = r.categoria {
                    match v.tipo {
                        Tipo::File if est_ok(v, c) => {}
                        Tipo::Cartella if !senza_parole => {}
                        Tipo::App | Tipo::Impostazione if !senza_parole => fuori_categoria = true,
                        _ => return None,
                    }
                }
                let quando = if v.data_nome > 0 { v.data_nome } else { v.mtime };
                let cart = &self.cartelle[v.cartella as usize];
                let mut punti = 0i32;
                if fuori_tipo {
                    punti -= 50;
                }
                if fuori_categoria {
                    punti -= 30;
                }
                if let Some(p) = r.periodo {
                    if matches!(v.tipo, Tipo::App | Tipo::Impostazione) {
                        return None;
                    }
                    // "di ottobre", "2024": la data giusta, oppure scritto nel nome
                    let nel_nome = !r.nome_periodo.is_empty()
                        && r.nome_periodo.iter().all(|x| v.ids.iter().any(|&i| &*self.dizionario[i as usize] == x.as_str()));
                    if nel_nome {
                        punti += 30;
                    } else if quando < p.dal || quando > p.al {
                        return None;
                    }
                }
                if senza_parole && r.scaricato && !cart.download {
                    return None;
                }
                // quanto somiglia per senso (0 se il modello non l'ha proposta)
                let somiglia = senso.voci.get(&i).map(|&c| ((c - senso.soglia).max(0.0) * senso.peso) as i32).unwrap_or(0);
                let punti_prima = punti;
                let mut nel_nome = 0;
                let mut forti = 0;      // parole scritte proprio nel nome (uguali, all'inizio o dentro una parola)
                let mut solo_senso = false;
                let mut preso = 0.0f64;
                // parole che questo file ha solo come tipo ("word" per un .docx), e se ne manca qualcun'altra
                let mut per_tipo: Vec<(usize, i32, bool)> = vec![];
                let mut manca_altra = false;
                for (k, alt) in r.parole.iter().enumerate() {
                    if pesi[k] == 0.0 {
                        continue;
                    }
                    let f = fattori[k];
                    let n = if matches!(v.tipo, Tipo::App | Tipo::Impostazione) {
                        // poche voci, con i nomi attaccati/staccati ("wifi" = "Wi-Fi")
                        let possibile = maschere[k].iter().any(|&(m, lunga)| {
                            let manca = (m & !v.maschera).count_ones();
                            manca == 0 || (lunga && manca == 1)
                        });
                        if possibile { punti_parola(&v.norm, alt, true) } else { 0 }
                    } else {
                        let mut n = v.ids.iter().map(|&i| per_parola[k][i as usize]).max().unwrap_or(0) as i32;
                        if n < 100 && con_spazi[k] {
                            n = n.max(punti_parola(&v.norm, alt, false));
                        }
                        n
                    };
                    let mut dato = 0;
                    if n > 0 {
                        dato = n;
                        nel_nome += 1;
                        if n >= 54 {
                            forti += 1;
                        }
                    } else if let Some(ric) = r.ricorrenza.filter(|x| x.nome == alt[0]) {
                        // feste: "natale" vale anche come data (foto scattate a Natale)
                        if v.tipo == Tipo::File && dentro_ricorrenza(quando, ric.dal, ric.al) {
                            dato = 60;
                        }
                    }
                    if dato == 0 && matches!(v.tipo, Tipo::File | Tipo::Cartella) {
                        dato = per_cartella[k][v.cartella as usize] as i32 / 2;
                    }
                    // il tipo del file vale la parola ("word" per un .docx): si decide alla fine, se le altre ci sono
                    if dato < PUNTI_TIPO && tipi[k].map(|c| del_tipo(v, c)).unwrap_or(false) {
                        per_tipo.push((k, dato, n > 0));
                        continue;
                    }
                    if dato > 0 {
                        punti += (dato as f64 * f) as i32;
                        preso += pesi[k];
                    } else {
                        punti -= (25.0 * f) as i32;
                        manca_altra = true;
                    }
                }
                let solo_tipo = !per_tipo.is_empty() && !manca_altra && nel_nome == 0;
                for &(k, dato, gia_nel_nome) in &per_tipo {
                    let f = fattori[k];
                    if !manca_altra {
                        punti += (PUNTI_TIPO as f64 * f) as i32;
                        preso += pesi[k];
                        if !gia_nel_nome {
                            nel_nome += 1;
                        }
                    } else if dato > 0 {
                        // il tipo non vale (manca un'altra parola): resta quel poco che aveva per il nome o la cartella
                        punti += (dato as f64 * f) as i32;
                        preso += pesi[k];
                    } else {
                        punti -= (25.0 * f) as i32;
                    }
                }
                // il nome intero dell'app detto ("microsoft word", "google chrome", "lettore multimediale"): basta quello
                let nome_intero = matches!(v.tipo, Tipo::App | Tipo::Impostazione) && !senza_parole && {
                    let nome = normalizza(&v.nome);
                    let detto = |w: &str| r.parole.iter().any(|alt| alt.iter().any(|a| a == w));
                    nome.split(' ').filter(|w| !w.is_empty()).all(detto)
                };
                if nome_intero {
                    punti += 80;
                }
                if !senza_parole && !nome_intero {
                    // le parole importanti devono esserci (almeno quasi meta' del peso, e con 3+ parole almeno 2)
                    if preso < peso_tot * 0.35 || (n_utili >= 3 && preso < peso_tot * 0.5 && nel_nome < 2) || preso == 0.0 {
                        // senza le parole si salva solo se somiglia quasi quanto il migliore per senso
                        let vicino = senso.voci.get(&i).map(|&c| c >= senso.migliore() - senso.margine).unwrap_or(false);
                        // una parola storpiata ("ospedle"): il modello del senso non la conosce e propone file a caso
                        if somiglia == 0 || !vicino || storpiata {
                            return None;
                        }
                        // le parole non ci sono, ma il senso si': vale il senso
                        punti = punti_prima;
                        nel_nome = 1;
                        solo_senso = true;
                    }
                    if nel_nome == 0 {
                        // solo per la cartella: va bene ma dopo
                        punti -= 20;
                    }
                }
                punti += somiglia;
                // tipo e posto
                punti += match v.tipo {
                    Tipo::App => 40 + if r.apri { 20 } else { 0 },
                    Tipo::Impostazione => 30 + if r.azione { 40 } else { 0 },
                    Tipo::Cartella => 5,
                    // "cambiare la password": si vuole l'impostazione, non il file
                    Tipo::File => if r.azione { -15 } else { 0 },
                };
                if matches!(v.tipo, Tipo::File | Tipo::Cartella) {
                    punti += cart.peso;
                    if r.scaricato && cart.download {
                        punti += 40;
                    }
                    // recente
                    let giorni = (adesso - v.mtime) / 86400;
                    punti += if giorni < 7 { 10 } else if giorni < 60 { 5 } else if giorni < 365 { 3 } else { 0 };
                    if v.nome.starts_with('.') || v.nome.starts_with('~') {
                        punti -= 30;
                    }
                }
                // nome intero uguale alla frase ("word" = "Word", "bolletta luce" = "bolletta luce.pdf")
                if !senza_parole {
                    let senza_est = v.norm.trim().strip_suffix(&*v.est).map(str::trim).unwrap_or(v.norm.trim());
                    if senza_est == frase {
                        punti += 50;
                    } else if r.parole.len() > 1 && v.norm.contains(frase_sp.as_str()) {
                        punti += 20;
                    }
                    // nomi corti prima (a parita'); chi c'e' solo per il tipo va per data, il nome non c'entra
                    if !solo_tipo {
                        punti -= (v.norm.len() as i32 / 12).min(8);
                    }
                }
                // 2 = le parole cercate sono proprio nel nome; 1 = deve una parte dei punti al senso
                let segno = if !senza_parole && n_utili > 0 && forti == n_utili { 2 } else if solo_senso || somiglia > 0 { 1 } else { 0 };
                Some((punti, quando, i, segno))
            })
            .collect();
        // se qualcosa ha nel nome proprio le parole cercate ("mrossi" -> la cartella mrossi), quello che e' entrato solo
        // "per senso" viene dopo: per un nome proprio o una parola inventata il modello del senso propone cose a caso
        let soglia_nome = grezzi.iter().filter(|t| t.3 == 2).map(|t| t.0).min();
        let mut trovati: Vec<(i32, i64, u32)> = grezzi
            .into_iter()
            .map(|(p, q, i, segno)| match soglia_nome {
                Some(m) if segno == 1 => (p.min(m - 1), q, i),
                _ => (p, q, i),
            })
            .collect();

        // usati spesso: prima (solo per i migliori, per non costruire tutti i percorsi)
        if !self.uso.is_empty() {
            for t in trovati.iter_mut() {
                let v = &self.voci[t.2 as usize];
                if let Some(&(volte, quando)) = self.uso.get(&self.percorso(v)) {
                    let giorni = (adesso - quando) / 86400;
                    t.0 += (volte as i32 * 10).min(50) + if giorni < 7 { 15 } else { 0 };
                }
            }
        }
        if r.recente || senza_parole {
            // "l'ultimo pdf": prima per data, tra quelli che vanno bene
            let migliore = trovati.iter().map(|t| t.0).max().unwrap_or(0);
            trovati.retain(|t| t.0 >= migliore - 60.max(migliore * 45 / 100));
            trovati.par_sort_unstable_by(|a, b| b.1.cmp(&a.1).then(b.0.cmp(&a.0)));
        } else {
            trovati.par_sort_unstable_by(|a, b| b.0.cmp(&a.0).then(b.1.cmp(&a.1)));
        }
        let mut visti = std::collections::HashSet::new();
        trovati
            .into_iter()
            .filter(|t| {
                let v = &self.voci[t.2 as usize];
                v.apri.is_empty() || visti.insert(v.apri.clone())
            })
            .take(limite)
            .map(|(punti, _, i)| {
                let v = &self.voci[i as usize];
                Risultato {
                    punti,
                    tipo: v.tipo,
                    nome: v.nome.to_string(),
                    percorso: self.percorso(v),
                    cartella: self.cartelle[v.cartella as usize].percorso.to_string(),
                    mtime: if v.data_nome > 0 { v.data_nome } else { v.mtime },
                    dim: v.dim,
                    perche: "nome",
                    apri: if v.apri.is_empty() { self.percorso(v) } else { v.apri.to_string() },
                }
            })
            .collect()
    }

    // ---------- salvataggio (binario semplice, per ripartire subito) ----------

    pub fn salva(&self, w: &mut impl Write) -> io::Result<()> {
        w.write_all(b"GCI2")?;
        scrivi_n(w, self.cartelle.len() as u64)?;
        for c in &self.cartelle {
            scrivi_s(w, &c.percorso)?;
        }
        let vive: Vec<&Voce> = self.voci.iter().filter(|v| v.viva && matches!(v.tipo, Tipo::File | Tipo::Cartella)).collect();
        scrivi_n(w, vive.len() as u64)?;
        for v in vive {
            scrivi_s(w, &v.nome)?;
            scrivi_n(w, v.cartella as u64)?;
            w.write_all(&[v.tipo as u8])?;
            scrivi_n(w, v.mtime as u64)?;
            scrivi_n(w, v.dim)?;
        }
        scrivi_n(w, self.uso.len() as u64)?;
        for (k, (n, t)) in &self.uso {
            scrivi_s(w, k)?;
            scrivi_n(w, *n as u64)?;
            scrivi_n(w, *t as u64)?;
        }
        Ok(())
    }

    pub fn carica(r: &mut impl Read) -> io::Result<Indice> {
        let mut m = [0u8; 4];
        r.read_exact(&mut m)?;
        if &m != b"GCI2" {
            return Err(io::Error::new(io::ErrorKind::InvalidData, "indice di un'altra versione"));
        }
        let mut ix = Indice::default();
        let nc = leggi_n(r)?;
        let mut percorsi = Vec::with_capacity(nc as usize);
        for _ in 0..nc {
            let p = leggi_s(r)?;
            ix.cartella(&p);
            percorsi.push(p);
        }
        let nv = leggi_n(r)?;
        ix.voci.reserve(nv as usize);
        for _ in 0..nv {
            let nome = leggi_s(r)?;
            let c = leggi_n(r)? as usize;
            let mut t = [0u8];
            r.read_exact(&mut t)?;
            let mtime = leggi_n(r)? as i64;
            let dim = leggi_n(r)?;
            let cart = percorsi.get(c).ok_or_else(|| io::Error::new(io::ErrorKind::InvalidData, "cartella"))?.clone();
            ix.aggiungi(&cart, &nome, Tipo::da(t[0]), mtime, dim, "");
        }
        let nu = leggi_n(r)?;
        for _ in 0..nu {
            let k = leggi_s(r)?;
            let n = leggi_n(r)? as u32;
            let t = leggi_n(r)? as i64;
            ix.uso.insert(k, (n, t));
        }
        Ok(ix)
    }
}

fn scrivi_n(w: &mut impl Write, mut n: u64) -> io::Result<()> {
    // varint
    loop {
        let b = (n & 0x7f) as u8;
        n >>= 7;
        if n == 0 {
            return w.write_all(&[b]);
        }
        w.write_all(&[b | 0x80])?;
    }
}

fn leggi_n(r: &mut impl Read) -> io::Result<u64> {
    let mut n = 0u64;
    let mut s = 0;
    loop {
        let mut b = [0u8];
        r.read_exact(&mut b)?;
        n |= ((b[0] & 0x7f) as u64) << s;
        if b[0] & 0x80 == 0 {
            return Ok(n);
        }
        s += 7;
        if s > 63 {
            return Err(io::Error::new(io::ErrorKind::InvalidData, "numero"));
        }
    }
}

fn scrivi_s(w: &mut impl Write, s: &str) -> io::Result<()> {
    scrivi_n(w, s.len() as u64)?;
    w.write_all(s.as_bytes())
}

fn leggi_s(r: &mut impl Read) -> io::Result<String> {
    let n = leggi_n(r)? as usize;
    if n > 1 << 20 {
        return Err(io::Error::new(io::ErrorKind::InvalidData, "testo"));
    }
    let mut b = vec![0u8; n];
    r.read_exact(&mut b)?;
    String::from_utf8(b).map_err(|_| io::Error::new(io::ErrorKind::InvalidData, "utf8"))
}

fn dentro_ricorrenza(t: i64, dal: (u32, u32), al: (u32, u32)) -> bool {
    if t <= 0 {
        return false;
    }
    let (_, m, d) = data_da_giorni(t.div_euclid(86400));
    let x = (m, d);
    if dal <= al {
        x >= dal && x <= al
    } else {
        x >= dal || x <= al
    }
}

/// Punti di una parola del nome `w` per la parola cercata `a`: uguale 100, inizio 80, dentro 60, un errore 50.
/// (Anche una lettera sola vale come inizio: arriva fin qui solo quando e' tutta la ricerca - "j" con un tasto filtro acceso -
/// perche' dentro una frase le lettere da sole le toglie `capisci`.)
#[inline]
pub fn punti_singola(w: &str, a: &str) -> i32 {
    if w == a {
        100
    } else if !a.is_empty() && w.starts_with(a) {
        80
    } else if a.len() >= 4 && w.len() > a.len() && w.contains(a) {
        60
    } else if a.len() >= 4 && w.len() >= 4 && w.len().abs_diff(a.len()) <= 1 && un_errore(w, a) {
        50
    } else if a.len() >= 6 && w.len() >= 6 && {
        // stessa famiglia di parole: "condominiale" ~ "condominio", "pensionato" ~ "pensione"
        let cp = w.bytes().zip(a.bytes()).take_while(|(x, y)| x == y).count();
        cp >= 7 && cp + 3 >= a.len().min(w.len())
    } {
        45
    } else {
        0
    }
}

/// Punti di una parola cercata (con i suoi sinonimi) dentro un testo normalizzato " a b c ".
/// Nel nome: uguale 100, inizio di parola 80, dentro una parola 60, con un errore 50. Sinonimi un po' meno.
pub fn punti_parola(norm: &str, alt: &[String], errori: bool) -> i32 {
    let mut migliore = 0;
    for (k, a) in alt.iter().enumerate() {
        let (a, debole) = match a.strip_prefix('~') { Some(d) => (d, true), None => (a.as_str(), false) };
        let molt = if debole { 6 } else if k == 0 { 10 } else { 9 };
        let mut p = 0;
        if a.contains(' ') {
            if norm.contains(&format!(" {a} ")) {
                p = 100;
            }
        } else {
            for w in norm.split(' ').filter(|w| !w.is_empty()) {
                let mut q = punti_singola(w, a);
                if (q == 50 && !errori) || (debole && q < 80) {
                    q = 0;
                }
                p = p.max(q);
                if p == 100 {
                    break;
                }
            }
            // parole attaccate o staccate: "wifi" = "Wi-Fi", "bluetooth" = "blue tooth"
            if p < 80 && a.len() >= 4 && !debole {
                let mut w = norm.split(' ').filter(|w| !w.is_empty());
                let (mut w1, mut w2) = (w.next(), w.next());
                while let (Some(x), Some(y)) = (w1, w2) {
                    let w3 = w.next();
                    if let Some(resto) = a.strip_prefix(x) {
                        if !resto.is_empty() && (y == resto || (w3.is_some() && resto.strip_prefix(y) == w3)) {
                            p = p.max(90);
                        }
                    }
                    (w1, w2) = (Some(y), w3);
                }
            }
        }
        migliore = migliore.max(p * molt / 10);
        if migliore == 100 {
            break;
        }
    }
    migliore
}

#[cfg(test)]
mod test {
    use super::*;
    use crate::linguaggio::capisci;

    const ADESSO: i64 = 1_797_328_800; // 15/12/2026 10:00

    fn giorno(y: i64, m: u32, d: u32) -> i64 {
        giorni_da_data(y, m, d) * 86400 + 12 * 3600
    }

    fn indice() -> Indice {
        let mut ix = Indice::default();
        let u = "/home/papa";
        ix.aggiungi(&format!("{u}/Documenti/Bollette"), "Bolletta_Luce_Dicembre2024.pdf", Tipo::File, giorno(2024, 12, 20), 100, "");
        ix.aggiungi(&format!("{u}/Documenti/Bollette"), "fattura enel gas marzo.pdf", Tipo::File, giorno(2025, 3, 3), 100, "");
        ix.aggiungi(&format!("{u}/Documenti"), "Carta d'identità.jpg", Tipo::File, giorno(2022, 5, 1), 100, "");
        ix.aggiungi(&format!("{u}/Documenti"), "Bollette", Tipo::Cartella, giorno(2025, 3, 3), 0, "");
        ix.aggiungi(&format!("{u}/Immagini/Natale 2023"), "IMG_20231225_101010.jpg", Tipo::File, giorno(2024, 1, 10), 100, "");
        ix.aggiungi(&format!("{u}/Immagini/Telefono"), "IMG_20231224_200000.jpg", Tipo::File, giorno(2024, 1, 10), 100, "");
        ix.aggiungi(&format!("{u}/Immagini/Telefono"), "IMG_20230801_090000.jpg", Tipo::File, giorno(2024, 1, 10), 100, "");
        ix.aggiungi(&format!("{u}/Downloads"), "referto analisi.pdf", Tipo::File, ADESSO - 86400, 100, "");
        ix.aggiungi(&format!("{u}/Downloads"), "manuale lavatrice.pdf", Tipo::File, ADESSO - 40 * 86400, 100, "");
        ix.aggiungi("/usr/lib/office", "word.dll", Tipo::File, giorno(2020, 1, 1), 100, "");
        ix.aggiungi("", "Word", Tipo::App, 0, 0, "shell:AppsFolder\\Microsoft.Office.WINWORD");
        ix.aggiungi("", "Wi-Fi", Tipo::Impostazione, 0, 0, "ms-settings:network-wifi");
        ix
    }

    fn primo(ix: &Indice, q: &str) -> String {
        let r = ix.cerca(&capisci(q, ADESSO), ADESSO, 5);
        r.first().map(|x| x.nome.clone()).unwrap_or_default()
    }

    #[test]
    fn nomi_e_errori() {
        let ix = indice();
        assert_eq!(primo(&ix, "bolletta luce"), "Bolletta_Luce_Dicembre2024.pdf");
        assert_eq!(primo(&ix, "boletta luce"), "Bolletta_Luce_Dicembre2024.pdf");
        assert_eq!(primo(&ix, "la fattura del gas"), "fattura enel gas marzo.pdf");
        assert_eq!(primo(&ix, "dove ho messo la carta d'identita"), "Carta d'identità.jpg");
        assert_eq!(primo(&ix, "manuale della lavatrice"), "manuale lavatrice.pdf");
    }

    #[test]
    fn una_o_due_lettere_sono_l_inizio_del_nome() {
        let ix = indice();
        let nomi = |q: &str| -> Vec<String> { ix.cerca(&capisci(q, ADESSO), ADESSO, 20).iter().map(|x| x.nome.clone()).collect() };
        // due lettere: i nomi con una parola che comincia cosi'
        let wo = nomi("wo");
        assert!(wo.contains(&"Word".to_string()) && wo.contains(&"word.dll".to_string()), "{wo:?}");
        assert!(nomi("xq").is_empty());
        // una lettera sola: lo stesso (prima non trovava niente)
        let w = nomi("w");
        assert!(w.contains(&"Word".to_string()) && w.contains(&"Wi-Fi".to_string()) && w.contains(&"word.dll".to_string()), "{w:?}");
        assert!(!w.contains(&"referto analisi.pdf".to_string()), "{w:?}");
        let m = nomi("m");
        assert!(m.contains(&"manuale lavatrice.pdf".to_string()) && m.contains(&"fattura enel gas marzo.pdf".to_string()), "{m:?}");
        assert!(nomi("q").is_empty());
        // in una frase la lettera da sola non conta, come prima: "manuale l" non diventa "manuale" + tutto quello che comincia per l
        assert_eq!(nomi("manuale l"), nomi("manuale"));
    }

    #[test]
    fn app_e_impostazioni() {
        let ix = indice();
        assert_eq!(primo(&ix, "apri word"), "Word");
        assert_eq!(primo(&ix, "impostazioni wifi"), "Wi-Fi");
    }

    #[test]
    fn foto_di_natale_anche_senza_nome() {
        let ix = indice();
        let r = ix.cerca(&capisci("le foto di natale", ADESSO), ADESSO, 10);
        let nomi: Vec<&str> = r.iter().map(|x| x.nome.as_str()).collect();
        assert!(nomi.contains(&"IMG_20231225_101010.jpg"), "{nomi:?}");
        assert!(nomi.contains(&"IMG_20231224_200000.jpg"), "{nomi:?}");
        assert!(!nomi.contains(&"IMG_20230801_090000.jpg"), "{nomi:?}");
    }

    #[test]
    fn scaricato_ieri() {
        let ix = indice();
        assert_eq!(primo(&ix, "il pdf che ho scaricato ieri"), "referto analisi.pdf");
        assert_eq!(primo(&ix, "l'ultimo pdf scaricato"), "referto analisi.pdf");
    }

    #[test]
    fn salva_e_carica() {
        let mut ix = indice();
        ix.segna_uso("/home/papa/Downloads/referto analisi.pdf", ADESSO);
        let mut b = vec![];
        ix.salva(&mut b).unwrap();
        let ix2 = Indice::carica(&mut b.as_slice()).unwrap();
        assert_eq!(ix2.vive, ix.vive - 2); // app e impostazioni si ricaricano a parte
        assert_eq!(primo(&ix2, "bolletta luce"), "Bolletta_Luce_Dicembre2024.pdf");
        assert_eq!(ix2.uso.len(), 1);
    }

    #[test]
    fn togli_e_svuota() {
        let mut ix = indice();
        ix.togli("/home/papa/Documenti/Bollette");
        assert_eq!(primo(&ix, "bolletta luce"), "");
        ix.svuota_cartella("/home/papa/Downloads");
        assert_eq!(primo(&ix, "referto"), "");
    }
}
