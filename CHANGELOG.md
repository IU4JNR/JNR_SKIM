# Changelog

All notable changes to JNR_SKM (formerly SunSkim). Release notes are taken from this file:
add a `## <version>` section before each release.

## 1.5.5

- Busy bands: when every decoder (Max channels, 40 by default) is taken, a new signal at least 6 dB stronger takes the place of the weakest channel that has produced no callsign or has been silent for 20 s. Before, a busy band filled all decoders with weak signals and strong new stations were never decoded (e.g. IU1CZF on the TCI session). The status line shows "all decoders busy" when a signal still finds no decoder: raise Max channels (Settings → Decoding).
- IQ continuity check for every radio (TCI, SmartSDR, SDRconnect): when less than 97% of the IQ samples arrive, the status line shows "IQ received NN%" and the spot log writes it. Missing IQ breaks the Morse timing, so some stations are not decoded even when strong.

## 1.5.4

- A spot now stays while the decoder channel that found the station is on the air, whatever callsign the channel shows at that moment. A run station often does not send its own call every over ("TU", "5NN", the caller's call), and its spot was deleted after the silence time while it was still transmitting (e.g. HA8RM at 57 dB, deleted after 26 s).
- A busted copy spotted by the same channel (RA6LIE for RA6LUU) is deleted as soon as the right call is spotted; before, it stayed.
- TEST mode: when the vote corrects the callsign of a station already spotted, the corrected call is spotted at once; before, the old spot was deleted and the station stayed without a spot until it called CQ again.
- New spot log for TCI and SmartSDR (right-click → Open spot log, %APPDATA%\JNR_SKM\spots.log): every spot sent and removed, with the reason and how long ago it was sent and last heard.
- The 44 WPM limit counts only the time the station is keying. While a station listens, noise drives the speed estimate up with nothing decoded; after 8 s of that its spot was deleted well before the silence time (60 s), e.g. OM6RLL deleted after 29 s.

## 1.5.3

- A strong station's spot is no longer deleted by a weak ghost of it. A decoder 20 Hz from a strong signal can pick up the same callsign at a few dB with a wild speed reading; when that ghost went above 44 WPM, or its copy changed, it deleted the real station's spot, which came back a moment later with the ghost's values (e.g. S53R: 46 dB, deleted after 26 s, back at 2 dB). Now a spot is deleted that way only when no other channel within 300 Hz still decodes that callsign or still has it in its text.

## 1.5.2

- Spots no longer disappear while the station is still on the air. The 44 WPM limit now acts only when the speed stays above 44 WPM for 8 seconds: a single wild speed reading (weak signal, two stations on one frequency) deleted the spot and hid the label at once, and stopped the callsign from being reported, so some signals seemed not to be decoded.
- Pile-ups: when several stations take turns on one frequency, a spot stays on while its callsign is still being sent there (e.g. the DX answering "HA8RD 5NN TU VK6LW"); before, the DX spot was deleted 60 s after the label switched to a caller.
- SmartSDR: a second session (or another program) no longer takes the panadapter away from the first one. When the panadapter already carries another DAX IQ channel, JNR_SKM now uses a panadapter with no DAX IQ channel, or asks you to assign one in SmartSDR; before, it moved the panadapter to its own channel and the other session lost its IQ stream, so its spots disappeared.

## 1.5.1

- RBN: the same callsign is not sent to the RBN Aggregator again until 10 minutes have passed, unless its frequency has changed by 200 Hz or more (before, a new spot of the same station went out at once).
- Release notes name SDRplay (SDRconnect) among the supported radios.

## 1.5

- **JNR_SKM now also works with SDRconnect**, so with SDRplay RSP receivers: new IQ source **SDRc** (toolbar, or Settings → Connection → SDRconnect). JNR_SKM connects to the SDRconnect WebSocket API (port 5454; SDRconnect 1.0.6 or later with the WebSocket server and Full IQ on), takes the IQ stream at the device rate and decodes a 48 / 96 / 192 / 384 kHz band around the SDRconnect VFO; the band moves with the VFO when it gets near the edge. Clicking a station tunes the VFO. No split and no spots on the SDRconnect waterfall; telnet, external cluster and RBN work as usual.

## 1.4

- **Menu style of your choice**: two fixed columns beside the waterfall (the radio on the left: connect, TCI/Flex, mode, decode width, dB threshold, split state; the tools on the right: clear, always on top, settings, new session, guide, indicators, update) or the auto-hiding bar at the top as before. Settings → Display → Menu style, or right-click → Side menu; the change is immediate. The columns scale with Ctrl + wheel.
- With the side columns the TEST, Cluster, CTY FLT ON and RBN indicators are in the right-hand column, so nothing is drawn over the waterfall.
- With split on, the ghost-character filter switches to Strong by itself and goes back to your own level when split goes off (the saved setting is not changed).
- "What's new" window at the first start of a new version, with the changes of this release and of the one before; it can be opened again from the right-click menu.
- Changelog in English and Italian (CHANGELOG.md, CHANGELOG_IT.md).
- Includes all the RBN Aggregator fixes of 1.3.3 – 1.3.8.

## 1.3.8

- RBN Aggregator: "Primary Skimmer Callsign Or Grid Square Is Invalid" fixed for good. Skimmer Server writes the operator on two lines ("... is operated by JNR_SKM, CALL" and then "in COUNTRY (GRID)"): the Aggregator takes the callsign as the last word of the first line and the grid square from the second one.

## 1.3.7

- RBN Aggregator stayed at "Please enter your callsign:": it sends Enter as CR NUL with no LF, and JNR_SKM waited for an LF that never came. A line now also ends with CR alone, so the sign-in and the SKIMMER/SETT answer work.

## 1.3.6

- RBN Aggregator: "Primary Skimmer Callsign Or Grid Square Is Invalid" fixed. The operator part of the banner now has every field, as CW Skimmer writes it ("is operated by JNR_SKM, CALL in COUNTRY (GRID)"); with an empty QTH the Aggregator read the grid as the callsign. The locator is now required for the RBN output (the RBN indicator is red without it).

## 1.3.5

- RBN Aggregator: the sign-in banner has no blank lines any more. The Aggregator stopped reading at the empty line after "Welcome to the Skimmer Server Telnet cluster port!" and never saw the skimmer name and version.

## 1.3.4

- RBN Aggregator 6.7 refused JNR_SKM ("works only with CW Skimmer 1.71 or later and Skimmer Server 1.3 or later"): the banner now names the Skimmer Server version the Aggregator checks, in Skimmer Server's own spelling ("Skimmer Server v.1.6.0.145 is operated by JNR_SKM x.y, CALL in (GRID)"), with JNR_SKM and its version in the operator field.

## 1.3.3

- RBN Aggregator: the sign-in banner is now exactly the one of Skimmer Server ("Welcome to the Skimmer Server Telnet cluster port!", then "Skimmer Server JNR_SKM-x.y is operated by , CALL in (GRID)"). With the previous banner the Aggregator stopped after the first line and never signed in.

## 1.3.2

- RBN Aggregator output fixed: the Aggregator connected but forwarded no spots. The telnet server now behaves like CW Skimmer Server:
  - sign-in banner "Skimmer Server JNR_SKM-x.y is operated by CALL" (optional locator in Settings);
  - answers SKIMMER/SETT, also before sign-in (the Aggregator forwards nothing from a skimmer that does not answer it);
  - spot lines with the SNR first and no mode ("29 dB  34 WPM  CQ", or DE for a station that is not calling), in fixed columns;
  - a station still on the air is reported again every 10 minutes; sh/dx replays the last spots.

## 1.3.1

- Callsign labels are stable: each keeps its row while it stays visible, and none disappears when zooming (Ctrl + wheel) or when rows are full.
- Zooming in on the decode range no longer throws stations away: those out of view are paused and come back with their callsign when you zoom out again (within 30 s).
- CW readings faster than 44 WPM are treated as noise: never spotted, and a spot already sent is deleted.
- Connect/Disconnect, Clear and the other toolbar buttons are as low as the drop-down lists.
- The DXPed operating mode is now called Nor/DXPed (settings are kept).

## 1.3

- Operating mode in Settings → Spot / Telnet:
  - **TEST**: only stations calling CQ / TEST / QRZ are spotted (the word before or after the call); after 30 s of silence the label gets a white border, 10 s later label and spot are deleted; split and 5NN are off.
  - **DXPed**: spots are deleted after 60 s of silence (as before); split and 5NN work as before.
- **RBN Aggregator output** (can be switched on and off): the telnet server greets like CW Skimmer and spots go out as CALL-#, only decoded and confirmed calls (optionally only calls in MASTER.DTA), never 5NN or cluster spots. While it is on, the external DX cluster is off and cannot be enabled.
- Callsign rows: drag the divider between waterfall and callsigns to show 1 to 12 rows.
- Cluster tab: **Reconnect** button.
- User guide in English and Italian (HTML), opened with F1, the "?" button or the right-click menu; also in the repository (docs/HELP.md, docs/HELP_IT.md).
- Clicking a callsign now moves the VFO line at once (SmartSDR does not always report our own tune back).

## 1.2.1

- Split (5NN function on): the waterfall shows the DX station (VFO A) and the decode window together and stays still.
- The DX station line (VFO A) is yellow; its callsign is shown red on white, read by an extra decoder on VFO A or, if not decoded, taken from the latest telnet cluster spot on that frequency ("(cluster)").
- The TX line (VFO B) is solid red and follows the radio's VFO B; clicking a spot in split moves only the TX line.
- The DX station is never spotted and its 5NN is not highlighted.

## 1.2

- Better callsign decoding: every reading is a vote and the most sensible copy wins. Partial or busted copies (I8EYP, IZ8E for IZ8EYP; V4RTG, SV4I for SV4RTG; H3GD for OH3GD) are pooled on the full call instead of becoming spots of their own; MASTER.DTA and the cty.dat prefixes help the vote.
- Words glued to the call are removed (EA5AAFK → EA5AAF, DF1XCDE → DF1XC).
- When the vote corrects a call, the spot of the wrong copy is deleted at once.
- CW copies faster than 60 WPM are treated as noise and never spotted.
- SmartSDR: spots are no longer dropped by the radio before JNR_SKM removes them ("Invalid spot index").
- Cluster link indicator in the menu bar and over the waterfall: green = logged in, yellow = connecting or silent for 5 minutes, red = error (retrying); the tooltip shows host, spots received and last spot.
- "CTY FLT ON" indicator when the country filter is on.
- Country filter presets: save the ticked countries under a name (e.g. for a regional contest), recall, update or delete them in the Country tab.
- The window now opens at the top of the screen (further sessions stacked below); the Settings window is wider.

## 1.1.2

- Clicking a spot centres the waterfall on its frequency (the history slides sideways instead of being cleared). Outside the decode window the waterfall is dimmed, so it stays clear what is being decoded.
- Home key, or "Waterfall on the decode window" in the right-click menu, goes back to the normal view; tuning VFO A elsewhere does the same.

## 1.1

- Horizontal layout (from 1.1.0-beta1): full screen width, 1/4 height, falling waterfall, callsigns on up to 3 rows, auto-hiding toolbar, always on top, Ctrl + wheel scaling.
- Country filter: pick several DXCC countries in Settings; only stations from those countries are shown and spotted (radio, SmartSDR, telnet). Option to show stations without a callsign.
- Country lookup from AD1C's cty.dat (built-in copy); update it from Settings, automatically, or from a file. The country is shown in the callsign tooltip.
- External telnet DX cluster: JNR_SKM logs in to a cluster and relays its spots through its own telnet server together with the skimmer spots, with the same country filter.
- Automatic check for newer MASTER.DTA and cty.dat files on the servers.
- New program releases on GitHub: an "Update to Vx.y" button appears in the menu bar and installs the update with one click.

## 1.1.0-beta1

- New horizontal layout: full screen width, 1/4 of the screen height, resizable; Ctrl + mouse wheel scales text and labels.
- Falling waterfall (frequency left to right, newest line at the top); click on the waterfall to tune.
- Decoded callsigns shown under the waterfall, spread over up to 3 rows when they overlap (5NN and known calls first).
- Minimal auto-hiding toolbar: move the mouse to the top edge or click the "menu" tab.
- "Always on top" can be switched on or off from the toolbar or the right-click menu.

## 1.0.2

- User interface in English and Italian; the language is chosen in the installer and can be changed in Settings.
- Installer with language selection; English README.

## 1.0.1

- Multiple sessions at once (up to 9), each with its own settings, telnet port, DAX IQ channel and window position.

## 1.0.0

- SunSkim renamed to JNR_SKM; settings are migrated automatically and the installer replaces the old installation.

## Earlier SunSkim versions (1.0 – 1.2.5)

- Multi-channel CW and RTTY skimmer for SunSDR2 via TCI and FlexRadio via SmartSDR (DAX IQ).
- Split decoding window from VFO A +500 Hz, 5NN highlight, split window markers on the panadapter.
- Spots to the radio panadapter, DX-cluster telnet server for loggers, MASTER.DTA support.
- Ghost-character filters, band-plan limits, duplicate-call removal, lost UDP packet handling for FlexRadio.
