# OpenGD77 Companion

A Windows program for APRS with your radio, over the radio's USB cable. The radio does the radio work: it hears and decodes the packets, and transmits. The program gives it a big screen and a keyboard. It can also play what the radio hears on the PC's speakers, record it, and work the radio's channels and scan from the PC.

> [!IMPORTANT]
> **It works with one radio so far: the TYT MD-9600.** Support for more radios is on the way.
>
> **The radio must run our firmware, the [KD7YCX Edition](https://github.com/kkendall99/OpenGD77-MD9600-KD7YCX/releases).** It does not work with TYT's own firmware, or with the standard OpenGD77 firmware: the link between the radio and the PC is only in the KD7YCX Edition. Flash the radio with it first ([how to](https://github.com/kkendall99/OpenGD77-MD9600-KD7YCX#installing)).

![The OpenGD77 Companion with a TYT MD-9600: the radio's display across the top, and the Audio page playing back a recording of what the radio heard](docs/screenshots/overview.png)

*Above: the program at work with an MD-9600. The other pictures on this page show it with made-up sample stations.*

- [What it does](#what-it-does)
- [What you need](#what-you-need)
- [Installing](#installing)
- [Using it](#using-it)
- [Building it yourself](#building-it-yourself)
- [Licence and credits](#licence-and-credits)

## What it does

### The radio's display

Across the top of the window is a copy of the radio's display. It shows what the radio is doing, and its keys work the radio.

![The radio's display while receiving](docs/screenshots/display-receiving.png)

- **The channel**, with its number as the radio shows it (CH 14), **the frequency**, the mode (FM, FMN or DMR) and the power setting. On DMR also the **time slot** (TS1 or TS2): click it to change it.
- **RX and TX lights**: green while the radio receives, red while it transmits.
- **The signal meter.** While the radio transmits, it shows the power instead.
- **Click the mode** (FM) to go to the next one. **Click the power** (25W) to go to the radio's next power setting.
- **The up and down keys** go to the channel before or after, in the zone picked on the Channel page.
- **SCAN** starts the radio's own scan, and stops it. **NUISANCE** takes the channel it stopped on out of the scan. **CONTINUE** goes on scanning and leaves the channel in.
- **The loudspeaker key** (Listen) plays what the radio hears on the PC. The **knob** over it is the volume: drag it up or down, or turn the mouse wheel over it.
- **PTT**, at the far right: hold it down to talk on the radio from this PC, on FM or DMR. The radio transmits as if its own PTT were held, with its talk timer and time-out, and the key turns red. What it sends, a microphone or a sound file (MP3 or WAV), is set on the Settings page. A key pressed on the radio ends it at once.

| Talking from the PC (PTT) | Scanning, stopped on a channel | Listening on the PC |
|---|---|---|
| ![Transmitting from the PTT key: the red TX light, the power, and PTT lit red](docs/screenshots/display-transmitting.png) | ![Scanning: SCAN on the display and the STOP key lit](docs/screenshots/display-scanning.png) | ![Listening: the loudspeaker key and the knob lit](docs/screenshots/display-listening.png) |

### Heard

Every station the radio hears, newest at the top, with how far away it is and in which direction.

![The Heard page: every station the radio hears, with how far away it is and in which direction](docs/screenshots/heard.png)

- Click a column's heading to sort by it. Type in the search box to find a station or a word.
- A message for you is marked in orange.
- **Double-click a station** to see everything it sent: where it was, how fast it moved, its messages and its weather. **Send it a message** starts a conversation with it.
- **Save as CSV** saves the list for Excel.

![A station's window: everything it sent](docs/screenshots/station.png)

### Messages

APRS messages to and from other stations, set out like a phone's text messages.

![The Messages page: a conversation with another station](docs/screenshots/messages.png)

- **New message**, then the station's callsign and the message. Under each message you sent it says whether it was **Delivered**.
- A message nobody answers is sent again a few times. **Stop trying** under it stops that.
- When a message for you comes in, the program plays a sound and its button on the taskbar flashes. Both can be switched off on the Settings page.
- **Search**: each word typed is looked for in the callsigns and the messages, in any order, and marked in yellow.
- **Delete conversation** takes a conversation away (it asks first).

### Packets

Every packet the radio heard, as it was heard: when, from whom, through which digipeater, what kind and what it said. It has a search box and **Save as CSV** too.

![The Packets page](docs/screenshots/packets.png)

### Channel

The radio's zones and channels, and the radio set by hand.

![The Channel page: the frequency, mode and squelch in the bar at the top, the zones on the left, and their channels on the right with the Scan-skip boxes](docs/screenshots/channel.png)

- Pick a zone on the left. **One click on a channel** puts the radio on it. The channel it is on is marked **ON NOW**.
- **Frequency**: type one (for example 446.000) and press **Tune**. The radio goes to it on its VFO, simplex. The arrows beside it go up or down 0.01 MHz a click (0.1 MHz with Shift held).
- **Mode**: FM, FMN (narrow, 12.5 kHz) or DMR.
- **Squelch**: slide it. On DMR, **Time slot** takes its place.
- **Scan-skip**: tick a channel to leave it out of the radio's scan, so it is not heard or recorded while scanning.

Scan-skip is the one thing here that changes what is saved in the radio: the channel's skip setting, as the radio's own channel details would. Nothing else on this page changes the channels saved in the radio.

### Audio

Records what the radio hears, every time the squelch opens, and plays it back.

![The Audio page: a recording playing, and the list of recordings](docs/screenshots/audio.png)

- Press **REC**. While recording is on, the key is red and a **● REC** flag shows on the radio's display at the top, so you can see it from every page.
- **The list** shows when each recording was made, the channel, the frequency, the mode and how long it is. Click a heading to sort by it.
- **Play**: double-click a recording, or use the keys on the deck: back to the one before, play or pause, on to the one after. When one ends, the next one plays. The knob on the deck is the volume for playing.
- **Channel**: show only one channel's recordings, or All. Recordings made on the VFO are under DMR, VHF and UHF.
- Each row has a **Download** key, to save that recording where you like, and a **Delete** key.
- **Tick boxes** to delete many at once: the box in the heading ticks them all, then **Delete selected**.
- **Skip APRS**, in the bar over the list, skips the short bursts of a packet. **Shortest** skips anything shorter than the length it shows. Recordings stay until you delete them.
- The recordings are ordinary sound files (WAV) that any PC can play. **Open the folder** shows them.

### Settings and Details

**Settings**: miles or kilometres, the sound when a message arrives, the radio's sound on the PC (the same Listen switch and volume, and **Soften FM sound**), talking on the radio from this PC (the microphone or sound file, and the level), where this station is for distances, and where the program keeps what it saves.

**Details**: what the program found when it looked for the radio, and what has happened since. **Copy everything** puts it on the clipboard, to paste into an e-mail when asking for help.

## What you need

You need all of these. Without the KD7YCX Edition firmware on the radio, the program cannot talk to it.

- A PC with **Windows 10** (version 1903 or later) or **Windows 11**. Nothing else to install.
- A **TYT MD-9600**. No other radio works with the program yet; more are on the way.
- **Our firmware on it: the KD7YCX Edition, version 1.4 or later.** Get it from the [firmware's releases](https://github.com/kkendall99/OpenGD77-MD9600-KD7YCX/releases). TYT's own firmware and the standard OpenGD77 firmware will not work. Older versions of the KD7YCX Edition work too, with less: 1.3 without PTT, Scan-skip and the time slot; 1.2 also without the sound (Listen and the Audio page).
- The radio's **USB cable**, and the **OpenGD77 driver** that the OpenGD77 CPS installs. If you have flashed the firmware from this PC, you already have it.

## Installing

1. Open the [latest release](https://github.com/kkendall99/OpenGD77-Companion/releases/latest) and click **OpenGD77-Companion-v1.10.zip** (the number may be higher) to download it.
2. Open the downloaded zip. Inside is one file, **OpenGD77-Companion.exe**. Drag it onto your Desktop.
3. Double-click it on the Desktop.
4. The first time, Windows may show a blue box, **"Windows protected your PC"**. That is because the program is new and not from a big company. Click **More info**, then **Run anyway**. Windows asks only once.

To have it on the taskbar: while it runs, right-click its button on the taskbar and choose **Pin to taskbar**.

There is nothing to uninstall: delete the file. What the program saved is in the folder the Settings page shows; delete that too if you want it all gone.

**Updating:** download the new zip and drag the new **OpenGD77-Companion.exe** over the old one, replacing it. Everything you had stays. If you used **APRS Companion**, as this program was called up to version 1.6: delete **APRS-Companion.exe**. The first start of the new one takes over everything the old one saved.

## Using it

1. Close the CPS, if it is open: only one program at a time can use the radio's cable.
2. Plug in the USB cable and switch the radio on.
3. Start the program. It finds the radio by itself; you never choose a COM port.

The top of the window says what it found. When the radio is connected it shows the radio's model, its callsign and its display. Put the radio on your APRS channel (144.390 MHz in North America), on FM.

The radio keeps doing everything it did before: it still decodes, logs and beacons as set up in it. Its own speaker plays as before too; its volume knob does not change the loudness on the PC, so you can turn the radio down and listen from the PC. Sound from the PC is never transmitted.

If the program does not find the radio, the words at the top say why, and the **Details** page lists every port it looked at and what each one answered.

## Building it yourself

The program is C# for .NET Framework 4.8, built with the `dotnet` SDK, on Windows or Linux:

```
cd app && dotnet build -c Release          # bin/Release/net48/OpenGD77-Companion.exe
cd test && dotnet run -c Release           # the tests; ends with ALL PASSED
./release.sh                               # a release: the zip, SHA256SUMS and the licence, in release/
```

The tests' last section talks to the radio's own firmware code, built for the PC. It runs when the firmware's source is beside this folder, or when `OPENGD77_FIRMWARE` names a clone of [OpenGD77-MD9600-KD7YCX](https://github.com/kkendall99/OpenGD77-MD9600-KD7YCX); otherwise it is left out, and the tests say so.

The pictures in this README come from the preview in [preview/](preview/): the program's own window against a pretend radio, run on Linux (see [docs/development.md](docs/development.md), section 7.6).

How the program is built, the link between radio and PC (a KISS modem with a few messages of its own), and what has been tested are in [docs/development.md](docs/development.md). [CHANGELOG.md](CHANGELOG.md) has each version.

## Licence and credits

By KD7YCX. Under the OpenGD77 licence: free to use, share and change, **no commercial use**. The full text is in [license.txt](license.txt).

The small font of the radio's display drawn in the window comes from the [OpenGD77](https://www.opengd77.com) firmware, by Roger Clark, VK3KYY / G4KYF, and Daniel Caujolle-Bert, F1RMB.
