using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Classification;
using Microsoft.VisualStudio.Utilities;

namespace Erlang.Net.VisualStudio;

// Reuse theme classifications configured in Tools > Options > Fonts and Colors.
[Export(typeof(IClassifierProvider))]
[ContentType("ErlangNet")]
internal sealed class ErlangColors : IClassifierProvider
{
    [Import]
    internal IClassificationTypeRegistryService Types { get; set; }

    private static readonly List<WeakReference<Classifier>> Live = new();

    internal static void Refresh()
    {
        lock (Live)
        {
            Live.RemoveAll(x => !x.TryGetTarget(out _));
            foreach (var weak in Live.ToArray())
                if (weak.TryGetTarget(out var instance)) instance.Refresh();
        }
    }

    public IClassifier GetClassifier(ITextBuffer buffer) => buffer.Properties.GetOrCreateSingletonProperty(() =>
    {
        var instance = new Classifier(buffer, Types);
        lock (Live)
        {
            Live.RemoveAll(x => !x.TryGetTarget(out _));
            Live.Add(new WeakReference<Classifier>(instance));
        }

        return instance;
    });

    private sealed class Classifier : IClassifier
    {
        private readonly ITextBuffer buffer;
        private readonly Dictionary<string, IClassificationType> types = new();
        private bool enabled = ValueHints.Enabled("Code colors");
        private static readonly Regex Tokens = new(
            @"%.*|""(?:[^""\\]|\\.)*""|'(?:[^'\\]|\\.)*'|[a-zA-Z_][\w@]*|[0-9]+(?:\.[0-9]+)?|[=+*/<>!:-]+",
            RegexOptions.CultureInvariant,
            TimeSpan.FromMilliseconds(8)
        );

        internal Classifier(ITextBuffer buffer, IClassificationTypeRegistryService registry)
        {
            this.buffer = buffer;
            foreach (string name in new[] { "Erlang local function", "Erlang library function", "Erlang variable", "keyword", "comment", "string", "number", "operator", "identifier", "symbol definition" })
                types[name] = registry.GetClassificationType(name);
        }

        public event EventHandler<ClassificationChangedEventArgs> ClassificationChanged;

        internal void Refresh()
        {
            enabled = ValueHints.Enabled("Code colors");
            var snapshot = buffer.CurrentSnapshot;
            ClassificationChanged?.Invoke(this, new ClassificationChangedEventArgs(new SnapshotSpan(snapshot, 0, snapshot.Length)));
        }

        public IList<ClassificationSpan> GetClassificationSpans(SnapshotSpan span)
        {
            var result = new List<ClassificationSpan>();
            if (!enabled || span.IsEmpty) return result;
            try
            {
                var source = span.Snapshot;
                int first = span.Start.GetContainingLine().LineNumber;
                int last = span.End.GetContainingLine().LineNumber;
                for (int i = first; i <= last && result.Count < 4096 && i - first < 512; i++)
                {
                    var line = source.GetLineFromLineNumber(i);
                    if (line.Length > 4096) continue;
                    var text = line.GetText();
                    foreach (Match token in Tokens.Matches(text))
                    {
                        var where = new SnapshotSpan(source, line.Start.Position + token.Index, token.Length);
                        if (!where.IntersectsWith(span)) continue;
                        var kind = token.Value switch
                        {
                            "case" or "of" or "end" or "if" or "fun" or "when" or "receive" or "after" or "begin" or
                            "try" or "catch" or "andalso" or "orelse" or "maybe" or "else" or "not" or "div" or "rem" => "keyword",
                            _ => token.Value[0] switch
                            {
                                '%' => "comment",
                                '"' or '\'' => "string",
                                >= '0' and <= '9' => "number",
                                >= 'a' and <= 'z' => "identifier",
                                >= 'A' and <= 'Z' or '_' => "Erlang variable",
                                _ => "operator"
                            }
                        };
                        if (kind == "identifier" || token.Value[0] == '\'')
                        {
                            int before = token.Index - 1, after = token.Index + token.Length;
                            while (before >= 0 && char.IsWhiteSpace(text[before])) before--;
                            while (after < text.Length && char.IsWhiteSpace(text[after])) after++;
                            if (after < text.Length && text[after] is '(' or '/' && (before < 0 || text[before] is not ('-' or '?')))
                                kind = before >= 0 && text[before] == ':' ? "Erlang library function" : "Erlang local function";
                        }
                        if (types[kind] != null) result.Add(new ClassificationSpan(where, types[kind]));
                    }
                }
            }
            catch (RegexMatchTimeoutException) { }

            return result;
        }
    }
}
