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
