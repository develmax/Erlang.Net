using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Text.Classification;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.Win32;

namespace Erlang.Net.VisualStudio;

internal sealed class Schemes : IDisposable
{
    private static readonly string[] Roles = { "Erlang local function", "Erlang library function", "Erlang variable" };
    private static readonly Dictionary<string, string[]> Presets = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Harbor"] = new[] { "#E7BB83", "#91C9BA", "#D4C2E9", "#884C13", "#176957", "#614285" },
        ["Orchard"] = new[] { "#E4C88F", "#B1D69A", "#E7ADBC", "#855411", "#386423", "#923F59" },
        ["Dusk"] = new[] { "#F0AA94", "#98CBE0", "#C5C6A0", "#953F2B", "#1B627D", "#595D28" }
    };
    private static event Action Changed;
    private readonly IWpfTextView view;
    private readonly ErlangMarginProvider provider;

    internal Schemes(IWpfTextView view, ErlangMarginProvider provider)
    {
        this.view = view;
        this.provider = provider;
        VSColorTheme.ThemeChanged += ThemeChanged;
        Changed += Apply;
        Apply();
    }

    private void ThemeChanged(ThemeChangedEventArgs args) => Apply();

    private static bool Valid(string value) => value != null && Regex.IsMatch(value, "^#[0-9A-Fa-f]{6}$");

    private static Dictionary<string, string[]> Load(out string selected)
    {
        var result = new Dictionary<string, string[]>(Presets, StringComparer.OrdinalIgnoreCase);
        using var editor = Registry.CurrentUser.OpenSubKey(ValueHints.Key);
        using var custom = editor?.OpenSubKey("Schemes");
        if (custom != null)
        {
            foreach (var name in custom.GetValueNames())
                if (!result.ContainsKey(name) && custom.GetValue(name) is string[] colors && colors.Length == 6 && colors.All(Valid))
                    result.Add(name, colors);
        }
        selected = editor?.GetValue("Scheme") as string ?? "Harbor";
        if (!result.ContainsKey(selected)) selected = "Harbor";

        return result;
    }

    private void Apply()
    {
        view.VisualElement.Dispatcher.InvokeAsync(
            () =>
        {
            if (view.IsClosed) return;
            try
            {
                var colors = Load(out var name)[name];
                var background = VSColorTheme.GetThemedColor(EnvironmentColors.ToolWindowBackgroundColorKey);
                int offset = background.R + background.G + background.B < 384 ? 0 : 3;
                var map = provider.Formats.GetEditorFormatMap(view);
                var classes = provider.Classes.GetClassificationFormatMap(view);
                for (int i = 0; i < Roles.Length; i++)
                {
                    string key = classes.GetEditorFormatMapKey(provider.Types.GetClassificationType(Roles[i]));
                    var properties = map.GetProperties(key);
                    var color = SystemParameters.HighContrast ? SystemColors.WindowTextColor : (Color)ColorConverter.ConvertFromString(colors[offset + i]);
                    var brush = new SolidColorBrush(color);
                    brush.Freeze();
                    properties[EditorFormatDefinition.ForegroundColorId] = color;
                    properties[EditorFormatDefinition.ForegroundBrushId] = brush;
                    map.SetProperties(key, properties);
                }
            }
            catch (Exception) { /* A closing view may lose its classification map. */ }
        },
            System.Windows.Threading.DispatcherPriority.Background
        );
    }

    internal static Action<RegistryKey> Controls(StackPanel panel)
    {
        var schemes = Load(out string current);
        var picker = new ComboBox { ItemsSource = schemes.Keys.ToArray(), SelectedItem = current };
        var name = new TextBox { MaxLength = 48 };
        panel.Children.Add(new TextBlock { Text = "Code color scheme" });
        panel.Children.Add(picker);
        panel.Children.Add(new TextBlock { Text = "Save as · enter a new name to create a copy" });
        panel.Children.Add(name);
        var grid = new Grid();
        for (int i = 0; i < 3; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        for (int i = 0; i < 4; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        void Add(FrameworkElement element, int row, int column)
        {
            Grid.SetRow(element, row);
            Grid.SetColumn(element, column);
            grid.Children.Add(element);
        }
        var fields = new List<TextBox>();
        for (int i = 0; i < Roles.Length; i++)
            Add(new TextBlock { Text = Roles[i], VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4) }, i + 1, 0);
        foreach (int column in new[] { 1, 2 })
        {
            Add(new TextBlock { Text = column == 1 ? "Dark" : "Light", Margin = new Thickness(4) }, 0, column);
            for (int i = 0; i < Roles.Length; i++)
            {
                var input = new TextBox { MinWidth = 96, MaxLength = 7 };
                Theme.Style(input);
                input.TextChanged += (_, _) =>
                {
                    input.BorderThickness = new Thickness(
                        6,
                        1,
                        1,
                        1
                    );
                    input.BorderBrush = Valid(input.Text) ? new SolidColorBrush((Color)ColorConverter.ConvertFromString(input.Text)) : Brushes.IndianRed;
                };
                fields.Add(input);
                Add(input, i + 1, column);
            }
        }
        panel.Children.Add(grid);

        void Select()
        {
            name.Text = (string)picker.SelectedItem;
            for (int i = 0; i < fields.Count; i++) fields[i].Text = schemes[name.Text][i];
        }
        picker.SelectionChanged += (_, _) => Select();
        Select();

        return editor =>
        {
            string key = name.Text.Trim();
            string[] colors = fields.Select(x => x.Text).ToArray();
            if (key.Length == 0 || !colors.All(Valid)) throw new ArgumentException("Enter a name and six #RRGGBB colors.");
            if (Presets.TryGetValue(key, out var original))
            {
                if (!original.SequenceEqual(colors)) throw new ArgumentException("Use a new name to save changes to a preset.");
            }
            else
            {
                if (schemes.ContainsKey(key) && !string.Equals(key, (string)picker.SelectedItem, StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Select the existing scheme to edit it or choose a different name.");
                using var custom = editor.CreateSubKey("Schemes");
                custom.SetValue(key, colors);
            }
            editor.SetValue("Scheme", key);
            Changed?.Invoke();
        };
    }

    public void Dispose()
    {
        Changed -= Apply;
        VSColorTheme.ThemeChanged -= ThemeChanged;
    }
}
