using Erlang.Compiler;

namespace Erlang.LanguageServer;

internal sealed partial class Document
{
    public static readonly string[] Legend =
        ["namespace", "function", "variable", "macro", "struct", "keyword", "string", "number", "operator", "comment", "enumMember", "property"];

    public object Semantic(int first, int last)
    {
        int previousLine = 0, previousColumn = 0, cursor = 0;
        var data = new List<int>();
        var functions = Symbols.Select(x => x.Start).ToHashSet();
        var external = Symbols.Where(x => x.Key.Module != Module).Select(x => x.Start).ToHashSet();

        void Emit(int start, int end, int kind)
        {
            int line = lines.BinarySearch(start);
            if (line < 0) line = ~line - 1;
            while (start < end)
            {
                int next = line + 1 < lines.Count ? lines[line + 1] : Text.Length;
                int stop = Math.Min(end, next);
                while (stop > start && Text[stop - 1] is '\r' or '\n') stop--;
                if (line >= first && line <= last && stop > start)
                {
                    int column = start - lines[line];
                    data.AddRange([line - previousLine, line == previousLine ? column - previousColumn : column,
                        stop - start, kind, kind == 1 && external.Contains(start) ? 1 : 0]);
                    previousLine = line;
                    previousColumn = column;
                }
                start = next;
                line++;
            }
        }

        for (int i = 0; i < Tokens.Count; i++)
        {
            var t = Tokens[i];
            while (cursor < t.Start)
            {
                if (Text[cursor] != '%')
                {
                    cursor++;
                    continue;
                }
                int end = Text.IndexOf('\n', cursor);
                if (end < 0) end = Text.Length;
                Emit(cursor, end, 9);
                cursor = end;
            }
            cursor = t.End;
            var key = DeclarationKey(i);
            int kind = Inactive.Contains(t.Start) ? 9
                : key != null ? (key.StartsWith('?') ? 3 : 4)
                : functions.Contains(t.Start) ? 1
                : Tokens.ElementAtOrDefault(i + 1)?.Text == ":" && t.Kind == "atom" ? 0
                : t.Kind switch
                {
                    "variable" => 2,
                    "keyword" => 5,
                    "string" or "binary_string" => 6,
                    "integer" or "float" => 7,
                    "atom" or "quoted_atom" => i > 0 && Tokens[i - 1].Text == "." ? 11 : 10,
                    _ => 8
                };
            Emit(t.Start, t.End, kind);
        }

        return new { data };
    }

    private static int Nest(Token t) => t.Kind != "symbol" ? 0 : t.Text switch
    {
        "(" or "[" or "{" or "<<" => 1,
        ")" or "]" or "}" or ">>" => -1,
        _ => 0
    };

    private string[] Parameters(int index)
    {
        var args = new List<string>();
        if (index < 0 || index >= Tokens.Count || Tokens[index].Text != "(") return [];
        int start = Tokens[index].End, level = 0;
        for (int i = index + 1; i < Tokens.Count; i++)
        {
            var t = Tokens[i];
            if (t.Kind == "dot") break;
            if (level == 0 && t.Kind == "symbol" && t.Text is "," or ")")
            {
                string value = Text[start..t.Start].Trim();
                if (value.Length > 0) args.Add(value);
                if (t.Text == ")") return args.ToArray();
                start = t.End;
            }
            level += Nest(t);
        }

        return [];
    }

    private Catalog.Entry Describe(Occurrence symbol)
    {
        var args = Parameters(TokenAt(symbol.Start) + 1);
        if (args.Length != symbol.Key.Arity) args = Enumerable.Range(1, symbol.Key.Arity).Select(i => $"Arg{i}").ToArray();

        return new(
            Module,
            symbol.Key.Name,
            args,
            Path.GetFileName(FilePath),
            false
        );
    }

    private IEnumerable<Catalog.Entry> Candidates(Workspace workspace, string module)
    {
        bool local = module == Module;
        var project = local ? [this] : workspace.Modules(module).ToArray();
        foreach (var doc in project)
            foreach (var item in doc.Symbols.Where(x => x.Definition && (local || doc.Exports.Contains(x.Key))).DistinctBy(x => x.Key))
                yield return doc.Describe(item);
        if (project.Length == 0)
            foreach (var entry in Catalog.For(module)) yield return entry;
        if (!local) yield break;
        foreach (var item in Imports)
            foreach (var entry in Catalog.For(item.Value).Where(x => x.Name == item.Key.Name && x.Parameters.Length == item.Key.Arity))
                yield return entry;
        foreach (var entry in Catalog.For("erlang").Where(x => x.Bif)) yield return entry;
    }

    private static bool Identifier(char c) => char.IsLetterOrDigit(c) || c is '_' or '@';

    private int WordStart(int end)
    {
        while (end > 0 && Identifier(Text[end - 1])) end--;

        return end;
    }

    private string Owner(int start)
    {
        if (start == 0 || Text[start - 1] != ':') return Module;
        int index = WordStart(start - 1);
        if (index > 0 && Text[index - 1] == '?') index--;

        return Resolve(Text[index..(start - 1)]);
    }

    public object Complete(Workspace workspace, int offset)
    {
        int start = WordStart(offset);
        char prefix = start == 0 ? ' ' : Text[start - 1];
        if (prefix is '?' or '#')
            return Declarations.Where(x => x.Key[0] == prefix)
                .Select(x => new { label = x.Key[1..], kind = prefix == '?' ? 21 : 22, detail = x.Value.Detail });
        int separator = start;
        while (separator > 0 && char.IsWhiteSpace(Text[separator - 1])) separator--;
        if (separator > 0 && Text[separator - 1] is '{' or '.' or ',')
        {
            int end = separator - 1;
            if (Text[end] == ',') end = Text.LastIndexOf('{', end);
            if (end > 0)
            {
                int field = WordStart(end);
                if (field > 0 && Text[field - 1] == '#' && Declarations.TryGetValue(Text[(field - 1)..end], out var record))
                    return record.Fields.Select(label => new { label, kind = 5 });
            }
        }
        var result = new List<object>();
        string module = Owner(start);
        foreach (var x in Candidates(workspace, module).DistinctBy(x => x.Key))
            result.Add(new { label = x.Key.Label, kind = 3, insertText = x.Name, detail = x.Signature, documentation = x.Documentation });
        if (prefix != ':')
        {
            foreach (var name in Catalog.Modules.Concat(workspace.ModuleNames()).Distinct())
                result.Add(new { label = name, kind = 9 });
            foreach (var variable in Clause(offset).Where(t => t.Kind == "variable" && t.Start < start).DistinctBy(t => t.Text))
                result.Add(new { label = variable.Text, kind = 6 });
        }

        return result;
    }

    public object? Signature(Workspace workspace, int offset)
    {
        int level = 0, argument = 0;
        for (int i = Tokens.Count - 1; i > 0; i--)
        {
            var t = Tokens[i];
            if (t.Start >= offset) continue;
            if (t.Kind == "dot") break;
            if (t.Kind == "keyword" && t.Text == "end") level++;
            if (t.Kind == "keyword" && (t.Text is "case" or "if" or "try" or "begin" or "receive" ||
                t.Text == "fun" && Tokens.ElementAtOrDefault(i + 1)?.Text == "(")) level--;
            if (level == 0 && t.Kind == "symbol" && t.Text == ",") argument++;
            if (level == 0 && t.Kind == "symbol" && t.Text == "(")
            {
                var name = Tokens[i - 1];
                int active = argument;
                var signatures = Candidates(workspace, Owner(name.Start)).Where(x => x.Name == name.Text && x.Parameters.Length >= active + 1)
                    .Select(x => new
                    {
                        label = x.Signature,
                        documentation = x.Documentation,
                        parameters = x.Parameters.Select(label => new { label })
                    }).ToArray();

                return signatures.Length == 0 ? null : new { signatures, activeSignature = 0, activeParameter = active };
            }
            level -= Nest(t);
        }

        return null;
    }

    public List<Token> Clause(int offset)
    {
        var heads = Symbols.Where(x => x.Definition).Select(x => x.Start).Order().ToArray();
        int start = heads.LastOrDefault(x => x <= offset);
        int end = heads.FirstOrDefault(x => x > offset, Text.Length);

        return Tokens.Where(t => t.Start >= start && t.Start < end).TakeWhile(t => t.Kind != "dot").ToList();
    }
}
