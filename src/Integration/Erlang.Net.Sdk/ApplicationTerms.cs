using System.Text.RegularExpressions;
using Erlang;
using Erlang.Compiler;

internal static class ApplicationTerms
{
    internal static InvalidDataException Invalid(string detail) => new("OTP application: " + detail);

    internal static string Name(string value)
    {
        if (!Regex.IsMatch(value, @"\A[a-z][a-zA-Z0-9_]*\z"))
            throw Invalid("invalid name " + value);

        return value;
    }

    internal static string Version(string value)
    {
        if (!Regex.IsMatch(value, @"\A[0-9a-zA-Z][0-9a-zA-Z._+-]*\z"))
            throw Invalid("invalid version " + value);

        return value;
    }

    internal static string AtomName(Term term) =>
        term is Atom atom ? atom.Name : throw Invalid("expected an atom");

    // Preserve original literal spellings, including maps, strings and binaries.
    // The compiler parser validates the complete form before any slicing.
    private static IEnumerable<string> Parts(string source)
    {
        int depth = 0;
        int start = -1;
        int end = 0;
        foreach (var token in Lexer.Scan(source))
        {
            bool symbol = token.Kind == "symbol";
            if (depth == 1 && symbol && token.Text is "," or "}" or "]")
            {
                if (start >= 0)
                    yield return source[start..end];
                start = -1;
                if (token.Text != ",")
                    yield break;
                continue;
            }
            if (depth > 0 && start < 0)
                start = token.Start;
            if (symbol && token.Text is "{" or "[" or "(" or "<<" or "#{")
                depth++;
            if (symbol && token.Text is "}" or "]" or ")" or ">>")
                depth--;
            end = token.End;
        }
    }

    private static IEnumerable<(string Key, Term Value, string Raw)> Pairs(Term list, string source)
    {
        var raw = Parts(source).ToArray();
        var terms = Cons.Items(list).ToArray();
        if (terms.Length != raw.Length)
            throw Invalid("expected a literal property list");
        for (int i = 0; i < terms.Length; i++)
        {
            if (terms[i] is not TupleTerm { Items: [Atom key, var value] })
                throw Invalid("expected an atom and value pair");
            yield return (key.Name, value, raw[i]);
        }
    }

    internal static Dictionary<string, (Term Value, string Raw)> Descriptor(string file, string name)
    {
        var properties = new Dictionary<string, (Term, string)>(StringComparer.Ordinal);
        if (file == "")
            return properties;
        string text = File.ReadAllText(file);
        if (new Parser(text).ParseLiteralTerm() is not TupleTerm { Items: [Atom { Name: "application" }, Atom id, var options] }
            || id.Name != name)
            throw Invalid("expected {application," + name + ",...} in " + file);
        foreach (var (key, value, raw) in Pairs(options, Parts(text).Last()))
            if (!properties.TryAdd(key, (value, raw)))
                throw Invalid("duplicate property " + key + " in " + file);

        return properties;
    }

    internal static string Merge(IEnumerable<string> files)
    {
        var merged = new SortedDictionary<string, SortedDictionary<string, string>>(StringComparer.Ordinal);
        foreach (string file in files)
        {
            string text = File.ReadAllText(file);
            var term = new Parser(text).ParseLiteralTerm();
            foreach (var (app, options, raw) in Pairs(term, text))
            {
                var values = merged.TryGetValue(app, out var previous) ? previous : merged[app] = new(StringComparer.Ordinal);
                foreach (var (key, _, pair) in Pairs(options, Parts(raw).Last()))
                    values[key] = pair;
            }
        }

        return "[" + string.Join(",\n ", merged.Select(pair =>
            "{" + Quote(pair.Key) + ",[" + string.Join(",", pair.Value.Values) + "]}")) + "].\n";
    }

    internal static string Quote(string atom) => "'" + atom.Replace("\\", "\\\\").Replace("'", "\\'") + "'";

    internal static string Atoms(IEnumerable<string> names) => "[" + string.Join(",", names.Select(Quote)) + "]";
}
