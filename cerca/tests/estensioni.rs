//! Anche l'estensione conta nella ricerca: "word" trova i documenti Word anche se nel nome non c'e' scritto.
use ghiotto_cerca::indice::{Indice, Tipo};
use ghiotto_cerca::linguaggio::capisci;
const ADESSO: i64 = 1_797_328_800;

fn pc() -> Indice {
    let mut ix = Indice::default();
    let g = 86400;
    ix.aggiungi("", "Word", Tipo::App, 0, 0, "winword.exe");
    ix.aggiungi("", "Excel", Tipo::App, 0, 0, "excel.exe");
    ix.aggiungi("", "PowerPoint", Tipo::App, 0, 0, "powerpnt.exe");
    ix.aggiungi("", "Foto", Tipo::App, 0, 0, "shell:AppsFolder\\Microsoft.Windows.Photos");
    ix.aggiungi("C:\\Users\\Mario", "Documenti", Tipo::Cartella, ADESSO - g, 0, "");
    ix.aggiungi("C:\\Users\\Mario", "Musica", Tipo::Cartella, ADESSO - g, 0, "");
    ix.aggiungi("C:\\Users\\Mario", "Video", Tipo::Cartella, ADESSO - g, 0, "");
    ix.aggiungi("C:\\Users\\Mario\\Desktop", "Foto", Tipo::Cartella, ADESSO - g, 0, "");
    let d = "C:\\Users\\Mario\\Documenti";
    ix.aggiungi(d, "ZuK.docx", Tipo::File, ADESSO - g * 3, 40000, "");
    ix.aggiungi(d, "NevTo.doc", Tipo::File, ADESSO - g * 40, 40000, "");
    ix.aggiungi(d, "Word guida.pdf", Tipo::File, ADESSO - g * 400, 40000, "");
    ix.aggiungi(d, "password.txt", Tipo::File, ADESSO - g * 400, 400, "");
    ix.aggiungi(d, "relazione.pdf", Tipo::File, ADESSO - g * 10, 40000, "");
    ix.aggiungi(d, "bilancio.xlsx", Tipo::File, ADESSO - g * 20, 40000, "");
    ix.aggiungi(d, "conti vecchi.xls", Tipo::File, ADESSO - g * 900, 40000, "");
    ix.aggiungi(d, "slide riunione.pptx", Tipo::File, ADESSO - g * 30, 40000, "");
    ix.aggiungi(d, "appunti.odt", Tipo::File, ADESSO - g * 50, 40000, "");
    ix.aggiungi(d, "lettera.rtf", Tipo::File, ADESSO - g * 60, 40000, "");
    ix.aggiungi(d, "archivio.zip", Tipo::File, ADESSO - g * 60, 40000, "");
    let f = "C:\\Users\\Mario\\Desktop\\Foto";
    ix.aggiungi(f, "mare.jpg", Tipo::File, ADESSO - g * 100, 500000, "");
    ix.aggiungi(f, "foto montagna.png", Tipo::File, ADESSO - g * 200, 500000, "");
    ix.aggiungi("C:\\Users\\Mario\\Video", "gita.mp4", Tipo::File, ADESSO - g * 100, 5000000, "");
    ix.aggiungi("C:\\Users\\Mario\\Musica", "canzone.mp3", Tipo::File, ADESSO - g * 100, 5000000, "");
    let s = "C:\\Users\\Mario\\Scaricati";
    ix.aggiungi(s, "tramonto.jpg", Tipo::File, ADESSO - g * 5, 500000, "");
    ix.aggiungi(s, "saggio di danza.mov", Tipo::File, ADESSO - g * 5, 500000, "");
    ix.aggiungi(s, "messaggio vocale.m4a", Tipo::File, ADESSO - g * 5, 500000, "");
    ix.aggiungi(s, "ricevuta.pdf", Tipo::File, ADESSO - g * 5, 500000, "");
    ix.aggiungi(s, "backup.rar", Tipo::File, ADESSO - g * 5, 500000, "");
    ix.aggiungi(s, "NevTo2.docx", Tipo::File, ADESSO - g * 6, 500000, "");
    ix.aggiungi(s, "MioFile.txt", Tipo::File, ADESSO - g * 6, 500000, "");
    ix
}

fn nomi(ix: &Indice, frase: &str) -> Vec<String> {
    ix.cerca(&capisci(frase, ADESSO), ADESSO, 20).into_iter().map(|x| x.nome).collect()
}

fn primo_che(v: &[String], nomi: &[&str]) -> usize {
    v.iter().position(|x| nomi.contains(&x.as_str())).unwrap_or(usize::MAX)
}

/// Segnalato dall'utente il 23 dicembre: "word dovrebbe trovare anche i file tipo ZuK o NevTo ma non li trova".
#[test]
fn word_trova_il_programma_e_i_documenti_word() {
    let ix = pc();
    let t = nomi(&ix, "word");
    assert_eq!(t[0], "Word", "{t:?}");                       // il programma resta il primo
    for n in ["ZuK.docx", "NevTo.doc", "NevTo2.docx", "Word guida.pdf"] {
        assert!(t.contains(&n.to_string()), "manca {n}: {t:?}");
    }
    // chi ha la parola nel nome viene prima di chi c'e' solo per il tipo
    assert!(primo_che(&t, &["Word guida.pdf"]) < primo_che(&t, &["ZuK.docx", "NevTo.doc", "NevTo2.docx"]), "{t:?}");
    // niente fogli, figure, pdf qualunque
    for n in ["bilancio.xlsx", "mare.jpg", "relazione.pdf", "gita.mp4"] {
        assert!(!t.contains(&n.to_string()), "non c'entra {n}: {t:?}");
    }
}

/// "questo vale per tutto": ogni parola che dice un tipo trova anche i file di quel tipo.
#[test]
fn ogni_tipo_trova_i_suoi_file() {
    let ix = pc();
    for (q, attesi, primo) in [
        ("excel", vec!["bilancio.xlsx", "conti vecchi.xls"], Some("Excel")),
        ("powerpoint", vec!["slide riunione.pptx"], Some("PowerPoint")),
        ("pdf", vec!["relazione.pdf", "Word guida.pdf", "ricevuta.pdf"], None),
        ("foto", vec!["foto montagna.png", "mare.jpg", "tramonto.jpg"], Some("Foto")),
        ("immagini", vec!["foto montagna.png", "mare.jpg", "tramonto.jpg"], None),
        ("video", vec!["gita.mp4", "saggio di danza.mov"], Some("Video")),
        ("musica", vec!["canzone.mp3", "messaggio vocale.m4a"], Some("Musica")),
        ("zip", vec!["archivio.zip", "backup.rar"], None),
        ("documenti", vec!["ZuK.docx", "relazione.pdf", "bilancio.xlsx", "ricevuta.pdf", "NevTo2.docx"], Some("Documenti")),
    ] {
        let t = nomi(&ix, q);
        for n in &attesi {
            assert!(t.contains(&n.to_string()), "«{q}»: manca {n}: {t:?}");
        }
        if let Some(p) = primo {
            assert_eq!(t[0], p, "«{q}»: {t:?}");
        }
    }
    // i documenti non sono le figure (le scansioni sono tante): "documenti" non tira dentro tutte le foto
    let t = nomi(&ix, "documenti");
    assert!(!t.contains(&"tramonto.jpg".to_string()) && !t.contains(&"mare.jpg".to_string()), "{t:?}");
    // e un tipo non tira dentro gli altri
    let t = nomi(&ix, "excel");
    assert!(!t.contains(&"ZuK.docx".to_string()) && !t.contains(&"relazione.pdf".to_string()), "{t:?}");
    let t = nomi(&ix, "foto");
    assert!(!t.contains(&"gita.mp4".to_string()) && !t.contains(&"ZuK.docx".to_string()), "{t:?}");
}

/// L'estensione scritta com'e' ("docx", "jpg") trova i file con quell'estensione.
#[test]
fn l_estensione_scritta() {
    let ix = pc();
    assert_eq!(nomi(&ix, "docx"), vec!["ZuK.docx", "NevTo2.docx"]);
    assert_eq!(nomi(&ix, "xlsx"), vec!["bilancio.xlsx"]);
    assert_eq!(nomi(&ix, "jpg"), vec!["mare.jpg", "tramonto.jpg"]);
    let t = nomi(&ix, "doc");
    assert_eq!(t[0], "NevTo.doc", "{t:?}");
}

/// Il tipo insieme al nome: le altre parole devono essere nel nome.
#[test]
fn il_tipo_con_il_nome() {
    let ix = pc();
    for q in ["word zuk", "zuk word", "ZuK word", "il file word zuk"] {
        let t = nomi(&ix, q);
        assert_eq!(t[0], "ZuK.docx", "«{q}»: {t:?}");
        assert!(!t.contains(&"NevTo.doc".to_string()) && !t.contains(&"appunti.odt".to_string()), "«{q}»: {t:?}");
    }
    // (il programma Excel puo' stare davanti: il suo nome e' stato detto tutto)
    let t = nomi(&ix, "excel bilancio");
    assert!(t.iter().position(|x| x == "bilancio.xlsx").map(|i| i <= 1).unwrap_or(false), "{t:?}");
    assert!(!t.contains(&"conti vecchi.xls".to_string()), "{t:?}");
    // "i file word", "i documenti word": i documenti Word ci sono
    for q in ["file word", "i documenti word"] {
        let t = nomi(&ix, q);
        assert!(t.contains(&"ZuK.docx".to_string()) && t.contains(&"NevTo.doc".to_string()), "«{q}»: {t:?}");
    }
}

/// Quando si dice di aprire il programma, o si cerca una cartella, il tipo non c'entra.
#[test]
fn apri_word_resta_il_programma() {
    let ix = pc();
    let t = nomi(&ix, "apri word");
    assert_eq!(t[0], "Word", "{t:?}");
    assert!(!t.contains(&"ZuK.docx".to_string()) && !t.contains(&"NevTo.doc".to_string()), "{t:?}");
    let t = nomi(&ix, "la cartella foto");
    assert_eq!(t[0], "Foto", "{t:?}");
    assert!(!t.contains(&"tramonto.jpg".to_string()), "{t:?}");
    let t = nomi(&ix, "il programma word");
    assert_eq!(t[0], "Word", "{t:?}");
    assert!(!t.contains(&"ZuK.docx".to_string()), "{t:?}");
}

/// "ZuK.docx", "NevTo.doc", "MioFile.txt": si trovano anche scritti tutti attaccati (e come sono scritti nel nome).
#[test]
fn nomi_con_le_maiuscole_in_mezzo() {
    let ix = pc();
    for (q, atteso) in [("zuk", "ZuK.docx"), ("ZuK", "ZuK.docx"), ("ZUK", "ZuK.docx"), ("nevto", "NevTo.doc"), ("NevTo", "NevTo.doc"),
                        ("miofile", "MioFile.txt"), ("MioFile", "MioFile.txt"), ("mio file", "MioFile.txt"), ("nev to", "NevTo.doc")] {
        let t = nomi(&ix, q);
        assert!(!t.is_empty() && t[0] == atteso, "«{q}»: {t:?}");
    }
    let t = nomi(&ix, "nevto");
    assert!(t.contains(&"NevTo2.docx".to_string()), "{t:?}");
    let t = nomi(&ix, "nevto2");
    assert_eq!(t[0], "NevTo2.docx", "{t:?}");
}
