using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using EnvDTE;
using Expression = EnvDTE.Expression;
using Microsoft.VisualStudio.Utilities;
using Window = System.Windows.Window;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.Win32;

namespace Erlang.Net.VisualStudio;

internal sealed class ValueHints : IDisposable
{
    [Export(typeof(AdornmentLayerDefinition))]
    [Name("Erlang.Net.Values")]
    [Order(After = PredefinedAdornmentLayers.Text)]
    [TextViewRole(PredefinedTextViewRoles.Document)]
    internal static readonly AdornmentLayerDefinition Layer = null;

    internal const string Key = @"Software\Erlang.Net\Editor";
    private static readonly string[] Labels = { "Current", "New", "Changed" };
    private static readonly string[] Defaults = { "#8096A8", "#48A868", "#D39028" };
    private readonly IWpfTextView view;
    private readonly FrameworkElement accessible;
    private readonly ITextDocument document;
    private readonly DispatcherTimer dismiss = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private readonly DispatcherTimer delay = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private readonly Dictionary<string, string> previous = new();
    private readonly List<(Expression Expression, string Name, string Value)> values = new();
    private readonly DTE dte;
    private DebuggerEvents events;
    private IAdornmentLayer layer;
    private string context, last;
    private int line = -1, attempts;
    private bool disposed;
    private Popup popup;
    private Brush[] palette;
    private bool highlight, tips, inline;
    private StackPanel preview;
    private static event Action Updated;

    internal ValueHints(
        IWpfTextView view,
        ITextDocument document,
        IServiceProvider services,
        FrameworkElement accessible
    )
    {
        this.view = view;
        this.accessible = accessible;
        this.document = document;
        delay.Tick += Read;
        dismiss.Tick += Dismiss;
        view.LayoutChanged += Layout;
        view.MouseHover += Hover;
        view.VisualElement.MouseMove += PointerMoved;
        Updated += Schedule;
        try
        {
            dte = (DTE)services.GetService(typeof(DTE));
            events = dte.Events.DebuggerEvents;
            events.OnEnterBreakMode += Break;
            events.OnEnterRunMode += Run;
            events.OnEnterDesignMode += End;
            events.OnContextChanged += Context;
            Schedule();
        }
        catch (Exception) { }
    }

    internal static bool Enabled(string name) => Registry.GetValue(@"HKEY_CURRENT_USER\" + Key, name, null) is int value
        ? value != 0 : name != "Inline values";

    private static string ColorText(int i) => Registry.GetValue(@"HKEY_CURRENT_USER\" + Key, Labels[i], Defaults[i]) as string ?? Defaults[i];

    private static Brush Paint(int i)
    {
        try
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(ColorText(i)));
        }
        catch (Exception)
        {
            return SystemColors.ControlTextBrush;
        }
    }

    internal void Settings()
    {
        var panel = new StackPanel { Margin = new Thickness(12) };
        var window = new Window
        {
            Title = "Erlang.Net editor",
            Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
            MaxHeight = SystemParameters.WorkArea.Height * 0.9,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            BorderThickness = new Thickness(1),
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        new System.Windows.Interop.WindowInteropHelper(window).Owner = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
        Theme.Surface(window);
        window.SetResourceReference(Control.BorderBrushProperty, Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowBorderBrushKey);
        var heading = new DockPanel
        {
            Margin = new Thickness(
                0,
                0,
                0,
                8
            )
        };
        var close = new Button { Content = "×", ToolTip = "Close", IsCancel = true, MinWidth = 26 };
        Theme.Style(close);
        AutomationProperties.SetName(close, "Close");
        DockPanel.SetDock(close, Dock.Right);
        heading.Children.Add(close);
        var caption = new TextBlock
        {
            Text = window.Title,
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = 15,
            FontWeight = FontWeights.SemiBold
        };
        caption.MouseLeftButtonDown += (_, _) => window.DragMove();
        heading.Children.Add(caption);
        panel.Children.Add(heading);
        Theme.Surface(panel);
        var saveScheme = Schemes.Controls(panel);
        var checks = new Dictionary<string, CheckBox>();
        foreach (var name in new[] { "Inline values", "Highlight changes", "DataTips", "Code colors" })
        {
            var box = new CheckBox { Content = name, IsChecked = Enabled(name), Margin = new Thickness(4) };
            panel.Children.Add(box);
            checks[name] = box;
        }
        panel.Children.Add(new TextBlock
        {
            Text = "Debugger values",
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(
                4,
                10,
                4,
                4
            ),
            ToolTip = "Colors for inline values and the root of the debugger DataTip. Examples use sample data."
        });
        string[] descriptions =
        {
            "The preview matches the previous stop. Also used for every value when Highlight changes is off.",
            "No previous preview is available for this variable in the same process, function and stack depth.",
            "The preview differs from the previous stop in the same context. For example, Count was 2 and is now 3."
        };
        string[] examples = { "Total = 42", "Next = 7", "Count = 3" };
        var inputs = new List<TextBox>();
        for (int i = 0; i < Labels.Length; i++)
        {
            string help = "Inline values and DataTips. " + descriptions[i];
            var row = new DockPanel { ToolTip = help, LastChildFill = true };
            row.Children.Add(new TextBlock { Text = Labels[i], Width = 86, Margin = new Thickness(4), VerticalAlignment = VerticalAlignment.Center });
            var field = new ColorField(Labels[i], help);
            inputs.Add(field.Input);
            row.Children.Add(field);
            var preview = new TextBlock
            {
                Text = examples[i],
                FontFamily = new FontFamily("Consolas"),
                Margin = new Thickness(
                    14,
                    0,
                    4,
                    0
                ),
                VerticalAlignment = VerticalAlignment.Center
            };
            field.Input.TextChanged += (_, _) => preview.Foreground = field.Sample;
            field.Input.Text = ColorText(i);
            row.Children.Add(preview);
            panel.Children.Add(row);
        }
        var apply = new Button { Content = "Apply", IsDefault = true, Margin = new Thickness(4) };
        apply.Click += (_, _) =>
        {
            try
            {
                if (inputs.Any(input => !Schemes.Valid(input.Text)))
                    throw new ArgumentException("Enter a color in #RRGGBB format or click a swatch.");
                using var key = Registry.CurrentUser.CreateSubKey(Key);
                saveScheme(key);
                foreach (var pair in checks) key.SetValue(pair.Key, pair.Value.IsChecked == true ? 1 : 0);
                for (int i = 0; i < inputs.Count; i++) key.SetValue(Labels[i], inputs[i].Text);
                window.Close();
                ErlangColors.Refresh();
                Updated?.Invoke();
            }
            catch (Exception error)
            {
                MessageBox.Show(window, error.Message);
            }
        };
        panel.Children.Add(apply);
        foreach (var control in panel.Children.OfType<Control>()) Theme.Style(control);
        window.ShowDialog();
    }

    internal void Start()
    {
        previous.Clear();
        last = null;
    }

    private void Break(dbgEventReason reason, ref dbgExecutionAction action) => Schedule();

    private void Context(
        Process process,
        Program program,
        Thread thread,
        StackFrame frame
    ) => Schedule();

    private void End(dbgEventReason reason)
    {
        Clear();
        Start();
    }

    private void Run(dbgEventReason reason)
    {
        if (values.Count > 0)
        {
            previous.Clear();
            foreach (var v in values) previous[v.Name] = v.Value;
            last = context;
        }
        else Start();
        Clear();
    }

    private void Dismiss(object sender, EventArgs args)
    {
        if (popup?.Child?.IsMouseOver == true) return;
        dismiss.Stop();
        if (popup != null) popup.IsOpen = false;
    }

    private void Clear()
    {
        dismiss.Stop();
        delay.Stop();
        AutomationProperties.SetHelpText(accessible, string.Empty);
        values.Clear();
        preview = null;
        line = -1;
        if (popup != null) popup.IsOpen = false;
        popup = null;
        if (!view.IsClosed) layer?.RemoveAllAdornments();
    }

    private void Schedule()
    {
        if (disposed) return;
        Clear();
        attempts = 0;
        delay.Start();
    }

    private void Read(object sender, EventArgs args)
    {
        delay.Stop();
        try
        {
            inline = Enabled("Inline values");
            tips = Enabled("DataTips");
            if (disposed || !view.VisualElement.IsVisible || document.IsDirty || !(inline || tips) ||
                dte?.Debugger.CurrentMode != dbgDebugMode.dbgBreakMode || !string.Equals(dte.ActiveDocument?.FullName,
                    document.FilePath, StringComparison.OrdinalIgnoreCase)) return;
            highlight = Enabled("Highlight changes");
            palette = new[] { Paint(0), Paint(1), Paint(2) };
            var debugger = dte.Debugger;
            var frame = debugger.CurrentStackFrame;
            var name = frame.FunctionName;
            if (!name.EndsWith("[CLR]", StringComparison.OrdinalIgnoreCase) && !name.EndsWith("[BEAM]", StringComparison.OrdinalIgnoreCase)) return;
            context = debugger.CurrentThread.ID + "/" + name + "/" + debugger.CurrentThread.StackFrames.Count;
            line = view.Caret.Position.BufferPosition.GetContainingLine().LineNumber;
            if (!inline) return;
            var locals = frame.Locals;
            int count = Math.Min(6, locals.Count);
            values.Clear();
            for (int i = 1; i <= count; i++)
            {
                var item = locals.Item(i);
                if (item.Name != "Autos" && item.Name != "OTP supervision" && !item.Name.StartsWith("Erlang ", StringComparison.Ordinal))
                    values.Add((item, item.Name, item.Value));
            }
            if (count == 0 && ++attempts < 3) delay.Start();
            Draw();
        }
        catch (Exception)
        {
            if (!disposed && ++attempts < 3) delay.Start();
        }
    }

    private void Layout(object sender, TextViewLayoutChangedEventArgs args)
    {
        if (line < 0) return;
        if (args.OldSnapshot != args.NewSnapshot) Clear();
        else Draw();
    }

    private void Draw()
    {
        try
        {
            if (!inline || view.IsClosed || line < 0 || values.Count == 0 || line >= view.TextSnapshot.LineCount) return;
            layer ??= view.GetAdornmentLayer("Erlang.Net.Values");
            layer.RemoveAllAdornments();
            AutomationProperties.SetHelpText(accessible, string.Empty);
            var source = view.TextSnapshot.GetLineFromLineNumber(line);
            var row = view.TextViewLines.GetTextViewLineContainingBufferPosition(source.End);
            if (row == null) return;
            var panel = preview ?? new StackPanel { Orientation = Orientation.Horizontal, Height = row.Height };
            var colors = palette;
            if (preview == null)
            {
                foreach (var item in values.Take(6))
                {
                    var old = last == context && previous.TryGetValue(item.Name, out var prior) ? prior : null;
                    int color = !highlight ? 0 : old == null ? 1 : old == item.Value ? 0 : 2;
                    string value = item.Value.Length > 55 ? item.Value.Substring(0, 54) + "…" : item.Value;
                    var text = new TextBlock
                    {
                        Text = item.Name + " = " + value,
                        Foreground = colors[color],
                        Margin = new Thickness(
                            10,
                            0,
                            0,
                            0
                        ),
                        FontSize = Math.Max(9, row.Height * 0.65)
                    };
                    if (tips)
                    {
                        text.ToolTip = item.Value + (color == 2 ? "\nPrevious preview: " + old : "") + "\nClick to inspect";
                        text.MouseLeftButtonDown += (_, e) =>
     {
         e.Handled = true;
         Inspect(text, item.Expression);
     };
                    }
                    panel.Children.Add(text);
                }
            }
            preview = panel;
            Canvas.SetLeft(panel, row.TextRight);
            Canvas.SetTop(panel, row.Top);
            if (layer.AddAdornment(
                AdornmentPositioningBehavior.TextRelative,
                source.Extent,
                null,
                panel,
                null
            ))
                AutomationProperties.SetHelpText(accessible, "Erlang inline: " + string.Join(", ", panel.Children.OfType<TextBlock>().Select(x => x.Text)));
        }
        catch (Exception) { }
    }

    private void PointerMoved(object sender, System.Windows.Input.MouseEventArgs args)
    {
        if (popup?.IsOpen == true && popup.StaysOpen && !dismiss.IsEnabled) dismiss.Start();
    }

    private void Hover(object sender, MouseHoverEventArgs args)
    {
        if (!tips || line < 0 || popup?.IsOpen == true) return;
        try
        {
            var snapshot = view.TextSnapshot;
            int first = args.Position, end = first;

            bool Word(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '@';
            while (first > 0 && end - first < 128 && Word(snapshot[first - 1])) first--;
            while (end < snapshot.Length && end - first < 128 && Word(snapshot[end])) end++;
            if (first == end) return;
            string name = snapshot.GetText(first, end - first);
            if (!char.IsUpper(name[0]) && name[0] != '_') return;
            var expression = values.FirstOrDefault(x => x.Name == name).Expression ??
                dte.Debugger.GetExpression(name, false, 200);
            if (expression?.IsValidValue != true) return;
            if (values.All(x => x.Name != name) && values.Count < 64)
                values.Add((expression, name, expression.Value));
            Inspect(view.VisualElement, expression);
        }
        catch (Exception) { }
    }

    private void Inspect(FrameworkElement target, Expression expression)
    {
        try
        {
            if (popup != null) popup.IsOpen = false;
            var tree = new TreeView { MinWidth = 260, MaxWidth = 640, MaxHeight = 320 };
            Theme.Surface(tree);
            var root = Node(expression, 0);
            var old = last == context && previous.TryGetValue(expression.Name, out var value) ? value : null;
            int color = !highlight ? 0 : old == null ? 1 : old == expression.Value ? 0 : 2;
            root.Foreground = palette[color];
            if (color == 2) root.ToolTip = "Previous preview: " + old;
            tree.Items.Add(root);
            tree.PreviewKeyDown += (_, e) =>
 {
     if (e.Key == System.Windows.Input.Key.Escape && popup != null) popup.IsOpen = false;
 };
            bool hover = target == view.VisualElement;
            dismiss.Stop();
            if (hover) tree.MouseLeave += (_, _) => dismiss.Start();
            popup = new Popup
            {
                PlacementTarget = target,
                Placement = hover ? PlacementMode.Mouse : PlacementMode.Bottom,
                StaysOpen = hover,
                Child = tree,
                IsOpen = true
            };
        }
        catch (Exception) { }
    }

    private TreeViewItem Node(Expression expression, int depth)
    {
        var node = new TreeViewItem { Header = expression.Name + " = " + expression.Value };
        if (depth >= 12) return node;
        node.Items.Add("Expand to inspect");
        node.Expanded += (_, e) =>
        {
            if (!ReferenceEquals(e.OriginalSource, node) || node.Tag != null || line < 0) return;
            node.Tag = true;
            node.Items.Clear();
            try
            {
                var items = expression.DataMembers;
                int count = items.Count;
                for (int i = 1; i <= Math.Min(32, count); i++) node.Items.Add(Node(items.Item(i), depth + 1));
                if (count > 32) node.Items.Add("More in Locals…");
            }
            catch (Exception)
            {
                node.Items.Add("Unavailable");
            }
        };

        return node;
    }

    public void Dispose()
    {
        disposed = true;
        Updated -= Schedule;
        delay.Tick -= Read;
        dismiss.Tick -= Dismiss;
        view.LayoutChanged -= Layout;
        view.MouseHover -= Hover;
        view.VisualElement.MouseMove -= PointerMoved;
        Clear();
        if (events == null) return;
        try
        {
            events.OnEnterBreakMode -= Break;
            events.OnEnterRunMode -= Run;
            events.OnEnterDesignMode -= End;
            events.OnContextChanged -= Context;
        }
        catch (Exception) { }
    }
}
