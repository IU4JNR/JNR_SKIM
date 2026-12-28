# Changelog

All notable changes to JNR_SKM (formerly SunSkim). Release notes are taken from this file:
add a `## <version>` section before each release.

## 2.2.3

- **Two experimental boxes in Settings → Spot, under Trend Bar**: *Also send the 5NN markers to the radio panadapter* and *Also send the Trend Bar to the radio panadapter*. They are **off by default**: the markers and the Trend Bar are always drawn on the JNR_SKM waterfall, and only with a box ticked are they also sent to the radio as spots (on TCI some radios stop showing spots, on SmartSDR not every symbol is displayed).

## 2.2.2

- **Trend Bar arrows point the way the DX answers**: left ⇐ / `<--`, right ⇒ / `-->`; the double arrows are now real double arrows (⇐ ⇒), without the "=" sign that SmartSDR did not accept. The arrows have a colour of your choice.
- **TCI: symbols no longer disappear**: ExpertSDR stops showing spots that carry non-ASCII characters, so on TCI the symbols go out as plain ASCII (▼ = v, ◄ ► = < >, ⇐ ⇒ = <= =>, ➽ = ->). SmartSDR gets the real symbols. The three 5NN markers now differ by invisible trailing spaces.
- **Settings tabs**: *Spot* (renamed from Spot / Telnet), then MASTER.DTA, Country filter, Cluster (now with the Telnet server and RBN, then Ham Alert), Display, Connection and Updates.

## 2.2.1

- **Settings tabs reordered**: Decoding first, *Country filter*, Ham Alert now inside the Cluster tab, Connection second to last and Updates last.
- **The 5NN goes away**: the 5NN spot on the radio and the 5NN alert at the top right of the waterfall disappear after 30 s (adjustable) or as soon as a newer 5NN appears. A station with its callsign keeps its normal spot, only the 5NN colour goes.
- **Trend Bar symbols**: pick a style (triangles ◄ ►, single arrows --> <--, double arrows ==> <==, feathered arrows ➽) or type your own for left and right, and the **size** of the Trend Bar and of the 5NN arrows on the waterfall can be set (Settings → Spot / Telnet). The radio draws spot labels in its own font, so the size applies to the waterfall only.

## 2.2

- **DeepCW in the slice windows**: it only runs while a signal is above a threshold (Settings → Decoding, adjustable), so noise no longer turns into gibberish, and its ear is narrower (±50 Hz). Jobs are no longer run for channels outside the split window.
- **VFO jump**: the text of the old frequency is cleared; the text of the QSO that is already on the new frequency (from the skimmer, or seen there a few minutes ago) comes back.
- **Title line colour**: frequency and speed have their own colour, independent from the callsign (right-click on a window).
- **Last three 5NN** on the panadapter (radio and waterfall): a symbol of your choice (default ▼), green the oldest, yellow the middle one, red the newest.
- **Trend Bar** (off by default): a red arrow beside VFO B toward the side where the DX is answering.
- **Ham Alert**: alerts on your phone through a Telegram bot (5NN in a slice window or on the skimmer, wanted calls and prefixes, radio or cluster disconnected, PC too slow). Setup steps are in the Help.
- Spot labels can now carry non-ASCII symbols (UTF-8 towards the radio).

## 2.1.4

- **Text cleaning**: runs of E ("E", "EEE", "EEEEE") and of one repeated letter are treated as errors and cut out: in the slice windows they split the text, so the call stands apart from the rest.
- **Standard abbreviations are separated from the call**: "DEIU4JNR" reads "DE IU4JNR", "IU4JNRGM" reads "IU4JNR GM" (also GA, GE, GN, TNX, TKS, 73, TU, KN, BK, PSE, QRZ and other Q-codes). A call already copied that later shows up glued to other characters is checked against this list before it is taken for a new call, both in the decoder (the call keeps its votes) and in the text shown (slice windows and channel tooltips).

## 2.1.3

- **DeepCW is faster**: text is settled sooner (the "freeze" guard is 1 s instead of 2 s, the right edge of each window fades over 0.5 s), slice windows run the network twice a second, and the default analysis window is 6 s instead of 8 s. Only channels with a recent signal are processed, as before.
- The status line shows the average time the network takes per window (e.g. "DeepCW 85 ms") and warns when the PC is too slow. If so, lower the number of DeepCW channels in Settings.

## 2.1.2

- **Callsign in the title bar**: as soon as a callsign has been decoded more than once in a slice window, it is shown in **bold** in the title bar, next to the frequency (in the callsign colour). It has its **own font and size**, independent from the window text: right-click → "Title callsign font…".

## 2.1.1

- **Slice windows without any frame or button**: the whole window is text. Drag it anywhere to move it, drag its edges to resize it. **Right-click opens the settings** straight away: background colour, **text colour**, font, transparency, blink on 5NN, always on top, and **callsigns in their own colour** (on/off and colour of your choice).
- The frequency in the window title is the VFO frequency (it no longer jumps by a few Hz), and a window stays on the signal it follows while that signal is within 3 dB of the strongest one nearby (no hopping between stations in a pile-up).

## 2.1

- **Decoding windows for every slice.** A separate window decodes slice A, slice B as soon as SPLIT is on, and every further slice (C, D…) the radio has. Each window decodes its own slice independently of the skimmer, in CW, with DeepCW when it is on, and **follows the VFO**: when you tune, the decoder follows the signal within ±75 Hz; when the VFO jumps to another frequency the window starts a new line and decodes the new signal. Title: slice, frequency, speed.
- The windows have **no border**: drag them by the top strip, resize them by the edges, each one moves independently. Right-click (or the ⚙ button) for background and text colour, font, transparency and "blink on 5NN". The **On top** tick keeps a window above every other program. Place, size and look are saved. They stay visible when the main skimmer is minimised.
- **The window blinks yellow when it reads 5NN** (slice B and the following slices by default; slice A is steady unless you switch it on in its settings).
- Show or hide all windows: right-click on the main window → Slice decoding windows. Not available with SDRconnect, which has a single VFO (window A only).

## 2.0

- **DeepCW neural decoder.** CW is now read by the DeepCW neural network (model by e04, MIT licence), which copies weak, fading and noisy signals far better than the classic decoder. In tests it reads a signal with a 0 dB signal-to-noise ratio in 500 Hz without a single error. It is on by default: Settings → Decoding → CW decoding engine (Classic / DeepCW). The network is built into the program (no download) and works offline.
- Every CW channel is cut out of the IQ stream, turned into audio and given to the network once a second; only the signal on the channel frequency (±75 Hz) is read, so a strong neighbour no longer produces mixed text. Text appears about 2–3 seconds after it is sent.
- DeepCW uses CPU: at most 24 channels use it at the same time (Settings → Decoding; the other channels use the classic decoder), on background threads that leave the radio streams alone. If the network cannot be loaded, the status line says so and the classic decoder is used.
- Spots, calls vote, blinking box, spot log and everything else work as before; the classic decoder keeps measuring speed and signal level.
- Licences of DeepCW (MIT, e04) and ONNX Runtime (MIT, Microsoft): THIRD_PARTY_NOTICES.md in the program folder.

## 1.6

- **JNR_SKM now also works with SDRconnect**, so with SDRplay RSP receivers: new IQ source **SDRc** (toolbar, or Settings → Connection → SDRconnect). JNR_SKM connects to the SDRconnect WebSocket API (port 5454; SDRconnect 1.0.6 or later with the WebSocket server and Full IQ on), takes the IQ stream at the device rate and decodes a 48 / 96 / 192 / 384 kHz band around the SDRconnect VFO; the band moves with the VFO when it gets near the edge. Clicking a station tunes the VFO. No split and no spots on the SDRconnect waterfall; telnet, external cluster and RBN work as usual.
- **Spots and labels live as long as the station is on the air.** A spot stays while the decoder channel that found the station is still on the air, whatever callsign the channel shows at that moment (a run station often does not send its own call every over); in a pile-up, a spot stays while its call is still sent on that frequency. The callsign labels on the skimmer last as long as the spot: a station that pauses to listen keeps its label for the silence time set in Settings → Spot. Before, spots and labels went much earlier.
- 44 WPM limit: a station is treated as noise only when its speed stays above 44 WPM for 8 seconds of keying (not while it listens), and a weak copy of a strong station 20 Hz away can no longer delete or take over the real station's spot and label.
- **Blinking yellow box** around a callsign read once and not confirmed yet; the box is steady once the call is confirmed (read again, or in MASTER.DTA).
- A busted copy spotted by the same channel (RA6LIE for RA6LUU) is deleted as soon as the right call is spotted. TEST mode: a correction of a station already spotted is spotted at once.
- **Busy bands**: peaks sitting on a broad signal (SSB, wideband QRM) no longer take decoders, and when all decoders are busy a new signal at least 6 dB stronger takes the place of the weakest channel without a callsign. Strong stations are decoded at once instead of with a long delay. "All decoders busy" in the status line means a strong signal was left out: raise Max channels.
- New defaults: detection threshold 13 dB and 60 channels (settings already saved keep their values).
- **Spot log** for every radio (right-click → Open spot log, %APPDATA%\JNR_SKM\spots.log): every spot sent and removed, every label taken off the skimmer, with the reason.
- IQ continuity check (TCI, SmartSDR, SDRconnect): "IQ received NN%" in the status line when less than 97% of the IQ samples arrive.
- SmartSDR: a second session no longer takes the panadapter away from the first one (it moved the panadapter to its own DAX IQ channel and the other session lost its IQ).
- RBN: the same callsign is not sent to the RBN Aggregator again until 10 minutes have passed, unless its frequency has changed by 200 Hz or more.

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
