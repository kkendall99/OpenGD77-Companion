// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The services on the APRS network that answer a message, as the Messages
// page's Common Services window explains them (app/ServicesForm.cs): what each
// is for, and messages to send it. The commands are from the services' own
// pages, read 24 December 2026:
//   WXBOT    sites.google.com/site/ki6wjp/wxbot
//   FIND     aprs.wiki/find          MAIL  aprs.wiki/mail
//   SMS      aprs.wiki/howto
//   WHOIS    aprs.hemna.com (KP4MSR's; it has no page of its own yet). Not WHO-IS,
//            another service, which did not answer: the user's word, 24 December 2026
//   EMAIL-2  aprs-is.net/Email.aspx
//   REPEAT   github.com/hemna/aprsd-repeat-plugins
//   ANSRVR   aprsisce.wikidot.com/doc:ansrvr, aprs.to (APRS Thursday)
//   APRSPH   aprsph.net
//   RGSTRY   aprs.hemna.com; its commands are not written down there: help and
//            list are from its own answer to a word it did not know.
// Left out, not answering that day by that registry: ISS, MPAD.

using System.Collections.Generic;

namespace OpenGD77Companion.Core
{
    // One message to send a service, and what comes back.
    public sealed class ServiceExample
    {
        public string To;       // who it is sent to
        public string Text;     // the message
        public string Change;   // the part of it to put one's own in place of; null when it is sent as it is
        public string Gives;
    }

    // One line of the window: a service, or (Name empty) a question about them all.
    public sealed class ServiceTopic
    {
        public string Name = "";
        public string Title;
        public string[] Says;                                        // a paragraph each
        public readonly List<ServiceExample> Examples = new List<ServiceExample>();
        public string[] Notes = new string[0];                       // under the examples

        internal ServiceTopic Try(string text, string gives, string change = null, string to = null)
        {
            Examples.Add(new ServiceExample { To = to ?? Name, Text = text, Change = change, Gives = gives });
            return this;
        }
    }

    public static class AprsServices
    {
        // me: this station's callsign with its SSID, for an example that asks
        // about oneself; null when the radio has not said.
        public static List<ServiceTopic> All(string me)
        {
            string self = string.IsNullOrEmpty(me) ? "W1AW" : me;
            var all = new List<ServiceTopic>();

            all.Add(new ServiceTopic
            {
                Title = "How do I use a service?",
                Says = new[]
                {
                    "A service is a computer on the APRS network that answers messages. Send it a message as you would to a person, and the answer arrives as a message, usually within a minute.",
                    "Open a service below and press Use beside an example. It fills in To and Message for you. Change what you like, then press Send.",
                    "Your radio must be on your area's APRS frequency (144.390 MHz in North America), within reach of a station that passes messages to and from the internet.",
                    "Every answer is sent over the air on a frequency everyone shares, so ask only for what you need.",
                },
            });

            all.Add(new ServiceTopic
            {
                Name = "WXBOT",
                Title = "Weather forecast",
                Says = new[] { "The US National Weather Service forecast, for where you are or for a place you name." },
                Notes = new[]
                {
                    "It takes where you are from your last beacon.",
                    "Outside the United States there is no forecast, only airport reports: metar.",
                },
            }
            .Try("today", "Today where you are")
            .Try("tomorrow", "Tomorrow; tonight or a day of the week works too")
            .Try("85023", "Today at a ZIP code", "85023")
            .Try("Boston,MA saturday", "A city and a day", "Boston,MA saturday")
            .Try("full", "More detail, in several messages")
            .Try("metar", "The report from the nearest airport"));

            all.Add(new ServiceTopic
            {
                Name = "FIND",
                Title = "Where a station is",
                Says = new[] { "When a station was last heard, who heard it, how fast it was going, how far it is from you and its grid square." },
                Notes = new[] { "Give the SSID too, the number after the dash: W7ABC-9 and W7ABC-7 are two different stations." },
            }
            .Try(self, string.IsNullOrEmpty(me) ? "Where that station was last heard" : "Yourself: shows whether your beacons get through", self));

            all.Add(new ServiceTopic
            {
                Name = "WHOIS",
                Title = "Who a callsign belongs to",
                Says = new[] { "Who holds a callsign, from the ham radio license database. Send it just the callsign." },
            }
            .Try("W1AW", "Who that callsign belongs to", "W1AW"));

            all.Add(new ServiceTopic
            {
                Name = "REPEAT",
                Title = "Repeaters near you",
                Says = new[]
                {
                    "The repeaters nearest to your last beacon, each with its frequency, offset, tone, distance and direction.",
                    "An answer reads like this: W6ABC 146.940 -.6 T88.5 2.3mi NE",
                },
                Notes = new[] { "\"Unable to find location\" means that aprs.fi has not heard you yet. Send a beacon (APRS page), wait a minute and ask again." },
            }
            .Try("n", "The nearest 2 meter repeater")
            .Try("n 3", "The nearest three")
            .Try("n 3 70cm", "The nearest three on 70 cm")
            .Try("n 3 +echo", "With EchoLink; +dmr, +dstar and +allstar work too")
            .Try("help", "Its own instructions"));

            all.Add(new ServiceTopic
            {
                Name = "SMS",
                Title = "Text a cell phone",
                Says = new[] { "Sends a text message to a phone. The person can answer, and the answer comes to you as an APRS message." },
                Notes = new[]
                {
                    "The phone's owner has to sign up first, at aprs.wiki.",
                    "Phones in the USA, Puerto Rico, Canada, Australia and the UK.",
                },
            }
            .Try("@6025550123 Home by six", "A text to that number", "6025550123 Home by six")
            .Try("#alias #add bobby 6025550123", "Saves the number under a name", "bobby 6025550123")
            .Try("@bobby Home by six", "A text to the name you saved", "bobby Home by six")
            .Try("APRSM", "Texts you missed"));

            all.Add(new ServiceTopic
            {
                Name = "EMAIL-2",
                Title = "Send an email",
                Says = new[] { "Sends a one-line email: the address first, then the message." },
                Notes = new[] { "Address and message together have to fit in 67 letters. A short name leaves more room." },
            }
            .Try("name@example.com Arrived safely", "An email to that address", "name@example.com Arrived safely")
            .Try("me name@example.com", "Saves the address under a short name, here me", "me name@example.com")
            .Try("me Arrived safely", "An email to the short name you saved", "me Arrived safely"));

            all.Add(new ServiceTopic
            {
                Name = "MAIL",
                Title = "Leave a message for another ham",
                Says = new[] { "Keeps a message for a station that is not on the air now. It is kept for 7 days." },
            }
            .Try("@W7ABC See you on Saturday", "Leaves a message for that callsign", "W7ABC See you on Saturday")
            .Try("APRSM", "Messages left for you")
            .Try("del", "Deletes the ones waiting for you"));

            all.Add(new ServiceTopic
            {
                Name = "ANSRVR",
                Title = "Groups, and APRS Thursday",
                Says = new[]
                {
                    "Sends your message to everyone in a group.",
                    "The best known group is HOTG, for APRS Thursday: all day every Thursday (UTC), hams around the world check in and say hello.",
                },
                Notes = new[] { "While you are in a group, all its messages are sent to you over the air. Leave it when you are done." },
            }
            .Try("CQ HOTG Hello from Phoenix", "Joins the group and says this to everyone in it", "Hello from Phoenix")
            .Try("J HOTG", "Joins without saying anything")
            .Try("U HOTG", "Leaves the group")
            .Try("L", "The groups you are in"));

            all.Add(new ServiceTopic
            {
                Name = "APRSPH",
                Title = "A net every day",
                Says = new[] { "A daily check-in net run from the Philippines, open to hams everywhere. The day starts at 00:00 UTC." },
                Notes = new[] { "Check-ins are public, at aprsph.net." },
            }
            .Try("NET Hello from Phoenix", "Checks you in quietly", "Hello from Phoenix")
            .Try("CQ Hello from Phoenix", "Checks you in and says this to the others", "Hello from Phoenix")
            .Try("LIST", "Who has checked in today")
            .Try("U", "Checks you out"));

            all.Add(new ServiceTopic
            {
                Name = "RGSTRY",
                Title = "Find more services",
                Says = new[] { "A directory of the services on APRS. The same list, showing which ones are answering now, is on the web at aprs.hemna.com." },
            }
            .Try("help", "Its own instructions")
            .Try("list", "The services it knows"));

            all.Add(new ServiceTopic
            {
                Title = "Why is there no answer?",
                Says = new[]
                {
                    "\"Not delivered\": no station near you passed the message to the internet. Check that the radio is on the APRS frequency, or try from higher ground.",
                    "\"Delivered\", but no answer: it may have been lost on its way back over the air. Wait a minute, then ask once more.",
                    "The answer is about the wrong place, or says that you cannot be found: send a beacon first (APRS page), so that the network knows where you are.",
                    "Still nothing: volunteers run these services, and any of them can be off for a while. aprs.hemna.com shows which are answering.",
                },
            });
            return all;
        }
    }
}
