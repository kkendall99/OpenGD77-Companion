// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// JSON for the API (ApiServer.cs, docs/api.md), written and read here: .NET
// Framework 4.8 has no reader that the tests' .NET 7 also has, and the
// program adds no library.
//
//   JsonObject   an object, its names in the order they were put in, with
//                typed getters for what a request sends.
//   Json.Write   any of: null, string, bool, a number, DateTime (written in
//                UTC, ISO 8601), JsonObject, or a list of them.
//   Json.Parse   text to the same: JsonObject, List<object>, string, long
//                (a whole number that fits), double, bool, null.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace OpenGD77Companion.Core
{
    public sealed class JsonObject : IEnumerable<KeyValuePair<string, object>>
    {
        private readonly List<KeyValuePair<string, object>> items = new List<KeyValuePair<string, object>>();

        public int Count { get { return items.Count; } }

        // Put in, or put in place of the one of that name.
        public void Add(string name, object value)
        {
            int at = IndexOf(name);
            if (at >= 0)
            {
                items[at] = new KeyValuePair<string, object>(name, value);
            }
            else
            {
                items.Add(new KeyValuePair<string, object>(name, value));
            }
        }

        public object this[string name]
        {
            get
            {
                int at = IndexOf(name);
                return (at >= 0) ? items[at].Value : null;
            }
            set { Add(name, value); }
        }

        public bool Has(string name)
        {
            return IndexOf(name) >= 0;
        }

        private int IndexOf(string name)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Key == name)
                {
                    return i;
                }
            }
            return -1;
        }

        // A string, or null when it is not there or not a string.
        public string Text(string name)
        {
            return this[name] as string;
        }

        // A whole number: false when it is not there; a problem when it is
        // there and is not one.
        public bool TryLong(string name, out long value, ref string problem)
        {
            value = 0;
            object v = this[name];
            if (v == null)
            {
                return false;
            }
            if (v is long)
            {
                value = (long)v;
                return true;
            }
            if (v is double && Math.Abs((double)v - Math.Round((double)v)) < 1e-9 && Math.Abs((double)v) < 9e18)
            {
                value = (long)Math.Round((double)v);
                return true;
            }
            problem = problem ?? "\"" + name + "\" must be a whole number.";
            return false;
        }

        public bool TryInt(string name, out int value, ref string problem)
        {
            long l;
            value = 0;
            if (!TryLong(name, out l, ref problem))
            {
                return false;
            }
            if (l < int.MinValue || l > int.MaxValue)
            {
                problem = problem ?? "\"" + name + "\" is out of range.";
                return false;
            }
            value = (int)l;
            return true;
        }

        public bool TryDouble(string name, out double value, ref string problem)
        {
            value = 0;
            object v = this[name];
            if (v == null)
            {
                return false;
            }
            if (v is long)
            {
                value = (long)v;
                return true;
            }
            if (v is double)
            {
                value = (double)v;
                return true;
            }
            problem = problem ?? "\"" + name + "\" must be a number.";
            return false;
        }

        public bool TryBool(string name, out bool value, ref string problem)
        {
            value = false;
            object v = this[name];
            if (v == null)
            {
                return false;
            }
            if (v is bool)
            {
                value = (bool)v;
                return true;
            }
            problem = problem ?? "\"" + name + "\" must be true or false.";
            return false;
        }

        public IEnumerator<KeyValuePair<string, object>> GetEnumerator()
        {
            return items.GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return items.GetEnumerator();
        }
    }

    public static class Json
    {
        public const int DeepestNesting = 64;

        public static string Write(object value)
        {
            var sb = new StringBuilder();
            WriteValue(sb, value, 0);
            return sb.ToString();
        }

        // "2026-12-12T15:04:05.123Z"; null for a time never set.
        public static string Time(DateTime t)
        {
            if (t == DateTime.MinValue || t == DateTime.MaxValue)
            {
                return null;
            }
            if (t.Kind == DateTimeKind.Local)
            {
                t = t.ToUniversalTime();
            }
            return t.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        }

        private static void WriteValue(StringBuilder sb, object value, int depth)
        {
            if (depth > DeepestNesting)
            {
                throw new InvalidOperationException("JSON nested too deeply");
            }
            if (value == null)
            {
                sb.Append("null");
            }
            else if (value is string)
            {
                WriteString(sb, (string)value);
            }
            else if (value is bool)
            {
                sb.Append((bool)value ? "true" : "false");
            }
            else if (value is int || value is long || value is short || value is byte || value is uint || value is sbyte || value is ushort)
            {
                sb.Append(Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture));
            }
            else if (value is double || value is float || value is decimal)
            {
                double d = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                if (double.IsNaN(d) || double.IsInfinity(d))
                {
                    sb.Append("null");
                }
                else
                {
                    sb.Append(d.ToString("R", CultureInfo.InvariantCulture));
                }
            }
            else if (value is DateTime)
            {
                string t = Time((DateTime)value);
                if (t == null)
                {
                    sb.Append("null");
                }
                else
                {
                    WriteString(sb, t);
                }
            }
            else if (value is char)
            {
                WriteString(sb, value.ToString());
            }
            else if (value is JsonObject)
            {
                sb.Append('{');
                bool first = true;
                foreach (KeyValuePair<string, object> kv in (JsonObject)value)
                {
                    if (!first)
                    {
                        sb.Append(',');
                    }
                    first = false;
                    WriteString(sb, kv.Key);
                    sb.Append(':');
                    WriteValue(sb, kv.Value, depth + 1);
                }
                sb.Append('}');
            }
            else if (value is IEnumerable)
            {
                sb.Append('[');
                bool first = true;
                foreach (object item in (IEnumerable)value)
                {
                    if (!first)
                    {
                        sb.Append(',');
                    }
                    first = false;
                    WriteValue(sb, item, depth + 1);
                }
                sb.Append(']');
            }
            else
            {
                WriteString(sb, Convert.ToString(value, CultureInfo.InvariantCulture));
            }
        }

        private static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        // Control characters, and the two that end a line in
                        // JavaScript, as numbers.
                        if (c < 0x20 || c == (char)0x2028 || c == (char)0x2029)
                        {
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }
            sb.Append('"');
        }

        // The value the text holds; FormatException, with where, when it is not JSON.
        public static object Parse(string text)
        {
            var p = new Reader(text ?? "");
            p.Space();
            object v = p.Value(0);
            p.Space();
            if (!p.AtEnd)
            {
                throw p.Fail("more after the value");
            }
            return v;
        }

        private sealed class Reader
        {
            private readonly string s;
            private int at;

            public Reader(string s)
            {
                this.s = s;
            }

            public bool AtEnd { get { return at >= s.Length; } }

            public FormatException Fail(string what)
            {
                return new FormatException("Not JSON: " + what + " at character " + (at + 1).ToString(CultureInfo.InvariantCulture) + ".");
            }

            public void Space()
            {
                while (at < s.Length && (s[at] == ' ' || s[at] == '\t' || s[at] == '\r' || s[at] == '\n'))
                {
                    at++;
                }
            }

            public object Value(int depth)
            {
                if (depth > DeepestNesting)
                {
                    throw Fail("nested too deeply");
                }
                if (AtEnd)
                {
                    throw Fail("the text ends where a value should be");
                }
                char c = s[at];
                switch (c)
                {
                    case '{': return Object(depth);
                    case '[': return Array(depth);
                    case '"': return String();
                    case 't': Word("true"); return true;
                    case 'f': Word("false"); return false;
                    case 'n': Word("null"); return null;
                    default:
                        if (c == '-' || (c >= '0' && c <= '9'))
                        {
                            return Number();
                        }
                        throw Fail("unexpected '" + c + "'");
                }
            }

            private void Word(string w)
            {
                if (string.CompareOrdinal(s, at, w, 0, w.Length) != 0)
                {
                    throw Fail("unexpected text");
                }
                at += w.Length;
            }

            private JsonObject Object(int depth)
            {
                var o = new JsonObject();
                at++; // {
                Space();
                if (!AtEnd && s[at] == '}')
                {
                    at++;
                    return o;
                }
                while (true)
                {
                    Space();
                    if (AtEnd || s[at] != '"')
                    {
                        throw Fail("a name in quotes expected");
                    }
                    string name = String();
                    Space();
                    if (AtEnd || s[at] != ':')
                    {
                        throw Fail("':' expected");
                    }
                    at++;
                    Space();
                    o.Add(name, Value(depth + 1));
                    Space();
                    if (AtEnd)
                    {
                        throw Fail("the text ends inside an object");
                    }
                    if (s[at] == ',')
                    {
                        at++;
                        continue;
                    }
                    if (s[at] == '}')
                    {
                        at++;
                        return o;
                    }
                    throw Fail("',' or '}' expected");
                }
            }

            private List<object> Array(int depth)
            {
                var list = new List<object>();
                at++; // [
                Space();
                if (!AtEnd && s[at] == ']')
                {
                    at++;
                    return list;
                }
                while (true)
                {
                    Space();
                    list.Add(Value(depth + 1));
                    Space();
                    if (AtEnd)
                    {
                        throw Fail("the text ends inside a list");
                    }
                    if (s[at] == ',')
                    {
                        at++;
                        continue;
                    }
                    if (s[at] == ']')
                    {
                        at++;
                        return list;
                    }
                    throw Fail("',' or ']' expected");
                }
            }

            private string String()
            {
                at++; // "
                var sb = new StringBuilder();
                while (true)
                {
                    if (AtEnd)
                    {
                        throw Fail("the text ends inside a string");
                    }
                    char c = s[at++];
                    if (c == '"')
                    {
                        return sb.ToString();
                    }
                    if (c < 0x20)
                    {
                        throw Fail("a control character inside a string");
                    }
                    if (c != '\\')
                    {
                        sb.Append(c);
                        continue;
                    }
                    if (AtEnd)
                    {
                        throw Fail("the text ends inside a string");
                    }
                    char e = s[at++];
                    switch (e)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            int code;
                            if (at + 4 > s.Length || !int.TryParse(s.Substring(at, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out code))
                            {
                                throw Fail("a bad \\u escape");
                            }
                            sb.Append((char)code);
                            at += 4;
                            break;
                        default:
                            throw Fail("a bad escape");
                    }
                }
            }

            private object Number()
            {
                int start = at;
                if (s[at] == '-')
                {
                    at++;
                }
                bool whole = true;
                while (!AtEnd)
                {
                    char c = s[at];
                    if (c >= '0' && c <= '9')
                    {
                        at++;
                    }
                    else if (c == '.' || c == 'e' || c == 'E' || c == '+' || c == '-')
                    {
                        whole = false;
                        at++;
                    }
                    else
                    {
                        break;
                    }
                }
                string t = s.Substring(start, at - start);
                long l;
                if (whole && long.TryParse(t, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out l))
                {
                    return l;
                }
                double d;
                if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                {
                    return d;
                }
                throw Fail("a bad number");
            }
        }
    }
}
