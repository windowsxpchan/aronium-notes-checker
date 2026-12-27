// "Sold devices" page in Aronium's settings. Aronium finds it through ISettingsPage,
// calls Initialize each time settings open and Save when the user presses Save.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Aronium.Modularity;
using Aronium.Sdk.UI.Settings;

namespace SoldDeviceMarker
{
    [Plugin(Name = "SoldDeviceMarker.Settings")]
    public class SettingsPage : UserControl, ISettingsPage
    {
        private readonly TextBlock _file, _status, _colorStatus;
        private readonly StackPanel _users;
        private readonly Dictionary<string, ComboBox> _pickers = new Dictionary<string, ComboBox>();
        private Dictionary<string, string> _colors = new Dictionary<string, string>();
        private readonly HashSet<string> _changed = new HashSet<string>();
        private string _selected;
        private int _request; // ignores answers for a file that is no longer selected
        private bool _filling;

        public SettingsPage()
        {
            _file = new TextBlock { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold };
            _status = new TextBlock { TextWrapping = TextWrapping.Wrap, Opacity = 0.75, Margin = new Thickness(0, 4, 0, 16) };
            _colorStatus = new TextBlock { TextWrapping = TextWrapping.Wrap, Opacity = 0.75 };
            _users = new StackPanel();
            var browse = new Button
            {
                Content = "Choose Excel file...",
                Padding = new Thickness(16, 8, 16, 8),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            browse.Click += OnBrowse;

            var panel = new StackPanel { Margin = new Thickness(20), MaxWidth = 700, HorizontalAlignment = HorizontalAlignment.Left };
            foreach (UIElement e in new UIElement[]
            {
                Title("Device spreadsheet", 0),
                Help("When a sale's note contains an IMEI or Apple serial number, that device's row is highlighted in this Excel file."),
                _file, _status, browse,
                Title("User colours", 32),
                Help("Each row is highlighted in the colour of the user who made the sale. Changes apply to new sales only."),
                _colorStatus, _users
            }) panel.Children.Add(e);
            Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }

        private static TextBlock Title(string text, double top)
        {
            return new TextBlock { Text = text, FontSize = 20, Margin = new Thickness(0, top, 0, 8) };
        }

        private static TextBlock Help(string text)
        {
            return new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Opacity = 0.75, Margin = new Thickness(0, 0, 0, 16) };
        }

        public string DisplayName { get { return "Sold devices"; } }

        public void Initialize() { Select(SoldDeviceModule.Spreadsheet, false); }

        public void Save()
        {
            if (string.IsNullOrEmpty(_selected)) return;
            bool newFile = _selected != SoldDeviceModule.Spreadsheet;
            // Colours first, so the first sale marked in a new file already uses them.
            if (_changed.Count > 0)
                SoldDeviceModule.SaveColors(_selected, _colors, _changed);
            if (newFile) SoldDeviceModule.ChangeSpreadsheet(_selected);
            if (newFile || _changed.Count > 0) Select(_selected, false);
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
            int request = ++_request;
            bool none = string.IsNullOrEmpty(path);
            _file.Text = none ? "No file chosen" : path;
            _status.Text = none ? "Notes are not being checked." : unsaved ? "Press Save to start using this file." : "Checking...";
            _changed.Clear();
            _pickers.Clear();
            _users.Children.Clear();
            _colorStatus.Text = none ? "Choose the Excel file first." : "Loading...";
            if (none) return;

            // In the background: an offline server can take a long time to answer.
            Task.Run(delegate
            {
                bool exists = File.Exists(path);
                List<string> users = null;
                Dictionary<string, string> colors = null;
                string error = null;
                try
                {
                    users = SoldDeviceModule.ReadUserNames(true);
                    // Disabled users keep their colours, so count them when giving out new ones.
                    if (exists) colors = SellerColors.Load(path, SoldDeviceModule.ReadUserNames(false));
                }
                catch (Exception ex) { error = ex.Message; }

                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (request != _request) return;
                    if (!unsaved) _status.Text = exists ? "In use." : "This file can't be reached. Check the server or choose it again.";
                    if (colors != null) ShowColors(users, colors);
                    else _colorStatus.Text = "The colours can't be loaded" + (error == null ? " until the file can be reached." : ": " + error);
                }));
            });
        }

        public void ShowColors(List<string> users, Dictionary<string, string> colors)
        {
            _colors = colors;
            _colorStatus.Text = "";
            foreach (string user in users)
            {
                var picker = new ComboBox { Width = 170, VerticalContentAlignment = VerticalAlignment.Center };
                foreach (string[] entry in SellerColors.Palette)
                    picker.Items.Add(new ComboBoxItem { Content = entry[0], Tag = entry[1] });
                var swatch = new Border
                {
                    Width = 36, Height = 24, Margin = new Thickness(0, 0, 12, 0),
                    BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3)
                };
                string name = user;
                picker.SelectionChanged += delegate
                {
                    var item = (ComboBoxItem)picker.SelectedItem;
                    swatch.Background = (Brush)new BrushConverter().ConvertFromString("#" + item.Tag);
                    if (!_filling) Choose(name, (string)item.Tag);
                };
                _pickers[user] = picker;
                Show(user);

                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8), LastChildFill = false };
                row.Children.Add(swatch);
                row.Children.Add(new TextBlock
                {
                    Text = user, Width = 240, VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = user
                });
                row.Children.Add(picker);
                _users.Children.Add(row);
            }
        }

        // If someone else already has the colour, the two users swap.
        private void Choose(string user, string color)
        {
            string previous = _colors[user];
            if (previous == color) return;
            string other = _colors.Where(c => c.Value == color && c.Key != user).Select(c => c.Key).FirstOrDefault();
            _colors[user] = color;
            _changed.Add(user);
            if (other == null) return;
            _colors[other] = previous;
            _changed.Add(other);
            if (_pickers.ContainsKey(other)) Show(other);
        }

        private void Show(string user)
        {
            _filling = true;
            _pickers[user].SelectedIndex = Array.FindIndex(SellerColors.Palette, p => p[1] == _colors[user]);
            _filling = false;
        }
    }
}
