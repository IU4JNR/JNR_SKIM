# JNR_SKM V1.2 by IU4JNR — Skimmer CW / RTTY per SunSDR2 (TCI) e FlexRadio (SmartSDR)

*(nuovo nome di SunSkim)*

JNR_SKM è uno skimmer CW e RTTY multicanale per **SunSDR2 / ExpertSDR3**. Si collega via **TCI**, preleva il flusso IQ,
decodifica tutte le stazioni presenti nella finestra di decodifica e **rimanda gli spot decodificati** al panorama del SunSDR2.

![icona](SunSkim/sunskim.ico)

## Download

Dalla pagina **[Releases](../../releases/latest)** (Windows 10/11 x64, non serve installare .NET):

- `JNR_SKM_V1.0_Setup.exe` — **installer**: installa in `C:\Programmi\JNR_SKM` (oppure, a scelta, solo per l'utente corrente),
  crea il gruppo nel menu Start, l'icona sul desktop (facoltativa) e il disinstallatore in *App installate*.
- `JNR_SKM_V1.0.exe` — **portatile**: un singolo eseguibile, basta avviarlo.

Impostazioni e MASTER.DTA sono salvati in `%APPDATA%\JNR_SKM` e restano anche dopo un aggiornamento o la disinstallazione.

## Caratteristiche

- **Finestra verticale a colori**: all'avvio occupa tutta l'altezza dello schermo e 1/4 della larghezza (lato destro).
  È ridimensionabile; posizione e dimensioni vengono ricordate (tasto destro → *Ripristina dimensioni* per tornare a 1/4 schermo).
- Asse delle frequenze verticale (alto = frequenza più alta), **waterfall scorrevole** a sinistra, scala in kHz e un'etichetta
  colorata per ogni stazione: frequenza, nominativo, velocità (WPM) e testo decodificato.
  - verde = CW, azzurro = RTTY (colori modificabili)
  - linee tratteggiate: VFO A (giallo) e VFO B/TX (rosso, in split)
- **Decodifica CW** adattiva (circa 12–50 WPM) e **RTTY** 45,45 baud / 170 Hz, con modo selezionabile: CW, RTTY o CW+RTTY.
- **Funzione split**: quando sulla radio è attivo lo split, la finestra di decodifica parte da **VFO A + 500 Hz** e si estende per la
  larghezza scelta (500 Hz … 20 kHz, menu a tendina o rotella del mouse). **Viene decodificato solo ciò che cade nella finestra.**
- **Evidenziazione 5NN** (solo con split attivo e solo all'interno della finestra di decodifica): quando una stazione trasmette `5NN` (o `599`) l'etichetta lampeggia in rosso/giallo, compare l'avviso in basso
  con la frequenza e viene inviato al SunSDR2 uno spot rosso. In un pile-up in split indica subito dove il DX sta ascoltando.
  Avviso sonoro opzionale.
- **Spot cancellati quando la stazione tace**: lo spot resta finché il nominativo trasmette e viene cancellato dopo 60 s
  di silenzio (regolabile, 0 = usa solo la durata massima); se la stazione torna, lo spot viene reinviato.
- **Spot verso il SunSDR2** (comando TCI `spot:`) con colore per modo; gli spot vengono rimossi alla scadenza e alla chiusura
  (solo quelli creati da JNR_SKM).
- **Clic su una stazione** = sintonizza il VFO B su quella frequenza se lo split è attivo, altrimenti il VFO A.
- **Anti-fantasma**: larghezza del filtro CW e RTTY regolabile, SNR minimo per carattere, filtro delle parole implausibili
  (E, T, EEIE, ISE…) con livello Off / Normale / Forte, esclusione dei toni RTTY dal decoder CW e
  **limiti di banda**: CW decodificato solo nei segmenti CW e RTTY solo nei segmenti RTTY (liste modificabili, IARU R1 predefinito;
  sulle bande non elencate nessun limite).
- **Nominativi doppi**: se lo stesso nominativo compare su due segnali entro 200 Hz (regolabile, 0 = off) resta solo quello
  con il segnale più forte; il più debole viene cancellato dalla mappa, non genera spot e non viene ridecodificato finché
  il più forte è attivo. Vale anche per le copie che differiscono di un solo carattere (es. IU4JNR / IU43NR),
  tipiche delle decodifiche sporche di un segnale vicino.
- **Spot e 5NN anche con SmartSDR**: con la FlexRadio gli spot vanno sul panadapter SmartSDR con le stesse regole
  (5NN evidenziato in rosso solo con split attivo e solo dentro la finestra; doppioni eliminati).
- **Marcatori della finestra split sul panadapter del SunSDR2**: con split attivo vengono inviati due spot (predefiniti `[` e `]`)
  all'inizio e alla fine della finestra di decodifica; seguono VFO A e larghezza e vengono cancellati quando lo split si spegne.
- **Server Telnet** (porta 7300) in formato DX cluster per log esterni: in Log4OM aggiungere un cluster `127.0.0.1:7300`
  (accetta qualsiasi nominativo al `login:`). Righe tipo
  `DX de JNRSKM-#:  14026.4  IK2ABC       CW  29 dB  34 WPM CQ           1634Z`.
- **MASTER.DTA** (Super Check Partial): download con un clic da supercheckpartial.com (Impostazioni → MASTER.DTA o tasto destro
  sulla mappa), oppure caricamento del file di N1MM/Log4OM. Un nominativo presente nel database è confermato alla prima copia;
  opzionalmente si inviano spot solo per i nominativi presenti. Aggiornamento automatico ogni N giorni (facoltativo).
- Senza split decodifica tutta la banda IQ (o un intervallo attorno al VFO A, selezionabile con la rotella).

## Sorgenti selezionabili: TCI o SmartSDR

Nella barra comandi (menu **TCI / Flex**) o in Impostazioni → Connessione si sceglie da dove arriva il flusso IQ:

- **TCI** — SunSDR2 / ExpertSDR3 (WebSocket, porta 40001).
- **SmartSDR** — FlexRadio serie 6000/8000/Aurora: JNR_SKM si collega all'API TCP (porta 4992), si aggancia al client
  SmartSDR (multiFLEX), apre uno stream **DAX IQ** e riceve i pacchetti VITA-49 via UDP.
  - Indirizzo IP vuoto = ricerca automatica della radio in rete.
  - In SmartSDR assegnare il canale **DAX IQ** (predefinito 1) al panadapter da decodificare.
  - Split: come in SmartSDR, è attivo quando la trasmissione è su una slice successiva alla A dello stesso panadapter
    (la slice creata dal tasto SPLIT): VFO A = slice A (ascolto del DX), VFO B = slice TX.
  - Spot sul panadapter SmartSDR attivabili/disattivabili (Impostazioni → Spot / Telnet).
  - Se il canale DAX IQ non è assegnato a nessun panadapter, JNR_SKM lo assegna al panadapter della slice attiva.
  - L'ordine dei byte dei campioni IQ (big/little-endian) viene riconosciuto automaticamente.
  - I dati arrivano via UDP: l'installer aggiunge la regola nel firewall di Windows; con la versione portatile
    consentire JNR_SKM quando Windows lo chiede.
  - I pacchetti UDP persi vengono rilevati dal contatore VITA-49 e sostituiti da silenzio della stessa durata, così i tempi
    del Morse restano corretti; buffer di ricezione UDP da 8 MB. Il numero di pacchetti persi è nella barra di stato.
  - Diagnostica: finché l'IQ non arriva la mappa mostra pacchetti UDP ricevuti, stream e risposte della radio;
    il traffico con la radio è registrato in `%APPDATA%\JNR_SKM\smartsdr.log` (tasto destro → *Apri log SmartSDR*).
  - Spot, 5NN e marcatori `[` `]` della finestra split compaiono sul panadapter Flex (`spot add`); il clic su una stazione
    sintonizza la slice RX (o la slice TX in split).

## Split: stazione DX e linea TX

Con lo split attivo il waterfall mostra insieme la stazione DX (VFO A) e la finestra di decodifica, e resta fermo. La linea della stazione DX è **gialla** e il suo nominativo compare **rosso su sfondo bianco**: viene decodificato da un decoder dedicato sul VFO A oppure, se non ancora letto, preso dall'ultimo spot del cluster telnet su quella frequenza. La linea **rossa** è il VFO B (trasmissione) e segue il VFO della radio.

## Filtro country

Nella scheda **Country** delle impostazioni si spuntano uno o più country DXCC (con casella di ricerca).
Con il filtro attivo vengono mostrate, evidenziate e inviate come spot (radio, SmartSDR, telnet) solo le
stazioni dei country approvati; le altre vengono scartate. Le stazioni senza nominativo si possono
mostrare o nascondere. Le selezioni si possono salvare come **preset** con un nome (es. per un contest regionale) e richiamare o modificare in seguito. Con il filtro attivo compare l'indicatore **CTY FLT ON**. Il country viene ricavato dal file **cty.dat** di AD1C (country-files.com): una copia è
inclusa nel programma, e si può aggiornare da impostazioni (Scarica ora, URL modificabile, aggiornamento
automatico ogni N giorni) o caricare da file. Il country appare anche nel tooltip del nominativo.

## Cluster telnet esterno

Nella scheda **Cluster** si inserisce un DX cluster (host, porta, nominativo di login, comandi opzionali dopo il
login, es. `set/skimmer`). Gli spot del cluster vengono inoltrati dal server telnet di JNR_SKM (es. a Log4OM)
insieme a quelli dello skimmer, con lo stesso filtro country. Riconnessione automatica. L'indicatore **● Cluster** è verde se collegato, giallo durante il collegamento o se non arrivano dati da 5 minuti, rosso in caso di errore.

## Aggiornamenti

All'avvio e ogni 12 ore JNR_SKM controlla se sul server ci sono versioni più recenti di **MASTER.DTA** e
**cty.dat** e le scarica, e se su GitHub c'è una nuova release del programma: in quel caso nella barra del menu
a scomparsa compare il pulsante verde **⬆ Aggiorna a Vx.y**; con un clic scarica l'installer, lo avvia in
modalità silenziosa e riapre il programma. La scheda **Aggiornamenti** ha le opzioni e il pulsante *Verifica ora*.

## Lingua / Language

L'installer chiede all'avvio **Italiano** o **English**: il programma, i collegamenti e il Leggimi usano la lingua
scelta. Si può cambiare in Impostazioni → Visualizzazione → Lingua. La versione portatile usa la lingua di Windows.
English documentation: [README_EN.md](README_EN.md).

## Più sessioni contemporanee

Si possono aprire fino a 9 copie di JNR_SKM insieme (pulsante **+** nella barra, tasto destro → *Apri nuova sessione*,
o semplicemente avviando di nuovo il programma), per esempio una su SunSDR2 via TCI e una sulla FlexRadio, oppure due
ricevitori/panadapter della stessa radio.

- Ogni sessione ha il proprio numero (mostrato nel titolo) e le proprie impostazioni (`settings.json`, `settings_2.json`, …).
- Una nuova sessione parte dalle impostazioni della sessione 1 con porta Telnet successiva (7301, 7302…), canale DAX IQ
  successivo e marcatori della finestra split numerati (`[2` `]2`…), così non va in conflitto con le altre.
- Le finestre si affiancano: la sessione 1 sul quarto destro dello schermo, le altre via via a sinistra.
- Per aprire una sessione precisa: `JNR_SKM.exe --sessione 2`.

## Configurazione

1. In ExpertSDR3 abilitare il server **TCI** (Options → TCI), porta predefinita **40001**.
2. Avviare `JNR_SKM.exe`: si collega automaticamente a `127.0.0.1:40001`. Il pallino diventa verde con "TCI IQ" quando arriva il flusso IQ.
3. Con il pulsante ⚙ si impostano host/porta, ricevitore (TRX 0/1), frequenza di campionamento IQ (48 kHz consigliata),
   offset della finestra split (500 Hz), canali massimi, durata degli spot, colori, carattere ecc.
   Le impostazioni sono salvate in `%APPDATA%\JNR_SKM\settings.json`.

**Soglia dB**: abbassarla per decodificare segnali più deboli, alzarla se compaiono troppi falsi segnali.

Se le stazioni appaiono a frequenze speculari rispetto al panorama di ExpertSDR, attivare *Inverti I/Q* nelle impostazioni.

## Comandi TCI usati

| Direzione | Comandi |
|---|---|
| ricevuti | `dds`, `vfo`, `split_enable`, `ready`, `device`, flusso binario IQ (tipo 0) |
| inviati | `iq_samplerate`, `iq_start`, `iq_stop`, `spot`, `spot_delete` (spot e marcatori finestra), `vfo` (clic su stazione) |

Con SmartSDR vengono usati: `sub slice/pan/client all`, `client bind`, `stream create type=dax_iq`, `stream set daxiq_rate`,
`spot add` / `spot remove`, `slice tune`.

## Compilazione

Il file eseguibile viene compilato automaticamente da GitHub Actions (`.github/workflows/build.yml`) ad ogni push;
ad ogni push su main viene pubblicata la release `JNR_SKM_V<versione>` con installer ed eseguibile portatile.

In locale (Windows, .NET 8 SDK):

```
dotnet run -c Release --project Tests/SunSkim.Tests.csproj      # test con segnali sintetici
dotnet publish SunSkim/SunSkim.csproj -c Release -o out          # crea out\JNR_SKM.exe
```

Il progetto `Tests` genera segnali CW (18–40 WPM), RTTY e rumore, verifica la decodifica, la finestra split,
il rilevamento del 5NN e l'intero scambio TCI con un server ExpertSDR simulato.



73 de IU4JNR
