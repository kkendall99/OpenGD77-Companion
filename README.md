# OpenGD77 Companion

A Windows program for APRS with your radio, over the radio's USB cable. The radio does the radio work: it hears and decodes the packets, and transmits. The program gives it a big screen and a keyboard, and shows the stations on a map. It can also play what the radio hears on the PC's speakers, record it, and work the radio's channels and scan from the PC. On DMR it shows who is talking and sends and receives text messages, and it puts the radio on the amateur satellites as they pass. It makes the radio a crossband repeater, and finds out what is being sent on a channel. It also sets up the radio: your callsign and DMR ID, zones, channels and talk groups.

> [!IMPORTANT]
> **It works with one radio so far: the TYT MD-9600.** Support for more radios is on the way.
>
> **The radio must run our firmware, the [KD7YCX Edition](https://github.com/kkendall99/OpenGD77-MD9600-KD7YCX/releases).** It does not work with TYT's own firmware, or with the standard OpenGD77 firmware: the link between the radio and the PC is only in the KD7YCX Edition. Flash the radio with it first ([how to](https://github.com/kkendall99/OpenGD77-MD9600-KD7YCX#installing)).

![The OpenGD77 Companion with a TYT MD-9600: the radio's display across the top, the Maps page around Phoenix with the stations heard on 144.390 MHz, and the panel of W7CGC-9 open at the right](docs/screenshots/overview.png)

*Above: the program at work with an MD-9600, on a real afternoon around Phoenix on 144.390 MHz. W7CGC-9's panel is open: it came through the digipeater W7MOT-3 (the dashed line runs from it to W7MOT-3), and it names a frequency to talk to it on, 446.300 MHz with a 100.0 Hz tone, ready for Tune radio. KC7HES, in red, has just been heard. The pictures of the map and of the Satellites page further down are real too; the others on this page show the program with made-up sample stations.*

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

- **The channel**, with its number as the radio shows it (CH 14), **the frequency**, the mode (FMW, FMN or DMR: FM 25 kHz wide, FM narrow, digital) and the power setting. On DMR also the **colour code** (CC1) and the **time slot** (TS1 or TS2): click either to change it (with Shift held, the colour code counts down). While the radio transmits, the frequency is the one it transmits on.
- **The offset and the PL tone**, between the frequency and the signal reading: OFFSET -0.600 over PL 100.0, or SIMPLEX and NO TONE. **Click either** to set them, on the VFO or on a channel: type the offset (in MHz or kHz, any value, + or -; empty for simplex), pick the **input tone** (the one the radio sends) and the **output tone** (the one it waits for), and press **Set**. A click on a tone opens the whole list, PL tones, DCS codes and DCS codes inverted, each a click away, with **None** for no tone. On a stored channel, Set saves them in the radio.
- **Talk around**, a tick in the same panel: when a repeater is down, the radio transmits on the repeater's output, where the others are listening, so you can go on talking directly. The display reads TALK AROUND while it is on. Untick it to go back; it also goes off when the radio goes to another channel. Needs KD7YCX Edition v1.10 or later.
- **Scan for the tone** (a tick beside each tone in the same panel): the radio tries each PL tone in turn while a signal breaks the squelch, then each DCS code, and stops on the one it hears. **Scan** beside the output tone finds the tone the repeater sends; beside the input tone, the one its users send it. Tick both and the output goes first (each on its own needs KD7YCX Edition v1.10 or later; the DCS codes need KD7YCX Edition 1.7 or later; 1.6 tries the PL tones only). A DCS code takes about two seconds of signal to be sure of, and all of them about half a minute. A code sent inverted is found by its other name, the two being one on the air (023 inverted is 047): the Channel page says both. On a stored channel the tone found is saved into the channel at once. It needs a station on the air: the display reads WAIT while there is none, and the scan goes on when one comes up.
- **RX and TX lights**: green while the radio receives, red while it transmits.
- **The signal meter.** While the radio transmits, it shows the power instead.
- **The radio's temperature**, at the right end of the meter's row (88°F): the figure of the radio's own Radio info > Temperature page. Over 50 °C (122 °F), where the radio's own thermometer blinks, the display turns red until the radio has cooled. Fahrenheit or Celsius is set on the Settings page. Needs KD7YCX Edition v1.9 or later.
- **On DMR, who is talking**: while a station talks, its callsign stands where the channel's name was, with its talk group and town on the small lines; on a stored channel the channel's name moves to where the frequency was. While nobody talks, the talk group the radio is on shows under the offset (v1.10). On a satellite, the satellite's name stands in place of VFO A.
- **Click a figure of the frequency** to count it up, or click with Shift held to count it down. A moment after the last click the radio goes to the new frequency on its VFO (this also stops a scan).
- **Click the mode** (FMW) to go to the next one. **Click the power** (25W) to go to the radio's next power setting.
- **The up and down keys** go to the channel before or after, in the zone picked on the Channel page.
- **SCAN** scans the zone picked on the Channel page, and stops the scan. **SKIP** takes the channel it stopped on out of the scan. While the radio scans, the **channel up and down keys** send the scan upwards or downwards, and on from a channel it stopped on, which stays in.
- **INPUT** puts the radio on a repeater's input, to hear a station directly; press it again to go back. It is bright on a channel with an offset. While it is on the radio also transmits on the repeater's output frequency, as with the radio's own reverse key (# held). Needs KD7YCX Edition v1.9 or later, as the scan's direction does.
- **The loudspeaker key** (Listen) plays what the radio hears on the PC. The **knob** over it is the volume: drag it up or down, or turn the mouse wheel over it.
- **The SQL key and its knob** are the radio's squelch: turn the knob to set it, press SQL to open the squelch and again to close it where it was.
- **PTT**, at the far right: hold it down to talk on the radio from this PC, on FM or DMR. The radio transmits as if its own PTT were held, with its talk timer and time-out, and the key turns red. With the radio's **PTT latch** on (Settings page, Transmitting), press it once to talk and once more to stop. What it sends, a microphone or a sound file (MP3 or WAV), is set on the Settings page. A key pressed on the radio ends it at once. PTT is dim while the radio cannot transmit: during a scan, or on a receive-only channel.
- **DECODE CHANNEL**, right of the display, finds out what is being sent on the channel: see [Decode Channel](#decode-channel).

| Talking from the PC (PTT) | Scanning, stopped on a channel | Listening on the PC |
|---|---|---|
| ![Transmitting from the PTT key: the red TX light, the power, and PTT lit red](docs/screenshots/display-transmitting.png) | ![Scanning: SCAN on the display and the SCAN key lit](docs/screenshots/display-scanning.png) | ![Listening: the loudspeaker key and the knob lit](docs/screenshots/display-listening.png) |

### Decode Channel

What is that signal? Press **DECODE CHANNEL**, at the top on every page, and the program listens to the channel the radio is on, finds out what is being sent, and decodes it. Needs KD7YCX Edition v1.11 or later.

- **It finds by itself**: APRS and other packets, DTMF, Morse, SSTV pictures, weather alerts (the data before a NOAA alert, with the kind of alert, the counties and until when), DMR, and FM voice.
- **Text** appears at the right as it is decoded, each line with its time. Select and copy what you like, or press **Save text**. An SSTV picture is drawn under it as it comes in.
- **Voice**, FM or DMR, plays on the PC. **Mute** stops the sound; the decoding goes on. The buzz of data is not played.
- **The left side** names the signal and shows its strength and what is known of it: on DMR the caller, the talk group, the time slot and the colour code.
- **It starts with the last minute**: what was sent just before you pressed the key is worked through first. (Not DMR: that has to be on the air while you listen.)
- **Close** puts the radio back as it was. **Keep** closes the window and leaves the radio on what was found, for example on the DMR talk group.
- Fusion, P25 and M17 are not decoded. The window says that the signal is digital and may be one of them.
- Nothing is transmitted while the window is open. A key pressed on the radio ends the listening; **Listen again** starts it again.

### Maps

Every station the radio hears that sends its position, on a map, with its callsign beside it. Tune the radio to your APRS channel and watch the beacons arrive. The picture at the top of this page is the Maps page.

- **Move around**: drag the map. Zoom with the mouse wheel, the **-** and **+** keys, or a double-click where you want to look closer.
- **Search**, at the left of the bar: as you type, only the stations whose callsign or words match stay on the map. Enter fits the map to them; Ctrl+F goes to the box.
- **Street**, **Topo** and **Dark**, at the right of the bar, choose the map: streets and towns, hills and contours, or a dark map for the evening. **Opacity**, the slider before them, fades a busy map so that the callsigns stand out.
- **Center on me** goes to your own station. **All stations** fits every station on the map. The map opens where you left it.
- **Click a station** and its panel slides in over the right of the map, with everything known of it, each line whole: what kind of station it is, when it was last heard, how far away it is and in which direction, what it said, the frequency and channel the radio heard it on and the path its packets took, its position with the speed, course and elevation it reports, its trip, and its last packets. The facts are in groups (Reception, Position, This trip, History), one to a line. Once a station has sent two positions, the panel also says how it is moving, worked out from where it was each time: "Moving NE at about 42 mph", or "Stationary for 8 h". **Message** starts a conversation with it on the Messages page; **Details** opens its window with everything it sent; **QRZ** opens its page on qrz.com. The cross or Escape closes the panel. A station the panel would cover moves out beside it.
- **Back in time.** When a station has been in more than one place, the arrows at the right of the panel's top line step back through its earlier positions and forward again (the mouse wheel over that line does the same); **Pos 0 of 4** says which one is shown, 0 being now. The map shows that station alone at that place, with its track (a line through every place it has been: click a dot to go there) and, at the top left, when it was there, how long it stood there, its heading and its average speed. **Play** goes through its positions one a second up to now, **Loop** starts again from the oldest, and **Live** or Escape goes straight back to now, with every station back on the map. In the panel's list of packets, click a packet's type (POSITION, STATUS ...) to see where the station was when it sent it.
- **Propagation**, a tick box beside Loop for a station you have heard direct: a ring round the station, about as far out as its signal reaches you direct, read from the farthest place you heard it direct from. The panel shows both figures under Reception. It is a rough estimate: hills and antennas are not known to it.

![A station's panel on the map: W7CGC-9, heard through the digipeater W7MOT-3 at S9+10, with Message, Details, QRZ and Tune radio; Pos 0 of 4 with the arrows, Play and Loop; 42 mi south of you; the frequency to talk on; what it said; and its facts in groups: Reception, Position, History and its packets](docs/screenshots/map-panel.png)

*Above: W7CGC-9's panel, from the picture at the top of this page.*

- **Tune radio.** Some stations say in their packets which repeater or frequency they are on. Those have a green corner and the frequency beside the callsign, and their panel says what to set, for example "Talk on 145.310 MHz FMW, -600 kHz, tone 107.2 Hz both ways". **Tune radio** on the panel puts the radio there on its VFO, with the shift and tone, or with the colour code and time slot for a DMR repeater. The radio then leaves the APRS frequency, so packets stop until you go back.
- **See who sent each packet, and who it was for.** With many stations on the map it is hard to tell which one just spoke, so the program marks it:
  - **The sender** is drawn in red. As its packet comes in, red rings spread from it for a few seconds, and its label stays red with white letters until the next packet arrives. (In the picture at the top of this page, KC7HES has just sent its position.)
  - **The receiver**: when the packet is a message or an acknowledgement for another station, that station is edged in red, and a red arrow points from the sender to it, with a dot running along the arrow. If the receiver is off the edge of the map, the arrow still points the way.
  - **The Last heard plate** at the top left says who sent it, what they sent and when. Click it to go to that station.
- **Which way they are going.** A station that is moving has a small arrow on the edge of its picture, pointing the way it is heading. The arrow goes when it stops, or when its last position is more than half an hour old.
- **Center on new** and **Center on selected**, one or neither (click the one that is on to turn it off). Center on new: the map glides to each station as it is heard; with a station's panel open, it goes to each new station in the part the panel leaves, and the panel turns to it. Center on selected: the map keeps the station you clicked in the middle of what the panel leaves and moves with it each time it sends a new position, so you can watch a car go. The zoom stays as you set it.
- **Filters**: one key opens a window with every filter together.
  - **How it was heard**: direct, or through a digipeater. For the stations heard direct, the **Signal**: any, S9 and up, or below -100 dBm (the weak ones at the edge of your range).
  - **Heard**: in the last minute, and so on up to 24 hours, or at any time. **Distance from you**. **Voice frequency**: only the stations that name a repeater or frequency to talk on.
  - **Packet type** (position, status, object, weather, message, third party, telemetry, ack, other) and **what the station is** (cars and mobiles, homes, people on foot, aircraft, boats, weather stations, digis and igates, other), as tick boxes, with **All** and **None**.
  - Beside each choice, how many stations it would leave. The map changes as you tick, behind the window. **Done** keeps it, **Cancel** puts it back as it was, **Clear all** shows every station again. The key lights up and says how many filters are on, and the bar says how many stations are shown ("4 of 151"). When the station heard last is hidden, the Last heard plate says so.
- **Direct or through a digipeater.** A station heard direct has signal bars after its callsign, one to five, and its panel says **DIRECT** at the top, on the display's green, with its strongest reading. A station heard only through a digipeater has no bars, and its panel says **DIGI** with the digipeater's reading and which digipeater it came through; a dashed line runs from the station to that digipeater. Zoomed out, stations heard through a digipeater show without their callsigns until you point at one, so that those near you stand out.

![The Map filters window: only stations heard direct, heard in the last 2 hours; 4 of 151 stations shown](docs/screenshots/map-filters.png)

*Above: the Filters window on a real evening, with a new antenna that hears 151 stations: only the 4 heard direct in the last two hours are left on the map.*

- A station not heard for 30 minutes turns grey. Your own station is always shown, in the colours of the radio's display.

The map needs the internet: the map pictures come from [OpenStreetMap](https://www.openstreetmap.org/copyright) and [OpenTopoMap](https://opentopomap.org). The program keeps them on the PC, so places you have already looked at show without the internet too. The stations themselves come only from your radio, never from the internet.

### APRS

Every station the radio hears, newest at the top, with how far away it is and in which direction. (Up to version 1.11 this page was called Heard.)

![The APRS page: every station the radio hears, with how far away it is and in which direction](docs/screenshots/heard.png)

- Click a column's heading to sort by it. Type in the search box to find a station or a word.
- A message for you is marked in orange.
- **Double-click a station** to see everything it sent: where it was, how fast it moved, its messages and its weather, and the frequency and channel each packet was heard on. **Send it a message** starts a conversation with it.
- **Packets** is how many packets the radio has heard from each station. **Click a station's Type** to see it on the map.
- **Save List** saves the list for Excel. **Export Callsigns** saves just the callsigns in the list, without their SSIDs, each once (W7ABC-7 and W7ABC-9 become one W7ABC).
- **Send Beacon** sends this station's position from the PC, so others see you on their maps: pick a picture (house, car, truck, van, RV, person on foot or boat), add a comment if you like, and choose **How often**: just once, or every 10 to 60 minutes until you press **Stop beaconing**. The line beside the key says whether it went out and whether a digipeater repeated it. It waits, and says why, while the radio is off the APRS frequency, on DMR, scanning, or does not know where it is.

![A station's window: everything it sent](docs/screenshots/station.png)

A station's window also works out how it has been moving, from all the positions it sent: moving which way and how fast, or how long it has stood still; its trip so far (or its last one), with the distance, the average speed and the top speed; for a balloon or an aircraft, its altitude and how fast it is climbing or coming down; and how far it went in all the time it was heard. What the station itself reports is shown beside it as **Speed**, **Course** and **Elevation** (**Altitude** for an aircraft or a balloon). The height is above mean sea level (MSL), as APRS sends it, not above the ground.

### Satellites

The amateur satellites that pass over you, and the radio put on one with a click and kept on it through the pass.

![The Satellites page: the passes of the next 48 hours, the ISS's next pass picked and marked RADIO, its path across the sky at the right, the Doppler-corrected receive and transmit frequencies, and the radio on it waiting for the rise, its APRS packets to go via ARISS](docs/screenshots/satellites.png)

*Above: the Satellites page on a real afternoon, with the radio put on the ISS's next pass for APRS, waiting for it to rise.*

- **The passes** of the next 48 hours, for the satellites ticked in **My satellites**, in the order they rise: when it rises and how long until then, how high it gets, how long it is in sight, which way it crosses the sky, and what it carries (FM voice, APRS). **Show** leaves out the low passes: every pass, or only those over 5°, 10° or 20°.
- **Click a pass** and the panel at the right shows it: its path across the sky (north at the top, rings at 30° and 60° up), when it rises and is highest, and the frequencies to receive and transmit on, with the Doppler shift worked out.
- **The same click puts the radio on the satellite**: its VFO, in FM, on those frequencies with the satellite's tone. Before the pass it waits on the frequencies the pass rises on; during the pass the program keeps moving the radio's frequencies as the shift changes, so the satellite stays in tune. The pass is marked **RADIO** in the list, and the panel says what the radio is doing ("On it, waiting for the rise", "On it, following the shift"). 30 seconds after the satellite has set, the radio goes back to where it was, its channel and its scan included; **Back** does so at any time. With KD7YCX Edition v1.9 or later the radio follows the shift in 500 Hz steps; with v1.5 to v1.8, in 2.5 kHz steps.
- **Track Live**: lit, the program does all this by itself for every pass in the list: the radio is put on each satellite as it rises and put back where it was afterwards. It checks every 15 seconds and puts the radio back on the satellite if it was moved off. **Back** makes it leave that pass alone.
- **Radio on**: Voice, APRS or Other, for a satellite with more than one pair of frequencies (the ISS has its voice repeater and its APRS digipeater).
- **Arm**, for a satellite that has to be woken with a tone first (SO-50, 74.4 Hz): the radio sends that tone for 2.5 seconds, then the usual tone is put back.
- **APRS through a satellite**: on its APRS pair, everything the program sends goes by the satellite's path (ARISS for the ISS), and **Send beacon** sends your position through it once. The panel says which path the packets go by, who has been heard through it, and when your own packet came back.
- **My satellites**: eleven to start with (ISS, SO-50, AO-91, AO-123 and seven more), the first four ticked. Tick the ones to show, add any satellite from the orbit data by name or number, and change a satellite's frequencies, tones and mode (FMW or FMN); a double-click on a pass opens its satellite there. **Tell me** plays a sound and flashes the taskbar a minute before its pass, with a **Radio on it** key under the band; **Go to it** puts the radio on it then by itself.
- **The orbit data** is fetched from CelesTrak by itself once a day, or now with **Update**; My satellites can also read it from a file. The bar says how old it is, as the times drift while it ages.
- Passes are worked out for where this station is (the radio's place, or the one typed on the Settings page).
- While the radio is on a satellite, Channel Watch waits, so it does not pull the radio away during the pass (v1.9).

### Messages

APRS messages to and from other stations, set out like a phone's text messages.

![The Messages page: a conversation with another station](docs/screenshots/messages.png)

- **New message**, then the station's callsign and the message. Under each message you sent it says whether it was **Delivered**. Many radios' ways of answering are understood, among them a reply that acknowledges at the same time and an acknowledgement brought in by an igate.
- A message nobody answers is sent again a few times. **Stop trying** under it stops that.
- When a message for you comes in, the program plays a sound and its button on the taskbar flashes. Both can be switched off on the Settings page.
- **Search**: each word typed is looked for in the callsigns and the messages, in any order, and marked in yellow.
- **Delete conversation** takes a conversation away (it asks first).
- **Common Services**, the key over New message, explains the services on APRS that answer a message: the weather forecast (WXBOT), where a station is (FIND), who a callsign belongs to (WHOIS), repeaters near you (REPEAT), a text to a cell phone (SMS), e-mail, APRS Thursday and more. Click one to open it. **Use**, beside an example, fills in the message for you; change what you like, then press Send. Volunteers run these services, and any of them can be off for a while.
- **DMR text messages** (KD7YCX Edition v1.9 or later): the **APRS** and **DMR** keys over New message choose which kind. To a DMR station, type its callsign or DMR ID, or **TG** and a number for a talk group. A text you sent says **Delivered** when the other radio sends a receipt. A text written while the radio is on FM waits until it is on DMR. The Settings page's DMR group sets the form of text (Motorola and TYT, DMR Standard or short data), whether to ask for a receipt, and whether to show texts between other stations, which are kept quietly in a conversation of their own.

### Packets

The **Packets** key on the APRS page, beside Send Beacon, opens a window with every packet the radio heard, as it was heard: when, from whom, through which digipeater, what kind and what it said. It can stay open beside the main window. The **Signal** column is the strength each packet came in at (S6 -104 dBm). It has a search box and **Save List** too; the CSV file also has the frequency and channel each packet was heard on.

![The Packets window](docs/screenshots/packets.png)

### Channel

The radio's zones and channels, and the radio set by hand.

![The Channel page: the frequency and mode in the bar at the top, the zones on the left, and their channels on the right with the Scan-skip boxes](docs/screenshots/channel.png)

- Pick a zone on the left, or press **APRS**, **DMR** or **FM** over the zones for every channel of that kind; press it again for the zones. **One click on a channel** puts the radio on it. The channel it is on is marked **ON NOW**.
- **Frequency**: type one (for example 446.000) and press **Tune**. The radio goes to it on its VFO, simplex. The arrows beside it go up or down 0.01 MHz a click (0.1 MHz with Shift held).
- **Mode**: FMW (25 kHz), FMN (narrow, 12.5 kHz) or DMR.
- **Squelch** and, on DMR, the **time slot**: on the radio's display at the top (the SQL knob, and the TS1/TS2 flag).
- **Scan-skip**: tick a channel to leave it out of the radio's scan, so it is not heard or recorded while scanning.
- **New** adds a zone, or a channel: FMW, FMN or DMR, its name and zone, the frequency and offset, then the tones (FM) or the colour code, time slot and talk groups (DMR).
- **Double-click a channel** to change it in the same window. What you do not change stays as it is. **Zones** beside the name ticks the zones the channel is in, as many as you like. **Receive only** keeps the radio from transmitting on it, for a weather channel for example. **Delete channel** takes it out of the radio for good; it asks first. A right-click on a channel offers both, too.
- **Double-click a zone** to rename or delete it. The channels of a deleted zone stay in the radio, under All Channels. (Zones, Receive only and deleting need KD7YCX Edition v1.10 or later.)
- The list has a **Tone** column and a **Transmit power** column, and the window sets the power too (KD7YCX Edition 1.7 or later). **New** starts from what the radio is on, offset, tones, colour code and time slot included, so a repeater set on the VFO is saved without typing it again; **Scan** in the window finds the channel's PL tone or DCS code (as on the display), or, with **Scan on the input** ticked, listens on the repeater's input and finds the tone to send it; and the offset key knows GMRS repeaters (+5 MHz). The tones are picked from a list, PL, DCS or DCS inverted.
- **DTMF log** and **Morse log**, at the top right of an FM channel's window: the DTMF codes and the Morse the radio decoded on that channel, newest first, each with its time and signal. **Save List** saves a log for Excel. The radio keeps the newest 64 while the program is not running, until it is switched off. Needs KD7YCX Edition v1.11 or later.
- **Channel Watch**, the key left of the search, sets the one channel the radio goes to whenever a signal comes up on it, and comes back from when it has been quiet for 10 seconds. Its window shows that channel's offset, tones and power, with **Watched channel** to choose it and **Active** to turn the watch off and on. Tick **Scan the output** or **Scan the input** and the radio finds the repeater's tones by itself: it tries tones whenever a station is heard on the channel, carries on where it left off, and saves each tone when it is found (KD7YCX Edition 1.8 or later).

**Talk groups on a DMR channel:**

![The window for a DMR channel: its talk groups listed with their names, Arizona chosen as the one it transmits on, and a new talk group typed in to add](docs/screenshots/talk-groups.png)

- The channel's talk groups are listed with their names, as the radio has them.
- **Click the one the channel transmits on.** It lights up and says *Transmits on*. The radio goes back to it every time you come to that channel; Left and Right on the radio switch to the others for the moment.
- **To add one**, type its number and a name and press **Add**. The name fills in by itself for talk groups the radio already knows, and for the common Brandmeister ones.
- **The pencil** (or a double click) opens a row to change its number or its name; Enter keeps the change, Escape leaves it. A new name is the radio's name for that talk group, so it shows on every channel that has it.
- **The cross** takes a talk group off this channel.
- **Copy a TG list** starts from one of the lists already in your radio.
- You never have to deal with TG lists or contacts yourself: **Save to radio** looks after them. When other channels share this channel's list, the window asks whether to change it for all of them or only this one.

Scan-skip, New, and editing or deleting a channel or a zone change what is saved in the radio, as the radio's own menus would. **Keep a copy of your codeplug** (read it with the CPS and save it) before you start: it is the only way to get a deleted channel back. Tuning, the mode and the squelch do not change the channels saved in the radio.

### DMR

Who is talking on DMR (KD7YCX Edition v1.9 or later).

- **Each call** the radio hears is a row: when, the caller's callsign, name and town, the talk group (or a private call), the channel and time slot, how long they talked and how strong they came in. **TALKING** while the call goes on.
- **Names and towns** come from RadioID.net's list of DMR IDs, which the program fetches by itself and looks at again once a week (Settings, DMR; **Fetch now** fetches it now).
- **Push to radio**, beside Fetch now, writes that list into the radio, so that the radio's own display shows the names too, without the PC. It takes several minutes; the radio cannot be used meanwhile, and restarts when it is done. The list takes the place of the DMR names in the radio now. If it is stopped part-way, the radio has no names until you push it again.
- **Double-click a call** for the caller's window: everything known of them and all their calls. **Play** plays the call's recording (when REC is on), **Text** starts a DMR text message to the caller, and **QRZ** opens their page on qrz.com.
- **To answer them** (KD7YCX Edition v1.10 or later): **Tune radio and text**, in the caller's window, puts the radio on the channel, time slot, colour code and talk group they were last heard on, then opens a text to them. **Send text** beside it leaves the radio where it is. To answer by voice, right-click a call and pick **Tune the radio to this call**. **Back** puts the radio where it was.
- **Save List** saves the list for Excel; tick calls and **Delete selected** to clear them.

### Audio

Records what the radio hears, every time the squelch opens, and plays it back.

![The Audio page: a recording playing, and the list of recordings](docs/screenshots/audio.png)

- Press **REC**. While recording is on, the key is red and a **● REC** flag shows on the radio's display at the top, so you can see it from every page; a red dot on the Audio tab says it is waiting for a signal. Each time the squelch closes, what comes next is a recording of its own, so each station's call is a separate recording.
- **The list** shows when each recording was made, the channel, the frequency, the mode, on DMR the caller, and how long it is. Click a heading to sort by it.
- **Play**: double-click a recording, or use the keys on the deck: back to the one before, play or pause, on to the one after. When one ends, the next one plays. The knob on the deck is the volume for playing.
- **Channel**: show only one channel's recordings. **All**, beside it, shows them all again. Recordings made on the VFO are under DMR, VHF and UHF. The filter follows the radio: when it goes to another channel, or its scan stops on a station, the list goes there too.
- **While recording**, the bars at the bottom of the deck are a level meter of the sound coming from the radio.
- Each row has a **Download** key, to save that recording where you like, and a **Delete** key.
- **Tick boxes** to delete many at once: the box in the heading ticks them all, then **Delete selected**.
- **Skip APRS**, in the bar over the list, skips the short bursts of a packet. **Shortest** skips anything shorter than the length it shows. Recordings stay until you delete them.
- The recordings are ordinary sound files (WAV) that any PC can play. **Open the folder** shows them.
- **Download as**: WAV or MP3. An MP3 is about half the size. Windows N needs its Media Feature Pack for MP3.
- **SAVE TRANSMISSION**, the key in the top rim of the deck's display: click it while a station is talking and that transmission is kept in full when it ends. It is kept whatever Shortest and Skip APRS say, and with REC off too.
- **Join selected**: tick two or more recordings and they are saved as one sound file, oldest first, with half a second between them.

### SSTV

Slow-scan TV pictures, received and sent on FM.

- **Receive**: tick it, and every SSTV picture the radio hears is drawn as it comes in, then kept in the Pictures folder with when it came, the mode, the channel and the frequency. Robot 36 and 72, Martin 1 and 2, Scottie 1, 2 and DX, and PD 50, 90, 120 and 180 are recognised by themselves.
- **Send a picture**: choose one. It is cut to shape, your callsign is put in its corner (untick **Callsign** to leave it off), and the radio sends it at once. **Stop** ends it.

### Waterfall

The radio reads a band one frequency after another, as fast as its receiver allows, and each pass draws a line: spikes for how strong each signal is now, a scale with a tick for each of your saved channels, and under that the last minutes in colour.

- **Pick a range** (2 m, 70 cm, the 70 cm repeaters, marine and weather, GMRS and FRS, around where the radio is, or type one) and press **Start**.
- **Point at a signal** for its frequency, strength and channel name. **Click it** and the radio goes there, on your saved channel if there is one; **Back** returns it.
- While it reads the band the radio is on, the radio hears nothing else, and any key on the radio stops it. A beacon or a message still goes out, and the scan carries on after it.
- **Keep listening** uses the radio's second receiver when the range is on the other band, so the radio goes on hearing its channel.
- **Sensitivity** sets how strong a signal has to be to turn yellow and red: slide it to the right to bring up the weaker ones.
- **Wait** is how long the radio stays on each frequency. Shorter is faster; too short and a steady signal reads weaker than it is.

It needs the KD7YCX Edition 1.7 firmware or later.

### Crossband

Makes the radio a crossband repeater: what it hears on one band goes out on the other at the same moment. With the radio at home or in the car, a small handheld on UHF can work a VHF repeater it could never reach by itself.

![The Crossband page: Start, and One way or Both ways, in the bar at the top; the Input and Output panels side by side with arrows between them, each with its saved channel, frequency, width, power and tones; the Settings panel with squelch, hang time, audio level and Record everybody; and the list of recordings below](docs/screenshots/crossband.png)

**To set it up:**

1. **Choose One way or Both ways.** One way: what is heard on the input goes out on the output. Both ways: what is heard on the output goes out on the input too, so the two sides can talk to each other.
2. **Input**: type the frequency in MHz, or pick one of the radio's FM channels under **Saved channel** and the rest is filled in.
3. **Output**: the same, on the other band. One side has to be on VHF and the other on UHF.
4. **Tones**, if you want them. **Tone needed**: only a station that sends this tone goes through. **Tone sent**: the tone the radio sends when it transmits on that side. **None** is no tone.
5. **Width** (FMW or FMN) and **Power** for each side. The radio transmits for as long as anybody talks, so start with a low power.
6. Press **Start**. The line beside it says what the radio is doing: listening, or relaying and from which frequency to which. The arrow between the panels turns red the way the sound is going.
7. Press **Stop** to end it. The radio goes back to the channel it was on. Any key on the radio stops it too, and so does closing the program or pulling the cable.

**Example: a handheld on UHF, working your local VHF repeater.** Choose **Both ways**. Input: type a free UHF simplex frequency, for example 446.000, and set **Tone needed** to a tone your handheld sends, for example PL 100.0, so that a station without it does not get through. Output: pick the repeater under **Saved channel**; its offset and its tone come with it, and **Transmits on** shows the frequency the radio sends on. Press **Start**, put the handheld on 446.000 with that tone, and talk.

**The settings:**

- **Squelch**: how strong a signal has to be to go through. Turn it up if noise is being sent out.
- **Hang time**: how long the radio goes on transmitting after a station stops, so that a short fade does not cut it off.
- **Audio level**: how loud the stations are sent out.
- **Record everybody**: each station that goes through is recorded and listed below, to play, download or delete. The recordings are on the Audio page too.

**Good to know:**

- It is for FM, not DMR.
- You can change a setting while it runs. It is taken as soon as nobody is talking.
- You can go to another page: the crossband runs on, and the Crossband tab shows ON.
- The radio's **time-out** (Settings, Transmitting) counts here too. When a station talks longer, the radio stops transmitting and waits for that station to stop.
- While it runs the radio does nothing else: no scan, no change of channel, no beacons or messages.
- **It does not send your callsign.** You are responsible for what the radio transmits: identify as your licence requires, stay where you can stop it, and use a frequency that is free.

It needs the KD7YCX Edition v1.11 firmware or later.

### Settings and Details

**Settings**, all on one page: **Station**, with your **callsign**, **SSID** (the -7 after the callsign) and **DMR ID**, saved in the radio itself (**Look up** finds the DMR ID registered to your callsign; the callsign and the DMR ID need KD7YCX Edition v1.10 or later), **Distance and temp** (miles or kilometres, also for the map's scale, and Fahrenheit or Celsius, apart for weather reports and for the radio's temperature), the sound when a message arrives, the radio's sound on the PC (the same Listen switch and volume, and **Soften FM sound**), talking on the radio from this PC (the microphone or sound file, and the level; **Start** under the microphone tests it, nothing going on the air), where this station is for distances (a place typed here wins over the radio's), **DMR** (callers' names from RadioID.net, **Push to radio** to write them into the radio, and how texts are sent), and, on the bar at the top, where the program keeps what it saves.

Three settings are the radio's own, kept in the radio and set from here (KD7YCX Edition v1.9 or later):

- **Transmitting**: **Latch the PTT**, so one press of a PTT (the radio's or the PTT key here) starts talking and the next stops it; and the radio's **Time-out**, 1, 2, 3 or 5 minutes, which ends every transmission and cannot be switched off. A channel's own time-out counts when it is shorter.
- **Radio power**: **Turn the radio on when DC power is connected**, for a radio in a car or on a timer: switched off with its power key, it comes on again by itself when its supply is cut and comes back.

**Details**, a key on that bar, opens a window with what the program found when it looked for the radio, and what has happened since. **Copy everything** puts it on the clipboard, to paste into an e-mail when asking for help.

### Control from other programs

Tick **Active** under **API** on the Settings page and give it a password, and your own scripts, a web page on your phone, Home Assistant or Node-RED can do what the window does, over your home network. It is off until you turn it on. [docs/api.md](docs/api.md) says how.

## What you need

You need all of these. Without the KD7YCX Edition firmware on the radio, the program cannot talk to it.

- A PC with **Windows 10** (version 1903 or later) or **Windows 11**. Nothing else to install.
- A **TYT MD-9600**. No other radio works with the program yet; more are on the way.
- **Our firmware on it: the KD7YCX Edition, version 1.11 or later.** Get it from the [firmware's releases](https://github.com/kkendall99/OpenGD77-MD9600-KD7YCX/releases). TYT's own firmware and the standard OpenGD77 firmware will not work. Older versions of the KD7YCX Edition work too, with less: 1.10 without the Crossband page, Decode Channel and the DTMF and Morse logs; 1.9 also without the callsign and DMR ID, Talk around, Tune radio and text, deleting channels, changing zones, Receive only, and scanning a repeater's input and output apart; 1.8 also without the DMR page, DMR texts, INPUT and the scan's direction, the temperature, the PTT latch, the time-out and Radio power, and with satellites followed in coarser steps; 1.7 also without Channel Watch; 1.6 also without the Waterfall page, DCS codes in the tone scan, the scan on the input and the transmit power; 1.5 also without talk groups, the offset and tone on the display, the tone scan and the signal strength; 1.4 also without New, editing channels, Tune radio's shift and tone, the colour code and the SSID (and with your own place on the map wrong if the radio has a location set); 1.3 also without PTT, Scan-skip and the time slot; 1.2 also without the sound (Listen and the Audio page).
- **The internet**, for the pictures on the Maps page, the names of DMR callers and the satellites' orbit data. Everything else works without it.
- The radio's **USB cable**, and the **OpenGD77 driver** that the OpenGD77 CPS installs. If you have flashed the firmware from this PC, you already have it.

## Installing

1. Open the [latest release](https://github.com/kkendall99/OpenGD77-Companion/releases/latest) and click **OpenGD77-Companion-v1.19.zip** (the number may be higher) to download it.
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

If the program does not find the radio, the words at the top say why, and the **Details** window (the Details key on the Settings page) lists every port it looked at and what each one answered.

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
