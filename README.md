# SunSkim — Skimmer CW / RTTY per SunSDR2 (TCI)

SunSkim è uno skimmer CW e RTTY multicanale per **SunSDR2 / ExpertSDR3**. Si collega via **TCI**, preleva il flusso IQ,
decodifica tutte le stazioni presenti nella finestra di decodifica e **rimanda gli spot decodificati** al panorama del SunSDR2.

![icona](SunSkim/sunskim.ico)

## Download

Scarica `SunSkim.exe` dalla pagina **[Releases](../../releases/latest)**.
È un singolo eseguibile autonomo (Windows 10/11 x64): non serve installare .NET né altro.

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
- **Evidenziazione 5NN**: quando una stazione trasmette `5NN` (o `599`) l'etichetta lampeggia in rosso/giallo, compare l'avviso in basso
  con la frequenza e viene inviato al SunSDR2 uno spot rosso. In un pile-up in split indica subito dove il DX sta ascoltando.
  Avviso sonoro opzionale.
- **Spot verso il SunSDR2** (comando TCI `spot:`) con colore per modo; gli spot vengono rimossi alla scadenza e alla chiusura
  (solo quelli creati da SunSkim).
- **Clic su una stazione** = sintonizza il VFO B su quella frequenza se lo split è attivo, altrimenti il VFO A.
- Senza split decodifica tutta la banda IQ (o un intervallo attorno al VFO A, selezionabile con la rotella).

## Configurazione

1. In ExpertSDR3 abilitare il server **TCI** (Options → TCI), porta predefinita **40001**.
2. Avviare `SunSkim.exe`: si collega automaticamente a `127.0.0.1:40001`. Il pallino diventa verde con "TCI IQ" quando arriva il flusso IQ.
3. Con il pulsante ⚙ si impostano host/porta, ricevitore (TRX 0/1), frequenza di campionamento IQ (48 kHz consigliata),
   offset della finestra split (500 Hz), canali massimi, durata degli spot, colori, carattere ecc.
   Le impostazioni sono salvate in `%APPDATA%\SunSkim\settings.json`.

**Soglia dB**: abbassarla per decodificare segnali più deboli, alzarla se compaiono troppi falsi segnali.

Se le stazioni appaiono a frequenze speculari rispetto al panorama di ExpertSDR, attivare *Inverti I/Q* nelle impostazioni.

## Comandi TCI usati

| Direzione | Comandi |
|---|---|
| ricevuti | `dds`, `vfo`, `split_enable`, `ready`, `device`, flusso binario IQ (tipo 0) |
| inviati | `iq_samplerate`, `iq_start`, `iq_stop`, `spot`, `spot_delete`, `vfo` (clic su stazione) |

## Compilazione

Il file eseguibile viene compilato automaticamente da GitHub Actions (`.github/workflows/build.yml`) ad ogni push;
creando un tag `vX.Y.Z` viene pubblicata una release con `SunSkim.exe`.

In locale (Windows, .NET 8 SDK):

```
dotnet run -c Release --project Tests/SunSkim.Tests.csproj      # test con segnali sintetici
dotnet publish SunSkim/SunSkim.csproj -c Release -o out          # crea out\SunSkim.exe
```

Il progetto `Tests` genera segnali CW (18–40 WPM), RTTY e rumore, verifica la decodifica, la finestra split,
il rilevamento del 5NN e l'intero scambio TCI con un server ExpertSDR simulato.



73 de IU4JNR
