# -*- coding: utf-8 -*-
"""
Ghiotto - motore vocale veloce (tutto ONNX, niente torch).

  parlare  : Piper (VITS). Voce "Ghiotto" (addestrata sulla voce dell'utente) se presente in
             modelli/piper/ghiotto.onnx; finche' non c'e', le frasi gia' pronte con la voce dell'utente
             (cache) e per il resto la voce italiana di riserva inclusa nel pacchetto.
             MAI la voce di Windows.
  ascoltare: Silero VAD (onnx) + NVIDIA Parakeet TDT 0.6B v3 (onnx-asr, int8). La trascrizione parte
             gia' durante la pausa finale (anticipata), cosi' il testo e' pronto appena la frase finisce.
  capire   : classificatore intenti (multilingual-e5-small addestrato, onnx int8, ~5 ms).

L'app avvia DUE processi indipendenti:
    python ghiotto_voce.py --base D:\\Ghiotto --ruolo parla     (pronto in ~1 s: la voce c'e' SEMPRE)
    python ghiotto_voce.py --base D:\\Ghiotto --ruolo ascolta
cosi' se l'ascolto si blocca o sta ancora caricando, il gatto parla lo stesso.

Protocollo: una riga JSON UTF-8 per messaggio su stdin (comandi) e stdout (eventi).
Comandi:
  {"cmd":"say","id":"..","text":".."}          -> say_ready / say_error        (parla)
  {"cmd":"prepare","texts":[..]}               -> prepared                     (parla)
  {"cmd":"mute","on":true|false}                                               (ascolta)
  {"cmd":"eco_inizio"} / {"cmd":"eco","pcm":base64 int16,"sr":24000} / {"cmd":"eco_fine"}   (ascolta: voce che esce dalle casse)
  {"cmd":"listen","mode":"wake"|"command"}                                     (ascolta)
  {"cmd":"classify","id":"..","text":".."}     -> intent                       (ascolta)
  {"cmd":"senso","id":"..","text":".."}        -> senso (50 documenti simili)  (ascolta)
  {"cmd":"senso_elenco","file":".."}           -> senso_lettura, senso_pronto  (ascolta)
  {"cmd":"inject_wav","path":".."}             (debug)                         (ascolta)
  {"cmd":"quit"}
Eventi: ready, loading, speech_start, heard (con intent), say_ready, say_error, prepared, intent, mode, log, error
"""
import argparse
import os
import sys

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))


def _parse_args(argv=None):
    p = argparse.ArgumentParser(description="Ghiotto voice sidecar")
    p.add_argument("--base", default=os.path.dirname(SCRIPT_DIR))
    p.add_argument("--ruolo", choices=["parla", "ascolta", "tutto"], default="tutto")
    p.add_argument("--threads", type=int, default=0, help="thread CPU (0 = automatico)")
    p.add_argument("--no-mic", action="store_true")
    p.add_argument("--input-device", default=None)
    p.add_argument("--log-stderr", action="store_true")
    p.add_argument("--fine-frase", type=float, default=0.6,   # 0.45 tagliava le frasi a ogni piccola pausa ("mostra mi")
                   help="secondi di silenzio che chiudono la frase (la trascrizione parte gia' a meta')")
    # compatibilita' con l'app vecchia (ignorati o tradotti)
    p.add_argument("--stt-model", default=None)
    p.add_argument("--no-stt", action="store_true")
    p.add_argument("--no-tts", action="store_true")
    a = p.parse_args(argv)
    if a.ruolo == "tutto":
        if a.no_stt:
            a.ruolo = "parla"
        elif a.no_tts:
            a.ruolo = "ascolta"
    return a


ARGS = _parse_args()
BASE = os.path.abspath(ARGS.base)


def _mk(*parts):
    d = os.path.join(BASE, *parts)
    os.makedirs(d, exist_ok=True)
    return d


DIR_MODELS = _mk("modelli")
DIR_HF = _mk("modelli", "hf")
DIR_CACHE_VOCE = _mk("cache_voce")
DIR_CACHE_PIPER = _mk("cache_voce", "piper")
DIR_LOGS = _mk("logs")
DIR_TMP = _mk("tmp")
DIR_DATI = _mk("dati")

_ENV = {
    "HF_HOME": DIR_HF,
    "HF_HUB_CACHE": os.path.join(DIR_HF, "hub"),
    "HUGGINGFACE_HUB_CACHE": os.path.join(DIR_HF, "hub"),
    "HF_XET_CACHE": os.path.join(DIR_HF, "xet"),
    "XDG_CACHE_HOME": _mk("cache"),
    "TMP": DIR_TMP, "TEMP": DIR_TMP, "TMPDIR": DIR_TMP,
    "HF_HUB_DISABLE_TELEMETRY": "1",
    "HF_HUB_DISABLE_SYMLINKS_WARNING": "1",
    "HF_HUB_DISABLE_PROGRESS_BARS": "1",
    "HF_HUB_DISABLE_IMPLICIT_TOKEN": "1",
    "HF_HUB_DOWNLOAD_TIMEOUT": "30",
    "HF_HUB_ETAG_TIMEOUT": "10",
    "TOKENIZERS_PARALLELISM": "false",
    "TQDM_DISABLE": "1",
    "KMP_DUPLICATE_LIB_OK": "TRUE",
    "PYTHONIOENCODING": "utf-8",
}
os.environ.update(_ENV)

# ---------------------------------------------------------------------------
# 1) Isolamento di stdout: il canale JSON e' una copia privata del vero stdout;
#    fd 1 e fd 2 vengono rediretti al log, cosi' anche le print C/C++ non sporcano.
# ---------------------------------------------------------------------------
import io
import json
import threading
import time
import traceback
import shutil

_proto_fd = os.dup(1)
if os.name == "nt":
    import msvcrt
    msvcrt.setmode(_proto_fd, os.O_BINARY)
_proto = os.fdopen(_proto_fd, "wb", buffering=0)

# Anche stdin (i comandi) passa su una copia privata, e fd 0 diventa NUL.
# Su Windows, mentre il thread principale e' fermo a leggere la pipe, qualsiasi altra
# operazione sulla stessa pipe (isatty/GetFileType di una libreria, o un processo figlio
# che la eredita) resta bloccata per sempre: era il blocco silenzioso al caricamento della voce.
_cmd_fd = os.dup(0)
if os.name == "nt":
    msvcrt.setmode(_cmd_fd, os.O_BINARY)
_cmd_in = os.fdopen(_cmd_fd, "rb")
try:
    _nul = os.open(os.devnull, os.O_RDONLY)
    os.dup2(_nul, 0)
    os.close(_nul)
    if os.name == "nt":
        import ctypes
        ctypes.windll.kernel32.SetStdHandle(-10, msvcrt.get_osfhandle(0))  # STD_INPUT_HANDLE
except Exception:
    pass
sys.stdin = open(os.devnull, "r")

if ARGS.log_stderr:
    os.dup2(2, 1)
    _logf = sys.stderr
else:
    _logpath = os.path.join(DIR_LOGS, f"ghiotto_voce_{ARGS.ruolo}.log")
    try:
        if os.path.exists(_logpath) and os.path.getsize(_logpath) > 5 * 1024 * 1024:
            os.replace(_logpath, _logpath + ".1")
    except OSError:
        pass
    _logfd = os.open(_logpath, os.O_WRONLY | os.O_CREAT | os.O_APPEND)
    os.dup2(_logfd, 1)
    os.dup2(_logfd, 2)
    _logf = io.TextIOWrapper(os.fdopen(2, "wb", buffering=0), encoding="utf-8",
                             errors="replace", line_buffering=True, write_through=True)
    sys.stderr = _logf
sys.stdout = _logf  # print() di librerie -> log

import logging
import warnings

logging.basicConfig(stream=_logf, level=logging.INFO,
                    format="%(asctime)s %(levelname)s %(name)s: %(message)s")
logging.captureWarnings(True)
warnings.simplefilter("default")
for _n in ("huggingface_hub", "urllib3", "httpx", "httpx2", "httpcore"):
    logging.getLogger(_n).setLevel(logging.WARNING)

_out_lock = threading.Lock()


def emit(obj):
    """Scrive un evento JSON (una riga) sul canale del protocollo."""
    line = json.dumps(obj, ensure_ascii=False, separators=(",", ":")) + "\n"
    with _out_lock:
        try:
            _proto.write(line.encode("utf-8"))
        except (BrokenPipeError, OSError):
            pass


def log(msg, to_app=False):
    try:
        _logf.write(time.strftime("%H:%M:%S ") + str(msg) + "\n")
    except Exception:
        pass
    if to_app:
        emit({"ev": "log", "msg": str(msg)})


def error(msg):
    log("ERRORE: " + str(msg))
    emit({"ev": "error", "msg": str(msg)})


def errore_senza_testo(e):
    """Che errore e', SENZA il suo messaggio: nei comandi che portano una frase (say, prepare, classify, senso) il messaggio
    puo' riportarla, e quello che si scrive nella barra di Ghiotto non deve finire in nessun registro."""
    s = type(e).__name__
    if isinstance(e, OSError) and e.strerror:
        s += f" ({e.strerror})"      # (la descrizione del sistema: disco pieno, file che manca... mai la frase)
    return s


def traccia_senza_testo(e):
    """Dove si e' rotto (file, riga, funzione) e che errore e', senza il messaggio."""
    return "".join(traceback.format_tb(e.__traceback__)) + errore_senza_testo(e)


log("=" * 60)
log(f"avvio ghiotto_voce, base={BASE}, python={sys.version.split()[0]}, args={vars(ARGS)}")

import hashlib
import queue
import re
import difflib
import unicodedata

import numpy as np
import soundfile as sf

CPU = os.cpu_count() or 4
N_THREADS = ARGS.threads or max(1, min(4, CPU // 2 or 1))
ENV_FRAME_S = 0.040


def ort_session(path, threads=None):
    import onnxruntime as ort
    so = ort.SessionOptions()
    so.intra_op_num_threads = threads or N_THREADS
    so.inter_op_num_threads = 1
    so.log_severity_level = 3
    return ort.InferenceSession(path, so, providers=["CPUExecutionProvider"])


def scarica(repo_id, files, dest, what, repo_type=None, silenzioso=False):
    """Scarica (se mancano) i file di un repo Hugging Face in dest (nomi piatti), con avanzamento."""
    if all(os.path.isfile(os.path.join(dest, os.path.basename(f))) for f in files):
        return dest
    from huggingface_hub import hf_hub_download
    import shutil
    os.makedirs(dest, exist_ok=True)
    if not silenzioso:
        emit({"ev": "loading", "what": what, "pct": 0})
    for i, f in enumerate(files):
        out = os.path.join(dest, os.path.basename(f))
        if not os.path.isfile(out):
            for tent in range(3):
                try:
                    log(f"scarico {repo_id}/{f}", to_app=True)
                    p = hf_hub_download(repo_id, f, repo_type=repo_type)
                    shutil.copyfile(p, out + ".part")
                    os.replace(out + ".part", out)
                    try:
                        os.remove(os.path.realpath(p))   # niente doppioni su disco
                    except OSError:
                        pass
                    break
                except Exception as e:
                    log(f"download {f} tentativo {tent + 1}: {e}")
                    if tent == 2:
                        raise
                    time.sleep(3)
        if not silenzioso:
            emit({"ev": "loading", "what": what, "pct": int(100 * (i + 1) / len(files))})
    return dest


# ---------------------------------------------------------------------------
# Audio
# ---------------------------------------------------------------------------
def _frame_rms_db(x, frame):
    n = len(x) // frame
    if n == 0:
        return np.full(1, -120.0)
    f = x[: n * frame].reshape(n, frame).astype(np.float64)
    rms = np.sqrt(np.mean(f * f, axis=1) + 1e-12)
    return 20 * np.log10(rms + 1e-12)



def normalize_loudness(x, sr, target_lufs=-16.0):
    if len(x) < sr // 10:
        return x
    gain_db = None
    try:
        import pyloudnorm as pyln
        if len(x) >= int(0.45 * sr):
            lufs = pyln.Meter(sr).integrated_loudness(x.astype(np.float64))
            if np.isfinite(lufs):
                gain_db = target_lufs - lufs
    except Exception:
        pass
    if gain_db is None:
        # RMS sulle sole parti con voce (~ -16 LUFS per parlato ~ -19 dBFS RMS)
        db = _frame_rms_db(x, sr // 100)
        v = db[db > db.max() - 30]
        rms_db = 10 * np.log10(np.mean(10 ** (v / 10))) if len(v) else -30.0
        gain_db = (target_lufs - 3.0) - rms_db
    gain_db = float(np.clip(gain_db, -20, 30))
    y = x * (10 ** (gain_db / 20))
    pk = float(np.max(np.abs(y))) if len(y) else 0.0
    if pk > 0.95:  # limitatore semplice: soft-clip sopra 0.8, picco max ~ -0.5 dBFS
        y = np.where(np.abs(y) > 0.8, np.sign(y) * (0.8 + 0.15 * np.tanh((np.abs(y) - 0.8) / 0.15)), y)
    return y.astype(np.float32)


def envelope(x, sr):
    """Apertura bocca 0..1 per frame da 40 ms (0 = chiusa)."""
    fr = int(round(sr * ENV_FRAME_S))
    n = int(np.ceil(len(x) / fr)) if len(x) else 0
    if n == 0:
        return []
    xp = np.pad(x.astype(np.float64), (0, n * fr - len(x)))
    rms = np.sqrt(np.mean(xp.reshape(n, fr) ** 2, axis=1) + 1e-12)
    db = 20 * np.log10(rms + 1e-9)
    top = float(np.percentile(db, 95)) if n > 3 else float(db.max())
    gate = max(top - 30.0, -60.0)
    v = np.clip((db - gate) / max(1e-6, (top - gate)), 0.0, 1.0) ** 1.3
    # attacco veloce, rilascio un po' piu' lento
    out = np.zeros(n)
    prev = 0.0
    for i in range(n):
        a = 0.7 if v[i] > prev else 0.45
        prev = prev + a * (v[i] - prev)
        out[i] = prev
    out[out < 0.06] = 0.0
    out[-1] = 0.0
    return [round(float(t), 3) for t in out]


def norm_text(t):
    t = unicodedata.normalize("NFC", str(t))
    t = t.replace("\u2019", "'").replace("\u2018", "'").replace("`", "'")
    t = t.replace("\u201c", '"').replace("\u201d", '"').replace("\u00ab", '"').replace("\u00bb", '"')
    t = re.sub(r"\s+", " ", t).strip()
    return t


def _file_sha1(path):
    h = hashlib.sha1()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def load_wav_mono(path, target_sr):
    data, sr = sf.read(path, dtype="float32", always_2d=True)
    x = data.mean(axis=1)
    if sr != target_sr:
        from scipy.signal import resample_poly
        from math import gcd
        g = gcd(int(sr), int(target_sr))
        x = resample_poly(x, target_sr // g, sr // g).astype(np.float32)
    return x


def split_sentences(text):
    parts = [p.strip() for p in re.split(r"(?<=[.!?…])\s+", text) if p.strip()]
    return parts or [text]


def _simple(s):
    s = unicodedata.normalize("NFD", (s or "").lower())
    s = "".join(c for c in s if unicodedata.category(c) != "Mn")
    return re.sub(r"[^a-z0-9' .]+", " ", s).strip()


def _words(s):
    return re.findall(r"[a-z0-9']+", _simple(s))


# ---------------------------------------------------------------------------
# PARLARE: Piper
# ---------------------------------------------------------------------------
class Parla:
    """Sintesi Piper con cache per frase. La voce e' sempre disponibile: il modello di riserva
    e' nel pacchetto (nessun download), e si carica in meno di un secondo."""

    GAP_S = 0.10

    def __init__(self):
        self.voice = None
        self.voice_name = None
        self.sig = None
        self.sr = 22050
        self.ok = False
        self.legacy_sig = None     # frasi gia' pronte con la voce dell'utente (motore vecchio)
        self.lock = threading.Lock()
        self.q = queue.Queue()
        threading.Thread(target=self._prepare_loop, name="prepare", daemon=True).start()

    def _modelli(self):
        d = os.path.join(DIR_MODELS, "piper")
        cands = [os.path.join(d, "ghiotto.onnx"),
                 os.path.join(SCRIPT_DIR, "modelli", "ghiotto.onnx"),
                 os.path.join(d, "riserva.onnx"),
                 os.path.join(SCRIPT_DIR, "modelli", "riserva.onnx")]
        return [c for c in cands if os.path.isfile(c) and os.path.isfile(c + ".json")]

    def load(self):
        t0 = time.time()
        for path in self._modelli():
            try:
                try:
                    from piper import PiperVoice
                except ImportError:
                    from piper_tts import PiperVoice
                v = PiperVoice.load(path, config_path=path + ".json")
                self.voice = v
                self.voice_name = os.path.basename(path)[:-5]
                self.sr = int(v.config.sample_rate)
                st = os.stat(path)
                self.sig = f"{self.voice_name}|{st.st_size}|{int(st.st_mtime)}"
                for w in ("Ciao.", "Ciao, sono Ghiotto, il tuo gatto. Domani alle dieci devi andare dal dentista."):
                    y = self._synth_raw(w)   # riscalda tutto il percorso (la prima volta e' lento)
                    envelope(normalize_loudness(trim_silence(y, self.sr), self.sr), self.sr)
                    sf.write(os.path.join(DIR_TMP, "riscalda.wav"), y, self.sr, subtype="PCM_16")
                self.ok = True
                break
            except Exception as e:
                log(traceback.format_exc())
                error(f"voce {path} non caricata: {e}")
        if self.voice_name != "ghiotto":
            self._legacy_init()
        log(f"Voce pronta: {self.voice_name} ({self.sr} Hz) in {time.time() - t0:.2f}s"
            + (" + frasi gia' pronte con la voce dell'utente" if self.legacy_sig else ""), to_app=True)
        if not self.ok:
            error("nessuna voce Piper trovata in modelli/piper")

    # --- frasi preparate dal motore vecchio (Chatterbox) con la voce dell'utente ---------------
    def _legacy_init(self):
        vw = os.path.join(BASE, "voce", "voce_utente.wav")
        if not os.path.isfile(vw):
            return
        h = hashlib.sha1()
        with open(vw, "rb") as f:
            for chunk in iter(lambda: f.read(1 << 20), b""):
                h.update(chunk)
        self.legacy_sig = h.hexdigest()[:16]

    def _legacy(self, text):
        if not self.legacy_sig:
            return None
        sig = f"{norm_text(text)}|it|voice={self.legacy_sig}|exag=1.100|cfg=0.500|cb-mtl-0.1.7|pp5"
        p = os.path.join(DIR_CACHE_VOCE, hashlib.sha1(sig.encode("utf-8")).hexdigest() + ".wav")
        if not os.path.isfile(p):
            return None
        try:
            with open(p[:-4] + ".json", "r", encoding="utf-8") as f:
                meta = json.load(f)
            return p, meta["dur"], meta["env"]
        except Exception:
            return None

    # --- sintesi --------------------------------------------------------------------------------
    def _synth_raw(self, text):
        chunks = []
        with self.lock:
            for ch in self.voice.synthesize(text):
                a = getattr(ch, "audio_float_array", None)
                if a is None:
                    a = ch.audio_int16_array.astype(np.float32) / 32768.0
                chunks.append(np.asarray(a, np.float32).flatten())
        return np.concatenate(chunks) if chunks else np.zeros(0, np.float32)

    def _key(self, sent):
        return hashlib.sha1(f"{self.sig}|{norm_text(sent)}|v1".encode("utf-8")).hexdigest()

    def _sentence(self, sent):
        """Audio di una frase, dalla cache se c'e' (le frasi fisse sono istantanee)."""
        p = os.path.join(DIR_CACHE_PIPER, self._key(sent) + ".wav")
        if os.path.isfile(p):
            try:
                x, _ = sf.read(p, dtype="float32")
                return x, True
            except Exception:
                pass
        x = self._synth_raw(sent)
        x = trim_silence(x, self.sr)
        try:
            tmp = p + f".{os.getpid()}.tmp.wav"
            sf.write(tmp, x, self.sr, subtype="PCM_16")
            os.replace(tmp, p)
        except Exception as e:
            log(f"cache voce: {e}")
        return x, False

    def say(self, sid, text):
        """Parla a pezzi: appena la prima frase e' pronta parte ("say_part" i=0), le altre seguono
        mentre la prima suona. Cosi' la voce parte in pochi decimi di secondo anche per risposte lunghe."""
        text = norm_text(text)
        if not text:
            emit({"ev": "say_error", "id": sid, "msg": "testo vuoto"})
            return
        t0 = time.time()
        hit = self._legacy(text)
        if hit:
            p, dur, env = hit
            emit({"ev": "say_part", "id": sid, "i": 0, "wav": os.path.abspath(p), "dur": dur, "env": env, "last": True})
            log(f"say {sid}: frase pronta con la voce dell'utente ({(time.time() - t0) * 1000:.0f} ms)")
            return
        if not self.ok:
            emit({"ev": "say_error", "id": sid, "msg": "voce non disponibile"})
            return
        try:
            frasi = split_sentences(text)
            # la frase intera gia' pronta con la voce dell'utente? (solo se la voce Ghiotto non c'e')
            primo = None
            for i, s in enumerate(frasi):
                x, hit = self._sentence(s)
                y = normalize_loudness(x, self.sr)
                if i < len(frasi) - 1:
                    y = np.concatenate([y, np.zeros(int(self.GAP_S * self.sr), np.float32)])
                p = os.path.join(DIR_TMP, f"say_{sid}_{i}.wav")
                sf.write(p, y, self.sr, subtype="PCM_16")
                emit({"ev": "say_part", "id": sid, "i": i, "wav": os.path.abspath(p), "dur": round(len(y) / self.sr, 3),
                      "env": envelope(y, self.sr), "last": i == len(frasi) - 1})
                if primo is None:
                    primo = time.time() - t0
            # (senza la frase: se risponde a qualcosa di scritto nella barra puo' ripeterne le parole, che nei registri non vanno)
            log(f"say {sid}: prima frase in {primo * 1000:.0f} ms, tutto in {(time.time() - t0) * 1000:.0f} ms ({len(frasi)} frasi, {len(text)} caratteri)")
            self._pulisci_tmp()
        except Exception as e:
            log(traccia_senza_testo(e))
            emit({"ev": "say_error", "id": sid, "msg": f"sintesi fallita: {errore_senza_testo(e)}"})

    def _pulisci_tmp(self):
        try:
            now = time.time()
            for f in os.listdir(DIR_TMP):
                if f.startswith("say_") and f.endswith(".wav"):  # noqa
                    fp = os.path.join(DIR_TMP, f)
                    if now - os.path.getmtime(fp) > 600:
                        os.remove(fp)
        except Exception:
            pass

    def prepare(self, texts):
        for t in texts or []:
            t = norm_text(t)
            if t:
                self.q.put(t)

    def _prepare_loop(self):
        while True:
            t = self.q.get()
            if t is None:
                return
            try:
                if self.ok:
                    for s in split_sentences(t):
                        self._sentence(s)
                emit({"ev": "prepared", "text": t})
            except Exception as e:
                log(f"prepare ({len(t)} caratteri): {errore_senza_testo(e)}")


def trim_silence(x, sr):
    if len(x) == 0:
        return x
    db = _frame_rms_db(x, sr // 100)
    idx = np.flatnonzero(db > max(float(db.max()) - 40.0, -65.0))
    if len(idx) == 0:
        return x
    a = max(0, int(idx[0]) * (sr // 100) - int(0.02 * sr))
    b = min(len(x), (int(idx[-1]) + 1) * (sr // 100) + int(0.04 * sr))
    y = x[a:b].copy()
    fo = min(len(y), int(0.03 * sr))
    if fo:
        y[-fo:] *= np.linspace(1, 0, fo, dtype=np.float32)
    return y


# ---------------------------------------------------------------------------
# CAPIRE: classificatore intenti
# ---------------------------------------------------------------------------
WAKE_RE = re.compile(r"^\W*(?:(?:ehi|ehy|hey|ei|eh|e|hei|ehm)\b\W*)?", re.IGNORECASE)
_NON_NOME = {"otto", "sotto", "rotto", "dotto", "lotto", "motto", "botto", "tutto", "foto", "auto", "moto", "voto",
             "poi", "io", "ho", "oggi", "giu", "tuo", "suo", "tutti", "gioco", "giorno", "giusto", "ditto", "detto",
             "fatto", "gatto", "piatto", "letto", "tetto", "petto", "notte", "dotti", "giotti", "giornato", "giornata",
             "giornale", "giornali", "gift", "giro", "girato", "giusta", "giudice", "grotta", "ghiaccio", "chiodo",
             "scritto", "cappotto", "diciotto", "biscotto", "prodotto", "condotto", "ridotto", "risotto", "salotto",
             "scotto", "fagotto", "cotto", "corrotto", "dritto", "diritto", "perfetto", "microfono", "contro",
             "giorni", "giovedi", "galeotto", "barattolo", "pilota", "cioe", "ecco", "eccoti", "pezzotto"}
# prima del nome si accettano solo parole di richiamo ("ehi Ghiotto", "senti Ghiotto"), non frasi qualsiasi
_PRIMA_DEL_NOME = {"ehi", "hey", "ei", "e", "eh", "oh", "ah", "ciao", "senti", "allora", "ok", "okay", "buongiorno",
                   "buonasera", "o", "hei", "ahi", "ai", "hai", "si", "dai", "scusa"}


def _nome_in(text):
    """Cerca "Ghiotto" tra le prime parole, anche se capito male ("Giotto", "Ichiotto", "Iuto").
    Ritorna (indice_inizio, indice_fine) nel testo originale oppure None."""
    import difflib
    prima = ""
    for n, m in enumerate(re.finditer(r"[^\W\d_]+", unicodedata.normalize("NFC", text or ""))):
        if n >= 3:
            break
        w = _simple(m.group(0))
        if n > 0 and prima not in _PRIMA_DEL_NOME:
            break                        # "mi ha scritto la banca": il nome sta all'inizio, non in mezzo alla frase
        prima = w
        if w in _NON_NOME or len(w) < 3:
            continue
        r = max(difflib.SequenceMatcher(None, w, k).ratio() for k in ("ghiotto", "giotto"))
        if len(w) < 5 and not re.search(r"(?:ott|ot|ut)o$", w):
            continue                     # parole corte ("gift") somigliano troppo facilmente
        if r >= 0.6 or (r >= 0.55 and re.search(r"(?:ott|ot|ut)o$", w)):
            return m.start(), m.end()
    return _nome_spezzato(text)


# "Ehi Ghiotto" detto da solo il riconoscimento lo scambia spesso per inglese o lo spezza:
# "Idiot.", "Egg to", "Egli otto", "Eggto", "Eyo tu", "Hey Yu Two" (visti nei log)
_NOME_STORPIATO = re.compile(r"^(?:(?:hey|ehi|ei|e|ah|oh|i) )?(?:io toc\w*|ehiat[uù]|ehiatto|ehiotto|gli otto|egli atto|egliatto|ehiatto|ehi otto|ei otto|e io tu|io tu|eioton|eiotto|elio to|ja to|jotto|jottok|ayoton|aillton|ey otto|egatto|gotto|gotta|idiot|dyoto|diyoto|iota|iioto|iyuto|yuto|yutto|jutto|idioto|eggto|egg to|egli otto|eyo tu|yu two|you two|iotto|igiotto|iuto|eghioto|egioto|egliot|eiotto|(?:they |i )?got to|dio to|dio t|diotto|io to|ioto|ii ioto|at least(?: i)?(?: have)?(?: got)?|i have got|i ve got|have got)(?:\b|$)")


# detti da soli e senza "!" sono quasi sempre "Ghiotto" capito male; "Idiota!" gridato resta un insulto
_NOME_DA_SOLO = re.compile(r"^\s*(?:(?:ehi|e|i|hey),? )?(?:idioto|dio|dio to|iota|delto|gatto|otto)\s*[.,]?\s*$", re.I)


def _nome_spezzato(text):
    import difflib
    if _NOME_DA_SOLO.match(unicodedata.normalize("NFC", text or "")):
        return 0, len(text.rstrip(" .,"))
    parole = list(re.finditer(r"[^\W\d_]+", unicodedata.normalize("NFC", text or "")))[:4]
    if not parole:
        return None
    semplici = [_simple(m.group(0)) for m in parole]
    frase = " ".join(semplici)
    m = _NOME_STORPIATO.match(frase)
    if m:
        k = len(m.group(0).split())
        return parole[0].start(), parole[min(k, len(parole)) - 1].end()
    # parole attaccate: "egli otto" -> "egliotto" somiglia a "eghiotto"
    for i in range(0, min(2, len(semplici))):
        for j in range(i + 2, min(i + 3, len(semplici)) + 1):
            unito = "".join(semplici[i:j])
            if not 6 <= len(unito) <= 11:
                continue
            r = max(difflib.SequenceMatcher(None, unito, k).ratio() for k in ("eghiotto", "ehighiotto", "ghiotto", "eigiotto"))
            if r >= 0.8:
                return parole[i].start(), parole[j - 1].end()
    return None


_COMANDO_DA_SOLO = re.compile(r"^\s*(?:dai,? |su,? |ora |adesso )?(?:nasconditi|s?parisci|nasconditi pure|ricompari|riappari|compari|fatti vedere|esci fuori|vieni fuori|ghiotto dove sei|dove sei|torna qui|ritorna|torna fuori)\s*[.!]*\s*$", re.I)


def has_wake(text):
    return _nome_in(text) is not None


def con_nome_giusto(text):
    """Riscrive l'attivazione capita male come "Ehi Ghiotto," cosi' l'app la riconosce sempre."""
    pos = _nome_in(text)
    if not pos:
        return text
    resto = text[pos[1]:].lstrip(" ,.!?;:")
    return ("Ehi Ghiotto, " + resto).strip(" ,") if resto else "Ehi Ghiotto"


def senza_nome(text):
    pos = _nome_in(text)
    if pos:
        text = text[pos[1]:]
    return WAKE_RE.sub("", text)


class Intenti:
    def __init__(self):
        self.ok = False
        self.labels = []

    def load(self):
        try:
            d = next(p for p in (os.path.join(DIR_MODELS, "intenti"), os.path.join(SCRIPT_DIR, "modelli", "intenti"))
                     if os.path.isfile(os.path.join(p, "intenti_int8.onnx")))
            from tokenizers import Tokenizer
            self.tok = Tokenizer.from_file(os.path.join(d, "tokenizer.json"))
            self.tok.enable_truncation(40)
            self.sess = ort_session(os.path.join(d, "intenti_int8.onnx"), threads=2)
            with open(os.path.join(d, "labels.txt"), "r", encoding="utf-8") as f:
                self.labels = [l.strip() for l in f if l.strip()]
            self.ok = True
            self.classify("prova")
            log(f"classificatore intenti pronto ({len(self.labels)} etichette)")
        except StopIteration:
            log("classificatore intenti assente: si usano solo le regole")
        except Exception as e:
            log(traceback.format_exc())
            error(f"classificatore intenti non disponibile: {e}")

    def classify(self, text):
        if not self.ok:
            return None, 0.0
        t = senza_nome(text or "")
        t = re.sub(r"\s+", " ", t).strip(" ,.!?").lower()
        if not t:
            return "SALUTO", 1.0
        e = self.tok.encode("query: " + t)
        lo = self.sess.run(None, {"input_ids": np.array([e.ids], np.int64),
                                  "attention_mask": np.array([e.attention_mask], np.int64)})[0][0]
        p = np.exp(lo - lo.max())
        p /= p.sum()
        i = int(p.argmax())
        return self.labels[i], round(float(p[i]), 3)


# ---------------------------------------------------------------------------
# CERCARE PER SENSO: e5-small addestrato sui nomi dei file (frase detta -> documento)
# ---------------------------------------------------------------------------
_RADICI = {"documents", "pictures", "downloads", "desktop", "videos", "music", "documenti", "immagini", "onedrive"}


def testo_documento(percorso):
    """Come il modello vede un file: le ultime due cartelle utili e il nome senza estensione
    (uguale all'addestramento)."""
    p = [x for x in re.split(r"[\\/]+", percorso) if x]
    if p and p[0].endswith(":"):
        p = p[1:]
    if len(p) >= 2 and p[0].lower() == "users":
        p = p[2:]
    if not p:
        return ""
    n = re.sub(r"\.\w{1,5}$", "", p[-1])
    c = [x for x in p[:-1] if x.lower() not in _RADICI][-2:]
    return re.sub(r"[_\-\.\(\)]+", " ", " ".join(c + [n])).strip()


_MESI = "gennaio|febbraio|marzo|aprile|maggio|giugno|luglio|agosto|settembre|ottobre|novembre|dicembre"
_NUM = r"\d+|un|una|uno|due|tre|quattro|cinque|sei|sette|otto|nove|dieci|qualche|un paio di"
_TEMPO = re.compile(
    r"\b(?:(?:di|del|dell|della|a|ad|in|nel|nell|dello|lo|il|al|dal)\s+)?(?:\d{1,2}\s+)?(?:" + _MESI + r")(?:\s+(?:del\s+)?\d{4})?\b"
    r"|\b(?:(?:del|dello|della|dell|di|lo|il|la|l|nel|nell|nella)\s+)?(?:mese|anno|settimana|estate|inverno)\s+(?:scors[oa]|passat[oa])\b"
    r"|\b(?:(?:di|del|dell|della)\s+)?quest(?:o|a)?\s*(?:anno|mese|settimana|estate|inverno)\b"
    r"|\b(?:(?:di|da)\s+)?(?:" + _NUM + r")\s+(?:giorni|giorno|settimane|settimana|mesi|mese|anni|anno)\s+fa\b"
    r"|\b(?:(?:di|del|dell|della|da)\s+)?(?:ieri|avantieri|oggi|l\s?altro\s+ieri|stamattina|stasera)\b"
    r"|\b(?:(?:del|di|nel)\s+)?(?:19|20)\d\d\b"
    r"|\b(?:(?:l|le|gli|il|i|lo|la)\s+)?(?:piu\s+)?(?:ultim[oaie]|recent[ie])\b")


def senza_tempo(t):
    """La frase per il modello, senza le espressioni di tempo (le date le gestisce il motore)."""
    t = re.sub(r"[’'`]", " ", (t or "").lower())
    t = t.replace("ù", "u").replace("è", "e").replace("é", "e").replace("ò", "o").replace("à", "a").replace("ì", "i")
    s = re.sub(r"\s+", " ", _TEMPO.sub(" ", t)).strip()
    return s if len(re.sub(r"\W", "", s)) >= 3 else t.strip()


class Senso:
    """Frase -> i 50 documenti piu' simili per senso. I documenti si "leggono" una volta, in sottofondo,
    e restano in dati/senso.npz (si rileggono solo i nuovi o cambiati)."""

    def __init__(self):
        self.ok = False
        self.lock = threading.Lock()
        self.percorsi, self.vettori = [], np.zeros((0, 384), np.float16)
        self.v32 = np.zeros((0, 384), np.float32)
        self.lavoro = None

    def load(self):
        try:
            d = next(p for p in (os.path.join(DIR_MODELS, "senso"), os.path.join(SCRIPT_DIR, "modelli", "senso"))
                     if os.path.isfile(os.path.join(p, "senso.onnx")))
            from tokenizers import Tokenizer
            self.tok = Tokenizer.from_file(os.path.join(d, "tokenizer.json"))
            self.tok.enable_truncation(48)
            self.tok.enable_padding()
            self.sess = ort_session(os.path.join(d, "senso.onnx"), threads=1)
            self.cache = os.path.join(DIR_DATI, "senso.npz")
            if os.path.isfile(self.cache):
                z = np.load(self.cache, allow_pickle=False)
                self.percorsi, self.mtime, self.vettori = list(z["percorsi"]), dict(zip(z["percorsi"], z["mtime"])), z["vettori"]
                self.v32 = self.vettori.astype(np.float32)   # pronta per le domande (100.000 documenti = 150 MB)
            else:
                self.mtime = {}
            self.ok = True
            log(f"ricerca per senso pronta ({len(self.percorsi)} documenti gia' letti)")
        except StopIteration:
            log("modello per la ricerca per senso assente")
        except Exception as e:
            log(traceback.format_exc())
            error(f"ricerca per senso non disponibile: {e}")

    def _emb(self, testi, prefisso):
        e = self.tok.encode_batch([prefisso + t for t in testi])
        ids = np.array([x.ids for x in e], np.int64)
        m = np.array([x.attention_mask for x in e], np.int64)
        h = self.sess.run(None, {"input_ids": ids, "attention_mask": m})[0]
        v = (h * m[..., None]).sum(1) / np.maximum(m.sum(1, keepdims=True), 1)
        return v / np.linalg.norm(v, axis=1, keepdims=True)

    def cerca(self, testo, quanti=50):
        if not self.ok or len(self.percorsi) == 0:
            return []
        q = self._emb([senza_tempo(senza_nome(testo or "").strip())], "query: ")[0].astype(np.float32)
        with self.lock:
            s = self.v32 @ q
            k = min(quanti, len(s))
            idx = np.argpartition(-s, k - 1)[:k]
            idx = idx[np.argsort(-s[idx])]
            return [[str(self.percorsi[i]), round(float(s[i]), 4)] for i in idx]

    def elenco(self, file):
        """Legge l'elenco dei documenti (dal motore di ricerca) e "legge" col modello quelli nuovi."""
        if not self.ok or (self.lavoro and self.lavoro.is_alive()):
            return
        self.lavoro = threading.Thread(target=self._aggiorna, args=(file,), name="senso", daemon=True)
        self.lavoro.start()

    def _aggiorna(self, file):
        try:
            nuovi = {}
            with open(file, "r", encoding="utf-8", errors="replace") as f:
                for riga in f:
                    p, _, t = riga.rstrip("\n").rpartition("\t")
                    if p:
                        nuovi[p] = int(t or 0)
            # tengo quelli gia' letti e ancora uguali
            tieni = [i for i, p in enumerate(self.percorsi) if p in nuovi and self.mtime.get(p) == nuovi[p]]
            percorsi = [self.percorsi[i] for i in tieni]
            vettori = [self.vettori[tieni]] if tieni else []
            fatti = set(percorsi)
            da_fare = [p for p in nuovi if p not in fatti]
            emit({"ev": "senso_lettura", "da_leggere": len(da_fare), "gia": len(percorsi)})
            t0 = t1 = time.time()
            for i in range(0, len(da_fare), 64):
                pezzo = da_fare[i:i + 64]
                vettori.append(self._emb([testo_documento(p) for p in pezzo], "passage: ").astype(np.float16))
                percorsi.extend(pezzo)
                if time.time() - t1 > 1.5:   # per la rotella con la percentuale
                    t1 = time.time()
                    emit({"ev": "senso_progresso", "fatti": i + len(pezzo), "da_leggere": len(da_fare)})
                if time.time() - t0 > 20 or i + 64 >= len(da_fare):   # ogni tanto: si usa subito e si salva
                    self._metti(percorsi, nuovi, vettori)
                    t0 = time.time()
            self._metti(percorsi, nuovi, vettori)
            emit({"ev": "senso_pronto", "documenti": len(percorsi)})
        except Exception as e:
            log(traceback.format_exc())
            error(f"lettura documenti per senso: {e}")

    def _metti(self, percorsi, mtime, vettori):
        v = np.vstack(vettori) if vettori else np.zeros((0, 384), np.float16)
        with self.lock:
            self.percorsi, self.vettori, self.v32 = list(percorsi), v, v.astype(np.float32)
            self.mtime = {p: mtime.get(p, 0) for p in percorsi}
        tmp = self.cache + ".tmp.npz"
        np.savez(tmp, percorsi=np.array(percorsi, dtype=str), mtime=np.array([mtime.get(p, 0) for p in percorsi], np.int64), vettori=v)
        os.replace(tmp, self.cache)


# ---------------------------------------------------------------------------
# ASCOLTARE: microfono -> Silero VAD (onnx) -> Parakeet (onnx-asr)
# ---------------------------------------------------------------------------
STT_SR = 16000
VAD_FRAME = 512
FRAME_S = VAD_FRAME / STT_SR
PARAKEET_REPO = "istupakov/parakeet-tdt-0.6b-v3-onnx"
PARAKEET_FILES = ["config.json", "vocab.txt", "nemo128.onnx",
                  "encoder-model.int8.onnx", "decoder_joint-model.int8.onnx"]


class SileroOnnx:
    """Silero VAD v5 direttamente con onnxruntime (niente torch)."""
    name = "silero-onnx"

    def __init__(self, path):
        self.s = ort_session(path, threads=1)
        names = [i.name for i in self.s.get_inputs()]
        self.v5 = "state" in names
        self.reset()

    def reset(self):
        self.state = np.zeros((2, 1, 128), np.float32)
        self.ctx = np.zeros((1, 64), np.float32)

    def prob(self, frame):
        x = np.concatenate([self.ctx, frame.reshape(1, -1).astype(np.float32)], axis=1)
        out, self.state = self.s.run(None, {"input": x, "state": self.state, "sr": np.array(STT_SR, np.int64)})
        self.ctx = x[:, -64:]
        return float(out.reshape(-1)[0])


class EnergyVAD:
    name = "energia"

    def __init__(self):
        self.noise = 1e-3

    def reset(self):
        pass

    def prob(self, frame):
        r = float(np.sqrt(np.mean(frame * frame)) + 1e-9)
        if r < self.noise * 2:
            self.noise = 0.95 * self.noise + 0.05 * r
        return 1.0 if r > max(self.noise * 4, 0.01) else 0.0


def make_vad():
    p = next((c for c in (os.path.join(SCRIPT_DIR, "silero_vad.onnx"), os.path.join(DIR_MODELS, "silero_vad.onnx"))
              if os.path.isfile(c)), None)
    if p is None:
        try:
            import silero_vad
            c = os.path.join(os.path.dirname(silero_vad.__file__), "data", "silero_vad.onnx")
            p = c if os.path.isfile(c) else None
        except Exception:
            pass
    if p:
        try:
            v = SileroOnnx(p)
            v.prob(np.zeros(VAD_FRAME, np.float32))
            v.reset()
            return v
        except Exception as e:
            log(f"silero onnx non disponibile: {e}")
    return EnergyVAD()


# rumore scambiato per parole: si scartano se arrivano da sole
SCARTA_DA_SOLE = {"grazie", "grazie mille", "mh", "eh", "ah", "oh", "uh", "hm", "mmm", "boh", "ok grazie a tutti",
                  "grazie a tutti", "ciao ciao", "amen"}


# parole solo inglesi (non quelle che esistono anche in italiano: "no", "come", "ok", "a", "in"...)
_INGLESI = set("""the you your yu two to too i i'm im it's its is are was were what that this with for of and but my me we they he
she him her them yeah yes yep yup hey hi hello thank thanks oh uh um hmm mm mhm do don't dont not so just get got go going gonna
know like right well all can will would there here where when how why who up out on off at be been have has had one three four
five six seven eight nine ten gift scary other hold good bad man see look let let's lets okay's sorry please wait stop yo bye
ya yah ye egg eggs idiot shit fuck oops wow cool nice sure maybe thing things stuff really very much more some any now then than people
""".split())


_BREVI_OK = {"no", "ok", "okay", "si", "sì", "grazie", "basta", "fatto", "ho fatto", "va bene", "apposto", "a posto",
             "certo", "esatto", "giusto", "perfetto", "vai", "dimmi", "ciao", "niente", "nient'altro"}


def _inglese(text):
    w = _words(text)
    return bool(w) and sum(1 for x in w if x in _INGLESI) >= max(1, (len(w) * 3 + 4) // 5)


# parole italiane che finiscono per consonante (le altre italiane finiscono per vocale)
_IT_CONSONANTE = set("""il un in con per non del al nel col sul dal gil bar tram sport film gas bus computer mail email
paypal ebay e-mail ok okay lunedi martedi mercoledi giovedi venerdi zoom whatsapp tablet internet ps cioe pero piu
gia perche poiche anziche ne se ce qui qua la li su tra fra da di a o e ed ad od sms tv dvd cd pc
dottor signor professor ingegner cavalier buon bel quel nessun ciascun qual mal fin son han van sol ver pur tal
alcun ognun qualcun nord sud est ovest euro gol record""".split())


def _parola_straniera(w):
    if w in _INGLESI:
        return True
    if re.search(r"[ykwj]|th|sh|ck|oo|ee|ea|ou(?!r)|[^aeiou\W\d]$", w) and w not in _IT_CONSONANTE:
        return True
    return False


_ELISE = {"l", "d", "c", "s", "m", "t", "v", "n", "dell", "nell", "sull", "dall", "all", "quell", "bell", "un", "po", "anch"}


def _straniera(text):
    """Vero se la frase non sembra italiana ("Are you a took your zone?").
    Le parole chiaramente inglesi contano 1, quelle che finiscono per consonante (nomi di ditte, "Amazon") mezza."""
    w = [x for x in _words(text) if not x.isdigit() and x not in _ELISE]
    if not w or has_wake(text):
        return False
    n = 0.0
    for x in w:
        if _parola_straniera(x):
            forte = x in _INGLESI or re.search(r"[ykwj]|th|sh|ck|oo|ee|ea", x)
            n += 1.0 if forte else 0.5
    return n * 10 >= len(w) * 4 and (n >= 2 or n >= len(w))


DIR_AUDIO = os.path.join(DIR_LOGS, "audio")


def salva_audio(audio, testo, nota=""):
    """Le ultime 60 frasi sentite restano in logs\\audio: servono per capire cosa non va col microfono."""
    try:
        import wave
        os.makedirs(DIR_AUDIO, exist_ok=True)
        nome = re.sub(r"[^\w ]+", "", testo or "")[:40].strip().replace(" ", "_") or "vuoto"
        f = os.path.join(DIR_AUDIO, time.strftime("%m%d_%H%M%S_") + (nota + "_" if nota else "") + nome + ".wav")
        x = (np.clip(np.asarray(audio, np.float32), -1, 1) * 32767).astype(np.int16)
        with wave.open(f, "wb") as w:
            w.setnchannels(1); w.setsampwidth(2); w.setframerate(STT_SR); w.writeframes(x.tobytes())
        vecchi = sorted(os.listdir(DIR_AUDIO))
        for v in vecchi[:-60]:
            os.remove(os.path.join(DIR_AUDIO, v))
    except Exception as e:
        log(f"salva audio: {e}")


# Parakeet a volte scrive l'italiano in cirillico ("Sparisci" -> "Спарищи", "Ghiotto" -> "Ийото"): si riporta in lettere nostre
_CIRILLICO = {"а": "a", "б": "b", "в": "v", "г": "g", "д": "d", "е": "e", "ё": "io", "ж": "g", "з": "s", "и": "i", "й": "i",
              "к": "c", "л": "l", "м": "m", "н": "n", "о": "o", "п": "p", "р": "r", "с": "s", "т": "t", "у": "u", "ф": "f",
              "х": "c", "ц": "z", "ч": "ci", "ш": "sc", "щ": "sci", "ъ": "", "ы": "i", "ь": "", "э": "e", "ю": "iu", "я": "ia",
              "і": "i", "ї": "i", "є": "e", "ґ": "g"}


def dal_cirillico(text):
    if not re.search(r"[\u0400-\u04ff]", text or ""):
        return text
    out = []
    for ch in text:
        t = _CIRILLICO.get(ch.lower())
        out.append(ch if t is None else (t.capitalize() if ch.isupper() else t))
    return "".join(out)


def _al_volume_giusto(a):
    """La voce lontana o detta piano arriva bassissima e il riconoscimento non scrive niente: solo allora si alza.
    (La voce normale non si tocca: alzarla rovina le parole corte, "Si'" diventa niente.)"""
    a = np.asarray(a, np.float32)
    if len(a) < 640:
        return a
    fr = a[:len(a) // 320 * 320].reshape(-1, 320)
    e = np.sqrt((fr ** 2).mean(1) + 1e-12)
    rms = float(np.sqrt(np.mean(np.sort(e)[int(len(e) * 0.7):] ** 2)))
    if rms > 0.01:
        return a
    g = min(0.03 / max(rms, 1e-6), 0.95 / max(float(np.max(np.abs(a))), 1e-6), 30.0)
    return np.clip(a * g, -1, 1).astype(np.float32) if g > 1.2 else a


_PREFISSO = []


def _prefisso():
    """"Allora," detto in italiano messo davanti alla frase: il riconoscimento resta in italiano
    (senza, le parole corte escono in polacco o in russo: "Okej", "Niet", "Ápila")."""
    if not _PREFISSO:
        try:
            x, sr = sf.read(os.path.join(SCRIPT_DIR, "prefisso_italiano.wav"), dtype="float32")
            _PREFISSO.append(np.concatenate([_al_volume_giusto(x), np.zeros(int(0.6 * STT_SR), np.float32)]))
        except Exception as e:
            log(f"prefisso italiano: {e}")
            _PREFISSO.append(None)
    return _PREFISSO[0]


def _pulisci(text):
    text = re.sub(r"\s+", " ", text or "").strip()
    text = dal_cirillico(text)
    text = re.sub(r"(?i)\b(?:sparishi|spanishi|sparish|spider shit|sparissci|spariscii|parisci)\b", "Sparisci", text)
    text = re.sub(r"(?i)^(?:okej|okey|okay)\b", "Ok", text)
    text = re.sub(r"(?i)^(?:niet|nyet)\b", "Niente", text)
    if re.fullmatch(r"(?:key|kei|okei|o key|o kei|o kay|kay)[.!?]?", text.lower()):
        text = "Ok."                 # "Ok" detto appena Ghiotto ha finito: l'inizio si perde e resta "Key"
    if re.fullmatch(r"(?:c|see|sea|si|she|sci|sii|siia|sie|se|vse|c c|si si|tři|tři|trzy)[.!?]?", text.lower()):
        text = "Sì."                 # "Sì" detto da solo esce spesso come "C." o "See."
    return text


_CON_TEMPI = {}


def _riconosci(asr, audio, dal=0.0):
    """Testo e sicurezza media (log-probabilita' dei pezzi di parola) dal secondo `dal` in poi."""
    m = _CON_TEMPI.get(id(asr))
    if m is None:
        m = _CON_TEMPI[id(asr)] = asr.with_timestamps()
    r = m.recognize(audio, sample_rate=STT_SR)
    pezzi = [(t, lp) for t, lp, ts in zip(r.tokens or [], r.logprobs or [], r.timestamps or []) if ts >= dal - 0.05]
    testo = "".join(t for t, _ in pezzi).strip() if dal > 0 else (r.text or "")
    sicuro = float(np.mean([lp for _, lp in pezzi])) if pezzi else -9.0
    return testo, sicuro


def trascrivi(asr, audio, anteprima=False):
    """Prima normale. Se il riconoscimento e' incerto (o la frase e' corta e senza nome) si riprova con "Allora,"
    davanti, che lo tiene in italiano, e si tiene la trascrizione di cui e' piu' sicuro."""
    a = _al_volume_giusto(audio)
    if anteprima:
        return _pulisci(asr.recognize(a, sample_rate=STT_SR))
    t, st = _riconosci(asr, a)
    t = _pulisci(t)
    dur = len(audio) / STT_SR
    pre = _prefisso()
    estranea = not t or _straniera(t) or bool(re.search(r"[^\x00-\u024f\u2018-\u201d\u2026]", t)) or bool(scarta(t, dur))
    if pre is None or not (estranea or st < -0.15 or (dur < 2.0 and not has_wake(t))):
        return t
    p, sp = _riconosci(asr, np.concatenate([pre, a]), dal=len(pre) / STT_SR)
    p = _pulisci(re.sub(r"(?i)^\s*allora\b", "", p).lstrip(" ,.;:!?"))
    if not re.search(r"\w", p):
        return t
    if sp > st or (estranea and not scarta(p, dur)) or (has_wake(p) and not has_wake(t)):
        log(f"riconoscimento con 'Allora' davanti: {t!r} ({st:.2f}) -> {p!r} ({sp:.2f})")
        return p
    return t


def scarta(text, dur):
    t = " ".join(_words(text))
    if not t:
        return "vuoto"
    # il riconoscimento "inventa" parole inglesi sul rumore ("Yeah.", "Yes.", "You"): da sole non valgono mai
    if re.fullmatch(r"(?:(?:oh|ah|uh|um|hmm|mhm|mm|yeah|yes|yep|yup|you|thank you|thanks|bye|okay yeah|oh yeah|uh huh|mm hmm|so|well|i|the|and|no no no)\s*)+", t):
        return "parola inglese inventata sul rumore"
    # il riconoscimento e' multilingue e sul rumore (o su parole dette male) "sente" frasi inglesi:
    # se la frase e' quasi tutta inglese e non contiene il nome, non e' il papa' che parla a Ghiotto
    w0 = t.split()
    if w0 and not has_wake(text):
        en = sum(1 for x in w0 if x in _INGLESI)
        if en >= max(1, (len(w0) * 3 + 4) // 5):
            return "frase inglese (rumore o parole capite male)"
    if _straniera(text) or re.search(r"[^\x00-\u024f\u2018-\u201d\u2026]", text):
        return "non sembra italiano (rumore, TV o parole capite male)"
    if t == "grazie a tutti":
        return "'grazie a tutti' (frase inventata sul rumore)"
    if t in SCARTA_DA_SOLE and dur < 0.6:
        return "suono breve"
    w = t.split()
    if len(w) >= 8 and len(set(w)) <= max(2, len(w) // 5):
        return "ripetizione"
    return None


_CORTE = {"io", "jo", "yo", "tu", "to", "ja", "i", "e", "eh", "ehi", "hey", "hi", "gli", "ei", "ii", "oh", "ah",
          "you", "je", "ya", "yu"}
_NOMI_SIMILI = ("ghiotto", "eghiotto", "ehighiotto", "eiotto", "iotto")
# parole italiane vere dette da sole: se il testo e' una di queste, il rilevatore del nome si e' sbagliato
# (banco di prova: "Buongiorno" faceva scattare il nome e diventava "Ehi Ghiotto")
_PAROLE_VERE = {"buongiorno", "buonasera", "buonanotte", "grazie", "prego", "ciao", "pronto", "basta", "allora", "niente",
                "scusa", "aspetta", "giorno", "dopo", "oggi", "domani", "bene", "certo", "sì", "si", "no", "ok", "okay",
                "dai", "boh", "eccomi", "arrivo", "salve", "perfetto", "esatto", "giusto", "fatto", "nulla", "vabbè"}


def inizio_da_nome(text):
    """Il rilevatore del nome da solo non basta: la frase deve anche cominciare con qualcosa che somiglia
    al nome ("Io, ...", "Eiotto ...") o essere di una parola sola. Mai per un insulto ("idiota").
    Provato sulle registrazioni del papa': 84 nomi su 94 presi, 1 falso su 114 frasi senza nome."""
    import difflib
    t = (text or "").lower()
    if re.search(r"idiot", t):
        return False
    parole = re.findall(r"[a-zàèéìòù']+", t)
    if len(parole) <= 1:
        return not parole or parole[0] not in _PAROLE_VERE
    if parole[0] in _CORTE:
        return True
    for n in (1, 2, 3):
        pezzo = "".join(parole[:n])
        if any(difflib.SequenceMatcher(None, pezzo, x).ratio() >= 0.5 for x in _NOMI_SIMILI):
            return True
    return False


def inizio_suono(frames, minimo):
    """Da quale frame tenere l'audio prima che il rilevatore di voce scatti: si torna indietro finche' il volume
    resta sopra il rumore di fondo (con piccole pause tra le sillabe), piu' un margine. Almeno gli ultimi `minimo`."""
    n = len(frames)
    if n <= minimo:
        return 0
    db = np.array([20 * np.log10(np.sqrt(np.mean(f.astype(np.float64) ** 2)) + 1e-9) for f in frames])
    fondo = np.percentile(db, 10)
    soglia = max(fondo + 9.0, db[-minimo:].max() - 35.0)
    inizio, buchi = n - minimo, 0
    for j in range(n - minimo - 1, -1, -1):
        if db[j] > soglia:
            inizio, buchi = j, 0
        else:
            buchi += 1
            if buchi > 8:               # piu' di ~0,25 s di silenzio: prima non e' la stessa frase
                break
    i = inizio
    return max(0, min(n - minimo, i - 4))    # ~0,13 s di margine prima del primo suono


_ECO_DUMP = os.environ.get("GHIOTTO_ECO_DUMP")   # solo per le prove: salva microfono prima/dopo


class Ascolta:
    START_THR = 0.5
    END_THR = 0.35
    START_FRAMES = 3
    MAX_UTT_S = 15.0
    MIN_FORTI_CORTE = 5        # "ok", "si'", "no" veri: 8-14 pezzi di voce sicura; il rumore 0-2
    MAX_ECO_S = 3.5            # frase sentita mentre Ghiotto parla: si chiude comunque dopo 3.5 s
    PREROLL_S = 0.30           # minimo tenuto prima del punto in cui il rilevatore di voce scatta
    PREROLL_MAX_S = 1.5        # ma scatta tardi (anche 1 s) con la voce bassa: si torna indietro fin dove inizia il suono
    MIN_SPEECH_S = 0.25
    COMMAND_TIMEOUT_S = 8.0
    FORSE_NOME_S = 7.0         # nome sentito ma poco sicuro: si ascolta senza nome per questi secondi
    UNMUTE_TAIL_S = 0.25
    PART_S = 0.7               # ogni quanto si manda il testo provvisorio (le parole compaiono mentre parla)
    PART_WAKE_MAX_S = 3.5      # senza "Ghiotto" il nome sta all'inizio: oltre non serve trascrivere le chiacchiere

    def __init__(self, intenti):
        self.intenti = intenti
        self.ok = False
        self.asr = None
        self.vad = None
        self.audio_q = queue.Queue(maxsize=3000)
        self.utt_q = queue.Queue()
        self.muted = False
        self.mute_until = 0.0
        self.mode = "wake"
        self.mode_lock = threading.Lock()
        self.command_deadline = None
        self.busy = threading.Event()
        self._in_speech = False
        self.gen = 0               # numero della frase in corso (la trascrizione anticipata vale solo per questa)
        self.stream = None
        self.mic_wanted = False
        self.last_mic_t = 0.0
        self.mic_since = 0.0
        self.dev_now = None
        self.muti = set()
        self.eco_gen = set()       # frasi sentite mentre Ghiotto parlava
        self._elencati = False
        self.peak_win = 0.0        # picco dal momento in cui il microfono e' aperto (per scoprire quelli muti)
        self.peak_rep = 0.0        # picco dall'ultimo rapporto nel log
        self.vad_rep = 0.0
        self.agc = 0.05            # inviluppo lento del volume, per alzare i microfoni troppo bassi
        self.muted_t = 0.0
        self.stop_ev = threading.Event()
        self.rtf = 0.1             # quanto ci mette a trascrivere (secondi di calcolo per secondo di voce)
        self.end_s = max(0.25, float(ARGS.fine_frase))
        self.spec_s = min(0.22, self.end_s * 0.5)
        # rilevatore del nome dal suono (allenato sulla voce del papa'): sente "Ehi Ghiotto" anche a bassa voce
        self.nome = None
        # cancellazione dell'eco: l'app manda il suono che esce dalle casse, qui si toglie dal microfono
        self.eco = None
        try:
            if SCRIPT_DIR not in sys.path:
                sys.path.insert(0, SCRIPT_DIR)
            import eco as _eco
            self.eco = _eco.Eco()
            from scipy.signal import resample_poly      # caricata subito: la prima frase non deve arrivare in ritardo
            self._ricampiona = resample_poly
            self.eco_file = os.path.join(DIR_DATI, "eco_stanza.npy")
            if self.eco.carica(self.eco_file):
                log("eco: stanza gia' imparata caricata")
        except Exception as e:
            log(f"eco: non disponibile ({e})")
        self.nome_gen = {}         # frase -> punto (in campioni) dove finisce il nome
        self.forti_gen = {}             # frase -> pezzi da 32 ms con voce sicura (VAD >= 0.8): il rumore ne ha 0-2
        self.nome_attesa = None         # nome sentito senza frase: quando (si ricontrolla dopo 0,3 s)
        self.fine_gen = (0, 0.0)   # ultima frase finita e quando
        self.sensibile_fino = 0.0  # dopo il nome sentito piano: si ascolta anche la voce bassa
        self.wake_t = 0.0          # quando e' arrivato l'ultimo "Ghiotto" all'app

    def load(self):
        t0 = time.time()
        try:
            self.vad = make_vad()
            log(f"VAD: {self.vad.name}")
            d = os.path.join(DIR_MODELS, "parakeet")
            scarica(PARAKEET_REPO, PARAKEET_FILES, d, "stt")
            import onnx_asr
            import onnxruntime as ort
            so = ort.SessionOptions()
            so.intra_op_num_threads = N_THREADS
            so.inter_op_num_threads = 1
            so.log_severity_level = 3
            self.asr = onnx_asr.load_model("nemo-parakeet-tdt-0.6b-v3", d, quantization="int8", sess_options=so,
                                           providers=["CPUExecutionProvider"])
            self.asr.recognize(np.zeros(STT_SR // 2, np.float32), sample_rate=STT_SR)   # riscalda
            self.ok = True
            vecchio = os.path.join(DIR_MODELS, "italiano")     # il secondo riconoscimento non serve piu': libera 130 MB
            if os.path.isdir(vecchio):
                shutil.rmtree(vecchio, ignore_errors=True)
            self._carica_nome()
            log(f"ascolto pronto (Parakeet v3 int8, {N_THREADS} thread, VAD {self.vad.name}) in {time.time() - t0:.1f}s",
                to_app=True)
        except Exception as e:
            log(traceback.format_exc())
            error(f"riconoscimento vocale non disponibile: {e}")

    def _carica_nome(self):
        """nome_modello.npz c'e' solo dopo l'allenamento sulle registrazioni: senza, si usa solo il testo."""
        if not os.path.isfile(os.path.join(SCRIPT_DIR, "nome_modello.npz")):
            log("rilevatore del nome: non ancora allenato (si riconosce il nome dal testo)")
            return
        try:
            sys.path.insert(0, SCRIPT_DIR)
            import rileva_nome
            self.nome = rileva_nome.RilevaNome(SCRIPT_DIR)
            self.nome.aggiungi(np.zeros(rileva_nome.CAMPIONI_MEL, np.float32))    # riscalda
            log(f"rilevatore del nome pronto (soglia {self.nome.rete.soglia:.2f})", to_app=True)
        except Exception as e:
            self.nome = None
            log(f"rilevatore del nome non disponibile: {e}")

    def _nome_sentito(self, pos):
        """Il rilevatore ha sentito il nome. pos = punto della frase in corso (None se non c'e' una frase)."""
        log(f"rilevatore: nome sentito (p={self.nome.ultimo:.2f}, frase {self.gen}, punto {pos})")
        if pos is not None:
            self.nome_gen.setdefault(self.gen, pos)     # conta la prima volta: dopo c'e' il comando
            return
        g, t = self.fine_gen
        if time.monotonic() - self.wake_t < 2.5:
            return                         # gia' svegliato da quella frase
        if time.monotonic() - t < 0.6:
            self.nome_gen.setdefault(g, -1)   # frase appena finita (era solo il nome): ci pensa la consegna
            return
        # nessuna frase: detto cosi' piano che il rilevatore di voce non l'ha preso. Si sveglia lo stesso,
        # ma solo se il rilevatore e' sicurissimo: si ricontrolla tra 0,3 s (_nome_da_solo)
        if self.nome_attesa is None:
            self.nome_attesa = time.monotonic()

    def _nome_da_solo(self):
        """0,3 s dopo un nome sentito senza frase: sveglia solo se il rilevatore e' sicurissimo."""
        if self.nome_attesa is None or time.monotonic() - self.nome_attesa < 0.3:
            return
        self.nome_attesa = None
        if self._in_speech or time.monotonic() - self.wake_t < 2.5:
            return                         # nel frattempo e' partita una frase: ci pensa la consegna
        if not self.nome.forte():
            # forse era "Ghiotto" detto in fretta (2 conferme invece di 4): non si sveglia, ma per qualche
            # secondo ascolta senza il nome. L'app tiene solo una richiesta vera (mai "ok", "grazie", rumori).
            log(f"rilevatore: forse il nome ({['%.2f' % p for p in self.nome.storia[-6:]]}): ascolto qualche secondo")
            self.sensibile_fino = time.monotonic() + self.FORSE_NOME_S
            with self.mode_lock:
                if self.mode == "wake":
                    self.mode = "command"
                    self.command_deadline = time.monotonic() + self.FORSE_NOME_S
            emit({"ev": "forse_nome"})
            return
        log("rilevatore: nome sentito senza frase (detto piano): mi sveglio")
        self.sensibile_fino = time.monotonic() + self.COMMAND_TIMEOUT_S
        with self.mode_lock:
            self.mode = "command"
            self.command_deadline = time.monotonic() + self.COMMAND_TIMEOUT_S
        self.wake_t = time.monotonic()
        emit({"ev": "heard", "text": "Ehi Ghiotto.", "wake": True, "stt_s": 0.0, "nome": "suono"})

    # --- controllo -----------------------------------------------------------
    def set_mute(self, on):
        if on:
            self.muted = True
        else:
            self.muted = False
            self.mute_until = time.monotonic() + self.UNMUTE_TAIL_S
            with self.mode_lock:
                if self.mode == "command":
                    self.command_deadline = time.monotonic() + self.COMMAND_TIMEOUT_S

    # --- eco: cio' che Ghiotto sta suonando dalle casse ---------------------------
    def eco_inizio(self):
        if self.eco is not None:
            self.eco.inizia()

    def eco_campioni(self, b64, sr):
        if self.eco is None:
            return
        import base64
        x = np.frombuffer(base64.b64decode(b64), dtype=np.int16).astype(np.float32) / 32768.0
        if sr != STT_SR and len(x):
            g = np.gcd(int(sr), STT_SR)
            x = self._ricampiona(x, STT_SR // g, int(sr) // g).astype(np.float32)
        self.eco.aggiungi(x)

    def eco_fine(self):
        if self.eco is not None and self.eco.attivo:
            self.eco.ferma()
            self.eco.salva(self.eco_file)
        if _ECO_DUMP and getattr(self, "_eco_dump", None):
            import soundfile as _sf
            d, self._eco_dump = self._eco_dump, []
            n = len([f for f in os.listdir(_ECO_DUMP) if f.endswith(".wav")])
            _sf.write(os.path.join(_ECO_DUMP, f"{n:03d}.wav"),
                      np.stack([np.concatenate([t[i] for t in d]) for i in range(3)], 1), STT_SR)

    _eco_dump = []

    def set_mode(self, mode):
        with self.mode_lock:
            # "conversa": mentre e' aperto il calendario grande ascolta tutto, senza "Ghiotto" e senza scadenza
            self.mode = mode if mode in ("command", "conversa") else "wake"
            self.command_deadline = (time.monotonic() + self.COMMAND_TIMEOUT_S) if self.mode == "command" else None
        log(f"modalita' ascolto: {self.mode}")

    def _deaf(self):
        return self.muted or time.monotonic() < self.mute_until

    # --- microfono -----------------------------------------------------------
    # dispositivi che non sono un microfono vero
    NON_MIC = ("missaggio stereo", "stereo mix", "cable output", "what u hear", "wave out", "loopback",
               "mappatore suoni microsoft", "microsoft sound mapper", "driver primario", "primary sound")

    def _candidati(self, sd):
        """Microfoni da provare, in ordine: quello scelto, quello predefinito, poi gli altri (MME prima)."""
        dev = ARGS.input_device
        if dev is not None:
            return [int(dev) if str(dev).isdigit() else dev]
        out = [None]
        try:
            apis = sd.query_hostapis()
            devs = sd.query_devices()
            # microfono scelto con PROVA_MICROFONO (file microfono.txt): si prova per primo
            scelto = os.path.join(BASE, "microfono.txt")
            if os.path.isfile(scelto):
                nome = open(scelto, encoding="utf-8").read().strip().lower()
                pref = [i for i, d in enumerate(devs) if d["max_input_channels"] > 0 and d["name"].lower() == nome]
                if pref:
                    log(f"microfono scelto con la prova: {nome}")
                    out = [pref[0], None]
            def prio(i):
                api = apis[devs[i]["hostapi"]]["name"].lower()
                return 0 if "mme" in api else 1 if "directsound" in api else 2 if "wasapi" in api else 3
            ids = [i for i, d in enumerate(devs) if d["max_input_channels"] > 0
                   and not any(k in d["name"].lower() for k in self.NON_MIC)]
            out += sorted(ids, key=prio)
        except Exception as e:
            log(f"elenco microfoni: {e}")
        return out

    def _elenca(self, sd):
        try:
            apis = sd.query_hostapis()
            for i, d in enumerate(sd.query_devices()):
                if d["max_input_channels"] > 0:
                    log(f"  ingresso {i}: {d['name']} [{apis[d['hostapi']]['name']}] {int(d['default_samplerate'])} Hz")
            log(f"  predefinito: {sd.default.device}")
        except Exception as e:
            log(f"elenco microfoni: {e}")

    def _apri(self, sd, dev):
        """Apre il dispositivo a 16 kHz; se non lo accetta, alla sua frequenza e ricampiona qui."""
        def cb_fatto(rate):
            ratio = STT_SR / float(rate)
            def cb(indata, frames, t, status):
                self.last_mic_t = time.monotonic()
                x = indata[:, 0].astype(np.float32)
                if ratio != 1.0:
                    n = max(1, int(round(len(x) * ratio)))
                    x = np.interp(np.arange(n) / ratio, np.arange(len(x)), x).astype(np.float32)
                pk = float(np.max(np.abs(x))) if len(x) else 0.0
                self.peak_win = max(self.peak_win, pk)
                self.peak_rep = max(self.peak_rep, pk)
                try:
                    self.audio_q.put_nowait(x)
                except queue.Full:
                    pass
            return cb
        try:
            st = sd.InputStream(samplerate=STT_SR, channels=1, dtype="float32", blocksize=VAD_FRAME,
                                device=dev, callback=cb_fatto(STT_SR))
        except Exception:
            info = sd.query_devices(dev, "input")
            rate = int(info["default_samplerate"])
            st = sd.InputStream(samplerate=rate, channels=1, dtype="float32",
                                blocksize=int(VAD_FRAME * rate / STT_SR), device=dev, callback=cb_fatto(rate))
        st.start()
        return st

    def start_mic(self, quiet=False, salta=None):
        try:
            import sounddevice as sd
        except Exception as e:
            error(f"microfono non disponibile (sounddevice): {e}")
            return False
        if not self._elencati:
            self._elencati = True
            self._elenca(sd)
        cands = self._candidati(sd)
        if salta is not None:
            self.muti.add(salta)            # dava solo silenzio: si provano prima gli altri
        def indice(d):
            try:
                return int(sd.default.device[0]) if d is None else d
            except Exception:
                return d
        buoni = [d for d in cands if indice(d) not in self.muti]
        if not buoni:                       # tutti muti: si ricomincia dal predefinito
            self.muti.clear()
            buoni = cands
        cands = buoni
        for attempt in range(2):
            for dev in cands:
                try:
                    self.stream = self._apri(sd, dev)
                    self.dev_now = self.stream.device
                    self.mic_wanted = True
                    self.last_mic_t = time.monotonic()
                    self.mic_since = time.monotonic()
                    self.peak_win = 0.0
                    try:
                        name = sd.query_devices(self.stream.device, "input")["name"]
                    except Exception:
                        name = str(self.stream.device)
                    log(f"microfono aperto: {name} (dispositivo {self.stream.device})", to_app=True)
                    return True
                except Exception as e:
                    log(f"apertura microfono {dev} fallita: {e}")
            time.sleep(1.0)
        (log if quiet else error)("impossibile aprire il microfono")
        return False

    def _chiudi_mic(self):
        try:
            if self.stream is not None:
                self.stream.abort()
                self.stream.close()
        except Exception:
            pass
        self.stream = None

    def inject_wav(self, path, tempo_reale=False):
        """Debug e simulatore: l'audio di un file entra come dal microfono (tempo_reale: alla stessa velocita')."""
        try:
            x = load_wav_mono(path, STT_SR)
        except Exception as e:
            error(f"inject_wav: {e}")
            return
        if not tempo_reale:
            x = np.concatenate([np.zeros(int(0.3 * STT_SR), np.float32), x, np.zeros(int(1.0 * STT_SR), np.float32)])
            for i in range(len(x) // VAD_FRAME):
                self.audio_q.put(x[i * VAD_FRAME:(i + 1) * VAD_FRAME])
            return

        def manda():
            t0 = time.monotonic()
            for i in range(len(x) // VAD_FRAME):
                attesa = t0 + i * FRAME_S - time.monotonic()
                if attesa > 0:
                    time.sleep(attesa)
                self.audio_q.put(x[i * VAD_FRAME:(i + 1) * VAD_FRAME])
                self.last_mic_t = time.monotonic()
            emit({"ev": "inject_done"})
        threading.Thread(target=manda, daemon=True).start()

    def start(self, mic=True):
        threading.Thread(target=self._segmenter, name="vad", daemon=True).start()
        threading.Thread(target=self._transcriber, name="asr", daemon=True).start()
        threading.Thread(target=self._timeouts, name="timeout", daemon=True).start()
        if mic:
            self.start_mic()

    # --- segmentazione con trascrizione anticipata ---------------------------
    def _segmenter(self):
        pre, utt = [], []
        pre_n = int(self.PREROLL_MAX_S / FRAME_S)
        voiced_run = silence_run = speech_frames = 0
        end_frames = max(2, int(round(self.end_s / FRAME_S)))
        spec_frames = max(1, int(round(self.spec_s / FRAME_S)))
        max_frames = int(self.MAX_UTT_S / FRAME_S)
        buf = np.zeros(0, np.float32)
        spec_sent = False
        part_at = 0
        while not self.stop_ev.is_set():
            try:
                chunk = self.audio_q.get(timeout=0.5)
            except queue.Empty:
                continue
            # mentre Ghiotto parla NON si diventa sordi: si ascolta lo stesso, ma la frase e' marcata "eco"
            # (l'app scarta le parole che sono di Ghiotto e si ferma solo per "si'" / "si' cancella")
            if self._deaf() and self._in_speech:
                self.eco_gen.add(self.gen)
            buf = np.concatenate([buf, chunk.astype(np.float32)])
            while len(buf) >= VAD_FRAME:
                frame, buf = buf[:VAD_FRAME], buf[VAD_FRAME:]
                if self.eco is not None and self.eco.attivo:
                    try:
                        grezzo = frame
                        frame = self.eco.pulisci(frame)
                        if _ECO_DUMP:
                            self._eco_dump.append((grezzo, frame, self.eco.ultimo_rif.astype(np.float32)))
                    except Exception as e:
                        log(f"eco: errore ({e}), spenta")
                        self.eco = None
                # l'amplificazione serve SOLO al rilevatore di voce; al riconoscimento va l'audio originale
                # (Parakeet regola il volume da se', e l'audio amplificato porta rumore e distorsione)
                p = self.vad.prob(self._alza(frame))
                self.vad_rep = max(self.vad_rep, p)
                sensibile = time.monotonic() < self.sensibile_fino
                start_thr = 0.3 if sensibile else self.START_THR
                end_thr = 0.2 if sensibile else self.END_THR
                if self.nome is not None and not self._deaf():
                    try:
                        if self.nome.aggiungi(frame) and self.mode == "wake":
                            self._nome_sentito(len(utt) * VAD_FRAME if self._in_speech else None)
                        self._nome_da_solo()
                    except Exception as e:
                        log(f"rilevatore del nome: {e}")
                        self.nome = None
                if not self._in_speech:
                    pre.append(frame)
                    if len(pre) > pre_n:
                        pre.pop(0)
                    voiced_run = voiced_run + 1 if p >= start_thr else 0
                    if voiced_run >= self.START_FRAMES:
                        self._in_speech = True
                        self.gen += 1
                        self.busy.set()
                        utt, pre = pre[inizio_suono(pre, int(self.PREROLL_S / FRAME_S)):], []
                        self.forti_gen[self.gen] = 1 if p >= 0.8 else 0
                        silence_run, speech_frames, spec_sent = 0, voiced_run, False
                        part_at = len(utt)
                        if self._deaf():
                            self.eco_gen.add(self.gen)
                        else:
                            emit({"ev": "speech_start"})
                    continue
                utt.append(frame)
                if p >= 0.8:
                    self.forti_gen[self.gen] = self.forti_gen.get(self.gen, 0) + 1
                if p < end_thr:
                    silence_run += 1
                else:
                    if spec_sent:           # ha ripreso a parlare: la trascrizione anticipata non vale piu'
                        eco_prima = self.gen in self.eco_gen
                        self.gen += 1
                        if eco_prima:       # dentro c'e' la voce di Ghiotto: resta "eco" (prima si perdeva qui)
                            self.eco_gen.add(self.gen)
                        self.forti_gen[self.gen] = self.forti_gen.pop(self.gen - 1, 0)
                        if self.gen - 1 in self.nome_gen:   # anche il nome sentito resta
                            self.nome_gen[self.gen] = self.nome_gen.pop(self.gen - 1)
                        spec_sent = False
                    silence_run = 0
                    speech_frames += 1
                enough = speech_frames * FRAME_S >= self.MIN_SPEECH_S

                def audio_now():
                    a = np.concatenate(utt)
                    keep = len(a) - silence_run * VAD_FRAME + int(0.15 * STT_SR)
                    return a[:max(0, min(len(a), keep))]

                # testo provvisorio mentre parla: solo se il trascrittore e' libero (non deve mai rallentare quello finale)
                if (silence_run == 0 and not self._deaf() and self.gen not in self.eco_gen
                        and len(utt) - part_at >= int(self.PART_S / FRAME_S) and self.utt_q.empty()
                        and len(utt) * FRAME_S >= 1.2           # meno di cosi' escono parole a caso
                        and len(utt) * FRAME_S <= 8.0
                        and self.rtf < 0.12                     # computer lento: niente anteprima, prima di tutto il risultato
                        and (self.mode != "wake" or len(utt) * FRAME_S <= self.PART_WAKE_MAX_S)):
                    part_at = len(utt)
                    self.utt_q.put(("partial", self.gen, np.concatenate(utt), time.monotonic()))
                if silence_run == spec_frames and enough and not spec_sent:
                    spec_sent = True
                    self.utt_q.put(("spec", self.gen, audio_now(), time.monotonic()))
                # mentre Ghiotto parla la sua voce non lascia mai silenzio: la frase si chiude ogni pochi secondi,
                # cosi' "fermati" o "stop" arrivano subito e non dopo 15 secondi
                lunga_eco = self.gen in self.eco_gen and len(utt) * FRAME_S >= self.MAX_ECO_S
                if silence_run >= end_frames or len(utt) >= max_frames or lunga_eco:
                    self._in_speech = False
                    self.fine_gen = (self.gen, time.monotonic())
                    if enough:
                        self.utt_q.put(("final", self.gen, None if spec_sent else audio_now(), time.monotonic()))
                    else:
                        log("suono troppo corto, ignorato")
                        if self.utt_q.empty():
                            self.busy.clear()
                    # gli ultimi pezzi "di silenzio" restano come inizio possibile della frase dopo: se il papa'
                    # comincia a parlare proprio li' (subito dopo la voce di Ghiotto) l'inizio non si perde
                    # (banco di prova: "Ok" detto appena finito "Ti serve altro?" arrivava come "Key")
                    pre = (utt[-silence_run:] if silence_run else [])[-pre_n:]
                    utt, voiced_run, silence_run, speech_frames, spec_sent = [], 0, 0, 0, False

    def _alza(self, frame):
        """Microfoni dei portatili spesso troppo bassi: alza il volume fino a 20 dB (piano, senza scatti)."""
        pk = float(np.max(np.abs(frame))) if len(frame) else 0.0
        if pk > self.agc:
            self.agc = 0.6 * self.agc + 0.4 * pk
        else:
            self.agc = max(0.004, self.agc * 0.9995)
        g = min(5.0, max(1.0, 0.3 / self.agc))   # voce lontana: il rilevatore la sente lo stesso
        if g > 1.01:
            frame = np.clip(frame * g, -1.0, 1.0)
        return frame

    def _transcriber(self):
        results = {}
        while not self.stop_ev.is_set():
            try:
                kind, gen, audio, t_put = self.utt_q.get(timeout=0.5)
            except queue.Empty:
                continue
            try:
                if kind == "partial":
                    if gen != self.gen or not self._in_speech or not self.utt_q.empty():
                        continue          # gia' finita o c'e' lavoro piu' importante
                    text = self._recognize(audio, anteprima=True)[0]
                    if text and gen == self.gen and self._in_speech and gen not in self.eco_gen and not scarta(text, 9.9):
                        if self.mode != "wake" or has_wake(text):
                            emit({"ev": "partial", "text": con_nome_giusto(text) if has_wake(text) else text,
                                  "wake": has_wake(text)})
                    continue
                if kind == "spec":
                    if gen != self.gen:
                        continue          # superata: ha ripreso a parlare
                    results = {gen: self._recognize(audio)}
                    continue
                r = results.pop(gen, None) if audio is None else None
                if r is None:
                    if audio is None:
                        log("anticipata persa, frase scartata")
                        continue
                    r = self._recognize(audio)
                eco = gen in self.eco_gen
                self.eco_gen.discard(gen)
                self._deliver(r, t_put, eco, gen)
            except Exception as e:
                log(traceback.format_exc())
                error(f"trascrizione fallita: {e}")
            finally:
                if self.utt_q.empty() and not self._in_speech:
                    self.busy.clear()

    def _recognize(self, audio, anteprima=False):
        t0 = time.time()
        grezzo = audio
        text = trascrivi(self.asr, audio, anteprima) if self.ok else ""
        dt, dur = time.time() - t0, len(audio) / STT_SR
        if dur > 0.8:
            self.rtf = 0.7 * self.rtf + 0.3 * (dt / dur)
        return text, dt, dur, grezzo

    def _col_nome(self, gen, text, audio, t_end):
        """Se il rilevatore ha sentito il nome ma il testo non lo contiene (detto piano, storpiato):
        si trascrive solo quello che viene DOPO il nome, cosi' il comando esce pulito."""
        if self.nome is None or has_wake(text):
            return text, False
        if gen not in self.nome_gen and self.mode == "wake":
            # il nome si riconosce 0,1-0,3 s dopo che e' finito: si aspetta un attimo (solo per le frasi senza nome)
            fino = t_end + 0.6
            while time.monotonic() < fino and gen not in self.nome_gen:
                time.sleep(0.03)
        pos = self.nome_gen.pop(gen, None)
        if pos is None:
            return text, False
        if not inizio_da_nome(text):
            log(f"rilevatore: nome sentito ma la frase non comincia come un nome ({text!r}): non mi sveglio")
            return text, False
        resto = ""
        # "tu sparisci", "Eggò che giorno è oggi": la prima parola e' il nome sentito male, il resto e' gia' giusto
        # (ritrascrivere dal punto del nome taglia a volte dentro la parola: "tu sparisci" -> "Arisci")
        parole = (text or "").split()
        primo = re.sub(r"[^\wàèéìòù']", "", parole[0].lower()) if parole else ""
        if len(parole) >= 2 and (primo in _CORTE or any(difflib.SequenceMatcher(None, primo, x).ratio() >= 0.6 for x in _NOMI_SIMILI)):
            resto = " ".join(parole[1:]).strip(" ,.")
            resto = resto[:1].upper() + resto[1:]
            log(f"nome sentito dal rilevatore; testo {text!r} -> comando {resto!r} (dal testo)")
            return "Ehi Ghiotto, " + resto, True
        if pos >= 0 and audio is not None and len(audio) - pos > 0.4 * STT_SR:
            # si trascrive TUTTA la frase (le parole si capiscono meglio col contesto) e si tengono solo
            # quelle dette dopo il nome
            a = _al_volume_giusto(audio)
            pre = _prefisso()
            if pre is None:
                pre = np.zeros(0, np.float32)
            dal = len(pre) / STT_SR + pos / STT_SR - 0.2
            resto, _ = _riconosci(self.asr, np.concatenate([pre, a]), dal=dal)
            resto = _pulisci(resto)
            log(f"dopo il nome ({pos / STT_SR:.2f}s su {len(audio) / STT_SR:.2f}s): {resto!r}")
            if scarta(resto, (len(audio) - pos) / STT_SR) or senza_nome(resto).strip(" .,!?") == "":
                resto = ""
            else:
                resto = senza_nome(resto).strip(" ,")
                # la coda del nome presa per una parola ("tu", "to", "otto")
                resto = re.sub(r"(?i)^(?:tu|to|t[oò]|otto|tto|o|ò|ó)(?=\W|$)[ ,.]*", "", resto).strip()
                resto = resto[:1].upper() + resto[1:] if resto else ""
        log(f"nome sentito dal rilevatore; testo {text!r} -> comando {resto!r}")
        return ("Ehi Ghiotto, " + resto) if resto else "Ehi Ghiotto.", True

    def _deliver(self, r, t_end, eco=False, gen=None):
        text, dt, dur, audio = r
        latency = time.monotonic() - t_end
        sentito_nome = False
        if not eco and gen is not None:
            text, sentito_nome = self._col_nome(gen, text, audio, t_end)
        why = "" if sentito_nome else scarta(text, dur)
        forti = self.forti_gen.pop(gen, None) if gen is not None else None
        for g in [g for g in self.forti_gen if gen is not None and g < gen - 5]:
            self.forti_gen.pop(g, None)
        if not why and not sentito_nome and forti is not None and forti < self.MIN_FORTI_CORTE \
                and not has_wake(text) and len(_words(text)) <= 3:
            # "Ok." inventato sul rumore della ventola: una parola vera detta a Ghiotto ha 8-14 pezzi di voce sicura
            why = f"parola corta senza voce chiara (rumore? {forti} pezzi sicuri)"
        log(f"STT {dt * 1000:.0f} ms per {dur:.1f}s (velocita' {self.rtf:.2f}{', anteprima spenta' if self.rtf >= 0.12 else ''}) (pronto {max(0.0, latency) * 1000:.0f} ms dopo la fine): {text!r}"
            + (" [mentre Ghiotto parlava]" if eco else "") + (f" -> scartato: {why}" if why else ""))
        if not eco:
            salva_audio(audio, text, "scartato" if why else "")
        if why:
            return
        if eco:
            # decide l'app (sa cosa sta dicendo Ghiotto): niente cambio di modo
            emit({"ev": "heard", "text": text, "wake": has_wake(text), "eco": True, "stt_s": round(dt, 3)})
            return
        for g in [g for g in self.nome_gen if g < self.gen - 5]:
            self.nome_gen.pop(g, None)
        # pochi comandi valgono anche senza il nome: non li dice la TV e il papa' se lo aspetta
        da_solo = bool(_COMANDO_DA_SOLO.match(text or ""))
        if da_solo:
            log("comando che vale anche senza 'Ghiotto'")
        wake = has_wake(text) or sentito_nome or da_solo
        if wake:
            text = con_nome_giusto(text)
            self.wake_t = time.monotonic()
        with self.mode_lock:
            mode = self.mode
            if mode == "command":
                self.mode = "wake"
                self.command_deadline = None
        if mode in ("command", "conversa") or wake:
            k, p = self.intenti.classify(text)
            emit({"ev": "heard", "text": text, "wake": wake, "stt_s": round(dt, 3), "intent": k, "p": p})
        else:
            log("ignorato (manca 'Ghiotto')")

    def _timeouts(self):
        while not self.stop_ev.wait(0.25):
            now = time.monotonic()
            if self.mic_wanted and now - self.last_mic_t > 5.0:
                log("microfono muto da 5 s: lo riapro", to_app=True)
                self._chiudi_mic()
                self.last_mic_t = now + 10.0
                threading.Thread(target=self.start_mic, kwargs={"quiet": True}, daemon=True).start()
            elif (self.mic_wanted and self.stream is not None and ARGS.input_device is None
                  and now - self.mic_since > 8.0 and self.peak_win < 10 ** (-85 / 20)):
                # silenzio digitale assoluto: questo dispositivo non e' un microfono che funziona, prova il prossimo
                log(f"il microfono {self.dev_now} da' solo silenzio assoluto: provo il prossimo", to_app=True)
                vecchio = self.dev_now
                self._chiudi_mic()
                self.last_mic_t = now + 10.0
                self.mic_since = now + 10.0
                threading.Thread(target=self.start_mic, kwargs={"quiet": True, "salta": vecchio},
                                 daemon=True).start()
            if self.muted:
                if not self.muted_t:
                    self.muted_t = now
                elif now - self.muted_t > 60.0:          # sicurezza: mai sordo per sempre
                    log("muto da 60 s: riattivo l'ascolto")
                    self.set_mute(False)
            else:
                self.muted_t = 0.0
            if now - getattr(self, "_rep_t", 0.0) > 20.0:
                self._rep_t = now
                if self.mic_wanted:
                    db = 20 * np.log10(self.peak_rep + 1e-9)
                    log(f"livello microfono: picco {db:.0f} dB, voce max {self.vad_rep:.2f}, "
                        f"amplificazione (solo rilevatore) x{min(3.0, max(1.0, 0.3 / self.agc)):.1f}, modo {self.mode}"
                        + (", MUTO" if self._deaf() else ""))
                self.peak_rep = 0.0
                self.vad_rep = 0.0
            fire = False
            with self.mode_lock:
                if self.mode == "command" and self.command_deadline is not None:
                    if self.busy.is_set() or self._deaf():
                        self.command_deadline = max(self.command_deadline, time.monotonic() + 1.0)
                    elif time.monotonic() >= self.command_deadline:
                        self.mode, self.command_deadline, fire = "wake", None, True
            if fire:
                emit({"ev": "mode", "mode": "wake", "reason": "timeout"})

    def stop(self):
        self.stop_ev.set()
        try:
            if self.stream is not None:
                self.stream.stop()
                self.stream.close()
        except Exception:
            pass


# ---------------------------------------------------------------------------
# Main
# ---------------------------------------------------------------------------
def main():
    ruolo = ARGS.ruolo
    parla = Parla() if ruolo in ("parla", "tutto") else None
    intenti = Intenti()
    senso = Senso()
    ascolta = Ascolta(intenti) if ruolo in ("ascolta", "tutto") else None

    def loader():
        if parla:
            parla.load()
            if ruolo == "parla":
                emit({"ev": "ready", "tts": parla.ok, "stt": False})
        if ascolta:
            intenti.load()
            senso.load()
            ascolta.load()
            ascolta.start(mic=not ARGS.no_mic)
            emit({"ev": "ready", "tts": bool(parla and parla.ok), "stt": ascolta.ok, "intent": intenti.ok})

    threading.Thread(target=loader, name="loader", daemon=True).start()

    for raw in iter(_cmd_in.readline, b""):
        try:
            line = raw.decode("utf-8-sig", errors="replace").strip()
        except Exception:
            continue
        if not line:
            continue
        try:
            msg = json.loads(line)
            cmd = msg.get("cmd")
        except Exception:
            # (senza la riga: e' un comando dell'app e puo' portare una frase scritta nella barra)
            error(f"JSON non valido ({len(line)} caratteri)")
            continue
        try:
            if cmd == "say" and parla:
                sid, text = str(msg.get("id", "")), msg.get("text", "")
                threading.Thread(target=parla.say, args=(sid, text), daemon=True).start()
            elif cmd == "prepare" and parla:
                parla.prepare(msg.get("texts") or [])
            elif cmd == "classify":
                k, p = intenti.classify(msg.get("text", ""))
                emit({"ev": "intent", "id": str(msg.get("id", "")), "intent": k, "p": p})
            elif cmd == "senso" and ascolta:
                # in un thread: la domanda non aspetta il microfono e viceversa
                def _risp(m=msg):
                    try:
                        t = time.time()
                        voci = senso.cerca(m.get("text", ""))
                        emit({"ev": "senso", "id": str(m.get("id", "")), "voci": voci, "ms": int((time.time() - t) * 1000)})
                    except Exception as e:
                        log("senso: " + traccia_senza_testo(e))
                threading.Thread(target=_risp, daemon=True).start()
            elif cmd == "senso_elenco" and ascolta:
                senso.elenco(msg.get("file", ""))
            elif cmd == "mute" and ascolta:
                ascolta.set_mute(bool(msg.get("on", False)))
            elif cmd == "eco_inizio" and ascolta:
                ascolta.eco_inizio()
            elif cmd == "eco" and ascolta:
                ascolta.eco_campioni(msg.get("pcm", ""), int(msg.get("sr", 24000)))
            elif cmd == "eco_fine" and ascolta:
                ascolta.eco_fine()
            elif cmd == "listen" and ascolta:
                ascolta.set_mode(msg.get("mode", "wake"))
            elif cmd == "inject_wav" and ascolta:
                ascolta.inject_wav(msg.get("path", ""), bool(msg.get("tempo_reale", False)))
            elif cmd == "quit":
                break
            elif cmd in ("say", "prepare", "mute", "listen", "inject_wav", "eco_inizio", "eco", "eco_fine", "senso", "senso_elenco"):
                pass   # comando per l'altro processo
            else:
                error(f"comando sconosciuto: {cmd}")
        except Exception as e:
            if cmd in ("say", "prepare", "classify", "senso"):      # portano una frase: dell'errore mai il messaggio
                log(traccia_senza_testo(e))
                error(f"errore nel comando {cmd}: {errore_senza_testo(e)}")
            else:
                log(traceback.format_exc())
                error(f"errore nel comando {cmd}: {e}")
    log("uscita")
    if ascolta:
        ascolta.stop()
    try:
        _logf.flush()
    except Exception:
        pass
    os._exit(0)


if __name__ == "__main__":
    main()
