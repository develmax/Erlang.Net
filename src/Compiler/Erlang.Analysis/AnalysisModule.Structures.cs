namespace Erlang.Analysis;

public partial class AnalysisModule
{
    private readonly Dictionary<string, List<(string Name, object[]? Initial, object[]? Type)>> records = [];
    private int recordDepth;

    internal void DefineRecord(object[] definition)
    {
        if (definition is not [string name, var fields]) return;
        var layout = records[name] = [];
        foreach (var item in Items(fields).OfType<object[]>())
        {
            var field = item;
            object[]? type = null;
            if (item is ["typed_record_field", object[] raw, object[] constraint])
            {
                field = raw;
                type = constraint;
            }
            if (field is ["record_field", _, object[] label, ..] && label is ["atom", _, string key])
                layout.Add((key, field.ElementAtOrDefault(3) as object[], type));
        }
    }

    // Erlang records have exactly the same runtime representation as tagged tuples.
    private Shape RecordShape(
        string name,
        IEnumerable<object> fields,
        Func<object[], Shape> resolve,
        Shape? basis = null,
        bool constructing = false,
        bool contract = false
    )
    {
        if (!records.TryGetValue(name, out var layout) || recordDepth >= ShapeDepth) return Unknown;
        recordDepth++;
        try
        {
            var values = new Dictionary<string, Shape>();
            foreach (var item in fields.OfType<object[]>())
            {
                var pair = item is ["type", _, "field_type", var nodes] ? Items(nodes).ToArray() : item.Skip(2).ToArray();
                if (pair is [object[] key, object[] value] && key is ["atom" or "var", _, string field])
                    values[field] = resolve(value);
            }
            var parts = new List<Shape> { new("atom", name) };
            foreach (var field in layout)
            {
                if (!values.TryGetValue(field.Name, out var value) && !values.TryGetValue("_", out value))
                    value = basis?.Kind == "tuple" && basis.Parts.Length > parts.Count ? basis.Parts[parts.Count] :
                        constructing ? field.Initial == null ? new("atom", "undefined") : resolve(field.Initial) :
                        contract && field.Type != null ? resolve(field.Type) : Unknown;
                parts.Add(value);
            }

            return Bound(new("tuple", "", parts.ToArray()));
        }
        finally
        {
            recordDepth--;
        }
    }

    private int FieldIndex(string name, string key) =>
        records.TryGetValue(name, out var layout) ? layout.FindIndex(f => f.Name == key) + 1 : 0;

    private Shape RecordAccess(
        string name,
        object[] target,
        Dictionary<string, Shape> env,
        object pos
    )
    {
        var value = Infer(target, env);
        var expected = RecordShape(name, new List<object>(), _ => Unknown);
        if (Disjoint(value, expected))
        {
            Warn(pos, "bad-record", $"Expected #{name}{{}}, got {value}.");

            return Bottom;
        }
        BindPattern(target, expected, env);

        return Narrow(value, expected);
    }

    private static bool ConflictingFields(Shape a, Shape b)
    {
        foreach (var field in a.Parts.Where(x => x.Kind == "field" && x.Parts.Length == 1))
        {
            var other = b.Parts.FirstOrDefault(x => x.Value == field.Value);
            if (other == null && b.Value == "closed" ||
                other?.Parts.Length == 1 && Disjoint(field.Parts[0], other.Parts[0])) return true;
        }

        return false;
    }

    private static Shape MergeMaps(Shape a, Shape b)
    {
        var fields = new Dictionary<string, Shape>();
        foreach (var field in a.Parts.Concat(b.Parts))
        {
            if (field.Value is not { } key || field.Parts.Length != 1) continue;
            if (fields.TryGetValue(key, out var old))
                fields[key] = new(old.Kind == "field" || field.Kind == "field" ? "field" : "optional", key,
                    Narrow(old.Parts[0], field.Parts[0]));
            else if (field.Kind == "field" || (a.Value != "closed" && b.Value != "closed") ||
                (a.Value == "closed" && a.Parts.Contains(field)) || (b.Value == "closed" && b.Parts.Contains(field)))
                fields[key] = field;
        }

        return new("map", a.Value == "closed" || b.Value == "closed" ? "closed" : "", fields.Values.ToArray());
    }

    private Shape MapShape(
        object entries,
        Func<object[], Shape> resolve,
        Shape basis,
        bool contract = false,
        bool update = false
    )
    {
        var fields = new Dictionary<string, Shape>();
        foreach (var slot in basis.Parts)
            if (slot.Value != null && basis.Kind == "map") fields[slot.Value] = slot;
        bool closed = basis.Kind == "map" && basis.Value == "closed";
        foreach (var entry in Items(entries).OfType<object[]>())
        {
            var pair = contract ? Items(entry[3]).ToArray() : entry.Skip(2).ToArray();
            if (pair is not [object[] key, object[] value] || key is not ["atom", _, string field])
            {
                if (update || closed) return new("map");
                continue;
            }
            if (update && entry[0] is "map_field_exact" && closed && !fields.ContainsKey(field))
            {
                Warn(entry[1], "missing-key", $"Map has no key {field} for exact update.");

                return Bottom;
            }
            fields[field] = new(contract && entry[2] is "map_field_assoc" ? "optional" : "field", field, resolve(value));
        }

        return Bound(new("map", closed ? "closed" : "", fields.Values.ToArray()));
    }

    private Shape Lookup(
        Shape map,
        string key,
        object pos,
        Shape? fallback = null
    )
    {
        if (map.Kind != "map") return Unknown;
        var field = map.Parts.FirstOrDefault(p => p.Value == key);
        if (field?.Parts.Length == 1)
            return field.Kind == "optional" && fallback != null ? Join([field.Parts[0], fallback]) : field.Parts[0];
        if (map.Value != "closed") return Unknown;
        if (fallback != null) return fallback;
        Warn(pos, "missing-key", $"Map has no key {key}.");

        return Bottom;
    }
}
