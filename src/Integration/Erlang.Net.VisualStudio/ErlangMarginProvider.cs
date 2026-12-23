using System;
using System.ComponentModel.Composition;
using System.IO;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Classification;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Utilities;

namespace Erlang.Net.VisualStudio;

[Export(typeof(IWpfTextViewMarginProvider))]
[Name(ErlangMargin.Name)]
[ContentType("text")]
[TextViewRole(PredefinedTextViewRoles.Document)]
[MarginContainer(PredefinedMarginNames.Top)]
internal sealed class ErlangMarginProvider : IWpfTextViewMarginProvider
{
    [Import]
    internal ITextDocumentFactoryService Documents { get; set; }

    [Import]
    internal IEditorFormatMapService Formats { get; set; }

    [Import]
    internal IClassificationFormatMapService Classes { get; set; }

    [Import]
    internal IClassificationTypeRegistryService Types { get; set; }

    [Import(typeof(SVsServiceProvider))]
    internal IServiceProvider Services { get; set; }

    public IWpfTextViewMargin CreateMargin(IWpfTextViewHost host, IWpfTextViewMargin container)
    {
        if (!Documents.TryGetTextDocument(host.TextView.TextDataModel.DocumentBuffer, out var document))
            return null;
        string extension = Path.GetExtension(document.FilePath).ToLowerInvariant();
        if (extension is not (".erl" or ".hrl"))
            return null;

        return new ErlangMargin(
            host.TextView,
            document,
            Services,
            this
        );
    }
}
