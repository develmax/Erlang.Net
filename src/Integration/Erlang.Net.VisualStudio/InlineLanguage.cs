using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Erlang.Net.Editing;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Classification;
using Microsoft.VisualStudio.Utilities;

namespace Erlang.Net.VisualStudio;

internal interface IHostColors
{
    Task<Hint[]> CompleteAsync(string file, MixedInput input, CancellationToken cancellation);

    Task<List<HostToken>> ReadAsync(string file, string text, CancellationToken cancellation);
}

[Export(typeof(IClassifierProvider))]
[ContentType("CSharp")]
[ContentType("ErlangMixed")]
[Name("Erlang.Net inline")]
internal sealed class InlineLanguage : IClassifierProvider
{
    [Import]
    internal IClassificationTypeRegistryService Types { get; set; }

    [Import(AllowDefault = true)]
    internal Lazy<IHostColors> Colors { get; set; }

    [Import]
    internal ITextDocumentFactoryService Documents { get; set; }

    public IClassifier GetClassifier(ITextBuffer buffer) =>
        buffer.Properties.GetOrCreateSingletonProperty(() =>
        {
            string path = Documents != null && Documents.TryGetTextDocument(buffer, out var doc) ? doc.FilePath : null;

            return new Source(
                buffer,
                Types,
                Colors,
                path
            );
        });

    internal static bool HasBlock(ITextSnapshot snapshot) => Source.HasBlock(snapshot);

    internal static MixedInput Input(ITextSnapshot snapshot, int position)
    {
        if (snapshot.Length > 1024 * 1024) return null;
        var scanner = new Source(snapshot.TextBuffer, null);

        return scanner.Input(snapshot, position);
    }

    private sealed class Source : IClassifier
    {
        private static readonly Regex Host = Pattern(
            """"//[^\n]*|/\*[\s\S]*?\*/|'(?:\\.|[^'\\])*'|(?<attr>\[\s*(?:global::)?(?:Erlang\.)?Erlang(?:Attribute)?\s*\(\s*)?(?<literal>"""[\s\S]*?"""|@"(?:""|[^"])*"|"(?:\\.|[^"\\\r\n])*")|(?:\b(?:class|new|struct|record|namespace|is)\s+|\.)erl\b|(?<block>\berl\s*(?:\(\s*\w+\s*\)\s*)?\{)|\w+""""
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

        private readonly Lazy<IHostColors> colors;
        private readonly string file;
        private CancellationTokenSource pending;
        private readonly List<Span> excluded = new();
        private readonly List<ClassificationSpan> hostSpans = new();

        internal static bool HasBlock(ITextSnapshot snapshot)
        {
            if (snapshot.Length > 1024 * 1024) return false;
            string text = snapshot.GetText();
            if (!text.Contains("erl")) return false;
            try
            {
                foreach (Match token in Host.Matches(text))
                    if (token.Groups["block"].Success) return true;
            }
            catch (RegexMatchTimeoutException) { }

            return false;
        }

        internal Source(
            ITextBuffer buffer,
            IClassificationTypeRegistryService types,
            Lazy<IHostColors> colors = null,
            string file = null
        )
        {
            this.buffer = buffer;
            this.types = types;
            this.colors = colors;
            this.file = file;
        }

        public event EventHandler<ClassificationChangedEventArgs> ClassificationChanged;

        public void Dispose()
        {
            pending?.Cancel();
            pending?.Dispose();
            pending = null;
        }

        private async Task RefreshAsync(
            ITextSnapshot snapshot,
            string text,
            Dispatcher dispatcher,
            CancellationToken cancellation
        )
        {
            var holes = excluded.ToArray();
            try
            {
                await Task.Delay(80, cancellation).ConfigureAwait(false);
                var masked = HostProjection.Mask(text, holes.Select(h => (h.Start, h.End)));
                var tokens = await colors.Value.ReadAsync(file, masked, cancellation).ConfigureAwait(false);
                if (tokens.Count == 0 || cancellation.IsCancellationRequested) return;
                await dispatcher.InvokeAsync(() =>
                {
                    if (snapshot != cached || snapshot != buffer.CurrentSnapshot || cancellation.IsCancellationRequested) return;
                    hostSpans.Clear();
                    foreach (var token in tokens)
                    {
                        var span = new Span(token.Start, token.Length);
                        if (holes.Any(h => h.OverlapsWith(span))) continue;
                        var type = types.GetClassificationType(token.Kind);
                        if (type != null) hostSpans.Add(new ClassificationSpan(new SnapshotSpan(snapshot, span), type));
                    }
                    ClassificationChanged?.Invoke(this, new ClassificationChangedEventArgs(new SnapshotSpan(snapshot, 0, snapshot.Length)));
                });
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                System.Diagnostics.Trace.TraceWarning("Erlang.Net host classification failed: " + error);
            }
        }

        private void Add(int start, int length, string kind)
        {
            if (types == null) return;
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
            Dispose();
            hostSpans.Clear();
            excluded.Clear();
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
                        excluded.Add(Span.FromBounds(token.Index, cursor));
                    }
                    else if (token.Groups["attr"].Success)
                    {
                        var literal = token.Groups["literal"];
                        excluded.Add(Span.FromBounds(literal.Index, cursor));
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
                if (mixed && colors != null && file != null && System.Windows.Application.Current != null)
                {
                    pending = new CancellationTokenSource();
                    _ = RefreshAsync(
                        snapshot,
                        text,
                        System.Windows.Application.Current.Dispatcher,
                        pending.Token
                    );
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

            if (hostSpans.Count == 0) return spans.Where(item => item.Span.IntersectsWith(span)).ToList();

            return hostSpans.Concat(spans.Where(item => excluded.Any(h => h.OverlapsWith(item.Span.Span))))
                .Where(item => item.Span.IntersectsWith(span)).OrderBy(item => item.Span.Start.Position).ToList();
        }

        internal MixedInput Input(ITextSnapshot snapshot, int position)
        {
            Scan(snapshot);
            int index = blocks.FindIndex(b => b.Start <= position && position <= b.End);
            if (index < 0 && !snapshot.ContentType.IsOfType("ErlangMixed")) return null;
            if (index >= 0)
            {
                var block = blocks[index];
                string body = snapshot.GetText(block);
                int offset = position - block.Start;
                foreach (Match token in Guest.Matches(body))
                    if (token.Index < offset && offset <= token.Index + token.Length && token.Value[0] is '%' or '"' or '\'')
                        return null;

                return new MixedInput(
                    snapshot,
                    excluded.ToArray(),
                    excluded[index].Start,
                    body,
                    offset
                );
            }

            return new MixedInput(
                snapshot,
                excluded.ToArray(),
                position,
                "",
                -1
            );
        }
    }
}
