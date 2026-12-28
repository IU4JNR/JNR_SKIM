# Novità

Tutte le modifiche di JNR_SKM (ex SunSkim). Versione inglese: [CHANGELOG.md](CHANGELOG.md).

## 2.2.3

- **Due caselle experimental in Impostazioni → Spot, sotto Trend Bar**: *Invia i 5NN anche al panadapter della radio* e *Invia la Trend Bar anche al panadapter della radio*. Sono **disattivate di default**: i segni 5NN e la Trend Bar si vedono sempre sul waterfall di JNR_SKM, e solo con la casella attiva vengono mandati anche alla radio come spot (su TCI alcune radio smettono di mostrare gli spot, su SmartSDR non tutti i simboli vengono visualizzati).

## 2.2.2

- **Le frecce della Trend Bar puntano verso dove risponde il DX**: a sinistra ⇐ / `<--`, a destra ⇒ / `-->`; le frecce doppie sono ora vere frecce doppie (⇐ ⇒), senza il segno "=" che SmartSDR non accettava. Le frecce hanno un colore a scelta.
- **TCI: i simboli non spariscono più**: ExpertSDR smette di mostrare gli spot con caratteri non ASCII, quindi su TCI i simboli partono in ASCII semplice (▼ = v, ◄ ► = < >, ⇐ ⇒ = <= =>, ➽ = ->). SmartSDR riceve i simboli veri. I tre segni 5NN ora si distinguono per spazi finali invisibili.
- **Schede delle impostazioni**: *Spot* (rinominata da Spot / Telnet), poi MASTER.DTA, Filtro country, Cluster (ora con il server Telnet e l'RBN, poi Ham Alert), Visualizzazione, Connessione e Aggiornamenti.

## 2.2.1

- **Schede delle impostazioni riordinate**: Decodifica per prima, *Filtro country*, Ham Alert ora dentro la scheda Cluster, Connessione penultima e Aggiornamenti ultima.
- **Il 5NN sparisce**: lo spot 5NN sulla radio e l'avviso 5NN in alto a destra sul waterfall spariscono dopo 30 s (regolabile) o appena ne appare uno più recente. Una stazione con il suo nominativo mantiene lo spot normale: sparisce solo il colore 5NN.
- **I simboli della Trend Bar**: scegli uno stile (triangoli ◄ ►, frecce singole --> <--, frecce doppie ==> <==, frecce con piuma ➽) oppure scrivi i tuoi per sinistra e destra e si può impostare la **dimensione** della Trend Bar e delle frecce dei 5NN sul waterfall (Impostazioni → Spot / Telnet). La radio disegna le etichette degli spot con il suo carattere, quindi la dimensione vale solo per il waterfall.

## 2.2

- **DeepCW nelle finestre slice**: lavora solo finché c'è un segnale sopra una soglia (Impostazioni → Decodifica, regolabile), così il rumore non diventa più testo spurio, e il suo "orecchio" è più stretto (±50 Hz). Non si eseguono più elaborazioni per i canali fuori dalla finestra dello split.
- **Salto del VFO**: il testo della frequenza precedente viene cancellato; torna il testo del QSO che è già sulla nuova frequenza (dallo skimmer, o visto lì pochi minuti prima).
- **Colore della riga del titolo**: frequenza e velocità hanno un colore proprio, indipendente da quello del nominativo (tasto destro sulla finestra).
- **Ultimi tre 5NN** sul panadapter (radio e waterfall): simbolo a scelta (predefinito ▼), verde il più vecchio, giallo l'intermedio, rosso il più recente.
- **Trend Bar** (disattivata di default): una freccia rossa accanto al VFO B verso il lato dove risponde il DX.
- **Ham Alert**: avvisi sul telefono tramite un bot Telegram (5NN in una finestra slice o nello skimmer, nominativi e prefissi wanted, radio o cluster scollegato, PC lento). I passi per attivarlo sono nell'help.
- Le etichette degli spot possono ora contenere simboli non ASCII (UTF-8 verso la radio).

## 2.1.4

- **Pulizia del testo**: le serie di E ("E", "EEE", "EEEEE") e le lettere ripetute sono trattate come errori e tolte: nelle finestre slice dividono il testo, così il nominativo resta separato dal resto.
- **Le abbreviazioni standard vengono separate dal nominativo**: "DEIU4JNR" diventa "DE IU4JNR", "IU4JNRGM" diventa "IU4JNR GM" (anche GA, GE, GN, TNX, TKS, 73, TU, KN, BK, PSE, QRZ e altri codici Q). Un nominativo già decodificato che poi compare unito ad altri caratteri viene confrontato con questo elenco prima di considerarlo un nominativo nuovo, sia nel decodificatore (il nominativo mantiene i suoi voti) sia nel testo mostrato (finestre slice e suggerimenti dei canali).

## 2.1.3

- **DeepCW più veloce**: il testo si assesta prima (guardia di "congelamento" 1 s invece di 2 s, bordo destro di ogni finestra con dissolvenza di 0,5 s), le finestre delle slice eseguono la rete due volte al secondo e la finestra di analisi predefinita è 6 s invece di 8 s. Vengono elaborati solo i canali con un segnale recente, come prima.
- La barra di stato mostra il tempo medio della rete per finestra (es. "DeepCW 85 ms") e segnala se il PC è troppo lento. In tal caso riduci il numero di canali DeepCW nelle Impostazioni.

## 2.1.2

- **Nominativo nella barra del titolo**: appena un nominativo viene decodificato più volte in una finestra slice, compare in **grassetto** nella barra del titolo, accanto alla frequenza (col colore dei nominativi). Ha **carattere e dimensione propri**, indipendenti dal testo della finestra: tasto destro → "Carattere nominativo (titolo)…".

## 2.1.1

- **Finestre slice senza cornice e senza pulsanti**: tutta la finestra è testo. Si sposta trascinandola in qualsiasi punto, si ridimensiona dai bordi. **Il tasto destro apre subito le impostazioni**: colore di sfondo, **colore del testo**, carattere, trasparenza, lampeggio su 5NN, sempre in primo piano e **nominativi con un colore a scelta** (attivabile, colore a piacere).
- La frequenza nel titolo della finestra è quella del VFO (non salta più di qualche Hz) e la finestra resta sul segnale che sta seguendo finché è entro 3 dB dal più forte nei dintorni (niente salti tra le stazioni in un pile-up).

## 2.1

- **Finestre di decodifica per ogni slice.** Una finestra separata decodifica la slice A, la slice B appena si attiva lo SPLIT, e ogni altra slice (C, D…) presente nella radio. Ogni finestra decodifica la propria slice in modo indipendente dallo skimmer, in CW, con DeepCW se attivo, e **segue il VFO**: se sintonizzi, il decoder segue il segnale entro ±75 Hz; se il VFO salta su un'altra frequenza la finestra va a capo e decodifica il nuovo segnale. Titolo: slice, frequenza, velocità.
- Le finestre sono **senza bordo**: si spostano trascinando la striscia in alto, si ridimensionano dai bordi, ognuna si muove in modo indipendente. Tasto destro (o il pulsante ⚙) per colore di sfondo e del testo, carattere, trasparenza e "lampeggia su 5NN". La spunta **Sopra** tiene la finestra sopra a qualunque altro programma. Posizione, dimensioni e aspetto vengono salvati. Restano visibili anche quando lo skimmer principale è ridotto a icona.
- **La finestra lampeggia in giallo quando legge 5NN** (di default la slice B e le successive; la slice A resta fissa, a meno di attivarlo nelle sue impostazioni).
- Mostrare o nascondere tutte le finestre: tasto destro sulla finestra principale → Finestre di decodifica delle slice. Con SDRconnect, che ha un solo VFO, c'è solo la finestra A.

## 2.0

- **Decodificatore neurale DeepCW.** Il CW ora viene letto dalla rete neurale DeepCW (modello di e04, licenza MIT), che copia segnali deboli, con QSB e rumorosi molto meglio del decodificatore classico. Nei test legge senza errori un segnale con rapporto segnale/rumore di 0 dB in 500 Hz. È attivo di default: Impostazioni → Decodifica → Motore di decodifica CW (Classico / DeepCW). La rete è inclusa nel programma (nessun download) e funziona offline.
- Ogni canale CW viene estratto dal flusso IQ, trasformato in audio e dato alla rete una volta al secondo; viene letto solo il segnale sulla frequenza del canale (±75 Hz), quindi un vicino forte non produce più testo misto. Il testo compare circa 2–3 secondi dopo la trasmissione.
- DeepCW usa CPU: al massimo 24 canali la usano contemporaneamente (Impostazioni → Decodifica; gli altri canali usano il decodificatore classico), su thread in background che non disturbano i flussi della radio. Se la rete non si carica, la riga di stato lo dice e si usa il classico.
- Spot, voto sui nominativi, riquadro lampeggiante, log degli spot e il resto funzionano come prima; il decodificatore classico continua a misurare velocità e livello del segnale.
- Licenze di DeepCW (MIT, e04) e ONNX Runtime (MIT, Microsoft): THIRD_PARTY_NOTICES.md nella cartella del programma.

## 1.6

- **JNR_SKM ora funziona anche con SDRconnect**, quindi con i ricevitori SDRplay RSP: nuova sorgente IQ **SDRc** (barra, o Impostazioni → Connessione → SDRconnect). JNR_SKM si collega alla WebSocket API di SDRconnect (porta 5454; SDRconnect 1.0.6 o successiva con WebSocket server e Full IQ attivi), prende il flusso IQ alla velocità del dispositivo e decodifica una banda di 48 / 96 / 192 / 384 kHz attorno al VFO di SDRconnect; la banda segue il VFO quando si avvicina al bordo. Un clic su una stazione sintonizza il VFO. Niente split e niente spot sul waterfall di SDRconnect; telnet, cluster esterno e RBN funzionano come sempre.
- **Spot ed etichette durano finché la stazione è in aria.** Uno spot resta finché è in aria il canale del decoder che ha trovato la stazione, qualunque nominativo mostri il canale in quel momento (chi fa run spesso non trasmette il proprio nominativo a ogni passaggio); in un pile-up uno spot resta finché il suo nominativo viene ancora trasmesso su quella frequenza. Le etichette sullo skimmer durano quanto lo spot: una stazione che si ferma ad ascoltare mantiene l'etichetta per il tempo di silenzio impostato in Impostazioni → Spot. Prima spot ed etichette sparivano molto prima.
- Limite dei 44 WPM: una stazione è considerata rumore solo se la velocità resta sopra i 44 WPM per 8 secondi di manipolazione (non mentre ascolta), e una copia debole di una stazione forte a 20 Hz non può più cancellare o prendere lo spot e l'etichetta della stazione vera.
- **Riquadro giallo lampeggiante** attorno a un nominativo letto una volta e non ancora confermato; il riquadro diventa fisso quando il nominativo è confermato (letto di nuovo, o presente in MASTER.DTA).
- Una copia sbagliata spottata dallo stesso canale (RA6LIE al posto di RA6LUU) viene cancellata appena viene spottato il nominativo giusto. Modo TEST: la correzione di una stazione già spottata viene spottata subito.
- **Bande affollate**: i picchi che stanno su un segnale largo (SSB, QRM a banda larga) non occupano più decoder, e quando i decoder sono tutti occupati un nuovo segnale più forte di almeno 6 dB prende il posto del canale più debole senza nominativo. Le stazioni forti vengono decodificate subito invece che con molto ritardo. "Decoder tutti occupati" nella riga di stato vuol dire che un segnale forte è rimasto fuori: aumentare Canali massimi.
- Nuovi valori di default: soglia di rilevamento 13 dB e 60 canali (le impostazioni già salvate mantengono i loro valori).
- **Log degli spot** per tutte le radio (tasto destro → Apri log degli spot, %APPDATA%\JNR_SKM\spots.log): ogni spot inviato e cancellato, ogni etichetta tolta dallo skimmer, con il motivo.
- Controllo di continuità del flusso IQ (TCI, SmartSDR, SDRconnect): "IQ ricevuto NN%" nella riga di stato quando arriva meno del 97% dei campioni IQ.
- SmartSDR: una seconda sessione non toglie più il panadapter alla prima (lo spostava sul proprio canale DAX IQ e l'altra sessione perdeva l'IQ).
- RBN: lo stesso nominativo non viene inviato di nuovo a RBN Aggregator prima che siano passati 10 minuti, a meno che la frequenza sia cambiata di almeno 200 Hz.

## 1.4

- **Stile del menu a scelta**: due colonne fisse ai lati del waterfall (a sinistra la radio: connetti, TCI/Flex, modo, larghezza di decodifica, soglia dB, stato dello split; a destra gli strumenti: pulisci, sempre in primo piano, impostazioni, nuova sessione, guida, indicatori, aggiornamento) oppure la barra a scomparsa in alto come prima. Impostazioni → Visualizzazione → Stile del menu, o tasto destro → Menu laterale; il cambio è immediato. Le colonne si ingrandiscono con Ctrl + rotella.
- Con le colonne laterali gli indicatori TEST, Cluster, CTY FLT ON e RBN sono nella colonna destra: sopra il waterfall non viene disegnato nulla.
- Con lo split attivo il filtro caratteri fantasma passa da solo a Forte e, quando lo split si spegne, torna al livello impostato da te (l'impostazione salvata non cambia).
- Finestra "Novità" al primo avvio di una nuova versione, con le modifiche di questa release e di quella precedente; si riapre dal menu del tasto destro.
- Changelog in inglese e in italiano (CHANGELOG.md, CHANGELOG_IT.md).
- Comprende tutte le correzioni per RBN Aggregator delle versioni 1.3.3 – 1.3.8.

## 1.3.8

- RBN Aggregator: corretto definitivamente "Primary Skimmer Callsign Or Grid Square Is Invalid". Skimmer Server scrive l'operatore su due righe ("... is operated by JNR_SKM, NOMINATIVO" e poi "in PAESE (LOCATORE)"): Aggregator prende il nominativo come ultima parola della prima riga e il locatore dalla seconda.

## 1.3.7

- RBN Aggregator restava fermo su "Please enter your callsign:": invia l'Invio come CR NUL senza LF, e JNR_SKM aspettava un LF che non arrivava mai. Ora una riga finisce anche con il solo CR, così login e risposta a SKIMMER/SETT funzionano.

## 1.3.6

- RBN Aggregator: corretto "Primary Skimmer Callsign Or Grid Square Is Invalid". La parte del banner sull'operatore ora ha tutti i campi, come la scrive CW Skimmer ("is operated by JNR_SKM, NOMINATIVO in PAESE (LOCATORE)"); con il QTH vuoto Aggregator leggeva il locatore come nominativo. Il locatore ora è obbligatorio per l'uscita RBN (senza, l'indicatore RBN è rosso).

## 1.3.5

- RBN Aggregator: il banner di accesso non ha più righe vuote. Aggregator smetteva di leggere alla riga vuota dopo "Welcome to the Skimmer Server Telnet cluster port!" e non vedeva mai nome e versione dello skimmer.

## 1.3.4

- RBN Aggregator 6.7 rifiutava JNR_SKM ("funziona solo con CW Skimmer 1.71 o successivo e Skimmer Server 1.3 o successivo"): il banner ora indica la versione di Skimmer Server che Aggregator controlla, scritta come la scrive Skimmer Server ("Skimmer Server v.1.6.0.145 is operated by JNR_SKM x.y, NOMINATIVO in (LOCATORE)"), con JNR_SKM e la sua versione nel campo dell'operatore.

## 1.3.3

- RBN Aggregator: il banner di accesso ora è esattamente quello di Skimmer Server. Con il banner precedente Aggregator si fermava alla prima riga e non faceva il login.

## 1.3.2

- Corretta l'uscita per RBN Aggregator: Aggregator si collegava ma non inoltrava gli spot. Il server telnet ora si comporta come CW Skimmer Server:
  - banner di accesso "Skimmer Server JNR_SKM-x.y is operated by NOMINATIVO" (locatore facoltativo nelle impostazioni);
  - risponde a SKIMMER/SETT, anche prima del login (Aggregator non inoltra nulla da uno skimmer che non risponde);
  - righe di spot con l'SNR per primo e senza modo ("29 dB  34 WPM  CQ", oppure DE per una stazione che non chiama), a colonne fisse;
  - una stazione ancora in aria viene ripetuta ogni 10 minuti; sh/dx mostra gli ultimi spot.

## 1.3.1

- Etichette dei nominativi stabili: ognuna mantiene la sua riga finché resta visibile, e nessuna sparisce con lo zoom (Ctrl + rotella) o quando le righe sono piene.
- Restringendo la finestra di decodifica le stazioni non vengono più eliminate: quelle fuori vista restano in pausa e ricompaiono con il nominativo quando si allarga di nuovo (entro 30 s).
- Le letture CW sopra i 44 WPM sono considerate rumore: non vengono spottate e lo spot già inviato viene cancellato.
- Connetti/Disconnetti, Pulisci e gli altri tasti della barra sono alti come i menu a tendina.
- La modalità DXPed ora si chiama Nor/DXPed (le impostazioni restano).

## 1.3

- Modalità operativa in Impostazioni → Spot / Telnet:
  - **TEST**: si spotta solo chi chiama CQ / TEST / QRZ (parola prima o dopo il nominativo); dopo 30 s di silenzio l'etichetta ha il bordo bianco, dopo altri 10 s etichetta e spot vengono cancellati; split e 5NN disattivati.
  - **DXPed**: spot cancellati dopo 60 s di silenzio (come prima); split e 5NN come prima.
- **Uscita per RBN Aggregator** (attivabile/disattivabile): il server telnet si presenta come CW Skimmer e gli spot partono come NOMINATIVO-#, solo nominativi decodificati e confermati (facoltativamente solo quelli in MASTER.DTA), mai 5NN o spot del cluster. Con l'uscita attiva il DX cluster esterno è spento e non si può attivare.
- Righe dei nominativi: trascina il divisore fra waterfall e nominativi per averne da 1 a 12.
- Scheda Cluster: pulsante **Riconnetti**.
- Guida in inglese e italiano (HTML), con F1, il pulsante "?" o il menu del tasto destro; anche nel repository (docs/HELP.md, docs/HELP_IT.md).
- Cliccando un nominativo la linea del VFO si sposta subito (SmartSDR non sempre conferma la sintonia fatta da JNR_SKM).

## 1.2.1

- Split (funzione 5NN attiva): il waterfall mostra insieme la stazione DX (VFO A) e la finestra di decodifica, e resta fermo.
- La linea della stazione DX (VFO A) è gialla; il suo nominativo è rosso su bianco, letto da un decoder dedicato sul VFO A o, se non ancora letto, preso dall'ultimo spot del cluster telnet su quella frequenza ("(cluster)").
- La linea TX (VFO B) è rossa piena e segue il VFO B della radio; in split il clic su uno spot sposta solo la linea TX.
- La stazione DX non viene mai spottata e il suo 5NN non viene evidenziato.

## 1.2

- Decodifica dei nominativi migliorata: ogni lettura è un voto e vince la copia più sensata. Le copie parziali o sbagliate (I8EYP, IZ8E per IZ8EYP; V4RTG, SV4I per SV4RTG; H3GD per OH3GD) si sommano al nominativo completo invece di diventare spot separati; aiutano MASTER.DTA e i prefissi del cty.dat.
- Le parole attaccate al nominativo vengono tolte (EA5AAFK → EA5AAF, DF1XCDE → DF1XC).
- Quando il voto corregge un nominativo, lo spot della copia sbagliata viene cancellato subito.
- Le letture CW sopra i 60 WPM sono considerate rumore e non vengono spottate.
- SmartSDR: la radio non cancella più gli spot prima che lo faccia JNR_SKM ("Invalid spot index").
- Indicatore del collegamento al cluster nella barra e sopra il waterfall: verde = collegato, giallo = collegamento o nessun dato da 5 minuti, rosso = errore (nuovo tentativo); il tooltip mostra host, spot ricevuti e ultimo spot.
- Indicatore "CTY FLT ON" quando il filtro country è attivo.
- Preset del filtro country: salva i country spuntati con un nome (es. per un contest regionale), richiamali, modificali o eliminali nella scheda Country.
- La finestra si apre in alto sullo schermo (le altre sessioni sotto); la finestra delle impostazioni è più larga.

## 1.1.2

- Cliccando uno spot il waterfall si centra sulla sua frequenza (la cronologia scorre di lato invece di cancellarsi). Fuori dalla finestra di decodifica il waterfall è scurito, così resta chiaro cosa viene decodificato.
- Il tasto Home, o "Waterfall sulla finestra di decodifica" nel menu del tasto destro, torna alla vista normale; lo stesso succede sintonizzando altrove il VFO A.

## 1.1

- Interfaccia orizzontale (dalla 1.1.0-beta1): tutta la larghezza dello schermo, 1/4 dell'altezza, waterfall a caduta, nominativi su un massimo di 3 righe, barra a scomparsa, sempre in primo piano, ingrandimento con Ctrl + rotella.
- Filtro country: scegli più country DXCC nelle impostazioni; si vedono e si spottano solo le stazioni di quei country (radio, SmartSDR, telnet). Opzione per mostrare le stazioni senza nominativo.
- Country ricavato dal cty.dat di AD1C (copia inclusa); aggiornabile da impostazioni, automaticamente o da file. Il country compare nel tooltip del nominativo.
- DX cluster telnet esterno: JNR_SKM si collega a un cluster e inoltra i suoi spot dal proprio server telnet insieme a quelli dello skimmer, con lo stesso filtro country.
- Verifica automatica di nuove versioni di MASTER.DTA e cty.dat sui server.
- Nuove release su GitHub: nella barra compare il pulsante "Aggiorna a Vx.y", che installa l'aggiornamento con un clic.

## 1.1.0-beta1

- Nuova interfaccia orizzontale: tutta la larghezza dello schermo, 1/4 dell'altezza, ridimensionabile; Ctrl + rotella ingrandisce testo ed etichette.
- Waterfall a caduta (frequenza da sinistra a destra, riga più recente in alto); clic sul waterfall per sintonizzare.
- Nominativi decodificati sotto il waterfall, su un massimo di 3 righe se si sovrappongono (prima 5NN e nominativi noti).
- Barra comandi minimale a scomparsa: mouse sul bordo alto o clic sulla linguetta "menu".
- "Sempre in primo piano" attivabile dalla barra o dal menu del tasto destro.

## 1.0.2

- Interfaccia in italiano e inglese; la lingua si sceglie nell'installer e si cambia nelle impostazioni.
- Installer con scelta della lingua; README in inglese.

## 1.0.1

- Più sessioni contemporanee (fino a 9), ognuna con impostazioni, porta telnet, canale DAX IQ e posizione della finestra propri.

## 1.0.0

- SunSkim rinominato in JNR_SKM; le impostazioni vengono migrate da sole e l'installer sostituisce la vecchia installazione.

## Versioni SunSkim precedenti (1.0 – 1.2.5)

- Skimmer CW e RTTY multicanale per SunSDR2 via TCI e FlexRadio via SmartSDR (DAX IQ).
- Finestra di decodifica in split da VFO A +500 Hz, evidenziazione 5NN, marcatori della finestra split sul panadapter.
- Spot al panadapter della radio, server telnet DX cluster per i log, supporto MASTER.DTA.
- Filtri caratteri fantasma, limiti del band plan, eliminazione dei doppioni, gestione dei pacchetti UDP persi per FlexRadio.
