using System.Text;
using Microsoft.CodeAnalysis.CSharp;
using Erlang.Compiler;

namespace Erlang.Hybrid;

internal sealed record Island(
    int Start,
    int End,
    int Body,
    string Text,
    Dictionary<string, int> Captures,
    string? Context,
    List<(string Name, int Start)> Uses
)
{
    // Roslyn owns host strings, disabled regions and comments. Inside a block only Erlang quoting applies.
    public static IEnumerable<Island> Scan(string source, CSharpParseOptions options)
    {
        int cursor = 0;
        while (cursor < source.Length)
        {
            var tokens = SyntaxFactory.ParseTokens(source[cursor..], options: options).ToArray();
            bool found = false;
            for (int i = 0; i + 1 < tokens.Length; i++)
            {
                if (tokens[i].Text != "erl" || i > 0 && tokens[i - 1].Text is "." or "new" or "class" or "struct" or "record" or "namespace" or "is")
                    continue;
                int j = i + 1;
                string? context = null;
                if (j + 3 < tokens.Length && tokens[j].Text == "(" && tokens[j + 2].Text == ")" &&
                    SyntaxFacts.IsValidIdentifier(tokens[j + 1].Text))
                {
                    context = tokens[j + 1].Text;
                    j += 3;
                }
                if (tokens[j].Text != "{")
                    continue;

                var island = Read(
                    source,
                    cursor + tokens[i].SpanStart,
                    cursor + tokens[j].Span.End,
                    context
                );
                yield return island;
                cursor = island.End;
                found = true;
                break;
            }
            if (!found)
                yield break;
        }
    }

    private static Island Read(
        string source,
        int start,
        int body,
        string? context
    )
    {
        int depth = 1;
        var uses = new List<(string, int)>();
        var locals = new HashSet<string>();
        var captures = new Dictionary<string, int>();
        var text = new StringBuilder();
        for (int i = body; i < source.Length; i++)
        {
            char c = source[i];
            if (c == '%')
            {
                while (i < source.Length && source[i] != '\n')
                    text.Append(source[i++]);
                text.Append('\n');
                continue;
            }
            if (c is '"' or '\'')
            {
                text.Append(c);
                while (++i < source.Length)
                {
                    text.Append(source[i]);
                    if (source[i] == c)
                        break;
                    if (source[i] == '\\' && i + 1 < source.Length)
                        text.Append(source[++i]);
                }
                continue;
            }
            if (c == '$' && i + 1 < source.Length)
            {
                text.Append(c).Append(source[++i]);
                if (source[i] == '\\' && i + 1 < source.Length)
                    text.Append(source[++i]);
                continue;
            }
            if (c == '_' && (i == body || !SyntaxFacts.IsIdentifierPartCharacter(source[i - 1])))
            {
                int end = i + 1;
                while (end < source.Length && SyntaxFacts.IsIdentifierPartCharacter(source[end]))
                    end++;
                locals.Add(source[(i + 1)..end]);
            }
            if (c == '{')
                depth++;
            if (c == '}' && --depth == 0)
            {
                foreach (var name in captures.Keys)
                    if (locals.Contains(name))
                        throw new CompileException("ERLI005", $"Rename _{name} to avoid a collision with @{name}.", captures[name]);

                return new Island(
                    start,
                    i + 1,
                    body,
                    text.ToString(),
                    captures,
                    context,
                    uses
                );
            }

            if (c == '@' && (i == body || !SyntaxFacts.IsIdentifierPartCharacter(source[i - 1])))
            {
                int first = i + 1;
                while (i + 1 < source.Length && SyntaxFacts.IsIdentifierPartCharacter(source[i + 1]))
                    i++;
                string name = source[first..(i + 1)];
                if (name.Length == 0 || !SyntaxFacts.IsIdentifierStartCharacter(name[0]))
                    throw new CompileException("ERLI001", "Expected a C# name after @.", first - 1);
                captures.TryAdd(name, first - 1);
                uses.Add((name, first - 1));
                text.Append('_').Append(name);
                continue;
            }
            if (context == null && c == '.' && i > body && i + 1 < source.Length &&
                SyntaxFacts.IsIdentifierPartCharacter(source[i - 1]) && SyntaxFacts.IsIdentifierStartCharacter(source[i + 1]))
                c = '@';
            text.Append(c);
        }
        throw new CompileException("ERLI001", "Unclosed erl block.", start);
    }
}
