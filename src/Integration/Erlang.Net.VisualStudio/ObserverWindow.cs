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
