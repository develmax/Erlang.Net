namespace Erlang.Analysis;

public partial class AnalysisModule
{
    private const int ApplicationDepth = 16;
    private int applicationDepth;

    // A signature is a template. Bindings belong to one candidate at one call.
    // In particular two applications of an identity function cannot share T.
    private static Shape Substitute(Shape shape, Dictionary<string, Shape> bindings)
    {
        if (shape.Kind == "param" && shape.Value != null && bindings.TryGetValue(shape.Value, out var actual))
            return actual;
        if (shape.Parts.Length == 0) return shape;

        return new(shape.Kind, shape.Value, shape.Parts.Select(p => Substitute(p, bindings)).ToArray());
    }

    private static bool Collect(Shape expected, Shape actual, Dictionary<string, Shape> bindings)
    {
        if (Disjoint(expected, actual)) return false;
        if (expected.Kind == "param" && expected.Value is string name)
        {
            var value = expected.Parts.Length == 0 ? actual : Narrow(actual, expected.Parts[0]);
            bindings[name] = bindings.TryGetValue(name, out var previous) ? Join([previous, value]) : value;

            return true;
        }
        if (expected.Kind == "union")
        {
            var possible = expected.Parts.Where(p => !Disjoint(p, actual)).ToArray();

            return possible.Length != 1 || Collect(possible[0], actual, bindings);
        }
        if (actual.Kind == "union")
        {
            foreach (var item in actual.Parts.Where(x => !Disjoint(expected, x)))
                Collect(expected, item, bindings);

            return true;
        }
        if (expected.Kind == "map" && actual.Kind == "map")
            foreach (var field in expected.Parts)
                if (field.Value is { } key && field.Parts.Length == 1 && !Collect(field.Parts[0], MapValue(actual, key), bindings)) return false;
        if (expected.Kind == actual.Kind && expected.Kind is "tuple" or "list")
            foreach (var (formal, given) in expected.Parts.Zip(actual.Parts))
                if (!Collect(formal, given, bindings)) return false;

        return true;
    }

    private bool Instantiate(
        TypeSignature signature,
        Shape[] args,
        object position,
        out Shape result
    )
    {
        result = Unknown;
        if (signature.Arguments.Length != args.Length || !signature.Relations.All(r => Allows(r, args))) return false;
        var bindings = new Dictionary<string, Shape>();
        foreach (var (formal, actual) in signature.Arguments.Zip(args))
            if (!Collect(formal, actual, bindings)) return false;

        // Resolve callbacks in data-flow order, even for compose(F,G,X)
        // where F consumes the result of the later parameter G. Avoid
        // committing a placeholder for B to the result of F before G runs.
        bool Unbound(Shape shape) =>
            shape.Kind == "param" && shape.Value != null ? !bindings.ContainsKey(shape.Value) : shape.Parts.Any(Unbound);
        var pending = signature.Arguments.Zip(args)
            .Where(p => p.First.Kind == "fun" && p.First.Parts.Length > 0).ToList();
        while (pending.Count > 0)
        {
            int index = pending.FindIndex(p => !p.First.Parts.SkipLast(1).Any(Unbound));
            if (index < 0) index = 0;
            var (formal, actual) = pending[index];
            pending.RemoveAt(index);
            var parameters = formal.Parts.SkipLast(1).Select(p => Substitute(p, bindings)).ToArray();
            if (!TryInvoke(
                actual,
                parameters,
                position,
                out var returned
            )) return false;
            if (!Collect(formal.Parts[^1], returned, bindings)) return false;
        }
        var specialized = Substitute(signature.Result, bindings);
        result = Evaluate(specialized, position);

        return true;
    }

    private Shape Evaluate(Shape shape, object position)
    {
        if (--remainingTypes < 0) return Unknown;
        if (shape.Parts.Length == 0 || shape.Kind is "param" or "fun") return shape;
        var parts = shape.Parts.Select(p => Evaluate(p, position)).ToArray();
        if (shape.Kind == "invoke") return Invoke(parts[0], parts[1..], position);
        if (shape.Kind == "sequence" && shape.Value != null) return SequenceCall(shape.Value, parts, position) ?? Unknown;
        if (shape.Kind == "item") return Element(parts[0]);
        if (shape.Kind == "numeric" && parts.Length == 2)
        {
            if (parts.Any(p => Disjoint(p, new("number"))))
            {
                Warn(position, "bad-arithmetic", $"Numeric expression cannot accept {parts[0]} and {parts[1]}.");

                return Bottom;
            }

            return Arithmetic(parts[0], parts[1]);
        }
        if (shape.Kind == "union") return Join(parts);

        return Bound(new(shape.Kind, shape.Value, parts));
    }

    private static Shape Arithmetic(Shape left, Shape right)
    {
        if (left.Kind is "param" or "numeric" || right.Kind is "param" or "numeric")
            return Bound(new(
                "numeric",
                null,
                left,
                right
            ));

        return new(left.Kind == "integer" && right.Kind == "integer" ? "integer" : "number");
    }

    private Shape ApplySignatures(
        Function key,
        TypeSignature[] choices,
        Shape[] args,
        object position,
        bool declared
    )
    {
        var options = new List<Shape>();
        foreach (var choice in choices)
        {
            if (!Instantiate(
                choice,
                args,
                position,
                out var value
            )) continue;
            options.Add(choice.Identity < 0 ? value : Narrow(args[choice.Identity], value));
        }
        if (options.Count > 0) return Join(options);
        if (declared)
        {
            Warn(position, "argument-type", $"Arguments do not match any spec for {key.Module}:{key.Label}.");

            return Unknown;
        }
        Warn(position, "impossible-call", $"No clause of {key.Module}:{key.Label} accepts ({string.Join(", ", args.AsEnumerable())}).");

        return Bottom;
    }
}
