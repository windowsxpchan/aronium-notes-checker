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

        public static string FileFor(string spreadsheet) { return spreadsheet + ".colours.txt"; }

        /// <summary>Saved colours by user, plus a free colour for any user without one.</summary>
        public static Dictionary<string, string> Load(string spreadsheet, IEnumerable<string> users)
        {
            using (Workbook.LockOutOtherTills(spreadsheet)) return Assign(Read(spreadsheet), users);
        }

        /// <summary>As Load, and saves any colours it had to give out.</summary>
        public static Dictionary<string, string> LoadAndSave(string spreadsheet, IEnumerable<string> users)
        {
            using (Workbook.LockOutOtherTills(spreadsheet))
            {
                Dictionary<string, string> colors = Read(spreadsheet);
                int before = colors.Count;
                Assign(colors, users);
                if (colors.Count > before) Write(spreadsheet, colors);
                return colors;
            }
        }

        /// <summary>Saves the changed users, and the others only if they have no saved colour yet.</summary>
        public static void Save(string spreadsheet, Dictionary<string, string> shown, ICollection<string> changed)
        {
            using (Workbook.LockOutOtherTills(spreadsheet))
            {
                Dictionary<string, string> colors = Read(spreadsheet);
                foreach (var c in shown)
                    if (changed.Contains(c.Key) || !colors.ContainsKey(c.Key)) colors[c.Key] = c.Value;
                Write(spreadsheet, colors);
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

        private static Dictionary<string, string> Read(string spreadsheet)
        {
            var colors = new Dictionary<string, string>();
            string file = FileFor(spreadsheet);
            if (!File.Exists(file)) return colors;
            foreach (string line in File.ReadAllLines(file))
            {
                int eq = line.LastIndexOf('=');
                if (eq <= 0) continue;
                string name = line.Substring(eq + 1).Trim();
                string[] entry = Palette.FirstOrDefault(p => string.Equals(p[0], name, StringComparison.OrdinalIgnoreCase));
                if (entry != null) colors[line.Substring(0, eq).Trim()] = entry[1];
            }
            return colors;
        }

        private static void Write(string spreadsheet, Dictionary<string, string> colors)
        {
            File.WriteAllLines(FileFor(spreadsheet), colors.OrderBy(c => c.Key, StringComparer.CurrentCulture)
                .Select(c => c.Key + "=" + Palette.First(p => p[1] == c.Value)[0]));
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
