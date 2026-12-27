// The app: runs by the clock beside Aronium, starts the watcher and shows its messages.
// It only reads Aronium's database; nothing is loaded into Aronium itself.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Xml.Linq;
using Forms = System.Windows.Forms;

[assembly: AssemblyTitle("Rowlight")]

namespace SoldDeviceMarker
{
    public static class App
    {
        public const string Name = "Rowlight";
        private const string DefaultColor = "FF9999"; // for a sale whose user no longer exists
        private static Watcher _watcher;
        private static Settings _settings;
        private static SettingsWindow _window;
        private static string _dataDir;
        private static Updater _updater;
        private static int _updating;

        // --background: started with Windows, so no window. --exit: close the running copy.
        // --data <folder>: keep settings and logs somewhere else, for testing.
        [STAThread]
        private static void Main(string[] args)
        {
            bool first;
            using (var mutex = new Mutex(true, "SoldDeviceMarker", out first))
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, "SoldDeviceMarker.Show"))
            using (var exit = new EventWaitHandle(false, EventResetMode.AutoReset, "SoldDeviceMarker.Exit"))
            {
                if (!first)
                {
                    if (args.Contains("--exit")) exit.Set();
                    else if (!args.Contains("--background")) show.Set();
                    return;
                }
                if (args.Contains("--exit")) return;
                try { Run(args, show, exit); }
                catch (Exception ex)
                {
                    Log("Stopped: " + ex);
                    MessageBox.Show(Name + " has stopped: " + ex.Message, Name, MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private static void Run(string[] args, WaitHandle show, WaitHandle exit)
        {
            string aronium = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Aronium");
            int data = Array.IndexOf(args, "--data");
            _dataDir = data >= 0 && data + 1 < args.Length ? args[data + 1] : Path.Combine(aronium, "SoldDeviceMarker");
            Directory.CreateDirectory(_dataDir);
            _settings = new Settings(Path.Combine(_dataDir, "settings.txt"), Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.txt"));

            string program = _settings.Get("AroniumFolder")
                ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Aronium");
            string database = _settings.Get("Database") ?? FindDatabase(program, aronium);
            _updater = new Updater(_dataDir, _settings);
            _watcher = new Watcher(database, Spreadsheet, DefaultColor, _dataDir, Notify);

            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.DispatcherUnhandledException += (s, e) =>
            {
                e.Handled = true; // a broken window must not stop the checking
                Notify("Something went wrong: " + e.Exception.Message, Severity.Error);
            };
            using (var icon = new Forms.NotifyIcon())
            {
                icon.Icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
                icon.Text = Name;
                icon.ContextMenuStrip = new Forms.ContextMenuStrip();
                icon.ContextMenuStrip.Items.Add("Settings", null, (s, e) => ShowSettings());
                icon.ContextMenuStrip.Items.Add("Check for updates", null, (s, e) => ThreadPool.QueueUserWorkItem(delegate { Update(true); }));
                icon.ContextMenuStrip.Items.Add("Open log and backups", null, (s, e) => System.Diagnostics.Process.Start("explorer.exe", "\"" + _dataDir + "\""));
                icon.ContextMenuStrip.Items.Add("Exit", null, (s, e) => app.Shutdown());
                icon.MouseClick += (s, e) => { if (e.Button == Forms.MouseButtons.Left) ShowSettings(); };
                icon.Visible = true;

                ThreadPool.RegisterWaitForSingleObject(show, (s, t) => app.Dispatcher.BeginInvoke(new Action(ShowSettings)), null, -1, false);
                ThreadPool.RegisterWaitForSingleObject(exit, (s, t) => app.Dispatcher.BeginInvoke(new Action(app.Shutdown)), null, -1, true);
                app.Startup += (s, e) => { if (Spreadsheet == null || !args.Contains("--background")) ShowSettings(); };

                Log("Started. Database: " + database + " Spreadsheet: " + (Spreadsheet ?? "none chosen"));
                var timer = new Timer(delegate { _watcher.Poll(); }, null, 1000, 5000);
                if (_updater.JustUpdated()) Notify("Updated to version " + _updater.Current.ToString(3) + ".", Severity.Success);
                var updates = new Timer(delegate { Update(false); }, null, TimeSpan.FromSeconds(30), TimeSpan.FromHours(3));
                app.Run();

                icon.Visible = false;
                updates.Dispose();
                using (var stopped = new ManualResetEvent(false)) // let a save in progress finish
                    if (timer.Dispose(stopped)) stopped.WaitOne(15000);
                Log("Closed.");
            }
        }

        private static void Update(bool asked)
        {
            if (!asked && !_updater.Enabled) return;
            if (Interlocked.Exchange(ref _updating, 1) == 1) return;
            try
            {
                string installer = _updater.Download(asked);
                if (installer == null)
                {
                    if (asked) Notify("You have the latest version, " + _updater.Current.ToString(3) + ".", Severity.Success);
                    return;
                }
                // Not while someone is changing the settings, because this closes the window.
                while (!asked && _window != null) Thread.Sleep(5000);
                Log("Installing an update.");
                Updater.Install(installer);
            }
            catch (Exception ex)
            {
                // Tills are often offline, so an automatic check only writes to the log.
                string message = "Could not update: " + ex.Message;
                if (asked) Notify(message, Severity.Warning);
                else Log(message);
            }
            finally { Interlocked.Exchange(ref _updating, 0); }
        }

        private static void ShowSettings()
        {
            if (_window == null)
            {
                _window = new SettingsWindow();
                _window.Closed += delegate { _window = null; };
                _window.Load();
                _window.Show();
            }
            if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
            _window.Activate();
        }

        /// <summary>The spreadsheet in use, or null if none has been chosen.</summary>
        public static string Spreadsheet { get { return _settings == null ? null : _settings.Get("Spreadsheet"); } }

        public static Watcher Watcher { get { return _watcher; } }

        public static void ChangeSpreadsheet(string path)
        {
            _settings.Set("Spreadsheet", path);
            _watcher.Spreadsheet = path;
            Log("Spreadsheet changed to " + path);
        }

        public static void SaveColors(string spreadsheet, Dictionary<string, string> shown, ICollection<string> changed)
        {
            _watcher.SaveColors(spreadsheet, shown, changed);
            Log("User colours changed: " + string.Join(", ", changed));
        }

        /// <summary>
        /// Where Aronium keeps its database: a custom location if one is set, otherwise
        /// Data\pos.db in its program folder, then in the user's profile.
        /// </summary>
        public static string FindDatabase(string program, string profile)
        {
            string standard = Path.Combine(program, "Data", "pos.db");
            if (!File.Exists(standard)) standard = Path.Combine(profile, "Data", "pos.db");
            try
            {
                string file = Path.Combine(profile, "Aronium.Storage.Local", "Aronium.Local.properties");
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
            if (Application.Current != null)
                Application.Current.Dispatcher.BeginInvoke(new Action(delegate { Toast.Show(message, severity); }));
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
