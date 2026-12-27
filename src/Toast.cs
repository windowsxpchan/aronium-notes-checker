// A message in the bottom right corner. Windows hides its own notifications while a
// full-screen till is open, so this is a small window that never takes the keyboard.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace SoldDeviceMarker
{
    public static class Toast
    {
        private static readonly List<Window> Open = new List<Window>(); // oldest first

        public static void Show(string message, Severity severity)
        {
            Brush accent = severity == Severity.Success ? Theme.Yellow : severity == Severity.Warning ? Theme.Amber : Theme.Red;
            string title = severity == Severity.Success ? App.Name : severity == Severity.Warning ? App.Name + " needs you" : App.Name + " has a problem";
            var text = new StackPanel { Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, Foreground = accent });
            text.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White, Margin = new Thickness(0, 2, 0, 0) });
            var content = new DockPanel { Margin = new Thickness(16, 14, 16, 14) };
            content.Children.Add(Theme.Logo(36));
            content.Children.Add(text);
            var window = new Window
            {
                Title = App.Name, Width = 380, SizeToContent = SizeToContent.Height,
                WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Cursor = System.Windows.Input.Cursors.Hand,
                ShowInTaskbar = false, ShowActivated = false, Focusable = false, Topmost = true, ToolTip = "Click to close"
            };
            Theme.Apply(window);
            window.AllowsTransparency = true; // for the rounded corners
            window.Background = Brushes.Transparent;
            window.Content = new Border { Child = content, Background = Theme.Ink, CornerRadius = new CornerRadius(12) };
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(severity == Severity.Success ? 6 : 20) };
            timer.Tick += delegate { window.Close(); };
            window.MouseLeftButtonUp += delegate { window.Close(); };
            window.SizeChanged += delegate { Arrange(); };
            window.Closed += delegate { timer.Stop(); Open.Remove(window); Arrange(); };
            Open.Add(window);
            if (Open.Count > 4) Open[0].Close();
            window.Show();
            timer.Start();
        }

        private static void Arrange()
        {
            Rect area = SystemParameters.WorkArea;
            double bottom = area.Bottom - 12;
            for (int i = Open.Count - 1; i >= 0; i--)
            {
                Open[i].Left = area.Right - Open[i].Width - 12;
                Open[i].Top = bottom - Open[i].ActualHeight;
                bottom -= Open[i].ActualHeight + 8;
            }
        }
    }
}
