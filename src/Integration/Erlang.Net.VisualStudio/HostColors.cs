using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Erlang.Net.Editing;
using Microsoft.VisualStudio.LanguageServices;

namespace Erlang.Net.VisualStudio;

[Export(typeof(IHostColors))]
internal sealed class HostColors : IHostColors
{
    [Import]
    internal VisualStudioWorkspace Workspace { get; set; }

    public async Task<Hint[]> CompleteAsync(string file, MixedInput input, CancellationToken cancellation)
    {
        string text = input.Masked();
        var document = Find(file, text, cancellation);
        if (document == null) return Array.Empty<Hint>();
        var projection = document.WithText(SourceText.From(text));
        var model = await projection.GetSemanticModelAsync(cancellation).ConfigureAwait(false);
        if (model == null) return Array.Empty<Hint>();

        if (input.Hover && input.Cursor < 0)
            return MixedSymbols.Hover(model, input.Position, cancellation);
        var symbols = MixedSymbols.Query(
            model,
            input.Position,
            input.Body,
            input.Cursor,
            cancellation
        ).ToArray();
        if (input.Cursor >= 0) return symbols;

        return await HostProjection.CompleteAsync(
            projection,
            input.Position,
            symbols,
            cancellation
        ).ConfigureAwait(false);
    }

    public async Task<List<HostToken>> ReadAsync(string file, string text, CancellationToken cancellation)
    {
        var document = Find(file, text, cancellation);
        if (document == null) return new List<HostToken>();

        return await HostProjection.ClassifyAsync(document, text, cancellation).ConfigureAwait(false);
    }

    private Document Find(string file, string text, CancellationToken cancellation)
    {
        var solution = Workspace.CurrentSolution;
        var projects = solution.Projects.Where(p => p.Language == LanguageNames.CSharp);
        var directory = Path.GetDirectoryName(file);
        var project = projects.FirstOrDefault(p => p.FilePath != null &&
            string.Equals(Path.GetDirectoryName(p.FilePath), directory, StringComparison.OrdinalIgnoreCase));

        bool Matches(Document d) => string.Equals(d.FilePath, file, StringComparison.OrdinalIgnoreCase);
        var document = project?.Documents.FirstOrDefault(Matches);
        if (document == null && project == null)
        {
            foreach (var candidate in projects)
            {
                cancellation.ThrowIfCancellationRequested();
                document = candidate.Documents.FirstOrDefault(Matches);
                if (document != null) break;
            }
        }
        // MSBuild can replace the original source with its generated counterpart.
        if (document == null && project != null)
            document = project.AddDocument(Path.GetFileName(file), text, filePath: file);

        return document;
    }
}
