using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.Language.Intellisense;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Classification;
using Microsoft.VisualStudio.Utilities;

namespace Erlang.Net.VisualStudio;

[Export(typeof(IClassifierProvider))]
[Export(typeof(ICompletionSourceProvider))]
[ContentType("CSharp")]
[Name("Erlang.Net inline")]
internal sealed class InlineLanguage : IClassifierProvider, ICompletionSourceProvider
{
    [Import]
    internal IClassificationTypeRegistryService Types { get; set; }

    public IClassifier GetClassifier(ITextBuffer buffer) =>
        buffer.Properties.GetOrCreateSingletonProperty(() => new Source(buffer, Types));

    public ICompletionSource TryCreateCompletionSource(ITextBuffer buffer) => new Source(buffer, Types);

    private sealed class Source : IClassifier, ICompletionSource
    {
        private static readonly Regex Tokens = new(
            """//[^\n]*|/\*[\s\S]*?\*/|@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"|'(?:\\.|[^'\\])*'|\berl\s*(?:\(\s*\w+\s*\)\s*)?\{|[{}]|@?\w+""",
            RegexOptions.Compiled,
            TimeSpan.FromMilliseconds(100)
        );
        private static readonly string[] Keywords = "receive after case of when begin end fun if andalso orelse div rem".Split(' ');
        private readonly ITextBuffer buffer;
        private readonly IClassificationTypeRegistryService types;
        private ITextSnapshot cached;
        private readonly List<ClassificationSpan> spans = new();
        private readonly List<Span> blocks = new();

        internal Source(ITextBuffer buffer, IClassificationTypeRegistryService types)
        {
            this.buffer = buffer;
            this.types = types;
        }

        public event EventHandler<ClassificationChangedEventArgs> ClassificationChanged { add { } remove { } }

        public void Dispose() { }

        private void Scan(ITextSnapshot snapshot)
        {
            if (snapshot == cached) return;
            cached = snapshot;
            spans.Clear();
            blocks.Clear();
            if (snapshot.Length > 1024 * 1024) return;
            string text = snapshot.GetText();
            if (!text.Contains("erl")) return;
            int depth = 0;
            int start = 0;
            try
            {
                foreach (Match token in Tokens.Matches(text))
                {
                    string value = token.Value;
                    if (depth == 0)
                    {
                        if (!value.StartsWith("erl", StringComparison.Ordinal) || !value.EndsWith("{", StringComparison.Ordinal)) continue;
                        depth = 1;
                        start = token.Index + token.Length;
                    }
                    else if (value == "{") depth++;
                    else if (value == "}")
                    {
                        if (--depth == 0) blocks.Add(Span.FromBounds(start, token.Index));
                    }
                    else if (Keywords.Contains(value) || value[0] == '@' || char.IsUpper(value[0]))
                    {
                        string kind = Keywords.Contains(value) ? "keyword" : "Erlang variable";
                        var type = types.GetClassificationType(kind);
                        if (type != null)
                            spans.Add(new ClassificationSpan(new SnapshotSpan(snapshot, token.Index, token.Length), type));
                    }
                }
                if (depth > 0) blocks.Add(Span.FromBounds(start, text.Length));
            }
            catch (RegexMatchTimeoutException)
            {
                blocks.Clear();
                spans.Clear();
            }
        }

        public IList<ClassificationSpan> GetClassificationSpans(SnapshotSpan span)
        {
            Scan(span.Snapshot);

            return spans.Where(item => item.Span.IntersectsWith(span)).ToList();
        }

        public void AugmentCompletionSession(ICompletionSession session, IList<CompletionSet> sets)
        {
            var snapshot = buffer.CurrentSnapshot;
            var point = session.GetTriggerPoint(snapshot);
            if (!point.HasValue) return;
            Scan(snapshot);
            int end = point.Value.Position;
            if (!blocks.Any(span => span.Start <= end && span.End >= end)) return;
            int start = end;
            while (start > 0 && char.IsLetter(snapshot[start - 1])) start--;
            var applicable = snapshot.CreateTrackingSpan(start, end - start, SpanTrackingMode.EdgeInclusive);
            sets.Add(new CompletionSet(
                "Erlang.Net",
                "Erlang",
                applicable,
                Keywords.Select(k => new Completion(k)),
                null
            ));
        }
    }
}
