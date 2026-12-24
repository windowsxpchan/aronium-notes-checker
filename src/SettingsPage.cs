// "Sold devices" page in Aronium's settings. Aronium finds it through ISettingsPage,
// calls Initialize each time settings open and Save when the user presses Save.
using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Aronium.Modularity;
using Aronium.Sdk.UI.Settings;

namespace SoldDeviceMarker
{
    [Plugin(Name = "SoldDeviceMarker.Settings")]
    public class SettingsPage : UserControl, ISettingsPage
    {
        private readonly TextBlock _file, _status;
        private string _selected;

        public SettingsPage()
        {
            var title = new TextBlock { Text = "Device spreadsheet", FontSize = 20, Margin = new Thickness(0, 0, 0, 8) };
            var help = new TextBlock
            {
                Text = "When a sale's note contains an IMEI or Apple serial number, that device's row is highlighted in this Excel file.",
                TextWrapping = TextWrapping.Wrap,
                Opacity = 0.75,
                Margin = new Thickness(0, 0, 0, 16)
            };
            _file = new TextBlock { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold };
            _status = new TextBlock { TextWrapping = TextWrapping.Wrap, Opacity = 0.75, Margin = new Thickness(0, 4, 0, 16) };
            var browse = new Button
            {
                Content = "Choose Excel file...",
                Padding = new Thickness(16, 8, 16, 8),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            browse.Click += OnBrowse;

            var panel = new StackPanel { Margin = new Thickness(20), MaxWidth = 700, HorizontalAlignment = HorizontalAlignment.Left };
            foreach (UIElement e in new UIElement[] { title, help, _file, _status, browse }) panel.Children.Add(e);
            Content = panel;
        }

        public string DisplayName { get { return "Sold devices"; } }

        public void Initialize() { Select(SoldDeviceModule.Spreadsheet, false); }

        public void Save()
        {
            if (string.IsNullOrEmpty(_selected) || _selected == SoldDeviceModule.Spreadsheet) return;
            SoldDeviceModule.ChangeSpreadsheet(_selected);
            Select(_selected, false);
        }

        private void OnBrowse(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Choose the device spreadsheet",
                Filter = "Excel workbook (*.xlsx;*.xlsm)|*.xlsx;*.xlsm"
            };
            try
            {
                if (!string.IsNullOrEmpty(_selected)) dialog.InitialDirectory = Path.GetDirectoryName(_selected);
            }
            catch (ArgumentException) { }
            if (dialog.ShowDialog(Window.GetWindow(this)) == true) Select(dialog.FileName, true);
        }

        private void Select(string path, bool unsaved)
        {
            _selected = path;
            bool none = string.IsNullOrEmpty(path);
            _file.Text = none ? "No file chosen" : path;
            _status.Text = none ? "Notes are not being checked."
                : unsaved ? "Press Save to start using this file."
                : "Checking...";
            if (none || unsaved) return;
            // In the background: an offline server can take a long time to answer.
            Task.Run(() => File.Exists(path)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_selected == path && _status.Text == "Checking...")
                    _status.Text = t.Result ? "In use." : "This file can't be reached. Check the server or choose it again.";
            })));
        }
    }
}
