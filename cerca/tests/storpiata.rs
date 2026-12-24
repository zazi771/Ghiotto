//! Una parola scritta male ("ospedle"): il file col nome giusto viene prima, e il "senso" non porta dentro file a caso.
use ghiotto_cerca::indice::{Indice, Senso, Tipo, SENSO_MARGINE, SENSO_PESO, SENSO_SOGLIA};
use ghiotto_cerca::linguaggio::{capisci, Categoria, Solo};
const ADESSO: i64 = 1_797_328_800;

fn pc() -> Indice {
    let mut ix = Indice::default();
    let nv = "D:\\Driver\\07.VGA\\Nvidia\\GFExperience";
    for n in ["display_graphic.png", "img_osd_viewer_count_middle_1x30.png", "lg_osc_logo_48x48.png", "display_eye_icon16.png"] {
        ix.aggiungi(nv, n, Tipo::File, ADESSO - 86400 * 900, 5000, "");
    }
    ix.aggiungi("C:\\Users\\Mario\\Desktop\\Foto", "timbri ospedale.jpg", Tipo::File, ADESSO - 86400 * 300, 500000, "");
    ix.aggiungi("C:\\Users\\Mario\\Desktop\\Foto", "reparto cardiologia.jpg", Tipo::File, ADESSO - 86400 * 300, 500000, "");
    ix
}

fn senso(ix: &Indice, voci: &[(&str, f32)]) -> Senso {
    let mut s = Senso { peso: SENSO_PESO, soglia: SENSO_SOGLIA, margine: SENSO_MARGINE, ..Default::default() };
    for (p, c) in voci {
        s.voci.insert(ix.trova(p).unwrap(), *c);
    }
    s
}

#[test]
fn parola_storpiata_il_senso_non_porta_file_a_caso() {
    let ix = pc();
    let s = senso(&ix, &[("D:\\Driver\\07.VGA\\Nvidia\\GFExperience\\display_graphic.png", 0.42), ("D:\\Driver\\07.VGA\\Nvidia\\GFExperience\\lg_osc_logo_48x48.png", 0.38)]);
    let mut r = capisci("ospedle", ADESSO);
    r.solo = Solo::File;
    r.categoria = Some(Categoria::Immagine);
    let t = ix.cerca_senso(&r, ADESSO, 10, &s);
    assert_eq!(t[0].nome, "timbri ospedale.jpg");
    assert!(t.iter().all(|x| !x.nome.starts_with("display") && !x.nome.starts_with("lg_")), "{:?}", t.iter().map(|x| &x.nome).collect::<Vec<_>>());
}

#[test]
fn parola_giusta_ma_non_nei_nomi_il_senso_vale_ancora() {
    let ix = pc();
    let s = senso(&ix, &[("C:\\Users\\Mario\\Desktop\\Foto\\reparto cardiologia.jpg", 0.45)]);
    let r = capisci("cuore", ADESSO);
    let t = ix.cerca_senso(&r, ADESSO, 10, &s);
    assert_eq!(t[0].nome, "reparto cardiologia.jpg");
}

#[test]
fn nome_proprio_la_cartella_col_nome_viene_prima_del_senso() {
    let mut ix = Indice::default();
    ix.aggiungi("C:\\Users", "mrossi", Tipo::Cartella, ADESSO - 86400 * 2, 0, "");
    ix.aggiungi("C:\\Ghiotto\\dati", "cerca", Tipo::Cartella, ADESSO, 0, "");
    let lib = "C:\\Users\\mrossi\\CLionProjects\\Progetto\\libs\\asio";
    let nomi: Vec<String> = (0..30).map(|k| format!("Handler{k}.qbk")).collect();
    for n in &nomi {
        ix.aggiungi(lib, n, Tipo::File, ADESSO - 86400 * 900, 5000, "");
    }
    let mut voci: Vec<(String, f32)> = nomi.iter().map(|n| (format!("{lib}\\{n}"), 0.5)).collect();
    voci.push(("C:\\Ghiotto\\dati\\cerca".to_string(), 0.6));
    let rif: Vec<(&str, f32)> = voci.iter().map(|(p, c)| (p.as_str(), *c)).collect();
    let s = senso(&ix, &rif);
    let t = ix.cerca_senso(&capisci("mrossi", ADESSO), ADESSO, 20, &s);
    assert_eq!(t[0].nome, "mrossi", "{:?}", t.iter().map(|x| (&x.nome, x.punti)).collect::<Vec<_>>());
}
