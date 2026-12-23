using Erlang.Compiler;

namespace Erlang.LanguageServer;

internal record Function(string Module, string Name, int Arity)
{
    public string Label => $"{Name}/{Arity}";
}

internal record Occurrence(
    Function Key,
    bool Definition,
    int Start,
    int End
);

internal sealed class Document
{
    private readonly List<int> lines = [0];
    public List<Occurrence> Symbols { get; } = [];
    public List<object> Diagnostics { get; } = [];
    public string Text { get; }
    public string Module { get; private set; }

    public Document(string path, string text, bool validate)
    {
        Text = text;
        Module = Path.GetFileNameWithoutExtension(path);
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n') lines.Add(i + 1);
        }

        try
        {
            var tokens = Lexer.Scan(text);
            Index(tokens);
            // Parsing unexpanded directives produces misleading errors.
            if (validate && path.EndsWith(".erl") && !text.Contains('?') &&
                !text.Contains("-include") && !text.Contains("-define") && !text.Contains("-if"))
            {
                new Parser(text).ParseModule();
            }
        }
        catch (CompileException error)
        {
            var start = Math.Clamp(error.Offset, 0, text.Length);
            Diagnostics.Add(new
            {
                range = Range(start, Math.Min(start + 1, text.Length)),
                severity = 1,
                code = error.Code,
                source = "Erlang.Net",
                message = error.Message
            });
        }
    }

    public int Offset(int line, int character) => Math.Min(lines[line] + character, Text.Length);

    private object Position(int offset)
    {
        int line = lines.BinarySearch(offset);
        if (line < 0) line = ~line - 1;

        return new { line, character = offset - lines[line] };
    }

    public object Range(int start, int end) => new { start = Position(start), end = Position(end) };

    private void Index(List<Token> tokens)
    {
        // Match parentheses once. Commas inside nested terms or blocks do not split arguments.
        var stack = new Stack<(int Start, int Commas)>();
        var formStart = true;
        var attribute = false;
        for (int i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (token.Kind == "dot")
            {
                formStart = true;
                stack.Clear();
                continue;
            }
            if (formStart)
            {
                attribute = token.Text == "-";
                if (attribute && i + 3 < tokens.Count && tokens[i + 1].Text == "module")
                    Module = tokens[i + 3].Text;
                formStart = false;
            }
            if (attribute || token.Kind is not ("symbol" or "keyword")) continue;
            switch (token.Text)
            {
                case "(":
                case "[":
                case "{":
                case "<<":
                case "case":
                case "try":
                case "if":
                case "begin":
                case "receive":
                case "maybe":
                case "fun" when tokens.ElementAtOrDefault(i + 1)?.Text == "(" ||
                    tokens.ElementAtOrDefault(i + 2)?.Text == "(":
                    stack.Push((i, 0));
                    break;
                case "," when stack.TryPop(out var frame):
                    stack.Push((frame.Start, frame.Commas + 1));
                    break;
                case ")":
                case "]":
                case "}":
                case ">>":
                case "end":
                    if (!stack.TryPop(out var group) || token.Text != ")" || group.Start == 0) break;
                    int n = group.Start - 1;
                    var name = tokens[n];
                    if (name.Kind is not ("atom" or "quoted_atom")) break;
                    bool remote = n >= 2 && tokens[n - 1].Text == ":";
                    if (remote && tokens[n - 2].Kind is not ("atom" or "quoted_atom")) break;
                    bool definition = stack.Count == 0 && (n == 0 || tokens[n - 1].Kind == "dot" || tokens[n - 1].Text == ";")
                        && tokens.ElementAtOrDefault(i + 1)?.Text is "->" or "when";
                    int arity = group.Start + 1 == i ? 0 : group.Commas + 1;
                    var key = new Function(remote ? tokens[n - 2].Text : Module, name.Text, arity);
                    Symbols.Add(new Occurrence(
                        key,
                        definition,
                        name.Start,
                        name.End
                    ));
                    break;
            }
        }
    }
}
