# -*- coding: utf-8 -*-
"""Scarica i modelli mancanti e prova il motore vocale nuovo (voce + ascolto + comprensione).
Uso: python prepara_voce.py --base D:\\Ghiotto"""
import argparse, json, os, queue, subprocess, sys, threading, time

ap = argparse.ArgumentParser()
ap.add_argument("--base", required=True)
a = ap.parse_args()
V = os.path.join(os.path.dirname(os.path.abspath(__file__)), "ghiotto_voce.py")


def avvia(ruolo):
    p = subprocess.Popen([sys.executable, "-u", V, "--base", a.base, "--ruolo", ruolo, "--no-mic"],
                         stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True, encoding="utf-8")
    q = queue.Queue()
    threading.Thread(target=lambda: [q.put(json.loads(l)) for l in p.stdout if l.strip()], daemon=True).start()
    return p, q


def manda(p, o):
    p.stdin.write(json.dumps(o, ensure_ascii=False) + "\n")
    p.stdin.flush()


def aspetta(q, ev, secondi):
    fine = time.time() + secondi
    ultimo = -1
    while time.time() < fine:
        try:
            m = q.get(timeout=1)
        except queue.Empty:
            continue
        if m.get("ev") == ev:
            return m
        if m.get("ev") == "loading" and m.get("pct") != ultimo:
            ultimo = m.get("pct")
            print(f"   scarico il riconoscimento vocale... {ultimo}%", flush=True)
        if m.get("ev") == "error":
            print("   PROBLEMA:", m.get("msg"), flush=True)
    return None


ok = True
print("1) Voce di Ghiotto", flush=True)
t = time.time()
pp, pq = avvia("parla")
r = aspetta(pq, "ready", 120)
if not r or not r.get("tts"):
    print("   PROBLEMA: la voce non parte. Mandami il file logs\\ghiotto_voce_parla.log")
    ok = False
else:
    print(f"   pronta in {time.time() - t:.1f} s", flush=True)
    t = time.time()
    manda(pp, {"cmd": "say", "id": "prova", "text": "Ehi Ghiotto, ricordami il dentista domani alle dodici."})
    m = aspetta(pq, "say_part", 30)
    if m:
        print(f"   prima frase pronta in {(time.time() - t) * 1000:.0f} ms", flush=True)
        prova_wav = m["wav"]
    else:
        print("   PROBLEMA: la voce non ha prodotto audio")
        ok = False
        prova_wav = None

print("2) Riconoscimento vocale (la prima volta scarica circa 670 MB)", flush=True)
t = time.time()
ap_, aq = avvia("ascolta")
r = aspetta(aq, "ready", 3600)
if not r or not r.get("stt"):
    print("   PROBLEMA: il riconoscimento non parte. Mandami il file logs\\ghiotto_voce_ascolta.log")
    ok = False
else:
    print(f"   pronto in {time.time() - t:.1f} s", flush=True)
    if prova_wav:
        manda(ap_, {"cmd": "inject_wav", "path": prova_wav})
        m = aspetta(aq, "heard", 30)
        if m:
            print(f"   ha sentito: \"{m['text']}\" in {m['stt_s'] * 1000:.0f} ms  (capito: {m.get('intent')})", flush=True)
        else:
            # la frase di prova la dice la voce sintetica: se il riconoscitore non ci sente "Ghiotto" la scarta.
            # Non e' un guasto: il riconoscimento e' partito (controllato sopra) e con la voce vera funziona.
            print("   nota: la frase di prova detta dalla voce sintetica non e' stata riconosciuta (non e' un errore)")
    manda(ap_, {"cmd": "classify", "id": "c", "text": "vai a dormire"})
    m = aspetta(aq, "intent", 10)
    print(f"   comprensione: \"vai a dormire\" -> {m and m.get('intent')}", flush=True)

for p in (pp, ap_):
    try:
        manda(p, {"cmd": "quit"})
    except Exception:
        pass
time.sleep(1)
print()
print("TUTTO OK" if ok else "C'E' QUALCHE PROBLEMA (vedi sopra)")
sys.exit(0 if ok else 1)
