//! Testo: minuscole, senza accenti, parole separate ("Bolletta_Luce2024.pdf" -> "bolletta luce 2024 pdf").

/// Una lettera senza accento (e minuscola). Le cose che non sono lettere o cifre diventano spazio.
fn piega(c: char) -> Option<char> {
    let c = match c {
        'à' | 'á' | 'â' | 'ã' | 'ä' | 'å' | 'À' | 'Á' | 'Â' | 'Ã' | 'Ä' | 'Å' => 'a',
        'è' | 'é' | 'ê' | 'ë' | 'È' | 'É' | 'Ê' | 'Ë' => 'e',
        'ì' | 'í' | 'î' | 'ï' | 'Ì' | 'Í' | 'Î' | 'Ï' => 'i',
        'ò' | 'ó' | 'ô' | 'õ' | 'ö' | 'Ò' | 'Ó' | 'Ô' | 'Õ' | 'Ö' => 'o',
        'ù' | 'ú' | 'û' | 'ü' | 'Ù' | 'Ú' | 'Û' | 'Ü' => 'u',
        'ç' | 'Ç' => 'c',
        'ñ' | 'Ñ' => 'n',
        c => c,
    };
    if c.is_alphanumeric() {
        Some(c.to_lowercase().next().unwrap_or(c))
    } else {
        None
    }
}

/// "Bolletta_LUCE-dicembre2024 (1).PDF" -> "bolletta luce dicembre 2024 1 pdf".
/// Separa anche le maiuscole in mezzo ("FatturaEnel" -> "fattura enel") e lettere/cifre ("foto2023" -> "foto 2023").
pub fn normalizza(s: &str) -> String {
    normalizza_con(s, true)
}

/// Come `normalizza`, ma senza spezzare dove una maiuscola segue una minuscola: "ZuK.docx" -> "zuk docx"
/// (con `normalizza` e' "zu k docx"). Serve a trovare il nome anche scritto tutto attaccato.
pub fn normalizza_unita(s: &str) -> String {
    normalizza_con(s, false)
}

fn normalizza_con(s: &str, maiuscole: bool) -> String {
    let mut out = String::with_capacity(s.len() + 4);
    let mut prec: Option<char> = None; // carattere originale precedente
    for c in s.chars() {
        match piega(c) {
            Some(p) => {
                if let Some(q) = prec {
                    let spezza = (maiuscole && q.is_lowercase() && c.is_uppercase())
                        || (q.is_alphabetic() && c.is_ascii_digit())
                        || (q.is_ascii_digit() && c.is_alphabetic());
                    if spezza && !out.ends_with(' ') {
                        out.push(' ');
                    }
                }
                out.push(p);
                prec = Some(c);
            }
            None => {
                if !out.is_empty() && !out.ends_with(' ') {
                    out.push(' ');
                }
                prec = None;
            }
        }
    }
    while out.ends_with(' ') {
        out.pop();
    }
    out
}

/// Al massimo un errore (una lettera in piu', in meno, cambiata o due scambiate)?
pub fn un_errore(a: &str, b: &str) -> bool {
    if a.is_ascii() && b.is_ascii() {
        return un_errore_t(a.as_bytes(), b.as_bytes());
    }
    let a: Vec<char> = a.chars().collect();
    let b: Vec<char> = b.chars().collect();
    un_errore_t(&a, &b)
}

/// Quali lettere/cifre ci sono (un bit per lettera a-z, uno per cifra 0-9, uno per il resto).
pub fn maschera(s: &str) -> u64 {
    let mut m = 0u64;
    for b in s.bytes() {
        m |= match b {
            b'a'..=b'z' => 1 << (b - b'a'),
            b'0'..=b'9' => 1 << (26 + b - b'0'),
            b' ' => 0,
            _ => 1 << 40,
        };
    }
    m
}

fn un_errore_t<T: PartialEq>(a: &[T], b: &[T]) -> bool {
    let (la, lb) = (a.len(), b.len());
    if la.abs_diff(lb) > 1 {
        return false;
    }
    let mut i = 0;
    while i < la && i < lb && a[i] == b[i] {
        i += 1;
    }
    if i == la && i == lb {
        return true;
    }
    if la == lb {
        // cambiata, o due vicine scambiate
        if a[i + 1..] == b[i + 1..] {
            return true;
        }
        return i + 1 < la && a[i] == b[i + 1] && a[i + 1] == b[i] && a[i + 2..] == b[i + 2..];
    }
    if la > lb {
        a[i + 1..] == b[i..]
    } else {
        a[i..] == b[i + 1..]
    }
}

/// Parole "vuote" che nella ricerca non contano.
pub const VUOTE: &[&str] = &[
    "il", "lo", "la", "i", "gli", "le", "l", "un", "uno", "una", "di", "del", "dello", "della", "dei", "degli",
    "delle", "da", "dal", "dallo", "dalla", "dai", "dagli", "dalle", "in", "nel", "nello", "nella", "nei", "negli",
    "nelle", "su", "sul", "sullo", "sulla", "sui", "sugli", "sulle", "a", "al", "allo", "alla", "ai", "agli",
    "alle", "con", "per", "tra", "fra", "e", "ed", "o", "che", "mi", "me", "ti", "ci", "si", "ho", "hai", "ha",
    "quel", "quello", "quella", "quei", "quelle", "mio", "mia", "miei", "mie", "tuo", "tua", "sono", "era",
    "c", "ce", "e'", "per", "favore", "piacere", "grazie", "ghiotto", "ehi", "computer", "pc", "qui", "li", "la'",
    "dove", "quale", "quali", "cosa", "che", "qualche", "tutti", "tutte", "tutto",
    // articoli e preposizioni con l'apostrofo ("dell'acqua" -> "dell acqua")
    "dell", "nell", "all", "dall", "sull", "coll", "quest", "quell", "un'", "d", "dov", "col", "coi", "ad", "m", "t",
    "hanno", "ho", "abbiamo", "dei", "sono", "stato", "stata",
];

pub fn vuota(p: &str) -> bool {
    VUOTE.contains(&p)
}

#[cfg(test)]
mod test {
    use super::*;

    #[test]
    fn normalizza_nomi() {
        assert_eq!(normalizza("Bolletta_LUCE-dicembre2024 (1).PDF"), "bolletta luce dicembre 2024 1 pdf");
        assert_eq!(normalizza("FatturaEnel.pdf"), "fattura enel pdf");
        assert_eq!(normalizza("Carta d'identità.jpg"), "carta d identita jpg");
        assert_eq!(normalizza("  già  "), "gia");
        assert_eq!(normalizza("IMG_20231225_101010.jpg"), "img 20231225 101010 jpg");
    }

    #[test]
    fn un_solo_errore() {
        assert!(un_errore("bolletta", "boletta"));
        assert!(un_errore("fattura", "fatura"));
        assert!(un_errore("ricevuta", "ricveuta"));
        assert!(un_errore("ricetta", "ricetto"));
        assert!(un_errore("natale", "natalee"));
        assert!(!un_errore("natale", "nataleee"));
        assert!(!un_errore("luce", "gas"));
    }
}
