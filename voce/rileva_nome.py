"""Rilevatore del nome "Ehi Ghiotto": ascolta il suono di continuo (non il testo trascritto), come "Ehi Siri".

Caratteristiche della voce: i due modelli liberi di openWakeWord (Apache 2.0) trasformano ogni 80 ms di audio in 96 numeri.
Sopra c'e' una piccola rete allenata sulla voce del papa' (nome_modello.npz): guarda gli ultimi 1,28 s e dice
quanto e' probabile che sia appena stato detto "Ehi Ghiotto"."""
import os
import numpy as np

SR = 16000
PASSO = 1280                    # 80 ms
FINESTRA_MEL = 76               # frame mel per un embedding
CAMPIONI_MEL = FINESTRA_MEL * 160 + 480
N_EMB = 16                      # 1,28 s di embedding per la decisione

DIR = os.path.dirname(os.path.abspath(__file__))


class Caratteristiche:
    def __init__(self, cartella=None, threads=1):
        import onnxruntime as ort
        d = cartella or DIR
        so = ort.SessionOptions()
        so.intra_op_num_threads = threads
        so.inter_op_num_threads = 1
        so.log_severity_level = 3
        self.mel = ort.InferenceSession(os.path.join(d, "melspectrogram.onnx"), so, providers=["CPUExecutionProvider"])
        self.emb = ort.InferenceSession(os.path.join(d, "embedding_model.onnx"), so, providers=["CPUExecutionProvider"])

    def embedding(self, audio):
        """audio: ultimi CAMPIONI_MEL campioni (float -1..1) -> vettore 96."""
        x = (np.asarray(audio, np.float32) * 32767.0)[None, :]
        m = self.mel.run(None, {"input": x})[0].squeeze()          # (frame, 32)
        m = m / 10.0 + 2.0
        if m.shape[0] < FINESTRA_MEL:
            m = np.concatenate([np.zeros((FINESTRA_MEL - m.shape[0], 32), np.float32), m])
        m = m[-FINESTRA_MEL:][None, :, :, None].astype(np.float32)
        return self.emb.run(None, {"input_1": m})[0].reshape(96)

    def sequenza(self, audio):
        """Tutti gli embedding di un audio intero, uno ogni 80 ms (come in diretta). Ritorna (n, 96) e i tempi di fine."""
        a = np.concatenate([np.zeros(CAMPIONI_MEL, np.float32), np.asarray(audio, np.float32)])
        out, tempi = [], []
        for fine in range(CAMPIONI_MEL + PASSO, len(a) + 1, PASSO):
            out.append(self.embedding(a[fine - CAMPIONI_MEL:fine]))
            tempi.append((fine - CAMPIONI_MEL) / SR)
        return np.array(out, np.float32), np.array(tempi)


class Rete:
    """MLP piccola salvata come numeri (niente librerie extra sul PC del papa')."""
    def __init__(self, file):
        z = np.load(file)
        self.W = [z[f"W{i}"] for i in range(int(z["n"]))]
        self.b = [z[f"b{i}"] for i in range(int(z["n"]))]
        self.media, self.scala = z["media"], z["scala"]
        self.soglia = float(z["soglia"])

    def prob(self, finestre):
        h = (np.asarray(finestre, np.float32).reshape(len(finestre), -1) - self.media) / self.scala
        for i, (W, b) in enumerate(zip(self.W, self.b)):
            h = h @ W + b
            if i < len(self.W) - 1:
                h = np.maximum(h, 0)
        return 1 / (1 + np.exp(-h[:, 0]))


class RilevaNome:
    """In diretta: si danno pezzi di audio, ritorna True quando sente il nome."""
    def __init__(self, cartella=None):
        d = cartella or DIR
        self.c = Caratteristiche(d)
        self.rete = Rete(os.path.join(d, "nome_modello.npz"))
        self.audio = np.zeros(CAMPIONI_MEL, np.float32)
        self.nuovi = 0
        self.emb = []
        self.sopra = 0
        self.pausa = 0
        self.ultimo = 0.0
        self.storia = []

    def aggiungi(self, pezzo):
        self.audio = np.concatenate([self.audio, np.asarray(pezzo, np.float32)])[-(CAMPIONI_MEL + PASSO * 4):]
        self.nuovi = min(self.nuovi + len(pezzo), len(self.audio) - CAMPIONI_MEL)   # pezzi lunghi: solo la fine
        sentito = False
        while self.nuovi >= PASSO:
            self.nuovi -= PASSO
            fine = len(self.audio) - self.nuovi
            self.emb.append(self.c.embedding(self.audio[fine - CAMPIONI_MEL:fine]))
            self.emb = self.emb[-N_EMB:]
            if len(self.emb) < N_EMB:
                continue
            p = float(self.rete.prob(np.array(self.emb)[None])[0])
            self.ultimo = p
            self.storia = (self.storia + [p])[-8:]      # anche durante la pausa: serve a forte()
            if self.pausa > 0:
                self.pausa -= 1
                continue
            self.sopra = self.sopra + 1 if p >= self.rete.soglia else 0
            if self.sopra >= 2:              # due volte di fila (160 ms): niente scatti per un rumore
                self.sopra = 0
                self.pausa = 20              # 1,6 s di pausa dopo averlo sentito
                sentito = True
        return sentito

    def forte(self, quante=4, soglia=0.995):
        """Sentito con molta sicurezza: almeno `quante` delle ultime finestre sopra `soglia`
        (su 5 ore di audio qualsiasi non e' mai successo per sbaglio)."""
        return sum(p >= soglia for p in self.storia[-6:]) >= quante

