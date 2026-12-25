using System.ComponentModel.Composition;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Utilities;

namespace Erlang.Net.VisualStudio;

// Only files containing raw Erlang expressions use the mixed editor. Ordinary C# keeps Roslyn services.
[Export(typeof(ITextViewCreationListener))]
[ContentType("CSharp")]
[TextViewRole(PredefinedTextViewRoles.Document)]
internal sealed class MixedView : ITextViewCreationListener
{
    [Export, Name("ErlangMixed"), BaseDefinition("code")]
    internal static readonly ContentTypeDefinition Mixed = null;

    [Import]
    internal IContentTypeRegistryService Registry { get; set; }

    public void TextViewCreated(ITextView textView)
    {
        var buffer = textView.TextBuffer;
        var snapshot = buffer.CurrentSnapshot;
        if (InlineLanguage.HasBlock(snapshot))
            buffer.ChangeContentType(Registry.GetContentType("ErlangMixed"), this);
    }
}
