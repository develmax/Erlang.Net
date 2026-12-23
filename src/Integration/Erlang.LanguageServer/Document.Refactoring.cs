using Erlang.Compiler;

namespace Erlang.LanguageServer;

internal sealed partial class Document
{
    public object? Lookup(
        Workspace workspace,
        string method,
        int offset,
        string? replacement,
        bool include
    )
    {
        int index = TokenAt(offset);
        if (index < 0 || Inactive.Contains(Tokens[index].Start)) return null;
        var token = Tokens[index];
        bool rename = method is "textDocument/rename" or "textDocument/prepareRename";
        bool hover = method == "textDocument/hover";
        bool definition = method == "textDocument/definition";
        var range = Range(token.Start, token.End);

        object Info(string value) => new { contents = new { kind = "plaintext", value }, range };

        object Location(Document doc, int start, int end) => new { uri = new Uri(doc.FilePath).AbsoluteUri, range = doc.Range(start, end) };
        var edits = new Dictionary<string, List<object>>();

        void Edit(Document document, int start, int end)
        {
            var uri = new Uri(document.FilePath).AbsoluteUri;
            if (!edits.TryGetValue(uri, out var changes)) edits[uri] = changes = [];
            changes.Add(new { range = document.Range(start, end), newText = replacement });
        }
        if (replacement != null)
        {
            var parsed = Lexer.Scan(replacement);
            if (parsed.Count != 2 || parsed[0].Start != 0 || parsed[0].End != replacement.Length ||
                parsed[0].Kind != token.Kind || replacement == "_") throw new ArgumentException("Invalid Erlang identifier.");
        }
        if (DeclarationKey(index) is { } key)
        {
            if (rename || !Declarations.TryGetValue(key, out var declaration)) return null;
            if (hover) return Info(declaration.Detail);
            if (!definition)
                return workspace.Documents().Where(d => d.Declarations.GetValueOrDefault(key)?.Path == declaration.Path)
                    .SelectMany(d => d.Tokens.Select((t, i) => (t, i)).Where(pair => d.DeclarationKey(pair.i) == key &&
                        !d.Inactive.Contains(pair.t.Start) && (include || d.FilePath != declaration.Path || pair.t.Start != declaration.Name.Start))
                        .Select(pair => Location(d, pair.t.Start, pair.t.End)));
            var header = workspace.Get(declaration.Path);

            return header == null ? null : new[] { Location(header, declaration.Name.Start, declaration.Name.End) };
        }

        if (token.Kind == "variable" && token.Text != "_")
        {
            var clause = Clause(offset);
            if (clause.Count == 0 || !clause.Contains(token) || !Symbols.Any(x => x.Definition && x.Start == clause[0].Start)) return null;
            var matches = Bindings(clause, token, rename);
            if (hover) return Info(variableTypes.TryGetValue(token.Start, out var inferred) ? $"{token.Text} :: {inferred}" : token.Text);
            if (!rename) return (definition ? matches.Take(1) : matches.Skip(include ? 0 : 1)).Select(t => Location(this, t.Start, t.End));
            if (clause.Any(t => t.Kind == "variable" && t.Text == replacement))
                throw new ArgumentException("The name already occurs in this clause.");
            if (unsafeVariables.Contains(token.Text)) throw new ArgumentException("Cannot rename an unsafe or unbound variable.");
            if (replacement != null) ValidateRename(workspace, matches.Select(t => (t.Start, t.End)), replacement);
            foreach (var t in matches) Edit(this, t.Start, t.End);
        }
        else
        {
            var item = Symbols.FirstOrDefault(x => x.Start == token.Start);
            if (item == null) return null;
            if (hover)
            {
                var otp = Catalog.For(item.Key.Module).FirstOrDefault(x => x.Key == item.Key);

                return Info($"{item.Key.Module}:{item.Key.Label}{DescribeTypes(item.Key)}" + (otp == null ? "" : $"\n{otp.Signature}\n{otp.Documentation}"));
            }
            var docs = workspace.References(item.Key).ToArray();
            if (definition)
            {
                foreach (var owner in docs)
                    if (owner.included.TryGetValue(item.Key, out var site) && workspace.Get(site.File) is { } header)
                    {
                        int at = header.SourceOffset(site.Location);

                        return new[] { Location(header, at, header.EndAt(at)) };
                    }
            }
            var hits = (from doc in docs
                        from symbol in doc.Symbols
                        where symbol.Key == item.Key
                        select (doc, symbol)).ToArray();
            if (!rename)
                return hits.Where(x => x.symbol.Definition ? include : !definition)
                    .Select(x => Location(x.doc, x.symbol.Start, x.symbol.End));
            if (workspace.BlocksRename(item.Key) || docs.Any(d => d.incomplete) || workspace.Unresolved || token.Kind != "atom" || hits.Where(x => x.symbol.Definition).Select(x => x.doc).Distinct().Count() != 1)
                throw new ArgumentException("Rename needs a unique workspace definition and a complete index.");
            if (replacement != null && (workspace.References(item.Key with { Name = replacement }).Any() ||
                Catalog.For("erlang").Any(e => e.Bif && e.Name == replacement && e.Parameters.Length == item.Key.Arity)))
                throw new ArgumentException("The target name and arity are already in use.");
            if (replacement != null)
                foreach (var group in hits.GroupBy(x => x.doc))
                    group.Key.ValidateRename(workspace, group.Select(x => (x.symbol.Start, x.symbol.End)), replacement);
            foreach (var (doc, symbol) in hits)
            {
                if (doc.Text[symbol.Start] == '\'') throw new ArgumentException("Quoted references require manual review.");
                Edit(doc, symbol.Start, symbol.End);
            }
        }
        if (method == "textDocument/prepareRename") return new { range, placeholder = token.Text };

        return new { changes = edits };
    }

    private IEnumerable<Occurrence> MissingExports()
    {
        var implemented = Symbols.Where(x => x.Definition).Select(x => x.Key).ToHashSet();

        return Symbols.Where(x => !x.Definition && Exports.Contains(x.Key) && !implemented.Contains(x.Key) && !definitions.Contains(x.Key)
            && x.Key.Arity is >= 0 and <= 255 && Text[x.Start] != '\'' &&
            Tokens.ElementAtOrDefault(TokenAt(x.Start) + 1)?.Text == "/").DistinctBy(x => x.Key);
    }

    public object[] Fixes(int start, int end)
    {
        var fixes = new List<object>();
        foreach (var action in suggestions.Where(a => a.Start <= end && a.End >= start))
        {
            var changes = new Dictionary<string, object[]> { [new Uri(FilePath).AbsoluteUri] = action.Changes };
            fixes.Add(new { title = action.Title, kind = "quickfix", edit = new { changes } });
        }
        if (incomplete) return [];
        foreach (var fn in Symbols.Where(x => x.Definition && x.Start <= end && x.End >= start && !Exports.Contains(x.Key)))
        {
            var changes = new Dictionary<string, object[]>();
            int at = Tokens.FirstOrDefault(t => t.Kind == "dot")?.End ?? 0;
            if (at == 0 || Tokens.ElementAtOrDefault(1)?.Text != "module" || Text[fn.Start] == '\'') continue;
            string newline = Text.Contains("\r\n") ? "\r\n" : "\n";
            changes[new Uri(FilePath).AbsoluteUri] = [new { range = Range(at, at), newText = $"{newline}-export([{fn.Key.Label}])." }];
            fixes.Add(new { title = $"Export {fn.Key.Label}", kind = "refactor.rewrite", edit = new { changes } });
        }
        if (MissingHeader || Text.Contains('?') || Text.Contains("-compile")) return fixes.ToArray();
        foreach (var symbol in MissingExports().Where(x => x.Start <= end && x.End >= start))
        {
            string newline = Text.Contains("\r\n") ? "\r\n" : "\n";
            string args = string.Join(", ", Enumerable.Range(1, symbol.Key.Arity).Select(i => $"_Arg{i}"));
            string newText = $"{newline}{symbol.Key.Name}({args}) ->{newline}    erlang:error(not_implemented).{newline}";
            var changes = new Dictionary<string, object[]>
            {
                [new Uri(FilePath).AbsoluteUri] = [new { range = Range(Text.Length, Text.Length), newText }]
            };
            fixes.Add(new { title = $"Create {symbol.Key.Label}", kind = "quickfix", edit = new { changes } });
        }

        return fixes.ToArray();
    }
}
