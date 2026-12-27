using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.ComponentModel.Composition;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Erlang.Net.Editing;
using Microsoft.VisualStudio.Language.Intellisense;
using Microsoft.VisualStudio.Language.Intellisense.AsyncCompletion;
using Microsoft.VisualStudio.Language.Intellisense.AsyncCompletion.Data;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Utilities;
using CompletionItem = Microsoft.VisualStudio.Language.Intellisense.AsyncCompletion.Data.CompletionItem;

namespace Erlang.Net.VisualStudio;

internal sealed class MixedInput(
    ITextSnapshot snapshot,
    Span[] excluded,
    int position,
    string body,
    int cursor
)
{
    internal int Position { get; } = position;
    internal string Body { get; } = body;
    internal int Cursor { get; } = cursor;

    internal bool Hover { get; set; }

    internal string Masked() => HostProjection.Mask(snapshot.GetText(), excluded.Select(s => (s.Start, s.End)));
}

[Export(typeof(IAsyncCompletionSourceProvider))]
[Export(typeof(IAsyncQuickInfoSourceProvider))]
[ContentType("CSharp")]
[ContentType("ErlangMixed")]
[Name("Erlang.Net mixed IntelliSense")]
internal sealed class MixedCompletion : IAsyncCompletionSourceProvider, IAsyncQuickInfoSourceProvider
{
    [Import]
    internal Lazy<IHostColors> Host { get; set; }

    [Import]
    internal ITextDocumentFactoryService Documents { get; set; }

    public IAsyncCompletionSource GetOrCreate(ITextView view) => Create(view.TextBuffer);

    public IAsyncQuickInfoSource TryCreateQuickInfoSource(ITextBuffer buffer) => Create(buffer);

    private Source Create(ITextBuffer buffer)
    {
        string file = Documents.TryGetTextDocument(buffer, out var doc) ? doc.FilePath : null;

        return new Source(buffer, file, Host);
    }

    private sealed class Entry
    {
        public string Module { get; set; }
        public string Name { get; set; }
        public string[] Parameters { get; set; }
        public string Documentation { get; set; }
    }

    private static readonly Lazy<ILookup<string, Entry>> Catalog = new(() =>
    {
        string folder = Path.GetDirectoryName(typeof(MixedCompletion).Assembly.Location);
        string path = Path.Combine(folder, "server", "otp.api.json");
        var json = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };

        return json.Deserialize<Entry[]>(File.ReadAllText(path)).ToLookup(entry => entry.Module);
    });

    private static IEnumerable<Hint> Functions(string module)
    {
        if (module.Length == 0)
            return Catalog.Value.Select(g => new Hint(g.Key, "Module", "OTP module"));

        return Catalog.Value[module].GroupBy(entry => entry.Name).Select(g =>
            new Hint(
                g.Key,
                "Function",
                string.Join("\n", g.Select(e =>
                $"{module}:{e.Name}({string.Join(", ", e.Parameters)}) — {e.Documentation}"))
            ));
    }

    private sealed class Source(ITextBuffer buffer, string file, Lazy<IHostColors> host)
        : IAsyncCompletionSource, IAsyncQuickInfoSource
    {
        public void Dispose() { }

        private static bool Word(char c) => char.IsLetterOrDigit(c) || c == '_';

        private static SnapshotSpan Prefix(SnapshotPoint point)
        {
            int start = point.Position;
            while (start > 0 && Word(point.Snapshot[start - 1])) start--;

            return new SnapshotSpan(point.Snapshot, start, point.Position - start);
        }

        public CompletionStartData InitializeCompletion(CompletionTrigger trigger, SnapshotPoint location, CancellationToken token)
        {
            if (location.Snapshot.TextBuffer != buffer || InlineLanguage.Input(location.Snapshot, location.Position) == null)
                return CompletionStartData.DoesNotParticipateInCompletion;

            return new CompletionStartData(CompletionParticipation.ProvidesItems, Prefix(location));
        }

        private Task<Hint[]> Hints(SnapshotPoint point, CancellationToken token, bool hover = false) => Task.Run(
            async () =>
        {
            var input = InlineLanguage.Input(point.Snapshot, point.Position);
            if (input == null) return Array.Empty<Hint>();
            if (input.Cursor >= 0 && !MixedSymbols.NeedsModel(input.Body, input.Cursor))
                return MixedSymbols.Guest(input.Body, input.Cursor, Functions).ToArray();
            if (file == null) return Array.Empty<Hint>();
            input.Hover = hover;

            return await host.Value.CompleteAsync(file, input, token).ConfigureAwait(false);
        },
            token
        );

        public async Task<CompletionContext> GetCompletionContextAsync(
            IAsyncCompletionSession session,
            CompletionTrigger trigger,
            SnapshotPoint location,
            SnapshotSpan applicable,
            CancellationToken token
        )
        {
            var hints = await Hints(location, token).ConfigureAwait(false);
            var items = ImmutableArray.CreateBuilder<CompletionItem>();
            foreach (var hint in hints)
            {
                token.ThrowIfCancellationRequested();
                var item = new CompletionItem(hint.Name, this);
                item.Properties.AddProperty(typeof(Hint), hint);
                items.Add(item);
            }

            return new CompletionContext(items.ToImmutable());
        }

        public Task<object> GetDescriptionAsync(IAsyncCompletionSession session, CompletionItem item, CancellationToken token) =>
            Task.FromResult<object>(item.Properties.GetProperty<Hint>(typeof(Hint)).Detail);

        public async Task<QuickInfoItem> GetQuickInfoItemAsync(IAsyncQuickInfoSession session, CancellationToken cancellationToken)
        {
            var point = session.GetTriggerPoint(buffer.CurrentSnapshot);
            if (!point.HasValue) return null;
            var snapshot = point.Value.Snapshot;
            int end = point.Value.Position;
            while (end < snapshot.Length && Word(snapshot[end])) end++;
            var span = Prefix(new SnapshotPoint(snapshot, end));
            if (span.Length == 0) return null;
            var hints = await Hints(span.End, cancellationToken, true).ConfigureAwait(false);
            var hint = hints.FirstOrDefault(h => h.Name == span.GetText());

            return hint == null ? null : new QuickInfoItem(snapshot.CreateTrackingSpan(span.Span, SpanTrackingMode.EdgeExclusive), hint.Detail);
        }
    }
}
