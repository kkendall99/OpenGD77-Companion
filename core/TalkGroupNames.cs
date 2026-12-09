// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// Names for the talk groups people type most, so that a number typed in the
// New window shows what it is without going on the internet. Brandmeister's
// numbering: the world, the continents, countries by their mobile country
// code, US states as 31 and the state's two-figure FIPS code. The radio's own
// contact names come first: this is only for a number it has no contact for.

using System.Collections.Generic;

namespace OpenGD77Companion.Core
{
    public static class TalkGroupNames
    {
        private static readonly Dictionary<int, string> names = new Dictionary<int, string>
        {
            { 8, "Regional" }, { 9, "Local" },
            { 91, "Worldwide" }, { 92, "Europe" }, { 93, "North America" },
            { 310, "TAC 310" }, { 311, "TAC 311" },
            { 3100, "USA" }, { 302, "Canada" }, { 334, "Mexico" }, { 235, "United Kingdom" },
            { 262, "Germany" }, { 505, "Australia" }, { 530, "New Zealand" },
            { 9990, "Parrot" },
            { 3101, "Alabama" }, { 3102, "Alaska" }, { 3104, "Arizona" }, { 3105, "Arkansas" },
            { 3106, "California" }, { 3108, "Colorado" }, { 3109, "Connecticut" }, { 3110, "Delaware" },
            { 3111, "Dist of Columbia" }, { 3112, "Florida" }, { 3113, "Georgia" }, { 3115, "Hawaii" },
            { 3116, "Idaho" }, { 3117, "Illinois" }, { 3118, "Indiana" }, { 3119, "Iowa" },
            { 3120, "Kansas" }, { 3121, "Kentucky" }, { 3122, "Louisiana" }, { 3123, "Maine" },
            { 3124, "Maryland" }, { 3125, "Massachusetts" }, { 3126, "Michigan" }, { 3127, "Minnesota" },
            { 3128, "Mississippi" }, { 3129, "Missouri" }, { 3130, "Montana" }, { 3131, "Nebraska" },
            { 3132, "Nevada" }, { 3133, "New Hampshire" }, { 3134, "New Jersey" }, { 3135, "New Mexico" },
            { 3136, "New York" }, { 3137, "North Carolina" }, { 3138, "North Dakota" }, { 3139, "Ohio" },
            { 3140, "Oklahoma" }, { 3141, "Oregon" }, { 3142, "Pennsylvania" }, { 3144, "Rhode Island" },
            { 3145, "South Carolina" }, { 3146, "South Dakota" }, { 3147, "Tennessee" }, { 3148, "Texas" },
            { 3149, "Utah" }, { 3150, "Vermont" }, { 3151, "Virginia" }, { 3153, "Washington" },
            { 3154, "West Virginia" }, { 3155, "Wisconsin" }, { 3156, "Wyoming" },
        };

        // The name for a talk group, or "" for one not in the table.
        public static string For(int number)
        {
            string name;
            return names.TryGetValue(number, out name) ? name : "";
        }
    }
}
