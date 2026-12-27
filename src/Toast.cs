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
            string color = severity == Severity.Success ? "#1F7A4D" : severity == Severity.Warning ? "#B45309" : "#B91C1C";
            var text = new StackPanel { Margin = new Thickness(16, 12, 16, 12) };
            text.Children.Add(new TextBlock { Text = App.Name, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White });
            text.Children.Add(new TextBlock { Text = message, FontSize = 14, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White, Margin = new Thickness(0, 4, 0, 0) });
            var window = new Window
            {
                Content = text, Width = 380, SizeToContent = SizeToContent.Height,
                Background = (Brush)new BrushConverter().ConvertFromString(color),
                WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Cursor = System.Windows.Input.Cursors.Hand,
                ShowInTaskbar = false, ShowActivated = false, Focusable = false, Topmost = true, ToolTip = "Click to close"
            };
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
