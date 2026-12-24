"""Classificatore intenti vero (lo stesso dell'app), una frase per riga su stdin -> 'ETICHETTA<TAB>p' su stdout."""
import sys, os, re, numpy as np, onnxruntime as ort
from tokenizers import Tokenizer
d = sys.argv[1]
tok = Tokenizer.from_file(os.path.join(d, "tokenizer.json")); tok.enable_truncation(40)
so = ort.SessionOptions(); so.intra_op_num_threads = 1
sess = ort.InferenceSession(os.path.join(d, "intenti_int8.onnx"), so, providers=["CPUExecutionProvider"])
labels = [l.strip() for l in open(os.path.join(d, "labels.txt"), encoding="utf-8") if l.strip()]
WAKE = re.compile(r"^\W*(ehi[\s,]+)?ghiott\w*\W*", re.I)
def classify(text):
    t = WAKE.sub("", text or ""); t = re.sub(r"\s+", " ", t).strip(" ,.!?").lower()
    if not t: return "SALUTO", 1.0
    e = tok.encode("query: " + t)
    lo = sess.run(None, {"input_ids": np.array([e.ids], np.int64), "attention_mask": np.array([e.attention_mask], np.int64)})[0][0]
    p = np.exp(lo - lo.max()); p /= p.sum(); i = int(p.argmax())
    return labels[i], round(float(p[i]), 3)
for line in sys.stdin:
    k, p = classify(line.rstrip("\n"))
    sys.stdout.write(f"{k}\t{p}\n"); sys.stdout.flush()
