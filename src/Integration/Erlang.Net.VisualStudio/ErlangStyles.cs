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
