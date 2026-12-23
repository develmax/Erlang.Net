using System.Text;
using System.Text.Json;
using Erlang.Compiler;

internal sealed class DebugSources
{
    private readonly List<object> points = [];

    internal string Manifest => JsonSerializer.Serialize(points);

    internal string Rewrite(string path, string output)
    {
        string module = Path.GetFileNameWithoutExtension(path);
        if (module == "erl_net_debug")
            throw new InvalidDataException("The debugger reserves module erl_net_debug.");
        string text = File.ReadAllText(path);
        var tokens = Lexer.Scan(text);
        var edited = new StringBuilder();
        int cursor = 0;
        int line = 1;
        int start = 0;
        for (int i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].Kind != "dot")
                continue;
            if (start + 1 < i && tokens[start].Kind is "atom" or "quoted_atom" && Symbol(start + 1) == "(")
                Instrument(start, i);
            start = i + 1;
        }
        edited.Append(text.AsSpan(cursor));
        string directory = Directory.CreateDirectory(Path.Combine(output, "debug-src")).FullName;
        string target = Path.Combine(directory, Path.GetFileName(path));
        File.WriteAllText(target, edited.ToString());

        return target;

        void Insert(int offset, string value)
        {
            var segment = text.AsSpan(cursor, offset - cursor);
            line += segment.Count('\n');
            edited.Append(segment).Append(value);
            cursor = offset;
        }

        void Instrument(int first, int end)
        {
            while (first < end)
            {
                int close = first + 2;
                int depth = 0;
                int arity = Symbol(close) == ")" ? 0 : 1;
                while (close < end && (depth != 0 || Symbol(close) != ")"))
                {
                    if (depth == 0 && Symbol(close) == ",")
                        arity++;
                    depth += Delta(close++);
                }
                int arrow = close + 1;
                while (arrow < end && Symbol(arrow) != "->")
                    arrow++;
                if (arrow >= end)
                    throw new InvalidDataException($"Cannot instrument clause in {path}.");
                var variables = new SortedSet<string>(StringComparer.Ordinal);
                Bind(first + 2, close, variables);
                string function = $"{tokens[first].Text}/{arity}";
                int position = arrow + 1;
                Insert(tokens[position].Start, "erl_net_debug:enter(), try ");
                int boundary = Sequence(
                    position,
                    end,
                    function,
                    variables
                );
                Insert(tokens[boundary].Start, " after erl_net_debug:leave() end");
                first = boundary + 1;
            }
        }

        // Stop before evaluation. A match only introduces bindings for following expressions.
        int Sequence(
            int position,
            int end,
            string function,
            SortedSet<string> variables
        )
        {
            while (position < end)
            {
                Insert(tokens[position].Start, "");
                int id = points.Count + 1;
                points.Add(new { Module = module, Function = function, Path = path, Line = line, Id = id, Names = variables.ToArray() });
                Insert(cursor, $"erl_net_debug:at('{module}',{id},{{{string.Join(",", variables)}}}), ");
                int boundary = position;
                int depth = 0;
                int match = -1;
                while (boundary < end)
                {
                    string symbol = Symbol(boundary);
                    if (depth == 0)
                    {
                        if (symbol is "," or ";" or "after")
                            break;
                        if (symbol == "=")
                            match = boundary;
                        if (symbol is "case" or "if" or "receive" or "begin")
                        {
                            boundary = Block(
                                boundary,
                                end,
                                function,
                                variables
                            );
                            continue;
                        }
                    }
                    depth += Delta(boundary++);
                }
                if (boundary == end || Symbol(boundary) != ",")
                    return boundary;
                if (match >= 0)
                    Bind(position, match, variables);
                position = boundary + 1;
            }
            throw new InvalidDataException($"Missing expression in {path}.");
        }

        int Block(
            int startIndex,
            int end,
            string function,
            SortedSet<string> outer
        )
        {
            string kind = Symbol(startIndex);
            int close = startIndex + 1;
            int first = close;
            int depth = 1;
            while (close < end)
            {
                if (kind == "case" && depth == 1 && Symbol(close) == "of")
                    first = close + 1;
                depth += Delta(close);
                if (depth == 0)
                    break;
                close++;
            }
            if (close >= end)
                throw new InvalidDataException($"Unterminated {kind} in {path}.");
            if (kind == "begin")
            {
                Sequence(
                    first,
                    close,
                    function,
                    new(outer, StringComparer.Ordinal)
                );

                return close + 1;
            }
            while (first < close)
            {
                int arrow = first;
                int patternEnd = first;
                depth = 0;
                while (arrow < close && (depth != 0 || Symbol(arrow) != "->"))
                {
                    if (Symbol(arrow) == "when")
                        patternEnd = arrow;
                    depth += Delta(arrow++);
                }
                if (arrow == close)
                    break;
                var visible = new SortedSet<string>(outer, StringComparer.Ordinal);
                if (kind != "if" && Symbol(first) != "after")
                    Bind(first, patternEnd > first ? patternEnd : arrow, visible);
                int last = Sequence(
                    arrow + 1,
                    close,
                    function,
                    visible
                );
                first = last < close && Symbol(last) == "after" ? last : last + 1;
            }

            return close + 1;
        }

        string Symbol(int index) => tokens[index].Kind is "symbol" or "keyword" ? tokens[index].Text : "";

        int Delta(int index) => Symbol(index) switch
        {
            "(" or "{" or "[" or "<<" or "begin" or "case" or "if" or "try" or "receive" or "maybe" => 1,
            "fun" when Symbol(index + 1) == "(" || Symbol(index + 2) == "(" => 1,
            ")" or "}" or "]" or ">>" or "end" => -1,
            _ => 0
        };

        void Bind(int from, int to, SortedSet<string> names)
        {
            for (int i = from; i < to; i++)
                if (tokens[i].Kind == "variable" && tokens[i].Text != "_" && tokens[i - 1].Text != "?")
                    names.Add(tokens[i].Text);
        }
    }
}
