using System.ComponentModel.Composition;
using System.Windows.Media;
using Microsoft.VisualStudio.Text.Classification;
using Microsoft.VisualStudio.Utilities;
using Microsoft.VisualStudio.PlatformUI;

namespace Erlang.Net.VisualStudio;

[Export(typeof(EditorFormatDefinition))]
[ClassificationType(ClassificationTypeNames = "Erlang library function")]
[Name("Erlang library function")]
[UserVisible(true)]
[Order(After = Priority.High)]
internal sealed class LibraryStyle : ClassificationFormatDefinition
{
    [Export(typeof(ClassificationTypeDefinition)), Name("Erlang library function")]
    internal static readonly ClassificationTypeDefinition Definition = null;

    public LibraryStyle()
    {
        DisplayName = "Erlang library function";
        var background = VSColorTheme.GetThemedColor(EnvironmentColors.ToolWindowBackgroundColorKey);
        ForegroundColor = (Color)ColorConverter.ConvertFromString(background.R + background.G + background.B < 384
            ? "#91C9BA" : "#176957");
    }
}
