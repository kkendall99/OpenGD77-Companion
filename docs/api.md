# The Companion's API

The OpenGD77 Companion can be run by other programs: your own scripts, a web page on a phone, Home Assistant, Node-RED. They ask it over HTTP and get JSON back, and two WebSockets carry events and live sound. Whatever the window does, a program can do through the API: change channels, tune the VFO, read the Heard list and the packets, send and receive APRS messages, send a beacon, read and change channels, talk groups and Channel Watch, play, save and download recordings, transmit sound, send and receive SSTV pictures, run the Waterfall band scan and change the settings.

It is off until you turn it on, and nothing gets in without the password.

## Turning it on

On the **Settings** page, in the group **API**:

- **Active**: on or off.
- **Password**: 8 characters or more. **Show** shows it as typed. It is kept in `settings.ini` in the data folder, as the other settings are, so anyone who can open that folder can read it.
- **Port**: 8077 unless you change it.
- **Network**: which networks may connect. It shows the network the PC is on, found by itself. On a PC with more than one network (Ethernet and Wi-Fi, a VPN, a virtual machine's network), type the right one instead: `192.168.115.*`, `192.168.115.0/24`, a single address such as `192.168.115.20`, or several with commas between. Empty the box to go back to the network found. The PC itself (`127.0.0.1`) is always let in.
- **Address** shows where to reach it, such as `http://192.168.115.20:8077/api`, or why it is not running (the password too short, the port in use by another program).

A box takes effect on Enter or when you click out of it. The first time the API starts, Windows may ask whether the Companion may accept connections on private networks: say yes, or only this PC will reach it.

## Who can reach it

A connection from an address outside the networks allowed is hung up on before anything is read, password or not. Only the networks you allow and the PC itself get as far as the password.

### From the internet, through a proxy

Plain HTTP on the home network carries the password unencrypted, which is fine at home but not across the internet. To reach the API from outside, put a reverse proxy on the home network (nginx, Caddy, a router's own) that takes HTTPS from the internet and passes requests to the Companion. The proxy's address must be in the allowed networks, which it is when it is on the same network.

The proxy should:

- pass `Authorization` through unchanged;
- add `X-Forwarded-For`, so that the Companion can tell one client from another (the lockout below counts by the last address in it);
- pass WebSocket upgrades for `/api/events` and `/api/audio`;
- leave the path as it is, or strip its own prefix so that the Companion sees `/api/...`;
- not buffer `/api/audio/live.wav`, which never ends.

nginx, for example:

```nginx
location /api/ {
    proxy_pass http://192.168.115.20:8077;
    proxy_http_version 1.1;
    proxy_set_header Upgrade $http_upgrade;
    proxy_set_header Connection $connection_upgrade;   # map $http_upgrade $connection_upgrade { default upgrade; '' close; }
    proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
    proxy_buffering off;
    proxy_read_timeout 1h;
    client_max_body_size 64m;
}
```

## The password

Send it in one of these ways:

| How | Example |
|---|---|
| Bearer header | `Authorization: Bearer my-password` |
| Basic header (any user name) | `curl -u any:my-password ...` |
| In the address | `.../api/status?password=my-password` |
| A ticket | `.../api/events?ticket=3f9c...` |

A browser cannot put a header on a WebSocket or an `<audio>` element. For those, `POST /api/ticket` (with the password) returns a ticket that stands for the password for 2 minutes; put it in the address as `?ticket=`. A ticket can be used as many times as wanted while it lasts, and a WebSocket opened with it stays open after it runs out.

A wrong password is answered after one second. After 5 wrong passwords in 15 minutes, that client is locked out for 15 minutes (`429`, with `Retry-After`), the right password too; after 20 from one address (a proxy carrying many clients), that address is. Each wrong password and lockout is written in **Details**.

## Requests and answers

- Requests with a body send JSON (`Content-Type: application/json`), except the ones that send a file (a picture, a sound).
- Answers are JSON, except files (CSV, WAV, MP3, PNG).
- Times are UTC, like `2026-12-12T15:04:05.000Z`. Frequencies are in Hz, distances in km, bearings in degrees.
- `GET /api` lists every request the API takes, with a line about each.
- Any web page may call it (`Access-Control-Allow-Origin: *`); the password still has to be given.

An action that went through:

```json
{ "ok": true, "said": "Channel 3 of Local, 146.520 FMW" }
```

`said` is what the window would have said about it, when it said anything. Some answers add `data`.

An action that did not:

```json
{ "error": { "status": 409, "message": "The radio is not connected." } }
```

| Status | Meaning |
|---|---|
| 400 | The request is not one the API can read (not JSON, a bad time). |
| 401 | No password, or the wrong one. |
| 404 | No such request, channel, station, recording or picture. |
| 409 | It cannot be done now: the radio is not connected, it said no, it needs newer firmware, PTT is held already. The message says why. |
| 413 | The body is too large (64 MB at most). |
| 422 | A value is wrong; the message says which and what it should be. |
| 429 | Locked out after wrong passwords. |
| 503 | The radio did not send a list it was asked for. Try again. |
| 504 | The radio did not answer in time. |

When a request needs the radio's zones, channels or TG lists and the Companion has not read them yet, it reads them first, so that answer can take up to 25 seconds. Other requests that ask the radio wait for its answer, up to 12 seconds.

## What it can do

### The program and the radio

| Request | What it does |
|---|---|
| `GET /api` | Every request the API takes. |
| `POST /api/ticket` | A ticket for 2 minutes: `{"ticket": "...", "expiresInSeconds": 120}`. |
| `GET /api/status` | The link, the radio (channel, frequency, mode, tones, squelch, meter, Channel Watch, transmitting or receiving), the sound, PTT, the picture coming in, the Waterfall, the beacon, unread messages, and `dmrCall`: the DMR station talking now (as `GET /api/dmr/calls` gives a call), or `null`. |
| `GET /api/details?limit=500` | The Details log: `{"summary", "lines"}`, newest last. |
| `POST /api/radio/channel` | Go to a channel: `{"zone": "Local", "channel": "Simplex"}`. The zone by name or number, the channel by name or its number in the codeplug; no zone means the zone the radio is on. |
| `POST /api/radio/step` | The next channel or the one before: `{"direction": "up"}` or `"down"`. |
| `POST /api/radio/scan` | The radio's scan: `{"action": "start"}`, `"stop"`, `"nuisance"` (skip this channel) or `"continue"`. |
| `POST /api/radio/mode` | `{"mode": "FMW"}` (FM 25 kHz wide), `"FMN"` (12.5 kHz) or `"DMR"`. `"FM"`, as 1.16 named it, is taken for `"FMW"`. |
| `POST /api/radio/power` | `{"milliwatts": 5000}`: one of the radio's power levels. |
| `POST /api/radio/squelch` | `{"squelch": 1}` (open) to `21`. |
| `POST /api/radio/slot` | DMR time slot: `{"slot": 1}` or `2`. |
| `POST /api/radio/colourcode` | DMR colour code: `{"colourCode": 1}`, 0 to 15. |
| `POST /api/radio/frequency` | Tune the VFO: `{"mhz": 146.52}` or `{"hz": 146520000}`, with `"mode"` and `"squelch"` if wanted. |
| `POST /api/radio/offset` | Offset and tone of the VFO or the channel the radio is on: `{"offsetHz": 600000, "tone": "100.0", "toneSquelch": true}`. A tone is a PL tone (`"100.0"`) or a DCS code (`"D023"`, `"D023I"` inverted); `""` or `null` for none; `0` offset for simplex. |
| `POST /api/radio/tonescan` | Find the tone of a signal heard; `{"input": true}` listens on the repeater's input. |
| `POST /api/radio/callsign` | This station's callsign in the radio: `{"callsign": "KD7YCX"}`, 3 to 6 letters and digits, without an SSID. Firmware v1.10 or later. |
| `POST /api/radio/dmrid` | This station's DMR ID in the radio: `{"dmrId": 3186234}`. Firmware v1.10 or later; `GET /api/status` then gives it as `dmrId`. |
| `POST /api/radio/ssid` | This station's APRS SSID in the radio: `{"ssid": 9}`. |

### Zones, channels, talk groups, Channel Watch

| Request | What it does |
|---|---|
| `GET /api/zones` | The radio's zones; the last is All Channels. |
| `POST /api/zones` | Add a zone: `{"name": "Hiking"}`. |
| `GET /api/zones/{zone}/channels` | A zone's channels; the zone by number or name. |
| `GET /api/channels` | Every channel. |
| `POST /api/channels` | Add a channel: `{"name", "zone", "rxHz", "txHz" or "offsetHz", "mode", "rxTone", "txTone", "colourCode", "slot", "talkGroup", "tgList", "power", "rxOnly"}`. Name and receive frequency are needed; the rest as the New window has them. `"rxOnly": true` makes it receive only (firmware v1.10 or later). |
| `GET /api/channels/{number}` | One channel, by its number in the codeplug (1 to 1024). |
| `PUT /api/channels/{number}` | Change a channel: any of the fields of `POST /api/channels`. |
| `PUT /api/channels/{number}/skip` | Leave it out of the radio's scan, or put it back: `{"skip": true}`. |
| `DELETE /api/channels/{number}` | Delete a channel from the radio. It leaves every zone it is in and cannot be brought back. Firmware v1.10 or later, as the five below. |
| `GET /api/channels/{number}/zones` | The zones a channel is in, read from the radio: `[{"number": 0, "name": "Phoenix FM"}]`. All Channels is never listed. |
| `PUT /api/channels/{number}/zones/{zone}` | Put the channel in a zone; the zone by number or name. Already there is `ok`. 409 when the zone is full. |
| `DELETE /api/channels/{number}/zones/{zone}` | Take the channel out of a zone. It stays in the radio. |
| `PUT /api/zones/{zone}` | Rename a zone: `{"name": "Hiking"}`. |
| `DELETE /api/zones/{zone}` | Delete a zone. Its channels stay in the radio. **The zones after it move down one number:** read `GET /api/zones` again. |
| `GET /api/watch`, `PUT /api/watch` | Channel Watch: `{"channel": 12, "active": true, "scanOutput": true, "scanInput": false}`. |
| `GET /api/talkgroups` | The radio's TG lists. |
| `PUT /api/talkgroups/{list}` | Write a TG list: `{"name": "Local", "talkGroups": [91, 3100]}`. |
| `PUT /api/talkgroup-names/{talkgroup}` | Name a talk group in the radio's contacts: `{"name": "Worldwide"}`. |

A channel in the answers:

```json
{ "number": 12, "zone": "Local", "position": 3, "name": "Simplex", "rxHz": 146520000, "txHz": 146520000,
  "offsetHz": 0, "mode": "FMW", "rxOnly": false, "aprs": false, "skip": false, "power": "radio",
  "rxTone": "100.0", "txTone": "100.0", "toneText": "PL 100.0",
  "colourCode": null, "slot": null, "talkGroup": null, "tgList": null }
```

`power` is as the radio gives it: `"radio"` (the radio's own setting, Master), milliwatts such as `"40000"`, or `"+W-"`; `null` from firmware older than v1.7. The DMR fields are `null` on an FM channel.

### APRS: stations, packets, messages, beacon

| Request | What it does |
|---|---|
| `GET /api/stations?limit=1000&since=2026-12-12T00:00:00Z&withPosition=true` | Stations heard, newest first. |
| `GET /api/stations/{call}` | One station: what it is, what it sent, where it is, how far and which way from you, its weather, the voice frequency it gives. |
| `GET /api/stations/{call}/packets?limit=200` | Its packets, newest first. |
| `GET /api/stations/{call}/track?minutes=60` | Its positions, oldest first. |
| `POST /api/stations/{call}/tune` | Tune the radio to the voice frequency the station gives, as **Tune radio** on the map does. |
| `GET /api/packets?limit=1000&since=...&from=W7ABC-9` | Every packet, newest first. |
| `GET /api/messages` | Conversations: who with, how many messages, how many unread, the last one. |
| `POST /api/messages` | Send a message: `{"to": "W7ABC-9", "text": "Hello"}`. |
| `GET /api/messages/{call}` | A conversation's messages, oldest first. |
| `POST /api/messages/{call}/read` | Mark a conversation read. |
| `DELETE /api/messages/{call}` | Delete a conversation. |
| `POST /api/messages/{call}/{id}/stop` | Stop sending a message again. |
| `GET /api/beacon` | The beacon: symbol, comment, how often, when it last went, whether one can go now. |
| `POST /api/beacon` | Send this station's position now: `{"symbol": "Car", "comment": "Mobile", "everyMinutes": 10}`. `everyMinutes` is 0 (only now), 10, 15, 20, 30 or 60. The symbols are the ones on the APRS page (House, Car, Pickup truck, Van, RV, Person on foot, Boat ...). |
| `DELETE /api/beacon` | No more timed beacons. |
| `GET /api/export/heard.csv`, `packets.csv`, `messages.csv`, `callsigns.txt`, `dmr.csv` | The files the pages save (`dmr.csv`: the DMR page's Save List, every call kept). |
| `GET /api/export/station/{call}` | A station's packets as CSV. |

A station:

```json
{ "call": "W7ABC-9", "lastHeard": "2026-12-12T15:04:05.000Z", "what": "Car", "via": "direct", "direct": true,
  "count": 14, "kinds": ["position", "status"], "lastText": "On my way home",
  "position": { "latitude": 33.45, "longitude": -112.07 }, "positionTime": "2026-12-12T15:04:05.000Z",
  "distanceKm": 12.4, "bearingDeg": 287.5, "weather": null,
  "heardOn": { "frequencyHz": 144390000, "channel": "APRS", "channelNumber": 40, "dbm": -97 },
  "voice": null, "qrz": "https://www.qrz.com/db/W7ABC" }
```

A message's `state` is `received`, `waiting` (not on the air yet), `sent` (no acknowledgement yet), `delivered`, `rejected` or `failed`.

### Sound

| Request | What it does |
|---|---|
| `GET /api/audio/live.wav` | What the radio hears, as it hears it: a WAV that never ends, 8000 samples a second, 16-bit, one channel. Silence fills the gaps, so a player keeps time. |
| `POST /api/audio/save` | SAVE TRANSMISSION: keep the transmission going now, or the one just heard. |
| `GET /api/recordings` | The recordings, newest first, each with its `url`. A DMR recording has its `caller`: `{"id", "caller", "private", "talkGroup", "to", "radioName"}`; `null` on FM. |
| `GET /api/recordings/{file}` | A recording as WAV, or `?format=mp3`. |
| `DELETE /api/recordings/{file}` | Delete one. |
| `POST /api/recordings/delete` | Delete several: `{"files": ["...", "..."]}`. |
| `POST /api/recordings/join` | Several joined into one file, oldest first: `{"files": [...], "format": "mp3"}`; the answer is the file. |
| `POST /api/playback` | Play a recording on the PC's speakers: `{"action": "play", "file": "..."}`, `"pause"`, `"resume"`, `"stop"`, `{"action": "seek", "ms": 30000}`. |
| `POST /api/ptt` | Press PTT and talk from the PC's microphone, or play the sound file chosen in Settings: `{"source": "microphone", "seconds": 30}`. It lets go after `seconds` (60 if not given, 600 at most); a file lets go when it ends. |
| `POST /api/ptt/sound` | Transmit a sound file sent as the body (WAV or MP3); PTT lets go when it ends. |
| `DELETE /api/ptt` | Let PTT go now. |

Transmitting needs the radio on a channel or frequency it may transmit on, with nothing else holding PTT; the answer says so when it cannot.

### DMR: who is talking

Needs firmware KD7YCX Edition v1.9 or later. A call is one press of a station's PTT.

| Request | What it does |
|---|---|
| `GET /api/dmr/calls` | The calls heard, newest first, the station talking now first (`"talking": true`). `?limit=` (1000 if not given), `?before=2026-12-13T15:04:05Z` (those that began before), `?search=` (each word looked for in the callsign, name, place, talk group, channel and ID, as the page's search). |
| `GET /api/dmr/callers/{id}` | What RadioID.net's list says of a DMR ID (`known`, `callsign`, `firstName`, `lastName`, `city`, `state`, `country`, `from`), `talking` (they talk now), and `calls`: the keys of their calls kept. |
| `POST /api/dmr/calls/delete` | Delete calls from the list: `{"keys": ["...", "..."]}`. Their recordings are kept. |
| `POST /api/dmr/calls/tune` | Put the radio where a call was heard: `{"key": "..."}`. It goes to its own channel for the call, with the call's time slot, colour code and talk group (a private call's talk group is left alone); with no channel for it, its VFO is tuned. `{"already": true}` when it is there. Needs firmware v1.10 or later. |
| `GET /api/dmr/names` | The names list: `names` (how many), `listDate`, `fetching`, `problem` (why the last fetch failed, or `null`), `lookUp` (the Settings tick). While it is written into the radio: `pushing`, `pushPercent`, `pushSecondsLeft`; `pushText` says how it goes or how it ended. |
| `POST /api/dmr/names/fetch` | Look for a newer list now, as **Fetch now** does. |
| `POST /api/dmr/names/push` | Write the list into the radio, as **Push to radio** does, without asking first. Several minutes, in which the radio cannot be used and counts as not connected; then it restarts. |
| `POST /api/dmr/names/push/stop` | Stop that. The radio then has no names list. |

A call:

```json
{ "key": "20261213210211250-3104123", "start": "2026-12-13T21:02:11.250Z", "ms": 14000, "talking": false,
  "id": 3104123, "callsign": "W7ABC", "name": "Kevin", "caller": "W7ABC Kevin", "from": "Phoenix, Arizona", "radioName": "",
  "private": false, "forMe": false, "talkGroup": 3104, "to": 3104, "talkGroupName": "Arizona",
  "slot": 1, "colourCode": 1, "frequencyHz": 449625000, "channel": "AZ Statewide", "dbm": -73, "recording": "....wav" }
```

`callsign`, `name` and `from` come from RadioID.net's list when it has the ID (and **Look up callers' names** is ticked), otherwise from the name the radio gave (`radioName`); `caller` is then `ID 3104123` when there is neither. A private call has `"private": true`, `talkGroup` `null` and `to` the ID called; `forMe` when that is this radio's own ID. `dbm` is the strongest the radio's meter read while it lasted, `null` when none was read; `recording` the file of its recording, `null` when none. The names are looked up when asked, never stored with the call: a list fetched later names old calls too.

### SSTV pictures

| Request | What it does |
|---|---|
| `GET /api/pictures` | Pictures received, newest first, each with its `url`. |
| `GET /api/pictures/incoming.png` | The picture coming in now, as far as it has come. |
| `GET /api/pictures/{file}` | A picture received, as PNG. |
| `DELETE /api/pictures/{file}` | Delete one. |
| `POST /api/sstv/send?mode=Robot 36` | Send a picture: JPEG, PNG, BMP or GIF as the body. No mode means the one set in Settings. |
| `POST /api/sstv/stop` | Stop the picture going out, or end the one coming in. |

### Waterfall

| Request | What it does |
|---|---|
| `GET /api/waterfall` | The band scan: its range, the newest reading and the strongest of each frequency. |
| `POST /api/waterfall/start` | Start it: `{"fromHz": 144000000, "toHz": 148000000, "waitMs": 5, "listen": true}`. `waitMs` (how long each frequency is listened to) is 2, 3, 4, 5, 6, 8, 10, 15 or 25; `listen` is **Keep listening**. What is left out is as the Waterfall page has it. Needs firmware v1.7. |
| `POST /api/waterfall/stop` | Stop it. |
| `GET /api/crossband` | The crossband repeater: `running`, `state` (`off`, `listening`, `out`, `back`, `timed out`) and its settings, in the form `start` takes them. |
| `POST /api/crossband/start` | Start it: `{"in": {"hz": 446000000, "tone": "100.0", "mode": "FMN"}, "out": {"hz": 146340000, "tone": "0", "mode": "FMW", "powerMw": 5000}, "both": true, "back": {"inHz": 146940000, "inTone": "0", "outHz": 446000000, "outTone": "0", "powerMw": 5000}, "squelch": 10, "hangMs": 500, "level": 50, "record": true}`. `in` and `out` are on different bands. Each side has one frequency: `in.hz` and `out.hz`, listened to and transmitted on. `back` is only for a side that is a repeater: `inHz` is where a repeater as the output is heard (`out.hz` is its input), `outHz` where the radio transmits on the input's side; its tones and power are for `both`. What is left out is as the Crossband page has it, and a side given a new frequency is simplex on it. Needs firmware v1.11. |
| `POST /api/crossband/stop` | Stop it: the radio goes back to where it was. |

### Satellites

What the Satellites page shows and does. The passes are those the page lists: the satellites ticked in **My satellites**, at or above the page's **Show**, for the next 48 hours. Times are UTC.

| Request | What it does |
|---|---|
| `GET /api/satellites` | My satellites: each with `name`, `catalogue`, `show`, `tell`, `go` (the three ticks), `uses`, `mode` (`"FMW"` or `"FMN"`: the mode the radio is put on it in), its `voice`, `aprs` and `other` frequencies (`downHz`, `upHz`, `tone`, `armTone` in Hz, `path`, `callsigns`), `orbitDataDays` and `orbit` (`"ok"`, `"none"`, `"too old"`, or why it is not worked out). |
| `GET /api/satellites/passes` | The passes, soonest first, one up now first. `?satellite=` (a name or catalogue number), `?limit=`. Also `location` (where they are worked out for) and `problem` (why there are none, or `null`). |
| `GET /api/satellites/now` | Where each satellite shown is now: `up`, `azimuth`, `elevation`, `rangeKm`, `rangeRateKmS`, and `receiveHz` and `transmitHz` with the Doppler shift taken off. |
| `GET /api/satellites/track` | The satellite the radio is kept on: `{"on": false}` when none. `live` is whether **Track Live** is on. |
| `POST /api/satellites/track` | Put the radio on a satellite, as a click on its pass does: `{"satellite": "ISS", "use": "aprs"}`. `satellite` is a name or catalogue number; the pass is the one under way, or the next. `use` is `"voice"`, `"aprs"` or `"other"`, and is kept as the page's **Radio on**; left out, it is as the page has it. The radio goes to its VFO and is kept on the shifted frequencies until 30 seconds after the satellite has set. `404` when the satellite has no pass listed. |
| `DELETE /api/satellites/track` | Put the radio back where it was (**Back**). |
| `POST /api/satellites/live` | Turn **Track Live** on: the radio is put on each listed pass as its satellite rises, as a click would, and put back where it was after it. Kept, as the page's key. |
| `DELETE /api/satellites/live` | Turn **Track Live** off. A radio on a satellite stays on it until it has set. |
| `POST /api/satellites/arm` | Send the arm tone of the satellite the radio is on for two and a half seconds (SO-50's 74.4 Hz), then its own tone again. The radio transmits. `409` when the satellite has none, or the radio is not on its voice frequencies. |
| `POST /api/satellites/beacon` | Send this station's place through the satellite the radio is on (**Send beacon**), with the satellite's path. `409` with the reason when it cannot go: the radio is not on a satellite's APRS frequencies, this station has no place or callsign, or a beacon went out less than 30 seconds ago. |
| `GET /api/satellites/orbits` | The orbit data: `satellites` (how many), `fetchedUtc`, `fetching`, `problem`, `mayFetch`, `mayFetchAtUtc`. |
| `POST /api/satellites/orbits/fetch` | Fetch the orbit data from CelesTrak now (**Update**). CelesTrak asks for no more than one fetch in two hours: `409` says when the next may be made. |

A pass:

```json
{ "satellite": "ISS", "catalogue": 25544, "rise": "2026-12-16T11:40:38Z", "top": "2026-12-16T11:46:04Z", "set": "2026-12-16T11:51:30Z",
  "seconds": 652, "highest": 88.1, "riseAzimuth": 221.4, "topAzimuth": 131.0, "setAzimuth": 41.2, "path": "SW to NE",
  "up": true, "uses": "FM APRS", "radio": true }
```

The radio on a satellite (`GET /api/satellites/track`):

```json
{ "on": true, "tuned": true, "satellite": "ISS", "use": "aprs", "pass": { ... },
  "receiveHz": 145824160, "transmitHz": 145825840, "fine": true, "stepHz": 500,
  "arming": false, "canArm": false, "path": "ARISS", "heardThrough": ["W6ABC-7", "KG7XYZ"],
  "beacon": "Came back 20:18:35", "backTo": "APRS, 144.390 MHz" }
```

`fine` is `true` with firmware KD7YCX Edition v1.9 or later: the radio is then moved in steps of 500 Hz, with a menu open on it as well, and its Channel Watch waits until the satellite has set. Older firmware is moved in steps of 2.5 kHz. `heardThrough` are the stations whose packets the satellite repeated in this pass. Packets heard through a satellite are in `GET /api/packets` and the `packet` event like any other.

### Settings

`GET /api/settings` gives the Companion's settings; `PUT /api/settings` changes any of them, as the Settings and Audio pages would: `units` (`"metric"` or `"imperial"`: distances, speeds and heights), `weatherTemperature` and `radioTemperature` (`"celsius"` or `"fahrenheit"`, each on its own), `location` (`{"latitude", "longitude"}`, or `null` to use the radio's), `messageSound`, `messageFlash`, `listen`, `volume`, `softenFm`, `record`, `recordSkipPackets`, `recordShortestSeconds`, `playbackVolume`, `picturesReceive`, `pictureMode`, `pictureCallsign`, `talkMicrophone`, `talkFile`, `talkLevel`, `dmrLookUpNames`. Everything sent is checked before anything changes; a name the API does not know is a `422`.

The API's own settings (on or off, password, port, networks) can only be changed on the Settings page.

## Events: `/api/events`

A WebSocket that sends each event as it happens, as one JSON text message:

```json
{ "event": "packet", "time": "2026-12-12T15:04:05.000Z", "data": { ... } }
```

| Event | When, and what `data` holds |
|---|---|
| `status` | The status changed (at most four times a second): the same as `GET /api/status`. |
| `packet` | A packet heard: `{"packet": {...}, "station": {...}}`. |
| `message` | A message arrived, or one changed (acked, failed ...): the message, with `happened` (`"arrived"` or `"changed"`). |
| `answer` | The radio answered something asked of it: `{"what", "value", "result"}`, `result` being `"ok"` or why not. |
| `detail` | A line written in Details. |
| `recording` | A recording was saved. |
| `picture` | An SSTV picture was saved. |
| `waterfall` | A pass of the band scan: `{"fromHz", "stepHz", "dbm": [...]}`, one reading for each step, `null` where none was taken; or `{"ended": "..."}` when it stopped. |
| `channels` | The radio's zones, channels or TG lists changed: `{"changed": "..."}`. Read them again. |
| `dmr` | A DMR station began talking, their name came (a second in), or they stopped: `{"happened": "began", "changed" or "ended", "call": {...}}`, the call as `GET /api/dmr/calls` gives it. An ended call is in the list. |
| `satellite` | The radio was put on a satellite, moved off it or put back (`"happened": "radio"`); a satellite ticked **Tell me** rises within a minute (`"rises"`, with its `pass`); a packet of this station's came back through the satellite (`"repeated"`, with `via`, the callsign that repeated it). Each with `track`, as `GET /api/satellites/track` gives it. |

To get only some, open it as `/api/events?events=packet,message`, or send `{"events": ["packet", "message"]}` on the socket at any time (`[]` for all again).

## Live sound both ways: `/api/audio`

A WebSocket that sends what the radio hears as binary messages: 16-bit little-endian samples, one channel, 8000 a second, 20 ms at a time.

To transmit through it, send the text `{"ptt": true, "rate": 48000}` (the samples a second you will send, 8000 to 192000), then binary messages of 16-bit little-endian samples, one channel, at that rate. Send `{"ptt": false}` to let go. The Companion answers with text: `{"ptt": "asked"}`, `{"ptt": "on air"}`, and `{"ptt": "off"}` with a `problem` when it ended by itself or could not start.

PTT lets go by itself when no sound has come for 3 seconds, after 10 minutes, or when the socket closes, so a program that stops or loses its connection does not leave the radio on the air. Send sound at the pace it plays; up to a second of it is held, and more than that the oldest is dropped.

## Examples

### curl

```sh
P=my-password
A=http://192.168.115.20:8077/api
curl -H "Authorization: Bearer $P" $A/status
curl -H "Authorization: Bearer $P" -H "Content-Type: application/json" \
     -d '{"zone":"Local","channel":"Simplex"}' $A/radio/channel
curl -H "Authorization: Bearer $P" -H "Content-Type: application/json" \
     -d '{"to":"W7ABC-9","text":"Hello from my script"}' $A/messages
curl -H "Authorization: Bearer $P" $A/recordings          # each has a "url"
curl -H "Authorization: Bearer $P" -o last.mp3 "http://192.168.115.20:8077<url>?format=mp3"
curl -H "Authorization: Bearer $P" -H "Content-Type: audio/wav" --data-binary @announce.wav $A/ptt/sound
```

### Python

```python
import json, requests, websocket   # pip install requests websocket-client

API = "http://192.168.115.20:8077/api"
H = {"Authorization": "Bearer my-password"}

status = requests.get(API + "/status", headers=H).json()
print(status["radio"]["channelName"], status["radio"]["frequencyHz"])

requests.post(API + "/radio/frequency", headers=H, json={"mhz": 146.52, "mode": "FMW"})

ws = websocket.create_connection("ws://192.168.115.20:8077/api/events?events=packet,message", header=H)
while True:
    e = json.loads(ws.recv())
    if e["event"] == "packet":
        print(e["data"]["packet"]["from"], e["data"]["packet"]["text"])
    else:
        print("Message from", e["data"]["peer"], ":", e["data"]["text"])
```

### A web page

```html
<script>
const api = "http://192.168.115.20:8077/api";
const password = prompt("The Companion's API password");

async function ticket() {
  const r = await fetch(api + "/ticket", { method: "POST", headers: { Authorization: "Bearer " + password } });
  return (await r.json()).ticket;
}

(async () => {
  const t = await ticket();
  const events = new WebSocket(api.replace("http", "ws") + "/events?events=packet&ticket=" + t);
  events.onmessage = m => console.log(JSON.parse(m.data).data.packet.text);

  const audio = new Audio(api + "/audio/live.wav?ticket=" + await ticket());
  document.body.onclick = () => audio.play();   // browsers play only after a click
})();
</script>
```

### Home Assistant

In `configuration.yaml`, with the password in `secrets.yaml`:

```yaml
rest:
  - resource: http://192.168.115.20:8077/api/status
    headers:
      Authorization: !secret companion_bearer     # "Bearer my-password"
    scan_interval: 10
    sensor:
      - name: Radio channel
        value_template: "{{ value_json.radio.channelName if value_json.radio else 'Not connected' }}"
      - name: Radio frequency
        value_template: "{{ (value_json.radio.frequencyHz / 1e6) | round(4) if value_json.radio else none }}"
        unit_of_measurement: MHz
      - name: APRS unread messages
        value_template: "{{ value_json.unreadMessages }}"

rest_command:
  radio_channel:
    url: http://192.168.115.20:8077/api/radio/channel
    method: POST
    headers:
      Authorization: !secret companion_bearer
    content_type: application/json
    payload: '{"zone": "{{ zone }}", "channel": "{{ channel }}"}'
  aprs_message:
    url: http://192.168.115.20:8077/api/messages
    method: POST
    headers:
      Authorization: !secret companion_bearer
    content_type: application/json
    payload: '{"to": "{{ to }}", "text": "{{ text }}"}'
```

An automation can then call `rest_command.aprs_message` with `to` and `text`.

### Node-RED

- **http request** node: method and URL as above; under Authentication choose *bearer authentication* with the password, or add the header `Authorization: Bearer my-password` in a **change** node before it (`msg.headers`). Return *a parsed JSON object*.
- **websocket in** node, *Connect to* `ws://192.168.115.20:8077/api/events?password=my-password&events=packet,message`, then a **json** node: each message is an event.
