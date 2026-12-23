using System.ComponentModel.Composition;
using System.Windows.Media;
using Microsoft.VisualStudio.Text.Classification;
using Microsoft.VisualStudio.Utilities;
using Microsoft.VisualStudio.PlatformUI;

namespace Erlang.Net.VisualStudio;

[Export(typeof(EditorFormatDefinition))]
[ClassificationType(ClassificationTypeNames = "Erlang variable")]
[Name("Erlang variable")]
[UserVisible(true)]
[Order(After = Priority.High)]
internal sealed class VariableStyle : ClassificationFormatDefinition
{
    [Export(typeof(ClassificationTypeDefinition)), Name("Erlang variable")]
    internal static readonly ClassificationTypeDefinition Definition = null;

    public VariableStyle()
    {
        DisplayName = "Erlang variable";
        var background = VSColorTheme.GetThemedColor(EnvironmentColors.ToolWindowBackgroundColorKey);
        ForegroundColor = (Color)ColorConverter.ConvertFromString(background.R + background.G + background.B < 384
            ? "#D4C2E9" : "#614285");
    }
}
