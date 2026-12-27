internal sealed class DirectOtpCode
{
    private readonly List<string> lines = [];
    private int depth;

    internal void Line(string text = "") => lines.Add(text.Length == 0 ? text : new string(' ', depth * 4) + text);

    internal void Separate()
    {
        if (lines.Count != 0 && lines[^1].Length != 0 && !lines[^1].EndsWith('{'))
            Line();
    }

    internal string JoinConditions(IReadOnlyList<string> values, string op, int offset = 1)
    {
        string joined = string.Join(" " + op + " ", values);
        if (joined.Length <= 110 && !joined.Contains('\n'))
            return joined;

        return string.Join("\n" + new string(' ', (depth + offset) * 4) + op + " ", values);
    }

    internal void Begin()
    {
        Line("{");
        depth++;
    }

    internal void End(string suffix = "")
    {
        depth--;
        Line("}" + suffix);
    }

    internal void Arguments(string prefix, IEnumerable<string> values, string suffix)
    {
        Line(prefix);
        depth++;
        string[] items = values.ToArray();
        for (int index = 0; index < items.Length; index++)
            Line(items[index] + (index < items.Length - 1 ? "," : ""));
        depth--;
        Line(suffix);
    }

    // Render a term expression at the indentation of its enclosing statement.
    // Break nested argument lists before passing them to the source layout gate.
    internal string Render(DirectOtpValue value, int offset = 0) => value.Format((depth + offset) * 4);

    public override string ToString()
    {
        if (depth != 0)
            throw new InvalidOperationException(DirectOtpDiagnostics.Failure);

        return string.Join('\n', lines) + "\n";
    }
}
