# Changes

Every version needs the TYT MD-9600 to run the [KD7YCX Edition firmware](https://github.com/kkendall99/OpenGD77-MD9600-KD7YCX) with the USB link, version 1.2 or later. Where a version of the program uses something newer in the link, an older firmware still works with it, without that part, and the program says what is missing.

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
