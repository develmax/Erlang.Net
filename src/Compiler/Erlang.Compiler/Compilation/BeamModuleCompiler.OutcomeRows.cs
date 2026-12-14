namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private ProperListEntryFacts? outcomeRows;

    // Reuse the entry worklist (exports, fun escapes, all call sites and
    // their dependents). Other queries keep their original finite domains.
    private ProperListEntryFacts? ReadOutcomeRows()
    {
        if (layoutProbeSource is not null)
        {
            return layoutProbeSource.ReadOutcomeRows();
        }

        if (properListSourceFunctions is null || !SsaTypeInferenceEnabled || ModuleOptimizationDisabled
            || OnLoadFunction is not null || sourceModule?.DeclaredNifs is { Count: > 0 })
        {
            return null;
        }

        return outcomeRows ??= new ProperListEntryFacts(
            this,
            properListSourceFunctions,
            exportedFunctions,
            includeListResults: true,
            includeAtomDomains: true,
            trackProjectionTypes: true,
            trackOutcomeRows: true
        );
    }

    private sealed partial class ProperListEntryFacts
    {
        private readonly bool trackOutcomeRows;

        // Retain just one level of product fields. In particular a
        // recursive constructor can never grow the abstract value. Field
        // joins are per width, so payloads from disjoint arities do not mix.
        private sealed class OutcomeRows : IEquatable<OutcomeRows>
        {
            private readonly Dictionary<int, (Atom? Tag, Fact[] Fields)> rows = [];

            private OutcomeRows()
            {
            }

            internal OutcomeRows(Expr.Tuple tuple, Fact[] fields)
            {
                Atom? tag = tuple.Items is [Expr.Literal { Value: Atom key }, ..] ? key : null;
                rows.Add(
                    fields.Length,
                    (tag, fields.Select(value => new Fact(
                    value.Possible,
                    IsMap: value.IsMap,
                    ProjectedType: value.ProjectionType
                )).ToArray())
                );
            }

            internal bool Covers((int Width, Atom Tag)[] expected) =>
                rows.Count == expected.Length && expected.Select(row => row.Width).Distinct().Count() == expected.Length
                && expected.All(item => rows.TryGetValue(item.Width, out var row) && item.Tag.Equals(row.Tag));

            internal Fact Field(int width, int index) =>
                index >= 0 && index < width && rows.TryGetValue(width, out var row) ? row.Fields[index] : Fact.Unknown;

            internal bool Admits(Erlang.Pattern.Tuple tuple) =>
                rows.TryGetValue(tuple.Items.Count, out var row)
                && (row.Tag is null || tuple.Items is not [Erlang.Pattern.Literal { Value: Atom tag }, ..] || tag.Equals(row.Tag));

            internal static OutcomeRows? Join(OutcomeRows? left, OutcomeRows? right)
            {
                if (left is null || right is null)
                {
                    return null;
                }

                var joined = new OutcomeRows();
                foreach (var (width, row) in left.rows)
                {
                    joined.rows.Add(width, row);
                }

                foreach (var (width, row) in right.rows)
                {
                    if (!joined.rows.TryGetValue(width, out var prior))
                    {
                        joined.rows.Add(width, row);
                        continue;
                    }

                    var fields = new Fact[width];
                    for (int i = 0; i < width; i++)
                    {
                        var a = prior.Fields[i];
                        var b = row.Fields[i];
                        fields[i] = new Fact(
                            a.Possible | b.Possible,
                            IsMap: a.IsMap && b.IsMap,
                            ProjectedType: JoinProjectionTypes(a.ProjectionType, b.ProjectionType)
                        );
                    }

                    joined.rows[width] = (Equals(prior.Tag, row.Tag) ? row.Tag : null, fields);
                }

                return joined;
            }

            public bool Equals(OutcomeRows? other) =>
                other is not null && rows.Count == other.rows.Count && rows.All(item =>
                    other.rows.TryGetValue(item.Key, out var row) && Equals(item.Value.Tag, row.Tag)
                    && item.Value.Fields.SequenceEqual(row.Fields));

            public override bool Equals(object? other) => other is OutcomeRows rows && Equals(rows);

            public override int GetHashCode() => rows.Count;
        }

        internal bool ReturnsOnlyRows((string Name, int Arity) signature, params (int Width, Atom Tag)[] expected) =>
            results.TryGetValue(signature, out var result) && result.Rows?.Covers(expected) == true;

        internal bool ReturnsMapField((string Name, int Arity) signature, int width, int index) =>
            results.TryGetValue(signature, out var result) && result.Rows?.Field(width, index).IsMap == true;

        internal bool ReturnsProperField((string Name, int Arity) signature, int width, int index) =>
            results.TryGetValue(signature, out var result) && result.Rows?.Field(width, index).IsProper == true;
    }
}
