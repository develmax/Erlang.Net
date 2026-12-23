using System;
using System.Collections.Generic;
using System.ComponentModel.Design;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.TextManager.Interop;

namespace Erlang.Net.VisualStudio;

[Guid("31F10427-B9D2-48DA-94CF-9C539AD92B92")]
[ProvideToolWindow(typeof(ProcessWindow))]
[ProvideToolWindow(typeof(ObserverWindow))]
public sealed class ErlangDebugPackage : Package
{
    internal static void ShowProcesses(IServiceProvider services, bool observer = false)
    {
        try
        {
            var shell = (Microsoft.VisualStudio.Shell.Interop.IVsShell)services.GetService(typeof(Microsoft.VisualStudio.Shell.Interop.SVsShell));
            var id = typeof(ErlangDebugPackage).GUID;
            Microsoft.VisualStudio.ErrorHandler.ThrowOnFailure(shell.LoadPackage(ref id, out var instance));
            var pane = ((ErlangDebugPackage)instance).FindToolWindow(observer ? typeof(ObserverWindow) : typeof(ProcessWindow), 0, true);
            var frame = (Microsoft.VisualStudio.Shell.Interop.IVsWindowFrame)pane.Frame;
            Microsoft.VisualStudio.ErrorHandler.ThrowOnFailure(frame.Show());
            if (pane.Content is ProcessPanel processes) processes.Refresh();
            if (pane.Content is ObserverPanel metrics) metrics.Refresh();
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(ex.Message, observer ? "Erlang Observer" : "Erlang Processes");
        }
    }

    protected override void Initialize()
    {
        base.Initialize();
        ((IServiceContainer)this).AddService(typeof(ErlangDebugLanguage), new ErlangDebugLanguage(), true);
    }
}

[Guid("8B57B19A-56AB-47A8-B694-F71B86131420"), ComVisible(true)]
public sealed class ErlangDebugLanguage : IVsLanguageInfo, IVsLanguageDebugInfo
{
    private const int Unsupported = unchecked((int)0x80004001);
    private static readonly Regex Variables = new(@"\b[A-Z_][\w@]*\b", RegexOptions.CultureInvariant);

    public int GetProximityExpressions(
        IVsTextBuffer buffer,
        int line,
        int column,
        int count,
        out IVsEnumBSTR result
    )
    {
        var names = new List<string>();
        if (buffer is IVsTextLines text)
        {
            for (int i = line; i >= Math.Max(0, line - 2) && names.Count < 32; i--)
            {
                if (text.GetLengthOfLine(i, out int length) != 0 || length > 4096 ||
                    text.GetLineText(
                        i,
                        0,
                        i,
                        length,
                        out var source
                    ) != 0 || source == null) continue;
                foreach (Match match in Variables.Matches(source.Split('%')[0]))
                {
                    if (match.Value != "_" && !names.Contains(match.Value)) names.Add(match.Value);
                    if (names.Count == 32) break;
                }
            }
        }
        result = new Expressions(names);

        return 0;
    }

    [ComVisible(true)]
    public sealed class Expressions : IVsEnumBSTR
    {
        private readonly List<string> values;
        private int position;

        internal Expressions(List<string> values, int index = 0)
        {
            this.values = values;
            position = index;
        }

        public int Next(uint count, string[] output, out uint fetched)
        {
            fetched = 0;
            while (fetched < count && fetched < output.Length && position < values.Count) output[fetched++] = values[position++];

            return fetched == count ? 0 : 1;
        }

        public int Skip(uint count)
        {
            int offset = (int)Math.Min(count, (uint)(values.Count - position));
            position += offset;

            return offset == count ? 0 : 1;
        }

        public int Reset()
        {
            position = 0;

            return 0;
        }

        public int Clone(out IVsEnumBSTR other)
        {
            other = new Expressions(values, position);

            return 0;
        }

        public int GetCount(out uint count)
        {
            count = (uint)values.Count;

            return 0;
        }
    }

    public int GetLanguageName(out string name)
    {
        name = "ErlangNet";

        return 0;
    }

    public int GetFileExtensions(out string extensions)
    {
        extensions = ".erl;.hrl";

        return 0;
    }

    public int GetColorizer(IVsTextLines lines, out IVsColorizer colorizer)
    {
        colorizer = null;

        return Unsupported;
    }

    public int GetCodeWindowManager(IVsCodeWindow window, out IVsCodeWindowManager manager)
    {
        manager = null;

        return Unsupported;
    }

    public int GetLanguageID(
        IVsTextBuffer buffer,
        int line,
        int col,
        out Guid id
    )
    {
        id = GetType().GUID;

        return 0;
    }

    public int IsMappedLocation(IVsTextBuffer buffer, int line, int col) => 1;

    public int ValidateBreakpointLocation(
        IVsTextBuffer buffer,
        int line,
        int col,
        TextSpan[] span
    ) => Unsupported;

    public int GetNameOfLocation(
        IVsTextBuffer buffer,
        int line,
        int col,
        out string name,
        out int offset
    )
    {
        name = null;
        offset = 0;

        return Unsupported;
    }

    public int GetLocationOfName(string name, out string file, TextSpan[] span)
    {
        file = null;

        return Unsupported;
    }

    public int ResolveName(string name, uint flags, out IVsEnumDebugName result)
    {
        result = null;

        return Unsupported;
    }
}
