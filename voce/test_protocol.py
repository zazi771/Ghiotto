# -*- coding: utf-8 -*-
"""
Test del protocollo di ghiotto_voce.py (senza microfono).

    python test_protocol.py --base D:\\Ghiotto_test [--stt-model small] [--hf-hub C:\\path\\hub]

Avvia il sidecar con --no-mic e verifica:
  - ready (tts e stt true)
  - say -> say_ready con WAV esistente e inviluppo sensato; seconda say uguale = cache (veloce)
  - inject_wav di "Ehi Ghiotto, che impegni ho domani?" (sintetizzato dal TTS stesso)
    -> speech_start + heard con wake=true e "impegni" nel testo
  - modo wake: frase senza parola d'attivazione -> nessun heard
  - listen command: frase senza parola d'attivazione -> heard con wake=false
  - mute: audio scartato
  - prepare -> prepared; JSON non valido -> error; quit -> uscita
Ogni riga di stdout deve essere JSON valido.
"""
import argparse
import json
import os
import queue
import shutil
import subprocess
import sys
import threading
import time

HERE = os.path.dirname(os.path.abspath(__file__))


class Sidecar:
    def __init__(self, base, extra):
        cmd = [sys.executable, "-u", os.path.join(HERE, "ghiotto_voce.py"), "--base", base, "--no-mic"] + extra
        print("avvio:", " ".join(cmd), flush=True)
        self.p = subprocess.Popen(cmd, stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL)
        self.q = queue.Queue()
        self.bad_lines = []
        self.t0 = time.time()
        threading.Thread(target=self._reader, daemon=True).start()

    def _reader(self):
        for raw in self.p.stdout:
            line = raw.decode("utf-8").rstrip("\r\n")
            try:
                ev = json.loads(line)
            except Exception:
                self.bad_lines.append(line)
                print("  !! riga non JSON su stdout:", line[:200], flush=True)
                continue
            ev["_t"] = time.time()
            short = {k: (v if k != "env" else f"[{len(v)} valori]") for k, v in ev.items() if k != "_t"}
            print(f"  [{ev['_t'] - self.t0:7.1f}s] <- {json.dumps(short, ensure_ascii=False)}", flush=True)
            self.q.put(ev)
        self.q.put({"ev": "_eof", "_t": time.time()})

    def send(self, obj):
        line = json.dumps(obj, ensure_ascii=False)
        print(f"  [{time.time() - self.t0:7.1f}s] -> {line}", flush=True)
        self.p.stdin.write((line + "\n").encode("utf-8"))
        self.p.stdin.flush()

    def send_raw(self, s):
        self.p.stdin.write(s.encode("utf-8"))
        self.p.stdin.flush()

    def wait(self, pred, timeout, ignore_log=True):
        """Aspetta un evento che soddisfa pred; ritorna (evento, eventi_saltati)."""
        end = time.time() + timeout
        skipped = []
        while time.time() < end:
            try:
                ev = self.q.get(timeout=min(1.0, max(0.01, end - time.time())))
            except queue.Empty:
                continue
            if pred(ev):
                return ev, skipped
            if ev["ev"] == "_eof":
                break
            skipped.append(ev)
        return None, skipped


RESULTS = []


def check(name, ok, detail=""):
    RESULTS.append((name, bool(ok), detail))
    print(f"{'OK  ' if ok else 'FAIL'} {name} {detail}", flush=True)
    return ok


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--base", default=os.path.join(HERE, "_test_base"))
    ap.add_argument("--stt-model", default="large-v3-turbo")
    ap.add_argument("--hf-hub", default=None,
                    help="cache HF gia' esistente da collegare (symlink) a base/modelli/hf/hub per non riscaricare")
    ap.add_argument("--voice", default=None, help="WAV di riferimento da copiare in base/voce/voce_utente.wav")
    ap.add_argument("--keep-cache", action="store_true", help="non svuotare base/cache_voce")
    ap.add_argument("--load-timeout", type=float, default=1800)
    args = ap.parse_args()

    base = os.path.abspath(args.base)
    os.makedirs(os.path.join(base, "modelli", "hf"), exist_ok=True)
    hub = os.path.join(base, "modelli", "hf", "hub")
    if args.hf_hub and not os.path.exists(hub):
        os.symlink(os.path.abspath(args.hf_hub), hub, target_is_directory=True)
    if args.voice:
        os.makedirs(os.path.join(base, "voce"), exist_ok=True)
        dst = os.path.join(base, "voce", "voce_utente.wav")
        if not os.path.exists(dst):
            shutil.copy(args.voice, dst)
    cache = os.path.join(base, "cache_voce")
    if not args.keep_cache and os.path.isdir(cache):
        shutil.rmtree(cache)

    sc = Sidecar(base, ["--stt-model", args.stt_model, "--verify-tts"])
    timings = {}
    try:
        # 1) ready
        t = time.time()
        ev, _ = sc.wait(lambda e: e["ev"] in ("ready", "_eof"), args.load_timeout)
        timings["avvio_fino_a_ready_s"] = round(time.time() - t, 1)
        if not check("ready", ev and ev["ev"] == "ready", str(ev)):
            return
        check("ready.tts", ev.get("tts") is True)
        check("ready.stt", ev.get("stt") is True)

        # 2) say (sintesi vera)
        frase = "Ciao! Sono Ghiotto, il tuo gatto. Oggi è proprio una bella giornata."
        t = time.time()
        sc.send({"cmd": "say", "id": "s1", "text": frase})
        ev, _ = sc.wait(lambda e: e.get("id") == "s1" and e["ev"] in ("say_ready", "say_error"), 600)
        dt = time.time() - t
        timings["say_prima_volta_s"] = round(dt, 2)
        if check("say -> say_ready", ev and ev["ev"] == "say_ready", str(ev and ev.get("msg"))):
            wav, dur, env = ev["wav"], ev["dur"], ev["env"]
            timings["say_durata_audio_s"] = dur
            timings["say_rtf"] = round(dt / max(dur, 1e-3), 2)
            check("wav esiste", os.path.isfile(wav) and os.path.isabs(wav), wav)
            try:
                import soundfile as sf
                info = sf.info(wav)
                check("wav 24 kHz mono PCM16", info.samplerate == 24000 and info.channels == 1
                      and info.subtype == "PCM_16", str(info.samplerate) + " " + info.subtype)
                check("dur coerente col file", abs(info.duration - dur) < 0.05, f"{info.duration:.3f} vs {dur}")
            except ImportError:
                pass
            check("dur sensata", 2.0 < dur < 12.0, f"{dur}s")
            n_exp = dur / 0.04
            check("env lunghezza ~ dur/40ms", abs(len(env) - n_exp) <= 2, f"{len(env)} vs {n_exp:.1f}")
            check("env in 0..1", all(0.0 <= v <= 1.0 for v in env))
            check("env ha bocca aperta e chiusa", max(env) > 0.5 and min(env) == 0.0
                  and sum(1 for v in env if v > 0.2) > len(env) * 0.3,
                  f"max={max(env)}, aperti={sum(1 for v in env if v > 0.2)}/{len(env)}")
            check("env chiusa alla fine", env[-1] == 0.0)

        # 3) cache hit
        t = time.time()
        sc.send({"cmd": "say", "id": "s2", "text": frase})
        ev2, _ = sc.wait(lambda e: e.get("id") == "s2" and e["ev"] in ("say_ready", "say_error"), 60)
        dt = time.time() - t
        timings["say_cache_s"] = round(dt, 3)
        check("say ripetuta = cache veloce", ev2 and ev2["ev"] == "say_ready" and dt < 1.0
              and ev and ev2["wav"] == ev["wav"], f"{dt * 1000:.0f} ms")

        # 4) frase di attivazione sintetizzata dal TTS e iniettata nella pipeline STT.
        #    Prima "prepare" (con --verify-tts la frase viene ricontrollata/rigenerata se Chatterbox
        #    si mangia una parola), poi "say" che deve essere un hit di cache.
        t = time.time()
        sc.send({"cmd": "prepare", "texts": ["Ehi Ghiotto, che impegni ho domani?"]})
        pw, _ = sc.wait(lambda e: e["ev"] == "prepared", 900)
        timings["prepare_verificato_s"] = round(time.time() - t, 1)
        check("prepare frase di attivazione", pw is not None)
        sc.send({"cmd": "say", "id": "w1", "text": "Ehi Ghiotto, che impegni ho domani?"})
        evw, _ = sc.wait(lambda e: e.get("id") == "w1" and e["ev"] in ("say_ready", "say_error"), 600)
        if check("say frase di attivazione", evw and evw["ev"] == "say_ready"):
            t = time.time()
            sc.send({"cmd": "inject_wav", "path": evw["wav"]})
            ss, _ = sc.wait(lambda e: e["ev"] == "speech_start", 30)
            check("speech_start", ss is not None)
            h, skipped = sc.wait(lambda e: e["ev"] == "heard", 180)
            dt = time.time() - t
            timings["stt_inject_fino_a_heard_s"] = round(dt, 2)
            timings["stt_audio_s"] = evw["dur"]
            if h:
                timings["stt_trascrizione_s"] = h.get("stt_s")
            check("heard wake=true", h and h.get("wake") is True, str(h and h.get("text")))
            # Chatterbox in circa meta' dei casi elide "impegni ho" -> "impegn'ho" (Whisper scrive
            # "impegno"): e' la pronuncia del TTS, non un errore dello STT. Basta la radice.
            txt = (h or {}).get("text", "").lower()
            check("heard contiene 'impegn(i)'", "impegn" in txt, str(h and h.get("text"))
                  + ("" if "impegni" in txt else "  [nota: TTS ha eliso 'impegni ho']"))

        # 5) frase SENZA parola d'attivazione: in modo wake nessun heard; in modo command heard wake=false
        sc.send({"cmd": "say", "id": "c1", "text": "Dopodomani alle tre e mezza ho il dentista."})
        evc, _ = sc.wait(lambda e: e.get("id") == "c1" and e["ev"] in ("say_ready", "say_error"), 600)
        if check("say frase comando", evc and evc["ev"] == "say_ready"):
            sc.send({"cmd": "listen", "mode": "wake"})
            sc.send({"cmd": "inject_wav", "path": evc["wav"]})
            h, _ = sc.wait(lambda e: e["ev"] == "heard", 40)
            check("modo wake: niente heard senza parola d'attivazione", h is None, str(h and h.get("text")))

            sc.send({"cmd": "listen", "mode": "command"})
            sc.send({"cmd": "inject_wav", "path": evc["wav"]})
            h, _ = sc.wait(lambda e: e["ev"] == "heard", 120)
            check("modo command: heard wake=false", h and h.get("wake") is False, str(h and h.get("text")))
            check("modo command: testo sensato", h and "dentista" in h.get("text", "").lower(),
                  str(h and h.get("text")))
            # dopo una frase torna in modo wake
            sc.send({"cmd": "inject_wav", "path": evc["wav"]})
            h, _ = sc.wait(lambda e: e["ev"] == "heard", 40)
            check("dopo un comando torna in modo wake", h is None, str(h and h.get("text")))

            # timeout di 8 s in modo command
            sc.send({"cmd": "listen", "mode": "command"})
            m, _ = sc.wait(lambda e: e["ev"] == "mode", 15)
            check("modo command: dopo 8 s di silenzio evento mode=wake", m and m.get("mode") == "wake")

            # mute
            sc.send({"cmd": "mute", "on": True})
            sc.send({"cmd": "inject_wav", "path": evw["wav"]})
            h, _ = sc.wait(lambda e: e["ev"] in ("heard", "speech_start"), 15)
            check("mute: audio ignorato", h is None, str(h))
            sc.send({"cmd": "mute", "on": False})

        # 6) prepare
        t = time.time()
        sc.send({"cmd": "prepare", "texts": ["Va bene.", "Ok!"]})
        got = set()
        while len(got) < 2:
            p, _ = sc.wait(lambda e: e["ev"] == "prepared", 300)
            if not p:
                break
            got.add(p["text"])
        timings["prepare_2_frasi_s"] = round(time.time() - t, 1)
        check("prepare -> prepared x2", got == {"Va bene.", "Ok!"}, str(got))
        t = time.time()
        sc.send({"cmd": "say", "id": "s3", "text": "Va bene."})
        e3, _ = sc.wait(lambda e: e.get("id") == "s3", 30)
        check("say dopo prepare = cache", e3 and e3["ev"] == "say_ready" and e3.get("cached") is True
              and time.time() - t < 1.0)

        # 7) errori
        sc.send_raw("questo non e' json\n")
        e, _ = sc.wait(lambda e: e["ev"] == "error", 10)
        check("JSON non valido -> error", e is not None)
        sc.send({"cmd": "say", "id": "e1", "text": "   "})
        e, _ = sc.wait(lambda e: e.get("id") == "e1", 10)
        check("testo vuoto -> say_error", e and e["ev"] == "say_error")

        # 8) quit
        sc.send({"cmd": "quit"})
        try:
            sc.p.wait(timeout=20)
            check("quit -> processo terminato", True, f"exit {sc.p.returncode}")
        except subprocess.TimeoutExpired:
            check("quit -> processo terminato", False)
        check("stdout solo JSON", not sc.bad_lines, f"{len(sc.bad_lines)} righe non JSON")
    finally:
        if sc.p.poll() is None:
            sc.p.kill()
        print("\nTEMPI:", json.dumps(timings, indent=1, ensure_ascii=False))
        n_ok = sum(1 for r in RESULTS if r[1])
        print(f"RISULTATO: {n_ok}/{len(RESULTS)} controlli superati")
        for name, ok, d in RESULTS:
            if not ok:
                print("  FALLITO:", name, d)
        print("log del sidecar:", os.path.join(base, "logs", "ghiotto_voce.log"))
        sys.exit(0 if RESULTS and n_ok == len(RESULTS) else 1)


if __name__ == "__main__":
    main()
