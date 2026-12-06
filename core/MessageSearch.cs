// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The search on the Messages page. Each word typed in its box is looked for,
// in capitals or not, anywhere and in any order: "hamfest saturday" finds
// "Are you coming to the hamfest on Saturday?". A message is found when it has
// every word; a conversation is kept when its callsign has every word, or one
// of its messages does. In what is found, each place a word is goes marked.

using System;
using System.Collections.Generic;

namespace OpenGD77Companion.Core
{
    // A place a word was found: where it starts in the text, and how long it is.
    public struct TextMark
    {
        public int Start;
        public int Length;

        public int End { get { return Start + Length; } }
    }

    public static class MessageSearch
    {
        // What is looked for: the box's text without spaces at either end.
        // Empty: nothing is searched for.
        public static string Clean(string typed)
        {
            return (typed ?? "").Trim();
        }

        // The words of what was typed, each once.
        public static List<string> Words(string find)
        {
            var words = new List<string>();
            foreach (string w in (find ?? "").Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!words.Exists(x => string.Equals(x, w, StringComparison.OrdinalIgnoreCase)))
                {
                    words.Add(w);
                }
            }
            return words;
        }

        // Whether text has every word of find. False when find has none.
        public static bool Has(string text, string find)
        {
            List<string> words = Words(find);
            if (string.IsNullOrEmpty(text) || words.Count == 0)
            {
                return false;
            }
            foreach (string w in words)
            {
                if (text.IndexOf(w, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    return false;
                }
            }
            return true;
        }

        // Every place a word of find is in text, in order along it; places
        // that touch or overlap are one. Empty when find has no words.
        public static List<TextMark> Marks(string text, string find)
        {
            var found = new List<TextMark>();
            if (string.IsNullOrEmpty(text))
            {
                return found;
            }
            foreach (string w in Words(find))
            {
                int at = 0;
                while (at <= text.Length - w.Length)
                {
                    int i = text.IndexOf(w, at, StringComparison.OrdinalIgnoreCase);
                    if (i < 0)
                    {
                        break;
                    }
                    found.Add(new TextMark { Start = i, Length = w.Length });
                    at = i + w.Length;
                }
            }
            found.Sort((a, b) => (a.Start != b.Start) ? a.Start.CompareTo(b.Start) : b.Length.CompareTo(a.Length));
            var merged = new List<TextMark>();
            foreach (TextMark m in found)
            {
                if (merged.Count > 0 && m.Start <= merged[merged.Count - 1].End)
                {
                    TextMark last = merged[merged.Count - 1];
                    last.Length = Math.Max(last.End, m.End) - last.Start;
                    merged[merged.Count - 1] = last;
                }
                else
                {
                    merged.Add(m);
                }
            }
            return merged;
        }

        // The messages of a conversation that have every word, oldest first,
        // as the conversation is set out.
        public static List<ChatMessage> Matching(IEnumerable<ChatMessage> with, string find)
        {
            var found = new List<ChatMessage>();
            if (Words(find).Count == 0)
            {
                return found;
            }
            foreach (ChatMessage m in with)
            {
                if (Has(m.Text, find))
                {
                    found.Add(m);
                }
            }
            return found;
        }

        // Whether the conversation with peer is one the search keeps: nothing
        // is searched for, its callsign has every word, or one of its messages
        // does.
        public static bool Keeps(string peer, IEnumerable<ChatMessage> with, string find)
        {
            if (Words(find).Count == 0 || Has(peer, find))
            {
                return true;
            }
            foreach (ChatMessage m in with)
            {
                if (Has(m.Text, find))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
