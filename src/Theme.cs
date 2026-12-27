// The look shared by the app and its installer: colours, control styles and the logo.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SoldDeviceMarker
{
    public static class Theme
    {
        public static readonly Brush Ink = Brush("#0F172A"), Muted = Brush("#64748B"), Blue = Brush("#2F5BFF"), Yellow = Brush("#FFD43B"),
            Page = Brush("#F4F6FB"), Line = Brush("#DDE3EE"), Amber = Brush("#FF9F1C"), Red = Brush("#E5484D");

        private static Brush Brush(string hex)
        {
            var brush = (Brush)new BrushConverter().ConvertFromString(hex);
            brush.Freeze();
            return brush;
        }

        public static void Apply(Window window)
        {
            window.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(Styles));
            window.Background = Page;
            window.Foreground = Ink;
            window.FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            window.FontSize = 14;
            window.UseLayoutRounding = true;
        }

        /// <summary>A phone with a highlighter stroke across it.</summary>
        public static FrameworkElement Logo(double size)
        {
            var canvas = new Canvas { Width = 256, Height = 256 };
            Block(canvas, Blue, 8, 8, 240, 240, 56);
            Block(canvas, Brushes.White, 82, 38, 92, 180, 20);
            Block(canvas, Blue, 114, 54, 28, 8, 4);
            Block(canvas, Yellow, 40, 104, 176, 48, 12);
            return new Viewbox { Width = size, Height = size, Child = canvas };
        }

        private static void Block(Canvas canvas, Brush fill, double x, double y, double width, double height, double radius)
        {
            var r = new Rectangle { Fill = fill, Width = width, Height = height, RadiusX = radius, RadiusY = radius };
            Canvas.SetLeft(r, x);
            Canvas.SetTop(r, y);
            canvas.Children.Add(r);
        }

        public static FrameworkElement Header(string title, string subtitle)
        {
            var text = new StackPanel { Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = title, FontSize = 22, FontWeight = FontWeights.SemiBold });
            text.Children.Add(new TextBlock { Text = subtitle, Foreground = Muted, TextWrapping = TextWrapping.Wrap });
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 20) };
            header.Children.Add(Logo(48));
            header.Children.Add(text);
            return header;
        }

        public static Border Card(params UIElement[] content)
        {
            var panel = new StackPanel();
            foreach (UIElement e in content) panel.Children.Add(e);
            return new Border
            {
                Child = panel, Background = Brushes.White, BorderBrush = Line, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12), Padding = new Thickness(20), Margin = new Thickness(0, 0, 0, 16)
            };
        }

        public static Button Button(string text, bool primary)
        {
            var button = new Button { Content = text };
            if (primary) button.SetResourceReference(FrameworkElement.StyleProperty, "Primary");
            return button;
        }

        private const string Styles = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Style TargetType='Button'>
    <Setter Property='Background' Value='White'/><Setter Property='Foreground' Value='#0F172A'/><Setter Property='BorderBrush' Value='#C9D2E3'/>
    <Setter Property='Padding' Value='18,9'/><Setter Property='FontWeight' Value='SemiBold'/><Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
      <Border x:Name='b' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='8' Padding='{TemplateBinding Padding}'>
        <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Opacity' Value='0.85'/></Trigger>
        <Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Opacity' Value='0.7'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter TargetName='b' Property='Opacity' Value='0.4'/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='Primary' TargetType='Button' BasedOn='{StaticResource {x:Type Button}}'>
    <Setter Property='Background' Value='#2F5BFF'/><Setter Property='BorderBrush' Value='#2F5BFF'/><Setter Property='Foreground' Value='White'/>
  </Style>
  <Style TargetType='TextBox'>
    <Setter Property='Padding' Value='10,8'/><Setter Property='BorderBrush' Value='#C9D2E3'/><Setter Property='VerticalContentAlignment' Value='Center'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TextBox'>
      <Border x:Name='b' Background='White' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='8'><ScrollViewer x:Name='PART_ContentHost'/></Border>
      <ControlTemplate.Triggers><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#2F5BFF'/></Trigger></ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='CheckBox'>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CheckBox'>
      <StackPanel Orientation='Horizontal' Background='Transparent'>
        <Border x:Name='b' Width='20' Height='20' CornerRadius='5' BorderThickness='1' BorderBrush='#94A3B8' Background='White'>
          <Path x:Name='t' Data='M 4 9 L 8 13 L 14 5' Stroke='White' StrokeThickness='2' Visibility='Collapsed'/></Border>
        <ContentPresenter Margin='10,0,0,0' VerticalAlignment='Center'/></StackPanel>
      <ControlTemplate.Triggers>
        <Trigger Property='IsChecked' Value='True'><Setter TargetName='b' Property='Background' Value='#2F5BFF'/><Setter TargetName='b' Property='BorderBrush' Value='#2F5BFF'/><Setter TargetName='t' Property='Visibility' Value='Visible'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.5'/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='ComboBoxItem'>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBoxItem'>
      <Border x:Name='b' Padding='10,6' CornerRadius='6' Background='Transparent'><ContentPresenter/></Border>
      <ControlTemplate.Triggers><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='b' Property='Background' Value='#E8EDFF'/></Trigger></ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='ComboBox'>
    <Setter Property='Cursor' Value='Hand'/><Setter Property='MaxDropDownHeight' Value='280'/><Setter Property='BorderBrush' Value='#C9D2E3'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBox'><Grid>
      <ToggleButton Focusable='False' ClickMode='Press' IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'>
        <ToggleButton.Template><ControlTemplate TargetType='ToggleButton'><Border Background='White' BorderBrush='{Binding BorderBrush, RelativeSource={RelativeSource AncestorType=ComboBox}}' BorderThickness='1' CornerRadius='8'>
          <Path Data='M 0 0 L 4 4 L 8 0' Stroke='#64748B' StrokeThickness='1.6' HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,12,0'/></Border></ControlTemplate></ToggleButton.Template></ToggleButton>
      <ContentPresenter Content='{TemplateBinding SelectionBoxItem}' IsHitTestVisible='False' Margin='12,8,30,8' VerticalAlignment='Center'/>
      <Popup x:Name='PART_Popup' AllowsTransparency='True' Placement='Bottom' VerticalOffset='4' IsOpen='{TemplateBinding IsDropDownOpen}'>
        <Border Background='White' BorderBrush='#DDE3EE' BorderThickness='1' CornerRadius='8' Padding='4' MinWidth='{TemplateBinding ActualWidth}' MaxHeight='{TemplateBinding MaxDropDownHeight}'>
          <ScrollViewer VerticalScrollBarVisibility='Auto'><ItemsPresenter KeyboardNavigation.DirectionalNavigation='Contained'/></ScrollViewer></Border></Popup></Grid>
      <ControlTemplate.Triggers><Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter Property='BorderBrush' Value='#2F5BFF'/></Trigger></ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
</ResourceDictionary>";
    }
}
