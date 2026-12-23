using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;

namespace Erlang.Net.VisualStudio;

internal static class Theme
{
    internal static void Surface(FrameworkElement element)
    {
        element.SetResourceReference(element is Panel ? Panel.BackgroundProperty : Control.BackgroundProperty,
            EnvironmentColors.ToolWindowBackgroundBrushKey);
        element.SetResourceReference(TextElement.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
        if (element is TreeView tree)
        {
            var style = new Style(typeof(TreeViewItem));
            style.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension(EnvironmentColors.ToolWindowTextBrushKey)));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(
                3,
                3,
                3,
                3
            )));
            tree.Resources[typeof(TreeViewItem)] = style;
        }
    }

    internal static void Style(Control control)
    {
        object key = control switch
        {
            Button => VsResourceKeys.ButtonStyleKey,
            ComboBox => VsResourceKeys.ComboBoxStyleKey,
            TextBox => VsResourceKeys.TextBoxStyleKey,
            CheckBox => VsResourceKeys.CheckBoxStyleKey,
            _ => null
        };
        if (key != null) control.SetResourceReference(FrameworkElement.StyleProperty, key);
        control.Margin = new Thickness(
            3,
            2,
            3,
            2
        );
        control.MinHeight = 23;
    }
}
