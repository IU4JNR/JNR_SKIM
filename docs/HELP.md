# JNR_SKM — User guide

*CW / RTTY skimmer for SunSDR2 (TCI) and FlexRadio (SmartSDR) — by IU4JNR* · [Italiano](HELP_IT.md)

Press **F1** in the program to open this guide.

## Contents

1. [Getting started](#getting-started)
2. [The main window](#the-main-window)
3. [Toolbar and keys](#toolbar-and-keys)
4. [Decoding](#decoding)
5. [Operating mode: Nor/DXPed or TEST](#operating-mode-nordxped-or-test)
6. [Split, DX station and 5NN](#split-dx-station-and-5nn)
7. [Spots on the radio](#spots-on-the-radio)
   - [Last three 5NN and Trend Bar](#last-three-5nn-and-trend-bar)
   - [Ham Alert (Telegram)](#ham-alert-telegram)
8. [Telnet server (loggers)](#telnet-server-loggers)
9. [External DX cluster](#external-dx-cluster)
10. [RBN output (Reverse Beacon Network)](#rbn-output-reverse-beacon-network)
11. [Country filter and presets](#country-filter-and-presets)
12. [MASTER.DTA](#masterdta)
13. [Updates](#updates)
14. [Several sessions](#several-sessions)
15. [Settings reference](#settings-reference)
16. [Troubleshooting](#troubleshooting)

## Getting started

**SunSDR2 / ExpertSDR3 (TCI)**

1. In ExpertSDR3 enable the TCI server (Options → TCI), port **40001**.
2. Start JNR_SKM. It connects to `127.0.0.1:40001`; the dot turns green with **TCI IQ** when the IQ stream arrives.
3. If stations appear mirrored compared with the ExpertSDR panorama, switch on *Swap I/Q* (Settings → Connection).

**FlexRadio (SmartSDR)**

1. Choose **Flex** in the toolbar (or Settings → Connection → SmartSDR). Leave the IP address empty to find the radio automatically.
2. In SmartSDR assign the **DAX IQ** channel (default 1) to the panadapter to decode. If none is assigned, JNR_SKM assigns it
   to the panadapter of the active slice.
3. The installer adds the Windows firewall rule for the UDP stream; with the portable version allow JNR_SKM when Windows asks.

**SDRplay (SDRconnect)**

1. In SDRconnect (1.0.6 or later) start the device (**Start**), switch on the **WebSocket server** (port **5454**) and **Full IQ**.
2. Choose **SDRc** in the toolbar (or Settings → Connection → SDRconnect). Host `127.0.0.1`, or the address of the PC that runs
   SDRconnect (allow port 5454 in its firewall).
3. JNR_SKM takes the IQ stream at the device rate and decodes a band (48 / 96 / **192** / 384 kHz, Settings → Connection →
   *Decoded band*) around the SDRconnect VFO. When the VFO gets near the edge the band moves with it.
4. Clicking a station tunes the SDRconnect VFO. There is no split and the spots do not appear on the SDRconnect waterfall;
   telnet, external cluster and RBN work as with the other radios.

## The main window

- The window takes the full screen width and 1/4 of the height, at the **top** of the screen. Drag its edges to resize it;
  right-click → *Reset size* restores the default.
- **Top strip**: frequency scale in kHz.
- **Middle**: falling waterfall (the newest line at the top).
- **Bottom**: decoded stations. Each label shows the callsign (or the last characters) and the CW speed in WPM
  ("RY" for RTTY). Labels that would overlap go to the next row. A **blinking yellow box** means the callsign has been read
  once and is not confirmed yet; the box becomes **steady** when it is confirmed (read again, or found in MASTER.DTA).
  A station that pauses to listen keeps its label as long as its spot lives (the silence time in Settings → Spot).
- **More rows**: drag the **divider** between waterfall and labels (the cursor becomes ↕) to choose 1 to 12 rows of
  callsigns. Make the window taller to keep a large waterfall too. The setting is remembered.
- **Ctrl + mouse wheel** makes text and labels larger or smaller. Labels never disappear: each one keeps its row while it stays visible.
- **Mouse wheel** changes the decode width (split) or the span around VFO A.
- **Tooltip** on a label: frequency, mode, SNR, speed, country and decoded text.
- **Colours**: green = CW, light blue = RTTY, red/yellow flashing = 5NN, grey = not heard for a while,
  **white border** = TEST mode, silent and about to be deleted.
- **Indicators** in the right-hand menu column: `TEST`, `● Cluster`, `CTY FLT ON`, `RBN`.

**Clicking**

- Click a **label** to tune the radio to that station: VFO B with split on, VFO A otherwise. Without split the waterfall is
  centred on the station and the VFO line moves with it; press **Home** (or right-click → *Waterfall on the decode window*)
  to go back. With split on, the waterfall stays still and only the red TX line moves.
- Click the **waterfall** to tune to that frequency.

## Toolbar and keys

Two menu styles (Settings → Display → *Menu style*, or right-click → *Side menu*): two narrow columns beside the
waterfall, or the auto-hiding bar at the top (move the mouse to the top edge or click the **▾ menu** tab). With the columns:

- **Left — the radio**: connection state, TCI / Flex, Connect/Disconnect, mode (CW, RTTY, CW+RTTY), decode width,
  dB threshold, SPLIT state.
- **Right — the tools**: Clear, Always on top, Settings ⚙, New session +, Guide ?, the indicators (TEST, ● Cluster,
  CTY FLT ON, RBN) and, when there is a new release, the green **Update** button.

The columns scale with Ctrl + wheel. Right-click → *What's new* shows the changes of the last two releases (also shown once
at the first start of a new version). With split on, the ghost filter switches to Strong by itself and goes back to your
level when split goes off.

| Key | Action |
|---|---|
| F1 | This guide |
| Esc | Clear all stations and delete JNR_SKM's spots |
| Home | Waterfall back on the decode window |
| Ctrl + wheel | Scale text and labels |

## Decoding

- **CW**: DeepCW neural network (Settings → Decoding → CW decoding engine; weak, fading and noisy signals read far better; text appears 2–3 s after sending) or the classic adaptive decoder, about 12–50 WPM. **RTTY**: 45.45 baud, 170 Hz shift. Mode CW, RTTY or CW+RTTY.
- **Callsign vote**: each reading of a callsign is a vote and the most sensible copy wins. Busted or partial copies
  (I8EYP or IZ8E for IZ8EYP) are pooled on the full call and do not become separate spots. MASTER.DTA and real cty.dat
  prefixes help the vote. Words glued to a call are removed (EA5AAFK → EA5AAF, DF1XCDE → DF1XC).
- **Ghost filter** (Settings → Decoding): filter width, minimum SNR per character, implausible words filter
  (Off / Normal / Strong), band limits (CW only in CW segments, RTTY only in RTTY segments).
- **Duplicates**: the same call on two signals within 200 Hz → only the strongest is kept.
- CW readings above **44 WPM** are noise: they are never spotted, and a spot already sent is deleted when the speed stays
  above 44 WPM for 8 seconds (a single wild reading on a weak signal or in a pile-up does not count).
- In a pile-up several stations share one frequency: a spot stays on while its callsign is still being sent on that
  frequency (for example the DX answering "HA8RD 5NN TU VK6LW"), even when the label shows another station.
- **dB threshold** (13 dB by default): lower it for weaker signals, raise it if false signals appear.
- **Max channels** (60 by default): how many stations are decoded at once. If the status line shows "all decoders busy", raise it (the PC must keep up).

## Operating mode: Nor/DXPed or TEST

Settings → *Spot* → **Operating mode**. The status line shows `TEST` when TEST mode is on.

| | **Nor/DXPed** | **TEST** |
|---|---|---|
| Spotted | every decoded call | only stations calling **CQ / TEST / QRZ** (the word before or after the call: "TEST IU4JNR" or "IU4JNR TEST") |
| Silence | spot deleted after the set time (default 60 s) | after **30 s** the label gets a **white border**; after **10 s more** label and spot are deleted |
| Split / 5NN | active | **off** (the whole band is decoded even if the radio is in split) |

The TEST times can be changed in the same tab.

## Split, DX station and 5NN

Only in **Nor/DXPed** mode.

- When the radio is in split, the decode window starts at **VFO A + 500 Hz** and is as wide as chosen
  (500 Hz … 20 kHz). Only what is inside the window is decoded.
- The waterfall shows the DX (VFO A) and the decode window together and stays still. The area outside the window is dimmed.
- **Yellow line** = the DX station (VFO A). Its **callsign is red on white**: read by a dedicated decoder on VFO A or,
  until then, taken from the latest external cluster spot on that frequency ("(cluster)").
- **Red line** = VFO B, your transmit frequency; it follows the radio.
- **5NN**: when a station inside the window sends 5NN (or 599), its label flashes, an alert appears and a red spot goes to the
  radio — in a pile-up this shows where the DX is listening. Optional beep.
- **Window markers**: two spots (`[` and `]`) on the radio panadapter at the window edges, removed when split goes off.
- **FlexRadio**: split means transmit on a slice after slice A of the same panadapter (the SPLIT button). VFO A = slice A,
  VFO B = TX slice.

## Slice decoding windows

- One window per slice: slice A, slice B (when SPLIT is on) and every other slice the radio has. Each decodes its slice on its own (CW, DeepCW when on) and **follows the VFO** within ±75 Hz. If the VFO jumps, the text of the old frequency is cleared and the text of the QSO that is already on the new frequency (heard by the skimmer, or seen there a few minutes ago) is brought back.
- DeepCW only runs while a signal is above the threshold set in Settings → Decoding (*DeepCW threshold for slice windows*), so noise does not turn into gibberish. In the slice windows its ear is narrower (±50 Hz).
- The title line (frequency, speed) has its own colour. A callsign decoded more than once appears in bold in the title; its font and size are separate too.
- No frame: drag the window anywhere to move it, drag the edges to resize. **Right-click** opens the settings: background and text colour, font, transparency, callsigns in their own colour, blink on 5NN and **always on top**.
- Slice B and the following slices **blink yellow** when they read 5NN. Show or hide all windows: right-click on the main window → Slice decoding windows.

## Spots on the radio

Settings → *Spot*. Spots go to the SunSDR2 panorama (TCI) and/or the SmartSDR panadapter, coloured by mode.
A spot stays while the station keeps transmitting and goes after the silence time of the current mode. When the vote
corrects a call, the spot of the wrong copy is deleted. Only spots created by JNR_SKM are ever deleted.

### Last three 5NN and Trend Bar

Settings → *Spot*. Both need split on.

- **Last three 5NN**: the three latest 5NN are marked on the JNR_SKM waterfall and, with the **experimental** box *Also send the 5NN markers to the radio panadapter* ticked (off by default; *Also send the Trend Bar…* does the same for the Trend Bar), also on the radio panadapter with a symbol of your choice (default ▼): **green** the oldest, **yellow** the middle one, **red** the newest. A new 5NN within 60 Hz of a marker moves it. Markers last 5 minutes (adjustable). SDRplay has no display, so they show on the waterfall only.
- **Trend Bar**: a red arrow ◄ or ► beside VFO B tells on which side of your transmit frequency the DX is answering, from the latest 5NN. It disappears when there is no clear side. Pick an arrow style and a colour (triangles ◄ ►, single arrows `<--` `-->`, double arrows ⇐ ⇒, feathered arrows ➽) or type your own symbols; and the size of the Trend Bar and of the 5NN arrows on the waterfall can be set (the radio uses its own font for spot labels).
- The 5NN spot on the radio and the 5NN alert on the waterfall go away after 30 seconds (adjustable) or when a newer 5NN appears; a station with its callsign keeps its normal spot.
- On the SunSDR2 (TCI) symbols go out as plain ASCII (▼ = `v`, ◄ ► = `<` `>`, ⇐ ⇒ = `<=` `=>`, ➽ = `->`), because ExpertSDR stops showing spots with other characters. SmartSDR gets the real symbols; if one does not show there, type another symbol (even a letter) in the field.

### Ham Alert (Telegram)

Ham Alert sends messages to your phone through a Telegram bot. How to set it up, once:

1. In Telegram open **@BotFather**, send `/newbot`, choose a name; it gives you a **token**. Treat it as a key: do not share it.
2. Open your new bot in Telegram and send it any message (for example "hi").
3. In JNR_SKM: Settings → *Cluster* → Ham Alert section. Paste the token, press **Find chat id** (it fills in your chat id), then **Test**: a message arrives on your phone.
4. Tick **Enable Ham Alert**, choose the alerts and press OK.

Alerts: 5NN read in a slice window, 5NN read by the skimmer, a call or prefix of your *wanted list* (for example `ZA, VP8, 3Y0`), radio or cluster disconnected, PC too slow for DeepCW.
At most one message every 10 seconds (adjustable); the same alert is not repeated for 5 minutes; if the network is down, messages are kept and retried for 5 minutes, then dropped.
Messages travel through Telegram's servers and are not end-to-end encrypted. The token is saved in the settings file on your PC.

## Telnet server (loggers)

The telnet server (default port **7300**) sends spots in DX-cluster format, e.g.

```
DX de JNRSKM-#:  14026.4  IK2ABC       CW  29 dB  34 WPM CQ           1634Z
```

In Log4OM, N1MM+ and similar programs add a cluster node `127.0.0.1` with that port; any callsign is accepted at `login:`.
External cluster spots are relayed through the same server (see below).

## External DX cluster

Settings → **Cluster**: host, port, login callsign, optional commands sent after login (separated by `;`, e.g. `set/skimmer`),
and whether the country filter also applies to cluster spots.

- Cluster spots are relayed by the JNR_SKM telnet server together with the skimmer spots (the telnet server must be on).
- **● Cluster** indicator: **green** = logged in, **yellow** = connecting or no data for 5 minutes,
  **red** = error (retrying every 30 s), grey = off. The tooltip shows host, spots received and last spot.
- **Reconnect** button: connects again at once with the values in the dialog.
- The cluster cannot be used while the RBN output is on.

## RBN output (Reverse Beacon Network)

The RBN accepts spots only through the official **RBN Aggregator** program, which reads a skimmer's telnet port.

1. Settings → *Cluster* → RBN section → tick **RBN Aggregator output** and enter your **node callsign**. The spotter becomes
   `CALL-#` (e.g. `IU4JNR-#`); enter your **locator** (required by the Aggregator). The telnet server then behaves like CW Skimmer Server:
   sign-in banner, answer to `SKIMMER/SETT` (the Aggregator forwards nothing without it) and spot lines with SNR, speed and
   CQ/DE (`DX de IU4JNR-#:  14026.4  IK2ABC         29 dB  34 WPM  CQ            1012Z`). A station still on the air is
   reported again every 10 minutes; within those 10 minutes the same callsign is sent again only if its frequency has
   changed by 200 Hz or more.
2. Keep the telnet server on (port 7300 or your choice).
3. Install RBN Aggregator (reversebeacon.net, needs .NET Framework 4) and add a skimmer connection to `127.0.0.1` and that port.
4. Check the *Status* page of Aggregator: your spots should appear there.

Rules while the RBN output is on:

- only callsigns decoded by JNR_SKM and confirmed by the vote are sent (no 5NN markers, no cluster spots);
- optionally only calls found in MASTER.DTA;
- the external DX cluster is switched off and cannot be enabled;
- the `RBN` indicator is green when everything is set, red if the callsign or the telnet server is missing.

Spots go out under your callsign: keep the PC clock synchronised (NTP) and the radio frequency calibrated.

## Country filter and presets

Settings → **Country**.

- Tick one or more DXCC countries (use the search box). With **Show and spot only stations from the selected countries** on,
  only those stations are shown, highlighted and spotted (radio, telnet, cluster relay). `CTY FLT ON` is shown.
- *Also show stations without a callsign*: keeps partial decodes on the map.
- **Presets**: type a name and press **Save preset** to store the ticked countries (same name = update it); pick a name to
  recall it; **Delete** removes it. Presets are shared by all sessions.
- The country comes from AD1C's **cty.dat**. A copy is built in; **Download now**, the URL and the automatic update keep it
  current, or **Load file…** uses a local copy.

## MASTER.DTA

Settings → **MASTER.DTA**: download it with one click from supercheckpartial.com or load the file used by N1MM/Log4OM.
A call in MASTER.DTA is confirmed at the first copy and wins the vote. *Spot only calls listed in MASTER.DTA* limits spots to known calls.

## Updates

At start-up and every 12 hours JNR_SKM checks for newer MASTER.DTA and cty.dat files and downloads them, and checks GitHub
for a new release. When one is out, a green **⬆ Update to Vx.y** button appears in the toolbar: it downloads the installer,
installs it silently and restarts the program. Settings → **Updates** has the options and **Check now**.

## Several sessions

Up to 9 sessions can run together (**+** button, right-click → *Open new session*, or start the program again), each with its
own settings, telnet port (7300, 7301…), DAX IQ channel and window markers. Command line: `JNR_SKM.exe --sessione 2`.

## Settings reference

| Tab | What is there |
|---|---|
| Decoding | mode, dB threshold, minimum SNR, filter widths, ghost filter, band limits, duplicates, channels, linger |
| Spot | operating mode (Nor/DXPed/TEST) and times, spots to the radio, lifetime and silence, window markers, last three 5NN, Trend Bar |
| Country | country filter, presets, cty.dat |
| Cluster | external DX cluster, reconnect; telnet server; RBN output; **Ham Alert** (Telegram token and chat id, test, alerts, wanted list, sending rate) |
| MASTER.DTA | download, file, automatic update, only known calls |
| Connection | TCI or SmartSDR, host/port, receiver, IQ rate, swap I/Q, DAX IQ channel |
| Display | colours, font, language, 5NN beep |
| Updates | data and program update checks |

Settings are stored in `%APPDATA%\JNR_SKM` (`settings.json`, `settings_2.json`…).

## Troubleshooting

| Problem | What to check |
|---|---|
| No IQ / dot not green | TCI enabled in ExpertSDR (port 40001); for Flex the DAX IQ channel on the panadapter and the firewall |
| Mirrored stations | Settings → Connection → Swap I/Q |
| Too many false characters | raise the dB threshold or the minimum SNR, ghost filter Strong, band limits on |
| Weak stations missed | lower the dB threshold, widen the CW filter a little |
| No spots on the radio | *Send spots to the radio* on; for Flex also *Send spots to the SmartSDR panadapter* |
| In TEST mode a station is not spotted | it has not been heard calling CQ / TEST / QRZ yet |
| Split ignored | TEST mode is on (split and 5NN are off in TEST) |
| Logger gets no spots | telnet server on, same port in the logger, firewall |
| Cluster red | host/port/callsign; press Reconnect; the tooltip shows the error |
| Cluster cannot be enabled | the RBN output is on |
| RBN indicator red | enter the node callsign and turn on the telnet server |
| Aggregator connected but no spots | update to 1.3.8 or later; on the Aggregator's Skimmer Traffic tab you should see the SETT answer and the DX de lines |
| Flex: lost packets | network load; a wired connection is best |
| SmartSDR log | right-click → Open SmartSDR log (`%APPDATA%\JNR_SKM\smartsdr.log`) |
| Spot log | right-click → Open spot log (`%APPDATA%\JNR_SKM\spots.log`): every spot sent and removed, with the reason (silence, busted copy, speed) — TCI and SmartSDR |

73 de IU4JNR
