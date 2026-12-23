using System.ComponentModel.Composition;
using System.Windows.Media;
using Microsoft.VisualStudio.Text.Classification;
using Microsoft.VisualStudio.Utilities;
using Microsoft.VisualStudio.PlatformUI;

namespace Erlang.Net.VisualStudio;

[Export(typeof(EditorFormatDefinition))]
[ClassificationType(ClassificationTypeNames = "Erlang local function")]
[Name("Erlang local function")]
[UserVisible(true)]
[Order(After = Priority.High)]
internal sealed class LocalStyle : ClassificationFormatDefinition
{
    [Export(typeof(ClassificationTypeDefinition)), Name("Erlang local function")]
    internal static readonly ClassificationTypeDefinition Definition = null;

    public LocalStyle()
    {
        DisplayName = "Erlang local function";
        var background = VSColorTheme.GetThemedColor(EnvironmentColors.ToolWindowBackgroundColorKey);
        ForegroundColor = (Color)ColorConverter.ConvertFromString(background.R + background.G + background.B < 384
            ? "#E7BB83" : "#884C13");
    }
}
