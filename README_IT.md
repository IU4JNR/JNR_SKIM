# JNR_SKM by IU4JNR — Skimmer CW / RTTY per SunSDR2 (TCI), FlexRadio (SmartSDR) e SDRplay (SDRconnect)

*(ex SunSkim)* · [English](README.md) · **[Guida all'uso](docs/HELP_IT.md)**

JNR_SKM è uno skimmer CW e RTTY multicanale per **SunSDR2 / ExpertSDR3** (via **TCI**) e **FlexRadio** (via API SmartSDR e
**DAX IQ**). Preleva il flusso IQ, decodifica tutte le stazioni nella finestra di decodifica e invia gli spot al panadapter
della radio, a un log tramite il server telnet, o a entrambi.

## Download

Dalla pagina **[Releases](../../releases/latest)** (Windows 10/11 x64, non serve installare .NET):

- `JNR_SKM_V<versione>_Setup.exe` — **installer**: si sceglie italiano o inglese all'avvio; installa in
  `C:\Programmi\JNR_SKM` (o solo per l'utente corrente), con menu Start, icona sul desktop facoltativa,
  regola del firewall e disinstallatore.
- `JNR_SKM_V<versione>.exe` — **portatile**: un solo eseguibile, basta avviarlo.

Impostazioni, MASTER.DTA, cty.dat e preset dei country sono in `%APPDATA%\JNR_SKM` e restano dopo aggiornamenti e disinstallazione.

## Finestra principale

- **Orizzontale**: tutta la larghezza dello schermo, 1/4 dell'altezza, aperta in **alto** (le altre sessioni sotto).
  Ridimensionabile, posizione ricordata (tasto destro → *Ripristina dimensioni*). **Ctrl + rotella** ingrandisce testo
  ed etichette. *Sempre in primo piano* attivabile dalla barra o dal tasto destro.
- **Waterfall a caduta** con la scala in alto e i nominativi sotto, su **1–12 righe** se si sovrappongono.
  Le righe di nominativi vanno da 1 a 12: trascina il divisore fra waterfall ed etichette.
  Accanto al nominativo: velocità CW in WPM (o "RY" per l'RTTY). Il tooltip mostra frequenza, SNR, velocità, country e testo.
- **Stile del menu a scelta**: due colonne fisse ai lati del waterfall (radio a sinistra, strumenti e indicatori a destra)
  oppure la barra minimale a scomparsa in alto (mouse sul bordo alto o clic sulla linguetta "▾ menu").
  Impostazioni → Visualizzazione → *Stile del menu*, o tasto destro → *Menu laterale*.
- Finestra **Novità** al primo avvio di una nuova versione (tasto destro → *Novità* per riaprirla).
- Con lo split attivo il filtro caratteri fantasma passa da solo a Forte e torna al tuo livello quando lo split si spegne.
- **Clic su una stazione** = sintonizza la radio (VFO B con split, altrimenti VFO A). Senza split il waterfall si centra
  sullo spot (tasto Home o tasto destro → *Waterfall sulla finestra di decodifica* per tornare).

## Decodifica

- CW adattivo (circa 12–50 WPM) e RTTY 45,45 baud / 170 Hz; modo CW, RTTY o CW+RTTY.
- **Voto sui nominativi**: ogni lettura è un voto e vince la più sensata. Le copie parziali o sbagliate (I8EYP o IZ8E per
  IZ8EYP, V4RTG per SV4RTG) si sommano al nominativo completo e non diventano spot; aiutano MASTER.DTA e i prefissi cty.dat.
  Le parole attaccate vengono tolte (EA5AAFK → EA5AAF). Se il voto corregge un nominativo, lo spot sbagliato viene cancellato.
- **Anti-fantasma**: larghezza filtri, SNR minimo per carattere, filtro parole implausibili, limiti di banda CW/RTTY.
- **Doppioni**: stesso nominativo (o copia simile) entro 200 Hz → resta solo il segnale più forte.
- Le letture CW sopra i 44 WPM sono considerate rumore: non vengono spottate e lo spot esistente viene cancellato.

## Modalità Nor/DXPed o TEST

- **Nor/DXPed**: si spotta ogni nominativo; lo spot va via dopo 60 s di silenzio; split e 5NN attivi.
- **TEST** (contest): si spotta solo chi chiama **CQ / TEST / QRZ**; dopo **30 s** di silenzio bordo bianco, dopo altri
  **10 s** etichetta e spot cancellati; split e 5NN disattivati.

## Uscita RBN

L'**uscita per RBN Aggregator** (attivabile/disattivabile) fa comportare il server telnet come CW Skimmer, così RBN Aggregator
inoltra gli spot alla Reverse Beacon Network come `NOMINATIVO-#`. Partono solo i nominativi decodificati e confermati
(facoltativamente solo quelli in MASTER.DTA). Con l'uscita attiva il DX cluster esterno è disattivato.

## Split, stazione DX e 5NN

- Con lo **split** la finestra di decodifica parte da **VFO A + 500 Hz** con la larghezza scelta (500 Hz … 20 kHz).
  **Si decodifica solo ciò che cade nella finestra.**
- Il waterfall mostra insieme stazione DX (VFO A) e finestra, e **resta fermo**.
  - La **linea della stazione DX (VFO A) è gialla** e il suo **nominativo è rosso su sfondo bianco**: letto da un decoder
    dedicato sul VFO A oppure, finché non è letto, preso dall'ultimo spot del cluster telnet su quella frequenza.
  - La **linea rossa è il VFO B** (trasmissione) e segue il VFO della radio.
- **Evidenziazione 5NN** (solo con split e solo nella finestra): etichetta lampeggiante, avviso con la frequenza e spot rosso.
- **Marcatori** `[` `]` sul panadapter all'inizio e alla fine della finestra, cancellati quando lo split si spegne.

## Spot e telnet

- Spot al panorama SunSDR2 (TCI) e/o al panadapter SmartSDR; uno spot resta finché la stazione trasmette e viene
  cancellato dopo 60 s di silenzio (regolabile).
- **Server telnet** (porta 7300) in formato DX cluster per Log4OM e altri log (`127.0.0.1:7300`).
- **Cluster telnet esterno** (Impostazioni → *Cluster*): host, porta, nominativo, comandi dopo il login. Gli spot del cluster
  vengono inoltrati dal server telnet insieme a quelli dello skimmer, con lo stesso filtro country. L'indicatore
  **● Cluster** è verde se collegato, giallo durante il collegamento o dopo 5 minuti senza dati, rosso in caso di errore.

## Filtro country

Nella scheda **Country** si spuntano uno o più country DXCC. Con il filtro attivo si vedono e si spottano solo le
stazioni dei country approvati; compare l'indicatore **CTY FLT ON**. Le selezioni si salvano come **preset** con un
nome (es. per un contest regionale) e si richiamano, modificano o eliminano. Il country viene da **cty.dat** di AD1C,
incluso nel programma e aggiornabile da Impostazioni o automaticamente.

## MASTER.DTA e aggiornamenti

- MASTER.DTA scaricabile con un clic o caricabile da file; un nominativo presente è confermato alla prima copia.
- All'avvio e ogni 12 ore JNR_SKM controlla nuove versioni di MASTER.DTA e cty.dat e una nuova release su GitHub:
  in quel caso compare il pulsante verde **⬆ Aggiorna a Vx.y**, che scarica e installa l'aggiornamento.

## Sorgenti, sessioni, lingua

- **TCI** (SunSDR2 / ExpertSDR3, porta 40001), **SmartSDR** (FlexRadio, API TCP 4992 + DAX IQ via UDP) o **SDRconnect**
  (SDRplay, WebSocket API porta 5454 con Full IQ; banda di 48–384 kHz attorno al VFO, senza split).
- Fino a 9 **sessioni** contemporanee, ognuna con le proprie impostazioni (`JNR_SKM.exe --sessione 2`).
- Lingua scelta nell'installer, modificabile in Impostazioni → *Visualizzazione* → *Lingua*.

Documentazione completa in inglese: [README.md](README.md).

73 de IU4JNR

---

> Il codice sorgente è mantenuto in un repository privato. Questo repository contiene solo README, documentazione, changelog e installer (vedi **Releases**).
