# -*- coding: utf-8 -*-
"""
Pre-genera nella cache (base/cache_voce) le frasi fisse di Ghiotto, cosi' in uso sono istantanee.

    python prepara_frasi.py --base D:\\Ghiotto [--extra altre_frasi.txt]

Usa il sidecar stesso (ghiotto_voce.py --no-mic --verify-tts) tramite il comando "prepare":
stessa voce, stessi parametri, stessa chiave di cache. Le frasi gia' in cache vengono saltate.
Ogni frase viene riascoltata con il riconoscimento vocale e rigenerata se Chatterbox ha
"mangiato" qualche parola (capita: e' un modello stocastico). --no-verifica per saltare il controllo.
Va rilanciato se si cambia la voce di riferimento (base/voce/voce_utente.wav) o l'exaggeration.
"""
import argparse
import json
import os
import subprocess
import sys
import threading
import time

HERE = os.path.dirname(os.path.abspath(__file__))

FRASI = [
    "Scusa, non ho capito. Me lo ripeti?",
    "Dimmi!",
    "Eccomi, dimmi pure.",
    "Sono qui!",
    "Bravo! Allora vado a fare un pisolino.",
    "Va bene.",
    "Ok!",
    "Fatto, l'ho cancellato.",
    "Va bene, lo lascio.",
    "Ecco qua.",
    "Eccomi!",
    "Va bene, mi nascondo. Se mi cerchi, sono vicino all'orologio.",
    "Non trovo niente su questo. Forse non me l'avevi detto.",
    "Fatto, te li ho mandati su WhatsApp.",
    "Oggi non hai impegni.",
    "Domani non hai impegni.",
    "Mi sembra una data già passata. Me la ripeti?",
    "Non trovo quell'appuntamento. Me lo ripeti?",
]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--base", required=True)
    ap.add_argument("--extra", default=None, help="file di testo con altre frasi, una per riga")
    ap.add_argument("--timeout", type=float, default=7200, help="secondi massimi in totale")
    ap.add_argument("--limite", type=int, default=0, help="solo le prime N frasi (per prova)")
    ap.add_argument("--no-verifica", action="store_true", help="non ricontrollare le frasi con lo STT")
    ap.add_argument("sidecar_args", nargs="*", help="argomenti extra per ghiotto_voce.py (dopo --)")
    args = ap.parse_args()

    frasi = list(FRASI)
    if args.extra:
        with open(args.extra, "r", encoding="utf-8-sig") as f:
            frasi += [r.strip() for r in f if r.strip() and not r.strip().startswith("#")]

    if args.limite > 0:
        frasi = frasi[:args.limite]

    cmd = [sys.executable, "-u", os.path.join(HERE, "ghiotto_voce.py"), "--base", args.base, "--no-mic"]
    cmd += ["--no-stt"] if args.no_verifica else ["--verify-tts"]
    cmd += args.sidecar_args
    p = subprocess.Popen(cmd, stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL)

    def send(o):
        p.stdin.write((json.dumps(o, ensure_ascii=False) + "\n").encode("utf-8"))
        p.stdin.flush()

    events = []
    cond = threading.Condition()

    def reader():
        for raw in p.stdout:
            try:
                ev = json.loads(raw.decode("utf-8"))
            except Exception:
                continue
            with cond:
                events.append(ev)
                cond.notify_all()
        with cond:
            events.append({"ev": "_eof"})
            cond.notify_all()

    threading.Thread(target=reader, daemon=True).start()
    t0 = time.time()
    deadline = t0 + args.timeout
    done = set()
    sent = False
    rc = 1
    idx = 0
    try:
        while time.time() < deadline:
            with cond:
                while idx >= len(events) and time.time() < deadline:
                    cond.wait(1.0)
                new, idx = events[idx:], len(events)
            for ev in new:
                e = ev.get("ev")
                if e == "_eof":
                    print("Il sidecar si e' chiuso inaspettatamente (vedi base/logs/ghiotto_voce.log).")
                    return 1
                if e == "loading":
                    print(f"  scaricamento {ev.get('what')}: {ev.get('pct')}%", flush=True)
                elif e in ("log", "error"):
                    print(f"  [{e}] {ev.get('msg')}", flush=True)
                elif e == "ready":
                    if not ev.get("tts"):
                        print("ERRORE: la sintesi vocale non si e' caricata.")
                        return 1
                    print(f"Pronto dopo {time.time() - t0:.0f}s. Preparo {len(frasi)} frasi...", flush=True)
                    send({"cmd": "prepare", "texts": frasi})
                    sent = True
                elif e == "prepared":
                    done.add(ev.get("text"))
                    print(f"  [{len(done)}/{len(frasi)}] {ev.get('text')}", flush=True)
            if sent and len(done) >= len(set(frasi)):
                print(f"Fatto in {time.time() - t0:.0f}s.")
                rc = 0
                break
        else:
            print("Tempo scaduto.")
    finally:
        try:
            send({"cmd": "quit"})
            p.wait(timeout=15)
        except Exception:
            p.kill()
    return rc


if __name__ == "__main__":
    sys.exit(main())
