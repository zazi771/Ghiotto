"""Registra "Ehi Ghiotto" detto in tanti modi (e frasi senza il nome), per allenare il rilevatore del nome sulla tua voce.
Non serve premere niente tra una frase e l'altra: leggi la frase, dilla, e quando smetti passa da sola alla prossima.
Ctrl+C per fermarti: la volta dopo riprende da dove eri. Le registrazioni restano in Ghiotto\\logs\\nome."""
import os, sys, time, wave, random
import numpy as np
import sounddevice as sd

SR = 16000
BASE = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(BASE, "logs", "nome")

COMANDI = ["che ore sono?", "che impegni ho domani?", "mostrami il calendario", "cerca le mail di PayPal",
           "vai a dormire", "che giorno è oggi?", "ricordami il dentista domani alle dieci", "sparisci",
           "parla più forte", "è arrivato il referto?"]

NEGATIVE = ["Gli otto giorni sono passati", "Il gatto dorme sul divano", "Ehi tu, vieni qui", "Giotto era un pittore",
            "Che biscotto buono", "Domani alle diciotto", "Si è rotto il rubinetto", "Ho detto di no",
            "Stasera faccio il risotto", "Ho giocato al lotto", "Che ghiotta questa torta", "Ehi, ciao, come stai?",
            "Mi passi il telecomando?", "Ho preso le pastiglie", "Che ore sono?", "Oggi fa freddo", "Dove sono gli occhiali?",
            "Pronto? Sì, ti richiamo dopo", "Accendi la luce per favore", "Il dottore ha detto di riposare",
            "Hai visto il telegiornale?", "Domani piove", "Ecco fatto", "Il cappotto è nell'armadio", "Otto più otto fa sedici",
            "Ehi, guarda qui", "Che bello", "Lo so, lo so", "Vado a fare la spesa", "Ho mangiato troppo"]


def lista():
    random.seed(7)
    l = []
    for modo, n in (("normale", 8), ("a bassa voce", 8), ("sussurrando", 4), ("veloce, come viene", 5),
                    ("da lontano (2-3 metri)", 5), ("stanco, distratto", 3)):
        l += [("P", f"({modo})  Ehi Ghiotto")] * n
    for modo, n in (("normale", 4), ("a bassa voce", 3), ("da lontano", 3)):
        l += [("P", f"({modo})  Ghiotto")] * n
    for i, c in enumerate(COMANDI * 2):
        modo = "tutto di fila, senza pause" if i < 10 else "a bassa voce, tutto di fila"
        l.append(("P", f"({modo})  Ehi Ghiotto, {c}"))
    random.shuffle(l)
    neg = [("N", f"(normale)  {t}") for t in NEGATIVE] + [("N", f"(a bassa voce)  {t}") for t in NEGATIVE[:10]]
    # le frasi senza nome in mezzo alle altre: cosi' si dice tutto con naturalezza
    out = []
    for i, x in enumerate(l):
        out.append(x)
        if i % 2 == 1 and neg:
            out.append(neg.pop(0))
    out += neg
    out.append(("L", "(per 20 secondi) STAI IN SILENZIO, lascia i rumori di casa (TV, se c'e')"))
    out.append(("L", "(per 30 secondi) PARLA di quello che vuoi, con naturalezza, SENZA dire Ghiotto"))
    return out


def registra(max_s=7.0, fisso=None):
    blocchi, parlato, silenzio = [], False, 0.0
    t0 = time.time()
    with sd.InputStream(samplerate=SR, channels=1, dtype="float32", blocksize=800) as st:
        while time.time() - t0 < (fisso or max_s):
            x, _ = st.read(800)
            x = x[:, 0].copy(); blocchi.append(x)
            if fisso:
                continue
            e = float(np.sqrt(np.mean(x * x)) + 1e-9)
            if len(blocchi) < 4:
                continue
            fondo = float(np.percentile([np.sqrt(np.mean(b * b)) for b in blocchi[:4]], 50))
            if e > max(2.5 * fondo, 0.0008):      # anche la voce bassissima conta
                parlato, silenzio = True, 0.0
            elif parlato:
                silenzio += 0.05
                if silenzio >= 0.9:
                    break
    return np.concatenate(blocchi), (parlato or bool(fisso))


def salva(f, x):
    y = (np.clip(x, -1, 1) * 32767).astype(np.int16)
    with wave.open(f, "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes(y.tobytes())


def main():
    os.makedirs(OUT, exist_ok=True)
    elenco = os.path.join(OUT, "frasi.tsv")
    fatte = set()
    if os.path.exists(elenco):
        fatte = {l.split("\t")[0] for l in open(elenco, encoding="utf-8")}
    L = lista()
    try:
        print("Microfono:", sd.query_devices(kind="input")["name"])
    except Exception:
        pass
    print(f"\n{len(L)} registrazioni, circa 10 minuti. Parla come parleresti davvero a Ghiotto, anche piano.")
    print("Non serve premere niente: quando smetti di parlare passa da sola alla prossima. Ctrl+C per fermarti.")
    input("\nINVIO per cominciare ")
    try:
        for i, (tipo, t) in enumerate(L):
            nome = f"{tipo}{i + 1:03d}"
            if nome in fatte:
                continue
            while True:
                print(f"\n[{i + 1}/{len(L)}]   {t}")
                time.sleep(0.4)
                if tipo == "L":
                    secondi = 20 if "SILENZIO" in t else 30
                    print(f"   ... registro {secondi} secondi")
                    x, ok = registra(fisso=secondi)
                else:
                    print("   ... parla")
                    x, ok = registra()
                if ok:
                    break
                print("   non ho sentito niente, ripetila (anche piano va bene)")
            salva(os.path.join(OUT, nome + ".wav"), x)
            with open(elenco, "a", encoding="utf-8") as f:
                f.write(f"{nome}\t{tipo}\t{t}\n")
            time.sleep(0.3)
    except KeyboardInterrupt:
        print("\n\nFermato. La prossima volta riprende da qui.")
    print(f"\nLe registrazioni sono in {OUT}")
    print("Comprimi la cartella 'nome' (tasto destro > Comprimi in file ZIP) e mandamela.")
    input("INVIO per chiudere")


if __name__ == "__main__":
    main()
