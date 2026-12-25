// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The names behind DMR IDs: RadioID.net's public list of every registered
// ham, user.csv, kept in DmrIds\ in the data folder (app/DmrIdFetcher.cs
// fetches it once a week). About 300,000 lines and 17 MB; in memory only an
// index, each ID and where its line starts, and a line is read from the file
// when it is wanted. Nothing is ever sent anywhere to look an ID up.
//
// A list fetched is checked before it replaces the one there (its heading,
// and at least FewestLines lines): a broken download never costs the list
// already kept.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace OpenGD77Companion.Core
{
    public sealed class DmrIdRecord
    {
        public int Id;
        public string Callsign = "";
        public string FirstName = "";
        public string LastName = "";
        public string City = "";
        public string State = "";
        public string Country = "";
    }

    public sealed class DmrIds
    {
        public const string FolderName = "DmrIds";
        public const string FileName = "user.csv";
        public const string Address = "https://radioid.net/static/user.csv";
        public const string Heading = "RADIO_ID,CALLSIGN,FIRST_NAME,LAST_NAME,CITY,STATE,COUNTRY";
        public const int FewestLines = 100000;   // fewer: not the whole list
        public const int CheckEveryDays = 7;     // the list is large and the site free: once a week
        private const int LongestLine = 400;
        private const int CacheMost = 5000;

        private sealed class Index
        {
            public int[] Ids;
            public int[] At;       // where each one's line starts in the file
            public int[] CallHash; // the second index, by callsign: a hash of each line's callsign, sorted,
            public int[] CallId;   // and the ID on that line
        }

        private volatile Index index;
        private readonly object fileGate = new object();
        private readonly Dictionary<int, DmrIdRecord> cache = new Dictionary<int, DmrIdRecord>();

        public DmrIds(string dataFolder)
        {
            Folder = Path.Combine(dataFolder, FolderName);
            ListPath = Path.Combine(Folder, FileName);
        }

        public string Folder { get; private set; }
        public string ListPath { get; private set; }

        // Where a download goes before it is checked.
        public string DownloadPath { get { return ListPath + ".new"; } }

        public int Count
        {
            get
            {
                Index i = index;
                return (i == null) ? 0 : i.Ids.Length;
            }
        }

        // The list's own date, as its server gave it; null with no list.
        public DateTime? ListUtc
        {
            get
            {
                try
                {
                    return File.Exists(ListPath) ? (DateTime?)File.GetLastWriteTimeUtc(ListPath) : null;
                }
                catch (Exception)
                {
                    return null;
                }
            }
        }

        // "291,304 names, list of 13 December 2026", or "No list yet".
        public string StateText
        {
            get
            {
                DateTime? when = ListUtc;
                if (Count == 0 || when == null)
                {
                    return "No list yet";
                }
                return Count.ToString("#,0", CultureInfo.InvariantCulture) + " names, list of " +
                       when.Value.ToLocalTime().ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
            }
        }

        // The same, shorter, for a line with keys at its end: "320,549 names, 23 Dec 2026".
        public string ShortText
        {
            get
            {
                DateTime? when = ListUtc;
                return (Count == 0 || when == null) ? StateText
                     : Count.ToString("#,0", CultureInfo.InvariantCulture) + " names, " + when.Value.ToLocalTime().ToString("d MMM yyyy", CultureInfo.InvariantCulture);
            }
        }

        // The index of user.csv as it is now. Null, or why it could not be read.
        public string Load()
        {
            try
            {
                byte[] bytes;
                lock (fileGate)
                {
                    if (!File.Exists(ListPath))
                    {
                        index = null;
                        return null;
                    }
                    bytes = File.ReadAllBytes(ListPath);
                }
                Index made = Build(bytes);
                lock (cache)
                {
                    cache.Clear();
                }
                index = made;
                return null;
            }
            catch (Exception e)
            {
                return e.Message;
            }
        }

        // What the list says of an ID; null when it is not in it.
        public DmrIdRecord Find(int id)
        {
            Index i = index;
            if (i == null)
            {
                return null;
            }
            lock (cache)
            {
                DmrIdRecord kept;
                if (cache.TryGetValue(id, out kept))
                {
                    return kept;
                }
            }
            int at = Array.BinarySearch(i.Ids, id);
            DmrIdRecord found = (at >= 0) ? ReadAt(i.At[at]) : null;
            if (found != null && found.Id != id)
            {
                found = null; // the file changed under the index
            }
            lock (cache)
            {
                if (cache.Count >= CacheMost)
                {
                    cache.Clear();
                }
                cache[id] = found;
            }
            return found;
        }

        // A list downloaded to DownloadPath, dated listUtc by its server: put
        // in place of the one kept when it looks whole. Null when done;
        // otherwise why not, and the one kept stays.
        public string Install(DateTime listUtc)
        {
            string problem = Check(DownloadPath);
            if (problem != null)
            {
                TryDelete(DownloadPath);
                return problem;
            }
            try
            {
                lock (fileGate)
                {
                    File.SetLastWriteTimeUtc(DownloadPath, listUtc);
                    if (File.Exists(ListPath))
                    {
                        File.Replace(DownloadPath, ListPath, null);
                    }
                    else
                    {
                        File.Move(DownloadPath, ListPath);
                    }
                }
            }
            catch (Exception e)
            {
                TryDelete(DownloadPath);
                return "the new list could not be put in place: " + e.Message;
            }
            return Load();
        }

        // Null when the file at path looks like the whole list; otherwise
        // what is wrong with it.
        public static string Check(string path)
        {
            try
            {
                using (var reader = new StreamReader(path, Encoding.UTF8, true))
                {
                    string first = reader.ReadLine();
                    if (first == null || first.Trim() != Heading)
                    {
                        return "it is not RadioID.net's list of IDs (its first line is \"" + Short(first) + "\")";
                    }
                    int lines = 0;
                    while (reader.ReadLine() != null)
                    {
                        lines++;
                    }
                    if (lines < FewestLines)
                    {
                        return "it has only " + lines.ToString("#,0", CultureInfo.InvariantCulture) + " names, not the whole list";
                    }
                }
                return null;
            }
            catch (Exception e)
            {
                return e.Message;
            }
        }

        // Due a look for a newer list: never looked, or CheckEveryDays ago.
        public static bool Due(DateTime lastCheckUtc, DateTime nowUtc)
        {
            return lastCheckUtc == DateTime.MinValue || nowUtc - lastCheckUtc >= TimeSpan.FromDays(CheckEveryDays) || nowUtc < lastCheckUtc;
        }

        private static Index Build(byte[] bytes)
        {
            var ids = new List<int>(320000);
            var at = new List<int>(320000);
            var hashes = new List<int>(320000);
            int pos = 0;
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                pos = 3;
            }
            while (pos < bytes.Length)
            {
                int start = pos;
                long id = 0;
                int digits = 0;
                while (pos < bytes.Length && bytes[pos] >= (byte)'0' && bytes[pos] <= (byte)'9' && digits < 9)
                {
                    id = id * 10 + (bytes[pos] - '0');
                    digits++;
                    pos++;
                }
                if (digits > 0 && pos < bytes.Length && bytes[pos] == (byte)',' && id > 0 && id <= DmrTalker.MaxId)
                {
                    ids.Add((int)id);
                    at.Add(start);
                    uint h = 2166136261;
                    pos++;
                    while (pos < bytes.Length && bytes[pos] != (byte)',' && bytes[pos] != (byte)'\n' && bytes[pos] != (byte)'\r')
                    {
                        byte c = bytes[pos++];
                        if (c != (byte)'"' && c != (byte)' ')
                        {
                            h = CallStep(h, c);
                        }
                    }
                    hashes.Add((int)h);
                }
                while (pos < bytes.Length && bytes[pos] != (byte)'\n')
                {
                    pos++;
                }
                pos++;
            }
            var made = new Index { Ids = ids.ToArray(), At = at.ToArray(), CallHash = hashes.ToArray(), CallId = ids.ToArray() };
            Array.Sort(made.Ids, made.At);
            Array.Sort(made.CallHash, made.CallId);
            return made;
        }

        // FNV-1a over a callsign's letters, in capitals.
        private static uint CallStep(uint h, byte c)
        {
            if (c >= (byte)'a' && c <= (byte)'z')
            {
                c = (byte)(c - 32);
            }
            return (h ^ c) * 16777619;
        }

        private static int CallHashOf(string call)
        {
            uint h = 2166136261;
            foreach (char ch in call)
            {
                if (ch != ' ' && ch != '"' && ch < 128)
                {
                    h = CallStep(h, (byte)ch);
                }
            }
            return (int)h;
        }

        // The whole list as the radio keeps one (Push to radio), read from the
        // file: a second or two, so not on the window's thread. Null, and why,
        // when there is none.
        public RadioNames ForRadio(out string problem)
        {
            problem = null;
            try
            {
                byte[] bytes;
                lock (fileGate)
                {
                    bytes = File.ReadAllBytes(ListPath);
                }
                return RadioNames.From(Records(bytes));
            }
            catch (Exception e)
            {
                problem = e.Message;
                return null;
            }
        }

        private static IEnumerable<DmrIdRecord> Records(byte[] bytes)
        {
            foreach (int at in Build(bytes).At)
            {
                int end = at;
                while (end < bytes.Length && bytes[end] != (byte)'\n' && bytes[end] != (byte)'\r')
                {
                    end++;
                }
                yield return Parse(Encoding.UTF8.GetString(bytes, at, end - at));
            }
        }

        // The IDs registered to a callsign, lowest first; none when it is not in
        // the list, or there is no list.
        public List<int> IdsFor(string callsign)
        {
            var found = new List<int>();
            Index i = index;
            string call = (callsign ?? "").Trim().ToUpperInvariant();
            if (i == null || call.Length == 0)
            {
                return found;
            }
            int hash = CallHashOf(call);
            int at = Array.BinarySearch(i.CallHash, hash);
            if (at < 0)
            {
                return found;
            }
            while (at > 0 && i.CallHash[at - 1] == hash)
            {
                at--;
            }
            for (; at < i.CallHash.Length && i.CallHash[at] == hash; at++)
            {
                DmrIdRecord r = Find(i.CallId[at]);
                if (r != null && r.Callsign == call && !found.Contains(r.Id))
                {
                    found.Add(r.Id);
                }
            }
            found.Sort();
            return found;
        }

        private DmrIdRecord ReadAt(int offset)
        {
            var buffer = new byte[LongestLine];
            int n = 0;
            try
            {
                lock (fileGate)
                {
                    using (var file = new FileStream(ListPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        file.Seek(offset, SeekOrigin.Begin);
                        int got;
                        while (n < buffer.Length && (got = file.Read(buffer, n, buffer.Length - n)) > 0)
                        {
                            n += got;
                        }
                    }
                }
            }
            catch (Exception)
            {
                return null;
            }
            int end = 0;
            while (end < n && buffer[end] != (byte)'\n' && buffer[end] != (byte)'\r')
            {
                end++;
            }
            return Parse(Encoding.UTF8.GetString(buffer, 0, end));
        }

        // One line of the list: RADIO_ID,CALLSIGN,FIRST_NAME,LAST_NAME,CITY,STATE,COUNTRY.
        public static DmrIdRecord Parse(string line)
        {
            List<string> f = Cells(line);
            int id;
            if (f.Count < 7 || !int.TryParse(f[0], NumberStyles.None, CultureInfo.InvariantCulture, out id) || id <= 0 || id > DmrTalker.MaxId)
            {
                return null;
            }
            return new DmrIdRecord
            {
                Id = id,
                Callsign = f[1].Trim().ToUpperInvariant(),
                FirstName = f[2].Trim(),
                LastName = f[3].Trim(),
                City = f[4].Trim(),
                State = f[5].Trim(),
                Country = f[6].Trim(),
            };
        }

        // The cells of a CSV line, a quoted cell's commas and doubled quotes included.
        private static List<string> Cells(string line)
        {
            var cells = new List<string>();
            var cell = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (quoted)
                {
                    if (c == '"' && i + 1 < line.Length && line[i + 1] == '"')
                    {
                        cell.Append('"');
                        i++;
                    }
                    else if (c == '"')
                    {
                        quoted = false;
                    }
                    else
                    {
                        cell.Append(c);
                    }
                }
                else if (c == '"')
                {
                    quoted = true;
                }
                else if (c == ',')
                {
                    cells.Add(cell.ToString());
                    cell.Clear();
                }
                else
                {
                    cell.Append(c);
                }
            }
            cells.Add(cell.ToString());
            return cells;
        }

        private static string Short(string s)
        {
            s = s ?? "";
            return (s.Length > 40) ? s.Substring(0, 40) + "..." : s;
        }

        private static void TryDelete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception)
            {
                // Left for the next download to write over.
            }
        }
    }
}
