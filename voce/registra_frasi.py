"""Registra la voce su frasi conosciute, per allenare Ghiotto sulla voce vera.
Per ogni frase: premi INVIO, dilla, e la registrazione si ferma da sola quando smetti di parlare.
Le registrazioni restano in Ghiotto\\logs\\registrazioni (nessuna viene mandata da nessuna parte)."""
import os, sys, time, wave
import numpy as np
import sounddevice as sd

SR = 16000
BASE = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(BASE, "logs", "registrazioni")

FRASI = [
    # il nome: e' la cosa piu' importante, va detto in tanti modi
    "Ehi Ghiotto", "Ghiotto", "Ehi Ghiotto", "Ghiotto", "Ehi Ghiotto",
    "(da lontano, a 2 metri) Ehi Ghiotto", "(da lontano, a 2 metri) Ghiotto", "(da lontano, a 2 metri) Ehi Ghiotto",
    "(veloce) Ehi Ghiotto", "(piano, a bassa voce) Ehi Ghiotto",
    "Ehi Ghiotto, che ore sono?", "Ghiotto, che ore sono?", "Ehi Ghiotto, dimmi che ore sono",
    "Ehi Ghiotto, che impegni ho domani?", "Ghiotto, mostrami il calendario",
    "Ehi Ghiotto, cerca le mail di PayPal", "Ehi Ghiotto, vai a dormire", "Senti Ghiotto, che giorno è oggi?",
    "(da lontano, a 2 metri) Ehi Ghiotto, che ore sono?", "(da lontano, a 2 metri) Ghiotto, che impegni ho domani?",
    # risposte brevi
    "Sì", "No", "Ok", "Sì, cancella", "Va bene", "Va bene grazie", "Grazie", "No grazie", "Ho capito",
    "Apposto così", "Ho fatto", "Basta", "Niente", "Sì, grazie", "(da lontano) Sì", "(da lontano) No",
    # appuntamenti
    "Domani alle 10 ho il dentista", "Fissa ecografia per domani all'una e mezza",
    "Giovedì alle tre e un quarto parrucchiere", "Ricordami di pagare il bollo lunedì a mezzogiorno",
    "Dopodomani alle 9 e 45 analisi del sangue", "Il 3 gennaio alle 11 visita cardiologica",
    "Il venti dicembre alle sei di sera cena da Mario", "Tra due ore chiama Luigi",
    "Aggiungi al calendario bollo auto domani alle 10", "Che impegni ho domani?", "Cosa devo fare oggi?",
    "Mostrami gli appuntamenti della settimana", "Sposta il dentista a venerdì alle 11",
    "Cancella il dentista", "Cancella tutti gli appuntamenti di domani",
    # mail
    "Cerca nella mail PayPal", "Mostrami le email di PayPal di gennaio 2025", "Mostrami le mail di eBay",
    "Le mail di Amazon dell'anno scorso", "Cerca email ospedale", "Ce ne sono altre?",
    "Ma non contengono la parola ospedale", "È arrivato il referto?", "Aprila", "Apri la seconda",
    # note e passato
    "Segnati che oggi ho preso la pastiglia", "Cosa ho fatto ieri?", "Quando sono andato dal dentista l'ultima volta?",
    # comandi al gatto
    "Sparisci", "Nasconditi", "Ricompari", "Fatti più grande", "Fatti più piccolo", "Parla più forte",
    "Parla più piano", "Apri le impostazioni", "Che ore sono?", "Che giorno è oggi?", "Buongiorno",
    # cose che NON sono per Ghiotto (servono per i falsi positivi)
    "Mi ha scritto la banca", "Il cappotto è nuovo", "Ho mangiato il risotto", "Sei un idiota",
    "Idiota!", "Che freddo oggi", "Dove ho messo gli occhiali?", "Pronto? Sì, ciao, ti richiamo dopo",
]


# secondo giro (dopo aver spento i "miglioramenti audio" di Windows): il nome da lontano e piano, le risposte corte
FRASI_2 = [
    "Ehi Ghiotto", "Ghiotto", "Ehi Ghiotto, che ore sono?",
    "(da lontano, a 2 metri) Ehi Ghiotto", "(da lontano, a 2 metri) Ghiotto", "(da lontano, a 2 metri) Ehi Ghiotto",
    "(da lontano, a 2 metri) Ehi Ghiotto, che ore sono?", "(da lontano, a 3 metri) Ehi Ghiotto",
    "(veloce) Ehi Ghiotto", "(piano, a bassa voce) Ehi Ghiotto", "(piano, a bassa voce) Ghiotto",
    "Va bene", "(da lontano) Va bene", "Ok", "No", "Sì", "Grazie", "Aprila", "Apri le impostazioni",
    "Idiota!", "Sei un idiota", "Cerca email ospedale",
]


def registra(max_s=10.0):
    """Parte subito; si ferma 1,2 s dopo che hai smesso di parlare."""
    blocchi, parlato, silenzio, soglia = [], False, 0.0, None
    t0 = time.time()
    with sd.InputStream(samplerate=SR, channels=1, dtype="float32", blocksize=800) as st:
        while time.time() - t0 < max_s:
            x, _ = st.read(800)
            x = x[:, 0].copy(); blocchi.append(x)
            e = float(np.sqrt(np.mean(x * x)) + 1e-9)
            if soglia is None and len(blocchi) >= 5:          # primi 0,25 s: rumore di fondo
                soglia = max(3 * float(np.sqrt(np.mean(np.concatenate(blocchi) ** 2))), 0.004)
            if soglia is None:
                continue
            if e > soglia:
                parlato, silenzio = True, 0.0
            elif parlato:
                silenzio += 0.05
                if silenzio >= 1.2:
                    break
    return np.concatenate(blocchi), parlato


def salva(f, x):
    y = (np.clip(x, -1, 1) * 32767).astype(np.int16)
    with wave.open(f, "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes(y.tobytes())


def main():
    global OUT, FRASI
    # il primo giro e' finito: si passa al secondo, in un'altra cartella
    primo = os.path.join(OUT, "frasi.tsv")
    if os.path.exists(primo) and len({l.split("\t")[0] for l in open(primo, encoding="utf-8")}) >= len(FRASI):
        OUT, FRASI = OUT + "_2", FRASI_2
    os.makedirs(OUT, exist_ok=True)
    elenco = os.path.join(OUT, "frasi.tsv")
    fatte = set()
    if os.path.exists(elenco):
        fatte = {l.split("\t")[0] for l in open(elenco, encoding="utf-8")}
    try:
        print("Microfono:", sd.query_devices(kind="input")["name"])
    except Exception:
        pass
    print(f"\n{len(FRASI)} frasi. Parla con il tono normale, come parleresti a Ghiotto.")
    print("INVIO = registra   r + INVIO = rifai la precedente   q + INVIO = esci (si riprende da dove eri)\n")
    i = 0
    while i < len(FRASI):
        nome = f"{i + 1:03d}"
        if nome in fatte:
            i += 1; continue
        t = FRASI[i]
        c = input(f"[{i + 1}/{len(FRASI)}]  {t}   ").strip().lower()
        if c == "q":
            break
        if c == "r" and i > 0:
            i -= 1; fatte.discard(f"{i + 1:03d}"); continue
        print("   ... parla ora")
        x, ok = registra()
        if not ok:
            print("   non ho sentito niente, riproviamo"); continue
        salva(os.path.join(OUT, nome + ".wav"), x)
        with open(elenco, "a", encoding="utf-8") as f:
            f.write(f"{nome}\t{t}\n")
        fatte.add(nome)
        print(f"   ok ({len(x) / SR:.1f} s)")
        i += 1
    print(f"\nFatto. Le registrazioni sono in {OUT}")
    print("Comprimi quella cartella (tasto destro > Comprimi in file ZIP) e mandamela.")
    input("INVIO per chiudere")


if __name__ == "__main__":
    main()
