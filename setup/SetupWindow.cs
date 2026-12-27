// The installer's window. --silent installs or removes without asking anything. --update is
// used by the app to update itself: it installs silently and opens the app again.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SoldDeviceMarker;
using Forms = System.Windows.Forms;

[assembly: AssemblyTitle("Rowlight Setup")]

namespace SoldDeviceSetup
{
    public class SetupWindow : Window
    {
        private static readonly string Self = Assembly.GetExecutingAssembly().Location;
        private readonly Installer _installer = new Installer();
        private readonly TextBox _aronium;
        private readonly CheckBox _startup;
        private readonly TextBlock _status;
        private readonly Button _browse, _install, _close;
        private bool _busy;

        [STAThread]
        private static int Main(string[] args)
        {
            bool update = args.Contains("--update"), silent = update || args.Contains("--silent");
            try
            {
                int plugin = Array.IndexOf(args, "--remove-plugin");
                if (plugin >= 0) Installer.RemoveOldPlugin(args[plugin + 1]);
                else if (args.Contains("--uninstall")) return Uninstall(silent);
                else if (silent) Silent(update);
                else new Application().Run(new SetupWindow());
                return 0;
            }
            catch (Exception ex)
            {
                if (!silent) MessageBox.Show(ex.Message, Installer.Name + " Setup", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
        }

        private static void Silent(bool update)
        {
            var i = new Installer();
            try { i.Install(i.DefaultAronium(), !i.IsInstalled || i.StartsWithWindows, PackedApp(), Self); }
            catch (Exception ex)
            {
                if (update) i.Log("The update was not installed: " + ex.Message);
                throw;
            }
            finally { if (update && File.Exists(i.App)) Process.Start(i.App, "--background"); }
        }

        private static int Uninstall(bool silent)
        {
            if (!silent && MessageBox.Show("Remove " + Installer.Name + " from this PC?\n\nYour spreadsheet isn't changed. The app's settings, log and backups are kept.",
                Installer.Name, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return 1;
            new Installer().Uninstall(Self);
            if (!silent) MessageBox.Show(Installer.Name + " has been removed.", Installer.Name, MessageBoxButton.OK, MessageBoxImage.Information);
            return 0;
        }

        private static byte[] PackedApp()
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app"))
            using (var m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); }
        }

        public SetupWindow()
        {
            bool update = _installer.IsInstalled;
            Title = Installer.Name + " Setup";
            Width = 540;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.CanMinimize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Theme.Apply(this);

            _aronium = new TextBox { Text = _installer.DefaultAronium() };
            _browse = Theme.Button("Browse...", false);
            _browse.Margin = new Thickness(8, 0, 0, 0);
            _browse.Click += OnBrowse;
            var folder = new DockPanel { Margin = new Thickness(0, 6, 0, 18) };
            DockPanel.SetDock(_browse, Dock.Right);
            folder.Children.Add(_browse);
            folder.Children.Add(_aronium);

            // An update keeps the choice made before.
            _startup = new CheckBox { Content = "Start with Windows, minimised by the clock", IsChecked = !update || _installer.StartsWithWindows };
            _status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8), MinHeight = 38 };
            _install = Theme.Button(update ? "Update" : "Install", true);
            _install.IsDefault = true;
            _install.MinWidth = 100;
            _install.Click += OnInstall;
            _close = Theme.Button("Cancel", false);
            _close.IsCancel = true;
            _close.MinWidth = 100;
            _close.Margin = new Thickness(8, 0, 0, 0);
            _close.Click += delegate { Close(); };
            Closing += (s, e) => e.Cancel = _busy;
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            buttons.Children.Add(_install);
            buttons.Children.Add(_close);

            var panel = new StackPanel { Margin = new Thickness(24) };
            panel.Children.Add(Theme.Header((update ? "Update to " : "Install ") + Installer.Name + " " + Installer.Version, "Highlights sold devices in your stock list"));
            panel.Children.Add(Theme.Card(new TextBlock { Text = "Aronium folder", FontWeight = FontWeights.SemiBold }, folder, _startup));
            panel.Children.Add(_status);
            panel.Children.Add(buttons);
            Content = panel;
        }

        private void OnBrowse(object sender, RoutedEventArgs e)
        {
            using (var dialog = new Forms.FolderBrowserDialog { Description = "Choose the folder Aronium is installed in", SelectedPath = _aronium.Text, ShowNewFolderButton = false })
                if (dialog.ShowDialog() == Forms.DialogResult.OK) _aronium.Text = dialog.SelectedPath;
        }

        private async void OnInstall(object sender, RoutedEventArgs e)
        {
            string aronium = _aronium.Text.Trim().TrimEnd('\\');
            bool startup = _startup.IsChecked == true;
            if (!Installer.IsAronium(aronium)) { Say("Aronium isn't in that folder. Choose the folder that contains Aronium.Pos.exe.", true); return; }
            SetBusy(true);
            Say("Installing...", false);
            try
            {
                await Task.Run(() => _installer.Install(aronium, startup, PackedApp(), Self));
                bool pluginLeft = Directory.Exists(Installer.OldPlugin(aronium)) && !await Task.Run(() => RemovePluginAsAdmin(aronium));
                // Through Explorer, so it runs as a normal program even if this installer doesn't.
                Process.Start("explorer.exe", "\"" + _installer.App + "\"");
                Say(pluginLeft ? "Installed. The old Aronium plugin couldn't be removed. It does nothing, so you can leave it."
                    : "Installed. Choose your spreadsheet in the Rowlight window.", false);
                _install.Visibility = Visibility.Collapsed;
                _aronium.IsEnabled = _browse.IsEnabled = _startup.IsEnabled = false;
                _close.Content = "Finish";
                _busy = false;
                _close.IsEnabled = true;
            }
            catch (Exception ex)
            {
                Say("Not installed: " + ex.Message, true);
                SetBusy(false);
            }
        }

        private static bool RemovePluginAsAdmin(string aronium)
        {
            try { Process.Start(new ProcessStartInfo(Self, "--silent --remove-plugin \"" + aronium + "\"") { Verb = "runas", UseShellExecute = true }).WaitForExit(); }
            catch (System.ComponentModel.Win32Exception) { } // the user said no
            return !Directory.Exists(Installer.OldPlugin(aronium));
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            _install.IsEnabled = _close.IsEnabled = _browse.IsEnabled = _aronium.IsEnabled = _startup.IsEnabled = !busy;
        }

        private void Say(string text, bool error)
        {
            _status.Text = text;
            _status.Foreground = error ? Theme.Red : Theme.Ink;
        }
    }
}
