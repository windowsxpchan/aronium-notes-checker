// Name=value settings. The user's own file wins over the optional one beside the app.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SoldDeviceMarker
{
    public class Settings
    {
        private readonly string _userFile;
        private readonly Dictionary<string, string> _values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public Settings(string userFile, string installedFile)
        {
            _userFile = userFile;
            Read(installedFile);
            Read(userFile);
        }

        public string Get(string name)
        {
            string value;
            return _values.TryGetValue(name, out value) ? value : null;
        }

        public void Set(string name, string value)
        {
            lock (_values) // the updater also saves here
            {
                List<string> lines = File.Exists(_userFile) ? File.ReadAllLines(_userFile).ToList() : new List<string>();
                lines.RemoveAll(l => string.Equals(l.Split('=')[0].Trim(), name, StringComparison.OrdinalIgnoreCase));
                lines.Add(name + "=" + value);
                File.WriteAllLines(_userFile, lines);
                _values[name] = value;
            }
        }

        private void Read(string file)
        {
            if (!File.Exists(file)) return;
            foreach (string line in File.ReadAllLines(file))
            {
                int eq = line.IndexOf('=');
                if (eq <= 0 || line.StartsWith("#")) continue;
                string value = line.Substring(eq + 1).Trim().Trim('"');
                if (value.Length > 0) _values[line.Substring(0, eq).Trim()] = value;
            }
        }
    }
}
