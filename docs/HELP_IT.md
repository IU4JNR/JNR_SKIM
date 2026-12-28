# JNR_SKM — Guida all'uso

*Skimmer CW / RTTY per SunSDR2 (TCI) e FlexRadio (SmartSDR) — di IU4JNR* · [English](HELP.md)

Premi **F1** nel programma per aprire questa guida.

## Indice

1. [Primi passi](#primi-passi)
2. [La finestra principale](#la-finestra-principale)
3. [Barra comandi e tasti](#barra-comandi-e-tasti)
4. [Decodifica](#decodifica)
5. [Modalità operativa: Nor/DXPed o TEST](#modalità-operativa-nordxped-o-test)
6. [Split, stazione DX e 5NN](#split-stazione-dx-e-5nn)
7. [Spot sulla radio](#spot-sulla-radio)
   - [Ultimi tre 5NN e Trend Bar](#ultimi-tre-5nn-e-trend-bar)
   - [Ham Alert (Telegram)](#ham-alert-telegram)
8. [Server telnet (log)](#server-telnet-log)
9. [DX cluster esterno](#dx-cluster-esterno)
10. [Uscita RBN (Reverse Beacon Network)](#uscita-rbn-reverse-beacon-network)
11. [Filtro country e preset](#filtro-country-e-preset)
12. [MASTER.DTA](#masterdta)
13. [Aggiornamenti](#aggiornamenti)
14. [Più sessioni](#più-sessioni)
15. [Impostazioni in breve](#impostazioni-in-breve)
16. [Risoluzione dei problemi](#risoluzione-dei-problemi)

## Primi passi

**SunSDR2 / ExpertSDR3 (TCI)**

1. In ExpertSDR3 abilita il server TCI (Options → TCI), porta **40001**.
2. Avvia JNR_SKM: si collega a `127.0.0.1:40001`; il pallino diventa verde con **TCI IQ** quando arriva il flusso IQ.
3. Se le stazioni appaiono specchiate rispetto al panorama di ExpertSDR, attiva *Inverti I/Q* (Impostazioni → Connessione).

**FlexRadio (SmartSDR)**

1. Scegli **Flex** nella barra (o Impostazioni → Connessione → SmartSDR). Lascia vuoto l'indirizzo IP per la ricerca automatica.
2. In SmartSDR assegna il canale **DAX IQ** (predefinito 1) al panadapter da decodificare. Se non è assegnato, JNR_SKM lo
   assegna al panadapter della slice attiva.
3. L'installer aggiunge la regola del firewall per il flusso UDP; con la versione portatile consenti JNR_SKM quando Windows lo chiede.

**SDRplay (SDRconnect)**

1. In SDRconnect (1.0.6 o successiva) avvia il dispositivo (**Start**), attiva il **WebSocket server** (porta **5454**) e il **Full IQ**.
2. Scegli **SDRc** nella barra (o Impostazioni → Connessione → SDRconnect). Host `127.0.0.1`, oppure l'indirizzo del PC su cui
   gira SDRconnect (consenti la porta 5454 nel suo firewall).
3. JNR_SKM prende il flusso IQ alla velocità del dispositivo e decodifica una banda (48 / 96 / **192** / 384 kHz, Impostazioni →
   Connessione → *Banda decodificata*) attorno al VFO di SDRconnect. Quando il VFO si avvicina al bordo la banda lo segue.
4. Un clic su una stazione sintonizza il VFO di SDRconnect. Non c'è split e gli spot non appaiono sul waterfall di SDRconnect;
   telnet, cluster esterno e RBN funzionano come con le altre radio.

## La finestra principale

- La finestra occupa tutta la larghezza e 1/4 dell'altezza dello schermo, in **alto**. Trascina i bordi per ridimensionarla;
  tasto destro → *Ripristina dimensioni* torna alla misura predefinita.
- **In alto**: scala delle frequenze in kHz.
- **Al centro**: waterfall a caduta (la riga più recente in alto).
- **In basso**: le stazioni decodificate. Ogni etichetta mostra il nominativo (o gli ultimi caratteri) e la velocità CW in WPM
  ("RY" per l'RTTY). Le etichette che si sovrappongono passano alla riga successiva. Un **riquadro giallo lampeggiante** indica
  un nominativo letto una volta e non ancora confermato; il riquadro diventa **fisso** quando è confermato (letto di nuovo,
  o presente in MASTER.DTA). Una stazione che si ferma ad ascoltare mantiene l'etichetta finché vive il suo spot (il tempo
  di silenzio in Impostazioni → Spot).
- **Più righe**: trascina il **divisore** fra waterfall ed etichette (il cursore diventa ↕) per scegliere da 1 a 12 righe di
  nominativi. Allunga la finestra per tenere anche un waterfall grande. L'impostazione viene ricordata.
- **Ctrl + rotella** ingrandisce o riduce testo ed etichette. Le etichette non spariscono mai: ognuna mantiene la sua riga finché resta visibile.
- **Rotella** cambia la larghezza di decodifica (split) o l'intervallo attorno al VFO A.
- **Tooltip** sull'etichetta: frequenza, modo, SNR, velocità, country e testo decodificato.
- **Colori**: verde = CW, azzurro = RTTY, rosso/giallo lampeggiante = 5NN, grigio = non sentita da un po',
  **bordo bianco** = modalità TEST, in silenzio e prossima alla cancellazione.
- **Indicatori** nella colonna destra del menu: `TEST`, `● Cluster`, `CTY FLT ON`, `RBN`.

**Clic**

- Clic su un'**etichetta**: sintonizza la radio su quella stazione (VFO B con split, altrimenti VFO A). Senza split il waterfall
  si centra sulla stazione e la linea del VFO si sposta con lui; **Home** (o tasto destro → *Waterfall sulla finestra di
  decodifica*) torna indietro. Con lo split il waterfall resta fermo e si sposta solo la linea rossa TX.
- Clic sul **waterfall**: sintonizza su quella frequenza.

## Barra comandi e tasti

Due stili di menu (Impostazioni → Visualizzazione → *Stile del menu*, o tasto destro → *Menu laterale*): due colonne strette
ai lati del waterfall, oppure la barra a scomparsa in alto (mouse sul bordo alto o clic sulla linguetta **▾ menu**). Con le colonne:

- **Sinistra — la radio**: stato della connessione, TCI / Flex, Connetti/Disconnetti, modo (CW, RTTY, CW+RTTY), larghezza di
  decodifica, soglia dB, stato SPLIT.
- **Destra — gli strumenti**: Pulisci, In primo piano, Impostazioni ⚙, Nuova sessione +, Guida ?, gli indicatori (TEST,
  ● Cluster, CTY FLT ON, RBN) e, quando esce una nuova versione, il pulsante verde **Aggiorna**.

Le colonne si ingrandiscono con Ctrl + rotella. Tasto destro → *Novità* mostra le modifiche delle ultime due release (si apre
anche da sola una volta al primo avvio di una nuova versione). Con lo split attivo il filtro caratteri fantasma passa da solo
a Forte e torna al tuo livello quando lo split si spegne.

| Tasto | Azione |
|---|---|
| F1 | Questa guida |
| Esc | Cancella tutte le stazioni e gli spot di JNR_SKM |
| Home | Waterfall di nuovo sulla finestra di decodifica |
| Ctrl + rotella | Ingrandisce testo ed etichette |

## Decodifica

- **CW**: rete neurale DeepCW (Impostazioni → Decodifica → Motore di decodifica CW; segnali deboli, con QSB e rumorosi letti molto meglio; il testo compare 2–3 s dopo la trasmissione) oppure decodificatore classico adattivo, circa 12–50 WPM. **RTTY**: 45,45 baud, shift 170 Hz. Modo CW, RTTY o CW+RTTY.
- **Voto sui nominativi**: ogni lettura di un nominativo è un voto e vince la copia più sensata. Le copie sbagliate o parziali
  (I8EYP o IZ8E per IZ8EYP) si sommano al nominativo completo e non diventano spot separati. Aiutano MASTER.DTA e i prefissi
  reali del cty.dat. Le parole attaccate vengono tolte (EA5AAFK → EA5AAF, DF1XCDE → DF1XC).
- **Anti-fantasma** (Impostazioni → Decodifica): larghezza filtri, SNR minimo per carattere, filtro parole implausibili
  (Off / Normale / Forte), limiti di banda (CW solo nei segmenti CW, RTTY solo nei segmenti RTTY).
- **Doppioni**: stesso nominativo su due segnali entro 200 Hz → resta solo il più forte.
- Le letture CW sopra i **44 WPM** sono rumore: non vengono spottate e lo spot già inviato viene cancellato quando la
  velocità resta sopra i 44 WPM per 8 secondi (una sola lettura sbagliata su un segnale debole o in un pile-up non conta).
- In un pile-up più stazioni condividono una frequenza: uno spot resta finché il suo nominativo viene ancora trasmesso su
  quella frequenza (per esempio il DX che risponde "HA8RD 5NN TU VK6LW"), anche se l'etichetta mostra un'altra stazione.
- **Soglia dB** (13 dB di default): abbassala per i segnali deboli, alzala se compaiono falsi segnali.
- **Canali massimi** (60 di default): quante stazioni vengono decodificate insieme. Se la riga di stato mostra "decoder tutti occupati", alzalo (il PC deve reggere).

## Modalità operativa: Nor/DXPed o TEST

Impostazioni → *Spot* → **Modalità operativa**. Con la modalità TEST compare l'indicatore `TEST`.

| | **Nor/DXPed** | **TEST** |
|---|---|---|
| Cosa viene spottato | ogni nominativo decodificato | solo chi chiama **CQ / TEST / QRZ** (parola prima o dopo il nominativo: "TEST IU4JNR" o "IU4JNR TEST") |
| Silenzio | spot cancellato dopo il tempo impostato (predefinito 60 s) | dopo **30 s** l'etichetta ha il **bordo bianco**; dopo altri **10 s** etichetta e spot vengono cancellati |
| Split / 5NN | attivi | **disattivati** (si decodifica tutta la banda anche se la radio è in split) |

I tempi della modalità TEST si cambiano nella stessa scheda.

## Split, stazione DX e 5NN

Solo in modalità **Nor/DXPed**.

- Con la radio in split la finestra di decodifica parte da **VFO A + 500 Hz** con la larghezza scelta (500 Hz … 20 kHz).
  Si decodifica solo ciò che cade nella finestra.
- Il waterfall mostra insieme il DX (VFO A) e la finestra, e resta fermo. Fuori dalla finestra è scurito.
- **Linea gialla** = stazione DX (VFO A). Il suo **nominativo è rosso su bianco**: letto da un decoder dedicato sul VFO A o,
  finché non è letto, preso dall'ultimo spot del cluster esterno su quella frequenza ("(cluster)").
- **Linea rossa** = VFO B, la tua frequenza di trasmissione; segue la radio.
- **5NN**: quando una stazione nella finestra trasmette 5NN (o 599) l'etichetta lampeggia, compare un avviso e parte uno spot
  rosso alla radio — in un pile-up indica dove ascolta il DX. Avviso sonoro facoltativo.
- **Marcatori**: due spot (`[` e `]`) sul panadapter ai bordi della finestra, cancellati quando lo split si spegne.
- **FlexRadio**: split = trasmissione su una slice successiva alla A dello stesso panadapter (tasto SPLIT). VFO A = slice A,
  VFO B = slice TX.

## Finestre di decodifica delle slice

- Una finestra per slice: slice A, slice B (con lo SPLIT attivo) e ogni altra slice della radio. Ognuna decodifica la propria slice in modo indipendente (CW, DeepCW se attivo) e **segue il VFO** entro ±75 Hz. Se il VFO salta, il testo della frequenza precedente viene cancellato e al suo posto torna il testo del QSO che è già sulla nuova frequenza (sentito dallo skimmer o visto lì pochi minuti prima).
- DeepCW lavora solo finché c'è un segnale sopra la soglia impostata in Impostazioni → Decodifica (*Soglia DeepCW finestre slice*), così il rumore non diventa testo spurio. Nelle finestre slice il suo "orecchio" è più stretto (±50 Hz).
- La riga del titolo (frequenza, velocità) ha un colore suo. Un nominativo decodificato più volte compare in grassetto nel titolo; anche il suo carattere e la sua dimensione sono separati.
- Senza cornice: trascina la finestra in qualsiasi punto per spostarla, i bordi per ridimensionarla. Il **tasto destro** apre le impostazioni: colore di sfondo e del testo, carattere, trasparenza, nominativi con un colore a scelta, lampeggio su 5NN e **sempre in primo piano**.
- La slice B e le successive **lampeggiano in giallo** quando leggono 5NN. Mostrare o nascondere tutte le finestre: tasto destro sulla finestra principale → Finestre di decodifica delle slice.

## Spot sulla radio

Impostazioni → *Spot*. Gli spot vanno al panorama SunSDR2 (TCI) e/o al panadapter SmartSDR, colorati per modo.
Uno spot resta finché la stazione trasmette e viene cancellato dopo il tempo di silenzio della modalità attiva. Quando il voto
corregge un nominativo, lo spot della copia sbagliata viene cancellato. JNR_SKM cancella solo gli spot creati da lui.

### Ultimi tre 5NN e Trend Bar

Impostazioni → *Spot*. Servono entrambi con lo split attivo.

- **Ultimi tre 5NN**: gli ultimi tre 5NN sono segnati sul waterfall di JNR_SKM e, con la casella **experimental** *Invia i 5NN anche al panadapter della radio* attiva (disattivata di default; *Invia la Trend Bar…* fa lo stesso per la Trend Bar), anche sul panadapter della radio con un simbolo a scelta (predefinito ▼): **verde** il più vecchio, **giallo** l'intermedio, **rosso** il più recente. Un nuovo 5NN entro 60 Hz da un segno lo sposta. I segni durano 5 minuti (regolabile). SDRplay non ha un display, quindi lì compaiono solo sul waterfall.
- **Trend Bar**: una freccia rossa ◄ o ► accanto al VFO B indica da che parte della tua frequenza di trasmissione risponde il DX, in base all'ultimo 5NN. Sparisce quando non c'è un lato chiaro. Scegli uno stile di frecce e un colore (triangoli ◄ ►, frecce singole `<--` `-->`, frecce doppie ⇐ ⇒, frecce con piuma ➽) o scrivi i tuoi simboli; si può impostare la dimensione della Trend Bar e delle frecce dei 5NN sul waterfall (la radio usa il suo carattere per le etichette degli spot).
- Lo spot 5NN sulla radio e l'avviso 5NN sul waterfall spariscono dopo 30 secondi (regolabile) o quando ne arriva uno più recente; una stazione con il suo nominativo mantiene lo spot normale.
- Sul SunSDR2 (TCI) i simboli partono in ASCII semplice (▼ = `v`, ◄ ► = `<` `>`, ⇐ ⇒ = `<=` `=>`, ➽ = `->`), perché ExpertSDR smette di mostrare gli spot con altri caratteri. SmartSDR riceve i simboli veri; se uno non si vede, scrivi un altro simbolo (anche una lettera) nel campo.

### Ham Alert (Telegram)

Ham Alert manda messaggi sul telefono tramite un bot Telegram. Come attivarlo, una volta sola:

1. In Telegram apri **@BotFather**, scrivi `/newbot` e scegli un nome: ti dà un **token**. È una chiave: non condividerla.
2. Apri il tuo nuovo bot in Telegram e mandagli un messaggio qualsiasi (per esempio "ciao").
3. In JNR_SKM: Impostazioni → scheda *Cluster* → sezione Ham Alert. Incolla il token, premi **Trova chat id** (compila il tuo chat id), poi **Prova**: sul telefono arriva un messaggio.
4. Spunta **Attiva Ham Alert**, scegli gli avvisi e premi OK.

Avvisi: 5NN letto in una finestra slice, 5NN letto dallo skimmer, un nominativo o prefisso della tua *lista wanted* (per esempio `ZA, VP8, 3Y0`), radio o cluster scollegato, PC troppo lento per DeepCW.
Al massimo un messaggio ogni 10 secondi (regolabile); lo stesso avviso non si ripete per 5 minuti; se manca la rete i messaggi restano in coda e si riprova per 5 minuti, poi si scartano.
I messaggi passano dai server di Telegram e non sono cifrati end-to-end. Il token è salvato nel file delle impostazioni sul tuo PC.

## Server telnet (log)

Il server telnet (porta predefinita **7300**) invia gli spot in formato DX cluster, per esempio

```
DX de JNRSKM-#:  14026.4  IK2ABC       CW  29 dB  34 WPM CQ           1634Z
```

In Log4OM, N1MM+ e programmi simili aggiungi un nodo cluster `127.0.0.1` con quella porta; al `login:` va bene qualsiasi
nominativo. Dallo stesso server passano anche gli spot del cluster esterno (vedi sotto).

## DX cluster esterno

Impostazioni → **Cluster**: host, porta, nominativo di login, comandi facoltativi dopo il login (separati da `;`, es.
`set/skimmer`) e se applicare il filtro country anche agli spot del cluster.

- Gli spot del cluster vengono inoltrati dal server telnet di JNR_SKM insieme a quelli dello skimmer (il server telnet deve essere attivo).
- Indicatore **● Cluster**: **verde** = collegato, **giallo** = collegamento in corso o nessun dato da 5 minuti,
  **rosso** = errore (nuovo tentativo ogni 30 s), grigio = spento. Il tooltip mostra host, spot ricevuti e ultimo spot.
- Pulsante **Riconnetti**: si ricollega subito con i valori della finestra.
- Il cluster non si può usare mentre l'uscita RBN è attiva.

## Uscita RBN (Reverse Beacon Network)

RBN accetta spot solo tramite il programma ufficiale **RBN Aggregator**, che legge la porta telnet di uno skimmer.

1. Impostazioni → *Cluster* → sezione RBN → spunta **Uscita per RBN Aggregator** e scrivi il **nominativo del nodo**. Lo spotter
   diventa `NOMINATIVO-#` (es. `IU4JNR-#`); inserisci il **locatore** (obbligatorio per Aggregator). Il server telnet si comporta allora
   come CW Skimmer Server: banner di accesso, risposta a `SKIMMER/SETT` (senza, Aggregator non inoltra nulla) e righe di
   spot con SNR, velocità e CQ/DE (`DX de IU4JNR-#:  14026.4  IK2ABC         29 dB  34 WPM  CQ            1012Z`). Una
   stazione ancora in aria viene ripetuta ogni 10 minuti; entro
   quei 10 minuti lo stesso nominativo viene inviato di nuovo solo se la frequenza è cambiata di almeno 200 Hz.
2. Tieni acceso il server telnet (porta 7300 o quella scelta).
3. Installa RBN Aggregator (reversebeacon.net, serve .NET Framework 4) e aggiungi uno skimmer su `127.0.0.1` con quella porta.
4. Controlla la pagina *Status* di Aggregator: devono comparire i tuoi spot.

Regole con l'uscita RBN attiva:

- partono solo i nominativi decodificati da JNR_SKM e confermati dal voto (niente 5NN, niente spot del cluster);
- facoltativamente solo i nominativi presenti in MASTER.DTA;
- il DX cluster esterno viene spento e non si può attivare;
- l'indicatore `RBN` è verde se tutto è impostato, rosso se manca il nominativo o il server telnet.

Gli spot escono a tuo nome: tieni l'orologio del PC sincronizzato (NTP) e la radio calibrata in frequenza.

## Filtro country e preset

Impostazioni → **Country**.

- Spunta uno o più country DXCC (usa la casella di ricerca). Con **Mostra e invia solo le stazioni dei country selezionati**
  vengono mostrate, evidenziate e spottate solo quelle stazioni (radio, telnet, inoltro del cluster). Compare `CTY FLT ON`.
- *Mostra anche le stazioni senza nominativo*: lascia sulla mappa le decodifiche parziali.
- **Preset**: scrivi un nome e premi **Salva preset** per salvare i country spuntati (stesso nome = modifica); scegli un nome
  per richiamarlo; **Elimina** lo cancella. I preset valgono per tutte le sessioni.
- Il country viene dal **cty.dat** di AD1C. Una copia è inclusa; **Scarica ora**, l'URL e l'aggiornamento automatico lo
  tengono aggiornato, oppure **Carica file…** usa una copia locale.

## MASTER.DTA

Impostazioni → **MASTER.DTA**: scaricalo con un clic da supercheckpartial.com o carica il file di N1MM/Log4OM.
Un nominativo presente in MASTER.DTA è confermato alla prima copia e vince il voto. *Spot solo per nominativi presenti in MASTER.DTA* limita gli spot
ai nominativi noti.

## Aggiornamenti

All'avvio e ogni 12 ore JNR_SKM controlla nuove versioni di MASTER.DTA e cty.dat e le scarica, e controlla su GitHub se c'è
una nuova release. In quel caso nella barra compare il pulsante verde **⬆ Aggiorna a Vx.y**: scarica l'installer, lo
installa in modalità silenziosa e riapre il programma. Impostazioni → **Aggiornamenti** ha le opzioni e **Verifica ora**.

## Più sessioni

Si possono aprire fino a 9 sessioni (pulsante **+**, tasto destro → *Apri nuova sessione*, o avviando di nuovo il programma),
ognuna con impostazioni, porta telnet (7300, 7301…), canale DAX IQ e marcatori propri. Da riga di comando:
`JNR_SKM.exe --sessione 2`.

## Impostazioni in breve

| Scheda | Contenuto |
|---|---|
| Decodifica | modo, soglia dB, SNR minimo, larghezza filtri, anti-fantasma, limiti di banda, doppioni, canali, persistenza |
| Spot | modalità operativa (Nor/DXPed/TEST) e tempi, spot alla radio, durata e silenzio, marcatori, ultimi tre 5NN, Trend Bar |
| Country | filtro country, preset, cty.dat |
| Cluster | DX cluster esterno, riconnessione; server telnet; uscita RBN; **Ham Alert** (token e chat id di Telegram, prova, avvisi, lista wanted, frequenza di invio) |
| MASTER.DTA | download, file, aggiornamento automatico, solo nominativi noti |
| Connessione | TCI o SmartSDR, host/porta, ricevitore, frequenza IQ, inverti I/Q, canale DAX IQ |
| Visualizzazione | colori, carattere, lingua, avviso sonoro 5NN |
| Aggiornamenti | verifica aggiornamenti dei dati e del programma |

Le impostazioni sono in `%APPDATA%\JNR_SKM` (`settings.json`, `settings_2.json`…).

## Risoluzione dei problemi

| Problema | Cosa controllare |
|---|---|
| Niente IQ / pallino non verde | TCI attivo in ExpertSDR (porta 40001); per Flex il canale DAX IQ sul panadapter e il firewall |
| Stazioni specchiate | Impostazioni → Connessione → Inverti I/Q |
| Troppi caratteri falsi | alza la soglia dB o l'SNR minimo, anti-fantasma Forte, limiti di banda attivi |
| Stazioni deboli perse | abbassa la soglia dB, allarga un po' il filtro CW |
| Nessuno spot sulla radio | *Invia spot alla radio* attivo; per Flex anche *Invia spot al panadapter SmartSDR* |
| In TEST una stazione non viene spottata | non è ancora stata sentita chiamare CQ / TEST / QRZ |
| Lo split viene ignorato | è attiva la modalità TEST (in TEST split e 5NN sono spenti) |
| Il log non riceve spot | server telnet attivo, stessa porta nel log, firewall |
| Cluster rosso | host/porta/nominativo; premi Riconnetti; il tooltip mostra l'errore |
| Il cluster non si attiva | è attiva l'uscita RBN |
| Indicatore RBN rosso | inserisci il nominativo del nodo e attiva il server telnet |
| Aggregator collegato ma senza spot | aggiorna alla 1.3.8 o successiva; nella scheda Skimmer Traffic di Aggregator devono comparire la risposta SETT e le righe DX de |
| Flex: pacchetti persi | rete carica; meglio il cavo |
| Log SmartSDR | tasto destro → Apri log SmartSDR (`%APPDATA%\JNR_SKM\smartsdr.log`) |
| Log degli spot | tasto destro → Apri log degli spot (`%APPDATA%\JNR_SKM\spots.log`): ogni spot inviato e cancellato, con il motivo (silenzio, copia sbagliata, velocità) — TCI e SmartSDR |

73 de IU4JNR
