"""Allena il rilevatore del nome sulle registrazioni (si usa sul computer di sviluppo, non su quello del papa').
uso: python allena_nome.py --pos cartella_o_tsv ... --neg ... --out nome_modello.npz"""
import argparse, glob, os, re, sys
import numpy as np
import soundfile as sf
from scipy.signal import resample_poly

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import rileva_nome as rn

SR = 16000
rng = np.random.default_rng(0)


def carica(f):
    x, sr = sf.read(f, dtype="float32")
    if x.ndim > 1:
        x = x.mean(1)
    if sr != SR:
        x = resample_poly(x, SR, sr).astype(np.float32)
    return x


def voce(x):
    """inizio e fine del parlato (secondi), dall'energia."""
    fr = x[:len(x) // 160 * 160].reshape(-1, 160)
    e = 20 * np.log10(np.sqrt((fr ** 2).mean(1)) + 1e-9)
    soglia = max(np.percentile(e, 10) + 12, e.max() - 35)
    idx = np.flatnonzero(e > soglia)
    if len(idx) == 0:
        return None
    return idx[0] * 0.01, (idx[-1] + 1) * 0.01


def aumenta(x, n):
    """versioni piu' basse/alte, con un po' di rumore e spostate nel tempo."""
    out = [x]
    for _ in range(n):
        g = 10 ** (rng.uniform(-30, 4) / 20)
        y = x * g
        if rng.random() < 0.6:
            y = y + rng.normal(0, 10 ** (rng.uniform(-80, -55) / 20), len(y)).astype(np.float32)
        y = np.concatenate([np.zeros(int(rng.uniform(0, 0.4) * SR), np.float32), y])
        out.append(np.clip(y, -1, 1).astype(np.float32))
    return out


def finestre(E, tempi, etichetta_fn):
    X, Y = [], []
    for i in range(rn.N_EMB - 1, len(E)):
        y = etichetta_fn(tempi[i])
        if y is None:
            continue
        X.append(E[i - rn.N_EMB + 1:i + 1]); Y.append(y)
    return X, Y


def leggi_elenco(cartelle):
    """(file, tipo) con tipo P = c'e' il nome all'inizio, PN = solo il nome, N = senza nome."""
    out = []
    for c in cartelle:
        tsv = os.path.join(c, "frasi.tsv")
        for l in open(tsv, encoding="utf-8"):
            p = l.rstrip("\n").split("\t")
            nome, testo = p[0], p[-1]
            f = os.path.join(c, nome + ".wav")
            if not os.path.exists(f):
                continue
            pulito = re.sub(r"^\(.*\)\s*", "", testo).strip()      # "(da lontano (2-3 metri)) Ehi Ghiotto"
            if len(p) >= 3 and p[1] in ("N", "L"):                 # il registratore del nome scrive il tipo
                out.append((f, "N")); continue
            if (len(p) >= 3 and p[1] == "P") or re.match(r"(?i)^(ehi |senti )?ghiotto\b", pulito):
                tipo = "PN" if re.fullmatch(r"(?i)(ehi |senti )?ghiotto[.!?]?", pulito.strip()) else "P"
            else:
                tipo = "N"
            out.append((f, tipo))
    return out


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--reg", nargs="+", required=True, help="cartelle con frasi.tsv e i wav")
    ap.add_argument("--neg", nargs="*", default=[], help="wav senza il nome (altre voci, rumori)")
    ap.add_argument("--out", default="nome_modello.npz")
    ap.add_argument("--prova", action="store_true", help="valutazione lasciando fuori un quinto delle registrazioni")
    a = ap.parse_args()

    c = rn.Caratteristiche(threads=4)
    elenco = leggi_elenco(a.reg)
    neg_extra = [f for g in a.neg for f in glob.glob(g)]
    print(f"registrazioni: {sum(t != 'N' for _, t in elenco)} col nome, {sum(t == 'N' for _, t in elenco)} senza; altri negativi {len(neg_extra)}")

    cache = {}

    def per_file(f, tipo):
        """finestre (X, Y) di un file con le sue versioni aumentate; calcolate una volta sola."""
        if f in cache:
            return cache[f]
        x = carica(f)
        v = voce(x)
        X, Y = [], []
        for y in aumenta(x, 6 if tipo != "N" else 4):
            sp = (len(y) - len(x)) / SR
            E, tempi = c.sequenza(y)
            if tipo == "N" or v is None:
                fn = lambda t: 0
            else:
                on, off = v[0] + sp, v[1] + sp
                if tipo == "PN":
                    fn = lambda t, on=on, off=off: 1 if off - 0.15 <= t <= off + 0.35 else (0 if t < on + 0.2 or t > off + 0.9 else None)
                else:   # "Ehi Ghiotto, che ore sono": il nome finisce tra 0,5 e 1,2 s dopo l'inizio
                    fn = lambda t, on=on: 1 if on + 0.55 <= t <= on + 1.15 else (0 if t < on + 0.2 or t > on + 2.2 else None)
            xs, ys = finestre(E, tempi, fn)
            X += xs; Y += ys
        cache[f] = (np.array(X, np.float32).reshape(-1, rn.N_EMB, 96), np.array(Y, np.float32))
        return cache[f]

    def dati(lista):
        parti = [per_file(f, t) for f, t in lista]
        return np.concatenate([p[0] for p in parti]), np.concatenate([p[1] for p in parti]), None

    from sklearn.neural_network import MLPClassifier

    def allena(X, Y):
        media = X.reshape(len(X), -1).mean(0); scala = X.reshape(len(X), -1).std(0) + 1e-3
        Z = (X.reshape(len(X), -1) - media) / scala
        w = np.where(Y == 1, (Y == 0).sum() / max(1, (Y == 1).sum()), 1.0)
        # sklearn MLP non ha i pesi: si ripetono i positivi
        rip = np.repeat(np.arange(len(Z)), np.where(Y == 1, np.minimum(20, np.round(w)).astype(int), 1))
        m = MLPClassifier(hidden_layer_sizes=(64,), alpha=1e-3, max_iter=60, early_stopping=False, random_state=0)
        m.fit(Z[rip], Y[rip])
        return m, media, scala

    def prob(m, media, scala, X):
        return m.predict_proba((X.reshape(len(X), -1) - media) / scala)[:, 1]

    lista = elenco + [(f, "N") for f in neg_extra]
    if a.prova:
        idx = np.arange(len(elenco)); rng.shuffle(idx)
        parti = np.array_split(idx, 5)
        ris = []
        for p in parti:
            test = [elenco[i] for i in p]
            train = [e for i, e in enumerate(elenco) if i not in set(p)] + [(f, "N") for f in neg_extra]
            X, Y, _ = dati(train)
            m, me, sc = allena(X, Y)
            for f, tipo in test:
                E, tempi = c.sequenza(carica(f))
                if len(E) < rn.N_EMB:
                    continue
                W = np.array([E[i - rn.N_EMB + 1:i + 1] for i in range(rn.N_EMB - 1, len(E))])
                ris.append((f, tipo, float(prob(m, me, sc, W).max())))
        for soglia in (0.3, 0.5, 0.7, 0.9):
            pos = [r for r in ris if r[1] != "N"]; neg = [r for r in ris if r[1] == "N"]
            print(f"soglia {soglia}: nome sentito {sum(r[2] >= soglia for r in pos)}/{len(pos)}, "
                  f"falsi {sum(r[2] >= soglia for r in neg)}/{len(neg)}")
        for r in sorted(ris, key=lambda r: (r[1] == "N", r[2])):
            print(f"  {r[1]:2} {r[2]:.2f} {os.path.basename(r[0])}")
        return

    X, Y, _ = dati(lista)
    print(f"finestre: {len(Y)} ({int(Y.sum())} positive)")
    m, me, sc = allena(X, Y)
    # soglia: il valore piu' alto visto sui negativi veri (registrazioni senza nome) + margine
    pn = []
    for f, tipo in lista:
        if tipo != "N":
            continue
        E, _ = c.sequenza(carica(f))
        if len(E) >= rn.N_EMB:
            W = np.array([E[i - rn.N_EMB + 1:i + 1] for i in range(rn.N_EMB - 1, len(E))])
            pn.append(prob(m, me, sc, W).max())
    soglia = float(min(0.9, max(0.5, (max(pn) if pn else 0.5) + 0.05)))
    d = {"n": len(m.coefs_), "media": me, "scala": sc, "soglia": soglia}
    for i, (W, b) in enumerate(zip(m.coefs_, m.intercepts_)):
        d[f"W{i}"] = W.astype(np.float32); d[f"b{i}"] = b.astype(np.float32)
    np.savez(a.out, **d)
    print(f"salvato {a.out}, soglia {soglia:.2f} (negativo piu' alto {max(pn) if pn else 0:.2f})")


if __name__ == "__main__":
    main()
