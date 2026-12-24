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
[ContentType("ErlangMixed")]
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
        private static readonly Regex Host = Pattern(
            """"//[^\n]*|/\*[\s\S]*?\*/|'(?:\\.|[^'\\])*'|(?<attr>\[\s*(?:global::)?(?:Erlang\.)?Erlang(?:Attribute)?\s*\(\s*)?(?<literal>"""[\s\S]*?"""|@"(?:""|[^"])*"|"(?:\\.|[^"\\\r\n])*")|(?<block>\berl\s*(?:\(\s*\w+\s*\)\s*)?\{)|\w+""""
        );
        private static readonly Regex Guest = Pattern(
            """%[^\r\n]*|"(?:\\.|[^"\\])*"|'(?:\\.|[^'\\])*'|\$\\?.|[{}]|@?\w+|[=+*/<>!:\-|]+"""
        );

        private static Regex Pattern(string expression) =>
            new(expression, RegexOptions.Compiled | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

        private static readonly string[] Keywords =
            "receive after case of when begin end fun if andalso orelse div rem not and or try catch throw true false".Split(' ');
        private static readonly string[] CSharp =
            "using namespace class struct record static public private internal sealed partial async await return new var int long string bool void decimal if else throw true false null is for foreach in".Split(' ');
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

        private void Add(int start, int length, string kind)
        {
            var type = types.GetClassificationType(kind);
            if (type != null && length != 0)
                spans.Add(new ClassificationSpan(new SnapshotSpan(cached, start, length), type));
        }

        private int Erlang(
            string text,
            int start,
            int limit,
            bool braces
        )
        {
            int depth = 1;
            for (var token = Guest.Match(text, start, limit - start); token.Success; token = token.NextMatch())
            {
                string value = token.Value;
                if (braces && value == "{") depth++;
                if (braces && value == "}" && --depth == 0)
                {
                    blocks.Add(Span.FromBounds(start, token.Index));

                    return token.Index + 1;
                }
                string kind = value[0] switch
                {
                    '%' => "comment",
                    '"' or '\'' or '$' => "string",
                    '@' or '_' => "Erlang variable",
                    '{' or '}' => "operator",
                    _ when Keywords.Contains(value) => "keyword",
                    _ when char.IsUpper(value[0]) => "Erlang variable",
                    _ when char.IsDigit(value[0]) => "number",
                    _ when char.IsLetter(value[0]) => "Erlang library function",
                    _ => "operator"
                };
                Add(token.Index, token.Length, kind);
            }
            blocks.Add(Span.FromBounds(start, limit));

            return limit;
        }

        private void Scan(ITextSnapshot snapshot)
        {
            if (snapshot == cached) return;
            cached = snapshot;
            spans.Clear();
            blocks.Clear();
            if (snapshot.Length > 1024 * 1024) return;
            string text = snapshot.GetText();
            bool mixed = snapshot.ContentType.IsOfType("ErlangMixed");
            if (!mixed && !text.Contains("erl") && !text.Contains("Erlang")) return;
            try
            {
                for (int cursor = 0; cursor < text.Length;)
                {
                    var token = Host.Match(text, cursor);
                    if (!token.Success) break;
                    cursor = token.Index + token.Length;
                    if (token.Groups["block"].Success)
                    {
                        Add(token.Index, 3, "keyword");
                        cursor = Erlang(
                            text,
                            cursor,
                            text.Length,
                            true
                        );
                    }
                    else if (token.Groups["attr"].Success)
                    {
                        var literal = token.Groups["literal"];
                        int quotes = literal.Value.StartsWith("\"\"\"", StringComparison.Ordinal) ? 3 : 1;
                        int start = literal.Index + quotes + (literal.Value[0] == '@' ? 1 : 0);
                        Erlang(
                            text,
                            start,
                            cursor - quotes,
                            false
                        );
                    }
                    else if (mixed)
                    {
                        string value = token.Value;
                        if (value[0] == '/') Add(token.Index, token.Length, "comment");
                        else if (value[0] is '"' or '@' or '\'') Add(token.Index, token.Length, "string");
                        else if (CSharp.Contains(value)) Add(token.Index, token.Length, "keyword");
                        else if (char.IsDigit(value[0])) Add(token.Index, token.Length, "number");
                        else if (char.IsUpper(value[0])) Add(token.Index, token.Length, "identifier");
                    }
                }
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
