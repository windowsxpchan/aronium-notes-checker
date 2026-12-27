// Installs, updates and removes the app for the current Windows user. No admin rights
// are needed, except to remove the old plugin from Aronium's program folder.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace SoldDeviceSetup
{
    public class Installer
    {
        public const string Name = "Sold Devices";
        private const string AppFile = "SoldDeviceMarker.exe", UninstallFile = "Uninstall.exe";
        // Aronium's own database library, copied so that Aronium can still be updated while the app runs.
        private static readonly string[] Library = { "System.Data.SQLite.dll", @"x64\SQLite.Interop.dll", @"x86\SQLite.Interop.dll" };

        // Changed only by the tests.
        public string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Name);
        public string StartupLink = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), Name + ".lnk");
        public string MenuLink = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Name + ".lnk");
        public string RegistryKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\SoldDevices";

        public string App { get { return Path.Combine(Folder, AppFile); } }
        public bool IsInstalled { get { return File.Exists(App); } }
        public static string Version { get { return Assembly.GetExecutingAssembly().GetName().Version.ToString(3); } }

        /// <summary>The Aronium folder of the installed copy, or the usual one.</summary>
        public string DefaultAronium()
        {
            string settings = Path.Combine(Folder, "settings.txt");
            string line = File.Exists(settings) ? File.ReadAllLines(settings).FirstOrDefault(l => l.StartsWith("AroniumFolder=")) : null;
            string saved = line == null ? null : line.Substring("AroniumFolder=".Length).Trim();
            return saved != null && IsAronium(saved) ? saved
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Aronium");
        }

        public static bool IsAronium(string folder)
        {
            try { return File.Exists(Path.Combine(folder, Library[0])) && File.Exists(Path.Combine(folder, Library[1])); }
            catch (ArgumentException) { return false; }
        }

        /// <param name="app">The app's exe, which is packed inside the installer.</param>
        /// <param name="self">The installer's own file, kept as the uninstaller.</param>
        public void Install(string aronium, bool startWithWindows, byte[] app, string self)
        {
            if (!IsAronium(aronium)) throw new InvalidOperationException("Aronium was not found in " + aronium + ".");
            StopApp();
            foreach (string file in Library)
            {
                string from = Path.Combine(aronium, file), to = Path.Combine(Folder, file);
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                if (File.Exists(from)) File.Copy(from, to, true);
            }
            File.WriteAllBytes(App, app);
            string uninstall = Path.Combine(Folder, UninstallFile);
            if (!string.Equals(self, uninstall, StringComparison.OrdinalIgnoreCase)) File.WriteAllBytes(uninstall, File.ReadAllBytes(self));
            File.WriteAllText(Path.Combine(Folder, "settings.txt"), "AroniumFolder=" + aronium + Environment.NewLine, Encoding.UTF8);

            CreateLink(MenuLink, "");
            if (startWithWindows) CreateLink(StartupLink, "--background");
            else File.Delete(StartupLink);

            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RegistryKey))
            {
                key.SetValue("DisplayName", Name + " for Aronium");
                key.SetValue("DisplayVersion", Version);
                key.SetValue("DisplayIcon", App);
                key.SetValue("Publisher", "windowsxpchan");
                key.SetValue("InstallLocation", Folder);
                key.SetValue("UninstallString", "\"" + uninstall + "\" --uninstall");
                key.SetValue("QuietUninstallString", "\"" + uninstall + "\" --uninstall --silent");
                key.SetValue("EstimatedSize", (int)(Directory.GetFiles(Folder, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length) / 1024), RegistryValueKind.DWord);
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
        }

        /// <summary>Settings, log and backups are kept. Only files this installer created are removed.</summary>
        public void Uninstall(string self)
        {
            StopApp();
            File.Delete(StartupLink);
            File.Delete(MenuLink);
            foreach (string file in Library.Concat(new[] { AppFile, "settings.txt" }))
                if (File.Exists(Path.Combine(Folder, file))) File.Delete(Path.Combine(Folder, file));
            foreach (string dir in new[] { "x64", "x86" }) RemoveIfEmpty(Path.Combine(Folder, dir));
            Registry.CurrentUser.DeleteSubKeyTree(RegistryKey, false);

            string uninstall = Path.Combine(Folder, UninstallFile);
            if (!string.Equals(self, uninstall, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(uninstall);
                RemoveIfEmpty(Folder);
                return;
            }
            // A running program can't delete itself, so this happens a moment after it closes.
            Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 4 127.0.0.1 >nul & del \"" + uninstall + "\" & rd \"" + Folder + "\"")
                { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });
        }

        private static void RemoveIfEmpty(string dir)
        {
            if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
        }

        // Asks a running copy to finish what it is doing and close.
        private void StopApp()
        {
            if (!IsRunning()) return;
            Process.Start(App, "--exit").WaitForExit(10000);
            for (int i = 0; i < 80; i++)
            {
                if (!IsRunning()) return;
                Thread.Sleep(250);
            }
            throw new InvalidOperationException(Name + " is still running. Right-click its icon by the clock, choose Exit, then try again.");
        }

        private bool IsRunning()
        {
            foreach (Process p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(AppFile)))
                using (p)
                {
                    try { if (string.Equals(p.MainModule.FileName, App, StringComparison.OrdinalIgnoreCase)) return true; }
                    catch (System.ComponentModel.Win32Exception) { if (IsInstalled) return true; } // started as administrator
                    catch (InvalidOperationException) { } // it has just closed
                }
            return false;
        }

        private void CreateLink(string file, string arguments)
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic link = shell.CreateShortcut(file);
            link.TargetPath = App;
            link.Arguments = arguments;
            link.WorkingDirectory = Folder;
            link.Description = "Highlights devices sold in Aronium in your spreadsheet";
            link.Save();
        }

        // Version 1 was an Aronium plugin, which Aronium blocks.
        public static string OldPlugin(string aronium) { return Path.Combine(aronium, "Modules", "SoldDeviceMarker"); }

        public static void RemoveOldPlugin(string aronium)
        {
            string dir = OldPlugin(aronium);
            foreach (string file in new[] { "SoldDeviceMarker.dll", "settings.txt" })
                if (File.Exists(Path.Combine(dir, file))) File.Delete(Path.Combine(dir, file));
            RemoveIfEmpty(dir);
        }
    }
}
