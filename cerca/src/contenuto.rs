//! Testo dentro i documenti (txt, docx, odt, xlsx, pptx, pdf) in un indice SQLite FTS5 locale.

use rusqlite::{params, Connection};
use std::io::Read;
use std::path::Path;

pub const ESTENSIONI: &[&str] = &["txt", "md", "csv", "log", "rtf", "docx", "odt", "xlsx", "ods", "pptx", "odp", "pdf", "eml", "html", "htm"];
const MAX_BYTE: u64 = 40 * 1024 * 1024;
const MAX_TESTO: usize = 400_000;

pub struct Contenuto {
    db: Connection,
}

pub struct Trovato {
    pub percorso: String,
    pub estratto: String,
}

impl Contenuto {
    pub fn apri(file: &Path) -> rusqlite::Result<Contenuto> {
        let db = Connection::open(file)?;
        db.execute_batch(
            "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL;
             CREATE TABLE IF NOT EXISTS visti(percorso TEXT PRIMARY KEY, mtime INTEGER, dim INTEGER);
             CREATE VIRTUAL TABLE IF NOT EXISTS testi USING fts5(percorso UNINDEXED, testo, tokenize='unicode61 remove_diacritics 2');",
        )?;
        Ok(Contenuto { db })
    }

    /// Serve rileggerlo? (nuovo o cambiato)
    pub fn da_leggere(&self, percorso: &str, mtime: i64, dim: u64) -> bool {
        let r: rusqlite::Result<(i64, i64)> =
            self.db.query_row("SELECT mtime, dim FROM visti WHERE percorso=?1", params![percorso], |r| Ok((r.get(0)?, r.get(1)?)));
        !matches!(r, Ok((m, d)) if m == mtime && d as u64 == dim)
    }

    pub fn metti(&self, percorso: &str, mtime: i64, dim: u64, testo: &str) -> rusqlite::Result<()> {
        self.db.execute("DELETE FROM testi WHERE percorso=?1", params![percorso])?;
        if !testo.trim().is_empty() {
            self.db.execute("INSERT INTO testi(percorso, testo) VALUES (?1, ?2)", params![percorso, testo])?;
        }
        self.db.execute("INSERT OR REPLACE INTO visti(percorso, mtime, dim) VALUES (?1, ?2, ?3)", params![percorso, mtime, dim as i64])?;
        Ok(())
    }

    pub fn togli(&self, percorso: &str) -> rusqlite::Result<()> {
        self.db.execute("DELETE FROM testi WHERE percorso=?1", params![percorso])?;
        self.db.execute("DELETE FROM visti WHERE percorso=?1", params![percorso])?;
        Ok(())
    }

    pub fn inizia(&self) {
        let _ = self.db.execute_batch("BEGIN");
    }
    pub fn conferma(&self) {
        let _ = self.db.execute_batch("COMMIT");
    }

    pub fn percorsi(&self) -> Vec<String> {
        let mut st = match self.db.prepare("SELECT percorso FROM visti") {
            Ok(s) => s,
            Err(_) => return vec![],
        };
        st.query_map([], |r| r.get(0)).map(|it| it.flatten().collect()).unwrap_or_default()
    }

    /// Parole (gia' normalizzate) con i sinonimi: ogni gruppo deve esserci (una delle parole, anche come inizio).
    pub fn cerca(&self, parole: &[Vec<String>], limite: usize) -> Vec<Trovato> {
        if parole.is_empty() {
            return vec![];
        }
        let q = parole
            .iter()
            .map(|alt| {
                let a: Vec<String> = alt
                    .iter()
                    .filter(|w| !w.starts_with('~'))   // i sinonimi deboli del dizionario: nel testo sono solo rumore
                    .map(|w| {
                        let pezzi: Vec<String> = w.split(' ').filter(|x| !x.is_empty()).map(|x| format!("\"{}\"", x.replace('"', ""))).collect();
                        if pezzi.len() > 1 {
                            format!("({})", pezzi.join(" "))
                        } else {
                            format!("{}*", pezzi.first().cloned().unwrap_or_default())
                        }
                    })
                    .collect();
                format!("({})", a.join(" OR "))
            })
            .collect::<Vec<_>>()
            .join(" AND ");
        let mut st = match self.db.prepare(
            "SELECT percorso, snippet(testi, 1, '[', ']', '…', 12) FROM testi WHERE testi MATCH ?1 ORDER BY rank LIMIT ?2",
        ) {
            Ok(s) => s,
            Err(_) => return vec![],
        };
        st.query_map(params![q, limite as i64], |r| Ok(Trovato { percorso: r.get(0)?, estratto: r.get(1)? }))
            .map(|it| it.flatten().collect())
            .unwrap_or_default()
    }
}

/// Il testo di un documento (vuoto se non si riesce o non e' un tipo che si legge).
pub fn estrai(p: &Path) -> String {
    let est = p.extension().and_then(|e| e.to_str()).map(|e| e.to_lowercase()).unwrap_or_default();
    if !ESTENSIONI.contains(&est.as_str()) {
        return String::new();
    }
    match std::fs::metadata(p) {
        Ok(m) if m.len() <= MAX_BYTE => {}
        _ => return String::new(),
    }
    let mut t = match est.as_str() {
        "txt" | "md" | "csv" | "log" | "eml" => leggi_testo(p),
        "html" | "htm" => senza_tag(&leggi_testo(p)),
        "rtf" => rtf(&leggi_testo(p)),
        "docx" => xml_in_zip(p, |n| n == "word/document.xml" || n.starts_with("word/header") || n.starts_with("word/footer")),
        "xlsx" => xml_in_zip(p, |n| n == "xl/sharedStrings.xml"),
        "pptx" => xml_in_zip(p, |n| n.starts_with("ppt/slides/slide") && n.ends_with(".xml")),
        "odt" | "ods" | "odp" => xml_in_zip(p, |n| n == "content.xml"),
        "pdf" => pdf(p),
        _ => String::new(),
    };
    if t.len() > MAX_TESTO {
        let mut fine = MAX_TESTO;
        while !t.is_char_boundary(fine) {
            fine -= 1;
        }
        t.truncate(fine);
    }
    t
}

fn leggi_testo(p: &Path) -> String {
    let mut b = vec![];
    if let Ok(f) = std::fs::File::open(p) {
        let _ = f.take(8 * 1024 * 1024).read_to_end(&mut b);
    }
    match String::from_utf8(b) {
        Ok(s) => s,
        // file vecchi di Windows: Latin-1
        Err(e) => e.into_bytes().iter().map(|&c| c as char).collect(),
    }
}

fn senza_tag(s: &str) -> String {
    let mut out = String::with_capacity(s.len() / 2);
    let mut dentro = false;
    for c in s.chars() {
        match c {
            '<' => dentro = true,
            '>' => {
                dentro = false;
                out.push(' ');
            }
            c if !dentro => out.push(c),
            _ => {}
        }
    }
    out
}

fn rtf(s: &str) -> String {
    // toglie comandi \parola e graffe: basta per cercare
    let mut out = String::new();
    let mut it = s.chars().peekable();
    while let Some(c) = it.next() {
        match c {
            '\\' => {
                while matches!(it.peek(), Some(c) if c.is_ascii_alphanumeric() || *c == '-') {
                    it.next();
                }
                out.push(' ');
            }
            '{' | '}' => {}
            c => out.push(c),
        }
    }
    out
}

fn xml_in_zip(p: &Path, scegli: impl Fn(&str) -> bool) -> String {
    let f = match std::fs::File::open(p) {
        Ok(f) => f,
        Err(_) => return String::new(),
    };
    let mut z = match zip::ZipArchive::new(f) {
        Ok(z) => z,
        Err(_) => return String::new(),
    };
    let mut out = String::new();
    for i in 0..z.len() {
        let mut e = match z.by_index(i) {
            Ok(e) => e,
            Err(_) => continue,
        };
        if !scegli(e.name()) || e.size() > 50 * 1024 * 1024 {
            continue;
        }
        let mut xml = String::new();
        if e.read_to_string(&mut xml).is_ok() {
            testo_xml(&xml, &mut out);
        }
    }
    out
}

fn testo_xml(xml: &str, out: &mut String) {
    use quick_xml::events::Event;
    let mut r = quick_xml::Reader::from_str(xml);
    loop {
        match r.read_event() {
            Ok(Event::Text(t)) => {
                if let Ok(s) = t.unescape() {
                    out.push_str(&s);
                }
            }
            // fine paragrafo / cella / riga: uno spazio, se no le parole si attaccano
            Ok(Event::End(e)) => {
                let n = e.name();
                let n = n.as_ref();
                if n.ends_with(b":p") || n.ends_with(b":tc") || n.ends_with(b"si") || n.ends_with(b":h") || n == b"text:span" {
                    out.push(' ');
                }
            }
            Ok(Event::Empty(e)) => {
                let n = e.name();
                if n.as_ref().ends_with(b":tab") || n.as_ref().ends_with(b":br") || n.as_ref().ends_with(b":s") {
                    out.push(' ');
                }
            }
            Ok(Event::Eof) | Err(_) => break,
            _ => {}
        }
    }
}

fn pdf(p: &Path) -> String {
    let b = match std::fs::read(p) {
        Ok(b) => b,
        Err(_) => return String::new(),
    };
    // alcune librerie pdf vanno in panico con file strani: non deve fermare tutto
    std::panic::catch_unwind(|| pdf_extract::extract_text_from_mem(&b).unwrap_or_default()).unwrap_or_default()
}

#[cfg(test)]
mod test {
    use super::*;
    use std::io::Write;

    fn docx(p: &Path, testo: &str) {
        let f = std::fs::File::create(p).unwrap();
        let mut z = zip::ZipWriter::new(f);
        let o: zip::write::SimpleFileOptions = Default::default();
        z.start_file("word/document.xml", o).unwrap();
        write!(z, r#"<w:document xmlns:w="x"><w:body><w:p><w:r><w:t>{testo}</w:t></w:r></w:p><w:p><w:r><w:t>Firma</w:t></w:r></w:p></w:body></w:document>"#).unwrap();
        z.finish().unwrap();
    }

    #[test]
    fn indicizza_e_trova() {
        let d = std::env::temp_dir().join(format!("ghiotto_contenuto_{}", std::process::id()));
        let _ = std::fs::remove_dir_all(&d);
        std::fs::create_dir_all(&d).unwrap();
        let a = d.join("lettera.docx");
        docx(&a, "Gentile avvocato Rossi, le scrivo per il condominio di via Garibaldi");
        let b = d.join("note.txt");
        std::fs::write(&b, "ricetta del tiramisù: mascarpone, uova, savoiardi").unwrap();
        let c = Contenuto::apri(&d.join("c.sqlite")).unwrap();
        for p in [&a, &b] {
            let t = estrai(p);
            assert!(!t.is_empty());
            c.metti(&p.to_string_lossy(), 1, 2, &t).unwrap();
        }
        assert!(!c.da_leggere(&a.to_string_lossy(), 1, 2));
        assert!(c.da_leggere(&a.to_string_lossy(), 5, 2));
        let r = c.cerca(&[vec!["condominio".into()], vec!["garibaldi".into()]], 5);
        assert_eq!(r.len(), 1);
        assert!(r[0].percorso.ends_with("lettera.docx"));
        assert!(r[0].estratto.contains("[condominio]"), "{}", r[0].estratto);
        // senza accenti e con l'inizio della parola
        assert_eq!(c.cerca(&[vec!["tiramisu".into()]], 5).len(), 1);
        assert_eq!(c.cerca(&[vec!["mascarp".into()]], 5).len(), 1);
        // "Firma" e' un paragrafo a parte: non si attacca a "Garibaldi"
        assert_eq!(c.cerca(&[vec!["garibaldifirma".into()]], 5).len(), 0);
        c.togli(&b.to_string_lossy()).unwrap();
        assert_eq!(c.cerca(&[vec!["tiramisu".into()]], 5).len(), 0);
        std::fs::remove_dir_all(d).unwrap();
    }
}
