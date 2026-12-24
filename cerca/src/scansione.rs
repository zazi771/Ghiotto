//! Lettura dei dischi (in parallelo) e controllo dei cambiamenti.

use crate::indice::{Indice, Tipo};
use std::fs;
use std::path::{Path, PathBuf};
use std::sync::Mutex;
use std::time::UNIX_EPOCH;

pub struct Trovato {
    pub cartella: String,
    pub nome: String,
    pub dir: bool,
    pub mtime: i64,
    pub dim: u64,
}

/// Cartelle da non leggere (nome minuscolo). Sono di sistema o piene di file che nessuno cerca.
const SALTA_SEMPRE: &[&str] = &[
    "$recycle.bin", "system volume information", "$windows.~bt", "$windows.~ws", "$winreagent", "$sysreset",
    "config.msi", "msocache", "recovery", "perflogs", "windowsapps", "winsxs", "node_modules", ".git", ".svn", ".hg",
    "__pycache__", ".cache", ".npm", ".nuget", ".gradle", ".cargo", ".rustup", ".vs", ".idea", "appdata",
    "application data", "local settings", "$getcurrent", "onedrivetemp", "temp", "tmp", ".trash", ".local",
];

/// Cartelle da non leggere solo se sono subito sotto un disco ("C:\Windows").
const SALTA_IN_RADICE: &[&str] = &["windows", "programdata", "boot", "efi", "dev", "run", "snap", "usr", "var", "etc", "opt", "lib", "lib64", "bin", "sbin", "proc", "sys"];

const FILE_INUTILI: &[&str] = &["desktop.ini", "thumbs.db", "pagefile.sys", "hiberfil.sys", "swapfile.sys", "dumpstack.log.tmp", ".ds_store", "ntuser.dat"];

pub fn salta_cartella(nome: &str, in_radice: bool) -> bool {
    let n = nome.to_lowercase();
    SALTA_SEMPRE.contains(&n.as_str()) || (in_radice && SALTA_IN_RADICE.contains(&n.as_str()))
}

pub fn file_inutile(nome: &str) -> bool {
    let n = nome.to_lowercase();
    FILE_INUTILI.contains(&n.as_str()) || n.starts_with("~$") || n.ends_with(".tmp") || n.ends_with(".crdownload") || n.ends_with(".part")
}

/// Il percorso passa da una cartella da saltare? (per i cambiamenti visti dal controllo)
pub fn percorso_da_saltare(p: &Path, radici: &[PathBuf]) -> bool {
    let radice = radici.iter().find(|r| p.starts_with(r));
    let resto = match radice {
        Some(r) => p.strip_prefix(r).unwrap_or(p),
        None => return true,
    };
    let pezzi: Vec<_> = resto.components().collect();
    for (i, c) in pezzi.iter().enumerate() {
        let n = c.as_os_str().to_string_lossy();
        let ultimo = i + 1 == pezzi.len();
        if (!ultimo && salta_cartella(&n, i == 0 && is_disco(radice.unwrap()))) || (ultimo && file_inutile(&n)) {
            return true;
        }
    }
    false
}

fn is_disco(r: &Path) -> bool {
    r.parent().is_none()
}

fn mtime(m: &fs::Metadata) -> i64 {
    m.modified().ok().and_then(|t| t.duration_since(UNIX_EPOCH).ok()).map(|d| d.as_secs() as i64).unwrap_or(0)
}

#[cfg(windows)]
fn nascosto_di_sistema(m: &fs::Metadata) -> bool {
    use std::os::windows::fs::MetadataExt;
    let a = m.file_attributes();
    // nascosto E di sistema (come "Dati applicazioni"), oppure collegamento interno
    (a & 0x2 != 0 && a & 0x4 != 0) || a & 0x400 != 0
}
#[cfg(not(windows))]
fn nascosto_di_sistema(_m: &fs::Metadata) -> bool {
    false
}

/// Legge `dir` e tutto quello che c'e' sotto, in parallelo; `invia` riceve un pacco per cartella.
pub fn scandisci<F: Fn(Vec<Trovato>) + Sync>(dir: &Path, in_radice: bool, invia: &F) {
    rayon::scope(|s| leggi(s, dir.to_path_buf(), in_radice, invia));
}

fn leggi<'a, F: Fn(Vec<Trovato>) + Sync>(s: &rayon::Scope<'a>, dir: PathBuf, in_radice: bool, invia: &'a F) {
    let it = match fs::read_dir(&dir) {
        Ok(x) => x,
        Err(_) => return,
    };
    let cartella = dir.to_string_lossy().to_string();
    let mut pacco = Vec::new();
    for e in it.flatten() {
        let nome = e.file_name().to_string_lossy().to_string();
        let ft = match e.file_type() {
            Ok(x) => x,
            Err(_) => continue,
        };
        if ft.is_symlink() {
            continue; // niente giri infiniti (giunzioni di Windows)
        }
        let m = match e.metadata() {
            Ok(m) => m,
            Err(_) => continue,
        };
        if nascosto_di_sistema(&m) {
            continue;
        }
        if ft.is_dir() {
            if salta_cartella(&nome, in_radice) {
                continue;
            }
            let figlio = e.path();
            s.spawn(move |s| leggi(s, figlio, false, invia));
            pacco.push(Trovato { cartella: cartella.clone(), nome, dir: true, mtime: mtime(&m), dim: 0 });
        } else {
            if file_inutile(&nome) {
                continue;
            }
            pacco.push(Trovato { cartella: cartella.clone(), nome, dir: false, mtime: mtime(&m), dim: m.len() });
        }
    }
    if !pacco.is_empty() {
        invia(pacco);
    }
}

/// Legge tutte le radici e costruisce un indice nuovo (solo file e cartelle).
pub fn indice_completo(radici: &[PathBuf]) -> Indice {
    indice_completo_con(radici, &|_| {})
}

/// Come `indice_completo`, ma dice man mano quante cose ha letto (per la percentuale).
pub fn indice_completo_con<F: Fn(usize) + Sync>(radici: &[PathBuf], passo: &F) -> Indice {
    let raccolti: Mutex<Vec<Vec<Trovato>>> = Mutex::new(Vec::new());
    let letti = std::sync::atomic::AtomicUsize::new(0);
    for r in radici {
        scandisci(r, is_disco(r), &|p| {
            passo(letti.fetch_add(p.len(), std::sync::atomic::Ordering::Relaxed) + p.len());
            raccolti.lock().unwrap().push(p)
        });
    }
    let mut ix = Indice::default();
    for pacco in raccolti.into_inner().unwrap() {
        for t in pacco {
            ix.aggiungi(&t.cartella, &t.nome, if t.dir { Tipo::Cartella } else { Tipo::File }, t.mtime, t.dim, "");
        }
    }
    ix
}

/// Un percorso e' cambiato (creato, tolto, rinominato, modificato): l'indice lo segue.
pub fn aggiorna(ix: &mut Indice, p: &Path, radici: &[PathBuf]) {
    if percorso_da_saltare(p, radici) {
        return;
    }
    let s = p.to_string_lossy().to_string();
    ix.togli(&s);
    let m = match fs::symlink_metadata(p) {
        Ok(m) => m,
        Err(_) => return, // tolto
    };
    if m.file_type().is_symlink() || nascosto_di_sistema(&m) {
        return;
    }
    let (padre, nome) = match (p.parent(), p.file_name()) {
        (Some(a), Some(b)) => (a.to_string_lossy().to_string(), b.to_string_lossy().to_string()),
        _ => return,
    };
    if m.is_dir() {
        ix.aggiungi(&padre, &nome, Tipo::Cartella, mtime(&m), 0, "");
        let raccolti: Mutex<Vec<Trovato>> = Mutex::new(Vec::new());
        scandisci(p, false, &|pacco| raccolti.lock().unwrap().extend(pacco));
        for t in raccolti.into_inner().unwrap() {
            ix.aggiungi(&t.cartella, &t.nome, if t.dir { Tipo::Cartella } else { Tipo::File }, t.mtime, t.dim, "");
        }
    } else {
        ix.aggiungi(&padre, &nome, Tipo::File, mtime(&m), m.len(), "");
    }
}

/// I dischi fissi del computer (C:\, D:\ ...). Fuori da Windows: la cartella dell'utente.
#[cfg(windows)]
pub fn dischi() -> Vec<PathBuf> {
    use windows_sys::Win32::Storage::FileSystem::{GetDriveTypeW, GetLogicalDrives};
    let mut v = vec![];
    let maschera = unsafe { GetLogicalDrives() };
    for i in 0..26u32 {
        if maschera & (1 << i) == 0 {
            continue;
        }
        let lettera = (b'A' + i as u8) as char;
        let radice: Vec<u16> = format!("{lettera}:\\\0").encode_utf16().collect();
        // 3 = disco fisso
        if unsafe { GetDriveTypeW(radice.as_ptr()) } == 3 {
            v.push(PathBuf::from(format!("{lettera}:\\")));
        }
    }
    v
}

/// Quante cose ci si aspetta di leggere la prima volta (stima dallo spazio occupato: circa 3000 per GB).
#[cfg(windows)]
pub fn stima_voci(radici: &[PathBuf]) -> usize {
    use windows_sys::Win32::Storage::FileSystem::GetDiskFreeSpaceExW;
    let mut tot = 0u64;
    for r in radici {
        let w: Vec<u16> = format!("{}\0", r.to_string_lossy()).encode_utf16().collect();
        let (mut libero, mut tutto) = (0u64, 0u64);
        if unsafe { GetDiskFreeSpaceExW(w.as_ptr(), std::ptr::null_mut(), &mut tutto, &mut libero) } != 0 {
            tot += tutto.saturating_sub(libero);
        }
    }
    ((tot >> 30) as usize * 3000).max(50_000)
}

#[cfg(not(windows))]
pub fn stima_voci(_radici: &[PathBuf]) -> usize {
    50_000
}

#[cfg(not(windows))]
pub fn dischi() -> Vec<PathBuf> {
    std::env::var_os("HOME").map(PathBuf::from).into_iter().collect()
}

#[cfg(test)]
mod test {
    use super::*;
    use crate::linguaggio::capisci;

    fn albero(nome: &str) -> PathBuf {
        let d = std::env::temp_dir().join(format!("ghiotto_cerca_{nome}_{}", std::process::id()));
        let _ = fs::remove_dir_all(&d);
        for (p, testo) in [
            ("Documenti/Bollette/bolletta luce.pdf", "x"),
            ("Documenti/lettera avvocato.docx", "x"),
            ("Immagini/Natale/IMG_20231225_1.jpg", "x"),
            ("progetto/node_modules/bolletta/index.js", "x"),
            ("Documenti/desktop.ini", "x"),
        ] {
            let f = d.join(p);
            fs::create_dir_all(f.parent().unwrap()).unwrap();
            fs::write(f, testo).unwrap();
        }
        d
    }

    #[test]
    fn legge_e_salta() {
        let d = albero("legge");
        let ix = indice_completo(&[d.clone()]);
        let nomi: Vec<&str> = ix.voci.iter().map(|v| &*v.nome).collect();
        assert!(nomi.contains(&"bolletta luce.pdf"));
        assert!(nomi.contains(&"Natale"));
        assert!(!nomi.contains(&"index.js"), "node_modules va saltata");
        assert!(!nomi.contains(&"desktop.ini"));
        let r = ix.cerca(&capisci("bolletta", 0), 0, 5);
        assert_eq!(r[0].nome, "bolletta luce.pdf");
        assert_eq!(r[0].percorso, d.join("Documenti/Bollette/bolletta luce.pdf").to_string_lossy());
        fs::remove_dir_all(d).unwrap();
    }

    #[test]
    fn segue_i_cambiamenti() {
        let d = albero("segue");
        let radici = vec![d.clone()];
        let mut ix = indice_completo(&radici);
        // nuovo file
        let f = d.join("Documenti/ricetta tiramisu.txt");
        fs::write(&f, "uova").unwrap();
        aggiorna(&mut ix, &f, &radici);
        assert_eq!(ix.cerca(&capisci("tiramisu", 0), 0, 5).len(), 1);
        // cartella rinominata: il vecchio nome sparisce, il nuovo c'e' con tutto dentro
        let vecchia = d.join("Documenti/Bollette");
        let nuova = d.join("Documenti/Utenze");
        fs::rename(&vecchia, &nuova).unwrap();
        aggiorna(&mut ix, &vecchia, &radici);
        aggiorna(&mut ix, &nuova, &radici);
        let r = ix.cerca(&capisci("bolletta luce", 0), 0, 5);
        // (anche la cartella "Utenze" va bene: utenze = bollette)
        assert!(!r.is_empty() && r.iter().all(|x| x.percorso.contains("Utenze")), "{r:?}");
        assert!(r.iter().any(|x| x.nome == "bolletta luce.pdf"));
        // tolto
        fs::remove_file(&f).unwrap();
        aggiorna(&mut ix, &f, &radici);
        assert!(ix.cerca(&capisci("tiramisu", 0), 0, 5).is_empty());
        fs::remove_dir_all(d).unwrap();
    }
}
