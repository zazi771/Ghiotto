# Modi_di_dire.txt, sezione "FRASI PROVATE STANOTTE": e' l'uscita di EsploraTests (tests/Ghiotto.Core.Tests/EsploraTests.cs)
# incollata con due spazi di rientro. Questo script ricostruisce dal file l'ingresso di EsploraTests (le frasi e le etichette
# del classificatore che il file riporta), per rigiocare le stesse frasi sul codice di adesso:
#
#   mkdir -p /dev/shm/modi && cd /dev/shm/modi
#   python3 <repo>/strumenti_test/modi_di_dire/estrai.py <repo>/Modi_di_dire.txt          -> tutte.jsonl, voci.json
#   GHIOTTO_ESPLORA=/dev/shm/modi/tutte.jsonl dotnet test tests/Ghiotto.Core.Tests -c Release --filter "FullyQualifiedName~EsploraTests"
#        -> /dev/shm/modi/tutte.jsonl.esito.txt   (un quarto d'ora: 1293 dialoghi)
#   poi confronta.py (vedi li').
# (Le righe prima della sezione, "== ... (N modi) ==", escono invece da strumenti/modi_di_dire.py --lista, fuori dal repository.)
import json, re, sys
src = sys.argv[1]
righe = open(src, encoding="utf-8").read().split("\n")
inizio = next(i for i, l in enumerate(righe) if l.startswith("== FRASI PROVATE STANOTTE"))
voci = []          # ogni voce: {"da": indice riga, "a": indice riga escluso, "turni": [...], "intenti": [...]}
strane = 0
for i in range(inizio + 1, len(righe)):
    l = righe[i]
    m = re.match(r"^  \* (.*)  \[(\S+) (\d+[.,]\d+)\]$", l)
    if m:
        if voci: voci[-1]["a"] = i
        voci.append({"da": i, "a": None, "turni": [m.group(1)], "intenti": [[m.group(2), float(m.group(3).replace(",", "."))]]})
        continue
    m = re.match(r"^    (\S.*)  \[(\S+) (\d+[.,]\d+)\]$", l)
    if m and voci:
        voci[-1]["turni"].append(m.group(1)); voci[-1]["intenti"].append([m.group(2), float(m.group(3).replace(",", "."))])
        continue
    if l.startswith("  -> ") or l.startswith("  [") or l == "":
        continue
    strane += 1
    if strane <= 10: print("riga strana", i + 1, repr(l[:120]), file=sys.stderr)
fine = len(righe)
while fine > 0 and righe[fine - 1] == "": fine -= 1
voci[-1]["a"] = fine
with open("tutte.jsonl", "w", encoding="utf-8") as f:
    for v in voci: f.write(json.dumps({"turni": v["turni"], "intenti": v["intenti"]}, ensure_ascii=False) + "\n")
json.dump({"inizio": inizio, "fine": fine, "voci": voci}, open("voci.json", "w", encoding="utf-8"), ensure_ascii=False)
print(len(voci), "voci;", sum(len(v["turni"]) for v in voci), "turni; righe strane:", strane, "; intestazione:", righe[inizio])
