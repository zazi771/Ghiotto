"""Cancellazione dell'eco (come nei telefoni in vivavoce): toglie dal microfono la voce di Ghiotto che esce dalle casse.

Ghiotto sa esattamente cosa sta dicendo (i file della sua voce): quel suono, ritardato e deformato dalla stanza,
rientra nel microfono. Un filtro adattivo (NLMS a blocchi nel dominio della frequenza) impara come la stanza
lo deforma e lo sottrae: resta la voce del papa'. Solo numpy, nessuna libreria in piu'.
"""
import threading

import numpy as np

SR = 16000


class Eco:
    def __init__(self, blocco=512, partizioni=12, passo=0.1):
        self.N = blocco
        self.M = partizioni                      # 12 x 32 ms = 384 ms di "stanza" (ritardo casse + riverbero)
        self.mu = passo
        self.K = blocco + 1
        self.forza = 0.01       # quanta eco si pensa sia rimasta dopo il filtro (provato sul simulatore)
        self.minimo = 0.1       # mai a zero del tutto: evita il "gorgoglio"
        self.reset()

    # ------------------------------------------------------------ uso dal modulo voce (thread diversi)
    def salva(self, path):
        try:
            np.save(path, self.W)
            if self.ritardo_W is not None:
                with open(path + ".ritardo", "w") as f:
                    f.write(str(int(self.ritardo_W)))
        except Exception:
            pass

    def carica(self, path):
        try:
            W = np.load(path)
            if W.shape == self.W.shape and np.all(np.isfinite(W)):
                self.W = W
                try:
                    self.ritardo_W = int(open(path + ".ritardo").read().strip())
                except Exception:
                    self.ritardo_W = None
                return True
        except Exception:
            pass
        return False

    def reset(self):
        self.X = np.zeros((self.M, self.K), np.complex128)   # spettri degli ultimi blocchi della voce di Ghiotto
        self.W = np.zeros((self.M, self.K), np.complex128)   # il filtro (come la stanza deforma la voce)
        self.P = np.full(self.K, 1e-6)
        self.prec = np.zeros(self.N)
        self.rif = np.zeros(0, np.float32)                     # voce di Ghiotto ancora da usare
        self.attivo = False
        self._lock = threading.Lock()
        self._spegni_dopo = None
        self.ritardo_W = None          # ritardo (campioni) a cui e' stato imparato il filtro
        self._misura = None            # inizio frase: microfono e riferimento per misurare il ritardo

    # ------------------------------------------------------------ la voce di Ghiotto (riferimento)
    def inizia(self, anticipo_s=0.0):
        """Ghiotto comincia a parlare adesso. anticipo_s: quanto prima l'audio esce dalle casse rispetto all'avviso."""
        # il filtro (la "stanza") si tiene da una frase all'altra: la stanza non cambia, cosi' parte gia' imparato
        with self._lock:
            self.X[:] = 0
            self.prec[:] = 0
            self.rif = np.zeros(0, np.float32)
            self._spegni_dopo = None
            self._misura = ([], [])
            self.attivo = True

    def aggiungi(self, voce):
        """Un pezzo della voce di Ghiotto (16 kHz), nell'ordine in cui verra' suonato."""
        with self._lock:
            self.rif = np.concatenate([self.rif, np.asarray(voce, np.float32)])
            if len(self.rif) > 10 * SR:                 # mai piu' di 10 s di anticipo (qualcosa non torna): si riparte
                self.rif = self.rif[-SR:]

    def ferma(self, coda_s=0.5):
        """Ghiotto ha finito: si continua a pulire ancora un attimo (il riverbero della stanza), poi basta."""
        with self._lock:
            self._spegni_dopo = len(self.rif) + int(coda_s * SR)

    # ------------------------------------------------------------ un blocco del microfono
    def pulisci(self, mic):
        """mic: N campioni del microfono. Ritorna il microfono senza la voce di Ghiotto."""
        mic = np.asarray(mic, np.float64)
        if not self.attivo:
            return mic.astype(np.float32)
        with self._lock:
            if len(self.rif) >= self.N:
                x, self.rif = self.rif[:self.N].astype(np.float64), self.rif[self.N:]
            else:
                x = np.zeros(self.N); x[:len(self.rif)] = self.rif; self.rif = np.zeros(0, np.float32)
            self.ultimo_rif = x
            if self._spegni_dopo is not None:
                self._spegni_dopo -= self.N
                if self._spegni_dopo <= 0:
                    self.attivo = False
                    self._spegni_dopo = None
        Xn = np.fft.rfft(np.concatenate([self.prec, x]))
        self.prec = x
        self.X = np.roll(self.X, 1, axis=0); self.X[0] = Xn
        ex = float(np.dot(x, x))
        if ex > 1e-7 * self.N:
            self.P = 0.9 * self.P + 0.1 * np.abs(Xn) ** 2      # potenza della voce di Ghiotto (per il passo del filtro)
        if self._misura is not None:
            # inizio frase: prima si misura di quanto l'eco arriva in ritardo (cambia un po' ogni volta:
            # la scheda audio non parte sempre uguale) e si sposta il filtro imparato. Intanto non si tocca niente.
            if not self._misura[0] and float(np.dot(x, x)) < 1e-6 * self.N:
                return mic.astype(np.float32)            # la voce non e' ancora arrivata
            self._misura[0].append(mic); self._misura[1].append(x)
            if len(self._misura[0]) * self.N < self.MISURA_S * SR:
                return mic.astype(np.float32)
            self._allinea_filtro(np.concatenate(self._misura[0]), np.concatenate(self._misura[1]))
            self._misura = None
        Y = (self.W * self.X).sum(0)
        y = np.fft.irfft(Y)[self.N:]
        e = mic - y
        # quando il riferimento e' silenzio non si impara niente (e il filtro non si rovina)
        if ex > 1e-7 * self.N:
            E = np.fft.rfft(np.concatenate([np.zeros(self.N), e]))
            # se il papa' parla sopra (l'errore e' molto piu' forte dell'eco stimata) si impara piano: non si cancella lui
            ee, ey = float(np.dot(e, e)), float(np.dot(y, y))
            mu = self.mu if ee < 4 * ey + 1e-6 else self.mu * 0.1
            G = mu * np.conj(self.X) * E / (self.P + 0.05 * self.P.mean() + 1e-6)
            g = np.fft.irfft(G, axis=1); g[:, self.N:] = 0          # vincolo: filtro causale
            self.W += np.fft.rfft(g, axis=1)
        self.ultima_stima = y
        return self.sopprimi(e, y).astype(np.float32)

    MISURA_S = 0.6

    def _allinea_filtro(self, mic, rif):
        if float(np.dot(rif, rif)) < 1e-6 * len(rif):
            return                                   # Ghiotto non ha ancora detto niente: si tiene il filtro com'e'
        k, chiaro = allinea(mic, rif, max_s=self.M * self.N / SR * 0.9, chiarezza=True)
        if not chiaro:
            return
        if self.ritardo_W is not None and abs(k - self.ritardo_W) > 8:
            self.W = sposta(self.W, k - self.ritardo_W, self.N)
        self.ritardo_W = k

    # ------------------------------------------------------------ quel che resta dell'eco
    def sopprimi(self, e, y):
        """Il filtro toglie quasi tutta l'eco ma non tutta: dove (in frequenza) la voce di Ghiotto stimata e' forte
        rispetto a quel che resta, quel pezzetto si abbassa. Le parole del papa' (che Ghiotto non dice) restano."""
        if not hasattr(self, "_fin"):
            n = self.N
            self._fin = np.sqrt(np.hanning(n + 1)[:n])
            self._e_prec = np.zeros(n // 2); self._y_prec = np.zeros(n // 2); self._out = np.zeros(n // 2)
            self._ye = np.zeros(n // 2 + 1)
        n, h = self.N, self.N // 2
        ee = np.concatenate([self._e_prec, e]); yy = np.concatenate([self._y_prec, y])
        self._e_prec, self._y_prec = e[-h:], y[-h:]
        out = np.zeros(self.N + h)
        out[:h] = self._out
        for k in range(0, self.N, h):          # finestre di 32 ms che si sovrappongono a meta'
            E = np.fft.rfft(self._fin * ee[k:k + n]); Y = np.fft.rfft(self._fin * yy[k:k + n])
            pe, py = np.abs(E) ** 2, np.abs(Y) ** 2
            self._ye = np.maximum(py, getattr(self, "_dec", 0.6) * self._ye)             # l'eco "trascina" un po' (riverbero)
            g = 1.0 - self.forza * self._ye / (pe + 1e-10)
            g = np.clip(g, self.minimo, 1.0)
            out[k:k + n] += self._fin * np.fft.irfft(E * g, n)
        self._out = out[self.N:]
        return out[:self.N]


def sposta(W, s, N):
    """Il filtro (a pezzi da N, in frequenza) spostato di s campioni nel tempo."""
    M = W.shape[0]
    h = np.fft.irfft(W, axis=1)[:, :N].reshape(-1)
    h2 = np.zeros_like(h)
    if s >= 0:
        h2[s:] = h[:len(h) - s]
    else:
        h2[:s] = h[-s:]
    h2 = h2.reshape(M, N)
    return np.fft.rfft(np.concatenate([h2, np.zeros((M, N))], 1), axis=1)


def allinea(mic, rif, max_s=0.5, chiarezza=False):
    """Di quanti campioni il riferimento arriva in ritardo nel microfono (correlazione), entro max_s."""
    n = min(len(mic), len(rif) + int(max_s * SR))
    a = np.asarray(mic[:n], np.float64); b = np.asarray(rif[:n], np.float64)
    L = 1 << int(np.ceil(np.log2(2 * n)))
    A = np.fft.rfft(a, L); B = np.fft.rfft(b, L)
    c = np.fft.irfft(A * np.conj(B) / (np.abs(A * np.conj(B)) + 1e-9), L)    # GCC-PHAT
    c = c[:int(max_s * SR)]
    k = int(np.argmax(c))
    if chiarezza:
        return k, bool(c[k] > 6 * (np.std(c) + 1e-12))
    return k
