// Aronium entry point: reads the settings, starts the watcher and shows its messages.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Xml.Linq;
using Aronium.Modularity;

namespace SoldDeviceMarker
{
    [Module(Name = "SoldDeviceMarker")]
    public class SoldDeviceModule : IModule
    {
        private const string DefaultColor = "FF9999"; // for a sale whose user no longer exists
        private static Timer _timer; // static so it is never collected
        private static Watcher _watcher;
        private static Settings _settings;
        private static string _dataDir;

        public void Initialize()
        {
            try
            {
                string aronium = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Aronium");
                _dataDir = Path.Combine(aronium, "SoldDeviceMarker");
                Directory.CreateDirectory(_dataDir);

                _settings = new Settings(Path.Combine(_dataDir, "settings.txt"),
                    Path.Combine(Path.GetDirectoryName(typeof(SoldDeviceModule).Assembly.Location), "settings.txt"));
                string color = _settings.Get("Color");
                if (color == null || !Regex.IsMatch(color, "^#?[0-9A-Fa-f]{6}$")) color = DefaultColor;
                string database = _settings.Get("Database") ?? FindDatabase(aronium);

                _watcher = new Watcher(database, Spreadsheet, color, _dataDir, Notify);
                _timer = new Timer(delegate { _watcher.Poll(); }, null, 5000, 5000);
                Log("Started. Database: " + database + " Spreadsheet: " + (Spreadsheet ?? "none chosen"));
            }
            catch (Exception ex)
            {
                Log("Could not start: " + ex); // never stop Aronium from opening
            }
        }

        /// <summary>The spreadsheet in use, or null if none has been chosen.</summary>
        public static string Spreadsheet { get { return _settings == null ? null : _settings.Get("Spreadsheet"); } }

        public static void ChangeSpreadsheet(string path)
        {
            try
            {
                if (_watcher == null) throw new InvalidOperationException("the plugin did not start, see log.txt");
                _settings.Set("Spreadsheet", path);
                _watcher.Spreadsheet = path;
                Log("Spreadsheet changed to " + path);
            }
            catch (Exception ex)
            {
                Notify("Could not save the device spreadsheet: " + ex.Message, Severity.Error);
            }
        }

        public static List<string> ReadUserNames(bool enabledOnly)
        {
            if (_watcher == null) throw new InvalidOperationException("the plugin did not start, see log.txt");
            return _watcher.ReadUserNames(enabledOnly);
        }

        public static void SaveColors(string spreadsheet, Dictionary<string, string> shown, ICollection<string> changed)
        {
            try
            {
                SellerColors.Save(spreadsheet, shown, changed);
                Log("User colours changed: " + string.Join(", ", changed));
            }
            catch (Exception ex)
            {
                Notify("Could not save the user colours: " + ex.Message, Severity.Error);
            }
        }

        // Aronium stores a custom database location here; otherwise it uses Data\pos.db.
        private static string FindDatabase(string aronium)
        {
            // Same order as Aronium: its program folder first, then the user's profile.
            string standard = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data", "pos.db");
            if (!File.Exists(standard)) standard = Path.Combine(aronium, "Data", "pos.db");
            try
            {
                string file = Path.Combine(aronium, "Aronium.Storage.Local", "Aronium.Local.properties");
                XElement custom = File.Exists(file)
                    ? XDocument.Load(file).Descendants().FirstOrDefault(e => e.Name.LocalName == "DatabasePath") : null;
                if (custom == null || custom.Value.Trim().Length == 0) return standard;
                string path = custom.Value.Trim();
                if (path.StartsWith(@"\\")) path = @"\\" + path.TrimStart('\\');
                // Not checked for existence: a server may be offline now and back later.
                return Directory.Exists(path) ? Path.Combine(path, "pos.db") : path;
            }
            catch (Exception ex)
            {
                Log("Could not read the database location: " + ex.Message);
                return standard;
            }
        }

        private static void Notify(string message, Severity severity)
        {
            Log(severity + ": " + message);
            try
            {
                if (Application.Current != null)
                    Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        try { ShowToast(message, severity); }
                        catch (Exception ex) { Log("Could not show the message: " + ex.Message); }
                    }));
            }
            catch (Exception ex) { Log("Could not show the message: " + ex.Message); }
        }

        // Kept separate so a changed Aronium API only costs the message, not the marking.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ShowToast(string message, Severity severity)
        {
            var type = severity == Severity.Success ? Aronium.Pos.Core.NotificationMessageType.Success
                : severity == Severity.Warning ? Aronium.Pos.Core.NotificationMessageType.Warning
                : Aronium.Pos.Core.NotificationMessageType.Error;
            Aronium.Modularity.Infrastructure.Events.EventAggregator.Instance
                .GetEvent<Aronium.Pos.Common.Events.NotificationEvent>()
                .Publish(new Aronium.Pos.Core.Models.Notification(message, type));
        }

        private static void Log(string message)
        {
            try
            {
                string file = Path.Combine(_dataDir, "log.txt");
                var info = new FileInfo(file);
                if (info.Exists && info.Length > 1000000)
                {
                    File.Copy(file, file + ".old", true);
                    File.Delete(file);
                }
                File.AppendAllText(file, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + message + Environment.NewLine);
            }
            catch { }
        }
    }
}
