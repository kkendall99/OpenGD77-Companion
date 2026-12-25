# Changes

Every version needs the TYT MD-9600 to run the [KD7YCX Edition firmware](https://github.com/kkendall99/OpenGD77-MD9600-KD7YCX) with the USB link, version 1.2 or later. Where a version of the program uses something newer in the link, an older firmware still works with it, without that part, and the program says what is missing.

## 1.19, 24 December 2026: Crossband, Decode Channel, Common Services, DTMF and Morse logs, names pushed to the radio

Needs newer firmware for some of it: KD7YCX Edition v1.11 or later (link version 29) for the Crossband page, Decode Channel, and the DTMF and Morse logs. With v1.10 those say that newer firmware is needed, and everything else works as before.

- **A Crossband page**, between Waterfall and Satellites: the radio as a crossband repeater, VHF to UHF or UHF to VHF, on FM. What it hears on the input goes out on the output, one way or both ways. Each side has its frequency (typed, or taken from a saved channel), width, power, the tone a station needs to get through and the tone the radio sends. Squelch, hang time and audio level are set there too, and **Record everybody** records each station that goes through. **Stop**, or any key on the radio, puts the radio back where it was. It does not send your callsign: identify as your licence requires. The [README](README.md#crossband) has the steps.
- **DECODE CHANNEL**, a key at the top on every page: listens to the channel the radio is on, finds out what is being sent and decodes it. APRS and other packets, DTMF, Morse, SSTV pictures, weather alerts, DMR and FM voice. Text appears as it is decoded and can be copied or saved; voice plays, with **Mute**; **Keep** leaves the radio on what was found. It starts with the last minute of sound. Fusion, P25 and M17 are not decoded.
- **Common Services** on the Messages page: ten services on APRS that answer a message (WXBOT, FIND, WHOIS, REPEAT, SMS, EMAIL-2, MAIL, ANSRVR, APRSPH, RGSTRY), each explained with examples. **Use** fills in the message for you; it never sends by itself.
- **DTMF log** and **Morse log** in an FM channel's window: what the radio decoded on that channel, each with its time and signal.
- **Push to radio** (Settings, DMR): writes the list of DMR names into the radio, for the radio's own display. It takes several minutes, and the radio restarts.
- **Tones are picked from a list**, PL tones, DCS codes and DCS codes inverted, in the display's offset and tones panel, in the New, Edit and Channel Watch windows and on the Crossband page.
- **The API** has the crossband repeater and Push to radio.

## 1.18, 20 December 2026: your callsign and DMR ID, Talk around, back to a DMR caller, channels and zones deleted, Track Live

Needs newer firmware for some of it: KD7YCX Edition v1.10 or later (link version 26) for the callsign and DMR ID, Talk around, Tune radio and text, deleting channels, changing zones, Receive only, and scanning a repeater's input and output apart. With v1.9 those say that newer firmware is needed (the output's tone scan runs as before and sets both tones), and everything else works as before.

- **Station**, the first group on the Settings page: **your callsign** and **your DMR ID**, typed here and saved in the radio with **Set**, over the SSID. **Look up** finds the DMR ID registered to your callsign, and **Registered to** shows whose the ID in the box is.
- **The offset and tones panel drawn again** (click the offset or the tone on the display). The **input tone** and the **output tone** each have a box of their own, empty for none, and a **Scan** tick of their own; tick both and the output is scanned first, then the input. While a scan runs, the display reads SCAN when a station is on the air and WAIT when nobody is.
- **Talk around**, a tick in that panel, for when a repeater is down: the radio transmits on the repeater's output, where the others are listening. The display reads TALK AROUND while it is on. It goes off by itself when the radio goes to another channel.
- **Tune radio and text**, in a DMR caller's window beside Send text: puts the radio on the channel, time slot, colour code and talk group the caller was last heard on, then opens the text to them. **Back** puts the radio where it was. A right-click on a call in the DMR page's list does it for that call, with or without the text. **Send text** still leaves the radio where it is.
- **The talk group the radio is on** shows on the display on DMR while nobody talks.
- **Delete channel**, in the Edit window, on a right-click or with the Delete key. It asks first. A deleted channel cannot be brought back, so keep a copy of your codeplug.
- **Zones**, in the Edit window: tick the zones a channel is in, as many as you like. Double-click a zone, or right-click it, to **rename** or **delete** it; its channels stay in the radio.
- **Receive only**, a tick beside Transmit power in the Edit, New and Channel Watch windows.
- **APRS, DMR and FM** keys over the zones on the Channel page show every channel of that kind, whatever its zone. Click the lit key again for the zones.
- **Track Live** on the Satellites page puts the radio on each satellite in the list as it rises, and back where it was afterwards, by itself. It checks every 15 seconds and puts the radio back on the satellite if it was moved off; **Back** makes it leave that pass alone.
- **Each satellite has its mode**, FMW or FMN, in My satellites. Double-click a pass to change its satellite.
- **Sensitivity** on the Waterfall page: how strong a signal has to be to turn yellow and red. It starts more sensitive than before, so an ordinary strong station is no longer blue.
- **The display shows the frequency the radio transmits on** while it transmits, so on a repeater you see the offset.
- **SAVE TRANSMISSION** is a key set into the rim of the Audio page's display, and works while a station is talking. A **red dot** on the Audio tab says that recording is on and waiting for a signal.
- **PTT is dim** while the radio cannot transmit: during a scan, a tone scan, or on a receive-only channel. Its tip says why.
- **The API** has the callsign and DMR ID, deleting channels, a channel's zones, zones renamed and deleted, `rxOnly`, the radio put where a DMR call was heard, Track Live, and the talk group the radio is on.

## 1.17, 16 December 2026: Satellites, who is talking on DMR, DMR texts, the panel's new keys, the radio's temperature

Needs newer firmware for some of it: KD7YCX Edition v1.9 or later (link version 20) for the DMR page, DMR texts, INPUT and the scan's direction, the temperature, the Transmitting and Radio power settings, and satellites followed in fine steps. With v1.8 those say that newer firmware is needed, a satellite is followed in 2.5 kHz steps, and everything else works as before.

- **A Satellites page**, between Waterfall and Settings: the passes of the next 48 hours for the satellites ticked in **My satellites** (eleven to start with, the ISS, SO-50, AO-91 and AO-123 ticked), with when each rises, how high it gets, how long it lasts and which way it goes; the picked pass drawn across the sky; its receive and transmit frequencies with the Doppler shift worked out. The orbit data is fetched from CelesTrak once a day (**Update** fetches it now) or read from a file.
- **A click on a pass puts the radio on the satellite**, in FM on its VFO, with its tone, and keeps it in tune through the pass (500 Hz steps with v1.9, 2.5 kHz with v1.5 to v1.8). Before the pass it waits on the frequencies the pass rises on; 30 seconds after the satellite sets, the radio goes back where it was (**Back** does so at any time). **Radio on** picks the voice, APRS or other frequencies; **Arm** wakes a satellite that needs a tone first (SO-50); on an APRS satellite every packet goes by its path (ARISS for the ISS), **Send beacon** sends your position through it, and the panel says who was heard through it and when your own packet came back. **Tell me** and **Go to it** in My satellites warn a minute before a pass and put the radio on it by itself. The satellite's name shows on the display in place of VFO A, and in recordings' names. Channel Watch waits while the radio is on a satellite.
- **A DMR page**, after Channel: every DMR call heard, with the caller's callsign, name and town (from RadioID.net's list of DMR IDs, fetched by itself and once a week), the talk group, channel, time slot, length and signal; a double-click opens the caller's window with all their calls; Play, Text and QRZ on each row. While a station talks on DMR, the display shows its callsign, talk group and town in place of the channel's name. The Audio page has a Caller column, and a change of caller starts a new recording.
- **DMR text messages** on the Messages page: **APRS** and **DMR** keys over New message, To as a callsign, a DMR ID or TG and a number; Delivered on the other radio's receipt; three forms of text (Motorola and TYT, DMR Standard, short data) and **Ask for a receipt** in Settings, DMR; **Send text** on the DMR page and in the caller's window. **Show texts between other stations** (Settings, DMR, off unless ticked) keeps the texts other stations send each other in a quiet conversation of their own.
- **The radio's temperature** on the display, at the right end of the meter's row, as the radio's Radio info > Temperature page has it. Over 50 °C, where the radio's own thermometer blinks, the display turns red until the radio is back under 49 °C.
- **New keys on the panel**: **SKIP** (was Nuisance); **INPUT** (in place of Continue) puts the radio on a repeater's input and back, as the radio's reverse key does; while the radio scans, the **channel up and down keys** set the scan's direction and move it on from a channel it stopped on; a **squelch knob** with an **SQL** key that opens the squelch and closes it again where it was. A key that is on is lit all over in the display's green. **SCAN** keeps its word and has no lamp, lit while the radio scans, and scans the zone picked on the Channel page.
- **FMW** for FM 25 kHz wide everywhere the program said FM, next to FMN; the New and Edit window's Mode is FMW, FMN or DMR, and its Channel width row is gone.
- **The Channel page's bar** has no squelch slider and no Time slot any more (they are the panel's SQL knob and TS flag), so it fits on one row.
- **Transmitting**, a group on the Settings page: **Latch the PTT** (press once to talk, once more to stop; the PTT key here latches too) and the radio's **Time-out**, 1, 2, 3 or 5 minutes, never off. A picture longer than the time-out is refused before it starts.
- **Radio power**, a group on the Settings page: **Turn the radio on when DC power is connected**.
- **Distance and temp**, the Settings page's group in place of Distances and weather: Distance (miles or kilometres), and Fahrenheit or Celsius set apart for **Weather** and for the **Radio**'s temperature.
- **Send text** in the caller's window closes that window before the conversation opens; the band's count reads "APRS packets heard, last 30 minutes".
- **The API** has the satellites (`/api/satellites`, passes, the radio on one, Arm, beacons, orbit data, a `satellite` event), the DMR calls and callers' names (`/api/dmr/...`, a `dmr` event), and the radio's temperature in its status (`temperatureC`, `hot`).

## 1.16, 13 December 2026: Channel Watch from the Channel page, control from other programs, a sharper Waterfall

Needs newer firmware for some of it: KD7YCX Edition v1.8 or later (link version 13) for the Channel Watch key. With v1.7 the key says that newer firmware is needed, and everything else works as before. v1.8 also makes Channel Watch notice a station on a repeater's input, and widens the fix for FM stations with loud audio dropping out for a moment on the radio's speaker.

- **Channel Watch**, a key on the Channel page, left of the search. It opens the watched channel's settings (offset, tones and power, as in Edit) with two things over them: **Watched channel**, to choose the channel the radio goes to whenever a signal comes up on it, and **Active**, to turn the watch off and on again without losing the channel. The key is lit while the watch is on.
- **Tone scans for the watched channel.** Two ticks under the tones in that window: **Scan the output** finds the tone the repeater sends (the channel's receive tone), and **Scan the input** the tone its users send it (the transmit tone; there when the channel has an offset). Save, and the radio does the rest: whenever a station is heard on the channel it tries tones, carrying on from where it got to, and when a tone is found it is saved into the channel and its tick comes off. With nothing to hear, nothing happens. A tick stays on until its tone is found, however long that takes.
- **Control from other programs (API).** A new group on the Settings page lets your own scripts, a web page on a phone, Home Assistant or Node-RED do what the window does: change channels and tune the radio, read the stations, packets and messages, send messages and beacons, change channels, talk groups and Channel Watch, listen to the radio and talk through it, get the recordings and SSTV pictures, run the Waterfall, change the settings. It is off until you tick **Let other programs control this one** and give it a password (8 characters or more). Only this PC and the network it is on can reach it (found by itself, or typed, like `192.168.115.*`); to reach it from the internet, put a proxy with HTTPS on that network. How to use it is in [docs/api.md](docs/api.md).
- **The Waterfall's picture drawn again**: a smooth line through the readings in place of flat boxes, filled under it in the waterfall's colours, a fainter line for each frequency's peak, every pass blended into the one before, and round figures of time down the edge.
- **Short tips on the radio's panel**: one line, shown between the panel and the tabs, in place of the large bubbles that covered half the display.
- **Click the channel's name** on the radio's display to open that channel's Edit window, from any page.

## 1.15, 11 December 2026: the Waterfall page, the station's panel on the map, DCS codes in the tone scan, SAVE TRANSMISSION

Needs newer firmware for some of it: KD7YCX Edition v1.7 or later (link version 12) for the Waterfall page, DCS codes in the tone scan, the scan on a repeater's input and each channel's transmit power. With v1.6 those are missing or say that newer firmware is needed, and everything else works as before. v1.7 also fixes FM stations with loud audio dropping out for a moment on the radio's speaker.

- **Each channel's transmit power** in the Channel page's last column, now called **Transmit power** (Master, 40 W, 500 mW, +W-, or Receive only; it only ever said Receive only before), and a **Transmit power** choice under the frequencies in the New and Edit window. Needs the KD7YCX Edition 1.7 firmware.
- **SAVE TRANSMISSION** in the middle of the Audio deck's display. Click it while a station is talking and that transmission is saved in full when it ends; click it just after one ends (within a minute) and the one just heard is saved. It is kept whatever Shortest and Skip APRS are set to, and with REC off too. It is lit when there is something to save, shows SAVING while the transmission goes on and SAVED once it is in the list. So that it works with REC and Listen off, the program now always asks the radio for its sound.
- **A test for the microphone**, on the Settings page under the microphone's name: press **Start** and talk, and a bar shows how loud the microphone is, with a word beside it (Good, Quiet, Too loud, or No sound when Windows gives nothing at all from it). Nothing goes on the air. A mark over the bar shows from where the microphone is loud enough for the level set below. It stops when Start is pressed again, when PTT is pressed, when the page is left, and by itself after three minutes.
- **Join selected** on the Audio page, left of Delete selected: tick two or more recordings and it saves them as one sound file, oldest first, with half a second between them, as WAV or MP3 (Download as). The right-click menu has it too.
- **Packets and Details are keys now, not tabs.** **Packets**, on the APRS page just left of Send Beacon, and **Details**, on the Settings page, each open in a window of their own that can stay open beside the main window. Closed and opened again, it is as it was left.
- **A tidier Settings page**: one panel with the settings in groups, one to a line, tick boxes in place of the on/off switches, smaller keys and shorter notes. The data folder, **Open the folder** and **Details** are on a bar across its top.
- **"Leave out stations not heard for" is gone** from Settings: the APRS list and the map show every station kept. The map's own Heard filter still hides stations by age.
- **Scan in a channel's Edit window closes the window** and the radio goes on scanning: the Channel page says how it goes and what it found, and STOP on the display ends it. Anything changed in the window is saved first.
- **Scan on the input.** A tick under the tones in a channel's Edit window, there when the channel has an offset: Scan then listens on the repeater's input (467.725 MHz for a GMRS 725 repeater) and finds the tone the stations send it, which is saved as the transmit tone; the receive tone stays as it was. Needs the KD7YCX Edition 1.7 firmware.
- **The tone scan finds DCS codes too.** Scan, on the radio's display or in a channel's Edit window, now tries every PL tone and then every DCS code, and stops on the one the repeater sends. A DCS code is taken only once it has held for about two seconds of signal, so the scan does not stop on a code that is not there. A code sent inverted is the same on the air as another code sent the usual way (023 inverted is 047); the scan names the usual one and the Channel page says both. It needs the KD7YCX Edition 1.7 firmware; 1.6 still tries the PL tones only.
- **A Waterfall page**, a tab of its own: the radio reads a band one frequency after another as fast as its receiver allows, and each pass draws a line. Spikes show how strong each signal is now, a scale under them gives the frequencies with a tick for each of your saved channels, and the waterfall under that shows the last minutes in colour. Pick a range (2 m, 70 cm, the 70 cm repeaters, marine and weather, GMRS and FRS, around where the radio is, or type one) and press Start. Point at a signal for its frequency, strength and channel name; click it and the radio goes there, on your saved channel if there is one, and **Back** returns it. While it scans the band the radio is on, the radio hears nothing else, and any key on the radio stops the scan; a beacon or message still goes out, and the scan carries on after it. **Keep listening** uses the radio's second receiver when the range is on the other band, so the radio goes on hearing its channel. Needs KD7YCX Edition firmware v1.7 or later (link version 12).
- An **Opacity** slider on the map bar, just before Street, Topo and Dark: slide it left to fade a busy map so the stations' callsigns stand out (10% to 100%, kept for the next start). On a narrow window it gives way after Center on new and Center on selected, so that Filters stays.
- **A gateway is no longer put where the stations it passes on are.** A station that passes on other stations' packets (third party, from the internet or another band) was given their positions as its own: on the map it jumped to them (to Turkey, from Arizona), and its travel came out at tens of thousands of mph. Their positions are no longer taken as the gateway's. And a position a station could not have reached faster than an aircraft flies (two radios on one callsign, a bad GPS) is left out of its travel.
- **A station's panel** in place of the small card on the map: click a station and a panel slides in over the right of the map, as tall as the map, with every line whole (the card cut long ones short): what it is, when it was heard, how far and which way, how it moves, what it said, how its packets came, its place, and its last 25 packets. Message, Details, QRZ and Tune radio are at its top; the cross or Escape closes it. A station under the panel moves out beside it, and Center on selected keeps the station in the middle of what the panel leaves.
- **The panel's facts, one to a line.** Under what the station said, its facts are in groups, each under a heading, one figure to a line with nothing running over: **Reception** (last heard, the frequency and channel, the path: direct or via which digipeater), **Position** (the coordinates and, when the station reports them, its speed, course and elevation), **This trip** or **Last trip** (distance, duration, average and top speed) and **History** (positions kept, the time they span, the total distance). A station's height is its **Elevation**, in feet or metres **MSL**: above mean sea level, which is what APRS carries (not the height above the ground). For an aircraft or a balloon it is its **Altitude**, with its climb or descent rate. Back in time, Position is of the place shown. A station's window says it the same way: Path, Speed, Course and Elevation, where it said Came and It reports.
- **Back in time on a station's panel.** The line at the top of the panel (what it sent, heard 3 min ago) is where it is now; when the station has been in more than one place, an arrow down and an arrow up at its right step back through its earlier positions and forward again (the mouse wheel over that line does the same). Back in time the line says when it was there; the panel says how far that place was from you, which way and how fast it was going, and how long it stood there. The map shows that station alone at that place, highlighted, with its track (a line through every place it has been; click a dot to go there) and, at the top left, a see-through dark plate headed Selected Station with the time, the position (Position 3 of 13), how long it stood there, its heading and its average speed, one to a line. **Play** goes through its positions one a second up to now, **Loop** starts again from the oldest (and with Loop the arrows go round too: up from now goes to the oldest, down from the oldest to now), and **Live** (or Escape) goes straight back to now with every station back. A station that only repeats the same place has no arrows.
- **How far back, under History.** While History is on, a choice under it sets how far back the station's line on the map goes: the last 10 minutes, 30 minutes, hour, 2, 3, 4, 6, 12 or 24 hours, 3 days or week (kept for the next start; a week shows everything, as before). Play, the arrows and the position count keep to the same time.
- **Click a packet to see where it was.** In a station's packets on its panel, click a packet's type (POSITION, STATUS ...) and the map goes to where the station was when it sent it, as the arrows would. The top line shows which position is shown (Pos 3 of 22; 0 is now), and the packets sent from that position are marked as a picked row is in a list. The panel now lists the last 200 packets, not 25.
- **Propagation**, a tick box beside Loop on a station's panel: tick it and the map draws a ring round the station, about as far out as its signal reaches you direct. It is read from the station's own positions: the farthest place you heard it direct from, and a quarter more. The ring is smaller than that when its signal out there was barely readable, or when it was lost closer in (a place a little farther out that only came through a digipeater: the ring stops half way to it). Both figures are in the panel under Reception (Farthest direct: 6.6 mi, Propagation: About 8.3 mi). It is a rough estimate; hills and antennas are not known to it. The tick box is there for any station you have heard direct from a place it gave. To make room, the position count moved up beside the arrows and now reads "Pos 3 of 22".
- **How a station is moving**, worked out from the positions it sent. On its panel on the map: "Moving NE at about 42 mph" or "Stationary for 8 h". In its window: the same, its trip (distance, average and top speed), its altitude and climb for a balloon or aircraft, and how far it went in all. A small GPS wander of a station standing still is not counted as moving.
- **An arrow on the map** on each moving station's picture, pointing the way it is heading.
- **Center on selected**, beside Center on new, both now round radio buttons: click a station and the map keeps it in the middle, moving with it each time it sends a new position, and zooming in or out keeps it there too. One or neither is on: click the one that is on to turn it off.
- **Center on new with a station's panel open**: it no longer stops while the panel is open. The map goes to each new station, in the part the panel leaves, and the panel turns to it. Not while you step back in time on a station; a station with no place on the map (or hidden by the filters) leaves the panel as it is.
- **Back** on a station's panel: once **Tune radio** has put the radio on a station's frequency, the key reads **Back**. Press it when the QSO is over and the radio goes back to what it was doing before: its channel (and its scan, if one was going), or its VFO with the same frequency, offset and tone. If you move the radio off that frequency yourself, the key is Tune radio again.
- **Tune radio uses your saved channel** when one of the radio's channels is on the station's frequency (FM or DMR, as the station says), so the radio shows the channel's name and recordings are kept under it, not under VFO. It stays in the zone the radio is on if that zone has the channel, otherwise it goes to All Channels. The channel's own offset and tone are used; if the station's packet names a different one, the map bar says so. With no saved channel, the VFO is tuned as before.

## 1.14, 9 December 2026: map filters, signal strength, offset and tone, talk groups, SSTV

Needs newer firmware for some of it: KD7YCX Edition v1.6 or later (link version 11) for talk groups, the offset and tone on the display, the tone scan and the signal strength. With v1.5 those are missing or say that newer firmware is needed, and everything else works as before.

**Signal strength and direct or through a digipeater** (KD7YCX Edition firmware v1.6 or later for the strength; whether a packet came direct is read from its path, so that part works on every packet already kept):

- Every packet keeps the strength it came in at (the radio's meter while it was on the air), in `heard.log` too. The Packets page has a **Signal** column (S6 -104 dBm), and the CSV file a Signal (dBm) column. For a packet that came through a digipeater, it is the digipeater's signal.
- The map's station card says at the top right **DIRECT** with the strongest direct reading, its strip on the radio display's green, or **DIGI** with the digipeater's reading; the line under it says which digipeater ("via W7MOT-3").
- On the map, a station heard direct has signal bars after its callsign, one to five; one heard through a digipeater has none. A station counts as direct when any of its packets in the Heard filter's time came direct.
- A **Filters** key on the map bar in place of the Type, Heard and Signal choices. It opens one window with every filter together: heard direct (with the signal: any, S9 and up, below -100 dBm) or through a digipeater; how long ago; how far from you; only stations that name a voice frequency; the packet types and the kinds of station (cars, homes, weather stations, digis and igates...) as tick boxes, several at once. Each choice shows how many stations it would leave; the map follows as you tick; Done keeps it, Cancel puts it back. The key lights up and says how many filters are on.
- Zoomed out (below a city's size), stations heard through a digipeater show without their callsign until pointed at, picked or just heard; those heard direct keep it, and are labelled first.
- With a station's card open, a dashed line from it to the digipeater it came through and on to this station, when the digipeater is on the map.
- The digipeater heard is the callsign before a used-up alias (W7MOT-3 in "W7MOT-3*,WIDE2*"); it was shown as WIDE2. This also changes the Through column and the Heard page.
- On a narrow window the map bar's Center on me and All stations show as pictures alone, then Center on new goes, so that Filters fits.

**Offset and PL tone** (KD7YCX Edition firmware v1.6 or later):

- The radio's display shows the offset and the tone, between the frequency and the signal reading: OFFSET -0.600 over PL 100.0, or SIMPLEX and NO TONE. The Channel page's list has a **Tone** column. The window opens wider so that they fit.
- **Click either line to set them**, on the VFO or on a channel: two boxes, the offset (in MHz or kHz, any value, + or -; empty for simplex; the transmit frequency shows as you type) and the tone (PL or DCS; empty for none; 103 is taken as 103.5), a tone squelch tick box, and **Set**. On a stored channel Set saves the channel in the radio.
- **Scan** finds a repeater's PL tone: the radio tries each tone in turn, only while a signal breaks the squelch, and stops on the one the signal sends. That tone becomes the one sent and waited for; on a stored channel it is saved into the channel at once. The display shows SCAN PL 71.9 while it runs; SCAN on the display stops it. Also in the New and Edit window, for the channel the radio is on.
- The New and Edit window's offset key knows GMRS repeaters: +5 MHz on 462.550 to 462.725 MHz. It did nothing there.
- The Audio tab no longer shows how many recordings there are; it says REC while recording.

**Talk groups** for a DMR channel, in the New and Edit window (KD7YCX Edition firmware v1.6 or later; older firmware keeps the talk group box and the TG list choice): a list of the channel's talk groups, each with its name: click the one the channel transmits on (the radio starts on it whenever it comes to the channel; Left and Right switch to the others). Type a number and a name and press Add (the name fills in by itself for a talk group the radio or the built-in list of common Brandmeister groups knows); the pencil (or a double click) changes a row's number or name in place, and a new name is written to the radio's contact for that talk group, so it shows on every channel that has it; the cross takes one out; **Copy a TG list** starts from one of the radio's lists. Saving looks after the radio's TG lists: the channel's own list is written again, a list with just those talk groups is used, or a new one is made named after the channel; a list that other channels use too asks whether to change it for all of them or only this channel. One talk group alone needs no list. Contacts for new talk groups are made by the radio.

**SSTV**, a new page after Audio: SSTV pictures sent and received on FM, through the link's sound (KD7YCX Edition v1.3 or later to receive, v1.4 or later to send).

- **Receive**: tick it and every SSTV picture the radio hears is drawn as it comes, then kept as a PNG in the Pictures folder, listed with when, the mode, the channel and the frequency. A picture cut off part way is kept if an eighth of it came. Robot 36 and 72, Martin 1 and 2, Scottie 1, 2 and DX, PD 50, 90, 120 and 180, recognised by the picture's own header; a sender whose clock is a little out still gives an upright picture.
- **Send a picture**: choose one, and it is cut to the mode's shape, the station's callsign put in its corner (the Callsign tick box), and sent with the PTT at once. Robot 36 (37 seconds) unless another mode is chosen. Stop ends it.
- Connected packet heard on the channel (Winlink, a BBS) is no longer taken for APRS.
- **Download a recording as MP3**: a **Download as** choice (WAV or MP3) on the Audio page's bar, after Shortest, sets what the Download keys save (an MP3 is about half the size); it is remembered, and the Save window's "Save as type" can still change it. The MP3 is made by Windows' own encoder; Windows N needs its Media Feature Pack for it.
- **New starts from what the radio is on**: the offset, the tones, the colour code and the time slot are filled in as well as the frequency, so a VFO set for a repeater is saved without typing them again.
- A station's tone is read in more of the ways people write it, and taken as the radio's nearest: T104 or "PL 104" (rounded) is 103.5 Hz, T72 is 71.9, and "Tone: 100", PL=100.0, 123.0Hz, a bare 162.2 after the frequency and "DCS 023" are read.
- **Messages acknowledged in more of the ways radios answer**: a reply that ends with a carriage return or a line feed (as one station's radio does) was shown with its number, "good{44", and never acknowledged, so that station went on sending it; an acknowledgement given in passing in a reply ("{44}A01") now marks ours delivered; and so does one an igate brings from the internet onto the air. A message number written back in small letters still counts.

## 1.13, 8 December 2026: channels made on the PC, repeaters from the map, beacons

Needs newer firmware for some of it: KD7YCX Edition v1.5 or later (link version 10) for New, editing a channel, Tune radio with the shift and tone, the colour code and the SSID. With v1.4 those are dim or say that newer firmware is needed, and everything else works as before.

**Channels**

- **New**, on the Channel page between Mode and Squelch: add a zone (a name), or a channel. For a channel, choose FM, FMN or DMR, then its name, the zone to put it in, the receive frequency and the offset, then the tones (FM) or the colour code, time slot, talk group and TG list (DMR). It is written to the radio's memory, as the radio's own Radio Setup would.
- **Double-click a channel** to edit it in the same window: name, mode, frequency and offset, tones, colour code, time slot, talk group and TG list. Power, squelch and the radio's other settings for the channel stay as they were.
- **CC flag** on the radio's display on DMR, beside TS1: the colour code. Click it to count it up, with Shift held to count it down.

**Maps**

- **Tune radio.** Some stations say in their packets which repeater or frequency they are on. The map now marks those stations with a green corner and the frequency beside the callsign, and the station's card says what to set ("Talk on 145.310 MHz FM, -600 kHz, tone 107.2 Hz both ways"). **Tune radio** on the card puts the radio there on its VFO, with the shift and tone, or the colour code and time slot for a DMR repeater. The radio leaves the APRS frequency when it does, so packets stop until you go back.
- **QRZ** on a station's card opens its page on qrz.com in your browser.
- **A search box** at the left of the Maps bar: as you type, only the stations that match stay on the map. Enter fits the map to them. Street, Topo and Dark moved to the right end of the bar.
- **Center on new waits while a station's card is open**, so the map does not jump away from the station you are reading.

**APRS**

- **Send Beacon**, beside Save as CSV: sends this station's position from the PC, with a picture for the map (house, car, truck, van, RV, person on foot or boat) and an optional comment. **How often**: just once, or every 10, 15, 20, 30 minutes or every hour until you stop it. Beside the key it says whether it went out and whether a digipeater repeated it. It waits, and says why, when the radio is not on an APRS frequency, is on DMR, is scanning or does not know where it is.

**Settings**

- **This station's SSID**: the number after your callsign (KD7YCX-7), chosen from the usual list. It is set in the radio itself, so the radio's own beacon and messages use it too.

**Audio**

- **The Channel filter follows the radio.** When the radio goes to another channel, or its scan stops on a station, the list shows that channel's recordings. A channel picked by hand stays until the radio moves.
- **A level meter while recording**: the bars at the bottom of the deck show how loud the sound coming from the radio is.
- The deck is now light, like the rest of the page.

**Fixed**

- **Your own place on the map and in distances** was wrong for anyone with a location set in the radio (KD7YCX showed near Maricopa instead of north Phoenix). The fault was in the firmware; v1.5 fixes it.
- **A place typed on the Settings page now wins** over the radio's. Before, it was ignored whenever the radio had a location of its own. Clear goes back to the radio's.

**Look**

- The radio's panel at the top is grey instead of blue, lighter than the band behind it, with keys to match.
- Keys, panels, tick boxes and tabs have softly rounded corners again.

## 1.12, 7 December 2026: the stations on a map

No new firmware: the same as 1.11 (KD7YCX Edition v1.4 or later for everything; older versions work with less, as before).

- **A new Maps page**, the second tab. Every station the radio hears that sends a position is shown on a map, with its callsign beside it. Drag the map to move it; zoom with the mouse wheel, the **-** and **+** keys, or a double-click. Three maps: **Street**, **Topo** (hills and contours) and **Dark**. A station not heard for 30 minutes turns grey.
- **Click a station** to open its card: what kind of station it is, when it was heard, how far away it is and in which direction, what it said, and where the radio heard it. **Message** starts a conversation with it, **Details** opens its window.
- **The sender and the receiver stand out.** The station that sent the last packet is drawn in red: red rings spread from it as its packet comes in, and its label stays red until the next packet. When the packet is a message or an acknowledgement for another station, that receiver is edged in red and a red arrow points from the sender to it, even when it is off the edge of the map. The **Last heard** plate at the top left says who sent it and what they sent; click it to go there.
- **Center on new**: tick it and the map glides to each station as it is heard.
- **Type** and **Heard** filters: show only the stations that sent one kind of packet (the list fills in by itself with the kinds heard so far), and only those heard in the last minute, 5 minutes, and so on up to 24 hours, or any time. Each line in the menus says how many stations it would show.
- **Center on me** goes to this station; **All stations** fits them all on the map. The map opens where you left it.
- The map is the first part of the program that uses the internet: the map pictures come from OpenStreetMap and OpenTopoMap. They are kept on the PC for a week, so places already seen show without the internet. The stations themselves still come only from the radio.
- **Click the figures of the frequency** on the radio's display to change them: a click counts that figure up, a click with Shift held counts it down. A moment after the last click the radio goes to the new frequency, on its VFO, which also stops a scan.
- **The Heard page is now called APRS.**
- **Heard on**: every packet now keeps the frequency and the channel it was heard on. A station's window shows it, and so does the packets' CSV file.
- **Audio page:** each time the squelch closes, what comes next is a recording of its own (before, one recording ran on across several stations). An **All** key beside Channel shows every channel's recordings. The deck's display is silver.
- The numbers on the tabs are on round badges.

## 1.11, 7 December 2026: talk on the radio from this PC

Needs newer firmware: KD7YCX Edition v1.4 or later (link version 8). With older firmware the PTT key is dim, Scan-skip and the time slot are missing, and everything else works as before.

- **A PTT key** at the far right of the radio's panel at the top. Hold it down to talk: the radio transmits until you let go, and the key turns red while it does. Space or Enter held on the key works too. FM and DMR: the radio transmits as if its own PTT were held, with the channel's tone on FM, its contact and time slot on DMR, and its talk timer and time-out.
- **Talking on the radio from this PC**, a new card on the Settings page: choose the **microphone** (the one Windows uses, or any other), or a **sound file**, MP3 or WAV, to send in its place. With a file chosen, PTT plays it from its start and the radio stops at its end. **Level** sets how loud it goes out.
- A key pressed on the radio while it transmits for the PC ends the transmission at once, and so does the channel's time-out timer. The program says why under the band.
- **Scan-skip** on the Channel page: a tick box on every channel. A ticked channel is left out of the radio's scan, so it is not heard or recorded while scanning. This changes the channel saved in the radio (its skip setting, as the radio's own channel details would).
- **The channel's number** on the radio's display (CH 14), as the radio shows it. On DMR the display also shows the **time slot** (TS1 or TS2): click it to change it. On DMR the Channel page has a **Time slot** choice where FM has the squelch.
- **Arrows beside the frequency** on the Channel page: up or down 0.01 MHz a click (0.1 MHz with Shift held), and the radio goes there at once.
- **Channel page:** smaller keys and rows, like the Audio page.
- **Audio page:** smaller keys and rows, and more room for the list. The recorder's two choices are now in the bar over the list, beside Channel: **Skip APRS** and **Shortest**, which can now also be 15 or 20 seconds. **Keep recordings for** is gone: recordings are no longer deleted by themselves, only when you delete them.

## 1.10, 6 December 2026: record what the radio hears

The first version published since 1.7: it has 1.8 and 1.9 in it too.

Needs the same firmware as the Listen key (KD7YCX Edition v1.3 or later).

- **A new Audio page.** At the top is a deck made like the radio's display. Press **REC**, and every time the radio's squelch opens, what it hears is saved as a recording. While recording is on, the REC key is lit red and a **● REC** flag shows on the deck's display and on the radio's display at the top, so it can be seen from every page. The REC light at the left comes on while a recording is being made, and the Audio tab says REC.
- **The list of recordings** shows when each was made, the channel, the frequency, the mode and how long it is. Click a column's heading to sort by it.
- **Play them back** with the keys on the deck: back to the recording before, play or pause, on to the recording after. When one ends, the next one plays. A double-click on a row plays it, and a click on the bars under the time jumps to that place. While a recording plays, the Listen key's live sound waits.
- **A volume knob on the deck**, for playing back. It is apart from the Listen key's knob.
- **Channel**, over the list: show one channel's recordings, or All. Recordings made on the radio's VFO are under DMR, VHF and UHF. When the page opens it shows the channel the radio is on.
- **Download and Delete keys** on every row. Download saves a copy of the recording where you choose, starting in Downloads.
- **Tick boxes** on every row, and one in the heading that ticks them all. **Delete selected** deletes the ticked ones, asking once.
- **Shortest to keep** (1 second to begin with): anything shorter is not kept.
- **Leave out APRS packets** (on to begin with): a short burst that the radio decoded as a packet is not kept.
- **Keep recordings for** one week, one month (to begin with), three months, or always. Older ones are deleted by themselves.
- The recordings are ordinary sound files (WAV) that any PC can play. **Open the folder** shows them. Right-click a row to delete it or to find its file.

## 1.9: hear the radio on the PC

Not published by itself: it is in 1.10.

Needs new firmware on the radio (KD7YCX Edition v1.3 or later) for the sound. With older firmware everything else works as before.

- **A Listen key** at the right of the radio's display, with a small loudspeaker on it. Press it, and what the radio hears is played on the PC's speakers or headphones as well: FM, and DMR calls. Press it again to stop.
- **A volume knob** over the Listen key. Drag it up to turn the sound up and down to turn it down, or turn the mouse wheel over it. The ring of dots round it shows the volume, lit while you listen. While it turns, the radio's display shows VOL and the volume in place of the signal meter.
- The radio's own speaker plays as before. Its volume knob does not change the loudness on the PC, so the radio can be turned down and listened to from the PC.
- On the **Settings** page, **The radio's sound on this PC**: the same switch, the same **Volume** as the knob, and **Soften FM sound**, which takes the treble down. If FM voices sound dull, switch it off.
- The loudness is evened out, so that a quiet station and a loud one come out about the same.
- The **Details** page says how much sound came and whether any was lost on the way.
- Receive only: nothing from the PC is transmitted.
- **Headings and tags in ordinary spacing.** The small capitals (POSITION, WHAT IT SENT, SCANNING) were spaced out letter by letter, and on Windows came out with gaps as wide as the letters. They are now written as plain words.
- **The band at the top is grey** in place of blue, as dark as the blue was. The title bar on Windows 11 is the same grey.

## 1.8: the look of an instrument

Not published by itself: it is in 1.10.

The same program, and it does what 1.7 did. All of it is drawn again, to go with the radio's display at the top: the window is the front of an instrument.

- **Square panels with a hard edge** on a steel grey, in place of the white cards with round corners.
- **Lists ruled like a ledger**: headings in small capitals on a strip of their own, a line under every row.
- **Keys to press**, with an edge and a light from above. Send, New message and Tune are dark blue. The mode and the units are banks of keys: the one chosen is dark, with a small lamp lit.
- **A slide switch** that says ON or OFF, and **a fader** over a scale for the squelch.
- The channel the radio is on is marked **ON NOW** in the colours of the radio's display, and what you sent in a conversation is on slips of the same green-yellow.
- The tab of the page that is open is a grey plate joined to the page.
- A heading that sorts a list lifts under the pointer, and the pointer becomes a hand.
- The band at the top a little lighter.

## 1.7, 6 December 2026: OpenGD77 Companion

The first version published. Called APRS Companion up to 1.6, renamed because it is meant for more OpenGD77 radios than the MD-9600 in time.

- **The radio's model** is shown over the callsign at the top: TYT MD-9600, where it said CONNECTED. The Details page has it too.
- **A search on the Messages page.** Each word typed is looked for, anywhere and in any order, in the callsigns and the messages. The list keeps the conversations that have them, and the words are marked in yellow, in the list and in the conversation.
- Ctrl+F goes to the search box of the Heard, Messages and Packets pages.
- A message that arrives no longer moves the conversation away from an older message being read.
- The program is `OpenGD77-Companion.exe`, and keeps its files in `%APPDATA%\OpenGD77-Companion`. The first start moves in everything APRS Companion had saved.

## 1.6: the radio set by hand

- On the Channel page, a card to put the radio on any frequency (its VFO), to choose FM, FMN or DMR, and to set the squelch.
- One click on a channel puts the radio on it.
- Channel up and down keys on the radio's display at the top, through the zone picked on the Channel page.
- A click on the mode on the display goes to the next mode; a click on the power goes to the radio's next power setting.

## 1.5: the radio's scan

- Scan, Nuisance and Continue keys beside the display at the top work the radio's own scan, with SCAN on the display while it scans.
- A 12.5 kHz channel shows FMN, as on the radio.
- The top band a little bluer.

## 1.4: the radio's display

- The top of the window shows the radio's display: the channel and frequency, a green light while receiving and a red one while transmitting, a signal meter, and the power it is set to while transmitting.

## 1.3

- Stop trying to send a message nobody answers.
- Delete a conversation.

## 1.2: a new look

- The same program, drawn with care: a dark blue band at the top, cards, colours that mean something.

## 1.1: messages and more

- Messages: write to a station, see whether it arrived, answers in a conversation; a sound and the taskbar button flashing when one comes in.
- Positions in every APRS form made readable, with distance and direction from this station.
- A window for each station with all it sent.
- The Packets page, CSV files of the lists, the Settings page.
- The radio's zones and channels, and putting the radio on another channel.

## 1.0

- Finds the radio by itself on any COM port, lists the stations it hears, and shows on the Details page everything it found on the way.
