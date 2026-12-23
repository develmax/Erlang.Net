using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.VisualStudio.Shell;

namespace Erlang.Net.VisualStudio;

[Guid("985E4357-634B-47FB-8C7B-F74496B6AD59")]
public sealed class ProcessWindow : ToolWindowPane
{
    public ProcessWindow() : base(null)
    {
        Caption = "Erlang Processes";
        Content = new ProcessPanel();
    }
}

internal sealed class ProcessPanel : DockPanel
{
    internal static string Session;
    private readonly TextBox search = new() { MinWidth = 160, ToolTip = "Search PID, name, state or function" };
    private readonly ComboBox filter = new() { MinWidth = 110 };
    private readonly CheckBox hierarchy = new() { Content = "Supervisor tree", IsChecked = true, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly TextBlock status = new() { Margin = new Thickness(6), TextWrapping = TextWrapping.Wrap };
    private readonly TreeView tree = new();
    private readonly DispatcherTimer delay = new() { Interval = TimeSpan.FromMilliseconds(140) };
    private readonly Dictionary<string, List<Row>> groups = new();
    private Row[] snapshot = Array.Empty<Row>();
    private int generation, total;
    private string source;
    private DateTime sampled;
    private EnvDTE.DebuggerEvents events;
    private readonly DispatcherTimer stopping = new() { Interval = TimeSpan.FromMilliseconds(220) };

    private void Stopped(EnvDTE.dbgEventReason reason, ref EnvDTE.dbgExecutionAction action)
    {
        if (!IsVisible || Session == null) return;
        stopping.Stop();
        stopping.Start();
    }

    private void End(EnvDTE.dbgEventReason reason)
    {
        stopping.Stop();
        Session = null;
        Refresh();
    }

    public sealed class Row
    {
        public string pid { get; set; }
        public string parent { get; set; }
        public string name { get; set; }
        public string state { get; set; }
        public string warning { get; set; }
        public string location { get; set; }
        public int queue { get; set; }
    }

    public sealed class Packet
    {
        public Row[] rows { get; set; }
        public string[] messages { get; set; }
        public int total { get; set; }
    }

    internal ProcessPanel()
    {
        Theme.Surface(this);
        Theme.Surface(tree);
        tree.BorderThickness = new Thickness(0);
        var bar = new WrapPanel { Margin = new Thickness(3) };
        var heading = new TextBlock { Text = "Search", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4) };
        bar.Children.Add(heading);
        System.Windows.Automation.AutomationProperties.SetName(search, "Search processes");
        System.Windows.Automation.AutomationProperties.SetName(filter, "Filter processes");
        var refresh = new Button
        {
            Content = "Refresh",
            Padding = new Thickness(
                9,
                2,
                9,
                2
            )
        };
        foreach (var control in new Control[] { search, filter, refresh, hierarchy })
        {
            Theme.Style(control);
            bar.Children.Add(control);
        }
        SetDock(bar, Dock.Top);
        SetDock(status, Dock.Top);
        Children.Add(bar);
        Children.Add(status);
        Children.Add(tree);
        filter.ItemsSource = new[] { "All", "Queued", "Attention", "paused", "active", "receive", "suspended", "yielding", "starting" };
        filter.SelectedIndex = 0;
        delay.Tick += (_, _) =>
 {
     delay.Stop();
     Render();
 };
        search.TextChanged += (_, _) =>
 {
     delay.Stop();
     delay.Start();
 };
        filter.SelectionChanged += (_, _) => Render();
        hierarchy.Click += (_, _) => Render();
        refresh.Click += (_, _) => Refresh();
        status.Text = "Start Debug CLR or Debug BEAM and refresh to inspect processes.";
        stopping.Tick += (_, _) =>
 {
     stopping.Stop();
     if (IsVisible) Refresh();
 };
        Loaded += (_, _) =>
        {
            if (events != null) return;
            if (Package.GetGlobalService(typeof(EnvDTE.DTE)) is EnvDTE.DTE ide)
            {
                events = ide.Events.DebuggerEvents;
                events.OnEnterBreakMode += Stopped;
                events.OnEnterDesignMode += End;
            }
        };
        Unloaded += (_, _) =>
        {
            delay.Stop();
            stopping.Stop();
            if (events == null) return;
            events.OnEnterBreakMode -= Stopped;
            events.OnEnterDesignMode -= End;
            events = null;
        };
    }

    private static readonly System.Threading.SemaphoreSlim Connection = new(1, 1);

    internal static async Task<T> Query<T>(string session, string pid)
    {
        if (!await Connection.WaitAsync(1200).ConfigureAwait(false)) throw new TimeoutException();
        try
        {
            return await Request<T>(session, pid).ConfigureAwait(false);
        }
        finally
        {
            Connection.Release();
        }
    }

    private static async Task<T> Request<T>(string session, string pid)
    {
        using var pipe = new NamedPipeClientStream(
            ".",
            "ErlangNet-" + session,
            PipeDirection.InOut,
            PipeOptions.Asynchronous
        );
        await pipe.ConnectAsync(900).ConfigureAwait(false);
        using var timer = new System.Threading.Timer(
            _ => pipe.Dispose(),
            null,
            5000,
            -1
        );
        var bytes = Encoding.UTF8.GetBytes(pid + "\n");
        await pipe.WriteAsync(bytes, 0, bytes.Length).ConfigureAwait(false);

        async Task<byte[]> Read(int size)
        {
            if (size <= 0 || size > 16 * 1024 * 1024) throw new IOException();
            var data = new byte[size];
            int offset = 0;
            while (offset < size)
            {
                int count = await pipe.ReadAsync(data, offset, size - offset).ConfigureAwait(false);
                if (count == 0) throw new EndOfStreamException();
                offset += count;
            }

            return data;
        }
        int length = BitConverter.ToInt32(await Read(4).ConfigureAwait(false), 0);
        byte[] reply = await Read(length).ConfigureAwait(false);
        await pipe.WriteAsync(new byte[1], 0, 1).ConfigureAwait(false);

        return new JavaScriptSerializer { MaxJsonLength = 16777216 }.Deserialize<T>(Encoding.UTF8.GetString(reply));
    }

    internal async void Refresh()
    {
        stopping.Stop();
        int id = ++generation;
        source = Session;
        delay.Stop();
        tree.Items.Clear();
        groups.Clear();
        snapshot = Array.Empty<Row>();
        if (source == null)
        {
            status.Text = "Start Debug CLR or Debug BEAM to inspect processes.";

            return;
        }
        status.Text = "Reading processes…";
        try
        {
            var packet = await Query<Packet>(source, "");
            if (id != generation) return;
            if (Session != source)
            {
                status.Text = "Session changed. Refresh to retry.";

                return;
            }
            if (packet.rows == null)
            {
                status.Text = "Runtime busy. Refresh to retry.";

                return;
            }
            sampled = DateTime.Now;
            snapshot = packet.rows;
            total = packet.total;
            Render();
        }
        catch (Exception)
        {
            if (id == generation) status.Text = "Session unavailable. Start debugging and refresh.";
        }
    }

    private void Render()
    {
        tree.Items.Clear();
        groups.Clear();
        if (snapshot.Length == 0) return;
        string query = search.Text.Trim();
        string mode = filter.SelectedItem as string ?? "All";
        hierarchy.IsEnabled = mode == "All" && query.Length == 0;
        bool nested = hierarchy.IsEnabled && hierarchy.IsChecked == true;
        var lookup = snapshot.ToDictionary(row => row.pid);
        int count = 0;
        foreach (var row in snapshot)
        {
            if (mode switch
            {
                "Queued" => row.queue == 0,
                "Attention" => row.warning.Length == 0,
                "All" => false,
                _ => row.state != mode
            }) continue;
            if (query.Length != 0 && Label(row).IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
            string parent = "";
            if (nested && row.parent != null && lookup.ContainsKey(row.parent))
            {
                string at = row.parent;
                for (int i = 0; i < 64 && at != row.pid; i++)
                {
                    if (at == null || !lookup.TryGetValue(at, out var ancestor))
                    {
                        parent = row.parent;
                        break;
                    }
                    at = ancestor.parent;
                }
            }
            if (!groups.TryGetValue(parent, out var list)) groups[parent] = list = new List<Row>();
            list.Add(row);
            count++;
        }
        status.Text = $"{count} of {total} processes · {sampled:T}" +
            (total > snapshot.Length ? " · first 8192 sampled" : "") + (nested ? "" : " · list");
        Page(tree.Items, "", 0);
    }

    private static string Label(Row row) =>
        $"{row.name} {row.pid}   {row.state}   queue {row.queue}   {row.location}" +
        (row.warning.Length == 0 ? "" : "   ⚠ " + row.warning);

    private void Page(ItemCollection items, string parent, int start)
    {
        if (!groups.TryGetValue(parent, out var list)) return;
        foreach (var row in list.Skip(start).Take(100))
        {
            var header = new StackPanel { Orientation = Orientation.Horizontal };
            header.Children.Add(new TextBlock { Text = row.name.Length > 0 ? row.name : row.pid, FontWeight = FontWeights.SemiBold });
            header.Children.Add(new TextBlock { Text = $"   {row.state}   ·   queue {row.queue}", Opacity = 0.9 });
            if (row.warning.Length > 0)
                header.Children.Add(new TextBlock { Text = "   ⚠ " + row.warning });
            else if (row.location.Length != 0)
                header.Children.Add(new TextBlock { Text = "   " + row.location, Opacity = 0.8 });
            var node = new TreeViewItem
            {
                Header = header,
                ToolTip = $"{row.pid}   {row.location}\nParent {row.parent ?? "unknown"}"
            };
            System.Windows.Automation.AutomationProperties.SetName(node, Label(row));
            node.Items.Add("…");
            node.Expanded += (_, e) =>
            {
                if (e.OriginalSource != node || node.Tag != null) return;
                node.Tag = true;
                node.Items.Clear();
                var queue = new TreeViewItem { Header = "Mailbox · first 32 messages" };
                queue.Items.Add("Expand to read");
                queue.Expanded += (_, _) => Messages(queue, row.pid);
                node.Items.Add(queue);
                Page(node.Items, row.pid, 0);
            };
            items.Add(node);
        }
        if (start + 100 >= list.Count) return;
        var more = new Button { Content = "More processes…" };
        Theme.Style(more);
        more.Click += (_, _) =>
 {
     items.Remove(more);
     Page(items, parent, start + 100);
 };
        items.Add(more);
    }

    private async void Messages(TreeViewItem queue, string pid)
    {
        int id = generation;
        queue.Items.Clear();
        queue.Items.Add("Reading…");
        try
        {
            if (source != Session) throw new IOException();
            var packet = await Query<Packet>(source, pid);
            if (generation != id || source != Session) return;
            queue.Items.Clear();
            foreach (string message in packet.messages) queue.Items.Add(message);
            if (packet.messages.Length == 0) queue.Items.Add("Empty");
        }
        catch (Exception)
        {
            queue.Items.Clear();
            queue.Items.Add("Unavailable. Refresh to retry.");
        }
    }
}
