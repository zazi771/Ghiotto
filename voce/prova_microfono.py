"""Prova del microfono per Ghiotto: prova ogni microfono, dice quale sente meglio e lo fa usare a Ghiotto.
Uso: python prova_microfono.py --base D:\\Ghiotto"""
import argparse, os, sys, time
import numpy as np

ap = argparse.ArgumentParser()
ap.add_argument("--base", required=True)
ap.add_argument("--secondi", type=float, default=4.0)
a = ap.parse_args()
SR = 16000
QUI = os.path.dirname(os.path.abspath(__file__))
os.makedirs(os.path.join(a.base, "logs"), exist_ok=True)
REP = os.path.join(a.base, "logs", "prova_microfono.txt")
righe = []


def scrivi(t=""):
    print(t, flush=True)
    righe.append(t)


def salva():
    with open(REP, "w", encoding="utf-8") as f:
        f.write("\n".join(righe) + "\n")


NON_MIC = ("missaggio stereo", "stereo mix", "cable output", "what u hear", "wave out", "loopback",
           "mappatore suoni microsoft", "microsoft sound mapper", "driver primario", "primary sound")

try:
    import sounddevice as sd
except Exception as e:
    scrivi(f"ERRORE: sounddevice non funziona: {e}")
    salva()
    sys.exit(1)

vad = None
try:
    import onnxruntime as ort
    so = ort.SessionOptions()
    so.log_severity_level = 3
    vad = ort.InferenceSession(os.path.join(QUI, "silero_vad.onnx"), so, providers=["CPUExecutionProvider"])
except Exception as e:
    scrivi(f"(rilevatore di voce non disponibile: {e})")


def voce_max(x):
    if vad is None:
        return -1.0
    st = np.zeros((2, 1, 128), np.float32)
    ctx = np.zeros((1, 64), np.float32)
    best = 0.0
    pk = float(np.max(np.abs(x))) or 1e-9
    x = np.clip(x * min(10.0, max(1.0, 0.3 / pk)), -1, 1).astype(np.float32)   # come fa Ghiotto
    for i in range(len(x) // 512):
        inp = np.concatenate([ctx, x[i * 512:(i + 1) * 512].reshape(1, -1)], axis=1)
        out, st = vad.run(None, {"input": inp, "state": st, "sr": np.array(SR, np.int64)})
        ctx = inp[:, -64:]
        best = max(best, float(out.reshape(-1)[0]))
    return best


def registra(dev):
    """Registra con lo stesso metodo che usa Ghiotto (a 16 kHz, o alla frequenza del microfono)."""
    info = sd.query_devices(dev, "input")
    err = None
    for rate in (SR, int(info["default_samplerate"])):
        pezzi = []
        try:
            st = sd.InputStream(samplerate=rate, channels=1, dtype="float32", blocksize=int(512 * rate / SR),
                                device=dev, callback=lambda d, f, t, s: pezzi.append(d[:, 0].copy()))
        except Exception as e:
            err = e
            continue
        st.start()
        time.sleep(a.secondi)
        st.abort()
        st.close()
        x = np.concatenate(pezzi) if pezzi else np.zeros(0, np.float32)
        if rate != SR and len(x):
            n = int(len(x) * SR / rate)
            x = np.interp(np.arange(n) * rate / SR, np.arange(len(x)), x).astype(np.float32)
        return x
    raise err


scrivi("PROVA DEL MICROFONO DI GHIOTTO   " + time.strftime("%d/%m/%Y %H:%M"))
scrivi()
apis = sd.query_hostapis()
devs = sd.query_devices()
try:
    pred = sd.default.device[0]
except Exception:
    pred = None
scrivi("Microfoni trovati:")
cand, visti = [], set()
for i, d in enumerate(devs):
    if d["max_input_channels"] <= 0:
        continue
    api = apis[d["hostapi"]]["name"]
    scrivi(f"  {i}: {d['name']} [{api}]" + ("   <- predefinito" if i == pred else ""))
    if any(k in d["name"].lower() for k in NON_MIC):
        continue
    if "mme" not in api.lower() and "wasapi" not in api.lower():
        continue
    chiave = d["name"].lower()[:28]          # MME taglia i nomi a 31 lettere: uno per microfono
    if chiave in visti:
        continue
    visti.add(chiave)
    cand.append(i)
if pred is not None and pred in cand:
    cand.remove(pred)
    cand.insert(0, pred)
if not cand:
    scrivi()
    scrivi("NESSUN MICROFONO TROVATO. Controlla che sia collegato e attivo in Impostazioni > Sistema > Audio.")
    salva()
    sys.exit(1)
scrivi()

ris = []
for n, i in enumerate(cand[:6], 1):
    nome = devs[i]["name"]
    scrivi(f"[{n}/{min(6, len(cand))}] {nome}")
    print("     Tra 2 secondi parla normalmente e di':  \"Ehi Ghiotto, che ore sono?\"", flush=True)
    time.sleep(2)
    print("     >>> PARLA ADESSO <<<", flush=True)
    try:
        x = registra(i)
    except Exception as e:
        scrivi(f"     non si apre: {e}")
        continue
    print("     ok, basta.", flush=True)
    pk = float(np.max(np.abs(x))) if len(x) else 0.0
    db = 20 * np.log10(pk + 1e-9)
    v = voce_max(x)
    giudizio = ("SILENZIO TOTALE (microfono spento o bloccato)" if db < -85 else
                "troppo basso" if db < -45 else "buono" if v >= 0.5 else
                "si sente qualcosa ma non sembra voce" if v >= 0 else "si sente")
    scrivi(f"     volume massimo {db:.0f} dB, voce riconosciuta {max(v, 0):.2f}  -> {giudizio}")
    ris.append((v, pk, i, x))
    scrivi()

if not ris:
    scrivi("Nessun microfono si apre.")
    salva()
    sys.exit(1)
ris.sort(key=lambda r: (r[0], r[1]), reverse=True)
v, pk, best, x = ris[0]
scrivi("-" * 60)
if pk < 10 ** (-85 / 20):
    scrivi("NESSUN MICROFONO SENTE NULLA.")
    scrivi("Controlla: tasto per spegnere il microfono sulla tastiera (spesso F4 o F10 con il disegno del microfono),")
    scrivi("Impostazioni > Sistema > Audio > Ingresso: volume del microfono alto, e che non sia 'Disattivato'.")
    salva()
    sys.exit(1)
nome = devs[best]["name"]
scrivi(f"Il microfono migliore e': {nome}")
with open(os.path.join(a.base, "microfono.txt"), "w", encoding="utf-8") as f:
    f.write(nome)
scrivi("Ghiotto usera' questo microfono.")

try:
    import onnx_asr
    d = os.path.join(a.base, "modelli", "parakeet")
    if os.path.isfile(os.path.join(d, "encoder-model.int8.onnx")):
        m = onnx_asr.load_model("nemo-parakeet-tdt-0.6b-v3", d, quantization="int8",
                                providers=["CPUExecutionProvider"])
        testo = m.recognize(x.astype(np.float32), sample_rate=SR)     # audio originale, come fa Ghiotto
        scrivi(f"Ghiotto ha capito: \"{(testo or '').strip()}\"")
except Exception as e:
    scrivi(f"(trascrizione non riuscita: {e})")
scrivi()
scrivi(f"Questo rapporto e' salvato in {REP}")
salva()
