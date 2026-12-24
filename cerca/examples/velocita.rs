//! Velocita' su un indice grande (finto): cargo run --release --example velocita -- 1000000
use ghiotto_cerca::indice::{Indice, Tipo};
use ghiotto_cerca::linguaggio::capisci;
use std::time::Instant;

fn main() {
    let n: usize = std::env::args().nth(1).and_then(|s| s.parse().ok()).unwrap_or(1_000_000);
    let parole = ["bolletta", "luce", "gas", "fattura", "foto", "vacanze", "mare", "montagna", "lettera", "avvocato", "contratto",
        "affitto", "ricetta", "torta", "referto", "analisi", "sangue", "img", "dsc", "report", "progetto", "cliente", "nota",
        "manuale", "lavatrice", "garanzia", "estratto", "conto", "banca", "assicurazione", "auto", "multa", "condominio"];
    let est = ["pdf", "jpg", "docx", "xlsx", "txt", "png", "mp4", "dll", "js", "json"];
    let mut ix = Indice::default();
    let mut x: u64 = 12345;
    let mut rnd = || { x ^= x << 13; x ^= x >> 7; x ^= x << 17; x };
    let t = Instant::now();
    for i in 0..n {
        let c = format!("C:\\Users\\papa\\Documenti\\cartella{}\\sotto{}", rnd() % 500, rnd() % 40);
        let nome = format!("{} {} {}{}.{}", parole[(rnd() % 33) as usize], parole[(rnd() % 33) as usize], i % 997, if i % 3 == 0 { "_v2" } else { "" }, est[(rnd() % 10) as usize]);
        ix.aggiungi(&c, &nome, Tipo::File, 1_700_000_000 + (rnd() % 50_000_000) as i64, 1000, "");
    }
    println!("{} voci, {} cartelle, costruito in {:?}", ix.vive, ix.cartelle.len(), t.elapsed());
    let mut b = vec![];
    let t = Instant::now();
    ix.salva(&mut b).unwrap();
    println!("salvato {} MB in {:?}", b.len() / 1_000_000, t.elapsed());
    let t = Instant::now();
    let ix2 = Indice::carica(&mut b.as_slice()).unwrap();
    println!("caricato in {:?} ({} voci)", t.elapsed(), ix2.vive);
    let adesso = 1_797_328_800;
    for q in ["bolletta luce", "boletta", "fattura gas", "le foto del mare", "il pdf dell'avvocato", "l'ultimo pdf", "referto analisi sangue", "xyz", "b", "contratto affitto 2023"] {
        let r = capisci(q, adesso);
        let _ = ix.cerca(&r, adesso, 20);
        let t = Instant::now();
        let k = 5;
        let mut tot = 0;
        for _ in 0..k { tot += ix.cerca(&r, adesso, 20).len(); }
        println!("{:>8.2} ms  {q} ({} risultati)", t.elapsed().as_secs_f64() * 1000.0 / k as f64, tot / k);
    }
}
