// Which highlight colour belongs to which Aronium user. Kept in a small text file next
// to the spreadsheet, so every till that shares the spreadsheet uses the same colours.
using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.IO;
using System.Linq;

namespace SoldDeviceMarker
{
    public static class SellerColors
    {
        // Light enough to read black text on. A row in any of these counts as sold, even
        // if its seller has since been given another colour, so never remove one.
        public static readonly string[][] Palette =
        {
            new[] { "Red", "FF9999" }, new[] { "Blue", "99BBFF" }, new[] { "Green", "9BE09B" }, new[] { "Yellow", "FFF07A" },
            new[] { "Purple", "D9A6FF" }, new[] { "Orange", "FFC080" }, new[] { "Teal", "7FD6D0" }, new[] { "Pink", "FFADE0" },
            new[] { "Lime", "D2F07A" }, new[] { "Sky", "99DDFF" }, new[] { "Tan", "E0C49A" }, new[] { "Lavender", "BDB0FF" },
            new[] { "Mint", "9DEBCB" }, new[] { "Rose", "FF85B0" }, new[] { "Olive", "C7C46E" }, new[] { "Grey", "C4C9D1" }
        };

        /// <summary>
        /// Where the colours are kept: first the file to use, named after the store, then
        /// older names to read from if that doesn't exist yet (the store was renamed, or
        /// had no name and the file was named after the spreadsheet).
        /// </summary>
        public static string[] FilesFor(string spreadsheet, string store, string previousStore)
        {
            return new[] { FileFor(spreadsheet, store), FileFor(spreadsheet, previousStore), FileFor(spreadsheet, null) }
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        private static string FileFor(string spreadsheet, string store)
        {
            string name = string.Concat((store ?? "").Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c)).Trim();
            if (name.Length > 80) name = name.Substring(0, 80).Trim();
            return name.Length == 0 ? spreadsheet + ".colours.txt" : Path.Combine(Path.GetDirectoryName(spreadsheet), name + " colours.txt");
        }

        /// <summary>Saved colours by user, plus a free colour for any user without one.</summary>
        public static Dictionary<string, string> Load(string spreadsheet, string[] files, IEnumerable<string> users)
        {
            using (Workbook.LockOutOtherTills(spreadsheet)) return Assign(Read(files), users);
        }

        /// <summary>As Load, and saves the file if it is new, renamed or has new users.</summary>
        public static Dictionary<string, string> LoadAndSave(string spreadsheet, string[] files, string store, IEnumerable<string> users)
        {
            using (Workbook.LockOutOtherTills(spreadsheet))
            {
                Dictionary<string, string> colors = Read(files);
                int before = colors.Count;
                Assign(colors, users);
                if (colors.Count > before || !File.Exists(files[0])) Write(spreadsheet, files, store, colors);
                return colors;
            }
        }

        /// <summary>Saves the changed users, and the others only if they have no saved colour yet.</summary>
        public static void Save(string spreadsheet, string[] files, string store, Dictionary<string, string> shown, ICollection<string> changed)
        {
            using (Workbook.LockOutOtherTills(spreadsheet))
            {
                Dictionary<string, string> colors = Read(files);
                foreach (var c in shown)
                    if (changed.Contains(c.Key) || !colors.ContainsKey(c.Key)) colors[c.Key] = c.Value;
                Write(spreadsheet, files, store, colors);
            }
        }

        private static Dictionary<string, string> Assign(Dictionary<string, string> colors, IEnumerable<string> users)
        {
            foreach (string user in users)
            {
                if (colors.ContainsKey(user)) continue;
                // Least used first: colours only repeat once all of them are taken.
                colors[user] = Palette.Select(p => p[1]).OrderBy(hex => colors.Values.Count(v => v == hex)).First();
            }
            return colors;
        }

        private static Dictionary<string, string> Read(string[] files)
        {
            var colors = new Dictionary<string, string>();
            string file = files.FirstOrDefault(File.Exists);
            if (file == null) return colors;
            foreach (string line in File.ReadAllLines(file))
            {
                int eq = line.LastIndexOf('=');
                if (eq <= 0 || line.StartsWith("#")) continue;
                string name = line.Substring(eq + 1).Trim();
                string[] entry = Palette.FirstOrDefault(p => string.Equals(p[0], name, StringComparison.OrdinalIgnoreCase));
                if (entry != null) colors[line.Substring(0, eq).Trim()] = entry[1];
            }
            return colors;
        }

        private static void Write(string spreadsheet, string[] files, string store, Dictionary<string, string> colors)
        {
            var heading = new[] { "# " + (string.IsNullOrEmpty(store) ? "Sold devices" : store) + " - who sold it, by row colour",
                "# Change these in the Sold Devices app", "" };
            File.WriteAllLines(files[0], heading.Concat(colors.OrderBy(c => c.Key, StringComparer.CurrentCulture)
                .Select(c => c.Key + "=" + Palette.First(p => p[1] == c.Value)[0])));

            // The file named after the spreadsheet has been replaced by the store's. Another
            // store's file is never removed, since its tills may still be using it.
            string old = FileFor(spreadsheet, null);
            if (string.Equals(old, files[0], StringComparison.OrdinalIgnoreCase)) return;
            try { File.Delete(old); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public static string ReadStore(SQLiteConnection con)
        {
            using (var cmd = new SQLiteCommand("SELECT Name FROM Company ORDER BY Id LIMIT 1", con))
                return Convert.ToString(cmd.ExecuteScalar()).Trim();
        }

        /// <summary>Display names by user Id, in the order the users were created.</summary>
        public static List<KeyValuePair<long, string>> ReadUsers(SQLiteConnection con, bool enabledOnly)
        {
            var users = new List<KeyValuePair<long, string>>();
            const string sql = "SELECT Id, TRIM(COALESCE(FirstName, '') || ' ' || COALESCE(LastName, '')), TRIM(COALESCE(Username, '')), IsEnabled FROM User ORDER BY Id";
            var disabled = new HashSet<long>();
            using (var cmd = new SQLiteCommand(sql, con))
            using (SQLiteDataReader r = cmd.ExecuteReader())
                while (r.Read())
                {
                    long id = r.GetInt64(0);
                    string name = r.GetString(1).Length > 0 ? r.GetString(1) : r.GetString(2).Length > 0 ? r.GetString(2) : "User " + id;
                    // Two people with the same name still need their own colours.
                    if (users.Any(u => u.Value == name)) name += " (" + id + ")";
                    users.Add(new KeyValuePair<long, string>(id, name));
                    if (Convert.ToInt64(r.GetValue(3)) == 0) disabled.Add(id);
                }
            if (enabledOnly) users.RemoveAll(u => disabled.Contains(u.Key));
            return users;
        }
    }
}
