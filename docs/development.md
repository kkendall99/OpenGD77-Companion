# OpenGD77 Companion: how it gets built

**Where things are.** This file lives in the OpenGD77 Companion's repository (<https://github.com/kkendall99/OpenGD77-Companion>), as `docs/development.md`. The radio's side of the link is in the firmware's repository, <https://github.com/kkendall99/OpenGD77-MD9600-KD7YCX>, whose `docs/dev-instructions.md` is the place to start. In the maintainer's workspace the two sit together: the firmware's repository at the top, this one cloned into its `companion/` folder, which its `.gitignore` leaves out. Paths below are written from that top folder: `companion/app/` is `app/` in a clone of this repository alone, and `md9600/` and `docs/` are the firmware's. The tests' conversations with the firmware need the firmware's source beside them (7.1).

A Windows program that sits beside the MD-9600 and gives it a full keyboard and screen for APRS: who is being heard, messages in and out. The radio stays the modem. The two are joined by the USB cable that is already there.

**Called APRS Companion up to version 1.6.** The user renamed it OpenGD77 Companion on 6 December 2026, before publishing it in a public repository of its own, because it is to work with more OpenGD77 radios than the TYT MD-9600 in time. Older entries in this record use the new name for the same program.

**Status, 5 December 2026: the first hand-over works on the user's radio** ("Connected: KD7YCX-7 on 144.390 MHz", stations arriving). **Step 5 is built and tested on this PC, waiting for the second hand-over:** messages, readable positions, a station's history, every packet, CSV files, settings, and changing the radio's channel from the PC (which needs new firmware). **Version 1.2 gives the window a new look** (7.5): the same pages and the same behaviour, drawn by the program's own controls. Built, and seen on this PC through the preview (7.6); on 6 December the user sent a picture of 1.2 running on Windows, connected to the radio. **Version 1.3 (6 December) adds two things the user asked for on seeing it:** a message still going out can be stopped, and a conversation can be deleted (7.3). Built and tested on this PC, waiting for the user to try it. **Version 1.4 (6 December) puts the radio's panel in the band, as the user asked:** a drawn LCD with the channel and frequency, a green light for receiving and a red one for transmitting, a signal meter, and the power the radio is set to while it transmits (7.3). It needs new firmware: link version 3, which adds `STAT` and `BYE` (4.2). Built and tested on this PC, waiting for the user to flash and try it. Versions 1.5 and 1.6 followed the same day (7.3). **Version 1.7 (6 December) is the first called OpenGD77 Companion:** the radio's model over the callsign in place of CONNECTED, and a search on the Messages page; no new firmware. **Published 6 December 2026** as this repository's release 1.7, together with the firmware's v1.2, the first release with the link. Section 10 tracks progress. Sections 4 to 7 record what was built; what is still a plan says so.

Three words mark how firm a statement is:

| Word | Meaning |
|---|---|
| *Checked* | Read in the source or tried on this machine on 5 December 2026 |
| *Proposed* | The design to build, unless something found on the way changes it |
| *Unknown* | Only the radio or the Windows PC can answer. Collected in section 11 |

Read [../dev-instructions.md](https://github.com/kkendall99/OpenGD77-MD9600-KD7YCX/blob/main/docs/dev-instructions.md) first. Everything there about building, testing, budgets and handing over firmware applies to the firmware half of this project. This file covers only what is specific to the companion.

---

## 1. The idea

```
 Other stations               MD-9600                      Windows PC
  (on the air)        (KD7YCX Edition firmware)          (OpenGD77 Companion)

  1200 baud   ----->  receiver, APRS decoder   -- USB -->  heard list,
  packets                                        serial    messages
              <-----  APRS encoder, transmitter <- link -- text typed on
                                                 (KISS)    the keyboard
```

- **The radio does what it already does.** It turns received audio into packets and packets into transmitted audio. Both exist and work (v1.1).
- **The PC does what the radio is bad at.** Typing, keeping a history, acknowledging a message, sending one again until it is acknowledged. None of that fits comfortably in 8 KB of RAM and a keypad microphone.
- **The new part is the middle.** The firmware learns to pass packets across USB, in **KISS**, the format packet modems have used to talk to computers since the 1980s. Using the standard means existing APRS programs can use the radio too, and our own program is not the only way in.

Two things get built:

| Part | Where | Language |
|---|---|---|
| The USB link in the firmware | `md9600/` | C, as the rest of the firmware |
| The Windows program | `companion/`, a new folder at the repository root | C# |

---

## 2. What is already known

All of this is *checked*. It is here so that nobody reads these files again to find it.

### 2.1 The USB link

| Fact | Where it comes from |
|---|---|
| The radio is a USB serial (CDC) device, vendor `1FC9`, product `0094` | `USB_DEVICE/App/usbd_desc.c` |
| **Every STM32 OpenGD77 radio has that same ID**, the user's UV390 handheld included | The same file in the handheld source |
| The radio reports the name "OpenMD9600 Transceiver" and a serial number made from the processor's unique ID | `usbd_desc.c`, `Get_SerialNum()` |
| Windows shows it as "OpenGD77 (COMn)" | The user's PC. The name is not the one the radio reports, so it comes from the driver *(inferred)* |
| Data moves in packets of 64 bytes at most | `usbd_cdc.h` |
| Baud rate, parity and DTR are ignored | `CDC_Control_FS()` does nothing with them |
| Bytes from the PC arrive in `CDC_Receive_FS()`, **in interrupt context**, one USB packet at a time | [usbd_cdc_if.c](https://github.com/kkendall99/OpenGD77-MD9600-KD7YCX/blob/main/md9600/MD9600_firmware/USB_DEVICE/App/usbd_cdc_if.c) |
| That function collects one request into `com_requestbuffer` and sets `com_request`; the main loop answers it in `tick_com_request()` | [usb_com.c](https://github.com/kkendall99/OpenGD77-MD9600-KD7YCX/blob/main/md9600/MD9600_firmware/application/source/usb/usb_com.c) |
| While a request is waiting, anything else that arrives is answered with `-` and dropped | `CDC_Receive_FS()` |
| A request that starts with a byte the radio does not know is taken as complete after one USB packet | `CDC_Receive_FS()`, the `default` case |
| The radio sends with `CDC_Transmit_FS(buf, len)`. It copies the bytes and returns at once. It returns `USBD_BUSY` while the PC has not collected the previous send | `usbd_cdc_if.c` |
| **The radio already sends without being asked:** GPS lines when the GPS is set to NMEA, and DMR frames in hotspot mode | `gps.c` (through `USB_DEBUG_printf()`), `hotspot.c` |
| Hotspot mode starts by itself when a packet begins with `E0` and the hotspot setting is not Off | `CDC_Receive_FS()` |
| Four 2,048-byte buffers already serve USB: `com_requestbuffer`, `usbComSendBuf`, and the two inside `usbd_cdc_if.c` | `nm` on the V5 build |

### 2.2 Asking a radio what it is

The CPS protocol has a read that every OpenGD77 firmware answers, stock firmware included, and that changes nothing on the radio's screen.

Send 8 bytes: `52 09 00 00 00 00 00 00` (`R`, area 9, then an address and a length that this area ignores).

The answer is 49 bytes: `52 00 2E`, then this, numbers low byte first:

| Offset | Size | Content |
|---|---|---|
| 0 | 4 | Structure version, 3 |
| 4 | 4 | Radio type: 0 GD-77, 1 GD-77S, 2 DM-1801, 3 RD-5R, 4 DM-1801A, **5 MD-9600**, 6 MD-UV380 and UV390, 7 MD-380, 8 and 10 DM-1701, 9 MD-2017 |
| 8 | 16 | Commit the firmware was built from, as text |
| 24 | 16 | Build date and time, `YYYYMMDDHHMMSS` |
| 40 | 4 | Flash chip ID |
| 44 | 2 | Feature bits |

A failed read is answered with the single byte `-`.

### 2.3 The decoder

- A packet with a good checksum is copied, without the checksum, into `aprsPending` (256 bytes) by `aprsFrameEnd()`, in interrupt context. `aprsDecodeTick()` in the main loop then logs it, beeps and clears `aprsPendingLen`. [aprsDecode.c](https://github.com/kkendall99/OpenGD77-MD9600-KD7YCX/blob/main/md9600/MD9600_firmware/application/source/functions/aprsDecode.c)
- What sits in `aprsPending` is the raw AX.25 frame: addresses, control byte, protocol byte, information field. **That is byte for byte what a KISS data frame carries.** Nothing needs converting.
- The longest frame is 254 bytes.
- Decoding runs only on an FM channel, with the squelch open, while not transmitting.
- `aprsDecodeGetStats()` and `aprsDecodeGetHeard()` count transmissions heard and packets recovered. Good divided by heard is the real success rate, and nobody has read it off the radio yet.

### 2.4 The transmitter

- `aprsSendInfoField(info)` sends a text as an APRS packet on the channel the radio is on. It builds the header itself in `enqueueHeader()`: destination `APOG77`, the radio's callsign (the first six characters of the radio name) with the SSID and path of the channel's APRS configuration. [aprs.c](https://github.com/kkendall99/OpenGD77-MD9600-KD7YCX/blob/main/md9600/MD9600_firmware/application/source/functions/aprs.c)
- It refuses, with a reason for the screen, on a DMR channel, a receive-only or out-of-band channel, while scanning, while transmitting, and with no callsign set.
- **It blocks the main loop for up to two seconds** waiting for a clear channel, then keys, waits 50 ms and sends 40 flags of preamble. The bits go out under a timer interrupt and `aprsBeaconingTick()` unkeys.
- The encoder's buffer is 256 bytes, 2,048 bits, and `enqueueBit()` **silently drops what does not fit**. Preamble, closing flags and checksum take about 363 of those bits. A frame of 175 bytes always fits; one of about 200 usually does, depending on how many bits need stuffing.
- The radio numbers the messages it composes itself 1 to 99 (`sendMsgCount` in `menuAPRSSend.c`).

### 2.5 Limits that come with the idea

| Limit | Consequence |
|---|---|
| One receiver | While the companion is in use the radio sits on the APRS channel. It is not available for voice elsewhere |
| FM only, squelch open | The radio must be on an FM channel. The program has to say so when it is not |
| One program per serial port | The CPS and the companion cannot both be open |
| Hotspot mode uses the same port and the same radio | Not at the same time as APRS |
| GPS lines in NMEA mode go out on the same port | They would land between KISS frames. Held off while the link is on (4.3) |
| Budgets | Before the link: 78,708 bytes of code space and 7,764 bytes of main RAM free on V5. With it and its manual topic: 73,636 and 6,804. With zones and channels (step 5): 71,268 and 6,756 |

---

## 3. Finding the radio: the port number is never fixed

*Decided by the user, 5 December 2026:* the COM number is different each time the radio is plugged in. The program finds the radio itself.

**The rule: the program never asks for a port, never stores one and has no port setting.** It may show the port name it found, as information, so that a problem can be described.

### 3.1 How it finds the radio

*Decided by the user, 5 December 2026:* **a candidate is a serial port whose device name contains "opengd77", compared without regard to case** (as `grep -i` would). On the user's PC the radio shows as "OpenGD77 (COMn)". This replaces the USB-ID method first proposed here.

While not connected, every two seconds:

1. **List the candidates.** Every serial port present, with the name Windows shows for its device (WMI, `Win32_PnPEntity`; the registry's `Enum` tree if WMI fails). A candidate is one whose name, in lower case, contains `opengd77`. The others are listed on the Details page with the reason they were passed over.
2. **Ask each candidate what it is** with the read of section 2.2, allowing half a second for the answer. Still needed: every OpenGD77 radio shows the same name, the user's UV390 handheld included.
3. **If it is an MD-9600, say `HELLO`** (4.2). Firmware that has the link answers with `INFO`. Firmware that does not answers `-`.
4. **Connected.** Repeat `HELLO` every ten seconds. The link is lost when a read or write fails, when the port leaves the list of present ports, or when two `HELLO`s go unanswered. Then go back to step 1.

Switching the radio off, pulling the cable, or plugging it into another socket all end in step 1 and reconnect by themselves, whatever number Windows gives the port next.

The name comes from the driver. The OpenGD77 driver that the CPS installs gives it, and anyone who has flashed this firmware has that driver. A PC with only Windows' own driver would show "USB Serial Device (COMn)" and the program would not find the radio there; the Details page then lists that port and its name, which says what happened.

### 3.2 What the user is told

One line at the top of the window, in plain words. Every outcome has its own text, because nobody can see into the cable.

| What was found | The line says |
|---|---|
| No candidate | Looking for the radio. Plug in the USB cable and switch the radio on. |
| A candidate that cannot be opened | The radio is there (COM7) but another program is using it. Close the CPS. |
| A candidate that does not answer | Something on COM7 looks like the radio but does not answer. |
| An OpenGD77 radio that is not an MD-9600 | Found a handheld (MD-UV380/UV390) on COM7. Still looking for the MD-9600. |
| An MD-9600 without the link (it answers `HELLO` with `-`, or not within a second) | Found the MD-9600, but its firmware cannot talk to this program. It needs KD7YCX Edition v1.2 or later. On the radio now: *commit*, built *date*. |
| Connected, radio on a DMR channel | Connected. The radio is on a DMR channel. APRS needs an FM channel. |
| Connected, no callsign in the radio | Connected on 144.390 MHz, but the radio has no callsign. Set one in Radio Setup or with the CPS. |
| Connected | Connected: KD7YCX-9 on 144.390 MHz. |

When several candidates give different answers in one round, the line shows the most telling: old firmware, then a port another program holds, then a port that does not answer, then a handheld. A handheld ranks lowest because it has said what it is, so a port that has not is the likelier MD-9600. "v1.2" is `Connection.FirmwareNeeded`; change it if the release that carries the link gets another number.

---

## 4. The link: KISS on the USB serial port

This section is the agreement between the firmware and anything on the PC. **Built as written here** (step 1): [aprsKiss.c](https://github.com/kkendall99/OpenGD77-MD9600-KD7YCX/blob/main/md9600/MD9600_firmware/application/source/functions/aprsKiss.c) on the radio, [companion/core/](../core/) on the PC. A change to one side changes this section and the other side.

### 4.1 Frames

A KISS frame is `C0`, a command byte, the data, `C0`.

- Inside a frame, a data byte `C0` is sent as `DB DC` and a data byte `DB` as `DB DD`.
- The command byte's high half is a port number, always 0 here. Its low half is the command.
- `C0 C0` is an empty frame and is passed over. A closing `C0` may also open the next frame.

| Command byte | Direction | Meaning here |
|---|---|---|
| `00` | Radio to PC | A packet the radio has just decoded: the raw AX.25 frame without its checksum |
| `00` | PC to radio | A packet to transmit, in the same form: two to ten addresses, a control byte, the rest. Sent as given |
| `02`, `03` | PC to radio | Persistence and slot time of a classic modem. **Used** (4.5) |
| `01`, `04`, `05` | PC to radio | Other timing settings. Accepted and ignored |
| `06` | Both | The companion's own messages (4.2). The standard leaves this command to each modem's maker |
| `FF` | PC to radio | "Leave KISS mode". Ignored |

The longest frame either way is 254 bytes, 511 once escaped. A longer frame from the PC is answered `TX no too long` without being kept.

### 4.2 The companion's own messages

Carried in command `06` frames as plain ASCII, so they can be read in any serial monitor. A word, then fields separated by single spaces.

| Message | Direction | Example | Purpose |
|---|---|---|---|
| `HELLO` | PC to radio | `HELLO v=1` | "I am the companion." Opens a session, or keeps it open, and asks for `INFO` (and, from link version 3, is answered with a `STAT` as well). The companion sends it every 10 seconds |
| `INFO` | Radio to PC | `INFO v=5 fw=1.1 call=KD7YCX ssid=9 path=WIDE1-1,WIDE2-1 freq=144390000 mode=FM bw=25 heard=41 good=37 lost=0 zone=0 ch=1 sq=10 lat=33.448400 lon=-112.074000 name=APRS` | Sent in answer to every `HELLO`, and again within a second when the frequency, the mode (FM or DMR), the width (25 or 12.5 kHz), the squelch, the channel's APRS configuration, the zone, the channel or its name changes. While the radio scans: within a quarter of a second, and at once when the scan starts, stops on a channel, moves on or ends |
| `TX` | Radio to PC | `TX ok`, `TX no chan. busy` | What became of the oldest packet the PC handed over |
| `ZONES` | PC to radio | `ZONES` | Asks for the radio's zones |
| `ZONE` | Radio to PC | `ZONE n=0 name=Local` | One zone, in the order of the radio's zone list, All Channels last. Then `ZONES done n=4` |
| `CHANNELS` | PC to radio | `CHANNELS zone=0` | Asks for the channels of one zone |
| `CHANNEL` | Radio to PC | `CHANNEL zone=0 n=1 ch=17 rx=144390000 tx=144390000 mode=FM bw=25 aprs=1 rxonly=0 name=APRS` | One channel, in the order the knob steps through them: `n` its place in the zone from 1, `ch` its number in the codeplug (1 to 1024), `aprs` whether it has an APRS configuration. Then `CHANNELS done zone=0 n=5`; an unknown zone gives `CHANNELS done zone=9 n=0` |
| `SELECT` | PC to radio | `SELECT zone=0 ch=17` | Puts the radio on that channel of that zone, as the zone list and the knob would. Answered `SELECT ok`, or `SELECT no` and a reason |
| `SCAN` | PC to radio | `SCAN start`, `SCAN stop`, `SCAN nuisance`, `SCAN continue` | Works the radio's own scan of the zone it is on (below). Answered `SCAN ok`, or `SCAN no` and a reason. Link version 4 |
| `MODE` | PC to radio | `MODE FMN` | Sets the mode of what the radio is on, a channel or the VFO: `FM` (25 kHz wide), `FMN` (12.5 kHz) or `DMR` (below). Answered `MODE ok`, or `MODE no` and a reason. Link version 5 |
| `POWER` | PC to radio | `POWER mw=5000` | Sets the radio's power to one of its nine settings, in milliwatts as `STAT` says them. Answered `POWER ok`, or `POWER no` and a reason. Link version 5 |
| `SQUELCH` | PC to radio | `SQUELCH sq=10` | Sets the squelch of what the radio is on, 1 to 21, on FM. Answered `SQUELCH ok`, or `SQUELCH no` and a reason. Link version 5 |
| `TUNE` | PC to radio | `TUNE freq=449545000 mode=FMN sq=10` | Puts the radio on its VFO at that frequency in Hz, in that mode; `sq` may be left out. Answered `TUNE ok`, or `TUNE no` and a reason. Link version 5 |
| `STAT` | Radio to PC | `STAT rx=1 tx=0 s=-97 pw=25000 scan=0` | The radio's two lights, its signal meter, its power setting and whether it is scanning, sent without being asked, up to ten times a second (below). Link version 3; `scan` from version 4 |
| `BYE` | PC to radio | `BYE` | "The companion is closing." Ends the session at once, so that the port is quiet before another program opens it. Not answered. Link version 3; older firmware passes it over and the session ends by itself after 35 seconds |

**One message at a time.** The radio keeps one of the PC's command `06` messages until its main loop has read it; another arriving meanwhile is dropped. The companion therefore sends its messages one by one, the next only when the last has been answered (or its answer has not come in 3 seconds, `AnswerTimeoutMs`; asked three times in all, then given up), and never two within 100 ms (`ControlGapMs`), `HELLO` included. A list is sent one line per pass of the main loop, after anything more urgent; if the PC stops collecting, the radio gives the list up and the companion asks again. **`BYE` is the one exception** (link version 3): it is kept even while another message waits unread, and acted on after that one, because a program that is closing does not say it twice.

`SELECT` reasons, after `SELECT no`: `menu open` (a screen other than the channel or VFO screen, the main menu, the zone list, Last Heard, the radio and firmware information, the signal meter, the quick menus, the manual or the APRS log is open: any other may hold work the person at the radio has not finished; the APRS log counts as open while a message is being typed on it), `typing` (link version 5: digits are half typed on the radio, a channel number on the channel screen or a frequency on the VFO screen; like a message half typed they are the work of the person at the radio, and Back takes them away), `transmitting`, `sending` (a packet from the PC is queued or going out: it would leave on the new channel), `no such zone`, `no such channel`, `bad request`. A scan is stopped, as a key on the radio would stop it: the channel's scan by the channel screen's own stop, one of the VFO's (dual watch and sweep among them) by the VFO screen's, which is what takes the VFO out of that mode (`kissRadioStopAnyScan()`). The radio's main loop saves the new zone and channel a little later, as after a turn of the knob; nothing is written to flash while the link waits. In VFO mode a `SELECT` puts the radio back on the channel screen. Like `INFO` and `TX`, the lists and `SELECT` are answered only during a `HELLO` session.

**`SCAN`: the radio's scan, worked from the PC** (link version 4, for the three keys on the companion's panel, 7.3). It is the scan the radio's own keys work, of the channels of the zone the radio is on, with the scan mode (hold, pause or stop) and the skip marks of the codeplug; nothing about it is kept by the link.

| Request | What the radio does | As on the radio |
|---|---|---|
| `SCAN start` | Starts the scan. `SCAN ok` also when it is scanning already. From a screen that may be left (the list under `SELECT`) the radio goes back to the channel screen first | Holding Up on the channel screen |
| `SCAN stop` | Ends the scan; the radio stays on the channel it is on. `SCAN ok` also when it is not scanning. One of the VFO's scans is ended the same way; its stop draws the VFO screen, so a screen in front of that one is left first, and if it may not be left the answer is `menu open` | Any other key |
| `SCAN nuisance` | The channel the scan has stopped on leaves the scan, and the scan goes on. The channel is back in it the next time a scan is started. With two channels left the scan ends on the other one, as on the radio | Right, while the scan is stopped on a channel |
| `SCAN continue` | The scan goes on, and the channel stays in it: it stops there again the next time round if the signal is still there | No key of its own: the radio's Up goes to the next channel of the zone whether or not it is in the scan |

`SCAN` reasons, after `SCAN no`: `transmitting`, `sending` (start only: a packet from the PC is queued or going out, and the scan would refuse it), `menu open` (as for `SELECT`; for stop only in the one case in the table), `VFO mode` (start, nuisance and continue: the PC works the scan of channels; a scan of the VFO can be seen and stopped), `too few channels` (the zone has fewer than two channels to scan), `not scanning`, `not stopped` (nuisance and continue: the scan is moving, there is no channel to leave out or go on from), `bad request`. Answered only during a `HELLO` session. While the radio scans, a packet from the PC is answered `TX no scanning`, as before.

**`MODE`, `POWER`, `SQUELCH` and `TUNE`: the radio set by hand from the PC** (link version 5, for the card on the companion's Channel page and the two flags on its panel, 7.3). Each does what keys of the radio's channel and VFO screens do: it changes the channel the radio works from, in memory, or a setting. **None of them writes the codeplug.** A channel changed this way is as the codeplug has it again when the radio next comes to it, as after the same change made with the radio's keys. Each request names what is wanted (`FMN`, 5000 mW), never a step ("the next one"), so that one asked twice does nothing the second time, and the companion may ask again when an answer is lost.

| Request | What the radio does | As on the radio |
|---|---|---|
| `MODE FM`, `MODE FMN`, `MODE DMR` | The channel in memory, or the VFO in use, becomes FM 25 kHz wide, FM 12.5 kHz wide or DMR. The channel or VFO screen then starts again, which sets the radio from the channel in memory, as it does after a menu. The voice says the mode | SK2 and star (FM or DMR), and the bandwidth row of the channel's details |
| `POWER mw=5000` | The power becomes that one of the nine settings (`pw` in `STAT`): the channel's own power when the channel has one, the radio's setting otherwise. The power notice shows on the radio's screen | SK2 and Left or Right, one setting a press |
| `SQUELCH sq=10` | The squelch of the channel in memory, or of the VFO, becomes that: 1 is open, each step 5%, 21 is 100%. The squelch notice shows | Left and Right on an FM channel, 5% a press |
| `TUNE freq=449545000 mode=FMN sq=10` | The VFO in use is set to that frequency for receiving and for transmitting (no shift), to that mode and, when `sq` is given and the mode is not DMR, to that squelch. Its tone, colour code and talk group stay as they are; a DMR colour code the radio was holding from the last frequency is let go, as after a frequency typed on the keypad. The radio goes to the VFO screen. A scan is stopped, as a key would stop it | The VFO screen's keypad |

Reasons, after `MODE no`, `POWER no`, `SQUELCH no` or `TUNE no`: `transmitting`; `menu open` (as for `SELECT`, and also when the screen under the menus is neither the channel nor the VFO screen); `typing` (as for `SELECT`); `monitoring` (the monitor button is held down: it holds the squelch open and puts back what it found when it is let go, over anything changed meanwhile); `scanning` (not for `TUNE`, which ends a scan: the channel a scan is on is gone the next moment); `sending` (`MODE` and `TUNE`: a packet from the PC is queued or going out, and would leave in the new mode or on the new frequency); `DMR` (`SQUELCH`: a DMR channel has none); `no DMR` (`MODE DMR` and a `TUNE` to DMR on a radio whose firmware was loaded for FM only: its receiver stays on FM whatever the channel says); `out of band` (`TUNE`: not within 127 to 178 MHz or 380 to 564 MHz, the radio's `RADIO_HARDWARE_FREQUENCY_BANDS`); `bad request` (a mode, a power setting or a squelch that does not exist, a frequency of nought). Answered only during a `HELLO` session. An `INFO` follows a `MODE`, `SQUELCH` or `TUNE` that was obeyed, at once; the new power is in the next `STAT`.

`INFO` fields:

| Field | Content |
|---|---|
| `v` | The link's version, 5 (`APRS_KISS_LINK_VERSION` in `aprsKiss.h`). Version 1 (firmware of the first hand-over) stops after `lost`, and has no `ZONES`, `CHANNELS` or `SELECT`. Version 2 (step 5) has those, and no `STAT` or `BYE`. Version 3 (companion 1.4) has no `SCAN`, no `scan` in `STAT` and no `bw`. Version 4 (companion 1.5) has no `MODE`, `POWER`, `SQUELCH` or `TUNE` and no `sq` |
| `fw` | `EDITION_VERSION` from the Makefile |
| `call` | The radio name up to its first space, at most six characters: the callsign the radio's own packets carry. Empty when none is set |
| `ssid`, `path` | From the channel's APRS configuration, as a message composed on the radio uses them (`aprsGetSender()` in `aprs.c`) |
| `freq` | The receive frequency in Hz |
| `mode` | `FM` or `DMR` |
| `bw` | The width of an FM channel in kHz, `25` or `12.5`, as the radio is set now (`trxGetBandwidthIs25kHz()`): the radio's own screen says FM for the first and FMN for the second, and so does the companion. Left out on DMR. In `CHANNEL` it is the width the codeplug gives the channel. Link version 4 |
| `heard`, `good` | The decoder's counters (2.3): transmissions heard and packets recovered |
| `lost` | Decoded packets dropped because the PC did not collect them |
| `zone`, `ch` | Where the radio is: the zone's number as in `ZONE`, the channel's number in the codeplug. `zone=-1 ch=0` in VFO mode |
| `sq` | The squelch in force on an FM channel or VFO, 1 to 21 (`SQUELCH`, above): the channel's own, or the band's default from the radio's Options when the channel has none. Left out on DMR. Link version 5 |
| `lat`, `lon` | The radio's location in degrees, south and west negative, as its Options hold it. Left out when it has none |
| `name` | The channel's name, `VFO A` or `VFO B` in VFO mode. Always last, because it may contain spaces |

`TX` reasons, after `TX no`: `FM only`, `scanning`, `RX only`, `out of band`, `radio busy` (from `aprsTxChecks()`, the checks the radio's own beacon uses), `chan. busy` (no clear channel within 30 seconds), `too long` (the frame does not fit the encoder, or is over 254 bytes), `bad frame` (not two to ten addresses and a control byte). There is no "no callsign" refusal: the frame carries its own sender.

**`STAT`: the lights and the meter** (link version 3, for the companion's panel, 7.3).

| Field | Content |
|---|---|
| `rx` | 1 while the radio's green light is on: the squelch is open |
| `tx` | 1 while its red light is on: the radio is transmitting, a packet of its own or of the PC's included |
| `s` | The signal strength in dBm, as the radio's own meter reads it (`trxGetRSSIdBm()`). The strongest reading since the last `STAT`, so that a packet half a second long shows at its full strength |
| `pw` | The power the radio is set to, in milliwatts: 100, 250, 500, 750, 1000, 5000, 10000, 25000 or 40000, and 0 for the `+W-` setting, whose power the radio does not know. **A setting, not a measurement: the radio has no way to measure what it puts out** |
| `scan` | 0 the radio is not scanning; 1 its scan is moving through the channels (a scan of the VFO, and the moment the scan looks at a channel before it decides, included); 2 the scan has stopped on a channel that has a signal, which is when `SCAN nuisance` and `SCAN continue` work. A scan started with the radio's own keys is reported the same. Link version 4. A reader takes a number it does not know for 1 |

A reader passes over fields it does not know, so that more can be added. The radio looks at its lights and its meter every 25 ms (`kissStatSample()`, `kissRadioMeter()`) and sends:

| When | How soon |
|---|---|
| After every `HELLO` | At once, behind the `INFO`. Every one, not only the first: a program that lost the cable and found it again inside one session shows nothing until it is told |
| A light, the power setting or the scan's state has changed | At once, but never within 50 ms of the last `STAT`: a chattering squelch gives 20 a second at most. When it is the scan's state, the `INFO` for the channel goes first, so that a program told "stopped" already knows where |
| Only the meter has moved | Within 100 ms: 10 a second at most. The last reading is compared as well as the strongest, so that a signal that has gone is not held |
| Nothing has changed | Once a second, so that a `STAT` the PC missed is put right |
| A packet is going out | Only a change of light or power. Nothing else moves then |
| A request from the CPS in the last second | None (`KISS_STAT_CPS_QUIET_MS`), so that the CPS's answer never finds the port busy. The CPS announcing itself ends the session anyway (4.3). A `HELLO` ends this quiet: the companion's own radio-information read, just before its `HELLO`, is such a request, and held the first `STAT` back a second |

A `STAT` waits its turn like everything else the radio sends: one thing per pass of the main loop, after a `TX` or `SELECT` answer, `INFO` and a decoded packet, before the next line of a list. If the PC does not collect it within 100 ms it is dropped, and the next one says how things stand.

**The radio sends `INFO`, `TX` and `STAT` only during a `HELLO` session.** Other APRS programs get packets and nothing else.

### 4.3 When the link is on

| Way | For | Ends |
|---|---|---|
| A `HELLO` in the last 35 seconds | The companion. Its user never touches a menu | 35 seconds after the last `HELLO`, or at once on `BYE` or when the CPS announces itself |
| The radio setting **USB KISS** is On (APRS Options, last row) | Other APRS programs, which cannot say `HELLO` | Paused while the CPS works (below) |

It is off in hotspot mode, whatever the rest.

**The CPS.** The CPS announces itself with `C` 0 or `C` 254, the points at which the firmware already stops the GPS's NMEA output for it. That ends a `HELLO` session and pauses the setting's link. The pause ends at the CPS's `C` 7, at a `HELLO`, or 10 seconds after the CPS's last request, whichever comes first: when the CPS sends `C` 7 has not been checked (section 11), so the pause does not depend on it.

While the link is on, GPS lines are not sent to the PC (`gps.c`).

### 4.4 Sharing the port with the CPS and the hotspot

`CDC_Receive_FS()` decides who gets each USB packet, in this order:

1. Hotspot mode is active: existing code, unchanged.
2. A CPS request is part-way in (`s_receivingBufferOffset` is not 0): existing code.
3. `aprsKissUsbReceive()` takes the packet if a KISS frame is part-way in, or if the packet starts with `C0`.
4. Otherwise: existing code.

A KISS frame left unfinished for a second is thrown away by the main loop, so that a broken frame cannot swallow the CPS's next request. A sender must begin each frame with `C0`; the companion does.

`CDC_Transmit_FS()` now answers `USBD_FAIL` instead of crashing when the USB class data is not there yet.

### 4.5 Sending a packet from the PC

- **One at a time.** Frames wait in a 512-byte queue on the radio. The companion hands over one and waits for its `TX` answer before the next.
- **The clear-channel wait does not stop the main loop.** While the squelch is open, or the radio is transmitting or busy with a call, the frame waits. When the channel is clear the radio plays the KISS slot game: in each slot (100 ms unless the PC set another) it transmits with probability 64 in 256 (persistence 63 unless set), else waits for the next slot. After 30 seconds without a clear channel: `TX no chan. busy`. The channel is checked once more just before keying.
- **A frame that does not fit the encoder is refused, never cut short.** `enqueueBit()` now raises a flag when it drops a bit; the frame is encoded before the radio keys, and a flagged frame is answered `TX no too long` without keying. The radio's own beacon and messages are refused the same way.
- No beep while a packet goes out, as for any APRS transmission.
- The radio answers `TX ok` when the transmission has finished.

### 4.6 What the radio shows

- **APRS Options, last row: `USB KISS:On` / `Off`.** Off by default. Only needed for other APRS programs; the companion works with it Off.
- **The APRS diagnostics page, fourth line: `Tone x% USB st n`**, where `st` is the link's state and `n` counts packets sent to the PC (the last three digits). States: `off`, `on` (by the setting), `PC` (a `HELLO` session), `CPS` (paused for the CPS), `HS` (hotspot mode). This replaced the count of flags.

---

## 5. Step 1: the firmware

**Built, 5 December 2026.** Passes the PC test and builds for all four revisions with no warnings.

| Work | Where |
|---|---|
| KISS both ways, the queue of frames from the PC, the packet held for the PC, `HELLO` / `INFO` / `TX`, the link's state, the clear-channel wait and slot game, the CPS pause | New [functions/aprsKiss.c](https://github.com/kkendall99/OpenGD77-MD9600-KD7YCX/blob/main/md9600/MD9600_firmware/application/source/functions/aprsKiss.c) and `.h`. No USB-stack types; out through `usbComSendBuf` and `CDC_Transmit_FS()` |
| Routing USB packets (4.4) | `CDC_Receive_FS()` in `usbd_cdc_if.c`: one `else if`. Interrupt context: it copies bytes and sets flags only |
| Offering each decoded packet | `aprsDecodeTick()` in `aprsDecode.c`: one call after `aprsPublish()` |
| Transmitting a raw frame | `aprs.c`: `aprsSendInfoField()` split into `aprsTxChecks()`, `aprsRadioIsBusy()`, `aprsChannelIsBusy()`, `aprsSendCheck()`, the encoder's begin and end (with the new overflow flag) and `aprsKeyAndStart()`. New `aprsSendRawFrame()` and `aprsGetSender()` use them |
| The tick | `aprsKissTick()` in `applicationMain.c`, right after `aprsDecodeTick()` |
| The CPS pause | `usb_com.c`: `C` 0 and 254, `C` 7, and every CPS request (4.3) |
| GPS lines held off | `gps.c` |
| The setting | Row **USB KISS** last in `menuAPRSOptions.c`, stored in `BIT_USB_KISS` (was `BIT_UNUSED_1`) of `bitfieldOptions` |
| The diagnostics line | `aprsDrawDiag()` in `menuAPRSLog.c` (4.6) |

**Zones and channels, built for step 5:** [functions/aprsKissRadio.c](https://github.com/kkendall99/OpenGD77-MD9600-KD7YCX/blob/main/md9600/MD9600_firmware/application/source/functions/aprsKissRadio.c) and `.h` hold everything the link needs from the rest of the radio: the zone and channel lists (modelled on `menuZoneList.c`), where the radio is, its location, and changing channel (modelled on the zone list and on `uiChannelMode.c`). `SELECT` is acted on in the main loop, never in the USB interrupt; it changes screen only with `menuSystemPopAllAndDisplaySpecificRootMenu()`, as the hotspot's start from `usb_com.c` does. `aprsLogIsComposing()` in `menuAPRSLog.c` says whether a message is being typed. `aprsKissRadio.c` is not in the PC test, which has a stand-in codeplug in its place (`test_aprs.c`), so the codeplug calls and the change of screen are checked on the radio only (section 11). With it, on V5: **71,268 bytes of code space and 6,756 bytes of main RAM free.**

**Memory, measured on V5 at the first hand-over:** 73,636 bytes of code space free (5,072 used: 3,400 by the link, 1,672 by its manual topic) and 6,804 bytes of main RAM free (960 used: the 512-byte queue, the 254-byte held packet, the 48-byte message buffer and the state). Above the 4 KB floor of dev-instructions 3.3; stack use is still unmeasured. The `.bin` is 769,804 bytes as always.

**PC test,** section 12 of `make hosttest` ([test_aprs.c](https://github.com/kkendall99/OpenGD77-MD9600-KD7YCX/blob/main/md9600/hosttest/test_aprs.c)). The real `usbd_cdc_if.c` and `usb_com.c` run on a stand-in USB stack (`hosttest/stubs/usbd_cdc.h`, `stubs/usb/usb_com.h`). It covers: the link off; the radio-information read; `HELLO` and `INFO`; escapes; a frame from the PC on the air byte for byte, whole and one byte per USB packet; CPS requests before and after frames; a stale frame; every refusal; a busy channel giving up at 30 seconds without stalling the main loop; the channel clearing; a transmission waited out; `INFO` on a change of frequency; the PC not reading; the CPS pause and the end of a session; the `HELLO` timeout; the setting with `C` 254, `C` 7 and the quiet time; hotspot mode. Fault injection showed these checks fail without their fixes: routing of a frame's later packets, the encoder's overflow flag, the stale-frame reset, the CPS pause, the 100 ms USB patience.

**The lights and the meter, built 6 December 2026 for version 1.4 of the companion:** `STAT` and `BYE` (4.2) in `aprsKiss.c`; `kissRadioMeter()` in `aprsKissRadio.c` reads the two lights (`LedRead()`), the meter (`trxGetRSSIdBm()`) and the power level (`trxGetPowerLevel()`, with the table of `POWER_LEVELS` in `uiGlobals.c` in milliwatts). Nothing on the radio's own screen changed. With it, on V5: **70,460 bytes of code space and 6,724 bytes of main RAM free** (808 and 32 used).

Section 13 of the PC test covers step 5: the zones and channels listed, All Channels among them; an empty zone and one that does not exist; a packet heard part-way through a list; a list given up when the PC stops collecting; `SELECT` accepted and every refusal; the knob moving the radio and `INFO` following; VFO mode. Fault injection showed its checks fail without their fixes.

Section 14 covers the lights and the meter: no `STAT` without a `HELLO`, nor with the USB KISS setting alone; `INFO` then `STAT` when a session begins; one a second when nothing changes; the squelch opening told within 100 ms; a moving meter giving 20 in 2 seconds; a signal that has gone told within 300 ms; a 40 ms burst kept at its full strength; a chattering squelch held to 20 a second; every power setting, `+W-` as 0; the microphone's button; a long packet from the PC lighting the red light once, with one `STAT` while its bits go out; twelve lists read with the squelch flapping, every list whole and a `STAT` among the lines of each; the PC not reading; no `STAT` for 900 ms after a CPS request; `BYE` ending the session, nothing sent after it and a waiting frame not transmitted; `HELLO` straight after `BYE`; a `BYE` in the same USB packet as a `HELLO` not yet read, and a message that only begins with `BYE` in its place; the radio-information read and then `HELLO`, the lights told within 150 ms; a `HELLO` inside a session answered with the lights; the CPS's `C` 254. Fault injection, fourteen rules taken out one at a time, showed a check fail for each; four of the checks as first written could not fail and were written again.

**The scan and the channel's width, built 6 December 2026 for version 1.5 of the companion** (link version 4): `SCAN`, `scan` in `STAT` and `bw` in `INFO` and `CHANNEL` (4.2) in `aprsKiss.c`; `kissRadioScan()`, `kissRadioScanState()` and `kissRadioWide()` in `aprsKissRadio.c`. The scan itself is the radio's own: `uiChannelMode.c` now offers `uiChannelModeScanStart()`, `uiChannelModeScanStop()` and `uiChannelModeScanMoveOn(nuisance)`, and its Right key (nuisance delete) calls the last of these, so that the key and the PC do the same thing by the same lines. "Continue" is that same move with nothing added to the nuisance list. `SCAN` is acted on in the main loop, like `SELECT`, and leaves a screen only where `SELECT` may. While the radio scans, `INFO` is compared every 250 ms (`KISS_INFO_SCAN_MS`) in place of every second, and at once when the scan's state changes. Nothing on the radio's own screen changed. With it, on V5: **69,164 bytes of code space and 6,716 bytes of main RAM free** (1,296 and 8 used: 872 by the code, 424 by its lines in the manual).

Section 15 of the PC test covers it: `SCAN` without a `HELLO` neither answered nor obeyed; `bw` in `INFO` for a wide and a narrow channel, a change of width alone told, none on DMR; `bw` in the channel list; the scan started, and started again while it runs; seven to nine `INFO`s in two seconds while it moves; a stop on a signal told with the `INFO` for that channel first and `STAT scan=2` within 60 ms; no `INFO` while it stays there; nuisance, and the channel passed over from then on; continue, and the channel still in the scan; a packet from the PC refused `TX no scanning`; stop; every refusal, `sending` with a packet waiting among them; a scan started with the radio's own key told; `SELECT` ending a scan; one of the VFO's scans shown and stopped, and neither started nor moved on; `BYE` leaving the scan running. Fault injection, fourteen rules taken out one at a time (the quarter-second pace, the `INFO` at once on a change, the `sending` refusal, the scan among the things `STAT` tells at once, a change of width alone, no `bw` on DMR, the two widths swapped in `INFO` and in the list, the word the answer begins with, each request taken for another, `scan` always 0, the scan's last state not remembered), showed a check fail for each.

**The radio set by hand, built 6 December 2026 for version 1.6 of the companion** (link version 5): `MODE`, `POWER`, `SQUELCH` and `TUNE`, and `sq` in `INFO` (4.2), in `aprsKiss.c`; `kissRadioSetMode()`, `kissRadioSetPower()`, `kissRadioSetSquelch()`, `kissRadioTune()` and `kissRadioSquelch()` in `aprsKissRadio.c`. No screen of the radio was changed for it. Both of the radio's root screens, the channel's and the VFO's, set the radio from the channel in memory when they start, as they do each time a menu is left: so a change of mode is made in that channel and the screen is started again (`kissRadioShow()`), and a frequency is put in the VFO and the VFO screen started, which also marks the VFO to be saved with the settings as a frequency typed on the radio does. The power and the squelch are set as `increasePowerLevel()` in `uiUtilities.c` and the Left and Right keys set them, with the radio's own notice on the screen. One check comes before all four (`kissRadioChangeRefused()`): not while transmitting, not from a screen that may not be left, not while digits are half typed on the radio (`kissRadioTyping()`; `uiChannelMode.c` has `uiChannelModeIsEnteringNumber()` for it), not with the monitor button held, and, but for `TUNE`, not during a scan. With it, on V5: **67,212 bytes of code space and 6,716 bytes of main RAM free** (1,952 of code used and no RAM: about 1,600 by the code, about 350 by its line in the manual).

Section 16 of the PC test covers it: none of the four obeyed or answered without a `HELLO`; `sq` in `INFO` on FM, a change of squelch alone told, none on DMR; each mode set and told, the same mode asked twice, a word that is no mode; every power setting, one that does not exist, and the new power in `STAT`; the squelch at both ends and outside them, and refused on DMR; a squelch changed at the radio told within a second, and not told twice; a frequency tuned with and without a squelch, into DMR, out of band, and during a scan (which it ends); the mode and the squelch set on the VFO; every refusal: a menu open, digits half typed on the radio (`SELECT` too), the monitor button, a scan, a transmission, DMR asked of a radio that has none, and for `MODE` and `TUNE` a packet from the PC waiting, while `POWER` and `SQUELCH` are obeyed and the packet still goes out; nothing obeyed after `BYE`. Fault injection, seven rules of `aprsKiss.c` taken out one at a time, showed a check fail for each.

Not covered by the PC test: GPS lines held off (`gps.c` is not in it), and `aprsKissRadio.c` (above), `kissRadioMeter()`, `kissRadioScan()`, the three scan functions of `uiChannelMode.c` and the four functions that set the radio included: the test has a stand-in for them, whose scan goes to the zone's next channel every 60 ms and stops where it is told a signal is, and whose mode, power, squelch and VFO are four variables.

---

## 6. Step 2: a simulated radio on this PC

**Built, 5 December 2026.** `make radiosim` in `md9600/` builds `hosttest/build/radiosim` from the same firmware files and stand-in hardware as `make hosttest`: [radiosim.c](https://github.com/kkendall99/OpenGD77-MD9600-KD7YCX/blob/main/md9600/hosttest/radiosim.c) is included by `test_aprs.c` in place of its `main()` when compiled with `-DRADIOSIM`.

It talks over standard input and output in messages of a type byte, a two-byte length (low first) and the data. Each command is answered, when done, with `K` and the radio's clock in milliseconds.

| To radiosim | Meaning |
|---|---|
| `W` bytes | The PC writes these to the serial port. They reach the radio cut into 64-byte USB packets |
| `T` ms | The radio's main loop runs this many milliseconds |
| `A` text | Another station transmits `FROM>TO,DIGI:info` (one digipeater at most). It goes through generated audio into the real decoder, about a second and a half during which the channel is busy |
| `S` key=value | `busy=0/1`, `mode=FM/DMR`, `call=`, `reading=0/1` (whether the PC collects what the radio sends), `kiss=0/1` (the setting), `freq=` in Hz, `rxonly=0/1`, `menu=0/1` (a screen with unfinished work is open, so `SELECT` is refused), `vfo=0/1`, `knob=zone,channel` (the radio's own knob moves it there), `loc=lat,lon` in degrees (`loc=` for none), `rssi=` the meter's reading in dBm, `power=` the power setting in milliwatts, `ptt=0/1` (the microphone's button: the red light), `signal=channel` (that channel has a signal on it and a scan stops there; 0 for none), `scankey=0/1` (a scan started or ended with the radio's own keys), `vfoscan=0/1/2` (one of the VFO's scans: none, moving, stopped), `wide=0/1` (the width set on the radio: 12.5 or 25 kHz), `squelch=1..21` (the squelch set with the radio's keys), `monitor=0/1` (the monitor button held down), `typing=0/1` (digits half typed on the radio), `nodmr=0/1` (a radio whose firmware was loaded for FM only) |
| `Q` | The end |

| From radiosim | Meaning |
|---|---|
| `R` bytes | What the radio sent over USB |
| `O` frame | A frame the radio transmitted, decoded from the tone of every bit (NRZI, bit stuffing, checksum checked and taken off) |
| `E` text | Something went wrong inside the radio |
| `K` ms | Done; the clock |

The companion's tests talk to the firmware's own code through it, so the two halves cannot drift apart unnoticed.

---

## 7. Step 3: the Windows program

### 7.1 Toolchain

- **C#, built for .NET Framework 4.8.** That runtime is part of Windows 10 from version 1903 on, and of Windows 11, so there is nothing for the user to install. Windows 7 and 8.1 would need it installed.
- **Built on this Linux machine** with the `dotnet` SDK already installed here (7.0.410). *Checked:* a Windows Forms program that uses `SerialPort` and the registry built here with no errors, as a 5 KB `.exe`. The first build downloads Microsoft's reference assemblies from NuGet.
- **The program itself cannot be run here**: it needs Windows. Since version 1.2 its window can be *seen* here all the same, with a pretend radio behind it, through the preview (7.6). What Windows itself draws and does stays for the user to see (7.4).

```
cd companion/test && dotnet run -c Release     # the tests; builds radiosim first. Must end with: ALL PASSED (0 failures)
cd companion/app && dotnet build -c Release    # the program: bin/Release/net48/OpenGD77-Companion.exe, about 350 KB
cd companion/preview && ./run.sh               # a picture of every page, in companion/preview/shots (7.6)
```

Both project files treat warnings as errors. The program's project writes no `.exe.config` beside the `.exe` (`GenerateSupportedRuntime` off), so the `.exe` is the whole program. The `core` code is compiled for .NET 7 by the tests and for .NET Framework 4.8 by the program, so it must stay within what 4.8 has: no records, no `init`, no `string.Contains(string, StringComparison)`, no `GetValueOrDefault` or `TryAdd`, no ranges. The program's build is the check.

### 7.2 Layout

| Folder | Contents | Runs here? |
|---|---|---|
| [companion/core/](../core/) | Everything that is not a window, with no Windows types. `Kiss.cs` framing; `Ax25.cs` addresses and frames; `Aprs.cs` messages, acknowledgements and a word for each kind of packet; `Position.cs` positions (plain, compressed, Mic-E, objects, items, raw GPS), weather, distance and direction; `Radio.cs` the radio-information answer, `INFO`, `ZONE`, `CHANNEL` and `STAT` (`RadioMeter`, with the radio's S scale); `MeterMotion.cs` how the panel's bars, marker and figure move (7.3, version 1.4); `Ports.cs` what the core needs from the machine (clock, port list, port) and the "opengd77" rule; `Connection.cs` the connect sequence of section 3, the link, and the radio's one-at-a-time questions; `HeardList.cs` the Heard list, every packet kept, and the file of packets; `Messages.cs` conversations, acknowledgements, sending again, and `messages.txt`; `Settings.cs` `settings.ini`; `Csv.cs` the CSV files | Yes |
| [companion/app/](../app/) | The window, one file per page (`MainForm.cs` the frame and Details; `MainForm.Heard.cs`, `.Messages.cs`, `.Packets.cs`, `.Channel.cs`, `.Settings.cs`), a station's window (`StationForm.cs`), the link's thread (`LinkWorker.cs`), the ports (`WindowsPorts.cs`), the few direct Windows calls (`NativeMethods.cs`: taskbar flash, dark title bar, the grey words in an empty box). The look (7.5): `Theme.cs` colours, fonts and text; `Icons.cs` the small pictures; `Controls.cs` buttons, boxes, switches, cards, scroll bar; `DataList.cs` the lists; `ChatView.cs` a conversation; `HeaderBar.cs` the dark band with the pages' tabs; `RadioDisplay.cs` the radio's panel in the band (7.3, version 1.4), with its letters in `LcdFont.cs`, which `lcd/make_font.py` makes from the firmware's own 6 by 8 font; `Parts.cs` notices, figures, a station's picture. `app.ico` is made by `icon/make_icon.py`. Compiles the `core` sources into itself, so the result is **one `.exe`** | Builds here, runs only on Windows |
| [companion/preview/](../preview/) | The same window with a pretend radio behind it, run under Mono to save a picture of every page (7.6). Never published | Yes, with Docker |
| [companion/test/](../test/) | A console program for .NET 7: unit checks of the core (`Program.cs`, `PositionTests.cs`, `CompanionTests.cs`), the connect sequence against ports that are not the radio (`FakePorts.cs`), then whole conversations with the firmware through `radiosim` (`RadioSim.cs`) | Yes |

Rules:

- **One file, no installer.** The user downloads one `.exe` and double-clicks it. A second copy started by mistake says the first is running and closes.
- **No port setting, anywhere** (section 3).
- The window is written in code, without the Visual Studio designer and its `.resx` files, and since 1.2 drawn by its own controls (7.5), with no library added: still one `.exe`.
- Files go under `%APPDATA%\\OpenGD77-Companion\\` (up to 1.6, `APRS-Companion`: the first start of 1.7 renames that folder, `core/DataFolder.cs`, and goes on with the old one if it cannot): `heard.log`, every packet received (time, the frame in hex, the packet as text; the older half goes past 4 MB), read back at start to fill Heard and Packets; `messages.txt`, the conversations (the last 2,000 messages); `settings.ini`, the Settings page; `problems.log`, anything unexpected. The Settings page has a button that opens the folder.
- Large plain text, and no radio jargon where an ordinary word will do. See dev-instructions section 9 on who downloads this.

**The serial port is opened with the Windows calls themselves** (`CreateFile`, `ReadFile`, `WriteFile`), not with .NET's `SerialPort`, because of trap 9: with one thread reading and writing a plain handle, a vanished device is an error from a call, never an exception on a thread of `SerialPort`'s own. Reads return at once with what has arrived. Device names come from WMI (`Win32_PnPEntity`), looked up only when the set of ports changes; the registry's `Enum` tree if WMI fails. The link runs on its own thread every 20 ms, so a slow lookup never holds up the window.

**The connect sequence**, `Connection.cs`: every 2 seconds while not connected, the candidates in turn: the radio-information read with 500 ms for the answer (looked for in the raw bytes, which also pass through the KISS reader so that a packet cut in two by the answer is not misread); then `HELLO` with 1 second for `INFO`. Connected, `HELLO` every 10 seconds; lost on a failed read or write, the port leaving the list (checked every 2 seconds), or 25 seconds without `INFO`. Frames to send go one at a time; one without a `TX` answer in 45 seconds is given up. Frames waiting when the link is lost are answered "link lost". A frame still waiting its turn can be taken back (`Withdraw`, since 1.3) and is answered "withdrawn"; one already written to the radio cannot, because the link has no message that tells the radio to drop a frame. What the radio says in the same read as its first `INFO` is kept (its first `STAT` comes right behind). Closing says `BYE` (since 1.4), so that the radio stops sending at once and not 35 seconds later.

### 7.3 What the program does

**First hand-over (version 1.0), confirmed working on the user's radio, 5 December 2026:**

| Area | Content |
|---|---|
| Status line | Section 3.2, in large type: green when connected, amber for a problem, blue-grey while looking. Connected, it names the channel: "Connected: KD7YCX-7 on APRS, 144.390 MHz." |
| Heard | One row per station, newest first. A message for this station's exact callsign and SSID is in bold on yellow. Filled from `heard.log` at start |
| Details | Each step of finding the radio: every serial port with its device name and why it was tried or passed over, what each candidate answered, the device IDs; then every packet as received, link losses and refusals. Above it the port, the radio's firmware, callsign, channel, path and counters. A **Copy everything** button puts it all on the clipboard, to paste into an e-mail |

**Built for the second hand-over (version 1.1), step 5.** The user asked for "quite a few more options including export to CSV" and to change the radio's channel from the program, and chose these:

| Area | Content |
|---|---|
| Readable positions | Every position format decoded (`Position.cs`): plain, compressed, Mic-E (whose packets were unreadable in 1.0), objects, items, raw GPS sentences, weather, third-party packets. Distance and compass direction from this station: the radio's location from `INFO`, or one typed on the Settings page |
| Heard | Columns: station, how long ago, what it sent, distance, direction, through which digipeater, what it said. A click on a heading sorts by it (again: the other way). A search box. Stations not heard for a chosen time are left out (Settings). "Message for you" is worked out again when the radio's callsign becomes known, so it marks messages read back from `heard.log` too. The list holds still while the pointer is on it and has moved in the last 5 seconds, so that a new packet cannot move another station under a double-click; it catches up when the pointer leaves or rests (a pointer left lying on the list must not stop it for good). Escape empties the search box. Right-click: everything it sent, send it a message, copy its callsign. **Save as CSV** |
| A station's window | A double-click on a station (Heard or Packets): where it last was, distance, direction, speed, heading and height, and every packet of it kept, newest first. Send it a message; save its packets as CSV. One window per station, kept up to date |
| Messages | Conversations on the left, newest first, with a count of new ones; the one picked on the right with time, who, the message and what became of it (waiting, sent n times, delivered, refused, not delivered and why). A "To" box and a message box of 67 characters with the count left; Enter sends. The tab says "Messages (2 new)". A message for this station plays a sound and flashes the taskbar button when the window is not in front (each can be turned off). **Save all as CSV** |
| Packets | Every packet kept (the newest 20,000), newest first: time, from, through, kind, where, what it said (a message: "To W7ABC: …"); a search box; a double-click opens the station's window. Holds still under the pointer, as Heard does. **Save as CSV** of the rows shown |
| Channel | What the radio is on now; its zones on the left, the channels of the one picked on the right (name, frequency, offset, FM or DMR, APRS configured, receive only), the current one marked "on now". **Switch the radio to this channel**, or a double-click; a DMR channel asks first, because APRS needs FM. Each refusal in words with what to do: "The radio has a menu open. Press Back on the radio until it shows the channel, then try again." The lists are read once per connection and on **Read the list again**. Older firmware: a note that this needs v1.2 or later |
| Settings | Miles or kilometres; leave out stations not heard for never to a week; sound and taskbar flash on a message; this station's place when the radio has none; the data folder, with a button to open it. Saved as soon as changed |
| CSV files | For Excel: UTF-8 with its mark, local times as Excel reads them, numbers without units, the unit in the heading. Heard and Packets save the rows the list shows (search and age filter applied), and the "Saved" box says how many. The packets file's "Destination" column is the AX.25 one (`APRS`, `APOG77`); whom a message is for is in its Details. A cell from the air that starts with `=`, `+`, `-` or `@` gets an apostrophe in front, so a spreadsheet never takes it for a formula |

Message rules, as built (`Messages.cs`):

- A message is `:ADDRESSEE:text{id`, the addressee padded to nine characters. Its acknowledgement is `:SENDER   :ackid`.
- A message is for this station only if it is addressed to exactly its callsign and SSID. **Every copy is acknowledged** (the sender may have missed the last acknowledgement), and shown once: the same id from the same station within an hour is a copy; without an id, the same text. An acknowledgement is never acknowledged. Acknowledgements go at the front of the radio's queue.
- A message sent from here goes on the air, then again after 30 seconds, 1, 2 and 4 minutes without an acknowledgement: **5 times in all**; a minute after the fifth it is "Not delivered". A `rej` marks it refused.
- If the radio will not send it (`TX no` and a reason), it is tried again after 20 seconds; after 3 refusals in a row it is given up, with the radio's reason in words. While the radio is not connected it waits.
- **Ids start with a letter:** A01 to Z99, then round again, kept in `settings.ini` so that a restart does not reuse one. The radio numbers its own 1 to 99, so the two never collide.
- The last 2,000 messages are kept in `messages.txt`. One still waiting or unanswered when the program closed comes back as "Not delivered: the program was closed before an answer came", and is not sent again.
- **A message still going out can be stopped** (`Messenger.Stop`, since 1.3): it is then "Not delivered: stopped after 2 tries", or "stopped before it was sent", and is never handed to the radio again. Its copy still waiting its turn for the radio is taken back. A copy the radio already holds (it may be waiting up to 30 seconds for a clear channel) still goes out, once, and is counted when the radio says so; until the radio has answered, the message says "stopped after 1 try; the radio may still send the copy it has", and goes on saying it if the answer never comes (link lost, program closed). An acknowledgement that comes after the stop still marks it delivered.
- **An acknowledged message's waiting copy is taken back too** (since 1.3): when the acknowledgement arrives while the next copy is still waiting its turn for the radio, that copy no longer goes out.
- **A conversation can be deleted** (`Messenger.Remove`, since 1.3): every message to and from that station leaves the Messages page and `messages.txt`; one still going out is stopped as above. A message that arrives from that station while the question is open was not asked about: it stays, new, and the conversation with it. What was received stays remembered as seen for its hour, so a copy heard again is acknowledged and not shown as new. A new message from that station starts the conversation again. Nothing is taken out of `heard.log`: the packets stay on the Packets page.

**Version 1.2: the look.** The user's words on 1.1: it "looks like it was made in 1994", with "no real energy behind it"; it works. So 1.2 changes how the window looks and nothing about what it does: the same six pages, every button and right-click where it was, the same files. Section 7.5 describes the look. Small things that changed with it:

| Area | Change |
|---|---|
| Status line | Now a dark band across the top: CONNECTED, NEEDS ATTENTION or NOT CONNECTED over the callsign and channel (or the sentence of section 3.2), a mark that beats on every packet, and the packets heard in each of the last 30 minutes. The pages' tabs are in the band; Ctrl+Tab and Ctrl+1 to 6 change page |
| Heard, Packets | A small picture of what each station is (car, house, weather, digipeater…, from its APRS symbol), what it sent as a coloured tag, direction as an arrow with the compass word. A station just heard is lit green for a moment. Times show the day only when it is not today |
| Messages | The conversation is shown as bubbles, this station's on the right; what became of each message under it; a new one for this station in amber |
| Channel | The channel the radio is on is marked "on now" in green; the result of a switch is said beside the buttons, green for done and amber for refused |
| Settings | Switches and a two-way button in place of tick boxes and radio buttons; in two columns when the window is wide |
| A station's window | The figures (last heard, position, distance, speed…) each under its name, in place of a paragraph |
| Small screens | The window is never made larger than the screen; in a short window the band is lower and the Channel page leaves out its large line |
| The program's picture | Its own icon, in the `.exe`, the taskbar and the window's corner |

**Version 1.3: stopping a message, deleting a conversation.** The user, on running 1.2 with a test message that went out five times unanswered: "We need to make a means of removing chat members on the left and we need a way to optionally cancel multiple tries to send a message."

| Area | Change |
|---|---|
| A message still going out | A **Stop trying** button under it, for as long as it is waiting or sent and unanswered. Also in the message's right-click menu ("Stop trying to send it"). No question is asked: the message stays in the conversation as not delivered, and can be written again |
| A conversation | **Delete conversation** at the right of the line over it (one word, "Delete", in a narrow window); "Delete this conversation..." on a right-click of its row on the left; the Delete key in the list. It asks first, saying how many messages go and that they cannot be brought back, with No as the answer Enter gives. A conversation with nothing said yet goes without the question |
| Details | A line for each: "Message A02 to N7GHI-7 stopped by you", "Conversation with N7GHI-7 deleted: 2 messages", and "Taken back before it was sent" when a frame left the queue |

How it is built: the button under a message is a real `FlatButton` inside `ChatView`, kept for as long as its message has one and moved as the conversation scrolls, so that a click is Windows' own and Tab reaches it. `DataList` has a `RowDelete` event for the Delete key. Nothing changed on the link or in the firmware. Not built with it, because not asked for: deleting one message, sending a stopped message again with one press, a setting for the number of tries.

**Version 1.4: the radio's panel.** The user, on 1.3: the channel and frequency "barely stand out" in all that room; "lets do something fun, lets use that area and design a LCD display for the radio details, maybe we have a green light for reception and a red light for when we are transmitting", "a real RSSI bar", and "when we transmit, it would actually be useful if we could display the output wattage."

| Area | Content |
|---|---|
| The panel | In the band, after the callsign: a dark faceplate with a backlit green LCD, drawn (`RadioDisplay.cs`). The channel's name in the radio's own dot-matrix letters; the frequency in seven-segment figures, kilohertz large and the last two digits small, with the unlit segments faintly showing as on a real display; FM or DMR and the power setting as two small flags |
| The lights | **RX**, green, lit while the radio's squelch is open. **TX**, red, lit while it transmits: the microphone's button, the radio's own beacon, a message sent from the program |
| Receiving | The signal in dBm at the right, and under it a bar of 30 pieces with the S number at its end ("S7", "S9+20"). The scale is the radio's own: S0 at -129 dBm, 4 dB to an S unit, S9 at -93, then to S9+60. 18 pieces reach S9, 12 taller ones the 60 dB over it. The bar rises at once and falls at 34 pieces a second; a marker stays at the highest piece for 0.9 seconds, so that a short packet can be read after it has gone |
| Transmitting | The figure at the right becomes the power, "25 W" or "750 mW", the bar's letter becomes PO and the bar shows the power. **It is the power the radio is set to, not a measurement**: the radio cannot measure its output (4.2). With the `+W-` setting, whose power the radio does not know, the panel says +W- in place of a figure and the bar stays empty |
| A narrow or short window | The panel is lower in a short window. When the window is too narrow for the panel and the packets of the last 30 minutes, those go; narrower still, the channel and frequency are written as before 1.4 |
| Older firmware | The panel shows the channel and frequency; the lights stay dark, and where the meter would be the glass says "Lights and meter need newer firmware". The pointer resting on the panel names the version |
| The pointer on the panel | A tip that says what the lights, the meter and the power figure are, and that the power is the setting |

How it is built: `RadioDisplay` is not a control but a part of `HeaderBar`, which gives it its place (`PlaceRadio`) and paints only the panel's rectangle when only the panel has changed. How the bars rise and fall, the marker's wait and the figure's pace are in the core (`MeterMotion.cs`), apart from the drawing, so that they are tested (7.4). The window asks the link's copy of the radio's state 25 times a second (`OnLights` in `MainForm.cs`) and the band's 33 ms beat runs only while a bar is moving or the mark is, so that nothing is drawn when nothing happens. Every pen and brush is made and let go in the paint. The dot pitch of the letters is a whole number of pixels at every text size, so that the dots stay square. The dots of the name are a whole number of pixels, rounded down in a short window (at 125% three pixels a dot made the name taller than the frequency). Not built, because the radio cannot say them: measured power, SWR, the supply voltage, the audio level. Not built, and noticed: on a repeater channel the panel goes on showing the receive frequency while the radio transmits, because `INFO` carries only that one. Not built, because not asked for: a meter on the radio's second VFO, a choice of colours.

**Version 1.5: the scan keys, and FMN.** The user, with a picture of 1.4 running on their PC, connected, the panel working: "this channel is on FMN not FM (12.5khz vs 25khz)"; "we need to import the scan function. A single scan button can be used to start and stop the scanner", "a nuisance button so that the current channel is taken out of the scan loop", "a continue button to continue the scan without removing the channel from the loop. We can put all 3 of these buttons to the right of our retro radio"; "we will need some sort of visual indicator so that the user can see that the radio is in scan mode." And while it was being built: "boost the blue shade in the header just a bit, I almost can't see the difference between our blue and black."

| Area | Content |
|---|---|
| FM and FMN | The mode flag on the glass, the Channel page's Mode column and the Details page say **FMN** for a 12.5 kHz channel and **FM** for a 25 kHz one, as the radio's own screen does (`bw` in `INFO` and `CHANNEL`, 4.2). With older firmware every FM channel says FM, as before |
| Three keys | On the radio's panel, to the right of the glass, one over the other: **SCAN**, **NUISANCE**, **CONTINUE**. Dark keys with their words in capitals; the Scan key has a small lamp |
| Scan | Starts the radio's scan of the zone it is on. While the radio scans the key reads **STOP**, its lamp is lit, and a press ends the scan; the radio stays on the channel it is on |
| Nuisance, Continue | Bright only while the scan has stopped on a channel that has a signal. Nuisance leaves that channel out until a scan is started again and goes on; Continue goes on and keeps the channel in. Pressed at another time they do nothing but say why |
| That the radio is scanning | Four things, so that it cannot be missed: a **SCAN** flag on the glass where the power setting was, blinking while the channels go by and steady when the scan has stopped on one; the Scan key's lamp and its word STOP; the word over the callsign, **SCANNING** in the glass's own light in place of CONNECTED; and the channel's name and frequency changing on the glass four times a second. A scan started with the radio's own key shows the same |
| When a key cannot be obeyed | A sentence in an amber strip under the band, on whichever page is open, that goes away after twelve seconds: "The radio has a menu open. Press Back on the radio until it shows the channel, then try again."; the radio transmitting or sending a packet; VFO mode ("Put the radio on a channel…"); a zone with fewer than two channels to scan; "The radio is not scanning. Press Scan first…"; older firmware ("Scanning from this program needs newer firmware on the radio…") |
| The status line and Details | "Connected: KD7YCX-7, scanning." for as long as the scan lasts, also while it passes DMR channels (no amber band for a channel that is gone in a moment). Details has one line each for a scan begun, stopped on a channel (with the channel), moved on and ended, and for each request and refusal; the channels going by are not written there |
| Channel page | "The radio is scanning (zone All FM)." and no channel marked "on now" while the scan moves; "The radio's scan has stopped on Shaw Butte, 442.800 MHz" with that channel marked when it has. Switching to a channel ends the scan, as a key on the radio would |
| Messages while it scans | The radio sends nothing from the PC while it scans (`TX no scanning`): a message waits and is tried again, and after three refusals says the radio "is scanning". Scan pressed while a packet of ours still waits for a clear channel starts only when the packet has gone |
| Older firmware | The keys are there and dim, their tips say that newer firmware is needed, and a press says so in the strip |
| On a DMR channel | Until 1.5 a DMR channel took the panel out of the band and put an amber sentence there. The panel and its keys now stay, so that a scan that was stopped on a DMR channel can be started again: the mark turns amber, the word over the callsign reads **NO APRS ON DMR**, the glass's flag says DMR, and the sentence is in the panel's tip and on the Details page |
| One press, one thing | A double-click on a key is one press (the second would find the Scan key reading STOP and undo the first, or take a second channel out of the scan). The key drops the press that Windows itself counts as the second of a double-click. Windows does not count it so when the pointer moved a few pixels in between, as an unsteady hand moves it: so for a little longer than a double-click lasts after a press that went to the radio, another press of that same key is passed over. A press of another key is not, nor one after a press that only raised a sentence. Enter or Space held down is one press, made when the key is let go, with Shift held or not. A press of the Scan key in the moment after its word has changed by itself is passed over too. After a click with the mouse the keyboard goes back to where it was, so that someone half way through a message clicks STOP and types on, and a Space typed next is not another press |
| Scan with a packet waiting | When a packet of ours is still waiting for a clear channel, the scan starts when it has gone; after a second and a half of that the strip says "The radio still has a packet from this program to send. The scan will start when it has gone." |
| The strip and the page | The strip pushes the page down when it comes and lets it up when it goes. It does both only when no mouse button is down and the pointer is off the page or has rested there (0.8 seconds to come, 3 to go; a sentence waits 2.5 seconds at most), so that no row moves under a click. New words in a strip already showing appear at once when they take as many lines as the old ones, and wait in the same way when they do not |
| The band | A navy that is plainly blue (`Theme.Ink` to `Theme.InkFar`), the title bar on Windows 11 with it, so that the band does not read as black and the black panel stands out in it |

How it is built: the keys are real controls (`RadioKey`, a `Button` that draws itself) laid over the panel by `HeaderBar`, which asks `RadioDisplay.KeyBoxes()` where they go; each paints the piece of the faceplate under it, so that its round corners show the panel. A click is Windows' own, Tab reaches the keys, Space or Enter presses one. **They are never disabled** (trap 29: the keyboard would jump away the moment the scan moved on, and the next Enter would land elsewhere): a key that can do nothing now is drawn dim (`Ready`) and still reports its press, and the window says in words why nothing happened (`OnScanAsked` in `MainForm.cs` for what the program can see itself, `OnScanFinished` for what the radio answered). A key takes Enter as its own (`IsInputKey`) and makes the press itself when Enter or Space is let go; every press, from the mouse, the keyboard or `PerformClick`, goes through `RadioKey.OnClick`, which drops the second of a double-click (`e.Clicks` of the mouse-down); the time rule for a second press is `HeaderBar.OnKey`, and `MainForm.OnScanAsked` tells it whether the press went to the radio. The window notes 25 times a second what has the keyboard, when that is not a key (`keyboardWas`), and `GiveKeyboardBack` returns it. Every "how long since" in the window is by `Clock.Now` (`Clock.cs`), not `Environment.TickCount` (trap 50). That the radio is on a DMR channel is told to the band with the status (`SetStatus`'s third argument, from `Connection.OnDmrText`), not read from the radio's last `INFO`: status and `INFO` reach the window a moment apart, and in that moment the panel would go and come back, taking the keyboard from a key. The link's side is `Connection.Scan()` and its `ScanFinished` event; a `SCAN nuisance` or `SCAN continue` that goes unanswered is not asked again, because three seconds later it could land on the next channel the scan stops on. The flag's blink (450 ms on, 450 off) runs off the band's own beat, which already runs while anything on the panel moves. The window passes a new `INFO` to the band at the pace of its lights (25 times a second is asked, four a second arrive) so that the glass follows the scan; the rest of the window still looks once a second. Not built, because the radio's keys do not do them from here either: starting or moving on a scan of the VFO, choosing which zone to scan (it is the zone the radio is on; the Channel page changes it), choosing the scan mode (the radio's Options), keeping the nuisance list after the scan ends.

**Version 1.6: the radio set by hand.** The user, with a picture of 1.5 running on their PC, connected, the Channel page open: the card that says "The radio is on GMRS 550" "is redundant now due to the retro radio in the header. We need to replace it with input settings that allow the user to manually set a radio channel and protocol. For example I should be able to manually enter 449.545mhz, NFM/FM/DMR and lastly, squelch level"; "two buttons to the retro radio … to the left of the scanner buttons and to the right of the radio display … an up and down triangle for channel up and channel down. The channel rotation should depend on the currently selected zone"; the two buttons at the foot of the page removed, "a single click on the channel list should change the channel", and the words "Channels Double-click one to switch the radio to it" gone; "make the modulation text in the retro radio clickable, the options should round-robin through FM,NFM,DMR"; and the same for the power, "at 5 watts per click", because one watt at a time "would be much too slow".

| Area | Content |
|---|---|
| The card at the top of the Channel page | In place of "The radio is on …": **Frequency**, a box with MHz beside it and a **Tune** button; **Mode**, three buttons in one, FM, FMN and DMR; **Squelch**, a slider with its figure, 0% to 100% in steps of 5. All three show what the radio is on and follow it: the knob, a key of the panel, a scan |
| Frequency | Typed as 449.545 (449,545, "449.545 MHz", 449545 for kHz and 449545000 for Hz are read too). Enter or Tune puts the radio on its VFO at that frequency, receiving and transmitting on it, in the mode and with the squelch the card shows: "The radio is now on 449.545 MHz, on its VFO. It transmits on the same frequency." Escape puts the radio's own frequency back in the box. What is being typed is left alone while the box has the keyboard, or the Tune button beside it, whatever the radio does; left behind with the keyboard elsewhere, it gives way to the radio's frequency when the radio next moves |
| Mode | A click sets the mode of what the radio is on, a channel or the VFO, at once. The channel stored in the radio is not changed, and the page says so: the channel has its own mode again when the radio next comes to it |
| Squelch | Dragged, clicked on its track, or moved with the arrow keys (Page Up and Down five steps, Home and End the ends). The radio is set as the slider moves, and to where it stopped. On a DMR channel it is dim and says "FM only" |
| The channel list | **One click on a channel puts the radio on it**; with the keyboard, the arrows and Enter. The pointer is a hand over the rows. The two buttons under the lists are gone, and the heading and its hint over the channels. So is the question that was asked before switching to a DMR channel: the panel says DMR and the band says why APRS is quiet. The lists are read when the radio connects, and again by themselves when the radio did not send one (five seconds later) or says a channel no longer exists |
| The row marked | Follows the radio. No row is marked when the radio is on none of them: on its VFO, in another zone, or while a scan moves |
| Two keys on the panel | A triangle up and a triangle down, one over the other, between the glass and the three scan keys: the next channel and the one before, **of the zone picked on the Channel page**, round from the last to the first. The zone picked is the radio's own until another is clicked there; the first press then takes the radio into that zone, Up to its first channel and Down to its last, and so it does from the VFO. When the radio goes to another zone (its own zone list, or a channel clicked) the zone picked follows it. Every press counts: three quick presses are three channels, and a double-click is two |
| The mode on the glass | A click on the FM, FMN or DMR flag goes to the next of the three, round. The pointer is a hand over it, the flag darkens, and a tip says what a click does |
| The power on the glass | A click on the power flag goes to **the radio's next power setting up, and from 40 W round to 100 mW**. Not 5 W a click, which is what was asked: the MD-9600 has no steps of a watt to take five at a time. It has nine fixed settings (100, 250, 500 and 750 mW, 1, 5, 10, 25 and 40 W) and its own keys go from one to the next, so the click does the same and reaches any of them in eight clicks at most. From `+W-` the next is 100 mW. While the radio scans the SCAN flag stands in the power's place and takes no click |
| When the radio says no | In words, with what to do. For the card and the list, at the foot of the page, in room that is always kept so that no row moves; for the keys and flags of the panel, in the strip under the band. A menu open on the radio; a number half typed on it; transmitting; a packet of ours going out (the mode and a frequency wait for it); the radio scanning ("Stop the scan with the STOP key at the top, then try again."); the monitor button held down; no squelch on DMR; a frequency the radio cannot tune, with the two ranges it can; something typed that is no frequency |
| What the foot of the page says | What came of the last thing asked on the page, green for done and amber for refused. It goes when it is no longer so: when the radio has moved on from how the request left it, and when a key or flag of the panel is used |
| Older firmware | With the firmware of 1.5 the card is dim and an amber note says that setting the frequency, the mode, the power and the squelch needs the firmware that came with 1.6; a click on a flag says so in the strip. One click on a channel and the two channel keys work as far back as the firmware of step 5 |

**Three things here are this program's reading of the request, for the user to confirm or change:** the power goes round the radio's nine settings and not in 5 W steps (above); the narrow mode is written **FMN**, the radio's own word and the one 1.5 already uses on the glass, where the request says NFM (one word in `RadioSettings.Modes` and the radio's `INFO`); and a frequency typed in goes to the radio's **VFO, without a repeater shift or a tone**, because the request names a frequency, a mode and a squelch and nothing else.

How it is built: the four requests are `Connection.Mode()`, `Power()`, `Squelch()` and `Tune()`, answered through `SetFinished`; they wait their turn with every other request to the radio, in the order asked, so that a squelch set just after a click on a channel reaches the new channel. A setting of the same kind still waiting gives way to the newest (a dragged slider sends where it stopped, and "5, 6, back to 5" ends on 5). The mode and a frequency wait for a packet of ours to go, as `SELECT` does. **A click goes on from what was last asked, not from what the radio last said** (`Asked<T>` in the core): the radio's account of a change comes a moment after its answer, and two quick clicks on the power flag would otherwise both ask for the same setting. What was asked is forgotten when the radio shows it, when the radio refuses it, and four seconds after the radio has answered without showing it. A change asked again right after itself is asked once; asked again after a different one it is a new one (channel A, B, A ends on A). The channel keys step through the list on the PC and ask with `SELECT`, which is why they need no new firmware; `RadioChannel.Neighbour` is the stepping. The two flags are not controls: `RadioDisplay` notes where it drew them (`FlagAt`) and `HeaderBar` follows the mouse over the panel, acting when the button is let go over the flag it went down on. Each flag has one width, that of the widest word it ever holds (`FlagWidth`), so that neither moves when its word changes (trap 61). Every click on a flag counts, a double-click as two, as on the channel keys. The channel keys are `RadioKey`s with `Arrow` and `EveryClick` set; the scan keys still count a double-click as one press (trap 44). `Slider` and `Segmented.Follow()` are in `Controls.cs`: `Follow` moves the control to what the radio says without raising the event that a person's click raises. `DataList.OneClick` raises `RowClicked` when the button goes down and comes up on the same row, and not for the second click of a double-click; the page acts on the row clicked, not on the row marked. The zone list keeps its row picked when a click lands under its last row (`KeepSelection`). The frequency box is the radio's until a key is typed in it: rewritten while it has the keyboard, all of it is selected, so that what is typed takes its place. The foot's words are `SayOutcome` (what came of a request) and `SayResult` (the lists being read); `UpdateChannelHeader` takes the first away when the radio's zone, channel, mode or frequency is no longer what it was a second after they were said.

Not built with it, because not asked for: a repeater shift, a tone, a colour code or a talk group for a frequency typed in (the VFO keeps what it had); saving anything to the codeplug; the mode and power flags from the keyboard (the card's Mode buttons are reachable with Tab; the power is not, except on the radio); a list of frequencies typed before.

**Version 1.7: the new name, the radio's model, and a search of the messages.** The user, with two pictures of 1.6 running on their PC, connected (the Heard and Messages pages), before publishing the program "in its own public repository": "This companion will eventually be compatible with several versions of radios. The one we are working on right now is the TYT MD-9600"; "Where it says connected I would like it to show what model radio is connected, this may require a firmware change so that variable is exposed"; "please provide a search function within the messages tab"; "We are going to change the name from APRS Companion to OpenGD77 Companion". No new firmware.

| Area | Content |
|---|---|
| The name | **OpenGD77 Companion** in the title bar, the band, a station's window, the "already running" box, the Details page and `problems.log`; the file is `OpenGD77-Companion.exe`; the code's namespace `OpenGD77Companion`, its project files `OpenGD77Companion*.csproj`, this record `docs/development.md` in a repository of its own |
| The data folder | `%APPDATA%\OpenGD77-Companion`. The first start of 1.7 renames `%APPDATA%\APRS-Companion` to it, so the stations heard, the conversations and the settings carry over, and says so on the Details page; when the rename cannot be done, the old folder is used as it is, and the Details page says why (`core/DataFolder.cs`). When both exist (an older copy started again since), the new one is used, the old one left alone, and the Details page says so |
| One copy at a time | The check that a second copy is not started keeps the name it had (`APRS-Companion-KD7YCX`), so that 1.6 and 1.7 cannot run together and fight over the radio. The box says "The companion is already running" |
| The model in the band | Over the callsign, where the word CONNECTED was: **TYT MD-9600**, in green with the green dot. **No firmware change**: the program already asks every radio what it is when it connects, with the CPS's radio-information read (2.2), which every OpenGD77 firmware answers, stock included; the answer's radio type is the model. `RadioIdentity.ModelName` puts the maker in front: TYT for the MD-9600, MD-UV380/UV390, MD-380 and MD-2017, Radioddity for the GD-77 and GD-77S, Baofeng for the DM-1801, RD-5R and DM-1701, and "OpenGD77 radio" for a type not known yet. The firmware cannot tell a Retevis RT90 from the MD-9600 (both answer 5), nor the UV380 from the UV390. While the radio scans the word still says SCANNING; on a DMR channel, NO APRS ON DMR. The Details page has a line **Model** as well |
| The Messages search | A box, **Search the messages**, between New message and the list of conversations, as on the Heard and Packets pages. **Each word typed is looked for on its own**, in capitals or not, anywhere and in any order: "hamfest saturday" finds "Are you coming to the hamfest on Saturday?" (`core/MessageSearch.cs`). A message is found when it has every word; a conversation is kept when its callsign has every word or one of its messages does. In each row the newest message found stands in for the last one, each word marked in yellow, as with a highlighter, and a blue tag says how many messages have it ("2 found"); a message whose words found would be cut off at the end of the row starts with "…" a little before them. The callsign is marked too when the search is in it. Nothing found: "No conversation has "…" in it." |
| In the conversation | The words found are marked in yellow in every message that has them, and the view goes to the newest of them, when the search changes and when a conversation is opened; not when a message arrives, so that what is being read does not move. The line over it says "Messages with W7ABC-9 · 2 found", as the tag in the list does. A conversation open when the search leaves it out stays open on the right. A conversation with a message not yet seen is always listed. A message arriving does not move the view, unless it was just sent from here; Escape, emptying the box, goes back to the newest. "Send it a message" (Heard, a station's window) empties the box |
| Keys | Ctrl+F puts the keyboard in the search box of the page (Heard, Messages, Packets), its text selected. In the Messages box: Enter opens the first conversation found when the one open is not in the list; Down goes to the list; Escape empties the box |

How the marks are placed: Windows' own drawing wraps a message where it likes and does not say where each word went. A message that has the words found is therefore laid out by the program itself (`ChatView.Lay`): at its spaces, as Windows does, a word wider than the bubble cut where it fills it; then each line is drawn on its own, with the marks behind it at the widths of the text before them (`ChatView.Advance`, which counts a space at the end). Every other message is still wrapped by Windows. A word found that runs from one line to the next is marked on both.

Not built with it, because not asked for: a search across all conversations at once that lists the messages themselves, Previous and Next between the places found, a search of the Channel page.

Not built: a map, position beacons from the PC (the radio's own beacon carries on as configured), the internet side of APRS, the WhatsApp and e-mail shortcuts the radio has.

### 7.4 What cannot be tested here

The window on real Windows, finding the port on a real Windows PC, and pulling the cable while connected. Each needs the user, so the program shows on its Details page exactly what it found: every candidate port, what each answered, and why it was accepted or passed over.

Since 1.2 the preview (7.6) shows the window here, and working: every page, against a pretend radio. It runs on Mono, which is not Windows, so these stay unseen until the user runs the program: the text as Windows draws it in Segoe UI (the preview uses a look-alike font), the dark title bar, the grey words in an empty box, the icon in Explorer and on the taskbar, sound and the taskbar flash, and the window at the user's own text size (the preview only imitates 125% and 150%).

What the tests do cover (`cd companion/test && dotnet run -c Release`, **833 checks**), against the firmware's own code: connecting with a handheld and a port of another name also present; packets heard reaching the PC, `C0` and `DB` bytes included; frames from the PC on the air byte for byte, one and two at a time; DMR, a new frequency, no callsign, a busy channel for 30 seconds with the link staying up; two quiet minutes; the cable pulled with frames waiting and the radio found again on another port; the port leaving the list; the radio falling silent. Since step 5, also against the firmware: the zones and channels listed; a channel selected and `INFO` following; `SELECT` refused with a menu open and while a packet is going out; the knob moving the radio; VFO mode; old firmware; a message received and acknowledged on the air, a message sent and delivered, sent again when unanswered. And without the firmware: no ports, a port of another name, the handheld, a port another program holds, a silent port, old firmware answering `-` or nothing, several at once, the port list failing; position decoding of every format against packets from the air with the working shown (84 checks, plus about 9,500 broken packets that must not throw); messages, ids, copies and retries on a pretend clock; `settings.ini` and `messages.txt` read back; CSV cells. Since 1.3: a message stopped between tries, while its copy waits for the radio and when the radio already has it; an acknowledgement after a stop; a conversation deleted with a message going out, a copy of a deleted message heard again, a new one after it, one that arrived while the question was open; a stop with the link lost before the radio answered; an acknowledged message's waiting copy asked back; and against the firmware: a stopped message's third try never on the air, the second of two queued messages taken back and only the first transmitted, silence after a conversation is deleted. (The check on taking a frame back was seen to fail with `Withdraw` broken.) Since 1.4: the lights, the meter and the power setting followed against the firmware, and how the meter's bars move on a pretend clock. Since 1.5, against the firmware: FM and FMN from the channel's width, in `INFO` and in the channel list, a change of width alone; a scan started, the channels reported as they go by (wide, narrow and DMR ones) with the status line unchanged and nothing written to Details; the stop on a signal, with the channel known the moment the stop is; Nuisance and the channel passed by from then on; Continue and the channel stopped on again the next time round; a packet refused while the radio scans; Stop; the refusals with no scan, with the scan moving, with a menu open, in VFO mode; one of the VFO's scans shown and stopped; a scan started on the radio; a change of channel ending it; Scan pressed while a packet waits for a busy channel; the cable pulled under a request, and the scan still shown when the radio is found again. Without the firmware: `scan` and `bw` read from every form of line, a scan state from firmware not yet written, version 3 never asked to scan, an unanswered Start asked three times and an unanswered Nuisance or Continue once. Nine rules of the core taken out one at a time (the status line while scanning, the single asking of Nuisance, Start waiting for a packet, Details kept quiet, the status put right when the scan changes, a failed request reported as a scan's, old firmware not asked, the unknown scan state, the scan in the meter's picture) each made a check fail; so did fourteen rules of the firmware's side in its own test (section 5). Since 1.6, against the firmware: the mode set to each of the three and shown; the power set and shown by the next `STAT`; the squelch set, and one changed at the radio followed; a frequency tuned, the radio on its VFO; a tune out of band, with a menu open, and the squelch on DMR, each refused with its reason, and the monitor button held; the mode waiting for a packet of ours, a power asked after it waiting behind it, and a power asked alone not waiting; a mode asked while the radio scans; a request that went unanswered asked again, and one the cable was pulled under said to have failed; a refusal for digits half typed on the radio, and for DMR on a radio without it; channel 2, 3, 3 and 2 asked while a packet of ours waits, which are three changes sent to the radio, four answers, and end on 2. Without the firmware: frequencies as people type them (a comma for the point, MHz, kHz and Hz, the unit written or not, nonsense refused), the next mode and the next power from every setting and from `+W-`, the squelch as a percentage, the channel after and before in a zone, round its ends, from a channel that is not in it and in an empty zone; `Asked` going on from what was asked, forgetting it when shown and when refused, keeping it for as long as the request is on its way and four seconds past the answer; a dragged slider's requests giving way to the last; firmware of versions 1, 3 and 4 never asked to set anything. Eight rules of the core taken out one at a time (settings of a kind giving way to the newest, the mode waiting for a packet, old firmware not asked, a refusal reported as the setting's, the squelch left out of a tune to DMR, a change being a copy only of the one before it, what was asked lasting until the answer, a change of channel answered once for each time it was asked) each made a check fail; so did seven of the firmware's side (section 5). Since 1.7, also: what the Messages search finds (each word in capitals or not, anywhere and in any order, every place, one mark where words touch or overlap, nothing for an empty box, nothing when a word is missing) and which conversations it keeps (for a message, for the callsign, one with nothing said yet); the model's name for each radio type, and for one not known; the data folder renamed from the old name with what was in it, left alone when both exist, and the old one used when the rename is refused.

The Windows-only code (`companion/app/`) has no test. It is read through by a second reviewer before each hand-over. For step 5 the reviewer found no crash or hang, and eight faults of behaviour, all fixed before the hand-over: "Send it a message" left the station's window covering the box to write in (it now closes); a message arriving with no conversation picked left the reply without an addressee; "Message for you" was missed for packets read from the history file or heard in the first second; rows moved under a double-click; two stale lines on the Channel page; the packets file's "To" column was the AX.25 destination; closing could wait 4 seconds; problems on the window's thread reached only `problems.log`, not the Details page that the user copies.

For 1.2 the reviewer read every new control and page, again found no crash or hang, and found seventeen faults of behaviour, all fixed before the hand-over. The ones worth knowing: on Settings the first click on a switch only scrolled the page (scrolling a control into view is now for the keyboard only); at a large text size the lists did not fit a small screen and could be moved sideways only by dragging the bar (columns now narrow a little, and Shift with the wheel or the Left and Right keys move sideways); a double-click on **Send** sent the message and then said "Not sent" for the empty box; every row of a list was drawn again twelve times a second while one was lit (only lit rows are now); a Windows shutdown that was then cancelled left a window with its link stopped (the link now ends when the window has closed, not when it is asked to); nothing showed which control had the keyboard, and Tab went in the order the controls were made; a long refusal on the Channel page was cut off; Enter and Escape in a box rang the bell; the conversation took the keyboard when the pointer crossed it; Details opened at its oldest line. The rest were thin lines drawn blurred, drags left stuck when another window came forward, "Copy the message" copying a newer one, slow wheels on touchpads, and a station's window larger than a small screen.

For 1.3 the reviewer read the new code in `core` and `app`, found no crash, hang or cross-thread fault, and eight small faults of behaviour, all fixed before the hand-over: a right-click on a Stop trying button opened the menu for whichever message had last been right-clicked (the menu is now about the button's own message); a message arriving while the delete question was open was deleted unseen; when a Stop trying button that had the keyboard went away, by a press of Enter or by itself on an acknowledgement, the keyboard went to the box to write in, where Enter still held down would send a draft, or to New message (the conversation now takes it, where Enter and Space do nothing); a button scrolled out of view while another page was showing stayed reachable with Tab, because a control on a page not showing says it is not visible whatever it was told (`ChatView` now keeps its own record, for the scroll bar too); a copy waiting for the radio when its message was acknowledged still went out; "stopped before it was sent" could be untrue when the radio already had the copy; and the question said the messages leave "this program", when their packets stay on the Packets page.

For 1.4 the reviewer read the panel, the band, the link's new messages on both sides and the firmware's `STAT` and `BYE`: no crash, hang, cross-thread fault or leaked pen or brush, and ten faults of behaviour, all fixed before the hand-over. The ones worth knowing: after every transmission the meter showed a signal that was never heard, because the power's bars were left to fall away as a signal's would, marker and all; on a DMR channel, or with no callsign, the panel is not drawn and its rectangle is empty, and an empty rectangle handed to `Invalidate` means the whole band, so the band was drawn again ten times a second for a meter nobody could see; on a real radio the first `STAT` would have come a second late, because the companion's own radio-information read counted as a CPS request (4.2); a `BYE` arriving while another message waited unread was dropped (4.2); after a rest the bars began their fall with a jump and the marker did not wait; bars under S9 stepped one and three dB apart (`Math.Round` sends every other half down); with older firmware two lights that never lit and an empty meter looked like a fault (the glass now says what is missing). The rest: the panel's width was a fixed number that the real Segoe UI might outgrow with a sixteen-character name beside "750mW" (it is now measured), and the tabs and the strip of bars were drawn again with every beat of the mark. Left as they are, and small: the 40 ms timer that asks for the lights runs for as long as the window is open, and `BYE` is not sent when the program is killed (section 11). Three of the ten were in how the meter moves, which had no test: that part is now `MeterMotion.cs` in the core, with checks that fail for each of them. One more fault showed in a preview picture and is older than the panel: distances stayed "?" after a reconnect until the next packet, because nothing drew the lists again when the radio's place became known. They are now.

For 1.5 the reviewer read the keys, the band, the strip, the scan on both sides of the link and the firmware's `SCAN`, and ran the core against `radiosim` with a probe of its own: no crash, hang or cross-thread fault, and eleven faults of behaviour. Ten are fixed. The ones worth knowing: a double-click on SCAN started the scan and stopped it again, and on NUISANCE could take two channels out (trap 44); on a DMR channel the band dropped the panel, and the keys with it, so a scan that stopped on a DMR channel could not be started again from the program (trap 45; the probe's scan stopped there one time in five); after a click the key kept the keyboard, and a Space typed next pressed it again; the strip pushed the page down under the pointer when it came and let it up twelve seconds later (trap 47); Scan pressed while a packet of ours waited for a clear channel did nothing, for as long as the channel was busy, and said nothing; the Channel page said "the radio is on that channel already" of the channel a scan was standing on, in place of ending the scan there (trap 48), and its list jumped to the channel each time the scan stopped; with older firmware the keys' tips were missing until the second connection; in the firmware, stopping one of the VFO's scans from behind another screen drew the VFO screen over it (the screen is now left first, or the answer is `menu open`). The rest were a key's name for a screen reader not following its word, and two sentences. Left as it is: Companion 1.4 against the new firmware (section 11). Three of the fixes are in what a key does with the mouse and the keyboard, which nothing here can run: the reviewer read them a second time, by themselves, against the published source of Windows Forms, and found them to do what they should (one press for Enter and for Space, the panel on a DMR channel, the firmware's stop) and six new faults in them, all fixed: the rest after a press compared times in a way that fails after 24.9 days of running, after which no key would have done anything (trap 50); the keyboard went to the page's list, not back to the box someone was typing in (trap 49); the rest swallowed presses that were meant; it could also let the second click of a slow double-click through (both trap 44); Shift with Enter pressed a key on the way down, and repeated; a longer sentence in a strip already showing moved the page (trap 47). A third, short read of those six fixes found nothing that stops a key working and two faults in the window, fixed as the reviewer said: the keyboard handed back to the box to write in selected the whole half-written message, so that the next letter typed replaced it (a `TextBox` selects all its text when it is given the keyboard, unless a selection has been made in it since its text was last set, and sending a message sets it to nothing); and a sentence waiting for the pointer to rest could be thrown away by the timer of the sentence it was to replace. None of this has run on Windows: the keys with a mouse and a keyboard are the first thing to try there (section 11).

For 1.6 two reviewers read the new code apart from each other: one the window (the keys, the flags, the slider, the one-click list, the Channel page, the link's new requests in the core), one the firmware's four functions against the channel and VFO screens' own code, because no test runs them (section 5). Neither found a crash, a hang or a cross-thread fault.

The firmware's reader found one fault that matters and three small ones, all fixed. A `TUNE` during the VFO's dual watch or sweep, and a `SELECT` too, since step 5, ended the scan through the channel screen's stop and left the VFO in dual-watch or sweep mode with no scan running: its keypad dead and Up no longer scanning, until Dual Watch was started and stopped again by hand (trap 60). Digits half typed on the radio were thrown away by a change of mode on the VFO or by a tune, or left to show as a stale "Goto 12" later (the PC is now refused, `typing`, trap 67). A tune did not let go of a DMR colour code the radio was holding from the last frequency, as the keypad does. `MODE DMR` on a radio loaded for FM only was answered ok and did nothing (`no DMR`). Traced and found right: starting the screen again does not undo the change just made (the channel screen keeps its copy of the channel while that has a frequency); the 25 kHz bit; the channel's own power against the radio's; the squelch where the receiver reads it; the frequency's units; no write to the codeplug or to flash on any path; every screen a request is refused from; the task the requests run in.

The window's reader found nine; eight are fixed and one is kept. After a click on the power flag the mode flag could be under the pointer, which had not moved, and the next click changed the mode (trap 61). A click under the last zone left no zone picked, an empty channel list, and channel keys that said the channels were "still being read" for ever (trap 65). The channel list was scrolled under the pointer when a scan stopped on a channel out of view, so that a click meant for one channel landed on another (trap 66). The frequency box was rewritten four times a second during a scan until the first key was typed in it, so that a frequency typed after clicking into it went in front of the one there (trap 64). Channel A, B, A asked while a packet of ours held them back ended on B (trap 62). What had been asked was forgotten four seconds after the click, though a request can be far longer on its way (trap 63). A click acted on the row marked, not the row clicked, and the two differ when the radio moves between the button going down and coming up. The box showed the old frequency for a moment after a tune. Kept: a double-click on a flag is two steps, as on the channel keys, because every click is meant to count (7.3). Read and found right: the keys; a press on a flag let go elsewhere, or with the mouse taken away; the slider dragged outside itself and against the radio's own report; the one-click list under a double-click; Enter and Escape in the box; the setters that must not raise a request; the tidying when the link is lost; the handing over from the link's thread; the sizes at larger text.

The two fixes in the core were each seen to fail a check when taken out. Both readers then read the fixes. The firmware's found all four sound and one small gap, now closed: a channel number typed on the radio and then covered by a quick menu was not counted as typing. The window's found three more faults, two of them in a fix made after the first read. Tune pressed with the mouse while the radio scans would have tuned the radio to a channel of the scan, about one click in three (trap 68). A frequency typed while the answer to the one before was on its way was overwritten. Two changes of channel asked for one place shared one entry in the window's books (trap 69). All three are fixed, the last in the core as well, with a check that fails without it. A third, short read of those three fixes found them sound, found no way for the window's books to keep an entry for good, and found two small leftovers in the frequency box, closed as the reader said: what was typed could stay in the box after the keyboard had left the Tune button, until the radio next moved, and the box looked at the radio twice while it was being left. Those last few lines were not read again. None of it has run on Windows, nor the firmware's four functions on a radio: section 11.

For 1.7 a reviewer read the rename, the band's model, the data folder's move and the Messages search, and built the program: no crash, hang, endless loop or call outside .NET Framework 4.8, and every cut of a text inside it. Eight faults of behaviour, seven fixed before the hand-over. A message arriving moved the view to the bottom while an older one the search had found was being read: the view now stays, unless the message is one just sent (`ChatView.Appended`; the rule was older than 1.7, but the search makes reading higher up the usual case). A message from a station the search left out did not show in the list, while the sound and the tab said it had come: a conversation with a message not yet seen is always listed. A search left in the box opened "Send it a message" at an old message: the box is emptied there. Enter in an empty search box opened a conversation and could change the To of a message being written: Enter does that only while searching. A search for "you" marked the "You:" in front of a message sent from here: only the message is searched, and "You:" stays in front when the row is cut short. "Radio:" twice in Copy everything: the model's is "Model:". An APRS Companion 1.6 started again after the move makes a new, empty folder of the old name, which 1.7 then passes over without a word: the Details page now says it is there and not used. Kept: Up on the first conversation does not go back to the search box. Also done: Escape back to the newest message, no mark under the "..." of a line cut short, no character of two halves split by the program's own wrapping.

The preview presses nothing with a mouse or a key: it calls the pages' own methods (two exceptions: it presses Stop trying, and the keys of the panel, through the button's own click). So clicking, dragging a column's edge or a scroll bar, the wheel, Tab, the right-click menus and the tips over cut-short text have been read but never run anywhere. Since 1.6 that is also true of the things 1.6 is made of: one click on a channel's row, a click on a flag of the glass, the slider dragged, Enter in the frequency box. They are the first things to try on Windows.

### 7.5 The look (version 1.2)

Windows Forms' own controls cannot be made to look other than they do, so the window draws its own. Nothing was added to the program for it: no library, no image files beside the icon, still one `.exe`.

| What | How |
|---|---|
| Layout | A dark band across the top holds the state of the link and the pages' tabs. Under it a light page with white, rounded cards |
| Colour says something | **Green**: live, done, the thing to press. **Amber**: wants attention, a message for this station. **Red**: failed. Blue, violet and grey only tell kinds apart (a position, weather, the network's own machinery); they never mean good or bad. Text is near-black on white throughout |
| Type | Segoe UI, the body at 12 points: larger than Windows' usual 9, for the people section 9 of dev-instructions describes. Consolas on the Details page, where columns must line up |
| Movement | Little, and only when something happened: the mark in the band beats once for each packet, a station just heard is lit green for two and a half seconds, the mark's waves go out one by one while the radio is looked for. Nothing moves when nothing happens |
| Activity | In the band, packets heard in each of the last 30 minutes as small bars, the current minute in green, with the total. Hidden when the window is narrow |
| The radio's panel (1.4) | The one thing drawn to look like an object: a faceplate, two lights and a green LCD, in the band (7.3). Its bars move only when the signal does. Since 1.5 three keys beside the glass, and a flag that blinks while the radio scans: the one thing in the window that moves without something having just happened, because it stands for something that is going on |
| The band's blue (1.5) | Lighter and bluer than it was, after the user could hardly tell it from black on their screen: `#12294B` at the left to `#1B3C6E` at the right (it was `#0E1A2B` to `#162A47`). The words on it were lifted with it, so that the quietest of them still has 4.5 to 1 against the band's lightest end |

How it is built:

- **`Theme.cs` is the one place for colours, fonts, sizes and text drawing.** Every size goes through `Theme.S()`, which multiplies by the screen's text scale; a bare pixel number in a page is a fault at 150%. Text is always measured with `Theme.Measure…` and drawn with `Theme.Draw`, so that what is measured is what is drawn.
- **Every control draws all of itself** (`UserPaint`, double buffered) and asks Windows for nothing but text: `FlatButton`, `InputBox` (a borderless text box inside a drawn frame), `Toggle`, `Segmented`, `ChoiceButton`, `Card`, `TextLabel`, `SlimScroll`, `ScrollArea`, `DataList`, `ChatView`, `HeaderBar`, `Notice`, `Facts`, and since 1.5 `RadioKey`. Each takes the keyboard as the control it replaces did: Tab reaches it, Space or Enter presses it, the arrow keys move in a list.
- **`DataList` replaces `ListView`.** It holds no rows: the page tells it how many there are and answers `CellAt(row, column)` when one is drawn, with a `Cell` that can be words, a tag, a station's picture or a direction arrow. Sorting, searching, the right-click menus, double-click and "hold still under the pointer" are the pages' as before. When its columns do not fit, they narrow by up to an eighth, except the one marked `Keep` (the callsign, the channel's name), and beyond that the list moves sideways: the bar under it, Shift with the wheel, or the Left and Right keys. Dragging a column's edge ends the narrowing: the widths are then the user's.
- **Pictures are drawn, not stored** (`Icons.cs`): a few lines and arcs each, sharp at any scale. A station's picture is chosen from its APRS symbol (`StationLook` in `Parts.cs`).
- **Three Windows calls are tried and done without if refused** (`NativeMethods.cs`): the dark title bar (Windows 10 from 1809, Windows 11), the grey words in an empty box, the taskbar flash.
- The icon is drawn by `companion/app/icon/make_icon.py` (Python with Pillow) into `app.ico`, which is kept in git; run it again only to change the picture.

Three small openings in the program exist only for the preview and do nothing on Windows: `LinkWorker.PortsFor` (which ports to use), `Theme.Measurer` (how text is measured) and `Theme.PretendScale` (a larger text size); `Program.DataFolder` can be set, for the same reason.

### 7.6 Seeing the window here: the preview

[companion/preview/](../preview/) is the program's own window (every file of `app` and `core`, compiled in) with another way in: a pretend MD-9600 (`PretendRadio.cs`: zones, channels, `INFO`, `SELECT`, acknowledgements, since 1.4 `STAT`: its green light and meter for each packet heard, its red light for each one sent; since 1.5 `SCAN`: a scan that goes through the zone four channels a second and stops on a channel the preview names, with the 70 cm repeaters 12.5 kHz wide; and since 1.6 `MODE`, `POWER`, `SQUELCH` and `TUNE`, with a VFO and a squelch of its own) and an afternoon of made-up stations and messages (`PreviewProgram.cs`). It walks through the pages as a person would, pressing what a person would press, and saves a picture of each of 47 states: looking for the radio, connected, a message arriving, a message sent and delivered, a message nobody answers with its Stop trying button, the same stopped (the preview presses the button itself), its conversation deleted, a channel switched and a switch refused, Settings, Details, a station's window, a search, the smallest window, old firmware, connected again, and the radio's panel six ways: a strong signal, the same just gone with the marker still up, transmitting at 25 W and at 750 mW with a long channel name, a short window, firmware from before the lights. Since 1.5 twelve more, the preview pressing the three keys through their own clicks: firmware that does not scan for the PC and what the strip then says; the scan moving with its flag lit and with it unlit (the preview waits for each half of the blink, `ShotWithFlag`); the Channel page meanwhile; the scan stopped on a channel, on the Heard and the Channel page, in the smallest window and in a short one; after Nuisance; the scan ended; a refusal with a menu open on the radio; Continue with no scan running. And five of a zone of DMR channels: the radio on one, a scan over them, the scan ended on one, the smallest window, and back on FM. Since 1.6 twenty-three more, 70 in all: firmware that does not set its channel for the PC, the card dim, and a channel key working all the same; a frequency typed, and the radio tuned to its VFO; the mode set from the page; the squelch at 70%; DMR, with the slider dim; a frequency out of band and one that is no frequency; channel up from the VFO, three quick presses, channel down, and down into another zone clicked on the page; a channel's row clicked; the mode flag clicked; the power at 40 W, and round at 250 mW with the pointer on the flag (the preview tells the band the pointer is there: it has none that a control can feel, trap 43); the pointer on the mode; the mode and the squelch refused with a menu open, one said under the band and one at the foot of the page; the power flag while the radio scans; the Channel page in the smallest window and in a short one. The preview calls the page's own methods for these (`TuneToTyped`, `AskMode`, `AskSquelch`, `OnModeAsked`, `OnPowerAsked`, `SwitchToSelectedChannel`) and presses the two channel keys through their own click.

```
cd companion/preview && ./run.sh                    # pictures in ./shots
cd companion/preview && ./run.sh ./shots-150 1.5    # as on a screen set to 150% text size
```

The pretend screen is 1400 by 900, smaller than the window at 125% and 150%, so there the window is cut down to it and the band is always the lower one of a short window. To see the full band at those sizes, start a larger screen first and name it: `Xvfb :97 -screen 0 2560x1600x24 -ac -nolisten tcp &`, then `PREVIEW_DISPLAY=:97 ./run.sh <folder> 1.5`. Since 1.4 the panel is looked at both ways, and at 125%. For 1.6 all 70 pictures were made at 100%, 125% and 150% and the new ones looked at one by one, with the panel and its flags enlarged.

It needs Docker (the `mono:6.12` image runs the window) and `Xvfb` (a screen that is not there); the first run needs Python 3 with `fontTools` and the network, to fetch Selawik, Microsoft's open font with Segoe UI's widths (`fonts.py`). The pictures and the fonts are not kept in git.

**Look at the pictures after any change to the window.** The preview found, before the user could: a control that crashed the program at start (it set its own size before its inner box existed), words cut short, a list's marker drawn over its text, a minimum window size larger than a small screen; and for 1.6: words at the foot of the Channel page that stayed after they had stopped being true ("The radio has a menu open" under a radio that was scanning), a row left marked in the list while the radio was on its VFO, and a dim slider on DMR that did not say why. What it cannot show is in 7.4. What it shows is made up: it never touches the real program's files (its own are in a folder under the temporary folder) and is never published.

---

## 8. Order of work and hand-overs

| Step | What | Result |
|---|---|---|
| 1 | Firmware link (section 5) | Passes the PC test, builds for all four revisions |
| 2 | `radiosim` (section 6) | The firmware's link can be driven from a test |
| 3 | `companion/core` and its tests (7.2) | Conversations pass against `radiosim` |
| 4 | The window, first version without sending messages: status line, Heard, Details | **First hand-over** |
| 5 | Messages: receive, acknowledge, send, send again. With the user's additions: readable positions, a station's history, Packets, CSV files, Settings, changing channel from the PC (7.3) | **Second hand-over** |
| 6 | Release (section 9) | Published |

Steps 1 to 4 are handed over together, as one firmware image and one `.exe`, so that the user flashes once.

**First hand-over: what the user looks at.**

| The user sees | It means |
|---|---|
| "Connected: KD7YCX-… on 144.390 MHz" and packets arriving in Heard | Both halves work on real hardware |
| "Looking for the radio" with the radio plugged in and on | The port finder is wrong for this PC. The Details page says what it saw |
| "Found the MD-9600, but its firmware cannot talk to this program" | The port finder works and the flash did not take, or the firmware's side is at fault |
| Connected, radio beeps on a packet, nothing in Heard | Packets are not crossing USB. The radio's diagnostics page counts packets sent to the PC |
| Unplug the cable, plug it into another socket | It must say "Looking", then "Connected" again without being touched. Details shows the new port name |

The firmware's **USB KISS** setting can be tried at the same hand-over with an existing APRS program, if the user wants a second check that does not depend on our own program.

**First hand-over: result, 5 December 2026.** The user reported it working: "Connected: KD7YCX-7 on 144.390 MHz", eleven stations in Heard. Mic-E packets were unreadable in "Last packet", which step 5's position decoding answers.

**Second hand-over: what the user looks at.** New firmware (the radio must be flashed again: the channel commands are in it) and OpenGD77 Companion 1.1.

| The user does | It should |
|---|---|
| Starts the program with the radio connected | Say "Connected: KD7YCX-… on *channel name*, 144.390 MHz." |
| Looks at Heard | Show distances and directions when the radio knows its location, and readable text for Mic-E stations |
| Double-clicks a station | Open its window with every packet it sent |
| Channel page | List the radio's zones and channels; "Switch the radio to this channel" moves the radio, and the radio's screen shows the new channel. With a menu open on the radio, it is refused with "Press Back on the radio…" |
| Turns the radio's knob | The Channel page and the status line follow within a second or two |
| Sends a message to a station that answers, or to the radio's other SSID from another radio | "Delivered" when the acknowledgement comes |
| Receives a message (from another radio or station) | A sound, the taskbar button flashing, "Messages (1 new)"; the other station sees it acknowledged |
| Save as CSV on Heard, Packets or Messages | A file that opens in Excel with the columns right |

**The new look (version 1.2): what the user looks at.** No new firmware: 1.2 talks to the radio exactly as 1.1 does. The band at the top says "OpenGD77 Companion 1.2" at its right.

| The user looks at | It should |
|---|---|
| The window as it opens | Dark band at the top, white cards under it, nothing cut off or overlapping at the PC's own text size. The title bar dark too (Windows 10 from 1809, and 11) |
| The band while the radio hears packets | The green mark beats, the station heard lights up green in Heard for a moment, the small bars at the right grow |
| Every page, and a station's window (double-click a station) | The same things as in 1.1, each still doing what it did: sorting by a heading, search, right-click, double-click, Save as CSV, sending a message, switching channel |
| The mouse, since the preview never used one (7.4) | The wheel moves a list; a column's edge can be dragged; the scroll bars drag; a cut-short cell shows all its words when the pointer rests on it; right-click opens the menu on the row under the pointer |
| The keyboard alone | Tab reaches every button, box and list, and shows which has the keyboard; Ctrl+Tab changes page; Escape empties a search box |
| The window made small, and maximised | Lists scroll, sideways too (the bar, Shift with the wheel, Left and Right); nothing is lost |
| The `.exe` in its folder and on the taskbar | The green picture, not the plain Windows one |

**Stop and delete (version 1.3): what the user looks at.** No new firmware. The band says "OpenGD77 Companion 1.3".

| The user does | It should |
|---|---|
| Sends a message to a station that will not answer | Show **Stop trying** under it, at the right, while it says "Waiting" or "Sent, no answer yet" |
| Presses Stop trying | The button goes; the message says "Not delivered: stopped after 1 try" in red; the radio does not key again for it (give it a minute past the time of the next try). If the radio was already holding the message for a clear channel, it goes out that once |
| Right-clicks a message still going out | "Copy the message" and "Stop trying to send it" |
| Presses Delete conversation, or right-clicks a row on the left, or picks a row and presses the Delete key | A question naming the station and the number of messages; No leaves everything; Yes takes the conversation off the list and out of Save all as CSV, and it is still gone after the program is closed and opened again |
| Deletes a conversation whose message is still being sent | The radio does not key again for it |
| The wheel with the pointer on the Stop trying button; Tab through the page | The conversation scrolls and the button moves with its message; Tab reaches Delete conversation and Stop trying and shows which has the keyboard |

**The radio's panel (version 1.4): what the user looks at.** New firmware: the radio must be flashed again, the lights and the meter are in it. The band says "OpenGD77 Companion 1.4".

| The user does | It should |
|---|---|
| Starts the program with the radio connected | Show the panel in the band: the channel's name, the frequency, FM or DMR, the power setting, a low bar of noise with its dBm |
| Waits for a packet, or opens the squelch | The **RX** light comes on with the radio's own green light and goes out with it; the bar jumps and falls back, its marker staying a moment; the figure and the S number agree with the radio's own signal meter (Menu > RSSI) |
| Presses the microphone's button | The **TX** light with the radio's red one; the figure becomes the power the radio is set to; the bar says PO |
| Sends a message from the program, or lets the radio beacon | The TX light for as long as the packet lasts |
| Changes the power on the radio | The flag and the figure follow |
| Turns the knob | The name and the frequency follow within a second or two, as before |
| Makes the window narrow, then short | The panel stays whole, or gives way to the plain words; nothing overlaps |
| Closes the program and opens the CPS straight away | The CPS reads the radio as it always did |
| Leaves the program running for an afternoon | Stay quick; the radio's own screen, audio and decoding as before |

**The radio's panel: result, 6 December 2026.** The user sent a picture of 1.4 on their PC, connected to the flashed radio: the panel drawn as in the preview, a channel named KC7GHT on 447.575 MHz, the flags FM and 40W, -130 dBm with an empty bar. They reported one fault, the FM flag on a 12.5 kHz channel, and asked for the scan keys. The lights, the microphone's button and the CPS afterwards were not mentioned.

**The scan keys (version 1.5): what the user looks at.** New firmware: the radio must be flashed again, the scan requests and the channel's width are in it. The band says "OpenGD77 Companion 1.5".

| The user does | It should |
|---|---|
| Starts the program on the channel of the picture (12.5 kHz) | Show **FMN** on the glass; a 25 kHz channel shows FM. The Channel page's Mode column says FMN for the narrow ones |
| Looks at the band | A bluer band than before, the black panel standing out in it, three keys at the panel's right: SCAN bright, NUISANCE and CONTINUE dim |
| Presses SCAN, the radio showing a channel | The radio starts its scan, as when Up is held on it. On the glass the SCAN flag blinks and the channels go by; the key reads STOP with its lamp lit; SCANNING stands over the callsign |
| Waits for the scan to find a signal | The radio stays on that channel; the green light comes on; the flag stops blinking; NUISANCE and CONTINUE come alight |
| Presses CONTINUE | The scan goes on; that channel is visited again the next time round |
| Presses NUISANCE the next time it stops | The scan goes on and does not stop on that channel again, until a scan is started afresh |
| Presses STOP | The scan ends; the radio stays where it is; the power flag is back on the glass |
| Starts a scan with the radio's own key (Up held) | The program shows it scanning just the same, and STOP ends it |
| Presses SCAN with a menu open on the radio, or in VFO mode | Nothing happens on the radio; an amber sentence under the band says why and what to do |
| Presses NUISANCE with no scan running | A sentence: "The radio is not scanning. Press Scan first…" |
| Watches the radio while the PC works the scan | The radio's own screen, sound and scan behave as when its keys are used: the same scan mode (hold, pause or stop), the same skipped channels |
| Scans a zone that has DMR channels | The band stays as it is, SCANNING, while they go by; the glass says DMR for each |
| Stops the scan on a DMR channel, or turns the knob to one | The panel and the three keys stay; the mark turns amber and the word over the callsign says NO APRS ON DMR. SCAN starts the scan again from there |
| Double-clicks SCAN | One press: the scan starts and goes on. (Before the fix it would have started and stopped) |
| Starts a message, clicks a key, types on | The letters go on in the box, where they were going |
| Presses NUISANCE a moment before the scan stops, and again when it has | The first says the scan is moving; the second takes the channel out |
| Tab, Space and Enter | Tab reaches the three keys and shows which has the keyboard; Space or Enter presses it |

**The scan keys: result, 6 December 2026.** The user sent a picture of 1.5 on their PC, connected to the flashed radio, the Channel page open: "The radio is on GMRS 550, 462.550 MHz (zone All FM)", the panel and its three keys in the bluer band. They reported no fault and asked for the changes of 1.6. Whether the scan was tried, and how the keys behave under the mouse and the keyboard, was not said.

**The radio set by hand (version 1.6): what the user looks at.** New firmware: the radio must be flashed again, the four new requests are in it. The band says "OpenGD77 Companion 1.6". The new program with the old firmware shows the card dim and says what is missing; the channel keys and the one click work with it.

| The user does | It should |
|---|---|
| Opens the Channel page | Show a card with the frequency, the mode and the squelch of what the radio is on, in place of "The radio is on …". No buttons under the lists, no "Channels" heading |
| Clicks a channel once | The radio goes to it and its screen shows it; the row turns green, "on now"; "The radio is now on …" at the foot |
| Presses the up and the down triangle on the panel | The next channel of the zone shown on the Channel page, and the one before; from the last round to the first. Three quick presses: three channels |
| Clicks another zone on the Channel page, then the up triangle | The radio goes into that zone, to its first channel |
| Types 449.545 in the box and presses Enter (or Tune) | The radio goes to its VFO on 449.545 MHz and shows it; the panel says VFO A. The microphone's button transmits on the same frequency |
| Types 300, then something that is no number | Nothing on the radio; a sentence at the foot each time |
| Starts the scan, types a frequency while it runs and clicks Tune with the mouse | The scan ends and the radio goes to the frequency typed, not to a channel the scan was passing (trap 68: this cannot be run here) |
| Presses the up triangle, the down, the up, quickly | The radio ends one channel up; nothing is said at the foot of the Channel page, and the mark in the list does not jump about |
| Clicks FM, FMN, DMR on the card, and the mode flag on the glass | The radio's screen shows the new mode each time, and its voice says it if the voice is on. The knob turned away and back: the channel has its own mode again |
| Clicks the power flag on the glass, several times | 25W, 40W, 100mW, 250mW and on round; the radio shows its own power notice each time, and the figure on its screen agrees |
| Drags the squelch, clicks its track, uses the arrow keys on it | The radio shows its squelch notice; the figure beside the slider is the radio's. Left or Right pressed on the radio moves the slider within a second |
| Goes to a DMR channel | The slider is dim and says "FM only" |
| Tries any of these with a menu open on the radio or a number half typed on it, while it scans (a tune and a change of channel are the exceptions: they end the scan), while it transmits, with the monitor button held | Nothing changes on the radio; a sentence says why and what to do |
| Switches the radio off and on after all of that | Every channel as the codeplug has it. The VFO keeps the frequency tuned, as it does after one typed on the radio |
| Watches for anything odd on the radio while clicking | A change of mode starts the radio's channel screen again, as leaving a menu does: whether that can be heard in the audio, or seen as a flicker, is not known (section 11) |

**1.6: result, 6 December 2026.** The user sent two pictures of 1.6 on their PC, connected (Heard, 79 stations; Messages, a conversation with W7MOT-3), the panel showing FMN and 40W with the channel keys beside it, and asked for the changes of 1.7. They reported no fault. Whether the radio has the firmware of 1.6 (link version 5) and whether the card, the flags and the channel keys were tried was not said, nor anything about the three readings of the request (7.3).

**1.7: what the user looks at.** The program alone: no new firmware, and it works with the firmware of 1.6 as 1.6 did. The firmware was built again all the same (V5 at 12:39 on 6 December 2026, commit stamp `22a23f+`), with only the radio's own manual changed, to say OpenGD77 Companion; flashing it is not needed for the program.

| The user does | It should |
|---|---|
| Starts `OpenGD77-Companion.exe` | Its title bar and the band say OpenGD77 Companion 1.7. The stations heard, the conversations and the settings of 1.6 are all there. The Details page says the data folder was renamed |
| Starts it again, or starts the old `APRS-Companion.exe` while it runs | "The companion is already running." Only one copy runs |
| Looks at the band, connected | TYT MD-9600 in green over the callsign, where CONNECTED was. SCANNING while the radio scans |
| Opens the Details page | A line Model: TYT MD-9600 |
| On Messages, types a word from a message in Search the messages | Only the conversations with that word in a message or the callsign; the word marked yellow in each row, a "1 found" tag. Escape empties the box and every conversation is back |
| Clicks one of them | The conversation, the word marked yellow in every message that has it, the newest in view; "· 1 found" over it |
| Types a callsign, or part of one | The conversations with that station; the callsign marked |
| Presses Ctrl+F on Heard, Messages or Packets | The keyboard goes to the page's search box |
| Reads a found message higher up while a message arrives | The view stays where it is; the conversation's row says "1 new". A message from a station the search leaves out is listed all the same |
| Presses Escape in the search box | Every conversation is back, and the open one goes to its newest message |

---

## 9. Release

*Decided by the user, 6 December 2026:* the program is published in **a public repository of its own**, <https://github.com/kkendall99/OpenGD77-Companion>, its first release **1.7**, and its download **one zip holding `OpenGD77-Companion.exe` and nothing else**, as the firmware's downloads are one zip for each image.

1. Raise `Program.Version` and the assembly version in `app/Program.cs`, add the version to `CHANGELOG.md` and, where it names the version, `README.md`; commit.
2. `./release.sh`. It refuses to run with changes not committed, runs the tests, builds the program from clean and stages `release/OpenGD77-Companion-v<version>/`: the zip, `SHA256SUMS` of it, and `license.txt`, which has to travel with the program. It never overwrites a release already staged.
3. **The user runs the `.exe` from that zip on their PC, with the radio, and says it works.** Nothing is published before that.
4. Tag the commit (`git tag -a v<version>`), push the branch and the tag, and attach the three files to a GitHub release of that tag.

The `.exe` inside the zip keeps one name from version to version, so that a new one dragged over the old one replaces it and a taskbar pin still finds it.

Windows shows "Windows protected your PC" for an unsigned program downloaded from the internet; the README tells the reader to click **More info**, then **Run anyway**. Signing the program would remove that step; it costs a certificate, and has not been decided.

The program needs firmware with the USB link. The firmware's release v1.2, published with 1.7 on 6 December 2026, is the first to have it.

---

## 10. Progress

| Step | State |
|---|---|
| Assessment: is it possible | Done, 5 December 2026. Yes (section 2) |
| This plan | Written, 5 December 2026 |
| Toolchain for the Windows program | Proved to build, 5 December 2026 (7.1) |
| 1 Firmware link | Built and tested on this PC, 5 December 2026 (section 5) |
| 2 `radiosim` | Built, 5 December 2026 (section 6) |
| 3 `companion/core` | Built, 5 December 2026. 162 checks pass, against the firmware through `radiosim` (7.4) |
| 4 Window, first hand-over | **Works on the user's radio**, 5 December 2026 (section 8) |
| 5 Messages and the user's additions, second hand-over | Built and tested on this PC, 5 December 2026: firmware link version 2 (PC test section 13), companion 1.1 (420 checks). **Waiting for the user**: flash, run, report (section 8). |
| The new look, version 1.2 (7.5) | Built 5 December 2026; every page seen here through the preview (7.6) at 100% and 150%; 420 checks pass. **Running on the user's Windows PC, 6 December 2026** (their picture of the Messages page, connected to the radio; section 11 says what it shows and what is still unreported). |
| Stop trying and Delete conversation, version 1.3 (7.3) | Built 6 December 2026; 478 checks pass; the new code read by a second reviewer and its eight findings fixed (7.4); the Messages page seen through the preview at 100% and 150%, the button pressed there. **Waiting for the user** to try it on Windows (section 8). |
| The radio's panel, version 1.4 (7.3) | Built 6 December 2026: firmware link version 3 (PC test section 14), companion 1.4 (560 checks); the new code read by a second reviewer and its findings fixed (7.4); the panel seen through the preview at 100%, 125% and 150%, in a short window and a full one, in six states. **Running on the user's radio and PC, 6 December 2026** (their picture, section 8): one fault reported, FM shown for a 12.5 kHz channel, put right in 1.5. |
| The scan keys, FMN and the bluer band, version 1.5 (7.3) | Built 6 December 2026: firmware link version 4 (PC test section 15), companion 1.5 (654 checks); the new code read by a second reviewer, three times, and its findings fixed (7.4); the band seen through the preview at 100%, 125% and 150% in 47 pictures, the keys pressed there. **Running on the user's radio and PC, 6 December 2026** (their picture of the Channel page, section 8): no fault reported; whether the scan was tried was not said. |
| The radio set by hand, version 1.6 (7.3) | Built 6 December 2026: firmware link version 5 (PC test section 16), companion 1.6 (792 checks); the new code read by two reviewers, the window and the firmware apart, and their findings fixed (7.4); the window seen through the preview at 100%, 125% and 150% in 70 pictures. **Waiting for the user**: flash, run the new program, report (section 8), and say whether the power's steps, the word FMN and the VFO without a shift are what was meant (7.3). |
| The new name, the model and the Messages search, version 1.7 (7.3) | Built 6 December 2026, no new firmware (the radio's manual was changed to the new name, and built); companion 1.7 (833 checks); the window seen through the preview at 100%, 125% and 150%. **Run by the user on Windows, 6 December 2026**, who reported it working and asked for it to be published (section 9) |
| 6 Release | **Released 6 December 2026**: 1.7, tag `v1.7` at commit `833f5f6`, <https://github.com/kkendall99/OpenGD77-Companion/releases/tag/v1.7>, the zip downloaded again and its SHA-256 checked. With it the firmware's v1.2, the first release with the link: tag `v1.2` at commit `5cff43c`, <https://github.com/kkendall99/OpenGD77-MD9600-KD7YCX/releases/tag/v1.2>. The user ran the 1.7 `.exe` and asked for both to go out. The v1.2 image was not flashed first: it differs from the link-5 build only in its version, its commit and its build time, compared byte for byte. Link version 5 (the card, the flags, the channel keys) has not been reported tried on the radio |

---

## 11. Open decisions and unknowns

**The user's to decide:**

1. Whether to sign the program, so that Windows does not warn about it (section 9). Where it is published was decided on 6 December 2026: its own repository, OpenGD77-Companion, from 1.7, one zip holding the `.exe`.
2. The firmware version number that carries the link. Decided: v1.2, released with 1.7 on 6 December 2026; the program asks for "v1.2 or later" (3.2).
3. Whether to try an existing APRS program at the first hand-over.
4. **Three readings of the request for 1.6** (7.3): the power flag goes round the radio's nine settings, where the request says 5 W a click; the narrow mode reads FMN, where the request says NFM; a frequency typed in goes to the VFO with no repeater shift and no tone.

**Unknown until tried:**

| Question | How it gets answered |
|---|---|
| Does the name rule of 3.1 find the port on the user's PC, and does WMI answer there | First hand-over, Details page: it lists every port, its device name and its device ID |
| Does reading and writing the port with the Windows calls work with the OpenGD77 driver, and does pulling the cable end the link cleanly | First hand-over |
| Why the COM number changes on every plug-in. The radio reports a fixed serial number, which normally makes Windows keep the number | Not needed for the design. The Details page shows the device ID |
| How often a packet on the air is actually decoded | The `heard` and `good` counters in `INFO` |
| What the CPS sends when it connects, when it sends `C` 7, and whether stray bytes upset it | Its source is not in this workspace. The pause of 4.3 does not depend on `C` 7: 10 seconds of CPS quiet also end it |
| Whether the user's radio has the GPS fitted | Only matters for the NMEA clash in 2.5 |
| Whether APRSIS32, PinPoint or YAAC work with the **USB KISS** setting | Trying one. None has been tested against this radio |
| Real stack use with 1,048 bytes less RAM (6,716 free) | Never measured (dev-instructions 3.3) |
| Does `SELECT` change channel on the real radio as the knob does: the right channel in a zone sorted by distance, the screen redrawn, the setting saved a little later, a scan stopped | Second hand-over. `aprsKissRadio.c` is not in the PC test |
| Is the list of screens `SELECT` may leave (4.2) right: too short refuses for no reason, too long loses someone's unfinished work | Second hand-over, and use |
| The sound and the taskbar flash on a message, the window's layout at the user's screen scale | Second hand-over |
| Do the lights and the meter follow the real radio: is the green light the squelch in every case (DMR, a tone squelch, a scan), does `trxGetRSSIdBm()` agree with the radio's own meter screen on both bands, is the red light on for the whole of a packet | The hand-over of 1.4. `kissRadioMeter()` is not in the PC test |
| Does a `STAT` up to ten times a second disturb anything on the radio: its audio, the decoder's share of packets, the keys | The hand-over of 1.4, and use: compare `heard` and `good` on the Details page with what they were |
| Does the panel draw on Windows as in the preview: the dots and segments sharp, the lights' glow, no flicker while the bar moves | **Partly answered, 6 December:** the user's picture of 1.4 on Windows shows the panel as in the preview, with the name, the frequency, both flags and the meter's figure. A still picture says nothing about flicker, and the lights were dark in it |
| Does the scan worked from the PC behave on the radio as its own keys do: `SCAN start` from the channel screen and from a menu that may be left, the radio's screen showing the scan, `SCAN stop` leaving it on the channel, nuisance taking the channel out and going on, continue going on without it stopping again at once on the same signal, the scan modes hold, pause and stop | The hand-over of 1.5. `kissRadioScan()` and the three scan functions of `uiChannelMode.c` are not in the PC test: the test's scan is a stand-in |
| How fast the real scan goes, and whether an `INFO` four times a second while it runs slows it, or the radio's keys | The hand-over of 1.5: scan a zone with and without the program connected |
| Does `scan=2` come exactly when the radio's own screen shows the scan held on a channel, in each scan mode; in stop mode the radio ends the scan on the first signal, and the program should then show it ended | The hand-over of 1.5 |
| Is the width right on the real radio: `bw` is what `trxGetBandwidthIs25kHz()` says, and the channel list's is the codeplug's flag. A channel whose width was changed on the radio without saving shows the new width on the glass and the old one in the list | The hand-over of 1.5: the channel of the user's picture must say FMN |
| The three keys on Windows: drawn over the band without flicker when the meter moves, their corners showing the panel, the tips (and whether a tip covers the key under it), the pointer lighting a key (the preview's pointer cannot: trap 43) | The hand-over of 1.5 |
| The keys with the keyboard on Windows: Tab reaching them, Space and Enter pressing once when let go, a double-click counted once. All of it is the keys' own code (`RadioKey`), read by the second reviewer and never run: the preview presses a key through its click and has no keyboard | The hand-over of 1.5 |
| Companion 1.4 with the new firmware: a scan started on the radio would write a line to its Details page four times a second, and turn its band amber for every DMR channel passed. 1.4 was never published, and the two halves are handed over together | Only if someone flashes without taking the new program |
| Is the band's new blue enough on the user's screen, where the old one could hardly be told from black | The hand-over of 1.5. It is two lines of `Theme.cs` (`Ink`, `InkFar`). **6 December:** the user's picture of 1.5 shows the new band; they said nothing about it |
| Do `MODE`, `POWER`, `SQUELCH` and `TUNE` do on the real radio what its keys do: the mode changed and the receiver following (FM to DMR and back, 25 to 12.5 kHz), the channel's own mode back after the knob, the power per channel or for the radio as the keys choose, the squelch notice, the VFO tuned and saved with the settings, nothing written to the codeplug | The hand-over of 1.6. The four functions of `aprsKissRadio.c` are not in the PC test: read by a second reviewer against the screens' own code, never run |
| Does starting the channel or VFO screen again for a change of mode disturb anything: a click in the audio, a packet being decoded lost, the screen flickering, the voice saying more than the mode | The hand-over of 1.6 |
| Are the screens these requests refuse from, and the monitor button and the scan, the right list: refused too often is a nuisance, too seldom changes something under the person at the radio | The hand-over of 1.6, and use |
| The mouse on what 1.6 added, on Windows: one click on a row (and a double-click not switching twice), the hand pointer, a click on each flag of the glass and the flag darkening under the pointer, the slider dragged and let go outside it, Enter and Escape in the frequency box without a bell, Tab through the card | The hand-over of 1.6. All of it read by the second reviewer, none of it run: the preview has no pointer and no keyboard |
| Does a squelch dragged quickly keep up on the real radio: each request is answered before the next goes, and the ones between give way | The hand-over of 1.6: drag from end to end and let go; the radio must end where the slider does |
| Companion 1.5 with the new firmware, and 1.6 with the firmware of 1.5 | The first works as before (a reader passes over `sq`). The second is in the preview: the card dim, a note, the channel keys and the one click working |
| How much the meter wanders on a quiet channel. Every change of a dB is a `STAT` and a redraw of the panel, up to ten a second; if the real meter never rests, the radio never stops sending. Harmless as far as is known, but a threshold of 2 dB in `kissStatSample()` would quieten it | The hand-over of 1.4: watch the bar on a quiet channel |
| What the CPS makes of a `STAT` it did not ask for. The companion says `BYE` when it closes; a program that is killed, or whose link thread is stuck, does not, and the radio then goes on for up to 35 seconds. The CPS's own `C` 0 or `C` 254 ends it | Not known: closing the program in Task Manager and opening the CPS at once would show it |
| The 1.2 look on real Windows: text in Segoe UI as Windows draws and measures it, the dark title bar, the grey words in empty boxes, the icon, flicker or slowness on an old PC | The user running 1.2. The preview runs on Mono with a look-alike font (7.4). **Partly answered, 6 December:** the user's picture of the Messages page on Windows shows the dark title bar, the icon in the window's corner, Segoe UI laid out as in the preview with nothing cut off, the grey words in the empty message box, the radio connected on "APRS, 144.390 MHz" and a test message gone out five times. The other pages, the mouse and the keyboard have not been reported on, and the user has not yet said what they think of the look |

---

## 12. Traps

Known before starting, with how each was met. Those found while building are at the end.

1. **The COM number is not fixed.** Section 3.
2. **The USB ID does not identify the MD-9600.** Every STM32 OpenGD77 radio has it. Ask the radio.
3. **The name in Device Manager comes from the driver.** The program matches on it all the same, by the user's decision (3.1); it depends on the OpenGD77 driver being installed.
4. **`CDC_Transmit_FS()` answers busy for ever when no program is reading the port.** Never wait on it. Try for a moment, then drop the packet and count it.
5. **`USB_DEBUG_printf()` is not the way to send.** It puts a 2,048-byte buffer on a stack that has under 8 KB in all, and it ignores a busy answer.
6. **`CDC_Receive_FS()` is an interrupt.** No transmitting, no flash, no display from there.
7. **`aprsSendInfoField()` blocks for up to two seconds.** Fine for a key press, wrong for a link that must keep answering.
8. **`enqueueBit()` drops bits silently.** An oversized packet would go out cut short, and no receiver would accept it. Refuse it instead.
9. **An unplugged serial port can crash a .NET Framework program** from a background thread inside `SerialPort`, after the device has gone. It is a long-standing weakness of that class. Met by not using `SerialPort` (7.2). Still have the user pull the cable at the first hand-over.
10. **A KISS frame doubles in the worst case.** Size buffers for the escaped length.
11. **New variables start at zero** and menu rows are 16 characters or fewer (dev-instructions 3.3 and 5.3). "USB KISS" fits.
12. **Message ids from the PC and from the radio must not collide.** Section 7.3.
13. **`System.Windows.Forms` has a `LinkState` type of its own.** The core's link state is `LinkPhase`.
14. **`usbd_cdc_if.c` has Windows line endings.** An edit that writes it back with Unix ones turns a 13-line change into a 1,100-line diff. Check with `file` before committing.
15. **The HELLO session outlives a long test.** The PC test's busy-channel case runs past the 35-second session; a later case that needs the session must say `HELLO` again.
16. **The window must never wait for the link's thread.** That thread holds its lock through a WMI lookup (seconds, or for ever on a damaged WMI) and a port write (up to a second). The window reads a copy of the link's state made after each pass, the WMI query has a 5-second limit, and closing gives up waiting after a second. Found by the second reader of the Windows code, with a font made from a list not yet placed (the system's small default) and a window created before its size was set (not centred).
17. **The radio keeps one of the PC's messages at a time** (`kissCtl`, 48 bytes). A second arriving before the main loop has read the first is dropped without a word. Met by the companion asking one question at a time, 100 ms apart at least, and asking again when no answer comes (4.2). A test that sends two messages must leave a gap between them, or it tests nothing.
18. **Changing channel belongs to the main loop, and only from screens that hold nothing unfinished.** The USB interrupt only stores the message; `SELECT` is acted on by `aprsKissTick()`, and changes screen only with `menuSystemPopAllAndDisplaySpecificRootMenu()`, as the hotspot does. An open menu, a dialog or a message half typed on the microphone is never thrown away: the PC is told "menu open". No flash write while the link waits: the settings are saved by the main loop later, as after a turn of the knob.
19. **A list must not stall the radio when nobody reads it.** Each line waits its turn behind more urgent output, and the whole list is given up when the PC stops collecting.
20. **A control's own methods run before its constructor has finished.** Setting `Height` in a constructor calls `OnResize` at once, before the lines below it have made the control's parts. `InputBox` crashed the program at start this way; the build said nothing, the preview said so on its first run. A layout method checks that its parts exist.
21. **Mono measures text narrower than it draws it in a window**, unless it is given the window's own drawing surface. Every word sized by its measure lost its end in the preview ("Posi…"). Windows measures as it draws. The preview puts its own measurer in (`Theme.Measurer`); the program is not changed for it. Do not "fix" a cut-off word seen only in the preview by adding pixels in the program.
22. **A minimum window size can be larger than the screen.** 780 by 540 at 150% is 1170 by 810, more than a 1366 by 768 laptop has. The minimum is capped at the screen's working area.
23. **The preview's pointer rests in the middle of its screen**, over the lists, where it lights a row and holds the list still as it would for a person reading. The preview keeps it in a corner while it takes its pictures (`PointerAway`).
24. **Being asked to close is not closing.** Windows asks every window before a shutdown, and the shutdown can then be cancelled; `FormClosing` has run, the window lives on. Save in `FormClosing`, stop the link and the timers only in `FormClosed`.
25. **A double-click on a button is two presses.** Whatever a button does must be harmless done twice at once: **Send** with an empty box does nothing, without a word.
26. **A click gives a control the keyboard before it presses it.** Anything done when a control gets the keyboard (scrolling it into view) happens under the pointer, between the button going down and coming up, and the click lands on whatever is there now. Such things are done only when no mouse button is down.
27. **A control on a page that is not showing says it is not visible**, whatever it was last told: `Visible` reads false while any parent is hidden. Code that lays out by reading `Visible` (is the scroll bar there, is the button there) gets the wrong answer whenever something changes while another page is in front. Keep the answer in a variable of your own: `deleteOffered` in `MainForm.Messages.cs`, `scrolls` and `shown` in `ChatView.cs`.
28. **A right-click on a child control opens its parent's menu** when the child has none of its own, and the parent never saw the mouse go down. A menu that is "about the thing under the pointer" must be told by the child what that is: the Stop trying buttons set `ChatView.Pointed`.
29. **A control that goes away while it has the keyboard hands it to the first control on the page**, and the next Enter presses that. Say where the keyboard goes before removing it. And a button pressed with Enter acts when the key goes down: if what it does moves the keyboard into a box where Enter means something, the key still held down does that too.
30. **Unasked-for messages on a port the CPS shares.** `STAT` is the first thing the radio sends several times a second without being asked. It goes only in a `HELLO` session, never within a second of a CPS request, and the companion says `BYE` when it closes, so that a program opened next finds the port quiet. A new message of this kind needs the same three things.
31. **What comes behind the answer to `HELLO` in the same read was thrown away.** The connect step returned as soon as it saw `INFO`; the `STAT` right behind it was lost, and the panel had no meter until something changed. Seen in a preview picture, not in a test. The frames after `INFO` are now handled as a connected radio's.
32. **A "has it changed?" that forgets as it answers must be asked once.** `RadioDisplay.SetMeter` stepped the meter, which asked and so cleared the question, then asked again and always heard no: the panel was never drawn again when a light changed. The tests of the core could not see it; the preview's pictures did, with the red light dark in a picture of transmitting.
33. **`pcAwaitText(ms)` in the PC test runs ms + 1 passes.** Counting what happens in a length of time with it counts too much (39 where 20 was the rule). `pcCountStats()` runs exactly the passes it is asked for.
34. **A peak alone holds a reading that has gone.** Sending the strongest reading since the last `STAT` is right for a burst and wrong for a fall: the strongest reading of a quiet moment equals the last one sent, so nothing was due and the PC went on showing the signal for a second. The last reading is compared too.
35. **An empty rectangle handed to `Invalidate` means the whole control.** A rectangle that is "nowhere" must not be passed on: `HeaderBar.PanelShown` is asked first.
36. **The preview's screen is smaller than the window at 125% and 150%.** The window is cut down to it, the band takes its short form, and the full band at those sizes is never seen unless a larger screen is started (7.6). The name's dots at 125% were wrong only in the short form, and were found by arithmetic, not in a picture.
37. **The companion's own radio-information read is a CPS request to the radio.** Anything the radio holds back "after a CPS request" is held back at every connect. A `HELLO` ends it.
38. **The radio's Up key during a scan is not "continue".** It goes to the next channel of the zone whether or not the scan would visit it (skipped channels, the nuisance list). What goes on with the scan is the nuisance key's own last two lines: the timer set to `SCAN_SKIP_CHANNEL_INTERVAL` and the state back to scanning. `uiChannelModeScanMoveOn()` is those lines, with and without the entry in the nuisance list.
39. **A request that is about "the channel the scan stands on now" must not be asked twice.** Asked again three seconds later, an unanswered `SCAN nuisance` could take out the next channel the scan stops on. Start and stop are harmless twice, and are asked again.
40. **Told "stopped", the program must already know where.** When the scan's state changes the radio sends the `INFO` for the channel first and the `STAT` behind it; the other way round, the keys would light for a channel the glass does not show yet.
41. **A channel that is gone in a moment must not change the whole band.** A DMR channel turns the band amber with a sentence about APRS needing FM. While a scan passes DMR channels that would flash four times a second, and take the panel and its keys away each time: the status line says "scanning" for as long as the scan lasts, and names no channel.
42. **A strip that is as high as its words must not be measured while it is hidden, nor from inside the layout that gives it its width.** The sentence under the band was first measured at the width a hidden panel has (200 pixels: eleven lines), and its strip stayed that high after the window had laid it out, 220 pixels of nothing over the page. Seen in the preview's first picture of it. The window now shows the strip first, lets itself be laid out, then measures (`FitScanNote`), and does so again on every resize.
43. **A picture of something that blinks shows whichever half it catches, and the preview's pointer lights nothing.** Three pictures taken at chosen moments all caught the SCAN flag unlit, which looked like a blink that never lit; three at other moments all caught it lit. The preview now waits for the half it wants (`ShotWithFlag`). And moving the pointer over a control on the screen that is not there brings no "pointer came in" to the control, so the look of a key under the pointer has not been seen anywhere.
44. **A key that changes its meaning must count a double-click as one press.** Trap 25 says a button must be harmless pressed twice. A key that reads SCAN, then STOP, is the opposite of harmless: the second click of a double-click, 100 ms after the first, found it already reading STOP. Windows says which press is the second of a double-click (`e.Clicks` of the mouse-down) and the key drops it; `HeaderBar.OnKey` also passes over a second press of the same key for a little longer than a double-click lasts, for the hand that moved four pixels between the two, which Windows then counts as two clicks. That time rule, written first as a rest for all three keys after any press, swallowed presses that were meant (Nuisance a moment early, then again when the scan had stopped): it now follows only a press that went to the radio, and only for its own key. A held Enter is the same fault thirty times a second, so the keys act when the key is let go.
45. **A thing that takes the panel out of the band takes the keys with it.** The DMR sentence did, since 1.4: nobody could start the scan again after stopping it on a DMR channel, and a zone of DMR channels had no Scan key at all. Found by the second reviewer running the core against `radiosim`, one stop in five landing on the DMR channel. What must stay reachable has to be looked for in every state the band has, not only the one being built.
46. **Two things that describe one moment reach the window apart.** The status line and the radio's `INFO` are posted separately, and the window's copy of the link is made after the pass that posted them. Anything decided from both ("it is on DMR": the status says attention, the last `INFO` says FM) is wrong for a moment, and what is wrong for a moment in a layout hides a control and takes the keyboard from it. Decide from one of them.
47. **A strip that comes and goes moves everything under it.** The sentence under the band is 58 pixels of page pushed down, then let up twelve seconds later, at a moment nobody chose: a double-click on a row lands a row off, and on the Channel page that is another channel. The lists already hold still under the pointer for this reason (7.3); the strip now waits for the pointer to be elsewhere or at rest (`PageMayMove`). A longer sentence put into a strip that is already showing moves the page by a line just the same, and waits just the same.
48. **"The radio is on that channel already" is not true of a radio that scans.** It is there for a moment, or until the signal ends. Asked to switch to the channel the scan stands on, the program now passes the request on, which ends the scan there.
49. **A click on a key takes the keyboard, and "back to the page" is not where it was.** The first fix sent the keyboard to the page's list after a click on a key. Someone half way through a message clicked STOP and typed on: the letters went to the list of conversations, and Delete there asks whether to delete one. The keyboard goes back to the control that had it. And a `TextBox` given the keyboard by the program selects all its text, when nothing has been selected in it since its text was last set: the letter typed next replaces the lot. `GiveKeyboardBack` first makes the selection the box already has, which counts.
50. **`Environment.TickCount` goes negative after 24.9 days, and `now - then < limit` is then true for the next 24.9.** Written that way, the keys' rest after a press would have passed over every press from the 25th day after the last one, for the rest of the month, with nothing said: a program left running in the shack is exactly where that happens. The window now keeps time with `Clock.Now`, a count that neither wraps nor goes back; the core's `MeterMotion`, which is handed the tick count, takes the difference as a number without a sign (a check fails without it). Found by the second reviewer, who ran the expression.
51. **A number added to a message later will one day be one this program does not know.** `scan` has three values now. A reader that clamps a fourth to the nearest one it knows would call it "stopped on a channel" and light Nuisance and Continue; it is read as a scan that moves, which offers nothing but Stop.
52. **A request that says "the next one" cannot be asked twice.** The companion asks again when an answer is lost. "The next mode" asked twice is two modes on; "FMN" asked twice is FMN. Every request of 1.6 names where the radio is to end up, and the going round is done on the PC.
53. **Going round on the PC from what the radio last said loses quick clicks.** The radio's account of a change comes a moment behind its answer, and the window looks at intervals. Two clicks on the power flag a fifth of a second apart both started from the old setting and asked for the same new one; three presses of channel up moved one channel. What was asked is kept (`Asked<T>`) until the radio shows it, refuses it, or four seconds have gone, and the next click goes on from there.
54. **A slider asks for every step it passes.** Twenty requests for one drag, each answered before the next goes, and the radio trails seconds behind the hand. A setting still waiting gives way to a newer one of its kind. But the newest must not be dropped as a copy of the one the radio already has: with 5 gone out and 6 waiting, a second 5 replaces the 6, and then goes out, or the radio ends on 6.
55. **Requests go in the order they were asked.** A change of mode waits for a packet of ours to leave; a power asked just after could go first. But a squelch asked just after a click on a channel is meant for the new channel, and nobody clicking can tell which requests would overtake which. None does.
56. **Words that say what happened are still there when it is no longer so.** "The radio has a menu open" stood at the foot of the Channel page under a radio that was scanning; "Type a frequency…" after the radio had been moved with a key of the panel. Seen in the preview's pictures, not in a test. What came of a request is now taken away when the radio is no longer as the request left it. How it left it is read a second after the words were said, because the radio's own account comes behind its answer: compared at once, every "The radio is now on …" would take itself away.
57. **A row left marked says "here" when the radio is elsewhere.** With one click to switch, the marked row and "on now" are the same thing to the person looking. The mark follows the radio, and no row is marked when the radio is on none of them (its VFO, another zone, a scan on the move); after a refusal it goes back to where the radio is.
58. **The monitor button puts back what it found.** It holds the squelch open and, let go, restores the state from before it was pressed, over a mode or a squelch changed meanwhile. The four requests are refused while it is held.
59. **A control that is dim must say why.** On a DMR channel the squelch slider was dim and nothing else: it reads as broken. It says "FM only" beside it.
60. **Two screens, one flag.** `uiChannelModeIsScanning()` and `uiVFOModeIsScanning()` both read `uiDataGlobal.Scan.active`. "Stop the channel's scan if it is scanning, then the VFO's" therefore always stops the channel's, and the VFO's stop, the only thing that takes the VFO out of dual watch or sweep, never runs: the VFO is left in that mode with no scan, its keypad dead and Up no longer scanning. Choose by the screen the radio is on, as the PTT does in `applicationMain.c` (`kissRadioStopAnyScan()`). The two lines had been in `SELECT` since step 5, and on the radio: nobody was in dual watch when they changed channel from the PC. Found by the firmware's second reviewer, reading the VFO screen's stop to the end.
61. **A thing that is clicked must not move when it is clicked.** A flag as wide as its word moves its neighbour when the word changes: "750mW" became "1W" and the mode flag was drawn where the power had been, under a pointer that had not moved, so the next click changed the mode. Each flag now has one width, the widest word it ever holds. Remembering which flag was last clicked would not do instead: an unsteady hand moves a few pixels between clicks, and is then truly on the other flag.
62. **"The same as one already waiting" is a copy only if it was asked just before.** Channel A, B, A are three changes. Compared with everything still waiting, the third was dropped as a copy of the first and the radio ended on B. A list is still asked for once however often it is wanted; a change is a copy only of the request right before it.
63. **What was asked must be remembered for as long as the asking can take.** Four seconds from the click was the rule; a request can be nine seconds in the asking and three quarters of a minute behind a packet of ours. The buttons sprang back to the old value, then forward again. It is remembered until the radio answers, then four seconds for the radio's own account.
64. **A box that follows the radio fights the person who has clicked into it.** Rewritten while it has the keyboard, the caret goes to the start, and what is typed next goes in front of what is there. A box rewritten while it has the keyboard has all its text selected, so that typing replaces it; once a key has been typed it is left alone until the frequency is tuned or Escape is pressed.
65. **A click on nothing must not unpick what the rest of the page works from.** A click under the last zone left no zone picked, no channels shown, and channel keys with nothing to step through. Such a list keeps its row (`DataList.KeepSelection`).
66. **Every "bring it into view" needs the pointer check, not only the one that was thought of.** `FollowRadioInList` held the list still under the pointer; `FillChannels`, three lines away, scrolled it. One function now answers "is the pointer on the list" for both.
67. **Digits half typed on the radio are unfinished work too.** A channel number on the channel screen ("Goto 12") or a frequency on the VFO screen is lost, or left to show up stale later, when the PC starts the screen again or takes the radio elsewhere. The PC is refused (`typing`) as it is for a menu, and told that Back clears them.
68. **A button pressed with the mouse has the keyboard before it is clicked.** The press moves the keyboard to the button; the click comes when the mouse button is let go, a tenth of a second later. The frequency box gave up what was typed in it when it had lost the keyboard and the radio moved, and a radio that scans moves four times a second: one click on Tune in three would have tuned the radio to a channel of the scan, and said so in green. What is typed now stays while the Tune button has the keyboard, and a move of the radio counts only from when the box was left. Found by the window's reviewer on the second read, in a fix made for the first.
69. **Two askings of one thing need two answers.** The window kept the changes of channel still out in a set, by the place asked for. Channel up, down, up asks for the same place twice: the first answer took the entry away for both, the second was then taken for a click on the list and spoken of at the foot of the Channel page, and the mark in the list jumped to the channel between. The window now keeps, for each place, who asked each time in the order asked, and the link answers once for every asking, also for one it did not send because the same was already on its way (`Request.Copies`). Without that last part a count kept by the window would never come back to nothing, and the list would stop following the radio.

