# JNR_SKM V1.0 by IU4JNR — CW / RTTY skimmer for SunSDR2 (TCI) and FlexRadio (SmartSDR)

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
