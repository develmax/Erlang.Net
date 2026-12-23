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
