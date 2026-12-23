using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using EnvDTE;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.Win32;

namespace Erlang.Net.VisualStudio;

internal sealed class ErlangMargin : IWpfTextViewMargin
{
    internal const string Name = "Erlang.Net";
    private readonly WrapPanel bar = new() { Orientation = Orientation.Horizontal };
    private readonly IWpfTextView view;
    private readonly ITextDocument document;
    private readonly IServiceProvider services;
    private readonly ComboBox symbols = new() { MinWidth = 160, ToolTip = "Erlang functions" };
    private string project;
    private readonly ValueHints hints;
    private readonly Schemes schemes;

    internal ErlangMargin(
        IWpfTextView view,
        ITextDocument document,
        IServiceProvider services,
        ErlangMarginProvider provider
    )
    {
        Theme.Surface(bar);
        Theme.Style(symbols);
        schemes = new Schemes(view, provider);
        this.view = view;
        this.document = document;
        this.services = services;
        bar.Children.Add(new TextBlock
        {
            Text = Name,
            Margin = new Thickness(
                6,
                3,
                6,
                3
            )
        });
        bar.Children.Add(symbols);
        symbols.DropDownOpened += Refresh;
        symbols.SelectionChanged += Navigate;
        hints = new ValueHints(
            view,
            document,
            services,
            symbols
        );
        Button("Colors and values…", (_, _) => hints.Settings());
        Button("Observer", (_, _) => ErlangDebugPackage.ShowProcesses(services, true));
        Button("Processes", (_, _) => ErlangDebugPackage.ShowProcesses(services));
        Button("Project…", (_, _) => Choose());
        Button("Debug CLR", (_, _) => Launch("Clr"));
        Button("Debug BEAM", (_, _) => Launch("Beam"));
    }

    public FrameworkElement VisualElement => bar;
    public double MarginSize => bar.ActualHeight;
    public bool Enabled => true;

    public ITextViewMargin GetTextViewMargin(string name) => name == Name ? this : null;

    private void Button(string label, RoutedEventHandler click)
    {
        var button = new Button
        {
            Content = label,
            Padding = new Thickness(
                6,
                1,
                6,
                1
            )
        };
        Theme.Style(button);
        button.Click += click;
        bar.Children.Add(button);
    }

    private void Refresh(object sender, EventArgs args)
    {
        symbols.Items.Clear();
        foreach (var line in view.TextSnapshot.Lines)
        {
            var match = Regex.Match(line.GetText(), @"^([a-z][\w@]*|'[^']+')\s*\(");
            if (match.Success)
                symbols.Items.Add(new ComboBoxItem { Content = $"{match.Groups[1].Value}   {line.LineNumber + 1}", Tag = line.Start });
        }
    }

    private void Navigate(object sender, SelectionChangedEventArgs args)
    {
        if (symbols.SelectedItem is ComboBoxItem { Tag: SnapshotPoint point })
        {
            view.Caret.MoveTo(point.TranslateTo(view.TextSnapshot, PointTrackingMode.Positive));
            view.Caret.EnsureVisible();
            view.VisualElement.Focus();
        }
    }

    private void Choose()
    {
        var picker = new OpenFileDialog { Filter = "Erlang project|*.erlproj", InitialDirectory = Path.GetDirectoryName(document.FilePath) };
        if (picker.ShowDialog() == true)
            project = picker.FileName;
    }

    private async void Launch(string backend)
    {
        bar.IsEnabled = false;
        try
        {
            project ??= LaunchProfile.FindProject(document.FilePath);
            if (project == null)
                Choose();
            if (project == null)
                return;
            var dte = (DTE)services.GetService(typeof(DTE));
            if (document.IsDirty)
                document.Save();
            string profile = await LaunchProfile.Build(project, backend);
            hints.Start();
            dte.ExecuteCommand("DebugAdapterHost.Launch", $"/LaunchJson:\"{profile}\" /EngineGuid:2833D225-C477-4388-9353-544D168F6030");
        }
        catch (Exception error)
        {
            MessageBox.Show(
                error.Message,
                Name,
                MessageBoxButton.OK,
                MessageBoxImage.Error
            );
        }
        finally
        {
            bar.IsEnabled = true;
        }
    }

    public void Dispose()
    {
        schemes.Dispose();
        hints.Dispose();
        symbols.DropDownOpened -= Refresh;
        symbols.SelectionChanged -= Navigate;
    }
}
