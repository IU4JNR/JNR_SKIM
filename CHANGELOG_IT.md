# Novità

Tutte le modifiche di JNR_SKM (ex SunSkim). Versione inglese: [CHANGELOG.md](CHANGELOG.md).

## 1.5.5

- Bande affollate: quando tutti i decoder (Canali massimi, 40 per default) sono occupati, un nuovo segnale più forte di almeno 6 dB prende il posto del canale più debole che non ha prodotto un nominativo o è in silenzio da 20 s. Prima una banda affollata riempiva tutti i decoder di segnali deboli e le nuove stazioni forti non venivano mai decodificate (per esempio IU1CZF nella sessione TCI). La riga di stato mostra "decoder tutti occupati" quando un segnale non trova ancora un decoder: aumentare Canali massimi (Impostazioni → Decodifica).
- Controllo di continuità del flusso IQ per tutte le radio (TCI, SmartSDR, SDRconnect): quando arriva meno del 97% dei campioni IQ, la riga di stato mostra "IQ ricevuto NN%" e il log degli spot lo registra. Un flusso IQ incompleto rompe i tempi del Morse, quindi alcune stazioni non vengono decodificate anche se forti.

## 1.5.4

- Uno spot ora resta finché è in aria il canale del decoder che ha trovato la stazione, qualunque nominativo il canale mostri in quel momento. Una stazione che fa run spesso non trasmette il proprio nominativo a ogni passaggio ("TU", "5NN", il nominativo di chi chiama) e il suo spot veniva cancellato allo scadere del silenzio mentre trasmetteva ancora (per esempio HA8RM a 57 dB, cancellato dopo 26 s).
- Una copia sbagliata spottata dallo stesso canale (RA6LIE al posto di RA6LUU) viene cancellata appena viene spottato il nominativo giusto; prima restava.
- Modo TEST: quando il voto corregge il nominativo di una stazione già spottata, il nominativo corretto viene spottato subito; prima il vecchio spot veniva cancellato e la stazione restava senza spot finché non chiamava di nuovo CQ.
- Nuovo log degli spot per TCI e SmartSDR (tasto destro → Apri log degli spot, %APPDATA%\JNR_SKM\spots.log): ogni spot inviato e cancellato, con il motivo e da quanto era stato inviato e sentito l'ultima volta.
- Il limite dei 44 WPM conta solo il tempo in cui la stazione manipola. Mentre una stazione ascolta, il rumore fa salire la stima della velocità senza decodificare nulla; dopo 8 s il suo spot veniva cancellato molto prima del tempo di silenzio (60 s), per esempio OM6RLL cancellato dopo 29 s.

## 1.5.3

- Lo spot di una stazione forte non viene più cancellato da un suo "fantasma" debole. Un decoder a 20 Hz da un segnale forte può leggere lo stesso nominativo a pochi dB e con una velocità assurda; quando quel fantasma superava i 44 WPM, o la sua copia cambiava, cancellava lo spot della stazione vera, che tornava poco dopo con i valori del fantasma (per esempio S53R: 46 dB, cancellato dopo 26 s, ritornato a 2 dB). Ora uno spot viene cancellato in questo modo solo se nessun altro canale entro 300 Hz decodifica ancora quel nominativo o lo ha ancora nel suo testo.

## 1.5.2

- Gli spot non spariscono più mentre la stazione è ancora in aria. Il limite dei 44 WPM ora agisce solo se la velocità resta sopra i 44 WPM per 8 secondi: una sola lettura di velocità sbagliata (segnale debole, due stazioni sulla stessa frequenza) cancellava subito lo spot, nascondeva l'etichetta e impediva di riportare il nominativo, per cui alcuni segnali sembravano non decodificati.
- Pile-up: quando più stazioni si alternano sulla stessa frequenza, uno spot resta finché il suo nominativo viene ancora trasmesso lì (per esempio il DX che risponde "HA8RD 5NN TU VK6LW"); prima lo spot del DX veniva cancellato 60 s dopo che l'etichetta era passata a un chiamante.
- SmartSDR: una seconda sessione (o un altro programma) non toglie più il panadapter alla prima. Se il panadapter porta già un altro canale DAX IQ, JNR_SKM usa un panadapter senza DAX IQ oppure chiede di assegnarne uno in SmartSDR; prima spostava il panadapter sul proprio canale e l'altra sessione perdeva il flusso IQ, quindi i suoi spot sparivano.

## 1.5.1

- RBN: lo stesso nominativo non viene inviato di nuovo a RBN Aggregator prima che siano passati 10 minuti, a meno che la frequenza sia cambiata di almeno 200 Hz (prima un nuovo spot della stessa stazione partiva subito).
- Le note di rilascio citano SDRplay (SDRconnect) tra le radio supportate.

## 1.5

- **JNR_SKM ora funziona anche con SDRconnect**, quindi con i ricevitori SDRplay RSP: nuova sorgente IQ **SDRc** (barra, o Impostazioni → Connessione → SDRconnect). JNR_SKM si collega alla WebSocket API di SDRconnect (porta 5454; SDRconnect 1.0.6 o successiva con WebSocket server e Full IQ attivi), prende il flusso IQ alla velocità del dispositivo e decodifica una banda di 48 / 96 / 192 / 384 kHz attorno al VFO di SDRconnect; la banda segue il VFO quando si avvicina al bordo. Un clic su una stazione sintonizza il VFO. Niente split e niente spot sul waterfall di SDRconnect; telnet, cluster esterno e RBN funzionano come sempre.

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
