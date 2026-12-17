using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // beam_core_to_ssa:match/4. Each column names a value, not a source
        // variable. Different clauses can bind different names to that value.
        private readonly record struct MatchInput(int Slot, Pattern Pattern);

        private sealed record MatchRow(int Index, MatchInput[] Inputs);

        private readonly record struct MatchLeaf(
            int Index,
            int Failure,
            MatchInput[]? Inputs,
            bool MarkFailure = true
        );

        private static bool RequiresSeparateFrame(Clause clause) =>
            LocalFunctionEntries.Walk(clause.Body).Any(expression => expression is Expr.Call or Expr.Apply
                or Expr.Try or Expr.Catch or Expr.Receive or Expr.Fun or Expr.ListComprehension
                or Expr.BinaryComprehension or Expr.MapComprehension);

        private IEnumerable<MatchLeaf> EntryMatches(
            IReadOnlyList<Clause> clauses,
            int[] arguments,
            int count,
            bool hasFailureEpilogue,
            bool partition
        )
        {
            int start = nextSlot;
            // A call can clobber X registers. Until the call-frame planner owns
            // these substitutions, keep the original argument and retry slots.
            if (!partition || count < 2 || clauses.Any(RequiresSeparateFrame))
            {
                for (int index = 0; index < count; index++)
                {
                    nextSlot = start;
                    yield return new MatchLeaf(index, hasFailureEpilogue || index + 1 < count ? Label() : 0, null);
                }

                yield break;
            }

            var rows = clauses.Select((clause, index) => new MatchRow(
                index,
                clause.Patterns.Select((pattern, column) => new MatchInput(arguments[column], pattern)).ToArray()
            )).ToArray();
            foreach (var row in MatchColumns(rows, 0, hasFailureEpilogue ? Label() : 0))
            {
                yield return row;
            }
        }

        // Yield a leaf to the normal pattern, guard and body emitter. It marks
        // the failure label after that body. The last leaf of a partition owns
        // the continuation shared by all constructor failures in the partition.
        private IEnumerable<MatchLeaf> MatchColumns(
            MatchRow[] rows,
            int column,
            int failure
        )
        {
            int start = nextSlot;
            while (column < rows[0].Inputs.Length && rows.All(row =>
                row.Inputs[column].Pattern is Pattern.Variable { } or Pattern.Any { }))
            {
                // Keep the bindings for Pattern() to check repeated variables in source order.
                column++;
            }

            if (column == rows[0].Inputs.Length || rows.Length == 1)
            {
                for (int i = 0; i < rows.Length; i++)
                {
                    nextSlot = start;
                    yield return new MatchLeaf(rows[i].Index, i + 1 < rows.Length ? Label() : failure, rows[i].Inputs);
                }

                yield break;
            }

            // group_value: the keys in a literal column are disjoint. Preserve
            // source order within each bucket, even for nonadjacent clauses.
            if (rows.All(row => row.Inputs[column].Pattern is Pattern.Literal { Value: Atom })
                || rows.All(row => row.Inputs[column].Pattern is Pattern.Literal { Value: Integer }))
            {
                var order = Comparer<Term>.Create((left, right) => TermOrder.Compare(left, right, exact: true));
                var groups = rows.GroupBy(row => ((Pattern.Literal)row.Inputs[column].Pattern).Value)
                    .OrderByDescending(group => group.Key, order).ToArray();
                if (groups.Length > 1)
                {
                    var targets = groups.Select(group => (group.Key, Label: Label())).ToArray();
                    owner.Op(SelectValue, YRegisterTag, rows[0].Inputs[column].Slot);
                    owner.EmitMembershipSelectTable(failure, targets.Reverse().ToArray());
                    for (int i = 0; i < groups.Length; i++)
                    {
                        nextSlot = start;
                        Mark(targets[i].Label);
                        var bucket = groups[i].Select(row => new MatchRow(row.Index, [
                            .. row.Inputs.Take(column),
                            .. row.Inputs.Skip(column + 1)
                        ])).ToArray();
                        foreach (var leaf in MatchColumns(bucket, column, failure))
                        {
                            yield return leaf.Failure == failure && i + 1 < groups.Length
                                ? leaf with { MarkFailure = false }
                                : leaf;
                        }
                    }

                    yield break;
                }
            }

            for (int first = 0; first < rows.Length;)
            {
                nextSlot = start;
                var input = rows[first].Inputs[column];
                int end = first + 1;
                while (end < rows.Length && SameConstructor(input.Pattern, rows[end].Inputs[column].Pattern))
                {
                    end++;
                }

                int reject = end < rows.Length ? Label() : failure;
                if (end == first + 1)
                {
                    yield return new MatchLeaf(rows[first].Index, reject, rows[first].Inputs);
                }
                else
                {
                    var group = rows[first..end];
                    bool variable = input.Pattern is Pattern.Variable { } or Pattern.Any { };
                    if (!variable)
                    {
                        ExpandConstructor(
                            group,
                            column,
                            input,
                            reject
                        );
                    }

                    foreach (var row in MatchColumns(group, variable ? column + 1 : column, reject))
                    {
                        yield return row;
                    }
                }

                first = end;
            }
        }

        private static bool SameConstructor(Pattern left, Pattern right) => (left, right) switch
        {
            (Pattern.Variable { } or Pattern.Any { }, Pattern.Variable { } or Pattern.Any { }) => true,
            (Pattern.Tuple a, Pattern.Tuple b) => a.Items.Count == b.Items.Count,
            (Pattern.List a, Pattern.List b) => (a.Items.Count == 0) == (b.Items.Count == 0)
                && (a.Items.Count != 0 || a.Tail is null && b.Tail is null),
            (Pattern.Literal { Value: Atom or Integer } a, Pattern.Literal b) => a.Value.Equals(b.Value),
            _ => false
        };

        private void ExpandConstructor(
            MatchRow[] rows,
            int column,
            MatchInput input,
            int failure
        )
        {
            // Like get_match/new_clauses, prepend constructor fields to the
            // remaining columns and keep the surrounding arguments untouched.
            if (input.Pattern is Pattern.Tuple tuple)
            {
                bool tagged = HasTupleTag(tuple, out Atom tag) && rows.All(row =>
                    HasTupleTag((Pattern.Tuple)row.Inputs[column].Pattern, out Atom next) && tag.Equals(next));
                if (tagged)
                {
                    owner.EmitRecordTest(
                        failure,
                        YRegisterTag,
                        input.Slot,
                        tag,
                        tuple.Items.Count
                    );
                }
                else
                {
                    EmitTupleShapeTest(
                        YRegisterTag,
                        input.Slot,
                        tuple.Items.Count,
                        failure
                    );
                }

                var fields = new List<(int Field, int Slot)>();
                for (int field = tagged ? 1 : 0; field < tuple.Items.Count; field++)
                {
                    if (rows.All(row => Ignored(((Pattern.Tuple)row.Inputs[column].Pattern).Items[field])))
                    {
                        continue;
                    }

                    int slot = Slot();
                    owner.Op(GetTupleElement, YRegisterTag, input.Slot);
                    owner.Operand(BeamWire.UnsignedTag, field);
                    owner.Operand(YRegisterTag, slot);
                    fields.Add((field, slot));
                }

                Replace(pattern => fields.Select(field =>
                    new MatchInput(field.Slot, ((Pattern.Tuple)pattern).Items[field.Field])));

                return;
            }

            if (input.Pattern is Pattern.List { Items.Count: > 0 })
            {
                owner.Op(IsNonemptyList, LabelTag, failure);
                owner.Operand(YRegisterTag, input.Slot);
                bool head = rows.Any(row => !Ignored(((Pattern.List)row.Inputs[column].Pattern).Items[0]));
                bool tail = rows.Any(row => !Ignored(Tail((Pattern.List)row.Inputs[column].Pattern)));
                int headSlot = head ? Slot() : -1;
                int tailSlot = tail ? Slot() : -1;
                if (head || tail)
                {
                    owner.Op(head && tail ? GetList : head ? GetHead : GetTail, YRegisterTag, input.Slot);
                    if (head)
                    {
                        owner.Operand(YRegisterTag, headSlot);
                    }
                    if (tail)
                    {
                        owner.Operand(YRegisterTag, tailSlot);
                    }
                }

                Replace(Parts);

                return;

                IEnumerable<MatchInput> Parts(Pattern pattern)
                {
                    var list = (Pattern.List)pattern;
                    if (head)
                    {
                        yield return new MatchInput(headSlot, list.Items[0]);
                    }
                    if (tail)
                    {
                        yield return new MatchInput(tailSlot, Tail(list));
                    }
                }
            }

            Pattern(input.Pattern, input.Slot, failure);
            Replace(_ => []);

            void Replace(Func<Pattern, IEnumerable<MatchInput>> fields)
            {
                for (int index = 0; index < rows.Length; index++)
                {
                    var row = rows[index];
                    rows[index] = new MatchRow(row.Index, [
                        .. row.Inputs.Take(column),
                        .. fields(row.Inputs[column].Pattern),
                        .. row.Inputs.Skip(column + 1)
                    ]);
                }
            }

            static bool Ignored(Pattern pattern) =>
                pattern is Pattern.Any { } or Pattern.Variable { Name: VariableScopeNames.Wildcard };

            static Pattern Tail(Pattern.List list) => list.Items.Count == 1
                ? list.Tail ?? new Pattern.List([], null)
                : new Pattern.List(list.Items.Skip(1).ToArray(), list.Tail);
        }
    }
}
