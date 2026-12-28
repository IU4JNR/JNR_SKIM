# JNR_SKM by IU4JNR — CW / RTTY skimmer for SunSDR2 (TCI), FlexRadio (SmartSDR) and SDRplay (SDRconnect)

*(formerly SunSkim)* · [Italiano](README_IT.md) · **[User guide](docs/HELP.md)** · [Guida](docs/HELP_IT.md)

JNR_SKM is a multi-channel CW and RTTY skimmer for **SunSDR2 / ExpertSDR3** (via **TCI**) and **FlexRadio** (via the
SmartSDR API and **DAX IQ**). It takes the IQ stream, decodes every station in the decode window and sends the
decoded spots back to the radio's panadapter, to a logger through its telnet server, or both.

![icon](SunSkim/sunskim.ico)

## Download

From the **[Releases](../../releases/latest)** page (Windows 10/11 x64, no .NET installation needed):

- `JNR_SKM_V<version>_Setup.exe` — **installer**: choose English or Italian at the start; installs to
  `C:\Program Files\JNR_SKM` (or for the current user only), with a Start menu entry, optional desktop icon,
  Windows firewall rule and uninstaller.
- `JNR_SKM_V<version>.exe` — **portable**: a single executable, just run it.

Settings, MASTER.DTA, cty.dat and country presets are kept in `%APPDATA%\JNR_SKM` and survive updates and uninstalls.
New releases are offered inside the program (see *Updates*).

## Main window

- **Horizontal layout**: full screen width, 1/4 of the screen height, opened at the **top** of the screen
  (further sessions are stacked below). Resizable; position and size are remembered
  (right-click → *Reset size*). **Ctrl + mouse wheel** scales text and labels. *Always on top* can be switched
  on or off from the toolbar or the right-click menu.
- **Falling waterfall** (frequency from left to right, newest line at the top) with the frequency scale on top and
  the decoded callsigns underneath, spread over **1 to 12 rows** (drag the divider) when they overlap (5NN and known calls first).
  Next to each callsign: CW speed in WPM (or "RY" for RTTY). The tooltip shows frequency, SNR, speed, country and text.
- **Menu style of your choice**: two fixed narrow columns beside the waterfall (radio on the left, tools and indicators on
  the right) or the minimal auto-hiding bar at the top (move the mouse to the top edge or click the "▾ menu" tab).
  Settings → Display → *Menu style*, or right-click → *Side menu*.
- **What's new** window at the first start of a new version (right-click → *What's new* to open it again).
- With split on, the ghost filter switches to Strong by itself and goes back to your level when split goes off.
- **Click a station** to tune the radio to it (VFO B with split on, VFO A otherwise). Without split the waterfall is
  centred on the spot (Home key or right-click → *Waterfall on the decode window* to go back).
- Green = CW, light blue = RTTY, red = 5NN (colours can be changed).

## Decoding

- Adaptive **CW** decoder (about 12–50 WPM) and **RTTY** 45.45 baud / 170 Hz; mode CW, RTTY or CW+RTTY.
- **Callsign vote**: every reading is a vote and the most sensible copy wins. Partial or busted copies
  (I8EYP or IZ8E for IZ8EYP, V4RTG for SV4RTG) are pooled on the full call instead of becoming spots of their own;
  MASTER.DTA and the cty.dat prefixes help the vote. Words glued to the call are removed (EA5AAFK → EA5AAF).
  When the vote corrects a call, the spot of the wrong copy is deleted.
- **Ghost filter**: adjustable CW and RTTY filter width, minimum SNR per character, implausible words (E, T, EEIE, ISE…)
  dropped (Off / Normal / Strong), RTTY tones kept away from the CW decoder, and **band limits**: CW decoded only in the
  CW segments and RTTY only in the RTTY segments (editable lists, IARU Region 1 by default).
- **Duplicate calls**: the same call (or a near copy) on two signals within 200 Hz → only the strongest is kept.
- CW copies faster than 44 WPM are treated as noise: never spotted, and an existing spot is deleted.
- Without split the whole IQ band is decoded (or a span around VFO A, chosen with the mouse wheel).

## Operating mode: Nor/DXPed or TEST

Settings → *Spot / Telnet* → *Operating mode*:

- **Nor/DXPed**: every decoded call is spotted; a spot goes after 60 s of silence; split and 5NN are active.
- **TEST** (contests): only stations calling **CQ / TEST / QRZ** are spotted (word before or after the call); after **30 s** of
  silence the label gets a **white border** and **10 s** later label and spot are deleted; split and 5NN are off.

## RBN output

The **RBN Aggregator output** (Settings → *Spot / Telnet*, off by default) makes the telnet server behave like CW Skimmer so
that the official RBN Aggregator can forward the spots to the Reverse Beacon Network, as `CALL-#`. Only decoded and
confirmed calls are sent (optionally only calls in MASTER.DTA). While it is on, the external DX cluster is off.

## Split, DX station and 5NN

- With **split** on, the decode window starts at **VFO A + 500 Hz** and is as wide as chosen (500 Hz … 20 kHz,
  drop-down or mouse wheel). **Only what falls inside the window is decoded.**
- The waterfall shows the DX station (VFO A) and the decode window together and **stays still**.
  - The **DX station line (VFO A) is yellow** and its **callsign is red on white**: it is read by a dedicated decoder
    on VFO A or, until then, taken from the latest telnet cluster spot on that frequency.
  - The **red line is VFO B** (transmit) and follows the radio's VFO.
- **5NN highlight** (only with split on and only inside the window): when a station sends `5NN` (or `599`) its label
  flashes, an alert with the frequency appears and a red spot goes to the radio — in a split pile-up it shows at once
  where the DX is listening. Optional beep.
- **Window markers** on the panadapter: with split on, two spots (`[` and `]` by default) mark the start and end of the
  decode window; they follow VFO A and the width and are deleted when split goes off.

## Spots and telnet

- Spots go to the SunSDR2 panorama (TCI `spot:`) and/or to the SmartSDR panadapter (`spot add`), coloured by mode.
- A spot stays while the station keeps transmitting and is deleted after 60 s of silence (adjustable); it is sent again
  when the station comes back. Only spots created by JNR_SKM are ever deleted.
- **Telnet server** (port 7300) in DX-cluster format for loggers: in Log4OM add a cluster `127.0.0.1:7300`
  (any callsign is accepted at `login:`). Lines such as
  `DX de JNRSKM-#:  14026.4  IK2ABC       CW  29 dB  34 WPM CQ           1634Z`.
- **External telnet cluster** (Settings → *Cluster*): host, port, login callsign and optional commands after login
  (e.g. `set/skimmer`). Its spots are relayed by the JNR_SKM telnet server together with the skimmer spots, with the
  same country filter. Reconnects automatically, or at once with the **Reconnect** button. The **● Cluster** indicator is green when logged in, yellow while
  connecting or after 5 minutes without data, red on error; the tooltip shows host, spots received and last spot.

## Country filter

In the **Country** settings tab tick one or more DXCC countries (with a search box). With the filter on, only stations
from the approved countries are shown, highlighted and spotted (radio, SmartSDR, telnet, external cluster); the others are
dropped. Stations without a callsign can be shown or hidden. A **CTY FLT ON** indicator is shown while the filter is on.

- **Presets**: save the ticked countries under a name (e.g. for a regional contest), recall them, update them (same name)
  or delete them. Presets are shared by all sessions.
- The country comes from AD1C's **cty.dat** (country-files.com). A copy is built in; it can be updated from Settings
  (Download now, editable URL, automatic update every N days) or loaded from a file.

## MASTER.DTA

Super Check Partial database: one-click download from supercheckpartial.com (Settings → MASTER.DTA or right-click), or
load the file used by N1MM / Log4OM. A call in the database is confirmed at the first copy and helps the callsign vote;
optionally only calls in the database are spotted.

## Updates

At start-up and every 12 hours JNR_SKM checks the servers for newer **MASTER.DTA** and **cty.dat** files and downloads
them, and checks GitHub for a new program release. When there is one, a green **⬆ Update to Vx.y** button appears in the
menu bar: one click downloads the installer, runs it silently and restarts the program. Settings → *Updates* has the
options and a *Check now* button.

## Radio sources: TCI, SmartSDR or SDRconnect

Choose the IQ source in the toolbar (**TCI / Flex / SDRc**) or in Settings → *Connection*:

- **TCI** — SunSDR2 / ExpertSDR3 (WebSocket, port 40001).
- **SmartSDR** — FlexRadio 6000/8000/Aurora: JNR_SKM connects to the TCP API (port 4992), binds to the SmartSDR client
  (multiFLEX), opens a **DAX IQ** stream and receives the VITA-49 packets over UDP.
  - Empty IP address = automatic discovery of the radio on the network.
  - In SmartSDR assign the **DAX IQ** channel (default 1) to the panadapter to decode; if it is not assigned,
    JNR_SKM assigns it to the panadapter of the active slice.
  - Split, as in SmartSDR: on when transmit is on a slice after slice A of the same panadapter
    (the slice created by the SPLIT button). VFO A = slice A (listening to the DX), VFO B = TX slice.
  - Spots on the SmartSDR panadapter can be switched on or off (Settings → *Spot / Telnet*).
  - IQ sample byte order is detected automatically; lost UDP packets are replaced with silence of the same length so
    Morse timing stays right (8 MB UDP receive buffer; lost packets are shown in the status line).
  - The installer adds the Windows firewall rule; with the portable version allow JNR_SKM when Windows asks.
- **SDRconnect** — SDRplay RSP receivers through the SDRconnect WebSocket API (port 5454, SDRconnect 1.0.6 or later,
  WebSocket server and Full IQ on). The IQ stream at the device rate is mixed and decimated to a 48–384 kHz band around the
  SDRconnect VFO, which follows the VFO when it nears the edge. A click tunes the VFO; no split, no spots on the SDRconnect display.
  - Diagnostics: the radio traffic is logged to `%APPDATA%\JNR_SKM\smartsdr.log` (right-click → *Open SmartSDR log*).

## Several sessions at once

Up to 9 copies of JNR_SKM can run together (**+** button, right-click → *Open new session*, or start the program again),
e.g. one on a SunSDR2 via TCI and one on a FlexRadio, or two receivers/panadapters of the same radio.

- Each session has its own number (in the title) and its own settings (`settings.json`, `settings_2.json`, …).
- A new session starts from session 1's settings with the next telnet port (7301, 7302…), the next DAX IQ channel and
  numbered window markers (`[2` `]2`…), so it does not clash with the others.
- To open a given session: `JNR_SKM.exe --sessione 2`.

## Language

The installer asks for **English** or **Italiano** at the start; the program, shortcuts and readme use that language.
It can be changed in Settings → *Display* → *Language*. The portable version follows the Windows language.

## Setup (SunSDR2)

1. In ExpertSDR3 enable the **TCI** server (Options → TCI), default port **40001**.
2. Start `JNR_SKM.exe`: it connects to `127.0.0.1:40001`. The dot turns green with "TCI IQ" when the IQ stream arrives.
3. With ⚙ set host/port, receiver (TRX 0/1), IQ sample rate (48 kHz recommended), split window offset (500 Hz),
   maximum channels, spot lifetime, colours, font and so on.

**dB threshold**: lower it to decode weaker signals, raise it if too many false signals appear.
If stations appear mirrored compared with the ExpertSDR panorama, switch on *Swap I/Q* in Settings.

## Commands used

| Direction | TCI commands |
|---|---|
| received | `dds`, `vfo`, `split_enable`, `ready`, `device`, binary IQ stream (type 0) |
| sent | `iq_samplerate`, `iq_start`, `iq_stop`, `spot`, `spot_delete` (spots and window markers), `vfo` (click on a station) |

SmartSDR: `sub slice/pan/client all`, `client bind`, `stream create type=dax_iq`, `stream set daxiq_rate`,
`spot add` / `spot remove`, `slice tune`.

## Building

The executable is built by GitHub Actions (`.github/workflows/build.yml`) on every push; every push to `main` publishes
the release `JNR_SKM_V<version>` with the installer and the portable executable. Release notes come from
[CHANGELOG.md](CHANGELOG.md).

Locally (Windows, .NET 8 SDK):

```
dotnet run -c Release --project Tests/SunSkim.Tests.csproj      # tests with synthetic signals
dotnet publish SunSkim/SunSkim.csproj -c Release -o out          # builds out\JNR_SKM.exe
```

The `Tests` project generates CW (18–40 WPM), RTTY and noise and checks decoding, the split window, 5NN detection, the
callsign vote, the country filter, the telnet server and cluster relay, and the whole TCI and SmartSDR exchange with
simulated radios.

## Credits

Country data: **cty.dat** by Jim Reisert AD1C, [country-files.com](https://www.country-files.com).
MASTER.DTA: [supercheckpartial.com](https://www.supercheckpartial.com).

73 de IU4JNR

---

> The source code is maintained in a private repository. This repository only hosts the README, the documentation, the change logs and the installers (see **Releases**).
