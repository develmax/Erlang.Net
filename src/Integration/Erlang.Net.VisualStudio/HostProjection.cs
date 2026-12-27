using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Classification;
using Microsoft.CodeAnalysis.Text;
using Microsoft.CodeAnalysis.Completion;
using Erlang.Net.Editing;

namespace Erlang.Net.VisualStudio;

internal readonly struct HostToken(int start, int length, string kind)
{
    internal int Start { get; } = start;
    internal int Length { get; } = length;
    internal string Kind { get; } = kind;
}

internal static class HostProjection
{
    internal static string Mask(string text, IEnumerable<(int Start, int End)> holes)
    {
        var chars = text.ToCharArray();
        foreach (var (start, end) in holes)
        {
            for (int i = start; i < end; i++)
                if (chars[i] != '\r' && chars[i] != '\n') chars[i] = ' ';
            // A literal keeps the surrounding expression parseable without shifting offsets.
            if (start < end && text[start] == 'e') chars[start] = '0';
        }

        return new string(chars);
    }

    internal static async Task<Hint[]> CompleteAsync(
        Document projection,
        int position,
        Hint[] symbols,
        CancellationToken cancellation
    )
    {
        var service = CompletionService.GetService(projection);
        if (service == null) return symbols;
        var result = await service.GetCompletionsAsync(projection, position, cancellationToken: cancellation).ConfigureAwait(false);
        if (result == null) return symbols;
        var named = symbols.ToDictionary(h => h.Name);

        // The VS adapter replaces one identifier. Exclude suggestions requiring other edits.
        return result.ItemsList.Where(i => i.DisplayText.Length > 0 && !i.IsComplexTextEdit)
            .GroupBy(i => i.DisplayText)
            .Select(g => named.TryGetValue(g.Key, out var hint)
                ? hint : new Hint(g.Key, "CSharp", g.First().InlineDescription ?? g.Key)).ToArray();
    }

    internal static async Task<List<HostToken>> ClassifyAsync(Document document, string text, CancellationToken cancellation)
    {
        var projection = document.WithText(SourceText.From(text));
        var colors = await Classifier.GetClassifiedSpansAsync(projection, new TextSpan(0, text.Length), cancellation).ConfigureAwait(false);

        return colors.Select(c => new HostToken(c.TextSpan.Start, c.TextSpan.Length, c.ClassificationType)).ToList();
    }
}
