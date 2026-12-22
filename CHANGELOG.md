# Changelog

All notable changes to JNR_SKM (formerly SunSkim). Release notes are taken from this file:
add a `## <version>` section before each release.

## 1.1.1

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
