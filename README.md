# Ghiotto

**Ghiotto è un assistente per Windows 11 con l'aspetto di un simpatico gatto.**
Quando lo chiami con «Ehi Ghiotto» compare in un angolo dello schermo, si alza e ti ascolta;
quando non serve più sparisce da solo.
Capisce l'italiano, parlato e scritto, e risponde a voce. Ascolto, voce e comprensione girano
sul computer di casa: niente cloud e niente abbonamenti.

È pensato per chi vuole usare il computer parlando in modo normale:
«segna il dentista domani alle 10», «che impegni ho la settimana prossima?», «cerca le mail di Enel».

## Cosa sa fare

### Si chiama a voce
- «Ehi Ghiotto» lo sveglia: compare, si alza e ascolta. Finché è in piedi si parla normalmente, senza ripetere il nome.
- Dopo 30 secondi di silenzio sparisce da solo, senza dire niente.
- Si può richiamare anche con Alt + Barra spaziatrice o dall'icona vicino all'orologio, e gli si può scrivere nella barra sotto il gatto.
- Un clic sul gatto mentre parla lo fa stare zitto subito.

### Appuntamenti e calendario
- «Segna il dentista domani alle 10», «giovedì alle 17 ho il commercialista»: ripete quello che ha capito e chiede conferma («…giusto?»).
- Se manca qualcosa lo chiede: cosa, che giorno, a che ora («Di mattina o di sera?»).
- Impegni che si ripetono: «ogni lunedì alle 9 ho la ginnastica», «il 5 di ogni mese pago l'affitto».
- Spostare e cancellare: «sposta il dentista a venerdì alle 11», «cancella il dentista».
- Elenchi: «che impegni ho domani?», «la settimana prossima», «a gennaio», «nel 2027», e anche al passato («che impegni avevo il mese scorso?»).
- Legge i calendari di Google e Outlook (con un link, senza chiavi) e quello di Thunderbird.

### Promemoria
- Mezz'ora prima di un impegno (o quanto scelto) bussa sul vetro e lo dice a voce, finché gli si risponde.
- Da tre giorni prima ricorda ogni giorno gli impegni in arrivo: «Ti ricordo che dopodomani hai un impegno: alle 10 dal dentista.»
- All'accensione del computer dice gli impegni della giornata.
- Se si vuole, manda gli impegni del giorno su WhatsApp, alla propria chat.

### Posta
- Cerca nelle mail di Thunderbird, anche vecchie e anche nel testo dei PDF allegati: «cerca le mail di Enel», «le mail di novembre», «le ultime», «tutte le mail».
- Restringe per mittente, destinatario, parola o periodo.
- Mostra l'anteprima della mail senza aprire Thunderbird.
- La posta è in sola lettura: non cancella, non sposta e non invia niente.

### Ricerca nel computer
- Trova file, cartelle, programmi e impostazioni di Windows mentre si scrive.
- Tollera gli errori di battitura («ospedle») e conosce i sinonimi.
- Cerca anche dentro i documenti e tiene conto del tipo di file («word», «pdf», «foto»).
- Fa i conti semplici: «230 per 12», «20 percento di 150».
- Tasti per cercare solo in una sezione: App, Cartelle, File, Email, Calendario, Video, Musica, Foto.
- Anteprima con la barra spaziatrice (foto, PDF, Word, mail e gli altri file che Windows sa mostrare); con le frecce si passa da un risultato all'altro.
- «Apri …» avvia direttamente un programma.

### Altro
- Note a voce: «ricordati che ho messo i documenti nel cassetto» e poi «dove ho messo i documenti?».
- Domande sul passato: «quando sono andato dal dentista l'anno scorso?».
- Appunti: la striscia degli ultimi testi copiati, tenuta solo in memoria; le password non vengono tenute.

## Addestrato sull'italiano

Tutto quello che serve per capire e parlare gira in locale, sul processore, senza scheda grafica.

| Parte | Come funziona |
|---|---|
| Ascolto | Silero VAD e NVIDIA Parakeet TDT 0.6B v3 (tramite onnx-asr) |
| Il nome «Ehi Ghiotto» | un rilevatore addestrato apposta su quella frase |
| Capire le frasi | regole scritte per l'italiano e un classificatore d'intenti (multilingual-e5-small) addestrato su migliaia di modi di dire italiani |
| Date e orari | «dopodomani alle cinque e mezza», «tra due settimane», «la prima settimana di marzo», mesi e parole scritti male |
| Voce | Piper, con una voce italiana fatta apposta per Ghiotto; mai la voce di Windows |

L'elenco delle frasi che capisce è in [Modi_di_dire.txt](Modi_di_dire.txt).

## Riservatezza

- Audio, calendario, posta e indice dei file restano sul computer.
- I collegamenti con l'esterno sono facoltativi: i calendari di Google e Outlook e il messaggio su WhatsApp.
- La posta e il calendario di Thunderbird si possono solo leggere.
- Quello che si scrive nella barra non finisce nel registro del programma.
- Gli appunti copiati stanno solo in memoria e le password vengono saltate.

## Com'è fatto

| Cartella | Contenuto |
|---|---|
| `src/Ghiotto.App` | l'applicazione Windows (C#, .NET 8, WPF): il gatto, la barra, l'elenco dei risultati, le anteprime, le impostazioni |
| `src/Ghiotto.Core` | il «cervello»: capisce le frasi, tiene calendario e promemoria, cerca nella posta, guida la conversazione |
| `tests/Ghiotto.Core.Tests` | circa 9.000 prove automatiche, con un simulatore della conversazione |
| `cerca` | il motore di ricerca nel computer, scritto in Rust |
| `voce` | il motore vocale in Python: ascolto, voce e riconoscimento del nome |
| `installa` | gli script di installazione e le istruzioni per l'uso |
| `strumenti_test` | attrezzi usati per le prove |

## Stato del progetto

Ghiotto è un progetto personale, ancora in prova.

In questo repository c'è il codice sorgente. Non ci sono i filmati del gatto, i suoni e i modelli
(voce, ascolto, classificatore, rilevatore del nome): con il solo repository il programma si compila
e le prove girano, ma non si ottiene un'installazione completa.

Per usarlo servono Windows 11 a 64 bit, almeno 8 GB di memoria, circa 3 GB di spazio su disco
e un microfono. Per la posta serve Thunderbird.

## Compilare e provare

Servono .NET 8, Rust e, per il motore vocale, Python 3.11.

Le prove del «cervello» girano anche fuori da Windows:

```bash
dotnet test tests/Ghiotto.Core.Tests -c Release
```

Sono 8.972 prove. Senza il classificatore addestrato, che qui non c'è, 43 non passano: sono frasi
che Ghiotto capisce solo con quello. Chi ha il modello lo indica con la variabile `GHIOTTO_CLS_MODELLO`
(la cartella che contiene `intenti_int8.onnx`) e allora passano tutte.

Il motore di ricerca:

```bash
cd cerca && cargo test --release
```

L'applicazione Windows:

```bash
dotnet publish src/Ghiotto.App -c Release -r win-x64 --self-contained
```

## Licenza

Copyright © 2026 gli autori di Ghiotto.

Ghiotto è software libero: si può usare, modificare e ridistribuire secondo i termini della
[GNU General Public License, versione 3](LICENSE). È distribuito senza alcuna garanzia.

## Dati di altri autori

Tre elenchi di parole vengono da progetti liberi e mantengono la loro licenza:

| File | Da dove viene | Licenza |
|---|---|---|
| `cerca/sinonimi.txt` | thesaurus italiano di LibreOffice (Daniela Volta, Giovanni Zuliani, Davide Prina, Andrea Pescetti, LibreItalia - Marina Latini) | GNU GPL 3 |
| `src/Ghiotto.Core/parole_vere_it.txt` | dizionario e thesaurus italiano di LibreOffice (LibreItalia - Marina Latini e altri autori) | GNU GPL 3 |
| `src/Ghiotto.Core/parole_it.txt` | [FrequencyWords](https://github.com/hermitdave/FrequencyWords) di Hermit Dave, dati di OpenSubtitles 2018; qui solo le parole, ripulite | [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/deed.it) |

Il testo della GNU GPL 3 è nel file [LICENSE](LICENSE).
I file originali di LibreOffice sono nel suo [archivio dei dizionari](https://github.com/LibreOffice/dictionaries/tree/master/it_IT).
