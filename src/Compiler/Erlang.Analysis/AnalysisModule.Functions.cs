namespace Erlang.Analysis;

public partial class AnalysisModule
{
    private int lambdaOrdinal;
    private const int LambdaIterations = 8;

    private Shape Lambda(object clauses, Dictionary<string, Shape> enclosing, string? self = null)
    {
        int ordinal = ++lambdaOrdinal;
        if (self == null) return LambdaPass(
            clauses,
            enclosing,
            ordinal,
            self,
            Unknown
        );
        var previous = Bottom;
        bool report = checking;
        checking = false;
        try
        {
            for (int i = 0; i < LambdaIterations; i++)
            {
                lambdaOrdinal = ordinal;
                var next = LambdaPass(
                    clauses,
                    enclosing,
                    ordinal,
                    self,
                    previous
                );
                if (Same(previous, next)) break;
                previous = i == LambdaIterations - 1 ? new("fun") : next;
            }
        }
        finally
        {
            checking = report;
            lambdaOrdinal = ordinal;
        }

        return LambdaPass(
            clauses,
            enclosing,
            ordinal,
            self,
            previous
        );
    }

    private Shape LambdaPass(
        object clauses,
        Dictionary<string, Shape> enclosing,
        int ordinal,
        string? self,
        Shape previous
    )
    {
        var alternatives = new List<Shape>();
        foreach (var clause in Items(clauses).OfType<object[]>())
        {
            var env = new Dictionary<string, Shape>(enclosing);
            if (self != null) env[self] = previous;
            var parameters = Items(clause[2]).ToArray();
            SeedParameters(parameters, env, $"F{ordinal}_");
            if (!Guards(clause[3], env)) continue;
            var result = Sequence(clause[4], env);
            var domain = parameters.Select(p => Pattern(p, env));

            alternatives.Add(Bound(new("fun", null, domain.Append(result).ToArray())));
        }

        return Join(alternatives);
    }

    private void SeedParameters(object[] parameters, Dictionary<string, Shape> env, string prefix)
    {
        int index = 0;
        var seed = new Dictionary<string, Shape>();
        foreach (var parameter in parameters) BindPattern(parameter, Unknown, seed);
        foreach (var (name, shape) in seed)
            env[name] = shape.Kind == "term" ? new("param", prefix + ++index) : shape;
    }

    private Shape Reference(Function key)
    {
        if (flow == null) return new("fun");
        if (key.Module != Module && !flow.External.Contains(key) &&
            (!flow.Modules.TryGetValue(key.Module, out var source) || !source.Exports.Contains(key)))
            return BuiltinReference(key);
        var signaturesForKey = key.Module == Module ? signatures : flow.Contracts;
        var choices = signaturesForKey.GetValueOrDefault(key, []);
        if (choices.Length == 0) choices = flow.Results.GetValueOrDefault(key, []);
        if (choices.Length == 0) return BuiltinReference(key);

        return Join(choices.Select(s => new Shape("fun", null, s.Arguments.Append(
            s.Identity < 0 ? s.Result : s.Arguments[s.Identity]).ToArray())));
    }

    private static Shape BuiltinReference(Function key)
    {
        if (key.Module == "erlang" && key.Arity == 1)
        {
            if (key.Name.StartsWith("is_", StringComparison.Ordinal)) return new(
                "fun",
                key.Name,
                Unknown,
                new("boolean")
            );
            if (key.Name == "integer_to_list") return new(
                "fun",
                null,
                new Shape("integer"),
                new Shape("list", null, new Shape("integer"))
            );
            if (key.Name == "atom_to_list") return new(
                "fun",
                null,
                new Shape("atom"),
                new Shape("list", null, new Shape("integer"))
            );
            if (key.Name == "length") return new(
                "fun",
                null,
                new Shape("list"),
                new Shape("integer")
            );
        }

        return key.Arity is >= 0 and <= 255 ? new("fun", null, Enumerable.Repeat(Unknown, key.Arity + 1).ToArray()) : new("fun");
    }

    private bool TryInvoke(
        Shape callable,
        Shape[] args,
        object position,
        out Shape returned
    )
    {
        returned = Unknown;
        if (applicationDepth >= ApplicationDepth || --remainingTypes < 0) return true;
        applicationDepth++;
        try
        {
            if (callable.Kind == "none")
            {
                returned = Bottom;

                return true;
            }
            if (callable.Kind == "union")
            {
                var options = new List<Shape>();
                foreach (var candidate in callable.Parts)
                    if (TryInvoke(
                        candidate,
                        args,
                        position,
                        out var result
                    )) options.Add(result);
                returned = Join(options);

                return options.Count > 0;
            }
            if (callable.Kind is "param" or "invoke" or "item")
            {
                if (Disjoint(callable, new("fun"))) return false;
                returned = Bound(new("invoke", null, [callable, .. args]));

                return true;
            }
            if (callable.Kind == "term") return true;
            if (callable.Kind != "fun") return false;
            if (callable.Parts.Length == 0) return true;

            return Instantiate(
                new(callable.Parts[..^1], callable.Parts[^1]),
                args,
                position,
                out returned
            );
        }
        finally
        {
            applicationDepth--;
        }
    }

    private Shape Invoke(Shape callable, Shape[] args, object position)
    {
        if (TryInvoke(
            callable,
            args,
            position,
            out var result
        )) return result;
        Warn(position, "callback-argument", $"Cannot invoke {callable} with ({string.Join(", ", args.AsEnumerable())}).");

        return Bottom;
    }

    private Shape Apply(object[][] expressions, Dictionary<string, Shape> env, object position)
    {
        var values = expressions.SkipLast(1).Select(x => Infer(x, env)).ToArray();
        var args = new List<Shape>();
        var cursor = expressions[^1];
        while (cursor is ["cons", _, object[] head, object[] tail])
        {
            args.Add(Infer(head, env));
            cursor = tail;
        }
        if (cursor is not ["nil", _]) return Unknown;
        if (values.Length == 1) return Invoke(values[0], args.ToArray(), position);
        if (values is [Shape { Kind: "atom", Value: string module }, Shape { Kind: "atom", Value: string name }])
            return Call(new(module, name, args.Count), args.ToArray(), position);

        return Unknown;
    }
}
