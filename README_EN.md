# JNR_SKM V1.2 by IU4JNR — CW / RTTY skimmer for SunSDR2 (TCI) and FlexRadio (SmartSDR)

JNR_SKM decodes CW and RTTY stations from the IQ stream of your SDR, highlights the 5NN in split pile-ups and
sends the decoded spots back to the radio's panadapter and to your logger.

## What it does

- Multi-channel CW (about 12–50 WPM) and RTTY (45.45 baud, 170 Hz) decoding; CW, RTTY or automatic CW+RTTY.
- IQ source selectable: **SunSDR2 / ExpertSDR3 via TCI** or **FlexRadio via SmartSDR (DAX IQ)**.
- **Split window**: when split is on, decoding starts at VFO A +500 Hz with a selectable width (500 Hz – 20 kHz);
  only what falls inside the window is decoded. Two markers `[` `]` show the window on the panadapter.
- **5NN highlight** (split only, inside the window): blinking label, alert with the frequency, red spot on the radio.
- **Spots** on the SunSDR2 / FlexRadio panadapter (can be turned off), deleted after 60 s of silence.
- **Telnet server** (port 7300) in DX-cluster format for Log4OM, N1MM and other loggers.
- **Clean decoding**: adjustable CW/RTTY filter width, minimum SNR, ghost filter, band-plan limits,
  duplicate calls within 200 Hz removed (strongest kept), MASTER.DTA download and lookup.
- Vertical colour display: full height, 1/4 of the screen, resizable; click a station to tune VFO A (VFO B in split).
- Multiple sessions at once, each with its own settings.

## Split: DX station and TX line

With split on, the waterfall shows the DX station (VFO A) and the decode window together and stays still. The DX station line is **yellow** and its callsign is shown **red on white**: it is read by a dedicated decoder on VFO A or, until then, taken from the latest telnet cluster spot on that frequency. The **red** line is VFO B (transmit) and follows the radio's VFO.

## Country filter

In the **Country** settings tab tick one or more DXCC countries (with a search box). With the filter on, only
stations from the approved countries are shown, highlighted and spotted (radio, SmartSDR, telnet); the others are
dropped. Stations without a callsign can be shown or hidden. Selections can be saved as named **presets** (e.g. for a regional contest) and recalled or updated later. With the filter on, a **CTY FLT ON** indicator is shown. The country comes from AD1C's **cty.dat**
(country-files.com): a copy is built in, and it can be updated from Settings (Download now, editable URL, automatic
update every N days) or loaded from a file. The country is also shown in the callsign tooltip.

## External telnet cluster

In the **Cluster** tab enter a DX cluster (host, port, login callsign, optional commands after login such as
`set/skimmer`). Cluster spots are relayed by the JNR_SKM telnet server (e.g. to Log4OM) together with the skimmer
spots, with the same country filter. Reconnects automatically. The **● Cluster** indicator is green when logged in, yellow while connecting or after 5 minutes without data, red on error.

## Updates

At start-up and every 12 hours JNR_SKM checks the servers for newer **MASTER.DTA** and **cty.dat** files and
downloads them, and checks GitHub for a new program release: when there is one, a green **⬆ Update to Vx.y**
button appears in the auto-hiding menu bar; one click downloads the installer, runs it silently and restarts the
program. The **Updates** tab has the options and a *Check now* button.

## Install

- `JNR_SKM_Vx.y.z_Setup.exe` — installer: choose **English** or **Italiano** at the start; installs to
  `C:\Program Files\JNR_SKM`, Start menu, optional desktop icon, Windows firewall rule, uninstaller.
- `JNR_SKM_Vx.y.z.exe` — portable single executable (uses the Windows display language).

The language can be changed later in Settings → Display → Language. Settings and MASTER.DTA are kept in
`%APPDATA%\JNR_SKM`.

## Setup

- **SunSDR2**: enable TCI in ExpertSDR3 (default port 40001). JNR_SKM connects to `127.0.0.1:40001`.
- **FlexRadio**: in SmartSDR assign a DAX IQ channel (default 1) to the panadapter to decode; select *Flex* in the
  toolbar. The radio is found automatically or by IP address.
- **Log4OM**: add a cluster node `127.0.0.1:7300`.

73 de IU4JNR
