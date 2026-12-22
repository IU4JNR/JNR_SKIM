using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace SunSkim;

/// <summary>User interface language: Italian (source text) or English.</summary>
public static class L
{
    public static bool En { get; private set; }
    public static string Code => En ? "en" : "it";

    /// <summary>
    /// setting: "it", "en" or "" (automatic). Automatic = the language chosen in the installer
    /// (JNR_SKM.ini next to the exe), else the Windows display language.
    /// </summary>
    public static void Init(string? setting)
    {
        string s = (setting ?? "").Trim().ToLowerInvariant();
        if (s == "it" || s == "en") { En = s == "en"; return; }
        try
        {
            string ini = Path.Combine(AppContext.BaseDirectory, "JNR_SKM.ini");
            if (File.Exists(ini))
                foreach (var line in File.ReadAllLines(ini))
                {
                    var t = line.Trim().ToLowerInvariant();
                    if (!t.StartsWith("language")) continue;
                    if (t.Contains("english")) { En = true; return; }
                    if (t.Contains("italian")) { En = false; return; }
                }
        }
        catch { }
        En = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "it";
    }

    public static void Set(bool english) => En = english;

    /// <summary>Translate an Italian UI text.</summary>
    public static string T(string it) => En && Map.TryGetValue(it, out var en) ? en : it;

    /// <summary>Translate and format.</summary>
    public static string F(string it, params object?[] args) => string.Format(CultureInfo.CurrentCulture, T(it), args);

    private static readonly Dictionary<string, string> Map = new(StringComparer.Ordinal)
    {
        ["In primo piano"] = "Always on top",
        ["Sempre in primo piano"] = "Always on top",
        ["Ripristina dimensioni (larghezza piena, 1/4 di altezza)"] = "Reset size (full width, 1/4 height)",
        ["Pulisci"] = "Clear",
        ["Connetti"] = "Connect",
        ["Disconnetti"] = "Disconnect",
        ["Download MASTER.DTA in corso…"] = "Downloading MASTER.DTA…",
        ["MASTER.DTA aggiornato: {0:N0} nominativi"] = "MASTER.DTA updated: {0:N0} calls",
        ["MASTER.DTA non scaricato: "] = "MASTER.DTA not downloaded: ",
        ["Download non riuscito:\n"] = "Download failed:\n",
        ["Modo di decodifica"] = "Decoding mode",
        ["Sorgente IQ: TCI (SunSDR2/ExpertSDR3) o SmartSDR (FlexRadio DAX IQ)"] = "IQ source: TCI (SunSDR2/ExpertSDR3) or SmartSDR (FlexRadio DAX IQ)",
        ["Larghezza finestra di decodifica in split (da VFO A + offset)"] = "Split decoding window width (from VFO A + offset)",
        ["Soglia di rilevamento (dB sopra il rumore)"] = "Detection threshold (dB above noise)",
        ["Stato split letto dalla radio"] = "Split state read from the radio",
        ["Impostazioni"] = "Settings",
        ["Apri una nuova sessione (impostazioni separate)"] = "Open a new session (separate settings)",
        ["Cancella le stazioni decodificate"] = "Clear decoded stations",
        ["Telnet porta {0}: {1}"] = "Telnet port {0}: {1}",
        ["Impostazioni…"] = "Settings…",
        ["Apri nuova sessione"] = "Open new session",
        ["Ripristina dimensioni (1/4 schermo, altezza piena)"] = "Reset size (1/4 screen, full height)",
        ["Cancella stazioni e spot"] = "Clear stations and spots",
        ["Scarica / aggiorna MASTER.DTA"] = "Download / update MASTER.DTA",
        ["Apri log SmartSDR"] = "Open SmartSDR log",
        ["Errore DSP: "] = "DSP error: ",
        ["Avviare SmartSDR e assegnare DAX IQ {0} al panadapter."] = "Start SmartSDR and assign DAX IQ {0} to the panadapter.",
        ["Avviare ExpertSDR3 e abilitare TCI."] = "Start ExpertSDR3 and enable TCI.",
        ["Non connesso a"] = "Not connected to",
        ["Connesso, in attesa del flusso IQ…"] = "Connected, waiting for the IQ stream…",
        ["In ascolto…"] = "Listening…",
        ["banda IQ"] = "IQ band",
        [" · ⚠ PC lento: usare 48 kHz o meno canali"] = " · ⚠ PC too slow: use 48 kHz or fewer channels",
        ["stazioni"] = "stations",
        ["persi"] = "lost",
        ["  [sessione {0}]"] = "  [session {0}]",
        ["Riavviare JNR_SKM per cambiare lingua."] = "Restart JNR_SKM to change the language.",
        ["Inverti I/Q (se le frequenze risultano speculari)"] = "Swap I/Q (if frequencies appear mirrored)",
        ["Connetti all'avvio"] = "Connect at startup",
        ["RTTY invertito (mark = tono basso)"] = "Reversed RTTY (mark = lower tone)",
        ["Applica limiti di banda (CW e RTTY solo nei rispettivi segmenti)"] = "Apply band limits (CW and RTTY only in their segments)",
        ["Invia spot al SunSDR2 (TCI)"] = "Send spots to the SunSDR2 (TCI)",
        ["Spot evidenziato quando si decodifica 5NN"] = "Highlighted spot when 5NN is decoded",
        ["Invia spot al panadapter SmartSDR (FlexRadio)"] = "Send spots to the SmartSDR panadapter (FlexRadio)",
        ["Mostra inizio/fine finestra split sul panadapter (solo con split attivo)"] = "Show split window start/end on the panadapter (only while split is on)",
        ["Colore"] = "Colour",
        ["Server Telnet per log esterni (Log4OM, N1MM, …)"] = "Telnet server for external loggers (Log4OM, N1MM, …)",
        ["Accetta connessioni da altri PC della rete"] = "Accept connections from other PCs on the network",
        ["Usa MASTER.DTA: nominativo noto = confermato subito"] = "Use MASTER.DTA: known call = confirmed at once",
        ["Spot solo per nominativi presenti in MASTER.DTA"] = "Spot only calls listed in MASTER.DTA",
        ["Scarica ora"] = "Download now",
        ["Carica file…"] = "Load file…",
        ["Avviso sonoro su 5NN"] = "Sound alert on 5NN",
        ["JNR_SKM - Impostazioni"] = "JNR_SKM - Settings",
        [" (sessione {0})"] = " (session {0})",
        ["Decodifica"] = "Decoding",
        ["Filtri e soglie"] = "Filters and thresholds",
        ["Larghezza filtro CW (Hz)"] = "CW filter width (Hz)",
        ["Larghezza filtro RTTY per tono (Hz)"] = "RTTY filter width per tone (Hz)",
        ["SNR minimo per carattere (dB)"] = "Minimum SNR per character (dB)",
        ["Normale (scarta parole tipo EEIE, T, E…)"] = "Normal (drops words like EEIE, T, E…)",
        ["Forte (mostra solo con nominativo)"] = "Strong (show only with a callsign)",
        ["Filtro caratteri fantasma"] = "Ghost character filter",
        ["Ripetizioni per confermare nominativo"] = "Repeats to confirm a callsign",
        ["Nominativo doppio entro (Hz): tieni il più forte, 0 = off"] = "Duplicate call within (Hz): keep the strongest, 0 = off",
        ["Finestra di decodifica"] = "Decoding window",
        ["Inizio finestra split sopra VFO A (Hz)"] = "Split window start above VFO A (Hz)",
        ["Ampiezza senza split (Hz, 0 = banda IQ)"] = "Span without split (Hz, 0 = IQ band)",
        ["Canali massimi"] = "Maximum channels",
        ["Rimuovi stazione dopo (s) senza segnale"] = "Remove station after (s) without signal",
        ["Limiti di banda (kHz, separati da virgola)"] = "Band limits (kHz, comma separated)",
        ["Segmenti CW:"] = "CW segments:",
        ["Segmenti RTTY:"] = "RTTY segments:",
        ["Segmenti predefiniti IARU R1"] = "Default IARU R1 segments",
        ["Spot sulla radio"] = "Spots on the radio",
        ["Invia spot alla radio (SunSDR2 via TCI / FlexRadio)"] = "Send spots to the radio (SunSDR2 via TCI / FlexRadio)",
        ["Durata massima spot (minuti)"] = "Maximum spot lifetime (minutes)",
        ["Cancella spot se il nominativo tace da (s, 0 = mai)"] = "Delete spot when the call is silent for (s, 0 = never)",
        ["Finestra split sul panadapter"] = "Split window on the panadapter",
        ["inizio"] = "start",
        ["fine"] = "end",
        ["Caratteri"] = "Characters",
        ["Server Telnet (formato DX cluster)"] = "Telnet server (DX cluster format)",
        ["Porta"] = "Port",
        ["Nominativo spotter"] = "Spotter callsign",
        ["Log4OM: Cluster → aggiungi un nodo con indirizzo 127.0.0.1 e la porta indicata. "] = "Log4OM: Cluster → add a node with address 127.0.0.1 and the port above. ",
        ["Il server chiede 'login:' e accetta qualsiasi nominativo."] = "The server asks 'login:' and accepts any callsign.",
        ["Database Super Check Partial"] = "Super Check Partial database",
        ["URL download"] = "Download URL",
        ["File (vuoto = predefinito)"] = "File (empty = default)",
        ["Aggiorna automaticamente ogni (giorni, 0 = mai)"] = "Update automatically every (days, 0 = never)",
        ["Connessione"] = "Connection",
        ["Sorgente del flusso IQ"] = "IQ stream source",
        ["Ricevitore (TRX)"] = "Receiver (TRX)",
        ["Indirizzo IP (vuoto = ricerca automatica)"] = "IP address (empty = automatic discovery)",
        ["Porta API TCP"] = "TCP API port",
        ["Porta UDP locale (0 = automatica)"] = "Local UDP port (0 = automatic)",
        ["Canale DAX IQ"] = "DAX IQ channel",
        ["In SmartSDR assegnare il canale DAX IQ scelto al panadapter da decodificare (menu DAX del panadapter). "] = "In SmartSDR, assign the chosen DAX IQ channel to the panadapter to decode (panadapter DAX menu). ",
        ["Lo split è attivo quando la trasmissione è sulla slice B dello stesso panadapter (VFO A = slice A, VFO B = slice TX)."] = "Split is detected when TX is on slice B of the same panadapter (VFO A = slice A, VFO B = TX slice).",
        ["Comune"] = "Common",
        ["Campionamento IQ"] = "IQ sample rate",
        ["Visualizzazione"] = "Display",
        ["Evidenziazione 5NN (s)"] = "5NN highlight (s)",
        ["Dimensione carattere"] = "Font size",
        ["Colori"] = "Colours",
        ["Annulla"] = "Cancel",
        ["Lingua"] = "Language",
        ["Automatica (Windows / installazione)"] = "Automatic (Windows / installer)",
        ["Nessun database caricato. Premere \"Scarica ora\" oppure caricare il MASTER.DTA di N1MM/Log4OM."] = "No database loaded. Press \"Download now\" or load the MASTER.DTA of N1MM/Log4OM.",
        ["Caricato: {0:N0} nominativi — {1} ({2:dd/MM/yyyy})"] = "Loaded: {0:N0} calls — {1} ({2:dd/MM/yyyy})",
        ["Download in corso da "] = "Downloading from ",
        ["Download non riuscito: "] = "Download failed: ",
        ["Seleziona MASTER.DTA o MASTER.SCP"] = "Select MASTER.DTA or MASTER.SCP",
        ["Super Check Partial (*.dta;*.scp)|*.dta;*.scp|Tutti i file (*.*)|*.*"] = "Super Check Partial (*.dta;*.scp)|*.dta;*.scp|All files (*.*)|*.*",
        ["File non valido."] = "Invalid file.",
        ["\n(clic = sintonizza "] = "\n(click = tune ",
        ["La sessione {0} di JNR_SKM è già aperta."] = "JNR_SKM session {0} is already open.",
        ["Sono già aperte {0} sessioni di JNR_SKM."] = "{0} JNR_SKM sessions are already open.",
        ["JNR_SKM - errore"] = "JNR_SKM - error",
        ["pacchetti"] = "packets",
        ["di altri stream"] = "from other streams",
        ["classe"] = "class",
        ["stream non creato"] = "stream not created",
        ["Ricerca radio FlexRadio in rete…"] = "Searching the network for a FlexRadio…",
        ["Nessuna radio FlexRadio trovata (indicare l'indirizzo IP)"] = "No FlexRadio found (enter its IP address)",
        ["errore"] = "error",
        ["Assegnare DAX IQ {0} a un panadapter in SmartSDR."] = "Assign DAX IQ {0} to a panadapter in SmartSDR.",
        ["Nessun pacchetto UDP ricevuto: consentire JNR_SKM nel firewall di Windows (reti private)."] = "No UDP packets received: allow JNR_SKM in the Windows firewall.",
        ["il server ha restituito una pagina web invece del file"] = "the server returned a web page instead of the file",
        ["{0:N0} byte, solo {1} nominativi riconosciuti"] = "{0:N0} bytes, only {1} calls recognised",
        ["Inizio finestra JNR_SKM"] = "JNR_SKM window start",
        ["Fine finestra JNR_SKM"] = "JNR_SKM window end",
    };
}
