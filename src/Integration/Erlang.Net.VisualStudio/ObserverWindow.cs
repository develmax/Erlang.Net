using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.VisualStudio.Shell;

namespace Erlang.Net.VisualStudio;

[Guid("25F4BFAB-11B7-4414-B162-1759C076EB71")]
public sealed class ObserverWindow : ToolWindowPane
{
    public ObserverWindow() : base(null)
    {
        Caption = "Erlang Observer";
        Content = new ObserverPanel();
    }
}

internal sealed class ObserverPanel : DockPanel
{
    public sealed class Chart
    {
        public string title { get; set; }
        public string label { get; set; }
        public long[] values { get; set; }
    }

    public sealed class Report
    {
        public Chart[] charts { get; set; }
        public string[] alerts { get; set; }
        public string mailbox { get; set; }
        public string summary { get; set; }
        public string[] tables { get; set; }
    }

    private readonly CheckBox live = new() { Content = "Live · 2 s", VerticalContentAlignment = VerticalAlignment.Center };
    private readonly TextBlock status = new() { Margin = new Thickness(5), VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel body = new() { Margin = new Thickness(8) };
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool pending;
    private EnvDTE.DebuggerEvents events;

    internal ObserverPanel()
    {
        Theme.Surface(this);
        var bar = new WrapPanel { Margin = new Thickness(4) };
        var refresh = new Button
        {
            Content = "Sample",
            Padding = new Thickness(
                8,
                1,
                8,
                1
            )
        };
        Theme.Style(refresh);
        Theme.Style(live);
        bar.Children.Add(refresh);
        bar.Children.Add(live);
        bar.Children.Add(status);
        SetDock(bar, Dock.Top);
        Children.Add(bar);
        Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        refresh.Click += (_, _) => Refresh();
        live.Click += (_, _) =>
 {
     timer.Stop();
     if (live.IsChecked == true) Refresh();
 };
        timer.Tick += (_, _) => Refresh();
        IsVisibleChanged += (_, _) =>
 {
     if (IsVisible) Refresh(); else timer.Stop();
 };
        Loaded += (_, _) =>
        {
            if (events != null) return;
            if (Package.GetGlobalService(typeof(EnvDTE.DTE)) is EnvDTE.DTE ide)
            {
                events = ide.Events.DebuggerEvents;
                events.OnEnterDesignMode += End;
                events.OnEnterBreakMode += OnBreak;
                Microsoft.VisualStudio.PlatformUI.VSColorTheme.ThemeChanged += ThemeChanged;
            }
        };
        Unloaded += (_, _) =>
        {
            timer.Stop();
            if (events == null) return;
            events.OnEnterDesignMode -= End;
            events.OnEnterBreakMode -= OnBreak;
            Microsoft.VisualStudio.PlatformUI.VSColorTheme.ThemeChanged -= ThemeChanged;
            events = null;
        };
    }

    private void ThemeChanged(Microsoft.VisualStudio.PlatformUI.ThemeChangedEventArgs args)
    {
        Dispatcher.InvokeAsync(() =>
        {
            var pen = ChartBrush();
            foreach (var box in body.Children.OfType<Viewbox>())
            {
                if (box.Child is not Canvas plot) continue;
                foreach (var shape in plot.Children.OfType<Shape>())
                    if (shape is Ellipse) shape.Fill = pen;
                    else shape.Stroke = pen;
            }
        });
    }

    private void OnBreak(EnvDTE.dbgEventReason reason, ref EnvDTE.dbgExecutionAction action)
    {
        if (IsVisible && body.Children.Count == 0) Refresh();
    }

    private void End(EnvDTE.dbgEventReason reason)
    {
        timer.Stop();
        live.IsChecked = false;
        ProcessPanel.Session = null;
        body.Children.Clear();
        status.Text = "Session ended";
    }

    internal async void Refresh()
    {
        timer.Stop();
        if (pending) return;
        string source = ProcessPanel.Session;
        if (source == null)
        {
            body.Children.Clear();
            status.Text = "Start Debug CLR or Debug BEAM";

            return;
        }
        pending = true;
        try
        {
            var report = await ProcessPanel.Query<Report>(source, "@observer");
            if (!IsVisible || source != ProcessPanel.Session) return;
            if (report.charts == null)
            {
                status.Text = "Runtime busy · retry";

                return;
            }
            body.Children.Clear();
            status.Text = $"{DateTime.Now:T} · {report.charts[0].values.Length}/60";
            foreach (string alert in report.alerts) Add("⚠ " + alert, true);
            var pen = ChartBrush();
            foreach (var chart in report.charts)
            {
                var line = new DockPanel
                {
                    Margin = new Thickness(
                        0,
                        6,
                        0,
                        2
                    )
                };
                var label = new TextBlock { Text = chart.label, FontWeight = FontWeights.SemiBold };
                SetDock(label, Dock.Right);
                line.Children.Add(label);
                line.Children.Add(new TextBlock { Text = chart.title });
                body.Children.Add(line);
                double max = chart.title == "Busy schedulers" ? 100 : Math.Max(1, chart.values.Max());
                var plot = new Canvas { Width = 304, Height = 32 };
                var curve = new Polyline { Stroke = pen, StrokeThickness = 1.8 };
                double height = 0;
                for (int i = 0; i < chart.values.Length; i++)
                {
                    height = 29 - 26 * chart.values[i] / max;
                    curve.Points.Add(new Point(300 - (chart.values.Length - i - 1) * 5, height));
                }
                plot.Children.Add(curve);
                var marker = new Ellipse { Width = 5, Height = 5, Fill = pen };
                Canvas.SetLeft(marker, 297.5);
                Canvas.SetTop(marker, height - 2.5);
                plot.Children.Add(marker);
                body.Children.Add(new Viewbox { Child = plot, Stretch = Stretch.Fill, Height = 32 });
            }
            Add(report.mailbox, false);
            Add(report.summary, true);
            foreach (var table in report.tables) Add(table, false);
        }
        catch (Exception)
        {
            status.Text = "Session unavailable · retry";
            body.Children.Clear();
        }
        finally
        {
            pending = false;
            if (live.IsChecked == true && IsVisible && ProcessPanel.Session != null) timer.Start();
        }
    }

    private static Brush ChartBrush() => SystemParameters.HighContrast ? SystemColors.WindowTextBrush :
        new SolidColorBrush((Color)ColorConverter.ConvertFromString(IsDark() ? "#91C9BA" : "#176957"));

    private static bool IsDark()
    {
        var c = Microsoft.VisualStudio.PlatformUI.VSColorTheme.GetThemedColor(
            Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowBackgroundColorKey);

        return c.R + c.G + c.B < 384;
    }

    private void Add(string value, bool strong) => body.Children.Add(new TextBlock
    {
        Text = value,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(
            0,
            4,
            0,
            4
        ),
        FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal
    });
}
