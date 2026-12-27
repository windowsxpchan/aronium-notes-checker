// The settings window: the spreadsheet and each user's colour.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SoldDeviceMarker
{
    public class SettingsWindow : Window
    {
        private readonly TextBlock _file, _status, _colorStatus;
        private readonly Button _save;
        private readonly StackPanel _users;
        private readonly Dictionary<string, ComboBox> _pickers = new Dictionary<string, ComboBox>();
        private Dictionary<string, string> _colors = new Dictionary<string, string>();
        private readonly HashSet<string> _changed = new HashSet<string>();
        private string _selected;
        private int _request; // ignores answers for a file that is no longer selected
        private bool _filling;

        public SettingsWindow()
        {
            _file = new TextBlock { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold };
            _status = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Theme.Muted, Margin = new Thickness(0, 4, 0, 16) };
            _colorStatus = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Theme.Muted };
            _users = new StackPanel();
            Button browse = Theme.Button("Choose Excel file...", false);
            browse.HorizontalAlignment = HorizontalAlignment.Left;
            browse.Click += OnBrowse;

            var panel = new StackPanel { Margin = new Thickness(24, 24, 24, 8) };
            panel.Children.Add(Theme.Header(App.Name, "Highlights sold devices in your stock list"));
            panel.Children.Add(Theme.Card(
                Heading("Device spreadsheet"),
                Help("When a sale's note contains an IMEI or serial number, that device's row is highlighted in this Excel file."),
                _file, _status, browse));
            panel.Children.Add(Theme.Card(
                Heading("User colours"),
                Help("Each row is highlighted in the colour of the user who made the sale. Changes apply to new sales only."),
                _colorStatus, _users));
            _save = Theme.Button("Save", true);
            _save.IsDefault = true;
            _save.IsEnabled = false;
            _save.MinWidth = 100;
            _save.Click += delegate { Save(); };
            Button close = Theme.Button("Close", false);
            close.IsCancel = true;
            close.MinWidth = 100;
            close.Margin = new Thickness(8, 0, 0, 0);
            close.Click += delegate { Close(); };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(24, 12, 24, 16) };
            buttons.Children.Add(_save);
            buttons.Children.Add(close);
            DockPanel.SetDock(buttons, Dock.Bottom);
            var layout = new DockPanel();
            layout.Children.Add(buttons);
            layout.Children.Add(new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Content = layout;
            Title = App.Name;
            Width = 620;
            Height = 760;
            MinWidth = 520;
            MinHeight = 400;
            Theme.Apply(this);
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        private static TextBlock Heading(string text)
        {
            return new TextBlock { Text = text, FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) };
        }

        private static TextBlock Help(string text)
        {
            return new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Theme.Muted, Margin = new Thickness(0, 0, 0, 16) };
        }

        public void Load() { Select(App.Spreadsheet, false); }

        private bool Save()
        {
            try
            {
                bool newFile = _selected != App.Spreadsheet;
                // Colours first, so the first sale marked in a new file already uses them.
                if (_changed.Count > 0) App.SaveColors(_selected, _colors, _changed);
                if (newFile) App.ChangeSpreadsheet(_selected);
                Select(_selected, false);
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "The settings could not be saved: " + ex.Message, App.Name, MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            base.OnClosing(e);
            if (!_save.IsEnabled) return;
            MessageBoxResult answer = MessageBox.Show(this, "Save your changes?", App.Name, MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            e.Cancel = answer == MessageBoxResult.Cancel || (answer == MessageBoxResult.Yes && !Save());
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
            if (dialog.ShowDialog(this) == true) Select(dialog.FileName, true);
        }

        private void Select(string path, bool unsaved)
        {
            _selected = path;
            _save.IsEnabled = unsaved;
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
                    users = App.Watcher.ReadUserNames(true);
                    if (exists) colors = App.Watcher.LoadColors(path);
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
                var picker = new ComboBox { Width = 170 };
                foreach (string[] entry in SellerColors.Palette)
                    picker.Items.Add(new ComboBoxItem { Content = entry[0], Tag = entry[1] });
                var swatch = new Border
                {
                    Width = 28, Height = 28, Margin = new Thickness(0, 0, 12, 0),
                    BorderBrush = Theme.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14)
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
            _save.IsEnabled = true;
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
