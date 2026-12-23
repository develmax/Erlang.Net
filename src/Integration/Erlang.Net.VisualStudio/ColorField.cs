using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Erlang.Net.VisualStudio;

internal sealed class ColorField : StackPanel
{
    internal TextBox Input { get; } = new() { Width = 84, FontFamily = new FontFamily("Consolas"), VerticalContentAlignment = VerticalAlignment.Center };
    internal Brush Sample { get; private set; } = SystemColors.ControlTextBrush;

    internal ColorField(string role, string help)
    {
        Orientation = Orientation.Horizontal;
        var chip = new Border { Width = 28, Height = 16, CornerRadius = new CornerRadius(2) };
        var button = new Button { Content = chip, Padding = new Thickness(3), ToolTip = help + "\nClick to choose a color." };
        Theme.Style(button);
        button.MinWidth = 0;
        button.Width = 42;
        Theme.Style(Input);
        AutomationProperties.SetName(button, "Choose " + role + " color");
        AutomationProperties.SetName(Input, role + " color");
        AutomationProperties.SetHelpText(Input, help);
        Input.ToolTip = help + "\nEnter #RRGGBB.";
        Input.TextChanged += (_, _) =>
        {
            bool valid = Schemes.Valid(Input.Text);
            Sample = valid ? new SolidColorBrush((Color)ColorConverter.ConvertFromString(Input.Text)) : Brushes.IndianRed;
            chip.Background = valid ? Sample : Brushes.Transparent;
            chip.Child = valid ? null : new TextBlock { Text = "!", Foreground = Sample, HorizontalAlignment = HorizontalAlignment.Center };
        };
        button.Click += (_, _) => Choose(button, role);
        Children.Add(button);
        Children.Add(Input);
    }

    private void Choose(Button button, string role)
    {
        var panel = new StackPanel { Width = 265 };
        Theme.Surface(panel);
        var popup = new Popup
        {
            PlacementTarget = button,
            Placement = PlacementMode.Bottom,
            StaysOpen = false,
            Child = new Border { Padding = new Thickness(10), Child = panel, Background = Brushes.Transparent }
        };
        var surface = (Border)popup.Child;
        surface.SetResourceReference(BackgroundProperty, Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowBackgroundBrushKey);
        surface.SetResourceReference(Border.BorderBrushProperty, Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowBorderBrushKey);
        surface.BorderThickness = new Thickness(1);
        var title = new TextBlock { Text = role, FontWeight = FontWeights.SemiBold, Margin = new Thickness(4) };
        panel.Children.Add(title);
        var color = (Sample as SolidColorBrush)?.Color ?? Colors.Gray;
        var sliders = new Slider[3];
        var chip = new Border { Height = 22, Margin = new Thickness(4) };
        var hex = new TextBlock { Margin = new Thickness(4), FontFamily = new FontFamily("Consolas") };

        void Preview()
        {
            var rgb = Color.FromRgb((byte)sliders[0].Value, (byte)sliders[1].Value, (byte)sliders[2].Value);
            chip.Background = new SolidColorBrush(rgb);
            hex.Text = $"#{rgb.R:X2}{rgb.G:X2}{rgb.B:X2}";
        }
        var palette = new UniformGrid { Columns = 8 };
        panel.Children.Add(palette);
        foreach (var value in new[] {
            "8096A8", "48A868", "D39028", "E7BB83", "91C9BA", "D4C2E9", "B0B8C4", "FFFFFF",
            "E38F8F", "F0AA94", "FFD166", "89D185", "72C7DA", "A7BFFA", "D6A5E8", "DFABCC",
            "913642", "884C13", "795E10", "176957", "1B627D", "395483", "614285", "202020" })
        {
            var shade = (Color)ColorConverter.ConvertFromString("#" + value);
            var swatch = new Button
            {
                Content = new Border { Width = 19, Height = 15, Background = new SolidColorBrush(shade) },
                ToolTip = "#" + value,
                Padding = new Thickness(1)
            };
            Theme.Style(swatch);
            swatch.MinWidth = 0;
            swatch.Width = 27;
            swatch.Padding = new Thickness(0);
            AutomationProperties.SetName(swatch, "#" + value);
            swatch.Click += (_, _) =>
            {
                sliders[0].Value = shade.R;
                sliders[1].Value = shade.G;
                sliders[2].Value = shade.B;
            };
            palette.Children.Add(swatch);
        }
        string[] channels = { "Red", "Green", "Blue" };
        byte[] initial = { color.R, color.G, color.B };
        for (int i = 0; i < 3; i++)
        {
            var row = new DockPanel { Margin = new Thickness(4) };
            row.Children.Add(new TextBlock { Text = channels[i], Width = 50 });
            var slider = new Slider { Minimum = 0, Maximum = 255, IsSnapToTickEnabled = true, TickFrequency = 1, Value = initial[i] };
            AutomationProperties.SetName(slider, channels[i]);
            slider.ValueChanged += (_, _) => Preview();
            sliders[i] = slider;
            row.Children.Add(slider);
            panel.Children.Add(row);
        }
        var footer = new DockPanel();
        var use = new Button { Content = "Use color" };
        Theme.Style(use);
        DockPanel.SetDock(use, Dock.Right);
        use.Click += (_, _) =>
        {
            Input.Text = hex.Text;
            popup.IsOpen = false;
        };
        footer.Children.Add(use);
        footer.Children.Add(hex);
        footer.Children.Add(chip);
        panel.Children.Add(footer);
        Preview();
        panel.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            popup.IsOpen = false;
        };
        popup.Opened += (_, _) => sliders[0].Focus();
        popup.IsOpen = true;
    }
}
