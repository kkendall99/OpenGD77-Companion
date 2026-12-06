# OpenGD77 Companion

A Windows program for APRS with an OpenGD77 radio, over the radio's USB cable. The radio does the radio work: it hears and decodes the packets, and transmits. The program gives it a big screen and a keyboard:

- **Heard**: every station the radio hears, with how far away it is and in which direction.
- **Messages**: APRS messages to and from other stations, set out like a phone's text messages, with a search.
- **Packets**: every packet, as it was heard.
- **Channel**: the radio's zones and channels; one click puts the radio on a channel. A frequency, the mode (FM, FMN or DMR) and the squelch can be set from here too.
- **The radio's display** at the top of the window: the channel and frequency, a green light while receiving and a red one while transmitting, the signal meter, and Scan, Nuisance and Continue keys.
- Lists can be saved as CSV files for Excel.

For now it works with one radio: the **TYT MD-9600** running the [KD7YCX Edition firmware](https://github.com/kkendall99/OpenGD77-MD9600-KD7YCX). More OpenGD77 radios are meant to follow.

## What you need

- A PC with **Windows 10** (version 1903 or later) or **Windows 11**. Nothing else to install.
- A **TYT MD-9600** with the **KD7YCX Edition firmware, version 1.2 or later**: that is the version with the USB link this program talks to. Get it from the [firmware's releases](https://github.com/kkendall99/OpenGD77-MD9600-KD7YCX/releases).
- The radio's **USB cable**, and the **OpenGD77 driver** that the OpenGD77 CPS installs. If you have flashed the firmware from this PC, you already have it.

## Installing

1. Open the [latest release](https://github.com/kkendall99/OpenGD77-Companion/releases/latest) and click **OpenGD77-Companion-v1.7.zip** (the number may be higher) to download it.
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

The radio keeps doing everything it did before: it still decodes, logs and beacons as set up in it.

If the program does not find the radio, the words at the top say why, and the **Details** page lists every port it looked at and what each one answered. **Copy everything** on that page puts it all on the clipboard, to paste into an e-mail when asking for help.

## Building it yourself

The program is C# for .NET Framework 4.8, built with the `dotnet` SDK, on Windows or Linux:

```
cd app && dotnet build -c Release          # bin/Release/net48/OpenGD77-Companion.exe
cd test && dotnet run -c Release           # the tests; ends with ALL PASSED
./release.sh                               # a release: the zip, SHA256SUMS and the licence, in release/
```

The tests' last section talks to the radio's own firmware code, built for the PC. It runs when the firmware's source is beside this folder, or when `OPENGD77_FIRMWARE` names a clone of [OpenGD77-MD9600-KD7YCX](https://github.com/kkendall99/OpenGD77-MD9600-KD7YCX); otherwise it is left out, and the tests say so.

How the program is built, the link between radio and PC (a KISS modem with a few messages of its own), and what has been tested are in [docs/development.md](docs/development.md). [CHANGELOG.md](CHANGELOG.md) has each version.

## Licence and credits

By KD7YCX. Under the OpenGD77 licence: free to use, share and change, **no commercial use**. The full text is in [license.txt](license.txt).

The small font of the radio's display drawn in the window comes from the [OpenGD77](https://www.opengd77.com) firmware, by Roger Clark, VK3KYY / G4KYF, and Daniel Caujolle-Bert, F1RMB.
