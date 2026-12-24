# Aggiorna la sezione "FRASI PROVATE STANOTTE" di Modi_di_dire.txt con le risposte uscite da EsploraTests (vedi estrai.py).
#
#   python3 confronta.py <Modi_di_dire.txt> <esito A> <esito B> <file nuovo>
#
# A = l'uscita di EsploraTests sul codice di PRIMA del proprio lavoro (il ramo "insieme"), B = sul codice di ADESSO, per le
# stesse voci (tutte.jsonl di estrai.py). Si riscrivono SOLO le voci in cui A != B, cioe' quelle cambiate dal proprio lavoro,
# col testo di B; le altre restano com'erano nel file. Con "-" al posto di <esito A> si riscrivono TUTTE le voci col testo
# di B (il file intero aggiornato al codice di adesso). Scrive anche cambiate.txt (prima / insieme / adesso, per leggerle).
# Va lanciato nella cartella dove estrai.py ha scritto voci.json.
import json, re, sys
orig, esitoA, esitoB, uscita = sys.argv[1:5]
righe = open(orig, encoding="utf-8").read().split("\n")
info = json.load(open("voci.json", encoding="utf-8"))
voci = info["voci"]

def leggi(esito):
    out, cur = [], None
    for l in open(esito, encoding="utf-8").read().split("\n"):
        if l.startswith("* "):
            cur = ["  " + l]; out.append(cur)
        elif cur is None:
            if l.strip(): raise SystemExit("riga prima della prima voce: " + repr(l))
        elif l.startswith("    -> "): cur.append("  -> " + l[7:])
        elif l.startswith("    ["): cur.append("  " + l[4:])
        elif re.match(r"^  \S.*  \[\S+ \d+[.,]\d+\]$", l): cur.append("  " + l)
        elif l == "": pass
        else: cur.append(l)            # il seguito di una risposta su piu' righe: com'e'
    return out

B = leggi(esitoB)
tutte = esitoA == "-"
A = B if tutte else leggi(esitoA)
assert len(A) == len(B) == len(voci), (len(A), len(B), len(voci))
nuove = righe[:info["inizio"] + 1]
cambiate, vecchie_diverse = [], 0
for v, a, b in zip(voci, A, B):
    vecchio = righe[v["da"]:v["a"]]
    assert a[0] == vecchio[0] == b[0], (a[0], vecchio[0], b[0])
    if vecchio != a: vecchie_diverse += 1
    if a != b or (tutte and vecchio != b):
        cambiate.append((v, vecchio, a, b)); nuove += b
    else:
        nuove += vecchio
nuove += righe[info["fine"]:]
open(uscita, "w", encoding="utf-8").write("\n".join(nuove))
print(len(voci), "voci; riscritte:", len(cambiate), "; voci del file diverse da A e non toccate:", 0 if tutte else vecchie_diverse - sum(1 for c in cambiate if c[1] != c[2]))
with open("cambiate.txt", "w", encoding="utf-8") as f:
    for v, vecchio, a, b in cambiate:
        f.write("=== riga %d\n--- nel file\n%s\n--- insieme\n%s\n--- ripetizioni\n%s\n" % (v["da"] + 1, "\n".join(vecchio), "\n".join(a), "\n".join(b)))
