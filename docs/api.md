# The Companion's API

The OpenGD77 Companion can be run by other programs: your own scripts, a web page on a phone, Home Assistant, Node-RED. They ask it over HTTP and get JSON back, and two WebSockets carry events and live sound. Whatever the window does, a program can do through the API: change channels, tune the VFO, read the Heard list and the packets, send and receive APRS messages, send a beacon, read and change channels, talk groups and Channel Watch, play, save and download recordings, transmit sound, send and receive SSTV pictures, run the Waterfall band scan and change the settings.

It is off until you turn it on, and nothing gets in without the password.

## Turning it on

On the **Settings** page, in the group **Control from other programs (API)**:

- **Let other programs control this one**: on or off.
- **Password**: 8 characters or more. **Show** shows it as typed. It is kept in `settings.ini` in the data folder, as the other settings are, so anyone who can open that folder can read it.
- **Port**: 8077 unless you change it.
- **Networks**: which networks may connect. Leave it empty and the Companion uses the network the PC is on (the **Found** line shows which). On a PC with more than one network (Ethernet and Wi-Fi, a VPN, a virtual machine's network), type the right one: `192.168.115.*`, `192.168.115.0/24`, a single address such as `192.168.115.20`, or several with commas between. The PC itself (`127.0.0.1`) is always let in.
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
{ "ok": true, "said": "Channel 3 of Local, 146.520 FM" }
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
| `GET /api/status` | The link, the radio (channel, frequency, mode, tones, squelch, meter, Channel Watch, transmitting or receiving), the sound, PTT, the picture coming in, the Waterfall, the beacon, unread messages. |
| `GET /api/details?limit=500` | The Details log: `{"summary", "lines"}`, newest last. |
| `POST /api/radio/channel` | Go to a channel: `{"zone": "Local", "channel": "Simplex"}`. The zone by name or number, the channel by name or its number in the codeplug; no zone means the zone the radio is on. |
| `POST /api/radio/step` | The next channel or the one before: `{"direction": "up"}` or `"down"`. |
| `POST /api/radio/scan` | The radio's scan: `{"action": "start"}`, `"stop"`, `"nuisance"` (skip this channel) or `"continue"`. |
| `POST /api/radio/mode` | `{"mode": "FM"}`, `"FMN"` or `"DMR"`. |
| `POST /api/radio/power` | `{"milliwatts": 5000}`: one of the radio's power levels. |
| `POST /api/radio/squelch` | `{"squelch": 1}` (open) to `21`. |
| `POST /api/radio/slot` | DMR time slot: `{"slot": 1}` or `2`. |
| `POST /api/radio/colourcode` | DMR colour code: `{"colourCode": 1}`, 0 to 15. |
| `POST /api/radio/frequency` | Tune the VFO: `{"mhz": 146.52}` or `{"hz": 146520000}`, with `"mode"` and `"squelch"` if wanted. |
| `POST /api/radio/offset` | Offset and tone of the VFO or the channel the radio is on: `{"offsetHz": 600000, "tone": "100.0", "toneSquelch": true}`. A tone is a PL tone (`"100.0"`) or a DCS code (`"D023"`, `"D023I"` inverted); `""` or `null` for none; `0` offset for simplex. |
| `POST /api/radio/tonescan` | Find the tone of a signal heard; `{"input": true}` listens on the repeater's input. |
| `POST /api/radio/ssid` | This station's APRS SSID in the radio: `{"ssid": 9}`. |

### Zones, channels, talk groups, Channel Watch

| Request | What it does |
|---|---|
| `GET /api/zones` | The radio's zones; the last is All Channels. |
| `POST /api/zones` | Add a zone: `{"name": "Hiking"}`. |
| `GET /api/zones/{zone}/channels` | A zone's channels; the zone by number or name. |
| `GET /api/channels` | Every channel. |
| `POST /api/channels` | Add a channel: `{"name", "zone", "rxHz", "txHz" or "offsetHz", "mode", "rxTone", "txTone", "colourCode", "slot", "talkGroup", "tgList", "power"}`. Name and receive frequency are needed; the rest as the New window has them. |
| `GET /api/channels/{number}` | One channel, by its number in the codeplug (1 to 1024). |
| `PUT /api/channels/{number}` | Change a channel: any of the fields of `POST /api/channels`. |
| `PUT /api/channels/{number}/skip` | Leave it out of the radio's scan, or put it back: `{"skip": true}`. |
| `GET /api/watch`, `PUT /api/watch` | Channel Watch: `{"channel": 12, "active": true, "scanOutput": true, "scanInput": false}`. |
| `GET /api/talkgroups` | The radio's TG lists. |
| `PUT /api/talkgroups/{list}` | Write a TG list: `{"name": "Local", "talkGroups": [91, 3100]}`. |
| `PUT /api/talkgroup-names/{talkgroup}` | Name a talk group in the radio's contacts: `{"name": "Worldwide"}`. |

A channel in the answers:

```json
{ "number": 12, "zone": "Local", "position": 3, "name": "Simplex", "rxHz": 146520000, "txHz": 146520000,
  "offsetHz": 0, "mode": "FM", "rxOnly": false, "aprs": false, "skip": false, "power": "radio",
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
| `GET /api/export/heard.csv`, `packets.csv`, `messages.csv`, `callsigns.txt` | The files the pages save. |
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
| `GET /api/recordings` | The recordings, newest first, each with its `url`. |
| `GET /api/recordings/{file}` | A recording as WAV, or `?format=mp3`. |
| `DELETE /api/recordings/{file}` | Delete one. |
| `POST /api/recordings/delete` | Delete several: `{"files": ["...", "..."]}`. |
| `POST /api/recordings/join` | Several joined into one file, oldest first: `{"files": [...], "format": "mp3"}`; the answer is the file. |
| `POST /api/playback` | Play a recording on the PC's speakers: `{"action": "play", "file": "..."}`, `"pause"`, `"resume"`, `"stop"`, `{"action": "seek", "ms": 30000}`. |
| `POST /api/ptt` | Press PTT and talk from the PC's microphone, or play the sound file chosen in Settings: `{"source": "microphone", "seconds": 30}`. It lets go after `seconds` (60 if not given, 600 at most); a file lets go when it ends. |
| `POST /api/ptt/sound` | Transmit a sound file sent as the body (WAV or MP3); PTT lets go when it ends. |
| `DELETE /api/ptt` | Let PTT go now. |

Transmitting needs the radio on a channel or frequency it may transmit on, with nothing else holding PTT; the answer says so when it cannot.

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

### Settings

`GET /api/settings` gives the Companion's settings; `PUT /api/settings` changes any of them, as the Settings and Audio pages would: `units` (`"metric"` or `"imperial"`), `location` (`{"latitude", "longitude"}`, or `null` to use the radio's), `messageSound`, `messageFlash`, `listen`, `volume`, `softenFm`, `record`, `recordSkipPackets`, `recordShortestSeconds`, `playbackVolume`, `picturesReceive`, `pictureMode`, `pictureCallsign`, `talkMicrophone`, `talkFile`, `talkLevel`. Everything sent is checked before anything changes; a name the API does not know is a `422`.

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

requests.post(API + "/radio/frequency", headers=H, json={"mhz": 146.52, "mode": "FM"})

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
