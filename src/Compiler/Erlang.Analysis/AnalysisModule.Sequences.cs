namespace Erlang.Analysis;

public partial class AnalysisModule
{
    private const int FoldLimit = 32;

    // Retain order and the exact accumulator on short literal lists. A list
    // element union alone cannot distinguish the last element from the first.
    private Shape? FoldLiteral(
        string name,
        object[][] operands,
        Dictionary<string, Shape> env,
        object position
    )
    {
        if (operands.Length != 3 || name is not ("foldl" or "foldr" or "mapfoldl" or "mapfoldr")) return null;
        var cursor = operands[2];
        var elements = new List<object[]>();
        while (cursor is ["cons", _, object[] head, object[] rest] && elements.Count < FoldLimit)
        {
            elements.Add(head);
            cursor = rest;
        }
        if (cursor is not ["nil", _]) return null;
        var fun = Infer(operands[0], env);
        var accumulator = Infer(operands[1], env);
        var items = elements.Select(x => Infer(x, env)).ToArray();
        if (name is "foldr" or "mapfoldr") Array.Reverse(items);
        var mapped = new List<Shape>();
        foreach (var item in items)
        {
            var current = Invoke(fun, [item, accumulator], position);
            if (current.Kind == "none") return Bottom;
            if (name is "foldl" or "foldr") accumulator = current;
            else if (current is { Kind: "tuple", Parts.Length: 2 })
            {
                mapped.Add(current.Parts[0]);
                accumulator = current.Parts[1];
            }
            else
            {
                if (Disjoint(current, new(
                    "tuple",
                    "",
                    Unknown,
                    Unknown
                )))
                    Warn(position, "callback-result", $"lists:{name}/3 callback must return a pair, got {current}.");

                return Unknown;
            }
        }
        if (name is "foldl" or "foldr") return accumulator;
        var values = mapped.Count == 0 ? new Shape("list", "[]") : new Shape("list", "+", Join(mapped));

        return new(
            "tuple",
            "",
            values,
            accumulator
        );
    }

    private static Shape Element(Shape sequence) => sequence.Kind switch
    {
        "list" => sequence.Parts.FirstOrDefault() ?? Unknown,
        "union" => Join(sequence.Parts.Select(Element)),
        "param" => new("item", null, sequence),
        _ => Unknown
    };

    private Shape? SequenceCall(string name, Shape[] args, object position)
    {
        bool fold = name is "foldl" or "foldr" or "mapfoldl" or "mapfoldr";
        if (fold ? args.Length != 3 : args.Length != 2 ||
            name is not ("map" or "flatmap" or "filter" or "partition" or "all" or "any" or "foreach")) return null;
        var callback = args[0];
        var list = args[^1];
        if (Disjoint(list, new("list")))
        {
            Warn(position, "argument-type", $"lists:{name}/{args.Length} expects a list, got {list}.");

            return Bottom;
        }
        if (list.Kind is "param" or "sequence" || callback.Kind is "param" or "invoke")
            return Bound(new("sequence", name, args));
        bool empty = list.Kind == "list" && list.Value == "[]";
        var item = Element(list);
        var result = empty ? Unknown : Invoke(callback, fold ? [item, args[1]] : [item], position);
        if (result.Kind == "none") return Bottom;

        Shape ListOf(Shape element) => empty ? list : new("list", list.Value == "+" ? "+" : null, element);
        if (name is "mapfoldl" or "mapfoldr")
        {
            if (empty) return new(
                "tuple",
                "",
                list,
                args[1]
            );
            if (Disjoint(result, new(
                "tuple",
                "",
                Unknown,
                Unknown
            )))
            {
                Warn(position, "callback-result", $"lists:{name}/3 callback must return a pair, got {result}.");

                return Bottom;
            }

            return result is { Kind: "tuple", Parts.Length: 2 }
                ? new(
                    "tuple",
                    "",
                    ListOf(result.Parts[0]),
                    result.Parts[1]
                ) : new(
                    "tuple",
                    "",
                    new Shape("list"),
                    Unknown
                );
        }
        if (fold)
        {
            if (empty) return args[1];

            return list.Value == "+" ? result : Join([args[1], result]);
        }
        if (name == "map") return ListOf(result);
        if (name == "foreach") return new("atom", "ok");
        var required = new Shape(name == "flatmap" ? "list" : "boolean");
        if (Disjoint(result, required))
        {
            Warn(position, "callback-result", $"lists:{name}/2 callback must return {required}, got {result}.");

            return Bottom;
        }
        if (name == "flatmap") return empty ? list : new("list", null, Element(result));
        if (name is "any" or "all") return new("boolean");
        var kept = item;
        if (callback.Value is "is_atom" or "is_integer" or "is_binary" or "is_list" or "is_tuple" or "is_float" or "is_number")
            kept = Narrow(item, new(callback.Value[3..]));
        var filtered = empty || kept.Kind == "none" ? new Shape("list", "[]") : new("list", null, kept);

        return name == "partition" ? new(
            "tuple",
            "",
            filtered,
            new Shape("list", null, item)
        ) : filtered;
    }
}
